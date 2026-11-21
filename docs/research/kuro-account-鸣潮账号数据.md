# 《鸣潮》账号数据读取方案调研
> 调研时间：2026-11-14
> 调研范围：**读取「自己的」账号数据**（用户自行提供登录态）
> 合规边界：仅基于公开资料与半公开 HTTP 接口的**行为分析**，不涉及客户端反编译、不涉及内存修改/注入、不绕过加密与风控
> 交付物：方案对比 + 接口清单 + 风险结论（实现代码不在本次范围）
> 证据分级：`✅ 官方`（官方页面/官方文档可观察到的行为）、`⚠️ 社区`（GitHub 实现、dump 文档）、`❓ 未证实`（转述、无代码佐证）

---

## 一、结论摘要（先看这段）
1. **「可以读」，且入门门槛低于同类游戏**：库街区（kurobbs）的鸣潮数据接口**不需要请求签名**，只要一个社区 token 加一个**任意** `devCode` 就能取到账号级快照；抽卡链路连账号 token 都不需要，只要「唤取记录链接」里的几个参数。
2. **但读到的粒度比预期粗得多。** 库街区只暴露**账号级聚合**——联觉等级、索拉等级、角色数、声骸收集率、成就数、宝箱数、体力、深渊星数；**没有逐角色的等级/共鸣链/技能/武器明细**。这与《明日方舟》森空岛 `player/info` 的能力差一个量级，是本主题最重要的预期管理。
3. **抽卡是唯一「高价值 + 高时效」的数据**，且有两个硬约束：`recordId` 约 1 小时失效；官方记录保留期社区普遍按 **180 天** 计（库洛从未公告）。**接口只能持续采集，不能事后回溯。**
4. **真正的工程门槛不是签名，是两套彼此独立的凭据**：库街区 token（读账号快照）与唤取链接参数（读抽卡），获取方式、有效期、失效模式完全不同，必须分层，不能指望「一个 token 通吃」。另需纠正一个流传较广的误解：库街区主站接口**没有** `sign`；真正带 `sign` 的是**国际服游戏 SDK 登录链**（见第六节），两者不可混为一谈。
5. **最大风险仍是合规而非技术。** 《库洛用户协议》（2022-05-18 版）4.4.6 禁止「使用、制作、发布、传播未经库洛开发或授权的第三方软件、插件、外挂、系统」，4.4.4 禁止「对游戏软件内容、数据、信息进行复制、修改」，7.4 将游戏数据全部权利归库洛。**结论：只做本地、只读、用户自带凭据、不碰写接口的工具；不做托管、不做代登录。**

量化评分（5 分制，权重与仓库内其他调研一致）：

| 维度（权重） | A 库街区接口 | B 官方唤取记录 | C 客户端协议/注入 | D 本地日志/OCR |
|---|---|---|---|---|
| 数据完整度（30%） | 3 | 3 | 5 | 2 |
| 稳定性（25%） | 4 | 5 | 1 | 3 |
| 合规风险（25%，越高越安全） | 3 | 4 | 1 | 4 |
| 实现/维护成本（20%，越高越省） | 4 | 5 | 1 | 2 |
| **加权总分** | **3.45** | **4.15** | **2.20** | **2.75** |

> B 单项分最高，是因为它只解决抽卡一件事且链路最稳；实际方案应为 **B 打底 + A 补账号档案**，两者凭据互不影响，合计覆盖度最高。C 技术上可行但合规上不可接受，本次排除。

---

## 二、账号与登录体系（所有方案的地基）
《鸣潮》国服的账号载体是**库洛通行证**，库街区只是它的一个**社区客户端**（下游），而不是账号本身。这决定三件事：库街区 token 不是游戏登录态、不能直接进游戏、也不等同账号密码。

```
[登录方式]（库街区，国服手机号体系）
  ① 手机号+验证码（APP）  POST api.kurobbs.com/user/getSmsCode {mobile}
                          → POST api.kurobbs.com/user/sdkLogin {mobile, code, devCode}
  ② 手机号+验证码（Web）  POST api.kurobbs.com/user/getSmsCodeForH5   Header: Source: h5
                          → POST api.kurobbs.com/user/loginForH5 {mobile, code}
  ③ token 直填            用户从自己已登录的会话复制 token
     ↓ data.token / data.refreshToken（JWT 形态，载荷含 userId）
[绑定] POST /user/role/findRoleList {gameId} → userId / roleId / serverId
[角色卡] POST /gamer/role/list {gameId:3} → 等级、角色数、声骸收集率、成就数
[快照] POST /aki/roleBox/akiBox/baseData {gameId:3, roleId, serverId}
```

- **APP token 与 Web token 不通用**，且 **APP 端同一时间只能有一个登录**（换 token 顶掉上一个）。这是第三方工具最常见的「把用户手机端挤下线」投诉来源（⚠️ 社区：接口文档与插件帮助文案两处独立印证）。
- **登录会触发极验**：`getSmsCode` 可能返回 `geeTest` 字段，需带 `geeTestData` 重发。社区实现内置极验求解——**属绕过风控，本方案不采用**，宁可退回「用户手动粘贴 token」。
- **token 有效期约两个月**（⚠️ 社区口径），失效表现为 `220`；`refreshToken` 虽返回，但**未检索到可用的刷新端点**。密码登录还叠了一层客户端混淆（base64 后 4 步换位），**建议整条放弃**，只保留验证码与 token 直填。

