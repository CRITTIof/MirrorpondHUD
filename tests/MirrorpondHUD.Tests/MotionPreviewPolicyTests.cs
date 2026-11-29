using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class MotionPreviewPolicyTests
{
    [Fact]
    public void PreviewHonorsReducedMotionAndOffWithoutChangingDraft()
    {
        var settings = new Settings();
        Assert.True(CardMotionPreview.CanAnimate(settings));
        settings.Behavior.ReduceMotion = true;
        Assert.False(CardMotionPreview.CanAnimate(settings));
        settings.Behavior.ReduceMotion = false;
        settings.Style.MotionProfile = "Off";
        Assert.False(CardMotionPreview.CanAnimate(settings));
        Assert.Equal("Off", settings.Style.MotionProfile);
    }
}
