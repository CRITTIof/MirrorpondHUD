# 《原神》《崩坏：星穹铁道》《绝区零》账号数据读取方案调研

> 调研时间：2026-11-14
> 调研范围：**读取「自己的」账号数据**（用户自行提供登录态：扫码 / 密码 / cookie）
> 合规边界：仅基于公开资料与半公开 HTTP 接口的**行为分析**，不涉及客户端反编译、不绕过加密与风控、不封装任何写接口
> 交付物：方案对比 + 接口清单 + 风险结论（实现代码不在本次范围）
> 证据分级：`✅ 官方`（米哈游官方页面/文档）｜`⚠️ 社区`（可复核开源实现、dump 文档、标准文档）｜`❓ 未证实`（转述、单源、无代码佐证）
> 版本敏感：接口随客户端版本漂移，全文条目**截至 2026-11 调研**，非确定结论一律进第十一节

---

## 一、结论摘要（先看这段）

1. **三款游戏都能读，共用同一套账号地基。** 米哈游通行证（国服 `passport-api.miyoushe.com` / 国际服 `sg-public-api.hoyolab.com`）签发 cookie 族，米游社与 HoYoLAB 只是它的两个下游社区端；**战绩走社区端域，抽卡走独立的 `public-operation-*` 运营域**，两条链路鉴权方式完全不同。
2. **战绩是"cookie + DS 签名"，抽卡是"authkey 免签名"。** 前者与米游社 App 版本号绑定（salt 随版本轮换），后者只需一条带 `authkey` 的 GET URL。**这决定了抽卡链路维护成本远低于战绩链路**，也是抽卡工具生态远比战绩工具繁荣的原因。
3. **三款游戏接口形态不统一，这是最大的实现陷阱。** 原神/星铁国服是 `game_record/app/{game}/api/*`，绝区零是 `event/game_record_zzz/api/zzz/*`；国际服还并存无 `app` 段与 `event/game_record/app/{game}` 两种形态（见 4.4）。**照抄任一实现都会在另一服失败**。
4. **抽卡的硬约束是保留期，不是能不能拿。** Snap.Hutao 文档称服务端仅可查**过去一年内**记录（`⚠️`），2022 年 NGA 通行说法是"半年"——保留期在变长，但**官方从未承诺**。方案必须"持续增量归档"，不能"事后回溯"。
5. **「authkey 有效期 6 个月」是流传最广的错误结论。** 可核实的是：`authkey` 过期极快（`authkey timeout` 有多份 issue 实证），而"半年/一年"说的是**记录保留期**。二者被长期混为一谈，本文拆开处理并列入待实测（#1/#2）。
6. **最大风险是合规而非技术。** 《米哈游游戏使用许可及服务协议》禁止对"客户端与服务器端交互数据…复制、修改、挂接运行"及"使用非经合法授权的第三方工具/服务接入"（条款定位见第十节，`⚠️ 二手引用`）。**结论：只做本地、只读、用户自带凭据的工具；不做托管、不做代登录/代签到、不碰客户端协议。**

---

## 二、账号与登录体系（所有方案的地基）

三款游戏共用**米哈游通行证**：国服下游是米游社（`miyoushe.com`），国际服下游是 HoYoLAB（`hoyolab.com`），**两套域 cookie 不通用**。

### 2.1 登录方式与凭据换取链

```
[登录]（国服；⚠️ genshin.py routes / MihoyoBBSTools）
  ① 网页密码    POST passport-api.miyoushe.com/account/ma-cn-passport/web/loginByPassword
  ② 短信验证码  POST .../ma-cn-verifier/verifier/createLoginCaptcha → .../web/loginByMobileCaptcha
  ③ 扫码（推荐）POST .../account/ma-cn-passport/web/createQRLogin
                → GET  .../account/ma-cn-passport/web/queryQRLoginStatus   → login_ticket
  （国际服为 sg-public-api.hoyolab.com/account/ma-passport/api/webLoginByPassword）
[换取 cookie 族]
  GET api-takumi.mihoyo.com/auth/api/getMultiTokenByLoginTicket?login_ticket=&token_types=3&uid=
        → stoken / ltoken / stuid                    （login_ticket 有效期约 30 分钟）
  GET api-takumi.mihoyo.com/auth/api/getCookieAccountInfoBySToken?stoken=&uid=    → cookie_token
  GET passport-api.miyoushe.com/account/ma-cn-session/app/getTokenBySToken        → game_token
  国际服 GET sg-public-api.hoyoverse.com/account/ma-passport/token/getBySToken    → cookie_token_v2
```

> `getCookieAccountInfoBySToken` 在两个实现里分别挂在 `api-takumi.mihoyo.com` 与 `passport-api.mihoyo.com/account/auth/api/`，属已发生的域名漂移，接入时两条都要探测。

### 2.2 cookie 族语义对照（⚠️ UIGF 社区标准）

| 凭据 | 配对字段 | 用途 | 备注 |
|---|---|---|---|
| `ltoken_v2` | `ltuid_v2` | **查游戏账号信息 / 战绩主力** | `v2_` 前缀；改密码即失效 |
| `ltoken`（V1） | `ltuid` | 同上，旧版 | 与 V2 值不同，不可互换 |
| `stoken`（V2） | `mid` | 换 `cookie_token` / `game_token` | **权限最高，等同账号读写** |
| `stoken`（V1） | `stuid` | 同上，旧版 | |
| `cookie_token` / `cookie_token_v2` | — | 战绩接口 Cookie | 两者值不同，不可混用 |
| `ltmid_v2` / `mid` | 配 ltoken_v2 / stoken | 账号标识 | 两者值相同 |
| `account_id` / `account_id_v2` / `login_uid` / `ltuid` / `ltuid_v2` / `stuid` | — | 账号 UID 的多种别名 | 多数接口非必传 |
| `login_ticket` | — | 换取 stoken/ltoken 的票据 | **约 30 分钟** |
| `game_token` | — | 扫码登录产物 | 用于换 stoken |
| `e_hk4e_token` | — | 原神网页活动专用 | 与战绩无关 |
| `authkey` | — | **抽卡专用**，走 URL 而非 Cookie | 见第五节 |

