# 库洛 / 米哈游账号信息：更便捷的凭据获取路径

> 只读调研 + 文档，未修改 `src/**`。调研时间 **2026-11-14**，代码快照 2.49.1。
> 依据来源：仓库现有实现（带行号）、`docs/research/kuro-account-data-research.md`、`docs/research/mihoyo-account-data-research.md`。
> **证据分级**：**已核实** = 本仓库代码或既有调研文档带一手出处；**未核实** = 仅社区口径/推断，落地前必须实测；**不可行** = 被条款或协议语义否定。
>
> 本文只讨论「用户自己账号的只读数据」。所有方案都以 **用户在本机粘贴自己从已登录会话复制的凭据** 为前提，不代登录、不托管、不云同步。

---

## 0. 结论（先看这个）

| # | 结论 | 级别 |
| --- | --- | --- |
| 1 | **库洛可以把「3 个必填字段」压成「粘贴 1 次 token」。** 已有 `POST /user/role/findRoleList {gameId:3}` 用 token 换 `roleId` / `serverId` / `roleName`，用户不必再抓包找 roleId 与 32 位 serverId。**这是全篇 ROI 最高的一项。** | 端点：已核实（既有调研 §接口表）；调用成功：未实测 |
| 2 | **米哈游可以把「Cookie + role_id + server」压成「粘贴整段 Cookie」。** 从 Cookie 串里正则取出 `ltoken_v2` / `ltuid_v2`，再调角色列表接口拿 `role_id` / `region`。**角色列表端点本身未实测**（无登录态），需一次带 cookie 的验证。 | 字段名：已核实；端点：未核实 |
| 3 | **扫码只在森空岛成立，且已经做了。** 库街区「生成登录二维码 + 轮询」**没有公开接口**（既有调研明确「未证实」）；米游社有 `createQRLogin` 但链路是「建码→轮询→login_ticket→stoken→cookie_token」4 跳，失败面比粘贴大。 | 库洛：不可行；米游社：可行但低 ROI |
| 4 | **不应做「读浏览器 Cookie 数据库」。** Chrome 127+ 的 App-Bound Encryption 需要注入浏览器进程才能解密；技术上滑向"反编译/注入"，条款上踩「反向工程 / 修改运行中的指令」，且一旦被浏览器更新打断就是长期维护负担。 | 不可行（我方主动排除） |
| 5 | **顺手发现的现存问题：Account 的凭据是明文落盘的。** Chat 的 API Key 走 `SecretStore`（DPAPI），而 `KuroToken` / `MiCookie` / `Cred` / `Salt` 直接进 `settings.json`。这比"更便捷"更该先修。 | 已核实（代码） |

---

## 1. 现状：用户现在要填什么

`src/Plugins/Account/AccountCard.cs`：

| 平台 | 字段 | 必填 | 用户从哪来 | 代码 |
| --- | --- | --- | --- | --- |
| 森空岛（明日方舟/终末地） | `Cred`、`Salt`、`Uid` | 2（Uid 可空） | **扫码自动回填**，也可手贴 | `:360-399` |
| 鸣潮（库街区） | `KuroToken`、`KuroRoleId`、`KuroServerId`、`KuroDevCode` | 3（devCode 可空） | 全部手贴；roleId/serverId 要抓包 | `:402-431` |
| 米哈游（原神/星铁/绝区零） | `MiCookie`、`MiRoleId`、`MiServer`、`MiAppVersion` | 3（appVersion 有默认值） | 手贴 Cookie + 查 role_id/区服 | `:434-470` |

```csharp
// AccountCard.cs:402-415（鸣潮）
var token    = Field(extras.KuroToken);
var roleId   = Field(extras.KuroRoleId);
var serverId = Field(extras.KuroServerId);
var devCode  = Field(extras.KuroDevCode);
host.Children.Add(Label("库街区 token"));
host.Children.Add(Label("鸣潮角色 roleId"));
host.Children.Add(Label("区服 serverId"));
host.Children.Add(Label("设备码 devCode（可留空自动生成）"));
```

痛点排序（按用户卡住的比例估）：
1. **`serverId`**（32 位十六进制）——肉眼无法验证，填错接口**不报错只返回空数据**（`KuroProvider.cs:41` 注释已写明），用户只会看到"没数据"。
2. **`roleId`**（游戏内 UID）——要去游戏里翻或看抓包。
3. **米哈游 `role_id` + `server`**——同样要抓 `/binding` 或看别人的教程。
4. Cookie 本身很长，容易复制少一段。

