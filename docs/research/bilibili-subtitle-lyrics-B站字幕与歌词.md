# B 站字幕获取与歌词卡切歌可行性调研

> 只读调研 + 文档，未修改 `src/**`。
> 调研时间：**2026-11-14 17:45–18:10（Asia/Shanghai）**
> 环境：仓库快照 2.49.1；网络侧用本机出口（IPv6，B 站返回定位为四川成都）；无 B 站登录态。
> 方法：直接对 B 站公开 HTTP 接口发请求（不携带 Cookie / Referer，模拟"未登录的桌面进程"）+ 读仓库现有实现 + 查官方 API 文档。
>
> **证据分级**：
> - **已核实** = 本次实测拿到响应字段，或一手官方文档明确写明；
> - **未核实** = 仅社区资料/推断，落地前必须复测；
> - **不可行** = 由协议语义或实测否定。

---

## 0. 三条结论

| # | 结论 | 依据 |
| --- | --- | --- |
| 1 | **从 SMTC 定位 B 站视频只能靠"标题 + UP 主 + 时长"模糊匹配，没有可靠主键。** 无登录态的公开接口链是：搜索 `x/web-interface/search/type` → `view?bvid=` 拿 `aid`/`cid`/`pages[]` → `player/v2` 拿字幕表。搜索接口会 **HTTP 412 风控**（本次第 3 次请求即触发），不能当稳定路径。 | 已核实（§2） |
| 2 | **字幕拿不到，除非有登录态 Cookie（SESSDATA）。** 未登录时 `view` 会返回字幕**列表**（含语种、作者、`is_lock`），但每一条 `subtitle_url` 都是空串；`player/v2` 直接给 `need_login_subtitle: true` 且 `subtitles: []`。这反而是个好消息：**不登录也能判断"这视频有没有字幕"**，可以直接产出准确的降级文案。 | 已核实（§3.1/§3.2） |
| 3 | **切歌：播放/暂停可行（需实测返回 true），上/下一首不可行。** WinRT 会话对象确实提供 `TryTogglePlayPauseAsync` / `TrySkipNextAsync` / `TrySkipPreviousAsync`，但命令只在源应用注册了对应 Media Session handler 时才生效；B 站网页没有"下一首"语义。**建议只做播放/暂停，且必须容忍返回 `false`。** | API 已核实，B 站响应待实测（§5） |

---

## 1. 现状：歌词卡已经拿到什么

`src/Plugins/Lyrics/LyricsCard.cs:445-467`（只读）：

```csharp
GlobalSystemMediaTransportControlsSessionMediaProperties props =
    await _session.TryGetMediaPropertiesAsync();
string title  = props?.Title  ?? "";
string artist = props?.Artist ?? "";
...
GlobalSystemMediaTransportControlsSessionTimelineProperties timeline = _session.GetTimelineProperties();
GlobalSystemMediaTransportControlsSessionPlaybackInfo playback = _session.GetPlaybackInfo();
bool playing = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
...
duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
```

已具备、可直接复用：

| 能力 | 来源 | 可靠性 |
| --- | --- | --- |
| 标题 | `MediaProperties.Title` | 高（浏览器会填 `document.title` 或页面 `mediaSession.metadata.title`） |
| UP 主 / 频道 | `MediaProperties.Artist` | 中（取决于页面是否设置了 artist；B 站通常会填 UP 主名） |
| 时长 | `timeline.EndTime - StartTime` | 高 |
| 播放状态 | `PlaybackInfo.PlaybackStatus` | 高 |
| 播放位置 | `timeline.Position` + 外推 | 高（仓库已有锚点外推实现） |
| **视频 URL / BV 号** | — | **拿不到**。`SourceAppUserModelId` 只给 `chrome.exe` / `msedge.exe` |
| 控制 | `TryTogglePlayPauseAsync` 等 | 见 §5 |

