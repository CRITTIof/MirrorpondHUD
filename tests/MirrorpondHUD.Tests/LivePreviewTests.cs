using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

/// <summary>
/// 2.51.1 实时预览（方案 B）的纯逻辑 / 窗口接线约束。
///
/// 覆盖三件事：
/// · <see cref="SettingsApplier.ApplyPreview"/> 只预览、不落盘 / 不注册热键 / 不改开机自启，
///   并且卡片内容与顺序都跟着草稿走；
/// · 放弃预览用上次保存并应用的 live 树把叠层推回去（<c>AbortLivePreview</c>）；
/// · 外观页新增的「恢复默认设置…」按钮接到窗口的完整默认逻辑，原「仅还原外观」保留原行为。
///
/// 为什么窗口用 <see cref="RuntimeHelpers.GetUninitializedObject"/>：真实 SettingsWindow 的
/// InitializeComponent 依赖 Application 资源（StaticResource LucideFont），测试进程刻意没有
/// <c>Application.Current</c>（<see cref="CardToggleTests"/> 锁定该约定）。这里只驱动不触碰
/// 可视树的预览字段 / 计时器方法，与既有 <c>CreateSectionContext</c> 反射测试同一手法。
/// </summary>
public sealed class LivePreviewTests
{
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

    // ==================== ApplyPreview ====================

    [Fact]
    public void ApplyPreviewDoesNotPersistRebuildHotkeysOrAutoStart() => RunSta(() =>
    {
        Settings live = CreateLiveSettings();
        var host = new PreviewHost(live);
        SettingsApplier applier = CreateApplier(host);

        // 预览不得写盘：settings.json 的内容 / mtime 必须原样不动。
        string settingsPath = ConfigStore.Path;
        bool existed = File.Exists(settingsPath);
        byte[] beforeBytes = existed ? File.ReadAllBytes(settingsPath) : null;
        DateTime beforeWrite = existed ? File.GetLastWriteTimeUtc(settingsPath) : DateTime.MinValue;
        bool autoStartBefore = AutoStart.IsEnabled();
        string saveErrorBefore = ConfigStore.LastSaveError;

        Settings draft = Clone(live);
        draft.Style.FontSize = 44;
        Assert.True(applier.ApplyPreview(draft));

        Assert.Same(draft, host.Settings);
        Assert.Equal(0, host.RebuildHotkeysCalls);
        Assert.Equal(0, host.FinishIntroCalls);
        Assert.True(host.RefreshVisibilityCalls > 0);
        Assert.Equal(autoStartBefore, AutoStart.IsEnabled());
        // P0-2 的副作用位：预览没有走 ConfigStore.Save，失败原因必须原样保留（不写盘 / 不刷新错误）。
        Assert.Equal(saveErrorBefore, ConfigStore.LastSaveError);
        Assert.Equal(existed, File.Exists(settingsPath));
        if (existed)
        {
            Assert.Equal(beforeBytes, File.ReadAllBytes(settingsPath));
            Assert.Equal(beforeWrite, File.GetLastWriteTimeUtc(settingsPath));
        }
    });

    [Fact]
    public void ApplyPreviewSyncsCardContentAndOrder() => RunSta(() =>
    {
        Settings live = CreateLiveSettings();
        var host = new PreviewHost(live);
        SettingsApplier applier = CreateApplier(host);

        Settings draft = Clone(live);
        draft.Cards.Reverse();
        draft.Cards[0].Name = "预览改名";
        draft.Cards[0].Content = "预览模板";
        draft.Style.CardAlign = "Right";

        Assert.True(applier.ApplyPreview(draft));

        // 卡片内容 / 顺序必须来自草稿：预览不是“只换颜色”。
        Assert.Equal(new[] { "b", "a" }, host.Created.Select(card => card.Id).ToArray());
        Assert.Equal("预览改名", host.Created[0].Name);
        Assert.Equal("预览模板", host.Created[0].Content);
        Assert.Equal("Right", host.Settings.Style.CardAlign);
    });

