using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 「配色方案」组里的一行颜色镜像：标签 + 输入框 + 色块 + 取色按钮。
///
/// 这里只是视图，不持有设置树、不写配置：文本变化统一交给 <see cref="SettingsWindow"/> 的颜色映射
/// （有原控件的颜色双向同步，原来没有 UI 的令牌由 ReadUi 直接从这里取值），
/// 所以这个类可以保持与配置结构解耦，不用为每种颜色各写一份。
/// </summary>
internal sealed class SettingsColorRow : Grid
{
    /// <summary>颜色输入框；调用方负责校验与把值转给真正的存储位置。</summary>
    public TextBox Box { get; }

    /// <summary>色块预览：合法颜色才显示，空 / 非法时透明（空语义由 ToolTip 说明）。</summary>
    public Border Swatch { get; }

    /// <summary>取色按钮；点击行为由调用方挂（复用设置窗已有的颜色选择器）。</summary>
    public Button Picker { get; }

    public SettingsColorRow(string label, string hint, double width = 248)
    {
        Width = width;
        Margin = new Thickness(0, 0, 12, 8);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });

        var caption = new TextBlock
        {
            Text = label ?? "",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = hint
        };
        caption.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        Children.Add(caption);

        Box = new TextBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = hint
        };
        Box.TextChanged += (s, e) => RefreshSwatch();
        SetColumn(Box, 1);
        Children.Add(Box);

        Swatch = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent
        };
        Swatch.SetResourceReference(Border.BorderBrushProperty, "BorderSoft");
        SetColumn(Swatch, 2);
        Children.Add(Swatch);

        Picker = new Button
        {
            Content = "…",
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(2, 0, 0, 0),
            ToolTip = "选择颜色",
            VerticalAlignment = VerticalAlignment.Center
        };
        SetColumn(Picker, 3);
        Children.Add(Picker);
    }

    /// <summary>只改文本、不触发调用方的同步（用于从原控件 / 设置树回填）。</summary>
    public void SetTextQuietly(string text)
    {
        text ??= "";
        if (string.Equals(Box.Text, text, StringComparison.Ordinal)) return;
        Box.Text = text;
    }

    /// <summary>按当前文本刷新色块。空串与非法值都显示为透明，语义差异放在 ToolTip 里。</summary>
    public void RefreshSwatch()
    {
        string text = (Box.Text ?? "").Trim();
        if (text.Length == 0)
        {
            Swatch.Background = Brushes.Transparent;
            Swatch.ToolTip = "空 = 派生 / 跟随（见左侧提示）";
            return;
        }

        if (!Settings.IsColorToken(text))
        {
            Swatch.Background = Brushes.Transparent;
            Swatch.ToolTip = "颜色写法不合法：支持 #RRGGBB / #AARRGGBB";
            return;
        }

        Color color = OverlaySurface.ParseColor(text);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Swatch.Background = brush;
        Swatch.ToolTip = text;
    }
}
