# 《明日方舟》《明日方舟：终末地》账号数据读取方案调研

> 调研时间：2026-10-30
> 调研范围：**读取「自己的」账号数据**（用户自行提供登录态）
> 合规边界：仅基于公开资料与官方/半公开 HTTP 接口的**行为分析**，不涉及客户端反编译、不绕过加密与风控
> 交付物：方案对比 + 接口清单 + 风险结论（实现代码不在本次范围）

---

## 一、结论摘要（先看这段）

1. **两款游戏都"可以读"，但走的不是同一套接口，且都不需要碰游戏客户端协议。** 官方已经为玩家提供了自助查询入口（森空岛 App「个人中心 → 自助查询 → 寻访记录」，可查充值/寻访/源石记录），第三方方案本质是把**同一条官方链路自动化**，而不是"破解"。
2. **明日方舟：成熟度最高。** 两条链路都可用：
   - 森空岛 `player/info` → 干员/基建/肉鸽/剿灭等**近乎全量**账号快照（单次响应可达上万行）；
   - 官网 `inquiry/gacha` → **抽卡历史**，但存在**两代接口、保留期差异巨大**（见 4.2）。
3. **终末地：可用，但接口更"新"、更依赖角色级 token。** 国服角色卡片走 `zonai.skland.com/api/v1/game/endfield/card/detail`（2026-11-14 实测；旧的 `/web/v1` 已返回 403/10001），抽卡记录走 `ef-webview.hypergryph.com/api/record/*`；海外服域名换成 `zonai.skport.com` / `ef-webview.gryphline.com`，签名与参数结构同源。
4. **真正的技术门槛不是"能不能拿数据"，而是三件事**：① 鹰角通行证 → 森空岛 `cred` / 官网 `role_token` 的换取链；② 森空岛请求的 `cred + sign` 签名（V1/V2 两套）；③ token 生命周期短，必须设计刷新与增量同步。
5. **最大风险是合规而非技术。** 鹰角《使用许可及服务协议》（2025-07-25 版）明确禁止"反向工程"、"通过未经授权的第三方软件使用服务"、"复制客户端与服务器交互数据"，并把游戏数据所有权归鹰角。**结论：只做「本地、只读、用户自带凭据、不写操作」的工具；不要做托管式服务，不要碰签到/战斗等写接口。**
6. **历史数据是"易耗品"，这是方案设计的核心约束。** 方舟旧抽卡接口只保留 30 天/100 条，终末地只保留约 90 天。**接口只能"持续采集"，不能"事后回溯"**——所以"定时增量 + 本地归档"不是可选项，而是整个方案成立的前提。

---

## 二、账号与登录体系（所有方案的地基）

鹰角两款游戏共用**鹰角网络通行证**，森空岛与官网都是它的下游 OAuth 客户端。整条链路如下：

```
[登录方式]
  ① 手机号+密码   POST as.hypergryph.com/user/auth/v1/token_by_phone_password
  ② 手机验证码     POST as.hypergryph.com/general/v1/send_phone_code → /user/auth/v2/token_by_phone_code
  ③ 扫码（推荐）   POST as.hypergryph.com/general/v1/gen_scan/login {appCode}
                  → GET /general/v1/scan_status?scanId
                  → POST /user/auth/v1/token_by_scan_code {scanCode}
                          ↓ 得到「通行证 token（access_token）」
[森空岛线]  POST as.hypergryph.com/user/oauth2/v2/grant  {appCode: 4ca99fa6b56cc2ba, type: 0}
          → POST zonai.skland.com/api/v1/user/auth/generate_cred_by_code {code, kind: 1}
          → cred + cred_token（用户级凭据）
          → 之后所有 zonai.skland.com 请求带 cred + sign
[官网线]    POST as.hypergryph.com/user/oauth2/v2/grant {appCode: be36d44aa36bfb5b, type: 1}
          → 官网通行证 token（对应请求头 X-Account-Token）
          → POST binding-api-account-prod.hypergryph.com/account/binding/v1/u8_token_by_uid {uid, token}
          → 角色级 role_token（对应 X-Role-Token / 终末地抽卡的 token 参数）
          → POST ak.hypergryph.com/user/api/role/login {token: role_token}
          → Cookie: ak-user-center（官网抽卡接口必需）
```

要点：

