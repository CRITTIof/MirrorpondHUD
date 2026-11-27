using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 性能采样开关与计数器（2.27.0）。只在 <c>--perf</c> 下开启，正常运行时所有计数方法
/// 都直接 return，不改变生产路径。
///
/// 目的：在优化 TextCanvas / GlassFeed 之前先拿到同一台机器上的真实基线：
/// · TextCanvas 每次 Measure / OnRender 重建了多少行、多少 FormattedText；
/// · GlassFeed 每帧新分配多少像素缓冲、其中多少会进 LOH；
/// · 采样窗口内的 GC 分配量与 Gen0/1/2 次数。
/// </summary>
internal static class PerformanceProbe
{
    static volatile bool _enabled;
    static DateTime _startUtc;
    static long _allocStart;
    static int _gen0Start;
    static int _gen1Start;
    static int _gen2Start;

    static long _textMeasures;
    static long _textRenders;
    static long _textLines;
    static long _textRuns;

    static long _glassFrames;
    static long _glassBuffers;
    static long _glassBufferBytes;
    static long _glassLoh;
    static long _glassBitmaps;

    public static bool Enabled => _enabled;

    public static void Begin()
    {
        _startUtc = DateTime.UtcNow;
        _allocStart = GC.GetTotalAllocatedBytes(false);
        _gen0Start = GC.CollectionCount(0);
        _gen1Start = GC.CollectionCount(1);
        _gen2Start = GC.CollectionCount(2);

        Interlocked.Exchange(ref _textMeasures, 0);
        Interlocked.Exchange(ref _textRenders, 0);
        Interlocked.Exchange(ref _textLines, 0);
        Interlocked.Exchange(ref _textRuns, 0);
        Interlocked.Exchange(ref _glassFrames, 0);
        Interlocked.Exchange(ref _glassBuffers, 0);
        Interlocked.Exchange(ref _glassBufferBytes, 0);
        Interlocked.Exchange(ref _glassLoh, 0);
        Interlocked.Exchange(ref _glassBitmaps, 0);

        _enabled = true;
        Log.Info("性能采样开始（仅 --perf 模式启用计数器）");
    }

    public static void End()
    {
        if (!_enabled) return;
        _enabled = false;

        double seconds = Math.Max(0.001, (DateTime.UtcNow - _startUtc).TotalSeconds);
        long allocated = Math.Max(0, GC.GetTotalAllocatedBytes(false) - _allocStart);
        long buffers = Interlocked.Read(ref _glassBuffers);
        long bufferBytes = Interlocked.Read(ref _glassBufferBytes);

        Log.Info($"=== 性能采样结果（{seconds:0.0} 秒）===");
        Log.Info($"TextCanvas: Measure={Interlocked.Read(ref _textMeasures)}，OnRender={Interlocked.Read(ref _textRenders)}，BuildLine={Interlocked.Read(ref _textLines)}，FormattedText run={Interlocked.Read(ref _textRuns)}");
        Log.Info($"GlassFeed: 取样轮={Interlocked.Read(ref _glassFrames)}，像素缓冲分配={buffers}（{bufferBytes / 1024.0 / 1024.0:0.00} MB，平均 {(buffers == 0 ? "0" : (bufferBytes / buffers / 1024.0).ToString("0.0"))} KB/次），LOH(≥85KB)={Interlocked.Read(ref _glassLoh)}，BitmapSource={Interlocked.Read(ref _glassBitmaps)}");
        Log.Info($"GC: 分配={allocated / 1024.0 / 1024.0:0.00} MB，Gen0={(GC.CollectionCount(0) - _gen0Start)}，Gen1={(GC.CollectionCount(1) - _gen1Start)}，Gen2={(GC.CollectionCount(2) - _gen2Start)}，WorkingSet={Environment.WorkingSet / 1024.0 / 1024.0:0.0} MB");
        Log.Info("性能采样结束");
    }

    internal static void TextMeasure()
    {
        if (_enabled) Interlocked.Increment(ref _textMeasures);
    }

