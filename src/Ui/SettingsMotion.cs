using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗专用动效（2.45.3，只服务 <see cref="SettingsWindow"/>）。
///
/// 节奏取自 docs/design/ui-endfield-motion-终末地动效.md：短（0.12–0.20s）、硬（只动透明度 / 位移，不用弹跳）、
/// 不过冲（QuadraticEase EaseOut，或线性），且退场比入场短。窗口级动作的时长都写在下面的常量里，
/// 改节奏只改这里，不散落到事件处理器。
///
/// P1-01 / P1-02（2.52.0）后不再有「整页淡入」与「高度动画」：这两类动画的每一帧都要让
/// 整窗重新合成（高度动画还要整页重排），在本窗口的逐像素 alpha 表面上代价最贵。
/// 展开类动作统一改为「布局一次 + 120ms 淡入上浮」，只走渲染。
///
/// 批次 B（P2-02）：开场整窗 opacity + scale 也一并删除——那是最贵的一类动画：
/// 每帧都要重新合成 / 重采样整扇窗口，成本只与窗口面积有关，和内容复杂度无关。
/// 现在开窗直接落终态，只保留 120ms 的退场淡出（关闭时一次，用户还能看见窗口在走）。
///
/// 三个必须尊重的开关，任一命中就**直接到终态**，绝不把窗口留在 Opacity 0 或错误高度：
/// · 用户「减少动效」（<see cref="SyncReduceMotion"/>，来自 Behavior.ReduceMotion）；
/// · 系统关闭「显示动画」（<see cref="SystemParameters.ClientAreaAnimation"/>）；
/// · 截图 / 自检（<see cref="CardMotion.SuppressedForCapture"/>，与卡片动效共用同一个开关，
///   不引入第二套全局状态）。
///
/// 实现约定：动画一律用 BeginAnimation 直接挂在元素上，不建 Storyboard 时钟树；
/// 位移用的 TranslateTransform 按元素缓存（ConditionalWeakTable），同一元素反复触发时复用，
/// 不每次分配。
/// </summary>
internal static class SettingsMotion
{
    /// <summary>窗口退场只淡出 120ms：走的时候不挡路，且绝不阻塞保存提示 / 退出流程。</summary>
    public const int WindowOutMs = 120;

    /// <summary>
    /// 页面切换：4px 位移归位 60ms（批次 B / P2-02 收敛）。
    ///
    /// 旧值 8px / 130ms 在 60Hz 上是 8 帧整页重新合成；设置窗内容区是整块大表面，
    /// 每帧成本与面积成正比。4px 只表达「换了一页」，60ms 让整个动作落在 4 帧内。
    /// 位移走 RenderTransform，不参与布局，所以不会引起重排。
    /// </summary>
    public const int PageMs = 60;

    /// <summary>左侧导航项悬停 / 选中：背景块与 3px 指示条 140ms。</summary>
    public const int NavMs = 140;

    /// <summary>
    /// 明暗切换：内容区不透明度起伏 120ms（整窗透明会透出桌面，所以只动内容）。
    /// P1-01 一并收短：这是整页 opacity，帧数越少越省。
    /// </summary>
    public const int ThemeMs = 120;

    /// <summary>分组 / 卡片体展开时的内容登场：120ms 淡入 + 6px 位移（只走渲染，不参与布局）。</summary>
    public const int RevealMs = 120;

    /// <summary>状态行文案更新淡入 150ms；只淡入不淡出，失败 / 警告因此常显。</summary>
    public const int StatusMs = 150;

    /// <summary>共享缓动：二次 EaseOut，起步快、收尾稳，无过冲。</summary>
    static readonly QuadraticEase EaseOut = CreateEase();

    /// <summary>位移 Transform 缓存：同一元素反复做切页 / 分组动画时复用。</summary>
    static readonly ConditionalWeakTable<UIElement, TranslateTransform> Offsets = new();

    /// <summary>导航项模板部件缓存（Fill / Bar / HoverFill 与指示条位移）。</summary>
    static readonly ConditionalWeakTable<DependencyObject, NavSlot> Navs = new();

    static bool _reduceMotion;

    /// <summary>
    /// 「设置窗动效」开关（C15）：只静音设置窗，不影响卡片。
    /// 默认 true；「减少动效」与动效档位「无」在 <see cref="CardMotion.SettingsPageMotion"/> 里已经否决。
    /// </summary>
    static bool _settingsPageMotion = true;

    /// <summary>
    /// 退场动画的作废令牌：淡出途中窗口被重新打开（Show）时，
    /// 旧的 Completed 回调必须放弃隐藏，否则刚打开的窗口会立刻被藏掉。
    /// </summary>
    static int _fadeToken;

