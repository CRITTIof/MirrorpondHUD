using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui;
using MirrorpondHUD.Ui.Controls;

namespace MirrorpondHUD.Cards;

/// <summary>账号卡设置，存在 <c>CardSettings.Extras["account"]</c>。凭据只保存在本地配置。</summary>
public sealed class AccountExtras
{
    public const string GameArknights = "arknights";
    public const string GameEndfield = "endfield";
    public const string GameKuro = "kuro";
    public const string GameGenshin = "genshin";
    public const string GameStarRail = "hsr";
    public const string GameZenless = "zzz";

    public const string StyleRing = "Ring";
    public const string StyleBar = "Bar";

    // 两级显示模型：第一级形态、第二级边角。
    public const string KindBar = "Bar";
    public const string KindRing = "Ring";
    public const string KindCompact = "Compact";
    // 形态值的唯一来源是 Contracts 的 CardShapes（A3-01）；这里只保留同值别名供本卡内部引用。
    public const string ShapeSquare = CardShapes.Square;
    public const string ShapeRound = CardShapes.Round;
    public const string ShapeSegmented = CardShapes.Segmented;

    public string Cred = "";
    public string Salt = "";
    public string Uid = "";
    /// <summary>卡片显示哪个游戏；只显示一个，未选中的游戏完全不请求。</summary>
    public string Game = GameArknights;
    /// <summary>只显示这些数据项（逗号分隔的 row key）；空 = 该游戏全部数据项。</summary>
    public string Items = "";
    /// <summary>
    /// 第一级显示形态：Bar = 进度条，Ring = 圆环，Compact = 紧凑圆环。
    /// 默认必须是空串：旧配置的 JSON 里没有这个键，字段初始值会在反序列化后残留，
    /// 让 MigrateLegacyStyle 误以为「已是新模型」而跳过旧 MeterStyle 迁移。
    /// </summary>
    public string DisplayKind = "";
    /// <summary>
    /// 第二级边角形态：Square = 直角，Round = 圆角，Segmented = 分段。
    /// 同样默认空串，迁移 / 归一时再补 Segmented，避免旧配置被当成显式选择。
    /// </summary>
    public string DisplayShape = "";
    /// <summary>旧字段（Ring / Bar），只用于迁移到 DisplayKind / DisplayShape；新配置写空串。</summary>
    public string MeterStyle = "";

    // ===== 鸣潮（库街区） =====
    public string KuroToken = "";
    public string KuroRoleId = "";
    public string KuroServerId = "";
    public string KuroDevCode = "";

    // ===== 米哈游（原神 / 星铁 / 绝区零） =====
    public string MiCookie = "";
    public string MiRoleId = "";
    public string MiServer = "";
    /// <summary>DS2 的 x-rpc-app_version；必须与 salt 成对，salt 随米游社版本轮换时在这里改。</summary>
    public string MiAppVersion = "2.56.1";
    /// <summary>最近一次加密失败的字段名（逗号分隔，只有字段名，不含凭据）；卡片与设置页据此提示。</summary>
    public string SecretError = "";

    /// <summary>规范化后的游戏值；空 / 未知一律回落方舟。</summary>
    public static string NormalizeGame(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return GameArknights;
        string key = value.Trim().ToLowerInvariant();
        foreach (string game in GameValues)
            if (game == key) return game;
        return GameArknights;
    }

    /// <summary>旧字段归一化：只认 Bar，其余一律 Ring（迁移时用，保持历史行为）。</summary>
    public static string NormalizeMeterStyle(string value) =>
        string.Equals((value ?? "").Trim(), StyleBar, StringComparison.OrdinalIgnoreCase) ? StyleBar : StyleRing;

    /// <summary>第一级归一化：Bar / Ring / Compact；空或未知一律回落 Compact（旧默认观感）。</summary>
    public static string NormalizeDisplayKind(string value)
    {
        string key = (value ?? "").Trim().ToLowerInvariant();
        if (key == "bar") return KindBar;
        if (key == "ring") return KindRing;
        return KindCompact;
    }

    /// <summary>
    /// 第二级归一化：Square / Round / Segmented；空或未知一律回落 Segmented（旧默认观感）。
    /// 词表与中文标签都在 Contracts 的 CardShapes，账号卡不再自己维护一份（A3-01）。
    /// </summary>
    public static string NormalizeDisplayShape(string value) =>
        CardShapes.NormalizeExplicit(value, ShapeSegmented, "账号卡圆环形态");

    /// <summary>
    /// 旧 MeterStyle 迁移到两级模型：Bar → Bar，Ring → Compact（旧 Ring 画的就是紧凑圆环）。
    /// 只在 DisplayKind 缺失时迁移（有 DisplayKind 说明已是新模型），迁移后清空旧字段；
    /// 旧配置没有边角信息，统一按分段处理。
    /// </summary>
    public static void MigrateLegacyStyle(AccountExtras extras)
    {
        if (extras is null || !string.IsNullOrWhiteSpace(extras.DisplayKind)) return;
        string legacy = NormalizeMeterStyle(extras.MeterStyle);
        extras.DisplayKind = legacy == StyleBar ? KindBar : KindCompact;
        if (string.IsNullOrWhiteSpace(extras.DisplayShape)) extras.DisplayShape = ShapeSegmented;
        extras.MeterStyle = "";
    }

    public static readonly string[] GameValues =
    {
        GameArknights, GameEndfield, GameKuro, GameGenshin, GameStarRail, GameZenless
    };

    public static readonly string[] GameNames =
    {
        "明日方舟", "终末地", "鸣潮", "原神", "崩坏：星穹铁道", "绝区零"
    };

    public static string GameLabelOf(string game) => GameNames[Array.IndexOf(GameValues, NormalizeGame(game))];

    public static string GameOfLabel(string label)
    {
        int index = Array.IndexOf(GameNames, label ?? "");
        return index < 0 ? GameArknights : GameValues[index];
    }

    // ===== 两级显示设置的中文标签 / 值互换 =====
    public static readonly string[] KindLabels = { "进度条", "圆环", "紧凑圆环" };

    public static string KindLabelOf(string kind) => NormalizeDisplayKind(kind) switch
    {
        KindBar => "进度条",
        KindRing => "圆环",
        _ => "紧凑圆环"
    };

    public static string KindOfLabel(string label) => label switch
    {
        "进度条" => KindBar,
        "圆环" => KindRing,
        _ => KindCompact
    };

}

