using System;
using System.Windows;

namespace MirrorpondHUD.Ui;

internal static class LayoutEditGeometry
{
    internal const double Margin = 16;
    internal const double Threshold = 10;

    // 绘制与吸附共享五等位参考线，边线保留工作区安全边距。
    internal static double[] Guides(double available)
    {
        double start = Math.Min(Margin, available / 2);
        double span = Math.Max(0, available - start * 2);
        return new[] { start, start + span / 4, start + span / 2, start + span * 3 / 4, start + span };
    }

    internal static Point Snap(Point position, Size card, Size work) => new(
        SnapAxis(position.X, card.Width, work.Width), SnapAxis(position.Y, card.Height, work.Height));

    static double SnapAxis(double value, double length, double available)
    {
        if (length + 2 * Margin > available) return Math.Clamp(value, 0, Math.Max(0, available - length));
        double maximum = available - length - Margin;
        value = Math.Clamp(value, Margin, maximum);
        double nearest = value;
        double distance = double.PositiveInfinity;
        foreach (double line in Guides(available))
            foreach (double offset in new[] { 0d, length / 2, length })
            {
                double target = line - offset;
                double delta = Math.Abs(value - target);
                if (target < Margin || target > maximum || delta > Threshold || delta >= distance) continue;
                nearest = target;
                distance = delta;
            }
        return nearest;
    }
}