    /// <summary>设置树里的「减少动效」变化时同步一次（LoadUi / 应用设置后调用）。</summary>
    public static void SyncReduceMotion(bool reduce) => _reduceMotion = reduce;

    /// <summary>设置树里的「设置窗动效」变化时同步一次（动效分区重算 / 应用设置后调用）。</summary>
    public static void SyncSettingsPageMotion(bool enabled) => _settingsPageMotion = enabled;

    /// <summary>
    /// 动效是否可用：截图 / 减少动效 / 设置窗动效 / 系统动画开关，任意一项关闭即直接到终态。
    /// 设置窗自己不再判断动效档位：分区把「档位=无」折进 <see cref="SyncSettingsPageMotion"/> 的入参，
    /// 保证「设置窗看到的开关状态」与「实际是否播放」是同一条判定。
    /// </summary>
    public static bool Enabled =>
        SystemParameters.ClientAreaAnimation
        && CardMotion.ResolveSettingsPageMotion(_settingsPageMotion, CardMotion.Profile,
            _reduceMotion, CardMotion.SuppressedForCapture);

    static QuadraticEase CreateEase()
    {
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }

    static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    // ==================== 窗口 ====================

    /// <summary>
    /// 窗口重新可见：作废可能还在跑的退场淡出，并确保窗口处于完全可见的终态。
    ///
    /// 批次 B（P2-02）之前这里播「整窗 0 → 1 淡入 + 0.985 → 1 缩放」。整窗 opacity 会强制
    /// 中间表面、整窗缩放会重采样整块内容，在 1400×1025@125% 下每帧成本只与面积有关，
    /// 属于最贵的一类动画；用户感知到的只是「窗口出现得慢一点」。现在直接落终态。
    /// </summary>
    public static void CancelWindowFade(FrameworkElement root)
    {
        _fadeToken++;
        if (root is null) return;
        root.BeginAnimation(UIElement.OpacityProperty, null);
        root.Opacity = 1;
    }

    /// <summary>
    /// 关闭前淡出 120ms，完成时回调 <paramref name="done"/> 真正隐藏。
    /// 返回 false 表示这次不播（动效关闭 / 窗口本来就不可见），调用方必须立刻自己隐藏，
    /// 不能因为动画把关闭流程挂起——保存提示与退出流程都不允许被延时。
    /// </summary>
    public static bool TryFadeWindowOut(FrameworkElement root, Action done)
    {
        if (root is null || done is null || !Enabled || !root.IsVisible) return false;

        int token = ++_fadeToken;
        root.BeginAnimation(UIElement.OpacityProperty, null);
        root.Opacity = 1;

        var fade = new DoubleAnimation(1, 0, Ms(WindowOutMs))
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (sender, args) =>
        {
            // 淡出途中被重新打开：这次退场作废，不能隐藏用户的窗口。
            if (token != _fadeToken) return;
            root.BeginAnimation(UIElement.OpacityProperty, null);
            root.Opacity = 1;
            done();
        };
        root.BeginAnimation(UIElement.OpacityProperty, fade);
        return true;
    }

    // ==================== 页面 / 分组内容 ====================

    /// <summary>
    /// 水平位移归位（页面切换、以及以后任何「内容换了一页」的场景共用）。
    ///
    /// 起点是 <paramref name="fromX"/>、终点 0；FillBehavior.Stop 让动画结束后回到基础值，
    /// 所以连续快速切换时后来的一次直接替换前一次时钟，不会留下偏位的中间态。
    ///
    /// P1-01：**不做整页淡入**。整页 opacity 的每一帧都要重新混合整窗像素，
    /// 在这扇逐像素 alpha 的分层窗上等于每帧重合成整块表面；位移已经足够表达「换页了」。
    /// </summary>
    public static void SlideIn(UIElement element, double fromX, int durationMs)
    {
        if (element is null) return;

        ResetElement(element);
        if (!Enabled || Math.Abs(fromX) < 0.01) return;

        var slide = new DoubleAnimation(fromX, 0, Ms(durationMs))
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        OffsetOf(element).BeginAnimation(TranslateTransform.XProperty, slide);
    }

    /// <summary>把元素上的新动效压到终态（透明度 1、位移 0）。禁用动效与重复触发都先走这里。</summary>
    public static void ResetElement(UIElement element)
    {
        if (element is null) return;

        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 1;

        if (!Offsets.TryGetValue(element, out TranslateTransform offset)) return;
        offset.BeginAnimation(TranslateTransform.XProperty, null);
        offset.X = 0;
        offset.BeginAnimation(TranslateTransform.YProperty, null);
        offset.Y = 0;
    }

    static TranslateTransform OffsetOf(UIElement element)
    {
        if (Offsets.TryGetValue(element, out TranslateTransform cached)) return cached;

        var offset = new TranslateTransform();
        Offsets.Add(element, offset);
        element.RenderTransform = offset;
        return offset;
    }

