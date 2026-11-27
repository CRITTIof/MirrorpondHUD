using System;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「外观」页的宿主杂项。
///
/// 文字（字体列表 / 筛选 / 字体族 / 字号 / 对齐 / 描边…）与 CLI 面板尺寸已迁到
/// <c>src/Ui/Settings/Sections/</c>（阶段 2 M4d），窗口不再持有这些控件与字段；
/// 本文件只剩两件**必须由窗口做**的事：
/// · <see cref="PickImageFile"/>：背景图片对话框需要 owner 窗口与统一异常处理，模块只拿路径；
/// · <see cref="UpdateSwatches"/>：把从设置树派生的空状态色交给「配色方案」镜像行画，
///   并在颜色签名变化时转发一次分区的取色器皮肤刷新。
///
/// 主题列表、导入导出、主题预览与预览底色在 <c>SettingsWindow.Theme.cs</c>。
/// </summary>
public partial class SettingsWindow
{
    // ==================== 背景图片 ====================

    /// <summary>
    /// 背景分区的「选择…」回调（阶段 2 M4c）：对话框仍归窗口（需要 owner、统一异常处理），
    /// 模块只拿选中的路径，不直接创建 <see cref="Microsoft.Win32.OpenFileDialog"/>。
    /// 返回 null = 用户取消或对话框失败；失败原因已记日志，状态行由模块在成功时更新。
    /// </summary>
    string PickImageFile(string current)
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择背景图片",
                Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff|所有文件|*.*",
                CheckFileExists = true
            };

            string path = (current ?? "").Trim();
            if (path.Length > 0)
            {
                try
                {
                    dialog.InitialDirectory = System.IO.Path.GetDirectoryName(path);
                }
                catch (Exception ex)
                {
                    // 当前路径是相对路径 / 非法字符时选不出初始目录：对话框仍会打开，
                    // 只是从默认位置开始，不影响用户选择。
                    Log.Debug($"设置背景图片对话框初始目录失败: {ex.Message}");
                }
            }

            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }
        catch (Exception ex)
        {
            // 对话框失败不能静默退回 null：模块会把 null 当成「用户取消」，用户会以为点了没反应。
            // 失败原因进日志，同时写状态行（StatusText 已由 XAML 初始化；PickImageFile 只会在窗口打开后调用）。
            Log.Warn($"选择背景图片失败: {ex.Message}");
            if (StatusText is not null) StatusText.Text = "选择背景图片失败，详情见日志";
            return null;
        }
    }

    // ==================== 色板 ====================

    /// <summary>上一次刷镜像行派生色的颜色签名；没变就直接返回（拖动滑块时每个 tick 都会走到这里）。</summary>
    string _swatchSignature;

    void UpdateSwatches()
    {
        if (ColorsPanel is null || _working?.Style is null) return;

        // 状态色允许留空表示“沿用派生值”，所以预览必须走 ThemeResolver，
        // 不能直接 ParseColor(空串)（那会显示成白色，和卡片上的实际颜色不符）。
        // 文字颜色 / 描边颜色已随 appearance.text 迁进分区且即时写回设置树，这里直接读工作副本
        // （阶段 2 M4d：不再读已删除的 FgBox / OutlineColorBox，也不再需要隐藏色板）。
        StyleSettings current = _working.Style;
        string foreground = current.Foreground ?? "";
        string background = current.Background ?? "";
        string success = current.Success ?? "";
        string warning = current.Warning ?? "";
        string progress = current.Progress ?? "";
        string accent = current.Accent ?? new StyleSettings().Accent;

        // P1-02：颜色字段一个都没变就什么都不做。UiChanged 每 tick 都调这里（拖字号 /
        // 圆角 / 模糊都算），但派生色与这些字段无关。签名里带上 Accent：空状态色是按它派生的。
        string signature = string.Join('|', foreground, background, success, warning, progress, accent);
        if (string.Equals(signature, _swatchSignature, StringComparison.Ordinal)) return;
        _swatchSignature = signature;

        var preview = new StyleSettings
        {
            Foreground = foreground,
            Accent = accent,
            Success = success,
            Warning = warning,
            Progress = progress
        };
        ThemeTokens tokens = ThemeResolver.Resolve(preview);

        // Task 6 评审 I-2：「空 = 派生」的三行状态色必须把派生色交给颜色行自己画，
        // 否则用户留空后看到的是「没有颜色」。原位行（appearance.decoration）与镜像行
        // 是同一份设置的两种视图，两边都给派生色：镜像行在这里刷，分区控件由页宿主
        // RefreshAppearance 转发（模块按当前树计算）。
        SetEmptyPreview("成功色", tokens.Success);
        SetEmptyPreview("警告色", tokens.Warning);
        SetEmptyPreview("进度条颜色", tokens.Progress);
        _appearancePage?.RefreshAppearance(_working?.Style);
    }

    /// <summary>
    /// 「配色方案」镜像行按标题找：标题与设置树令牌一一对应（见 BuildColorMirrors），
    /// 行引用只在那一处创建，这里不再维护第二份映射。
    /// </summary>
    void SetEmptyPreview(string label, System.Windows.Media.Color color)
    {
        foreach (ColorField field in _colorFields)
        {
            if (!string.Equals(field.Row.Label, label, StringComparison.Ordinal)) continue;
            field.Row.EmptyPreviewBrush = CardPalette.Brush(color);
            return;
        }
    }
}
