using System.Windows.Media;
using System;
using System.Windows;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class DialogThemeTests
{
    [Fact]
    public void OwnerThemeIsReadAgainAfterSwitchingModes() => ParticleContainmentTests.RunSta(() =>
    {
        var owner = new Window();
        var oldCard = new StyleSettings { Background = "#001122" };
        var current = new StyleSettings { Background = "#FAFAFA", Foreground = "#101010" };
        owner.Resources["HudDialogStyleProvider"] = new Func<StyleSettings>(() => current);
        Assert.Same(current, HudDialogTheme.ForOwner(true, oldCard, true, owner));
        current = new StyleSettings { Background = "#141414", Foreground = "#EFEFEF" };
        Assert.Same(current, HudDialogTheme.ForOwner(true, oldCard, false, owner));
        // C10：没有可见 owner 时不再丢弃调用方样式（原实现这里返回 null，导致外部弹窗永远中性白）。
        Assert.Same(oldCard, HudDialogTheme.ForOwner(false, oldCard, true, owner));
    });

    [Fact]
    public void ExternalDialogKeepsCallerStyleInsteadOfFallingBackToNeutral()
    {
        // C10 契约：owner=null 只影响“居中与置顶”，不再影响配色；显式样式必须原样生效。
        var card = new StyleSettings { Background = "#111122", Foreground = "#FFEEDD", Accent = "#FF00FF" };
        var theme = HudDialogTheme.Resolve(HudDialogTheme.ForOwner(false, card, true), true);

        Assert.False(theme.IsNeutral);
        Assert.Equal(Color.FromRgb(0x11, 0x11, 0x22), theme.Surface);
        Assert.Equal(Color.FromRgb(0xFF, 0xEE, 0xDD), theme.Text);
        Assert.Equal(Color.FromRgb(0xFF, 0x00, 0xFF), theme.AccentColor);
    }

    [Fact]
    public void NeutralPaletteIsOnlyTheLastResortWhenNoProviderIsRegistered()
    {
        // 宿主（真实进程 / 自检）总会注册应用级 provider；单元测试进程里没有 Application 时才是纯兜底场景。
        if (Application.Current?.TryFindResource(HudDialog.ThemeProviderKey) is Func<StyleSettings>) return;

        var theme = HudDialogTheme.Resolve(HudDialogTheme.ForOwner(false, null, false), false);

        Assert.True(theme.IsNeutral);
        Assert.Equal(Colors.White, theme.Surface);
        Assert.Equal(Colors.Black, theme.Text);
        Assert.Equal(Colors.Black, theme.AccentColor);
    }

    [Fact]
    public void InternalDialogUsesCurrentThemeTokens()
    {
        var style = new StyleSettings
        {
            Background = "#192028", Foreground = "#F0E8D0", Accent = "#24CCE0",
            Danger = "#E04050", Muted = "#A0B0C0", Border = "#405060", Panel = "#293038"
        };
        var theme = HudDialogTheme.Resolve(HudDialogTheme.ForOwner(true, style, false), false);

        Assert.Equal(Color.FromRgb(0x19, 0x20, 0x28), theme.Surface);
        Assert.Equal(Color.FromRgb(0xF0, 0xE8, 0xD0), theme.Text);
        Assert.Equal(Color.FromRgb(0x24, 0xCC, 0xE0), theme.AccentColor);
        Assert.Equal(Color.FromRgb(0xE0, 0x40, 0x50), theme.DangerColor);
        Assert.Equal(Color.FromRgb(0x40, 0x50, 0x60), theme.Line);
        Assert.False(theme.IsNeutral);
    }

    [Fact]
    public void AccentTextRemainsReadableOnDarkAndLightButtons()
    {
        Assert.Equal(Colors.White, HudDialogTheme.Resolve(new StyleSettings { Accent = "#000000" }, false).AccentInk);
        Assert.Equal(Colors.Black, HudDialogTheme.Resolve(new StyleSettings { Accent = "#FFFFFF" }, true).AccentInk);
    }

    [Fact]
    public void PopupSurfaceUsesDwmRadius() => Assert.Equal(8, HudDialogSurface.Radius);
}
