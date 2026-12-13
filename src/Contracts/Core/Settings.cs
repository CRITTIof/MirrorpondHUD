using System;
using System.Collections.Generic;
using System.Globalization;

namespace MirrorpondHUD.Core;

/// <summary>全部可持久化的设置。字段名即 JSON 键名。</summary>
public sealed class Settings
{
    /// <summary>
    /// 当前配置结构版本。2.14.7 起不再迁移历史 Schema；旧文件按损坏备份后用默认设置。
    /// 2.24.0 是 v6→v7：合并玻璃模糊字段、把 GlassMode 的 Dwm 更名 DesktopFeed、移除 Chat 模式历史别名。
    /// 2.52 是 v7→v8：外观参数从「增量可残留」改为「外观包快照唯一 owner」，
    /// 字段默认值同时换成现代包基线（见 docs/design/appearance-pack-外观包三层Schema.md §7）。
    /// 两条迁移都在 SettingsLoader 里，一次性显式落盘（可回滚、可审计）。
    /// </summary>
    public const int CurrentSchemaVersion = 8;
    public int SchemaVersion = 0;

    /// <summary>
    /// 进度条 / 圆环形状的默认值 = 现代包基线 Round。
    /// 显式写 Auto 才表示「沿用原行为」：进度条跟随「分段进度」令牌，圆环沿用 Round 线帽；
    /// 未知值回落到这里，新增卡片控件只比较这个字符串，不再各自散落默认值。
    /// </summary>
    public const string DefaultShape = "Round";

    /// <summary>显示模式：贴到所有普通窗口下方（用户常说的“仅桌面”）。</summary>
    public const string DisplayModeDesktop = "Desktop";
    /// <summary>显示模式：不加 topmost 也不压到底部，跟普通窗口一样可被覆盖、点击后自然前置。</summary>
    public const string DisplayModeNormal = "Normal";
    /// <summary>显示模式：始终置顶（WS_EX_TOPMOST）。</summary>
    public const string DisplayModeTopmost = "Topmost";

    /// <summary>布局方式：卡片纵向排成一列（原行为）。</summary>
    public const string LayoutModeVertical = "Vertical";
    /// <summary>布局方式：卡片横向排成一条。</summary>
    public const string LayoutModeHorizontal = "Horizontal";
    /// <summary>布局方式：每张卡各自定位（C6.2 自由布局；位置存 <see cref="CardSettings.Placement"/>）。</summary>
    public const string LayoutModeFree = "Free";

    /// <summary>水平对齐：所有卡片左边缘共线。</summary>
    public const string HAnchorLeft = "Left";
    /// <summary>水平对齐：整叠 / 整行在工作区水平居中。</summary>
    public const string HAnchorCenter = "Center";
    /// <summary>水平对齐：所有卡片右边缘共线（固定右边缘，卡片变宽向左长）。</summary>
    public const string HAnchorRight = "Right";
    /// <summary>水平对齐：自动（左右）——按整叠中心落在工作区左 / 右半边决定。</summary>
    public const string HAnchorAuto = "Auto";

    /// <summary>垂直对齐：整叠 / 整行贴工作区顶部（原行为）。</summary>
    public const string VAnchorTop = "Top";
    /// <summary>垂直对齐：整叠 / 整行在工作区垂直居中（C4 的唯一实现，不另设 bool）。</summary>
    public const string VAnchorMiddle = "Middle";
    /// <summary>垂直对齐：整行贴工作区底部；纵向布局不支持，<see cref="ApplyLayoutCombination"/> 会收窄。</summary>
    public const string VAnchorBottom = "Bottom";
    /// <summary>垂直对齐：自动（上下）——按整行中心落在工作区上 / 下半边决定（仅横向布局）。</summary>
    public const string VAnchorAuto = "Auto";

    /// <summary>边缘条位置：跟随布局（左侧条 / 上方条等自动解析）。</summary>
    public const string EdgeBarSideAuto = "Auto";
    /// <summary>C6.3：自动（左右）——按卡片中心落在工作区左 / 右半边决定（自由布局逐卡解析）。</summary>
    public const string EdgeBarSideAutoHorizontal = "auto-h";
    /// <summary>C6.3：自动（上下）——按卡片中心落在工作区上 / 下半边决定（自由布局逐卡解析）。</summary>
    public const string EdgeBarSideAutoVertical = "auto-v";
    public const string EdgeBarSideLeft = "Left";
    public const string EdgeBarSideRight = "Right";
    public const string EdgeBarSideTop = "Top";
    public const string EdgeBarSideBottom = "Bottom";

    /// <summary>C6.2 网格密度：普通 = 80 列，稠密 = 160 列（列数只决定格宽，不写盘迁移位置）。</summary>
    public const string GridDensityNormal = "normal";
    public const string GridDensityDense = "dense";

    /// <summary>C6.2 网格显示：关闭 / 全屏（编辑态始终整屏） / 跟随卡片（按本体外扩渐隐）。</summary>
    public const string GridDisplayOff = "off";
    public const string GridDisplayFull = "full";
    public const string GridDisplayFollow = "follow";

    /// <summary>D3 后台节省性能：关闭 / 只停动效 / 全部停止。</summary>
    public const string BackgroundSavingOff = "Off";
    public const string BackgroundSavingAnimations = "Animations";
    public const string BackgroundSavingAll = "All";


    /// <summary>叠层锚点：所有卡片从坐标 (X, Y) 开始，按顺序向下堆叠。</summary>
    public OverlaySettings Overlay = new();
    public StyleSettings Style = new();
    public CliSettings Cli = new();
    public DataSettings Data = new();
    public BehaviorSettings Behavior = new();
    public HotkeySettings Hotkeys = new();

    /// <summary>卡片列表，顺序即叠层上的显示顺序。</summary>
    public List<CardSettings> Cards = new();