- **`type: 0` 与 `type: 1` 的区别**：前者换取森空岛认证 code，后者换取官网通行证 token；两者用同一个通行证 token 换，产生不同下游身份。
- **`uid` 的两种含义**：森空岛侧是账号 UID；游戏内是角色 UID（方舟 8 位数字，终末地是 `roleId`）。终末地还额外需要 `serverId`，组合成 `sk-game-role: 3_{roleId}_{serverId}`。
- **`cred` 会过期**，可通过 `GET zonai.skland.com/api/v1/auth/refresh`（带 `cred` 头）刷新；`access_token` 有效期更短（社区反馈官服尤其短，B 服较长）。
- 第三方工具的通行做法是**扫码登录 + 本地保存 token**，避免让用户交出手机号密码。

---

## 三、四条技术路线对比

| 路线 | 做法 | 能拿到的数据 | 可行性 | 合规风险 | 维护成本 |
|---|---|---|---|---|---|
| **A. 森空岛 App 接口**（推荐主力） | 复刻森空岛 App 的 HTTP 请求（cred + sign） | 干员全量、基建、肉鸽、剿灭、理智、签到状态、角色卡片 | ★★★★★ | 中（协议"第三方软件"条款） | 中（签名算法变了要跟） |
| **B. 官网寻访记录接口**（推荐补充） | 复刻官网"寻访记录"页面请求 | 抽卡历史（分池分页） | ★★★★★ | 中低（官方自助查询的同类数据） | 低（接口稳定多年） |
| **C. 游戏客户端协议** | 直连 gameServer，需会话 token + seqNum 签名 | 理论全量（含写操作） | ★★ | **高**（明确违反 4.2(3)/6.2(15) 逆向条款） | 极高（每次更新都可能变） |
| **D. UI 自动化 / 截图 OCR** | ADB 点击 + 图像识别（MAA 路线） | 仅屏幕上可见的内容 | ★★★ | 低（不碰网络协议，但仍是"第三方软件"） | 高（适配 UI） |

**结论：A + B 组合即可覆盖"账号数据 + 抽卡历史"，C 应排除在本次方案之外（技术上可行但合规上不可接受），D 只作为接口失效时的兜底。**

量化评分（5 分制，权重按"个人只读工具"场景）：

| 维度（权重） | A 森空岛 | B 官网寻访 | C 客户端协议 | D UI 自动化 |
|---|---|---|---|---|
| 数据完整度（30%） | 5 | 3 | 5 | 2 |
| 稳定性（25%） | 4 | 5 | 1 | 3 |
| 合规风险（25%，越高越安全） | 3 | 4 | 1 | 3 |
| 实现/维护成本（20%，越高越省） | 4 | 5 | 1 | 2 |
| **加权总分** | **4.00** | **4.20** | **2.05** | **2.50** |

> 说明：B 单项分高是因为它只解决抽卡；实际方案应为 **B 打底 + A 补充档案**，合计覆盖度最高。

> 补充：本次调研**未检索到鹰角对外开放 API 平台或合作方 API 申请渠道**。若后续要做商业化产品，正确路径是联系鹰角商务，而不是继续使用半公开接口。

---

## 四、《明日方舟》接口清单

### 4.1 账号数据（森空岛）

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 |
|---|---|---|---|---|
| 绑定角色列表 | `https://zonai.skland.com/api/v1/game/player/binding` | GET | — | cred + sign |
| 账号 userId | `https://zonai.skland.com/api/v1/user/teenager` | GET | — | cred + sign |
| **角色完整数据** | `https://zonai.skland.com/api/v1/game/player/info?uid={uid}` | GET | uid | cred + sign |
| 肉鸽详情 | `https://zonai.skland.com/api/v1/game/arknights/rogue?uid=&targetUserId=&topicId=` | GET | uid、topicId | cred + sign |
| 签到（**写操作，本次不建议调用**） | `https://zonai.skland.com/api/v1/game/attendance` | POST | `{uid, gameId}` | cred + sign |

`player/info` 返回的可用字段（社区逆向整理 + dump 验证）：

| 区块 | 内容 |
|---|---|
| `status` | uid、昵称、等级、头像、注册时间戳、主线进度、理智 `ap.current`/`completeRecoveryTime`、助理 |
| `chars` | **全部干员**：等级、精英化、潜能、技能等级/专精、模组、获得时间 |
| `skins` | 全部时装 + 获得时间 |
| `assistChars` | 助战干员（含模组/专精） |
| `building` | 制造站、贸易站、宿舍、会客室（线索）、办公室（公招）、训练室、无人机、家具数、疲劳干员 |
| `recruit` | 公招 4 个栏位状态与刷新时间 |
| `campaign` / `tower` / `rogue` | 剿灭记录与周合成玉、保全派驻、集成战略 |
| `routine` | 每日/每周任务进度 |

### 4.2 抽卡历史（官网）

**是两代接口并存，选错会直接丢历史数据：**