> 关键限制：SMTC **不暴露页面 URL**，`Title` 是唯一可用的内容线索。所以"自动识别正在看的 B 站视频"本质是一个**文本检索问题**，必然存在误匹配。

---

## 2. 从标题定位 bvid / aid / cid

### 2.1 标题 → bvid：搜索接口

**已核实**（2026-11-14 17:52，未带 Cookie/Referer 返回 `code:0`）：

```
GET https://api.bilibili.com/x/web-interface/search/type?search_type=video&keyword=<urlencode(标题)>
```

返回结构（截取关键字段）：

```json
{"code":0,"data":{"result":[
  {"type":"video","bvid":"BV1cWKV6oE7j","aid":116930266729197,
   "title":"科技梗：<em class=\"keyword\">豆包</em>…","author":"脉冲星科技",
   "duration":"1:30","pubdate":1784255400,"play":176795}
]}}
```

要点：
- `title` 里带 `<em class="keyword">` 高亮标签，**必须先剥标签再比**；实体转义是 `\u003c` 形式。
- `duration` 是 **字符串**（`"1:30"` / `"10:38"`），不是秒数；`view` 接口的 `duration` 才是 `int` 秒。
- 只返回前 20 条，`data.next` / `page` 分页。

**风险（已核实）**：本次第 3 次搜索请求（约 10 分钟内）返回 **HTTP 412**（B 站风控），响应体是挑战页。意味着：
- 搜索路径必须**限流**（建议 ≥30s 一次、进程内缓存）；
- 生产环境应带浏览器 UA + `Referer: https://www.bilibili.com/`，并准备 cookie（未核实是否足够）；
- 412 必须映射成"稍后重试"，不能当作"没有这个视频"。

### 2.2 bvid → aid / cid / 多 P

**已核实**（未带 Cookie，`code:0`）：

```
GET https://api.bilibili.com/x/web-interface/view?bvid=BV1GJ411x7h7
```

```json
{"code":0,"data":{
  "bvid":"BV1GJ411x7h7","aid":80433022,"videos":1,"duration":213,
  "title":"【官方 MV】Never Gonna Give You Up - Rick Astley",
  "owner":{"mid":486906719,"name":"索尼音乐中国"},
  "cid":137649199,
  "pages":[{"cid":137649199,"page":1,"part":"Never Gonna Give You Up - Rick Astley",
            "duration":213,"dimension":{"width":1920,"height":1080}}],
  "subtitle":{"allow_submit":false,"list":[ ... 11 条 ... ]}
}}
```

- **`cid` 有两种来源**：单 P 视频顶层的 `cid`；多 P 必须从 `pages[]` 取对应 `cid`（顶层 `cid` 只等于当前默认 P）。
- `videos` = P 数；`pages[].part` 是分 P 标题——这正好可以拿来和 SMTC 标题做**二次匹配**（见 2.4）。
- `dimension` 可给"横屏/竖屏"判断用。

### 2.3 番剧 / 直播 / 课程

| 类型 | 定位方式 | 字幕 | 证据状态 |
| --- | --- | --- | --- |
| 普通 UGC 视频 | `view?bvid=` → `pages[].cid` | `player/v2` 的字幕表 | 已核实 |
| 多 P（合集） | 同上，按 `pages[]` 逐 P | 每 P 独立 `cid`，字幕可能只挂在部分 P | 已核实（结构） |
| 番剧 / 影视（PGC） | `pgc/view/web/season?ep_id=` → 再 `player/v2?ep_id=&cid=`，**不接受 bvid** | 版权内容通常无 CC 字幕 | 未核实（本机无样本） |
| 直播 | `x/live/...`，无 `cid` 概念 | **无字幕接口** | 不可行 |
| 课程（cheese） | 搜索结果是 `type:"ketang"`、`bvid:""`、`aid` 是 season id | 无公开字幕 | 不可行（当作普通视频处理会拿到错 id） |

