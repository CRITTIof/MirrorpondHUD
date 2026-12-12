# J4 性能与录屏实施计划（2026-12-13）

> 对应 `docs/Prompt.md` 的 D1–D4、E1–E3、E7、C8，以及 `2026-12-09-remaining-large-items-plan` 的 J4 段。
> 本轮口号：先把用户每天能感知的卡顿 / 遮挡 / 跨屏 / 录屏问题做完；GPU 与网页外渲染按 spike 结论另开批次，不混在一起。

## 1. 范围与裁决

| 项 | 内容 | 本轮 | 依据 |
| --- | --- | --- | --- |
| D1 | 等高线 GPU 计算 + GPU 上屏 | **另开 J4-B** | D1.3 spike conditional-go：全屏 DComp、≤720×480 才可分层 D3DImage，禁止 1440p 全屏分层 / 4K 回读；生产等高级几何是矢量 marching squares，GPU 版是平滑色带，算法与视觉都不同，需单独设计 |
| D2 | 其他可 GPU 加速项 | 不单列 | 本轮 D3 的遮挡跳过、C8 G0 的边缘光都是 CPU 二次成本更低的选择；没有可证明收益前不引入 D3D 互操作 |
| D3 | 后台节省性能：关闭 / 仅动效 / 全部 | **本轮 A1** | 用户可感知；现有 `UiLoadShed` 只处理设置窗遮挡，可扩展为“其他窗口完全遮住卡片” |
| D4 | 多卡换边 / 整体显隐动画逐卡播放 | **本轮 A2** | 需要每卡动效开关 + 串行调度；在 `CardLayoutCoordinator` 收口 |
| E1 | 纵向 / 横向禁止跨屏，设置选屏 | **本轮 A2** | 显示器选择已存在，缺的是窗口矩形夹取与混合 DPI 校验 |
| E2 | 窗口标题含卡片名 | **本轮 A2** | 单点改动，方便录屏与排查 |
| E3 | 拖到边界先跟手、松手缓动复位 | **本轮 A2** | 与 E1 的夹取同一处，必须一起改，否则跨屏夹取会重新引入颤动 |
| E7 | 外部渲染网页 + OBS 浏览器源 | **另开 J4-C** | E7.1 spike conditional go：WGC 1080p 约 25fps、JPEG 外层不透明黑；生产必须 GPU 纹理自渲染，30fps 未达成 |
| C8 | 液态玻璃三档 | **本轮 A3 只做 G0** | G0 go（新增 CPU 0–0.5%，最低对比度 8.80:1）；G1 kill criteria 超标 9.3 倍，默认关；G2 结构冲突不做 |

## 2. 波次

### J4-A（本轮）

- **A1 D3 后台节省**：新增遮挡判定；`关闭` 不改行为，`仅动效` 停动效与装饰动画，`全部` 再停视频 / 数据刷新；卡片重新露出时恢复。
- **A2 D4 + E1 + E2 + E3**：逐卡动效串行、每卡动效开关；纵 / 横向窗口矩形限制在所选显示器工作区；标题 `MirrorpondHUD · 卡片名`；越界拖动先跟手、松手缓动复位。
- **A3 C8 G0**：纯 WPF 边缘光层，默认开；设置页可关；记录对比度与截图可见性。

### J4-B（后续）

- D1 生产化前置：先决定“GPU 只做全屏等高线垫层（DComp）”还是“重写为 GPU 色带 + CPU 矢量混合”；两种都要先在 1080p / 1440p / 4K 复测帧时间与视觉差异。
- 任何 GPU 路径都必须带软件回退，且分层窗口下默认走 CPU；不得把 spike 的 0.53ms 直接写成生产收益。

### J4-C（后续）

- E7 需要先有“无背景卡片纹理”与本地 HTTP/WS 推流；spike 的 WGC 路线只能作为过渡，且必须解决 JPEG 叠 OBS 外层不透明黑。
- 30fps 未达成前不对外承诺；默认关闭，设置里明确写“实验”。

## 3. 设计与验收

### A1 D3