    public void Normalize()
    {
        SchemaVersion = CurrentSchemaVersion;

        // 手改 / 损坏的 JSON 会把整块写成 null。先补回空对象，后面的 Clamp 才不会 NRE。
        if (Style is null) Style = new StyleSettings();
        if (Overlay is null) Overlay = new OverlaySettings();
        if (Cli is null) Cli = new CliSettings();
        if (Data is null) Data = new DataSettings();
        if (Behavior is null) Behavior = new BehaviorSettings();
        if (Hotkeys is null) Hotkeys = new HotkeySettings();
        if (Cards is null) Cards = new List<CardSettings>();

        Style.FontSize = ClampLogged("Style.FontSize", Style.FontSize, 6, 96);
        Style.BackgroundOpacity = ClampLogged("Style.BackgroundOpacity", Style.BackgroundOpacity, 0, 1);
        Style.Padding = ClampLogged("Style.Padding", Style.Padding, 0, 80);
        Style.LineHeight = ClampLogged("Style.LineHeight", Style.LineHeight, 0, 120);
        Style.Markdown ??= new MarkdownStyleSettings();
        Style.Markdown.Normalize();
        // 默认字体回到 Noto Sans SC（随包分发，OFL）。旧配置里的微软雅黑 / 思源 /
        // Maple Mono NF CN（已从仓库移除）都迁到新默认；用户显式选择的其它字体保留。
        string font = Style.FontFamily?.Trim();
        bool legacyDefault = string.Equals(font, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(font, "微软雅黑", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(font, "思源黑体", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(font, "Source Han Sans SC", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(font, "Maple Mono NF CN", StringComparison.OrdinalIgnoreCase);
        Style.FontFamily = string.IsNullOrWhiteSpace(font) || legacyDefault ? "Noto Sans SC" : font;
        Style.OutlineThickness = ClampLogged("Style.OutlineThickness", Style.OutlineThickness, 0.2, 10);
        Style.FixedWidth = ClampLogged("Style.FixedWidth", Style.FixedWidth, 0, 4000);
        Style.ImageOpacity = ClampLogged("Style.ImageOpacity", Style.ImageOpacity, 0, 1);
        Style.BlurRadius = (int)ClampLogged("Style.BlurRadius", Style.BlurRadius, 0, 60);
        Style.BlurFps = (int)ClampLogged("Style.BlurFps", Style.BlurFps, 2, 30);
        Style.IconScale = ClampLogged("Style.IconScale", Style.IconScale, 0.5, 3);
        Style.CardAlign = NormalizeCardAlign(Style.CardAlign);
        Style.CornerStyle = NormalizeCornerStyle(Style.CornerStyle);
        // 进度条 / 圆环形状：主题文件或手改 JSON 写错时回落到 Auto（= 原行为），绝不让控件画不出来。
        Style.ProgressShape = NormalizeShape(Style.ProgressShape);
        Style.RingShape = NormalizeShape(Style.RingShape);
        Style.EdgeBarWidth = ClampLogged("Style.EdgeBarWidth", Style.EdgeBarWidth, 1, 10);
        Style.EdgeBarColor = NormalizeColorToken(Style.EdgeBarColor, "");
        Style.ScrollbarStyle = string.Equals(Style.ScrollbarStyle, "Chat", StringComparison.OrdinalIgnoreCase) ? "Chat" : "Default";
        Style.BracketStyle = string.Equals(Style.BracketStyle, "Chat", StringComparison.OrdinalIgnoreCase) ? "Chat" : "Default";
        Style.TextAlignment = NormalizeTextAlign(Style.TextAlignment);
        Style.GlassMode = NormalizeGlassMode(Style.GlassMode);
        Style.GlassSource = NormalizeGlassSource(Style.GlassSource);
        Style.GlassLens = NormalizeGlassLens(Style.GlassLens);
        if (string.IsNullOrWhiteSpace(Style.BackgroundImage)) Style.BackgroundImage = "";
        Style.ImageStretch = NormalizeStretch(Style.ImageStretch);

        Cli.Normalize();


        Overlay.Monitor = Math.Max(0, Overlay.Monitor);
        // 显示模式三态归一：手改 / 旧 bool 残留 / 大小写错都能落到合法值，否则窗口 z-order 分支会走空。
        Overlay.DisplayMode = NormalizeDisplayMode(Overlay.DisplayMode);
        Overlay.CornerRadius = Clamp(Overlay.CornerRadius, 0, 60);
        Overlay.X = Clamp(Overlay.X, -20000, 20000);
        Overlay.Y = Clamp(Overlay.Y, -20000, 20000);

        // C3 布局模型：三个字段都在 Overlay（几何）而不是 Style（外观），否则切外观包快照会把
        // 用户排好的布局一起重置。归一顺序：模式 → 锚点 → 合法组合收窄，布局协调器只读结果。
        Overlay.LayoutMode = NormalizeLayoutMode(Overlay.LayoutMode);
        if (string.IsNullOrWhiteSpace(Overlay.HorizontalAnchor))
            Overlay.HorizontalAnchor = MigrateHorizontalAnchor(Style.CardAlign);
        Overlay.HorizontalAnchor = NormalizeHorizontalAnchor(Overlay.HorizontalAnchor);
        Overlay.VerticalAnchor = NormalizeVerticalAnchor(Overlay.VerticalAnchor);
        ApplyLayoutCombination(Overlay);
        // C6.2 自由布局：网格密度 / 显示只做归一；placement 缺失即「未播种」，这里绝不创建。
        Overlay.GridDensity = NormalizeGridDensity(Overlay.GridDensity);
        Overlay.GridDisplay = NormalizeGridDisplay(Overlay.GridDisplay);
        // 保留 auto-h / auto-v：它们在非自由布局下只在显示层降级成 Auto，不写回、不迁移。
        Style.EdgeBarSide = NormalizeEdgeBarSideFull(Style.EdgeBarSide);

        // C23：每卡覆盖值在加载路径上夹取，手改 JSON 写坏时不会把卡片撑到屏幕外。
        // C6.2：placement 只在已存在时归一，缺失保持 null（未播种）。
        for (int i = 0; i < Cards.Count; i++)
        {
            NormalizeCardGeometry(Cards[i]);
            NormalizePlacement(Cards[i]);
        }

        Data.KeyHistoryCount = (int)Clamp(Data.KeyHistoryCount, 1, 64);
        Data.MaxKeyChars = (int)Clamp(Data.MaxKeyChars, 4, 200);
        Data.RepeatThreshold = (int)Clamp(Data.RepeatThreshold, 1, 20);
        Data.NvidiaIntervalMs = (int)Clamp(Data.NvidiaIntervalMs, 500, 10000);
        if (Data.DiskDrives is null) Data.DiskDrives = new List<string>();
        if (Data.DiskDrives.Count > 0) Data.DiskDrives = NormalizeDrives(Data.DiskDrives);
        if (Data.NetworkAdapter is null) Data.NetworkAdapter = "";

        Behavior.RefreshMs = (int)Clamp(Behavior.RefreshMs, 100, 5000);
        Behavior.TypeSpeedMs = (int)Clamp(Behavior.TypeSpeedMs, 8, 300);
        Behavior.DataMeterDurationMs = (int)Clamp(Behavior.DataMeterDurationMs, 80, 1000);
        Behavior.CursorStyle = NormalizeCursor(Behavior.CursorStyle);
        Behavior.CardSlide = NormalizeCardSlide(Behavior.CardSlide);
        Behavior.BackgroundSaving = NormalizeBackgroundSaving(Behavior.BackgroundSaving);
        Behavior.SettingsTheme = NormalizeSettingsTheme(Behavior.SettingsTheme);
        Behavior.LogLevel = NormalizeLogLevel(Behavior.LogLevel);
        if (!IsHexColor(Behavior.SettingsPreviewBg))
        {
            // 只影响设置窗主题缩略图的衬底；非法值退回默认深蓝，不阻断整份设置。
            Log.Warn($"设置窗预览底色不合法（\"{(Behavior.SettingsPreviewBg ?? "")}\"），已回落默认 #0B1020");
            Behavior.SettingsPreviewBg = "#0B1020";
        }
        if (Behavior.WelcomeText is null) Behavior.WelcomeText = "Welcome Back";
        // C-29：按 text element 截断，不能把代理对/组合音标切成半个字符。
        if (Behavior.WelcomeText.Length > 120) Behavior.WelcomeText = TruncateTextElements(Behavior.WelcomeText, 120);

        Hotkeys.ToggleOverlay = (Hotkeys.ToggleOverlay ?? "").Trim();
        Hotkeys.OpenSettings = NormalizeHotkey(Hotkeys.OpenSettings, "F10");
        Hotkeys.ToggleLock = NormalizeHotkey(Hotkeys.ToggleLock, "F8");
        Hotkeys.NormalizeCardActions();

        // 命令行工具 / 工作目录不再全局保存：它们属于每张「命令行」卡片（CardSettings.Extras 里的 command），
        // 这样同时放 cmd、pwsh、自定义工具的多张命令行卡片可以各用各的。

        if (!IsHexColor(Style.Foreground))
        {
            // P1-3：静默回落会让用户不知道为什么前景色没变成设置里写的值，必须留日志。
            Log.Warn($"样式 foreground 不合法（\"{(Style.Foreground ?? "")}\"），已回落默认 #F5F5F7（只接受 7 位 #RRGGBB）");
            Style.Foreground = "#F5F5F7";
        }
        if (!IsHexColor(Style.Background))
        {
            Log.Warn($"样式 background 不合法（\"{(Style.Background ?? "")}\"），已回落默认 #000000（只接受 7 位 #RRGGBB，透明度请用 backgroundOpacity）");
            Style.Background = "#000000";
        }

        // 外观令牌：非法值回落到默认 / 派生，避免主题文件写坏后整块外观失效。
        // 2.53：兜底色随现代黑卡基线换成 Apple 暗色白 / 红；空串仍表示按前景派生。
        Style.Accent = NormalizeColorToken(Style.Accent, "#F5F5F7");
        Style.Danger = NormalizeColorToken(Style.Danger, "#FF453A");
        Style.Success = NormalizeColorToken(Style.Success, "");
        Style.Warning = NormalizeColorToken(Style.Warning, "");
        Style.Muted = NormalizeColorToken(Style.Muted, "");
        Style.Border = NormalizeColorToken(Style.Border, "");
        Style.Panel = NormalizeColorToken(Style.Panel, "");
        Style.Scrollbar = NormalizeColorToken(Style.Scrollbar, "");
        Style.ScrollbarHot = NormalizeColorToken(Style.ScrollbarHot, "");
        Style.Progress = NormalizeColorToken(Style.Progress, "");
        Style.MonoFont = (Style.MonoFont ?? "").Trim();
        Style.Decoration = NormalizeDecoration(Style.Decoration);
        Style.DecorationDensity = Clamp(Style.DecorationDensity, 0, 2);
        Style.ContourLevels = (int)Clamp(Style.ContourLevels, 3, 48);
        Style.ContourEvening = Clamp(Style.ContourEvening, 0, 1);
        Style.ContourRelief = Clamp(Style.ContourRelief, 0.2, 4.0);
        Style.ContourSmooth = (int)Clamp(Style.ContourSmooth, 0, 6);
        Style.ContourMinLoopArea = Clamp(Style.ContourMinLoopArea, 0, 5000);
        Style.ContourSpeed = Clamp(Style.ContourSpeed, 0.1, 4.0);
        Style.MotionProfile = NormalizeMotionProfile(Style.MotionProfile);
        Style.TextEffect = NormalizeTextEffect(Style.TextEffect);
        Style.TextParticleSize = Clamp(Style.TextParticleSize, 0.8, 4.0);
        Style.TextParticleCount = (int)Clamp(Style.TextParticleCount, 200, 3000);
        Style.TextParticleSpeed = Clamp(Style.TextParticleSpeed, 0.2, 4.0);
        Style.LoopEffect = NormalizeLoopEffect(Style.LoopEffect, Style.LoopMotion);
        Style.LoopMotion = Style.LoopEffect != "None";
        Style.LoopDurationMs = (int)Clamp(Style.LoopDurationMs, 600, 20000);
        Style.LoopAmplitude = Clamp(Style.LoopAmplitude, 0.02, 0.8);
        Style.LoopPulseThickness = (int)Clamp(Style.LoopPulseThickness, 1, 8);
        Style.LoopScanlineThickness = (int)Clamp(Style.LoopScanlineThickness, 1, 10);
        Style.ThemeName = (Style.ThemeName ?? "").Trim();
        Behavior.SettingsAppearanceId = (Behavior.SettingsAppearanceId ?? "").Trim();
        Style.AppearanceId = (Style.AppearanceId ?? "").Trim();
        if (Style.Endfield is null) Style.Endfield = new EndfieldStyleSettings();
        Style.Endfield.Normalize();

        // 卡片列表的结构由 CardModel.Normalize 处理（需要卡片注册表里的元数据）。
    }

    static string NormalizeHotkey(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    /// <summary>颜色令牌：#RRGGBB 或 #AARRGGBB；空串合法（= 按前景派生）；其它一律回落。</summary>
    public static bool IsColorToken(string value)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0) return true;

        return ColorCode.TryParse(text, out var a, out var r, out var g, out var b);
    }

    static string NormalizeColorToken(string value, string fallback)
    {
        string text = (value ?? "").Trim();
        return IsColorToken(text) ? text : fallback;
    }


    /// <summary>
    /// 文字对齐：Left / Center / Right / Justify / Card。
    /// Card = 跟随卡片对齐方式：卡片左对齐时文字左对齐，右对齐时文字右对齐，
    /// 自动对齐时按卡片在屏幕上的位置决定。未知值回落 Left。
    /// </summary>
    public static string NormalizeTextAlign(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "center":
                return "Center";
            case "right":
                return "Right";
            case "justify":
                return "Justify";
            case "card":
            case "follow":
            case "followcard":
                return "Card";
            default:
                return "Left";
        }
    }

    /// <summary>角处理：Round = 圆角；Apple = Apple 连续曲率圆角；Cut = 切角。</summary>
    public static string NormalizeCornerStyle(string value) =>
        string.Equals((value ?? "").Trim(), "Cut", StringComparison.OrdinalIgnoreCase)
        || string.Equals((value ?? "").Trim(), "切角", StringComparison.OrdinalIgnoreCase)
            ? "Cut"
            : string.Equals((value ?? "").Trim(), "Apple", StringComparison.OrdinalIgnoreCase)
              || string.Equals((value ?? "").Trim(), "连续曲率", StringComparison.OrdinalIgnoreCase)
                ? "Apple" : "Round";

    /// <summary>
    /// 全局进度条 / 圆环形状四档：Auto / Square / Round / Segmented（大小写不敏感）。
    /// 显式 Auto 必须保留（它表示跟随「分段进度」令牌，主题文件里大量使用），
    /// 未知值才回落 <see cref="DefaultShape"/>：主题文件写错或手改 settings.json
    /// 只会退化成默认观感，不会渲染不出来。
    /// 只接受四个英文规范值：设置页显示的中文（自动 / 直角 / 圆角 / 分段）只存在于 XAML 的 Tag 之外。
    /// </summary>
    public static string NormalizeShape(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "auto":
                return "Auto";
            case "square":
                return "Square";
            case "round":
                return "Round";
            case "segmented":
                return "Segmented";
            default:
                return DefaultShape;
        }
    }

    /// <summary>卡片对齐：Auto / Left / Right。</summary>
    public static string NormalizeCardAlign(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "left":
                return "Left";
            case "right":
                return "Right";
            default:
                return "Auto";
        }
    }

