# AGENTS.md — AI 编码代理工作指南

## 1. 项目

- **MirrorpondHUD（镜潭一览）**：.NET 8 / WPF 桌面顶层卡片叠层，卡片（指标、时钟、按键、命令行、AI、媒体、文件中转站）统一由设置窗管理，默认鼠标穿透。
- 只跑 Windows 10/11；x64 + ARM64；多处 P/Invoke（DWM、DXGI、winmm、user32/gdi32）。
- **零第三方依赖**：生产代码不引入 NuGet，JSON / 原生互操作全手写。
- UI、注释、日志、提示一律简体中文。
- **开发阶段：以最终效果优先**，不为旧版配置/ABI 做兼容垫片；会破坏旧格式的改动直接改并同步文档。
- 本项目使用Apache 2.0协议。

## 2. 构建与验证

```bat
dotnet build -c Release                                  :: 必须 0 警告 0 错误
bin\Release\MirrorpondHUD.exe --selftest                 :: 退出码 = 失败领域数，必须 0
bin\Release\MirrorpondHUD.exe --selftest --isolated      :: 临时配置、跳过输入注入
dotnet run --project tests\TestRunner\TestRunner.csproj -c Release  :: 纯逻辑单测
run.bat / build.bat / publish.bat                        :: 运行 / 构建 / 发布
```

- 测试工程用 xunit（仅测试期依赖，fresh clone 需 `dotnet restore`；生产代码仍零 NuGet），说明见 `tests\README.md`。
- 配置与日志在 `bin\Release\`：`settings.json`、`mirrorpond.log`，排查先看这两处。
- UI 自查：`--screenshot-cards|--screenshot-settings|--screenshot-widgets|--screenshot-dialog <路径>`。
- `--selftest` / `--screenshot` 是立即模式：已有实例时**退出 2**，不伪造绿灯；并行跑多个会撞单实例互斥体，需串行。
- **改完代码必须 build + 至少一次 `--selftest --isolated`**；动了存储/解析/主题/契约/UI 按需加断言或截图。

门禁：
- `global.json` 固定 SDK **8.0.4xx**；`TreatWarningsAsErrors` + `EnforceCodeStyleInBuild` + `AnalysisLevel=latest`。`IDE0090` 在 `.editorconfig` 显式降为 suggestion。
- 空 catch 棘轮：`tools/check-empty-catches.ps1` 对比 `tools/empty-catch-baseline.txt`，只降不升。
- 静默 catch 棘轮（同一脚本）：catch 体非空却既无 `Log.`/`Trace.`/`Debug.`/`throw`/`LastError`/`.Message`，也无 `// allow-silent-catch: 原因` → 计入 `tools/silent-catch-baseline.txt`，只降不升。
- 设置页控件棘轮：`tools/check-settings-controls.ps1` 对比 `tools/settings-control-baseline.txt`，CI 与本地都要跑。
- `publish.bat` 不删除 `bin/obj` 用户数据、不经 `%TEMP%` 中转；实例运行时明确报错退出。

## 3. 程序集边界（最容易踩坑）

| 路径 | 程序集 | 说明 |
| --- | --- | --- |
| 其余 `src/**` | `MirrorpondHUD`（WinExe） | App、Ui、Core、Cards 加载器、Metrics |
| `src/Contracts/**` | `MirrorpondHUD.Contracts` | Settings、Json、Log、ConfigStore 契约、ICard* 接口 |
| `src/UiKit/**` | `MirrorpondHUD.UiKit` | 主题化控件 + Media + HudDialog |
| `src/Plugins/<Name>/**` | 各自 `MirrorpondHUD.Cards.<Name>.csproj` | 9 张内置卡本身就是运行时 DLL 插件 |
| `tests/**` | 测试 | 不编进宿主 |

- Contracts 不得反向引用宿主/UiKit/插件。
- 插件经影子复制 + 自定义 ALC 加载：**无热重载**，改完重启进程；宿主代码不得 `using` 插件类型。
- 跨边界共用代码放 Contracts（数据/契约）或 UiKit（控件/媒体）。

## 4. 代码风格与红线