**哪条凭据用于什么，是本节最重要的结论：**

| 需求 | 所需凭据 | 证据 |
|---|---|---|
| 角色列表 / 深渊 / 便笺（战绩） | `ltoken_v2` + `ltuid_v2`（或 `cookie_token`）+ `DS` 头 | ⚠️ Starward / genshin.py |
| 账号下角色清单（uid、区服） | 同上，走 `binding` 接口 | ⚠️ MihoyoBBSTools |
| 抽卡记录 | **只用 `authkey`**，不需要 cookie、不需要 DS | ⚠️ HoYo.Gacha / biuuu |
| 换 `authkey`（国际服） | `cookie_token` 调 `genAuthKeyByCookieToken` | ⚠️ 单源 genshin.py |

### 2.3 国服 / 国际服域对照

| 用途 | 国服（米游社） | 国际服（HoYoLAB） | 证据 |
|---|---|---|---|
| 通行证 | `passport-api.miyoushe.com` / `passport-api.mihoyo.com` | `sg-public-api.hoyolab.com` / `.hoyoverse.com` | ⚠️ |
| 战绩（原神/星铁） | `api-takumi-record.mihoyo.com` | `bbs-api-os.hoyolab.com` / `api-os-takumi.mihoyo.com` / `sg-public-api.hoyolab.com` | ⚠️ |
| 战绩（绝区零） | `api-takumi-record.mihoyo.com` | `sg-act-public-api.hoyolab.com` / `sg-act-nap-api.hoyolab.com` | ⚠️ |
| 抽卡 | `public-operation-{hk4e,hkrpg,nap}.mihoyo.com` | `public-operation-*-sg.hoyoverse.com` | ⚠️ |
| `X-Requested-With` | `com.mihoyo.hyperion` | `com.mihoyo.hoyolab` | ⚠️ UIGF |

---

## 三、技术路线对比

| 路线 | 做法 | 能拿到的数据 | 可行性 | 合规风险 | 维护成本 |
|---|---|---|---|---|---|
| **A. 战绩接口**（cookie + DS） | 复刻米游社 App 的 HTTP 请求 | 角色、深渊/混沌/式舆、便笺、活动进度 | ★★★★☆ | 中（第三方工具条款） | **高**（salt 随版本轮换） |
| **B. 抽卡接口**（authkey） | 取一条带 authkey 的 GET URL 后分页 | 抽卡历史（分池、含物品与时间） | ★★★★★ | 中低（官方自助查询同类数据） | **低**（形态多年稳定） |
| **C. 客户端协议 / 内存读取** | 直连游戏服务器或读进程内存 | 理论全量（含写操作） | ★★ | **高（违反 10.2 交互数据条款）** | 极高 |
| **D. UI 自动化 / 截图 OCR** | 模拟点击 + 图像识别 | 仅屏幕可见内容 | ★★★ | 低（不碰网络协议） | 高（适配 UI） |

量化评分（5 分制，权重 30/25/25/20；总分为本表逐行加权求和，未沿用先例数值）：

| 维度（权重） | A 战绩接口 | B 抽卡接口 | C 客户端协议 | D UI 自动化 |
|---|---|---|---|---|
| 数据完整度（30%） | 4 | 3 | 5 | 2 |
| 稳定性（25%） | 3 | 5 | 1 | 3 |
| 合规风险（25%，越高越安全） | 3 | 4 | 1 | 3 |
| 实现/维护成本（20%，越高越省） | 2 | 5 | 1 | 2 |
| **加权总分** | **3.10** | **4.15** | **2.20** | **2.50** |

> **被排除的路线**：C 技术可行，但命中《许可及服务协议》中"对客户端与服务器端交互数据…复制、修改、挂接运行"的禁止性条款（条号见第十节，`❓`），且每次版本更新都会破坏协议层，**本次明确排除**；D 不违反网络条款，但只能拿到屏幕可见信息、无结构化全量数据，仅作兜底不做交付形态。本次**未检索到米哈游对外开放 API 平台或合作方申请渠道**（`❓`），若要对外提供服务，正确路径是官方商务而非把半公开接口产品化。

---

## 四、三款游戏战绩接口清单

### 4.1 《原神》

国服基址：`https://api-takumi-record.mihoyo.com/game_record/app/genshin/api`。便笺返回字段：`current_resin`/`max_resin`/`resin_recovery_time`、`max_home_coin`、`finished_task_num`（⚠️ Starward `GenshinDailyNote.cs`）。

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 | 证据 |
|---|---|---|---|---|---|
| 玩家概览（等级/角色数/深渊进度/活跃天数） | `/index` | GET | `server`、`role_id` | Cookie + DS | ⚠️ 多实现 |
| 角色列表（简版，含等级/命座/武器） | `/character` | GET | `server`、`role_id` | Cookie + DS | ⚠️ kyaru-bot |
| **深境螺旋** | `/spiralAbyss` | GET | `schedule_type`（1 当期 / 2 上期）、`server`、`role_id` | Cookie + DS | ⚠️ Starward、xunkong、GenshinPlayerQuery |
| **每日便笺** | `/dailyNote` | GET | `server`、`role_id` | Cookie（**不走 DS**） | ⚠️ Starward、Miao-Yunzai |

国际服三形态并存：`bbs-api-os.hoyolab.com/game_record/app/genshin/api/*`（⚠️ Starward）、`api-os-takumi.mihoyo.com/game_record/app/genshin/api/*`（⚠️ YuanShen_User_Info）、`sg-public-api.hoyolab.com/event/game_record/app/genshin/api/*`（⚠️ Starward 新实现）。

### 4.2 《崩坏：星穹铁道》

