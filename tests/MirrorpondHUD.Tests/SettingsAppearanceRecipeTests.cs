using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// Task 7：外观包 recipe 是设置页控件的覆盖契约。
///
/// 内置三包必须把 Task 1 的 <see cref="SettingsControlStyles"/> 键完整填进 recipe，
/// 否则运行时只能盖住一部分控件，换包时其余控件会静默留在上一套皮肤。
/// Core 不能引用 UiKit，所以这里的字面量由测试反向对齐常量表；任何一侧改名都会先在这里失败。
/// </summary>
public sealed class SettingsAppearanceRecipeTests
{
    [Fact]
    public void BuiltInPacksExposeAllRecipeKeys()
    {
        foreach (SettingsAppearancePack pack in SettingsAppearanceCatalog.Load())
        {
            Assert.StartsWith("Settings", pack.FormRowStyle);
            Assert.StartsWith("Settings", pack.FormLabelStyle);
            Assert.StartsWith("Settings", pack.FormHintStyle);
            Assert.StartsWith("Settings", pack.CheckBoxStyle);
            Assert.StartsWith("Settings", pack.TextInputStyle);
            Assert.StartsWith("Settings", pack.SelectStyle);
            Assert.StartsWith("Settings", pack.NumberStyle);
            Assert.StartsWith("Settings", pack.SliderStyle);
            Assert.StartsWith("Settings", pack.SegmentedStyle);
            Assert.StartsWith("Settings", pack.ColorLabelStyle);
            Assert.StartsWith("Settings", pack.ColorSwatchStyle);
            Assert.StartsWith("Settings", pack.ColorInputStyle);
            Assert.StartsWith("Settings", pack.ColorPickerButtonStyle);
            Assert.StartsWith("Settings", pack.DividerStyle);
            Assert.StartsWith("Settings", pack.PageShellStyle);
            Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
        }
    }

    [Fact]
    public void DefaultPackUsesContractKeysExactly()
    {
        SettingsAppearancePack pack = SettingsAppearanceCatalog.Find("endfield");

        Assert.Equal(SettingsControlStyles.FormRow, pack.FormRowStyle);
        Assert.Equal(SettingsControlStyles.FormLabel, pack.FormLabelStyle);
        Assert.Equal(SettingsControlStyles.FormHint, pack.FormHintStyle);
        Assert.Equal(SettingsControlStyles.CheckBox, pack.CheckBoxStyle);
        Assert.Equal(SettingsControlStyles.TextInput, pack.TextInputStyle);
        Assert.Equal(SettingsControlStyles.Select, pack.SelectStyle);
        Assert.Equal(SettingsControlStyles.Number, pack.NumberStyle);
        Assert.Equal(SettingsControlStyles.Slider, pack.SliderStyle);
        Assert.Equal(SettingsControlStyles.Segmented, pack.SegmentedStyle);
        Assert.Equal(SettingsControlStyles.ColorLabel, pack.ColorLabelStyle);
        Assert.Equal(SettingsControlStyles.ColorSwatch, pack.ColorSwatchStyle);
        Assert.Equal(SettingsControlStyles.ColorInput, pack.ColorInputStyle);
        Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
        Assert.Equal(SettingsControlStyles.Divider, pack.DividerStyle);
        Assert.Equal(SettingsControlStyles.PageShell, pack.PageShellStyle);
    }