/// <summary>
/// 游戏账号状态卡（方舟 / 终末地 / 鸣潮 / 原神 / 星铁 / 绝区零）：一次只显示一个游戏，
/// 数据项与样式都可配置。全部只读查询；不实现签到、抽卡、战斗等任何写接口，凭据只存本机。
/// </summary>
public sealed class AccountCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection,
                                  ICardSelfTest, ICardSummary
{
    public const string SettingsKey = "account";

    /// <summary>数据项清单：游戏 + 行键 + 设置页显示名。Kuro/米哈游的行键与 provider 里的 Key 一一对应。</summary>
    internal static readonly (string Game, string Key, string Label)[] ItemCatalog =
    {
        (AccountExtras.GameArknights, "ap", "理智"),
        (AccountExtras.GameArknights, "daily", "每日任务"),
        (AccountExtras.GameArknights, "weekly", "每周任务"),
        (AccountExtras.GameArknights, "campaign", "剿灭周奖励"),
        (AccountExtras.GameArknights, "recruit", "公招"),
        (AccountExtras.GameArknights, "chars", "干员与六星"),
        (AccountExtras.GameEndfield, "stamina", "理智"),
        (AccountExtras.GameEndfield, "daily", "每日活跃"),
        (AccountExtras.GameEndfield, "weekly", "每周任务"),
        (AccountExtras.GameEndfield, "bp", "通行证等级"),
        (AccountExtras.GameEndfield, "seek", "蚀像寻遗"),
        (AccountExtras.GameEndfield, "domain", "地区"),
        (AccountExtras.GameEndfield, "chars", "干员 / 武器 / 密档"),
        (AccountExtras.GameKuro, "energy", "结晶波片"),
        (AccountExtras.GameKuro, "store", "结晶单质"),
        (AccountExtras.GameKuro, "weekly", "周本收取"),
        (AccountExtras.GameKuro, "active", "活跃天数"),
        (AccountExtras.GameKuro, "roles", "角色数"),
        (AccountExtras.GameKuro, "achievement", "成就数"),
        (AccountExtras.GameGenshin, "resin", "原粹树脂"),
        (AccountExtras.GameGenshin, "commission", "每日委托"),
        (AccountExtras.GameGenshin, "resin_full", "树脂回满"),
        (AccountExtras.GameGenshin, "avatars", "角色数")
    };

    public override string Kind => "account";
    public override string DisplayName => "游戏账号状态";
    public override string Icon => Icons.Game;
    public override int Order => 40;
    public override bool NeedsMouseInput => true;

    public override FrameworkElement CreateContent(CardRenderContext context)
        => new AccountView(context.Settings, context.Config, context.Host);

    /// <summary>
    /// A5-02：应用设置会换掉整棵设置树，但内容签名没变时宿主只调这里、不重建控件。
    /// 视图必须跟着换成宿主当前这棵树，否则运行期写回的 salt（401 自动续期）与首次解析到的
    /// uid 会落在已脱离树的旧 CardSettings 上，下次保存被整份覆盖 —— 表现为每次启动都要
    /// 重走一次 401 续期与绑定查询。
    ///
    /// 这里只换引用、不重建控件：签名相等说明 Game / DisplayKind 等影响布局的字段没变，
    /// 样式与几何在创建期已固化（本卡不实现 ICardStyleAware，换肤由宿主重建处理）；
    /// 重建反而会打断正在进行的一次刷新，并把已取到的数据再请求一遍。
    /// </summary>
    public override void UpdateContent(FrameworkElement content, CardRenderContext context)
    {
        if (content is not AccountView view || context is null) return;
        view.Refresh(context.Settings,
            context.Config ?? (context.Host is null ? null : context.Host.Config),
            context.Host);
    }

    public void InitializeCard(CardSettings config)
    {
        if (config is null) return;
        AccountExtras extras = config.ExtrasAs<AccountExtras>(SettingsKey);
        extras.Cred = (extras.Cred ?? "").Trim();
        extras.Salt = (extras.Salt ?? "").Trim();
        extras.Uid = (extras.Uid ?? "").Trim();
        extras.Game = AccountExtras.NormalizeGame(extras.Game);
        extras.MeterStyle = (extras.MeterStyle ?? "").Trim();
        extras.DisplayKind = (extras.DisplayKind ?? "").Trim();
        extras.DisplayShape = (extras.DisplayShape ?? "").Trim();
        AccountExtras.MigrateLegacyStyle(extras);
        extras.DisplayKind = AccountExtras.NormalizeDisplayKind(extras.DisplayKind);
        extras.DisplayShape = AccountExtras.NormalizeDisplayShape(extras.DisplayShape);
        extras.Items = AccountRows.Normalize(extras.Items);
        extras.KuroToken = (extras.KuroToken ?? "").Trim();
        extras.KuroRoleId = (extras.KuroRoleId ?? "").Trim();
        extras.KuroServerId = (extras.KuroServerId ?? "").Trim();
        extras.KuroDevCode = (extras.KuroDevCode ?? "").Trim();
        extras.MiCookie = (extras.MiCookie ?? "").Trim();
        extras.MiRoleId = (extras.MiRoleId ?? "").Trim();
        extras.MiServer = (extras.MiServer ?? "").Trim();
        extras.MiAppVersion = (extras.MiAppVersion ?? "").Trim();
        extras.SecretError = (extras.SecretError ?? "").Trim();
        // 旧明文配置在这里一次性迁移成 DPAPI 保护串；加密失败会清空字段并留下可见记录（绝不写明文）。
        AccountSecrets.Migrate(extras);
        config.SetExtras(SettingsKey, extras);
    }

    // ==================== 设置编辑器 ====================

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        AccountExtras extras = config.ExtrasAs<AccountExtras>(SettingsKey);
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var retry = new CardButton("立即重试账号数据");
        retry.ApplyStyle(settings?.Style, settings?.Overlay?.CornerRadius ?? 10);
        var retryState = Hint("重试使用展示卡已保存的凭据；修改凭据后请先保存。");
        retry.Click += (sender, e) => retryState.Text = CardSourceState.RequestRetry(config?.Id)
            ? "已请求刷新账号数据，请查看卡片状态。" : "展示卡当前未运行或正在刷新，请显示卡片后稍候再试。";
        panel.Children.Add(retry);
        panel.Children.Add(retryState);

        void Commit()
        {
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        }

        // 先说怎么用，再说字段：普通玩家只需要「选游戏 → 导入/扫码 → 看数据」。
        panel.Children.Add(Hint("用法：选游戏 → 从剪贴板导入或扫码 → 只读显示。\n"
                                + "方舟 / 终末地：点「扫码登录」用森空岛 App 扫一下。\n"
                                + "鸣潮：在库街区网页登录后复制登录信息，点「从剪贴板导入凭据」。\n"
                                + "原神 / 星铁 / 绝区零：在米游社网页登录后复制 Cookie，点「从剪贴板导入凭据」。"));

        // ---------- 便捷导入：粘贴一次凭据（只解析 + 只读角色列表，不发游戏数据请求） ----------
        var importButton = new Button
        {
            Content = "从剪贴板导入凭据",
            Padding = new Thickness(10, 3, 10, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 6, 0)
        };
        var openLoginButton = new Button
        {
            Content = "打开登录页",
            Padding = new Thickness(10, 3, 10, 3),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        buttonRow.Children.Add(importButton);
        buttonRow.Children.Add(openLoginButton);
        var importState = Hint("粘贴从网页或工具里复制的登录信息，会自动识别并加密保存；只填识别出的字段。");
        var browserState = Hint("登录页打开后 120 秒内自动识别剪贴板。" + BrowserLoginHelper.PrivacyNote);
        var roleHost = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        panel.Children.Add(buttonRow);
        panel.Children.Add(importState);
        panel.Children.Add(browserState);
        panel.Children.Add(roleHost);

        var gameSelect = new CardSelect("显示游戏", AccountExtras.GameNames) { Margin = new Thickness(0, 0, 0, 6) };
        gameSelect.SelectedItem = AccountExtras.GameLabelOf(extras.Game);
        gameSelect.ApplyStyle(settings is null ? null : settings.Style,
                              settings is null || settings.Overlay is null ? 8 : settings.Overlay.CornerRadius);

        var kindSelect = new CardSelect("显示样式", AccountExtras.KindLabels) { Margin = new Thickness(0, 0, 0, 6) };
        kindSelect.SelectedItem = AccountExtras.KindLabelOf(extras.DisplayKind);
        kindSelect.ApplyStyle(settings is null ? null : settings.Style,
                              settings is null || settings.Overlay is null ? 8 : settings.Overlay.CornerRadius);

        var shapeSelect = new CardSelect("圆环形态", CardShapes.Labels) { Margin = new Thickness(0, 0, 0, 2) };
        shapeSelect.SelectedItem = CardShapes.LabelOf(extras.DisplayShape);
        shapeSelect.Label = AccountExtras.NormalizeDisplayKind(extras.DisplayKind) == AccountExtras.KindBar
            ? "进度条形态" : "圆环形态";
        shapeSelect.ApplyStyle(settings is null ? null : settings.Style,
                               settings is null || settings.Overlay is null ? 8 : settings.Overlay.CornerRadius);

        panel.Children.Add(gameSelect);
        panel.Children.Add(kindSelect);
        panel.Children.Add(shapeSelect);

        // ---------- 数据项：随游戏重建 ----------
        var itemsTitle = Label("数据项");
        var itemsHost = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(itemsTitle);
        panel.Children.Add(itemsHost);

        void RebuildItems()
        {
            itemsHost.Children.Clear();
            string game = AccountExtras.NormalizeGame(extras.Game);
            if (game == AccountExtras.GameStarRail || game == AccountExtras.GameZenless)
            {
                itemsHost.Children.Add(Hint("该游戏的便笺字段名尚未核实；数据项在接口返回后自动出现，这里留空即显示全部。"));
                return;
            }

            var wrap = new WrapPanel();
            foreach ((string itemGame, string key, string label) in ItemCatalog)
            {
                if (itemGame != game) continue;
                var check = new CheckBox
                {
                    Content = label,
                    Margin = new Thickness(0, 1, 14, 1),
                    IsChecked = IsItemChecked(extras.Items, game, key)
                };
                string itemKey = key;
                check.Checked += (s, e) => { ApplyItemToggle(itemKey, true); };
                check.Unchecked += (s, e) => { ApplyItemToggle(itemKey, false); };
                wrap.Children.Add(check);
            }
            itemsHost.Children.Add(wrap);
        }

        void ApplyItemToggle(string key, bool on)
        {
            extras.Items = ToggleItem(extras.Items, AccountExtras.NormalizeGame(extras.Game), key, on);
            Commit();
        }

        // ---------- 登录与绑定：随游戏重建 ----------
        var credHost = new StackPanel();
        panel.Children.Add(Label("登录与绑定"));
        panel.Children.Add(credHost);

        void RebuildCredentials()
        {
            credHost.Children.Clear();
            if (!string.IsNullOrWhiteSpace(extras.SecretError))
                credHost.Children.Add(Hint("上次加密失败已清空的字段：" + extras.SecretError + "（明文不会保存，请重新填写）"));
            string game = AccountExtras.NormalizeGame(extras.Game);
            credHost.Children.Add(Hint(CredentialHintFor(game)));
            if (game == AccountExtras.GameArknights || game == AccountExtras.GameEndfield)
                BuildSklandCredentials(credHost, extras, settings, Commit);
            else if (game == AccountExtras.GameKuro)
                BuildKuroCredentials(credHost, extras, Commit);
            else
                BuildMiHoYoCredentials(credHost, extras, Commit);
        }

        DispatcherTimer clipboardTimer = null;
        AccountClipboardWatch clipboardWatch = null;
        bool clipboardWarned;

        gameSelect.SelectionChanged += label =>
        {
            extras.Game = AccountExtras.GameOfLabel(label);
            Commit();
            RebuildItems();
            RebuildCredentials();
            UpdateLoginButton();
        };
        kindSelect.SelectionChanged += label =>
        {
            extras.DisplayKind = AccountExtras.KindOfLabel(label);
            // 二级联动：进度条用「进度条形态」，圆环 / 紧凑圆环用「圆环形态」。
            shapeSelect.Label = extras.DisplayKind == AccountExtras.KindBar ? "进度条形态" : "圆环形态";
            Commit();
        };
        shapeSelect.SelectionChanged += label =>
        {
            extras.DisplayShape = CardShapes.NormalizeExplicit(label, AccountExtras.ShapeSegmented, "账号卡圆环形态");
            Commit();
        };

        RebuildItems();
        RebuildCredentials();

        // ---------- 网页登录页 + 剪贴板自动识别（只存在于本次编辑期间） ----------
        void StopClipboardWatch()
        {
            if (clipboardTimer is null) return;
            clipboardTimer.Stop();
            clipboardTimer = null;
            clipboardWatch = null;
        }

        void UpdateLoginButton()
        {
            bool supported = BrowserLoginHelper.Supports(extras.Game);
            openLoginButton.Visibility = supported ? Visibility.Visible : Visibility.Collapsed;
            if (!supported)
            {
                StopClipboardWatch();
                return;
            }
            openLoginButton.Content = AccountExtras.NormalizeGame(extras.Game) == AccountExtras.GameKuro
                ? "打开库街区登录页" : "打开米游社登录页";
        }

        void TryDetectClipboard()
        {
            string text;
            try
            {
                if (!Clipboard.ContainsText()) return;
                text = Clipboard.GetText();
            }
            catch (Exception ex)
            {
                // 剪贴板忙 / 无权是良性失败：只记一次日志，不打断设置，也不弹窗。
                if (!clipboardWarned)
                {
                    clipboardWarned = true;
                    Log.Warn("账号卡：自动识别读剪贴板失败（可能被占用或无权限）: " + ex.Message);
                }
                return;
            }
            if (string.IsNullOrWhiteSpace(text)) return;

            AccountImportResult parsed = AccountImportParser.Parse(text);
            if (parsed.Error.Length > 0) return;
            string game = AccountExtras.NormalizeGame(extras.Game);
            AccountImportResult filtered = AccountImportParser.FilterForGame(parsed, game);
            if (!AccountImportRules.HasPlatformCredential(filtered, game)) return;

            // 已有凭据时不自动覆盖：只提示用户手动替换。
            if (!AccountImportRules.CanAutoApply(game, extras))
            {
                StopClipboardWatch();
                browserState.Text = "检测到新的登录信息；已有凭据，点「从剪贴板导入凭据」手动替换（不会自动覆盖）。"
                                    + BrowserLoginHelper.PrivacyNote;
                return;
            }

            AccountImportApplied applied = AccountImportParser.Apply(filtered, extras);
            if (applied.Failed.Count > 0)
            {
                StopClipboardWatch();
                browserState.Text = "检测到登录信息，但加密失败未保存（详见日志）。";
                Log.Error("账号卡：自动识别到凭据但加密失败，未写入：" + string.Join("、", applied.Failed));
                return;
            }

            StopClipboardWatch();
            Commit();
            RebuildCredentials();
            importState.Text = "已从剪贴板自动导入：" + string.Join(" / ", filtered.Recognized);
            browserState.Text = "已自动导入并加密保存。" + BrowserLoginHelper.PrivacyNote;
            if (game == AccountExtras.GameKuro)
                _ = LoadKuroRolesAsync(filtered.KuroToken, filtered.KuroDevCode);
        }

        void StartClipboardWatch()
        {
            StopClipboardWatch();
            clipboardWarned = false;
            clipboardWatch = new AccountClipboardWatch();
            browserState.Text = "已打开登录页：登录后复制网页里的登录信息（网络请求 / Cookie），回到这里会在 120 秒内自动识别。"
                                + BrowserLoginHelper.PrivacyNote;
            clipboardTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            clipboardTimer.Tick += (s, e) =>
            {
                if (clipboardWatch is null) return;
                if (clipboardWatch.Tick())
                {
                    StopClipboardWatch();
                    browserState.Text = "自动识别已结束；可以点「从剪贴板导入凭据」手动导入。";
                    return;
                }
                browserState.Text = $"自动识别中（剩余 {clipboardWatch.SecondsLeft} 秒）：登录后复制登录信息。"
                                    + BrowserLoginHelper.PrivacyNote;
                TryDetectClipboard();
            };
            clipboardTimer.Start();
        }

        openLoginButton.Click += (s, e) =>
        {
            if (!BrowserLoginHelper.TryOpen(extras.Game, out string error))
            {
                browserState.Text = error;
                return;
            }
            StartClipboardWatch();
        };

        // 设置页关闭 / 切换卡片时立即停掉监听，timer 不常驻。
        panel.Unloaded += (s, e) => StopClipboardWatch();
        UpdateLoginButton();

        importButton.Click += async (s, e) =>
        {
            StopClipboardWatch();
            try
            {
                await ImportFromClipboardAsync();
            }
            catch (Exception ex)
            {
                importState.Text = "导入失败：" + ex.Message;
                Log.Warn("账号卡：导入凭据异常: " + ex.Message);
            }
        };

        async Task ImportFromClipboardAsync()
        {
            string text;
            try
            {
                text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
            }
            catch (Exception ex)
            {
                importState.Text = "读剪贴板失败（可能被其它程序占用）：" + ex.Message;
                Log.Warn("账号卡：读剪贴板失败: " + ex.Message);
                return;
            }
            if (string.IsNullOrWhiteSpace(text)) { importState.Text = "剪贴板为空"; return; }

            AccountImportResult parsed = AccountImportParser.Parse(text);
            if (!string.IsNullOrEmpty(parsed.Error)) { importState.Text = parsed.Error; return; }

            AccountImportApplied applied = AccountImportParser.Apply(parsed, extras);
            if (applied.Failed.Count > 0)
            {
                importState.Text = "加密失败，未写入：" + string.Join("、", applied.Failed) + "（明文不会保存，详见日志）";
                Log.Error("账号卡：导入凭据加密失败，未写入：" + string.Join("、", applied.Failed));
                return;
            }

            Commit();
            RebuildCredentials();
            string summary = "识别到：" + string.Join(" / ", parsed.Recognized);
            importState.Text = summary;

            // 只有识别到库洛 token 才去查角色列表；这一步只读，不请求游戏数据。
            if (parsed.KuroToken.Length == 0) return;
            importState.Text = summary + "；正在读取鸣潮角色…";
            await LoadKuroRolesAsync(parsed.KuroToken, parsed.KuroDevCode);
        }

        async Task LoadKuroRolesAsync(string tokenPlain, string devCode)
        {
            roleHost.Children.Clear();
            (List<KuroRole> roles, string error) = await KuroProvider.FindRolesAsync(tokenPlain, devCode, CancellationToken.None);
            if (roles is null)
            {
                importState.Text += "；库洛角色列表失败：" + error;
                Log.Warn("账号卡：库洛角色列表失败: " + error);
                return;
            }
            if (roles.Count == 0)
            {
                importState.Text += "；这个账号没有绑定鸣潮角色";
                return;
            }
            if (roles.Count == 1)
            {
                KuroRole only = roles[0];
                bool hasRole = !string.IsNullOrWhiteSpace(extras.KuroRoleId)
                               || !string.IsNullOrWhiteSpace(extras.KuroServerId);
                if (hasRole)
                {
                    importState.Text += $"；识别到角色 {only.RoleName}（{only.ServerName}），当前已绑定，未覆盖";
                    return;
                }
                extras.KuroRoleId = only.RoleId;
                extras.KuroServerId = only.ServerId;
                Commit();
                RebuildCredentials();
                importState.Text += $"；已填入鸣潮角色 {only.RoleName}（{only.ServerName}）";
                return;
            }

            importState.Text += $"；库洛角色 {roles.Count} 个，请选择";
            foreach (KuroRole role in roles)
            {
                var pick = new Button
                {
                    Content = role.RoleName + " · " + role.ServerName + " · Lv." + role.Level,
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 2, 0, 2),
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                KuroRole captured = role;
                pick.Click += (s, e) =>
                {
                    extras.KuroRoleId = captured.RoleId;
                    extras.KuroServerId = captured.ServerId;
                    Commit();
                    roleHost.Children.Clear();
                    RebuildCredentials();
                    importState.Text = $"已选择鸣潮角色 {captured.RoleName}（{captured.ServerName}）";
                };
                roleHost.Children.Add(pick);
            }
        }

        return panel;
    }

    // 森空岛：扫码登录 + cred/salt/UID。cred/salt 只接受新明文，保存前 DPAPI 加密，输入框不回显。
    static void BuildSklandCredentials(StackPanel host, AccountExtras extras, Settings settings, Action commit)
    {
        var loginState = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Opacity = 0.6 };
        var scan = new Button { Content = "扫码登录", Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left };
        var loginRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
        loginRow.Children.Add(scan);
        loginRow.Children.Add(loginState);
        host.Children.Add(loginRow);

        var cred = SecretEditor(host, "登录凭据（高级）", () => extras.Cred,
            stored => { extras.Cred = stored; AccountSecrets.ClearFailure(extras, AccountSecrets.CredField); }, commit);
        var salt = SecretEditor(host, "登录密钥（高级）", () => extras.Salt,
            stored => { extras.Salt = stored; AccountSecrets.ClearFailure(extras, AccountSecrets.SaltField); }, commit);

        var uid = new TextBox { Text = extras.Uid ?? "", Width = 160 };
        host.Children.Add(Label("角色 UID（可留空自动识别）"));
        host.Children.Add(uid);
        host.Children.Add(Hint("高级：手动填登录凭据与登录密钥；已保存的内容不会回显，输入新值并离开输入框才会加密保存。"));
        uid.TextChanged += (s, e) =>
        {
            extras.Uid = (uid.Text ?? "").Trim();
            commit();
        };

        scan.Click += (s, e) =>
        {
            var dialog = new QrLoginDialog(Window.GetWindow(host), settings?.Style);
            if (dialog.ShowDialog() != true)
            {
                // A5-08：扫码窗超时 / 失败会自动关窗并留下结论，这里要显示出来，
                // 否则用户只会看到「已取消」，误以为是自己误触关掉的。
                loginState.Text = string.IsNullOrEmpty(dialog.Conclusion) ? "已取消" : dialog.Conclusion;
                return;
            }
            string credStored = AccountSecrets.ProtectPlain(dialog.Cred);
            string saltStored = AccountSecrets.ProtectPlain(dialog.Salt);
            if (credStored.Length == 0 || saltStored.Length == 0)
            {
                loginState.Text = "凭据加密失败，未保存（见日志）";
                Log.Error("账号卡：扫码登录凭据加密失败，未保存（未写明文）");
                return;
            }
            extras.Cred = credStored;
            extras.Salt = saltStored;
            AccountSecrets.ClearFailure(extras, AccountSecrets.CredField);
            AccountSecrets.ClearFailure(extras, AccountSecrets.SaltField);
            cred.Refresh();
            salt.Refresh();
            commit();
            loginState.Text = "登录成功，凭据已加密保存";
        };
    }

    // 鸣潮：库街区 token（DPAPI）+ 角色 / devCode（非敏感，正常回显）。
    static void BuildKuroCredentials(StackPanel host, AccountExtras extras, Action commit)
    {
        SecretEditor(host, "登录凭据（token，高级）", () => extras.KuroToken,
            stored => { extras.KuroToken = stored; AccountSecrets.ClearFailure(extras, AccountSecrets.KuroTokenField); }, commit);

        var roleId = Field(extras.KuroRoleId);
        var serverId = Field(extras.KuroServerId);
        var devCode = Field(extras.KuroDevCode);
        host.Children.Add(Label("角色"));
        host.Children.Add(roleId);
        host.Children.Add(Label("区服"));
        host.Children.Add(serverId);
        host.Children.Add(Label("设备码（高级，通常留空）"));
        host.Children.Add(devCode);
        host.Children.Add(Hint("在库街区网页登录后复制登录信息，点上面「从剪贴板导入凭据」；导入后会自动读取角色，多角色会让你选。"));

        void Sync()
        {
            extras.KuroRoleId = (roleId.Text ?? "").Trim();
            extras.KuroServerId = (serverId.Text ?? "").Trim();
            extras.KuroDevCode = (devCode.Text ?? "").Trim();
            commit();
        }

        roleId.TextChanged += (s, e) => Sync();
        serverId.TextChanged += (s, e) => Sync();
        devCode.TextChanged += (s, e) => Sync();
    }

    // 米哈游：Cookie（DPAPI，多行）+ role_id / server / DS2 版本号。
    static void BuildMiHoYoCredentials(StackPanel host, AccountExtras extras, Action commit)
    {
        SecretEditor(host, "网页登录 Cookie（高级）", () => extras.MiCookie,
            stored => { extras.MiCookie = stored; AccountSecrets.ClearFailure(extras, AccountSecrets.MiCookieField); },
            commit, multiline: true);

        var roleId = Field(extras.MiRoleId);
        var server = Field(extras.MiServer);
        var appVersion = Field(extras.MiAppVersion);
        host.Children.Add(Label("角色 UID"));
        host.Children.Add(roleId);
        host.Children.Add(Label("区服"));
        host.Children.Add(server);
        host.Children.Add(Label("接口版本（高级，通常不用改）"));
        host.Children.Add(appVersion);
        host.Children.Add(Hint("在米游社网页登录后复制 Cookie，点上面「从剪贴板导入凭据」；角色 UID 与区服需要填写。"));

        void Sync()
        {
            extras.MiRoleId = (roleId.Text ?? "").Trim();
            extras.MiServer = (server.Text ?? "").Trim();
            extras.MiAppVersion = (appVersion.Text ?? "").Trim();
            commit();
        }

        roleId.TextChanged += (s, e) => Sync();
        server.TextChanged += (s, e) => Sync();
        appVersion.TextChanged += (s, e) => Sync();
    }

    /// <summary>
    /// 凭据输入框：永不回显已保存值；只有用户输入新明文并离开输入框时才加密保存。
    /// 加密失败只提示、不落盘（绝不把明文写回 Extras）。
    /// </summary>
    static (TextBox Box, TextBlock State, Action Refresh) SecretEditor(
        StackPanel host, string label, Func<string> getStored, Action<string> saveStored, Action commit,
        bool multiline = false)
    {
        host.Children.Add(Label(label));
        var box = new TextBox
        {
            Margin = new Thickness(0, 0, 0, 2),
            ToolTip = "已保存的凭据不会回显；输入新值并离开输入框后加密保存。"
        };
        if (multiline)
        {
            box.MinHeight = 54;
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        var state = Hint("");
        host.Children.Add(box);
        host.Children.Add(state);

        void Refresh() => state.Text = AccountSecrets.SaveStateHint(getStored(), label);

        box.LostFocus += (s, e) =>
        {
            string text = (box.Text ?? "").Trim();
            if (text.Length == 0) return;
            string stored = AccountSecrets.ProtectPlain(text);
            if (stored.Length == 0)
            {
                state.Text = label + "加密失败，未保存（明文不会写盘，详见日志）";
                Log.Error("账号卡：" + label + "加密失败，新值未保存（未写明文）");
                return;
            }
            saveStored(stored);
            box.Text = "";
            Refresh();
            commit();
        };

        Refresh();
        return (box, state, Refresh);
    }

    static TextBox Field(string text) => new()
    {
        Text = text ?? "",
        Margin = new Thickness(0, 0, 0, 6)
    };

    static TextBlock Hint(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Opacity = 0.55,
        FontSize = 11,
        Margin = new Thickness(0, 0, 0, 6)
    };

    static TextBlock Label(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 4, 0, 2),
        Opacity = 0.7
    };

    // ==================== 数据项选择 ====================

    /// <summary>该游戏的全部数据项键（按 ItemCatalog 顺序）。</summary>
    internal static List<string> GameKeys(string game)
    {
        var keys = new List<string>();
        foreach (var item in ItemCatalog)
            if (item.Game == game) keys.Add(item.Key);
        return keys;
    }

    /// <summary>Items 为空表示「全部」；复选框据此判断初始勾选状态。</summary>
    internal static bool IsItemChecked(string items, string game, string key)
    {
        if (string.IsNullOrWhiteSpace(items)) return true;
        foreach (string part in items.Split(','))
            if (string.Equals(part.Trim(), key, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>勾选 / 取消一个数据项；结果按该游戏的固定顺序输出，全选时规范成空串。</summary>
    internal static string ToggleItem(string items, string game, string key, bool on)
    {
        List<string> all = GameKeys(game);
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(items))
        {
            foreach (string item in all) selected.Add(item);
        }
        else
        {
            foreach (string part in items.Split(','))
                if (!string.IsNullOrWhiteSpace(part)) selected.Add(part.Trim());
        }

        if (on) selected.Add(key);
        else selected.Remove(key);

        var ordered = new List<string>();
        foreach (string item in all)
            if (selected.Contains(item)) ordered.Add(item);

        if (ordered.Count == all.Count) return "";
        if (ordered.Count == 0) return "-";
        return string.Join(",", ordered);
    }

    public string Validate(CardSettings config) => null;

    public string Summary(CardSettings config)
    {
        AccountExtras extras = config is null ? new AccountExtras() : config.ExtrasAs<AccountExtras>(SettingsKey);
        return AccountExtras.GameLabelOf(extras.Game);
    }

    /// <summary>每个游戏的绑定路径说明：只说玩家该做什么，cred / salt / token 等术语收进「高级」。</summary>
    internal static string CredentialHintFor(string game)
    {
        switch (AccountExtras.NormalizeGame(game))
        {
            case AccountExtras.GameArknights:
            case AccountExtras.GameEndfield:
                return "推荐点上面「扫码登录」；也可以在网页登录后复制登录信息，点「从剪贴板导入凭据」。";
            case AccountExtras.GameKuro:
                return "在库街区网页登录后复制登录信息，点「从剪贴板导入凭据」，会自动读取角色；多角色会让你选。";
            default:
                return "在米游社网页登录后复制 Cookie，点「从剪贴板导入凭据」；角色 UID 与区服需要填写。";
        }
    }

    // ==================== 自检（离线样例，不联网） ====================

    public string RunSelfTest()
    {
        try
        {
            // 命名：不再自称“森空岛”，统一叫“游戏账号状态”。
            var namingCard = new CardSettings { Kind = "account" };
            new AccountCard().InitializeCard(namingCard);
            AccountCard namingModule = new();
            if (namingModule.DisplayName != "游戏账号状态") return "账号卡：显示名仍是旧称呼";
            if (namingModule.Summary(namingCard) != "明日方舟") return "账号卡：摘要没有显示当前游戏";
            if (!AccountCard.CredentialHintFor(AccountExtras.GameKuro).Contains("库街区"))
                return "账号卡：鸣潮绑定说明没有指向库街区";

            // 设置归一化：游戏 / 样式 / 数据项。
            if (AccountExtras.NormalizeGame(" ENDFIELD ") != AccountExtras.GameEndfield) return "账号卡：游戏归一化失败";
            if (AccountExtras.NormalizeGame("kuro") != AccountExtras.GameKuro) return "账号卡：鸣潮游戏值归一化失败";
            if (AccountExtras.NormalizeGame("hsr") != AccountExtras.GameStarRail) return "账号卡：星铁游戏值归一化失败";
            if (AccountExtras.NormalizeGame("unknown") != AccountExtras.GameArknights) return "账号卡：未知游戏没有回落方舟";
            // 两级显示模型：新值归一化、非法回落、旧 MeterStyle 迁移。
            if (AccountExtras.NormalizeDisplayKind("bar") != AccountExtras.KindBar) return "账号卡：显示形态归一化失败（Bar）";
            if (AccountExtras.NormalizeDisplayKind("RING") != AccountExtras.KindRing) return "账号卡：显示形态归一化失败（Ring）";
            if (AccountExtras.NormalizeDisplayKind("nope") != AccountExtras.KindCompact) return "账号卡：未知显示形态没有回落到紧凑圆环";
            if (AccountExtras.NormalizeDisplayShape("round") != AccountExtras.ShapeRound) return "账号卡：边角形态归一化失败（圆角）";
            if (AccountExtras.NormalizeDisplayShape("nope") != AccountExtras.ShapeSegmented) return "账号卡：未知边角形态没有回落到分段";
            if (AccountExtras.KindLabelOf(AccountExtras.KindCompact) != "紧凑圆环") return "账号卡：紧凑圆环标签映射失败";
            if (AccountExtras.KindOfLabel("紧凑圆环") != AccountExtras.KindCompact) return "账号卡：紧凑圆环标签反查失败";
            if (CardShapes.LabelOf(AccountExtras.ShapeSquare) != "直角") return "账号卡：直角标签映射失败";
            if (!CardShapes.TryNormalize("分段", out string segmentedLabel) || segmentedLabel != AccountExtras.ShapeSegmented)
                return "账号卡：分段标签反查失败";

            var legacyBar = new AccountExtras { MeterStyle = "Bar", DisplayKind = "", DisplayShape = "" };
            AccountExtras.MigrateLegacyStyle(legacyBar);
            if (legacyBar.DisplayKind != AccountExtras.KindBar || legacyBar.DisplayShape != AccountExtras.ShapeSegmented)
                return "账号卡：旧 Bar 没有迁移到 进度条 + 分段";
            if (legacyBar.MeterStyle.Length != 0) return "账号卡：迁移后旧 MeterStyle 没有清空";

            var legacyRing = new AccountExtras { MeterStyle = "Ring", DisplayKind = "", DisplayShape = "" };
            AccountExtras.MigrateLegacyStyle(legacyRing);
            if (legacyRing.DisplayKind != AccountExtras.KindCompact)
                return "账号卡：旧 Ring 没有迁移到紧凑圆环";

            var newModel = new AccountExtras
            {
                DisplayKind = AccountExtras.KindRing,
                DisplayShape = AccountExtras.ShapeRound,
                MeterStyle = "Bar"
            };
            AccountExtras.MigrateLegacyStyle(newModel);
            if (newModel.DisplayKind != AccountExtras.KindRing || newModel.DisplayShape != AccountExtras.ShapeRound)
                return "账号卡：已是新模型时旧 MeterStyle 覆盖了新设置";
            if (AccountRows.Normalize(" AP,weekly ,AP ") != "ap,weekly") return "账号卡：数据项归一化失败";

            // 凭据 DPAPI：往返 / 幂等 / 明文迁移一次 / 明文拒绝 / 失败路径清空且日志不含明文。
            if (!SecretStore.TryProtect("selftest-secret-123", out string protectedSecret))
                return "账号卡：DPAPI 加密失败（自检环境不可用）";
            if (!SecretStore.IsProtected(protectedSecret)) return "账号卡：DPAPI 密文缺少保护前缀";
            if (!SecretStore.TryUnprotect(protectedSecret, out string secretRoundTrip)
                || secretRoundTrip != "selftest-secret-123")
                return "账号卡：DPAPI 往返失败";
            if (AccountSecrets.ProtectPlain(protectedSecret) != protectedSecret)
                return "账号卡：保护串被二次加密（应幂等）";

            AccountSecret resolved = AccountSecrets.ResolveSecret(protectedSecret, "测试凭据");
            if (!resolved.Usable || resolved.Plain != "selftest-secret-123")
                return "账号卡：provider 拿不到解密后的凭据";
            AccountSecret broken = AccountSecrets.ResolveSecret("dpapi:not-base64", "测试凭据");
            if (broken.Usable || broken.Error.Length == 0) return "账号卡：解密失败没有变成不可用状态";
            if (broken.Error.Contains("dpapi:not-base64")) return "账号卡：解密失败信息含密文";
            AccountSecret plainRejected = AccountSecrets.ResolveSecret("selftest-plain-value", "测试凭据");
            if (plainRejected.Usable) return "账号卡：明文凭据仍可用于请求";
            if (plainRejected.Error.Contains("selftest-plain-value")) return "账号卡：明文拒绝信息含凭据内容";

            var secretCard = new CardSettings { Kind = "account" };
            secretCard.SetExtras(AccountCard.SettingsKey, new AccountExtras
            {
                Cred = "selftest-cred-42",
                Salt = "selftest-salt-42",
                KuroToken = "selftest-kuro-42",
                MiCookie = "selftest-mi-42"
            });
            new AccountCard().InitializeCard(secretCard);
            AccountExtras migratedSecrets = secretCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
            if (!SecretStore.IsProtected(migratedSecrets.Cred) || !SecretStore.IsProtected(migratedSecrets.Salt)
                || !SecretStore.IsProtected(migratedSecrets.KuroToken) || !SecretStore.IsProtected(migratedSecrets.MiCookie))
                return "账号卡：明文凭据没有迁移成 DPAPI 保护串";
            if (!SecretStore.TryUnprotect(migratedSecrets.Cred, out string migratedCred)
                || migratedCred != "selftest-cred-42")
                return "账号卡：迁移后的凭据解不出原值";
            string credFingerprint = migratedSecrets.Cred;
            new AccountCard().InitializeCard(secretCard);
            if (secretCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey).Cred != credFingerprint)
                return "账号卡：保护串被二次加密（迁移不幂等）";

            bool simulateBefore = AccountSecrets.SimulateFailureForTest;
            try
            {
                AccountSecrets.SimulateFailureForTest = true;
                var failExtras = new AccountExtras { Cred = "SELFTEST-PLAINTEXT-MUST-NOT-LEAK" };
                SecretMigrationReport failReport = AccountSecrets.Migrate(failExtras);
                if (failExtras.Cred.Length != 0) return "账号卡：加密失败时没有清空明文凭据";
                if (failReport.Failed != 1 || !failReport.Summary.Contains("Cred"))
                    return "账号卡：加密失败报告没有字段名";
                if (failReport.Summary.Contains("SELFTEST-PLAINTEXT-MUST-NOT-LEAK"))
                    return "账号卡：迁移日志含明文";
                if (failExtras.SecretError.IndexOf("Cred", StringComparison.Ordinal) < 0)
                    return "账号卡：加密失败没有留在 SecretError 里";
            }
            finally
            {
                AccountSecrets.SimulateFailureForTest = simulateBefore;
            }

            // 便捷导入：5 种形态（cURL / Cookie 头 / 裸 Cookie / JSON / token 头）+ 续行与引号。
            const string curlCmd = """
                curl "https://zonai.skland.com/api/v1/game/player/info" ^
                 -H "Cookie: ltoken_v2=selftest-ltoken; ltuid_v2=123456; account_id=654321" ^
                 -H "token: eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJzZWxmdGVzdCJ9.signature-abcdefghijklmnop"
                """;
            AccountImportResult curlParsed = AccountImportParser.Parse(curlCmd);
            if (curlParsed.Error.Length > 0) return "账号卡：cURL ^ 续行形态解析失败: " + curlParsed.Error;
            if (!curlParsed.MiCookieKeys.Contains("ltoken_v2") || !curlParsed.MiCookieKeys.Contains("ltuid_v2")
                || !curlParsed.MiCookieKeys.Contains("account_id"))
                return "账号卡：Cookie 字段映射失败";
            if (curlParsed.MiCookie.IndexOf("ltoken_v2=selftest-ltoken", StringComparison.Ordinal) < 0)
                return "账号卡：Cookie 值没有原样保留";
            if (curlParsed.KuroToken.Length == 0) return "账号卡：cURL 里的 token 没有识别";

            const string curlBash = """
                curl 'https://x' \
                 -H $'Cookie: cookie_token=selftest-cookie; ltuid_v2=42'
                """;
            AccountImportResult bashParsed = AccountImportParser.Parse(curlBash);
            if (bashParsed.Error.Length > 0 || bashParsed.MiCookie.Length == 0)
                return "账号卡：cURL 反斜杠续行 + $'...' 形态解析失败";

            const string cookieHeader = "Cookie: ltoken_v2=selftest-header; ltuid_v2=7";
            AccountImportResult headerParsed = AccountImportParser.Parse(cookieHeader);
            if (headerParsed.MiCookie.Length == 0) return "账号卡：Cookie 头形态解析失败";

            const string bareCookie = "ltuid_v2=8; ltoken_v2=selftest-bare";
            AccountImportResult bareParsed = AccountImportParser.Parse(bareCookie);
            if (bareParsed.MiCookie.Length == 0) return "账号卡：裸 Cookie 形态解析失败";

            const string jsonSample = """
                {"cred":"selftest-cred","salt":"selftest-salt","token":"eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJzZWxmdGVzdDIifQ.signature-abcdefghijklmnop","devCode":"selftest-dev"}
                """;
            AccountImportResult jsonParsed = AccountImportParser.Parse(jsonSample);
            if (jsonParsed.SklandCred != "selftest-cred" || jsonParsed.SklandSalt != "selftest-salt")
                return "账号卡：JSON 形态的 cred / salt 解析失败";
            if (jsonParsed.KuroToken.Length == 0 || jsonParsed.KuroDevCode != "selftest-dev")
                return "账号卡：JSON 形态的 token / devCode 解析失败";

            const string tokenHeader = "token: eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJzZWxmdGVzdDMifQ.signature-abcdefghijklmnop";
            AccountImportResult tokenParsed = AccountImportParser.Parse(tokenHeader);
            if (tokenParsed.KuroToken.Length == 0) return "账号卡：token 头形态解析失败";

            AccountImportResult unknown = AccountImportParser.Parse("这是一段没有凭据的文字");
            if (unknown.Error.Length == 0) return "账号卡：未知输入没有报错";
            if (unknown.MiCookie.Length > 0 || unknown.KuroToken.Length > 0)
                return "账号卡：未知输入不应猜出凭据";

            // 敏感写入必须走 ProtectPlain；加密失败时不写明文。
            var importExtras = new AccountExtras();
            AccountImportApplied importApplied = AccountImportParser.Apply(jsonParsed, importExtras);
            if (!SecretStore.IsProtected(importExtras.Cred) || !SecretStore.IsProtected(importExtras.Salt)
                || !SecretStore.IsProtected(importExtras.KuroToken))
                return "账号卡：导入的敏感字段没有 DPAPI 加密";
            if (!SecretStore.TryUnprotect(importExtras.Cred, out string importedCred) || importedCred != "selftest-cred")
                return "账号卡：导入后的 cred 解不出原值";
            if (importApplied.Fields.Count != 3) return "账号卡：导入写入字段数不对";

            bool simulateImport = AccountSecrets.SimulateFailureForTest;
            try
            {
                AccountSecrets.SimulateFailureForTest = true;
                var failImport = new AccountExtras();
                AccountImportApplied failApplied = AccountImportParser.Apply(jsonParsed, failImport);
                if (failImport.Cred.Length != 0 || failImport.KuroToken.Length != 0 || failApplied.Failed.Count == 0)
                    return "账号卡：导入加密失败时仍写了明文";
            }
            finally
            {
                AccountSecrets.SimulateFailureForTest = simulateImport;
            }

            // 网页登录页映射 + 自动识别规则 + 120s 倒计时（不打开浏览器、不碰剪贴板）。
            if (BrowserLoginHelper.UrlFor(AccountExtras.GameKuro) != "https://www.kurobbs.com/")
                return "账号卡：鸣潮登录页地址错误";
            if (BrowserLoginHelper.UrlFor(AccountExtras.GameGenshin) != "https://www.miyoushe.com/"
                || BrowserLoginHelper.UrlFor(AccountExtras.GameStarRail) != "https://www.miyoushe.com/"
                || BrowserLoginHelper.UrlFor(AccountExtras.GameZenless) != "https://www.miyoushe.com/")
                return "账号卡：米游社登录页地址错误";
            if (BrowserLoginHelper.Supports(AccountExtras.GameArknights))
                return "账号卡：方舟不应显示网页登录页";
            if (!BrowserLoginHelper.Supports(AccountExtras.GameKuro))
                return "账号卡：鸣潮应显示网页登录页";

            var emptyExtras = new AccountExtras();
            if (!AccountImportRules.CanAutoApply(AccountExtras.GameKuro, emptyExtras))
                return "账号卡：空凭据时应允许自动导入";
            emptyExtras.KuroToken = "dpapi:stored";
            if (AccountImportRules.CanAutoApply(AccountExtras.GameKuro, emptyExtras))
                return "账号卡：已有鸣潮凭据时不应自动覆盖";
            if (!AccountImportRules.CanAutoApply(AccountExtras.GameGenshin, new AccountExtras()))
                return "账号卡：空 Cookie 时应允许自动导入";

            AccountImportResult mixedInput = AccountImportParser.Parse(
                "Cookie: ltoken_v2=a; ltuid_v2=1\ntoken: eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.signature-abcdefghijklmnop");
            AccountImportResult kuroOnlyInput = AccountImportParser.FilterForGame(mixedInput, AccountExtras.GameKuro);
            if (kuroOnlyInput.MiCookie.Length != 0 || kuroOnlyInput.KuroToken.Length == 0)
                return "账号卡：按游戏筛选导入字段失败";
            if (!AccountImportRules.HasPlatformCredential(kuroOnlyInput, AccountExtras.GameKuro))
                return "账号卡：当前平台凭据识别失败";

            AccountClipboardWatch watch = new(3);
            if (watch.Tick() || watch.Tick() || !watch.Tick())
                return "账号卡：120 秒倒计时状态机失败";

            // 库洛角色列表：单 / 多 / 空 / 失败。
            List<KuroRole> singleRoles = KuroProvider.ParseRoleList(
                """{"roleList":[{"roleId":"1001","roleName":"甲","serverId":"1","serverName":"官服","gameLevel":57}]}""",
                out string singleRoleError);
            if (singleRoleError is not null || singleRoles is null || singleRoles.Count != 1
                || singleRoles[0].RoleId != "1001" || singleRoles[0].ServerId != "1" || singleRoles[0].Level != 57)
                return "账号卡：库洛角色列表单角色解析失败";

            List<KuroRole> multiRoles = KuroProvider.ParseRoleList(
                """{"data":{"list":[{"roleId":"1","roleName":"甲","serverId":"1","serverName":"官服"},{"roleId":"2","roleName":"乙","serverId":"2","serverName":"渠道"}]}}""",
                out string multiRoleError);
            if (multiRoleError is not null || multiRoles is null || multiRoles.Count != 2)
                return "账号卡：库洛角色列表多角色解析失败";

            List<KuroRole> emptyRoles = KuroProvider.ParseRoleList("""{"roleList":[]}""", out string emptyRoleError);
            if (emptyRoleError is not null || emptyRoles is null || emptyRoles.Count != 0)
                return "账号卡：库洛角色列表空数组应解析为空列表";

            List<KuroRole> brokenRoles = KuroProvider.ParseRoleList("not-json", out string brokenRoleError);
            if (brokenRoles is not null || string.IsNullOrEmpty(brokenRoleError))
                return "账号卡：库洛角色列表坏 JSON 没有报错";

            var gameCard = new CardSettings { Kind = "account" };
            gameCard.SetExtras(AccountCard.SettingsKey, new AccountExtras { Game = "ENDFIELD", MeterStyle = "Bar" });
            new AccountCard().InitializeCard(gameCard);
            AccountExtras normalized = gameCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
            if (normalized.Game != AccountExtras.GameEndfield) return "账号卡：InitializeCard 没有归一化游戏";
            if (normalized.DisplayKind != AccountExtras.KindBar || normalized.DisplayShape != AccountExtras.ShapeSegmented)
                return "账号卡：InitializeCard 没有迁移旧 MeterStyle";

            // 迁移缺陷回归：旧配置的 Extras 只有 MeterStyle，JSON 里没有 DisplayKind / DisplayShape 键。
            // 新字段必须默认空串，否则反序列化后字段初始值残留，MigrateLegacyStyle 会误判「已是新模型」。
            const string legacyExtrasJson = """
                {"Kind":"account","Extras":{"account":{"MeterStyle":"Bar"}}}
                """;
            CardSettings legacyCard = Json.Deserialize<CardSettings>(legacyExtrasJson);
            if (legacyCard is null) return "账号卡：旧配置反序列化失败";
            AccountExtras rawLegacy = legacyCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
            if (rawLegacy.DisplayKind.Length != 0 || rawLegacy.DisplayShape.Length != 0)
                return "账号卡：旧配置反序列化后新字段不应有默认值（会跳过迁移）";
            new AccountCard().InitializeCard(legacyCard);
            AccountExtras migratedLegacy = legacyCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
            if (migratedLegacy.DisplayKind != AccountExtras.KindBar
                || migratedLegacy.DisplayShape != AccountExtras.ShapeSegmented)
                return "账号卡：旧 MeterStyle=Bar 没有迁移到 Bar + Segmented";

            var presetCard = new CardSettings { Kind = "account" };
            presetCard.SetExtras(AccountCard.SettingsKey, new AccountExtras
            {
                DisplayKind = AccountExtras.KindCompact,
                DisplayShape = AccountExtras.ShapeSquare
            });
            new AccountCard().InitializeCard(presetCard);
            AccountExtras preset = presetCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
            if (preset.DisplayKind != AccountExtras.KindCompact || preset.DisplayShape != AccountExtras.ShapeSquare)
                return "账号卡：新显示模型没有保留显式选择（紧凑圆环 / 直角）";

            // 数据项勾选：全选 → 空串；取消一项 → 按固定顺序输出。
            if (AccountCard.ToggleItem("", AccountExtras.GameArknights, "ap", true) != "") return "账号卡：全选数据项没有规范成空串";
            if (AccountCard.ToggleItem("", AccountExtras.GameArknights, "ap", false) != "daily,weekly,campaign,recruit,chars")
                return "账号卡：取消数据项的顺序不对";
            if (!AccountCard.IsItemChecked("", AccountExtras.GameArknights, "ap")) return "账号卡：空 Items 应视为全选";

            string noneSelected = "";
            foreach (string key in AccountCard.GameKeys(AccountExtras.GameArknights))
                noneSelected = AccountCard.ToggleItem(noneSelected, AccountExtras.GameArknights, key, false);
            if (noneSelected != "-") return "账号卡：全部取消数据项没有写成 - 哨兵";

            // 行筛选：空 = 全部；全不匹配也回落到全部，避免配置残留把卡片变空。
            var rows = new List<AccountRow>
            {
                new() { Key = "ap" }, new() { Key = "daily" }, new() { Key = "weekly" }
            };
            if (AccountRows.Filter(rows, "").Count != 3) return "账号卡：空数据项过滤失败";
            if (AccountRows.Filter(rows, "-").Count != 0) return "账号卡：- 哨兵没有表示全不显示";
            if (AccountRows.Filter(rows, "ap,weekly").Count != 2) return "账号卡：数据项过滤失败";
            if (AccountRows.Filter(rows, "unknown").Count != 3) return "账号卡：数据项全不匹配时没有回落到全部";

            // 方舟：昵称在 status.name；六星只认 charInfoMap[charId].rarity（0 基）；动态数据进 Rows。
            const string arkSample = """
                {"code":0,"data":{"status":{"name":"芮星阑#0822","level":120,"uid":"12345678","ap":{"current":181,"max":199,"completeRecoveryTime":1760000000}},"routine":{"daily":{"current":3,"total":5},"weekly":{"current":9,"total":12}},"campaign":{"reward":{"current":0,"total":1750}},"recruit":[{"startTs":0,"finishTs":4102444800,"state":0},{"startTs":0,"finishTs":4102444800,"state":0},{"startTs":0,"finishTs":0,"state":0},{"startTs":0,"finishTs":0,"state":0}],"chars":[{"charId":"char_1","rarity":0},{"charId":"char_2","rarity":0},{"charId":"char_3","rarity":0}],"charInfoMap":{"char_1":{"rarity":5},"char_2":{"rarity":3},"char_3":{"rarity":5},"char_9":{"rarity":5}}}}
                """;
            AccountSnapshot ark = AccountSnapshot.Parse(arkSample, out string arkError);
            if (arkError is not null || ark is null) return "账号卡：方舟快照解析失败: " + (arkError ?? "空快照");
            if (ark.DisplayName != "Dr.芮星阑#0822") return "账号卡：方舟大字不是 Dr. + status.name";
            if (ark.Level != 120 || ark.Uid != "12345678") return "账号卡：方舟等级 / UID 解析失败";
            if (ark.ApCurrent != 181 || ark.ApMax != 199) return "账号卡：理智 current / max 解析失败";
            if (ark.CharCount != 3 || ark.SixStarCount != 2 || !ark.SixStarReliable) return "账号卡：干员 / 六星解析失败";
            if (!RowIs(ark.Rows, "ap", 181, 199)) return "账号卡：方舟理智行缺失或错误";
            if (!RowIsInfo(ark.Rows, "recruit") || RowText(ark.Rows, "recruit").Length == 0) return "账号卡：公招文本行缺失";

            // 终末地：字符串数字容错 + 动态行。
            const string endfieldSample = """
                {"code":0,"data":{"detail":{"base":{"name":"芮星阑","level":57,"worldLevel":3,"charNum":12,"weaponNum":4,"docNum":2,"serverName":"官服","roleId":"1459015012"},"dungeon":{"curStamina":"394","maxStamina":"354"},"dailyMission":{"dailyActivation":40,"maxDailyActivation":100},"weeklyMission":{"score":7,"total":10},"bpSystem":{"curLevel":10,"maxLevel":60},"seekSuspicion":{"count":8660,"total":200000},"domain":[{},{}],"chars":[{},{},{}]}}}
                """;
            EndfieldSnapshot endfield = EndfieldSnapshot.Parse(endfieldSample, out string endfieldError);
            if (endfieldError is not null || endfield is null) return "账号卡：终末地 base 解析失败";
            if (endfield.DisplayName != "Endmin.芮星阑") return "账号卡：终末地大字不是 Endmin. + base.name";
            if (!RowIs(endfield.Rows, "stamina", 394, 354)) return "账号卡：终末地理智行解析失败";
            if (!RowIs(endfield.Rows, "bp", 10, 60)) return "账号卡：终末地通行证行解析失败";
            if (!RowIsInfo(endfield.Rows, "domain")) return "账号卡：终末地地区行缺失";

            // 鸣潮：baseData 文档字段（energy/maxEnergy、storeEnergy/storeEnergyLimit、weeklyInstCount/Limit）。
            const string kuroSample = """
                {"level":57,"worldLevel":3,"energy":120,"maxEnergy":240,"storeEnergy":100,"storeEnergyLimit":480,"weeklyInstCount":1,"Limit":2,"activeDays":30,"roleNum":20,"achievementCount":100}
                """;
            KuroSnapshot kuro = KuroProvider.ParseBaseData(kuroSample, out string kuroError);
            if (kuroError is not null || kuro is null) return "账号卡：鸣潮 baseData 解析失败";
            if (!RowIs(kuro.Rows, "energy", 120, 240)) return "账号卡：鸣潮结晶波片行解析失败";
            if (!RowIs(kuro.Rows, "store", 100, 480)) return "账号卡：鸣潮结晶单质行解析失败";
            if (!RowIs(kuro.Rows, "weekly", 1, 2)) return "账号卡：鸣潮周本行解析失败（Limit 兼容）";
            if (kuro.Level != 57 || kuro.WorldLevel != 3) return "账号卡：鸣潮等级解析失败";

            // 米哈游原神便笺：文档 §4.1 字段。
            const string genshinNote = """
                {"current_resin":120,"max_resin":160,"finished_task_num":2,"resin_recovery_time":3600}
                """;
            MiHoYoSnapshot genshin = MiHoYoProvider.ParseGenshinNote(genshinNote, out string genshinError);
            if (genshinError is not null || genshin is null) return "账号卡：原神便笺解析失败";
            if (!RowIs(genshin.Rows, "resin", 120, 160)) return "账号卡：原神树脂行解析失败";
            if (!RowIsInfo(genshin.Rows, "resin_full") || RowText(genshin.Rows, "resin_full").Length == 0)
                return "账号卡：原神树脂回满行缺失";

            // 星铁 / 绝区零：字段名未核实，只按 current_X / max_X 配对。
            const string genericNote = """
                {"current_stamina":100,"max_stamina":240,"other":1}
                """;
            MiHoYoSnapshot generic = MiHoYoProvider.ParseGenericNote(genericNote, AccountExtras.GameStarRail, out string genericError);
            if (genericError is not null || generic is null) return "账号卡：星铁便笺自动配对解析失败";
            if (!RowIs(generic.Rows, "stamina", 100, 240)) return "账号卡：星铁便笺配对行解析失败";
            if (string.IsNullOrEmpty(generic.Detail)) return "账号卡：未核实字段没有标注";

            // DS2：query 按 key 字典序重排；头值形如 t,r,ds。
            if (MiHoYoProvider.CanonicalQuery("server=cn&role_id=1") != "role_id=1&server=cn") return "账号卡：DS2 query 排序失败";
            if (MiHoYoProvider.Ds2("server=cn&role_id=1").Split(',').Length != 3) return "账号卡：DS2 头值格式失败";

            // 绑定列表：真实结构是 data.list[] 按游戏分组（终末地可能排在方舟前）。
            const string bindingSample = """
                {"code":0,"data":{"list":[
                 {"appCode":"endfield","gameName":"明日方舟：终末地","defaultUid":"u-end","bindingList":[
                   {"uid":"u-end","nickName":"芮星阑","defaultRole":{"roleId":1459015012,"serverId":1,"nickname":"芮星阑","level":57},"roles":[{"roleId":"1459015012","serverId":"1","nickname":"芮星阑","level":57},{"roleId":"1459015013","serverId":"2","nickname":"小号","level":5}]}]},
                 {"appCode":"arknights","gameName":"明日方舟","defaultUid":"12345678","bindingList":[
                   {"uid":"12345678","nickName":"芮星阑#0822","roles":[],"defaultRole":null}]}
                ],"serverDefaultBinding":{}}}
                """;
            using JsonDocument bindingDoc = JsonDocument.Parse(bindingSample);
            SklandBindings bindings = SklandClient.ParseBindings(bindingDoc.RootElement, out string bindingError);
            if (bindingError is not null || bindings is null) return "账号卡：绑定列表解析失败: " + (bindingError ?? "空结果");
            if (bindings.Arknights is null || bindings.Arknights.Uid != "12345678") return "账号卡：没有按 appCode 认出方舟角色";
            if (bindings.Endfield is null || bindings.Endfield.RoleId != "1459015012") return "账号卡：没有按 appCode 认出终末地角色";

            // 扫码二维码必须稳定生成（固定 v4-L，33×33）。
            bool[,] matrix = QrCode.Encode("hypergryph://scan_login?scanId=" + new string('a', 32));
            if (matrix.GetLength(0) != 33 || matrix.GetLength(1) != 33) return "账号卡：二维码尺寸不是 33×33";
            if (!matrix[0, 0] || !matrix[0, 6] || !matrix[6, 0] || !matrix[6, 6]
                || matrix[1, 1] || !matrix[3, 3] || !matrix[6, 8] || matrix[6, 9] || !matrix[25, 8])
                return "账号卡：二维码定位图形 / 固定模块不稳定";
            return null;
        }
        catch (Exception ex)
        {
            Log.Warn($"账号卡自检异常: {ex.Message}");
            return "账号卡自检异常: " + ex.Message;
        }
    }

    static AccountRow FindRow(IList<AccountRow> rows, string key)
    {
        if (rows is null) return null;
        foreach (AccountRow row in rows)
            if (row is not null && string.Equals(row.Key, key, StringComparison.OrdinalIgnoreCase)) return row;
        return null;
    }

    static bool RowIs(IList<AccountRow> rows, string key, double current, double total)
    {
        AccountRow row = FindRow(rows, key);
        return row is not null && Math.Abs(row.Current - current) < 0.001 && Math.Abs(row.Total - total) < 0.001;
    }

    static bool RowIsInfo(IList<AccountRow> rows, string key) => FindRow(rows, key) is { Meter: false };

    static string RowText(IList<AccountRow> rows, string key) => FindRow(rows, key)?.Text ?? "";
}

