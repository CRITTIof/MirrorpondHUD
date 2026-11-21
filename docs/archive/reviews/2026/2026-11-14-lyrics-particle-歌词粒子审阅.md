# 歌词粒子聚字审阅（2026-11-14，release/2.48）

**只读审阅**：未修改任何产品文件、未提交。审阅期间工作树被并行修改（`LyricsCard.cs` 从 689 行变为 764 行），行号以本报告标注的**审阅快照**为准；落盘时 `ParticleTextSampler.cs` / `CardParticleText.cs` 已被修复改动更新（见文末「快照与行号锚定」）。

## 范围

| 文件 | 行数 | 审阅快照 sha1 |
|---|---|---|
| `src/UiKit/CardParticleText.cs` | 188 | `b47a01e1103c` |
| `src/UiKit/ParticleField.cs` | 124 | `2585886cf9c4` |
| `src/UiKit/ParticleTextSampler.cs` | 142 | `0a100130a6db` |
| `src/Plugins/Lyrics/LyricsCard.cs`（粒子接入段） | 764 | `9de3a0d7347e` |
| 对照：`src/Ui/ParticleTextLayer.cs` | 1148 | `492cf0f89ebd` |

快照：`HEAD 28efec5`（分支 `release/2.48`）。

## 探针

`.tmp/lyrics-probe/`（`.gitignore` 第 55 行已排除；**链接真实产品源码** `ParticleTextSampler.cs` / `ParticleField.cs` / `CardParticleText.cs` + 一个 `MirrorpondHUD.Core.Log` 桩，测到的就是产品代码行为）：

```bat
dotnet run --project .tmp\lyrics-probe -c Release
```

八组实验：① `RenderTargetBitmap.Render` 累加性；② 真实采样器跨句复用；③ RTB 缓存键与 DPI；④ `Window.Hide()` 是否触发 `Unloaded`；⑤ TextBlock(Display) vs FormattedText(Ideal/Display) 换行与墨迹框；⑥ `CardParticleText` 状态机；⑦ 标点行可达性；⑧ 连续 6 句幽灵点比例 / 分配 / 长句耗时。

## 结论摘要

| 级别 | 编号 | 一句话 |
|---|---|---|
| P0 | P0-1 | 采样位图跨句复用但从不 `Clear()`，连续 6 句实测 28–47% 粒子目标是历史歌词 |
| P1 | P1-1 | FormattedText 用 Ideal、TextBlock 继承 Display，收敛瞬间文字位移 3.6 DIP / 0.4 DIP |
| P2 | P2-1 | 隐藏卡片不触发 `Unloaded`，200ms SMTC 轮询与粒子继续；await 后不复检 `_disposed` |
| P2 | P2-2 | RTB 缓存键缺 DPI scale，同 64px 桶跨 DPI 时目标压缩 0.661×（生产概率低） |
| P2 | P2-3 | 极端长句采样 UI 线程 11ms；`wanted=900` 每行 74KB 托管分配 |

---

## P0

### P0-1 采样位图跨句复用但从不 Clear → 每句粒子目标混入历史歌词

- **位置**：`src/UiKit/ParticleTextSampler.cs:70-82`（复用 `_rtb` 直接 `Render`，无 `Clear()`）、`:132-141`（`EnsureBitmap` 只在 64px 对齐尺寸变化时重建）；`src/UiKit/CardParticleText.cs:35`（`readonly ParticleTextSampler _sampler = new()`，随卡片视图存活）、`:145-149`（`Reset()` 只清粒子场）。
- **复现**（探针第 1/2/8 组，真实采样器）：

```
第 1 组（裸 RTB）：第一轮 ink L=0 T=4 R=56 B=18 N=474
                   第二轮后全图 N=1042，左半区(旧字位置) N=474 → 旧字形仍在

第 2 组（真实采样器，同宽 320）：A 1534 点；复用到 B 后 1864 点，
                   其中 866 点不属于 B（46.5%）；全新实例 B=998 点；
                   对 _rtb 反射调用 Clear() 后重采：998 点、幽灵 0

第 8 组（连续 6 句，396 DIP / 125%）：
  句1 2767 点 幽灵 0 (0%)     句4 4017 点 幽灵 1905 (47.4%)
  句2 3346 点 幽灵 1115 (33.3%)  句5 4105 点 幽灵 1863 (45.4%)
  句3 3822 点 幽灵 1085 (28.4%)  句6 4176 点 幽灵 1754 (42.0%)
```

