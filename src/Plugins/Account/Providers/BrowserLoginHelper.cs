using System;
using System.Diagnostics;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 打开各游戏的网页登录页，方便玩家登录后复制登录信息。
/// 只做两件事：用默认浏览器打开一个固定 https 页面 + 之后监听剪贴板；
/// **绝不读取浏览器 Cookie 数据库 / 配置目录 / 任何本地凭据文件**。
/// </summary>
internal static class BrowserLoginHelper
{
    public const string KuroUrl = "https://www.kurobbs.com/";
    public const string MiHoYoUrl = "https://www.miyoushe.com/";

    /// <summary>给玩家的凭据来源说明：明确不碰浏览器数据库，避免安全误解。</summary>
    public const string PrivacyNote = "不会读取浏览器 Cookie 数据库；只接收你主动复制的登录信息。";

    /// <summary>当前游戏的网页登录页；方舟 / 终末地用扫码，没有网页登录页时返回空串。</summary>
    public static string UrlFor(string game) => AccountExtras.NormalizeGame(game) switch
    {
        AccountExtras.GameKuro => KuroUrl,
        AccountExtras.GameGenshin => MiHoYoUrl,
        AccountExtras.GameStarRail => MiHoYoUrl,
        AccountExtras.GameZenless => MiHoYoUrl,
        _ => ""
    };

    public static bool Supports(string game) => UrlFor(game).Length > 0;

    /// <summary>用默认浏览器打开登录页；失败只返回可显示原因并写日志，绝不把异常抛给 UI。</summary>
    public static bool TryOpen(string game, out string error)
    {
        error = "";
        string url = UrlFor(game);
        if (url.Length == 0)
        {
            error = "这个游戏用扫码登录，没有网页登录页";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            Log.Info($"账号卡：已打开登录页 {url}");
            return true;
        }
        catch (Exception ex)
        {
            error = "打开浏览器失败：" + ex.Message;
            Log.Warn("账号卡：打开登录页失败: " + ex.Message);
            return false;
        }
    }
}

/// <summary>
/// 剪贴板监听的倒计时状态（纯逻辑，便于离线自检）：只有设置页在“打开登录页”后才会持有，
/// 编辑器 Unloaded 时由 UI 侧停止；这里不碰 DispatcherTimer / 剪贴板。
/// </summary>
internal sealed class AccountClipboardWatch
{
    public const int DefaultDurationSeconds = 120;

    public AccountClipboardWatch(int seconds = DefaultDurationSeconds)
    {
        SecondsLeft = Math.Max(1, seconds);
    }

    public int SecondsLeft { get; private set; }

    public bool Finished => SecondsLeft <= 0;

    /// <summary>每秒调用一次；返回 true 表示本次监听应当停止。</summary>
    public bool Tick()
    {
        if (SecondsLeft > 0) SecondsLeft--;
        return Finished;
    }
}
