using System;
using System.Windows.Threading;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗的实时预览（2.51.1）——方案 B 的窗口侧。
///
/// 用户改外观 / 卡片内容 / 顺序时，本窗口不落盘，只把当前草稿延迟 180ms 交给
/// <see cref="OverlayController.ApplyPreview"/> 应用到运行中的叠层；关闭时选择“放弃”
/// 或点底栏「恢复」，再由窗口读取当前持久树并重新推回叠层。
///
/// 为什么防抖而不是每次事件立即应用：颜色 / 数字控件会连续触发，重排卡片一次要做
/// Normalize + SyncCards + 整叠重绘；180ms 让拖动滑块期间只跑最后一帧，体感仍接近实时。
///
/// 错误处理：预览失败只写日志 + 状态行，绝不弹窗、不阻断开 / 保存；下一次编辑会再次尝试。
/// 保存成功后 <see cref="TrySaveSettings"/> 会停止计时器并刷新 live / baseline；保存失败则保留预览，
/// 用户还能继续看到当前草稿的效果。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>草稿防抖：150–200ms 是“看着像实时”与“不把 UI 线程刷爆”的折中。</summary>
    const int LivePreviewDebounceMs = 180;

    /// <summary>实时预览回调；null = 无头截图 / 测试宿主，不需要叠层预览。</summary>
    readonly Func<Settings, bool> _onPreview;

    DispatcherTimer _livePreviewTimer;

    /// <summary>Tick 防重入：一次 tick 里 ReadUi 可能触发新的 Changed 请求。</summary>
    bool _previewBusy;

    /// <summary>草稿变化后重新计时；控件回填 / 加载失败 / 无工作副本 / 宿主不支持时不启动。</summary>
    void RequestLivePreview()
    {
        if (_onPreview is null || _suppress || _readingUi || _loadFailed || _working is null
            || (_experienceReady && !IsVisible)) return;

        if (_livePreviewTimer is null)
        {
            _livePreviewTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(LivePreviewDebounceMs),
            };
            _livePreviewTimer.Tick += LivePreviewTick;
        }

        // DispatcherTimer 没有“到期时间”，Stop + Start 等价于重新计时（连续拖动只跑最后一帧）。
        _livePreviewTimer.Stop();
        _livePreviewTimer.Start();
    }

    /// <summary>停止预览计时器（保存成功 / 恢复 / 放弃 / 真正关闭时调用）。</summary>
    internal void StopLivePreview() => _livePreviewTimer?.Stop();

    /// <summary>预览是否还挂着一次未执行的草稿（测试断言“保存 / 恢复 / 放弃后必须停表”用）。</summary>
    internal bool IsLivePreviewPending => _livePreviewTimer?.IsEnabled == true;

    /// <summary>
    /// 放弃预览：停计时器，并立刻把上次保存并应用的设置重新应用到叠层。
    /// 不负责 Reload 界面副本（调用方按关闭 / 恢复的不同顺序接 Reload）。
    /// </summary>
    internal bool AbortLivePreview()
    {
        StopLivePreview();
        if (ApplyPreviewToOverlay(CurrentPersistedSettings, "放弃修改时恢复叠层")) return true;
        _dirty = true;
        return false;
    }

    /// <summary>把一份设置作为预览推给宿主；失败只写日志 + 状态行，返回 false。</summary>
    internal bool ApplyPreviewToOverlay(Settings settings, string reason)
    {
        // 无预览宿主的截图 / 测试窗口没有需要回滚的叠层。
        if (_onPreview is null) return true;
        if (settings is null)
        {
            StatusText.Text = $"{reason}失败：没有可用的上次保存设置";
            return false;
        }

        try
        {
            if (_onPreview(settings)) return true;
            Log.Warn($"{reason}失败：宿主未能应用设置");
            StatusText.Text = $"{reason}失败：宿主未能应用设置（可重试恢复或继续编辑）";
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn($"{reason}失败: {ex.Message}");
            StatusText.Text = $"{reason}失败：{ex.Message}（可继续编辑或保存）";
            return false;
        }
    }

    /// <summary>
    /// 立即执行一次草稿预览（计时器 Tick 与测试共用的入口）。
    /// 返回 false 表示没有应用（宿主不支持 / 副本不可用 / 读取或克隆失败），原因已进日志或状态行。
    /// </summary>
    internal bool TryPreviewDraftNow()
    {
        if (_onPreview is null || _loadFailed || _working is null) return false;
        if (_previewBusy) return false;

        _previewBusy = true;
        try
        {
            Settings draft;
            try
            {
                draft = ReadUi();
            }
            catch (Exception ex)
            {
                Log.Warn($"实时预览读取设置失败: {ex.Message}");
                StatusText.Text = $"实时预览读取设置失败：{ex.Message}（可继续编辑或保存）";
                return false;
            }

            if (draft is null) return false;

            // 交给叠层的是独立副本：预览路径会 Normalize / SyncCards，不能让它反向改到工作副本。
            if (!TryClone(draft, out Settings clone, out string cloneError))
            {
                Log.Warn($"实时预览克隆设置失败: {cloneError}");
                StatusText.Text = $"实时预览失败：{cloneError}（可继续编辑或保存）";
                return false;
            }

            return ApplyPreviewToOverlay(clone, "实时预览");
        }
        finally
        {
            _previewBusy = false;
        }
    }

    void LivePreviewTick(object sender, EventArgs e)
    {
        _livePreviewTimer?.Stop();
        TryPreviewDraftNow();
    }
}