- 新代码用现代 C#：file-scoped namespace、表达式体、插值、`is null`、`new()`、`out var`；不强制重排旧文件。
- `Nullable=disable`、`ImplicitUsings=disable`；usings 手写；`_camelCase` 私有字段、PascalCase 公开字段。
- 注释写**为什么**（设计动机、失败路径、历史评审编号），中文。
- UI 颜色/字号必须走 `StyleSettings` + `ThemeResolver` 令牌，禁止硬编码颜色常量。

**不得改动：**
1. 序列化 DTO（Contracts 公共字段、`PluginManifest`、`Extras` DTO）：保持 public 实例字段 + 无参构造；`Json` 只反射字段。
2. P/Invoke 结构体的字段顺序/类型/可见性/`[StructLayout]`/`[FieldOffset]`。
3. XAML 的 `x:Class`、`x:Name`、事件方法名、资源键。
4. 用 `using (...)` 的既有释放时机；不要批量合并/删除空 catch（见 §5）。
5. 插件 ABI：Contracts/UiKit 公共成员形状变化必须评估 `apiVersion` 与 `contractsVersion`。

## 4.1 先查控件速查表（防止重复造轮子）

添加功能前跑一条检索命令，不要凭记忆翻表：

```powershell
# PowerShell 里直接跑；cmd 里用 powershell -NoProfile -File tools\find-control.ps1 进度
tools\find-control.ps1 进度
tools\find-control.ps1 圆环 -Max 3     # 多个关键词 = 同时命中，全不中时退化为任一命中
```

它按类型名 / 用途 / 关键成员 / 章节检索速查表，命中直接给「文件:行 + 状态 + 结论」。表里没有时，它会去 `src/UiKit` 兜底列出**相关但未登记**的公开类型——那是“轮子已经造好但没人登记”的现场，先读它再决定要不要新写。

1. 表里有可复用控件 → 优先复用，不另写一次性实现；
2. 没有可复用控件 → 先评估“把本次功能做成 UiKit 控件”是否可行；
3. 做成控件时同步更新速查表与 `docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md`；
4. 典型不要重复造：进度条、圆环、下拉、表单、对话框、Toast、列表、粒子层。

设置页专有规则（棘轮 `tools/check-settings-controls.ps1`，基线 `tools/settings-control-baseline.txt`）：

5. 新增设置行用 `CardSettingsForm` 的 `Add*` 或 `Card*` 控件（`CardFormRow`/`CardToggle`/`CardColorPicker` 等），不手摆 `Grid`、不直接 `new CheckBox/ComboBox/Slider`；确需特殊控件时加 `// allow-settings-control: 原因` 注释并登记例外，该豁免只识别 `src/Ui/Settings/**/*.cs`。
6. 新增公开 UiKit 类型必须在速查表登记（类型、`文件:行`、关键成员、状态）；设置控件还要在「设置页控件与 `Settings*` 样式 key」一节登记对应 key 与几何归属。
7. 新增设置分区必须注册到 `SettingsSectionCatalog`，不再往 `SettingsWindow.xaml` 添加裸 `<CheckBox`；棘轮基线只降不升。
8. 颜色字段只用 `CardColorPicker`：不新增 `TextBox + Button Content="选择…"` 颜色行，也不在 `CardColorPicker` 之外调用 `HudColorPicker.Pick`；外观/几何口径见速查表 §4.1。

完整表见 [`docs/guides/ui-control-catalog-UiKit控件速查表.md`](docs/guides/ui-control-catalog-UiKit控件速查表.md)；命令只给前 N 条命中，需要通读或查维护约定时再开原文。

## 5. 失败必须可见（最高纪律）

- 禁止 `catch { }` / `catch { return null; }`。只允许：
  1. `catch (Exception ex) { Log.Warn/Error(...); }`；
  2. catch 后把原因写进用户可见状态；
  3. 真正良性竞态：收窄到具体异常类型并注释原因。
- 长周期循环失败用 `LogThrottle`：失败、恢复各记一条。
- 用户可操作失败透传 UI：`ConfigStore.LastSaveError` → 设置窗状态行；`ApplySettings` 返回 bool。
- 静默降级不算错误，但**降级原因必须进日志**。
- 释放路径统一 `SafeRelease.Run(action, "对象名")`。

