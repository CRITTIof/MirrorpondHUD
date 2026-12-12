# 外观包三层 Schema

> 范围：外观包的**参数归属**（谁拥有哪个字段）、**包文件格式**、**切换语义**（切包 = 全参数快照重置）、**现代包数据**与**迁移路径**。本文只写设计，不改代码。
> 任务：docs/Prompt.md I.2（C16 / C21 定稿）。基线：当前仓库 HEAD 的 src/Core、src/Contracts、src/Ui。
> 关联：[主题系统](theme-system-主题系统.md)、[外观重写前置](theme-rewrite-prerequisites-外观重写前置.md)、[设置页通用设计语言](settings-page-design-language-设置页通用设计语言.md)、[液态玻璃](ui-liquid-glass-液态玻璃.md)。
> 命名约定：文中 `H` = 宿主基线（代码里 `new Settings()` 的字段默认值），`P` = 包快照值，`D` = 派生值（按前景色 / 按导航宽度等算出），`—` = 不进包。

## 0. 结论速览

1. **一个用户可见包 = 一份 `.mpack` 文件 = 三层数据**：主题层（.mptheme 同构的 `appearance` 段）、卡片层（`cards`）、设置页层（`settings`）。文件自包含，导入不依赖宿主的主题目录。
2. **每个字段实例只有一个 owner**（§2.2）。三层之间禁止隐式继承：缺值回落到宿主基线 `H`，不回落到“另一层当前值”。
3. **切包 = 快照重置**：`H ⊕ 主题层 ⊕ 卡片层 ⊕ 设置页层` 先算出完整视觉快照，再整块写进设置；不是往当前外观上打补丁。这是 C21（边缘条颜色/开关不随包更新、包没有的参数保持原状态）的根治方案。
4. **C21 的 5 个缺口**（`CornerStyle` / `EdgeBar` 四项 / `ScrollbarStyle` / `BracketStyle`；外加原来没归属的材质与背景图）全部落到新增的**卡片层**；主题层与设置页层不动他们的 owner 边界。
5. **默认包换成 `modern`**，同时把**代码里的字段默认值也换成现代基线**（方案 A，§7.1）：否则“未重放时是终末地、重放后是现代”，同一个仓库两套真相。`endfield` 降级为一份显式写全的内置包。
6. 参数缺失一律回落宿主基线 `H`；参数**存在但非法**一律拒绝整包（带 JSON 路径）；`schema > 1` 拒绝。

## 1. 现状与缺口

### 1.1 三层现在的样子

| 层 | 数据载体 | 渲染落点 | 覆盖范围 |
|---|---|---|---|
| 主题层 | `ThemeDocument`（.mptheme，schema 1）`src/Core/ThemeFile.cs:135` | `StyleSettings` / `OverlaySettings` / `CliSettings` | 颜色、排版、形状、描边、CLI 面板几何、工业纹理/等高线、动效 |
| 卡片层 | `EndfieldStyleSettings`（七开关 + 页脚文案），由 `AppearancePack.Chrome` 携带 `src/Core/AppearanceCatalog.cs:32` | 卡片 chrome 开关 | 只有七开关；**有真实渲染消费**，见 §1.3 的调用点清单 |
| 设置页层 | `SettingsAppearancePack` `src/Core/SettingsAppearanceCatalog.cs:13` | `Application.Resources` 的 Settings* 令牌与 15 个 recipe `src/Ui/SettingsAppearanceRuntime.cs:81` | 设置窗几何、组件 recipe、分组标记、背景纹理、明暗两套 35 键调色板 |

一个用户可见包目前只把它们**拼**起来：`AppearancePack{ Id, Name, Description, ThemeId, SettingsAppearanceId, Chrome }` `src/Core/AppearanceCatalog.cs:19`，`AppearanceRuntime.TryApply` 先 `theme.Document.ApplyTo(settings)`（增量），再**整块替换** `Style.Endfield` `src/Core/AppearanceCatalog.cs:198`。

### 1.2 C21 指出的缺口（逐项）

| 参数 | 现在的 owner | 现状 | 后果（用户可见） |
|---|---|---|---|
| `Style.CornerStyle` | **无** | 不在 .mptheme、不在 `AppearancePack` | 换包后停在上一套圆角族（`Round` / `Apple` / `Cut`） |
| `Style.EdgeBar` | **无** | 同上 | 换包后边缘条开关/宽度残留 |
| `Style.EdgeBarWidth` | **无** | 同上 | 同上 |
| `Style.EdgeBarColor` | **无** | 同上（空串 = 跟随 Accent） | 换包后旧强调色边缘条 |
| `Style.EdgeBarWipe` | **无** | 同上（2.48.2 擦入动效） | 换包后擦入动效残留 |
| `Style.ScrollbarStyle` | **无** | 同上（`Default` / `Chat`） | 换包后滚动条形态残留 |
| `Style.BracketStyle` | **无** | 同上（`Default` / `Chat`） | 换包后角括号形态残留 |
| `Style.Acrylic` / `BlurRadius` / `BlurFps` / `GlassMode` / `GlassSource` | **无**（材质） | 前置文档定「材质不归主题管」`docs/design/theme-rewrite-prerequisites-外观重写前置.md:156` | 换包后毛玻璃档位残留 |
| `Style.BackgroundImage` / `ImageOpacity` / `ImageStretch` | **无**（资源） | 同上 | 换包后旧卡片背景图残留 |

> 前 8 行是 C21 原文点名的；后两行是同一病因（“视觉参数没有 owner”）的同类项，本文一并收口，否则「切包 = 全参数快照」仍然漏。

### 1.3 两条必须先接受的现状事实

- **.mptheme 是增量语义**：字段为 `null` = 文件里没写 = 套用时保留当前值 `src/Core/ThemeFile.cs:135`，`ApplyTo` 只写非 null 字段 `src/Core/ThemeFile.cs:157`。所以主题永远无法“把外观重置干净”；重置必须由外观包的快照层自己做，不能靠主题。
- **`Style.Endfield` 七开关有真实渲染消费**（决定现代包能不能一把写 false）：唯一读取入口 `EndfieldVisuals`（`src/UiKit/EndfieldVisuals.cs:15`）在全仓有 19 处调用——`src/Ui/OverlaySurface.cs:899`（`Shadow` = 柔和环境遮蔽 32/0.24 还是硬阴影 26/0.55）、`src/UiKit/CardButton.cs:95-108`（`Buttons` 选 modern 或 legacy 模板）、`src/UiKit/CardProgressBar.cs:252`（`SegmentProgress` 在 `Auto` 时决定是否分段）、`src/UiKit/CardStatus.cs:212` 与 `src/UiKit/Media/CardMediaView.cs:267/1348`（角括号）、`src/UiKit/CardList.cs:176`、`src/UiKit/CardDataControls.cs:1154`、`src/UiKit/CardTreeTimeline.cs:259/745`（选中竖条）、`src/UiKit/CardHeader.cs:133`（徽标切角）。

  `Meta` 是卡片铭牌与系统页脚的总开关：`CardMeta.Enabled/Header/Footer`（`src/UiKit/CardMeta.cs:15/38/49`）在 `Meta=false` 时分别返回 `false` / `""` / `""`，媒体、歌词、命令、对话、中转站等插件都靠它决定是否画 `// 01 /` 页头与 `v{version} · MON {nn}` 页脚；`src/SelfTest.cs:719-737` 就是这条的行为断言。

  **所以「七开关全 false」不是无副作用的**：它等于取消全部卡片铭牌/页脚、取消角括号与切角、取消分段进度与选中竖条、并把阴影从环境遮蔽切成硬投影。现代包必须逐项取值（§6.3），`Meta` 取 false 时 `src/SelfTest.cs:719-728` 的「默认全开」断言要同步改写（§7.1、§9.3）。

## 2. 三层模型

### 2.1 层定义

| 层 | 回答的问题 | 允许写 | 禁止写 |
|---|---|---|---|
| 主题层（.mptheme 同构） | “这套风格的颜色/排版/质感是什么” | 令牌色、软色派生、字体族、字号、行高、图标缩放、对齐、圆角**数值**、内边距、阴影开关、进度/圆环形状、文字描边、CLI 面板尺寸、纹理图案与密度、等高线、动效开关与参数 | 卡片结构开关（边缘条/滚动条/括号/圆角族）、设置页任何东西、布局与位置 |
| 卡片层 | “卡片长什么结构” | 圆角族、边缘条（开关/宽度/颜色/擦入）、滚动条形态、括号形态、材质（毛玻璃 5 项）、卡片背景图 3 项、`Endfield` 七开关 + 页脚 | 颜色令牌（→主题层）、设置页几何、布局/尺寸/位置 |
| 设置页层 | “设置窗长什么结构” | 设置窗 9 个几何值、导航/标题 recipe、15 个部件 recipe、分组标记、背景纹理与密度、明暗两套 35 键调色板 | 卡片任何字段、明暗开关本身、表单字号/行距/间距（归 `SettingsFormProfile`） |

### 2.2 owner 唯一规则（本设计的核心约束）

- **R1 字段实例唯一**：一个 `StyleSettings.Foo` / `OverlaySettings.Foo` / `CliSettings.Foo` / 一个 `Application.Resources` 令牌键，只能由一个层写。任何实现出现「两层都能写同一字段」即视为设计违规（自检项，§9.3）。
- **R2 同名不同实例**：卡片强调色 `Style.Accent`（主题层）与设置页 `Accent` 资源键（设置页层）是两个实例，各自 owner 独立，互不 fallback。卡片 `BackgroundOpacity` 与设置页无对应项，同理。
- **R3 层间禁止隐式继承**：设置页层缺某键 → 回落 `SettingsTheme` 基线，**不**读卡片层当前值；卡片层缺某字段 → 回落 `H`，**不**读主题层“顺手带来的值”。（现状 `AppearanceRuntime` 的增量语义正好违反 R3，这是要改掉的。）
- **R4 派生值只有三类** `D`：软色按 `Foreground` 派生透明色（`ThemeFile.ApplySoft` `src/Core/ThemeFile.cs:247`）、`SettingsDividerMargin` 按 `NavWidth` 派生 `src/Ui/SettingsAppearanceRuntime.cs:110`、设置页纹理画刷颜色按 `BorderSoft` 压 30% `src/Ui/SettingsAppearanceRuntime.cs:118`。派生值不可在包里手写覆盖。

### 2.3 包 = 三层快照

```
pack(id, schema, version)
 ├─ theme   : ThemeDocument（内联） | "内置主题 id"
 ├─ cards   : CardAppearance      ← 本设计新增
 └─ settings: SettingsAppearancePack
        ↓ 合成
 snapshot = HostBaseline(H) ⊕ theme ⊕ cards ⊕ settings
        ↓ 整块写入（不是增量补丁）
 settings.Style / Overlay.CornerRadius,Shadow / Cli / Behavior.SettingsAppearanceId
```

> 快照的语义是：**包里没写的参数回到 `H`**，而不是“保持上一次的值”。因此只要 `H` 有默认值，包就永远是自洽的；不需要“每个包都写全 100 个字段”才正确——但内置包应当写全，作为文档与自检的黄金样本（§6、§8）。

## 3. 参数总表

列说明：**基线(H)** = 迁移后 `new Settings()` / 设置页默认（= 现代基线，见 §7.1）；**现默认** = 迁移前代码默认（供实现比对）；**reset** = 「还原默认外观」与缺值回落的目标（`H` / `P` / `D`）；**进包** = 是否写进 .mpack；**现代值** = §6 的内置 modern 包取值（必须与 §7.1 的字段默认逐项相等，自检断言）。

