using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗分段计时（2026-11-21 设置窗卡顿重构报告 §7.2 批次 E / §8.2 复测口径）。
///
/// 契约：
/// · 只有 <c>--perf-settings</c> 立即模式会调用 <see cref="Enable"/>；其余运行路径
///   <see cref="Enabled"/> 恒为 false，<see cref="Begin"/> 直接返回 0、<see cref="End"/> 与
///   <see cref="AddFrame"/> 立即返回，不分配、不拼字符串、不写日志 —— 生产路径零额外开销。
/// · 段名统一用 <see cref="Stages"/> 常量，调用方用 Begin/End 包住可能阻塞的步骤。
///   SettingsWindow.Load.cs 的埋点由 Lead 集成，这里只提供稳定 API 与段名。
/// · 单段耗时超过 <see cref="WarnThresholdMs"/> 才 Log.Warn；警告本身也只在 perf 模式产生，
///   失败可见但不会污染普通运行的日志。
/// · <see cref="Report"/> 输出帧 p50 / p95 / &gt;20ms 与每段 n / 总耗时 / p50 / p95 / 最大，
///   供 --perf-settings 写文件并回显到日志。
/// </summary>
internal static class SettingsPerf
{
    /// <summary>单段耗时告警阈值（毫秒）。报告 §8.2 用 &gt;20ms 记一次掉帧，段耗时沿用同一阈值。</summary>
    internal const double WarnThresholdMs = 20.0;

    /// <summary>设置窗各阶段名。埋点与报告共用，避免两边字符串漂移。</summary>
    internal static class Stages
    {
        public const string Construct = "构造";
        public const string Appearance = "外观";
        public const string Groups = "分组";
        public const string LoadUi = "LoadUi";
        public const string Devices = "设备";
        public const string Editors = "编辑器";
        public const string Preview = "预览";
        public const string Layout = "布局";
        public const string Show = "Show";
        public const string PageSwitch = "切页";
        public const string Scroll = "滚动";
    }

    /// <summary>交互帧的步骤名（探针按步骤分组统计 p50/p95/&gt;20ms）。</summary>
    internal static class FrameSteps
    {
        public const string PageSwitch = "切页";
        public const string Scroll = "滚动";
        public const string Sections = "展开/折叠";
        public const string Theme = "换肤";
        public const string Slider = "拖动";
    }

    /// <summary>一组耗时样本的统计结果（不可变；零样本时各字段为 0）。</summary>
    internal readonly struct DurationStats
    {
        internal DurationStats(int count, double total, double p50, double p95, double max, int over20)
        {
            Count = count;
            Total = total;
            P50 = p50;
            P95 = p95;
            Max = max;
            Over20 = over20;
        }

        /// <summary>样本数。</summary>
        public int Count { get; }

        /// <summary>样本总和（毫秒）。帧统计里一般不用，分段耗时用来算“总耗时”。</summary>
        public double Total { get; }

        /// <summary>P50（毫秒，nearest-rank）。</summary>
        public double P50 { get; }

        /// <summary>P95（毫秒，nearest-rank）。</summary>
        public double P95 { get; }

        /// <summary>最大值（毫秒）。</summary>
        public double Max { get; }

        /// <summary>&gt; <see cref="WarnThresholdMs"/> 的样本数（掉帧次数）。</summary>
        public int Over20 { get; }
    }

    // 只有 Enable() 之后才分配；普通运行路径这些字段保持 null，Begin/End 直接短路。
    static volatile bool _enabled;
    static object _gate;
    static List<double> _frames;
    static Dictionary<string, StageData> _frameSteps;
    static Dictionary<string, StageData> _sections;

    /// <summary>是否处于 perf 模式。普通运行路径恒为 false。</summary>
    internal static bool Enabled => _enabled;

    /// <summary>打开计时。只有 --perf-settings 调用；重复调用幂等。</summary>
    internal static void Enable()
    {
        if (_enabled) return;
        _gate = new object();
        _frames = new List<double>();
        _frameSteps = new Dictionary<string, StageData>(StringComparer.Ordinal);
        _sections = new Dictionary<string, StageData>(StringComparer.Ordinal);
        // 先备好容器再置 _enabled：Begin 看到 true 时报告容器一定已经就绪。
        _enabled = true;
        Log.Info("设置窗性能计时已启用（仅 --perf-settings 模式）");
    }

    /// <summary>关闭计时并释放采样容器（探针收尾调用）。</summary>
    internal static void Disable()
    {
        if (!_enabled) return;
        _enabled = false;
        _gate = null;
        _frames = null;
        _frameSteps = null;
        _sections = null;
    }

