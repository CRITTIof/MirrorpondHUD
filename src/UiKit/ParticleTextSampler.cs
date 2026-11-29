using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 把一段文字采样成粒子目标点（2.47.0）。
///
/// 与宿主信息卡同一条取点规则：先按面积粗采样得到候选，再洗牌取固定数量；
/// 否则小字行会取到全部墨迹像素，粒子叠成实体字，看不出聚拢过程。
/// 采样位图按 64 像素对齐缓存，连续换行不必每次新建 RenderTargetBitmap。
/// </summary>
public sealed class ParticleTextSampler
{
    const byte AlphaThreshold = 128;
    const int MaxCandidatePoints = 40000;
    const long MaxSamplePixels = 2_000_000;
    const int BitmapQuantum = 64;

    RenderTargetBitmap _rtb;
    int _pixelWidth;
    int _pixelHeight;
    double _rtbScale;
    byte[] _pixels = Array.Empty<byte>();
    /// <summary>候选点复用缓冲（P2-3）：每句 70KB 的 List 分配没必要。</summary>
    readonly List<Point> _candidates = new();

    // 仅用于校验目标中心；运动轨迹允许经过字形外，不裁切粒子绘制。
    internal Geometry InkGeometry { get; private set; }

    /// <summary>
    /// P1-1：必须跟随卡片实际的 TextFormattingMode（Display），否则 FormattedText 用 Ideal 度量，
    /// 收敛瞬间清晰文字与粒子位置差几个 DIP。
    /// </summary>
    public TextFormattingMode FormattingMode { get; set; } = TextFormattingMode.Display;

    /// <summary>清空位图缓存（换歌 / 卡片重建）：不复用会把上一首的墨迹叠进目标点。</summary>
    public void Reset()
    {
        _rtb = null;
        _pixelWidth = 0;
        _pixelHeight = 0;
        _rtbScale = 0;
        _candidates.Clear();
        InkGeometry = null;
    }

    /// <summary>字体 / 字号 / 宽度变化时采样结果不可复用，调用方重建实例即可。</summary>
    public bool TrySample(string text, FontFamily font, double fontSize, FontWeight weight,
                          double width, DpiScale dpi, int wanted, Random random,
                          out List<Point> targets)
    {
        targets = null;
        InkGeometry = null;
        if (string.IsNullOrWhiteSpace(text) || width < 8) return false;

        try
        {
            double scale = dpi.DpiScaleX <= 0 ? 1.0 : dpi.DpiScaleX;
            var typeface = new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal);
            var formatted = new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                typeface,
                Math.Max(8, fontSize),
                Brushes.White,
                null,
                FormattingMode,
                dpi.PixelsPerDip)
            {
                MaxTextWidth = width
            };

            double height = formatted.Height;
            if (height < 1 || formatted.Width < 1) return false;
            Geometry inkGeometry = formatted.BuildGeometry(new Point());
            inkGeometry.Freeze();

            int pixelWidth = Math.Max(1, (int)Math.Ceiling(width * scale));
            int pixelHeight = Math.Max(1, (int)Math.Ceiling(height * scale));

            // 像素预算：极长的一行在 4K 下也不至于一次拷出十几 MB。
            long pixels = (long)pixelWidth * pixelHeight;
            if (pixels > MaxSamplePixels)
            {
                double shrink = Math.Sqrt((double)MaxSamplePixels / pixels);
                scale *= shrink;
                pixelWidth = Math.Max(1, (int)(pixelWidth * shrink));
                pixelHeight = Math.Max(1, (int)(pixelHeight * shrink));
            }