国服基址：`https://api-takumi-record.mihoyo.com/game_record/app/hkrpg/api`

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 | 证据 |
|---|---|---|---|---|---|
| 玩家概览（开拓等级/角色数/忘却之庭进度） | `/index` | GET | `server`、`role_id` | Cookie + DS | ⚠️ Starward、Miao-Yunzai |
| **角色详情（行迹/遗器/星魂）** | `/avatar/info` | GET | `server`、`role_id`、`need_wiki=true` | Cookie + DS | ⚠️ Miao-Yunzai、March7th |
| **混沌回忆** | `/challenge` | GET | `schedule_type`、`server`、`role_id`、`need_all=true` | Cookie + DS | ⚠️ Starward、StarRailTool |
| **虚构叙事** | `/challenge_story` | GET | 同上 + `isPrev=1` | Cookie + DS | ⚠️ Starward |
| **末日幻影**（映射待实测） | `/challenge_boss` | GET | 同上 + `isPrev=1` | Cookie + DS | ⚠️ Starward（映射 `❓`） |
| **每日便笺（开拓力）** | `/note` | GET | `server`、`role_id` | Cookie（不走 DS） | ⚠️ kyaru-bot |

国际服：`bbs-api-os.hoyolab.com/game_record/app/hkrpg/api/*`、`sg-public-api.hoyolab.com/event/game_record/app/hkrpg/api/*`（⚠️ Starward），另有 `bbs-api-os.hoyolab.com/game_record/hkrpg/api/*`（无 `app`，⚠️ kyaru-bot）。

### 4.3 《绝区零》

**绝区零不在 `game_record/app/{game}/api` 体系内，而是 `event/game_record_zzz/api/zzz`。**

国服基址：`https://api-takumi-record.mihoyo.com/event/game_record_zzz/api/zzz`

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 | 证据 |
|---|---|---|---|---|---|
| 玩家概览（绳网等级/角色数/防卫战进度） | `/index` | GET | `server`、`role_id`（可加 `lang`） | Cookie + DS | ⚠️ Starward、ZZZ-Plugin |
| 代理人基础列表 | `/avatar/basic` | GET | `server`、`role_id` | Cookie + DS | ⚠️ Starward、ZZZ-Archive |
| **代理人详情（音擎/驱动盘/影画）** | `/avatar/info` | GET | `server`、`role_id` | Cookie + DS | ⚠️ ZZZ-Archive |
| **每日便笺（电池/活跃度）** | `/note` | GET | `server`、`role_id` | Cookie（不走 DS） | ⚠️ Starward、ZZZ-Archive |
| **式舆防卫战** | `/hadal_info_v2` | GET | `schedule_type`、`server`、`role_id`、`need_all=true` | Cookie + DS | ⚠️ Starward、hoyoverse-api |
| 危局强袭战 | `/mem_detail` | GET | `server`、`role_id` | Cookie + DS | ⚠️ hoyoverse-api |
| 临界推演 | `/void_front_battle_period_abstract_info` | GET | `server`、`role_id` | Cookie + DS | ⚠️ hoyoverse-api（单源） |
| **抽卡（cookie 直读，免 authkey）** | `/gacha_record` | GET | `uid`、`region`、`gacha_type` | Cookie + DS | ⚠️ Starward（**重要差异**，见 5.1） |

国际服：`sg-act-public-api.hoyolab.com/event/game_record_zzz/api/zzz/*`（⚠️ Starward、ZZZ-Archive），便笺/式舆/危局另见 `sg-act-nap-api.hoyolab.com/event/game_record_zzz/api/zzz/{note,mem_detail,hadal_info_v2}`（⚠️ hoyoverse-api、hoyolab-auto）。

### 4.4 域名与路径形态对照（**最容易踩错的一节**）

| 游戏 | 国服路径形态 | 国际服路径形态 | 结论 |
|---|---|---|---|
| 原神 | `game_record/app/genshin/api/*` | `game_record/app/genshin/api/*` **或** `event/game_record/app/genshin/api/*` **或** `game_record/genshin/api/*` | 国服单形态、国际服三形态 |
| 星铁 | `game_record/app/hkrpg/api/*` | 同原神，另有 `game_record/hkrpg/api/*` | 同上 |
| 绝区零 | `event/game_record_zzz/api/zzz/*` | 同路径、不同域 | **路径一致、域不同** |

> 用户提及的 `{game}/api/{path}` 形态在本仓库检索范围内**未获证实**：可复核代码全部是 `game_record/app/{game}/api` 或 `event/game_record_zzz/api/zzz`。`❓` 若出现国服无 `app` 形态，按第十一节 #3 实测。

---

## 五、抽卡记录链路

### 5.1 三款游戏 gacha endpoint

| 游戏 | 国服 | 国际服 | 证据 |
|---|---|---|---|
| 原神（现域） | `https://public-operation-hk4e.mihoyo.com/gacha_info/api/getGachaLog` | `https://public-operation-hk4e-sg.hoyoverse.com/gacha_info/api/getGachaLog` | ⚠️ Starward、biuuu、Miao-Yunzai、HoYo.Gacha |
| 原神（旧域，仍被引用） | `https://hk4e-api.mihoyo.com/event/gacha_info/api/getGachaLog` | `https://hk4e-api-os.hoyoverse.com/gacha_info/api/getGachaLog` | ⚠️ xunkong、sunfkny、gsuid-utils |
| 星铁 | `https://public-operation-hkrpg.mihoyo.com/common/gacha_record/api/getGachaLog` | `https://public-operation-hkrpg-sg.hoyoverse.com/...` **或** `https://api-os-takumi.mihoyo.com/common/gacha_record/api/getGachaLog` | ⚠️ HoYo.Gacha、go-hoyolab |
| 绝区零 | `https://public-operation-nap.mihoyo.com/common/gacha_record/api/getGachaLog` | `https://public-operation-nap-sg.hoyoverse.com/common/gacha_record/api/getGachaLog` | ⚠️ Starward、HoYo.Gacha、genshin.py |

