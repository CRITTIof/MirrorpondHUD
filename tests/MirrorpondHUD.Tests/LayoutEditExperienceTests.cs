using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using System.Windows;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

[Collection("布局与热键体验")]
public sealed class LayoutEditExperienceTests
{
    [Theory]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl++A")]
    [InlineData("Ctrl+LeftCtrl")]
    public void RejectsAmbiguousHotkey(string combination) => Assert.False(HotkeyManager.TryParse(combination, out _, out _));

    [Fact]
    public void SharedBindingsUseParsedIdentity()
    {
        var settings = new Settings();
        settings.Hotkeys.ToggleOverlay = "Control+F8";
        settings.Hotkeys.OpenSettings = "Ctrl+F8";
        settings.Hotkeys.ToggleLock = "F9";
        Assert.Equal(2, HotkeyFeedback.CountBindings(settings, "Ctrl+F8"));
    }

    [Fact]
    public void SnapUsesSafeMarginAndCenter()
    {
        Assert.Equal(new Point(16, 16), LayoutEditGeometry.Snap(new Point(20, 18), new Size(200, 100), new Size(1000, 800)));
        Assert.Equal(new Point(400, 350), LayoutEditGeometry.Snap(new Point(405, 345), new Size(200, 100), new Size(1000, 800)));
        Assert.Equal(new Point(784, 684), LayoutEditGeometry.Snap(new Point(1000, 900), new Size(200, 100), new Size(1000, 800)));
    }

    [Fact]
    public void OversizedCardRemainsReachable() => Assert.Equal(new Point(0, 0),
        LayoutEditGeometry.Snap(new Point(100, 100), new Size(1200, 900), new Size(1000, 800)));

    [Fact]
    public void FiveGuidesShareDrawingAndEdgeOrCenterSnapping()
    {
        Assert.Equal(new[] { 16d, 258, 500, 742, 984 }, LayoutEditGeometry.Guides(1000));
        // 左边、中心、右边均能对齐同一条四分之一线。
        foreach (double left in new[] { 258d, 158, 58 })
            Assert.Equal(left, LayoutEditGeometry.Snap(new Point(left + 3, 16), new Size(200, 100), new Size(1000, 800)).X);
        Assert.Equal(258, LayoutEditGeometry.Snap(new Point(268, 16), new Size(200, 100), new Size(1000, 800)).X);
        Assert.Equal(280, LayoutEditGeometry.Snap(new Point(280, 16), new Size(200, 100), new Size(1000, 800)).X);
        Assert.All(LayoutEditGeometry.Guides(20), line => Assert.Equal(10d, line));
    }

    [Fact]
    public void EndingEditRecomputesRightEdgeFromRestoredAnchor() => ParticleContainmentTests.RunSta(() =>
    {
        var settings = new Settings();
        // C3：右对齐的唯一真源是 Overlay.HorizontalAnchor；Style.CardAlign 只剩迁移入口。
        settings.Overlay.HorizontalAnchor = Settings.HAnchorRight;
        settings.Overlay.X = 20;
        var layout = new CardLayoutCoordinator(new List<CardSlot>(), () => settings, () => false, Dispatcher.CurrentDispatcher);
        layout.Layout();
        FieldInfo edge = typeof(CardLayoutCoordinator).GetField("_rightEdge", BindingFlags.NonPublic | BindingFlags.Instance);
        edge.SetValue(layout, 900d);
        layout.EndDrag(null, null);
        Assert.Equal(20d, (double)edge.GetValue(layout));
    });

    [Fact]
    public void PersistenceObservesRestoredAnchorBeforeWriting()
    {
        double anchor = 700;
        var edit = new FinishAction(() => anchor = 20);
        double saved = LayoutEditPersistence.Run(edit, () => anchor);
        Assert.Equal(20, saved);
    }

    [Fact]
    public void SharedBindingsIgnoreUnusedModuleActionsAndHonorActiveDefaults()
    {
        var settings = new Settings();
        settings.Hotkeys.OpenSettings = "Ctrl+F8";
        settings.Hotkeys.ToggleLock = "";
        settings.Hotkeys.SetCardAction("unused.play", "Ctrl+F8");
        var modules = new List<ICardModule> { new FeedbackModule() };
        Assert.Equal(1, HotkeyFeedback.CountBindings(settings, "Ctrl+F8", modules));
        settings.Cards.Add(new CardSettings { Kind = "fake", Resident = true });
        Assert.Equal(2, HotkeyFeedback.CountBindings(settings, "Ctrl+F8", modules));
        settings.Hotkeys.SetCardAction("fake.play", "Ctrl+F9");
        Assert.Equal(1, HotkeyFeedback.CountBindings(settings, "Ctrl+F8", modules));
    }

    [Fact]
    public void FailedProbeReleaseIsRetriedBeforeNextProbe() => ParticleContainmentTests.RunSta(() =>
    {
        using var manager = new HotkeyManager();
        manager.UnregisterOverride = (window, id) => false;
        Assert.False(HotkeyManager.CheckAvailable("Ctrl+Alt+Shift+F24"));
        Assert.Equal(1, manager.PendingReleaseCount);
        manager.UnregisterOverride = null;
        Assert.True(HotkeyManager.CheckAvailable("Ctrl+Alt+Shift+F24"));
        Assert.Equal(0, manager.PendingReleaseCount);
    });

    [Fact]
    public void FailedSuspendedRegistrationReleaseIsRetriedOnForegroundRefresh() => ParticleContainmentTests.RunSta(() =>
    {
        using var manager = new HotkeyManager();
        Assert.True(manager.SetSuspended(true));
        manager.UnregisterOverride = (window, id) => false;
        Assert.False(manager.Register("test", "Ctrl+Alt+Shift+F24"));
        Assert.Equal(1, manager.PendingReleaseCount);
        manager.UnregisterOverride = null;
        Assert.True(manager.SetSuspended(true));
        Assert.Equal(0, manager.PendingReleaseCount);
        Assert.True(manager.Register("test", "Ctrl+Alt+Shift+F24"));
    });

    [Fact]
    public void PendingReleaseIdsSurviveUnregisterAllAndAreNotReused() => ParticleContainmentTests.RunSta(() =>
    {
        using var manager = new HotkeyManager();
        Assert.True(manager.SetSuspended(true));
        var releases = new List<int>();
        manager.UnregisterOverride = (window, id) => { releases.Add(id); return false; };
        Assert.False(manager.Register("first", "Ctrl+Alt+Shift+F24"));
        int first = releases[0];
        manager.UnregisterAll();
        Assert.False(manager.Register("second", "Ctrl+Alt+Shift+F23"));
        Assert.NotEqual(first, releases[releases.Count - 1]);
        Assert.Equal(2, manager.PendingReleaseCount);
        manager.UnregisterOverride = null;
        Assert.True(manager.SetSuspended(false));
        Assert.Equal(0, manager.PendingReleaseCount);
    });

    sealed class FinishAction : IDisposable
    {
        readonly Action _finish;
        internal FinishAction(Action finish) => _finish = finish;
        public void Dispose() => _finish();
    }

    sealed class FeedbackModule : CardModuleBase, ICardHotkeySource
    {
        public override string Kind => "fake";
        public override string DisplayName => "测试";
        public override string Icon => "";
        public override string Render(CardRenderContext context) => "";
        public IList<CardHotkeyAction> HotkeyActions { get; } = new List<CardHotkeyAction> { new("fake.play", "播放", "Ctrl+F8") };
    }
}

[CollectionDefinition("布局与热键体验", DisableParallelization = true)]
public sealed class LayoutEditExperienceCollection { }
