using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Ui;

/// <summary>
/// 外观页颜色源注册表（阶段 2 M4e）：把「配色方案」的 15 行镜像行与各分区里的原位置取色器
/// 收敛到一张可枚举的表，双向同步只在这里实现一次。
///
/// 为什么需要注册表而不是继续由窗口持有列表：主题 / 配色方案迁成模块后，窗口不再认识任何
/// 颜色控件；而「背景色」「文字颜色」等原位置控件仍分散在 appearance.background / .text /
/// .decoration 里。分区只知道自己的控件，配色方案分区只知道自己的行，两边要互相同步就必须
/// 有一个共享的登记处。它挂在 <see cref="SettingsSectionContext.Colors"/> 上，与页宿主同生共死。
///
/// 注册顺序不设限：外观页的「主题」分区（Order 10）先创建并登记「预览底色」，
/// 「配色方案」（Order 11）后创建行；其它分区（30 起）更晚登记。早到的登记先挂起，
/// 行建好后再接线；晚到的登记直接找到已有行。这样任一方向都不会丢同步。
///
/// 只有「行」是注册表拥有的控件；原位置控件归各分区，注册表只挂它的事件、套皮肤、同步值。
///
/// 登记键是「设置字段路径」而不是行标题：标题会随文案调整，一旦标题改了，分区登记的原控件
/// 会静默接不上镜像行（没有编译错误，只有一条 Warn 淹没在日志里）。键与标题分开后，
/// 旧调用方仍可只传标题（键回退为标题），改文案不再断接线。
///
/// 重复登记的处理：同一键的行只建一次，后来者复用已有行；同一键的原控件仍以第一个为准
/// （两个视图互相回灌会抖动，且既有测试锁定「第二份事件不接管」），但后来者带来的回调会合并、
/// 重复登记会带键与标题写进日志——不再静默丢弃。
/// </summary>
internal sealed class SettingsColorRegistry
{
    /// <summary>一个颜色令牌的两面：配色方案镜像行 + 可选的原位置取色器。</summary>
    internal sealed class Field
    {
        /// <summary>稳定登记键（设置字段路径，如 <c>Style.Background</c>）；不随行标题文案变化。</summary>
        public string Key;

        /// <summary>行标题，只用于显示；必须与迁移前 <c>BuildColorMirrors</c> 的标题逐字一致。</summary>
        public string Label;

        /// <summary>「配色方案」里的镜像行。</summary>
        public CardColorPicker Row;

        /// <summary>原位置取色器；null = 这个令牌没有原控件，行是唯一入口。</summary>
        public CardColorPicker Source;

        /// <summary>从当前设置树读值（无原控件 / 回填镜像时使用）。</summary>
        public Func<Settings, string> Read;

        /// <summary>写回当前设置树（无原控件行由镜像直接写；有原控件行也兜底写一次）。</summary>
        public Action<Settings, string> Write;

        /// <summary>行改动后的宿主通知：普通颜色走 <c>AppearanceChanged</c>，预览底色走资源刷新。</summary>
        public Action<string> Changed;
    }

    /// <summary>先于镜像行登记的原位置取色器（主题分区的「预览底色」）。</summary>
    sealed class PendingSource
    {
        public CardColorPicker Picker;
        public Action<string> Changed;
    }

    readonly List<Field> _fields = new();
    readonly Dictionary<string, PendingSource> _pendingSources = new(StringComparer.Ordinal);

    /// <summary>镜像 ↔ 原控件同步时置位，防止 ValueChanged 互相回灌成环。</summary>
    bool _syncing;

    Settings _settings;
    bool _dark = true;

    /// <summary>已登记的颜色行（顺序即「配色方案」的行顺序）。</summary>
    public IReadOnlyList<Field> Fields => _fields;

    /// <summary>登记表当前绑定的设置树；页宿主 Reload 换树后由配色方案分区重新绑定。</summary>
    public Settings Settings
    {
        get => _settings;
        set => _settings = value;
    }

