using System;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// C3 布局模型（纯逻辑）：模式 / 对齐归一化、旧 CardAlign 迁移、非法组合收窄、
/// 边缘条方向解析、横向排列几何。不建窗口，全部是可直接断言的纯函数。
/// </summary>
[Collection("布局与热键体验")]
public sealed class LayoutModelTests
{
    [Theory]
    [InlineData("Vertical", "Vertical")]
    [InlineData("horizontal", "Horizontal")]
    [InlineData("H", "Horizontal")]
    [InlineData("free", "Free")]
    [InlineData("F", "Free")]
    [InlineData("纵向", "Vertical")]
    [InlineData("", "Vertical")]
    [InlineData(null, "Vertical")]
    public void NormalizeLayoutModeFallsBackToVertical(string value, string expected) =>
        Assert.Equal(expected, Settings.NormalizeLayoutMode(value));

    [Theory]
    [InlineData("Left", "Left")]
    [InlineData("CENTER", "Center")]
    [InlineData("centre", "Center")]
    [InlineData("right", "Right")]
    [InlineData("Auto", "Auto")]
    [InlineData("middle", "Auto")]
    [InlineData("top", "Auto")]
    [InlineData("", "Auto")]
    [InlineData(null, "Auto")]
    public void NormalizeHorizontalAnchorOnlyAcceptsHorizontalValues(string value, string expected) =>
        Assert.Equal(expected, Settings.NormalizeHorizontalAnchor(value));

    [Theory]
    [InlineData("Top", "Top")]
    [InlineData("middle", "Middle")]
    [InlineData("Center", "Middle")]
    [InlineData("bottom", "Bottom")]
    [InlineData("auto", "Auto")]
    [InlineData(null, "Auto")]
    public void NormalizeVerticalAnchorAcceptsBothMiddleSpellings(string value, string expected) =>
        Assert.Equal(expected, Settings.NormalizeVerticalAnchor(value));

    [Theory]
    [InlineData("Left", "Left")]
    [InlineData("Right", "Right")]
    [InlineData("Auto", "Auto")]
    [InlineData("", "Auto")]
    public void MigrateCardAlignToHorizontalAnchor(string cardAlign, string expected) =>
        Assert.Equal(expected, Settings.MigrateHorizontalAnchor(cardAlign));

    [Fact]
    public void VerticalModeNarrowsBottomAndAutoToTop()
    {
        var bottom = new OverlaySettings { LayoutMode = Settings.LayoutModeVertical, VerticalAnchor = Settings.VAnchorBottom };
        Settings.ApplyLayoutCombination(bottom);
        Assert.Equal(Settings.VAnchorTop, bottom.VerticalAnchor);

        var auto = new OverlaySettings { LayoutMode = Settings.LayoutModeVertical, VerticalAnchor = Settings.VAnchorAuto };
        Settings.ApplyLayoutCombination(auto);
        Assert.Equal(Settings.VAnchorTop, auto.VerticalAnchor);

        var middle = new OverlaySettings { LayoutMode = Settings.LayoutModeVertical, VerticalAnchor = Settings.VAnchorMiddle };
        Settings.ApplyLayoutCombination(middle);
        Assert.Equal(Settings.VAnchorMiddle, middle.VerticalAnchor);
    }

    [Fact]
    public void HorizontalAndFreeModesKeepVerticalAnchor()
    {
        var row = new OverlaySettings { LayoutMode = Settings.LayoutModeHorizontal, VerticalAnchor = Settings.VAnchorBottom };
        Settings.ApplyLayoutCombination(row);
        Assert.Equal(Settings.VAnchorBottom, row.VerticalAnchor);

        var free = new OverlaySettings { LayoutMode = Settings.LayoutModeFree, VerticalAnchor = Settings.VAnchorAuto };
        Settings.ApplyLayoutCombination(free);
        Assert.Equal(Settings.VAnchorAuto, free.VerticalAnchor);
    }