> 所以"更便捷"的真正目标不是"少点两下"，而是**消灭两个需要抓包才能得到的字段**。

---

## 2. 路径对比

| 路径 | 可行性 | 需要网页/App | 条款风险 | 成本 | 结论 |
| --- | --- | --- | --- | --- | --- |
| A1 手工填全部字段（现状） | 已核实可用 | 需要（用户自己 F12） | 无（用户自担） | 0 | 保留为兜底 |
| A2 **只贴 token / 只贴 Cookie，角色由接口反查** | **库洛已核实端点；米哈游未核实** | 需要一次 | 低 | 低（1 个新请求 + 1 个解析器） | **推荐** |
| A3 剪贴板一键导入（自动识别形态） | 可行 | 需要一次 | 低 | 低 | **推荐（与 A2 同一实现）** |
| A4 cURL 导入（DevTools → Copy as cURL） | 可行 | 需要一次 | 低 | 低 | **推荐（对库洛尤其顺）** |
| A5 米游社扫码（createQRLogin） | 可行但链路 4 跳 | 不需要网页 | 低（官方登录流程） | 中高（4 请求 + 轮询 + 换票） | 二期，ROI 低于 A2 |
| A6 库街区扫码 | **不可行** | — | — | — | 不立项 |
| A7 读浏览器 Cookie 数据库 | **不可行（主动排除）** | 不需要 | **高**（注入/解密） | 高 | 不做 |
| A8 第三方托管登录（插件作者服务器代登录） | **不可行** | — | **高**（转让账号控制权） | — | 不做 |

依据：
- 库街区扫码：既有调研原文「扫码登录：未证实（❓）……未检索到任何『生成登录二维码 + 轮询状态』的接口」，并指出社区"在线登录"是把手机号+验证码交给插件作者服务器（`kuro-account-data-research.md:71`）。
- 库街区登录触发极验：`getSmsCode` 可能返回 `geeTest`，社区实现内置极验求解 ——「属绕过风控，本方案不采用」(`:48`)。
- 排除反编译/注入与托管：`kuro-account-data-research.md:86`。
- 米游社扫码链路：`mihoyo-account-data-research.md:33-39`（`createQRLogin` → `login_ticket`（约 30 分钟）→ `stoken/ltoken` → `getCookieAccountInfoBySToken` → `cookie_token`）。

---

## 3. 重点：字段映射

### 3.1 库洛：token → roleId / serverId / 昵称

```text
输入：库街区 token（JWT 形态，形如 eyJhbGciOi...，也可能来自 data.token）
      也可能粘的是 "token: xxx" 或 cURL 里的 -H 'token: xxx'

POST https://api.kurobbs.com/user/role/findRoleList
body: {"gameId":3}                      // 战双=2，鸣潮=3
header: token: <那段 token>

输出（社区口径字段）：
  roleList[] → { roleId, roleName, serverId, serverName, gameLevel }
```

映射到设置字段：

| 设置字段 | 来源 | 备注 |
| --- | --- | --- |
| `KuroToken` | 用户粘贴 | 去空白、去 `Bearer ` 前缀、去引号 |
| `KuroRoleId` | `roleList[0].roleId` | 多角色时让用户选（下拉），不要默认取第一个 |
| `KuroServerId` | `roleList[0].serverId` | 32 位 hex；**必须原样**，大小写不敏感但不要截断 |
| `KuroDevCode` | 留空 | 现状已「可留空自动生成」，不动 |

失败分支：
- `code != 0` 或 `msg` 含"登录"→ token 失效（有效期约两个月，`kuro-account-data-research.md:49`）→ 文案「token 已失效，请重新复制」。
- `code == 0` 但 `roleList` 为空 → 「这个账号没有绑定鸣潮角色」。
- 网络失败 → 「无法连接库街区」。

> **用户视角的收益**：从"打开 F12 → 找 Network → 找 roleBox 请求 → 抄 roleId 和 32 位 serverId"变成"复制 token → 点粘贴"。

### 3.2 米哈游：Cookie → ltoken_v2 / ltuid_v2 / role_id / server

Cookie 串里可能的键（`mihoyo-account-data-research.md:50-58`）：

