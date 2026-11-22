using System;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 把旧式 <c>SectionTitle</c> + 后续控件自动包成可折叠的 <c>SettingsSection</c>。
///
/// 迁移期两套折叠逻辑共存：本类只处理 legacy 子树（尚未迁成模块分区的旧 XAML），
/// 模块分区自己就是 <see cref="SettingsSectionHost"/>（Expander），页宿主不会再包它。
/// 逻辑从 <c>SettingsWindow.Sections.cs</c> 原样搬出，包裹顺序 / 计数 / 动效都不变，
/// 这样旧页截图与迁移前一致，而页宿主也能对混排进来的 legacy 片段复用同一套规则。
/// </summary>
internal static class SettingsLegacySections
{
    /// <summary>
    /// 递归包裹 legacy 子树里的全部分区；返回新建的 Expander 数量。
    /// 样式缺失时返回 0 并记 Warn（与旧 <c>BuildCollapsibleSections</c> 的降级一致）。
    /// </summary>
    internal static int Wrap(DependencyObject root, Style titleStyle, Style sectionStyle)
    {
        if (root is null || titleStyle is null || sectionStyle is null) return 0;

        int count = 0;
        GroupSections(root, titleStyle, sectionStyle, ref count);
        return count;
    }

    static void GroupSections(DependencyObject root, Style titleStyle, Style sectionStyle, ref int count)
    {
        if (root is null) return;

        // 先递归子级：嵌套的“等高线”等分组会在自己的 StackPanel 里先包好，
        // 再作为父分组内容的一部分被搬走。
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject dependency) GroupSections(dependency, titleStyle, sectionStyle, ref count);
        }

        if (root is not StackPanel panel) return;

        int index = 0;
        while (index < panel.Children.Count)
        {
            if (panel.Children[index] is not TextBlock title || !ReferenceEquals(title.Style, titleStyle))
            {
                index++;
                continue;
            }

            var body = new StackPanel { Orientation = Orientation.Vertical };
            int next = index + 1;
            while (next < panel.Children.Count)
            {
                if (panel.Children[next] is TextBlock candidate && ReferenceEquals(candidate.Style, titleStyle))
                    break;

                UIElement element = panel.Children[next];
                panel.Children.RemoveAt(next);
                body.Children.Add(element);
            }

            var section = new Expander
            {
                Header = title.Text,
                Content = body,
                Style = sectionStyle,
                IsExpanded = true
            };

            // 2.45.3：初始就是展开的（不播入场），只挂用户后续的展开 / 收起。
            HookSectionMotion(section);

            panel.Children.RemoveAt(index);
            panel.Children.Insert(index, section);
            count++;
            index++;
        }
    }

    /// <summary>
    /// 折叠分组的高度动画。模板部件 <c>Body</c> 只有套用模板后才拿得到，
    /// 所以不在创建时解析，而是在事件里现取（每个分组只在自己被点开 / 收起时取一次）。
    /// </summary>
    static void HookSectionMotion(Expander section)
    {
        section.Expanded += (sender, e) => AnimateSectionBody(section, true);
        section.Collapsed += (sender, e) => AnimateSectionBody(section, false);
    }

    static void AnimateSectionBody(Expander section, bool expand)
    {
        if (section.Template?.FindName("Body", section) is not ContentPresenter body) return;
        SettingsMotion.AnimateSection(section, body, expand);
    }
}
