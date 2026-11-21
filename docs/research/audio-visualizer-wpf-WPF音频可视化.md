# 系统音频回环 + FFT 可视化：WPF / 零依赖可行性调研

> 目标：把 `samples/audio-visualizer-web` 的「柱状 / 波形 / 环形」三模式搬进一张 WPF 卡片，
> 采集 **系统正在播放的声音**（不是麦克风），不引入任何生产 NuGet 包。
>
> 结论先行：**可行，且不需要第三方库**。WASAPI 回环（`IAudioClient` + `AUDCLNT_STREAMFLAGS_LOOPBACK`）
> 的手写 P/Invoke 约 400–550 行（含 COM 声明、格式解析、设备通知），FFT 与频谱整形约 150–250 行纯托管代码；
> 真正的风险不在算法，而在 **COM 线程模型、无音频时的「没有数据」、设备热插拔与独占模式**这四个边界。
> 建议按 §8 分三阶段落地，第一阶段（演示信号 + 柱状/波形）不需要碰 WASAPI。
>
> 本文只做调研与设计，不改 `src/**`。代码块是**示意签名**，不是最终实现。

## 1. 背景与约束

| 约束 | 影响 |
| --- | --- |
| 零生产 NuGet（`AGENTS.md` §1） | 不能用 NAudio / CSCore；`WasapiLoopbackCapture` 这类现成封装只能自己写 |
| .NET 8、`net8.0-windows10.0.19041.0`（`Directory.Build.props:13`） | 已有 WinRT 投影；但 `AudioGraph` **不支持回环**，仍要 WASAPI |
| x64 + ARM64 | 所有 P/Invoke 用 `IntPtr`/`uint`，禁止 `int` 收句柄；结构体按 x64/ARM64 同为 8 字节指针 |
| 卡片默认鼠标穿透、叠层置顶 | 可视化控件是**纯展示**：`NeedsMouseInput = false`，不能挡住桌面 |
| 熔断纪律（§5、§6.3） | 采集线程失败必须 `LogThrottle` 状态转移；UI 线程禁止无界 Join |
| WPF 渲染 | 不引 `WriteableBitmap` 之外的图形库；`OnRender` + 冻结画刷即可 |

## 2. 示例工程基线（要抄什么、不要抄什么）

`SAMPLE_DIR = samples/audio-visualizer-web`（Node 18+，Chrome/Edge 采集，Canvas 渲染）。

### 2.1 采集与分析链

```text
getDisplayMedia(系统音频) → AudioContext → AnalyserNode(fftSize=2048, smoothing=0.15, -90…-20 dB)
  → 每 tick 取 getByteFrequencyData/getByteTimeDomainData
  → 192 个对数频段（每段取 FFT bin 峰值）→ bands[] / wave[] / rms
  → POST /api/frame（本机 127.0.0.1）
```

证据：`public/app.js:682-695`（对数频段表）、`:796-841`（每帧取数）、`:862-865`（AnalyserNode 参数）；
`README.md:77-84`（链路图）。**帧率**由 Worker 时钟驱动，约 30 fps（`README.md:43`）。

### 2.2 渲染语义（三种模式）

- **bars**（`visualizer.js:382-480`）：`barWidth = area.w / count`（镜像时 `/ (2*count)`），
  `width = barWidth * (1 - gap/100)`；`round` 决定圆角半径 `(round/100)*min(width,height)/2`；
  `mirrorY` 时向另一半画 42% 透明度的倒影；`peakCaps` 画独立方块，`peakFall` 控制回落速度。
- **wave**（`:482-544`）：256 个时域点，`waveScale` 是振幅系数，`waveFill` 画到底边的填充，
  `mirrorY` 再画一条 35% 透明度的反向波形。
- **radial**（`:555-624`）：`innerRadius` 是内圈占比，每根柱从内圈向外延伸，
  `spinSpeed` 是每秒角度（`this._angle += spinSpeed*π*dt/180`），`gap` 表现为角度留白。
- **归一化**（`:232-298`，这段是精华，建议逐行照抄语义）：
  `t = i/(count-1)`；线性或对数取频点；`value = max(0, (v - noise)/(1-noise)) * sensitivity * (1 + tilt*t)`；
  攻击/释放用一阶低通 `alpha = 1 - exp(-dt/tau)`，`tau` 由 `smoothing(0..95)` 映射
  （attack 4–24 ms、release 25–405 ms）；峰值「取大或按 `peakFall` 线性下落」；
  采集断流 1.6 s 后**整体清零**而不是保留最后一帧（`:250-256`）。