    /// <summary>
    /// 布局方式归一：Vertical / Horizontal / Free。大小写不敏感，接受 h / f 缩写；
    /// 未知值一律回落 Vertical——它是 C3 之前的唯一行为，配置写坏时用户看到的仍是原来的竖排，
    /// 而不是凭空冒出来的横向排列。
    /// </summary>
    public static string NormalizeLayoutMode(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "horizontal":
            case "h":
                return LayoutModeHorizontal;
            case "free":
            case "f":
                return LayoutModeFree;
            default:
                return LayoutModeVertical;
        }
    }

    /// <summary>
    /// 水平对齐归一：Left / Center / Right / Auto。空值、未知值、以及只属于垂直轴的
    /// middle / top / bottom 全部回落 Auto——两轴各有自己的枚举，绝不让一个轴的值偷偷解释另一个轴，
    /// 否则用户在横向布局里见过 "Bottom" 后手改配置很容易写出跨轴脏值。
    /// </summary>
    public static string NormalizeHorizontalAnchor(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "left":
                return HAnchorLeft;
            case "center":
            case "centre":
                return HAnchorCenter;
            case "right":
                return HAnchorRight;
            default:
                return HAnchorAuto;
        }
    }

    /// <summary>垂直对齐归一：Top / Middle / Bottom / Auto。center 与 middle 等价（配置手写习惯）。未知值回落 Auto。</summary>
    public static string NormalizeVerticalAnchor(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "top":
                return VAnchorTop;
            case "middle":
            case "center":
            case "centre":
                return VAnchorMiddle;
            case "bottom":
                return VAnchorBottom;
            default:
                return VAnchorAuto;
        }
    }

    /// <summary>
    /// C3 之前只有 <c>Style.CardAlign</c> 决定卡片左边缘还是右边缘共线，等价于今天的水平对齐。
    /// 它是一个三选一枚举，只能映射到 Left / Right / Auto 三个值，垂直对齐在旧版没有对应概念，
    /// 因此这里只推导水平轴，垂直轴留给字段默认值 Top（与旧行为逐像素一致）。
    /// </summary>
    public static string MigrateHorizontalAnchor(string cardAlign)
    {
        switch (NormalizeCardAlign(cardAlign))
        {
            case HAnchorLeft:
                return HAnchorLeft;
            case HAnchorRight:
                return HAnchorRight;
            default:
                return HAnchorAuto;
        }
    }

    /// <summary>
    /// 非法组合收窄（合法组合矩阵见 docs/design/layout-model-布局模型.md §3）：
    /// 纵向布局只有 Top / Middle 有意义，Bottom / Auto 收窄成 Top；横向布局四档都生效；
    /// 自由布局两轴都被忽略但**不清零**——清零会让用户切回纵/横时丢掉刚刚的设定。
    /// 收窄只记一条 Warn，绝不抛异常：本方法在配置加载路径上，抛出去会把整份设置判成损坏并备份重置。
    /// </summary>
    public static void ApplyLayoutCombination(OverlaySettings overlay)
    {
        if (overlay is null) return;
        if (string.Equals(overlay.LayoutMode, LayoutModeFree, StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(overlay.LayoutMode, LayoutModeHorizontal, StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(overlay.VerticalAnchor, VAnchorTop, StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(overlay.VerticalAnchor, VAnchorMiddle, StringComparison.OrdinalIgnoreCase)) return;
        if (!_verticalAnchorNarrowed)
        {
            _verticalAnchorNarrowed = true;
            Log.Warn($"设置：纵向布局不支持垂直对齐「{overlay.VerticalAnchor}」，已按顶对齐处理");
        }

        overlay.VerticalAnchor = VAnchorTop;
    }

    // 收窄告警每进程只记一次：Normalize 在每次保存 / 每次预览草稿上都会跑，逐次记录会刷爆日志。
    static bool _verticalAnchorNarrowed;

    /// <summary>
    /// 边缘条位置归一的旧口径：Auto / Left / Right / Top / Bottom，auto-h / auto-v 一律折成 Auto。
    /// 给「非自由布局只认四档 + Auto」的渲染 / 设置页旧路径用，不保留逐卡自动语义。
    /// </summary>
    public static string NormalizeEdgeBarSide(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "left":
                return EdgeBarSideLeft;
            case "right":
                return EdgeBarSideRight;
            case "top":
                return EdgeBarSideTop;
            case "bottom":
                return EdgeBarSideBottom;
            default:
                return EdgeBarSideAuto;
        }
    }

    /// <summary>
    /// C6.3 全量口径：在旧六档之外保留 auto-h / auto-v。落盘字段与自由布局逐卡解析都走这里，
    /// 非自由布局只在显示层降级（<see cref="NormalizeEdgeBarSide"/>），不写回用户选择。
    /// </summary>
    public static string NormalizeEdgeBarSideFull(string value)
    {
        string raw = (value ?? "").Trim().ToLowerInvariant();
        if (raw is "auto-h" or "autoh" or "auto-horizontal") return EdgeBarSideAutoHorizontal;
        if (raw is "auto-v" or "autov" or "auto-vertical") return EdgeBarSideAutoVertical;
        return NormalizeEdgeBarSide(value);
    }

    /// <summary>设置页显示文案：自由布局下 Auto 显示「自动（左右）」；auto-h / auto-v 各自有文案。</summary>
    public static string DescribeEdgeBarSide(string configured, string layoutMode)
    {
        string side = NormalizeEdgeBarSideFull(configured);
        switch (side)
        {
            case EdgeBarSideAutoHorizontal:
                return "自动（左右）";
            case EdgeBarSideAutoVertical:
                return "自动（上下）";
            case EdgeBarSideLeft:
                return "左";
            case EdgeBarSideRight:
                return "右";
            case EdgeBarSideTop:
                return "上";
            case EdgeBarSideBottom:
                return "下";
            default:
                return string.Equals(NormalizeLayoutMode(layoutMode), LayoutModeFree, StringComparison.OrdinalIgnoreCase)
                    ? "自动（左右）"
                    : "跟随布局";
        }
    }

    /// <summary>
    /// C6.3 自由布局逐卡边缘条解析（设计 §3.4）：逐卡显式方向 &gt; 全局方向 &gt; 自动判据。
    /// 自动判据在卡片中心与工作区两条边等距时取左 / 上，保证同位置结果确定。
    /// </summary>
    public static string ResolveFreeEdgeBarSide(string configured, string placementSide, double cardCenterX,
        double cardCenterY, double workLeft, double workTop, double workWidth, double workHeight)
    {
        string perCard = NormalizeEdgeBarSideFull(placementSide);
        if (!string.Equals(perCard, EdgeBarSideAuto, StringComparison.OrdinalIgnoreCase)) return perCard;

        string global = NormalizeEdgeBarSideFull(configured);
        if (string.Equals(global, EdgeBarSideAutoVertical, StringComparison.OrdinalIgnoreCase))
            return cardCenterY - workTop <= workTop + workHeight - cardCenterY ? EdgeBarSideTop : EdgeBarSideBottom;
        if (!string.Equals(global, EdgeBarSideAuto, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(global, EdgeBarSideAutoHorizontal, StringComparison.OrdinalIgnoreCase))
            return global;

        return cardCenterX - workLeft <= workLeft + workWidth - cardCenterX ? EdgeBarSideLeft : EdgeBarSideRight;
    }

    /// <summary>C6.2 网格密度归一：normal / dense，未知值回落 normal（80 列）。</summary>
    public static string NormalizeGridDensity(string value) =>
        string.Equals((value ?? "").Trim(), GridDensityDense, StringComparison.OrdinalIgnoreCase)
            ? GridDensityDense
            : GridDensityNormal;

    /// <summary>C6.2 网格显示归一：off / full / follow，未知值回落 follow（默认跟随卡片）。</summary>
    public static string NormalizeGridDisplay(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "off":
            case "none":
            case "hidden":
                return GridDisplayOff;
            case "full":
            case "always":
            case "screen":
                return GridDisplayFull;
            default:
                return GridDisplayFollow;
        }
    }

    /// <summary>
    /// C6.2：placement 归一（不创建）。只清洗已存在的记录——边缘条全量口径、显示器设备名去空白；
    /// X / Y / Z 允许负值与任意值（负坐标是合法的跨屏位置），不做夹取，避免把用户摆好的位置挪走。
    /// </summary>
    public static void NormalizePlacement(CardSettings card)
    {
        CardPlacement placement = card?.Placement;
        if (placement is null) return;
        placement.MonitorDevice = (placement.MonitorDevice ?? "").Trim();
        placement.EdgeBarSide = NormalizeEdgeBarSideFull(placement.EdgeBarSide);
    }

    /// <summary>C6.2：布局方式是否为自由布局（大小写不敏感，等价于 NormalizeLayoutMode 的结果比较）。</summary>
    public static bool IsFreeLayout(string layoutMode) =>
        string.Equals(NormalizeLayoutMode(layoutMode), LayoutModeFree, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 边缘条位置解析（C5）：手选值直接生效；Auto 时跟随布局已解算好的结果——
    /// 纵向布局按水平对齐取左 / 右（Center 再按整叠中心落在哪半边），横向布局按垂直对齐取上 / 下。
    /// 只决定画在卡片的哪条边，不影响任何排列坐标，所以可以安全地在渲染层反复调用。
    /// 自由布局未解析到每卡方向时按左边缘条兜底；正常路径由 placement.EdgeBarSide 覆盖。
    /// </summary>
    public static string ResolveEdgeBarSide(string configured, string layoutMode, string horizontalAnchor, string verticalAnchor, double cardCenterX, double workWidth)
    {
        string side = NormalizeEdgeBarSide(configured);
        if (!string.Equals(side, EdgeBarSideAuto, StringComparison.OrdinalIgnoreCase)) return side;
        if (string.Equals(NormalizeLayoutMode(layoutMode), LayoutModeHorizontal, StringComparison.OrdinalIgnoreCase))
            return string.Equals(NormalizeVerticalAnchor(verticalAnchor), VAnchorBottom, StringComparison.OrdinalIgnoreCase)
                ? EdgeBarSideBottom
                : EdgeBarSideTop;
        if (string.Equals(NormalizeLayoutMode(layoutMode), LayoutModeFree, StringComparison.OrdinalIgnoreCase))
            return EdgeBarSideLeft;
        switch (NormalizeHorizontalAnchor(horizontalAnchor))
        {
            case HAnchorRight:
                return EdgeBarSideRight;
            case HAnchorCenter:
                return workWidth > 1 && cardCenterX < workWidth / 2 ? EdgeBarSideLeft : EdgeBarSideRight;
            default:
                return EdgeBarSideLeft;
        }
    }

    /// <summary>
    /// C23：把一张卡片的覆盖值夹到合法区间。0 表示「未覆盖」，原样保留；
    /// 非法值（负数 / 超出上限 / NaN）一律回落 0，避免把卡片算到屏幕外或渲染成 0 宽。
    /// </summary>
    public static void NormalizeCardGeometry(CardSettings card)
    {
        if (card is null) return;
        card.WidthOverride = NormalizeOverride(card.WidthOverride, 120, 4000);
        card.HeightOverride = NormalizeOverride(card.HeightOverride, 40, 4000);
    }

    static double NormalizeOverride(double value, double minimum, double maximum)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return 0;
        return Math.Max(minimum, Math.Min(maximum, value));
    }

    /// <summary>
    /// C23：布局与渲染统一的尺寸入口。全局设定开启（或覆盖为 0）时用实测尺寸
    /// （实测为 0 的未布局窗口回落到 <paramref name="style"/> 的固定宽度 / 测量高度），
    /// 关闭时覆盖值优先。布局算法只调这里取尺寸，不直接读字段，避免两套口径漂移。
    /// </summary>
    public static void EffectiveCardSize(CardSettings card, StyleSettings style, bool useGlobalGeometry,
                                         double measuredWidth, double measuredHeight,
                                         out double width, out double height)
    {
        width = measuredWidth;
        height = measuredHeight;
        if (card is null) return;
        if (!useGlobalGeometry && card.WidthOverride > 0) width = card.WidthOverride;
        if (!useGlobalGeometry && card.HeightOverride > 0) height = card.HeightOverride;
        if (width <= 0 && style is not null && style.FixedWidth > 0) width = style.FixedWidth;
    }

    /// <summary>
    /// M6 装饰纹样：None / Grid（网格） / Scanline（扫描线） / Hatch（45° 斜纹） /
    /// Halftone（半调网点） / Contour（等高线） / Wuling（宣纸纤维 + 淡墨短笔触）/
    /// WulingBrick（单角内凹的四分之一圆砖纹）。未知值回落 None，绝不因为主题写错而画不出来；
    /// 两种武陵纹样都只做低对比材质，不压正文。
    /// </summary>
    public static string NormalizeDecoration(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "grid":
                return "Grid";
            case "scanline":
            case "scanlines":
                return "Scanline";
            case "hatch":
            case "diagonal":
                return "Hatch";
            case "halftone":
                return "Halftone";
            case "contour":
                return "Contour";
            case "wuling":
            case "paper":
                return "Wuling";
            case "wulingbrick":
            case "wuling-brick":
            case "brick":
                return "WulingBrick";
            default:
                return "None";
        }
    }

    /// <summary>主题文件 / 设置页校验用：只接受归一化后的八个值（含 Wuling / WulingBrick）。</summary>
    public static bool IsDecoration(string value)
    {
        string text = (value ?? "").Trim();
        return text.Length == 0
            || string.Equals(text, NormalizeDecoration(text), StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "None", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>M7 动效档位：Current / Cut / Industrial / Off；未知值回落 Current。</summary>
    public static string NormalizeMotionProfile(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "elegant":
                return "Current";
            case "standard":
                return "Industrial";
            case "brief":
            case "short":
                return "Cut";
            case "cut":
                return "Cut";
            case "industrial":
                return "Industrial";
            case "off":
            case "none":
                return "Off";
            default:
                return "Current";
        }
    }

    public static bool IsMotionProfile(string value)
    {
        string text = (value ?? "").Trim();
        return text.Length == 0
            || string.Equals(text, NormalizeMotionProfile(text), StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Current", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>信息文本卡文字出现动效：None / Particle；未知值回落 None。</summary>
    public static string NormalizeTextEffect(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "particle":
            case "particles":
            case "聚字":
            case "粒子":
            case "粒子聚字":
                return "Particle";
            default:
                return "None";
        }
    }

    /// <summary>主题文件里的 textEffect 只接受 None / Particle（含中文别名）。</summary>
    public static bool IsTextEffect(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "":
            case "none":
            case "off":
            case "particle":
            case "particles":
            case "聚字":
            case "粒子":
            case "粒子聚字":
                return true;
            default:
                return false;
        }
    }

    /// <summary>M7 循环类型（含 2.3x 的 Contour）；校验文案与解析共用这一份清单。</summary>
    public static readonly string[] LoopEffectNames = { "None", "Breath", "Scanline", "Pulse", "Contour" };

    public static string NormalizeLoopEffect(string value, bool legacyLoopMotion)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "breath":
            case "breathe":
                return "Breath";
            case "scanline":
            case "scan":
                return "Scanline";
            case "pulse":
            case "border":
                return "Pulse";
            case "contour":
            case "drift":
                return "Contour";
            case "none":
                return "None";
            default:
                return legacyLoopMotion ? "Breath" : "None";
        }
    }

    /// <summary>日志最小等级清单；下拉框、归一化与校验共用。</summary>
    public static readonly string[] LogLevelNames = { "Debug", "Info", "Warn", "Error" };

    /// <summary>归一化日志等级：大小写不敏感，非法值回落 Info。</summary>
    public static string NormalizeLogLevel(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "debug": return "Debug";
            case "warn":
            case "warning": return "Warn";
            case "error": return "Error";
            default: return "Info";
        }
    }

    public static bool IsLoopEffect(string value)
    {
        string text = (value ?? "").Trim();
        return text.Length == 0
            || string.Equals(text, NormalizeLoopEffect(text, false), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 归一化显示模式三态。接受旧布尔时代的叫法与常见别名：bottom/bottommost/lower 视为贴底，
    /// normal/default/window 视为普通；空值或未知值回落 Topmost——这是历史默认行为，宁可“看得到”
    /// 也不要出现窗口凭空消失的错觉。调用方必须使用返回值，不要直接比较原始字符串。
    /// </summary>
    public static string NormalizeDisplayMode(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "desktop":
            case "desktop-only":
            case "bottom":
            case "bottommost":
            case "lower":
            case "lowest":
                return DisplayModeDesktop;
            case "normal":
            case "default":
            case "window":
            case "standard":
                return DisplayModeNormal;
            default:
                return DisplayModeTopmost;
        }
    }

    /// <summary>
    /// 毛玻璃实现方式：System（accent 亚克力底板） / DesktopFeed（DWM 合成 + 桌面取样模糊） / Compat（截屏取样）。
    /// 2.24.0 把桌面模式从 Dwm 更名为 DesktopFeed；dwm / acrylic / desktop / multiwindow 等旧值只在
    /// v6→v7 迁移兜底时出现（见 SettingsLoader），运行期统一归一为 DesktopFeed。
    /// </summary>
    public static string NormalizeGlassMode(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "desktopfeed":
            case "desktop-feed":
            case "dwm":
            case "acrylic":
            case "desktop":
            case "multiwindow":
            case "multi-window":
                return "DesktopFeed";
            case "compat":
            case "compatible":
            case "compatibility":
            case "printwindow":
                return "Compat";
            default:
                return "System";
        }
    }

    /// <summary>
    /// 桌面取样的取图后端：Auto（DXGI 能用就用） / Gpu（强制 DXGI 桌面复制） / Cpu（强制 GDI 读屏）。
    /// </summary>
    public static string NormalizeGlassSource(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "gpu":
            case "dxgi":
            case "dup":
            case "duplication":
                return "Gpu";
            case "cpu":
            case "gdi":
            case "bitblt":
                return "Cpu";
            default:
                return "Auto";
        }
    }

    /// <summary>
    /// G1 边缘折射后端：Off（关闭）/ Cpu / Gpu。GPU 只是同一个边带算法的计算着色器实现，
    /// 拿不到设备或编译失败时退回 CPU，而不是悄悄关掉效果。
    /// </summary>
    public static string NormalizeGlassLens(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "cpu":
            case "software":
            case "软":
                return "Cpu";
            case "gpu":
            case "hardware":
            case "硬":
                return "Gpu";
            default:
                return "Off";
        }
    }

    /// <summary>背景图片拉伸方式：UniformToFill / Uniform / Fill / None。</summary>
    public static string NormalizeStretch(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "uniformtofill": return "UniformToFill";
            case "uniform": return "Uniform";
            case "fill": return "Fill";
            case "none": return "None";
            default: return "UniformToFill";
        }
    }

    /// <summary>启动动画里的光标样式：None / Block / Bar / Underline / Outline。</summary>
    public static string NormalizeCursor(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "none": return "None";
            case "block": return "Block";
            case "bar": return "Bar";
            case "underline": return "Underline";
            case "outline": return "Outline";
            default: return "Block";
        }
    }

    /// <summary>卡片滑入滑出方向：None / Left / Right / Follow；未知值回落 None。</summary>
    public static string NormalizeCardSlide(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "left":
            case "fromleft":
            case "左":
            case "左侧":
                return "Left";
            case "right":
            case "fromright":
            case "右":
            case "右侧":
                return "Right";
            case "follow":
            case "auto":
            case "followalign":
            case "跟随":
            case "跟随对齐":
            case "跟随卡片对齐":
            case "对齐":
                return "Follow";
            default:
                return "None";
        }
    }

    /// <summary>D3 后台节省性能：Off / Animations / All；未知值回落 Off（不悄悄改用户行为）。</summary>
    public static string NormalizeBackgroundSaving(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "animations":
            case "animation":
            case "motion":
            case "仅动效":
                return BackgroundSavingAnimations;
            case "all":
            case "everything":
            case "全部":
                return BackgroundSavingAll;
            default:
                return BackgroundSavingOff;
        }
    }

    public static bool IsCardSlide(string value)
    {
        string text = (value ?? "").Trim();
        return text.Length == 0
            || string.Equals(text, NormalizeCardSlide(text), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>设置窗口主题：Dark / Light；未知值回落 Dark。</summary>
    public static string NormalizeSettingsTheme(string value) =>
        string.Equals((value ?? "").Trim(), "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";

    /// <summary>命令行工具预设：cmd / powershell / pwsh / custom。</summary>
    public static string NormalizeShell(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "powershell":
            case "ps":
            case "windows powershell":
                return "powershell";
            case "pwsh":
            case "powershell7":
            case "powershell 7":
                return "pwsh";
            case "custom":
                return "custom";
            default:
                return "cmd";
        }
    }

    static List<string> NormalizeDrives(List<string> drives)
    {
        var result = new List<string>(drives.Count);
        foreach (string raw in drives)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string s = raw.Trim();

            // C-25：盘符统一大写（C:\ 与 c:\ 不能算两个分区）；UNC/网络路径原样保留，
            // 只做尾部反斜杠规整，避免把 \\server\share 误当成本地盘符。
            if (s.Length >= 2 && s[1] == ':' && char.IsLetter(s[0]))
                s = char.ToUpperInvariant(s[0]) + s.Substring(1);

            bool unc = s.StartsWith("\\\\", StringComparison.Ordinal);
            if (unc)
            {
                if (s.Length > 2 && s.EndsWith("\\", StringComparison.Ordinal)) s = s.TrimEnd('\\');
            }
            else if (!s.EndsWith("\\", StringComparison.Ordinal))
            {
                s += "\\";
            }

            bool exists = false;
            foreach (string item in result)
            {
                if (string.Equals(item, s, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
            }
            if (!exists) result.Add(s);
        }
        return result;
    }

    /// <summary>C-29：按 Unicode text element 截断，返回最多 maxElements 个用户可见字符。</summary>
    static string TruncateTextElements(string text, int maxElements)
    {
        if (string.IsNullOrEmpty(text) || maxElements <= 0) return "";
        int[] starts = StringInfo.ParseCombiningCharacters(text);
        return starts.Length <= maxElements ? text : text.Substring(0, starts[maxElements]);
    }

    public static double Clamp(double v, double min, double max)
    {
        if (double.IsNaN(v)) return min;
        if (v < min) return min;
        if (v > max) return max;
        return v;
    }

    /// <summary>C-10：数值越界也要可见（颜色回落已有日志，数值以前全静默）。</summary>
    static double ClampLogged(string field, double v, double min, double max)
    {
        double clamped = Clamp(v, min, max);
        if (clamped != v && !(double.IsNaN(v) && double.IsNaN(clamped)))
            Log.Warn($"设置字段 {field} 越界（{v}），已夹到 [{min}, {max}]");
        return clamped;
    }

    public static bool IsHexColor(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        s = s.Trim();
        if (s[0] != '#') return false;
        if (s.Length != 7) return false;
        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!ok) return false;
        }
        return true;
    }
}

