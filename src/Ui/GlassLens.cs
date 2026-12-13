using System;
using System.Collections.Generic;

namespace MirrorpondHUD.Ui;

/// <summary>
/// C8 G1 液态玻璃的 CPU 后端：只重写卡片边缘带，中心像素原样通过。
///
/// 移植自 spikes（samples/spike-liquid-glass）：SDF 求外法线 → 沿法线位移采样模糊图，
/// 叠加镜面高光 / 1px rim / 底部内阴影 / R-B 色散。索引按行切成 1–2 段，参数不变时
/// LUT 与输出缓冲复用，内层循环没有 sqrt / 全图分支。
///
/// 与 spike 的差别只有两处：
/// 1. 取样区域比卡片外扩 <see cref="MarginPx"/>（否则边缘位移采到的是卡片自己的像素，
///    折射看起来像一层灰边）；margin 由 <see cref="MarginPx"/> 按强度 + 模糊半径算。
/// 2. scaleX / scaleY 分开传：半分辨率取样图的宽高是 floor(区域/2)，非正方形卡片上
///    两个方向的比例会有细微差别。
/// </summary>
internal sealed class GlassLens
{
    /// <summary>折射强度（百分比）：高光/位移的视觉档位，和 spike 的默认档一致。</summary>
    public const double LensStrength = 35;

    /// <summary>边缘带宽度（DIP）：按 DPI 缩放后夹到 12–32 物理像素。</summary>
    public const double LensBand = 20;

    /// <summary>R/B 色散百分比。</summary>
    public const double Chromatic = 15;

    /// <summary>镜面高光百分比。</summary>
    public const double Specular = 35;

    /// <summary>1px rim 强度。</summary>
    public const double Rim = 0.18;

    /// <summary>底部内阴影强度。</summary>
    public const double InnerShadow = 0.12;

    /// <summary>LUT 像素上限：约 4M 个边带像素（4K 卡片也远低于此），拦住异常尺寸。</summary>
    const int MaxLutPixels = 4_000_000;

    /// <summary>位移强度（物理像素）：12 × 35% × DPI，封顶 6 DIP。</summary>
    public static int StrengthPx(double dpiScale)
    {
        double dpi = dpiScale > 0 ? dpiScale : 1.0;
        double px = 12.0 * (LensStrength / 100.0) * dpi;
        return (int)Math.Round(Math.Max(0, Math.Min(px, 6.0 * dpi)));
    }

    /// <summary>边缘带宽度（物理像素）：20 DIP 随 DPI 缩放，夹到 12–32。</summary>
    public static int BandPx(double dpiScale)
    {
        double dpi = dpiScale > 0 ? dpiScale : 1.0;
        return (int)Math.Round(Math.Max(12.0, Math.Min(LensBand * dpi, 32.0)));
    }

    /// <summary>
    /// 取样外扩（物理像素，单边）。必须覆盖「最大位移 + 模糊核半径」：位移由 SDF 决定，
    /// 模糊半径沿用生产设置（半分辨率半径 × 2 ≈ 全分辨率像素）。屏幕边缘放不下时调用方
    /// 会把 margin 降为 0 退回普通模糊，而不是采样到屏幕外。
    /// </summary>
    public static int MarginPx(int blurPixels, double dpiScale)
    {
        int strength = StrengthPx(dpiScale);
        int blur = Math.Max(2, Math.Min(32, blurPixels));
        return (int)Math.Ceiling(strength + blur + 2.0);
    }

    /// <summary>上一次失败原因（LUT 过大等），调用方只记一次日志。</summary>
    public string LastError { get; private set; } = "";

    Lut _lut;
    string _lutKey = "";