- 设置：`Behavior.BackgroundSaving` = `Off` / `Animations` / `All`，默认 `Off`（不悄悄改变现有行为）。
- 遮挡：每 500ms 对每张已显示卡片取本体 3×3 采样点，`WindowFromPoint` 落在本进程以外的顶层窗口即视为被该窗口覆盖；9 点全部被覆盖才算“完全遮住”。
- `Animations`：停 `OverlaySurface` 的等高线计时器、粒子层、循环层与装饰动画；数据刷新继续。
- `All`：额外调用 `RichCard.OnVisibilityChanged(content,false)` 停视频 / 数据卡定时器；恢复时 `true`。
- 日志：进入 / 离开后台节省各一条（含卡片名与档位），同卡状态不重复刷屏。
- 验收：三档均可保存 / 重载；遮挡与恢复有日志；`All` 下视频暂停、数据不再刷新；`Off` 与改动前 CPU 基线同量级。

### A2 D4 + E1 + E2 + E3

- D4：`Behavior.SequentialCardMotion` 默认 true；`CardSettings.Animation` 默认 true。换边 / 整体显隐时按卡片顺序串行播放，单卡间隔约一个动画时长；关闭逐卡或单卡关闭时立即到位。
- E1：纵向 / 横向布局的窗口矩形（含投影留白）必须完全落在 `Overlay.Monitor` 对应工作区；混合 DPI 用物理像素比较。自由布局不限制。
- E2：`OverlayWindow.Title = "MirrorpondHUD · " + 卡片名`；设置窗保持原名。
- E3：拖动到边界时卡片跟随指针（允许临时越界），松手后 180ms ease-out 复位到合法位置；复位期间不接受新的布局写入。
- 验收：两卡 / 四卡换边动画逐张播放；单卡关闭动效后该卡瞬时；纵 / 横向任意拖动都不出所选屏；标题可在任务栏 / 录屏软件中看到；越界松手无颤动。

### A3 C8 G0

- 新增纯 WPF 边缘光层，位于玻璃层之上、内容层之下；1px 边缘渐变、顶部高光 35%、底部内阴影 25%，静态 scrim 下限 0.35。
- 默认开启，外观 → 背景提供开关；关闭后零新增绘制。
- 验收：最坏对比度 ≥4.5:1；截图 / 录屏仍能看到卡片（G0 不走 WDA_EXCLUDEFROMCAPTURE）；单卡新增 CPU ≤0.5%。

## 4. 写域

| 波次 | 写域 | 负责人 |
| --- | --- | --- |
| A1 | `src/UiKit/UiLoadShed.cs`、新增 `src/Ui/BackgroundSaving.cs`、`src/Ui/OverlaySurface.cs`、`src/Ui/CardMotion.cs`、`src/Ui/OverlayController.cs` | j4-power |
| A2 | `src/Ui/CardLayoutCoordinator.cs`、`src/Ui/OverlayWindow.xaml.cs`、`src/Ui/SettingsApplier.cs`、`src/Ui/Settings/Sections/CardsSection.cs` | j4-layout |
| A3 | `src/Ui/GlassEdgeLayer.cs`、`src/Ui/OverlaySurface.cs`、`src/Ui/Settings/Sections/AppearanceBackgroundSection.cs`、`docs/design/ui-liquid-glass-液态玻璃.md` | Lead（A1 合入后） |
| 公共 | `src/Contracts/Core/Settings.cs`、`src/Ui/Settings/Sections/BehaviorSections.cs` | Lead 预置，agent 只读 |

## 5. 门禁

- `dotnet build -c Release` 0 警告 0 错误；`--selftest --isolated` 退出 0；`TestRunner` 全过；`dotnet format --verify-no-changes`。
- 每项独立 before/after：D3 记录遮挡前后 CPU / 视频状态；D4 记录逐卡动画耗时；E1 用窗口矩形证明不出屏；E3 记录松手复位曲线；G0 记录对比度与 CPU。
- 不达标：直接关掉或移除，不保留“看起来更快”的开关。

## 6. 风险

- 遮挡判定用 `WindowFromPoint` 会被鼠标穿透 / 全屏游戏 / 桌面模式影响；桌面模式下卡片本来就该在桌面之上，不算遮挡。
- `All` 调 `OnVisibilityChanged(false)` 会触发插件自己的释放路径；必须验证恢复后视频 / 数据卡仍能工作。
- E1 夹取与 E3 复位共用窗口矩形，任何一边写错都会把卡片锁死在屏幕角；先用 `--selftest` 的几何断言兜底。
- C8 G0 与 D3 都碰 `OverlaySurface`；A3 必须等 A1 合入后再改，避免同文件双写。