`userId` / `roleId` / `serverId` 必须分清，混用会直接拿不到数据：

| 标识 | 含义 | 示例 |
|---|---|---|
| `userId` | 库街区账号 ID（社区身份） | `10065669` |
| `roleId` | 游戏角色 ID（鸣潮 UID） | `101812955` |
| `serverId` | 区服 ID（32 位十六进制串） | 国服 `76402e5b20be2c39f095a152090afddc` |
| `devCode` | 设备码，**必须但服务端不比对** | 任意串 |

**国服 / 国际服差异**（截至 2026-11 调研）：

| 维度 | 国服 | 国际服 |
|---|---|---|
| 账号入口 | 库街区 App（手机号体系） | 无库街区；走库洛全球 SDK（邮箱体系） |
| 身份标识 | 库街区 `userId` + `roleId` | 仅 `roleId`（游戏内 UID） |
| `serverId` | 统一 `76402e5b20be2c39f095a152090afddc` | Asia `86d5218…be9650`、America `591d6af3a3090d8ea00d8f86cf6d7501`、Europe `6eb2a235b30d05efd77bedb5cf60999e`、HMT `919752ae5ea09c1ced910dd668a63ffb`、SEA `10cd7254d57e58ae560b15d51e34b4c8` |
| 抽卡域名 | `gmserver-api.aki-game2.com` | `gmserver-api.aki-game2.net` |
| 登录入口 | `api.kurobbs.com/user/*` | `sdkapi.kurogame-service.com/sdkcom/v2/login/emailPwd.lg` |
| 协议主体 | 广州库洛科技有限公司 | HK KURO GAMES LIMITED（英文 Terms，2025-09-29 生效） |

> **扫码登录：未证实（❓）。** 库街区 App 内确有「扫一扫」，但公开资料显示其用于社区/活动扫码，**未检索到任何「生成登录二维码 + 轮询状态」的接口**。社区插件里的「在线登录」是把手机号+验证码交给**插件作者的服务器**代登录（托管形态，本方案排除）。结论：**扫码登录在库街区侧不成立，不要按「像森空岛那样扫码」来设计。**

---

## 三、技术路线对比

| 路线 | 做法 | 能拿到的数据 | 可行性 | 合规风险 | 维护成本 |
|---|---|---|---|---|---|
| **A. 库街区接口**（档案主力） | 复刻库街区 App/Web 请求（token + devCode，无签名） | 账号聚合快照、体力、深渊、探索度、声骸收集率 | ★★★★ | 中（4.4.6） | 中（字段漂移） |
| **B. 官方唤取记录**（抽卡主力） | 取唤取链接参数，直接请求 gacha API | 全池抽卡历史（分池一次拉全） | ★★★★★ | 中低（等同官方自助查询） | 低 |
| **C. 客户端协议 / 注入** | 直连游戏服务器或注入 dylib 提取凭据 | 理论全量（含逐角色养成） | ★★ | **高**（4.4.3/4.4.4/4.4.5） | 极高 |
| **D. 本地日志 / UI 自动化** | 读游戏日志里的唤取链接；或截图 OCR | 仅日志/屏幕可见内容 | ★★★ | 低（不碰网络协议） | 高 |

**结论：A + B 覆盖「账号档案 + 抽卡历史」，两条链路凭据独立、可各自降级；C 排除；D 作为 B 的凭据获取兜底（见 8.3）。**

明确排除的两条路线：① **客户端反编译/注入**——直接踩 4.4.3「反向工程、反向汇编、反向编译」与 4.4.5「修改或伪造运行中的指令、数据」，且库洛在 4.6 保留「了解终端内存及同时运行程序」的权利，注入类工具被识别只是时间问题；② **托管 SaaS / 代登录**——把 token 收进自己服务器等于替用户持有账号控制权，直接踩 2.4.3「禁止通行证账号交易、借用或转让」。

---

## 四、库街区接口清单
> 库洛**没有公开 API 文档**。下列 endpoint 全部来自社区 dump 与可运行实现，一律标 `⚠️ 社区`；`✅ 官方` 仅用于「该功能在官方页面/App 上确实存在」，不代表接口被官方认可。

### 4.1 账号层

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 | 证据 |
|---|---|---|---|---|---|
| 发送验证码（APP） | `https://api.kurobbs.com/user/getSmsCode` | POST | `mobile` | 无 | ⚠️ 社区 |
| 验证码登录（APP） | `https://api.kurobbs.com/user/sdkLogin` | POST | `mobile`、`code`、`devCode`、`gameList` | 无 | ⚠️ 社区 |
| 验证码发送/登录（Web） | `https://api.kurobbs.com/user/getSmsCodeForH5` → `/user/loginForH5` | POST | `mobile`、`code`、`geeTestData` | `Source: h5` | ⚠️ 社区 |
| 绑定角色列表 | `https://api.kurobbs.com/user/role/findRoleList` | POST | `gameId`（战双 2 / 鸣潮 3） | token | ⚠️ 社区 |
| 角色卡片（社区展示） | `https://api.kurobbs.com/gamer/role/list` | POST | `gameId=3` | token | ⚠️ 社区 |

