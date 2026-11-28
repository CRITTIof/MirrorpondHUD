using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class DataMeterTransitionTests
{
    [Fact]
    public void FirstFrameAndDisabledMotionSnapWithoutInventingData()
    {
        var transition = new DataMeterTransition();
        transition.SetTarget(40, 0, 220, true);
        Assert.Equal(40, transition.Value);
        Assert.False(transition.Active);
        transition.SetTarget(80, 10, 220, false);
        Assert.Equal(80, transition.Value);
        Assert.False(transition.Active);
    }

    [Fact]
    public void NewSampleContinuesFromDisplayedValueAndReachesExactTarget()
    {
        var transition = new DataMeterTransition();
        transition.SetTarget(0, 0, 200, true);
        transition.SetTarget(100, 0, 200, true);
        double halfway = transition.Sample(100);
        Assert.InRange(halfway, 50, 99);
        transition.SetTarget(20, 100, 200, true);
        Assert.Equal(halfway, transition.Value);
        Assert.InRange(transition.Sample(200), 20, halfway);
        Assert.Equal(20, transition.Sample(300));
        Assert.False(transition.Active);
    }

    [Fact]
    public void SameTargetDoesNotRestartClockAndFinishStopsHiddenWork()
    {
        var transition = new DataMeterTransition();
        transition.SetTarget(0, 0, 200, false);
        transition.SetTarget(1, 0, 200, true);
        transition.SetTarget(1, 180, 200, true);
        Assert.Equal(1, transition.Sample(200));
        transition.SetTarget(0, 200, 200, true);
        transition.Finish();
        Assert.Equal(0, transition.Sample(210));
        Assert.False(transition.Active);
        transition.SetTarget(double.NaN, 220, 200, false);
        Assert.Equal(0, transition.Value);
    }

    [Theory]
    [InlineData(-1, 80)]
    [InlineData(220, 220)]
    [InlineData(9999, 1000)]
    public void SettingsNormalizeAndSerializeMeterMotion(int input, int expected)
    {
        var settings = new Settings();
        settings.Behavior.DataMeterMotion = false;
        settings.Behavior.DataMeterDurationMs = input;
        settings.Normalize();
        Settings clone = Json.Deserialize<Settings>(Json.Serialize(settings));
        Assert.Equal(expected, clone.Behavior.DataMeterDurationMs);
        Assert.False(clone.Behavior.DataMeterMotion);
    }
}