> 搜索接口里 `type` 可能是 `video` / `ketang` / `live_room` 等，**必须按 `type=="video"` 过滤**，否则会拿 `ketang` 的 `aid` 去调 `view` 得到无意义结果。本次实测就出现了 3 条 `ketang`。

### 2.4 匹配算法建议（按可靠性排序）

1. **必要条件**：`type=="video"` 且 `|search.duration - smtc.duration| ≤ 2s`（时长是标题之外最强的信号；把 `"1:30"` 解析成秒）。
2. **加权**：标题归一化（去 `<em>` 标签、去标点、全角转半角、去空格/emoji）后算相似度；`author` 与 SMTC `Artist` 归一化后相等则大幅加权。
3. **多 P 兜底**：若标题里含 `P1`/`第1话` 等，用 `pages[].part` 再比一次。
4. **阈值**：低于阈值宁可不匹配（见 §7 的"未能确认视频"文案），不要猜——猜错会把别的视频的字幕盖到用户屏幕上。

**这条链路的核心问题**：标题里的 `《》`、`【】`、UP 主自加的"完整版/1080P"等前缀会让精确匹配失败，而模糊匹配的假阳性代价很高。**因此建议把"用户粘贴一次 BV 号/链接"作为主路径**，自动匹配只作为可选的便利功能。

---

## 3. 字幕获取链路

### 3.1 `view` 接口：未登录能看到"有没有字幕"

**已核实**——`view` 的 `data.subtitle.list[]` 即使未登录也有内容：

```json
"subtitle":{"allow_submit":false,"list":[
 {"id":42553898841407491,"lan":"zh-CN","lan_doc":"中文（中国）","is_lock":true,
  "subtitle_url":"","type":0,"ai_type":0,
  "author":{"mid":371800306,"name":"账号已注销","is_deleted":1}},
 {"id":50776433779305472,"lan":"zh-HK","lan_doc":"中文（中國香港）","is_lock":false,
  "subtitle_url":"","author":{"mid":592667008,"name":"FF小黄人"}}
]}
```

- 11 条字幕条目，`subtitle_url` **全部为空串**；
- `is_lock` 有 `true`/`false` 混合，但**不代表能不能下载**（未登录一律空 url）；
- `author.name` 对 AI 字幕常常是空/已注销账号。

→ **可用性**：能可靠回答"这个视频有没有字幕、有哪些语种"，这就是降级文案的依据。

### 3.2 `player/v2`：明确告知需要登录

**已核实**（未带 Cookie，`code:0`）：

```json
{"code":0,"data":{
 "aid":80433022,"bvid":"BV1GJ411x7h7","cid":137649199,
 "login_mid":0,
 "need_login_subtitle": true,
 "subtitle":{"allow_submit":false,"lan":"","lan_doc":"","subtitles":[],"subtitle_position":null},
 "has_next":false,"page_no":1,
 "ip_info":{"ip":"2409:8a62:...","country":"中国","province":"四川","city":"成都"},
 "bgm_info":{"music_id":"MA400016249620278475","music_title":"发现《Never gonna give you up》"}
}}
```

- **`need_login_subtitle: true` 是这条链路上最硬的证据**：B 站明确要求登录才给字幕，且未登录时 `subtitles` 是空数组（不是有 url 的空壳）。
- `login_mid: 0` 说明请求确实是匿名态。
- `bgm_info` 额外可用：**视频里用的 BGM 曲名**——对"歌词卡"其实是比字幕更贴题的信号，值得单独评估（见 §6.3）。
- `ip_info` 会回显客户端 IP 与城市；桌面应用调用它等于把本机 IP 告诉 B 站（本来也会），但**不要在日志里打印整个响应**。

### 3.3 `wbi/v2`：不带签名也能通（重要反证）

社区普遍说法是"字幕接口必须 WBI 签名"。本次实测：