**关键参数（全部 GET query，无需 Cookie、无需 DS）：**

| 参数 | 值 / 语义 | 证据 |
|---|---|---|
| `authkey` | 核心凭据，URL 编码后传入 | ⚠️ |
| `authkey_ver` / `sign_type` | `1` / `2` | ⚠️ 多实现一致 |
| `auth_appid` | `webview_gacha` | ⚠️ yuanshenlink |
| `game_biz` | `hk4e_cn` / `hkrpg_cn` / `nap_cn`，国际服 `*_global` | ⚠️ |
| `region` | 如 `cn_gf01`、`prod_gf_cn`、`os_usa` | ⚠️ |
| `gacha_type` | 卡池类型，见下表 | ⚠️ UIGF 枚举 |
| `page` / `size` | 页码 / 每页条数（常用 20） | ⚠️ |
| `end_id` | 游标，首页传 `0` | ⚠️ biuuu |
| `lang` / `plat_type` / `device_type` / `timestamp` / `init_type` / `gacha_id` | 客户端上下文，部分可省 | ⚠️ yuanshenlink（完整 URL 样本） |

`gacha_type` 枚举（`⚠️ UIGF v4.2`，可直接用于归一化）：

| 游戏 | 取值 | 说明 |
|---|---|---|
| 原神 | `100` 新手 / `200` 常驻 / `301` 角色活动 / `302` 武器活动 / `400` 集录 / `500` 千星奇域 | `uigf_gacha_type` 不含 `400`（并入 `200` 算保底） |
| 星铁 | `1` 常驻 / `2` 新手 / `11` 角色活动 / `12` 光锥活动 / `21` `22`（v3.4 新增池型） | v4.1 起支持 |
| 绝区零 | `1` / `2` / `3` / `5` | 语义待实测（第十一节 #5） |

### 5.2 authkey 的来源（实际不止两种）

| # | 来源 | 平台 | 说明 | 证据 |
|---|---|---|---|---|
| 1 | 客户端日志中的 URL | PC | 游戏内打开"历史记录"后日志落地完整 URL | ⚠️ Snap.Hutao 文档 |
| 2 | 本机流量代理 | PC | 抓 `public-operation-*` 域 | ⚠️ 同上 |
| 3 | 浏览器缓存（webcache） | PC | 游戏内嵌 CefBrowser 缓存 | ⚠️ 同上 |
| 4 | **`stoken` cookie 调 `genAuthKey`** | 全平台 | 唯一可自动化来源；国际服 `api-account-os.hoyoverse.com/binding/api/genAuthKeyByCookieToken` | ⚠️ Snap.Hutao 文档 + 单源代码 |
| 5 | 手动粘贴抽卡记录页 URL | 全平台 | 米游社/HoYoLAB 抽卡 webview 页地址直接含 authkey | ⚠️ 多工具通用做法 |

> 第 4 条是三款游戏统一自动化的唯一出路，但**要求用户交出 `stoken`（等价账号读写权限）**，风险显著高于"手动粘一条 URL"。产品化必须默认走 1/2/5，把 4 作为高级选项并明示风险。

### 5.3 游标与"到最后一页"判定

| 项 | 结论 | 证据 |
|---|---|---|
| 首页 | `end_id=0`、`page=1` | ⚠️ biuuu `getData.js` |
| 翻页 | 取本页最后一条的 `id` 作为下一页 `end_id` | ⚠️ 社区通用 |
| 终止 | 返回 `list` 为空，**或**`list.length < size` | ⚠️ 社区通用 |
| 去重键 | `(uid, gacha_type, id)`；`id` 为 19 位数字字符串，**跨池不保证单调** | ⚠️ UIGF schema |

### 5.4 保留期与凭据有效期（**必须分开谈的两个数**）

| 问题 | 现有证据 | 结论等级 |
|---|---|---|
| 抽卡记录保留多久 | Snap.Hutao 文档："只能查询到**过去一年内**的祈愿记录"；NGA 2022："仅提供最近**半年**" | `⚠️`：当前约 1 年，历史上从半年变一年 → **官方从未承诺，必须实测** |
| `authkey` 多久失效 | `authkey timeout` 是最常见错误（biuuu #15、Starward #271），失败即需重取 URL | `⚠️ 社区实证（issue 可复核）`：短，且与保留期无关 |
| "authkey 有效期 6 个月" | **未检索到任何可佐证来源**，与"保留期半年"高度混淆 | `❓ 未证实` → 待实测 #1 |

> 抽卡数据是"易耗品"：**接口只能持续采集，不能事后回溯**，架构必须是"定时增量 + 本地归档"。

---

## 六、DS 请求签名机制（原理级）

战绩接口除 Cookie 外还要求请求头 `DS`。算法由三要素决定：**端（网页/国服 App/国际服 App）× `x-rpc-client_type` × 米游社版本号**。

### 6.1 DS1 / DS2

```
DS1: r  = 6 位随机串（A-Z a-z 0-9）
     ds = MD5("salt={salt}&t={t}&r={r}")             头值 = "{t},{r},{ds}"
DS2: r  = 随机整数 ∈ [100000, 200000]（取到 100000 则 +542367 = 642367）
     b  = POST 体（紧凑 JSON，键字典序）；GET 无体为空串
     q  = URL query 按 key 字典序重排后 & 连接；无参为空串
     ds = MD5("salt={salt}&t={t}&r={r}&b={b}&q={q}")  头值 = "{t},{r},{ds}"
```

（公式级描述，不含可直接运行的完整实现；算法原文见 UIGF-org 鉴权文档。）

### 6.2 salt 常量（随版本轮换，**不可硬编码为长期值**）

