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
    public string Cred = "";
    public string Salt = "";
    public string Uid = "";
}

/// <summary>
/// 森空岛账号状态卡：用户自行提供 cred/salt，只读拉取 binding + player/info 与终末地 card/detail。
/// 不实现签到/战斗/写接口；两个游戏各自解析、各自失败，原因进对应区块状态行与日志。
/// </summary>
public sealed class AccountCard : RichCardModuleBase, ICardSettingsModule, ICardEditorSection,
                                  ICardSelfTest, ICardSummary
{
    public const string SettingsKey = "account";

    public override string Kind => "account";
    public override string DisplayName => "森空岛 · 账号状态";
    public override string Icon => Icons.Agent;
    public override int Order => 40;
    public override bool NeedsMouseInput => true;

    public override FrameworkElement CreateContent(CardRenderContext context)
        => new AccountView(context.Settings, context.Config);

    public void InitializeCard(CardSettings config)
    {
        if (config is null) return;
        AccountExtras extras = config.ExtrasAs<AccountExtras>(SettingsKey);
        extras.Cred = (extras.Cred ?? "").Trim();
        extras.Salt = (extras.Salt ?? "").Trim();
        extras.Uid = (extras.Uid ?? "").Trim();
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        AccountExtras extras = config.ExtrasAs<AccountExtras>(SettingsKey);
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = "只读展示明日方舟与终末地数据，不会签到或修改账号。点「扫码登录」用森空岛 App 扫一下即可，不用再找浏览器请求头。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.65,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var loginState = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Opacity = 0.6 };
        var scan = new Button { Content = "扫码登录", Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left };
        var loginRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        loginRow.Children.Add(scan);
        loginRow.Children.Add(loginState);
        panel.Children.Add(loginRow);

        var cred = new TextBox { Text = extras.Cred ?? "", Margin = new Thickness(0, 0, 0, 6) };
        var salt = new TextBox { Text = extras.Salt ?? "", Margin = new Thickness(0, 0, 0, 6) };
        var uid = new TextBox { Text = extras.Uid ?? "", Width = 160 };
        panel.Children.Add(Label("登录凭据（cred）"));
        panel.Children.Add(cred);
        panel.Children.Add(Label("凭据密钥（salt）"));
        panel.Children.Add(salt);
        panel.Children.Add(new TextBlock
        {
            Text = "扫码登录会自动填好这两项；也可以手动粘贴。cred 与 salt 都是只读凭据，只保存在本机。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.55,
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 4)
        });

        var uidRow = new StackPanel { Orientation = Orientation.Horizontal };
        uidRow.Children.Add(new TextBlock { Text = "方舟 UID", Width = 72, VerticalAlignment = VerticalAlignment.Center });
        uidRow.Children.Add(uid);
        var auto = new Button { Content = "自动识别", Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(8, 0, 0, 0) };
        var test = new Button { Content = "测试连接", Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(6, 0, 0, 0) };
        var state = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.65 };
        uidRow.Children.Add(auto);
        uidRow.Children.Add(test);
        uidRow.Children.Add(state);
        panel.Children.Add(uidRow);

        void Commit()
        {
            extras.Cred = (cred.Text ?? "").Trim();
            extras.Salt = (salt.Text ?? "").Trim();
            extras.Uid = (uid.Text ?? "").Trim();
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        }

        scan.Click += (s, e) =>
        {
            var dialog = new QrLoginDialog(Window.GetWindow(panel), settings?.Style);
            bool ok = dialog.ShowDialog() == true;
            if (!ok)
            {
                loginState.Text = "已取消";
                return;
            }
            cred.Text = dialog.Cred;
            salt.Text = dialog.Salt;
            loginState.Text = "登录成功，凭据已回填";
        };

        cred.TextChanged += (s, e) => Commit();
        salt.TextChanged += (s, e) => Commit();
        uid.TextChanged += (s, e) => Commit();

        auto.Click += async (s, e) =>
        {
            auto.IsEnabled = false;
            state.Text = "获取中…";
            using var client = new SklandClient(cred.Text, salt.Text);
            (string foundUid, string nick, string error) =
                await client.FindArknightsUidAsync(CancellationToken.None);
            if (foundUid is null) state.Text = error ?? "未找到角色";
            else
            {
                uid.Text = foundUid;
                state.Text = string.IsNullOrWhiteSpace(nick) ? foundUid : $"{nick} ({foundUid})";
            }
            auto.IsEnabled = true;
        };

        test.Click += async (s, e) =>
        {
            test.IsEnabled = false;
            state.Text = "连接中…";
            using var client = new SklandClient(cred.Text, salt.Text);
            if (string.IsNullOrWhiteSpace(uid.Text))
            {
                (string found, string nick, string findError) = await client.FindArknightsUidAsync(CancellationToken.None);
                if (found is null) { state.Text = findError ?? "凭据无效"; test.IsEnabled = true; return; }
                uid.Text = found;
                state.Text = string.IsNullOrWhiteSpace(nick) ? "已识别 " + found : "已连接：" + nick;
            }
            else
            {
                (string json, string error) = await client.GetArknightsInfoAsync(uid.Text.Trim(), CancellationToken.None);
                if (json is null) state.Text = error ?? "连接失败";
                else
                {
                    AccountSnapshot snapshot = AccountSnapshot.Parse(json, out string parseError);
                    state.Text = snapshot is null ? (parseError ?? "数据解析失败")
                        : $"已连接：{snapshot.DisplayName} Lv.{snapshot.Level}";
                }
            }
            test.IsEnabled = true;
        };
        return panel;
    }

    static TextBlock Label(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 4, 0, 2),
        Opacity = 0.7
    };

    public string Validate(CardSettings config) => null;

    public string Summary(CardSettings config)
    {
        AccountExtras extras = config is null ? new AccountExtras() : config.ExtrasAs<AccountExtras>(SettingsKey);
        return string.IsNullOrWhiteSpace(extras.Uid) ? "森空岛 · 未绑定" : "森空岛 · " + extras.Uid;
    }

    public string RunSelfTest()
    {
        try
        {
            // 方舟：昵称在 status.name；六星只认 charInfoMap[charId].rarity（0 基，5 = 六星）。
            // char_9 不在 chars 里，不应被计入；chars[].rarity 恒为 0，也不能被当成六星。
            const string arkSample = """
                {"code":0,"data":{"status":{"name":"芮星阑#0822","level":120,"uid":"12345678","ap":{"current":42,"completeRecoveryTime":1760000000}},"chars":[{"charId":"char_1","rarity":0},{"charId":"char_2","rarity":0},{"charId":"char_3","rarity":0}],"charInfoMap":{"char_1":{"rarity":5},"char_2":{"rarity":3},"char_3":{"rarity":5},"char_9":{"rarity":5}}}}
                """;
            AccountSnapshot ark = AccountSnapshot.Parse(arkSample, out string arkError);
            if (arkError is not null || ark is null) return "账号卡：方舟快照解析失败: " + (arkError ?? "空快照");
            if (ark.NickName != "芮星阑#0822") return "账号卡：昵称没有从 data.status.name 读取";
            if (ark.DisplayName != "Dr.芮星阑#0822") return "账号卡：方舟大字前缀不是 Dr.";
            if (ark.Level != 120 || ark.Uid != "12345678") return "账号卡：方舟等级 / UID 解析失败";
            if (ark.CharCount != 3) return "账号卡：干员数量没有保留";
            if (ark.SixStarCount != 2) return $"账号卡：charInfoMap 六星映射错误（得到 {ark.SixStarCount}，期望 2）";
            if (!ark.SixStarReliable) return "账号卡：charInfoMap 存在时六星数应标记为可信";

            // 缺 charInfoMap 的旧响应：不崩、保留干员数、六星标记为不可信（UI 显示「—」）。
            const string legacySample = """
                {"code":0,"data":{"status":{"name":"旧账号","level":1},"chars":[{"rarity":6},{"rarity":0}]}}
                """;
            AccountSnapshot legacy = AccountSnapshot.Parse(legacySample, out string legacyError);
            if (legacyError is not null || legacy is null) return "账号卡：缺失 charInfoMap 的兜底解析失败";
            if (legacy.NickName != "旧账号" || legacy.CharCount != 2) return "账号卡：缺失 charInfoMap 时干员数 / 昵称没有保留";
            if (legacy.SixStarReliable) return "账号卡：缺失 charInfoMap 时六星数不应标记为可信";
            if (legacy.SixStarCount != 1) return "账号卡：缺失 charInfoMap 时没有按 chars[].rarity 兜底";

            // 终末地：data.detail.base 解析。
            const string endfieldSample = """
                {"code":0,"data":{"detail":{"base":{"name":"芮星阑","level":57,"worldLevel":3,"charNum":12,"weaponNum":4,"docNum":2,"serverName":"官服","roleId":"1459015012"},"chars":[{},{},{}]}}}
                """;
            EndfieldSnapshot endfield = EndfieldSnapshot.Parse(endfieldSample, out string endfieldError);
            if (endfieldError is not null || endfield is null) return "账号卡：终末地 base 解析失败";
            if (endfield.DisplayName != "Endmin.芮星阑") return "账号卡：终末地大字前缀不是 Endmin.";
            if (endfield.Level != 57 || endfield.WorldLevel != 3) return "账号卡：终末地等级 / 世界等级解析失败";
            if (endfield.CharCount != 12 || endfield.WeaponNum != 4 || endfield.DocNum != 2)
                return "账号卡：终末地干员 / 武器 / 密档数量解析失败";
            if (endfield.ServerName != "官服" || endfield.RoleId != "1459015012")
                return "账号卡：终末地服务器 / roleId 解析失败";

            // 终末地数量兜底：base 计数为 0 时用 detail.chars 的长度。
            const string endfieldFallback = """
                {"code":0,"data":{"detail":{"base":{"name":"芮星阑","level":1,"charNum":0},"chars":[{},{}]}}}
                """;
            EndfieldSnapshot fallback = EndfieldSnapshot.Parse(endfieldFallback, out string fallbackError);
            if (fallbackError is not null || fallback is null) return "账号卡：终末地兜底解析失败";
            if (fallback.CharCount != 2) return "账号卡：终末地干员数没有用 detail.chars 兜底";

            // 绑定列表：真实结构是 data.list[] 按游戏分组（终末地可能排在方舟前），
            // 必须按 appCode 分组，不能把方舟 uid 当成终末地 userId / roleId。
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
            if (bindings.Arknights.NickName != "芮星阑#0822") return "账号卡：方舟绑定条目的昵称解析失败";
            if (bindings.Endfield is null) return "账号卡：没有按 appCode 认出终末地角色";
            if (bindings.Endfield.RoleId != "1459015012" || bindings.Endfield.ServerId != "1")
                return "账号卡：终末地 defaultRole 的 roleId / serverId 解析失败";
            if (bindings.Endfield.NickName != "芮星阑" || bindings.Endfield.Level != 57)
                return "账号卡：终末地昵称 / 等级解析失败";
            if (bindings.All.Count != 3) return "账号卡：绑定列表条目数不对（应含方舟 1 + 终末地 2）";

            // 2.47.0：扫码登录的二维码必须稳定生成（固定 v4-L，33×33）。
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
}

/// <summary>
/// 方舟 player/info 的展示快照。解析与 UI 分离，便于离线自检。
/// 昵称来自 data.status.name；稀有度只信 data.charInfoMap[charId].rarity（0 基，5 = 六星）。
/// </summary>
public sealed class AccountSnapshot
{
    public string NickName = "";
    public int Level;
    public string Uid = "";
    public int ApCurrent;
    public string ApRecoverAt = "";
    public int CharCount;
    public int SixStarCount;
    /// <summary>六星数是否来自可信来源（charInfoMap）；false 时 UI 显示「—」而不是假的 0。</summary>
    public bool SixStarReliable;

    /// <summary>卡片大字：Dr. + 游戏内玩家名（真实值在 data.status.name）。</summary>
    public string DisplayName => "Dr." + (string.IsNullOrWhiteSpace(NickName) ? "未知账号" : NickName);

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
                // 昵称只在 status.name 里；旧代码读 nickName 并默认「博士」，会把真实名字盖掉。
                NickName = SklandJson.String(status, "name"),
                Level = SklandJson.Int(status, "level"),
                Uid = SklandJson.StringOrNumber(status, "uid")
            };

            if (status.TryGetProperty("ap", out JsonElement ap))
            {
                snapshot.ApCurrent = SklandJson.Int(ap, "current");
                long ts = SklandJson.Long(ap, "completeRecoveryTime");
                if (ts > 0)
                {
                    try
                    {
                        snapshot.ApRecoverAt = DateTimeOffset.FromUnixTimeSeconds(ts)
                            .LocalDateTime.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
                    }
                    catch (ArgumentException ex)
                    {
                        Log.Debug($"账号卡理智恢复时间解析失败: {ex.Message}");
                    }
                }
            }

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
                    // 旧响应没有 charInfoMap 时才用 chars[].rarity 兜底（真实账号里恒为 0，不可信）。
                    if (!hasCharInfoMap && SklandJson.Int(character, "rarity") >= 6) fallbackSix++;
                }
            }

            // 只有拿到 chars[] 的 charId 才能把 charInfoMap 过滤成“已拥有干员”；
            // 没有 chars 时整张 map 含未拥有角色，统计会偏高，宁可显示「—」。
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
            return snapshot;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }
}