### 2.3 参数与「精简设置」

示例共 **37 个字段**（`public/settings.js:20-69`，范围见 `:71-102`，6 组预设 `:113-221`）。
搬到一张卡片上，**布局类字段（areaWidth/areaHeight/alignX/alignY/bgColor/bgOpacity/opacity/showStatus）
应当删掉**——这些在 MirrorpondHUD 里由卡片尺寸、主题令牌与 `StyleSettings` 决定，再暴露一遍就是双真相。

见 §7 的「精简设置」字段表：**保留 21 个、删除 16 个、新增 1 个（`Source`）**。

## 3. WASAPI 回环可行性（核心结论）

### 3.1 官方语义（逐条有出处）

| # | 事实 | 出处 |
| --- | --- | --- |
| 1 | 回环 = 对 **render 端点** 拿 `IMMDevice`，用 `AUDCLNT_STREAMFLAGS_LOOPBACK` 打开 **capture** 流，再 `GetService(IAudioCaptureClient)` | [Loopback Recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording) |
| 2 | 回环**只能共享模式**；独占模式流不能回环。`LOOPBACK` 用在捕获设备上返回 `AUDCLNT_E_WRONG_ENDPOINT_TYPE`，用在独占模式上返回 `E_INVALIDARG` | [Loopback Recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)、[IAudioClient::Initialize](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize)、[AUDCLNT_STREAMFLAGS](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audclnt-streamflags-xxx-constants) |
| 3 | 事件驱动回环：**Win10 1703+** 原生支持；更早版本事件不会触发（需另开 render 流兜底） | [Loopback Recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)、[Initialize](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize) |
| 4 | 共享模式 + 事件驱动：`hnsBufferDuration = 0` **且** `hnsPeriodicity = 0`，缓冲大小由引擎周期决定 | [Initialize Remarks](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize) |
| 5 | `AUDCLNT_BUFFERFLAGS_SILENT` = 这一包数据**全部按静音处理**，不要读其中字节 | [\_AUDCLNT_BUFFERFLAGS](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/ne-audioclient-_audclnt_bufferflags) |
| 6 | `GetBuffer`/`ReleaseBuffer` 必须**同一线程**严格交替；否则 `AUDCLNT_E_OUT_OF_ORDER` | [GetBuffer](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiocaptureclient-getbuffer) |
| 7 | `GetBuffer` 无数据返回 `AUDCLNT_S_BUFFER_EMPTY`（成功码，帧数 0）；设备没了返回 `AUDCLNT_E_DEVICE_INVALIDATED` | [GetBuffer](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiocaptureclient-getbuffer) |
| 8 | `Initialize` 失败后同一 `IAudioClient` 可能再报 `E_ALREADY_INITIALIZED` → **必须释放并重新 Activate** | [Initialize Remarks](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize) |
| 9 | 回环数据是**设备格式**；DRM 保护的音频不会被采集 | [Loopback Recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording) |
| 10 | Windows 8 起文档注明：**首次使用 `IAudioClient` 应在 STA 线程**，MTA 可能未定义行为 | [Initialize Remarks](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize) |

**第 10 条决定线程模型**：不要图省事在 MTA 线程池里调用。桌面应用里最稳的是
「专用 STA 线程 + `CoInitializeEx(COINIT_APARTMENTTHREADED)` + 简单消息泵」，
所有 `IMMDeviceEnumerator`/`IMMDevice`/`IAudioClient`/`IAudioCaptureClient` 都只在这条线程上创建、使用、释放。

> 现实补充：大量开源实现（NAudio 默认）在 MTA 上跑回环没问题，所以这一条在 Win10 上多半是「文档保守」；
> 但既然零依赖方案的成本主要是一次性声明，按文档最保守的做法实现不吃亏。**待实测**：MTA vs STA 在同一台机器上的差异。

### 3.2 必须处理的四个边界

