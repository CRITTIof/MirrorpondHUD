using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using System.Collections.Generic;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class SettingsDraftTests
{
    [Fact]
    public void RestoringOneCardFieldPreservesOtherCardsAndExtras()
    {
        var saved = new Settings();
        saved.Cards.Add(new CardSettings { Id = "first", Name = "第一张" });
        saved.Cards.Add(new CardSettings { Id = "second", Name = "第二张" });
        var draft = Json.Deserialize<Settings>(Json.Serialize(saved));
        draft.Cards[0].Name = "新名称";
        draft.Cards[1].Name = "另一个名称";
        draft.Cards[1].Extras["test"] = new Dictionary<string, object> { ["value"] = "保留" };
        var paths = SettingsDraft.Diff(saved, draft);
        Assert.Contains("Cards.@first.Name", paths);
        Assert.True(SettingsDraft.Restore(draft, saved, "Cards.@first.Name"));
        Assert.Equal("第一张", draft.Cards[0].Name);
        Assert.Equal("另一个名称", draft.Cards[1].Name);
        Assert.True(draft.Cards[1].Extras.ContainsKey("test"));
    }

    [Fact]
    public void RestoreOneFieldPreservesOtherDraftChanges()
    {
        var saved = new Settings();
        var draft = Json.Deserialize<Settings>(Json.Serialize(saved));
        draft.Style.FontSize += 2;
        draft.Behavior.ReduceMotion = !saved.Behavior.ReduceMotion;
        var changes = SettingsDraft.Diff(saved, draft);
        Assert.Contains("Style.FontSize", changes);
        Assert.True(SettingsDraft.Restore(draft, saved, "Style.FontSize"));
        Assert.Equal(saved.Style.FontSize, draft.Style.FontSize);
        Assert.NotEqual(saved.Behavior.ReduceMotion, draft.Behavior.ReduceMotion);
    }

    [Fact]
    public void UndoRedoRestoresPackMembershipAndCopiesItsPaths()
    {
        var history = new SettingsDraftHistory(3);
        history.Reset("初始");
        history.Record("手动字号");
        var paths = new List<string> { "Style.FontSize", "Style.Background" };
        history.Record("切换外观包", paths);
        paths.Clear();
        Assert.Equal(2, history.AppearancePackPaths.Count);
        Assert.Equal("手动字号", history.Undo());
        Assert.Empty(history.AppearancePackPaths);
        Assert.Equal("切换外观包", history.Redo());
        history.Record("再次手改字号", new[] { "Style.Background" });
        Assert.Equal("切换外观包", history.Undo());
        Assert.Contains("Style.FontSize", history.AppearancePackPaths);
        history.Record("新分支");
        Assert.Empty(history.AppearancePackPaths);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void UndoRedoRetainsBaselineAndDropsAbandonedFuture()
    {
        var history = new SettingsDraftHistory(3);
        history.Reset("原始");
        history.Record("删除卡片");
        history.Record("批量更改");
        Assert.Equal("删除卡片", history.Undo());
        Assert.Equal("批量更改", history.Redo());
        Assert.Equal("删除卡片", history.Undo());
        history.Record("重新排序");
        Assert.False(history.CanRedo);
        Assert.Equal("删除卡片", history.Undo());
        Assert.Equal("原始", history.Undo());
        Assert.False(history.CanUndo);
    }
}
