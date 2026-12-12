using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 进度条 / 圆环的几何形态。数据仪表卡、账号卡、设置页共用这一套值，
/// 避免每个消费者自己拼「直角 / 圆角 / 分段」三套实现。
/// </summary>
public enum CardMeterShape
{
    /// <summary>跟随全局令牌与旧开关：进度条看「外观 → 背景 → 进度条」，圆环沿用旧线帽。</summary>
    Auto,
    /// <summary>实心直角（方角端头 / 方角环）。</summary>
    Square,
    /// <summary>实心圆角（半圆端头 / 圆角环，旧观感）。</summary>
    Round,
    /// <summary>分段直角块 / 分段圆环（28 段，段间留缝）。</summary>
    Segmented
}

/// <summary>
/// 把字符串令牌解析成 <see cref="CardMeterShape"/>，并读取可选的全局样式字段。
///
/// 为什么用反射：<c>StyleSettings.ProgressShape</c> / <c>RingShape</c> 由设置任务单独
/// 落库，UiKit 不能反向依赖一个尚未存在的字段；字段一旦随设置任务加入，下一次构建后
/// 这里会自动读到，不需要再改 UiKit。字段缺失 / 读取失败都按 Auto 处理，不阻塞控件。
/// </summary>
internal static class CardMeterShapeParser
{
    static readonly FieldInfo ProgressShapeField = ShapeField("ProgressShape");
    static readonly FieldInfo RingShapeField = ShapeField("RingShape");

    static FieldInfo ShapeField(string name)
    {
        try { return typeof(StyleSettings).GetField(name, BindingFlags.Public | BindingFlags.Instance); }
        catch (Exception ex)
        {
            Log.Warn($"查找样式字段 {name} 失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>解析 "Auto" / "Square" / "Round" / "Segmented"；空串与未知值回落 Auto。</summary>
    public static CardMeterShape Parse(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "square":
            case "直角":
                return CardMeterShape.Square;
            case "round":
            case "圆角":
                return CardMeterShape.Round;
            case "segmented":
            case "segment":
            case "分段":
                return CardMeterShape.Segmented;
            default:
                return CardMeterShape.Auto;
        }
    }

    /// <summary>读全局令牌；设置任务还没加字段时返回 Auto（= 保持旧行为）。</summary>
    public static CardMeterShape FromStyle(StyleSettings style, bool ring)
    {
        if (style is null) return CardMeterShape.Auto;

        FieldInfo field = ring ? RingShapeField : ProgressShapeField;
        if (field is null) return CardMeterShape.Auto;

        try { return Parse(field.GetValue(style) as string); }
        catch (Exception ex)
        {
            Log.Warn($"读取{(ring ? "圆环" : "进度条")}样式令牌失败: {ex.Message}");
            return CardMeterShape.Auto;
        }
    }
}

/// <summary>
/// 卡片进度条的唯一实现（2.47.0）。
///
/// 以前媒体 / 中转站走 <see cref="CardStatus"/>，歌词卡自己拼一条 3px Border：
/// 后者既不吃「分段进度」开关，也没有进度条颜色令牌，改一处颜色要改两套代码。
/// 现在两种形态都收在这里：
///  · 分段（终末地 M5）：<see cref="CardSegmentBar"/>，28 段直角块，与仪表读数同一几何语言；
///  · 连续：3px 半圆端头，旧观感。
/// 只有这一个控件同时改值 / 换色，调用方拿 0–1 的进度直接赋值即可。
/// </summary>
public sealed class CardProgressBar : Grid
{
    /// <summary>
    /// 正在显示的进度（0–1）：<see cref="Value"/> 是目标值，这里是动画当前值。
    /// 动画由 WPF 的动画时钟推进——不建 DispatcherTimer，也不在 UI 线程写逐帧循环
    /// （AGENTS §6.3 / motion-audit §6）。
    /// 必须是可动画的普通依赖属性：RegisterReadOnly 注册出来的属性带
    /// IsAnimationProhibited，BeginAnimation 会直接抛 ArgumentException（自检踩过）。
    /// 对外只暴露 getter，写入仍由本类独占。
    /// </summary>
    public static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register(
        "DisplayValue", typeof(double), typeof(CardProgressBar),
        new FrameworkPropertyMetadata(0.0, OnDisplayValueChanged));

    readonly CardSegmentBar _segment;
    readonly Grid _legacy;
    readonly Border _track;
    readonly Border _fill;
    StyleSettings _style;
    bool _segmented = true;
    bool? _forcedSegmented;
    double _barThickness = 3;
    bool _squareCap;
    CardMeterShape _shape = CardMeterShape.Auto;
    double _value;

    public CardProgressBar()
    {
        SnapsToDevicePixels = true;

        _segment = new CardSegmentBar
        {
            Height = 4,
            Value = 0,
            Segments = 28,
            Gap = 2
        };

        _track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5) };
        _fill = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        // 连续态只有 3px，而分段态 4px；垂直居中让 1px 差落在上下而不是整条贴顶。
        _legacy = new Grid { VerticalAlignment = VerticalAlignment.Center };
        _legacy.Children.Add(_track);
        _legacy.Children.Add(_fill);

        Children.Add(_legacy);
        Children.Add(_segment);
        SizeChanged += (s, e) => UpdateFillWidth();
    }

