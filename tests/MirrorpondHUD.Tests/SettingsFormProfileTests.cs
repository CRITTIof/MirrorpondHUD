using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 表单档位是设置页“像素级复刻”的几何契约：卡片设置继续用 118/8/12、提示上间距 3 且没有行内提示，
/// 宿主设置页迁移到 110/10/13、提示上间距 10 且把 23 处说明放进行内 Hint。这里锁住两组默认值，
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
        // 迁移前设置页「内容 → 提示」实际间距是 10（行容器底距）；固定 3px 会让 23 处说明紧 7px。
        Assert.Equal(10, p.HintSpacing);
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
        // 卡片设置没有行内提示，3 只是自定义档位打开提示时的兜底间距。
        Assert.Equal(3, p.HintSpacing);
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
        Assert.Equal(3, p.HintSpacing);
        Assert.False(p.ShowInlineHint);
        Assert.False(p.UseHostStyles);
    }

    [Fact]
    public void StaticProfilesAreIndependentInstances()
    {
        Assert.NotSame(SettingsFormProfile.CardDefault, SettingsFormProfile.SettingsPage);

        var custom = new SettingsFormProfile
        {
            LabelWidth = 132,
            RowSpacing = 6,
            LabelFontSize = 11,
            HintSpacing = 14,
        };
        Assert.Equal(132, custom.LabelWidth);
        Assert.Equal(6, custom.RowSpacing);
        Assert.Equal(11, custom.LabelFontSize);
        Assert.Equal(14, custom.HintSpacing);
        // 自定义实例不能反过来改到两个静态档位。
        Assert.Equal(110, SettingsFormProfile.SettingsPage.LabelWidth);
        Assert.Equal(118, SettingsFormProfile.CardDefault.LabelWidth);
        Assert.Equal(10, SettingsFormProfile.SettingsPage.HintSpacing);
        Assert.Equal(3, SettingsFormProfile.CardDefault.HintSpacing);
    }

    [Fact]
    public void SettingsPageProfileUsesHostFormStyles()
    {
        Assert.True(SettingsFormProfile.SettingsPage.UseHostStyles);
        Assert.True(SettingsFormProfile.SettingsPage.ShowInlineHint);
    }
}
