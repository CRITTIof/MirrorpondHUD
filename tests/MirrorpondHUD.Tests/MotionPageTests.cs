using System.Linq;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class MotionPageTests
{
    [Fact]
    public void MotionHasIndependentNavigationAndLeavesAppearance()
    {
        SettingsPageDefinition motion = SettingsSectionCatalog.Find("motion");
        Assert.NotNull(motion);
        Assert.Equal("动效", motion.Title);
        var context = new SettingsSectionContext();
        Assert.Contains(motion.Sections, factory => factory(context) is AppearanceMotionSection);
        Assert.DoesNotContain(SettingsSectionCatalog.Find("appearance").Sections,
            factory => factory(context) is AppearanceMotionSection);
        Assert.Equal(new[] { "content", "appearance", "motion", "data", "behavior", "hotkeys", "about" },
            SettingsSectionCatalog.Pages.Select(page => page.Id));
    }
}
