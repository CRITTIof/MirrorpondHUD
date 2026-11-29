using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class MarkdownAppearanceTests
{
    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e999")]
    public void SharedNumberRowRejectsNonFiniteInputWithoutTouchingStoredValue(string input) => ParticleContainmentTests.RunSta(() =>
    {
        double stored = 14;
        int writes = 0;
        var slider = new Slider { Minimum = 6, Maximum = 96, Value = stored };
        var box = new TextBox();
        var row = AppearanceNumberRow.Attach(slider, box, "0.##", (value, notify) => { stored = value; writes++; });
        row.SetValue(stored);
        box.Text = input;
        row.CommitInteractive();
        Assert.Equal(14, stored);
        Assert.Equal(0, writes);
        Assert.Equal("14", box.Text);
        box.Text = input;
        row.CommitPendingEdits();
        Assert.Equal(0, writes);
        Assert.Equal("14", box.Text);
    });

    [Fact]
    public void ThemeExportAndPartialImportPreserveIndependentMarkdownSettings()
    {
        var settings = new Settings();
        settings.Style.Markdown.Heading3.FontSize = 28;
        settings.Style.Markdown.Code.FontFamily = "Consolas";
        settings.Style.Markdown.Code.LineHeight = 29;
        Assert.True(ThemeFile.TryParse(ThemeFile.Export(settings), out ThemeDocument exported, out string exportError), exportError);
        var restored = new Settings();
        exported.ApplyTo(restored);
        Assert.Equal(28, restored.Style.Markdown.Heading3.FontSize);
        Assert.Equal("Consolas", restored.Style.Markdown.Code.FontFamily);
        Assert.Equal(29, restored.Style.Markdown.Code.LineHeight);
        Assert.True(ThemeFile.TryParse("{\"appearance\":{\"typography\":{\"markdown\":{\"heading2\":{\"fontSize\":31}}}}}", out ThemeDocument partial, out string error), error);
        partial.ApplyTo(restored);
        Assert.Equal(31, restored.Style.Markdown.Heading2.FontSize);
        Assert.Equal(28, restored.Style.Markdown.Heading3.FontSize);
        Assert.Equal("Consolas", restored.Style.Markdown.Code.FontFamily);
        Assert.False(ThemeFile.TryParse("{\"appearance\":{\"typography\":{\"markdown\":{\"body\":{\"fontSize\":0}}}}}", out _, out error));
        Assert.Contains("markdown.body.fontSize", error);
        Assert.False(ThemeFile.TryParse("{\"appearance\":{\"typography\":{\"markdown\":{\"code\":5}}}}", out _, out error));
        Assert.Contains("markdown.code", error);
    }

    [Fact]
    public void SectionCommitsPreviousCategoryAndRebindsToCurrentSettingsTree() => ParticleContainmentTests.RunSta(() =>
    {
        var settings = new Settings();
        int changes = 0;
        var context = new SettingsSectionContext { Settings = settings, AppearanceChanged = () => changes++ };
        var section = new AppearanceMarkdownSection();
        FrameworkElement view = section.CreateView(context);
        var selector = Descendants(view).OfType<CardSelect>().Single();
        var rows = Descendants(view).OfType<CardFormRow>().ToArray();
        var size = Descendants(rows.Single(row => row.Label == "字号")).OfType<TextBox>().Single();
        size.Text = "27";
        Assert.True(section.HasPendingEdits);
        selector.SelectedIndex = 2;
        Assert.Equal(27, settings.Style.Markdown.Body.FontSize);
        Assert.Equal("22", size.Text);
        size.Text = "33";
        section.CommitPendingEdits();
        Assert.Equal(33, settings.Style.Markdown.Heading2.FontSize);
        var newSettings = new Settings();
        section.Reload(newSettings);
        size.Text = "35";
        section.CommitPendingEdits();
        Assert.Equal(35, newSettings.Style.Markdown.Heading2.FontSize);
        Assert.Equal(33, settings.Style.Markdown.Heading2.FontSize);
        Assert.Equal(0, changes);
    });

    static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency)
                foreach (DependencyObject nested in Descendants(dependency)) yield return nested;
    }
}