### 3.1 主题层（.mptheme `appearance` 段）

| 参数 | JSON 键 | 目标字段 | 现默认 | 基线(H) | 区间/取值 | reset | 进包 | 现代值 |
|---|---|---|---|---|---|---|---|---|
| 前景 | `colors.foreground` | `Style.Foreground` | `#FFFFFF` | `#F5F5F7` | 严格 7 位 `#RRGGBB` | H | 是 | `#F5F5F7` |
| 背景 | `colors.background` | `Style.Background` | `#0D1117` | `#000000` | 严格 7 位 | H | 是 | `#000000` |
| 背景不透明度 | `colors.backgroundOpacity` | `Style.BackgroundOpacity` | 0.86 | 0.45 | 0–1 | H | 是 | 0.45 |
| 强调色 | `colors.accent` | `Style.Accent` | `#2F6FEB` | `#F5F5F7` | 7/9 位 | H | 是 | `#F5F5F7` |
| 危险色 | `colors.danger` | `Style.Danger` | `#D14343` | `#FF453A` | 7/9 位 | H | 是 | `#FF453A` |
| 成功色 | `colors.success` | `Style.Success` | `""` | `#32D74B` | 7/9 位；空=默认 | H | 是 | `#32D74B` |
| 警告色 | `colors.warning` | `Style.Warning` | `""` | `#FF9F0A` | 7/9 位；空=默认 | H | 是 | `#FF9F0A` |
| 进度色 | `colors.progress` | `Style.Progress` | `""` | `""` | 7/9 位；空=跟随 Accent | H | 是 | `""` |
| 次要文字 | `colors.muted` | `Style.Muted` | `""` | `#8CF5F5F7` | 数字 0–1（按前景派生）或 9 位色 | H/D | 是 | `#8CF5F5F7` |
| 描边 | `colors.border` | `Style.Border` | `""` | `#1AF5F5F7` | 同上 | H/D | 是 | `#1AF5F5F7` |
| 内面板 | `colors.panel` | `Style.Panel` | `""` | `#0AF5F5F7` | 同上 | H/D | 是 | `#0AF5F5F7` |
| 滚动条 | `colors.scrollbar` | `Style.Scrollbar` | `""` | `#2EF5F5F7` | 同上 | H/D | 是 | `#2EF5F5F7` |
| 滚动条悬停 | `colors.scrollbarHot` | `Style.ScrollbarHot` | `""` | `#52F5F5F7` | 同上 | H/D | 是 | `#52F5F5F7` |
| 正文字体 | `typography.fontFamily` | `Style.FontFamily` | `Noto Sans SC`（C7.1 已改 `src/Contracts/Core/Settings.cs:699`） | `Noto Sans SC` | 字体名 | H | 是 | `Noto Sans SC` |
| 等宽字体 | `typography.monoFont` | `Style.MonoFont` | `""` | `""` | 逗号分隔字体栈；空=继承 | H | 是 | `""` |
| 字号 | `typography.fontSize` | `Style.FontSize` | 15 | 15 | 6–96 | H | 是 | 15 |
| 加粗 | `typography.bold` | `Style.Bold` | false | false | bool | H | 是 | false |
| 图标缩放 | `typography.iconScale` | `Style.IconScale` | 1.15 | 1.10 | 0.5–3 | H | 是 | 1.10 |
| 行高 | `typography.lineHeight` | `Style.LineHeight` | 0 | 0 | 0–120；0=自动 | H | 是 | 0 |
| 文本对齐 | `typography.textAlign` | `Style.TextAlignment` | `Left` | `Left` | `Left/Center/Right/Justify/Card` | H | 是 | `Left` |
| Markdown 八档 | `typography.markdown.{body,heading1..6,code}` | `Style.Markdown` 各档 `FontFamily/FontSize/Bold/LineHeight` | new | new | 同上 | H | 是（可缺档） | 不写（继承 H） |
| 卡片圆角 | `shape.cornerRadius` | `Overlay.CornerRadius` | 10 | 22 | 0–60 | H | 是 | 22 |
| 卡片内边距 | `shape.padding` | `Style.Padding` | 14 | 16 | 0–80 | H | 是 | 16 |
| 卡片阴影 | `shape.shadow` | `Overlay.Shadow` | true | true | bool | H | 是 | true |
| 进度形状 | `shape.progressShape` | `Style.ProgressShape` | `Auto` | `Round` | `Auto/Square/Round/Segmented` | H | 是 | `Round` |
| 圆环形状 | `shape.ringShape` | `Style.RingShape` | `Auto` | `Round` | 同上 | H | 是 | `Round` |
| 文字描边 | `outline.enabled` | `Style.TextOutline` | false | false | bool | H | 是 | false |
| 描边色 | `outline.color` | `Style.OutlineColor` | `#000000` | `#000000` | 7/9 位 | H | 是 | `#000000` |
| 描边宽 | `outline.thickness` | `Style.OutlineThickness` | 1.2 | 1.2 | 0.2–10 | H | 是 | 1.2 |
| CLI 最大宽 | `cliPanel.maxWidth` | `Cli.MaxWidth` | 460 | 460 | 240–1600 | H | 是 | 460 |
| CLI 最大高 | `cliPanel.maxHeight` | `Cli.MaxHeight` | 420 | 420 | 140–3000 | H | 是 | 420 |
| CLI 输入最大高 | `cliPanel.entryMaxHeight` | `Cli.EntryMaxHeight` | 140 | 140 | 60–2000 | H | 是 | 140 |
| CLI 最大条数 | `cliPanel.maxEntries` | `Cli.MaxEntries` | 12 | 12 | 1–100 | H | 是 | 12 |
| 等宽读数 | `industrial.monoReadouts` | `Style.MonoReadouts` | false | false | bool | H | 是 | false |
| 纹理图案 | `industrial.decoration` | `Style.Decoration` | `None` | `Grid` | `None/Grid/Scanline/Hatch/Halftone/Contour` | H | 是 | `Grid` |
| 纹理密度 | `industrial.decorationDensity` | `Style.DecorationDensity` | 0.5 | 0.35 | 0–2 | H | 是 | 0.35 |
| 等高线层数 | `industrial.contourLevels` | `Style.ContourLevels` | 12 | 12 | 3–48 | H | 是 | 12 |
| 等高线夜值 | `industrial.contourEvening` | `Style.ContourEvening` | 0.72 | 0.72 | 0–1 | H | 是 | 0.72 |
| 等高线起伏 | `industrial.contourRelief` | `Style.ContourRelief` | 1.0 | 1.0 | 0.2–4 | H | 是 | 1.0 |
| 等高线平滑 | `industrial.contourSmooth` | `Style.ContourSmooth` | 2 | 2 | 0–6 | H | 是 | 2 |
| 最小闭环面积 | `industrial.contourMinLoopArea` | `Style.ContourMinLoopArea` | 26 | 26 | 0–5000 | H | 是 | 26 |
| 动效档位 | `motion.profile` | `Style.MotionProfile` | `Current` | `Current` | `Current/Cut/Industrial/Off` | H | 是 | `Current` |
| 文字粒子 | `motion.textEffect` | `Style.TextEffect` | `None` | `None` | `None/Particle` | H | 是 | `None` |
| 粒子尺寸/数量/速度/贴边/几何 | `motion.textParticleSize` / `.textParticleCount` / `.textParticleSpeed` / `.textParticleNearest` / `.textParticleGeometry` | `Style.TextParticleSize` / `.TextParticleCount` / `.TextParticleSpeed` / `.TextParticleNearest` / `.TextParticleGeometry` | 2.2 / 900 / 1.0 / true / false | 2.2 / 900 / 1.0 / true / false | 0.8–4 / 200–3000 / 0.2–4 | H | 是 | 2.2 / 900 / 1.0 / true / false |
| 循环动效 | `motion.effect` | `Style.LoopEffect` | `None` | `None` | `Settings.LoopEffectNames` | H | 是 | `None` |
| 循环开 | `motion.loop` | `Style.LoopEffect`（true→`Breath`） | false | false | bool | H | 是 | false |
| 周期/振幅/脉宽/扫描线/速度 | `motion.durationMs` / `.amplitude` / `.pulseThickness` / `.scanlineThickness` / `.speed` | `Style.LoopDurationMs` / `.LoopAmplitude` / `.LoopPulseThickness` / `.LoopScanlineThickness` / `.ContourSpeed` | 2600 / 0.10 / 2 / 2 / 1.0 | 2600 / 0.10 / 2 / 2 / 1.0 | 600–20000 / 0.02–0.8 / 1–8 / 1–10 / 0.1–4 | H | 是 | 2600 / 0.10 / 2 / 2 / 1.0 |

### 3.2 卡片层（`cards`，本设计新增）

| 参数 | JSON 键 | 目标字段 | 现默认 | 基线(H) | 区间/取值 | reset | 进包 | 现代值 |
|---|---|---|---|---|---|---|---|---|
| 圆角族 | `cards.cornerStyle` | `Style.CornerStyle` | `Round` | `Apple` | `Round/Apple/Cut` | H | 是 | `Apple` |
| 边缘条开关 | `cards.edgeBar.enabled` | `Style.EdgeBar` | false | false | bool | H | 是 | false |
| 边缘条宽度 | `cards.edgeBar.width` | `Style.EdgeBarWidth` | 3 | 3 | 1–10 | H | 是 | 3 |
| 边缘条颜色 | `cards.edgeBar.color` | `Style.EdgeBarColor` | `""` | `""` | 7/9 位；空=跟随 Accent | H | 是 | `""` |
| 边缘条擦入 | `cards.edgeBar.wipe` | `Style.EdgeBarWipe` | false | false | bool | H | 是 | false |
| 滚动条形态 | `cards.scrollbarStyle` | `Style.ScrollbarStyle` | `Default` | `Default` | `Default/Chat` | H | 是 | `Default` |
| 括号形态 | `cards.bracketStyle` | `Style.BracketStyle` | `Default` | `Default` | `Default/Chat` | H | 是 | `Default` |
| 毛玻璃开关 | `cards.material.acrylic` | `Style.Acrylic` | false | true | bool | H | 是 | true |
| 玻璃边缘光 | `cards.material.glassEdge` | `Style.GlassEdge` | true | true | bool | H | 是 | true |
| 模糊半径 | `cards.material.blurRadius` | `Style.BlurRadius` | 18 | 18 | 0–60 | H | 是 | 18 |
| 模糊帧率 | `cards.material.blurFps` | `Style.BlurFps` | 10 | 10 | 2–30 | H | 是 | 10 |
| 玻璃模式 | `cards.material.glassMode` | `Style.GlassMode` | `System` | `DesktopFeed` | `System/DesktopFeed/Compat` | H | 是 | `DesktopFeed` |
| 玻璃源 | `cards.material.glassSource` | `Style.GlassSource` | `Auto` | `Auto` | 现有枚举 | H | 是 | `Auto` |
| 背景图 | `cards.backgroundImage.path` | `Style.BackgroundImage` | `""` | `""` | 相对路径/空 | H | 是 | `""` |
| 背景图透明度 | `cards.backgroundImage.opacity` | `Style.ImageOpacity` | 1.0 | 1.0 | 0–1 | H | 是 | 1.0 |
| 背景图填充 | `cards.backgroundImage.stretch` | `Style.ImageStretch` | `UniformToFill` | `UniformToFill` | WPF `Stretch` 名 | H | 是 | `UniformToFill` |
| 环境遮蔽 | `cards.endfield.shadow` | `Style.Endfield.Shadow` | true | true | bool | H | 是 | true |
| 选中竖条 | `cards.endfield.selectionBar` | `Style.Endfield.SelectionBar` | true | false | bool | H | 是 | false |
| 卡片按钮族 | `cards.endfield.buttons` | `Style.Endfield.Buttons` | true | true | bool | H | 是 | true |
| 分段进度 | `cards.endfield.segmentProgress` | `Style.Endfield.SegmentProgress` | true | false | bool | H | 是 | false |
| 卡片铭牌 | `cards.endfield.meta` | `Style.Endfield.Meta` | true | false | bool | H | 是 | false |
| 角括号 | `cards.endfield.cornerBrackets` | `Style.Endfield.CornerBrackets` | true | false | bool | H | 是 | false |
| 切角 | `cards.endfield.cutCorners` | `Style.Endfield.CutCorners` | true | false | bool | H | 是 | false |
| 页脚模板 | `cards.endfield.footerText` | `Style.Endfield.FooterText` | `""` | `""` | 模板串（`{version}/{monitor}/{code}/{name}`），≤160 | H | 是 | `""` |