public sealed class OverlaySettings
{
    /// <summary>叠层锚点坐标（DIP，相对所在显示器工作区左上角），第一张卡片放在这里。</summary>
    public double X = 48;
    public double Y = 48;
    /// <summary>0-based 显示器序号，仅作向下兼容与运行时缓存；持久身份见 <see cref="MonitorDevice"/>。</summary>
    public int Monitor = 0;

    /// <summary>
    /// 显示器设备名（例如 <c>\\.\DISPLAY1</c>）。G-14：<c>Screen.AllScreens</c> 的枚举顺序会随
    /// 驱动 / 热插拔 / 重启变化，不能当持久身份；找不到该设备时由宿主 Warn 并回退主屏。
    /// 旧配置没有这个字段，由宿主归一化钩子按旧序号做一次迁移。
    /// </summary>
    public string MonitorDevice = "";
    /// <summary>true = 鼠标穿透（锁定），false = 可拖动。</summary>
    public bool Locked = true;

    /// <summary>
    /// 窗口显示层级：<see cref="Settings.DisplayModeDesktop"/> 贴底 / <see cref="Settings.DisplayModeNormal"/> 普通 /
    /// <see cref="Settings.DisplayModeTopmost"/> 置顶。2.45.6 时代是 bool Topmost（仅桌面 / 置顶两项），
    /// 新增“普通”后 bool 表达不了三态，改为字符串枚举；旧配置的 Topmost 字段由 NormalizeDisplayMode 忽略并回落默认。
    /// </summary>
    public string DisplayMode = Settings.DisplayModeTopmost;

