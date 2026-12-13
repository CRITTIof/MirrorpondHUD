# 外观主题方案（研究 + 建议）

> 目标：让「换一套外观」变成**替换一个文件**，而不是在设置页里逐个调二十几个字段。
> 范围边界：**主题只管静态的外观（颜色、字体、圆角、内边距、面板尺寸）**，不包含毛玻璃 / 桌面亚克力 ——
> 那是材质与取图实现（DXGI 桌面复制 / GDI 读屏 / DWM 底板），有 GPU、截屏排除、帧率与 CPU 开销，
> 属于「能力」而不是「外观」。同一个主题在有亚克力与没亚克力时都应该成立。

## 1. 现状盘点：外观参数散在哪

| 位置 | 内容 | 问题 |
|---|---|---|
| `settings.json` → `Style` | 字体、字号、加粗、前景 / 背景色、不透明度、内边距、行高、对齐、描边、背景图、固定宽度、卡片对齐、图标倍率、毛玻璃 5 项 | 外观和材质混在一起；没法整体导出 / 分享 |
| `settings.json` → `Overlay` | `CornerRadius`、`Shadow` | 圆角是外观，却不在 `Style` 里 |
| `settings.json` → `Cli` | `MaxWidth / MaxHeight / EntryMaxHeight / MaxEntries` | 面板尺寸属于主题的一部分 |
| `src/Ui/Theme.xaml` | 设置页自己的色板（`Accent`、`WindowBg`、`CardBg`、`BorderSoft`、`TextPrimary`、`TextSecondary`、`Danger`） | 与卡片外观无关，但换肤时容易漏掉 |
| `CliUi.cs` | 内部小面板底 `0.045`、描边 `0.10`、滑块拇指 `0.18 / 0.40`、状态行 `0.5`、危险色 `#E57B6E` | **硬编码**：换配色后仍然按旧前景色推导 |
| `CardTextBox.cs` | 输入框底 `0.07`、描边 `0.24`、选区 `0.35` | 同上 |
| `ChatCard.cs` / `CommandCard.cs` | 问题行 `0.72`、回答 `0.95` | 同上 |

结论：**颜色是「一个前景色 + 一堆写死的透明度」**。只换 `Foreground` / `Background` 两个值，其余灰阶会自动跟着走
（2.4.5 已经把所有派生灰阶收进了 `CardPalette`），但想让滑块、危险色、强调色各不相同就不行了。这是主题化要补的第一块。

## 2. 候选方案对比

| 方案 | 用户可读 / 可改 | 分享一个文件 | 需要重新编译 | 支持图片 / 字体 | 安全 | 实现成本 |
|---|---|---|---|---|---|---|
| A. 每个主题一个 XAML 资源字典 | 中（要懂 XAML） | 是（`.xaml`） | **是**（`pack://` 资源要编进去） | 是 | 低 | 高 |
| B. **单文件 JSON（推荐）** | 高 | 是（`.mptheme`） | 否 | 只有颜色 / 数值（图片另挂） | 高（只解析数据） | 低 |
| C. ZIP 包（`theme.json` + 资源） | 高 | 是（`.zip`） | 否 | 是（背景图 / 字体） | 中（要防路径穿越） | 中 |
| D. CSS 式变量 / 样式表 | 高 | 是 | 否 | 是 | 中（要写解析器） | 很高 |
| E. 只做「导出 / 导入 settings.json」 | 高 | 是（整个配置文件） | 否 | 是 | 高 | 极低 |

**推荐 B，并在第二步升级到 C 的目录结构**：

- B 是纯数据，解析失败可以整体回滚，不会把 WPF 资源字典注入进进程；
- `.mptheme` 就是 JSON，记事本可改、diff 友好、能贴进 issue 分享；
- C 只是在 B 的基础上把 `assets/`（背景图、字体）放进同名文件夹，主题文件里用相对路径引用；
- E 不能选：`settings.json` 里混着卡片内容、热键、API Key（DPAPI 密文）、位置、毛玻璃参数 —— 分享出去既泄露又误伤。
- A 不能选：XAML 主题必须编进程序集才能被 `pack://` 解析，等于每加一套主题就要发一次版本。

