using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Input;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class CommandInputTests
{
    [Fact]
    public void CommandImeIsOptionalAndDefaultsToEnabled() => ParticleContainmentTests.RunSta(() =>
    {
        var assembly = Assembly.LoadFrom(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "bin", "Release", "plugins", "cards", "builtin.command", "MirrorpondHUD.Cards.Command.dll")));
        Type settingsType = assembly.GetType("MirrorpondHUD.Core.CommandSettings", true);
        Type viewType = assembly.GetType("MirrorpondHUD.Cards.CommandView", true);
        object command = Activator.CreateInstance(settingsType);
        var field = settingsType.GetField("DisableIme");
        Assert.NotNull(field);
        Assert.False((bool)field.GetValue(command));
        foreach (bool disabled in new[] { false, true })
        {
            field.SetValue(command, disabled);
            object clone = settingsType.GetMethod("Clone").Invoke(command, null);
            Assert.Equal(disabled, field.GetValue(clone));
            string json = Json.Serialize(clone);
            object restored = typeof(Json).GetMethod("Deserialize").MakeGenericMethod(settingsType)
                .Invoke(null, new object[] { json });
            Assert.Equal(disabled, field.GetValue(restored));
            var view = (CliPanelView)Activator.CreateInstance(viewType, new Settings(), clone);
            var input = (TextBox)typeof(CliPanelView).GetField("Input",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
            Assert.Equal(!disabled, InputMethod.GetIsInputMethodEnabled(input));
        }
        object missing = typeof(Json).GetMethod("Deserialize").MakeGenericMethod(settingsType)
            .Invoke(null, new object[] { "{}" });
        Assert.False((bool)field.GetValue(missing));

        var config = new CardSettings { Kind = "command" };
        var editor = (Panel)assembly.GetType("MirrorpondHUD.Cards.CommandCardEditor", true)
            .GetMethod("Create").Invoke(null, new object[] { config, (Action)(() => { }) });
        // A3-03 之后编辑器的行由 CardSettingsForm 统一构建（行不再直接挂在根面板上），
        // 所以这里按视觉树递归找「输入法」那一行的开关，而不是假设层级。
        CardToggle toggle = Descendants(editor).OfType<CardFormRow>()
            .Where(row => row.Label == "输入法")
            .SelectMany(row => Descendants(row).OfType<CardToggle>())
            .FirstOrDefault();
        Assert.NotNull(toggle);
        Assert.False(toggle.IsChecked == true);
        Assert.Equal(DependencyProperty.UnsetValue, toggle.ReadLocalValue(Control.ForegroundProperty));
        toggle.IsChecked = true;
        object saved = assembly.GetType("MirrorpondHUD.Cards.CommandCard", true)
            .GetMethod("CommandOf").Invoke(null, new object[] { config });
        Assert.True((bool)field.GetValue(saved));
    });

    static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency)
                foreach (DependencyObject nested in Descendants(dependency)) yield return nested;
    }
}