    /// <summary>
    /// 开始一段计时。返回的时间戳令牌交给 <see cref="End"/>；
    /// 非 perf 模式直接返回 0，不分配、不调用 Stopwatch。
    /// </summary>
    internal static long Begin(string stage)
    {
        if (!_enabled || string.IsNullOrEmpty(stage)) return 0;
        return Stopwatch.GetTimestamp();
    }

    /// <summary>
    /// 结束一段计时并计入统计。令牌为 0（非 perf 模式 / 未开始）时立即返回；
    /// 单段超过阈值才写一条 WARN，正常路径不会产生任何日志。
    /// </summary>
    internal static void End(string stage, long token)
    {
        if (!_enabled || token == 0) return;

        double ms = ElapsedMilliseconds(token);
        object gate = _gate;
        Dictionary<string, StageData> sections = _sections;
        if (gate is null || sections is null || string.IsNullOrEmpty(stage)) return;

        lock (gate)
        {
            if (!sections.TryGetValue(stage, out StageData data))
            {
                data = new StageData();
                sections[stage] = data;
            }
            data.Add(ms);
        }

        // 日志放在锁外：WARN 是异步队列，不能把 IO 放进统计临界区。
        if (ms > WarnThresholdMs)
            Log.Warn($"设置窗性能：{stage} 段耗时 {FormatMilliseconds(ms)}（阈值 {FormatMilliseconds(WarnThresholdMs)}）");
    }

    /// <summary>记录一帧交互耗时（毫秒）。非 perf 模式直接返回，不分配。</summary>
    internal static void AddFrame(string step, double elapsedMs)
    {
        if (!_enabled || string.IsNullOrEmpty(step) || elapsedMs < 0) return;

        object gate = _gate;
        List<double> frames = _frames;
        Dictionary<string, StageData> steps = _frameSteps;
        if (gate is null || frames is null || steps is null) return;

        lock (gate)
        {
            frames.Add(elapsedMs);
            if (!steps.TryGetValue(step, out StageData data))
            {
                data = new StageData();
                steps[step] = data;
            }
            data.Add(elapsedMs);
        }
    }

    /// <summary>
    /// 生成测量正文（帧统计 + 按步骤 + 分段耗时）。未启用时返回 null，
    /// 探针据此明确失败，而不是写一份空报告冒充成功。
    /// </summary>
    internal static string Report()
    {
        if (!_enabled) return null;

        object gate = _gate;
        List<double> frames = _frames;
        Dictionary<string, StageData> frameSteps = _frameSteps;
        Dictionary<string, StageData> sections = _sections;
        if (gate is null || frames is null || frameSteps is null || sections is null) return null;

        double[] frameSamples;
        Dictionary<string, double[]> stepSamples;
        Dictionary<string, double[]> sectionSamples;
        lock (gate)
        {
            frameSamples = frames.ToArray();
            stepSamples = Snapshot(frameSteps);
            sectionSamples = Snapshot(sections);
        }

        // 固定顺序保证同一台机器复跑时报告可逐行对比；未知步骤 / 段按序数排在后面。
        string[] frameOrder =
        {
            FrameSteps.PageSwitch, FrameSteps.Scroll, FrameSteps.Sections,
            FrameSteps.Theme, FrameSteps.Slider
        };
        string[] stageOrder =
        {
            Stages.Construct, Stages.Appearance, Stages.Groups, Stages.LoadUi, Stages.Devices,
            Stages.Editors, Stages.Preview, Stages.Layout, Stages.Show, Stages.PageSwitch, Stages.Scroll
        };

        var sb = new StringBuilder();
        sb.Append("帧统计: ").Append(FormatSummary("全部", Summarize(frameSamples))).AppendLine();
        sb.AppendLine("按步骤:");
        AppendFrameSteps(sb, stepSamples, frameOrder);
        sb.AppendLine("分段耗时（Stopwatch，嵌套段互不覆盖）:");
        AppendSections(sb, sectionSamples, stageOrder);
        AppendMissingStages(sb, sectionSamples, stageOrder);
        return sb.ToString();
    }

    /// <summary>
    /// 纯逻辑：把一组耗时算成 n / 总 / p50 / p95 / 最大 / &gt;20ms 次数。
    /// 百分位用 nearest-rank（ceil(p·n)），空样本返回全 0；排序只影响结果，不改调用方数组。
    /// </summary>
    internal static DurationStats Summarize(IReadOnlyList<double> samples)
    {
        if (samples is null || samples.Count == 0) return default;

        var sorted = new double[samples.Count];
        double total = 0;
        int over = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            double value = samples[i];
            sorted[i] = value;
            total += value;
            if (value > WarnThresholdMs) over++;
        }
        Array.Sort(sorted);