/// <summary>
/// 方舟 player/info 快照。昵称来自 data.status.name；稀有度只信 data.charInfoMap[charId].rarity（0 基）。
/// Rows 是给 AccountView 的统一行模型；原始字段保留给自检与详情。
/// </summary>
public sealed class AccountSnapshot
{
    public string NickName = "";
    public int Level;
    public string Uid = "";
    public int ApCurrent;
    public int ApMax;
    public string ApRecoverAt = "";
    public int CharCount;
    public int SixStarCount;
    public bool SixStarReliable;
    public int DailyCurrent;
    public int DailyTotal;
    public int WeeklyCurrent;
    public int WeeklyTotal;
    public int CampaignCurrent;
    public int CampaignTotal;
    public int RecruitSlots;
    public int RecruitBusy;
    public string RecruitNextAt = "";
    public List<AccountRow> Rows = new();
    public string Detail = "";

    public string DisplayName => "Dr." + (string.IsNullOrWhiteSpace(NickName) ? "未知账号" : NickName);

    public string Meta => string.IsNullOrEmpty(Uid) ? $"Lv.{Level}" : $"Lv.{Level} · UID {Uid}";

    public static AccountSnapshot Parse(string json, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json ?? "");
            JsonElement root = doc.RootElement;
            if (!root.TryGetProperty("data", out JsonElement data)) { error = "响应缺少 data"; return null; }
            if (!data.TryGetProperty("status", out JsonElement status)) { error = "响应缺少 data.status"; return null; }