| Cookie 键 | 用途 | 备注 |
| --- | --- | --- |
| `ltoken_v2` | 查战绩主力 | `v2_` 前缀；改密码即失效 |
| `ltuid_v2` | 账号 UID | 与 `ltoken_v2` 配对 |
| `cookie_token` / `cookie_token_v2` | 战绩接口 | 与 ltoken 二选一 |
| `ltmid_v2` / `mid` | 账号标识 | |
| `stoken` / `stuid` | 权限最高（等同账号读写） | **不建议收集**；若用户粘了，只保留 ltoken 系、丢弃 stoken |

解析规则（建议）：
1. 按 `;` 切分，再按第一个 `=` 切 key/value（value 里可能有 `=`，只切第一个）。
2. 只保留白名单键（上表除 `stoken`/`stuid` 外），**其余键一律丢弃后再拼回**——这样即使整段 Cookie 里有敏感项也不会被存。
3. 校验：至少要有 `ltoken_v2` + `ltuid_v2`，或 `cookie_token`。否则报「这段内容里没有可用的登录凭据」。

角色反查（**未核实，需一次实测**）：

```text
GET https://api-takumi-record.mihoyo.com/binding/api/getUserGameRolesByCookie
header: Cookie: ltoken_v2=...; ltuid_v2=...
→ data.list[] { game_uid, nickname, region, game_biz, level }
```

映射：

| 设置字段 | 来源 |
| --- | --- |
| `MiCookie` | 白名单重建后的 `ltoken_v2=...; ltuid_v2=...` |
| `MiRoleId` | `list[].game_uid`（按 `game_biz` 过滤当前所选游戏） |
| `MiServer` | `list[].region`（如 `cn_gf01` / `cn_qd01`） |
| `MiAppVersion` | 不动（有默认值 2.56.1） |

> ⚠️ 该端点是否要求 `DS` 头、是否对 `ltoken_v2` 生效，**本次无法验证**（无登录态）。落地前必须抓一次真实请求。若它要求 DS，则本路径退化为「仍需手填 role_id」，此时只保留 A3/A4 的"少复制几次"收益。

### 3.3 输入形态自动识别（剪贴板 / cURL 的核心）

一个解析器，按优先级匹配 5 种形态，任一种命中即返回结构化结果：

| 形态 | 判定 | 提取 |
| --- | --- | --- |
| cURL | 以 `curl ` 开头（可带 `curl.exe`）| 逐个 `-H 'k: v'` 提取；`-b 'a=b; c=d'` 当 Cookie |
| Cookie 串 | 含 `=` 与 `;`，且键名命中米哈游白名单 | 见 §3.2 |
| 库街区 token | 三段式 JWT（两个 `.`，首段 `eyJ` 开头） | 整串 → `KuroToken` |
| JSON 片段 | 以 `{` 开头且能解析出 `data.token` / `token` | 取字段 |
| 纯文本兜底 | 以上都不中 | **不猜**，报「无法识别这段内容」并给出示例 |

cURL 解析要注意（都是真实用户会踩的）：
- Windows 下 DevTools 复制出来是 `curl "https://..." ^` 带 `^` 续行，或 PowerShell 的 `` ` `` 续行 → 先统一去掉行尾续行符。
- 头的引号可能是 `'` 或 `"`，也可能是 `$'...'`（bash ANSI-C）。
- 可能带 `--compressed`、`-H 'accept: */*'` 等无关头 → 只挑白名单键。

---

## 4. 失败文案（直接可用）

| 场景 | 文案 |
| --- | --- |
| 剪贴板为空 | 「剪贴板里没有文本。」 |
| 形态无法识别 | 「没认出这段内容。可以复制整段 Cookie、库街区 token，或在 DevTools 里用 Copy as cURL。」 |
| Cookie 缺关键键 | 「这段 Cookie 里没有 `ltoken_v2`/`ltuid_v2`，请确认复制的是已登录状态下的完整 Cookie。」 |
| token 失效 | 「库街区 token 已失效（有效期约两个月），请重新复制。」 |
| 角色列表为空 | 「这个账号没有绑定该游戏的角色。」 |
| 角色列表请求失败 | 「查询角色失败：<原因>。可以手动填 roleId 与区服绕过。」 |
| 多角色 | 「该账号有 N 个角色，请选择要显示的一个。」（下拉，不要默认） |
| 成功 | 「已识别并填入：<角色名> · <区服>。」（不显示 token/cookie 任何片段） |

---

## 5. 安全边界（必须遵守）

