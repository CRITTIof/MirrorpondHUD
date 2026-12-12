using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 表单档位是设置页“像素级复刻”的几何契约：卡片设置继续用 118/8/12、提示上间距 3 且没有行内提示，
/// 宿主设置页迁移到 110/10/13、提示主模式 10、提示缩进 110 且把说明放进行内 Hint。
/// 旧页的说明并不是统一 10（还有 8 等例外），所以逐行可用 <see cref="CardFormRow.HintSpacing"/> 覆盖。
/// 这里锁住默认值、缩进与覆盖值，防止以后调整卡片行距时把设置页布局一起带偏（或反过来）。
/// </summary>
public sealed class SettingsFormProfileTests
{
    static string TextOf(TextBlock block) =>
        new TextRange(block.ContentStart, block.ContentEnd).Text;

    /// <summary>WPF 元素有线程亲和性，与 <see cref="TextCanvasLayoutTests"/> 一样在 STA 线程里跑。</summary>
    static void RunSta(Action action)
    {
        ExceptionDispatchInfo error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    [Fact]
    public void SettingsPageProfileMatchesVisualBaseline()
    {
        var p = SettingsFormProfile.SettingsPage;
        Assert.Equal(110, p.LabelWidth);
        Assert.Equal(10, p.RowSpacing);
        Assert.Equal(13, p.LabelFontSize);
        // 旧设置页「内容 → 提示」的主模式是 10；8 等例外由行级 HintSpacing 覆盖。
        Assert.Equal(10, p.HintSpacing);
        // 提示左缩进 110 = 对齐内容列（迁移前 Margin="110,0,0,10" 的说明）。
        Assert.Equal(110, p.HintIndent);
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
        Assert.Equal(0, p.HintIndent);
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
        Assert.Equal(0, p.HintIndent);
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
            HintIndent = 64,
        };
        Assert.Equal(132, custom.LabelWidth);
        Assert.Equal(6, custom.RowSpacing);
        Assert.Equal(11, custom.LabelFontSize);
        Assert.Equal(14, custom.HintSpacing);
        Assert.Equal(64, custom.HintIndent);
        // 自定义实例不能反过来改到两个静态档位。
        Assert.Equal(110, SettingsFormProfile.SettingsPage.LabelWidth);
        Assert.Equal(118, SettingsFormProfile.CardDefault.LabelWidth);
        Assert.Equal(10, SettingsFormProfile.SettingsPage.HintSpacing);
        Assert.Equal(3, SettingsFormProfile.CardDefault.HintSpacing);
        Assert.Equal(110, SettingsFormProfile.SettingsPage.HintIndent);
        Assert.Equal(0, SettingsFormProfile.CardDefault.HintIndent);
    }

    [Fact]
    public void SettingsPageProfileUsesHostFormStyles()
    {
        Assert.True(SettingsFormProfile.SettingsPage.UseHostStyles);
        Assert.True(SettingsFormProfile.SettingsPage.ShowInlineHint);
    }

    /// <summary>
    /// 行级覆盖：默认行吃档位主模式（缩进 110 + 上间距 10），例外行传 hintSpacing=8；
    /// 之后切回卡片档位，缩进随档位回到 0、例外间距仍保留自己的覆盖值。
    /// </summary>
    [Fact]
    public void AddRowAppliesHintIndentAndPerRowSpacingOverride() =>
        RunSta(() =>
        {
            var form = new CardSettingsForm { Profile = SettingsFormProfile.SettingsPage };
            CardFormRow byDefault = form.AddRow("默认间距", new Border(), "默认说明");
            CardFormRow overridden = form.AddRow("例外间距", new Border(), "例外说明", 8);

            Assert.Null(byDefault.HintSpacing);
            Assert.Equal(8.0, overridden.HintSpacing);

            // Maple 混排把文案拆进了 Inlines，TextBlock.Text 读回空串；按可见文本内容匹配。
            TextBlock defaultHint = byDefault.Children.OfType<TextBlock>()
                .Single(t => TextOf(t) == "默认说明");
            TextBlock overriddenHint = overridden.Children.OfType<TextBlock>()
                .Single(t => TextOf(t) == "例外说明");
            Assert.Equal(new Thickness(110, 10, 0, 0), defaultHint.Margin);
            Assert.Equal(new Thickness(110, 8, 0, 0), overriddenHint.Margin);

            // 切回卡片档位：缩进回到 0、主模式间距回到卡片兜底 3，行级间距覆盖不清零。
            form.Profile = SettingsFormProfile.CardDefault;
            Assert.Equal(new Thickness(0, 3, 0, 0), defaultHint.Margin);
            Assert.Equal(new Thickness(0, 8, 0, 0), overriddenHint.Margin);
        });
}
