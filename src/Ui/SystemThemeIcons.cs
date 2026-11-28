using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>任务栏属于系统外壳，必须读取系统主题，不能使用应用或设置窗的明暗偏好。</summary>
internal static class SystemThemeIcons
{
    const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    static BitmapSource _black;
    static BitmapSource _white;

    internal static string AssetFor(bool light) => light
        ? "assets/MirrorpondHUDLogoBlack.ico" : "assets/MirrorpondHUDLogoWhite.ico";

    internal static bool IsThemeMessage(int message) => message is 0x001A or 0x031A;

    internal static bool IsSystemLight()
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            if (key?.GetValue("SystemUsesLightTheme") is int value) return value != 0;
            Log.Warn("系统主题值缺失，图标按浅色系统主题显示");
        }
        catch (Exception ex)
        {
            Log.Warn($"读取系统主题失败，图标按浅色系统主题显示: {ex.Message}");
        }
        return true;
    }

    internal static void Apply(Window window)
    {
        bool light = IsSystemLight();
        string asset = AssetFor(light);
        try
        {
            BitmapSource source = light ? _black : _white;
            if (source is null)
            {
                var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/" + asset),
                    BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapFrame largest = null;
                foreach (BitmapFrame frame in decoder.Frames)
                    if (largest is null || frame.PixelWidth > largest.PixelWidth) largest = frame;
                if (largest is null) throw new InvalidOperationException("图标没有可用帧");
                largest.Freeze();
                source = largest;
                if (light) _black = source;
                else _white = source;
            }
            window.Icon = source;
        }
        catch (Exception ex)
        {
            Log.Warn($"窗口图标加载失败({asset}): {ex.Message}");
        }
    }

    internal static void Attach(Window window)
    {
        Apply(window);
        HwndSource source = null;
        IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (IsThemeMessage(message)) Apply(window);
            return IntPtr.Zero;
        }
        window.SourceInitialized += (_, _) =>
        {
            source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            source?.AddHook(Hook);
            Apply(window);
        };
        // 随窗口解绑，避免系统事件的静态订阅把已关闭的卡片留在内存中。
        window.Closed += (_, _) => SafeRelease.Run(() => source?.RemoveHook(Hook), "窗口主题监听");
    }
}