- **为什么**：`RenderTargetBitmap.Render` 是**累加**的（探针第 1 组直接证明；宿主实现 `src/Ui/ParticleTextLayer.cs:776-778` 早已注释「必须 Clear：RenderTargetBitmap.Render 是累加的」并调用 `_rtb.Clear()`）。歌词每句都以 `(0,0)` 画进同一张按 64px 对齐的位图，同宽、行数不变时桶不变 → 位图永不重建，历次歌词墨迹逐句叠加。候选点从这里取，洗牌只改变"取哪些"，不改变"幽灵占比"。
- **触发条件**：任意第二句歌词（同宽单行即命中；1–2 行内 64px 高度桶通常相同）。
- **影响**：从第 2 句起约 1/3–1/2 粒子收敛到上一句/前几句笔画的位置，收敛形状是"当前行 + 重影"；因为 `Reset()` 不清采样器，**换歌也不自愈**，只有重建卡片视图（改设置触发重建）才恢复。用户可见、无日志。
- **修复建议**：

```csharp
// ParticleTextSampler.TrySample，Render 之前（一行）
_rtb.Clear();
_rtb.Render(visual);
```

  可选：给 `ParticleTextSampler` 增加 `Reset()` 置空 `_rtb/_pixelWidth/_pixelHeight`，并在 `CardParticleText.Reset()`（换歌）里调用；有了逐次 `Clear()` 后这不是正确性必需，只是内存/语义更干净。
  取舍：`Clear()` 每次多一次全位图清零（2M 像素预算下最大 8MB，实际单行约 30–60KB），远低于重建 RTB；这是宿主已经采用的写法。
- **置信度**：**确定**（真实产品代码 + 像素级复现 + Clear 后归零）。

---

## P1

### P1-1 FormattedText 用默认 Ideal，而 TextBlock 继承 OverlaySurface 的 Display → 收敛瞬间文字相对粒子位移

- **位置**：`src/UiKit/ParticleTextSampler.cs:42-52`（`new FormattedText(...)` 未传 `TextFormattingMode`，默认 Ideal）；`src/Plugins/Lyrics/LyricsCard.cs:273-282`（`_current` 与粒子同格）、`:687-719`（换行时隐藏文字）；`src/Ui/OverlaySurface.cs:191`（`TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display)` 向下继承到富内容）。
- **复现**（探针第 5 组，`PixelsPerDip=1.25`，文本"我们越过山丘看见海 风从很远的地方吹来 把所有的名字都吹散在夜里"，宽 396）：

```
TextBlock : 高 49.6 DIP；墨迹框 L=0 T=5 R=493 B=59（px）= (0,4)-(394.4,47.2) DIP
Ideal     : 墨迹框 L=0 T=4 R=488 B=57        ← 采样器走这条
Display   : 墨迹框 L=0 T=5 R=493 B=59        ← 与 TextBlock 逐像素一致
采样器实测: 墨迹框 (0.4,3.6)-(390.8,46) DIP
→ 右边缘差 3.6 DIP、上边缘差 0.4 DIP；单行高 Ideal 24.13 vs Display 24.8（0.67 DIP/行）
换行分叉：宽度 300–420（步长 2）共 61 个，TextBlock 与 Ideal 行数不一致 0 次（潜在，不是本次实测现象）
```

- **为什么**：粒子层采样用 `MaxTextWidth=width` 自己重排一遍，但模式用 Ideal；屏幕上显示的是继承 Display 的 TextBlock。两者字宽（累计约 0.1 DIP/字）与行高不同：长行末尾偏差最大，多行歌词越往下越偏。文字在动画期间是 `Hidden`，所以过程看不出来，**`Settled` 后清晰文字出现时相对粒子收敛位置跳一下**。
- **触发条件**：任意长度超过 ~10 字的歌词；多行（换行后的行）更明显。
- **影响**：收敛瞬间 1–4 DIP 的横向/纵向跳变（125% 下约 1–5px），行数与 `TextSize` 越大越明显。不影响功能，属观感缺陷。
- **修复建议**：把继承到的 mode 传进采样器：

