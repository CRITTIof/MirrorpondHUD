using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>一台显示器的物理几何与缩放。坐标一律是物理像素（PerMonitorV2）。</summary>
internal sealed class ScreenInfo
{
    public int Index;
    public string DeviceName;
    public bool Primary;

    public int Left;
    public int Top;
    public int Width;
    public int Height;

    public int WorkLeft;
    public int WorkTop;
    public int WorkWidth;
    public int WorkHeight;

    public int DpiX = 96;
    public int DpiY = 96;

    public double ScaleX = 1.0;
    public double ScaleY = 1.0;

    public bool Contains(int x, int y) => x >= Left && x < Left + Width && y >= Top && y < Top + Height;
}

/// <summary>
/// 显示器几何的唯一来源（L-13）：用 Win32 物理坐标 + 每屏 DPI，
/// 不再用「主屏缩放比例」去换算整块虚拟屏。
///
/// WPF 的 <c>Window.Left/Top</c> 在 PerMonitorV2 下会按目标屏 DPI 再乘一次，
/// 混合 DPI 时无法用 DIP 可靠跨屏（4K@300% 上 Left=1920 会被放到物理 5760）。
/// 因此定位一律走 Native.SetWindowPos 物理坐标；锚点仍是 DIP，
/// 用本类按目标屏缩放换算。
///
/// 缓存只在首次访问 / <see cref="Invalidate"/> 后重建。缓存签名里含每屏有效 DPI（A4-10）：
/// 缩放变化时即使窗口没收到 DpiChanged 也会重建，避免继续用旧比例算物理坐标。
///
/// 为什么在 Contracts（A2-05）：CardModel.Normalize 在 Load / Save 的归一化路径上要按设备名
/// 解析显示器；它原先在宿主 Ui 里，于是 src/Cards 反向 using 宿主 Ui、测试工程被迫引用 WinExe。
/// 类型连同 ScreenInfo 一起下沉到契约程序集（只对宿主 + 测试开放），Cards 只依赖 Contracts。
/// 命名空间仍叫 MirrorpondHUD.Ui：宿主里 20 多个调用点和一个测试文件按它引用，改成 Core
/// 只是把一次下沉变成一次跨目录重排；程序集边界由 csproj 决定，不由命名空间承担。
/// </summary>
internal static class ScreenGeometry
{
    [StructLayout(LayoutKind.Sequential)]
    struct Point32
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromPoint(Point32 pt, uint flags);

    [DllImport("shcore.dll")]
    static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    const uint MonitorDefaultToNearest = 2;
    const int MdtEffectiveDpi = 0;

    static readonly object Sync = new();
    static readonly LogThrottle _enumFailure = new("枚举显示器", 60000);
    // A4-10：DPI 读不到 / 越界时的兜底不再是静默降级——降级本身可以接受，看不见不行。
    // 60s 节流：Ensure 每次访问都会读 DPI，坏一次不刷屏；好起来由 Success 记一条恢复。
    static readonly LogThrottle _dpiFailure = new("读取显示器 DPI", 60000);
    static List<ScreenInfo> _screens;
    static int _signature;

    /// <summary>按 <see cref="Screen.AllScreens"/> 的顺序返回（设置里的 Monitor 就是这个序号）。</summary>
    public static IList<ScreenInfo> All
    {
        get
        {
            Ensure();
            return _screens;
        }
    }

    public static void Invalidate()
    {
        lock (Sync)
        {
            _screens = null;
            _signature = 0;
        }
    }

    static string _warnedDevice = "";
    static int _warnedIndex = int.MinValue;

    public static ScreenInfo Get(int index)
    {
        Ensure();
        if (_screens.Count == 0) return null;

        ScreenInfo screen = ByIndex(index);
        if (screen is not null) return screen;

        // G-14：越界不再静默钳制到最后一台（那是一台完全不同的显示器）。
        // 记一次 WARN 后回退主屏；用静态字段去重，避免每次布局 / 每帧刷日志。
        if (index != _warnedIndex)
        {
            _warnedIndex = index;
            Log.Warn($"显示器序号 {index} 超出当前 {_screens.Count} 台，已回退主屏");
        }
        return Primary();
    }