    /// <summary>
    /// 把半分辨率模糊图升采样成卡片尺寸并处理边缘带。dst 长度至少 cardW×cardH×4。
    /// 返回 false 表示本帧无法处理（尺寸异常 / LUT 超限），调用方退回普通模糊。
    /// </summary>
    public bool Process(byte[] blurred, int blurredW, int blurredH,
                        byte[] dst, int cardW, int cardH,
                        int margin, double scaleX, double scaleY, double radiusPx)
    {
        LastError = "";
        if (blurred is null || dst is null) { LastError = "缓冲区为空"; return false; }
        if (blurredW < 4 || blurredH < 4 || cardW < 4 || cardH < 4)
        {
            LastError = "尺寸过小";
            return false;
        }
        if (blurred.Length < blurredW * blurredH * 4 || dst.Length < cardW * cardH * 4)
        {
            LastError = "缓冲区长度不足";
            return false;
        }
        if (scaleX <= 0 || scaleY <= 0) { LastError = "缩放比例非法"; return false; }

        if (!EnsureLut(cardW, cardH, radiusPx, margin)) return false;

        UpscaleBilinear(blurred, blurredW, blurredH, dst, cardW, cardH, margin, scaleX, scaleY);
        ProcessBand(blurred, blurredW, blurredH, dst, cardW, cardH, margin, scaleX, scaleY);
        return true;
    }

