using System.Windows;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「热键」页的剩余代码隐藏。
///
/// 2.51.1 阶段 2(2/6)：全局热键录制 / 清空、卡片动作面板已迁到
/// <c>src/Ui/Settings/Sections/HotkeysSection.cs</c>（分区 <c>hotkeys.global</c> 与扁平
/// <c>hotkeys.cards</c>）；这里只留「内容」页每张卡片的呼出热键清空，它属于内容页，不在热键分区范围内。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>「内容」页每张卡片的呼出热键清空。</summary>
    void ClearCardHotkeyClick(object sender, RoutedEventArgs e)
    {
        var element = sender as FrameworkElement;
        CardEditor editor = element is null ? null : element.DataContext as CardEditor;
        if (editor is null) return;

        editor.Hotkey = "";
    }
}