/// <summary>
/// 终末地 card/detail 的展示快照：主数据在 data.detail.base，
/// 干员数缺失时用 detail.chars 的长度兜底。
/// </summary>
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

    /// <summary>卡片大字：Endmin. + 游戏内玩家名。</summary>
    public string DisplayName => "Endmin." + (string.IsNullOrWhiteSpace(Name) ? "未知账号" : Name);

    public static EndfieldSnapshot Parse(string json, out string error)
    {
        error = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json ?? "");
            JsonElement root = doc.RootElement;
            int code = SklandJson.Code(root);
            if (code != 0) { error = SklandJson.Message(root, $"森空岛业务错误 {code}"); return null; }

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

            if (snapshot.CharCount <= 0)
                snapshot.CharCount = ArrayLength(detail, "chars");
            return snapshot;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    static int ArrayLength(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? value.GetArrayLength()
            : 0;
}

/// <summary>账号卡界面：上方方舟块、下方终末地块；两块各自失败、各自显示原因。</summary>
internal sealed class AccountView : Grid
{
    readonly Settings _settings;
    readonly CardSettings _config;
    readonly AccountExtras _extras;
    readonly StyleSettings _style;
    readonly TextBlock _arkName;
    readonly TextBlock _arkMeta;
    readonly TextBlock _arkStats;
    readonly TextBlock _arkStatus;
    readonly TextBlock _endName;
    readonly TextBlock _endMeta;
    readonly TextBlock _endStats;
    readonly TextBlock _endStatus;
    readonly TextBlock _status;
    readonly DispatcherTimer _timer;