    /// <summary>卡片圆角（现代包 = 22，Apple 连续曲率）。</summary>
    public double CornerRadius = 22;
    public bool Shadow = true;

    /// <summary>
    /// C23「全部使用全局设定」：true（默认）= 字号与宽度完全由外观页的 FontSize / FixedWidth 决定，
    /// 每卡覆盖字段被忽略（老配置逐像素不变）；false = 外观页的值只作为新增卡片的默认值，
    /// 每张卡片可以用 <see cref="CardSettings.WidthOverride"/> / <see cref="CardSettings.HeightOverride"/> /
    /// 单独覆盖（布局编辑里拖动卡片右 / 下边缘可写回）。
    /// </summary>
    public bool UseGlobalGeometry = true;

    /// <summary>
    /// 布局方式：<see cref="Settings.LayoutModeVertical"/> / <see cref="Settings.LayoutModeHorizontal"/> /
    /// <see cref="Settings.LayoutModeFree"/>。纵向是原行为，作为默认值保证老配置逐像素不变。
    /// </summary>
    public string LayoutMode = Settings.LayoutModeVertical;

    /// <summary>
    /// 水平对齐：Left / Center / Right / Auto（自动左右）。
    /// 空字符串 = 该键从未被写过（C3 之前的老配置）：<see cref="Settings.Normalize"/> 会按旧
    /// <c>Style.CardAlign</c> 推导一次；写回后恒为非空，所以迁移天然幂等，不再需要额外标记位。
    /// </summary>
    public string HorizontalAnchor = "";

    /// <summary>垂直对齐：Top / Middle / Bottom / Auto（自动上下）。纵向布局只用 Top / Middle。</summary>
    public string VerticalAnchor = Settings.VAnchorTop;

    /// <summary>
    /// C6.2 网格密度：<see cref="Settings.GridDensityNormal"/>（80 列）/ <see cref="Settings.GridDensityDense"/>（160 列）。
    /// 只影响编辑态网格与落位吸附步长，切换不迁移任何卡片位置。
    /// </summary>
    public string GridDensity = Settings.GridDensityNormal;

    /// <summary>
    /// C6.2 网格显示：关闭 / 全屏 / 跟随卡片。只在「位置编辑」期间可见；默认跟随卡片（设计 O6）。
    /// </summary>
    public string GridDisplay = Settings.GridDisplayFollow;
}

