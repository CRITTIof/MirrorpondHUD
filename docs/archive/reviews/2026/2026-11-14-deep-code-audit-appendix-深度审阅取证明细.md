# 附录 A · 取证明细（MirrorpondHUD v2.49.9 深度审阅，2026-11-14）

> 本文件是 `2026-11-14-deep-code-audit.md` 的取证明细，按切片原样装订，未做删改。
> 每个条目含：维度 / 级别 / 位置 / 触发 / 后果 / 代码证据 / 建议。
> **注意**：正文已按交叉复核结果改判了 4 条（W2-05 升 P1、W2-09 降 P3/D4、W5-03 降 P3、W4-05 降 P3）并补录 W5-15；分册里的级别是**取证时的原判**，以正文为准。


---

## A.1 分册：wheel-audit

### W1 重复造轮子与死代码横切扫描（MirrorpondHUD v2.49.9）

- 审阅者：wheel-audit
- 口径：`.tmp/audit/SCOPE.md`（D1 ≥2 处独立实现；D4 无用代码，UiKit 预留公共 API 除外）
- 方法：先按任务卡 11 条线索 `grep` 定位候选，再精读候选；D4 用脚本做全仓词频交叉（详见 §覆盖说明）
- 只读：未修改任何 `src/`、`docs/`、`tests/`、`tools/` 文件

---

## D1 重复造轮子

### W1-01 颜色 alpha 合成与画刷缓存各写一套，且缓存键一为字符串一为整数
- 维度：D1（附带 D6）
- 级别：P2
- 位置：`src/UiKit/CliUi.cs:26`、`src/Contracts/Ui/ThemeTokens.cs:77`、`src/UiKit/CardButton.cs:361`、`src/Ui/OverlaySurface.cs:1390`
- 触发：任何一次换肤 / 每次渲染取画刷
- 后果：`WithAlpha` 同一语义有 3 份逐字相同的实现，改取整规则（四舍五入 vs 截断）要改三处，漏一处就出现「同一个令牌在按钮上和在文字上差 1 级 alpha」。画刷缓存也是两套：`CardPalette.Brush` 用打包成 `uint` 的键，`OverlaySurface.GetBrush` 每次调用都拼 `$"{hex}|{opacity:0.00}"` 字符串当键——后者在渲染路径上每帧产生字符串分配，且两个缓存互不命中，同一颜色可能同时存在两个冻结画刷实例。
- 证据：```csharp
  // src/UiKit/CliUi.cs:26
  public static Color WithAlpha(Color color, double alpha)
  {
      byte a = (byte)Math.Round(Math.Max(0.0, Math.Min(1.0, alpha)) * 255.0);
      return Color.FromArgb(a, color.R, color.G, color.B);
  }
  // src/UiKit/CardButton.cs:361  同一函数第三次出现
  static Color WithAlpha(Color color, double alpha) { /* 逐字相同 */ }

  // src/Ui/OverlaySurface.cs:1392  字符串键缓存
  string key = $"{(hex ?? "#000000")}|{opacity:0.00}";
  if (BrushCache.TryGetValue(key, out var cached)) return cached;
  ```
- 建议：`WithAlpha` 统一指向 `CardPalette.WithAlpha`（或提到 Contracts 的 `ColorCode`）；`OverlaySurface.GetBrush` 改调 `CardPalette.Brush(hex, opacity)`，删掉自己的字典。

### W1-02 主卡片文字用裸 `FontFamily` 解析，绕过唯一入口 `HudFont.Resolve`，内嵌思源黑体因此拿不到
- 维度：D1（附带 D5）
- 级别：P2
- 位置：`src/Ui/OverlaySurface.cs:790`、`src/UiKit/HudFont.cs:31`、对照 `src/Plugins/Account/AccountCard.cs:1521`、`src/Plugins/Lyrics/LyricsCard.cs:527`
- 触发：启动后渲染任意文字卡片（默认设置 `Style.FontFamily = "Noto Sans SC"`，见 `src/Contracts/Core/Settings.cs:58`）
- 后果：`HudFont` 的类注释明确写了「不能像系统字体那样直接 `new FontFamily("Noto Sans SC")`，必须带 pack URI 才会加载嵌入副本」。宿主主渲染层正是直接 `new FontFamily(style.FontFamily)`，于是拿到的是一个系统字体族名，解析不到 `src/Ui/Theme.xaml:53` 声明的嵌入式 `pack://application:,,,/assets/fonts/#Noto Sans SC`，回落系统黑体；而插件侧（Account / Lyrics）走 `HudFont.Resolve`，用的是嵌入字体。同一张叠层里，宿主画的正文与插件画的正文可能不是同一个字体。另外 `string.IsNullOrWhiteSpace` 分支写的 `"Microsoft YaHei UI"` 永远走不到（`Settings.Normalize` 已保证非空），是死分支。
- 证据：```csharp
  // src/Ui/OverlaySurface.cs:790
  _canvas.FontFamily = new FontFamily(string.IsNullOrWhiteSpace(style.FontFamily)
      ? "Microsoft YaHei UI"
      : style.FontFamily);

  // src/UiKit/HudFont.cs:36  唯一正确的解析方式
  if (string.Equals(trimmed, DefaultName, StringComparison.OrdinalIgnoreCase) ...)
      return Embedded;   // Embedded = pack://application:,,,/assets/fonts/#Noto Sans SC
  ```
- 建议：改成 `_canvas.FontFamily = HudFont.Resolve(style.FontFamily);`，删掉死分支。
- 复核点：需要确认 WPF 是否可能把系统字体集合里的同名族解析到已加载的 pack URI 字体；按 `HudFont` 自身注释与 WPF 行为应为否。若复核认为「回退后仍可读、只是观感差异」，可降为 P2 下限而不升 P1。

### W1-03 颜色令牌合法性校验两家：契约 `ColorCode` 与手写 `IsHexColor`，另有 `ColorConverter` 做放宽校验
- 维度：D1（附带 D2）
- 级别：P3
- 位置：`src/Contracts/Core/ColorCode.cs:15`、`src/Contracts/Core/Settings.cs:597`、`src/Ui/SettingsTheme.cs:100`、`src/Ui/SettingsTheme.cs:86`
- 触发：主题文件 / 设置页外观包写入颜色值
- 后果：`ColorCode.TryParse` 自称「颜色字符串的唯一解析入口」，但 `Settings.IsHexColor` 另写了一份逐字符十六进制校验（语义确实不同：只认 7 位，用于 foreground/background，是设计意图）。真正的问题在 `SettingsTheme.TryColor`：它对**同一个输入域**（外观包覆盖色）用 WPF `ColorConverter.ConvertFromString` 校验，该函数接受颜色名（`Red`）、3 位短写（`#F00`）、8 位等——与 `docs/theme-system.md`「只允许 `#RRGGBB` / `#AARRGGBB`」以及 `ThemeFile.cs:957` 用 `IsColorToken` 的校验结论相反。结果是同一份外观包在「设置窗应用」时被接受、在「主题文件导出/校验」时被判非法，用户只看到一条 Warn。
- 证据：```csharp
  // src/Ui/SettingsTheme.cs:100
  static bool TryColor(string text, out Color color)
  {
      try { color = (Color)ColorConverter.ConvertFromString(text.Trim()); return true; }
      catch (Exception) { return false; }
  }
  // src/Contracts/Core/ColorCode.cs:23  契约口径：只认 7 / 9 位
  if (text.Length != 7 && text.Length != 9) return false;
  ```
- 建议：`SettingsTheme.TryColor` 改为 `ColorCode.TryParse` + `Color.FromArgb`；`Settings.IsHexColor` 可以保留但改为「`ColorCode.TryParse` 且长度为 7」的薄封装，避免两份十六进制扫描。

### W1-04 45° 切角几何两套：宿主 `CardShapeGeometry` 与 UiKit `CutCornerBorder`
- 维度：D1
- 级别：P3
- 位置：`src/Ui/CardFrame.cs:22`、`src/UiKit/CutCornerBorder.cs:123`
- 触发：任一启用「终末地切角」的外观（`Endfield.CutCorners = true`）
- 后果：同一视觉语义两套 `StreamGeometry` 生成器：宿主那套按 `clamp(短边 7%, 8, 28)` 算切角并支持「边缘条一侧保持直角」，UiKit 那套用固定 `CutSize`、只按四角之一切。于是卡片外框的切角大小是自适应的，而卡片头部徽标（`CardHeader.cs:48` 用 `CutCornerBorder`）的切角是固定 6 DIP，两者在同一张卡上不联动；设计稿调整切角比例要改两处，很容易只改一处。
- 证据：```csharp
  // src/Ui/CardFrame.cs:19
  public static double CutFor(Size size) =>
      Math.Max(8.0, Math.Min(28.0, Math.Min(size.Width, size.Height) * 0.07));

  // src/UiKit/CutCornerBorder.cs:129
  double cut = Math.Min(_cutSize, Math.Min(w, h) / 2);
  ```
- 建议：把 `CutFor` 与切角顶点计算提到一个共用工具（Contracts 放不下就放 UiKit，宿主反向引用 UiKit 是允许方向），`CutCornerBorder` 与 `CardFrame` 都调它。

### W1-05 `FormattedText` 工厂两套，DPI 来源与回退字体都不同
- 维度：D1（附带 D2 / D5）
- 级别：P2
- 位置：`src/UiKit/CardChartControls.cs:37`、`src/UiKit/CardDataControls.cs:1403`
- 触发：图表控件与数据控件每次 `MeasureOverride` / `OnRender`
- 后果：两个同签名同用途的 `FormattedText Text(...)`：图表版由调用方传 `pixelsPerDip`、`CultureInfo.CurrentCulture`、回退 `HudFont.Default`；数据控件版自己 `VisualTreeHelper.GetDpi`、`CultureInfo.CurrentCulture`、回退硬编码 `new FontFamily("Microsoft YaHei UI")`。同一窗口里两族控件的 DPI 与回退字体不一致；数据控件版还用 `catch { }` 吞掉取 DPI 的异常（违反 AGENTS §5「失败必须可见」，虽在 31 个基线额度内）。
- 证据：```csharp
  // src/UiKit/CardDataControls.cs:1406
  double pixelsPerDip = 1.0;
  try { pixelsPerDip = VisualTreeHelper.GetDpi(owner).PixelsPerDip; } catch { }
  return new FormattedText(text ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
      new Typeface(family ?? new FontFamily("Microsoft YaHei UI"), ...), ...);

  // src/UiKit/CardChartControls.cs:37  同职责的另一份
  public static FormattedText Text(string text, FontFamily family, double size,
                                   Brush brush, double pixelsPerDip) => new FormattedText(...)
  ```
- 建议：留 `CardDataControls.Text` 一份（它自己取 DPI 更省调用方样板），把回退字体改成 `HudFont.Default`，图表侧改调它；`catch { }` 改成 `Log.Debug` 带原因。

### W1-06 外部进程执行栈两套：`AsyncProcess` 与 `CommandRunner`
- 维度：D1
- 级别：P2
- 位置：`src/Contracts/Core/AsyncProcess.cs:68`、`src/Plugins/Command/CommandRunner.cs:186`、`src/Plugins/Command/CommandRunner.cs:325`、`src/Plugins/Command/CommandRunner.cs:38`
- 触发：命令卡每次执行命令 / 每次采样 nvidia-smi、ffmpeg 探测
- 后果：`CommandRunner` 把 `AsyncProcess` 已经解决的四个坑全部重写了一遍：有界输出捕获、整体超时、`Kill(true)` 杀进程树、`UTF-8 严格 → OEM 代码页` 解码回退。两套还各用不同机制拿 OEM 代码页：`AsyncProcess` 直接用 Win32 `CP_OEMCP`（注释写明「避免依赖 CodePagesEncodingProvider」），`CommandRunner` 走 `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`。同一类编码 bug 以后要修两处；`AsyncProcess` 缺 `CancellationToken`，`CommandRunner` 才不得不自建一套。
- 证据：```csharp
  // src/Plugins/Command/CommandRunner.cs:222
  if (!process.WaitForExit(timeoutMs)) { result.TimedOut = true; process.Kill(true); ... }

  // src/Contracts/Core/AsyncProcess.cs:19  同语义已实现
  //  · 超时是「从 Start 之后算起的整体超时」，到点 Kill(true) 结束整棵进程树；
  ```
- 建议：给 `AsyncProcess.RunAsync` 加一个 `CancellationToken` 重载（或 `RunStreamingAsync`），`CommandRunner` 改为薄包装保留它的 `MaxCaptureBytes`/超时语义；OEM 解码只留 `AsyncProcess` 一处。

### W1-07 剪贴板：统一服务在宿主程序集里，插件用不到，于是插件裸调 `Clipboard`
- 维度：D1（结构性）
- 级别：P2
- 位置：`src/Ui/ClipboardService.cs:24`、`src/Ui/ClipboardService.cs:63`、`src/Ui/ClipboardService.cs:80`、`src/Plugins/Account/AccountCard.cs:396`
- 触发：账号卡「从剪贴板导入」
- 后果：`ClipboardService` 的类注释写明它存在的原因是「统一处理剪贴板被别的程序占用（重试 3 次 × 30ms），并给出失败原因而不是让调用方各写一套 try/catch」。但它落在 `src/Ui`（宿主 `MirrorpondHUD` 程序集），插件按程序集边界不能引用，于是唯一的真实消费者 `AccountCard` 只好裸调 `Clipboard.ContainsText()/GetText()` + 自己的 try/catch，**没有重试**：剪贴板被 Office/输入法瞬时占用时，账号卡直接报「读剪贴板失败」，而宿主侧同样的操作会自动重试成功。另外 `TrySetFiles` / `TryGetImage` 至今零调用。
- 证据：```csharp
  // src/Ui/ClipboardService.cs:21  统一服务自带重试
  const int Retries = 3;
  const int RetryDelayMs = 30;

  // src/Plugins/Account/AccountCard.cs:396  插件只能裸调，没有重试
  text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
  ```
- 建议：把 `ClipboardService` 移到 UiKit（控件层，插件可引用）或 Contracts（若不想让 Contracts 依赖 WPF 则选 UiKit）；`AccountCard` 改调 `ClipboardService.TryGetText`。

### W1-08 数值/时间格式化「唯一入口」`CardFormat` 被大量手写 `ToString` 绕过
- 维度：D1（附带 D2）
- 级别：P3
- 位置：`src/Contracts/Text/Variables.cs:126`、`src/Plugins/Data/DataGaugeView.cs:303`、`src/Ui/CardEditor.cs:331`、`src/Plugins/Media/MediaCardSettingsView.xaml.cs:189`；对照 `src/UiKit/CardFormat.cs:16`
- 触发：每 tick 刷新指标 / 每次打开编辑器
- 后果：`docs/guides/ui-control-catalog.md:148` 把 `CardFormat` 定为「数值/时间格式化唯一入口（不要各写 `ToString("0.##")`）」，但 `CardFormat` 之外仍有至少 8 处自行拼格式串，小数位与单位各不相同（`0.0` / `0.00` / `0` / `0.##`）。同一个「网络速度」在模板变量里是 `12.3 MB/s`，在数据仪表里是 `12%`（后者是百分比，属实现细节），但 `0` 与 `0.##` 的混用会让同一读数在两处显示不同位数。
- 证据：```csharp
  // src/Contracts/Text/Variables.cs:126
  if (bytesPerSecond < 1024 * 1024) return $"{(bytesPerSecond / 1024).ToString("0.0", ...)} KB/s";

  // src/Plugins/Data/DataGaugeView.cs:303
  cell.Value.Text = available ? value.ToString("0") + "%" : "—";
  ```
- 建议：`CardFormat` 补一个「带宽/百分比」专用重载，把这些散点收进去；至少把 `DataGaugeView`、`Variables` 两处主显示路径改用它。

### W1-09 `LogThrottle` 已有状态机，`GlassFeed` 仍手写时间戳节流
- 维度：D1
- 级别：P3
- 位置：`src/Ui/GlassFeed.cs:1097`、对照 `src/Contracts/Core/LogThrottle.cs:30`
- 触发：每次玻璃取样（默认 30fps 量级）
- 后果：`GlassFeed` 用 `static DateTime _lastReport` + `TotalSeconds < 5` 自己做节流，而 `LogThrottle` 提供了「首次立即记 + 持续期间按间隔补记 + 恢复记一条」的完整状态机。手写版没有「恢复」语义，也没有并发保护（`static` 字段在取图线程与 UI 线程都可能被读写，`DateTime` 写入非原子）。同文件其它失败路径（`_gdiFailure`、`_surfaceFailure`）都用的是 `LogThrottle`，只有这一处例外。
- 证据：```csharp
  // src/Ui/GlassFeed.cs:1097
  static DateTime _lastReport = DateTime.MinValue;
  static void LogSample(byte[] buffer, int w, int h)
  {
      if ((DateTime.UtcNow - _lastReport).TotalSeconds < 5) return;
      _lastReport = DateTime.UtcNow;
  ```
- 建议：换成 `static readonly LogThrottle _sampleLog = new("玻璃取样", 5000);` 并调 `_sampleLog.Failure/Notice`（按 LogThrottle 现有 API 选）。

---

## D4 无用代码

### W1-10 死代码自证的 `Keycaps.IsKeycap`，而两处调用点各自重写了同一区间判定
- 维度：D4（附带 D1）
- 级别：P3
- 位置：`src/Contracts/Core/Keycaps.cs:21`、`src/Ui/TextCanvas.cs:130`、`src/Ui/ParticleTextLayer.cs:516`
- 触发：每次排版文字 / 每次粒子采样
- 后果：`Keycaps.IsKeycap` 被标了 `[Obsolete("C-19：死代码 ...；后续版本移除。")]`，全仓零调用（词频 2 = 声明 + 一条注释提到它）。但同一判定在 `TextCanvas.IsKeycapChar` 与 `ParticleTextLayer` 里各写了一遍 `c >= Keycaps.First && c <= Keycaps.Last`。也就是说：契约里那份「唯一来源」被自己宣布死亡，判定逻辑散成两份，注释还专门解释了「手写数字曾经和实现差 4 个码位（T-16）」——同一种错误仍有机会重犯。
- 证据：```csharp
  // src/Contracts/Core/Keycaps.cs:21
  [Obsolete("C-19：死代码，且区间判定与 Icons 的结论矛盾；后续版本移除。")]
  public static bool IsKeycap(char c) => c >= First && c <= Last;

  // src/Ui/TextCanvas.cs:130
  static bool IsKeycapChar(char c) =>
      c >= Keycaps.First && c <= Keycaps.Last;
  ```
- 建议：删掉 `TextCanvas.IsKeycapChar` 与 `ParticleTextLayer` 的内联判定，改调 `Keycaps.IsKeycap`，同时去掉 `[Obsolete]`（它现在不是死代码，是唯一来源）。

### W1-11 `LucideIcons` 三个 `[Obsolete]` 成员唯一的消费者是它自己的自检，还要 `#pragma` 压警告
- 维度：D4
- 级别：P3
- 位置：`src/Contracts/Core/LucideIcons.cs:6910`、`src/Contracts/Core/LucideIcons.cs:6914`、`src/Contracts/Core/LucideIcons.cs:6923`、`src/UiKit/CardIconSelfTest.cs:8`
- 触发：`--selftest` 的图标域
- 后果：三个成员被注释为「生产代码零调用；保留只为兼容，后续版本移除」，实际唯一调用点是 `CardIconSelfTest.Run()`，且该文件必须在第 8 行 `#pragma warning disable CS0618`、第 67 行 restore 才能编译（仓库是 `TreatWarningsAsErrors`）。即：一组已被判定无用的公共 API，靠「一个为了测试它而存在的测试」+「压制警告」维持存活。这不是兼容性保留，是自指闭环。
- 证据：```csharp
  // src/Contracts/Core/LucideIcons.cs:6909
  [Obsolete("C-18：生产代码零调用；保留只为兼容，后续版本移除。")]
  public static IReadOnlyList<string> Names => AllNames;

  // src/UiKit/CardIconSelfTest.cs:8
  #pragma warning disable CS0618
  ```
- 建议：要么删掉这三个成员与对应自检断言（`Icons` 已是生产入口），要么去掉 `[Obsolete]` 并给 `Names` 找真实消费者（设置窗图标选择器）；不要保留「压着警告测一个已宣布要删的 API」这种状态。

### W1-12 默认强调色/危险色三份字面值，其中命名的常量零引用
- 维度：D4（附带 D1）
- 级别：P3
- 位置：`src/Contracts/Ui/ThemeTokens.cs:41`、`src/Contracts/Ui/ThemeTokens.cs:49`、`src/Contracts/Ui/ThemeTokens.cs:54`、`src/Contracts/Core/Settings.cs:133`
- 触发：每次配置归一化 / 每次主题解析
- 后果：`ThemeResolver.DefaultAccent = "#2F6FEB"`、`DefaultDanger = "#D14343"` 两个常量零引用（词频 1），而同样的默认值在 `ThemeResolver.Resolve` 里以 `Color.FromRgb(0x2F, 0x6F, 0xEB)` 再写一遍、在 `Settings.Normalize` 里以字符串字面量再写一遍。三处任一改动漏改，就会出现「设置里留空时的强调色」与「主题文件回落后的强调色」不是同一个蓝。
- 证据：```csharp
  // src/Contracts/Ui/ThemeTokens.cs:41  零引用
  public const string DefaultAccent = "#2F6FEB";
  public const string DefaultDanger = "#D14343";

  // src/Contracts/Ui/ThemeTokens.cs:49  同一值再来一遍
  Color accent = ParseColor(s.Accent, Color.FromRgb(0x2F, 0x6F, 0xEB));

  // src/Contracts/Core/Settings.cs:133
  Style.Accent = NormalizeColorToken(Style.Accent, "#2F6FEB");
  ```
- 建议：`Settings.Normalize` 与 `ThemeResolver.Resolve` 都改成引用 `ThemeResolver.DefaultAccent` / `DefaultDanger`（`Resolve` 侧由字符串转 Color 一次）。

### W1-13 死 XAML 资源键 `ChipButton`
- 维度：D4
- 级别：P3
- 位置：`src/Ui/Theme.xaml:271`
- 触发：—（永不被使用）
- 后果：`Style x:Key="ChipButton"` 在全仓（含 `docs/`、`tests/`）除定义行外零引用。它是一套「小胶囊按钮」样式，与 `UiKit.CardButton` 的语义重叠；留着会让后来者以为这是可用控件而去 `StaticResource ChipButton`，从而绕过主题令牌。
- 证据：```xml
  <!-- src/Ui/Theme.xaml:271 -->
  <Style x:Key="ChipButton" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
      <Setter Property="Padding" Value="8,3" />
      <Setter Property="FontSize" Value="12" />
      <Setter Property="FontFamily" Value="Consolas" />
  ```
- 建议：删除该 Style；若确有胶囊按钮需求，用 `UiKit.CardButton`。

### W1-14 零调用 public API 一批（非 UiKit 程序集）
- 维度：D4
- 级别：P3
- 位置：见下表
- 触发：—
- 后果：以下公共成员在全仓 `src/` + `tests/` 词频均为 1（仅声明处），即无任何调用方。它们不像 UiKit 的预留控件那样有「未来会被插件用」的明确说明，多数是重构后的遗留：`ClipboardService` 两个方法属 W1-07 的同一根因；`Settings.LogLevelNames` 与 `SelfTest` 里手写的等级数组重复；`ThemeTokens.IsValidColor` 是 `Settings.IsColorToken` 的多余转发；`LucideIcons.FamilyName` 未用而字体族名 `"lucide"` 在 `Theme.xaml:48` 与 `TextCanvas` 里另行硬编码。
- 证据：```text
  src/Contracts/Core/Settings.cs:383          public static readonly string[] LogLevelNames
  src/Contracts/Core/Settings.cs:508          public static bool IsCardSlide(string value)
  src/Contracts/Core/LucideIcons.cs:16        public const string FamilyName = "lucide"
  src/Contracts/Ui/ThemeTokens.cs:84          public static bool IsValidColor(string hex)
  src/Ui/CardMotion.cs:32                     public static bool LoopEnabled
  src/Ui/ClipboardService.cs:24/63/80         TryGetText / TrySetFiles / TryGetImage
  src/Ui/OverlayWindow.xaml.cs:304/403        IsCommandInputActive / OffsetPhysical
  src/Ui/OverlayController.cs:798             public void ToggleCommandLine()
  src/Ui/Native.cs:32                         public const uint SwpFrameChanged
  src/Ui/Contour/ScalarGrid.cs:23/150         VertexRows / SampleAt
  src/Plugins/InfoText/InfoTextCard.cs:63/266/268  AllPresets / LabelFor / IconFor
  src/Plugins/Chat/ChatSettings.cs:70         public bool HasApiKey
  src/Metrics/MetricEngine.cs:61              public string ResolvedAdapter
  ```
- 建议：逐条判定「删 / 接线 / 加注释说明为什么保留」。优先删除 `IsValidColor`、`LogLevelNames`、`LoopEnabled`、`SwpFrameChanged`、`OffsetPhysical`（同功能已有 `MoveToPhysical`）；`ClipboardService` 按 W1-07 移动程序集后再决定；`IsCardSlide` 若只是 `NormalizeCardSlide` 的判定版，合成一个 `TryNormalize`。
- 说明：P/Invoke 结构体字段（`KBDLLHOOKSTRUCT` 的 `Hwnd/PointX/PointY`、`WNDCLASSEX` 的 `cbClsExtra/hCursor`、`NOTIFYICONDATA` 的 `dwState/hBalloonIcon`、`MEMORYSTATUSEX` 的 `TotalPageFile` 等）词频同样为 1，但它们是**按原生布局必须存在**的字段（AGENTS §4 明令不得改动），**不计入本条**，已从候选中剔除。

### W1-15 零调用 internal 成员：`CliUi` 三个绑定属性、`ParticleField` 两个取值器、WASAPI 五个常量
- 维度：D4
- 级别：P3
- 位置：`src/UiKit/CliUi.cs:674`、`src/UiKit/ParticleField.cs:44`、`src/UiKit/Audio/WasapiInterop.cs:24`
- 触发：—
- 后果：这些是 UiKit **内部**未使用成员（SCOPE §2.1 明确：UiKit 的 `private`/内部未使用成员照报，只有对外的预留公共 API 才豁免）。`BoundSettings/BoundCorner/BoundMono` 命名带 `Bound` 前缀、看着像给 XAML 绑定用的，但没有对应 XAML；`WasapiInterop` 的 `DataFlowCapture/SOk/SFalse/Infinite/WaitTimeout` 是枚举/结果常量，`AudioCaptureService` 用的是自己那份（`WaitTimeoutMs = 100`），容易混。
- 证据：```csharp
  // src/UiKit/CliUi.cs:674
  internal Settings BoundSettings => HostSettings;
  internal double BoundCorner => Corner;
  internal string BoundMono => MonoFamily is null ? "" : MonoFamily.Source;

  // src/UiKit/Audio/WasapiInterop.cs:44
  internal const int SOk = 0;
  internal const int SFalse = 1;
  ```
- 建议：删除；`WasapiInterop` 里若担心将来用到，改成 `// 未使用，保留以对齐 AUDCLNT_* 文档` 的注释即可，不必留常量。

---

## 顺带记录（非本卡主产出，供对应维度审阅者取用）

- **疑似 D5**：`src/UiKit/CardDataControls.cs:1407` 的 `catch { }` 无注释、未收窄异常类型，违反 AGENTS §5（在 31 个基线额度内，所以棘轮不会报警）。
- **疑似 D2**：`src/Ui/OverlaySurface.cs:791` 与 `src/UiKit/CardDataControls.cs:1413` 都把回退字体硬编码为 `"Microsoft YaHei UI"`，而 `HudFont.Default` 是内嵌思源黑体——与 AGENTS §4「颜色/字号必须走令牌」同类的「字体令牌被绕过」。
- **疑似 D1（视觉）**：下拉/展开箭头 `Path Data="M0,0 L4,4 L8,0"` 在 `src/Ui/Theme.xaml:445` 与 `src/Ui/SettingsWindow.xaml:153` 各写一份，`src/Ui/SettingsWindow.xaml:438` 又是 `M0,0 L5,5 L10,0`（同形状不同尺寸）；三处几何不一致，却没走 `CardIcon`。
- **无发现（已核实）**：原子写/备份（`src/Core/AtomicFile.cs` 被 `ConfigStore`/`CardStateStore`/`ThemeFile`/`Screenshots` 全量采纳，`CardStateStore` 只剩自己的日志上下文，是正确分层）；日志节流（42 处用 `LogThrottle`）；释放（`SafeRelease.Run` 59 处覆盖宿主+UiKit）；密钥（`CryptProtectData/CryptUnprotectData` 仅 `SecretStore.cs` 一处）；JSON（`Json.Serialize/Parse` 20 处，未发现手写 JSON 解析或转义）；文本省略（`TextTrimming.CharacterEllipsis` 46 处，均为 WPF 原生属性，不构成重复实现）；屏幕几何（`ScreenGeometry` 为唯一缓存入口，仅 `GlassCapture.cs:291` 有注释说明为何自行枚举）。

---

## 覆盖说明

### 读过的文件（全文 / 片段）
- 全文：`src/Ui/CardFrame.cs`（127 行）、`src/Contracts/Core/ColorCode.cs`（52 行）、`src/Contracts/Core/Keycaps.cs`（前 45 行）、`src/Core/CardStateStore.cs`（前 145 行）
- 片段（注明成员）：
  - `src/Contracts/Core/Settings.cs:45-69,95-134,168-197,590-629`（Normalize 的颜色分支、`IsColorToken`、`IsHexColor`）
  - `src/Contracts/Ui/ThemeTokens.cs:30-85`（`ThemeResolver.Default*`、`Resolve`、`ParseColor`、`WithAlpha`、`IsValidColor`）
  - `src/UiKit/HudFont.cs:1-60`（`Default` / `Resolve` / `CreateEmbedded`）
  - `src/UiKit/CliUi.cs:1-60,674-680`（`CardPalette.TryColor/WithAlpha/Brush`、`Bound*`）
  - `src/UiKit/HudColorPicker.cs:790-839`（`TryParseHex` / `Parse` / `ToHex`）
  - `src/UiKit/CardChartControls.cs:20-74`（`Text` / `TryRange`）、`src/UiKit/CardDataControls.cs:1390-1434`（`Text` / `TableRowStyle`）
  - `src/UiKit/CardButton.cs:340-369`、`src/UiKit/CardFormControls.cs:355-384`（`WithAlpha` / `CompositeOver`）
  - `src/UiKit/CutCornerBorder.cs:120-174`、`src/UiKit/CardIconSelfTest.cs:10-49`
  - `src/Ui/OverlaySurface.cs:790-849,1390-1412`（`Apply` 字体段、`GetBrush` / `ParseColor`）
  - `src/Ui/SettingsTheme.cs:55-115`、`src/Ui/SettingsAppearanceRuntime.cs:15-59`
  - `src/Ui/ClipboardService.cs:1-30,30-94`、`src/Plugins/Account/AccountCard.cs:388-407`
  - `src/Plugins/Command/CommandRunner.cs:180-239`、编码相关行 31-38 / 325-359（grep 命中）
  - `src/Ui/GlassFeed.cs:1090-1114`、`src/Contracts/Core/LogThrottle.cs:25-54`
  - `src/Ui/TextCanvas.cs:120-149,810-869`、`src/UiKit/ParticleTextSampler.cs:40-84`
  - `src/Contracts/Core/AsyncProcess.cs:1-90`、`src/Contracts/Core/LucideIcons.cs:6895-6930`
  - `docs/guides/ui-control-catalog.md`（全文 219 行）、`.tmp/audit/SCOPE.md`（全文 69 行）

### 跑过的命令与统计
| 目的 | 模式 | 命中 |
| --- | --- | --- |
| 颜色解析/校验 | `ColorConverter\|FromArgb\|TryParseHex\|TryColor\|AARRGGBB` | 103 |
| 颜色令牌校验 | `IsColorToken` / `IsHexColor` / `NumberStyles.HexNumber` 等 | 13 / 14 / 6 |
| 字体解析 | `Microsoft YaHei UI\|HudFont\.` | 36（其中硬编码 14 处） |
| 文本测量 | `new FormattedText\(` | 5（2 处为可复用工厂） |
| 省略 | `TextTrimming\|Ellipsis` | 46 |
| 缓动 | `EaseOut\|EaseIn\|SmoothStep\|Lerp\(\|CubicBezier` | 33 |
| 进程 | `Process\.Start\|new Process\(\|ProcessStartInfo` / `AsyncProcess\|WaitForExit\|\.Kill\(` | 16 / 11 |
| 原子写 | `File\.Replace\|File\.Move\(\|AtomicFile\.` | 16 |
| 节流/释放/密钥 | `LogThrottle` / `SafeRelease.Run` / `CryptProtectData` | 42 / 59 / 5 |
| JSON | `Json\.Serialize\|Json\.Parse` | 20 |
| 几何 | `PathGeometry\|StreamGeometry\|ArcSegment\|DrawGeometry` | 42 |
| DPI | `PixelsPerDip\|GetDpi\(\|TransformToDevice\|DpiScaleX` | 35 |
| 屏幕 | `Screen\.AllScreens\|SystemParameters\.WorkArea\|WorkingArea` | 11 |
| 未用成员 | 脚本：显式 `private/internal` 声明 379 个 + 隐式声明 5621 行，词频跨 `src/`+`tests/` 判定 | 未引用：internal 10、public 39（剔除 P/Invoke 字段后 21 条有效） |
| 死 XAML 键 | 脚本：`x:Key="..."` × 全仓词频 | 1（`ChipButton`） |
| 死事件处理器 | 脚本：XAML 事件属性 vs `void Handler(` 定义 | 0 |

### 未覆盖部分与原因
- **`src/Contracts/Core/LucideIcons.cs`（6930 行图标表）**：按 SCOPE §2.3 不逐行读，只核了文件尾部 3 个 `[Obsolete]` 成员与 `Names/Get/TryGet` 的引用事实。
- **9 个插件卡的业务逻辑**（`src/Plugins/**` 共约 9000 行）：只按 D1 线索检查了进程、剪贴板、格式化、颜色四处；未做插件内部死代码扫描（属 W2/W3 的按程序集分工）。
- **`src/Ui/Contour/**`（等高线，约 1200 行）、`src/UiKit/Audio/**`（WASAPI，约 1500 行）**：只按线索查了 DPI/几何/常量，未审业务正确性。
- **XAML 模板内部重复**：只查了 `Path Data=`/`Geometry` 与资源键，未逐模板比对 `ControlTemplate` 结构重复（`CardDataControls.cs:1430` 这类内联模板字符串另有 6 处，属 D1 边界情况，建议 W2 按控件维度复核）。
- **构建/自检未跑**：按 SCOPE §0 由 Lead 独占串行执行，本卡全部结论基于静态阅读与词频交叉。

### 覆盖口径
本卡为**横切抽样**：按任务卡 11 条线索全覆盖（11/11 有结论），另加 D4 三次机械扫描（未引用成员、死 XAML 键、死事件处理器）；精读文件 12 个全文 + 22 处片段，未做逐行通读。共出 15 条 finding（D1 ×9、D4 ×6），其中无 P0/P1 级结论。

---

## A.2 分册：contracts-audit

### W2 Contracts / Core / SelfTest / Metrics / Input / 卡片加载器 审阅

审阅对象：MirrorpondHUD v2.49.9（2026-11-14）
审阅方式：只读；未执行 build / selftest / 截图。
本卡编号前缀：W2-。

---

## 发现

### W2-01 损坏且备份失败时没有置只读，后续任意一次保存会覆盖掉损坏现场
- 维度：D5
- 级别：P1
- 位置：src/Core/ConfigStore.cs:130，src/Core/ConfigStore.cs:225，src/Core/ConfigStore.cs:375，src/Ui/SettingsWindow.Save.cs:82
- 触发：`settings.json` 内容损坏，且 `TryBackupBroken()` 失败（磁盘满 / 只读盘 / 杀软锁文件），用户关掉启动警告弹窗后，在设置窗点「确定」，或任意卡片调用 `ICardHost.SaveSettings()`。
- 后果：代码在 line 133 明确承诺「后续不会把默认设置覆盖到原文件上」，实际只跳过了一次自动落盘。`brokenBackupFailed` 从未写入 `LastLoadReadOnly`，而 `SaveCore` 与设置窗唯一认的只读标志就是它，于是下一次保存把内存里的**默认设置**写回原文件，损坏现场（用户唯一还能人工抢救的数据）被永久覆盖。AGENTS §6.1「备份失败必须中止保存」在这条路径上失效。
- 证据：
  ```csharp
  // ConfigStore.cs:128-136
  if (corrupted)
  {
      brokenBackupFailed = !TryBackupBroken();
      if (brokenBackupFailed)
      {
          Log.Error($"设置文件损坏，且备份失败（磁盘满 / 只读 / 文件被占用）。后续不会把默认设置覆盖到原文件上，请先把 settings.json 手动拷出再处理");
  // ConfigStore.cs:225
  if (!LastLoadReadOnly && !brokenBackupFailed)   // 只影响"加载后自动落盘"
  // ConfigStore.cs:375  ← 只读判定只认 LastLoadReadOnly
  if (LastLoadReadOnly) { LastSaveError = "配置处于只读加载状态…"; return false; }
  ```
