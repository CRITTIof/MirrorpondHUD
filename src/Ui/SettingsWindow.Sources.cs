using System;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 设置窗「数据源」页的设备快照接线（2.51.1 阶段 2(3/6)）。
///
/// 迁移前这里还有 Fill / Retry / Apply 三组控件填充逻辑（P0-01）：下拉框、磁盘勾选、失败回写
/// 全都直接操作 <c>SettingsWindow</c> 的 x:Name 控件。迁成 7 个分区后：
/// · 选项填充与保存保护在 <c>src/Ui/Settings/Sections/DataSections.cs</c>；
/// · 后台快照的「稍后回填」轮询在 <see cref="SettingsDeviceSnapshotPump"/>；
/// 本文件只剩宿主职责：何时开始枚举、何时安排回填、何时把失败写进状态行。
/// 任何一步都不在 UI 线程上等设备 IO（GPU / 网卡 PDH 约 130ms，断开的映射盘可达 7 秒）。
///
/// 失败保存保护不是「一失败所有面板都回滚」（阶段 2 M3 修复 I-1）：GPU / 网卡保留失败落定前的值；
/// 磁盘只有在快照不可用时才恢复装载白名单，快照可用时照常写面板勾选。状态行也据此只提真正
/// 被回滚的设备，避免承诺「保留磁盘」但实际写回了用户勾选。
/// </summary>
public partial class SettingsWindow
{
    /// <summary>本轮已经提示过「设备列表暂不可用」，避免每次回填都重写状态行。</summary>
    bool _deviceFailureNoted;

    /// <summary>本类写入的失败状态行原文；只有当前状态行仍是它时才允许随磁盘快照状态更新。</summary>
    string _deviceFailureStatus;

    /// <summary>后台设备快照的延时回填泵；页宿主创建后才有值。</summary>
    SettingsDeviceSnapshotPump _devicePump;

    /// <summary>「窗口首次 Loaded 再补一次回填」只挂一次（LoadUi 会反复执行）。</summary>
    bool _deviceSnapshotLoadedHooked;

    /// <summary>
    /// LoadUi 进入设备枚举阶段：清失败位 + 触发后台预热（非阻塞，单飞 + TTL）。
    /// 必须在数据源页分区 Reload 之前调用，分区的首次填充才读得到本轮的快照状态。
    /// </summary>
    void BeginDataDeviceEnumeration()
    {
        // 保留 old 的「设备」分段埋点：填充搬进分区后仍要让 --perf-settings 报告里有这一行。
        long perfDevices = SettingsPerf.Begin(SettingsPerf.Stages.Devices);
        try
        {
            SettingsDeviceCatalog.BeginDeviceEnumeration();
            _deviceFailureNoted = false;
            _deviceFailureStatus = null;
        }
        finally
        {
            SettingsPerf.End(SettingsPerf.Stages.Devices, perfDevices);
        }
    }

    /// <summary>
    /// 页宿主建好之后调用一次：补失败提示、启动回填泵，并挂上「首次 Loaded 再检查一次」。
    /// 首帧 Loaded 的同步回填是给 <c>--screenshot-settings</c> 用的（它 Show 后立刻 Render，
    /// 等不到 120ms 的 DispatcherTimer）。
    /// </summary>
    void HookDataPageSnapshots()
    {
        NoteDeviceEnumerationFailure();

        _devicePump = new SettingsDeviceSnapshotPump(Dispatcher, ApplyDeviceSnapshots);
        _devicePump.Begin();

        if (_deviceSnapshotLoadedHooked) return;
        _deviceSnapshotLoadedHooked = true;
        Loaded += (sender, e) => _devicePump?.RetryAfterLoaded();
    }

    /// <summary>LoadUi 再次装载（Reload / 恢复默认 / 导入主题）后：作废旧代次并重新安排回填。</summary>
    void RestartDataDeviceSnapshots()
    {
        _devicePump?.Begin();
        NoteDeviceEnumerationFailure();
    }

    /// <summary>
    /// 后台快照到位：只重填已创建分区的选项，不覆盖用户输入。
    /// 显示器下拉仍归行为页（<see cref="SettingsPageHost.RefreshDeviceOptions"/> 会一起转发）。
    /// </summary>
    void ApplyDeviceSnapshots()
    {
        _behaviorPage?.RefreshDeviceOptions();
        _dataPage?.RefreshDeviceOptions();
        NoteDeviceEnumerationFailure();
    }

    /// <summary>
    /// 失败可见（S-05）：设备列表不可用时必须说清楚本次保存会保留哪些原选择；
    /// 只提示一次，且不覆盖已有的更具体状态（例如只读配置 / 保存失败原因）。
    /// 磁盘是否被回滚取决于快照可用性（I-1）：快照可用时磁盘照常写回，文案不能连磁盘一起承诺保留。
    /// 回填后磁盘快照可能由不可用变为可用，因此提示仍是本类写的那条时允许同步改成新文案。
    /// </summary>
    void NoteDeviceEnumerationFailure()
    {
        if (!SettingsDeviceCatalog.DeviceEnumerationFailed) return;

        string text = DeviceFailureStatusText(IsDriveWhitelistPreserved());
        if (_deviceFailureNoted)
        {
            if (string.Equals(StatusText.Text, _deviceFailureStatus, StringComparison.Ordinal))
            {
                StatusText.Text = text;
                _deviceFailureStatus = text;
            }
            return;
        }

        _deviceFailureNoted = true;
        _deviceFailureStatus = text;
        if (string.IsNullOrEmpty(StatusText.Text)) StatusText.Text = text;
    }

    /// <summary>磁盘分区本次保存是否会回滚到装载白名单；只看已创建分区（未创建不提交）。</summary>
    bool IsDriveWhitelistPreserved()
    {
        if (_dataPage is null) return false;
        foreach (ISettingsSectionHost host in _dataPage.Sections)
        {
            if (!host.IsBodyCreated) continue;
            if (host.Section is ISettingsDriveSaveState state && state.PreservesDriveWhitelistOnSave)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 失败状态行文案：只有磁盘确实会回滚时才提磁盘；GPU / 网卡默认文案保持不变。
    /// 抽成静态方法便于单测覆盖「磁盘保留」与「仅 GPU / 网卡」两条分支。
    /// </summary>
    internal static string DeviceFailureStatusText(bool driveWhitelistPreserved) =>
        driveWhitelistPreserved
            ? "设备列表暂不可用：本次保存会保留原来的 GPU / 网卡 / 磁盘选择。"
            : "设备列表暂不可用：本次保存会保留原来的 GPU / 网卡选择。";
}