> 背景图只允许**相对仓库/assets 路径或空**：绝对路径导出时会被清空（跨机无意义），切包时回到 `H`（= 无背景图），符合 C21「没有的参数用默认值代替」。
>
> 七开关的 `现默认` 全 true、`基线(H)` 已按 §7.1 方案 A 换成现代取值，所以「H = 现代值」自检（§9.3）成立，同时 `EndfieldStyleSettings` 的字段默认要同步改成这组值。**`Style.Endfield.Shadow` 不是 `Overlay.Shadow`**：后者是「要不要投影响」总开关（`src/Ui/OverlaySurface.cs:896`，并影响布局留白 20px，见 `src/Ui/OverlayController.cs:1140`），归主题层 `shape.shadow`（§3.1）；前者只决定投影是柔和环境遮蔽还是硬阴影，归卡片层。两者 owner 不同、不能互相代替。

### 3.3 设置页层（`settings`，`SettingsAppearancePack` 同构）

| 参数 | JSON 键 | 目标资源键 | 现默认 | 基线(H) | 区间 | reset | 进包 | 现代值 |
|---|---|---|---|---|---|---|---|---|
| 字体族 | `settings.fontFamily` | `AppFontFamily` | `Noto Sans SC`（`src/Core/SettingsAppearanceCatalog.cs:18`，C7.1 未覆盖设置页） | `Noto Sans SC` | 字体名 | H | 是 | `Noto Sans SC`（I.2 实现时把字段默认与 `Theme.xaml` 的 `AppFontFamily` 一起改，否则 H≠现代值） |
| 窗口圆角 | `settings.windowRadius` | `SettingsWindowRadius` | 22 | 20 | 0–40 | H | 是 | 20 |
| 内层圆角 | `settings.innerRadius` | `SettingsInnerRadius` | 7 | 10 | 0–24 | H | 是 | 10 |
| 卡片圆角 | `settings.cardRadius` | `SettingsCardRadius` | 8 | 12 | 0–24 | H | 是 | 12 |
| 导航宽 | `settings.navWidth` | `SettingsNavWidth`（+`SettingsDividerMargin`=D） | 220 | 224 | 160–320 | H | 是 | 224 |
| 导航项高 | `settings.navItemHeight` | `SettingsNavItemHeight` | 46 | 44 | 32–64 | H | 是 | 44 |
| 导航项圆角 | `settings.navItemRadius` | `SettingsNavItemRadius` | 7 | 10 | 0–24 | H | 是 | 10 |
| 导航竖条宽 | `settings.navBarWidth` | `SettingsNavBarWidth` | 3 | 3 | 0–8 | H | 是 | 3 |
| 分隔线粗 | `settings.dividerThickness` | `SettingsDividerThickness` | 2 | 1 | 0–6 | H | 是 | 1 |
| 主按钮圆角 | `settings.buttonRadius` | `SettingsPrimaryButtonRadius` | 4 | 10 | 0–24 | H | 是 | 10 |
| 导航项 recipe | `settings.navItemStyle` | `SettingsNavItem` 资源 | `SettingsNavItem` | `SettingsNavItem` | 已存在 Style 键 | H | 是 | `SettingsNavItem` |
| 分组标题 recipe | `settings.sectionTitleStyle` | `SectionTitle` | `SectionTitle` | `SectionTitle` | 同上 | H | 是 | `SectionTitle` |
| 15 个部件 recipe | `settings.formRowStyle` … `settings.pageShellStyle` | 15 个 Settings* 资源键 `src/Ui/SettingsAppearanceRuntime.cs:48` | 见 `SettingsAppearancePack` 字段默认 | 同左（= 字段默认） | 已存在 Style 键；TargetType 必须匹配 | H | 是 | 默认键（= 字段默认） |
| 分组标记 | `settings.sectionMarker` | `SettingsSectionMarker` | `//` | `·` | 任意短串（空=`//`） | H | 是 | `·` |
| 设置页纹理 | `settings.texture` | `SettingsTextureBrush` | `None` | `None` | `None/Grid/Scanline/Hatch/Halftone/Wuling/WulingBrick` | H | 是 | `None` |
| 纹理密度 | `settings.textureDensity` | 同上（画刷 tile） | 0.5 | 0.5 | 0–2 | H | 是 | 0.5 |
| 暗色调色板 | `settings.dark.*` | `SettingsTheme` 35 键 | 终末地黄基线 | 现代暗色基线（§6.4） | 35 键子集，键名必须存在 | H | 是（内置包写全） | 见 §6.4 |
| 亮色调色板 | `settings.light.*` | 同上 | 终末地黄基线 | 现代亮色基线（§6.4） | 同上 | H | 是（内置包写全） | 见 §6.4 |

> 设置页表单的字号/行距/标签间距**不进包**：它们归 `SettingsFormProfile`，recipe 只允许换字体族/前景/背景/叶子模板，Style 内写 `FontSize/Margin/Padding` 会压过 Profile（`src/Core/SettingsAppearanceCatalog.cs:39`，棘轮见 AGENTS §4.1 第 5 条）。

### 3.4 不进包参数（附理由，避免“漏了就残留”）

| 参数 | 为什么不进包 |
|---|---|
| `Overlay.X/Y/Monitor/MonitorDevice/Locked/DisplayMode` | 位置/窗口行为，不是外观（C3.1/C6.1 的领域） |
| `Style.CardAlign` / `CardSlide` / 布局方式 / 卡片尺寸 | 布局与动效编排（C3.1、C23、C2.3） |
| `Style.FixedWidth` | 卡片尺寸（C23 全局尺寸开关） |
| `Style.ShowValidityMark` | 数据语义开关（有效性标记），关掉是“不想知道数据新旧”，不是“换风格” |
| `Behavior.SettingsTheme`（明暗）/ `SettingsPreviewBg` | 用户偏好；包提供**两套调色板**而不是替用户选明暗 |
| `Behavior.RefreshMs / ReduceMotion / OverallMotion / DataMeter* / IntroEnabled` | 行为与性能 |
| 卡片列表 / 热键 / 数据源 / 位置 | 数据与配置，切包绝不能碰（`ApplyAppearanceDelta` 的既有边界 `src/Ui/Settings/Sections/AppearanceThemeSection.cs:714`） |
| `Style.ThemeName` / `Style.AppearanceId` | 身份字段，由切包流程自己写（`ThemeName` = 包名，`AppearanceId` = 包 id） |

### 3.5 要求项归属核对（验收用）

| 要求项 | owner 层 | 字段 | 现代包值 | 自检断言 |
|---|---|---|---|---|
| EdgeBar | 卡片层 | `Style.EdgeBar/EdgeBarWidth/EdgeBarColor/EdgeBarWipe` | `false/3/""/false` | 切 endfield → 再切 modern，四项回到上表值 |
| CornerStyle | 卡片层 | `Style.CornerStyle` | `Apple` | 同上 |
| Scrollbar | 卡片层 | `Style.ScrollbarStyle` | `Default` | 同上 |
| Bracket | 卡片层 | `Style.BracketStyle` | `Default` | 同上 |
| Font | 主题层（卡片/CLI）+ 设置页层（设置窗） | `Style.FontFamily/MonoFont`、`SettingsAppearancePack.FontFamily` | `Noto Sans SC` / `""` / `Noto Sans SC` | 两层字体互不影响；设置页侧随 C7.1 统一 |
| Shadow | 主题层（`Overlay.Shadow`）；卡片层 `Endfield.Shadow` 为兼容块 | `shape.shadow` / `cards.endfield.shadow` | true / false | 两值可独立取值 |
| Radius | 主题层（卡片 `Overlay.CornerRadius`）+ 设置页层（4 个半径） | `shape.cornerRadius`、`window/inner/card/navItem/buttonRadius` | 22 / 20,10,12,10,10 | 卡片与设置窗半径互不影响 |
| Texture | 主题层（卡片 `Style.Decoration`+密度）+ 设置页层（`Texture/TextureDensity`） | 同名不同实例 | `Grid`0.35 / `None`0.5 | 卡片纹理不写设置页资源 |
| 调色板 | 主题层（卡片 13 个色）+ 设置页层（明/暗各 35 键） | 同名不同实例 | §6.2 / §6.4 | 改卡片前景不改设置页 `TextPrimary` |
| 几何 | 卡片层（圆角族/边缘条/材质框）+ 主题层（半径/内边距/CLI 尺寸）+ 设置页层（9 项） | 见上 | — | — |
| 字号 | 主题层（`fontSize` + Markdown 八档） | 设置页字号归 `SettingsFormProfile`（不进包） | 15 | — |
| 行高 | 主题层（`lineHeight`） | 设置页行高归 `SettingsFormProfile` | 0 | — |
| 动效开关 | 主题层（`motion.*` 共 14 项） | `Style.MotionProfile/TextEffect/Loop*` | 见 §6.2 | 现代包 `effect:None`、`textEffect:None` |

## 4. 包文件格式（`.mpack`）

### 4.1 文件与内嵌

- 目录：`docs/appearances/*.mpack`（新目录，与 `docs/themes/` 平行：主题是“色与质感”，包是“整套外观”）。
- 内嵌：`MirrorpondHUD.csproj` 增一行，与主题同构（`MirrorpondHUD.csproj:139`）：
  `<EmbeddedResource Include="docs\appearances\*.mpack" LogicalName="appearances/%(Filename)%(Extension)" />`
- 发布版不依赖 docs 目录；`AppearanceCatalog.Load` 从资源枚举（与 `ThemeCatalog` 同构 `src/Core/ThemeCatalog.cs:37`），文件缺失只 Warn 不崩。
- 导入/导出：`.mpack` 走与主题相同的文件对话框（复用 `src/Ui/SettingsWindow.Appearance.cs` 的 `PickThemeImportFile/TryExport` 路径，新增 `appearance` 过滤项），1 MB 上限（`ThemeFile.MaxImportBytes` 同值）。

### 4.2 顶层骨架

