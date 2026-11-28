using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class SystemThemeIconsTests
{
    [Theory]
    [InlineData(true, "assets/MirrorpondHUDLogoBlack.ico")]
    [InlineData(false, "assets/MirrorpondHUDLogoWhite.ico")]
    public void ShellThemeSelectsContrastingLogo(bool light, string expected) =>
        Assert.Equal(expected, SystemThemeIcons.AssetFor(light));

    [Theory]
    [InlineData(0x001A, true)]
    [InlineData(0x031A, true)]
    [InlineData(0x0200, false)]
    public void OnlyThemeNotificationsRefreshIcons(int message, bool expected) =>
        Assert.Equal(expected, SystemThemeIcons.IsThemeMessage(message));
}
