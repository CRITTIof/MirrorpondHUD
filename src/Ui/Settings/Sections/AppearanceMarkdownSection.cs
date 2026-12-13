using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>复用表单、下拉和数字行，单独维护 Markdown 排版，不把编辑器状态混进渲染控件。</summary>
internal sealed class AppearanceMarkdownSection : SettingsSectionBase, ISettingsSectionPendingEdits
{
    static readonly string[] Categories = { "正文", "一级标题", "二级标题", "三级标题", "四级标题", "五级标题", "六级标题", "代码" };
    SettingsSectionContext _context;
    CardSelect _category;
    TextBox _font;
    CardToggle _bold;
    AppearanceNumberRow _size;
    AppearanceNumberRow _height;
    int _index;
    bool _syncing;

    public override string Id => "appearance.markdown";
    public override string Title => "Markdown";
    public override int Order => 18;

    MarkdownTextStyle Current => _context.Settings.Style.Markdown.GetTextStyle(_index);

    public override FrameworkElement CreateView(SettingsSectionContext context)
    {
        _context = context;
        var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };
        _category = form.AddSelect("文字类别", Categories, Categories[0]);
        _category.SelectionChanged += value =>
        {
            if (_syncing) return;
            CommitPendingEdits();
            _index = Math.Max(0, Array.IndexOf(Categories, value));
            Fill();
        };
        _font = form.AddText("字体", "", 300);
        _font.ToolTip = "输入字体名称；留空时正文跟随全局字体，标题跟随正文，代码使用主题等宽字体";
        _font.TextChanged += (sender, e) => Write(text => text.FontFamily = _font.Text.Trim(), true);
        _size = AppearanceNumberRow.Add(form, "字号", null, 0, 6, 96, 0, "0.##",
            (value, notify) => Write(text => text.FontSize = value, notify), new Thickness(0, 0, 0, 10));
        _bold = form.AddToggle("加粗");
        _bold.Checked += (sender, e) => Write(text => text.Bold = true, true);
        _bold.Unchecked += (sender, e) => Write(text => text.Bold = false, true);
        _height = AppearanceNumberRow.Add(form, "行高", null, 0, 0, 160, 0, "0.##",
            (value, notify) => Write(text => text.LineHeight = value, notify), new Thickness(0, 0, 0, 10));
        form.AddDescription("行高 0 为自动行距。");
        Reload(context.Settings);
        return form;
    }

    void Write(Action<MarkdownTextStyle> write, bool notify)
    {
        if (_syncing || _context?.Settings?.Style is null) return;
        write(Current);
        if (notify) _context.AppearanceChanged?.Invoke();
    }

    void Fill()
    {
        _syncing = true;
        try
        {
            MarkdownTextStyle text = Current;
            _category.SelectedIndex = _index;
            _font.Text = text.FontFamily;
            _size.SetValue(text.FontSize);
            _bold.IsChecked = text.Bold;
            _height.SetValue(text.LineHeight);
        }
        finally { _syncing = false; }
    }

    public override void Reload(Settings settings)
    {
        if (settings?.Style?.Markdown is null || _font is null) return;
        // 重绑到新树：Reload 的语义就是「换一棵树」，分区自己也必须跟上，
        // 不能只依赖页宿主先赋值（直接调用分区 Reload 的路径同样要正确）。
        _context.Settings = settings;
        // 读取不归一，落盘前归一：Normalize 会改写调用方传进来的共享工作树（判脏探测副本
        // 也会被顺手改掉），Markdown 的归一只由保存链路 Settings.Normalize()（ReadUiCore → Normalize）负责。
        Fill();
    }

    public override void CommitPendingEdits()
    {
        _size?.CommitPendingEdits();
        _height?.CommitPendingEdits();
    }

    public bool HasPendingEdits => _size is not null && (Pending(_size, Current.FontSize) || Pending(_height, Current.LineHeight));

    static bool Pending(AppearanceNumberRow row, double saved) =>
        double.TryParse(row.Box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
        && double.IsFinite(value) && Math.Clamp(value, row.Slider.Minimum, row.Slider.Maximum) != saved;
}
