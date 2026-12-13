using System;
using System.Collections.Generic;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Cards;

/// <summary>
/// 卡片注册表：只接受插件加载器在启动早期通过 <see cref="Initialize"/> 传入的运行时模块，
/// 按 Order 排好。设置页的「添加卡片」菜单、默认内容、渲染都从这里取，宿主里不再出现 switch(kind)。
///
/// 为什么不再反射扫描本程序集（A2-07）：宿主里唯一的 <see cref="ICardModule"/> 实现是带参的
/// UnavailableCardModule（占位模块），按无参构造过滤后恒为 0。旧实现还在这个永真的空集合之上
/// 维持了「内置 + 运行时插件」两条来源与 ClearExternal=保留内置 的语义，日志固定打印「内置 0 个」，
/// 等于用一层永远为空的抽象掩盖了真相。内置卡片本来就以 DLL 插件形式加载，宿主程序集不该再有
/// 第二套发现机制，所以现在只认 Initialize 的显式输入。
///
/// 运行时插件：替换 / 更新插件后重启宿主生效，运行期不提供热插拔。
/// 未知 Kind 由 <see cref="Get"/> 返回「插件不可用」占位模块，不会把配置改写成默认卡。
/// </summary>
public static class CardRegistry
{
    static readonly object Sync = new();
    static List<ICardModule> _modules;
    static Dictionary<string, ICardModule> _lookup;
    static readonly Dictionary<string, ICardModule> _placeholders =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 空 Kind 的统一回退（P-20 / A2-07）：以前写死具体卡片的 "infotext"，零模块时会把新卡片
    /// 归一成一张真实卡片，掩盖「插件全挂了」的现场。这里改成宿主占位语义：它不对应任何插件、
    /// 不在 Modules 里，只在零模块时用于占位模块文案。有模块时 ResolveKind("") 仍取排序后的
    /// 第一个模块，正常路径行为不变。
    /// </summary>
    internal const string FallbackKind = "unavailable";

    /// <summary>
    /// 零模块时的占位模块单例（P-20）：渲染路径会反复取空 Kind，不能每次 new。
    /// </summary>
    static readonly UnavailableCardModule NoModulesModule = new(FallbackKind);

    // P-21 / L-16：双检锁的发布标志必须 volatile。项目支持 ARM64，弱内存序下
    // 没有这个保证可能看到 _initialized == true 而 _lookup 仍是 null。
    static volatile bool _initialized;

    /// <summary>全部已注册的卡片模块（按添加菜单顺序；初始化后为只读快照）。</summary>
    public static IList<ICardModule> Modules
    {
        get
        {
            EnsureInitialized();
            return _modules.AsReadOnly();
        }
    }

    /// <summary>
    /// 启动早期调用一次，只接受运行时插件模块（A2-07：不再合并宿主内置模块）。
    /// 必须在任何 <see cref="Modules"/> / <see cref="Get"/> / 配置归一化之前调用；
    /// 晚到的 Initialize 会被忽略，否则配置归一化会看到两套不同的模块表。
    /// </summary>
    public static void Initialize(IEnumerable<ICardModule> external)
    {
        lock (Sync)
        {
            if (_initialized)
            {
                Log.Warn("卡片注册表已初始化，忽略运行时插件追加（插件必须在启动早期加载）");
                return;
            }

            List<ICardModule> modules = MergeExternal(external, out int added);
            Sort(modules);

            _modules = modules;
            _lookup = BuildLookup(modules);
            _initialized = true;

            Log.Info(modules.Count == 0
                ? "已注册卡片模块 0 个：本次没有加载到任何运行时插件"
                : $"已注册卡片模块 {modules.Count} 个（运行时插件 {added}）: {string.Join("、", modules.ConvertAll(m => m.Kind).ToArray())}");
        }
    }

    /// <summary>
    /// 退出时静默摘掉模块引用（不写「外部 0」这种日志）。A2-07 之后宿主没有内置模块，
    /// 这里就是清空全部；方法名保留，因为它描述的是调用方语义（卸载外部插件来源），
    /// 而不是「保留内置、只清外部」的两种来源区分。
    /// </summary>
    public static void ClearExternal()
    {
        lock (Sync)
        {
            EnsureInitializedCore();
            _modules = new();
            _lookup = BuildLookup(_modules);
            _placeholders.Clear();
        }
    }

