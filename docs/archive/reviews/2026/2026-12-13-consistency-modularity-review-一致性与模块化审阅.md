# 一致性与模块化审阅（2026-12-13）

> 审阅对象：MirrorpondHUD @ `040348e`（审阅时 `Directory.Build.props` Version 2.51.1，修复后 2.52.0） · 方式：6 切片并行只读审阅 + Lead 交叉复核；同轮修复 5 条 P1（见第 8 节），第二轮修复 25 条 P2、部分修 4 条（见第 9 节），第三轮清扫 P2 余量与 P3 29 条并把两条 catch 基线一并下调（见第 10 节）
> 方法：按 [并行审阅方法设计](../../../planning/specs/2026-11-14-parallel-review-method-design-并行审阅方法设计.md) 拆 6 个切片并行审阅，Lead 唯一收口并交叉复核
> 定级：P0 阻断 / P1 高（须修，且必须交叉复核）/ P2 中 / P3 低

## 1. 摘要

### 1.1 范围与规模

审阅覆盖 9 个工程、`docs/` 全量文档、`tools/` 门禁脚本与 `.github/workflows`。生产代码（排除 `bin/obj`）行数：

| 区域 | 行数 | 区域 | 行数 |
| --- | --- | --- | --- |
| src/Contracts | 11755 | src/Cards | 1299 |
| src/UiKit | 23736 | src/Plugins（9 卡） | 16250 |
| src/Core | 3999 | src/Input | 186 |
| src/Ui | 45711 | src/Metrics | 1372 |
| tests | 8690 | 合计 | ~113000 |

### 1.2 门禁实跑（Lead 串行执行，2026-12-13；**修复前快照**，修复后见 §8.1、§9.6、§10.3）

| 门禁 | 命令 | 结果 |
| --- | --- | --- |
| 编译 | `dotnet build -c Release` | ✅ 0 警告 0 错误，32.63s，输出 9 份 manifest version=2.51.1 |
| 自检 | `bin/Release/MirrorpondHUD.exe --selftest --isolated` | ✅ 退出码 0（= 失败领域数） |
| 纯逻辑单测 | `dotnet run --project tests/TestRunner` | ✅ passed=360 failed=0 skipped=0 |
| 空 catch 棘轮 | `tools/check-empty-catches.ps1` | ✅ 27 处 = 基线 27（另有 23 处注释体 catch 需人判） |
| 设置控件棘轮 | `tools/check-settings-controls.ps1` | ❌ EXIT=1：裸 `<CheckBox` 2 处 > 基线 1 |
| CI 清单校验 | `.github/workflows/build.yml` manifest 步骤 | ❌ 期望含已删除的 `builtin.buttons`，在 HEAD 必然 throw |

**结论：功能门禁全绿，流程门禁失真。** 功能质量当前不是主要风险；风险在于守护功能质量的这套门禁已经有一半不再可信——一条棘轮在 HEAD 必红却被 CI 忽略，另一条 CI 自己在 HEAD 必红。

### 1.3 问题分布

| 定级 | 条数 | 说明 |
| --- | --- | --- |
| P0 | 0 | 无阻断性问题：构建、自检、单测全绿，边界未被实质破坏 |
| P1 | 5 | 文档契约错、门禁失真、CI 必红、空 catch 门禁盲区、账号卡旧树写回各一条 |
| P2 | 34 | 一致性与重复为主，均为「局部可绕开、长期放大」的问题 |
| P3 | 29 | 注释/命名/登记等整洁性问题 |
| 合计 | 68 | 维度：不一致 33、重复 15、不忠于模块化 11、不正确 9 |

第三轮收口后的状态：**64 条已关闭**（P1 5 / P2 32 / P3 27，其中 P2 含契约侧已修、调用方待迁的 A2-13）、**3 条部分收敛**（A2-13、A3-05、A3-07）、**1 条改判误报**（A1-12），另 A2-04、A2-08 按裁决「接受现状」并写清理由。未收敛项的剩余前置条件见 §10.6。

维度口径：**不一致**＝文档/注释/字面量与代码事实不符；**不正确**＝行为与声明不符或错误码/竞态错误；**重复**＝同一能力多份实现或同源数据多处维护；**不忠于模块化**＝绕开契约、宿主反向依赖、扩展点需要改宿主。

### 1.4 最该先修的 6 件事

1. **C-02**：CI 的 manifest 校验清单还是「8 个内置卡 + builtin.buttons」时代，HEAD 必红，且从未校验 `builtin.data`/`builtin.audiovisualizer`。
2. **C-01**：设置控件棘轮在 HEAD 必红（`ff4a51b` 新增「动效」勾选框未同步基线），而 CI 不跑它——棘轮事实上已失效。
3. **A1-01**：README/README.en 仍写 `SchemaVersion=7` 与「只保留 v6→v7」，实际 `CurrentSchemaVersion=8`；这是外部读者判断兼容性的第一入口。
4. **A4-03**：空 catch 门禁只匹配「空块」，单行 `catch { return ...; }` 全数漏检（至少 15 处，含渲染占位符、原生封装、卡状态存储）。
5. **A5-02**：账号卡视图长期持有旧配置树，运行期写回的 salt/uid 在保存时静默丢失，用户每次启动都要重走一次登录续期。
6. **A2-01/A2-02**：模块化两处「说法与实现不符」——UiKit 用反射按字符串读 `StyleSettings` 字段（改名即静默回落），宿主 `AddCardDialog` 仍硬编码 9 个卡片 kind 文案，与 `CardRegistry` 的「宿主里不再出现 switch(kind)」注释直接矛盾。

> 以上 6 条已在三轮内全部关闭：C-02/C-01/A1-01/A4-03/A5-02 见 §8，A2-01/A2-02 见 §9、§10.1。

## 2. 门禁与 CI

### C-01 [P1][不忠于模块化] 设置控件棘轮在 HEAD 必红，且 CI 不执行

- 位置：`src/Ui/SettingsWindow.xaml:567`（`Content="常驻"`）、`:573`（`Content="动效"`）；`tools/settings-control-baseline.txt:18`（`settingswindow.bare-checkbox=1`）；`tools/check-settings-controls.ps1:343`（统计）、`:447`（exit 1）；`.github/workflows/build.yml`
- 事实：`git show ff4a51b` 显示 2026-12-13 的性能批次新增了「逐卡动效」勾选框，基线未同步；两处裸 `CheckBox` 位于卡片编辑器的 CardBodyPanel 名称行 Grid 内，未使用 `CardToggle`。HEAD 实跑 `check-settings-controls.ps1` 得到 2 > 1 并退出 1。CI 工作流只跑 build、空 catch、manifest 三步，不含此脚本。
- 后果：AGENTS §4.1 第 5 条（新增设置行必须走 `CardSettingsForm.Add*`）失去自动约束力；红灯长期存在后，下一次「顺手清红灯」很可能不是换成 `CardToggle` 而是抬高基线——棘轮只降不升的纪律就此破口。同类问题（A6-03：裸 `ComboBox`/`Slider` 无统计口径）会被一起掩盖。
- 建议：先修两条设置行改用 `CardToggle`（不动基线），并把该脚本加入 CI 与提交前清单；随后把统计口径扩到 `ComboBox`/`Slider`（A6-03）。

### C-02 [P1][不一致] CI 的 manifest 校验清单已过期，HEAD 必然失败

- 位置：`.github/workflows/build.yml`（manifest 步骤的 id 列表）
- 事实：清单期望 8 个 id，含早已不存在的 `builtin.buttons`，缺 `builtin.data` 与 `builtin.audiovisualizer`；`src/Plugins` 与 `bin/Release/plugins/cards` 实际均为 9 个：Account/AudioVisualizer/Chat/Command/Data/DropStation/InfoText/Lyrics/Media，构建日志确认 9 份 manifest 均生成。
- 后果：任一 PR 的 CI 都会在 `missing manifest: .../builtin.buttons/manifest.json` 处失败，红灯成为常态，真实回归（manifest 字段错误、版本未写入）被噪音掩盖；两个新插件从未被该步骤校验过。
- 建议：清单不再手写，改为扫描 `src/Plugins/*/manifest.json` 得到 id 集合再与产物比对，缺失/多余都失败。

## 3. P1 详述

### A1-01 [P1][不一致] README 仍写 SchemaVersion=7 / 只保留 v6→v7
- 位置：README.md:82、:101；README.en.md:81、:100；对照 src/Contracts/Core/Settings.cs:17（CurrentSchemaVersion=8）、:13（2.52 起 v7→v8）
- 事实：两份 README 的「设置存储」与「迁移」段落仍把 v7 当作当前 schema、迁移只保留 v6→v7；代码已到 v8，Settings.cs 注释明确 2.52 是 v7→v8。
- 后果：外部读者与新贡献者会按 README 判断兼容边界，把 v7 配置当当前格式；升级/降级建议（含只读判定）也会按错版本执行，AGENTS §8 的文档同步纪律在此处已破。
- 建议：README 与 README.en 同步为 v8，迁移说明改为「保留 v7→v8 一步 + v6 及更早直接归一」，并顺带核对 docs/architecture/cards-architecture-卡片架构.md:304-312（A1-02）同一口径。

### A4-03 [P1][不正确] 空 catch 棘轮只匹配空块，单行 catch 返回全数漏检
- 位置：tools/check-empty-catches.ps1:38；实例：src/Ui/RenderScheduler.cs:255-258、src/Ui/Native.cs:111-114、src/Core/CardStateStore.cs:72-75 等 15 处
- 事实：脚本用正则匹配 catch 后紧跟空块的字面形态，单行 `catch { return ""; }` / `catch { return false; }` 一律不进统计，因此 27=27 的绿灯并不覆盖它们；已实跑确认至少 15 处属于该形态。
- 后果：AGENTS §5「失败必须可见」的最高纪律存在系统性盲区：占位符渲染失败卡片空白且零日志、原生调用失败静默返回默认值、卡状态读写异常被吞，排障时日志里没有痕迹，门禁给出的是「看起来合规」的假象。
- 建议：棘轮改为语法级判断（或至少要求 catch 体含日志调用），对 15 处逐一处理：能记日志的记日志，良性竞态收窄异常类型并注释；基线只降不升。

### A5-02 [P1][不忠于模块化] 账号卡视图长期持有旧 Settings / CardSettings，运行期写回的 salt、uid 落在已脱离树的旧配置上
- 位置：`src/Plugins/Account/AccountCard.cs:1950`（uid 同形 `:1981-1985`；视图字段 `:1630-1663`；类声明 `:175-176`；CreateContent `:214-215`）
- 事实：`AccountCard` 未实现 `ICardStyleAware`，也未覆写 `UpdateContent`；`CreateContent` 把 `context.Settings` / `context.Config` 交给 `AccountView` 后引用再不更新，而视图每 5 分钟刷新一次，并会把 Skland 自动续期的 salt、首次解析出的 uid 写回 `_config.SetExtras(...)`。宿主侧每次应用都换整棵新树（`src/Ui/SettingsApplier.cs:186` `_host.Settings = settings;`），`RenderScheduler.RefreshSlot` 在内容 / 样式签名都没变时只调 `slot.Rich.UpdateContent(...)`（`src/Ui/RenderScheduler.cs:358-366`），基类默认不换 content 对象。 交叉复核：`AccountCard` 未覆写 `UpdateContent`（Chat/Media/Lyrics/Data/AudioVisualizer 都覆写，`src/Contracts/Cards/RichCard.cs:48` 基类为空实现），`AccountView` 构造时 readonly 捕获 `_settings`/`_config`（`src/Plugins/Account/AccountCard.cs:1630-1663`），`RebindSlot`（`src/Ui/OverlayController.cs:384-402`）只换 `slot.Config`，`RenderScheduler.cs:358-366` 在签名未变时只调空的 `UpdateContent` → 静态链路成立；运行时确认点见 §6.5。
- 后果：任何一次「该卡签名未变」的保存（只改别的卡片、只改热键/名称/间距等不改变样式签名的字段）之后，`AccountView` 仍指向旧 `CardSettings`；后续 401 自动续期得到的新 salt 与首次解析出的 uid 只写进旧对象，下一次落盘按新树序列化 → 刷新结果静默丢失，用户每次启动都要重走「401 → refresh → 重试」。这也违反 AGENTS §12「宿主提供的 Config 永远是新树」与 §6.2「卡片落盘只能写宿主当前 Settings 树」，并与 `src/Plugins/Chat/ChatCard.cs:91-99` 的 P1-5 修法（UpdateContent → view.Refresh 换新引用）正好相反。
- 建议：按 ChatCard 的模式补 `public override void UpdateContent(CardSettings content, CardRenderContext context)`，把视图里的 `Settings` / `CardSettings` / `_extras` 换成新树引用（或经 `context.Host.SaveSettings` 落盘），并实现 `ICardStyleAware` 避免纯外观改动被迫重建。
## 4. P2 详述（34 条）

### 4.1 不一致（14 条）

### A1-02 [P2][不一致] cards-architecture 把 Schema 7 写成迁移终点、"v7 之后只读"，与 v7→v8 代码冲突
- 位置：docs/architecture/cards-architecture-卡片架构.md:304-312；对照 src/Core/SettingsLoader.cs:66-78、src/Core/SettingsLoader.cs:191
- 事实：文档称 2.24.0 的 v6→v7 是"唯一例外"，迁移成功后写 7，"v7 之后的更高版本仍只读加载"；代码在 HEAD 已有 MigrateV7ToV8（:197），v7 文件会迁移到 8 并立即回写，而 8 才是当前版本。
- 后果：作为 AGENTS §8 指定的"设置/卡片架构"权威文档，维护者会以为 v7 是终态、v8 只读，从而漏测 v7→v8 迁移或把线上 v8 文件当"未来版本"处理。
- 建议：该段改为"当前 8；v6→v8 与 v7→v8 两条一次性迁移，v7→v8 仅归一外观包 id 并重放快照；0–5 与 9+ 分别按损坏/只读"。