        return new DurationStats(
            sorted.Length,
            total,
            Percentile(sorted, 50),
            Percentile(sorted, 95),
            sorted[sorted.Length - 1],
            over);
    }

    /// <summary>纯逻辑：毫秒格式化，固定 InvariantCulture，报告与自检断言共用。</summary>
    internal static string FormatMilliseconds(double ms) =>
        ms.ToString("0.0", CultureInfo.InvariantCulture) + "ms";

    /// <summary>纯逻辑：帧 / 步骤的一行统计（n / p50 / p95 / 最大 / &gt;20ms）。</summary>
    internal static string FormatSummary(string label, DurationStats stats) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{0}  n={1}  p50={2}  p95={3}  最大={4}  >20ms={5}（{6}%）",
            label ?? "",
            stats.Count,
            FormatMilliseconds(stats.P50),
            FormatMilliseconds(stats.P95),
            FormatMilliseconds(stats.Max),
            stats.Over20,
            PercentText(stats.Over20, stats.Count));

    /// <summary>纯逻辑：分段耗时的一行统计（n / 总 / 平均 / p50 / p95 / 最大 / &gt;20ms）。</summary>
    internal static string FormatSection(string label, DurationStats stats)
    {
        double average = stats.Count == 0 ? 0 : stats.Total / stats.Count;
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0}  n={1}  总={2}  平均={3}  p50={4}  p95={5}  最大={6}  >20ms={7}",
            label ?? "",
            stats.Count,
            FormatMilliseconds(stats.Total),
            FormatMilliseconds(average),
            FormatMilliseconds(stats.P50),
            FormatMilliseconds(stats.P95),
            FormatMilliseconds(stats.Max),
            stats.Over20);
    }

    /// <summary>开始时间戳到现在的毫秒数；令牌为 0 时返回 0（非 perf 模式的合法输入）。</summary>
    internal static double ElapsedMilliseconds(long token)
    {
        if (token == 0) return 0;
        long delta = Stopwatch.GetTimestamp() - token;
        return delta * 1000.0 / Stopwatch.Frequency;
    }

    static double Percentile(double[] sorted, double percent)
    {
        int rank = (int)Math.Ceiling(percent / 100.0 * sorted.Length);
        if (rank < 1) rank = 1;
        if (rank > sorted.Length) rank = sorted.Length;
        return sorted[rank - 1];
    }

    static string PercentText(int part, int total) =>
        total <= 0 ? "0.0" : (100.0 * part / total).ToString("0.0", CultureInfo.InvariantCulture);

    static void AppendFrameSteps(StringBuilder sb, Dictionary<string, double[]> samples, string[] order)
    {
        foreach (string name in order)
            AppendIfPresent(sb, samples, name);

        foreach (string name in UnknownKeys(samples, order))
            AppendIfPresent(sb, samples, name);
    }

    static void AppendSections(StringBuilder sb, Dictionary<string, double[]> samples, string[] order)
    {
        foreach (string name in order)
        {
            if (samples.TryGetValue(name, out double[] values))
                sb.Append("  ").Append(FormatSection(name, Summarize(values))).AppendLine();
        }

        foreach (string name in UnknownKeys(samples, order))
            sb.Append("  ").Append(FormatSection(name, Summarize(samples[name]))).AppendLine();
    }

    static void AppendIfPresent(StringBuilder sb, Dictionary<string, double[]> samples, string name)
    {
        if (samples.TryGetValue(name, out double[] values))
            sb.Append("  ").Append(FormatSummary(name, Summarize(values))).AppendLine();
    }

    /// <summary>未埋点的段必须写进报告：缺数据是可见的失败，不能静默当成“没有耗时”。</summary>
    static void AppendMissingStages(StringBuilder sb, Dictionary<string, double[]> samples, string[] order)
    {
        var missing = new List<string>();
        foreach (string name in order)
            if (!samples.ContainsKey(name)) missing.Add(name);

        if (missing.Count == 0) return;
        sb.Append("未观测到的段: ").Append(string.Join(" / ", missing))
          .AppendLine("（需在宿主路径用 SettingsPerf.Begin/End 埋点）");
    }

    static List<string> UnknownKeys(Dictionary<string, double[]> samples, string[] known)
    {
        var keys = new List<string>();
        foreach (string key in samples.Keys)
        {
            bool handled = false;
            foreach (string name in known)
            {
                if (string.Equals(name, key, StringComparison.Ordinal))
                {
                    handled = true;
                    break;
                }
            }
            if (!handled) keys.Add(key);
        }
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    static Dictionary<string, double[]> Snapshot(Dictionary<string, StageData> source)
    {
        var result = new Dictionary<string, double[]>(source.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, StageData> pair in source)
            result[pair.Key] = pair.Value.Samples.ToArray();
        return result;
    }

    /// <summary>单个段 / 步骤的原始样本；只在 perf 模式下创建，报告时统一用 Summarize 汇总。</summary>
    sealed class StageData
    {
        internal readonly List<double> Samples = new List<double>();

        internal void Add(double ms) => Samples.Add(ms);
    }
}