| 代 | Endpoint | 鉴权 | 保留/分页 | 状态 |
|---|---|---|---|---|
| **旧（2023 及以前）** | `https://ak.hypergryph.com/user/api/inquiry/gacha?token=&page=` | token 走 query，无签名 | **仅近 30 天、最多 100 条**；一条 = 一次寻访批次（十连只算 1 条），故 100 条约等于 1000 抽 | 源码证据来自已归档项目，2026 年是否仍可用**未证实** |
| **新（森空岛整合后）** | `.../inquiry/gacha/cate` + `.../inquiry/gacha/history` | `X-Account-Token` + `X-Role-Token` + Cookie `ak-user-center` | 按卡池分类、游标分页（`gachaTs`+`pos`），`hasMore` 决定是否继续 | 2026 年多个活跃实现仍在使用 |

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 |
|---|---|---|---|---|
| 卡池分类列表 | `https://ak.hypergryph.com/user/api/inquiry/gacha/cate?uid={uid}` | GET | uid | `X-Account-Token` + `X-Role-Token` + Cookie `ak-user-center` |
| **抽卡记录（新）** | `https://ak.hypergryph.com/user/api/inquiry/gacha/history?uid=&category=&size=&gachaTs=&pos=` | GET | `category` 卡池类别、`size`（常用 100）、游标 | 同上 |
| 抽卡记录（旧） | `https://ak.hypergryph.com/user/api/inquiry/gacha?token=&page=` | GET | `token`、`page`；B 服加 `channelId=2` | token（无 header） |

数据语义（**做统计前必须知道**）：

- **1 条记录 = 1 次寻访批次**，不是 1 抽；十连在数据里是 1 条、内含 10 个干员。
- 旧接口 `chars[].rarity` 是 **0 基偏移**，展示时要 `+1` 才对应 3/4/5/6 星；新接口直接给 `rarity`。
- 记录里**只有卡池名，没有"是否标准寻访/是否共享保底"的标记**，跨池保底无法从数据判断，只能按同名卡池近似计算。
- 旧接口 token 来源：`https://web-api.hypergryph.com/account/info/hg`（官服）或 `/account/info/ak-b`（B 服）；**官服 token 有效期极短，B 服很长**（这也是定时任务更适合 B 服的原因）。

> ⚠️ 保留期是本主题最大的硬约束：**旧接口 30 天/100 条是官方明确行为**，新接口虽能分页拉取更早记录，但官方从未承诺保留期限（协议 5.5 明确"鹰角自行决定保存期间"）。**任何"完整抽卡史"都只能靠自建归档，不能指望接口回溯。**

---

## 五、《明日方舟：终末地》接口清单

游戏于 **2026-01-22 09:00 (UTC+8) 全球公测**（PC / PS5 / iOS / Android，Steam 版 2026-10-15 上架，支持跨平台账号同步），截至调研已运营约 9 个月。

- 账号体系与方舟共用鹰角通行证，但**数据接口是独立域名与独立结构**；
- 森空岛侧标识：`appCode = "endfield"`，数字 appId = `3`（即 `sk-game-role: 3_{roleId}_{serverId}` 的前缀）；
- 区服：国服（官服 / B 服）+ 国际服（Asia / Americas-Europe），**国服与国际服数据不互通**；
  - 官服角色在森空岛**自动绑定**，B 服需手动输入角色信息验证（官方客服口径）；
  - 国际服对应社区端是 Skport（`skport.com`），不是森空岛。

### 5.1 角色数据（森空岛）

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 |
|---|---|---|---|---|
| **角色卡片（全量）** | `https://zonai.skland.com/api/v1/game/endfield/card/detail?roleId=&serverId=&userId=` | GET | roleId、serverId、userId | cred + sign + `sk-game-role` |
| 战争回响 | `https://zonai.skland.com/api/v1/game/endfield/card/war-echoes?roleId=&serverId=&userId=&seasonId=` | GET | 同上 | cred + sign |
| 签到（写操作） | `https://zonai.skland.com/web/v1/game/endfield/attendance` | POST | —（需 `sk-game-role` 头） | cred + sign + `sk-game-role` |

`card/detail` 的 `detail` 结构：

| 区块 | 内容 |
|---|---|
| `base` | roleId、昵称、服务器、权限等阶、探索等级 `worldLevel`、经验、性别、头像、干员数/武器数/文档数、创建时间、最后登录、数据保存时间 |
| `chars[]` | 干员 id/名称/立绘、稀有度、职业、元素、武器类型、技能；`level`、`evolvePhase`（0–4）、`potentialLevel`（0–5）、`userSkills`、护甲/护手/配件、`weapon`（等级/`refineLevel`/`breakthroughLevel`）、`ownTs` |
| `spaceShip.rooms[]` | 基建房间类型与等级 |
| `domain[]` | 地区等级、据点等级、收集进度（谜质/储藏箱/灵感点/黑匣子） |
| `dungeon` | 当前/最大理智、满溢时间 |
| `bpSystem` / `dailyMission` / `achieve` | 通行证等级、每日任务进度、光荣之路数量 |

