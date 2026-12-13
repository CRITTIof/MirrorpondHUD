using System;

namespace MirrorpondHUD.Core;

/// <summary>
/// 进度条 / 圆环几何形态的唯一词表（A3-01）。
///
/// 以前 UiKit、数据卡、账号卡各自解析一份，未知值分别落 Auto / Round / Segmented：
/// 同一份 settings.json 在三处会得到三种观感，设置页还各自维护了两份中文标签。
/// 现在只有这一份：
///  · 落盘只写四个英文规范值，<see cref="Auto"/> 表示「未设置 / 跟随全局」；
///  · 中文标签（直角 / 圆角 / 分段）只服务于设置页下拉；
///  · 未知值不再静默兜底成 Auto：调用方声明自己的默认值，这里记一条 Warn 说明回落去向。
/// </summary>
public static class CardShapes
{
    /// <summary>未设置：进度条跟随全局令牌 / 旧分段开关，圆环沿用旧线帽。</summary>
    public const string Auto = "Auto";

    /// <summary>实心直角（方角端头 / 方角环）。</summary>
    public const string Square = "Square";

    /// <summary>实心圆角（半圆端头 / 圆角环，旧观感）。</summary>
    public const string Round = "Round";

    /// <summary>分段直角块 / 分段圆环（28 段，段间留缝）。</summary>
    public const string Segmented = "Segmented";

    /// <summary>设置页下拉的值顺序（Auto 不进去：它是「没设置」，不是一种可选几何）。</summary>
    public static readonly string[] DisplayValues = { Square, Round, Segmented };

    /// <summary>与 <see cref="DisplayValues"/> 一一对应的中文标签。</summary>
    public static readonly string[] Labels = { "直角", "圆角", "分段" };

    /// <summary>解析规范值与常见别名（含设置页中文）；空串不在这里处理，由调用方决定默认值。</summary>
    public static bool TryNormalize(string value, out string normalized)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "auto":
                normalized = Auto;
                return true;
            case "square":
            case "直角":
                normalized = Square;
                return true;
            case "round":
            case "圆角":
                normalized = Round;
                return true;
            case "segmented":
            case "segment":
            case "分段":
                normalized = Segmented;
                return true;
            default:
                normalized = null;
                return false;
        }
    }

    /// <summary>
    /// 归一化；空串与未知值都回落到 <paramref name="fallback"/>，未知值额外记 Warn。
    /// <paramref name="fallback"/> 必须是调用方已声明的默认值（数据卡 Round、账号卡 Segmented、
    /// 控件 Round），不能是 Auto —— 否则「没设置」和「写错了」会永远混在一起。
    /// </summary>
    public static string Normalize(string value, string fallback, string context)
    {
        if (TryNormalize(value, out string normalized)) return normalized;

        string text = (value ?? "").Trim();
        if (text.Length == 0) return fallback;
        Log.Warn($"{context}：未知形态「{text}」，按 {fallback} 处理");
        return fallback;
    }

    /// <summary>卡片层的显式形态：Auto 只属于全局令牌，卡片落盘值必须是三选一。</summary>
    public static string NormalizeExplicit(string value, string fallback, string context)
    {
        string normalized = Normalize(value, fallback, context);
        return string.Equals(normalized, Auto, StringComparison.Ordinal) ? fallback : normalized;
    }

    /// <summary>设置页反查中文标签；未知值按「圆角」显示（与默认值一致），不在这里记日志。</summary>
    public static string LabelOf(string value)
    {
        string normalized = TryNormalize(value, out string canonical) ? canonical : Round;
        switch (normalized)
        {
            case Square:
                return "直角";
            case Segmented:
                return "分段";
            default:
                return "圆角";
        }
    }
}
