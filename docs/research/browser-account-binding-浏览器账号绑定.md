# 浏览器账号绑定可行性：Cookie 库 / CDP / WebView2 / 扩展 / 登录页

> 只读调研 + 文档，未修改 `src/**`。调研时间 **2026-11-14 23:25–23:40（Asia/Shanghai）**。
> 目标：评估"自动拿到浏览器里已登录的库街区 token / 米游社 Cookie"的可行路径，供取舍。
> 前序文档：`docs/research/account-acquisition-账号凭据获取路径.md`（凭据字段映射与导入交互）、`kuro-account-鸣潮账号数据.md`、`mihoyo-account-米哈游账号数据.md`。
>
> **分级**：**已核实** = 本机实测或一手官方文档；**未核实** = 仅社区资料/推断；**不可行** = 被技术或条款否定；**不推荐** = 技术上可能，但代价/风险不值得。

---

## 0. 结论速览

| # | 路径 | 判定 | 一句话 |
| --- | --- | --- | --- |
| 1 | 直接读 Chrome/Edge Cookie 数据库 | **不推荐（事实上不可行）** | 三个独立阻断点叠加：浏览器运行期文件读不到 → 就算读到也是 `v20`（App-Bound）密文 → 解 ABE 要调浏览器专属 COM 服务/注入进程 |
| 2 | CDP 远程调试端口 | **不推荐** | Chrome 136 起默认配置目录直接忽略 `--remote-debugging-port`；要另开 `--user-data-dir`，用户得在新 profile 里**重新登录**，等于没省事 |
| 3 | WebView2 内嵌登录 | **可行但不划算** | 能干净拿到 Cookie（官方 `CookieManager` API），代价是引入 WebView2 运行时/COM 互操作，且用户要在**我们**的窗口里重新登录一次 |
| 4 | 浏览器扩展 | **可行（需用户安装）** | `chrome.cookies` 能读 HttpOnly，但要求用户装扩展 + 我们提供接收端（本地 HTTP/剪贴板），接收端本身是新攻击面 |
| 5 | 书签脚本（bookmarklet） | **大概率不可行** | 只能读非 HttpOnly 的 `document.cookie`；主流登录态 Cookie 是 HttpOnly。且 Chrome 粘贴时会剥掉 `javascript:` 前缀 |
| 6 | 打开登录页 + 用户复制 + 剪贴板导入 | **推荐（当前边界）** | 零凭据接触、零新增攻击面、跨浏览器；把"不确定的自动化"换成"用户一次粘贴" |

**一句话结论**：**不要读浏览器数据库，也不要自动开调试端口。**把投入放在"粘贴解析 + 清晰指引"上（已在 `account-acquisition-账号凭据获取路径.md` 给出字段映射），把扩展作为可选的进阶路径，且必须由用户显式安装。

---

## 1. 我们到底要拿什么

| 目标 | 所需值 | 典型来源 |
| --- | --- | --- |
| 米游社战绩 | `ltoken_v2` + `ltuid_v2`（或 `cookie_token`） | 浏览器 Cookie，域 `.mihoyo.com` / `.miyoushe.com` |
| 库街区快照 | `token`（JWT 形态，通常在请求头而非 Cookie） | 库街区 Web/App 的 header，**不一定在 Cookie 库里** |
| B 站字幕（另一条线） | `SESSDATA` | 浏览器 Cookie，域 `.bilibili.com` |

> 注意一个常被忽略的点：**库街区的 token 是请求头，不是 Cookie**（见 `kuro-account-鸣潮账号数据.md` 的接口表：header `token`）。即使 cookie 库可读，也**未必**能拿到库街区 token —— 这使"读 Cookie 库"对库洛的收益进一步打折。

---

## 2. 浏览器 Cookie 数据库

### 2.1 路径与结构

| 项 | Chrome | Edge |
| --- | --- | --- |
| 用户数据根 | `%LOCALAPPDATA%\Google\Chrome\User Data` | `%LOCALAPPDATA%\Microsoft\Edge\User Data` |
| Cookie 库 | `<根>\<Profile>\Network\Cookies`（Chrome 96+；更早是 `<Profile>\Cookies`） | 同构：`<根>\<Profile>\Network\Cookies` |
| 主密钥 | `<根>\Local State` 的 `os_crypt.encrypted_key`（DPAPI 包裹的 AES 密钥），新版另有 `os_crypt.app_bound_encrypted_key` | 同构 |
| 表结构 | `cookies(host_key, name, value, encrypted_value, path, expires_utc, is_secure, is_httponly, …)` | 同构 |
| 日志模式 | `Cookies` + `Cookies-journal`（truncate，不是 WAL） | 同构 |