1. **没有音频在播放**：没有 render 流时音频引擎可能根本不跑，事件驱动的回环**不会触发事件**。
   因此采集循环必须用 `WaitForSingleObject(event, 100ms)` + `GetNextPacketSize()` 轮询，
   超时后注入静音（推进分析器的 `dt`），否则波形会冻在最后一帧、峰值保持永不回落。
2. **系统静音 / 音量为 0**：文档没有说明回环是否受端点音量影响（社区两派说法）。
   **设计上不要依赖它**：`AUDCLNT_BUFFERFLAGS_SILENT` 与「读到全 0」都按静音处理；
   另用 `IAudioEndpointVolume::GetMute` 只做「系统静音」状态提示，不改变采集逻辑。**待实测**（Win10/Win11 各一次）。
3. **独占模式**：此时共享模式引擎停止，`Initialize` 可能成功但永远没有数据，
   或者 `AUDCLNT_E_DEVICE_IN_USE`。表现为「卡片一直平线」，必须能在 UI 上显示
   「无音频数据 / 可能被独占」而不是当成故障。
4. **设备热插拔 / 默认设备切换**：`GetBuffer` 返回 `AUDCLNT_E_DEVICE_INVALIDATED`，
   或收到 `IMMNotificationClient::OnDefaultDeviceChanged`。策略：`Stop → Release 全部 COM → 重新枚举 → 重建流`，
   退避 1s→2s→5s→10s（与 `GlassFeed` 的 30s→60s→2min 同思路，但音频恢复要快）。
   也可以只轮询「默认设备 ID 是否变化」（1s 一次，`IMMDevice::GetId` 字符串比较），
   省掉实现 `IMMNotificationClient` 的 COM 回调对象（**推荐第一阶段就这样做**）。

### 3.3 手写 P/Invoke 清单（最小集）

COM 接口用 `[ComImport]` + `[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]` 声明（**零依赖、不需要 vtable 下标**，
这点和 `DesktopFrameSource` 手写 vtable 不同：WASAPI 的 IID 与接口顺序都是文档化的，直接声明即可）。

| 接口 / API | 方法（按声明顺序，不可乱） | 用途 |
| --- | --- | --- |
| `IMMDeviceEnumerator` | `EnumAudioEndpoints` / `GetDefaultAudioEndpoint` / `GetDevice` / `RegisterEndpointNotificationCallback` / `UnregisterEndpointNotificationCallback` | 拿默认 render 端点；通知（可选，阶段二） |
| `IMMDevice` | `Activate` / `OpenPropertyStore` / `GetId` / `GetState` | `Activate(IID_IAudioClient)`；`GetId` 用于检测默认设备变化 |
| `IPropertyStore` | `GetValue` / `SetValue` / `Commit` | `PKEY_Device_FriendlyName`（设置页显示设备名，可选） |
| `IAudioClient` | `Initialize` / `GetBufferSize` / `GetStreamLatency` / `GetCurrentPadding` / `IsFormatSupported` / `GetMixFormat` / `GetDevicePeriod` / `Start` / `Stop` / `Reset` / `SetEventHandle` / `GetService` | 建流、取格式、启停 |
| `IAudioCaptureClient` | `GetBuffer` / `ReleaseBuffer` / `GetNextPacketSize` | 读包 |
| `IAudioEndpointVolume`（可选） | `GetMute` / `SetMute` / … | 只读静音状态做提示 |

Win32 侧：`CoCreateInstance`（`CLSID_MMDeviceEnumerator`）、`CoInitializeEx`/`CoUninitialize`、
`CoTaskMemFree`（`GetMixFormat` 返回的 `WAVEFORMATEX*` 必须由调用方释放）、
`CreateEvent`/`WaitForSingleObject`/`CloseHandle`。结构体：
`WAVEFORMATEX`（18 字节，注意 `cbSize` 与 `WAVE_FORMAT_EXTENSIBLE` 的 `WAVEFORMATEXTENSIBLE` 变长尾部）、
`PROPVARIANT`（只读友好名时用，注意 `PropVariantClear`）。

