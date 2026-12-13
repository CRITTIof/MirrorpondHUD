using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 文件操作：打开 / 定位 / 复制路径 / 打开接收目录 / 移到回收站 / 移除丢失项。
/// 从 StationView 抽出后，视图只负责选择、列表与状态行回填；用户可见文案集中在操作层，避免两处各写一套。
/// </summary>
internal sealed class StationFileActions
{
    readonly ICardHost _host;
    readonly StationSettings _station;
    readonly Action<string, CardStatusKind> _setStatus;
    readonly Action _persistAndRebuild;
    /// <summary>宿主主题：对话框跟着卡片配色走；null 时 HudDialog 用 Endfield 墨版默认值。</summary>
    readonly StyleSettings _style;

    public StationFileActions(ICardHost host, StationSettings station,
                              Action<string, CardStatusKind> setStatus, Action persistAndRebuild,
                              StyleSettings style = null)
    {
        _host = host;
        _station = station;
        _setStatus = setStatus;
        _persistAndRebuild = persistAndRebuild;
        _style = style;
    }

    /// <summary>打开条目；文件已不存在时把 Missing 标回列表并提示，不再尝试 Shell 打开。</summary>
    public void Open(StationItem item)
    {
        if (item is null) return;

        string path = item.DisplayPath;
        if (!item.PathExists())
        {
            item.Missing = true;
            _persistAndRebuild();
            _setStatus($"文件已不存在：{path}", CardStatusKind.Error);
            return;
        }

        try { if (_host is not null) _host.Shell.OpenPath(path); }
        catch (Exception ex) { _setStatus($"打开失败：{ex.Message}", CardStatusKind.Error); }
    }

    /// <summary>在资源管理器里定位；文件已不存在时静默返回（列表不会因此被改写）。</summary>
    public void Reveal(StationItem item)
    {
        if (item is null) return;

        string path = item.DisplayPath;
        if (!item.PathExists()) return;

        try { if (_host is not null) _host.Shell.RevealPath(path); }
        catch (Exception ex) { _setStatus($"定位失败：{ex.Message}", CardStatusKind.Error); }
    }

    /// <summary>把多选条目的路径逐行放进剪贴板；剪贴板被占用时状态行提示失败。</summary>
    public void CopyPaths(List<StationItem> selected)
    {
        if (selected.Count == 0) return;

        var lines = new List<string>();
        foreach (StationItem item in selected) lines.Add(item.DisplayPath);

        bool ok = _host is not null && _host.Shell.TrySetClipboardText(string.Join(Environment.NewLine, lines));
        _setStatus(ok
                ? (selected.Count > 1 ? $"{selected.Count} 条路径已复制" : "路径已复制")
                : "复制路径失败（剪贴板被占用）",
                  ok ? CardStatusKind.Success : CardStatusKind.Error);
    }

    /// <summary>打开接收目录；目录不存在时先建出来，失败原因进状态行。</summary>
    public void OpenDirectory()
    {
        string directory = _station.Directory;
        if (string.IsNullOrWhiteSpace(directory)) return;

        try
        {
            Directory.CreateDirectory(directory);
            if (_host is not null) _host.Shell.OpenPath(directory);
        }
        catch (Exception ex)
        {
            _setStatus($"打开目录失败：{ex.Message}", CardStatusKind.Error);
        }
    }

    /// <summary>是否至少有一个选中项是「接收目录内、且仍存在」的条目（右键菜单「移到回收站」的可用态）。</summary>
    public bool HasDeletable(List<StationItem> selected)
    {
        foreach (StationItem candidate in selected)
        {
            if (string.IsNullOrEmpty(candidate.StoredPath)) continue;
            if (!StationFiles.IsInside(_station.Directory, candidate.StoredPath)) continue;
            if (candidate.PathExists()) return true;
        }
        return false;
    }

    /// <summary>列表里丢失项的数量（右键菜单「移除丢失项」的计数与可用态）。</summary>
    public int CountMissing(IList<StationItem> items)
    {
        int missingCount = 0;
        foreach (StationItem candidate in items)
            if (candidate.Missing || !candidate.PathExists()) missingCount++;
        return missingCount;
    }

