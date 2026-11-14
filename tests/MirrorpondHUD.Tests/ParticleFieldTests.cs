using System;
using System.Collections.Generic;
using System.Windows;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 2.49.0：歌词换句的粒子连续性回归。
///
/// 旧实现每句都在新目标附近重新随机撒点，视觉是“上一句消失、下一句重新散开”。
/// 新契约：换句只改目标，粒子位置保留；目标按 x 就近配对；目标变多时新粒子贴着
/// 上一句粒子补出，目标变少时不立刻裁掉，避免整段尾部“啪”地消失。
/// </summary>
public sealed class ParticleFieldTests
{
    [Fact]
    public void SetTargetsKeepsPreviousPositionsAndPairsByX()
    {
        var field = new ParticleField();
        field.Prime(Points((10, 50), (30, 50), (50, 50)));

        field.SetTargets(Points((100, 10), (120, 10), (140, 10)), nearest: true,
                         new Random(1));

        // 换句瞬间必须还在上一句的位置：这正是“上一句化成粒子”的起点。
        Assert.Equal(3, field.Count);
        Assert.Equal(10, field.XAt(0), 3);
        Assert.Equal(30, field.XAt(1), 3);
        Assert.Equal(50, field.XAt(2), 3);
        Assert.Equal(50, field.YAt(0), 3);

        // 收敛后按 x 顺序落位，粒子不会跨句随机甩到另一端。
        field.Step(0.5, 4.0);
        Assert.Equal(100, field.XAt(0), 1);
        Assert.Equal(120, field.XAt(1), 1);
        Assert.Equal(140, field.XAt(2), 1);
        Assert.Equal(10, field.YAt(0), 1);
    }

    [Fact]
    public void LongerTargetLineSeedsNewParticlesNearExistingOnes()
    {
        var field = new ParticleField();
        field.Prime(Points((0, 0), (100, 0)));

        field.SetTargets(Points((0, 20), (10, 20), (100, 20), (110, 20)), nearest: true,
                         new Random(2));

        Assert.Equal(4, field.Count);
        for (int i = 2; i < 4; i++)
        {
            double x = field.XAt(i);
            double y = field.YAt(i);
            double toLeft = Math.Sqrt(x * x + y * y);
            double toRight = Math.Sqrt((x - 100) * (x - 100) + y * y);
            // 新粒子从上一句的笔画附近补出，而不是从 (0,0) 或画布中心凭空冒出。
            Assert.True(Math.Min(toLeft, toRight) <= 13.0,
                $"新粒子离上一句太远: ({x:0.##}, {y:0.##})");
        }
    }

    [Fact]
    public void ShorterTargetLineKeepsParticleCountUntilSettled()
    {
        var field = new ParticleField();
        field.Prime(Points((0, 0), (20, 0), (40, 0), (60, 0)));

        field.SetTargets(Points((10, 10), (10, 10)), nearest: true, new Random(3));

        // 目标变少时不能立刻把尾部粒子清掉；它们继续飞向新目标，收敛后随文字隐藏。
        Assert.Equal(4, field.Count);
    }

    static List<Point> Points(params (double X, double Y)[] values)
    {
        var points = new List<Point>(values.Length);
        foreach ((double x, double y) in values) points.Add(new Point(x, y));
        return points;
    }
}