public sealed class StyleSettings
{
    /// <summary>Markdown 独立排版，不改变命令行原始输出与其它卡片的文字。</summary>
    public MarkdownStyleSettings Markdown = new();
    public string FontFamily = "Noto Sans SC";
    public double FontSize = 15;
    public bool Bold = false;
    /// <summary>文字颜色（7 位 #RRGGBB）；默认 Apple 暗色白。粒子聚字颜色跟随它。</summary>
    public string Foreground = "#F5F5F7";
    /// <summary>背景色：现代包黑底；透明度不在这里，走 <see cref="BackgroundOpacity"/>。</summary>
    public string Background = "#000000";
    /// <summary>背景不透明度 0~1。现代包 0.45 = 高透黑卡，配合桌面取样毛玻璃。</summary>
    public double BackgroundOpacity = 0.45;
    public double Padding = 16;
    public double LineHeight = 0;

    /// <summary>
    /// 文字对齐：Left / Center / Right / Justify / Card。
    /// Card = 跟随卡片对齐方式（CardAlign）：显式左 / 右直接跟随，Auto 时按卡片位置决定。
    /// </summary>
    public string TextAlignment = "Left";

    /// <summary>文字描边，深色/浅色背景都能看清。</summary>
    public bool TextOutline = false;
    public string OutlineColor = "#000000";
    public double OutlineThickness = 1.2;

    /// <summary>自定义背景图片路径；空 = 只用背景色。</summary>
    public string BackgroundImage = "";
    public double ImageOpacity = 1.0;
    /// <summary>UniformToFill / Uniform / Fill / None。</summary>
    public string ImageStretch = "UniformToFill";

    /// <summary>固定内容宽度（DIP），0 = 自适应但只增不减（避免数值变化时整块跳动）。</summary>
    public double FixedWidth = 0;

    /// <summary>卡片对齐：Left = 所有卡片左边缘共线，Right = 右边缘共线；Auto = 按整叠卡片在屏幕左 / 右半边决定。</summary>
    public string CardAlign = "Auto";

    /// <summary>
    /// 卡片底栏是否显示「有效 · 更新于 HH:mm:ss」这类来源新鲜度标记（C20）。
    /// 关闭只藏新鲜度：加载中 / 失败 / 旧数据原因仍会显示，状态行保留占位不塌。
    /// </summary>
    public bool ShowValidityMark = true;

    /// <summary>角处理。Round = 原圆角；Apple = 连续曲率圆角（现代包基线）；Cut = 45° 切角（共用 Overlay.CornerRadius 大小）。</summary>
    public string CornerStyle = "Apple";

    /// <summary>
    /// 全局进度条端点形状：Auto / Square / Round / Segmented（大小写不敏感）。
    /// Auto = 沿用原有行为：跟随终末地「分段进度」令牌，令牌开启时按分段画，否则按圆角画；
    /// Square = 强制直角，Round = 强制圆角，Segmented = 强制分段（不被令牌覆盖）。
    /// 卡片的 CardProgressBar 只读这个字符串，不自己解释别的取值。
    /// </summary>
    public string ProgressShape = Settings.DefaultShape;

    /// <summary>全局圆环端点形状：Auto / Square / Round / Segmented。Auto = 沿用原 Round 线帽。</summary>
    public string RingShape = Settings.DefaultShape;

    /// <summary>2.46.3：边缘条开关/粗细/颜色；颜色空 = 跟随 Accent。</summary>
    public bool EdgeBar = false;
    public double EdgeBarWidth = 3;
    public string EdgeBarColor = "";

    /// <summary>
    /// 边缘条位置（C5）：Auto = 跟随布局解析（纵向按水平对齐取左/右，横向按垂直对齐取上/下）；
    /// Left / Right / Top / Bottom = 用户手选。只影响观感，不参与排列。
    /// </summary>
    public string EdgeBarSide = Settings.EdgeBarSideAuto;

    /// <summary>2.48.2：边缘条开启时的专属出场擦入动效；边缘条关闭时不生效。</summary>
    public bool EdgeBarWipe;

    /// <summary>2.46.3：滚动条 / 角括号样式（Default / Chat，Chat 取自 AI 对话设计稿）。</summary>
    public string ScrollbarStyle = "Default";
    public string BracketStyle = "Default";

    /// <summary>
    /// 图标大小倍率：图标字形按「正文同字号」绘制，再乘这个倍率（1.0 = 图标与文字等高）。
    /// 2.26.0 起图标改用 Lucide；线条图标视觉重量比实心字形轻，略微放大一圈。
    /// 2.52：默认从 1.15 收到 1.10（现代包更克制的图标比例）。
    /// 垂直方向按墨迹中心对齐正文，不再靠倍率去凑基线。
    /// </summary>
    public double IconScale = 1.10;

    /// <summary>毛玻璃背景：抓取窗口后面的桌面并模糊。背景不透明度决定玻璃厚度。</summary>
    public bool Acrylic = true;

    /// <summary>
    /// C8 G0 边缘光玻璃：1px 边缘渐变 + 顶部高光 + 底部内阴影。
    /// 纯 WPF 绘制、不抓屏，默认开（spike：单卡新增 CPU 0–0.5%，最低对比度 8.80:1）。
    /// </summary>
    public bool GlassEdge = true;

    /// <summary>
    /// 毛玻璃模糊强度（像素，按原始分辨率算；取样图缩到 1/2 后再按 1/2 半径模糊）。
    /// 兼容实现（截屏取样）与桌面取样共用这一个值；2.24.0 起由 v6 的 AcrylicBlur / GlassBlur 合并而来。
    /// </summary>
    public int BlurRadius = 18;

    /// <summary>毛玻璃刷新帧率（帧/秒）：兼容实现与桌面取样共用，每帧读一次屏 + 重新模糊。</summary>
    public int BlurFps = 10;

    /// <summary>
    /// 毛玻璃实现方式：
    /// System = 卡片下面的独立亚克力底板窗口（DWM 合成，进程侧零开销，模糊半径由系统决定）；
    /// DesktopFeed = 桌面取样 + 自己模糊，画进卡片内容层（见 Ui.GlassFeed，可调半径 / 帧率 / 取图后端）；
    /// Compat = 截屏取样 + CPU 模糊（v2.1 的 PrintWindow 路线，可调半径 / 帧率）。
    /// 系统不支持（远程桌面 / 接口失效）时自动退回 Compat。
    /// </summary>
    public string GlassMode = "DesktopFeed";

    /// <summary>
    /// 桌面取样（<see cref="GlassMode"/> = DesktopFeed）取屏幕像素的后端：
    /// Auto = DXGI 桌面复制可用就用它，不可用退回 GDI 读屏；
    /// Gpu = 强制 DXGI 桌面复制（拿不到就还是退回 GDI，不会没画面）；
    /// Cpu = 强制 GDI BitBlt 读屏（兼容性最好，一轮约 18 ms）。
    /// </summary>
    public string GlassSource = "Auto";

    /// <summary>
    /// C8 G1 液态玻璃边缘折射：Off / Cpu / Gpu。只对 DesktopFeed 有意义（系统亚克力不抓屏，
    /// 兼容实现是拼接图）。默认关：它是实验档，需要额外外扩取样 + 整卡回写，CPU 成本不低；
    /// Gpu 用 D3D11 compute 处理同一个边带，失败时自动退回 CPU。
    /// </summary>
    public string GlassLens = "Off";

    // ==================== 外观令牌（v2.9.0） ====================
    // 颜色为空 = 按前景色派生（派生值等于旧代码里的 alpha 常量，所以默认观感不变）。
    // 软色（Muted / Border / Panel / Scrollbar / ScrollbarHot）要半透明时写 #AARRGGBB。

    /// <summary>强调色：主操作按钮、选中态、滑块热区。现代包强调 = 按钮 = 暗色白。</summary>
    public string Accent = "#F5F5F7";

    /// <summary>危险色：危险按钮 / 错误文字。默认 Apple 暗色红。</summary>
    public string Danger = "#FF453A";

    /// <summary>
    /// 成功色（M3）：CardStatus.Success / 进度条。空 = 沿用强调色。
    /// 现代包显式给 Apple 绿；只建议用在「一个点 / 一条线」上，不做大面积色块。
    /// </summary>
    public string Success = "#32D74B";

    /// <summary>警告色（M3）：CardStatus.Warning。空 = 前景色 0.9。现代包显式给 Apple 橙。</summary>
    public string Warning = "#FF9F0A";

    /// <summary>
    /// 软色默认值是按现代前景 #F5F5F7 预先算出的 #AARRGGBB（0.55 / 0.10 / 0.04 / 0.18 / 0.32），
    /// 与「空 = 按前景派生」等价但更明确：自检可以逐字段断言「字段默认 == 现代包物理值」。
    /// 旧配置里留空的这些字段仍然按用户自己的前景派生，不会被这里覆盖。
    /// </summary>
    public string Muted = "#8CF5F5F7";

    /// <summary>面板 / 输入框描边（前景 0.10）。</summary>
    public string Border = "#1AF5F5F7";

    /// <summary>内部小面板底色（前景 0.04）。</summary>
    public string Panel = "#0AF5F5F7";

    /// <summary>滚动条常态（前景 0.18）。</summary>
    public string Scrollbar = "#2EF5F5F7";

    /// <summary>滚动条悬停 / 拖动（前景 0.32）。</summary>
    public string ScrollbarHot = "#52F5F5F7";

    /// <summary>
    /// 2.47.0：进度条填充。空 = 跟随 Accent（默认观感不变）；成功 / 错误状态仍会覆盖。
    /// </summary>
    public string Progress = "";