## 6. 关键约束

### 6.1 设置存储
- 临时文件 → `File.Replace`（`.bak`）→ 失败回退 Copy+Move；**备份失败必须中止保存**。
- `SchemaVersion` 高于当前 → 只读，拒绝保存。
- `SettingsNormalizer`（= `CardModel.Normalize`）必须在首次 Load 前注入。

### 6.2 设置树
- 卡片落盘只能写宿主当前 `Settings` 树，且确认卡片仍在 `Cards` 列表（引用相等）。
- 视图配置已废弃时宁可放弃落盘，绝不写旧树回滚用户配置。

### 6.3 线程 / 原生
- 异步回调先校验代次 + `_stop`；旧代晚归作废，不报假失败。
- 禁止 UI 线程无界 Join；超时移交后台收尾；同一句柄/buffer 绝不双重释放。
- 桌面取图判死走 `EnterDead`（一次性 HRESULT WARN）；`GlassFeed` 按 30s→60s→2min 退避。

### 6.4 插件生命周期
- `Unload` 只发请求，弱引用验证延后（`CardUnloadProbe.Verify()` 幂等）。
- `CleanupShadowCache` 启动早期调用；影子目录加载，不锁源文件。
- manifest：`apiVersion` 必须是 2；`contractsVersion` 缺失视为当前、高于宿主拒绝、低于 Warn；Kind 走 `IsSafeKind`。

### 6.5 主题文件
- `foreground`/`background` 严格 7 位 `#RRGGBB`，透明度走 `backgroundOpacity`；`accent`/`danger`/软色允许 9 位 `#AARRGGBB`。
- 解析失败把原因串进返回值，不抛给 UI。

### 6.6 App 生命周期
- UI 异常白名单：InvalidOperation/COM/Win32/ObjectDisposed，最多 5 次；其它记录 + 提示 + 退出。
- 启动失败必须 `Log.Error` + 可见提示 + `Shutdown(1)`。

### 6.7 日志
- 最小等级在「行为 → 日志等级」：`Debug / Info / Warn / Error`（默认 Info）；`Log.SetMinLevel` 在配置加载与保存应用时同步。
- `MIRRORPONDHUD_DEBUG=1` 仍可强制 Debug；日志异步队列，退出 `Flush(2s)`。

## 7. 自检

- `SelfTest.Run()` 各段独立 try，失败数即退出码；新增领域要计入失败数并输出 `FAIL:` 行。
- 纯逻辑（JSON/设置/模板/原子写/主题）优先放 `tests/`；自检负责环境与互操作冒烟。
- 修过的回归点要加断言（损坏恢复、主题校验、只读高版本、DPAPI 往返、日志等级归一化等）。

## 8. 文档同步

| 改动 | 文档 |
| --- | --- |
| manifest / 插件 API | `docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md` |
| 主题字段/校验 | `docs/design/theme-system-主题系统.md` |
| 设置/卡片架构 | `docs/architecture/cards-architecture-卡片架构.md`、`docs/architecture/runtime-card-extensions-运行时卡片扩展.md` |
| 发布说明 | 由提交正文与 tag 生成，不再维护 version history 文档；大版本行为同时补主题/插件文档 |
| 文档索引 | `docs/README.md`（新增、改名或归档文档时同步；文件名统一 `<英文标识>-<中文标题>.md`） |

- 内部参考、调研、审阅记录、一次性计划等无关文档只留本地，不入库；确需入库的文档必须被 `AGENTS.md`、`docs/README.md` 索引或代码注释引用。

- 版本号唯一来源：`Directory.Build.props` 的 `<Version>`；9 个 manifest 由 `tools/write-manifests.ps1` 构建生成：卡片 `version` 独立维护（1.0.0 起），`appVersion` 由构建写入当前宿主版本，不要手改这两个字段。

## 9. 提交纪律