    /// <summary>
    /// 移到回收站：只允许处理「接收目录内、且仍存在」的条目，确认框与失败项都保持原样。
    /// 逐项调用 <see cref="RecycleBin.TryMoveToRecycleBin"/>，成功才从列表移除并计入 recycled；
    /// 失败计入 failed 并收集「文件名（返回码）」。失败绝不回退到 File.Delete / Directory.Delete，
    /// 否则“可从回收站还原”的承诺会在最需要它的时候（文件被占用 / 权限不足）悄悄失效。
    /// 返回实际移到回收站的条数，供视图决定是否清理连选锚点。
    /// </summary>
    public int DeleteFiles(Window owner, List<StationItem> selected, IList<StationItem> items)
    {
        var recyclable = new List<StationItem>();
        foreach (StationItem item in selected)
        {
            if (string.IsNullOrEmpty(item.StoredPath)) continue;
            if (!StationFiles.IsInside(_station.Directory, item.StoredPath)) continue;
            if (item.PathExists()) recyclable.Add(item);
        }

        if (recyclable.Count == 0)
        {
            _setStatus("选中的条目没有可移到回收站的接收目录文件。", CardStatusKind.Warning);
            return 0;
        }

        string message;
        if (recyclable.Count == 1)
        {
            message = recyclable[0].IsDirectory
                ? "确定把这个文件夹及其内容移到回收站（可从回收站还原）？\n\n" + recyclable[0].Name
                : "确定把这个文件移到回收站（可从回收站还原）？\n\n" + recyclable[0].Name;
        }
        else
        {
            message = "确定把选中的 " + recyclable.Count + " 项移到回收站？\n\n文件夹会连同内容一起移到回收站（可从回收站还原）。";
        }

        // 删除是破坏性操作：主行动用红描边 + 红字（danger），但按钮仍是“是 / 否”，语义不变。
        HudDialogResult answer = HudDialog.Show(owner, "文件中转站", message,
            HudDialogButtons.YesNo, HudDialogIcon.Warning, _style, danger: true);

        if (answer != HudDialogResult.Yes) return 0;

        int recycled = 0;
        int failed = 0;
        var failures = new List<string>();
        foreach (StationItem item in recyclable)
        {
            if (!RecycleBin.TryMoveToRecycleBin(owner, item.StoredPath, out var errorCode))
            {
                failed++;
                // 失败必须留底：哪个文件、哪个返回码，否则静默半删后数据去向无从追查。
                string failedName = string.IsNullOrEmpty(item.Name) ? item.StoredPath : item.Name;
                failures.Add($"{failedName}（返回码 {errorCode}）");
                continue;
            }

            items.Remove(item);
            recycled++;
        }

        if (failed > 0)
            Log.Warn($"中转站移到回收站失败 {failed}/{recyclable.Count} 项: {string.Join("；", failures.ToArray())}");

        if (recycled > 0) _persistAndRebuild();

        if (failed == 0)
            _setStatus($"已移到回收站 {recycled} 项", CardStatusKind.Normal);
        else
            _setStatus($"已移到回收站 {recycled} 项，失败 {failed} 项", CardStatusKind.Warning);
        return recycled;
    }

    /// <summary>移除列表里的丢失项（只清列表，不删文件）；返回移除条数，供视图清理连选锚点。</summary>
    public int RemoveMissing(IList<StationItem> items)
    {
        int before = items.Count;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            StationItem item = items[i];
            if (item.Missing || !item.PathExists()) items.RemoveAt(i);
        }

        int removed = before - items.Count;
        if (removed == 0)
        {
            _setStatus("没有丢失的文件。", CardStatusKind.Normal);
            return 0;
        }

        _persistAndRebuild();
        _setStatus($"已移除 {removed} 个丢失项", CardStatusKind.Success);
        return removed;
    }
}