    /// <summary>0–1 的确定进度；越界自动夹紧。</summary>
    public double Value
    {
        get => _value;
        set
        {
            double next = Math.Max(0, Math.Min(1, value));
            if (Math.Abs(_value - next) < 1e-9) return;
            _value = next;
            AnimateTo(next);
        }
    }

    /// <summary>true = 直角分段；false = 连续条（厚度由 <see cref="BarThickness"/> 决定）。</summary>
    public bool Segmented => _segmented;

    /// <summary>
    /// 几何形态。Auto（默认）= 沿用旧行为：跟随「分段进度」令牌与
    /// <see cref="ForcedSegmented"/> / <see cref="SquareCap"/>；显式设置后覆盖这些旧开关。
    /// </summary>
    public CardMeterShape Shape
    {
        get => _shape;
        set
        {
            if (_shape == value) return;
            _shape = value;
            ApplyMode();
            ApplyGeometry();
        }
    }

    /// <summary>
    /// 强制分段开关；null（默认）= 跟随样式的「分段进度」令牌。
    /// 必须在 <see cref="ApplyStyle"/> 之后调用也能覆盖——数据仪表卡的直角条要
    /// 「实心直角」而不是 28 段分段，就是靠这里把分段关掉。
    /// </summary>
    public bool? ForcedSegmented
    {
        get => _forcedSegmented;
        set
        {
            if (_forcedSegmented == value) return;
            _forcedSegmented = value;
            ApplyMode();
        }
    }

    /// <summary>
    /// 连续态（非分段）的条高（DIP）。默认 3 保持旧观感；数据仪表卡用 6 让
    /// 直角 / 圆角进度条在四行布局里仍然看得清。分段态不受影响。
    /// </summary>
    public double BarThickness
    {
        get => _barThickness;
        set
        {
            double next = Math.Max(1, Math.Min(16, value));
            if (Math.Abs(_barThickness - next) < 1e-9) return;
            _barThickness = next;
            ApplyGeometry();
        }
    }

    /// <summary>连续态是否直角：true = 端头切平，false = 半圆端头（默认，旧观感）。</summary>
    public bool SquareCap
    {
        get => _squareCap;
        set
        {
            if (_squareCap == value) return;
            _squareCap = value;
            ApplyGeometry();
        }
    }

    /// <summary>轨道画刷（连续 / 分段共用）。</summary>
    public Brush TrackBrush
    {
        get => _track.Background;
        set
        {
            _track.Background = value;
            _segment.TrackBrush = value;
        }
    }

    /// <summary>填充画刷。状态色覆盖由调用方决定（<see cref="CardStatus"/> 按 Kind 换色）。</summary>
    public Brush FillBrush
    {
        get => _fill.Background;
        set
        {
            _fill.Background = value;
            _segment.FillBrush = value;
        }
    }