    internal static void TextRender()
    {
        if (_enabled) Interlocked.Increment(ref _textRenders);
    }

    internal static void TextLine()
    {
        if (_enabled) Interlocked.Increment(ref _textLines);
    }

    internal static void TextRun()
    {
        if (_enabled) Interlocked.Increment(ref _textRuns);
    }

    internal static void GlassFrame()
    {
        if (_enabled) Interlocked.Increment(ref _glassFrames);
    }

    internal static void GlassBuffer(int bytes)
    {
        if (!_enabled) return;
        Interlocked.Increment(ref _glassBuffers);
        Interlocked.Add(ref _glassBufferBytes, bytes);
        if (bytes >= 85 * 1024) Interlocked.Increment(ref _glassLoh);
    }

    internal static void GlassBitmap()
    {
        if (_enabled) Interlocked.Increment(ref _glassBitmaps);
    }
}

/// <summary>
/// --perf-settings 立即模式探针（2026-11-21 设置窗卡顿重构报告 §7.2 批次 E / §8.2）。
///
/// 目的：把「开窗 + 真实交互」的耗时变成可复跑数字。探针在真实设置窗上脚本化执行
/// 切 5 页、滚动、展开/折叠、换肤、拖动，逐帧用 Stopwatch 计「动作起点 → Dispatcher
/// 的 Render 队列排空」，再按步骤统计 p50 / p95 / &gt;20ms 帧数；分段耗时由
/// <see cref="SettingsPerf"/> 汇总（Load.cs 等宿主路径的埋点由 Lead 集成）。
///
/// 退出码约定（与 --selftest / --screenshot 一致）：
/// · 无实例、报告写出成功 → 0；
/// · 已有实例在运行 → 由 App 的单实例检查直接 Shutdown(2)，本类不会被调用；
/// · 参数非法 / 路径不可写 / 探针内部异常 → 非 0，且必须 Log.Error（不伪造成功）。
/// </summary>
internal static class SettingsProbe
{
    /// <summary>展开/折叠采样目标组数（报告 §8.2「展开/折叠 5 组」）。</summary>
    const int SectionTarget = 5;

    /// <summary>滚动采样步数（约 1.5 秒的用户滚动拆成固定步数，便于跨机器对比）。</summary>
    const int ScrollSteps = 30;

    /// <summary>每根滑块推进的步数（3 根 × 12 步 ≈ 一次拖动的逐帧布局）。</summary>
    const int DragSteps = 12;

    /// <summary>
    /// 解析 <c>--perf-settings &lt;路径&gt;</c> / <c>--perf-settings=&lt;路径&gt;</c>。
    /// 返回值表示「参数是否存在」：参数不存在时返回 false 且 error 为 null；
    /// 参数存在但缺值 / 把下一个选项当路径时返回 false 且 error 非空 ——
    /// 调用方必须把后者当成明确失败，不能落回正常启动冒充成功。
    /// </summary>
    internal static bool TryParseArguments(IReadOnlyList<string> args, out string value, out string error)
    {
        value = null;
        error = null;
        if (args is null) return false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is null) continue;

            if (string.Equals(arg, "--perf-settings", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Count)
                {
                    error = "缺少报告输出路径";
                    return false;
                }

                string next = args[i + 1];
                if (string.IsNullOrWhiteSpace(next))
                {
                    error = "缺少报告输出路径";
                    return false;
                }
                if (next.StartsWith("--", StringComparison.Ordinal))
                {
                    // 典型误用：--perf-settings --visible 会把下一个选项当成报告文件名。
                    error = $"缺少报告输出路径（读到的是另一个选项 {next}）";
                    return false;
                }

                value = next;
                return true;
            }

