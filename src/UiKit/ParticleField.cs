using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 粒子聚字的运动场（2.47.0）：只保存位置 / 目标 / 收敛计算，不碰可视树与采样。
///
/// 拆出来的目的：采样（<see cref="ParticleTextSampler"/>）与绘制（<see cref="CardParticleText"/>）
/// 可以各自演进；宿主信息卡以后要复用同一套指数收敛时，只依赖这个类即可。
/// 无惯性：位置按指数逼近目标，不存速度、不冲过头。
///
/// 2.49.0：换句不再重新撒点。上一句收敛后的粒子仍留在原笔画上，换句时只改目标点；
/// 粒子从上一句的位置直接飞向下一句，视觉上就是“上一句化成粒子，再就近聚成下一句”。
/// 新增粒子从上一句的粒子附近补出，避免长句换短句时整段粒子瞬间消失。
/// </summary>
public sealed class ParticleField
{
    double[] _x = Array.Empty<double>();
    double[] _y = Array.Empty<double>();
    double[] _tx = Array.Empty<double>();
    double[] _ty = Array.Empty<double>();

    int[] _slotOrder = Array.Empty<int>();
    int[] _targetOrder = Array.Empty<int>();
    IReadOnlyList<Point> _sortTargets;
    readonly IComparer<int> _slotComparer;
    readonly IComparer<int> _targetComparer;

    public ParticleField()
    {
        // 比较器只建一次：换句是高频路径，每次配对都 new 两个闭包会白白增加 GC。
        _slotComparer = Comparer<int>.Create((a, b) => _x[a].CompareTo(_x[b]));
        _targetComparer = Comparer<int>.Create((a, b) => _sortTargets[a].X.CompareTo(_sortTargets[b].X));
    }

    public int Count { get; private set; }

    public bool HasPool => Count > 0;

    /// <summary>单测读取粒子当前位置；生产代码不应依赖具体坐标。</summary>
    internal double XAt(int index) => _x[index];

    /// <summary>单测读取粒子当前位置；生产代码不应依赖具体坐标。</summary>
    internal double YAt(int index) => _y[index];

    /// <summary>清空粒子池（换歌 / 卡片重建）。</summary>
    public void Reset()
    {
        Count = 0;
        if (_x.Length == 0) return;
        Array.Clear(_x, 0, _x.Length);
        Array.Clear(_y, 0, _y.Length);
        Array.Clear(_tx, 0, _tx.Length);
        Array.Clear(_ty, 0, _ty.Length);
    }

    /// <summary>首池：粒子直接落在目标位，不做可见位移。</summary>
    public void Prime(IReadOnlyList<Point> targets)
    {
        if (targets is null || targets.Count == 0)
        {
            Count = 0;
            return;
        }

        EnsureCapacity(targets.Count);
        Count = targets.Count;
        for (int i = 0; i < Count; i++)
        {
            _x[i] = _tx[i] = targets[i].X;
            _y[i] = _ty[i] = targets[i].Y;
        }
    }