- 建议：`brokenBackupFailed` 成立时同时 `LastLoadReadOnly = true`（或给 SaveCore 增加第二个拒绝条件），让设置窗按既有只读路径禁用保存按钮。

### W2-02 主题文件的取值范围与 Settings.Normalize 的钳制范围不一致，导出后无法再导入
- 维度：D2
- 级别：P1
- 位置：src/Core/ThemeFile.cs:745，:747，:751，:753，:755；src/Contracts/Core/Settings.cs:145-150；src/SelfTest.cs:494-499
- 触发：外观设置里把等高线/装饰密度调到 `Normalize` 允许、但主题校验不允许的区间（例如 ContourLevels=40、ContourRelief=2.0、ContourSmooth=5、DecorationDensity=1.5），然后「导出主题」，再把这个文件导入。
- 后果：导出的 `.mptheme` 被自己的解析器拒绝（"contourLevels 必须在 4 ~ 30 之间"），用户看到"主题文件非法"却正是本程序刚生成的。同仓两套权威：SelfTest 在 494-499 行断言 `ContourLevels == 48`、`ContourRelief == 4.0`、`ContourSmooth == 6`、`DecorationDensity == 2` 是合法值。
  | 字段 | Settings.Normalize 钳制 | ThemeFile.TryParse 校验 | Export 写出 |
  | --- | --- | --- | --- |
  | decorationDensity | 0–2 | 0–1 | 原值（ThemeFile.cs:501） |
  | contourLevels | 3–48 | 4–30 | 原值（:502） |
  | contourRelief | 0.2–4.0 | 0.5–1.8 | 原值（:504） |
  | contourSmooth | 0–6 | 0–3 | 原值（:505） |
  | contourMinLoopArea | 0–5000 | 0–400 | 原值（:506） |
- 证据：
  ```csharp
  // ThemeFile.cs:744-755（校验）
  doc.Industrial.DecorationDensity = industrial.Number("decorationDensity");
  industrial.Range(doc.Industrial.DecorationDensity, "decorationDensity", 0, 1);
  doc.Industrial.ContourLevels = industrial.Number("contourLevels");
  industrial.Range(doc.Industrial.ContourLevels, "contourLevels", 4, 30);
  doc.Industrial.ContourRelief = industrial.Number("contourRelief");
  industrial.Range(doc.Industrial.ContourRelief, "contourRelief", 0.5, 1.8);
  // Settings.cs:146-150（钳制）
  Style.ContourLevels = (int)Clamp(Style.ContourLevels, 3, 48);
  Style.ContourRelief = Clamp(Style.ContourRelief, 0.2, 4.0);
  Style.ContourSmooth = (int)Clamp(Style.ContourSmooth, 0, 6);
  ```
  自检为何没抓到：`CheckThemeRoundTrip`（SelfTest.cs:919-997）恰好只取交集内的值（`ContourLevels = 14`、`DecorationDensity = 0.35`、`ContourRelief = 1.2`、`ContourSmooth = 3`），往返断言因此永远是绿的。
- 建议：以 `Settings.Normalize` 的区间作为唯一权威，把 ThemeFile 的五个 `Range` 改成同一组数值；往返自检补一组边界值（各字段取 Normalize 上限）。

### W2-03 PDH_NO_DATA 常量写错，两个错误分支的语义被互换
- 维度：D5
- 级别：P2
- 位置：src/Metrics/PdhQuery.cs:19，src/Metrics/PdhQuery.cs:116，:128
- 触发：`PdhGetFormattedCounterArrayW` 返回真实的 `PDH_NO_DATA`（首轮无基线、GPU Engine 实例刚出现），或返回 `PDH_CALC_NEGATIVE_DENOMINATOR`（速率计数器首样本）。
- 后果：`PDH_NO_DATA` 的真实值按 pdhmsg.h 是 `0x800007D5`，代码写的是 `0x800007D6`（= `PDH_CALC_NEGATIVE_DENOMINATOR`）。于是：(1) 真正"暂无数据"时走进 `rc != PDH_MORE_DATA` 分支，每轮打一条误导性的 `读取计数器失败 0x800007D5` 并返回 false，采样被判失败（`snap.Error = "PDH 采集失败"`、GPU 不可用）；(2) 真正"负分母"时被当成"没数据、下轮再取"静默返回 true，不降级也不留痕。
- 证据：
  ```csharp
  // PdhQuery.cs:17-20
  const uint PDH_FMT_DOUBLE = 0x00000200;
  const uint PDH_MORE_DATA = 0x800007D2;
  const uint PDH_NO_DATA = 0x800007D6;      // 实为 PDH_CALC_NEGATIVE_DENOMINATOR
  const uint PDH_INVALID_DATA = 0xC0000BC6;
  // PdhQuery.cs:116-122
  if (rc == PDH_NO_DATA) return true;               // 首轮采样还没数据，下轮再取
  if (rc == PDH_INVALID_DATA) return true;
  if (rc != PDH_MORE_DATA) { Log.Warn($"读取计数器失败 0x{rc:X8} : {path}"); return false; }
  ```
  取值依据：微软 pdhmsg.h 错误码表 `0x800007D5 (PDH_NO_DATA)` / `0x800007D6 (PDH_CALC_NEGATIVE_DENOMINATOR)`（https://learn.microsoft.com/en-us/windows/win32/perfctrs/pdh-error-codes ）。
- 建议：把常量改成 `0x800007D5`，并按需另加 `PDH_CALC_NEGATIVE_DENOMINATOR = 0x800007D6`（它才是首样本的典型返回）。

### W2-04 主题文件没有 progress 令牌，导入/导出会丢掉进度条颜色
- 维度：D2
- 级别：P2
- 位置：src/Contracts/Ui/ThemeTokens.cs:25，src/Contracts/Core/Settings.cs:768-771，src/Core/ThemeFile.cs:25-41，:456-469，:628-650
- 触发：用户在设置里显式指定进度条颜色（2.47.0 的 `Style.Progress`，或用 `endfield` 主题导入后手动改），然后导出主题再导入。
- 后果：`Export` 的颜色段只写 foreground/background/accent/danger/success/warning 与五个软色，`ThemeColors` 里也没有 Progress 字段，`TryParse` 自然无从读取。导出→导入一轮后进度条颜色回到"跟随强调色"，`ProgressExplicit` 变成 false，成功/错误状态色重新覆盖用户选择。其余 10 个颜色令牌全都在主题 schema 里，只有这一个例外。
- 证据：
  ```csharp
  // ThemeFile.cs:456-469（导出时逐个列出，没有 progress）
  colors["accent"] = style.Accent;
  colors["danger"] = style.Danger;
  if (!string.IsNullOrWhiteSpace(style.Success)) colors["success"] = style.Success;
  AddSoft(colors, "muted", style.Muted);
  AddSoft(colors, "scrollbarHot", style.ScrollbarHot);   // ← 到此结束，无 style.Progress
  // Settings.cs:771
  public string Progress = "";
  ```
- 建议：`ThemeColors` 增加 `Progress`，`Export`/`TryParse` 对称补上（空串仍表示"跟随 Accent"）。

### W2-05 自检文案宣称"9 个内置 Kind 齐全"，断言实际只校验 5 个
- 维度：D2
- 级别：P2
- 位置：src/SelfTest.cs:1957，:1971，:2286
- 触发：data / account / lyrics / audiovisualizer 之一注册失败、Kind 被改名或元数据损坏，然后跑 `--selftest`。
- 后果：`requiredKinds` 只有五个（infotext / command / media / chat / dropstation），`registryOk` 也只对它们求缺失；报告行却写「OK（9 个内置 Kind 齐全…）」，注释也写「内置卡片插件必须全部注册」。剩下 4 个插件只要 `plugins/cards/builtin.*` 目录还在（manifest 版本检查只数目录数），Kind 即使不对也会判过。验证链在这里对用户说了假话。
- 证据：
  ```csharp
  // SelfTest.cs:1956-1971
  // 注册表：内置卡片插件必须全部注册；Kind 唯一且元数据完整。
  string[] requiredKinds = { "infotext", "command", "media", "chat", "dropstation" };
  ...
  foreach (string required in requiredKinds)
      if (!kinds.Contains(required)) missing.Add(required);
  bool registryOk = modules.Count >= requiredKinds.Length && missing.Count == 0 && metadataOk;
  // SelfTest.cs:2286
  Fix(sb, "卡片注册", results.CardOk ? "OK（9 个内置 Kind 齐全；卡片版本独立；契约在 Contracts；未知 Kind 占位）" : "FAIL");
  ```
  实际内置插件目录 9 个：Account / AudioVisualizer / Chat / Command / Data / DropStation / InfoText / Lyrics / Media。
- 建议：`requiredKinds` 补齐到 9 个真实 Kind，或把报告文案改成"断言 N 个 Kind"；两者取一，别让文案继续覆盖未断言的领域。

### W2-06 采样线程每 tick 枚举磁盘分区并做多次临时分配
- 维度：D6
- 级别：P2
- 位置：src/Metrics/MetricEngine.cs:193，:379-414，:208，:283，:287；src/Metrics/PdhQuery.cs:159
- 触发：指标卡开启磁盘显示（默认 `Data.ShowDisk = true`），采样线程按 `Behavior.RefreshMs` 循环（默认 500ms，钳制下限 100ms → 2–10 次/秒）。
- 后果：每个 tick 都 `DriveInfo.GetDrives()` 并对每个固定分区查 `AvailableFreeSpace` / `TotalSize`（设备 IO + 卷查询），而磁盘剩余空间是分钟级变化量；同时每 tick 新建 `List<DriveSample>`、GPU 的 `List<InstanceValue>(64)` + `Dictionary<string,double>` + `keys`、网络的 2 个 `List<InstanceValue>(32)`，以及 `ReadSum` 里的 `new List<InstanceValue>(32)`（每 tick 至少 4 次）。持续的小额 IO 与 GC 压力全部落在采样线程上。
- 证据：
  ```csharp
  // MetricEngine.cs:186-199
  if (s.Data.ShowDisk) snap.DiskPercent = Clamp01(ReadSum(DiskTimePath));
  ...
  if (s.Data.ShowDisk) snap.Drives = ReadDrives(s.Data.DiskDrives);
  // MetricEngine.cs:386-398
  foreach (DriveInfo drive in DriveInfo.GetDrives())
  {
      if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
      result.Add(new DriveSample { Name = drive.Name,
          FreeGb = drive.AvailableFreeSpace / gb, TotalGb = drive.TotalSize / gb });
  ```
- 建议：分区列表按秒级（或 10s）缓存一份快照，`ReadDrives` 只在缓存过期时跑；采样里的 List 改成复用字段（采样线程单线程，无需为并发新建）。

### W2-07 设备枚举在调用线程同步 Sleep 120ms，设置页会卡在 UI 线程上
- 维度：D6
- 级别：P2
- 位置：src/Metrics/PdhQuery.cs:167-191，src/Metrics/MetricEngine.cs:424-443
- 触发：打开设置页的「数据源」页（网卡 / GPU 序号下拉）或跑 `--selftest`（SelfTest.cs:195-197）。
- 后果：`EnumerateInstances` 为了拿到速率实例名，开了临时 PDH 查询、Collect 两次、中间 `Thread.Sleep(120)`。设置页在 UI 线程同步调用它，于是每次打开/刷新数据源页固定卡 120ms 以上；这是"UI 线程同步等待"，AGENTS §6.3 明令禁止。
- 证据：
  ```csharp
  // PdhQuery.cs:171-179
  using (var q = new PdhQuery())
  {
      if (!q.TryAdd(counterPath)) return new string[0];
      q.Collect();
      Thread.Sleep(120);
      q.Collect();
  ```
- 建议：枚举结果按需缓存（网卡热插拔用已有 `_adapterDirty` 语义失效），或把枚举放到后台任务、下拉框先给当前值后补列表。

### W2-08 nvidia-smi 超时分支绕过节流，坏显卡环境每秒一条 WARN
- 维度：D2
- 级别：P2
- 位置：src/Metrics/NvidiaSmi.cs:95-99（对比 :92、:102、:117）
- 触发：装了 nvidia-smi 但每次调用都超时（驱动挂起、被安全软件拦截、WSL 显卡直通异常），`Data.NvidiaIntervalMs` 默认 2000。
- 后果：同一个方法里 5 个失败分支，4 个走 `_probeThrottle`（状态转移 + 60s 最小间隔），只有"超时"直接 `Log.Warn`。每次超时 2.5s + 2s 收尾，实际约每 4.5s 写一条，日志被同一句话反复刷满，正是 `LogThrottle` 要解决的场景。同类判定的失败处理不一致。
- 证据：
  ```csharp
  // NvidiaSmi.cs:88-105
  if (!result.Started) { _probeThrottle.Failure($"nvidia-smi 没有启动（路径 {exe}）"); return; }
  if (result.TimedOut)
  {
      Log.Warn($"nvidia-smi 超时（{ProbeTimeoutMs}ms），已结束进程");   // ← 未节流
      return;
  }
  if (result.ExitCode != 0) { _probeThrottle.Failure($"nvidia-smi 退出码 {result.ExitCode}…"); return; }
  ```
- 建议：超时分支同样走 `_probeThrottle.Failure("nvidia-smi 超时")`。

### W2-09 键帽 PUA 区间判定有三处独立实现，其中官方那处是标了 Obsolete 的死代码
- 维度：D1
- 级别：P2
- 位置：src/Contracts/Core/Keycaps.cs:21-22，src/Ui/TextCanvas.cs:130-133，src/Ui/ParticleTextLayer.cs:511-516
- 触发：任何需要判断"这个字符是不是键帽字形"的渲染路径（TextCanvas 分行、粒子层过滤参赛字符）。
- 后果：同一语义（`c >= Keycaps.First && c <= Keycaps.Last`）在仓库里有三份：Contracts 里提供了公共方法 `Keycaps.IsKeycap`，但被标 `[Obsolete("C-19：死代码…后续版本移除")]` 且全仓无人调用；两个调用方各自手写区间。Contracts 那份是"坏的那套"（既没被用，也和 `Icons.IsIconChar` 的"只认登记字符"结论互相矛盾），将来若有人改成按登记表判定，两个手写副本不会跟着变。
- 证据：
  ```csharp
  // Keycaps.cs:21-22
  [Obsolete("C-19：死代码，且区间判定与 Icons 的结论矛盾；后续版本移除。")]
  public static bool IsKeycap(char c) => c >= First && c <= Last;
  // TextCanvas.cs:130-133
  static bool IsKeycapChar(char c) =>
      c >= Keycaps.First && c <= Keycaps.Last;
  // ParticleTextLayer.cs:516
  (c >= Keycaps.First && c <= Keycaps.Last) || Icons.IsIconChar(c);
  ```
- 建议：删掉 `Keycaps.IsKeycap`（Obsolete 承诺的"后续版本移除"），或反过来把它做成唯一实现并让两个调用方改用它。

### W2-10 "目录是否可写"探测有两套实现
- 维度：D1
- 级别：P2
- 位置：src/Contracts/Core/Log.cs:158-169，src/Core/ConfigStore.cs:80-90
- 触发：启动期决定日志路径与 `settings.json` 路径时各调一次。
- 后果：同一语义（在目标目录写一个探针文件再删）两处独立实现，探针文件名分别是 `.wo-probe-<guid>.tmp` 与 `.write-probe-<guid>`，失败都返回 false。语义一旦要改（例如改成"查 ACL 而不写文件"，避免杀软告警/只读介质噪声）必须改两处，漏一处的表现是"日志能写但配置不能写"这种半残状态。
- 证据：
  ```csharp
  // Log.cs:158-166
  static bool CanWrite(string dir)
  {
      try { string probe = Path.Combine(dir, $".wo-probe-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "x"); File.Delete(probe); return true; }
      catch { return false; }
  }
  // ConfigStore.cs:80-89
  static bool CanWrite(string dir)
  {
      try { string probe = System.IO.Path.Combine(dir, $".write-probe-{Guid.NewGuid():N}"); ... }
  ```
- 建议：抽到 Contracts（例如 `Core.FileProbe.CanWrite`）供两处共用。

### W2-11 日志等级字符串→枚举有两份映射
- 维度：D1
- 级别：P3
- 位置：src/Contracts/Core/Log.cs:67-71，src/Contracts/Core/Log.cs:73-77
- 触发：`Log.SetMinLevel(settings.Behavior.LogLevel)` 与每次 `Log.Write`。
- 后果：`ParseSeverity`（入参已归一化）与 `SeverityOf`（入参是 "DEBUG"/"WARN"/"ERROR" 大写常量）是同一个映射的两份实现，比较方式（OrdinalIgnoreCase vs 先 NormalizeLogLevel）不同、默认分支相同。多一份就多一处漂移点，且 `SeverityOf` 在热路径上每个日志条目都会跑一次。
- 证据：
  ```csharp
  // Log.cs:65-77
  public static void SetMinLevel(string value) => MinLevel = ParseSeverity(Settings.NormalizeLogLevel(value));
  static LogSeverity ParseSeverity(string level) =>
      string.Equals(level, "Debug", …) ? LogSeverity.Debug : … : LogSeverity.Info;
  static LogSeverity SeverityOf(string level) =>
      string.Equals(level, "DEBUG", …) ? LogSeverity.Debug : … : LogSeverity.Info;
  ```
- 建议：`Write` 改成直接接收 `LogSeverity`（调用方已知等级），删掉 `SeverityOf` 与字符串比较。

### W2-12 同仓两种文本截断规则：一个按 text element，一个按 char
- 维度：D2
- 级别：P3
- 位置：src/Contracts/Core/Settings.cs:109-110，src/Contracts/Core/EndfieldStyleSettings.cs:44-45
- 触发：欢迎语或页脚模板超过上限（120 / 160 字符），且内容含 emoji / 组合音标。
- 后果：欢迎语用 `TruncateTextElements`（C-29 明确写了"不能把代理对/组合音标切成半个字符"），页脚模板却用 `Substring(0, 160)`。页脚模板支持 `{name}`（卡片名），用户把卡片名改成 emoji 后可能被切成孤立代理项，界面显示 `�`。同一份设置归一化里两套截断口径。
- 证据：
  ```csharp
  // Settings.cs:109-110
  // C-29：按 text element 截断，不能把代理对/组合音标切成半个字符。
  if (Behavior.WelcomeText.Length > 120) Behavior.WelcomeText = TruncateTextElements(Behavior.WelcomeText, 120);
  // EndfieldStyleSettings.cs:44-45
  FooterText = (FooterText ?? "").Trim();
  if (FooterText.Length > 160) FooterText = FooterText.Substring(0, 160);
  ```
- 建议：`EndfieldStyleSettings.Normalize` 复用同一个 text-element 截断实现（把 `TruncateTextElements` 提到公共位置）。

### W2-13 旧 Glass 字段名存活：`Style.Acrylic` 实际是三种玻璃实现的总开关
- 维度：D3
- 级别：P3
- 位置：src/Contracts/Core/Settings.cs:703-704，src/Ui/GlassRuntime.cs:114，:209，src/Ui/OverlaySurface.cs:843
- 触发：任意玻璃模式（System / DesktopFeed / Compat）。
- 后果：2.24.0 已把 Acrylic / Glass 两套模糊参数合并成 `BlurRadius`/`BlurFps`（AGENTS §12 明令不得再引入旧 Glass 字段），但开关本身仍叫 `Acrylic`，而它的注释写的是"抓取窗口后面的桌面并模糊"（那是 DesktopFeed 的行为）。`GlassMode = System`（系统亚克力底板）与 `Compat`（截屏取样）也由这个布尔控制，字段名与语义、注释三方不一致，读代码的人会误以为它只影响亚克力。
- 证据：
  ```csharp
  // Settings.cs:703-704
  /// <summary>毛玻璃背景：抓取窗口后面的桌面并模糊。背景不透明度决定玻璃厚度。</summary>
  public bool Acrylic = false;
  // GlassRuntime.cs:209
  bool enabled = settings.Style.Acrylic;
  // OverlaySurface.cs:843
  if (!style.Acrylic) ClearGlass();
  ```
- 建议：改名为 `GlassEnabled`（或在归一化里做一次性键迁移），注释同步成"毛玻璃总开关"。

### W2-14 `Style.LoopMotion` 已退化为派生字段，仍在 settings.json 里落盘
- 维度：D3
- 级别：P3
- 位置：src/Contracts/Core/Settings.cs:835-838，:157-158，src/Core/ThemeFile.cs:517
- 触发：每次 `Settings.Normalize()` + 每次保存。
- 后果：`LoopMotion` 是 2.31 的旧开关，`Normalize` 每轮都把它重写成 `LoopEffect != "None"` 的派生值，却仍然序列化进配置、还被主题导出写成 `motion["loop"]`。配置里因此长期存在一个"永远等于另一个字段的影子值"，读配置的人无法分辨哪个是权威；改它也不会生效（下一次 Normalize 被覆盖）。
- 证据：
  ```csharp
  // Settings.cs:157-158
  Style.LoopEffect = NormalizeLoopEffect(Style.LoopEffect, Style.LoopMotion);
  Style.LoopMotion = Style.LoopEffect != "None";
  // Settings.cs:835-838
  /// <summary>2.31 的旧开关，仅用于兼容旧配置；读入后由 <see cref="LoopEffect"/> 派生。</summary>
  public bool LoopMotion = false;
  ```
- 建议：只保留"读入时用一次"的语义（读完即从序列化中排除，或迁到一次性的 v7→v8 迁移里删键），不要每轮写回。

### W2-15 `SelfTest.PumpUntil` 是死代码
- 维度：D4
- 级别：P3
- 位置：src/SelfTest.cs:2410-2423
- 触发：静态阅读 / 任意一次构建。
- 后果：全仓无调用点（grep `PumpUntil` 只有定义处一处命中）。它同时把 `DispatcherFrame` + `Thread.Sleep(10)` 的等待模式留在自检里，后来者容易误以为某段自检在用消息泵而照着复制。
- 证据：
  ```csharp
  // SelfTest.cs:2410-2421
  /// <summary>自检里跑一次 WPF 消息泵，等待后台任务回到 UI 线程（最多 timeoutMs）。</summary>
  static bool PumpUntil(Func<bool> condition, int timeoutMs)
  {
      DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
      while (!condition() && DateTime.UtcNow < deadline)
      {
          var frame = new DispatcherFrame();
  ```
- 建议：删除。

### W2-16 注释仍在引用已删除的 `ButtonsCard`
- 维度：D3
- 级别：P3
- 位置：src/Contracts/Core/ColorCode.cs:9-11
- 触发：阅读 `ColorCode` 的来历说明。
- 后果：注释列举"以前这段逻辑在 7 个地方各写了一遍（OverlaySurface / CardButton / CardTextBox / ButtonsCard / MediaView / ThemeResolver / ThemeFile）"，其中 `ButtonsCard`（实验性按钮演示卡）已从仓库删除，grep 全仓只剩这一处命中。注释失去了核对价值，还会让人去找一个不存在的类型。
- 证据：
  ```csharp
  // ColorCode.cs:9-11
  /// 以前这段逻辑在 7 个地方各写了一遍（OverlaySurface / CardButton / CardTextBox / ButtonsCard /
  /// MediaView / ThemeResolver / ThemeFile），而且"解析失败"分别返回白 / 前景 / false；
  ```
- 建议：从列举里去掉 `ButtonsCard`（顺带核对剩余几个是否都还在）。

### W2-17 `NormalizeCornerStyle` 上挂了两个 `<summary>`，`NormalizeCardAlign` 的文档被吃掉
- 维度：D2
- 级别：P3
- 位置：src/Contracts/Core/Settings.cs:214-216
- 触发：生成 XML 文档 / IDE 悬停 / 读代码。
- 后果：`/// <summary>卡片对齐：Auto / Left / Right。</summary>` 这行原本属于 `NormalizeCardAlign`，2.46.3 插入角处理函数时把它留在了新函数上方，于是 `NormalizeCornerStyle` 有两个 `<summary>`（IDE 只显示第一个，即错误的"卡片对齐"说明），而 12 行后的 `NormalizeCardAlign` 完全没有文档。
- 证据：
  ```csharp
  // Settings.cs:214-219
  /// <summary>卡片对齐：Auto / Left / Right。</summary>
  /// <summary>2.46.3：角处理两档；未知值回退原版圆角。</summary>
  public static string NormalizeCornerStyle(string value) =>
      string.Equals((value ?? "").Trim(), "Cut", StringComparison.OrdinalIgnoreCase)
      || string.Equals((value ?? "").Trim(), "切角", StringComparison.OrdinalIgnoreCase)
          ? "Cut" : "Round";
  ```
- 建议：把那行 `<summary>` 移到 `NormalizeCardAlign` 上方。

### W2-18 清理损坏备份时在排序比较器里反复读文件时间
- 维度：D6
- 级别：P3
- 位置：src/Core/ConfigStore.cs:263-264
- 触发：`settings.json.broken-*` 超过 3 个时（每次启动都会走 `CleanupBrokenBackups`）。
- 后果：`Array.Sort` 的比较器内部调用 `File.GetLastWriteTimeUtc`，O(n log n) 次文件元数据查询（每次比较查询两次），且这是在启动路径上同步执行。备份数量通常很少所以影响有限，但写法本身是"可缓存却重复计算"的典型。
- 证据：
  ```csharp
  // ConfigStore.cs:263-264
  Array.Sort(broken, (a, b) =>
      File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
  ```
- 建议：先投影成 `(path, time)` 数组再排序。

---

## 待复核（证据不足以定级，交由 Lead 裁决）

1. `MetricEngine.cs:175` `snap.Error = null;` —— `MetricsSnapshot.Error` 声明时是 `""`（MetricsSnapshot.cs:58），此处写成 null。若任何消费方直接读 `.Error.Length` 会 NRE；本次未逐个核对消费方（在 Ui 层，属其他卡片范围），先记为待复核。
2. `Data.GpuIndex` 的"序号"语义（Settings.cs:924-925「>=0 = 指定 LUID 序号」）在 `SampleGpu` 里按 `keys.Sort(OrdinalIgnoreCase)` 后的下标解释（MetricEngine.cs:236-239），而设置页下拉只显示"GPU 0/1/…"（`MetricEngine.GetGpuCount()` 只数 Hashset 个数），两边没有共享的排序/命名来源。是否真的会选错卡取决于设置页标签，本次未读该页代码，故不定级。
3. `ICardModule.RefreshIntervalMs` 的文档写「0 = 每个渲染 tick（120 ms）」（CardModule.cs:49-52），而采样/刷新周期由 `Behavior.RefreshMs` 决定（默认 500，钳制 100–5000，Settings.cs:96）。数字 120ms 是否为旧值未核实到消费方，先记为文档可能过期。

---

## 覆盖说明

### 读过的文件清单（全文 = 已逐行读完）

| 文件 | 覆盖 |
| --- | --- |
| src/Contracts/Core/Settings.cs | 全文（1132 行） |
| src/Contracts/Core/Json.cs | 全文 |
| src/Contracts/Core/Log.cs | 全文 |
| src/Contracts/Core/LogThrottle.cs | 全文 |
| src/Contracts/Core/SafeRelease.cs | 全文 |
| src/Contracts/Core/ColorCode.cs | 全文 |
| src/Contracts/Core/SecretStore.cs | 全文 |
| src/Contracts/Core/Keycaps.cs | 全文（含 KeyHistory） |
| src/Contracts/Core/Icons.cs | 全文 |
| src/Contracts/Core/AsyncProcess.cs | 全文 |
| src/Contracts/Core/EndfieldStyleSettings.cs | 全文 |
| src/Contracts/Cards/CardModule.cs | 全文 |
| src/Contracts/Cards/CardHostServices.cs | 全文 |
| src/Contracts/Cards/CardHost.cs | 全文 |
| src/Contracts/Cards/CardSettingsModule.cs | 全文 |
| src/Contracts/Cards/RichCard.cs | 全文 |
| src/Contracts/Text/TemplateEngine.cs | 全文 |
| src/Contracts/Text/Variables.cs | 全文 |
| src/Contracts/Text/KeyNames.cs | 全文（含 KeyHistory 渲染） |
| src/Contracts/Ui/ThemeTokens.cs | 全文 |
| src/Contracts/Metrics/MetricsSnapshot.cs | 全文 |
| src/Core/ThemeFile.cs | 全文（1037 行） |
| src/Core/ConfigStore.cs | 全文 |
| src/Core/SettingsLoader.cs | 全文 |
| src/Core/CardStateStore.cs | 全文 |
| src/Core/AtomicFile.cs | 全文 |
| src/Core/AppearanceCatalog.cs | 全文 |
| src/Core/SettingsAppearanceCatalog.cs | 全文 |
| src/Core/ThemeCatalog.cs | 全文 |
| src/Core/ProcessIntegrity.cs | 全文 |
| src/SelfTest.cs | 全文（2452 行） |
| src/Metrics/MetricEngine.cs | 全文 |
| src/Metrics/PdhQuery.cs | 全文 |
| src/Metrics/NvidiaSmi.cs | 全文 |
| src/Input/KeyboardHook.cs | 全文 |
| src/Cards/CardPluginLoader.cs | 全文（785 行） |
| src/Cards/CardRegistry.cs | 全文 |
| src/Cards/CardModel.cs | 全文 |
| src/Cards/UnavailableCardModule.cs | 全文 |

片段读（跨范围取证据用，不做本卡结论）：
- src/Ui/SettingsWindow.Save.cs:70-99（只读保存守卫）
- src/Ui/SettingsWindow.Load.cs:218-237（只读时禁用保存）
- src/App.xaml.cs:158-182（LastLoadWarning 弹窗）
- src/Ui/GlassRuntime.cs / OverlaySurface.cs / TextCanvas.cs / ParticleTextLayer.cs：只用 grep 命中行，未通读（不属本卡）。

### 跑过的命令与统计

本会话的受限 Bash 运行时不可用（`EXECUTOR_UNAVAILABLE`），全部检索改用只读的 ops_glob / ops_grep / ops_read_files，等价于 grep -n：