            if (arg.StartsWith("--perf-settings=", StringComparison.OrdinalIgnoreCase))
            {
                string inline = arg.Substring("--perf-settings=".Length);
                if (string.IsNullOrWhiteSpace(inline))
                {
                    error = "缺少报告输出路径";
                    return false;
                }
                if (inline.StartsWith("--", StringComparison.Ordinal))
                {
                    error = $"缺少报告输出路径（读到的是另一个选项 {inline}）";
                    return false;
                }

                value = inline;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 报告输出路径校验（与截图 S-20 同思路，但报告不是 PNG）：
    /// 解析成绝对路径、无扩展名补 <c>.txt</c>、目录不存在则创建，
    /// 目标是目录 / 不可写 / 只读文件都算失败。
    /// </summary>
    internal static bool TryResolveOutputPath(string raw, out string path, out string error)
    {
        path = null;
        error = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "缺少报告输出路径";
            return false;
        }

        string text = raw.Trim();
        if (text.StartsWith("--", StringComparison.Ordinal))
        {
            error = $"缺少报告输出路径（读到的是另一个选项 {text}）";
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(text);
        }
        catch (Exception ex)
        {
            error = $"无法解析为绝对路径：{ex.Message}";
            return false;
        }

        if (string.IsNullOrEmpty(Path.GetExtension(full))) full += ".txt";

        string dir;
        try
        {
            dir = Path.GetDirectoryName(full);
        }
        catch (Exception ex)
        {
            error = $"无法确定报告输出目录：{ex.Message}";
            return false;
        }
        if (string.IsNullOrEmpty(dir))
        {
            error = "无法确定报告输出目录";
            return false;
        }

        try
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        }
        catch (Exception ex)
        {
            error = $"报告输出目录不可用（{dir}）：{ex.Message}";
            return false;
        }

        if (Directory.Exists(full))
        {
            error = $"报告路径是目录（{full}）";
            return false;
        }