**本机实测（Edge，2026-11-14 23:28）**：

```
%LOCALAPPDATA%\Microsoft\Edge\User Data\Default\Network\Cookies        884 KB
%LOCALAPPDATA%\Microsoft\Edge\User Data\Default\Network\Cookies-journal 0 B
%LOCALAPPDATA%\Microsoft\Edge\User Data\Local State                    含 app_bound_encrypted_key
```

（本机未安装 Chrome，只有 Edge；两者同为 Chromium，结论可迁移，但**Chrome 侧未在本机复核**。）

### 2.2 加密演进：三层叠加

| 代次 | 存储形态 | 密钥保护 | 第三方进程能否解 |
| --- | --- | --- | --- |
| 很老（Chrome < 80） | `encrypted_value` = DPAPI 密文 | 当前用户 DPAPI | **能**（同一用户即可） |
| Chrome 80+ | `v10`/`v11` 前缀 + AES-256-GCM | AES 密钥由 `os_crypt.encrypted_key` 经 DPAPI 包裹 | **能**（同一用户解出 AES 密钥） |
| Chrome 127+（ABE） | `v20` 前缀（社区文档通称）+ App-Bound 加密；Local State 出现 `os_crypt.app_bound_encrypted_key`（`APPB` 前缀） | 密钥绑定"应用身份"：由 Google 的 elevation service 通过 COM（`IElevator`）提供，且校验调用方进程 | **不能**，除非注入浏览器进程或走它自己的 COM 服务 |

ABE 的官方表述（Chrome 安全博客，2024-07-30）：

> "In Chrome 127 we are introducing a new protection on Windows … Rather than allowing any app running as the logged in user to access this data, Chrome can now encrypt data tied to app identity"

**本机证据**：Edge 的 `Local State` 里 `app_bound_encrypted_key` 出现 2 次、旧 `encrypted_key` 1 次 → 这台机器上的 Edge **已启用 ABE**，且保留了旧键（用于迁移/兼容）。

> 也就是说：**即便你破解了"读文件"这一步，拿到的也是 `v20` 密文**；再往下一层就得对抗一个刻意设计成"只有浏览器自己能解"的机制。SpecterOps 在 2026 年的分析里把绕过 ABE 的手段归纳为三种：**注入浏览器进程、远程调试、装扩展** —— 这三条正好对应本文 §3/§4/§5，也都不是"安静读一下数据库"。

### 2.3 第一个阻断点：浏览器运行时文件根本读不到（本机实测）

Edge 运行时（本机 50 个 msedge 进程）：

```
$ cp "…/Network/Cookies" /tmp/Cookies
cp: cannot create '…/Cookies': Device or resource busy

$ head -c 16 "…/Network/Cookies"
head: cannot open '…': Permission denied
```

- 复制失败（EBUSY）、连读 16 字节都 `Permission denied` —— Windows 上 Chromium 对 Cookie 库持有独占/受限共享的句柄。
- 结论：**要读文件，用户必须先完全退出浏览器**（或走 VSS 影卷，那是另一个重量级依赖）。
- 而"先让用户关掉浏览器"本身就抹掉了这条路的产品价值：用户已经打开浏览器登录了，你让他关掉再回来，不如直接让他复制一次。

### 2.4 零 NuGet 读 SQLite：技术上成立

- `C:\Windows\System32\winsqlite3.dll` **存在**（本机实测 1,181,512 字节，TrustedInstaller 属主，2026-10 版本）。它是 Windows 自带的 SQLite，导出标准 `sqlite3_*` C API，可 P/Invoke。
- 因此"零 NuGet 读 SQLite"技术上可行：`LoadLibrary("winsqlite3.dll")` + `sqlite3_open_v2(SQLITE_OPEN_READONLY)` + `sqlite3_prepare_v2/step/column_*`。
- 但要注意：winsqlite3 的版本随 Windows 更新，API 子集可能滞后；且仍需解决 §2.3 的文件占用和 §2.2 的解密。
- **结论：SQLite 不是瓶颈，加密与文件锁才是。** 不要因为"能 P/Invoke winsqlite3"就认为这条路可行。