    /// <summary>
    /// 新建一行镜像并接线。参数与迁移前 <c>AddColorMirror</c> 一一对应：
    /// <paramref name="read"/> / <paramref name="write"/> 只对没有原控件的令牌必要，
    /// 有原控件时仍保留一份兜底写回（镜像改值后要立刻进设置树，不能等保存）。
    /// </summary>
    public Field AddRow(string label, bool allowEmpty, string hint,
                        Func<Settings, string> read, Action<Settings, string> write,
                        Action<string> changed, ColorTextMode mode = ColorTextMode.Flexible,
                        string key = null)
    {
        string resolvedKey = ResolveKey(key, label);

        // 同一稳定键只建一行：重复建行会多出一个镜像入口，两个入口写同一字段。
        // 合并而不是丢弃：复用已有行，调用方据此去重（见 AppearancePaletteSection.Add）。
        Field existing = FindByKey(resolvedKey);
        if (existing is not null)
        {
            Log.Warn($"颜色行「{label}」的稳定键 {resolvedKey} 已登记过，复用已有行（不重复建行）");
            return existing;
        }

        var row = new CardColorPicker(label, "")
        {
            // 迁移前镜像行的几何：248 宽 + 右 12 / 下 8，WrapPanel 三列不变。
            Margin = new Thickness(0, 0, 12, 8),
            AllowEmpty = allowEmpty,
            Hint = hint,
            Mode = mode,
            Layout = ColorFieldLayout.Fixed248,
            Dark = _dark,
        };

        var field = new Field
        {
            Key = resolvedKey,
            Label = label,
            Row = row,
            Read = read,
            Write = write,
            Changed = changed,
        };
        _fields.Add(field);
        ApplyPickerSkin(row);

        row.ValueChanged += value => OnRowChanged(field, value);

        // 行建好前就登记过的原控件（主题分区的预览底色）在这里补接线。
        if (TryTakePending(resolvedKey, label, out PendingSource pending))
            AttachSource(field, pending.Picker, pending.Changed);

        return field;
    }

    /// <summary>
    /// 分区登记自己的原位置取色器。行已存在就直接接线；行还没建就挂起。
    /// <paramref name="settings"/> 用来补初值（新登记时按设置树回填两边），
    /// <paramref name="changed"/> 只给「行改动后需要额外动作」的令牌（预览底色）。
    /// </summary>
    public void RegisterSource(string label, CardColorPicker picker, Settings settings,
                               bool dark, Action<string> changed = null, string key = null)
    {
        if (picker is null || string.IsNullOrEmpty(label)) return;

        string resolvedKey = ResolveKey(key, label);
        _dark = dark;
        if (settings is not null) _settings = settings;
        ApplyPickerSkin(picker);

        // 键优先，标题兜底：老调用方（含测试）只传标题时仍能接到按字段路径登记的行。
        Field field = FindByKey(resolvedKey) ?? Find(label);
        if (field is not null)
        {
            AttachSource(field, picker, changed);
            return;
        }

        if (_pendingSources.TryGetValue(resolvedKey, out PendingSource pending))
        {
            // 行还没建，两份登记都尚未接线：后到的是更新的一份视图（分区重建），
            // 用它覆盖挂起项并保留非空回调，等价于合并两份登记而不是丢掉后来者。
            Log.Warn($"颜色行「{label}」的原控件重复登记（键 {resolvedKey}），以后到者为准");
            _pendingSources[resolvedKey] = new PendingSource
            {
                Picker = picker,
                Changed = changed ?? pending.Changed,
            };
            return;
        }

        // 行还没建：先记下，等「配色方案」分区创建时补接线。这是正常顺序（主题 10 → 配色 11），
        // 不是错误，所以只留 Debug 线索。
        _pendingSources[resolvedKey] = new PendingSource { Picker = picker, Changed = changed };
        Log.Debug($"颜色行「{label}」的原控件先于镜像行登记（键 {resolvedKey}），等待配色方案分区创建");
    }