## 3. 主题文件格式草案（`.mptheme`，内容就是 JSON）

```json
{
  "schema": 1,
  "name": "午夜霓虹",
  "author": "MirrorpondHUD",
  "description": "深蓝底 + 冷白字，滑块更淡，适合深色壁纸",
  "appearance": {
    "colors": {
      "foreground": "#FFFFFF",
      "background": "#0D1117",
      "backgroundOpacity": 0.86,
      "accent": "#4C8DFF",
      "danger": "#E57B6E",
      "success": "#3FA34D",
      "warning": "#D9A400",
      "muted": 0.45,
      "border": 0.12,
      "panel": 0.045,
      "scrollbar": 0.18,
      "scrollbarHot": 0.40
    },
    "typography": {
      "fontFamily": "Microsoft YaHei UI",
      "monoFont": "Cascadia Mono, Consolas, Microsoft YaHei UI",
      "fontSize": 15,
      "bold": false,
      "iconScale": 1.15,
      "lineHeight": 0,
      "textAlign": "Left"
    },
    "shape": {
      "cornerRadius": 10,
      "padding": 14,
      "shadow": false,
      "progressShape": "Auto",
      "ringShape": "Auto"
    },
    "outline": {
      "enabled": false,
      "color": "#000000",
      "thickness": 1.2
    },
    "cliPanel": {
      "maxWidth": 460,
      "maxHeight": 420,
      "entryMaxHeight": 140,
      "maxEntries": 12
    },
    "industrial": {
      "monoReadouts": true,
      "decoration": "Grid"
    },
    "motion": {
      "profile": "Industrial",
      "textEffect": "Particle",
      "textParticleSize": 2.2,
      "textParticleCount": 900,
      "textParticleSpeed": 1.0,
      "textParticleNearest": true,
      "textParticleGeometry": false,
      "effect": "Scanline",
      "loop": true,
      "durationMs": 2600,
      "amplitude": 0.10,
      "speed": 1.0
    }
  }
}
```

### 字段映射（导入时写到哪）

