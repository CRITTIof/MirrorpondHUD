# 深度代码审阅：MirrorpondHUD v2.49.9（2026-11-14）

> **基线**：`main` 分支 `aa0737d`（2.49.9），工作树含 1 个已修改文档与 17 个未跟踪资产/文档（与本报告无关）。
> **范围**：`src/` 全部 195 个 `.cs`（约 90,000 行）、XAML、9 张插件卡、`tools/` 基线脚本、`docs/guides/` 速查表。
> **方式**：6 个只读切片并行取证 + 环形交叉复核 + Lead 串行门禁与裁决。**全程未修改任何源码/配置**。
> **口径**：维度优先（重复造轮子 / 前后不一致 / 历史遗留 / 无用代码 / 坏掉的代码 / 影响效率），严重度分级 P0–P3。
> **明确排除**：UiKit 中尚无生产实现的公共 API（为后续开发预留），不按"无用代码"上报；判定规则与排除清单见 §11.3。

---

## 0. 一页结论

### 0.1 总评

**门禁全绿，但不代表没坏；纪律写得很细，但"唯一入口"没有执行器。**

五项门禁（构建 0 警告 0 错误、自检 0 失败、空 catch 棘轮持平、单测 29/29、格式无差异）全部真实通过，
且报告过程中未发现任何伪造绿灯。但本次 98 条问题中，**门禁一条也没有拦住**；唯一与门禁直接相关的一条
（W2-05）恰恰相反——**自检在说谎**：它宣称"9 个内置 Kind 齐全"，实际只断言了 5 个。

三条系统性问题贯穿全仓，且都不是"不会写代码"，而是"没人守"：

1. **唯一入口没有执行器**。仓库里已经建好了 `HudFont.Resolve`（字体）、`CardFormat`（格式化）、
   `ColorCode`（颜色校验）、`CardSettingsForm`（设置表单）、`ClipboardService`（剪贴板重试）、
   `LogThrottle`（日志节流）六个"唯一入口"，但每一处都有代码绕过它——有的绕过导致**内嵌字体拿不到**
   （W1-02），有的绕过导致**插件根本引用不到服务**（W1-07，服务在宿主程序集，插件只能裸调剪贴板）。
2. **同一概念多份权威**。取值范围 3 份（`Normalize` / 滑块 / 主题校验）、状态色 4 份、毛玻璃取图路径 2 套、
   JSON 访问器 6 套、文本截断 10 份、字节格式化 2 份、时间/数值格式化散落各处（W1-08）。
   凡是"两份权威"的地方，用户可观察的后果都出现：**静默改小配置**（W4-01）、**能导出不能导入**（W2-02）、
   **同一个"成功"三种颜色**（W5-05）、**容量显示 1 MB 与 1.5 MB 打架**（W6-05）。
3. **门禁覆盖面与风险面错配**。单测只覆盖 5 个纯逻辑类，自检 12 个逻辑域，而代码里有 97 处风险点。
   更糟的是棘轮本身有盲区：`catch (T) { // 注释 }` 形式的空 catch **不会计入**
   （`tools/check-empty-catches.ps1:38`），所以基线 31 既不会升、也**结构性地降不动**。

### 0.2 数字

| 切片 | 范围 | 条目 | P0 | P1 | P2 | P3 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| W1 | 全仓横切：重复实现与死代码 | 15 | 0 | 0 | 5 | 10 |
| W2 | Contracts / Core / SelfTest / Metrics / Input / 加载器 | 18 | 0 | **3** | 6 | 9 |
| W3 | 宿主叠层 / 毛玻璃 / 截屏 / 渲染 / 文本粒子 / 等高线 | 15 | 0 | 0 | 7 | 8 |
| W4 | 设置窗 / 主题外观 / 热键 / 托盘 / 编辑器 / 动效 | 22 | 0 | 0 | 6 | 16 |
| W5 | UiKit 控件 / 媒体 / 音频 | 15 | 0 | 0 | 6 | 9 |
| W6 | 9 张插件卡与插件边界 | 13 | **1** | 0 | 9 | 3 |
| **合计** | 约 90,000 行 / 195 文件 | **98** | **1** | **3** | **39** | **55** |

按维度分布（应用交叉复核裁决后的**主维度**）：

| 维度 | 条目 | 其中 P0/P1 | 一句话体检 |
| --- | ---: | --- | --- |
| D1 重复造轮子 | 24 | 0 | 已建的六个"唯一入口"全部被绕过；重复集中在颜色/截断/JSON/设置表单/进程执行 |
| D2 前后不一致 | 30 | 2 | **最严重的一维**：区间三权威、状态色四套、玻璃参数两套换算、manifest 与版本脱钩 |
| D3 不必要历史遗留 | 9 | 0 | 玻璃双路径是最大历史包袱；其余是旧字段、旧别名、注释掉的功能引用 |
| D4 无用代码 | 13 | 0 | 机械扫描出 21 个零调用 public + 10 个零调用 internal；`[Obsolete]` 自证死代码 4 处 |
| D5 坏掉的代码 | 11 | 2 | PDH 常量写错、提示被覆盖、字体绕过、`SetBusy(true)` 永不转圈、剪贴板无重试 |
| D6 影响效率 | 11 | 0 | 每帧新建位图/画刷/`int[]`、渲染路径字符串键、采样线程每 tick 枚举磁盘 |

- **P0 = 1**：凭据可被发往任意主机（W6-01），需用户主动粘贴特制链接，**非远程可触发**。
- **P1 = 3**：损坏现场会被一次保存覆盖（W2-01）、能导出不能导入（W2-02）、自检假绿（W2-05）。
- 另有 **5 条"待复核"**因证据不足未定级，单列在附录，不计入 98 条。

### 0.3 最值得先做的 12 件事（按 ROI，不按严重度）

| # | 事项 | 编号 | 工时 | 收益 |
| --- | --- | --- | --- | --- |
| 1 | 短链解析改 `Uri.Host` 白名单、`AddCookie` 内统一校验、302 终跳再校验 | W6-01 | 30 分钟 | 堵住凭据外泄（P0） |
| 2 | `brokenBackupFailed` 同时置 `LastLoadReadOnly`（含归一化失败同源路径） | W2-01 | 20 分钟 | 不再覆盖用户唯一可抢救的损坏现场 |
| 3 | `requiredKinds` 补齐 9 个、文案与断言同源 | W2-05 | 20 分钟 | 自检不再假绿 |
| 4 | 主题 5 个 `Range` 改回 `Normalize` 区间；往返自检补边界值 | W2-02 | 1 小时 | 导出→导入闭环 |
| 5 | `PDH_NO_DATA` 改 `0x800007D5`，另加负分母常量 | W2-03 | 10 分钟 | 去掉每轮误导性 WARN 与假"GPU 不可用" |
| 6 | `write-manifests.ps1` 用 `-Force` 覆写 `contractsVersion` | W6-02 | 30 分钟 | 每次启动的 9 条误报消失，真实旧插件告警不再被淹没 |
| 7 | 设备枚举提示提到清空之后 | W4-04 | 5 分钟 | 用户首次看见"设备列表不可用" |
| 8 | 滑块区间统一取 `Normalize` | W4-01 | 2 小时 | 不再静默改小用户配置 |
| 9 | 8 个滑块 + 8 处硬编码字号/色 + 死令牌收口（AGENTS §10） | W4-21、W4-09、W4-22 | 半天 | UI 令牌体系名副其实 |
| 10 | `ThemeResolver.Resolve` 按 `StyleSettings` 引用缓存 | W5-12 | 2 小时 | 去掉两处 `OnRender` 每帧解析 |
| 11 | 兼容取样路径复用 `BitmapSource`/`ImageBrush`（与桌面路径对齐） | W3-05 | 半天 | 每帧少一次位图分配与冻结 |
| 12 | `ClipboardService` 下沉到 UiKit，插件改用带重试的版本 | W1-07 | 半天 | 账号卡剪贴板不再随机失败 |

> 以上 1–7 项合计约 **2.5 小时**，可清掉全部 P0 与大部分 P1。第 8 项起是"同一根因批量收口"，
> 按 §9 路线图分批。

---

## 1. 范围、方法、证据口径

### 1.1 切片与分工

6 个切片按**程序集边界**切，互不重叠；每片只读取证 ≤40 分钟后由**另一个切片**独立复核其 P0/P1
（作者 ≠ 复核者），复核 ≤20 分钟、结论三选一（确认 / 降级 / 驳回）。Lead 不参与取证，只做门禁、
去重、裁决与汇总。

