# 歌词卡（builtin.lyrics）实现评审与改进点

> 评审对象：`src/Plugins/Lyrics`（`LyricsCard.cs` 工作树未提交改动 **+111 / −27**，`LrcParser.cs` 62 行）
> 评审时间：2026-11-13
> 评审方式：全量 `dotnet build -c Release` + 源码通读 + 宿主生命周期 / 富内容契约核对
> **总评：主链路可用，工程集成正确（0 警告、插件已注册、TFM 已含 WinRT 投影）。问题集中在生命周期（隐藏不停）、状态机（标题恢复 / 失败重试 / 加载阻塞）、数据源健壮性（本地编码、LRCLIB 状态码与匹配率）和信息层缺失（翻译 / 逐字 / 缓存）。没有需要回滚的结构性问题。**

---

## 0. 结论速览

如果只做三批改动：

1. **隐藏即停**（P0-1）——覆盖 `OnVisibilityChanged` 即可，立刻消除后台 5 Hz 轮询与隐藏期联网。
2. **状态机修正**（P0-2/3/4）——标题与换歌检测解耦、歌词加载不阻塞时钟、失败可重试。
3. **数据源健壮性**（P0-6/7）——LRCLIB 404/429 正确分类、本地 LRC 编码回退 GB18030。

做完这三批，卡片的“稳定跟随、不乱跳、不乱报错”就成立了；P1 再补匹配率、缓存、翻译，P2 收工程债。

---

## 1. 现状核验

