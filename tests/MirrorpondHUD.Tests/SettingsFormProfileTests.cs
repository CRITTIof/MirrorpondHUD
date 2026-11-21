using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 表单档位是设置页“像素级复刻”的几何契约：卡片设置继续用 118/8/12 且没有行内提示，
/// 宿主设置页迁移到 110/10/13 且把 23 处说明放进行内 Hint。这里锁住两组默认值，
/// 防止以后调整卡片行距时把设置页布局一起带偏（或反过来）。
/// </summary>
public sealed class SettingsFormProfileTests
{
    [Fact]
    public void SettingsPageProfileMatchesVisualBaseline()
    {
        var p = SettingsFormProfile.SettingsPage;
        Assert.Equal(110, p.LabelWidth);
        Assert.Equal(10, p.RowSpacing);
        Assert.Equal(13, p.LabelFontSize);
        Assert.True(p.ShowInlineHint);
        Assert.Equal(118, SettingsFormProfile.CardDefault.LabelWidth);
    }

    [Fact]
    public void CardDefaultProfileKeepsCardGeometry()
    {
        var p = SettingsFormProfile.CardDefault;
        Assert.Equal(118, p.LabelWidth);
        Assert.Equal(8, p.RowSpacing);
        Assert.Equal(12, p.LabelFontSize);
        Assert.False(p.ShowInlineHint);
        // 卡片档位在设置窗的编辑器里也用；外观必须继续来自卡片调色板，不能被宿主样式接管。
        Assert.False(p.UseHostStyles);
    }

    [Fact]
    public void NewProfileStartsWithCardGeometry()
    {
        var p = new SettingsFormProfile();
        Assert.Equal(118, p.LabelWidth);
        Assert.Equal(8, p.RowSpacing);
        Assert.Equal(12, p.LabelFontSize);
        Assert.False(p.ShowInlineHint);
        Assert.False(p.UseHostStyles);
    }

    [Fact]
    public void StaticProfilesAreIndependentInstances()
    {
        Assert.NotSame(SettingsFormProfile.CardDefault, SettingsFormProfile.SettingsPage);

        var custom = new SettingsFormProfile { LabelWidth = 132, RowSpacing = 6, LabelFontSize = 11 };
        Assert.Equal(132, custom.LabelWidth);
        Assert.Equal(6, custom.RowSpacing);
        Assert.Equal(11, custom.LabelFontSize);
        // 自定义实例不能反过来改到两个静态档位。
        Assert.Equal(110, SettingsFormProfile.SettingsPage.LabelWidth);
        Assert.Equal(118, SettingsFormProfile.CardDefault.LabelWidth);
    }

    [Fact]
    public void SettingsPageProfileUsesHostFormStyles()
    {
        Assert.True(SettingsFormProfile.SettingsPage.UseHostStyles);
        Assert.True(SettingsFormProfile.SettingsPage.ShowInlineHint);
    }
}
