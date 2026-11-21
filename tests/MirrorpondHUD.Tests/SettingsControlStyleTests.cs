using System.Linq;
using MirrorpondHUD.Ui.Controls;
using Xunit;

public sealed class SettingsControlStyleTests
{
    [Fact]
    public void ExpectedKeysAreStableAndUnique()
    {
        string[] expected =
        {
            "SettingsSection", "SettingsFormRow", "SettingsFormLabel", "SettingsFormHint",
            "SettingsCheckBox", "SettingsTextInput", "SettingsSelect", "SettingsNumber",
            "SettingsSlider", "SettingsSegmented", "SettingsColorLabel", "SettingsColorSwatch",
            "SettingsColorInput", "SettingsColorPickerButton", "SettingsDivider", "SettingsPageShell"
        };

        Assert.Equal(expected, SettingsControlStyles.All);
        Assert.Equal(expected.Length, expected.Distinct().Count());
    }
}