| 检查项 | 结果 | 证据 |
| --- | --- | --- |
| 全量构建 | **0 警告 / 0 错误** | 2026-11-13 实测 `dotnet build -c Release` |
| 目标框架 | `net8.0-windows10.0.19041.0` + `SupportedOSPlatformVersion 10.0.19041.0` | [Directory.Build.props:13](../../../../Directory.Build.props#L13) |
| 插件注册 | 宿主已引用并复制到 `plugins/cards/builtin.lyrics/` | [MirrorpondHUD.csproj:69](../../../../MirrorpondHUD.csproj#L69)、[:92](../../../../MirrorpondHUD.csproj#L92) |
| manifest | 构建期由 `tools/write-manifests.ps1` 按 `$(Version)` 写到输出目录（本次 8 份 / 2.46.8）；仓库内 `version: 0.0.0` 是占位，不参与运行 | 构建日志 `generated 8 card manifest(s)`；脚本 [write-manifests.ps1:11-27](../../../../tools/write-manifests.ps1#L11) |
| 单元测试 | 无 `LrcParser` / 歌词卡测试 | `tests/` 下无引用 |
| 手动验证 | 评审时未捕获到播放会话，**未**验证真实播放下的滚词/隐藏行为 | 需补测（见第 7 节） |

主链路：`DispatcherTimer(200ms)` → SMTC 会话 → `Position + (now − LastUpdatedTime)` 外推 → 本地 LRC 或 LRCLIB → 行级高亮 + 下一行 + 进度条 + 粒子聚字。

---

## 2. P0：正确性与体验缺陷

### P0-1 卡片隐藏后仍在轮询并联网

- **位置**：[LyricsCard.cs:263](../../../../src/Plugins/Lyrics/LyricsCard.cs#L263)（计时器）、[:265](../../../../src/Plugins/Lyrics/LyricsCard.cs#L265)（`Loaded` 启动）
- **现象**：宿主隐藏卡片时只调用 `OnVisibilityChanged(content, false)`，不释放视图（[OverlayController.cs:577](../../../../src/Ui/OverlayController.cs#L577)）；`CreateContent` 的结果被保留（[OverlayController.cs:523](../../../../src/Ui/OverlayController.cs#L523)）。`LyricsCard` 没有重写该钩子，计时器继续跑。
- **影响**：卡片不可见时仍每 200 ms 读 SMTC；隐藏期间每次换歌都会请求 LRCLIB，白白耗网络和 UI 线程。
- **建议**：重写 `OnVisibilityChanged`：隐藏时 `_timer.Stop()`、`_particle.Stop()`；显示时启动计时器并把 `_nextPropertiesUtc` 置为过去，立即刷新一次。参考媒体卡 [MediaCard.cs:96](../../../../src/Plugins/Media/MediaCard.cs#L96)。

### P0-2 标题被状态文案覆盖后不会恢复

- **位置**：[:296](../../../../src/Plugins/Lyrics/LyricsCard.cs#L296)、[:369](../../../../src/Plugins/Lyrics/LyricsCard.cs#L369)、[:527-531](../../../../src/Plugins/Lyrics/LyricsCard.cs#L527)
- **现象**：无播放会话时 `SetStatus("未检测到正在播放", "歌词 · 无播放会话")` 直接改 `_title.Text`；SMTC 异常时改成错误文案。但 `_titleText` / `_artistText` 没变。
- **影响**：同一首歌恢复播放后，换歌比较仍相等，标题永远停在「歌词 · 无播放会话」或错误文案，直到换歌。
- **建议**：把「头部渲染」从 `SetStatus` 里拆出来；每 tick（或属性变化时）无条件按当前会话重设标题。`SetStatus` 只负责状态行。

### P0-3 加载歌词阻塞播放时钟

- **位置**：[:319](../../../../src/Plugins/Lyrics/LyricsCard.cs#L319)（`await LoadLyricsAsync`）、[:379-412](../../../../src/Plugins/Lyrics/LyricsCard.cs#L379)
- **现象**：取词在 `Tick` 内串行执行，`_busy` 期间不再更新位置。
- **影响**：LRCLIB 超时 8 秒内，进度条、当前行、时间全部冻结；用户会以为卡片卡死。
- **建议**：拆成独立异步任务（`LoadLyricsAsync` 自带取消令牌 + 代次号），`Tick` 只做时钟与渲染；加载完成后经 UI 线程落地 `_lines`，并校验代次防止旧请求覆盖新歌。

### P0-4 一次失败就永久放弃这首歌

- **位置**：[:381-383](../../../../src/Plugins/Lyrics/LyricsCard.cs#L381)
- **现象**：`_lyricsKey` 在请求前赋值；失败后同一首歌不再触发加载。
- **影响**：一次网络抖动、一次 404，歌词就再也不出现，只能切歌重来。
- **建议**：改为 `Idle / Loading / Loaded / Failed` 状态机；失败时保留 `key` 但记录失败时间，按 5s→15s→60s 退避重试（上限 3 次），用户手动切歌或改设置时重置。

### P0-5 SMTC 异常刷屏式重试

- **位置**：[:367-372](../../../../src/Plugins/Lyrics/LyricsCard.cs#L367)
- **现象**：catch 里 `_manager = null`，下一个 tick（200 ms）重新 `RequestAsync`，并每 tick `Log.Warn` 一次。
- **影响**：SMTC 不可用时日志被刷屏，CPU 也被无谓占用；日志文件迅速膨胀。
- **建议**：用 `LogThrottle` 做「失败一次 / 恢复一次」两条日志；重试间隔退避到 2s→5s→10s；区分「会话管理失败」与「单次属性读取失败」，后者不要把 `_manager` 置空。

### P0-6 LRCLIB 404 被当成“获取失败”

- **位置**：[:409-412](../../../../src/Plugins/Lyrics/LyricsCard.cs#L409)（`GetStringAsync`）、[:446-449](../../../../src/Plugins/Lyrics/LyricsCard.cs#L446)（通用 catch）
- **现象**：`/api/get` 无匹配时返回 404，`GetStringAsync` 抛异常，落到 `SetStatus("歌词获取失败")` + `Log.Warn`。
- **影响**：把「没有这首歌的歌词」误报成「取词失败」，日志噪音大；429 也没有退避。
- **建议**：改用 `HttpRequestMessage`/`HttpResponseMessage` 按状态码分支：404 → `LRCLIB 无歌词`（Info 级日志）、429 → 读 `Retry-After` 退避、5xx/网络异常 → 失败并重试。

### P0-7 本地 LRC 编码不兼容 GBK

- **位置**：[:400](../../../../src/Plugins/Lyrics/LyricsCard.cs#L400)（`File.ReadAllTextAsync`，默认 UTF-8）
- **现象**：中文歌词站下载的 `.lrc` 大量是 GBK/GB18030，直接读会整篇乱码。
- **影响**：本地歌词功能对中文用户基本不可用。
- **建议**：先看 BOM；无 BOM 时先按 UTF-8 严格解码，失败后回退 GB18030。零依赖可用 `MultiByteToWideChar(936)` 手写，不要引 `System.Text.Encoding.CodePages`。

### P0-8 `NeedsMouseInput = true` 但没有交互

- **位置**：[:43](../../../../src/Plugins/Lyrics/LyricsCard.cs#L43)
- **契约**：置 true 时宿主不打开 `WS_EX_TRANSPARENT`，卡片会挡住下面的桌面点击（[RichCard.cs:14-19](../../../../src/Contracts/Cards/RichCard.cs#L14)）。
- **影响**：纯展示卡挡住桌面操作，违背 HUD 默认穿透的体验；卡内又没有任何可点控件。
- **建议**：改回 `false`；若要做交互，再补「点击暂停 / 滚轮调偏移 / 拖动进度」并保留 true。

### P0-9 卡片元信息未接

- **位置**：`LyricsCard.CreateContent`（[:45](../../../../src/Plugins/Lyrics/LyricsCard.cs#L45)）返回的视图没有 `SetMeta`
- **对照**：媒体卡 [MediaCard.cs:78](../../../../src/Plugins/Media/MediaCard.cs#L78)、对话卡 [ChatCard.cs:80](../../../../src/Plugins/Chat/ChatCard.cs#L80) 都调 `CardMeta.Header/Footer`。
- **影响**：设置里的「标题 / 页脚」模板对歌词卡静默失效（宿主只在文字模式画 meta，[OverlaySurface.cs:267](../../../../src/Ui/OverlaySurface.cs#L267)）。
- **建议**：视图增加 `SetMeta(header, footer)`，模块在 `CreateContent` / `UpdateContent` 里按 `CardMeta.Header/Footer` 传入；若不打算支持，在设置页显式说明。

### P0-10 底栏时间与状态会重叠

- **位置**：[:252-260](../../../../src/Plugins/Lyrics/LyricsCard.cs#L252)
- **现象**：`_time` 左对齐、`_status` 右对齐，但两者在同一 `Grid` 单格；`TextTrimming` 在无列宽约束时不起作用。
- **影响**：错误文案一长就压到时间上，视觉上像错位/重叠。
- **建议**：改成两列 `Grid`（`Auto` + `*`），状态列 `TextTrimming` 生效；或状态独占一行、时间单独一行。

---

## 3. P1：功能缺口

| 编号 | 改进点 | 现状 | 建议 |
| --- | --- | --- | --- |
| P1-1 | LRCLIB 匹配率 | 只用 `/api/get` 精确匹配 `track_name + artist_name`（[:409](../../../../src/Plugins/Lyrics/LyricsCard.cs#L409)），`feat.`、live/remaster、艺人写法差异都会 404 | 改 `/api/search` + 时长 ±2s + 名称归一化（去括号版本、繁简、大小写），打分取最优；详见 [lyrics-research-歌词获取方案.md](../../../research/lyrics-research-歌词获取方案.md) §3.6 |
| P1-2 | 无歌词缓存 | 每次换歌、换肤重建视图都会重新请求 | 用 `ICardHost.StateDirectory` 按 `标题+艺人` 哈希落盘 LRC/JSON，带 TTL 与大小上限；离线可用 |
| P1-3 | 无翻译 | 只显示原文；LRCLIB 不提供翻译 | 先支持「行级 + 可选翻译」，来源走音源 provider（网易云 `tlyric`）；逐字（yrc）留到后续 |
| P1-4 | 无逐字 | 仅行级高亮 | 调研结论：eapi `song/lyric/v1` 的 `yrc` 仅部分曲目（实测 2/5）；先做“行级 + 每行内均匀高亮”之外的词级模型，再决定是否投入 |
| P1-5 | `plainLyrics` 假同步 | 无时间轴时按每行 4 秒估算（[:429-439](../../../../src/Plugins/Lyrics/LyricsCard.cs#L429)），长短句明显错位 | 默认只静态显示；估算滚动做成显式开关，状态行标注 |
| P1-6 | 时钟精度 | 外推使用墙钟 `DateTimeOffset.Now − LastUpdatedTime`（[:338](../../../../src/Plugins/Lyrics/LyricsCard.cs#L338)） | 锚点算一次差值，之后用 `Stopwatch` 单调推进，避免 NTP / 睡眠唤醒甩飞 |
| P1-7 | `timelineValid` 过宽 | `LastUpdatedTime.Year >= 2000` 几乎恒真（[:328-330](../../../../src/Plugins/Lyrics/LyricsCard.cs#L328)） | 加“连续 N 次 Playing 且 Position 不推进 → 切 fallback”的自适应判定，避免卡在第一句 |
| P1-8 | 换歌最多延迟 3 秒 | 媒体属性 3 秒轮询（[:300-302](../../../../src/Plugins/Lyrics/LyricsCard.cs#L300)） | 订阅 `MediaPropertiesChanged` / `TimelinePropertiesChanged`，封送到 UI 线程；轮询保留兜底 |
| P1-9 | 纯音乐未识别 | 未读 LRCLIB `instrumental`，也未处理 `nolyric` | 显示「纯音乐」并冻结进度，不要落到「暂无歌词」 |

---

## 4. P2：工程质量

| 编号 | 问题 | 位置 | 建议 |
| --- | --- | --- | --- |
| P2-1 | 单文件 539 行混合模块 / 视图 / 设置面板 | [LyricsCard.cs](../../../../src/Plugins/Lyrics/LyricsCard.cs) | 拆 `LyricsView`、`LyricsSettingsView`、`LyricsSource`（provider），后续加缓存/翻译不再膨胀 |
| P2-2 | `Validate` 恒返回 null | [:144](../../../../src/Plugins/Lyrics/LyricsCard.cs#L144) | LrcPath 不存在、扩展名不对、offset 越界都要返回错误串 |
| P2-3 | Selftest 只测多时间戳 | [:152-157](../../../../src/Plugins/Lyrics/LyricsCard.cs#L152) | 补 offset 方向、乱序、CRLF、无时间轴 warning、GBK 解码 |
| P2-4 | UA 写死 `MirrorpondHUD/2.46.6` | [:536](../../../../src/Plugins/Lyrics/LyricsCard.cs#L536) | 从程序集版本读取，避免版本升级后仍是旧标识 |
| P2-5 | 魔数散落 | 200 ms、3 s、8 s、0.15 s、4 s、±30 s | 集中成常量或设置项 |
| P2-6 | `SetStatus(status, title)` 命名误导 | [:527](../../../../src/Plugins/Lyrics/LyricsCard.cs#L527) | 拆成 `SetStatus` 与 `SetHeader`，避免再次出现 P0-2 类问题 |
| P2-7 | 未实现 `ICardStyleAware` | 模块声明（[:34](../../../../src/Plugins/Lyrics/LyricsCard.cs#L34)） | 换字体/主题会重建视图；实现就地换肤可避免重载歌词（配合 P1-2 缓存后影响变小） |
| P2-8 | `_disposed` 不复位 | [:265-273](../../../../src/Plugins/Lyrics/LyricsCard.cs#L265) | 当前宿主“隐藏不释放、释放即重建”，暂无问题；`Loaded` 复位或改代次号更稳 |
| P2-9 | 粒子 `Settled` 无代次校验 | [:235](../../../../src/Plugins/Lyrics/LyricsCard.cs#L235)、[:514](../../../../src/Plugins/Lyrics/LyricsCard.cs#L514) | 快速换行时旧动画的 Settled 可能提前显示新行；回调里校验当前行/代次 |

---

## 5. 修复顺序与验收

| 批次 | 内容 | 预计 | 验收 |
| --- | --- | --- | --- |
| 第一批 | P0-1 隐藏即停、P0-2 标题恢复、P0-4 失败重试 | 0.5 天 | 隐藏 10 分钟日志无新 SMTC 读取 / 无 LRCLIB 请求；同一首歌「关闭播放器→恢复播放」标题正确 |
| 第二批 | P0-3 加载不阻塞、P0-5 退避、P0-6 状态码、P0-7 编码 | 0.5–1 天 | 断网时时钟继续走；404 只显示“无歌词”不报错；GBK LRC 正常显示 |
| 第三批 | P0-8/9/10、P1-1/2/5 | 1–1.5 天 | 卡片可穿透、meta 生效、底栏不重叠；LRCLIB 匹配率抽样提升；重启后离线可出词 |
| 后续 | P1-3/4/6/7/8/9、P2 | 按需 | 逐字/翻译需先定 provider 方案 |

统一门禁：`dotnet build -c Release` 0 警告 → `--selftest --isolated` 退出 0 → 手动场景（切歌 / 暂停 / seek / 断网 / 隐藏 / 多显示器 / 高 DPI）逐项过。

---

## 6. 建议新增的 Selftest 断言

`LrcParser.Parse` 是纯逻辑，适合直接加进 `RunSelfTest()`：

1. `[offset:+300]` → 时间戳整体提前 0.3 s（与 Lyricify 口径一致）。
2. 乱序时间戳 → 输出按时间升序。
3. `[mm:ss:SS]` 冒号写法与 `[mm:ss.xxx]` 混排都能解析。
4. 增强 LRC 的 `<mm:ss.xx>` 标签被剔除，文本不残留。
5. 空文本 / 无时间轴 → `lines.Count == 0` 且 `warning != null`。
6. CRLF / 单独 CR 混排不影响行切分。
7. GBK 字节序列解码后中文正确（若实现 P0-7）。

另建议在 `tests/` 里对 `LrcParser` 做参数化用例（如果测试工程能直接引用插件程序集；否则全部走 Selftest）。

---

## 7. 未验证 / 待补

- 真实播放会话下的滚词平滑度、粒子与换行节奏（评审时本机无播放）。
- 隐藏状态的实际网络请求量（建议临时加计数日志验证 P0-1 效果）。
- LRCLIB 在目标网络下的可用性、429 触发频率。
- 多显示器 / 高 DPI 下的布局抖动（与 P1 的固定行槽一起验）。

---

## 8. 关联文档

- [实时歌词获取方式调研](../../../research/lyrics-research-歌词获取方案.md) —— 来源矩阵、格式、同步算法与网易云接口实测。
- [卡片架构](../../../architecture/cards-architecture-卡片架构.md) —— 富内容卡契约与渲染节奏。
- [DLL 卡片插件指南](../../../guides/dll-card-plugin-guide-DLL卡片插件指南.md) —— manifest / `apiVersion` / 生命周期。