    /// <summary>
    /// 回填全部镜像行：有原控件的读原控件，没有的从设置树取值。
    /// 程序化写 <see cref="CardColorPicker.Value"/> 不会触发 ValueChanged，所以这些入口
    /// （LoadUi / Reload / 套主题 / 还原默认）必须显式走一遍。
    /// </summary>
    public void Reload(Settings settings)
    {
        if (settings is null) return;
        _settings = settings;

        bool old = _syncing;
        _syncing = true;
        try
        {
            foreach (Field field in _fields)
                field.Row.Value = FieldValue(field, settings) ?? "";
        }
        finally
        {
            _syncing = old;
        }
    }

    /// <summary>只同步一行（预览底色「重置」按钮：程序化改原控件后镜像要跟上）。</summary>
    public void SyncRow(string label)
    {
        Field field = Find(label);
        if (field is null || _settings is null) return;

        bool old = _syncing;
        _syncing = true;
        try { field.Row.Value = FieldValue(field, _settings) ?? ""; }
        finally { _syncing = old; }
    }

    /// <summary>
    /// ReadUi 的配色回收：只有原来没有 UI 的行需要写回，有原控件的颜色仍以原控件为准。
    /// 传进来的可能是判脏用的探测副本，所以必须写进参数 <paramref name="settings"/> 而不是 _settings。
    /// </summary>
    public void ReadInto(Settings settings)
    {
        if (settings?.Style is null) return;

        foreach (Field field in _fields)
        {
            if (field.Source is not null || field.Write is null) continue;
            field.Write(settings, (field.Row.Text ?? "").Trim());
        }
    }

    /// <summary>提交所有镜像行的未失焦输入（保存前调用；归一化回填，不改变值）。</summary>
    public void CommitPendingEdits()
    {
        foreach (Field field in _fields)
            field.Row?.CommitPendingEdits();
    }

    /// <summary>明暗 / 外观令牌变化的皮肤同步（取色器只在点击那一刻读它们）。</summary>
    public void ApplySkin(bool dark, StyleSettings style)
    {
        _dark = dark;
        foreach (Field field in _fields)
        {
            ApplyPickerSkin(field.Row, style);
            if (field.Source is not null) ApplyPickerSkin(field.Source, style);
        }
    }

    /// <summary>状态色留空时把派生色交给对应行画（只有成功 / 警告 / 进度条三行会命中）。</summary>
    public void SetEmptyPreview(string label, Color color)
    {
        Field field = Find(label);
        if (field is null) return;
        field.Row.EmptyPreviewBrush = CardPalette.Brush(color);
    }

    /// <summary>按键或旧标题查行；未登记返回 null（键优先，标题仅作旧调用方的兜底）。</summary>
    public Field Find(string keyOrLabel)
    {
        if (string.IsNullOrEmpty(keyOrLabel)) return null;
        Field byKey = FindByKey(keyOrLabel);
        if (byKey is not null) return byKey;
        foreach (Field field in _fields)
            if (string.Equals(field.Label, keyOrLabel, StringComparison.Ordinal)) return field;
        return null;
    }

