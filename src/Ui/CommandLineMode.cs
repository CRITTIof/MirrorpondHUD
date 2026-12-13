using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 命令行模式（--screenshot* / --selftest / --perf-settings / --smoke）的解析与执行。
/// App.OnStartup 只留启动顺序与退出收尾，这里集中处理「跑完即退出」和「定时退出」两类参数。
///
/// 行为契约（与原先内联在 App 里逐字一致）：
/// - 截图 / 自检 / 性能探针在插件加载之后、配置读取之前执行，仍位于 App 的启动 try 内，
///   未捕获异常走同一条初始化失败路径（记录 + 提示 + Shutdown(1)）。
/// - 分支顺序固定为 cards → overlay → settings → widgets → selftest → perf-settings，退出码原样带回。
/// - --smoke 不立即退出：摘掉自己的参数、改写 --smoke-visible / --minimized，
///   再由 DispatcherTimer 到点调用宿主传入的 shutdown(0)。
/// - 参数非法时的回退：--smoke 的秒数解析失败按 6 秒；未知参数原样留给 OverlayController。
/// </summary>
internal static class CommandLineMode
{
    /// <summary>
    /// 是否包含“跑完即退出”的参数（--selftest / --screenshot* / --perf-settings）。
    /// App 在单实例检查里用它区分“普通第二实例”与“验证命令”，后者不能静默返回 0。
    /// </summary>
    internal static bool HasImmediateMode(IEnumerable<string> args)
    {
        if (args is null) return false;
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--selftest", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--perf-settings", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 尝试执行「跑完即退出」的模式。命中时 exitCode 为进程退出码并由调用方 Shutdown；
    /// 未命中返回 false，调用方继续正常启动。
    /// </summary>
    internal static bool TryRunImmediate(List<string> args, out int exitCode)
    {
        exitCode = 0;
        if (args is null) return false;

        // 离屏验收不能抓到淡入 / 补位的中间帧：截图与自检关闭卡片动效。
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--selftest", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase))
            {
                CardMotion.SuppressForCapture();
                break;
            }
        }

        // 顺序与旧实现一致：--screenshot-cards 必须先于 --screenshot 判断。
        // S-20：六种模式的参数都是「输出文件路径」，统一先做绝对路径 / 扩展名 / 目录可写校验；
        // 校验失败必须 Log.Error + 非 0 退出，不能把配置或任意文件当 PNG 覆盖掉。
        // --screenshot-dialog 先判：避免 --screenshot 的前缀匹配误收，也让它独占自己的 --dialog-light。
        if (TryRunDialogScreenshot(args, out exitCode)) return true;
        // 取色器与对话框共用一套验证：路径校验同样走 S-20，不合法就明确失败。
        if (TryRunScreenshot(args, "--screenshot-colorpicker", Screenshots.CaptureColorPicker, out exitCode)) return true;
        if (TryRunScreenshot(args, "--screenshot-cards", Screenshots.CaptureCards, out exitCode)) return true;
        if (TryRunScreenshot(args, "--screenshot", Screenshots.CaptureOverlay, out exitCode)) return true;
        if (TryRunScreenshot(args, "--screenshot-settings", Screenshots.CaptureSettings, out exitCode)) return true;
        if (TryRunScreenshot(args, "--screenshot-widgets", Screenshots.CaptureWidgets, out exitCode)) return true;
        if (TryRunScreenshot(args, "--screenshot-station", Screenshots.CaptureStationViews, out exitCode)) return true;

        // --perf-settings 必须在 --selftest 之前判断：它是独立的立即模式，
        // 参数缺失 / 路径非法都要明确失败，不能落到自检或正常启动。
        if (TryRunSettingsProbe(args, out exitCode)) return true;

        if (args.Contains("--selftest"))
        {
            // C-17：--isolated 把配置 / 卡片状态重定向到临时目录，并跳过键盘注入与全局热键。
            bool isolated = args.Remove("--isolated");
            string isolatedDir = null;
            if (isolated)
            {
                isolatedDir = Path.Combine(Path.GetTempPath(), $"mhud-selftest-{Guid.NewGuid():N}");
                Directory.CreateDirectory(isolatedDir);
                ConfigStore.SetDirectoryOverride(isolatedDir);
                SelfTest.Isolated = true;
                Log.Info($"自检隔离模式：配置与卡片状态重定向到 {isolatedDir}");
            }

            // SelfTest 自己负责收集失败并返回失败数；临时目录在返回后清理。
            try { exitCode = SelfTest.Run(); }
            finally
            {
                SelfTest.Isolated = false;
                ConfigStore.ClearDirectoryOverride();
                if (isolatedDir is not null)
                {
                    try { Directory.Delete(isolatedDir, true); }
                    catch (Exception ex) { Log.Warn($"清理自检临时目录失败: {ex.Message}"); }
                }
            }
            return true;
        }

        return false;
    }