```csharp
// CardParticleText.Play
TextFormattingMode mode = TextOptions.GetTextFormattingMode(this);   // 继承自 OverlaySurface = Display
_sampler.TrySample(text, ..., mode, ...);

// ParticleTextSampler.TrySample
var formatted = new FormattedText(..., null, mode, dpi.PixelsPerDip) { MaxTextWidth = width };
```

  更彻底（宿主同款）：直接 `RenderTargetBitmap.Render(实际 TextBlock)` 采样，天然消除字体度量 / 行高 / Padding / 对齐整类偏差（宿主 `src/Ui/ParticleTextLayer.cs:735` 就是这样采 `TextCanvas`）。
  取舍：改公共签名需评估 UiKit 的插件 ABI（AGENTS §4.5），但该采样器是 2.48 新增、暂无插件消费者；渲染 TextBlock 需要它在可视树中且已布局，时序上要放在 `Hidden` 之前（当前顺序正好满足）。
- **置信度**：**确定**（墨迹框实测）。

---

## P2

### P2-1 隐藏卡片后 200ms 定时器/粒子仍在工作；await 回来后不复检 `_disposed`

- **位置**：`src/Plugins/Lyrics/LyricsCard.cs:322-332`（只在 `Loaded`/`Unloaded` 启停）、`:344-462`（`Tick`）、`:446`（两处 `await` 之后直接 `UpdateLine`）；`src/Ui/OverlayController.cs:573-590`（隐藏走 `OnVisibilityChanged(content,false)` + `Window.Hide()`）；`src/Contracts/Cards/RichCard.cs:50`（默认空实现，LyricsCard 未覆盖）。
- **复现**（探针第 4 组）：

```
Show                   Loaded=1 Unloaded=0
Hide                   Loaded=1 Unloaded=0     ← 隐藏不卸载
Visibility=Hidden      Loaded=1 Unloaded=0
Content=null           Loaded=1 Unloaded=1
Content=grid 重挂       Loaded=2 Unloaded=1
```

- **为什么**：`Window.Hide()` 不触发 `Unloaded`，LyricsCard 又没有 `OnVisibilityChanged` 覆盖，于是 `_timer` 继续每 200ms 走 SMTC（`GetCurrentSession`/`GetTimelineProperties`，每 3s `TryGetMediaPropertiesAsync`），换行时仍会采样并起播粒子（窗口不可见，纯浪费）。另一个窗口：`Tick` 在 `await`（`:358`、`:387`）之后不再检查 `_disposed`，若卸载发生在 await 期间，回来仍会 `Play` 并在已卸载元素上重启 33ms 定时器（约 200ms 后自行收敛，有界，但违背「卸载即停」）。
- **触发条件**：隐藏整个叠层 / 隐藏歌词卡（热键常驻场景）；或在 SMTC 请求期间卸载卡片。
- **影响**：隐藏时持续 WinRT 查询与 UI 更新，笔记本电池/CPU 上可感；await 竞态是有界的小泄漏，不崩溃。
- **修复建议**：

```csharp
// LyricsCard（覆盖富卡可见性回调；宿主 HideCard 已在 Hide 前调用）
public override void OnVisibilityChanged(FrameworkElement content, bool visible)
{
    if (visible) { if (!_disposed) _timer.Start(); }
    else { _timer.Stop(); _particle.Stop(); _current.Visibility = Visibility.Visible; }
}
// Tick：await 之后、UpdateLine 之前
if (_disposed) return;
```

  取舍：隐藏期间暂停后，重新显示时需立即 `Tick()` 一次补上进度（否则最多 200ms 的陈旧显示）；`_particle.Stop()` 不发 `Settled`，所以必须自己把 `_current` 恢复可见。
- **置信度**：机制**确定**（探针）；耗电量级**待实测**。

### P2-2 RTB 缓存键缺 DPI scale：同 64px 桶、不同 DPI 时复用旧位图，目标整体压缩

- **位置**：`src/UiKit/ParticleTextSampler.cs:40`（`scale = dpi.DpiScaleX`）、`:57-58`（像素尺寸 = `width*scale`）、`:105`（坐标反算 `/scale`）、`:132-141`（`EnsureBitmap` 只比较 `_pixelWidth/_pixelHeight`）。
- **复现**（探针第 3 组）：