    public static ICardModule Get(string kind)
    {
        EnsureInitialized();

        if (TryGet(kind, out var module)) return module;

        string key = (kind ?? "").Trim();
        if (key.Length == 0)
            return _modules.Count == 0 ? NoModulesModule : _modules[0];

        lock (Sync)
        {
            if (!_placeholders.TryGetValue(key, out module))
            {
                module = new UnavailableCardModule(key);
                _placeholders[key] = module;
            }
            return module;
        }
    }

    public static bool TryGet(string kind, out ICardModule module)
    {
        EnsureInitialized();
        module = null;
        string key = (kind ?? "").Trim().ToLowerInvariant();
        return key.Length > 0 && _lookup.TryGetValue(key, out module);
    }

    /// <summary>
    /// 未知 / 空的 Kind：空的回退到占位语义（有模块时取第一个模块）；非空但未知的保留原值。
    /// 不能把插件卡片改写成默认 Kind，否则插件卸载后配置会被静默破坏。
    /// </summary>
    public static string ResolveKind(string kind)
    {
        EnsureInitialized();
        string trimmed = (kind ?? "").Trim();
        if (TryGet(trimmed, out var module)) return module.Kind;
        if (trimmed.Length > 0) return trimmed;
        return _modules.Count == 0 ? FallbackKind : _modules[0].Kind;
    }

    static void EnsureInitialized()
    {
        if (_initialized) return;
        lock (Sync)
        {
            EnsureInitializedCore();
        }
    }

    static void EnsureInitializedCore()
    {
        if (_initialized) return;

        // A2-07：注册表只接受 Initialize 的显式输入。能走到这里说明宿主在插件加载前就访问了
        // 注册表，只能按空表继续（渲染走占位模块）；但一旦置位 _initialized，之后的 Initialize
        // 会被静默忽略，表现为「插件都加载了却一张卡都没有」，所以这条 Warn 是唯一线索。
        _modules = new();
        _lookup = BuildLookup(_modules);
        _initialized = true;
        Log.Warn("卡片注册表在插件加载前被访问，已按空表初始化；之后的插件注册将被忽略");
    }

    static List<ICardModule> MergeExternal(IEnumerable<ICardModule> external, out int added)
    {
        var modules = new List<ICardModule>();
        var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        added = 0;
        if (external is null) return modules;

        foreach (ICardModule module in external)
        {
            if (module is null) continue;

            string kind = (module.Kind ?? "").Trim();
            if (kind.Length == 0)
            {
                Log.Warn($"运行时插件模块 Kind 为空，已拒绝: {module.GetType().FullName}");
                continue;
            }

            if (!kinds.Add(kind))
            {
                Log.Warn($"运行时插件卡片 Kind 与已有模块冲突，已拒绝: {kind}");
                continue;
            }

            ValidateIcon(module);
            modules.Add(module);
            added++;
        }

        return modules;
    }

    /// <summary>
    /// C-20：ICardModule.Icon 允许任意字符串，但运行期只认 Icons 登记过的码位。
    /// 不在表里的图标会静默落到正文字体，看起来像“卡片没图标”，这里至少留一条 Warn。
    /// </summary>
    static void ValidateIcon(ICardModule module)
    {
        string icon = module.Icon ?? "";
        if (icon.Length == 0) return;
        if (icon.Length != 1 || !Icons.IsIconChar(icon[0]))
            Log.Warn($"卡片模块 {module.Kind} 的图标不在 Icons 登记表内，运行时可能回落到正文字体: U+{(int)icon[0]:X4}");
    }

    static Dictionary<string, ICardModule> BuildLookup(List<ICardModule> modules)
    {
        var map = new Dictionary<string, ICardModule>(StringComparer.OrdinalIgnoreCase);
        foreach (ICardModule module in modules)
        {
            if (module is null) continue;
            map[module.Kind] = module;
        }
        return map;
    }

    static void Sort(List<ICardModule> modules) => modules.Sort((a, b) =>
                                                        {
                                                            int order = a.Order.CompareTo(b.Order);
                                                            return order != 0 ? order : string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCulture);
                                                        });
}