        // 用一次 OpenOrCreate 验证可写：目录只读、文件被独占、目标是只读文件都会在这里失败。
        bool existed = File.Exists(full);
        try
        {
            using (new FileStream(full, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { }
        }
        catch (Exception ex)
        {
            error = $"报告文件不可写（{full}）：{ex.Message}";
            return false;
        }

        if (!existed)
        {
            // 校验只负责探路，不留 0 字节文件；删不掉也只是留一个空文件，记 Warn 不干扰主流程。
            try { File.Delete(full); }
            catch (Exception ex) { Log.Warn($"检查报告路径后清理空文件失败: {ex.Message}"); }
        }

        path = full;
        return true;
    }

    /// <summary>
    /// 执行探针并写报告。返回 true 表示报告已落盘（进程退出码 0）；
    /// false 表示探针内部失败（调用方映射成非 0），原因已经 Log.Error。
    /// </summary>
    internal static bool Run(string reportPath)
    {
        SettingsPerf.Enable();

        using Process process = Process.GetCurrentProcess();
        TimeSpan cpuStart = process.TotalProcessorTime;
        var wall = Stopwatch.StartNew();

        SettingsWindow window = null;
        string report = null;
        bool failed = false;

        try
        {
            Settings live = ConfigStore.Load();
            if (!SettingsWindow.TryClone(live, out Settings working, out string cloneError))
            {
                Log.Error($"--perf-settings 无法克隆设置树，探针取消（不改动用户配置）：{cloneError}");
                failed = true;
            }
            else
            {
                long constructToken = SettingsPerf.Begin(SettingsPerf.Stages.Construct);
                try
                {
                    window = new SettingsWindow(working, _ => true, (x, y, m) => { }, () => { });
                }
                finally
                {
                    SettingsPerf.End(SettingsPerf.Stages.Construct, constructToken);
                }

                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.ShowInTaskbar = false;
                window.Left = -20000;
                window.Top = -20000;

                long showToken = SettingsPerf.Begin(SettingsPerf.Stages.Show);
                try
                {
                    window.Show();
                    PumpRender(window.Dispatcher);
                }
                finally
                {
                    SettingsPerf.End(SettingsPerf.Stages.Show, showToken);
                }

                if (window.LoadFailed)
                {
                    // 设置树克隆失败时窗口会带着失败状态打开：报告只能反映构造期，必须明确写出来。
                    Log.Error("--perf-settings 设置窗 LoadUi 失败，交互数据不完整（状态行已显示原因）");
                    failed = true;
                }

                RunInteractions(window);

                double wallMs = wall.Elapsed.TotalMilliseconds;
                TimeSpan cpu = process.TotalProcessorTime - cpuStart;
                string body = SettingsPerf.Report();
                if (body is null)
                {
                    Log.Error("--perf-settings 性能计数器未启用，无法生成报告");
                    failed = true;
                }
                else
                {
                    report = ComposeReport(body, window, wallMs, cpu);
                }
            }
        }
        catch (Exception ex)
        {
            // 开窗 / 布局在无交互桌面、显卡驱动异常时可能直接抛：必须落成可见失败，退出码非 0。
            Log.Error("--perf-settings 探针执行失败", ex);
            failed = true;
        }
        finally
        {
            if (window is not null)
            {
                try { window.CloseForReal(); }
                catch (Exception ex) { Log.Warn($"--perf-settings 关闭设置窗失败: {ex.Message}"); }
            }
            SettingsPerf.Disable();
        }

        if (failed || report is null) return false;

        try
        {
            File.WriteAllText(reportPath, report, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Log.Error($"--perf-settings 写报告失败（{reportPath}）：{ex.Message}");
            return false;
        }

        Log.Info($"--perf-settings 报告已写入 {reportPath}");
        Log.Info("=== 设置窗性能探针报告 ===" + Environment.NewLine + report);
        return true;
    }

    /// <summary>
    /// 脚本化交互。顺序与 §8.2 的复测口径一一对应：
    /// 切 5 页（同时每页展开/折叠一组）→ 在外观页滚动 → 明暗换肤往返 → 拖动 3 根滑块。
    /// </summary>
    static void RunInteractions(SettingsWindow window)
    {
        int pages = window.NavList is null ? 0 : Math.Min(5, window.NavList.Items.Count);
        if (pages < 5)
            Log.Warn($"--perf-settings 设置页只有 {pages} 个页签（期望 5），切页样本偏少");

        // --- 切页 + 每页一组展开/折叠（报告要求 5 组） ---
        int groups = 0;
        long pageToken = SettingsPerf.Begin(SettingsPerf.Stages.PageSwitch);
        try
        {
            for (int i = 0; i < pages; i++)
            {
                int page = i;
                MeasureFrame(window, SettingsPerf.FrameSteps.PageSwitch, () => window.NavList.SelectedIndex = page);

                if (groups >= SectionTarget) continue;
                Expander section = FindFirstExpander(window.Tabs);
                if (section is null) continue;

                Expander captured = section;
                MeasureFrame(window, SettingsPerf.FrameSteps.Sections, () => captured.IsExpanded = false);
                MeasureFrame(window, SettingsPerf.FrameSteps.Sections, () => captured.IsExpanded = true);
                groups++;
            }
        }
        finally
        {
            SettingsPerf.End(SettingsPerf.Stages.PageSwitch, pageToken);
        }

        if (groups < SectionTarget)
            Log.Warn($"--perf-settings 只找到 {groups} 个可折叠分组（期望 {SectionTarget}），展开/折叠样本偏少");

        // --- 滚动：外观页内容最长，先真实点导航切过去（同样计入帧统计） ---
        if (window.NavList is not null && window.NavList.Items.Count > 1)
            MeasureFrame(window, SettingsPerf.FrameSteps.PageSwitch, () => window.NavList.SelectedIndex = 1);

        long scrollToken = SettingsPerf.Begin(SettingsPerf.Stages.Scroll);
        try
        {
            ScrollCurrentPage(window);
        }
        finally
        {
            SettingsPerf.End(SettingsPerf.Stages.Scroll, scrollToken);
        }

        // --- 换肤：真实点击主题切换按钮，明暗往返各一帧（走 ApplySettingsAppearance 全量重写资源） ---
        if (window.SettingsThemeToggle is null)
        {
            Log.Warn("--perf-settings 找不到设置页主题切换按钮，跳过换肤采样");
        }
        else
        {
            Button toggle = window.SettingsThemeToggle;
            MeasureFrame(window, SettingsPerf.FrameSteps.Theme, () => RaiseClick(toggle));
            MeasureFrame(window, SettingsPerf.FrameSteps.Theme, () => RaiseClick(toggle));
        }

        // --- 拖动：文字分区的三根滑块（字号 / 图标字号 / 内边距）各推进 12 步，
        //     覆盖逐帧布局与预览重渲染。阶段 2 M4d 起这三行归 appearance.text 模块所有，
        //     窗口不再有同名字段，按分区主体 + 滑块区间定位。 ---
        DependencyObject textSection = FindSectionBody(window, "appearance.text");
        DragSlider(window, FindSlider(textSection, 6, 96));
        DragSlider(window, FindSlider(textSection, 0.5, 3));
        DragSlider(window, FindSlider(textSection, 0, 80));
    }

    /// <summary>当前页里某个分区的已创建主体（只有已创建分区才有控件；未创建返回 null）。</summary>
    static DependencyObject FindSectionBody(SettingsWindow window, string sectionId)
    {
        object content = window?.Tabs?.SelectedContent;
        // SettingsPageHost 自己就是 UserControl（ContentControl）：只有「外面再包一层
        // ContentControl」的页才需要拆壳，先判页宿主再拆，避免把页宿主本身拆成 ScrollViewer。
        if (content is not SettingsPageHost && content is ContentControl outer) content = outer.Content;
        if (content is not SettingsPageHost page) return null;

        foreach (ISettingsSectionHost host in page.Sections)
        {
            if (!string.Equals(host.Section.Id, sectionId, StringComparison.Ordinal)) continue;
            return host is ContentControl control ? control.Content as DependencyObject : null;
        }
        return null;
    }

    /// <summary>按区间找滑块（同一分区里字号 6–96 / 图标 0.5–3 / 内边距 0–80 区间唯一）。</summary>
    static Slider FindSlider(DependencyObject root, double minimum, double maximum)
    {
        if (root is null) return null;
        if (root is Slider slider &&
            Math.Abs(slider.Minimum - minimum) < 0.0001 && Math.Abs(slider.Maximum - maximum) < 0.0001)
        {
            return slider;
        }

        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            Slider found = FindSlider(node, minimum, maximum);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>一帧 = 动作起点到 Dispatcher 的 Render 队列排空（含布局与 UI 线程渲染准备）。</summary>
    static void MeasureFrame(SettingsWindow window, string step, Action action)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            action();
        }
        finally
        {
            PumpRender(window.Dispatcher);
        }
        SettingsPerf.AddFrame(step, SettingsPerf.ElapsedMilliseconds(start));
    }

    /// <summary>
    /// 用 Render 优先级的空回调把 Measure / Arrange / 渲染准备队列排空。
    /// 与 Screenshots 的 Loaded 技巧同源；不用 CompositionTarget.Rendering 的间隔判掉帧
    /// （那跟合成时钟，测不到 UI 线程真实工作，报告 §8.3）。
    /// </summary>
    static void PumpRender(Dispatcher dispatcher)
    {
        if (dispatcher is null) return;
        dispatcher.Invoke(new Action(() => { }), DispatcherPriority.Render);
    }

    static void RaiseClick(Button button)
    {
        if (button is null) return;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
    }

    static void ScrollCurrentPage(SettingsWindow window)
    {
        // 选「可滚动高度最大」的 ScrollViewer：页面外层是主滚动区，内部卡片/列表还可能带自己的
        // ScrollViewer，取第一个可能滚到 0 高度的内层，滚动样本就白采了。
        ScrollViewer viewer = FindBestScrollViewer(window.Tabs);
        if (viewer is null)
        {
            Log.Warn("--perf-settings 当前页没有 ScrollViewer，跳过滚动采样");
            return;
        }

        double extent = viewer.ScrollableHeight;
        if (extent <= 0)
        {
            Log.Warn("--perf-settings 当前页没有可滚动高度（窗口可能高于内容），滚动采样跳过");
            return;
        }

        for (int i = 1; i <= ScrollSteps; i++)
        {
            double offset = extent * i / ScrollSteps;
            MeasureFrame(window, SettingsPerf.FrameSteps.Scroll, () => viewer.ScrollToVerticalOffset(offset));
        }
        viewer.ScrollToVerticalOffset(0);
    }

    static void DragSlider(SettingsWindow window, Slider slider)
    {
        if (slider is null)
        {
            Log.Warn("--perf-settings 找不到用于拖动采样的滑块，跳过一根");
            return;
        }

        double min = slider.Minimum;
        double max = slider.Maximum;
        if (!(max > min)) return;

        double start = Math.Min(Math.Max(slider.Value, min), max);
        double middle = min + (max - min) * 0.5;
        double target = start < middle ? min + (max - min) * 0.8 : min + (max - min) * 0.2;

        for (int i = 1; i <= DragSteps; i++)
        {
            double value = start + (target - start) * i / DragSteps;
            Slider captured = slider;
            double next = value;
            MeasureFrame(window, SettingsPerf.FrameSteps.Slider, () => captured.Value = next);
        }
    }

    static Expander FindFirstExpander(DependencyObject root)
    {
        if (root is null) return null;
        if (root is Expander expander) return expander;

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            Expander found = FindFirstExpander(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }

    static ScrollViewer FindBestScrollViewer(DependencyObject root)
    {
        ScrollViewer best = null;
        CollectScrollViewers(root, ref best);
        return best;
    }

    static void CollectScrollViewers(DependencyObject root, ref ScrollViewer best)
    {
        if (root is null) return;
        if (root is ScrollViewer viewer && (best is null || viewer.ScrollableHeight > best.ScrollableHeight))
            best = viewer;

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            CollectScrollViewers(VisualTreeHelper.GetChild(root, i), ref best);
    }

    static string ComposeReport(string body, SettingsWindow window, double wallMs, TimeSpan cpu)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== 设置窗性能探针报告（--perf-settings）===");
        sb.AppendLine($"时间: {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"机器: {Environment.MachineName}  逻辑处理器: {Environment.ProcessorCount}  架构: {RuntimeInformation.ProcessArchitecture}");
        sb.AppendLine($"运行时: {RuntimeInformation.FrameworkDescription}  版本: {typeof(SettingsWindow).Assembly.GetName().Version}");
        sb.AppendLine($"墙钟: {SettingsPerf.FormatMilliseconds(wallMs)}  CPU: {SettingsPerf.FormatMilliseconds(cpu.TotalMilliseconds)}（占 {PercentText(cpu.TotalMilliseconds, wallMs)}%）");
        if (window is not null)
            sb.AppendLine($"窗口: {window.ActualWidth:0}x{window.ActualHeight:0} DIP  页签: {(window.NavList is null ? 0 : window.NavList.Items.Count)}");
        sb.AppendLine("口径: 一帧 = 动作起点 → Dispatcher(Render) 队列排空（含布局与 UI 线程渲染准备）；>20ms 记一次掉帧。");
        sb.AppendLine("     分段耗时由 SettingsPerf.Begin/End 采集，嵌套段互不覆盖；未观测到的段会在末尾列出。");
        sb.AppendLine();
        sb.Append(body);
        sb.AppendLine();
        sb.AppendLine("复测口径见 docs/archive/reviews/2026/2026-11-21-settings-stutter-diagnosis-设置窗卡顿根因与重构方案.md §8。");
        sb.AppendLine("退出码: 0=报告已写出；2=已有实例在运行（App 单实例检查拒绝）；其它非 0=参数/路径/探针失败。");
        sb.AppendLine("普通运行（不带 --perf-settings）不会创建计时容器，SettingsPerf.Begin 直接返回 0，零额外分配与日志。");
        return sb.ToString();
    }

    static string PercentText(double part, double total) =>
        total <= 0 ? "0.0" : (100.0 * part / total).ToString("0.0", CultureInfo.InvariantCulture);
}