```
GET https://api.bilibili.com/x/player/wbi/v2?bvid=BV1GJ411x7h7&cid=137649199   （无 w_rid / wts）
→ HTTP 200, code:0, 与 x/player/v2 结构一致
```

**已核实**：未签名请求返回 200 且字段完整。结论：
- 对这个端点，**WBI 不是硬门槛**（至少匿名、低频、本网络出口下）；
- 但不能反推"永远不需要"——WBI 很可能是风控触发后的要求。**建议实现时：先不带签名，遇到 `-403` 再按需实现 WBI（md5 + mixin key 那套），不要一开始就背上签名复杂度。**
- 两个端点选一个即可，建议用 `x/player/v2`（语义更清楚，失败时错误码更好读）。

### 3.4 `subtitle_url` 下载：未核实

拿到 url 后（形如 `https://aisubtitle.hdslb.com/bfs/subtitle/xxxx.json`）通常还需要：

- `Referer: https://www.bilibili.com/`（防盗链）；
- 与获取 url 时**同一份 Cookie**（SESSDATA）可能必要；
- 返回体是 `{"font_size":..,"body":[{"from":0.0,"to":2.5,"content":"..."}]}`（秒为单位的起止时间）。

**以上三条均为未核实**：本机无登录态，拿不到真实 `subtitle_url` 做验证。落地前必须让有登录态的机器抓一次。

### 3.5 失败矩阵（建议直接做成状态机）

| 现象 | 判定 | 用户可见文案 | 是否可重试 |
| --- | --- | --- | --- |
| `view` → `code:-404` | 视频不存在/已删 | "找不到这个视频" | 否 |
| `view` → `code:-403` / HTTP 412 | 风控 | "B 站暂时拒绝了请求，稍后再试" | 是（退避 ≥30s） |
| `subtitle.list` 为空 | 本来就没有字幕 | "这个视频没有字幕" | 否（除非换视频） |
| `need_login_subtitle:true` 且 `subtitles:[]` | 需要登录 | "需要登录 B 站才能取字幕（见设置）" | 是（登录后） |
| 有 `subtitles[]` 但下载 403 | 防盗链/Cookie | "字幕下载被拒绝，检查登录态" | 是 |
| 标题匹配分数低 | 无法确认是哪个视频 | "未能确认正在播放的视频（可手动填 BV 号）" | 是（手动） |

---

## 4. 目标视频实测结果

**任务指定的视频《你每天用的豆包、chatgpt为什么会……》本次未能定位到 bvid。** 诚实记录过程：

1. `search/type?keyword=你每天用的豆包` → 200，前 20 条无此标题（都是"豆包"相关其它视频）。
2. `search/type?keyword=你每天用的豆包、ChatGPT` → 200，前 20 条仍无；出现 3 条 `ketang` 课程结果。
3. 第 3 次搜索请求 → **HTTP 412**（风控），无法继续翻页。
4. 通用搜索引擎也检索不到该标题（可能是较新/较小众视频，或标题被任务描述截断——末尾"……"像是人工省略）。

**已能确认的部分**：该标题符合 B 站 UGC 视频命名习惯，走 §2.1/§2.3 的同一条链路；只要拿到 bvid，后续 `view → player/v2` 与上面的 RW 样本完全一致。

**需要用户侧补做的 3 步**（拿到结果可直接回填本文）：

```text
1. 在 Chrome/Edge 打开该视频播放，Windows 音量合成器上方应出现媒体浮层（= 已注册 SMTC）。
2. 用任意 SMTC 读取工具（或本仓库 --selftest 的歌词卡路径）记录：
   Title  = ?
   Artist = ?
   EndTime - StartTime = ? 秒
3. 用 Title 调 §2.1 搜索，取 type=="video" 且时长差 ≤2s 的 bvid，再：
   curl "https://api.bilibili.com/x/web-interface/view?bvid=<bvid>"
   看 data.subtitle.list 是否非空 → 决定该视频有无字幕。
```