```
scale=1.0 w=200 → 分配 256×64
scale=1.5 w=170 → 仍是 256×64（未重建，因为 200→256、255→256 同桶）
复用 vs 全新：X 范围 37.7 vs 57.0，宽度比 0.661 ≈ 1/1.5
```

- **为什么**：位图按创建时的 `96*scale` DPI 光栅化；复用旧位图却用新 `scale` 反算坐标 → 1 DIP 对应的像素数不一致，整句粒子按比例缩放。宿主已把 scale 纳入缓存键并注释了后果（`src/Ui/ParticleTextLayer.cs:749-758`）。
- **触发条件**：跨显示器 DPI 变化且对齐后像素尺寸仍落在同一 64px 桶；或 `MaxSamplePixels` 降采样使 `scale` 变化而桶不变。歌词卡宽度固定 DIP（330–420），跨屏时 64px 桶通常变化，**生产命中概率低**。
- **影响**：命中时整句粒子错位（最大可到文字宽度的 1/3）；不命中时无影响。
- **修复建议**：

```csharp
double _rtbScale = 1.0;
if (_rtb is null || _pixelWidth != quantumWidth || _pixelHeight != quantumHeight
    || Math.Abs(_rtbScale - scale) > 1e-6)
{
    _rtb = new RenderTargetBitmap(quantumWidth, quantumHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
    _pixelWidth = quantumWidth; _pixelHeight = quantumHeight; _rtbScale = scale;
}
// 坐标反算用 _rtbScale（创建位图时的真实 DPI），不要用本次 scale
points.Add(new Point((x + 0.5) / _rtbScale, (y + 0.5) / _rtbScale));
```

  取舍：`_rtbScale` 与 `scale` 分开后，降采样路径也必须同步更新，二者不能混用；这是宿主已验证的写法。
- **置信度**：机制**确定**（探针）；生产触发概率低。

### P2-3 极端长句采样在 UI 线程同步执行；候选 List 每行新分配

- **位置**：`src/UiKit/ParticleTextSampler.cs:31-130`（两遍全像素扫描 + RTB 渲染 + 候选收集）、`:97`（`new List<Point>(Math.Min(ink, MaxCandidatePoints))` 未池化）；`src/UiKit/CardParticleText.cs:108-112`（在 UI 线程 `Play` 内同步调用）。
- **复现**（探针第 8 组）：

```
连续 6 句每行托管分配：56.3 / 63.8 / 66.8 / 68.2 / 69.3 KB（首句 176KB 含 JIT）
wanted=900 时每行 ≈ 74.2KB（候选 List 容量按 ink 数，上限 4 万点=640KB）
156 字 / 840DIP / 200%：TrySample 11.0ms（点数 900，UI 线程同步）
```

- **为什么**：像素预算 200 万 → 单次最多两遍 200 万像素扫描 + 一次 RTB 渲染 + List 增长；普通歌词行（<40 字）像素量约为长句的 1/30–1/60，影响很小。30fps 绘制（≤900 个 `DrawRectangle`/帧）与宿主 3000 点同量级，不是瓶颈。
- **触发条件**：一行内含大量文字（翻译/整段）且高 DPI；普通歌词行不会触发。
- **影响**：换行瞬间 UI 线程停顿（极端 11ms，普通 <1ms）；GC 压力可忽略（每句几十 KB，句间隔秒级）。
- **修复建议**：候选 List 提为字段复用（`_points.Clear()`，宿主 `_candidates` 即此写法）；容量按当前像素面积夹住而不是 `ink` 上限；不必为此把采样搬到后台（RTB/FormattedText 需要 UI 线程，收益有限）。
- **置信度**：**确定**（数字实测）；是否值得做取决于是否出现长句歌词。

---

## 已验证、判定为非问题