> 注意：2026-11-14 实测（国服官服）：`card/detail` 走 `/api/v1`，必须带 `sk-game-role: 3_{roleId}_{serverId}`；`userId` 不是方舟角色 UID，也不是 binding 的 `uid`，而是 `GET /api/v1/user/teenager` 返回的 `data.teenager.userId`（用角色 UID 会 403 / 10001）。`serverName="China"` 表示国服。

### 5.2 抽卡历史（ef-webview）

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 |
|---|---|---|---|---|
| 角色池抽卡记录 | `https://ef-webview.hypergryph.com/api/record/char` | GET | `token`（role_token）、`server_id`、`lang=zh-cn`、`pool_type`、`seq_id` 游标 | role_token（**不走 sign**） |
| 武器池抽卡记录 | `https://ef-webview.hypergryph.com/api/record/weapon` | GET | 同上 + `pool_id` | 同上 |
| 卡池元数据（UP 角色） | `https://ef-webview.hypergryph.com/api/content` | GET | `pool_id`、`server_id`、`lang` | 同上 |

- **保留期仅约 90 天**：社区实现（`bhaoo/endfield-gacha`）明确说明官方不保留更早记录，缺失部分无法补回。这是终末地方案与方舟最大的实践差异——**必须靠长期定时归档才能积累完整历史**。
- 分页：`seq_id` 游标，返回 `hasMore` 与 `next_seq`；**不同角色池共享序号，不能按页大小推算**。
- 保底分组：限定/特别池共享 `SpecialShared`，新手池独立 `Beginner`，常驻池按 `poolId` 各自独立。
- 海外服：域名换 `ef-webview.gryphline.com`，`server_id`（Global=2）、`lang` 不同；换取链用 `as.gryphline.com` + `appCode: 6eb76d4e13aa36e6` + `zonai.skport.com`。

---

## 六、森空岛请求签名机制（原理级）

森空岛所有接口除 `cred` 外还要求 `sign`，否则返回业务错误码（`10000` 未授权 / `10002` 需登录）。两套算法并存：

**V1（多数 `/api/v1/*`）**

```
sign = MD5( path + query_string + timestamp + salt )
```
> V1 里的 `salt` 就是签名密钥（即 `cred` 配套的 token；`/api/v1/auth/refresh` 返回的也叫 salt/token），与下面的 `cred.token` 是同一角色。

**V2（`/api/v1/game/player/binding`、`/web/v1/*`、`/web/v2/*`、终末地 `card/detail` 等）**

```
headerJson = {"platform":"…","timestamp":"…","dId":"…","vName":"…"}   // 紧凑 JSON，键序固定
sign       = MD5( HEX( HMAC_SHA256( key = cred.token, msg = path + body + timestamp + headerJson ) ) )
```

- `body`：GET 无参传空串，GET 带参传 query string，POST 传紧凑 JSON 字符串。
- 请求头需同时回传 `cred`、`sign`、`platform`、`timestamp`、`dId`、`vName`。
- `timestamp` 取当前秒减 1，服务端有时钟窗口校验（实现普遍留 -1~-2 秒容差）；`dId` 是设备 ID，部分接口才校验。
- **`sign` 只覆盖 path，不含 host**；`/api/v1/auth/refresh` 支持用 `sign_enable: false` 显式跳过签名校验。
- **UA 必须伪装成森空岛 App**，例如 `Skland/1.x (com.hypergryph.skland; build:…; Android 33; ) Okhttp/4.11.0`，否则可能被直接拒绝。
- **`dId` 是设备指纹**：App 端通过 `fp-it.portal101.cn/deviceprofile/v4` 生成，格式 `B{deviceId}`，用于风控识别"是不是真机/真客户端"。这意味着纯 HTTP 伪造请求天然带"设备可疑"特征，是限流与风控的主要触发点之一。
- **本次仅说明原理**：现成实现可见 `FrostN0v0/nonebot-plugin-skland`（`api/request.py`、`api/dId.py`）。若要做产品，签名逻辑必须做成可热更新的独立模块——这是最容易随版本失效的一层。

---

## 七、数据可得性矩阵