- 一次改动聚焦一个主题；提交说明引用评审编号（如 `P2 K-17`）。
- 提交格式（日常可省略版本号；发布/合并提交带版本号）：
  ```text
  [type] [scope] [一句话描述]

  1. 编号列表，写清改动与原因
  2. 有评审编号/issue 时写在这里
  ```
- `type` 用英文枚举 `feat/fix/docs/refactor/perf/test/build/chore/revert`；`scope` 可省略；描述与正文用中文。
- 破坏性变更在 footer 写 `BREAKING CHANGE: ...`。
- 版本号唯一来源是 `Directory.Build.props`；卡片版本独立维护；manifest 的 `appVersion` 由 `write-manifests.ps1` 生成，不手改。
- 提交前：`dotnet build -c Release` 0/0 → `--selftest --isolated` 0 → 涉及 UI 跑对应截图 → `dotnet format --verify-no-changes`。
- 纯格式化提交单独提交并写入 `.git-blame-ignore-revs`。
- 不顺手重排无关代码 / 大移动文件（P/Invoke 布局与反射字段名对位置敏感）。
- 修复要挖根因，不做表面掩盖。

## 10. UI 风格

- 设置项上下文关联：子选项只在对应开关下显示。
- 添加设置项时少写小字说明：能用标签、占位符或 ToolTip 表达的不加行内说明；只保留用户无法从界面推断、且会改变操作后果的一句，不复述控件名称，也不写实现细节。
- 输入框占位文字与输入内容同字号、同位置。
- 视觉规范：`samples/EndfieldDesign` + `docs/design/ui-endfield-终末地工业界面.md`（中性灰阶、信号黄、直角/切角/胶囊各有语义、角色色、层级靠字号字重与 3px 竖条）。
- 所有系统级确认/错误提示用 `UiKit.HudDialog`，不要 `MessageBox.Show`。

## 11. 示例工程

- `samples/` 下的独立项目不提交主仓库，并在 `.gitignore` 排除；各自独立维护。

## 12. 仍有效的约定

- 不得再引入已清理的 `GlassRuntimeState` 单源、Acrylic/Glass 双套模糊参数与旧 GlassMode 值。
- “宿主提供的 Config 永远是新树”；Cards↔UiKit 渲染管线是长期约束，改前先读注释。

## 13. 并行作业

- 多 agent 并行处理与审阅的流程见 `docs/planning/specs/2026-11-14-parallel-review-method-design-并行审阅方法设计.md`：写域互斥（公共文件归 Lead）、作者 ≠ 审阅者、build / `--selftest` / 截图由 Lead 串行收口。
- 审阅报告落 `docs/archive/reviews/<年份>/YYYY-MM-DD-<英文标识>-<中文主题>.md`，定级 P0–P3；P0/P1 必须交叉复核后才进正文。

<!-- aoci:begin -->
## AOCI 仓库认知

AOCI 为本仓库维护一个稳定、可版本化、可增量更新的仓库级认知层，供模型跨任务复用对系统的理解。

`aoci.txt` 是面向模型的结构化认知索引。它以每个受管理文件、数据库表或其他受管理对象一条独立 Entry 的方式，用符号标签与 F/R/A/S 语义表达对象的核心职责、重要关系、对外契约，以及理解或修改系统时必须知道的非显然约束和设计决策。

Header、目录段和全部 Entry 共同组成完整仓库索引，可以覆盖前端、后端、配置、数据库结构及其他受管理内容。受管理内容发生变化时，通常只需维护受影响的认知条目，不需要重新生成整个索引。

AOCI 提供系统架构、对象职责、重要关系、对外契约和关键约束的高密度视图。

### 工作原理

AOCI 采用“模型生成、模型读取”的认知闭环。

Header、Entry 和 Curation 语义的创作只按当前机器签发的 Plan 与实时 Guide 执行；由 Host 模型基于当前绑定证据独立完成。

Entry 的语义必须来自模型对真实证据的理解。不得仅依据路径、文件名、扩展名、AST、符号列表、依赖扫描、正则、固定模板或规则引擎推导、预填、拼接或改写索引语义。

