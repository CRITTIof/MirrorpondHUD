using System.Reflection;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class CardToggleTests
{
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
}