| 名称 | 值 | 适用 | 证据 |
|---|---|---|---|
| `4x`（DS2 通用） | `xV8v4Qu54lUKrEYFZkJhB8cuOh9Asafs` | 国服 App 多数接口 | ⚠️ 两个独立来源一致 |
| `6x`（DS2 备用） | `t0qEgfub6cvueAPgR5m9aQWWVciEer7v` | 部分接口 | ⚠️ 同上 |
| `prod` | `JwYDpKvLj6MrMqqYU6jTKF17KNO2PXoS` | 生产环境变体 | ⚠️ 单源 |
| K2（DS1，示例） | `ZSHlXeQUBis52qD1kEgKt5lUYed4b7Bb` | 文档示例为米游社 2.35.2 | ⚠️ UIGF（示例值，已过期） |
| K2 / LK2（按版本） | 每版本一对，如 2.56.1、2.57.1 各有独立值 | 跟随 `x-rpc-app_version` | ⚠️ HoYoLabPP 版本表 |

> **salt 与 `x-rpc-app_version` 必须成对使用**，混用必然签名失败。这是战绩链路维护成本高的根因：官方每发一版米游社，salt 就可能变。

### 6.3 请求头全集（⚠️ UIGF 社区标准）

| 必带 | 条件带 | 可选 |
|---|---|---|
| `DS`、`x-rpc-app_version`、`x-rpc-client_type`、`X-Requested-With`、`Origin`、`Referer`、`Host`、`User-Agent` | `x-rpc-device_id`、`x-rpc-device_fp`、`x-rpc-challenge`、`x-rpc-app_id`、`x-rpc-verify_key` | `x-rpc-device_name`、`x-rpc-device_model`、`x-rpc-sys_version`、`x-rpc-channel`、`x-rpc-game_biz` |

- `x-rpc-client_type`：`1` 苹果端 APP / `2` 安卓端 APP / `4` 网页端 / `5` 其它（⚠️ UIGF 原文）；`Referer` 随之分别为 `webstatic.mihoyo.com` / `www.miyoushe.com` / `app.mihoyo.com`。
- `x-rpc-device_id` 是设备指纹（安卓由 `ANDROID_ID` 生成 UUID），**纯 HTTP 伪造天然带"设备可疑"特征**，是风控与限流主要触发点；触发人机校验时 `x-rpc-challenge` 由 `createVerification` / `verifyGeetest` 补齐（⚠️ genshin.py）。
- UIGF 未区分 DS1/DS2 各自适用的端点（两者均标注在 `client_type=5` 下使用），本文按 §6.1 公式与实测确认归属（`❓` 待实测 #4）。

---

## 七、数据可得性矩阵

| 数据 | 原神 | 星铁 | 绝区零 | 说明 |
|---|---|---|---|---|
| 角色列表（等级/命座/技能） | ✅ `/character` | ✅ `/avatar/info` | ✅ `/avatar/info` | 三款均含养成细节 |
| 装备（武器/光锥/音擎/驱动盘/遗器） | ⚠️ 简版有、详情待实测 | ✅ 含遗器 | ✅ 含驱动盘 | |
| 深渊 / 混沌 / 式舆进度 | ✅ `/spiralAbyss` | ✅ `/challenge` 系 | ✅ `/hadal_info_v2` | 均支持 `schedule_type` 取当期/上期 |
| 每日便笺（树脂/开拓力/电池） | ✅ `/dailyNote` | ✅ `/note` | ✅ `/note` | 可推算"何时回满" |
| 抽卡历史 | ✅ authkey 链路 | ✅ authkey 链路 | ✅ authkey **或** cookie 直读 | 保留期约 1 年（⚠️） |
| 货币余额（原石/星琼/菲林） | ❌ 未见返回 | ❌ | ❌ | 社区端接口不暴露 |
| 仓库材料 / 道具数量 | ❌ | ❌ | ❌ | 无背包类接口 |
| 好友 / 社交关系 | ❌ | ❌ | ❌ | |
| 邮件 / 未领取奖励 | ❌ | ❌ | ❌ | |
| 充值记录 | ⚠️ 自助查询域 `*_self_help_query` | ⚠️ 同 | ⚠️ 同 | 需实测（#7） |
| 保底推算 | ⚠️ 需自行推算 | ⚠️ 分池规则不同 | ⚠️ 池型语义未定 | 最大的"二次加工"价值点 |
> "❌"表示本次检索到的返回结构中未出现；不排除存在未公开接口，需实测确认。

---

## 八、推荐方案

### 8.1 形态选择

| 形态 | 建议 | 理由 |
|---|---|---|
| 本地桌面/CLI 工具，用户自带凭据 | ✅ **首选** | 凭据不出本机，不构成"账号共享"，风险最小 |
| 浏览器扩展（读已登录 cookie） | ✅ 可接受 | 免扫码，但扩展权限需最小化 |
| 自建服务器个人使用 | ⚠️ 可接受 | 必须自持数据、不出租、不共享 |
| **面向他人的托管 SaaS** | ❌ **不做** | 收 `stoken` 等于让用户交出账号控制权，直接踩"账号共享/转让"条款 |

### 8.2 技术架构（本地只读）

```
凭据层  ── 扫码/密码登录 → ltoken_v2+ltuid_v2 / stoken
          │ 或 用户粘贴 authkey URL（抽卡专用，零权限升级）
          │ 加密落盘（Windows DPAPI / 系统钥匙串），支持刷新与失效重登
采集层  ── 战绩: 原神 index/character/spiralAbyss/dailyNote
          │        星铁 index/avatar-info/challenge*/note
          │        绝区零 index/avatar-info/hadal_info_v2/note
          └ 抽卡: public-operation-* getGachaLog（end_id 游标）
          │ 统一限速（≥300ms/请求，失败指数退避，最多 5 次）
归一化  ── 统一 Schema：Account / Character / GachaRecord(game, uid, ts, gacha_type, item, rank, id)
存储层  ── SQLite 为主，JSONL 归档；唯一键 (game, uid, gacha_type, id) 做增量去重
分析层  ── 保底计算、出率统计、资源规划（树脂/开拓力/电池回满时间）
只读约束 ── HTTP 方法白名单仅 GET；签到/领取/兑换等 POST 一律不封装
导出层  ── UIGF v4.2（hk4e / hkrpg / nap 三键），供用户迁移到其它工具
```