- **`Visibility=Hidden` 的布局假设正确**：探针第 6 组，Hidden 前后 `ActualWidth` 均为 396；`CardParticleText.cs:47-49` 的注释成立（Hidden 保留布局，Collapsed 才会让宽度归零）。这也解释了为什么 `_current` 隐藏后粒子层仍能量到宽度。
- **卸载/停表**：`Unloaded → Stop()` 不发 `Settled`，LyricsCard 自己恢复 `_current.Visible`（`:325-332`）；`Finish`/`Stop`/`Unloaded` 三处都停表，无定时器泄漏（探针第 6 组）。
- **无 `Settled` 代次问题**：状态是同步替换，快速连续三次 `Play` 只产生 1 次 `Settled`、无重复/丢事件（探针第 6 组）；`Settled` 在 UI 线程触发。
- **标点行**：`.` / `。` / `♪` / `··` 均返回 `Animated`（采样点 ≥8），因此「`Play` 返回 `Unavailable` 时旧粒子继续画」在本轮未复现，不列为问题；`Unavailable` 的实际触发面仅剩异常 / 空墨迹 / 宽度 <8。
- **边界正确**：`_title` / `_next` / `_time` / `_status` / `_metaFooter` 都是独立 `TextBlock`，粒子只挂在 `currentHost`（`LyricsCard.cs:273-282`、`:687-719`）；标题 / 下一行 / 时间不会被卷入。
- **换句观感**：`ParticleField.ScatterAround`（`ParticleField.cs:57-80`）让每颗粒子在自己的新目标附近按 `sqrt` 均匀分布重新生成，长句→短句不会留孤儿粒子、不会出现「先散成上一整行再飞回来」。代价是与宿主 `ParticleTextLayer` 的「保留旧位置、只改变化字符」策略不同——歌词整行替换，这个取舍合理，但**没有跨句形变**（设计取舍，供产品判断）。
- **线程**：采样、`Step`、`OnRender`、`Settled` 全在 UI 线程；`ParticleField` 无跨线程访问。
- **首池语义**：`Reset()` 后 `HasPool=false`，下一句 `Primed`（不做位移动画），与注释一致（探针第 6 组）。

---

## 与宿主实现的取舍对照

| 维度 | 宿主 `src/Ui/ParticleTextLayer.cs` | 新实现（UiKit 2.48） |
|---|---|---|
| 采样源 | 直接画真实 `TextCanvas`（`DrawForParticles`，`:735`）→ 与显示同渲染器 | 自建 `FormattedText` → 与 `TextBlock` 的 mode/行高可能不一致（P1-1） |
| 位图复用 | 64px 对齐 + **`Clear()`**（`:776-778`） | 64px 对齐 + **无 `Clear()`**（P0-1） |
| 缓存键 | 尺寸 + **scale**（`:749-758`） | 仅尺寸（P2-2） |
| 缓冲 | `_candidates`/`_pixels`/RTB 全复用 | `_pixels`/RTB 复用，候选 List 每行新分配（P2-3） |
| 结束语义 | 每条退出路径都 `NotifyFinished`（T-20），含取消/早退 | `Play` 返回枚举由调用方处理；`Stop` 不发事件（调用方已覆盖全部路径） |
| 运动 | 保留旧位置、x 排序就近配对，只改变化字符 | 每句按目标就近重新散布，无跨句配对 |
| 上限 | 200–3000 点 | 60–1600（歌词卡再夹到 120–900） |

建议修完 P0-1/P2-2 后，把「采样位图必须 Clear」「缓存键必须含 scale」「采样与显示必须同 TextFormattingMode」三条写成 `ParticleTextSampler` 的类注释不变量——这次回归的正是宿主已经踩过并注释过的两个坑。

---

## 快照与行号锚定

- 审阅快照：`HEAD 28efec5`；`ParticleTextSampler.cs` `0a100130a6db`、`CardParticleText.cs` `b47a01e1103c`、`ParticleField.cs` `2585886cf9c4`、`LyricsCard.cs` `9de3a0d7347e`。
- 落盘时（2026-11-14 13:2x）工作树中 `ParticleTextSampler.cs` 已变为 `02f5fd575d79`、`CardParticleText.cs` 变为 `b35396231f51`（修复已开始），`LyricsCard.cs` 未变。**本报告的行号对应审阅快照**；修复后应以新文件重新核对行号，机制与复现数据仍有效。
- 复跑探针：`dotnet run --project .tmp\lyrics-probe -c Release`（`.tmp/` 已在 `.gitignore` 中；`docs/review/` 同样被忽略，本文件不进入提交）。