    CancellationTokenSource _cts = new();
    bool _busy;
    bool _disposed;
    bool _arkLoaded;
    bool _endLoaded;
    bool _sixStarNoticeLogged;
    string _arkFailure = "";
    string _endFailure = "";

    public AccountView(Settings settings, CardSettings config)
    {
        _settings = settings ?? new Settings();
        _config = config;
        _style = _settings.Style ?? new StyleSettings();
        _extras = config is null ? new AccountExtras() : config.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);

        Width = Math.Max(320, Math.Min(500, _style.FixedWidth > 0 ? _style.FixedWidth : 390));
        Background = Brushes.Transparent;
        Margin = new Thickness(Math.Max(12, _style.Padding), 8, Math.Max(12, _style.Padding), 8);

        var panel = new StackPanel();
        panel.Children.Add(Text("森空岛 · 账号状态", Math.Max(10, _style.FontSize - 3), 0.6, false));

        // 方舟块
        TextBlock arkTitle = Text("明日方舟", Math.Max(10, _style.FontSize - 3), 0.6, true);
        arkTitle.Margin = new Thickness(0, 6, 0, 0);
        panel.Children.Add(arkTitle);
        _arkName = Text("Dr.", _style.FontSize + 6, 1.0, true);
        _arkName.Margin = new Thickness(0, 2, 0, 2);
        panel.Children.Add(_arkName);
        _arkMeta = Text("", Math.Max(10, _style.FontSize - 2), 0.65, false);
        panel.Children.Add(_arkMeta);
        _arkStats = Text("", _style.FontSize, 0.85, false);
        _arkStats.Margin = new Thickness(0, 5, 0, 1);
        panel.Children.Add(_arkStats);
        _arkStatus = Text("", Math.Max(9, _style.FontSize - 4), 0.45, false);
        panel.Children.Add(_arkStatus);