```json
{
  "schema": 1,
  "version": 1,
  "id": "modern",
  "name": "现代",
  "description": "黑卡白字、桌面取样毛玻璃；Apple 连续圆角、网格纹理、无边缘条。",
  "theme": { "appearance": { "colors": {}, "typography": {}, "shape": {}, "outline": {}, "cliPanel": {}, "industrial": {}, "motion": {} } },
  "cards": { "cornerStyle": "Apple", "edgeBar": {}, "material": {}, "backgroundImage": {}, "endfield": {} },
  "settings": { "fontFamily": "Noto Sans SC", "windowRadius": 20, "dark": {}, "light": {} }
}
```

- `theme` 二选一：**字符串**（引用内置主题 id，如 `"wuling"`）或**对象**（内联，结构 = .mptheme 的 `appearance` 段，**不含** `schema/name/author/description`）。内置 `modern` 用内联（现代不单独出 .mptheme，避免两份数据），`endfield/arknights/wuling` 用 id 引用各自 .mptheme。导出时一律内联，保证导出的包自包含。
- `cards` / `settings` 缺失 = 整块回落 `H`（§4.5）。
- 未知键忽略（与 `ThemeObject` 现有语义一致 `src/Core/ThemeFile.cs:953`），但记录 Warn 一次（包名 + 键路径），便于发现拼写错误；未知**顶层**段同样 Warn 后忽略。

### 4.3 id 规则

- 正则：`^[a-z0-9][a-z0-9._-]{0,63}$`，全小写，`[a-z0-9]` 开头；与文件名一致（`modern.mpack` → `modern`）。
- 保留字：`modern / endfield / arknights / wuling` 是内置 id，导入包不得重名（重名拒绝并提示）；`custom` 保留给 UI「自定义」；空串 `""` = 自定义身份，**不是**合法包 id（包 id 缺失 → 拒绝）。
- 身份字段写入：`Style.AppearanceId = pack.id`，`Style.ThemeName = pack.name`（沿用现状 `src/Core/AppearanceCatalog.cs:218`）。
- 大小写：比较一律 `OrdinalIgnoreCase`（现有 `Find` 语义），但存储保留原样。
- 弃用 id：`endfield-ink` / `endfield-paper` 继续在 `NormalizeId` 里归一，目标改为 `modern`（历史配置迁移，§7.3）。

### 4.4 两个版本号与拒绝规则

| 字段 | 语义 | 规则 |
|---|---|---|
| `schema` | **文件格式版本** | 缺失→按 1；`> 1` → **拒绝整包**，错误「外观包格式版本 N 高于本程序支持的 1，请升级 MirrorpondHUD」（与 .mptheme 的 schema 处理一致）；`< 1` 或非整数 → 拒绝 |
| `version` | **包内容版本**（作者自增） | 缺失→1；正整数，`≥ 1`；仅用于下拉提示与“是否更新过”的判断，**不**参与拒绝 |

> 只有 `schema` 会拒绝；`version` 永远不拒绝，避免作者忘了改版本导致包打不开。

### 4.5 缺失 → 宿主基线（`H`）

| 缺什么 | 用什么 | 备注 |
|---|---|---|
| `cards` 整段 | 卡片层全部取 `H` | 不会保留上一次的卡片值 |
| `cards.edgeBar` / `.material` / `.backgroundImage` / `.endfield` 子段 | 该子段全部取 `H` | 子段内**部分**缺字段也只回落该字段 |
| `settings` 整段 | 设置页层全部取 `H` + `SettingsTheme` 基线调色板 | 缺 `dark/light` → 用基线两套 |
| `settings.dark/light` 里少某个键 | 该键回落 `SettingsTheme` 基线（`src/Ui/SettingsTheme.cs:61` 现有语义） | 不要求包写全 35 键 |
| `theme` 内某个键 | 该字段取 `H` | 与 .mptheme 的「null=保留当前值」**不同**：包里 null/缺失 = 回到 H |
| `theme` 引用的内置主题 id 不存在 | **拒绝整包**（不是回落） | 与 `AppearanceCatalog.Load` 现在“跳过坏包”一致 `src/Core/AppearanceCatalog.cs:124` |
| `id/name` | 拒绝整包 | 包必须有身份 |

### 4.6 非法值 → 拒绝（带 JSON 路径）

沿用 `ThemeObject.Fail(key, message)` 的路径报错风格（`src/Core/ThemeFile.cs:953`）：错误信息形如 `cards.edgeBar.width: 必须是 1–10 的数字`。

| 非法情形 | 结果 |
|---|---|
| 颜色不是 7/9 位 `#RRGGBB(A)` | 拒绝（不静默回落：颜色错静默会让包“看起来能用”但整体偏色） |
| 数值越界（如 `edgeBar.width = 99`） | 拒绝（与 .mptheme 的 `Range` 行为一致） |
| 枚举值不认识（`cornerStyle: "Blob"`） | 拒绝 |
| 类型错（字符串当数字、数组当对象） | 拒绝 |
| recipe 指向不存在的 Style | 接受 + `Log.Warn`，运行时回退默认 recipe（`ApplyRecipeStyle` 的既有安全行为 `src/Ui/SettingsAppearanceRuntime.cs:197`）——包可以引用宿主未来才有的样式，不必因缺样式整包作废 |

### 4.7 校验顺序

1. 读文件（≤1 MB，UTF-8 无 BOM）→ JSON 解析（失败：`JSON 解析失败：<原因>`）
2. `schema` 检查（>1 拒绝）
3. `id` 正则 + 保留字 + 是否与内置重名
4. `name` 非空（≤64 字符）
5. `theme`：字符串 → 查 `ThemeCatalog`；对象 → 用 `ThemeFile` 的解析器校验（只校验 `appearance` 段，走同一套 `Range/Color/Bool/Number` 校验）
6. `cards`：逐字段校验 + 枚举/区间
7. `settings`：逐字段校验；35 键名必须在 `SettingsTheme.PaletteKeys` 里（未知键 Warn 后忽略，与现有 `SettingsTheme.Apply` 语义一致）
8. recipe 键存在性：不存在只 Warn
9. 通过 → 产出 `AppearancePackDocument`（纯数据），**不碰设置**

## 5. 切换语义：切包 = 全参数快照重置

### 5.1 三条不变量

- **I1 快照性**：切包结果只取决于「包 + 宿主基线」，与切之前的外观无关。
- **I2 幂等**：对同一个包重复切 N 次，设置逐字段相同（可用于自检）。
- **I3 非视觉零改动**：`Cards` / `Hotkeys` / `Data` / 位置 / 尺寸 一律不动（沿用 `ApplyAppearanceDelta` 的既有边界）。

### 5.2 重置顺序（10 步，顺序本身是设计的一部分）

| # | 动作 | 为什么必须在这个位置 |
|---|---|---|
| 1 | 解析 + 校验包，解析主题（内联或 id） | 失败要在碰设置之前 |
| 2 | 克隆工作副本（`SettingsWindow.TryClone`） | 编辑器持有 `Cards` 里的实例，不能换树 `src/Ui/Settings/Sections/AppearanceThemeSection.cs:443` |
| 3 | `snapshot = AppearanceBaseline.Build(pack)`：`new Settings()` 上逐层写，产出一份完整 `Settings` 视觉快照 | 快照在内存里算完，天然幂等（I2） |
| 4 | 写 `working.Style = snapshot.Style`（整块替换） | 现状是 `Style.Endfield` 整块替换 + 其他字段增量；改成整块 Style 才能清干净 |
| 5 | 写 `working.Overlay.CornerRadius / Shadow`、`working.Cli` 四项 | 主题层同时写 `Style` 与 `Overlay`/`Cli`，必须一起落 |
| 6 | 写 `working.Behavior.SettingsAppearanceId` | 身份字段，早于资源刷新，避免设置页先按旧包渲染 |
| 7 | `Normalize()` + `CardModel.Normalize()` | 钳制与派生（`DividerMargin` 等在渲染期算） |
| 8 | `SettingsAppearanceRuntime.Apply(pack.Settings, dark, previewBg)` | 先写调色板（第 93 行）再写几何（101–110）再写纹理（118）——纹理颜色取 `BorderSoft`，必须在调色板之后 |
| 9 | 外观资源重建：`SettingsSectionContext.ApplyAppearance` → 对每张卡重新 `Configure`（`CornerStyle`/宽度/边缘条/描边）、卡片编辑器配色、离屏预览重绘 | `CardFrame` 的 `CornerStyle/Radius/EdgeBar` 是公共字段 `src/Ui/CardFrame.cs:128-131`，由 `Configure(...)` 写入并 `InvalidateVisual()`（`:140-148`），几何在 `OnRender` 每次重算（`:158`）；字段不会自动跟着 `Style` 变，**不重新 `Configure` 就仍是旧值** |
| 10 | 标脏 + 状态行提示「已套用外观包「现代」，点“保存并应用”生效」；保存链路落盘 | 与现有草稿语义一致 |

> 第 8 步的 `SectionTitle` 恢复依赖 `SettingsAppearanceRuntime` 的 `_defaultSectionTitle` 缓存 `src/Ui/SettingsAppearanceRuntime.cs:133`——**包 recipe 必须能指向默认键**，否则切回默认包会拿到上一个包的 Style（现有注释已记录这个坑）。

### 5.3 重置 vs 保留

**全部重置**（切包时无条件写包值/基线）：§3.1 全部 48 行、§3.2 全部 24 行、§3.3 全部 19 行；其中 §3.3 的「15 个部件 recipe」一行对应 15 个 `Settings*` 资源键，两行调色板对应明暗各 35 键（共 70 键）。这是「切包 = 全参数快照」的最小完备集合。

**保留**（切包不碰）：卡片列表与顺序、每张卡片的内容与位置尺寸、热键、数据源与缓冲区、`Behavior` 除 `SettingsAppearanceId` 外全部（含明暗与预览底色）、`Overlay` 除 `CornerRadius/Shadow` 外全部、`Style.ShowValidityMark`、`Style.CardAlign/FixedWidth/CardSlide`、`Style.Markdown` 里包未写的档位（回落 H）。

**用户自定义的保留边界（开发阶段 = 不保留）**：C21 明确“开发阶段不做用户覆盖保留”。所以：
- 用户手动改任意外观字段 → `ClearThemeIdentity` 把 `AppearanceId` 置空（现有行为 `src/Ui/Settings/Sections/AppearanceThemeSection.cs:790`），身份变「自定义」；
- 之后**再次选包**或**重启**，那些手改值被包快照覆盖（不是“记住我的微调”）。设置页状态行必须写明这条（文案见 §9.4）。

### 5.4 重启回包值

启动链（`SettingsLoader.Load` 之后、卡片构建之前）新增一步 `AppearanceStartup.Reapply(settings)`：
- `Style.AppearanceId` 非空且能找到包 → 用 §5.2 的快照重放（只写视觉字段），并比对差异字段；差异数 > 0 时 `Log.Info` 一条：`外观包「现代」在启动时重置了 6 个字段：CornerStyle、EdgeBar…`（最多列 8 个）。
- `AppearanceId` 为空（自定义）→ 不重放，设置原样。
- 找不到包（用户删了包文件）→ `Log.Warn` + 视为自定义（不静默套第一个包）。
- 截图/自检路径同样调用这一步（`src/Ui/Screenshots.cs:650/747` 现在直接 `SettingsAppearanceRuntime.Apply`），否则截图拍到的不是用户看到的。

### 5.5 “脱包”与手动微调