    /// <summary>
    /// --screenshot-dialog &lt;path&gt; [--dialog-light]：单张图渲染四种对话框变体。
    /// 路径校验复用 S-20（绝对路径 / .png / 目录可写），非法路径按失败退出，不落回正常启动。
    /// </summary>
    static bool TryRunDialogScreenshot(List<string> args, out int exitCode)
    {
        exitCode = 0;
        string raw = GetOption(args, "--screenshot-dialog", out _);
        if (raw is null)
        {
            // 只写了选项没写路径：必须明确失败。否则会落回正常启动，
            // 用户以为“截图失败”，实际却常驻了一个 GUI 进程。
            bool present = args.Contains("--screenshot-dialog") ||
                           args.Exists(a => a.StartsWith("--screenshot-dialog=", StringComparison.OrdinalIgnoreCase));
            if (!present) return false;

            Log.Error("--screenshot-dialog 缺少输出路径");
            exitCode = 1;
            return true;
        }

        bool light = args.Remove("--dialog-light");
        if (!Screenshots.TryResolveOutputPath(raw, out var path, out var error))
        {
            Log.Error($"--screenshot-dialog 输出路径非法：{error}（参数：{raw}）");
            exitCode = 1;
            return true;
        }

        Log.Info($"--screenshot-dialog 输出到 {path}（{(light ? "亮色" : "暗色")}）");
        exitCode = Screenshots.CaptureDialogs(path, light) ? 0 : 1;
        return true;
    }

    /// <summary>
    /// S-20：解析并执行某个截图选项。未命中该选项返回 false（调用方继续看下一个模式）；
    /// 命中时无论成败都返回 true 并写 <paramref name="exitCode"/> ——
    /// 非法路径是明确失败，不能被当成“没有设这个参数”而落到正常启动。
    /// </summary>
    static bool TryRunScreenshot(List<string> args, string option, Func<string, bool> capture, out int exitCode)
    {
        exitCode = 0;
        string raw = GetOption(args, option, out _);
        if (raw is null) return false;

        if (!Screenshots.TryResolveOutputPath(raw, out var path, out var error))
        {
            Log.Error($"{option} 输出路径非法：{error}（参数：{raw}）");
            exitCode = 1;
            return true;
        }

        // 回显最终落点：相对路径按 cwd 展开后，用户才能确认图写到了哪。
        Log.Info($"{option} 输出到 {path}");
        exitCode = capture(path) ? 0 : 1;
        return true;
    }

    /// <summary>
    /// 解析并启动 --smoke[:秒]。摘参数与可见性改写在这里完成，计时器到点调用调用方的
    /// shutdown(0)（保留原先 DispatcherTimer + Shutdown(0) 的语义）。
    /// </summary>
    internal static void StartSmokeIfRequested(List<string> args, Action<int> shutdown)
    {
        if (args is null) return;

        // --perf：正常起界面，采样 N 秒后输出基线并退出。用于优化 TextCanvas / GlassFeed
        // 之前拿同一台机器上的分配与调用次数；不写设置、不改运行行为。
        string perfValue = GetOption(args, "--perf", out string perfToken);
        if (perfValue is not null || args.Contains("--perf"))
        {
            int perfSeconds = 12;
            if (perfValue is not null && int.TryParse(perfValue, out var parsed))
                perfSeconds = Math.Max(3, Math.Min(120, parsed));
            RemoveOption(args, "--perf", perfToken);
            if (!args.Contains("--minimized") && !args.Contains("--visible")) args.Add("--visible");

            PerformanceProbe.Begin();
            var perfTimer = new DispatcherTimer();
            perfTimer.Interval = TimeSpan.FromSeconds(perfSeconds);
            perfTimer.Tick += (s, a) =>
            {
                perfTimer.Stop();
                PerformanceProbe.End();
                if (shutdown is not null) shutdown(0);
            };
            perfTimer.Start();
            return;
        }

        string smoke = GetOption(args, "--smoke", out string smokeToken);

        // 秒数是可选的：裸 --smoke、或 --smoke 后面紧跟 --visible 这类开关时都算命中。
        // 以前只认「--smoke 后面跟着一个值」，于是 --smoke --visible 会把 --visible 当秒数吞掉，
        // 参数被摘走后冒烟测试不再显示卡片；现在缺值按 6 秒走，那个开关原样留给后续解析。
        bool smokePresent = smoke is not null || args.Contains("--smoke")
            || args.Exists(a => a.StartsWith("--smoke=", StringComparison.OrdinalIgnoreCase));
        if (!smokePresent) return;

        // 旧实现的行为原样保留：连秒数一起摘掉；--smoke-visible 改写成 --visible，
        // 否则在没有 --minimized 时补上 --minimized（冒烟默认不弹全屏卡片）。
        RemoveOption(args, "--smoke", smokeToken);
        bool visible = args.Remove("--smoke-visible");
        if (visible) args.Add("--visible");
        else if (!args.Contains("--minimized")) args.Add("--minimized");

        if (!int.TryParse(smoke ?? "", out var seconds)) seconds = 6;

        var timer = new DispatcherTimer();
        timer.Interval = TimeSpan.FromSeconds(Math.Max(1, seconds));
        timer.Tick += (s, a) =>
        {
            timer.Stop();
            Log.Info("冒烟测试结束，退出");
            if (shutdown is not null) shutdown(0);
        };
        timer.Start();
    }