    Field FindByKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        foreach (Field field in _fields)
            if (string.Equals(field.Key, key, StringComparison.Ordinal)) return field;
        return null;
    }

    /// <summary>键缺省时回退为标题：旧的只传标题的调用方（含测试）仍能登记。</summary>
    static string ResolveKey(string key, string label) =>
        string.IsNullOrEmpty(key) ? (label ?? "") : key;

    /// <summary>
    /// 取走挂在某个键上的原控件。除稳定键外再按标题找一次：旧的只传标题的登记
    /// （或行先建、键后补的场景）不会因为键不一致而永远挂起。
    /// </summary>
    bool TryTakePending(string key, string label, out PendingSource pending)
    {
        if (_pendingSources.TryGetValue(key, out pending))
        {
            _pendingSources.Remove(key);
            return true;
        }

        if (!string.Equals(key, label, StringComparison.Ordinal)
            && _pendingSources.TryGetValue(label, out pending))
        {
            _pendingSources.Remove(label);
            return true;
        }

        pending = null;
        return false;
    }

    /// <summary>行 → 原控件 / 设置树 / 宿主回调。</summary>
    void OnRowChanged(Field field, string value)
    {
        if (_syncing) return;

        // 行 → 原控件：CardColorPicker 的程序化赋值不会触发它自己的 ValueChanged，
        // 所以原控件所在分区不会重复写树；下面按设置树补一次（迁移前也是这么做的）。
        if (field.Source is not null)
        {
            _syncing = true;
            try { field.Source.Value = value; }
            finally { _syncing = false; }
        }

        if (field.Write is not null && _settings is not null)
            field.Write(_settings, (value ?? "").Trim());

        field.Changed?.Invoke(value);
    }

    /// <summary>原控件 → 行。只跟用户操作；程序化回填统一走 <see cref="Reload"/>。</summary>
    void AttachSource(Field field, CardColorPicker picker, Action<string> changed)
    {
        if (picker is null) return;
        if (field.Source is not null)
        {
            // 两个视图互相回灌会抖动，主控件只保留第一个；但后来者能合并的回调要留下，
            // 并带键与标题记录，避免「为什么这块颜色不同步」只能靠猜。
            field.Changed ??= changed;
            Log.Warn($"颜色行「{field.Label}」（键 {field.Key}）已经登记过原控件，保留首个并合并重复登记的回调");
            return;
        }

        field.Source = picker;
        // 行自己的回调优先（配色方案分区建行时按令牌给了合适的宿主通知）；
        // 原控件侧只在行没有回调时兜底。原控件自身的事件仍归它所在分区，注册表不重复转发。
        field.Changed ??= changed;
        picker.ValueChanged += value =>
        {
            if (_syncing) return;
            _syncing = true;
            try { field.Row.Value = value; }
            finally { _syncing = false; }
        };

        // 登记时按设置树补初值：镜像与分区取色器是同一份设置的两个视图。
        // 没有 Read（预览底色在 Behavior 上，由行自己的读写委托承担）时以原控件为准。
        string value = null;
        if (field.Read is not null && _settings is not null)
        {
            value = field.Read(_settings) ?? "";
            _syncing = true;
            try { picker.Value = value; }
            finally { _syncing = false; }
        }

        _syncing = true;
        try { field.Row.Value = value ?? picker.Value; }
        finally { _syncing = false; }

        ApplyPickerSkin(picker);
    }

    /// <summary>
    /// 读一行当前应显示的值。
    ///
    /// 优先读设置树（所有 15 行都有 Read），而不是原控件的当前值：页宿主按 Order 重载分区时，
    /// 「配色方案」（11）排在背景 / 文字 / 装饰（30 起）之前，此时原控件还没回填新树；
    /// 拿树里的值才不会被旧控件值覆盖。原控件只在行没有 Read 的极端场景兜底。
    /// </summary>
    string FieldValue(Field field, Settings settings)
    {
        if (field.Read is not null) return field.Read(settings) ?? "";
        return field.Source?.Value ?? "";
    }

    /// <summary>单行取色器皮肤；Fixed248 下 ApplyStyle 不改宿主控件视觉，只保存取色器字体 / 危险色。</summary>
    void ApplyPickerSkin(CardColorPicker picker, StyleSettings style = null)
    {
        if (picker is null) return;
        picker.Dark = _dark;
        if (style is not null) picker.ApplyStyle(style, 8);
        else if (_settings?.Style is not null) picker.ApplyStyle(_settings.Style, 8);
    }
}