    /// <summary>
    /// 按卡片样式刷新：分段形态取全局进度形态（Auto 时回落到旧的分段开关），轨道按前景色派生，
    /// 填充取进度条颜色令牌（空配置时等于强调色）。
    /// </summary>
    public void ApplyStyle(StyleSettings style)
    {
        StyleSettings s = style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);

        TrackBrush = CardPalette.Brush(foreground, 0.12);
        FillBrush = CardPalette.Brush(tokens.Progress);

        _style = s;
        _segmented = EndfieldVisuals.SegmentProgress(s);
        ApplyMode();
        ApplyGeometry();
    }

    /// <summary>
    /// 把「显式 Shape / 强制分段 / 全局令牌 / 旧分段开关」解析成实际形态。
    /// 优先级：显式 <see cref="Shape"/> &gt; <see cref="ForcedSegmented"/> &gt; 全局令牌 &gt; 旧开关。
    /// </summary>
    CardMeterShape ResolveShape()
    {
        if (_shape != CardMeterShape.Auto) return _shape;

        if (_forcedSegmented.HasValue)
            return _forcedSegmented.Value
                ? CardMeterShape.Segmented
                : (_squareCap ? CardMeterShape.Square : CardMeterShape.Round);

        CardMeterShape token = CardMeterShapeParser.FromStyle(_style, ring: false);
        if (token != CardMeterShape.Auto) return token;

        if (_style is not null && EndfieldVisuals.SegmentProgress(_style))
            return CardMeterShape.Segmented;

        return _squareCap ? CardMeterShape.Square : CardMeterShape.Round;
    }

    /// <summary>把解析后的形态落到可视元素：分段只显示 <see cref="CardSegmentBar"/>，其余显示连续条。</summary>
    void ApplyMode()
    {
        bool segmented = ResolveShape() == CardMeterShape.Segmented;
        _segmented = segmented;
        _segment.Visibility = segmented ? Visibility.Visible : Visibility.Collapsed;
        _legacy.Visibility = segmented ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>连续态的厚度与端头：直角 = 圆角 0，圆角 = 半高；分段态固定 4。</summary>
    void ApplyGeometry()
    {
        CardMeterShape shape = ResolveShape();
        double thickness = Math.Max(1, _barThickness);
        _track.Height = thickness;
        _fill.Height = thickness;
        _segment.Height = 4;

        double radius = shape == CardMeterShape.Square ? 0 : thickness / 2.0;
        _track.CornerRadius = new CornerRadius(radius);
        _fill.CornerRadius = new CornerRadius(radius);
    }

    /// <summary>动画当前值（0–1）。DP 可动画，对外只暴露 getter。</summary>
    double DisplayValue => (double)GetValue(DisplayValueProperty);

    /// <summary>
    /// 把显示值推到 <paramref name="target"/>：允许动效时 200ms 过渡，否则直接落值。
    /// 未加载 / 不可见（卡片折叠、离屏、降载）一律直接落值——那些帧本来就不会被人看到，
    /// 启动动画只会在恢复可见时补播一段"迟到的进度"。
    /// </summary>
    void AnimateTo(double target)
    {
        bool animate = UiKitMotion.Play && IsLoaded && IsVisible && ActualWidth > 0;
        if (!animate)
        {
            BeginAnimation(DisplayValueProperty, null);
            SetValue(DisplayValueProperty, target);
            return;
        }

        double from = DisplayValue;
        SetValue(DisplayValueProperty, target);
        if (Math.Abs(from - target) < 1e-9) return;

        BeginAnimation(DisplayValueProperty,
            new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(UiKitMotion.MeterMs))
            {
                EasingFunction = UiKitMotion.Ease,
                FillBehavior = FillBehavior.Stop
            });
    }

    static void OnDisplayValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((CardProgressBar)d).ApplyDisplay((double)e.NewValue);

    /// <summary>把显示值落到两种形态的元素上（分段条 / 连续条共用一份进度）。</summary>
    void ApplyDisplay(double value)
    {
        _segment.Value = value;
        UpdateFillWidth(value);
    }

    void UpdateFillWidth() => UpdateFillWidth(DisplayValue);

    void UpdateFillWidth(double value) => _fill.Width = Math.Max(0, _track.ActualWidth * value);
}
