using System;
using System.Diagnostics;
using System.Windows;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「外观」页的宿主侧收口（阶段 2 M4e）。
///
/// 分区模块（<c>src/Ui/Settings/Sections/</c>）迁走了全部外观控件与交互：主题 / 配色方案 /
/// 卡片 / 文字 / CLI / 背景 / 装饰 / 等高线 / 动效 / 终末地视觉 / 高级。
/// 本文件只剩三类**必须由宿主做**的事：
/// · 文件对话框：背景图片、主题导入 / 导出都需要 owner 窗口与统一异常处理，模块只拿路径；
/// · 设置页资源的应用与防抖：外观三元组（外观包 / 明暗 / 预览底色）由
///   <see cref="ApplySettingsAppearance"/> 重写 <c>Application.Resources</c>，
///   预览底色输入要按 250ms 防抖只重写一个资源键（P1-03）；
/// · 外观落树后的宿主刷新：边框裁切、卡片编辑器配色、派生色板与已创建分区（
///   <see cref="ApplyAppearanceDelta"/>）。
///
/// 主题预览的离屏渲染与缓存已经整体迁进 <c>appearance.theme</c>；窗口只在
/// 「装载完成 / UiChanged / 隐藏释放」三个时机通过页宿主转发（<see cref="RequestThemePreview"/> 等）。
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

    // ==================== 主题文件对话框 ====================

    /// <summary>
    /// 主题分区「导入主题…」的对话框（阶段 2 M4e）：返回选中的绝对路径；取消 / 失败返回 null。
    /// 失败时写状态行，否则模块会把 null 当成取消、用户以为点了没反应。
    /// </summary>
    string PickThemeImportFile()
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "导入主题",
                Filter = "主题文件 (*.mptheme;*.json)|*.mptheme;*.json|所有文件 (*.*)|*.*",
                CheckFileExists = true,
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }
        catch (Exception ex)
        {
            Log.Warn($"打开主题导入对话框失败: {ex.Message}");
            if (StatusText is not null) StatusText.Text = "导入主题失败，详情见日志";
            return null;
        }
    }

    /// <summary>主题分区「导出当前外观…」的保存对话框：返回目标绝对路径；取消 / 失败返回 null。</summary>
    string PickThemeExportFile(string suggestedName)
    {
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "导出当前外观",
                Filter = "主题文件 (*.mptheme)|*.mptheme",
                DefaultExt = ".mptheme",
                FileName = string.IsNullOrWhiteSpace(suggestedName) ? "mirrorpond" : suggestedName,
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }
        catch (Exception ex)
        {
            Log.Warn($"打开主题导出对话框失败: {ex.Message}");
            if (StatusText is not null) StatusText.Text = "导出主题失败，详情见日志";
            return null;
        }
    }

    // ==================== 色板 ====================

    /// <summary>上一次刷镜像行派生色的颜色签名；没变就直接返回（拖动滑块时每个 tick 都会走到这里）。</summary>
    string _swatchSignature;

    /// <summary>
    /// 外观字段改动后的派生色刷新：成功 / 警告 / 进度条三行留空时要显示按当前树算出的派生色。
    /// 迁移前这里逐行找镜像控件并设置 <c>EmptyPreviewBrush</c>；M4e 起行归配色方案分区，
    /// 由它的 <c>RefreshAppearance</c> 自己算，窗口只负责在颜色签名变化时转发一次。
    /// </summary>
    void UpdateSwatches()
    {
        if (_working?.Style is null) return;

        // 状态色允许留空表示“沿用派生值”，签名里带上 Accent：空状态色是按它派生的。
        StyleSettings current = _working.Style;
        string signature = string.Join('|',
            current.Foreground ?? "",
            current.Background ?? "",
            current.Success ?? "",
            current.Warning ?? "",
            current.Progress ?? "",
            current.Accent ?? new StyleSettings().Accent);

        // P1-02：颜色字段一个都没变就什么都不做。UiChanged 每 tick 都调这里（拖字号 /
        // 圆角 / 模糊都算），但派生色与这些字段无关。
        if (string.Equals(signature, _swatchSignature, StringComparison.Ordinal)) return;
        _swatchSignature = signature;

        // 原位行（appearance.decoration / .background / .text）与镜像行（appearance.palette）
        // 都在各自的 RefreshAppearance 里按当前树重算，窗口不再逐控件同步。
        _appearancePage?.RefreshAppearance(current);
    }

    // ==================== 预览底色 ====================

    /// <summary>预览底色输入的防抖计时器（P1-03：每敲一个字符都重写全局资源会逐字符整窗重排）。</summary>
    System.Windows.Threading.DispatcherTimer _previewBgTimer;

    /// <summary>
    /// 预览底色变化的宿主侧（P1-03）：模块已把值写进 <c>Behavior.SettingsPreviewBg</c>，
    /// 这里只记下当前值、标脏，再按 250ms 防抖重写 <c>PreviewBg</c> 一个资源键。
    ///
    /// 为什么不能立即写资源：每敲一个合法字符就重写全局资源会让设置窗上百处
    /// DynamicResource 全部失效、逐字符整窗重排，输入框光标都会跳。
    /// </summary>
    void ApplyPreviewBackground(string value)
    {
        if (_working?.Behavior is null) return;

        string text = (value ?? "").Trim();
        if (!Settings.IsHexColor(text)) return;
        if (string.Equals(_previewBg, text, StringComparison.OrdinalIgnoreCase)) return;

        _previewBg = text;
        MarkDirty();
        RequestPreviewBgApply();
    }

    /// <summary>
    /// 预览底色输入的防抖：停手 250ms 才真正写资源。
    /// 只影响设置页资源（PreviewBg 一个键），不碰设置树里的值，也不改脏标记。
    /// </summary>
    void RequestPreviewBgApply()
    {
        if (_previewBgTimer is null)
        {
            _previewBgTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _previewBgTimer.Tick += (sender, e) =>
            {
                _previewBgTimer.Stop();
                ApplySettingsAppearance();
            };
        }

        _previewBgTimer.Stop();
        _previewBgTimer.Start();
    }

    // ==================== 外观落树后的宿主收口 ====================

    /// <summary>
    /// 设置页外观包切换：只换设置窗资源（palette / 字体 / 导航几何），不重读明暗与预览底色。
    /// 迁移前 <c>SettingsAppearanceSelectionChanged</c> 先写 <c>_settingsAppearancePack</c> 再
    /// <c>ApplySettingsAppearance()</c>；现在模块写树，这里按树取包。
    /// </summary>
    void ReapplySettingsAppearance()
    {
        if (_working is null) return;
        _settingsAppearancePack = SettingsAppearanceCatalog.Find(_working.Behavior?.SettingsAppearanceId);
        ApplySettingsAppearance();
    }

    /// <summary>
    /// 主题 / 内置外观包 / 导入 / 还原默认之后，模块已经写完整棵外观子树；
    /// 这里按迁移前 <c>ApplyAppearanceDelta</c> 的顺序做宿主侧刷新：
    /// 设置页资源 → 已创建分区 → 派生色板 → 边框裁切 → 卡片编辑器配色。
    ///
    /// 注意不再逐控件回填（<c>PushAppearanceControls</c> 已删除）：模块的
    /// <c>Reload</c> 会自己按新树重读，窗口不再认识任何外观控件。
    /// </summary>
    void ApplyAppearanceDelta()
    {
        if (_working?.Style is null) return;
        RestoreResultControls();
        QueueResultRefresh();

        long started = Stopwatch.GetTimestamp();
        // 设置页资源（明暗 / 外观包 / 预览底色）：内部按三元组去重，没有变化就什么都不写。
        UpdateSettingsTheme(_working);

        _suppress = true;
        try
        {
            // 明暗 / 外观令牌先同步给页宿主（模块里的取色器在 Reload 时要套新皮肤）。
            SyncSectionAppearance();
            // 整棵 Style 被替换：外观页全部已创建分区按新树重读（未创建分区等首次展开自然读）。
            _appearancePage?.Reload(_working);
            _motionPage?.Reload(_working);
            // 内容页零分区：转发外观刷新只是为了遍历口径一致（卡片编辑器配色由宿主另走）。
            _contentPage?.RefreshAppearance(_working.Style);
            // 行为 / 数据源 / 热键只做外观级轻量刷新，不重跑设备枚举、不覆盖未提交输入。
            _behaviorPage?.RefreshAppearance(_working.Style);
            _dataPage?.RefreshAppearance(_working.Style);
            _hotkeysPage?.RefreshAppearance(_working.Style);
        }
        finally
        {
            _suppress = false;
        }

        UpdateSwatches();
        // 圆角令牌可能变了：边框裁切与卡片编辑器标题圆角同源，一起重算（几何已复用，不重建）。
        UpdateFrameClip();
        foreach (CardEditor editor in _editors) editor.RefreshHeaderCorner();
        // 编辑器配色按「设置页外观」派生，签名没变时这里直接返回，不会重建卡片列表。
        RefreshEditorThemes();

        long elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000 / Stopwatch.Frequency;
        Log.Info($"外观增量应用完成：{elapsedMs} ms（未重载设备 / 卡片列表 / 热键面板）");
    }

    // ==================== 主题分区转发 ====================

    /// <summary>防抖重绘主题缩略图（模块事件 / 字体表回填后调用；只重绘，不标脏）。</summary>
    void RequestThemePreview() => _appearancePage?.RequestThemePreview();

    /// <summary>立即重绘主题缩略图（装载完成 / 换主题后保证第一帧就位）。</summary>
    void RenderThemePreview() => _appearancePage?.RenderThemePreview();

    /// <summary>隐藏窗口时释放主题预览缓存（位图 + 离屏 surface）。</summary>
    void ReleaseThemePreviewCache() => _appearancePage?.ReleaseThemePreviewCache();
}