> 我没有启动应用、没有播放该视频，所以"SMTC 能否识别该视频标题/时长"这一条**只能是待实测**，不能写成结论。

---

## 5. SMTC 切歌 / 播放暂停可行性

### 5.1 Windows 侧：API 都在

**已核实**（Microsoft Learn，`GlobalSystemMediaTransportControlsSession`）：会话对象提供

| 方法 | 对 B 站网页的语义 |
| --- | --- |
| `TryTogglePlayPauseAsync()` | 播放/暂停，对应页面 `mediaSession` 的 `play`/`pause` handler |
| `TrySkipNextAsync()` | "下一首" |
| `TrySkipPreviousAsync()` | "上一首" |
| `TryChangePlaybackPositionAsync(long ticks)` | 拖动进度 |
| `TryPlayAsync()` / `TryPauseAsync()` / `TryStopAsync()` | 明确动作 |
| `SourceAppUserModelId` | 只给 `chrome.exe` / `msedge.exe`，**不含 URL** |

文档另外标注了 `globalMediaControl` 能力——那是**打包应用（MSIX）声明用**的；本仓库的 `docs/research/lyrics-research-歌词获取方案.md` 已实测"未打包进程可以读取会话"，控制路径同源，**未打包进程调用控制方法预计同样可行**（未逐项实测）。

**返回值语义（关键）**：这些方法返回 `IAsyncOperation<bool>`，`false` = 源应用没注册/拒绝该命令，**不是异常**。所以调用方必须把 `false` 当正常分支处理。

### 5.2 B 站网页侧：播放/暂停可行，上/下一首不可行

| 动作 | 判断 | 理由 |
| --- | --- | --- |
| 播放 / 暂停 | **可行（待实测返回 true）** | B 站网页播放器是标准"单视频播放器"，必然注册 `play`/`pause`；否则系统媒体键早就失效了 |
| 上一首 / 下一首 | **不可行** | 单个视频页面没有"上一首/下一首"语义；多 P 只有"下一 P"按钮，且 B 站未注册 `nexttrack`/`previoustrack` handler。即使调用也只会得到 `false` |
| 快进 / 快退 | 可行 | `TryFastForwardAsync` / `TryRewindAsync`，等价于系统媒体键的 ±10s |
| 拖进度 | 可行（待实测） | `TryChangePlaybackPositionAsync`，网页 `seekto` handler |

**结论**：歌词卡如果要做"切歌"，对 B 站只能退化成"快进/快退"，或者干脆不做。真正有意义的"下一首"只对**音乐类播放器**（网易云/QQ 音乐/Spotify）成立——它们注册了 `nexttrack`。

### 5.3 需要外部依赖的部分

- **读页面 URL / 精确 BV 号**：SMTC 不给 → 只能靠标题匹配，或让用户手动粘贴，或（不推荐）注入浏览器/读 UI Automation。
- **拿字幕**：必须有登录态 SESSDATA → 要么内置网页登录流程（WebView2，重），要么让用户从浏览器导出 cookie（轻但体验差且涉及凭据存储，需走 `src/Contracts/Core/SecretStore.cs` 的 DPAPI 加密后再进 `settings.json`，不得明文落盘）。

---

## 6. 实现建议（只给设计，不写代码）

### 6.1 `BilibiliSubtitleClient` 接口草案

```csharp
// 建议位置：src/Plugins/Lyrics/（插件内部，不进 Contracts —— 它是 B 站专用实现）
internal sealed class BilibiliSubtitleClient
{
    // 查询：给定 SMTC 三元组，返回候选 + 状态；不抛异常，失败写状态
    public Task<BiliMatchResult> MatchAsync(string title, string artist, double durationSeconds, CancellationToken ct);

    // 取字幕表：bvid + cid -> 字幕条目（含 needLogin 标记）
    public Task<BiliSubtitleList> GetSubtitleListAsync(string bvid, long cid, CancellationToken ct);

    // 下载并解析：subtitle_url -> List<LyricLine>（复用 LrcParser 的时间轴模型）
    public Task<IReadOnlyList<LyricLine>> DownloadAsync(string subtitleUrl, CancellationToken ct);
}

internal enum BiliFailKind { None, RateLimited, NotFound, NeedLogin, NoSubtitle, NoMatch, Network }
```

