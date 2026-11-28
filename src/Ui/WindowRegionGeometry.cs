using System;

namespace MirrorpondHUD.Ui;

internal readonly struct RoundRectRegionParameters
{
    public RoundRectRegionParameters(int width, int height, int ellipseWidth, int ellipseHeight)
    {
        Width = width;
        Height = height;
        EllipseWidth = ellipseWidth;
        EllipseHeight = ellipseHeight;
    }

    public int Width { get; }
    public int Height { get; }
    public int EllipseWidth { get; }
    public int EllipseHeight { get; }
}

internal static class WindowRegionGeometry
{
    public static bool TryCreate(int width, int height, double radiusDip, double scaleX, double scaleY,
                                 out RoundRectRegionParameters parameters)
    {
        parameters = default;
        if (width < 1 || height < 1 || !IsPositiveFinite(scaleX) || !IsPositiveFinite(scaleY)
            || double.IsNaN(radiusDip) || double.IsInfinity(radiusDip)) return false;

        double radius = Math.Clamp(radiusDip, 0, Math.Min(width / scaleX, height / scaleY) / 2);
        parameters = new RoundRectRegionParameters(
            width, height,
            (int)Math.Round(radius * scaleX * 2),
            (int)Math.Round(radius * scaleY * 2));
        return true;
    }

    static bool IsPositiveFinite(double value) => value > 0 && !double.IsInfinity(value) && !double.IsNaN(value);
}