    /// <summary>
    /// 运行时按「设备名优先、序号兜底」取显示器（G-14）。热插拔 / 驱动重排后序号可能
    /// 已经指向别的屏幕，设备名仍能找回用户当初选的那台。
    /// </summary>
    public static ScreenInfo Get(int index, string deviceName)
    {
        Ensure();
        if (_screens.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(deviceName))
        {
            ScreenInfo match = ByDevice(deviceName);
            if (match is not null) return match;
        }

        return Get(index);
    }

    /// <summary>
    /// 解析并就地同步设置里的显示器身份（G-14）。宿主归一化钩子在 Load / Save 时都会调用：
    /// 设备名命中就把序号刷成当前枚举值；设备不存在则 Warn 并回退主屏；
    /// 旧配置（MonitorDevice 为空）按旧序号做一次性迁移并写入设备名。
    /// </summary>
    public static ScreenInfo Resolve(OverlaySettings overlay)
    {
        Ensure();
        if (overlay is null || _screens.Count == 0) return null;

        string device = (overlay.MonitorDevice ?? "").Trim();
        if (device.Length > 0)
        {
            ScreenInfo match = ByDevice(device);
            if (match is not null)
            {
                overlay.Monitor = match.Index;
                return match;
            }

            // 设备被拔掉 / 驱动改名：不能静默钳制，明确记录后回退主屏（与旧行为不同）。
            if (!string.Equals(_warnedDevice, device, StringComparison.OrdinalIgnoreCase))
            {
                _warnedDevice = device;
                Log.Warn($"设置里的显示器「{device}」当前不存在（已拔掉 / 驱动改名），已回退主屏");
            }
            return FallbackToPrimary(overlay);
        }

        ScreenInfo byIndex = ByIndex(overlay.Monitor);
        if (byIndex is null)
        {
            if (overlay.Monitor != _warnedIndex)
            {
                _warnedIndex = overlay.Monitor;
                Log.Warn($"旧配置的显示器序号 {overlay.Monitor} 超出当前 {_screens.Count} 台，已回退主屏并改存设备名");
            }
            return FallbackToPrimary(overlay);
        }

        overlay.Monitor = byIndex.Index;
        overlay.MonitorDevice = byIndex.DeviceName ?? "";
        return byIndex;
    }

    /// <summary>按设备名取显示器；名称不存在时返回 null（不抛、不钳制）。</summary>
    public static ScreenInfo ByDevice(string deviceName)
    {
        Ensure();
        if (_screens.Count == 0 || string.IsNullOrWhiteSpace(deviceName)) return null;

        string wanted = deviceName.Trim();
        foreach (ScreenInfo screen in _screens)
        {
            if (string.Equals(screen.DeviceName, wanted, StringComparison.OrdinalIgnoreCase)) return screen;
        }
        return null;
    }

    public static string DeviceNameOf(int index)
    {
        Ensure();
        // 这里刻意不经过 Get(index)：序号越界时 Get 会回退主屏，若把主屏设备名配着
        // 越界序号一起写回设置，保存后的身份与序号会短暂不一致。越界就返回空，
        // 由 Resolve 在下一次 Load / Save 时决定回退哪台。
        if (index < 0 || index >= _screens.Count) return "";
        return _screens[index].DeviceName ?? "";
    }

    static ScreenInfo ByIndex(int index)
    {
        if (index < 0 || index >= _screens.Count) return null;
        return _screens[index];
    }

    /// <summary>C6.2：主屏（自由布局播种 / 回收回退用）。可见性放宽到 internal，语义不变。</summary>
    internal static ScreenInfo Primary()
    {
        // 热插拔 / DPI 变化会先 Invalidate 再重建；Primary 是直接入口，必须自己 Ensure，
        // 否则在重建窗口期内会解引用 null（拖动开始时曾因此把整个 UI 线程带崩）。
        Ensure();
        if (_screens is null || _screens.Count == 0) return null;
        foreach (ScreenInfo screen in _screens)
        {
            if (screen.Primary) return screen;
        }
        return _screens[0];
    }