复用现有资产：
- `LyricsCard.cs` 的 `_lyricsGeneration` 代次 + `_loadAttempts` 退避模式（P0-3/P0-4/P0-6）**直接套用**，网络链路和 LRCLIB 那条完全同构。
- 时间轴类型直接用 `LyricLine`（`LrcParser` 已有），字幕的 `from/to` 秒可直接映射，**不需要新解析器**。
- 缓存：按 `bvid|cid` 经 `ICardHost.WriteState` 落卡片状态目录（宿主侧即 `CardStateStore`，已支持原子写 + `.bak`），TTL 建议 7 天；匹配结果按 `title|artist|duration` 做进程内 LRU（≤32 条），避免重复搜索触发 412。插件不得直接引用宿主的 `CardStateStore`（跨程序集边界）。

### 6.2 降级与文案（直接给用户看的句子）

| 场景 | 文案（建议） |
| --- | --- |
| 未登录 | "B 站字幕需要登录。可在设置里粘贴 SESSDATA，或改用本地 LRC。" |
| 有字幕但需登录（`view.subtitle.list` 非空 + `need_login_subtitle`） | "这个视频有 N 条字幕，登录后可自动加载。" |
| 确实没有字幕 | "这个视频没有字幕。" |
| 标题匹配失败 | "未能确认正在播放的视频。可在卡片设置里填 BV 号。" |
| 412/风控 | "B 站暂时限制了请求，稍后自动重试。" |
| 切歌不支持 | "B 站网页不支持切歌，只能暂停/继续。"（按钮置灰 + tooltip，不要点了没反应） |

### 6.3 一个被低估的替代方案：`bgm_info`

`player/v2` 在**未登录**状态下就返回 `bgm_info.music_title`（本次实测拿到"发现《Never gonna give you up》"）和 `music_id`。

对"歌词卡"来说，**视频 BGM 的歌词**往往比 UP 主的口播字幕更接近用户想要的"歌词"。建议评估：`view`+`player/v2`（都不需要登录）就能拿到 BGM 曲名 → 直接走已有的 LRCLIB 歌词链路，**绕开 SESSDATA 这个最大障碍**。这条路径只需要 `bvid`，而 `bvid` 只需标题匹配一次。

---

## 7. 风险与限制

| 风险 | 说明 | 缓解 |
| --- | --- | --- |
| 标题匹配假阳性 | 同名/近似标题很多，错配会把别的视频字幕盖上来 | 时长硬门槛 + UP 主加权 + 低分不匹配 |
| 412 风控 | 搜索接口本次第 3 次就 412；生产高频调用会被封 | ≥30s 限流、进程内缓存、失败退避 + 文案 |
| 无登录 = 无字幕 | 已核实 `need_login_subtitle:true` | 主推"手动 BV 号 + BGM 歌词"，字幕作为可选增强 |
| Cookie 存储 | SESSDATA 等同账号凭据，泄露=账号风险 | 必须走 `SecretStore`（DPAPI CurrentUser），**不得进日志/明文 settings.json** |
| 接口非官方契约 | B 站可随时改字段/加签名 | 客户端要"字段缺失即降级"，不要强解构 |
| 隐私 | `player/v2` 回显客户端 IP/城市 | 不打日志；文档已记录 |
| 版权/番剧 | PGC 内容字幕通常不存在，且抓取涉版权 | 只处理 `type=="video"`，番剧直接"无字幕" |
| 未打包进程控制权限 | SMTC 控制方法在未打包进程的实测缺失 | 先做能力探测：调一次 `TryTogglePlayPauseAsync`，`false` 就永久置灰按钮 |