    /// <summary>CLI 面板的等宽字体。空 = Cascadia Mono / Consolas。</summary>
    public string MonoFont = "";

    /// <summary>当前主题名（导入 / 选中内置主题时写入；手动改外观后清空）。空 = 自定义。</summary>
    public string ThemeName = "";

    /// <summary>
    /// 2.46.0：当前外观包 id（空 = 自定义/手动改过）。外观包 = 主题令牌 + 卡片 chrome 配方 + 设置页外观，
    /// 设置页“外观包”下拉使用；后续新增风格只登记新包，不改卡片代码。
    /// 2.52 起默认 <c>modern</c>（现代包），旧配置里的 endfield / endfield-ink / endfield-paper
    /// 由 <c>AppearanceCatalog.NormalizeId</c> 归一，v7→v8 迁移会把历史 id 重放成 modern（§7.1）。
    /// </summary>
    public string AppearanceId = "modern";

    /// <summary>
    /// 终末地视觉语言（M2–M8）的开关与页脚模板。独立成对象是为了让每项都能单选，
    /// 而不是在渲染层散落一串布尔判断；字段默认 = 现代包基线（只开阴影与按钮），
    /// 不是「全部打开」：meta=false 会关掉卡片页头“// 01 / ”与页脚 v{version} · MON {nn}，
    /// 这是现代包刻意的留白代价，需要那两行时切回终末地包。
    /// </summary>
    public EndfieldStyleSettings Endfield = new()
    {
        SelectionBar = false,
        SegmentProgress = false,
        Meta = false,
        CornerBrackets = false,
        CutCorners = false
    };

    /// <summary>
    /// M7：动效档位。Current = 现有 160/180ms ease-out；Cut = 更短、零位移；
    /// Industrial = 稍短、2 DIP 位移；Off = 瞬时。
    /// </summary>
    public string MotionProfile = "Current";

    /// <summary>
    /// 信息与文本卡的文字出现动效：None / Particle。
    /// Particle = 粒子聚字；只在文字骨架变化时播放，时钟 / 指标的数字刷新不重播。
    /// </summary>
    public string TextEffect = "None";

    /// <summary>粒子大小（DIP，0.8–4.0）；Particle 动效使用。</summary>
    public double TextParticleSize = 2.2;

    /// <summary>目标粒子数（200–3000）；实际点数受字形候选点限制。</summary>
    public int TextParticleCount = 900;

    /// <summary>粒子运动速度倍率（0.2–4.0）；1.0 约 0.7 秒收敛。</summary>
    public double TextParticleSpeed = 1.0;

    /// <summary>就近分配目标点；默认开，文字只改一个字符时不会整句重新散开。</summary>
    public bool TextParticleNearest = true;

    /// <summary>几何采样：沿字形轮廓取点；关闭时按填充区域取点。</summary>
    public bool TextParticleGeometry = false;

    /// <summary>循环效果类型：None / Breath（整卡呼吸） / Scanline（横线扫描） / Pulse（描边脉冲）。</summary>
    public string LoopEffect = "None";

    /// <summary>循环一次的时长（毫秒），600–20000；默认 2600。</summary>
    public int LoopDurationMs = 2600;

    /// <summary>循环幅度（叠加层最大不透明度），0.02–0.8；默认 0.10。</summary>
    public double LoopAmplitude = 0.10;

    /// <summary>Pulse 循环的描边粗细（1–8px）；只在循环效果为 Pulse 时使用。</summary>
    public int LoopPulseThickness = 2;

    /// <summary>Scanline 循环的横线粗细（1–10px）；只在循环效果为 Scanline 时使用。</summary>
    public int LoopScanlineThickness = 2;

    /// <summary>
    /// 2.31 的旧开关，仅用于兼容旧配置；读入后由 <see cref="LoopEffect"/> 派生。
    /// </summary>
    public bool LoopMotion = false;

    // ==================== 工业风格选项（2.30.0，全部默认关闭） ====================

    /// <summary>
    /// M4：读数使用等宽数字。true 时 TextCanvas 把数字串单独用 MonoFont 排版，
    /// 指标刷新时小数点 / 数字宽度不横跳。默认 false = 维持原来的正文字体。
    /// </summary>
    public bool MonoReadouts = false;

    /// <summary>
    /// M6：卡片装饰纹样。None / Grid / Scanline / Hatch / Halftone / Contour。
    /// 2.52 起默认 Grid（现代包）——只在极低透明度下做一层网格底纹；
    /// 只作为点缀，不参与命中测试，也不改变排版；不想要时选 None。
    /// </summary>
    public string Decoration = "Grid";

    /// <summary>
    /// 非等高线纹样的密度：0 = 最疏，2 = 最密；0.5 = 原来的间距。
    /// 2.52 起默认 0.35（现代包更疏的网格）。
    /// 等高线用下面五个专用参数，不受这个值影响。
    /// </summary>
    public double DecorationDensity = 0.35;

    /// <summary>等高线级数（3–48）。</summary>
    public int ContourLevels = 12;

    /// <summary>疏密均衡 0–1：0 完全按真实坡度，1 在画面上彻底摊匀。</summary>
    public double ContourEvening = 0.72;

    /// <summary>地形起伏 0.2–4.0：越大山体越大、等高线越舒展。</summary>
    public double ContourRelief = 1.0;

    /// <summary>Chaikin 平滑轮数 0–6。</summary>
    public int ContourSmooth = 2;

    /// <summary>最小闭合环面积（平方像素，0–5000）；小于它的闭环直接不画。</summary>
    public double ContourMinLoopArea = 26.0;

    /// <summary>等高线原地形变速度（0.1–4.0）；1.0 = 10 秒走完一个形变循环。</summary>
    public double ContourSpeed = 1.0;

    /// <summary>给定倍率下一个等高线形变周期（秒）；1.0 → 10 秒，2.0 → 5 秒。</summary>
    public static double ContourPeriodSeconds(double speed) =>
        10.0 / Math.Max(0.1, Math.Min(4.0, speed));

}

/// <summary>
/// 「CLI 交互面板」的公共尺寸：AI 对话与命令行是同一类面板（终端样式 + 内部小面板记录），
/// 所以宽度、整块高度上限、单条记录的高度上限都放在一起，两个面板共用一套参数。
/// </summary>
public sealed class CliSettings
{
    /// <summary>面板宽度（DIP）：也是宽度上限，卡片不会再按文字长度自己变宽。</summary>
    public double MaxWidth = 460;

    /// <summary>整块面板的最大高度（DIP）：记录多了之后整块不再长高，改由外层滑块滚动。</summary>
    public double MaxHeight = 420;

    /// <summary>单个内部小面板（一轮问答 / 一条命令）的最大高度（DIP），超出走它自己的滑块。</summary>
    public double EntryMaxHeight = 140;

    /// <summary>最多保留几条记录（轮次 / 命令数），超过就把最老的整块扔掉。</summary>
    public int MaxEntries = 12;

    public CliSettings Clone() => new()
    {
        MaxWidth = MaxWidth,
        MaxHeight = MaxHeight,
        EntryMaxHeight = EntryMaxHeight,
        MaxEntries = MaxEntries
    };

    public void Normalize()
    {
        MaxWidth = Settings.Clamp(MaxWidth, 240, 1600);
        MaxHeight = Settings.Clamp(MaxHeight, 140, 3000);
        EntryMaxHeight = Settings.Clamp(EntryMaxHeight, 60, 2000);
        if (EntryMaxHeight > MaxHeight) EntryMaxHeight = MaxHeight;
        MaxEntries = (int)Settings.Clamp(MaxEntries, 1, 100);
    }
}

public sealed class DataSettings
{
    public bool ShowCpu = true;
    public bool ShowGpu = true;
    /// <summary>-1 = 汇总所有 GPU；>=0 = 指定 LUID 序号。</summary>
    public int GpuIndex = -1;
    public bool ShowMemory = true;
    public bool ShowDisk = true;
    /// <summary>要统计剩余空间的分区，如 ["C:", "D:"]；空 = 全部固定磁盘。</summary>
    public List<string> DiskDrives = new();
    public bool ShowNetwork = true;
    /// <summary>网卡 PDH 实例名；空 = 自动选择流量最大的网卡。</summary>
    public string NetworkAdapter = "";
    public bool ShowKeyboard = true;
    public int KeyHistoryCount = 14;
    /// <summary>按键串的最大显示字符数（空格与分隔符都算），默认 18。</summary>
    public int MaxKeyChars = 18;
    /// <summary>连续相同按键超过该次数时折叠为 字符×N。</summary>
    public int RepeatThreshold = 3;
    public bool ShowNvidia = true;
    public int NvidiaIntervalMs = 2000;
}

public sealed class BehaviorSettings
{
    public int RefreshMs = 500;
    public bool AutoStart = false;
    public bool StartMinimized = false;
    public bool TrayEnabled = true;

    /// <summary>
    /// 日志最小打印等级：Debug / Info / Warn / Error。
    /// 选 Debug 会记录取图、媒体、插件加载等细节；日常保持 Info。
    /// </summary>
    public string LogLevel = "Info";

    /// <summary>启动时播放"打字 / 退格"欢迎动画。</summary>
    public bool IntroEnabled = true;
    /// <summary>减少动效：关闭卡片呼出 / 消失 / 补位动画（无障碍 / 远程桌面偏好）。</summary>
    public bool ReduceMotion = false;

    /// <summary>
    /// 设置窗自己的动效：导航滑块、切页位移、分区展开、状态行淡入、换肤起伏、关窗淡出（C15）。
    /// 默认 true = 与迁移前一致；「减少动效」与动效档位「无」仍一票否决，
    /// 这个开关只用来单独静音设置窗，不碰桌面叠层。
    /// </summary>
    public bool SettingsPageMotion = true;

