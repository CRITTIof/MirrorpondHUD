using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows.Controls;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class LyricsFreshnessTests
{
    [Fact]
    public void HidingInFlightRetryKeepsLyricsAndRestoresCompletedStatus() => ParticleContainmentTests.RunSta(() =>
    {
        var assembly = Assembly.LoadFrom(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "bin", "Release", "plugins", "cards", "builtin.lyrics", "MirrorpondHUD.Cards.Lyrics.dll")));
        Type viewType = assembly.GetType("MirrorpondHUD.Cards.LyricsView", true);
        object view = Activator.CreateInstance(viewType, new Settings(), new CardSettings { Kind = "lyrics" });
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var state = (CardSourceState)viewType.GetField("_sourceState", fields).GetValue(view);
        var lines = (IList)viewType.GetField("_lines", fields).GetValue(view);
        Type lineType = lines.GetType().GetGenericArguments()[0];
        lines.Add(Activator.CreateInstance(lineType));
        var time = DateTime.UtcNow;
        state.Succeed(time);
        state.Begin();
        int generation = (int)viewType.GetField("_lyricsGeneration", fields).GetValue(view);

        viewType.GetMethod("SetActive").Invoke(view, new object[] { false });

        Assert.Single(lines);
        Assert.Equal(time, state.UpdatedUtc);
        var status = (TextBlock)viewType.GetField("_status", fields).GetValue(view);
        Assert.Contains("有效", status.Text);
        Assert.DoesNotContain("加载中", status.Text);
        Assert.True((bool)viewType.GetMethod("Stale", fields).Invoke(view, new object[] { generation }));
    });
}
