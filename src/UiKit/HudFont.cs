using System;
using System.Windows.Media;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui.Controls;

/// <summary>
/// 字体解析：应用内只认一套“逻辑字体名”，由这里落到真正的 FontFamily。
///
/// 为什么需要它：默认界面字体 Noto Sans SC（SIL OFL 1.1）作为 Resource 编进程序集，
/// 不能像系统字体那样裸 <c>new FontFamily("Noto Sans SC")</c> 解析；
/// 必须带 pack URI 指向 assets/fonts 才会加载嵌入副本。自定义字体仍按系统字体解析，
/// 解析失败回退嵌入字体，避免又回到微软雅黑。
/// </summary>
public static class HudFont
{
    /// <summary>默认字体逻辑名：配置值、字体下拉第一项、pack URI 的字体族名都用它。</summary>
    public const string DefaultName = "Noto Sans SC";

    /// <summary>界面展示名（设置页字体下拉）。</summary>
    public const string DisplayName = "Noto Sans SC";

    /// <summary>回退字体逻辑名：默认字体资源整块加载失败时用它，再失败才掉系统微软雅黑。</summary>
    public const string FallbackName = "Microsoft YaHei UI";

    // 注意静态字段顺序：Embedded 失败时要复用 FallbackEmbedded，所以回退先初始化。
    static readonly FontFamily FallbackEmbedded = CreateFallback();
    static readonly FontFamily Embedded = CreatePrimary();

    /// <summary>嵌入的 Noto Sans SC（默认界面字体）。</summary>
    public static FontFamily Default => Embedded;

    /// <summary>
    /// 系统回退字体。默认字体资源缺失时用它，避免整窗退到 WPF 默认的宋体。
    /// </summary>
    public static FontFamily Fallback => FallbackEmbedded;

    /// <summary>
    /// 把设置里的字体名解析成 FontFamily：默认字体走嵌入副本，其它走系统字体；
    /// 空值 / 非法值回退嵌入字体。
    /// </summary>
    public static FontFamily Resolve(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Embedded;

        string trimmed = name.Trim();
        if (string.Equals(trimmed, DefaultName, StringComparison.OrdinalIgnoreCase)
            || IsLegacyDefault(trimmed))
        {
            return Embedded;
        }

        try { return new FontFamily(trimmed); }
        catch (Exception ex)
        {
            // 系统字体名不合法（含未转义逗号等）时不让异常冒到 UI 初始化；
            // 这里只是字符串解析失败，用户能在下拉里改回来，故按 Warn 记录一次。
            Log.Warn($"字体名 \"{trimmed}\" 无法解析，回退嵌入字体: {ex.Message}");
            return Embedded;
        }
    }

    /// <summary>
    /// 旧默认值：微软雅黑、思源黑体与已移除的 Maple Mono NF CN。
    /// 旧配置、旧主题文件里会残留这些名字。渲染层与 Settings.Normalize 同向迁到新默认，
    /// 否则同一份配置在设置页和卡片上会显示两种字体。
    /// </summary>
    static bool IsLegacyDefault(string trimmed)
        => string.Equals(trimmed, "Maple Mono NF CN", StringComparison.OrdinalIgnoreCase)
           || string.Equals(trimmed, "微软雅黑", StringComparison.OrdinalIgnoreCase)
           || string.Equals(trimmed, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)
           || string.Equals(trimmed, "思源黑体", StringComparison.OrdinalIgnoreCase)
           || string.Equals(trimmed, "Source Han Sans SC", StringComparison.OrdinalIgnoreCase);

    static FontFamily CreatePrimary()
    {
        try
        {
            // 与键帽 / Lucide 字体同样的 pack URI 形式；字体族名取 TTF name 表的 family。
            return LoadPack(DefaultName);
        }
        catch (Exception ex)
        {
            // 字体资源缺失是发布配置错误；这里不能抛到 UI 初始化里，回退系统字体并留日志。
            Log.Warn($"嵌入字体 {DefaultName} 加载失败，回退 {FallbackName}: {ex.Message}");
            return FallbackEmbedded;
        }
    }

    static FontFamily CreateFallback()
    {
        try
        {
            return new FontFamily(FallbackName);
        }
        catch (Exception ex)
        {
            Log.Warn($"系统回退字体 {FallbackName} 加载失败，再退 Segoe UI: {ex.Message}");
            return new FontFamily("Segoe UI");
        }
    }

    static FontFamily LoadPack(string family)
        => new(new Uri("pack://application:,,,/"), $"./assets/fonts/#{family}");
}
