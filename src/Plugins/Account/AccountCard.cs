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

    public string Cred = "";
    public string Salt = "";
    public string Uid = "";
    /// <summary>卡片显示哪个游戏：arknights / endfield。只显示一个，未选中的游戏完全不请求。</summary>
    public string Game = GameArknights;

    /// <summary>只允许两个已知游戏；空 / 未知值回落到方舟，避免脏配置让卡片变成空白。</summary>
    public static string NormalizeGame(string value) =>
        string.Equals((value ?? "").Trim(), GameEndfield, StringComparison.OrdinalIgnoreCase)
            ? GameEndfield
            : GameArknights;
}

/// <summary>
/// 森空岛账号状态卡：用户自行提供 cred/salt，只读拉取所选游戏的动态数据。
/// 方舟走 player/info，终末地走 binding + teenager + card/detail；不实现签到/战斗/写接口。
/// 只显示一个游戏（<see cref="AccountExtras.Game"/>），失败原因进卡片状态行与日志。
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
        extras.Game = AccountExtras.NormalizeGame(extras.Game);
        config.SetExtras(SettingsKey, extras);
    }

    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        AccountExtras extras = config.ExtrasAs<AccountExtras>(SettingsKey);
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = "只读展示所选游戏的动态数据，不会签到或修改账号。点「扫码登录」用森空岛 App 扫一下即可，不用再找浏览器请求头。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.65,
            Margin = new Thickness(0, 0, 0, 6)
        });

        // 只显示一个游戏：切换后 Extras 变化 → 宿主重建卡片，未选中的游戏完全不会发起请求。
        var game = new ComboBox
        {
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 2)
        };
        game.Items.Add("明日方舟");
        game.Items.Add("终末地");
        game.SelectedIndex = AccountExtras.NormalizeGame(extras.Game) == AccountExtras.GameEndfield ? 1 : 0;
        game.SelectionChanged += (s, e) =>
        {
            extras.Game = game.SelectedIndex == 1 ? AccountExtras.GameEndfield : AccountExtras.GameArknights;
            config.SetExtras(SettingsKey, extras);
            onChanged?.Invoke();
        };
        panel.Children.Add(Label("显示游戏"));
        panel.Children.Add(game);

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
        if (AccountExtras.NormalizeGame(extras.Game) == AccountExtras.GameEndfield) return "森空岛 · 终末地";
        return string.IsNullOrWhiteSpace(extras.Uid) ? "森空岛 · 明日方舟 · 未绑定" : "森空岛 · 明日方舟 · " + extras.Uid;
    }

    public string RunSelfTest()
    {
        try
        {
            // 显示游戏：只允许 arknights / endfield，脏值回落到方舟。
            if (new AccountExtras().Game != AccountExtras.GameArknights) return "账号卡：Game 默认值不是 arknights";
            if (AccountExtras.NormalizeGame(" ENDFIELD ") != AccountExtras.GameEndfield)
                return "账号卡：Game 归一化没有识别终末地";
            if (AccountExtras.NormalizeGame("unknown") != AccountExtras.GameArknights)
                return "账号卡：未知 Game 没有回落到方舟";
            var gameCard = new CardSettings { Kind = "account" };
            gameCard.SetExtras(AccountCard.SettingsKey, new AccountExtras { Game = "ENDFIELD" });
            new AccountCard().InitializeCard(gameCard);
            if (gameCard.ExtrasAs<AccountExtras>(AccountCard.SettingsKey).Game != AccountExtras.GameEndfield)
                return "账号卡：InitializeCard 没有归一化 Game";

            // 方舟：昵称在 status.name；六星只认 charInfoMap[charId].rarity（0 基，5 = 六星）；
            // 动态数据（理智上限 / 每日 / 每周 / 剿灭 / 公招）缺字段时给 0，仍可正常显示。
            // char_9 不在 chars 里，不应被计入；chars[].rarity 恒为 0，也不能被当成六星。
            const string arkSample = """
                {"code":0,"data":{"status":{"name":"芮星阑#0822","level":120,"uid":"12345678","ap":{"current":181,"max":199,"completeRecoveryTime":1760000000}},"routine":{"daily":{"current":3,"total":5},"weekly":{"current":9,"total":12}},"campaign":{"reward":{"current":0,"total":1750}},"recruit":[{"startTs":0,"finishTs":4102444800,"state":0},{"startTs":0,"finishTs":4102444800,"state":0},{"startTs":0,"finishTs":0,"state":0},{"startTs":0,"finishTs":0,"state":0}],"chars":[{"charId":"char_1","rarity":0},{"charId":"char_2","rarity":0},{"charId":"char_3","rarity":0}],"charInfoMap":{"char_1":{"rarity":5},"char_2":{"rarity":3},"char_3":{"rarity":5},"char_9":{"rarity":5}}}}
                """;
            AccountSnapshot ark = AccountSnapshot.Parse(arkSample, out string arkError);
            if (arkError is not null || ark is null) return "账号卡：方舟快照解析失败: " + (arkError ?? "空快照");
            if (ark.NickName != "芮星阑#0822") return "账号卡：昵称没有从 data.status.name 读取";
            if (ark.DisplayName != "Dr.芮星阑#0822") return "账号卡：方舟大字前缀不是 Dr.";
            if (ark.Level != 120 || ark.Uid != "12345678") return "账号卡：方舟等级 / UID 解析失败";
            if (ark.ApCurrent != 181 || ark.ApMax != 199) return "账号卡：理智 current / max 解析失败";
            if (ark.DailyCurrent != 3 || ark.DailyTotal != 5) return "账号卡：每日任务解析失败";
            if (ark.WeeklyCurrent != 9 || ark.WeeklyTotal != 12) return "账号卡：每周任务解析失败";
            if (ark.CampaignCurrent != 0 || ark.CampaignTotal != 1750) return "账号卡：剿灭周奖励解析失败";
            if (ark.RecruitSlots != 4 || ark.RecruitBusy != 2) return "账号卡：公招槽位 / 进行中数量解析失败";
            if (string.IsNullOrEmpty(ark.RecruitNextAt)) return "账号卡：公招最近完成时间没有解析";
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

            // 终末地：base + 动态数据；curStamina / maxStamina 在真实响应里是字符串，必须容错。
            const string endfieldSample = """
                {"code":0,"data":{"detail":{"base":{"name":"芮星阑","level":57,"worldLevel":3,"charNum":12,"weaponNum":4,"docNum":2,"serverName":"官服","roleId":"1459015012"},"dungeon":{"curStamina":"394","maxStamina":"354","maxTs":"0"},"dailyMission":{"dailyActivation":40,"maxDailyActivation":100},"weeklyMission":{"score":7,"total":10},"bpSystem":{"curLevel":10,"maxLevel":60},"seekSuspicion":{"count":8660,"total":200000},"domain":[{},{}],"chars":[{},{},{}]}}}
                """;
            EndfieldSnapshot endfield = EndfieldSnapshot.Parse(endfieldSample, out string endfieldError);
            if (endfieldError is not null || endfield is null) return "账号卡：终末地 base 解析失败";
            if (endfield.DisplayName != "Endmin.芮星阑") return "账号卡：终末地大字前缀不是 Endmin.";
            if (endfield.Level != 57 || endfield.WorldLevel != 3) return "账号卡：终末地等级 / 世界等级解析失败";
            if (endfield.StaminaCurrent != 394 || endfield.StaminaMax != 354)
                return "账号卡：终末地理智（字符串数字）解析失败";
            if (endfield.DailyCurrent != 40 || endfield.DailyTotal != 100) return "账号卡：终末地每日活跃解析失败";
            if (endfield.WeeklyCurrent != 7 || endfield.WeeklyTotal != 10) return "账号卡：终末地每周任务解析失败";
            if (endfield.BpLevel != 10 || endfield.BpMaxLevel != 60) return "账号卡：终末地通行证等级解析失败";
            if (endfield.SeekCount != 8660 || endfield.SeekTotal != 200000) return "账号卡：终末地蚀像寻遗解析失败";
            if (endfield.DomainCount != 2) return "账号卡：终末地地区数量解析失败";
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
    /// <summary>理智上限（data.status.ap.max）；缺失时为 0，UI 只显示当前值。</summary>
    public int ApMax;
    public string ApRecoverAt = "";
    public int CharCount;
    public int SixStarCount;
    /// <summary>六星数是否来自可信来源（charInfoMap）；false 时 UI 显示「—」而不是假的 0。</summary>
    public bool SixStarReliable;

    // ===== 动态数据（优先于等级 / 角色数展示） =====
    public int DailyCurrent;
    public int DailyTotal;
    public int WeeklyCurrent;
    public int WeeklyTotal;
    public int CampaignCurrent;
    public int CampaignTotal;
    /// <summary>公开招募槽位总数（data.recruit 数组长度）。</summary>
    public int RecruitSlots;
    /// <summary>finishTs 还没到的槽位数（不猜 state 语义，只用时间判断“进行中”）。</summary>
    public int RecruitBusy;
    /// <summary>最近一次公招完成时间（本地 HH:mm）；没有进行中的槽位时为空。</summary>
    public string RecruitNextAt = "";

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
                snapshot.ApCurrent = SklandJson.IntLoose(ap, "current");
                snapshot.ApMax = SklandJson.IntLoose(ap, "max");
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

            // 每日 / 每周任务：数值可能是字符串，统一走 IntLoose。
            if (data.TryGetProperty("routine", out JsonElement routine) && routine.ValueKind == JsonValueKind.Object)
            {
                ReadPair(routine, "daily", out snapshot.DailyCurrent, out snapshot.DailyTotal);
                ReadPair(routine, "weekly", out snapshot.WeeklyCurrent, out snapshot.WeeklyTotal);
            }

            // 剿灭周奖励：data.campaign.reward = { current, total }。
            if (data.TryGetProperty("campaign", out JsonElement campaign)
                && campaign.ValueKind == JsonValueKind.Object
                && campaign.TryGetProperty("reward", out JsonElement reward)
                && reward.ValueKind == JsonValueKind.Object)
            {
                snapshot.CampaignCurrent = SklandJson.IntLoose(reward, "current");
                snapshot.CampaignTotal = SklandJson.IntLoose(reward, "total");
            }

            ParseRecruit(data, snapshot);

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

    static void ReadPair(JsonElement parent, string name, out int current, out int total)
    {
        current = 0;
        total = 0;
        if (!parent.TryGetProperty(name, out JsonElement node) || node.ValueKind != JsonValueKind.Object) return;
        current = SklandJson.IntLoose(node, "current");
        total = SklandJson.IntLoose(node, "total");
    }

    /// <summary>
    /// 公招 4 个槽位：只用 finishTs 与当前时间判断“进行中”，不猜 state 的枚举语义。
    /// 这样即使接口换了 state 取值，显示也不会突然全错。
    /// </summary>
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
        if (next != long.MaxValue) snapshot.RecruitNextAt = FormatClock(next);
    }

    static string FormatClock(long unixSeconds)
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

    // ===== 动态数据（优先于等级 / 角色数展示） =====
    /// <summary>detail.dungeon.curStamina / maxStamina：真实响应里是字符串。</summary>
    public int StaminaCurrent;
    public int StaminaMax;
    /// <summary>detail.dailyMission.dailyActivation / maxDailyActivation。</summary>
    public int DailyCurrent;
    public int DailyTotal;
    /// <summary>detail.weeklyMission.score / total。</summary>
    public int WeeklyCurrent;
    public int WeeklyTotal;
    /// <summary>detail.bpSystem.curLevel / maxLevel。</summary>
    public int BpLevel;
    public int BpMaxLevel;
    /// <summary>detail.seekSuspicion.count / total（蚀像寻遗）。</summary>
    public int SeekCount;
    public int SeekTotal;
    /// <summary>detail.domain 的地区数组长度；缺失为 0。</summary>
    public int DomainCount;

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

            // 动态数据：curStamina / maxStamina 是字符串，统一走 IntLoose；缺字段给 0 仍可显示。
            if (detail.TryGetProperty("dungeon", out JsonElement dungeon) && dungeon.ValueKind == JsonValueKind.Object)
            {
                snapshot.StaminaCurrent = SklandJson.IntLoose(dungeon, "curStamina");
                snapshot.StaminaMax = SklandJson.IntLoose(dungeon, "maxStamina");
            }
            if (detail.TryGetProperty("dailyMission", out JsonElement daily)
                && daily.ValueKind == JsonValueKind.Object)
            {
                snapshot.DailyCurrent = SklandJson.IntLoose(daily, "dailyActivation");
                snapshot.DailyTotal = SklandJson.IntLoose(daily, "maxDailyActivation");
            }
            if (detail.TryGetProperty("weeklyMission", out JsonElement weekly)
                && weekly.ValueKind == JsonValueKind.Object)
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

/// <summary>
/// 账号卡界面：只画 <see cref="AccountExtras.Game"/> 选中的那一个游戏。
/// 动态数据（理智 / 每日 / 每周 / 剿灭 / 通行证 / 蚀像寻遗）走 <see cref="CardProgressBar"/>，
/// 等级与数量退为小字；失败原因直接写底部状态行。
/// </summary>
internal sealed class AccountView : Grid
{
    /// <summary>一条进度行：右侧读数字 + 下面一条 CardProgressBar。</summary>
    sealed class Meter
    {
        public TextBlock Value;
        public CardProgressBar Bar;
    }

    readonly Settings _settings;
    readonly CardSettings _config;
    readonly AccountExtras _extras;
    readonly StyleSettings _style;
    /// <summary>当前显示的游戏（归一化后）：只建这一个块，另一个游戏完全不请求。</summary>
    readonly string _game;
    readonly TextBlock _name;
    readonly TextBlock _meta;
    readonly TextBlock _detail;
    readonly TextBlock _status;
    readonly DispatcherTimer _timer;
    readonly Dictionary<string, Meter> _meters = new(StringComparer.Ordinal);

    CancellationTokenSource _cts = new();
    bool _busy;
    bool _disposed;
    bool _loaded;
    bool _sixStarNoticeLogged;
    string _failure = "";

    public AccountView(Settings settings, CardSettings config)
    {
        _settings = settings ?? new Settings();
        _config = config;
        _style = _settings.Style ?? new StyleSettings();
        _extras = config is null ? new AccountExtras() : config.ExtrasAs<AccountExtras>(AccountCard.SettingsKey);
        _game = AccountExtras.NormalizeGame(_extras.Game);

        Width = Math.Max(320, Math.Min(500, _style.FixedWidth > 0 ? _style.FixedWidth : 390));
        Background = Brushes.Transparent;
        Margin = new Thickness(Math.Max(12, _style.Padding), 8, Math.Max(12, _style.Padding), 8);

        var panel = new StackPanel();
        panel.Children.Add(Text("森空岛 · 账号状态", Math.Max(10, _style.FontSize - 3), 0.6, false));
        panel.Children.Add(SectionTitle(IsEndfield ? "终末地" : "明日方舟"));

        _name = Text(IsEndfield ? "Endmin." : "Dr.", _style.FontSize + 6, 1.0, true);
        _name.Margin = new Thickness(0, 2, 0, 2);
        panel.Children.Add(_name);
        _meta = Text("", Math.Max(10, _style.FontSize - 2), 0.65, false);
        panel.Children.Add(_meta);

        // 只建当前游戏需要的进度行；切换游戏后 Extras 变化，宿主会重建整张卡片。
        if (IsEndfield)
        {
            AddMeter(panel, "stamina", "理智");
            AddMeter(panel, "daily", "每日活跃");
            AddMeter(panel, "weekly", "每周任务");
            AddMeter(panel, "bp", "通行证等级");
            AddMeter(panel, "seek", "蚀像寻遗");
        }
        else
        {
            AddMeter(panel, "ap", "理智");
            AddMeter(panel, "daily", "每日任务");
            AddMeter(panel, "weekly", "每周任务");
            AddMeter(panel, "campaign", "剿灭周奖励");
        }

        _detail = Text("", Math.Max(9, _style.FontSize - 4), 0.5, false);
        _detail.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(_detail);

        _status = Text("等待森空岛数据…", Math.Max(9, _style.FontSize - 4), 0.45, false);
        _status.Margin = new Thickness(0, 4, 0, 0);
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

    bool IsEndfield => _game == AccountExtras.GameEndfield;

    /// <summary>日志与状态行里的游戏名，避免两处各写一遍三元表达式。</summary>
    string GameLabel => IsEndfield ? "终末地" : "方舟";

    TextBlock SectionTitle(string text)
    {
        TextBlock title = Text(text, Math.Max(10, _style.FontSize - 3), 0.6, true);
        title.Margin = new Thickness(0, 6, 0, 0);
        return title;
    }

    /// <summary>一行「名称 ……… 读数」+ 下面一条进度条；读数由快照回填。</summary>
    void AddMeter(StackPanel panel, string key, string caption)
    {
        var header = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock captionBlock = Text(caption, Math.Max(10, _style.FontSize - 2), 0.7, false);
        TextBlock valueBlock = Text("—", Math.Max(10, _style.FontSize - 2), 0.55, false);
        valueBlock.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(valueBlock, 1);
        header.Children.Add(captionBlock);
        header.Children.Add(valueBlock);

        var bar = new CardProgressBar { Margin = new Thickness(0, 3, 0, 0) };
        bar.ApplyStyle(_style);

        panel.Children.Add(header);
        panel.Children.Add(bar);
        _meters[key] = new Meter { Value = valueBlock, Bar = bar };
    }

    /// <summary>0–1 进度由 CardProgressBar 自己夹取；这里只负责格式化读数。</summary>
    void SetMeter(string key, int current, int max)
    {
        if (!_meters.TryGetValue(key, out Meter meter)) return;
        string currentText = current.ToString(CultureInfo.InvariantCulture);
        string maxText = max.ToString(CultureInfo.InvariantCulture);
        meter.Value.Text = max > 0 ? $"{currentText} / {maxText}" : currentText;
        meter.Bar.Value = max > 0 ? Math.Max(0, Math.Min(1, (double)current / max)) : 0;
    }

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
                Fail("未配置森空岛凭据（设置里扫码登录）");
                return;
            }

            using var client = new SklandClient(_extras.Cred, _extras.Salt);

            // 只请求当前选中的游戏：终末地必须先拿绑定角色；方舟只有没填 UID 时才需要绑定。
            if (IsEndfield)
            {
                (SklandBindings endfieldBindings, string endfieldError) = await client.GetBindingsAsync(token);
                await RefreshEndfieldAsync(client, endfieldBindings, endfieldError, token);
            }
            else
            {
                SklandBindings bindings = null;
                string bindingsError = null;
                if (string.IsNullOrWhiteSpace(_extras.Uid))
                    (bindings, bindingsError) = await client.GetBindingsAsync(token);
                await RefreshArknightsAsync(client, bindings, bindingsError, token);
            }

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
            Fail("读取异常: " + ex.Message);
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
                    Fail(bindingsError ?? "绑定列表中没有方舟角色");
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
            if (json is null) { Fail(error ?? "读取方舟数据失败"); return; }

            AccountSnapshot snapshot = AccountSnapshot.Parse(json, out string parseError);
            if (snapshot is null) { Fail(parseError ?? "方舟响应解析失败"); return; }
            IfNotDisposed(() => ApplyArknights(snapshot));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Fail("方舟读取异常: " + ex.Message);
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
                Fail(bindingsError ?? "绑定列表中没有终末地角色");
                return;
            }

            // userId 必须取 teenager.userId；用方舟角色 uid 会 403 / code 10001。
            (string userId, string teenagerError) = await client.GetTeenagerUserIdAsync(token);
            if (userId is null) { Fail(teenagerError ?? "未取到 teenager userId"); return; }

            (string json, string error) = await client.GetEndfieldCardAsync(
                role.RoleId, role.ServerId, userId, token);
            if (json is null) { Fail(error ?? "读取终末地数据失败"); return; }

            EndfieldSnapshot snapshot = EndfieldSnapshot.Parse(json, out string parseError);
            if (snapshot is null) { Fail(parseError ?? "终末地响应解析失败"); return; }
            IfNotDisposed(() => ApplyEndfield(snapshot));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Fail("终末地读取异常: " + ex.Message);
        }
    }

    void ApplyArknights(AccountSnapshot snapshot)
    {
        _loaded = true;
        _failure = "";
        _name.Text = snapshot.DisplayName;
        _meta.Text = string.IsNullOrEmpty(snapshot.Uid)
            ? $"Lv.{snapshot.Level}"
            : $"Lv.{snapshot.Level} · UID {snapshot.Uid}";

        SetMeter("ap", snapshot.ApCurrent, snapshot.ApMax);
        SetMeter("daily", snapshot.DailyCurrent, snapshot.DailyTotal);
        SetMeter("weekly", snapshot.WeeklyCurrent, snapshot.WeeklyTotal);
        SetMeter("campaign", snapshot.CampaignCurrent, snapshot.CampaignTotal);

        var detail = new List<string>();
        if (!string.IsNullOrWhiteSpace(snapshot.ApRecoverAt)) detail.Add($"理智回满 {snapshot.ApRecoverAt}");
        if (snapshot.RecruitSlots > 0)
        {
            detail.Add(snapshot.RecruitBusy > 0
                ? $"公招 {snapshot.RecruitBusy}/{snapshot.RecruitSlots} 进行中"
                  + (string.IsNullOrEmpty(snapshot.RecruitNextAt) ? "" : $" · 最近 {snapshot.RecruitNextAt}")
                : $"公招 {snapshot.RecruitSlots} 槽空闲");
        }

        string six = snapshot.SixStarReliable
            ? snapshot.SixStarCount.ToString(CultureInfo.InvariantCulture)
            : "—";
        detail.Add($"干员 {snapshot.CharCount} · 六星 {six}");
        if (!snapshot.SixStarReliable && !_sixStarNoticeLogged)
        {
            _sixStarNoticeLogged = true;
            Log.Warn("方舟 player/info 缺少可信的 charInfoMap.rarity，六星数显示为「—」");
        }
        _detail.Text = string.Join(" · ", detail);
        UpdateFooter();
    }

    void ApplyEndfield(EndfieldSnapshot snapshot)
    {
        _loaded = true;
        _failure = "";
        _name.Text = snapshot.DisplayName;

        string meta = $"Lv.{snapshot.Level} · 世界等级 {snapshot.WorldLevel}";
        if (!string.IsNullOrWhiteSpace(snapshot.ServerName)) meta += " · " + snapshot.ServerName;
        _meta.Text = meta;

        SetMeter("stamina", snapshot.StaminaCurrent, snapshot.StaminaMax);
        SetMeter("daily", snapshot.DailyCurrent, snapshot.DailyTotal);
        SetMeter("weekly", snapshot.WeeklyCurrent, snapshot.WeeklyTotal);
        SetMeter("bp", snapshot.BpLevel, snapshot.BpMaxLevel);
        SetMeter("seek", snapshot.SeekCount, snapshot.SeekTotal);

        var detail = new List<string>
        {
            $"干员 {snapshot.CharCount} · 武器 {snapshot.WeaponNum} · 密档 {snapshot.DocNum}"
        };
        if (snapshot.DomainCount > 0) detail.Add($"地区 {snapshot.DomainCount}");
        _detail.Text = string.Join(" · ", detail);
        UpdateFooter();
    }

    void Fail(string reason)
    {
        _failure = string.IsNullOrWhiteSpace(reason) ? "读取失败" : reason;
        Log.Warn($"账号卡{GameLabel}读取失败: {_failure}");
        IfNotDisposed(() =>
        {
            if (!_loaded)
            {
                _name.Text = IsEndfield ? "Endmin.—" : "Dr.—";
                _meta.Text = "";
                _detail.Text = "";
            }
            UpdateFooter();
        });
    }

    /// <summary>只剩一个块：失败原因直接写状态行，同时保留刷新说明。</summary>
    void UpdateFooter() =>
        _status.Text = _failure.Length > 0
            ? _failure + "；森空岛只读 · 每 5 分钟刷新"
            : "森空岛只读 · 每 5 分钟刷新";

    void IfNotDisposed(Action action)
    {
        if (_disposed) return;
        if (Dispatcher.CheckAccess()) action();
        else Dispatcher.BeginInvoke(action);
    }
}
