using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗里与「行为」页相关、但仍由宿主持有的小工具：光标样式 / 卡片滑入取值、清除按键记录。
///
/// 2.51.1 阶段 2(1/6) 起，行为页的窗口 / 启动 / 诊断 / 文件四个分区已迁成
/// <c>src/Ui/Settings/Sections/BehaviorSections.cs</c> 里的模块：位置应用、打开配置目录 / 日志、
/// 锚点同步、开机自启 / 托盘开关都随分区搬走，宿主不再持有这些控件。
/// 留下的光标 / 滑入取值属于「外观」页的启动引导与动效分区，尚未迁移。
/// </summary>
public partial class SettingsWindow
{
    static int CursorIndex(string value)
    {
        switch (Settings.NormalizeCursor(value))
        {
            case "None": return 0;
            case "Bar": return 2;
            case "Underline": return 3;
            case "Outline": return 4;
            default: return 1;
        }
    }

    static int CardSlideIndex(string value)
    {
        switch (Settings.NormalizeCardSlide(value))
        {
            case "Left": return 1;
            case "Right": return 2;
            case "Follow": return 3;
            default: return 0;
        }
    }

    string CardSlideTag()
    {
        var item = CardSlideCombo.SelectedItem as ComboBoxItem;
        return Settings.NormalizeCardSlide(item is null ? null : item.Tag as string);
    }

    string CursorTag()
    {
        var item = CursorStyleCombo.SelectedItem as ComboBoxItem;
        return item is null ? "Block" : Settings.NormalizeCursor(item.Tag as string);
    }

    void ClearKeysClick(object sender, RoutedEventArgs e)
    {
        if (_onClearKeys is not null) _onClearKeys();
        StatusText.Text = "按键记录已清空";
    }
}