`role/list` 返回（**这是社区能拿到的最像角色卡的东西**）：`roleId`/`roleName`、`serverId`/`serverName`、`gameLevel`（联觉等级）、`roleNum`（角色数，仅计数）、`phantomPercent`（声骸收集进度 0–1）、`achievementCount`、`gameHeadUrl`。

### 4.2 鸣潮账号快照（`akiBox`，2025-05-25 迁版）

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 | 证据 |
|---|---|---|---|---|---|
| 基础数据/我的资料 | `https://api.kurobbs.com/aki/roleBox/akiBox/baseData` | POST | `gameId=3`、`roleId`、`serverId` | token + `source` + 随机 `devCode` | ⚠️ 社区 |
| 数据坞/声骸收集 | `https://api.kurobbs.com/aki/roleBox/akiBox/calabashData` | POST | 同上 + `channelId=19`、`countryCode` | 同上 | ⚠️ 社区 |
| 探索度 | `https://api.kurobbs.com/aki/roleBox/akiBox/exploreIndex` | POST | 同上 | 同上 | ⚠️ 社区 |
| 小组件/数据终端 | `https://api.kurobbs.com/gamer/widget/game3/getData`（`refresh` 同参、数据更准） | POST | `roleId`、`serverId`、`type`、`sizeType` | token | ⚠️ 社区 |

三点必须知道：① 前三个接口的 `data` 是**字符串包裹的 JSON**，需二次解析；② 成功后业务码是 `200`，但 `serverId` 传错**不报错、返回全 `null`**，`roleId` 未绑定返回 `6001`——**必须做「空数据 = 失败」判定**；③ 旧版 `/gamer/roleBox/aki/*`（2024-06-19）已标注失效，替代为 `/aki/roleBox/akiBox/*`，这是字段会漂移的直接证据。

`baseData` 可读字段（全部为账号级聚合）：

| 字段 | 内容 | 字段 | 内容 |
|---|---|---|---|
| `level` / `worldLevel` | 联觉等级 / 索拉等级 | `energy` / `maxEnergy` | 结晶波片 / 上限 |
| `storeEnergy` / `storeEnergyLimit` | 结晶单质 / 上限 | `activeDays` | 活跃天数 |
| `roleNum` / `achievementCount` | 角色数 / 成就数 | `boxList` / `treasureBoxList` | 奇藏箱分类数量 |
| `phantomBoxList` | 潮汐之遗（按品质） | `rougeScore` / `rougeTitle` | 当期异想分数 / 名称 |
| `weeklyInstCount` / `Limit` | 周本收取次数 / 上限 | `bigCount` / `smallCount` | 中/小型信标解锁数 |

`getData` 把每个系统拆成同构对象（`cur`/`total`/`refreshTimeStamp`），最适合做仪表盘：

| 区块 | 内容 | 备注 |
|---|---|---|
| `energyData` | 结晶波片 + **回满时间戳** | 可直接算「几点回满」 |
| `livenessData` / `storeEnergyData` | 每日活跃度 / 结晶单质 | 后者上限 480 |
| `towerData` | 逆境深塔·**深境区** | `cur/total` 为星数（12/36） |
| `slashTowerData` | 冥歌海墟·禁忌海域 | 按「再生海域」轮换 |
| `weeklyData` / `weeklyRougeData` | 战歌重奏 / 「千道门扉的异想」 | 后者与「深坠异想奇境」关系见第七节 |
| `hasSignIn` / `signInTxt` | 社区签到状态 | **只读展示，不调签到写接口** |

`calabashData`：`level`（数据坞等级）、`maxCount`（声骸总数）、`unlockCount`、`cost`、`baseCatch`/`strengthenCatch`、`phantomList[]`（每类 `star`/`maxStar`）。**这是「图鉴收集度」，不是个人声骸实例的主副词条。**
`exploreIndex`：`exploreList[].country` → `countryProgress`（字符串包裹的 float）→ `areaInfoList[]`（`areaProgress` + 探索物 `itemList[].progress`），按国家维度切分。

---

## 五、抽卡（唤取）记录链路
鸣潮抽卡**不走库街区**，而走游戏侧独立的 gacha 服务：玩家在游戏内打开「终端 → 唤取 → 唤取记录」时客户端请求该服务，官方网页版唤取记录页（本次实测 HTTP 200 存活）复用同一链路。

| 用途 | Endpoint | 方法 | 关键参数 | 鉴权 | 证据 |
|---|---|---|---|---|---|
| 官方唤取记录页 | `https://aki-gm-resources.aki-game.com/aki/gacha/index.html#/record` | GET | URL query 携带全部参数 | 无 | ✅ 页面存在 ⚠️ 参数来自社区 |
| **抽卡查询（国服）** | `https://gmserver-api.aki-game2.com/gacha/record/query` | POST | 见下表 | **无 token** | ⚠️ 社区（双实现一致，实测存活） |
| 抽卡查询（国际服） | `https://gmserver-api.aki-game2.net/gacha/record/query` | POST | 同上 | 无 | ⚠️ 社区 |

