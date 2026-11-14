using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 2.17 数据展示控件的轻量回归：布局 / 排序 / 选择 / 自绘安全。
/// 由宿主 --selftest 调用；返回 null 表示通过，否则是中文失败说明。
/// </summary>
public static class CardDataSelfTest
{
    public static string Run()
    {
        var style = new StyleSettings
        {
            FontSize = 13,
            Foreground = "#FFE6EDF3",
            Accent = "#FF2F6FEB",
            Danger = "#FFD14343"
        };

        var table = new CardTable { Width = 340, Height = 190 };
        table.AddColumn("名称", null, null, new GridLength(1, GridUnitType.Star));
        table.AddColumn("大小", null, null, new GridLength(72));
        table.AddRow("b.txt", "2 KB");
        table.AddRow("a.txt", "1 KB");
        table.ApplyStyle(style, 8);
        Render(table, 340, 190);

        if (table.Count != 2) return "CardTable 行数不是 2";
        table.SortBy(0, false);
        if (table.SortColumnIndex != 0 || table.SortDescending) return "CardTable 排序状态没记录";
        var first = table.GetItem(0) as CardTableItem;
        if (first is null || first.Cell(0) != "a.txt") return "CardTable 升序排序结果不对";

        table.SortBy(0, true);
        first = table.GetItem(0) as CardTableItem;
        if (first is null || first.Cell(0) != "b.txt") return "CardTable 降序排序结果不对";

        table.SelectedIndex = 0;
        if (table.SelectedItem is null) return "CardTable 选中项为空";
        table.ClearRows();
        if (!table.IsEmpty || table.Count != 0) return "CardTable 清空后不空";

        var empty = new CardTable { Width = 220, Height = 100, EmptyText = "没有记录" };
        empty.AddColumn("列");
        empty.ApplyStyle(style, 8);
        Render(empty, 220, 100);
        if (!empty.IsEmpty) return "CardTable 空表状态错误";

        var badge = new CardBadge("运行中", CardBadgeTone.Success);
        badge.ApplyStyle(style, 8);
        Render(badge, 80, 24);
        if (badge.Text != "运行中") return "CardBadge 文本丢失";

        var tag = new CardTag("高优先级", CardBadgeTone.Warning) { Removable = true };
        tag.ApplyStyle(style, 10);
        Render(tag, 100, 26);
        if (tag.Text != "高优先级") return "CardTag 文本丢失";

        var tile = new CardMetricTile("CPU", "42") { Unit = "%", Delta = "+3.2", Caption = "较上次", Icon = "◈" };
        tile.Trend = CardMetricTrend.Up;
        tile.ApplyStyle(style, 10);
        Render(tile, 150, 90);
        if (tile.Value != "42" || tile.Unit != "%") return "CardMetricTile 数值 / 单位丢失";

        var gauge = new CardGauge { Value = 62, Label = "CPU", Unit = "%", Width = 140, Height = 96 };
        gauge.ApplyStyle(style, 10);
        Render(gauge, 140, 96);
        if (gauge.ActualWidth <= 0 || gauge.ActualHeight <= 0) return "CardGauge 布局失败";

        // W5-10：SetBusy(true) 必须真的进入忙碌态并画出转圈首帧。
        // 旧实现先把 _busy 置真，StartSpin 首行 `if (_busy) return;` 立刻退出，
        // 接着 UpdateVisual 落到 default 分支把图标画成「●」—— 忙态是一个静止的灰点。
        var busyStatus = new CardStatus();
        busyStatus.ApplyStyle(style, 8);
        busyStatus.SetBusy(true);
        if (!busyStatus.IsBusy) return "CardStatus.SetBusy(true) 没有进入忙碌态";
        if (busyStatus.Kind != CardStatusKind.Busy)
            return $"CardStatus.SetBusy(true) 后 Kind 不是 Busy：{busyStatus.Kind}";
        if (busyStatus.Text != "处理中…") return $"CardStatus.SetBusy(true) 没补默认文字：{busyStatus.Text}";
        if (busyStatus.IconGlyphForTest == "●" || busyStatus.IconGlyphForTest.Length == 0)
            return $"CardStatus.SetBusy(true) 没有画出转圈首帧：{busyStatus.IconGlyphForTest}";

        // W5-10 回归：SetBusy(false) 的行为必须不变（停止 + 回常态 + 图标回到「●」）。
        busyStatus.SetBusy(false);
        if (busyStatus.IsBusy) return "CardStatus.SetBusy(false) 没有退出忙碌态";
        if (busyStatus.Kind != CardStatusKind.Normal)
            return $"CardStatus.SetBusy(false) 后 Kind 不是 Normal：{busyStatus.Kind}";
        if (busyStatus.IconGlyphForTest != "●")
            return $"CardStatus.SetBusy(false) 后图标不是常态点：{busyStatus.IconGlyphForTest}";

        var ring = new CardProgressRing { Value = 76, Label = "完成", Width = 100, Height = 100 };
        ring.ApplyStyle(style, 10);
        Render(ring, 100, 100);
        if (ring.ActualWidth <= 0 || ring.ActualHeight <= 0) return "CardProgressRing 布局失败";

        // K-34：仪表盘的格式串非法时必须回退默认格式，OnRender 不能抛 FormatException。
        gauge.ValueFormat = "X2";
        Render(gauge, 140, 96);

        // K-35：混合类型的列（整数 + 文本）不能再抛 ArgumentException。
        var mixed = new CardTable { Width = 320, Height = 180 };
        mixed.AddColumn("值");
        mixed.AddRow((object)10);
        mixed.AddRow("b");
        mixed.AddRow((object)2);
        mixed.AddRow("a");
        mixed.ApplyStyle(style, 8);
        Render(mixed, 320, 180);
        mixed.SortBy(0, false);
        if (mixed.Count != 4) return "CardTable 混合类型排序后行数不为 4";
        if (mixed.GetItem(0) is not CardTableItem mixedFirst || mixedFirst.Cell(0) != "10")
            return "CardTable 混合类型排序没有按字符串兜底";

        // K-35：主键相同的行必须保持加入顺序（稳定排序），降序也不能翻转次级键。
        var stable = new CardTable { Width = 260, Height = 140 };
        stable.AddColumn("组");
        stable.AddColumn("序");
        stable.AddRow("b", "1");
        stable.AddRow("b", "2");
        stable.AddRow("a", "3");
        stable.ApplyStyle(style, 8);
        Render(stable, 260, 140);
        stable.SortBy(0, false);
        if (stable.GetItem(0) is not CardTableItem stableFirst || stableFirst.Cell(1) != "3")
            return "CardTable 稳定排序的首行不对";
        if (stable.GetItem(1) is not CardTableItem stableSecond || stableSecond.Cell(1) != "1")
            return "CardTable 稳定排序没有保持同键行的原有先后";
        if (stable.GetItem(2) is not CardTableItem stableThird || stableThird.Cell(1) != "2")
            return "CardTable 稳定排序没有保持同键行的原有先后";

        // P1：紧凑圆环 34 DIP 的几何。小数尺寸下 28 段会糊成一圈，这里断言自适应结果。
        var compactGeometry = CardProgressRing.MeasureForTest(34, 3);
        if (compactGeometry.Thickness < 2.9 || compactGeometry.Thickness > 3.1)
            return $"34 DIP 圆环线宽异常：{compactGeometry.Thickness:0.##}";
        if (compactGeometry.Segments < 12 || compactGeometry.Segments >= 28)
            return $"34 DIP 分段数不合理：{compactGeometry.Segments}";
        if (compactGeometry.GapPx < 1.4)
            return $"34 DIP 分段间隙过小：{compactGeometry.GapPx:0.##}px";
        if (compactGeometry.DashPx < 2.0)
            return $"34 DIP 分段段长过小：{compactGeometry.DashPx:0.##}px";
        if (compactGeometry.OuterEdge > 16.0)
            return $"34 DIP 圆环外缘贴边：{compactGeometry.OuterEdge:0.##}";

        string squareEdge = CheckCompactRing(style, CardMeterShape.Square);
        if (squareEdge is not null) return squareEdge;

        string segmentedEdge = CheckCompactRing(style, CardMeterShape.Segmented);
        if (segmentedEdge is not null) return segmentedEdge;

        // 单行布局：34 DIP 环 + 数值 + 标签不能被撑宽，也不能把环压小。
        var compact = new CardInlineRing("理智")
        {
            Value = 181,
            Maximum = 199,
            FractionMode = true,
            Shape = CardMeterShape.Segmented
        };
        compact.ApplyStyle(style, 10);
        compact.Measure(new Size(double.PositiveInfinity, 34));
        if (compact.DesiredSize.Width > 160)
            return $"紧凑圆环单行过宽：{compact.DesiredSize.Width:0.#}";
        compact.Arrange(new Rect(0, 0, 150, 34));
        compact.UpdateLayout();
        if (compact.ValueText != "181/199")
            return $"紧凑圆环分数文本不对：{compact.ValueText}";
        if (Math.Abs(compact.InnerRing.ActualWidth - 34) > 0.5)
            return $"紧凑圆环直径不是 34：{compact.InnerRing.ActualWidth:0.#}";

        // P1b：长分数“12.6/31.9 GB”不能被数值列上限截断；窄行时左侧标签星列先让位。
        var longValue = new CardInlineRing("内存占用率")
        {
            FractionMode = true,
            Value = 12.6,
            Maximum = 31.9,
            ValueText = "12.6/31.9 GB",
            Shape = CardMeterShape.Round
        };
        longValue.ApplyStyle(style, 10);

        TextBlock valueBlock = longValue.ValueElement;
        double valueCap = valueBlock.MaxWidth;
        if (valueCap < 150 || valueCap > 180)
            return $"紧凑圆环数值列上限不在 150–180：{valueCap:0.#}";

        double savedCap = valueBlock.MaxWidth;
        valueBlock.MaxWidth = double.PositiveInfinity;
        valueBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double valueNeeded = valueBlock.DesiredSize.Width;
        valueBlock.MaxWidth = savedCap;
        if (valueNeeded > savedCap - 0.5)
            return $"紧凑圆环长分数会被截断：需要 {valueNeeded:0.#}，上限 {savedCap:0.#}";

        longValue.Measure(new Size(300, 34));
        longValue.Arrange(new Rect(0, 0, 300, 34));
        longValue.UpdateLayout();
        double valueSlot = valueBlock.ActualWidth + valueBlock.Margin.Left + valueBlock.Margin.Right;
        if (valueSlot + 0.5 < valueNeeded)
            return $"紧凑圆环长分数实际宽度不足：{valueSlot:0.#} < {valueNeeded:0.#}";
        if (longValue.DesiredSize.Width > 260)
            return $"紧凑圆环长分数把行撑宽：{longValue.DesiredSize.Width:0.#}";

        TextBlock labelBlock = longValue.LabelElement;
        double labelFull = labelBlock.ActualWidth;
        longValue.Measure(new Size(200, 34));
        longValue.Arrange(new Rect(0, 0, 200, 34));
        longValue.UpdateLayout();
        if (labelBlock.ActualWidth >= labelFull - 0.5)
            return "紧凑圆环窄行时标签没有先让位";
        valueSlot = valueBlock.ActualWidth + valueBlock.Margin.Left + valueBlock.Margin.Right;
        if (valueSlot + 0.5 < valueNeeded)
            return $"紧凑圆环窄行时长分数被截断：{valueSlot:0.#} < {valueNeeded:0.#}";
        if (Math.Abs(longValue.InnerRing.ActualWidth - 34) > 0.6)
            return $"紧凑圆环窄行时环被压缩：{longValue.InnerRing.ActualWidth:0.#}";

        return null;
    }