| 主题字段 | 写入 | 备注 |
|---|---|---|
| `colors.foreground` / `background` / `backgroundOpacity` | `Style.Foreground` / `Background` / `BackgroundOpacity` | 现有字段 |
| `colors.accent` / `danger` | **新增** `Style.Accent` / `Style.Danger` | 现在 `#2F6FEB` 只在设置页、`#E57B6E` 硬编码在状态行 |
| `colors.success` / `warning` | `Style.Success` / `Style.Warning` | 2.30.0 新增；空 / 不写 = 旧派生值（成功=强调色，警告=前景 0.9） |
| `colors.muted` / `border` / `panel` / `scrollbar` / `scrollbarHot` | **新增** `Style.Muted` / `Border` / `Panel` / `Scrollbar` / `ScrollbarHot` | 把 `CliUi.cs`、`CardTextBox.cs`、`ChatCard.cs` 里的 0.45 / 0.10 / 0.045 / 0.18 / 0.40 变成可配；不填则按默认透明度推导 |
| `colors.progress` | **新增** `Style.Progress` | 2.49.10 补入主题 schema（此前导出/导入会丢掉进度条颜色）；空 / 不写 = 跟随 `accent` |
| `typography.fontFamily` / `fontSize` / `bold` / `iconScale` / `lineHeight` / `textAlign` | `Style.*` | 现有字段；`iconScale` 的语义在 2.4.5 改为「1.0 = 图标与文字等高」；2.33.0 起 `textAlign` 还接受 `Card`（跟随卡片对齐方式），2.49.10 起补上 `Justify`（两端对齐） |
| `typography.monoFont` | **新增** `Style.MonoFont` | 现在是 `CliPanelView` 里的常量 |
| `shape.cornerRadius` / `shadow` | `Overlay.CornerRadius` / `Overlay.Shadow` | 现有字段，属于外观 |
| `shape.padding` | `Style.Padding` | 现有字段 |
| `shape.progressShape` | `Style.ProgressShape` | 可选；`Auto` / `Square` / `Round` / `Segmented`，大小写不敏感。缺省不覆盖；`Auto` = 沿用原行为（跟随终末地分段进度令牌） |
| `shape.ringShape` | `Style.RingShape` | 可选；取值同上。缺省不覆盖；`Auto` = 沿用原行为（Round 线帽） |
| `outline.*` | `Style.TextOutline` / `OutlineColor` / `OutlineThickness` | 现有字段 |
| `cliPanel.*` | `Cli.*` | 2.4.5 新增的四个字段 |
| `appearance.industrial.monoReadouts` | `Style.MonoReadouts` | 2.30.0；读数数字串用 `monoFont`，默认 false |
| `appearance.industrial.decoration` | `Style.Decoration` | 2.30.0；`None` / `Grid` / `Scanline` / `Hatch` / `Halftone` / `Contour` / `Wuling`（宣纸纤维 + 淡墨短笔触）/ `WulingBrick`（4×4 单角内凹圆角砖纹，别名 `brick`），默认 `None` |
| `appearance.industrial.decorationDensity` | `Style.DecorationDensity` | 2.32.0；0–2，0.5 = 原间距；非等高线纹样 |
| `appearance.industrial.contourLevels` | `Style.ContourLevels` | 2.32.0；3–48，默认 12 |
| `appearance.industrial.contourEvening` | `Style.ContourEvening` | 2.32.0；0–1，默认 0.72 |
| `appearance.industrial.contourRelief` | `Style.ContourRelief` | 2.32.0；0.2–4.0，默认 1.0 |
| `appearance.industrial.contourSmooth` | `Style.ContourSmooth` | 2.32.0；0–6，默认 2 |
| `appearance.industrial.contourMinLoopArea` | `Style.ContourMinLoopArea` | 2.32.0；0–5000，默认 26 |
| `appearance.motion.profile` | `Style.MotionProfile` | 2.31.0；`Current` / `Cut` / `Industrial` / `Off`，默认 `Current` |
| `appearance.motion.textEffect` | `Style.TextEffect` | 2.42.0；`None` / `Particle`，仅信息与文本卡；默认 `None` |
| `appearance.motion.textParticleSize` | `Style.TextParticleSize` | 2.43.0；0.8–4.0，默认 2.2 |
| `appearance.motion.textParticleCount` | `Style.TextParticleCount` | 2.43.0；200–3000，默认 900 |
| `appearance.motion.textParticleSpeed` | `Style.TextParticleSpeed` | 2.43.0；0.2–4.0，默认 1.0 |
| `appearance.motion.textParticleNearest` | `Style.TextParticleNearest` | 2.43.0；默认 true |
| `appearance.motion.textParticleGeometry` | `Style.TextParticleGeometry` | 2.43.0；默认 false |
| `appearance.motion.loop` | `Style.LoopMotion` | 2.31.0；旧布尔兼容字段，由 `effect` 派生 |
| `appearance.motion.effect` | `Style.LoopEffect` | 2.31.0；`None` / `Breath` / `Scanline` / `Pulse` |
| `appearance.motion.durationMs` | `Style.LoopDurationMs` | 2.31.0；600–20000，默认 2600 |
| `appearance.motion.amplitude` | `Style.LoopAmplitude` | 2.31.0；0.02–0.8，默认 0.10 |
| `appearance.motion.speed` | `Style.ContourSpeed` | 2.32.0；仅 Contour 原地形变，0.1–4.0，默认 1.0 |

**故意不放进主题**：`Acrylic` / `GlassMode` / `GlassSource` / `BlurRadius` / `BlurFps`、卡片列表与内容、位置与显示器、
热键、`Behavior`（刷新率 / 启动动画）、`Data`、API Key。理由见开头：这些是能力与布署参数，不是外观；混进来会让
「套用主题」意外改掉性能与取图行为。2.24.0（Schema 7 批次）起原来的 `AcrylicBlur` / `AcrylicFps` / `GlassBlur` /
`GlassFps` 两套模糊字段已合并为 `BlurRadius`（0–60，默认 18）/ `BlurFps`（2–30，默认 10），兼容实现与桌面取样共用；
`settings.json` 里形如 `"Acrylic": true, "GlassMode": "DesktopFeed", "BlurRadius": 18, "BlurFps": 10`。

