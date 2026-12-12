using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// D3 后台节省：卡片被「其它进程的窗口」完整盖住时，停掉它的持续动效（以及 All 档的数据 / 视频）。
///
/// 为什么按窗口而不是按「是否前台」：叠层是 topmost 的，用户切到记事本时卡片可能仍然露着；
/// 只有真的被压住、用户看不见，才值得停。这里对每张已显示卡片取本体矩形的 3×3 采样点，
/// 逐点问 <c>WindowFromPoint</c>「这一像素属于谁」，9 点全部落在别的进程窗口上才算被盖住。
///
/// 三个刻意的取舍：
/// · 桌面模式（DisplayMode=Desktop）整轮跳过：叠层本就压在普通窗口下面，按几何算「必然被盖」，
///   而那是设计行为，不该被当成后台；
/// · 本进程的窗口（设置窗 / 命令行 / 提示弹窗）不算遮挡：用户正看着它们，卡片动效没有浪费；
/// · 只要有一个点是本进程、桌面或取不到窗口，就按「没盖住」处理——多画一帧比误冻一张可见卡片安全。
/// </summary>
sealed class BackgroundSavingService : IDisposable
{
    /// <summary>巡检间隔：500ms 是「移开遮挡后 1 秒内恢复」和「每秒 2 次 9×P/Invoke」的折中。</summary>
    public const int CheckIntervalMs = 500;

    /// <summary>3×3 采样：每条边取 1/6、3/6、5/6，避开窗口边缘与圆角。</summary>
    static readonly int[] SampleFractions = { 1, 3, 5 };
    const int SampleDivisor = 6;
    const int SamplePoints = 9;

    readonly IList<CardSlot> _cards;
    readonly Func<Settings> _settings;
    readonly DispatcherTimer _timer;

    /// <summary>已进入后台节省的卡片 → 当时生效的档位（Animations / All）。</summary>
    readonly Dictionary<CardSlot, string> _entered = new();

    /// <summary>进程名缓存：500ms 一轮不该反复走 Process.GetProcessById。</summary>
    readonly Dictionary<uint, string> _processNames = new();

    bool _disposed;