- 下拉首项「自定义（当前外观）」→ `Style.AppearanceId = ""`，**保留当前令牌不覆盖**（现状语义，`src/Ui/Settings/Sections/AppearanceThemeSection.cs:430`）。
- 手动改字段 → 同上（`ClearThemeIdentity`），但**保存链路不经过它**（保存不是“手改外观”）。
- 设置页外观单独下拉 → 只写 `Behavior.SettingsAppearanceId`（`src/Ui/Settings/Sections/AppearanceThemeSection.cs:405`），不改卡片；下一次切卡片包/重启时按快照重置（满足 C21，不再“各自漂移”）。

### 5.6 失败回滚

- 任一步失败（包校验、主题缺失、克隆失败、`ApplyAppearanceDelta` 异常）→ **不写 `working`**，状态行显示原因（`套用外观包失败：…`），`Log.Warn`。
- 已写部分？不会发生：第 4–6 步都在内存克隆上做，直到第 9 步刷新前工作副本才被整块替换（`ApplyAppearanceDelta` 一次性赋值）。若第 9 步刷新抛异常，工作副本已是新值但未落盘——状态行提示「已套用但刷新失败，请重开设置窗」，不自动回滚（回滚需要整树快照，违背“不换树”）。

### 5.7 重入守卫

沿用 `_applyingAppearance` / `_syncing` / `_applyingTheme` 三个布尔（`src/Ui/Settings/Sections/AppearanceThemeSection.cs:328`）：重建下拉、程序化改 `SelectedIndex` 期间一律静默，否则「自定义」首项会清掉身份（现有注释已记录）。

## 6. 现代包（C16）

### 6.1 意图

现代包让卡片与设置页统一到中性语言：卡片黑底白字、高透明并默认开启桌面取样毛玻璃，设置页亮色白底黑按钮 / 暗色黑底灰按钮，Apple 连续圆角、网格纹理、无边缘条。它同时是默认包。

### 6.2 主题层（内联，`modern.mpack` 的 `theme`）

| 键 | 值 | 说明 |
|---|---|---|
| `colors.foreground` | `#F5F5F7` | 暗色白字 |
| `colors.background` | `#000000` | 纯黑底 |
| `colors.backgroundOpacity` | 0.45 | 高透：桌面取样玻璃透出明显但不糊字 |
| `colors.accent` | `#F5F5F7` | 强调=暗色白 |
| `colors.danger` | `#FF453A` | iOS 暗色红 |
| `colors.success` | `#32D74B` | iOS 暗色绿 |
| `colors.warning` | `#FF9F0A` | iOS 暗色橙 |
| `colors.progress` | 不写 | 跟随 `Accent` |
| `colors.muted` / `border` / `panel` / `scrollbar` / `scrollbarHot` | `#8CF5F5F7` / `#1AF5F5F7` / `#0AF5F5F7` / `#2EF5F5F7` / `#52F5F5F7` | 按 `#F5F5F7` 显式写死软色，避免派生链在黑白之间反转错位 |
| `typography` | `fontFamily: "Noto Sans SC"`、`fontSize: 15`、`bold: false`、`iconScale: 1.1`、`lineHeight: 0`、`textAlign: "Left"` | C7.1 的字体名（卡片侧默认已改，见 `src/Contracts/Core/Settings.cs:699`） |
| `shape.cornerRadius` | 22 | Apple 连续圆角的半径基线 |
| `shape.padding` | 16 | 比终末地松 4 |
| `shape.shadow` | true | 黑卡 + 桌面取样玻璃仍需要投影分层 |
| `shape.progressShape` / `ringShape` | `Round` | 中性 |
| `outline.enabled` | false | 无描边 |
| `cliPanel` | 460 / 420 / 140 / 12 | 不变 |
| `industrial.monoReadouts` | false | 不用等宽读数 |
| `industrial.decoration` / `density` | `Grid` / 0.35 | **网格纹理**（C16 明确要求）；`Grid` 由 `OverlaySurface.BuildDecorationBrush` 生成 `src/Ui/OverlaySurface.cs:1326` |
| `industrial.contour*` | 默认 | 不启用等高线 |
| `motion.profile` | `Current` | 中性动效，不进工业档 |
| `motion.textEffect` / `effect` | `None` / `None` | 无文字粒子、无循环动效 |
| `motion.loop` | false | 同上 |
| `motion` 其余数值 | 默认 | — |

### 6.3 卡片层（`cards`）

| 键 | 值 | 说明 |
|---|---|---|
| `cornerStyle` | `Apple` | 连续圆角族（`CardShapeGeometry.Build` 第三参）`src/Ui/CardFrame.cs:158` |
| `edgeBar.enabled` | false | **无边缘条**（C16） |
| `edgeBar.width/color/wipe` | 3 / `""` / false | 关掉但仍写全，切包后才不会残留 |
| `scrollbarStyle` | `Default` | 中性细滚动条 |
| `bracketStyle` | `Default` | 但七开关里 `cornerBrackets=false` 关闭角括号 |
| `material` | true / true / 18 / 10 / `DesktopFeed` / `Auto` | 默认开启桌面取样毛玻璃与 G0 边缘光；“高透”由 `backgroundOpacity` 与玻璃共同承担 |
| `backgroundImage` | `""` / 1.0 / `UniformToFill` | 无背景图 |
| `endfield` | `shadow: true`、`buttons: true`、其余 5 项 `false`、`footerText: ""` | 逐项取值理由见下；**不能一把全 false**（§1.3 有消费） |

逐项取值理由（七开关都有渲染后果，见 §1.3）：

- `shadow: true`——黑卡靠柔和环境遮蔽（32px / 0.24）分层；关掉会切成硬投影（26px / 0.55），黑底玻璃会贴死在桌面上。
- `selectionBar: false`——列表、树、数据控件的选中态不再画 3px 竖条。
- `buttons: true` + `cutCorners: false`——沿用 modern 按钮模板的 4px 微圆角，但主行动不切角，得到 C16 要的「黑按钮 / 灰按钮」而不是终末地切角按钮。
- `segmentProgress: false`——配合 `progressShape: Round`、`ringShape: Round`，进度条连续无分段格。
- `meta: false`——**代价**：所有卡片不再显示 `// 01 /` 页头与 `v{version} · MON {nn}` 页脚（`CardMeta.Enabled/Header/Footer` 全返回空）。这是 C16「中性现代」的取舍：现代观感不带编号铭牌。若产品上要保留编号，**只**把这一项改回 `true`，其余六项不变；此时页脚模板仍是空串，会走默认 `v{version} · MON {monitor}`。
- `cornerBrackets: false`——不画四角括号。
- `cutCorners: false`——徽标与按钮不做 45° 切角。

### 6.4 设置页层（`settings`）

几何：`windowRadius 20`、`innerRadius 10`、`cardRadius 12`、`navWidth 224`、`navItemHeight 44`、`navItemRadius 10`、`navBarWidth 3`、`dividerThickness 1`、`buttonRadius 10`、`sectionMarker "·"`、`texture "None"`、`textureDensity 0.5`、recipe 全部默认键。

调色板（35 键，亮色 = 白底黑按钮；暗色 = 黑底灰按钮）：

| 键 | 亮色（Light） | 暗色（Dark） |
|---|---|---|
| Accent | `#1D1D1F` | `#F5F5F7` |
| AccentSoft | `#EFEFF0` | `#2C2C2E` |
| AccentText | `#FFFFFF` | `#1D1D1F` |
| WindowBg | `#FFFFFF` | `#000000` |
| CardBg | `#FFFFFF` | `#1C1C1E` |
| BorderSoft | `#E5E5EA` | `#38383A` |
| Divider | `#EFEFF0` | `#2C2C2E` |
| TextPrimary | `#1D1D1F` | `#F5F5F7` |
| TextSecondary | `#6E6E73` | `#A1A1A6` |
| Danger | `#D70015` | `#FF453A` |
| PanelBg | `#F5F5F7` | `#1C1C1E` |
| HeaderBg | `#FFFFFF` | `#000000` |
| HeaderBorder | `#E5E5EA` | `#2C2C2E` |
| BadgeBg | `#F2F2F7` | `#2C2C2E` |
| HoverBg | `#F5F5F7` | `#2C2C2E` |
| PressedBg | `#EBEBED` | `#3A3A3C` |
| AccentHover | `#333336` | `#FFFFFF` |
| AccentPressed | `#000000` | `#D1D1D6` |
| DisabledBg | `#F2F2F7` | `#1C1C1E` |
| DisabledText | `#AEAEB2` | `#636366` |
| SelectedBg | `#EFEFF0` | `#2C2C2E` |
| SelectedStrongBg | `#E5E5EA` | `#3A3A3C` |
| NavSelectedBg | `#E5E5EA` | `#3A3A3C`（灰色选中，避免白色抢眼） |
| NavSelectedText | `#1D1D1F` | `#F5F5F7` |
| InputBg | `#FFFFFF` | `#1C1C1E` |
| PopupBg | `#FFFFFF` | `#2C2C2E` |
| PreviewBg | `#F2F2F7` | `#1C1C1E` |
| PrimaryBg | `#1D1D1F`（黑按钮） | `#3A3A3C`（灰按钮） |
| PrimaryText | `#FFFFFF` | `#FFFFFF` |
| PrimaryBorder | `#1D1D1F` | `#48484A` |
| PrimaryHover | `#333336` | `#48484A` |
| PrimaryPressed | `#000000` | `#2C2C2E` |
| SliderTrack | `#E5E5EA` | `#38383A` |
| Scrollbar | `#C7C7CC` | `#48484A` |
| ScrollbarHot | `#8E8E93` | `#8E8E93` |

### 6.5 与 Endfield 的逐项差异

| 项 | Endfield（现状默认，`docs/themes/endfield.mptheme`） | 现代 | 差异性质 |
|---|---|---|---|
| 卡片背景 | `#101110` 暖黑，透明度 0.555 | `#000000`，0.45 | 更黑 + 更透 |
| 卡片前景 | `#F5F5F0` 纸白 | `#F5F5F7` 暗色白 | 冷白化 |
| 强调色 | `#FFFA00` 信号黄 | `#F5F5F7` 暗色白 | 去信号色 |
| 毛玻璃 | 关 | 开，`DesktopFeed` / 18px / 10fps | 默认桌面取样玻璃 |
| 卡片圆角 | 7 | 22 | 更大 |
| 圆角族 | `Round` | `Apple` | 连续曲率 |
| 阴影 | false | true | 高透需要阴影 |
| 纹理 | `Contour`（等高线）0.5 | `Grid`（网格）0.35 | 工业 → 中性 |
| 等宽读数 | true | false | 去工业感 |
| 文字对齐 | `Card`（跟随卡片） | `Left` | 左对齐 |
| 文字粒子 | `Particle` | `None` | 去动效 |
| 循环动效 | `Contour`，`loop: true` | `None`，`loop: false` | 去循环 |
| 内边距 | 12 | 16 | 更松 |
| 图标缩放 | 1.1 | 1.1 | 不变 |
| 边缘条 | 关（0 项配置） | 关（4 项显式写死） | C21 修复：不再残留 |
| 滚动条 / 括号 | 无归属 | `Default / Default` 显式 | C21 修复 |
| `Endfield` 七开关 | 全 true | `shadow`/`buttons` true，其余 5 项 false | 去铭牌/角括号/切角/竖条/分段；保留柔和投影与现代按钮族 |
| 设置窗圆角 | 22 | 20 | — |
| 设置窗导航 | 220 / 46 / 7 | 224 / 44 / 10 | — |
| 设置页竖条 / 分隔线 | 3 / 2 | 3 / 1 | 更细 |
| 主按钮圆角 | 4 | 10 | 更圆 |
| 分组标记 | `//` | `·` | 中性 |
| 设置页纹理 | `None` | `None` | 不变（纹理只在卡片上） |
| 设置页强调 | `#F2E900` 信号黄 | `#1D1D1F` / `#F5F5F7` | 黑白 |
| 设置页导航选中 | 亮底黄字 | 亮色浅灰底黑字 / 暗色 `#3A3A3C` 底白字 | 暗色不再整条纯白 |
| 设置页主按钮 | 暗底黄字 / 亮底黑字 | 亮底黑按钮 / 暗底灰按钮 | C16 明确要求 |

