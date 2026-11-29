using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class CaretMotionTests
{
    [Fact]
    public void FocusedCaretDoesNotStarveDispatcher() => ParticleContainmentTests.RunSta(() =>
    {
        var input = new CardTextBox { Text = "abc" };
        var caret = new CliCaretLayer(input);
        var root = new Grid();
        root.Children.Add(input);
        root.Children.Add(caret);
        var window = new Window { Content = root, Width = 300, Height = 100, ShowInTaskbar = false };
        var frame = new DispatcherFrame();
        int ticks = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
        timer.Tick += (s, e) => { if (++ticks >= 3) frame.Continue = false; };
        // 若 Render 刷新形成死循环，用更高优先级结束泵并报告失败，避免挂住整套测试。
        using var watchdog = new System.Threading.Timer(s => window.Dispatcher.BeginInvoke(
            DispatcherPriority.Send, new Action(() => frame.Continue = false)), null, 1500, -1);
        try
        {
            window.Show();
            input.Focus();
            timer.Start();
            Dispatcher.PushFrame(frame);
            Assert.True(input.IsKeyboardFocused);
            Assert.True(ticks >= 3, "视觉光标不得让布局与重绘互相触发，阻塞普通计时器");
        }
        finally
        {
            timer.Stop();
            window.Close();
        }
    });

    [Fact]
    public void TypingAndBackspaceMoveThroughIntermediatePositions()
    {
        var motion = new CaretMotion();
        motion.MoveTo(new Point(10, 4), 0, true);
        motion.MoveTo(new Point(30, 4), 0, true);
        Assert.Equal(10, motion.Sample(0).X);
        Assert.InRange(motion.Sample(45).X, 10.01, 29.99);
        Assert.Equal(30, motion.Sample(90).X);
        motion.MoveTo(new Point(10, 4), 100, true);
        Assert.InRange(motion.Sample(145).X, 10.01, 29.99);
        Assert.Equal(10, motion.Sample(190).X);
    }

    [Fact]
    public void RetargetingStartsAtCurrentPositionAndReducedMotionSnaps()
    {
        var motion = new CaretMotion();
        motion.MoveTo(new Point(0, 4), 0, false);
        motion.MoveTo(new Point(30, 4), 0, true);
        Point midway = motion.Sample(30);
        motion.MoveTo(new Point(60, 4), 30, true);
        Assert.Equal(midway, motion.Sample(30));
        motion.MoveTo(new Point(60, 4), 35, false);
        Assert.Equal(new Point(60, 4), motion.Sample(35));
        Assert.False(motion.IsMoving(35));
    }
}