---

## 8. 建议的下一步（按 ROI）

1. **先做 §6.3 的 BGM 路径**：`view` + `player/v2`（都不需要登录）→ `bgm_info.music_title` → LRCLIB。**能绕开登录这个最大障碍**，且对"歌词卡"语义更贴。
2. **手动 BV 号输入**（设置项一行）：把"定位视频"这个最不确定的环节交给用户，换取 100% 准确。
3. **字幕作为 v2**：接 `need_login_subtitle` 状态机 + SESSDATA（走 `SecretStore`），并补一条 `--selftest` 断言（未登录时必须点亮"需要登录"文案，不能静默）。
4. **播放/暂停**：单独小功能，先调一次做能力探测，`false` 就隐藏按钮，不做上/下一首。
5. 等用户回填 §4 的实测三元组后，把目标视频写成本文档的固定回归样本。

---

## 9. 复跑命令（可原样粘贴）

```bash
# 1) 标题搜索（注意：连续调用会 412，间隔 ≥30s）
curl -s "https://api.bilibili.com/x/web-interface/search/type?search_type=video&keyword=%E4%BD%A0%E6%AF%8F%E5%A4%A9%E7%94%A8%E7%9A%84%E8%B1%86%E5%8C%85" \
  | head -c 2000

# 2) bvid -> aid/cid/字幕列表（无需登录）
curl -s "https://api.bilibili.com/x/web-interface/view?bvid=BV1GJ411x7h7" | head -c 2000

# 3) 播放器信息（看 need_login_subtitle）
curl -s "https://api.bilibili.com/x/player/v2?bvid=BV1GJ411x7h7&cid=137649199" | head -c 2000

# 4) 反证：不带 WBI 签名
curl -s "https://api.bilibili.com/x/player/wbi/v2?bvid=BV1GJ411x7h7&cid=137649199" | head -c 400

# 5) 带登录态再跑 3)，然后取 subtitles[].subtitle_url 下载（需 Referer）
#    curl -H "Referer: https://www.bilibili.com/" -b "SESSDATA=<...>" "<subtitle_url>"
```

## 10. 证据 URL

- 搜索：<https://api.bilibili.com/x/web-interface/search/type?search_type=video&keyword=%E4%BD%A0%E6%AF%8F%E5%A4%A9%E7%94%A8%E7%9A%84%E8%B1%86%E5%8C%85>
- 视频信息：<https://api.bilibili.com/x/web-interface/view?bvid=BV1GJ411x7h7>
- 播放器信息（`need_login_subtitle`）：<https://api.bilibili.com/x/player/v2?bvid=BV1GJ411x7h7&cid=137649199>
- 未签名 wbi：<https://api.bilibili.com/x/player/wbi/v2?bvid=BV1GJ411x7h7&cid=137649199>
- SMTC 会话 API：<https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssession>
- 仓库内既有 SMTC 实测：`docs/research/lyrics-research-歌词获取方案.md`（未打包进程可读会话、Position 6 秒粒度、外推误差 0.1s）
- 社区参考（未核实，仅用于交叉检查字段名）：`bilibili-API-collect` 的 `docs/video/player.md`

## 11. 本文的边界

- **没有**启动 MirrorpondHUD，**没有**播放 B 站视频，所以"SMTC 实际识别到什么值"全部待用户实测（§4）。
- **没有**登录态，`subtitle_url` 的真实下载行为（Referer / Cookie / 防盗链）未核实（§3.4）。
- 番剧（PGC）与直播的接口差异仅按结构推断，无样本实测。
- 接口是 B 站非公开契约，本文所有"已核实"仅代表 **2026-11-14 当次请求**的结果。