    /// <summary>
    /// 换句：保留粒子当前位置，只把目标点换成新一句的字形，并做就近配对。
    ///
    /// 旧实现每个粒子在**自己的新目标附近**重新随机生成，虽然每颗粒子飞得短，
    /// 但整句看起来是“上一句消失、下一句重新散开”。这里改为复用上一句的位置：
    /// 换句瞬间粒子正好覆盖上一句笔画，随后整片飞向下一句，才是粒子聚字。
    ///
    /// nearest 用“粒子与目标各自按 x 排序后顺序配对”的近似最近邻（与参考工程
    /// ParticleToText 的打开就近后行为一致），避免 O(n²) 距离矩阵在换句时卡 UI。
    /// </summary>
    public void SetTargets(IReadOnlyList<Point> targets, bool nearest, Random random)
    {
        if (targets is null || targets.Count == 0)
        {
            Count = 0;
            return;
        }

        int oldCount = Count;
        if (oldCount == 0)
        {
            Prime(targets);
            return;
        }

        int targetCount = targets.Count;
        // 不立刻裁掉多出来的粒子：上一句比下一句长时，整段尾部的粒子会“啪”地消失。
        // 多出来的粒子继续飞向新目标（重复落点），收敛后再随文字一起隐藏。
        int count = Math.Max(oldCount, targetCount);
        EnsureCapacity(count);
        if (count > oldCount) SeedNewParticles(oldCount, count, random);

        EnsureOrderCapacity(count, targetCount);
        FillOrder(_slotOrder, count);
        FillOrder(_targetOrder, targetCount);

        if (!nearest)
        {
            Shuffle(_targetOrder, targetCount, random);
            for (int i = 0; i < count; i++)
            {
                Point target = targets[_targetOrder[i % targetCount]];
                _tx[i] = target.X;
                _ty[i] = target.Y;
            }
            Count = count;
            return;
        }

        Array.Sort(_slotOrder, 0, count, _slotComparer);
        _sortTargets = targets;
        Array.Sort(_targetOrder, 0, targetCount, _targetComparer);

        for (int rank = 0; rank < count; rank++)
        {
            // 粒子比目标多时按比例复用目标；比目标少时按比例跳过部分目标，
            // 两种情况下都保持“左边粒子去左边目标”的相对顺序。
            int targetRank = (int)((long)rank * targetCount / count);
            Point target = targets[_targetOrder[targetRank]];
            int slot = _slotOrder[rank];
            _tx[slot] = target.X;
            _ty[slot] = target.Y;
        }
        _sortTargets = null;
        Count = count;
    }

    /// <summary>推进一帧，返回平均剩余距离；调用方用它判断是否收敛。</summary>
    public double Step(double dt, double speed)
    {
        if (Count == 0 || dt <= 0) return 0;

        double k = 1.0 - Math.Exp(-dt * 24.0 * Math.Max(0.2, speed));
        double sum = 0;
        for (int i = 0; i < Count; i++)
        {
            _x[i] += (_tx[i] - _x[i]) * k;
            _y[i] += (_ty[i] - _y[i]) * k;
            double dx = _tx[i] - _x[i];
            double dy = _ty[i] - _y[i];
            sum += Math.Sqrt(dx * dx + dy * dy);
        }
        return sum / Count;
    }

    /// <summary>逐粒子画方块；越界的直接跳过，和宿主粒子层同一套裁剪判断。</summary>
    public void Render(DrawingContext dc, Brush brush, double size, double width, double height)
    {
        if (Count == 0 || brush is null) return;

        double half = size * 0.5;
        for (int i = 0; i < Count; i++)
        {
            double x = _x[i];
            double y = _y[i];
            if (x < -size || y < -size || x > width + size || y > height + size) continue;
            dc.DrawRectangle(brush, null, new Rect(x - half, y - half, size, size));
        }
    }

    void SeedNewParticles(int from, int to, Random random)
    {
        // 从句尾新增的粒子不能从 (0,0) 突然冒出：贴着上一句已有的粒子起步，
        // 换句时看起来仍是“上一句的笔画在分裂”，而不是凭空补点。
        for (int i = from; i < to; i++)
        {
            int source = random.Next(from);
            double angle = random.NextDouble() * Math.PI * 2.0;
            double distance = 3.0 + random.NextDouble() * 9.0;
            _x[i] = _x[source] + Math.Cos(angle) * distance;
            _y[i] = _y[source] + Math.Sin(angle) * distance;
        }
    }

    void EnsureCapacity(int count)
    {
        if (_x.Length >= count) return;
        int size = Math.Max(count, Math.Max(128, _x.Length * 2));
        // 必须 Resize 而不是重建：SetTargets 依赖旧粒子位置完成“上一句化成粒子”。
        Array.Resize(ref _x, size);
        Array.Resize(ref _y, size);
        Array.Resize(ref _tx, size);
        Array.Resize(ref _ty, size);
    }

    void EnsureOrderCapacity(int count, int targetCount)
    {
        if (_slotOrder.Length < count) _slotOrder = new int[count];
        if (_targetOrder.Length < targetCount) _targetOrder = new int[targetCount];
    }

    static void FillOrder(int[] order, int count)
    {
        for (int i = 0; i < count; i++) order[i] = i;
    }

    static void Shuffle(int[] order, int count, Random random)
    {
        for (int i = count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
    }
}
