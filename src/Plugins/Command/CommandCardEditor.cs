using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 命令行卡片的设置区块：工具 / 自定义命令 / 工作目录 / 返回内容上限 / 提示符预览。
///
/// 以前这 8 个属性住在 <c>CardEditor</c>、面板住在 <c>SettingsWindow.xaml</c>，
/// 新增一种带设置的卡片就要同时改那两个大文件；现在布局与读写都在模块里，
/// 宿主只提供一个 <see cref="ContentControl"/> 来摆这块内容。
///
/// A3-03：设置行统一走 UiKit 的 <see cref="CardSettingsForm"/>（AddRow / AddSelect / AddToggle），
/// 不再在本文件里自造 Row / Title / Hint 与 88px 标签列 —— 那套几何和其余卡片的两套表单对不上，
/// 标签列宽由档位（CardDefault = 118）统一给出。
/// </summary>
internal static class CommandCardEditor
{
    public static FrameworkElement Create(CardSettings config, Action onChanged)
    {
        CommandSettings command = CommandCard.CommandOf(config);
        var notifier = new CardEditorNotifier(onChanged);
        var pending = new List<Action>();

        var form = new CardSettingsForm();
        var root = new CommandEditorPanel(form, pending);

        var preview = new TextBlock
        {
            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = ResourceBrush("TextSecondary", Brushes.Gray),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        Action commit = () =>
        {
            config.SetExtras(CommandCard.SettingsKey, command);
            preview.Text = PromptOf(command);
            notifier.MarkChanged();
        };

        form.AddDescription("命令行工具");

        // ---------- 工具 ----------
        string[] shellLabels = { "命令提示符（CMD）", "Windows PowerShell（PWSH）", "PowerShell 7（PWSH7）", "自定义" };
        CardSelect shell = form.AddSelect("工具", shellLabels, shellLabels[ShellIndex(command.Shell)]);

        TextBox customShell = form.AddText("自定义命令", command.CustomShell ?? "");
        customShell.IsEnabled = Settings.NormalizeShell(command.Shell) == "custom";
        customShell.ToolTip = "用 {cmd} 代表输入的命令，例如 pwsh.exe -NoProfile -Command {cmd}";

        // 事件与提交时机与迁移前一致：只换行容器，不换控件类型，也不改落盘字段。
        shell.SelectionChanged += label =>
        {
            command.Shell = ShellFromIndex(Array.IndexOf(shellLabels, label));
            customShell.IsEnabled = Settings.NormalizeShell(command.Shell) == "custom";
            commit();
        };

        customShell.TextChanged += (s, e) =>
        {
            command.CustomShell = customShell.Text ?? "";
            commit();
        };

        // ---------- 工作目录 ----------
        // A3-10：路径行统一用 UiKit 的 CardPathRow —— 对话框、初始目录、取消静默、
        // 异常 Warn 保留原值都在控件里，本文件不再手拼 TextBox + 两列 Grid + FolderBrowserDialog。
        var workDir = new CardPathRow(null, CardPathTarget.Folder, null, withReset: true)
        {
            DialogTitle = "选择这张命令行卡片的工作目录",
        };
        workDir.InnerTextBox.ToolTip = "留空 = 用户主目录";
        workDir.Path = command.WorkingDirectory ?? "";
        workDir.PathChanged += value =>
        {
            command.WorkingDirectory = value ?? "";
            commit();
        };
        form.AddRow("工作目录", workDir);

        CardToggle disableIme = form.AddToggle("输入法", command.DisableIme);
        // 设置页的字体与前景交给动态资源，避免卡片配色盖住当前明暗主题。
        disableIme.ClearValue(Control.ForegroundProperty);
        disableIme.ClearValue(Control.FontFamilyProperty);
        disableIme.ClearValue(Control.FontSizeProperty);
        disableIme.Checked += (s, e) => { command.DisableIme = true; commit(); };
        disableIme.Unchecked += (s, e) => { command.DisableIme = false; commit(); };

        // ---------- 返回内容上限 ----------
        var maxLines = NumberBox(command.MaxLines.ToString("0"), 60,
            "单条命令的输出超过这个行数就只留最后几行；面板本身可以滚动，这个值只是兜底上限");
        var timeout = NumberBox(command.TimeoutSeconds.ToString("0"), 56, "命令超过这个秒数就中止");

        BindInt(maxLines, () => command.MaxLines, v => { command.MaxLines = v; commit(); }, pending);
        BindInt(timeout, () => command.TimeoutSeconds, v => { command.TimeoutSeconds = v; commit(); }, pending);

        var limits = new WrapPanel { Orientation = Orientation.Horizontal };
        limits.Children.Add(new TextBlock { Text = "输出最多保留", VerticalAlignment = VerticalAlignment.Center });
        limits.Children.Add(maxLines);
        limits.Children.Add(new TextBlock
        {
            Text = "行 · 超时",
            Margin = new Thickness(6, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        limits.Children.Add(timeout);
        limits.Children.Add(new TextBlock { Text = "秒", VerticalAlignment = VerticalAlignment.Center });

        form.AddRow("返回内容", limits);

        // ---------- 提示符预览 ----------
        form.AddRow("提示符", preview);

        preview.Text = PromptOf(command);
        return root;
    }

    /// <summary>
    /// 设置区块根元素：宿主对 <c>CreateEditor</c> 的根元素有两个要求 ——
    /// <see cref="ICardEditorCommit"/>（P-25：保存前补提交数字框草稿）与 <see cref="ICardFormControl"/>
    /// （换肤时统一套样式，返回 false 会让设置窗整块重建、丢掉输入焦点）。
    /// <see cref="CardSettingsForm"/> 是 sealed 且只管布局，所以外面包一层只做转发的堆栈面板。
    /// </summary>
    sealed class CommandEditorPanel : StackPanel, ICardEditorCommit, ICardFormControl
    {
        readonly CardSettingsForm _form;
        readonly List<Action> _pending;

        public CommandEditorPanel(CardSettingsForm form, List<Action> pending)
        {
            _form = form;
            _pending = pending;
            Children.Add(form);
        }

        public void CommitPendingEdits()
        {
            foreach (Action apply in _pending) apply();
        }

        public void ApplyStyle(StyleSettings style, double cornerRadius) => _form.ApplyStyle(style, cornerRadius);
    }

    static string PromptOf(CommandSettings command)
    {
        try { return CommandRunner.BuildPrompt(command); }
        catch (Exception ex) { return $"(预览失败: {ex.Message})"; }
    }

    static int ShellIndex(string shell)
    {
        switch (Settings.NormalizeShell(shell))
        {
            case "powershell": return 1;
            case "pwsh": return 2;
            case "custom": return 3;
            default: return 0;
        }
    }

    static string ShellFromIndex(int index) => index == 1 ? "powershell" : index == 2 ? "pwsh" : index == 3 ? "custom" : "cmd";

    /// <summary>数字框：回车或失焦时提交；填的不是数字就还原成当前值（并留一条 Warn，不静默）。</summary>
    static void BindInt(TextBox box, Func<int> get, Action<int> set, List<Action> pending)
    {
        Action apply = () =>
        {
            // A3-06：解析口径直接复用 UiKit（CardNumberInput.TryParseNumber：先当前文化、再不变文化），
            // 插件不再各写一套 int.TryParse。两遍都读不出来时不能静默回落 —— 那正是
            // 「设置看起来保存了、值却不对」的来源，所以还原成当前值并记一条 Warn。
            if (CardNumberInput.TryParseNumber(box.Text, out double number))
            {
                set((int)Math.Round(number, MidpointRounding.AwayFromZero));
                return;
            }

            Log.Warn($"数字框内容不是数字，已还原为 {get():0}: {(box.Text ?? "").Trim()}");
            box.Text = get().ToString("0");
        };

        // P-25：用户打完数字直接点「确定」时数字框可能还没失焦，保存前由宿主统一补提交。
        pending.Add(apply);

        box.LostFocus += (s, e) => apply();
        box.KeyDown += (s, e) => { if (e.Key == Key.Enter) apply(); };
    }

    static TextBox NumberBox(string text, double width, string tooltip) => new TextBox
    {
        Text = text,
        Width = width,
        MinHeight = 30,
        VerticalContentAlignment = VerticalAlignment.Center,
        ToolTip = tooltip
    };

    static Brush ResourceBrush(string key, Brush fallback)
    {
        try
        {
            if (Application.Current is null) return fallback;
            return (Application.Current.TryFindResource(key) as Brush) ?? fallback;
        }
        catch (Exception ex)
        {
            // 资源字典还没建好时（自检 / 截图早期）退回兜底色；原因留底但不打断布局。
            Log.Debug($"取主题资源 {key} 失败，使用兜底画刷: {ex.GetType().Name}: {ex.Message}");
            return fallback;
        }
    }
}
