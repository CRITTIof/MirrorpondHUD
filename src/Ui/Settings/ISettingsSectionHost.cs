using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 分区容器的公共面：普通分区是 <see cref="SettingsSectionHost"/>（Expander 外壳 + 懒创建），
/// 扁平分区是 <see cref="SettingsFlatSectionHost"/>（无外壳、构造即实化）。页宿主只依赖这个接口，
/// 排序 / Reload / Commit / Validate / 外观刷新的转发逻辑对两种容器完全一致。
/// </summary>
internal interface ISettingsSectionHost
{
    /// <summary>分区模块本体；页宿主按它读 Order / IsFlat 与可选扩展接口。</summary>
    ISettingsSection Section { get; }

    /// <summary>主体是否已经创建；未创建的分区不参与 Reload / Commit / Validate。</summary>
    bool IsBodyCreated { get; }

    /// <summary>设置被替换后的刷新；未创建时只更新上下文。</summary>
    void Reload(Settings settings);

    /// <summary>外观令牌变化的轻量刷新；未创建时只同步上下文。</summary>
    void RefreshAppearance(StyleSettings style);

    /// <summary>保存前提交延迟编辑。</summary>
    void CommitPendingEdits();

    /// <summary>保存前校验；未创建时视为通过。</summary>
    string Validate(Settings settings);
}