对 Fresh Bootstrap，只按当前机器签发的 Plan 和实时 Guide 执行。当它们要求创作时，Host 模型创作 Root、Meta、Tag 和 F/R/A/S，提供 authoring-run 声明，并把它绑定到 Plan、Evidence 与完整 Candidate。不得要求 AOCI 填写 `origin=host_model`、制造 Receipt 或把程序生成的 Framework 当作语义。本文件不自行重建 Onboarding 流程。内部批次不是用户决策；只有遇到既有批准边界或真实的安全、漂移、CAS、Recovery 条件才停止。

### 最小使用入口

- `aoci_rules`：取得当前AOCI版本的会话运行合同。
- `aoci_overview`：建立或恢复本仓库的完整认知。
- `aoci_maintain`：受管理对象达到最终稳定状态后检查认知是否需要维护。
- `aoci_update_entry`：提交与当前证据和源码摘要绑定的完整语义更新批次。
- `aoci_report`：仅当当前布局和工具状态支持时，在证据不足、无法可靠生成语义时登记待办，不猜写。

其他MCP工具、CLI命令、参数和专项流程，以当前工具说明、Guide和 `--help` 返回内容为准，不在本文件中重复完整手册。

本区块只规定仓库接入、认知使用和收尾原则。`aoci_rules` 承载当前会话合同，Guide实时输出承载当前Plan的执行顺序与停点，工具Schema、Spec和Validator承载机器结构与判据；Prompt、Description、README和静态文档不能覆盖这些机器事实。

### 建立、生成和恢复认知

1. 每个新的 Agent Run 开始时，应先判断：

   - 本仓库是否已经存在可用的完整AOCI索引；
   - 当前上下文中是否已有与本仓库根、当前索引版本和当前AOCI服务相匹配，并且模型仍可可靠使用的完整仓库认知。