| 检索 | 命中 |
| --- | --- |
| `\bAcrylic\b\|IsKeycap\|LoopMotion\|Keycaps\.` （src/**/*.cs） | 40 |
| `PumpUntil\|ButtonsCard\|button-demo\|演示卡\|DemoCard` | 2（`PumpUntil` 定义处、`ButtonsCard` 注释处） |
| `LastLoadReadOnly\|LastLoadWarning` | 23 |
| `RefreshMs\|120 ms\|每帧\|RenderTick`（src/Ui/*.cs） | 42（未发现 120ms 渲染周期的证据） |
| `src/**/*.cs` 文件清单（glob，排除 obj/bin） | 195，其中本卡范围 39 个 |

外部核实 1 次：微软 pdhmsg.h 错误码表（确认 `PDH_NO_DATA = 0x800007D5`、`PDH_CALC_NEGATIVE_DENOMINATOR = 0x800007D6`），来源 https://learn.microsoft.com/en-us/windows/win32/perfctrs/pdh-error-codes 。

### 未覆盖部分与原因

- `src/Contracts/Core/LucideIcons.cs`（6930 行图标数据）：按口径不逐行读。已核对职责边界——它只提供码位常量，`Icons.cs` 做"登记表 + `IsIconChar`"，`Keycaps.cs` 管键帽区间，三者不重叠；未发现生成残留（无 "TODO"、"auto-generated"、"obsolete" 之类标记，也无重复的码位命名表）。
- `src/Ui/**`、`src/UiKit/**`、`src/Plugins/**`、`tests/**`、`tools/**`：不属本卡范围，只在需要交叉证据时读了个别行号（见上）。
- 未执行 build / `--selftest` / 截图（口径禁止，由 Lead 串行收口）。

### 一句话覆盖口径

全覆盖本卡清单：39 个文件全文（含 SelfTest 2452 行、ThemeFile 1037 行、Settings 1132 行、CardPluginLoader 785 行），另有 4 处跨范围片段取证。

---

## A.3 分册：overlay-audit

### W3 宿主叠层 / 毛玻璃 / 截屏 / 渲染调度 / 文本粒子等高线 审阅

- 目标版本：MirrorpondHUD v2.49.9（`Directory.Build.props`）
- 审阅者：overlay-audit（只读，未改任何 `src/`、`docs/`、`tests/`、`tools/`）
- 口径：`.tmp/audit/SCOPE.md`
- 结论摘要：**未发现 P0**（无启动必崩 / 必丢数据 / 安全漏洞）。共 15 条：P2 × 7、P3 × 8。
  最高价值集中在「两条毛玻璃取样管线并行」与「粒子层两套实现」——都是 D3/D1 的结构性欠账，
  且历史报告（2.26.0 / 2.44.2）都只修了其中一条路径的一半。

---

## W3-01 「兼容取样」与「桌面取样」是两条并行取样管线，只共用模糊核

- 维度：D3
- 级别：P2
- 位置：src/Ui/GlassRuntime.cs:229-249、src/Ui/GlassRuntime.cs:296-391、src/Ui/GlassFeed.cs:79-81、src/Ui/GlassFeed.cs:319-329、src/Ui/GlassFeed.cs:439-603、src/Ui/GlassCapture.cs:445-587
- 触发：毛玻璃开启，`GlassMode=Compat`（用户显式选择），或系统亚克力 / 桌面取样任一底板不可用时自动降级
- 后果：同一功能存在两套完整的「定时器 → 抓图 → 缩放 → 模糊 → 交给卡片」实现，且成本模型相反：
  兼容路径是 **每张卡一个 `DispatcherTimer` + 每卡一个 `Task`**（N 卡 = 每 tick N 个任务、N 份缓冲、N 次 `BitmapSource`），
  桌面路径是 **全局单泵 + 一次屏幕读 + 各卡切块**（1 次 `BitBlt`/DXGI 读供全部卡片）。
  两者对同一 `BlurRadius` 的换算还不同（见 W3-02），用户在下拉框里切一下"兼容 / 桌面取样"，
  看到的是完全不同强度的模糊和完全不同的 CPU 占用，而设置界面只有一行字解释。
  排障时还必须同时记住两套日志口径（`GLAS` 与 `GLASS`）与两套降级状态。
- 证据：

```csharp
// src/Ui/GlassRuntime.cs:229-249（兼容路径：每张卡一个定时器，各自抓屏）
        if (_glassTimer is null)
        {
            _glassTimer = new DispatcherTimer(DispatcherPriority.Background, _window.Dispatcher)
            { Interval = interval };
            _glassTimer.Tick += (s, e) => CaptureGlass();
        }
        ...
        CaptureGlass();
```

```csharp
// src/Ui/GlassFeed.cs:319-329（桌面路径：全局单泵，一次读屏供所有卡）
    static void EnsurePump()
    {
        if (_pump is null)
        {
            _pump = new DispatcherTimer(DispatcherPriority.Background) { Interval = Interval() };
            _pump.Tick += (s, e) => CaptureAll();
        }
```

- 建议：把 `CompatCapture` 明确降级为「降级兜底 / 调试开关」，在生产路径上与桌面取样共用同一采集调度
  （同一 `_pump` + 同一 `GlassCapture` 出口）；或按 AGENTS §12 的思路把它标成待删的旧路线，
  在设置界面隐藏起来，只留环境变量开启。

---

## W3-02 同一个 `BlurRadius` 在两套实现里换算不同，且 `0` 的含义相反

- 维度：D2
- 级别：P2
- 位置：src/Ui/GlassFeed.cs:212、src/Ui/GlassCapture.cs:452、src/Ui/GlassCapture.cs:571-581、src/Ui/GlassRuntime.cs:329、src/Contracts/Core/Settings.cs:706-710、src/Contracts/Core/Settings.cs:62
- 触发：任意非 0 模糊值下切换"桌面取样 / 兼容"；或把模糊强度拖到 0
- 后果：`BlurRadius` 允许 0–60（`Settings.Normalize` 夹取），但三条路径各自解释：
  · 桌面取样：`radius = max(1, round(blur/2))`，半分辨率 ⇒ **0 也会糊 1px**；
  · 兼容取样：先按 `divisor = clamp(round(blur/12)+2, 2, 4)` 决定缩略图比例，再 `radius = round(blur/divisor)`，
    并且**跑 3 组 H+V**（桌面路径是 1 组）。以默认 18 为例：桌面路径 = 半分辨率上 9px、1 组盒式；
    兼容路径 divisor=4（1/4 缩略图）上 radius≈4、3 组盒式 ⇒ 采样精度更低、模糊层数多 3 倍，观感明显更糊更"糊成一块"；
  · 系统亚克力完全忽略该值（文档已注明）。
  用户可观察：模糊强度 0 时桌面取样仍然糊，切到兼容立刻锐利；同一数值切换实现后观感跳变。
- 证据：

```csharp
// src/Ui/GlassFeed.cs:212（半分辨率半径，下限 1）
        int radius = Math.Max(1, (int)Math.Round(Math.Max(0, blurPixels) / (double)Downscale));
// src/Ui/GlassCapture.cs:452、571（按 blur 选 1/2–1/4 缩略图，再按缩略图算半径）
        int divisor = Math.Max(2, Math.Min(4, (int)Math.Round(Math.Max(0, blur) / 12.0) + 2));
        ...
        int radius = (int)Math.Round(Math.Max(0, blur) / Math.Max(2, divisor));
```

- 建议：把「设置像素 → 取样图坐标下的半径」收成一个纯函数（输入 blur、缩放比、模糊轮数），
  两套实现共用；同时决定 `BlurRadius=0` 的语义（建议两处都表示"不模糊"），并同步 `Settings.cs` 注释。

---

## W3-03 投影留白三套口径：G-16 只修了采样侧，布局侧仍按 20 算，非 ambient 分支反向偏差 4 DIP

- 维度：D2
- 级别：P2
- 位置：src/Ui/OverlaySurface.cs:892、src/Ui/GlassFeed.cs:41-43、src/Ui/GlassBackdrop.cs:31-32、src/Ui/OverlayWindow.xaml.cs:1124-1143、src/Ui/CardLayoutCoordinator.cs:284
- 触发：任意开启投影（默认 `Overlay.Shadow=true`）的卡片；把 Endfield「投影」开关关掉（`EndfieldVisuals.Shadow=false`）后更明显
- 后果：历史条目 G-16（review-2.44.2）指出"实际 Margin=14 / 采样按 10 / 兼容按全窗"，
  修复把采样与底板统一成了 `GlassFeed.ShadowInset = 14`，但**没有动另外两处**，并因此新增了反向偏差：
  · `OverlaySurface` 的留白是 `ambient ? 14 : 10`——非 ambient 分支实际只有 10，而采样/底板仍按 14 内缩 ⇒
    玻璃取样区比卡片可见区小 4 DIP/边，底板也窄 8 DIP，边缘出现错位/灰边（**反向偏差是 G-16 的修法新引入的**）；
  · `OverlayWindow.CardHeight` 仍按 `20`（= 2×10）扣留白，而这个值同时被 `LayoutIfNeeded` 写进
    `slot.BodyHeight` 供 `PlanStack` 排堆叠 ⇒ ambient 默认配置下每张卡的高度少算 8 DIP，
    **相邻卡片之间的可见间距比设置的 `Spacing` 实际多 8 DIP**（推导：可见间距 = (H−20) + spacing − H + 28 = spacing + 8）。
    用户可观察：间距设 12、阴影开启时看到的是 20；关掉 Endfield 投影（留白变 10）后间距又"缩回去"。
    横向侧是自洽的（`CardLayoutCoordinator.cs:284` 的 `+20` 与 `CardWidth = W − 20` 正好凑出窗口宽），
    但那只是两处同一个错值相互抵消——改其中一处就会露出 8 DIP 的偏差。
- 证据：

```csharp
// src/Ui/OverlaySurface.cs:892（留白二选一，14 或 10）
            Margin = new Thickness(ambient ? 14 : 10);
// src/Ui/GlassFeed.cs:41-43（采样侧写死 14）
    // G-16：与 OverlaySurface 的 ambient 投影留白保持一致（默认 14 DIP）。
    public const double ShadowInset = 14.0;
// src/Ui/OverlayWindow.xaml.cs:1129（布局侧仍按 20 = 2×10）
            if (_settings.Overlay.Shadow) width -= 20;
// src/Ui/CardLayoutCoordinator.cs:284（横向夹取同样 +20）
                    double windowWidth = cardWidth + (settings.Overlay.Shadow ? 20 : 0);
```

- 建议：把「投影留白」抽成一个函数（`OverlaySurface` 用哪个值，别人就调它算），
  ambient / 非 ambient 两档一起暴露；`CardWidth/CardHeight` 与布局夹取都改调它，不再出现字面量 20 与 10。

---

## W3-04 粒子聚字有两套完整实现：宿主 `ParticleTextLayer` 与 UiKit `ParticleTextSampler + ParticleField + CardParticleText`

- 维度：D1
- 级别：P2
- 位置：src/Ui/ParticleTextLayer.cs:26-47、src/Ui/ParticleTextLayer.cs:1074-1113、src/UiKit/ParticleTextSampler.cs:18-30、src/UiKit/ParticleField.cs:11-12、src/UiKit/ParticleField.cs:146-161、src/UiKit/CardParticleText.cs:29-37
- 触发：任何一次信息卡 / 文本卡的粒子播放（宿主那套），与任何一张用了 `CardParticleText` 的卡片（UiKit 那套）
- 后果：AGENTS §4.1 明确把「粒子层」列为"典型不要重复造"，仓库里实际有两套，且已发生可见漂移：
  · 相同常量各写一份：`FrameMs=33`、`SnapDistance=0.6`、`FadeMs=160`、`AlphaThreshold=24`、
    `MaxSamplePixels=2_000_000`、位图 64px 对齐、响应系数 24；
  · 上限不同：候选点 12000（宿主）vs 40000（UiKit）；粒子数 200–3000（宿主）vs 60–1600（UiKit）；
  · 收敛判定不同：宿主逐粒子吸附（`|dx|≤0.6 && |dy|≤0.6`）后判 `allSnapped`，
    UiKit 只返回平均剩余距离由调用方判——同样的"收敛"在两套里对**不同帧**成立。
  改一处必须同步另一处；UiKit 侧的注释已经写明"宿主信息卡以后要复用同一套指数收敛时，只依赖这个类即可"，
  说明统一是既定意图，但没落地。
- 证据：

```csharp
// src/UiKit/ParticleField.cs:11-12（统一意图已写在注释里）
/// 拆出来的目的：采样（<see cref="ParticleTextSampler"/>）与绘制（<see cref="CardParticleText"/>）
/// 可以各自演进；宿主信息卡以后要复用同一套指数收敛时，只依赖这个类即可。
// src/UiKit/ParticleField.cs:150（UiKit 的收敛）
        double k = 1.0 - Math.Exp(-dt * 24.0 * Math.Max(0.2, speed));
// src/Ui/ParticleTextLayer.cs:1090、1097（宿主自带一份同样的收敛 + 逐粒子吸附）
        double factor = 1.0 - Math.Exp(-Responsiveness * _speed * dt);
            if (Math.Abs(dx) <= SnapDistance && Math.Abs(dy) <= SnapDistance)
```

- 建议：宿主 `ParticleTextLayer` 改成只保留"遮罩 / 区域收窄 / 与 TextCanvas 的坐标对接"，
  采样与运动直接复用 `ParticleTextSampler` + `ParticleField`（两者都已是 `public`），删掉宿主那套并行实现。

---

## W3-05 兼容取样每帧新建 `BitmapSource` + `ImageBrush`：G-17 / G-19 的复用只覆盖了桌面路径

- 维度：D6
- 级别：P2
- 位置：src/Ui/GlassCapture.cs:583-586、src/Ui/OverlaySurface.cs:1327-1349、src/Ui/GlassFeed.cs:739-740、src/Ui/GlassFeed.cs:763-773
- 触发：`CompatCapture` 状态下每一帧（默认 `BlurFps=10`，可到 30）× 每张卡
- 后果：历史 G-17（review-2.44.2）把桌面取样的输出改成复用 `WriteableBitmap`，
  但兼容取样走的是 `GlassCapture.Grab` → `BitmapSource.Create(...)` + `Freeze()`，**每帧每卡一张新图**；
  于是 `OverlaySurface.SetGlass` 的 `ReferenceEquals(_glassBrush.ImageSource, image)` 永远为 false，
  每帧新建 `ImageBrush`、重新 `SetBitmapScalingMode`、重设 `Background`。
  10fps × 4 卡 = 每秒 40 次位图分配 + 40 次画刷分配 + 40 次属性失效；
  与 2.26.0 里已登记的「玻璃取样 LOH」同源，只是换了个出口（G-17 当时的验收点只覆盖 GlassFeed）。
- 证据：

```csharp
// src/Ui/GlassCapture.cs:583-586（每帧新图，Freeze 后不可写 ⇒ 调用方只能换画刷）
        BitmapSource image = BitmapSource.Create(targetWidth, targetHeight, 96, 96,
                                                 PixelFormats.Bgr32, null, small, targetWidth * 4);
        image.Freeze();
// src/Ui/OverlaySurface.cs:1329（引用比较 ⇒ 新图必建新画刷）
        if (_glassBrush is null || !ReferenceEquals(_glassBrush.ImageSource, image))
        {
            var brush = new ImageBrush(image) { Stretch = Stretch.Fill, ... };
```

- 建议：`target` 级复用一块 `WriteableBitmap`（尺寸变化才重建），`Grab` 直接写像素而不是返回新 `BitmapSource`；
  与桌面路径共用同一种"复用位图 + 只换像素"的契约。

---

## W3-06 文字描边每次 `OnRender` 重建字形几何与 `Pen`

- 维度：D6
- 级别：P2
- 位置：src/Ui/TextCanvas.cs:1434-1455
- 触发：`Style.TextOutline=true`（设置里"文字描边"打开）时的每一次重绘：
  指标卡 120ms 一轮（`RenderScheduler.RenderIntervalMs`）、光标闪烁 530ms 一轮、CLI 逐字输入每字符一轮
- 后果：`DrawLine` 对每个 run 调 `FormattedText.BuildGeometry`（字形轮廓提取，是 WPF 里最贵的文本 API 之一）
  并 `new Pen(...)` + `Freeze()`。一张 3 行 × 5 run 的信息卡在描边开启时，
  每 120ms 就要做 15 次轮廓提取 + 15 次画笔分配；这正好抵消了 P-1/T-21 那一整套排版缓存带来的收益
  （排版缓存复用的是 `FormattedText`，不是几何）。
- 证据：

```csharp
// src/Ui/TextCanvas.cs:1438-1451
        if (_outline && _outlineThickness > 0.05)
        {
            Geometry geometry = ft.BuildGeometry(new Point(x, y));
            if (geometry is not null && !geometry.IsEmpty())
            {
                var pen = new Pen(_outlineBrush ?? Brushes.Black, _outlineThickness)
                { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                pen.Freeze();
                dc.DrawGeometry(null, pen, geometry);
```

- 建议：`Pen` 按（画刷, 线宽）缓存一份（样式变化时置脏）；字形几何按 run 缓存
  （键可用 run 的 `FormattedText` 引用 + 偏移，或直接把轮廓几何在 `BuildLayout` 时算好存进 `TextRun`）。

---

## W3-07 `SetCommandInfo` 是空方法，但调用点仍每轮做卡片遍历与热键取值

- 维度：D4
- 级别：P2
- 位置：src/Ui/OverlayWindow.xaml.cs:1202-1206、src/Ui/OverlayController.cs:615-622
- 触发：启动（`Start` → `UpdateCommandInfo`）、每次设置应用、命令行进入 / 退出
- 后果：`UpdateCommandInfo` 为每张卡算一次 `FindCommandCard()`（全表线性查找）并读 `Config.Hotkey`，
  传进一个空方法后全部丢弃；注释自述"保留方法让旧调用点不用感知菜单变化"——即纯粹为旧调用签名保留的参数，
  属于 AGENTS §12「不得再引入旧字段 / 旧 mode」的同类遗留（残留的旧 API + 无效果的工作）。
- 证据：

```csharp
// src/Ui/OverlayWindow.xaml.cs:1202-1206
    /// <summary>由控制器告诉每张卡片：当前有没有命令行卡片、它的热键是什么。</summary>
    public void SetCommandInfo(bool available, string hotkey)
    {
        // 右键菜单已裁成四个入口，不再展示快捷命令行；保留方法让旧调用点不用感知菜单变化。
    }
// src/Ui/OverlayController.cs:617-621（每轮为它准备参数）
        CardSlot command = FindCommandCard();
        string hotkey = command is null || command.Config is null ? "" : command.Config.Hotkey;
        foreach (CardSlot slot in _cards)
            slot.Window.SetCommandInfo(command is not null, hotkey);
```

- 建议：把 `SetCommandInfo` 与 `UpdateCommandInfo` 一起删掉（含 `CommandHostAdapter.UpdateCommandInfo`
  与 `SettingsHostAdapter.UpdateCommandInfo` 的转发），编译期即可暴露所有残留调用点。

---

## W3-08 同一个「文字描边」设置，在文字卡与富内容卡上是两种不同视觉

- 维度：D2
- 级别：P3
- 位置：src/Ui/TextCanvas.cs:1438-1452、src/UiKit/CardTextStyle.cs:113-118、src/UiKit/CardTextStyle.cs:11-14
- 触发：`Style.TextOutline=true` 且 `OutlineThickness` 取常见值（默认 1.2）
- 后果：文字卡是真描边（`Pen` 线宽 = `OutlineThickness` DIP，圆角连接，实色）；
  富内容卡（文件卡 / AI / CLI / 媒体）是 0 偏移的 `DropShadowEffect`，模糊半径 = `OutlineThickness × 2.2`、`Opacity=0.9`
  ⇒ 同一设置下后者明显更粗且是**模糊**的。用户在同一屏看到两类卡片，描边完全不是一个东西；
  且 `OutlineThickness` 与 `×2.2` 的换算没有任何文档说明。
- 证据：

```csharp
// src/UiKit/CardTextStyle.cs:114-117（富内容：模糊投影当描边）
            Color color = CardPalette.TryColor(style.OutlineColor, Colors.Black);
            double blur = Math.Max(1.0, style.OutlineThickness * 2.2);
            string key = $"{CardTemplates.Hex(color)}|{Math.Round(blur, 3)}";
            DropShadowEffect effect = OutlineEffect(color, blur);
// src/Ui/TextCanvas.cs:1443-1444（文字卡：实线描边）
                var pen = new Pen(_outlineBrush ?? Brushes.Black, _outlineThickness)
```

- 建议：要么把富内容侧也换成"几何描边"（`FormattedText.BuildGeometry` 对 TextBlock 不适用，可改用
  `TextBlock` 外面套 `TextBlock` 的叠层方案），要么把 `×2.2` 明确写进代码注释与设置页说明，
  承认这是两种近似；至少不要让同一个数值在两条路径上差 2.2 倍而无人记录。

---

## W3-09 「兼容实现到底抓不抓屏」在三处说法互相矛盾

- 维度：D2
- 级别：P3
- 位置：src/Contracts/Core/Settings.cs:405-410、src/Contracts/Core/Settings.cs:715-722、src/Ui/GlassCapture.cs:12-21、src/Ui/GlassRuntimeState.cs:60-62
- 触发：读代码 / 看设置窗「当前实际」文案 / 排障时按注释找抓屏排除逻辑
- 后果：`Settings.Style.GlassMode` 的注释说 `Compat = 截屏取样 + CPU 模糊（v2.1 的 PrintWindow 路线）`，
  同文件 `NormalizeGlassMode` 的注释说"Compat（截屏取样）"；而 `GlassCapture` 类注释写的是
  "全程不抓屏：截图 / 录屏 / 共享屏幕里叠层始终可见"。"截屏"与"PrintWindow 拼窗"是两种完全不同的机制：
  前者需要 `WDA_EXCLUDEFROMCAPTURE` 排除，后者不需要。按文档去查"为什么 Compat 不排除截屏"会白跑一整轮。
- 证据：

```csharp
// src/Contracts/Core/Settings.cs:719（文档：截屏取样）
/// Compat = 截屏取样 + CPU 模糊（v2.1 的 PrintWindow 路线，可调半径 / 帧率）。
// src/Ui/GlassCapture.cs:20（实现：不抓屏）
/// 全程不抓屏：截图 / 录屏 / 共享屏幕里叠层始终可见（旧的抓屏排除方案会让卡片在 OBS 里周期性消失）。
```

- 建议：把 `Settings.cs` 两处注释改成"枚举窗口 + PrintWindow 拼图 + 壁纸合成（不抓屏）"，
  `GlassRuntimeState.Describe()` 的"兼容取样（CPU 模糊）"补上"PrintWindow 拼图"。

---

## W3-10 `IsTransparencyEnabled` 的读注册表失败被"只有注释"的 catch 静默吞掉，且逃过空 catch 棘轮

- 维度：D5
- 级别：P3
- 位置：src/Ui/GlassBackdrop.cs:155-172（失败点 167-170）、对照同文件 src/Ui/GlassBackdrop.cs:140-153、tools/check-empty-catches.ps1:37-38
- 触发：注册表 `Personalize\EnableTransparency` 读不到（权限受限、被策略重定向、键缺失导致异常）
- 后果：`catch` 体里只有注释、没有语句也没有日志，直接落到 `return true`（按"透明效果已开启"处理）。
  AGENTS §5 要求"静默降级不算错误，但降级原因必须进日志"——这里连 Debug 都没有。
  同一文件的 `IsRemoteSession` 对同类失败是 `Log.Debug(...)`，两处处理不一致。
  且棘轮脚本的正则是 `catch\s*(\([^)]*\))?\s*\{\s*\}`，注释不是空白 ⇒ 这颗 catch **不会被计数**，
  基线 31 也管不到它，属于棘轮盲区。
- 证据：

```csharp
// src/Ui/GlassBackdrop.cs:166-171
        catch
        {
            // 读不到就交给 SetWindowCompositionAttribute 的返回值判断
        }
        return true;
// tools/check-empty-catches.ps1:38（要求体内只有空白才计数）
$pattern = 'catch\s*(\([^)]*\))?\s*\{\s*\}'
```

- 建议：改成 `catch (Exception ex) { Log.Debug($"读取透明效果设置失败，按已开启处理: {ex.Message}"); }`；
  同时把棘轮正则放宽到"体内无语句"（允许注释），否则同类写法会继续合法逃逸。

---

## W3-11 兼容取样在途帧只校验代次、不校验矩形，旧位置画面会贴到新位置

- 维度：D5
- 级别：P3
- 位置：src/Ui/GlassRuntime.cs:335-390（回写点 363-383）、对照 src/Ui/GlassFeed.cs:706-718
- 触发：兼容取样模式下拖动 / 跨屏移动卡片，且上一轮采集尚未回投（正发生在 ≤1 帧内）
- 后果：`CaptureGlass` 在 UI 线程取一次 `GetWindowRect` 就把任务丢出去，回投时只比较 `gen` 与 `_window.GlassClosed`，
  不检查窗口矩形是否已变；`Surface.SetGlass` 又用 `Stretch.Fill` 铺满玻璃层 ⇒
  旧位置的画面被拉伸进新位置，表现为**错位的背景块**（不是"模糊晚一帧"，是内容不对）。
  桌面取样路径对此是免疫的：`GlassFeed.Render` 在**渲染那一刻**重新 `TryGetScreenRect`，用当前矩形去共享图里切块。
  两条路径对"在途帧作废"的判定标准不一致。
- 证据：

```csharp
// src/Ui/GlassRuntime.cs:363-379（只校验代次与关闭，不校验矩形）
                _window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (gen != _captureGen) return;
                    _glassBusy = false;
                    if (_window.GlassClosed) return;
                    ...
                    if (image is not null) _window.Surface.SetGlass(image);
// src/Ui/GlassFeed.cs:708（桌面路径：渲染时重算矩形）
        if (!TryGetScreenRect(target.Window, out var left, out var top, out var width, out var height)) return;
```

- 建议：把发起采集时的 `(left, top, width, height)` 一起带到回投，与回投时的当前矩形比对，不一致就丢弃这一帧
  （等价于桌面路径的"渲染时重算"）。

---

## W3-12 释放 / 显示路径的失败日志读的是陈旧 `GetLastWin32Error`

- 维度：D5
- 级别：P3
- 位置：src/Ui/GlassFeed.cs:856-866、src/Ui/GlassFeed.cs:1246-1250（声明缺 `SetLastError`）、src/Ui/GlassBackdrop.cs:279-288、src/Ui/GlassBackdrop.cs:426-439、src/Ui/GlassBackdrop.cs:513-520
- 触发：`DeleteObject` / `DeleteDC` / `DestroyWindow` / `ShowWindow` 失败时
- 后果：这四个 P/Invoke 都没声明 `SetLastError=true`，`Marshal.GetLastWin32Error()` 返回的是**上一次带
  `SetLastError` 的调用**留下的值 ⇒ 日志里的 `err=` 是无关数字，反而误导排障（例如 DIB 释放失败时打印上一个
  `BitBlt` 的错误码）。`SetShown` 更严重一点：它以 `err != 0` 作为"是否值得记日志"的判据，
  陈旧非零值会让正常返回被记成节流 WARN。
- 证据：

```csharp
// src/Ui/GlassFeed.cs:856-859（无 SetLastError 却读错误码）
        if (target.Dib != IntPtr.Zero)
        {
            if (!DeleteObject(target.Dib)) Log.Warn($"释放取样 DIB 失败 err={Marshal.GetLastWin32Error()}");
// src/Ui/GlassFeed.cs:1249-1250 / src/Ui/GlassBackdrop.cs:513-514（声明处缺 SetLastError）
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")]
    static extern bool DestroyWindow(IntPtr hwnd);
```

- 建议：给这四个声明补 `SetLastError = true`；`SetShown` 的日志条件改成"仅在从可见切到隐藏且失败时记"
  （`ShowWindow` 返回值语义是"之前的可见状态"，本来就不适合用错误码判成败）。

---

## W3-13 截图 DPI 解析漏掉 `MonitorDevice`，与运行时定位口径不一致

- 维度：D2
- 级别：P3
- 位置：src/Ui/Screenshots.cs:1070-1085、对照 src/Ui/OverlaySurface.cs:929-937、src/Ui/CardLayoutCoordinator.cs:211
- 触发：多显示器热插拔 / 驱动重排导致设置里的 `Monitor` 序号指向了另一台屏后跑 `--screenshot-*`
- 后果：运行时所有定位与宽度上限都走 `ScreenGeometry.Get(Monitor, MonitorDevice)`（G-14 的"设备名优先"），
  截图路径只传序号 ⇒ 截图会按**错误那台屏**的缩放注入 `PixelsPerDip`，
  与真机字形不一致（T-11 想解决的正是这个偏差），验收"像素对齐 / 描边"类问题时出现假差异。
- 证据：

```csharp
// src/Ui/Screenshots.cs:1075（只按序号）
            ScreenInfo screen = ScreenGeometry.Get(settings is null ? 0 : settings.Overlay.Monitor);
// src/Ui/OverlaySurface.cs:933（运行期按设备名优先）
            ScreenInfo screen = ScreenGeometry.Get(settings.Overlay.Monitor, settings.Overlay.MonitorDevice);
```

- 建议：截图路径也传 `settings.Overlay.MonitorDevice`，与运行期同源。

---

## W3-14 `BoxBlur` 每次调用都新分配一份整行 `int[]`

- 维度：D6
- 级别：P3
- 位置：src/Ui/GlassCapture.cs:704-712、调用点 src/Ui/GlassFeed.cs:723-724、src/Ui/GlassCapture.cs:576-580
- 触发：每一帧的每一次模糊
- 后果：桌面取样每张卡每帧 2 次调用（H+V）；兼容取样每帧 `3 组 × (H+V)` = 6 次 × 每张卡。
  每次 `new int[length * 4]`：600px 宽卡约 9.6KB，10fps × 4 卡 × 6 次 ≈ 每秒 230 次分配、约 2.3MB/s 的短命对象。
  这些缓冲内容每帧都被完全覆写，没有理由反复分配（同类问题在 `GlassFeed` 的取样缓冲 P-2 里已经修过）。
- 证据：

```csharp
// src/Ui/GlassCapture.cs:708-711（每次调用分配）
        int length = horizontal ? width : height;
        int lines = horizontal ? height : width;
        int step = horizontal ? 4 : width * 4;
        var line = new int[length * 4];
```

- 建议：把 `line` 缓冲提升为 `GlassFeed.Target` / 调用方持有并按长度复用（或给 `BoxBlur` 一个
  `int[] scratch` 重载），`Grab` 内部也一样。

---

## W3-15 文本元素起点表在循环里被反复整体重算（`StringInfo.ParseCombiningCharacters`）

- 维度：D6
- 级别：P3
- 位置：src/Ui/TextCanvas.cs:469-481、src/Ui/TextCanvas.cs:500-516、src/Ui/TextCanvas.cs:1402、src/Ui/ParticleTextLayer.cs:999
- 触发：每次粒子播放 / 每次带隐藏字符的重绘 / 每次光标移动
- 后果：`SnapToTextElementStart` 内部对整个字符串跑一次 `StringInfo.ParseCombiningCharacters`（分配 `int[]`）；
  `SetHiddenChars` 在循环里对**每个下标**调它一次 ⇒ n 个变化字符就对同一段文本解析 n 次；
  `DrawRunWithHidden` 又对每个 run 每帧解析一次。文本 100 字符、20 个变化字符时，
  一次粒子播放会做 20 次全串解析（每次约 100 个 cluster），全部是重复劳动。
- 证据：

```csharp
// src/Ui/TextCanvas.cs:474-478（循环里逐个解析整串）
            foreach (int index in indices)
            {
                if (index < 0 || index >= _text.Length) continue;
                _hiddenChars.Add(SnapToTextElementStart(_text, index));
            }
// src/Ui/TextCanvas.cs:512（每次调用都重新解析）
        int[] starts = TextElementStarts(text);
```

- 建议：`SetHiddenChars` 先解析一次 `TextElementStarts(_text)`，再在这张表上做吸附；
  `DrawRunWithHidden` / `BuildHideSet` 同理，起点表按字符串缓存（或复用 `TextLayout` 里已有的行/元素信息）。

---

## 待复核（证据不足，未定级）

- `GlassRuntime.CaptureGlass` 的 2 秒看门狗（src/Ui/GlassRuntime.cs:304-313）：若 Dispatcher 被长时间占用
  导致回投迟迟不执行，`_glassBusy` 会在每次 `_glassBusy` 检查时被判超时并 Warn —— 理论上会每 2 秒一条
  "取样超过 2 秒未返回"，但实际采集早就完成了。需要一次"UI 线程卡住 >2s"的实测才能确认是否可达，
  暂不上报。
- `GlassFeed` / `DesktopAcrylicBackdrop` / `GlassRuntime._fallbackReason` / `GlassRuntimeState` 四处各自
  记录"是否降级"（src/Ui/GlassFeed.cs:110-139、src/Ui/GlassBackdrops.cs:122-153、src/Ui/GlassRuntime.cs:49）。
  代码注释已说明分工（熔断 → 底板冷却 → 状态单源），且 `ReportUnavailable` 会对所有卡同时标记，
  暂未找到"四处给出互相矛盾的可见结论"的具体路径；如需收敛，建议以 `GlassRuntimeState` 为准删掉
  `_fallbackReason` 的第二份时间线。留待复核。

---

## 覆盖说明

### 读过的文件（本卡清单 21 项，全部覆盖）

| 文件 | 行数 | 范围 |
| --- | --- | --- |
| src/Ui/OverlayWindow.xaml | 23 | 全文 |
| src/Ui/OverlayWindow.xaml.cs | 1218 | 全文 |
| src/Ui/OverlaySurface.cs | 1412 | 全文 |
| src/Ui/OverlayController.cs | 975 | 1-330、560-889 全文读；331-559、890-975 仅符号级 grep（`Safe`/`Start*`/`CreateSlot`/`RefreshVisibility`/`SaveSettings`） |
| src/Ui/GlassFeed.cs | 1272 | 全文 |
| src/Ui/GlassCapture.cs | 767 | 全文 |
| src/Ui/GlassBackdrop.cs | 540 | 全文 |
| src/Ui/GlassBackdrops.cs | 220 | 全文 |
| src/Ui/GlassRuntime.cs | 439 | 全文 |
| src/Ui/DesktopFrameSource.cs | 551 | 全文 |
| src/Ui/DesktopBackground.cs | 247 | 全文 |
| src/Ui/Screenshots.cs | 1228 | 1-450、950-1189 全文读；451-949（控件/对话框/取色器/站台样张组图）、1190-1228（`SavePng`）仅按成员清单 grep |
| src/Ui/RenderScheduler.cs | 394 | 全文 |
| src/Ui/CardLayoutCoordinator.cs | 565 | 全文 |
| src/Ui/ScreenGeometry.cs | 369 | 全文 |
| src/Ui/TextCanvas.cs | 1561 | 全文（1-300、300-559、560-889、890-1219、1219-1561 五段） |
| src/Ui/ParticleTextLayer.cs | 1180 | 1-105、940-1180 全文读；105-940（采样/目标分配/遮罩实现主体）按符号表 grep（77 个成员命中）定位并抽读关键段 |
| src/Ui/Contour/ContourExtractor.cs | 789 | 1-180、180-500 全文读；500-789（`Walk` 收尾 / scratch 归还）未逐行读 |
| src/Ui/Contour/ContourDecoration.cs | 469 | 全文 |
| src/Ui/Contour/ContourGeometryBuilder.cs | 318 | 全文 |
| src/Ui/Contour/ScalarGrid.cs | 202 | 全文 |

清单外为核对 D1/D2 而读的旁证（只读）：

- src/Ui/GlassRuntimeState.cs（全文）、src/Ui/CardFrame.cs（全文）、src/UiKit/CutCornerBorder.cs（全文）、
  src/UiKit/CardTextStyle.cs（全文）、src/UiKit/ParticleField.cs（1-209）、src/UiKit/CardParticleText.cs（1-90）、
  src/UiKit/ParticleTextSampler.cs（1-80）、src/UiKit/EndfieldVisuals.cs（1-37）、
  src/Contracts/Core/Settings.cs（62-76、400-460、700-740）、tools/check-empty-catches.ps1（全文）、
  tools/empty-catch-baseline.txt（1 行）。

### 跑过的命令与命中数（全部只读：grep / 读文件；未跑 build / selftest / screenshot）

- `wc -l` 本卡 21 个文件 → 14,739 行。
- `grep -rn "NormalizeGlassMode|NormalizeGlassSource|BlurRadius|BlurFps|GlassMode|GlassSource" src/` → 80 命中。
- `grep -rn "SetCommandInfo" src/` → 2 命中（1 定义 + 1 调用）。
- `grep -rn "ShadowInset|const double Margin|Margin = new Thickness" src/` → 40+ 命中（确认 14 / 10 / 20 三套口径）。
- `grep -rn "CutCornerBorder|CutSize" src/` → 仅 `CardHeader.cs:48-52,133` 一处使用（`CutSize=6`），
  与 `CardShapeGeometry.Build`（卡片轮廓）不是同一用途，**故不按 D1 上报**。
- `grep -rn "new FormattedText" src/` → 5 处；`grep -rn "TextOutline|BuildGeometry" src/` → 确认描边两套语义。
- `ops_grep "catch\s*\{\s*\}|catch\s*\{[^}]*return null;" src/Ui` → 1 命中（且是注释），
  即本卡清单内没有"体内真空"的 catch；W3-10 是"体内只有注释"的棘轮盲区。
- `grep -rn "毛玻璃|玻璃|粒子|等高线|Compat|ImageBrush|G-17|G-19" docs/review` → 99 命中，
  用于与 review-2.26.0 / review-2.44.2 去重（见每条 finding 的引用）。

### 未覆盖 / 未上报及原因

- `src/Ui/OverlayController.cs` 的 331-559（卡片创建 / 显隐 / 设置应用编排）与 890-975（退出）：
  属于 W1/W2 程序集边界与控制流范畴，本卡只读了与 `SetCommandInfo`、置顶调度、玻璃状态相关的段落。
- `src/Ui/Screenshots.cs` 的 451-949：离屏样张组图（控件墙 / 对话框 / 取色器 / 站台），
  与本卡五个维度无关，只确认了 `RenderTargetBitmap` 使用方式与 `PrimeContour`/`WaitForContours` 的等待机制。
- `src/Ui/ParticleTextLayer.cs` 105-940：采样 / 目标分配实现主体。已按符号表确认它与 UiKit 那套同源同构
  （W3-04 的证据即来自常量表与 `OnTick`/`AssignTargets`），未逐行核对每一处边界。
- `src/Ui/Contour/ContourExtractor.cs` 500-789：`Walk` 收尾与 scratch 归还。抽样看过
  `BuildGeometry` 的归还有序（先 `Freeze` 再 `ReleasePath`），未发现泄漏点，未逐行读。
- `Contour` 与 `CutCornerBorder`：核对后判定**不构成 D1**（切角几何的用途、参数语义、切角尺寸策略都不同），
  故不编造条目。
- `src/SelfTest.cs`、`src/Plugins/**`、`src/Cards/**`：不在本卡范围。

一句话覆盖口径：**全覆盖本卡清单的 21 个文件**（其中 4 个文件按上表注明的片段方式覆盖），
清单外只做了为定级所必需的旁证阅读。

---

## A.4 分册：settings-audit

### W4 设置窗 / 主题外观 / 热键 / 托盘 / 编辑器 / 动效 — 只读审阅

- 版本：MirrorpondHUD v2.49.9
- 审阅卡：t4（W4）
- 口径：`.tmp/audit/SCOPE.md`（六维判定 + §4 结果信封 + §3 定级）
- 只读：未修改任何 `src/` `docs/` `tests/` 文件；未执行 build / selftest / 截图

---

### W4-01 8 个滑块的可调范围窄于 `Settings.Normalize` 的合法区间，Load → Save 会静默改小已有配置
- 维度：D2
- 级别：P2
- 位置：`src/Ui/SettingsWindow.xaml:665`、`:699`、`:728`、`:740`、`:759`、`:869`、`:1190`、`:1508`；对照 `src/Contracts/Core/Settings.cs:49`、`:51`、`:52`、`:59`、`:60`、`:64`、`:84`、`:159`
- 触发：`settings.json` / 主题文件 / 外观包里某项取值落在「Normalize 合法但超出滑块区间」的区段（例如 `fontSize: 60`、`cornerRadius: 48`、`fixedWidth: 2000`），然后打开设置窗并点「保存并应用」。
- 后果：WPF `Slider.Value` 赋值会被强制夹到 `[Minimum, Maximum]`；`LoadUi` 把值灌进滑块即被夹掉，`ReadUiCore` 再按滑块当前值写回，用户配置被静默改小且状态行只显示「已保存并应用」。
- 证据：

  | 设置项 | 滑块区间（XAML） | Normalize 合法区间（Settings.cs） |
  | --- | --- | --- |
  | `Style.FontSize` | `Minimum="8" Maximum="48"`（:665） | `6, 96`（:49） |
  | `Style.IconScale` | `0.6–2.2`（:699） | `0.5, 3`（:64） |
  | `Style.Padding` | `2–40`（:728） | `0, 80`（:51） |
  | `Style.LineHeight` | `0–60`（:740） | `0, 120`（:52） |
  | `Style.OutlineThickness` | `0.4–6`（:759） | `0.2, 10`（:59） |
  | `Overlay.CornerRadius` | `0–30`（:869） | `0, 60`（:84） |
  | `Style.LoopDurationMs` | `600–10000`（:1190） | `600, 20000`（:159） |
  | `Style.FixedWidth` | `0–1600`（:1508） | `0, 4000`（:60） |

  ```csharp
  // src/Ui/SettingsWindow.Load.cs:85-86
  FontSizeSlider.Value = s.Style.FontSize;
  IconScaleSlider.Value = s.Style.IconScale;
  // src/Ui/SettingsWindow.Load.cs:566
  s.Style.FontSize = Math.Round(FontSizeSlider.Value);
  ```
- 建议：把 8 个滑块的 `Minimum`/`Maximum` 改成与 `Settings.Normalize` 相同的常量（或在 LoadUi 里检测被夹并写状态行说明），两边引用同一组共享常量而不是各写一遍字面量。

---

### W4-02 对齐下拉缺少渲染端支持的 `Justify`，主题文件里的合法值会被显示成「左对齐」并在保存时改写
- 维度：D2
- 级别：P2
- 位置：`src/Ui/SettingsWindow.xaml:713-718`、`src/Ui/SettingsWindow.Load.cs:258-265`、`:578`；渲染端 `src/Ui/OverlaySurface.cs:1382`、主题校验 `src/Core/ThemeFile.cs:670`、`:849`
- 触发：主题文件写 `textAlign: Justify`（`ThemeFile` 明确判为合法值），打开设置窗后点「保存并应用」。
- 后果：下拉只有 4 项（左 / 居中 / 右 / 跟随卡片），`AlignmentIndex` 对 `Justify` 落到默认 0，界面显示「左对齐」；`ReadUiCore` 写回 `Left`，合法配置被改成左对齐，用户无法从 UI 恢复。
- 证据：

  ```xml
  <!-- src/Ui/SettingsWindow.xaml:713-718 -->
  <ComboBox x:Name="AlignCombo" Grid.Column="1" Width="160" HorizontalAlignment="Left">
      <ComboBoxItem Content="左对齐" Tag="Left" />
      <ComboBoxItem Content="居中" Tag="Center" />
      <ComboBoxItem Content="右对齐" Tag="Right" />
      <ComboBoxItem Content="跟随卡片对齐方式" Tag="Card" />
  </ComboBox>
  ```
  ```csharp
  // src/Ui/SettingsWindow.Load.cs:258-265（Justify 无分支，落到 return 0）
  static int AlignmentIndex(string value)
  {
      string mode = Settings.NormalizeTextAlign(value);
      if (mode == "Center") return 1;
      if (mode == "Right") return 2;
      if (mode == "Card") return 3;
      return 0;
  }
  // src/Ui/OverlaySurface.cs:1382 —— 渲染端确实支持
  case "justify": return TextAlignment.Justify;
  ```
- 建议：在 `AlignCombo` 补一项 `Tag="Justify"` 并给 `AlignmentIndex` 加分支；或明确废弃 `Justify`（改 `NormalizeTextAlign` 与 `ThemeFile` 校验），二者取一。

---

### W4-03 外观包的窗口圆角令牌被 `UpdateFrameClip` 硬编码 22/21 覆盖，arknights / wuling 的 4px 硬边永不生效
- 维度：D2
- 级别：P2
- 位置：`src/Ui/SettingsWindow.xaml.cs:247`、`:257`；`src/Ui/SettingsAppearanceRuntime.cs:35`；`src/Core/SettingsAppearanceCatalog.cs:65`、`:110`；`src/Ui/SettingsWindow.xaml:15`、`:212`
- 触发：把「设置页外观」切到「明日方舟 · 硬边」或「武陵」。
- 后果：XAML 的 `WindowChrome.CornerRadius` 与 `WindowFrame.CornerRadius` 都绑 `SettingsWindowRadius`（已被运行时写成 4），但 `UpdateFrameClip` 在 `Loaded` / `SizeChanged` / 状态切换时把 `WindowFrame.CornerRadius` 覆盖成 22、把内容裁切写死 21。结果是边框按 22 画、chrome 按 4 算、内容按 21 裁，外观包承诺的硬边永远看不到。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.xaml.cs:245-257
  bool maximized = WindowState == WindowState.Maximized;
  WindowFrame.Margin = new Thickness(0);
  WindowFrame.CornerRadius = new CornerRadius(maximized ? 0 : 22);
  ...
  var clip = new RectangleGeometry(new Rect(0, 0, width, height), 21, 21);
  ```
  ```csharp
  // src/Ui/SettingsAppearanceRuntime.cs:35 —— 令牌确实被写成 4
  resources["SettingsWindowRadius"] = new CornerRadius(pack.WindowRadius);
  // src/Core/SettingsAppearanceCatalog.cs:65（arknights）/ :110（wuling）
  WindowRadius = 4,
  ```
- 建议：`UpdateFrameClip` 从资源读 `SettingsWindowRadius`（`TryFindResource`），裁切半径取同一值减 1，不要在代码里写字面量。

---

### W4-04 设备枚举失败的可见提示被随后一行 `StatusText.Text = ""` 无条件覆盖，提示永不显示
- 维度：D5
- 级别：P2
- 位置：`src/Ui/SettingsWindow.Load.cs:160-161`、`:201`
- 触发：`SettingsDeviceCatalog.DeviceEnumerationFailed == true`（PDH / DXGI 枚举失败）时打开设置窗。
- 后果：第 161 行写的「设备列表暂不可用：本次保存会保留原来的 GPU / 网卡选择。」在同一方法内被第 201 行的空串覆盖，用户完全看不到这条降级说明；后续只能靠日志排查，违反 AGENTS §5「失败必须可见」。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.Load.cs:159-161
  _devicesUnreliable = SettingsDeviceCatalog.DeviceEnumerationFailed;
  if (_devicesUnreliable)
      StatusText.Text = "设备列表暂不可用：本次保存会保留原来的 GPU / 网卡选择。";
  ...
  // src/Ui/SettingsWindow.Load.cs:201
  StatusText.Text = "";
  ```
- 建议：把 `StatusText.Text = ""` 提到设备枚举之前（或改成「仅在未被占用时清空」），保证降级原因留到用户可见的状态行。

---

### W4-05 字体下拉兜底仍选中 `Microsoft YaHei UI`，与 2.45.6 的旧默认迁移方向相反，保存会把旧字体写回
- 维度：D2
- 级别：P2
- 位置：`src/Ui/SettingsWindow.Appearance.cs:428-432`；`src/Contracts/Core/Settings.cs:56-58`；`src/Ui/SettingsWindow.Load.cs:564-565`
- 触发：`Style.FontFamily` 对应的字体在本机不存在（换机器、主题文件给了别的字体名、字体被卸载）。
- 后果：`Settings.Normalize` 明确把「微软雅黑 / Microsoft YaHei UI」判为必须迁移的旧默认并换成 `Noto Sans SC`；但设置窗的兜底链是「找不到 → Microsoft YaHei UI → 第一项」，选中后 `ReadUiCore` 直接写进 `Style.FontFamily` 并落盘。等于把刚迁移掉的旧默认重新写回配置，且与嵌入字体策略（OFL）冲突。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.Appearance.cs:428-432
  _selectedFont = fonts.FirstOrDefault(
                      f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase))
                  ?? fonts.FirstOrDefault(
                      f => string.Equals(f.Family, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase))
                  ?? fonts.FirstOrDefault();
  ```
  ```csharp
  // src/Contracts/Core/Settings.cs:56-58
  bool legacyDefault = string.Equals(font, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(font, "微软雅黑", StringComparison.OrdinalIgnoreCase);
  Style.FontFamily = string.IsNullOrWhiteSpace(font) || legacyDefault ? "Noto Sans SC" : font;
  ```
- 建议：兜底直接落到 `HudFont.DefaultName`（`Noto Sans SC`，列表里本就有第一项），删掉 `Microsoft YaHei UI` 这一跳。

---

### W4-06 设置窗用窗口级隐式样式复制了整份 `ComboBox` / `ComboBoxItem` 模板，与 `Theme.xaml` 同键样式并存且参数已发散
- 维度：D1
- 级别：P2
- 位置：`src/Ui/SettingsWindow.xaml:88-207`（注释自述）对照 `src/Ui/Theme.xaml:401-421`、`:423-501`
- 触发：任何设置页下拉被渲染。
- 后果：同一语义（设置页下拉外观）存在两套完整 `ControlTemplate`，且已经不一致——弹层圆角 6 vs 4、项内边距 `8,5` vs `9,6`、`PopupAnimation="Fade"` vs `"None"`、项高亮令牌 `HoverBg+SelectedBg` vs `SelectedBg+SelectedStrongBg`。改一处视觉要改两份，`HudDialog` 等其它窗口用的是 `Theme.xaml` 那套，设置窗与它们永久不同步。
- 证据：

  ```xml
  <!-- src/Ui/SettingsWindow.xaml:88-94（注释已承认有两套） -->
  <!-- 设置页有两套下拉——卡片区块用 UiKit.CardSelect（有 Fade 动效，但弹层底
       取自 Panel 令牌、带 alpha 所以透），设置页自身用 Theme.xaml 的原生样式（不透明但无
       动效）。这里用窗口级隐式样式接管设置页全部原生 ComboBox -->
  ```
  ```xml
  <!-- src/Ui/Theme.xaml:477 与 SettingsWindow.xaml:182 的直接冲突 -->
  <Popup x:Name="PART_Popup" ... PopupAnimation="None" ...>   <!-- Theme.xaml -->
  <Popup x:Name="PART_Popup" ... PopupAnimation="Fade" ...>   <!-- SettingsWindow.xaml -->
  ```
- 建议：把「不透明弹层 + Fade + 圆角 6」直接落到 `Theme.xaml` 的隐式 `ComboBox` 样式，删掉窗口里这 120 行副本。

---

### W4-07 切换主题 / 外观包 / 恢复默认都走整窗 `LoadUi`，每次重新枚举设备、重建字体视图与全部卡片编辑器
- 维度：D6
- 级别：P2
- 位置：`src/Ui/SettingsWindow.Theme.cs:129`、`:204`、`:339`；`src/Ui/SettingsWindow.Load.cs:151-162`、`:244-245`；`src/Ui/SettingsWindow.xaml.cs:121`
- 触发：在「外观」页选中任一主题、任一外观包，或点「还原默认」（每次 `SelectionChanged`）。
- 后果：`LoadUi` 是整窗重载入口，内部依次做 `SettingsDeviceCatalog.BeginDeviceEnumeration()` + GPU / 刷新率 / nvidia-smi / 网卡 / 磁盘 / 显示器 5 组枚举、`LoadFontsIntoUi`、`BuildCardHotkeyPanel`、`RebuildCardList`（每张卡新建 `CardEditor`）、`RenderThemePreview`（离屏 `OverlaySurface` + 2× `RenderTargetBitmap` 同步渲染）。切主题这种纯外观操作却带一轮设备枚举和离屏渲染，卡片多时可见卡顿。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.Theme.cs:126-131
  _applyingAppearance = true;
  try
  {
      LoadUi(next);                       // 整窗重载
      ThemeStatusText.Text = $"已套用外观包「{pack.Name}」，点“保存并应用”生效";
      MarkDirty();
  }
  ```
  ```csharp
  // src/Ui/SettingsWindow.Load.cs:151-162（每次整窗重载都会跑）
  SettingsDeviceCatalog.BeginDeviceEnumeration();
  FillGpuCombo(deviceGpuIndex);
  FillRefreshCombo(s.Behavior.RefreshMs);
  FillNvidiaCombo(s.Data.NvidiaIntervalMs);
  FillAdapterCombo(deviceAdapter);
  FillDrives(s.Data.DiskDrives);
  ```
- 建议：给外观/主题套用抽一个「只刷外观控件」的轻量入口（字体、排版、颜色、圆角），不重复设备枚举与卡片列表重建。

---

### W4-08 导航项模板写死几何（46 / 7 / 3），三个几何令牌只在另一套 recipe 里被消费
- 维度：D2
- 级别：P3
- 位置：`src/Ui/SettingsWindow.xaml:29`、`:30`、`:33`、`:38`；`src/Ui/Theme.xaml:60-62`、`:90`、`:99-100`；`src/Ui/SettingsAppearanceRuntime.cs:40-42`
- 触发：使用默认「终末地」外观包（`NavItemStyle = "SettingsNavItem"`，即窗口内联模板）时修改 `NavItemHeight` / `NavItemRadius` / `NavBarWidth`。
- 后果：运行时把三个令牌都写进资源，但 `SettingsNavItem` 模板写死 `Height="46"`、`CornerRadius="7"`、`Width="3"`，只有 `SettingsNavItemArknights` 读令牌。默认包下这三个令牌改了没有任何视觉变化，几何实际由 XAML 字面量决定。
- 证据：

  ```xml
  <!-- src/Ui/SettingsWindow.xaml:29-38 -->
  <Grid Height="46">
      <Border x:Name="HoverFill" ... CornerRadius="7" ... />
      <Border x:Name="Fill" ... CornerRadius="7" ... />
      <Border x:Name="Bar" Width="3" Height="24" CornerRadius="1.5" ... />
  ```
  ```xml
  <!-- src/Ui/Theme.xaml:90 / :99-100 —— 另一套 recipe 才读令牌 -->
  <Grid Height="{DynamicResource SettingsNavItemHeight}">
  <Border x:Name="Bar" Width="{DynamicResource SettingsNavBarWidth}" ...
  ```
- 建议：窗口内联模板改用 `{DynamicResource SettingsNavItemHeight}` / `SettingsNavItemRadius` / `SettingsNavBarWidth`，与 Arknights recipe 对齐。

---

### W4-09 `SettingsInnerRadius` 与 `SettingsNavItemRadius` 是无人消费的死令牌
- 维度：D4
- 级别：P3
- 位置：`src/Ui/SettingsAppearanceRuntime.cs:36`、`:38`；`src/Ui/Theme.xaml:56`、`:58`
- 触发：无（恒成立）。
- 后果：两个令牌每套外观包都会被写进 `Application.Resources`，但全仓 XAML / C# 无任何读取点（`grep` 只命中定义与写入）。属于「定义了但不生效」的假配置面：后续维护者会以为改它能改圆角。
- 证据：

  ```csharp
  // src/Ui/SettingsAppearanceRuntime.cs:36-38
  resources["SettingsInnerRadius"] = new CornerRadius(pack.InnerRadius);
  resources["SettingsNavItemRadius"] = new CornerRadius(pack.NavItemRadius);
  ```
  ```xml
  <!-- src/Ui/Theme.xaml:56、:58 —— 仅定义 -->
  <CornerRadius x:Key="SettingsInnerRadius">7</CornerRadius>
  <CornerRadius x:Key="SettingsNavItemRadius">7</CornerRadius>
  ```
- 建议：让 W4-08 的内联模板消费这两个令牌；若确定不做，则删除令牌与外观包字段，避免假配置面。

---

### W4-10 导航选中态文字色硬编码 `#1D1D1D`，同语义的 Arknights 模板却走 `AccentText` 令牌
- 维度：D2
- 级别：P3
- 位置：`src/Ui/SettingsWindow.xaml:48`；`src/Ui/Theme.xaml:8`、`:105-107`
- 触发：切换明暗或切换外观包后，选中导航项。
- 后果：同一语义（选中项文字色）存在两份取值：窗口模板写死 `#1D1D1D`、Arknights recipe 用 `AccentText`（暗色 `#111111`、Arknights 暗色 `#0B0B0C`）。违反 AGENTS §4「UI 颜色必须走令牌」，且外观包调整强调色对比时窗口模板不跟随。
- 证据：

  ```xml
  <!-- src/Ui/SettingsWindow.xaml:47-49 -->
  <Trigger Property="IsSelected" Value="True">
      <Setter Property="Foreground" Value="#1D1D1D" />
  </Trigger>
  ```
  ```xml
  <!-- src/Ui/Theme.xaml:105-107 -->
  <Trigger Property="IsSelected" Value="True">
      <Setter Property="Foreground" Value="{DynamicResource AccentText}" />
  </Trigger>
  ```
- 建议：改成 `{DynamicResource AccentText}`。

---

### W4-11 热键页提示「被其它程序占用时自动退到 Ctrl+Alt+原键」，实际只在无修饰键时才尝试回退
- 维度：D2
- 级别：P3
- 位置：`src/Ui/SettingsWindow.xaml:1602-1603`；`src/Ui/HotkeyRouter.cs:259-271`
- 触发：把某个全局热键设成 `Ctrl+F8` 这种**带修饰键**的组合，而该组合已被其它程序占用。
- 后果：`Bind` 的回退分支条件是 `combination.IndexOf('+') < 0`，所以带 `+` 的组合直接走失败路径、保留旧绑定。用户按提示期待的是「自动退到 Ctrl+Alt+Ctrl+F8（即不会发生）」，实际得到「注册失败，本次未生效」的气泡；文档承诺与行为不一致。
- 证据：

  ```csharp
  // src/Ui/HotkeyRouter.cs:259-271
  if (combination.IndexOf('+') < 0)
  {
      string fallback = $"Ctrl+Alt+{combination}";
      if (_manager.Register(action, fallback)) { ... result.FellBack = true; ... }
  }
  ```
  ```xml
  <!-- src/Ui/SettingsWindow.xaml:1602-1603 -->
  <TextBlock x:Name="HotkeyHint" ... Text="留空 = 不启用该热键。热键被其它程序占用时，程序会自动退到 Ctrl+Alt+原键 并记入日志。" />
  ```
- 建议：或把提示改成「无修饰键的组合被占用时自动退到 Ctrl+Alt+原键」，或对带修饰键的组合也实现回退（如换 `Shift` / `Win` 变体）。

---

### W4-12 `HotkeyManager.Detach` 与 `RemoveActionFromId` 是两份几乎逐行相同的「摘动作 + 注销 + 回收 id」实现
- 维度：D1
- 级别：P3
- 位置：`src/Ui/HotkeyManager.cs:235-263`、`:266-297`
- 触发：改键（`Register` 走 `RemoveActionFromId`）或清空热键（`Router` 走 `Detach`）。
- 后果：S-13 的 id 回收规则（注销成功才回池、失败记 Warn 且不复用、同步维护 `_idToKey` / `_keyToId`）被复制两份，仅差「是否先从 `_actionToId` 删除」。任何一处修正（例如注销失败的处理策略）都必须同步改两处，漏改就会出现 id 泄漏或表不一致。
- 证据：

  ```csharp
  // src/Ui/HotkeyManager.cs:245-262（RemoveActionFromId 尾部）
  if (UnregisterHotKey(_window.Handle, id)) ReleaseId(id);
  else Log.Warn($"注销热键失败（id={id}）err={Marshal.GetLastWin32Error()}，该 id 不复用");
  if (_idToKey.TryGetValue(id, out var key)) { _idToKey.Remove(id); _keyToId.Remove(key); }
  ```
  ```csharp
  // src/Ui/HotkeyManager.cs:279-296（Detach 尾部，同上逐行重复）
  if (UnregisterHotKey(_window.Handle, id)) ReleaseId(id);
  else Log.Warn($"注销热键失败（id={id}）err={Marshal.GetLastWin32Error()}，该 id 不复用");
  if (_idToKey.TryGetValue(id, out var key)) { _idToKey.Remove(id); _keyToId.Remove(key); }
  ```
- 建议：`Detach` 只负责从 `_actionToId` 摘除，然后调用 `RemoveActionFromId(action, id)`。

---

### W4-13 XAML 把 `CardHotkeyPanel` 放进「全局」热键组，靠运行时 `MoveCardHotkeyPanelOutOfGlobalGroup` 再搬出来
- 维度：D3
- 级别：P3
- 位置：`src/Ui/SettingsWindow.xaml:1599-1600`；`src/Ui/SettingsWindow.Hotkeys.cs:28`、`:137-160`；`src/Ui/SettingsWindow.Sections.cs:30-80`
- 触发：每次打开/重载设置窗（`BuildCardHotkeyPanel`）。
- 后果：XAML 里面板是「全局」分组的最后一个子元素；`BuildCollapsibleSections` 先把它连同标题一起包进 `Expander`，随后 `BuildCardHotkeyPanel` 沿逻辑树上溯找到那个 `Expander`，把面板从它的 `Content` 里摘出来插到页面级。属于「XAML 结构与期望结构不符，用运行时代码补偿」的遗留写法，多一次树搬迁、依赖父容器形状，且重复调用时上溯必然失败（此时是空转）。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.Hotkeys.cs:139-158
  if (CardHotkeyPanel.Parent is not Panel body) return;
  Expander global = null;
  DependencyObject current = body;
  while (current is not null) { if (current is Expander expander) { global = expander; break; } ... }
  body.Children.Remove(CardHotkeyPanel);
  host.Children.Insert(index + 1, CardHotkeyPanel);
  ```
- 建议：把 `<StackPanel x:Name="CardHotkeyPanel" />` 直接写在热键页 `StackPanel` 的「全局」分组之后，删掉 `MoveCardHotkeyPanelOutOfGlobalGroup`。

---

### W4-14 `NormalizeGlassMode` / `NormalizeGlassSource` 在运行期保留 6+ 个旧别名，而 v6→v7 迁移早已在 `SettingsLoader` 完成
- 维度：D3
- 级别：P3
- 位置：`src/Contracts/Core/Settings.cs:410-451`；`src/Core/SettingsLoader.cs:95-121`
- 触发：任何一次 `Settings.Normalize`（每次加载与每次保存）。
- 后果：`dwm` / `acrylic` / `desktop` / `multiwindow` / `multi-window` / `printwindow` / `compatible` / `dxgi` / `dup` / `gdi` / `bitblt` 这批旧值/别名仍在运行期归一化里常驻，但 Schema 迁移在 `MigrateV6ToV7` 中已经把旧值转成新值。按 AGENTS §1「不为旧版配置做兼容垫片」与 §12「不得再引入旧 mode」，这层垫片已无必要。
- 证据：

  ```csharp
  // src/Contracts/Core/Settings.cs:414-426
  case "desktopfeed": case "desktop-feed": case "dwm": case "acrylic":
  case "desktop": case "multiwindow": case "multi-window":
      return "DesktopFeed";
  ```
  ```csharp
  // src/Core/SettingsLoader.cs:105 —— 迁移阶段已经归一
  style["GlassMode"] = Settings.NormalizeGlassMode(oldMode);
  ```
- 建议：运行期只保留 3 个规范值（未知值回落 `System`），把别名表移进 `SettingsLoader` 的迁移分支。

---

### W4-15 `SettingsWindow.Endfield.cs` 的「页脚模板」注释被留在了无关的一行方法上
- 维度：D3
- 级别：P3
- 位置：`src/Ui/SettingsWindow.Endfield.cs:73-76`、`:78-83`
- 触发：阅读维护该文件。
- 后果：`/// <summary>页脚模板只在「编号与页脚」开启时有意义，关闭时整行收起…</summary>` 现在挂在 `ScrollbarStyleChanged`（滚动条样式事件）上，真正实现该行为的 `UpdateEndfieldUiState` 在其下方且无注释。属拆分重构后遗留的注释错位，会误导后续改动。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.Endfield.cs:73-76
  /// <summary>页脚模板只在「编号与页脚」开启时有意义，关闭时整行收起，保持设置页干净。</summary>
  void ScrollbarStyleChanged(object sender, SelectionChangedEventArgs e) => UiChanged();
  void BracketStyleChanged(object sender, SelectionChangedEventArgs e) => UiChanged();
  ```
- 建议：把该 summary 移到 `UpdateEndfieldUiState`（:78）上，两个单行处理器各自加一句或去掉注释位。

---

### W4-16 死代码：`EditorOf` 无调用者；`AcrylicCheck.IsEnabled = true` 是恒真死语句
- 维度：D4
- 级别：P3
- 位置：`src/Ui/SettingsWindow.Cards.cs:679-684`；`src/Ui/SettingsWindow.Load.cs:74`
- 触发：无（恒成立）。
- 后果：`EditorOf` 全仓零引用（其余事件处理器都就地写 `Tag as CardEditor` / `DataContext as CardEditor`）；`AcrylicCheck.IsEnabled = true` 只在装载时赋真值，全仓没有任何一处把它置假，属历史「不支持毛玻璃时禁用复选框」逻辑的残留。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.Cards.cs:679-684
  static CardEditor EditorOf(object sender)
  {
      var element = sender as FrameworkElement;
      if (element is null) return null;
      return element.Tag as CardEditor ?? element.DataContext as CardEditor;
  }
  ```
  ```csharp
  // src/Ui/SettingsWindow.Load.cs:74
  AcrylicCheck.IsEnabled = true;
  ```
- 建议：删除 `EditorOf`；删除 `AcrylicCheck.IsEnabled = true`（XAML 默认即可用）。

---

### W4-17 `ShellIcons.ClearCache()` 无任何调用者，文档承诺的「换文件后清缓存」入口不存在
- 维度：D4
- 级别：P3
- 位置：`src/Ui/ShellIcons.cs:21`、`:97-104`
- 触发：同一路径的文件被替换（重新生成截图、覆盖同名文件）后，文件列表 / 中转站仍显示旧缩略图。
- 后果：类注释写「缓存有上限；同一路径换文件后缩略图可能旧，需要时调 `ClearCache`」，但 `src/` 与 `tests/` 中除定义处外无任何调用（`grep ClearCache` 仅命中该文件第 21 行文档与第 97 行定义）。缩略图缓存上限 128 条且用完整路径做 key，过期图只能等整表被清空才会失效。
- 证据：

  ```csharp
  // src/Ui/ShellIcons.cs:97-104
  public static void ClearCache()
  {
      lock (Gate) { Icons.Clear(); Thumbnails.Clear(); }
  }
  ```
- 建议：明确接入点（文件列表刷新 / 中转站切换目录时清一次），或删掉该方法与注释里的承诺。

---

### W4-18 `TrayIcon.IsLightTaskbar()` 读注册表失败时返回 `true`（按浅色处理），与注释「按深色处理」相反
- 维度：D5
- 级别：P3
- 位置：`src/Ui/TrayIcon.cs:466-483`
- 触发：`SystemUsesLightTheme` 读取失败 / 无权限 / 键不存在。
- 后果：方法语义是「是否浅色任务栏」，失败 `return true` 即按浅色选图标（`assets/MirrorpondHUDLogoDeepYellow.ico`）；注释却写「读不到系统主题时仍按深色处理」，而深色分支用的是 `assets/logo-light.ico`。失败路径因此会选到与注释相反、且在暗色任务栏上对比度更差的图标。
- 证据：

  ```csharp
  // src/Ui/TrayIcon.cs:477-482
  catch (Exception ex)
  {
      // X-9：读不到系统主题时仍按深色任务栏处理，但要把原因记下来。
      Log.Warn($"读取任务栏明暗主题失败，按深色处理: {ex.Message}");
  }
  return true;
  ```
- 建议：失败时 `return false`（与注释一致，用浅色线稿图标），或改注释与日志文案为「按浅色处理」。

---

### W4-19 预览底色 `#0B1020` 在 6 处各写一份字面量
- 维度：D2
- 级别：P3
- 位置：`src/Ui/SettingsWindow.xaml.cs:67`、`:91`；`src/Ui/SettingsWindow.Theme.cs:476`；`src/Contracts/Core/Settings.cs:106`、`:974`；`src/Ui/Theme.xaml:30`
- 触发：改默认预览底色，或「重置」按钮 / 非法值回落。
- 后果：同一外观常量有 6 份独立副本，改一处不会同步其余；`Theme.xaml:30` 的 `PreviewBg` 画刷与 `Settings` 默认值之间也没有任何引用关系。属「同一默认值多处硬编码」的典型不一致源。
- 证据：

  ```csharp
  // src/Ui/SettingsWindow.xaml.cs:66-67
  /// <summary>主题缩略图的衬底色；和明暗主题分开保存，切明暗时保留用户选择。</summary>
  string _previewBg = "#0B1020";
  // src/Ui/SettingsWindow.Theme.cs:476
  void ResetThemePreviewBgClick(object sender, RoutedEventArgs e) => ThemePreviewBgBox.Text = "#0B1020";
  ```
- 建议：在 `Settings` 或 `ThemeTokens` 里定义一个 `DefaultPreviewBg` 常量，其余位置引用它；`Theme.xaml` 的 `PreviewBg` 画刷值保持同步并加注引用出处。

---

### W4-20 「减少动效」不约束启动打字动画，`OverlayIntro` 完全不看 `CardMotion.Enabled`
- 维度：D2
- 级别：P3
- 位置：`src/Ui/OverlayIntro.cs:79-96`；`src/Ui/CardMotion.cs:29`、`:151`；提示文案 `src/Ui/SettingsWindow.xaml:1090-1091`
- 触发：勾选「减少动效」（无障碍 / 远程桌面场景）且「启动时播放打字动画」保持开启。
- 后果：`CardMotion` 的 `Enabled` 已被 `ReduceMotion` 一票否决，设置窗动效（`SettingsMotion`）也遵守它，但 `OverlayIntro.Begin` 只判断「粒子互斥」与 `IntroEnabled`，逐字 / 退格动画照播。同一个无障碍开关在不同动效子系统里待遇不一致。
- 证据：

  ```csharp
  // src/Ui/OverlayIntro.cs:90-96
  _card = FirstLiveCard();
  if (_card is null || !settings.Behavior.IntroEnabled)
  {
      _phase = Phase.Live;
      _renderNow();
      return;
  }
  // —— 全段没有 CardMotion.Enabled / ReduceMotion 判断
  ```
  ```csharp
  // src/Ui/CardMotion.cs:29
  public static bool Enabled => !_captureDisabled && _userEnabled && _profile != "Off";
  ```
- 建议：`Begin` 里加一条 `|| !CardMotion.Enabled`（或 `settings.Behavior.ReduceMotion`）直接落 `Phase.Live`。

---

### W4-21 硬编码字号 / 颜色清单（AGENTS §10「UI 颜色、字号必须走令牌」）
- 维度：D2
- 级别：P3
- 位置：`src/Ui/SettingsWindow.xaml`（共 28 处 `FontSize` 字面量 + 1 处颜色字面量 + 3 处渐变字面量）
- 触发：无（静态）。
- 后果：`Theme.xaml` 只给 `TextBlock` / `Button` / `TextBox` 等隐式样式定义了 `FontSize=13` 基线，没有字号令牌；窗口内逐元素写字面量，字号体系无法随外观包调整，改动要逐处搜替。颜色部分 `#1D1D1D` 已在 W4-10 单列，渐变三处是 `OpacityMask` 的黑/透明，属可接受例外。
- 证据：

  ```
  字号（settings 窗口）：10（:237 版本号）、11（:412 摘要徽标）、12（:1345 AcrylicHint）、
  13（:10 窗口基线、:291、:397）、14（:233、:250/:257/:264/:271/:278 导航 5 项、:315、:320、
  :368、:422、:428、:434、:648）、15（:249/:256/:263/:270/:277 导航图标 5 项、:289、:360）、
  16（:406 卡片图标）、22（:235 品牌 HUD）
  颜色：:48 `Foreground="#1D1D1D"`（见 W4-10）
  渐变：:1616-1618 `#00000000` / `#FF000000` / `#FF000000`（OpacityMask，可接受）
  ```
- 建议：至少把重复度最高的 `13/14/15/16` 抽成窗口级 `x:Static` 或 `sys:Double` 令牌（与 `SettingsNavItemHeight` 同类做法），一处定义多处引用。

---

### W4-22 `CardEditor.HeaderCorner` 把卡片顶部圆角写死 8，未走 `SettingsCardRadius` 令牌
- 维度：D2
- 级别：P3
- 位置：`src/Ui/CardEditor.cs:272-274`；`src/Ui/SettingsWindow.xaml:387`；`src/Ui/SettingsAppearanceRuntime.cs:37`
- 触发：把设置页外观切到 `arknights`（`CardRadius = 2`）。
- 后果：卡片外层 `Border` 用 `{DynamicResource SettingsCardRadius}`（变 2），标题栏 `CornerRadius="{Binding HeaderCorner}"` 来自代码写死的 8。展开态下标题栏 8px 圆角贴 2px 圆角外框，四角出现露底缝隙 / 尖角错位。
- 证据：

  ```csharp
  // src/Ui/CardEditor.cs:272-274
  public CornerRadius HeaderCorner => _expanded
              ? new CornerRadius(8, 8, 0, 0)
              : new CornerRadius(8);
  ```
  ```xml
  <!-- src/Ui/SettingsWindow.xaml:387 -->
  BorderThickness="1" CornerRadius="{DynamicResource SettingsCardRadius}" Margin="0,0,0,10">
  ```
- 建议：`HeaderCorner` 从 `Application.Current.TryFindResource("SettingsCardRadius")` 取半径派生，或在 XAML 侧用模板 + 令牌计算。

---

## 覆盖说明

### 读过的文件（全文）
| 文件 | 行数 | 说明 |
| --- | --- | --- |
| `src/Ui/SettingsWindow.xaml` | 1637 | 全文（1–1637，分 4 段） |
| `src/Ui/SettingsWindow.xaml.cs` | 808 | 全文 |
| `src/Ui/SettingsWindow.Load.cs` | 859 | 全文 |
| `src/Ui/SettingsWindow.Cards.cs` | 685 | 全文 |
| `src/Ui/SettingsWindow.Appearance.cs` | 634 | 全文 |
| `src/Ui/SettingsWindow.Theme.cs` | 526 | 全文 |
| `src/Ui/SettingsWindow.Save.cs` | 298 | 全文 |
| `src/Ui/SettingsWindow.Hotkeys.cs` | 214 | 全文（含 200–214 的卡片热键清空） |
| `src/Ui/SettingsApplier.cs` | 534 | 全文 |
| `src/Ui/SettingsMotion.cs` | 511 | 全文 |
| `src/Ui/Theme.xaml` | 796 | 全文 |
| `src/Ui/HotkeyManager.cs` | 394 | 全文 |
| `src/Ui/HotkeyRouter.cs` | 370 | 全文 |
| `src/Ui/TrayIcon.cs` | 501 | 全文 |
| `src/Ui/ShellIcons.cs` | 336 | 全文 |
| `src/Ui/CommandLineMode.cs` | 234 | 全文 |
| `src/Ui/CardEditor.cs` | 374 | 全文 |
| `src/Ui/CardMotion.cs` | 174 | 全文 |
| `src/Ui/OverlayIntro.cs` | 237 | 全文 |

### 读过的文件（清单外、为交叉核对而读）
| 文件 | 范围 | 目的 |
| --- | --- | --- |
| `src/Ui/SettingsWindow.Sections.cs` | 全文 97 | 折叠分组包装（W4-07 / W4-13 的链路） |
| `src/Ui/SettingsWindow.Sources.cs` | 全文 78 | 设备下拉填充（W4-04 / W4-07） |
| `src/Ui/SettingsWindow.Behavior.cs` | 全文 117 | 位置 / 光标取值（对齐与钳制核对） |
| `src/Ui/SettingsWindow.Endfield.cs` | 全文 84 | M2–M8 开关与滚动条/角括号（W4-15） |
| `src/Core/SettingsAppearanceCatalog.cs` | 1–130 | 外观包几何字段取值（W4-03 / W4-08） |
| `src/Ui/SettingsAppearanceRuntime.cs` | 1–58 | 令牌写入点（W4-03 / W4-09） |
| `src/Contracts/Core/Settings.cs` | 30–240、400–470、890–970 | Normalize 钳制区间 / GlassMode 别名 / CLI 区间 / 字段默认值 |
| `src/Core/SettingsLoader.cs` | 95–134 | v6→v7 迁移（W4-14） |
| `src/Ui/CardEditor.cs` | 1–200、201–374 | 同上 |

### 跑过的命令与统计
- `ops_grep`：`ScrollbarStyleChanged|BracketStyleChanged|ClearCardHotkeyClick|ScrollbarStyle|BracketStyle` → 16 命中（确认处理器与读写均存在，非死代码）
- `ops_grep`：`EditorOf` → 1 命中（仅定义，W4-16）
- `ops_grep`：`AcrylicCheck.IsEnabled` → 1 命中（仅赋真值，W4-16）
- `ops_grep`：`SettingsNavItemRadius|SettingsNavItemHeight|SettingsNavBarWidth|SettingsWindowRadius|SettingsInnerRadius|SettingsDividerMargin|SettingsNavWidth` → 确认 `SettingsNavItemRadius` / `SettingsInnerRadius` 无消费者（W4-09）
- `ops_grep`：`ClearCache|ShellIcons\.` → 11 命中，无 `ClearCache` 调用者（W4-17）
- `ops_grep`：`NormalizeGlassMode|NormalizeGlassSource` → 15 命中（W4-14）
- `ops_grep`：`Justify` → 30 命中，确认渲染端与主题校验都接受该值（W4-02）
- `ops_grep`：`ClampLogged\("Style\.…` → 取到 Settings.cs 真实钳制行号 49/51/52/59/60/64/84/145/159（W4-01）
- `ops_grep`：`Microsoft YaHei UI|legacyDefault` → 22 命中，界定写回路径只有 `SettingsWindow.Appearance.cs:431`（W4-05）
- `ops_grep`：`BuildDialog|FrameIntervalMs|IsPresentInTray|CloseForShutdown|AddFailed` → 均有用例，未计入死代码
- `ops_grep`：`FontSize=|Foreground="#…|Background="#…|Color="#…`（`src/Ui/SettingsWindow.xaml`）→ 31 命中（W4-21）
- 事件处理器反查：从 XAML 提取全部 `Click/SelectionChanged/TextChanged/ValueChanged/Checked/Unchecked/Preview*/Drag*/Drop/SizeChanged` 处理器名逐个比对代码侧定义——全部存在，未发现「XAML 指向不存在方法」或「方法无人引用」的死处理器。

### 未覆盖部分与原因
- `.xaml` 的运行时视觉呈现（圆角缝隙、字号观感、弹层动画）**未实测**：按 SCOPE §0 不跑 `--screenshot*`（build 与单实例门禁由 Lead 独占）。W4-03 / W4-08 / W4-22 的「视觉后果」由代码路径推导，理论上需截图确认。
- `CardMotion` 的逐帧渲染、`TextCanvas` 粒子、`GlassFeed` 取图不在本卡范围（属其它卡），只核对了与本卡设置项的一致性。
- `docs/` 与 `docs/review/` 历史报告**未通读**：仅按 SCOPE §2.4 的口径，未把历史已登记条目重复计入；本卡 22 条均为本次新证据（历史已修项如 `NIN_SELECT` 常量已确认修好，未上报）。
- `src/Ui/SettingsWindow.Sections.cs` 的 `GroupSections` 递归打包只做了静态阅读，未覆盖「任意新增 SectionTitle 组合」的边界。

### 覆盖口径
- **全覆盖本卡清单**（19 个文件全文），另加 5 个清单外相关 partial / 目录文件用于交叉核对。

---

## A.5 分册：uikit-audit

### W5 · UiKit 控件库 / 媒体 / 音频 审阅（MirrorpondHUD v2.49.9）

> 只读审阅产出，供 Lead 去重、定级与交叉复核。口径见 `.tmp/audit/SCOPE.md`。
> 侧重点：D1 重复造轮子（本卡重点）、D2 一致性与令牌、D5 媒体/音频生命周期、D6 渲染热路径。
> 硬性排除：UiKit 中尚无生产实现的公共 API 视为后续开发预留，不作 D4 上报（判定与清单见 §覆盖说明）。

发现总数：13 条（P2：7 条，P3：6 条）。**未发现 P0 / P1**。

---

## 一、D1 重复造轮子

### W5-01 四角 L 括号有两套绘制实现，Chat 形态的臂长 / 线宽 / 透明度还各不一样
- 维度：D1
- 级别：P2
- 位置：src/UiKit/CornerBrackets.cs:41，src/UiKit/CornerBrackets.cs:93，src/UiKit/CliUi.cs:255
- 触发：任何卡片走「AI 对话」角括号形态（`StyleSettings.BracketStyle = "Chat"`）时。
- 后果：`CornerBrackets` 已经有 `ChatStyle` 开关专门负责"长横短竖"（26/18/1.6），但 `CliEntryPanel` 不挂这个控件，自己在 `OnRender` 里又画了一套四角括号（22/16/1.4 + 固定 alpha 150）。同一份设计稿的两处实现已经分叉：命令行卡的对话括号比媒体/状态行的括号短 4px、粗 0.2px、还多一层 alpha 压暗。改一次视觉规范要改两个文件；漏改一处就是"两张卡的对话括号长得不一样"。
- 证据：
```csharp
// src/UiKit/CornerBrackets.cs:41-62（控件版，Chat 形态参数在这里）
public bool ChatStyle { ... if (value) { _horizontalArm = 26; _verticalArm = 18; _thickness = 1.6; } ... }