## 4. 加载、生效与回滚

```
选择 .mptheme ──► 读取 + 解析 JSON ──► schema 校验（只认 1，更高版本直接拒绝）
                ──► 逐字段校验（`foreground` / `background` 严格 7 位 `#RRGGBB`，
                透明度必须用 `backgroundOpacity` 表达；`accent` / `danger` / `success` / `warning`
                与软色仍接受 `#RRGGBB` / `#AARRGGBB`；数值范围与 Settings.Normalize 一致）
                ──► Clone 当前 Settings → 只覆盖 appearance 映射到的字段 → Normalize()
                ──► 应用到所有卡片窗口（与「保存并应用」同一条路径）
                ──► 失败：不改任何内存 / 磁盘状态，弹一行原因
```

- **毛玻璃不参与主题校验**：`BlurRadius` / `BlurFps` 不属于 `.mptheme` 字段，由 `settings.json` 直接保存；
  `Settings.Normalize` 把它们分别夹紧到 0–60 / 2–30，主题导入只覆盖上表 appearance 映射到的字段，不会碰这两个值；
- **导入**：菜单「外观 → 导入主题…」，文件对话框限 `*.mptheme;*.json`；
- **导出**：把当前 `Style` / `Overlay.CornerRadius` / `Overlay.Shadow` / `Cli` 写成一个 `.mptheme`（颜色用当前值），
  这样「调好一套再另存为主题」是零学习成本的；
- **热重载**（开发便利）：`MIRRORPOND_THEME_WATCH=1` 时监视当前主题文件，改动后 300 ms 内重新套用；
- **不落盘主题内容**：`settings.json` 只记 `Style.ThemeName`（用于设置页显示「当前主题」），实际值已经被展开写入，
  这样主题文件被删掉也不影响运行。

## 5. 优先级与冲突

1. 导入主题 = 覆盖外观字段；**卡片内容、位置、热键、毛玻璃设置一律不动**；
2. 「恢复默认」= 套用内置 `default.mptheme`（与出厂设置一致）；
3. 用户在设置页里手改外观字段后，`Style.ThemeName` 置空（显示「自定义」），避免显示成某个主题却已经不一致；
4. 主题里缺字段 = 保留当前值（增量套用），全部缺 = 等价于不改。

## 6. 内置主题与外观包

`docs/themes/*.mptheme` 由 `MirrorpondHUD.csproj` 以 `EmbeddedResource` 编进宿主（逻辑名
`themes/<文件名>`），`ThemeCatalog` 按资源名自动发现，发布版不依赖 `docs` 目录。
当前内置主题共 8 份（`docs/themes/*.mptheme`，与 `ThemeCatalog` 的内嵌资源一一对应）：

| 文件 | 观感 | 说明 |
|---|---|---|
| `modern.mptheme` | 纯黑底 `#000000`（0.45）+ 白字 `#F5F5F7` + 桌面取样毛玻璃，Apple 连续曲率 22、Round 进度 / 圆环、网格底纹 0.35、阴影开；无信号色、无分段进度、无铭牌编号 | **默认外观包 `modern` 的卡片层**，新装用户的初始观感；改「现代」观感先改它，改完重新导出主题即更新 |
| `endfield.mptheme` | 暖黑 `#101110` 底 + 纸白 `#F5F5F0` 字 + 信号黄 `#FFFA00` 强调，圆角 7、无阴影，等高线纹理 + Contour 循环 | **当前外观导出的唯一「终末地」主题**，也是后续扩展的基线；改完设置后重新导出即可更新 |
| `arknights.mptheme` | 钢板黑 `#181818` 底（0.92）+ 灰白 `#F0F0F0` 字 + 信号青 `#18D1FF`、黄 `#FFB340`、红 `#C82A36`；直角、Hatch 斜纹、Cut 动效 | 罗德岛终端：`docs/design/ui-arknights-明日方舟界面.md` §3.4 / §9.2 令牌 + §3.5 铭牌不透明度；不用阴影 / 辉光 |
| `wuling.mptheme` | 暖墨 `#171513` 底 + 宣纸 `#EDE6D8` 字 + 息壤绿 `#9DBF7A`、朱砂 `#C96352`、铜金 `#D2A75A`；圆角 12、无投影、WulingBrick 砖纹 | 武陵区域风格：`docs/design/ui-endfield-wuling-终末地武陵界面.md` §5.2 暗色令牌（对比度校正值）；装饰用 `WulingBrick`（4×4 单角内凹砖纹，固定种子），Wuling 纸纹保留为可选值，不是第二套终末地 |
| `midnight.mptheme` | 深蓝黑底 + 冷白字，最接近旧默认 | 示例草案 |
| `paper.mptheme` | 浅米底 + 墨黑字，日间 / 浅色壁纸 | 示例草案 |
| `terminal-green.mptheme` | 近黑底 + 荧光绿字，复古终端 | 示例草案 |
| `cyberpunk.mptheme` | 近黑蓝 `#111221`（0.92）+ `#F2F4F7` 字 + 信号黄 `#FCEE0A`、危险红 `#FF3B25`、弹药绿 `#1CED83`；直角、分段进度、扫描线、硬切动效，等宽字体 `Cascadia Mono` | 赛博朋克风格草案：只取风格规律，不含任何 CDPR 素材 |

- 本轮**删除**了 `endfield-ink.mptheme`、`endfield-paper.mptheme` 与对应外观包「终末地 · 墨 / 纸」。
  「终末地」仍是唯一终末地卡片主题；方舟 / 武陵是**不同的视觉语言**，不是终末地的换色版。
- **卡片外观包**（`AppearanceCatalog`）：内置 4 个——`modern`「现代」（**默认**，内置包首位：黑卡白字、桌面取样毛玻璃、
  Apple 连续曲率，不带铭牌编号）、`endfield`「终末地」（chrome 全开：铭牌编号 + 分段进度 + 边缘条）、
  `arknights`「明日方舟 · 罗德岛」（切角 + 选中条 + 编号页脚；按钮 / 分段进度 / 角括号 / 阴影关）、
  `wuling`「武陵」（切角 + 选中条 + 按钮 + 分段进度 + 编号页脚 + 角括号；阴影关，文档要求不要投影）。
  `StyleSettings.AppearanceId` 默认 `modern`（`AppearanceCatalog.DefaultId = ModernId`）；旧配置里的
  `endfield-ink` / `endfield-paper` 由 `AppearanceCatalog.NormalizeId` 归一为 `modern`（v7→v8 迁移目标同样是它），
  归一不到时设置页按「自定义」显示，空串仍表示用户主动选的「自定义」。
- **设置页外观包**（`SettingsAppearanceCatalog`，与卡片外观分开）：
  `endfield`（22px 圆角 / 信号黄基线 / marker `//` / 无纹理）、
  `arknights`（4px 硬边 / 210px 窄导航 / 信号青强调 `#0098DC` 暗、`#0077B6` 浅，`AccentText #0B0B0C` / `#FFFFFF`；marker `◢` / Hatch 纹理）、
  `wuling`（4px 硬边纸片 / 暖墨 `#141210` / 宣纸 `#E9E6DE` / 息壤绿强调 `#9DBF7A` 暗、`#4F6B3E` 浅，
  `AccentText` 墨色 `#141210` / 纸白 `#F7F3EA`；marker `丨` / WulingBrick 砖纹（`Wuling` 纸纹保留为可选值）；明暗两套 33 键 palette 齐全）。
  选中态统一由 `Accent`（选中填充 / 行内左侧指示条 / 主按钮底色）+ `AccentText`（选中文字）驱动，不写白色或系统高亮；
  指示条与默认导航一致：距行首 14px、`Margin="14,3,18,3"`，条宽 arknights 4px / endfield、wuling 3px；
  换 `ItemContainerStyle` 后 `SettingsMotion.ResetNavCache` 会清掉旧的模板部件缓存并重放选中态，避免底块 / 指示条指向已摘掉的旧 Border。
  设置页外观只改设置窗自身的调色板、圆角、导航 / 按钮 recipe 与背景纹理，不影响卡片主题。
- **外观包包含设置页外观**：`AppearancePack.SettingsAppearanceId` 由 `AppearanceRuntime.TryApply` 写入
  `Behavior.SettingsAppearanceId`（空 = 不动）。在设置页选卡片外观包时，设置页外观会同步成同 id 的包；
  之后仍可单独改设置页外观，两者都记在 `settings.json`。
- `SettingsAppearancePack` 的 `SectionMarker` / `Texture` / `TextureDensity` 通过 `SettingsSectionMarker` /
  `SettingsTextureBrush` 资源下发：纹理用 `OverlaySurface.BuildDecorationBrush` 生成，颜色取 `BorderSoft` 再压到 15%（消费层还有 0.55 不透明度），
  `None` 用透明画刷；`TextureDensity` 语义与卡片 `DecorationDensity` 一致。
  两种武陵材质都固定种子、可复现：
  · `Wuling` 纸纹 —— 96px tile，随机 20–30 根短纤维/细点（位置/方向/长度/alpha 扰动，跨边界自动复制到对侧，平铺无缝）；
  · `WulingBrick` 砖纹 —— 4×4 格、单格 30px（密度 0.5 时 tile 120px）；普通方砖 + 最多一个角内凹的方砖
    （以该角为圆心、半径半格的四分之一圆缺口）；内凹角以「方块列/行 + 角位置」为格点，任意两个格点不得在 8 邻域相邻，
    冲突就换角、整块校验失败就换盐重采样；低 alpha 填充 + 约 1px 描边。
- 注意：边缘条 / 角处理 / 滚动条 / 角括号风格（`EdgeBar*` / `CornerStyle` / `ScrollbarStyle` /
  `BracketStyle`）与卡片内容一样**不在 `.mptheme` 里**，只存在于 `settings.json`，导出主题不会带上它们。

## 7. 分阶段落地

| 阶段 | 内容 | 规模 |
|---|---|---|
| 1（建议 2.4.6） | 新增 `Accent / Danger / Muted / Border / Panel / Scrollbar / ScrollbarHot / MonoFont` 字段；`CliUi.cs`、`CardTextBox.cs`、`CliPanelView` 改读这些字段；`.mptheme` 解析器 + 导入 / 导出两个按钮 | 约 300 行，无新依赖 |
| 2 | ZIP 包（`theme.json` + `assets/`，背景图 / 字体），相对路径 + 路径穿越校验 | 约 120 行 |
| 3 | 主题预览（套用前先在设置页里渲染一张缩略卡片）、主题目录扫描 | 约 150 行 |

> 落地进度：阶段 1 里的「令牌字段 / CLI 面板改读令牌 / 解析器 + 导出」已在 v2.9.0–v2.9.2 完成
> （`src/Ui/ThemeTokens.cs`、`src/Core/ThemeFile.cs`）；设置页的导入 / 导出入口与预览留到 P4（见
> `theme-rewrite-prerequisites-外观重写前置.md`）。

风险与对策：

- **字体不存在**：`FontFamily` 回退到 `Microsoft YaHei UI` / `Consolas`（现在 `CardPalette.ResolveFont` 已经这么做了）；
- **浅色主题的可读性**：状态行 / 副文字用 `muted` 透明度，浅色底上 0.45 会偏淡，导入后可以在设置页里再微调；
- **滑块在浅色底上太淡**：`scrollbar` 默认 0.18 是按深色底调的，浅色主题建议写 0.28 左右（示例 `paper.mptheme` 就是 0.30）；
- **主题文件损坏**：整体回滚，不动已保存设置。

## 8. 为什么不做成「亚克力主题包」

用户明确要求「不把已有亚克力毛玻璃当作主题」，这条在技术上也是对的：

- 毛玻璃是**取图 + 模糊**的实现选择（`System` 系统亚克力底板 / `DesktopFeed` 桌面取样（DXGI 或 GDI）/ `Compat` PrintWindow），2.4.4 实测 4 张卡在
  10 帧/秒下约占单核 6–8%；把它塞进主题文件，等于「换个配色顺手把 CPU 开销也换了」；
- 桌面亚克力还会把卡片**排除在截屏之外**（截图 / 录像里看不到卡片），这是隐私与录制行为，不该由外观文件决定；
- 同一套配色在「无背景 / 纯色 / 毛玻璃 / 背景图」四种材质下都应该成立，所以主题只描述颜色与几何，材质单独在设置里选。


### 系统图标与动效页边界（2026-11-28）

任务栏和托盘图标按 Windows 系统外壳主题选择：`SystemUsesLightTheme` 非零为黑色 Logo，零为白色 Logo。与应用主题 `AppsUseLightTheme`、设置窗口明暗及卡片主题相互独立；系统设置/主题消息触发刷新。读取失败记录原因并回退浅色系统图标。
动效设置从外观页移到独立侧栏页。主题文档的现有 motion 字段不变，套用主题仍回填动效分区。数据数值过渡是 Behavior 偏好，未新增 `.mptheme` 字段，不清除主题身份；减少动效或动效 Off 时直接落到最终数据值。


### 应用内外弹窗

- 共用确认框和取色器外框统一为 8 DIP 圆角，按 WPF DPI 缩放；卡片内模态、浮层、提示和 Toast 使用同一半径，不随卡片角半径放大。
- 有可见宿主窗口时，弹窗读取 `StyleSettings` 的背景、前景、强调、危险、软色及字体令牌。设置窗在自身资源登记 `HudDialogStyleProvider`（`Func<StyleSettings>`）；确认框、取色器及扫码登录在打开时现取设置页令牌，优先于调用方缓存的卡片样式，避免明暗切换后沿用旧颜色。普通卡片窗口继续使用传入样式。
- 无宿主或宿主不可见时固定使用白底黑字、黑色主按钮和白色按钮文字，不读取应用主题；危险确认也保持黑色主按钮，依靠标题、正文和按钮文案表达操作语义。
- 弹窗表面固定不透明；半透明软色先合成到表面，主按钮按颜色对比度选择黑字或白字。公开方法签名和插件版本要求保持不变。

### Markdown 与动效预览（2026-11-29）

AI 文档从卡片 `StyleSettings` 和 `ThemeResolver` 派生正文、标题、代码、表格、引用及链接外观。`MarkdownView.ApplyStyle` 就地更新文档属性和令牌绑定，不重建文本，保留选区；不加载 HTML 或远程图片。动效页不再提供即时演示卡（C18 已删除，参数改动仍实时作用于卡片）；卡片重播遵循减少动效及 Off，隐藏和卸载停止。没有新增主题文件字段或 Schema。

### Markdown 独立排版（2026-11-29）

外观页的「Markdown」分区使用现有设置分区、`CardSettingsForm`、`CardSelect` 和 `AppearanceNumberRow`。选择正文、一级至六级标题或代码后，分别编辑字体、字号、加粗和行高。切换类别前提交上一类的数字输入；换主题只更新文档属性，保留文字选区。该设置不改变命令行的原始文本输出。

设置保存为 `Style.Markdown`：`Body`、`Heading1`–`Heading6`、`Code`，每项含公开字段 `FontFamily`、`FontSize`、`Bold`、`LineHeight`。默认字号依次为 14、24、22、20、18、16、15、14；标题默认加粗。字号范围 6–96，行高范围 0–160，行高 0 表示字号的 1.5 倍。空字体表示正文跟随全局字体、标题跟随正文、代码跟随主题等宽字体。列表、引用和表格文本继承正文；代码设置同时用于行内代码的字体、字号和字重，行内代码的行高仍属于所在段落。

主题文件 `appearance.typography.markdown` 支持 `body`、`heading1`–`heading6`、`code` 子对象，各含可选 `fontFamily`、`fontSize`、`bold`、`lineHeight`。导出完整写入这些字段，导入仅覆盖出现过的类别与字段；非法类型或范围返回带路径的错误。保持主题 Schema 1，缺失整个 Markdown 对象时沿用当前排版。