请求体（`application/json`）：

| 字段 | 内容 | 说明 |
|---|---|---|
| `playerId` | 游戏角色 UID（即 `roleId`） | 必填 |
| `recordId` | 唤取记录 ID | 必填，**约 1 小时失效**（⚠️ 社区） |
| `serverId` | 区服 ID | 与库街区 `serverId` 同源 |
| `cardPoolType` / `languageCode` | 卡池类型 / 语言 | 逐池请求；语言影响返回 `name` |
| `cardPoolId` | 卡池 ID | **可传空串**（两实现均成功） |

响应（`code=0` 为成功，**不是 200**——与库街区相反，联调最易踩坑）：`data[]` 每条含 `cardPoolType`（字符串）、`resourceId`（**`>= 100000` 为武器，否则角色**）、`qualityLevel`（3/4/5 星）、`resourceType`、`name`、`count`、`time`（`YYYY-MM-DD HH:mm:ss`）。

**分页：没有分页。** 这是与《明日方舟》《终末地》最大的实现差异——**单次请求即返回该 `cardPoolType` 下全部记录**，实现侧只做「按池循环 + 本地去重」，无任何 `page`/游标参数。因此增量同步只能靠**时间与内容去重**，不能靠「翻到已知记录就停」的游标策略。

**「一条记录 = 一抽」？** 数据模型是**逐条物品**，`count` 为数量，社区统计工具均按条数累加抽数——与《明日方舟》「十连算 1 条、内含 10 个干员」语义**相反**。但单条 `count` 是否可能 >1 表示十连合并，两实现均未断言，列入待实测。

**保留期约 180 天**：来自第三方平台帮助中心自述（「仅能获取您 180 天内的唤取历史，若超过 180 天未更新，则中途记录可能与实际存在偏差」）与玩家侧相同说法，但**库洛从未公告**；协议 7.5 只说「有权自行决定游戏数据的保存期限」，7.6 保留「定期转移或清除过往游戏数据」的权利。**⚠️/❓ 级证据，工程上必须按最保守假设设计。**

卡池枚举存在**两个不同版本**，本身即漂移证据：

| 来源 | 覆盖 | 备注 |
|---|---|---|
| `wuwa-gacha-analyzer`（Python） | 1–13 | 1 角色活动、2 武器活动、3 角色常驻、4 武器常驻、5 新手、6 新手自选、7 感恩定向、8 角色新旅、9 武器新旅、10 角色联动、11 武器联动、12 角色忆旅、13 武器忆旅 |
| `kuro.py`（SDK） | 1–7、10、11 | 缺 8/9/12/13，未跟进新增池型 |

> 结论：**卡池类型必须做成「配置表 + 未知类型兜底」**，遇到未知 `cardPoolType` 按「类型 N」原样入库而非丢弃。

---

## 六、请求签名与设备码机制（原理级）
### 6.1 库街区主站：只有请求头，没有签名
最小可用请求头是 `source` + `token` + `devCode`，其余（`version`、`osVersion`、`model`、`lang`、`countryCode`、`distinct_id`、`ip`、`Cookie: user_token`）属「像真机」的填充项。**没有 `sign`，也没有时间戳防重放。**

| 头 | 作用 | 是否校验 | 备注 |
|---|---|---|---|
| `source` | 平台标识 | 必须 | 常见 `android`；Web 登录链用 `h5` |
| `token` | 用户凭据 | 必须 | 失效返回 `220` |
| `devCode` | 设备码 | **必须但不比对** | 可随机；部分接口把 `IP, UA` 拼入 |
| `version` / `versionCode` / `distinct_id` / `ip` | 版本、设备 UUID、上报 IP | 弱 | 后两者在 `role/list`、`findRoleList` 可省 |
| `Cookie: user_token` | Web 侧凭据 | 视接口 | 与 `token` 头同值即可 |

**`devCode` 的隐性作用是「IP 上报」**：2024-06-28 库洛曾把内容类接口切到 `event.kurobbs.com` 并要求 `devCode` 内嵌 IP，次日回滚。这意味着**纯 HTTP 客户端天然带「IP 与设备不一致」的指纹**，是风控识别点之一，也是必须限速与复用缓存的原因。

### 6.2 国际服 SDK 登录链：有真实 `sign`
`sign` 出现在 `sdkapi.kurogame-service.com/sdkcom/v2/*`（邮箱密码登录、换 token、token 校验）这一层（⚠️ 社区还原，可运行实现验证）：

```
sign = md5_code( concat( "{k}={v}&" for k in sorted(params)
                         if k not in {"sign","market"} and v is not null ) + appKey )
md5_code(s):  h = hex(md5(s)).lower()
              if len(h) >= 23: 交换 (h[1],h[13])、(h[5],h[17])、(h[7],h[23])
              return h
appKey:  国服 = ""（空串）    国际服 = "32gh5r0p35ullmxrzzwk40ly"
```

- 参与签名的字段**包含** `client_id`、`productId`、`productKey`、`projectId`、`deviceNum`、`sdkVersion` 等固定值，任一处随客户端版本变动都会导致整体失效——**最易漂移的一层**。
- **`md5_code` 的定长换位是库洛特有的一步**，照抄「参数排序 + MD5」会一直返回签名错误。该链路需邮箱密码（打乱编码后传输），**与读取自己账号无关**，本方案不采用，仅作国际服技术备注。