            var snapshot = new AccountSnapshot
            {
                NickName = SklandJson.String(status, "name"),
                Level = SklandJson.Int(status, "level"),
                Uid = SklandJson.StringOrNumber(status, "uid")
            };

            if (status.TryGetProperty("ap", out JsonElement ap))
            {
                snapshot.ApCurrent = SklandJson.IntLoose(ap, "current");
                snapshot.ApMax = SklandJson.IntLoose(ap, "max");
                long ts = SklandJson.Long(ap, "completeRecoveryTime");
                if (ts > 0) snapshot.ApRecoverAt = FormatAt(ts);
            }

            if (data.TryGetProperty("routine", out JsonElement routine) && routine.ValueKind == JsonValueKind.Object)
            {
                ReadPair(routine, "daily", out snapshot.DailyCurrent, out snapshot.DailyTotal);
                ReadPair(routine, "weekly", out snapshot.WeeklyCurrent, out snapshot.WeeklyTotal);
            }

            if (data.TryGetProperty("campaign", out JsonElement campaign)
                && campaign.ValueKind == JsonValueKind.Object
                && campaign.TryGetProperty("reward", out JsonElement reward)
                && reward.ValueKind == JsonValueKind.Object)
            {
                snapshot.CampaignCurrent = SklandJson.IntLoose(reward, "current");
                snapshot.CampaignTotal = SklandJson.IntLoose(reward, "total");
            }