| 卡 | 范围 | 规模 | 条目 |
| --- | --- | ---: | ---: |
| W1 | 全仓横切：重复实现与死代码 | 195 文件 | 见 §2 |
| W2 | `Contracts` / `Core` / `SelfTest` / `Metrics` / `Input` / 卡片加载器 | 39 文件 / 1.7 万行 | 18 + 3 待复核 |
| W3 | 宿主叠层、毛玻璃、截屏、渲染调度、文本粒子、等高线 | 21 文件 / 1.5 万行 | 15 + 2 待复核 |
| W4 | 设置窗（7 个 partial）、主题外观、热键、托盘、编辑器、动效 | 19 文件 / 0.9 万行 | 22 |
| W5 | UiKit 控件库、媒体、音频 | 52 文件 / 2.1 万行 | 15 |
| W6 | 9 张插件卡与插件加载边界 | 39 文件 / 1.5 万行 | 13 |

### 1.2 六维度判定口径

| 编号 | 维度 | 判定门槛 |
| --- | --- | --- |
| D1 | 重复造轮子 | 同一语义能力存在 **≥2 处独立实现**，须给出两处以上 `文件:行` 对照，并说明差异与后果 |
| D2 | 前后不一致 | 同一概念的命名 / 默认值 / 范围 / 单位 / 校验 / 失败处理不一致；文档承诺与实现不一致 |
| D3 | 不必要历史遗留 | 已废弃功能的残留字段、分支、兼容垫片、旧枚举值、迁移代码、旧调用签名参数 |
| D4 | 无用代码 | 不可达分支、恒真条件、未使用成员、无人调用的公共 API（**非 UiKit**）、死 XAML 资源 |
| D5 | 坏掉的代码 | 逻辑错误、边界错误、错误 P/Invoke 常量或签名、单位换算错误、静默失败 |
| D6 | 影响效率 | 每帧 / 每 tick 的分配、UI 线程同步等待、重复计算、过度重建、热路径日志 |

**定级**：P0 = 启动必崩 / 必丢数据 / 安全；P1 = 用户可感功能错误、数据风险、验证链说谎；
P2 = 健壮性、可维护性、明显退化；P3 = 风格、注释、文档。
每条必须有 `文件:行` + 触发条件 + 可观察后果；没有行号的"感觉"不进报告。

### 1.3 门禁基线（Lead 串行实测，非引用）

| 门禁 | 命令 | 退出码 | 结果 |
| --- | --- | ---: | --- |
| 构建 | `dotnet build -c Release` | 0 | **0 警告 0 错误**，19.7s，生成 9 份 manifest |
| 隔离自检 | `MirrorpondHUD.exe --selftest --isolated` | 0 | 0 失败领域；9 插件模块 / 12 逻辑域全 OK |
| 空 catch 棘轮 | `tools/check-empty-catches.ps1` | 0 | 31 处 = 基线 31（**未下降**） |
| 纯逻辑单测 | `tests/TestRunner` | 0 | 29 passed / 0 failed |
| 格式 | `dotnet format --verify-no-changes` | 0 | 无差异 |

**门禁没有说谎，但覆盖面窄**：单测只覆盖 5 个测试类；自检 12 个逻辑域 + 9 插件冒烟。
本次报告的 98 条问题里，门禁能抓到的只有 2 条半（§3 的 W2-05 自检文案、
§11 的棘轮盲区、以及 W2-01 的数据风险）。这不是门禁失职，而是**门禁设计的覆盖面与代码实际风险面不匹配**。

> 环境修正：本机无 `pwsh`，空 catch 棘轮须用 `powershell -NoProfile -ExecutionPolicy Bypass -File` 运行；
> `AGENTS.md` §2 未写明解释器。

### 1.4 覆盖口径与局限

- 各卡覆盖：W2 39 文件全文；W3 21 文件（4 个大文件按片段）；W4 19 文件全文 + 5 个交叉文件；
  W5 52 文件（3 个按片段）；W6 39 文件（Account/DropStation/Lyrics 定向抽读约 21%）。
- **未做**：真机交互测试、多显示器混合 DPI 实测、真实 ffmpeg/waveOut/WASAPI 复现、截图验证。
  仅 3 条（W4-03 / W4-08 / W4-22）的**视觉后果**由代码路径推导，报告中已标注。
- 本报告**不宣称**"全仓无问题"，只宣称上述覆盖范围内的问题清单。

---

## 2. 严重项详述（P0 ×1、P1 ×3）

> 四条均已由**非作者**独立复核对代码，Lead 另做一次独立核对后才进入本节。复核记录见 §10.1。

### 2.1 W6-01 · P0 · 歌词卡的 B 站登录凭据可被发往任意主机

- **维度**：D5（凭据处理）+ 安全定级
- **位置**：`src/Plugins/Lyrics/BilibiliClient.cs:161`、`:165`、`:167`、`:216`、`:748-752`；调用方 `src/Plugins/Lyrics/LyricsCard.cs:867`
- **触发**：用户在歌词卡设置里把一条**含 `b23.tv` 子串**的链接粘贴进「BV 号 / 链接」输入框。
  两种现实形态：
  1. **子域伪装** `https://b23.tv.evil.tld/xxx` —— 这是 `evil.tld` 的子域，肉眼几乎无法分辨，攻击者首选；
  2. **路径夹带** `https://evil.tld/b23.tv`、`https://evil.tld/?u=b23.tv`。
- **后果**：`ResolveBvidAsync` 把整段输入当 URL 发出，`AddCookie` 无条件附上 `Cookie: SESSDATA=<用户 B 站登录态>`。
  凭据以明文（HTTPS 到攻击者主机）送达对方，同进程无沙箱。**这是一条完整的凭据外泄链**。
- **三个调用点的可达性（复核逐个定过，不要笼统并列）**：
  | 调用点 | 可利用性 | 理由 |
  | --- | --- | --- |
  | `:167` 短链解析 | **可利用（主路径）** | URL 完全由用户输入决定 |
  | `:216` 字幕下载 | 二阶、**实际不可利用** | `subtitle_url` 来自 TLS 保护的 B 站响应，需响应被篡改或 TLS 被破 |
  | `:719` `GetJsonAsync` | **不可利用** | URL 全是 `api.bilibili.com` 硬编码 + `EscapeDataString`，换不掉主机 |
- **两个加重情节**：
  1. `CreateHttp`（`:113-119`）是裸 `HttpClient`，**默认跟随 302**。所以只做"首跳 host 校验"不够——
     攻击者可用一个合法 b23.tv 短链 302 到自己的主机。**终跳校验是必需项，不是加固**。
  2. 该功能刻意用 DPAPI 保护 SESSDATA（`LyricsCard.cs:99-100` 主动丢弃明文、`:824-829` 解密失败按未登录处理），
     而 `:165-167` 把"凭据只在内存短暂存在"的既定安全目标直接绕开。**这不是疏忽，是与设计目标相反**。
  3. 攻击者会**故意不放真 BV**——放了会被 `ParseBvid`（`:127-141`）提前拦截、根本不发请求。
- **为什么"第二道防线"不存在**：`LyricsCard.cs:867` 用的是**同一个 `IndexOf` 判断的复制**，不是 host 校验。
  全仓库没有 `IsBilibiliHost` 一类函数（`grep 'bilibili\.com|hdslb'` 只命中固定字面量与 Referer）。
- **证据**：

  ```csharp
  // BilibiliClient.cs:161-167
  if (input.IndexOf("b23.tv", StringComparison.OrdinalIgnoreCase) < 0) return null;  // 只看整串子串
  string url = input.StartsWith("http", ...) ? input.Trim() : "https://" + input.Trim();  // 整段当 URL
  using var request = new HttpRequestMessage(HttpMethod.Get, url);
  AddCookie(request, sessData);   // 无条件附加
  // :748-752
  static void AddCookie(HttpRequestMessage request, string sessData)
  {
      if (!string.IsNullOrEmpty(sessData))
          request.Headers.TryAddWithoutValidation("Cookie", "SESSDATA=" + sessData);   // 无 host 白名单
  }
  ```
- **修法**（三步都要做，缺一不可）：
  1. 抽 `IsBilibiliHost(Uri)`：`Host == "b23.tv"` 或 `EndsWith(".bilibili.com")` / `EndsWith(".hdslb.com")`（`OrdinalIgnoreCase`），
     在 `AddCookie` **内部**统一校验，而不是在各调用点复制；
  2. `ResolveBvidAsync` 发请求前校验首跳 host；
  3. 跟随跳转后对 `response.RequestMessage.RequestUri.Host` **再校验一次**——否则 302 到攻击者一样泄。