    bool EnsureLut(int w, int h, double radiusPx, int margin)
    {
        int radius = (int)Math.Round(Math.Max(0, radiusPx));
        // 带宽与强度都按 DPI 走：100% 下 20px 带、150% 下 30px，和 spike 的视觉档一致。
        int band = BandPx(_dpiScale);
        radius = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));

        string key = w + "x" + h + "|" + radius + "|" + band + "|" + StrengthPx(_dpiScale);
        if (_lut is not null && string.Equals(key, _lutKey, StringComparison.Ordinal)) return true;

        Lut lut = Lut.Build(w, h, radius, band, StrengthPx(_dpiScale), MaxLutPixels, out string error);
        if (lut is null)
        {
            LastError = error;
            _lut = null;
            _lutKey = "";
            return false;
        }

        _lut = lut;
        _lutKey = key;
        return true;
    }

    double _dpiScale = 1.0;

    /// <summary>每帧由调用方设置卡片 DPI（影响带宽与强度），然后调用 <see cref="Process"/>。</summary>
    public void SetDpiScale(double dpiScale) => _dpiScale = dpiScale > 0 ? dpiScale : 1.0;

    void UpscaleBilinear(byte[] src, int sw, int sh, byte[] dst, int dw, int dh,
                         int margin, double scaleX, double scaleY)
    {
        for (int y = 0; y < dh; y++)
        {
            double sy = (y + 0.5 + margin) * scaleY - 0.5;
            int y0 = (int)Math.Floor(sy);
            double fy = sy - y0;
            if (y0 < 0) { y0 = 0; fy = 0; }
            else if (y0 >= sh) { y0 = sh - 1; fy = 0; }
            int y1 = Math.Min(y0 + 1, sh - 1);
            int rowDst = y * dw * 4;
            for (int x = 0; x < dw; x++)
            {
                double sx = (x + 0.5 + margin) * scaleX - 0.5;
                int x0 = (int)Math.Floor(sx);
                double fx = sx - x0;
                if (x0 < 0) { x0 = 0; fx = 0; }
                else if (x0 >= sw) { x0 = sw - 1; fx = 0; }
                int x1 = Math.Min(x0 + 1, sw - 1);
                int i00 = (y0 * sw + x0) * 4;
                int i10 = (y0 * sw + x1) * 4;
                int i01 = (y1 * sw + x0) * 4;
                int i11 = (y1 * sw + x1) * 4;
                double w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy);
                double w01 = (1 - fx) * fy, w11 = fx * fy;
                int o = rowDst + x * 4;
                dst[o] = (byte)(src[i00] * w00 + src[i10] * w10 + src[i01] * w01 + src[i11] * w11);
                dst[o + 1] = (byte)(src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11);
                dst[o + 2] = (byte)(src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11);
                dst[o + 3] = 255;
            }
        }
    }

    void ProcessBand(byte[] blurred, int bw, int bh, byte[] dst, int dw, int dh,
                     int margin, double scaleX, double scaleY)
    {
        Lut lut = _lut;
        double k = Chromatic / 100.0 * 0.8;
        double specGain = Specular / 100.0;
        double rimGain = Rim;
        double shadeGain = InnerShadow;

        for (int i = 0; i < lut.IntervalCount; i++)
        {
            int row = lut.IntervalRow[i];
            int s = lut.IntervalStart[i];
            int e = lut.IntervalEnd[i];
            int b = lut.IntervalBase[i];
            int rowBase = row * dw * 4;
            double cy = (row + 0.5 + margin) * scaleY;

            for (int x = s; x <= e; x++)
            {
                int k3 = b + (x - s);
                double dx = lut.Dx[k3];
                double dy = lut.Dy[k3];

                double cx = (x + 0.5 + margin) * scaleX;
                double ox = dx * scaleX;
                double oy = dy * scaleY;

                double spec = lut.SpecN[k3] * specGain;
                double rim = lut.RimN[k3] * rimGain;
                double shade = lut.ShadeN[k3] * shadeGain;
                double add = (spec + rim) * 255.0;
                double keep = 1.0 - shade;

                int o = rowBase + x * 4;
                if (k <= 0.0001)
                {
                    Sample(blurred, bw, bh, cx + ox, cy + oy, out double r, out double g, out double bl);
                    dst[o] = ClampByte(bl * keep + add);
                    dst[o + 1] = ClampByte(g * keep + add);
                    dst[o + 2] = ClampByte(r * keep + add);
                }
                else
                {
                    SampleChannel(blurred, bw, bh, cx + ox * (1 + k), cy + oy * (1 + k), 2, out double r);
                    SampleChannel(blurred, bw, bh, cx + ox, cy + oy, 1, out double g);
                    SampleChannel(blurred, bw, bh, cx + ox * (1 - k), cy + oy * (1 - k), 0, out double bl);
                    dst[o] = ClampByte(bl * keep + add);
                    dst[o + 1] = ClampByte(g * keep + add);
                    dst[o + 2] = ClampByte(r * keep + add);
                }
                dst[o + 3] = 255;
            }
        }
    }

    static void Sample(byte[] src, int w, int h, double x, double y,
                       out double r, out double g, out double b)
    {
        double sx = x - 0.5, sy = y - 0.5;
        int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
        double fx = sx - x0, fy = sy - y0;
        if (x0 < 0) { x0 = 0; fx = 0; }
        if (y0 < 0) { y0 = 0; fy = 0; }
        int x1 = x0 + 1 >= w ? w - 1 : x0 + 1;
        int y1 = y0 + 1 >= h ? h - 1 : y0 + 1;
        if (x0 >= w) x0 = w - 1;
        if (y0 >= h) y0 = h - 1;

        double w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy);
        double w01 = (1 - fx) * fy, w11 = fx * fy;
        int i00 = (y0 * w + x0) * 4, i10 = (y0 * w + x1) * 4;
        int i01 = (y1 * w + x0) * 4, i11 = (y1 * w + x1) * 4;

        b = src[i00] * w00 + src[i10] * w10 + src[i01] * w01 + src[i11] * w11;
        g = src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11;
        r = src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11;
    }

    static void SampleChannel(byte[] src, int w, int h, double x, double y, int ch, out double v)
    {
        double sx = x - 0.5, sy = y - 0.5;
        int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
        double fx = sx - x0, fy = sy - y0;
        if (x0 < 0) { x0 = 0; fx = 0; }
        if (y0 < 0) { y0 = 0; fy = 0; }
        int x1 = x0 + 1 >= w ? w - 1 : x0 + 1;
        int y1 = y0 + 1 >= h ? h - 1 : y0 + 1;
        if (x0 >= w) x0 = w - 1;
        if (y0 >= h) y0 = h - 1;

        double w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy);
        double w01 = (1 - fx) * fy, w11 = fx * fy;
        v = src[(y0 * w + x0) * 4 + ch] * w00 + src[(y0 * w + x1) * 4 + ch] * w10
          + src[(y1 * w + x0) * 4 + ch] * w01 + src[(y1 * w + x1) * 4 + ch] * w11;
    }

    static byte ClampByte(double v)
    {
        if (v <= 0) return 0;
        if (v >= 255) return 255;
        return (byte)(v + 0.5);
    }

    // ==================== SDF / 高光纯函数 ====================

    static double SdfRoundRect(double x, double y, int w, int h, double radius)
    {
        double halfW = w * 0.5, halfH = h * 0.5;
        double r = Math.Min(radius, Math.Min(halfW, halfH));
        double px = x - halfW, py = y - halfH;
        double qx = Math.Abs(px) - (halfW - r);
        double qy = Math.Abs(py) - (halfH - r);
        double outside = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0));
        double inside = Math.Min(Math.Max(qx, qy), 0);
        return outside + inside - r;
    }

    static void Gradient(double x, double y, int w, int h, double radius,
                         out double nx, out double ny)
    {
        double halfW = w * 0.5, halfH = h * 0.5;
        double r = Math.Min(radius, Math.Min(halfW, halfH));
        double px = x - halfW, py = y - halfH;
        double qx = Math.Abs(px) - (halfW - r);
        double qy = Math.Abs(py) - (halfH - r);
        double sx = px < 0 ? -1 : 1;
        double sy = py < 0 ? -1 : 1;

        if (qx > 0 || qy > 0)
        {
            double gx = Math.Max(qx, 0) * sx;
            double gy = Math.Max(qy, 0) * sy;
            double len = Math.Sqrt(gx * gx + gy * gy);
            if (len < 1e-9) { nx = 0; ny = 0; return; }
            nx = gx / len;
            ny = gy / len;
            return;
        }

        if (qx > qy) { nx = sx; ny = 0; }
        else { nx = 0; ny = sy; }
    }

    static double SmoothStep(double edge0, double edge1, double x)
    {
        if (edge1 <= edge0) return x >= edge1 ? 1 : 0;
        double t = (x - edge0) / (edge1 - edge0);
        if (t < 0) t = 0;
        else if (t > 1) t = 1;
        return t * t * (3 - 2 * t);
    }

    static double SpecularFactor(double nx, double ny, double edge)
    {
        const double slope = 1.5;
        double vx = nx * slope, vy = ny * slope, vz = 1.0;
        double len = Math.Sqrt(vx * vx + vy * vy + vz * vz);
        if (len < 1e-9) return 0;
        const double lx = -0.45, ly = -0.75, lz = 0.50;
        double llen = Math.Sqrt(lx * lx + ly * ly + lz * lz);
        double dot = (vx / len) * (lx / llen) + (vy / len) * (ly / llen) + (vz / len) * (lz / llen);
        if (dot < 0) dot = 0;
        return Math.Pow(dot, 24.0) * edge;
    }

    static double RimFactor(double d) => SmoothStep(-1.5, 0.0, d);

    static double InnerShadowFactor(double d, double ny)
    {
        double n = ny > 0 ? ny : 0;
        return SmoothStep(-8.0, 0.0, d) * n;
    }

    // ==================== LUT ====================

    sealed class Lut
    {
        public int IntervalCount;
        public int[] IntervalRow;
        public int[] IntervalStart;
        public int[] IntervalEnd;
        public int[] IntervalBase;
        public float[] Dx;
        public float[] Dy;
        public float[] SpecN;
        public float[] RimN;
        public float[] ShadeN;

        public static Lut Build(int w, int h, int radius, int band, double strengthPx,
                                int maxPixels, out string error)
        {
            error = "";
            if (w < 4 || h < 4) { error = "尺寸过小"; return null; }
            band = Math.Max(2, Math.Min(band, Math.Min(w, h) / 2));
            radius = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));

            var rows = new List<int>(256);
            var starts = new List<int>(256);
            var ends = new List<int>(256);
            var bases = new List<int>(256);
            int total = 0;

            for (int y = 0; y < h; y++)
            {
                double yc = y + 0.5;
                int insideL = -1, insideR = -1;
                for (int x = 0; x < w; x++)
                {
                    if (SdfRoundRect(x + 0.5, yc, w, h, radius) <= 0) { insideL = x; break; }
                }
                if (insideL < 0) continue;
                for (int x = w - 1; x >= insideL; x--)
                {
                    if (SdfRoundRect(x + 0.5, yc, w, h, radius) <= 0) { insideR = x; break; }
                }
                if (insideR <= insideL) continue;

                int lEnd = insideL;
                while (lEnd <= insideR && SdfRoundRect(lEnd + 0.5, yc, w, h, radius) > -band) lEnd++;
                int leftStart = insideL, leftEnd = lEnd - 1;

                int rStart = insideR;
                while (rStart >= insideL && SdfRoundRect(rStart + 0.5, yc, w, h, radius) > -band) rStart--;
                int rightStart = rStart + 1, rightEnd = insideR;

                if (leftEnd < leftStart && rightEnd < rightStart) continue;

                if (leftEnd >= rightStart - 1)
                {
                    int s = leftStart, e = rightEnd;
                    if (e >= s)
                    {
                        rows.Add(y); starts.Add(s); ends.Add(e); bases.Add(total);
                        total += e - s + 1;
                    }
                }
                else
                {
                    if (leftEnd >= leftStart)
                    {
                        rows.Add(y); starts.Add(leftStart); ends.Add(leftEnd); bases.Add(total);
                        total += leftEnd - leftStart + 1;
                    }
                    if (rightEnd >= rightStart)
                    {
                        rows.Add(y); starts.Add(rightStart); ends.Add(rightEnd); bases.Add(total);
                        total += rightEnd - rightStart + 1;
                    }
                }
            }

            if (total <= 0) { error = "边缘带为空（band 过小或尺寸异常）"; return null; }
            if (total > maxPixels) { error = $"边缘带像素 {total} 超过上限 {maxPixels}"; return null; }

            var lut = new Lut
            {
                IntervalCount = rows.Count,
                IntervalRow = rows.ToArray(),
                IntervalStart = starts.ToArray(),
                IntervalEnd = ends.ToArray(),
                IntervalBase = bases.ToArray(),
                Dx = new float[total],
                Dy = new float[total],
                SpecN = new float[total],
                RimN = new float[total],
                ShadeN = new float[total]
            };

            for (int i = 0; i < lut.IntervalCount; i++)
            {
                int y = lut.IntervalRow[i];
                int s = lut.IntervalStart[i];
                int e = lut.IntervalEnd[i];
                int b = lut.IntervalBase[i];
                double yc = y + 0.5;
                for (int x = s; x <= e; x++)
                {
                    int k = b + (x - s);
                    double xc = x + 0.5;
                    double d = SdfRoundRect(xc, yc, w, h, radius);
                    Gradient(xc, yc, w, h, radius, out double nx, out double ny);
                    double edge = SmoothStep(-band, 0, d);
                    double off = strengthPx * edge * edge;
                    lut.Dx[k] = (float)(nx * off);
                    lut.Dy[k] = (float)(ny * off);
                    lut.SpecN[k] = (float)SpecularFactor(nx, ny, edge);
                    lut.RimN[k] = (float)RimFactor(d);
                    lut.ShadeN[k] = (float)InnerShadowFactor(d, ny);
                }
            }

            return lut;
        }
    }
}