            ParseRecruit(data, snapshot);
            ParseChars(data, snapshot);
            BuildRows(snapshot);
            return snapshot;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    static void ParseChars(JsonElement data, AccountSnapshot snapshot)
    {
        bool hasCharInfoMap = data.TryGetProperty("charInfoMap", out JsonElement charInfoMap)
                              && charInfoMap.ValueKind == JsonValueKind.Object;

        var ownedCharIds = new HashSet<string>(StringComparer.Ordinal);
        int fallbackSix = 0;
        if (data.TryGetProperty("chars", out JsonElement chars) && chars.ValueKind == JsonValueKind.Array)
        {
            snapshot.CharCount = chars.GetArrayLength();
            foreach (JsonElement character in chars.EnumerateArray())
            {
                string charId = SklandJson.StringOrNumber(character, "charId");
                if (charId.Length > 0) ownedCharIds.Add(charId);
                if (!hasCharInfoMap && SklandJson.Int(character, "rarity") >= 6) fallbackSix++;
            }
        }

        // 只有拿到 chars[] 的 charId 才能把 charInfoMap 过滤成「已拥有干员」；否则统计会偏高。
        if (hasCharInfoMap && ownedCharIds.Count > 0)
        {
            int six = 0;
            int seen = 0;
            foreach (JsonProperty entry in charInfoMap.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                if (!ownedCharIds.Contains(entry.Name)) continue;
                seen++;
                if (SklandJson.Int(entry.Value, "rarity") >= 5) six++;
            }
            snapshot.SixStarCount = six;
            snapshot.SixStarReliable = seen > 0;
        }
        else
        {
            snapshot.SixStarCount = fallbackSix;
            snapshot.SixStarReliable = false;
        }
    }

