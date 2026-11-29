using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using MirrorpondHUD.Ui;
using Xunit;

namespace MirrorpondHUD.Tests;

public sealed class SettingsResultsTests
{
    [Fact]
    public void FuzzyWordsHighlightExactlyTheCharactersThatMatched()
    {
        Assert.Equal(new[] { 0, 2, 3, 5, 6 }, SettingsSearch.MatchPositions("开机启动 字号", "启动 开启 字号").OrderBy(i => i));
        Assert.Empty(SettingsSearch.MatchPositions("字号", "颜色"));
        Assert.False(SettingsSearch.Matches("字号", "字号 颜色"));
        Assert.True(SettingsSearch.Matches("CLI 字号", "cli 字号"));
    }

    [Fact]
    public void ProjectedEditorsKeepBindingsAndRestoreTheirOriginalOrder() => RunSta(() =>
        {
            var original = new StackPanel { DataContext = new { Name = "未保存的内容" } };
            var first = new TextBox();
            first.SetBinding(TextBox.TextProperty, new Binding("Name") { Mode = BindingMode.OneWay });
            var middle = new TextBox { Text = "中间项" };
            var last = new TextBox { Text = "最后一项" };
            original.Children.Add(first);
            original.Children.Add(middle);
            original.Children.Add(last);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
            Assert.Equal("未保存的内容", first.Text);
            var results = new StackPanel();
            var projection = new SettingsResultProjection();
            projection.Move(last, results);
            projection.Move(first, results);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
            Assert.Equal("未保存的内容", first.Text);
            Assert.True(BindingOperations.IsDataBound(first, TextBox.TextProperty));
            last.Text = "搜索中编辑的内容";
            projection.Restore();
            Assert.Equal(new UIElement[] { first, middle, last }, original.Children.Cast<UIElement>());
            Assert.Empty(results.Children.Cast<UIElement>());
            Assert.Equal("搜索中编辑的内容", last.Text);
            Assert.Equal(DependencyProperty.UnsetValue, first.ReadLocalValue(FrameworkElement.DataContextProperty));
            projection.Restore();
            Assert.Equal(3, original.Children.Count);
        });

    [Fact]
    public void ProjectionKeepsParentVisibilityAndDisabledState() => RunSta(() =>
    {
        var container = new Grid();
        var original = new StackPanel();
        container.Children.Add(original);
        var input = new TextBox();
        original.Children.Add(input);
        var results = new StackPanel();
        var wrapper = new Border { Child = results };
        var projection = new SettingsResultProjection();
        Assert.True(SettingsResultProjection.IsAvailable(input));
        projection.Move(input, results);
        container.Visibility = Visibility.Collapsed;
        original.IsEnabled = false;
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
        Assert.Equal(Visibility.Collapsed, wrapper.Visibility);
        Assert.False(input.IsEnabled);
        container.Visibility = Visibility.Visible;
        original.IsEnabled = true;
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
        Assert.Equal(Visibility.Visible, wrapper.Visibility);
        Assert.True(input.IsEnabled);
        projection.Restore();
        Assert.Equal(DependencyProperty.UnsetValue, input.ReadLocalValue(UIElement.IsEnabledProperty));
        container.Visibility = Visibility.Collapsed;
        Assert.False(SettingsResultProjection.IsAvailable(input));
    });

    static void RunSta(Action action)
    {
        Exception failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure is not null) throw failure;
    }
}