    static ScreenInfo FallbackToPrimary(OverlaySettings overlay)
    {
        ScreenInfo primary = Primary();
        overlay.Monitor = primary.Index;
        overlay.MonitorDevice = primary.DeviceName ?? "";
        return primary;
    }

    /// <summary>物理点所在显示器；不在任何屏上时取最近的一台。</summary>
    public static ScreenInfo ForPoint(int x, int y)
    {
        Ensure();
        if (_screens.Count == 0) return null;

        foreach (ScreenInfo screen in _screens)
        {
            if (screen.Contains(x, y)) return screen;
        }

        ScreenInfo best = _screens[0];
        long bestDistance = long.MaxValue;
        foreach (ScreenInfo screen in _screens)
        {
            long cx = screen.Left + screen.Width / 2;
            long cy = screen.Top + screen.Height / 2;
            long dx = x - cx;
            long dy = y - cy;
            long distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = screen;
            }
        }
        return best;
    }

    public static int IndexForPoint(int x, int y)
    {
        ScreenInfo screen = ForPoint(x, y);
        return screen is null ? 0 : screen.Index;
    }

    /// <summary>
    /// C6.2 自由布局回收目标：按工作区矩形距离取最近的一台（拔屏后把卡片拉回仍然存在的屏幕）。
    /// 点落在某台工作区内时直接返回它；否则按「到工作区矩形的最近距离」比较，距离相同取枚举序靠前者，
    /// 保证同一坐标每次结果一致。复用已缓存枚举，不改变 ForPoint / IndexForPoint 的既有行为。
    /// </summary>
    public static ScreenInfo NearestWorkArea(int x, int y)
    {
        Ensure();
        if (_screens.Count == 0) return null;

        foreach (ScreenInfo screen in _screens)
        {
            if (x >= screen.WorkLeft && x < screen.WorkLeft + screen.WorkWidth
                && y >= screen.WorkTop && y < screen.WorkTop + screen.WorkHeight)
                return screen;
        }

        ScreenInfo best = _screens[0];
        long bestDistance = long.MaxValue;
        foreach (ScreenInfo screen in _screens)
        {
            long dx = x < screen.WorkLeft ? screen.WorkLeft - x
                : x >= screen.WorkLeft + screen.WorkWidth ? x - (screen.WorkLeft + screen.WorkWidth) : 0;
            long dy = y < screen.WorkTop ? screen.WorkTop - y
                : y >= screen.WorkTop + screen.WorkHeight ? y - (screen.WorkTop + screen.WorkHeight) : 0;
            long distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = screen;
            }
        }
        return best;
    }

    static void Ensure()
    {
        // 显示器数量 / 矩形 / 缩放变了（插拔、改分辨率、换主屏、改缩放）就重建。A4-10 之后
        // 签名里含每屏 DPI：多一次 MonitorFromPoint + GetDpiForMonitor 的代价，换来「缩放被改
        // 但窗口没收到 DpiChanged」时也能自愈；真收到 DpiChanged 时仍会调 Invalidate 提前生效。
        Screen[] screens;
        try
        {
            screens = Screen.AllScreens;
        }
        catch (Exception ex)
        {
            // G-14 起这个枚举会出现在设置 Load / Save 的归一化路径上：
            // 无桌面会话（服务 / CI）里枚举失败时绝不能抛给 ConfigStore，否则会被当成
            // “设置归一化失败”而备份并用默认设置覆盖。这里保留原设置（返回空屏列表），
            // 按节流记一条，下一次访问再重试。
            _enumFailure.Failure(ex.Message);
            if (_screens is null) _screens = new List<ScreenInfo>();
            return;
        }

        int signature = Signature(screens);

        if (_screens is not null && _signature == signature) return;

        lock (Sync)
        {
            if (_screens is not null && _signature == signature) return;
            _screens = Build(screens);
            _signature = signature;
        }
    }

    /// <summary>
    /// 轻量签名：数量 + 每屏 bounds / work / 主屏标记 + 有效 DPI（A4-10）。
    /// 只比 DIP 几何的话，用户把缩放从 100% 调到 150% 而窗口没收到 DpiChanged 时不会重建，
    /// 之后所有物理坐标换算都按旧比例算，表现为卡片整体偏移。
    /// </summary>
    static int Signature(Screen[] screens)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + screens.Length;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen screen = screens[i];
                Rectangle b = screen.Bounds;
                Rectangle w = screen.WorkingArea;
                hash = hash * 31 + b.Left;
                hash = hash * 31 + b.Top;
                hash = hash * 31 + b.Width;
                hash = hash * 31 + b.Height;
                hash = hash * 31 + w.Left;
                hash = hash * 31 + w.Top;
                hash = hash * 31 + w.Width;
                hash = hash * 31 + w.Height;
                hash = hash * 31 + (screen.Primary ? 1 : 0);

                // A4-10：缩放百分比也进签名，见上面的方法注释。
                ReadDpi(screen, out int dpiX, out int dpiY);
                hash = hash * 31 + dpiX;
                hash = hash * 31 + dpiY;
            }
            return hash;
        }
    }

    /// <summary>
    /// 读一台显示器的有效 DPI（A4-10）。三级降级都按 96 继续，但每级都把原因交给节流日志：
    /// 取不到 HMONITOR、shcore 返回非 0、返回值越界。以前两级兜底全静默，混合 DPI 下布局错乱时
    /// 日志里只有「坐标不对」的现象，查不到根因。
    /// </summary>
    static void ReadDpi(Screen screen, out int dpiX, out int dpiY)
    {
        Rectangle bounds = screen.Bounds;
        var center = new Point32
        {
            X = bounds.Left + bounds.Width / 2,
            Y = bounds.Top + bounds.Height / 2
        };

        IntPtr monitor = MonitorFromPoint(center, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            dpiX = 96;
            dpiY = 96;
            _dpiFailure.Failure($"{screen.DeviceName} 取不到 HMONITOR（MonitorFromPoint 返回 0），按 96 DPI 计算");
            return;
        }

        int hr = GetDpiForMonitor(monitor, MdtEffectiveDpi, out uint rawX, out uint rawY);
        if (hr != 0)
        {
            dpiX = 96;
            dpiY = 96;
            _dpiFailure.Failure($"{screen.DeviceName} GetDpiForMonitor 失败 hr=0x{hr:X8}，按 96 DPI 计算");
            return;
        }

        if (rawX < 48 || rawX > 960 || rawY < 48 || rawY > 960)
        {
            _dpiFailure.Failure($"{screen.DeviceName} 报告 DPI {rawX}x{rawY} 超出 48..960，越界的一维按 96 计算");
            dpiX = (rawX < 48 || rawX > 960) ? 96 : (int)rawX;
            dpiY = (rawY < 48 || rawY > 960) ? 96 : (int)rawY;
            return;
        }

        dpiX = (int)rawX;
        dpiY = (int)rawY;
        _dpiFailure.Success();
    }

    static List<ScreenInfo> Build(Screen[] screens)
    {
        var result = new List<ScreenInfo>();

        for (int i = 0; i < screens.Length; i++)
        {
            Screen screen = screens[i];
            Rectangle bounds = screen.Bounds;
            Rectangle work = screen.WorkingArea;

            var info = new ScreenInfo
            {
                Index = i,
                DeviceName = screen.DeviceName,
                Primary = screen.Primary,
                Left = bounds.Left,
                Top = bounds.Top,
                Width = bounds.Width,
                Height = bounds.Height,
                WorkLeft = work.Left,
                WorkTop = work.Top,
                WorkWidth = work.Width,
                WorkHeight = work.Height
            };

            ReadDpi(screen, out int dpiX, out int dpiY);

            info.DpiX = dpiX;
            info.DpiY = dpiY;
            info.ScaleX = dpiX / 96.0;
            info.ScaleY = dpiY / 96.0;

            result.Add(info);
        }

        return result;
    }
}