    [Fact]
    public void NormalizeMigratesLegacyCardAlignOnceAndKeepsField()
    {
        var settings = new Settings();
        settings.Style.CardAlign = "Right";
        settings.Overlay.HorizontalAnchor = "";
        settings.Normalize();
        Assert.Equal(Settings.HAnchorRight, settings.Overlay.HorizontalAnchor);
        Assert.Equal(Settings.LayoutModeVertical, settings.Overlay.LayoutMode);

        // 迁移后字段恒非空：第二次归一化不再覆盖用户后来选的锚点。
        settings.Overlay.HorizontalAnchor = Settings.HAnchorCenter;
        settings.Normalize();
        Assert.Equal(Settings.HAnchorCenter, settings.Overlay.HorizontalAnchor);
    }

    [Theory]
    [InlineData(Settings.EdgeBarSideAuto, "Vertical", "Left", "Top", 100.0, "Left")]
    [InlineData(Settings.EdgeBarSideAuto, "Vertical", "Right", "Top", 1900.0, "Right")]
    [InlineData(Settings.EdgeBarSideAuto, "Vertical", "Center", "Top", 100.0, "Left")]
    [InlineData(Settings.EdgeBarSideAuto, "Vertical", "Center", "Top", 1900.0, "Right")]
    [InlineData(Settings.EdgeBarSideAuto, "Horizontal", "Left", "Top", 100.0, "Top")]
    [InlineData(Settings.EdgeBarSideAuto, "Horizontal", "Left", "Bottom", 100.0, "Bottom")]
    [InlineData(Settings.EdgeBarSideAuto, "Horizontal", "Left", "Auto", 100.0, "Top")]
    [InlineData(Settings.EdgeBarSideAuto, "Free", "Left", "Top", 100.0, "Left")]
    [InlineData(Settings.EdgeBarSideTop, "Vertical", "Left", "Top", 100.0, "Top")]
    public void ResolveEdgeBarSideFollowsLayout(string configured, string mode, string hAnchor, string vAnchor,
                                                double centerX, string expected) =>
        Assert.Equal(expected, Settings.ResolveEdgeBarSide(configured, mode, hAnchor, vAnchor, centerX, 1920));

    [Fact]
    public void PlanRowLaysOutMainAxisByAnchor()
    {
        double[] widths = { 100, 200, 150 };
        double[] heights = { 100, 80, 120 };
        double[] spacings = { 0, 10, 10 };

        CardLayoutCoordinator.RowPlan left = CardLayoutCoordinator.PlanRow(
            50, 100, 800, 1000, widths, heights, spacings, Settings.HAnchorLeft, false, 0, Settings.VAnchorTop);
        Assert.Equal(470, left.RowWidth, 3);
        Assert.Equal(120, left.RowHeight, 3);
        Assert.Equal(50, left.StartX, 3);
        Assert.Equal(100, left.StartY, 3);
        Assert.Equal(0, left.Lefts[0], 3);
        Assert.Equal(110, left.Lefts[1], 3);
        Assert.Equal(320, left.Lefts[2], 3);
        Assert.Equal(100, left.Tops[0], 3);

        CardLayoutCoordinator.RowPlan center = CardLayoutCoordinator.PlanRow(
            50, 100, 800, 1000, widths, heights, spacings, Settings.HAnchorCenter, false, 0, Settings.VAnchorTop);
        Assert.Equal(165, center.StartX, 3);

        CardLayoutCoordinator.RowPlan right = CardLayoutCoordinator.PlanRow(
            50, 100, 800, 1000, widths, heights, spacings, Settings.HAnchorRight, true, 800, Settings.VAnchorTop);
        Assert.Equal(330, right.StartX, 3);
    }

    [Fact]
    public void PlanRowCrossAxisUsesVerticalAnchor()
    {
        double[] widths = { 100, 200, 150 };
        double[] heights = { 100, 80, 120 };
        double[] spacings = { 0, 10, 10 };

        CardLayoutCoordinator.RowPlan middle = CardLayoutCoordinator.PlanRow(
            50, 100, 800, 1000, widths, heights, spacings, Settings.HAnchorLeft, false, 0, Settings.VAnchorMiddle);
        Assert.Equal(440, middle.StartY, 3);
        Assert.Equal(450, middle.Tops[0], 3);
        Assert.Equal(460, middle.Tops[1], 3);
        Assert.Equal(440, middle.Tops[2], 3);

        CardLayoutCoordinator.RowPlan bottom = CardLayoutCoordinator.PlanRow(
            50, 100, 800, 1000, widths, heights, spacings, Settings.HAnchorLeft, false, 0, Settings.VAnchorBottom);
        Assert.Equal(880, bottom.StartY, 3);
        Assert.Equal(900, bottom.Tops[0], 3);
        Assert.Equal(920, bottom.Tops[1], 3);
    }