2. 仓库已经存在可用的完整索引，但当前Run没有可靠完整认知时，先调用 `aoci_rules`，再调用 `aoci_overview`。

   完整认知仍可靠时直接复用。局部不确定本身不要求机械重读系统全貌。可靠认知建立后，默认以它作为仓库级系统上下文，只读取当前任务直接需要的源码、测试、配置与契约，只有某个缺失的具体事实可能改变回答或验证结论时才扩大证据范围；AOCI不能替代修改对象与验证行为所需的直接源码证据。

   本Run从已知Host上下文压缩恢复时（包括宿主注入的压缩摘要），必须把此前模型认知视为不可靠。压缩handoff不得保留或摘要正式Whole-Index，也不得保留或摘要任何Overview Header、Entry、Chunk、Challenge或Attestation正文；只能保留安全续接所需的receipt身份、未完成write或Recovery状态，以及立即重载指令。复制进handoff的Whole-Index语义或receipt不能证明恢复后模型的当前认知可靠。若当前上下文已无法可靠保留运行合同，先调用 `aoci_rules`。继续业务任务前，使用 `refresh_reasons=["context_compaction"]` 和新的 `refresh_event_id` 调用普通完整Whole-Index `aoci_overview`（不设置 `check_only` 或设为false）；不得使用 `check_only` 或认知probe。原样跟随每个 `next_cursor` 直到 `completed=true`，确认交付，并且只基于新交付正文提交一次Attestation。完成这次新的完整传输后，即使Attestation为partial或fail也消费该generation，并按既有合同继续source-bound任务，不再自动调用第二次Overview。若该请求返回 `delivery_mode=capacity_stop`，说明Whole-Index装不进本Host的上下文：不得重试或调小 `chunk_tokens`；该停止消费本generation，任务按source-bound继续，且不作无保留的完整系统认知声明。

   AOCI可以针对 `context_compaction`、项目 `cognition_refresh_threshold` 下的机器 `semantic_threshold` 或主要 `phase_transition` 提供checkpoint与认知状态事实。只需要这些紧凑事实时使用 `check_only=true`；这些事实只向Agent提供建议，不替模型决定是否需要系统全貌。

   Agent显式调用普通 `aoci_overview`（未设置 `check_only` 或为false）时，只要能形成一致的CognitionSet，AOCI必须完整交付请求scope。不得因为已有receipt、阈值未达到或没有待处理刷新原因而抑制正文；唯一例外是待处理压缩刷新的上述容量停止。正式认知Dirty或Stale时仍交付正文，但必须标记不可靠。存在未决恢复或无法形成一致snapshot时失败关闭，不返回混合正文。

   普通Overview返回 `continuation_required=true` 时，必须原样提交 `next_cursor` 并自动继续到 `completed=true`。不得询问用户、开始业务任务或给出阶段性系统结论。每块单独一次工具调用；不得在一个脚本里连取多块或合并其输出。缺块、重复、乱序、cursor失败、Index变化或`chunk_tokens`变化时停止本次认知链。Attestation完成前不得用Memory、源码、Spec、`aoci.txt`、历史会话、scope、search或Entry读取修补或补充Whole-Index认知。Challenge ordinal是正式Entry序列中的1-based位置；Header内容、注释、空行、Section/Overview/Chunk Marker、Receipt与Metadata均不计数，Chunk Receipt ordinal使用同一序列。Attestation必须原样回绑本次Challenge发布的当前`index_sha256`、`entry_sequence_sha256`与`entry_count`；旧Index、旧Entry序列、旧数量或旧Attestation均无效。完整链结束后只正式提交一次既有模型认知Attestation；同一响应只允许一次不改变语义答案的JSON Schema或字段格式修正。未达通过（全对的序号不足80%，或对象身份错超过一题）即记为不确定回执，不得语义重试或旁路补答。首次认知失败时还不得执行Root/Meta、Migration、全局布局或其他未重新绑定的系统级决策。上下文压缩刷新若传输完整、认知身份不变、治理对齐且没有Recovery或第三方冲突，即使Attestation为partial或fail也消耗该refresh generation，并继续原任务，不再自动重读Overview。`system_mastery_percent`只自评系统框架——架构、职责、强关系、稳定外部契约以及高熵安全和维护约束——不表示完整实现或运行实况知识；机器索引覆盖率必须分开。默认只向用户输出由本次真实覆盖率、Challenge、块数、Token和掌握度生成的规定成功或失败一句话。Host截断某一块时，用同一cursor重取一次并核对 `chunk_sha256`，服务端返回完全相同的字节。仍被截断才停止，提示用户把 `overview_delivery.chunk_tokens` 设置为更小的合法值后重新开始，不得自动修改。

   加法认知等级必须与严格证明字段分开解释。`delivery_verified`表示已加载Index且Host交付已确认，但完整认知验证仍未完成；应表达为“已加载且交付已验证”，不得描述为“没有认知”或“没有理解系统”。`cognition_verified`要求Attestation通过（Challenge至少80%的ordinal完全正确且对象身份至多失手一处），`cognition_governed`还要求治理对齐。通用完整读取失败句只用于真实交付故障。

   当Overview响应包含可选`cognition-state/v2`投影时，必须分别解释各维度。其Level止于`model_cognition_usable`；`strict_attestation_verified`、`governance_aligned`与`current_system_cognition_reliable`都是独立状态，绝不参与该Level。ordinal、对象身份、Tag或核心F不匹配可以导致严格Attestation失败，而模型认知仍然可用；不得仅凭这种不匹配就宣称模型没有理解系统。只有`current_system_cognition_reliable=true`允许无保留地声称当前完整系统认知可靠。投影缺失时继续使用上述Legacy解释。

   普通的只读审计、分析、检查、不修改代码或不提交、不push，不自动等于严格零写入，也不改变上述认知有效性判断。Codex Memory和历史Skill只能辅助恢复经验、用户偏好与调查方向，不能替代与当前仓库根、索引摘要、AOCI服务身份和认知范围匹配的当前认知收据；项目AGENTS和当前AOCI身份在AOCI状态上优先于历史Memory。

   只有用户明确禁止Ledger、元数据、`.aoci`运行资产及任何文件写入时，才按严格零写入处理。若必要的认知建立与该边界冲突，必须报告冲突并请求用户裁决或建议使用隔离副本，不得静默以Memory替代当前仓库认知。