            EnsureBitmap(pixelWidth, pixelHeight, scale);
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawText(formatted, new Point(0, 0));
            }
            // RenderTargetBitmap.Render 是累加的：不 Clear 会把上一句的墨迹留在位图里，
            // 连续换句后约 1/3 粒子会收敛到旧歌词笔画（P0-1）。
            _rtb.Clear();
            _rtb.Render(visual);

            // 位图按 64 像素对齐分配，行步长必须用对齐后的宽度；实际扫描仍只看 pixelWidth×pixelHeight。
            int stride = _pixelWidth * 4;
            int bytes = stride * _pixelHeight;
            if (_pixels.Length < bytes) _pixels = new byte[bytes];
            _rtb.CopyPixels(_pixels, stride, 0);

            int ink = 0;
            for (int y = 0; y < pixelHeight; y++)
            {
                int row = y * stride;
                for (int x = 0; x < pixelWidth; x++)
                {
                    if (_pixels[row + x * 4 + 3] > AlphaThreshold) ink++;
                }
            }
            if (ink == 0) return false;

            int area = pixelWidth * pixelHeight;
            int sampleStep = area > 160_000 ? 3 : (area > 60_000 ? 2 : 1);
            _candidates.Clear();

            for (int y = 0; y < pixelHeight && _candidates.Count < MaxCandidatePoints; y += sampleStep)
            {
                int row = y * stride;
                for (int x = 0; x < pixelWidth && _candidates.Count < MaxCandidatePoints; x += sampleStep)
                {
                    if (_pixels[row + x * 4 + 3] <= AlphaThreshold) continue;
                    var point = new Point((x + 0.5) / scale, (y + 0.5) / scale);
                    // 栅格覆盖率不能证明像素中心位于笔画内，须以真实字形再核验。
                    if (inkGeometry.FillContains(point, 0.001, ToleranceType.Absolute)) _candidates.Add(point);
                }
            }

            if (_candidates.Count == 0) return false;
            if (_candidates.Count > wanted)
            {
                // 部分 Fisher–Yates：只把前 wanted 个洗成随机样本，避免“前几行全取、后面没有”。
                for (int i = 0; i < wanted; i++)
                {
                    int j = i + random.Next(_candidates.Count - i);
                    (_candidates[i], _candidates[j]) = (_candidates[j], _candidates[i]);
                }
                _candidates.RemoveRange(wanted, _candidates.Count - wanted);
            }

            targets = _candidates;
            InkGeometry = inkGeometry;
            return true;
        }
        catch (Exception ex)
        {
            // 采样失败只影响这一轮动画；文字照常显示，原因进日志（AGENTS §5）。
            Log.Warn($"粒子聚字采样失败: {ex.Message}");
            return false;
        }
    }

    /// <summary>宿主混排采样沿同一绘制树校验目标中心，保留局部平移与可见区域裁剪。</summary>
    internal static bool ContainsInk(Drawing drawing, Point point)
    {
        if (drawing is GeometryDrawing ink)
            return ink.Brush is not null && ink.Geometry is not null
                && ink.Geometry.FillContains(point, 0.001, ToleranceType.Absolute);
        if (drawing is not DrawingGroup group) return false;
        Matrix transform = group.Transform?.Value ?? Matrix.Identity;
        if (!transform.HasInverse) return false;
        transform.Invert();
        Point local = transform.Transform(point);
        if (group.ClipGeometry is not null
            && !group.ClipGeometry.FillContains(local, 0.001, ToleranceType.Absolute)) return false;
        foreach (Drawing child in group.Children)
            if (ContainsInk(child, local)) return true;
        return false;
    }

    void EnsureBitmap(int pixelWidth, int pixelHeight, double scale)
    {
        int quantumWidth = ((pixelWidth + BitmapQuantum - 1) / BitmapQuantum) * BitmapQuantum;
        int quantumHeight = ((pixelHeight + BitmapQuantum - 1) / BitmapQuantum) * BitmapQuantum;
        bool sameScale = Math.Abs(_rtbScale - scale) < 1e-6;
        if (_rtb is not null && _pixelWidth == quantumWidth && _pixelHeight == quantumHeight && sameScale) return;

        _pixelWidth = quantumWidth;
        _pixelHeight = quantumHeight;
        _rtbScale = scale;
        _rtb = new RenderTargetBitmap(quantumWidth, quantumHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
    }
}
