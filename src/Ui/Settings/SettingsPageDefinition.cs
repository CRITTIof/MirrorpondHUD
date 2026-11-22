using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 一个设置页的分区目录项（设计 §5.1）：标题 / 图标 + 分区工厂列表。
///
/// 为什么分区是工厂而不是实例：分区会持有本窗口的控件引用与「是否已创建」状态，
/// 两个设置窗（或关闭重开）必须拿到各自的一份；目录本身只做静态注册，不缓存运行时对象。
/// 注册全部显式写在 <see cref="SettingsSectionCatalog"/> 里，不做反射扫描。
/// </summary>
internal sealed class SettingsPageDefinition
{
    public SettingsPageDefinition(string id, string title, string iconGlyph,
                                  params Func<SettingsSectionContext, ISettingsSection>[] sections)
    {
        Id = id ?? "";
        Title = title ?? "";
        IconGlyph = iconGlyph ?? "";
        Sections = Array.AsReadOnly(sections ?? Array.Empty<Func<SettingsSectionContext, ISettingsSection>>());
    }

    /// <summary>页标识，例如 <c>behavior</c>；供窗口按页取定义。</summary>
    public string Id { get; }

    /// <summary>页标题；目前只用于日志 / 调试，导航仍由 XAML 的 TabItem 头承担。</summary>
    public string Title { get; }

    /// <summary>导航图标字形（与 XAML TabItem.Tag 同源，留给 M5/M6 的页壳收口）。</summary>
    public string IconGlyph { get; }

    /// <summary>分区工厂；页宿主按注册顺序实例化，再按 <see cref="ISettingsSection.Order"/> 稳定排序。</summary>
    public IReadOnlyList<Func<SettingsSectionContext, ISettingsSection>> Sections { get; }
}
