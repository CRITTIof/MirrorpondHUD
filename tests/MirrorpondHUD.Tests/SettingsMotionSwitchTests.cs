using MirrorpondHUD.Core;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// C15 / J3-W1a：「设置窗动效」独立开关的落盘契约。
/// 默认必须是开的——补开关不能顺手把老用户已经在看的设置窗动效关掉。
/// 纯判定（减少动效 / 档位=无 / 截图静音）在宿主内部，由 --selftest 守（见 SelfTest 的
/// ResolveSettingsPageMotion 断言）；测试工程看不到 internal 的 CardMotion。
/// </summary>
public sealed class SettingsMotionSwitchTests
{
    [Fact]
    public void SettingsPageMotionIsOnByDefault()
    {
        var settings = new Settings();

        Assert.True(settings.Behavior.SettingsPageMotion);
    }

    [Fact]
    public void RoundTripKeepsSettingsPageMotionOff()
    {
        var source = new Settings();
        source.Behavior.SettingsPageMotion = false;

        Settings back = Json.Deserialize<Settings>(Json.Serialize(source));

        Assert.NotNull(back);
        Assert.False(back.Behavior.SettingsPageMotion);
    }

    [Fact]
    public void MissingFieldFallsBackToOn()
    {
        // 老配置里没有这个字段：反序列化必须落到默认 true，而不是 bool 默认的 false。
        Settings back = Json.Deserialize<Settings>("{\"Behavior\":{\"ReduceMotion\":false}}");

        Assert.NotNull(back);
        Assert.True(back.Behavior.SettingsPageMotion);
    }
}