### 6.6 “深色反色”的现状约束与预留

- 设置页有明暗两套调色板，`SettingsTheme.Apply(dark, …, pack.Dark/Light)` `src/Ui/SettingsTheme.cs:93` 已经支持；现代包的“深色反色”由 §6.4 的 Dark 列承担。
- **卡片没有明暗分支**：`StyleSettings` 是单套色，卡片渲染不读 `Behavior.SettingsTheme`（全仓 `SettingsTheme` 只被设置窗与截图使用）。现代包直接把卡片定为黑底白字，因此系统明暗切换时卡片不变，设置页仍各自取明暗调色板。
- 本文的处理：**不**在本期给卡片加随系统明暗切换的变体（超出 I.2 范围、会动 `StyleSettings` 语义与全量渲染）。
- 预留写法：`cardsAlt` 顶层段（与 `cards` 同构）在 schema 1 里**不解析**，解析器遇到只 `Log.Warn`「cardsAlt 尚未支持」；未来实现条件写在 `AppearanceBaseline.Build` 的注释里：`StyleSettings` 需要“按明暗选择”的能力（或卡片窗口能拿到 `Behavior.SettingsTheme`）。
- 缺口登记：R2（§10）。

## 7. 迁移

### 7.1 默认 `endfield → modern` 的影响面

**方案 A（采用）**：不只把默认包 id 换成 `modern`，同时把**代码字段默认值**换成现代基线（§3 的“基线(H)”列），并让 `endfield` 包显式写全自己的值。

理由：如果只改 `AppearanceCatalog.DefaultId`，那么在“启动重放之前”的所有路径（首帧绘制、`--screenshot-*`、新卡片创建、自检快照、设置页未打开时）拿到的仍是终末地深色，随后被重放成白色 → 同一进程两套真相、截图基线抖动、用户看到闪一下。
**代价**：`Settings.StyleSettings/OverlaySettings` 字段默认、`SettingsTheme.Palette` 基线、`Theme.xaml` 令牌默认、`SettingsAppearancePack` 字段默认全要改；所有断言旧默认值的自检/测试与截图基线要同步（§9.3）。这是可接受的一次性成本，换来“任何时刻的默认值 = 默认包”。

**影响面清单**：

| 位置 | 现在 | 改成 |
|---|---|---|
| `src/Core/AppearanceCatalog.cs:44` `DefaultId` | `"endfield"` | `"modern"` |
| `src/Core/AppearanceCatalog.cs:53` `NormalizeId` | `endfield-ink/paper → DefaultId` | 保留归一，目标自然变成 `modern` |
| `src/Contracts/Core/Settings.cs:740` `Style.CornerStyle` 等 | 见 §3 | 现代基线 |
| `src/Contracts/Core/Settings.cs` `AppearanceId = "endfield"` | `endfield` | `modern` |
| `src/Contracts/Core/Settings.cs:1053` `SettingsAppearanceId = "endfield"` | `endfield` | `modern` |
| `src/Core/SettingsAppearanceCatalog.cs` 字段默认 + 内置 pack | Endfield 22px 等 | 默认 = 现代；`Load()` 改为从包派生（§9.2） |
| `src/Contracts/Core/EndfieldStyleSettings.cs` 七开关默认 | 全 `true` | `Shadow=true`、`Buttons=true`、其余五项 `false`（§6.3 的现代取值）。`endfield` 内置包由 `Make(chrome: true)` 显式写 true×7（`src/Core/AppearanceCatalog.cs:148-166`），不依赖字段默认，观感不受影响；`arknights/wuling` 本就显式写值。ABI 无变化 |
| `src/Contracts/Core/Settings.cs` `Style.Decoration` / `DecorationDensity` 默认 | `None` / 0.5 | `Grid` / 0.35（= 现代包的网格纹理） |
| `src/Ui/SettingsTheme.cs:15` 基线调色板 | 终末地黄 | 现代（§6.4） |
| `src/Ui/Theme.xaml:55` 令牌默认 | 22/7/8/7/4/220/46/3/2/`//` | 20/10/12/10/10/224/44/3/1/`·` |
| `src/Ui/SettingsWindow.xaml.cs:113` / `src/Ui/SettingsWindow.Appearance.cs:213` / `src/Ui/Settings/Sections/AppearanceThemeSection.cs:375` 的 `"endfield"` 兜底 | 字面量 | `AppearanceCatalog.DefaultId` |
| `src/Ui/Screenshots.cs:650/747` `Find(...)` 默认 | 读 `Behavior.SettingsAppearanceId`（默认 endfield） | 读包 + 启动重放 |
| `src/SelfTest.cs:1240`–`1245`、`src/SelfTest.cs:1251`–`1253`、`src/SelfTest.cs:1284`、`src/SelfTest.cs:719`–`738` | 断言 endfield/七开关全 true | 改为断言 modern + 快照恢复；新增包解析/快照/幂等断言 |
| `docs/README.md` 文档索引 | 无本文件 | 补一行（本任务写域外，登记为缺口 G1） |

> 新增 `docs/themes/modern.mptheme`：**不新增**。现代的主题数据只存在于 `modern.mpack` 内联段，避免同一套值两份来源（主题下拉里不会出现“现代”；外观包下拉里出现）。`endfield/arknights/wuling` 继续用 `docs/themes/*.mptheme` 作主题层数据。

### 7.2 SchemaVersion 7 → 8

`Settings.CurrentSchemaVersion` 从 7 升到 8，`SettingsLoader` 加一条一次性迁移（照 `version == 6` 的先例 `src/Core/SettingsLoader.cs:49`）：

```csharp
// SettingsLoader.Load：version == 7 分支，早于「旧版本按损坏处理」
if (version == 7)
{
    Settings migrated = MigrateV7ToV8(root);   // 只改视觉身份与外观字段
    needsSave = true;
    Log.Info("设置已从 SchemaVersion 7 迁移到 8：外观身份归一为 modern，按包快照重置视觉字段");
    return migrated;
}
```

`MigrateV7ToV8` 规则：

| 旧 `Style.AppearanceId` / `Behavior.SettingsAppearanceId` | 迁移结果 |
|---|---|
| `""`（自定义）、`"endfield"`、`"endfield-ink"`、`"endfield-paper"`、未知 id | → `"modern"`，并按 modern 快照重置全部视觉字段（C16：“直接迁移/重置现有配置”） |
| `"arknights"` / `"wuling"` | 保留 id，按该包快照重放（尊重用户显式选择，同时让新增字段有值） |
| 卡片/热键/数据/位置 | 原样保留（迁移只碰 §3 的视觉字段） |

> 为什么升 schema 而不是“悄悄在 Normalize 里改”：外观字段从“增量可残留”变成“唯一 owner + 快照重置”是**语义变更**，按 AGENTS §6.1 与现有 v6→v7 先例，用一次性迁移显式落盘，可回滚（`settings.json.bak`）、可审计（`Log.Info` 一条）。

### 7.3 旧包 / 旧主题兼容

- 旧 id 继续可用：`endfield`、`arknights`、`wuling` 三包保留（现在是 .mpack，数据来自旧 C# 常量与旧 .mptheme），不再默认。
- 旧 .mptheme 兼容：schema 1 不变，所有新增参数都是**包层**字段，主题层不新增键 → 用户手里的旧 .mptheme 导入行为完全不变（仍是增量，仍只写非 null）。
- 旧 `settings.json` 里 `Style.ThemeName` 残留的“终末地”文案：迁移时置为 `"现代"`（与 `AppearanceId` 同步），否则下拉显示与身份不一致。
- 旧 .mpack？不存在（本设计首次引入格式），因此没有包袱。

### 7.4 回滚

`ConfigStore.Save` 已留 `settings.json.bak`（AGENTS §6.1）。迁移失败（JSON 反序列化异常）→ 按现有损坏路径备份 + 默认设置，不静默降级。

## 8. 完整示例：`modern.mpack`

