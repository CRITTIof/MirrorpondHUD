using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Contour;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD;

/// <summary>--selftest：在真实环境跑一遍采样 / 键盘钩子 / 热键注册，把结果写进日志。</summary>
internal static class SelfTest
{
    const byte VkF13 = 0x7C;

    /// <summary>C-17：隔离模式只跑不依赖真实桌面 / 全局输入的段，避免读写用户配置。</summary>
    internal static bool Isolated;

    [StructLayout(LayoutKind.Sequential)]
    struct KeybdInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeybdInput Keyboard;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    static extern ushort MapVirtualKey(uint code, uint mapType);

    static void SendKey(ushort vk)
    {
        var down = new Input
        {
            Type = 1,
            Keyboard = new KeybdInput
            {
                VirtualKey = vk,
                ScanCode = MapVirtualKey(vk, 0),
                Flags = 0
            }
        };
        var up = new Input
        {
            Type = 1,
            Keyboard = new KeybdInput
            {
                VirtualKey = vk,
                ScanCode = MapVirtualKey(vk, 0),
                Flags = 2
            }
        };
        SendInput(2, new[] { down, up }, Marshal.SizeOf(typeof(Input)));
    }

    public static int Run()
    {
        var sb = new StringBuilder();
        int failures = 0;

        Settings settings = ConfigStore.Load();

        Fix(sb, "配置", ConfigStore.Path);

        MetricsSnapshot last = null;
        try
        {
            var engine = new MetricEngine(settings);
            engine.Updated += snapshot => last = snapshot;
            bool started = engine.Start();

            // nvidia-smi 冷启动偶尔要好几秒，这里最多等 15 秒
            DateTime deadline = DateTime.UtcNow.AddSeconds(15);
            while (last is null && DateTime.UtcNow < deadline) Thread.Sleep(100);

            engine.Dispose();

            if (!started || last is null)
            {
                failures++;
                Fix(sb, "采样", "失败");
            }
            else
            {
                Fix(sb, "CPU", $"{F(last.CpuPercent)}%");
                Fix(sb, "GPU", $"{(last.GpuAvailable ? F(last.GpuPercent) : "不可用")}%");
                Fix(sb, "内存", $"{F(last.MemUsedGb)}/{F(last.MemTotalGb)} GB ({F(last.MemPercent)}%)");
                Fix(sb, "磁盘", $"{F(last.DiskPercent)}%  读 {Variables.FormatRate(last.DiskReadBps)}  写 {Variables.FormatRate(last.DiskWriteBps)}");
                Fix(sb, "网络", $"↓{Variables.FormatRate(last.NetDownBps)} ↑{Variables.FormatRate(last.NetUpBps)}  ({last.NetAdapter})");

                var drives = new StringBuilder();
                foreach (DriveSample d in last.Drives)
                    drives.Append(d.Name).Append(' ').Append(F(d.FreeGb)).Append('/').Append(F(d.TotalGb)).Append("GB  ");
                Fix(sb, "分区", drives.Length == 0 ? "无" : drives.ToString().Trim());

                NvidiaSample nv = last.Nvidia;
                Fix(sb, "NVIDIA", nv.Available
                    ? $"{nv.Name}  温度 {F(nv.TempC)}℃  显存 {F(nv.VramUsedMb)}/{F(nv.VramTotalMb)}MB  功耗 {F(nv.PowerW)}W"
                    : "不可用");
            }
        }
        catch (Exception ex)
        {
            failures++;
            Log.Error("自检采样异常", ex);
        }

        if (!Isolated)
        {
            try
            {
                var history = new KeyHistory();
                history.Configure(14, 3);

                var hook = new KeyboardHook(history) { AllowInjected = true };
                bool ok = hook.Start();

                if (ok)
                {
                    Thread.Sleep(250);
                    SendKey(VkF13);
                    Thread.Sleep(600);
                }

                bool captured = history.Total > 0;
                hook.Dispose();

                if (!ok) failures++;

                Fix(sb, "键盘钩子", !ok
                    ? "安装失败"
                    : captured
                        ? $"正常（回环捕获到 {history.Render()}）"
                        : "已安装；本环境未放行模拟按键，请用真实按键确认");
            }
            catch (Exception ex)
            {
                failures++;
                Log.Error("自检键盘钩子异常", ex);
            }
        }

        if (!Isolated)
        {
            try
            {
                using (var hotkeys = new HotkeyManager())
                {
                    bool a = RegisterIfSet(hotkeys, HotkeyManager.ActionToggleOverlay, settings.Hotkeys.ToggleOverlay);
                    bool b = RegisterIfSet(hotkeys, HotkeyManager.ActionOpenSettings, settings.Hotkeys.OpenSettings);
                    bool c = RegisterIfSet(hotkeys, HotkeyManager.ActionToggleLock, settings.Hotkeys.ToggleLock);
                    string commandHotkey = CommandHotkey(settings);
                    bool d = RegisterIfSet(hotkeys, HotkeyManager.CardAction("selftest-command"), commandHotkey);

                    // C-15：热键注册失败过去只体现在文案里，退出码仍是 0；这里按失败个数计入。
                    if (!a) failures++;
                    if (!b) failures++;
                    if (!c) failures++;
                    if (!d) failures++;

                    Fix(sb, "热键",
                        $"{Show(settings.Hotkeys.ToggleOverlay, a)}  {Show(commandHotkey, d)}  {Show(settings.Hotkeys.OpenSettings, b)}  {Show(settings.Hotkeys.ToggleLock, c)}");
                }
            }
            catch (Exception ex)
            {
                failures++;
                Log.Error("自检热键异常", ex);
            }
        }

        try
        {
            string[] adapters = MetricEngine.GetNetworkAdapters();
            Fix(sb, "网卡", adapters.Length == 0 ? "无" : string.Join(" | ", adapters));
            Fix(sb, "GPU 数量", MetricEngine.GetGpuCount().ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            // C-15：设备枚举段失败过去只记日志、不进失败数，退出码 0 会掩盖真实故障。
            failures++;
            Log.Error("自检设备枚举异常", ex);
        }

        RunUnitChecks(sb, ref failures);

        sb.AppendLine();
        sb.AppendLine($"失败项: {failures}");
        Log.Info("=== 自检结果 ===\n" + sb);

        return failures;
    }

    /// <summary>不依赖系统的纯逻辑回归检查：只按顺序调度各领域自检，断言与文案都在下面的方法里。</summary>
    static void RunUnitChecks(StringBuilder sb, ref int failures)
    {
        var results = new UnitCheckResults();

        results.TemplateOk = RunTemplateChecks(out results.UnknownOk);
        results.CollapseOk = RunKeyCollapseChecks(out results.ThresholdOk);
        results.KeyNameOk = RunKeyNameChecks(out results.KeyLimitOk, out results.KeyOverflowOk);
        results.StateStoreOk = RunCardStateStoreChecks();
        results.GlassPolicyOk = RunGlassPolicyChecks();
        results.GlassLensOk = RunGlassLensChecks();
        results.ThemeOk = RunThemeTokenChecks();
        results.TextLayoutOk = RunTextLayoutChecks();
        results.ThemeFileOk = RunThemeFileChecks();
        results.ThemeRejectOk = RunThemeRejectChecks();
        results.ThemeCatalogOk = RunThemeCatalogChecks();
        results.CloneGuardOk = RunCloneGuardChecks();
        results.CardLayoutOk = RunCardLayoutChecks();
        results.SingleInteractiveOk = RunSingleInteractiveChecks();
        results.WidgetsOk = RunSharedWidgetChecks();
        results.Widgets2Ok = RunInteractiveWidgetChecks();
        results.FormControlsOk = RunFormControlsChecks();
        results.DataControlsOk = RunDataControlsChecks();
        results.ChartControlsOk = RunChartControlsChecks();
        results.OverlayControlsOk = RunOverlayControlsChecks();
        results.IconFontOk = RunIconFontChecks();
        results.ContextHostOk = RunContextHostChecks();
        results.ShellOk = RunShellChecks();
        results.ConfigOk = RunConfigChecks(out results.ConfigRepairOk);
        results.CardOk = RunCardRegistryChecks();
        results.PluginSelfTestOk = RunPluginSelfTestChecks(sb);
        results.SecretOk = RunSecretStoreChecks();
        results.RenderOk = RunRenderContextChecks();
        results.SettingsProbeOk = RunSettingsProbeChecks();
        results.SettingsExperienceOk = SettingsWindow.ProbeExperience();
        results.DialogAppearanceOk = RunDialogAppearanceChecks();
        results.FreeLayoutOk = RunFreeLayoutChecks();

        // C-15：过去 24+ 个领域结果被压成 0/1，任何一个失败都只让退出码 +1；
        // 现在按领域累加，退出码等于失败领域数，并逐条输出 FAIL 行。
        int unitFailures = results.Failures();
        if (unitFailures > 0)
        {
            results.AppendFailureLines(sb);
            failures += unitFailures;
        }

        ReportUnitChecks(sb, results);
    }

    /// <summary>2.45.3：把动态掩码打印成 '0/1' 串，断言读起来就是模板结构（1 = 动态值）。</summary>
    static string DynamicMaskText(bool[] mask)
    {
        var sb = new StringBuilder(mask.Length);
        for (int i = 0; i < mask.Length; i++) sb.Append(mask[i] ? '1' : '0');
        return sb.ToString();
    }

    /// <summary>模板渲染：占位符格式化、双花括号转义与未知占位符收集。</summary>
    static bool RunTemplateChecks(out bool unknownOk)
    {
        bool templateOk = false;
        unknownOk = false;
        try
        {
            var vars = new Dictionary<string, object> { { "cpu", 23.44 }, { "n", 5 } };
            string text = TemplateEngine.Render("CPU {cpu:0.0}% {{ok}} {n,3} {nope}", vars, out var unknown);

            templateOk = text == "CPU 23.4% {ok}   5 {nope}";
            unknownOk = unknown.Count == 1 && unknown[0] == "nope";

            // C-4：对齐参数来自用户模板，极值必须被夹取，不能抛 OverflowException 或申请 GB 级内存。
            string minAlign = TemplateEngine.Render("{n,-2147483648}", vars);
            string maxAlign = TemplateEngine.Render("{n,2147483647}", vars);
            bool alignOk = minAlign.Length == 1024 && maxAlign.Length == 1024;

            // 2.45.3：粒子只该作用于 {占位符} 输出的动态值，模板字面量必须能被认出来。
            // "CPU 23.4% RAM 39.5%"：只有两个数字区间动态，"CPU "、"% RAM "、末尾 "%" 都是字面量。
            bool maskOk = TemplateEngine.TryBuildDynamicMask(
                              "CPU {cpu:0.0}% RAM {mem:0.0}%", "CPU 23.4% RAM 39.5%", out bool[] cpuMask)
                       && DynamicMaskText(cpuMask) == "0000111100000011110"
                       // 纯字面量模板：定位成功但没有任何动态字符（不是"失败掩码"）。
                       && TemplateEngine.TryBuildDynamicMask("CPU 23.4%", "CPU 23.4%", out bool[] literalMask)
                       && DynamicMaskText(literalMask) == "000000000"
                       // {{ok}} 是转义出来的字面花括号，不在占位符里，必须算静态。
                       && TemplateEngine.TryBuildDynamicMask("{{ok}} {cpu:0.0}", "{ok} 23.4", out bool[] escapeMask)
                       && DynamicMaskText(escapeMask) == "000001111"
                       // 对齐补齐属于占位符输出（动态），两个占位符之间的 '-' 仍是字面量。
                       && TemplateEngine.TryBuildDynamicMask("{n,4}-{n}", "   5-5", out bool[] alignMask)
                       && DynamicMaskText(alignMask) == "111101"
                       // 模板与渲染不同源时必须失败（绝不返回一个错位掩码）：
                       // 字面量对不上 / 尾部多出字符 / 模板为空。
                       && !TemplateEngine.TryBuildDynamicMask("A{x}B", "A1C", out _)
                       && !TemplateEngine.TryBuildDynamicMask("A{x}B", "A1B2", out _)
                       && !TemplateEngine.TryBuildDynamicMask("P{x}", "1", out _)
                       && !TemplateEngine.TryBuildDynamicMask(null, "A", out _);

            templateOk = templateOk && alignOk && maskOk;
        }
        catch (Exception ex)
        {
            Log.Error("模板自检异常", ex);
        }
        return templateOk;
    }

    /// <summary>按键历史：连续按键折叠，以及超过阈值时展开。</summary>
    static bool RunKeyCollapseChecks(out bool thresholdOk)
    {
        bool collapseOk = false;
        thresholdOk = false;
        try
        {
            var longRun = new KeyHistory();
            longRun.Configure(14, 3);
            for (int i = 0; i < 6; i++) longRun.Push("A");
            collapseOk = longRun.Render() == "A×6";

            var shortRun = new KeyHistory();
            shortRun.Configure(14, 3);
            shortRun.Push("A");
            shortRun.Push("A");
            shortRun.Push("A");
            thresholdOk = shortRun.Render() == "A A A";
        }
        catch (Exception ex)
        {
            Log.Error("按键折叠自检异常", ex);
        }
        return collapseOk;
    }

    /// <summary>按键名映射与最大字符数：超长时丢弃最旧的按键。</summary>
    static bool RunKeyNameChecks(out bool keyLimitOk, out bool keyOverflowOk)
    {
        bool keyNameOk = false;
        keyLimitOk = false;
        keyOverflowOk = false;
        try
        {
            keyNameOk = KeyNames.Of(0x08) == "Back"
                     && KeyNames.Of(0x14) == "Cap"
                     && KeyNames.Of(0x2D) == "ins";

            // 默认 18 字符：3 个 Space 共 17 字符（含分隔符），放得下
            var capped = new KeyHistory();
            capped.Configure(14, 3, 18);
            for (int i = 0; i < 3; i++) capped.Push("Space");
            keyLimitOk = capped.Render() == "Space Space Space";

            // 上限 15 字符时第 3 个 Space 就会超长（17 > 15），丢弃最旧的一个
            var tight = new KeyHistory();
            tight.Configure(14, 3, 15);
            for (int i = 0; i < 3; i++) tight.Push("Space");
            keyOverflowOk = tight.Render() == "Space Space";
        }
        catch (Exception ex)
        {
            Log.Error("按键长度自检异常", ex);
        }
        return keyNameOk;
    }

    /// <summary>每卡状态存储（P1-12）：原子写、回读一致、拒绝路径穿越、不留 .tmp。</summary>
    static bool RunCardStateStoreChecks()
    {
        bool stateStoreOk = false;
        string dir = null;
        try
        {
            // 每卡状态存储（P1-12）：原子写、回读一致、拒绝路径穿越、不留 .tmp
            string id = $"selftest-{Guid.NewGuid():N}";
            dir = CardStateStore.DirectoryFor(id);

            bool wrote = CardStateStore.Write(id, "state.json", "{\"n\":1}");
            bool read = CardStateStore.Read(id, "state.json") == "{\"n\":1}";
            bool noTmp = dir is not null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "state.json.tmp"));

            bool rejected = CardStateStore.Write(id, "..\\escape.txt", "x") == false
                         && CardStateStore.Write(id, "../escape.txt", "x") == false
                         && CardStateStore.Read(id, "..\\escape.txt") is null
                         && CardStateStore.Write("..\\bad", "a.json", "x") == false;

            bool deleted = CardStateStore.Delete(id, "state.json");
            bool gone = CardStateStore.Read(id, "state.json") is null;

            stateStoreOk = wrote && read && noTmp && rejected && deleted && gone
                        && !string.IsNullOrEmpty(dir);
        }
        catch (Exception ex)
        {
            Log.Error("卡片状态存储自检异常", ex);
        }
        finally
        {
            // C-16：自检不能在用户 cards/ 目录下留空目录。
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch (Exception ex) { Log.Debug($"自检清理状态目录失败: {ex.Message}"); }
        }
        return stateStoreOk;
    }

    /// <summary>毛玻璃实现选择（P2-1）：设置与两块底板可用性 → 实现的纯决策表。</summary>
    static bool RunGlassPolicyChecks()
    {
        bool glassPolicyOk = false;
        try
        {
            // P2-1：毛玻璃实现选择是纯决策——设置 + 两块底板可用性 → 实现，窗口只按结果接线。
            // 2.24.0 起桌面模式名为 DesktopFeed（旧 Dwm 由 Schema 7 迁移归一）。
            glassPolicyOk =
                GlassPolicy.Resolve(false, "DesktopFeed", true, true) == GlassBackdropKind.None
             && GlassPolicy.Resolve(true, "DesktopFeed", true, true) == GlassBackdropKind.DesktopAcrylic
             && GlassPolicy.Resolve(true, "DesktopFeed", true, false) == GlassBackdropKind.SystemAcrylic
             && GlassPolicy.Resolve(true, "DesktopFeed", false, false) == GlassBackdropKind.CompatCapture
             && GlassPolicy.Resolve(true, "System", true, true) == GlassBackdropKind.SystemAcrylic
             && GlassPolicy.Resolve(true, "System", false, true) == GlassBackdropKind.CompatCapture
             && GlassPolicy.Resolve(true, "Compat", true, true) == GlassBackdropKind.CompatCapture;
        }
        catch (Exception ex)
        {
            Log.Error("毛玻璃策略自检异常", ex);
        }
        return glassPolicyOk;
    }

    /// <summary>
    /// G1 边缘折射（C8）：设置归一化、取样外扩推导，以及一次真实 CPU 渲染——
    /// 均匀底色下中心必须原样通过，边缘必须出现高光/位移差异，输出 alpha 必须不透明。
    /// </summary>
    static bool RunGlassLensChecks()
    {
        bool lensOk = false;
        try
        {
            bool normalize =
                Settings.NormalizeGlassLens("") == "Off"
             && Settings.NormalizeGlassLens("off") == "Off"
             && Settings.NormalizeGlassLens("CPU") == "Cpu"
             && Settings.NormalizeGlassLens("gpu") == "Gpu"
             && Settings.NormalizeGlassLens("硬") == "Gpu"
             && Settings.NormalizeGlassLens("未知") == "Off";

            bool margin = GlassLens.MarginPx(0, 1.0) == 8
                       && GlassLens.MarginPx(18, 1.0) == 24
                       && GlassLens.MarginPx(18, 1.5) == 26;

            // 卡片 100x70、外扩 10px → 取样区 120x90，半分辨率模糊图 60x45。
            const int cardW = 100;
            const int cardH = 70;
            const int marginPx = 10;
            const int blurredW = 60;
            const int blurredH = 45;
            var blurred = new byte[blurredW * blurredH * 4];
            for (int i = 0; i < blurred.Length; i += 4)
            {
                blurred[i] = 20;      // B
                blurred[i + 1] = 40;  // G
                blurred[i + 2] = 60;  // R
                blurred[i + 3] = 255;
            }

            var lens = new GlassLens();
            lens.SetDpiScale(1.0);
            var output = new byte[cardW * cardH * 4];
            bool processed = lens.Process(blurred, blurredW, blurredH, output, cardW, cardH,
                                          marginPx, 0.5, 0.5, 14.0);

            int center = ((cardH / 2) * cardW + cardW / 2) * 4;
            bool centerIntact = output[center] == 20 && output[center + 1] == 40 && output[center + 2] == 60;
            bool centerOpaque = output[center + 3] == 255;

            // 顶边中点落在边缘带里：必须被镜面高光 / rim 改写，不能还是均匀底色。
            // （四角外侧属于圆角裁剪区，本来就不会显示，不作为断言点。）
            int edge = (cardW / 2) * 4;
            bool edgeDiffers = output[edge] != 20 || output[edge + 1] != 40 || output[edge + 2] != 60;
            bool edgeOpaque = output[edge + 3] == 255;

            // 同一实例换个尺寸再跑：LUT 与缓冲区必须按新尺寸重建而不是沿用旧缓存。
            var largerBlur = new byte[110 * 80 * 4];
            Array.Copy(blurred, largerBlur, blurred.Length);
            var largerOut = new byte[200 * 140 * 4];
            bool resized = lens.Process(largerBlur, 110, 80, largerOut, 200, 140,
                                        marginPx, 0.5, 0.5, 14.0)
                        && lens.LastError.Length == 0;

            // GPU 后端在无独显 / 驱动过旧的机器上不可用，这不算自检失败；但一旦建起来，
            // 输出必须和 CPU 一样保持中心像素、并且真的改写顶边——错了说明着色器或读回有问题。
            bool gpuOk = true;
            try
            {
                if (GlassLensGpu.TryCreate(out GlassLensGpu gpu, out string gpuWhy))
                {
                    using (gpu)
                    {
                        var gpuOut = new byte[cardW * cardH * 4];
                        bool gpuProcessed = gpu.Process(blurred, blurredW, blurredH, gpuOut,
                            cardW, cardH, marginPx, 0.5, 0.5, 14.0,
                            GlassLens.StrengthPx(1.0), GlassLens.BandPx(1.0), out string processError);
                        bool gpuCenter = gpuProcessed
                            && gpuOut[center] == 20 && gpuOut[center + 1] == 40 && gpuOut[center + 2] == 60
                            && gpuOut[center + 3] == 255;
                        bool gpuEdge = gpuProcessed
                            && (gpuOut[edge] != 20 || gpuOut[edge + 1] != 40 || gpuOut[edge + 2] != 60);

                        // 均匀色测不出采样/色散的错误，再拿一张斜向渐变逐像素和 CPU 对比。
                        var pattern = new byte[blurredW * blurredH * 4];
                        for (int y = 0; y < blurredH; y++)
                        {
                            for (int x = 0; x < blurredW; x++)
                            {
                                int i = (y * blurredW + x) * 4;
                                pattern[i] = (byte)((x * 5 + y * 3) & 0xFF);
                                pattern[i + 1] = (byte)((x * 2 + y * 7 + 40) & 0xFF);
                                pattern[i + 2] = (byte)((x * 9 + y * 4 + 80) & 0xFF);
                                pattern[i + 3] = 255;
                            }
                        }
                        var cpuPatternOut = new byte[cardW * cardH * 4];
                        bool cpuPattern = lens.Process(pattern, blurredW, blurredH, cpuPatternOut,
                            cardW, cardH, marginPx, 0.5, 0.5, 14.0);
                        var gpuPatternOut = new byte[cardW * cardH * 4];
                        bool gpuPattern = gpu.Process(pattern, blurredW, blurredH, gpuPatternOut,
                            cardW, cardH, marginPx, 0.5, 0.5, 14.0,
                            GlassLens.StrengthPx(1.0), GlassLens.BandPx(1.0), out string patternError);

                        long totalDiff = 0;
                        int maxDiff = 0, diffPixels = 0;
                        if (cpuPattern && gpuPattern)
                        {
                            // 圆角外的像素不会显示（Border 会裁掉），CPU 的 LUT 也不处理它们，
                            // 只比较卡片形状内部，避免把「裁掉的角落」算成实现差异。
                            const int corner = 16;
                            for (int y = 0; y < cardH; y++)
                            {
                                for (int x = 0; x < cardW; x++)
                                {
                                    bool inCorner = (x < corner && y < corner)
                                                 || (x >= cardW - corner && y < corner)
                                                 || (x < corner && y >= cardH - corner)
                                                 || (x >= cardW - corner && y >= cardH - corner);
                                    if (inCorner) continue;
                                    int i = (y * cardW + x) * 4;
                                    int d = Math.Abs(cpuPatternOut[i] - gpuPatternOut[i])
                                          + Math.Abs(cpuPatternOut[i + 1] - gpuPatternOut[i + 1])
                                          + Math.Abs(cpuPatternOut[i + 2] - gpuPatternOut[i + 2]);
                                    totalDiff += d;
                                    if (d > maxDiff) maxDiff = d;
                                    if (d > 12) diffPixels++;
                                }
                            }
                        }
                        int sampled = Math.Max(1, (cardW - 2 * 16) * (cardH - 2 * 16));
                        double meanDiff = sampled > 0 ? (double)totalDiff / sampled : 0;
                        bool gpuMatchesCpu = cpuPattern && gpuPattern && meanDiff <= 2.0 && diffPixels == 0;
                        gpuOk = gpuCenter && gpuEdge && gpuMatchesCpu;
                        if (!gpuOk)
                        {
                            Log.Error($"G1 GPU 自检失败：处理={gpuProcessed} 中心={gpuCenter} 边缘={gpuEdge} " +
                                      $"对比={gpuMatchesCpu}(mean={meanDiff:F2} max={maxDiff} 偏差>12 像素={diffPixels}/{sampled}) " +
                                      $"错误={processError}{patternError}");
                        }
                        else
                        {
                            Log.Info($"G1 GPU 边缘折射自检通过（D3D11 compute，与 CPU 平均差 {meanDiff:F2}，最大 {maxDiff}）");
                        }

                        // 只做参考不设门槛：GPU 每帧有同步读回，小卡片不一定比 CPU 快。
                        try
                        {
                            const int benchW = 1280;
                            const int benchH = 480;
                            const int benchMargin = 26;
                            int benchSw = benchW / 2;   // 与 GlassFeed.Downscale 一致
                            int benchSh = benchH / 2;
                            var benchSource = new byte[benchSw * benchSh * 4];
                            for (int i = 0; i < benchSource.Length; i += 4)
                            {
                                benchSource[i] = (byte)((i / 4) & 0xFF);
                                benchSource[i + 1] = (byte)(((i / 4) * 3) & 0xFF);
                                benchSource[i + 2] = (byte)(((i / 4) * 7) & 0xFF);
                                benchSource[i + 3] = 255;
                            }
                            var benchCpu = new byte[benchW * benchH * 4];
                            var benchGpu = new byte[benchW * benchH * 4];
                            var benchLens = new GlassLens();
                            benchLens.SetDpiScale(1.5);
                            for (int i = 0; i < 3; i++)
                            {
                                benchLens.Process(benchSource, benchSw, benchSh, benchCpu, benchW, benchH,
                                    benchMargin, 0.5, 0.5, 33.0);
                                gpu.Process(benchSource, benchSw, benchSh, benchGpu, benchW, benchH,
                                    benchMargin, 0.5, 0.5, 33.0, GlassLens.StrengthPx(1.5),
                                    GlassLens.BandPx(1.5), out _);
                            }
                            var watch = Stopwatch.StartNew();
                            for (int i = 0; i < 20; i++)
                            {
                                benchLens.Process(benchSource, benchSw, benchSh, benchCpu, benchW, benchH,
                                    benchMargin, 0.5, 0.5, 33.0);
                            }
                            watch.Stop();
                            double cpuMs = watch.Elapsed.TotalMilliseconds / 20.0;
                            watch.Restart();
                            bool benchGpuOk = true;
                            for (int i = 0; i < 20; i++)
                            {
                                benchGpuOk &= gpu.Process(benchSource, benchSw, benchSh, benchGpu, benchW, benchH,
                                    benchMargin, 0.5, 0.5, 33.0, GlassLens.StrengthPx(1.5),
                                    GlassLens.BandPx(1.5), out _);
                            }
                            watch.Stop();
                            double gpuMs = watch.Elapsed.TotalMilliseconds / 20.0;
                            if (benchGpuOk)
                            {
                                Log.Info($"G1 性能参考（{benchW}x{benchH}，20 次均值）：CPU {cpuMs:F2} ms，GPU {gpuMs:F2} ms（含同步读回）");
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Warn($"G1 性能参考测量失败：{ex.Message}");
                        }
                    }
                }
                else
                {
                    Log.Info($"G1 GPU 后端不可用，仅验证 CPU 路径：{gpuWhy}");
                }
            }
            catch (Exception ex)
            {
                gpuOk = false;
                Log.Error("G1 GPU 自检异常", ex);
            }

            lensOk = normalize && margin && processed && centerIntact && centerOpaque
                  && edgeDiffers && edgeOpaque && resized && gpuOk;
            if (!lensOk)
            {
                Log.Error($"G1 边缘折射自检失败：归一化={normalize} 外扩={margin} 处理={processed} " +
                          $"中心={centerIntact}/{centerOpaque} 边缘={edgeDiffers}/{edgeOpaque} 重设尺寸={resized} " +
                          $"GPU={gpuOk} 错误={lens.LastError}");
            }
        }
        catch (Exception ex)
        {
            Log.Error("G1 边缘折射自检异常", ex);
        }
        return lensOk;
    }

    /// <summary>外观令牌与颜色校验（P1）：默认派生值、严格 7 位前景、非法值回落。</summary>
    static bool RunThemeTokenChecks()
    {
        bool themeOk = false;
        try
        {
            // 外观令牌（P1）：默认派生值必须等于旧 alpha 常量，非法值要被归一化掉。
            // 2.52：默认 = 现代包（暗色白强调 + iOS 红），不再是旧蓝金。
            ThemeTokens defaults = ThemeResolver.Resolve(new StyleSettings());
            bool defaultOk = defaults.Accent == System.Windows.Media.Color.FromRgb(0xF5, 0xF5, 0xF7)
                          && defaults.Danger == System.Windows.Media.Color.FromRgb(0xFF, 0x45, 0x3A);

            // 派生路径单独测：显式清空软色 + 白前景，才能测到「按前景派生」而不是读到写死令牌。
            System.Windows.Media.Color fg = System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF);
            StyleSettings derivedStyle = new()
            {
                Foreground = "#FFFFFF",
                Muted = "",
                Border = "",
                Panel = "",
                Scrollbar = "",
                ScrollbarHot = "",
                Success = "",
                Warning = ""
            };
            ThemeTokens derived = ThemeResolver.Resolve(derivedStyle);
            bool mutedOk = derived.Muted.A == (byte)Math.Round(0.45 * 255)
                        && derived.Muted.R == fg.R && derived.Muted.G == fg.G && derived.Muted.B == fg.B;

            // 现代包把滚动条软色显式压到 0.18 / 0.32（旧派生默认是 0.18 / 0.40）。
            bool scrollOk = defaults.Scrollbar.A == (byte)0x2E
                         && defaults.ScrollbarHot.A == (byte)0x52
                         && derived.Scrollbar.A == (byte)Math.Round(0.18 * 255)
                         && derived.ScrollbarHot.A == (byte)Math.Round(0.40 * 255);

            // M3：状态色令牌为空时仍按旧规则派生（Success=Accent，Warning=前景 0.9）；
            // 现代包写死了 #32D74B / #FF9F0A，所以用 derived 测派生、用 defaults 测包值。
            bool statusOk = defaults.Success == System.Windows.Media.Color.FromRgb(0x32, 0xD7, 0x4B)
                         && defaults.Warning == System.Windows.Media.Color.FromRgb(0xFF, 0x9F, 0x0A)
                         && derived.Success == derived.Accent
                         && derived.Warning == ThemeResolver.WithAlpha(fg, 0.9);
            ThemeTokens customStatus = ThemeResolver.Resolve(new StyleSettings
            {
                Success = "#112233",
                Warning = "#445566"
            });
            statusOk = statusOk
                    && customStatus.Success == System.Windows.Media.Color.FromRgb(0x11, 0x22, 0x33)
                    && customStatus.Warning == System.Windows.Media.Color.FromRgb(0x44, 0x55, 0x66);

            // M2：0 圆角必须真的是 0，不能被控件的最小值抬回去。
            bool cornerOk = MirrorpondHUD.Ui.Controls.CardPalette.Corner(0, 6) == 0
                         && MirrorpondHUD.Ui.Controls.CardPalette.Corner(0.005, 4) == 0
                         && MirrorpondHUD.Ui.Controls.CardPalette.Corner(7, 3) == 7
                         && MirrorpondHUD.Ui.Controls.CardPalette.Corner(-1, 4) == 0;

            // 等高线：级数 / 疏密 / 起伏 / 平滑 / 最小闭环都必须被夹到合法范围，
            // ContourLevels 只产出指定条数且单调递增。
            ContourLevels contourLevels = ContourLevels.FromRange(0.2, 0.8, 9);
            bool contourOk = contourLevels.Count == 9
                          && contourLevels.Values[0] > 0.2
                          && contourLevels.Values[8] < 0.8
                          && contourLevels.Values[0] < contourLevels.Values[8];
            var contourStyle = new StyleSettings
            {
                ContourLevels = 999,
                ContourEvening = -1,
                ContourRelief = 99,
                ContourSmooth = 99,
                ContourMinLoopArea = -5,
                DecorationDensity = 5
            };
            new Settings { Style = contourStyle }.Normalize();
            contourOk = contourOk
                     && contourStyle.ContourLevels == 48
                     && contourStyle.ContourEvening == 0
                     && contourStyle.ContourRelief == 4.0
                     && contourStyle.ContourSmooth == 6
                     && contourStyle.ContourMinLoopArea == 0
                     && contourStyle.DecorationDensity == 2
                     // 2.41.0：1.0x = 10 秒一个等高线形变周期，2.0x = 5 秒。
                     && Math.Abs(StyleSettings.ContourPeriodSeconds(1.0) - 10.0) < 1e-9
                     && Math.Abs(StyleSettings.ContourPeriodSeconds(2.0) - 5.0) < 1e-9;

            // 2.45.4：低速率卡顿的根因是"1/256 量化 + 66ms 闸门"叠加——0.2x 跨一格约 195ms，
            // 30fps 调用也只重建约 5 次/秒。策略必须是可断言的纯函数：慢速不量化、30fps；
            // 快速量化 + 15fps；单次生成超预算时退回 15fps（不许把常态 CPU 拉回一核）。
            ContourPhasePolicy slowPhase = ContourDecoration.PolicyFor(0.2, 2.0);
            ContourPhasePolicy midPhase = ContourDecoration.PolicyFor(1.0, 2.0);
            ContourPhasePolicy fastPhase = ContourDecoration.PolicyFor(4.0, 2.0);
            ContourPhasePolicy heavyPhase = ContourDecoration.PolicyFor(0.2, 40.0);
            bool contourPhaseOk = slowPhase.Quantum <= 0.0
                               && Math.Abs(slowPhase.MinIntervalMs - ContourDecoration.SlowIntervalMs) < 1e-9
                               // 0.2x 跨一格约 195ms：量化正是"约 5fps"的来源，必须被关掉。
                               && ContourDecoration.QuantumCrossingMs(0.2) > 150.0
                               && midPhase.Quantum <= 0.0
                               && fastPhase.Quantum > 0.0
                               && fastPhase.MinIntervalMs >= ContourDecoration.FastIntervalMs - 1e-9
                               && ContourDecoration.QuantumCrossingMs(4.0) < 12.0
                               // 成本兜底：生成太贵时回到 15fps，且不量化（量化会再拖慢）。
                               && Math.Abs(heavyPhase.MinIntervalMs - ContourDecoration.FastIntervalMs) < 1e-9
                               && heavyPhase.Quantum <= 0.0
                               // 不变量：一旦量化，跨一格的时间不能慢于出帧间隔。
                               && ContourDecoration.QuantumCrossingMs(1.5) <= ContourDecoration.PolicyFor(1.5, 2.0).MinIntervalMs
                               // 速率单调：速度更快时出帧间隔不会更短。
                               && fastPhase.MinIntervalMs >= slowPhase.MinIntervalMs
                               // 归一化只做 [0, 2π) 折叠，不改相位本身的值。
                               && Math.Abs(ContourDecoration.WrapPhase(-1.0) - (Math.PI * 2.0 - 1.0)) < 1e-9
                               && Math.Abs(ContourDecoration.WrapPhase(Math.PI * 2.0 + 0.25) - 0.25) < 1e-9;
            contourOk = contourOk && contourPhaseOk;

            // M7：四档动效参数是纯数据，Cut 必须零位移、90ms 补位。
            var cutMotion = new Settings();
            cutMotion.Style.MotionProfile = "Cut";
            cutMotion.Style.LoopMotion = true;
            CardMotion.ApplySettings(cutMotion);
            bool motionOk = CardMotion.Profile == "Cut"
                         && CardMotion.LayoutDurationMs == 90
                         && CardMotion.ShowDurationMs == 80
                         && CardMotion.ShowOffset == 0
                         && CardMotion.HideOffset == 0;

            // 2.37.0：整体显隐开关与左右滑入方向；截图模式会压制物理动效，但方向归一化仍要可读。
            var slideSettings = new Settings();
            slideSettings.Behavior.OverallMotion = false;
            slideSettings.Behavior.CardSlide = "RIGHT";
            CardMotion.ApplySettings(slideSettings);
            motionOk = motionOk
                    && Settings.NormalizeCardSlide("左") == "Left"
                    && Settings.NormalizeCardSlide("whatever") == "None"
                    && Settings.NormalizeCardSlide("follow") == "Follow"
                    && Settings.NormalizeCardSlide("跟随对齐") == "Follow"
                    && CardMotion.SlideDirection == "Right";

            // C15 / J3-W1a：设置窗动效有独立开关。判定抽成纯函数，四类否决各自可证：
            // 用户关、减少动效、档位「无」、离屏静音。--selftest 自己也被截图静音，所以
            // 这里不读 CardMotion.Enabled，直接验纯判定的口径。
            bool pageMotionOk = CardMotion.ResolveSettingsPageMotion(true, "Current", false, false)
                             && CardMotion.ResolveSettingsPageMotion(true, "Cut", false, false)
                             && !CardMotion.ResolveSettingsPageMotion(false, "Current", false, false)
                             && !CardMotion.ResolveSettingsPageMotion(true, "Current", true, false)
                             && !CardMotion.ResolveSettingsPageMotion(true, "Off", false, false)
                             && !CardMotion.ResolveSettingsPageMotion(true, "Current", false, true);
            var pageMotionOff = new Settings();
            pageMotionOff.Behavior.SettingsPageMotion = false;
            CardMotion.ApplySettings(pageMotionOff);
            motionOk = motionOk && pageMotionOk && !CardMotion.SettingsPageMotion;
            CardMotion.ApplySettings(new Settings());

            // 2.41.0：主题预览底色非法值回落到默认深蓝，不能把整份设置带坏。
            var previewSettings = new Settings();
            previewSettings.Behavior.SettingsPreviewBg = "not-a-color";
            previewSettings.Normalize();
            bool previewOk = previewSettings.Behavior.SettingsPreviewBg == "#0B1020"
                          && new Settings().Behavior.SettingsPreviewBg == "#0B1020";

            // 2.44.0：粒子按字符差异工作，不再用“文字骨架”过滤；等长逐字比较、增删用前后缀。
            int[] clockDiff = OverlaySurface.ChangedIndices("11:08:21", "11:08:23");
            int[] appendDiff = OverlaySurface.ChangedIndices("KEY", "KEY A");
            bool textEffectOk = Settings.NormalizeTextEffect("particle") == "Particle"
                             && Settings.NormalizeTextEffect("粒子聚字") == "Particle"
                             && Settings.NormalizeTextEffect("whatever") == "None"
                             && clockDiff.Length == 1 && clockDiff[0] == 7
                             && appendDiff.Length > 0;

            var particleStyle = new StyleSettings
            {
                TextParticleSize = 99,
                TextParticleCount = 9999,
                TextParticleSpeed = 0,
                TextParticleNearest = false,
                TextParticleGeometry = true
            };
            new Settings { Style = particleStyle }.Normalize();

            // 2.45.2：不等长文本按行细化差集——多行各自变长时只标各行内的插入段，
            // 不再把中间没变的那一行整段拉进重采样；行数不同（整行增删）则退回整段。
            int[] twoLineDiff = OverlaySurface.ChangedIndices("A1\nB\nC2", "A100\nB\nC200");
            int[] insertDiff = OverlaySurface.ChangedIndices("KEY", "KEY A");
            int[] lineCountDiff = OverlaySurface.ChangedIndices("A\nB", "A\nX\nB");
            bool lineDiffOk = twoLineDiff.Length == 4
                           && twoLineDiff[0] == 2 && twoLineDiff[1] == 3
                           && twoLineDiff[2] == 9 && twoLineDiff[3] == 10
                           && insertDiff.Length == 2 && insertDiff[0] == 3 && insertDiff[1] == 4
                           && lineCountDiff.Length == 2 && lineCountDiff[0] == 2 && lineCountDiff[1] == 3;

            // 2.45.2：采样区域 = 变化元素包围盒并集 + padding，夹到卡片内；接近整卡时必须退回整卡。
            Rect mergedBounds = ParticleTextLayer.MergeBounds(new Rect(10, 10, 5, 5), new Rect(20, 4, 3, 3));
            Rect skipInvalid = ParticleTextLayer.MergeBounds(new Rect(10, 10, 5, 5),
                                                             new Rect(0, 0, double.NaN, 4));
            bool regionOk = Math.Abs(mergedBounds.X - 10) < 1e-9
                         && Math.Abs(mergedBounds.Y - 4) < 1e-9
                         && Math.Abs(mergedBounds.Width - 13) < 1e-9
                         && Math.Abs(mergedBounds.Height - 11) < 1e-9
                         && Math.Abs(skipInvalid.Width - 5) < 1e-9
                         && ParticleTextLayer.TryClipSampleRegion(new Rect(100, 50, 10, 10), 4, 320, 200,
                                                                   out Rect clippedRegion)
                         && Math.Abs(clippedRegion.X - 96) < 1e-9
                         && Math.Abs(clippedRegion.Y - 46) < 1e-9
                         && Math.Abs(clippedRegion.Width - 18) < 1e-9
                         && Math.Abs(clippedRegion.Height - 18) < 1e-9
                         // padding 下限 2 DIP：传 0 也必须多采一圈，不让字形边缘压在位图边界上。
                         && ParticleTextLayer.TryClipSampleRegion(new Rect(10, 10, 5, 5), 0, 320, 200,
                                                                   out Rect minPadRegion)
                         && Math.Abs(minPadRegion.Width - 9) < 1e-9
                         // 接近整卡 / 完全在卡片外 / 无效矩形：必须拒绝收窄，由调用方退回整卡。
                         && !ParticleTextLayer.TryClipSampleRegion(new Rect(0, 0, 320, 200), 2, 320, 200, out _)
                         && !ParticleTextLayer.TryClipSampleRegion(new Rect(500, 500, 10, 10), 2, 320, 200, out _)
                         && !ParticleTextLayer.TryClipSampleRegion(Rect.Empty, 2, 320, 200, out _);

            // 2.45.3：图标 / 键帽码位永远不参赛，与掩码能否用无关（PUA 字形采样就是糊块）。
            string glyphText = $"{Keycaps.First}CPU {Icons.Cpu}23";
            var glyphIndices = new int[glyphText.Length];
            for (int i = 0; i < glyphIndices.Length; i++) glyphIndices[i] = i;
            int[] glyphFiltered = ParticleTextLayer.FilterParticleTargets(glyphText, glyphIndices, null);
            bool glyphOk = glyphFiltered.Length == glyphText.Length - 2;
            for (int i = 0; i < glyphFiltered.Length && glyphOk; i++)
            {
                glyphOk = !ParticleTextLayer.IsParticleGlyph(glyphText[glyphFiltered[i]]);
            }

            // 掩码可用时模板字面量也不参赛；掩码失败（null / 长度不符 / 越界下标）只做字形过滤，不抛异常。
            bool[] staticOnly = new bool[glyphText.Length];   // 全静态 → 一个都不留
            bool maskFilterOk = ParticleTextLayer.FilterParticleTargets(glyphText, glyphIndices, staticOnly).Length == 0
                             && ParticleTextLayer.FilterParticleTargets("CPU 23.4%", new[] { 4, 8 }, null).Length == 2
                             // 长度不符的掩码被忽略（不能按错位下标剔除动态值）
                             && ParticleTextLayer.FilterParticleTargets("CPU", new[] { 0 }, new[] { false, true }).Length == 1
                             // 越界下标被丢掉，不抛异常
                             && ParticleTextLayer.FilterParticleTargets("CPU", new[] { -1, 3, 0 }, null).Length == 1
                             && ParticleTextLayer.FilterParticleTargets("", new[] { 0 }, null).Length == 0
                             && ParticleTextLayer.FilterParticleTargets("CPU", Array.Empty<int>(), null).Length == 0;

            textEffectOk = textEffectOk
                        && lineDiffOk
                        && regionOk
                        && glyphOk
                        && maskFilterOk
                        // 2.43.2：末排目标中心按粒子半径夹取，不能越过图层边缘。
                        && Math.Abs(ParticleTextLayer.ClampCenter(20.5, 20.0, 2.2) - 18.9) < 1e-9
                        && Math.Abs(particleStyle.TextParticleSize - 4.0) < 1e-9
                        && particleStyle.TextParticleCount == 3000
                        && Math.Abs(particleStyle.TextParticleSpeed - 0.2) < 1e-9
                        && !particleStyle.TextParticleNearest
                        && particleStyle.TextParticleGeometry;

            bool alignOk = Settings.NormalizeTextAlign("follow") == "Card"
                        && Settings.NormalizeTextAlign("CENTER") == "Center"
                        && Settings.NormalizeTextAlign("whatever") == "Left";

            bool validateOk = alignOk
                           && !Settings.IsColorToken("#GGGGGG")
                           && !Settings.IsColorToken("123456")
                           && Settings.IsColorToken("")
                           && Settings.IsColorToken("#80FFFFFF")
                           // P1-3：前景 / 背景走严格 #RRGGBB——9 位 Alpha 写法必须拒绝
                           //（透明度只能走 backgroundOpacity），非 7 位一律不认可。
                           && Settings.IsHexColor("#E6EDF3")
                           && !Settings.IsHexColor("#80E6EDF3")
                           && !Settings.IsHexColor("#GGGGGG")
                           && !Settings.IsHexColor("");

            var bad = new Settings
            {
                Style =
                {
                    Accent = "nope",
                    Muted = "#12",
                    Success = "nope",
                    Warning = "#12",
                    Progress = "#12",
                    Decoration = "spiral"
                }
            };
            bad.Normalize();
            // v8 起字段默认 = 现代包基线；现代黑卡强调色是暗色白，非法值回落它而不是旧蓝。
            bool normalizeOk = bad.Style.Accent == "#F5F5F7" && bad.Style.Muted == ""
                            && bad.Style.Success == "" && bad.Style.Warning == ""
                            && bad.Style.Progress == ""
                            && bad.Style.Decoration == "None";

            bool codeOk = ColorCode.TryParse("#80E6EDF3", out var ca, out var cr, out var cg, out var cb)
                       && ca == 0x80 && cr == 0xE6 && cg == 0xED && cb == 0xF3
                       && !ColorCode.TryParse("nope", out ca, out cr, out cg, out cb)
                       && !ColorCode.TryParse("#12345", out ca, out cr, out cg, out cb);

            // 非法颜色必须回落到调用方给的 fallback，而不是静默变成白色。
            // 显式清空 Muted / 传非法 Accent：v8 的默认软色已是现代包写死的 #AARRGGBB 令牌，
            // 不清空就测不到「按前景派生」这条回退路径。
            // 未归一 style 的脏值由 resolver 常量兜底（ThemeTokens.DefaultAccent），
            // 真实启动路径上 Settings.Normalize 已把它写成现代值，这里只验兜底不抛不空。
            ThemeTokens badToken = ThemeResolver.Resolve(new StyleSettings { Foreground = "nope", Muted = "", Accent = "nope" });
            bool fallbackOk = OverlaySurface.ParseColor("nope", fg) == fg
                           && badToken.Muted == ThemeResolver.WithAlpha(fg, 0.45)
                           && badToken.Accent == OverlaySurface.ParseColor(ThemeResolver.DefaultAccent, fg);
            // 默认 StyleSettings 的强调色 / 危险色 = 现代包（暗色白 + Apple 红），主题令牌必须吃这组默认。
            ThemeTokens modernToken = ThemeResolver.Resolve(new StyleSettings());
            bool modernTokenOk = modernToken.Accent == System.Windows.Media.Color.FromRgb(0xF5, 0xF5, 0xF7)
                              && modernToken.Danger == System.Windows.Media.Color.FromRgb(0xFF, 0x45, 0x3A)
                              && modernToken.Muted == System.Windows.Media.Color.FromArgb(0x8C, 0xF5, 0xF5, 0xF7)
                              && modernToken.Border == System.Windows.Media.Color.FromArgb(0x1A, 0xF5, 0xF5, 0xF7);

            // 2.47.0：进度条颜色为空 = 跟随强调色；显式指定时覆盖成功 / 错误状态色。
            ThemeTokens progressDefault = ThemeResolver.Resolve(new StyleSettings());
            ThemeTokens progressExplicit = ThemeResolver.Resolve(new StyleSettings
            {
                Accent = "#123456",
                Progress = "#80ABCDEF"
            });
            bool progressColorOk = !progressDefault.ProgressExplicit
                                && progressDefault.Progress == progressDefault.Accent
                                && progressExplicit.ProgressExplicit
                                && progressExplicit.Progress
                                   == System.Windows.Media.Color.FromArgb(0x80, 0xAB, 0xCD, 0xEF)
                                // 2.47.0：时长读数统一走 CardFormat，超过一小时不能丢小时位。
                                && CardFormat.Clock(65.4) == "01:05"
                                && CardFormat.Clock(3723) == "1:02:03"
                                && CardFormat.Clock(-1) == "00:00";

            // 2.52 W2：默认 = 现代包（M2 投影 + M5 按钮开，其余五项默认关）。
            // M6 铭牌默认关闭是**有意的破坏性变化**：现代包不显示 // 01 / 页头与版本页脚，
            // 所以默认设置下 CardMeta.Header 必须为空；显式打开 Meta 才回到终末地那套铭牌。
            var metaSettings = new Settings();
            var metaCard = new CardSettings { Id = "chat", Kind = "chat", Name = "对话" };
            metaSettings.Cards.Add(metaCard);
            metaSettings.Overlay.Monitor = 2;
            var modernChrome = metaSettings.Style.Endfield;
            bool modernChromeOk = modernChrome.Shadow
                               && !modernChrome.SelectionBar
                               && modernChrome.Buttons
                               && !modernChrome.SegmentProgress
                               && !modernChrome.Meta
                               && !modernChrome.CornerBrackets
                               && !modernChrome.CutCorners
                               && !CardMeta.Enabled(metaSettings, metaCard)
                               && CardMeta.Header(metaSettings, metaCard).Length == 0
                               && CardMeta.Footer(metaSettings, metaCard).Length == 0;

            // 显式打开 Meta：铭牌必须原样回来（证明默认关是配置而非功能被删）。
            metaSettings.Style.Endfield.Meta = true;
            bool metaOk = CardMeta.Enabled(metaSettings, metaCard)
                       && !CardMeta.Enabled(metaSettings, new CardSettings { Kind = "infotext" })
                       && CardMeta.Header(metaSettings, metaCard) == "// 01 / ";

            metaSettings.Style.Endfield.FooterText = "{code}|{name}|{monitor}";
            string customFooter = CardMeta.Footer(metaSettings, metaCard);
            bool footerOk = customFooter == "01|对话|03";

            metaSettings.Style.Endfield.Meta = false;
            bool metaOffOk = !CardMeta.Enabled(metaSettings, metaCard)
                          && CardMeta.Header(metaSettings, metaCard).Length == 0
                          && CardMeta.Footer(metaSettings, metaCard).Length == 0;
            metaSettings.Style.Endfield.Meta = true;

            bool endfieldOk = modernChromeOk && metaOk && footerOk && metaOffOk;

            bool settingsThemeOk = Settings.NormalizeSettingsTheme("light") == "Light"
                               && Settings.NormalizeSettingsTheme("DARK") == "Dark"
                               && Settings.NormalizeSettingsTheme("whatever") == "Dark";
            bool motionAliasOk = Settings.NormalizeMotionProfile("elegant") == "Current"
                              && Settings.NormalizeMotionProfile("standard") == "Industrial"
                              && Settings.NormalizeMotionProfile("brief") == "Cut"
                              && Settings.NormalizeMotionProfile("none") == "Off";

            // 全局进度条 / 圆环形状：四档大小写不敏感，未知值（含 null）一律回落 Auto；
            // Settings.Normalize 也必须归一化手改的 settings.json，不能只在设置页里管。
            bool shapeNormalizeOk = Settings.NormalizeShape("auto") == "Auto"
                                 && Settings.NormalizeShape("SQUARE") == "Square"
                                 && Settings.NormalizeShape(" Round ") == "Round"
                                 && Settings.NormalizeShape("segmented") == "Segmented"
                                 && Settings.NormalizeShape("spiral") == Settings.DefaultShape
                                 && Settings.NormalizeShape(null) == Settings.DefaultShape
                                 // 显式 "Auto" 仍保留「跟随分段进度令牌」语义（v8 只改了未知值回落）。
                                 && Settings.NormalizeShape("AUTO") == "Auto"
                                 && new StyleSettings().ProgressShape == Settings.DefaultShape
                                 && new StyleSettings().RingShape == Settings.DefaultShape;
            var shapeStyle = new StyleSettings { ProgressShape = "Segmented", RingShape = "bogus" };
            new Settings { Style = shapeStyle }.Normalize();
            bool shapeNormalizedOk = shapeStyle.ProgressShape == "Segmented"
                                  && shapeStyle.RingShape == Settings.DefaultShape;
            bool shapeOk = shapeNormalizeOk && shapeNormalizedOk;
            var loopStyle = new StyleSettings
            {
                LoopPulseThickness = 99,
                LoopScanlineThickness = -1
            };
            new Settings { Style = loopStyle }.Normalize();
            bool loopThicknessOk = loopStyle.LoopPulseThickness == 8
                               && loopStyle.LoopScanlineThickness == 1;

            // 2.43.0：富内容文字补丁（描边 / 加粗 / 行高）必须能加也能撤。
            var richStyle = new StyleSettings
            {
                TextOutline = true,
                OutlineThickness = 1.5,
                OutlineColor = "#112233",
                Bold = true,
                LineHeight = 22
            };
            var richProbe = new TextBlock { Text = "富内容" };
            CardTextStyle.ApplyToElement(richProbe, richStyle);
            bool richStyleOk = richProbe.Effect is System.Windows.Media.Effects.DropShadowEffect
                            && richProbe.FontWeight == FontWeights.SemiBold
                            && Math.Abs(richProbe.LineHeight - 22) < 0.01;
            richStyle.TextOutline = false;
            richStyle.Bold = false;
            richStyle.LineHeight = 0;
            CardTextStyle.ApplyToElement(richProbe, richStyle);
            richStyleOk = richStyleOk
                       && richProbe.Effect is null
                       && richProbe.FontWeight == FontWeights.Normal
                       && double.IsNaN(richProbe.LineHeight);

            themeOk = defaultOk && mutedOk && scrollOk && statusOk && cornerOk && contourOk && motionOk
                   && validateOk && normalizeOk && codeOk && fallbackOk && modernTokenOk && progressColorOk && endfieldOk
                   && settingsThemeOk && motionAliasOk && loopThicknessOk && previewOk && textEffectOk
                   && richStyleOk && shapeOk;
        }
        catch (Exception ex)
        {
            Log.Error("外观令牌自检异常", ex);
        }
        return themeOk;
    }

    /// <summary>
    /// 2.45.4：文本卡的测量 / 裁剪同源回归。
    /// 这里不靠截图，直接断言："行数 → 期望高度"、"固定宽度与工作区上限的收紧顺序"、
    /// "隐藏字符清理后必须全部可见"、"换行计数与 Split 同源"。
    /// </summary>
    static bool RunTextLayoutChecks()
    {
        bool textLayoutOk = false;
        try
        {
            var canvas = new TextCanvas
            {
                FontSize = 15,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Text = "CPU 100% RAM 100% GPU 100%"
            };
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double natural = canvas.DesiredSize.Width;

            // 固定宽度：即使文字比它窄 / 宽，测量宽度都必须是用户给的那一档。
            canvas.FixedWidth = 80;
            canvas.ResetStableSize();
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool fixedOk = Math.Abs(canvas.DesiredSize.Width - 80) < 0.1;

            // 工作区上限只能收紧固定宽度，不能反过来放宽。
            canvas.MaxTextWidth = 60;
            canvas.ResetStableSize();
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool capOk = Math.Abs(canvas.DesiredSize.Width - 60) < 0.1;

            // 行数 → 高度：测量文本只有 1 行、显示文本有 3 行时，画布必须按 3 行定高，
            // 否则 OnRender 画出的后两行会被窗口边缘裁掉（本次"少行"的回归点）。
            canvas.FixedWidth = 0;
            canvas.MaxTextWidth = 0;
            canvas.LineHeight = 20;
            canvas.LayoutText = "one";
            canvas.Text = "1\n2\n3";
            canvas.ResetStableSize();
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool heightOk = Math.Abs(canvas.DesiredSize.Height - 60) < 0.01;

            // 隐藏字符：清理后必须全部可见；越界下标不能留在集合里。
            canvas.SetHiddenChars(new[] { 0, 2 });
            bool hiddenOk = canvas.HasHiddenChars;
            canvas.ClearHiddenChars();
            hiddenOk = hiddenOk && !canvas.HasHiddenChars;
            canvas.SetHiddenChars(new[] { -1, 999 });
            hiddenOk = hiddenOk && !canvas.HasHiddenChars;

            // 换行计数与 Split 同源（CRLF / CR / LF / 末尾换行）。
            bool linesOk = TextCanvas.CountLines("") == 1
                        && TextCanvas.CountLines("a") == 1
                        && TextCanvas.CountLines("a\nb") == 2
                        && TextCanvas.CountLines("a\r\nb") == 2
                        && TextCanvas.CountLines("a\rb") == 2
                        && TextCanvas.CountLines("a\n") == 2
                        && TextCanvas.CountLines("\n\n") == 3;

            // 排版缓存失效：字号变了，缓存的 FormattedText 必须按新字号重建（T-21）。
            // 若缓存没失效，宽度会停在 15px 的旧值。用 10 位数字做单行，宽度差足够明显。
            canvas.LayoutText = null;
            canvas.Text = "1234567890";
            canvas.ResetStableSize();
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double smallWidth = canvas.DesiredSize.Width;
            canvas.FontSize = 30;
            canvas.ResetStableSize();
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool cacheOk = canvas.DesiredSize.Width > smallWidth * 1.5;

            // 2.46.3：启动动画收尾会把布局文本设回 null，必须回到「跟随显示内容」。
            // 若被 NormalizeNewlines 变成空串，卡片窗口就按空文本定宽（29 DIP 的细缝），
            // 完整内容被轮廓硬切——信息卡「显示不全」的回归点。
            var surface = new OverlaySurface();
            surface.SetLayoutText("占位布局文本");
            surface.SetLayoutText(null);
            bool layoutTextOk = surface.Canvas.LayoutText is null;
            surface.SetText("CPU 100% RAM 100% GPU 100%", false);
            surface.SetLayoutText("");
            surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool surfaceWidthOk = surface.DesiredSize.Width > 60;

            textLayoutOk = natural > 60 && fixedOk && capOk && heightOk && hiddenOk && linesOk
                        && cacheOk && layoutTextOk && surfaceWidthOk;
        }
        catch (Exception ex)
        {
            Log.Error("文本布局自检异常", ex);
        }
        return textLayoutOk;
    }

    /// <summary>主题文件（P3/P4）：往返一致与仓库示例主题解析；异常收尾与原单 try 块一致。</summary>
    static bool RunThemeFileChecks()
    {
        bool themeFileOk = false;
        try
        {
            bool roundTripOk = CheckThemeRoundTrip();
            bool boundaryOk = CheckThemeBoundaryRoundTrip();
            bool samplesOk = CheckThemeSamples();
            themeFileOk = roundTripOk && boundaryOk && samplesOk;
        }
        catch (Exception ex)
        {
            Log.Error("主题文件自检异常", ex);
        }
        return themeFileOk;
    }

    /// <summary>主题往返：导出 → 解析 → 套用 → 再导出，字段与外观必须一致（含软色数字写法）。</summary>
    static bool CheckThemeRoundTrip()
    {
        // P3：导出 → 解析 → 套用 → 再导出，字段与外观必须一致（含软色的数字写法）。
        var source = new Settings();
        source.Style = new StyleSettings
        {
            FontFamily = "Segoe UI",
            FontSize = 17,
            Bold = true,
            Foreground = "#101820",
            Background = "#FAFAF7",
            BackgroundOpacity = 0.9,
            Padding = 12,
            LineHeight = 4,
            TextAlignment = "Card",
            TextOutline = true,
            OutlineColor = "#FFFFFF",
            OutlineThickness = 1.5,
            IconScale = 1.3,
            Accent = "#4C8DFF",
            Danger = "#E57B6E",
            Success = "#3FA34D",
            Warning = "#D9A400",
            Muted = "#73E6EDF3",
            Border = "#1A101820",
            Panel = "#0B101820",
            Scrollbar = "#2E101820",
            ScrollbarHot = "#66101820",
            // W2-04：进度条颜色必须能进主题文件并原样回来（空串 = 跟随 Accent 是另一条路径）。
            Progress = "#FF3366",
            MonoFont = "Consolas",
            MonoReadouts = true,
            ProgressShape = "Segmented",
            RingShape = "Square",

            Decoration = "Grid",
            DecorationDensity = 0.35,
            ContourLevels = 14,
            ContourEvening = 0.6,
            ContourRelief = 1.2,
            ContourSmooth = 3,
            ContourMinLoopArea = 55,
            ContourSpeed = 1.6,
            MotionProfile = "Industrial",
            TextEffect = "Particle",
            TextParticleSize = 2.6,
            TextParticleCount = 1200,
            TextParticleSpeed = 1.4,
            TextParticleNearest = false,
            TextParticleGeometry = true,
            LoopEffect = "Scanline",
            LoopDurationMs = 3200,
            LoopAmplitude = 0.18
        };
        source.Overlay = new OverlaySettings { CornerRadius = 12, Shadow = false };
        source.Cli = new CliSettings { MaxWidth = 500, MaxHeight = 440, EntryMaxHeight = 150, MaxEntries = 8 };

        string json = ThemeFile.Export(source, "往返测试");

        bool parseOk = ThemeFile.TryParse(json, out var parsed, out var error)
                    && parsed is not null
                    && parsed.Name == "往返测试"
                    && parsed.Schema == ThemeFile.SupportedSchema;

        var applied = new Settings();
        if (parsed is not null) parsed.ApplyTo(applied);
        applied.Normalize();

        bool same = ThemeSettingsEqual(applied, source);

        // 软色写数字 = 按前景派生：0.45 * 255 ≈ 0x73
        const string softJson = "{\"schema\":1,\"appearance\":{\"colors\":{\"foreground\":\"#E6EDF3\",\"muted\":0.45}}}";
        bool softParsed = ThemeFile.TryParse(softJson, out var soft, out error);
        var softApplied = new Settings();
        if (soft is not null) soft.ApplyTo(softApplied);
        bool alphaOk = softParsed && softApplied.Style.Muted == "#73E6EDF3";

        bool stable = ThemeFile.Export(applied, "往返测试") == json;

        return parseOk && same && alphaOk && stable;
    }

    /// <summary>
    /// W2-02：主题校验的区间必须与 <see cref="Settings.Normalize"/> 的钳制区间一致。
    /// 原往返测试只取交集内的值（ContourLevels = 14 等），所以「导出自家外观 → 再导入被自己拒绝」
    /// 这条路径永远绿；这里各字段都取 Normalize 上限，走同一条导出 → 解析 → 套用 → 再导出。
    /// </summary>
    static bool CheckThemeBoundaryRoundTrip()
    {
        var source = new Settings();
        source.Style = new StyleSettings
        {
            Decoration = "Contour",
            DecorationDensity = 2,          // Settings.Normalize: 0–2
            ContourLevels = 48,             // 3–48
            ContourEvening = 1,             // 0–1
            ContourRelief = 4.0,            // 0.2–4.0
            ContourSmooth = 6,              // 0–6
            ContourMinLoopArea = 5000,      // 0–5000
            Progress = "#FF00AA"
        };

        string json = ThemeFile.Export(source, "边界测试");
        bool parsed = ThemeFile.TryParse(json, out var doc, out var error) && doc is not null;
        if (!parsed) Log.Error($"边界值主题往返：导出的主题被自己的校验拒绝: {error}");

        var applied = new Settings();
        if (doc is not null) doc.ApplyTo(applied);
        applied.Normalize();

        bool same = parsed
            && applied.Style.Decoration == source.Style.Decoration
            && Math.Abs(applied.Style.DecorationDensity - source.Style.DecorationDensity) < 1e-9
            && applied.Style.ContourLevels == source.Style.ContourLevels
            && Math.Abs(applied.Style.ContourEvening - source.Style.ContourEvening) < 1e-9
            && Math.Abs(applied.Style.ContourRelief - source.Style.ContourRelief) < 1e-9
            && applied.Style.ContourSmooth == source.Style.ContourSmooth
            && Math.Abs(applied.Style.ContourMinLoopArea - source.Style.ContourMinLoopArea) < 1e-9
            && applied.Style.Progress == source.Style.Progress;

        // 「再导出逐字节一致」由 CheckThemeRoundTrip 覆盖全字段，这里只关心边界值能否被接受并原样回来。
        return same;
    }

    /// <summary>仓库示例主题（docs/themes/*.mptheme）必须都能解析并套用；发布版没有 docs 目录时跳过。</summary>
    static bool CheckThemeSamples()
    {
        // 仓库里的示例主题（docs/themes/*.mptheme）必须都能解析并套用；发布版没有 docs 目录时跳过。
        bool samplesOk = true;
        DirectoryInfo dir = new(AppContext.BaseDirectory);
        for (int i = 0; i < 6 && dir is not null; i++)
        {
            string themes = Path.Combine(dir.FullName, "docs", "themes");
            if (Directory.Exists(themes))
            {
                string[] files = Directory.GetFiles(themes, "*.mptheme");
                samplesOk = files.Length > 0;
                foreach (string file in files)
                {
                    if (!ThemeFile.TryParse(File.ReadAllText(file), out var sample, out var sampleError))
                    {
                        samplesOk = false;
                        Log.Error($"示例主题解析失败 {Path.GetFileName(file)}: {sampleError}");
                        continue;
                    }

                    var probe = new Settings();
                    sample.ApplyTo(probe);
                    if (probe.Style.Foreground != sample.Colors.Foreground) samplesOk = false;
                }
                break;
            }
            dir = dir.Parent;
        }

        return samplesOk;
    }

    /// <summary>主题往返前后逐字段比对；单独成方法只为让 CheckThemeRoundTrip 保持在 60 行内。</summary>
    static bool ThemeSettingsEqual(Settings applied, Settings source) => applied.Style.FontFamily == source.Style.FontFamily
            && applied.Style.FontSize == source.Style.FontSize
            && applied.Style.Bold == source.Style.Bold
            && applied.Style.Foreground == source.Style.Foreground
            && applied.Style.Background == source.Style.Background
            && Math.Abs(applied.Style.BackgroundOpacity - source.Style.BackgroundOpacity) < 1e-9
            && applied.Style.Padding == source.Style.Padding
            && applied.Style.LineHeight == source.Style.LineHeight
            && applied.Style.TextAlignment == source.Style.TextAlignment
            && applied.Style.TextOutline == source.Style.TextOutline
            && applied.Style.OutlineColor == source.Style.OutlineColor
            && Math.Abs(applied.Style.OutlineThickness - source.Style.OutlineThickness) < 1e-9
            && Math.Abs(applied.Style.IconScale - source.Style.IconScale) < 1e-9
            && applied.Style.Accent == source.Style.Accent
            && applied.Style.Danger == source.Style.Danger
            && applied.Style.Success == source.Style.Success
            && applied.Style.Warning == source.Style.Warning
            && applied.Style.MonoReadouts == source.Style.MonoReadouts

            && applied.Style.Decoration == source.Style.Decoration
            && Math.Abs(applied.Style.DecorationDensity - source.Style.DecorationDensity) < 1e-9
            && applied.Style.ContourLevels == source.Style.ContourLevels
            && Math.Abs(applied.Style.ContourEvening - source.Style.ContourEvening) < 1e-9
            && Math.Abs(applied.Style.ContourRelief - source.Style.ContourRelief) < 1e-9
            && applied.Style.ContourSmooth == source.Style.ContourSmooth
            && Math.Abs(applied.Style.ContourMinLoopArea - source.Style.ContourMinLoopArea) < 1e-9
            && Math.Abs(applied.Style.ContourSpeed - source.Style.ContourSpeed) < 1e-9
            && applied.Style.MotionProfile == source.Style.MotionProfile
            && applied.Style.TextEffect == source.Style.TextEffect
            && Math.Abs(applied.Style.TextParticleSize - source.Style.TextParticleSize) < 1e-9
            && applied.Style.TextParticleCount == source.Style.TextParticleCount
            && Math.Abs(applied.Style.TextParticleSpeed - source.Style.TextParticleSpeed) < 1e-9
            && applied.Style.TextParticleNearest == source.Style.TextParticleNearest
            && applied.Style.TextParticleGeometry == source.Style.TextParticleGeometry
            && applied.Style.LoopEffect == source.Style.LoopEffect
            && applied.Style.LoopDurationMs == source.Style.LoopDurationMs
            && Math.Abs(applied.Style.LoopAmplitude - source.Style.LoopAmplitude) < 1e-9
            && applied.Style.Muted == source.Style.Muted
            && applied.Style.Border == source.Style.Border
            && applied.Style.Panel == source.Style.Panel
            && applied.Style.Scrollbar == source.Style.Scrollbar
            && applied.Style.ScrollbarHot == source.Style.ScrollbarHot
            && applied.Style.Progress == source.Style.Progress
            && applied.Style.MonoFont == source.Style.MonoFont
            && applied.Style.ProgressShape == source.Style.ProgressShape
            && applied.Style.RingShape == source.Style.RingShape
            && applied.Overlay.CornerRadius == source.Overlay.CornerRadius
            && applied.Overlay.Shadow == source.Overlay.Shadow
            && applied.Cli.MaxWidth == source.Cli.MaxWidth
            && applied.Cli.MaxHeight == source.Cli.MaxHeight
            && applied.Cli.EntryMaxHeight == source.Cli.EntryMaxHeight
            && applied.Cli.MaxEntries == source.Cli.MaxEntries;

    /// <summary>主题文件校验：高版本 / 坏颜色 / 越界 / 缺 appearance / 超大文件均拒绝。</summary>
    static bool RunThemeRejectChecks()
    {
        bool themeRejectOk = false;
        try
        {
            bool future = !ThemeFile.TryParse("{\"schema\":2,\"appearance\":{}}", out var doc, out var error)
                       && error is not null && error.Contains("版本");
            bool badColor = !ThemeFile.TryParse("{\"schema\":1,\"appearance\":{\"colors\":{\"accent\":\"nope\"}}}", out doc, out error);
            bool badRange = !ThemeFile.TryParse("{\"schema\":1,\"appearance\":{\"typography\":{\"fontSize\":200}}}", out doc, out error);
            bool badDecoration = !ThemeFile.TryParse(
                "{\"schema\":1,\"appearance\":{\"industrial\":{\"decoration\":\"spiral\"}}}", out doc, out error)
                && error is not null && error.Contains("decoration");
            bool badMotion = !ThemeFile.TryParse(
                "{\"schema\":1,\"appearance\":{\"motion\":{\"profile\":\"warp\"}}}", out doc, out error)
                && error is not null && error.Contains("profile");
            bool badTextEffect = !ThemeFile.TryParse(
                "{\"schema\":1,\"appearance\":{\"motion\":{\"textEffect\":\"sparkle\"}}}", out doc, out error)
                && error is not null && error.Contains("textEffect");
            bool noAppearance = !ThemeFile.TryParse("{\"schema\":1}", out doc, out error);
            // 形状字段只认四个规范值：写错必须拒绝并报出字段名，不能悄悄回落成 Auto。
            bool badProgressShape = !ThemeFile.TryParse(
                "{\"schema\":1,\"appearance\":{\"shape\":{\"progressShape\":\"spiral\"}}}", out doc, out error)
                && error is not null && error.Contains("progressShape");
            bool badRingShape = !ThemeFile.TryParse(
                "{\"schema\":1,\"appearance\":{\"shape\":{\"ringShape\":\"spiral\"}}}", out doc, out error)
                && error is not null && error.Contains("ringShape");
            bool malformed = !ThemeFile.TryParse("{oops", out doc, out error);

            // 坏文件不碰当前设置；好文件导入成功且源对象保持不变。
            var current = new Settings();
            current.Style.Accent = "#123456";
            string temp = Path.Combine(Path.GetTempPath(), $"mph-theme-selftest-{Guid.NewGuid():N}.mptheme");
            File.WriteAllText(temp, "{\"schema\":9,\"appearance\":{}}");
            bool rejectedOk = !ThemeFile.TryImport(temp, current, out var rejected, out error) && rejected is null;

            File.WriteAllText(temp, ThemeFile.Export(new Settings(), "临时"));
            bool importedOk = ThemeFile.TryImport(temp, current, out var imported, out error)
                           && imported is not null
                           && imported.Style.Accent == new Settings().Style.Accent
                           && current.Style.Accent == "#123456";

            // P2-7：超过 1 MB 的主题文件必须明确拒绝，不能整读。
            string big = $"{temp}.big";
            File.WriteAllBytes(big, new byte[ThemeFile.MaxImportBytes + 1]);
            bool bigOk = !ThemeFile.TryImport(big, current, out var bigImported, out error)
                      && bigImported is null
                      && error is not null && error.Contains("过大");

            try { File.Delete(temp); } catch { }
            try { File.Delete(big); } catch { }

            themeRejectOk = future && badColor && badRange && badDecoration && badMotion && badTextEffect
                         && badProgressShape && badRingShape && noAppearance && malformed
                         && rejectedOk && importedOk && bigOk;
        }
        catch (Exception ex)
        {
            Log.Error("主题文件校验自检异常", ex);
        }
        return themeRejectOk;
    }

    /// <summary>内置主题目录（P4）：EmbeddedResource 编进程序集，发布版不依赖 docs 目录。</summary>
    static bool RunThemeCatalogChecks()
    {
        bool themeCatalogOk = false;
        try
        {
            // P4：主题以 EmbeddedResource 编进程序集，发布版不再依赖 docs 目录。
            // P6 扩展：endfield + arknights + wuling + 3 份示例，共 6 份。
            var catalog = ThemeCatalog.Load();
            themeCatalogOk = catalog.Count >= 6
                          && catalog.TrueForAll(p => p.Document is not null && !string.IsNullOrWhiteSpace(p.Name));
            if (!themeCatalogOk)
                Log.Warn($"内置主题数量不足或解析失败: {catalog.Count}");

            // P2 收敛：终末地必须可解析且唯一，旧两套主题不得残留。
            bool endfieldTheme = catalog.Exists(p => string.Equals(p.Id, "endfield", StringComparison.OrdinalIgnoreCase)
                                                     && string.Equals(p.Name, "终末地", StringComparison.Ordinal)
                                                     && p.Document is not null);
            // P6：两份扩展主题必须可解析且名称正确。
            bool arknightsTheme = catalog.Exists(p => string.Equals(p.Id, "arknights", StringComparison.OrdinalIgnoreCase)
                                                      && string.Equals(p.Name, "明日方舟 · 罗德岛", StringComparison.Ordinal)
                                                      && p.Document is not null);
            bool wulingTheme = catalog.Exists(p => string.Equals(p.Id, "wuling", StringComparison.OrdinalIgnoreCase)
                                                   && string.Equals(p.Name, "武陵", StringComparison.Ordinal)
                                                   && p.Document is not null);
            // 2.52 W2：现代包主题层（docs/themes/modern.mptheme）随外观包一起打包。
            bool modernTheme = catalog.Exists(p => string.Equals(p.Id, AppearanceCatalog.ModernId, StringComparison.OrdinalIgnoreCase)
                                                   && string.Equals(p.Name, "现代", StringComparison.Ordinal)
                                                   && p.Document is not null);
            if (!modernTheme) Log.Warn("内置主题缺少可解析的 modern（现代）");
            bool legacyThemesGone = !catalog.Exists(p => IsLegacyEndfieldId(p.Id));
            if (!endfieldTheme)
                Log.Warn("内置主题缺少可解析的 endfield（终末地）");
            if (!arknightsTheme)
                Log.Warn("内置主题缺少可解析的 arknights（明日方舟 · 罗德岛）");
            if (!wulingTheme)
                Log.Warn("内置主题缺少可解析的 wuling（武陵）");
            if (!legacyThemesGone)
                Log.Warn("内置主题仍残留 endfield-ink / endfield-paper");

            // 卡片外观包：modern / endfield / arknights / wuling 四包可加载；modern 是默认包，
            // 旧 endfield-ink / endfield-paper id 归一化到 modern（P2 已删掉那两份主题）。
            var appearances = AppearanceCatalog.Load();
            bool appearanceOk = appearances.Count == 4
                             && string.Equals(AppearanceCatalog.DefaultId, "modern", StringComparison.OrdinalIgnoreCase)
                             && appearances.Exists(p => string.Equals(p.Id, "modern", StringComparison.OrdinalIgnoreCase)
                                                        && string.Equals(p.Name, "现代", StringComparison.Ordinal))
                             && appearances.Exists(p => string.Equals(p.Id, "endfield", StringComparison.OrdinalIgnoreCase)
                                                        && string.Equals(p.Name, "终末地", StringComparison.Ordinal))
                             && appearances.Exists(p => string.Equals(p.Id, "arknights", StringComparison.OrdinalIgnoreCase)
                                                        && string.Equals(p.Name, "明日方舟 · 罗德岛", StringComparison.Ordinal))
                             && appearances.Exists(p => string.Equals(p.Id, "wuling", StringComparison.OrdinalIgnoreCase)
                                                        && string.Equals(p.Name, "武陵", StringComparison.Ordinal))
                             && AppearanceCatalog.NormalizeId("endfield-ink") == AppearanceCatalog.DefaultId
                             && AppearanceCatalog.NormalizeId("endfield-paper") == AppearanceCatalog.DefaultId
                             && AppearanceCatalog.NormalizeId("endfield") == "endfield"
                             && AppearanceCatalog.NormalizeId("") == ""
                             && AppearanceCatalog.Find("endfield-ink").Id == AppearanceCatalog.DefaultId
                             && AppearanceCatalog.Find("arknights") is not null
                             && AppearanceCatalog.Find("wuling") is not null
                             // 未知 id 回退首项（默认包），不能返回 null 让 UI 去猜。
                             && AppearanceCatalog.Find("no-such-pack").Id == AppearanceCatalog.DefaultId;
            if (!appearanceOk)
                Log.Warn($"内置卡片外观包不符合预期: {appearances.Count} 个");

            // 设置页外观包：三套都可 Find；arknights 用信号青，wuling 用息壤绿；
            // 明暗两套 palette 必须覆盖 SettingsTheme 的全部键。
            SettingsAppearancePack modernSettings = SettingsAppearanceCatalog.Find("modern");
            SettingsAppearancePack arknightsSettings = SettingsAppearanceCatalog.Find("arknights");
            SettingsAppearancePack wulingSettings = SettingsAppearanceCatalog.Find("wuling");
            bool settingsAppearanceOk = modernSettings is not null
                                     && string.Equals(modernSettings.Id, "modern", StringComparison.Ordinal)
                                     && modernSettings.Dark.TryGetValue("Accent", out var modernAccent)
                                     && string.Equals(modernAccent, "#F5F5F7", StringComparison.OrdinalIgnoreCase)
                                     && modernSettings.Light.TryGetValue("Accent", out var modernLightAccent)
                                     && string.Equals(modernLightAccent, "#1D1D1F", StringComparison.OrdinalIgnoreCase)
                                     && Math.Abs(modernSettings.WindowRadius - 20) < 0.01
                                     && Math.Abs(modernSettings.NavWidth - 224) < 0.01
                                     && Math.Abs(modernSettings.CardRadius - 12) < 0.01
                                     && PalettesComplete(modernSettings)
                                     && SettingsAppearanceCatalog.Find("endfield") is not null
                                     && arknightsSettings is not null
                                     && string.Equals(arknightsSettings.Id, "arknights", StringComparison.Ordinal)
                                     && arknightsSettings.Dark.TryGetValue("Accent", out var arknightsAccent)
                                     && string.Equals(arknightsAccent, "#0098DC", StringComparison.OrdinalIgnoreCase)
                                     && arknightsSettings.Light.TryGetValue("Accent", out var arknightsLightAccent)
                                     && string.Equals(arknightsLightAccent, "#0077B6", StringComparison.OrdinalIgnoreCase)
                                     && arknightsSettings.Dark.TryGetValue("AccentText", out var arknightsAccentText)
                                     && string.Equals(arknightsAccentText, "#0B0B0C", StringComparison.OrdinalIgnoreCase)
                                     && arknightsSettings.Dark.TryGetValue("Danger", out var arknightsDanger)
                                     && string.Equals(arknightsDanger, "#C82A36", StringComparison.OrdinalIgnoreCase)
                                     && wulingSettings is not null
                                     && string.Equals(wulingSettings.Id, "wuling", StringComparison.Ordinal)
                                     && wulingSettings.Dark.TryGetValue("Accent", out var wulingDarkAccent)
                                     && string.Equals(wulingDarkAccent, "#9DBF7A", StringComparison.OrdinalIgnoreCase)
                                     && wulingSettings.Light.TryGetValue("Accent", out var wulingLightAccent)
                                     && string.Equals(wulingLightAccent, "#4F6B3E", StringComparison.OrdinalIgnoreCase)
                                     && wulingSettings.Dark.TryGetValue("AccentText", out var wulingAccentText)
                                     && string.Equals(wulingAccentText, "#141210", StringComparison.OrdinalIgnoreCase)
                                     && PalettesComplete(arknightsSettings)
                                     && PalettesComplete(wulingSettings);
            if (!settingsAppearanceOk)
                Log.Warn("设置页外观包不完整（方舟信号青 / 武陵息壤绿 / 双 palette / Find 失败）");

            // P9：外观包 → 设置页外观联动；marker/纹理/武陵纸纹必须可解析。
            bool packLinkOk = appearances.TrueForAll(p => !string.IsNullOrEmpty(p.SettingsAppearanceId)
                                                       && string.Equals(p.SettingsAppearanceId, p.Id, StringComparison.OrdinalIgnoreCase));
            if (appearances.Exists(p => string.Equals(p.Id, "wuling", StringComparison.OrdinalIgnoreCase)))
            {
                var linked = new Settings();
                packLinkOk = packLinkOk
                          && AppearanceRuntime.TryApply(linked, AppearanceCatalog.Find("wuling"), out _)
                          && string.Equals(linked.Behavior.SettingsAppearanceId, "wuling", StringComparison.OrdinalIgnoreCase);
            }
            bool markerTextureOk = string.Equals(modernSettings.SectionMarker, "\u00B7", StringComparison.Ordinal)
                                && string.Equals(modernSettings.Texture, "None", StringComparison.OrdinalIgnoreCase)
                                && Math.Abs(modernSettings.TextureDensity - 0.5) < 0.001
                                && string.Equals(arknightsSettings.SectionMarker, "\u25E2", StringComparison.Ordinal)
                                && string.Equals(arknightsSettings.Texture, "Hatch", StringComparison.OrdinalIgnoreCase)
                                && Math.Abs(arknightsSettings.TextureDensity - 0.35) < 0.001
                                && string.Equals(wulingSettings.SectionMarker, "\u4E28", StringComparison.Ordinal)
                                && string.Equals(wulingSettings.Texture, "WulingBrick", StringComparison.OrdinalIgnoreCase)
                                && Math.Abs(wulingSettings.TextureDensity - 0.6) < 0.001;
            bool decorationOk = string.Equals(Settings.NormalizeDecoration("Wuling"), "Wuling", StringComparison.OrdinalIgnoreCase)
                             && string.Equals(Settings.NormalizeDecoration("WulingBrick"), "WulingBrick", StringComparison.OrdinalIgnoreCase)
                             && string.Equals(Settings.NormalizeDecoration("brick"), "WulingBrick", StringComparison.OrdinalIgnoreCase)
                             && string.Equals(Settings.NormalizeDecoration("wuling-brick"), "WulingBrick", StringComparison.OrdinalIgnoreCase)
                             && Settings.IsDecoration("Wuling")
                             && Settings.IsDecoration("WulingBrick")
                             && catalog.Exists(p => string.Equals(p.Id, "wuling", StringComparison.OrdinalIgnoreCase)
                                                 && string.Equals(p.Document?.Industrial?.Decoration, "WulingBrick", StringComparison.OrdinalIgnoreCase));
            DrawingBrush wulingPaper = OverlaySurface.BuildDecorationBrush("Wuling", Colors.Gray, 0.5);
            DrawingBrush wulingBrick = OverlaySurface.BuildDecorationBrush("WulingBrick", Colors.Gray, 0.5);
            bool wulingBrushOk = wulingPaper is not null && wulingPaper.IsFrozen
                              && Math.Abs(wulingPaper.Viewport.Width - 96) < 0.01
                              && wulingBrick is not null && wulingBrick.IsFrozen
                              && Math.Abs(wulingBrick.Viewport.Width - 120) < 0.01;
            if (!markerTextureOk) Log.Warn("设置页外观 marker / 纹理字段不符合预期");
            if (!decorationOk) Log.Warn("武陵纸纹 decoration 归一化 / 主题字段不符合预期");
            if (!wulingBrushOk) Log.Warn("武陵纸纹 DrawingBrush 生成失败或未冻结");
            if (!packLinkOk) Log.Warn("卡片外观包没有同步 SettingsAppearanceId");

            bool appearanceSnapshotOk = AppearanceSnapshotOk();
            themeCatalogOk = themeCatalogOk && endfieldTheme && arknightsTheme && wulingTheme && modernTheme
                          && legacyThemesGone && appearanceOk && settingsAppearanceOk
                          && appearanceSnapshotOk
                          && packLinkOk && markerTextureOk && decorationOk && wulingBrushOk;

            // X-10：SettingsTheme 的每个键都必须在 Theme.xaml 里存在，否则切明暗会丢色。
            bool paletteOk = true;
            if (Application.Current is not null)
            {
                foreach (string key in SettingsTheme.PaletteKeys)
                {
                    if (Application.Current.TryFindResource(key) is SolidColorBrush) continue;
                    paletteOk = false;
                    Log.Warn($"主题调色板键在 Theme.xaml 中缺失: {key}");
                    break;
                }
            }
            themeCatalogOk = themeCatalogOk && paletteOk;
        }
        catch (Exception ex)
        {
            Log.Error("内置主题自检异常", ex);
        }
        return themeCatalogOk;
    }

    /// <summary>
    /// 2.52 W2：外观包三层 Schema 的快照自检（§9.3 第 2–5、7、8 项）。
    ///
    /// 为什么要单独一段：这些不变量跨「目录 / 快照 / 运行时 / 启动重放」四个类型，
    /// 只断言下拉里有几个包是拦不住回归的——真正的坑是「切回去残留上一套字段」。
    /// 第 1 项（.mpack 解析）本轮不实现文件格式，第 6 项（v7→v8 迁移）在设置加载段断言。
    /// </summary>
    static bool AppearanceSnapshotOk()
    {
        bool ok = true;
        void Check(bool condition, string message)
        {
            if (condition) return;
            ok = false;
            Log.Warn($"外观包快照自检失败：{message}");
        }

        AppearancePack modern = AppearanceCatalog.Find(AppearanceCatalog.ModernId);
        AppearancePack endfield = AppearanceCatalog.Find("endfield");
        AppearancePack arknights = AppearanceCatalog.Find("arknights");
        AppearancePack wuling = AppearanceCatalog.Find("wuling");
        Check(modern?.StyleSnapshot is not null && modern.CliSnapshot is not null,
            "modern 缺快照（modern.mptheme 未打包？）");
        Check(endfield?.StyleSnapshot is not null && arknights?.StyleSnapshot is not null
              && wuling?.StyleSnapshot is not null, "endfield / arknights / wuling 缺快照");
        if (!ok) return false;

        // 5. 文档 / 代码一致：modern 的每个值必须等于字段默认（§3 基线列）。
        //    身份字段由切包流程写（ThemeName=包名），不参与比对。
        StyleSettings modernClone = AppearanceBaseline.CloneStyle(modern.StyleSnapshot);
        modernClone.ThemeName = "";
        List<string> defaultDrift = AppearanceBaseline.Diff(modernClone, new Settings().Style);
        Check(defaultDrift.Count == 0,
            $"modern 与字段默认不一致：{string.Join("、", defaultDrift)}");
        var defaultCli = new Settings().Cli;
        Check(modern.CliSnapshot.MaxWidth == defaultCli.MaxWidth
              && modern.CliSnapshot.MaxHeight == defaultCli.MaxHeight
              && modern.CliSnapshot.EntryMaxHeight == defaultCli.EntryMaxHeight
              && modern.CliSnapshot.MaxEntries == defaultCli.MaxEntries,
            "modern 的 Cli 四项与默认值不一致");
        Check(Math.Abs(modern.CornerRadius - 22) < 1e-9 && modern.Shadow,
            "modern 的窗口圆角 / 阴影与默认值不一致");
        Check(string.Equals(modern.StyleSnapshot.CornerStyle, "Apple", StringComparison.Ordinal)
              && string.Equals(modern.StyleSnapshot.Decoration, "Grid", StringComparison.OrdinalIgnoreCase),
            "modern 的 CornerStyle / Decoration 不是 Apple / Grid");

        // 2. 快照幂等：同一份主题连续 Build 两次，差异必须为 0。
        ThemePreset modernTheme = ThemeCatalog.Load().Find(t => string.Equals(t.Id, "modern", StringComparison.OrdinalIgnoreCase));
        Check(modernTheme?.Document is not null, "找不到 modern.mptheme");
        if (modernTheme?.Document is not null)
        {
            var probe = new AppearancePack
            {
                Id = "probe",
                Name = "探针",
                ThemeId = "modern",
                SettingsPage = SettingsPagePacks.Modern(),
                Cards = new CardAppearance()
            };
            AppearanceBaseline.Build(probe, modernTheme.Document);
            StyleSettings once = AppearanceBaseline.CloneStyle(probe.StyleSnapshot);
            AppearanceBaseline.Build(probe, modernTheme.Document);
            List<string> drift = AppearanceBaseline.Diff(probe.StyleSnapshot, once);
            Check(drift.Count == 0, $"快照不幂等：{string.Join("、", drift)}");
        }

        // 4. 无重复 owner：主题层 / 卡片层 / 身份字段两两不交集。
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int duplicates = 0;
        foreach (string name in AppearanceBaseline.VisualFieldNames())
        {
            if (!seen.Add(name)) duplicates++;
        }
        Check(duplicates == 0, $"视觉字段有 {duplicates} 个重复 owner");
        Check(seen.Count == AppearanceBaseline.ThemeStyleFields.Length
                         + AppearanceBaseline.CardStyleFields.Length
                         + AppearanceBaseline.IdentityStyleFields.Length,
            "视觉字段数量与三层清单不一致");

        // 3. 切包恢复（C21 回归）：modern → endfield → modern 后不能残留终末地的值。
        var swap = new Settings();
        Check(AppearanceRuntime.TryApply(swap, modern, out _), "modern 套用失败");
        Check(string.Equals(swap.Style.CornerStyle, "Apple", StringComparison.Ordinal) && !swap.Style.EdgeBar,
            "modern 套用后 CornerStyle / EdgeBar 不是现代值");
        Check(AppearanceRuntime.TryApply(swap, endfield, out _), "endfield 套用失败");
        bool endfieldApplied = string.Equals(swap.Style.CornerStyle, "Round", StringComparison.Ordinal)
                            && swap.Style.EdgeBar
                            && string.Equals(swap.Style.ScrollbarStyle, "Default", StringComparison.Ordinal)
                            && swap.Style.Endfield.Meta
                            && swap.Style.Endfield.SegmentProgress;
        Check(endfieldApplied, "endfield 套用后没有覆盖成终末地值");
        Check(AppearanceRuntime.TryApply(swap, modern, out _), "切回 modern 失败");
        bool backOk = string.Equals(swap.Style.CornerStyle, "Apple", StringComparison.Ordinal)
                   && !swap.Style.EdgeBar
                   && string.Equals(swap.Style.ScrollbarStyle, "Default", StringComparison.Ordinal)
                   && string.Equals(swap.Style.BracketStyle, "Default", StringComparison.Ordinal)
                   && swap.Style.Acrylic
                   && swap.Style.GlassEdge
                   && string.Equals(swap.Style.GlassMode, "DesktopFeed", StringComparison.Ordinal)
                   && swap.Style.BackgroundImage.Length == 0
                   && !swap.Style.Endfield.Meta
                   && !swap.Style.Endfield.CutCorners
                   && string.Equals(swap.Style.AppearanceId, AppearanceCatalog.ModernId, StringComparison.Ordinal)
                   && string.Equals(swap.Style.ThemeName, "现代", StringComparison.Ordinal);
        Check(backOk, "modern → endfield → modern 后残留了上一套外观");

        // 8. 七开关逐项：四包各自写全 snapshot，且写入设置后逐字段相等
        //（防实现者图省事一把全 false / 只写部分开关）。
        Check(modern.StyleSnapshot.Endfield.Shadow && modern.StyleSnapshot.Endfield.Buttons
              && !modern.StyleSnapshot.Endfield.SelectionBar && !modern.StyleSnapshot.Endfield.SegmentProgress
              && !modern.StyleSnapshot.Endfield.Meta && !modern.StyleSnapshot.Endfield.CornerBrackets
              && !modern.StyleSnapshot.Endfield.CutCorners,
            "modern 七开关不是 shadow/buttons 开、其余五项关");
        foreach (AppearancePack pack in new[] { modern, endfield, arknights, wuling })
        {
            var target = new Settings();
            Check(AppearanceRuntime.TryApply(target, pack, out string applyError), $"套用 {pack.Id} 失败：{applyError}");
            EndfieldStyleSettings want = pack.Cards.Endfield;
            EndfieldStyleSettings got = target.Style.Endfield;
            Check(got.Shadow == want.Shadow && got.SelectionBar == want.SelectionBar
                  && got.Buttons == want.Buttons && got.SegmentProgress == want.SegmentProgress
                  && got.Meta == want.Meta && got.CornerBrackets == want.CornerBrackets
                  && got.CutCorners == want.CutCorners
                  && string.Equals(got.FooterText, want.FooterText, StringComparison.Ordinal),
                $"{pack.Id} 的七开关写入设置后与包数据不一致");
        }

        // 7. 启动重放：手改过的字段必须在启动时回到包值；自定义 / 未知 id 不重放。
        var replay = new Settings();
        AppearanceRuntime.TryApply(replay, modern, out _);
        replay.Style.CornerStyle = "Cut";
        replay.Style.EdgeBar = true;
        replay.Style.Acrylic = false;
        replay.Style.GlassEdge = false;
        replay.Style.GlassMode = "System";
        replay.Style.BackgroundImage = "leak.png";
        replay.Cli.MaxWidth = 123;
        int replayed = AppearanceStartup.Reapply(replay).Count;
        Check(replayed > 0 && string.Equals(replay.Style.CornerStyle, "Apple", StringComparison.Ordinal)
              && !replay.Style.EdgeBar && replay.Style.Acrylic && replay.Style.GlassEdge
              && string.Equals(replay.Style.GlassMode, "DesktopFeed", StringComparison.Ordinal)
              && replay.Style.BackgroundImage.Length == 0
              && replay.Cli.MaxWidth == modern.CliSnapshot.MaxWidth,
            "启动重放没有把被手改的字段写回 modern 包值");

        var custom = new Settings();
        custom.Style.AppearanceId = "";
        custom.Style.CornerStyle = "Cut";
        Check(AppearanceStartup.Reapply(custom).Count == 0
              && string.Equals(custom.Style.CornerStyle, "Cut", StringComparison.Ordinal),
            "自定义外观（空 id）被启动重放覆盖了");

        var missing = new Settings();
        missing.Style.AppearanceId = "no-such-pack";
        missing.Style.CornerStyle = "Cut";
        Check(AppearanceStartup.Reapply(missing).Count == 0
              && string.Equals(missing.Style.CornerStyle, "Cut", StringComparison.Ordinal),
            "找不到外观包时不应静默套用默认包");

        // I3：快照整块替换 Style，但布局语义字段必须原样保留。
        var layout = new Settings();
        layout.Style.CardAlign = "Right";
        layout.Style.FixedWidth = 321;
        layout.Style.ShowValidityMark = true;
        AppearanceRuntime.TryApply(layout, endfield, out _);
        Check(string.Equals(layout.Style.CardAlign, "Right", StringComparison.Ordinal)
              && Math.Abs(layout.Style.FixedWidth - 321) < 1e-9
              && layout.Style.ShowValidityMark,
            "切包把 CardAlign / FixedWidth / ShowValidityMark 覆盖了（不属任何一层）");

        // C8 G0：边缘层必须真的能关掉，避免“开关写了但层还在画”。
        var edgeLayer = new GlassEdgeLayer();
        edgeLayer.Apply(false, "Apple", 22);
        Check(edgeLayer.Visibility == Visibility.Collapsed, "GlassEdge=false 时边缘层仍然可见");
        edgeLayer.Apply(true, "Cut", 22);
        Check(edgeLayer.Visibility == Visibility.Visible, "GlassEdge=true 时边缘层没有显示");

        return ok;
    }

    /// <summary>已删除的两套旧终末地 id；自检用它断言内置主题 / 外观包不再出现。</summary>
    static bool IsLegacyEndfieldId(string id) =>
        string.Equals(id, "endfield-ink", StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, "endfield-paper", StringComparison.OrdinalIgnoreCase);

    /// <summary>设置页外观包必须写全明暗两套 palette 的 SettingsTheme 键，否则切换风格会残留上一次的底色。</summary>
    static bool PalettesComplete(SettingsAppearancePack pack)
    {
        foreach (string key in SettingsTheme.PaletteKeys)
        {
            if (!pack.Dark.ContainsKey(key) || !pack.Light.ContainsKey(key))
            {
                Log.Warn($"设置页外观包 {pack.Id} 缺少调色板键: {key}");
                return false;
            }
        }
        return true;
    }

    /// <summary>设置副本（#7）：克隆失败必须返回 false + null，不能用默认值顶替。</summary>
    static bool RunCloneGuardChecks()
    {
        bool cloneGuardOk = false;
        try
        {
            // #7：克隆失败必须返回 false + null，绝不能拿 new Settings() 顶替（那会写默认值回盘）。
            bool guarded = !SettingsWindow.TryClone(null, out var badClone, out var badError) && badClone is null;

            bool works = SettingsWindow.TryClone(new Settings(), out var goodClone, out var goodError)
                      && goodClone is not null;

            cloneGuardOk = guarded && works;
        }
        catch (Exception ex)
        {
            Log.Error("设置副本自检异常", ex);
        }
        return cloneGuardOk;
    }

    /// <summary>
    /// T-11：卡片拖动 / 布局的工作区夹取口径（不需要窗口，纯函数）。
    /// 复现「拖到屏幕下部松手被吸回」：落点必须可复现（Layout 结果 == 落点），
    /// 整叠放不下时在拖动中就被挡住，而不是松手后跳回去。
    /// </summary>
    static bool RunCardLayoutChecks()
    {
        bool layoutOk = false;
        try
        {
            // 1080p 减任务栏：三张 200 高、间距 10 的卡片，整叠 620。
            double[] heights = { 200, 200, 200 };
            double[] spacings = { 0, 10, 10 };
            const double work = 1040.0;

            CardLayoutCoordinator.StackPlan plan = CardLayoutCoordinator.PlanStack(420, work, heights, spacings);
            bool measured = Math.Abs(plan.StackHeight - 620) < 0.01
                         && Math.Abs(plan.StartY - 420) < 0.01
                         && Math.Abs(plan.Tops[2] - 420) < 0.01
                         && plan.HasWorkArea;

            // 1) 合法落点：夹取后再按锚点反算 Layout 的卡片位置，必须与落点一致（不再吸回）。
            //    420 / 500 / 700 / 840 覆盖叠顶、中部、贴底。
            bool legalDrops = true;
            foreach (double dropped in new[] { 420.0, 500.0, 700.0, 840.0 })
            {
                double top = CardLayoutCoordinator.ClampCardTop(dropped, 2, plan);
                CardLayoutCoordinator.StackPlan laid =
                    CardLayoutCoordinator.PlanStack(top - plan.Tops[2], work, heights, spacings);
                double cardY = laid.StartY + laid.Tops[2];
                if (Math.Abs(top - dropped) > 0.01 || Math.Abs(cardY - top) > 0.01) legalDrops = false;
            }

            // 2) 拖到工作区底边以下：拖动中就被夹到 840，松手后 Layout 仍落在 840（不跳）。
            double clampedBottom = CardLayoutCoordinator.ClampCardTop(1200, 2, plan);
            CardLayoutCoordinator.StackPlan bottom =
                CardLayoutCoordinator.PlanStack(clampedBottom - plan.Tops[2], work, heights, spacings);
            bool bottomOk = Math.Abs(clampedBottom - 840) < 0.01
                         && Math.Abs(bottom.StartY + bottom.Tops[2] - 840) < 0.01;

            // 3) 顶部：卡片不能拖出上沿；起始 Y 与卡片位置都回到 0。
            double clampedTop = CardLayoutCoordinator.ClampCardTop(-120, 0, plan);
            bool topOk = Math.Abs(clampedTop) < 0.01
                      && Math.Abs(CardLayoutCoordinator.PlanStack(clampedTop, work, heights, spacings).StartY) < 0.01;

            // 4) 整叠超高：间距压到 0 仍超出 → 起始 Y 只能为 0，逐卡夹取，
            //    拖动只有一个合法位置（最下面那张 600-220=380）。
            double[] tall = { 220, 220, 220 };
            double[] tallGap = { 0, 10, 10 };
            CardLayoutCoordinator.StackPlan overflow = CardLayoutCoordinator.PlanStack(500, 600, tall, tallGap);
            double overflowTop = CardLayoutCoordinator.ClampCardTop(999, 2, overflow);
            bool overflowOk = Math.Abs(overflow.StackHeight - 660) < 0.01
                           && Math.Abs(overflow.StartY) < 0.01
                           && Math.Abs(overflowTop - 380) < 0.01;

            // 5) 单卡比工作区还高：只能贴顶显示，不能算成负数。
            CardLayoutCoordinator.StackPlan single = CardLayoutCoordinator.PlanStack(200, 300, new[] { 400.0 }, new[] { 0.0 });
            bool singleOk = Math.Abs(single.StartY) < 0.01
                         && Math.Abs(CardLayoutCoordinator.ClampCardTop(250, 0, single)) < 0.01;

            // 6) 横向：左 / 右边缘至少留 visible 可见并 16 DIP 吸附；右对齐时左边缘不为负。
            bool horizontalOk =
                Math.Abs(CardLayoutCoordinator.ClampCardLeft(-500, 400, 1920, false) - (-320)) < 0.01
                && Math.Abs(CardLayoutCoordinator.ClampCardLeft(1900, 400, 1920, false) - 1840) < 0.01
                && Math.Abs(CardLayoutCoordinator.ClampCardLeft(1000, 400, 1920, false) - 1000) < 0.01
                && Math.Abs(CardLayoutCoordinator.ClampCardLeft(-100, 400, 1920, true)) < 0.01;

            // 7) DPI / 多屏往返：100% / 150% / 200%，以及位于主屏上方（WorkTop 为负）的屏。
            bool dpiOk = true;
            var screens = new[] { (left: 0, top: 0, scale: 1.0), (left: 1920, top: 0, scale: 1.5), (left: 0, top: -1080, scale: 2.0) };
            foreach (var screen in screens)
            {
                foreach (double dip in new[] { 0.0, 420.0, 840.0 })
                {
                    int physical = CardLayoutCoordinator.DipToPhysical(dip, screen.scale, screen.top);
                    double back = CardLayoutCoordinator.PhysicalToDip(physical, screen.scale, screen.top);
                    if (Math.Abs(back - dip) > 0.5 / screen.scale + 0.01) dpiOk = false;
                }
            }

            // 8) 连续拖动收敛：反复把最底下的卡拖到底边，锚点必须一直合法，
            //    每一次显示位置都等于夹取后的落点（旧实现会越拖越偏、最后吸回原位）。
            bool convergeOk = true;
            double anchorY = 300;
            for (int i = 0; i < 20; i++)
            {
                CardLayoutCoordinator.StackPlan current =
                    CardLayoutCoordinator.PlanStack(anchorY, work, heights, spacings);
                double drop = CardLayoutCoordinator.ClampCardTop(900 + i * 10, 2, current);
                double newAnchor = drop - current.Tops[2];
                newAnchor = Math.Max(0, Math.Min(newAnchor, work - current.StackHeight));
                CardLayoutCoordinator.StackPlan next =
                    CardLayoutCoordinator.PlanStack(newAnchor, work, heights, spacings);
                if (Math.Abs(next.StartY + next.Tops[2] - drop) > 0.01) convergeOk = false;
                if (newAnchor < -0.01 || newAnchor > work - next.StackHeight + 0.01) convergeOk = false;
                anchorY = newAnchor;
            }

            // 9) P10 布局快照：只存布局字段；恢复不增删卡、不碰 Content/Extras、缺失 Id 忽略。
            var layoutSource = new Settings
            {
                Cards = new List<CardSettings>
                {
                    new() { Id = "a", Kind = "infotext", Name = "A", Content = "secret-content", Resident = false, Spacing = 3, Hotkey = "F1" },
                    new() { Id = "b", Kind = "data", Name = "B", Resident = true, Spacing = 7, Hotkey = "F2" },
                    new() { Id = "c", Kind = "lyrics", Name = "C", Resident = true, Spacing = 11, Hotkey = "F3" }
                }
            };
            layoutSource.Cards[0].Extras["secret"] = "secret-extras";
            CardLayoutPreset captured = CardLayoutStore.Capture("测试布局", layoutSource);
            string capturedJson = Json.Serialize(captured);
            bool captureSafe = captured.Cards.Count == 3
                            && capturedJson.IndexOf("secret-content", StringComparison.Ordinal) < 0
                            && capturedJson.IndexOf("secret-extras", StringComparison.Ordinal) < 0
                            && capturedJson.IndexOf("Content", StringComparison.OrdinalIgnoreCase) < 0
                            && capturedJson.IndexOf("Extras", StringComparison.OrdinalIgnoreCase) < 0;

            var layoutTarget = new Settings
            {
                Cards = new List<CardSettings>
                {
                    new() { Id = "b", Kind = "data", Name = "B", Content = "keep-b", Resident = false, Spacing = 1, Hotkey = "" },
                    new() { Id = "d", Kind = "chat", Name = "D", Content = "keep-d", Resident = true, Spacing = 5, Hotkey = "F9" },
                    new() { Id = "a", Kind = "infotext", Name = "A", Content = "keep-a", Resident = true, Spacing = 2, Hotkey = "" }
                }
            };
            layoutTarget.Cards[0].Extras["keep"] = "keep-b";
            List<CardSettings> targetList = layoutTarget.Cards;
            bool applyOk = CardLayoutStore.Apply(captured, layoutTarget, out string layoutMessage)
                        && ReferenceEquals(targetList, layoutTarget.Cards)
                        && layoutTarget.Cards.Count == 3
                        && layoutTarget.Cards[0].Id == "a"
                        && layoutTarget.Cards[1].Id == "b"
                        && layoutTarget.Cards[2].Id == "d"
                        && layoutTarget.Cards[0].Content == "keep-a"
                        && layoutTarget.Cards[1].Extras.ContainsKey("keep")
                        && layoutTarget.Cards[0].Resident == false
                        && Math.Abs(layoutTarget.Cards[0].Spacing - 3) < 0.01
                        && layoutTarget.Cards[0].Hotkey == "F1"
                        && layoutMessage.IndexOf("1 张卡片当前不存在", StringComparison.Ordinal) >= 0;

            // 10) 布局模型归一化（C3）：模式 / 水平锚 / 垂直锚 / 旧 CardAlign 迁移 / 非法组合收窄 / 边缘条方向。
            bool normalizeOk =
                Settings.NormalizeLayoutMode("horizontal") == Settings.LayoutModeHorizontal
                && Settings.NormalizeLayoutMode("H") == Settings.LayoutModeHorizontal
                && Settings.NormalizeLayoutMode("free") == Settings.LayoutModeFree
                && Settings.NormalizeLayoutMode(null) == Settings.LayoutModeVertical
                && Settings.NormalizeLayoutMode("纵向") == Settings.LayoutModeVertical
                && Settings.NormalizeHorizontalAnchor("middle") == Settings.HAnchorAuto
                && Settings.NormalizeHorizontalAnchor("center") == Settings.HAnchorCenter
                && Settings.NormalizeHorizontalAnchor("LEFT") == Settings.HAnchorLeft
                && Settings.NormalizeVerticalAnchor("center") == Settings.VAnchorMiddle
                && Settings.NormalizeVerticalAnchor("bottom") == Settings.VAnchorBottom
                && Settings.NormalizeVerticalAnchor(null) == Settings.VAnchorAuto
                && Settings.MigrateHorizontalAnchor("Right") == Settings.HAnchorRight
                && Settings.MigrateHorizontalAnchor("Auto") == Settings.HAnchorAuto
                && Settings.NormalizeEdgeBarSide("TOP") == Settings.EdgeBarSideTop;

            var narrowed = new OverlaySettings { LayoutMode = Settings.LayoutModeVertical, VerticalAnchor = Settings.VAnchorBottom };
            Settings.ApplyLayoutCombination(narrowed);
            var kept = new OverlaySettings { LayoutMode = Settings.LayoutModeVertical, VerticalAnchor = Settings.VAnchorMiddle };
            Settings.ApplyLayoutCombination(kept);
            var rowKept = new OverlaySettings { LayoutMode = Settings.LayoutModeHorizontal, VerticalAnchor = Settings.VAnchorBottom };
            Settings.ApplyLayoutCombination(rowKept);
            bool combinationOk = narrowed.VerticalAnchor == Settings.VAnchorTop
                              && kept.VerticalAnchor == Settings.VAnchorMiddle
                              && rowKept.VerticalAnchor == Settings.VAnchorBottom;

            bool edgeSideOk =
                Settings.ResolveEdgeBarSide(Settings.EdgeBarSideTop, Settings.LayoutModeVertical, Settings.HAnchorLeft,
                                            Settings.VAnchorTop, 100, 1920) == Settings.EdgeBarSideTop
                && Settings.ResolveEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeVertical, Settings.HAnchorLeft,
                                               Settings.VAnchorTop, 100, 1920) == Settings.EdgeBarSideLeft
                && Settings.ResolveEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeVertical, Settings.HAnchorRight,
                                               Settings.VAnchorTop, 1900, 1920) == Settings.EdgeBarSideRight
                && Settings.ResolveEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeHorizontal, Settings.HAnchorLeft,
                                               Settings.VAnchorBottom, 100, 1920) == Settings.EdgeBarSideBottom
                && Settings.ResolveEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeHorizontal, Settings.HAnchorLeft,
                                               Settings.VAnchorTop, 100, 1920) == Settings.EdgeBarSideTop
                && Settings.ResolveEdgeBarSide(Settings.EdgeBarSideAuto, Settings.LayoutModeFree, Settings.HAnchorLeft,
                                               Settings.VAnchorTop, 100, 1920) == Settings.EdgeBarSideLeft;

            // 11) 横向排列几何（C3）：主轴起点按左 / 中 / 右锚点，交叉轴按顶 / 中 / 底对齐，间距压缩不缩卡。
            double[] rowWidths = { 100, 200, 150 };
            double[] rowHeights = { 100, 80, 120 };
            double[] rowGaps = { 0, 10, 10 };
            CardLayoutCoordinator.RowPlan rowLeft = CardLayoutCoordinator.PlanRow(
                50, 100, 800, 1000, rowWidths, rowHeights, rowGaps,
                Settings.HAnchorLeft, false, 0, Settings.VAnchorTop);
            CardLayoutCoordinator.RowPlan rowCenter = CardLayoutCoordinator.PlanRow(
                50, 100, 800, 1000, rowWidths, rowHeights, rowGaps,
                Settings.HAnchorCenter, false, 0, Settings.VAnchorTop);
            CardLayoutCoordinator.RowPlan rowRight = CardLayoutCoordinator.PlanRow(
                50, 100, 800, 1000, rowWidths, rowHeights, rowGaps,
                Settings.HAnchorRight, true, 800, Settings.VAnchorTop);
            CardLayoutCoordinator.RowPlan rowMiddle = CardLayoutCoordinator.PlanRow(
                50, 100, 800, 1000, rowWidths, rowHeights, rowGaps,
                Settings.HAnchorLeft, false, 0, Settings.VAnchorMiddle);
            CardLayoutCoordinator.RowPlan rowBottom = CardLayoutCoordinator.PlanRow(
                50, 100, 800, 1000, rowWidths, rowHeights, rowGaps,
                Settings.HAnchorLeft, false, 0, Settings.VAnchorBottom);
            bool rowOk = Math.Abs(rowLeft.RowWidth - 470) < 0.01
                      && Math.Abs(rowLeft.RowHeight - 120) < 0.01
                      && Math.Abs(rowLeft.StartX - 50) < 0.01
                      && Math.Abs(rowLeft.StartY - 100) < 0.01
                      && Math.Abs(rowLeft.Lefts[1] - 110) < 0.01
                      && Math.Abs(rowLeft.Lefts[2] - 320) < 0.01
                      && Math.Abs(rowLeft.Tops[0] - 100) < 0.01
                      && Math.Abs(rowCenter.StartX - 165) < 0.01
                      && Math.Abs(rowRight.StartX - 330) < 0.01
                      && Math.Abs(rowMiddle.StartY - 440) < 0.01
                      && Math.Abs(rowMiddle.Tops[0] - 450) < 0.01
                      && Math.Abs(rowMiddle.Tops[1] - 460) < 0.01
                      && Math.Abs(rowBottom.StartY - 880) < 0.01
                      && Math.Abs(rowBottom.Tops[1] - 920) < 0.01;

            double[] wide = { 300, 300, 300 };
            CardLayoutCoordinator.RowPlan squeezed = CardLayoutCoordinator.PlanRow(
                0, 0, 600, 1000, wide, new[] { 100.0, 100.0, 100.0 }, rowGaps,
                Settings.HAnchorLeft, false, 0, Settings.VAnchorTop);
            bool squeezeOk = Math.Abs(squeezed.SpacingScale) < 0.01
                          && Math.Abs(squeezed.RowWidth - 900) < 0.01
                          && Math.Abs(squeezed.Lefts[1] - 300) < 0.01;

            // 整行放得下：卡片的合法左边缘由整行框住（落点越界时夹回）；行内左边缘是绝对值。
            bool rowClampOk = Math.Abs(CardLayoutCoordinator.ClampCardLeftInRow(-40, 0, rowLeft)) < 0.01
                           && Math.Abs(CardLayoutCoordinator.ClampCardLeftInRow(200, 1, rowLeft) - 200) < 0.01
                           && Math.Abs(CardLayoutCoordinator.ClampCardLeftInRow(900, 1, rowLeft) - 440) < 0.01;

            // 12) C23 每卡尺寸：全局开关优先，覆盖值把实测尺寸顶掉；归一化把越界值夹回可用区间。
            var sized = new CardSettings { WidthOverride = 500, HeightOverride = 200 };
            Settings.EffectiveCardSize(sized, new StyleSettings { FixedWidth = 320 }, true, 300, 100,
                                        out double globalWidth, out double globalHeight);
            Settings.EffectiveCardSize(sized, new StyleSettings { FixedWidth = 320 }, false, 300, 100,
                                        out double overrideWidth, out double overrideHeight);
            Settings.EffectiveCardSize(new CardSettings(), new StyleSettings { FixedWidth = 320 }, false, 0, 0,
                                        out double fallbackWidth, out _);
            var clamped = new CardSettings { WidthOverride = 5000, HeightOverride = -8 };
            Settings.NormalizeCardGeometry(clamped);
            bool sizeOk = Math.Abs(globalWidth - 300) < 0.01
                       && Math.Abs(globalHeight - 100) < 0.01
                       && Math.Abs(overrideWidth - 500) < 0.01
                       && Math.Abs(overrideHeight - 200) < 0.01
                       && Math.Abs(fallbackWidth - 320) < 0.01
                       && Math.Abs(clamped.WidthOverride - 4000) < 0.01
                       && Math.Abs(clamped.HeightOverride) < 0.01
                       && new OverlaySettings().UseGlobalGeometry;

            layoutOk = measured && legalDrops && bottomOk && topOk && overflowOk && singleOk
                       && horizontalOk && dpiOk && convergeOk && captureSafe && applyOk
                       && normalizeOk && combinationOk && edgeSideOk && rowOk && squeezeOk && rowClampOk
                       && sizeOk;
        }
        catch (Exception ex)
        {
            Log.Error("卡片布局夹取自检异常", ex);
        }
        return layoutOk;
    }

    /// <summary>交互卡唯一：默认配置一张，再加一张应被计数拦下。</summary>
    static bool RunSingleInteractiveChecks()
    {
        bool singleInteractiveOk = false;
        try
        {
            // 宿主只认第一张交互卡：默认配置正好一张；再加一张命令行应被数出来（设置页会拦住）。
            var cards = CardModel.CreateDefaultCards();
            bool one = CardModel.CountInteractive(cards) == 1;

            cards.Add(new CardSettings { Id = "selftest-second-command", Kind = "command", Name = "第二张命令行" });
            bool two = CardModel.CountInteractive(cards) == 2;

            singleInteractiveOk = one && two;
        }
        catch (Exception ex)
        {
            Log.Error("交互卡唯一性自检异常", ex);
        }
        return singleInteractiveOk;
    }

    /// <summary>共享控件（2.10.0）：CardList 空态/计数/选中，CardStatus 忙碌/进度/错误。</summary>
    static bool RunSharedWidgetChecks()
    {
        bool widgetsOk = false;
        try
        {
            // 2.10.0 共享控件：列表的空状态 / 计数 / 选中，状态行的忙碌 / 进度 / 错误态。
            var style = new StyleSettings { FontSize = 15, Foreground = "#E6EDF3" };

            var list = new CardList();
            list.ApplyStyle(style);
            bool emptyOk = list.IsEmpty;

            list.Items.Add("a");
            list.Items.Add("b");
            bool countOk = !list.IsEmpty && list.Items.Count == 2;

            list.SelectedIndex = 1;
            bool selectOk = list.SelectedIndex == 1;

            var status = new CardStatus();
            status.ApplyStyle(style);
            status.SetText("正在复制 2/5", CardStatusKind.Busy);
            status.SetProgress(0.4);
            bool busyOk = status.Kind == CardStatusKind.Busy;

            status.SetBusy(false);
            status.SetText("复制失败：磁盘已满", CardStatusKind.Error);
            status.SetProgress(null);
            bool errorOk = status.Kind == CardStatusKind.Error;

            // 2.36.0：关闭工业按钮 / 分段进度后必须能走回旧模板，而不是抛异常。
            var legacyStyle = new StyleSettings
            {
                FontSize = 15,
                Foreground = "#E6EDF3",
                Endfield = new EndfieldStyleSettings
                {
                    Buttons = false,
                    SegmentProgress = false,
                    CutCorners = false,
                    SelectionBar = false
                }
            };
            var legacyButton = new CardButton("旧按钮", CardButtonTone.Primary);
            legacyButton.ApplyStyle(legacyStyle, 12);
            legacyButton.Measure(new Size(200, 100));
            legacyButton.Arrange(new Rect(0, 0, 120, 30));
            var legacyStatus = new CardStatus();
            legacyStatus.ApplyStyle(legacyStyle);
            legacyStatus.SetProgress(0.5);
            legacyStatus.Measure(new Size(300, 80));
            legacyStatus.Arrange(new Rect(0, 0, 300, 40));
            bool legacyOk = legacyButton.CornerRadius <= 7
                         && legacyButton.Template is not null
                         && legacyStatus.Kind == CardStatusKind.Normal;

            // 2.37.0：托盘 / 卡片右键菜单共用样式；只保留四个可见入口。
            // 2.41.0：设置窗菜单随明暗切换，且 Popup 内文字不能再被全局 TextBlock 染成白色。
            var menu = new ContextMenu();
            HudMenuStyle.Apply(menu, false);
            menu.Items.Add(new MenuItem { Header = "隐藏叠层", InputGestureText = "F9" });
            menu.Items.Add(new MenuItem { Header = "打开设置", InputGestureText = "F10" });
            menu.Items.Add(new MenuItem { Header = "解锁", InputGestureText = "F8" });
            menu.Items.Add(new MenuItem { Header = "退出" });
            menu.ApplyTemplate();
            foreach (object entry in menu.Items)
                if (entry is MenuItem item) item.ApplyTemplate();
            menu.Measure(new Size(320, 220));
            menu.Arrange(new Rect(0, 0, 320, 220));

            bool lightMenuOk = MenuContrast(menu, dark: false);
            bool hasTextStyle = menu.Resources[typeof(TextBlock)] is Style;
            HudMenuStyle.Apply(menu, true);
            bool darkMenuOk = MenuContrast(menu, dark: true);
            var accentText = Application.Current?.TryFindResource("AccentText") as SolidColorBrush;
            bool menuOk = menu.Items.Count == 4
                       && menu.Style is not null
                       && menu.ItemContainerStyle is not null
                       && lightMenuOk && darkMenuOk && hasTextStyle
                       && accentText is not null && accentText.Color.R < 50;

            // 2.42.0：菜单项加入集合时就把字符串标题换成带本地 MenuText 的 TextBlock；
            // 自定义标题树里的普通文字也写本地前景色，图标/快捷键的显式颜色保留。
            var headerMenu = new ContextMenu();
            HudMenuStyle.Apply(headerMenu, false);
            var headerItem = new MenuItem { Header = "菜单文字测试" };
            headerMenu.Items.Add(headerItem);
            bool stringHeaderOk = headerItem.Header is TextBlock stringBlock
                               && stringBlock.ReadLocalValue(TextBlock.ForegroundProperty) != DependencyProperty.UnsetValue;

            var headerPanel = new StackPanel();
            var headerLabel = new TextBlock { Text = "自定义标题" };
            var headerIcon = new TextBlock { Text = "图标", Foreground = Brushes.Gold };
            headerPanel.Children.Add(headerLabel);
            headerPanel.Children.Add(headerIcon);
            var panelItem = new MenuItem { Header = headerPanel };
            headerMenu.Items.Add(panelItem);
            bool customHeaderOk = headerLabel.ReadLocalValue(TextBlock.ForegroundProperty) != DependencyProperty.UnsetValue
                               && headerIcon.ReadLocalValue(TextBlock.ForegroundProperty) is SolidColorBrush;
            menuOk = menuOk && stringHeaderOk && customHeaderOk;

            widgetsOk = emptyOk && countOk && selectOk && busyOk && errorOk && legacyOk && menuOk;
        }
        catch (Exception ex)
        {
            Log.Error("共享控件自检异常", ex);
        }
        return widgetsOk;
    }

    /// <summary>菜单背景 / 文字的明暗必须成对：暗色黑底白字、亮色白底黑字。</summary>
    static bool MenuContrast(ContextMenu menu, bool dark)
    {
        if (menu is null) return false;
        var background = menu.Resources["MenuBg"] as SolidColorBrush;
        var foreground = menu.Resources["MenuText"] as SolidColorBrush;
        if (background is null || foreground is null) return false;

        double bg = (background.Color.R + background.Color.G + background.Color.B) / 3.0 / 255.0;
        double fg = (foreground.Color.R + foreground.Color.G + foreground.Color.B) / 3.0 / 255.0;
        return dark ? bg < 0.25 && fg > 0.75 : bg > 0.75 && fg < 0.25;
    }

    /// <summary>共享控件（2.10.1）：Header 按钮可点、Input 回车提交、DropOverlay 显隐。</summary>
    static bool RunInteractiveWidgetChecks()
    {
        bool widgets2Ok = false;
        try
        {
            // 2.10.1 共享控件：Header/Toolbar 的按钮可点，Input 回车提交，DropOverlay 显隐。
            var style = new StyleSettings { FontSize = 15, Foreground = "#E6EDF3" };

            var header = new CardHeader("文件中转站") { Badge = "12 个文件" };
            bool clicked = false;
            CardButton button = header.Actions.Add("清空", () => clicked = true);
            header.ApplyStyle(style, 10);
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            // 2.11.1：按钮文字必须真的用按钮自己的前景色（幽灵描边样式，内容不再靠模板继承）。
            var label = button.Content as TextBlock;
            var labelForeground = label is null ? null : label.Foreground as SolidColorBrush;
            var buttonForeground = button.Foreground as SolidColorBrush;
            bool buttonTextOk = labelForeground is not null && buttonForeground is not null
                                && labelForeground.Color == buttonForeground.Color;

            var input = new CardInput(false);
            input.ApplyStyle(style, 10);
            string submitted = null;
            input.Submitted += text => submitted = text;
            input.Text = "hello";
            input.Submit();

            var overlay = new CardDropOverlay();
            overlay.ApplyStyle(style, 10);
            overlay.Show(3);
            bool shown = overlay.Visibility == Visibility.Visible;
            overlay.Hide();

            widgets2Ok = header.Title == "文件中转站"
                      && header.Badge == "12 个文件"
                      && clicked
                      && buttonTextOk
                      && submitted == "hello"
                      && shown
                      && overlay.Visibility == Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Log.Error("共享控件（交互）自检异常", ex);
        }
        return widgets2Ok;
    }

    /// <summary>表单控件：滑块 / 开关 / 下拉 / 数字 / 颜色 / 分段与声明式表单。</summary>
    static bool RunFormControlsChecks()
    {
        bool formControlsOk = false;
        try
        {
            // UiKit 表单控件：滑块 / 开关 / 下拉 / 数字 / 颜色 / 分段 + 声明式表单。
            var style = new StyleSettings { FontSize = 14, Foreground = "#E6EDF3" };
            var form = new CardSettingsForm();
            var slider = form.AddSlider("音量", 0, 100, 42);
            var toggle = form.AddToggle("启用", true);
            var select = form.AddSelect("模式", new[] { "A", "B" }, "B");
            var number = form.AddNumber("数量", 7, 1, 10);
            var color = form.AddColor("颜色", "#FF2F6FEB");
            var segment = form.AddSegmented("布局", "横向", "纵向");
            form.AddDescription("说明文字");
            form.AddDivider();
            form.ApplyStyle(style, 10);

            formControlsOk = Math.Abs(slider.Value - 42) < 0.01
                           && toggle.IsChecked == true
                           && select.SelectedItem == "B"
                           && Math.Abs(number.Value - 7) < 0.01
                           && color.Value == "#FF2F6FEB"
                           && segment.SelectedIndex == 0
                           && form.Children.Count >= 8;
        }
        catch (Exception ex)
        {
            Log.Error("表单控件自检异常", ex);
        }
        return formControlsOk;
    }

    /// <summary>数据控件（UiKit 自检）：Table / Badge / Tag / Metric / Gauge / Ring。</summary>
    static bool RunDataControlsChecks()
    {
        bool dataControlsOk = false;
        try
        {
            string dataError = CardDataSelfTest.Run();
            dataControlsOk = string.IsNullOrEmpty(dataError);
            if (!dataControlsOk) Log.Warn($"数据控件自检失败: {dataError}");
        }
        catch (Exception ex)
        {
            Log.Error("数据控件自检异常", ex);
        }
        return dataControlsOk;
    }

    /// <summary>图表 / 树 / 时间线（UiKit 自检）：空数据、数据操作与离屏渲染。</summary>
    static bool RunChartControlsChecks()
    {
        bool chartControlsOk = false;
        try
        {
            string chartError = CardChartSelfTest.Run();
            chartControlsOk = string.IsNullOrEmpty(chartError);
            if (!chartControlsOk) Log.Warn($"图表 / 树 / 时间线自检失败: {chartError}");
        }
        catch (Exception ex)
        {
            Log.Error("图表 / 树 / 时间线自检异常", ex);
        }
        return chartControlsOk;
    }

    /// <summary>浮层 / 交互控件（UiKit 自检）：Modal / Dialog / Popover / Tooltip / ContextMenu / Toast。</summary>
    static bool RunOverlayControlsChecks()
    {
        bool overlayControlsOk = false;
        try
        {
            string overlayError = CardOverlaySelfTest.Run();
            overlayControlsOk = string.IsNullOrEmpty(overlayError);
            if (!overlayControlsOk) Log.Warn($"浮层 / 交互控件自检失败: {overlayError}");
        }
        catch (Exception ex)
        {
            Log.Error("浮层 / 交互控件自检异常", ex);
        }
        return overlayControlsOk;
    }

    /// <summary>图标字体：Lucide 码位查询、字体族与 CardIcon 真实渲染。</summary>
    static bool RunIconFontChecks()
    {
        bool iconFontOk = false;
        try
        {
            string iconError = CardIconSelfTest.Run();
            iconFontOk = string.IsNullOrEmpty(iconError);
            if (!iconFontOk) Log.Warn($"图标字体自检失败: {iconError}");
        }
        catch (Exception ex)
        {
            Log.Error("图标字体自检异常", ex);
        }
        return iconFontOk;
    }

    /// <summary>渲染上下文（2.10.2）：富内容创建上下文透传这张卡片的 ICardHost。</summary>
    static bool RunContextHostChecks()
    {
        bool contextHostOk = false;
        try
        {
            // 2.10.2：富内容的渲染上下文要把这张卡片的 ICardHost 透传给内容控件。
            var host = new TestCardHost();
            var context = new CardRenderContext(
                new Settings(), new MetricsSnapshot(), null,
                new CardSettings { Id = "host-test", Kind = "infotext" }, null, host);

            contextHostOk = ReferenceEquals(context.Host, host);
        }
        catch (Exception ex)
        {
            Log.Error("渲染上下文 Host 自检异常", ex);
        }
        return contextHostOk;
    }

    /// <summary>Shell 图标缓存、缩略图请求与拖出阈值（2.10.3）。</summary>
    static bool RunShellChecks()
    {
        bool shellOk = false;
        try
        {
            // 2.10.3：Shell 图标缓存一致、缩略图请求不会挂住；拖出阈值与空输入。
            var icon1 = ShellIcons.GetIcon("selftest.zzz", 16);
            var icon2 = ShellIcons.GetIcon("selftest.zzz", 16);
            bool cacheOk = ReferenceEquals(icon1, icon2) && (icon1 is null || icon1.Width > 0);

            var thumbnail = ShellIcons.GetThumbnailAsync("C:\\__mirrorpond_no_such__\\x.png", 32);
            bool thumbOk = thumbnail.Wait(2000);

            bool dragOk = !DragSource.ShouldStart(new Point(0, 0), new Point(1, 1))
                       && DragSource.ShouldStart(new Point(0, 0), new Point(10, 0))
                       && DragSource.BeginFiles(null, new[] { "a" }) == DragDropEffects.None;

            shellOk = cacheOk && thumbOk && dragOk;
        }
        catch (Exception ex)
        {
            Log.Error("Shell / 拖出自检异常", ex);
        }
        return shellOk;
    }

    /// <summary>配置层：默认卡片 / JSON 往返（含 Extras）/ 顶层 null 块；修复段共用原单 try 的异常收尾。</summary>
    static bool RunConfigChecks(out bool configRepairOk)
    {
        bool configOk = false;
        configRepairOk = false;
        try
        {
            // 配置层：默认卡片 / JSON 往返（含通用 Extras）/ 顶层 null 块 / 旧 Schema 按损坏 / 未来版本只读 / 未知 Kind 保留。
            var defaults = new Settings();
            defaults.Normalize();
            CardModel.Normalize(defaults);
            bool defaultsOk = defaults.Cards.Count == 5
                           && defaults.Cards[0].Kind == "infotext"
                           && defaults.Cards[0].Preset == "metrics"
                           && !string.IsNullOrWhiteSpace(defaults.Cards[0].Content);
            // 2.46.3：角处理两档（Round/Cut），未知值回退原版圆角。
            defaultsOk = defaultsOk
                       && Settings.NormalizeCornerStyle("Cut") == "Cut"
                       && Settings.NormalizeCornerStyle("cut") == "Cut"
                       && Settings.NormalizeCornerStyle("Round") == "Round"
                       && Settings.NormalizeCornerStyle("unknown") == "Round";

            // J1-3：显示模式三态归一。旧配置没有 DisplayMode 时是空字符串，必须回落置顶，
            // 否则 ApplyDisplayMode 的 switch 走不进任何分支，窗口 z-order 会停在上一次的状态。
            defaultsOk = defaultsOk
                       && Settings.NormalizeDisplayMode("desktop") == Settings.DisplayModeDesktop
                       && Settings.NormalizeDisplayMode("Normal") == Settings.DisplayModeNormal
                       && Settings.NormalizeDisplayMode("topmost") == Settings.DisplayModeTopmost
                       && Settings.NormalizeDisplayMode("") == Settings.DisplayModeTopmost
                       && Settings.NormalizeDisplayMode(defaults.Overlay.DisplayMode) == Settings.DisplayModeTopmost;

            var source = new Settings();
            var card = new CardSettings
            {
                Id = "selftest-config",
                Kind = "infotext",
                Name = "自检卡",
                Preset = "clock",
                Content = "{time}",
                Spacing = 16
            };
            card.Extras["command"] = new Dictionary<string, object>
            {
                { "Shell", "cmd" }, { "TimeoutSeconds", 20 }
            };
            source.Cards.Add(card);
            Settings roundTrip = Json.Deserialize<Settings>(Json.Serialize(source));
            bool roundTripOk = roundTrip is not null && roundTrip.Cards is not null && roundTrip.Cards.Count == 1
                            && roundTrip.Cards[0].Id == "selftest-config"
                            && roundTrip.Cards[0].Kind == "infotext"
                            && roundTrip.Cards[0].Preset == "clock"
                            && roundTrip.Cards[0].Content == "{time}"
                            && roundTrip.Cards[0].Extras.ContainsKey("command");

            bool logLevelOk = Settings.NormalizeLogLevel("debug") == "Debug"
                           && Settings.NormalizeLogLevel("WARN") == "Warn"
                           && Settings.NormalizeLogLevel("nonsense") == "Info"
                           && Settings.NormalizeLogLevel("ERROR") == "Error";

            Settings nullBlocks = Json.Deserialize<Settings>(
                "{\"SchemaVersion\":7,\"Style\":null,\"Overlay\":null,\"Cli\":null," +
                "\"Data\":null,\"Behavior\":null,\"Hotkeys\":null,\"Cards\":null}");
            nullBlocks.Normalize();
            bool nullOk = nullBlocks.Style is not null && nullBlocks.Overlay is not null && nullBlocks.Cli is not null
                       && nullBlocks.Data is not null && nullBlocks.Behavior is not null
                       && nullBlocks.Hotkeys is not null && nullBlocks.Cards is not null;

            configOk = defaultsOk && roundTripOk && nullOk && logLevelOk;

            configRepairOk = CheckConfigRepair();
        }
        catch (Exception ex)
        {
            Log.Error("配置修复自检异常", ex);
        }
        return configOk;
    }

    /// <summary>配置修复：SettingsLoader 版本校验 + 状态存储原子写；异常冒泡给 RunConfigChecks 统一记录。</summary>
    static bool CheckConfigRepair()
    {
        bool settingsLoaderOk = CheckSettingsLoader();
        bool atomicOk = CheckCardStateAtomic();
        return settingsLoaderOk && atomicOk;
    }

    /// <summary>设置加载：损坏 / 旧 Schema / v6→v7 迁移 / 无版本 / 未来版本只读 / 数字溢出 / 未知 Kind 保留。</summary>
    static bool CheckSettingsLoader()
    {
        Settings broken = SettingsLoader.Load("{\"SchemaVersion\":7,", out var needsSave, out var corrupted);
        bool brokenOk = corrupted && !needsSave && broken is not null;

        Settings oldSchema = SettingsLoader.Load("{\"SchemaVersion\":1,\"Cards\":[]}", out needsSave, out corrupted);
        bool oldOk = corrupted && !needsSave && oldSchema is not null;

        Settings unversioned = SettingsLoader.Load(
            "{\"Cards\":[{\"Id\":\"c1\",\"Kind\":\"infotext\",\"Name\":\"文本\"}]}",
            out needsSave, out corrupted);
        bool unversionedOk = !corrupted && needsSave && unversioned.Cards.Count == 1
                          && unversioned.Cards[0].Kind == "infotext";

        Settings future = SettingsLoader.Load("{\"SchemaVersion\":999,\"Cards\":[]}",
                                                  out needsSave, out corrupted, out var futureFlag);
        bool futureOk = !corrupted && futureFlag && !needsSave && future is not null;

        Settings overflow = SettingsLoader.Load("{\"SchemaVersion\":1e300,\"Cards\":[]}",
                                                   out needsSave, out corrupted, out futureFlag);
        bool overflowOk = corrupted && !needsSave;

        // C-1：版本键大小写不一致也必须识别为“更高版本”，不能被当成“缺版本”自动落盘覆盖。
        Settings caseVersion = SettingsLoader.Load("{\"schemaversion\":999,\"Cards\":[]}",
                                                   out needsSave, out corrupted, out var caseFuture);
        bool caseVersionOk = !corrupted && caseFuture && !needsSave && caseVersion is not null;

        // Schema 7（2.24.0）：v6 一次性迁移——玻璃模糊字段合并、GlassMode 的 Dwm 更名 DesktopFeed、
        // Chat 模式别名改写 Context；迁移后必须需要落盘（needsSave）且不能再按损坏处理。
        const string legacyV6 =
            "{\"SchemaVersion\":6,\"Style\":{\"GlassMode\":\"Dwm\",\"GlassBlur\":26,\"GlassFps\":12," +
            "\"AcrylicBlur\":12,\"AcrylicFps\":15},\"Cards\":[{\"Id\":\"chat-legacy\",\"Kind\":\"chat\"," +
            "\"Name\":\"旧对话\",\"Extras\":{\"chat\":{\"Mode\":\"polling\"}}}]}";
        Settings v6 = SettingsLoader.Load(legacyV6, out needsSave, out corrupted);
        bool v6ChatModeOk = false;
        if (v6.Cards is not null && v6.Cards.Count == 1 && v6.Cards[0].Extras is not null)
        {
            if (v6.Cards[0].Extras.TryGetValue("chat", out var chatNode))
            {
                var chat = chatNode as Dictionary<string, object>;
                if (chat is not null && chat.TryGetValue("Mode", out var modeNode))
                    v6ChatModeOk = string.Equals(Convert.ToString(modeNode), "Context", StringComparison.Ordinal);
            }
        }
        bool v6Ok = !corrupted && needsSave && v6.SchemaVersion == Settings.CurrentSchemaVersion
                 && v6.Style.GlassMode == "DesktopFeed"
                 && v6.Style.BlurRadius == 26
                 && v6.Style.BlurFps == 12
                 && v6ChatModeOk;

        // 非桌面模式取 AcrylicBlur / AcrylicFps 那一套，Compat 归一后保持 Compat。
        const string legacyV6Compat =
            "{\"SchemaVersion\":6,\"Style\":{\"GlassMode\":\"Compat\",\"GlassBlur\":26,\"GlassFps\":12," +
            "\"AcrylicBlur\":7,\"AcrylicFps\":20},\"Cards\":[]}";
        Settings v6Compat = SettingsLoader.Load(legacyV6Compat, out needsSave, out corrupted);
        bool v6CompatOk = !corrupted && needsSave && v6Compat.SchemaVersion == Settings.CurrentSchemaVersion
                       && v6Compat.Style.GlassMode == "Compat"
                       && v6Compat.Style.BlurRadius == 7
                       && v6Compat.Style.BlurFps == 20;

        // 2.52 W2：v7 → v8。外观参数从「增量可残留」改成「外观包快照唯一 owner」：
        // 迁移只归一 id + 版本号；视觉字段本身交给启动重放，避免同一份包值在迁移和字段默认里两处漂移。
        const string legacyV7Endfield =
            "{\"SchemaVersion\":7,\"Style\":{\"AppearanceId\":\"endfield\",\"CornerStyle\":\"Round\"," +
            "\"EdgeBar\":true,\"BackgroundImage\":\"old.png\"}," +
            "\"Behavior\":{\"SettingsAppearanceId\":\"endfield\"}," +
            "\"Cards\":[{\"Id\":\"chat-legacy\",\"Kind\":\"chat\",\"Name\":\"旧对话\"}]}";
        Settings v7 = SettingsLoader.Load(legacyV7Endfield, out needsSave, out corrupted);
        bool v7Ok = !corrupted && needsSave && v7.SchemaVersion == Settings.CurrentSchemaVersion
                 && v7.Style.AppearanceId == AppearanceCatalog.ModernId
                 && v7.Behavior.SettingsAppearanceId == AppearanceCatalog.ModernId
                 && v7.Cards.Count == 1
                 && v7.Cards[0].Kind == "chat";
        // 迁移本身不动视觉字段（旧值原样留下），启动重放才会把它们写成 modern 快照。
        bool v7DeferredOk = v7.Style.CornerStyle == "Round"
                         && v7.Style.EdgeBar
                         && v7.Style.BackgroundImage == "old.png";

        Settings v7Arknights = SettingsLoader.Load(
            "{\"SchemaVersion\":7,\"Style\":{\"AppearanceId\":\"arknights\"},\"Cards\":[]}",
            out needsSave, out corrupted);
        bool v7KeepOk = !corrupted && needsSave && v7Arknights.Style.AppearanceId == "arknights";

        Settings v7Empty = SettingsLoader.Load(
            "{\"SchemaVersion\":7,\"Style\":{\"AppearanceId\":\"\"},\"Cards\":[]}",
            out needsSave, out corrupted);
        bool v7EmptyOk = !corrupted && needsSave && v7Empty.Style.AppearanceId == AppearanceCatalog.DefaultId;

        Settings v7Unknown = SettingsLoader.Load(
            "{\"SchemaVersion\":7,\"Style\":{\"AppearanceId\":\"custom-xyz\"},\"Cards\":[]}",
            out needsSave, out corrupted);
        bool v7UnknownOk = !corrupted && needsSave && v7Unknown.Style.AppearanceId == AppearanceCatalog.DefaultId;

        // J1-3：bool Topmost 改成三态 DisplayMode 后的精确迁移。
        // 旧配置里的 false（仅桌面）不能被静默改成默认置顶，否则用户升级后 z-order 行为直接变了。
        Settings legacyDesktop = SettingsLoader.Load(
            "{\"SchemaVersion\":7,\"Overlay\":{\"Topmost\":false}}", out needsSave, out corrupted);
        bool displayModeMigrationOk = !corrupted && needsSave
                                   && legacyDesktop.Overlay.DisplayMode == Settings.DisplayModeDesktop;
        Settings legacyTopmost = SettingsLoader.Load(
            "{\"SchemaVersion\":7,\"Overlay\":{\"Topmost\":true}}", out needsSave, out corrupted);
        displayModeMigrationOk = displayModeMigrationOk && !corrupted && needsSave
                              && legacyTopmost.Overlay.DisplayMode == Settings.DisplayModeTopmost;

        // 未知 Kind（例如插件卸载）：保留原配置，不改写成默认卡。
        var unknownSettings = new Settings();
        unknownSettings.Cards.Add(new CardSettings
        {
            Id = "plugin-missing",
            Kind = "example-clock",
            Name = "插件卡",
            Content = "插件内容",
            Extras = new Dictionary<string, object> { { "plugin", "keep" } }
        });
        CardModel.Normalize(unknownSettings);
        bool unknownKindOk = unknownSettings.Cards.Count == 1
                          && unknownSettings.Cards[0].Kind == "example-clock"
                          && unknownSettings.Cards[0].Content == "插件内容"
                          && unknownSettings.Cards[0].Extras.ContainsKey("plugin");

        return brokenOk && oldOk && unversionedOk && futureOk && overflowOk
            && caseVersionOk && v6Ok && v6CompatOk && displayModeMigrationOk && unknownKindOk
            && v7Ok && v7DeferredOk && v7KeepOk && v7EmptyOk && v7UnknownOk;
    }

    /// <summary>状态存储：原子写、损坏回退 .bak、拒绝路径穿越、删除；清理逻辑保持原 try/finally。</summary>
    static bool CheckCardStateAtomic()
    {
        // 状态存储：原子写、损坏回退 .bak、拒绝路径穿越、删除。
        string atomicId = $"selftest-atomic-{Guid.NewGuid():N}";
        string atomicDir = CardStateStore.DirectoryFor(atomicId);
        bool atomicOk = false;
        try
        {
            CardStateStore.Write(atomicId, "state.json", "{\"v\":1}");
            CardStateStore.Write(atomicId, "state.json", "{\"v\":2}");
            string main = Path.Combine(atomicDir, "state.json");
            bool current = CardStateStore.Read(atomicId, "state.json") == "{\"v\":2}";
            File.WriteAllText(main, "{bad");
            bool recoveredFromBak = CardStateStore.Read(atomicId, "state.json") == "{\"v\":1}";
            bool rejected = CardStateStore.Write(atomicId, "..\\escape.txt", "x") == false
                         && CardStateStore.Read(atomicId, "..\\escape.txt") is null;
            bool deleted = CardStateStore.Delete(atomicId, "state.json");
            bool gone = CardStateStore.Read(atomicId, "state.json") is null;
            atomicOk = current && recoveredFromBak && rejected && deleted && gone;
        }
        finally
        {
            try { if (Directory.Exists(atomicDir)) Directory.Delete(atomicDir, true); } catch { }
        }

        return atomicOk;
    }

    /// <summary>卡片契约与注册表：内置 Kind 齐全、未知 Kind 占位、默认卡片；异常收尾与原单 try 一致。</summary>
    static bool RunCardRegistryChecks()
    {
        bool cardOk = false;
        try
        {
            bool contractsOk = CheckContractsAndRegistry();
            bool cardDefaultsOk = CheckCardDefaults();
            cardOk = contractsOk && cardDefaultsOk;
        }
        catch (Exception ex)
        {
            Log.Error("卡片注册表自检异常", ex);
        }
        return cardOk;
    }

    /// <summary>
    /// 内置卡片期望的 Kind 集合（A2-12）：唯一来源 = 部署目录里的 manifest + 加载器实际返回的句柄。
    ///
    /// 为什么要改：W2-05 曾把 9 个 Kind 手写在宿主里，于是「加一张卡」要同时改插件工程、构建映射
    /// 和这份清单；漏改时清单少一项 = 断言少一项，永远绿。现在清单从构建产物读：目录名 builtin.*
    /// 是身份，manifest 的 id 用来和加载器句柄对齐，Kind 由插件模块自己声明。加卡不必再回来改这里。
    ///
    /// 返回 false 且 <paramref name="problems"/> 非空表示现场对不齐（缺 manifest / 没加载到模块 /
    /// 目录名与 id 不一致）。由调用方按失败计，不再「没清单就当通过」。
    /// </summary>
    static bool TryReadBundledKinds(out List<string> kinds, out List<string> problems)
    {
        kinds = new List<string>();
        problems = new List<string>();

        string root = CardPluginLoader.PortableRoot;
        if (!Directory.Exists(root))
        {
            problems.Add($"找不到内置卡目录: {root}");
            return false;
        }

        // 句柄说明「这次真的加载成功了谁」，manifest 说明「该加载谁」；两者按 manifest id 对齐。
        var loaded = new Dictionary<string, ICardModule>(StringComparer.OrdinalIgnoreCase);
        CardPluginLoadReport report = CardPluginLoader.LastLoadReport;
        if (report is null)
            problems.Add("插件加载报告为空（自检必须在 CardPluginLoader.LoadAll 之后运行）");
        else
        {
            foreach (CardPluginHandle handle in report.Handles)
            {
                if (handle is null || handle.Module is null) continue;
                loaded[handle.Id] = handle.Module;
            }
        }

        foreach (string dir in Directory.GetDirectories(root, "builtin.*", SearchOption.TopDirectoryOnly))
        {
            string label = Path.GetFileName(dir);
            string file = Path.Combine(dir, "manifest.json");
            if (!File.Exists(file))
            {
                problems.Add($"{label}: 缺少 manifest.json");
                continue;
            }

            // 显式 UTF-8：构建脚本按 UTF8 写，卡片名 / author 可能是中文，按系统 ANSI 读会乱码。
            ManifestVersionProbe manifest;
            try
            {
                manifest = Json.Deserialize<ManifestVersionProbe>(File.ReadAllText(file, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                problems.Add($"{label}: manifest 读取失败: {ex.Message}");
                continue;
            }

            string id = (manifest?.id ?? "").Trim();
            if (id.Length == 0)
            {
                problems.Add($"{label}: manifest 缺少 id");
                continue;
            }
            if (!string.Equals(id, label, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{label}: 目录名与 manifest id 不一致（id={id}）");
                continue;
            }

            if (!loaded.TryGetValue(id, out ICardModule module) || module is null)
            {
                problems.Add($"{id}: 没有加载到对应模块（看启动日志里的插件加载失败条目）");
                continue;
            }

            string kind = (module.Kind ?? "").Trim();
            if (kind.Length == 0)
            {
                problems.Add($"{id}: 模块 Kind 为空");
                continue;
            }

            kinds.Add(kind);
        }

        if (kinds.Count == 0 && problems.Count == 0) problems.Add("内置卡目录里没有任何 builtin.* 插件");
        return problems.Count == 0;
    }

    /// <summary>契约边界与注册表：插件 API 在 Contracts，宿主实现与归一化钩子仍在宿主程序集。</summary>
    static bool CheckContractsAndRegistry()
    {
        // 契约边界：插件 API 在 Contracts；宿主实现与配置归一化钩子仍在宿主程序集。
        bool contractsOk = string.Equals(typeof(ICardModule).Assembly.GetName().Name, "MirrorpondHUD.Contracts", StringComparison.Ordinal)
                        && typeof(CardRenderContext).Assembly == typeof(ICardModule).Assembly
                        && typeof(Settings).Assembly == typeof(ICardModule).Assembly
                        && typeof(SecretStore).Assembly == typeof(ICardModule).Assembly
                        && string.Equals(typeof(CardRegistry).Assembly.GetName().Name, "MirrorpondHUD", StringComparison.Ordinal)
                        && ConfigStore.SettingsNormalizer is not null;

        // A2-04：命名空间同名挡不住反向引用——Contracts 里再写一段 namespace MirrorpondHUD.Cards
        // 编译器不会报错，真正的边界是程序集引用。直接查 Contracts 的引用表：一旦出现宿主、UiKit
        // 或任何卡片插件，插件影子复制 / 加载顺序就会变成「Contracts 依赖宿主」的倒挂，且只在
        // 运行时炸。失败并进 contractsOk，让领域失败照既有路径输出 FAIL: 行。
        foreach (var referenced in typeof(ICardModule).Assembly.GetReferencedAssemblies())
        {
            string name = referenced.Name ?? "";
            bool forbidden = string.Equals(name, "MirrorpondHUD", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(name, "MirrorpondHUD.UiKit", StringComparison.OrdinalIgnoreCase)
                          || name.StartsWith("MirrorpondHUD.Cards.", StringComparison.OrdinalIgnoreCase);
            if (forbidden)
            {
                contractsOk = false;
                Log.Error($"契约程序集不得引用宿主/UI/卡片插件程序集，实际引用: {name}");
            }
        }

        // 注册表：内置卡片插件必须全部注册；Kind 唯一且元数据完整。
        IList<ICardModule> modules = CardRegistry.Modules;
        var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        bool metadataOk = true;
        foreach (ICardModule module in modules)
        {
            if (module is null) { metadataOk = false; continue; }
            string kind = (module.Kind ?? "").Trim();
            if (kind.Length == 0 || !kinds.Add(kind)) metadataOk = false;
            if (string.IsNullOrWhiteSpace(module.DisplayName) || string.IsNullOrWhiteSpace(module.Icon)) metadataOk = false;
        }

        // A2-12：期望集合来自「部署目录的 manifest + 实际加载到的句柄」，宿主里不再手写 Kind 清单。
        bool bundledOk = TryReadBundledKinds(out List<string> bundledKinds, out List<string> bundledProblems);
        foreach (string problem in bundledProblems)
            Log.Error($"内置卡片清单异常: {problem}");

        // 清单本身不能有重复：否则「N 个齐全」的 N 会大于实际不同的 Kind 数。
        bool kindsUnique = new HashSet<string>(bundledKinds, StringComparer.OrdinalIgnoreCase).Count == bundledKinds.Count;
        foreach (string required in bundledKinds)
            if (!kinds.Contains(required)) missing.Add(required);
        if (missing.Count > 0)
            Log.Error($"内置卡片 Kind 未注册: {string.Join("、", missing.ToArray())}");

        bool registryOk = bundledOk && kindsUnique && modules.Count >= bundledKinds.Count && missing.Count == 0 && metadataOk;

        // 未知 Kind 必须有占位模块（保留 Kind、不可交互、给出提示）。
        ICardModule missingModule = CardRegistry.Get("selftest-missing-plugin");
        string missingText = missingModule.Render(new CardRenderContext(
            new Settings(), Screenshots.DemoSnapshot(), null,
            new CardSettings { Kind = "selftest-missing-plugin" }));
        bool placeholderOk = missingModule.Kind == "selftest-missing-plugin"
                          && missingModule.DisplayName == "插件不可用"
                          && !missingModule.IsInteractive
                          && missingText.IndexOf("插件不可用", StringComparison.Ordinal) >= 0;

        // 版本纪律：9 个内置 manifest 的 version 必须与宿主程序集版本一致。
        // 以前 CardPluginLoader 只把 manifest.version 写日志、不校验，漏改是静默的。
        // 用户插件与内置版本本来就不要求一致，所以只检查 builtin.* 目录。
        bool manifestOk = CheckBundledManifestVersions();

        return contractsOk && registryOk && placeholderOk && manifestOk;
    }

    /// <summary>内置插件 manifest 版本必须与宿主一致；用户插件不参与这项检查。</summary>
    static bool CheckBundledManifestVersions()
    {
        try
        {
            string root = Path.Combine(AppContext.BaseDirectory, "plugins", "cards");
            if (!Directory.Exists(root)) return false;

            Version host = typeof(SelfTest).Assembly.GetName().Version;
            string expected = host is null ? "" : host.ToString(3);
            if (expected.Length == 0) return false;

            // A2-12：内置卡数量按部署目录里实际发布的 builtin.* 目录数算，不再写死 9。
            int builtinCount = Directory.GetDirectories(root, "builtin.*", SearchOption.TopDirectoryOnly).Length;
            if (builtinCount == 0)
            {
                Log.Error($"内置卡部署目录里没有 builtin.* 插件: {root}");
                return false;
            }

            bool builtinOk = CheckManifestVersions(root, expected, builtinCount);
            if (!builtinOk) return false;

            // 反例：用户插件目录里放一个版本不一致的 manifest，不能影响内置检查。
            return CheckUserManifestIsIgnored(expected);
        }
        catch (Exception ex)
        {
            Log.Warn($"内置插件 manifest 版本检查失败: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 只读 builtin.* 目录下的 manifest；用户插件目录不进入检查。
    /// 2.48.1：version 是卡片自己的版本（x.y.z），appVersion 才必须等于当前宿主。
    /// </summary>
    static bool CheckManifestVersions(string root, string expectedAppVersion, int minBuiltinCount, bool logMismatch = true)
    {
        if (!Directory.Exists(root)) return false;

        string[] dirs = Directory.GetDirectories(root, "builtin.*", SearchOption.TopDirectoryOnly);
        if (dirs.Length < minBuiltinCount) return false;

        foreach (string dir in dirs)
        {
            string file = Path.Combine(dir, "manifest.json");
            if (!File.Exists(file)) return false;

            var manifest = Json.Deserialize<ManifestVersionProbe>(File.ReadAllText(file));
            if (manifest is null) return false;
            if (!LooksLikeCardVersion(manifest.version))
            {
                if (logMismatch)
                    Log.Warn($"内置插件卡片版本不是 x.y.z: {file} version={(manifest.version ?? "")}");
                return false;
            }
            if (!string.Equals((manifest.appVersion ?? "").Trim(), expectedAppVersion, StringComparison.OrdinalIgnoreCase))
            {
                if (logMismatch)
                    Log.Warn($"内置插件 appVersion 不一致: {file} appVersion={(manifest.appVersion ?? "")} 期望={expectedAppVersion}");
                return false;
            }
        }
        return true;
    }

    /// <summary>卡片版本只要求三段数字；不跟宿主版本联动。</summary>
    static bool LooksLikeCardVersion(string value)
    {
        string[] parts = (value ?? "").Trim().Split('.');
        if (parts.Length != 3) return false;
        foreach (string part in parts)
        {
            if (part.Length == 0 || !int.TryParse(part, out _)) return false;
        }
        return true;
    }

    /// <summary>临时目录里同时放 builtin 与 user 插件，验证 user 的版本不参与内置检查。</summary>
    static bool CheckUserManifestIsIgnored(string expected)
    {
        string root = Path.Combine(Path.GetTempPath(), $"mhud-manifest-selftest-{Guid.NewGuid():N}");
        try
        {
            string builtinDir = Path.Combine(root, "builtin.test");
            string userDir = Path.Combine(root, "user.card");
            Directory.CreateDirectory(builtinDir);
            Directory.CreateDirectory(userDir);

            string builtinManifest = Path.Combine(builtinDir, "manifest.json");
            File.WriteAllText(builtinManifest,
                "{\"version\":\"1.0.0\",\"appVersion\":\"" + expected + "\"}");
            File.WriteAllText(Path.Combine(userDir, "manifest.json"),
                "{\"version\":\"9.9.9\",\"appVersion\":\"1.0.0\"}");

            bool userIgnored = CheckManifestVersions(root, expected, 1, false);

            // 反证：builtin 的 appVersion 写错时必须失败；这是预期负例，不写 WARN。
            File.WriteAllText(builtinManifest, "{\"version\":\"1.0.0\",\"appVersion\":\"9.9.9\"}");
            bool builtinMismatchFails = !CheckManifestVersions(root, expected, 1, false);

            return userIgnored && builtinMismatchFails;
        }
        catch (Exception ex)
        {
            Log.Warn($"用户插件 manifest 隔离检查失败: {ex.Message}");
            return false;
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); }
            catch (Exception ex) { Log.Warn($"用户插件 manifest 隔离目录清理失败: {ex.Message}"); }
        }
    }

    /// <summary>Json.Deserialize 按 public 字段绑定，与 PluginManifest 的协议保持一致。</summary>
    public sealed class ManifestVersionProbe
    {
        /// <summary>A2-12：内置卡身份；构建脚本按 manifest.id 建目录，两者用来和加载器句柄对齐。</summary>
        public string id = "";
        public string version = "";
        public string appVersion = "";
    }

    /// <summary>默认卡片布局（3 张信息文本 + 命令行 + 媒体）与 M-1 的模块自报默认卡。</summary>
    static bool CheckCardDefaults()
    {
        var defaultCards = CardModel.CreateDefaultCards();
        var defaultKinds = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool uniqueIds = true;
        foreach (CardSettings item in defaultCards)
        {
            defaultKinds.Add(item.Kind);
            if (!ids.Add(item.Id)) uniqueIds = false;
        }

        bool defaultCardsOk = defaultCards.Count == 5
                           && defaultKinds.FindAll(k => k == "infotext").Count == 3
                           && defaultKinds.Contains("command") && defaultKinds.Contains("media")
                           && CardModel.CountInteractive(defaultCards) == 1
                           && uniqueIds;

        // M-1：默认卡必须全部来自 ICardDefaultProvider，且模板只在插件里有一份。
        bool providersOk = true;
        int providerCount = 0;
        foreach (ICardModule module in CardRegistry.Modules)
        {
            var provider = module as ICardDefaultProvider;
            if (provider is null) continue;

            providerCount++;
            IList<CardSettings> cards = provider.CreateDefaults();
            if (cards is null || cards.Count == 0) { providersOk = false; continue; }
            foreach (CardSettings item in cards)
            {
                if (item is null || string.IsNullOrWhiteSpace(item.Kind)) providersOk = false;
            }
        }

        bool templatesOk = false;
        var infoProvider = CardRegistry.Get("infotext") as ICardDefaultProvider;
        if (infoProvider is not null)
        {
            IList<CardSettings> infoCards = infoProvider.CreateDefaults();
            templatesOk = infoCards is not null && infoCards.Count == 3
                       && infoCards[0].Content.IndexOf("{cpu", StringComparison.Ordinal) >= 0
                       && infoCards[1].Content.IndexOf("{time", StringComparison.Ordinal) >= 0
                       && infoCards[2].Content.IndexOf("{keys", StringComparison.Ordinal) >= 0;
        }

        return defaultCardsOk && providersOk && templatesOk && providerCount >= 3;
    }

    /// <summary>通用插件自检：遍历实现 ICardSelfTest 的模块；结论写进自检输出。</summary>
    static bool RunPluginSelfTestChecks(StringBuilder sb)
    {
        bool pluginSelfTestOk = false;
        try
        {
            // 通用插件自检：宿主不认具体卡片类型，遍历实现 ICardSelfTest 的模块。
            var failuresText = new List<string>();
            int tested = 0;
            foreach (ICardModule module in CardRegistry.Modules)
            {
                var selfTest = module as ICardSelfTest;
                if (selfTest is null) continue;
                tested++;
                try
                {
                    string result = selfTest.RunSelfTest();
                    if (!string.IsNullOrWhiteSpace(result))
                        failuresText.Add($"{module.Kind}: {result}");
                }
                catch (Exception ex)
                {
                    failuresText.Add($"{module.Kind}: {ex.Message}");
                }
            }
            pluginSelfTestOk = tested >= 6 && failuresText.Count == 0;
            string pluginSelfTestText = $"{tested} 个模块自检通过 / {failuresText.Count} 个失败";
            if (failuresText.Count > 0)
                pluginSelfTestText += $"（{string.Join("；", failuresText.ToArray())}）";
            Fix(sb, "插件自检", pluginSelfTestText);
        }
        catch (Exception ex)
        {
            Log.Error("插件自检异常", ex);
        }
        return pluginSelfTestOk;
    }

    /// <summary>字符串加密：DPAPI 往返，明文不落盘（SecretStore 在契约程序集）。</summary>
    static bool RunSecretStoreChecks()
    {
        bool secretOk = false;
        try
        {
            // 字符串加密：DPAPI 往返；明文不落盘（SecretStore 在契约程序集，插件与宿主共用）。
            const string secret = "sk-selftest-0123456789";
            string stored = SecretStore.Protect(secret);
            // C-14：Protect 失败返回 null，自检必须先判空再访问成员。
            secretOk = !string.IsNullOrEmpty(stored)
                    && SecretStore.IsProtected(stored)
                    && stored.StartsWith(SecretStore.Prefix, StringComparison.Ordinal)
                    && SecretStore.TryUnprotect(stored, out var plain)
                    && plain == secret
                    && !SecretStore.IsProtected(secret);
        }
        catch (Exception ex)
        {
            Log.Error("Key 加密自检异常", ex);
        }
        return secretOk;
    }

    /// <summary>渲染上下文：共享变量表按帧复用、宿主透传与模块刷新节奏。</summary>
    static bool RunRenderContextChecks()
    {
        bool renderOk = false;
        try
        {
            // 渲染上下文：一帧一份变量表（同一个字典实例被复用）+ 富内容宿主透传 + 模块刷新节奏。
            var shared = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { { "cpu", 23.44 } };
            var config = new CardSettings { Id = "selftest-context", Kind = "infotext", Preset = "metrics" };
            var host = new TestCardHost { Config = config };
            var context = new CardRenderContext(new Settings(), Screenshots.DemoSnapshot(), null, config, shared, host);
            bool sharedUsed = ReferenceEquals(context.Variables, shared)
                           && context.Render("CPU {cpu:0.0}%") == "CPU 23.4%";
            bool hostPassed = ReferenceEquals(context.Host, host);
            bool cadenceOk = true;
            foreach (ICardModule module in CardRegistry.Modules)
            {
                if (module is null) { cadenceOk = false; continue; }
                if (module.RefreshIntervalMs(new CardSettings { Kind = module.Kind }) < 0) cadenceOk = false;
            }
            renderOk = sharedUsed && hostPassed && cadenceOk;
        }
        catch (Exception ex)
        {
            Log.Error("渲染上下文自检异常", ex);
        }
        return renderOk;
    }

    /// <summary>
    /// --perf-settings 的纯逻辑自检（报告 §7.2 批次 E）：
    /// 参数解析三态、立即模式识别、报告路径校验、p50/p95/&gt;20ms 统计与格式化，
    /// 以及「非 perf 模式 Begin 直接返回 0、Report 为 null」的零开销契约。
    /// </summary>
    static bool RunSettingsProbeChecks()
    {
        string tempDir = null;
        try
        {
            // 参数解析：分离式 / 等号式 / 参数不存在 / 缺值 / 把下一个选项当路径。
            bool separate = SettingsProbe.TryParseArguments(
                                new[] { "--perf-settings", "perf.txt" }, out string separatePath, out string separateError)
                            && separatePath == "perf.txt" && separateError is null;
            bool equals = SettingsProbe.TryParseArguments(
                              new[] { "--perf-settings=reports/perf.md" }, out string equalsPath, out _)
                          && equalsPath == "reports/perf.md";
            bool absent = !SettingsProbe.TryParseArguments(new[] { "--perf", "12" }, out _, out string absentError)
                          && absentError is null;
            bool missing = !SettingsProbe.TryParseArguments(new[] { "--perf-settings" }, out _, out string missingError)
                           && missingError is not null;
            bool nextOption = !SettingsProbe.TryParseArguments(
                                  new[] { "--perf-settings", "--visible" }, out _, out string optionError)
                              && optionError is not null;

            // 已有实例必须按验证命令退出 2：HasImmediateMode 认出 --perf-settings，但 --perf 不算。
            bool immediate = CommandLineMode.HasImmediateMode(new[] { "--perf-settings", "x.txt" })
                             && !CommandLineMode.HasImmediateMode(new[] { "--perf", "12" });

            // 路径校验：空 / 下一个选项 / 目录都非法；无扩展名补 .txt，目录自动创建。
            bool rejectEmpty = !SettingsProbe.TryResolveOutputPath("  ", out _, out _);
            bool rejectOption = !SettingsProbe.TryResolveOutputPath("--minimized", out _, out _);

            tempDir = Path.Combine(Path.GetTempPath(), "mhud-selftest-perf-" + Guid.NewGuid().ToString("N"));
            string barePath = Path.Combine(tempDir, "probe");
            bool resolvedOk = SettingsProbe.TryResolveOutputPath(barePath, out string resolvedPath, out string resolveError)
                              && resolveError is null
                              && string.Equals(Path.GetExtension(resolvedPath), ".txt", StringComparison.OrdinalIgnoreCase)
                              && Directory.Exists(tempDir);

            string dirWithExtension = Path.Combine(tempDir, "report.txt");
            Directory.CreateDirectory(dirWithExtension);
            bool rejectDirectory = !SettingsProbe.TryResolveOutputPath(dirWithExtension, out _, out string directoryError)
                                   && directoryError is not null;

            // 统计：3 个样本验证 >20ms 与百分位；1..20 验证 nearest-rank；空样本全 0。
            SettingsPerf.DurationStats stats = SettingsPerf.Summarize(new double[] { 5, 25, 50 });
            bool statsOk = stats.Count == 3 && stats.P50 == 25 && stats.P95 == 50 && stats.Max == 50
                           && stats.Over20 == 2 && Math.Abs(stats.Total - 80) < 0.001;

            var twenty = new double[20];
            for (int i = 0; i < twenty.Length; i++) twenty[i] = i + 1;
            SettingsPerf.DurationStats ordered = SettingsPerf.Summarize(twenty);
            bool percentileOk = ordered.P50 == 10 && ordered.P95 == 19 && ordered.Over20 == 0;
            bool emptyOk = SettingsPerf.Summarize(Array.Empty<double>()).Count == 0
                           && SettingsPerf.Summarize(null).Count == 0;

            string frameLine = SettingsPerf.FormatSummary("帧", stats);
            bool formatOk = frameLine.Contains("p50=25.0ms") && frameLine.Contains("p95=50.0ms")
                            && frameLine.Contains(">20ms=2") && frameLine.Contains("66.7%");
            string sectionLine = SettingsPerf.FormatSection("构造", stats);
            bool sectionOk = sectionLine.Contains("总=80.0ms") && sectionLine.Contains("平均=26.7ms");

            // 非 perf 模式零开销：Begin 不返回令牌、Report 为 null、不创建统计容器。
            bool disabledOk = !SettingsPerf.Enabled
                              && SettingsPerf.Begin(SettingsPerf.Stages.LoadUi) == 0
                              && SettingsPerf.Report() is null;

            bool ok = separate && equals && absent && missing && nextOption && immediate
                      && rejectEmpty && rejectOption && resolvedOk && rejectDirectory
                      && statsOk && percentileOk && emptyOk && formatOk && sectionOk && disabledOk;
            if (!ok)
            {
                // 只输出 FAIL 行说不清是哪个细分断了：把每一段的真假写进日志，修复时不用靠猜。
                Log.Warn($"--perf-settings 自检细分失败: 解析={separate}/{equals}/{absent}/{missing}/{nextOption} "
                         + $"立即模式={immediate} 路径={rejectEmpty}/{rejectOption}/{resolvedOk}/{rejectDirectory} "
                         + $"统计={statsOk}/{percentileOk}/{emptyOk} 格式化={formatOk}/{sectionOk} 零开销={disabledOk}");
            }
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("--perf-settings 自检异常", ex);
            return false;
        }
        finally
        {
            if (tempDir is not null)
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
                catch (Exception ex) { Log.Warn($"清理 --perf-settings 自检临时目录失败: {ex.Message}"); }
            }
        }
    }

    /// <summary>
    /// C10：弹窗外观必须自动跟随外观包与明暗，调用点不需要逐个传样式。
    /// 覆盖：现代亮 / 暗与终末地暗的调色板映射（含需求 16 的黑按钮 / 灰按钮）、
    /// owner=null 时不丢显式样式、应用级 provider 在 owner=null 时生效、
    /// 窗口级 provider 优先于显式样式、全都取不到时回落中性并可被 IsNeutral 识别。
    /// </summary>
    static bool RunDialogAppearanceChecks()
    {
        object previousProvider = null;
        bool hadPreviousProvider = false;
        try
        {
            // 宿主必须在第一个弹窗之前就注册 provider（早于配置读取）。
            Application app = Application.Current;
            bool registered = app?.TryFindResource(HudDialog.ThemeProviderKey) is Func<StyleSettings>;
            // 配置还没读到时也要给出可读外观（现代包亮色），不能黑字黑底。
            StyleSettings early = App.BuildDialogStyle(null);
            // 立即模式（自检 / 截图）跑在 ConfigStore.Load 之前，此刻应用级 provider 走的就是
            // 「设置尚未加载」分支：直接调用它，验证真实启动早期的取值而不是只测构造函数。
            StyleSettings liveProvider = (app?.TryFindResource(HudDialog.ThemeProviderKey) as Func<StyleSettings>)?.Invoke();

            // Settings.Behavior 默认 = 现代包 + 暗色，这里显式传明暗固定断言。
            var modern = new Settings();
            var endfield = new Settings();
            endfield.Behavior.SettingsAppearanceId = "endfield";
            StyleSettings modernLight = App.BuildDialogStyle(modern, darkOverride: false);
            StyleSettings modernDark = App.BuildDialogStyle(modern, darkOverride: true);
            StyleSettings endfieldLight = App.BuildDialogStyle(endfield, darkOverride: false);
            StyleSettings endfieldDark = App.BuildDialogStyle(endfield, darkOverride: true);

            bool paletteOk = modernLight is not null && modernDark is not null
                             && endfieldLight is not null && endfieldDark is not null
                             // 现代亮：白底 + 黑按钮（需求 16）。
                             && modernLight.Background == "#FFFFFF" && modernLight.Foreground == "#1D1D1F"
                             && modernLight.Accent == "#1D1D1F" && modernLight.Danger == "#D70015"
                             && modernLight.Border == "#E5E5EA" && modernLight.Panel == "#F5F5F7"
                             // 现代暗：黑底 + 灰按钮（需求 16）。
                             && modernDark.Background == "#000000" && modernDark.Foreground == "#F5F5F7"
                             && modernDark.Accent == "#3A3A3C" && modernDark.Danger == "#FF453A"
                             && modernDark.Border == "#38383A" && modernDark.Panel == "#1C1C1E"
                             // 终末地：黑底 + 信号黄按钮，危险色是自家的 #FF6B5E。
                             && endfieldDark.Background == "#0A0C0D" && endfieldDark.Accent == "#F2E900"
                             && endfieldDark.Danger == "#FF6B5E" && endfieldLight.Background == "#F2F2EC"
                             && !string.IsNullOrEmpty(modernLight.FontFamily)
                             && modernLight.FontFamily == modernDark.FontFamily;

            HudDialogTheme lightTheme = HudDialogTheme.Resolve(modernLight, dark: false);
            HudDialogTheme darkTheme = HudDialogTheme.Resolve(modernDark, dark: true);
            bool themeOk = !lightTheme.IsNeutral && !darkTheme.IsNeutral
                           && Hex(lightTheme.Surface) == "#FFFFFF" && Hex(lightTheme.AccentColor) == "#1D1D1F"
                           && Hex(lightTheme.AccentInk) == "#FFFFFF" && Hex(lightTheme.DangerColor) == "#D70015"
                           && Hex(darkTheme.Surface) == "#000000" && Hex(darkTheme.AccentColor) == "#3A3A3C"
                           && Hex(darkTheme.AccentInk) == "#FFFFFF" && lightTheme.Font is not null;

            // 1) 直接回归点：owner=null 时过去会把调用方的显式样式一起丢掉。
            bool explicitKept = ReferenceEquals(HudDialogTheme.ForOwner(owned: false, modernLight, dark: false, null), modernLight);

            // 2) 应用级 provider 接管 owner=null 的弹窗。
            if (app is not null)
            {
                hadPreviousProvider = app.Resources.Contains(HudDialog.ThemeProviderKey);
                previousProvider = hadPreviousProvider ? app.Resources[HudDialog.ThemeProviderKey] : null;
                StyleSettings provided = endfieldLight;
                app.Resources[HudDialog.ThemeProviderKey] = new Func<StyleSettings>(() => provided);
            }
            bool appProviderOk = app is null
                || ReferenceEquals(HudDialogTheme.ForOwner(false, null, false, null), endfieldLight);

            // 3) 设置窗这类窗口级 provider 优先于调用方显式样式。
            bool windowOk = false;
            var ownerWindow = new Window();
            try
            {
                ownerWindow.Resources[HudDialog.ThemeProviderKey] = new Func<StyleSettings>(() => modernDark);
                windowOk = ReferenceEquals(HudDialogTheme.ForOwner(true, modernLight, false, ownerWindow), modernDark);
            }
            finally
            {
                ownerWindow.Close();
            }

            // 4) 全链路都取不到时回落中性黑白，并且必须能被 IsNeutral 认出来（而不是静默换色）。
            if (app is not null) app.Resources.Remove(HudDialog.ThemeProviderKey);
            bool neutralOk = HudDialogTheme.ForOwner(false, null, false, null) is null
                             && HudDialogTheme.Resolve(null, false).IsNeutral;

            bool ok = registered && early is not null && early.Background == "#FFFFFF"
                      && liveProvider is not null && liveProvider.Background == "#FFFFFF"
                      && liveProvider.Accent == "#1D1D1F"
                      && paletteOk && themeOk && explicitKept && appProviderOk && windowOk && neutralOk;

            // 实测值进日志：报告里的数字必须是跑出来的，不能凭外观包源码抄。
            Log.Info($"对话框外观实测  早期(设置未加载) 底={liveProvider?.Background} 按钮={liveProvider?.Accent} 字={liveProvider?.Foreground}  " +
                     $"现代亮 底={modernLight?.Background} 按钮={modernLight?.Accent} 危险={modernLight?.Danger} 线={modernLight?.Border}  " +
                     $"现代暗 底={modernDark?.Background} 按钮={modernDark?.Accent} 危险={modernDark?.Danger} 线={modernDark?.Border}  " +
                     $"终末地暗 底={endfieldDark?.Background} 按钮={endfieldDark?.Accent} 危险={endfieldDark?.Danger}  " +
                     $"解析 现代亮 surface={Hex(lightTheme.Surface)} 危险={Hex(lightTheme.DangerColor)} 中性={lightTheme.IsNeutral}");
            if (!ok)
            {
                Log.Warn($"对话框外观自检失败详情：registered={registered} early={early?.Background ?? "null"} " +
                         $"palette={paletteOk} theme={themeOk} explicit={explicitKept} appProvider={appProviderOk} " +
                         $"window={windowOk} neutral={neutralOk}");
            }
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("对话框外观自检异常", ex);
            return false;
        }
        finally
        {
            Application app = Application.Current;
            if (app is not null)
            {
                if (hadPreviousProvider) app.Resources[HudDialog.ThemeProviderKey] = previousProvider;
                else app.Resources.Remove(HudDialog.ThemeProviderKey);
            }
        }
    }

    /// <summary>
    /// C6.2–C6.4 自由布局模型：换算往返 / 吸附 / 间距 / 回收幂等 / 环境前置。
    /// 纯函数用内存假屏断言，环境部分只要求「至少一台显示器且缩放可用」，
    /// 不依赖真实多屏——混合 DPI 只能在真机截图里验收（设计 §11.3）。
    /// </summary>
    static bool RunFreeLayoutChecks()
    {
        try
        {
            var screen = new ScreenInfo
            {
                Index = 0,
                DeviceName = "SELFTEST",
                Primary = true,
                Width = 1920,
                Height = 1080,
                WorkWidth = 1920,
                WorkHeight = 1040,
                ScaleX = 1.0,
                ScaleY = 1.0
            };

            // 1) 物理 / DIP 往返（含负坐标，允许 1px 舍入误差）。
            var placement = new CardPlacement { MonitorDevice = screen.DeviceName, X = -320, Y = 96 };
            var (windowX, windowY) = FreeLayoutModel.BodyToWindow(placement, screen, 10, 10);
            var (bodyX, bodyY) = FreeLayoutModel.WindowToBody(windowX, windowY, screen, 10, 10);
            bool roundTripOk = Math.Abs(bodyX - placement.X) <= 1 && Math.Abs(bodyY - placement.Y) <= 1
                               && FreeLayoutModel.BodyToWindow(placement, screen, 10, 10) == (windowX, windowY);

            // 2) 网格吸附：算例 1 的本体 (70,90) 必须吸到 (72,96)，并夹住负坐标。
            var metrics = FreeLayoutModel.GridMetrics.For(screen, Settings.GridDensityNormal, 320, 200);
            var (k, i) = FreeLayoutModel.SnapToGrid(70, 90, metrics);
            bool snapOk = metrics.Columns == 80
                          && FreeLayoutModel.GridToPhysical(k, metrics.OriginX, metrics.Step) == 72
                          && FreeLayoutModel.GridToPhysical(i, metrics.OriginY, metrics.Step) == 96
                          && FreeLayoutModel.SnapToGrid(-500, -500, metrics) == (0, 0);

            // 3) 最小间距：差 1 整格合法，差 23px 非法。
            var others = new List<FreeLayoutModel.CardRect> { new("a", 0, 0, 320, 200) };
            int step = (int)Math.Round(metrics.Step);
            bool gapOk = FreeLayoutModel.CanPlace(0, 200 + step, 320, 200, others, "b", step)
                         && !FreeLayoutModel.CanPlace(0, 200 + step - 1, 320, 200, others, "b", step);

            // 4) 回收：屏外必回收；夹回工作区后必须稳定（幂等），否则每次应用都会重复回收。
            bool offscreen = FreeLayoutModel.ShouldReclaim(2400, 300, 320, 200, screen, out _);
            var (clampedX, clampedY) = FreeLayoutModel.ClampIntoWorkArea(2400, 300, 320, 200, screen, 0);
            bool idempotent = !FreeLayoutModel.ShouldReclaim(clampedX, clampedY, 320, 200, screen, out _);
            bool reclaimOk = offscreen && idempotent && clampedX == 1600 && clampedY == 300;

            // 5) P1：自由布局下迟到调用（OnSourceInitialized / DpiChanged）不得再写锚点；
            //    冷启动必须按叠放播种，运行中从非自由切自由才按窗口实际位置播种。
            bool anchorOk = OverlayWindow.ShouldApplyAnchor(Settings.LayoutModeVertical)
                            && OverlayWindow.ShouldApplyAnchor(Settings.LayoutModeHorizontal)
                            && !OverlayWindow.ShouldApplyAnchor(Settings.LayoutModeFree);
            bool seedSourceOk = !FreeLayoutHost.SeedFromWindows(false, null)
                                && FreeLayoutHost.SeedFromWindows(false, Settings.LayoutModeVertical)
                                && FreeLayoutHost.SeedFromWindows(false, Settings.LayoutModeHorizontal)
                                && !FreeLayoutHost.SeedFromWindows(true, Settings.LayoutModeFree);

            // 6) 环境：真实屏枚举必须至少一台且缩放可用（PerMonitorV2 下 ScaleX 缺省 1.0）。
            IList<ScreenInfo> screens = ScreenGeometry.All;
            bool screensOk = screens.Count > 0;
            var names = new StringBuilder();
            foreach (ScreenInfo real in screens)
            {
                if (!screensOk) break;
                screensOk = real is not null && real.ScaleX > 0 && real.ScaleY > 0 && real.WorkWidth > 0;
                if (names.Length > 0) names.Append(" | ");
                names.Append($"{real?.DeviceName} {real?.WorkWidth}x{real?.WorkHeight}@{real?.ScaleX:0.##}");
            }

            bool ok = roundTripOk && snapOk && gapOk && reclaimOk && anchorOk && seedSourceOk && screensOk;
            if (!ok)
            {
                Log.Warn($"自由布局模型自检失败详情：往返={roundTripOk} 吸附={snapOk} 间距={gapOk} 回收={reclaimOk} 锚点={anchorOk} 播种来源={seedSourceOk} 比较={screensOk}");
            }
            Log.Info($"自由布局模型实测：屏={names}；吸附 step={metrics.Step:0.###} 列={metrics.Columns}；回收幂等={idempotent}");
            return ok;
        }
        catch (Exception ex)
        {
            Log.Error("自由布局模型自检异常", ex);
            return false;
        }
    }

    /// <summary>颜色 → #RRGGBB，用于自检断言失败时能直接和外观包里的十六进制对照。</summary>
    static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>集中输出逻辑自检结论；输出顺序与拆分前完全一致。</summary>
    static void ReportUnitChecks(StringBuilder sb, UnitCheckResults results)
    {
        Fix(sb, "逻辑自检", string.Format(
            "模板={0} 未知占位符={1} 折叠={2} 阈值内展开={3} 配置读写={4} 卡片模块={5} 键名={6} 按键长度={7} 超长截断={8} 状态存储={9} 渲染节流={10} 毛玻璃策略={11} G1 折射={12}",
            results.TemplateOk ? "OK" : "FAIL",
            results.UnknownOk ? "OK" : "FAIL",
            results.CollapseOk ? "OK" : "FAIL",
            results.ThresholdOk ? "OK" : "FAIL",
            results.ConfigOk ? "OK" : "FAIL",
            results.CardOk ? "OK" : "FAIL",
            results.KeyNameOk ? "OK" : "FAIL",
            results.KeyLimitOk ? "OK" : "FAIL",
            results.KeyOverflowOk ? "OK" : "FAIL",
            results.StateStoreOk ? "OK" : "FAIL",
            results.RenderOk ? "OK" : "FAIL",
            results.GlassPolicyOk ? "OK" : "FAIL",
            results.GlassLensOk ? "OK" : "FAIL"));

        Fix(sb, "外观令牌", results.ThemeOk ? "OK（派生值 = 旧 alpha 常量，非法值回落而不是变白）" : "FAIL");
        Fix(sb, "文本布局", results.TextLayoutOk
            ? "OK（行数 → 期望高度；固定宽度 / 工作区上限收紧；隐藏字符清理；换行计数；排版缓存失效；布局文本回落）" : "FAIL");
        Fix(sb, "配置修复", results.ConfigRepairOk
            ? "OK（null 判空 / 损坏标记 / 旧 Schema 按损坏 / 未来版本只读 / 未知 Kind 保留 / 状态 .bak 回退）" : "FAIL");
        Fix(sb, "主题文件", results.ThemeFileOk ? "OK（导出 → 解析 → 套用 → 再导出一致，数字透明度按前景派生，外观区间取 Normalize 上限也一致）" : "FAIL");
        Fix(sb, "主题文件校验", results.ThemeRejectOk ? "OK（高版本 / 坏颜色 / 越界 / 缺 appearance 均拒绝，坏文件不动当前设置）" : "FAIL");
        Fix(sb, "内置主题", results.ThemeCatalogOk ? "OK（已编进程序集并全部解析）" : "FAIL");
        Fix(sb, "设置副本", results.CloneGuardOk ? "OK（克隆失败返回 null + 原因，不退回默认值）" : "FAIL");
        Fix(sb, "设置搜索与草稿撤销", results.SettingsExperienceOk ? "OK（整行与热键搜索、定位、撤销分支、单项及未失焦恢复）" : "FAIL");
        Fix(sb, "卡片布局夹取", results.CardLayoutOk
            ? "OK（落点=松手位置；拖到底/顶/左右与整叠超高都在拖动中受限；DPI 往返无双重缩放）" : "FAIL");
        Fix(sb, "交互卡唯一", results.SingleInteractiveOk ? "OK（默认一张；第二张会被设置页 / 校验拦住）" : "FAIL");
        Fix(sb, "共享控件", results.WidgetsOk ? "OK（CardList 空态/计数/选中；CardStatus 忙碌/进度/错误）" : "FAIL");
        Fix(sb, "共享控件（交互）", results.Widgets2Ok ? "OK（Header 按钮可点；Input 提交；DropOverlay 显隐）" : "FAIL");
        Fix(sb, "表单控件", results.FormControlsOk ? "OK（Slider / Toggle / Select / Number / Color / Segmented / Form）" : "FAIL");
        Fix(sb, "数据控件", results.DataControlsOk ? "OK（Table 排序 / 选中 / 空态；Badge / Tag / Metric / Gauge / Ring）" : "FAIL");
        Fix(sb, "图表 / 树 / 时间线", results.ChartControlsOk ? "OK（Sparkline / Line / Bar / Tree / Timeline 离屏渲染）" : "FAIL");
        Fix(sb, "浮层 / 交互控件", results.OverlayControlsOk ? "OK（Modal / Dialog / Popover / Tooltip / ContextMenu / Toast）" : "FAIL");
        Fix(sb, "图标字体", results.IconFontOk ? "OK（Lucide 码位 / 查询 / CardIcon 渲染）" : "FAIL");
        Fix(sb, "渲染上下文", results.ContextHostOk ? "OK（富内容创建上下文透传 ICardHost）" : "FAIL");
        Fix(sb, "Key 加密", results.SecretOk ? "OK（DPAPI 往返；明文不落盘）" : "FAIL");
        Fix(sb, "卡片注册", results.CardOk ? $"OK（{CardRegistry.Modules.Count} 个卡片 Kind 已注册；清单取自部署目录 manifest；卡片版本独立；契约在 Contracts；未知 Kind 占位）" : "FAIL");
        Fix(sb, "Shell / 拖出", results.ShellOk ? "OK（图标缓存一致；空输入安全）" : "FAIL");
        Fix(sb, "设置窗探针", results.SettingsProbeOk
            ? "OK（--perf-settings 参数三态 / 立即模式识别 / 路径校验 / p50·p95·>20ms 统计与格式化；非 perf 模式零令牌）" : "FAIL");
        Fix(sb, "对话框外观", results.DialogAppearanceOk
            ? "OK（现代亮 白底/黑按钮 #1D1D1F、现代暗 黑底/灰按钮 #3A3A3C、终末地暗 #0A0C0D/#F2E900；owner=null 不再丢显式样式；窗口级优先；取不到才中性）" : "FAIL");
        Fix(sb, "自由布局模型", results.FreeLayoutOk
            ? "OK（物理/DIP 往返；网格吸附与夹取；1 整格间距；屏外回收幂等；工作区可见性；当前至少一台显示器）" : "FAIL");
    }

    /// <summary>RunUnitChecks 的领域结果。每个领域失败各自计数，退出码 = 失败领域数（C-15）。</summary>
    sealed class UnitCheckResults
    {
        public bool TemplateOk;
        public bool UnknownOk;
        public bool CollapseOk;
        public bool ThresholdOk;
        public bool ConfigOk;
        public bool ConfigRepairOk;
        public bool CardOk;
        public bool KeyNameOk;
        public bool KeyLimitOk;
        public bool KeyOverflowOk;
        public bool SecretOk;
        public bool StateStoreOk;
        public bool RenderOk;
        public bool ThemeOk;
        public bool TextLayoutOk;
        public bool GlassPolicyOk;
        public bool GlassLensOk;
        public bool ThemeFileOk;
        public bool ThemeRejectOk;
        public bool ThemeCatalogOk;
        public bool CloneGuardOk;
        public bool CardLayoutOk;
        public bool SingleInteractiveOk;
        public bool WidgetsOk;
        public bool Widgets2Ok;
        public bool FormControlsOk;
        public bool DataControlsOk;
        public bool ChartControlsOk;
        public bool OverlayControlsOk;
        public bool IconFontOk;
        public bool ContextHostOk;
        public bool ShellOk;
        public bool PluginSelfTestOk;
        public bool SettingsProbeOk;
        public bool SettingsExperienceOk;
        public bool DialogAppearanceOk;
        public bool FreeLayoutOk;

        /// <summary>报告文案用：领域名与结果一一对应，新增领域时只改这里一处。</summary>
        IEnumerable<KeyValuePair<string, bool>> Domains()
        {
            yield return new KeyValuePair<string, bool>("模板", TemplateOk);
            yield return new KeyValuePair<string, bool>("未知占位符", UnknownOk);
            yield return new KeyValuePair<string, bool>("折叠", CollapseOk);
            yield return new KeyValuePair<string, bool>("阈值内展开", ThresholdOk);
            yield return new KeyValuePair<string, bool>("配置读写", ConfigOk);
            yield return new KeyValuePair<string, bool>("配置修复", ConfigRepairOk);
            yield return new KeyValuePair<string, bool>("卡片模块", CardOk);
            yield return new KeyValuePair<string, bool>("键名", KeyNameOk);
            yield return new KeyValuePair<string, bool>("按键长度", KeyLimitOk);
            yield return new KeyValuePair<string, bool>("超长截断", KeyOverflowOk);
            yield return new KeyValuePair<string, bool>("Key 加密", SecretOk);
            yield return new KeyValuePair<string, bool>("状态存储", StateStoreOk);
            yield return new KeyValuePair<string, bool>("渲染节流", RenderOk);
            yield return new KeyValuePair<string, bool>("外观令牌", ThemeOk);
            yield return new KeyValuePair<string, bool>("文本布局", TextLayoutOk);
            yield return new KeyValuePair<string, bool>("毛玻璃策略", GlassPolicyOk);
            yield return new KeyValuePair<string, bool>("G1 边缘折射", GlassLensOk);
            yield return new KeyValuePair<string, bool>("主题文件", ThemeFileOk);
            yield return new KeyValuePair<string, bool>("主题文件校验", ThemeRejectOk);
            yield return new KeyValuePair<string, bool>("内置主题", ThemeCatalogOk);
            yield return new KeyValuePair<string, bool>("设置副本", CloneGuardOk);
            yield return new KeyValuePair<string, bool>("卡片布局夹取", CardLayoutOk);
            yield return new KeyValuePair<string, bool>("交互卡唯一", SingleInteractiveOk);
            yield return new KeyValuePair<string, bool>("共享控件", WidgetsOk);
            yield return new KeyValuePair<string, bool>("共享控件（交互）", Widgets2Ok);
            yield return new KeyValuePair<string, bool>("表单控件", FormControlsOk);
            yield return new KeyValuePair<string, bool>("数据控件", DataControlsOk);
            yield return new KeyValuePair<string, bool>("图表 / 树 / 时间线", ChartControlsOk);
            yield return new KeyValuePair<string, bool>("浮层 / 交互控件", OverlayControlsOk);
            yield return new KeyValuePair<string, bool>("图标字体", IconFontOk);
            yield return new KeyValuePair<string, bool>("渲染上下文", ContextHostOk);
            yield return new KeyValuePair<string, bool>("Shell / 拖出", ShellOk);
            yield return new KeyValuePair<string, bool>("插件自检", PluginSelfTestOk);
            yield return new KeyValuePair<string, bool>("设置窗探针", SettingsProbeOk);
            yield return new KeyValuePair<string, bool>("设置搜索与草稿撤销", SettingsExperienceOk);
            yield return new KeyValuePair<string, bool>("对话框外观", DialogAppearanceOk);
            yield return new KeyValuePair<string, bool>("自由布局模型", FreeLayoutOk);
        }

        /// <summary>失败领域数；退出码直接用它。</summary>
        public int Failures()
        {
            int count = 0;
            foreach (KeyValuePair<string, bool> domain in Domains())
                if (!domain.Value) count++;
            return count;
        }

        /// <summary>逐条打印 FAIL，便于从日志直接定位失败领域（C-15）。</summary>
        public void AppendFailureLines(StringBuilder sb)
        {
            foreach (KeyValuePair<string, bool> domain in Domains())
                if (!domain.Value) sb.Append("FAIL: ").Append(domain.Key).AppendLine();
        }
    }


    static bool RegisterIfSet(HotkeyManager hotkeys, string action, string combination)
    {
        if (string.IsNullOrWhiteSpace(combination)) return true;   // 未设置也算正常
        return hotkeys.Register(action, combination);
    }

    static string CommandHotkey(Settings settings)
    {
        if (settings is null || settings.Cards is null) return "";
        foreach (CardSettings card in settings.Cards)
            if (card is not null && string.Equals(card.Kind, "command", StringComparison.OrdinalIgnoreCase))
                return card.Hotkey ?? "";
        return "";
    }

    static string Show(string combination, bool ok)
    {
        if (string.IsNullOrWhiteSpace(combination)) return "(未设置)=OFF";
        return $"{combination}={(ok ? "OK" : "占用")}";
    }

    static void Fix(StringBuilder sb, string key, string value) => sb.Append(key).Append(": ").Append(value).AppendLine();

    static string F(double v)
    {
        if (double.IsNaN(v)) return "n/a";
        return v.ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>自检用的假宿主：状态放内存，不读写磁盘。</summary>
    sealed class TestCardHost : ICardHost
    {
        readonly Dictionary<string, string> _state = new();

        public CardSettings Config { get; set; }
        public string StateDirectory => "";

        public string LastWrittenState { get; private set; }

        public string ReadState(string fileName) => _state.TryGetValue(fileName ?? "", out var value) ? value : null;

        public bool WriteState(string fileName, string text)
        {
            LastWrittenState = text;
            _state[fileName ?? ""] = text ?? "";
            return true;
        }

        public bool DeleteState(string fileName) => _state.Remove(fileName ?? "");

        public void RequestRender() { }
        public void RequestLayout() { }
        public bool SaveSettings() => true;
        public void RefreshContentSignature() { }
        public ICardShellService Shell => null;
    }
}
