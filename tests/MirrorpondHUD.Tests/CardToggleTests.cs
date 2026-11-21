using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class CardToggleTests
{
    /// <summary>WPF 元素有线程亲和性，与 <see cref="TextCanvasLayoutTests"/> 一样在 STA 线程里跑。</summary>
    static void RunSta(Action action)
    {
        ExceptionDispatchInfo error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    /// <summary>
    /// 设置页复选框只允许一套模板：全局 <c>CheckBox</c> 样式（15×15、圆角 2）。
    /// 控件自己再藏一个 <c>BuildToggleTemplate</c> 回退，就可能在全局样式取不到时
    /// 画出第二套 18px 圆角框，让设置页和卡片设置出现两种勾选框。
    /// </summary>
    [Fact]
    public void CardToggleNoLongerOwnsASecondTemplate()
    {
        var method = typeof(CardToggle).GetMethod("BuildToggleTemplate",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.Null(method);
    }

    /// <summary>
    /// 整分支评审 I-4：方法名断言只能证明“旧方法没了”，不能证明不再写本地 <c>Template</c>。
    /// 构造后必须完全没有本地模板，模板只可能来自样式（SettingsCheckBox / 全局隐式样式）。
    /// </summary>
    [Fact]
    public void CardToggleNeverSetsALocalTemplate() =>
        RunSta(() =>
        {
            var toggle = new CardToggle("启用");
            Assert.Equal(DependencyProperty.UnsetValue, toggle.ReadLocalValue(Control.TemplateProperty));
        });

    /// <summary>
    /// 无 <see cref="Application"/> 时（纯逻辑测试 / 离屏场景）取不到任何 CheckBox 样式：
    /// <see cref="FrameworkElement.Style"/> 必须为空，走系统默认外观而不是静默自绘第二套模板。
    /// 告警去重无法直接读异步日志队列，这里用反射锁住「只 Warn 一次」的哨兵字段：
    /// 第一个控件置位，第二个控件不再重复告警。
    /// </summary>
    [Fact]
    public void CardToggleWithoutApplicationLeavesStyleEmptyAndWarnsOnce() =>
        RunSta(() =>
        {
            Assert.Null(Application.Current);

            FieldInfo warned = typeof(CardToggle).GetField("_warnedMissingGlobalStyle",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(warned);
            warned.SetValue(null, false);

            var first = new CardToggle("第一");
            Assert.Null(first.Style);
            Assert.Equal(DependencyProperty.UnsetValue, first.ReadLocalValue(Control.TemplateProperty));
            Assert.True((bool)warned.GetValue(null));

            var second = new CardToggle("第二");
            Assert.Null(second.Style);
            Assert.True((bool)warned.GetValue(null));

            // 还原哨兵，避免影响其它同进程用例的解释。
            warned.SetValue(null, false);
        });
}