// src/UiKit/CliUi.cs:264-270（手绘版，同一形态的另一套参数）
const double inset = 4;
const double hArm = 22;
const double vArm = 16;
var brush = new SolidColorBrush(Color.FromArgb(150, _foreground.R, _foreground.G, _foreground.B));
var pen = new Pen(brush, 1.4);
```
- 建议：`CliEntryPanel` 改为在自身上叠一个 `CornerBrackets { ChatStyle = true, IsHitTestVisible = false }`，删掉 `OnRender` 里的 8 条 `DrawLine`。

### W5-02 颜色工具函数存在 3 套 `WithAlpha`、3 套 `Blend`、2 套 `Hex`、3 套画刷工厂
- 维度：D1
- 级别：P2
- 位置：src/Contracts/Ui/ThemeTokens.cs:77，src/UiKit/CliUi.cs:26，src/UiKit/CardButton.cs:361，src/UiKit/CardButton.cs:345，src/UiKit/CardDropOverlay.cs:86，src/UiKit/CardOverlayControls.cs:282，src/UiKit/CardTemplates.cs:66，src/UiKit/CardOverlayControls.cs:291，src/UiKit/CliUi.cs:42，src/UiKit/CardChartControls.cs:23，src/UiKit/Media/CardMediaView.cs:274
- 触发：每次换肤 / 每次重绘都会走到其中一条。
- 后果：同一语义（给颜色加 alpha、两色混合、颜色转 hex、按颜色取冻结画刷）各有 2–3 份独立实现，且行为已经不完全一致：`CardPalette.Brush` 有 512 项缓存，`ChartDraw.Brush` 每次 `new`，`CardMediaView.Solid` 也每次 `new`。审计/重构时要同时核对 11 处；新增控件时按就近复制，继续扩散（本次已在 4 个文件里各发现一处新的 `Blend`）。
- 证据：
```csharp
// 三份 WithAlpha：Contracts/ThemeTokens.cs:77、UiKit/CliUi.cs:26、UiKit/CardButton.cs:361
public static Color WithAlpha(Color color, double alpha)
{
    byte a = (byte)Math.Round(Math.Max(0.0, Math.Min(1.0, alpha)) * 255.0);
    return Color.FromArgb(a, color.R, color.G, color.B);
}