- **旁证（已排除）**：另两处凭据附加点经复核**不可利用**——`ChatCard.cs:660` 的 Bearer 目标端点是用户自填
  且受 `IsSafeEndpoint` 约束（必须 https、仅回环允许 http）；`MiHoYoProvider.cs:285` / `KuroProvider.cs:56`
  的 host 是 `const` 字面量，响应体无法改写目标。详见 W6-13。

### 2.2 W2-01 · P1 · 损坏现场会被下一次保存覆盖，与日志承诺相反

- **维度**：D5
- **位置**：`src/Core/ConfigStore.cs:130`、`:225`、`:375`；`src/Ui/SettingsWindow.Save.cs:82`
- **触发**：`settings.json` 内容损坏，且 `TryBackupBroken()` 失败（磁盘满 / 只读盘 / 杀软锁文件）；
  用户关掉启动警告后，在设置窗点一次「确定」，或任意卡片调 `ICardHost.SaveSettings()`。
- **后果**：`ConfigStore.cs:133` 的日志明确承诺"后续不会把默认设置覆盖到原文件上"，但该分支**只跳过了一次自动落盘**：
  - `LastLoadReadOnly` 全仓仅两处赋值：`:116`（读取 IO 失败）、`:182`（更高 SchemaVersion）；
  - `brokenBackupFailed` 只出现在 `:225` 的自动落盘门槛，**从未写入只读标志**；
  - 保存闸门（`SaveCore:375`、`SettingsWindow.Save.cs:82`）只认 `LastLoadReadOnly`。
  于是下一次保存把内存里的**默认设置**写回原文件，损坏现场（用户唯一还能手工抢救的数据）被永久覆盖。
  直接违反 AGENTS §6.1「备份失败必须中止保存」。
- **同源第二出口**（复核者补充）：归一化失败 + 备份失败路径（`:196-219`）同样只拦自动落盘、不拦用户保存。
- **修法**：`brokenBackupFailed` 成立时同时置 `LastLoadReadOnly = true`（或在 `SaveCore` 增加第二拒绝条件），
  让设置窗按既有只读路径禁用保存；两条失败路径一并处理。

### 2.3 W2-02 · P1 · 主题取值范围与归一化钳制不一致，导出自己的主题再导入被拒

- **维度**：D2
- **位置**：`src/Core/ThemeFile.cs:745`、`:747`、`:751`、`:753`、`:755`；`src/Contracts/Core/Settings.cs:145-150`；`src/SelfTest.cs:494-499`
- **触发**：**不需要改配置文件**。设置窗滑杆本身就是 `Normalize` 区间（`SettingsWindow.xaml:1017` 3–48），
  用户把等高线层数拖到 40，导出主题，再导入。
- **后果**：五个字段的校验区间全部比钳制区间窄，`Export` 写出的是钳制后的原值，于是自家产出的 `.mptheme`
  被自家解析器拒绝（"contourLevels 必须在 4 ~ 30 之间"）。

  | 字段 | `Settings.Normalize` 钳制 | `ThemeFile.Range` 校验 | 导出 |
  | --- | --- | --- | --- |
  | decorationDensity | 0–2 | 0–1 | 原值 |
  | contourLevels | 3–48 | 4–30 | 原值 |
  | contourRelief | 0.2–4.0 | 0.5–1.8 | 原值 |
  | contourSmooth | 0–6 | 0–3 | 原值 |
  | contourMinLoopArea | 0–5000 | 0–400 | 原值 |

- **为什么门禁没抓到**：`SelfTest.CheckThemeRoundTrip`（`:919-997`）恰好只取交集内的值
  （14 / 0.35 / 1.2 / 3），所以往返断言永远是绿的。
- **修法**：以 `Settings.Normalize` 为唯一权威，把五个 `Range` 改成同一组数值；往返自检补一组**边界值**
  （各字段取 `Normalize` 上限）。这条与 W4-01 同根，见 §4.1。

### 2.4 W2-05 · P1 · 自检宣称"9 个内置 Kind 齐全"，实际只断言 5 个

- **维度**：D2（验证链说谎）
- **位置**：`src/SelfTest.cs:1957`、`:1971`、`:2286`
- **触发**：account / data / lyrics / audiovisualizer 任一插件加载失败、Kind 被改名或元数据损坏，然后跑 `--selftest`。
- **后果**：`requiredKinds` 只有 5 个（infotext / command / media / chat / dropstation），门槛是
  `modules.Count >= 5`；报告行却写「OK（9 个内置 Kind 齐全；卡片版本独立；契约在 Contracts；未知 Kind 占位）」。
  4 张内置卡整个挂掉，自检仍**退出码 0** 并打印"齐全"。这是**主自检门禁的假绿**，属本报告口径里的
  "验证链说谎" → 定 P1。
- **证据**：
  ```csharp
  // SelfTest.cs:1956-1971
  // 注册表：内置卡片插件必须全部注册；Kind 唯一且元数据完整。
  string[] requiredKinds = { "infotext", "command", "media", "chat", "dropstation" };   // 只有 5 个
  bool registryOk = modules.Count >= requiredKinds.Length && missing.Count == 0 && metadataOk;
  // SelfTest.cs:2286
  Fix(sb, "卡片注册", results.CardOk ? "OK（9 个内置 Kind 齐全；…）" : "FAIL");
  ```
- **修法**：`requiredKinds` 补齐 9 个真实 Kind；或把文案改成"断言 N 个 Kind"。**两者取一**，
  不能让文案覆盖未断言的领域。修法极小（20 分钟），收益是让自检重新可信。

---

## 3. D1 重复造轮子（24 条）

这是本次**条目最多的一维**，但问题不是"写了两遍代码"这么简单：仓库已经建好了六个"唯一入口"，
**每一个都有代码绕过它**。绕过的原因分两类——不知道有这个入口，或**结构上够不到**（程序集边界）。

### 3.1 唯一入口失效的三种形态

**(1) 够得到但没用：字体入口 `HudFont.Resolve`（W1-02 · P2）**

```
src/Ui/OverlaySurface.cs:790   _canvas.FontFamily = new FontFamily(style.FontFamily);   // 裸族名
src/UiKit/HudFont.cs:31-45     Resolve() → pack://application:,,,/./assets/fonts/#Noto Sans SC
```
`HudFont` 的类注释自己写明"不能像系统字体那样直接 `new FontFamily("Noto Sans SC")` 解析，必须带 pack URI
才会加载嵌入副本"，而主渲染层恰恰这么写了；`TextCanvas.FontFamily` 的 setter 只做 `ReferenceEquals`
比较、不再解析（`TextCanvas.cs:229-233`），裸族名一路穿到 `:827` 的排版。插件侧（`AccountCard.cs:1521`、
`LyricsCard.cs:527`）反而走了 `Resolve`。**后果**：默认配置下卡片正文拿不到内嵌思源黑体，同屏两套字体来源。

**(2) 结构上够不到：剪贴板服务 `ClipboardService`（W1-07 · P2，修法经复核修正）**

`ClipboardService` 在 `MirrorpondHUD.Ui`（宿主程序集），而 `CardPluginLoader.cs:465-476` 明确拒绝任何
引用了宿主程序集的插件，所以插件**不能**直接用它；`AccountCard.cs:391-403` 因此裸调 `Clipboard`，
丢掉了 `ClipboardService.cs:98-113` 那套「3 次 × 30ms COMException 重试」——剪贴板被瞬时占用时账号卡直接报失败，
宿主侧同样操作却会成功。

> **复核修正（重要）**：宿主其实已经把 `ClipboardService` 接进了 `ICardShellService`
> （`CardShellService.cs:17,19` 的 `TryGetClipboardFiles` / `TrySetClipboardText`），插件有官方通道。
> **真正缺的是契约里没有"读剪贴板文本"这一个方法**。所以正确修法是给 `ICardShellService` 补
> `TryGetClipboardText`（顺带评估 `contractsVersion`），**而不是**把服务整体搬到 UiKit——后者会让宿主实现重复一份。

**(3) 已有控件但手写：设置表单 `CardSettingsForm`（W6-06 · P2）**