### 8.3 关键工程点

1. **`authkey` 失效是第一失败路径**：表现为业务码失败或 `authkey timeout`，必须提示"请重新打开游戏内历史记录并重新粘贴链接"，不能静默返回空。
2. **游标去重**：以 `(game, uid, gacha_type, id)` 为幂等键；首次全量，之后拉到"已存在的最早一条"即停，避免每次重拉一年数据。
3. **UIGF 导出是产品底线**：不导出就把用户数据锁死在工具里；UIGF 认证要求**导入与导出同时实现**（`⚠️ UIGF 标准`）。
4. **多账号/多角色**：一个通行证可绑多个 uid（国服/国际服、官服/B 服），模型必须一对多，抽卡按 uid 分库。
5. **限速、探测与 salt 热替换**：抽卡分页与战绩刷新都要节制（过快会导致后续请求失败）；国际服三形态并存，启动时按 `404/业务码` 回退，不写死单一基址；salt/版本号抽成独立可替换模块，改版时只改一处。

---

## 九、现成方案与开源实现

### 9.1 UIGF 标准（生态基座）

| 项 | 内容 | 证据 |
|---|---|---|
| 全称 | Uniformed Interchangeable GachaLog Format Standard | ⚠️ UIGF 文档 |
| 当前版本 | **v4.2**（v4.0 合并 SRGF 并新增绝区零；v4.1 支持星铁 v3.4 新池型；v4.2 支持千星奇域） | ⚠️ UIGF 文档 |
| 顶层结构 | `info` + `hk4e[]` + `hkrpg[]` + `nap[]` + `hk4e_ugc[]`，每项含 `uid`/`timezone`/`lang`/`list[]` | ⚠️ UIGF 文档（schema） |
| 兼容性 | **v4.0+ 对 v3.0 及以下、SRGF v1.0 不向下兼容** | ⚠️ UIGF 文档 |
| 发起方 | DGP-Studio（Snap.Hutao）联合多家祈愿记录应用共同维护，现由 SnapHutaoRemasteringProject 继任 | ⚠️ Snap.Hutao 文档 |

### 9.2 项目与工具

