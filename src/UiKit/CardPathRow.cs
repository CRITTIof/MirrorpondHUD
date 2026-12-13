using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>路径行选的是文件还是文件夹。</summary>
public enum CardPathTarget
{
    File,
    Folder,
}

/// <summary>
/// 主题化「路径行」：标题 + 可手填的路径输入框 + 「选择…」（可选「默认」按钮）。
///
/// 为什么做成控件：命令卡（工作目录）、歌词卡（本地歌词）、文件中转站（目标目录）各自手拼了
/// 同一套 TextBox + Button + 两列 Grid + 文件对话框，边距 / 初始目录 / 异常处理各写一遍，
/// 细节已经分叉（有的补初始目录、有的不补）。统一到一处后，插件只要
/// <c>form.AddRow("工作目录", new CardPathRow(...))</c> 一行。
///
/// 对话框放在这里而不是宿主：卡片设置没有 SettingsWindow 的 owner 与状态行，
/// 选路径失败只能进日志并保持原值——沿用现有「Warn 一条、值不动」的口径，不弹 MessageBox。
/// </summary>
public sealed class CardPathRow : Grid, ICardFormControl
{
    readonly TextBlock _label;
    readonly CardTextBox _box;
    readonly Button _browse;
    readonly Button _reset;
    readonly CardPathTarget _target;
    readonly string _filter;

    string _labelValue = "";

    public CardPathRow(string label = null, CardPathTarget target = CardPathTarget.File,
                       string filter = null, bool withReset = false)
    {
        _target = target;
        _filter = filter;

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { Margin = new Thickness(0, 0, 0, 3) };
        Children.Add(_label);
        SetRow(_label, 0);

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 手填和「选择…」写的是同一个属性：用户可以直接粘路径，也可以点按钮，
        // 两条入口都走 PathChanged，插件只订阅一个事件就够。
        _box = new CardTextBox { MinHeight = 30 };
        _box.TextChanged += (s, e) =>
        {
            Action<string> handler = PathChanged;
            if (handler is not null) handler(Path);
        };
        line.Children.Add(_box);
        SetColumn(_box, 0);

        _browse = new Button
        {
            Content = "选择…",
            MinHeight = 30,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _browse.Click += (s, e) => Browse();
        line.Children.Add(_browse);
        SetColumn(_browse, 1);

        if (withReset)
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _reset = new Button
            {
                Content = "默认",
                MinHeight = 30,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4),
                VerticalAlignment = VerticalAlignment.Center,
            };
            _reset.Click += (s, e) => Path = DefaultPath ?? "";
            line.Children.Add(_reset);
            SetColumn(_reset, 2);
        }

        Children.Add(line);
        SetRow(line, 1);

        Label = label;
        ApplyStyle(null, 8);
    }

    /// <summary>路径变化（手填 / 选择 / 默认 三条路径统一在这里通知）。</summary>
    public event Action<string> PathChanged;

    /// <summary>当前路径，空串 = 未设置（不在这里做存在性校验：路径可以稍后才创建）。</summary>
    public string Path
    {
        get => _box.Text ?? "";
        set => _box.Text = value ?? "";
    }

    /// <summary>「默认」按钮要恢复的值；空串 = 清空。</summary>
    public string DefaultPath { get; set; } = "";

    /// <summary>对话框标题；为空时按目标类型给默认标题。</summary>
    public string DialogTitle { get; set; }

    public string Label
    {
        get => _labelValue;
        set
        {
            _labelValue = value ?? "";
            HudTypography.Apply(_label, _labelValue);
            _label.Visibility = string.IsNullOrEmpty(_labelValue) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public CardTextBox InnerTextBox => _box;
    public Button BrowseButton => _browse;

    /// <summary>未要求「默认」按钮时为 null。</summary>
    public Button ResetButton => _reset;

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        StyleSettings current = style ?? new StyleSettings();
        Color foreground = CardPalette.TryColor(current.Foreground, CardPalette.FallbackForeground);
        FontFamily family = CardPalette.ResolveFont(current.FontFamily);

        _label.FontFamily = family;
        _label.FontSize = Math.Max(10, current.FontSize - 1);
        _label.Foreground = CardPalette.Brush(foreground, 0.72);

        _box.ApplyStyle(current, cornerRadius);

        // 按钮不自己铺颜色：主题里已有应用级 Button 样式，这里只把字体对齐到卡片，
        // 免得换主题后路径行与本行其它控件字体不一致。
        _browse.FontFamily = family;
        _browse.FontSize = Math.Max(10, current.FontSize - 1);
        if (_reset is not null)
        {
            _reset.FontFamily = family;
            _reset.FontSize = Math.Max(10, current.FontSize - 1);
        }
    }

    void Browse()
    {
        string current = Path.Trim();
        try
        {
            if (_target == CardPathTarget.Folder)
            {
                using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dialog.Description = TitleText("选择文件夹");
                    dialog.UseDescriptionForTitle = true;
                    dialog.ShowNewFolderButton = true;
                    string start = ResolveDirectory(current);
                    if (start is not null) dialog.SelectedPath = start;

                    // 取消不是失败：保持原值、不写日志，用户点了「取消」本来就该什么都不变。
                    if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    Path = dialog.SelectedPath;
                }
                return;
            }

            var fileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = TitleText("选择文件"),
                Filter = string.IsNullOrEmpty(_filter) ? "所有文件|*.*" : _filter,
                CheckFileExists = true,
            };
            string startDir = ResolveDirectory(current);
            if (startDir is not null) fileDialog.InitialDirectory = startDir;

            if (fileDialog.ShowDialog(Window.GetWindow(this)) != true) return;
            Path = fileDialog.FileName;
        }
        catch (Exception ex)
        {
            // 对话框起不来（COM 失效 / 权限 / 当前路径含非法字符）不能静默：
            // 否则用户点了「选择…」没有任何反应，只会以为按钮坏了。路径保持原值，不留半截状态。
            Log.Warn($"选择路径失败（{_target}）：{ex.Message}");
        }
    }

    string TitleText(string fallback) => string.IsNullOrWhiteSpace(DialogTitle) ? fallback : DialogTitle;

    /// <summary>对话框的起始目录：当前值是目录就用它，是文件就用它的父目录；解析不出就用默认位置。</summary>
    static string ResolveDirectory(string path)
    {
        if (path.Length == 0) return null;
        try
        {
            if (System.IO.Directory.Exists(path)) return path;
            string dir = System.IO.Path.GetDirectoryName(path);
            return !string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir) ? dir : null;
        }
        catch (Exception ex)
        {
            // 手填路径可能含非法字符：这里只决定对话框从哪儿打开，退回默认位置即可，不必打断用户。
            Log.Debug($"路径行初始目录解析失败：{ex.Message}");
            return null;
        }
    }
}