UiKit 已提供 `CardFormControls.cs:787/834` 的 `CardFormRow` / `CardSettingsForm`，但只有 AudioVisualizer
与 Data 两张卡在用（各一行 `new CardSettingsForm()` + `AddSelect/AddToggle/AddSlider/AddNumber`）；
Command / DropStation / Lyrics **各自手摆 StackPanel**，连标签列宽都没统一（88 / 90 / 78），
Hint 透明度三个值（0.6 / 0.65 / 0.72）。这条同时违反 AGENTS §4.1「先查控件速查表」。

### 3.2 重复簇一览

| 簇 | 条目 | 级别 | 两处以上对照 | 关键后果 |
| --- | --- | --- | --- | --- |
| 颜色 alpha / 画刷 | W1-01 | P2 | `CliUi.cs:26`、`ThemeTokens.cs:77`、`CardButton.cs:361` 三份 `WithAlpha` 逐字相同；`CardPalette.Brush` 用 `uint` 键 vs `OverlaySurface.GetBrush:1390` 每帧拼字符串键（`hex` 与 `opacity` 以竖线连接） | 两套缓存互不命中 + 渲染路径每帧字符串分配 |
| 颜色工具全家桶 | W5-02 | P2 | 3×`WithAlpha` / 3×`Blend` / 2×`Hex` / 3×画刷工厂（`CardButton:345`、`CardDropOverlay:86`、`CardOverlayControls:282`） | 同一个调色行为在不同控件里差一档 |
| 颜色合法性校验 | W1-03 | P3 | `ColorCode.cs:15` vs `SettingsTheme.cs:100` 手写 `IsHexColor`；`ColorConverter` 又做放宽校验 | `Red` / `#F00` 能过一处过不了另一处 |
| 四角 L 括号 | W5-01 | P2 | `CornerBrackets.cs:41/93`（26/18/1.6）vs `CliUi.cs:255-281` 手绘 8 条 `DrawLine`（22/16/1.4 + alpha150） | 改一处漏一处 |
| 弧线绘制 | W5-03 | **P3** | `CardDataControls.cs:469` vs `:683` 两份 `Ratio` 逐字相同；`:476` vs `:809` 两份 `DrawArc` | 仅可维护性（`CardGauge` 生产零调用，见 §3.3） |
| 45° 切角几何 | W1-04 | P3 | `CardFrame.cs:22` vs `CutCornerBorder.cs:123` | 外框自适应、徽标固定，不联动 |
| `FormattedText` 工厂 | W1-05 | P2 | `CardChartControls.cs:37` vs `CardDataControls.cs:1403` | DPI 来源、回退字体、异常处理三处不一致 |
| 格式化入口被绕过 | W1-08 | P3 | `CardFormat.cs:16` 唯一入口 vs `DataGaugeView:303`、`CardEditor:331`、`MediaCardSettingsView:189` 手写 `ToString` | 同一数值三种呈现 |
| 日志节流 | W1-09 | P3 | `LogThrottle.cs:30` 状态机 vs `GlassFeed.cs:1097` 手写时间戳 | 失败/恢复不成对，日志刷屏 |
| 目录可写探测 | W2-10 | P2 | `Log.cs:158-169` vs `ConfigStore.cs:80-90` | 判定口径可能不同（一个建临时文件、一个查权限） |
| 日志等级映射 | W2-11 | P3 | `Log.cs:67-71` vs `:73-77` | 两份映射表需同步维护 |
| 粒子聚字 | W3-04 | P2 | 宿主 `ParticleTextLayer.cs:26-47/1074-1113` vs UiKit `ParticleTextSampler:18-30` + `ParticleField:146-161` + `CardParticleText:29-37` | 上限已漂移（候选 12000 vs 40000、粒子 200–3000 vs 60–1600）；UiKit 注释自称"宿主以后复用这个类" |
| ComboBox 模板 | W4-06 | P2 | `SettingsWindow.xaml:88-207` 整份复制 vs `Theme.xaml:401-501`，XAML 注释自述"有两套下拉" | 圆角 6/4、内边距、PopupAnimation Fade/None 已发散 |
| 热键摘除 | W4-12 | P3 | `HotkeyManager.cs:235-263` vs `:266-297` 几乎逐行相同 | 改一处漏一处 |
| JSON 访问器 | W6-03 | P2 | **6 套**：`SklandClient:44-132`、`MiHoYoProvider:330-365`、`KuroProvider:337-358`、`BilibiliClient:773-801`、`SklandLogin:202-221`、`LyricsCard:1219-1222` | 同名 `Int` 三种失败语义（0 / 可配 fallback / -1）；`FirstNonEmpty` 三份逐字等价 |
| 文本截断 | W6-04 | P2 | **10 份**：留头 160（MiHoYo:393、Kuro:384、Skland:527、SklandLogin:225）、`ClipText` 160（Chat:747）、留尾 28（CommandCard:126 与 MediaCard:166 逐字相同）、200（CommandCard:381、CommandRunner:399）、`TruncateLine`（CommandRunner:503） | 同一句超长文本在通知/日志/卡片里截断位置不同 |
| 字节格式化 | W6-05 | P2 | `CommandRunner.cs:467-472`（整数除法 + "字节"）vs `StationFileActions.cs:245-257`（一位小数 + InvariantCulture） | **同一文件显示 1.5 MB，命令行提示显示 1 MB** |
| 设置表单 | W6-06 | P2 | 见 §3.1(3) | 三种标签宽、三种 Hint 透明度 |
| GBK 解码 | W6-07 | P2 | `LrcFile.cs:49-65` P/Invoke `MultiByteToWideChar`（注释称"不引 CodePages"）vs `CommandRunner.cs:36-44` 已注册 `CodePagesEncodingProvider` 并实际 `GetEncoding` | 前者前提被后者推翻；失败语义一个抛异常、一个静默回退 |
| 进程执行栈 | W1-06 | P2 | `AsyncProcess.cs:68` vs `CommandRunner.cs:186/325/38` | 有界捕获/**保头 vs 保尾**语义相反（复核补充，见下） |
| 通用任务队列位置 | W6-09 | P2 | `CardJobQueue.cs:10` 声明 `namespace MirrorpondHUD.Core` 但物理上在 DropStation 插件内，注释自认"第三方插件无法引用它" | 通用能力被锁死在单卡插件里 |

> **W1-06 复核补充**：`AsyncProcess` 的 `ByteCollector` 保留**前** N 字节（`:97`），`CommandRunner`
> 用环形缓冲保留**后** N 字节（`:257-304`）并会跳过截断点的 UTF-8 续字节。所以"让 CommandRunner 变薄包装"
> **不是纯搬家**：必须先把"保头/保尾"参数化，否则命令卡会从"看最后几行输出"变成"看最前面几行"。

### 3.3 被复核降级/修正的条目（保留痕迹，不删除）

| 条目 | 原判 | 复核结论 | 处置 |
| --- | --- | --- | --- |
| W5-03 弧线两套 | P2/D1（"同卡里环是直角、仪表是圆头"） | **降 P3**：`CardGauge` 全仓唯一消费者是 `CardDataSelfTest.cs:71`，宿主与 9 插件零调用，用户可见后果不可达，且与 W5 自己的预留排除清单矛盾 | 采纳。改为"预留控件尚未接形态令牌，接线时才暴露"。**真正的对外影响是另一条**：见 §5 的 W5-15 |
| W2-09 键帽区间 | P2/D1（"三处独立实现"） | **降 P3 且 D1→D4**：另两处是引用同一对 `Keycaps.First/Last` 常量的谓词，不存在两套独立数字 | 采纳，并入 D4 章 |
| W1-07 剪贴板 | P2（"插件只好裸调"） | **维持 P2，论据修正**：插件有 `ICardShellService` 官方通道，缺的是契约方法 | 采纳，见 §3.1(2) |

---

## 4. D2 前后不一致（30 条，最严重的一维）

### 4.1 主线：取值范围有三份权威

同一组数值范围在仓库里存在**三个互不相同的权威**，且每一个都是"看起来最权威"的位置：

| 权威 | 字号 | 圆角 | 等高线层数 | 性质 |
| --- | --- | --- | --- | --- |
| `Settings.Normalize`（`Contracts/Core/Settings.cs:49/84/146`） | 6–96 | 0–60 | 3–48 | 落盘前最后一道，**应然唯一权威** |
| 设置窗滑块（`SettingsWindow.xaml:665/869/1017`） | **8–48** | **0–30** | 3–48 | 比权威窄 → WPF `Slider` 夹值后 `Load → Save` **静默改小用户配置** |
| 主题校验（`ThemeFile.cs:747/751/753/755`） | — | — | **4–30** | 比权威窄 → **导出自家主题再导入被拒** |

三个出口的后果互不相同，必须分开修：

1. **滑块夹值 → 静默丢配置**（W4-01 · P2）：字号滑块上限 48，而 `Normalize` 允许 96。用户/主题文件里
   字号 60 的配置，只要在设置窗里打开过一次再保存，就被写到 48——**没有任何提示**。
2. **导出 → 导入被拒**（W2-02 · P1）：见 §2.3。
3. **自检往返永远绿**（W2-02 的验证链问题）：往返断言只取交集值，所以两个方向的偏差都测不到。

> 这条是本次最值得"一次修完"的结构性问题：**把 `Normalize` 作为唯一权威，滑块与主题校验都从它派生**
> （或至少在 `Normalize` 旁边定义 `Min/Max` 常量供三处引用），并为每个字段补一组边界值断言。

### 4.2 状态色四套映射（W5-05 · P2）

同一个"成功/警告"语义，在四个控件里取到四种颜色：

| 控件 | Success | Warning | 位置 |
| --- | --- | --- | --- |
| `CardStatus` | 主题 `Success`（绿） | 主题 `Warning` | `CardStatus.cs:219-226` |
| `CardDataStyle.ToneColor` | **`Accent`（蓝）** | 前景色 | `CardDataControls.cs:1386-1400` |
| `CardToast.ToneColor` | **硬编码 `#3FB950`** | **硬编码 `#D29922`** | `CardOverlayControls.cs:1248-1261` |
| `CardTimelineItem` | **`Accent`** | 0.85 前景 | `CardTreeTimeline.cs:581-597` |

主题里的 `success` / `warning` 令牌**只有状态行一家生效**。后果：同一张卡上，状态行显示绿色"成功"、
数据徽标显示蓝色"成功"、Toast 显示第三种绿——用户看到三种"成功"。

### 4.3 其余不一致（按主题分组）

| 主题 | 条目 | 级别 | 表现 |
| --- | --- | --- | --- |
| 玻璃参数 | W3-02 | P2 | 同一 `BlurRadius` 两套换算，`0` 的语义相反：桌面 `max(1, blur/2)`（0 也糊），兼容 `divisor=clamp(round(blur/12)+2,2,4)`、`radius=blur/divisor`（0 不糊） |
| 玻璃文档 | W3-09 | P3 | "兼容实现到底抓不抓屏"在 `Settings.cs:405-410`、`:715-722`、`GlassCapture.cs:12-21` 三处说法互相矛盾 |
| 投影留白 | W3-03 | P2 | 三套口径：`OverlaySurface.cs:892` 14/10、采样与底板写死 14、`CardHeight/CardWidth` 仍 20 → ambient 下每卡少算 8 DIP（设 12 看到 20） |
| 截图 DPI | W3-13 | P3 | `Screenshots.cs:1070-1085` 漏 `MonitorDevice`，与运行时定位口径不一致 |
| 文字描边 | W3-08 | P3 | 同一个"描边"设置在文字卡与富内容卡上是两种视觉（`Pen` vs `DropShadow×2.2`） |
| 对齐枚举 | W4-02 | P2 | 下拉缺 `Justify`，而 `ThemeFile.cs:670/849` 判它合法、`OverlaySurface.cs:1382` 真支持 → 主题值显示成"左对齐"并在保存时被改写 |
| 外观包圆角 | W4-03 | P2 | `WindowRadius=4`（`SettingsAppearanceCatalog.cs:65/110`）被 `SettingsWindow.xaml.cs:247/257` 硬编码 22/21 覆盖，arknights/wuling 硬边永不生效 |
| 字体兜底 | W4-05 | **P3** | `SettingsWindow.Appearance.cs:428-432` 兜底仍选 `Microsoft YaHei UI`，与 `Settings.cs:56-58` 的迁移方向相反。**复核降级**：保存前 `ConfigStore.SaveCore` 会跑 `Normalize` 把雅黑迁成 Noto，磁盘不留旧默认；真实后果是①兜底方向与迁移方向相反 ②缺字时被静默替换成 Noto、界面仍显示 YaHei ③`Normalize` 与设置窗各自维护「默认字体」认知 |
| 主题令牌缺字段 | W2-04 | P2 | `ThemeColors` 无 `Progress`，导出/导入一轮丢进度条颜色；其余 10 个颜色令牌都在 schema 里 |
| nvidia-smi 失败处理 | W2-08 | P2 | 5 个失败分支 4 个走 `_probeThrottle`，唯"超时"直接 `Log.Warn`（`NvidiaSmi.cs:95-99`） |
| manifest 版本 | W6-02 | P2 | 9 份 manifest 的 `contractsVersion` 三个值（2.45.1×5 / 2.46.8×3 / 2.49.5×1）全部低于宿主 2.49.9（实测日志已刷 433 条误报） |
| 文本截断规则 | W2-12 | P3 | 一个按 text element、一个按 char（`Settings.cs:109-110` vs `EndfieldStyleSettings.cs:44-45`） |
| 自检文案 | W2-05 | **P1** | 见 §2.4 |
| 注释文档 | W2-17 | P3 | `NormalizeCornerStyle` 上挂两个 `<summary>`，`NormalizeCardAlign` 的文档被吃掉 |
| 硬编码色 | W4-10、W4-19、W4-21 | P3 | 导航选中色 `#1D1D1D`、预览底色 `#0B1020` 七处、28 处字号字面量（违反 AGENTS §10） |
| 热键提示与实现不符 | W4-11 | P3 | 页面写「被占用时自动退到 Ctrl+Alt+原键」，实际只在**无修饰键**时才尝试回退（`HotkeyRouter.cs:259-271`） |
| 卡片顶角写死 | W4-22 | P3 | `CardEditor.cs:272-274` 把 `HeaderCorner` 写死 8，未走 `SettingsCardRadius` 令牌 |
| 减少动效 | W4-20 | P3 | "减少动效"不约束启动打字动画（`OverlayIntro` 完全不看 `CardMotion.Enabled`） |
| 颜色输入校验 | W5-06 | P2 | 表单取色器要求 `#`，系统取色器可省 `#`（`CardFormControls:655` vs `HudColorPicker:797`） |
| 兜底前景色 | W5-07 | P3 | `#E6EDF3` 复制 30 处（全仓 54 处），且与 `ThemeResolver` 默认前景（纯白）不是同一个值 |
| 控件速查表漂移 | W5-08 | P3 | `CardStatusKind.Info` 未列；`HudDialogIcon` 仍标「🟢 保留」 |
| **插件指南误导** | **W5-15**（新增） | P3 | `dll-card-plugin-guide.md:400` 把 `Cap`/`Shape` 并入 `CardGauge`/`CardProgressRing` 共用行，但 `CardGauge` 无这两个属性（`:405-411`）→ 插件作者照表写会**编译失败**；同文件 `:825-829` 精确清单却是对的 |
| 占位符/常量名 | W6-08 | P3 | 常量名写 GB18030、实际用 936（GBK），且错误文案与行为矛盾（`LrcFile.cs:17/51/53/56/58`） |
| 凭据点结论 | W6-13 | P3 | 三处凭据附加点的可利用性判定（两处不可利用） |

---

## 5. D3 不必要历史遗留（9 条）

### 5.1 最大包袱：毛玻璃的两套并行取样管线（W3-01 · P2）

这是本次**结构成本最高**的一条，但它不是"写重复了"，而是**两套架构同时活着**：

| | 兼容取样 | 桌面取样 |
| --- | --- | --- |
| 入口 | `GlassRuntime.cs:229-249/296-391` | `GlassFeed.cs:79-81/319-329/439-603` |
| 取图 | 枚举窗口 + `PrintWindow` + 壁纸拼接 | DXGI/GDI 读屏 + 切块 |
| 成本模型 | **每卡**一个 `DispatcherTimer`（`OverlayWindow.xaml.cs:125` 每卡 new）+ **每卡**一个 `Task.Run` + **每卡**一张 `BitmapSource` | `static _pump`（`GlassFeed.cs:81`）**单泵** + `EnsureSharedSurface` **共享位图** |
| 退避/降级 | `GlassRuntime` 自己一套 | `GlassFeed` 自己一套 |

> **复核修正**：原报告说"两条管线只共用 `BoxBlur`"不准确。兼容路径同样调用 `GlassCapture.FindLayers`
> （候选窗口列表跨卡 TTL 共享）与 `GlassCapture.Grab`，共享面是**整个 `GlassCapture` 工具层**；
> 真正重复的是**调度器 / 缓冲 / 输出管线**。核心论断因此更强：N 张卡 = N 个定时器 + N 个任务 + N 张位图，
> 而桌面路径是单泵共享。

**判定**：这条不宜按"删掉一套"修，因为兼容路径是系统不支持桌面捕获时的降级通道（有存在价值）。
真正该做的是**把"每卡一泵"改成"全局一泵 + 每卡订阅"**，让两条路径共用同一个调度骨架。
这是本报告里唯一建议单独立项的结构性重构。

### 5.2 其余遗留（8 条）

| 条目 | 级别 | 位置 | 遗留内容 |
| --- | --- | --- | --- |
| W2-13 | P3 | `Settings.cs:703-704`、`GlassRuntime.cs:114/209`、`OverlaySurface.cs:843` | 字段名 `Style.Acrylic` 实际是**三种玻璃实现的总开关**，名字停留在旧语义 |
| W2-14 | P3 | `Settings.cs:835-838`、`:157-158`、`ThemeFile.cs:517` | `Style.LoopMotion` 已退化为派生字段，仍在 `settings.json` 落盘 |
| W2-16 | P3 | `ColorCode.cs:9-11` | 注释仍在引用已删除的 `ButtonsCard` |
| W4-13 | P3 | `SettingsWindow.xaml:1599-1600`、`Hotkeys.cs:28/137-160` | XAML 把 `CardHotkeyPanel` 放进"全局"热键组，靠运行时 `MoveCardHotkeyPanelOutOfGlobalGroup` 搬出来 |
| W4-14 | P3 | `Settings.cs:410-451`、`SettingsLoader.cs:95-121` | 运行期保留 6+ 个 `GlassMode`/`GlassSource` 旧别名，而 v6→v7 迁移早已在 `SettingsLoader` 完成 |
| W4-15 | P3 | `SettingsWindow.Endfield.cs:73-76` | "页脚模板"注释被留在无关的一行方法上 |
| W5-09 | **P2** | `HudDialog.cs:91/393/417/498/902`；调用方 6 处 + 插件 1 处 | `icon`/`showIcon` 已是死参数，`IconOf` 与图标分支不可达，但**插件侧 `StationFileActions.cs:155` 仍在传 `HudDialogIcon.Warning`** → 删前须评估 `apiVersion` 或先 `[Obsolete]` |
| W6-10 | **P2** | `DataCard.cs:22-27/90-99/301-309/331-345` | 数据仪表卡为"旧版本能读"反向写回旧扁平 `Mode`，属明确的兼容垫片，违反 AGENTS「开发阶段不做兼容垫片」 |

---

## 6. D4 无用代码（13 条）

> **排除口径（重要）**：UiKit 中尚无生产实现的公共 API 是后续开发预留，**不按无用代码上报**。
> 判定规则与排除清单见 §10.5。本节的 13 条全部满足"非 UiKit 公共 API"或"UiKit 内部 private 未使用"。

### 6.1 机械扫描结果

| 类别 | 数量 | 说明 |
| --- | ---: | --- |
| 零调用 `public` 成员（非 UiKit） | 21 | 见 W1-14，逐个确认无调用点 |
| 零调用 `internal` 成员 | 10 | 见 W1-15（`CliUi` 三个绑定属性、`ParticleField` 两个取值器、WASAPI 五个常量） |
| 死 XAML 资源键 / 事件处理器 | 1 + 0 | `ChipButton`（`Theme.xaml:271`） |
| `[Obsolete]` 自证死代码 | 4 | `Keycaps.IsKeycap` + `LucideIcons` 三成员 |

**`[Obsolete]` 自证死代码**是本次最讽刺的一类：

- `Keycaps.IsKeycap`（`Keycaps.cs:21-22`）标注 `[Obsolete("C-19：死代码…后续版本移除")]` 且全仓零调用，
  而两个调用点各自内联了同一区间判定（`TextCanvas.cs:130`、`ParticleTextLayer.cs:516`）——
  也就是说"死代码"的注释本身就是它该被删的证据，但**没人执行**。
- `LucideIcons` 三个 `[Obsolete]` 成员（`LucideIcons.cs:6910/6914/6923`）唯一的消费者是它**自己的自检**
  （`CardIconSelfTest.cs:8` 还要 `#pragma warning disable CS0618` 才编得过，因为仓库是 `TreatWarningsAsErrors`）。
  这构成"自指闭环"：为自检保留的 API，靠压警告维持编译。

### 6.2 条目

| 条目 | 级别 | 位置 | 内容 |
| --- | --- | --- | --- |
| W1-10 | P3 | `Keycaps.cs:21`、`TextCanvas.cs:130`、`ParticleTextLayer.cs:516` | 见上（复核后从 D1 改判 D4，见 §3.3） |
| W1-11 | P3 | `LucideIcons.cs:6910/6914/6923`、`CardIconSelfTest.cs:8` | 见上 |
| W1-12 | P3 | `ThemeTokens.cs:41/49/54`、`Settings.cs:133` | 默认强调/危险色三份字面值，命名常量零引用 |
| W1-13 | P3 | `Theme.xaml:271` | 死资源键 `ChipButton` |
| W1-14 | P3 | 见附录 A.1 | 21 个零调用 public 成员 |
| W1-15 | P3 | `CliUi.cs:674`、`ParticleField.cs:44`、`WasapiInterop.cs:24` | 10 个零调用 internal 成员 |
| W2-09 | P3 | `Keycaps.cs:21-22` | 与 W1-10 同根（保留双来源） |
| W2-15 | P3 | `SelfTest.cs:2410-2423` | `SelfTest.PumpUntil` 是死代码 |
| W3-07 | **P2** | `OverlayWindow.xaml.cs:1202-1206`、`OverlayController.cs:615-622` | `SetCommandInfo` 是空方法，但调用点仍每轮做**卡片遍历与热键取值**——不只是死代码，还在浪费 CPU |
| W4-09 | P3 | `SettingsAppearanceRuntime.cs:36/38`、`Theme.xaml:56/58` | `SettingsInnerRadius` / `SettingsNavItemRadius` 是无人消费的死令牌 |
| W4-16 | P3 | `SettingsWindow.Cards.cs:679-684`、`Load.cs:74` | `EditorOf` 无调用者；`AcrylicCheck.IsEnabled = true` 是恒真死语句 |
| W4-17 | P3 | `ShellIcons.cs:21/97-104` | `ShellIcons.ClearCache()` 无任何调用者，文档承诺的"换文件后清缓存"入口不存在 |
| W5-14 | P3 | `CardDataControls.cs:1407`、`CliUi.cs:806` | UiKit 内两处空 `catch`，都不属于 AGENTS §5 的三类例外 |

---

## 7. D5 坏掉的代码（11 条）

> 已在 §2 详述的 W2-01（P1）与 W6-01（P0）不重复展开。

| 条目 | 级别 | 位置 | 触发 → 后果 |
| --- | --- | --- | --- |
| W2-03 | **P2** | `PdhQuery.cs:19/116/128` | `PDH_NO_DATA` 写成 `0x800007D6`（实为 `PDH_CALC_NEGATIVE_DENOMINATOR`，正确是 `0x800007D5`）→ 真实"暂无数据"走进失败分支，每轮打误导性 WARN 并判采样失败（GPU 显示不可用）；真正"负分母"被当无数据静默吞掉。<br>**复核用本机 SDK 头 `PdhMsg.h:30-31` 原文确认** |
| W4-04 | **P2** | `SettingsWindow.Load.cs:160-161`、`:201` | 设备枚举失败时 `:161` 写入"设备列表暂不可用…"，`:201` 无条件 `StatusText.Text = ""` 抹掉 → 提示**永不显示**，违反 AGENTS §5 |
| W5-10 | P3 | `CardStatus.cs:145/231/247` | `SetBusy(true)` 永远不转圈：`_busy` 先置真，`StartSpin` 首行 `if (_busy) return`。生产代码只调 `SetBusy(false)`，属潜伏缺陷 |
| W5-11 | P3 | `CardOverlayControls.cs:537/546` | `CardPopover.ShowAt` 对未进可视树的目标退化为 `PlacementMode.Absolute` + 偏移 0 → 弹到**屏幕 (0,0)**，与注释"退化成绝对坐标"的暗示不符 |
| W6-11 | **P2** | `CommandRunner.cs:94-108` | 工作目录不可用时**静默换成别的目录**，无日志无状态 → 命令"成功"跑在错误目录（例如 `git` 在错误仓库执行） |
| W3-10 | P3 | `GlassBackdrop.cs:155-172`（失败点 167-170） | `IsTransparencyEnabled` 读注册表失败被"只有注释"的 catch 静默吞掉，**且逃过空 catch 棘轮**（见 §10.6） |
| W3-11 | P3 | `GlassRuntime.cs:335-390`（回写点 363-383） | 兼容取样在途帧只校验代次、不校验矩形 → 旧位置的画面贴到新位置 |
| W3-12 | P3 | `GlassFeed.cs:856-866`、`:1246-1250`；`GlassBackdrop.cs:279-288/426-439/513-520` | 释放/显示路径读的是**陈旧** `GetLastWin32Error`（P/Invoke 声明缺 `SetLastError`）|
| W4-18 | P3 | `TrayIcon.cs:466-483` | `IsLightTaskbar()` 读注册表失败返回 `true`（按浅色），与注释"按深色处理"相反 → 深色任务栏上图标对比度错误 |
| W2-01 | P1 | 见 §2.2 | 损坏现场被覆盖 |
| W6-01 | P0 | 见 §2.1 | 凭据外发 |

---

## 8. D6 影响效率（11 条）

| 条目 | 级别 | 位置 | 频率 | 浪费 |
| --- | --- | --- | --- | --- |
| W3-05 | **P2** | `GlassCapture.cs:583-586`、`OverlaySurface.cs:1327-1349`、`GlassFeed.cs:739-740/763-773` | **每帧**（兼容取样） | 每帧新建 `BitmapSource` + `ImageBrush`；G-17/G-19 的复用只覆盖了桌面路径 |
| W3-06 | **P2** | `TextCanvas.cs:1434-1455` | 每 `OnRender`（指标卡约 4–8 次/秒） | 重建整套字形几何 + `Pen` |
| W2-06 | **P2** | `MetricEngine.cs:193/379-414/208/283/287` | 每 tick（默认 500ms，下限 100ms） | 每 tick `DriveInfo.GetDrives()` + 逐分区查剩余空间（设备 IO），另新建 ≥4 个 `List` |
| W2-07 | **P2** | `PdhQuery.cs:167-191`、`MetricEngine.cs:424-443` | 每次打开"数据源"页 | 在 **UI 线程**同步 `Thread.Sleep(120)` 枚举 PDH 实例（AGENTS §6.3 明令禁止） |
| W4-07 | **P2** | `SettingsWindow.Theme.cs:129/204/339`、`Load.cs:151-162/244-245` | 每次切主题/外观包/恢复默认 | 整窗 `LoadUi`：重跑 5 组设备枚举 + 整表重建 + 2× 离屏预览渲染 |
| W5-12 | **P2** | `CardDataControls.cs:437/616`、`:1234`、`CardOverlayControls.cs:1257` | 每 `OnRender`；稳态约 **4 次/秒**（`DataGaugeView.cs:97-101` 250ms + `:146` 同值短路），拖动/换肤时可到 60 次/秒 | `ThemeResolver.Resolve` 无缓存，而同族图表控件在 `ApplyStyle` 已缓存 `_tokens`（`CardChartControls.cs:454/672/908`）|
| W5-13 | P3 | `CardChartControls.cs:23/30/235/263/303/963` | 每次重绘 | 新建冻结画刷 / `Pen`（第二套无缓存画刷工厂） |
| W3-14 | P3 | `GlassCapture.cs:704-712` | 每次模糊 | 新分配整行 `int[]` |
| W3-15 | P3 | `TextCanvas.cs:469-481/500-516/1402`、`ParticleTextLayer.cs:999` | 循环内 | `StringInfo.ParseCombiningCharacters` 整串反复重算 |
| W2-18 | P3 | `ConfigStore.cs:263-264` | 清理损坏备份时 | 在排序比较器里反复读文件时间（比较器应纯粹） |
| W6-12 | P3 | `LyricsCard.cs:574/655/1419-1422/1399-1404` | 每 200ms | 无条件重写标题与时间文本；同文件 `:1361` 的 `SetCurrentLine` 有同值短路，本处没有 |

**效率问题的一句话总结**：没有发现算法级灾难，全是"每帧/每 tick 的小额分配与重复解析"。
这类问题的特点是**单次开销可忽略、累积可观**：6 张卡同时开玻璃 + 指标刷新，就是每秒数百次多余分配。

---

## 9. 修复路线图

### 第 1 批 · 立即（约 2.5 小时，清掉全部 P0 与大部分 P1）

| 顺序 | 事项 | 编号 | 依赖 |
| --- | --- | --- | --- |
| 1 | `IsBilibiliHost` 白名单（`AddCookie` 内统一校验 + 首跳 + **终跳**） | W6-01 | 无 |
| 2 | `brokenBackupFailed` 同时置 `LastLoadReadOnly`（含归一化失败同源路径） | W2-01 | 无 |
| 3 | `requiredKinds` 补齐 9 个，文案与断言同源 | W2-05 | 无 |
| 4 | `PDH_NO_DATA` 改 `0x800007D5`，补负分母常量 | W2-03 | 无 |
| 5 | 设备枚举提示移到清空之后 | W4-04 | 无 |
| 6 | `write-manifests.ps1` 写入当前 `contractsVersion` | W6-02 | 需重建验证 |

### 第 2 批 · 同一根因批量收口（约 1–2 天）

1. **区间权威收口**（W2-02 + W4-01）：`Settings` 里定义 `Min/Max` 常量，XAML 滑块与 `ThemeFile.Range`
   都引用它；补边界值往返断言。**这一项同时消掉一条 P1 和一条 P2。**
2. **状态色收口**（W5-05）：`CardToast` 与 `CardDataStyle` 改走 `ThemeTokens`，删掉两处硬编码 `#3FB950`/`#D29922`。
3. **唯一入口收口**（W1-02 + W1-07 + W6-06）：字体统一走 `HudFont.Resolve`；`ICardShellService` 补
   `TryGetClipboardText`；三张卡改用 `CardSettingsForm`。
4. **UI 令牌收口**（W4-21 + W4-09 + W4-22 + W4-19）：28 处字号字面量、死令牌、硬编码圆角与底色。

### 第 3 批 · 结构性（需单独立项，不塞进修 bug 的提交）

1. **玻璃取样单泵化**（W3-01）：把"每卡一泵"改成"全局一泵 + 每卡订阅"，两条路径共用调度骨架。
2. **`CardJobQueue` 归位**（W6-09）：从 DropStation 插件移到 Contracts/UiKit 并去掉对宿主命名空间的占用。
3. **空 catch 棘轮补正则**（§10.6）：让"注释体 catch"计入，否则基线永远降不动。

### 不建议做的事

- **不要**批量删空 catch（AGENTS §4.1 明令禁止；棘轮基线 31 处里多数是 Dispose 收尾的合法形态）。
- **不要**为了"统一"把 `HudDialogIcon` 直接删掉——它已在插件 ABI 面上（`StationFileActions.cs:155`），
  先 `[Obsolete]` 一轮，或同步评估 `apiVersion`。
- **不要**把兼容取样路径整个删掉——它是系统不支持桌面捕获时的降级通道，有价值，只是不该每卡一套泵。

---

## 10. 附录

### 10.1 交叉复核记录（12 张卡全部完成）

| 复核卡 | 复核者 | 对象 | 抽样（可复现） | 结论 |
| --- | --- | --- | --- | --- |
| t7 | contracts-audit | W1 | W1 无 P0/P1 → 抽 3 条 P2（按首个引用文件字典序取前 3）：W1-06 / W1-07 / W1-02 | 3 确认，0 降级；**3 处修正**（W1-06 保头/保尾语义、W1-07 修法、W1-02 措辞） |
| t8 | uikit-audit | W2 | 2 条 P1 全核 + 抽 3 条 P2（W2-03 / W2-05 / W2-09） | 4 确认，**1 降级**（W2-09 → P3/D4），1 提请升级（W2-05 → P1，Lead 采纳） |
| t9 | settings-audit | W3 | 3 条 P2（W3-01 / W3-02 / W3-04） | 3 确认，0 降级；**2 处措辞修正**（W3-01 共享面、W3-04 内联字面量） |
| t10 | uikit-audit | W4 | 3 条 P2（W4-01 / W4-03 / W4-05）+ 抽验 2 条（W4-10 / W4-19） | 2 确认，**1 降级**（W4-05 → P3），2 条抽验属实（W4-19 处数 6→7） |
| t11 | plugins-audit | W5 | 4 条 P2（W5-01 / W5-03 / W5-09 / W5-12）+ 2 专项 | 3 确认，**1 降级**（W5-03 → P3），**1 漏报补录**（W5-15） |
| t12 | wheel-audit | W6 | W6-01 **全量威胁模型** + 3 条 P2（W6-02 / W6-07 / W6-11） | 4/4 确认，0 降级；W6-01 影响面修正（`:719` 不可利用、`:216` 二阶不可利用） |

**复核不是走过场**：6 张卡里 5 张交回了实质性修正——降级 3 条、升级 1 条、补录 1 条、
纠正影响面 2 条、修正修法 2 条。其中 W5-03 的降级理由尤其干净："豁免了它没人用，却按有人在用估后果"。

### 10.2 误报率

按 §1.2 口径：P1 全量复核，P1 = 3 条 → **3/3 全核，0 驳回、0 降级 → P1 误报率 0%**。

P2 抽样池与结果：

| 项 | 值 |
| --- | ---: |
| 交叉复核抽到的 P2 | 19 条 |
| 其中降级 | 3 条（W2-09、W5-03、W4-05） |
| 其中驳回 | 0 条 |
| **P2 降级率** | **15.8%** |

> 三条降级的共同特征：**事实层都对，但"用户可见后果"这一环没走完**。
> W5-03 的控件生产零调用、W2-09 的两处其实引用同一常量、W4-05 的"写回旧字体"被 `Normalize` 兜住。
> 这说明本轮的取证方法（读代码 + grep）对"事实"很可靠，对"后果可达性"容易乐观 —— 下一轮审阅应把
> 「该后果在什么调用路径上可达」作为独立必填字段。

### 10.3 全部改判与修正清单

| 条目 | 原判 | 改判 | 依据 |
| --- | --- | --- | --- |
| W2-05 | P2 | **P1** | 4 张内置卡挂掉仍绿灯 → 验证链说谎 |
| W2-09 | P2 / D1 | **P3 / D4** | 两处引用同一对常量，不满足"≥2 处独立实现" |
| W5-03 | P2 | **P3** | `CardGauge` 生产零调用，用户可见后果不可达 |
| W4-05 | P2 | **P3** | `Normalize` 保存前已迁移雅黑 → "写回旧字体"不成立 |
| W5-15 | — | **新增 P3 / D2** | 复核者补录：插件指南把 `Cap`/`Shape` 误列为 `CardGauge` 属性 |
| W1-07 | P2（修法：移到 UiKit） | P2（修法：给契约加方法） | 插件已有 `ICardShellService` 通道 |
| W1-06 | P2（修法：薄包装） | P2（修法：先参数化保头/保尾） | 两套有界捕获语义相反 |
| W3-01 | P2（"只共用 BoxBlur"） | P2（"共享整个 GlassCapture 工具层"） | 兼容路径也用 FindLayers/Grab |
| W6-01 | P0（`:216`/`:719` 并列） | P0（`:719` 不可利用、`:216` 二阶） | 逐调用点判可达性 |

### 10.4 待复核（5 条，证据不足，未定级，不计入 98 条）

| 来源 | 条目 | 为什么不定级 |
| --- | --- | --- |
| W2 | `MetricEngine.cs:175` 把 `snap.Error` 写成 `null`，而声明默认是 `""` | 未逐个核对消费方是否读 `.Error.Length`；若有则 NRE |
| W2 | `Data.GpuIndex` 的"序号"语义：设置按 LUID 序号，采样按 `keys.Sort` 后下标 | 未读设置页标签代码，无法确认是否真会选错卡 |
| W2 | `ICardModule.RefreshIntervalMs` 文档写"0 = 每 120ms"，实际由 `Behavior.RefreshMs`（默认 500）决定 | 120ms 可能是旧值，未核实消费方 |
| W3 | `GlassRuntime` 2 秒看门狗的"假超时 Warn" | 需要一次"UI 线程卡住 >2s"的实测 |
| W3 | 四处各自记录"是否降级"（`GlassFeed` / `GlassBackdrops` / `_fallbackReason` / `GlassRuntimeState`） | 注释已说明分工，未找到互相矛盾的具体路径；建议收敛但不定级 |

> 取证明细（含逐条代码证据）见同目录附件：[`2026-11-14-deep-code-audit-appendix.md`](2026-11-14-deep-code-audit-appendix-深度审阅取证明细.md)（6 份分册 + 6 份交叉复核原文，3307 行）。

### 10.5 覆盖口径与"预留 API"排除清单

**各卡覆盖**：W2 39 文件全文；W3 21 文件（`OverlayController`/`Screenshots`/`ParticleTextLayer`/`ContourExtractor`
按片段）；W4 19 文件全文 + 5 个交叉文件；W5 52 文件（`WasapiInterop`/`CardOverlaySelfTest`/`CardIconSelfTest` 片段）；
W6 39 文件（Account/DropStation/Lyrics 定向抽读约 21%）；W1 横切抽样（11/11 线索有结论 + 3 次机械扫描）。

**"预留 API"排除规则**（W5 执行，Lead 复核）：同时满足三条即豁免 D4——
① 在 `src/`（含 9 张插件）grep 不到生产调用点；② 注释或 `ui-control-catalog.md` 标 🟡「预留/仅自检」；
③ 有对应的自检类引用（`CardDataSelfTest` / `CardOverlaySelfTest` / `CardIconSelfTest` / `CardChartSelfTest`）。

按此规则排除的 API：`CardModal` / `CardDialog` / 浮层族、数据展示 🟡 族（含 `CardGauge`）、
`CardSegmentBar`、`CutCornerBorder`、表单内部控件、`ParticleField` / `ParticleTextSampler` / `GifAnimator` 等。

**局限（必须一起读）**：

- 未做真机交互测试、多显示器混合 DPI 实测、真实 ffmpeg/waveOut/WASAPI 复现、截图验证。
- **3 条视觉后果由代码路径推导，未经截图确认**：W4-03（外观包硬边）、W4-08（导航几何）、W4-22（`HeaderCorner`）。
  其中 W4-03 已被复核用调用链确认（`SizeChanged` → `UpdateFrameClip` 覆盖 `DynamicResource`），可信度较高。
- 本报告不宣称"全仓无问题"。

### 10.6 门禁与工具链的 3 个发现（本次审阅顺带产出）

| # | 发现 | 证据 | 定级 |
| --- | --- | --- | --- |
| 1 | **`--selftest` 的 stdout 是 0 字节** | 实跑 `--selftest --isolated` 退出 0，stdout 空；断言明细只写 `bin/Release/mirrorpond.log` | P3：退出码仍是可靠信号，但 AGENTS §7 说"输出 `FAIL:` 行"在控制台上**看不到** |
| 2 | **空 catch 棘轮有盲区** | `tools/check-empty-catches.ps1:38` 正则 `catch\s*(\([^)]*\))?\s*\{\s*\}` 匹配不到"体内只有注释"的 catch；活例 `FfmpegPlayer.cs` 的 `catch (ThreadStateException) { // 良性竞态 }` | P3：基线 31 既不会升也**降不动**；新增注释体 catch 不触发失败 |
| 3 | **棘轮的解释器未在文档中写明** | AGENTS §2 写 `tools/check-empty-catches.ps1`，但本机无 `pwsh`，须用 `powershell -NoProfile -ExecutionPolicy Bypass -File` | P3：文档补充一句即可 |

> 这三条与 `docs/review/2026-11-14-parallel-review.md` 的"纪律没有执行器"是同一个主题：
> **规则写下来了，但执行规则的工具自己也有缝**。

---

## 结语

这份报告里没有"算法写错了"级别的发现，98 条问题几乎全部是**协调问题**：
同一件事在两处做（D1 24 条）、同一个概念两种口径（D2 30 条）、
旧设计没有退役（D3 9 条）、写下的东西没人用（D4 13 条）、
失败路径没走通（D5 11 条）、热路径没在意（D6 11 条）。

对一个 9 万行、零第三方依赖、门禁全绿的个人项目来说，这是**正常且健康**的缺陷分布——
它说明问题不在"能力"，而在"没人守"。报告建议的修法全部指向同一个方向：
**把"唯一入口"变成可执行的约束**（常量只在 `Settings` 定义一次、颜色只从 `ThemeTokens` 取、
字体只走 `HudFont.Resolve`、表单只用 `CardSettingsForm`），而不是继续靠在注释里写明。