| 项目 | 语言 | 覆盖 | 状态 | 备注 |
|---|---|---|---|---|
| [SnapHutaoRemasteringProject/Snap.Hutao.Remastered](https://github.com/SnapHutaoRemasteringProject/Snap.Hutao.Remastered)（原 `DGP-Studio/Snap.Hutao`，`❓` 本次未能验证可达，疑似已迁移） | C# | 原神为主：祈愿、便笺、角色、成就、UIGF | Remastered 继任仓活跃；文档站 [hutaorp.org](https://hutaorp.org) 可打开 | 祈愿导出原理写得最清楚，**首选阅读** |
| [biuuu/genshin-wish-export](https://github.com/biuuu/genshin-wish-export) | Electron/JS | 原神抽卡导出 + Excel | 长期维护 | 最小可读实现，`end_id` 翻页范式来源 |
| [biuuu/star-rail-warp-export](https://github.com/biuuu/star-rail-warp-export) | Electron/JS | 星铁跃迁记录导出 | 活跃 | 同作者同架构，换 endpoint 即可 |
| [thesadru/genshin.py](https://github.com/thesadru/genshin.py) | Python | **三款战绩 + 抽卡全路由**（`routes.py`） | 活跃 | 域名/路径对照最全，本文主要交叉验证源 |
| [Scighost/Starward](https://github.com/Scighost/Starward) | C# | 原神+星铁+绝区零：战绩、便笺、抽卡 | 高度活跃 | **三游戏覆盖最完整**，DS 与域名回退可参考 |
| [lgou2w/HoYo.Gacha](https://github.com/lgou2w/HoYo.Gacha) | Rust | 三款抽卡（含 URL 提取） | 活跃 | 一站式，含 `authkey` URL 抓取器 |
| [yoimiya-kokomi/Miao-Yunzai](https://github.com/yoimiya-kokomi/Miao-Yunzai) | JS | 三款战绩/便笺查询（QQ 机器人） | 活跃 | `apiTool.js` 是接口清单密集参考 |
| [Womsxd/MihoyoBBSTools](https://github.com/Womsxd/MihoyoBBSTools) | Python | 米游社签到 + 凭据链 | 活跃 | `setting.py` 记录 salt 与版本对应 |
| [UIGF-org/mihoyo-api-collect](https://github.com/UIGF-org/mihoyo-api-collect) | 文档 | 米游社 API 合集 | **已弃用**（README 指示迁 [mihoyo-api-sdk](https://github.com/UIGF-org/mihoyo-api-sdk)，该仓 2026-11-14 经 jsDelivr 目录实测存在、含 TypeSpec 源码；同组织 `UIGF-SDK` 仅 74 B README 存根） | 早期最系统 dump，仅作历史参考 |

**证据仓库**（第四节的域名/参数出处，仅作可追溯引用，不评估其维护状态）：[kyaru-bot](https://github.com/KaikyuLotus/kyaru-bot)、[xunkong](https://github.com/xunkong/xunkong)、[ZZZ-Plugin](https://github.com/ZZZure/ZZZ-Plugin)、[ZZZ-Archive](https://github.com/mrfatworm/ZZZ-Archive)、[hoyoverse-api](https://github.com/torikushiii/hoyoverse-api)、[hoyolab-auto](https://github.com/torikushiii/hoyolab-auto)、[March7th](https://github.com/Mar-7th/March7th)、[StarRailTool](https://github.com/Scighost/StarRailTool)、[GenshinPlayerQuery](https://github.com/Azure99/GenshinPlayerQuery)、[gsuid-utils](https://github.com/Genshin-bots/gsuid-utils)、[genshin-gacha-export](https://github.com/sunfkny/genshin-gacha-export)、[yuanshenlink](https://github.com/qyinter/yuanshenlink)、[go-hoyolab](https://github.com/dvgamerr-app/go-hoyolab)。

> 共同注意：这些工具大多需要 `stoken` 或 `authkey`。**只用本地运行、开源可审计的**，不要用来路不明的在线"代查"网站。

---

## 十、风险与合规

### 10.1 协议条款（⚠️ 二手引用，未核对官方 PDF 原文）

官方出处：《米哈游游戏使用许可及服务协议》[官方 PDF](https://fastcdn.mihoyo.com/static-resource-v2/2023/07/11/1f8ab139d4f242ccb6be673c437f0f29_465949158906749511.pdf)（**2023-07 版**，实测 HTTP 200、`application/pdf`、319,274 B）。该 PDF **正文本次未能解析**；[sr.mihoyo.com/terms/user](https://sr.mihoyo.com/terms/user) 实测为 Nuxt SPA 壳（200 但无条款正文），**不作为条款证据**。下表内容来自公开转述，**条号仅作定位参考，不可作为正式引用**。

| 条款 | 内容（转述） | 对本方案的影响 |
|---|---|---|
| `❓ 第 2 条` | 游戏（含"相关数据、电子文档"）的著作权、商标权、专利权、商业秘密等均归米哈游 | 导出数据**不能商用、不能公开发布数据集** |
| **`❓ 第 10 条`** | 禁止"反向工程、反向汇编、反向编译"，禁止对"终端内存数据、客户端与服务器端交互数据、系统数据"进行"复制、修改、挂接运行或创作衍生作品，包括使用非经合法授权的第三方工具/服务接入软件和相关系统" | **本方案最大条款风险**：读取半公开 HTTP 接口正落在此句射程内 |
| `❓ 第 26 条` | 未经书面允许，不得通过第三方软件公开全部或部分展示、复制、传播游戏画面 | 限制"对外展示他人数据"类产品 |
| `❓ 账号共享/转让类（条号未定位）` | 账号仅限本人使用，不得出借、转让、共享 | **禁止做托管服务**（收 stoken = 共享账号） |
| `❓ 数据保存期限类（条号未定位）` | 保存期限由米哈游决定，有权清除 | 抽卡记录不保证留存，本地归档是刚需 |

> **时效风险**：所引 PDF 为 **2023-07 版**，现协议可能已更新，条款编号、措辞与适用范围均可能变动；正式引用前必须核对当前生效版本原文（第十一节 #10）。

### 10.2 实务风险

- **风控与限流**：接口侧确有速率限制（Snap.Hutao 文档明确"过快的请求会导致后续请求失败"），且 `x-rpc-device_id` 是设备指纹，纯 HTTP 伪造天然可疑。**未检索到带时间戳的封号实证**，但"现在没封"不等于合规。
- **接口漂移**：salt 随米游社版本轮换、国际服域名三形态并存、绝区零另立路径体系——**任何依赖此链路的工具都需持续维护预算**。
- **凭据泄露**：`stoken` 等同账号读写权限，泄露后果远重于 `authkey`；工具应默认不索取 `stoken`、本地加密、一键清除。
- **数据时效与灰区传导**：战绩数据来自游戏侧同步快照，离线时偏旧，界面须标注数据时间；使用第三方工具可能被解释为违反"未经授权的第三方软件"条款，工具方应首次运行即明示风险。

### 10.3 合规设计清单（做产品时逐条落实）

- [ ] 全链路只读，HTTP 方法白名单仅 GET，不封装签到/领取/兑换
- [ ] 默认路径不需要 `stoken`（优先 authkey URL / 手动粘贴）
- [ ] 凭据仅存本地，加密 + 一键清除，不上传、不遥测
- [ ] 明确告知"非官方工具，使用风险自负"
- [ ] 严格限速 + 缓存复用，禁止高频轮询；不提供代登录、代签到、代抽卡等托管能力
- [ ] 不接受付费代查、不出售数据、不公开他人数据
- [ ] 支持 UIGF 导出与本地删除，尊重用户数据自主

---

## 十一、待实测验证清单

本次为资料调研，以下结论需拿到真实账号后验证（**不要在生产环境直接试，务必低频**）：

| # | 待验证项 | 验证方法 |
|---|---|---|
| 1 | **`authkey` 真实有效期**（"6 个月"之说无来源） | 记录签发时间，每日一次极小请求（`size=1`），记首次失败时刻，区分"保留期到期"与"凭据过期" |
| 2 | 抽卡记录真实保留期是"1 年"还是更短/更长 | 用老账号拉最早 `id` 与游戏内总数比对，看最早记录距今天数 |
| 3 | 国际服战绩基址三种形态哪个当前有效 | 同账号依次试 `bbs-api-os` / `api-os-takumi` / `sg-public-api`，记录返回码 |
| 4 | DS1/DS2 与 `x-rpc-client_type` 的正确映射（文档自相矛盾） | 固定端点，分别以 client_type 2/4/5 配 DS1/DS2 请求，看业务码 |
| 5 | 绝区零 `gacha_type` 1/2/3/5 的池型语义 | 对照游戏内四频段抽数总量与接口返回条数 |
| 6 | 星铁/绝区零 `page` 与 `end_id` 混用是否被接受 | 固定 `end_id` 改 `page`，观察是否重复/跳条 |
| 7 | 充值记录自助查询域是否仍可用（三款） | 手工构造 `*_self_help_query` 请求，看是否返回账单 |
| 8 | 绝区零 `/gacha_record`（cookie 直读）能否替代 authkey 链路 | 同账号两路对比条数与首尾记录 |
| 9 | `challenge_boss` 是否确为"末日幻影" | 对照游戏内末日幻影期数与接口 `schedule_type` |
| 10 | 账号共享与数据保存条款的准确条号 | 人工核对官方 PDF 目录与正文 |
| 11 | `public-operation-hk4e`（现域）与 `hk4e-api`（旧域）是否同一数据集 | 同一 authkey 分别请求，比对首条 `id` 与总条数 |

---

## 十二、最终建议

1. **做「本地只读账号档案 + 抽卡归档」工具，技术上完全可行**：一套凭据层 + 三个战绩适配器 + 一套抽卡采集器（三款仅换域名与 `game_biz`）。
2. **优先级倒挂：抽卡先做，战绩后做。** 抽卡维护成本最低（无 DS、无 salt）、数据价值最高、且**受保留期约束不可回溯**；战绩数据更丰富，但 salt 轮换使其成为长期成本中心。
3. **默认不索取 `stoken`**：抽卡走"用户粘贴一条 URL"，战绩走"扫码登录后的 ltoken"，权限升级做成显式高级选项。
4. **三条底线**：不做托管、不做写操作、不碰客户端协议——同时决定合规下限与维护上限；若对外提供服务，正确路径是官方商务/开放平台（本次未检索到公开申请渠道），而非把半公开接口产品化。

### 分阶段落地路线（建议）

| 阶段 | 目标 | 范围 | 预估工作量 |
|---|---|---|---|
| P0 验证 | 打通"能拿到数据" | 单账号手动粘 authkey，拉原神 1 页 + 星铁 1 页 + 绝区零 1 页 | 0.5 天 |
| P1 MVP | 三款抽卡归档 + 出率统计 | authkey 采集器 + 游标去重 + SQLite + UIGF 导出 | 3–5 天 |
| P2 账号档案 | 角色/深渊/便笺快照 | 扫码登录 + cookie 层 + DS 模块 + 三游戏战绩适配 | +5 天（DS 与域名回退占一半） |
| P3 长期运行 | 定时增量 + 保底推算 | 退避重试、凭据到期重登、变体探测、通知 | +3 天 |
| P4 兜底 | 接口漂移应对 | salt 热替换、形态回退、失败降级到 UIGF 导入导出 | 持续（每版本 0.5–1 天） |

---

### 术语对照

| 术语 | 本文（米哈游） | 另两份调研的对应物 |
|---|---|---|
| 账号主体 | 米哈游通行证（`ltuid_v2` / `stuid`） | 库洛：库街区账号（通行证的下游社区端）；腾讯：QQ/微信（身份层）→ 大区角色（数据层） |
| 读数据凭据 | `ltoken_v2` + `ltuid_v2`（或 `cookie_token`） | 库洛：库街区 `token`；腾讯：AMS `token`（6 位活动接口编号，语义在服务端 `❓`） |
| 抽卡凭据 | `authkey`（URL 参数，非 Cookie） | 库洛：`recordId` + `playerId`/`serverId`（**无需 token**）；腾讯：`❓` 未见抽卡类记录（小程序未验证） |
| 请求签名 | `DS`（DS1/DS2，仅战绩接口） | 库洛：`sign`（仅国际服 SDK 登录链，主站无）；腾讯：`❓` 是否有签名/时间戳校验未证实 |
| 历史保留期 | 抽卡约 1 年（`⚠️` 未承诺） | 库洛：约 180 天（`⚠️` 第三方口径）；腾讯：战绩可回溯期限 `❓` 未实测 |

## 参考来源

- [UIGF-org：统一可交换抽卡记录标准 v4.2（三游戏 schema 与 gacha_type 枚举）](https://uigf.org/zh/standards/uigf.html)
- [UIGF-org：米哈游 API 合集 · 鉴权（DS1/DS2、salt、cookie 族、请求头）](https://uigf.org/zh/mihoyo-api-collection/other/authentication.html)
- [Snap Hutao Remastered 文档：祈愿系统与导出原理（保留期 1 年、authkey 五种来源、限流）](https://hutaorp.org/zh/advanced/Gacha-system-and-export-principal)
- [Snap Hutao Remastered 文档：使用第三方工具获取有 Stoken 的 cookie](https://hutaorp.org/zh/advanced/get-stoken-cookie-from-the-third-party)
- [thesadru/genshin.py：三款游戏路由表（域名/路径对照主要交叉验证源）](https://github.com/thesadru/genshin.py)
- [Scighost/Starward：三游戏战绩、便笺、抽卡实现](https://github.com/Scighost/Starward)
- [biuuu/genshin-wish-export：原神抽卡导出（`end_id` 翻页范式）](https://github.com/biuuu/genshin-wish-export)
- [biuuu/genshin-wish-export issue #15：authkey timeout 实证](https://github.com/biuuu/genshin-wish-export/issues/15)
- [Scighost/Starward issue #271：Authkey timeout 实证](https://github.com/Scighost/Starward/issues/271)
- [lgou2w/HoYo.Gacha：三款抽卡端点与 URL 提取](https://github.com/lgou2w/HoYo.Gacha)
- [yoimiya-kokomi/Miao-Yunzai：三款战绩接口清单（apiTool.js）](https://github.com/yoimiya-kokomi/Miao-Yunzai)
- [Womsxd/MihoyoBBSTools：凭据链与 salt/版本对应](https://github.com/Womsxd/MihoyoBBSTools)
- [UIGF-org/mihoyo-api-collect：米游社 API 合集（已弃用）](https://github.com/UIGF-org/mihoyo-api-collect)
- [UIGF-org/mihoyo-api-sdk：API 合集继任项目](https://github.com/UIGF-org/mihoyo-api-sdk)
- [米哈游游戏使用许可及服务协议（官方 PDF，2023-07 版）](https://fastcdn.mihoyo.com/static-resource-v2/2023/07/11/1f8ab139d4f242ccb6be673c437f0f29_465949158906749511.pdf)
- [《崩坏：星穹铁道》游戏使用许可及服务协议（官方页面）](https://sr.mihoyo.com/terms/user)
- [NGA：抽卡相关工具汇总帖（2022，"仅提供最近半年"说法来源）](https://bbs.nga.cn/read.php?tid=30686132)