    // ==================== 折叠分组 ====================

    /// <summary>
    /// 卡片设置体的展开 / 收起（P1-02：不再做高度动画）。
    ///
    /// 卡片的 Body 是带 Visibility 绑定的 StackPanel（不是 Expander 模板部件），
    /// 所以展开时先接管本地 Visibility，等淡入结束再清掉，让绑定恢复管辖（与旧实现同一时机）。
    /// 收起直接交回绑定：为「收」逐帧重排整页不值当。
    /// </summary>
    public static void AnimateBody(FrameworkElement body, bool expand)
    {
        if (body is null) return;

        // 先摘掉历史实现（2.45.5 高度动画）可能留下的本地高度与裁切。
        body.BeginAnimation(FrameworkElement.HeightProperty, null);
        body.ClearValue(FrameworkElement.HeightProperty);
        body.ClipToBounds = false;

        if (!expand || !Enabled)
        {
            ResetElement(body);
            // 本地 Visibility 必须交回绑定，否则绑定永远看不到 Collapsed。
            body.ClearValue(UIElement.VisibilityProperty);
            return;
        }

        // 绑定可能还没刷新到展开态；本地先可见，让它参与这一轮布局（布局只发生一次）。
        body.Visibility = Visibility.Visible;
        Reveal(body, () => body.ClearValue(UIElement.VisibilityProperty));
    }

    /// <summary>
    /// 折叠分组的展开 / 收起（P1-02）。
    ///
    /// 旧实现把 body.Height 从当前值动画到目标值，200ms 内**每一帧都要重排整页** ——
    /// 实测这是设置窗唯一能稳定打出掉帧的动效（分层窗下 11/86 帧 > 20ms，最大 34ms）。
    /// 现在：展开 = 一次性布局到最终高度，再给内容 120ms 淡入 + 6px 上浮（只走渲染）；
    /// 收起 = 立刻折叠。为什么不用缩放 / 裁切替代高度动画：缩放会把文字纵向压扁，
    /// 只裁切又不能让下面的分组跟着回流，两者都换不回原观感。
    /// </summary>
    public static void AnimateSection(Expander expander, ContentPresenter body, bool expand)
    {
        if (expander is null || body is null) return;

        body.BeginAnimation(FrameworkElement.HeightProperty, null);
        body.ClearValue(FrameworkElement.HeightProperty);
        body.ClipToBounds = false;
        // 交回模板触发器：可见性由 IsExpanded 决定，不再靠本地值压住。
        body.ClearValue(UIElement.VisibilityProperty);

        if (!expand) { ResetElement(body); return; }
        Reveal(body, null);
    }