    static void BuildRows(AccountSnapshot snapshot)
    {
        if (snapshot.ApMax > 0 || snapshot.ApCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "ap", Label = "理智", Current = snapshot.ApCurrent, Total = snapshot.ApMax });
        if (snapshot.DailyTotal > 0 || snapshot.DailyCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "daily", Label = "每日任务", Current = snapshot.DailyCurrent, Total = snapshot.DailyTotal });
        if (snapshot.WeeklyTotal > 0 || snapshot.WeeklyCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "weekly", Label = "每周任务", Current = snapshot.WeeklyCurrent, Total = snapshot.WeeklyTotal });
        if (snapshot.CampaignTotal > 0 || snapshot.CampaignCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "campaign", Label = "剿灭周奖励", Current = snapshot.CampaignCurrent, Total = snapshot.CampaignTotal });

        if (snapshot.RecruitSlots > 0)
        {
            string text = snapshot.RecruitBusy > 0
                ? $"公招 {snapshot.RecruitBusy}/{snapshot.RecruitSlots} 进行中"
                  + (string.IsNullOrEmpty(snapshot.RecruitNextAt) ? "" : $" · 最近 {snapshot.RecruitNextAt}")
                : $"公招 {snapshot.RecruitSlots} 槽空闲";
            snapshot.Rows.Add(new AccountRow { Key = "recruit", Label = "公招", Text = text, Meter = false });
        }

        string six = snapshot.SixStarReliable ? snapshot.SixStarCount.ToString(CultureInfo.InvariantCulture) : "—";
        snapshot.Rows.Add(new AccountRow
        {
            Key = "chars",
            Label = "干员",
            Text = $"干员 {snapshot.CharCount} · 六星 {six}",
            Meter = false
        });

        snapshot.Detail = string.IsNullOrWhiteSpace(snapshot.ApRecoverAt) ? "" : $"理智回满 {snapshot.ApRecoverAt}";
    }

    static void ReadPair(JsonElement parent, string name, out int current, out int total)
    {
        current = 0;
        total = 0;
        if (!parent.TryGetProperty(name, out JsonElement node) || node.ValueKind != JsonValueKind.Object) return;
        current = SklandJson.IntLoose(node, "current");
        total = SklandJson.IntLoose(node, "total");
    }

    /// <summary>公招 4 槽：只用 finishTs 与当前时间判断「进行中」，不猜 state 枚举语义。</summary>
    static void ParseRecruit(JsonElement data, AccountSnapshot snapshot)
    {
        if (!data.TryGetProperty("recruit", out JsonElement recruit) || recruit.ValueKind != JsonValueKind.Array) return;

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long next = long.MaxValue;
        foreach (JsonElement slot in recruit.EnumerateArray())
        {
            if (slot.ValueKind != JsonValueKind.Object) continue;
            snapshot.RecruitSlots++;
            long finish = SklandJson.LongLoose(slot, "finishTs");
            if (finish <= now) continue;
            snapshot.RecruitBusy++;
            if (finish < next) next = finish;
        }
        if (next != long.MaxValue) snapshot.RecruitNextAt = FormatAt(next);
    }

    static string FormatAt(long unixSeconds)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds)
                .LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        }
        catch (ArgumentException ex)
        {
            Log.Debug($"账号卡时间戳解析失败: {ex.Message}");
            return "";
        }
    }
}

/// <summary>终末地 card/detail 快照：base + 动态块（dungeon/dailyMission/weeklyMission/bpSystem/seekSuspicion/domain）。</summary>
public sealed class EndfieldSnapshot
{
    public string Name = "";
    public int Level;
    public int WorldLevel;
    public int CharCount;
    public int WeaponNum;
    public int DocNum;
    public string ServerName = "";
    public string RoleId = "";
    public int StaminaCurrent;
    public int StaminaMax;
    public int DailyCurrent;
    public int DailyTotal;
    public int WeeklyCurrent;
    public int WeeklyTotal;
    public int BpLevel;
    public int BpMaxLevel;
    public int SeekCount;
    public int SeekTotal;
    public int DomainCount;
    public List<AccountRow> Rows = new();
    public string Detail = "";

    public string DisplayName => "Endmin." + (string.IsNullOrWhiteSpace(Name) ? "未知账号" : Name);

    public string Meta
    {
        get
        {
            string meta = $"Lv.{Level} · 世界等级 {WorldLevel}";
            if (!string.IsNullOrWhiteSpace(ServerName)) meta += " · " + ServerName;
            return meta;
        }
    }

    public static EndfieldSnapshot Parse(string json, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json ?? "");
            JsonElement root = doc.RootElement;
            int code = SklandJson.Code(root);
            if (code != 0) { error = SklandJson.Message(root, $"接口返回错误 {code}"); return null; }

            if (!root.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
            { error = "响应缺少 data"; return null; }
            if (!data.TryGetProperty("detail", out JsonElement detail) || detail.ValueKind != JsonValueKind.Object)
            { error = "响应缺少 data.detail"; return null; }
            if (!detail.TryGetProperty("base", out JsonElement baseInfo) || baseInfo.ValueKind != JsonValueKind.Object)
            { error = "响应缺少 data.detail.base"; return null; }

            var snapshot = new EndfieldSnapshot
            {
                Name = SklandJson.FirstNonEmpty(
                    SklandJson.String(baseInfo, "name"), SklandJson.String(baseInfo, "nickname")),
                Level = SklandJson.Int(baseInfo, "level"),
                WorldLevel = SklandJson.Int(baseInfo, "worldLevel"),
                CharCount = SklandJson.Int(baseInfo, "charNum"),
                WeaponNum = SklandJson.Int(baseInfo, "weaponNum"),
                DocNum = SklandJson.Int(baseInfo, "docNum"),
                ServerName = SklandJson.String(baseInfo, "serverName"),
                RoleId = SklandJson.StringOrNumber(baseInfo, "roleId")
            };

            if (detail.TryGetProperty("dungeon", out JsonElement dungeon) && dungeon.ValueKind == JsonValueKind.Object)
            {
                snapshot.StaminaCurrent = SklandJson.IntLoose(dungeon, "curStamina");
                snapshot.StaminaMax = SklandJson.IntLoose(dungeon, "maxStamina");
            }
            if (detail.TryGetProperty("dailyMission", out JsonElement daily) && daily.ValueKind == JsonValueKind.Object)
            {
                snapshot.DailyCurrent = SklandJson.IntLoose(daily, "dailyActivation");
                snapshot.DailyTotal = SklandJson.IntLoose(daily, "maxDailyActivation");
            }
            if (detail.TryGetProperty("weeklyMission", out JsonElement weekly) && weekly.ValueKind == JsonValueKind.Object)
            {
                snapshot.WeeklyCurrent = SklandJson.IntLoose(weekly, "score");
                snapshot.WeeklyTotal = SklandJson.IntLoose(weekly, "total");
            }
            if (detail.TryGetProperty("bpSystem", out JsonElement bp) && bp.ValueKind == JsonValueKind.Object)
            {
                snapshot.BpLevel = SklandJson.IntLoose(bp, "curLevel");
                snapshot.BpMaxLevel = SklandJson.IntLoose(bp, "maxLevel");
            }
            if (detail.TryGetProperty("seekSuspicion", out JsonElement seek) && seek.ValueKind == JsonValueKind.Object)
            {
                snapshot.SeekCount = SklandJson.IntLoose(seek, "count");
                snapshot.SeekTotal = SklandJson.IntLoose(seek, "total");
            }
            if (detail.TryGetProperty("domain", out JsonElement domain) && domain.ValueKind == JsonValueKind.Array)
                snapshot.DomainCount = domain.GetArrayLength();

            if (snapshot.CharCount <= 0)
                snapshot.CharCount = ArrayLength(detail, "chars");

            BuildRows(snapshot);
            return snapshot;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    static void BuildRows(EndfieldSnapshot snapshot)
    {
        if (snapshot.StaminaMax > 0 || snapshot.StaminaCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "stamina", Label = "理智", Current = snapshot.StaminaCurrent, Total = snapshot.StaminaMax });
        if (snapshot.DailyTotal > 0 || snapshot.DailyCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "daily", Label = "每日活跃", Current = snapshot.DailyCurrent, Total = snapshot.DailyTotal });
        if (snapshot.WeeklyTotal > 0 || snapshot.WeeklyCurrent > 0)
            snapshot.Rows.Add(new AccountRow { Key = "weekly", Label = "每周任务", Current = snapshot.WeeklyCurrent, Total = snapshot.WeeklyTotal });
        if (snapshot.BpMaxLevel > 0 || snapshot.BpLevel > 0)
            snapshot.Rows.Add(new AccountRow { Key = "bp", Label = "通行证等级", Current = snapshot.BpLevel, Total = snapshot.BpMaxLevel });
        if (snapshot.SeekTotal > 0 || snapshot.SeekCount > 0)
            snapshot.Rows.Add(new AccountRow { Key = "seek", Label = "蚀像寻遗", Current = snapshot.SeekCount, Total = snapshot.SeekTotal });

