using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>编辑途中重新定向时从当前显示位置出发，避免快速输入把光标拉回旧起点。</summary>
internal sealed class CaretMotion
{
    const double DurationMs = 90;
    Point _from;
    Point _target;
    double _started;
    bool _initialized;

    internal Point Sample(double now)
    {
        double t = Math.Clamp((now - _started) / DurationMs, 0, 1);
        double eased = 1 - Math.Pow(1 - t, 3);
        return _from + (_target - _from) * eased;
    }

    internal bool IsMoving(double now) => _from != _target && now < _started + DurationMs;

    internal void MoveTo(Point target, double now, bool animate)
    {
        if (_initialized && target == _target && animate) return;
        Point current = _initialized ? Sample(now) : target;
        _from = animate ? current : target;
        _target = target;
        _started = now;
        _initialized = true;
    }
}

/// <summary>
/// CLI 输入框的视觉光标。真实 TextBox 继续负责输入法、选区和编辑语义，覆盖层只画光标。
/// 不依赖 AdornerLayer，透明叠层窗口与插件中的输入行也能复用。
/// </summary>
internal sealed class CliCaretLayer : FrameworkElement
{
    internal static Func<bool> MotionAllowed { get; set; } = () => SystemParameters.ClientAreaAnimation;

    readonly TextBox _input;
    readonly CaretMotion _motion = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly DispatcherTimer _timer;
    bool _editing;
    bool _queued;
    bool _composing;
    bool _active;
    Rect _target = Rect.Empty;
    double _lastEdit;

    internal CliCaretLayer(TextBox input)
    {
        _input = input;
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTick;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (s, e) => UpdateFocus();
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        _input.TextChanged += OnTextChanged;
        _input.SelectionChanged += OnSelectionChanged;
        _input.GotKeyboardFocus += OnFocusChanged;
        _input.LostKeyboardFocus += OnFocusChanged;
        _input.LayoutUpdated += OnLayoutUpdated;
        TextCompositionManager.AddPreviewTextInputStartHandler(_input, OnCompositionStart);
        TextCompositionManager.AddPreviewTextInputHandler(_input, OnCompositionEnd);
        UpdateFocus();
    }

    void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _composing = false;
        _input.TextChanged -= OnTextChanged;
        _input.SelectionChanged -= OnSelectionChanged;
        _input.GotKeyboardFocus -= OnFocusChanged;
        _input.LostKeyboardFocus -= OnFocusChanged;
        _input.LayoutUpdated -= OnLayoutUpdated;
        TextCompositionManager.RemovePreviewTextInputStartHandler(_input, OnCompositionStart);
        TextCompositionManager.RemovePreviewTextInputHandler(_input, OnCompositionEnd);
        Deactivate();
    }

    void OnCompositionStart(object sender, TextCompositionEventArgs e)
    {
        // 组合文本由输入法管理，期间显示系统光标，避免候选定位与视觉光标分离。
        _composing = true;
        UpdateFocus();
    }

    void OnCompositionEnd(object sender, TextCompositionEventArgs e)
    {
        _composing = false;
        UpdateFocus();
    }

    void OnFocusChanged(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_input.IsKeyboardFocused) _composing = false;
        UpdateFocus();
    }

    void UpdateFocus()
    {
        bool active = IsLoaded && IsVisible && _input.IsKeyboardFocused && !_composing;
        if (!active) { Deactivate(); return; }
        if (!_active)
        {
            _active = true;
            _target = Rect.Empty;
            _lastEdit = _clock.Elapsed.TotalMilliseconds;
            _timer.Start();
        }
        _input.CaretBrush = Brushes.Transparent;
        QueueUpdate();
    }

    void Deactivate()
    {
        _active = false;
        _editing = false;
        _timer.Stop();
        _input.CaretBrush = _input.Foreground;
        InvalidateVisual();
    }

    void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _editing = true;
        QueueUpdate();
    }

    void OnSelectionChanged(object sender, RoutedEventArgs e) => QueueUpdate();
    void OnLayoutUpdated(object sender, EventArgs e) { if (_active) QueueUpdate(); }

    void QueueUpdate()
    {
        if (!_active || _queued) return;
        _queued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _queued = false;
            if (_active) UpdateTarget();
            _editing = false;
        }));
    }

    void UpdateTarget()
    {
        Rect target = _input.GetRectFromCharacterIndex(_input.CaretIndex);
        if (target.IsEmpty || target.Height <= 0) return;
        double now = _clock.Elapsed.TotalMilliseconds;
        bool changed = target != _target;
        if (changed)
        {
            bool animate = _editing && !_target.IsEmpty && MotionAllowed()
                && SystemParameters.ClientAreaAnimation && _input.SelectionLength == 0
                && Math.Abs(target.Y - _target.Y) < 1
                && Math.Abs(target.X - _target.X) < Math.Max(80, _input.FontSize * 5);
            _motion.MoveTo(target.TopLeft, now, animate);
            _target = target;
            _lastEdit = now;
        }
        if (!MotionAllowed() && _motion.IsMoving(now))
        {
            _motion.MoveTo(target.TopLeft, now, false);
            changed = true;
        }
        // ApplyStyle 会恢复原生 CaretBrush；换肤后仍由覆盖层接管。
        _input.CaretBrush = Brushes.Transparent;
        _timer.Interval = TimeSpan.FromMilliseconds(_motion.IsMoving(now) ? 16 : 100);
        // LayoutUpdated 也会由重绘触发；静止时不能再次请求重绘，否则 Render 队列会饿死输入和计时器。
        if (changed) InvalidateVisual();
    }

    void OnTick(object sender, EventArgs e)
    {
        UpdateFocus();
        if (_active)
        {
            UpdateTarget();
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_active || _target.IsEmpty || _input.SelectionLength != 0 || _input.IsReadOnly) return;
        double now = _clock.Elapsed.TotalMilliseconds;
        int blink = System.Windows.Forms.SystemInformation.CaretBlinkTime;
        if (!_motion.IsMoving(now) && blink > 0 && (now - _lastEdit) % (blink * 2.0) >= blink) return;
        Point position = _motion.Sample(now);
        // TextBox 返回控件坐标，覆盖层与其占同一格；裁剪到实际内容视口，滚动时不画进边框。
        if (_input.Template?.FindName("PART_ContentHost", _input) is FrameworkElement viewport)
        {
            Point origin = viewport.TranslatePoint(new Point(), _input);
            dc.PushClip(new RectangleGeometry(new Rect(origin, viewport.RenderSize)));
            dc.DrawRectangle(_input.Foreground, null,
                new Rect(position.X, position.Y, Math.Max(1, SystemParameters.CaretWidth), _target.Height));
            dc.Pop();
        }
    }
}