### A1-03 [P2][不一致] runtime-card-extensions 的"状态"段仍以 2.16.0 的 6 张内置卡、仅 v6→v7 为现状
- 位置：docs/architecture/runtime-card-extensions-运行时卡片扩展.md:3-4、:16；对照 9 个 src/Plugins/*、src/Cards/CardRegistry.cs:74、src/Core/SettingsLoader.cs:66-78
- 事实：文档"状态"段用现在时写"6 张内置卡…启动日志：内置 0 / 运行时插件 6"，并称只保留 v6→v7；实际是 9 张（Account/AudioVisualizer/Chat/Command/Data/DropStation/InfoText/Lyrics/Media），v7→v8 已存在。
- 后果：插件作者和按 AGENTS §8 同步该文档的 agent 会低估内置卡数量（影响重建范围、日志断言），并漏掉 v7→v8 兼容口径。
- 建议：状态段补"截至当前 9 张、日志网关按实际计数"，迁移句改为 v6→v8 / v7→v8。

### A1-04 [P2][不一致] theme-system 称内置主题 6 份，实际 8 份，且默认主题 modern 未列入
- 位置：docs/design/theme-system-主题系统.md:189-198；对照 docs/themes/*.mptheme（8 个）、src/Contracts/Core/Settings.cs:1314、src/Core/AppearanceCatalog.cs:67
- 事实：文档"当前内置主题共 6 份"的表只列 endfield/arknights/wuling/midnight/paper/terminal-green；docs/themes 还有 modern.mptheme（默认外观包的卡片层）与 cyberpunk.mptheme。
- 后果：默认主题在唯一一份主题系统文档里没有条目，读者改 modern.mptheme 前没有字段/观感说明，也会误判"新增主题"需要同时改哪些清单。
- 建议：表补 modern.mptheme（默认）与 cyberpunk.mptheme 两行，标题改为"8 份"。

### A1-05 [P2][不一致] theme-system 仍称卡片外观包 3 个、默认 endfield、旧 id 归一到 endfield；代码是 4 个、默认 modern、归一到 modern
- 位置：docs/design/theme-system-主题系统.md:202-206；对照 src/Core/AppearanceCatalog.cs:70、:84-86、:152-154、src/Contracts/Core/Settings.cs:1314
- 事实：文档写"内置 3 个——endfield / arknights / wuling""AppearanceId 默认 endfield""endfield-ink / endfield-paper 归一为 endfield"；代码内置四包（ModernId 在首位）、DefaultId = ModernId、NormalizeId 把两份旧主题归一到 DefaultId（modern），v7→v8 也归一到 modern。
- 后果：从旧版升级的用户实际被切到 modern，文档却写 endfield，验收截图/支持问答会对照错包；"自定义/空串"语义的说明也建立在旧默认之上。
- 建议：改为"内置 4 个（modern 默认 + endfield/arknights/wuling），旧 endfield-ink/paper 归一到 modern"，并同步 :205 的默认值说明。

### A1-06 [P2][不一致] UiKit 速查表漏登记 15 个公开类型（含整套音频可视化），总览计数与实际 103 个不符，AGENTS §4.1-6 的登记门禁实际未生效
- 位置：docs/guides/ui-control-catalog-UiKit控件速查表.md:6、:44、:289；对照 AGENTS.md:81、tools/find-control.ps1:4-5
- 事实：速查表首列登记 91 个类型名，src/UiKit 公开类型声明 103 个；未登记 15 个：AudioCaptureService、AudioCaptureState、AudioCaptureStatus、AudioFormatConverter、AudioFormatInfo、AudioFrameSnapshot、AudioVisualizerSettings、AudioVisualizerView、ColorTextMode、HudDialogResult、HudTypography、SettingsControlStyles、SpectrumAnalyzer、UiLoadShed、UiLoadShedLevel。find-control.ps1 头部注释已自承"音频可视化子系统的 9 个公开类型…一直没登记，表里 0 处提及音频"。
- 后果：添加音频/降载/排版相关 UI 时表内检索不到既有控件，find-control 只能走"未登记"兜底提示，正是 AGENTS §4.1 要避免的重复造轮子；§4.1-6 的"新增公开 UiKit 类型必须登记"形同虚设。
- 建议：补这 15 行（音频 8 个可合并成一组小节），并按 103 重算总览；在 find-control 或构建脚本加"公开类型 ⊆ 表首列"的校验（AGENTS 所述 M1 门禁）。

### A1-07 [P2][不一致] 速查表 25+ 处"文件:行"与 Theme.xaml 样式键行号系统性漂移，find-control 的定位结果不可用
- 位置：docs/guides/ui-control-catalog-UiKit控件速查表.md:80、:105、:178、:138-139；对照 src/UiKit/CardFormControls.cs:1413、src/Ui/Theme.xaml:725、src/UiKit/CardDataControls.cs:936
- 事实：逐条实测漂移示例——CardSettingsForm 表写 1343、实际 1413；CardTable 写 838、实际 936；CardTableColumn 777→875、CardTableItem 802→900；CardHeader/CardToolbar 145→150；CardContextMenu 752→768、CliEntryPanel 198→325、CliScrollBars 97→224；Theme.xaml 的 SettingsCheckBox 写 669、实际 725，SettingsSection 写 135、实际 138，SettingsPageShell 写 693、实际 749。另 SettingsControlStyles.All 写 SettingsControlStyles.cs:33（属性在 34），recipe 字段写 SettingsAppearanceCatalog.cs:42-56（实际 51–65）。
- 后果：AGENTS §4.1 把该表当作"按类型名 / 用途检索，命中直接给文件:行"的唯一数据源；行号错会让维护者跳到错误方法（CardTable 差 98 行），排查与复用成本反而高于直接搜源码。
- 建议：用一个只读脚本从源码重算行号并生成表格；若无法稳定维护，删除行号列改为"文件 + 类型名"（检索仍可用），或让 find-control 实时按类型名定位。

### A1-08 [P2][不一致] 版本唯一来源仍是 2.51.1，但代码与自检已把 2.52 的 schema 8 / modern 默认当作现状
- 位置：Directory.Build.props:12；对照 src/Contracts/Core/Settings.cs:13、src/Core/AppearanceCatalog.cs:17、src/SelfTest.cs:2623
- 事实：构建版本、manifest appVersion（MirrorpondHUD.csproj:109 传 $(Version)）都是 2.51.1；但代码注释与自检用例把 v7→v8、modern 默认标为"2.52"并已实现，说明 HEAD 行为已进入 2.52。
- 后果：发布 zip / appVersion 与实际存储格式（8）和默认外观（modern）错位，用户、issue、回滚无法按版本对应；直接违反 AGENTS §8/§9"版本号唯一来源"的发布纪律。
- 建议：若本批即发布 2.52，升 <Version> 并同步 README/文档；否则把 2.52 注释与已实现行为明确标为"未发布"，避免产物版本误导。

### A2-03 [P2][不一致] 「纯文字卡」用 Kind == "infotext" 字面量在 UiKit 与宿主各判一套，插件无法声明
- 位置：`src/UiKit/CardMeta.cs:19`（相关 `src/Ui/OverlaySurface.cs:308`、`src/Ui/Screenshots.cs:296`）
- 事实：UiKit 负责铭牌/页脚的 `CardMeta.Enabled` 直接按内置卡 Kind 判断：`return !string.Equals(config.Kind, "infotext", StringComparison.OrdinalIgnoreCase);`；宿主渲染侧判断粒子聚字资格：`if (!string.Equals(_metaConfig.Kind, "infotext", StringComparison.OrdinalIgnoreCase)) return false;`。
- 后果：(1) 同一判定分散在 UiKit 与宿主两处，任一处改动即产生"有铭牌却允许粒子聚字"的用户可见不一致；(2) 第三方纯文本卡无法声明"不要铭牌"，会被强行挂上 M6 编号/页脚；(3) 内置卡改名时两处行为同时静默改变，且没有断言锁住。
- 建议：把该属性并入契约（ICardModule 增加 `bool ShowsMeta`，或复用 SupportsContent/IsInteractive 的既有语义），UiKit 只读契约布尔；短期至少把字面量收敛成 UiKit 的单个公开常量，宿主不再自带一份。

### A3-08 [P2][不一致] 速查表把 CardInlineRing 标成「0 消费者」，实际 Data/Account 两张卡都在用
- 位置：`docs/guides/ui-control-catalog-UiKit控件速查表.md:42`（图例）、`:177`（CardInlineRing 行）、`:287`（汇总断言）
- 事实：表自己在 :42 定义 `⚪ 未使用 = 除自身外无消费者 = 0`；:177 的 CardInlineRing 行状态列是 ⚪，结论列却写「优先复用（Data/Account 已接线）」；:287 又断言「**⚪ 完全未使用（0）**：当前无此类控件」。实际 `AccountCard.cs:1776 new CardInlineRing(row.Label)`、`DataGaugeView.cs:86` 声明并 `:391` 实例化，至少两个消费者。
- 后果：§4.1 唯一的防重复入口给出与事实相反的信号——按表判断「紧凑环没人用」就会新写一个环，正是该表要拦的事；同一行内状态列与结论列自相矛盾，读者不知道该信哪个，表整体的可信度被这一行拖累。
- 建议：修正该行状态为「已使用（2）」并更新计数与汇总；在 find-control.ps1 里把「登记状态」与「源码消费者数」分两列输出，避免再次手工漂移。

### A4-04 [P2][不一致] 同一个 `Data.GpuIndex` 被三种不同顺序解释，多卡机上一张卡上的利用率与温度来自不同物理卡
- 位置：`src/Metrics/MetricEngine.cs:265`-`269`、`src/Metrics/NvidiaSmi.cs:132`-`143`、`src/Ui/SettingsDeviceCatalog.cs:74`
- 事实：(a) 利用率：`keys.Sort(...)` 后按 LUID 字符串排序取第 index 个；(b) 温度/显存/功耗：交给 nvidia-smi，按 CSV 行号（PCI 总线顺序）取；(c) 设置页下拉只按"LUID 去重后的个数"生成 `GPU {i}（独立统计）`，没有任何一处把三种顺序对齐。历史审阅（deep-code-audit 的 W2）当时标为"未确认是否会选错卡"，本次核对了设置页生成逻辑，确认三处语义互不相干。
- 后果：多卡机器上选 "GPU 1"，卡片上的「利用率」来自 LUID 排序第二张、温度/显存来自 PCI 顺序第二张——同一张卡片内两个指标指向不同物理卡，属静默错误数据；用户按 GPU1 100% 判断负载时结论可能完全错。
- 建议：统一到"物理卡身份"而非序号：nvidia-smi 的 `--query-gpu=index,pci.bus_id` 与 PDH 的 LUID 无法直接对齐时，至少让下拉项文案由同一份枚举提供（`SettingsDeviceProvider` 输出带 bus id 的稳定键），并把 GpuIndex 的语义写进 `Settings.cs` 注释与设置页标签；短期最小修法是把 nvidia-smi 也改成按 LUID 排序后的同一序号（需先能取到该卡的 bus id）。

### A4-05 [P2][不一致] 卡片状态/布局从 .bak 恢复后不隔离损坏主文件，下一次成功写入会把坏内容顶掉唯一好备份
- 位置：`src/Core/CardStateStore.cs:42`-`53`、`src/Core/CardStateStore.cs:94`、`src/Core/CardLayoutStore.cs:102`-`114`、`src/Core/CardLayoutStore.cs:156`（写入侧 `src/Core/AtomicFile.cs:121`）
- 事实：两个 Store 的 Read/Load 在 "主文件不是合法 JSON" 时只 `Log.Warn` 然后读 `.bak`，**不重命名/不复制现场**；而 Write/TrySave 一律 `AtomicFile.Write(path, text, true)`，落盘走 `File.Replace(tmp, path, backup, true)`——Replace 的语义是把**当前主文件**（即那份损坏文件）搬去当 `.bak`。相比之下 `ConfigStore.TryBackupBroken()` 会先把坏文件隔离成 `.broken-yyyyMMdd-HHmmss-fff`。
- 后果：恢复成功后第一次写入就把唯一的好备份替换成损坏内容；下次再损坏（写盘中断、断电、并发截断）时主/备双坏，卡片状态或用户保存的 12 个布局直接丢失，而 `ConfigStore` 同一场景是可恢复的——两套存储对同一失败模式的保护等级不一致。
- 建议：Read/Load 命中损坏分支时先把主文件复制/改名为 `.broken-<时间戳>`（与 ConfigStore 同名规则），再读 `.bak`；两处共用一个 `AtomicFile.QuarantineBroken(path)`，并让 `.broken` 也进 `CleanupBrokenBackups` 的保留策略。

### A6-03 [P2][不一致] 棘轮口径只统计裸 CheckBox，裸 ComboBox/Slider 完全不被统计，与 AGENTS §4.1.5 的禁令不对齐
- 位置：`tools/check-settings-controls.ps1:343`（只匹配 `<CheckBox`）、`src/Ui/SettingsWindow.xaml:438`、`:605`、`:616`
- 事实：XAML 里仍有 `LayoutCombo`（裸 ComboBox）、卡片间距 `Slider`（0–120）、卡片预设 `ComboBox`，脚本对 XAML 的 ComboBox/Slider 没有任何计数或禁用规则；四类「恒 0」禁用模式也只覆盖 `src/Ui/Settings/**/*.cs` 里的 `new CheckBox/ComboBox/Slider(`。
- 后果：把 CheckBox 迁完、基线降到 0 之后门禁会亮绿灯，但同一批手摆 Grid + 裸下拉/滑杆还留在窗口里——门禁通过 ≠ 纪律满足，后续维护者会以脚本为准继续添加同类控件；且这三处同时绕开了设置窗统一样式（无 `SettingsSelect/SettingsSlider` 样式 key）。
- 建议：给 XAML 增加 `settingswindow.bare-select` / `bare-slider` 两个基线键（当前值 1/1，随迁移只降），或把这两类也纳入「恒 0 禁用模式」并先迁移再启用。

### A6-05 [P2][不一致] 卡片编辑器的常驻/动效/间距/预设改动不走 `UiChanged`：实时预览不更新，「修改」页计数与标题星号滞后一拍
- 位置：`src/Ui/SettingsWindow.xaml:567`、`:573`、`:605`、`:616`（无 Click/ValueChanged/SelectionChanged 处理器）；`src/Ui/SettingsWindow.xaml.cs:530`（`UiChanged`）、`src/Ui/SettingsWindow.Experience.cs:60-63`（唯一自动捕获源是 TextBoxBase.TextChanged）
- 事实：这四类控件靠双向绑定直接写 `CardEditor._config`，属性 setter 只 `Raise(...)`；窗口级捕获只有文本框 TextChanged 这一条，`RequestLivePreview`/`QueueDraftCapture` 都由 `UiChanged()` 或显式调用触发。
- 后果：打开设置窗切「常驻 / 动效」、拖间距、换预设后，叠层实时预览不变、标题不出现 `*`、「修改」页条目不增加，直到用户下一次点击某设置行（`TrackDraftTarget` 会先 `CaptureDraft`）才补上——用户会以为改动没生效或没被记录。关闭时的 `IsDirty` 回读兜底（`SettingsWindow.xaml.cs:576-607`）能防丢改动，但状态显示已经不一致。
- 建议：给这四处加与 XAML 迁移一致的处理器（或让 `CardEditor` 暴露一个 `Changed` 事件，由窗口挂到 `UiChanged`），保证卡片级编辑与普通设置行走同一条脏/预览/草稿管线。

### A5-04 [P2][不一致] 扫码登录把接口响应体拼进异常文案并原样写日志，与同仓库「不打印响应体」的纪律相反
- 位置：`src/Plugins/Account/QrLoginDialog.cs:134`（异常来源 `src/Plugins/Account/SklandLogin.cs:175`、`:183`；对照 `src/Plugins/Lyrics/BilibiliClient.cs:796-809` 与其「不打印响应体」注释）
- 事实：`SendAsync` 对非 2xx 抛 `new HttpRequestException($"HTTP {(int)response.StatusCode}：{Trim(body)}")`，对非 JSON 抛 `"接口返回的不是 JSON：" + Trim(body)`（`Trim` 截 160 字）；`QrLoginDialog` 的 catch 把 `ex.Message` 原样写进 `mirrorpond.log`。同仓库 B 站客户端明确不打印响应体（player/v2 会回显 IP / 城市），日志只出主机名。
- 后果：扫码换凭据链路（`token_by_scan_code` / `oauth2/v2/grant` / `generate_cred_by_code`）一旦遇到网关错误页或回显请求体的服务端错误，cred / salt / 会话标识会被写进持久日志文件；这与账号卡「日志只出现字段名」的既有纪律（`src/Plugins/Account/Providers/AccountSecrets.cs:42-43`）冲突，构成凭据泄漏面。
- 建议：异常文本只保留状态码与清洗后的业务 `msg`（`EnsureOk` 已有该路径），响应体仅用于解析；`QrLoginDialog` 记录前再投影一次「只记状态与原因」。
### 4.2 不正确（3 条）

### A4-02 [P2][不正确] DXGI 错误码常量写错：锁屏/拔屏/改分辨率后不会立即重建复制对象
- 位置：`src/Ui/DesktopFrameSource.cs:46`-`47`（判定处 `src/Ui/DesktopFrameSource.cs:400`）
- 事实：真实值是 `DXGI_ERROR_ACCESS_LOST = 0x887A0026`、`DXGI_ERROR_NOT_FOUND = 0x887A0002`；代码里的 `0x887A002A` 是 `DXGI_ERROR_CANNOT_PROTECT_CONTENT`，`0x887A002D` 是 `DXGI_ERROR_SDK_COMPONENT_MISSING`。出处为本机 Windows SDK 10.0.26100.0 的 `winerror.h`：59360 `DXGI_ERROR_NOT_FOUND 0x887A0002L`、59490 `DXGI_ERROR_ACCESS_LOST 0x887A0026L`、59499 `DXGI_ERROR_WAIT_TIMEOUT 0x887A0027L`（与代码一致）、59528 `DXGI_ERROR_CANNOT_PROTECT_CONTENT 0x887A002AL`、59556 `DXGI_ERROR_SDK_COMPONENT_MISSING 0x887A002DL`。
- 后果：锁屏、RDP 接入、改分辨率/缩放、切换全屏游戏后 `AcquireNextFrame` 返回的正是 0x887A0026，`hr == DxgiErrorAccessLost` 永不成立 → 不 `DropDuplication()`，只能靠 `_failures > 3` 走 EnterDead + 退避。即用户解锁后玻璃要等 30 秒以上才恢复（且退避期越长越久），而正确行为是立刻重建、亚秒级恢复。
- 建议：改为 0x887A0026 / 0x887A0002，并加一条断言常量与 `<dxgi.h>` 取值一致的注释（项目零依赖，只能手写，注释里写明来源）。

### A5-01 [P2][不正确] DPAPI 加密失败时 AI 对话卡静默清空用户 API Key
- 位置：`src/Plugins/Chat/ChatSettings.cs:112`（对照 `:88`；触发点 `src/Plugins/Chat/ChatCard.cs:108`）
- 事实：`Normalize()` 在 `SecretStore.TryProtect` 失败时直接 `ApiKey = ""`，无日志、无 UI 状态、无返回值；同文件 `SetApiKey` 的同一失败会 `Log.Error("API Key 加密失败，保留原 Key，新 Key 未保存")`。账号卡同类场景（`src/Plugins/Account/Providers/AccountSecrets.cs:111-116`）会 `Log.Error` 并把字段名留在 `extras.SecretError` 上给用户看。 复核修正：**并非完全无日志**——`SecretStore.TryProtect` 会 `Log.Warn("加密失败，拒绝明文保存: …")` 并设置 `LastError`（`src/Contracts/Core/SecretStore.cs:73-78`）；缺的是 ChatSettings 消费 `LastError` 并在卡面提示，`SetApiKey`（`:88-91`）与 `AccountSecrets`（`src/Plugins/Account/Providers/AccountSecrets.cs:111-116`）都会让失败可见。故由 P1 降为 P2（见 §6.5）。
- 后果：域账号漫游、服务账户、DPAPI 策略受限或凭据文件损坏时，用户原本可用的 Key 在一次 Load 后就被抹掉并随下一次保存落盘；卡面只回到「还没配置」，用户分不清「没填」与「加密失败」，重填后还可能再次被抹掉。这是 AGENTS §5「失败必须可见」明确禁止的静默降级，且直接丢用户配置。
- 建议：失败分支改为「清空落盘字段 + `Log.Error`」，并在 ChatSettings 上留一个不参与序列化的内存标志（或复用 `ApiKeyUnreadable` 语义），让 `ChatCard.ConfigHint()` / `IdleHint()` 显示「Key 加密失败，已清除，请重填」；不要静默改写用户配置。
### A5-03 [P2][不正确] WASAPI 回环 `Drain` 在 `GetBuffer` 成功后提前 return，没有 `ReleaseBuffer`
- 位置：`src/UiKit/Audio/AudioCaptureService.cs:605`（正常出口 `:628-631`，上限常量 `:88`，契约注释 `:69`）
- 事实：`GetBuffer` 返回成功后，`if (frames == 0 || frames > MaxFramesPerPacket) return 0;` 直接返回，跳过唯一一处 `Capture.ReleaseBuffer(frames)`（位于 only 覆盖取样分支的 try/finally 内）。类头注释写明「`GetBuffer` / `ReleaseBuffer` 严格在同一线程交替」。
- 后果：只要末端拿到一次异常帧数（虚拟声卡、独占抢占、驱动异常），捕获端就停在「缓冲区已锁」状态，后续 `GetBuffer` 返回 `AUDCLNT_E_OUT_OF_ORDER`，`Drain` 返回负 HRESULT → 会话判失败并重建。用户看到可视化反复报设备错误、没有数据，而日志只有泛化错误码，无法归因到这个未释放分支。
- 建议：把上限判断移进 `try { … } finally { Capture.ReleaseBuffer(frames); }`（`frames == 0` 也照常释放），异常帧数按「跳过本包」处理并记一条可归因的状态 / `LogThrottle`。
### 4.3 重复（9 条）

### A2-06 [P2][重复] 截图/自检工具链按具体插件 Kind 取模块，缺卡时拿占位模块仍报成功
- 位置：`src/Ui/Screenshots.cs:296`（相关 `:495`、`:500`、`:701`）
- 事实：截图与自检代码按字面量取模块：`string fallback = CardRegistry.Get("infotext").DefaultContent;`、`Kind = "dropstation"` 配 `CardRegistry.Get("dropstation") as IRichCardModule`、`foreach (string kind in new[] { "media", "media", "command" })`。
- 后果：`CardRegistry.Get` 对未知 Kind 返回 UnavailableCardModule 而不是 null，因此**插件缺失/改名时截图路径不会失败**——只画一张"插件不可用"占位卡并照常退出 0，UI 自查门禁变成假绿；`Get("infotext").DefaultContent` 同理，缺卡时模板回退成占位文案且无告警。
- 建议：截图路径改用 `CardRegistry.TryGet`，未命中即 Log.Error 并计入失败数（与"失败数即退出码"口径一致）。

### A3-01 [P2][重复] 「直角/圆角/分段」词表三处各解析一次，未知值回落三种不同默认
- 位置：`src/Plugins/Data/DataCard.cs:362`、`src/Plugins/Account/AccountCard.cs:98`、`src/UiKit/CardProgressBar.cs:50`（默认见 `:65`）
- 事实：同一套形态词汇在 UiKit、Data、Account 各有一份归一化，且兜底互不相同：UiKit 解析器 `default: return CardMeterShape.Auto`；Data `NormalizeShape(...) ?? ShapeRound`；Account `"square"→ShapeSquare、"round"→ShapeRound、否则 return ShapeSegmented`，缺省值也直接写 `extras.DisplayShape = ShapeSegmented`（:116）。中文别名「直角/圆角/分段」只存在于 UiKit 的解析器，两张卡只认英文单词；标签表（Data `ShapeLabels`、Account `ShapeLabelOf`）也各有一份。
- 后果：配置里一旦出现拼错或新版本写入的新值，三处给出三种观感且都不报错（Data 静默变圆角、Account 静默变分段、UiKit 静默 Auto 走旧路径）。新增一种形态要同步改：两份词表 + 两份中文标签 + 两份设置页下拉 + 两份自检（`DataCard.cs:272` 断言 `ShapeOfDisplay(shape) != Auto`），漏一处就是「设置里能选、卡片不认」的用户可见不一致。
- 建议：把词表 + 中文标签 + 归一化收敛到 Contracts（`CardMeterShape` 或新的 `DisplayShape`），UiKit 与两张卡都调它；Auto 只保留「未设置」语义，不再兼任未知值兜底。

### A3-02 [P2][重复] UiKit 用反射读 StyleSettings 的 ProgressShape/RingShape，而 UiKit 早已静态依赖 StyleSettings
- 位置：`src/UiKit/CardProgressBar.cs:36`（`:41` 取字段、`:70-83` 兜底）、对应字段 `src/Contracts/Core/Settings.cs:1186`
- 事实：`CardMeterShapeParser` 通过 `typeof(StyleSettings).GetField(name, BindingFlags.Public | BindingFlags.Instance)` 反射取两个样式字段，字段缺失或异常时 `return CardMeterShape.Auto`。但同文件已把 StyleSettings 当字段类型（`StyleSettings _style;`，:114），`CardDataControls.cs:619` 更在编译期用 `_style.Foreground` —— UiKit→Contracts 的引用早就成立，反射是过期的工作区（注释所称「字段尚未存在」已不成立：Settings.cs:1186 已落库，:133-134 也已归一化）。
- 后果：该字段不在 §4「不得改动」的保护范围内，谁改名字（或把它拆成按卡类型分表）都不会编译失败：全局「直角/分段」令牌静默失效，所有卡的进度条/圆环一起回退旧观感；字段缺失分支连 `Log.Warn` 都没有（只有异常分支记日志），属于一次没有任何信号的全局 UI 回归。
- 建议：直接读 `_style.ProgressShape` / `_style.RingShape`，删掉 FieldInfo 与 Auto 兜底；`Parse(string)` 保留给第三方 manifest 的旧值即可。

### A3-03 [P2][重复] 卡片设置页三套表单、三档标签列宽（88/90/118），UiKit CardSettingsForm 被两条主路径绕开
- 位置：`src/Plugins/Command/CommandCardEditor.cs:21`（`:238-251` 手拼行）、`src/Plugins/DropStation/DropStationCard.cs:276`（`StationEditor` 见 `:253`）、对照 `src/UiKit/CardFormControls.cs:1413` 与 `src/UiKit/SettingsFormProfile.cs:17`
- 事实：正统路径是 `CardSettingsForm`/`CardFormRow`（标签列宽 `LabelWidth = 118`、`RowSpacing = 8`、`LabelFontSize = 12`，SettingsFormProfile.cs:17/20/23）；但 `CommandCardEditor` 自造 `const double LabelWidth = 88;` 并写了自己的 `Row(label, content)`、`Title()`、`Hint()`、`NumberBox()`、`BindInt()`，行内直接 `new ComboBox { Width = 260 }`、`new TextBox`；`DropStationCard.StationEditor` 干脆是 `StackPanel` + `new TextBlock { Width = 90 }` + 裸 `ComboBox`(320)/`TextBox`(60)/`CheckBox`。第三方统计：使用 CardSettingsForm 的文件 Accounts 3 / AudioVisualizer 7 / Command 2 / Data 6 / Lyrics 8，DropStation 0。此外设置页 ComboBox 存在三种写法（UiKit `CardSelect`、C# 裸 `new ComboBox`、XAML `<ComboBox>`：ChatCardSettingsView.xaml:65、MediaCardSettingsView.xaml:30/73），`SettingsWindow.xaml:92-96` 甚至需要窗口级隐式样式来统一原生 ComboBox 的弹层/圆角。
- 后果：同一个设置窗里三张卡的表单标签列宽是 88 / 90 / 118 三种，行距与描述行位置也对不齐；裸控件不吃 `CardFormRow` 的标签字号与 `Add*` 的联动/描述钩子，`CardSettingsForm` 上以后统一改行距或加「重置为默认」按钮时这两处必须再抄一遍；外观一致性目前靠 `SettingsWindow.xaml` 的窗口级样式兜底，插件设置视图一旦在别处宿主（浮窗/内联编辑器）就回退。AGENTS §4.1 第 5 条要求新增设置行用 `Add*`/`Card*` 控件、不手摆 Grid 与裸 ComboBox，这两处是直接违例（棘轮只扫 `src/Ui/Settings/**`，插件不受约束）。
- 建议：两个编辑器改 `CardSettingsForm`；若「卡片内的紧凑编辑器」确有差异需求，把它做成 UiKit 的第二个 `SettingsFormProfile` 档（例如 Compact=88/6/12），而不是每个插件自带一份常量。若 Lead 认定 §4.1 #5 也覆盖插件设置页，本条应升 P1。

### A3-04 [P2][重复] Account 插件两名提供方逐字复制 5 个 JSON 助手与同一个 HttpClient 工厂，并已开始分叉
- 位置：`src/Plugins/Account/Providers/KuroProvider.cs:332-392`、`src/Plugins/Account/Providers/MiHoYoProvider.cs:328-401`
- 事实：`Info()`、`Text()`、`FirstNonEmpty()`、`Append()`、`Shorten()` 两个文件逐字相同（`Append`: `string.IsNullOrEmpty(detail) ? extra : detail + " · " + extra`；`Shorten`: 160 字符截断加 `…`）；`CreateClient()` 结构相同、只差 UA 字符串（`"okhttp/3.12.0"` vs `"okhttp/4.8.0"`）与同一个 12s 超时。差异已经出现：Kuro `Int(obj, name, fallback = 0)` 单函数，MiHoYo 拆成 `Int(obj,name)` + `IntOf(value)` 两函数，且 MiHoYo 另有 `Long()` 而 Kuro 没有。
- 后果：改 UA、超时、截断长度（160 这个数字同时决定 UI 里省略号位置）都要改两处，漏改就出现同一插件内两张卡截断长度/超时不一致；`Int` 的签名分叉说明复制后已经开始各自演化，第三个提供方（同目录已有 Skland）大概率再抄第三份。
- 建议：在插件内建 `internal static class ProviderJson`（Info/Text/FirstNonEmpty/Append/Shorten）+ 一个 `Http.Create(ua, seconds)`，两个提供方改为调用；UA 可留参数。

### A3-05 [P2][重复] JSON 两栈并存：手写 Contracts.Json 与 7 个插件文件里的 System.Text.Json，宽容规则各写一遍
- 位置：`src/Contracts/Core/Json.cs:21/142/149/159`、`src/Plugins/Account/AccountCard.cs:1243`（`:1319-1321`）、`src/Plugins/Account/Providers/MiHoYoProvider.cs:330`、`src/Plugins/Lyrics/BilibiliClient.cs:600`
- 事实：Contracts 有一套手写 JSON（`Serialize`/`Deserialize<T>`/`BindNode<T>`/`Parse`）；插件里另有 7 个文件直接 `JsonDocument.Parse` + `TryGetProperty` 遍历（Account/Kuro/MiHoYo/Skland/Bilibili/Lyrics）。因为 STJ 侧没有绑定到 DTO 的统一入口，每个提供方都得自带「字符串数字也接受」的宽容读取（Kuro:337-344、MiHoYo:330-342），而 Contracts.Json 的数值绑定走另一套规则。
- 后果：同一份接口响应在「宿主读取路径」和「插件读取路径」上对字段缺失/类型不符的容忍度不同，排查时必须先确认是哪套解析器；新增一个 API 提供方要再写一遍宽容 helper（已发生两次）；两套解析器的错误文案与日志格式不同，「失败可见」的呈现也随之分裂。注意 STJ 属 BCL，不违反 §1「零 NuGet」，问题是「两套语义」而非依赖。
- 建议：明确边界并写进 AGENTS §3 或插件指南：「插件解析远端 JSON 用 STJ，落地与跨边界数据用 Contracts.Json」；同时把 `IntOf/Text/FirstNonEmpty` 这类宽容读取收敛到 Contracts 的一个 `JsonRead` 静态类，插件只保留一次 `JsonDocument` 解析。

### A3-06 [P2][重复] 数字输入四份自研、解析口径三种，非 zh-CN 区域输入的小数被静默丢弃
- 位置：`src/Ui/SettingsWindow.xaml.cs:931`、`src/Ui/Settings/Sections/AppearanceNumberRow.cs:152`、`src/UiKit/CardFormControls.cs:548`、`src/Plugins/Command/CommandCardEditor.cs:219`、`src/Plugins/DropStation/DropStationCard.cs:413`
- 事实：UiKit 已有 `CardNumberInput`（CardFormControls.cs:456），但 Command / DropStation / Lyrics 的设置页仍各自 `new TextBox` 配自己的 `NumberBox()`/`BindInt()`/`ParseInt()`（LyricsCard.cs:159-166 的偏移框也是裸 TextBox）。解析口径三种：①只认 CurrentCulture（SettingsWindow.xaml.cs:931、AppearanceNumberRow.cs:152）；②先 CurrentCulture 再 Invariant 兜底（CardFormControls.cs:548-549）；③完全不传 NumberStyles/CultureInfo（CommandCardEditor.cs:219、DropStationCard.cs:413，走的是 CurrentCulture 默认）。
- 后果：de-DE 等以逗号作小数点的区域，用户在设置行输入「1.5」→ 解析失败 → 直接 `return fallback`（默认值），既无提示也无任何 `Log` 调用，违反 AGENTS §5「降级原因必须进日志」；同一段文本粘到歌词卡的偏移框却能被接受，同一个设置窗出现两套行为。数字输入失去 `CardNumberInput` 自带的上下限/焦点校验，三个编辑器各写一遍。
- 建议：三处改 `CardNumberInput`，解析收敛到 `NumericText.TryDouble(text, fallback, out string reason)`（先当前文化、再 Invariant），失败时把 reason 交给设置页状态行并 `Log.Warn`。

### A3-09 [P2][重复] 13 个 UiKit 公开类型未登记速查表，且没有校验器，音频可视化整栈对检索不可见
- 位置：`docs/guides/ui-control-catalog-UiKit控件速查表.md`（全文）、`tools/find-control.ps1:284/291`、`src/UiKit/UiLoadShed.cs:15/70`
- 事实：对 305 行做词边界匹配，`ColorTextMode`、`HudTypography`、`UiLoadShedLevel`、`UiLoadShed`、`AudioCaptureState`、`AudioCaptureStatus`、`AudioCaptureService`、`AudioFormatInfo`、`AudioFormatConverter`、`AudioVisualizerSettings`、`AudioVisualizerView`、`AudioFrameSnapshot`、`SpectrumAnalyzer` 全部零命中；`tools/` 下只有 `find-control.ps1`（查表）与 `check-settings-controls.ps1`（只管设置窗裸控件），没有「公开类型必须出现在表里」的检查。find-control.ps1:291 自己也写着「M1 门禁上线后会直接算失败」，说明门禁尚未落地。
- 后果：整条音频可视化栈（采集服务 + 视图 + 频谱分析 + 三个状态类型）和全局帧预算闸门 `UiLoadShed` 对 `find-control.ps1` 完全不可见——下一个要做频谱/音频采集/掉帧降级的人只会看到兜底列表，于是写出第二份。§4.1 第 1 步的「先查表」在这批类型上等于空转，维护成本随 UiKit 增长线性上升。
- 建议：先补登记这 13 个（至少 Audio* 五类 + UiLoadShed 两类型）；再加 `tools/check-ui-catalog.ps1`：反射 UiKit 公开类型与表内类型名做差集，缺失即失败，照 `check-empty-catches.ps1` 的做法先落基线只降不升。

### A6-04 [P2][重复] `EndfieldStyleSettings` 有三套手写/反射克隆，`Clone()` 无任何调用点
- 位置：`src/Contracts/Core/EndfieldStyleSettings.cs:48`（`public EndfieldStyleSettings Clone()`）、`src/Core/AppearanceBaseline.cs:195`（`CloneStyle` Json 往返）、`src/Core/AppearanceBaseline.cs:223`（`CloneEndfield`）
- 事实：`Clone()` 逐字段手写 8 个字段，`CloneEndfield` 又逐字段手写同样的 8 个字段，`CloneStyle` 用 Json 序列化往返克隆整棵 `StyleSettings`；`Clone()` 全仓无调用点（grep 只命中定义行）。
- 后果：新增一个 Endfield 字段时要在两处手写拷贝里各补一行，漏一处即出现「套用外观包 / 抓取基线后该字段被静默清空或回退默认」——且因为 `CloneStyle` 走 Json、`CloneEndfield` 走手写，两条路径行为还不一致（Json 路径会带上 Normalize 后的值，手写路径复制当前引用值）。
- 建议：删除 `Clone()`（无调用点）或让它成为唯一实现，`CloneEndfield` 改为调用它；若保留 Json 往返，则 `Clone` 也委托 `AppearanceBaseline.CloneStyle`，只留一条克隆路径。

### 4.4 不忠于模块化（8 条）

### A2-01 [P2][不忠于模块化] UiKit 用反射按字符串读 StyleSettings 的形态字段，而字段早已存在；改名即全线静默降级
- 位置：`src/UiKit/CardProgressBar.cs:36`（相关 `:41`、`:70`–`:83`；对照 `src/Contracts/Core/Settings.cs:1186`）
- 事实：注释仍以"字段还不存在"为理由用反射——"为什么用反射：StyleSettings.ProgressShape / RingShape 由设置任务单独落库，UiKit 不能反向依赖一个尚未存在的字段"；但两个字段早已落地为 `public string ProgressShape = Settings.DefaultShape;`（`:1186`）与同形的 RingShape（`:1189`）。反射取不到字段时既不抛也不记日志，直接回落 Auto。
- 后果：进度条/圆环形状是本仓库少数"全局令牌"。字段一旦被改名、搬移或改成属性（GetField 只找字段），`ShapeField()` 返回 null，**9 张卡的所有进度条与圆环静默退回 Auto**：没有日志、没有自检失败、没有编译错误。UiKit→Contracts 的这条绑定因此完全绕过编译器，也绕过了 AGENTS §4 红线 5 要求评估的 apiVersion/contractsVersion 流程。
- 建议：直接读 `style.ProgressShape` / `style.RingShape`（UiKit 已引用 Contracts，编译期可用），删除 `CardMeterShapeParser.ShapeField` 与两个静态 FieldInfo；`Parse(string)` 保留给主题文件解析。

### A2-02 [P2][不忠于模块化] 「添加卡片」弹窗在宿主里 switch(kind) 硬编码 9 张卡说明，与注册表契约、插件指南自相矛盾
- 位置：`src/Ui/AddCardDialog.cs:48`（相关 `:50`–`:58`；对照 `src/Cards/CardRegistry.cs:11`、`docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md:36`）
- 事实：注册表注释宣告"设置页的「添加卡片」菜单、默认内容、渲染都从这里取，宿主里不再出现 switch(kind)"；插件指南宣告"新增内置卡 = 在 src/Plugins 新增一个插件工程，不需要改宿主"。而弹窗仍逐 Kind 写死文案。
- 后果：新增内置卡（以及任何第三方插件）**必须回到宿主改这个 switch**，否则只能落到通用文案；"新增卡不改宿主"的对外契约就此被打破。这也是模块元数据无法自描述的直接后果：说明文字同时存在于 manifest.name、module.DisplayName 与这张 switch 表三处。
- 建议：最小修法是把说明下沉到契约——给 ICardModule 增加可选 `Description`（附加式契约变化，不改既有成员，可不升 apiVersion），宿主只读 `module.Description ?? 通用文案`；短期至少删掉该 switch，统一用"插件卡片 · …"三段式，让宿主持有的卡片文案归零。

### A2-04 [P2][不忠于模块化] 三个顶层命名空间在 Contracts / 宿主 / 9 个插件里同名，边界只能靠人读 using 判断
- 位置：`src/Contracts/Cards/CardModule.cs:6`（同族 `src/Contracts/Core/Settings.cs` 的 `MirrorpondHUD.Core`、`src/Contracts/Ui/ThemeTokens.cs` 的 `MirrorpondHUD.Ui`）、`src/Cards/CardRegistry.cs:6`、`src/Plugins/Command/CommandSettings.cs:4`
- 事实：Contracts 声明 `MirrorpondHUD.Core`(18 文件) / `MirrorpondHUD.Cards`(5) / `MirrorpondHUD.Ui`(1)；宿主在同一套名字下另有 106 / 17 / 4 个文件；9 个插件共 42 个文件声明 `namespace MirrorpondHUD.Cards`、4 个文件声明 `namespace MirrorpondHUD.Core`（Command/CommandSettings.cs、Command/CommandRunner.cs、Chat/ChatSettings.cs、DropStation/CardJobQueue.cs）。于是 `src/UiKit/CardOverlayControls.cs:14` 的 `using MirrorpondHUD.Ui;` 指向 Contracts 的 ThemeTokens，而阅读者会以为是宿主 UI 层；`src/Cards/CardModel.cs:4` 的同一行才真的指向宿主 `src/Ui`。
- 后果：AGENTS §3 中最容易踩的"Contracts 不得反向引用宿主/UiKit/插件"**在源码层面无法用 using 行验证**——同一行 `using MirrorpondHUD.Core;` 在 Contracts 里是自引用、在 UiKit 里是跨程序集引用、在插件里又指另一份程序集。类型搬家可以静默穿过程序集边界（只有同名类型分属两程序集时才报 CS0433），当前"没报错"是巧合而非边界在生效。
- 建议：命名空间重命名成本过高，不做；改为加门禁——在 `src/SelfTest.cs:2749` 已有的"契约程序集名"断言旁补一条：`typeof(ICardModule).Assembly.GetReferencedAssemblies()` 不含 MirrorpondHUD / MirrorpondHUD.UiKit / MirrorpondHUD.Cards.*。这是把"反向依赖"从人工纪律变成门禁的最小改动。

### A2-05 [P2][不忠于模块化] 设置归一化（Cards 层）反向依赖宿主 Ui 的 internal 屏幕枚举
- 位置：`src/Cards/CardModel.cs:4`（相关 `:22`；被依赖方 `src/Ui/ScreenGeometry.cs:48`）
- 事实：`CardModel.Normalize` 是注入给 `ConfigStore.SettingsNormalizer` 的归一化入口，注释自称"放在模块层，配置文件本身只存数据"，却在每次 Load/Save 调用 `ScreenGeometry.Resolve(settings.Overlay);`，而 `ScreenGeometry` 是 `src/Ui` 下的 `internal static class`。
- 后果：(1) 装载层→UI 层形成反向依赖，Ui↔Cards 的命名空间环就此闭合（Ui→Cards 已有 22 处 using），任何"把卡片装配独立出去"的重构都会先撞上这个 internal 依赖；(2) 归一化本是纯逻辑，却隐式要求 System.Windows.Forms.Screen 可用，测试工程只能整体引用宿主 WinExe 才能跑（`tests/MirrorpondHUD.Tests/MirrorpondHUD.Tests.csproj:23`），无法做真正的无 UI 单测；(3) 与 AGENTS §3"跨边界共用代码放 Contracts 或 UiKit"不符——屏幕解析若要共用应放 Contracts。
- 建议：把 ScreenGeometry 下沉到 Contracts（它只做显示器身份解析），或把该调用移出 Normalize、改由宿主在应用 Overlay 时执行；两者都不改序列化 DTO。

### A2-07 [P2][不忠于模块化] CardRegistry 仍反射宿主程序集找"内置模块"，生产恒为 0，注册表日志与退出路径语义被架空
- 位置：`src/Cards/CardRegistry.cs:224`（相关 `:30`、`:154`、`:221`–`:249`）
- 事实：`Discover()` 扫描 `typeof(CardRegistry).Assembly` 里所有"无参构造的 ICardModule 实现"作为内置模块。宿主内唯一实现 `UnavailableCardModule` 需要 kind 参数、被过滤，因此 builtins 恒为空，日志固定输出"已注册内置卡片模块 0 个"；同时 `FallbackKind` 仍写死 `"infotext"`。
- 后果：(1) `_builtins` 是恒空字段，`ClearExternal()` 退化成"清成全空列表"，退出路径的真实行为与命名语义不符；(2) 宿主仍持有具体插件 Kind 作兜底，零模块时 `ResolveKind("")` 会产出宿主无法解释的 Kind；(3) 后续维护者读 `Discover()` 注释会以为"内置卡注册在宿主里"，与 AGENTS §3"9 张内置卡本身就是运行时 DLL 插件"相反。
- 建议：删除 Discover/_builtins/ClearExternal 的内置分支，注册表只接受 `Initialize(external)` 的显式输入；FallbackKind 改成不引用具体卡片 Kind 的占位语义。

### A2-12 [P2][不忠于模块化] 新增一张卡当前仍要改 5 处宿主/文档清单，其中两处是同一事实的双份硬编码
- 位置：`MirrorpondHUD.csproj:63`（同 `:75`）、`src/SelfTest.cs:2739`、`src/Ui/AddCardDialog.cs:50`、`README.md:34`
- 事实：现状清单——
- 后果：新增或下线一张卡是"改 5 个地方，漏一个就假绿或构建失败"的流程；第 1、2 组之间没有机械一致性保证——少了 ProjectReference 只影响构建顺序，少了 BundledCardPluginFile 则卡片静默不被发布，两种失败后果不同且都只在运行时暴露。
- 建议：让 `tools/write-manifests.ps1` 一并负责"发现 `src/Plugins/*/manifest.json` → 复制对应 DLL + 生成 manifest"，csproj 只保留一条 glob ItemGroup；`BuiltinKinds` 改为从 `plugins/cards/*/manifest.json` 读期望集合（保留"每个 manifest 都有对应已注册 Kind"的断言强度）；SelfTest 的默认布局断言保留但不再枚举 Kind 字面量。

### A2-13 [P2][不忠于模块化] ICardShellService 没有"读剪贴板文本"，插件只能裸调 System.Windows.Clipboard
- 位置：`src/Contracts/Cards/CardHostServices.cs:15`（能力缺口）、`src/Plugins/Account/AccountCard.cs:433`
- 事实：契约只提供 `TryGetClipboardFiles` / `TrySetClipboardText` / `GetFileIcon` / `BeginDragFiles` / `OpenPath` / `RevealPath`，没有读文本；于是账号卡直接 `if (!Clipboard.ContainsText()) return;` `text = Clipboard.GetText();`（`:434`、`:538` 同样）。宿主自己那套带重试的封装（`src/Ui/ClipboardService.cs`，3 次 × 30ms COMException 重试）插件拿不到。
- 后果：剪贴板被其它进程瞬时占用时，插件路径直接失败而宿主路径会重试，用户在"从剪贴板导入"与"宿主内粘贴"两条路径上得到不同成功率；更根本的是契约缺一项能力，插件就只能自己 P/Invoke 或抓窗口句柄——这正是 ICardShellService 注释要禁止的（"插件不该自己 P/Invoke 或抓窗口句柄"）。
- 建议：给 ICardShellService 增加 `bool TryGetClipboardText(out string text)`（附加式契约变化，不改既有成员形状，按 AGENTS §4 红线 5 记录一次 apiVersion/contractsVersion 评估），AccountCard 改走 `_host.Shell`。

### A6-02 [P2][不忠于模块化] 导航在 XAML、页目录、Tab 头三处各写一遍，`SettingsPageDefinition.Title/IconGlyph` 是不承担导航的死字段
- 位置：`src/Ui/SettingsWindow.xaml:281`（NavList 8 项）、`src/Ui/SettingsWindow.xaml:396`（Tabs 7 个 TabItem）、`src/Ui/Settings/SettingsSectionCatalog.cs:37`（PageList）、`src/Ui/Settings/SettingsPageDefinition.cs:27`、`src/Ui/Settings/SettingsPageDefinition.cs:30`
- 事实：页目录暴露 `Title`/`IconGlyph` 且注释自称「留给 M5/M6 的页壳收口」，但 `Title` 唯一消费者是 `SettingsPageHost.cs:105` 的失败文案，`IconGlyph` 全仓零消费者；真正决定导航的是 XAML 里 NavList 的 8 个 ListBoxItem 和 7 个 TabItem.Tag。
- 后果：增删一页要同步改三处字面量（NavList 项、TabItem、PageList），漏改即出现「导航项与页数不一致」；顺序错位还会踩 `SettingsWindow.xaml:324-325` 自己写下的坑（`ShowDraftChanges` 用 `Tabs.Items.Count` 当「修改」页索引）。模块化承诺（目录单一事实源）名不副实，维护者按 `IconGlyph` 改图标不会生效。
- 建议：让 NavList/Tabs 的标题与图标由 `PageDefinition` 生成（代码构建导航项），或删掉 `Title`/`IconGlyph` 并在目录注释里明说导航仍归 XAML，避免死字段误导。

## 5. P3 清单（29 条）

| ID | 维度 | 位置 | 问题 |
| --- | --- | --- | --- |
| A1-09 | 不一致 | Directory.Build.props:11；对照 AGENTS.md:147、MirrorpondHUD.csproj:104-116、src/Plugins/* | Directory.Build.props 注释仍写"6 个 manifest 由构建生成"，实际 9 个 |
| A1-10 | 不一致 | docs/planning/specs/2026-11-14-parallel-review-method-design-并行审阅方法设计.md:14、:78、docs/plannin | 并行审阅 spec/plan 仍把已不存在的 docs/changelog/version-history 当作公共写域 |
| A1-11 | 不一致 | docs/design/ui-liquid-glass-液态玻璃.md:495 | ui-liquid-glass 仍写"六张内置卡"，并要求往已停更的归档补版本记录 |
| A1-12 | 不一致 | docs/README.md:4；对照 docs/Prompt.md | docs/README 索引漏列 docs/Prompt.md，与"改文档必须同步本索引"的规则不符 |
| A1-13 | 不一致 | AGENTS.md:35、AGENTS.md:38；对照 src/Contracts/MirrorpondHUD.Contracts.csproj:6、src/UiKit/Mirror | AGENTS §3 程序集表把程序集写成 Contracts / UiKit，实际程序集名是 MirrorpondHUD |
| A1-14 | 不一致 | docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md:65、:70；对照 Directory.Build.props:13、samples/Ru | 插件指南要求插件与宿主使用同一个 net8.0-windows，宿主实际是 net8.0-windows10.0.190 |
| A2-08 | 重复 | src/Contracts/Core/DirectoryProbe.cs:13（调用方 src/Core/ConfigStore.cs:67、src/Contracts/Core/Lo | 契约程序集里放着只服务宿主的 internal 目录探测实现 |
| A2-09 | 不一致 | docs/Prompt.md:98（相关 :64） | 文档仍写"11 张内置卡"，仓库实际是 9 张 |
| A2-10 | 不一致 | src/Ui/CardEditor.cs:504（相邻 :507 同样过期） | 宿主注释指向已经搬进插件目录的文件路径 |
| A2-11 | 重复 | src/UiKit/Media/CardMediaView.cs:274（对照 src/UiKit/CliUi.cs:50） | UiKit 内仍有一份与 CardPalette.TryColor 完全等价的颜色解析包装 |
| A3-07 | 重复 | src/Plugins/DropStation/StationFileActions.cs:245-257、src/Plugins/Command/CommandRunner.cs:5 | 文件大小格式化三份，同一数值三种写法 |
| A3-10 | 重复 | src/Plugins/Command/CommandCardEditor.cs:88-98、src/Plugins/Lyrics/LyricsCard.cs:148-154、src/ | 「文本框 + 选择…按钮」路径行三处手拼，UiKit 无对应控件 |
| A3-11 | 重复 | src/Ui/OverlaySurface.cs:579-580、src/Ui/ParticleTextLayer.cs:470-471、src/Ui/TextCanvas.cs:62 | 30s 内联节流三处手写，与 LogThrottle 职责重叠 |
| A4-06 | 不一致 | src/Core/CardLayoutStore.cs:373 | 布局超过上限被静默截断，用户保存的布局无声消失 |
| A4-07 | 不正确 | src/Ui/CommandLineMode.cs:265（配合 src/Ui/CommandLineMode.cs:190 附近的 args.Remove） | GetOption 不判断"下一个 token 是开关"，--smoke --visible 会吞掉 --visible |
| A4-08 | 不正确 | src/Metrics/NvidiaSmi.cs:133-146 | nvidia-smi 输出末尾换行被当成"多一张卡"，最后一张卡的下标静默变 [N/A] 且不告警 |
| A4-09 | 不正确 | src/Ui/Native.cs:111-114 | ForceForeground 用裸 catch { return false; } 吞掉原因，热键抢前台失败查不到线索 |
| A4-10 | 不一致 | src/Ui/ScreenGeometry.cs:390-397（签名 src/Ui/ScreenGeometry.cs:330-351） | DPI 取不到时两级静默兜底成 96，且屏幕签名不含 DPI，缩放真变了也不会重建几何 |
| A6-06 | 不一致 | src/Ui/Settings/SettingsSectionCatalog.cs:11、src/Ui/Settings/SettingsSectionCatalog.cs:79-94 | 目录头注释说外观页「十一个分区」，实际注册 12 个 |
| A6-07 | 不一致 | src/Ui/SettingsWindow.xaml.cs:190-192（HookNavMotion 注释）、src/Ui/SettingsWindow.xaml:281-340 | 导航动效注释写「5 个 ListBoxItem」，实际 8 个 |
| A6-08 | 不一致 | src/Ui/Settings/Sections/AppearanceMarkdownSection.cs:78-85（对照 AppearanceThemeSection.cs:105 | Markdown 分区在 Reload（读取路径）里对共享工作树做 Normalize()，并冗余自赋值 _contex |
| A6-09 | 不一致 | src/Ui/Settings/SettingsResultProjection.cs:39-40 | 结果页借用控件的「冻结继承 DataContext」写成自赋值，语义与注释都不成立 |
| A6-10 | 不忠于模块化 | src/Ui/Settings/SettingsPageHost.cs:136（OrderBy(host => host.Section.Order)），各分区 Order 定义如 A | 分区 Order 是 12 个文件里各写各的常量，页壳只 OrderBy 不做重复/缺失校验 |
| A6-11 | 重复 | src/Ui/Settings/Sections/AppearanceThemeSection.cs:1059-1060、src/Ui/Settings/Sections/Appear | 页级 Reload 已重绑上下文后，Theme/Markdown 两分区又各自重复赋值 _context.Setting |
| A6-12 | 不一致 | src/Ui/Settings/AppearanceColorRegistry.cs:124-150（RegisterSource）、:81-117（AddRow 补接 _pendin | 颜色注册表以「行标题」作登记键，重复登记只 Warn 并丢弃后来者 |
| A5-05 | 不正确 | src/Plugins/DropStation/StationFileActions.cs:288（IsRootPath）、:333（FolderWouldContainReceive | StationFiles 一组 catch { return …; } 吞异常，其中两处是 fail-open 方向 |
| A5-06 | 不一致 | src/Plugins/Chat/ChatSettings.cs:60（对照 src/Plugins/Account/Providers/AccountSecrets.cs:79-84 | ChatSettings 把非 dpapi 的明文 Key 当可用，账号卡对同一情况明确拒绝 |
| A5-07 | 不一致 | src/Plugins/Media/MediaCardSettingsView.xaml.cs:348-349、:378-379 | 媒体设置页两处裸 catch { }，占用仓库唯一一份空 catch 预算且无说明 |
| A5-08 | 不正确 | src/Plugins/Account/QrLoginDialog.cs:103（Failed 分支 :112-116；界面文案 :53） | 扫码登录弹窗没有总时长上限，二维码失效后只改一行文字、不关窗 |

## 6. 交叉复核记录

审阅方法要求「作者 ≠ 审阅者」，P0/P1 必须交叉复核后才进正文。Lead 对全部 P1 与争议条目做了独立取证，结论如下。

### 6.1 撤回：A4-01（原 P1，DXGI 槽位）

原审阅按「IDXGIOutputDuplication 有 6 个公开方法」推算 `ReleaseFrame` 应为槽位 11，判定 `src/Ui/DesktopFrameSource.cs:33` 的 `SlotReleaseFrame=14` 越界，并推断「帧永不释放 → 第二次 AcquireNextFrame 恒 INVALID_CALL → GPU 读屏静默退化为 GDI」。**该结论错误，已撤回。**

取证：`C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\shared\dxgi1_2.h` 的 `IDXGIOutputDuplicationVtbl`（:347 起）实际含 15 个槽位——QueryInterface 0、AddRef 1、Release 2、SetPrivateData 3、SetPrivateDataInterface 4、GetPrivateData 5、GetParent 6、GetDesc 7（:402）、AcquireNextFrame 8（:408）、GetFrameDirtyRects 9、GetFrameMoveRects 10、GetFramePointerShape 11（:438）、MapDesktopSurface 12（:450）、UnMapDesktopSurface 13（:456）、ReleaseFrame 14（:460）。头文件比公开文档列出的 6 个方法多 3 个，代码常量与注释完全正确。撤回记录保留在此，避免后续审阅重复误判；同文件 :31-34 的 GetDesc/Acquire 槽位同样正确。

### 6.2 降级：A3-06（P1 → P2）

数字输入 4 份实现、3 种 culture，后果是 de-DE 环境输入 `1.5` 静默变 `15` 或回落且无日志——属于「数值偏差 + 静默」，不产生数据丢失或崩溃，按定级标准不构成 P1。降为 P2，修复建议不变（统一走 `CardNumberInput` 或固定 InvariantCulture 并把解析失败写日志）。

### 6.3 拆分：A4-03（门禁盲区 P1 / 实例 P2）

原条目把「棘轮盲区」与「RenderScheduler 占位符空白」混为一谈。复核后门禁盲区按 P1 处理（影响的是全部失败可见性纪律），单个实例的后果按 P2 描述：占位符最多空白约 120ms，下一 tick 自愈，但全程零日志。两者在 §3 与 §4 分开表述，修复动作合并为一次。

### 6.4 合并与去重

| 处理 | 条目 | 说明 |
| --- | --- | --- |
| 同一处、两面 | A2-01 与 A3-02 | 同为 UiKit 反射读 `StyleSettings.ProgressShape/RingShape`；正文分别按「不忠于模块化」和「重复」记录取证，修复动作只做一次 |
| 同类、口径不同 | A1-06 与 A3-09 | 速查表漏登记公开类型；A1-06 走文档口径、A3-09 走类型清单口径，合并为一次登记动作 |
| 重复赋值 | A6-08 与 A6-11 | 同一处 `_context.Settings` 冗余赋值，正文只保留一处描述 |
| 并入 | A6-01 → C-01 | 同一处棘轮红灯，C-01 补 CI 维度后不再单列 |
| 剔除 | A4-01 | 见 6.1，假阳性 |

正文共 68 条：P0 0、P1 5、P2 34、P3 29（其中两组为「同一修复动作的两面」，实际修复项约 66 个）。

### 6.5 降级与复核：A5-01（P1 → P2）、A5-02（维持 P1）

- **A5-01 降为 P2**：切片称「无日志」，复核发现 `SecretStore.TryProtect` 已有 Warn 且提供 `LastError`；真正缺陷是调用方不消费该状态、卡面无法区分「没填」与「加密失败」。仍属静默改写用户配置，保留 P2 排期。
- **A5-02 维持 P1**：静态链路已逐段核对（`AccountCard` 未覆写 `UpdateContent`、视图 readonly 捕获旧树引用、`RebindSlot` 只换 `slot.Config`、签名未变时只调空实现）。运行时确认点：改一次任意设置并保存后，检查 `settings.json` 该卡 `extras.Salt`/`extras.Uid` 是否随刷新变化；若不变化即证实本条。该确认需要启动应用，属本轮「未做的验证」。
- 两条均已登记在 `.tmp/review/a5-plugins-uikit.md` 的「待复核」清单中。

### 6.6 接受现状：A2-04（三个同名顶层命名空间）

复核后决定**不改代码**，理由留档：

- 同名的是 `MirrorpondHUD.Cards` / `MirrorpondHUD.Core` / `MirrorpondHUD.Ui` 三个**命名空间前缀**，分属 Contracts、宿主与 9 个插件三个程序集。改名会波及每个 XAML 的 `x:Class`、`clr-namespace` 映射、P/Invoke 帮助类的 `using`，以及插件源里对 `MirrorpondHUD.Cards.*` 契约类型的引用——属于 AGENTS §9「不顺手大移动文件」明确要避免的改动。
- 真正要防的是「Contracts 反向引用宿主」，这条已有硬门禁：`tests` 与 `--selftest` 都会校验契约程序集不得引用宿主/UiKit/插件（A2-04 本轮补的断言见 §9.2），比命名空间命名更能兜住回归。
- 因此把 A2-04 从「待修」改为「接受现状 + 门禁兜底」，并在 §5 的 P3 之外单列，避免下一轮重复讨论。若将来出现真正的类型名冲突（同名类型被两个程序集导出），再按「Contracts 加 `C` 前缀」的最小改动处理。
## 7. 统计与修复顺序

### 7.1 按维度

| 维度 | 条数 | 典型代表 |
| --- | --- | --- |
| 不一致 | 33 | A1-01 schema 7/8、A1-05 外观包 3/4 与默认 endfield/modern、A4-04 GPU 下标三义 |
| 重复 | 15 | A3-03 三种表单写法、A3-06 四份数字输入、A3-01 三处形状词表 |
| 不忠于模块化 | 11 | A2-01 反射读设置字段、A2-02 弹窗硬编码 kind、A2-12 新增卡要改 5 处 |
| 不正确 | 9 | A4-02 DXGI 错误码、A4-03 空 catch 盲区、A4-05 .bak 被坏文件顶替 |

### 7.2 建议修复批次（一次提交一个主题）

1. **批次 1（门禁可信）**：C-02 → C-01 → C-03 → A4-03。先让红灯真实、可修、在 CI 可见，再谈其余。
2. **批次 2（文档契约）**：A1-01、A1-02、A1-05、A1-06、A1-08。
3. **批次 3（正确性与失败可见）**：A4-02、A4-05、A4-04。
4. **批次 4（模块化主路径）**：A2-01、A2-02、A2-05、A2-12、A2-13。
5. **批次 5（重复收敛）**：A3-03、A3-06、A3-01、A6-04。
6. **批次 6（P3 清扫）**：按文件归并，一次一个文件域。

### 7.3 未决问题

- A4-04（GPU 下标三义）需真机多卡确认口径：以 LUID 排序、以 nvidia-smi 行号、还是以去重个数为准。
- A3-03（三种表单写法）是否升 P1，取决于 AGENTS §4.1 第 5 条是否覆盖「插件自绘设置页」；当前文本只约束 `src/Ui/Settings/**`。
- A1-08（版本号 2.51.1 与代码已按 2.52/schema 8 演进）属发布节奏问题，需随本轮 J4 迭代决定是否发布。

## 8. P1 修复记录（2026-12-13 同轮落地）

审阅定稿后按 §7.2 批次 1～2 先修 P1。写域互斥：`README*` 由 docs-auditor 改，`src/Plugins/Account/**` 由 plugin-auditor 改，宿主三处静默 catch 由 host-auditor 改，其余（XAML、棘轮脚本与基线、CI）由 Lead 改；agent 全程不 build，构建与自检由 Lead 串行收口。

| ID | 处置 | 落地位置 | 验证 |
| --- | --- | --- | --- |
| C-02 | 重写 CI：manifest 校验改为按 `src/Plugins` 动态枚举，逐个比对 `id`/卡片版本/`appVersion`，并新增设置控件棘轮步骤 | `.github/workflows/build.yml`（58 行） | 本地用等价 PowerShell 跑通：`host=2.51.1 verified 9 plugin manifests, bad=0` |
| C-01 | 卡片编辑器的「常驻」「动效」两处裸 `<CheckBox>` 改为 `<ui:CardToggle>`，不再碰 `SettingsWindow.xaml.cs` 绑定；基线同步降到 0 | `src/Ui/SettingsWindow.xaml:4,567,573`；`tools/settings-control-baseline.txt` | `check-settings-controls.ps1` 通过（裸 CheckBox 0 / 基线 0）；`--screenshot-settings` EXIT=0，见 §8.3 |
| A1-01 | README 与 README.en 四行改为 SchemaVersion=8，并把迁移口径写成「只保留 v6→v8 与 v7→v8 两段」 | `README.md:82,101`；`README.en.md:81,100` | 与 `Settings.cs:17`、`SettingsLoader.cs:51,68` 逐条对照 |
| A4-03 | 门禁侧：`check-empty-catches.ps1` 增加「静默 catch」独立棘轮与 `tools/silent-catch-baseline.txt`；代码侧：三处单行吞错补可见失败 | `tools/check-empty-catches.ps1`、`tools/silent-catch-baseline.txt`；`src/Ui/RenderScheduler.cs:255-259`、`src/Ui/Native.cs:111-115`、`src/Core/CardStateStore.cs:64-77` | 棘轮输出「空 catch 27/27、注释体 23 处、静默 59/59」并通过；`--selftest --isolated` 0 |
| A5-02 | 账号卡写回从「构造时捕获旧树」改为「写入时解析当前树」：新增 `FindLiveCard()`/`PersistCredentialFields()`/`Refresh()`，并覆写 `UpdateContent` 把最新 context 灌给视图 | `src/Plugins/Account/AccountCard.cs:214-233,1650-1655,1757-1828,2045,2072` | 静态复核（基类签名 `RichCard.cs:48`、`_config.SetExtras` 清零、花括号配平）；运行期路径待人工复验，见 §8.4 |

### 8.1 修复后门禁实跑（Lead 串行，2026-12-13）

| 门禁 | 结果 |
| --- | --- |
| `dotnet build -c Release` | **0 警告 0 错误**（12.9s，9 份 manifest 由构建生成） |
| `tools/check-empty-catches.ps1` | 通过：空 catch 27 = 基线 27；注释体 23 处（需人判断）；静默 catch 59 = 基线 59 |
| `tools/check-settings-controls.ps1` | 通过：`SettingsWindow.xaml` 裸 `<CheckBox>` 0 = 基线 0；模块裸控件 0；`HudColorPicker.Pick` 越界 0 |
| `tests/TestRunner` | `passed=360 failed=0 skipped=0` |
| `MirrorpondHUD.exe --selftest --isolated` | 退出码 **0** |
| CI manifest 校验（本地等价命令） | `verified 9 plugin manifests, bad=0` |
| `--screenshot-settings` | EXIT=0，1120×1458 PNG，两处开关渲染为方形勾选框 |

### 8.2 修复过程中新发现的坑（已修，记录口径）

1. **XAML 反射构造不吃可选参数**：`CardToggle(string text = null)` 只有一个带参构造，`<ui:CardToggle/>` 在 `DefaultBinder.BindToMethod` 处抛 `NullReferenceException`（`--screenshot-settings` 必崩）。已补 `public CardToggle() : this(null) { }`。这条对后续任何「把 UiKit 控件写进 XAML」的改动都成立，可作为 A2-12（新增卡要改多处）之外的模板。
2. **PowerShell 5.1 + 无 BOM 的 UTF-8 脚本 = 解析炸**：`tools/*.ps1` 原有 UTF-8 BOM，用普通 UTF-8 写回会丢 BOM，中文注释被按 ANSI 拆成乱码，脚本报 `ParserError`。写工具脚本后必须确认首字节仍是 `EF BB BF`。
3. **`String.Split("<Version>")` 在 PowerShell 里绑到 `char[]` 重载**：按字符逐个拆，实测 `hostVersion` 得到 `P`，于是 9 份 manifest 全报 `appVersion mismatch`。已改 `[regex]::Match(..., '<Version>([^<]+)</Version>')`。
4. **设置控件棘轮只判「高于基线」**：目标低于基线时只提示、不报错，所以基线从 1 降到 0 是安全的；但反过来若把基线写低而不修代码，门禁会红——这条行为要在脚本注释里保留。
5. **静默 catch 口径**：判据为「catch 体非空，且体内既不出现 `Log.`/`LogThrottle`/`Trace.`/`Debug.`/`throw`/`LastError`/`.Message`，也没有 `// allow-silent-catch:` 标记」。初始 59 处，棘轮只降不升；`allow-silent-catch` 的良性竞态豁免留给后续批次逐条补，不在本轮抬高基线。

### 8.3 视觉自查

`--screenshot-settings` 输出 `.tmp/review/p1-settings.png`（1120×1458）：卡片编辑器「名称」行右侧的两个开关已由裸 `<CheckBox>` 换成 `CardToggle`，与下方 Data/DropStation 卡片内的方形勾选框同款，未出现系统默认外观或两套勾选框混排。

### 8.4 需要人工复验的运行期路径

- A5-02：账号卡可见时打开设置窗，改一个不影响内容签名的字段（如刷新间隔）并保存 → 卡片不重建、不重新取数据；之后触发的 401 salt 续期应写入 `settings.json` 的 `cards[].extras.salt`（改前会停在旧对象上被覆盖）。
- C-01：真机打开设置窗，确认「常驻」「动效」的勾选、ToolTip、`ResidentEnabled` 禁用态与选中框视觉均正常（截图只覆盖默认态）。

### 8.5 本轮未修（仍在 P2/P3）

`C-03`（CI 仍不跑 `--selftest` / `TestRunner` / 截图）、`A5-01`（DPAPI 失败时卡面不区分「没填」与「加密失败」）、`A1-02`/`A1-03`/`A1-05`/`A1-06`/`A1-07`/`A1-08`、`A4-02`/`A4-04`/`A4-05`、`A2-*`、`A3-*`、`A6-03` 等，按 §7.2 的批次 3～6 继续。
## 9. P2 修复记录（第二轮，2026-12-13）

P1 收口后按 §7.2 的批次 3～6 继续推 P2。四路并行、写域互斥：文档归 p2-docs，宿主/存储/Metrics 归 p2-host，UiKit 与插件归 p2-uikit，设置窗归 p2-settings；契约、版本号、门禁脚本与 CI 由 Lead 改，agent 全程不 build，构建/自检/截图由 Lead 串行收口（同 §8 口径）。

### 9.1 文档侧（p2-docs）

| ID | 处置 | 落地位置 |
| --- | --- | --- |
| A1-02 | 架构文档改为「当前 8」，v7 不再是终点：写清 v6→v8（2.24.0）与 v7→v8（2.52）两段一次性迁移 | `docs/architecture/cards-architecture-卡片架构.md`（Schema 一节） |
| A1-03 | 运行时卡片扩展文档的「状态」段改为 9 张内置卡、启动日志按实际计数、迁移口径同步 v6→v8/v7→v8 | `docs/architecture/runtime-card-extensions-运行时卡片扩展.md` |
| A1-04 | 主题文档的份数改为 8，补 `modern.mptheme`（默认）与 `cyberpunk.mptheme` | `docs/design/theme-system-主题系统.md` |
| A1-05 | 外观包改为 4 个内置（modern/endfield/arknights/wuling），默认 `modern`，旧 id 归一到 `modern` | `docs/design/theme-system-主题系统.md`（外观包一节） |
| A1-06 | 速查表补登记 16 行（音频可视化 9 个、`UiLoadShed`/`UiLoadShedLevel`/`ScreenRect`、`ColorTextMode`/`HudTypography`、`SettingsControlStyles`、`HudDialogResult`），总览重算为 104（🟢53 / 🟡23 / 🔵24 / ⚪0 + 4 个 `*SelfTest`），删掉 `CardIcon` 重复行 | `docs/guides/ui-control-catalog-UiKit控件速查表.md` |
| A1-07 | 选「脚本重算行号」而不是降级标注：新增 `tools/regen-control-catalog-lines.ps1`（`-Check` 只校验），首轮修正 43 行 | `tools/regen-control-catalog-lines.ps1`、速查表 |
| A1-08 | 版本唯一来源由 2.51.1 提到 2.52.0（代码与自检早已按 2.52 / schema 8 / modern 默认实现） | `Directory.Build.props`（见 9.5） |
| A3-08 | `CardInlineRing` 从「0 消费者」改为「🟢 已使用（2）：Data / Account」 | 速查表 |
| A3-09 | 与 A1-06 同源，一并补齐；并新增登记门禁 `tools/check-ui-catalog.ps1` + `tools/ui-catalog-baseline.txt`（基线 0） | 同上 |

### 9.2 宿主 / 存储 / Metrics（p2-host）

| ID | 处置 | 落地位置 |
| --- | --- | --- |
| A4-02 | DXGI 常量改为 `DXGI_ERROR_ACCESS_LOST=0x887A0026`、`DXGI_ERROR_NOT_FOUND=0x887A0002`，注释带 `winerror.h` 行号；锁屏/拔屏/改分辨率后能立即重建复制对象 | `src/Ui/DesktopFrameSource.cs`（常量区） |
| A4-05 | 新增 `AtomicFile.QuarantineBroken`（改名为 `path.broken-yyyyMMdd-HHmmss-fff`，同毫秒追加 `-2/-3`）与 `PruneBrokenBackups`（保留 3 份）；只在「读到内容但非合法 JSON」时隔离，读失败不动文件 | `src/Core/AtomicFile.cs`、`src/Core/CardStateStore.cs`、`src/Core/CardLayoutStore.cs` |
| A4-04 | 新建 `src/Metrics/GpuIdentity.cs` 作为 LUID 排序的唯一入口，并在文件头写清三义差异；`NvidiaSmi` 改为按显式 index 列取卡并校验，顺带修掉 CSV 末尾空行多算一张卡（A4-08） | `src/Metrics/GpuIdentity.cs`、`src/Metrics/NvidiaSmi.cs`、`src/Metrics/MetricEngine.cs` |
| A2-07 | 删掉 `CardRegistry` 的 `_builtins` / `Discover` 反射路径，未命中改用 `"unavailable"` 而不是编造内置模块 | `src/Cards/CardRegistry.cs` |
| A2-04 | 部分修：自检新增「契约程序集不得引用宿主/UiKit/插件」断言（遍历 `ICardModule` 程序集的引用名） | `src/SelfTest.cs` |

### 9.3 UiKit 与插件（p2-uikit）

| ID | 处置 | 落地位置 |
| --- | --- | --- |
| A5-01 | DPAPI 失败不再静默清 Key：改为 `Log.Error` + 清 `ApiKey` + `ChatSettings.ApiKeyProtectFailed`，卡面三处提示区分「没填」与「加密失败」 | `src/Plugins/Chat/ChatSettings.cs`、`src/Plugins/Chat/ChatCard.cs` |
| A5-03 | WASAPI 回环只在 `finally` 里 `ReleaseBuffer(frames)`；超限走 `continue` + `LogThrottle.Failure` | `src/UiKit/Audio/AudioCaptureService.cs` |
| A5-04 | 部分修：二维码登录错误只保留状态码 + 业务 msg，响应体不再拼接、不再写日志；非 JSON 只回「错误页，响应体已忽略」 | `src/Plugins/Account/QrLoginDialog.cs` |
| A3-01 | 形态词表收敛到 `src/Contracts/Core/CardShapes.cs`（英文四值 + 中文标签「直角/圆角/分段」+ `Normalize/NormalizeExplicit/Labels`），UiKit / Data / Account 全部改用它 | `src/Contracts/Core/CardShapes.cs`、`src/UiKit/CardProgressBar.cs`、`src/Plugins/Data/DataCard.cs`、`src/Plugins/Account/AccountCard.cs` |
| A3-02 / A2-01 | 删除反射读字段：`CardProgressBar` 直接读 `style.ProgressShape` / `style.RingShape` | `src/UiKit/CardProgressBar.cs` |
| A3-04 | 新建 `ProviderJson`（`Info/Text/FirstNonEmpty/Append/Int/IntOf/Long/Shorten/CreateClient`，UA 作参数，12s 超时与 160 字截断保持不变），两名提供方改为调用 | `src/Plugins/Account/Providers/ProviderJson.cs`、`KuroProvider.cs`、`MiHoYoProvider.cs` |
| A2-03 | `ICardModule` 增加默认实现 `ShowsMeta => CardModuleDefaults.ShowsMeta(Kind)`，字符串判断只留在 Contracts；`CardMeta` 与 `OverlaySurface` 的 `"infotext"` 字面量清零，未升 `apiVersion`/`contractsVersion` | `src/Contracts/Cards/CardModule.cs`、`src/Contracts/Cards/CardModuleDefaults.cs`、`src/UiKit/CardMeta.cs`、`src/Ui/OverlaySurface.cs` |
| A2-06 | 截图/自检工具链改走 `CardRegistry.TryGet`，未命中 `Log.Error` 并返回 false，不再拿占位模块报成功 | `src/Ui/Screenshots.cs`、`src/Ui/OverlaySurface.cs` |

### 9.4 设置窗（p2-settings）

| ID | 处置 | 落地位置 |
| --- | --- | --- |
| A6-03 | 部分修：三处裸 `ComboBox` / 一处裸 `Slider` 迁到 `CardSelect` / `CardSlider`（二者只有带参构造，用 `<ContentControl Loaded="…">` 宿主在 `Loaded` 里建实例；`LayoutCombo` 保留为 `ComboBox` 并指向 `CardSelect.InnerComboBox`，事件签名不变）；棘轮补 `bare-select` / `bare-slider` 两键；剩 1 处 `TokenCombo` 调试下拉未纳入 | `src/Ui/SettingsWindow.xaml`、`src/Ui/SettingsWindow.xaml.cs`、`tools/check-settings-controls.ps1`、`tools/settings-control-baseline.txt` |
| A6-05 | 新增 `CardEditorToggleChanged`（常驻/动效 Checked+Unchecked）、间距 `ValueChanged`、预设 `SelectionChanged` 都调 `MarkDirty()`；程序性回填用 `_cardControlSyncing` 守卫，避免开机即脏 | `src/Ui/SettingsWindow.xaml`、`src/Ui/SettingsWindow.xaml.cs` |
| A2-02 | `AddCardDialog.Describe` 删掉整段 `switch(kind)`，改 `module.Description` 优先 + 三档通用文案 | `src/Ui/AddCardDialog.cs`、`src/Contracts/Cards/CardModule.cs` |
| A6-02 | 删掉不承担导航的 `SettingsPageDefinition.Title/IconGlyph`，构造改为 `(string id, params Func<…>[])`；工厂失败文案改通用句 | `src/Contracts/Ui/SettingsPageDefinition.cs`、`src/Ui/Settings/SettingsPageHost.cs`、`src/Ui/Settings/SettingsSectionCatalog.cs`、`tests/MirrorpondHUD.Tests/SettingsSectionsTests.cs`、`MotionPageTests.cs` |
| A6-04 | 删掉零调用的 `EndfieldStyleSettings.Clone()`，`CloneEndfield` 改走 JSON 往返并补 `FooterText ??= ""` | `src/Contracts/Core/EndfieldStyleSettings.cs`、`src/Core/AppearanceBaseline.cs` |

### 9.5 Lead 收口：版本、契约、构建样板与门禁

- **A1-08**：`Directory.Build.props` 的 `Version` 由 2.51.1 提到 **2.52.0**；同处注释「6 个 manifest」改为「9 个」（A1-09）。9 份 manifest 由构建重新生成为 `version=2.52.0`。
- **A2-12（部分）**：宿主 `MirrorpondHUD.csproj` 的 9 条插件 `ProjectReference` 收敛为一条通配 `<ProjectReference Include="src\Plugins\*\*.csproj" ReferenceOutputAssembly="false" />`；`BundledCardPluginFile` 的 id→dll 映射仍保留（MSBuild 读不到 `manifest.json` 求 id）。
- **构建期守卫**：`tools/write-manifests.ps1` 末尾按每份源码 manifest 的 `assembly` 反查 `bin/Release/plugins/cards/<id>/<assembly>`，缺失即 `throw`——「漏配 `BundledCardPluginFile` → 卡片静默不发布」从静默失败变成构建失败。
- **契约**：`ICardModule` 新增 `string Description => null;` 默认实现（理由写进注释：为什么进契约而不是弹窗里 `switch(kind)`，且默认实现不升 `apiVersion`），配合 A2-02。
- **门禁口径**：`tools/check-settings-controls.ps1` 增加 `bare-select` / `bare-slider` 两类统计与基线键；基线由 `bare-select=1`、`bare-slider=0` 记录迁移后的剩余量。
- **CI**：`.github/workflows/build.yml` 在设置控件棘轮之后新增两步——`check-ui-catalog.ps1`（A1-06）与 `regen-control-catalog-lines.ps1 -Check`（A1-07）。
- **静默 catch**：`src/Plugins/Account/SklandLogin.cs` 的 `catch (JsonException)` 前置 `// allow-silent-catch: 原因已经写进调用方可见的错误文案…`（响应体可能回显 cred/salt，按安全要求不落日志）。

### 9.6 P2 修复后门禁实跑（Lead 串行，2026-12-13）

| 门禁 | 结果 |
| --- | --- |
| `dotnet build -c Release` | **0 警告 0 错误**（9 份 manifest 重新生成，`version=2.52.0`） |
| `tools/check-empty-catches.ps1` | 通过：空 catch 27 = 27；注释体 23；静默 catch **59 = 59** |
| `tools/check-settings-controls.ps1` | 通过：裸 `<CheckBox>` 0 = 0；裸 `ComboBox` 1 = 1；裸 `Slider` 0 = 0；模块裸控件 0（豁免 2） |
| `tools/check-ui-catalog.ps1` | 通过：UiKit 公开类型 104 个，速查表登记 107 项，**未登记 0**（基线 0） |
| `tools/regen-control-catalog-lines.ps1 -Check` | 通过：341 行行号一致，1 行指向非 UiKit 源（跳过） |
| `tests/TestRunner` | `passed=360 failed=0 skipped=0` |
| `MirrorpondHUD.exe --selftest --isolated` | 退出码 **0** |
| `--screenshot-settings` | EXIT=0，1120×1458 PNG |
| `dotnet format --verify-no-changes` | 通过（首轮报 241 处 `ENDOFLINE`，集中在两处新文件与 `MirrorpondHUD.csproj` 被写成 LF；统一为 CRLF 后复跑 EXIT=0） |
| `--screenshot-cards` | EXIT=0，1240×1283 PNG；数据仪表圆环 23/40/48/12%、文件中转站 5 项正常（`CardRegistry` 去掉 Discover 后内置卡仍全部可见） |

### 9.7 新坑（本轮踩到并已规避）

1. **`<ui:CardToggle Content="…"/>` 的文案会被 BAML 静默丢弃**：实测同一元素上 `Tag`、`Text`、`IsEnabled` 都正常，唯独 `Content` 落到构造器写的空串（`Local` 值 `''`），标签消失、只剩 15px 方框。规避方式是 XAML 里统一写 `Text="常驻"`（`CardToggle.Text` 是文案入口）；已在 `SettingsWindow.xaml` 注释里留痕，`--screenshot-settings` 复核「☑ 常驻 ☑ 动效」正常。
2. **`tools/write-manifests.ps1` 的 `assembly` 字段自带 `.dll`**：按 `id\<assembly>.dll` 拼会得到 `…Chat.dll.dll`，守卫必须直接 `Join-Path $id $assembly`。
3. **`ForEach-Object` 收尾多写一个 `)`**：构建期脚本报 `Unexpected token ')'`，看起来像引号问题，实际是管道块括号不配平。
4. **PowerShell 5.1 读中文 JSON/manifest 默认按 ANSI**：本地复现 CI 时必须显式 `-Encoding UTF8`，否则 `ConvertFrom-Json` 报 `Invalid object`（CI 用 `pwsh` 无此问题）。
5. **`run_code` 里用 JS 模板字面量拼 PowerShell** 会被反引号/引号反复咬：改用「字符串数组 + `join("\n")`、每行双引号、PS 内部单引号」；UTF-8 BOM 丢失的问题本轮第三次出现，写 `tools/*.ps1` 后必须确认首字节仍是 `EF BB BF`。

### 9.8 视觉自查

`--screenshot-settings`（`.tmp/p2-settings.png`，1120×1458）：卡片编辑器「名称」行右侧两个开关已显示「☑ 常驻」「☑ 动效」；外观页布局/预设/卡片间距三处由裸控件换成 `CardSelect`/`CardSlider` 后，标签与控件基线对齐、未出现两套下拉外观。`--screenshot-cards`（`.tmp/p2-cards.png`，1240×1283）：数据仪表圆环与文件中转站列表正常，说明 `CardRegistry` 删除反射 `Discover` 后内置卡注册与「新增卡片」弹窗文案（走 `module.Description`）都还在。

### 9.9 剩余未修（P2 余量 9 条）

- **未修（5 条）**：A2-05（`CardModel.Normalize` 反向依赖 `src/Ui` 的 `ScreenGeometry`，需要先把几何口径下沉到 Contracts）、A2-13（`ICardShellService` 缺「读剪贴板文本」，涉及 contracts 增量）、A3-03（卡片设置页三套表单/三档标签列宽）、A3-05（`Contracts.Json` 与 7 个插件里的 `System.Text.Json` 两栈并存）、A3-06（数字输入四份实现、三种 culture，需统一到 `CardNumberInput`）。
- **部分修（4 条）**：A2-04（只加了自检门禁，三个同名顶层命名空间未动）、A2-12（插件引用已通配、manifest 已加守卫，`BuiltinKinds` 与文档清单仍是手写）、A5-04（`QrLoginDialog` 已改，`SklandClient.cs` 仍把响应体前 160 字拼进错误）、A6-03（三处 XAML 已迁，`TokenCombo` 调试下拉仍在，基线记 1）。
- **P3 29 条**未在本轮处理。
## 10. 第三轮修复记录（P2 余量与 P3 清扫，2026-12-13）

第二轮收口后剩 P2 余量 9 条、P3 29 条。第三轮仍按「写域互斥 + Lead 唯一收口」推进：`src/Contracts`、`src/Core`、`SelfTest` 归 fix-contracts；`src/Ui`（除设置目录与 `SettingsWindow.*`）与 `src/UiKit` 归 fix-ui；设置目录与 `SettingsWindow.*` 归 fix-settings；9 个插件源码归 fix-plugins；`docs/**` 与 `AGENTS.md` 归 fix-docs。agent 一律不 build / 不自检，构建、自检、截图与格式检查由 Lead 串行执行。

### 10.1 P2 余量处置

| ID | 处置 | 落地位置 | 备注 |
| --- | --- | --- | --- |
| A2-05 | **已修**：`ScreenInfo`/`ScreenGeometry` 整体下沉到 Contracts（新文件），删除 `src/Ui/ScreenGeometry.cs`；Contracts 增加 `UseWindowsForms`（与宿主同一 `Screen.AllScreens` 坐标源）与 `InternalsVisibleTo("MirrorpondHUD.Tests")`。`Cards → Contracts` 单向，环已断 | `src/Contracts/Core/ScreenGeometry.cs`（新）、`src/Contracts/MirrorpondHUD.Contracts.csproj`、`src/Contracts/AssemblyInfo.cs` | 命名空间刻意保留 `MirrorpondHUD.Ui`：20+ 宿主调用点与测试按它引用，改命名空间等于把一次下沉变成本轮写域外的全仓重排；边界现由 csproj 决定 |
| A2-13 | **契约与宿主已修，插件调用方未迁**：`ICardShellService` 末尾追加 `bool TryGetClipboardText(out string text)`（带默认实现，返回 false + 空串，不破既有实现者）；宿主 `CardShellService` 委托 `ClipboardService.TryGetText`（3×30ms COM 重试），最终失败 `Log.Warn` 后返回空串 | `src/Contracts/Cards/CardHostServices.cs`、`src/Ui/CardShellService.cs` | `apiVersion` 不升（仍为 2）；`ScreenshotShell` 走默认实现，未强改 |
| A3-03 | **已修**：Command 与 DropStation 的设置行改用 `CardSettingsForm` 的 `Add*`，删掉自造的行/标签（88）与裸 `StackPanel` + 裸控件（90）；标签列宽统一走 `CardFormRow` 的 118 几何 | `src/Plugins/Command/CommandCardEditor.cs`、`src/Plugins/DropStation/DropStationCard.cs` | 两处根元素各包一层转发面板（`CommandEditorPanel` / `StationEditor`）实现 `ICardFormControl`，因为 `CardSettingsForm` 是 sealed 且宿主只认 `CreateEditor` 的根元素 |
| A3-05 | **部分修**：账号卡两名提供方逐字复制的 JSON 助手与 HttpClient 工厂收敛为 `ProviderJson`（仍是 STJ，但同一函数不再两份、不再人肉同步 12s 超时）；`SklandClient`/`SklandLogin` 的错误文案截断统一走它 | `src/Plugins/Account/Providers/ProviderJson.cs`（新）、`KuroProvider.cs`、`MiHoYoProvider.cs` | 真正换到 `Contracts.Json` 的前置条件是补「读取 API」（类型判定 / `TryGetProperty` / 数组遍历 + 宽容默认值），见 10.6 |
| A3-06 | **已修**：UiKit 新增 `CardNumberInput.TryParseNumber(string, out double)`（先 CurrentCulture、再 InvariantCulture）；`BehaviorSections` 4 处、DropStation 与 Command 的插件侧解析全部收口过去，失败写设置窗状态行 + `Log.Warn`；`SettingsWindow.xaml.cs` 那份无调用方的 `ParseDouble` 直接删除 | `src/UiKit/CardFormControls.cs`、`src/Ui/Settings/Sections/BehaviorSections.cs`、`src/Plugins/DropStation/DropStationCard.cs`、`src/Plugins/Command/CommandCardEditor.cs`、`src/Ui/SettingsWindow.xaml.cs` | 删除死代码而不是留空壳包装，避免下一次又变成一份新实现 |
| A5-04 | **已修**：`SklandClient` 的 HTTP 失败只保留状态码 + 业务 `msg`，非 JSON 错误页固定输出「响应体已忽略」，响应体不落错误、不落日志；`SklandLogin`、`QrLoginDialog` 同一口径（去换行、限 160 字） | `src/Plugins/Account/SklandClient.cs`、`SklandLogin.cs`、`QrLoginDialog.cs` | 注释写明原因：错误页可能原样回显请求里的 `cred`/`salt` |
| A2-12 | **已修（全自动版）**：删掉手写 `BuiltinKinds`，改为从部署目录的 `builtin.*/manifest.json`（显式 UTF-8）+ `LastLoadReport.Handles` 对齐得到 Kind；`CheckManifestVersions` 的硬编码 9 改成实际部署数（为 0 时 FAIL） | `src/SelfTest.cs` | 9 份 manifest 都没有 `kind` 字段、id 与 Kind 也不同名（`builtin.audiovisualizer` ↔ `audio-visualizer`），所以 Kind 只能从已加载模块读——这正是「新增一张卡不必回头改自检」的关键 |
| A6-03 | **已修（余量）**：`SettingsWindow.xaml` 最后一处裸 `ComboBox`（TokenCombo）迁到 `CardSelect`（`ContentControl Loaded` 建实例，取不到 `ContentBox` 时退回 `ElementName` 绑定并 `Log.Warn`），`bare-select` 基线 1 → 0 | `src/Ui/SettingsWindow.xaml`、`tools/settings-control-baseline.txt` | 事件方法名 `InsertTokenClick` 未动 |
| A2-04 | **接受现状**（不改代码，理由见 §6.6） | — | 边界已由 SelfTest 的引用表门禁兜底 |

### 10.2 P3 清扫（29 条）

| 组 | 条目 | 处置 |
| --- | --- | --- |
| 文档 | A1-09 ~ A1-14、A2-09 | A1-09 程序集清单计数、A1-10 并行审阅 spec 的 `docs/changelog` 公共写域、A1-11「六张内置卡」、A1-13 AGENTS 程序集名、A1-14 插件 TFM、A2-09「11 张内置卡」均已改；顺带清掉 4 处「六张卡」与 3 处旧 TFM、2 处已删目录引用。**A1-12 改判误报**：`docs/Prompt.md` 被 `.gitignore` 忽略、自身也写明不进仓库，索引规则只覆盖入库文档，补进去就是公开死链 |
| 宿主 | A2-08、A2-10、A4-06、A4-07 | A2-08 **裁决不改**：`DirectoryProbe` 被契约层 `Log.cs` 在宿主初始化前使用，迁宿主会让 Log 反向依赖，迁回又回到重复——已在文件注释固化裁决。A2-10 过期路径注释、A4-06 布局超限丢弃改为「继续扫完 + 计数进 `LastLoadWarning` + `Log.Warn`」（设置窗状态行已有消费方）、A4-07 `GetOption` 增加 `sourceToken` 出参并把 `--smoke --visible` 修好，另抽出 `RemoveOption` 统一摘除「名 + 值 + `--name=…`」 |
| 正确性 | A4-08 ~ A4-10、A5-05 ~ A5-08 | NvidiaSmi 改按 index 列、`ForceForeground` 补 `Log.Warn`、DPI 三级兜底各记 `LogThrottle` 且签名纳入缩放；`StationFileActions` 7 处吞异常全部带日志、两处 fail-open 改 fail-closed；聊天卡明文 Key 改为「可用但可见」并一次性告警；Media 两处裸 catch 合并为无异常路径；扫码弹窗新增 180s 总时长与幂等 `FinishAsync`（超时/失败都关窗并留结论） |
| 重复 | A2-11、A3-07、A3-10、A3-11 | A2-11 删掉与 `CardPalette.TryColor` 等价的私有解析；A3-07 Command 的字节格式化对齐 DropStation 口径（第三处其实是速率格式化，属 Contracts，未动）；A3-10 新增 UiKit `CardPathRow` 并把 Command/DropStation/Lyrics 三处手拼路径行换掉；A3-11 抽出 `UiLogGate`（`internal`，不进插件 ABI），一次换掉 5 处内联 30s 节流——刻意不复用 `LogThrottle`，因为它是失败/恢复状态机，会把良性降级抬成 Warn 并伪造「已恢复」 |
| 设置 | A6-06 ~ A6-12 | 分区计数与导航注释改准；Markdown/主题分区 `Reload` 删掉读路径上的 `Normalize()`（写回前归一）与重复赋值；`SettingsResultProjection` 不再自赋值而是真正切断继承；`SettingsPageHost` 增加 Order 重复/未声明校验（只 Warn 不抛）；颜色登记改以字段路径为键、重复登记合并 + 告警 |

### 10.3 第三轮门禁实跑（Lead 串行，2026-12-13）

| 门禁 | 结果 |
| --- | --- |
| `dotnet build -c Release` | **0 警告 0 错误**（33.1s 首轮；manifest 9 份，version=2.52.0） |
| `tests/TestRunner` | `passed=360 failed=0 skipped=0`（修复两处回归后） |
| `--selftest --isolated` | 退出码 **0** |
| `check-empty-catches.ps1` | 空 catch **25** = 基线 25（原 27，本轮降 2）；静默 catch **48** = 基线 48（原 59，本轮降 11） |
| `check-settings-controls.ps1` | 裸 CheckBox / ComboBox / Slider 均 0，模块裸控件 0，越界取色 0 |
| `check-ui-catalog.ps1` | 公开类型 106、登记 109、**未登记 0** |
| `regen-control-catalog-lines.ps1 -Check` | 行号一致（343 行核对，1 行指向非 UiKit 源跳过）；首次 5 行过期，已重算 |
| `dotnet format --verify-no-changes` | 退出码 0 |
| `--screenshot-settings` | EXIT=0，1120×1458 PNG（`.tmp/review/p3-settings.png`） |

### 10.4 本轮出现的两处回归与修法（记录口径）

1. **`AppearanceMarkdownSection.Reload` 被误删重绑**：第二轮把 `_context.Settings = settings` 当成「冗余自赋值」删掉，`MarkdownAppearanceTests.SectionCommitsPreviousCategoryAndRebindsToCurrentSettingsTree` 立即失败（期望 35，实际 22）。裁决：`Reload` 的语义就是「换一棵树」，分区自己也必须跟上，不能假设调用方一定是页宿主（测试与将来的直接调用都不会先重绑）。已恢复赋值并保留「读取不归一」的注释；页宿主的先重绑不算重复，是两条路径都要成立。
2. **`CommandInputTests` 假设编辑器行直接挂在根面板**：A3-03 之后行由 `CardSettingsForm` 构建，`editor.Children` 里已是表单容器而非 `CardFormRow`。改成按视觉树递归找「输入法」那一行，断言不变（仍校验默认关闭、`Foreground` 走样式、勾选后写回 `CommandSettings.DisableIme`）。

### 10.5 新增公开类型的登记

`CardPathRow` 与 `CardPathTarget` 加入速查表 §4 表单表，🟡 24 / 🔵 25，公开类型计数 104 → 106，`check-ui-catalog.ps1` 复核 0 未登记；插件指南 §5.3 增「路径选择行统一用 `CardPathRow`」，§6 表单 API 表补一行。状态暂记 🟡（等三处调用方接线完成后改 🟢）。

### 10.6 仍未收敛（4 条）

| ID | 现状 | 前置条件 |
| --- | --- | --- |
| A3-05 | 账号提供方去重已做；`Contracts.Json` 仍是两栈并存 | 给 `Contracts.Json` 补读取契约（元素类型判定、`TryGetProperty`、数组遍历、缺字段/类型不符的宽容默认），再逐处替换 8 个文件的 `JsonDocument.Parse`；插件的宽容规则要一一对应（未知字段只警告一次） |
| A3-07 | Command 与 DropStation 已同口径，但仍各有一份 | 需要一个跨程序集入口（Contracts 或 UiKit 的 `CardFormat.Bytes`），否则插件之间无法共享 |
| A2-13 | 契约与宿主已就绪 | 插件调用方（`AccountCard` 等裸调 `Clipboard` 的地方）迁到 `TryGetClipboardText`，并评估是否需要在插件指南里写一条「不要直接调 `System.Windows.Clipboard`」 |
| A1-12 | 改判误报（不入库文档不登记） | 若将来把 `docs/Prompt.md` 纳入仓库，再补索引 |

### 10.7 需人工复验的交互路径

- A3-03：DropStation 设置页在「引用 / 复制」两种模式下整行禁用态、标签列宽 118 与接收目录「选择…」的对齐（截图只覆盖了默认态）。
- A3-10：`CardPathRow` 的 `DialogTitle`、初始目录、以及 `withReset` 在非文件夹目标下的表现。
- A5-08：真实扫码走一次 180s 超时与中途关窗，确认只关一次、结论不丢。
- A5-06：手工把 `ApiKey` 改成无前缀明文，确认一次性告警与卡面提示出现。
## 11. 附录：环境与取证口径

- 环境：`dotnet 8.0.426`；`global.json` 固定 `8.0.426/latestFeature/allowPrerelease=false`；`Directory.Build.props`：`net8.0-windows10.0.19041.0`、`LangVersion 12.0`、`Nullable=disable`、`ImplicitUsings=disable`、`TreatWarningsAsErrors=true`、`EnforceCodeStyleInBuild=true`、`AnalysisLevel=latest`。
- 工作树状态：`git HEAD 040348e`；审阅时仅 `docs/design/settings-page-design-language…`、`docs/guides/dll-card-plugin-guide…`、`docs/guides/ui-control-catalog…`、`docs/planning/specs/2026-11-14-parallel-review-method-design…` 四处未提交文档修改，另有未跟踪 `grid.png`；本审阅未改动上述文件。
- 切片证据：`.tmp/review/a1-docs-vs-code.md`（14 条）、`a2-boundaries.md`（13 条）、`a3-duplication.md`（11 条）、`a4-host-correctness.md`（9 条）、`a6-settings-modularity.md`（12 条）；正文「位置」沿用切片的 `文件:行` 取证，未二次推断。
- 复核物证：DXGI 槽位以 SDK 头文件为准（见 6.1）；DXGI 错误码以 `winerror.h` 为准（`DXGI_ERROR_NOT_FOUND=0x887A0002`、`DXGI_ERROR_ACCESS_LOST=0x887A0026`、`DXGI_ERROR_CANNOT_PROTECT_CONTENT=0x887A002A`、`DXGI_ERROR_SDK_COMPONENT_MISSING=0x887A002D`）。
- 未做验证：未在真机多 GPU、RDP、锁屏、分辨率切换场景实测 A4-02/A4-04。
- 修复轮补充：审阅定稿后同轮修了 5 条 P1（第 8 节）；第二轮修了 25 条 P2、部分修 4 条（第 9 节），版本号随之由 2.51.1 提到 2.52.0。两轮都跑了 build / 全部棘轮 / TestRunner / `--selftest --isolated` / `--screenshot-settings` / `--screenshot-cards`；A5-02、C-01、A6-05、A6-03 的交互路径仍待人工复验（§8.4、§9.4）。
- 第二轮复核口径：`--screenshot-cards` 用于验证 A2-07（删掉 `CardRegistry.Discover` 反射路径后内置卡是否仍全部可见）；`--screenshot-settings` 用于验证 A6-03（裸控件迁移）与 C-01（`CardToggle` 文案渲染）。