### 2.5 为什么最终判"不推荐"

三个阻断点**串联**，任一不成立整条链就断：

1. 运行期文件不可读 → 需用户关浏览器（或 VSS）；
2. 读到也是 `v20` ABE 密文 → 需调用浏览器专属 COM/注入；
3. 注入/调 COM 属"绕过安全控制"，且浏览器一更新就可能失效 —— 长期维护成本不可控。

而收益侧还有一个折扣：**库街区 token 不一定在 Cookie 里**（§1）。

---

## 3. CDP 远程调试

### 3.1 机制

浏览器以 `--remote-debugging-port=9222`（或 `--remote-debugging-pipe`）启动后，`http://127.0.0.1:9222/json` 列出 target，WebSocket 上发 `Network.getAllCookies` 可拿到**包含 HttpOnly** 的全部 Cookie，不需要解密。

### 3.2 关键限制（已核实）

- **Chrome 136 起**，`--remote-debugging-port` / `--remote-debugging-pipe` 在**默认用户数据目录**上被**忽略**；必须同时指定非默认的 `--user-data-dir` 才生效。官方博客标题即 "Changes to remote debugging switches to improve security"。
- 这直接决定了产品形态：你不能再"附着到用户已登录的浏览器"，只能**自己用一个新 profile 启动一个浏览器**。
- 新 profile = 没有登录态 → 用户要在那个窗口里**重新登录一次**。绕一圈回到原点，还多了一个"我们启动浏览器"的行为。
- 另外：`--remote-debugging-port` 打开期间，**本机任意进程**都能连上拿全部 Cookie —— 这是把用户的整个浏览器会话暴露给本机所有程序。对一个"只读账号卡"的功能来说，风险与收益完全不成比例。

### 3.3 判定

**不推荐**。若真要用，只能限定为"我们自己启动、独立 profile、用完立刻关"，并且必须向用户明示"此窗口的 Cookie 对本机其它程序可见"。

---

## 4. WebView2

### 4.1 能做什么

- 官方 `CoreWebView2CookieManager` / `CoreWebView2Cookie`：`GetCookies(uri)`、`GetCookie(name, uri)`、`Cookie.Value`、`Cookie.IsHttpOnly`（已核实，MS Learn）。
- 也就是：在我们自己的窗口里让用户登录米游社/库街区，**登录完成后直接读 Cookie**，不需要解密、不需要 CDP、不受 ABE 影响（因为 Cookie 是我们这个 WebView 自己的）。

### 4.2 代价

| 项 | 说明 |
| --- | --- |
| 依赖 | .NET 侧常规做法是 `Microsoft.Web.WebView2` NuGet；零 NuGet 就只能手写 `ICoreWebView2*` COM 互操作（十几个接口 + 事件，工作量大且随运行时版本漂移） |
| 运行时 | Win10/11 通常已装 WebView2 Runtime（随 Edge），但不保证；缺失时要引导安装 |
| 产品 | 用户要在**我们的窗口**里再登录一次（不是复用浏览器登录态）——和"打开登录页 + 复制"的用户成本接近 |
| 安全 | 我们持有完整会话 Cookie，必须 DPAPI 落盘、绝不日志（见 `account-acquisition-账号凭据获取路径.md` §5） |
| 体积 | 若走 NuGet，交付物多一个 DLL；若手写 COM，多几百到上千行互操作 |

### 4.3 判定

**可行但不划算**。它的唯一优势是"登录后自动取值，用户不用复制"，但用户仍要登录一次；而成本（依赖或手写 COM）远高于"粘贴一次"。

> 如果未来要做"应用内登录"，WebView2 是**唯一干净**的技术路线（比 CDP 和读库都干净），可作为 P3 选项，但必须先接受"用户重新登录"这一事实。

---

## 5. 浏览器扩展

### 5.1 机制