3. 仓库没有可用的完整索引，或当前只有最小骨架、Header不完整、Entries未完成、必要Curation尚未裁决时，如果需要建立正式完整AOCI索引，先取得 `aoci_rules`，然后进入当前AOCI Guide。由Guide依据仓库真实状态决定下一阶段并完成必要安全步骤。

   `aoci_maintain` 不替代索引建立流程。

   不在本文件中自行重建或硬编码完整索引生成状态机。

4. 在长程任务中，模型负责保留当前认知收据并正确使用刷新门禁：

   - Host报告上下文压缩或模型已知系统全貌丢失时，执行上述强制 `context_compaction` 重载规则；AOCI不能自行推断Host事件；
   - 进入真正的主要阶段时声明 `phase_transition`，不得把函数、测试运行或小步骤当作阶段；
   - 在有用的稳定检查点通过 `check_only=true` 取得机器语义计数；
   - 除已知压缩的强制重载外，由Agent判断当前任务是否需要再次显式获取指定scope或完整Overview；
   - 在维护和对齐完成前，保留AOCI报告的Dirty或Stale可靠性状态。

### 任务收尾与认知维护

5. 纯只读问答、分析、版本核验，或没有产生受AOCI管理对象变化的任务，不需要调用维护工具。当前AOCI版本是任意`aoci_overview` check_only或`aoci_maintain`响应里的`cognition_receipt.mcp_service_version`；二进制路径是项目`.mcp.json`里的`command`，CLI不必在PATH上。

6. 发生受AOCI管理对象变化时，待其达到本次任务的最终稳定状态后，只调用一次 `aoci_maintain`。不要在每次中间修改后逐文件维护。

7. 若维护结果返回真实语义候选，Host 模型必须基于每个候选绑定的对象和必要证据，独立创作完整标签与F/R/A/S更新。通过 `aoci_update_entry` 一次提交当前机器签发批次的完整候选集合，同时原样保留每项路径与对应domain批次身份；`source_sha256` 与 `candidate_id` 可以省略，由服务端按签发的批次取得。`max_entries`只限制单次请求和原子事务，不限制logical plan、Whole-Index或Managed Scope。`remaining`非零时，在当前批次成功Apply后重新调用Maintain并从新preimage继续；绝不能为满足transport上限缩减Index覆盖或自行截取返回批次。

   没有足够证据且当前布局支持 `aoci_report` 时，使用它而不猜测、套用模板或为消除待办而生成缺乏证据的认知。

8. 必须遵守工具返回的结构化状态和安全边界：

   - `repair_required`：只修复明确命中的候选，再重新提交当前机器签发的完整批次；
   - `stopped`：结束当前写入尝试并检查 `failed_step`、错误、正式写入证据与Recovery。auto模式下，已证明零写入则记录closure并重新Plan；完整Intent和可证明postimage则Resume；策略要求Rollback且preimage可证明则精确恢复后重新Plan。只有证据不足、第三方正式字节冲突、需要审批或外部动作，或命中其他真实安全边界时，才停止整个用户任务；
   - 冲突、审批、人工裁决、权限和安全信号不得忽略；
   - 已经对齐后不得重复维护或重复写入；`refresh_ready_for_overview` 是checkpoint事实，由Agent决定是否为下一阶段请求普通完整Overview。

   维护完成后如果又修改了任何受管理对象，之前的维护结果失效，应在新的最终稳定状态重新完成收尾。

9. 用户只限制业务文件范围，但没有明确禁止仓库托管资产时，AOCI托管资产可以在收尾阶段为保持认知一致而更新，并应在审计和提交中与业务文件区分。

   用户明确禁止修改 `aoci.txt`、`.aoci`、元数据或任何额外文件时，以用户限制为准，不得写入，并如实报告剩余不一致。

### 专项流程

初始化、完整索引生成、Header生成、Entries生成、数据库结构索引、Curation、人工评审和故障恢复，只按当前AOCI Guide或工具在对应阶段返回的指令、命令和安全停点执行。

不预加载、不猜测，也不自行重建这些专项流程。平台调用方式、请求格式、批次上限、审批规则、索引格式细节和恢复步骤由对应Guide、工具说明、模型Prompt和CLI帮助按需提供。
<!-- aoci:end -->
