using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 一个设置页的分区目录项（设计 §5.1）：页标识 + 分区工厂列表。
///
/// A6-02：这里原来还带 Title / IconGlyph，唯一的消费者是页宿主的一行失败文案，
/// 而导航标题与图标从头到尾只认 XAML 的左栏 <c>ListBoxItem</c> 与 <c>TabItem</c>（含 Tag 码位）。
/// 同一件事写两处，改 XAML 那行就会让目录里的字符串悄悄过期，所以字段直接删除，
/// 导航继续归 XAML：本目录只负责「页标识 → 分区工厂」。
///
/// 为什么分区是工厂而不是实例：分区会持有本窗口的控件引用与「是否已创建」状态，
/// 两个设置窗（或关闭重开）必须拿到各自的一份；目录本身只做静态注册，不缓存运行时对象。
/// 注册全部显式写在 <see cref="SettingsSectionCatalog"/> 里，不做反射扫描。
/// </summary>
internal sealed class SettingsPageDefinition
{
    public SettingsPageDefinition(string id,
                                  params Func<SettingsSectionContext, ISettingsSection>[] sections)
    {
        Id = id ?? "";
        Sections = Array.AsReadOnly(sections ?? Array.Empty<Func<SettingsSectionContext, ISettingsSection>>());
    }

    /// <summary>页标识，例如 <c>behavior</c>；供窗口按页取定义。</summary>
    public string Id { get; }

    /// <summary>分区工厂；页宿主按注册顺序实例化，再按 <see cref="ISettingsSection.Order"/> 稳定排序。</summary>
    public IReadOnlyList<Func<SettingsSectionContext, ISettingsSection>> Sections { get; }
}