        if (snapshot.DomainCount > 0)
            snapshot.Rows.Add(new AccountRow
            {
                Key = "domain",
                Label = "地区",
                Text = snapshot.DomainCount.ToString(CultureInfo.InvariantCulture) + " 个",
                Meter = false
            });
        snapshot.Rows.Add(new AccountRow
        {
            Key = "chars",
            Label = "养成",
            Text = $"干员 {snapshot.CharCount} · 武器 {snapshot.WeaponNum} · 密档 {snapshot.DocNum}",
            Meter = false
        });
    }

    static int ArrayLength(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? value.GetArrayLength()
            : 0;
}

/// <summary>
/// 账号卡界面：只画当前游戏；数据行按 Items 过滤，按两级显示模型渲染
/// （进度条 / 圆环 / 紧凑圆环 × 直角 / 圆角 / 分段），显式选择优先于全局 Style 形状。
/// 两者都会跟随全局 Style.ProgressShape / RingShape（控件内部读取，Auto = 旧行为）。
/// </summary>
internal sealed class AccountView : Grid
{
    // A5-02：应用设置后宿主会换成新的 Settings / CardSettings，这三项必须能在 Refresh 里换掉；
    // 样式与几何仍在创建期固化（本卡不做就地换肤，宿主按样式签名重建）。
    Settings _settings;
    CardSettings _config;
    AccountExtras _extras;
    ICardHost _host;
    readonly StyleSettings _style;
    readonly double _corner;
    readonly string _game;
    readonly string _displayKind;
    readonly CardMeterShape _shape;
    readonly TextBlock _name;
    readonly TextBlock _meta;
    readonly TextBlock _detail;
    readonly TextBlock _status;
    readonly StackPanel _rowsHost;
    readonly DispatcherTimer _timer;

    CancellationTokenSource _cts = new();
    bool _busy;
    int _refreshGeneration;
    bool _disposed;
    bool _loaded;
    readonly CardSourceState _sourceState = new();
    bool _sixStarNoticeLogged;
    bool _unverifiedFieldsLogged;
    string _failure = "";

