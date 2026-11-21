using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 颜色行的读边界（整分支评审 I-1）与构造默认值（I-5）：
/// UI 允许省略 <c>#</c>，但保存读取的是 <c>Text</c> 原文，必须在读之前把合法写法归一化回填；
/// 无参构造曾把旧默认色改成空串，会让 XAML 里的颜色行在 LoadUi 之前/失败路径上换一种颜色。
/// </summary>
public sealed class CardColorPickerTests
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

    [Fact]
    public void ParameterlessCtorKeepsLegacyDefaultColor() =>
        RunSta(() =>
        {
            // 旧代码 new CardColorPicker() 的默认色是 #FF2F6FEB；XAML 无参构造必须一致。
            Assert.Equal("#FF2F6FEB", new CardColorPicker().Value);
            // 需要空初值的宿主 XAML 显式写 Text=""，两套构造默认值不混用。
            Assert.Equal("", new CardColorPicker(null, "").Value);
        });

    [Fact]
    public void CommitPendingEditsNormalizesTypedColorAndLeavesInvalidAlone() =>
        RunSta(() =>
        {
            var picker = new CardColorPicker(null, "") { Mode = ColorTextMode.StrictRgb };

            // 模拟未失焦的手输：TextChanged 只校验并回调归一化值，输入框里仍是原文。
            picker.InnerTextBox.Text = "F5F5F0";
            Assert.Equal("F5F5F0", picker.Value);

            picker.CommitPendingEdits();
            Assert.Equal("#F5F5F0", picker.Value);
            Assert.True(picker.IsValid);

            // 非法值不写回：保持原文并标红，绝不伪装成可保存的合法值。
            picker.InnerTextBox.Text = "ZZZZZZ";
            picker.CommitPendingEdits();
            Assert.Equal("ZZZZZZ", picker.Value);
            Assert.False(picker.IsValid);
        });
}
