using System;
using System.Collections.Generic;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

internal static class HotkeyFeedback
{
    internal static int CountBindings(Settings settings, string combination, IList<ICardModule> modules = null)
    {
        if (settings?.Hotkeys is null || !HotkeyManager.TryParse(combination, out uint mods, out uint key)) return 0;
        int count = 0;
        void Count(string value)
        {
            if (HotkeyManager.TryParse(value, out uint otherMods, out uint otherKey) && mods == otherMods && key == otherKey) count++;
        }
        Count(settings.Hotkeys.ToggleOverlay);
        Count(settings.Hotkeys.OpenSettings);
        Count(settings.Hotkeys.ToggleLock);
        var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (settings.Cards is not null)
            foreach (CardSettings card in settings.Cards)
                if (card is not null && !string.IsNullOrWhiteSpace(card.Kind)) kinds.Add(card.Kind);
        foreach (ICardModule module in modules ?? CardRegistry.Modules)
        {
            if (module is not ICardHotkeySource source || !kinds.Contains(module.Kind) || source.HotkeyActions is null) continue;
            foreach (CardHotkeyAction action in source.HotkeyActions)
            {
                string stored = settings.Hotkeys.GetCardAction(action.Action);
                Count(string.IsNullOrWhiteSpace(stored) ? action.DefaultHotkey : stored);
            }
        }
        if (settings.Cards is not null)
            foreach (CardSettings card in settings.Cards) if (card is not null && !card.Resident) Count(card.Hotkey);
        return count;
    }

    internal static string Describe(Settings settings, string combination)
    {
        if (string.IsNullOrWhiteSpace(combination)) return "未启用";
        if (!HotkeyManager.TryParse(combination, out _, out _)) return "格式无效：请录制修饰键与一个主键";
        if (!HotkeyManager.CheckAvailable(combination)) return "系统占用：请更换组合键";
        int count = CountBindings(settings, combination);
        return count > 1 ? $"应用内共享：同时触发 {count} 个动作" : "可用";
    }
}