**格式处理**：`GetMixFormat` 通常给 `WAVE_FORMAT_EXTENSIBLE` + `KSDATAFORMAT_SUBTYPE_IEEE_FLOAT`（32f），
但必须同时支持 `WAVE_FORMAT_PCM` 16/24/32 与 `WAVE_FORMAT_EXTENSIBLE` 的 PCM 子格式；
声道数 >2 时只取前两声道（或按 `dwChannelMask` 下混），据此算 `frameSize = nChannels * wBitsPerSample/8`。
**每次都要用 `GetBufferSize` 得到的真实帧数**，不能假设 1024。

### 3.4 进程级回环（可选，不建议现在做）

Win10 2004+ 支持**进程级回环**（`ActivateAudioInterfaceAsync` 本身 Win8 就有，
进程回环需要 `AUDIOCLIENT_ACTIVATION_PARAMS`，见
[Application loopback audio sample](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/)），
可以只采某个进程树的声音。它需要实现 `IActivateAudioInterfaceCompletionHandler` 回调、处理虚拟设备激活，
代码量翻倍，且「系统音频」这个需求本来就要全部混音。**留作后续可选**：只在用户选择「只看某个播放器」时才需要。

## 4. FFT 与频谱整形

> 仓库里没有现成的 FFT / 频谱 / 音频采集代码（全局搜 `FFT`/`WASAPI`/`IAudioClient` 只命中
> `ChatCard` 的 `Uri.IsLoopback` 与网卡名黑名单里的 "loopback"，与此无关）。这部分要从零写，
> 但它是**纯托管、可单测**的，风险最低。

### 4.1 算法

- **radix-2 Cooley–Tukey**，实数输入用「打包成复数」技巧或直接补零到 2 的幂；1024/2048 点足够
  （48 kHz 下 2048 点 = 42.7 ms 窗，频率分辨率 23.4 Hz）。
- 窗函数：Hann（默认）/ Hamming / Blackman-Harris（可选）。窗表按 size 缓存，`double[]` 预计算。
- 幅度：`magnitude = sqrt(re²+im²) / (size/2)`，转 dB `20*log10(max(mag, 1e-9))`，
  再映射到 `-90…-20 dB → 0…1`（与示例的 `minDecibels/maxDecibels` 对齐）。
- 频段：对数映射 `f0 = 20 * (maxF/minF)^(i/count)`，每段取 bin 区间**最大值**（示例同款），
  50–72 段足够；低于 20 Hz / 高于 `sampleRate/2` 的 bin 丢弃。
- 平滑：一阶低通（攻击/释放双 tau），峰值保持 + 线性下落；全部在**分析侧**做，
  视图只读归一化后的 `float[bands]`，这样 UI 掉帧不会改变频谱观感。
- 波形：取最近 2048 个采样点，按 256 点重采样（示例用线性插值），做同样的平滑。

### 4.2 成本估算

| 项 | 估算 | 说明 |
| --- | --- | --- |
| 2048 点 FFT | < 0.1 ms/帧 | 22k 次蝶形运算，单核 3 GHz 上可忽略 |
| 频段聚合 + 平滑 | < 0.05 ms/帧 | 192 段 × 取 max |
| 拷贝/格式转换（每包） | 每 10 ms 包约 1–8 KB，`Marshal.Copy` 或 `Buffer.BlockCopy` | 只有采集线程做 |
| CPU 总量 | **单核 < 0.5%**（30 fps，2048 点） | 远低于毛玻璃兼容路径的 8–41% |
| WPF 绘制 | 48–72 根柱的 `DrawingContext.DrawRectangle`，30 fps | 冻结画刷 + 复用 `StreamGeometry`，无明显 GC |

`--perf` 现有探针可加两项计数：`AudioFrames`（每秒包数）、`FftMs`（最近一次 FFT 耗时），
用来验收「静置时不跑 FFT」。

## 5. 最小架构