    [Fact]
    public void EndfieldRecipeCoversEveryNonSectionContractKey()
    {
        SettingsAppearancePack pack = SettingsAppearanceCatalog.Find("endfield");
        string[] recipe =
        {
            pack.FormRowStyle, pack.FormLabelStyle, pack.FormHintStyle, pack.CheckBoxStyle,
            pack.TextInputStyle, pack.SelectStyle, pack.NumberStyle, pack.SliderStyle,
            pack.SegmentedStyle, pack.ColorLabelStyle, pack.ColorSwatchStyle, pack.ColorInputStyle,
            pack.ColorPickerButtonStyle, pack.DividerStyle, pack.PageShellStyle
        };

        // 分区容器（SettingsSection）不在这张 recipe 表里：它由既有 SectionTitleStyle 管标题，
        // Expander 容器本身留给后续分区模块；其余 15 个键必须一一覆盖，不能重复或漏项。
        string[] expected = SettingsControlStyles.All
            .Where(key => !string.Equals(key, SettingsControlStyles.Section, StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(expected.Length, recipe.Length);
        Assert.Equal(recipe.Length, recipe.Distinct(StringComparer.Ordinal).Count());
        Assert.All(recipe, key => Assert.Contains(key, expected));
    }

    [Fact]
    public void NewPackStartsWithContractDefaults()
    {
        // 字段初始值就是契约键：内置包不写 recipe 时也天然覆盖默认样式，
        // 不会因为忘记在 Catalog 里补一行而留下空字符串（运行时只会 Warn 并保留默认）。
        var pack = new SettingsAppearancePack();

        Assert.Equal(SettingsControlStyles.FormRow, pack.FormRowStyle);
        Assert.Equal(SettingsControlStyles.FormLabel, pack.FormLabelStyle);
        Assert.Equal(SettingsControlStyles.FormHint, pack.FormHintStyle);
        Assert.Equal(SettingsControlStyles.CheckBox, pack.CheckBoxStyle);
        Assert.Equal(SettingsControlStyles.TextInput, pack.TextInputStyle);
        Assert.Equal(SettingsControlStyles.Select, pack.SelectStyle);
        Assert.Equal(SettingsControlStyles.Number, pack.NumberStyle);
        Assert.Equal(SettingsControlStyles.Slider, pack.SliderStyle);
        Assert.Equal(SettingsControlStyles.Segmented, pack.SegmentedStyle);
        Assert.Equal(SettingsControlStyles.ColorLabel, pack.ColorLabelStyle);
        Assert.Equal(SettingsControlStyles.ColorSwatch, pack.ColorSwatchStyle);
        Assert.Equal(SettingsControlStyles.ColorInput, pack.ColorInputStyle);
        Assert.Equal(SettingsControlStyles.ColorPickerButton, pack.ColorPickerButtonStyle);
        Assert.Equal(SettingsControlStyles.Divider, pack.DividerStyle);
        Assert.Equal(SettingsControlStyles.PageShell, pack.PageShellStyle);
    }

    // ── Task 7 fix：recipe 运行时的三条回退分支 ───────────────────────────────
    // 内置三包目前都用默认 key，所以“包指向另一个已存在 Style / 类型不符 / 切回默认”
    // 以前只有代码审查、没有可执行证据（P1 评审 I-1）。这里用 internal ApplyRecipe 测试缝，
    // 每个用例独立 ResourceDictionary + 独立 RecipeState，避免静态默认缓存跨用例串味。

    /// <summary>WPF 样式/资源字典有线程亲和性，与 <see cref="TextCanvasLayoutTests"/> 一样在 STA 线程里跑。</summary>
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

    /// <summary>只跑 CheckBox 一个部件，其余 14 个 key 不参与用例，断言范围最小。</summary>
    static Dictionary<string, Type> CheckBoxTarget() => new(StringComparer.Ordinal)
    {
        [SettingsControlStyles.CheckBox] = typeof(CheckBox)
    };

    /// <summary>模拟 Application 资源查找：只认测试给的字典，缺 key 返回 null（与 TryFindResource 一致）。</summary>
    static RecipeState ResolverFor(Dictionary<string, Style> available) =>
        new(key => available.TryGetValue(key, out Style style) ? style : null);

    [Fact]
    public void CustomRecipeKeyReplacesDefaultStyle() =>
        RunSta(() =>
        {
            var resources = new ResourceDictionary();
            Style defaultStyle = new(typeof(CheckBox));
            resources[SettingsControlStyles.CheckBox] = defaultStyle;

            Style alt = new(typeof(CheckBox));
            var available = new Dictionary<string, Style>(StringComparer.Ordinal)
            {
                ["SettingsCheckBoxAlt"] = alt
            };
            var pack = new SettingsAppearancePack { CheckBoxStyle = "SettingsCheckBoxAlt" };

            SettingsAppearanceRuntime.ApplyRecipe(resources, pack, CheckBoxTarget(), ResolverFor(available));

            // 非默认 recipe key 必须真的换掉目标资源，而不是静默留在默认样式。
            Assert.Same(alt, resources[SettingsControlStyles.CheckBox]);
            Assert.NotSame(defaultStyle, resources[SettingsControlStyles.CheckBox]);
        });

    [Fact]
    public void MissingRecipeKeyKeepsDefaultStyle() =>
        RunSta(() =>
        {
            var resources = new ResourceDictionary();
            Style defaultStyle = new(typeof(CheckBox));
            resources[SettingsControlStyles.CheckBox] = defaultStyle;

            var pack = new SettingsAppearancePack { CheckBoxStyle = "NoSuchStyle" };
            var state = ResolverFor(new Dictionary<string, Style>(StringComparer.Ordinal));

            // 缺 key 不是异常路径：Warn 一次并回退默认，资源里不能出现 null / 未解析引用。
            SettingsAppearanceRuntime.ApplyRecipe(resources, pack, CheckBoxTarget(), state);

            Assert.Same(defaultStyle, resources[SettingsControlStyles.CheckBox]);
            Assert.Contains("NoSuchStyle|" + SettingsControlStyles.CheckBox, state.WarnedKeys);
        });

    [Fact]
    public void WrongTargetTypeRecipeKeepsDefaultStyle() =>
        RunSta(() =>
        {
            var resources = new ResourceDictionary();
            Style defaultStyle = new(typeof(CheckBox));
            resources[SettingsControlStyles.CheckBox] = defaultStyle;

            Style wrong = new(typeof(Button));
            var available = new Dictionary<string, Style>(StringComparer.Ordinal)
            {
                ["SettingsCheckBoxWrong"] = wrong
            };
            var pack = new SettingsAppearancePack { CheckBoxStyle = "SettingsCheckBoxWrong" };
            var state = ResolverFor(available);

            // Button 样式不能套在 CheckBox 上：必须校验 TargetType 并回退，不能把错样式写进资源。
            SettingsAppearanceRuntime.ApplyRecipe(resources, pack, CheckBoxTarget(), state);

            Assert.Same(defaultStyle, resources[SettingsControlStyles.CheckBox]);
            Assert.Contains("SettingsCheckBoxWrong|" + SettingsControlStyles.CheckBox, state.WarnedKeys);
        });

    [Fact]
    public void SwitchBackToDefaultKeyRestoresOriginalBaseline() =>
        RunSta(() =>
        {
            var resources = new ResourceDictionary();
            Style defaultStyle = new(typeof(CheckBox));
            resources[SettingsControlStyles.CheckBox] = defaultStyle;

            Style alt = new(typeof(CheckBox));
            var available = new Dictionary<string, Style>(StringComparer.Ordinal)
            {
                ["SettingsCheckBoxAlt"] = alt
            };
            var pack = new SettingsAppearancePack { CheckBoxStyle = "SettingsCheckBoxAlt" };
            var state = ResolverFor(available);

            SettingsAppearanceRuntime.ApplyRecipe(resources, pack, CheckBoxTarget(), state);
            Assert.Same(alt, resources[SettingsControlStyles.CheckBox]);

            // A 包自定义 → B 包默认：此时资源里已经是 alt，基线必须来自 state 首次缓存的 defaultStyle，
            // 不能再按同名 key 回查 resources（那拿到的还是 alt，正是 _defaultSectionTitle 的老陷阱）。
            pack.CheckBoxStyle = SettingsControlStyles.CheckBox;
            SettingsAppearanceRuntime.ApplyRecipe(resources, pack, CheckBoxTarget(), state);

            Assert.Same(defaultStyle, resources[SettingsControlStyles.CheckBox]);
        });

    // ── 整分支评审 T7：生产 recipe 目标表此前只有代码审查，没有测试锁 ─────────────
    // 目标表与 _recipeTargets / RecipeKeyOf 是两处手写映射：漏一个键 → 换包静默不生效；
    // 映射错字段 → 勾选框穿上输入框皮肤。这里直接锁生产表，而不是测试自己再抄一份。

    [Fact]
    public void RecipeTargetsCoverEveryContractKeyExceptSection()
    {
        string[] expected = SettingsControlStyles.All
            .Where(key => !string.Equals(key, SettingsControlStyles.Section, StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(expected.Length, SettingsAppearanceRuntime.RecipeTargets.Count);
        Assert.All(expected, key => Assert.True(
            SettingsAppearanceRuntime.RecipeTargets.ContainsKey(key), $"recipe 目标表缺少 {key}"));
        Assert.False(SettingsAppearanceRuntime.RecipeTargets.ContainsKey(SettingsControlStyles.Section));
    }

    [Fact]
    public void RecipeKeyOfMapsEveryTargetToItsPackField()
    {
        SettingsAppearancePack pack = SettingsAppearanceCatalog.Find("endfield");
        var expected = new Dictionary<string, Func<SettingsAppearancePack, string>>(StringComparer.Ordinal)
        {
            [SettingsControlStyles.FormRow] = p => p.FormRowStyle,
            [SettingsControlStyles.FormLabel] = p => p.FormLabelStyle,
            [SettingsControlStyles.FormHint] = p => p.FormHintStyle,
            [SettingsControlStyles.CheckBox] = p => p.CheckBoxStyle,
            [SettingsControlStyles.TextInput] = p => p.TextInputStyle,
            [SettingsControlStyles.Select] = p => p.SelectStyle,
            [SettingsControlStyles.Number] = p => p.NumberStyle,
            [SettingsControlStyles.Slider] = p => p.SliderStyle,
            [SettingsControlStyles.Segmented] = p => p.SegmentedStyle,
            [SettingsControlStyles.ColorLabel] = p => p.ColorLabelStyle,
            [SettingsControlStyles.ColorSwatch] = p => p.ColorSwatchStyle,
            [SettingsControlStyles.ColorInput] = p => p.ColorInputStyle,
            [SettingsControlStyles.ColorPickerButton] = p => p.ColorPickerButtonStyle,
            [SettingsControlStyles.Divider] = p => p.DividerStyle,
            [SettingsControlStyles.PageShell] = p => p.PageShellStyle,
        };

        MethodInfo recipeKeyOf = typeof(SettingsAppearanceRuntime).GetMethod("RecipeKeyOf",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(recipeKeyOf);

        foreach (KeyValuePair<string, Func<SettingsAppearancePack, string>> entry in expected)
        {
            string actual = (string)recipeKeyOf.Invoke(null, new object[] { pack, entry.Key });
            Assert.Equal(entry.Value(pack), actual);
        }

        // 目标表与字段映射必须同键集：任一方向漏项都会让某个部件换包后静默留旧皮肤。
        Assert.Equal(
            expected.Keys.OrderBy(k => k, StringComparer.Ordinal),
            SettingsAppearanceRuntime.RecipeTargets.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }
}