        Color foreground = CardPalette.TryColor(_style.Foreground, Colors.White);
        panel.Children.Add(new Border
        {
            Height = 1,
            Margin = new Thickness(0, 8, 0, 8),
            Background = CardPalette.Brush(foreground, 0.16)
        });

        // 终末地块
        TextBlock endTitle = Text("终末地", Math.Max(10, _style.FontSize - 3), 0.6, true);
        panel.Children.Add(endTitle);
        _endName = Text("Endmin.", _style.FontSize + 6, 1.0, true);
        _endName.Margin = new Thickness(0, 2, 0, 2);
        panel.Children.Add(_endName);
        _endMeta = Text("", Math.Max(10, _style.FontSize - 2), 0.65, false);
        panel.Children.Add(_endMeta);
        _endStats = Text("", _style.FontSize, 0.85, false);
        _endStats.Margin = new Thickness(0, 5, 0, 1);
        panel.Children.Add(_endStats);
        _endStatus = Text("", Math.Max(9, _style.FontSize - 4), 0.45, false);
        panel.Children.Add(_endStatus);

        _status = Text("等待森空岛数据…", Math.Max(9, _style.FontSize - 4), 0.45, false);
        _status.Margin = new Thickness(0, 6, 0, 0);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        panel.Children.Add(_status);