```text
src/UiKit/Audio/                     ← 新目录（UiKit：可复用、不依赖宿主）
  WasapiInterop.cs                   ← COM 接口 + 结构体 + 常量（纯声明，~200 行）
  AudioCaptureService.cs             ← 专用 STA 线程 + 事件/超时循环 + 设备重建 + 释放
  AudioFormatConverter.cs            ← float32 / PCM16 / PCM24 / 多声道 → 单声道 float[]
  SpectrumAnalyzer.cs                ← FFT + 窗 + dB + 对数频段 + 平滑/峰值（纯托管，可单测）
  AudioVisualizerSettings.cs         ← Extras DTO（public 字段 + Normalize/Clone）
  AudioVisualizerView.cs             ← WPF 控件：OnRender 画三种模式（纯展示，NeedsMouseInput=false）
src/Plugins/AudioVisualizer/          ← 新插件（与 Media 同构）
  AudioVisualizerCard.cs             ← RichCardModuleBase + ICardSettingsModule + ICardEditorSection
                                       + ICardSummary + ICardStyleAware + ICardScreenshotProvider
  AudioVisualizerCardSettingsView.xaml(.cs)  ← 用 CardSettingsForm 拼设置区块
  manifest.json                      ← id=builtin.audio-visualizer，apiVersion=2，contractsVersion=当前
  MirrorpondHUD.Cards.AudioVisualizer.csproj
```

> 放 UiKit 而不是 Contracts：Contracts 不得反向依赖 WPF 之外的实现，且这是可复用控件+服务；
> 放 UiKit 与 `Media`（`WaveOutPlayer`/`CardMediaView`）同层，**测试工程可经宿主项目间接引用**（`tests/MirrorpondHUD.Tests`）。

### 5.1 线程边界

```text
[STA 采集线程]                         [UI 线程]
CoInitializeEx(APARTMENTTHREADED)
  loop:
    WaitForSingleObject(stopEvent, 100ms)
    GetNextPacketSize / GetBuffer / ReleaseBuffer
    格式转换 → float[] → 写环形缓冲
    （可选）每 2–3 个包做一次 SpectrumAnalyzer.Push(samples)
    发布：Volatile.Write(ref _latest, new FrameSnapshot(bands, wave, rms, seq))
                                     ← 视图在 CompositionTarget.Rendering 里
                                        读 _latest（只读引用，无锁、无分配）
```

- **绝不**把 COM 指针或 `byte[]` 共享给 UI 线程：只发布**不可变快照对象**（`FrameSnapshot`，字段全 readonly）。
- UI 线程只做「取快照 → 计算插值/动画 → `InvalidateVisual`」，不碰原生。
- 视图未挂到可视树 / 卡片隐藏时，通过 `OnVisibilityChanged` 让服务 `Pause()`（停止读包，流保留或整条停掉，二选一，
  建议整条停掉省电，恢复时重建——反正重建成本 < 30 ms）。**先停，再析构**。
- 单例还是每卡一个？**每张卡一个 `AudioCaptureService`** 太贵（一个 echo 取消流）。
  建议宿主/静态 `AudioCaptureHub` 共享一条流，多个视图各自订阅；只有第一张卡创建、最后一张卡释放
  （引用计数 + `Interlocked`）。这与 `GlassFeed` 的 `Live` 列表是同一模式。

### 5.2 生命周期与释放（照抄 `WaveOutPlayer`/`FfmpegPlayer` 的纪律）

1. 字段：`volatile bool _stop`、`int _run`（代次）、`Thread _thread`、`Thread _handoffThread`（Join 超时后的收尾所有者）。
2. `Start()`：`if (Interlocked.CompareExchange(ref _run, gen, 0) != 0) return;` 创建线程；
   线程入口先 `CoInitializeEx`，`finally` 里 `CoUninitialize`。
3. `Stop()`：`_stop = true;` 先 `SetEvent(stopEvent)` 唤醒，再 `Join(500)`。
   **超时不得在 UI 线程继续等**：把 COM 释放权交给采集线程（它自己 `finally` 释放），
   调用方只记录 `_handoffThread`，下次 `Start` 前检查它是否还活着（`WaveOutPlayer.cs:169-178` 同款）。
4. 所有回调里第一句校验 `_run == 本地捕获的代次 && !_stop`，旧代晚归直接丢弃、不报假失败（§6.3）。
5. 释放顺序：`Stop` 流 → `Release` `IAudioCaptureClient` → `IAudioClient` → `IMMDevice` → `IMMDeviceEnumerator`，
   全部走 `SafeRelease.Run(() => Marshal.Release(p), "IAudioClient")`（`src/Contracts/Core/SafeRelease.cs:12`）。
6. `Dispose()` 幂等（`Interlocked.Exchange`），可重复调用不抛。

### 5.3 失败可见