    [Fact]
    public void ReapplyingLiveSettingsRollsBackPreviewCardsAndStyle() => RunSta(() =>
    {
        Settings live = CreateLiveSettings();
        var host = new PreviewHost(live);
        SettingsApplier applier = CreateApplier(host);

        Settings draft = Clone(live);
        draft.Cards.Reverse();
        draft.Style.FontSize = 44;

        applier.ApplyPreview(draft);
        int previewBatch = host.Created.Count;
        applier.ApplyPreview(live);

        Assert.Same(live, host.Settings);
        Assert.Equal(16, host.Settings.Style.FontSize);
        Assert.Equal(new[] { "a", "b" }, host.Created
            .Skip(previewBatch).Select(card => card.Id).ToArray());
    });

    [Fact]
    public void RuntimeSaveDuringPreviewPersistsOnlyFormalTreeAndRuntimeOverlay() => RunSta(() =>
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "test-temp", Guid.NewGuid().ToString("N"));
        try
        {
            ConfigStore.SetDirectoryOverride(dir);
            Settings live = CreateLiveSettings();
            var host = new PreviewHost(live);
            SettingsApplier applier = CreateApplier(host);
            Settings draft = Clone(live);
            draft.Style.FontSize = 44;
            draft.Cards.Reverse();
            draft.Cards[0].Name = "不应落盘";
            draft.Data.KeyHistoryCount = 42;
            Assert.True(applier.ApplyPreview(draft));
            Assert.Same(live, applier.PersistedSettings);

            // F8 / 拖动 / 卡片 SaveSettings 共用此入口，只允许合并运行时锚点与锁定。
            host.Settings.Overlay.X = 123;
            host.Settings.Overlay.Y = 234;
            host.Settings.Overlay.Monitor = 2;
            host.Settings.Overlay.MonitorDevice = "测试显示器";
            host.Settings.Overlay.Locked = !live.Overlay.Locked;
            Assert.True(applier.SaveSettings());
            Settings saved = Json.Deserialize<Settings>(File.ReadAllText(ConfigStore.Path));
            Assert.Equal(16, saved.Style.FontSize);
            Assert.Equal(new[] { "a", "b" }, saved.Cards.Select(card => card.Id));
            Assert.Equal("B", saved.Cards[1].Name);
            Assert.Equal(live.Data.KeyHistoryCount, saved.Data.KeyHistoryCount);
            Assert.Equal(123, saved.Overlay.X);
            Assert.Equal(234, saved.Overlay.Y);
            Assert.Equal(2, saved.Overlay.Monitor);
            Assert.Equal("测试显示器", saved.Overlay.MonitorDevice);
            Assert.Equal(draft.Overlay.Locked, saved.Overlay.Locked);

            // 只有正式保存把整棵草稿推进到持久树。
            Assert.True(applier.Apply(draft));
            Assert.Same(draft, applier.PersistedSettings);
            saved = Json.Deserialize<Settings>(File.ReadAllText(ConfigStore.Path));
            Assert.Equal(44, saved.Style.FontSize);
            Assert.Equal(new[] { "b", "a" }, saved.Cards.Select(card => card.Id));

            Settings secondDraft = Clone(draft);
            secondDraft.Style.FontSize = 55;
            Assert.True(applier.ApplyPreview(secondDraft));
            Assert.Same(draft, applier.PersistedSettings);
            Assert.True(applier.SaveSettings());
            saved = Json.Deserialize<Settings>(File.ReadAllText(ConfigStore.Path));
            Assert.Equal(44, saved.Style.FontSize);
        }
        finally
        {
            ConfigStore.ClearDirectoryOverride();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedRestoreAndAbortKeepDirtyStatusAndTimerStopped(bool throws) => RunSta(() =>
    {
        var window = CreateUninitializedWindow();
        Settings persisted = CreateLiveSettings();
        SetField(window, "_liveSettings", Clone(persisted));
        SetField(window, "_persistedSettings", new Func<Settings>(() => persisted));
        SetField(window, "StatusText", new System.Windows.Controls.TextBlock());
        Settings received = null;
        SetField(window, "_onPreview", new Func<Settings, bool>(settings =>
        {
            received = settings;
            if (throws) throw new InvalidOperationException("测试恢复故障");
            return false;
        }));
        var timer = new DispatcherTimer();
        timer.Start();
        SetField(window, "_livePreviewTimer", timer);
        Invoke(window, "RestoreLiveState");
        Assert.Same(persisted, received);
        Assert.True((bool)GetField(window, "_dirty"));
        Assert.False(timer.IsEnabled);
        var status = (System.Windows.Controls.TextBlock)GetField(window, "StatusText");
        Assert.Contains("失败", status.Text);

        SetField(window, "_dirty", false);
        Assert.False((bool)Invoke(window, "AbortLivePreview"));
        Assert.Same(persisted, received);
        Assert.True((bool)GetField(window, "_dirty"));
        Assert.Contains("失败", status.Text);
        Assert.False(timer.IsEnabled);
    });

    static object GetField(object target, string name) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    // ==================== 窗口接线 ====================

    [Fact]
    public void AbortLivePreviewStopsTimerAndPushesLiveSettingsBack() => RunSta(() =>
    {
        Settings live = CreateLiveSettings();
        var window = CreateUninitializedWindow();
        SetField(window, "_liveSettings", Clone(live));
        SetField(window, "_persistedSettings", new Func<Settings>(() => live));
        Settings applied = null;
        SetField(window, "_onPreview", new Func<Settings, bool>(settings =>
        {
            applied = settings;
            return true;
        }));

        // 模拟一个还挂着的预览计时器：放弃路径必须停表，不能让它稍后把草稿再盖回来。
        var timer = new DispatcherTimer();
        timer.Start();
        SetField(window, "_livePreviewTimer", timer);

        Invoke(window, "AbortLivePreview");

        Assert.Same(live, applied);
        Assert.False(timer.IsEnabled);
    });

    [Fact]
    public void PreviewTimerOnlyStartsWhenDraftCanBeRead() => RunSta(() =>
    {
        var window = CreateUninitializedWindow();
        SetField(window, "_working", CreateLiveSettings());
        SetField(window, "_onPreview", new Func<Settings, bool>(_ => true));

        // 正常：有宿主回调 + 工作副本 → 防抖计时器启动。
        Invoke(window, "RequestLivePreview");
        Assert.True((bool)GetProperty(window, "IsLivePreviewPending"));

        Invoke(window, "StopLivePreview");
        Assert.False((bool)GetProperty(window, "IsLivePreviewPending"));

        // 加载失败 / 无工作副本 / 无预览宿主：都不应该启动计时器。
        SetField(window, "_loadFailed", true);
        Invoke(window, "RequestLivePreview");
        Assert.False((bool)GetProperty(window, "IsLivePreviewPending"));

        SetField(window, "_loadFailed", false);
        SetField(window, "_working", null);
        Invoke(window, "RequestLivePreview");
        Assert.False((bool)GetProperty(window, "IsLivePreviewPending"));

        SetField(window, "_working", CreateLiveSettings());
        SetField(window, "_onPreview", null);
        Invoke(window, "RequestLivePreview");
        Assert.False((bool)GetProperty(window, "IsLivePreviewPending"));
    });

    [Fact]
    public void AppearanceDefaultButtonCallsFullResetAndKeepsOnlyLookRestore() => RunSta(() =>
    {
        var settings = new Settings();
        int resets = 0;
        SettingsSectionContext context = CreateContext(settings, resetDefaults: () => resets++);
        var section = new AppearanceThemeSection();
        System.Windows.FrameworkElement view = section.CreateView(context);

        List<System.Windows.Controls.Button> buttons = FindAll<System.Windows.Controls.Button>(view);
        System.Windows.Controls.Button resetAll = buttons.Single(button =>
            string.Equals(button.Content as string, "恢复默认设置…", StringComparison.Ordinal));
        Assert.True(resetAll.IsEnabled);
        resetAll.RaiseEvent(new System.Windows.RoutedEventArgs(
            System.Windows.Controls.Primitives.ButtonBase.ClickEvent, resetAll));
        Assert.Equal(1, resets);

        // 原按钮保留原行为，只改文案；不能再叫「还原默认」。
        System.Windows.Controls.Button restoreLook = buttons.Single(button =>
            string.Equals(button.Content as string, "仅还原外观", StringComparison.Ordinal));
        Assert.NotNull(restoreLook);
        Assert.DoesNotContain(buttons, button =>
            string.Equals(button.Content as string, "还原默认", StringComparison.Ordinal));

        // 无 ResetDefaults 回调的宿主：按钮禁用并给出可见原因，不假装成功。
        SettingsSectionContext bare = CreateContext(new Settings());
        var bareSection = new AppearanceThemeSection();
        System.Windows.FrameworkElement bareView = bareSection.CreateView(bare);
        System.Windows.Controls.Button disabled = FindAll<System.Windows.Controls.Button>(bareView)
            .Single(button => string.Equals(button.Content as string, "恢复默认设置…", StringComparison.Ordinal));
        Assert.False(disabled.IsEnabled);
        Assert.Contains("不支持", disabled.ToolTip as string);
    });

    [Fact]
    public void CreateSectionContextWiresFullResetDefaults() => RunSta(() =>
    {
        var window = CreateUninitializedWindow();
        SetField(window, "_working", new Settings());
        SettingsSectionContext context = (SettingsSectionContext)Invoke(window, "CreateSectionContext");

        // 完整默认设置的唯一入口：必须是窗口的 ResetAllDefaults，而不是某个分区的局部还原。
        Assert.NotNull(context.ResetDefaults);
        MethodInfo reset = typeof(SettingsWindow).GetMethod(
            "ResetAllDefaults", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(reset);
        Assert.Equal("ResetAllDefaults", reset.Name);
    });

    // ==================== 工具 ====================

    static Settings CreateLiveSettings()
    {
        var settings = new Settings
        {
            Cards = new List<CardSettings>
            {
                new() { Id = "a", Kind = "infotext", Name = "A", Resident = true },
                new() { Id = "b", Kind = "infotext", Name = "B", Resident = true },
            },
        };
        settings.Style.FontSize = 16;
        settings.Normalize();
        CardModel.Normalize(settings);
        return settings;
    }

    static Settings Clone(Settings source) =>
        Json.Deserialize<Settings>(Json.Serialize(source));

    static SettingsApplier CreateApplier(PreviewHost host)
    {
        var layout = new CardLayoutCoordinator(
            host.Cards, () => host.Settings, () => false, Dispatcher.CurrentDispatcher);
        var render = new RenderScheduler(
            new PreviewRenderHost(host), Dispatcher.CurrentDispatcher);
        return new SettingsApplier(host, render, layout, new KeyHistory());
    }

    static SettingsWindow CreateUninitializedWindow() =>
        (SettingsWindow)RuntimeHelpers.GetUninitializedObject(typeof(SettingsWindow));

    static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field.SetValue(target, value);
    }

    static object Invoke(object target, string name)
    {
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        return method.Invoke(target, null);
    }

    static object GetProperty(object target, string name)
    {
        PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(property);
        return property.GetValue(target);
    }

    static List<T> FindAll<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        var found = new List<T>();
        var pending = new Stack<System.Windows.DependencyObject>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            System.Windows.DependencyObject current = pending.Pop();
            if (current is T match) found.Add(match);
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++)
                pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(current, i));
        }
        return found;
    }

    static SettingsSectionContext CreateContext(Settings settings, Action resetDefaults = null) => new()
    {
        Settings = settings,
        Dark = true,
        Style = settings.Style,
        Changed = () => { },
        AppearanceChanged = () => { },
        SetStatus = _ => { },
        OnPosition = (_, _, _) => { },
        Devices = new StubDeviceSource(),
        Colors = new SettingsColorRegistry(),
        ResetDefaults = resetDefaults,
    };

    /// <summary>预览宿主：卡片列表永远为空（每次 ApplyPreview 都走 CreateSlot），只记创建顺序。</summary>
    sealed class PreviewHost : ISettingsHost
    {
        public PreviewHost(Settings settings) => Settings = settings;

        public Settings Settings { get; set; }
        public IList<CardSlot> Cards { get; } = new EmptyCardList();
        public bool OverlayVisible { get; set; }
        public List<CardSettings> Created { get; } = new();
        public int RebuildHotkeysCalls { get; private set; }
        public int FinishIntroCalls { get; private set; }
        public int RefreshVisibilityCalls { get; private set; }

        public CardSlot CreateSlot(CardSettings config)
        {
            Created.Add(config);
            return new CardSlot { Config = config };
        }

        public void RebindSlot(CardSlot slot, CardSettings config, bool summoned) =>
            throw new InvalidOperationException("测试的卡片列表永远为空，不应复用槽位");
        public void CloseSlot(CardSlot slot) { }
        public void ShowCard(CardSlot slot, string text, bool animate) { }
        public void HideCard(CardSlot slot, bool animate) { }
        public void BeginCardDrag(CardSlot slot) { }
        public void OnCardDragging(CardSlot slot, int dx, int dy) { }
        public void ToggleCommandCard(CardSlot slot) { }
        public void ExitCommandLine() { }
        public void FinishIntro() => FinishIntroCalls++;
        public void RefreshVisibility() => RefreshVisibilityCalls++;
        public void RebuildHotkeys() => RebuildHotkeysCalls++;
        public void UpdateEngine() { }
        public void RefreshTray() { }
        public void SyncSettingsWindowAnchor(double x, double y, int monitor) { }
    }

    sealed class PreviewRenderHost : IRenderHost
    {
        readonly PreviewHost _host;
        public PreviewRenderHost(PreviewHost host) => _host = host;

        public Settings Settings => _host.Settings;
        public IList<CardSlot> Cards => _host.Cards;
        public KeyHistory Keys { get; } = new();
        public bool OverlayVisible => false;
        public bool IntroRunning => false;
        public bool IsIntroCard(CardSlot slot) => false;
        public void IntroLayoutChanged() { }
        public void LayoutIfNeeded() { }
        public void ReleaseContent(CardSlot slot) { }
        public void ShowCard(CardSlot slot, string text) { }
    }

    /// <summary>空列表：SyncCards 的 Clear / Add 不保留槽位，避免测试依赖 OverlayWindow。</summary>
    sealed class EmptyCardList : IList<CardSlot>
    {
        public int Count => 0;
        public bool IsReadOnly => false;
        public CardSlot this[int index]
        {
            get => throw new ArgumentOutOfRangeException(nameof(index));
            set => throw new NotSupportedException();
        }

        public void Add(CardSlot item) { }
        public void Clear() { }
        public bool Contains(CardSlot item) => false;
        public void CopyTo(CardSlot[] array, int arrayIndex) { }
        public IEnumerator<CardSlot> GetEnumerator() { yield break; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public int IndexOf(CardSlot item) => -1;
        public void Insert(int index, CardSlot item) => throw new NotSupportedException();
        public bool Remove(CardSlot item) => false;
        public void RemoveAt(int index) => throw new NotSupportedException();
    }

    sealed class StubDeviceSource : ISettingsDeviceSource
    {
        public void BeginEnumeration() { }
        public bool Failed => false;
        public bool IsSnapshotPending => false;

        public (IReadOnlyList<string> Items, int SelectedIndex) GetMonitorOptions(int current) =>
            (new[] { "显示器 1" }, 0);

        public (IReadOnlyList<string> Items, int SelectedIndex) GetGpuOptions(int current) =>
            (new[] { "汇总（所有 GPU）" }, 0);

        public (IReadOnlyList<string> Items, int SelectedIndex) GetAdapterOptions(string current) =>
            (new[] { "自动选择（流量最大的网卡）" }, 0);

        public (IReadOnlyList<string> Items, bool SnapshotAvailable) GetFixedDriveOptions() =>
            (Array.Empty<string>(), false);

        public (IReadOnlyList<string> Items, int SelectedIndex) GetRefreshOptions(int current)
        {
            List<string> items = SettingsDeviceCatalog.GetRefreshOptions(current, out int index);
            return (items, index);
        }

        public (IReadOnlyList<string> Items, int SelectedIndex) GetNvidiaOptions(int current)
        {
            List<string> items = SettingsDeviceCatalog.GetNvidiaOptions(current, out int index);
            return (items, index);
        }

        public IReadOnlyList<int> RefreshOptions => SettingsDeviceCatalog.RefreshOptions;
        public IReadOnlyList<int> NvidiaOptions => SettingsDeviceCatalog.NvidiaOptions;
        public void RequestAdapterRefresh() { }
    }
}