        Children.Add(panel);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(5) };
        _timer.Tick += (s, e) => _ = RefreshAsync();
        Loaded += (s, e) =>
        {
            // 隐藏后再次显示时，上一轮已取消的视图不能一直停在"已销毁"状态。
            if (_disposed)
            {
                _disposed = false;
                _cts = new CancellationTokenSource();
            }
            _ = RefreshAsync();
            _timer.Start();
        };
        Unloaded += (s, e) =>
        {
            _timer.Stop();
            _disposed = true;
            _cts.Cancel();
        };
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

    async Task RefreshAsync()
    {
        if (_busy || _disposed) return;
        _busy = true;
        // 入口捕获 token：隐藏 / 重建时 _cts 会被 Cancel（再次显示还会换新实例），
        // 整轮刷新必须用同一个 token，否则旧刷新会误用新 token 继续发请求。
        CancellationToken token = _cts.Token;
        try
        {
            if (string.IsNullOrWhiteSpace(_extras.Cred) || string.IsNullOrWhiteSpace(_extras.Salt))
            {
                FailArknights("未配置森空岛凭据（设置里扫码登录）");
                FailEndfield("未配置森空岛凭据（设置里扫码登录）");
                return;
            }

            using var client = new SklandClient(_extras.Cred, _extras.Salt);

            // 绑定列表两个块都要用，一次刷新只取一次；取失败不影响"已填 UID"的方舟读取。
            SklandBindings bindings;
            string bindingsError;
            (bindings, bindingsError) = await client.GetBindingsAsync(token);

            await RefreshArknightsAsync(client, bindings, bindingsError, token);
            await RefreshEndfieldAsync(client, bindings, bindingsError, token);

            // salt 过期时 SklandClient 已自动 refresh 并重试；把新 salt 写回本地，
            // 下次启动 / 5 分钟刷新不必再换一次。失败路径不写，避免覆盖用户刚填的凭据。
            if (!string.Equals(client.CurrentSalt, _extras.Salt, StringComparison.Ordinal))
            {
                string refreshedSalt = client.CurrentSalt;
                IfNotDisposed(() =>
                {
                    _extras.Salt = refreshedSalt;
                    if (_config is not null) _config.SetExtras(AccountCard.SettingsKey, _extras);
                });
            }
        }
        catch (OperationCanceledException)
        {
            // 卡片被隐藏 / 重建时取消刷新，属于正常生命周期收尾。
            Log.Debug("账号卡刷新已取消");
        }
        catch (Exception ex)
        {
            FailArknights("读取异常: " + ex.Message);
            FailEndfield("读取异常: " + ex.Message);
            Log.Warn($"账号卡读取失败: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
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
                    FailArknights(bindingsError ?? "绑定列表中没有方舟角色");
                    return;
                }
                uid = role.Uid;
                _extras.Uid = uid;
                IfNotDisposed(() =>
                {
                    if (_config is not null) _config.SetExtras(AccountCard.SettingsKey, _extras);
                });
            }

            (string json, string error) = await client.GetArknightsInfoAsync(uid, token);
            if (json is null) { FailArknights(error ?? "读取方舟数据失败"); return; }

            AccountSnapshot snapshot = AccountSnapshot.Parse(json, out string parseError);
            if (snapshot is null) { FailArknights(parseError ?? "方舟响应解析失败"); return; }
            IfNotDisposed(() => ApplyArknights(snapshot));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FailArknights("方舟读取异常: " + ex.Message);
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
                FailEndfield(bindingsError ?? "绑定列表中没有终末地角色");
                return;
            }

            // userId 必须取 teenager.userId；用方舟角色 uid 会 403 / code 10001。
            (string userId, string teenagerError) = await client.GetTeenagerUserIdAsync(token);
            if (userId is null) { FailEndfield(teenagerError ?? "未取到 teenager userId"); return; }

            (string json, string error) = await client.GetEndfieldCardAsync(
                role.RoleId, role.ServerId, userId, token);
            if (json is null) { FailEndfield(error ?? "读取终末地数据失败"); return; }

            EndfieldSnapshot snapshot = EndfieldSnapshot.Parse(json, out string parseError);
            if (snapshot is null) { FailEndfield(parseError ?? "终末地响应解析失败"); return; }
            IfNotDisposed(() => ApplyEndfield(snapshot));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FailEndfield("终末地读取异常: " + ex.Message);
        }
    }

    void ApplyArknights(AccountSnapshot snapshot)
    {
        _arkLoaded = true;
        _arkFailure = "";
        _arkName.Text = snapshot.DisplayName;
        _arkMeta.Text = string.IsNullOrEmpty(snapshot.Uid)
            ? $"Lv.{snapshot.Level}"
            : $"Lv.{snapshot.Level} · UID {snapshot.Uid}";

        string six = snapshot.SixStarReliable
            ? snapshot.SixStarCount.ToString(CultureInfo.InvariantCulture)
            : "—";
        _arkStats.Text = $"理智 {snapshot.ApCurrent} · 干员 {snapshot.CharCount} · 六星 {six}";

        string status = string.IsNullOrWhiteSpace(snapshot.ApRecoverAt)
            ? "森空岛只读数据"
            : $"理智回满 {snapshot.ApRecoverAt}";
        if (!snapshot.SixStarReliable)
        {
            status += " · 响应缺少可信的 charInfoMap，六星数不可用";
            if (!_sixStarNoticeLogged)
            {
                _sixStarNoticeLogged = true;
                Log.Warn("方舟 player/info 缺少可信的 charInfoMap.rarity，六星数显示为「—」");
            }
        }
        _arkStatus.Text = status;
        UpdateFooter();
    }

    void ApplyEndfield(EndfieldSnapshot snapshot)
    {
        _endLoaded = true;
        _endFailure = "";
        _endName.Text = snapshot.DisplayName;

        string meta = $"Lv.{snapshot.Level} · 世界等级 {snapshot.WorldLevel}";
        if (!string.IsNullOrWhiteSpace(snapshot.ServerName)) meta += " · " + snapshot.ServerName;
        _endMeta.Text = meta;
        _endStats.Text = $"干员 {snapshot.CharCount} · 武器 {snapshot.WeaponNum} · 密档 {snapshot.DocNum}";
        _endStatus.Text = "森空岛只读数据";
        UpdateFooter();
    }

    void FailArknights(string reason)
    {
        _arkFailure = string.IsNullOrWhiteSpace(reason) ? "读取失败" : reason;
        Log.Warn($"账号卡方舟读取失败: {_arkFailure}");
        IfNotDisposed(() =>
        {
            if (!_arkLoaded)
            {
                _arkName.Text = "Dr.—";
                _arkMeta.Text = "";
                _arkStats.Text = "";
            }
            _arkStatus.Text = _arkFailure;
            UpdateFooter();
        });
    }

    void FailEndfield(string reason)
    {
        _endFailure = string.IsNullOrWhiteSpace(reason) ? "读取失败" : reason;
        Log.Warn($"账号卡终末地读取失败: {_endFailure}");
        IfNotDisposed(() =>
        {
            if (!_endLoaded)
            {
                _endName.Text = "Endmin.—";
                _endMeta.Text = "";
                _endStats.Text = "";
            }
            _endStatus.Text = _endFailure;
            UpdateFooter();
        });
    }

    /// <summary>两个块各自的失败原因都汇总到底部状态行，避免"一块安静地坏着"。</summary>
    void UpdateFooter()
    {
        var parts = new List<string>();
        if (_arkFailure.Length > 0) parts.Add("方舟：" + _arkFailure);
        if (_endFailure.Length > 0) parts.Add("终末地：" + _endFailure);
        parts.Add("森空岛只读 · 每 5 分钟刷新");
        _status.Text = string.Join("；", parts);
    }

    void IfNotDisposed(Action action)
    {
        if (_disposed) return;
        if (Dispatcher.CheckAccess()) action();
        else Dispatcher.BeginInvoke(action);
    }
}