```json
{
  "schema": 1,
  "version": 1,
  "id": "modern",
  "name": "现代",
  "description": "黑卡白字、桌面取样毛玻璃；Apple 连续圆角、网格纹理、无边缘条。",
  "theme": {
    "appearance": {
      "colors": {
        "foreground": "#F5F5F7",
        "background": "#000000",
        "backgroundOpacity": 0.45,
        "accent": "#F5F5F7",
        "danger": "#FF453A",
        "success": "#32D74B",
        "warning": "#FF9F0A",
        "muted": "#8CF5F5F7",
        "border": "#1AF5F5F7",
        "panel": "#0AF5F5F7",
        "scrollbar": "#2EF5F5F7",
        "scrollbarHot": "#52F5F5F7"
      },
      "typography": {
        "fontFamily": "Noto Sans SC",
        "monoFont": "",
        "fontSize": 15,
        "bold": false,
        "iconScale": 1.1,
        "lineHeight": 0,
        "textAlign": "Left"
      },
      "shape": {
        "cornerRadius": 22,
        "padding": 16,
        "shadow": true,
        "progressShape": "Round",
        "ringShape": "Round"
      },
      "outline": { "enabled": false, "color": "#000000", "thickness": 1.2 },
      "cliPanel": { "maxWidth": 460, "maxHeight": 420, "entryMaxHeight": 140, "maxEntries": 12 },
      "industrial": {
        "monoReadouts": false,
        "decoration": "Grid",
        "decorationDensity": 0.35,
        "contourLevels": 12,
        "contourEvening": 0.72,
        "contourRelief": 1,
        "contourSmooth": 2,
        "contourMinLoopArea": 26
      },
      "motion": {
        "profile": "Current",
        "textEffect": "None",
        "textParticleSize": 2.2,
        "textParticleCount": 900,
        "textParticleSpeed": 1,
        "textParticleNearest": true,
        "textParticleGeometry": false,
        "effect": "None",
        "loop": false,
        "durationMs": 2600,
        "amplitude": 0.1,
        "pulseThickness": 2,
        "scanlineThickness": 2,
        "speed": 1
      }
    }
  },
  "cards": {
    "cornerStyle": "Apple",
    "edgeBar": { "enabled": false, "width": 3, "color": "", "wipe": false },
    "scrollbarStyle": "Default",
    "bracketStyle": "Default",
    "material": {
      "acrylic": true,
      "blurRadius": 18,
      "blurFps": 10,
      "glassMode": "DesktopFeed",
      "glassSource": "Auto"
    },
    "backgroundImage": { "path": "", "opacity": 1.0, "stretch": "UniformToFill" },
    "endfield": {
      "shadow": true, "selectionBar": false, "buttons": true,
      "segmentProgress": false, "meta": false, "cornerBrackets": false,
      "cutCorners": false, "footerText": ""
    }
  },
  "settings": {
    "fontFamily": "Noto Sans SC",
    "windowRadius": 20,
    "innerRadius": 10,
    "cardRadius": 12,
    "navWidth": 224,
    "navItemHeight": 44,
    "navItemRadius": 10,
    "navBarWidth": 3,
    "dividerThickness": 1,
    "buttonRadius": 10,
    "sectionMarker": "·",
    "texture": "None",
    "textureDensity": 0.5,
    "dark": {
      "Accent": "#F5F5F7", "AccentSoft": "#2C2C2E", "AccentText": "#1D1D1F",
      "WindowBg": "#000000", "CardBg": "#1C1C1E", "BorderSoft": "#38383A",
      "Divider": "#2C2C2E", "TextPrimary": "#F5F5F7", "TextSecondary": "#A1A1A6",
      "Danger": "#FF453A", "PanelBg": "#1C1C1E", "HeaderBg": "#000000",
      "HeaderBorder": "#2C2C2E", "BadgeBg": "#2C2C2E", "HoverBg": "#2C2C2E",
      "PressedBg": "#3A3A3C", "AccentHover": "#FFFFFF", "AccentPressed": "#D1D1D6",
      "DisabledBg": "#1C1C1E", "DisabledText": "#636366",
      "SelectedBg": "#2C2C2E", "SelectedStrongBg": "#3A3A3C",
      "NavSelectedBg": "#3A3A3C", "NavSelectedText": "#F5F5F7",
      "InputBg": "#1C1C1E", "PopupBg": "#2C2C2E", "PreviewBg": "#1C1C1E",
      "PrimaryBg": "#3A3A3C", "PrimaryText": "#FFFFFF", "PrimaryBorder": "#48484A",
      "PrimaryHover": "#48484A", "PrimaryPressed": "#2C2C2E",
      "SliderTrack": "#38383A", "Scrollbar": "#48484A", "ScrollbarHot": "#8E8E93"
    },
    "light": {
      "Accent": "#1D1D1F", "AccentSoft": "#EFEFF0", "AccentText": "#FFFFFF",
      "WindowBg": "#FFFFFF", "CardBg": "#FFFFFF", "BorderSoft": "#E5E5EA",
      "Divider": "#EFEFF0", "TextPrimary": "#1D1D1F", "TextSecondary": "#6E6E73",
      "Danger": "#D70015", "PanelBg": "#F5F5F7", "HeaderBg": "#FFFFFF",
      "HeaderBorder": "#E5E5EA", "BadgeBg": "#F2F2F7", "HoverBg": "#F5F5F7",
      "PressedBg": "#EBEBED", "AccentHover": "#333336", "AccentPressed": "#000000",
      "DisabledBg": "#F2F2F7", "DisabledText": "#AEAEB2",
      "SelectedBg": "#EFEFF0", "SelectedStrongBg": "#E5E5EA",
      "NavSelectedBg": "#E5E5EA", "NavSelectedText": "#1D1D1F",
      "InputBg": "#FFFFFF", "PopupBg": "#FFFFFF", "PreviewBg": "#F2F2F7",
      "PrimaryBg": "#1D1D1F", "PrimaryText": "#FFFFFF", "PrimaryBorder": "#1D1D1F",
      "PrimaryHover": "#333336", "PrimaryPressed": "#000000",
      "SliderTrack": "#E5E5EA", "Scrollbar": "#C7C7CC", "ScrollbarHot": "#8E8E93"
    }
  }
}
```

> 该示例里每个数值都必须与 §3 的“基线(H)/现代值”列一致；实现后由自检逐字段断言（§9.3），防止文档与代码漂移。

## 9. 实现步骤（文件 / 类型 / 函数级）

### 9.1 顺序与依赖

1. **字体资产**（I.3 并行）：卡片侧 `StyleSettings.FontFamily` 默认为 `Noto Sans SC`（`src/Contracts/Core/Settings.cs`，`Normalize` 会把旧默认归一到它）。I.2 实现时把 `SettingsAppearancePack.FontFamily` 默认与 `Theme.xaml` 的 `AppFontFamily` 一起改成同一字体名，否则 §9.3 第 5 项「H = 现代值」在设置页字体上不成立。`assets/fonts/NotoSansSC-VF.ttf` 常驻嵌入；Maple 因体积已移除，`HudFont` 加载失败时回落系统微软雅黑。
2. 包格式与解析（无 UI 依赖，可先合）。
3. 基线/快照（依赖 1 的默认值改造）。
4. 迁移与默认 id。
5. 设置页 UI 接线（本任务不做，只标位置）。
6. 自检与截图基线。

### 9.2 文件与函数清单

| 动作 | 文件 | 类型/函数（签名） | 说明 |
|---|---|---|---|
| 新增 | `src/Core/AppearancePackDocument.cs` | `public sealed class AppearancePackDocument`（`int Schema; int Version; string Id; string Name; string Description; ThemeDocument Theme; CardAppearance Cards; SettingsAppearancePack Settings;`） | 纯数据；与序列化 DTO 规则一致（public 字段 + 无参构造） |
| 新增 | 同上 | `public sealed class CardAppearance`（§3.2 的 18 个字段，bool/double/string/enum-as-string） | 卡片层唯一载体 |
| 新增 | 同上 | `public sealed class AppearanceEdgeBar / AppearanceMaterial / AppearanceBackgroundImage / AppearanceEndfieldChrome` | 子段分组，保持 JSON 结构 = 类型结构 |
| 新增 | `src/Core/AppearancePackFile.cs` | `public const int SupportedSchema = 1; public const int MaxImportBytes = 1024*1024;` `public static bool TryParse(string json, string sourceName, out AppearancePackDocument doc, out string error)` `public static bool TryImport(string path, out AppearancePackDocument doc, out string error)` `public static bool TryExport(AppearancePackDocument doc, string path, out string error)` | 校验顺序见 §4.7；错误带 JSON 路径；复用 `ThemeFile` 的 `ThemeObject` 读取器与 `Settings.Normalize*` 的区间常量（不复制魔法数） |
| 新增 | `src/Core/AppearanceBaseline.cs` | `internal static class AppearanceBaseline` `public static Settings Create()` `public static Settings Build(AppearancePackDocument pack)` `public static IReadOnlyList<string> VisualFieldNames()` `public static int CopyVisualFields(Settings from, Settings to)` | `Build` = `new Settings()` ⊕ 主题层 ⊕ 卡片层 ⊕ 设置页层；`CopyVisualFields` 返回改动字段数（日志/自检用） |
| 修改 | `src/Core/AppearanceCatalog.cs` | `DefaultId = "modern"`；`AppearancePack` 增加 `Version / Document / Cards`；`Load()` 从内嵌 `.mpack` 读取（缺失回落 C# 常量）；`Find` 语义不变 | 保留 `Chrome` 字段做兼容（= `Cards.Endfield` 视图） |
| 修改 | `src/Core/AppearanceCatalog.cs` | `AppearanceRuntime.TryApply(Settings settings, AppearancePack pack, out string error)` → 内部改为 §5.2 快照流程（签名不变，调用方无感） | 新增 `AppearanceRuntime.TryApplySnapshot(Settings working, AppearancePackDocument doc, out int changed, out string error)` 供启动重放与单测 |
| 修改 | `src/Core/SettingsAppearanceCatalog.cs` | `Load()` 改为从 `AppearanceCatalog.Load()` 的 `Settings` 派生（同一份 .mpack 单一来源）；`Find` 保持“未知→首项” | 消除“两套 catalog 各写一份数据”的漂移风险 |
| 修改 | `src/Contracts/Core/Settings.cs` | `CurrentSchemaVersion = 8`；§7.1 的字段默认；`AppearanceId = "modern"`；`SettingsAppearanceId = "modern"` | 只改默认值，不改字段名/类型 |
| 修改 | `src/Core/SettingsLoader.cs` | 新增 `static Settings MigrateV7ToV8(Dictionary<string,object> root)` + `version == 7` 分支 | 规则见 §7.2 |
| 新增 | `src/Core/AppearanceStartup.cs` | `internal static class AppearanceStartup { public static int Reapply(Settings settings, bool log) }` | 启动重放（§5.4）；返回重置字段数 |
| 修改 | `src/Ui/SettingsTheme.cs` | `Palette` 基线换成现代（§6.4） | 落 `Theme.xaml` 令牌默认同步 |
| 修改 | `src/Ui/Theme.xaml` | 55–70 行令牌默认值 | 见 §7.1 |
| 修改 | `src/Ui/Settings/Sections/AppearanceThemeSection.cs` | `ResetThemeClick`：身份非空 → 重放当前包；身份为空 → 回 `H`（配套 `_themeStatusText` 文案） | 语义变更点，容易被忽略 |
| 修改 | `src/Ui/Screenshots.cs` | 650/747 行：先 `AppearanceStartup.Reapply` 再 `SettingsAppearanceRuntime.Apply` | 截图与真实外观一致 |
| 新增 | `docs/appearances/modern.mpack`、`endfield.mpack`、`arknights.mpack`、`wuling.mpack` | 数据 | endfield/arknights/wuling 必须补全 §3 的字段（现在的 C# 常量只写 seven-bool） |
| 修改 | `MirrorpondHUD.csproj` | `EmbeddedResource` 一行 | §4.1 |

### 9.3 自检（`--selftest` 新增项）

1. **包解析**：四份内置包全部 `TryParse` 通过；`schema: 2` 被拒；坏颜色/越界数值/未知枚举被拒且错误含 JSON 路径。
2. **快照幂等**：同一 `modern.mpack` 连续 `Build` 两次，`CopyVisualFields` 差异 0。
3. **切包恢复（C21 回归）**：`modern → endfield → modern` 后，`CornerStyle/EdgeBar×4/ScrollbarStyle/BracketStyle/Acrylic/BackgroundImage` 全部等于 modern 值；反向亦然。
4. **无重复 owner**：断言 §3 的字段集合在三层快照里各出现一次（`VisualFieldNames()` 去重后数量 = 总数），任一重复 → FAIL。
5. **文档/代码一致**：内置 `modern.mpack` 每个数值 == 对应字段默认（§3 基线列）；不一致 → FAIL 并打印字段名。
6. **迁移**：v7 JSON（endfield 身份 + 微调过的外观）→ `MigrateV7ToV8` → `AppearanceId == "modern"`、`CornerStyle == "Apple"`、卡片/热键数量不变。
7. **启动重放**：settings 里 `AppearanceId = "modern"` 但 `EdgeBar = true` → `Reapply` 返回 > 0 且 `EdgeBar == false`。
8. **七开关逐项**：断言 `modern` 包解析出的 `shadow==true`、`buttons==true`、`selectionBar/segmentProgress/meta/cornerBrackets/cutCorners==false`，且快照写入后 `settings.Style.Endfield` 逐字段相等（防实现者图省事一把全 false）。
9. 既有断言更新：`src/SelfTest.cs:719–738`（原文断言「默认全开 + Meta 关闭后铭牌消失」，改为「默认 = 现代基线」并保留 Meta 开关的对照用例：显式置 true 时 `CardMeta.Header == "// 01 / "`）、`src/SelfTest.cs:1240–1245`、`src/SelfTest.cs:1251–1253`、`src/SelfTest.cs:1284` 需按新默认改。

### 9.4 设置页文案（实现时照抄，避免歧义）

- 切包后状态行：「已套用外观包「现代」，点“保存并应用”生效」。
- 手改字段后身份回落：「已改为自定义外观；再次选择外观包会覆盖这些调整」。
- 重启重置提示（仅日志 + 设置页打开时状态行）：「外观包「现代」在启动时重置了 N 个字段」。
- 导入失败：「外观包格式版本 2 高于本程序支持的 1，请升级 MirrorpondHUD」。

