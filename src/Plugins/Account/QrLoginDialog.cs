using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 森空岛扫码登录对话框（2.47.0）：显示官方登录二维码并轮询结果，
/// 成功后把 cred / token(=salt) 回传给账号卡设置，用户不用再翻浏览器请求头。
/// </summary>
internal sealed class QrLoginDialog : Window
{
    /// <summary>
    /// 整个扫码会话的总时长上限（A5-08）。旧实现只按 1.5 秒轮询、永不超时：
    /// 服务端的二维码早就失效之后，窗口还停在原地一行「等待扫码」，用户只能自己猜着关掉。
    /// </summary>
    const int TotalTimeoutSeconds = 180;
    const int PollIntervalMs = 1500;

    readonly CancellationTokenSource _cts = new();
    readonly QrCodeView _qr;
    readonly TextBlock _status;
    readonly DateTime _deadline = DateTime.UtcNow.AddSeconds(TotalTimeoutSeconds);

    /// <summary>已经给出结论（成功 / 失败 / 超时）：Closed 处理器据此区分「用户主动取消」。</summary>
    bool _done;

    public string Cred { get; private set; } = "";
    public string Salt { get; private set; } = "";

    /// <summary>
    /// 未成功时的可见结论（失败 / 超时），由账号卡设置页显示在状态行。
    /// 窗口自动关闭后用户仍要知道刚才发生了什么，不能只剩一句「已取消」（A5-08）。
    /// </summary>
    public string Conclusion { get; private set; } = "";