    [Fact]
    public void PlanRowSqueezesSpacingOnlyWhenRowDoesNotFit()
    {
        double[] widths = { 300, 300, 300 };
        double[] gaps = { 0, 10, 10 };
        CardLayoutCoordinator.RowPlan squeezed = CardLayoutCoordinator.PlanRow(
            0, 0, 600, 1000, widths, new[] { 100.0, 100.0, 100.0 }, gaps,
            Settings.HAnchorLeft, false, 0, Settings.VAnchorTop);

        Assert.Equal(0, squeezed.SpacingScale, 3);
        Assert.Equal(900, squeezed.RowWidth, 3);
        Assert.Equal(300, squeezed.Lefts[1], 3);
    }

    [Fact]
    public void RowClampKeepsCardAndRowInsideWorkArea()
    {
        double[] widths = { 100, 200, 150 };
        double[] heights = { 100, 80, 120 };
        double[] spacings = { 0, 10, 10 };
        CardLayoutCoordinator.RowPlan row = CardLayoutCoordinator.PlanRow(
            50, 100, 800, 1000, widths, heights, spacings, Settings.HAnchorLeft, false, 0, Settings.VAnchorTop);

        Assert.Equal(0, CardLayoutCoordinator.ClampCardLeftInRow(-40, 0, row), 3);
        Assert.Equal(200, CardLayoutCoordinator.ClampCardLeftInRow(200, 1, row), 3);
        Assert.Equal(440, CardLayoutCoordinator.ClampCardLeftInRow(900, 1, row), 3);
    }
    [Fact]
    public void UseGlobalGeometryIsOnByDefaultAndIgnoresPerCardOverrides()
    {
        var style = new StyleSettings { FixedWidth = 320 };
        var card = new CardSettings { WidthOverride = 500, HeightOverride = 200 };

        Settings.EffectiveCardSize(card, style, true, 300, 100, out double width, out double height);
        Assert.Equal(300, width, 3);
        Assert.Equal(100, height, 3);
        Assert.True(new OverlaySettings().UseGlobalGeometry);
    }

    [Fact]
    public void PerCardOverridesWinWhenGlobalGeometryIsOff()
    {
        var style = new StyleSettings { FixedWidth = 320 };
        var card = new CardSettings { WidthOverride = 500, HeightOverride = 200 };

        Settings.EffectiveCardSize(card, style, false, 300, 100, out double width, out double height);
        Assert.Equal(500, width, 3);
        Assert.Equal(200, height, 3);

        Settings.EffectiveCardSize(new CardSettings(), style, false, 0, 0, out double fallback, out _);
        Assert.Equal(320, fallback, 3);
    }

    [Theory]
    [InlineData(-8, 0)]
    [InlineData(0, 0)]
    [InlineData(120, 120)]
    [InlineData(5000, 4000)]
    public void NormalizeCardGeometryClampsWidthOverride(double input, double expected)
    {
        var card = new CardSettings { WidthOverride = input };
        Settings.NormalizeCardGeometry(card);
        Assert.Equal(expected, card.WidthOverride, 3);
    }

    [Theory]
    [InlineData(-8, 0)]
    [InlineData(10, 40)]
    [InlineData(200, 200)]
    [InlineData(9000, 4000)]
    public void NormalizeCardGeometryClampsHeightOverride(double input, double expected)
    {
        var card = new CardSettings { HeightOverride = input };
        Settings.NormalizeCardGeometry(card);
        Assert.Equal(expected, card.HeightOverride, 3);
    }

    [Fact]
    public void NormalizeKeepsPerCardOverridesOnCards()
    {
        var settings = new Settings();
        settings.Cards.Add(new CardSettings { Id = "a", WidthOverride = 100000, HeightOverride = 1 });

        settings.Normalize();

        Assert.Equal(4000, settings.Cards[0].WidthOverride, 3);
        Assert.Equal(40, settings.Cards[0].HeightOverride, 3);
    }
}