    /// <summary>
    /// --perf-settings &lt;报告路径&gt;：构造真实设置窗并脚本化交互，输出 p50/p95/&gt;20ms
    /// 帧数与分段耗时（报告 §7.2 批次 E）。
    ///
    /// 三态返回：
    /// · 参数不存在 → false（调用方继续正常启动）；
    /// · 参数存在但缺值 / 路径非法 → true + 非 0，Log.Error 说明原因；
    /// · 参数合法 → true + 探针退出码（成功 0、内部失败 1）。
    /// 已有实例运行时不会走到这里：App 的单实例检查按 HasImmediateMode 直接 Shutdown(2)。
    /// </summary>
    static bool TryRunSettingsProbe(List<string> args, out int exitCode)
    {
        exitCode = 0;
        if (!SettingsProbe.TryParseArguments(args, out string raw, out string parseError))
        {
            // parseError 为 null 表示参数不存在（正常启动）；非空表示参数写错，必须失败。
            if (parseError is null) return false;
            Log.Error($"--perf-settings 参数非法：{parseError}");
            exitCode = 1;
            return true;
        }

        if (!SettingsProbe.TryResolveOutputPath(raw, out string path, out string pathError))
        {
            Log.Error($"--perf-settings 输出路径非法：{pathError}（参数：{raw}）");
            exitCode = 1;
            return true;
        }

        // 回显最终落点：相对路径按 cwd 展开后，用户才能确认报告写到了哪。
        Log.Info($"--perf-settings 报告输出到 {path}");
        exitCode = SettingsProbe.Run(path) ? 0 : 1;
        return true;
    }

    /// <summary>
    /// 取「--name 值」或「--name=值」；两种写法都没有时返回 null。
    ///
    /// <paramref name="sourceToken"/> 回带命中的原始 token（空格写法是值本身，等号写法是整条
    /// 「--name=值」），调用方按它定向摘除——只删「值」删不掉「--name=值」这种写法，参数会漏给后面的解析。
    /// </summary>
    static string GetOption(List<string> args, string name, out string sourceToken)
    {
        sourceToken = null;
        if (args is null) return null;

        int index = args.IndexOf(name);
        if (index >= 0)
        {
            if (index + 1 >= args.Count) return null;

            // 下一个 token 是开关时不是值：--smoke --visible 曾把 --visible 当成秒数吞掉，
            // 参数被摘走之后冒烟测试再也不会显示卡片。缺值按 null 返回，该 token 原样留给后续解析。
            string next = args[index + 1];
            if (IsSwitchToken(next)) return null;

            sourceToken = next;
            return next;
        }

        for (int i = 0; i < args.Count; i++)
        {
            if (!args[i].StartsWith($"{name}=", StringComparison.OrdinalIgnoreCase)) continue;

            // 「--name=」后面为空同样是缺值：空串当路径/秒数继续往下走，只会变成更难查的失败。
            string value = args[i].Substring(name.Length + 1);
            if (value.Length == 0) return null;

            sourceToken = args[i];
            return value;
        }
        return null;
    }

    /// <summary>
    /// 形如 <c>--xxx</c> / <c>-x</c> 的 token 视为开关；单独一个 <c>-</c> 仍当作值（可以是标准输入的占位）。
    /// 本文件的两个数值选项都只收非负秒数，负号不会是合法值，所以不会把负数误判成缺值。
    /// </summary>
    static bool IsSwitchToken(string token) => token is not null && token.Length > 1 && token[0] == '-';

    /// <summary>
    /// 摘掉选项本身：裸开关与「--name=值」两种写法都可能留在 args 里，必须按写法定向删除。
    /// 以前删的是「值 token」，--smoke=5 / --perf=12 这种写法一个都删不到，参数会继续往下传。
    /// </summary>
    static void RemoveOption(List<string> args, string name, string valueToken)
    {
        args.Remove(name);

        // 空格写法：值单独占一个 token；等号写法整条 token 由下面的前缀扫描统一摘。
        if (valueToken is not null) args.Remove(valueToken);

        for (int i = args.Count - 1; i >= 0; i--)
        {
            if (args[i].StartsWith($"{name}=", StringComparison.OrdinalIgnoreCase)) args.RemoveAt(i);
        }
    }
}
