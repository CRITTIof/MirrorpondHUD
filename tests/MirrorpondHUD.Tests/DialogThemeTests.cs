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
        Assert.Null(HudDialogTheme.ForOwner(false, oldCard, true, owner));
    });

    [Fact]
    public void ExternalDialogAlwaysUsesNeutralPalette()
    {
        var card = new StyleSettings { Background = "#111122", Foreground = "#FFEEDD", Accent = "#FF00FF" };
        var theme = HudDialogTheme.Resolve(HudDialogTheme.ForOwner(false, card, true), true);

        Assert.Equal(Colors.White, theme.Surface);
        Assert.Equal(Colors.Black, theme.Text);
        Assert.Equal(Colors.Black, theme.AccentColor);
        Assert.Equal(Colors.White, theme.AccentInk);
        Assert.True(theme.IsNeutral);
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