| 数据 | 明日方舟 | 终末地 | 说明 |
|---|---|---|---|
| 干员/角色列表（等级、精英化、潜能、技能、模组/武器） | ✅ | ✅ | `player/info` / `card/detail` |
| 时装 / 武器 / 装备 | ✅ | ✅ | |
| 基建 / 空间站 / 地区探索 | ✅ | ✅ | 结构差异大，需分别建模 |
| 理智（及满溢时间） | ✅ | ✅ | 可直接算"什么时候回满" |
| 主线/关卡进度 | 部分（`mainStageProgress`，全通返回空） | 部分（`mainMission`） | |
| 剿灭 / 保全 / 肉鸽 / 战争回响 | ✅ | ✅（war-echoes） | |
| 每日/每周任务进度、通行证 | ✅ | ✅ | |
| **抽卡历史** | ⚠️ 旧接口仅 **30 天/100 条**；新接口可分页但保留期待实测 | ⚠️ **仅约 90 天**（角色+武器） | 两款都必须长期归档，方舟旧接口尤甚 |
| 货币余额（合成玉/源石/龙门币/调度券） | ❌ 未见返回 | ❌ 未见返回 | 森空岛不展示余额，接口亦无 |
| 仓库材料/道具数量 | ❌ | ❌ | 仅有干员/武器/时装，无背包 |
| 好友列表 / 社交关系 | ❌ | ❌ | |
| 邮件 / 未领取奖励 | ❌ | ❌ | |
| 充值记录 | ❌ | ❌ | 官方仅 App「自助查询」内可见 |
| 保底计数 | ⚠️ 需自行从抽卡历史推算 | ⚠️ 同上（分池规则不同） | 最大的"二次加工"价值点 |

> "❌"表示在本次检索到的接口返回结构中未出现；不排除存在未公开的细分接口，需实测确认（见第十一节）。

---

## 八、推荐方案

### 8.1 形态选择

| 形态 | 建议 | 理由 |
|---|---|---|
| 本地桌面/CLI 工具，用户自带凭据 | ✅ **首选** | 凭据不出本机，不构成"账号共享"，风险最小 |
| 浏览器扩展（读取已登录 cookie） | ✅ 可接受 | 免去扫码，但扩展权限需谨慎 |
| 自建服务器个人使用 | ⚠️ 可接受 | 必须自持数据、不出租 |
| **面向他人的托管服务（SaaS）** | ❌ **不建议** | 相当于让用户交出账号控制权，直接踩协议 2.9（禁止共享账号）+ 6.2(16) |

### 8.2 技术架构（本地只读）

```
凭据层  ── 扫码/密码登录 → access_token → (cred | role_token + cookie)
          │ 加密落盘（系统钥匙串/DPAPI），支持刷新与失效重登
采集层  ── 方舟: player/info + gacha/cate + gacha/history(分页)
          └ 终末地: card/detail + record/char + record/weapon(游标)
          │ 统一限速（建议 ≥300ms/请求，失败指数退避，最多 5 次）
归一化  ── 统一 Schema：Account / Character / GachaRecord(source_game, ts, seq, pool, item, rarity)
存储层  ── SQLite 为主，JSONL 归档；唯一键 (game, uid, gacha_ts, pos|seq_id) 做增量去重
分析层  ── 保底计算、出率统计、资源规划（理智/基建）
只读约束 ── 白名单仅 GET；attendance 等 POST 一律不封装
```

### 8.3 关键工程点

1. **增量同步**：方舟用 `(gacha_ts, pos)`、终末地用 `(gachaTs, seq_id)` 作为幂等键；首次全量、之后只拉新页即停。
   - 注意方舟**一条记录可能含多个干员（十连=1 条）**，统计"抽数"要按 `chars.length` 累加，不能按记录条数；`rarity` 需 `+1` 校正。
2. **token 生命周期**：`cred` 过期走 refresh；`role_token` 按需重新换取（每次都从 `u8_token_by_uid` 现取，不长期缓存）。
3. **多账号/多角色**：`binding` 返回 `bindingList`，一款游戏可绑多个 uid，模型必须支持一对多。
4. **失败可恢复**：分页中断要能从最后游标续拉；不要"全量成功后一次性提交"（终末地一次全量可能上千条）。
5. **数据可迁移**：导出 JSON/CSV，兼容社区已有格式（方舟有 Heybox 导出格式可参考），避免用户被工具锁死。
6. **签名模块可替换**：把 `sign` 生成抽成独立适配层，接口改版时只改这一处。

### 8.4 不想自己开发：现成方案

