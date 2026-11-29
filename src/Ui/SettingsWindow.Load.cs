using System;
using System.Collections.Generic;
using System.Windows;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗的「装载」与「读取」两个总入口：LoadUi 把设置树灌进控件，ReadUi 把控件收回设置树。
///
/// 这两个方法的**顺序与语义是硬契约**（报告 §4.2 / 第三批第 13 项）：
/// 顺序决定了「下拉框先填选项、再选中值」「_suppress 期间不触发 UiChanged」等依赖，
/// 拆分时逐行照搬，没有合并 / 重排任何一步。往设置树里写回时的数字钳制与文案也保持原样。
/// </summary>
public partial class SettingsWindow
{
    bool LoadUi(Settings s)
    {
        RestoreResultControls();
        // 弹窗打开时现取设置页令牌，避免取色行或插件闭包持有上一套卡片配色。
        Resources["HudDialogStyleProvider"] = new Func<StyleSettings>(SettingsEditorTheme.Create);
        long perfLoadUi = SettingsPerf.Begin(SettingsPerf.Stages.LoadUi);
        _suppress = true;
        try
        {
            // W4-04：状态行先清空，后面的设备枚举失败提示才不会被无条件覆盖。
            StatusText.Text = "";

            if (!TryClone(s, out var working, out var cloneError))
            {
                // 绝不能用 new Settings() 顶上：那会让用户看到全默认值，一点保存就把默认值写盘。
                _loadFailed = true;
                StatusText.Text = $"读取当前设置失败：{cloneError}；已禁止保存，避免覆盖 settings.json";
                SettingsPerf.End(SettingsPerf.Stages.LoadUi, perfLoadUi);
                return false;
            }

            _loadFailed = false;
            _working = working;
            CardModel.Normalize(_working);
            // 2.45.3：设置树里的「减少动效」一票否决设置窗动效（与卡片动效同源，分组 / 切页都不播）。
            SettingsMotion.SyncReduceMotion(_working.Behavior is not null && _working.Behavior.ReduceMotion);
            UpdateSettingsTheme(_working);
            // 数据源页的设备枚举必须先于分区 Reload：分区按本轮快照状态填充占位项 / 真实列表。
            BeginDataDeviceEnumeration();
            // 已创建的分区跟随新的工作副本 / 外观令牌；首次构造时页宿主还没创建，由 CreateSettingsPageHosts 读取。
            SyncSectionAppearance();
            _contentPage?.Reload(_working);
            _appearancePage?.Reload(_working);
            _motionPage?.Reload(_working);
            _dataPage?.Reload(_working);
            _behaviorPage?.Reload(_working);
            _hotkeysPage?.Reload(_working);
            // 分区重新读过快照：安排后台回填并补失败提示（旧 LoadUi 的 Fill* + 失败位就是这一步）。
            RestartDataDeviceSnapshots();
            CaptureRuntimeBaseline();

            // 主题 / 配色方案 / 预览底色与卡片、文字、CLI 等控件都已随分区迁走（阶段 2 M4e）：
            // 已创建分区在 _appearancePage.Reload 里自己按新树回填，窗口不再逐控件装载。
            // 首次构造时页宿主还没创建，分区在 CreateView 里直接读当前工作副本。

            // P-9：插件加载失败必须有一个用户能看到的入口，而不是只在日志里。
            CardPluginLoadReport pluginReport = CardPluginLoader.LastLoadReport;
            if (pluginReport is not null && pluginReport.HasErrors)
            {
                PluginErrorBanner.Visibility = System.Windows.Visibility.Visible;
                string preview = "";
                int shown = 0;
                foreach (string error in pluginReport.Errors)
                {
                    if (shown >= 3) break;
                    preview += (shown == 0 ? "" : "；") + error;
                    shown++;
                }
                PluginErrorText.Text = $"有 {pluginReport.Errors.Count} 个卡片插件加载失败：{preview}（详见日志）";
            }
            else
            {
                PluginErrorBanner.Visibility = System.Windows.Visibility.Collapsed;
            }

            // 只读加载（更高版本 / 本次读取失败）时，整个会话内的保存都会被 ConfigStore 拒绝。
            // 必须在进入界面时就说明并禁用保存，否则用户会改完一整轮才发现全丢。
            if (ConfigStore.LastLoadReadOnly)
            {
                if (SaveButton is not null) SaveButton.IsEnabled = false;
                StatusText.Text = "配置为只读加载：本次会话内的保存都会被拒绝。请先处理设置文件，然后重启应用。";
            }
            else if (SaveButton is not null)
            {
                SaveButton.IsEnabled = true;
            }
        }
        finally
        {
            _suppress = false;
        }

        UpdateSwatches();
        RebuildCardList();
        RenderThemePreview();
        ClearDirty();
        CaptureCleanSnapshot();
        QueueResultRefresh();
        SettingsPerf.End(SettingsPerf.Stages.LoadUi, perfLoadUi);
        return true;
    }

    // ==================== 读取 ====================

    Settings ReadUi() => ReadUiCore(_working, commitPending: true);

    /// <summary>
    /// S-11：把控件读进指定设置对象。判脏传副本且 commitPending=false，
    /// 这样“只是检查有没有改动”不会加密 API Key、也不会原地 Normalize 活配置。
    /// </summary>
    Settings ReadUiCore(Settings s, bool commitPending)
    {
        _readingUi = true;
        try
        {
            if (s is null) return null;

            // 输入框里可能还有没失焦的 API Key（直接点了「确定」）：先加密收下来，别丢。
            if (commitPending)
            {
                foreach (CardEditor editor in _editors) editor.CommitPendingEdits();
                // 行为页的 X / Y 与固定宽度数字框是延迟提交：保存前补一次，避免半截输入被丢掉。
                _behaviorPage?.CommitPendingEdits();
                // 数据源页：数字框是延迟提交；设备枚举失败的轮次还要在这里恢复 GPU / 网卡的
                // 保护值，磁盘只在快照不可用时恢复装载白名单（I-1），等价于旧 ReadUi 的分支（S-05）。
                _dataPage?.CommitPendingEdits();
                // 热键页目前没有延迟提交（录制 / 清空立即写树），保留这次转发是为了契约一致：
                // 以后加「失焦才提交」的输入时不用再想起来接这里。
                _hotkeysPage?.CommitPendingEdits();
                // 外观页的模糊强度 / 刷新帧率数字框、主题 / 配色方案里的取色器都是延迟提交：
                // 直接点保存时补一次，避免半截输入被丢掉。
                _appearancePage?.CommitPendingEdits();
                _motionPage?.CommitPendingEdits();
            }

            // 卡片对齐 / 字体 / 字号 / 加粗 / 等宽读数 / 文字颜色 / 对齐 / 内边距 / 行高 / 描边
            // 与 CLI 四个尺寸框都已随外观分区迁进模块（阶段 2 M4a–M4e）：模块的交互路径即时写回
            // 设置树，保存前由 _appearancePage.CommitPendingEdits 收口延迟输入，窗口不再逐控件读取。
            s.Behavior.SettingsTheme = _settingsDark ? "Dark" : "Light";
            s.Behavior.SettingsPreviewBg = _previewBg;

            // 配色方案镜像行：迁移前 ReadColorFields 会把还没失焦的文本读进探测副本 / 保存副本。
            // 行归 appearance.palette 所有，由它写进传进来的这棵树（探测副本时不能写工作副本）。
            _appearancePage?.ReadColorRows(s);
            s.Normalize();
            CardModel.Normalize(s);
            return s;
        }
        finally
        {
            _readingUi = false;
        }
    }
}
