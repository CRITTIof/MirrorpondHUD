using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class SettingsControlStyleTests
{
    [Fact]
    public void ExpectedKeysAreStableAndOrdered()
    {
        string[] expected =
        {
            "SettingsSection", "SettingsFormRow", "SettingsFormLabel", "SettingsFormHint",
            "SettingsCheckBox", "SettingsTextInput", "SettingsSelect", "SettingsNumber",
            "SettingsSlider", "SettingsSegmented", "SettingsColorLabel", "SettingsColorSwatch",
            "SettingsColorInput", "SettingsColorPickerButton", "SettingsDivider", "SettingsPageShell"
        };

        // All 是外观包/运行时共用的唯一顺序清单：顺序与视觉基线一致，且只读。
        Assert.Equal(expected, SettingsControlStyles.All);
    }
}