// 两份 Hex（同一程序集内，字面完全相同）
// CardTemplates.cs:66 与 CardOverlayControls.cs:291
public static string Hex(Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

// 三份画刷工厂：CardPalette.Brush（带缓存，CliUi.cs:42） / ChartDraw.Brush（CardChartControls.cs:25） / CardMediaView.Solid（274）
var brush = new SolidColorBrush(color);
brush.Freeze();
```
- 建议：`WithAlpha`/`Blend`/`Hex` 只保留 Contracts 里的一份（`ThemeResolver.WithAlpha` + 新增 `ThemeColor.Blend/Hex`），`ChartDraw.Brush` 与 `CardMediaView.Solid` 改调 `CardPalette.Brush`。

### W5-03 仪表（CardGauge）与圆环（CardProgressRing）各写一套弧线绘制与比例计算，且仪表不吃形态令牌
- 维度：D1
- 级别：P2
- 位置：src/UiKit/CardDataControls.cs:469，src/UiKit/CardDataControls.cs:476，src/UiKit/CardDataControls.cs:683，src/UiKit/CardDataControls.cs:809
- 触发：数据仪表卡 / 配额环同时显示；或用户把全局 `ProgressShape` / `RingShape` 设成 Square / Segmented。
- 后果：两处 `Ratio()` 字面相同，两处 `DrawArc`（一个 static、一个带 cap 参数）各自维护；`CardGauge` 的画笔端头硬编码 `PenLineCap.Round`，完全无视 `CardMeterShape`，于是同一张卡片里"环是分段直角、仪表弧是圆头"，形态令牌只覆盖了 3/4 的进度类控件（`CardProgressBar`、`CardProgressRing`、`CardInlineRing` 都吃令牌）。
- 证据：
```csharp
// src/UiKit/CardDataControls.cs:496-501（CardGauge.DrawArc，端头写死 Round）
var pen = new Pen(brush, thickness)
{
    StartLineCap = PenLineCap.Round,
    EndLineCap = PenLineCap.Round
};

// src/UiKit/CardDataControls.cs:829-834（CardProgressRing.DrawArc，吃 cap 参数）
var pen = new Pen(brush, thickness) { StartLineCap = cap, EndLineCap = cap };

// 两处 Ratio()：469-474 与 683-688，实现字面一致
```
- 建议：抽 `CardMeterShape` 感知的共享 `ArcRenderer`（一个 `DrawArc(dc, center, radius, start, sweep, thickness, brush, cap)`），`CardGauge` 增加 `Shape` 并复用 `CardProgressRing.ResolveShape` 的优先级解析。

### W5-04 `ParseStretch`（Fit → WPF Stretch）在媒体视图与视频窗各一份
- 维度：D1
- 级别：P3
- 位置：src/UiKit/Media/CardMediaView.cs:1348，src/UiKit/Media/VideoWindow.cs:554
- 触发：每次设置 `MediaSettings.Fit` 变化。
- 后果：同一套 4 分支映射维护两份，且 `MediaSettings.NormalizeFit` 已经提供唯一归一化入口——一旦新增 Fit 取值（例如 "Tile"），只改一处就会出现"图片按新规则、子窗视频按旧规则"的画面差异。
- 证据：
```csharp
// 两处完全同构：CardMediaView.cs:1348-1357 与 VideoWindow.cs:554-563
static Stretch ParseStretch(string fit)
{
    switch (MediaSettings.NormalizeFit(fit))
    {
        case "Cover": return Stretch.UniformToFill;
        case "Fill": return Stretch.Fill;
        case "None": return Stretch.None;
        default: return Stretch.Uniform;
    }
}
```
- 建议：移到 `MediaSettings.ParseStretch(Fit)`（或 UiKit 内 `MediaFit.ToStretch`），两处调用。

---

## 二、D2 前后不一致

### W5-05 同一状态色语义在四套实现里取到四种颜色（Success 有的绿、有的蓝；Toast 干脆硬编码）
- 维度：D2
- 级别：P2
- 位置：src/UiKit/CardStatus.cs:219，src/UiKit/CardDataControls.cs:1386，src/UiKit/CardOverlayControls.cs:1248，src/UiKit/CardTreeTimeline.cs:581
- 触发：任何一处显示"成功 / 警告"语义：状态行、徽标 / 标签 / 指标块 / 仪表 / 圆环、Toast、时间线圆点。
- 后果：用户在同一张卡片上能看到"成功"是绿色（状态行）但不也可能是强调蓝（徽标），"警告"是黄色（状态行）但在徽标里是纯前景白、在 Toast 里是硬编码 `#D29922`、在时间线里是 85% 前景色。主题文件里配置的 `success` / `warning` 令牌只有 `CardStatus` 一家真正读取，其余三套要么把 Success 归到 Accent，要么绕过令牌。
- 证据：
```csharp
// A. CardStatus.cs:219-226（读 tokens）
case CardStatusKind.Success: _icon.Text = "✓"; _icon.Foreground = CardPalette.Brush(_tokens.Success); break;
case CardStatusKind.Warning: _icon.Text = "!"; _icon.Foreground = CardPalette.Brush(_tokens.Warning); break;

// B. CardDataControls.cs:1390-1395（Success→Accent，Warning→前景色）
case CardBadgeTone.Info: case CardBadgeTone.Success: case CardBadgeTone.Accent: return tokens.Accent;
case CardBadgeTone.Warning: return foreground;

// C. CardOverlayControls.cs:1252-1255（硬编码，完全不吃令牌）
case CardToastTone.Success: return Color.FromRgb(0x3F, 0xB9, 0x50);
case CardToastTone.Warning: return Color.FromRgb(0xD2, 0x99, 0x22);

// D. CardTreeTimeline.cs:589-593（Success→Accent，Warning→0.85 前景）
case CardTimelineTone.Success: return _tokens.Accent;
case CardTimelineTone.Warning: return ThemeResolver.WithAlpha(_foreground, 0.85);
```
- 建议：只保留 `CardDataStyle.ToneColor` 一份映射并按 `tokens.Success/Warning` 取值；`CardToast.ToneColor`、`CardTimelineItem.ToneColor` 改为转调它。

### W5-06 两套颜色输入校验规则：表单取色器要求 `#`，系统取色器允许省略 `#`
- 维度：D2
- 级别：P2
- 位置：src/UiKit/CardFormControls.cs:655，src/UiKit/CliUi.cs:20，src/Contracts/Core/ColorCode.cs:15，src/UiKit/HudColorPicker.cs:797
- 触发：在卡片设置表单（`CardColorPicker`）与设置窗「取色」（`HudColorPicker`）里输入同一个颜色串。
- 后果：`ColorCode` 是文档声明的"颜色字符串唯一解析入口"（要求 `#` 且长度 7/9），但 `ColorPickerMath.TryParseHex` 允许省略 `#`、只接受 6 位。于是 `FF2F6FEB` 在系统取色器里被当成 `#FF2F6E`（把前 6 位当 RGB 截断），在表单取色器里直接判非法红框——同一个应用对同一输入给两种结论。另外 `HudColorPicker.FallbackColor = "#2F6FEB"` 与 `ThemeResolver.DefaultAccent = "#2F6FEB"` 是同一常量两处定义（`:23` / ThemeTokens.cs:41）。
- 证据：
```csharp
// Contracts/Core/ColorCode.cs:22-24（唯一入口：必须带 #，长度 7 或 9）
if (text.Length != 7 && text.Length != 9) return false;
if (text[0] != '#') return false;

// UiKit/HudColorPicker.cs:800-803（另一套：可省 #，只认 6 位）
if (value.StartsWith("#", StringComparison.Ordinal)) value = value.Substring(1);
if (value.Length != 6) return false;
if (!int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)) return false;
```
- 建议：`TryParseHex` 改为先 `ColorCode.TryParse`，失败再走"省略 # 的 6 位"补充分支，并在成功后统一输出 `#RRGGBB`；`FallbackColor` 改为引用 `ThemeResolver.DefaultAccent`。

### W5-07 兜底前景色 `#E6EDF3` 复制 30 处，且与 `ThemeResolver` 的默认前景（纯白）不是同一个值
- 维度：D2
- 级别：P3
- 位置：src/UiKit/CliUi.cs:20（`CardPalette.TryColor` 的调用方约定），src/UiKit/CardStatus.cs:102，src/UiKit/CardHeader.cs:115，src/UiKit/CardDataControls.cs:104 等（UiKit 内 30 处、全仓 54 处）；对照 src/Contracts/Ui/ThemeTokens.cs:60
- 触发：`StyleSettings.Foreground` 为空 / 非法。
- 后果：控件自己画的文字用 `#E6EDF3`，而同一控件里由 `ThemeResolver` 派生的 `Muted/Border/Panel` 却以**纯白**为基准派生（`ParseColor(s.Foreground, Colors.White)`）。空前景色时"文字"和"分隔线"来自两个不同的基色，且 54 处字面量无法统一调整。
- 证据：
```csharp
// 控件侧（30 处同构）：CardStatus.cs:174
_foreground = CardPalette.TryColor(_style.Foreground, Color.FromRgb(0xE6, 0xED, 0xF3));

// 令牌侧：Contracts/Ui/ThemeTokens.cs:60
Color foreground = ParseColor(s.Foreground, Colors.White);
```
- 建议：在 `CardPalette` 暴露 `public static readonly Color FallbackForeground = Color.FromRgb(0xE6,0xED,0xF3)`，控件改引用它；并决定 `ThemeResolver` 的默认前景是否也用它（二者取其一）。

### W5-08 控件速查表与实现漂移：`CardStatusKind.Info` 未列、`HudDialogIcon` 仍标「🟢 保留」
- 维度：D2
- 级别：P3
- 位置：docs/guides/ui-control-catalog.md:117，src/UiKit/CardStatus.cs:10；docs/guides/ui-control-catalog.md:134，src/UiKit/HudDialog.cs:416
- 触发：插件作者按速查表选型时。
- 后果：`CardStatusKind` 实际有 6 个值（含 `Info`），表里写 5 个 → 按表写代码会漏掉一个可用状态；`HudDialogIcon` 在 2.45.5 之后已不再产生任何视觉（见 W5-09），表里仍标「🟢 保留」，会让人以为图标语义尚可用。
- 证据：
```csharp
// src/UiKit/CardStatus.cs:10-18
public enum CardStatusKind { Normal, Info, Success, Warning, Error, Busy }

// src/UiKit/HudDialog.cs:416-417（表里说可用，实际被强制 None）
// 2.45.5：用户要求所有弹窗都不再显示“？”“！”等状态符号；参数保留只为兼容调用签名。
Grid body = BuildBody(theme, message, HudDialogIcon.None);
```
- 建议：速查表补 `Info`；`HudDialogIcon` 一行改成"已废弃（仅签名兼容）"。

---

## 三、D3 不必要历史遗留

### W5-09 `HudDialog` 的 `icon` / `showIcon` 已是死参数，`IconOf` 与图标分支不可达，但宿主仍在传
- 维度：D3
- 级别：P2
- 位置：src/UiKit/HudDialog.cs:91，src/UiKit/HudDialog.cs:393，src/UiKit/HudDialog.cs:417，src/UiKit/HudDialog.cs:498，src/UiKit/HudDialog.cs:902；调用方 src/Ui/SettingsWindow.xaml.cs:672，src/Ui/SettingsWindow.Cards.cs:175，src/Ui/Screenshots.cs:626
- 触发：每次系统级确认 / 错误提示。
- 后果：`HudDialogPanel` 无论收到什么 `icon` 都按 `HudDialogIcon.None` 画正文，`showIcon` 参数从声明（`:393`）到窗口透传（`:326`）后**从未被读取**；`HudDialogTheme.IconOf`（`:902-909`）与 `BuildBody` 的 `icon != None` 分支（`:498-524`）成为不可达代码。宿主三处仍在写 `HudDialogIcon.Question, showIcon: true`，读代码的人会以为图标还生效——这是"注释与代码矛盾导致错误认知"的典型遗留。
- 证据：
```csharp
// src/UiKit/HudDialog.cs:391-393（showIcon 只出现在签名里）
internal HudDialogPanel(string title, string message, HudDialogButtons buttons, HudDialogIcon icon,
                        StyleSettings style, string okText, string cancelText, bool danger,
                        bool dark = false, bool showIcon = false)
...
// :416-417
Grid body = BuildBody(theme, message, HudDialogIcon.None);

// src/Ui/SettingsWindow.xaml.cs:672-674（调用方仍在传）
HudDialogButtons.YesNoCancel, HudDialogIcon.Question,
...
dark: _settingsDark, showIcon: true);
```
- 建议：删 `Show`/窗口/面板三层的 `icon` 与 `showIcon` 参数、`HudDialogIcon` 枚举、`IconOf` 与 `BuildBody` 的图标分支，同步改三处宿主调用（属破坏性 ABI 变更，需按 AGENTS §4 评估 `apiVersion`；`HudDialog` 是 UiKit 公共类型，插件可能已传这两个可选参数，故建议保留重载但标记 `[Obsolete]` 一个版本）。

---

## 四、D5 坏掉的代码

### W5-10 `CardStatus.SetBusy(true)` 永远不启动转圈（`_busy` 先置真 → `StartSpin` 首行直接 return）
- 维度：D5
- 级别：P3
- 位置：src/UiKit/CardStatus.cs:145，src/UiKit/CardStatus.cs:247，src/UiKit/CardStatus.cs:231
- 触发：任何调用 `SetBusy(true)` 的代码（当前生产代码只调 `SetBusy(false)`，故为潜伏缺陷）。
- 后果：`SetBusy` 先写 `_busy = busy`，随后 `StartSpin()` 第一行 `if (_busy) return;` 立刻返回：定时器不启动、`_icon.Text` 也不被设成第一帧，接着 `UpdateVisual()` 落到 `default` 分支把图标画成 `●`（45% 前景色）。也就是说"忙"态表现为一个静止的灰点，而 `SetProgress` 的文档注释还写着"调用方自己管先 SetBusy(true) 再 SetProgress"。生产侧仅 `DropStation/StationView.cs:243/1068/1210` 调 `SetBusy(false)`，自检也只测 `SetBusy(false)`（src/SelfTest.cs:1443），所以一直没人发现。
- 证据：
```csharp
// src/UiKit/CardStatus.cs:145-152
public void SetBusy(bool busy)
{
    _busy = busy;                                   // ← 先置真
    if (busy)
    {
        if (string.IsNullOrEmpty(_text.Text)) _text.Text = "处理中…";
        StartSpin();                                // ← 进去就被下面的守卫挡回
        UpdateVisual();
    }

// :247-253
void StartSpin()
{
    if (_busy) return;                              // ← 定时器永远不会 Start()
    _busy = true;
    _frame = 0;
    _icon.Text = Spin[0];
    ResumeSpinIfNeeded();
}
```
- 建议：`SetBusy` 里删掉 `_busy = busy;` 与随后对 `_busy` 的重复赋值，改为 `if (busy) StartSpin(); else StopSpin();`，并在 `SelfTest` 补一条 `SetBusy(true)` 后 `Kind/IsVisible` 与定时器状态的断言。

### W5-11 `CardPopover.ShowAt` 对未进可视树的目标退化成"屏幕左上角"，与注释承诺不符
- 维度：D5
- 级别：P3
- 位置：src/UiKit/CardOverlayControls.cs:537，src/UiKit/CardOverlayControls.cs:546
- 触发：在目标元素尚未 `Loaded`（无 `PresentationSource`）时调用 `ShowAt`。
- 后果：分支把 `Placement` 设成 `PlacementMode.Absolute` 且 `HorizontalOffset/VerticalOffset = 0`，Popup 会出现在**屏幕 (0,0)**，而不是目标附近；注释写的"退化成绝对坐标"暗示会算一个合理位置，实现并没有算。目前 `CardPopover` / `CardTooltip` 只有自检消费者（见覆盖说明），所以是潜伏缺陷。
- 证据：
```csharp
// src/UiKit/CardOverlayControls.cs:544-551
if (PresentationSource.FromVisual(target) is null)
{
    Placement = PlacementMode.Absolute;   // ← 绝对坐标，但下面把偏移清零
    HorizontalOffset = 0;
    VerticalOffset = 0;
}
```
- 建议：无 `PresentationSource` 时干脆不打开并写一条 `Log.Debug`（调用方会在 Loaded 后重试），或改为延迟到 `target.Loaded` 再 `ShowAt`。

---

## 五、D6 影响效率

### W5-12 `ThemeResolver.Resolve` 无缓存，却在两个控件的 `OnRender` 里被每帧调用
- 维度：D6
- 级别：P2
- 位置：src/UiKit/CardDataControls.cs:437，src/UiKit/CardDataControls.cs:616，src/UiKit/CardDataControls.cs:1234，src/UiKit/CardOverlayControls.cs:1257；对照 src/Contracts/Ui/ThemeTokens.cs:55
- 触发：`CardGauge` / `CardProgressRing` 的每一次重绘（数据仪表卡、账号卡每 tick 更新值就会重绘，约 1–60 次/秒）；`CardTable` 每次重建表头；`CardToast` 每次语气刷新。
- 后果：`Resolve` 每次 `new ThemeTokens()` 并最多执行 9 次 `ColorCode.TryParse`（字符串逐字符解析）。同一程序集里的图表控件已经把 tokens 缓存在 `ApplyStyle` 里（`CardChartControls.cs:454/672/908`），仪表/圆环却是每次重绘重算——同一控件族两套做法，热路径上持续产生小对象与字符串解析。
- 证据：
```csharp
// Contracts/Ui/ThemeTokens.cs:55-58（每次都新建）
public static ThemeTokens Resolve(StyleSettings style)
{
    StyleSettings s = style ?? new StyleSettings();
    Color foreground = ParseColor(s.Foreground, Colors.White);
    ...
    return new ThemeTokens { Accent = accent, Danger = ParseColor(...), ... };

// UiKit/CardDataControls.cs:436-437（OnRender 里）
StyleSettings style = _style ?? new StyleSettings();
ThemeTokens tokens = ThemeResolver.Resolve(style);

// 对照：CardChartControls.cs:452-454（缓存在 ApplyStyle）
public void ApplyStyle(StyleSettings style, double cornerRadius) { _tokens = ThemeResolver.Resolve(style); ... }
```
- 建议：`CardGauge` / `CardProgressRing` 在 `ApplyStyle` 里缓存 `_tokens` 与 `_foreground`（与图表控件一致），`OnRender` 只读字段；`RebuildHeader` 复用 `ApplyStyle` 已算好的 tokens。

### W5-13 图表每次重绘都新建冻结画刷 / Pen（第二套无缓存画刷工厂在渲染路径上）
- 维度：D6
- 级别：P3
- 位置：src/UiKit/CardChartControls.cs:23，src/UiKit/CardChartControls.cs:30，src/UiKit/CardChartControls.cs:235，src/UiKit/CardChartControls.cs:263，src/UiKit/CardChartControls.cs:303，src/UiKit/CardChartControls.cs:963
- 触发：`CardLineChart` / `CardBarChart` / `CardSparkline` 每次数据更新重绘（监视类图表每秒一次；拖动/换肤时连续）。
- 后果：一次重绘至少新建 1 个网格 Pen + 1 个刻度文字 Brush + 每序列 1 个 Pen（+ 面积 Brush）+ 图例 Brush + 坐标轴标签 Brush，全部 `Freeze()` 后丢弃。而 `CardPalette.Brush` 已经有 512 项颜色缓存、专门用于"每帧绘制里复用同一个实例（K-30）"。
- 证据：
```csharp
// src/UiKit/CardChartControls.cs:23-35
public static SolidColorBrush Brush(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
public static Pen Pen(Color color, double thickness) { var pen = new Pen(Brush(color), Math.Max(0.5, thickness)); pen.Freeze(); return pen; }

// :235-236（DrawYAxis，每次重绘）
Pen gridPen = Pen(gridColor, 1);
Brush labelBrush = Brush(labelColor);

// :963（CardBarChart，每序列每帧）
Brush brush = ChartDraw.Brush(color);
```
- 建议：`ChartDraw.Brush` 改调 `CardPalette.Brush`；`Pen` 按（颜色, 粗细）缓存（换肤时清空即可）。

---

## 六、D4 无用代码（仅 private/internal 且经确认为死）

### W5-14 UiKit 内仍有两处空 `catch`，都不属于 AGENTS §5 的三类例外
- 维度：D4
- 级别：P3
- 位置：src/UiKit/CardDataControls.cs:1407，src/UiKit/CliUi.cs:806
- 触发：`FormattedText` 的 DPI 读取失败；`FocusInput` 时窗口/键盘状态异常。
- 后果：两处都吞掉了原因，既没有日志也没有用户可见状态；`tools/empty-catch-baseline.txt` 当前基线是 31，这两处算在基线内（所以 CI 不会报），但违反 AGENTS §5"禁止 `catch { }`"的硬规则（允许的三类：带日志、写入可见状态、收窄到具体异常并注释原因，两者都不满足）。
- 证据：
```csharp
// src/UiKit/CardDataControls.cs:1407
try { pixelsPerDip = VisualTreeHelper.GetDpi(owner).PixelsPerDip; } catch { }

// src/UiKit/CliUi.cs:798-807
public void FocusInput()
{
    try { Input.Focus(); Keyboard.Focus(Input); Input.CaretIndex = (Input.Text ?? "").Length; }
    catch { }
}
```
- 建议：前者收窄为 `catch (InvalidOperationException ex) { Log.Debug(...); }`（owner 尚未接入合成树是唯一真实原因），后者改为 `catch (Exception ex) { Log.Warn($"命令行输入框聚焦失败: {ex.Message}"); }`。

---

## 覆盖说明

### 读过什么
- **全文通读**（本卡清单内，逐行）：`CardProgressBar.cs`、`CardSegmentBar.cs`、`CardInlineRing.cs`、`CardStatus.cs`、`CardButton.cs`、`CardInput.cs`、`CardTextBox.cs`、`CardHeader.cs`、`CardTextStyle.cs`、`CardTemplates.cs`、`CardFormControls.cs`、`CardDataControls.cs`、`CardChartControls.cs`、`CardTreeTimeline.cs`、`CardList.cs`、`CutCornerBorder.cs`、`CornerBrackets.cs`、`CardOverlayControls.cs`、`HudDialog.cs`、`HudColorPicker.cs`、`HudMenuStyle.cs`、`CliUi.cs`、`ParticleField.cs`、`ParticleTextSampler.cs`、`CardParticleText.cs`、`CardFooter.cs`、`CardMeta.cs`、`CardIcon.cs`、`CardDropOverlay.cs`、`CardEditorNotifier.cs`、`EndfieldVisuals.cs`、`HudFont.cs`、`CardFormat.cs`、`Media/MediaSettings.cs`、`Media/MediaNative.cs`、`Media/Decoders.cs`、`Media/FfmpegPlayer.cs`、`Media/WaveOutPlayer.cs`、`Media/VideoWindow.cs`、`Media/GifAnimator.cs`、`Media/CardMediaView.cs`、`Audio/AudioCaptureService.cs`、`Audio/AudioFormatConverter.cs`、`Audio/SpectrumAnalyzer.cs`、`Audio/AudioVisualizerView.cs`、`Audio/AudioVisualizerSettings.cs`、`CardDataSelfTest.cs`、`CardChartSelfTest.cs`。
- **片段通读**：`HudColorPicker.cs` 仅读 1–700 与 700–873 的 HsvPad/ColorPickerMath（未逐行读的中段为 401–700 的已读范围内）；`Audio/WasapiInterop.cs`（234 行）未展开——本卡缺陷均未落在 P/Invoke 声明上，只经 `AudioCaptureService` 的调用点间接核对；`CardOverlaySelfTest.cs`（344）、`CardIconSelfTest.cs`（67）、`AssemblyInfo.cs`（5）未逐行读（自检类只读 `CardDataSelfTest`/`CardChartSelfTest` 两份作为代表）。
- 源码总量：UiKit 52 个 `.cs`，21,078 行（`wc -l`，已排除 `bin/obj`）。

### 跑过的命令与统计
- `find src/UiKit -name "*.cs" | grep -v -E "/(bin|obj)/" | xargs wc -l` → 52 文件 / 21,078 行。
- `grep -rn "MessageBox.Show" --include=*.cs src/` → **0 命中**（HudDialog 未被绕过）。
- `grep -rn "SetBusy(true)\|CardStatusKind.Busy" --include=*.cs src/` → 生产侧仅 `SetBusy(false)`（DropStation 3 处），`Busy` 只经 `SetText(..., Busy)`；自检仅 `SetBusy(false)`。
- `grep -rn "0xE6, 0xED, 0xF3" --include=*.cs src/` → 54 处（UiKit 内 30 处）。
- `grep -rn "static Color WithAlpha\|static Color Blend\|static string Hex\|static Color CompositeOver" --include=*.cs src/` → WithAlpha ×3、Blend ×3、Hex ×2、CompositeOver ×1。
- `grep -rn "ThemeResolver.Resolve" --include=*.cs src/UiKit` → 52 处，其中 4 处在 `OnRender`/表头重建路径。
- `grep -rn "IconOf\|showIcon\|HudDialogIcon" --include=*.cs src/` → UiKit 内 4 处产生/消费点，宿主 3 处传参。
- `grep -rn "ArcSegment\|DrawArc\|StreamGeometry" --include=*.cs src/ | grep -v src/UiKit` → 宿主只有 `CardFrame`/`Contour` 的自身几何，插件侧 **0** 处自绘进度/圆环（"进度条唯一实现"在插件侧成立）。
- 只读命令执行（`grep`/`wc`/`sed`/读文件）；**未**跑 `dotnet build` / `--selftest` / 截图（按 SCOPE §0 由 Lead 独占）。

### 未覆盖部分与原因
- `Audio/WasapiInterop.cs` 未逐行读：本卡 D5 关注点在"回环线程/重采样边界"，已由 `AudioCaptureService.Session`、`AudioFormatConverter` 的调用点覆盖；P/Invoke 常量与结构布局属 W3/W6 卡范畴（AGENTS §4 第 2 条硬约束）。
- `CardOverlaySelfTest.cs` / `CardIconSelfTest.cs` 未逐行读：与 `CardDataSelfTest`/`CardChartSelfTest` 同构，抽查两份未发现"生产路径被自检拖慢"的证据（四个 `*SelfTest` 均为 `public static`、无静态构造、仅由宿主 `--selftest` 调用）。

### "预留 API" 判定规则与排除清单（按本卡硬性要求）
- **判定规则**：一条公开 API 同时满足 ① 在 `src/`（含 `src/Plugins/**`）里 grep 不到任何调用点（词边界匹配）；② `docs/guides/ui-control-catalog.md` 标注为 🟡（仅自检）/⚪（未使用）；③ 源码注释表明它是给后续开发留的能力 —— 三者齐备即视为"后续开发预留"，**不作 D4 上报**，也不因其"没人用"推导缺陷。反向规则：`private`/`internal` 且无调用点的成员不享受此豁免（本次 W5-14 即此类）。
- **按该规则排除的公共 API（未作 D4）**：
  1. `CardModal` / `CardDialog` / `CardDialogButtons` / `CardPopover` / `CardTooltip` / `CardContextMenu` / `CardToast` / `CardToastTone`（`CardOverlayControls.cs`；宿主与 9 张内置卡均无调用点，速查表标 🟡 "叠层模态/浮层，优先复用"）。
  2. `CardBadge` / `CardTag` / `CardMetricTile` / `CardMetricTrend` / `CardGauge` / `CardTable` / `CardSparkline` / `CardLineChart` / `CardChartSeries` / `CardBarChart` / `CardTree` / `CardTreeItem` / `CardTimeline` / `CardTimelineTone`（速查表 🟡；`CardProgressRing`、`CardBadgeTone`、`CardInlineRing` 已转入生产使用，不在本条）。
  3. `CardSegmentBar`（🔵 仅 UiKit 内部，经 `CardProgressBar` 间接进生产）、`CutCornerBorder` / `CutCorner`（🔵）、`CardToolbar` / `CardFormRow` / `ICardFormControl` / `CardSlider` / `CardToggle` / `CardNumberInput` / `CardColorPicker` / `CardSegmentedControl`（🔵，经 `CardSettingsForm` 间接使用）、`CardTextBox`（🔵，经 `CardInput`/`CardNumberInput` 使用）。
  4. `ParticleField` / `ParticleTextSampler`（🔵，经 `CardParticleText` 使用）、`GifAnimator`（🔵，经 `CardMediaView` 使用）。
  5. `CardStatus.SetBusy` 的 **`true` 分支**：不作为 D4 上报（方法有生产调用），但其 `true` 分支缺陷按 D5 记入 **W5-10**（并已注明当前无生产触发、属潜伏）。
  6. `CardProgressBar.Segmented`（只读投影属性，属预留读取面）、`CardPopover.Tokens`（`protected`，供子类扩展）——均按预留处理，不作 D4。
- **未因"没人用"降级处理的**：`HudDialogIcon` / `showIcon`——它们不是"尚无实现"，而是"曾实现、2.45.5 被强制关闭、签名继续保留且调用方仍在传"，属**历史遗留**，记入 W5-09（D3）。

### 一句话覆盖口径
**全覆盖本卡清单**（52 个 `.cs` / 21,078 行的 UiKit 源码；其中 `WasapiInterop.cs`、`CardOverlaySelfTest.cs`、`CardIconSelfTest.cs` 为片段/跳过，原因见上），媒体与音频链路未发现多套帧管线或多套重采样（`FfmpegPlayer` 单一帧池、`GifAnimator`/`VideoWindow` 各自独立职责；播放侧采样率固定 48 kHz 由 ffmpeg 转码、采集侧由 `AudioFormatConverter` 按设备格式单路转单声道，二者不重复），也未发现 P0/P1 级问题。

---

## A.6 分册：plugins-audit

### W6 · 9 张插件卡与插件边界审阅

- 审阅对象：MirrorpondHUD v2.49.9，`src/Plugins/**`（9 张内置卡，39 个 `.cs` 文件 / 约 15.9k 行）+ 各卡 `manifest.json` + manifest 生成脚本
- 审阅口径：`.tmp/audit/SCOPE.md`（只读、D1–D6、P0–P3、结果信封格式）
- 本卡编号前缀：W6-
- 说明：本文件不含重构方案，只给最小修法；行号均为实际行号（读文件确认，非估算）。

---

### W6-01 B 站 SESSDATA 会被发往任意主机（短链解析只做子串判断，Cookie 无 host 白名单）
- 维度：D5（并触发安全定级口径）
- 级别：P0
- 位置：`src/Plugins/Lyrics/BilibiliClient.cs:161`、`:165`、`:167`、`:216`、`:748-752`；调用方 `src/Plugins/Lyrics/LyricsCard.cs:867`
- 触发：用户在歌词卡设置「BV 号 / 链接」框里粘贴一条**任意**包含 `b23.tv` 子串的链接。两种现实形态：
  1. 子域名前缀伪装：`https://b23.tv.evil.tld/xxx` —— 肉眼几乎无法与真实短链区分，攻击者最可能用这一种；
  2. 路径/查询串夹带：`https://evil.tld/b23.tv`、`https://evil.tld/?u=b23.tv`。
  两条路径都不需要真实域名是 `b23.tv`，因为判定只看整串 `IndexOf`。
- 后果：`ResolveBvidAsync` 把**整段用户输入**当 URL 发请求，并在 `AddCookie` 里无条件附加 `Cookie: SESSDATA=<用户 B 站登录态>`，等于把 B 站登录凭据明文交给攻击者控制的主机（同进程同用户权限、不经任何代理）。用户粘贴链接是唯一前置条件，不需要攻击者接触本机。
- 证据：
  ```csharp
  // BilibiliClient.cs:161-170  判定只看整串子串，随后整串当 URL，再无 host 校验
  if (input.IndexOf("b23.tv", StringComparison.OrdinalIgnoreCase) < 0) return null;
  ...
  string url = input.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? input.Trim() : "https://" + input.Trim();
  using var request = new HttpRequestMessage(HttpMethod.Get, url);
  AddCookie(request, sessData);                       // ← 凭据在这里被附加
  using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

  // BilibiliClient.cs:748-752  AddCookie 没有任何 host 判断
  static void AddCookie(HttpRequestMessage request, string sessData)
  {
      if (!string.IsNullOrEmpty(sessData))
          request.Headers.TryAddWithoutValidation("Cookie", "SESSDATA=" + sessData);
  }
  ```
  第二条路径（风险低于第一条，触发难度明显更高）：`BilibiliClient.cs:207-217` 的 `GetSubtitleAsync` 把响应体里的 `subtitle_url` 直接当请求地址并在 `:216` 调同一个 `AddCookie`；该 URL 由 B 站响应控制，只有响应被篡改（或 TLS 被破）时才能把凭据引到第三方，**不能**与第一条同难度看待。
- 建议：新增 `static bool IsBilibiliHost(Uri uri)`（`Host == "b23.tv"`、`Host` 以 `.bilibili.com` / `.hdslb.com` 结尾，`OrdinalIgnoreCase`），在 `AddCookie` 内部统一校验、非白名单直接不附加；`ResolveBvidAsync` 先校验首跳 host 再发请求，且**跟随跳转后对 `response.RequestMessage.RequestUri.Host` 再校验一次**，否则 302 到 attacker 一样泄。

---

### W6-02 9 份 manifest 的 `contractsVersion` 与实际构建不一致，每次启动产生 9 条误报警告
- 维度：D2
- 级别：P2
- 位置：`src/Plugins/Chat/manifest.json:6`、`Command/manifest.json:6`、`DropStation/manifest.json:6`、`InfoText/manifest.json:6`、`Media/manifest.json:6`（均 `"2.45.1"`）；`Account/manifest.json:6`、`Data/manifest.json:6`、`Lyrics/manifest.json:5`（均 `"2.46.8"`）；`AudioVisualizer/manifest.json:6`（`"2.49.5"`）。对照 `Directory.Build.props:12`（`<Version>2.49.9</Version>`）与 `src/Cards/CardPluginLoader.cs:404-408`
- 触发：每次宿主启动加载内置卡（干净环境日志「已注册卡片模块 9 个」）
- 后果：9 张卡全部由同一次构建产出、与宿主共用同一份 Contracts，却声明了 3 个不同 `contractsVersion`，且**三个都低于宿主 Contracts 版本 2.49.9**（2.45.1 / 2.46.8 / 2.49.5）。宿主对「低于宿主 Contracts」的处理是 `Log.Warn`，于是每次启动稳定产生 **9 条** `卡片插件针对较旧 Contracts 编译，仍尝试加载` —— 这些警告本用于提示真实第三方旧插件风险，会被 9 条自噪音淹没；同时 `contractsVersion` 这笔「ABI 兼容面」信息彻底失真（声明的不是实际编译目标）。
- 证据：
  ```csharp
  // CardPluginLoader.cs:404-408
  if (pluginContracts < hostContracts)
  {
      // 低版本仍允许加载：宿主通常保留旧成员；但要在日志里留下“为什么它可能崩”。
      Log.Warn($"卡片插件针对较旧 Contracts 编译，仍尝试加载: {id} contracts={contractsText}（宿主 {hostContracts.ToString(3)}）");
  }
  ```
- 建议：`tools/write-manifests.ps1` 里像 `appVersion` 那样把 `$data.contractsVersion` 覆写成当前宿主 Contracts 版本（`-Force`），源 manifest 不再手填该字段。

---

### W6-03 D1：6 套手写 JSON 访问器，同名方法的失败语义互不相同
- 维度：D1
- 级别：P2
- 位置：`src/Plugins/Account/SklandClient.cs:44-132`（`SklandJson`）、`src/Plugins/Account/Providers/MiHoYoProvider.cs:330-365`、`src/Plugins/Account/Providers/KuroProvider.cs:337-358`、`src/Plugins/Lyrics/BilibiliClient.cs:773-801`、`src/Plugins/Account/SklandLogin.cs:202-221`、`src/Plugins/Lyrics/LyricsCard.cs:1219-1222`
- 触发：任意一张卡解析远端 JSON（Account 三家 provider + Skland 两条链路、Lyrics 的 B 站/LRCLIB 两条链路）
- 后果：仓库已有统一的 `Contracts.Core.Json`（Chat `ChatCard.cs:684`、DropStation `StationStore.cs:388` 在用），但这 6 处各自基于 `System.Text.Json` + `TryGetProperty`/`ValueKind` 手写了一层访问器；同名同职责的方法在 6 份实现里语义不同，复制粘贴改动时**静默改变失败语义**：
  - `Int` 失败返回值：`SklandJson.Int` 给 `0`（`SklandClient.cs:73-79`）、`KuroProvider.Int` 给可配置 `fallback`（`:337-344`）、`SklandLogin.Int` 给 `-1`（`:216-221`）；
  - 取文本：`SklandJson.String` 只接受 `String`（`:54-59`），`MiHoYoProvider.Text` / `KuroProvider.Text` 接受 `String or Number`（`MiHoYoProvider.cs:353-358`），`BilibiliClient.Str` 只接受 `String`（`:779-782`）；
  - 数字宽容度：`SklandJson.Int` 只认 `Number`，而 `IntLoose`（`:102-108`）与 `BilibiliClient.Num`（`:784-792`）接受数字字符串。
  另外 `FirstNonEmpty` 在 `SklandClient.cs:46-52`、`MiHoYoProvider.cs:360-365`、`KuroProvider.cs:353-358` 出现三份完全等价的实现。
- 证据：
  ```csharp
  // SklandClient.cs:73-79   失败给 0
  public static int Int(JsonElement obj, string name) => ... && value.TryGetInt32(out int number) ? number : 0;

  // KuroProvider.cs:337-344  同名字段，失败给 fallback（默认 0，但调用点传 -1 表“缺失”）
  internal static int Int(JsonElement obj, string name, int fallback = 0) { ... return fallback; }

  // SklandLogin.cs:216-221   同名字段，失败给 -1
  static int Int(JsonElement element, string name)
  { if (element.ValueKind != JsonValueKind.Object) return -1; ... ? number : -1; }
  ```
- 建议：在 Contracts 增加一个极薄的 `JsonElementReader`（`TryString/TryText/TryInt/TryLong/TryBool/FirstNonEmpty`，一次定义好「缺失返回什么」），6 处改为调用它；不必改动 `Json` 本体，也不必碰 `apiVersion`。

---

### W6-04 D1：文本截断/摘要助手 10 份实现，保留位置与阈值各不相同
- 维度：D1
- 级别：P2
- 位置：`src/Plugins/Account/Providers/MiHoYoProvider.cs:393-394`、`src/Plugins/Account/Providers/KuroProvider.cs:384-385`、`src/Plugins/Account/SklandClient.cs:527-528`、`src/Plugins/Account/SklandLogin.cs:225-229`、`src/Plugins/Chat/ChatCard.cs:747-754`、`src/Plugins/Command/CommandCard.cs:126`、`src/Plugins/Command/CommandCard.cs:381-387`、`src/Plugins/Command/CommandRunner.cs:399-400`、`src/Plugins/Command/CommandRunner.cs:503-514`、`src/Plugins/Media/MediaCard.cs:166`
- 触发：状态行文案、卡片摘要（`ICardSummary`）、日志摘要
- 后果：同一语义「把长文本压成一行提示」有 10 份实现，保留策略还分两派——留头（`Shorten`/`Trim`/`ClipText`/`DescribeCommand`）与留尾（`CommandCard.Summary`/`MediaCard.Summary`/`TruncateLine`）；阈值 160 / 80 / 200 / 27 / 200 各不相同。其中两处是逐字相同的复制粘贴（`…{x.Substring(x.Length - 27)}` 判 28）：`CommandCard.cs:126` 与 `MediaCard.cs:166`。
- 证据：
  ```csharp
  // 同一惯用法两份：CommandCard.cs:126（工作目录）与 MediaCard.cs:166（文件名）
  if (dir.Length > 28) dir = $"…{dir.Substring(dir.Length - 27)}";
  return name.Length > 28 ? $"…{name.Substring(name.Length - 27)}" : name;

  // 同一“留头 160”三份：MiHoYoProvider.cs:393-394 / KuroProvider.cs:384-385 / SklandClient.cs:527-528
  static string Shorten(string text) =>
      string.IsNullOrEmpty(text) ? "" : text.Length <= 160 ? text : text.Substring(0, 160) + "…";
  ```
- 建议：UiKit `CardFormat` 增 `TruncateHead(text, max)` / `TruncateTail(text, max)` 两个方法（含省略号），10 处调用点替换；`Summary`/日志各自的 max 作为参数传入。

---

### W6-05 D1：字节格式化两份，量纲文案与精度不一致
- 维度：D1（并带 D2 成分）
- 级别：P2
- 位置：`src/Plugins/Command/CommandRunner.cs:467-472`（`FormatBytes`）、`src/Plugins/DropStation/StationFileActions.cs:245-257`（`StationFiles.FormatSize`，被 `StationRow.cs:233` 使用）
- 触发：命令行「输出已截断」提示、中转站列表的文件大小列
- 后果：两套实现对同一数量给出不同文案与精度：`CommandRunner` 用整数除法并给 `"字节" / " KB" / " MB"`，`StationFiles` 用 `"{0:0.0}"` 给 `"B" / "0.0 KB" / "0.0 MB" / "0.0 GB"`。同一个 1.5 MB 文件在中转站显示 `1.5 MB`、在命令行提示里显示 `1 MB`；`CommandRunner.FormatBytes` 形参是 `int`，签名层面就封死了 >2 GB 的复用（当前调用点只传 1 MB 常量，尚未出错，但下一个调用者会踩）。
- 证据：
  ```csharp
  // CommandRunner.cs:467-472  整数除法 + “字节”
  static string FormatBytes(int bytes)
  {
      if (bytes >= 1024 * 1024) return $"{(bytes / (1024 * 1024))} MB";
      if (bytes >= 1024) return $"{(bytes / 1024)} KB";
      return $"{bytes} 字节";
  }

  // StationFileActions.cs:251-256  一位小数 + InvariantCulture
  if (size < unit) return string.Format(CultureInfo.InvariantCulture, "{0} B", size);
  ...
  return string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", size / unit / unit / unit);
  ```
- 建议：UiKit `CardFormat` 增 `Bytes(long)`（沿用 `StationFiles.FormatSize` 的精度与不变文化），`CommandRunner.FormatBytes` 删除，提示文案改为调用该方法。

---

### W6-06 D1：设置表单在 3 张卡里手摆 StackPanel，而 UiKit 已提供 `CardSettingsForm`
- 维度：D1
- 级别：P2
- 位置：手写侧 `src/Plugins/Command/CommandCardEditor.cs:21`（`LabelWidth = 88`）、`:227-240`（`Row`）、`:242-248`（`Title`）、`:250-256`（`Hint`）、`:258-266`（`TryStyle`）、`:268-276`（`ResourceBrush`）、`:219-225`（`NumberBox`）、`:204-217`（`BindInt`）；`src/Plugins/DropStation/DropStationCard.cs:275-345`（标签 `Width = 90`）、`:386-404`（`Commit`）、`:413`（`ParseInt`）；`src/Plugins/Lyrics/LyricsCard.cs:118-233`（标签 `Width = 78`）；`src/Plugins/Account/AccountCard.cs:275-294`（`CardSelect` 与手摆 `StackPanel` 混用）。复用侧 `src/Plugins/AudioVisualizer/AudioVisualizerCardSettingsView.cs:25-33`、`src/Plugins/Data/DataCard.cs:135-138` 均只写一行 `new CardSettingsForm()` 后 `AddSelect/AddToggle/AddSlider/AddNumber`
- 触发：打开任意一张卡的设置区块
- 后果：同一件事（一行「标签 + 控件」的表单）存在两套做法：`UiKit/CardFormControls.cs:787` 的 `CardFormRow` + `:834` 的 `CardSettingsForm` 是一套，Command/DropStation/Lyrics 各自又手摆一套，命中 AGENTS §4.1「表里已有的能力被手写成一次性实现」。可观察差异：标签列宽 88 / 90 / 78 三种；说明文字 Opacity 0.6（`LyricsCard.cs:200`）/ 0.65（`LyricsCard.cs:114`）/ 0.72（`DropStationCard.cs:318`）三种；数字输入框校验各写一套（`CommandCardEditor.BindInt` 回车/失焦提交 + 非法还原、`StationEditor.ParseInt` 仅在 `Commit` 时兜底、`CardNumberInput` 自带范围夹紧）。
- 证据：
  ```csharp
  // CommandCardEditor.cs:21 与 :227  —— 手写表单行
  const double LabelWidth = 88;
  static Grid Row(string label, UIElement content) { ... grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) }); ... }

  // DropStationCard.cs:276  —— 同一语义，标签宽 90
  modeRow.Children.Add(new TextBlock { Text = "收纳方式", Width = 90, VerticalAlignment = VerticalAlignment.Center });

  // LyricsCard.cs:119  —— 又是 78
  sourceRow.Children.Add(new TextBlock { Text = "歌词来源", VerticalAlignment = VerticalAlignment.Center, Width = 78 });
  ```
- 建议：三处改用 `CardSettingsForm.AddRow` / `AddNumber` / `AddSelect`；`CommandCardEditor` 里只保留「工作目录选择器」这类真正的自定义控件，`Row/Title/Hint/TryStyle/ResourceBrush` 五个助手随之删除。

---

### W6-07 D1：GBK/代码页解码存在两套互不相干的实现，且其中一套的前提已被另一套推翻
- 维度：D1
- 级别：P2
- 位置：`src/Plugins/Lyrics/LrcFile.cs:13`（注释主张）、`:49-65`（P/Invoke `MultiByteToWideChar`）；对照 `src/Plugins/Command/CommandRunner.cs:36-44`（`Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`）、`:352-360`（`Encoding.GetEncoding(codePage)` 回退）
- 触发：读取非 UTF-8 文本（本地 `.lrc` 文件 / 命令行中文输出）
- 后果：`LrcFile` 的注释明确写着「零依赖：不引 `System.Text.Encoding.CodePages`，直接调 `MultiByteToWideChar(936)`」，但同一个进程里 `CommandRunner` 的静态构造函数已经注册了 `CodePagesEncodingProvider` 并实际使用 `Encoding.GetEncoding(...)` —— 前提不成立，`LrcFile` 是在为一件事写第二套实现。两者失败语义也不同：`LrcFile` 解码失败**抛** `InvalidOperationException`（`:53`、`:58`），`CommandRunner` 解码失败**静默**回退到 UTF-8（`:357-360`），同一个「这段字节不是 UTF-8」的问题在不同卡里有两种人格。
- 证据：
  ```csharp
  // LrcFile.cs:13  注释主张
  /// 零依赖：不引 System.Text.Encoding.CodePages，直接调 MultiByteToWideChar(936)。

  // CommandRunner.cs:36-44  同一个插件集合里的另一套：注册了 provider
  static CommandRunner()
  {
      try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }
      catch (Exception ex) { Log.Warn($"注册系统代码页编码失败，CMD 中文输出可能乱码: {ex.Message}"); }
  }
  ```
- 建议：`LrcFile.DecodeGb18030` 改为 `Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)`（保留严格语义），删掉 `MultiByteToWideChar` 的 P/Invoke 与注释里的「零依赖」理由。

---

### W6-08 常量名写 GB18030、实际用 936（GBK），且错误文案与行为矛盾
- 维度：D2
- 级别：P3
- 位置：`src/Plugins/Lyrics/LrcFile.cs:17`、`:51`、`:53`、`:56`、`:58`
- 触发：`.lrc` 文件是真正的 GB18030 编码（含 4 字节序列，例如部分生僻字/emoji 转写）
- 后果：常数 `CodePageGb18030 = 936`，936 是 GBK 而非 GB18030（后者是 54936）。配合 `MbErrInvalidChars`（`:51`/`:56` 传入），无法解码的 4 字节序列会被替换成 U+FFFD 而**不会**让 `MultiByteToWideChar` 返回 0，所以 `:53` 那句「既不是 UTF-8 也不是 GB18030」的实际行为是「悄悄变成一堆 `�`」，与文案承诺的失败可见相反。
- 证据：
  ```csharp
  const int CodePageGb18030 = 936;                 // ← 936 是 GBK
  const uint MbErrInvalidChars = 0x00000008;
  int needed = MultiByteToWideChar(CodePageGb18030, MbErrInvalidChars, bytes, bytes.Length, null, 0);
  if (needed <= 0)
      throw new InvalidOperationException($"LRC 既不是 UTF-8 也不是 GB18030（Win32 错误 {Marshal.GetLastWin32Error()}）");
  ```
- 建议：改用 54936（真 GB18030，向下兼容 GBK）；若只为 GBK，就把常量与文案一起改成 GBK，别让名字与行为各说一套。

---

### W6-09 通用后台任务队列滞留在单卡插件内部，并占用宿主命名空间
- 维度：D1（跨边界共用代码位置不当）
- 级别：P2
- 位置：`src/Plugins/DropStation/CardJobQueue.cs:6-10`（注释自述）、`:10`（`namespace MirrorpondHUD.Core`）、`:91`（`public sealed class CardJobQueue`）；唯一使用者 `src/Plugins/DropStation/StationCopyController.cs`
- 触发：任何第二张需要「可取消后台任务 + 进度 + 串行」的卡出现时
- 后果：`CardJob` / `CardJobQueue` 是通用能力（注释自称「复制文件、导出、下载……」），却编译进 `MirrorpondHUD.Cards.DropStation.dll`，并且落在宿主的 `MirrorpondHUD.Core` 命名空间里。第三方插件通过 `ICardModule` 拿不到它，下一个需要的卡只能复制一份 —— 文件头注释自己承认了这一点（「需要通用任务队列时应复制到自己的插件（或等宿主把它提升为公开契约）」）。按 AGENTS §3「跨边界共用代码放 Contracts 或 UiKit」，这是待下沉项。
- 证据：
  ```csharp
  // CardJobQueue.cs:6-10
  // P-27 / B-12：本文件物理上属于中转站插件（src/Plugins/DropStation），随
  // MirrorpondHUD.Cards.DropStation.dll 一起编译，不是宿主 / UiKit 的共享组件；
  // 命名空间沿用 MirrorpondHUD.Core 只是历史位置，第三方插件无法引用它。
  // 需要通用任务队列时应复制到自己的插件（或等宿主把它提升为公开契约）。
  namespace MirrorpondHUD.Core;
  ```
- 建议：整体移到 `src/Contracts/Core/`（类型与命名空间不变，`public` 已是 ABI 形状），或在插件内改 `internal` + 插件命名空间，明确「这不是共享 API」。

---

### W6-10 数据仪表卡为「旧版本能读」反向写回旧扁平 `Mode`，属明确的兼容垫片
- 维度：D3
- 级别：P2
- 位置：`src/Plugins/Data/DataCard.cs:22-27`（字段声明与自述用途）、`:90-99`（`LegacyModes` 7 项表）、`:301-309`（迁移 + 回写）、`:331-345`（`LegacyModeOf`）
- 触发：每次 `InitializeCard` / 每次在设置页改「显示类型 / 几何形态」后保存
- 后果：`DataExtras.Mode` 在当前代码里**没有任何读取方**，它被 `Normalize` 的唯一用途是「让不认识新字段的旧版本仍能读出相近的显示方式」（`:24-25` 原文）——即为了旧版本降级读取而保留的写回。这直接违反 AGENTS §「开发阶段：以最终效果优先，不为旧版配置/ABI 做兼容垫片」与 §6.2「绝不写旧树回滚用户配置」。维护代价是实打实的：7 项映射表 + 双向归一化 + 自检里 12 行断言（`:219-254`）都在为这个没有消费者的字段服务。
- 证据：
  ```csharp
  // DataCard.cs:22-27
  /// 旧版扁平模式（RingSquare…CompactRing）。只作为迁移源存在；
  /// DataCard.Normalize 会把它改写成当前两级设置的等价旧值，
  /// 让不认识新字段的旧版本仍能读出相近的显示方式。
  public string Mode = "";

  // DataCard.cs:309  每次归一化都回写
  extras.Mode = LegacyModeOf(kind, shape);
  ```
- 建议：删 `Mode` 字段与 `LegacyModeOf` 回写，只保留「读到旧 `Mode` 时迁移一次」的入向路径（`TryMigrateLegacyMode` 保留），自检里对应断言一并删。

---

### W6-11 命令行卡的工作目录在不可用时静默换成别的目录，无日志无状态
- 维度：D5（失败必须可见）
- 级别：P2
- 位置：`src/Plugins/Command/CommandRunner.cs:94-108`
- 触发：设置的「工作目录」被删除、所在盘符未挂载、UNC 路径断开、或路径权限不足导致 `Directory.Exists` 抛异常
- 后果：用户显式配置的工作目录被无声忽略，命令改在 `AppContext.BaseDirectory`（最后兜底 `"C:\\"`）里执行；提示符、状态行、日志都不说明发生了降级。危险点在于命令仍会「成功」执行 —— 例如 `del *.tmp` 会删在别的目录，或 `git status` 报告另一个仓库。这违反 AGENTS §5「静默降级不算错误，但降级原因必须进日志」。
- 证据：
  ```csharp
  // CommandRunner.cs:94-108
  public static string ResolveWorkingDirectory(CommandSettings settings)
  {
      string dir = settings is null ? "" : (settings.WorkingDirectory ?? "").Trim();
      if (dir.Length == 0)
          dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

      try
      {
          if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
      }
      catch { }
      try { return AppContext.BaseDirectory; } catch { }
      return "C:\\";
  }
  ```
- 建议：`ResolveWorkingDirectory` 增加一个「降级原因」出参（或在降级分支写一条 `Log.Warn`，带上用户配置的原值与最终目录），`ToolLabel`/`BuildPrompt` 的调用方把原因显示到提示符或状态行。

---

### W6-12 歌词卡每 200 ms 无条件重写标题与时间文本
- 维度：D6（并含 D2 成分）
- 级别：P3
- 位置：`src/Plugins/Lyrics/LyricsCard.cs:574`（200 ms 定时器）、`:655`（每 tick 调 `SetHeader`）、`:1419-1422`（`SetHeader` 内插值拼接后写 `_title.Text`）、`:1399-1404`（`UpdateProgress` 每 tick 拼两段时间并写 `_time.Text`）；对照 `:1361`（`SetCurrentLine` 有同值短路）
- 触发：卡片可见且 SMTC 会话存在时的每一个 tick（5 次/秒）
- 后果：`SetHeader` 每 tick 做一次字符串插值分配（`_metaCode + "♪ " + title + " — " + artist`）并给 `_title.Text` 赋值，`UpdateProgress` 每 tick 拼两次 `CardFormat.Clock` 再拼一次 `" / "` —— 稳定 5 次/秒的纯分配与一次依赖属性写入，**没有任何同值短路**；而同一文件里真正每 tick 变化的那条路径（`SetCurrentLine`，`:1361`）恰恰先比较 `_lineIndex` 与当前文本再决定是否赋值。可观察后果限于持续的小额 GC 分配与多余的属性写入路径，单卡量级不大；问题定性是「同一文件内对同类更新采用两套策略」，属一致性问题而非明显发热点。
- 证据：
  ```csharp
  // LyricsCard.cs:655  没有变化判断，每 tick 都调
  SetHeader(_titleText, _artistText);

  // LyricsCard.cs:1419-1422  每次插值分配 + 写 Text
  void SetHeader(string title, string artist) =>
      _title.Text = _metaCode + (string.IsNullOrWhiteSpace(title)
          ? "歌词 · 未知曲目"
          : $"♪ {title}" + (string.IsNullOrWhiteSpace(artist) ? "" : $" — {artist}"));
  ```
- 建议：`SetHeader` 加一个「拼好的文本与当前 `_title.Text` 相同就返回」的判断（`SetCurrentLine` 已经这么做了，见 `:1361`），`UpdateProgress` 同理缓存上次秒数。

---

### W6-13 三处凭据附加点复核结论（含两处「不可利用」判定）
- 维度：D2
- 级别：P3
- 位置：
  1. `src/Plugins/Chat/ChatCard.cs:653`（`$"{_config.BaseUrl}/chat/completions"`）+ `:660`（`Authorization: Bearer {key}`）；
  2. `src/Plugins/Account/Providers/MiHoYoProvider.cs:283-285`（`RecordHost + path`，`RecordHost` 见 `:58`）+ `:285`（`Cookie: {cookie}`）；
  3. `src/Plugins/Account/Providers/KuroProvider.cs:56`（`Base`）+ `:294-298`（`token` / `devCode` 头）
- 触发/后果（逐处结论）：
  1. **Chat：不可利用，属用户意图 —— P3 说明。** 目标 URL 完全由用户自己填的 `BaseUrl` 决定，且 `ChatCard.cs:295-303` 的 `IsSafeEndpoint` 已经强制「带 Key 时必须 https，仅回环地址允许 http」。密钥只会发到用户自己配置的端点，不构成越权外泄；仅需在文档里说明「Key 会发往你填写的地址」。
  2. **MiHoYo：不可利用。** 请求地址是 `const string RecordHost = "https://api-takumi-record.mihoyo.com"`（`MiHoYoProvider.cs:58`）拼固定 path，host 硬编码、不接受响应体或配置影响；Cookie 只在用户主动粘贴（`AccountCard.BuildMiHoYoCredentials` → `AccountSecretEditor`）时进入，响应体无法改写目标。**不构成同类漏洞。**
  3. **Kuro：不可利用。** 同上，`const string Base = "https://api.kurobbs.com"`（`KuroProvider.cs:56`），`token` / `devCode` 只发往该固定 host。
- 证据：
  ```csharp
  // ChatCard.cs:653 / :660  地址来自用户配置（已过 IsSafeEndpoint 校验）
  string url = $"{_config.BaseUrl}/chat/completions";
  request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}");

  // MiHoYoProvider.cs:58 / :283-285  host 是常量
  const string RecordHost = "https://api-takumi-record.mihoyo.com";
  string url = RecordHost + path + (string.IsNullOrEmpty(query) ? "" : "?" + query);
  request.Headers.TryAddWithoutValidation("Cookie", cookie);
  ```
- 建议：仅第 1 处需要在 `docs/guides/dll-card-plugin-guide.md` 或设置页提示一句「API Key 会发送到你填写的接口地址」；第 2、3 处无需改动，W6-01 的修复只需覆盖 Lyrics 的 `AddCookie`。

---

## 一、「能力 → 出现在哪几张卡」重复对照表（D1 证据汇总）

| 能力 | Account | DropStation | Lyrics | Command | Chat | Data | Media | AudioVisualizer | InfoText | 结论 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| JSON 值读取（TryGet/ValueKind 封装） | 手写 ×2（`SklandJson`、provider 各一套） | 用 `Contracts.Json` | 手写 ×2（`BilibiliClient`、`LyricsCard`） | — | 用 `Contracts.Json` | — | — | — | — | **6 处手写 → W6-03** |
| HTTP 客户端创建（UA/Referer/超时） | 4 个 `HttpClient`（`SklandClient`/`SklandLogin`/`MiHoYo`/`Kuro`，超时 12 s） | — | 2 个（`BilibiliClient` 10 s + `LyricsView` 10 s） | — | 1 个（`Timeout.InfiniteTimeSpan`） | — | — | — | — | 7 个实例、4 种 UA/超时组合；未达「同一能力两套代码」的强证据，**仅登记为观察项** |
| 文本截断 / 摘要 | `Shorten` ×3 文件 + `Trim` | `FormatSpeed` | — | `Summary` 留尾 28 / `ClipForLog` 200 / `DescribeCommand` 80 / `TruncateLine` | `ClipText` 160 | — | `Summary` 留尾 28 | — | — | **10 处 → W6-04** |
| 字节格式化 | — | `StationFiles.FormatSize` | — | `CommandRunner.FormatBytes` | — | — | — | — | — | **2 处、文案与精度不同 → W6-05** |
| 逾期时间格式化 `FormatAt` | `AccountCard.cs:1260` + `MiHoYoProvider.cs:380` | — | — | — | — | — | — | — | — | 2 处逐字相同（仅 catch 里一个多记一条 Debug）→ 并入 W6-04 同源，未单列 |
| 设置表单行（标签+控件） | `CardSelect` + 手摆 `StackPanel` 混用 | 手摆（标签宽 90） | 手摆（标签宽 78） | 手摆（标签宽 88） | XAML | `CardSettingsForm` | XAML | `CardSettingsForm` | 无设置项 | **3 张手摆 vs 2 张复用 → W6-06** |
| 代码页 / GBK 解码 | — | — | `LrcFile` P/Invoke 936 | `CommandRunner` 注册 provider + `GetEncoding` | `CommandRunner`（同程序集） | — | — | — | — | **2 套 → W6-07 / W6-08** |
| 后台任务队列（可取消+进度+串行） | — | `CardJobQueue`（通用件落在单卡） | — | 自建 `CancellationTokenSource` + `Task.Run` | 自建 `CancellationTokenSource` | — | — | — | — | 2 张卡各写一套「取消+后台跑」；队列本身待下沉 → **W6-09** |
| 缓存目录 / 状态文件 | 不落盘 | `ICardHost.ReadState/WriteState`（`StationStore`） | 不落盘 | 不落盘 | 走 `SaveSettings` | 不落盘 | 不落盘 | 不落盘 | 不落盘 | 仅 1 张卡用状态文件，**无重复**，不报 |
| 主线程调度 | `DispatcherTimer` 5 min | `Dispatcher.BeginInvoke`（探针/图标回填） | `DispatcherTimer` 200 ms | 无（`Task.Run` + await 回 UI） | `DispatcherTimer` 90 ms（转圈） | `DispatcherTimer` 250 ms | — | — | — | 各卡自持定时器，属正常；无 `Dispatcher.Invoke` 阻塞调用 → 无 D6 上报 |
| 图片 / 图标加载 | 自绘二维码（`QrCode`） | `ICardHost.Shell.GetFileIcon` + 自带缓存 | — | — | — | — | UiKit `CardMediaView` | — | — | 无重复实现，不报 |
| 百分比 / 时间格式化 | `Count`/`MeterText` | `FormatSpeed` | `CardFormat.Clock`（UiKit） | — | — | `ToString("0")`（`DataGaugeView.cs:303`，未走 InvariantCulture） | `MediaSpeedText` | — | — | 仅 Data 一处文化不敏感写法的观察项，未达上报门槛 |

## 二、覆盖说明

**读完的契约 / 支撑文件（全文）**
- `src/Contracts/Cards/CardModule.cs`、`CardHost.cs`、`CardHostServices.cs`
- `src/Contracts/Core/SecretStore.cs`（1-120 行）、`LogThrottle.cs`（1-60 行）
- `src/Plugins/InfoText/InfoTextCard.cs`、`Media/MediaCard.cs`、`AudioVisualizer/AudioVisualizerCard.cs`
- `src/Plugins/Chat/ChatCard.cs`、`Chat/ChatSettings.cs`、`Chat/ChatCardSettingsView.xaml.cs`
- `src/Plugins/Command/CommandCard.cs`、`CommandCardEditor.cs`、`CommandSettings.cs`、`CommandRunner.cs`
- `src/Plugins/Data/DataCard.cs`、`Data/DataGaugeView.cs`（1-310 行）
- `src/Plugins/DropStation/CardJobQueue.cs`、`RecycleBin.cs`、`StationFileActions.cs`（1-320 行）、`DropStationCard.cs`（30-414 行）
- `src/Plugins/Lyrics/LrcFile.cs`、`LrcParser.cs`、`ChineseText.cs`
- `tools/write-manifests.ps1`、`tools/empty-catch-baseline.txt`、9 份 `manifest.json`

**片段读的部分（写明读了哪些成员）**
- `Account/AccountCard.cs`（1963 行）读约 700 行：`InitializeCard`(217-244)、设置编辑器与凭据区(246-620)、自检凭据段(790-894)、`FormatAt`(1255-1274)、`AccountView` 构造/行渲染(1440-1650)、刷新链(1660-1740, 1746-1900)。**未读**：1-200（表头/常量表）、620-790、894-1250、1900-1963。
- `Account/Providers/AccountSecrets.cs`（187 行）读 1-120；`AccountRows.cs` 全文；`MiHoYoProvider.cs` 读 100-159、240-309、288-402；`KuroProvider.cs` 读 294-393；`SklandClient.cs` 读 44-144。
- `Lyrics/LyricsCard.cs`（1437 行）读约 1000 行：60-260、420-630、630-890、890-1010、1195-1274、1328-1437。**未读**：260-420、1010-1195、1274-1328。
- `Lyrics/BilibiliClient.cs`（802 行）读约 500 行：100-280、360-560、560-690、690-802。**未读**：1-100、280-360。
- `DropStation/StationView.cs`（1212 行）读约 300 行：780-889 及 Logger/探针/图标相关 grep 命中点上下文。**未读**：1-780、889-1212 的绝大部分（选择、右键菜单、拖放、键盘导航）。
- `DropStation/StationCopyController.cs`（547 行）读 150-450。**未读**：1-150、450-547。
- `DropStation/StationStore.cs`（440 行）读 1-60、350-440。**未读**：60-350（Load/Merge/Persist/Trim/Probe 主体）。
- 未打开：`Account/QrCode.cs`、`QrLoginDialog.cs`、`SklandLogin.cs`、`AccountImportParser.cs`（仅 grep 命中点）、`Media/MediaCardSettingsView.xaml.cs`、`AudioVisualizer/AudioVisualizerCardSettingsView.cs`（仅 grep 命中点）、`DropStation/StationRow.cs`、`StationSelection.cs`、`StationDisplayMode.cs`。

**跑过的命令（只读）与命中数**
- `ops_glob`：`src/Plugins/**/*.cs`（去掉 obj/bin 后 39 个文件）、`*.csproj`(9)、`*.xaml`(2)、`manifest.json`(9)、`src/Contracts/**/*.cs`(25)
- `ops_grep` `HttpClient|WebRequest|WebClient` → 20 命中（7 个实例创建点 + 声明）
- `ops_grep` `LogThrottle|DispatcherTimer|new Timer` → 16 命中（5 个定时器、3 处 LogThrottle）
- `ops_grep` `Truncate|Ellipsis|FormatBytes|FormatSize|FormatTime` → 34 命中
- `ops_grep` `using System.Text.Json|JsonDocument.Parse` → 34 命中（6 个文件）
- `ops_grep` `SetExtras|ExtrasAs<` → 50 命中（9 张卡的 Extras 访问模式一致性核对）
- `ops_grep` `CardFormRow|CardSettingsForm|CardNumberInput|CardSelect|...` → 24 命中（UiKit 表单控件采纳面）
- `ops_grep` `new TextBox {|new ComboBox {|new CheckBox {|new Button {` → 57 命中（手摆 UI 规模）
- `ops_grep` `Substring(0, |…` → 39 命中（截断助手盘点）
- `ops_grep` `撤销|Undo|_undo` → **0 命中**：任务书提到的中转站「撤销」在代码里不存在，回收站删除不可撤销（与 `RecycleBin.cs` 注释一致），故本卡不设该条目。
- `ops_grep` `按钮演示|showcase|样例卡` → 11 命中，全部在 `docs/history/**`、`docs/review/**` 历史记录与 `docs/guides/ui-control-catalog.md:46` 的追溯说明中；`src/`、`tools/`、9 份 manifest 无残留 → 已删卡清理干净，不报。
- `ops_grep` `contractsVersion` → 4 命中（`CardPluginLoader.cs:383/389/390/782`），用于核算 W6-02 的后果。

**未覆盖部分与原因**
- 三张大卡（Account/DropStation/Lyrics）合计约 10.8k 行，按 D1/D2/D3/D5/D6 定向抽读约 2.3k 行，未逐行通读；理由：本卡最高优先级是 D1 跨卡重复（已用全仓 grep 全覆盖）+ 各卡 D5 重点方向（凭据 / 文件操作 / 解析 / 进程 / 流式），逐行通读留给 Lead 复核阶段按条目定点展开。
- `QrCode.cs`（自写二维码编码器）未读：属纯算法，与「重复造轮子」无关（仓内无第二份 QR 实现），且不涉及跨卡能力。
- 未跑 `dotnet build` / `--selftest` / `--screenshot*`（SCOPE §0 明令禁止，由 Lead 串行收口）。

**一句话覆盖口径**：本卡清单内 39 个 `.cs` 全覆盖扫读（契约与 6 张中型卡全文，3 张大型卡按条目定向抽读约 21%），manifest 9 份与生成脚本全覆盖。

---

## A.7 交叉复核记录（原样）

### contracts-audit-crosscheck

#### W2 对 W1 的交叉复核（P0/P1 复核 → 因无 P0/P1，改抽 P2）

- 复核者：contracts-audit（独立一轮，只读）
- 对象：`.tmp/audit/wheel-audit.md`（15 条 finding：D1 ×9、D4 ×6）
- 方法：不采信 W1 的行号，全部自己 `grep` 定位后读代码；`wheel-audit.md` 未做任何修改

## 前置结论：W1 没有 P0/P1

逐条读完 15 条 finding 的「级别」字段：

| 级别 | 条目 |
| --- | --- |
| P0 | 无 |
| P1 | 无 |
| P2 | W1-01、W1-02、W1-05、W1-06、W1-07（5 条） |
| P3 | W1-03、W1-04、W1-08、W1-09、W1-10、W1-11、W1-12、W1-13、W1-14、W1-15（10 条） |

与 W1 覆盖说明末尾「其中无 P0/P1 级结论」一致。按任务卡，P0/P1 不足 3 条时改抽 3 条 P2 复核。

## 抽样规则（确定性，可复现）

P2 池 5 条，按「每条 finding 引用的第一个文件路径字典序」升序取前 3：

1. `src/Contracts/Core/AsyncProcess.cs` → **W1-06**
2. `src/Ui/ClipboardService.cs` → **W1-07**
3. `src/Ui/OverlaySurface.cs` → **W1-02**

（其余两条 W1-05 `src/UiKit/CardChartControls.cs`、W1-01 `src/UiKit/CliUi.cs` 未抽中。）

---

## 复核结论

| 条目 | 结论 | 理由 | 我核对的位置 |
| --- | --- | --- | --- |
| **W1-06** CommandRunner 重写 AsyncProcess | **确认（P2 维持）** | 两套进程执行栈确实独立存在：`CommandRunner.Run` 自建 `WaitForExit(timeoutMs)` + `Kill(true)` + 环形缓冲 `ReadBoundedAsync` + 严格 UTF-8→OEM 的 `Decode` + `token.Register(Kill)`；`AsyncProcess.RunAsync` 的调用方只有 NvidiaSmi / Decoders / FfmpegPlayer 三处，**没有** CommandRunner。OEM 取法也确如 W1 所说不同：`RegisterProvider(CodePagesEncodingProvider.Instance)` vs 直接 P/Invoke `CP_OEMCP`。`AsyncProcess.RunAsync` 确实没有 `CancellationToken` 形参（这是 CommandRunner 无法薄包装的直接原因）。<br>**补一条 W1 漏写的关键差异（影响修法）**：两套的「有界捕获」语义相反——`AsyncProcess` 的 `ByteCollector` 保留**前** N 字节（`keep = min(count, limit - total)`），`CommandRunner` 用环形缓冲保留**后** N 字节（还会跳过截断点处的 UTF-8 续字节）。所以「让 CommandRunner 变薄包装」不是纯搬家：必须先把「保头还是保尾」参数化，否则命令卡从「看最后几行输出」变成「看最前面几行」。建议 W1 的建议按此补一句。 | `src/Plugins/Command/CommandRunner.cs:207-241`（`WaitForExit(timeoutMs)` / `Kill(true)` / 超时收尾）、`:257-304`（环形缓冲保尾）、`:325-344`（严格 UTF-8 起点对齐）、`:38`（CodePagesEncodingProvider）；`src/Contracts/Core/AsyncProcess.cs:68-70`（签名无 CancellationToken）、`:97`（ByteCollector 保头）、`:191-217`（CP_OEMCP）；grep `AsyncProcess.RunAsync` 命中 4 处调用（NvidiaSmi.cs:86、Decoders.cs:473、FfmpegPlayer.cs:1249/1362），无 CommandRunner |
| **W1-07 ClipboardService 在宿主程序集，插件裸调 Clipboard | **确认（P2 维持），但两处论据须修正** | **成立部分**：`ClipboardService` 的 namespace 是 `MirrorpondHUD.Ui`（宿主 WinExe 程序集），而 `CardPluginLoader` 明确拒绝任何引用了宿主程序集的插件（错误文案「必须改为引用 MirrorpondHUD.Contracts」），所以插件确实不能直接调它；`AccountCard.ImportFromClipboardAsync` 只有一层 try/catch，**没有** `ClipboardService.Execute` 那套 3 次 × 30ms 的 `COMException` 重试，剪贴板被瞬时占用时直接报「读剪贴板失败」。`TrySetFiles` / `TryGetImage` 零调用也成立（全仓 `ClipboardService.` 只有 2 个调用点）。<br>**须修正**：① 「唯一的真实消费者 AccountCard」不成立——`ClipboardService` 已被宿主侧的 `CardShellService` 接进 `ICardShellService`（`TryGetClipboardFiles` / `TrySetClipboardText`），而 `ICardShellService` 是 Contracts 契约、插件通过 `ICardHost.Shell` 就能拿到；② 因此「插件只好裸调」也不成立——插件**有**官方通道，真正缺的是契约里没有「读剪贴板文本」这个方法（只有读文件列表与写文本）。<br>**修法应改为**：给 `ICardShellService` 增加 `TryGetClipboardText`（顺带评估 contractsVersion），`AccountCard` 改走 `_host.Shell`；「把 ClipboardService 整体移到 UiKit」既非必要，也会让宿主侧实现重复一份。级别 P2 维持（偶发功能失败属健壮性，符合 SCOPE P2 口径）。 | `src/Ui/ClipboardService.cs:10`（namespace）、`:21-22`（Retries/RetryDelayMs）、`:98-113`（COMException 重试）、`:63` / `:80`（TrySetFiles / TryGetImage）；`src/Ui/CardShellService.cs:17,19`（宿主已接线）；`src/Contracts/Cards/CardHostServices.cs:12-37`（契约成员，确无读文本方法）；`src/Cards/CardPluginLoader.cs:465-476`（拒绝引用宿主程序集）；`src/Plugins/Account/AccountCard.cs:391-403`（裸调 + 无重试） |
| **W1-02 主渲染层裸 FontFamily 绕过 HudFont | **确认（P2 维持）** | `OverlaySurface.Apply` 确实用裸 `new FontFamily(style.FontFamily)` 赋给 `_canvas.FontFamily`；`HudFont` 类注释自陈「不能像系统字体那样直接 `new FontFamily("Noto Sans SC")` 解析，必须带 pack URI 才会加载嵌入副本」，而 `Resolve` 才把思源黑体映射到 `pack://application:,,,/./assets/fonts/#Noto Sans SC`。插件侧 `AccountCard` / `LyricsCard` 都走 `HudFont.Resolve`，同屏两套字体来源成立。补充证据（W1 未给）：`TextCanvas.FontFamily` 是普通属性，setter 只做 `ReferenceEquals` 比较、**不再解析**，`:827` 直接把它交给排版，所以裸族名确实一路穿到最终渲染，中间没有兜底。<br>**一处措辞需收紧**：W1 说 `IsNullOrWhiteSpace` 分支「永远走不到」——`StyleSettings.FontFamily` 默认值就是 `"Noto Sans SC"`、`Settings.Normalize` 又会把空值钉回该值，所以是「正常路径不可达」；但 `Apply` 是 public 且可接受任意 `Settings`，严格讲不能证明不可达。建议改为「正常路径不可达」，不影响结论。级别 P2 维持：观感不一致 + 违反「唯一入口」，但不影响功能与数据，不构成 P1。 | `src/Ui/OverlaySurface.cs:790-792`；`src/UiKit/HudFont.cs:10-13`（注释自陈）、`:31-45`（Resolve）、`:47-54`（pack URI）；`src/Ui/TextCanvas.cs:33`、`:229-233`（setter 不再解析）、`:827`（`family = _fontFamily`）；`src/Plugins/Account/AccountCard.cs:1521`、`src/Plugins/Lyrics/LyricsCard.cs:527,610`（插件走 Resolve）；`src/Contracts/Core/Settings.cs:55-58`、`:636`（默认值/归一化） |

---

## 复核口径说明

- 三条结论均为**确认**，级别不变（P2）。但三处细节需要 W1 修正：W1-07 的**论据与建议**（插件并非没有官方剪贴板通道，缺的是契约方法）、W1-06 的**建议**（漏了「保头 vs 保尾」这一合并前提）、W1-02 的一处**绝对化措辞**（「永远走不到」应为「正常路径不可达」）。
- 未复核 10 条 P3（不在本卡要求内）；未复核 W1-05 / W1-01 两条未抽中的 P2。
- 只读：未修改 `wheel-audit.md`、未改任何 `src/` 文件；未跑 build / selftest / 截图（口径由 Lead 串行收口）。
- 本会话 Bash 运行时不可用（`EXECUTOR_UNAVAILABLE`），所有定位改用只读 `ops_grep` / `ops_read_files`，等价于 `grep -n` + 读文件。

### overlay-audit-crosscheck

#### 交叉复核：W3 复核 W2（Contracts / Core / SelfTest / Metrics / Input / 卡片加载器）的 P0/P1

- 复核对象：`.tmp/audit/contracts-audit.md`（441 行，18 条发现 + 3 条待复核）
- 复核方式：**独立定位**（自己 grep/读文件，不复用作者行号），只读；未执行 build / selftest / 截图
- W2 的 P0 数量：**0**；P1 数量：**2**（W2-01、W2-02）→ 全部复核
- P0/P1 不足 3 条，按口径随机抽 3 条 P2：**W2-03、W2-05、W2-09**
- 复核者：uikit-audit（W5 卡作者，非 W2 作者本人）；未修改对方文件

## 结论总表

| 编号 | 原级别 | 结论 | 理由（一句话） | 核对位置 |
| --- | --- | --- | --- | --- |
| W2-01 | P1 | **确认 P1** | 损坏 + 备份失败分支确实没有置 `LastLoadReadOnly`，而唯一的保存闸门只认这个标志；`_loadFailed` 也不覆盖该路径，用户一次保存即用默认值覆盖损坏现场 | src/Core/ConfigStore.cs:130-135、:225、:375-380；src/Ui/SettingsWindow.Save.cs:76-86；src/Ui/SettingsWindow.Load.cs:25-33 |
| W2-02 | P1 | **确认 P1** | ThemeFile 五个 `Range` 与 `Settings.Normalize` 钳制区间确实不同；导出写的是 Normalize 后的原值，`Range` 越界即 `Fail()` → 自己的导出文件导不回来；往返自检取值全落在交集内故永远绿 | src/Core/ThemeFile.cs:501-506、:744-755、:1018-1028；src/Contracts/Core/Settings.cs:145-150；src/SelfTest.cs:952-970；src/Ui/SettingsWindow.xaml:1002、:1017 |
| W2-03 | P2 | **确认 P2**（证据升级） | 常量值确实写错：`0x800007D6` 是 `PDH_CALC_NEGATIVE_DENOMINATOR`，`PDH_NO_DATA` 是 `0x800007D5`——由本机 Windows SDK 头文件权威确认，不再依赖网页引用 | src/Metrics/PdhQuery.cs:19、:116-122、:128；`C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\um\PdhMsg.h:27-31、:55` |
| W2-05 | P2 | **确认 P2**（建议 Lead 考虑上调） | `requiredKinds` 只有 5 个、门槛是 `modules.Count >= 5`，而报告行写"9 个内置 Kind 齐全"；4 个插件加载失败仍判绿——符合 SCOPE §3「验证链说谎」 | src/SelfTest.cs:1956-1971、:2286；9 个 Kind 实际值见 src/Plugins/*/ 各 `override string Kind`（account / audio-visualizer / chat / command / data / dropstation / infotext / lyrics / media） |
| W2-09 | P2 | **降级 P3**（D1 → D4） | 键帽 PUA 区间只有**一个**定义（`Keycaps.First/Last`，T-16 唯一来源），`TextCanvas.IsKeycapChar` 与 `ParticleTextLayer.IsParticleGlyph` 都是引用同一对常量的谓词，不构成"≥2 处独立实现"；真正成立的只有 `Keycaps.IsKeycap` 的 `[Obsolete]` 死代码 | src/Contracts/Core/Keycaps.cs:16-22；src/Ui/TextCanvas.cs:130-133；src/Ui/ParticleTextLayer.cs:508-516 |

## 逐条核对要点

### W2-01 确认 P1
- 触发链复现（自己读的路径）：`brokenBackupFailed = !TryBackupBroken()`（:130）之后只写日志与 `LastLoadWarning`（:133-134），**没有** `LastLoadReadOnly = true`；真正的只读置位只出现在两处——I/O 读失败（:116）与更高 SchemaVersion（:182）。
- 落盘闸门两处都只看该标志：自动落盘 `if (!LastLoadReadOnly && !brokenBackupFailed)`（:225，仅影响启动时那一次）；`SaveCore` `if (LastLoadReadOnly) { … return false; }`（:375-380）。
- 设置窗侧无兜底：`TrySaveSettings` 的拒绝条件只有 `_loadFailed || _working is null`（Save.cs:76）与 `ConfigStore.LastLoadReadOnly`（:82）；而 `_loadFailed` 只在 `TryClone` 失败时置位（Load.cs:25-33），本路径 `TryClone` 是成功的。
- 记忆中的内存态：备份失败时 `if (!brokenBackupFailed)` 的恢复块被跳过（:147-163），`settings` 仍是 :97 的 `new Settings()` → 保存即把默认值写回原文件。**结论与建议（同时置只读）都成立**。
- 补充（不影响结论）：另有一条同源路径已被正确处理——归一化失败且本地备份失败（:196-219），但那里同样只置 `brokenBackupFailed`，最终仍靠 :225 拦"自动落盘"，不拦用户保存；建议修法与 W2-01 一并覆盖（一并置只读）。

### W2-02 确认 P1
- 五对区间逐一核对，全部不一致（Settings.Normalize ↔ ThemeFile.Range）：
  - decorationDensity `0–2` ↔ `0–1`
  - contourLevels `3–48` ↔ `4–30`
  - contourRelief `0.2–4.0` ↔ `0.5–1.8`
  - contourSmooth `0–6` ↔ `0–3`
  - contourMinLoopArea `0–5000` ↔ `0–400`
- 导出侧确认是**原值**：`industrial["contourLevels"] = style.ContourLevels;`（:502）等，没有二次钳制。
- 越界后果确认：`Range` 越界走 `Fail(key, "必须在 … 之间（当前 …）")`（:1018-1028），`Fail` 只写 `Error` 字符串——即导入被判非法。
- **触发可达性比原报告更强**（新增证据）：设置窗滑杆本身的区间就是 Normalize 区间——`ContourLevelsSlider Minimum="3" Maximum="48"`（SettingsWindow.xaml:1017）、`DecorationDensitySlider Minimum="0" Maximum="2"`（:1002）。用户不用改配置文件，拖到 40 就得到一个"能导出、不能导入"的主题。
- 自检为何绿：往返用例取 `ContourLevels = 14`、`DecorationDensity = 0.35`、`ContourRelief = 1.2`、`ContourSmooth = 3`、`ContourMinLoopArea = 55`（SelfTest.cs:952-958），全部落在交集内。

### W2-03 确认 P2（证据从"网页引用"升级为"本机 SDK 头文件"）
- 本机权威头文件（`PdhMsg.h`，Windows SDK 10.0.26100.0）原文：
  - `#define PDH_MORE_DATA 0x800007D2L`（:27）
  - `#define PDH_NO_DATA 0x800007D5L`（:30）
  - `#define PDH_CALC_NEGATIVE_DENOMINATOR 0x800007D6L`（:31）
  - `#define PDH_INVALID_DATA 0xC0000BC6L`（:55）
- 代码：`const uint PDH_NO_DATA = 0x800007D6;`（PdhQuery.cs:19）→ 名字与值不符，两个分支语义互换（:116 把"负分母"当"暂无数据"静默放过；真实"暂无数据"落到 :118 打 `读取计数器失败` 并返回 false）。
- 级别维持 P2：属于可观测噪声 + 偶发 0 值读数（`ReadSum` 路径），不构成数据损坏；未升级 P1。

### W2-05 确认 P2（并提请 Lead 裁量是否按「验证链说谎」上调）
- 断言范围：`string[] requiredKinds = { "infotext", "command", "media", "chat", "dropstation" };`（:1957），`registryOk = modules.Count >= requiredKinds.Length && missing.Count == 0 && metadataOk;`（:1971）→ 门槛是"至少 5 个模块 + 这 5 个 Kind 在 + 元数据齐"。
- 报告文案：`"OK（9 个内置 Kind 齐全；…）"`（:2286）。
- 内置 Kind 实测为 9 个：account / audio-visualizer / chat / command / data / dropstation / infotext / lyrics / media（各插件 `public override string Kind =>`）。
- 后果：account、data、lyrics、audio-visualizer 任一（甚至全部 4 个）加载失败时，`modules.Count` 降到 5 仍满足门槛 → `--selftest` 退出码 0 且打印"9 个内置 Kind 齐全"。
- 级别意见：维持 P2 可接受；但 SCOPE §3 把「验证链说谎」明列在 P1，而这里是**主自检门禁的假绿**，若 Lead 认为 `--selftest` 结果对外承诺更强，可上调 P1。修法极小（requiredKinds 补齐 9 个 + 文案与断言同源），并不影响定级紧迫性。

### W2-09 降级 P3（D1 → D4）：区间并非多套独立实现
- 区间的唯一来源在 `Keycaps`：`public const char First = '\uE000'; public const char Last = '\uE056';`（Keycaps.cs:16-17），类注释明确写"PUA 区间就是 First–Last，T-16：唯一来源"。
- `TextCanvas.IsKeycapChar`（:130-133）正文是 `c >= Keycaps.First && c <= Keycaps.Last`，注释还专门说明"边界取自 Keycaps.First/Last，不再手写数字"。
- `ParticleTextLayer.IsParticleGlyph`（:515-516）同样引用 `Keycaps.First/Last`，注释写明"这里直接按同一区间的常量判定"。
- 因此**不存在两套独立的区间数字**，不满足 SCOPE §1 的 D1 判据（"同一语义能力 ≥2 处独立实现"）。真正成立的缺陷只有一条：`Keycaps.IsKeycap` 带 `[Obsolete("C-19：死代码…")]`（:21-22）且全仓零调用 → **D4 死代码，P3**。
- 说明：这是本次唯一需要改判的条目；`[Obsolete]` + `TreatWarningsAsErrors` 也意味着它一旦被调用就会构建失败，因此不可能"暗地里"回到生产路径。

## 复核未覆盖的 W2 条目
- W2-04、W2-06~W2-08、W2-10~W2-18（P2/P3）按口径未逐条复核（P0/P1 仅 2 条，已补抽 3 条 P2）。
- 与本次结论相关的一条旁证（不作定级）：W2-02 修好后建议同时把 `SelfTest.CheckThemeRoundTrip` 的用例值改成各字段的 Normalize 上限，否则该缺陷仍可能以别的字段名复发——这属于 W2 的"建议"部分，复核不改变其级别。

### settings-audit-crosscheck

#### W4 交叉复核 W3（overlay-audit）— 只读独立一轮

- 任务：t9，复核 `.tmp/audit/overlay-audit.md` 的 P0 / P1
- 复核者：settings-audit（未修改对方文件；未跑 build / selftest / screenshot）
- 方法：**不信任作者行号**，全部位置由自己 `grep` / 读文件独立定位；对每条三选一（确认 / 降级 / 驳回）
- 结论：**W3 报告 P0 = 0 条、P1 = 0 条**（实测级别分布：P2 × 7 + P3 × 8 = 15，与作者摘要一致）。
  按卡片契约「P0/P1 不足 3 条时随机抽 3 条 P2」执行抽样复核。

## 抽样说明

从 7 条 P2（W3-01…W3-07）中抽 3 条。按题面「重点核 P/Invoke 常量、代次校验、双套玻璃路径这类容易被误判的条目」定向抽取前两条，
第三条按报告内序号取中位（W3-04）：

1. **W3-01**（双套玻璃路径 —— 题面点名的一类）
2. **W3-02**（同一设置项两套换算 —— 与题面「常量」类同源）
3. **W3-04**（粒子两套实现，D1 结构欠账，最易被过度断言的一类）

未抽中的 W3-03 / W3-05 / W3-06 / W3-07 见文末「未复核条目」。

---

## 复核结论总表

| 条目 | 结论 | 理由（摘要） | 核对位置（自查行号） |
| --- | --- | --- | --- |
| W3-01 | **确认**（P2），措辞需修正 1 处 | 「每卡一个定时器 + 每卡一个 Task + 每卡一份 BitmapSource」与「桌面路径全局单泵 + 共享位图」均成立；但「只共用 BoxBlur」不准确——兼容路径同样走 `GlassCapture.FindLayers`（跨卡 TTL 共享）与 `GlassCapture.Grab`，共享面是整个 GlassCapture 工具层，重复的是调度/缓冲/输出管线 | `src/Ui/OverlayWindow.xaml.cs:125`、`src/Ui/GlassRuntime.cs:231`、`:296`、`:339`、`:353`、`src/Ui/GlassFeed.cs:81`、`:321-329`、`:439`、`:477`、`src/Ui/GlassCapture.cs:445`、`:578-579` |
| W3-02 | **确认**（P2） | 两套换算逐式成立；`BlurRadius=0` 语义相反成立（桌面 `max(1,…)` 仍糊 1px，兼容 `radius=0` 跳过模糊）；3 组盒式 vs 1 组也成立 | `src/Ui/GlassFeed.cs:38`、`:212`、`:723-724`、`src/Ui/GlassCapture.cs:452`、`:571`、`:576-580` |
| W3-04 | **确认**（P2） | 5 组常量双向逐一命中；候选上限 12000 vs 40000、粒子 200–3000 vs 60–1600、收敛判定（逐粒子 allSnapped vs 平均距离）三处漂移全部成立 | `src/Ui/ParticleTextLayer.cs:29-46`、`:1091`、`:1097`、`:1106`、`:1111`、`src/UiKit/CardParticleText.cs:29-31`、`:110`、`:179`、`src/UiKit/ParticleTextSampler.cs:20-23` |

**定级维持率**：抽样 3 条 → 3 条确认、0 条降级、0 条驳回。W3 的 P2 段没有误报。

---

## W3-01 「兼容取样」与「桌面取样」是两条并行取样管线

| 项 | 内容 |
| --- | --- |
| **结论** | **确认 P2**（建议原报告改一处措辞，见下） |
| **理由** | ①每卡一实例：`OverlayWindow` 构造函数里 `new GlassRuntime(this)`，而 `OverlayWindow` 是每卡一个 → 定时器天然按卡复制；②兼容路径 `_glassTimer.Tick → CaptureGlass()`，`CaptureGlass` 内 `Task.Run` 一次/轮，产物是 `BitmapSource`；③桌面路径 `GlassFeed._pump` 是 **static** 字段（全局单泵），`CaptureAll()` 汇总所有 target 的并集矩形后**一次**取屏 + 共享 `WriteableBitmap`（`EnsureSharedSurface` + 128 对齐）；④成本模型相反这一点成立：N 卡时兼容路径是 N 个 timer / N 个 Task / N 张图，桌面路径是 1 泵 1 读 1 共享位图。 |
| **需修正** | 原报告「只共用 `BoxBlur`」与代码不符：兼容路径调用的是 `GlassCapture.FindLayers(...)`（注释明确其候选窗口列表**按短 TTL 跨卡共享**）与 `GlassCapture.Grab(...)`，两者都在 `GlassCapture` 里，`Grab` 内部才调 `BoxBlur`。准确表述应为「共享 `GlassCapture` 的取层/拼图/模糊工具层，但**各自持有**调度器、缓冲与输出管线」。这会让 W3-01 与它自己的 W3-05（同文件 `GlassCapture.Grab`）更自洽。 |
| **核对位置** | `src/Ui/OverlayWindow.xaml.cs:125`（每卡 new）<br>`src/Ui/GlassRuntime.cs:231`（`_glassTimer` 实例字段）、`:235`（Tick→CaptureGlass）、`:339`（Task.Run）、`:345`、`:353`（FindLayers + Grab）<br>`src/Ui/GlassFeed.cs:81`（`static DispatcherTimer _pump`）、`:321-329`（EnsurePump）、`:439-482`（CaptureAll 一次取屏 + EnsureSharedSurface）、`:477`（共享图 128 对齐）<br>`src/Ui/GlassCapture.cs:445`（`Grab` 签名）、`:578-579`（Grab 内 BoxBlur） |
| **补充（代次校验）** | 题面指定重点核代次校验：此处 `long gen = ++_captureGen` → `BeginInvoke` 内 `if (gen != _captureGen) return;`，2 秒看门狗先 `_captureGen++` 再放开 busy，旧代回来既不写 UI 也不清 busy。**该处代次校验正确，无隐藏缺陷**（不作为新条目上报，仅记录已核）。 |

## W3-02 同一个 `BlurRadius` 两套换算、`0` 含义相反

| 项 | 内容 |
| --- | --- |
| **结论** | **确认 P2** |
| **理由** | 逐式核对：桌面侧 `Downscale = 2`，`radius = max(1, round(blur/2))` → `blur=0` 仍得 1，仍会跑一次 H+V；兼容侧 `divisor = clamp(round(blur/12)+2, 2, 4)`，`radius = round(blur / max(2, divisor))`，且 `radius > 0` 才模糊、`for pass < 3` 跑 3 组。故 `blur=0` 时桌面「糊 1px」、兼容「完全不糊」，语义确实相反。默认 18 复核：divisor = round(1.5)+2 = 4，radius = round(18/4) = round(4.5) = **4**（.NET 银行家舍入），与原报告「≈4」一致；桌面 18/2 = 9。观感差异（1/4 缩略图 + 3 组 vs 半分辨率 + 1 组）成立。 |
| **核对位置** | `src/Ui/GlassFeed.cs:38`（Downscale=2）、`:212`（radius 下限 1）、`:723-724`（1 组 H+V）<br>`src/Ui/GlassCapture.cs:452`（divisor 公式）、`:571`（radius 无下限）、`:572-581`（3 组 + 逐组 H/V）<br>`src/Ui/GlassRuntime.cs:329`（兼容侧取同一 `BlurRadius`） |

## W3-04 粒子聚字两套完整实现

| 项 | 内容 |
| --- | --- |
| **结论** | **确认 P2**（D1 定性、定级均合适） |
| **理由** | ①常量同源已双向核对（宿主与 UiKit 各有一份，值完全相同）：`FrameMs=33`、`SnapDistance=0.6`、`FadeMs=160`、`AlphaThreshold=24`、`MaxSamplePixels=2_000_000`、采样位图 64 对齐；②上限漂移成立：宿主 `MaxCandidatePoints=12000` / `MinParticles=200` / `MaxParticles=3000`，UiKit `MaxCandidatePoints=40000` / 粒子 60–1600；③收敛判定确实不同：宿主逐粒子 `|dx|≤0.6 && |dy|≤0.6` 累加 `allSnapped`，UiKit 用平均距离 `if (mean < SnapDistance)`；④UiKit 注释确有「宿主信息卡以后要复用同一套指数收敛…只依赖这个类即可」，即统一是既定意图但未落地 → 符合 AGENTS §4.1「粒子层典型不要重复造」。<br>细节修正（不影响定级）：UiKit 的响应系数是**字面量** `24.0`（`ParticleField.cs:150` 的 `Math.Exp(-dt * 24.0 * …)`），不是常量；说「响应系数 24 两处各写一份」时应表述为「宿主为 `Responsiveness=24.0` 常量，UiKit 为内联字面量 24.0」。 |
| **核对位置** | `src/Ui/ParticleTextLayer.cs:29`、`:30`、`:31`、`:32`、`:33`、`:35`、`:37`、`:40`、`:46`、`:63`、`:1090-1091`、`:1097`、`:1106`、`:1111`<br>`src/UiKit/CardParticleText.cs:29-31`、`:110`、`:179`<br>`src/UiKit/ParticleTextSampler.cs:20-23` |

---

## 附：P/Invoke 类条目抽验（P3，非抽样主体，不下正式结论）

题面要求重点核 P/Invoke 常量。P0/P1 为 0，而 W3 的 P/Invoke 类断言都在 P3 段，因此顺带对其中一条可机械验证的做了低成本的独立抽验：

- 断言：`DeleteObject` / `DeleteDC` / `DestroyWindow` 缺 `SetLastError` 却读取 `Marshal.GetLastWin32Error()`。
- 抽验结果：**成立**。`GlassFeed.cs:1246-1247`、`:1249-1250` 与 `GlassBackdrop.cs:513-514` 的 `[DllImport]` 均**没有** `SetLastError = true`，而调用点 `GlassFeed.cs:858`、`:864`、`GlassBackdrop.cs:283` 都读了 `Marshal.GetLastWin32Error()`（此时该值不保证是目标 API 的错误码）。
- 说明：此项属 W3 的 P3，不在本次抽样范围，故不改变其定级；仅确认其技术前提为真，供 Lead 定级时参考。

---

## 未复核条目（预算内未展开）

| 条目 | 级别 | 未复核原因 |
| --- | --- | --- |
| W3-03 投影留白三套口径 | P2 | 需同时核对 `OverlaySurface` / `GlassFeed` / `OverlayWindow.CardHeight` / `CardLayoutCoordinator` 的推导式（含 `spacing+8` 的算术链），是最耗时的一条，超出本轮 ≤20 分钟预算；建议由第二位复核者专核其**算术**（该条结论若错，通常错在推导而非事实） |
| W3-05 每帧新建 BitmapSource + ImageBrush | P2 | 其核心事实（`GlassCapture.Grab` 内 `BitmapSource.Create` + `Freeze`）在本次核 W3-01/W3-02 时**已顺带读到**（`GlassCapture.cs:583-585`），与断言一致；未展开 `OverlaySurface.SetGlass` 的引用比较与分配计数 |
| W3-06 文字描边重建几何 | P2 | 未展开 `TextCanvas.OnRender` |
| W3-07 `SetCommandInfo` 空方法 | P2 | 未展开；该条属性为「空方法 + 调用点白做工作」，易验证，风险低 |

---

## 覆盖说明

- **读过的文件**：`.tmp/audit/overlay-audit.md`（1–240 行的 P2 段全文）；`src/Ui/GlassRuntime.cs`（296–400 片段）；`src/Ui/GlassFeed.cs`（200–229、430–489、1240–1253 片段）；`src/Ui/GlassCapture.cs`（440–479、555–594 片段）；`src/Ui/GlassBackdrop.cs`（510–521 片段）；`src/Ui/ParticleTextLayer.cs` 与 `src/UiKit/{CardParticleText,ParticleTextSampler,ParticleField}.cs`（仅常量与收敛相关行，经 grep 定位）。
- **跑过的命令**：`ops_grep` 共 8 次（定时器/泵/task 结构、粒子常量双向、`Downscale`、`MaxCandidatePoints`、P/Invoke 声明形态、`GetLastWin32Error` 邻近性），全部按 `扫描文件数 / 命中数` 记录于各条「核对位置」。
- **口径**：只覆盖 3 条抽样 P2 + 1 条 P3 的抽验；**不得**据此认为 W3 全表无问题。抽样 3 条全部确认，说明 W3 的 P2 段在「事实层」可靠；W3-01 的措辞偏差与 W3-04 的常量表述偏差属修改建议，不影响定级。

### uikit-audit-crosscheck

#### 交叉复核：W5 复核 W4（设置窗 / 主题外观 / 热键 / 托盘 / 编辑器 / 动效）的 P0/P1

- 复核对象：`.tmp/audit/settings-audit.md`（592 行，W4-01..W4-22，P2×7 / P3×15）
- 复核方式：**独立定位**（自己 grep/读文件，不复用作者行号），只读；未执行 build / selftest / 截图
- W4 的 P0 数量：**0**；P1 数量：**0** → 按口径随机抽 3 条 P2 复核
- 抽样：**W4-01**（XAML 区间 vs Normalize 区间）、**W4-03**（硬编码圆角 vs 外观包令牌）、**W4-05**（字体兜底 vs 迁移方向）——前两条正对"XAML 默认值与代码默认值是否真的不一致"，另按本轮重点额外抽验 2 条硬编码颜色类断言（W4-10、W4-19，仅抽查不计入定级样本）
- 复核者：uikit-audit（W5 卡作者，非 W4 作者本人）；未修改对方文件

## 结论总表

| 编号 | 原级别 | 结论 | 理由（一句话） | 核对位置 |
| --- | --- | --- | --- | --- |
| W4-01 | P2 | **确认 P2** | 8 个滑块的 XAML 区间与 `Settings.Normalize` 区间**逐项都不一致**，且 `LoadUi` 灌值 / `ReadUiCore` 写回两条链路都在，WPF 夹值后静默改小配置成立 | src/Ui/SettingsWindow.xaml:665、:699、:728、:740、:759、:869、:1190、:1508；src/Contracts/Core/Settings.cs:49、:51、:52、:59、:60、:64、:84、:159；src/Ui/SettingsWindow.Load.cs:85-137（灌值）、:566-622（写回） |
| W4-03 | P2 | **确认 P2** | 代码确实把 `WindowFrame.CornerRadius` 写成 22、内容裁切写成 21，而 XAML 两处都绑 `SettingsWindowRadius`；arknights / wuling 的 `WindowRadius = 4` 被覆盖，硬边永不生效 | src/Ui/SettingsWindow.xaml.cs:247、:257（另 :226、:229-235、:238 为三处调用点）；src/Ui/SettingsWindow.xaml:15、:212；src/Ui/SettingsAppearanceRuntime.cs:35；src/Core/SettingsAppearanceCatalog.cs:20、:65、:110 |
| W4-05 | P2 | **降级 P3**（D2 事实成立，后果需改写） | 兜底链确实写死 `Microsoft YaHei UI`、方向与 `Normalize` 相反；但保存前 `SaveCore` 会 `settings.Normalize()`，YaHei 会被立刻迁回 `Noto Sans SC`，**磁盘不会留下旧默认**，故"把旧字体写回配置"这一后果不成立 | src/Ui/SettingsWindow.Appearance.cs:428-432；src/Ui/SettingsWindow.Load.cs:564-565；src/Contracts/Core/Settings.cs:53-58；src/Core/ConfigStore.cs:384-385 |
| W4-10 | P3 | **属实**（抽查，不改级别） | `IsSelected` 触发器里确实写死 `#1D1D1D`，同语义的 Arknights recipe 走 `AccentText` 令牌 | src/Ui/SettingsWindow.xaml:46-50；src/Ui/Theme.xaml:8、:106；src/Core/SettingsAppearanceCatalog.cs:79；src/Ui/SettingsTheme.cs:19 |
| W4-19 | P3 | **属实，但处数应为 7 处**（抽查，不改级别） | `#0B1020` 字面量实测 7 处（不含 SelfTest 的 2 处断言），报告写"6 处"少算一处 | src/Contracts/Core/Settings.cs:105、:106、:974；src/Ui/Theme.xaml:30；src/Ui/SettingsWindow.Theme.cs:476；src/Ui/SettingsWindow.xaml.cs:67、:91 |

## 逐条核对要点

### W4-01 确认 P2（8/8 项逐一对上）
- XAML 侧实测（grep `x:Name="..."` 取 Min/Max，全部与报告一致）：
  `FontSizeSlider 8–48`(:665)、`IconScaleSlider 0.6–2.2`(:699)、`PaddingSlider 2–40`(:728)、`LineHeightSlider 0–60`(:740)、`OutlineSlider 0.4–6`(:759)、`CornerSlider 0–30`(:869)、`LoopDurationSlider 600–10000`(:1190)、`FixedWidthSlider 0–1600`(:1508)。
- Normalize 侧实测：`FontSize 6,96`(:49)、`Padding 0,80`(:51)、`LineHeight 0,120`(:52)、`OutlineThickness 0.2,10`(:59)、`FixedWidth 0,4000`(:60)、`IconScale 0.5,3`(:64)、`CornerRadius 0,60`(:84)、`LoopDurationMs 600,20000`(:159)。
- 链路成立：`FontSizeSlider.Value = s.Style.FontSize;`（Load.cs:85，WPF 赋 `Slider.Value` 即夹到 Min/Max）→ 用户点保存时 `s.Style.FontSize = Math.Round(FontSizeSlider.Value);`（Load.cs:566）。其余 7 项同构（Load.cs:86/92/93/94/124/133/137 与 :567/579/580/581/609/618/622）。
- 结论：不是"文档想象"，是**可复现的静默改小**（如 `fontSize:60` → 滑块夹到 48 → 保存写 48）。级别 P2 恰当。

### W4-03 确认 P2
- 覆盖点确认（硬编码在 `UpdateFrameClip`，非绑定）：`WindowFrame.CornerRadius = new CornerRadius(maximized ? 0 : 22);`（xaml.cs:247）、`new RectangleGeometry(new Rect(0, 0, width, height), 21, 21)`（:257）。
- 被覆盖的令牌确实存在且值为 4：`SettingsAppearanceCatalog.cs:20` 默认 `WindowRadius = 22`、`:65`（arknights）与 `:110`（wuling）都是 `4`；`SettingsAppearanceRuntime.cs:35` `resources["SettingsWindowRadius"] = new CornerRadius(pack.WindowRadius);`。
- 两处 XAML 绑定确认：`WindowChrome ... CornerRadius="{DynamicResource SettingsWindowRadius}"`（:15）与 `WindowFrame ... CornerRadius="{DynamicResource SettingsWindowRadius}"`（:212）。
- 覆盖时机确认（不是"只在最大化时"）：`Loaded += … UpdateFrameClip()`（:226）、`OnStateChanged` 同步+补一次（:229-235）、`FrameContentSizeChanged`（:238）。即普通窗口一次 SizeChanged 就会把 22 写回，`DynamicResource` 让位于代码本地值。
- 结论：chrome 4 / 边框 22 / 内容 21 三套半径并存，arknights、wuling 的硬边不可见。**P2 成立**（视觉承诺失效，不影响数据）。

### W4-05 降级 P3（事实成立，后果被 Normalize 兜住）
- 事实成立部分：`ApplyFontList` 兜底链是"精确匹配 → `Microsoft YaHei UI` → 第一项"（Appearance.cs:428-432），第三级之前确实硬编码旧默认；`ReadUiCore` 无条件把下拉选中项写进配置：`s.Style.FontFamily = font.Family;`（Load.cs:565）。
- **后果不成立部分（本次改判的关键）**：设置窗保存走 `_onApply(s)`（Save.cs:112）→ 宿主 `ApplySettings` → `ConfigStore.Save` → `SaveCore`，而 `SaveCore` 第一件事就是 `settings.Normalize(); NormalizeCards(settings);`（ConfigStore.cs:384-385）；`Settings.Normalize` 会把 `Microsoft YaHei UI` / `微软雅黑` 一律迁成 `Noto Sans SC`（Settings.cs:56-58）。因此 **YaHei 不可能留在 settings.json 里**，报告说的"把旧字体写回配置"在磁盘层面被抹掉了。
- 仍然成立、且值得修的残留影响（建议按此改写该条）：
  1. 兜底方向与迁移方向相反：应兜到嵌入的 `Noto Sans SC`，而不是已废弃的 YaHei（OFL / 嵌入字体策略也要求如此）；
  2. 用户原先选择的字体（本机缺失）会被静默替换成 `Noto Sans SC`，设置窗当时显示的却是"Microsoft YaHei UI"，界面、内存、落盘三者短暂不一致；
  3. `Settings.Normalize` 与设置窗 UI 各自维护一份"默认字体"认知，这才是真正的 D2 根因（修法：兜底也调 `HudFont`/同一常量）。
- 级别：由 P2 降 **P3**。理由：无可观察的数据/功能损坏（落盘值被 Normalize 归一），只残留一致性瑕疵与"缺字体无提示"的体验问题。若作者坚持 P2，请把"后果"整段替换为上面三点，不能保留"写回旧默认"的表述。

### 硬编码颜色清单抽查（非定级样本，用于回答本轮重点）
- **W4-10 属实**：`SettingsWindow.xaml:46-50` 的 `ControlTemplate.Triggers` 里 `<Setter Property="Foreground" Value="#1D1D1D" />` 就是导航选中态；同语义处 `Theme.xaml:106` 用 `{DynamicResource AccentText}`，令牌默认 `#111111`（Theme.xaml:8、SettingsTheme.cs:19），Arknights 暗色为 `#0B0B0C`（SettingsAppearanceCatalog.cs:79）。"同一语义两份取值"成立。
- **W4-19 属实但数字偏小**：`#0B1020` 在 `src/` 下共 7 处字面量——`Settings.cs:105`（日志文案）、`:106`（回落赋值）、`:974`（字段默认）、`Theme.xaml:30`（PreviewBg 画刷）、`SettingsWindow.Theme.cs:476`（重置按钮）、`SettingsWindow.xaml.cs:67`（字段）、`:91`（无 live 时兜底）。报告写"6 处"，建议改成 7 处或注明"不含日志文案"的口径；结论（同一默认值多处硬编码、与 `PreviewBg` 画刷无引用关系）本身成立。
- 附带核对了 W4-21 的清单口径说明：`#1D1D1D` 已在 W4-10 单列、渐变三处标注为 `OpacityMask` 可接受例外，与代码一致（`:1616-1618` 区域未逐行读，按同文件其他条目未见反例）。

## 复核未覆盖的 W4 条目
- W4-02、W4-04、W4-06、W4-07（P2）与 W4-08~W4-09、W4-11~W4-18、W4-20~W4-22（P3）按口径未逐条复核（W4 无 P0/P1，已抽 3 条 P2 + 2 条硬编码抽查）。
- 一条跨卡提示（不计入 W4 定级）：W4-01 与我在 W5 复核 W2 时发现的 W2-02 是同一类根因——**同一组数值区间在多处各写一遍字面量**（这里 XAML 滑块 vs `Settings.Normalize`，W2-02 是 `ThemeFile.Range` vs `Settings.Normalize`）。修法建议统一为"区间常量只在 Settings 定义一次，XAML/ThemeFile 引用它"，可一并消掉两条。

### plugins-audit-crosscheck

#### W5 交叉复核（复核人：plugins-audit / W6 卡）

- 复核对象：`.tmp/audit/uikit-audit.md`（W5，UiKit / 媒体 / 音频）
- 复核方式：**只读、独立一轮**。不采信 W5 给出的结论与行号，全部自己用 `ops_grep` / `ops_read_files` 重新定位后核对。
- 抽样规则：W5 报告 P0/P1 = 0 条（P2×7、P3×6）。按任务书「P0/P1 不足 3 条时随机抽 3 条 P2」执行，另按重点追加 1 条 P2（W5-01）与两个专项（媒体/音频生命周期、「预留 API 被误报为死代码」）。
- 抽样方法（可复现）：7 条 P2 按编号升序排列 `W5-01、02、03、05、06、09、12`，取第 1、3、7 位 → **W5-01、W5-03、W5-12**；再按任务书「重点核预留 API」追加 **W5-09**（唯一涉及「曾实现、后被关闭」的公共 API 条目）。共 4 条 P2 + 2 个专项。
- 结论分布：**确认 3 条、降级 1 条、驳回 0 条**；另发现 **W5 漏报 1 条（P3）**。W5「无 P0/P1」的判断经抽查**成立**。

---

## 一、逐条结论表

| 条目 | W5 原级 | 结论 | 理由（一句话） | 核对位置 |
| --- | --- | --- | --- | --- |
| W5-01 四角 L 括号两套绘制 | P2 | **确认** | 两处参数确实分叉：控件版 26/18/1.6，`CliEntryPanel` 手绘版 22/16/1.4 + alpha 150，且手绘版是 8 条 `DrawLine` 独立实现，D1 成立 | `CornerBrackets.cs:41-62`、`CliUi.cs:254-281` |
| W5-03 仪表/圆环两套弧线且仪表不吃形态 | P2 | **降级 → P3** | D1 事实全部成立（两份 `Ratio` 逐字相同、两份 `DrawArc`、`CardGauge` 端头写死 Round），但 W5 给出的**用户可见后果不可达**：`CardGauge` 全仓唯一消费者是自检，与 W5 自己的「预留 API」排除清单自相矛盾 | `CardDataControls.cs:469-474`、`:683-688`、`:496-500`、`:829-833`、`CardDataSelfTest.cs:71`、`ui-control-catalog.md:99/208` |
| W5-09 HudDialog 的 icon/showIcon 已成死参数 | P2 | **确认** | `BuildBody` 全仓唯一调用点恒传 `None`，`IconOf` 与图标分支确为不可达；`showIcon` 全程只透传不读取。补充：调用点比 W5 写的更多，且**插件侧也在传**（见 §二.2） | `HudDialog.cs:391-393`、`:417`、`:492-524`、`:902-909` |
| W5-12 `ThemeResolver.Resolve` 在 OnRender 每帧调用 | P2 | **确认** | `CardGauge` / `CardProgressRing` 的 `OnRender` 每次都 `Resolve`，而图表控件在 `ApplyStyle` 缓存 `_tokens`，同族两套做法属实；补频率上界说明（见 §二.3） | `CardDataControls.cs:436-437`、`:616`、`:1234`；`CardChartControls.cs:333/454/511/672/754/908` |
| 专项 A：媒体/音频生命周期 | W5 称无 P0/P1 | **成立** | 抽两条最危险路径（回环采集线程、ffmpeg 读线程）均有界、代次作废、不双释放、不在 UI 线程无界 Join | `AudioCaptureService.cs:165-187/189-207`；`FfmpegPlayer.cs:1400-1423/1426-1452` |
| 专项 B：预留 API 被误报为死代码 | — | **未发现此类误报** | W5-14 的两处是方法内 `catch { }`（非预留 API）；`HudDialogIcon` 按 D3 处理而非 D4，判定与 SCOPE §2.1 一致。但存在**反向**问题：用被豁免控件当 P2 的可见后果 → 即 W5-03 | 见 §二.1 |
| 专项 C（W5 漏报） | — | **新增 P3** | 插件指南速查表把 `Cap` / `Shape` 并入 `CardGauge`/`CardProgressRing` 共用行，而 `CardGauge` 没有这两个属性；同文件精确清单却是对的，两处自相矛盾 | `docs/guides/dll-card-plugin-guide.md:400` vs `:825-829`；`CardDataControls.cs:405-411` |

---

## 二、逐条核对细节（含代码证据）

### 1. W5-03 → 降级 P3（D1 成立，但后果不可达）

**成立的部分（我独立复现）**：
```csharp
// CardDataControls.cs:469-474（CardGauge.Ratio）
double Ratio() { double span = _maximum - _minimum; if (Math.Abs(span) < 1e-9) return 0;
                 return Math.Max(0, Math.Min(1, (_value - _minimum) / span)); }

// CardDataControls.cs:683-688（CardProgressRing.Ratio）—— 与上面逐字相同
double Ratio() { double span = _maximum - _minimum; if (Math.Abs(span) < 1e-9) return 0;
                 return Math.Max(0, Math.Min(1, (_value - _minimum) / span)); }

// CardDataControls.cs:496-500  CardGauge 的端头写死 Round，且形参里根本没有 cap
var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

// CardDataControls.cs:829-833  CardProgressRing 的同一函数多了 cap 形参
var pen = new Pen(brush, thickness) { StartLineCap = cap, EndLineCap = cap };
```
两份 `DrawArc` 签名也确实不同（`:476` static 7 参无 cap / `:809` static 8 参带 cap），D1「同一语义两处独立实现」成立。

**但不能维持 P2 的部分**：W5 写的后果是「同一张卡片里『环是分段直角、仪表弧是圆头』」，这是**用户可观察的错误**——只有当 `CardGauge` 真的出现在某张卡上时才成立。实际核对：

- `CardGauge` 在 `src/` 内的全部引用只有 5 处：定义（`CardDataControls.cs:381/387/398`）+ 自检（`CardDataSelfTest.cs:71/74`）——**没有任何宿主或插件生产调用点**；
- W5 自己的排除清单第 2 条把 `CardGauge` 列为「🟡 预留、不作 D4」，`ui-control-catalog.md:99` 与 `:208` 同样标 🟡「仅自检」；
- 唯一非自检使用是 `samples/UiKitGallery/GalleryView.cs:134`（画廊演示工程，按 AGENTS §11 不进主仓库构建）。

即：这条 finding 一边把 `CardGauge` 认定为「预留、无消费者」，一边又把它「不吃形态令牌」当作 P2 的用户可见后果 —— 两者不能同时成立。按 SCOPE 定级口径，「可维护性 / 未来接线时才暴露」应对应 **P3**。

**降级后的正确表述（建议 Lead 采用）**：D1 成立（两份 `Ratio` + 两份 `DrawArc` 可合并）；`CardGauge` 端头写死 Round 属「预留控件尚未接入形态令牌」，在其获得生产消费者之前不产生用户可见不一致，因此记 P3，并注明「一旦接线就会与 `CardProgressRing` 观感不一致」。保留 P2 的唯一情形是决定「立即给 CardGauge 接线」。

### 2. W5-09 → 确认 P2（并补充调用面）

**不可达性我独立验证**（全仓 grep `BuildBody` 仅 2 个命中，都是 HudDialog.cs 自身）：
```csharp
// HudDialog.cs:417  唯一调用点，实参恒为 None
Grid body = BuildBody(theme, message, HudDialogIcon.None);

// HudDialog.cs:498-524  icon != None 的分支因此不可达；IconOf(:902-909) 只在这里被调用
if (icon != HudDialogIcon.None) { (Color role, string glyph) = HudDialogTheme.IconOf(icon); ... }
```
`showIcon` 在 `:99`（`Show` 签名）→ `:109`（传窗口）→ `:309/:326`（窗口 → 面板）→ `:393`（面板签名）之后**再无任何读取**（全仓 grep `showIcon` 仅这些命中 + `CardStatus._showIcon` 同名字段，互不相关）。

**补充（不影响结论，但影响修复面）**：W5 写「宿主三处仍在传」，实际更多，且**插件也在传**：
- 宿主：`Screenshots.cs:626/630/634/637`（4 处，含 `showIcon: true`）、`SettingsWindow.xaml.cs:672-674`、`SettingsWindow.Cards.cs:175-176`；
- **插件**：`src/Plugins/DropStation/StationFileActions.cs:155` 传 `HudDialogIcon.Warning`。

这条补充正好印证 W5 的建议是对的：`HudDialogIcon` 已经出现在**插件源码的调用面上**，删除属插件 ABI 变更，必须先按 AGENTS §4 评估 `apiVersion`，或如 W5 所写先标 `[Obsolete]` 保留一个版本。级别维持 P2。

### 3. W5-12 → 确认 P2（补频率上界）

```csharp
// CardDataControls.cs:436-437  CardGauge.OnRender 每次都重算
StyleSettings style = _style ?? new StyleSettings();
ThemeTokens tokens = ThemeResolver.Resolve(style);

// CardDataControls.cs:616  CardProgressRing.OnRender 同样如此
// 对照 CardChartControls.cs:454 / 672 / 908：图表控件在 ApplyStyle 里缓存 _tokens
```
「同一控件族两套做法」事实成立，P2（可观测的效率损耗）维持。

需要补一句上界说明：W5 写「约 1–60 次/秒」，其中 60/s 只在拖动/换肤连续重绘或宿主逐帧刷新时出现；**数据仪表卡稳态约 4 次/秒**——`DataGaugeView` 的定时器是 250 ms（`DataGaugeView.cs:97-101`），且 `Refresh()` 有 `snapshot.Timestamp == _lastStamp` 的同值短路（`:146`）。不影响定级，但复核者会问「哪来 60/s」，建议正文里写清来源。

### 4. W5-01 → 确认 P2（两套参数逐字复现）

```csharp
// CornerBrackets.cs:48-53  控件版 ChatStyle
if (value) { _horizontalArm = 26; _verticalArm = 18; _thickness = 1.6; }

// CliUi.cs:264-270  CliEntryPanel 手绘版（同一设计稿）
const double inset = 4;
const double hArm = 22;
const double vArm = 16;
var brush = new SolidColorBrush(Color.FromArgb(150, _foreground.R, _foreground.G, _foreground.B));
var pen = new Pen(brush, 1.4);
// :273-280  随后 8 条 dc.DrawLine 自己画四角
```
两叠参数、两套绘制、`CliEntryPanel` 未挂 `CornerBrackets`，W5 的 D1 判定与「改一处漏一处」的后果都成立，P2 维持。

---

## 三、专项 A：媒体 / 音频生命周期（专项核查 W5 的「无 P0/P1」结论）

抽查两条最容易出 P1 的路径（线程 + 原生句柄 + UI 线程交界），结论：**没有发现被 W5 漏掉的 P0/P1**。

**(1) WASAPI 回环采集线程** —— `AudioCaptureService.cs:165-207`
```csharp
public void Stop()
{
    lock (_lifecycleLock) { _stop = true; Interlocked.Increment(ref _generation); thread = _thread; _thread = null; }
    IntPtr handle = _stopEvent;
    if (handle != IntPtr.Zero) WasapiInterop.SetEvent(handle);
    if (thread is not null && thread != Thread.CurrentThread)
    {
        bool exited = thread.Join(600);          // 有界，不是无界 Join
        if (!exited) Log.Warn("音频回环：采集线程未在 600 ms 内退出，收尾交给它自己完成（不重复释放）");
    }
}
public void Dispose()
{
    if (_disposed) return; _disposed = true; Stop();
    lock (_lifecycleLock)
    {
        Thread thread = _thread; bool alive = thread is not null && thread.IsAlive;
        if (!alive && _stopEvent != IntPtr.Zero) { /* 才 CloseHandle */ }
    }
}
```
判断：`_stop` + `Interlocked.Increment(_generation)` 双重作废旧代，`SetEvent` 唤醒阻塞读取，`Join(600)` 有界且超时只 Warn —— 符合 AGENTS §6.3「禁止 UI 线程无界 Join；超时移交后台收尾」。`Dispose` 只在 `!thread.IsAlive` 时关句柄，避免与在途线程双释放。**无 P1 级问题。**

**(2) ffmpeg 读线程** —— `FfmpegPlayer.cs:1400-1452`
```csharp
lock (_sync) { _run++; _ended = false; }      // 作废旧代，晚归帧/失败一律丢弃（P2-18）
ResetFramePipeline();                          // 回收待取帧
StopAudio(); KillProcess();
Thread reader = _reader; _reader = null;
DetachJoin(reader);                            // 零等待 Join(0) → 未退出则 Task.Run 后台最多等 2s，只写日志
```
判断：不在调用线程（常为 UI 线程）阻塞，注释显式记录了历史评审（审阅 §20 / P2-18），与 AGENTS §6.3 一致。**无 P1 级问题。**

结论：W5 关于媒体/音频链路「未发现多套帧管线 / 多套重采样、无 P0/P1」的整体判断，在我抽查的两条最危险路径上**成立**。

## 四、专项 B：「预留 API 被误报为死代码」

按 W5 自己写的判定规则（三条齐备才算预留）与我重读的 SCOPE §2.1 核对：

- **未发现把预留 API 当死代码上报的误报**。W5-14 报的两处空 `catch` 是方法体内的 `catch { }`（`CardDataControls.cs:1407`、`CliUi.cs:806`），不是公共 API，与预留豁免无关。
- `HudDialogIcon` / `showIcon` 被 W5 明确定为 **D3 历史遗留**而非 D4 死代码，并给了理由（曾实现、2.45.5 被强制关闭、签名保留、调用方仍在传），这一判定**正确且与 SCOPE §2.1 不冲突**（预留 = 尚无实现；这里是有实现被关闭）。
- **但存在一处反向问题**：W5 把「被自己豁免的预留控件」`CardGauge` 用作 P2 finding 的**用户可见后果**（见 §二.1）——豁免了它的「没人用」，却仍按「有人在用」估后果。这是本次交叉复核唯一需要改判的地方。

## 五、专项 C：W5 漏报 1 条（P3，文档/实现不一致）

**W5-X1（我新增，建议并入主线，编号由 Lead 定）插件指南速查表把 `Cap` / `Shape` 算成 `CardGauge` 的属性，实际不存在**

- 维度：D2
- 级别：P3
- 位置：`docs/guides/dll-card-plugin-guide.md:400`；对照同文件 `:825-829` 与 `src/UiKit/CardDataControls.cs:405-411`
- 触发：第三方插件作者按 §6.6「控件速查表」写代码
- 后果：照这一行写 `gauge.Shape = CardMeterShape.Segmented`（或 `gauge.Cap = ...`）会**编译失败**，因为 `CardGauge` 的公共属性只有 `Value / Minimum / Maximum / Label / Unit / ValueFormat / Tone`；`Cap`（`:554`）与 `Shape`（`:569`）只属于 `CardProgressRing`。同一份文档 §6.6.4 的精确清单（`:825-829`，没有 Cap/Shape）是对的，两处自相矛盾。
- 证据：
  ```
  // dll-card-plugin-guide.md:400（速查表，两控件合并成一行，Cap/Shape 未区分归属）
  | `CardGauge` / `CardProgressRing` | `Value`、`Label`、`Unit`、`ValueFormat`、`Cap`、`Shape`、`ApplyStyle` | 仪表 / 圆环（`Shape` 选直角/圆角/分段…） |

  // dll-card-plugin-guide.md:827（同文件精确清单，正确）
  - `Value` / `Minimum` / `Maximum` / `Label` / `Unit` / `ValueFormat` / `Tone`；
  ```
  ```csharp
  // CardDataControls.cs:405-411  CardGauge 的公共属性面：没有 Cap，没有 Shape
  public double Value; public double Minimum; public double Maximum;
  public string Label; public string Unit; public string ValueFormat; public CardBadgeTone Tone;
  ```
- 建议：速查表该行拆成两行（或在 `Cap`/`Shape` 后注明「仅 Ring」）。

> 说明：这条与 W5-03 是同一块代码的相邻问题但**不是同一条**——W5-03 讲实现内两套弧线（D1），本条讲文档承诺了不存在的属性（D2）。若 Lead 决定把 W5-03 的「CardGauge 不吃形态令牌」改写成「预留控件未接令牌」，则本条正好补上它真正的对外影响面：**误导插件作者**，而不是误导用户。

---

## 六、复核覆盖说明

- **读过（全文/整段）**：`src/UiKit/HudDialog.cs`（380-439、480-539、890-910）、`src/UiKit/CardDataControls.cs`（381-425、420-519、520-559、660-719、800-839）、`src/UiKit/CornerBrackets.cs`（30-104）、`src/UiKit/CliUi.cs`（250-294）、`src/UiKit/Audio/AudioCaptureService.cs`（126-235）、`src/UiKit/Media/FfmpegPlayer.cs`（1400-1460）、`docs/guides/dll-card-plugin-guide.md`（396-409、820-841）、`docs/guides/ui-control-catalog.md`（99/208 行，经 grep 定位）、`samples/UiKitGallery/GalleryView.cs`（133-134，经 grep 定位）。
- **检索命令（只读）与命中数**：
  - `HudDialogIcon|showIcon|IconOf` → 47 命中（据此确认 `icon` 只有 1 个消费点、`showIcon` 0 个读取点，以及插件侧 `StationFileActions.cs:155` 的调用）
  - `BuildBody|new CardGauge|CardGauge\b` → 9 命中（据此确认 `BuildBody` 唯一调用点、`CardGauge` 无生产消费者）
  - `CardGauge`（含 samples/docs）→ 20 命中（据此确认唯一非自检使用是画廊演示工程）
  - `ThemeResolver\.Resolve\(` → 66 命中（据此对比「OnRender 现算」与「ApplyStyle 缓存」两类做法）
  - `public CardMeterShape Shape|public double Cap|public CardBadgeTone Tone` → 8 命中（据此确认 `Cap`/`Shape` 只属于 Ring）
  - `public void Dispose|void Stop\(|Thread|Join\(` 于 `src/UiKit/Audio/*`、`src/UiKit/Media/*` → 74 命中（专项 A 抽样依据）
- **未覆盖**：W5 另外 3 条 P2（W5-02 颜色工具 3 套、W5-05 状态色四套、W5-06 两套颜色校验）与 6 条 P3 未逐条复核（按任务书只要求抽 3 条 P2，我抽了 3 条并追加 W5-09 与两个专项）；`WasapiInterop.cs` 未读（本卡不做 P/Invoke 布局审阅，属 W3/W6 范畴）。
- **未做**：未修改 `.tmp/audit/uikit-audit.md`；未跑 `dotnet build` / `--selftest` / 截图（SCOPE §0 由 Lead 独占）。
- **一句话口径**：W5 报告 P0/P1 = 0 的判断经抽样（4 条 P2 + 媒体/音频两条最危险路径）**成立**；需改判 1 条（W5-03 P2→P3，理由是该 finding 的用户可见后果不可达），另需补 1 条漏报（插件指南速查表 P3）。

### wheel-audit-crosscheck

#### W1 → W6 交叉复核（v2.49.9，独立一轮）

- 复核者：wheel-audit（W1 重复造轮子与死代码）
- 被复核：`.tmp/audit/plugins-audit.md`（W6，9 张插件卡与插件边界）
- 方法：**不采信对方行号**——每一条都自己 `grep`/读源码重新定位，再回到代码里验判定逻辑。
- 抽样规则：W6 共 13 条，其中 **P0×1、P1×0**。按任务卡「P0/P1 不足 3 条时随机抽 3 条 P2」，实复核 4 条：W6-01（P0 全量威胁模型）+ W6-02 / W6-07 / W6-11（P2 抽样）。
- 结论：**4/4 确认，0 降级，0 驳回**；W6-07 附带一处论证瑕疵需要作者软化用词（不影响级别）。

---

## 结论总表

| 条目 | 原级别 | 复核结论 | 一句话理由 | 核对位置（我自己的定位） |
|---|---|---|---|---|
| W6-01 SESSDATA 可被发往任意含 `b23.tv` 的主机 | P0 | **确认 P0** | 用户输入整串只做子串判断后即当 URL 发请求，`AddCookie` 无 host 校验，登录态明文外发；两条路径中主路径完全由用户输入控制 | `BilibiliClient.cs:127-141`（ParseBvid）、`:156-181`（ResolveBvidAsync）、`:165`、`:167`、`:748-752`（AddCookie）、`:719`+`:190/:201/:244`（不可利用）、`LyricsCard.cs:861-872` |
| W6-02 9 份 manifest 契约版本低于宿主 | P2 | **确认 P2** | 9 份 `contractsVersion` 全部 < 宿主 2.49.9，加载器对「低于宿主」分支逐卡 `Log.Warn`，每次启动 9 条误报 | `src/Plugins/*/manifest.json:5-6`、`CardPluginLoader.cs:395-408`（告警在 :407）、`Directory.Build.props:12` |
| W6-07 GBK 解码两套实现 | P2 | **确认 P2**（论证需改一处） | 确实存在多套独立解码且代码页语义不一致；但「LrcFile 的零依赖前提被推翻」不成立，两者在不同插件程序集且 `CodePagesEncodingProvider` 属共享框架 | `LrcFile.cs:13,17,51-56`、`CommandRunner.cs:38,354`、`AsyncProcess.cs:191,198-209` |
| W6-11 工作目录静默降级无日志 | P2 | **确认 P2** | 配置目录不存在时静默退到 `AppContext.BaseDirectory`、再退 `C:\`，无日志无状态，且降级结果直接进提示符让用户看到错误目录 | `CommandRunner.cs:94-108`、`:111`、`:199` |

---

## W6-01 威胁模型评估（P0，全量重做）

### 1. 我自己定位到的代码路径

`grep -n 'b23.tv|AddCookie|SESSDATA' src/Plugins/Lyrics/*.cs` 后逐处打开确认，实际链路为：

```csharp
// src/Plugins/Lyrics/BilibiliClient.cs:156-170（我自己读到的原文）
public static async Task<string> ResolveBvidAsync(string input, string sessData, CancellationToken token)
{
    string direct = ParseBvid(input);
    if (direct is not null) return direct;                       // ← 前置：先试 BV
    if (string.IsNullOrWhiteSpace(input)) return null;
    if (input.IndexOf("b23.tv", StringComparison.OrdinalIgnoreCase) < 0) return null;   // :161 整串子串
    try
    {
        string url = input.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? input.Trim() : "https://" + input.Trim();  // :165 整串当 URL
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        AddCookie(request, sessData);                            // :167 先附凭据
        using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
```

```csharp
// src/Plugins/Lyrics/BilibiliClient.cs:748-752（无任何 host 判断）
static void AddCookie(HttpRequestMessage request, string sessData)
{
    if (!string.IsNullOrEmpty(sessData))
        request.Headers.TryAddWithoutValidation("Cookie", "SESSDATA=" + sessData);
}
```

`CreateHttp()`（`:113-119`）是裸 `HttpClient`：只设 UA 与 Referer，**没有** `HttpClientHandler`、没有 host 白名单、没有 `AllowAutoRedirect=false`（即默认跟随 302）。

### 2. 两个攻击串逐步推演（验证判定逻辑）

**攻击串 A（子域伪装，最可能形态）：`https://b23.tv.evil.tld/x`**

| 步骤 | 代码 | 结果 |
|---|---|---|
| ① `ParseBvid(input)` 先跑 | `:132-139` 扫描 `'B'/'b'` + `'V'/'v'` 后接 10 位字母数字 | 串里无 `BV`，返回 `null` → **继续**（若攻击串里塞了真 BV 反而不会发请求，所以攻击者故意不放） |
| ② 子串判定 | `:161` `input.IndexOf("b23.tv")` | 在 `https://` 之后命中 → **通过** |
| ③ 组成 URL | `:165` 以 `http` 开头故原样使用 | `https://b23.tv.evil.tld/x` |
| ④ 附凭据 | `:167`→`:748-752` | `Cookie: SESSDATA=<解密后的登录态>` |
| ⑤ 发出 | `:168` GET | 目标 host = `b23.tv.evil.tld`（攻击者 DNS 域），**Cookie 明文送达** |

**攻击串 B（查询串夹带）：`https://evil.tld/?b23.tv`** — ①无 BV → null；②子串命中（在 query 里）；③整串当 URL → host = `evil.tld`；④⑤同上 → 泄。

**攻击串 C（补充，无 scheme）：`evil.tld/b23.tv`** — ①null；②命中；③补 `https://` 前缀 → 泄。另：若攻击串写 `http://b23.tv.evil.tld/x`，`:165` 保留 `http://`，Cookie 走**明文传输**，沿途网络设备也可截获。

结论：判定逻辑是「整串搜索子串」，URL 也是「整串」，两者都不是 host 解析。作者对形态的描述与代码一致。

### 3. 三个 `AddCookie` 调用点的可达性矩阵（任务卡要求逐点给结论）

| 调用点 | 所在方法 | URL 来源 | 可达性 / 可利用性 |
|---|---|---|---|
| `:167` | `ResolveBvidAsync` | **用户输入整串**（`:165`） | **可利用**。主路径，唯一前置是用户粘贴链接，不需要攻击者接触本机。 |
| `:216` | `GetSubtitleAsync(subtitleUrl,…)` | 响应体 `subtitle_url`（`:293` / `:325` 从 player/v2 JSON 取出，`:212` 只做 `//`→`https:` 补全，无 host 校验） | **二阶，实际不可利用**。URL 由 `api.bilibili.com`（`https://`+TLS）响应控制，攻击者要改写它需先破 TLS 或攻陷 B 站接口；不能与 `:167` 等同看待。作者已注明该点，我确认这一判断成立。 |
| `:719` | `GetJsonAsync(url,…)` | 三个调用点的 URL **全部是硬编码 B 站主机**：`:189` `https://api.bilibili.com/x/web-interface/view`、`:199` `…/x/player/v2`、`:242` `…/search/type`，bvid/keyword 经 `Uri.EscapeDataString` 转义 | **不可利用**（就「用户输入改写 host」这一威胁而言）。任务卡要求我明确写出这一点：**该处 URL 恒为 bilibili 硬编码主机，拼进去的只有转义后的 bvid/关键词，无法把主机换掉**。 |

### 4. 调用方是否还有第二道过滤？——没有，且是同一个缺陷的复制

`LyricsCard.cs:861-872`（我自己读的原文）：

```csharp
bool manual = _biliManualInput.Length > 0;
string bvid = null;
if (manual)
{
    bvid = BilibiliClient.ParseBvid(_biliManualInput);
    if (bvid is null && _biliManualInput.IndexOf("b23.tv", StringComparison.OrdinalIgnoreCase) >= 0)  // :867
    {
        SetStatus("正在解析 B 站短链接…", "");
        bvid = await BilibiliClient.ResolveBvidAsync(_biliManualInput, _sessData, CancellationToken.None);
```

`:867` 是**同一个 `IndexOf("b23.tv")` 子串判定的复制**，不是 host 解析、不是白名单。它甚至会让攻击更容易被接受：宿主侧认为「这看起来是 B 站短链」才走到客户端，客户端又用同一条规则放行。全文件无 `bilibili.com` / `hdslb.com` 之类 host 白名单（`grep -n 'bilibili\.com\|hdslb\|IsBilibiliHost' src/Plugins/Lyrics/*.cs` 只命中固定 API URL 字面量与 Referer，无校验逻辑）。

### 5. 前置条件与威胁模型

- 必须：① 用户配过 B 站 SESSDATA（可选功能，但配了就是长期登录态）；② 用户把一条**含 `b23.tv` 子串、实际不属 B 站**的链接粘进「BV 号 / 链接」框。
- 不需要：攻击者在同一台机器/同一网段、不需要本地代码执行、不需要诱导用户点「运行」。
- 交付方式现实且廉价：论坛/群聊/文档里给一个 `https://b23.tv.xxxx.tld/...` 的「分享链接」，人眼与真实短链几乎无法区分。
- **加重情节**：这套代码刻意保护 SESSDATA——`LyricsCard.cs:99-100` 丢弃明文、`:824-829` 解密失败按未登录、`:95` 注明「不打印响应体（会回显 IP）」。也就是说「凭据只在内存短暂存在、绝不外发」是本功能的既定安全目标，而 `:165-167` 直接把它交给任意主机，等于绕过了这套设计。

### 6. 定级意见

**维持 P0（安全漏洞），不降级。** 一句话理由：用户粘贴链接这一正常使用动作，即可在无任何攻击者本地权限的情况下，把 B 站登录态（SESSDATA）明文发送到攻击者任意域名，且判定与调用方双重使用的都是「子串包含」而非 host 解析、`AddCookie` 无白名单、HttpClient 默认跟随 302（首跳通过后 302 到第三方同样会带 Cookie）。

### 7. 我与作者结论的差异（补充，不改变定级）

1. 作者把 `:719` 与 `:216` 并列描述；我独立确认 **`:719` 完全不可利用**（URL 全硬编码），`:216` 是二阶且难度高。建议正文把三点差异写清，避免复核者以为三处都可利用而误判影响面。
2. 作者未提 `AddCookie` 之后 **HttpClient 默认跟随重定向**（`:113-119` 未关）：即使加了「首跳 host 白名单」，一个来自白名单主机的 302 仍会把 Cookie 带给第三方。修法里作者已写「跟随后再校验一次」，我确认这条是必需项而非可选加固。
3. 作者未提 `http://` 明文形态（`:165` 保留用户给的 scheme）：建议修法里一并强制 `https`。

---

## 抽样 P2 复核

### W6-02 —— 确认 P2

- 我自己统计：`contractsVersion` = 2.45.1 ×5（Chat/Command/DropStation/InfoText/Media）、2.46.8 ×3（Account/Data/Lyrics）、2.49.5 ×1（AudioVisualizer）；宿主 `Directory.Build.props:12` `<Version>2.49.9</Version>`。9 份全部低于宿主 → 与作者数字一致。
- 判定分支：`CardPluginLoader.cs:395` 归一化后 `pluginContracts < hostContracts` → `:407` `Log.Warn("卡片插件针对较旧 Contracts 编译，仍尝试加载…")`。**告警行实为 :407，作者写 :404-408 可接受**。
- 结论一致：这是每次启动 9 条、永远为真的「误报警告」（因为发布时必然低于宿主次版本），属噪声与验证链说谎的边界，P2 合理。
- 补充：`AGENTS.md §8` 只说 `appVersion` 由构建写入，`contractsVersion` 是手工维护字段，所以修法是「构建时一并写入当前 Contracts 版本」，而不是逐份手改。

### W6-07 —— 确认 P2，但作者有一处论证需软化

- 事实成立（自己定位）：`LrcFile.cs:17` `const int CodePageGb18030 = 936;` 配 `:51-56` 的 `MultiByteToWideChar(936,…)`；`CommandRunner.cs:38` `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` + `:354` `CultureInfo.CurrentCulture.TextInfo.OEMCodePage`。两套解码、两套取得代码页的方式，**D1 成立**。
- **需要修正**：作者写「前者的『零依赖』前提被后者推翻」。这句话站不住——① 两者在**不同插件程序集**（Lyrics.dll / Command.dll，各自影子复制加载），不是同一程序集内的自相矛盾；② `System.Text.Encoding.CodePages` 属 `Microsoft.WindowsDesktop.App` 共享框架，`CommandRunner` 能直接编译通过就说明没有新增 NuGet 依赖，与 AGENTS「生产代码零 NuGet」并不冲突。
- 因此建议正文保留「两套 GBK 解码、代码页语义不一致（936 硬编码 vs OEMCodePage）」这一 D1 主体，删掉或改写「零依赖被推翻」的表述，否则易被复核者整条驳回。
- 另外我多找到一处：`AsyncProcess.cs:191,198-209` 还有第三套（`CP_OEMCP` + `MultiByteToWideChar`）。跨程序集（Contracts），但同属「同一语义第三处实现」，建议一并写进「位置」。
- 级别：维持 P2（重复实现 + 语义分歧，无直接用户可见错误）。

### W6-11 —— 确认 P2

- 自己定位 `CommandRunner.cs:94-108`：空配置 → 用户目录；`Directory.Exists(dir)` 失败（含 `catch { }` 于 :104）→ `return AppContext.BaseDirectory;`（:106）→ 兜底 `"C:\\"`（:107）。三步全无日志、无返回状态。
- 后果链我确认成立：`:111 BuildPrompt` 把**降级后**的目录直接显示在提示符里（`[tool] [目录] >`），且 `:199` 把它交给 `ProcessStartInfo.WorkingDirectory`；用户在设置里写了 `D:\不存在` 会看到命令在程序目录执行，却没有任何「已回退」提示——违反 AGENTS §5「静默降级不算错误，但降级原因必须进日志」。
- 级别：P2 合理（不丢数据、不崩，但用户可感的执行语义偏差且不可诊断）。

---

## 未复核范围（说明）

- W6-03 / 04 / 05 / 06 / 09 / 10（P2）与 W6-08 / 12 / 13（P3）：本轮按抽样规则未逐一复核。其中 **W6-10（数据仪表反向写回旧 `Mode`）与我的 D3 口径可能重叠**，W6-09（`CardJobQueue` 占宿主命名空间）与我的 D1 口径可能重叠，建议 Lead 在归并时优先交叉这两条。
- W6-13 的「Chat 属用户意图、MiHoYo/Kuro host 硬编码不可利用」三条结论我只做了字面确认（`grep` 到 host 全为 const），未做完整威胁建模——它本身是 P3，且与 W6-01 相比风险量级差两个数量级。
- 未跑 build / `--selftest`（SCOPE §0 由 Lead 独占）。

## 复核口径

本一轮为**独立源码复核**：4 条 finding、共 12 处代码位置，全部由我自己 `grep` 后打开原文确认，未使用作者给出的行号作为依据（核对后作者行号基本准确，仅 W6-02 的告警行有 3 行偏移）。W6-01 按要求完成完整威胁模型：攻击串推演 3 例、三个 `AddCookie` 调用点逐个定可达性、调用方二次过滤判定为「同一缺陷复制」，并补出两个作者未覆盖的加重项（HttpClient 默认跟随 302、`http://` 明文形态）。「无 host 白名单」一句已用 `grep -rn 'bilibili\.com|hdslb|IsBilibiliHost' src/Plugins/Lyrics/*.cs` 验证：仅命中固定 API 字面量、Referer 与自检样例，无任何校验逻辑。