    public BackgroundSavingService(IList<CardSlot> cards, Func<Settings> settings, Dispatcher dispatcher)
    {
        _cards = cards ?? throw new ArgumentNullException(nameof(cards));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(CheckIntervalMs)
        };
        _timer.Tick += OnTick;
    }

    void OnTick(object sender, EventArgs e) => Check();

    /// <summary>当前处于后台节省的卡片数（自检与诊断用）。</summary>
    public int EnteredCount => _entered.Count;

    public void Start()
    {
        if (_disposed || _timer.IsEnabled) return;
        _timer.Start();
        Log.Info($"后台节省：巡检已启动，间隔 {CheckIntervalMs}ms");
    }

    /// <summary>
    /// 停止巡检。这里不恢复富内容：走到 Dispose 说明叠层正在拆除，
    /// 重新 visible=true 会把视频再拉起来一帧，反而制造退出噪音；窗口关闭本身会停掉播放器。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTick;
        if (_entered.Count > 0) Log.Debug($"后台节省：退出时仍有 {_entered.Count} 张卡片处于省电档，随窗口关闭一并结束");
        _entered.Clear();
    }

    void Check()
    {
        if (_disposed) return;

        Settings settings = _settings();
        if (settings is null) return;

        string tier = Settings.NormalizeBackgroundSaving(settings.Behavior?.BackgroundSaving);
        if (string.Equals(tier, Settings.BackgroundSavingOff, StringComparison.Ordinal))
        {
            LeaveAll("档位关闭");
            return;
        }

        // 桌面模式：卡片本来就在普通窗口下方，按几何一定"被盖住"，但那是用户选的层级，不是后台。
        string displayMode = Settings.NormalizeDisplayMode(settings.Overlay?.DisplayMode);
        if (string.Equals(displayMode, Settings.DisplayModeDesktop, StringComparison.Ordinal))
        {
            LeaveAll("桌面模式不判遮挡");
            return;
        }

        PruneDetachedSlots();

        uint selfPid = (uint)Environment.ProcessId;
        foreach (CardSlot slot in Snapshot())
        {
            if (slot?.Window is null) continue;

            bool candidate = slot.Shown && slot.Window.IsVisible;
            if (!candidate)
            {
                ClearIfEntered(slot);
                continue;
            }

            bool covered = IsFullyCovered(slot.Window, selfPid, out string blocker);
            bool entered = _entered.TryGetValue(slot, out string applied);

            if (covered && !entered) Enter(slot, tier, blocker);
            else if (!covered && entered) Leave(slot, "遮挡解除", true);
            else if (covered && entered && !string.Equals(applied, tier, StringComparison.Ordinal))
                SwitchTier(slot, applied, tier, blocker);
        }
    }

    /// <summary>
    /// 设置应用 / 卡片重建会把旧 slot 换成新实例：旧 slot 的窗口已经关掉，
    /// 不能对它的内容再发一次 visible=true（那会给一个正在释放的播放器起播）。
    /// </summary>
    void PruneDetachedSlots()
    {
        if (_entered.Count == 0) return;

        List<CardSlot> stale = null;
        foreach (CardSlot slot in _entered.Keys)
        {
            if (_cards.Contains(slot)) continue;
            (stale ??= new List<CardSlot>()).Add(slot);
        }
        if (stale is null) return;

        foreach (CardSlot slot in stale) _entered.Remove(slot);
        Log.Debug($"后台节省：{stale.Count} 张卡片已重建，旧状态的恢复交给新卡片自己的显示路径");
    }

    CardSlot[] Snapshot()
    {
        if (_cards.Count == 0) return Array.Empty<CardSlot>();
        var copy = new CardSlot[_cards.Count];
        _cards.CopyTo(copy, 0);
        return copy;
    }

    /// <summary>卡片被隐藏 / 叠层收起：内容已经在 HideCard 里停过，这里只清状态，绝不再 visible=true。</summary>
    void ClearIfEntered(CardSlot slot)
    {
        if (!_entered.TryGetValue(slot, out string applied)) return;

        _entered.Remove(slot);
        slot.Window.Surface?.SetBackgroundSaving(false);
        Log.Debug($"后台节省：卡片「{Name(slot)}」已隐藏，退出「{TierLabel(applied)}」档（不重启动效）");
    }

    void Enter(CardSlot slot, string tier, string blocker)
    {
        slot.Window.Surface?.SetBackgroundSaving(true);
        if (string.Equals(tier, Settings.BackgroundSavingAll, StringComparison.Ordinal)) SetContentVisible(slot, false);

        _entered[slot] = tier;
        Log.Info(string.Equals(tier, Settings.BackgroundSavingAll, StringComparison.Ordinal)
            ? $"后台节省：卡片「{Name(slot)}」被 {blocker} 完全盖住，进入「全部（动效+视频/数据）」档"
            : $"后台节省：卡片「{Name(slot)}」被 {blocker} 完全盖住，进入「仅动效」档（数据刷新继续）");
    }

    void Leave(CardSlot slot, string reason, bool restoreContent)
    {
        if (!_entered.TryGetValue(slot, out string applied)) return;

        _entered.Remove(slot);
        slot.Window.Surface?.SetBackgroundSaving(false);

        // 只有「卡片此刻真的在叠层上显示」才恢复富内容：后台节省期间卡片被隐藏过，
        // 再补一发 visible=true 会把视频/采样在看不见的地方重新拉起来。
        bool shown = slot.Shown && slot.Window.IsVisible;
        bool restore = restoreContent
                       && string.Equals(applied, Settings.BackgroundSavingAll, StringComparison.Ordinal)
                       && shown;
        if (restore) SetContentVisible(slot, true);

        Log.Info(restore
            ? $"后台节省：卡片「{Name(slot)}」{reason}，退出「全部」档，动效与视频/数据已恢复"
            : $"后台节省：卡片「{Name(slot)}」{reason}，退出「{TierLabel(applied)}」档，动效已恢复");
    }

    /// <summary>遮挡期间用户直接换了档位：只补差异，不重新走一遍"进入"日志。</summary>
    void SwitchTier(CardSlot slot, string from, string to, string blocker)
    {
        if (string.Equals(to, Settings.BackgroundSavingAll, StringComparison.Ordinal))
        {
            // Animations → All：补停数据 / 视频，动效早已停着。
            SetContentVisible(slot, false);
            _entered[slot] = to;
            Log.Info($"后台节省：卡片「{Name(slot)}」遮挡中切换到「全部」档（仍被 {blocker} 盖住），视频与数据计时器已停");
            return;
        }

        // All → Animations：恢复数据 / 视频，动效继续停着。
        if (slot.Shown && slot.Window.IsVisible) SetContentVisible(slot, true);
        _entered[slot] = to;
        Log.Info($"后台节省：卡片「{Name(slot)}」遮挡中切换到「仅动效」档，数据与视频已恢复");
    }

    void LeaveAll(string reason)
    {
        if (_entered.Count == 0) return;

        foreach (CardSlot slot in new List<CardSlot>(_entered.Keys)) Leave(slot, reason, true);
    }

    void SetContentVisible(CardSlot slot, bool visible)
    {
        if (slot.Rich is null || slot.Content is null) return;

        try
        {
            slot.Rich.OnVisibilityChanged(slot.Content, visible);
        }
        catch (Exception ex)
        {
            // 单个插件实现抛错不能把整轮巡检带走：其余卡片还要继续省电 / 恢复。
            Log.Warn($"后台节省：卡片「{Name(slot)}」富内容可见性切换失败({(visible ? "恢复" : "暂停")}): {ex.Message}");
        }
    }

    static string Name(CardSlot slot)
    {
        string name = slot.Config?.Name;
        if (!string.IsNullOrWhiteSpace(name)) return name;
        return slot.Module?.DisplayName ?? "?";
    }

    static string TierLabel(string tier) => string.Equals(tier, Settings.BackgroundSavingAll, StringComparison.Ordinal)
        ? "全部"
        : "仅动效";

    // ==================== 遮挡判定 ====================

    /// <summary>
    /// 9 个采样点全部落在别的进程窗口上才算「被盖住」。
    /// 任何一个点属于本进程、落在桌面、或取不到窗口都按「没盖住」——宁可多画一帧。
    /// </summary>
    bool IsFullyCovered(OverlayWindow window, uint selfPid, out string blocker)
    {
        blocker = "";
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;
        if (!Native.GetWindowRect(hwnd, out Native.Rect native)) return false;

        var rect = new ScreenRect(native.Left, native.Top, native.Right, native.Bottom);
        if (rect.IsEmpty) return false;

        IntPtr center = IntPtr.Zero;
        uint centerPid = 0;
        int covered = 0;

        foreach (int yNumerator in SampleFractions)
        {
            int y = Sample(rect.Top, rect.Height, yNumerator);
            foreach (int xNumerator in SampleFractions)
            {
                int x = Sample(rect.Left, rect.Width, xNumerator);
                IntPtr hit = WindowFromPoint(new NativePoint(x, y));
                if (hit == IntPtr.Zero) return false;

                uint pid = ProcessIdOf(hit);
                if (pid == 0 || pid == selfPid) return false;

                // 卡片窗口是 WS_EX_TRANSPARENT（鼠标穿透），WindowFromPoint 会跳过它直接命中桌面；
                // 命中桌面说明这一点上方没有真实窗口，不能算遮挡。
                if (IsDesktopWindow(hit)) return false;

                covered++;
                if (yNumerator == SampleFractions[1] && xNumerator == SampleFractions[1])
                {
                    center = hit;
                    centerPid = pid;
                }
            }
        }

        if (covered < SamplePoints) return false;
        blocker = Describe(center, centerPid);
        return true;
    }

    static int Sample(double start, double size, int numerator) =>
        (int)Math.Round(start + size * numerator / SampleDivisor);

    static uint ProcessIdOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    /// <summary>桌面 / 任务栏这类外壳窗口：命中它们代表「上方没有真实窗口」，不是遮挡。</summary>
    static bool IsDesktopWindow(IntPtr hwnd)
    {
        string cls = ClassNameOf(hwnd);
        return string.Equals(cls, "Progman", StringComparison.Ordinal)
               || string.Equals(cls, "WorkerW", StringComparison.Ordinal)
               || string.Equals(cls, "Shell_TrayWnd", StringComparison.Ordinal)
               || string.Equals(cls, "SysListView32", StringComparison.Ordinal);
    }

    /// <summary>日志里的遮挡者：进程名 + 窗口标题（标题常为空，空就只写进程名）。</summary>
    string Describe(IntPtr hwnd, uint pid)
    {
        string process = ProcessNameOf(pid);
        string title = TitleOf(hwnd);
        if (string.IsNullOrWhiteSpace(title))
            return string.IsNullOrWhiteSpace(process) ? $"进程 {pid} 的窗口" : $"{process}（pid {pid}）";
        return string.IsNullOrWhiteSpace(process)
            ? $"「{title}」（pid {pid}）"
            : $"{process}（「{title}」，pid {pid}）";
    }

    string ProcessNameOf(uint pid)
    {
        if (pid == 0) return "";
        if (_processNames.TryGetValue(pid, out string cached)) return cached;

        string name = "";
        try
        {
            using Process process = Process.GetProcessById((int)pid);
            name = process.ProcessName;
        }
        catch (ArgumentException)
        {
            // 进程在两轮巡检之间退出属于正常竞态，只影响日志文案。
            Log.Debug($"后台节省：进程 {pid} 已退出，日志按 pid 记录");
        }
        catch (InvalidOperationException ex)
        {
            Log.Debug($"后台节省：读取进程 {pid} 名称失败: {ex.Message}");
        }

        // 缓存放大会顶掉长期存在的进程名；64 个足够覆盖常见遮挡者，超了就整表重建。
        if (_processNames.Count >= 64) _processNames.Clear();
        _processNames[pid] = name;
        return name;
    }

    static string TitleOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var buffer = new StringBuilder(256);
        int length = GetWindowTextW(hwnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString(0, length) : "";
    }

    static string ClassNameOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var buffer = new StringBuilder(256);
        int length = GetClassNameW(hwnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString(0, length) : "";
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint
    {
        public int X;
        public int Y;

        public NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetWindowTextW")]
    static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetClassNameW")]
    static extern int GetClassNameW(IntPtr hWnd, StringBuilder name, int maxCount);
}
