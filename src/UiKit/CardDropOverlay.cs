using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 拖入卡片时的覆盖层：高亮底色 + 描边 + 一句提示（“松开以添加 N 项” / “这里不收这种内容”）。
///
/// 拖放机制仍由宿主统一注册（<c>ICardDropTarget</c>）；卡片在实现 <c>ICardDropFeedback</c> 后，
/// 收到“进入 / 离开”回调时调用 <see cref="Show(int,bool)"/> / <see cref="Hide"/> 即可。
/// </summary>
public sealed class CardDropOverlay : Border
{
    readonly TextBlock _text;
    ThemeTokens _tokens;
    Color _foreground;
    Color _background = Color.FromRgb(0x0D, 0x11, 0x17);
    double _corner = 10;
    bool _accepted = true;

    public CardDropOverlay()
    {
        _text = new TextBlock
        {
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 10, 14, 10)
        };

        Child = _text;
        BorderThickness = new Thickness(1.5);
        CornerRadius = new CornerRadius(_corner);
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
        Panel.SetZIndex(this, 100);

        _tokens = ThemeResolver.Resolve(null);
        _foreground = CardPalette.FallbackForeground;
        UpdateColors();
    }

    public void Show(int count, bool accepted = true) => Show(accepted ? $"松开以添加 {Math.Max(0, count)} 项" : "这里不收这种内容", accepted);

    public void Show(string text, bool accepted = true)
    {
        _text.Text = text ?? "";
        _accepted = accepted;
        UpdateColors();
        Visibility = Visibility.Visible;
    }

    public void Hide() => Visibility = Visibility.Collapsed;

    public void ApplyStyle(StyleSettings style, double cornerRadius)
    {
        StyleSettings s = style ?? new StyleSettings();
        _tokens = ThemeResolver.Resolve(s);
        _foreground = CardPalette.TryColor(s.Foreground, CardPalette.FallbackForeground);
        _background = CardPalette.TryColor(s.Background, Color.FromRgb(0x0D, 0x11, 0x17));
        _corner = cornerRadius;

        _text.FontFamily = CardPalette.ResolveFont(s.FontFamily);
        _text.FontSize = Math.Max(11, s.FontSize);
        CornerRadius = new CornerRadius(CardPalette.Corner(cornerRadius, 6));
        UpdateColors();
    }

    void UpdateColors()
    {
        Color tint = _accepted ? _tokens.Accent : _tokens.Danger;

        // 覆盖层要盖住底下的空状态 / 列表文字，所以用“卡片底色混一点强调色”的不透明底，
        // 不能只铺一层半透明高亮（会透出底下的字，叠字很难看）。用户把卡片底色写成
        // #AARRGGBB 时也要强制不透明，否则这层高亮会透出底下的字。
        Color opaque = Color.FromArgb(255, _background.R, _background.G, _background.B);
        Background = CardPalette.Brush(CardPalette.Blend(opaque, tint, 0.22));
        BorderBrush = CardPalette.Brush(tint, 0.85);
        _text.Foreground = _accepted ? CardPalette.Brush(_foreground, 0.95) : CardPalette.Brush(_tokens.Danger);
    }
}