| 失败 | 处理 |
| --- | --- |
| 无默认 render 设备（`E_NOTFOUND`） | `LogThrottle.Failure("没有可用的播放设备")`；卡片显示「无播放设备」 |
| `Initialize` 失败（含 `E_DEVICE_IN_USE`/`E_UNSUPPORTED_FORMAT`） | 记 HRESULT，退避重建；卡片状态行显示原因 |
| `AUDCLNT_E_DEVICE_INVALIDATED` | `LogThrottle` 状态转移「设备已失效，正在重建」→ 成功时记恢复 |
| 连续 N 次 `GetBuffer` 失败 | 停流 → 重建；同一状态只记一条 |
| 采样格式不支持 | 退回 PCM16 直读（不做浮点），并记一条 Warn（降级原因必须进日志，§5） |
| 独占模式（长时间 `BUFFER_EMPTY`） | 不算失败：UI 显示「无音频数据（可能被独占）」，15 s 后只记一条 Debug |

## 6. 降级方案（若 WASAPI 成本超预算）

| 方案 | 能做什么 | 代价 / 取舍 |
| --- | --- | --- |
| **A. 演示信号（推荐先做）** | 三模式渲染、设置项、动画全部可验收；`DemoSignal` 生成音乐般的包络 | 不是真音频；但**零风险**，能先把 UI/设置/性能全部落地 |
| **B. 麦克风回环** | 用 `IAudioClient` 捕获默认**输入**设备（同一套代码，`eCapture` + 无 `LOOPBACK` 标志） | 能听见环境声；需要麦克风权限；不是「系统声音」 |
| **C. 立体声混音（Stereo Mix）** | 传统 `waveIn`/WASAPI 捕获设备 | 多数机器默认禁用，名字不统一，不可靠（官方文档明确列为劣势） |
| **D. 复用网页项目** | 卡片内嵌 WebView2 / 起本地 SSE 服务 | WebView2 非零依赖（运行时依赖 Edge）；卡片不能透明叠加；**不推荐** |
| **E. 只做电平表** | `IAudioMeterInformation::GetPeakValue`（会话级峰值） | 实现 30 行，但只有一根柱子，没有频谱 |
| **F. 进程级回环** | 只采某个进程 | 见 §3.4，成本翻倍，不建议第一阶段 |

建议：**A 先落地 → 真机验证 §3.2 的四个边界 → 再做 WASAPI**。如果 WASAPI 在目标机器上不可行，
A+B 已经是一张可用的卡片（用户可切「演示 / 麦克风」）。

## 7. 「精简设置」字段表

原则：**保留「影响观感」的，删掉「由宿主决定」的**。颜色一律走主题令牌或 `CardColorPicker` 的
`#AARRGGBB`；布局交给卡片自身尺寸与 `StyleSettings`。

### 7.1 保留（18，含新增 `Source`）

| 键 | 类型 | 默认 | 范围 | 说明 / 来源 |
| --- | --- | --- | --- | --- |
| `Mode` | enum | `Bars` | Bars/Wave/Radial | 三选一（分段控件） |
| `Source` | enum | `System` | System/Demo/Microphone | **新增**：降级与调试入口 |
| `BarCount` | int | 48 | 8–128 | 示例 72；卡片更小，48 合适 |
| `Gap` | int | 26 | 0–88 | 柱间距百分比 |
| `MinFreq` | int | 30 | 20–2000 | Hz |
| `MaxFreq` | int | 16000 | 200–20000 | Hz，需 `≤ sampleRate/2` |
| `Scale` | enum | `Log` | Log/Linear | 频段映射 |
| `Sensitivity` | double | 1.35 | 0.2–5 | 增益 |
| `Tilt` | double | 0.18 | -0.8–2 | 高频倾斜补偿 |
| `Smoothing` | int | 55 | 0–95 | 攻击/释放时间 |
| `NoiseFloor` | int | 4 | 0–50 | 噪声门（百分比） |
| `MinHeight` | int | 1 | 0–40 | 静音时的最小可见高度 |
| `MirrorX` | bool | false | — | 左右对称（bars） |
| `MirrorY` | bool | false | — | 倒影（bars/wave） |
| `PeakCaps` | bool | true | — | 峰值帽 |
| `PeakFall` | int | 16 | 2–80 | 峰值下落速度 |
| `Round` | int | 40 | 0–100 | 圆角（bars） |
| `LineWidth` | double | 3.5 | 0.5–20 | 线宽（wave/radial） |