- MV3 扩展，`permissions: ["cookies"]` + `host_permissions` 限定 `*://*.mihoyo.com/*`、`*://*.kurobbs.com/*`；
- `chrome.cookies.getAll({domain})` **能读 HttpOnly**（这是它相对于 bookmarklet 的唯一硬优势）；
- 读到的值通过三种方式交给我们的应用：①写剪贴板（需要用户点一下，且要 `clipboardWrite`）；②POST 到 `http://127.0.0.1:<port>`；③`chrome.downloads` 落一个文件。

### 5.2 风险

| 风险 | 说明 |
| --- | --- |
| 分发 | Chrome Web Store 审核（cookies 权限属高敏，通常要求说明用途、可能被拒）；或让用户开开发者模式加载未打包扩展（体验差、每次启动提示） |
| 接收端 | 若是本地 HTTP 端口，**本机任何页面**都能往 `127.0.0.1` 发请求 → 必须校验 Origin、一次性 nonce、只接受 POST + 自定义头；这本身是一个需要认真设计的小型服务 |
| 信任 | 扩展一旦装上就长期持有读 Cookie 的权限；用户卸载前一直有效 |
| 维护 | Manifest 版本、Chrome/Edge 双商店、权限策略变化都要跟 |

### 5.3 判定

**可行（需用户安装），但不作为首选**。适合作为"进阶用户可选组件"，且必须：只读、只 POST 到本机、不落任何第三方服务器、权限最小化。

---

## 6. 书签脚本（bookmarklet）

- 形式：`javascript:(()=>{…document.cookie…})()`，在已登录页面的地址栏/书签里执行。
- **硬限制**：`document.cookie` **读不到 HttpOnly**。米游社的 `ltoken_v2` / `ltuid_v2`、B 站的 `SESSDATA` 基本都是 HttpOnly（**未核实**：本次无登录态，无法逐条确认；但这是登录态 Cookie 的通行做法）。
- 另一个摩擦：Chrome 在地址栏**粘贴**时会剥掉 `javascript:` 前缀（防社工），用户必须手动补类型或先存成书签。
- 即使能读，也只能读**当前页面域**的 Cookie，用户必须在对应站点页面上执行。

**判定：大概率不可行**（HttpOnly），且体验比"F12 复制"更差。**不推荐**。

---

## 7. 打开登录页 + 用户复制（当前边界）

- 形式：应用里一个按钮 → `Process.Start("https://user.mihoyo.com/…")` 打开默认浏览器 → 提示用户登录后按 F12 或从 DevTools 复制 Cookie / cURL → 回来粘贴。
- 优点：零凭据接触、跨浏览器、不受 ABE/CDP 影响、无新增攻击面、条款风险最低（用户自己操作自己的账号）。
- 缺点：用户要走 3–4 步；对"roleId/serverId"这类字段仍需要反查（已在 `account-acquisition-账号凭据获取路径.md` 用接口解决）。
- **这就是推荐路径**，配合剪贴板/cURL 解析器把"3 步"压到"复制一次 + 点一下"。

---

## 8. 逐项对比

| 路径 | 可行 | 需用户操作 | 安全/条款风险 | 成本（≈人日） | 推荐 |
| --- | --- | --- | --- | --- | --- |
| 读 Cookie 库 | **否**（三重阻断） | 关浏览器 + 可能注入 | **高**（绕过 ABE/注入） | 8–15（且易失效） | **不推荐** |
| VSS 影卷读库 | 技术上可行 | 需管理员权限 | 高（仍要解 ABE） | 10+ | **不推荐** |
| CDP | 是（限自建 profile） | 重新登录 + 新窗口 | **高**（本机任意进程可连） | 3–5 | **不推荐** |
| WebView2 | 是 | 在我们窗口重新登录 | 中（我们持有会话） | 5–10（零 NuGet 手写 COM 更贵） | 可行，P3 |
| 扩展 | 是 | 安装扩展 + 点一下 | 中（长期 cookie 权限 + 本地接收端） | 4–8（含双浏览器分发） | 可行，进阶可选 |
| 书签脚本 | **大概率否** | 手动补 `javascript:` | 低 | 1 | **不推荐** |
| 登录页 + 剪贴板 | 是 | 复制一次 | **低** | 1–2（解析器复用） | **推荐** |

---

## 9. 明确不做

