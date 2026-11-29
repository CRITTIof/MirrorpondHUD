using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class HotkeyForegroundTests
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [Fact]
    public void SuspendingReleasesKeysAndResumingRestoresLatestBindings() => ParticleContainmentTests.RunSta(() =>
    {
        using var manager = new HotkeyManager();
        Assert.True(manager.Register("test", "Ctrl+Alt+Shift+F24"));
        var suspend = typeof(HotkeyManager).GetMethod("SetSuspended", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(suspend);
        Assert.True((bool)suspend.Invoke(manager, new object[] { true }));
        Assert.True(RegisterHotKey(IntPtr.Zero, 31001, 7, 0x87));
        Assert.True(UnregisterHotKey(IntPtr.Zero, 31001));
        Assert.True(RegisterHotKey(IntPtr.Zero, 31004, 7, 0x85));
        try { Assert.False(manager.Register("test", "Ctrl+Alt+Shift+F22")); }
        finally { Assert.True(UnregisterHotKey(IntPtr.Zero, 31004)); }
        Assert.True((bool)suspend.Invoke(manager, new object[] { false }));
        Assert.False(RegisterHotKey(IntPtr.Zero, 31005, 7, 0x87));
        Assert.True((bool)suspend.Invoke(manager, new object[] { true }));
        Assert.True(manager.Register("test", "Ctrl+Alt+Shift+F23"));
        Assert.True((bool)suspend.Invoke(manager, new object[] { false }));
        Assert.False(RegisterHotKey(IntPtr.Zero, 31002, 7, 0x86));
        manager.Detach("test");
        Assert.True(RegisterHotKey(IntPtr.Zero, 31003, 7, 0x86));
        Assert.True(UnregisterHotKey(IntPtr.Zero, 31003));
    });

    [Fact]
    public void SuspendedSharedKeyConflictPreservesPreviousActionBinding() => ParticleContainmentTests.RunSta(() =>
    {
        using var manager = new HotkeyManager();
        Assert.True(manager.Register("first", "Ctrl+Alt+Shift+F24"));
        Assert.True(manager.Register("second", "Ctrl+Alt+Shift+F23"));
        var suspend = typeof(HotkeyManager).GetMethod("SetSuspended", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True((bool)suspend.Invoke(manager, new object[] { true }));
        Assert.True(RegisterHotKey(IntPtr.Zero, 31010, 7, 0x87));
        try { Assert.False(manager.Register("second", "Ctrl+Alt+Shift+F24")); }
        finally { Assert.True(UnregisterHotKey(IntPtr.Zero, 31010)); }
        Assert.True((bool)suspend.Invoke(manager, new object[] { false }));
        Assert.False(RegisterHotKey(IntPtr.Zero, 31011, 7, 0x86));
        manager.Detach("second");
        Assert.True(RegisterHotKey(IntPtr.Zero, 31012, 7, 0x86));
        Assert.True(UnregisterHotKey(IntPtr.Zero, 31012));
    });

    [Fact]
    public void SettingsForegroundSuppressesAllRoutesAndRestoresAfterFocusLeaves() => ParticleContainmentTests.RunSta(() =>
    {
        using var manager = new HotkeyManager();
        var host = new Host();
        using var router = new HotkeyRouter(manager, host);
        var dispatch = typeof(HotkeyRouter).GetMethod("OnHotkey", BindingFlags.Instance | BindingFlags.NonPublic);
        string[] actions = { HotkeyManager.ActionToggleOverlay, HotkeyManager.ActionOpenSettings,
            HotkeyManager.ActionToggleLock, "card:test", "test.action" };
        host.SettingsForeground = true;
        foreach (string action in actions) dispatch.Invoke(router, new object[] { action });
        Assert.Equal(0, host.Calls);
        host.SettingsForeground = false;
        foreach (string action in actions) dispatch.Invoke(router, new object[] { action });
        Assert.Equal(5, host.Calls);
    });

    sealed class Host : IHotkeyHost
    {
        public Settings Settings { get; } = new();
        public IList<CardSlot> Cards { get { Calls++; return new List<CardSlot>(); } }
        public bool TrayVisible => false;
        public bool SettingsForeground { get; set; }
        public int Calls;
        public void ToggleVisibility() => Calls++;
        public void ShowSettings() => Calls++;
        public void ToggleLock() => Calls++;
        public CardSlot FindCard(string id) { Calls++; return null; }
        public void ToggleCard(CardSlot slot) => Calls++;
        public void SaveSettings() { }
        public void ReloadSettings() { }
        public void ShowBalloon(string title, string text) { }
    }
}