    /// <summary>34 DIP 环的像素级检查：1px 边缘必须透明（不裁切）、中心必须留空、环带要有颜色。</summary>
    static string CheckCompactRing(StyleSettings style, CardMeterShape shape)
    {
        var ring = new CardProgressRing
        {
            Width = 34,
            Height = 34,
            ShowValue = false,
            RingThickness = 3,
            Shape = shape,
            Value = 75,
            Maximum = 100
        };
        ring.ApplyStyle(style, 8);
        ring.Measure(new Size(34, 34));
        ring.Arrange(new Rect(0, 0, 34, 34));
        ring.UpdateLayout();
        if (Math.Abs(ring.ActualWidth - 34) > 0.6 || Math.Abs(ring.ActualHeight - 34) > 0.6)
            return $"{shape} 紧凑环实际尺寸不是 34：{ring.ActualWidth:0.#}×{ring.ActualHeight:0.#}";

        var bitmap = new RenderTargetBitmap(34, 34, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(ring);
        var pixels = new byte[34 * 34 * 4];
        bitmap.CopyPixels(pixels, 34 * 4, 0);

        for (int i = 0; i < 34; i++)
        {
            if (Alpha(pixels, i, 0) != 0 || Alpha(pixels, i, 33) != 0 ||
                Alpha(pixels, 0, i) != 0 || Alpha(pixels, 33, i) != 0)
                return $"{shape} 34 DIP 圆环被裁切（边缘有像素）";
        }

        if (Alpha(pixels, 17, 17) != 0)
            return $"{shape} 34 DIP 圆环中心没有留空";
        if (Alpha(pixels, 17, 4) == 0 && Alpha(pixels, 17, 5) == 0)
            return $"{shape} 34 DIP 圆环环带没有画出来";

        if (shape != CardMeterShape.Segmented) return null;

        // 段可辨认：沿半径 12.5 采样一圈，统计透明间隙数量（应接近段数）。
        int gaps = 0;
        bool inGap = false;
        for (int degree = 0; degree < 360; degree++)
        {
            double radians = degree * Math.PI / 180.0;
            int x = (int)Math.Round(17 + 12.5 * Math.Cos(radians));
            int y = (int)Math.Round(17 + 12.5 * Math.Sin(radians));
            bool gap = Alpha(pixels, x, y) < 32;
            if (gap && !inGap) gaps++;
            inGap = gap;
        }

        if (gaps < 12)
            return $"34 DIP 分段环间隙不可辨：只有 {gaps} 个";
        return null;
    }

    static byte Alpha(byte[] pixels, int x, int y) => pixels[(y * 34 + x) * 4 + 3];

    static void Render(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(Math.Max(1, width)),
            (int)Math.Ceiling(Math.Max(1, height)),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
    }
}