    public AccountView(Settings settings, CardSettings config, ICardHost host)
    {
        _settings = settings ?? new Settings();
        _host = host;
        _config = config;
        _style = _settings.Style ?? new StyleSettings();
        _corner = _settings.Overlay is null ? 10 : _settings.Overlay.CornerRadius;
        _extras = config is null ? new AccountExtras() : config.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
        _game = AccountExtras.NormalizeGame(_extras.Game);
        _displayKind = AccountExtras.NormalizeDisplayKind(_extras.DisplayKind);
        _shape = AccountExtras.NormalizeDisplayShape(_extras.DisplayShape) switch
        {
            AccountExtras.ShapeSquare => CardMeterShape.Square,
            AccountExtras.ShapeRound => CardMeterShape.Round,
            _ => CardMeterShape.Segmented
        };

        Width = Math.Max(320, Math.Min(500, _style.FixedWidth > 0 ? _style.FixedWidth : 390));
        Background = Brushes.Transparent;
        Margin = new Thickness(Math.Max(12, _style.Padding), 8, Math.Max(12, _style.Padding), 8);

        var panel = new StackPanel();
        panel.Children.Add(Text("游戏账号状态", Math.Max(10, _style.FontSize - 3), 0.6, false));
        panel.Children.Add(SectionTitle(AccountExtras.GameLabelOf(_game)));

        _name = Text(_game switch
        {
            AccountExtras.GameEndfield => "Endmin.",
            AccountExtras.GameArknights => "Dr.",
            _ => "…"
        }, _style.FontSize + 6, 1.0, true);
        _name.Margin = new Thickness(0, 2, 0, 2);
        panel.Children.Add(_name);
        _meta = Text("", Math.Max(10, _style.FontSize - 2), 0.65, false);
        panel.Children.Add(_meta);

        _rowsHost = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        panel.Children.Add(_rowsHost);

        _detail = Text("", Math.Max(9, _style.FontSize - 4), 0.5, false);
        _detail.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(_detail);

        _status = Text("等待账号数据…", Math.Max(9, _style.FontSize - 4), 0.45, false);
        _status.Margin = new Thickness(0, 4, 0, 0);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        panel.Children.Add(_status);

        Children.Add(panel);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(5) };
        _timer.Tick += (s, e) => _ = RefreshAsync();
        _sourceState.RegisterRetry(config?.Id, () =>
        {
            if (_disposed || !IsVisible || _busy) return false;
            _ = RefreshAsync();
            return true;
        });
        Loaded += (s, e) =>
        {
            // 隐藏后再次显示时，上一轮已取消的视图不能一直停在"已销毁"状态。
            if (_disposed)
            {
                _disposed = false;
                SafeRelease.Run(_cts.Dispose, "账号卡取消源");
                _cts = new CancellationTokenSource();
            }
            _ = RefreshAsync();
            _timer.Start();
        };
        Unloaded += (s, e) =>
        {
            _timer.Stop();
            _disposed = true;
            _refreshGeneration++;
            _busy = false;
            _cts.Cancel();
        };
    }

    // ==================== 配置刷新（A5-02） ====================

    /// <summary>
    /// 应用设置后宿主换成了新的 Settings / CardSettings 对象树，但内容签名没变时不会重建控件。
    /// 这里把引用换到当前树上：数据不重取，只保证之后的写回落在新树里。
    /// 不做 _disposed 短路 —— 卡片隐藏期间也可能应用设置，再显示时不该继续捏旧树。
    /// </summary>
    public void Refresh(Settings settings, CardSettings config, ICardHost host)
    {
        if (settings is not null) _settings = settings;
        _host = host;
        if (config is null) return;
        _config = config;
        _extras = config.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
    }

    /// <summary>
    /// A5-02：凭据派生字段（salt / uid）必须在**写入时**解析宿主当前设置树。
    /// 构造时捕获的 CardSettings 在应用设置后就已经脱离树，往它上面写不会落盘；
    /// 只有写进宿主当前树、并确认这张卡仍在 Cards 列表里（引用比较），才是可保存的写入。
    /// 找不到当前卡片时宁可放弃本次写入并记一条 Warn：绝不把用户刚保存的新配置整份回滚成旧值。
    /// </summary>
    void PersistCredentialFields(Action<AccountExtras> mutate)
    {
        if (mutate is null) return;
        mutate(_extras);

        CardSettings live = FindLiveCard();
        if (live is null)
        {
            Log.Warn("账号卡：写回 salt / uid 时找不到宿主当前设置树里的这张卡片，本次写入放弃（不写旧树）");
            return;
        }

        if (!ReferenceEquals(live, _config))
        {
            // 宿主已经换成新树：改用新树里的 extras 再改一次，避免整份覆盖掉设置窗里刚改的字段。
            _config = live;
            _extras = live.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
            mutate(_extras);
        }

        live.SetExtras(AccountCard.SettingsKey, _extras);

        if (_host is null) return;
        if (!_host.SaveSettings())
        {
            Log.Warn("账号卡：刷新后的 salt / uid 保存失败（宿主拒绝或配置只读）");
            return;
        }
        // Extras 变了：把内容签名刷成当前配置，避免下一次应用设置因此重建视图、把数据重新取一遍。
        _host.RefreshContentSignature();
    }

    /// <summary>在当前设置树里找这张账号卡；找不到返回 null（旧视图，不能写盘）。</summary>
    CardSettings FindLiveCard()
    {
        Settings live = _settings;
        if (live?.Cards is null) return null;

        // 宿主服务的 Config 永远是当前对象；还要确认它确实挂在这份 Settings 的列表里。
        CardSettings hostCard = _host?.Config;
        if (hostCard is not null && live.Cards.Contains(hostCard)) return hostCard;

        // 没有 host（截图 / 自检）时按引用回溯；只认 account 卡，避免往别的卡片写一份账号设置。
        foreach (CardSettings card in live.Cards)
        {
            if (card is null || !string.Equals(card.Kind, "account", StringComparison.OrdinalIgnoreCase)) continue;
            if (ReferenceEquals(card, _config)) return card;
        }
        return null;
    }

    TextBlock Text(string text, double size, double alpha, bool bold) => new()
    {
        Text = text,
        FontFamily = HudFont.Resolve(_style.FontFamily),
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = CardPalette.Brush(CardPalette.TryColor(_style.Foreground, Colors.White), alpha),
        TextWrapping = TextWrapping.Wrap
    };

    TextBlock SectionTitle(string text)
    {
        TextBlock title = Text(text, Math.Max(10, _style.FontSize - 3), 0.6, true);
        title.Margin = new Thickness(0, 6, 0, 0);
        return title;
    }

    // ==================== 行渲染 ====================

    /// <summary>按 Items 过滤后重建数据行；切换游戏 / 保存设置时宿主会重建整个视图。</summary>
    void ApplyRows(IList<AccountRow> rows)
    {
        _rowsHost.Children.Clear();
        foreach (AccountRow row in AccountRows.Filter(rows, _extras.Items))
        {
            FrameworkElement element = _displayKind switch
            {
                AccountExtras.KindBar => BuildBarRow(row),
                AccountExtras.KindRing => BuildFullRingRow(row),
                _ => BuildCompactRow(row)
            };
            _rowsHost.Children.Add(element);
        }
    }

    /// <summary>紧凑圆环：左标签、中间分数、右侧 34 DIP 小环；不设固定 Width，用 Stretch 让环贴右。</summary>
    FrameworkElement BuildCompactRow(AccountRow row)
    {
        // 文本行（公招 / 干员 / 地区）不画空环，只保留「左标签 + 右读数」。
        if (!row.Meter) return BuildInfoLine(row);

        var ring = new CardInlineRing(row.Label)
        {
            FractionMode = true,
            Shape = _shape,
            Margin = new Thickness(0, 2, 0, 2),
            // 不设 Width + Stretch：填满卡片行宽，右侧小环贴右边；
            // 设固定 Width 时 WPF 会按默认 Stretch 居中，改用 Left 又会缩成内容宽。
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        double total = row.Total > 0 ? row.Total : 0;
        ring.Maximum = total > 0 ? total : 1;
        ring.Value = total > 0 ? Math.Min(row.Current, total) : 0;
        ring.ValueText = total > 0 ? $"{Count(row.Current)} / {Count(row.Total)}" : Count(row.Current);
        ring.ApplyStyle(_style, _corner);
        return ring;
    }

    /// <summary>圆环：上方「标签 + 分数」，下面一个环内显示百分比的 CardProgressRing。</summary>
    FrameworkElement BuildFullRingRow(AccountRow row)
    {
        if (!row.Meter) return BuildInfoLine(row);

        var host = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock label = Text(row.Label, Math.Max(10, _style.FontSize - 2), 0.7, false);
        TextBlock value = Text(MeterText(row), Math.Max(10, _style.FontSize - 2), 0.55, false);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(value, 1);
        header.Children.Add(label);
        header.Children.Add(value);
        host.Children.Add(header);

        var ring = new CardProgressRing
        {
            ShowValue = true,
            ValueFormat = "0'%'",
            Shape = _shape,
            Width = 88,
            Height = 88,
            Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        ring.Minimum = 0;
        ring.Maximum = 100;
        ring.Value = row.Total > 0 ? Math.Max(0, Math.Min(100, row.Current / row.Total * 100)) : 0;
        ring.ApplyStyle(_style, _corner);
        host.Children.Add(ring);
        return host;
    }

    /// <summary>进度条：左标签 + 右侧读数 + 4px 条；形态用设置里的显式选择（优先于全局 Shape）。</summary>
    FrameworkElement BuildBarRow(AccountRow row)
    {
        if (!row.Meter) return BuildInfoLine(row);

        var host = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock label = Text(row.Label, Math.Max(10, _style.FontSize - 2), 0.7, false);
        TextBlock value = Text(MeterText(row), Math.Max(10, _style.FontSize - 2), 0.55, false);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(value, 1);
        header.Children.Add(label);
        header.Children.Add(value);
        host.Children.Add(header);

        var bar = new CardProgressBar { Margin = new Thickness(0, 3, 0, 0), Shape = _shape };
        bar.ApplyStyle(_style);
        bar.Value = row.Total > 0 ? Math.Max(0, Math.Min(1, row.Current / row.Total)) : 0;
        host.Children.Add(bar);
        return host;
    }

    /// <summary>纯文本数据行：左标签贴左、右读数贴右，两种样式共用。</summary>
    FrameworkElement BuildInfoLine(AccountRow row)
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock label = Text(row.Label, Math.Max(10, _style.FontSize - 2), 0.7, false);
        TextBlock value = Text(row.Text ?? "", Math.Max(10, _style.FontSize - 3), 0.5, false);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(value, 1);
        grid.Children.Add(label);
        grid.Children.Add(value);
        return grid;
    }

    static string MeterText(AccountRow row) =>
        row.Total > 0 ? $"{Count(row.Current)} / {Count(row.Total)}" : Count(row.Current);

    static string Count(double value) =>
        ((long)Math.Round(Math.Max(0, value))).ToString(CultureInfo.InvariantCulture);

    // ==================== 刷新 ====================

    async Task RefreshAsync()
    {
        if (_busy || _disposed) return;
        _busy = true;
        int generation = ++_refreshGeneration;
        _sourceState.Begin();
        UpdateFooter();
        // 入口捕获 token：隐藏 / 重建时 _cts 会被 Cancel（再次显示还会换新实例）。
        CancellationToken token = _cts.Token;
        try
        {
            if (_game == AccountExtras.GameKuro)
                await RefreshKuroAsync(token);
            else if (MiHoYoProvider.IsMiHoYo(_game))
                await RefreshMiHoYoAsync(token);
            else
                await RefreshSklandAsync(token);
        }
        catch (OperationCanceledException)
        {
            // 卡片被隐藏 / 重建时取消刷新，属于正常生命周期收尾。
            Log.Debug("账号卡刷新已取消");
        }
        catch (Exception ex)
        {
            FailFor(token, "读取异常: " + ex.Message);
            Log.Warn($"账号卡读取失败: {ex.Message}");
        }
        finally
        {
            if (generation == _refreshGeneration) _busy = false;
        }
    }

    /// <summary>方舟 / 终末地：森空岛链路；凭据统一解密后再用，salt 自动 refresh 回写前重新加密。</summary>
    async Task RefreshSklandAsync(CancellationToken token)
    {
        AccountSecret cred = AccountSecrets.ResolveSecret(_extras.Cred, "登录凭据");
        AccountSecret salt = AccountSecrets.ResolveSecret(_extras.Salt, "登录密钥");
        if (!cred.Usable || !salt.Usable)
        {
            FailFor(token, cred.State == AccountSecretState.Missing || salt.State == AccountSecretState.Missing
                ? "还没登录：点设置里的「扫码登录」，或从剪贴板导入。"
                : FirstUnusable(cred, salt));
            return;
        }

        using var client = new SklandClient(cred.Plain, salt.Plain);
        if (_game == AccountExtras.GameEndfield)
        {
            (SklandBindings bindings, string bindingsError) = await client.GetBindingsAsync(token);
            await RefreshEndfieldAsync(client, bindings, bindingsError, token);
        }
        else
        {
            SklandBindings bindings = null;
            string bindingsError = null;
            if (string.IsNullOrWhiteSpace(_extras.Uid))
                (bindings, bindingsError) = await client.GetBindingsAsync(token);
            await RefreshArknightsAsync(client, bindings, bindingsError, token);
        }

        // salt 过期时 SklandClient 已自动 refresh 并重试；新 salt 必须重新 DPAPI 加密后再写回本地。
        if (!string.Equals(client.CurrentSalt, salt.Plain, StringComparison.Ordinal))
        {
            string refreshedSalt = client.CurrentSalt;
            string stored = AccountSecrets.ProtectPlain(refreshedSalt);
            if (stored.Length == 0)
            {
                Log.Warn("账号卡：刷新后的 salt 加密失败，保留旧值（不会写明文）");
                return;
            }
            IfNotDisposed(() => PersistCredentialFields(extras => extras.Salt = stored), token);
        }
    }

    /// <summary>取第一个不可用凭据的原因（错误文案只含字段名，不含凭据内容）。</summary>
    static string FirstUnusable(params AccountSecret[] secrets)
    {
        foreach (AccountSecret secret in secrets)
            if (!secret.Usable) return secret.Error;
        return "凭据不可用";
    }

    async Task RefreshArknightsAsync(
        SklandClient client, SklandBindings bindings, string bindingsError, CancellationToken token)
    {
        try
        {
            string uid = _extras.Uid;
            if (string.IsNullOrWhiteSpace(uid))
            {
                SklandBinding role = bindings is null ? null : bindings.Arknights;
                if (role is null || role.Uid.Length == 0)
                {
                    FailFor(token, bindingsError ?? "绑定列表中没有方舟角色");
                    return;
                }
                uid = role.Uid;
                IfNotDisposed(() => PersistCredentialFields(extras => extras.Uid = uid), token);
            }

            (string json, string error) = await client.GetArknightsInfoAsync(uid, token);
            if (json is null) { FailFor(token, error ?? "读取方舟数据失败"); return; }

            AccountSnapshot snapshot = AccountSnapshot.Parse(json, out string parseError);
            if (snapshot is null) { FailFor(token, parseError ?? "方舟响应解析失败"); return; }
            IfNotDisposed(() => ApplyArknights(snapshot), token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FailFor(token, "方舟读取异常: " + ex.Message);
        }
    }

    async Task RefreshEndfieldAsync(
        SklandClient client, SklandBindings bindings, string bindingsError, CancellationToken token)
    {
        try
        {
            SklandBinding role = bindings is null ? null : bindings.Endfield;
            if (role is null)
            {
                FailFor(token, bindingsError ?? "绑定列表中没有终末地角色");
                return;
            }

            // userId 必须取 teenager.userId；用方舟角色 uid 会 403 / code 10001。
            (string userId, string teenagerError) = await client.GetTeenagerUserIdAsync(token);
            if (userId is null) { FailFor(token, teenagerError ?? "未取到 teenager userId"); return; }

            (string json, string error) = await client.GetEndfieldCardAsync(
                role.RoleId, role.ServerId, userId, token);
            if (json is null) { FailFor(token, error ?? "读取终末地数据失败"); return; }

            EndfieldSnapshot snapshot = EndfieldSnapshot.Parse(json, out string parseError);
            if (snapshot is null) { FailFor(token, parseError ?? "终末地响应解析失败"); return; }
            IfNotDisposed(() => ApplyEndfield(snapshot), token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FailFor(token, "终末地读取异常: " + ex.Message);
        }
    }

    async Task RefreshKuroAsync(CancellationToken token)
    {
        try
        {
            AccountSecret kuroToken = AccountSecrets.ResolveSecret(_extras.KuroToken, "库街区 token");
            if (!kuroToken.Usable)
            {
                FailFor(token, kuroToken.State == AccountSecretState.Missing ? "未填写库街区 token" : kuroToken.Error);
                return;
            }

            (KuroSnapshot snapshot, string error) = await KuroProvider.FetchAsync(
                kuroToken.Plain, _extras.KuroRoleId, _extras.KuroServerId, _extras.KuroDevCode, token);
            if (snapshot is null) { FailFor(token, error ?? "读取鸣潮数据失败"); return; }
            IfNotDisposed(() => ApplyKuro(snapshot), token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FailFor(token, "鸣潮读取异常: " + ex.Message);
        }
    }

    async Task RefreshMiHoYoAsync(CancellationToken token)
    {
        try
        {
            AccountSecret cookie = AccountSecrets.ResolveSecret(_extras.MiCookie, "米游社 Cookie");
            if (!cookie.Usable)
            {
                FailFor(token, cookie.State == AccountSecretState.Missing ? "未填写米游社 Cookie" : cookie.Error);
                return;
            }

            (MiHoYoSnapshot snapshot, string error) = await MiHoYoProvider.FetchAsync(
                _game, cookie.Plain, _extras.MiRoleId, _extras.MiServer, _extras.MiAppVersion, token);
            if (snapshot is null) { FailFor(token, error ?? "读取米游社数据失败"); return; }
            IfNotDisposed(() => ApplyMiHoYo(snapshot), token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FailFor(token, "米游社读取异常: " + ex.Message);
        }
    }

    // ==================== 回填 ====================

    void ApplyArknights(AccountSnapshot snapshot)
    {
        _loaded = true;
        _sourceState.Succeed(DateTime.UtcNow);
        _failure = "";
        _name.Text = snapshot.DisplayName;
        _meta.Text = snapshot.Meta;
        ApplyRows(snapshot.Rows);

        if (!snapshot.SixStarReliable && !_sixStarNoticeLogged)
        {
            _sixStarNoticeLogged = true;
            Log.Warn("方舟 player/info 缺少可信的 charInfoMap.rarity，六星数显示为「—」");
        }
        _detail.Text = snapshot.Detail ?? "";
        UpdateFooter();
    }

    void ApplyEndfield(EndfieldSnapshot snapshot)
    {
        _loaded = true;
        _sourceState.Succeed(DateTime.UtcNow);
        _failure = "";
        _name.Text = snapshot.DisplayName;
        _meta.Text = snapshot.Meta;
        ApplyRows(snapshot.Rows);
        _detail.Text = snapshot.Detail ?? "";
        UpdateFooter();
    }

    void ApplyKuro(KuroSnapshot snapshot)
    {
        _loaded = true;
        _sourceState.Succeed(DateTime.UtcNow);
        _failure = "";
        _name.Text = snapshot.DisplayName;
        _meta.Text = snapshot.Meta;
        ApplyRows(snapshot.Rows);
        _detail.Text = snapshot.Detail ?? "";
        UpdateFooter();
    }

    void ApplyMiHoYo(MiHoYoSnapshot snapshot)
    {
        _loaded = true;
        _sourceState.Succeed(DateTime.UtcNow);
        _failure = "";
        _name.Text = snapshot.DisplayName;
        _meta.Text = snapshot.Meta;
        ApplyRows(snapshot.Rows);
        _detail.Text = snapshot.Detail ?? "";
        bool unverifiedFields = snapshot.Game == AccountExtras.GameStarRail || snapshot.Game == AccountExtras.GameZenless;
        if (unverifiedFields && !_unverifiedFieldsLogged)
        {
            _unverifiedFieldsLogged = true;
            Log.Warn("账号卡：" + snapshot.GameLabel + " 的便笺字段未在调研文档中核实，当前按 current_X / max_X 结构配对展示");
        }
        UpdateFooter();
    }

    void FailFor(CancellationToken token, string reason)
    {
        if (token.IsCancellationRequested || _disposed) return;
        Fail(reason);
    }

    void Fail(string reason)
    {
        _failure = string.IsNullOrWhiteSpace(reason) ? "读取失败" : reason;
        _sourceState.Fail(_failure);
        Log.Warn($"账号卡读取失败({AccountExtras.GameLabelOf(_game)}): {_failure}");
        IfNotDisposed(() =>
        {
            if (!_loaded)
            {
                _name.Text = _game switch
                {
                    AccountExtras.GameEndfield => "Endmin.—",
                    AccountExtras.GameArknights => "Dr.—",
                    _ => "—"
                };
                _meta.Text = "";
                _rowsHost.Children.Clear();
                _detail.Text = "";
            }
            UpdateFooter();
        });
    }

    /// <summary>失败原因直接写状态行，同时保留刷新说明。</summary>
    void UpdateFooter() =>
        _status.Text = CardSourceState.Combine(
            _sourceState.Describe(DateTime.UtcNow, TimeSpan.FromMinutes(6)),
            "每 5 分钟刷新 · 设置中可重试");

    void IfNotDisposed(Action action, CancellationToken token = default)
    {
        if (_disposed || token.IsCancellationRequested) return;
        void Apply() { if (!_disposed && !token.IsCancellationRequested) action(); }
        if (Dispatcher.CheckAccess()) Apply();
        else Dispatcher.BeginInvoke((Action)Apply);
    }
}