    /// <summary>
    /// D3 后台节省性能：Off / Animations / All。
    /// Animations = 卡片被其他窗口完全遮住时停动效与装饰动画；All = 再停视频、数据刷新等一切活动。
    /// </summary>
    public string BackgroundSaving = "Off";

    /// <summary>
    /// D4 逐卡动效：多卡同时换边 / 整体显隐时按顺序一张一张播放；
    /// 单卡仍可用 <see cref="CardSettings.Animation"/> 静音。
    /// </summary>
    public bool SequentialCardMotion = true;

    /// <summary>数据卡片进度条与圆环数值变化时平滑过渡；减少动效与 Off 档优先关闭。</summary>
    public bool DataMeterMotion = true;
    public int DataMeterDurationMs = 220;

    /// <summary>
    /// 显示 / 隐藏全部时是否播放整体动效。关闭后全局切换瞬时完成；
    /// 单张非常驻卡的呼出 / 收起仍按自己的动效设置播放。
    /// </summary>
    public bool OverallMotion = true;

    /// <summary>
    /// 卡片滑入 / 滑出方向：None / Left / Right / Follow；
    /// None = 沿用原来的上下位移，Follow = 跟随整叠卡片最终左 / 右对齐方向。
    /// </summary>
    public string CardSlide = "None";

    /// <summary>设置窗「主题」缩略图的衬底色（7 位 #RRGGBB）；只影响设置窗预览。</summary>
    public string SettingsPreviewBg = "#0B1020";

    /// <summary>设置窗口明暗主题：Dark / Light；只影响设置窗口，不影响桌面叠层。</summary>
    public string SettingsTheme = "Dark";

    /// <summary>2.46.1：设置页外观包 id（modern / endfield / arknights / wuling…）；只影响设置窗，不碰卡片。</summary>
    public string SettingsAppearanceId = "modern";
    /// <summary>欢迎语，默认 Welcome Back。</summary>
    public string WelcomeText = "Welcome Back";
    /// <summary>每字符的动画间隔（毫秒），越小越快。</summary>
    public int TypeSpeedMs = 28;

    /// <summary>模拟输入时显示的光标：None / Block / Bar / Underline / Outline。</summary>
    public string CursorStyle = "Block";
    public bool CursorBlink = true;
}

public sealed class HotkeySettings
{
    /// <summary>留空 = 不启用该热键。</summary>
    public string ToggleOverlay = "";
    public string OpenSettings = "F10";
    public string ToggleLock = "F8";

    /// <summary>卡片模块提供的通用热键（如 media.play-pause），按动作名保存。</summary>
    public List<CardActionHotkey> CardActions = new();

    public string GetCardAction(string action)
    {
        if (CardActions is null || string.IsNullOrWhiteSpace(action)) return "";

        foreach (CardActionHotkey entry in CardActions)
        {
            if (entry is not null && string.Equals(entry.Action, action, StringComparison.OrdinalIgnoreCase))
                return entry.Hotkey ?? "";
        }

        return "";
    }

    public void SetCardAction(string action, string hotkey)
    {
        if (string.IsNullOrWhiteSpace(action)) return;
        if (CardActions is null) CardActions = new List<CardActionHotkey>();

        foreach (CardActionHotkey entry in CardActions)
        {
            if (entry is not null && string.Equals(entry.Action, action, StringComparison.OrdinalIgnoreCase))
            {
                entry.Hotkey = hotkey ?? "";
                return;
            }
        }

        CardActions.Add(new CardActionHotkey { Action = action, Hotkey = hotkey ?? "" });
    }

    public void NormalizeCardActions()
    {
        if (CardActions is null)
        {
            CardActions = new List<CardActionHotkey>();
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new List<CardActionHotkey>();

        foreach (CardActionHotkey entry in CardActions)
        {
            if (entry is null) continue;

            entry.Action = (entry.Action ?? "").Trim();
            entry.Hotkey = (entry.Hotkey ?? "").Trim();
            if (entry.Action.Length == 0 || !seen.Add(entry.Action)) continue;

            cleaned.Add(entry);
        }

        CardActions = cleaned;
    }
}

/// <summary>卡片模块的一个通用热键：动作名 + 组合键。</summary>
public sealed class CardActionHotkey
{
    public string Action = "";
    public string Hotkey = "";
}

/// <summary>
/// C6.2 自由布局里的一张卡片位置（设计 §2）。位置是**虚拟桌面物理像素**、卡片本体（不含投影留白）
/// 左上角，允许负值；尺寸不在这里（仍归 CardSettings.WidthOverride / HeightOverride 的 DIP）。
///
/// 为什么是 sealed class 而不是 struct：Json 只反射字段，引用类型的 null 才能表达「从未播种」；
/// struct 的默认值会被当成 (0,0) 合法位置，首帧把卡片全甩到主屏左上角。
/// </summary>
public sealed class CardPlacement
{
    /// <summary>上次解析出的显示器设备名（派生缓存，用于跨屏 / 热插拔后先按设备名找屏）。</summary>
    public string MonitorDevice = "";

    /// <summary>卡片本体左上角 X（虚拟桌面物理像素）。</summary>
    public int X;

    /// <summary>卡片本体左上角 Y（虚拟桌面物理像素）。</summary>
    public int Y;

    /// <summary>
    /// 逐卡边缘条方向（auto-h / auto-v / Auto / Left / Right / Top / Bottom）。
    /// 空串 = 跟随全局 Style.EdgeBarSide；C6.3 只做数据与解析，当前不提供逐卡 UI（O1）。
    /// </summary>
    public string EdgeBarSide = "";

    /// <summary>Z 序：只用于自由布局内的显示排序，当前不提供 UI（O7）。</summary>
    public int Z;

    public CardPlacement()
    {
    }
}

/// <summary>卡片配置（宿主通用模型；插件卡片同样使用）。</summary>
public sealed class CardSettings
{
    /// <summary>稳定标识，删除 / 重排都不变，热键动作也挂在它上面。</summary>
    public string Id = "";
    /// <summary>卡片种类（CardRegistry 里的 Kind）。</summary>
    public string Kind = "infotext";
    /// <summary>显示名称，允许重名。</summary>
    public string Name = "";
    /// <summary>常驻：叠层显示时一直在屏幕上；关闭后需要用热键呼出。</summary>
    public bool Resident = true;
    /// <summary>呼出热键（仅非常驻卡片使用）。</summary>
    public string Hotkey = "";
    /// <summary>与上一张可见卡片的间距（DIP）。</summary>
    public double Spacing = 12;

    /// <summary>D4 该卡自己的动效开关：关闭后换边 / 显隐 / 补位都瞬时完成。</summary>
    public bool Animation = true;

    /// <summary>
    /// C23 每卡宽度覆盖（DIP）。0 = 未覆盖（跟随外观页 / 内容自适应）；
    /// 仅在 <see cref="OverlaySettings.UseGlobalGeometry"/> 为 false 时生效。
    /// </summary>
    public double WidthOverride = 0;

    /// <summary>C23 每卡可见高度覆盖（DIP，不含投影留白）；0 = 未覆盖。仅在关闭全局设定时生效。</summary>
    public double HeightOverride = 0;

    /// <summary>
    /// C6.2 自由布局位置；null = 尚未播种（首次进入自由布局时按当前窗口位置记录）。
    /// 与布局方式解耦：切到纵向 / 横向时保留不清空，切回自由布局按记录位置重放（设计 D6）。
    /// </summary>
    public CardPlacement Placement = null;

    /// <summary>内容模板；空 = 使用卡片自带的默认内容。</summary>
    public string Content = "";

    /// <summary>「信息与文本」卡的预设：metrics / clock / keys / text。</summary>
    public string Preset = "metrics";

    /// <summary>
    /// 卡片模块自己的设置（命令行卡是 <c>command</c>，以后媒体卡是 <c>media</c> 等）。
    /// 键由模块自己定，宿主不解释内容，只负责原样读写 JSON。
    ///
    /// 为什么是字典而不是继续加字段：CardSettings 是宿主的通用模型，
    /// 每多一种带设置的卡片就往这里长一个具体子对象，等于逼宿主认识每个模块（见评审文档 P1-1）。
    /// </summary>
    public Dictionary<string, object> Extras = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 读模块自己的设置；缺省或解析失败都回落到 <typeparamref name="T"/> 的默认值，调用方不用判空。
    /// 键存在时返回的是**活引用**：从磁盘读入的原始 JSON 节点会在第一次读取时绑定并缓存回
    /// <see cref="Extras"/>。这样“读→改”与“读→SetExtras”两条路径语义一致，不会出现同一会话里
    /// 第一次是副本、之后是活引用的时好时坏（C-6）。
    /// </summary>
    public T ExtrasAs<T>(string key) where T : class, new()
    {
        object raw = null;
        if (Extras is not null && !string.IsNullOrEmpty(key)) Extras.TryGetValue(key, out raw);
        if (raw is null) return new T();

        var typed = raw as T;
        if (typed is not null) return typed;

        try
        {
            T parsed = Json.BindNode<T>(raw);
            if (parsed is null) return new T();
            // 原地缓存绑定结果：之后同一键的读取都返回同一个对象。
            if (Extras is not null) Extras[key] = parsed;
            return parsed;
        }
        catch (Exception ex)
        {
            Log.Warn($"卡片设置 {key} 解析失败: {ex.Message}");
            return new T();
        }
    }

    /// <summary>写回模块自己的设置；传 null 等于删掉这一项，回到模块默认值。</summary>
    public void SetExtras<T>(string key, T value) where T : class
    {
        if (string.IsNullOrEmpty(key)) return;
        if (Extras is null) Extras = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (value is null) Extras.Remove(key);
        else Extras[key] = value;
    }
}