### 7.2 保留但改名/合并（4）

| 键 | 说明 |
| --- | --- |
| `ColorMode` | 保留 `Gradient/Solid/Level`；**删掉 Rainbow**（主题里已有强调色，彩虹与整体风格冲突） |
| `Color1/2/3` | 合并为「主色 / 次色 / 高亮」三色，默认取 `ThemeResolver` 的 `Accent`/`Border`/`Foreground`，用户改了才落盘 |

### 7.3 删除（16）

`areaWidth`、`areaHeight`、`alignX`、`alignY`、`opacity`、`bgColor`、`bgOpacity`、`showStatus`、
`spinSpeed`（环形旋转改为固定 8°/s，或做成 `RadialSpin` 布尔「缓慢旋转」）、
`innerRadius`（固定 28%）、`rainbowSaturation`、`rainbowLightness`、`hueDrift`、
`waveScale`（固定 100）、`waveFill`（固定 true）、`peakColor`（取主题前景）。

> 计数核对：示例 37 个字段 = 保留 21（§7.1 中来自示例的 17 个 + §7.2 的 1 个枚举 + 3 个颜色）+ 删除 16；另有 1 个新增字段 `Source`。

> `opacity/圆角/投影` 已由 `StyleSettings`（`backgroundOpacity`/`CornerRadius`/`Shadow`）统一控制，
> 卡片再暴露就是「双真相」——这是历史上 `Acrylic/Glass` 双套参数被清理的原因。

### 7.4 建议的 Extras DTO

```csharp
public sealed class AudioVisualizerSettings
{
    public string Mode = "Bars";          // Bars / Wave / Radial
    public string Source = "System";      // System / Demo / Microphone
    public int BarCount = 48;
    public int Gap = 26;
    public int MinFreq = 30;
    public int MaxFreq = 16000;
    public string Scale = "Log";
    public double Sensitivity = 1.35;
    public double Tilt = 0.18;
    public int Smoothing = 55;
    public int NoiseFloor = 4;
    public int MinHeight = 1;
    public bool MirrorX;
    public bool MirrorY;
    public bool PeakCaps = true;
    public int PeakFall = 16;
    public int Round = 40;
    public double LineWidth = 3.5;
    public string ColorMode = "Theme";     // Theme / Solid / Level
    public string Color1 = "";             // 空 = 用主题 Accent
    public string Color2 = "";
    public string Color3 = "";

    public AudioVisualizerSettings Clone() => (AudioVisualizerSettings)MemberwiseClone();
    public void Normalize() { /* Clamp / 枚举归一化，参考 MediaSettings.Normalize */ }
}
```

卡片侧：`const string SettingsKey = "audio";` + `config.ExtrasAs<AudioVisualizerSettings>("audio")`
（与 `MediaCard.cs:115-121` 同款）。设置区块用 `CardSettingsForm` 的
`AddSegmented/AddSlider/AddToggle/AddColor/AddNumber`（见 `docs/guides/ui-control-catalog-UiKit控件速查表.md:80`），
不要手摆 `Grid`。

## 8. 分阶段实现建议

| 阶段 | 内容 | 验收 | 风险 |
| --- | --- | --- | --- |
| **P1（1–2 天）** | `SpectrumAnalyzer` + `AudioVisualizerView` + `DemoSignal` + 设置区块 + 插件骨架 | `--screenshot-cards` 能看到三模式；`--perf` 里 FFT 计数稳定；`TestRunner` 覆盖 log 频段/窗函数/平滑 | 无（纯托管） |
| **P2（2–3 天）** | `WasapiInterop` + `AudioCaptureService`（STA 线程、事件+超时、格式转换、设备重建） | 真机播放音乐 → 柱状随声音动；拔掉 USB 耳机 → 自动切到新默认设备；系统静音/独占模式有明确状态 | 中：COM 线程与设备失效 |
| **P3（1 天）** | `AudioCaptureHub` 引用计数、暂停/恢复、`--selftest` 段（无设备时返回「跳过」而非失败）、文档同步 | 多卡只开一条流；退出无残留线程 | 低 |
| **P4（可选）** | 进程级回环 / 麦克风选择 / 设备下拉框 | 设置页可选设备 | 高（ActivateAudioInterfaceAsync） |

