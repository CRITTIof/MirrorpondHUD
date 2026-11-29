using System;
using System.Windows;

namespace MirrorpondHUD.Ui;

internal static class LayoutEditGeometry
{
    internal const double Margin = 16;
    internal const double Threshold = 10;

    internal static Point Snap(Point position, Size card, Size work) => new(
        SnapAxis(position.X, card.Width, work.Width), SnapAxis(position.Y, card.Height, work.Height));

    static double SnapAxis(double value, double length, double available)
    {
        if (length + 2 * Margin > available) return Math.Clamp(value, 0, Math.Max(0, available - length));
        double maximum = available - length - Margin;
        value = Math.Clamp(value, Margin, maximum);
        foreach (double target in new[] { Margin, (available - length) / 2, maximum })
            if (Math.Abs(value - target) <= Threshold) return target;
        return value;
    }
}