### 6.3 签名/接口演进史（维护预算的依据）

| 时间 | 变更 | 影响 |
|---|---|---|
| 2024-06-19 | 旧 `/gamer/roleBox/aki/*` 上线 | 后被废弃 |
| 2024-06-28 | 内容类接口切 `event.kurobbs.com`，`devCode` 内嵌 IP | 次日回滚，仅 IP 上报保留 |
| 2025-05-25 | `/aki/roleBox/akiBox/*` 上线，旧版标注失效 | 字段结构变化，需重建模 |
| 2025-10-21 | **全部接口响应体新增 `traceId`** | 解析需容忍额外字段 |

> **签名不是主要维护成本（因为根本没有签名），字段与端点漂移才是。** 把「接口适配」做成可替换的一层，比「签名热更新」更符合本主题实际。

---

## 七、数据可得性矩阵

| 数据 | 可得性 | 来源 / 说明 |
|---|---|---|
| 账号基础档案（联觉/索拉等级、活跃天数、创角时间） | ✅ | `baseData` / `role/list` |
| 角色**数量** | ✅ | `roleNum` |
| 角色**逐条**养成（等级、共鸣链、技能、突破） | ❌ | 仅给计数；未检索到逐角色接口 |
| 武器列表 / 武器养成 | ❌ | 无接口 |
| 声骸收集度 / 收集率（数据坞等级、解锁数、星级上限、单百分比） | ✅ | `calabashData`、`role/list.phantomPercent`；**非个人声骸实例** |
| 探索度（国家/地区/探索物） | ✅ | `exploreIndex` |
| 体力（结晶波片）/ 结晶单质 | ✅ | `energyData.cur/total` + **回满时间戳**；`storeEnergyData` |
| 逆境深塔 | ⚠️ | `towerData` 仅「深境区」星数（12/36）；其余分区未见字段 |
| 冥歌海墟 / 禁忌海域 | ⚠️ | `slashTowerData`，按「再生海域」轮换，语义需实测 |
| 深坠异想奇境 / 异想类 | ⚠️ | 现字段为「千道门扉的异想」+`rougeScore`；与「深坠异想奇境」是否同一系统**未证实** |
| 战歌重奏（周本）次数 / 每日活跃度 | ✅ | `weeklyData`、`livenessData` |
| 宝箱 / 信标收集 | ✅ | `boxList`、`treasureBoxList`、`bigCount`/`smallCount` |
| **抽卡历史** | ⚠️ | 可拉全池，但 `recordId` ~1h 失效、保留期约 180 天 |
| 保底 / 大小保底推算 | ⚠️ | 需自行从抽卡历史推算；跨池共享规则数据里无标记 |
| 货币余额（星声/贝币等） | ❌ | 未见返回 |
| 仓库 / 材料 / 道具数量 | ❌ | 未见返回 |
| 好友列表 / 社交关系 | ❌ | 未见返回 |
| 邮件 / 未领取奖励 | ❌ | 未见返回 |
| 充值记录 | ❌ | 未见返回；官方仅在游戏内/客服侧提供 |

> 「❌」表示**本次检索到的接口返回结构中未出现**，不排除存在未公开的细分接口，需实测确认（见第十一节）。特别注意：**「角色盒」这个名字并不代表逐角色数据**——它返回的是账号聚合视图。

---

## 八、推荐方案
### 8.1 形态选择

| 形态 | 建议 | 理由 |
|---|---|---|
| 本地桌面/CLI 工具，用户自带凭据 | ✅ **首选** | 凭据不出本机，不构成「账号借用」，风险最小 |
| 浏览器扩展（读已登录会话） | ✅ 可接受 | 免去手动粘贴，但要处理 APP/Web token 不通用 |
| **面向他人的托管服务 / 代登录** | ❌ **不建议** | 直接踩 2.4.3「禁止账号交易、借用或转让」 |

### 8.2 技术架构（本地只读）
```
凭据层 ─ ① 库街区 token：Web 验证码登录 / 手动粘贴（避开 APP 单设备互顶）
        ② 唤取链接参数：本地日志读取 > 手动粘贴 > 抓包（优先级递减）
        │ DPAPI/钥匙串加密落盘，可一键清除，绝不写日志
采集层 ─ 快照: /gamer/role/list → /aki/roleBox/akiBox/{baseData,calabashData,exploreIndex}
        └ 面板: /gamer/widget/game3/getData
        抽卡: POST gmserver-api.aki-game2.com/gacha/record/query
              按 cardPoolType 1..13 串行，间隔 ≥500ms，失败指数退避
归一化 ─ Schema: Account / RoleCard / EchoProgress / Explore / GachaRecord
        幂等键 (uid, cardPoolType, time, resourceId)
存储层 ─ SQLite 主库 + JSONL 归档；快照按天分区保留历史
分析层 ─ 保底推算 / 出率 / 体力回满预测 / 深渊与探索度进度
只读约束 ─ 白名单仅 GET 与查询类 POST；签到、领奖、绑定角色等写接口不封装
```