1. **读/解密浏览器 Cookie 数据库**（含 VSS + ABE 绕过）——技术上是"与浏览器安全机制对抗"，一更新就坏，且用户被要求关浏览器。
2. **注入浏览器进程**（DLL 注入 / 内存读取）——直接踩"反向工程/修改运行中的指令"，且是恶意软件行为特征。
3. **默认 profile 的 CDP**——Chrome 136 起已不可行；即便可行，等于把整机 Cookie 暴露给本机任意程序。
4. **静默安装扩展 / 静默改浏览器配置**——不可接受。
5. **书签脚本**——HttpOnly 挡住，收益极低。

---

## 10. 若未来做扩展：最小安全设计

只列约束，不写代码：

1. 权限最小：`cookies` + 仅两个 host，不申请 `tabs`/`webRequest`/`<all_urls>`。
2. 只读：绝不 `cookies.set`。
3. 传输只走 `http://127.0.0.1:<随机端口>`，且：
   - 应用启动时生成一次性 nonce，显示给用户，扩展配置里填；
   - 服务端校验 `Origin: chrome-extension://<id>`、`X-Nonce`、`Content-Type: application/json`，其余一律 403；
   - 只监听回环，端口随机，**随应用退出即关闭**。
4. 落盘前立刻 `SecretStore.Protect`（DPAPI），**绝不写日志**（连长度都不写）。
5. UI 必须显示"来源=浏览器扩展 · 读取了 N 个 Cookie 名"，并给一键"清除"。
6. 不自动上传、不云同步、不统计。

## 11. 证据

**本机实测**（本机 = 当前开发机，Windows 11，Edge 运行中）：

| 项 | 结果 |
| --- | --- |
| Edge 用户数据 | `…\Microsoft\Edge\User Data` 存在（Default + Local State） |
| Cookie 库 | `…\Default\Network\Cookies` 884,736 B；同级 `Cookies-journal` 0 B，**无 `-wal`** |
| ABE 是否启用 | `Local State` 中 `app_bound_encrypted_key` ×2、`encrypted_key` ×1 → 已启用 |
| 运行期可读性 | `cp` → `Device or resource busy`；`head -c 16` → `Permission denied`；同时 msedge 进程 50 个 |
| winsqlite3 | `C:\Windows\System32\winsqlite3.dll` 存在，1,181,512 B |
| Chrome | **未安装**，Chrome 侧未在本机复核 |

**外部来源**：

- Chrome 127 App-Bound Encryption（官方博客）：<https://chrome.security/2024/07/30/improving-security-of-chrome-cookies-on.html>
- Chromium 源码中的 ABE 键名与前缀：<https://github.com/chromium/chromium/blob/main/chrome/browser/os_crypt/app_bound_encryption_provider_win.cc>（`os_crypt.app_bound_encrypted_key`、`APPB`）
- ABE 绕过手段归纳（注入 / 远程调试 / 扩展）：<https://specterops.io/blog/2026/08/13/chrome-devtools-protocol-cookie-theft/>
- Chrome 136 远程调试变更（官方）：<https://developer.chrome.com/blog/remote-debugging-port>
- 同一变更的第三方复述：<https://thecomputron.com/blog/chrome-136-remote-debugging-default-profile>
- WebView2 Cookie API（官方）：<https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/winrt/microsoft_web_webview2_core/corewebview2cookie>
- Windows 自带 SQLite（`winsqlite3.dll`）：<https://learn.microsoft.com/en-us/windows/apps/develop/data-access/sqlite-data-access>

**未核实项**（落地前必须实测）：

1. 米游社 `ltoken_v2`/`ltuid_v2` 是否为 HttpOnly（决定 bookmarklet 是否彻底不可行）；
2. Chrome（非 Edge）在本机的 ABE 状态与 `v20` 前缀分布；
3. 库街区 token 是否真的只出现在请求头、从不写 Cookie；
4. `winsqlite3.dll` 的导出表在 Windows 10 21H2 上是否一致（本文只验证了 Win11）。

## 12. 本文边界

- 只验证了"能不能读"，**没有**尝试任何解密或绕过（也不会做）；ABE 的具体 COM 细节仅引述公开资料，未在本机复现。
- 未在有登录态的配置下检查 Cookie 名与 HttpOnly 标志（避免触碰真实凭据）。
- 成本为单人粗估，未做任务拆解。