    /// <summary>
    /// 内容登场：120ms 淡入 + 6px 上浮。只动不透明度与 RenderTransform，**不参与布局**，
    /// 因此不会像高度动画那样逐帧重排页面。完成回调用于交还 Visibility 绑定。
    ///
    /// 基础值保持终态（1 / 0）再叠加动画：FillBehavior.Stop 结束后自动回到基础值，
    /// 连续展开 / 收起时后来的一次直接替换前一次时钟，不会留下半透明的中间态。
    /// </summary>
    static void Reveal(FrameworkElement element, Action completed)
    {
        if (element is null) return;

        ResetElement(element);

        if (!Enabled)
        {
            completed?.Invoke();
            return;
        }

        var fade = new DoubleAnimation(0, 1, Ms(RevealMs))
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        if (completed is not null) fade.Completed += (sender, args) => completed();
        element.BeginAnimation(UIElement.OpacityProperty, fade);

        // 上浮 6px：起点由动画给，基础值仍是 0，播完自然归位。
        OffsetOf(element).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(6, 0, Ms(RevealMs))
            {
                EasingFunction = EaseOut,
                FillBehavior = FillBehavior.Stop
            });
    }

    // ==================== 左侧导航 ====================

    /// <summary>
    /// 导航项选中态：强调底块 0 → 0.78、3px 指示条 0 → 1 且从 -3px 滑到 0（140ms）。
    /// 只改透明度与 Transform，不参与布局，所以悬停 / 选中不会让文字位置抖动。
    /// 正文字色与字重仍由模板触发器在选中那一刻切换（规范：状态不只靠动效表达）。
    /// </summary>
    public static void NavSelected(DependencyObject item, bool selected, bool animate = true)
    {
        NavSlot slot = NavOf(item);
        if (slot.Fill is not null) FadeNav(slot.Fill, selected ? 0.78 : 0, animate);

        if (slot.Bar is null) return;
        FadeNav(slot.Bar, selected ? 1 : 0, animate);

        TranslateTransform offset = slot.BarOffset;
        if (offset is null) return;
        if (!animate || !Enabled)
        {
            offset.BeginAnimation(TranslateTransform.XProperty, null);
            offset.X = selected ? 0 : -3;
            return;
        }

        offset.BeginAnimation(TranslateTransform.XProperty, null);
        offset.X = 0;
        var slide = new DoubleAnimation(-3, 0, Ms(NavMs))
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        offset.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    /// <summary>导航项悬停：HoverBg 底块 0 → 1 / 1 → 0，只换透明度，不放大、不上浮。</summary>
    public static void NavHover(DependencyObject item, bool over)
    {
        NavSlot slot = NavOf(item);
        if (slot.HoverFill is null) return;
        FadeNav(slot.HoverFill, over ? 1 : 0, true);
    }

    /// <summary>
    /// 导航底块的不透明度过渡。基础值直接写成目标值，动画用 Stop 回落——
    /// 这样中途被打断时读到的当前值就是动画值，下一次从半路继续，不会闪一下。
    /// </summary>
    static void FadeNav(UIElement element, double target, bool animate)
    {
        double from = element.Opacity;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = target;

        if (!animate || !Enabled || Math.Abs(from - target) < 0.001) return;
        var fade = new DoubleAnimation(from, target, Ms(NavMs))
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>
    /// 切换导航项模板后清空模板部件缓存。换 ItemContainerStyle 时 ListBoxItem 实例通常不变，
    /// 但 Fill / Bar / HoverFill 已被新模板重建；旧缓存继续写只会驱动已从可视树摘掉的元素，
    /// 表现成“选中态没有底块 / 指示条”。调用方换完样式后调本方法，再重放 NavSelected。
    /// </summary>
    public static void ResetNavCache() => Navs.Clear();

    static NavSlot NavOf(DependencyObject item)
    {
        if (Navs.TryGetValue(item, out NavSlot cached)) return cached;

        var slot = new NavSlot();
        if (item is Control control && control.Template is ControlTemplate template)
        {
            slot.Fill = template.FindName("Fill", control) as Border;
            slot.Bar = template.FindName("Bar", control) as Border;
            slot.HoverFill = template.FindName("HoverFill", control) as Border;
        }

        if (slot.Bar is not null)
        {
            // 模板内联的 RenderTransform 会被 WPF 冻结（而且可能被所有模板实例共享），
            // 直接对它 BeginAnimation 会抛「已密封或已冻结」。这里换成代码创建的实例再动。
            slot.BarOffset = slot.Bar.RenderTransform as TranslateTransform;
            if (slot.BarOffset is null || slot.BarOffset.IsFrozen)
            {
                slot.BarOffset = new TranslateTransform(-3, 0);
                slot.Bar.RenderTransform = slot.BarOffset;
            }
        }

        // 模板还没套用时部件全是 null：这次不缓存，等下次事件再解析。
        if (slot.Fill is null && slot.Bar is null && slot.HoverFill is null) return slot;

        Navs.Add(item, slot);
        return slot;
    }

    // ==================== 主题 / 状态行 ====================

    /// <summary>
    /// 明暗切换后给内容区一次 160ms 的不透明度起伏（1 → 0.84 → 1）。
    /// 不动整窗透明度：窗口是 AllowsTransparency，整窗变淡会直接透出桌面；
    /// 只让内容在已换过颜色的底板上轻落一次，看起来像交叉淡化，也不会闪白 / 闪黑。
    /// </summary>
    public static void PlayThemeDip(FrameworkElement content)
    {
        if (content is null) return;

        content.BeginAnimation(UIElement.OpacityProperty, null);
        content.Opacity = 1;
        if (!Enabled) return;

        var dip = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        dip.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0), EaseOut));
        dip.KeyFrames.Add(new EasingDoubleKeyFrame(0.84, KeyTime.FromPercent(0.4), EaseOut));
        dip.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(Ms(ThemeMs)), EaseOut));
        content.BeginAnimation(UIElement.OpacityProperty, dip);
    }

    /// <summary>
    /// 状态行文案更新时淡入 150ms。只淡入、从不淡出：失败 / 警告必须一直看得见，
    /// 不允许「过一会儿自己消失」。空文案（清空状态行）直接落终态。
    /// </summary>
    public static void FadeStatusIn(TextBlock status)
    {
        if (status is null) return;

        status.BeginAnimation(UIElement.OpacityProperty, null);
        status.Opacity = 1;
        if (!Enabled || string.IsNullOrEmpty(status.Text)) return;

        var fade = new DoubleAnimation(0, 1, Ms(StatusMs))
        {
            EasingFunction = EaseOut,
            FillBehavior = FillBehavior.Stop
        };
        status.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>导航项模板里参与动效的部件（第一次解析后缓存）。</summary>
    sealed class NavSlot
    {
        public Border Fill;
        public Border Bar;
        public Border HoverFill;
        public TranslateTransform BarOffset;
    }
}