**门禁**（按更新后的 `AGENTS.md`）：`dotnet build -c Release` 0/0 → `--selftest --isolated` 0 →
`dotnet run --project tests\TestRunner` → `--screenshot-cards`。纯逻辑（FFT/频段/平滑）必须进 `tests/`，
不要只靠截图。

## 9. 风险清单

| # | 风险 | 概率 | 影响 | 缓解 |
| --- | --- | --- | --- | --- |
| R1 | COM 线程模型踩坑（STA/MTA、跨线程 Release、消息泵缺失导致死锁） | 中 | 高：卡死/崩溃 | 全部 COM 只在一条专用 STA 线程；不做跨线程 Release；`Join(500)` + 收尾权移交 |
| R2 | 无音频时事件不触发 → 波形冻结 | 高 | 中 | 超时轮询 + 注入静音 + 1.6 s 清零（照抄示例） |
| R3 | 设备热插拔/默认设备切换 | 高 | 中 | 轮询 `GetId` 或 `IMMNotificationClient` + 退避重建 |
| R4 | 独占模式 / 系统静音下「没数据」被误报为故障 | 中 | 低 | 状态文案区分「无数据」与「失败」；只记 Debug |
| R5 | 多卡各开一条回环流 | 中 | 中（CPU/内存翻倍） | `AudioCaptureHub` 引用计数共享 |
| R6 | ARM64 上 COM 声明/结构体布局错 | 低 | 高 | 全部 `IntPtr`/`uint`；`WAVEFORMATEX` 用 `Pack=1` 或显式 `Size=18`；真机冒烟 |
| R7 | 采样格式差异（24-bit / 5.1 / 48k vs 44.1k） | 中 | 中 | 按 `GetMixFormat` 动态解析 + 转换器单测 |
| R8 | 回环受端点音量/静音影响（文档未说明） | 未知 | 低 | 只影响幅度；UI 提示「系统已静音」；**待实测** |
| R9 | WPF 30 fps 重绘导致 GPU/CPU 上升 | 低 | 低 | 冻结画刷、复用几何、`ReduceMotion` 一票否决、隐藏时停表 |
| R10 | 隐私：卡片会暴露「正在播放什么」 | 低 | 低 | 只显示频谱不显示曲名；设置里明确说明「只读本机混音，不上传」 |

## 10. 结论

1. **技术上完全可行**：WASAPI 回环是唯一「系统音频」正解，接口文档化、零依赖可实现；
   FFT 与整形是纯托管代码，成本极低。
2. **真正的工程量在边界**：无音频、独占、静音、热插拔、COM 线程——这五点决定成败，
   而它们都可以用「超时轮询 + 退避重建 + 状态文案」这套既有纪律覆盖。
3. **不建议一次做完**：先 P1（演示信号 + 三模式 + 设置），把 UI/设置/性能验收掉；
   再用 P2 接真音频。这样即使 WASAPI 在个别机器上不可用，卡片仍然可用（演示/麦克风降级）。
4. **不要引入 NAudio**：为了 ~500 行声明引入一个第三方音频栈，违背项目「零生产 NuGet」的既定约束，
   也把 x64/ARM64 与 AOT 的复杂度转嫁给外部库。

## 11. 参考

- [Loopback Recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)
- [AUDCLNT_STREAMFLAGS_XXX Constants](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audclnt-streamflags-xxx-constants)
- [IAudioClient::Initialize](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize)
- [IAudioCaptureClient::GetBuffer](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiocaptureclient-getbuffer)
- [\_AUDCLNT_BUFFERFLAGS](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/ne-audioclient-_audclnt_bufferflags)
- [Application loopback audio sample](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/)
- 示例工程：`samples/audio-visualizer-web`（`public/app.js`、`public/visualizer.js`、`public/settings.js`、`config.json`）
- 仓库内对照：`src/UiKit/Media/WaveOutPlayer.cs`（线程/收尾范式）、`src/Plugins/Media/MediaCard.cs`（富内容卡骨架）、
  `src/Contracts/Core/SafeRelease.cs`、`src/Contracts/Core/LogThrottle.cs`、`docs/guides/ui-control-catalog-UiKit控件速查表.md`