| 项 | 要求 | 现状 |
| --- | --- | --- |
| 落盘加密 | 所有凭据字段（`KuroToken`/`MiCookie`/`Cred`/`Salt`）走 `SecretStore.Protect`（DPAPI CurrentUser），落盘形如 `dpapi:<base64>` | **未做到**：`AccountCard.cs:38-70` 全是裸 `string` |
| 读取解密 | 读设置时 `SecretStore.IsProtected` → `TryUnprotect`，失败显示「凭据无法解密（换了 Windows 用户？）」 | 参照 `ChatSettings.cs:60-73` |
| 日志 | **任何级别都不打印**凭据、Cookie、token、cURL 原文；只打印"解析成功/失败 + 失败类型" | 需在解析器里硬约束 |
| 云同步 | 不做。凭据不出本机 | 现状满足 |
| 明文兜底 | `SecretStore.TryUnprotect` 对无前缀值按明文返回（`SecretStore.cs:81-85`），迁移期可接受，但**下次保存必须重新加密** | 参照 `ChatSettings.cs:113-115` 的迁移写法 |
| 浏览器 DB | 不做（见 §2-A7） | — |
| `stoken` | 即使用户粘了也不保存（权限等同账号读写） | — |

> 顺带说明：`SecretStore.Protect` 失败时返回 `""`（见我的另一个审阅条目），调用方**必须**判空并提示"加密失败，未保存"，不能把空串当成功写入——否则会静默清掉用户凭据。

---

## 6. 建议的实现顺序（ROI 排序）

| 顺序 | 事项 | 最小版本 | 为什么排这里 |
| --- | --- | --- | --- |
| 1 | **凭据 DPAPI 化** | 4 个字段读/写接 `SecretStore`，加一条自检（Protect→Unprotect 往返 + 明文迁移） | 安全问题优先于便利性；改动小、可独立提交 |
| 2 | **剪贴板/cURL 解析器 + 「从剪贴板导入」按钮** | 纯函数 `TryParseCredential(string text) → (kind, fields, error)`，先只做形态识别与字段提取，**不自动请求** | 无网络依赖、可单测、失败文案可控 |
| 3 | **库洛 token → findRoleList 自动填 roleId/serverId** | 一个 POST + 角色下拉；失败回落到手填 | ROI 最高：直接消灭 32 位 serverId |
| 4 | 米哈游 Cookie → 角色列表 | 需先完成 §3.2 的实测；失败回落手填 | 未核实，放第 4 |
| 5 | 米游社扫码 | 仅当 1–4 上线后仍有用户要求 | 链路长、维护成本高 |

**不建议做的顺序**：先做扫码。扫码看起来"最省事"，但对库洛不可行、对米哈游是 4 跳链路，而 1–3 加起来的工作量更小、覆盖面更大（1 次粘贴对两个平台都生效）。

---

## 7. 证据与出处

仓库内（只读引用）：
- `src/Plugins/Account/AccountCard.cs:38-70`（凭据字段定义，明文）
- `src/Plugins/Account/AccountCard.cs:360-399`（森空岛扫码已实现）
- `src/Plugins/Account/AccountCard.cs:402-470`（库洛/米哈游 4 字段手填）
- `src/Plugins/Account/Providers/KuroProvider.cs:41,56-57,179`（serverId 错不报错、返回空数据）
- `src/Plugins/Account/Providers/MiHoYoProvider.cs:46-58,80-82`（便笺走 Cookie、不带 DS）
- `src/Plugins/Chat/ChatSettings.cs:60-73,88,113-115`（DPAPI 的正确用法与迁移）
- `src/Contracts/Core/SecretStore.cs:55,76-99`（Protect/Unprotect 语义）
- `docs/research/kuro-account-data-research.md:41-49,56-58,71,79,86,97-112`
- `docs/research/mihoyo-account-data-research.md:33-39,50-58,114-146`

外部（未核实，落地前需实测）：
- `POST https://api.kurobbs.com/user/role/findRoleList`（token → roleList）
- `POST https://api.kurobbs.com/gamer/role/list`（gameId=3 → 角色卡片信息）
- `GET https://api-takumi-record.mihoyo.com/binding/api/getUserGameRolesByCookie`（cookie → 角色列表）

## 8. 本文边界

- **没有**任何真实账号凭据，所以涉及"用 token/cookie 换角色"的两条链路全部标 **未实测**；本文只证明"路径存在且字段可映射"，不证明"现在一定能调通"。
- 条款风险引用自既有调研的结论（库洛 4.4.3/4.4.5/2.4.3/4.6），未重新逐条核对用户协议原文。
- 成本按"一个人、按本仓库现有风格（零依赖手写）"估算，不含评审与截图验证时间。