/// <summary>
/// 中转站共用的路径 / 文件小工具。集中在一处是为了让 Store、CopyController 与视图
/// 共用同一份语义（路径归一化、大小、重名目标、唯一 Id），避免拆分后实现各自漂移。
/// </summary>
internal static class StationFiles
{
    /// <summary>归一化成绝对路径；空白 / 非法路径返回 null。</summary>
    public static string FullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        try { return Path.GetFullPath(path.Trim()); }
        catch (Exception ex)
        {
            // 用户可能粘贴非法字符 / 超长路径；返回 null 让调用方按「无效路径」拒绝，
            // 但降级原因必须可追（AGENTS §5），否则拖进来没反应时无从排查。
            Log.Debug($"路径归一化失败，按无效路径处理: {path}（{ex.GetType().Name}: {ex.Message}）");
            return null;
        }
    }

    /// <summary>列表里是否已经有同一个源路径或落盘路径的条目。</summary>
    public static bool ContainsPath(IList<StationItem> items, string path)
    {
        foreach (StationItem item in items)
        {
            if (string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(item.StoredPath, path, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>文件大小；取不到时按 0 处理（目录本身不计算大小）。</summary>
    public static long SafeSize(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception ex)
        {
            // 刷新列表时文件可能刚好被删 / 被独占：大小取不到按 0 显示，不值得打断刷新；
            // 这是降级而不是错误，但原因仍要留底（否则「大小怎么是空的」无从追查）。
            Log.Debug($"读取文件大小失败，按 0 处理: {path}（{ex.GetType().Name}: {ex.Message}）");
            return 0;
        }
    }

    public static string FormatSize(long size)
    {
        if (size <= 0) return "";

        // P-19：文件大小必须用不变文化，否则非英文区域会显示成 "1,5 MB"。
        const double unit = 1024.0;
        if (size < unit) return string.Format(CultureInfo.InvariantCulture, "{0} B", size);
        if (size < unit * unit)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB", size / unit);
        if (size < unit * unit * unit)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", size / unit / unit);
        return string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", size / unit / unit / unit);
    }

    /// <summary>列表显示名：文件取文件名，文件夹取末段目录名（根目录退回完整路径）。</summary>
    public static string ItemName(string path, bool isDirectory)
    {
        if (!isDirectory) return Path.GetFileName(path);
        try
        {
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string name = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? path : name;
        }
        catch (Exception ex)
        {
            // 只有根目录 / 非法路径走到这里；退回完整路径显示即可，原因留底。
            Log.Debug($"取条目显示名失败，退回完整路径: {path}（{ex.GetType().Name}: {ex.Message}）");
            return path;
        }
    }

    /// <summary>
    /// 是否是盘符根 / UNC 共享根（<c>D:\</c>、<c>\\server\share\</c>）。
    /// 这类路径不能作为中转站条目：目标组合会丢掉接收目录，Move 模式还会递归删源根。
    /// </summary>
    public static bool IsRootPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return false;
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(full, root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            // 判断不了就按「是根目录」拒绝收录（fail-closed）：Move 模式会把条目当源递归删除，
            // 一次误判就是整盘数据；宁可拒绝一个合法路径，也不能放行根路径。
            Log.Warn($"无法判断是否为盘符根，按根目录拒绝收录: {path}（{ex.GetType().Name}: {ex.Message}）");
            return true;
        }
    }

    /// <summary>路径是否位于接收目录内部（用于禁止把接收目录之外的文件移到回收站）。</summary>
    public static bool IsInside(string directory, string path)
    {
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return false;

            // P-15：字符串前缀相同不代表真实落点在内——接收目录内部若有 junction / 符号链接，
            // 写入会被重定向到目录外。只检查 root 以下的各级父目录（root 自身允许是链接）。
            string current = Path.GetDirectoryName(full);
            while (!string.IsNullOrEmpty(current) && current.Length > root.Length)
            {
                FileAttributes attributes;
                try { attributes = File.GetAttributes(current); }
                catch (Exception ex)
                {
                    // 父目录在检查途中消失 / 不可读：无法证明它没被重定向，按「不在接收目录内」拒绝
                    // （fail-closed），回收站操作绝不能因为读不到属性就放行到目录外。
                    Log.Debug($"检查父目录重解析点失败，按不在接收目录内处理: {current}（{ex.GetType().Name}: {ex.Message}）");
                    return false;
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0) return false;
                current = Path.GetDirectoryName(current);
            }
            return true;
        }
        catch (Exception ex)
        {
            // 路径非法 → 无法证明在接收目录内 → 拒绝（fail-closed）：这里的 false 会让
            // 删 / 移操作作用到目录外文件，代价不可逆。
            Log.Debug($"路径包含关系判断失败，按不在接收目录内处理: {path}（{ex.GetType().Name}: {ex.Message}）");
            return false;
        }
    }

    /// <summary>复制 / 移动文件夹时不能把接收目录放进源文件夹内部，否则递归会自我嵌套。</summary>
    public static bool FolderWouldContainReceiveDirectory(string source, string directory)
    {
        try
        {
            string sourceRoot = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string targetRoot = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(sourceRoot, targetRoot, StringComparison.OrdinalIgnoreCase)) return true;
            return targetRoot.StartsWith(sourceRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || targetRoot.StartsWith(sourceRoot + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            // 判断不了就按「会嵌套」拒绝（fail-closed）：放行会让复制 / 移动把接收目录嵌进源目录，
            // 递归拷贝自我嵌套、体积指数增长。
            Log.Warn($"源目录与接收目录的嵌套关系判断失败，按会嵌套拒绝: {source} → {directory}（{ex.GetType().Name}: {ex.Message}）");
            return true;
        }
    }

    /// <summary>重名自动改成「名字 (2).扩展名」；最多尝试 999 个后缀，保持原有上限。</summary>
    public static string UniqueTarget(string directory, string fileName, bool isDirectory = false)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new IOException("接收目录为空。");
        if (string.IsNullOrWhiteSpace(fileName)) throw new IOException("条目名为空。");
        if (Path.IsPathRooted(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException($"条目名不能是绝对路径或包含非法字符: {fileName}");

        string baseName = isDirectory ? fileName : Path.GetFileNameWithoutExtension(fileName);
        string extension = isDirectory ? "" : Path.GetExtension(fileName);
        string candidate = Path.Combine(directory, fileName);
        if (!IsInside(directory, candidate))
            throw new IOException($"目标路径越出接收目录: {candidate}");

        int index = 2;
        while ((File.Exists(candidate) || Directory.Exists(candidate)) && index < 1000)
        {
            candidate = Path.Combine(directory, $"{baseName} ({index}){extension}");
            if (!IsInside(directory, candidate))
                throw new IOException($"目标路径越出接收目录: {candidate}");
            index++;
        }
        return candidate;
    }

    public static string NewId() => Guid.NewGuid().ToString("N");

    public static string UtcNow() => DateTime.UtcNow.ToString("o");

    public static bool SamePath(string a, string b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
               string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