    public QrLoginDialog(Window owner, StyleSettings style)
    {
        // 插件编辑器可能早于明暗切换创建，打开扫码窗时重新读取宿主当前主题。
        StyleSettings s = owner?.TryFindResource("HudDialogStyleProvider") is Func<StyleSettings> provider
            ? provider() ?? style ?? new StyleSettings()
            : style ?? new StyleSettings();
        ThemeTokens tokens = ThemeResolver.Resolve(s);
        Color foreground = CardPalette.TryColor(s.Foreground, Colors.White);

        Title = "森空岛扫码登录";
        Width = 380;
        Height = 540;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        if (owner is not null) Owner = owner;
        Background = CardPalette.Brush(CardPalette.TryColor(s.Background, Color.FromRgb(0x0D, 0x11, 0x17)), 1.0);

        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = "用森空岛 App 扫码",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = CardPalette.Brush(foreground, 1.0)
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"扫描后会自动回填凭据，不需要再找请求头。{TotalTimeoutSeconds} 秒内没有完成会自动关闭。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            Opacity = 0.6,
            Foreground = CardPalette.Brush(tokens.Muted),
            Margin = new Thickness(0, 6, 0, 14)
        });

        // 二维码必须白底黑块才扫得出来：这是功能色，不跟主题走。
        _qr = new QrCodeView { Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Center };
        var qrHost = new Border
        {
            Background = Brushes.White,
            Padding = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(4)
        };
        qrHost.Child = _qr;
        panel.Children.Add(qrHost);

        _status = new TextBlock
        {
            Text = "正在生成二维码…",
            TextWrapping = TextWrapping.Wrap,
            Foreground = CardPalette.Brush(foreground, 0.8),
            Margin = new Thickness(0, 16, 0, 10),
            TextAlignment = TextAlignment.Center
        };
        panel.Children.Add(_status);

        var cancel = new CardButton("取消") { Padding = new Thickness(14, 3, 14, 3), HorizontalAlignment = HorizontalAlignment.Right };
        cancel.ApplyStyle(s, 8);
        cancel.Click += (s, e) => Close();
        panel.Children.Add(cancel);

        Content = panel;
        Closed += (s, e) =>
        {
            _cts.Cancel();
            // A5-08：用户自己点取消 / 关窗不是故障，但要留一条，才能在日志里和「超时自动关窗」区分开。
            if (!_done) Log.Info("森空岛扫码登录：用户关闭窗口，已取消");
        };
        Loaded += async (s, e) => await RunAsync();
    }

    async Task RunAsync()
    {
        try
        {
            SklandQrSession session = await SklandLogin.StartAsync(_cts.Token);
            if (_cts.IsCancellationRequested) return;

            _qr.SetMatrix(QrCode.Encode(session.ScanUrl));
            _status.Text = "请用森空岛 App 扫描二维码";

            while (!_cts.IsCancellationRequested)
            {
                if (DateTime.UtcNow >= _deadline)
                {
                    // A5-08：总时长到点就收尾，不能让「等扫码」的窗口永远挂在屏幕上。
                    await FinishAsync($"{TotalTimeoutSeconds} 秒内没有完成扫码（二维码多半已失效），请重新发起扫码登录", true);
                    return;
                }

                await Task.Delay(PollIntervalMs, _cts.Token);
                SklandScanResult result = await SklandLogin.PollAsync(session.ScanId, _cts.Token);
                if (result.State == SklandScanState.Pending)
                {
                    if (!string.IsNullOrWhiteSpace(result.Message)) _status.Text = result.Message + "…";
                    continue;
                }
                if (result.State == SklandScanState.Failed)
                {
                    // A5-08：以前只改一行文字、窗口留守，用户面对的是一个已经失效的二维码。
                    await FinishAsync("登录失败：" + Condense(result.Message), true);
                    return;
                }

                _status.Text = "已扫码，正在换取凭据…";
                (string cred, string salt) = await SklandLogin.CompleteAsync(result, _cts.Token);
                Cred = cred;
                Salt = salt;
                _done = true;
                Conclusion = "登录成功，凭据已加密保存";
                DialogResult = true;
                Close();
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // 用户关窗 / 取消：正常退出，不报错；Closed 处理器已记一条 Info，能和超时区分开。
            // allow-silent-catch: 用户主动取消不是故障，已由 Closed 记录，这里重复提示只是噪音。
        }
        catch (Exception ex)
        {
            // A5-04：只投影「状态与原因」再记录，异常原文可能带接口响应体片段。
            // A5-08：失败也要给结论并关窗，不能把一个永远轮询不到的窗口留在屏幕上。
            await FinishAsync("登录失败：" + FailureText(ex), true);
        }
    }

    /// <summary>
    /// 给出可见结论（A5-08）：状态行写清原因、日志留一条，短暂停留后自动关窗。
    /// 超时 / 失败都走这里，避免出现「界面停在等待扫码、二维码其实早已失效」的死窗口。
    /// </summary>
    async Task FinishAsync(string message, bool warn)
    {
        if (_done) return;
        _done = true;
        Conclusion = message;
        _status.Text = message;
        if (warn) Log.Warn($"森空岛扫码登录结束: {message}");
        else Log.Info($"森空岛扫码登录结束: {message}");

        try
        {
            // 留一点时间让用户看清结论；期间用户也可能自己点取消，那就直接进 Closed。
            await Task.Delay(2500, _cts.Token);
        }
        catch (OperationCanceledException)
        {
            // allow-silent-catch: 用户在这 2.5 秒里主动关窗，关窗路径本身已记 Info。
        }

        if (IsVisible) Close();
    }

    /// <summary>
    /// 界面与持久日志只记单行、限长的原因（A5-04）：换行会打断日志一行一条，
    /// 过长的接口错误文案会把凭据或 HTML 带进 mirrorpond.log。
    /// </summary>
    static string FailureText(Exception ex) => Condense(ex?.Message);

    /// <summary>业务 msg 与异常文案统一走这个口径：单行、去首尾空白、最长 160 字（A5-04 / A5-08）。</summary>
    static string Condense(string text)
    {
        string value = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        if (value.Length == 0) return "未知原因（无错误信息）";
        return value.Length <= 160 ? value : value.Substring(0, 160) + "…";
    }
}

/// <summary>二维码绘制：白底 + 黑块，按可用尺寸取整数缩放，保证模块边缘清晰。</summary>
internal sealed class QrCodeView : FrameworkElement
{
    bool[,] _modules;

    public void SetMatrix(bool[,] modules)
    {
        _modules = modules;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_modules is null) return;

        int count = _modules.GetLength(0);
        int total = count + 8; // 四周 4 模块静区
        double size = Math.Min(ActualWidth, ActualHeight);
        double scale = Math.Max(1, Math.Floor(size / total));
        double offset = (size - scale * total) / 2 + scale * 4;

        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        for (int y = 0; y < count; y++)
        {
            for (int x = 0; x < count; x++)
            {
                if (!_modules[y, x]) continue;
                dc.DrawRectangle(Brushes.Black, null,
                    new Rect(offset + x * scale, offset + y * scale, scale, scale));
            }
        }
    }
}