| 需求 | 现成方案 | 形态 | 说明 |
|---|---|---|---|
| 只想看看自己的记录 | 森空岛 App →「个人中心 → 自助查询 → 寻访记录」 | 官方 | 官方唯一入口，零风险，但无统计/导出能力 |
| 方舟抽卡导出 + 分析 | [arkntools/arknights-gacha-export](https://github.com/arkntools/arknights-gacha-export) | 桌面端 | ⚠️ 项目已归档（2023-01），用的是旧接口，可能已失效；新项目建议自研或参考 `nonebot-plugin-skland` |
| 终末地抽卡统计 | [bhaoo/endfield-gacha](https://github.com/bhaoo/endfield-gacha) | 桌面端（Tauri） | 国服官服/B 服 + 国际服，活跃维护 |
| 只要角色档案/签到 | [nonebot-plugin-skland](https://github.com/FrostN0v0/nonebot-plugin-skland) | QQ 机器人 | 功能最全，但要自建 nonebot 环境 |
| 想接入 AI 助手 | [ak-endfield-mcp](https://pypi.org/project/ak-endfield-mcp/) | MCP Server | 终末地，适合做 Agent 工具链 |

> 共同注意：这些工具都需要你提供 `cred`/`token`，等于交出账号操作权限。**只用本地运行、开源可审计的，不要用来路不明的在线"代查"网站。**

---

## 九、开源实现参考

DIY 时的最佳阅读顺序：先看 `nonebot-plugin-skland`（链路最全）→ 再看 `skport-api-docs`（终末地字段）→ 最后看 `arknights-gacha-export`（最小的方舟抽卡实现）。

| 项目 | 语言 | 覆盖 | 状态 | 备注 |
|---|---|---|---|---|
| [FrostN0v0/nonebot-plugin-skland](https://github.com/FrostN0v0/nonebot-plugin-skland) | Python | **双游戏**：角色卡片 + 抽卡（方舟/终末地）+ 签到 | 活跃（2026-10 仍在提交） | **本次最有价值的参考**：签名、换取链、分页、去重都齐全 |
| [arkntools/arknights-gacha-export](https://github.com/arkntools/arknights-gacha-export) | Electron/JS | 方舟抽卡导出 + 可视化 | **已归档**（2023-01 末次提交） | 老接口 `?token=&page=` 的最小实现，适合理解链路，但代码年龄大 |
| [ArknightsUID](https://git.shkong.com/Genshin-bots/ArknightsUID) | Python | 森空岛 `player/info`、签到、sign 实现 | 较活跃（UA 已到 1.28） | 说明"官方 App 版本号"会随更新变化，需跟随 |
| [koishi-plugin-skland](https://www.npmjs.com/package/@wahaha216/koishi-plugin-skland) | TypeScript | 扫码绑定/签到 + **终末地**抽卡分析 | 活跃 | 方舟部分作者标注"无限期搁置"，可作形态参考 |
| [MaaAssistantArknights](https://github.com/MaaAssistantArknights/MaaAssistantArknights) | C++ | **纯 UI 自动化**（图像识别 + minitouch） | 高度活跃 | 反证 D 路线：不碰账号 API，也拿不到结构化全量数据 |
| [ProbiusOfficial/Skland_API](https://github.com/ProbiusOfficial/Skland_API) | 文档 | 森空岛接口合集 + `player/info` dump | 已停止维护 | 字段解读最全，但部分接口已过时（未含 sign） |
| [AixLnyt/skport-api-docs](https://github.com/AixLnyt/skport-api-docs) | 文档 | **终末地海外服** Skport/Gryphline 全链路 + 签名 V1/V2 | 活跃 | 终末地字段/术语对照最完整 |
| [cibimo/ArkGachaAnalysisTool](https://github.com/cibimo/ArkGachaAnalysisTool) | Python | 方舟抽卡数据获取与分析 | 早期项目 | 思路参考 |
| [RWoxiN/ArknightsDataAnalysis](https://github.com/RWoxiN/ArknightsDataAnalysis) | — | 方舟官网抽卡拉取 + 汇总推送 | 早期项目 | 定时同步思路参考 |
| [bhaoo/endfield-gacha](https://github.com/bhaoo/endfield-gacha) | TypeScript (Tauri2+Nuxt) | 终末地抽卡统计，国服官服/B服 + 国际服 | 活跃（2026-10，210★） | 桌面端形态，最接近"可交付工具"的参考 |
| [MoguJunn/endfield-gacha](https://github.com/MoguJunn/endfield-gacha) | JS (React+Supabase) | 终末地抽卡分析 + 云同步（有托管站） | 活跃 | 托管形态的对照案例（token 不入云） |
| [Ankairis/ak-endfield-mcp](https://pypi.org/project/ak-endfield-mcp/) | Python | 终末地 MCP：绑定/角色卡/抽卡 | 2026-05 | 若要做 AI 助手集成可参考 |
| [Entropy-Increase-Team/astrbot_plugin_endfield](https://github.com/Entropy-Increase-Team/astrbot_plugin_endfield) | Python | 终末地抽卡/角色/签到/理智 | 活跃 | 终末地单游戏实现 |
| [Tim23333/Arknights_timer](https://github.com/Tim23333/Arknights_timer) | Python | 方舟**游戏内客户端协议**文档 | — | ⚠️ 属逆向范畴且**可信度低**（含明显推测字段），仅作"为何不走 C 路线"的佐证 |

---

## 十、风险与合规

### 10.1 协议条款（原文摘录，2025-07-25 版）

来源：[鹰角网络游戏使用许可及服务协议](https://user.hypergryph.com/protocol/plain/ak/service)

| 条款 | 内容 | 对本方案的影响 |
|---|---|---|
| 4.2(3) / 6.2(15) | 禁止"反向工程、反向汇编、反向编译或者以其他方式尝试发现软件的源代码" | **排除 C 路线**（客户端协议） |
| 6.2(16) | 禁止"通过非鹰角网络开发的或未经授权的第三方软件、插件、外挂、系统，使用鹰角网络游戏软件及服务" | 第三方读取工具处于灰色地带，**有被解释为违规的空间** |
| 6.2(18) | 禁止"对客户端与服务器端的交互数据…进行复制、修改…或非经合法授权的第三方工具/服务接入" | 直接针对"抓包/接口工具"，是本方案最大条款风险 |
| 6.2(13) | 禁止"以超出正常用户登录需求的高频率登录" | 必须限速，避免高频轮询 |
| 2.9 | 不得出售、转让、出借、**共享**账号 | **禁止做托管服务**（把 cred 交给你 = 共享账号） |
| 5.5 | 游戏数据保存期限由鹰角自行决定，有权清除历史数据 | 抽卡记录**不保证长期留存**，本地归档是刚需 |
| 9.2 | 游戏数据及其集合所有权归鹰角 | 导出的数据不能商用、不能公开数据集 |

### 10.2 实务风险

- **风控与封号**：社区有"查太频会风控"的说法，但**未找到带时间戳的实证封号案例**；接口侧确实存在未授权错误码与频率限制（`10000`/`10002`）。社区实现普遍自带延时（每页 0.3s、每 10 页 1s、失败重试 5~6 次），照此节奏一般安全。**但"现在没封"不等于合规**。
- **接口易变**：森空岛签名机制、appCode、`dId` 校验都经历过变更；终末地公测不足一年，接口仍在演进。**任何依赖此链路的工具都需要持续维护预算。**
- **凭据泄露**：`cred` 等同于账号读写权限（含签到等写接口），泄露后果严重。工具必须本地加密存储、明示风险、提供一键清除。
- **数据时效**：森空岛 `saveTime`/`lastLoginTime` 说明数据来自游戏侧同步快照，可能存在延迟（离线/未同步时数据偏旧）。

### 10.3 合规设计清单（做产品时逐条落实）

- [ ] 全链路只读，不封装任何 POST 写接口（签到、领取、战斗）
- [ ] 凭据仅存本地，加密 + 可一键清除，不上传
- [ ] 明确告知"非官方工具，使用风险自负"，不承诺账号安全
- [ ] 严格限速 + 复用缓存，避免定时高频轮询
- [ ] 不提供"代登录/代签到"等托管能力
- [ ] 不接受付费代查、不出售数据
- [ ] 提供数据导出与删除，尊重用户数据自主

---

## 十一、待实测验证清单

本次为资料调研，以下结论需拿到真实账号后验证（**不要在生产环境直接试**）：

| # | 待验证项 | 验证方法 |
|---|---|---|
| 1 | **终末地抽卡记录约 90 天保留**（社区两个实现一致，但无官方公告） | 用早期账号看最早 `gachaTs`，比对游戏内总数 |
| 1b | **方舟旧接口 30 天/100 条是否仍是当前行为**；新接口 `cate`+`history` 能回溯多久 | 用老账号拉全部分类，看最早 `gacha_ts` 是否早于 30 天 |
| 1c | 已归档项目（2023-01）使用的旧接口 `?token=&page=` 在 2026 年是否仍返回 `code:0` | 手工请求一次（只读，低频） |
| 2 | 新旧两套方舟抽卡接口（`?token=` 与 `uid+headers`）当前是否都可用、是否返回同样数据 | 同一账号两路对比条数与首尾记录 |
| 3 | B 服 / 国际服参数差异（`channelId=2`、`server_id`、区域 appCode） | 分别用各服账号验证 |
| 4 | 森空岛 `sign` 的 V1/V2 端点归属是否与文档完全一致 | 逐端点试 V1/V2，记录错误码 |
| 5 | `cred`/`role_token` 实际有效期与刷新边界 | 记录签发时间与首次 401 时间 |
| 6 | 频率阈值（多少 QPS 触发限流/错误码） | 阶梯式加压（务必低频起步，避免风控） |
| 7 | `player/info` 是否含货币余额（如后续版本新增） | 对比森空岛 App 展示项与 JSON 字段 |
| 8 | 终末地国服 `record/*` 的 `token` 是否就是 `u8_token_by_uid` 的 role_token | 交叉验证 `sk-game-role` 与请求参数 |
| 9 | 终末地 `card/detail` 是否必须带 `sk-game-role` 头 | 分别带/不带请求，对比返回 |

---

## 十二、最终建议

1. **做「本地只读账号档案 + 抽卡归档」工具**，技术上完全可行，两款游戏共用一套凭据层、两套采集适配器。
2. **优先级**：方舟账号档案（链路最成熟）→ 抽卡归档（价值最高，但保留期最短，**必须最早开工**，否则历史永久丢失）→ 终末地全量（结构清晰但接口最易变）。
3. **不要做托管、不要做写操作、不要碰客户端协议**——这三条既是合规底线，也决定了长期维护成本。
4. 若目标是**商业化或对外提供服务**，正确路径是走鹰角官方商务/开放平台（目前未检索到公开申请渠道），而不是把半公开接口产品化。

### 分阶段落地路线（建议）

| 阶段 | 目标 | 范围 | 预估工作量 |
|---|---|---|---|
| P0 验证 | 打通"能拿到数据" | 单账号、手工取 token、方舟 `gacha/history` 拉 1 页 + 终末地 `record/char` 拉 1 页 | 0.5 天 |
| P1 MVP | 抽卡归档 + 出率统计 | 凭据层 + 两游戏抽卡采集 + SQLite + 命令行/简单 UI | 3–5 天 |
| P2 完整档案 | 角色/基建/探索度快照 | 接 `player/info` 与 `card/detail`，做字段建模与容错 | +3 天 |
| P3 长期运行 | 定时增量 + 保底推算 | 增量去重、退避重试、token 过期重登、通知 | +2 天 |
| P4 兜底 | 接口变更应对 | 签名模块热替换、接口探测、失败降级到导出导入 | 持续 |

---

## 参考来源

- [鹰角网络游戏使用许可及服务协议（2025-07-25）](https://user.hypergryph.com/protocol/plain/ak/service)
- [ProbiusOfficial/Skland_API：森空岛接口合集与 player/info 字段解读](https://github.com/ProbiusOfficial/Skland_API)
- [FrostN0v0/nonebot-plugin-skland：双游戏实现（签名/换取链/分页）](https://github.com/FrostN0v0/nonebot-plugin-skland)
- [arkntools/arknights-gacha-export：方舟寻访记录导出](https://github.com/arkntools/arknights-gacha-export)
- [AixLnyt/skport-api-docs：终末地海外服接口与签名文档](https://github.com/AixLnyt/skport-api-docs)
- [森空岛抽卡记录查看方法（官方 App 自助查询入口）](https://app.ali213.net/gl/1737509.html)
- [《明日方舟：终末地》1 月 22 日全平台公测](https://news.17173.com/content/01172026/000143001.shtml)
- [鹰角官方客服：终末地森空岛绑定说明（官服自动 / B 服需验证）](https://customer-service.hypergryph.com/app/skland/question/ART176759521161909512843765)
- [bhaoo/endfield-gacha：终末地抽卡工具（90 天保留说法的来源）](https://github.com/bhaoo/endfield-gacha)
- [9game：方舟寻访记录"30 日 / 100 条以内"（2023-10）](https://www.9game.cn/mrfz/9134739.html)
- [ArknightsUID：森空岛 sign 实现与 UA 版本跟随](https://git.shkong.com/Genshin-bots/ArknightsUID)
- [MaaAssistantArknights 文档：纯图像识别，不走账号 API](https://docs.maa.plus/en-us/)
- [koishi-plugin-skland：终末地抽卡分析实现](https://www.npmjs.com/package/@wahaha216/koishi-plugin-skland)
- [Tim23333/Arknights_timer：方舟游戏内协议文档（逆向，作反例）](https://github.com/Tim23333/Arknights_timer/tree/main/ark_api_docs)