### 8.3 关键工程点
1. **两套凭据分层**：库街区 token 失效（`220`）不影响抽卡采集；`recordId` 过期（~1h）不该让整个工具报错，任一路径失败只降级自身。
2. **抽卡凭据的最优获取顺序**：① 读游戏本地日志里的唤取链接（无需抓包/root，已有实现验证）→ ② 手动粘贴链接 → ③ 抓包（摩擦最大、最易拿到过期 `recordId`，放最后）。
3. **无分页下的增量**：每次全量拉当前池，用 `(cardPoolType, time, resourceId)` 幂等去重后 append；合并用「按时间截断重叠段再追加」而非简单并集（否则重复抽同角色会误判）。
4. **抽数统计口径**：按**记录条数**累加（与方舟相反），并在 UI 明示口径，避免用户拿方舟/原神的「十连=1 条」直觉质疑数据。
5. **空数据即失败**：`serverId` 错返回全 `null`、未绑定返回 `6001`，必须显式判定并提示，绝不能把空快照写库（否则历史曲线会出现「凭空归零」）。
6. **限速与退避**：≥500ms/请求、全池 ≤13 次/轮；把 `traceId` 与 `220` 一并记录，便于区分「风控」与「凭据过期」。
7. **Token 生命周期与可迁移性**：按「约 2 个月」提醒；**不自动刷新**（无公开端点）、**不静默重登**（会顶掉手机端）；导出 JSON/CSV 且字段贴近社区格式，避免用户被锁死。

### 8.4 不想自己开发：现成方案