## 10. 验收与缺口

### 10.1 验收清单（对照 docs/Prompt.md I.2）

| 项 | 结论 |
|---|---|
| EdgeBar / CornerStyle / Scrollbar / Bracket 有归属 | ✅ 卡片层（§3.2） |
| Font / Shadow / Radius / Texture 有归属 | ✅ 主题层 + 设置页层，同名不同实例（§3.5） |
| 调色板 / 几何 / 字号 / 行高 / 动效开关有归属 | ✅ §3.5 |
| 示例包可表达现代 | ✅ §8（每个值可追溯到 §6） |
| `endfield` 迁移 / 重置路径 | ✅ §7.1–§7.3（schema 7→8 + 快照重放） |
| 无三层重复 owner | ✅ R1–R4（自检第 4 项） |
| 包间无残留 | ✅ §5.1 I1 + 自检第 3 项 |
| 设计可评审 | ✅ 参数表逐项可核对 |

### 10.2 已知缺口（如实登记）

- **G1 文档索引未同步**：`docs/README.md` 需加本文件一行，但本任务写域只有本文档，未改（需 Lead 或后续任务补）。
- **G2 卡片无明暗变体**（§6.6）：现代包的“深色反色”只在设置页生效；卡片层 `cardsAlt` 仅预留，未解析未实现。
- **G3 未实现完整现代包**：本文只定数据与流程；.mpack 文件、解析器、快照、迁移均未写代码（I.2 明确“不做完整实现”）。
- **G4 字体依赖 C7.1**：卡片侧默认已切 `Noto Sans SC`（`src/Contracts/Core/Settings.cs:699`），设置页侧仍是 `Noto Sans SC`（`src/Core/SettingsAppearanceCatalog.cs:18`）；两侧统一与字体文件打包属 C7.1，本任务只定规则未改代码。
- **G5 未评审**：本设计需 Lead 评审后才能进入实现包。
- **G6 截图基线**：默认外观已从暖黑深色变为黑底白字 + 桌面取样毛玻璃，`--screenshot-*` 的既有基线图会变化，属预期。

## 11. 实现状态（2026-12-12）

本章如实记录 W2 落地情况，与上文规范冲突处以上文为准，本节只说明"实际做到了什么、没做什么、为什么"。

### 11.1 已实现

| 项 | 落地位置 | 说明 |
|---|---|---|
| 外观快照（§3 / §5） | `src/Core/AppearanceBaseline.cs` | `AppearancePack.StyleSnapshot` 由 `H ⊕ 主题层 ⊕ 卡片层` 生成；`AppearanceRuntime.TryApply` 与 `AppearanceStartup.Reapply` 走 `AppearanceBaseline.Apply`，整块替换 `Settings.Style`，只搬回 `CardAlign/FixedWidth/ShowValidityMark`（§3.4） |
| 卡片层（§3.2） | `src/Core/AppearanceBaseline.cs` 的 `CardAppearance` | 16 个字段（含 `Endfield` 七开关 + 页脚模板），默认值 = 现代基线 |
| 设置页层（§3.3 / §6.4） | `src/Core/SettingsPagePacks.cs` + `AppearancePack.SettingsPage` | 四份设置页包（几何 / 35 键调色板 / 纹理 / recipe）；`SettingsAppearanceCatalog.Load` 改为从 `AppearanceCatalog.Load` 派生，设置页外观与卡片外观共用同一套 id |
| 内置四包 + 默认 modern（§6） | `src/Core/AppearanceCatalog.cs` | `modern`（默认）/ `endfield` / `arknights` / `wuling`；三套旧包保留可切 |
| 迁移 v7 → v8（§7.2） | `src/Core/SettingsLoader.cs` | `MigrateV7ToV8` 只归一包 id（arknights / wuling 保留，endfield 族 / 空 / 未知 → modern）并写版本号；视觉字段交给启动重放，避免包值与字段默认两处漂移 |
| 启动重放（§5.4） | `src/Core/AppearanceStartup.cs` + `ConfigStore.Load` | `AppearanceId` 为空不重放；找不到包 `Log.Warn` 后按自定义处理；重放有改动时写 `Log.Info`（最多列 8 个字段名）并把 `migrated` 置真以落盘 |
| 截图路径重放（§5.4） | `src/Ui/Screenshots.cs` | `--screenshot-*` 先 `ConfigStore.Load` → `AppearanceStartup.Reapply` 再 `SettingsAppearanceRuntime.Apply`，保证截图等于重启后的外观 |
| Reset 语义（§9.2） | `AppearanceThemeSection.ResetThemeClick` | 有包身份 → 恢复该包快照；无身份 → 回宿主基线 |
| 自检（§9.3 第 2/3/4/5/6/7/8/9 项） | `src/SelfTest.cs` | 快照幂等、切包无残留、owner 唯一、modern 快照 == 字段默认、v7→v8 迁移、启动重放、七开关逐项、旧断言更新 |

主题层数据源按 Lead 定：新增 `docs/themes/modern.mptheme`（嵌入资源，`LogicalName = themes/modern.mptheme`），卡片层与设置页层在 C# 常量里，三层没有第二份颜色表可比对漂移。

### 11.2 与规范的偏差

1. **新增了 `docs/themes/modern.mptheme`**：§7.1 原文写"不新增"，但 W2 定稿改为"主题层用 .mptheme 单一数据源"，否则现代配色要在 C# 里再抄一遍。副作用是"现代"会出现在主题下拉里——它是合法主题，行为与其它内置主题一致。
2. **§9.3 第 1 项"包解析"未按原文执行**：没有 `.mpack` 解析器，改为断言"四包可由 C# 快照构建、modern 快照 == 字段默认、owner 无重复"；schema 2 拒绝 / 坏值带 JSON 路径这两条属 .mpack 解析器能力，本轮不适用。
3. **`EndfieldStyleSettings` 类字段默认仍是七项全 true**：该文件不在 W2 写域内，未改；现代包的效果由快照显式写七开关保证，`new Settings()` 的 `Style.Endfield` 已在`Settings.cs` 的对象初始化器里改成现代值，因此外部观察不到差异。

### 11.3 未实现

- **`.mpack` 文件格式、解析器、导入导出**（§4 / §9.1）：四份包是 C# 内置快照，不是可交换文件；`schema` 版本校验、错误路径、`cardsAlt` 的解析入口都不存在。
- **`cardsAlt`**（§6.6 / G2）：卡片层没有明暗变体，现代包的深色反色只在设置页生效。
- **`docs/README.md` 索引**：写域外，未改（G1 仍在）。

### 11.4 验证（2026-12-12 实测）

- `dotnet build -c Release`：0 警告 0 错误（9 个卡片 manifest version=2.51.1 生成 OK）。
- `bin/Release/MirrorpondHUD.exe --selftest --isolated`：退出码 **0**，日志末行"失败项: 0"；外观相关段落为"外观令牌: OK / 内置主题: OK / 主题文件: OK / 主题文件校验: OK"，并实测到迁移日志"Schema v7→v8：外观包 id「endfield」→ 内置包"与启动重放日志"外观包「现代」在启动时重置了 30 个字段"。
- 截图：`bin/Release/screenshots/j2-pack/`，其中 `cards.png`（现代黑卡、白字、Apple 圆角、网格底纹、无边缘条、无铭牌编号）、`settings.png` + `settings-tab*.png`（现代设置页几何与暗色调色板、导航灰色选中）、`widgets*.png`（媒体 / Markdown 控件）。
- 首跑曾因三处旧断言失败（默认令牌仍是旧蓝、modern 设置页 Dark/Light 写反、浮层正文被隐式 TextBlock 样式染成设置窗前景）：按"改断言与默认值、不放宽检查"的原则修正后全绿；第三处同时修了 `CardOverlayControls` 的本地前景落地（见 11.5）。

### 11.5 顺带修掉的真实缺陷：浮层正文本地前景

`CardModal` / `CardPopover` 原先把前景写在面板的继承属性（`TextElement.SetForeground`）上。WPF 里隐式 `TextBlock` 样式的 Setter 优先级高于继承值，而 `Theme.xaml` 的隐式样式把正文染成设置窗调色板的 `TextPrimary`：旧默认（深色卡片）下恰好同色看不出来，现代白卡时期曾变成白底浅字；现在卡片改为黑底后，仍需要本地前景保证浮层取到卡片前景而不是设置窗前景。现由 `CardOverlayControls.cs` 末尾的 `OverlayText.ApplyForeground` 在 `ApplyStyle` / 打开时给"没有本地值"的 `TextBlock`/`AccessText` 落本地前景，按钮标签等显式配色不受影响；自检的对比度检查（≥3.0）因此恢复有效而不是被放宽。

## 附录 A：现有代码 → 三层映射（实现时对照）

| 现有符号 | 位置 | 归到 |
|---|---|---|
| `ThemeDocument.ApplyTo` | `src/Core/ThemeFile.cs:157` | 主题层写入器（保持增量语义，供 .mptheme 导入） —— **包**不用它，包用 `AppearanceBaseline.Build` 的快照 |
| `AppearancePack.ThemeId / Chrome` | `src/Core/AppearanceCatalog.cs:24,32` | 拆成 `Document/ThemeId` + `Cards` |
| `AppearanceRuntime.TryApply` | `src/Core/AppearanceCatalog.cs:176` | 改为快照重置入口 |
| `EndfieldStyleSettings` | `src/Contracts/Core/EndfieldStyleSettings.cs` | `cards.endfield`（7 个结构开关 + 页脚模板；消费点见 §1.3） |
| `SettingsAppearancePack` | `src/Core/SettingsAppearanceCatalog.cs:13` | 设置页层（字段全部保留，值来自 .mpack） |
| `SettingsAppearanceRuntime.Apply` | `src/Ui/SettingsAppearanceRuntime.cs:81` | 设置页层渲染器（不改结构，只换数据来源） |
| `SettingsTheme.Palette` | `src/Ui/SettingsTheme.cs:15` | 设置页层基线（改为现代） |
| `Settings.NormalizeCornerStyle` / `EdgeBar*` | `src/Contracts/Core/Settings.cs:75` | 卡片层字段（归卡片包） |
| `CardShapeGeometry.Build` 调用点 | `src/Ui/CardFrame.cs:158` | 切包第 9 步必须重算 |
| `CliScrollBars.Mode` / `EndfieldVisuals` 括号分支 | `src/Ui/OverlaySurface.cs:853`、`src/UiKit/EndfieldVisuals.cs:32` | 卡片层 `scrollbarStyle/bracketStyle` 的消费点 |

## 附录 B：术语

| 术语 | 含义 |
|---|---|
| 外观包 / pack | 一份 `.mpack`，含三层数据，是用户在下拉里看到的“一套外观” |
| 主题层 | 包里的 `theme` 段，与 `.mptheme` 的 `appearance` 段同构 |
| 卡片层 | 包里的 `cards` 段，卡片结构与材质 |
| 设置页层 | 包里的 `settings` 段，等价于 `SettingsAppearancePack` |
| 宿主基线 `H` | 代码里 `new Settings()` / 设置页默认的字段值（迁移后 = 现代） |
| 快照重置 | 用 `H ⊕ 包` 重建全部视觉字段，而不是增量打补丁 |
| 自定义 | `Style.AppearanceId == ""`，外观不归任何包；改任一字段即进入 |
| recipe | 设置页部件的资源键（Style 键），包只能引用已存在的键 |
