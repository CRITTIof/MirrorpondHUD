# 版本修改记录（2.4.1 → 2.44.2）

> 范围：本文只记录**这一轮接手后我做的版本**（v2.4.1 起）。v2.4.0 及更早是既有历史，不在本文档里。
> 数据全部取自仓库真实提交（`git diff --shortstat <上一版>..<本版>`），文件行的 `+ / -` 就是实际增删行数。
> 版本状态：`main` 已推送到 GitHub；`v2.4.2`–`v2.4.5` 为附注标签（分别指向 `70343ef` / `aabe441` / `05857ce` / `f4b2b8b`），
> v2.4.5 已发布 Release（附件为两个 requires-dotnet 单文件），v2.4.0 的 Release 已删除、其 tag 保留。
> `v2.5.0`–`v2.9.2` 均为附注标签，**已随 2.9.2 的推送同步到远端**（`v2.6.0` = `9c1bafa`、`v2.6.1` = `d3ac63d`、
> `v2.6.2` = `1b138e7`、`v2.9.2` = `754115e`）；`v2.4.1` 也已补推。`v2.9.3`–`v2.12.2` 已于 2.12.2 推送并发布 Release；`v2.13.0`–`v2.13.6` 目前只在本地 / 功能分支创建。
> `v2.14.0`–`v2.14.4` 为功能分支 `feature/runtime-card-loading` 上的提交（分别为 `dbe8207` / `730fd39` /
> `f67a255` / `5f8933c` / `ef70cea`，**未发布、未合并**）；`v2.14.5`（`a0fe549`）/ `v2.14.6`（`3e6abc6`）
> 已推送到 `origin/feature/runtime-card-loading`；
> `v2.14.7`（`abcbcec`）/ `v2.14.8`（`633e9d6`）已随文档同步提交 `d73d2ec` 推送到同一分支（未发布、未合并）；
> `v2.14.9`（`aba873a`）已推送；`v2.15.0`（`78d3381`）已推送（文档同步提交 `2eba9b4`）；`v2.16.0`（代码 `6406d96`，文档同步 `d1fd414`）**已推送并快进合并到 `main`**；`v2.17.0`（`27b8bbd`）/ `v2.18.0`（`1e1c6ac`）/ `v2.19.0`（`d21773c`）**已推送并快进合并到 `main`**；`v2.20.0`（代码 `d8f36ab`，文档 `de64021`）**已推送并快进合并到 `main`**；`v2.21.0`（代码 `0d687e9`，文档 `4911e1b`）**已推送并快进合并到 `main`**，未打 tag、未发布 Release；`v2.22.0`（代码为 `73837aa`–`2907be0` 的 12 个提交，文档同步本次提交）**已合并 `main`**，未打 tag、未发布 Release。 `v2.23.0`（本轮 6 个提交，文档同步本次提交）**已完成，未合并 main**，未打 tag、未发布 Release。 `v2.24.0`（本轮 4 个提交，文档同步本次提交）**已完成，未合并 main**，未打 tag、未发布 Release。 `v2.25.0`（本轮 2 个提交，文档同步本次提交）**已完成，未合并 main**，未打 tag、未发布 Release。 `v2.26.0`（本轮 2 个提交，文档同步本次提交）**已完成，未合并 main**，未打 tag、未发布 Release。 `v2.27.0`（本轮按审阅复核顺序修复 + 性能采样，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.28.0`（UX 批次，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.29.0`（性能 + M-1/M-4 + L-13 混合 DPI 实测，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.30.0`（终末地 M1–M6 选项 + M7/M8 调研，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.31.0`（M7 四档动效 + 循环效果 + M8 主题数据 + 边界拖动修复，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.32.0`（ContourLine 等高线移植 + 纹样密度 + 等高线原地变化，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.33.0`（UX 收口：铭牌删除、上下文显隐、等高线性能、状态色预览、系统亚克力圆角、拖拽对齐、中转站留白、文字对齐，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.34.0`（现代 C# 治理 A + 机械语法 B，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.35.0`（终末地 M2–M8：阴影/选中/按钮/进度/铭牌/角括号/切角，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.36.0`（M2–M8 开关化、信息文本卡去页头页脚、媒体对齐对话卡、中转站四视图与搜索对齐、页脚模板、退出软件不弹未保存，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.37.0`（M3 选中条修复、整体显隐动效、卡片左右滑入滑出、设置文案去括号，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.38.0`（M3 收窄与图标下缘条、设置分组重排/折叠、四项现代菜单、描述精简，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.39.0`（Endfield 设置页明暗主题、M3 方向细化、动效档位/粗细、卡片整栏拖动、自然投影，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.40.0`（无边框设置窗、六点抓手拖动跟随、热键按卡片分组、滑块/复选框 Endfield 化、菜单白底黑字复核，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.41.0`（设置窗圆角、10 秒等高线、跟随对齐、菜单明暗、标题栏折叠跟随与让位动画，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.42.0`（菜单文字修复、移除设置窗透明外框、信息文本卡粒子聚字，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.43.0`（滚动条、粒子参数与瞬时凝固、文字颜色、富内容样式关联、仓库清理，未合并 main）**已完成**，未打 tag、未发布 Release。 `v2.43.1`（粒子凝固计时、末排重采样、无惯性运动、启动动画互斥，未合并 main）**已完成**，未打 tag、未发布 Release。
> `v2.14.1` / `v2.14.2` / `v2.14.4` 的规模用对应提交的 `git show --shortstat`；`v2.14.3` / `v2.14.5` / `v2.14.6`
> 按当时提交前工作区的 `git diff --shortstat` 计算；`v2.14.7` / `v2.14.8` 用对应提交的 `git show --shortstat`；
> `v2.14.9` 用提交前工作区的 `git diff --shortstat -- MirrorpondHUD.csproj src`；`v2.15.0` 用 `git show --shortstat 78d3381`；`v2.16.0` 用 `git show --shortstat 6406d96`；`v2.17.0` 用 `git show --shortstat 27b8bbd`；`v2.18.0` 用 `git show --shortstat 1e1c6ac`；`v2.19.0` 用 `git show --shortstat d21773c`；`v2.20.0` 用 `git show --shortstat d8f36ab`；`v2.21.0` 用 `git show --shortstat 0d687e9`（文档同步另计；评审指出的 `d6e1af3` 是未合并的游离提交，实际合并进 main 的是 `0d687e9`）；`v2.22.0` 用 `git diff --shortstat b366e32..4899f3f`（30 文件，+1116 / −246；版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.23.0` 用 `git diff --shortstat 6da03f0..HEAD`（58 文件，+6304 / −4618；版本号 15 文件 +15 / −15 与版本记录另计）。 `v2.24.0` 用 `git diff --shortstat 96acd1b..HEAD`（55 文件，+1876 / −301；版本号 15 文件 +15 / −15 与版本记录另计）。 `v2.25.0` 用 `git diff --shortstat 29efb91..HEAD`（24 文件，+520 / −153；版本号 15 文件 +15 / −15 与版本记录另计）。 `v2.26.0` 源码改动 14 文件，+165 / −87（版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.27.0` 源码改动 31 文件，+765 / −164（含新增 PerformanceProbe 127 行；版本号与文档同步另计）。 `v2.28.0` 源码改动 18 文件，+509 / −13（版本号与文档同步另计）。 `v2.29.0` 源码改动 19 文件，+864 / −297（含新增 `ScreenGeometry.cs` 194 行；版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.30.0` 源码改动 18 文件，+552 / −41（两套主题与 docs/UI 文档另计；版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.31.0` 源码改动 13 文件，+720 / −57（docs/UI 文档另计；版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.32.0` 源码改动 15 文件，+1,546 / −83（含新增 `src/Ui/Contour/*` 7 个文件；版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.33.0` 源码改动约 34 文件，+1,469 / −330（含新增 `src/Ui/Contour/ContourGeometryBuilder.cs` 323 行；版本号 15 文件 +15 / −15 与文档同步另计）。 `v2.34.0` 约 152 文件，+41,985 / −43,367（绝大多数是 namespace / 缩进重排；含 `.editorconfig` / `Directory.Build.props` / `.gitattributes` 3 个新增治理文件，版本号 15 文件另计）。 `v2.35.0` 41 文件，+1,556 / −506（含 5 个新增 UiKit 原语与 1 篇 M2–M8 实现记录；版本号 15 文件另计）。 `v2.36.0` 47 文件，+1,351 / −291（含 4 个新增源文件 `EndfieldStyleSettings` / `EndfieldVisuals` / `StationDisplayMode` / `SettingsWindow.Endfield`；版本号 15 文件与文档同步另计）。 `v2.37.0` 34 文件，+300 / −113（M3 模板、动效选项、设置文案；版本号 15 文件与文档同步另计）。 `v2.38.0` 34 文件，+851 / −168（含新增 `HudMenuStyle` / `SettingsWindow.Sections` 与 `endfield-motion.md`；版本号 15 文件与文档同步另计）。 `v2.39.0` 31 文件，+475 / −172（设置页明暗主题、M3 下缘条、动效档位/粗细、整栏拖动、自然投影；版本号 15 文件与文档同步另计）。 `v2.40.0` 30 文件，+455 / −112（无边框标题栏、拖动跟随、热键分组、滑块/复选框样式、主题文件粗细字段；版本号 15 文件与文档同步另计）。 `v2.41.0` 34 文件，+728 / −114（圆角外框、菜单明暗、跟随对齐、折叠拖动与让位；版本号 15 文件与文档同步另计；不含用户自己的 `.gitignore` / `AGENTS.md` 改动）。 `v2.42.0` 工作区累计（含未提交 2.41）36 个已跟踪文件，+1134 / −117；另新增 `src/Ui/ParticleTextLayer.cs` 302 行（未跟踪，未计入 `git diff`）。2.42 自身包含菜单标题入集合即修正、去透明外框、文字动效设置与主题字段，未单独拆分 2.41/2.42 的逐文件行数。 `v2.43.0` 全量工作区（含 2.41/2.42 与新增文档）54 文件，+4539 / −150；其中 2.43 新增 `CardTextStyle.cs`、粒子参数、滚动条、富内容关联与三套示例排除。

## 0. 总览

| 版本 | 日期 | 提交 | 主题 | 改动规模 |
|---|---|---|---|---|
| v2.4.1 | 2026-10-25 | `40be56b` `76c9fa0` `39c2708` `82a8f80` | AI 对话卡改终端样式；API Key 改用 DPAPI；切窗口时玻璃跟手；视频窗也排除出截屏 | 15 文件，+1236 / −242 |
| v2.4.2 | 2026-10-25 | `1e589d0` `70343ef` | 玻璃取图改用 DXGI 桌面复制（GPU）；同期重画改同步、相同帧不重画 | 5 文件，+852 / −7 |
| v2.4.3 | 2026-10-28 | `aabe441` | 取图方式进设置（GPU / CPU）；修掉判同帧后 DIB 留未模糊原图导致的闪烁 | 9 文件，+269 / −22 |
| v2.4.4 | 2026-10-28 | `05857ce` | 模糊图改画进卡片内部，删掉底板窗口（修圆角外扩 / 顶部暗带）；模糊强度 / 帧率 / 取图方式进设置 | 9 文件，+1026 / −1503 |
| v2.4.5 | 2026-10-30 | `f4b2b8b` | AI 对话与命令行统一成 CLI 交互面板（每条记录独立小面板与滑块）；图标按墨迹居中；拖动时玻璃跟手；主题方案文档 | 23 文件，+1647 / −668 |
| v2.5.0 | 2026-10-30 | `c4e68e2` | 模块化评审文档；修命令行打开时其它卡片停更、富内容每次应用设置都重建、每卡一份整份配置副本 | 5 文件，+183 / −30，另新增 2 篇文档（500 + 582 行） |
| v2.6.0 | 2026-10-30 | `9c1bafa` | 卡片设置搬进 `CardSettings.Extras`（schema 5）；模块自带设置区块与校验；命令行卡试点 | 15 文件，+470 / −306，另新增 2 个源文件（45 + 259 行） |
| v2.6.1 | 2026-10-31 | `d3ac63d` | P1-3：旧 Kind 别名与预设归一化下沉到模块，`CardModel` 不再认识 `InfoTextCard` | 10 文件，+146 / −22 |
| v2.6.2 | 2026-10-31 | `1b138e7` | 媒体卡 / 对话卡设置搬进 `Extras`（schema 6）；模块自带设置区块（`MediaCardSettingsView` / `ChatCardSettingsView`）与摘要 | 19 文件，+347 / −846，另新增 4 个源文件（728 行） |
| v2.6.3 | 2026-10-31 | `7733b37` | 输入能力拆分（`HandlesOwnDrag`）+ 拖放通道（`ICardDropTarget`），为画板 / 中转站铺路 | 8 文件，+169 / −12 |
| v2.7.0 | 2026-10-31 | `cba71fd` | 阶段 B 收尾：`ICardHost` 宿主服务与 `ICardHostAware` 生命周期；`CardStateStore` 每卡状态存储（原子写 + 路径校验） | 7 文件，+220 / −23，另新增 2 个源文件（165 行） |
| v2.7.1 | 2026-10-31 | `3ab0fd0` | P0-5：一帧一份共享变量表 + 模块声明刷新间隔（时钟 1 s / 按键 250 ms / 系统信息每帧） | 9 文件，+194 / −32 |
| v2.8.0 | 2026-10-31 | `9cbfbae` | 阶段 C 第一步：内容 / 样式签名拆两维；新增 `ICardStyleAware`，媒体卡支持「只换样式不重建」 | 9 文件，+179 / −33 |
| v2.8.1 | 2026-10-31 | `dea72fa` | 阶段 C 收尾：`GlassPolicy` 纯决策 + `IGlassBackdrop` 抽象，两块底板搬出窗口 | 7 文件，+126 / −161，另新增 1 个源文件（189 行） |
| v2.9.0 | 2026-10-31 | `ccda52a` | 外观重写前置 P1：令牌层（`ThemeTokens` / `ThemeResolver`），按钮与 CLI 面板改用令牌 | 8 文件，+162 / −24，另新增 1 个源文件（73 行） |
| v2.9.1 | 2026-10-31 | `80ccb9d` | 外观重写前置 P2：`CliPanelView.ApplyStyle` 就地换肤，对话 / 命令行卡片支持「换外观不重建」 | 8 文件，+225 / −30 |
| v2.9.2 | 2026-10-31 | `754115e` | 外观重写前置 P3：`.mptheme` 解析 / 校验 / 导入导出（套用副本、失败不动当前设置），自检加两项 | 8 文件，+916 / −9（含新增 `src/Core/ThemeFile.cs` 668 行） |
| v2.9.3 | 2026-10-31 | `6805bbe` | P4 设置页主题入口 + 离屏预览；#7 克隆失败禁止保存；#4 `ICardActivation` 激活契约 | 13 文件，+594 / −36（含新增 `src/Core/ThemeCatalog.cs` 69 行） |
| v2.9.4 | 2026-10-31 | `055b3f9` | 修 AI 对话 / 常驻媒体卡外观不随设置变化：CLI 面板跟随新 Settings 与 monoFont，宿主换肤时重画底层 | 11 文件，+165 / −29 |
| v2.9.5 | 2026-10-31 | `856b7bd` | 源码遗留 S1+S2：单一 `ColorCode` 解析，删掉 6 处复制；非法颜色回落到 fallback 而不是变白 | 15 文件，+158 / −132（含新增 `src/Core/ColorCode.cs` 53 行） |
| v2.9.6 | 2026-10-31 | `c9842a9` | 源码遗留 S3+S4：删死字段 `_live`；两个 `async void` 加顶层兜底，异常不再逸出崩进程 | 7 文件，+82 / −12 |
| v2.9.7 | 2026-10-31 | `69cb3b4` | 源码遗留 S7+S12：对话上下文跟随 `Cli.MaxEntries`；设置页 / 校验保证最多一张交互卡 | 8 文件，+132 / −13 |
| v2.10.0 | 2026-10-31 | `0605fee` | 共享控件第一梯队（上）：`CardList` 主题化列表（虚拟化 / 空态 / 激活）+ `CardStatus`（转圈 / 进度 / 错误态） | 8 文件，+630 / −9（含新增 `CardList.cs` 206 行、`CardStatus.cs` 218 行） |
| v2.10.1 | 2026-10-31 | `d994c6e` | 共享控件第一梯队（下）：`CardHeader`/`CardToolbar`、`CardInput`、`CardDropOverlay` + 宿主拖入/拖出反馈 | 12 文件，+543 / −26（含新增 `CardHeader.cs` 126 行、`CardInput.cs` 144 行、`CardDropOverlay.cs` 101 行） |
| v2.10.2 | 2026-10-31 | `0dd75b6` | 第二梯队（上）：`CardRenderContext.Host` 透传 + `ClipboardService` + 串行可取消 `CardJobQueue` | 10 文件，+463 / −23（含新增 `CardJobQueue.cs` 177 行、`ClipboardService.cs` 129 行） |
| v2.10.3 | 2026-10-31 | `ab77ad9` | 第二梯队（下）：`ShellIcons`（扩展名图标 + STA 缩略图）+ `DragSource`（拖出阈值 / 文件 / 文本） | 8 文件，+457 / −18（含新增 `ShellIcons.cs` 294 行、`DragSource.cs` 70 行） |
| v2.11.0 | 2026-10-31 | `ecf4984` | 文件中转站 M1：拖入 / 引用 / 复制、列表、持久化、后台复制队列、设置区块 | 11 文件，+1106 / −25（含新增 `src/Cards/DropStationCard.cs` 914 行） |
| v2.11.1 | 2026-10-31 | `1f7e7f6` | 按钮视觉与 HUD 统一：幽灵描边替代实心胶囊；中转站清空降为普通语气并在空列表时禁用 | 9 文件，+128 / −77 |
| v2.12.0 | 2026-10-31 | `fded63a` | 文件中转站 M2：行内拖出、剪贴板粘贴、复制进度 / 速度 / 取消、移动模式、丢失清理；按钮与列表留白对齐 AI 面板 | 10 文件，+530 / −57 |
| v2.12.1 | 2026-10-31 | `aead3aa` | 文件中转站 M3 列表管理：搜索过滤、Ctrl/Shift 多选与批量操作、自动清理丢失项、显示图标开关 | 9 文件，+463 / −91 |
| v2.12.2 | 2026-10-31 | `78ed0a1` | 文件夹递归收纳：目录作为一条列表项，Copy / Move 保留子目录与空目录；运行时扩展卡片调研文档 | 9 文件，+757 / −106 |
| v2.13.0 | 2026-10-31 | `4956352` | 拆分宿主上帝类第一步：`CardSlot`/`CardHost`、`CardLayoutCoordinator`、`OverlayIntro` | 9 文件，+541 / −379 |
| v2.13.1 | 2026-10-31 | `5eb0bea` | 拆分宿主上帝类第二步：`HotkeyRouter` 独立，热键注册 / 回退 / 分发移出控制器 | 7 文件，+345 / −230 |
| v2.13.2 | 2026-10-31 | `44670f4` | 拆分宿主上帝类第三步：`TrayController`、`CommandModeController` 独立 | 8 文件，+394 / −187 |
| v2.13.3 | 2026-10-31 | `1802dcf` | 评审报告 P1-1..P1-10：配置修复 / 原子写 / Key 备份 / 聊天卡回滚 / 中转站生命周期 / 媒体与采样线程 / URL 安全 | 21 文件，+1640 / −448 |
| v2.13.4 | 2026-10-31 | `eaa479c` | 评审报告 P2 高价值项：句柄/定时器泄漏、热键旧绑定、命令输出上限与日志脱敏、主题 1MB、队列累积、音量副作用、PDH 状态、ffmpeg 代次 | 16 文件，+1046 / −170 |
| v2.13.5 | 2026-11-01 | `7920969` | 2.13.4 审阅意见：中转站孤儿/合并、热键路由、Chat 快照、DPAPI/备份、版本号、Replace 回退、命令脱敏、解码器切换、媒体 Join | 20 文件，+1199 / −204 |
| v2.13.6 | 2026-11-01 | 本次提交 | 功能分支 `feature/runtime-card-loading`：运行时卡片插件（manifest + ALC + 启动早期注入 + 示例插件 + 未知 Kind 保留） | 14 文件，+496 / −30 |
| v2.14.0 | 2026-11-01 | 本次提交 | 运行时插件完善：影子复制、缺失插件「插件不可用」占位卡、manifest / Kind 校验与加载报告、`--plugin-dev` 纯文字卡热重载、延迟 ALC 弱引用验证、设置页引用释放、`publish.bat` 插件备份 | 10 文件，+865 / −98，另新增 2 个源文件（38 + 327 行） |
| v2.14.1 | 2026-11-01 | `730fd39` | 方案 B 第一步：拆出独立 `MirrorpondHUD.Contracts` 契约程序集；宿主 `TypeForwardedTo` 兼容旧插件；插件 ALC 对宿主与 Contracts 都返回 `null`；示例插件改引 Contracts | 22 文件，+103 / −9（15 个契约源码文件原样迁出，另新增契约工程 / `TypeForwards.cs`） |
| v2.14.2 | 2026-11-01 | `f67a255` | 方案 B 第二步：`ConfigStore.SettingsNormalizer` 委托注入 `CardModel.Normalize`，拆掉 Core→Cards 编译依赖，行为不变 | 4 文件，+20 / −6 |
| v2.14.3 | 2026-11-01 | 本次提交 | 方案 B 收尾：版本 2.14.3；`ThemeTokens` / `ThemeResolver` 迁入 Contracts（宿主类型转发）；SelfTest 契约身份断言；最终验证 | 5 文件，+30 / −10（文档同步另计） |
| v2.14.4 | 2026-11-01 | `ef70cea` | 删除宿主 `TypeForwards`，插件 API 升到 2：`apiVersion=1` 旧插件被明确拒绝、宿主不崩；示例 manifest 0.2.0 / apiVersion=2 | 5 文件，+5 / −57 |
| v2.14.5 | 2026-11-01 | 本次提交 | 方案 B 程序集边界完成：拆出 `MirrorpondHUD.UiKit`（8 个共享 WPF 控件迁入、只依赖 Contracts），宿主 ProjectReference；插件 ALC 对宿主 / Contracts / UiKit 都走默认 ALC；三工程版本 2.14.5 | 11 文件，+23 / −14，另新增 2 个文件（UiKit 工程 31 行 + AssemblyInfo 4 行）；文档同步另计 |
| v2.14.6 | 2026-11-01 | 本次提交 | 低风险清理：删 `CardPluginHandle.EntryType` 与 `SettingsMigration` 无调用重载；新增「插件引用宿主程序集」明确拒绝；过期注释 / 失效文档路径清理；版本 2.14.6 | 8 文件，+26 / −19（文档同步另计） |
| v2.14.7 | 2026-11-01 | `abcbcec` | 删除旧 Kind 别名与旧 Schema 迁移（开发阶段无用户）：clock/metrics/keys/text 不再转 infotext，旧 Schema 按损坏处理 | 11 文件，+30 / −434 |
| v2.14.8 | 2026-11-01 | `633e9d6` | Contracts 瘦身：内置卡设置 Command/Media/Chat、DPAPI SecretStore、默认内容迁回宿主，Contracts 只留通用契约 | 11 文件，+351 / −358（含新增 `BuiltInCardSettings.cs` 316 行、`CardDefaults.cs` 21 行） |
| v2.14.9 | 2026-11-01 | 本次提交 | 最终审阅修复：`CardSettings.Kind` 默认值 `metrics`→`infotext`、README 设置示例改 `Extras.command/media/chat`（P1×2）、旧迁移/旧 Kind 注释与 SelfTest 夹具清理（部分 P2）；版本 2.14.9 | 10 文件，+18 / −25（源码部分，文档同步另计） |
| v2.15.0 | 2026-11-01 | `78d3381` | UiKit 第一优先表单控件（Slider/Toggle/Select/Number/Color/Segmented/FormRow/SettingsForm）+ 根目录 DLL 卡片插件开发指南；SelfTest 表单控件回归 | 6 文件，+1365 / −4 |
| v2.16.0 | 2026-11-01 | `6406d96` | 6 张内置卡全部 DLL 插件化（宿主内置 0）；新增宿主服务契约；UiKit 媒体控件化；插件 API 仍 2 | 60 文件，+1568 / −1557 |
| v2.17.0 | 2026-11-01 | `27b8bbd` | 第二优先数据展示控件第一批：CardTable（虚拟化 / 排序 / 选中）、CardBadge、CardTag、CardMetricTile、CardGauge、CardProgressRing；版本三件套 + 6 插件同步 2.17.0 | 18 文件，+1315 / −17 |
| v2.18.0 | 2026-11-01 | `1e1c6ac` | 第二优先第二批：CardSparkline / CardLineChart / CardBarChart / CardTree / CardTimeline；版本三件套 + 6 插件同步 2.18.0 | 19 文件，+2049 / −16 |
| v2.19.0 | 2026-11-01 | `d21773c` | 第四优先浮层与交互：CardModal / CardDialog / CardPopover / CardTooltip / CardContextMenu / CardToast；toast 置顶修复；版本三件套 + 6 插件同步 2.19.0 | 18 文件，+1513 / −16 |
| v2.20.0 | 2026-11-01 | `d8f36ab` | 移除卡片热插拔 / 热重载（`PluginDevReloader`、`--plugin-dev`、运行时注册表替换）；插件更新统一重启；根指南重写为自包含开发手册 | 24 文件，+32 / −767（文档同步另计） |
| v2.21.0 | 2026-11-01 | `0d687e9` | 引入 Lucide 1.66.0 开源图标字体（ISC）：2292 个码位常量 / 查询表、`CardIcon`、图标自检、许可证与文档；控件章节详写 | 23 文件，+7169 / −16（文档同步另计） |
| v2.22.0 | 2026-11-08 | `73837aa`…`2907be0`（12 个提交） | 2026-11 代码审阅 P0/P1：失败可见化（托盘 / 保存 / 启动 / 对话 / 中转站 / 命令行 / 媒体 / 桌面取图 / 指标 / JSON）、Log 重写 + `LogThrottle`、新增 `AGENTS.md` | 30 文件，+1116 / −246（版本号 15 文件另计、文档同步另计） |
| v2.23.0 | 2026-11-10 | 本轮 6 个提交 | 2026-11 审阅第二批收尾 + 第三批结构性拆分：StationView / OverlayController / SettingsWindow / SelfTest 拆分；原子写共用 + CommandLineMode；剩余日志 / 契约 / 文档 / 风格收尾 | 58 文件，+6304 / −4618（版本号与版本记录另计） |
| v2.24.0 | 2026-11-10 | 本轮 4 个提交 | Schema 7（玻璃模糊字段合并 / DesktopFeed 更名 / Chat 别名迁移）、GlassRuntimeState 单源、回收站删除、UiKit 控件画廊、外部引用清理 | 55 文件，+1876 / −301（版本号与版本记录另计） |
| v2.25.0 | 2026-11-10 | 本轮 2 个提交 | 卡片拖动跟随、呼出/消失 160ms 淡入淡出 + 8px、补位/自动对齐 180ms ease-out | 24 文件，+520 / −153（版本号与版本记录另计） |
| v2.26.0 | 2026-11-10 | 本轮 2 个提交 | 非常驻卡（命令卡）呼出/收起动画 + 布局调度不再打断动画；Reicon 图标换 Lucide（键帽保留） | 14 文件，+165 / −87（版本号与版本记录另计） |
| v2.27.0 | 2026-11-10 | 本轮修复+采样 | 审阅复核修复：中转站根路径/列表只读、主题名、ConfigStore I/O 三态、保存回滚、复制任务出 UI 线程、ffmpeg 热更新、玻璃边界、唤醒重试、CTS/模板/Chat 签名；新增 `--perf` 基线 | 31 文件，+765 / −164（版本号与版本记录另计） |
| v2.28.0 | 2026-11-10 | UX 批次 | 未保存提示、托盘/设置区块失败反馈、减少动效、边缘吸附、GIF 预算、卡片复制/拖动排序、命令历史、颜色/热键内联校验 | 18 文件，+509 / −13（版本号与版本记录另计） |
| v2.29.0 | 2026-11-11 | 性能 + 模块化 + 混合 DPI | TextCanvas 排版缓存、GlassFeed 缓冲复用、`ICardDefaultProvider` 默认卡注册表化、删除 `ICardHostAware`、L-13 物理像素定位 / 4K@300% 实测 | 19 文件，+864 / −297（版本号与版本记录另计） |
| v2.30.0 | 2026-11-11 | 终末地 M1–M6 | 两套终末地主题、圆角跟随配置、Success/Warning 令牌、等宽读数、CardHeader 铭牌、六种装饰纹样；M7/M8 可行性调研 | 18 文件，+552 / −41（主题与 UI 文档另计） |
| v2.31.0 | 2026-11-11 | M7/M8 与边界拖动 | 四档动效 + 循环效果（None/Breath/Scanline/Pulse，时长/幅度可调，注明 GPU 代价）、`appearance.motion` 主题数据、跨 DPI 拖动修复、状态色取色器 | 13 文件，+720 / −57（文档另计） |
| v2.32.0 | 2026-11-11 | 等高线 + 纹样密度 | 按 `samples/ContourLine` 移植地形等高线（级数/均衡/起伏/平滑/最小闭环），删除首/计曲线与注记；新增 `LoopEffect=Contour` 原地形变与纹样密度 | 15 文件，+1,546 / −83（文档另计） |
| v2.33.0 | 2026-11-11 | UX 收口 + 等高线性能 | 删除卡片铭牌；补齐设置上下文显隐；等高线 30fps + 基础网格缓存 + 后台几何；状态色预览；系统亚克力禁圆角；拖拽以被抓卡为对齐基准并修错位；中转站留白；文字左/中/右修复 + 跟随卡片对齐 | 约 34 文件，+1,469 / −330（版本号与文档另计） |
| v2.34.0 | 2026-11-11 | 现代 C# 治理 + 机械语法 | 固定 LangVersion 12 / Directory.Build.props / editorconfig / gitattributes；manifest 版本断言；全仓 file-scoped namespace、表达式体、target `new()`、`out var`、`is null`、安全插值；保留 DTO 字段、P/Invoke、catch、XAML 名 | 约 152 文件，+41,985 / −43,367（绝大部分为缩进/namespace 重排） |
| v2.35.0 | 2026-11-11 | 终末地 M2–M8 | 零偏移阴影；左缘选中条；按钮实心/4px 微圆角；分段进度；编号/面包屑/页脚；角括号；切角角标与主行动 | 41 文件，+1,556 / −506（含 5 个新 UiKit 原语与实现记录） |
| v2.36.0 | 2026-11-11 | 选项化与卡片收口 | M2–M8 七个独立开关；信息/文本卡去页头页脚；页脚模板；媒体对齐对话卡并放松间距；中转站搜索对齐 + 大/中/小图标/列表四视图；退出软件不弹未保存 | 47 文件，+1,351 / −291（含 4 个新源文件） |
| v2.37.0 | 2026-11-11 | 选中态与动效 | M3 改为 4px 满高左缘条并覆盖图标网格；整体显隐动效开关；卡片左/右滑入滑出；设置页与插件设置去括号、说明精简 | 34 文件，+300 / −113 |
| v2.38.0 | 2026-11-11 | M3 方向与设置结构 | 左缘条收窄到 2px；大/中图标改 3px 下缘条；设置组重排并全部可折叠、标题加大；托盘/卡片菜单统一现代样式并裁为四项；描述继续精简 | 34 文件，+851 / −168（含新增动效调研文档） |
| v2.39.0 | 2026-11-11 | Endfield 设置页 | 设置页暗/亮调色板与标题栏切换；M3 图标下缘条、窄左条；动效档位改为优雅/标准/简短/无；脉冲与扫描线粗细；整条卡片标题栏拖动排序；投影加柔和环境层与 1px 接触阴影 | 31 文件，+475 / −172 |
| v2.40.0 | 2026-11-11 | 设置窗收口 | 去掉 Windows 标题栏改为自绘融合标题栏；卡片仅六点抓手可拖并带跟随浮层；热键全局一组、卡片按模块分组；滑块/复选框 Endfield 化；主题文件补循环粗细；旧菜单全部套新样式 | 30 文件，+455 / −112 |
| v2.41.0 | 2026-11-11 | 圆角与交互补完 | 设置窗透明圆角+投影；等高线 1.0x=10 秒；滑入“跟随对齐”；主题预览底色可调；菜单白底黑字/黑底白字；暗色保存按钮黑底黄字；拖动跟随改折叠标题栏并带让位动画 | 34 文件，+728 / −114 |
| v2.42.0 | 2026-11-12 | 菜单与粒子文字 | 菜单项入集合即修正标题前景；移除设置窗 14px 透明外框；信息文本卡新增粒子聚字动效（骨架触发、350–1800 点、30fps、约 1 秒停） | 36 已跟踪文件，+1134 / −117；另新增 ParticleTextLayer 302 行（含未提交 2.41） |
| v2.43.0 | 2026-11-12 | 滚动条、粒子参数与富内容样式 | 设置页滚动条 Endfield 化；粒子大小/数量/速度/就近/几何采样可配，默认就近、瞬时凝固；文字颜色默认白；富内容卡补描边/加粗/行高/CLI 对齐；samples 三工程排除 | 54 文件，+4539 / −150（含未提交 2.41/2.42） |
| v2.43.1 | 2026-11-12 | 粒子凝固与启动动画互斥 | 修正凝固计时（此前永不切回文字）；末排按画布尺寸重采样；粒子改为无惯性指数逼近；粒子启用时跳过启动打字动画并从设置页收起入口；骨架折叠数字/速率单位，消除指标卡周期重播 | 源码 8 文件，+232 / −65（版本号 15 文件与文档同步另计） |
| v2.43.2 | 2026-11-12 | 粒子持续触发、按键裁切与显隐横移 | 数字刷新也触发粒子；首帧/新增粒子直接落在目标点，不聚拢不散开；粒子目标按半径夹取，修按键卡末排只露上半；右对齐堆叠固定右边缘并在显隐时保留 X；新 logo 黑/白/终末地黄三套 ICO | 源码 7 文件，+198 / −73（版本号 15 文件、文档与 logo 资源另计） |
| v2.44.0 | 2026-11-12 | 逐字粒子、拖拽限位与设置窗重构 | 按字符差异遮罩：未变文字保持普通，变化字符走粒子；DrawingVisual 精确采样，修复粒子偏移；右侧拖拽按卡片矩形夹取；设置窗改为双栏一体化、悬浮按钮、底部明暗、自绘窗口钮、22px 圆角；ICO 全尺寸统一母版，设置用 256px PNG | 源码 9 文件，+445 / −184（版本号 15 文件、文档与资源另计） |
| v2.44.1 | 2026-11-12 | 设置窗细节与浅色图标 | 选中导航 hover 不再盖黄；窗口圆钮改用次按钮配色；滚动条内缩圆角；分隔线加长；暗色保存按钮整块黄色黑字；左栏 248→220；顶部 60px 可拖动窗口；去掉窗口外透明边框；黄色/白色 ICO 去除黑填充弧线，新增黑主体+黄涟漪浅色 ICO | 源码 6 文件，+52 / −33（版本号 15 文件、文档与图标资源另计） |
| v2.44.2 | 2026-11-12 | 品牌图标与设置窗收尾 | 手工 SVG 生成纯黄 / 深黄 PNG+ICO，随明暗切换标题栏与窗口图标；滚动条按方向设最小尺寸，修右侧直角；主按钮文字显式取按钮前景色；关闭 DWM 圆角与非客户区渲染，去掉内层圆角外的系统阴影 | 源码 3 文件（版本号 16 文件、文档与图标资源另计） |

---

## 1. v2.4.1（`82a8f80`，标签 `v2.4.1`）

### 背景

AI 对话卡还是「输入框 + 聊天记录」的普通表单样式，Key 以明文写进 `settings.json`；桌面亚克力切窗口时玻璃明显慢半拍。

### 改动

1. **AI 对话卡改成命令行（CLI）样式**：第一行模型名 + 右侧 `[单次] / [轮询]`，一条细横线，下面 `>` 提示符输入行 + 等宽字体记录（用户行暗、回复行亮）；卡片上不再放按钮。
2. **单次 / 轮询、清空上下文移到「热键」页**（`ICardHotkeySource` / `ICardHotkeyTarget`；`chat.toggle-mode` 默认 `Ctrl+Alt+Shift+M`，`chat.clear` 默认留空），改模式立刻落盘；回答期间输入框只读而不禁用，焦点留在提示符后面。
3. **API Key 用 Windows DPAPI 加密**（`crypt32`，当前用户 + 附加熵），`settings.json` 里只落 `dpapi:<base64>`；旧明文读入时自动加密并回写；设置页不回显。
4. **修切换玻璃实现后旧底板滞留**：系统亚克力 ↔ 桌面亚克力切换时先 `Retire` 另一块，三种实现互斥；`BackdropActive` 改成派生属性。
5. **视频窗一起排除出截屏**：视频窗是 owner 为卡片的独立顶层窗口，之前只排除了卡片窗口，桌面亚克力下截图里会剩一块视频画面。
6. **切窗口时玻璃跟手**：加全局 `WinEvent` 钩子（`EVENT_SYSTEM_FOREGROUND / MINIMIZE / MOVESIZEEND / SWITCHEND` + `OBJECT_SHOW/HIDE`，跳过本进程）即时补帧，40 ms 后再补一帧；整叠卡片的并集区域只从屏幕读一次进共享 DIB，各卡从内存 DC 里拉伸自己那块。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/ChatCard.cs` | +295 / −146 | 终端版式、热键动作、只读而非禁用、点卡片聚焦 |
| `src/Core/SecretStore.cs` | +147 / 新增 | DPAPI 加解密、`dpapi:` 前缀判定、解不开的识别 |
| `src/Core/ConfigStore.cs` | +18 / −1 | 读到旧明文 Key 时加密并立刻回写 |
| `src/Core/Settings.cs` | +77 / −1 | `ApiKey` / `PlainApiKey` / `HasApiKey` / `ApiKeyUnreadable`、对话热键默认值 |
| `src/Ui/AcrylicBackdrop.cs` | +333 / −26 | 旧底板回收、WinEvent 补帧、并集取屏、视频窗排除 |
| `src/Ui/CardEditor.cs` | +67 / −6 | Key 掩码、清除按钮、失焦 / 保存时提交 |
| `src/Ui/OverlayWindow.xaml.cs` | +58 / −37 | 三种实现互斥、`RetireSystem/RetireAcrylic`、排除重设 |
| `src/Ui/SettingsWindow.xaml` | +18 / −5 | Key 输入框与提示、清除按钮 |
| `src/Ui/SettingsWindow.xaml.cs` | +28 / 新增 | Key 提交 / 掩码状态、自检入口不变 |
| `src/SelfTest.cs` | +90 / −4 | 新增「Key加密」「对话热键」两项自检 |
| `docs/cards-architecture.md` | +35 / −9 | 终端样式与 Key 存储的说明 |
| `docs/glass-implementations.md` | +6 / −1 | 视频窗排除 |
| `docs/chat-card.png` | 新增 | AI 对话卡截图 |
| `README.md` | +63 / −5 | AI 卡片、Key 加密、玻璃实现 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 |

### 实测

| 指标 | 改前 | 改后 |
|---|---|---|
| 屏幕变化 → 玻璃跟上 | 163 ms（中位）/ 229 ms（最坏） | **30 ms（中位）/ 49 ms（p90）** |
| CPU（4 张卡） | 4.2% | 4.8%（多出来的是并集区域那一次屏读） |

---

## 2. v2.4.2（`70343ef`）

### 背景

「桌面亚克力模式定期规律地从上到下变深一下」+「能否用 GPU 加速」。测量结论：模糊只占 0.61 ms，**慢的是取图**——GDI 读屏一次要等 DWM 合成，18.6 ms 且堵 UI 线程。

### 改动

1. **新增 `src/Ui/DesktopFrameSource.cs`**：手写 vtable 调用 COM（不引 NuGet），`IDXGIOutput1::DuplicateOutput` + `CopySubresourceRegion`（只拷卡片整叠区域）+ `Map` + `RtlMoveMemory`。
2. **同期重画改成同步绘制**：`GetDC(hwnd)` + `StretchBlt` 直接贴，少一个「已失效未重画」的中间状态；帧与上一帧差 ≤2 就不重画。
3. **安全网**：按系统生成号选 `DuplicateOutput` 的 vtable 下标（26200 = 22，更早 = 19，未验证的走 GDI）、`GetDesc` 验收、首帧黑帧预热、`ACCESS_LOST` 重建、闲置 5 秒释放、`MIRRORPOND_GLASS_SOURCE=gdi|dup`。
4. 取图便宜后刷新从 200 ms 提到 100 ms；新增两个诊断开关 `MIRRORPOND_GLASS_TRACE` / `MIRRORPOND_RAW_TRACE`。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Ui/DesktopFrameSource.cs` | +498 / 新增 | DXGI 桌面复制、vtable 索引、区域拷贝、失败回退、诊断 |
| `src/Ui/AcrylicBackdrop.cs` | +236 / −3 | 改用 `DesktopFrameSource`、同步绘制、判同帧、共享 DIB |
| `docs/glass-implementations.md` | +116 / −2 | §4.3：实测数字、风险、验证方式 |
| `README.md` | +1 / −1 | 版本号与说明 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 |

### 实测

| 指标 | GDI | DXGI 桌面复制 |
|---|---|---|
| 一轮取图 | 18.6 ms（等 vsync，堵 UI 线程） | **0.1 ms（桌面没变）/ 1–1.5 ms（新帧）** |
| 玻璃落后屏幕 | 46 ms（中位） | **16 ms（中位）/ 52 ms（p90）** |
| CPU（4 张卡） | 4.8% | 7.6–9.8%（帧率翻倍带来的） |
| 内存 | — | +13 MB |

采样图与 GDI 路径逐字节一致（190×46 取样 BMP 差 0）。

---

## 3. v2.4.3（`aabe441`）

### 背景

- 取图方式只在环境变量里能切，用户改不了；
- 仍偶发「玻璃闪一下 / 突然变清晰」。

### 改动

1. **取图方式进设置**：「设置 → 外观 → 高级（实验性）→ 取图方式」：自动 / GPU 加速（DXGI）/ CPU 读屏（GDI）；`Settings.Style.GlassSource` 参与持久化与归一化，环境变量仍然优先。
2. **修闪烁根因**：`FinishFrame` 把模糊图写进 DIB 的动作在「与上一帧相同」的提前返回**之后**，桌面静止时 DIB 里留的是**未模糊的原图**，任何 `WM_PAINT` 都会把它贴出去。改法：先无条件写模糊图，只跳过重画；底板没动时 `SWP_NOREDRAW`；贴完 `ValidateRect`。
3. 设置页根据玻璃实现显示 / 隐藏对应行，并写了「为什么自动模式可能退回 CPU」的提示。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Core/Settings.cs` | +30 / 新增 | `GlassSource` 字段、`NormalizeGlassSource`、归一化夹取 |
| `src/Ui/DesktopFrameSource.cs` | +16 / −6 | `TryCreate(preferred, out source, out reason)`：按设置决定，环境变量优先 |
| `src/Ui/AcrylicBackdrop.cs` | +102 / −13 | 先写模糊图再判重画、`SWP_NOREDRAW`、`ValidateRect` |
| `src/Ui/OverlayWindow.xaml.cs` | +4 / 新增 | 把 `GlassSource` 传给取样层 |
| `src/Ui/SettingsWindow.xaml` | +15 / 新增 | 取图方式下拉、提示行 |
| `src/Ui/SettingsWindow.xaml.cs` | +40 / 新增 | 状态联动、tag 映射、提示文案 |
| `docs/glass-implementations.md` | +58 / 新增 | §4.4：根因、修法、清晰度对比表 |
| `README.md` | +3 / −2 | 设置项说明 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 |

### 实测

同一块区域两种路径的「清晰度」（高频能量，越小越糊）：

| 路径 | 清晰度 |
|---|---|
| `WM_PAINT` 贴出来的（闪烁那一帧） | 21–28 |
| 新取的一帧（正常） | 0.56–1.26 |

差 20–25 倍，正好是「原图 vs 模糊图」，确认了根因。

---

## 4. v2.4.4（`05857ce`）

### 背景

两个观感问题：**真亚克力圆角外多出一圈更大的透明圆角**、**每张卡片顶部周期性突然变深**。根因是同一个：模糊图原先画在一块**独立的底板窗口**上，和卡片是两个被 DWM 分别合成的窗口（半径不同 → 露边；差 1–2 px → 顶部露一条底板）。

### 改动

1. **删掉底板窗口**：`src/Ui/AcrylicBackdrop.cs`（1424 行）删除，新增 `src/Ui/GlassFeed.cs`。取样循环（DXGI / GDI、并集一次读、缩小、方框模糊）保留，最后一跳从「GDI 贴窗口 DC」改成 **`BitmapSource` → 卡片自己的玻璃层**（`OverlaySurface.SetGlass`，兼容实现早就在用的通路）。
2. 顺带删掉 `DWMWA_SYSTEMBACKDROP_TYPE`、DWM 圆角、「底板要排除自己」那套逻辑。
3. **模糊强度 / 刷新帧率 / 取图方式进设置**（外观 → 高级（实验性））；默认 18 px / 10 帧 / 自动。
4. `PixelFormats.Bgr32`（不是 Bgra32）：屏幕 DC 数据 alpha 全 0，用 Bgra32 会整块透明。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Ui/GlassFeed.cs` | +860 / 新增 | 卡片内玻璃：取样、缩放、方框模糊、判同帧、写入 `Surface.SetGlass`、可用性判断、追踪 |
| `src/Ui/AcrylicBackdrop.cs` | −1424 / 删除 | 底板窗口整体移除 |
| `src/Ui/OverlayWindow.xaml.cs` | +34 / −49 | `Attach` / `Detach`、排除截屏、玻璃激活 / 收尾、兼容定时器保留 |
| `src/Core/Settings.cs` | +10 / −1 | `GlassBlur` / `GlassFps` 字段与夹取 |
| `src/Ui/SettingsWindow.xaml` | +32 / −4 | 模糊强度 / 刷新帧率滑杆、取图方式、提示 |
| `src/Ui/SettingsWindow.xaml.cs` | +29 / −20 | 行显隐、数值读写、提示文案 |
| `docs/glass-implementations.md` | +56 / 新增 | §4.5：根因、改法、CPU 实测、验证日志 |
| `README.md` | +4 / −4 | 桌面亚克力描述与设置入口 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 |

### 实测

- 4 张卡、20 秒平均、占单核：**5 帧 3.4% / 10 帧约 6–8% / 15 帧 7.7%**，基本随帧率线性；比 2.4.3 底板方案（10 帧 4.4%）高，因为现在每帧要经 WPF 重画卡片。
- 启动日志：`玻璃画面已画进卡片：157x30（模糊半径 9px，取图后端 DXGI 桌面复制）`；`EnumWindows` 里已没有 `MirrorpondHUD.AcrylicBackdrop` 窗口。
- 圆角 / 顶部暗带属于结构问题，改后**不可能再出现**（同一窗口、同一次合成、圆角由卡片自己的 `CornerRadius` 裁剪）。

---

## 5. v2.4.5（`f4b2b8b`）

### 背景（用户一次提了 7 条）

文字不居中、Reicon 字形偏高；拖动时玻璃不刷新；命令行面板外观要和 AI 面板一致并删掉多余外观设置；每条问答 / 命令要独立小面板 + 独立滑块；滑块要与卡片风格统一（模块化）；AI 与命令行归为「CLI 交互面板」，最大宽度 / 高度 / 小面板高度进设置；做一份外观主题调研。

### 改动

1. **新增 `src/Ui/Controls/CliUi.cs`**：`CliPanelView`（标题行 / 分隔线 / 记录区 / 输入行 / 状态行）、`CliEntryPanel`（每条记录的内部小面板，自带滑块与高度上限）、`CliScrollBars`（按前景色生成并缓存 `ScrollBar` 样式，挂到子树 `Resources`，只影响该面板）、`CardPalette`（取色 / 派生灰阶）、`ICliFocusTarget`（`Begin` / `FocusInput` / `Cancel`）。
2. **命令行面板从 `TextCanvas` 自绘改成富内容面板**：删掉窗口里的隐藏输入框与宿主自绘历史（`OverlayController` −177 行），宿主只负责唤起、抢前台、把焦点交给输入行；工具 / 目录 / 超时仍属于每张命令行卡片。
3. **每条命令 / 每轮问答一块内部小面板**，各自滚动；整块超过上限再用外层滑块。
4. **新设置「外观 → CLI 交互面板」**：最大宽度 460 / 最大高度 420 / 内部小面板最大高度 140 / 最多保留 12 条；删除已失效的「超长单行截断 / 单行字符数」与 AI 卡片的独立宽度。
5. **`TextCanvas` 图标与居中**：所有 run 排同一条正文基线；图标 / 键帽按 `BuildGeometry` 的真实墨迹中心对齐（带缓存）；行高把图标占位算进去；整块文字在卡片内水平 + 垂直居中。`IconScale` 语义改为「1.0 = 与文字等高」，默认 1.45 → 1.15，`SchemaVersion 4` 一次性迁移。
6. **拖动时玻璃跟手**：截屏排除节流到 2 秒一次（原来每个鼠标移动都 `EnumWindows` + `SetWindowDisplayAffinity`，把取样定时器挤掉）；拖动中按合成帧补取样（`DispatcherPriority.Render`，`GlassFeed.RequestFrame` 按后端 16 / 55 ms 节流），松手再补一帧。
7. **主题调研**：`docs/theme-system.md` + 三份示例主题（`.mptheme`，内容为 JSON）。
8. **验收工具**：`--screenshot-cards` 现在包含命令行卡，`MIRRORPOND_CLI_DEMO=1` 时给 CLI 面板塞样张；`--screenshot-settings` 支持加高窗口与 `MIRRORPOND_SETTINGS_SCROLL=1` 滚到底；命令面板补执行日志。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Ui/Controls/CliUi.cs` | +513 / 新增 | 面板骨架、内部小面板、滑块样式、取色、焦点接口 |
| `src/Ui/TextCanvas.cs` | +122 / −27 | 墨迹对齐、行高含图标、整块居中、基线统一、缓存 |
| `src/Cards/ChatCard.cs` | +65 / −299 | 改成 `CliPanelView` 子类，每轮问答一块小面板 |
| `src/Cards/CommandCard.cs` | +167 / −5 | 改成富内容面板（`CommandView`），命令执行与日志 |
| `src/Ui/OverlayController.cs` | +25 / −177 | 删掉自绘命令行与历史 / 输入 / 取消令牌，改为唤起 + 交焦点 |
| `src/Ui/OverlayWindow.xaml` | +1 / −21 | 删掉隐藏 `CommandInput` 输入框 |
| `src/Ui/OverlayWindow.xaml.cs` | +75 / −53 | `BeginCommandInput` 改为激活 + 交焦点；截屏排除节流；拖动补帧；`GLAS` 追踪 |
| `src/Ui/OverlaySurface.cs` | +3 / 新增 | `ContentElement`（把焦点交给 CLI 面板） |
| `src/Ui/GlassFeed.cs` | +22 / 新增 | `RequestFrame(force)`：拖动即时补帧，按后端节流 |
| `src/Core/Settings.cs` | +61 / −10 | `CliSettings`（宽 / 高 / 小面板高 / 条数）、`IconScale` 默认值与语义、命令行截断默认关 |
| `src/Core/SettingsMigration.cs` | +17 / 新增 | v3 → v4：旧默认 1.45 迁移到 1.15 |
| `src/Ui/CardEditor.cs` | −38 | 删掉 `ChatWidth`、`Truncate`、`MaxLineChars` 等已失效绑定 |
| `src/Ui/SettingsWindow.xaml` | +40 / −14 | 新增 CLI 尺寸组、删截断类行、AI 宽度行、图标提示改写 |
| `src/Ui/SettingsWindow.xaml.cs` | +52 / 新增 | CLI 尺寸框读写 / 校验 / 提示 |
| `src/Ui/Screenshots.cs` | +80 / −1 | 命令行卡进截图、CLI 样张、设置页加高 / 滚到底 |
| `docs/theme-system.md` | +165 / 新增 | 主题方案：现状、方案对比、`.mptheme` 格式、映射、流程、风险 |
| `docs/themes/midnight.mptheme` | +45 / 新增 | 示例主题 |
| `docs/themes/paper.mptheme` | +45 / 新增 | 示例主题（浅色） |
| `docs/themes/terminal-green.mptheme` | +45 / 新增 | 示例主题（复古终端） |
| `docs/cards-architecture.md` | +45 / −6 | §9 CLI 交互面板；命令行字段与生命周期更新 |
| `docs/glass-implementations.md` | +34 / 新增 | §4.6：拖动刷新的两个原因与实测 |
| `README.md` | +24 / −16 | CLI 面板、图标语义、设置项、文档索引、版本号 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 |

### 实测

| 项 | 改前 | 改后 |
|---|---|---|
| 文字块左右留白（422×60 卡） | 16 / 62 | **16 / 16** |
| 文字块上下留白 | 15 / 6 | **14 / 12** |
| 图标 vs 文字字形高 | 16 vs 11 px，中心差 3.5 px | 13 vs 11 px，**中心同一行 `cy=12.5`** |
| 拖动中取帧（桌面亚克力） | 9.2 帧/秒（按设置的 10） | **34.8 帧/秒**（间隔 28.7 ms） |
| 拖动中取帧（兼容实现） | 5.6–6.3 帧/秒/卡 | **21.1 帧/秒**（被拖那张） |
| AI 面板宽度 | 380（每卡设置） | 460（CLI 面板设置，可改） |

- `--selftest`：**失败项 0**。
- F9 端到端（桌面亚克力模式）：`命令行模式：前台=True，键盘焦点在面板输入行=True` → `命令行完成：退出码 0，输出 5 字`。
- 注：这个模式下卡片被排除在截屏之外，所以观感验收用的是离屏渲染（`--screenshot-cards`）与端到端抓图，不是屏幕截图。

---

## 6. v2.5.0（本次提交，标签 `v2.5.0`）

### 背景

做了一轮模块化现状评审（`docs/modularity-review.md`），查出宿主 4 处可直接修的问题：
命令行一开其它卡片停更、富内容契约 `UpdateContent` 从未接线、每次应用设置都无条件重建全部富内容、
每张卡片各持一份整份配置的 JSON 深拷贝。本次只修这 4 条，不动架构。

### 改动

1. **命令行打开时其它卡片不再停更**：`RenderNow` 里的全局 `_commandMode` 栅栏删掉，
   只靠循环里的 `IsInteractive` 跳过交互卡自己。
2. **富内容按需重建**：新增 `ContentInputs` + `ContentSignature()`（字符串快照，存进 `CardSlot.ContentSignature`），
   `SyncCards` 比较签名——内容相关输入没变就 `RefreshSettings` + `UpdateContent`，变了才 `ReleaseContent` + `CreateContent`。
   签名不含 `Overlay.X/Y/Monitor/Locked`（拖动时每帧都在变），含 `Style` / `Cli` / 圆角 / 投影。
   用字符串快照而不是比较对象，是因为设置页直接改实时 `Settings`，应用那一刻拿不到“改前值”。
3. **`UpdateContent` 真正被调用**（原来是死契约）：`MediaCard.UpdateContent` 的同路径重绑保留用户暂停状态，
   换解码器重开后按原状态 `Play()` / `Pause()`；`ApplyVideoSettings` 改走 `Play()` / `Pause()`，让底部状态行同步。
4. **每卡配置不再整份深拷贝**：`BuildDialog()` 改为浅拷贝（`Style` / `Cli` / `Data` / `Behavior` / `Hotkeys` / `Cards` 共享引用），
   只有 `Overlay` 独立复制（窗口会改自己的 X / Y / 锁定）；删掉 JSON 深拷贝的 `CloneSettings`。
5. **新增文档**：`docs/modularity-review.md`（评审 + P0 实施记录 + 对文件中转站 / 快捷画板 / 外观重写的支撑评估）；
   `docs/theme-motion.md`（主题动效与控件样式调研，此前已在工作区、README 已引用，随本次一并入库）。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Ui/OverlayController.cs` | +116 / −21 | 内容签名 + 按需重建 + 配置浅拷贝 + 去掉渲染栅栏 |
| `src/Media/MediaView.cs` | +13 / −3 | 同路径重绑保留播放 / 暂停状态 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 2.4.5 → 2.5.0 |
| `README.md` | +2 / −0 | 设计资料索引（评审文档、主题动效调研） |
| `docs/modularity-review.md` | 新增 500 行 | 评审 + P0 实施记录 + 三个方向的支撑评估 |
| `docs/theme-motion.md` | 新增 582 行 | 主题动效与控件样式调研 |

### 实测

- `dotnet build -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**（5 个卡片模块注册、热键、键盘钩子、采样全部正常）。
- `--smoke 6 --smoke-visible`：退出码 0，5 张卡片建出，启动动画与毛玻璃正常。
- 未覆盖：应用设置时的签名比较与 `UpdateContent` 调用（没有 CLI 入口能驱动 `ApplySettings`），
  手工回归清单见 `docs/modularity-review.md` §7 / §8。

---

## 7. v2.6.0（本次提交，未打标签）

### 背景

评审文档里的 P1-1 / P1-2：新增一张**带设置项**的卡片，要同时改 `Settings.cs`、`CardModel`、`CardEditor`、
`SettingsWindow.xaml` 四处（其中三个是 700 ~ 1500 行的巨型文件），「加一个类即可」只在没有设置项的卡片上成立。
本次把「卡片自己的设置」整体交还给模块，并用命令行卡做试点。

### 改动

1. **`CardSettings` 不再认识具体卡片**：删掉 `Command` 字段，改为 `Extras`（`Dictionary<string, object>`）+
   `ExtrasAs<T>(key)` / `SetExtras(key, value)`。`Json` 增加 `Dictionary<string, object>` 绑定分支，
   模块设置按原样落盘、由模块自己强类型解析。
2. **配置结构 v4 → v5**：`SettingsMigration` 把每张**命令行卡片**旧的 `Command` 子对象搬进 `Extras.command`
   （其它卡片以前也各带一份拷贝，但从没被读过，不写进新配置）。迁移后立刻回写。
3. **三个模块契约**（`src/Cards/CardSettingsModule.cs`）：
   `ICardSettingsModule`（补默认值 / 归一化，`CardModel` 调用）、`ICardEditorSection`（模块自带设置区块）、
   `ICardSettingsValidator`（模块自带校验，宿主只拼卡片名）。
4. **命令行卡试点**：设置改从 `Extras.command` 读写；`CommandCardEditor.cs` 用代码搭出原来的设置面板
   （工具 / 自定义命令 / 工作目录 / 返回内容上限 / 提示符预览）；校验（自定义模板不能为空）也搬进模块。
5. **设置页瘦身**：`CardEditor` 删掉命令行的 8 个属性，`SettingsWindow.xaml` 删掉 70 行面板，
   改成一个 `ContentControl` 绑定模块区块；`SettingsWindow.xaml.cs` 删掉两个已无引用的目录选择处理器。
6. **测试与文档**：`--selftest` 新增「卡片设置=OK」（Extras 读写 + 模块区块创建）；
   `cards-architecture.md` 更新 JSON 示例与「带设置的卡片」模板；`modularity-review.md` §8.2 记录本轮实施。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/CardSettingsModule.cs` | 新增 45 行 | 三个模块设置契约 |
| `src/Cards/CommandCardEditor.cs` | 新增 259 行 | 命令行卡自己的设置区块 |
| `src/Core/Settings.cs` | +46 / −4 | `Extras` + 读写助手，schema 5 |
| `src/Core/Json.cs` | +5 / −0 | `Dictionary<string, object>` 绑定 |
| `src/Core/SettingsMigration.cs` | +71 / −16 | v4 → v5 迁移（只搬命令行卡） |
| `src/Cards/CommandCard.cs` | +50 / −8 | 实现三个契约，设置读写走 `Extras` |
| `src/Cards/CardModel.cs` | +11 / −2 | 改为调用模块的 `InitializeCard` |
| `src/Ui/CardEditor.cs` | +48 / −102 | 删命令行属性，加模块区块宿主 |
| `src/Ui/SettingsWindow.xaml` | +4 / −74 | 70 行面板 → 一个 `ContentControl` |
| `src/Ui/SettingsWindow.xaml.cs` | +10 / −44 | 传 `_working`、模块校验、删无用处理器 |
| `src/Ui/OverlayController.cs` | +8 / −8 | 签名改用 `Extras`，`CommandOf` 走模块 |
| `src/SelfTest.cs` | +38 / −12 | Extras 往返 + 模块区块断言 |
| `docs/cards-architecture.md` | +53 / −7 | JSON 示例、Extras 说明、带设置卡片模板 |
| `docs/modularity-review.md` | +57 / −22 | §8.2 实施记录与状态更新 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 2.5.0 → 2.6.0 |

### 实测

- `dotnet build -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**，逻辑自检新增「卡片设置=OK」。
- **迁移实测**（用真实的 schema 4 配置启动）：日志 `设置已从 SchemaVersion 4 升级到 5（卡片自己的设置搬进 Extras）`；
  迁移后 `SchemaVersion=5`、5 张卡片 Id 全部保留、`Style` / `Hotkeys` 完全一致、
  只有命令行卡获得 `Extras.command`（`Shell=cmd` 等旧值保留）、旧的 `Command` 键消失。
- `--smoke 4 --smoke-visible`：退出码 0，无异常。
- 未覆盖：设置页里**真实点击**模块区块（布局与交互需要手工确认），清单见 `docs/modularity-review.md` §8.4。

> 注意：schema 5 的配置用 v2.5.0（schema 4）的旧 exe 打开会忽略 `Extras`，命令行卡的设置会显示成默认值。
> 回退到旧版本前先把 `settings.json` 备份（迁移时也会自动留一份 `.bak`）。

---

## 8. v2.6.1（本次提交，未打标签）

### 背景

评审文档 P1-3：`CardModel.Normalize` 里还硬编码着旧 Kind 名单（`metrics` / `clock` / `keys` / `text`）
和 `module is InfoTextCard` 判断，模型层因此认识具体模块——加一种卡片就要再改一次 `CardModel`。

### 改动

1. **新增 `ICardLegacyAlias`**（`src/Cards/CardSettingsModule.cs`）：模块自己声明接管过哪些旧 Kind；
   `CardRegistry.TryResolveAlias` 统一解析，宿主不再维护名单。
2. **`InfoTextCard` 实现该接口**（接管 metrics / clock / keys / text），并把「预设按内容反推」搬进
   `InitializeCard`（`ICardSettingsModule` 的数据面契约）。
3. **`CardModel.Normalize` 去掉具体类型判断**：改成「别名解析 → 模块 `InitializeCard`」，行为与旧版一致。
4. **自检**新增旧 Kind 用例：`clock` / `text` → `infotext`，预设按内容恢复成 `clock` / `text`。
5. **文档**：`cards-architecture.md` 补 `ICardLegacyAlias`；`modularity-review.md` 标记 P1-3 完成。

### 一个容易踩的细节

`CardSettings.Preset` 的默认值是 `metrics`，**不是空**。所以旧配置里 clock / keys / text 卡片的预设
从来不是靠 Kind 直接赋值，而是靠「内容恰好等于某个预设的默认内容」反推（`InferPreset`）。
本次只是把这段逻辑从宿主搬进模块，行为保持不变；正因如此，自检用例必须用**真实默认内容**才能验证。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/CardSettingsModule.cs` | +12 / −0 | `ICardLegacyAlias` 契约 |
| `src/Cards/CardRegistry.cs` | +29 / −0 | `TryResolveAlias` 统一解析旧 Kind |
| `src/Cards/InfoTextCard.cs` | +19 / −1 | 认领旧 Kind，预设归一化进 `InitializeCard` |
| `src/Cards/CardModel.cs` | +7 / −7 | 删掉硬编码名单与 `is InfoTextCard` |
| `src/SelfTest.cs` | +20 / −0 | 旧 Kind 迁移用例 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 2.6.0 → 2.6.1 |
| `README.md` | +1 / −1 | 版本记录区间 |

### 实测

- `dotnet build -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**（`卡片模块=OK`，其中包含新增的旧 Kind 别名用例）。
- 未覆盖：无新增运行时路径，本次只改启动期归一化逻辑。

---

## 9. v2.6.2（本次提交，未打标签）

### 背景

v2.6.0 只把**命令行卡**的设置搬进了 `CardSettings.Extras`，媒体卡与对话卡仍是 `CardSettings` 上的 typed 字段，
设置页里也还留着两块手写面板。本次把这两张卡一起迁完：宿主不再认识任何一张具体卡片的设置。

### 改动

1. **配置结构 v5 → v6**：`SettingsMigration` 泛化成 `UpgradeCardExtras`，
   把 `Command` / `Media` / `Chat` 分别搬进 `Extras.command` / `media` / `chat`（只搬对应种类的卡片）。
2. **`CardSettings` 去掉 `Media` / `Chat` 字段**：`MediaCard.MediaOf` / `ChatCard.ChatOf` 负责读写 `Extras`。
3. **设置面板整体搬进模块**：新增
   `MediaCardSettingsView.xaml(.cs)`（约 250 行）与 `ChatCardSettingsView.xaml(.cs)`（约 200 行），
   属性名与 XAML 绑定保持原样，视觉零差异；`SettingsWindow.xaml` 删掉两块面板（约 190 行）与 6 个处理器。
4. **新增 `ICardSummary`**：卡片标题右侧的摘要由模块给（命令行 = 工具 + 目录、媒体 = 文件名、对话 = 模型名），
   宿主不再按 Kind 分支算文案。
5. **待提交草稿**：`CardEditor.CommitPendingEdits()` 在保存前遍历模块区块，把还没失焦的 API Key 草稿加密收下
   （旧实现是 `CardEditor` 上的 view-model 方法，随属性一起搬走了）。
6. **自检**：媒体 / 对话断言改走 `Extras`；Key 的 UI 行为改为针对 `ChatCardSettingsView` 验证。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/MediaCardSettingsView.xaml(.cs)` | 新增 | 媒体设置区块（原 `CardEditor` 属性 + `SettingsWindow` 面板） |
| `src/Cards/ChatCardSettingsView.xaml(.cs)` | 新增 | 对话设置区块（含 Key 草稿 / 清除逻辑） |
| `src/Cards/MediaCard.cs` | 设置 / 区块 / 校验 / 摘要四契约，读写 `Extras.media` | |
| `src/Cards/ChatCard.cs` | 设置 / 区块 / 摘要契约，读写 `Extras.chat` | |
| `src/Cards/Settings.cs` 等 | `CardSettings` 去字段、schema 6 | |
| `src/Ui/CardEditor.cs` | 删媒体 / 对话属性与面板，加 `ICardSummary` 与 `CommitPendingEdits` | |
| `src/Ui/SettingsWindow.xaml(.cs)` | 删两块面板与 6 个处理器、媒体校验 | |
| `src/Core/SettingsMigration.cs` | 泛化 `UpgradeCardExtras`（Command / Media / Chat） | |

### 实测

- `dotnet build -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**（含媒体 / 对话 `Extras` 往返、`ChatCardSettingsView` 的 Key 行为）。
- **迁移实测**（真实 schema 5 配置）：日志 `设置已从 SchemaVersion 5 升级到 6`；迁移后
  `SchemaVersion=6`、旧的 `Media` / `Chat` 键全部消失、对话卡出现 `Extras.chat`，
  `BaseUrl` / `Model` / `Mode` / `SystemPrompt` / `TimeoutSeconds` 与迁移前逐字段相同，`ApiKey` 仍是 `dpapi:` 密文，
  卡片 Id / Style / Hotkeys 全部未变。
- 设置页按 F10 打开：`设置窗口已打开`，无 UI 异常。
- 未覆盖：媒体卡设置区块的**实际点击**（当前配置里没有媒体卡），需要手工加一张媒体卡确认布局与「选择…/检测」按钮。

---

## 10. v2.6.3（本次提交，未打标签）

### 背景

评审 §9 的结论：下一步要做**快捷画板**与**文件中转站**，但宿主只有「键盘独占」一个输入概念
（`IsInteractive` 同时表示单槽、抑制钩子、不穿透），而且按住未锁定的卡片就会拖动整叠——
画板没法「画」，中转站也没法接住拖进来的文件（全项目没有一处 `AllowDrop`）。

### 改动

1. **拆出 `HandlesOwnDrag`**（`ICardModule` / `CardModuleBase`，默认 `false`）：
   为 true 时 `OverlayWindow` 关掉整卡拖动，鼠标事件完全交给内容。
   `IsInteractive` 保留原意（独占键盘 / 命令行单槽）；`NeedsMouseInput` 继续表示「内容要鼠标」。
2. **新增 `ICardDropTarget`**（`CanDrop` / `Drop`）：模块只声明「收哪些、收到后做什么」，
   窗口层 `AllowDrop` / `DragOver` / `Drop` 由宿主在 `WireInputCapabilities` 里统一注册，
   拖放判定与处理都包了异常兜底。
3. **接线时机**：建卡与每次应用设置都会重新接线，卡片种类不变也能同步能力变化。
4. **锁定语义明确**：锁定 = 点击穿透（`WS_EX_TRANSPARENT`），收不到拖放；要拖入先解锁。
5. **文档**：`cards-architecture.md` 增加「输入能力」四条对照表；`modularity-review.md` 把 P1-11 与拖放通道标记完成。

### 说明

- 本轮**没有**加 `NeedsKeyboardFocus`：它现在没有真实消费者，加进去就是新的死契约；
  等真有「要键盘但不要命令行单槽」的卡片再拆。
- 拖放只做到「宿主通道 + 模块接口」；中转站需要的文件图标 / 缩略图（`IShellItemImageFactory`）与
  每卡状态存储仍按 §9.3 排后续。

### 实测

- `dotnet build -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**。
- `--smoke 4 --smoke-visible`：退出码 0，启动与建卡无异常。
- 未覆盖：画板 / 拖放的实际鼠标交互（当前没有使用这两条能力的卡片），
  需要第一个用 `HandlesOwnDrag` / `ICardDropTarget` 的模块落地时手工验证。

---

## 11. v2.7.0（本次提交，未打标签）

### 背景

评审 §9 的阶段 B 还剩两项：**P1-8**（模块没有生命周期与宿主服务）和 **P1-12**（每卡状态存储）。
文件中转站和快捷画板都需要它们：一个要监听目录、记住文件列表；一个要持有笔迹草稿和撤销栈。

### 改动

1. **`ICardHost`**（`src/Cards/CardHost.cs`）：每张卡片一份的宿主服务——`Config`、`StateDirectory`、
   `ReadState` / `WriteState` / `DeleteState`、`RequestRender()` / `RequestLayout()`。
2. **`ICardHostAware`**：模块在卡片建卡 / 应用设置时 `Attach(host)`，删卡 / 退出时 `Detach(host)`。
   `OverlayController` 在 `CreateSlot`、`SyncCards`、删除循环、`Dispose` 四处接线，并处理异常。
   约定写进接口注释：**模块是单例，不能把 host 存进字段**，跨次状态放进内容控件或状态文件。
3. **`CardStateStore`**（`src/Core/CardStateStore.cs`）：每卡状态落在
   `<settings.json 目录>\cards\<卡片 Id>\`，与配置一起便携；按「临时文件 + 替换」原子写；
   卡片 Id 只允许字母 / 数字 / `-_`，文件名禁止目录分隔符与 `..`（防路径穿越）。
4. **自检**新增「状态存储=OK」：写入 / 回读 / 拒绝路径穿越 / 删除 / 不留 `.tmp`。

### 说明

- 这是**基础设施**：目前还没有模块实现 `ICardHostAware`。第一个消费者是文件中转站（文件列表）
  与快捷画板（草稿 / 撤销栈）。存储行为已由自检覆盖，Attach/Detach 接线在第一个消费者落地时会实际走到。
- 没有把状态塞进 `settings.json`：配置会越读越大，而且和 `Normalize` 的“补默认值、夹紧范围”打架。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/CardHost.cs` | 新增 | `ICardHost` / `ICardHostAware` 契约 |
| `src/Core/CardStateStore.cs` | 新增 | 每卡状态目录、原子写、路径校验 |
| `src/Ui/OverlayController.cs` | 每槽 `CardHost`，Attach / Detach 四处接线，`RequestRender` / `RequestLayout` 转发 |
| `src/SelfTest.cs` | 新增状态存储用例 |
| `MirrorpondHUD.csproj` / `README.md` | 版本号与文档区间 |

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**（`状态存储=OK`）。
- 未覆盖：Attach / Detach 的实际调用（还没有模块实现 `ICardHostAware`）。

---

## 12. v2.7.1（本次提交，未打标签）

### 背景

评审 P0-5：`RenderNow` 每 120 ms 遍历所有文字卡片，每张卡各建一份 48 键变量表（含 `DateTime.Now`、`GetTickCount64`），
同帧内各卡片的时间还可能差一秒；而时钟这种每秒才变一次的卡片也在按 8 帧/秒重算模板。

### 改动

1. **一帧一份变量表**：`RenderNow` 里按需构建一次 `Variables.Build(...)`，用 `ReadOnlyDictionary` 包一层，
   通过新的 `CardRenderContext(..., sharedVariables)` 构造重载传给每张卡片。
   这样同帧所有卡片的 `{time}` / `{uptime}` 完全一致，也省掉重复的字典构建与字符串格式化。
2. **模块声明刷新节奏**：`ICardModule.RefreshIntervalMs(CardSettings)`（默认 0 = 每帧）。
   `InfoTextCard` 按预设给出：系统信息 0（跟着采样走）、按键 250 ms、时钟 / 文本 1000 ms。
   宿主用 `CardSlot.LastRenderUtc` 做节流；卡片刚显示、设置刚应用时重置，保证立刻画一帧。
3. **只读约束**：共享变量表是只读包装，模块顺手改写会抛异常而不是串到别的卡片（接口注释里也写明按只读对待）。
4. **自检**：新增「渲染节流=OK」（共享字典实例被复用 + 三个预设的间隔符合预期）。

### 说明

- 节流只作用于**文字卡片**；富内容（图片 / 视频 / CLI 面板）本来就跳过逐帧刷新。
- 系统信息卡的间隔保持 0：采样间隔可由用户调到 100 ms，固定节流会让数字看起来"卡住"。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/CardModule.cs` | 共享变量表构造重载 + `RefreshIntervalMs` 契约与默认实现 |
| `src/Cards/InfoTextCard.cs` | 按预设声明刷新间隔 |
| `src/Ui/OverlayController.cs` | 每帧建一次变量表、节流、只读包装、显示/应用时重置时间戳 |
| `src/SelfTest.cs` | 渲染节流用例 |
| `MirrorpondHUD.csproj` / `README.md` | 版本号与文档区间 |

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**（`渲染节流=OK`）。
- `--smoke 5 --smoke-visible`：退出码 0，5 张卡片正常创建与刷新。
- 未做量化性能测量：收益主要在「少建 N−1 份变量表 + 时钟卡降频」，这两个都是代码级结论。

---

## 13. v2.8.0（本次提交，未打标签）

### 背景

评审 §9 阶段 C 的第一项：`ContentSignature` 把「内容」和「样式」混在一个签名里，导致换主题 / 改字号
也会重建全部富内容——画板笔迹、对话历史、视频进度全丢。外观重写要靠这条先修好。

### 改动

1. **签名拆两维**：`ContentSignature`（`Kind` / `Content` / `Extras`）与 `StyleSignature`
   （`Style` / `Cli` / `CornerRadius` / `Shadow`）分别存进 `CardSlot`。
2. **三分支决策**（`SyncCards`）：内容变 → 重建；只样式变 → 若模块实现 `ICardStyleAware` 就地换肤，
   否则回退重建（CLI 面板的样式是构造期固化的）；都没变 → 只 `UpdateContent` 刷新数据。
3. **新增 `ICardStyleAware`** 与 `MediaView.ApplyStyle(style, cornerRadius)`：
   媒体卡换肤只重算文件名 / 进度条与圆角裁剪，视频不重启、动图不回第一帧。
4. **自检**：媒体卡实现 `ICardStyleAware` 且 `MediaView.ApplyStyle` 可安全调用。

### 边界（有意保留）

`ChatView` / `CommandView` 的 `CliPanelView` 把配色、字号、圆角固化在构造期（`readonly` 字段 + 一堆子控件），
本轮**没有**重写它，所以改外观时对话卡仍会重建——会丢历史。要彻底解决，需要把 `CliPanelView` 的样式改成
可重新套用（或把对话历史迁到状态文件），属于后续工作。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Ui/OverlayController.cs` | 两种签名 + 三分支决策 |
| `src/Cards/CardSettingsModule.cs` | `ICardStyleAware` 契约 |
| `src/Media/MediaView.cs` | `ApplyStyle(style, cornerRadius)` |
| `src/Cards/MediaCard.cs` | 实现 `ICardStyleAware` |
| `src/SelfTest.cs` | 换肤断言 |

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**。
- 未覆盖：真实换肤的观感与「视频不重启」需要手工确认（当前配置里没有媒体卡）。

---

## 14. v2.8.1（本次提交，未打标签）

### 背景

评审 P2-1：三种毛玻璃实现（系统亚克力 / 桌面亚克力 / 兼容取样）的**选择与生命周期都堆在 `OverlayWindow`**——
`UpdateBackdrop` 里按字符串 if/else，配上一堆 `_systemActive` / `_acrylicActive` / `_lastExclude` 字段，
新增一种材质只能继续往里加分支。

### 改动

1. **`GlassPolicy` 纯决策**（`src/Ui/GlassBackdrops.cs`）：输入「是否开毛玻璃 / 模式 / 两块底板的可用性」，
   输出 `GlassBackdropKind`（None / SystemAcrylic / DesktopAcrylic / CompatCapture）。不碰窗口、不做 IO。
2. **`IGlassBackdrop`**：`IsActive` / `IsUnavailable` / `Apply(window, out reason)` / `Retire(window)`。
3. **两块底板各自成类**：
   - `SystemAcrylicBackdrop`：持有 `GlassBackdrop`（accent 底板窗口），tint / follow / 复用 / 释放；
   - `DesktopAcrylicBackdrop`：持有 `GlassFeed` 的接入、截屏排除节流（原来在窗口里的 `_lastExclude`）、
     不可用标记。
4. **窗口只做接线**：`UpdateBackdrop` 按策略结果先 Retire 不该用的、再 Apply 该用的；
   `BackdropActive`、`UpdateGlassCapture`、`QueueDragFrame`、`ReleaseBackdrop` 改为查询两块底板的状态。
5. **自检**新增「毛玻璃策略=OK」（6 种组合的决策表）。

### 实测

三种模式分别用 `--smoke 4 --smoke-visible` 跑过（改完再恢复原配置）：

| 模式 | 日志 | 结果 |
|---|---|---|
| `Dwm`（桌面亚克力） | `毛玻璃背景已启用（桌面亚克力：截屏 + 模糊后画进卡片，卡片不进截图）` | ✅ 退出码 0 |
| `System`（系统亚克力） | `毛玻璃改用系统亚克力底板` + `毛玻璃背景已启用（系统亚克力底板…）` | ✅ 退出码 0 |
| `Compat`（兼容取样） | `毛玻璃背景已启用（15 帧/秒，模糊 5px）` | ✅ 退出码 0 |

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**（`毛玻璃策略=OK`）。
- 未覆盖：拖动时的补帧观感、切换实现后旧底板不滞留（需要肉眼确认，逻辑与改造前一致）。

---

## 15. v2.9.0（本次提交，未打标签）

### 背景

按 `docs/theme-rewrite-prerequisites.md` 的 P1：外观的颜色令牌没有单一来源——强调色硬编码在 `CardButton`，
面板/描边/次要文字靠「前景色 × alpha」现算，主题重写会把这些散落的常量搬进更大的文件。

### 改动

1. **令牌与解析**（`src/Ui/ThemeTokens.cs`）：`ThemeTokens`（Accent / Danger / Muted / Border / Panel / Scrollbar / ScrollbarHot / MonoFont）
   + `ThemeResolver.Resolve(style)`。**空值按前景色派生**，派生 alpha 刻意等于旧常量（0.45 / 0.10 / 0.045 / 0.18 / 0.40），
   所以默认观感逐像素不变。
2. **配置字段**：`StyleSettings` 新增 8 个字符串令牌；`Accent` / `Danger` 默认 `#2F6FEB` / `#D14343`，其余为空（= 派生）。
   `Settings.Normalize` 用 `Settings.IsColorToken` 校验 `#RRGGBB` / `#AARRGGBB`，非法值回落。
3. **接线**：
   - `CardButton` 的强调 / 危险色改读令牌，删掉硬编码 `ThemeAccent`；
   - `CliScrollBars` 改为接收「常态 / 悬停」两块颜色（来自令牌），缓存键跟着变；
   - `CliPanelView` / `CliEntryPanel` 的内部小面板底色、描边、次要文字改用 `Panel` / `Border` / `Muted`。
4. **未接线（留给 P2）**：`MonoFont` 令牌已经能存，但 `CliPanelView` 的等宽字体仍是静态字段，
   等 P2 的「就地换肤」一起改成实例级。

### 实测

- `dotnet build -c Release`：0 警告 0 错误（输出到临时目录验证；`bin\Release` 当时被你运行中的实例锁住）。
- `--selftest`：**待补**（同一原因：单实例互斥量被占用，跑不了自检）。
- 默认观感不变由「派生值 = 旧 alpha 常量」保证；`Accent` / `Danger` 的默认值与旧硬编码相同。

---

## 16. v2.9.1（本次提交，未打标签）

### 背景

按 `theme-rewrite-prerequisites.md` 的 P2：`CliPanelView` 的配色 / 圆角 / 内边距 / 字号在构造期写死，
换主题会走「销毁 + 重建」——AI 对话的历史和命令行的记录全丢。

### 改动

1. **样式字段可变**：`CliPanelView` 的 `Foreground` / `Corner` / `Pad` / `FontSize` / `Tokens` / `StyleSet` 去掉 `readonly`；
   标题 / 徽标 / 分隔线 / 输入 / 状态 / 记录区这些宿主 Border 存成字段，换肤时能重新套。
2. **`CliPanelView.ApplyStyle(style, cli)`**：重算令牌、字号、内边距、圆角，重新套用标题与徽标颜色、
   分隔线与各 Host 的 Margin、输入框（`CardTextBox.ApplyStyle`）、状态行（保留「是否报错」状态）、
   两个滚动条（`CliScrollBars.Apply` 令牌色）以及记录区高度上限；子类可以通过 `OnApplyStyle()` 追加自己的控件。
3. **`CliEntryPanel.ApplyStyle`**：内部小面板重套底色 / 描边 / 圆角 / 滚动条；
   每段文字在 `AddText` 时把自己的 `alpha` 与字号偏移存进 `Tag`，换肤时按新前景重算颜色与字号。
4. **两张 CLI 卡片实现 `ICardStyleAware`**：`ChatCard` / `CommandCard` 把宿主的「回退重建」切到「就地换肤」。
5. **自检**新增「CLI 换肤=OK」：两张卡片都实现契约；`CliEntryPanel` 换肤后文字颜色 / 字号按新样式重算。

### 边界

- 主题换了「等宽字体」（`MonoFont` 令牌）时，已有文字块的 `FontFamily` 仍指向静态 `CliPanelView.MonoFont`，
  本轮没有把它改成实例级——换字体仍需要重建卡片。颜色 / 字号 / 圆角 / 内边距都已经能就地换。
- 记录区已有的文字块不会重排布局（只改字号与颜色），极端字号下记录面板高度可能略有出入，滚动条仍可用。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**（`CLI 换肤=OK`）。
- `--smoke 4 --smoke-visible`：退出码 0，对话卡正常渲染（走 `CliPanelView` 新令牌路径）。
- 未覆盖：真实换肤的观感（把 Accent / Padding / FontSize 改大再应用，确认对话历史仍在）需要手工确认。

---

## 17. v2.9.2（本次提交，本地标签 `v2.9.2`）

### 背景

按 `theme-rewrite-prerequisites.md` 的 P3：外观只有 `settings.json` 里的一组字段，没有「存成文件 / 分享 / 回滚」的能力。
`docs/themes/` 下的三份 `.mptheme` 只是草案，没有解析器——导入、导出、坏文件回滚都无从谈起。

### 改动

1. **新增 `src/Core/ThemeFile.cs`**（约 670 行）：`ThemeDocument` + `ThemeFile`。
   格式对齐 `docs/theme-system.md` §3：`schema`（接受 `formatVersion` 别名，缺省按 1）+
   `name / author / description` + `appearance{colors / typography / shape / outline / cliPanel}`。
2. **解析与校验**：用仓库自带的 `Json.Parse`（不引新依赖）；未知键忽略；颜色必须是 `#RRGGBB` / `#AARRGGBB`；
   数值范围与 `Settings.Normalize` 对齐（字号 6~96、圆角 0~60、内边距 0~80、透明度 0~1、CLI 尺寸与条数等）；
   错误信息带 JSON 路径（如 `appearance.colors.muted 透明度必须在 0 ~ 1 之间`）；高版本 schema 直接拒绝。
3. **软色两种写法**：数字 0~1 = 按**前景色**派生 alpha（兼容三份示例主题的 `"muted": 0.45`）；
   字符串 = 直接写颜色（浅色主题可以让描边 / 滑块偏离前景色）。`ApplyTo` 先落前景色再派生软色。
4. **导入 = 套用到副本**：`TryImport(path, source, out applied, out error)` 先克隆 `Settings`，
   只覆盖主题里出现过的外观字段，最后 `Normalize()`；任何一步失败都返回原因、`applied` 为 null，源设置原样不动。
   克隆失败直接报错，**不**退回 `new Settings()`（避免「一次异常 = 全默认值」）。
5. **导出**：`Export(settings, name)` 字段顺序固定、空软色不写（继续按前景派生），便于 diff；
   `TryExport` 以 UTF-8 无 BOM 落盘。
6. **自检**新增两行：「主题文件」验证导出 → 解析 → 套用 → 再导出一致、数字透明度按前景派生、
   并自动解析 `docs/themes/*.mptheme`；「主题文件校验」验证高版本 / 坏颜色 / 越界 / 缺 `appearance` / 坏 JSON 均被拒绝，
   坏文件不碰当前设置、好文件导入也不改源对象。

### 边界

- **没有 UI**：导入 / 导出按钮、主题列表与预览属于 P4（2.9.3），本轮只提供可被 UI 调用的读写层。
- 不包含背景图 / 字体资源包；ZIP + `assets/` 相对路径校验按 `theme-system.md` §7 属于第 2 阶段。
- 导出时空的软色令牌不写进文件，所以把 A 主题（派生软色）导进一个已经显式设过软色的配置时，
  那些软色会保留目标配置的值（增量语义；文档 §5.4 已注明）。
- `.mptheme` 的 `schema` 与 `settings.json` 的 `SchemaVersion` 无关，配置仍是 schema 6。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**（`主题文件=OK`、`主题文件校验=OK`；三份示例主题全部解析通过）。
- `--smoke 4 --smoke-visible`：退出码 0。

---

## 18. v2.9.3（本次提交，本地标签 `v2.9.3`）

### 背景

三件事一起收尾：外观重写最后一块 UI（P4：设置页主题入口 + 预览），以及评审表里两个应尽快修的项——
**#7 设置副本克隆失败会静默重置**（数据丢失风险）与 **#4 宿主直接调具体卡**（做画板 / 中转站前必须解耦）。

### 改动

1. **内置主题编进程序集**（`src/Core/ThemeCatalog.cs`）：`docs/themes/*.mptheme` 作为 `EmbeddedResource`，
   发布版不再依赖 `docs` 目录；`ThemeCatalog.Load()` 解析出名称 / 描述 / `ThemeDocument`。
2. **外观页顶部「主题」区**：内置主题下拉 + 导入 / 导出 / 还原默认 + 右侧缩略预览。
   选中、导入、还原都只改 `_working` 副本，点「保存并应用」才落盘；取消 / 关闭则完全不变。
3. **离屏预览**：用 `OverlaySurface` 渲染一张 280 DIP 的样张（2× 位图），颜色 / 字体 / 圆角 / 投影 / 内边距都跟着主题走；
   手动拖外观滑块时同步刷新。
4. **`Style.ThemeName`**：应用 / 导入主题时写入；手动改外观自动清空并显示「自定义」，避免显示成某个主题却已经不一致。
   字段新增不改 schema（仍是 6）。
5. **#7 克隆防护**：`SettingsWindow.TryClone` 失败返回 `null` + 原因并写日志；
   加载失败时设置窗口不打开、保存被禁用；保存后刷新副本失败也保留旧副本，绝不用 `new Settings()` 顶替。
6. **#4 激活契约**：新增 `ICardActivation`（`OnActivated` 返回日志摘要、`OnDeactivated` 收起回调）；
   `CommandCard` 自己解释工具 / 目录，`OverlayController` 删除 `CommandOf` 与对 `CommandSettings` 的引用。

### 边界

- 主题列表只含三套内置主题 + 文件导入，没有主题目录扫描与 ZIP 资源包（仍属 `theme-system.md` §7 的第 2、3 阶段）。
- `MonoFont` 仍不是实例级字体：换等宽字体仍需重建卡片（P2 遗留）。
- 「还原默认」只重置外观三块（`Style` / 圆角与投影 / `Cli`），不动卡片、热键与位置。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**；新增「内置主题」「卡片激活」「设置副本」三行均 OK。
- `--smoke 4 --smoke-visible`：退出码 0。
- `--screenshot-settings`：外观页主题区布局正常，缩略预览按当前外观渲染（无预览异常日志）。

---

## 19. v2.9.4（本次提交，本地标签 `v2.9.4`）

### 背景

两处“改了外观但卡片不变”：
1. **AI 对话卡**的外观不随外观设置变化（圆角、面板宽度、部分颜色、等宽字体仍是旧值）；
2. **常驻媒体卡**在保存后外观完全不变（底色、背景不透明度、圆角、投影）。

### 根因

1. `CliPanelView` 在构造期把 `Settings` 与 `CliSettings` 存成 `readonly`（`HostSettings` / `Cli`），
   `ApplyStyle` 只接收 `StyleSettings` + `CliSettings`，圆角仍读 `HostSettings.Overlay.CornerRadius`；
   保存设置时宿主会换成**新的 `Settings` 对象**，面板继续指向旧对象，圆角 / CLI 高度上限 / 宽度都是旧值。
   另外 `ApplyStyle` 从未更新 `Width`，改 CLI 面板宽度也不会生效。
2. 等宽字体是 `static readonly CliPanelView.MonoFont`，主题里的 `monoFont` 只是存下来、从未接线——
   导入浅色 / 终端主题后 CLI 面板字体不会变。
3. 宿主“只换样式”的分支只调了 `slot.Window.RefreshSettings(dialog)`——它只换 `_settings` 引用、更新穿透与菜单，
   **没有重新 `Apply` 卡片底层的 `OverlaySurface`**。富内容卡的底色 / 背景不透明度 / 圆角 / 投影
   都是创建时那次 `Surface.Apply` 画的，所以媒体卡（以及对话卡的外层）一直保留旧外观。

### 改动

1. **`CliPanelView.ApplyStyle(Settings)`**：整份设置传进来，更新 `HostSettings` / `StyleSet` / `Cli` /
   `Corner` / `Width` / `MonoFamily`，再套 chrome、每条记录、输入框与滚动条；`ChatCard` / `CommandCard` 调用点同步。
2. **等宽字体实例化**：`MonoFamily` 从 `ThemeTokens.MonoFont` 取，构造与换肤时都更新，
   标题 / 徽标 / 提示符 / 输入框 / 状态行 / 已有记录文字一起换（`CliEntryPanel` 自己保存 `_mono`）。
3. **`OverlayWindow.RefreshSurface(Settings)`** + **`OverlaySurface.Text`**：只重画卡片底层，文字与富内容原样保留。
4. **宿主换肤分支**：`RefreshSettings` 之后调用 `RefreshSurface`，再调模块 `ApplyStyle`。
5. **自检「换肤跟随设置」**：验证 `ApplyStyle` 后绑定的是新 `Settings` 对象、圆角 / 宽度 / monoFont 跟着变；
   以及 `OverlaySurface` 重画后文字保留、圆角更新。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：**失败项 0**（新增「换肤跟随设置」OK）。
- `--smoke 4 --smoke-visible`：退出码 0。
- 未覆盖：真实窗口里改字号 / 圆角 / 底色后，对话与媒体卡的观感需要手工确认；
  自检已覆盖“换肤跟随新设置对象”与“底层重画保留内容”两个根因点。

---

## 20. v2.9.5（本次提交，本地标签 `v2.9.5`）

### 背景

`docs/legacy-audit.md` 的 S1 + S2：颜色字符串在 7 个地方各解析一遍，而且“非法输入”分别返回
白 / 前景色 / false；`CardButton.TryColor` 之类写在 `catch` 里的 fallback 因为底层吞异常而**永远不可达**，
设置页把前景色改成 `nope` 时预览会静默变白。

### 改动

1. **新增 `src/Core/ColorCode.cs`**：唯一解析入口，只认 `#RRGGBB` / `#AARRGGBB`，返回 `bool + ARGB`；
   `Settings.IsColorToken` 也改为委托它。
2. **`OverlaySurface.ParseColor(hex, fallback)`**：默认重载仍回白色（取色预览要能画），带 fallback 的重载供业务用。
3. **删掉 6 处复制**：`CardButton.TryColor`、`CardTextBox.TryColor`、`ButtonsCard.TryColor`、
   `MediaView.ParseColor`、`ThemeResolver.Parse`、`ThemeFile.TryParseColor`；
   `CardPalette.TryColor` 保留 API 但只做委托。
4. **自检**：`ColorCode` 的 6/8 位解析、`#12345` 拒绝；非法前景色下 `Muted` 仍按默认前景派生，
   而不是变成白色；「外观令牌」结果行注明“非法值回落而不是变白”。

**行为变化**：`MediaView` 不再接受颜色名（`ColorConverter` 的 `Red` / `Gray`）；配置与设置页只允许十六进制，
所以正常路径不受影响，非法值统一回落到各调用方给的 fallback。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「外观令牌」带新的非法色断言）。
- `--smoke 4 --smoke-visible`：退出码 0。

---

## 21. v2.9.6（本次提交，本地标签 `v2.9.6`）

### 背景

`docs/legacy-audit.md` 的 S3 + S4：`SettingsWindow._live` 只赋值、从不读；
`ChatView.Send` 与 `CommandView.RunCommand` 是 `async void`，`try` 只包住 `await` 段，
之前的 `AddEntry` / `SetStatus` / `_spin.Start` 等 UI 调用一旦抛异常，会从 `async void` 逸出到 Dispatcher，
默认行为是结束进程。

### 改动

1. **删掉 `_live`**（`SettingsWindow`）：构造函数里的赋值一起删，减少一个“看起来像同步源”的死字段。
2. **`ChatView.Send` / `CommandView.RunCommand` 拆成两层**：
   - `async void Send() / RunCommand()` 只负责 `try { await SendCore(); } catch (Exception ex) { ... }`；
   - 原来的方法体（含既有的 `try/finally`）原样搬进 `SendCore() / RunCommandCore()`。
3. **兜底行为**：
   - 对话：重置 `_busy`、停转圈、释放 `_pending`、状态行显示错误、写日志；
   - 命令行：重置 `_running`、取消并释放进行中的命令、恢复输入框、状态行显示错误、写日志。

这样即使异常发生在“准备阶段”，界面也会回到可再次提交的状态，而不是静默崩掉。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0。
- `--smoke 4 --smoke-visible`：退出码 0。

---

## 22. v2.9.7（本次提交，本地标签 `v2.9.7`）

### 背景

`docs/legacy-audit.md` 的 S7 + S12：

- 对话卡的历史上限写死 12 条，记录区却按 `Cli.MaxEntries` 保留——把条数调到 30 后，界面有 30 块、
  发给模型的只有 12 条，用户看不出这个隐式上限；
- `FindCommandCard` 取第一张 `IsInteractive` 卡，第二张会被静默忽略，没有任何提示。

### 改动

1. **`ChatView.ContextMessageLimit(maxEntries)`**：每条记录（一轮问答）算两条消息，上限 = `MaxEntries × 2`，
   至少 2 条；`TrimHistory` 改用它。默认 `MaxEntries = 12` 时上下文从 6 轮变成 12 轮，与界面保留的
   记录数一致（长对话的 token 消耗会相应增加，调小「CLI 面板最多保留」即可收紧）。
2. **`CardModel.CountInteractive`**：统一的“交互卡计数”；`Normalize` 发现多于一张时写警告日志。
3. **设置页拦住第二张**：添加卡片的菜单里，已有交互卡时把交互模块置灰并给出提示；
   `AddCard` 与 `ValidateSettings` 都会返回「只能有一张交互卡片（键盘独占）」并列出名字。
4. **自检**：「对话上下文」验证 0/1/3/30 条设置下的上限；「交互卡唯一」验证默认配置正好一张、
   再加一张命令行会数出两张。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「对话上下文」「交互卡唯一」均 OK）。
- `--smoke 4 --smoke-visible`：退出码 0。

---

## 23. v2.10.0（本次提交，本地标签 `v2.10.0`）

### 背景

为文件中转站、剪贴板历史、待办这类“多条目卡片”准备共享控件。此前只有按钮 / 输入框 / CLI 面板，
列表、空状态、状态行、进度与转圈每张卡都得重写一遍，而且很容易各写一套颜色。

本版先做两个地基：`CardList` 与 `CardStatus`。

### 改动

1. **`src/Ui/Controls/CardList.cs`**：
   - 基于 `ListBox`，开启 `VirtualizingStackPanel` 的回收虚拟化；
   - 行模板换成自定义 `ControlTemplate`（圆角、无系统白框），悬停 / 选中由主题令牌上色；
   - 空状态（细边框 + 居中提示）、双击 / 回车激活、`SelectedItem/Index`、`ScrollToEnd`；
   - `ApplyStyle(style, cli)` 重套字体 / 颜色 / 行高 / 滚动条；行内容由 `ItemTemplate` 或直接放控件决定。
2. **`src/Ui/Controls/CardStatus.cs`**：图标 + 文字 + 可选进度条；
   `SetText(text, kind)` / `SetBusy(bool)` / `SetProgress(0..1)`，错误态用 `Danger` 令牌，忙碌态带 braille 转圈。
3. **自检**新增「共享控件」：列表空态 / 计数 / 选中；状态行忙碌 / 进度 / 错误态。
4. **`--screenshot-widgets <png>`**：离屏渲染一张控件预览（列表 / 空态 / 进度 / 错误），用于目检。

### 边界

- 列表要虚拟化时请给 `CardList` 设固定 / 最大高度（放在无高度约束的 `StackPanel` 里会退化为全量测量）。
- 行内拖出、右键菜单、多选模板尚未封装；需要时用 `CardList.Inner`（底层 `ListBox`）接。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「共享控件」OK）。
- `--screenshot-widgets`：选中行为主题色圆角、空状态有细边框、错误态红字，观感正常。

---

## 24. v2.10.1（本次提交，本地标签 `v2.10.1`）

### 背景

第一梯队剩下四块：标题 / 工具栏、输入框、拖入高亮，以及让高亮真正可用的“拖入 / 拖出”宿主回调。

### 改动

1. **`CardHeader` + `CardToolbar`**：标题 + 徽标 + 右侧动作按钮；按钮统一间距与换肤，
   文字按钮即可（需要图标时调用方自己换 `Content`）。
2. **`CardInput`**：占位符、单行回车提交 / 多行 Ctrl+Enter 提交、错误描边；
   底子仍是 `CardTextBox`，提交事件返回原始文本。
3. **`CardDropOverlay`**：拖入时的覆盖层；底色是“卡片底色 + 强调色 22%”的**不透明**混合，
   避免透出底下的空状态文字；支持接受 / 拒绝两种文案与颜色。
4. **`ICardDropFeedback` + 宿主接线**：`OverlayWindow.EnableDrop` 新增可选的拖入状态回调，
   `DragEnter` / `DragLeave` / `Drop` 各通知一次；`OverlayController.WireInputCapabilities` 把它转给模块。
   卡片实现该接口后即可 `overlay.Show(n) / Hide()`。
5. **自检**新增「共享控件（交互）」：Header 按钮可点、Input 提交、Overlay 显隐；
   `--screenshot-widgets` 的预览扩展到标题栏 / 输入框 / 拖入高亮。

### 边界

- 反馈只覆盖“进入 / 离开 / 放下”三次状态，不提供每次 `DragOver` 的数据；需要计数由卡片自己在 `CanDrop` 里缓存。
- 覆盖层是控件，放哪里、盖多大由卡片自己决定（通常铺满列表区域）。
- 拖出（`DoDragDrop`）仍未封装；需要时先做“行内拖动 vs 整卡拖动”的 spike。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「共享控件」「共享控件（交互）」均 OK）。
- `--screenshot-widgets`：标题栏 / 按钮 / 输入框 / 拖入覆盖层显示正常，覆盖层不再叠字。

---

## 25. v2.10.2（本次提交，本地标签 `v2.10.2`）

### 背景

第一梯队控件已经就绪，但内容控件拿不到 `ICardHost`（`RequestLayout` 只能靠窗口尺寸自动触发）；
剪贴板与“复制大文件”这类后台任务也还是每张卡各写一套。本版补三件基础设施。

### 改动

1. **`CardRenderContext.Host`**：新增可空 `ICardHost Host` 与三参数构造重载；
   宿主在 `EnsureContent`、`RenderCardText`、`SyncCards` 构造上下文时传 `slot.Host`。
   内容控件可以保存它来 `RequestLayout` / `RequestRender` / 读写状态目录；文字渲染与截图路径为 null。
   模块本身仍然不存 host（单例约束不变）。
2. **`src/Ui/ClipboardService.cs`**：文本 / 文件列表 / 图片的读写，统一重试
   `CLIPBRD_E_CANT_OPEN`（被别的程序占用），图片会 Freeze。同步方法要求 UI 线程（STA）。
3. **`src/Core/CardJobQueue.cs`**：`CardJobQueue`（默认 1 并发，串行）+ `CardJob`
   （Pending / Running / Succeeded / Failed / Canceled、`IProgress<double>`、`Task`、取消）。
   队列线程安全，可在任意线程 `Enqueue` / `CancelAll`。
4. **自检**：「渲染上下文」验证 host 透传；「后台任务」验证成功 / 失败 / 取消三种结局。

### 边界

- 剪贴板没有写自检（不想覆盖你正在用的剪贴板内容）；失败会写日志并返回 false。
- `CardJob` 的状态/进度线程安全，但不负责把事件切回 UI 线程；调用方用 `Task` 或自己 `Dispatcher`。
- 图片剪贴板只读不写（`TryGetImage`），写图片等有实际需求再加。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「渲染上下文」「后台任务」均 OK）。
- `--smoke 4 --smoke-visible`：退出码 0。

---

## 26. v2.10.3（本次提交，本地标签 `v2.10.3`）

### 背景

第二梯队剩下平台相关的两块：文件图标 / 缩略图，以及“从卡片拖出到资源管理器”的最小助手。
两者都容易各写一套 P/Invoke 与鼠标阈值，收进共享层。

### 改动

1. **`src/Ui/ShellIcons.cs`**：
   - 图标：`SHGetFileInfo` 默认走 `SHGFI_USEFILEATTRIBUTES`（按扩展名，不碰磁盘 / 网络盘），
     按“扩展名 + 尺寸”缓存；需要 exe / 快捷方式专属图标时传 `extensionOnly: false`。
   - 缩略图：`IShellItemImageFactory`，在**常驻 STA 线程**上执行，网络盘 / 慢文件不会卡 UI；
     `Task<ImageSource>` 返回，失败 / 无缩略图返回 null。
   - 图标 / 缩略图缓存都有上限，`ClearCache()` 可整体失效。
2. **`src/Ui/DragSource.cs`**：`ShouldStart(press, current)` 阈值判断 +
   `BeginFiles` / `BeginText`（OLE `DoDragDrop`，必须在 UI 线程；阻塞到拖放结束）。
3. **预览图**：`--screenshot-widgets` 的列表行接入真实 Shell 图标（zip / png / txt / mp4）。
4. **自检**新增「Shell / 拖出」：图标缓存一致、缩略图请求不挂、拖出阈值与空输入。

### 边界

- 图标默认按扩展名，和资源管理器里 exe 的自定义图标可能不同；需要时用 `extensionOnly: false`（会碰磁盘）。
- 缩略图缓存键是“路径 + 尺寸”，同一路径换文件后可能显示旧图，调 `ShellIcons.ClearCache()`。
- 拖出只提供 `DoDragDrop` 本身；与整卡拖动的冲突仍未解决（见 `file-transfer-station.md` §7.2 的 spike）。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「Shell / 拖出」OK）。
- `--screenshot-widgets`：四行文件图标正常显示。

---

## 27. v2.11.0（`ecf4984`，本地标签 `v2.11.0`）

### 背景

`docs/file-transfer-station.md` 的 M1：把文件从资源管理器拖进卡片、暂存成列表，支持引用与复制两种收纳方式。
前置（拖放通道、每卡状态、共享控件、Host 上下文、后台任务、Shell 图标）都已经在 v2.10.x 补齐。

### 改动

1. **`src/Cards/DropStationCard.cs`**（单文件）：模块 + `StationSettings` + `StationView` + `StationEditor`。
   - 引用模式只记路径；复制模式写入接收目录，重名自动 `名字 (2).扩展名`；
   - 列表用 `CardList`：扩展名图标、名称 / 大小、丢失标记、双击打开、右键菜单；
   - 打开 / 在资源管理器中显示 / 复制路径 / 从列表移除 / 删除接收目录内的文件（二次确认）；
   - 每卡 `items.json`（`ICardHost` / `CardStateStore`），重启恢复并标记丢失文件；
   - 复制走 `CardJobQueue` 串行后台执行，失败 / 取消删除半成品；状态行走 `CardStatus` 进度；
   - 设置区块：模式 / 接收目录（文件夹选择）/ 最多保留；`Validate` 拦住“复制但没有目录”。
2. **`ICardDropFeedback` 增加 `content` 参数**：模块需要拿到当前卡片内容控件才能显示拖入高亮。
3. **自检**：「文件中转站」覆盖模块能力、设置归一化 / 校验、拖放判定，以及临时文件拖入 / 去重 / 缺失拒绝。
4. **`--screenshot-widgets`** 追加一张真实的中转站空状态卡片，用于目检布局。

### 边界

- 拖出、移动模式、文件夹递归、剪贴板添加、缩略图、自动清理、搜索 / 多选都还没有（M2 / M3）；
- 复制队列不持久化：重启后未完成的复制不会续传；
- 锁定（点击穿透）时收不到拖放，这是既有语义，卡片会保持“把文件拖进来”的提示；
- Reference 模式默认，不产生任何文件操作；Copy 模式要求目录已存在（设置页选择文件夹会创建）。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「文件中转站」OK）。
- `--smoke 4 --smoke-visible`：退出码 0。
- `--screenshot-widgets`：中转站空状态渲染正常（标题 / 计数 / 空列表 / 状态行）。

---

## 28. v2.11.1（`1f7e7f6`，本地标签 `v2.11.1`）

### 背景

2.11.0 的中转站标题行用了 `CardButton` 的实心样式：`清空` 是饱和红底 + 粗体，`打开目录` 是灰底胶囊，放在细描边、低对比的卡片里像另一套 UI；而 `清空` 只清列表、不删文件，本来也不该用危险红。

### 改动

1. **共享按钮 `CardButton` 改成幽灵描边样式**：透明底 + 1 px 前景色描边 + 0.84 明度文字；主操作 / 危险操作不再实心填充，只把描边和文字染成强调色 / 拒绝色；悬停 / 按下叠一层很淡的色调，键盘焦点换强调色描边，禁用时整块（文字 + 描边）降到 0.38。
2. **尺寸收紧**：内边距 10×3、最小高度 22、取消 64 px 最小宽度、字号跟随卡片小一号、字重回到 Normal，不再比标题更抢眼。
3. **中转站**：`清空` 改为普通语气；列表为空时禁用；标题行补 6 px 下边距，按钮不再贴住列表顶边。
4. **自检**：新增“按钮文字必须使用按钮自己的前景色”，防止模板继承再次把字画丢。
5. **文档**：`docs/cards-architecture.md` 的按钮示例与说明同步。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「共享控件（交互）」OK）。
- `--smoke 4 --smoke-visible`：退出码 0。
- `--screenshot-widgets` / `--screenshot-cards`：细描边按钮、禁用态、与列表间距渲染正常。

---

## 29. v2.12.0（`fded63a`，本地标签 `v2.12.0`）

### 背景

M1 只是“把文件拖进来、存住”。M2 补齐日常中转真正会用的动作：从列表拖回资源管理器、从剪贴板收文件、复制时能看到进度并取消、把“收纳”升级成“移动”，以及清理已经丢失的条目。同时按反馈把按钮与列表的文字留白对齐 AI 对话小面板。

### 改动

1. **行内拖出**：行上 `PreviewMouseLeftButtonDown` 手动选中并标记 `Handled`，窗口的整卡拖动因此不会抢走事件；移动超过 6 px 才 `DoDragDrop`（只允许 Copy），拖出后不移除列表项。双击打开改为按 `ClickCount` 自己处理，右键先把命中行选中。
2. **剪贴板**：标题行新增「粘贴」，用 `ClipboardService.TryGetFiles` 读取资源管理器复制进来的文件；没有文件只提示，不弹窗。
3. **复制进度 / 速度 / 取消**：状态行显示 `当前/总数 · 文件名 百分比 · 速度`，每 120 ms 刷新一次；新增「取消」按钮取消排队与进行中任务；失败 / 取消删除半成品，源文件保留。`CardStatus` 重复收到 Busy 文字时不再重置转圈帧。
4. **移动模式**：设置新增「移动到接收目录」，先复制、成功后再删源；跨盘统一走复制 + 删除，保证进度与取消；删源失败保留目标文件并给警告，不回滚。摘要与校验同步支持 Move。
5. **丢失清理**：列表右键新增「移除 N 个丢失项」，只清列表，不删文件。
6. **外观**：`CardButton` 内边距 12×6、最小高度 28，`CardList` 行内边距 8×6，标题行下边距 8，和 AI 对话面板的 8 / 6 留白一致。
7. **自检**：新增移动模式归一化 / 校验 / 摘要、冲突命名、真实 Copy / Move 临时文件、丢失项清理；这两条复制链路会在自检里跑一次 WPF 消息泵等待完成。

### 边界

- 文件夹递归、缩略图、自动清理、搜索 / 过滤、多选、复制队列持久化还没做；
- 拖放效果仍固定 Copy，Shift / Ctrl 的 Move 语义需要宿主契约从 `bool` 扩成 `DragDropEffects`；
- 复制过程中对单条 pending 项执行删除 / 清空，后台任务与列表的一致性还需收口。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「文件中转站」OK；真实 Copy / Move / 丢失清理均通过）。
- `--smoke 4 --smoke-visible`：退出码 0。
- `--screenshot-cards` / `--screenshot-widgets`：三按钮标题行、28 px 按钮、进度 / 速度状态行渲染正常，无溢出。

---

## 30. v2.12.1（`aead3aa`，本地标签 `v2.12.1`）

### 背景

M2 之后，中转站能收、能拖出、能移动，但列表一长就只能靠眼睛找；多个文件也只能一个个处理。M3 先做“列表管理”这一组：搜索过滤、多选与批量操作、加载时自动清理丢失项，同时把 `CardInput` 的实时文本变化和 `CardList` 的扩展选择能力补进共享控件。

### 改动

1. **搜索 / 过滤**：列表上方新增 `CardInput`，按文件名 / 路径实时过滤；Esc 清空；徽标显示 `可见/总数`；无匹配时显示「没有匹配的文件。」；列表最大高度预留搜索行。
2. **多选**：`CardList` 增加 `SelectionMode` / `SelectedItems`，中转站切到 `Extended`。Ctrl 点选、Shift 按过滤后的可见列表连选；右键点在已选行上保留多选，点未选行只选该行；`Rebuild` 重建列表时保留选中项。
3. **批量操作**：复制选中路径（多行）、移除选中项、删除选中文件（只允许接收目录内，一次确认）、多文件拖出；右键菜单标题显示选中数量。
4. **自动清理 / 图标**：设置新增「加载列表时移除丢失项（只清列表）」与「显示文件图标」；自动清理只在加载状态时执行，不碰磁盘。
5. **共享控件**：`CardInput.TextChanged` 支持实时搜索；`CardList.SelectionMode` / `SelectedItems` 供其他卡片复用。
6. **自检**：搜索 `alpha` / `beta` 过滤到 1 条、徽标 `1/2`，无匹配 `0/2`，清空恢复 2 条；自动清理丢失项后保留存在项；原有 Copy / Move / 冲突命名 / 手动清理继续覆盖。

### 边界

- 缩略图、文件夹递归、每卡热键、复制队列持久化还没做；
- 拖放效果仍固定 Copy，Shift / Ctrl 的 Move 语义需要宿主契约从 `bool` 扩成 `DragDropEffects`；
- 复制过程中对单条 pending 项执行删除 / 清空，后台任务与列表的一致性还需收口。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（「文件中转站」OK；搜索 / 自动清理 / Copy / Move 均通过）。
- `--smoke 4 --smoke-visible`：退出码 0。
- `--screenshot-cards` / `--screenshot-widgets`：中转站空态与共享控件渲染正常。

---

## 31. v2.12.2（`78ed0a1`，本地标签 `v2.12.2`）

### 背景

M2 时文件夹仍被拒绝；M3 把列表管理补上后，文件夹成为最后一个明显的阻塞点。v2.12.2 把文件夹作为一条列表项接入现有引用 / 复制 / 移动、拖出、删除和多选模型，并补一份运行时扩展卡片的调研文档。

### 改动

1. **目录项模型**：`StationItem.IsDirectory` 持久化；`PathExists()` 统一判断文件 / 目录；打开、定位、拖出、缺失检查、复制路径都按目录处理。
2. **递归复制**：文件夹生成一条复制计划（枚举文件 + 目录，跳过重解析点），先建目标目录树（含空目录），再按字节进度复制；取消 / 失败递归删除半成品。目标目录名冲突自动 `Folder (2)`。
3. **递归移动**：复制成功后 `Directory.Delete(source, true)`；删源失败保留目标并警告。接收目录位于源文件夹内部时拒绝，避免自我嵌套。
4. **删除 / 右键**：接收目录内的文件夹可连同内容删除，二次确认；菜单文案区分文件 / 文件夹。
5. **文案**：拖入覆盖层从「N 个文件」改成「N 项」；空状态改为「文件 / 文件夹」。
6. **自检**：带子目录 / 空目录的 Copy、Move，Reference 目录项，文件夹名冲突 `My.Folder (2)`。
7. **调研文档**：新增 `docs/runtime-card-extensions.md`，审计单程序集 / 静态 Registry / 未知 Kind 回退 / `cards` 状态目录冲突，给出 ALC、契约边界、manifest、卸载与安全的分阶段方案。

### 边界

- 符号链接 / junction 跳过，不跟随；不做文件夹缩略图；
- 复制队列仍不持久化，重启后未完成的文件夹复制不会续传；
- 复制中删除 pending 条目的后台一致性仍未收口；
- 运行时插件只做了调研，没有实现加载器。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0（新增文件夹 Copy / Move / Reference / 目录名冲突；原 Copy / Move / 搜索 / 清理继续通过）。
- `--smoke 4 --smoke-visible`：退出码 0。
- `--screenshot-cards` / `--screenshot-widgets`：空态与共享控件渲染正常。

---

## 32. v2.13.0（`4956352`，本地标签 `v2.13.0`）

### 背景

`OverlayController` 是评审里的“上帝类”：1772 行里同时有卡片模型、堆叠布局、启动动画、热键、托盘、命令行和玻璃。版本策略从本次起固定为 **2.13.x**，在明确要求之前不升 2.14；2.13.0 先做不改变行为的第一步拆分。

### 改动

1. **`CardSlot` / `CardHost` 独立**：移到 `src/Ui/CardSlot.cs`，控制器的嵌套类型定义清掉，布局 / 动画可以直接使用卡片运行时模型。
2. **`CardLayoutCoordinator`**：接管 `Layout` / `Schedule` / `LayoutIfNeeded` / `SyncHeight` / 左右对齐；控制器只决定何时调用。
3. **`OverlayIntro`**：接管欢迎语 / 内容逐字动画、停留 / 擦除、计时器与临时卡片状态；控制器只调用 `Begin` / `Reset` / `Finish` / `IsRunning` / `IsCard`。
4. **控制器瘦身**：`OverlayController.cs` 从 1772 行降到 1434 行；`OverlayController` 仍负责生命周期编排和其余子系统。
5. **行为不变**：没有改设置、配置、卡片协议或公开 API；只移动职责。

### 边界

- 控制器仍是“上帝类”，下一步继续按 2.13.x 拆 `SyncCards` / `ApplySettings` / 热键 / 命令行 / 托盘；
- `SettingsWindow` 与 `CliUi` 本轮不动；
- 没有做运行时插件加载器（仍只有调研文档）。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0。
- `--smoke 4 --smoke-visible`：退出码 0；`--smoke 10` 日志出现「启动动画结束」。
- 行数：`OverlayController` 1772 → 1434；`CardSlot.cs` 94、`CardLayoutCoordinator.cs` 145、`OverlayIntro.cs` 225。

---

## 33. v2.13.1（`5eb0bea`，本地标签 `v2.13.1`）

### 背景

评审报告把 `OverlayController` 的拆分建议列为 `CardStackHost` / `RenderScheduler` / `IntroAnimator` / `HotkeyRouter` / `TrayController` / `CommandModeController`。2.13.0 已完成卡片状态、布局和启动动画；2.13.1 继续拆出边界最清晰的 `HotkeyRouter`。

### 改动

1. **新增 `src/Ui/HotkeyRouter.cs`**：全局热键、卡片呼出热键、卡片通用动作热键的注册 / 回退 / 分发全部移入；占用时自动 `Ctrl+Alt+` 回退并写回实际组合键。
2. **`IHotkeyHost` + 私有适配器**：控制器只暴露动作（显示 / 设置 / 锁 / 找卡 / 呼卡 / 保存 / 刷新设置窗 / 托盘气泡），不把内部 `CardSlot` 抬成公开契约。
3. **控制器调用点收口**：启动时创建路由器并 `Register`；应用设置后重新 `Register`；释放时先退订再释放 `HotkeyManager`。
4. **控制器瘦身**：`OverlayController.cs` 从 1434 行降到 1253 行；热键路由器 265 行。
5. **行为不变**：热键组合、回退策略、卡片动作转发、托盘提示都与拆分前一致。

### 边界

- `OverlayController` 仍是“上帝类”（1253 行），下一步继续按 2.13.x 拆 `SyncCards` / `ApplySettings` / 命令行 / 托盘；
- `SettingsWindow`、`CliUi`、`DropStationCard`、`SelfTest` 本轮不动；
- 运行时插件仍只有调研文档，没有加载器。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0；热键自检（F9/F10/F8）正常。
- `--smoke 10 --smoke-visible`：退出码 0；日志显示 F8/F9/F10/F11、Ctrl+Alt+Shift+M、Ctrl+Delete 注册成功，启动动画结束、退出正常。

---

## 34. v2.13.2（`44670f4`，本地标签 `v2.13.2`）

### 背景

评审报告建议把 `OverlayController` 拆成 `CardStackHost` / `RenderScheduler` / `IntroAnimator` / `HotkeyRouter` / `TrayController` / `CommandModeController`。2.13.0 完成状态、布局、动画，2.13.1 完成热键；2.13.2 继续把托盘和命令行会话抽出去。

### 改动

1. **`TrayController`**：托盘创建、菜单事件、可见性 / 命令热键同步、位置日志、启动气泡、托盘不可用时打开设置的兜底入口全部移入；`TrayHostAdapter` 只暴露状态与动作。
2. **`CommandModeController`**：交互卡的进入 / 退出、激活回调、`ICliFocusTarget` 收尾、键盘抑制、命令行打开 / 关闭日志移入；控制器只提供显示 / 隐藏 / 重绘 / 键盘抑制。
3. **控制器调用点收口**：`ToggleCommandLine` / `ExitCommandLine` 变成薄包装；`RefreshVisibility` 用 `_command.IsActive` / `_command.Card`；卡片被删时 `_command.Reset()`。
4. **控制器瘦身**：`OverlayController.cs` 从 1253 行降到 1162 行；`TrayController.cs` 111 行、`CommandModeController.cs` 155 行。
5. **行为不变**：托盘菜单、启动气泡、命令行 F9 呼出 / 收起、键盘抑制与日志都保持原样。

### 边界

- `OverlayController` 仍是“上帝类”（1162 行），剩余主要是 `SyncCards` / `ApplySettings` 卡片同步；
- `SettingsWindow`、`CliUi`、`DropStationCard`、`SelfTest` 本轮不动；
- 运行时插件仍只有调研文档。

### 实测

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0；热键 F9/F10/F8 正常。
- `--smoke 10 --smoke-visible`：退出码 0；托盘显示、热键注册、启动动画结束正常。
- 15 秒可见运行中自动按两次 F9：日志出现「快捷命令行已打开（卡片=命令行…）」「命令行模式：键盘焦点在面板输入行=True」「快捷命令行已关闭，命令与返回已清空」。

---

## 35. v2.13.3（本次提交，本地标签 `v2.13.3`）

### 背景

`外部审阅报告（未提交）` 列出 10 条 P1：配置 null / 损坏恢复 / 原子写 / 明文 Key 备份、聊天卡旧配置回滚、中转站视图生命周期、WaveOut 释放竞态、外部进程阻塞、PDH 并发、API URL 安全。2.13.2 之前只做了上帝类拆分，这些数据与线程安全项都没有动。

### 改动

1. **配置健壮性（P1-1/P1-2/P1-3/P1-4）**
   - `Settings.Normalize()` 对 `Style/Overlay/Cli/Data/Behavior/Hotkeys/Cards` 判空；`ConfigStore.Load` 归一化包 `try`，失败用默认值并提示。
   - `SettingsMigration.Load(json, out needsSave, out corrupted)`：损坏 JSON / 绑定失败标 `corrupted`，不再被当成旧版本迁移后静默保存默认值。
   - `ConfigStore.Save` / `CardStateStore.Write` 改临时文件 + `File.Replace`（失败回退备份+覆盖）+ `Flush(true)`；读取回退 `.bak`；损坏主文件备份 `.broken-*`；从 `.bak` 恢复时保留好备份。
   - 明文 API Key 迁移前检测，迁移保存时不生成含明文的 `.bak`，并清理历史明文备份；DPAPI 加密失败清空 Key 而不是明文落盘。
2. **聊天卡配置回滚（P1-5）**：`ChatCard.UpdateContent` / `ApplyStyle` 刷新 `ChatView` 缓存的 `Settings` / `ChatSettings` / `ICardHost`；`Persist` 只写宿主当前卡片，旧视图不写盘。
3. **中转站生命周期（P1-6）**：`StationView : IDisposable`，`Dispose` 取消复制队列、停 `CardStatus` 定时器、丢弃已销毁视图的后台回调；`Persist` 加锁并按 `Item.Id` 读-合并-写，避免旧视图整表覆盖新视图。
4. **WaveOut 释放竞态（P1-7）**：`Stop` 只在 `Join` 成功后释放；超时把 buffer/header/handle 所有权交给 Feed 线程（CAS 只收尾一次）；`Feed` 在 `Read` 后、复制前、`waveOutWrite` 前复检 `_stop`。
5. **外部进程阻塞（P1-8）**：新增 `Core.AsyncProcess`（stdout/stderr 并行异步读、整体超时、`Kill(true)`、有界收尾）；FfmpegPlayer / Decoders / NvidiaSmi 改异步或后台路径；`Decoders.Detect()` getter 只读缓存 + 后台预热；设置页「检测」改 `async`。
6. **PDH / 共享 List 并发（P1-9）**：删除 `MetricEngine` 共享 `_buffer` 改局部 List；PDH 访问统一 `_pdhGate` / `PdhQuery._sync`；`UpdateSettings` 只置 `_adapterDirty`，适配器解析留在采样线程。
7. **API URL 安全（P1-10）**：`Configured` 用 `Uri.TryCreate`；带 Key 只允许 https，回环允许 http；非 http 拒绝；提示区分“未配置 / 地址不安全”。

完整对照与验证记录见 [2.13.3-p1-fixes-P1修复记录.md](reviews/2026/2.13.3-p1-fixes-P1修复记录.md)。

### 验证

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0；新增「配置修复」「接口安全」，覆盖 null 块、损坏标记、旧 schema、状态 `.bak` 回退、https/回环 http/公网 http/ftp。
- `--smoke 15 --smoke-visible`：退出码 0；媒体卡、采样、托盘、热键、启动动画正常。
- 临时目录手工验证：损坏 `settings.json` → `.broken-*` + 从 `.bak` 恢复且保留 `.bak`；明文 API Key 迁移后主文件含 `dpapi:`、`.bak` 删除、无明文。

### 剩余

- 设置窗打开期间持有深拷贝，热键改 Chat 模式后再应用设置仍可能被旧快照覆盖（需设置窗协调）；
- WaveOut 在音频管道永久阻塞时延迟释放（避免 UAF 的有意取舍）；
- `Decoders` 首次冷启动提示可能短暂显示“没找到”，后台预热后再读恢复；
- P2/P3 未在本轮处理。

---

## 36. v2.13.4（`eaa479c`，本地标签 `v2.13.4`）

### 背景

2.12.2 评审报告的 P2 有 18 条。本轮只取有实际影响的 10 条：句柄/定时器泄漏、热键失败丢旧绑定、命令输出无上限、命令原文进日志、主题导入无上限/UI 整读、任务队列累积与 Dispose 竞态、播放覆盖系统音量、PDH 合法状态被丢、ffmpeg 重启代号。结构/测试工程/供应链项不动。

### 改动

1. **P2-2 句柄泄漏**：`ProcessIntegrity.Level` 在 `finally` 关闭 `OpenProcessToken` 句柄。
2. **P2-3 热键旧绑定**：`HotkeyManager.Register` 先解析并尝试新注册，成功后才摘旧动作；失败保留旧绑定；共享组合键不重复注册。
3. **P2-4 窗口定时器**：`OverlayWindow.Closed` 先停 `_topmostTimer` / `_glassTimer` 并置空，再释放底板，关闭窗口不再被定时器钉住。
4. **P2-5 命令输出上限**：stdout/stderr 各保留尾部 1 MB（环形缓冲 + 读空管道），`CommandResult` 增加截断标志；显示层只切尾部行并追加“输出已截断”提示；修正尾部 N 行的 off-by-one。
5. **P2-6 日志脱敏**：命令行执行日志只记工具、目录、命令长度和 `DescribeCommand` 脱敏摘要（Authorization/Bearer/token/password 等 → `***`，≤80 字）；完整命令只留在界面。
6. **P2-7 主题导入**：1 MB 上限 + 拒绝 `\\.\` 设备/管道路径；设置页导入改后台读/解析、回 UI 套用，防重入且设置已变时丢弃过期结果。
7. **P2-10 任务队列**：已结束 job 只保留最近 16 个；`Dispose` 延迟到 in-flight 归零再释放信号量，`acquired` + ODE 兜底，不再无限累积或抛 ObjectDisposedException。
8. **P2-11 系统音量**：默认 100% 完全不写设备音量；显式 <100 才临时改，先保存 `waveOutGetVolume` 原值并在收尾恢复；读不到原值则不覆盖。
9. **P2-17 PDH 状态**：接受 `PDH_CSTATUS_VALID_DATA=0` 与 `PDH_CSTATUS_NEW_DATA=1`，其它状态才跳过。
10. **P2-18 ffmpeg 代次**：`_run` generation + `BeginRun`/`IsCurrent`；读帧、重开、进程安装、Kill 全代次校验；旧线程晚归不杀新进程/不报假失败，过期音频进程也收掉。

完整对照与未纳入项见 [2.13.4-p2-fixes-P2修复记录.md](reviews/2026/2.13.4-p2-fixes-P2修复记录.md)。

### 验证

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0；新增/扩展「命令安全」（尾部 N 行 / 截断提示 / 脱敏）、「主题文件校验」（超 1 MB 拒绝）、「后台任务」（20 任务保留上限 + 入队即 Dispose）。
- `--smoke 15 --smoke-visible`：退出码 0；媒体卡、采样、托盘、热键、启动动画正常。
- 并行 harness（仓库外，已删除）：3.3 MB 输出精确尾部截断、超时/取消、脱敏、UTF-8 边界、主题超限/管道拒绝、正常往返 19/19。

### 剩余风险

- P2-10：work 永不结束时信号量延迟到进程退出才释放；
- P2-11：<100 音量仍会临时改设备级音量（有恢复），强杀时可能来不及恢复；
- P2-18：重启瞬间仍可能有一帧旧代回调微竞态，旧读线程卡管道时 Join 窗口与原来一致；
- P2-7：特殊路径若 Read 永久阻塞只挂后台线程，UI 不卡。

---

## 37. v2.13.5（`7920969`，本地标签 `v2.13.5`）

### 背景

`外部审阅报告（未提交）` 指出 8 处“头痛砍头”/半修与多条 P1/P2。本轮修 P1 与“先修”高风险项：中转站孤儿文件与合并截断、热键路由抵消旧绑定、Chat 设置窗旧快照、DPAPI/备份顺序、缺版本号/溢出、Replace 回退备份失败、命令脱敏、解码器切换、媒体 UI Join。

### 改动

1. **中转站**：销毁后复制完成按 Id 合并进 `items.json`（不碰已销毁 UI）；合并按 `AddedUtc` 旧→新排序、从头部裁最旧；写盘成功后才更新加载基线。
2. **热键路由**：`HotkeyRouter.Register` 去掉 `UnregisterAll`，逐动作先注册新键、失败保留旧键并提示；`DetachStale` 清理删卡/停用动作。
3. **Chat 设置窗**：保存前按“用户编辑优先、未编辑字段取 live”合并 Chat Mode / 呼出热键 / 全局热键 / 卡片动作热键；恢复默认值跳过合并。
4. **配置**：缺 `SchemaVersion` 按卡片形状识别当前格式；版本号范围校验；未来版本只读且 `Save` 拒绝覆盖；空/缺失主文件尝试 `.bak`；DPAPI 失败保留旧 Key；保存成功后再清洗 `.bak/.broken/.tmp`；`Save` 串行化；Replace 回退备份失败中止。
5. **状态存储**：主文件非合法 JSON 时回退 `.bak`；写入串行化 + 备份失败中止。
6. **命令脱敏**：补空白分隔 `--token value` / `--password value` / `-u user:pass` 等。
7. **媒体**：同路径切解码器显式重启；Ffmpeg 读线程 Join 移后台；WaveOut Stop 后台有界收尾 + 自然 EOF 释放；`FindFfmpeg` 缓存；首启显示“正在检测…”；窗口关闭后不写玻璃画面。
8. **ChatView**：异常后恢复输入；实现幂等 `IDisposable`。

完整对照见 [2.13.5-review-fixes-2.13.4审阅修复记录.md](reviews/2026/2.13.5-review-fixes-2.13.4审阅修复记录.md)。

### 验证

- `dotnet build -c Release`：0 警告 0 错误。
- `--selftest`：失败项 0；配置修复新增缺版本/溢出/未来只读/非 chat Extras 加密/坏状态 `.bak`。
- `--smoke 15 --smoke-visible`：退出码 0；热键全部注册、启动/退出正常。
- 临时目录实测：未来版本只读且文件未变；主文件缺失/为空从 `.bak` 恢复；无版本当前格式补写且保留 chat/media/dropstation；明文 Key 的 `.bak/.broken/.tmp` 全部清洗。

### 剩余

- API 局域网 HTTP opt-in、主题导入超时、归一化整份重置、指标次级项、SelfTest 隔离/独立测试工程、结构债未做；
- 热键失败恢复依赖进程内状态；中转站 Move + 销毁后完成只补状态不删源；媒体 Stop 后台收尾最多约 1s。

---

## 38. v2.13.6（功能分支 `feature/runtime-card-loading`，未合并）

### 背景

v2.12.2 的调研文档提出 `plugins/cards/*.dll` 运行时扩展卡片；本轮先做 P0/P1 可信本地插件 spike：
验证独立 ALC 加载、启动早期注入、示例插件进入添加菜单、未知 Kind 不破坏配置。

### 改动

1. **`CardRegistry`**：静态发现改为可初始化快照；新增 `Initialize(external modules)`，内置 + 插件按 Order 合并、Kind 冲突拒绝；未知 Kind 不再回退改写，`ResolveKind` 保留原值。
2. **`CardPluginLoader`**：扫描 `plugins/cards/<id>/manifest.json`；校验 `apiVersion=1`、assembly/entryType；独立可收集 ALC + `AssemblyDependencyResolver`；宿主程序集交回默认 ALC 保证契约 Type 一致；坏插件只记日志。
3. **启动时序**：`App` 在截图 / 配置归一化前调用 `CardRegistry.Initialize(CardPluginLoader.LoadAll())`，失败不阻止启动。
4. **示例插件**：`samples/RuntimeCardExample`（`CardModuleBase` 文字卡 + manifest + 构建/安装说明）。
5. **未知 Kind 保留**：`CardModel.Normalize` 对未注册 Kind 保留 Kind / Content / Extras，等插件恢复后自动可用；自检覆盖。
6. **安全边界**：`plugins/` 不跟仓库；ALC 不是沙箱，只加载可信本地插件；第一版不做热插拔。

### 验证

- `dotnet build -c Release`：0 警告 0 错误（2.13.6）。
- `--selftest`：失败项 0；覆盖未知 Kind 保留。
- 示例插件安装到 `bin/Release/plugins/cards/example-clock` 后启动：日志显示 7 个模块（内置 6 + 插件 1）。
- `--screenshot-cards` 用临时配置加入 `Kind=example-clock`：生成 8 张卡截图，首行「插件时钟 · HH:mm:ss」。
- 删除插件后重启：配置中的 `Kind=example-clock` 与文件字节保持不变。

### 剩余

- 插件缺失时 UI 仍会回退默认卡渲染（配置已保留，但不显示占位卡）；
- 没有签名 / 白名单 / shadow copy / 热重载；ALC 不是安全沙箱；
- 插件必须与宿主同目标框架、同 API 版本，第一版锁定 `apiVersion=1`。

---

## 39. v2.14.0（功能分支 `feature/runtime-card-loading`，本次提交）

### 背景

v2.13.6 的 spike 只做到「重启加载可信本地插件」：插件缺失时 `Kind` 能被保留，但界面仍会回退成默认卡；
插件 DLL 被宿主锁住，开发时只能反复重启；没有清单校验、没有加载报告，也没有热重载。独立风险复核
（仓库外临时审阅报告，未提交）指出影子复制回退、Kind 校验、设置页引用、ALC 回收证据与发布数据保护等方向。
本轮把**生产默认路径**补齐（仍是重启生效），并把 `--plugin-dev` 做成只在开发期使用的纯文字卡热重载。

### 改动

1. **插件影子复制**：加载前把 `<exe>/plugins/cards/<id>/`（或 `%LOCALAPPDATA%\MirrorpondHUD\plugins\cards\<id>`）整目录复制到
   `%LOCALAPPDATA%\MirrorpondHUD\plugin-cache\<id>-<时间戳>-<随机>` 再加载，源目录不再被锁，运行中可覆盖 / 删除 DLL，
   下次加载用新文件；启动时清理上一轮残留（日志「已清理插件影子缓存 N 个」）。`LocalAppData` 不可用时影子根退到系统临时目录；
   复制失败则回退源目录直接加载（WARN，源 DLL 被锁，热重载可能不可用），坏插件不影响宿主启动。
2. **缺失插件占位卡**：`CardRegistry.Get` 对未注册且不是旧别名的 `Kind` 返回按原 Kind 渲染的 `UnavailableCardModule`
   （「插件不可用：<kind>」+ 重新安装提示）。占位模块不进入 `Modules`，因此不会出现在「添加卡片」菜单；
   `Kind` / `Content` / `Extras` 原样保留、不写回配置；插件装回后 dev 模式自动热重载恢复，生产模式下次启动恢复。自检新增占位断言。
3. **manifest / Kind 校验**：`manifest.json` ≤ 256 KB；`id` ≤ 100 字符且只允许字母数字与 `.-_`；`apiVersion` 必须为 1；
   `assembly` 只接受裸 DLL 文件名；`entryType` 非空、不含空白，入口类型必须存在、非抽象 / 接口、实现 `ICardModule` 且有 public 无参构造；
   模块 `Kind` ≤ 64 字符、只允许字母数字与 `.-_`，并拒绝内置 Kind 与旧别名
   （`infotext` / `command` / `media` / `chat` / `dropstation` / `buttons` / `metrics` / `clock` / `keys` / `text`）。
   任一校验失败只拒绝该插件并写明原因，不阻止宿主启动。
4. **加载报告与重复拒绝**：新增 `CardPluginLoadReport`（成功句柄 + 失败原因 + `HasErrors`）；同批扫描中重复 `id`、重复 `Kind`、
   空 Kind 一律拒绝；启动日志输出「运行时插件加载完成：成功 N 个，失败 M 个」。
5. **`--plugin-dev` 纯文字卡热重载**：监听便携目录与 `%LOCALAPPDATA%` 插件目录，文件变化 700 ms debounce；
   先完整加载并校验新模块，任一目录有加载错误就整轮放弃、保留旧模块；只接受纯文字卡，拒绝 `IRichCardModule`、
   `IsInteractive`、`ICardLegacyAlias`、`ICardEditorSection`；顺序为「换注册表 → 刷新卡片（关闭设置窗并释放编辑器、
   重注册热键）→ 卸载旧 ALC」；失败不改写配置、不退出宿主。
6. **延迟回收验证**：卸载请求后不在同一消息轮判定，交给 800 ms `DispatcherTimer`（Background 优先级）做 3 轮
   `GC.Collect()` + `WaitForPendingFinalizers`，再检查模块 / ALC 上下文弱引用；日志区分「均已回收」「模块已回收、上下文延迟回收」
   「仍有模块引用」三种结果，验证后清理影子目录。新增可选 `ICardModuleLifetime.OnPluginUnloading`（additive，`apiVersion` 保持 1），
   在 Unload 前让插件停线程 / 解绑事件。
7. **设置页释放与刷新**：`SettingsWindow.ReleaseCardEditorsForPluginReload` 逐个 `CardEditor.ReleaseModule()`、
   摘掉 `CardList.ItemsSource` 并清空编辑器列表，`CloseForReal` 复用同一路径；`OverlayController.ReloadPluginCards`
   只重建模块引用发生变化的卡片，文字卡直接重画、不重建窗口。
8. **发布与退出**：`publish.bat` 在 `rd /s /q bin\Release` 前后备份 / 恢复 `bin\Release\plugins`（连同 settings / log），
   重发布不再删用户插件；退出时先 `ReplaceExternal(空)` 摘注册表引用再卸载当前句柄，第二实例早退不再误报插件清理日志。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/CardPluginLoader.cs` | +592 / −60 | manifest / Kind 校验、影子复制与回退、加载报告、重复拒绝、卸载探针 |
| `src/Cards/CardRegistry.cs` | +112 / −28 | 「插件不可用」占位模块、`ReplaceExternal` |
| `src/Ui/OverlayController.cs` | +63 / 新增 | `ReloadPluginCards`：关设置窗、按 Kind 重绑卡片、重注册热键 |
| `src/App.xaml.cs` | +28 / −2 | 启动清影子缓存 + 加载报告、`--plugin-dev` 启动监听、退出顺序 |
| `src/Ui/CardEditor.cs` | +23 / −5 | `ReleaseModule`，热重载前摘掉编辑器对模块的引用 |
| `src/Ui/SettingsWindow.xaml.cs` | +16 / 新增 | `ReleaseCardEditorsForPluginReload` / `CloseForReal` |
| `src/SelfTest.cs` | +12 / 新增 | 缺失插件占位卡断言 |
| `src/Cards/CardModule.cs` | +10 / 新增 | 可选生命周期接口 `ICardModuleLifetime` |
| `src/Cards/UnavailableCardModule.cs` | +38 / 新增 | 按原 Kind 渲染的「插件不可用」占位模块 |
| `src/Ui/PluginDevReloader.cs` | +327 / 新增 | 目录监听、debounce、安全与失败策略、延迟弱引用验证 |
| `publish.bat` | +8 / −2 | 备份 / 恢复 `bin\Release\plugins` |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本号 2.13.6 → 2.14.0 |

文档同步更新：`README.md`、`docs/runtime-card-extensions.md`、`docs/runtime-card-hot-reload.md`、`samples/RuntimeCardExample/README.md`。

### 实测

- `dotnet build MirrorpondHUD.csproj -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**（新增「插件不可用」占位卡断言）。
- 热重载 v1 → v2：在 app 副本目录用测试插件（`Kind=hotreload-test`）覆盖 DLL + manifest，日志依次出现
  「检测到插件目录变化，开始热重载」→「已加载卡片插件 Hot Reload Test …（文字卡，影子副本）」→「运行时插件模块已替换」→
  「已刷新 1 张卡片」→「插件热重载完成」；卡片 marker 从 v1 变为 v2 新模块实际渲染的文本。
- 运行中移走插件目录：日志「未发现运行时卡片插件」「运行时插件模块已替换：内置 6，外部 0」，卡片显示「插件不可用：hotreload-test」；
  `settings.json` 的 SHA-256 前后一致，`Kind` / `Extras` 未被改写；放回插件目录后 dev 模式自动加载恢复（生产模式重启恢复）。
- ALC 回收：最新一轮日志「插件 ALC 已卸载（模块 / 上下文弱引用均已回收）」；部分轮次出现
  「插件模块已回收，ALC 上下文仍在卸载（运行时延迟回收；开发模式可接受）」，见残余风险。
- 影子复制：日志出现「已清理插件影子缓存 1 个」「已加载卡片插件 …（…，影子副本）」；运行中覆盖 / 删除源插件 DLL 无 sharing violation。

### 风险与边界

- **生产默认仍是「重启生效」**：设置页不提供热重载 / 卸载按钮；`--plugin-dev` 只是开发者开关，不是正式功能。
- **ALC 不是安全沙箱**：插件以当前用户权限运行，影子复制不改变信任模型；宿主只加载用户明确安装的可信本地插件。
- **富内容卡拒绝热重载**：`IRichCardModule`、交互卡、带 `ICardEditorSection` 或 `ICardLegacyAlias` 的插件在 dev 下都会拒绝并提示重启；
  富内容卡片的生产加载保持现状。
- **插件 static 可变状态 / 后台线程 / `DispatcherTimer` / 事件订阅**仍可能钉住 ALC；`ICardModuleLifetime` 只是 best-effort，
  弱引用只能事后发现、不能预防。
- **设置窗会被热重载强制关闭，未保存的编辑会丢失**（设置页控件会钉住旧 ALC）。
- 若 `ReloadPluginCards` 在换完注册表后抛异常，旧句柄会保留到重启（不卸载，避免视觉树引用已卸载类型）；
  整轮扫描中任一加载错误会放弃本轮并保留旧模块。
- 上下文回收存在延迟；不能把「`Unload()` 调用成功」当作回收成功。
- 影子复制是**全量复制、无签名 / 哈希 / 白名单**：磁盘双份、启动复制耗时、无完整性校验；旧缓存依赖下次启动清理。
- 插件加载在 UI 线程：坏插件构造函数可挂起启动；`FileSystemWatcher` 错误只记日志、不重建监听。
- `Extras` 若被插件类型实例（如属性 DTO）钉住，仍可能阻碍回收；插件 API 建议只放 JSON 原语 / public field。

### `--plugin-dev` 使用方式

```bat
:: 1) 构建宿主（示例插件：dotnet build samples\RuntimeCardExample\RuntimeCardExample.csproj -c Release）
dotnet build -c Release

:: 2) 把插件放到 plugins/cards/<id>/（或 %LOCALAPPDATA%\MirrorpondHUD\plugins\cards\<id>/）
::    示例：copy samples\RuntimeCardExample\bin\Release\RuntimeCardExample.dll bin\Release\plugins\cards\example-clock\

:: 3) 以开发模式启动
bin\Release\MirrorpondHUD.exe --plugin-dev

:: 需要自动退出 / 收集日志时可配合 --smoke
bin\Release\MirrorpondHUD.exe --plugin-dev --smoke 90 --smoke-visible
```

- 监听 `<exe>/plugins/cards` 与 `%LOCALAPPDATA%\MirrorpondHUD\plugins\cards`（目录不存在会自动创建，两个根都监听）。
- 改完 `manifest.json` 或 DLL 保存即可，700 ms debounce 后自动重载；日志会说明成功或拒绝原因。
- 只支持纯文字卡；富内容卡、交互卡、带设置区块或旧 Kind 别名的插件会提示「请重启宿主」，不会替换。
- 热重载不写配置；重载期间设置窗会被关闭。生产使用不要带 `--plugin-dev`，装 / 换插件后重启。

---

## 40. v2.14.1（`730fd39`，功能分支 `feature/runtime-card-loading`）

### 背景

v2.13.6 / v2.14.0 的运行时插件走的是方案 A：插件直接引用 `MirrorpondHUD.dll`，宿主把整个公开面当契约。
这能最快跑通链路，但契约 = 整个宿主，宿主内部重构就可能破坏插件，也无法同时支持多个宿主版本；
扩展调研（`docs/runtime-card-extensions.md` §4.1）与模块化评审都建议长期走方案 B。本轮做方案 B 的第一步：
把契约与 DTO 拆到独立程序集，并用类型转发保住旧插件的二进制。

### 改动

1. **新增 `MirrorpondHUD.Contracts` 契约程序集**：`net8.0-windows` + `UseWPF` 类库，命名空间保持不变
   （`MirrorpondHUD.Cards` / `MirrorpondHUD.Core` / `MirrorpondHUD.Metrics` / `MirrorpondHUD.Text`），减少源码改动。迁出 15 个源码文件：
   - Cards 契约：`CardHost` / `CardModule` / `CardSettingsModule` / `RichCard`
     （`ICardModule` / `IRichCardModule` / `CardModuleBase` / `RichCardModuleBase` / `ICardHost` / `ICardSettingsModule` 等）；
   - 设置与 DTO：`Settings`（含 `OverlaySettings` / `StyleSettings` / `CliSettings` / `DataSettings` / `BehaviorSettings` /
     `HotkeySettings` / `CardActionHotkey` / `CommandSettings` / `MediaSettings` / `CardSettings` / `ChatSettings`）；
   - 渲染上下文与采样：`CardRenderContext`、`MetricsSnapshot`（含 `DriveSample` / `NvidiaSample`）、`KeyHistory`；
   - 模板与变量：`TemplateEngine` / `Variables` / `KeyNames`；
   - 基础工具：`Log` / `Json` / `SecretStore` / `ColorCode` / `Icons` / `Keycaps`。
2. **宿主引用与旧插件兼容**：宿主 csproj 改为 `ProjectReference` 契约工程，并排除 `src\Contracts\**` 的默认编译；
   新增 `src/TypeForwards.cs`，对 43 个契约类型做 `TypeForwardedTo`。因此 2.13.6 / 2.14.0 编译、
   `AssemblyRef` 仍指向 `MirrorpondHUD` 的旧插件二进制无需重编译即可加载，`typeof(ICardModule)` 与宿主仍是同一个 Type。
3. **插件 ALC 同时对两个程序集放行**：`CardPluginLoadContext.Load` 对宿主 `MirrorpondHUD` 与契约
   `MirrorpondHUD.Contracts` 都返回 `null`，两者都交给默认 ALC；插件自己的依赖仍走插件 ALC。
4. **示例插件改引 Contracts**：`samples/RuntimeCardExample` 从 `HintPath` 引用宿主 DLL 改成对 `src/Contracts` 的
   `ProjectReference`（`Private=false`，不把契约 DLL 复制进插件目录）。
5. **ThemeCatalog 资源查找修正**：主题资源编在宿主程序集，`Settings` 迁出后原来的 `typeof(Settings).Assembly`
   会指到 Contracts，改为 `typeof(ThemeCatalog).Assembly`。
6. **可见性收口**：`Log` / `Json` 仍是 Contracts 内部实现，用 `InternalsVisibleTo("MirrorpondHUD")` 只向宿主开放；
   WPF 共享控件与 `ThemeTokens` 留在宿主（`ThemeTokens` / `ThemeResolver` 在 2.14.3 迁入，见 §42）。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +27 / 新增 | 契约程序集工程（WPF / net8.0-windows / 版本 2.14.1） |
| `src/TypeForwards.cs` | +50 / 新增 | 43 个契约类型的宿主类型转发 |
| `src/Contracts/...`（15 个文件） | 0 / 0 | 契约、设置 DTO、渲染上下文、采样、模板与基础工具原样迁出 |
| `src/Cards/CardPluginLoader.cs` | +8 / −3 | 插件 ALC 对宿主 + Contracts 都返回 `null` |
| `src/Core/ThemeCatalog.cs` | +2 / −1 | 主题资源改用 `typeof(ThemeCatalog).Assembly` |
| `src/Contracts/AssemblyInfo.cs` | +4 / 新增 | `InternalsVisibleTo("MirrorpondHUD")` |
| `MirrorpondHUD.csproj` | +9 / −1 | 引用 Contracts、排除其源码、版本 2.14.0 → 2.14.1 |
| `samples/RuntimeCardExample/RuntimeCardExample.csproj` | +3 / −4 | 插件改引 Contracts 工程 |

### 实测

- `dotnet build MirrorpondHUD.csproj -c Release`：**0 警告 0 错误**；示例插件同样 0 / 0。
- `--selftest`：**失败项 0**（占位卡等既有断言保持通过）。
- 旧插件路径：2.13.6 / 2.14.0 编译、引用 `MirrorpondHUD.dll` 的插件二进制通过类型转发加载成功。
- 新插件路径：只引用 `MirrorpondHUD.Contracts` 的示例插件加载成功（日志「已加载卡片插件 Example Clock 0.1.0 …」）。
  两条路径均实测 selftest 通过。

### 风险

- **类型转发只增不减**：删除 / 改名 / 改签名一个已转发的类型，会让旧插件在加载时失败；必须提升 `apiVersion` 并给出迁移说明。
- **两程序集版本要同步**：宿主与 Contracts 版本号保持一致（2.14.x），发布时不能只升一个。
- **WPF 共享控件未拆**：`CardButton` / `CardList` / `CardInput` 等仍在宿主；插件若要用只能额外引用宿主，
  回到方案 A 的耦合。`ThemeTokens` / `ThemeResolver` 在 2.14.3 才迁入 Contracts。
- **契约内部实现边界**：`Log` / `Json` 仍靠 `InternalsVisibleTo` 给宿主用，不是稳定公开 API，插件不要直接依赖。

---

## 41. v2.14.2（`f67a255`，功能分支 `feature/runtime-card-loading`）

### 背景

方案 B 第一步只搬了类型，`ConfigStore`（Core 层）仍直接调 `CardModel.Normalize`（Cards 层）：
每次 Load / Save 都要为卡片归一化反向引用 Cards，Core→Cards 的编译依赖还在，契约边界没有真正闭合。
扩展文档的审计表把这条列为“拆契约前必须先解开的环”。

### 改动

1. **归一化钩子**：`ConfigStore` 新增 `public static Action<Settings> SettingsNormalizer` 与私有 `NormalizeCards`；
   `Load`（正常 / 失败回退两条路径）与 `SaveCore`（`Save` 内部）里三处 `CardModel.Normalize(settings)` 改调钩子（钩子为空时跳过）。
2. **宿主注入**：`App.OnStartup` 在插件加载、`CardRegistry.Initialize` 之后、第一次 `ConfigStore.Load` 之前
   注入 `ConfigStore.SettingsNormalizer = CardModel.Normalize`。
3. **行为不变**：卡片归一化（未知 Kind 保留、旧别名、默认字段）仍由 `CardModel` 完成；只是调用方向反转成
   Core 提供委托、宿主注入。
4. 自检在 2.14.3 的契约身份断言里检查 `ConfigStore.SettingsNormalizer != null`。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Core/ConfigStore.cs` | +16 / −4 | 去掉 `using MirrorpondHUD.Cards`，新增 `SettingsNormalizer` 委托与 `NormalizeCards` |
| `src/App.xaml.cs` | +2 / 新增 | 启动早期注入 `CardModel.Normalize` |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.1 → 2.14.2 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.1 → 2.14.2 |

### 实测

- `dotnet build MirrorpondHUD.csproj -c Release`：**0 警告 0 错误**。
- `--selftest`：**失败项 0**。
- 卡片归一化仍生效：损坏 / 迁移配置在 Load / Save 后的 Kind、旧别名与默认字段行为与 2.14.1 一致。

### 风险

- 静态可变委托是进程级状态：任何绕过 `App` 的测试宿主 / 工具都必须自己注入，否则卡片归一化被跳过。
- 注入时机敏感：必须早于第一次 `ConfigStore.Load`，否则首次加载漏归一化；2.14.3 自检只断言“已注入”，不覆盖时序。
- 委托指向宿主方法，不参与插件 ALC 隔离；插件不能依赖它。

---

## 42. v2.14.3（功能分支 `feature/runtime-card-loading`，本次提交）

### 背景

2.14.1 把契约 / DTO 搬进 `MirrorpondHUD.Contracts` 后，`ThemeTokens` / `ThemeResolver` 仍留在宿主的
`src/Ui/ThemeTokens.cs`：插件拿得到 `StyleSettings` 却用不到令牌解析，而且 `ThemeResolver.Resolve` 依赖宿主的
`OverlaySurface.ParseColor`，无法跟着契约走。本次把该文件整体迁入 Contracts（`ThemeResolver` 改用 Contracts 内
`ColorCode.TryParse`），补上版本号与契约身份自检，并做最终验证。WPF 共享控件仍留宿主，方案 B 第二阶段不变。

### 改动

1. **ThemeTokens 迁入 Contracts**：`src/Ui/ThemeTokens.cs` → `src/Contracts/Ui/ThemeTokens.cs`，
   `namespace MirrorpondHUD.Ui` 保持不变；`ThemeResolver.Resolve` 的 `OverlaySurface.ParseColor(...)` 改为
   Contracts 内 `ColorCode.TryParse`（新增本地 `ParseColor` 帮助方法），去掉对宿主实现的依赖。
2. **宿主类型转发**：`src/TypeForwards.cs` 增加 `ThemeTokens`、`ThemeResolver` 两个 `TypeForwardedTo`（累计 45 个），
   旧二进制引用 `MirrorpondHUD.Ui.ThemeTokens` 时仍由默认 ALC 解析到 Contracts 里的同一个 Type。
3. **版本号**：宿主 csproj 与 Contracts csproj 均为 **2.14.3**。
4. **SelfTest 契约身份断言**：新增 `contractsOk`，断言 `ICardModule` / `CardRenderContext` / `Settings` 所在程序集是
   `MirrorpondHUD.Contracts`、`CardRegistry` 是 `MirrorpondHUD`、且 `ConfigStore.SettingsNormalizer != null`，并入卡片自检。
5. **最终验证**：构建 0 / 0、`--selftest` 失败项 0；旧插件（2.13.6 / 2.14.0 编译、引用宿主）与新示例插件
   （只引用 Contracts）两条加载路径均实测通过。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Contracts/Ui/ThemeTokens.cs` | +15 / −8 | 从 `src/Ui/ThemeTokens.cs` 迁入；改用 Contracts 内 `ColorCode` |
| `src/TypeForwards.cs` | +2 / 新增 | `ThemeTokens` / `ThemeResolver` 类型转发 |
| `src/SelfTest.cs` | +11 / 新增 | 契约身份断言（程序集身份 + 归一化钩子） |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.2 → 2.14.3 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.2 → 2.14.3 |

文档同步更新：`README.md`、`docs/version-history.md`、`docs/runtime-card-extensions.md`、
`docs/runtime-card-hot-reload.md`、`samples/RuntimeCardExample/README.md`（规模另计）。

### 实测

- `dotnet build MirrorpondHUD.csproj -c Release`：**0 警告 0 错误**；示例插件 0 / 0。
- `--selftest`：**失败项 0**，含新增契约身份断言（2.14.3 冒烟日志 `版本=2.14.3.0`）。
- 旧插件加载：2.13.6 / 2.14.0 编译、引用 `MirrorpondHUD.dll` 的二进制经 `TypeForwardedTo` 加载成功，selftest 通过。
- 新插件加载：只引用 `MirrorpondHUD.Contracts` 的 `ExampleClockCard` 加载成功
  （日志「已加载卡片插件 Example Clock 0.1.0」，模块数内置 6 + 外部 1）。
- `--plugin-dev --smoke` 冒烟中示例插件经历热重载 / 模块替换，日志正常（仓库外临时日志，未提交）。

### 风险

- **UiKit 共享控件未拆**：`CardButton` / `CardList` / `CardInput` / `CardHeader` / `CardDropOverlay` / `CardStatus` /
  `CardTextBox` / `CliUi` 仍在宿主；插件要用这些控件只能额外引用宿主，方案 B 第二阶段再抽 `MirrorpondHUD.UiKit`。
- **旧二进制兼容靠类型转发**：2.13.6 / 2.14.0 插件不需要重编译，但前提是契约类型继续以转发形式存在；
  将来删类型 / 改签名必须先提升 `apiVersion`。
- **ThemeTokens 迁移是二进制破坏点**：`ThemeTokens` / `ThemeResolver` 的物理程序集变了，靠宿主转发兼容；
  直接 `typeof(ThemeTokens).Assembly` 做判断的第三方代码会看到 `MirrorpondHUD.Contracts`。
- **版本一致性**：宿主与 Contracts 必须同为 2.14.3；若只升一个，自检的契约身份断言仍过，但发布包会混版本。

---

## 43. v2.14.4（`ef70cea`，功能分支 `feature/runtime-card-loading`）

### 背景

2.14.1–2.14.3 用宿主 `TypeForwardedTo` 保住旧插件（2.13.6 / 2.14.0 编译、引用 `MirrorpondHUD.dll` 的二进制）：
契约虽然搬到了 `MirrorpondHUD.Contracts`，旧二进制仍能解析到同一个 Type。但项目判断插件总量少、
不以兼容性为目标，继续收紧边界更划算：删掉兼容层，把插件 API 从 1 升到 2，旧插件不再承诺可加载。

### 改动

1. **删除 `src/TypeForwards.cs`**（−52 行）：宿主不再对契约类型做 `TypeForwardedTo`；契约类型只存在于
   `MirrorpondHUD.Contracts`，引用宿主 `MirrorpondHUD.dll` 的旧插件二进制不再保证可加载。
2. **插件 API 升到 2**：`CardPluginLoader.SupportedApiVersion` 从 1 改为 2，`manifest.json` 的
   `apiVersion` 必须为 2。`apiVersion=1` 的旧 manifest 会被明确拒绝，日志为
   「卡片插件 API 版本不兼容: <id> api=1（宿主支持 2）」，只影响该插件、宿主照常启动。
3. **示例 manifest 升版**：`version` 0.1.0 → 0.2.0，`apiVersion` 1 → 2。
4. 版本号：宿主 csproj 与 Contracts csproj 从 2.14.3 → 2.14.4。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/TypeForwards.cs` | 0 / −52 | 删除类型转发兼容层 |
| `src/Cards/CardPluginLoader.cs` | +1 / −1 | `SupportedApiVersion` 1 → 2 |
| `samples/RuntimeCardExample/manifest.json` | +2 / −2 | version 0.2.0、apiVersion 2 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.3 → 2.14.4 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.3 → 2.14.4 |

### 实测

- 构建通过；`--selftest`：**失败项 0**。
- 新插件（只引用 Contracts、`apiVersion=2`）加载成功。
- 旧插件（`apiVersion=1`、2.14.3 及之前编译）被明确拒绝：日志「卡片插件 API 版本不兼容: … api=1（宿主支持 2）」，
  宿主不崩溃，其余插件与卡片不受影响。

### 风险

- **破坏性变更**：2.14.3 及之前编译的插件必须重编译（改为引用 Contracts）并把 `apiVersion` 改成 2，否则不加载；
  这是有意的取舍（插件量少，不再维护类型转发兼容层）。
- `TypeForwardedTo` 删除后，用 `typeof(...).Assembly` 判断程序集的第三方代码会直接看到
  `MirrorpondHUD.Contracts`，不再有宿主转发兜底。
- 插件 API 从 1 到 2 的迁移目前只有本文档与扩展文档说明，设置页 / 日志没有“请升级插件”的用户指引。

---

## 44. v2.14.5（功能分支 `feature/runtime-card-loading`，本次提交）

### 背景

2.14.1–2.14.4 已把契约 / DTO 拆到 Contracts、移除旧插件兼容层，但 8 个共享 WPF 控件
（`CardButton` / `CardList` / `CardStatus` / `CardHeader` / `CardInput` / `CardTextBox` / `CardDropOverlay` / `CliUi`）
仍留在宿主 `src/Ui/Controls`：插件想复用这些公开控件只能引用宿主，等于回到方案 A 的耦合。
本轮把它们抽成独立 `MirrorpondHUD.UiKit`，方案 B 的主要程序集边界完成。

### 改动

1. **新增 `MirrorpondHUD.UiKit` 程序集**：`net8.0-windows` + `UseWPF` 类库，`ProjectReference` Contracts
   （不引用宿主）；工程文件 `src/UiKit/MirrorpondHUD.UiKit.csproj`，版本 2.14.5。
2. **8 个共享控件迁入**：`src/Ui/Controls/*.cs` → `src/UiKit/*.cs`，命名空间保持 `MirrorpondHUD.Ui.Controls`
   不变；控件里的 `OverlaySurface.ParseColor(...)` 全部改用 `CardPalette.TryColor(...)`。
3. **颜色解析去宿主依赖**：`CardPalette.TryColor`（`src/UiKit/CliUi.cs`）改为直接调用 Contracts 的
   `ColorCode.TryParse`，不再依赖宿主 `OverlaySurface`；UiKit 只依赖 Contracts。
4. **宿主引用 UiKit**：宿主 csproj 保持 `ProjectReference` Contracts，并新增 UiKit 引用，同时排除 `src\UiKit\**` 的默认编译。
5. **内部可见性**：`src/UiKit/AssemblyInfo.cs` 用 `InternalsVisibleTo("MirrorpondHUD")` 让宿主卡片与自检
   访问 `CliPanelView` 等内部绑定状态；插件侧只用公开控件 API。
6. **插件 ALC 放行 UiKit**：`CardPluginLoadContext.Load` 除宿主 / Contracts 外，对 `MirrorpondHUD.UiKit`
   也返回 `null`，由默认 ALC 提供，保证插件与宿主拿到同一份控件类型。
7. 版本号：宿主 / Contracts / UiKit 三个 csproj 均为 2.14.5。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/UiKit/MirrorpondHUD.UiKit.csproj` | 31 行 / 新增 | UiKit 类库工程（WPF / net8.0-windows / 引用 Contracts） |
| `src/UiKit/AssemblyInfo.cs` | 4 行 / 新增 | `InternalsVisibleTo("MirrorpondHUD")` |
| `src/UiKit/CardButton.cs` 等 8 个文件 | +11 / −9 | 从 `src/Ui/Controls` 迁入；颜色解析改用 `CardPalette.TryColor` / `ColorCode` |
| `src/Cards/CardPluginLoader.cs` | +5 / −3 | 插件 ALC 对宿主 / Contracts / UiKit 都返回 `null` |
| `MirrorpondHUD.csproj` | +6 / −1 | 引用 Contracts + UiKit、排除 UiKit 源码、版本 2.14.4 → 2.14.5 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.4 → 2.14.5 |

文档同步更新：`README.md`、`docs/version-history.md`、`docs/runtime-card-extensions.md`、
`docs/runtime-card-hot-reload.md`、`samples/RuntimeCardExample/README.md`（规模另计）。

### 实测

- `dotnet build MirrorpondHUD.csproj -c Release`：**0 警告 0 错误**（Contracts / UiKit / 宿主三工程）。
- `--selftest`：**失败项 0**（共享控件、外观令牌等既有断言 OK）。
- `--smoke 8 --minimized`：exit 0。
- 显式引用 `MirrorpondHUD.UiKit` 的临时插件加载验证通过：插件只引用 Contracts + UiKit，UiKit 由默认
  ALC 提供（宿主 ProjectReference 保证已加载），与宿主拿到同一份控件类型。

### 风险

- **控件二进制边界**：8 个控件换到 `MirrorpondHUD.UiKit`，插件的 `AssemblyRef` 从宿主变成 UiKit；
  与 2.14.4 的 API 2 配套，旧插件本来就需要重编译。
- **UiKit 插件加载只是临时验证**：用临时插件跑通了加载，尚未固化成示例 / 回归用例；
  后续可补一个固定的 UiKit 示例插件。
- **自检仍是宿主内断言**：`--selftest` 在宿主进程里跑，能验证控件行为与契约身份，不能替代插件 ALC 场景。
- 版本三件套（宿主 / Contracts / UiKit）必须同步为 2.14.5，发布时不能只升一个。

---

## 45. v2.14.6（功能分支 `feature/runtime-card-loading`，本次提交）

### 背景

2.14.5 已把共享 WPF 控件拆到 `MirrorpondHUD.UiKit`，插件程序集边界完成并推送（`a0fe549`）。
按 2.14.5 clean 副本的两份审阅报告（仓库外临时报告，未提交），
本轮只做**低风险清理**与一处让错误更早暴露的加载期校验，不动契约结构、不做用户配置迁移：

- 删死代码 / 无调用重载；
- 插件仍引用宿主程序集时明确拒绝（2.14.4 删除类型转发后，这种插件本就不该再被容忍）；
- 清理过期注释与失效的本地文档路径。

### 改动

1. **删 `CardPluginHandle.EntryType`**（`src/Cards/CardPluginLoader.cs`）：该属性与构造参数只写不读，
   加载日志用的是局部变量 `entryType`；删除属性、构造参数与调用点传参，行为不变。
2. **删 `SettingsMigration.Load(string, out bool)` 无调用重载**（`src/Core/SettingsMigration.cs`）：
   2-out 版本没有任何调用点（3-out / 4-out 版本仍被 `ConfigStore` / `SelfTest` 使用）。
3. **插件引用宿主程序集的显式拒绝**（`CardPluginLoader.LoadOne`）：`LoadFromAssemblyPath` 之后枚举
   `assembly.GetReferencedAssemblies()`，只要引用宿主 `MirrorpondHUD` 就拒绝该插件（丢弃 ALC 与影子目录）：
   日志「卡片插件引用了宿主程序集，已拒绝: <id>（请改为引用 MirrorpondHUD.Contracts）」，
   错误原因「插件引用了宿主程序集 MirrorpondHUD，必须改为引用 MirrorpondHUD.Contracts」。
   这是 2.14.4 删除 `TypeForwardedTo` 后的收口：插件必须只引用 Contracts（需要控件时加 UiKit）。
4. **过期注释 / 失效路径清理**：
   - `CardPluginLoader` 的 ALC 注释改为「宿主 / Contracts / UiKit」（2.14.5 已加 UiKit，注释漏写）；
   - `GlassBackdrop` 去掉不存在的 `docs/blockhelm-glass.md` 引用（该文件被 `.gitignore` 永久忽略）；
   - `ThemeFile` / `DragSource` 去掉失效的 `docs/theme-system.md` / `docs/file-transfer-station.md` 路径
     （设计文档在独立仓库，不随主仓库发布）。
5. 版本号：宿主 / Contracts / UiKit 三个 csproj 均为 2.14.6。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Cards/CardPluginLoader.cs` | +19 / −5 | 删 `CardPluginHandle.EntryType`；新增插件引用宿主的拒绝；ALC 注释更新 |
| `src/Core/SettingsMigration.cs` | 0 / −7 | 删除无调用的 `Load(string, out bool)` 重载 |
| `src/Ui/GlassBackdrop.cs` | +2 / −2 | 注释去掉不存在的 `docs/blockhelm-glass.md` |
| `src/Core/ThemeFile.cs` | +1 / −1 | 注释去掉失效的 `docs/theme-system.md` 路径 |
| `src/Ui/DragSource.cs` | +1 / −1 | 注释去掉失效的 `docs/file-transfer-station.md` 路径 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.5 → 2.14.6 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.5 → 2.14.6 |
| `src/UiKit/MirrorpondHUD.UiKit.csproj` | +1 / −1 | 版本 2.14.5 → 2.14.6 |

文档同步更新：`README.md`、`docs/version-history.md`（另计）。

### 实测

- 构建：宿主 / Contracts / UiKit **0 警告 0 错误**。
- `--selftest`：**失败项 0**。
- 引用宿主的测试插件（host-ref）被明确拒绝，日志出现「卡片插件引用了宿主程序集，已拒绝…」；宿主照常启动，不崩溃。
- 正常示例插件（只引用 `MirrorpondHUD.Contracts`、`apiVersion=2`）加载成功。
- 2.14.5 clean 审阅的验证保留：干净副本构建 / `--selftest` / `--smoke` / API2 示例加载 / API1 拒绝 /
  旧 Kind 运行时路径 / legacy schema 迁移，合计 **30/30 PASS**（脚本与日志在仓库外临时目录（未提交））。

### 审阅发现与未处理项

2.14.5 clean 副本有两份审阅报告：仓库外临时审阅报告（未提交）（不必要的兼容层与历史遗留）与
仓库外临时架构报告（未提交）（契约边界 / 架构）。2.14.6 只采纳低风险项，以下**未处理**，留待后续版本：

- **旧 Kind 别名链（metrics / clock / keys / text）仍是活运行时路径**：老配置每次启动都靠运行时别名渲染，
  直接删会让这些卡片显示「插件不可用」。需要先做 **SchemaVersion=7 迁移**（把旧 Kind 直接写成
  `infotext` + 正确 `Preset`，并在归一化改变 Kind 时落盘），保留至少一个版本后再删别名链。
- **`SettingsMigration` 旧结构迁移必须保留**：schema 0/1/2/3–5 → 6 是老用户唯一迁移路径；已知小缺陷是旧
  `clock` / `text` 自定义内容迁移后 `Preset` 可能落成 `metrics`（按「系统信息」显示，内容仍正常）——建议随
  Schema 7 一起修。
- **Contracts 瘦身（P1-1）未做**：`CommandSettings` / `MediaSettings` / `ChatSettings` / `SecretStore` /
  `Settings.Normalize` 的 chat 策略 / `Default*Content` 等内置卡专用内容仍在契约程序集，插件 ABI 面被污染；
  需要单独的公开面清单与迁移 PR。
- 审阅另列、本版未处理：插件 `Extras` 只支持 public field 序列化（属性值会静默丢失，建议文档化并做 JSON 往返纯化）、
  三工程版本分散 / 插件 ABI 无显式契约版本常量、`ReservedKinds` 与内置 Kind 清单双源、
  README `SchemaVersion` 长期写作 3/4（本次已改为 6）、`PluginManifest.author` 去留、`docs/*.md` 发布策略。

### 风险

- **新校验只覆盖编译引用**：`assembly.GetReferencedAssemblies()` 看不到反射 / 动态加载宿主的极端写法；
  但合法插件本来就不该引用宿主，这类插件仍会因缺少 `TypeForwardedTo` 在加载 / 类型解析时失败。
- **清理不改变运行行为**：删除的是死属性 / 无调用重载与注释路径；`SettingsMigration` 的 3-out / 4-out 版本保留，
  旧配置迁移路径不变。
- **未处理项仍是后续风险**：旧 Kind 删除 / Schema 7 / Contracts 瘦身都需要版本化迁移与回归，不能顺手删。
- 版本三件套（宿主 / Contracts / UiKit）必须同步为 2.14.6。

---

## 46. v2.14.7（`abcbcec`，功能分支 `feature/runtime-card-loading`）

### 背景

到 2.14.6 为止，项目一直保留两层历史兼容：旧 Kind 别名（`metrics` / `clock` / `keys` / `text` 自动转成
`infotext`）与 `SettingsMigration` 的 0/1/2/3/4/5 旧 Schema 迁移。2.14.5 的 clean 审阅把它们列为「必须保留」，
前提是“有用户”；但项目仍在开发阶段、没有用户，这两层兼容只会持续拖累结构演进。本轮按「无用户、可修改」
直接把它们删掉，让旧配置失效。

### 改动

1. **删旧 Kind 别名链**：删除契约 `ICardLegacyAlias`（`src/Contracts/Cards/CardSettingsModule.cs`）、
   `InfoTextCard.LegacyKinds`、`CardRegistry.TryResolveAlias`、`CardModel.Normalize` 的旧 Kind 归一；
   `clock` / `metrics` / `keys` / `text` 不再自动改写成 `infotext`（未知 Kind 保留，显示「插件不可用」占位，
   不写回配置）。
2. **删旧 Schema 迁移**：`SettingsMigration` 移除 0/1/2/3/4/5 迁移与 `LegacySettings` / `LegacyCard` /
   `LegacyHotkeys` / `UpgradeV2Command` / `UpgradeCardExtras` / `LooksLikeCurrentFormat` 等；
   旧 `SchemaVersion` 直接按损坏处理（备份 `.broken-*` 后使用默认设置），当前 `SchemaVersion=6` 与
   **缺版本号的当前格式**仍接受，更高版本仍只读。
3. **插件保留 Kind 收紧**：`CardPluginLoader.ReservedKinds` 只保留 6 个内置 Kind，旧 Kind 别名从插件占用清单移除；
   `PluginDevReloader` 去掉 `ICardLegacyAlias` 拒绝项。
4. **SelfTest 更新**：删除旧 Kind 迁移用例；旧 `SchemaVersion=1` 的期望从“迁移成功”改为“按损坏拒绝
   （`corrupted=true`、`needsSave=false`）”；缺口版本号 / 未来版本用例保留。
5. 版本号：宿主 / Contracts / UiKit 三个 csproj 均为 2.14.7。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Core/SettingsMigration.cs` | +17 / −333 | 删除 0–5 旧 Schema 迁移与 legacy DTO / 升级辅助 |
| `src/Cards/CardRegistry.cs` | 0 / −34 | 删除 `TryResolveAlias` 与 `Get` 的旧别名回退 |
| `src/Contracts/Cards/CardSettingsModule.cs` | 0 / −11 | 删除 `ICardLegacyAlias` 契约 |
| `src/Cards/InfoTextCard.cs` | +4 / −10 | 去掉 `LegacyKinds` 实现与旧 Kind 迁移注释 |
| `src/Cards/CardModel.cs` | 0 / −10 | 删除旧 Kind → `infotext` 归一 |
| `src/Cards/CardPluginLoader.cs` | +2 / −3 | `ReservedKinds` 去掉 4 个旧别名 |
| `src/Ui/PluginDevReloader.cs` | 0 / −6 | 去掉 `ICardLegacyAlias` 拒绝项 |
| `src/SelfTest.cs` | +4 / −24 | 删旧 Kind 用例；旧 Schema=1 期望改为按损坏拒绝 |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.6 → 2.14.7 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.6 → 2.14.7 |
| `src/UiKit/MirrorpondHUD.UiKit.csproj` | +1 / −1 | 版本 2.14.6 → 2.14.7 |

### 实测

- 构建：宿主 / Contracts / UiKit **0 警告 0 错误**。
- `--selftest`：**失败项 0**（旧 Kind 用例已删除；旧 Schema=1 的期望改为按损坏拒绝并被覆盖）。
- 行为由自检覆盖：旧 `SchemaVersion` 按损坏处理并回落默认设置；缺版本号当前格式仍接受；
  `Kind=clock` 等旧 Kind 不再被改写成 `infotext`，而是按未知 Kind 显示占位卡。

### 审阅发现与未处理项

- 2.14.5 clean 审阅把旧 Kind 别名链与 SettingsMigration 旧迁移列为「必须保留」，前提是存在用户数据；
  项目确认开发阶段无用户，本版直接删除、不再维护迁移层。将来若引入用户，需要另做导入 / 迁移工具。
- 未处理：无用户迁移路径（这是有意的破坏性变更）；Contracts 瘦身留到 2.14.8。

### 风险

- **旧配置直接失效**：0/1/2/3/4/5 旧 Schema 与旧 Kind 配置不再兼容，启动时按损坏备份并回落到默认设置；
  旧 Kind 卡片显示「插件不可用」占位，配置本身不被改写但不会自动恢复。
- 删除迁移层后回退性差：如果未来需要兼容旧版本，得重新设计迁移 / 导入路径。
- 旧 Kind 从插件保留清单移除后，插件理论上可以占用 `clock` 等 Kind；现有配置中的同名旧卡片会显示占位，
  属开发阶段可接受的取舍。

---

## 47. v2.14.8（`633e9d6`，功能分支 `feature/runtime-card-loading`）

### 背景

2.14.5 审阅的 P1-1（契约边界污染）指出：`MirrorpondHUD.Contracts` 里混着内置卡专用内容——
`CommandSettings` / `MediaSettings` / `ChatSettings`、DPAPI `SecretStore`、内置卡默认内容常量、
`Settings.Normalize` 里的 chat 加密策略等。它们让插件 ABI 面被内置卡实现细节绑住。2.14.7 删掉旧配置兼容后，
2.14.8 继续按「无用户、可修改」把这些内置实现迁回宿主，让 Contracts 只保留插件真正需要的通用契约。

### 改动

1. **内置卡设置迁回宿主**：`CommandSettings` / `MediaSettings` / `ChatSettings` 从
   `src/Contracts/Core/Settings.cs` 迁到新文件 `src/Core/BuiltInCardSettings.cs`（命名空间保持 `MirrorpondHUD.Core`）。
2. **DPAPI 迁回宿主**：`SecretStore` 从 `src/Contracts/Core/SecretStore.cs` 移到 `src/Core/SecretStore.cs`
   （rename，0 行变化）；Contracts 不再包含密文实现。
3. **默认内容迁回宿主**：4 个内置卡默认内容常量迁到新文件 `src/Cards/CardDefaults.cs`（internal）；
   `CardModel` / `InfoTextCard` / `Ui/Catalog` / `Ui/Screenshots` 改用 `CardDefaults`。
4. **Settings 只留通用配置**：`src/Contracts/Core/Settings.cs` 删除内置卡 DTO / 默认内容 / chat 加密遍历；
   保留 `Settings` / `OverlaySettings` / `StyleSettings` / `CliSettings` / `DataSettings` / `BehaviorSettings` /
   `HotkeySettings` / `CardActionHotkey` / `CardSettings`。`Settings.Normalize` 不再对任意卡片 `Extras` 做 chat
   加密（对话卡自己的 `ChatCard.InitializeCard` / `ChatOf` 仍调用 `ChatSettings.Normalize`，DPAPI 仍生效）。
5. **SelfTest / 版本**：旧 Schema=1 期望已在 2.14.7 改为按损坏拒绝（本版延续该预期）；版本号三工程均为 2.14.8。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Core/BuiltInCardSettings.cs` | +316 / 新增 | `CommandSettings` / `MediaSettings` / `ChatSettings` 迁回宿主 |
| `src/Core/SecretStore.cs` | 0 / 0（rename） | DPAPI 从 `src/Contracts/Core/SecretStore.cs` 迁回 |
| `src/Cards/CardDefaults.cs` | +21 / 新增 | 4 个内置卡默认内容常量 |
| `src/Contracts/Core/Settings.cs` | 0 / −345 | 删除内置卡 DTO、默认内容与 chat 加密遍历 |
| `src/Cards/CardModel.cs` | +3 / −3 | 默认内容改用 `CardDefaults` |
| `src/Cards/InfoTextCard.cs` | +5 / −5 | 预设 / 默认内容改用 `CardDefaults` |
| `src/Ui/Catalog.cs` | +2 / −1 | 预设面板内容改用 `CardDefaults` |
| `src/Ui/Screenshots.cs` | +1 / −1 | 演示内容改用 `CardDefaults` |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.7 → 2.14.8 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.7 → 2.14.8 |
| `src/UiKit/MirrorpondHUD.UiKit.csproj` | +1 / −1 | 版本 2.14.7 → 2.14.8 |

### 实测

- 构建：宿主 / Contracts / UiKit **0 警告 0 错误**。
- `--selftest`：**失败项 0**（旧 Schema=1 按损坏拒绝的预期已生效）。
- `--smoke 8 --minimized`：exit 0。

### 审阅发现与未处理项

- P1-1「Contracts 只放插件需要的类型」已完成主要部分：Contracts 现在只有插件契约 / 通用 DTO（`Settings` 通用配置、
  `CardSettings`、`MetricsSnapshot`、`KeyHistory`、`CardRenderContext`）、`ThemeTokens` / `ThemeResolver`、
  `Log` / `Json` 内部实现与 `ColorCode` / `Icons` / `Keycaps` 等工具。
- 仍留在 Contracts 的通用但偏宿主的类型：`Settings`（含 `Overlay` / `Style` / `Cli` / `Data` / `Behavior` / `Hotkey` /
  `CardSettings`）与 `ThemeTokens` / `ThemeResolver`；如果继续收紧，需要单独公开面清单与 API 版本规划。
- 审阅另列、本版未处理：插件 `Extras` 只支持 public field 序列化（属性值会静默丢失）、三工程版本分散 /
  插件 ABI 无显式契约版本常量、`ReservedKinds` 硬编码 6 个内置 Kind（2.14.7 已去旧别名）、
  `PluginManifest.author` 去留、`docs/*.md` 发布策略、single-file publish 下的插件加载未实测。
- 兼容性结论：旧插件 2.14.4 起不兼容、插件 API=2；旧配置 2.14.7 起不兼容（旧 Kind / 旧 Schema 不再迁移）。

### 风险

- **程序集身份变化**：`CommandSettings` / `MediaSettings` / `ChatSettings` / `SecretStore` 从 Contracts 迁回宿主，
  直接引用 Contracts 这些类型的第三方代码会编译失败；插件本就不应使用内置卡 DTO，属预期收缩。
- **`Settings.Normalize` 不再清洗任意 `Extras` 的 chat 明文**：对话卡自己的 `InitializeCard` / `ChatOf` 仍做 DPAPI
  归一化；若第三方把 chat DTO 塞进非 chat 卡，宿主不再兜底加密（当前无用户，可接受）。
- 版本三件套（宿主 / Contracts / UiKit）必须同步为 2.14.8。

---

## 48. v2.14.9（功能分支 `feature/runtime-card-loading`，基于 `d73d2ec`，本次提交）

### 背景

2.14.8 的最终复核报告（仓库外临时复核报告（未提交））结论：**55/55 PASS、无 P0**，
但列出 P1 × 2（`CardSettings` 契约默认值/注释、README 配置块说明）与 P2 × 11（注释 / 文档 / 测试夹具残留）。
本轮按“无用户、可修改”继续收尾，只修 P1 两项与部分低风险 P2，不改任何运行行为。

### 改动

1. **P1-1：`CardSettings` 契约修正**：`Kind` 默认值从已删除的 `"metrics"` 改为 `"infotext"`；删除残留的
   “媒体卡片配置”旧注释（2.14.8 把 `MediaSettings` 迁回宿主时留下的），改为“卡片配置（宿主通用模型；插件卡片同样使用）”。
2. **P1-2：README 设置示例对齐实际结构**：`settings.json` 示例从顶层 `Command` / `Media` 改为
   `Extras.command` / `Extras.media`（英文段同步为 `Extras.command` / `Extras.media` / `Extras.chat`），
   说明文字同步；自 2.14.0（schema 5/6）起这些块本来就在 `Extras` 里。
3. **P2 注释 / 夹具清理**：
   - `Settings.CurrentSchemaVersion` 注释改为“2.14.7 起不再迁移历史 Schema，旧文件按损坏备份后使用默认设置”；
   - `ConfigStore` 保存注释去掉已删除的旧迁移描述，只保留明文 Key / 损坏恢复处理；
   - `CommandSettings.Truncate` 注释改为当前语义（默认关、开启后按 `MaxLineChars` 截断，不再是“只为旧配置保留”）；
   - `CardPluginLoader` 类注释补“宿主 / Contracts / UiKit 三程序集”，Kind 冲突错误与日志去掉“旧别名”措辞；
   - `InfoTextCard.InferPreset` 注释改为当前用途（按内容纠回预设 / 未知归系统信息）；
   - `UnavailableCardModule` 占位文案改为「插件不可用：<kind>，请安装对应插件后重启 MirrorpondHUD（旧 Kind 已不再兼容）」，
     避免对已删除旧 Kind 给出“重新安装插件”的错误指引；
   - `SelfTest` 夹具把已删除的旧 Kind（`text` / `metrics`）改为 `infotext`（需要时带 `Preset`），注释同步。
4. 版本号：宿主 / Contracts / UiKit 三个 csproj 均为 2.14.9。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Contracts/Core/Settings.cs` | +3 / −8 | `CardSettings.Kind` 默认 `infotext`；删媒体卡注释、更新 Schema 注释 |
| `src/Cards/CardPluginLoader.cs` | +3 / −3 | ALC 注释补 Contracts / UiKit；Kind 冲突日志去“旧别名” |
| `src/Cards/InfoTextCard.cs` | +2 / −2 | `InferPreset` 注释更新 |
| `src/Cards/UnavailableCardModule.cs` | +1 / −1 | 占位文案区分“插件缺失 / 未知类型” |
| `src/Core/BuiltInCardSettings.cs` | +1 / −2 | `Truncate` 注释改为当前行为 |
| `src/Core/ConfigStore.cs` | +1 / −2 | 保存注释去掉旧迁移描述 |
| `src/SelfTest.cs` | +4 / −4 | 夹具旧 Kind `text` / `metrics` → `infotext`（+`Preset`） |
| `MirrorpondHUD.csproj` | +1 / −1 | 版本 2.14.8 → 2.14.9 |
| `src/Contracts/MirrorpondHUD.Contracts.csproj` | +1 / −1 | 版本 2.14.8 → 2.14.9 |
| `src/UiKit/MirrorpondHUD.UiKit.csproj` | +1 / −1 | 版本 2.14.8 → 2.14.9 |

文档同步更新：`README.md`（设置示例中英文 + 版本索引）、`docs/version-history.md`（另计；这些未计入上面的源码规模）。

### 实测

- 构建：宿主 / Contracts / UiKit **0 警告 0 错误**；示例插件 0 / 0。
- `--selftest`：**失败项 0**。
- `--smoke 8 --minimized`：exit 0。
- 2.14.8 最终复核的 55/55 PASS 保留；2.14.9 只改默认值 / 注释 / 夹具 / 文档，不改变运行行为。

### 审阅现状与剩余项

最终复核报告（仓库外临时复核报告（未提交））确认：无 P0；`ICardLegacyAlias` / `TryResolveAlias` /
`LegacySettings` / `TypeForwardedTo` / `Settings.Default*Content` 等旧兼容路径在 `src` 已 0 处。
2.14.9 已修 P1-1、P1-2，以及 P2-1（Schema 注释）、P2-2（ConfigStore 注释）、P2-3 的 `Truncate` 部分、
P2-4（占位文案）、P2-6（ALC 注释 / 旧别名日志）、P2-7（InferPreset 注释）、P2-8 的 SelfTest 夹具部分。

**未处理（留待后续）**：

- P2-3 剩余：`ChatSettings.Width` / `AnswerLines` 的“只为旧配置保留”注释（字段在 schema 6 旧文件中仍可能出现）。
- P2-5：`samples/RuntimeCardExample/README.md` 仍把 `ICardLegacyAlias` 列为热重载拒绝条件（该类型 2.14.7 已删）；
  本次只允许改 README / version-history，示例 README 待下次同步。
- P2-8 剩余：SelfTest 中“2.14.1 方案 B：契约 / DTO 必须在独立 Contracts 程序集”的注释仍需改成只断言契约类型在 Contracts。
- P2-9：README 的 `docs/*.md` 链接在 clean 快照中不可达（独立仓库策略，需产品确认是否改完整 URL / 注明）。
- P2-10：`AutoStart.CleanLegacy()` 每次启动清理改名前的注册表 Run 值（无害，可保留为防御）。
- P2-11：审阅包中的 `bin/obj` 产物（`.gitignore` 已忽略，不影响仓库）。
- 复核报告明确未验证：真实旧用户升级回放、未来 Schema（>6）文件级只读、网络 / 媒体端到端、UI 交互、
  `--plugin-dev` 热重载、docs 独立仓库内容。

### 风险

- **契约默认值变化**：`CardSettings.Kind` 默认从 `"metrics"` 改为 `"infotext"`；依赖默认值的第三方代码现在会落到
  `infotext`（而不是显示占位卡），更符合当前契约，但仍属默认行为变化。
- 注释 / 文案 / 测试夹具改动不影响运行行为；旧插件与旧配置兼容性仍按 2.14.4 / 2.14.7 的结论（均不兼容，API=2）。
- 版本三件套（宿主 / Contracts / UiKit）必须同步为 2.14.9。

---

## 49. v2.15.0（功能分支 `feature/runtime-card-loading`，`78d3381`，本次提交）

### 背景

插件开发者要写设置/交互面板时，此前只能自己拼原生 WPF 控件，样式和卡片主题不一致。2.15.0 补齐第一优先的 UiKit 表单控件，并在仓库根目录提供完整的 DLL 卡片插件开发指南。

### 改动

1. `src/UiKit/CardFormControls.cs` 新增 `CardSlider`、`CardToggle`、`CardSelect`、`CardNumberInput`、`CardColorPicker`、`CardSegmentedControl`、`CardFormRow`、`CardSettingsForm`；统一实现 `ICardFormControl.ApplyStyle(StyleSettings, cornerRadius)`。
2. 控件颜色全部走 `ThemeTokens` / `CardPalette`，跟随卡片前景色、强调色和字体；`CardSettingsForm` 支持声明式 `AddSlider` / `AddToggle` / `AddSelect` / `AddNumber` / `AddColor` / `AddSegmented`。
3. 根目录新增 `DLL-CARD-PLUGIN-GUIDE.md`：工程引用 Contracts/UiKit、manifest、文字卡/富卡、设置 Extras、表单控件、主题换肤、宿主服务、热键/拖放、生命周期、热重载、调试与安全边界。
4. `SelfTest` 新增「表单控件」回归（控件实例化、样式套用、默认值/选中状态、表单行数）。
5. 版本号：宿主 / Contracts / UiKit 均 2.15.0；插件 API 仍为 2。

### 文件

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/UiKit/CardFormControls.cs` | +886 | 8 个表单控件与 `ICardFormControl` |
| `src/SelfTest.cs` | +31 / −1 | 表单控件回归 |
| `DLL-CARD-PLUGIN-GUIDE.md` | +445 | 根目录插件开发指南 |
| `MirrorpondHUD.csproj` / Contracts / UiKit | +1/−1 each | 2.14.9 → 2.15.0 |

### 实测

- 宿主 / Contracts / UiKit 构建：**0 警告 0 错误**。
- `--selftest`：失败项 0；新增「表单控件」OK。
- `--smoke 8 --minimized`：exit 0。

### 风险 / 未验证

- 表单控件是新增 UiKit API，插件需引用 UiKit；API 版本仍为 2。
- 表单控件只做了 selftest 级实例化/样式验证，尚未做逐控件截图级视觉验收；`CardSelect` 的弹出层在真实卡片上的键盘/滚轮行为需要后续人工验证。
- 主仓库 docs 保留；审阅副本仍按“无历史、只留 themes”生成。

---

## 50. v2.16.0（`6406d96`，分支 `feature/dll-card-migration`，已合并 main）

> 状态：代码 `6406d96` + 文档 `d1fd414` 已推送到 `origin/main`；未打 tag、未发布 Release。

### 背景

到 2.15.0，6 张内置卡片仍编在宿主程序集里，宿主同时承担「卡片实现」与「插件宿主」两种角色：
除 `CardSettingsModule` 的五个契约外，宿主还要认识信息与文本 / 命令行 / 媒体 / 对话等具体类型，
`CardEditor`、`SettingsWindow`、`Screenshots`、`ConfigStore` 都有按卡片类型的分支，卡片想换实现只能改宿主。
2.16.0 把 6 张内置卡全部迁成独立 DLL 插件，与用户插件走同一条加载路径；宿主只保留加载器 / 注册表 / 契约 /
共享控件，并补一组通用宿主服务契约，让「宿主不认识具体卡片」真正落地。本版**不改插件 API 版本**（仍为 2）。

### 改动

1. **6 张内置卡 DLL 化**：`src/Cards` 里的卡片实现迁到 `src/Plugins/<Name>/`，各自独立 `plugin.csproj` 与
   `manifest.json`，程序集 `MirrorpondHUD.Cards.<Name>.dll`，manifest id `builtin.*`；`CardPluginLoader` 新增
   `IsBundled`（id 以 `builtin.` 开头），内置插件不参与 `--plugin-dev` 热重载替换。
2. **宿主构建 / 发布复制内置插件**：宿主 csproj 用 `ReferenceOutputAssembly="false"` 的 `ProjectReference` 构建
   6 个插件工程，`CopyBundledCardPlugins` 复制到 `<exe>/plugins/cards/builtin.*/`；
   `CopyBundledCardPluginsToPublish` 再复制到 single-file 发布目录。启动时统一走 `CardPluginLoader.LoadAll()`，
   日志「已注册卡片模块 6 个（内置 0，运行时插件 6）」。
3. **新增宿主服务契约**（`src/Contracts/Cards/CardHostServices.cs`）：`ICardShellService`（剪贴板 / 文件图标 /
   拖出 / 打开 / 定位）、`ICardEditorCommit`（设置区块草稿提交）、`ICardScreenshotProvider`（截图前准备）、
   `ICardPresetSource` + `CardPreset`（通用预设下拉）、`ICardRuntimeSettingsMerge`（设置窗保存时合并运行时字段）、
   `ICardSelfTest`（插件自带回归）；宿主实现 `src/Ui/CardShellService.cs`。`ICardHost` 增加
   `bool SaveSettings()` 与 `ICardShellService Shell`。`SecretStore` 迁入 Contracts（DPAPI 插件与宿主共用），
   `Json` / `Log` / `AsyncProcess` 转为 public 供插件使用。
4. **宿主去具体卡片化**：`CardEditor` 改用 `ICardPresetSource` / `ICardEditorCommit`；`SettingsWindow` 用
   `ICardRuntimeSettingsMerge`；`Screenshots` 用 `ICardScreenshotProvider`；`ConfigStore` 删除旧明文 Key 清理；
   `CardPluginLoader` 删除保留 Kind 清单（内置卡也是普通插件）；`CardRegistry` 新增 `ClearExternal()` 供退出时
   静默摘引用；`SelfTest` 重写并遍历 `ICardSelfTest`，新增「插件自检」项。
5. **UiKit 媒体控件**：`MediaView` 迁入 UiKit 并更名 `CardMediaView`（`src/UiKit/Media/CardMediaView.cs`），
   同目录含 `GifAnimator` / `FfmpegPlayer` / `VideoWindow` / `WaveOutPlayer` / `Decoders` / `MediaSettings`
   （命名空间 `MirrorpondHUD.Ui.Controls.Media`）；`MediaCard` 插件改用它。UiKit 工程启用 `UseWindowsForms`
   （动图解码用 `System.Drawing.Bitmap`）。
6. **清理**：删除宿主 `src/Core/BuiltInCardSettings.cs`（315 行，内置卡设置随卡片进插件）；`AsyncProcess` 从
   `src/Metrics/NvidiaSmi.cs` 的内部类抽到 `src/Contracts/Core/AsyncProcess.cs`（public，媒体 / 采样 / 插件共用）；
   `.gitignore` 放行 `src/Plugins/`（忽略插件工程的 bin/obj）。
7. 版本号：宿主 / Contracts / UiKit / 6 个插件工程均为 **2.16.0**；插件 API 仍为 **2**（新增契约成员均为加法，
   旧插件无需改 manifest）。

### 内置插件表

| 目录 | 程序集 | manifest id | entryType | 卡片 |
|---|---|---|---|---|
| `src/Plugins/InfoText` | `MirrorpondHUD.Cards.InfoText.dll` | `builtin.infotext` | `MirrorpondHUD.Cards.InfoTextCard` | 信息与文本（文字卡，4 预设） |
| `src/Plugins/Buttons` | `MirrorpondHUD.Cards.Buttons.dll` | `builtin.buttons` | `MirrorpondHUD.Cards.ButtonsCard` | 按钮演示（富内容） |
| `src/Plugins/Command` | `MirrorpondHUD.Cards.Command.dll` | `builtin.command` | `MirrorpondHUD.Cards.CommandCard` | 命令行（富内容） |
| `src/Plugins/Chat` | `MirrorpondHUD.Cards.Chat.dll` | `builtin.chat` | `MirrorpondHUD.Cards.ChatCard` | AI 对话（富内容） |
| `src/Plugins/Media` | `MirrorpondHUD.Cards.Media.dll` | `builtin.media` | `MirrorpondHUD.Cards.MediaCard` | 媒体（富内容） |
| `src/Plugins/DropStation` | `MirrorpondHUD.Cards.DropStation.dll` | `builtin.dropstation` | `MirrorpondHUD.Cards.DropStationCard` | 文件中转站（富内容） |

### 文件

`git show --shortstat 6406d96`：**60 文件，+1568 / −1557**。主要文件：

| 文件 | 行数 | 说明 |
|---|---|---|
| `src/Plugins/*/`（6 组） | 新增 | 6 个插件工程：卡片实现 / manifest / plugin.csproj / 设置与预设 |
| `src/Contracts/Cards/CardHostServices.cs` | +110 / 新增 | 6 个通用宿主服务契约 |
| `src/Contracts/Core/AsyncProcess.cs` | +149 / 新增 | 公共后台进程工具（从 NvidiaSmi 抽出，public） |
| `src/Contracts/Cards/CardHost.cs` | +9 | `ICardHost.SaveSettings()` 与 `Shell` |
| `src/Contracts/Core/SecretStore.cs` | 0 / 0（rename） | DPAPI 从宿主迁入 Contracts |
| `src/UiKit/Media/*` | 新增 / 迁入 | `CardMediaView` / `MediaSettings` / 播放与解码实现 |
| `src/Ui/CardShellService.cs` | +65 / 新增 | `ICardShellService` 宿主实现 |
| `src/SelfTest.cs` | +225 / −867 | 重写为 1105 行，新增插件自检遍历 |
| `MirrorpondHUD.csproj` | +63 / −1 | 引用 6 插件工程、复制到 plugins/cards、版本 2.16.0 |
| `src/Core/ConfigStore.cs` | +5 / −82 | 删除旧明文 Key 清理与具体卡片类型依赖 |
| `src/Cards/CardPluginLoader.cs` | +13 / −16 | 删除保留 Kind、新增 `IsBundled` / `LoadAll(bool)` |
| `src/Cards/CardRegistry.cs` | +19 / −2 | `ClearExternal()`、空注册表安全回退 |
| `src/Ui/CardEditor.cs` / `SettingsWindow.xaml.cs` / `Screenshots.cs` | 见 diff | 改用通用预设 / 提交 / 截图 / 运行时合并契约 |
| `src/Core/BuiltInCardSettings.cs` | 0 / −315 | 删除（内置卡设置随插件走） |

### 实测

- clean build：宿主 / Contracts / UiKit / 6 个插件工程 **0 警告 0 错误**。
- `--selftest`：退出 0、**失败项 0**；「插件自检」= 6 个模块自检通过 / 0 失败；逻辑自检 / 表单控件 / Key 加密等既有项保持 OK。
- `--smoke 8 --minimized`：exit 0，创建 5 张默认卡（infotext×3 + command + media）。
- `--screenshot-cards` / `--screenshot-settings` / `--screenshot-widgets`：均成功。
- single-file publish：发布目录 6 个插件齐全，发布版 `--selftest` 退出 0。
- 干净环境启动日志：`已注册卡片模块 6 个（内置 0，运行时插件 6）`（用户自装插件会增加运行时插件数）。

### 审阅与未验证

- 未做真实媒体播放（图片 / 动图 / 视频 / ffmpeg 路径）、键鼠交互与设置页逐控件点击的人工验收；
- `--plugin-dev` 热重载只对用户文字卡生效，内置插件不参与（内置富卡改代码需重启）；
- `publish.bat` 已改为恢复时跳过 `builtin.*`（内置插件由构建目标重新生成）；安装包 / 覆盖升级场景仍未验证；
- single-file 发布只验证了「发布目录插件齐全 + 发布版 --selftest」，未做安装包 / 覆盖升级场景。

### 风险

- **插件 API 仍为 2**：新增契约成员都是加法，旧插件无需改 manifest；但插件 ABI 面继续扩大（6 个宿主服务契约 +
  `ICardHost` 新成员），后续改动需按 API 版本策略处理。
- **内置卡也是插件**：内置卡与用户插件同路径加载，某个内置插件加载失败时会显示占位卡；发布必须保证
  `plugins/cards/builtin.*` 随 exe 分发，否则「添加卡片」菜单为空。
- **SecretStore / Json / Log / AsyncProcess 进入 Contracts**：插件可用的公共实现变多，但也扩大了契约程序集职责；
  `ConfigStore` 不再清理旧明文 Key（旧迁移已删除，属有意取舍）。
- `.gitignore` 仅放行 `src/Plugins/`，插件工程 bin/obj 仍被忽略。
- 版本一致性：宿主 / Contracts / UiKit / 6 个插件工程必须同步为 2.16.0。

---

## 51. v2.17.0（`27b8bbd`，分支 `feature/data-core`，已合并 main）

### 背景

2.16.0 把 6 张内置卡迁成 DLL 插件后，插件能拿到的共享控件仍只有表单 / 媒体 / 列表 / 状态行。
监控、行情、日志、任务、文件列表类卡片需要高密度数据展示，如果每个插件都自己拼 `ListView` / `Canvas`，
会出现虚拟化、排序、选中态、主题色、空态各写一套的问题。2.17.0 补齐**第二优先：数据展示控件**的第一批，
全部放在 `MirrorpondHUD.UiKit`，插件只需引用 UiKit。

### 改动

1. **CardTable**：`src/UiKit/CardDataControls.cs`。表头 + 虚拟化行（`ListCollectionView` + 回收式 `ListBox`），
   支持列宽、点击表头升/降序、单选 / 多选、双击 / 回车激活、空态、`ScrollToEnd`；行数据用 `CardTableItem`
   或自定义 `ItemsSource` + 列 `Value` / `SortKey`。
2. **CardBadge / CardTag / CardMetricTile**：同文件，统一走 `CardBadgeTone` 与主题令牌；指标块支持标题、
   主数值 + 单位、趋势、说明、图标。
3. **CardGauge / CardProgressRing**：同文件，`FrameworkElement` 自绘（`DrawingContext`），支持范围、格式、
   标签、单位与主题换色；不依赖宿主。
4. **SelfTest**：新增 `CardDataSelfTest`，覆盖表格排序 / 选中 / 清空 / 空态、徽标 / 标签 / 指标块 /
   仪表 / 圆环的布局与离屏渲染；宿主 `--selftest` 新增「数据控件」一行。
5. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.17.0；插件 API 仍为 2（纯 UiKit 加法）。

### 验证

- `dotnet build MirrorpondHUD.csproj -c Release`：0 警告 0 错误；
- `--selftest`：失败项 0，新增「数据控件: OK（Table 排序 / 选中 / 空态；Badge / Tag / Metric / Gauge / Ring）」；
- 离屏预览：`bin/Release/data-controls-preview.png`（760×520）确认表格、指标块、徽标、仪表、圆环的深色主题观感；
- 6 个内置插件仍从 `plugins/cards` 加载成功。

### 风险 / 未验证

- 表头与纵向滚动条同时出现时，星号列宽会因滚动条占位产生几像素偏差；固定列宽不受影响；
- 表格只做基础文本单元格，没有单元格模板 / 编辑 / 列拖拽；需要时由插件在 `ItemsSource` 上自行扩展；
- 图表 / 树 / 时间线属于 2.18.0，浮层 / 交互属于 2.19.0，本版不包含；
- 未做真实键鼠操作（表头点击 / 多选拖拽）的人工验收，仅有布局与离屏渲染自检。

---

## 52. v2.18.0（`1e1c6ac`，分支 `feature/data-core`，已合并 main）

### 背景

2.17.0 补了表格、指标块、仪表和圆环，但历史趋势、进程树、命令 / 任务时间线仍只能由插件自己画 `Canvas`。
2.18.0 补齐第二优先的第二批：**图表 + 层级 / 时间线**，全部进 UiKit。

### 改动

1. **CardSparkline / CardLineChart / CardBarChart**：`src/UiKit/CardChartControls.cs`。
   `CardSparkline` 画无轴趋势线；`CardLineChart` 支持多序列、网格、Y 轴刻度、X 轴标签、图例和面积；
   `CardBarChart` 支持分组柱状、负值基线、圆角柱。全部用 `FormattedText`（含 DPI）+ 冻结 Pen/Brush，
   空数据 / NaN / Infinity / 极小尺寸安全。
2. **CardTree / CardTimeline**：`src/UiKit/CardTreeTimeline.cs`。CardTree 是主题化 TreeView
   （自绘 ▸/▾、选中 / 悬停背景、空态、顶层虚拟化）；CardTimeline 是虚拟化 ListBox，左侧时间、
   圆点 + 竖线、右侧标题 / 详情，支持语气色和双击 / 回车激活。
3. **SelfTest**：新增 `CardChartSelfTest`，覆盖空数据、NaN、Add/SetValues、AutoScale、树展开/选中、
   时间线 Count/ScrollToEnd 和离屏渲染；宿主 `--selftest` 新增「图表 / 树 / 时间线」一行。
4. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.18.0；插件 API 仍为 2。

### 验证

- `dotnet build MirrorpondHUD.csproj -c Release`：0 警告 0 错误；
- `--selftest`：失败项 0，「图表 / 树 / 时间线: OK（Sparkline / Line / Bar / Tree / Timeline 离屏渲染）」；
- 离屏预览：`bin/Release/charts-preview.png`（780×680）确认深色主题下的折线、柱状、树、时间线观感；
- 6 个内置插件仍从 `plugins/cards` 加载成功。

### 风险 / 未验证

- 没有独立“成功色”令牌：`CardTimelineTone.Success` 复用 Accent，Warning 用前景色；
- `CardTree` 只保证顶层虚拟化，深层节点仍用默认面板；超大深层树性能未验证；
- 直接修改 live `Series` / `Values` List 不自动重绘，需要 setter / `SetValues` / `Add` / `ApplyStyle`；
- 图例超长截断不换行；X 轴标签按宽度抽稀，不保证每个点都有标签；
- 图表 / 树 / 时间线只做离屏渲染，未做真实鼠标展开 / 滚动 / 双击的人工验收。

---

## 53. v2.19.0（`d21773c`，分支 `feature/data-core`，已合并 main）

### 背景

数据展示控件解决了“卡片能读”，但确认删除、重命名、详情浮层、右键菜单、保存成功 / 失败反馈仍没有统一控件。
2.19.0 补齐**第四优先：浮层与交互**，让 DLL 卡片在 `ICardActivation` + `NeedsMouseInput` 之上成为可操作的小应用。

### 改动

1. **CardModal / CardDialog**：`src/UiKit/CardOverlayControls.cs`。卡片内遮罩 + 居中主题面板；
   `Show(host)` / `Close()` / `IsOpen` / `CloseOnBackdropClick` / `Closed`；CardDialog 支持
   Ok / OkCancel / YesNo、`Task<bool> ShowAsync(host)`、Enter 确认 / Esc 取消、重复 Show 不叠加。
2. **CardPopover / CardTooltip**：主题化 `Popup`，锚定目标显示；Tooltip 支持延时、Attach/Detach、
   目标 Unloaded 自动解绑；目标未进入可视树时安全降级，不因 PointToScreen 抛异常。
3. **CardContextMenu**：自绘 `MenuItem` 模板（透明底、悬停强调淡底、危险色、快捷键右对齐、分组标题），
   菜单底板也是卡片底色，不使用系统白底。
4. **CardToast**：主题化通知条，Tone / 时长 / 可行动作 / 自动淡出 / 手动 Dismiss / 多实例堆叠；
   ZIndex 高于 CardModal，避免被模态遮罩压暗（集成预览时发现并修复）。
5. **SelfTest**：新增 `CardOverlaySelfTest`（STA/UI 线程，Popup/ContextMenu 必须关闭，所有定时器在
   Dismiss / Detach / 关闭时清理）；宿主 `--selftest` 新增「浮层 / 交互控件」一行。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.19.0；插件 API 仍为 2（UiKit 加法）。

### 验证

- `dotnet build MirrorpondHUD.csproj -c Release`：0 警告 0 错误；
- `--selftest`：失败项 0，「浮层 / 交互控件: OK（Modal / Dialog / Popover / Tooltip / ContextMenu / Toast）」；
- 离屏预览：`bin/Release/overlays-preview.png`（760×520）确认 Dialog 与 Toast 的深色观感；
- 6 个内置插件仍从 `plugins/cards` 加载成功。

### 风险 / 未验证

- Popover 只有打开淡入，`Close()` 立即关闭（为保证 HWND / 动画清理确定性，没有淡出动画）；
- CardContextMenu 没有滚动条，超长菜单不会滚动；当前 API 面向少量条目；
- Toast 底部居中依赖 Panel 的 Alignment 语义，Canvas 宿主需要套一层 Grid；
- Toast 的 Action 点击只执行回调、不自动 Dismiss；自动消失才有淡出；
- 未做真实鼠标点击 / 键盘焦点 / 多浮层层级的人工验收，只有离屏预览与自检；
- 2.19.0 仍没有独立成功色令牌，Toast Success / Warning 使用内定颜色。

---

## 54. v2.20.0（`d8f36ab`，分支 `feature/no-hot-reload`，已合并 main）

### 背景

热插拔 / 热重载从 2.14.0 起只是 dev-only 的文字卡工具，但它让宿主同时维护“启动生命周期”和“运行期替换生命周期”：
`PluginDevReloader`、`--plugin-dev`、目录监听、`CardRegistry.ReplaceExternal`、`OverlayController.ReloadPluginCards`、
设置窗强制关闭与编辑器引用释放，都是为这条路径服务的。项目决定不再使用热插拔，统一为“替换插件目录 + 重启宿主”，
并重写根目录 DLL 卡片指南，让开发者 / agent 不读宿主源码也能完成插件。

### 改动

1. **删除热重载实现**：移除 `src/Ui/PluginDevReloader.cs`；`App` 删除 `_pluginDev` / `--plugin-dev` 启动分支与退出清理；
   `OverlayController.ReloadPluginCards`、`SettingsWindow.ReleaseCardEditorsForPluginReload` 改为普通窗口关闭清理；
   `CardRegistry.ReplaceExternal` 删除。
2. **加载器收敛**：`CardPluginLoader` 删除 `WatchRoots` / `IsBundled` / `LoadAll(bool includeBundled)`，
   只保留启动扫描；影子复制、manifest / Kind / id / apiVersion 校验、占位卡、加载报告不变；注释改为“重启生效”。
3. **契约注释**：`ICardModuleLifetime.OnPluginUnloading` 明确只在宿主退出卸载 ALC 前调用；
   插件更新 / 删除不再依赖运行期卸载。
4. **根指南重写**：`DLL-CARD-PLUGIN-GUIDE.md` 从 675 行扩到 1150+ 行，新增外部 DLL 引用、完整 csproj / manifest、
   完整契约签名速查、`CardSettings.Extras` 规则、UiKit 全控件索引、复制即用最小工程；删除全部热重载章节。
5. **文档清理**：删除 `docs/runtime-card-hot-reload.md`；README / 运行时扩展文档 / 示例 README 统一为“重启生效”；
   删除 `--plugin-dev`、`IsBundled`、`LoadAll(bool)`、`ReplaceExternal` 的现行说明；示例 README 更新到 2.20.0。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.20.0；插件 API 仍为 2。

### 验证

- `dotnet build MirrorpondHUD.csproj -c Release`：0 警告 0 错误；
- `--selftest`：失败项 0（数据控件 / 图表 / 时间线 / 浮层 / 插件自检全 OK）；
- 6 个内置插件仍从 `plugins/cards` 加载成功；
- 代码中不再有 `PluginDevReloader` / `--plugin-dev` / `ReplaceExternal` / `IsBundled` / `LoadAll(bool)` 引用；
- 文档不再链接已删除的热重载文件；按根指南的“复制即用”模板在仓库外新建 `MyCard` 工程（只引用发布目录的
  `MirrorpondHUD.Contracts.dll`），`dotnet build` 0 警告 0 错误，安装到 `plugins/cards/com.example.my-card` 后
  重启宿主，日志确认「已加载卡片插件 我的卡片 1.0.0（Kind=my-card…）」且插件数 6→7。

### 风险 / 未验证

- 更新 / 安装 / 删除插件都要重启；没有开发期热重载，迭代反馈变慢（这是产品选择）；
- 删除热重载后，插件开发必须反复 build + 覆盖 + 启动宿主；根指南已给出完整命令，但未做外部开发者的真实跟做验收；
- 历史版本记录仍保留 2.14.0–2.19.0 的热重载历史描述（作为发布历史），但当前代码与指南不再提供该能力；
- 根指南中的外部 `HintPath` 示例需要开发者按自己的宿主目录替换，未提供 NuGet / SDK 包。

---

## 55. v2.21.0（`0d687e9`，分支 `feature/lucide-icons`，已合并 main）

### 背景

开发指南已有控件目录，但没有逐个控件的属性 / 事件 / 行为边界；同时卡片的图标只有 ReiconFont（主要面向键帽和
设置页的少量界面图标），插件作者缺少一套覆盖完整的开源图标字体。2.21.0 引入 Lucide，并把控件章节扩成可按图索骥的
详细说明。

### 改动

1. **Lucide 字体**：`assets/icons/Lucide.ttf`（`lucide-static` 1.66.0，ISC，977 KB）；
   `assets/icons/LICENSE.txt`、`assets/icons/README.md`、根目录 `THIRD-PARTY-NOTICES.md`；宿主 csproj 作为 WPF Resource 嵌入。
2. **码位表**：`src/Contracts/Core/LucideIcons.cs`（6929 行），由 `lucide.css` 生成 2292 个名字 / 常量；
   提供 `FamilyName` / `FontFamily`、常用常量、`Names`、`Get("cpu")`、`TryGet(...)`；支持 `icon-` 前缀。
3. **CardIcon**：`src/UiKit/CardIcon.cs`，固定 Lucide 字体族，`Size` / `Icon` / `ApplyStyle`；直接放进任意卡片内容。
4. **自检**：`CardIconSelfTest` 检查码位一致性、`icon-` 前缀、未知图标空串、真实离屏渲染（有像素才通过）；
   宿主 `--selftest` 新增「图标字体」一行。
5. **文档**：根指南新增 §6.6 控件详解（基础 / 表单 / 媒体 / 数据 / 图表 / 树 / 时间线 / 浮层，每个列属性、
   事件、行为边界和示例）与 §6.6.7 Lucide 用法；控件索引补 `CardIcon`；README / THIRD-PARTY-NOTICES 同步。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.21.0；插件 API 仍为 2。

### 验证

- 干净构建 0 警告 0 错误；
- `--selftest` 失败项 0，「图标字体: OK（Lucide 码位 / 查询 / CardIcon 渲染）」；
- 760×300 离屏预览渲染 24 个 Lucide 图标（CPU / 网络 / 终端 / 图表 / 告警等）正常，样张存入 `docs/lucide-icons.png`；
- 6 个内置插件仍从 `plugins/cards` 加载成功；根指南“复制即用”模板此前已在仓库外独立工程验证。

### 风险 / 未验证

- `LucideIcons.cs` 体积较大（2292 常量 + 字典），会增加 Contracts 程序集体积；若后续只需要少量图标可改为生成子集；
- 字体 977 KB 随 exe 分发；许可证已保留，但未做字体子集化 / woff2 压缩；
- 码位由 `lucide.css` 生成，升级 Lucide 版本必须同时替换 TTF 与重新生成常量，否则会出现错字 / 方框；
- 图标只做离屏渲染验证，未逐图标做像素级 / 高 DPI 人工验收；树 / 表格等控件仍依赖文档与自检，未逐项手工操作。

---

## 56. v2.22.0（`73837aa`…`2907be0`，分支 `fix/code-review-p0-p1`，已合并 main）

### 背景

2026-11-02 的代码审阅报告指出全仓存在大量「失败被吞掉 / 静默降级」的路径：配置保存失败、托盘图标添加失败、启动初始化失败、
插件卸载无验证、主题 9 位色与 7 位色混用、ffmpeg 回退是假实现、桌面取图死源每帧空转、指标采样失败无痕、
JSON 绑定错误静默置空等。2.22.0 按「失败必须可见」铁律完成 P0 全量与 P1 重点项（含审阅第 6 节「日志中断 / 终端」），
并把由此确立的工程约束沉淀为根目录 `AGENTS.md`。

### 改动

1. **P0-1 / P0-2（失败必达 UI）**：`TrayIcon.AddFailed` 区分「用户关闭托盘」与「图标添加失败」，后者才弹设置窗兜底；
   `ConfigStore.LastSaveError` + `OverlayController.ApplySettings` / `SettingsWindow._onApply` 改为返回 `bool`，
   保存失败原样显示在设置窗状态行，截图模式 stub 同步；`HigherSchema` 只读拒绝保存同样可见。
2. **P1-1（启动与异常）**：插件加载 / 四种截图模式 / selftest / 配置读取整体进 try，失败 `Log.Error` + 可见提示 + `Shutdown(1)`；
   UI 线程异常改为白名单（InvalidOperation / COM / Win32 / ObjectDisposed，含内部异常链，5 次封顶），白名单外按
   「不可信状态」记录 + 提示 + 退出；`OnExit` 记退出码并接回插件弱引用回收验证（幂等）；加载日志带 manifest `author`。
3. **P1-3（主题）**：`foreground` / `background` 严格 7 位 `#RRGGBB`，9 位写法直接报错并提示改走 `backgroundOpacity`；
   `accent` / `danger` / 软色仍允许 9 位 `#AARRGGBB`；前景 / 背景回落默认值时记 Warn；自检补 7 项颜色断言，
   `docs/theme-system.md` 校验描述同步。
4. **P1-4（AI 对话）**：请求成功 / 用户取消 / 超时 / 失败四类结果分级日志（模式、模型、主机、耗时）；
   `_cancelRequested` 区分用户取消（Info）与超时（Warn）；删除无消费者的 `ChatSettings.Width` / `AnswerLines`。
5. **P1-5（中转站 / 命令行）**：复制队列与卡片各失败路径落日志；不可逆删除失败按文件汇总 Warn；
   移动模式删源失败 Warn；`Dispose` 改走队列释放（P2-10 已修）；命令输出读取超时 / 异常留痕，
   执行结果分级并附脱敏 stderr；删除 9 个零引用 `*ForTest` 成员。
6. **P1-6（媒体）**：`-readrate` 不兼容改真回退（`_useRe` 黏住、固定 1× 保音画同步，`SetSpeed` 拒改）；
   新增 `AudioUnavailable` 事件，状态行如实标注「音频不可用（原因）」；WaveOut 错误码翻译为可读名并写入
   `LastErrorName`；删除零调用的同步 `Probe` 死 API；视频窗日志顺序修正为先打开成功再记录。
7. **P1-7（桌面取图）**：`DesktopFrameSource.IsDead` + `EnterDead` 一次性带 HRESULT 的 Warn（staging / Acquire / Map / 预热黑帧四路）；
   `GlassFeed` 只在真读到帧时刷新闲置计时，死源立即释放并按 30s → 60s → 2min 封顶退避重建；
   GDI `GetDC` / `BitBlt` 失败经 `LogThrottle` 留痕（`SetLastError` 取错误码）。
8. **P1-9（日志基础设施）**：`Log` 重写（Debug 级别、指数冷却、降级回退文件、轮转）；
   新增 `src/Contracts/Core/LogThrottle.cs`（状态转移 + 最小间隔，失败与恢复各记一条）。
9. **审阅 6 / 6-9（采样与 JSON）**：nvidia-smi 未启动 / 非零退出 / 解析失败、PDH 采集失败全部接 `LogThrottle`；
   `Json.Bind` 的 List 类型不符与未消化组合留 Warn，不再静默置空。
10. **文档**：新增 `AGENTS.md`（多程序集边界、失败可见铁律、设置树引用纪律、代次计数 / 有界 Join、自检与提交纪律、
    已评审推迟的历史包袱）；`docs/theme-system.md`、README 版本区间同步。
11. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.22.0；插件 API 仍为 2，契约无破坏性变更。

### 验证

- 干净构建 0 警告 0 错误；
- `--selftest` 失败项 0（退出码 0），日志确认 6 个插件模块弱引用回收、`App 退出 code=0`；
- 12 个提交按 P-编号拆分（Contracts 先行），每个中间提交保持可编译。

### 风险 / 未验证

- 2.22.0 当时推迟的结构性项里，StationView / OverlayController / SettingsWindow 拆分与 `StationState.FormatVersion`
  已在 2.23.0 完成；仍推迟：`GlassRuntimeState` 单一数据源、Acrylic / Glass 双套模糊字段合并、Dwm→DesktopFeed 更名、
  回收站删除（本批次以加强日志替代）、Chat 模式别名（`polling` / `poll` / `continuous`，有意保留）；
- `-re` 回退、桌面复制退避、DPAPI Key 往返只在自检与日志层验证，未做长时间真机压测 / 断驱动 / 断网演练；
- 本批次未逐模式重跑 `--screenshot-*` 无头截图（UI 改动以状态行文案与日志为主，渲染分支未动）。

---

## 57. v2.23.0（本轮 6 个提交，分支 `feature/lucide-icons`，未合并 main）

### 背景

2026-11-02 的代码审阅报告在 v2.22.0 里完成了 P0 与大部分 P1，并把第二批的结构性项写成「按需」。
本轮继续处理剩余收尾项，并按用户选择完成第三批结构性拆分：把 4.5 万行项目里最长的几个类
（`StationView` / `OverlayController` / `SettingsWindow` / `SelfTest.RunUnitChecks`）拆成职责文件，
同时补上 P1-8 死契约文档、§5.2 命名失真与只写字段、§7.2 / §7.3 剩余日志缺口，以及全仓风格收尾。

### 改动

1. **P1-8（契约）**：`ICardHostAware` / `ICardModuleLifetime` 保留为 apiVersion 2 的稳定扩展点，
   在 Contracts 注释与 `DLL-CARD-PLUGIN-GUIDE.md` 里明确「内置卡不实现、第三方插件可用」，
   并修掉指南里「模块字段保存 host」与契约自相矛盾的示例；卸载探针仍由 `App.OnExit` 调用（2.22.0 已接回）。
2. **§5.2（命名 / 只写字段 / 文档）**：`SettingsMigration` 更名 `SettingsLoader`（只读取 + 版本校验，不再迁移）；
   `StationState.FormatVersion` 变成真实契约（高于当前版本拒绝加载、三重写闸保证不覆盖原文件、状态行可见只读提示）；
   修正版本记录里 `d6e1af3` → 实际合并的 `0d687e9`，并把仓库文件数从过时的 117 更新为 195。
   `GlassRuntimeState` 单一数据源、Acrylic / Glass 双套模糊字段合并、Dwm→DesktopFeed 更名在本轮按 AGENTS §10 推迟，2.24.0 已完成。
3. **§7.2 / §7.3（日志）**：`ProcessIntegrity` 失败保留 Win32 错误码与可读原因；ffmpeg 失败日志补实际 argv 与退出码；
   `MIRRORPOND_GLASS_TRACE` 统一写主日志，移除临时 trace 文件的第二套输出；
   `Json.Bind` 无法创建目标类型时不再静默返回 null；`ThemeFile` 导入 / 导出所有失败路径补 Warn；
   120ms 渲染循环的卡片失败改 `LogThrottle`（每卡状态转移 + 30s 最小间隔）。
4. **审阅第三批 11（StationView）**：拆出 `StationStore`（items.json 纯逻辑 / P1-6 合并 / FormatVersion）、
   `StationCopyController`（复制 / 移动队列 / 晚到结果）、`StationFileActions`、`StationSelection`、`StationRow`；
   `DropStationCard.cs` 从 1877 行降到 357 行，`StationView.cs` 686 行。
5. **审阅第三批 12（OverlayController / 玻璃）**：`OverlayController` 从 1169 行降到 825 行，拆出
   `SettingsApplier` / `RenderScheduler`；经核实玻璃代码实际在 `OverlayWindow.xaml.cs`，把底板 / 取图 / 定时器 / 降级
   整体下沉到 `GlassRuntime`（窗口只留访问器与薄委托），窗口 878 → 666 行；未新建 `GlassRuntimeState` 模型。
6. **审阅第三批 13（SettingsWindow）**：1921 行 / 88 方法拆成 10 个文件（9 个 partial + `SettingsDeviceCatalog`），
   每个 <350 行；设备枚举从 UI 线程逻辑里下沉，失败按可见日志处理。
7. **审阅第三批 14（存储 / 启动模式）**：`ConfigStore` 与 `CardStateStore` 共用 `AtomicFile`（临时文件 → Replace →
   失败回退 Copy+Move，备份失败中止、原文件不被破坏）；`App.OnStartup` 的截图 / 自检 / 冒烟分支抽 `CommandLineMode`，
   启动 try、退出码、执行顺序不变。
8. **审阅第三批 15（SelfTest）**：`RunUnitChecks` 从 880 行降到 35 行，按领域拆成 25 个 <60 行方法与 8 个内部
   Check 助手；失败计数仍保持「任一领域失败 +1」的原语义；UiKit 四份自检助手经核对只是相似、不合并。
9. **风格**：去掉 `Native.cs` 的文件 BOM；新增文件统一 UTF-8 无 BOM / CRLF / 4 空格 / 中文注释；保留所有
   P0/P1/P2 编号注释。未引入 `.editorconfig` / `TreatWarningsAsErrors`（报告长期项，另立批次）。
10. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.23.0；插件 API 仍为 2，契约无破坏性变更。

### 验证

- 干净构建 0 警告 0 错误；
- `--selftest` 连续两次退出码 0、失败项 0（日志确认采样 / 主题 / 配置修复 / 插件自检全通过）；
- 四种 `--screenshot*` 与 `--smoke 3` 全部退出码 0，无 ERROR / WARN；生成设置 / 卡片 / 控件 / 叠层 PNG 正常；
- 6 个内置插件仍从 `plugins/cards` 加载，退出时弱引用回收日志正常。

### 风险 / 未验证

- 结构性拆分以「行为不变」为目标，逐方法对照 HEAD；但 SettingsWindow 五页、玻璃拖动补帧、中转站复制 / 取消
  只做了截图、smoke 与自检，未做长时间人工点击 / 断网 / 断驱动演练；
- `--smoke 3` 只覆盖启动与短时运行，未做长稳 / 多显示器 / 高 DPI / RDP 重连；
- 采样自检在并行构建负载下曾出现一次 15 秒内无首帧的瞬态，空闲重跑连续通过；已保留 15 秒上限，未改采样实现；
- 报告第三批 15 的「示例插件 / 控件画廊」未做（本轮选项只要求四个结构性拆分）；
- `GlassRuntimeState` 单源、双套模糊字段、Dwm 命名、回收站删除、Chat 历史别名仍按既有决定保留。

---

## 58. v2.24.0（本轮 4 个提交，分支 `feature/lucide-icons`，未合并 main）

### 背景

2.23.0 完成了审阅第三批的结构性拆分，但按 AGENTS.md §10 仍保留了四项「已评审决定推迟」的事项：
`GlassRuntimeState` 单一数据源、Acrylic / Glass 双套模糊参数、`Dwm` 命名、Chat 历史别名。
本轮按用户要求把它们全部落地，并补上中转站回收站删除、UiKit 控件画廊示例插件，以及全仓注释 / 文档里
对仓库外文件的引用清理。

### 改动

1. **Schema 7**：`Settings.CurrentSchemaVersion = 7`；删除 `AcrylicBlur` / `AcrylicFps` / `GlassBlur` / `GlassFps`，
   合并为 `BlurRadius`（0–60，默认 18）/ `BlurFps`（2–30，默认 10），兼容与桌面取样共用；
   `SettingsLoader` 增加唯一的 v6→v7 一次性迁移：按旧 `GlassMode` 选对应那组参数、旧 `Dwm` 等值归一 `DesktopFeed`、
   `Cards[].Extras.chat.Mode` 的 `continuous` / `poll` / `polling` 改写 `Context`；迁移后重新序列化再反序列化，
   `needsSave=true`、旧键删除；v<6 仍按损坏、v>7 仍只读。
2. **GlassRuntimeState**：新增 `src/Ui/GlassRuntimeState.cs`（Kind / Reason / LastError / 可用性 + `Describe()`）；
   `GlassRuntime` 独占当前状态，`SetState` 是唯一状态与日志出口（只在实现 / 原因变化时记一条，降级 Warn、恢复 Info），
   取代原先「`GlassPolicy.Resolve` 算一次、OverlayWindow 拖动再算一次、设置窗只看下拉框」的三份实现。
3. **DesktopFeed**：`GlassMode` 的 `Dwm` 更名 `DesktopFeed`，`GlassPolicy.Resolve`、设置窗下拉框、`GlassFeed` 配置、
   拖动补帧全部走同一模式名；`OverlayWindow` 拖动补帧改读 `GlassRuntime.State.Kind`，不再本地重算。
4. **设置窗玻璃 UI**：删除 `AcrylicBlur` / `AcrylicFps` 两行，只保留一套 `GlassBlur` / `GlassFps` 控件并绑定
   `BlurRadius` / `BlurFps`；System 隐藏可调项，Compat / DesktopFeed 显示，`GlassSource` 仅 DesktopFeed 显示；
   末尾追加运行期「当前实际：…」，降级时用户能看出自己选的实现没生效。
5. **Chat 别名**：`ChatSettings.NormalizeMode` 只接受 `context`（大小写不敏感）→ `Context`，其余→ `Single`；
   `continuous` / `poll` / `polling` 只在 v6→v7 迁移里改写，运行期不再兼容。
6. **回收站删除**：新增 `RecycleBin`（`SHFileOperation` + `FOF_ALLOWUNDO` 等四 flag，`fFlags` 用 ushort、
   `pFrom` 用双 NUL 的 IntPtr，x64/ARM64 布局正确）；中转站右键「移到回收站」、确认框与状态行同步；
   失败只报返回码并保留条目，绝不回退 `File.Delete` / `Directory.Delete`。
7. **UiKit 控件画廊**：新增 `samples/UiKitGallery`（独立类库 + manifest，apiVersion 2，不并入宿主），
   实际实例化 27 个 UiKit 控件类 / 28 个实例；颜色字号走主题令牌，交互留本地状态；README 给出构建与安装步骤。
8. **外部引用清理**：移除注释 / 文档里的临时目录产物、仓库外测试脚本、原型绝对路径与外部审阅报告文件名，
   改写为「仓库外临时产物（未提交）」；两张旧模式截图按 DesktopFeed 更名；示例 / 资源 README 的
   失效相对链接修正；AGENTS §10 与 README 的 Schema / 术语 / 回收站说明同步。
9. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.24.0；插件 API 仍为 2，契约无破坏性变更。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；现有 Schema 6 配置实际完成 v6→v7 迁移，日志确认旧键删除、DesktopFeed 与
  BlurRadius / BlurFps 写入；SelfTest 的 v6 桌面 / 兼容双夹具、Chat 别名迁移断言通过；
- 三种玻璃实现用 `--smoke 3 --smoke-visible` 实测：System→「系统亚克力」、DesktopFeed→「桌面取样」并走 DXGI、
  Compat→「兼容取样」8 帧/24px；`GlassRuntimeState` 日志与实际实现一致；
- 四种 `--screenshot*` 与 `--smoke 3` 全部退出码 0；设置窗在 DesktopFeed 配置下正常打开；
- `samples/UiKitGallery` 单独 `dotnet build -c Release`：**0 警告 0 错误**，27 个控件类全部显式实例化。

### 风险 / 未验证

- `SHFileOperation` 的 `pFrom` 受 `MAX_PATH` 限制，超长路径会以非 0 返回码失败并留在列表（后续需 `IFileOperation`）；
  按设计失败不回退永久删除；
- 回收站不可用（网络盘 / 策略禁用）时行为取决于 Windows Shell，代码保证只报错、不自行永久删除；
- 画廊只做独立构建验证，未安装到宿主 `plugins/cards` 实跑；`CardIcon` 的 Lucide pack URI 仅按指南验证可编译；
- 玻璃三模式只做短时 smoke / 截图验证，未做多显示器、高 DPI、RDP 重连、长时间拖动压测；
- v6→v7 只覆盖 Schema 6；更旧 Schema 仍按损坏备份，这是 2.14.7 起既有策略；
- DWM 仍出现在「系统亚克力 / 合成器」语境（`WCA_ACCENT_POLICY`、`DwmFlush` 等），这是 API 名称，不是模式名。

---

## 59. v2.25.0（本轮 2 个提交，分支 `feature/lucide-icons`，未合并 main）

### 背景

2.24.0 后卡片仍只有「瞬移」：拖动时只动被拖的那张，松手后整叠跳位；呼出 / 消失直接切换；
自动对齐只在松手后的重排里瞬跳。本轮按 A 方案（克制专业）补齐拖动跟随、呼出 / 消失、补位与
自动对齐翻边动画，并保证截图 / 自检仍能稳定出图。

### 改动

1. **拖动跟随**：`OverlayWindow` 新增 `DragStarted` / `Dragging` 事件；`SettingsApplier.BeginCardDrag`
   取消所有补位动画，`OnCardDragging` 把其余已显示窗口按总位移增量平移；锚点在松手前不动，
   松手后 `OnCardMoved` 才落盘并动画重排。
2. **呼出 / 消失**：160ms。窗口从目标位下方 8px 滑回（呼出）或向下方滑出（消失），同时
   `OverlaySurface.Opacity` 0 ↔ 1；消失等淡出完成才 `Hide`，期间再呼出会作废旧隐藏回调。
   8px 用窗口位置动画而不是内容 transform —— 窗口尺寸等于卡片尺寸，平移内容会被裁掉。
3. **补位**：`CardLayoutCoordinator.LayoutAnimated()` 用每窗口 180ms 三次 ease-out；
   Show/Hide 后其余卡片补位；数据驱动的高度变化 / 启动 / 设置重建保持瞬切。
4. **自动对齐翻边**：Auto 模式仍在松手后由 `ResolveAlign` 按锚点 + 整叠中心判断屏幕左右半边，
   翻边随 180ms 补位动画完成，不再瞬跳。
5. **中断与截图**：每个窗口同一时刻只有一条位置动画，新目标从当前值接上；内容淡入淡出用版本号
   作废旧回调；`CardMotion.Enabled=false` 作用于截图 / `--selftest`，避免抓到中间帧。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.25.0；插件 API 仍为 2。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；
- 四种 `--screenshot*` 全部退出码 0（截图模式关闭动效，出图稳定）；
- `--smoke 3 --smoke-visible` 多次退出码 0，无动画相关异常；退出时既有的插件弱引用 WARN
  在 2.24 基线用同一份 settings 也能复现（3/6），与本次动效无关；
- 代码路径覆盖：拖动增量跟随、松手 `LayoutAnimated`、呼出/消失的 `ShowCard/HideCard(true)`、
  `CardMotion.Enabled=false` 的截图路径；未做人工拖拽逐帧录屏。

### 风险 / 未验证

- 逐帧移动窗口会触发 `LocationChanged → GlassRuntime.UpdateBackdrop`；180ms 短动画下可用，
  但兼容取样（PrintWindow）仍是最重路径，未做逐帧预算 / stagger / 主题化参数；
- 自动对齐翻边只在松手时发生（A 方案选择），不是在拖动中实时翻；
- 交互卡片（AI 对话 / 命令行）未单独做动画回归，理论路径与普通卡相同；
- 未做多显示器 / 高 DPI / RDP / 长时拖动压测。

---

## 60. v2.26.0（本轮 2 个提交，分支 `feature/lucide-icons`，未合并 main）

### 背景

2.25.0 虽然给普通卡片加了呼出 / 消失 / 补位动画，但命令卡走的是 `CommandModeController` 里的
无动画 `ShowCard/HideCard` 重载，用户按 F9 呼出时仍然是瞬切；同时窗口刚 `Show()` 触发的
`SizeChanged → Schedule → Layout()` 会用 `ApplyPosition(false)` 把位置动画直接吸到目标位，
160ms 滑入可能被截成 1 帧。图标侧则长期是 Reicon 与 Lucide 混用：Lucide 已用于 `CardIcon`，
但设置页页签 / 按钮、模块图标、媒体播放状态和硬件占位符仍走 Reicon 图标码位。

本轮把非常驻卡（命令卡、媒体卡）统一到同一条动画路径，修掉布局调度打断动画的问题；
同时把可替换的 Reicon 图标全部换成 Lucide，只把键帽 PUA 字形留给 Reicon。

### 改动

1. **命令卡动画**：`ICommandModeHost.ShowCard/HideCard` 增加 `animate` 参数；
   `CommandModeController.Enter/Exit` 传 `true`，命令卡与媒体卡共用 160ms 淡入淡出 + 8px 滑动，
   出现时下方卡片 180ms 让位、收起后 180ms 补位。键盘焦点 / 面板初始化顺序保持不变。
2. **布局调度不打断动画**：`OverlayWindow` 新增 `IsPositionMotionActive`；`ApplyPosition(false)`
   在本窗口已有位置动画且可见时改走动画路径，从当前位置续接新目标。这样窗口刚 `Show()` 的
   `SizeChanged` 重排不会再让呼出滑入瞬移，补位中的其他卡片也不会被直接吸到终点。
3. **图标换 Lucide**：`Icons` 的所有码位改为 `LucideIcons` 常量（CPU / GPU / RAM / ROM / 网络 /
   USB / 音频 / 软件 / 界面），并登记 `IsIconChar`；`TextCanvas` 图标 run 改用
   `LucideIcons.FontFamily`，键帽仍用 Reicon；设置页 `Theme.xaml` / `SettingsWindow.xaml` 改用
   `LucideFont`，添加卡片菜单、卡片模块 / 预设图标、媒体播放状态同步；硬件占位符
   `{cpu_icon}` 等现在输出 Lucide 字形。
4. **自检**：`CardIconSelfTest` 增加图标字符登记、键帽码位不误判、图标不落进 U+E000–U+E056
   的断言，防止以后重新按整段 PUA 区间判断。
5. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.26.0；插件 API 仍为 2，
   契约无破坏性变更，Schema 仍为 7。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；
- `--screenshot-settings` / `--screenshot-cards` / `--screenshot` 退出码 0，设置页页签、
  添加 / 搜索 / 移动 / 删除按钮、卡片模块图标、硬件占位符均显示 Lucide 字形；
- 用日志里的热键宿主窗口直接投递 `WM_HOTKEY`，逐帧读取各卡片窗口 `GetWindowRect`：
  命令卡呼出 `top 365 → 357`（8px），下方卡片 `357 → 467`、`467 → 577`；
  收起命令卡 `357 → 349`，下方卡片反向回到 `467 → 357`、`577 → 467`，
  轨迹为多帧渐变而不是单帧跳变；
- `--smoke 3 --smoke-visible` 退出码 0；退出时既有的插件弱引用 WARN 仍是基线行为。

### 风险 / 未验证

- `CopyFromScreen` 抓不到 WPF 分层窗口，动画验收改用窗口位置轨迹；内容透明度动画只验证了
  代码路径和最终可见性，没有逐帧抓 alpha；
- 旧配置里如果用户把 Reicon 图标码位直接粘进内容模板（而不是用 `{cpu_icon}` 占位符），
  升级后会按普通 PUA 字符处理，可能显示方框；默认内容和占位符不受影响；
- 命令卡是交互卡，呼出 160ms 内窗口在移动且仍可命中；收起路径已禁用内容命中测试；
- 未做多显示器 / 高 DPI / RDP / 长时拖动压测，也未做逐帧 CPU 预算。

---

## 61. v2.27.0（本轮按审阅复核顺序修复 + 性能采样，分支 `feature/lucide-icons`，未合并 main）

### 背景

2.26.0 的审阅复核确认了数据安全、玻璃边界、ffmpeg 热更新、保存链路与若干交互竞态；
本轮按“数据安全 → 可见失败 → 交互正确性 → 低风险卫生 → 性能采样”的顺序落地，
并为 TextCanvas / GlassFeed 优化先建立可复跑的性能基线。

### 改动

1. **B-1 中转站路径越界**：`StationFiles.IsRootPath` 拒绝盘符根 / UNC 共享根；
   `UniqueTarget` 拒绝绝对路径、非法文件名与越出接收目录的目标；
   `BuildFilePlan` / `BuildDirectoryPlan` / `CleanupPartial` / Move 删源都加了目录内断言；
   `StationSettings.Normalize` 把接收目录规范成绝对路径。
2. **B-7 中转站列表只读**：`ReadState` 区分“文件不存在”与“读失败”，读失败进入只读并显示原因；
   之后的写盘（含晚到完成项）一律不覆盖 `items.json`。
3. **L-1 主题名丢失**：`_readingUi` 守卫，`ReadUi` 期间 `ClearThemeName` 直接返回；
   保存不再把刚套用的 `Style.ThemeName` 清空。
4. **L-9 ConfigStore I/O 三态**：`TryReadSettings` 把 I/O 失败与内容解析失败分开；
   I/O 失败按只读默认设置启动，不备份、不写盘，避免瞬时占用被当成损坏后覆盖有效配置。
5. **L-7 / L-8 保存一致性**：`SaveClick` 捕获 `_onApply` 异常并显示失败；
   `SettingsApplier.Apply` 在 `SyncCards` 失败时恢复旧设置并重建卡片视图；
   运行时字段合并补上 `Behavior.AutoStart`，设置窗保存不再回滚托盘开关。
6. **B-2 复制任务出 UI 线程**：`CardJobQueue.Enqueue` 用 `Task.Run` 包住 `RunAsync`；
   1MB 复制缓冲提到文件循环外。
7. **L-4 ffmpeg 热更新**：`FfmpegPlayer.SetMuted` / `SetLoop`，`ApplyVideoSettings` 补 `_player` 分支；
   静音、速度、循环、自动播放不再“设置成功但不生效”。
8. **L-2 / L-3 玻璃边界**：DXGI 请求矩形越出主屏输出时不再改写坐标，明确退回 GDI 并记一次 WARN；
   `DesktopFrameSource.InvalidateDestination` 在共享 DIB 重建 / 释放时作废帧缓存，避免静态桌面黑帧误降级。
9. **L-5 第二实例唤醒**：冷启动窗口期对 `OpenExisting` 做 30 × 100ms 重试，不再一次 WARN 后静默退出。
10. **B-3 / B-5 / B-6 / B-13**：命令 CTS 用局部变量收尾；空自定义模板保留到 `Validate`；
    Chat 切换模式后刷新内容签名，下一次应用设置不重建视图；解码器重新检测的 `async void` 加兜底。
11. **卫生项**：媒体 `Pause` / 显示 / 释放失败的 `catch` 改为日志；`TextCanvas` 光标定时器在
    隐藏 / 卸载时停止；`WaveOutPlayer` 缓冲准备全失败返回 false；`CardStateStore.Delete` 与写入共用锁；
    `CardModule` 的加载方式注释改为 manifest 插件。
12. **性能采样**：新增 `src/Ui/PerformanceProbe.cs` 与 `--perf N` 模式，统计 TextCanvas 的
    Measure / OnRender / BuildLine / FormattedText 次数，GlassFeed 的缓冲分配 / LOH / BitmapSource 次数，
    以及 GC 分配与 Gen0/1/2 增量；基线写入 `docs/performance-baseline.md`。
13. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.27.0；插件 API 仍为 2，
    Schema 仍为 7；新增 `ICardHost.RefreshContentSignature` 为向后兼容的宿主侧接口扩展。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；命令行自检新增“空自定义模板必须校验失败”，
  中转站自检新增“盘符根不得作为条目名”；
- `--perf 15 --visible`：退出码 0，基线见 `docs/performance-baseline.md`；
- `--screenshot-settings` / `--screenshot-cards` / `--screenshot` 与 `--smoke 3 --smoke-visible`
  全部退出码 0，设置窗显示 v2.27.0。

### 风险 / 未验证

- B-1 的根路径条目在 Explorer 正常拖放中通常被系统拦截，主要覆盖手改 `items.json` / 特殊拖放源；
- L-2 只修了“不读错像素 / 不静默”，真正按输出建 duplication 的多屏支持仍未做；
- L-9 的 I/O 失败只读启动会让用户暂时看到默认外观，但原文件不会被覆盖；
- 性能基线是在当前 5 张小卡、DesktopFeed 10fps 下测的；大卡片 / 高 DPI / 多显示器应重新跑
  `--perf` 后再决定 P-2 的 LOH 优化；
- 未做多显示器 / 混合 DPI / RDP / 长时复制压测。

---

## 62. v2.28.0（UX 批次，分支 `feature/lucide-icons`，未合并 main）

### 背景

2.27.0 修完数据安全与可见失败后，用户侧仍有一批“容易误操作 / 状态不可见 / 效率低”的问题：
设置窗关闭会静默丢弃修改，托盘运行期失败只写日志，卡片可被拖到屏幕外，
大 GIF 会无上限占内存，卡片只能菜单上移下移，命令行没有历史召回，颜色 / 热键错误要到保存才提示。
本轮按 UX 复核清单实现 2、5、7、8、11、12、14、15。

### 改动

1. **设置窗未保存提示（2）**：`_dirty` + 干净快照，标题显示 `*`；`OnClosing` 提供
   “保存 / 放弃 / 取消”，`Close` 按钮不再直接 `Hide`；保存成功 / 重新加载会清脏状态。
2. **运行期失败反馈（5）**：托盘在运行期重新启用失败时弹一次可见提示（不再只写 WARN）；
   `CardEditor` 的模块设置区块创建失败改为 Danger 色错误占位，不再伪装成“没有设置项”。
3. **减少动效（7）**：`Behavior.ReduceMotion` + 设置页开关；`CardMotion` 由
   “用户设置 + 截图抑制”共同决定，截图 / 自检仍强制关闭，正常设置不会把它重新打开。
4. **边缘吸附（8）**：拖动松手后按目标显示器工作区钳制锚点，至少保留一部分卡片可见，
   距边缘 16px 内吸附；只影响锚点，不改顺序 / 间距。
5. **大 GIF 预算（11）**：`GifAnimator` 先按 `宽 × 高 × 4 × 帧数` 估算，超过 64MB 不再
   逐帧常驻，退回首帧并在媒体卡状态行提示“动图过大，已仅显示首帧”。
6. **卡片复制与拖动排序（12）**：设置页卡片标题栏新增复制按钮（Id / 名称“副本”重新生成，
   Extras 一并复制；交互卡拒绝复制）；新增拖动手柄，支持在卡片列表内拖动重排。
7. **命令历史（14）**：命令行输入框 `↑` / `↓` 召回最近 50 条命令；切换会话保留历史，
   输入新内容后重置召回位置。
8. **内联校验（15）**：前景 / 背景 / 描边颜色框和全局热键框即时标红 + ToolTip，
   不必等到保存才在底部状态行报错。
9. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.28.0；Schema 仍为 7，
   插件 API 仍为 2。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；
- `--screenshot-settings` / `--screenshot-cards` / `--screenshot` 与 `--smoke 3 --smoke-visible`
  全部退出码 0；设置窗显示 v2.28.0，行为页可见“减少动效”开关，内容页卡片标题栏可见
  拖动手柄 / 复制按钮。

### 风险 / 未验证

- 设置脏状态快照会调用一次 `ReadUi`，关闭时比普通 `Hide` 多一次读取；卡很多时可能有轻微延迟；
- 拖动排序是首次实现，只支持列表内重排，不支持跨窗口 / 跨页拖放；
- 托盘运行期失败提示是模态 MessageBox，若用户频繁切换托盘开关可能重复出现（已做一次性抑制）；
- GIF 预算按 RGBA 估算，未按实际像素格式精确计算；64MB 是经验阈值；
- 命令历史只在当前 CommandView 生命周期内保留，删卡 / 重启不持久化。

---

## 63. v2.29.0（性能 + M-1/M-4 + L-13 实测，未合并 main）

### 背景

2.26.0 审阅里剩下的性能项 P-1 / P-2、模块化项 M-1 / M-4 一直排期未做；同时 L-13
（混合 DPI 下只用主屏缩放定位）标注“需真机实测”。本轮用户接入 4K 屏（副屏 3840×2160@300%，
主屏 1920×1080@100%），正好构成可复现的混合 DPI 环境：先实测确认问题，再改成物理像素定位。

### 改动

1. **P-1 TextCanvas 排版缓存**：新增 `TextLayout` 缓存，Measure 与 OnRender 共用同一份
   `BuildLine` 结果；`"Ag"` 行高按实例缓存；字体 / 字号 / 字重 / 图标倍率 / 前景色 / DPI 变化时整表作废。
   缓存键是文本原文，因此启动动画里“布局文本”和“逐字显示文本”各占一个键，不会互相覆盖。
2. **P-2 GlassFeed 缓冲复用**：`Target.CaptureBuffer` 按尺寸复用，`Marshal.Copy` / `BoxBlur` /
   `BitmapSource.Create` 都吃同一块；`ReleaseSurface` 时清空。`PerformanceProbe.GlassBuffer`
   只在真正分配时计数，`LastFrame` 仍保留为“上一次推送帧”的独立快照。
3. **M-1 默认卡注册表化**：新增可选能力 `ICardDefaultProvider`（`DefaultOrder` + `CreateDefaults`）；
   `CardModel.CreateDefaultCards()` 遍历 `CardRegistry.Modules` 收集默认卡，不再写死
   infotext / command / media。InfoText 提供 3 张、Command / Media 各 1 张；删除宿主
   `CardDefaults.cs` 与插件 `InfoTextDefaults.cs`，模板只保留在 InfoText 预设表里。
4. **M-4 删除 `ICardHostAware`**：宿主不再在 `CreateSlot` / `RebindSlot` / `CloseSlot` /
   `Dispose` 调 `Attach` / `Detach`；插件统一从 `CardRenderContext.Host` 取每卡宿主服务。
   `ICardHost` 保留，接口说明改为指向 `CardRenderContext.Host`。
5. **L-13 物理像素定位**：新增 `ScreenGeometry`（`Screen.AllScreens` 顺序 + 物理矩形 +
   `GetDpiForMonitor` 每屏 DPI）；`OverlayWindow` 的初始定位、拖动、补位 / 显隐动画全部改用
   `SetWindowPos` 物理坐标，锚点仍存 DIP、按目标屏缩放换算；`DetectMonitor` 用物理中心命中显示器；
   `CardLayoutCoordinator.ResolveAlign` 与 `SettingsApplier.ClampAnchorToWorkArea` 改用目标屏 DPI。
   原因：WPF `Window.Left/Top` 在 PerMonitorV2 下会按目标屏 DPI 再乘一次，实测 4K@300% 上
   `Left=1920` 落到物理 5760（屏外），无法用 DIP 跨屏。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.29.0；Schema 仍为 7，
   插件 API 仍为 2。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；新增默认卡断言（5 张、3 张 infotext、command/media 各一、
  Id 唯一、至少 3 个模块实现 `ICardDefaultProvider`、模板来自 InfoText 预设表）；
- 同配置 A/B（2.28.0 worktree vs 2.29.0，4 卡，`--perf 15 --visible`）：`BuildLine` 422→204、
  `FormattedText run` 794→510、每次 Measure+OnRender 的 BuildLine 2.50→0.99；
  像素缓冲分配 360→7（3.36 MB→0.08 MB）；GC 分配 12.35→9.71 MB；
- 4K@300%：首卡物理 `(2220,300)`、DPI=288（= 副屏原点 1920 + 100 DIP×3）；模拟拖动 120px 后
  锚点 `(140,140)`、`显示器=1`（= 120÷3=40 DIP）；`--perf 12 --visible` 下 81 轮取样只分配 9 次，
  `LOH=4` 全部来自尺寸变化；
- 全新配置：临时移走 `settings.json` 与 `.bak` 后启动，日志“卡片已创建，数量=5”，
  F11 热键注册成功（媒体卡在默认配置里），没有“插件不可用”占位卡；
- `--screenshot-cards` / `--screenshot-settings` / `--screenshot` 全部退出码 0，设置页显示 v2.29.0，
  卡片图标 / 键帽 / 命令行排版与改动前观感一致。

### 风险 / 未验证

- 删除 `ICardHostAware` 是契约破坏性变更：第三方插件若实现过它，升级到 2.29.0 会加载失败，
  需要删掉接口与 `Attach` / `Detach`，改用 `context.Host`；内置 6 张卡均未使用，自检全绿。
- 4K 副屏的桌面玻璃仍回退 GDI：`DesktopFrameSource` 只对主屏输出建 duplication，
  请求区域超出主输出会记 WARN 并走 GDI。要让副屏也走 GPU 玻璃，需按 `IDXGIOutput1`
  为每个输出各建实例（本轮未做，L-2 只保证“不读错像素 / 不静默”）。
- L-13 的真机验证覆盖“主屏 100% + 副屏 300%”的初始定位与拖动；主屏高 DPI + 副屏低 DPI、
  运行中改缩放、跨屏拖动到一半松手等组合未逐一压测。
- TextCanvas 缓存上限 12 份，指标卡 8Hz 换文本时约每十几次刷新整表重建一次；
  真机未观察到掉帧，但极长文本 + 多张指标卡的组合未单独压测。
- 拖动实测是 `SetCursorPos + mouse_event` 注入，不是人手逐帧拖放；手感 / 鼠标捕获异常
  仍需一次真人拖动确认。

---

## 64. v2.30.0（终末地 M1–M6 选项 + M7/M8 调研，未合并 main）

### 背景

`docs/UI/endfield.md` 把终末地工业界面拆成 M1–M8 八个阶段。本轮按“作为选项”落地
M1–M6：默认观感不变，只有选中主题或手动打开开关时生效；M7/M8 只做可行性调研，
成果在 `docs/UI/endfield-m7-m8-research.md`。

### 改动

1. **M1 两套主题**：新增 `docs/themes/endfield-ink.mptheme`（墨）与
   `endfield-paper.mptheme`（纸），随 `EmbeddedResource` 内嵌；主题目录至少 5 份。
2. **M2 圆角跟随**：新增 `CardPalette.Corner(radius, minimum)`，`cornerRadius=0` 时
   浮层 / 列表 / 输入框 / 进度条不再被 2–8px 的最小值抬回；替换 12 处调用点。
3. **M3 状态色令牌**：`Style.Success` / `Warning`（空 = 旧派生值），`ThemeTokens` 与
   `ThemeFile` 支持，`CardStatus` 的 Success / Warning / 进度条改读；设置页两个颜色框。
4. **M4 等宽读数**：`Style.MonoReadouts`；`TextCanvas` 把 0–9 拆成 `RunKind.Number`
   并走 `MonoFont`，仍共用正文基线；默认关闭。
5. **M5 卡片铭牌**：`Style.IndustrialHeader`；`CardHeader.Code` 显示两位编号，徽标
   转大写并可用 `MonoFont` + `NumeralAlignment.Tabular`；文件中转站按卡片顺序填 `01` 起。
6. **M6 装饰纹样**：`Style.Decoration` 六档（None / Grid / Scanline / Hatch / Halftone /
   Contour），`OverlaySurface` 用冻结 `DrawingBrush` 平铺，整层 32% 透明度、不参与命中测试。
7. **M7/M8 调研**：新增 `docs/UI/endfield-m7-m8-research.md` 与
   `docs/UI/endfield-implementation.md`；结论是 M7 可先做四档一次性动效，M8 先做
   主题数据 + 固定目录，不做携带可执行代码的主题插件。
8. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.30.0；
   Schema 仍为 7，插件 API 仍为 2。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；新增/更新状态色派生、0 圆角、非法装饰归一化、
  主题往返字段、非法 decoration 拒绝、内置主题 ≥5 份；
- `--screenshot-cards` / `--screenshot-settings` / `--screenshot-widgets`：退出码 0；
  墨版截图确认圆角 0、网格装饰、等宽数字、`03 文件中转站` 铭牌、黄色进度条；
- 设置页显示 v2.30.0，工业风格组三项开关与状态色输入可见。

### 风险 / 未验证

- M2 只修控件自己的最小圆角；媒体控件的 1.5px 小圆角、视频窗 GDI region 仍按各自设计；
- M4 只覆盖 TextCanvas 的 0–9，数字中的 `.%/` 与单位仍走正文字体；
- M5 只在使用 `CardHeader` 的卡片（文件中转站）可见；
- M6 纹样是静态平铺，4K 下 1px 线随 DPI 缩放，未做逐 DPI 视觉微调；
- 两套主题的 success / warning 未做完整 WCAG 全组合复算；
- 动效（M7）与装饰模块化（M8）仅调研，未实现。

---

## 65. v2.31.0（M7 四档动效 + 循环效果 + M8 主题数据 + 边界拖动修复，未合并 main）

### 背景

2.30.0 落地 M1–M6 后暴露了三个问题：装饰纹样在深色卡上几乎看不见；
卡片拖到 100% / 300% 屏幕交界处会提前结束、位置与尺寸错误；
M7 / M8 只有调研没有实现。本轮一起收口。

### 改动

1. **M6 装饰可见性与等高线**：装饰层透明度从 15% 调回 **32%**；`Contour` 从“整齐同心圆”
   改为 96px 波形等高线 + 两个偏心闭合环（平铺接缝连续）；`Grid` / `Scanline` / `Hatch` /
   `Halftone` 保持低透明度可见。
2. **M7 四档动效**：`Style.MotionProfile` = `Current` / `Cut` / `Industrial` / `Off`；
   `CardMotion` 从常量改为档位属性，`Cut` 用线性缓动；`ReduceMotion` 与截图抑制仍然优先。
3. **M7 循环效果**：`Style.LoopEffect` = `None` / `Breath` / `Scanline` / `Pulse`；
   `LoopDurationMs` 600–20000、`LoopAmplitude` 0.02–0.8 可调，默认 `None` / 2600 / 0.10。
   Scanline 只重绘 2px 横线，Pulse 只重绘 1px 描边，Breath 是整卡填充；代价已写进
   `docs/UI/endfield-m7-m8-implementation.md`。
4. **状态色取色器**：成功 / 警告色在文本框旁增加“选择…”，复用前景 / 背景的
   `ColorDialog` 取色路径，取到的仍是 7 位 `#RRGGBB`。
5. **M8 主题数据**：`.mptheme` 新增 `appearance.motion`（`profile` / `effect` / `loop` /
   `durationMs` / `amplitude`），与既有 `appearance.industrial` 一起构成主题可表达的
   动效 / 装饰数据；有界枚举 + 固定目录，不携带可执行代码。
6. **跨 DPI 拖动**：拖动期间 15ms 轮询物理光标、`GetKeyState` + `GetAsyncKeyState` 双读、
   松手瞬间按真实光标重算落点、`DpiChanged` 不再把窗口拉回旧锚点；
   自动对齐 + 右对齐叠层在翻边时改用卡片左边缘作为新锚点。
7. **M7/M8 文档**：新增 `docs/UI/endfield-m7-m8-implementation.md`，更新调研结论与
   `endfield.md` 阶段表；M1–M6 记录保留在 `endfield-implementation.md`。
8. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.31.0；
   Schema 仍为 7，插件 API 仍为 2，主题 schema 仍为 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；新增四档参数、`motion` 主题往返、非法 profile / decoration 拒绝；
- 墨版 `--screenshot-cards`：32% 波形等高线可见（不是同心圆）、圆角 0、等宽数字、
  `06 文件中转站` 铭牌；设置页可见循环效果 / 时长 / 幅度与状态色取色按钮；
- 交界拖动（主屏 100% → 副屏 300%，1600,240 → 2600,360）：
  落点 x=**2600**、宽度 **742**（247 DIP × 3）、DPI **288**、锚点 **226.67**、显示器 1；
  修复前为 x=1902、锚点 -6；
- 用户当前设置未被覆盖（`X=1575 / Monitor=0 / 6 卡`）。

### 风险 / 未验证

- 循环效果是真实 GPU 合成成本，默认关闭；Breath > Scanline > Pulse，幅度和时长可调；
- 拖动修复依赖 Win32 光标轮询（仅拖动期间 15ms 一次），真人手感 / 极快甩动 / 跨屏中途松手
  仍建议再确认；鼠标注入测试不能完全代替真人拖放；
- `Cut` 的线性缓动是近似“切入”，未做逐帧曲线拟合；
- M8 只做数据目录，不做第三方可执行视觉插件；
- 装饰纹样仍是静态平铺，未做逐 DPI 线宽微调。

---

## 66. v2.32.0（ContourLine 等高线 + 纹样密度 + 等高线原地变化，未合并 main）

### 背景

2.31.0 的 `Contour` 还是“波形线 + 偏心环”的示意纹样，不像真正的地形图；
`Grid / Scanline / Hatch / Halftone` 的疏密固定；循环效果只有呼吸 / 扫描线 / 描边脉冲。
本轮按 `samples/ContourLine` 移植地形等高线，并补密度与原地变化动画。

### 改动

1. **移植 ContourLine 核心算法**：`src/Ui/Contour/` 新增 `NoiseField`、`TerrainField`、
   `ScalarGrid`、`FieldEqualizer`、`ContourExtractor`、`ContourLevels`、
   `ContourDecoration`；链路为“地形场 → 网格采样 → marching squares → 串联 → Chaikin → StreamGeometry”。
2. **保留五项设置**：`ContourLevels`（3–48）、`ContourEvening`（0–1）、
   `ContourRelief`（0.2–4.0）、`ContourSmooth`（0–6）、`ContourMinLoopArea`（0–5000）。
3. **删除首曲线 / 计曲线区别**：`ContourLevels` 不再有 `IsIndex`，所有线同色同宽；
   `ContourExtractor` 不再生成注记 / 示坡线，界面上也没有高程数字和标记。
4. **等高线原地变化进循环效果**：`LoopEffect` 增加 `Contour`；`TerrainField` 在两套固定地形场
   之间按 phase 做余弦混合，轮廓原地形变、不整体漂移；每 130ms 重算几何，`ContourSpeed`
   （0.1–4.0，默认 1.0 ≈ 4 秒一周期）控制速度。选中 Contour 时设置页把“循环时长/呼吸幅度”
   换成“变化速度”；只有 Breath 才显示呼吸幅度。性能代价：这是唯一会重新分配几何的循环，
   卡片越大越贵；4K 大卡建议关闭或降低速度。
5. **其他纹样密度**：`Style.DecorationDensity`（0–2，0.5 = 原间距），作用于
   Grid / Scanline / Hatch / Halftone；等高线用五项专用参数，不受它影响。
6. **设置页 / 主题**：纹样密度与等高线参数按选择互斥显示（选等高线隐藏密度、显示五项参数）；
   `appearance.industrial` 增加对应字段；`appearance.motion.effect` 增加 `Contour` 与 `speed`。
7. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.32.0；
   Schema 仍为 7，插件 API 仍为 2，主题 schema 仍为 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；新增等高线级数/范围夹取、主题往返（含五项等高线
  参数与密度）；
- 墨版 `--screenshot-cards`：16 级等高线呈现真实地形闭合线 / 山谷走向，圆角裁剪正确，
  没有高程数字与计曲线加粗；
- `--smoke 7 --smoke-visible`（`Decoration=Contour` + `LoopEffect=Contour`）：退出码 0，
  无新异常；日志里的 ALC WARN 是既有卸载探针噪音；
- 设置页可见纹样密度、五项等高线参数、循环效果（含“等高线变化（原地形变）”）；
  选 Contour 时只显示“变化速度”，选 Breath 时才显示呼吸幅度。

### 风险 / 未验证

- 等高线生成在 UI 线程；卡片小（约 300×80）时很轻，4K 大卡 + Contour 原地变化会明显更贵；
- 默认 12 级；16 级在信息卡上偏密，属用户可调范围；
- 地形是示意地形，不对应真实高程；没有注记是刻意的（按本轮要求删除）；
- 纹样密度只影响非等高线纹样；等高线的疏密由级数 / 均衡决定；
- 未做逐 DPI 的线宽微调，4K 下细线仍按 WPF 像素对齐。

---

## 67. v2.33.0（UX 收口 + 等高线性能，未合并 main）

### 背景

2.32.0 之后集中处理一批观感与交互遗留：卡片铭牌不再需要；设置页还有多组子选项没有随父选项显隐；
等高线原地变化每 130ms 在 UI 线程重采样与建几何，卡顿时有发生；状态色只有输入框没有预览；
系统亚克力的圆角不可控但滑块仍可动；拖动非第一张卡时自动对齐按整叠中心判断，偶尔与落点错位；
中转站内容贴边；文字“左 / 中 / 右”实际都先按整块居中。

### 改动

1. **删除卡片铭牌**：移除 `CardHeader.Code`、`Style.IndustrialHeader`、主题 `industrial.cardCodes`、
   设置页“卡片铭牌”选项和中转站编号填充；徽标恢复正文正体，不再强制等宽大写。
2. **设置项上下文显隐**：毛玻璃关闭时隐藏整套玻璃选项；系统亚克力时圆角行灰掉并说明原因；
   文字描边关闭时隐藏描边颜色 / 粗细；背景图片为空时隐藏拉伸 / 不透明度；启动动画关闭时隐藏
   欢迎语 / 速度 / 光标；GPU、磁盘、网卡、键盘、NVIDIA 子项分别跟随对应开关；
   托盘关闭时禁用“启动后最小化”；减少动效或动效档位 Off 时灰掉循环效果及其参数。
3. **等高线性能与流畅度**：缓存 A/B 两套固定地形的原始高度网格（尺寸 + Relief 为键），相位帧只做
   混合 + 拉伸/tanh + 直方图均衡；marching squares / 串联 / Chaikin / StreamGeometry 移到后台线程，
   冻结后回投 UI；复用线段 List、端点字典、点数组池；SetPhase 轻量且忙时合并；代次校验丢弃旧结果，
   Unloaded 后不回调，失败保留上一帧并节流日志。动画从 130ms 提到约 30fps，相位按真实经过时间推进。
4. **状态色预览**：成功 / 警告输入框旁加色块；空值走 `ThemeResolver` 的派生色（成功=强调色，
   警告=前景 0.9），tooltip 显示实际颜色。
5. **系统亚克力禁用圆角**：`Acrylic=true && GlassMode=System` 时圆角滑块 / 数值只读灰化，
   提示“由 DWM 底板决定圆角”；切回兼容 / 桌面取样后恢复。
6. **拖拽以被抓卡为对齐基准**：松手时先量整叠宽度，按被抓卡中心决定 Auto 的左 / 右；
   显式左 / 右也统一按“被抓卡落在落点”反算锚点，其余卡片向它对齐。
7. **修拖动偶发错位**：拖动开始先停残余动画、同步高度、把整叠落到上一轮目标位，再读取物理起点；
   拖动期间挂起常规布局（尺寸 / 内容变化不会把窗口拉回锚点），松手后再统一补位。
8. **中转站呼吸感**：`StationView` 新增内衬容器，默认左右 14 / 上下 13，标题下 11、搜索下 8、
   状态行上 9、状态文字与取消按钮 12；列表高度上限同步扣掉上下内衬，不改变卡片窗口宽度契约。
9. **文字对齐修复 + 跟随卡片**：`TextCanvas` 整块起点改为跟随 `TextAlignment`（左贴左、居中居中、
   右贴右），不再无条件居中；`Style.TextAlignment` 新增 `Card`（跟随卡片对齐），由布局协调器把
   整叠最终左 / 右对齐传给每张卡；主题 `typography.textAlign` 接受 `Card`。
10. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.33.0；
    Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；
- `--screenshot-cards`（Contour 16 级 / 12 级）等高线真实地形可见，无铭牌；截图路径新增等待后台首帧；
- 右对齐 + 固定宽度 460 的截图确认文字贴右，不再整块居中；
- 设置页截图确认：系统亚克力圆角灰化 + 提示；描边 / 背景图 / 启动动画 / 数据源子项按父选项显隐；
  状态色色块可见；循环效果选 Contour 时只显示“变化速度”；
- `--smoke 6 --smoke-visible`（6 卡 + `Decoration=Contour` + `LoopEffect=Contour`）：退出码 0，
  无等高线异常；同一配置 `LoopEffect=None` 的 4 秒 CPU 基线约 3.0s，Contour 约 3.4s（含启动）；
- 实测等高线生成（Release，单线程 Build 平均）：420×260 约 2.6–3.1ms（旧约 4.0ms），
  1280×720 约 10–11ms（旧约 18–19ms），4K 约 12–15ms（旧约 23–25ms）；UI 线程每帧 <0.1ms；
- 用户 `settings.json` / `.bak` 在所有临时截图 / smoke 后按字节备份恢复。

### 风险 / 未验证

- 等高线首帧 / 尺寸变化后有几毫秒到 ~20ms（4K）仍画上一帧或空几何，后台完成后自动刷新；
- 几何生成虽已下后台，4K 大卡 30fps 仍有持续 CPU 成本；多点卡片同时动画建议降低速度或关闭；
- 点数组池上限 512，4K 下部分数组仍每帧交给 GC；StreamGeometry 每帧新建属 WPF 固有成本；
- 拖拽对齐修正是按代码路径与截图 / smoke 验证，未做真人拖放手感测试；跨 DPI 极快甩动仍建议实机复核；
- 中转站留白按默认 Padding 14 设计，极小 Padding 仍保留 14/12 下限，属于观感取舍。

---

## 68. v2.34.0（现代 C# 治理 A + 机械语法 B，未合并 main）

### 背景

2.33.0 的现代化评估结论：全量 Nullable / record / 属性化 DTO 会撞 JSON 反射、P/Invoke 布局和
插件 ABI；建议先做治理（A），再做不改变成员形状的机械语法（B）。本轮按用户确认执行 A+B，
并同步把 `AGENTS.md` 的风格条款改为“现代语法默认、契约/互操作红线”。

### 改动

1. **治理 A**：
   - 新增 `Directory.Build.props`，统一 `TargetFramework` / `LangVersion=12.0` / `Nullable=disable` /
     `ImplicitUsings=disable` / 输出路径 / 符号 / 文档文件；11 个跟踪 csproj 的重复属性收敛；
   - 新增 `.editorconfig`（UTF-8、CRLF、4 空格、只开现代化格式诊断）与 `.gitattributes`
     （索引 LF、工作树按扩展名 CRLF，防止整文件翻转换行）；
   - `SelfTest` 新增 6 个内置插件 manifest `version == 宿主 Version` 断言；
   - `AGENTS.md` §4 改为现代 C# 默认，新增 §4.1 红线（DTO 字段、P/Invoke、XAML 名、catch、
     插件 ABI）。
2. **机械语法 B**：
   - 全仓 `src/**` 与两个跟踪示例工程使用 file-scoped namespace；
   - `get { return ...; }` / 单表达式方法改为表达式体；
   - 目标类型 `new()`、`out var`、`is null` / `is not null`；
   - 安全字符串拼接改为插值（跳过含换行、花括号、常量上下文、已有插值等高风险形态）；
   - `dotnet format` + 临时 Roslyn 重写器均只改语法，不改成员形状、字段顺序、catch 体和 XAML 事件名。
3. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.34.0；
   Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；新增 manifest 版本断言通过；
- `--screenshot-cards` / `--screenshot-settings` / `--screenshot-widgets`：退出码 0，卡片/设置/共享控件渲染正常；
- `--smoke 7 --smoke-visible`：退出码 0，6 个内置插件全部加载；
- 静态核对：`Settings` 等 DTO 仍是 public field；`StructLayout` / `FieldOffset` / `DllImport`
  仅缩进变化；剩余 `== null` 2 处均在注释中，剩余 36 处拼接为多行/XAML 花括号等保守跳过项；
- 本轮测试没有改写 `settings.json`（文件时间戳保持在测试前）。

### 风险 / 未验证

- 这是 **4 万行级别的重排 diff**，git blame / bisect 会断层；已单独提交并写入 `.git-blame-ignore-revs`，便于整体 revert；
- 没有开启 Nullable / ImplicitUsings / record / 分析器（报告判定为当前 No-Go）；
- 没有做 ARM64 实机验证；P/Invoke 字段布局虽未改，仍建议发布前在 ARM64 跑一次冒烟/截图；
- 字符串插值只覆盖安全子集；多行消息、XAML 模板、含花括号的常量拼接保持原样；
- 插件 API 版本保持 2；DTO 字段与公共成员形状未变，已编译插件理论上无需重编译，但本轮没有外部插件实机回归。

### 2.34.0 复核修复（2026-11-11）

- **P1**：`SelfTest` 的 manifest 版本断言只看 `builtin.*`，不再把用户插件算进去；
  新增临时目录正反例（用户插件版本不一致被忽略、builtin 错版本仍失败）。
- **P2**：`dotnet format style/whitespace --verify-no-changes` 均为 0；统一 18 个文件的行尾/空白，
  修 `TrayIcon` 的 IDE0090；`out var` 实际转换 172 处（`Enum.TryParse` 的泛型推断点保留显式类型）。
- **P3**：新增 `.git-blame-ignore-revs` 并写入 B 提交 `959af6e`；`LucideIcons.cs` 标记
  `generated_code`；插件指南示例改现代语法；`samples/ContourLine` 去掉显式 LangVersion；
  版本记录不再依赖未入库的评估文件路径。
- 复核后：构建 0/0、自检 0、format 两项 verify 0。

---

## 69. v2.35.0（终末地 M2–M8，未合并 main）

### 背景

2.34.0 之后，`docs/UI/endfield.md` 结合本地规范镜像 `samples/EndfieldDesign`
（`endfield-ui/design` 40 页 + Storybook）重新拆解了终末地的工业语言。新 M2–M8
不再沿用 2.30 的“圆角/状态色/等宽/铭牌/纹样”旧编号，而是：
零偏移阴影、左缘选中条、按钮实心化、分段进度、编号/面包屑/页脚、角括号、切角。

### 改动

1. **M2 零偏移阴影**：`OverlaySurface` 的 `DropShadowEffect` 改为 `ShadowDepth=0`、
   `BlurRadius=26`、`Opacity=0.28`；阴影变成四周均匀的环境光，不再有“从上打光”的方向。
2. **M3 选中态**：`CardList` / `CardTable` / `CardTree` / `CardTimeline` 的行模板统一为
   左缘 3px 强调条 + `Accent` 24% 底；选中条只在 `IsSelected` 时出现。
3. **M4/M8 按钮**：`CardButton` 改为自绘底形；主行动实心 `Accent` + 对比字色 + 右上 10px 切角，
   次行动深色块，危险行动软红块；全部 4px 微圆角、不再围整圈 1px 描边。焦点环画在形状外。
4. **M5 分段进度**：新增 `CardSegmentBar`，`CardStatus` 用 28 段直角块替代 3px 半圆进度条。
5. **M6 铭牌/页脚**：新增 `CardMeta` + `CardFooter`；`CardHeader` 支持 `// 03 / ` 面包屑；
   纯文字卡由 `OverlaySurface` 画编号/页脚，CLI、媒体、中转站由各自视图画；页脚只写真实版本与显示器序号。
6. **M7 角括号**：新增 `CornerBrackets`（2px / 13px / 外扩 4px，不占命中区域），
   用于媒体画面与 `CardStatus` 错误/警告状态，保持“一屏 2–3 处”的预算。
7. **M8 切角**：新增 `CutCornerBorder`（45°、6/10/16 三档、只切一个角、子内容不被裁），
   用于 `CardHeader` 角标（6px）与主行动按钮（10px，自绘）。
8. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.35.0；
   Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**（共享控件 / 数据控件 / 卡片注册表全部通过）；
- `--screenshot-cards`：纯文字卡显示 `// 01 / 标题` 与 `v2.35.0 · MON 01`；
  CLI / 中转站显示编号、页脚、选中条、分段进度、切角角标；
- `--screenshot-widgets`：共享控件截图覆盖角标、选中条、分段进度、角括号；
- `--smoke 7 --smoke-visible`：退出码 0，6 个内置插件加载正常。

### 风险 / 未验证

- 切角按钮的**点击区域仍是矩形**（规范要求），焦点环在形状外侧；4K 下切角抗锯齿未逐屏目视；
- 角括号只落在媒体画面与状态错误/警告两处；列表/树/表使用 M3 左缘条，避免同一选中态叠两种记号；
- 纯文字卡的编号/页脚由宿主渲染层画，富内容卡由各自视图画，避免重复叠字；
- “聊天行”当前没有可选中模型，M3 的选中条先覆盖列表 / 表格 / 树 / 时间线；
- 未做 ARM64 实机与外部插件二进制回归。

---

## 70. v2.36.0（M2–M8 选项化与卡片收口，未合并 main）

### 背景

2.35.0 把终末地 M2–M8 直接写成默认视觉语言，没有退路；同时上一轮留下几处实际使用问题：
信息 / 文本卡被套上了页头页脚、媒体卡和对话卡骨架不一致且内部偏挤、中转站搜索占位符与输入文字错位、
中转站只有一种列表、页脚内容写死、退出整个软件时还会弹出设置窗的未保存提示。

### 改动

1. **M2–M8 独立开关**：新增 [`EndfieldStyleSettings`](../../src/Contracts/Core/EndfieldStyleSettings.cs)
   （`Style.Endfield`），七个布尔 + 页脚模板；默认全开 = 2.35.0 观感。新增
   [`EndfieldVisuals`](../../src/UiKit/EndfieldVisuals.cs) 作为唯一读取入口，旧配置缺字段时回落到全开。
2. **M2 / M3 / M4 / M5 / M7 / M8 回落分支**：阴影回到 `Depth=4 / Opacity=0.55`；列表 / 表格 / 树 /
   时间线回到 16% 强调底且不空出竖条；按钮回到 2.34 的细描边模板；进度回到 3px 半圆端头；
   角括号关闭；切角关闭后按钮与角标回到圆角矩形。
3. **M6 排除信息 / 文本卡**：`CardMeta.Enabled` 对 `infotext` 始终返回 false；`CardFooter` 两段都为空时
   整块折叠，避免富内容卡底部留下空白条。
4. **页脚模板**：`EndfieldStyleSettings.FooterText` 支持 `{version}` / `{monitor}` / `{code}` / `{name}`；
   空模板走 `v{version} · MON {monitor}`。设置页「外观 → 终末地视觉」提供输入框，关闭 M6 时该行收起。
5. **媒体卡对齐对话卡**：`CardMediaView` 改为 `CardHeader` + 分隔线 + 画面 + `CardStatus` +
   `CardFooter`；播放时间 / 倍速 / 音频备注改走底部状态行，进度复用分段条（M5 关闭时自动回旧条）；
   标题、画面、状态、页脚之间统一增大间距；正常画面不再常驻四角括号，只保留加载失败 / 空状态。
6. **中转站搜索对齐**：`CardInput` 占位符去掉额外的 top margin，并与输入框同字号、同 8px + 1px 基线；
   空 / 非空切换时不再上下跳。
7. **中转站四视图**：`StationSettings.View` 支持 `LargeIcon` / `MediumIcon` / `SmallIcon` / `List`；
   `StationDisplayMode` 集中尺寸与归一化，`StationRow` 生成网格块或单行，`CardList.SetViewMode`
   切换 WrapPanel / 虚拟化列表；编辑器加「显示方式」下拉框。
8. **退出软件不弹未保存**：`OverlayController.Exit` 先调用 `SettingsWindow.CloseForShutdown()`
   无提示关闭设置窗，再 `Application.Shutdown()`；用户单独关闭设置窗仍保留保存 / 放弃 / 取消提示。
9. **截图验收**：新增 `--screenshot-station` 四视图样张；`CaptureCards` 支持
   `MIRRORPOND_ENDFIELD_OFF=1` 验证全关分支；中转站截图样张不写 `items.json`。
10. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.36.0；
    Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**（新增 M2–M8 开关 / 页脚模板 / 按钮旧模板 / 进度旧分支 /
  中转站视图归一化断言）；
- `--screenshot-settings`：外观页七个开关、页脚输入框、M6 关闭时收起均可见；
- `--screenshot-cards`：信息 / 文本卡无页头页脚；CLI / 中转站 / 媒体显示 `v2.36.0 · MON 01`；
  媒体状态行显示播放状态与时间；
- `--screenshot-cards` + `MIRRORPOND_ENDFIELD_OFF=1`：旧按钮 / 旧进度 / 无页脚，卡片底部无空条；
- `--screenshot-station`：大图标 / 中图标 / 小图标 / 列表四种排布均出图；
- `dotnet format style/whitespace --verify-no-changes`：0 / 0。

### 风险 / 未验证

- 中转站大 / 中图标用 `WrapPanel`，不再虚拟化；`MaxEntries` 上限 500，超长列表建议用列表 / 小图标；
- 媒体卡正常播放时不再显示四角角括号，只有异常 / 空状态显示；这是和对话卡统一后的取舍；
- 切角按钮点击区域仍是矩形，4K 抗锯齿未逐屏目视；
- 未做 ARM64 实机与外部插件二进制回归。

---

## 71. v2.37.0（选中态、整体动效与设置文案，未合并 main）

### 背景

2.36.0 的 M3 选中条只在普通列表 / 表格 / 树 / 时间线里出现，图标网格刻意排除了左缘条，
而且条高只有 18px；用户实际选中大 / 中图标时只看到淡色底，反馈“未见 M3 选中态”。
同时 `endfield-motion.md` 明确了整体入场 / 出场与左右位移的语义，而宿主只有单卡呼出 / 收起的
160ms 上下位移，没有“显示 / 隐藏全部”的整体动效，也没有左右方向选项。

### 改动

1. **M3 修复**：`CardList` 的选中条改为 **4px 满高**，并取消“图标网格不画条”的例外；
   内容左侧缩进 6px，保证条不被内容压住。表格 / 树 / 时间线同步改为 4px 满高。
   选中底色仍保留，状态不只靠动效表达。
2. **整体显隐动效**：`BehaviorSettings.OverallMotion`（默认开）控制“显示 / 隐藏全部”。
   `OverlayController.ToggleVisibility` 在该项开启时给每张卡片走现有 `AnimateShowMotion` /
   `AnimateHideMotion`；关闭后瞬时切换。启动、设置重建、截图仍走瞬切。
3. **左右滑入滑出**：`BehaviorSettings.CardSlide`（None / Left / Right，默认 None）。
   `CardMotion.SlideDirection` 传给 `OverlayWindow`，显示起点与隐藏终点从 Y 轴改为 X 轴；
   None 时保留原来的上下 8px / 2px 位移。左右距离按当前屏幕 X 轴缩放换算。
4. **与减少动效联动**：`CardMotion.OverallMotion` 仍受 `ReduceMotion` 与 `Off` 档一票否决；
   设置页在这两种情况下把整体动效开关与滑入方向置灰。
5. **设置文案**：`SettingsWindow.xaml` 的标签 / 下拉项 / 区块标题去掉括号，解释移到短提示或
   ToolTip；“启动动画”改为“动效”，新增整体动效复选框、卡片滑入方向下拉框；
   命令行 / 聊天 / 中转站 / 媒体的可见设置文案同步精简。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.37.0；
   Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**（新增左右方向归一化断言，M3 模板经树 / 时间线渲染）；
- `--screenshot-station`：大 / 中 / 小图标 / 列表的选中行都能看到 4px 左缘条；
- `--screenshot-settings`：行为页出现“整体动效”与“卡片滑入方向”，标签无括号；
- `dotnet format style/whitespace --verify-no-changes`：0 / 0。

### 风险 / 未验证

- 左右滑动是物理窗口位移，跨屏拖动 / 混合 DPI 下只按卡片所在屏的 X 缩放换算；
  4K 下逐屏目视尚未覆盖；
- 整体隐藏时逐张卡调用 `LayoutAnimated`，卡片很多时会有重复布局；当前内置卡片数量下未出现可感卡顿；
- 未做 ARM64 实机与外部插件二进制回归。

---

## 72. v2.38.0（M3 方向与设置结构，未合并 main）

### 背景

2.37.0 把 M3 做成 4px 满高左缘条，方向仍是“更粗”；用户实际要的是更窄，并且在大图标 / 中图标网格里竖条会切断图标列。
设置页同时暴露出分组层级问题：动效在行为页、刷新在行为页、等宽数字在装饰页，且所有分组不能折叠；
托盘与卡片右键菜单也仍是旧的系统样式，项目太多。

### 改动

1. **M3 收窄与方向**：列表 / 表格 / 树 / 时间线左缘条收窄到 **2px**；
   大图标 / 中图标改为 **3px 下缘条**，不再画左侧竖条；选中底色保留。
   `CardList` 模板同时保留左条与下条，按 `tiles` 选择触发哪一个。
2. **设置分组重排**：
   - 行为页“动效”整组移到外观页；动效档位、循环效果也归入该组；
   - 行为页“刷新 / 采样间隔”移到数据源页顶部；
   - 外观页“读数使用等宽数字”移到“文字”组；
   - “工业风格”改名“装饰”，只保留状态色、纹样与等高线。
3. **可折叠分组**：新增 `SettingsSection` 样式（Expander，15px 标题 + 右侧折角）；
   窗口初始化时由 `SettingsWindow.Sections.cs` 把现有 `SectionTitle` 和后续控件自动包组。
   共生成 21 个分组，点击标题即可折叠；新增分组仍按原来的 `SectionTitle` 写法即可。
4. **现代右键菜单**：新增 `HudContextMenu` / `HudMenuItem` 暗色样式（圆角、阴影、悬停高亮、
   右侧热键文字），托盘与卡片共用。两个菜单都只保留四项：
   `隐藏叠层`、`打开设置`、`解锁`、`退出`；
   托盘在叠层隐藏时该入口显示“显示叠层”，锁定时“解锁”/未锁定时“锁定”仍复用同一项。
5. **设置描述**：继续压缩 CLI、循环效果、热键、玻璃帧率等长说明；可见标签保持无括号。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.38.0；
   Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**（新增右键菜单样式与四项断言、M3 渲染）；
- `--screenshot-settings`：外观页显示“装饰 / 动效”，数据源页顶部显示“刷新”，行为页只剩窗口/启动/文件；
  分组标题带折叠折角，21 个分组生成成功；
- `--screenshot-station`：大/中图标为下缘条，小图标/列表为 2px 左缘条；
- `--smoke 4 --smoke-visible`：托盘、卡片菜单和窗口正常创建；
- `dotnet format style/whitespace --verify-no-changes`：0 / 0。

### 风险 / 未验证

- 折叠组不持久化展开状态，重开设置窗恢复全部展开；
- 右键菜单样式为暗色，浅色任务栏上对比度已按暗底设计，未逐主题目视；
- 托盘/卡片菜单只保留四项，快捷命令行与开机自启入口移除，相关功能仍可在设置页使用；
- 未做 ARM64 实机与外部插件二进制回归。

---

## 73. v2.39.0（Endfield 设置页与 M3 细化，未合并 main）

### 背景

设置页仍是浅色 Windows 表单；M3 方向、动效档位表述、循环线宽、卡片排序入口和投影都还差一版收口。
本轮按 `samples/EndfieldDesign` 把设置页改成暗色工业底 + 黄色强调 + `//` 分组标题，并补浅色切换；
M3 在大/中图标里改为下缘条；动效档位按“优雅 / 标准 / 简短 / 无”重排。

### 改动

1. **设置页明暗主题**：`Theme.xaml` 调色板改为 Endfield 暗色基线；新增 `SettingsTheme`
   在运行时替换 `DynamicResource` 画刷。标题栏右侧按钮切换暗/亮，`Behavior.SettingsTheme`
   随设置持久化。卡片叠层主题不受影响。
2. **M3 方向细化**：列表 / 表格 / 树 / 时间线左缘条 2px；大图标 / 中图标改为 3px 下缘条；
   折叠组、设置分组和右键菜单使用同一套暗色/浅色语义。
3. **动效档位**：下拉顺序与文案改为 **优雅 → 标准 → 简短 → 无**，
   内部仍映射 `Current / Industrial / Cut / Off`，兼容旧配置。
4. **循环粗细**：新增 `Style.LoopPulseThickness`（1–8px）与 `Style.LoopScanlineThickness`
   （1–10px）；设置页按当前循环效果上下文显示，`OverlaySurface` 直接使用。
5. **卡片整栏拖动**：设置页卡片标题栏整条可拖，按钮 / 输入框等交互控件不抢拖拽；
   原地单击仍然展开/折叠。保留拖到其他卡片上排序的行为。
6. **投影自然化**：M2 环境阴影改为 32px 模糊、1px 接触偏移、24% 不透明度，
   外扩 14px 留白；旧投影分支保持不变。
7. **右键菜单**：改为白底黑字、浅色细边框与浅灰 hover；仍只保留四个入口。
8. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.39.0；
   Schema 仍 7，插件 API 仍 2，主题 schema 仍 1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**（新增主题归一化、动效别名、循环粗细夹紧、菜单四项）；
- `--screenshot-settings`：默认暗色；`MIRRORPOND_SETTINGS_LIGHT=1` 浅色；两套截图均生成；
- `--screenshot-station`：大/中图标下缘条、小图标/列表 2px 左缘条；
- `--smoke 3 --smoke-visible`：托盘与卡片菜单正常创建；
- `dotnet format style/whitespace --verify-no-changes`：0 / 0。

### 风险 / 未验证

- 明暗主题通过 DynamicResource 切换，若未来新增颜色忘记使用资源键会保留旧色；
- 菜单已固定白底黑字，浅色任务栏 / 深色任务栏都不随系统变化；
- 折叠组展开状态不持久化，重开设置窗恢复全部展开；
- 未做 ARM64 实机与外部插件二进制回归。

---

## 74. v2.40.0（设置窗收口，未合并 main）

### 背景

2.39 已经让设置页有暗/亮两套 Endfield 调色板，但仍保留 Windows 普通标题栏；卡片标题栏整条可拖，
用户希望只让左侧六点抓手拖动，并且拖动时看到卡片跟随；热键卡片组还是平铺标题；
滑块与复选框仍是系统默认模板；旧“上移 / 下移”菜单也没套新样式。

### 改动

1. **无边框设置窗**：`WindowStyle=None` + `WindowChrome`，去掉系统标题栏；
   顶部自绘栏负责拖动、双击最大化 / 还原、最小化、关闭，并与 Endfield 头部视觉融合。
2. **卡片拖动**：只有左侧六点图标启动拖拽，标题栏空白仍点击展开 / 折叠；
   新增 `CardDragAdorner`，拖动时用当前卡片的 VisualBrush 半透明跟随鼠标，
   到目标卡片上松手后由 `CardListDrop` 重排。
3. **热键分组**：全局热键保持一个折叠组；卡片模块的热键从全局组里提出来，
   按 `ICardHotkeySource` 模块分别生成“媒体卡片 / AI 对话卡片”等折叠组。
4. **滑块 / 复选框**：新增 Endfield 风格模板；滑块为 4px 轨道 + 黄色方头，
   复选框为 15px 方框 + 黄色选中底/勾，颜色全部走 DynamicResource，暗/亮主题同步。
5. **旧菜单清理**：添加卡片、上移/下移、托盘、卡片右键菜单全部套 `HudMenuStyle`；
   菜单固定白底黑字、浅色边框和浅灰 hover。
6. **暗色按钮文字**：主行动按钮 Foreground 改走 `AccentText`，暗色主题下“保存并应用”为暗字。
7. **主题文件**：`ThemeMotion` 增加 `pulseThickness` / `scanlineThickness`，
   导出/解析/范围校验与 `StyleSettings` 双向同步。
8. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 manifest 统一 2.40.0。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0、失败项 0**；
- `--screenshot-settings`：暗/亮两套、无边框标题栏、滑块/复选框、热键分组均出图；
- `--screenshot-station`：M3 下缘条/左缘条保持；
- `--smoke 3 --smoke-visible`：托盘/卡片菜单与无边框窗口正常创建；
- `dotnet format style/whitespace --verify-no-changes`：0 / 0。

### 风险 / 未验证

- 拖动跟随层依赖 `AdornerLayer`，若宿主窗口模板未来去掉 `AdornerDecorator`，需要补回；
- 无边框窗口最大化后的任务栏边界按 WindowChrome 默认行为处理，未在混合 DPI/多屏逐项目视；
- 旧菜单已统一，但 MessageBox 仍由系统绘制；
- 未做 ARM64 实机与外部插件二进制回归。

---

## 75. v2.41.0（设置窗圆角与交互补完，未合并 main）

### 背景

2.40.0 已去掉系统标题栏，但还有几处体验断点：暗色“保存并应用”仍是亮黄底；右键菜单文字被全局
`TextBlock` 样式染成白色，叠在白底菜单上；卡片拖动跟随层是展开态整卡，且没有让位反馈；
等高线 1.0x 仍是 4 秒一个周期；主题预览衬底固定；滑入方向不能跟随整叠对齐；
设置窗四角仍是直角；滑块、菜单与卡片圆角还没有完全对齐 EndfieldDesign 的“工业编辑风”。

### 改动

1. **等高线周期**：相位推进基准 `ContourBasePeriodMs = 10000`，1.0x = 10 秒 / 周期，
   2.0x = 5 秒、0.5x = 20 秒；`StyleSettings.ContourPeriodSeconds` 与自检共用同一公式，
   设置页提示改为“1.0 = 10 秒一个形变周期”。
2. **设置窗圆角**：`AllowsTransparency=True` + 独立 `WindowShadow` 阴影层 + 12px `WindowFrame`，
   内容层按 11px 几何裁切；最大化时自动收掉 14px 外边距、阴影与圆角。另调用
   `DWMWA_WINDOW_CORNER_PREFERENCE` 作为 Windows 11 系统级兜底。
3. **对照 EndfieldDesign**：窗顶加 2px 信号条；设置卡圆角从 10px 收到 8px；菜单圆角 4px、
   高亮项左侧加 3px 信号黄竖条；版本号改等宽字体；滑块改为 16×20px 方头 + 中央墨色刻线。
4. **主题预览底色**：`Behavior.SettingsPreviewBg`（默认 `#0B1020`）持久化；
   「外观 → 主题」新增色值输入、取色与重置，非法值在 `Settings.Normalize` 回落并记日志。
5. **滑入跟随对齐**：`Settings.NormalizeCardSlide` 新增 `Follow`；设置页下拉新增「跟随对齐」；
   `OverlayWindow.ResolveSlideDirection` 取 `OverlaySurface.ResolvedCardAlignment`，
   呼出与消失都按整叠最终左 / 右方向滑动。
6. **菜单明暗**：`HudMenuStyle.Apply(menu, dark)` 把白底黑字 / 黑底白字写进菜单自己的资源字典，
   不污染 Application；`HudContextMenu` 模板在 Popup 内加局部 `TextBlock` 样式，
   修复全局白色文字造成的“白底白字”。
7. **暗色主按钮**：新增 `PrimaryBg / PrimaryText / PrimaryBorder / PrimaryHover / PrimaryPressed`；
   暗色为黑底信号黄字 + 黄边，亮色仍是黄底黑字。滑块轨道新增 `SliderTrack` 令牌。
8. **卡片拖动**：跟随层改为标题栏位图快照（折叠态）；源卡 110ms 淡出 + 140ms 收成标题栏；
   目标区其它卡片按 `CardMotion.LayoutDurationMs` 平移让位；`DragLeave` / 取消统一复位；
   `CardListDrop` 用插入下标而不是松手时命中的卡片，避免让位后目标漂移。
9. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.41.0。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0**（含 10 秒周期、`Follow`、预览底色回落、菜单明暗对比断言）；
- `--screenshot-settings` 暗 / 亮两套：圆角、投影、信号条、深底保存按钮、滑块刻线均出图；
- `dotnet format style --verify-no-changes`：**0**；
- `dotnet format whitespace --verify-no-changes`：**0**；
- `--smoke 3 --smoke-visible`：**退出码 0**；
- 拖动跟随 / 让位属于真实鼠标交互路径，未做真人拖拽录屏；代码路径已编译、自检覆盖归一化与菜单，
  但 DragOver 的插入下标与平移动画仍需一次手动拖拽确认。

### 风险 / 未验证

- `AllowsTransparency=True` + `WindowChrome` 在最大化 / 混合 DPI / 多屏下的边界未逐项实测；
  圆角由透明窗 + 内层 12px 边框与几何裁切保证，DWM 圆角只是 Windows 11 的额外兜底。
- 拖动时源卡会临时收成标题栏，松手后按原展开状态重建；若用户希望拖动后保持折叠，需要再改。
- 菜单明暗只覆盖设置窗自己的“添加卡片 / 上移下移”菜单；TextBox 系统剪贴板菜单仍由 Windows 绘制。
- 未做 ARM64 实机与外部插件二进制回归。

---

## 76. v2.42.0（菜单修复、去透明外框与粒子聚字，未合并 main）

### 背景

2.41.0 的菜单虽然写了局部 `TextBlock` 样式，但实际 Popup 里由 `ContentPresenter` 生成的文字仍被全局
`TextBlock` 样式染成浅色，用户截图仍是“白底浅字”；设置窗为了阴影保留了 14px 透明外边距，
看起来像一圈多余的空框；`samples/ParticleToText` 的粒子聚字效果还没有进入应用。

### 改动

1. **菜单文字修复**：`HudMenuStyle` 在菜单项加入 `ItemCollection` 时，就把字符串标题换成
   带本地 `MenuText` 的 `TextBlock`，并递归处理自定义标题树；`Opened` / `LayoutUpdated`
   再遍历一次 Popup 视觉树兜底。快捷键的 `MenuMuted`、图标的 `Accent` 等显式颜色保留，
   白底黑字 / 黑底白字不再依赖模板资源作用域。
2. **移除透明外框**：删除 `WindowShadow` 和 14px 外边距 / 阴影层，`WindowFrame` 直接铺满窗口；
   圆角保留 12px，由透明窗 + 内层几何裁切实现。最大化时圆角归零、裁切取消。
3. **粒子聚字**：新增 `src/Ui/ParticleTextLayer.cs`，把 `TextCanvas` 快照采样成点集，
   粒子从文字外侧收拢，收敛后淡回真实文字并停表。只挂在 `OverlaySurface` 的文字层上。
4. **触发条件**：`Style.TextEffect = None / Particle`，设置项在「外观 → 动效 → 文字动效」；
   只对 `infotext` 卡生效。用“文字骨架”（数字归一成 `#`）判断是否重播：指标 / 时钟数字刷新不重播，
   预设、星期、按键名等真实文字变化才播放；启动打字动画（光标逐字）不播放。
5. **性能**：粒子数按文字面积夹在 350–1800，采样步长按面积自适应 1–3px，30fps，
   约 1.05 秒后淡出并停表；减少动效 / 截图 / Off 档一律不启动。实测系统信息卡 390 点、
   采样约 2ms；小卡受实际笔画像素限制保持 60–103 点。
6. **主题文件**：`appearance.motion.textEffect` 读写与校验同步；旧主题缺该字段保持 `None`。
7. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.42.0。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0**（新增文字动效归一化与骨架断言）；
- `dotnet format style/whitespace --verify-no-changes`：**0 / 0**；
- `--screenshot-settings` 暗 / 亮：确认 14px 透明外框已移除、圆角仍在、粒子选项出现在动效组；
- 临时把 `TextEffect` 设为 `Particle` 跑 `--smoke 4 --smoke-visible`：日志出现
  `粒子文字启动：390 点 / 195×40 DIP / 采样 2.0 ms`，退出码 0；跑完已恢复原设置；
- 菜单文字修复由自检直接验证：字符串标题加入集合后已是带本地前景色的 `TextBlock`，
  自定义 StackPanel 标题里的普通文字也已写入本地前景色、图标保留金色；未单独做菜单录屏。

### 风险 / 未验证

- 粒子层是 UI 线程 30fps 的短片（约 1 秒），未在 4K/高 DPI 多屏逐项录屏；点数与采样步长已按面积限制。
- `Particle` 只在文字骨架变化时播放，因此时钟 / 指标的数字刷新不会看到粒子；这是性能取舍。
- 菜单修复先用集合回调改写标题，再用 `Opened` / `LayoutUpdated` 兜底；若某个菜单在打开后才动态
  加视觉子元素且绕过 `ItemCollection`，仍可能漏一次，需要再补遍历。
- 未做 ARM64 实机与外部插件二进制回归。

---

## 77. v2.43.0（滚动条、粒子参数与富内容样式，未合并 main）

### 背景

设置页右侧滚动条仍是 Windows 原版；粒子聚字只有固定参数、默认随机配对，文字变化时整句重新散开，
而且收敛后还要等约 1 秒才切成清晰文字；文字没有独立颜色设置；富内容卡的文字没有跟随描边、加粗、行高；
工作区还有三套示例工程和若干文档既没提交也没排除。

### 改动

1. **设置页滚动条**：`Theme.xaml` 增加全局 `ScrollBar` 模板（竖直 / 水平 8px、圆角滑块、
   悬停/拖动变亮），新增 `Scrollbar` / `ScrollbarHot` 明暗令牌；不显示系统箭头。
2. **粒子颜色与文字颜色**：`Style.Foreground` 默认改为 `#FFFFFF`，设置页从「背景 → 前景色」
   移到「文字 → 文字颜色」；粒子颜色改为跟随该颜色，不再固定用强调色。
3. **粒子参数**：新增 `TextParticleSize`（0.8–4px）、`TextParticleCount`（200–3000）、
   `TextParticleSpeed`（0.2–4×）、`TextParticleNearest`（默认开）、`TextParticleGeometry`
   （轮廓采样）；全部在「文字动效 = 粒子聚字」时才显示，受减少动效 / Off 档禁用。
4. **就近分配与持久粒子池**：`ParticleTextLayer` 跨播放保留粒子位置；默认按 x 排序做近似最近邻配对，
   只改一个字符时大部分粒子留在原笔画附近；新增粒子从旧质点附近起步，不整句重新散开。
5. **瞬时凝固**：去掉 1.05 秒粒子等待和 170ms 淡出；速度决定收敛时间（约 0.7 秒 / 倍速，夹在
   160–2800ms），到点直接切回清晰文字并停表。
6. **几何采样**：开启后先取字形 alpha 边界点，再在不足目标数时补填充点；对图标 / 键帽混排也有效。
7. **富内容样式关联**：新增 `CardTextStyle`，给 CLI / 对话 / 媒体 / 中转站补：
   描边（0 偏移柔和阴影）、加粗、行高；CLI 正文补 `TextAlignment`；`CardHeader` 标题跟 `Bold`；
   中转站重建列表后重新套用，CLI 新记录在 `AddText` 时套用；宿主 `EnsureContent`
   在首次创建富内容后也补一次，首帧即生效。
8. **有意不覆盖**：CLI 等宽终端字体、`MonoReadouts`、图标倍率、富内容的结构性布局对齐不强行套正文设置；
   这些在富内容里由各自控件承担语义。
9. **仓库清理**：`.gitignore` 排除 `samples/ParticleToText/`、`samples/EndfieldDesign/`、
   `samples/ContourLine/`；补齐并提交 `docs/UI/endfield-aic.md`、`endfield-old.md`、`liquid_glass.md`、
   `docs/lyrics-research.md`、`docs/superpowers/`；修复 `.gitignore` 内的损坏注释。
10. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.43.0。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0**（新增富内容描边/加粗/行高加撤断言、粒子字段归一化）；
- `dotnet format style/whitespace --verify-no-changes`：**0 / 0**；
- `--smoke 3 --smoke-visible`：**0**；临时 `TextEffect=Particle` 时日志出现
  `粒子文字启动：626 点 / 195×40 DIP / 填充采样 / 就近配对 / 采样 4.4 ms`；
- 设置页暗色滚动条像素采样为 `#3A4145`，不是系统样式；粒子参数面板在选中粒子时展开；
- 未做富内容描边/粒子动画的逐帧录屏；行为由自检和真实冒烟日志覆盖。

### 风险 / 未验证

- 几何采样是**光栅轮廓采样**，不是矢量字形轮廓；对混排图标/键帽更稳，但笔画边缘会比矢量采样略糙。
- 富内容描边用 0 偏移 DropShadow 近似，极细笔画或高 DPI 下可能偏柔。
- 粒子持久位置只存在当前卡片实例内；重建卡片后从外侧重新聚拢一次。
- 未做 ARM64 实机与外部插件二进制回归。

---

## 78. v2.43.1（粒子凝固与启动动画互斥，未合并 main）

### 背景

2.43.0 的瞬时凝固有一个计时错误：粒子层每帧 `_clock.Restart()` 后又用它的经过时间判断是否到点，
凝固条件永远不成立，粒子层会一直盖住画布；表现为开启粒子后时钟秒数停在旧值、末排只显示一半。
另外粒子仍用弹簧速度项，文字变化时有惯性；启动打字动画与粒子只在 `cursor` 分支上“错开”，并没有真正互斥。

### 改动

1. **凝固计时**：新增独立的 `_settleElapsedMs` 累加本帧时长，不再依赖每帧重启的 stopwatch；
   收敛时间改为 `220 / 速度`，夹在 80–1000ms；到点切回 `TextCanvas` 并停表。
2. **无惯性**：去掉速度 / 刚度 / 阻尼数组，粒子位置按 `1 - exp(-24 × 速度 × dt)` 指数逼近目标，
   不冲过头；距离小于 0.6px 直接吸附。文字变化时保留粒子位置并重新配对，不会整句甩开。
3. **末排重采样**：首次布局未完成就采样会漏掉最后一行；画布 `SizeChanged` 后按新尺寸重新采样，
   采样位图宽高各多取 1px，避免末排字落在位图边缘外。粒子层不再额外 `ClipToBounds`。
4. **打字动画互斥**：`CardMotion.ParticleTextEnabled` 统一判断；粒子启用时 `OverlayIntro.Begin`
   整段跳过启动打字动画，`cursor` 逐字刷新也会停掉粒子。设置页在粒子**实际生效**时收起
   「启动时播放打字动画」和欢迎语 / 速度参数，切回“无”或减少动效关闭粒子后恢复。
5. **骨架归一化**：数字串（含小数 / 千分位）折叠成单个 `#`，速率单位 `B/s` / `KB/s` / `MB/s` / `GB/s`
   归一到 `/s`；指标卡不再因数值位数或空闲网络单位抖动反复重播，时钟秒数刷新也不会触发粒子。
6. **去掉 1.2 秒重播节流**：文字骨架变化立即重新配对；粒子池跨播放保留，连续变化只换目标。
7. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.43.1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；
- `--selftest`：**退出码 0**；
- 真实 `--smoke 14 --smoke-visible`：临时诊断日志显示 `粒子文字凝固：234 ms / 383 点`，
  三张启动卡在约 234ms 后切回清晰文字；打开粒子时日志明确记录
  `粒子聚字已启用，跳过启动打字动画`；
- 第 11 秒与第 13 秒的桌面抓图时钟分别为 `10:55:54`、`10:55:56`，秒数正常推进；
  时钟卡末行 `星期四 1:32` 完整显示；
- 设置页截图确认选中粒子后「启动时播放打字动画」与欢迎语参数收起，粒子参数面板展开；
  减少动效开启时粒子不生效，打字动画入口恢复，二者判断一致；
- 15 秒粒子 smoke 中，真实内容只各播放一次，不再出现指标卡每约 625ms 重播；
  自检新增断言覆盖位数变化、秒数刷新、速率单位切换都不改变骨架。

### 风险 / 未验证

- 相邻粒子目标仍按 x 排序近似配对，不是全局欧氏最近邻；极端密集字形下可能有个别错配。
- 指标卡的网络速率跨单位 / 位数变化时骨架仍会变化，可能触发一次粒子重播；这是文字宽度真实变化，
  不属于秒数刷新。
- 未做 ARM64 实机与外部插件二进制回归。

---

## 79. v2.43.2（粒子持续触发、按键裁切与显隐横移，未合并 main）

### 背景

2.43.1 的粒子只在“文字骨架”变化时触发，而骨架把数字与速率单位都归一，导致性能卡和时钟首帧后一直是普通文字；
按键卡的键帽墨迹接近画布底边，粒子目标中心落在图层外，末排粒子只露出上半格；
粒子首次出现仍从外圈起步、新增粒子从质心附近出现，与“直接前往目标点”的预期不符；
右侧整叠在整体显隐时会按最新卡片宽度重算 X，即使用户选择“无 / 左侧 / 右侧”，也能看到整排向右移动。

### 改动

1. **持续触发**：`MaybePlayParticle` 不再按 `TextSkeleton` 过滤，任何真实文字变化都会排队播放；
   指标卡 120ms 刷新一次，按卡片 800ms 限频，时钟（1000ms）与按键卡不限频。
   修正旧动画结束清 `_version/_pending` 会取消刚排入的新播放的竞态。
2. **不聚拢、不散开**：首帧与新增粒子在 `ApplyTargets` 中直接落在目标点；
   已有粒子保留上次位置，文字变化时只改目标，按指数逼近直线前往，不冲过头。
3. **按键末排**：`ClampTarget` 按粒子半径把目标中心夹在图层内；
   键帽画布高 20、粒子 maxY 从 20.5 夹到 18.9，末排方块不再被窗口裁掉一半。
4. **显隐横移**：右对齐改为固定右边缘；显隐动画期间保留每张卡已有的 X，只重算 Y；
   锚点 / 对齐 / 卡片数量变化才重新取右边缘，拖动结束以被抓卡片右边缘为新锚点。
   日志验证隐藏与再次显示的目标 X 完全一致（1191→1191、1306→1306、954→954）。
   同时修正“无”方向退场时 Y 写成负值、与呼出同向上缩的问题，退场改为向下。
5. **新 logo**：从 `assets/MirrorpondHUDLogo.svg` 生成黑 / 白 / 终末地黄三套 ICO，
   16/20px 用“前卡片 + 两条文字线”简化字形，24/32px 加一道涟漪，40px 起用完整母版；
   暗色设置标题栏用黄色，浅色用黑色，托盘按任务栏明暗用黑 / 白。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.43.2。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；`--selftest`：**退出码 0**；
- 16 秒粒子 smoke：时钟卡约每秒重播、指标卡约 0.8 秒重播，不再只有首帧；
  按键卡 107×20 / 295 点，目标最大 y=19.5（粒子大小 1.0），未越过 20 高图层；
- 显隐诊断日志：设置 `Left`、`dx=-2`，隐藏与显示目标 X 一致，整叠不再重排横移；
- 设置页截图：暗色标题栏黄色 logo、浅色黑色 logo 均正常；ICO 含 16–256 共 9 帧。

### 风险 / 未验证

- 指标卡每约 0.8 秒隐藏文字 220ms 做粒子收敛；若觉得频繁，可后续把限频做成设置项。
- 右对齐在显隐期间保留 X，内容宽度变化时卡片向左长；下一次非动画布局才会重新对齐右边缘。
- 粒子配对仍是按 x 排序的近似最近邻；首帧直接落在目标点，不再有从外圈聚拢的入场动画。
- 未做 ARM64 实机与外部插件二进制回归。

---

## 80. v2.44.0（逐字粒子、拖拽限位与设置窗重构，未合并 main）

### 背景

2.43.2 仍然把整块文字交给粒子层：未变化字符也会被遮住，粒子态与普通文字有内外边距差，视觉割裂；
一个变化数字会采到整行 200 个目标；右侧拖拽把“整叠左锚点”当成卡片左边缘，宽卡靠近屏幕右边会被拉回中部；
设置窗仍是顶部标题栏 + Tab 页 + 底栏结构，和参考稿的双栏一体化不一致；ICO 各尺寸用了不同笔画简化版，
小尺寸与最大尺寸外观不同。

### 改动

1. **逐字粒子**：`OverlaySurface.ChangedIndices` 等长逐字比较、增删用公共前后缀；只把变化字符
   放进 `TextCanvas.SetHiddenChars`，未变字符继续正常绘制。粒子目标只采变化字符。
2. **精确采样**：`TextCanvas.DrawForParticles` 直接把“只含变化字符”的内容画进 `DrawingVisual`，
   再由 `RenderTargetBitmap` 采集；不再依赖可视树缓存，也不会再带上画布 Margin。
   时钟只改秒末位时，目标数从固定 200 降到 37–51 点。
3. **直接位移**：首帧粒子池直接落在目标点，不遮文字；之后旧粒子保留位置、直接前往新目标。
   首帧不播可见动画，下一次变化才开始位移；指标卡仍按 800ms 限频。
4. **拖拽限位**：`ClampAnchorToWorkArea` 改为按被抓卡片的实际矩形夹取，再回写整叠锚点；
   右对齐宽卡拖到屏幕右边时保留至少 80px 可见，不再被锚点夹回中部。
5. **设置窗重构**：去掉顶部标题栏与底栏色带，改为左品牌/导航/明暗、右内容/悬浮操作的双栏；
   分隔线上下留白；窗口圆角 12→22；最小化 / 退出改为自绘灰色圆钮；明暗切换移到底部，
   图标随模式在月亮 / 太阳间切换；保存 / 关闭 / 恢复默认浮在内容右下。
6. **图标**：三套 ICO 的所有尺寸统一使用完整母版，不再按尺寸换简化笔画；设置标题栏用 256px PNG
   （暗色黄、浅色黑），托盘仍按任务栏明暗用黑 / 白。
7. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.44.0。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；`--selftest`：**退出码 0**；
- 粒子日志：时钟单数字变化 37–51 点、指标多数字变化约 900 点；连续帧确认未变文字正常、
  变化数字由粒子替代且位置与普通文字重合；
- 显隐 X 保持与拖拽日志：设置 `Left`、`dx=-2`；真实鼠标拖拽可跨到右侧显示器并记录新锚点；
- 设置页暗 / 亮截图：双栏、黄色选中块、底部月亮/太阳、悬浮按钮、22px 圆角均正常；
- ICO 三套均含 16–256 共 9 帧，外观与最大尺寸一致；设置标题栏使用 256px PNG。
- 独立审阅复核：遮罩所有权、pending 保护、早退恢复、CRLF 归一、右边缘补齐均通过；
  审阅指出的“拆分 run 基线重复叠加”已修（改为传行顶坐标），并重新跑构建 / 自检。

### 风险 / 未验证

- 逐字遮罩按 run 拆分绘制，复杂连字/字距在极少数中英混排下可能有一像素内差异。
- 指标卡多个数字同时变化时仍接近整行粒子；这是内容确实变化的预期。
- 右对齐显隐期间保留 X，内容宽度变化时卡片向左长；下一次非动画布局才重新对齐右边缘。
- 粒子配对仍是按 x 排序近似最近邻，不是全局欧氏最近邻；未做 ARM64 实机回归。

---

## 81. v2.44.1（设置窗细节与浅色图标，未合并 main）

### 背景

2.44.0 的双栏设置窗还有一批视觉/交互问题：选中导航项被 hover 灰覆盖；窗口圆钮仍是灰色而不是“恢复默认”的次按钮配色；
右侧滚动条贴边、端角不满圆；分隔线偏短；暗色“保存并应用”是黑底黄字；左栏偏宽；
窗口顶部不能可靠拖动；四角有透明边框感。黄色 ICO 还有一条黑色填充弧线，浅色模式缺少专属彩色图标。

### 改动

1. **导航 hover**：选中项增加 `IsMouseOver + IsSelected` 多条件触发器，保持黄色填充并把 Bg 强制透明；
   hover 仅提高填充透明度，不再出现浅灰覆盖。
2. **窗口按钮**：最小化 / 退出圆钮改用 `CardBg` + `BorderSoft` + `TextPrimary`，与“恢复默认”同款；
   悬停 / 按下用通用 HoverBg / PressedBg。
3. **滚动条**：宽/高 8→10，滑块圆角 4→5、内缩 2px；右栏 `Tabs` 再留 12px，滚动条不再直接贴窗口边。
   2.44.2 又补修了 `MinWidth=24` 把竖向滑块横向撑宽、右半边被裁成直角的问题。
4. **分隔线**：上下留白 92→64，线更长；左栏宽度 248→220，分隔线同步到 220。
5. **保存按钮**：暗色主题 `PrimaryBg` 改为终末地黄、`PrimaryText` 改黑、悬停/按下用亮/暗黄；
   按钮整块黄色、文字黑色。
6. **窗口拖动 / 圆角**：`WindowChrome.CaptionHeight=60`，顶部整条可拖动；两个圆钮标记
   `IsHitTestVisibleInChrome=True` 保持可点击；`WindowChrome.CornerRadius=22`，去掉 `WindowFrame` 1px 边框，
   消除四角外的透明边框感。
7. **图标**：黄色弧线变黑是浏览器把开放路径按默认黑色填充导致；渲染时加 `path{fill:transparent!important}`，
   重新生成黑 / 白 / 黄三套 ICO（所有尺寸同一母版）；新增“黑色主体 + 黄色涟漪”的浅色模式
   [MirrorpondHUDLogoDeepYellow.ico](../../assets/MirrorpondHUDLogoDeepYellow.ico) / PNG，浅色设置标题栏使用它。
8. **多显示器拖拽**：`ClampAnchorToWorkArea` 之前读 `slot.Dialog.Overlay.X/Y`，拖动中它仍是旧锚点；
   多屏时旧坐标属于另一块屏，导致夹取算错、卡片回弹。现在由 `OnCardMoved` 把按目标屏
   `WorkLeft/WorkTop` 反算出的真实落点传入，再按卡片矩形夹取。
9. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.44.1。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；`--selftest`：**0**；格式/空白门禁 **0/0**；
- 暗 / 浅设置截图：选中导航保持黄色、圆钮与次按钮同色、保存按钮整块黄色黑字、滚动条内缩圆角、
  分隔线加长、左栏收窄、四角无边框光晕；
- 图标像素检查：`logo-yellow.png` 不再含不透明黑色像素；浅色图标为黑主体 + 黄涟漪；
- 顶部 60px 由 WindowChrome 作为 caption，圆钮单独标记可点击。

### 风险 / 未验证

- Windows 10 上 `WindowChrome.CornerRadius` 可能被忽略，透明圆角仍由 WPF 自身裁剪；未做 Win10 实机。
- 顶部 60px caption 会占用右栏内容最上方约 8px，不影响现有首行控件。
- 未做 ARM64 实机回归。

---

## 82. v2.44.2（品牌图标与设置窗收尾，未合并 main）

### 背景

2.44.1 之后仍有四个可见问题：手工修正颜色的 SVG 没有被应用，设置页仍读旧 PNG；
竖向滚动条右侧两角是直角；暗色“保存并应用”文字仍是浅色；窗口内层 22px 圆角外还有一圈
半径不同的系统阴影，中间夹着透明缝隙。

### 改动

1. **品牌图标**：`MirrorpondHUDLogoYellow.svg` / `MirrorpondHUDLogoDeepYellow.svg` 是内嵌 PNG 的
   Affinity 导出。新增 `tools/make_brand_icons.py`，直接提取内嵌 PNG，居中成正方形后生成
   256px PNG 与 16/20/24/32/40/48/64/128/256 九档 ICO；不再经过会重新带回画板留白的 SVG 渲染。
   暗色标题栏 / 窗口图标用纯黄 `#F2E900`，亮色用深黄 `#B7A400`；`ApplicationIcon` 改为纯黄版。
2. **滚动条**：竖向滑块之前同时带 `MinWidth=24 MinHeight=24`，`MinWidth` 把 10px 宽的轨道
   撑到 24px，右半边被 ScrollBar 裁掉，圆角只剩左侧。改为方向触发器：纵向只设 `MinHeight`，
   横向只设 `MinWidth`；四角都保留 5px 圆角。
3. **主按钮文字**：隐式 `TextBlock` 样式把前景色固定成 `TextPrimary`，`ContentPresenter` 为字符串
   生成的 TextBlock 也吃这条样式，所以 `PrimaryButton.Foreground` 没生效。模板改为显式 TextBlock，
   直接 `TemplateBinding Foreground`；暗色按钮现在整块黄、文字 `#111111`。
4. **窗口外圈**：透明分层窗口的圆角由内层 Border + `FrameContent.Clip` 负责；DWM 又按自己的半径
   画系统圆角/阴影，两层半径不同就露出第二圈。`OnSourceInitialized` 现在把
   `DWMWA_WINDOW_CORNER_PREFERENCE` 设为 `DONOTROUND`，并把 `DWMWA_NCRENDERING_POLICY` 设为
   `DWMNCRP_DISABLED`；系统非客户区边框和阴影不再绘制，`WindowChrome` 仍负责拖动 / 缩放命中。
5. **资源清理**：删除被替代的 `logo-yellow.png`、`logo-lightmode.png`、`logo-lightmode.ico`、
   `logo-endfield.ico`；新增三张 SVG（黑版由旧文件更名）+ 两张 PNG + 两个 ICO。
6. **版本**：宿主 / Contracts / UiKit / 6 个插件工程与 6 个 manifest 统一 2.44.2。

### 验证

- `dotnet build -c Release`：**0 警告 0 错误**；`--selftest`：**0**；格式 / 空白门禁 **0 / 0**。
- 暗 / 浅 `--screenshot-settings`：滚动条四角均为圆角；暗色保存按钮文字为黑色；两张新 Logo
  颜色分别为 `#F2E900` 与 `#B7A400`，无黑色残线。
- 实际窗口 DWM 查询：`DWMWA_NCRENDERING_ENABLED=0`，`DWMWA_EXTENDED_FRAME_BOUNDS` 与
  `GetWindowRect` 四边差均为 0，说明系统阴影/非客户区边框已关闭。
- ICO 帧检查：两个 ICO 均含 9 档尺寸，PNG 的透明边界为 `(0, 9, 256, 247)`。

### 风险 / 未验证

- 设置窗是 WPF 分层窗口，GDI `CopyFromScreen` 抓不到它的内容；阴影消失是用 DWM 属性验证的，
  没有拿到桌面合成后的像素截图。
- 关闭 DWM 非客户区渲染后，窗口缩放仍依赖 `WindowChrome` 的 `WM_NCHITTEST`；未做 Win10 实机回归。
- 新 ICO 由 735×671 的位图母版缩放，16px 档仍是位图缩放而非手工像素对齐；与原三套图标保持同一策略。

---

## 83. 不在版本里的东西

- 验收脚本、样张与测量脚本都在仓库外维护，**没有提交**。
- 发布：`main` 与标签已推送到 [github.com/CRITTIof/MirrorpondHUD](https://github.com/CRITTIof/MirrorpondHUD)；
  [v2.9.2 Release](https://github.com/CRITTIof/MirrorpondHUD/releases/tag/v2.9.2) 只有两个附件
  （`MirrorpondHUD-x64-requires-dotnet.exe`、`MirrorpondHUD-arm64-requires-dotnet.exe`，均需 .NET 8 桌面运行时，已自签名）；
  更早的 Release 正文与附件保留原样，v2.4.0 的 Release 已删除（tag `v2.4.0` 保留，历史仍可检出）。
- 仓库追踪的文件共 228 个（v2.21.0 时 174 个；2.23.0 结构性拆分 +20，2.24.0 +7，2.25.0 新增 CardMotion +1，2.27.0 新增 PerformanceProbe / 性能基线 +2，2.29.0 新增 ScreenGeometry +1、删除 CardDefaults / InfoTextDefaults −2，2.30.0 新增两套终末地主题 +2、docs/UI 三篇 +3，2.31.0 新增 M7/M8 实现记录 +1，2.32.0 新增等高线核心 +7，2.33.0 新增等高线几何构建器 +1，2.34.0 新增构建治理三件 +3，2.35.0 新增 M2–M8 实现记录 +1，2.36.0 新增 `EndfieldStyleSettings` / `EndfieldVisuals` / `StationDisplayMode` / `SettingsWindow.Endfield` +4），`bin/` `obj/` `publish/` `certs/`、`settings.json` / 日志、探针与一次性 PoC 工程都在 `.gitignore` 里，没有被追踪。

## 84. 已知代价（跨版本）

- 桌面亚克力为了不拍到自己，会把卡片排除在截屏之外 —— 这个模式下截图 / 录屏里**看不到卡片**，观感只能靠肉眼与离屏渲染验证。
- 兼容实现每帧对身后窗口做 `PrintWindow`，拖动时最多 ~21 帧/秒；要更高只能走桌面亚克力（DXGI）。
- CLI 面板宽度不再按文字长度自动量宽（这是 2.4.5 的取舍：两块面板共用一套尺寸）。
- 图标默认值从 1.45 改到 1.15，更早版本的旧配置会被迁移一次（2.14.7 起迁移层已删除，此条只适用于 2.14.6 及之前）；想更小 / 更大可在「外观 → 图标字号」调。