| 需求 | 现成方案 | 形态 | 说明 |
|---|---|---|---|
| 只想看抽卡记录 | 游戏内「终端 → 唤取 → 唤取记录」 | 官方 | 零风险，无统计/导出 |
| 抽卡统计 + 保底 | [wuwatracker](https://github.com/wuwatracker/wuwatracker) | Web（在线） | 功能最全，但**数据经其服务器** |
| 抽卡导出（国服/国际服） | [WWGachaExport](https://github.com/QChan12/WWGachaExport) | Windows（C#/WPF） | 粘贴链接即可导出，最接近「本地只读」 |
| 抽卡统计（读日志） | [wuthering-waves-gacha-record](https://github.com/ningnao/wuthering-waves-gacha-record) | Windows | **不需抓包**，读日志拿链接 |
| 接入机器人 | [Yunzai-Kuro-Plugin](https://github.com/TomyJan/Yunzai-Kuro-Plugin) | 机器人插件 | 「在线登录」为托管形态，勿模仿 |

> 除「读本地日志」这一类，其余都要用户交出 token 或 `recordId`。**只用本地运行、开源可审计的，不要用在线「代查」网站。**

---

## 九、开源实现参考
DIY 的最佳阅读顺序：`Kuro-API-Collection`（字段最全）→ `kuro.py`（结构最干净）→ `WWGachaExport`（最小抽卡实现）。

| 项目 | 语言 | 覆盖 | 状态 | 备注 |
|---|---|---|---|---|
| [TomyJan/Kuro-API-Collection](https://github.com/TomyJan/Kuro-API-Collection) | 文档 | 库街区 user/gamer/aki/encourage 全量 dump | 维护中（2025-10） | **最核心来源**：`akiBox` 三件套字段表 + `PARAMS.md` 请求头总结 |
| [Wuthery/kuro.py](https://github.com/Wuthery/kuro.py) | Python | Web 登录、抽卡、公告、国际服 SDK | 活跃 | 结构最清晰；**`sign` 算法与定长换位的唯一可运行证据** |
| [TomyJan/Yunzai-Kuro-Plugin](https://github.com/TomyJan/Yunzai-Kuro-Plugin) | JavaScript | 验证码/token/在线登录 + 签到 + 体力 + 抽卡 | 活跃 | 「在线登录=作者服务器代登录」的反例；token 两月过期来源 |
| [wuwatracker/wuwatracker](https://github.com/wuwatracker/wuwatracker) | PowerShell/Web | 保底、体力、卡池历史、全球统计 | 活跃（2026-11，288★） | 托管形态对照案例 |
| [QChan12/WWGachaExport](https://github.com/QChan12/WWGachaExport) | C# (WPF) | 抽卡导出（国服/国际服） | 维护中（2026-07） | 桌面端最小实现 |
| [ningnao/wuthering-waves-gacha-record](https://github.com/ningnao/wuthering-waves-gacha-record) | Rust | 读游戏日志 → 抽卡统计 | 维护中（2026-06，43★） | **「不抓包」路线的证据** |
| [BJY-STUDIO/wuwa-gacha-analyzer](https://github.com/BJY-STUDIO/wuwa-gacha-analyzer) | Python | 13 池抓取 + 保底/UP + 本地报告 | 较新（2026-09） | 卡池枚举最全；`recordId` 1 小时失效出处 |
| [lincyppq/KuroTokenExtractor](https://github.com/lincyppq/KuroTokenExtractor) | iOS dylib | 提取 token 与 deviceId | — | ⚠️ 属注入范畴，**仅作反例**：token+设备码即全部凭据 |

---

## 十、风险与合规
### 10.1 协议条款（原文摘录）
来源：[《库洛用户协议》](https://wutheringwaves.kurogames.com/p/agreement_public.html)（**更新日期：2022 年 5 月 18 日**）

| 条款 | 内容（摘录） | 对本方案的影响 |
|---|---|---|
| 2.4.3 | 「库洛禁止用户间进行通行证账号的交易、借用或转让等行为」 | **排除托管/代登录**；把 token 收进服务器 = 借用 |
| 4.4.3 | 「对游戏软件进行扫描、探查、测试、反向工程、反向汇编、反向编译等……非法获取软件源代码」 | **排除客户端逆向/注入** |
| 4.4.4 | 「以任何方式对游戏软件内容、数据、信息进行复制、修改、增加、删除、伪造等」 | 直接针对「抓包/复制数据」，本方案最大条款风险 |
| 4.4.6 | 「以任何方式使用、制作、发布、传播未经库洛开发或授权的第三方软件、插件、外挂、系统」 | 第三方读取工具处灰色地带，**有被解释为违规的空间** |
| 4.6 | 「有权通过技术手段了解您终端设备的随机存储内存以及与库洛同时运行的相关程序」 | 本地工具**可能被反作弊扫描识别**，是真实暴露面 |
| 4.7 | 「有权根据您的游戏数据表现判断您是否存在盗用账号、使用外挂程序、作弊等……先行处理」 | 判定权在库洛，用户举证责任倒置 |
| 7.4 | 「游戏数据的全部权利归库洛所有」 | 导出数据不能商用、不能公开发布数据集 |
| 7.5 / 7.6 | 「有权自行决定游戏数据的保存期限」「有权定期转移或者清除……过往的游戏数据」 | **抽卡记录不保证留存，本地归档是刚需** |
| 11.4 | 连续三年未登录，有权删除账号及全部游戏数据 | 长期归档才有意义 |

### 10.2 其他适用规则
- [《鸣潮》公平运营声明](https://wiki.biligame.com/wutheringwaves/%E3%80%8A%E9%B8%A3%E6%BD%AE%E3%80%8B%E5%85%AC%E5%B9%B3%E8%BF%90%E8%90%A5%E5%A3%B0%E6%98%8E)（官方声明内容，经第三方维基转引 ⚠️）：严禁「利用任何第三方工具破坏游戏体验」「参与游戏账号买卖或转让」，处罚含冻结/永久封禁。本方案不修改游戏、不自动化操作，属「读取」而非「破坏体验」，但条款文本并未给读取类工具留豁免。
- [《库洛游戏个人信息保护政策》](https://sdk.kurogames.com/pro/agreement/common/language_zh-Hans/privacy_policy)（2026-10-26）：token、设备码、IP 均属个人信息，须「最小必要 + 本地存储」，不得二次共享。
- 国际服适用 [Terms of Use](https://sdk-global.kurogames.com/pro/agreement/common/language_en/terms_of_service)（HK KURO GAMES LIMITED，2025-09-29 生效），结构同源、主体不同。

### 10.3 实务风险
- **风控与封号**：未见带时间戳的鸣潮「查接口被封」实证；但库街区签到类接口已有「`code=220` 且 `success=false`」的风控表现（⚠️ 社区文档原话「签到类请求可能风控」）。**「现在没封」不等于合规，也不等于安全。**
- **接口漂移**：`roleBox` 一年内换了两代路径、卡池枚举两版不一致、`traceId` 全量新增——**任何依赖此链路的工具都需要持续维护预算**。
- **凭据泄露**：token 等同账号读写权限（含签到等写接口）。必须本地加密、明示风险、一键清除。
- **设备互顶**：APP 端单设备登录，工具若走 APP 登录方式会把用户手机挤下线——**最容易招致差评的设计缺陷**。
- **数据时效**：快照来自游戏侧同步，离线/未同步时偏旧；`getData` 偶发返回错误时间戳，需用 `serverTime` 校正。

### 10.4 合规设计清单
- [ ] 全链路只读，不封装签到/领奖/绑定等写接口
- [ ] 凭据仅存本地、加密、可一键清除，不写日志、不上传
- [ ] 明示「非官方工具，风险自负」，不承诺账号安全
- [ ] 严格限速 + 复用缓存，避免高频轮询
- [ ] 不提供代登录/代签到/在线代查
- [ ] 不内置极验求解与密码混淆逻辑；不使用「抢码/注入」类组件
- [ ] 提供数据导出与删除，尊重用户数据自主

---

## 十一、待实测验证清单
本次为资料调研，以下结论需拿到真实账号后验证（**不要在生产环境直接试**）：

| # | 待验证项 | 验证方法 |
|---|---|---|
| 1 | **抽卡记录保留期是否真约 180 天**（第三方自述，官方无公告） | 用长期未更新账号拉全池，看最早 `time` 距今天数；与游戏内记录条数比对 |
| 2 | **`recordId` 有效期**（社区称约 1 小时） | 记录获取时刻并定时重放同一 `recordId`，观察首次失败边界 |
| 3 | **十连是否合并为单条 `count=10`**，还是 10 条独立记录 | 抽一次十连后立即拉取，看新增条数与 `count` 值 |
| 4 | **卡池枚举 1–13 是否仍完整**，未知类型如何返回 | 逐值请求，记录空数组/报错/数据三种响应 |
| 5 | `cardPoolId` 传空串与传实值是否有差异 | 同一池两种传法对比条数与首尾记录 |
| 6 | **国服 `.com` 与国际服 `.net` 是否严格对应**（有实现统一用 `.net`） | 双服账号交叉请求，记录错误码 |
| 7 | **「千道门扉的异想」是否即「深坠异想奇境」** | 对比游戏内当期名称与 `rougeTitle` |
| 8 | 逆境深塔除「深境区」外是否还有其他分区字段 | 逐期对照游戏内分区星数与 `towerData` |
| 9 | 是否存在**逐角色养成**接口（未公开的 `roleBox` 细分路由） | 对照库街区 App 角色页展示项与请求（仅观察，不逆向） |
| 10 | 频率阈值：多少 QPS 触发风控表现 | 阶梯式加压（务必低频起步，避免风控） |

---

## 十二、最终建议
1. **做「本地只读账号档案 + 抽卡归档」工具，技术上完全可行**，两条链路（库街区快照 / 游戏 gacha）彼此独立，可分别降级。
2. **优先级要倒过来排**：抽卡归档**必须最先做**——它受 `recordId` 1 小时与 180 天保留期双重挤压，晚一天就永久少一天历史；账号快照随时可补，且信息量远低于预期。
3. **把预期写进产品文案**：本工具能给的是「体力、深渊星数、探索度、收集率、抽卡统计」，**给不了「我的角色练度表」**。这一点若含糊，用户会在第一次打开时就失望。
4. **不做托管、不做写操作、不碰客户端协议、不内置极验求解**；维护预算应投在「字段适配」而非「签名对抗」——本主题没有签名可对抗（除国际服 SDK 登录），真正的漂移点是端点路径、字段名与枚举值。

### 分阶段落地路线（建议）

| 阶段 | 目标 | 范围 | 预估工作量 |
|---|---|---|---|
| P0 验证 | 打通「能拿到数据」 | 手工取 token + 唤取链接，拉 1 个池 + 调 `baseData` 一次 | 0.5 天 |
| P1 MVP | 抽卡归档 + 出率/保底 | 唤取链接获取（日志优先）+ 13 池串行 + SQLite + 幂等去重 | 3–4 天 |
| P2 档案 | 账号快照与看板 | `role/list` + `akiBox` 三件套 + `widget/game3`，字段容错 | +2–3 天 |
| P3 长期运行 | 定时增量 + 提醒 | 体力回满、token 到期（约 2 个月）、保留期预警 | +2 天 |
| P4 兜底 | 接口变更应对 | 端点/字段适配层、未知卡池兜底、失败降级到手动导入 | 持续 |

---

**术语对照（跨文档统一口径）**

| 术语 | 含义 | 所属层级 |
|---|---|---|
| `token` | 库街区登录态，失效返回 `220` | 凭据层 |
| `devCode` | 设备码，必须但服务端不校验 | 请求头 |
| `roleId` | 游戏角色 UID（鸣潮 UID） | 游戏侧标识 |
| `serverId` | 区服 ID（32 位十六进制串） | 游戏侧标识 |
| `recordId` | 唤取记录 ID，约 1 小时失效 | 抽卡凭据 |
| `sign` | 仅国际服 SDK 登录链使用，库街区主站无 | 凭据层 |

## 参考来源
- [《库洛用户协议》（更新日期 2022-05-18）](https://wutheringwaves.kurogames.com/p/agreement_public.html)
- [《库洛游戏个人信息保护政策》（更新日期 2026-10-26）](https://sdk.kurogames.com/pro/agreement/common/language_zh-Hans/privacy_policy)
- [Kuro Games 国际服 Terms of Use（2025-09-29 生效）](https://sdk-global.kurogames.com/pro/agreement/common/language_en/terms_of_service)
- [《鸣潮》公平运营声明](https://wiki.biligame.com/wutheringwaves/%E3%80%8A%E9%B8%A3%E6%BD%AE%E3%80%8B%E5%85%AC%E5%B9%B3%E8%BF%90%E8%90%A5%E5%A3%B0%E6%98%8E)
- [TomyJan/Kuro-API-Collection：库街区接口 dump（含 PARAMS.md 请求头总结）](https://github.com/TomyJan/Kuro-API-Collection)
- [Kuro-API-Collection：鸣潮小组件数据（深渊/体力/肉鸽字段）](https://github.com/TomyJan/Kuro-API-Collection/blob/master/API/gamer/widget/game3/getData.md)
- [Wuthery/kuro.py：库街区/鸣潮 Python SDK（sign 算法与国际服 serverId）](https://github.com/Wuthery/kuro.py)
- [BJY-STUDIO/wuwa-gacha-analyzer：13 池抓取与「recordId 1 小时失效」](https://github.com/BJY-STUDIO/wuwa-gacha-analyzer)
- [黑盒语音帮助中心：鸣潮抽卡「仅能获取 180 天内唤取历史」（第三方口径）](https://chat.xiaoheihe.cn/home/help-center/detail/1863877197172170752)
- [WuWa Tracker：鸣潮唤取记录与保底计数工具（托管形态对照）](https://wuwatracker.com/zh-CN)
