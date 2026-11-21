# 获取微信与 QQ 消息提醒的方式调研

> 调研范围：Windows 10 / 11 桌面端，目标是给 MirrorpondHUD 增加「消息卡片」——只做**新消息提醒层**：谁发来的、几条、说了什么摘要；不做聊天记录管理，不做代发消息。
> 结论以 2026-11-18 在本机的实测为准，实测环境：Windows 11、微信 4.2.0.53（`C:\Program Files\Tencent\Weixin`）、QQ NT（`C:\Program Files\Tencent\QQNT`）、.NET SDK 8.0.4xx。
> 标注约定：**已验证** = 本机实测或一手源码/官方文档；**待验证** = 来自社区资料或静态分析推断，落地前必须实测。

---

## 0. 结论速览

**一句话**：想要「发件人 + 未读数 + 摘要」，微信和 QQ 必须当成两个项目做——**QQ 读 Windows 通知库**（低风险、已用真实消息验证），**微信在 4.2 上暂时无路可走**（UIA 被关、不走 toast、解密/hook 是红线）。其余路径（协议端、官方机器人）要么带封号风险，要么覆盖不到好友私聊。

### 2026-11-20 登录实测更新

当天在微信 4.2.0.53 + QQ NT 都处于登录状态时跑完了 P0 验证，有三条结论要改写前文的推断：

1. **QQ 读通知库：成立，且信息够用**。真实 toast 正文为 `text[0]=会话名`、`text[1]=摘要`，`launch` 里还带 `peerUid`/`chatType`/`fuin`；但**没有未读数**（详见 3.6）。
2. **微信 UIA：在 4.2.0.53 上不可用**。登录状态下（截图确认会话列表与未读角标都在）UIA 只返回 **8 个节点**，控制视图、原始视图、直接对子窗口 `FromHandle` 三种取法结果一致；启动讲述人、写闸门注册表后仍无变化；两侧进程均为普通权限，排除 UIPI 拦截（详见 6.7）。
3. **QQ 的 UIA 也读不到**（9 个节点、0 个 ListItem），所以"用 UIA 兜底 QQ"不成立。

结论：**本轮只落地 QQ（路径 A）；微信侧维持"暂不做"，并持续跟踪 4.x 无障碍能力变化。**

### 三条硬结论

1. **微信 4.x 不走系统通知**。本机四路证据一致：`Weixin.dll` 零 WinRT Toast 调用、56 个 toast 注册项里没有微信、通知库无微信消息 handler、只剩 `WeixinShare` 分享包。所以"读通知库就能同时搞定两家"是错的。
2. **QQ 走系统通知**。本机有 `NotificationHandler.PrimaryId='QQ'`（`app:desktop`）与 `Settings\QQ` 注册项，通道成立。
3. **微信解密/hook 生态已被清空**（chatlog、PyWxDump 收律师函移除代码；wechat-decrypt 被 DMCA 一次下架 2,352 个 fork）。这条路不只是"有风险"，而是"连工具都没了"。

### 路径对比

| 路径 | 覆盖 | 能拿到 | 实时性 | 额外依赖 | 风险 | 证据强度 |
| --- | --- | --- | --- | --- | --- | --- |
| **A. 读 `wpndatabase.db`（winsqlite3）** | QQ（微信例外） | 发件人+摘要，**无未读数** | 轮询 1–2 s | 无 | 低（只读系统数据） | **本机已验证** |
| B. `UserNotificationListener` | 全部 | 同 A，且有事件推送 | 事件级 | 需签名 sparse MSIX + 证书 + UAC | 低 | 一手博客+官方文档 |
| **C. UI Automation 读会话列表** | 微信 4.1.x（社区）／**4.2 不可用** | 发件人+未读数+摘要 | 轮询 1–2 s | 无（框架自带） | 灰区 | 4.2.0.53 实测只暴露 8 个节点 |
| D. 微信本地库解密 | 3.9 成熟 / 4.x 工具没了 | 完整记录 | 轮询 | 需注入取 key | **极高**（DMCA 已清场） | 已验证下架事实 |
| E. QQ 协议端（NapCat/LLBot） | NTQQ | 完整消息 | 近实时 | 需独立进程+真实账号 | 高（封号） | 已验证（官方文档） |
| F. 官方机器人 | QQ 全版本 | **只收到发给机器人的消息** | 实时 | 需公网/资质 | 无 | 已验证 |

### 推荐落地顺序

**M1 路径 A（只接 QQ）→ 先到此为止**。路径 C 在 4.2 上已实测不可用，降级为"微信放开无障碍后再评估"；原计划的"M3 UIA 兜底 QQ"同样被实测否定（QQ 的 UIA 也只有 9 个节点）。路径 B 不做（破坏绿色 exe 形态）；D/E/F 不进产品代码。

### 一个必须先接受的产品事实

**不存在"完全合规地拿到微信好友私聊提醒"的产品化路径**：官方通道（企业微信存档 / 公众号 / QQ 机器人）全部覆盖不到个人号私聊。因此本功能只能是"个人自用、本机只读、默认关闭、风险自担"的定位，不能作为面向公众的卖点宣传。

---

## 1. 问题拆解

「获取消息」是三个完全不同的能力，代价和风险差了一个数量级，必须先分层：

| 层 | 要拿到什么 | 难度 | 风险 |
| --- | --- | --- | --- |
| **提醒层** | 谁发来、几条、摘要几个字、什么时候 | 低 | 低（只读系统级可见信息） |
| **记录层** | 完整聊天记录、可全文检索 | 高 | 中高（要破解客户端本地库） |
| **发送层** | 代发、自动回复 | 很高 | 高（违反平台协议、封号） |

本调研按已确认的口径，只解决**提醒层**。这个口径很关键：微信和 QQ 的提醒在 Windows 上走的是两条完全不同的通路（见第 3 节实测），所以不存在"一套代码同时搞定两家"的方案。

提醒层还要再拆成两个可得性不同的事实：

1. **有没有新消息**——靠通知事件或数据库增量，最容易。
2. **未读总数**——通知里通常不带，要么解析角标（UIA），要么自己累计（不可靠，用户可能在手机端已读）。

---

## 2. 本机实测方法与取证口径

### 2.1 通知库位置

Windows 10 1607+ / Windows 11 的每个用户配置都有一份通知库：

| 文件 | 作用 |
| --- | --- |
| `%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db` | 已 checkpoint 的 SQLite 主库 |
| `wpndatabase.db-wal` | 未回写的最新通知（**最新消息常常只在这里**） |
| `wpndatabase.db-shm` | WAL 索引，可复制可不复制 |

Windows 10 1607 之前与 Windows 8.x 用的是同目录的 `appdb.dat`。

### 2.2 为什么必须整组复制再读

**已验证**：通知库在登录会话期间被 WPN 服务持有。按取证资料的警告，直接用 SQLite 工具打开活动库可能触发 checkpoint，把 WAL 折回主库并清空——既污染现场，也可能和写入方打架。本机的做法是：

1. 把 `db` + `db-wal` + `db-shm` 三个文件**同一时刻**复制到临时目录；
2. 只对副本做只读打开（`SQLITE_OPEN_READONLY`）；
3. 每次轮询复制一份新副本（或按 WAL 的 size/mtime 变化触发）。

**已验证**：本机复制成功，且复制期间 WAL 从 70 KB 增长到 2.1 MB，说明库里一直在写入；对副本只读查询正常返回。所以"复制 + 只读"这条路在活库上是可行的，不需要 VSS 卷影（取证场景用 VSS 是为了拿到一致的历史快照，HUD 场景只需要"当前状态"）。

### 2.3 零依赖实现：winsqlite3.dll

**已验证**：`C:\Windows\System32\winsqlite3.dll`（约 1.18 MB，系统自带，Win10 1607+ 起随系统提供）导出了 `sqlite3_open_v2` / `sqlite3_prepare_v2` / `sqlite3_step` / `sqlite3_column_text` / `sqlite3_close` 等标准接口。本机用 P/Invoke 方式只读打开副本，`open_v2` 返回 0，查询 `select count(*) from Notification` 正常返回 `5`。

这条结论对 MirrorpondHUD 很关键：**读通知库不需要引入 Microsoft.Data.Sqlite 或 SQLitePCLRaw**，手写一层 `winsqlite3` P/Invoke 即可满足仓库「生产代码零第三方 NuGet」的红线。代价是每个系统版本都要确认导出名存在（可用 `GetProcAddress` 探测后降级）。

---

## 3. 本机实测：微信和 QQ 的提醒走的不是同一条路

这是本次调研信息量最大的一条实测结论。

### 3.1 库里的发送方清单

**已验证**：解析副本的 `NotificationHandler` 表，与腾讯相关的只有三个 handler：

| RecordId | PrimaryId | HandlerType | 创建时间 |
| --- | --- | --- | --- |
| 278 | `QQExtension_fv0hcek9q9tbw!QQExtension.Menu` | `app:immersive` | 2026-09-26 |
| 301 | `QQ` | `app:desktop` | 2026-10-04 |
| 313 | `WeixinShare_fv0hcek9q9tbw!WeixinShare` | `app:immersive` | 2026-10-04 |

`QQ` 这条的 `WNSId` 是 `NonImmersivePackage`，说明它是**桌面应用通过 AUMID 发的 toast**。

### 3.2 toast 注册项：QQ 有，微信没有

**已验证**：`HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Notifications\Settings` 下一共 56 个 AUMID 子键，其中包含 `QQ`，**不包含任何微信/Weixin 项**（微信只有独立的 `WeixinShare_1.0.0.0_neutral__fv0hcek9q9tbw` MSIX 包，那是"分享到微信"的接收端，不是聊天提醒）。

结合 3.1 可以判断：

- **QQ NT 走 Windows 系统通知**（toast 落 `wpndatabase.db`）；
- **微信 4.x 的新消息提醒不走系统通知**，是客户端自己画的弹窗。

### 3.3 微信 4.x 的渲染方式变了

**已验证（静态分析）**：微信 4.2 的界面由 `RadiumWMPF.bin`（约 410 MB）渲染，其中含 Chromium 的窗口类名 `Chrome_WidgetWin_1`；`Weixin.dll` 里含 `IAccessible`、`AccessibleObject`、`UIAutomationFocusChangedEventHandler`。同时主库模块里只找到 `WeChatLoginWndForPC` 这个登录窗类名，3.9 时代的 `WeChatMainWndForPC` 已不存在。

三点推论（部分**待验证**）：

1. 微信 4.x 是 Chromium 内核渲染，不是 3.9 的 GDI 自绘——这对 UI Automation 是好事，Chromium 会按需构建可访问性树；
2. 它导入了 MSAA/UIA 相关符号，说明至少**具备**向上暴露可访问性树的实现；
3. 新消息弹窗是客户端自绘的独立窗口（而非系统 toast），只能靠 UI Automation 或 WinEventHook 读到。

### 3.4 决定性验证：微信 4.2 根本没有调用 Toast API

社区里有一类说法称「微信 4.x 已改为标准 Windows Toast，正文结构是 `[应用名, 会话名, "发送者 : 正文"]`」。这条与世界不同版本的行为有冲突，必须裁决。

**已验证（静态扫描）**：

| 扫描项 | 结果 |
| --- | --- |
| `Weixin.dll` 中的 `Windows.UI.Notifications.*` 字符串 | **0 处** |
| `Weixin.dll` 中的 WinRT 激活串 `ContentType=WindowsRuntime` | **0 处** |
| `Weixin.dll` 中的 `ToastNotificationManager` / `ToastNotifier` | **0 处** |
| `Weixin.dll` 中的 `Shell_NotifyIcon` | 3 处（托盘图标） |
| 微信目录下所有小于 60 MB 的 dll/exe/bin 中的 `Windows.UI.Notifications` | **0 处** |
| 微信相关 toast 注册项（56 个 AUMID 中） | **0 个** |
| `NotificationHandler` 中微信消息类 handler | **0 个**（只有分享用的 `WeixinShare`） |

四路证据一致指向同一结论：**微信 4.2.0.53 不发送标准 Windows 通知**。它用的是托盘图标 + 自绘弹窗。

那条"已改为 Toast"的说法很可能来自针对 **3.9** 的项目描述（或依赖用户在微信设置里把提醒方式切到了系统通知）。无论如何，**不能把它当作 4.x 的默认可行路径**写进结论——这是本次调研里最容易被二手资料带偏的一处。

**待验证**：微信设置里的「新消息通知」（`Weixin.dll` 中确有这个中文字样）是否存在"使用系统通知"分支；若存在且默认关闭，则路径 A 对微信在有条件的前提下可用。

### 3.5 库里"只有当前通知"

**已验证**：主库 `Notification` 表当前只有 5 条活跃记录（Windows 更新、Outlook、Defender、Widgets、DeepSeek Harness）。用户消阅或过期的通知会被删除，但正文在 WAL 和 SQLite 空闲页里仍有残留——本机扫描 `db` + `wal` 原始字节，能捞出大量历史 toast 的 `<toast>` XML 文本。

对 HUD 的含义：**必须实时轮询增量，不能指望事后补历史**。一旦通知被消阅，库里就没有了。

### 3.6 QQ toast 的真实正文（用一条真消息抓到）

**已验证**：2026-11-20 用手机给自己 QQ 发了一条「测试-A7」，随即从通知库抓到完整 payload：

```xml
<toast launch="ntqq-notification://externalCommand?subcmd=openExternalWindow;peerUid=u_Wcc5rknRRqRO8y5gxMD6sA;peerUin=0;peerName=;chatType=8;fuin=2665591964;windowName=MainWindow;scene=aio;" activationType="protocol">
  <visual>
    <binding template="ToastGeneric">
      <text hint-maxLines="1">我的手机</text>
      <text hint-maxLines="1">测试-A7</text>
      <image placement="appLogoOverride" hint-crop="circle" src=""/>
    </binding>
  </visual>
  <audio silent="true"/>
</toast>
```

这比文档第 4 节的设计假设多了几条关键信息：

| 观察 | 含义 |
| --- | --- |
| `text[0]` = 会话名（「我的手机」） | 发件人/会话名可直接取，无需解析 |
| `text[1]` = 消息摘要 | 摘要可直接取 |
| **没有未读数字段** | 卡片只能显示"有新消息"，显示不了"未读 N 条" |
| `launch` 里带 `peerUid`、`chatType`、`fuin` | **白送一个稳定会话标识**：去重、跳转、区分私聊/群聊都不必解析文本 |
| `hint-maxLines="1"` | 正文被限制一行，长消息必然截断 |
| `audio silent="true"` | toast 不出声（QQ 自己放提示音），HUD 若要提示音需自行处理 |
| `<image src="">` 为空 | 头像/图标拿不到 |

`chatType=8` 对应"我的手机/设备"这类会话；私聊与群聊的取值需再测（见第 11 节 P0-4 的补充项）。

---

## 4. 路径 A：只读通知库（推荐给 QQ，微信无解）

### 4.1 能拿到什么

`Notification` 表的关键列（字段名按本机 schema 实测）：

| 列 | 含义 |
| --- | --- |
| `Order` | 自增主键，适合做**增量游标** |
| `Id` | 通知 id（同 id 更新会覆盖，不能当唯一增量依据） |
| `HandlerId` | 关联 `NotificationHandler.RecordId`，用于识别发送方 |
| `Type` | `toast` / `tile` / `badge`，HUD 只取 `toast` |
| `Payload` | toast 的 XML 正文，`<text>` 节点是标题与正文 |
| `Tag` / `Group` | 应用自定义，聊天类应用常放会话 id |
| `ArrivalTime` / `ExpiryTime` | FILETIME（1601 起，100ns），需转 Unix 时间 |

`NotificationHandler.PrimaryId` 就是发送方标识：本机 QQ 的值是字面量 `QQ`，桌面应用也常见 `Microsoft.Office.OUTLOOK.EXE.15` 这种 exe 形态。

### 4.2 增量策略

1. 首次启动只记下当前 `max(Order)`，不补历史（避免一开 HUD 就刷出几十条旧消息）；
2. 每 1–2 秒比较 WAL 的 `size`+`mtime`，变了才复制副本并查询 `Order > 游标` 且 `Type = 'toast'` 的行；
3. 按 `PrimaryId` 白名单过滤（`QQ` 等），解析 `<text>` 取首行作标题、其余行拼正文；
4. 通知被消阅后 `Order` 会空缺，但游标只增不减，不受影响。

### 4.3 硬限制（必须写进文档，不要让用户误以为是 bug）

| 限制 | 说明 |
| --- | --- |
| 只能看到"弹过 toast 的"消息 | 免打扰会话、专注助手（勿扰）、关闭了系统通知时，库里什么都没有 |
| 拿不到未读总数 | toast 正文里通常没有条数；想显示角标只能另想办法 |
| 拿不到完整内容 | 微信/QQ 的 toast 正文本身有截断 |
| 无法回读历史 | 消阅即删，只能从 WAL 捞残留（不可靠，别做成功能） |
| 对微信无效 | 3.2 已实测：微信 4.x 根本不写 toast |

---

## 5. 路径 B：打包身份 + UserNotificationListener（能拿事件，但代价高）

微软官方的通知监听 API（`Windows.UI.Notifications.Management.UserNotificationListener`）能读到**其他所有应用**的 toast，还带 `NotificationChanged` 事件和后台任务触发器，看起来是 HUD 的理想接口。但它有一道能力门。

### 5.1 能力门（已验证，官方文档 + 实测复现报告）

官方文档要求：应用清单里声明 **User Notification Listener capability**，运行时再调 `RequestAccessAsync` 让用户授权。两者缺一不可。

问题在于"清单"意味着**包身份**。2026-09 的一篇实操记录（同一域名下的独立博客，作者为做通知转发工具踩过完整坑）明确写道：

> `UserNotificationListener` 不是一个"读通知数据库"的接口，而是**打包应用的能力**。未打包的 Win32 进程调 `RequestAccessAsync` 甚至可能返回 `Allowed`，但 `GetNotificationsAsync` 永远返回空列表，并且在「设置 → 隐私和安全性 → 通知」（可**读**列表，不是"系统 → 通知"那个可**发**列表）里根本看不到这个应用。

作者最终跑通的组合是：

1. 一个普通 WinForms 程序；
2. 用 `-ExternalLocation` 打一个**签名 sparse MSIX**（清单里写 `uap3:Capability Name="userNotificationListener"`，`AppListEntry` 不能是 `none`）；
3. 发布者与 exe 的 `app.manifest` 中 `msix` 元素对齐；
4. 证书必须同时装进 `CurrentUser\TrustedPeople` **和** `LocalMachine\TrustedPeople`（后者需要一次 UAC），否则部署报 `0x800B0109`。

同一时期还有 Windows App SDK 的开源 issue 记录未打包 WinUI 3 应用订阅该事件时抛 `COMException 0x80070490`，可互相印证。

### 5.2 对 MirrorpondHUD 的判断

| 维度 | 评价 |
| --- | --- |
| 技术收益 | 有 `NotificationChanged` 事件推送，不必轮询；能拿到结构化 `AppInfo` |
| 代价 | 每个用户安装时都要签一份证书 + 注册 MSIX，且要 UAC；开源分发会显著抬高安装门槛 |
| 与仓库约束的冲突 | 「零第三方依赖」不受影响，但「单 exe 绿色运行」的产品形态被破坏 |
| 结论 | **不作为首选**。若将来真的需要事件推送，再作为可选增强，且必须保留路径 A 作为降级 |

---

## 6. 路径 C：UI Automation（微信目前唯一的正路）

### 6.1 可行性前提：.NET 8 自带 UIAutomation，零依赖

这是本项目能不能走 UIA 的前提，先实测掉。

**已验证**：`Microsoft.WindowsDesktop.App.Ref\8.0.32\ref\net8.0\` 与共享运行时 `Microsoft.WindowsDesktop.App\8.0.31\` 中均含 `UIAutomationClient.dll`、`UIAutomationTypes.dll`、`UIAutomationProvider.dll`；`HKCR\CLSID\{FF48DBA4-60EF-4201-AA87-54103EEF594E}` 已注册为 `UIAutomation Client Central Class`。

**已验证**：在临时目录建 `net8.0-windows` + `UseWPF=true` 的最小工程，`using System.Windows.Automation;` 直接编译通过（0 警告 0 错误），运行后 `AutomationElement.RootElement` 非空、`FindAll(TreeScope.Descendants, ListItem 条件)` 返回 13 个元素。

结论：**UIA 不需要任何 NuGet**，符合仓库红线。代价是它随 WindowsDesktop 框架走，插件卡若想过 UIA 必须宿主提供封装（插件不应各自引用 WPF 框架）。

### 6.2 微信 4.x 的控件树（社区实证，待本机复测）

微信 4.x 的界面是 Qt 控件树（`mmui::` 前缀）叠 Chromium 渲染（第 3.3 节），UIA 能读到的关键节点（来自 52pojie 的 4.1.2.17 实测代码、SegmentFault 同源文章，以及 GitHub 上的 `wechat-message-notifier`、`ByteTu/wechat_tools` 项目描述，多条独立来源互相印证）：

| 节点 | 定位方式 |
| --- | --- |
| 微信主窗口 | `ClassName = 'mmui::XView'` |
| 会话列表 | 主窗口下 `ListControl`，`Name = "会话"` |
| 每个会话项 | `ListItemControl`，`ClassName = 'mmui::ChatSessionCell'` |
| 项的可读文本 | `Control.Name`，是一条拼接串 |

`Name` 串里同时含有联系人、未读条数、消息摘要、时间，社区代码的做法是正则拆分：

- 去掉前缀 `已置顶`；
- 匹配 `\d+条未读` 取出未读条数（超过 2 位按 `99+` 处理）；
- 从尾部匹配 `:` / `/` / `星期` 形态取出时间；
- 中间剩余部分为摘要，`[n条]` 形态是群消息的发送者前缀，需剥离；
- 免打扰会话在时间位出现 `消息免打扰`，可据此过滤。

**这正好一次覆盖了我们要的三件套**：发件人（会话名）、未读数、摘要——比 toast 方案信息更全，也不受"免打扰就不弹通知"的影响。

### 6.3 可访问性树是按需构建的

Qt / Chromium 都是"有人要才建树"：没有 UIA 客户端或读屏软件时，应用可能根本不构建可访问性树。社区给出的两个实操解法：

1. 先用 `inspect.exe`（Windows SDK 自带）连一次，确认树是否存在；
2. 若拿不到，**先启动 Windows「讲述人」再启动微信**，微信启动后即可关闭讲述人——社区反馈这样做能让微信构建可访问性树。

**待验证**：第二种做法是否在 4.2.0.53 上仍有效。这条必须实测，否则可能代码全对但读不到任何节点。

### 6.4 版本脆弱性

**已验证（社区）**：同一份代码在 4.1.2.17 上可用，但有用户在 4.1.4.17 上反馈定位失败，且用 `inspect.exe` 观察到顶层窗口类名显示为 `Qt51514QWindowIcon`——说明 Qt 顶层窗口的类名会随框架版本变化。

含义：`mmui::XView`、`mmui::ChatSessionCell` 这类**类名是内部实现细节，不是契约**，每次微信大版本都可能变。实现上必须：

- 把"类名 / 控件名"做成可配置的定位表，而不是硬编码；
- 定位失败时降级为"按 Name 模糊匹配 + 遍历子节点"的宽松策略；
- 失败要进日志并可被用户看到（仓库 §5「失败必须可见」），不能静默当作"没有新消息"。

### 6.5 硬限制

| 限制 | 说明 |
| --- | --- |
| 必须已登录且桌面已解锁 | 锁屏 / 未登录状态下读不到任何节点 |
| 微信窗口必须存活 | 可最小化，不能退出；退出后 HUD 无从感知（除非配合路径 A 或自行判断进程存活） |
| 轮询有成本 | 社区代码用 2 秒轮询全量遍历会话列表；树大时单次遍历可达数十毫秒，需要缓存节点、只读变化项 |
| 摘要是"列表里显示的那一行" | 长消息被截断；图片/表情/文件显示为占位文本 |
| 未读数可能滞后 | PC 端与手机端的已读状态同步有延迟，"未读"不等于"你没看过" |
| 版本一升级就可能失效 | 见 6.4 |

### 6.6 合规定位：技术可行 ≠ 协议允许

社区里有两类说法，必须分开看：

- 52pojie 作者自述「没做微信 DLL 侵入，没有封号的风险」；
- 另一篇掘金文章明确写「个人微信的第三方自动化违反《微信个人账号使用规范》，存在封号风险」。

按协议原文（见第 9 节）判断，**保守结论是后者**：《微信个人帐号使用规范》与许可协议都覆盖"自动化操作""访问、读取本软件及其组件、模块、数据"。UIA 不碰进程内存，这不改变"它是非官方自动化"的性质，只是**降低了被技术检测到的概率**，不等于合规。

因此本路径在文档与产品文案里都必须标注为**协议灰区**，并且默认关闭、由用户显式开启、附风险提示——不能宣传成"零风险"。

### 6.7 4.2.0.53 实测：UIA 读不到会话列表

**已验证（2026-11-20，微信已登录状态）**。登录态先用截图确认：窗口里会话列表与未读角标（10 / 3 条 / 2）都在，排除"停在二维码登录页"的假阴性。

| 取法 | 结果 |
| --- | --- |
| 顶层窗口 | 1 个，`class=Qt51514QWindowIcon`，`name=微信` |
| 控制视图（深度 4） | **8 个节点**：Window → Pane(`Weixin`) / Pane(`MMUIRenderSubWindowHW`) / TitleBar → 4 个按钮 |
| 原始视图（RawView） | 7 个后代，结构同上 |
| 对渲染子窗口 `MMUIRenderSubWindowHW` 用 `FromHandle` 取树 | 只有 1 个 Pane |
| 按类名找 `mmui::ChatSessionCell` / `mmui::XTableView` / `mmui::XView` / `mmui::MainWindow` | 全部 **0** |
| 全桌面 `List` 控件（过滤本进程） | **0** |
| 启动讲述人 + 注册表闸门 `RunningState=1` 后重启微信 | 仍 **8 个节点** |
| 用 `SPI_SETSCREENREADER` 直接伪造系统标志 | 调用返回成功，但读回仍为 0——**系统拒绝非读屏程序置位** |
| 权限级差（`TokenElevation`） | 微信与探针均为普通权限，**排除 UIPI 拦截** |

对照社区说法：4.1.x 上可读（`mmui::ChatSessionCell` 的 `Name` 含昵称/未读数/摘要），另有报告称 **4.1.13 起关闭无障碍接口**。本次在 4.2.0.53 上的观测支持后者。

**结论：路径 C 在 4.2.0.53 上不可用**，且不是"闸门没开"的低级问题——四种取法 + 讲述人 + 权限排查都排除了。

顺带确认：**QQ NT 的 UIA 同样读不到**（窗口 `Chrome_WidgetWin_1`，9 个后代节点、0 个 ListItem），所以"UIA 兜底 QQ"的方案也不成立。

后续若微信重新放开无障碍（`Weixin.dll` 里仍有 `accessibility` 字样，说明能力未被删干净），本节的检测代码可直接复用：`uiaprobe` 只需重跑，判断标准是"会话列表节点数 > 10 且能按到 `ChatSessionCell`"。

---

## 7. 微信 PC 端：本地库解密与 hook 生态

这一节的技术内容本身可用，但**结论是"不要碰"**——不是因为技术不可行，而是因为这条生态在 2025-10 到 2026-07 之间被腾讯用律师函 + DMCA 系统性清空，且触碰的是第 9 节的红线。

### 7.1 加密结构差异（3.9 vs 4.x）

| 版本 | 封装 | SQLCipher 参数 |
| --- | --- | --- |
| 3.9.x | WCDB | v3：PageSize 4096 / KDF 迭代 64000 / SHA-1 |
| 4.x | WCDB | **v4 默认参数**：4096 / 256000 / SHA-256；4.0 起改为「按时间分库 + 每个联系人独立表」 |

密钥每账号每设备不同。三条获取路径：内存基址+偏移表（需逐小版本维护）、内存特征搜索（20–30 ms）、注入 hook 取密钥函数（最易被检测）。

**关键变化**：微信 4.0.3.39 之后 dbkey 用完即从内存释放，传统内存搜索失效，只能 hook 数据库初始化——这也是 `DbkeyHook` 改为替换 `mmmojo_64.dll` 的原因。

### 7.2 工具链现状：已被清场

据子代理检索的仓库状态（截至 2026-11-18）：

| 项目 | 现状 |
| --- | --- |
| `sjzar/chatlog`（曾支持 4.0、带 HTTP API） | **2025-10-20 收到微信官方函件后移除全部代码与提交历史** |
| `xaoyaoo/PyWxDump` | **同日因律师函移除全部代码**（README 内附函件图） |
| `LC044/WeChatMsg`（留痕） | 源码整体移除，仅剩 `doc/` 与 README |
| `ylytdeng/wechat-decrypt`（曾 4k star） | **DMCA 下架**（2026-07-15 生效），一次处理 2,352 个 fork |
| `gzygood/DbkeyHook` | 仍在，仅声明支持 4.0.3.43 / 4.0.5.7 |
| `baimocn/mosu` | 2026-10 新建，0 star，未经检验 |

**这条事实比"有没有技术手段"更重要**：腾讯以 DMCA §1201（规避技术保护措施）主张，一次下架 2,352 个仓库。任何要公开发布的产品选这条路，等于主动把自己放进被投诉名单。

### 7.3 Hook / 注入框架：全部停在 3.x

| 框架 | 最高支持版本 | 状态 |
| --- | --- | --- |
| WeChatFerry（wcf） | 微信 3.9.12.51 | **仓库已 archived** |
| ComWeChatRobot | 3.7.0.30 | 更新止于 2022-11 |
| ntchat | 3.6.0.18 | 0.1.1 版本后基本停更 |

注入类方案唯一优势是事件级实时性（毫秒级），代价是必须匹配精确小版本、微信一升级即全废、且 4.x 已无公开可用框架。**把产品绑在停更的注入组件上，是最差的一种技术债。**

### 7.4 本节结论

- 技术上：4.x 仍"理论可行"，但工具链已被法律手段清空，维护成本与法律风险双高；
- 产品上：**不进入产品代码**，也不做"检测到外部工具"的适配（连适配对象都在消失）；
- 若用户自行拥有已导出的记录，只按第 9 节"低风险"条目处理：只读展示，不持久化、不索引。

---

## 8. QQ NT 端：插件生态、本地库与协议端

QQ 这边的情况和微信相反：**系统通知这条低风险路径是通的**（第 3 节实测），而"更好用"的协议端全部带封号风险。

### 8.1 先确认一件事：QQ 确实注册了系统通知

子代理的检索给出的是"未找到可靠来源证明 NTQQ 使用标准 Windows Toast"，反向线索是 2023 年一个 Microsoft Q&A 里用户报"NT 版 QQ 在通知设置里打不开"。

但**本机实测直接推翻了这条猜测**：

| 证据 | 结果 |
| --- | --- |
| toast 设置项 | `HKCU\...\Notifications\Settings\QQ` 存在 |
| 通知库 handler | `PrimaryId = 'QQ'`，`HandlerType = app:desktop`，`WNSId = NonImmersivePackage` |
| handler 创建时间 | 2026-10-04 |

一个应用只有在真正向通知平台注册/发送过 toast 时才会留下这两样东西。所以 **QQ NT 走系统通知通道这一点是成立的**，只是"是否每条消息都弹、能否被用户关掉"仍需实测。

这正是"桌面研究 + 本机核查"组合的价值：二手资料说"没有可靠来源"，本机数据说"有，而且是硬的"。

### 8.2 Electron 插件生态：祖师爷已归档，重心转向协议端

| 项目 | 定位与状态 |
| --- | --- |
| **LiteLoaderQQNT** | NTQQ 的插件加载器（改 `resources/app/package.json` 的 `main`，并要求绕过文件校验：`dbghelp.dll` 或 `QQNTFileVerifyPatch`）。**仓库已 archived**，最后 Release 1.4.1（2025-12-02），Telegram 群名已改为「【Archived】」。README 自述风险："QQ 安全中心可能会将其当作非法外挂工具并下线设备，还有可能封禁账号" |
| **NapCatQQ** | 活跃（2026-11 仍在推）。官方自述**不注入 Electron、不 hook IPC**，而是"主动调用 QQ Node 模块提供给客户端的接口"，可自行引导 QQ 启动；有 Shell / 一键版 / Framework / Docker 多种形态；**天生无头**。仍需一个真实 QQ 账号在线 |
| **LLBot（原 LLOneBot）** | 已改名迁仓。两种模式：①HOOK 有头（须由它拉起 QQ）②**纯协议无头（完整实现 NTQQ 协议，不依赖 QQ 客户端）**。对外提供 OneBot 11 / Satori / Milky |

NapCat 官方文档已不推荐 LiteLoader 路线（"自 QQ 9.9.19 后 LiteLoaderQQNT 维护欠缺，鼓励迁移到 Shell 版本"）。生态重心已从"QQ 插件"迁到"独立协议端"。

**共同点：都要求一个真实 QQ 账号登录在线，且都属外挂定性，存在封号/風控风险。**

### 8.3 本地消息库 nt_msg.db

- NTQQ 用 **SQLCipher 4** 加密，文件前有 **1024 字节自定义头**，需先剥离再解密；
- 密钥获取要么 hook `nt_sqlite3_key_v2`（Frida 脚本），要么用 IDA 附加到断点看参数——**都必须对 QQ 进程注入/调试**，属侵入式；
- 对应项目已迁到 `QQBackup/qq-win-db-key`，README 自述"可能破坏聊天记录或导致封号"，并建议优先用 QQ 自带的"导出消息记录(mht)"；
- 增量感知：schema 里有 `c2c_msg_table` / `group_msg_table` / `recent_contact_v3_table`，理论上可按 rowid 增量，但每次都要"注入取 key → 解密整库 → 查询"，链路重、延迟取决于轮询。**没有任何可靠来源表明能稳定做秒级感知**。

### 8.4 官方机器人：唯一合规，但覆盖不到"我的好友私聊"

- 场景只有三种：QQ 单聊 / 群聊 / 频道；事件为 `C2C_MESSAGE_CREATE`、`GROUP_AT_MESSAGE_CREATE`、`GROUP_MESSAGE_CREATE` 与频道消息；
- **边界**：只能收到"用户发给这个机器人"的消息。文档里"用户也可以直接跟机器人单独对话"指的是对机器人说话，**不是你本人账号与好友的聊天**；身份用 openid 隔离；
- 资质：个人主体可认证（可建 5 个机器人，进群上限 2000，**暂不支持公开使用**），企业主体可公开；提供 20 个内部体验号自测；
- 结论：可以拿来做"给自己发提醒"的通道，**不能拿来做"监听我的 QQ 消息"**。

### 8.5 旧版 QQ 9.x 生态：已基本死亡

| 项目 | 状态 |
| --- | --- |
| go-cqhttp | 实质停更（默认分支最后提交 2024-05-09） |
| mirai | 最后 push 2024-09-23，未归档但停更 |
| Lagrange.Core | 仍在推（2026-11），纯 C#，是 .NET 唯一原生协议选项；但需 NuGet 引用，**违反本项目零依赖约束**（除非 vendored），且协议登录封号风险同 NapCat |

### 8.6 本节结论

对 MirrorpondHUD：**QQ 走路径 A（读通知库）就够**，协议端/本地库不进产品代码。若用户自己已经在跑 NapCat 之类的工具，最多做"外部 OneBot 服务可用"的可选适配，且必须由用户显式填写地址、默认关闭。

---

## 9. 合规与风险边界

> 本节为检索核实，不构成法律意见；正式发布前建议由执业律师就"个人事务豁免"的具体适用出具意见。协议均为动态文档，引用前复核现行版本。

### 9.1 平台协议原文（关键条款）

**《腾讯微信软件许可及服务协议》**

| 条款 | 内容要点 |
| --- | --- |
| 8.2.1.2 | 禁止反向工程、反汇编、反编译 |
| 8.2.1.4 | 禁止复制、修改、挂接运行"本软件运行过程中释放到任何终端内存中的数据、客户端与服务器端的交互数据"；明确包含"使用插件、外挂或非经腾讯授权的第三方工具/服务接入" |
| 8.2.1.6 | 禁止"通过非腾讯开发、授权的第三方软件、插件、外挂、系统，登录或使用本软件及服务，**或者进行自动化操作**" |
| **8.2.1.7** | 禁止"自行或者授权他人、第三方软件或系统等对**本软件及其组件、模块、数据进行控制、访问、读取**或干扰，或者规避、破坏本软件设置的安全保护等技术措施" ← 命中所有"读微信"路径的核心条款 |
| 8.5.1 | 处罚：警告、限制功能、封禁直至注销、回收账号 |

**《QQ软件许可及服务协议》**

| 条款 | 内容要点 |
| --- | --- |
| 8.2.2(2)(4)(6)(7) | 反向工程；内存/交互数据复制挂接；非授权第三方软件登录；干扰组件模块数据 |
| 8.2.3(3)(5) | 禁止"通过非人工或非手动方式（外挂软件、程序等）"发送信息、登录、加好友 |
| **8.2.5(5)** | 禁止"未经腾讯授权使用任何第三方软件、插件、外挂、系统等**查看、获取**本软件和/或本服务中所包含的腾讯、腾讯合作伙伴或用户的任何相关信息、数据" ← QQ 侧最直接的一条 |

**《微信个人帐号使用规范》**：1.2.4–1.2.7 与协议同构，1.2.8 列举常见违规（抢红包插件、微信多开、皮肤修改、一键转发）；处理规则为警告、限制功能直至永久封号（永久限制登录不可解封）；4.1 未经其他用户明确同意复制、存储、使用或传输其数据；4.4 非法或不当获取用户个人信息。

### 9.2 法律层面

| 依据 | 与本项目的关系 |
| --- | --- |
| **《个人信息保护法》第 72 条** | "自然人因个人或者家庭事务处理个人信息的，不适用本法" ← **仅本机、本人账号、本人查看**的核心抗辩基础 |
| PIPL 第 13/14/17 条 | 一旦超出个人事务（上传、共享、多账号批量），需要合法性基础、充分知情的同意与告知 |
| PIPL 第 23 条 | 向第三方提供个人信息需单独同意；聊天内容含**对方**的个人信息 |
| PIPL 第 28 条 | 未直接列举"通信记录和内容"，但 GB/T 35273 将其列为个人敏感信息，实务应按高敏感处理 |
| 《数据安全法》第 32 条 | 收集数据不得窃取或以其他非法方式获取 |
| 《网络安全法》 | 2025-10-28 修正、2026-01-01 施行；条文序号发生位移，**引用必须核对现行文本**，不要沿用旧序号 |
| **《刑法》第 285 条第 2/3 款** | 非法获取计算机信息系统数据、非法控制计算机信息系统罪；提供侵入/非法控制程序工具罪 |
| 《刑法》第 253 条之一 | 侵犯公民个人信息罪（一旦涉及批量/对外提供） |

公开判例（**注意：均不是"解密本地数据库"这一争点**）：广州南沙"海贼王"微信外挂案（38 人，三罪并罚，主犯 10 年）、河南襄城微信机器人外挂案（破坏计算机信息系统罪，各 9 个月）、最高法指导性案例 194 号（侵犯公民个人信息）。**未检索到**以"破解客户端数据库加密"为直接争点的公开裁判文书——这不等于安全，只说明实务上更容易被评价为"采用其他技术手段获取计算机信息系统中存储的数据"（285 条 2 款）。

**分档结论**：

1. **本地只读、本人账号、仅本人可见、不传输、不批量** → 主要落入 PIPL 第 72 条"个人/家庭事务"，通常不构成"非法获取他人信息"；剩余风险是平台违约（封号）与对第三人隐私的注意义务。
2. **上传/云同步/共享** → 脱离第 72 条豁免，需合法性基础 + 告知；向第三方提供还需单独同意，否则构成侵权。
3. **批量抓取、代查他人、多账号** → 风险最高，可能触及刑事。

### 9.3 一个必须纠正的技术合规判断

调研初期有一个流传很广的说法：`userNotificationListener` 是 restricted capability、只有 Store 应用能申请。**这个说法不准确**。

按 2026-11 现行《App capability declarations》，`userNotificationListener` 列在**通用能力（general-use）**表，不在受限能力表。但它依然是**包清单能力**：未打包进程无处声明，且 `RequestAccessAsync` 属于依赖 `CoreWindow` 的 "Request 命名模式"方法，微软明示桌面应用普遍不支持；实测表现为抛 `COMException 0x80070490`，或 accessStatus 返回 Allowed 却取不到数据。

结论不变：**未打包 WPF exe 走不通**，能走通的只有"改 MSIX 打包并声明能力"。差别在于——这不是"申请权限"的问题，而是**产品形态**的问题。

### 9.4 唯一完全合规的替代通道（能力边界）

| 通道 | 门槛 | 覆盖范围 | 能否覆盖"个人号和好友私聊" |
| --- | --- | --- | --- |
| 企业微信「会话内容存档」 | 企业认证主体 + 开通付费功能 + 员工告知同意 + **客户同意** + 官方 SDK | 仅企业微信会话（内部成员、成员与微信客户） | **不能**（不管个人微信好友私聊） |
| 微信公众号 / 客服消息 | 已认证公众号/服务号 | 被动：用户先发消息，限时窗内回复 | **不能** |
| QQ 开放平台官方机器人 | 注册 + 主体认证 | 只能收到"发给机器人"的消息 | **不能**（无法读取用户与好友的既有私聊） |

三者都不是个人开发者的现实通道，也都覆盖不到个人号私聊。**所以"完全合规地拿到微信好友私聊提醒"这件事，本身不存在产品化路径**——这是一个必须写进结论的前提。

### 9.5 风险分级

**红线（不要碰）**

1. 注入/挂钩微信或 QQ 进程、读进程内存、DLL 注入、解密本地数据库 → 微信 8.2.1.2/8.2.1.4/8.2.1.7、QQ 8.2.2(4)/8.2.5(5)，严重时触 285 条。
2. 模拟点击/键鼠自动化、协议模拟登录 → 微信 8.2.1.6 明文禁止"自动化操作"。
3. 上传/云同步、代查他人、多账号批量、售卖。
4. 拿"开源""不联网""技术中立"当合法性依据——开源不免责，本地处理同样构成"处理个人信息"。

**灰区（技术可行，需严格限定）**

- 读 Windows 通知库（路径 A）：读的是**Windows 自己的通知平台数据**，不触碰微信/QQ 的进程与组件，因此不落入 8.2.1.7"对本软件及其组件、模块、数据"的字面范围；但通知正文属于**通信内容**，牵涉第三人个人信息，仍受 PIPL 与隐私义务约束。
- UI Automation 读会话列表（路径 C）：不碰内存，但属于"访问、读取本软件"+"自动化"，按协议原文仍属违规，只是难以被检测。

**低风险（可碰）**

- 用户用微信/QQ 自带功能导出后，由工具**只读**展示。
- 用户手动粘贴/确认后的一次性展示，不持久化、不索引。
- 与两家客户端无关的本地提醒。

### 9.6 免责声明的边界

免责声明**不能豁免违法或违约**，也对抗不了第三人的个人信息/隐私主张。它能做的只有两件事：补齐 PIPL 的告知—同意链条、限定双方责任。

恰当措辞应写明：仅在本机处理、不上传、不持久化、仅处理用户本人账号数据、用户确认属个人/家庭事务并已取得必要授权、可随时关闭、不提供代查他人功能。

不应出现："使用本工具的一切法律责任由用户承担""仅供学习研究""技术中立故免责"——这类表述在个人信息侵权与平台违约面前通常无效，反而可能被用作"明知"的证据。

---

## 10. 对 MirrorpondHUD 的落地建议

### 10.1 分层架构

推荐把「取消息」和「显示消息」彻底分开，这样才符合仓库既有的插件边界（`src/Plugins/<Name>` 是运行时 DLL 卡，跨边界只走 Contracts / UiKit）：

```
宿主 Core
  ├─ Contracts（新增，纯数据契约）
  │    IMessageSource { void Start(); void Stop(); event MessageArrived }
  │    MessageItem { Source, Sender, Unread, Preview, ArrivedAt, IsGroup }
  │    MessageSourceOptions { 轮询间隔, 是否含摘要, 来源开关 }
  ├─ WindowsNotificationSource（路径 A，P/Invoke winsqlite3）
  └─ UiaSessionListSource（路径 C，System.Windows.Automation）
        ↑ 两者都实现 IMessageSource，宿主持有，插件只消费
插件卡 MirrorpondHUD.Cards.Messages
  └─ 只做渲染：样式走 StyleSettings/ThemeResolver，不硬编码颜色
```

为什么把实现放宿主、不放插件：

1. UIA 依赖 WPF 框架里的 `UIAutomationClient`，插件卡不该各自引框架；
2. `winsqlite3` 属于系统互操作，与仓库现有 P/Invoke（DWM/DXGI/winmm）天然同层；
3. 数据源要能被"隐私开关"统一关闭，放宿主才好做一次性收口。

### 10.2 落地顺序（按"风险从低到高、验证成本从低到高"）

| 阶段 | 内容 | 理由 |
| --- | --- | --- |
| **M1** | 路径 A：`wpndatabase.db` 只读镜像 + winsqlite3，先只接 QQ | 读的是 Windows 自身通知平台数据，不触客户端；本机已验证可跑通；无协议灰区争议（仅剩 PIPL 第三人信息注意义务） |
| **M2** | ~~路径 C：UIA 读微信会话列表~~ **暂缓** | 4.2.0.53 已实测不可用（6.7），等微信放开无障碍再评估；代码骨架可先留，默认关闭 |
| **M3** | ~~UIA 作为 QQ 的兜底~~ **取消** | QQ 的 UIA 同样只有 9 个节点（6.7），兜底思路不成立 |
| **不做** | MSIX 打包（路径 B）、注入/hook、解密本地库、代发消息 | 分别破坏产品形态、触协议红线与刑事风险 |

### 10.3 必须遵守的仓库纪律

| 约束 | 落点 |
| --- | --- |
| 零第三方依赖 | `winsqlite3` 用 P/Invoke；UIA 走框架自带程序集；不引 NuGet |
| 失败必须可见 | 定位失败/读库失败/权限不足要进日志**并**反映到卡片可见状态，不能静默显示"无消息"（§5） |
| UI 令牌 | 卡片颜色/字号走 `StyleSettings` + `ThemeResolver`，禁止硬编码 |
| 提示 | 一律 `UiKit.HudDialog`，不用 `MessageBox` |
| 原生互操作 | 句柄/句柄释放走 `SafeRelease.Run`；轮询回调校验代次与 `_stop`，旧代晚归作废 |
| 文档同步 | 新增卡片要同步 `docs/README.md`、`docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md`、`docs/changelog/version-history-版本记录.md` |

### 10.4 必须呈现给用户的边界

卡片上不要给用户"能看所有消息"的错觉。明确告知：

- **只能提示"弹过系统通知"的消息**，免打扰、专注助手、已读的消息不会出现；
- **本轮没有未读数**：QQ toast 正文不含条数（3.6 已验证），UIA 那个更全的来源在 4.2 已被关掉（6.7）；
- **摘要是截断的**：`hint-maxLines="1"`，长消息只有一行；
- **微信本期不支持**：它不走系统通知、UIA 又读不到，功能上线时不能宣传"支持微信"；
- **QQ 若关闭了系统通知，路径 A 就失效**，而且**没有兜底**（UIA 也不通）；

### 10.5 建议不做的事

- 不要做"消息历史/全文检索"——那是记录层，需要解密本地库，直接踩红线；
- 不要做"点提醒跳转到会话"之外的任何写操作（自动回复、自动已读），协议层面无解释空间；
- 不要内置 `chatlog` / `NapCat` 之类的第三方项目，最多提供"检测到外部工具在跑"的适配口，责任边界留在用户侧。

---

## 11. 待验证清单

按"会不会推翻结论"排序。每条都给了可执行的测法，落地前必须跑完 P0。

### P0：决定方案是否成立（1–4 已于 2026-11-20 验证）

| # | 待验证 | 结果 |
| --- | --- | --- |
| 1 | 微信 4.2.0.53 的 UIA 控件树能否被"讲述人闸门"打开 | ❌ **否**。讲述人运行 + `RunningState=1` + 重启微信后仍只有 8 个节点；`SPI_SETSCREENREADER` 无法伪造（系统拒绝）。见 6.7 |
| 2 | `ChatSessionCell.Name` 在 4.2.x 的文本布局 | ⛔ **无法验证**——节点根本没出现，被 #1 阻断 |
| 3 | QQ toast 的 `Payload` 行序与字段 | ✅ **已验证**。`text[0]`=会话名、`text[1]`=摘要；`launch` 带 `peerUid`/`chatType`/`fuin`。见 3.6 |
| 4 | QQ 的 toast 里有没有未读数 | ✅ **没有**。正文只有两行文本，无条数字段 |
| 5 | 用户关闭 QQ 系统通知或会话免打扰时，通知库里还有没有 | ⏳ 待验（需在"总开关关闭""会话免打扰"两种状态下各发一条消息） |

### P0 补充（本轮新发现，需补测）

| # | 待验证 | 测法 |
| --- | --- | --- |
| 5a | 私聊与群聊的 `chatType` 取值、群聊 toast 是否带发送者前缀 | 分别让好友私聊、群内 @ 我，比对 `launch` 与 `text` 差异 |
| 5b | 连续多条消息是否合并成一条 toast | 连发 3 条，观察 `Notification` 是新增 3 行还是 1 行被覆盖（`Id` 冲突会 REPLACE） |
| 5c | 消息被消阅后 toast 是否立即消失 | 在微信/QQ 里点开会话，观察 `Notification` 行是否消失，决定增量游标能否只用 `Order` |

### P1：影响体验与鲁棒性

| # | 待验证 | 测法 |
| --- | --- | --- |
| 6 | 微信最小化 / 锁屏时 UIA 是否仍可读 | 最小化、锁屏、切换用户三种状态各测一次遍历结果 |
| 7 | 「微信在前台且正在看该会话时不推送」造成的漏报程度 | 前台/后台/最小化/锁屏四种状态各发一条，统计漏报率与"多条合并成一条"的频率 |
| 8 | 4.1.13 起是否关闭了无障碍接口 | 社区有两份互相矛盾的报告，必须在 4.2.0.53 上直接验：开闸后看节点数是否仍为 3 |
| 9 | 微信是否存在"使用系统通知"开关（若有，路径 A 对微信也可用） | 微信设置 → 消息通知 逐项检查；同时在开启后重查注册表与通知库 |
| 10 | 轮询成本实测量 | 复制 db+WAL 的耗时（本机 WAL 可达 2 MB）、UIA 全量遍历耗时（毫秒级采样取 P50/P95） |

### P2：长期维护

| # | 待验证 | 测法 |
| --- | --- | --- |
| 11 | 通知库 schema 随 Windows 累积更新是否变化 | 每次系统大版本后核对 `Notification` 列是否新增；解析一律按列名取，不按位置 |
| 12 | 微信类名漂移周期 | 观察 1–2 个微信小版本，记录 `mmui::` 类名是否变化，决定是否需要"定位表 + 宽松回退" |
| 13 | 多用户 / RDP 会话 | 多用户同时登录时通知库是每配置一份，需确认取哪个用户的 `%LOCALAPPDATA%` |

---

## 12. 来源

> 检索时间 2026-11-18。协议与官方文档会改版，引用前复核现行版本。

### Windows 通知平台

1. [Notification listener（Microsoft Learn）](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/notification-listener)
2. [App capability declarations（Microsoft Learn）](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations)
3. [uap3:Capability 架构（Microsoft Learn）](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap3-capability)
4. [WinRT APIs not supported in desktop apps（Microsoft Learn）](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/winrt-api-desktop-app-support)
5. [WindowsAppSDK #6172：未打包应用订阅 UserNotificationListener 抛 0x80070490](https://github.com/microsoft/WindowsAppSDK/issues/6172)
6. [Forwarding Desktop Notifications to Pushover：sparse MSIX 实操与"未打包拿不到数据"](https://blog.iany.me/2026/09/forwarding-desktop-notifications-to-pushover/)
7. [Windows Notification Forensics: The wpndatabase.db Guide](https://www.windowsnotificationparser.com/en/blog/windows-notification-forensics-guide)
8. [wpndatabase.db Location and Acquisition](https://www.windowsnotificationparser.com/en/blog/wpndatabase-location-acquisition)
9. [wpndatabase.db Tables and Columns Explained](https://www.windowsnotificationparser.com/en/blog/wpndatabase-schema-tables-explained)
10. [Windows 10 Notification Database（inc0x0, 2018）](https://inc0x0.com/2018/10/windows-10-notification-database/)

### 微信：UI Automation

11. [Windows11 微信 PC 4.1.X 版整合 uiautomation 并弹窗提醒（52pojie）](https://www.52pojie.cn/thread-2072706-1-1.html)
12. [微信电脑版 4.1.X 获取未读消息（SegmentFault）](https://segmentfault.com/a/1190000047251654)
13. [用 Python + UI Automation 读写微信 PC 版：实现与踩坑（掘金, 2026-10）](https://juejin.cn/post/7697087660391186442)
14. [zddiao-max/wechat-message-notifier（4.x，读会话列表取联系人/摘要/未读）](https://github.com/zddiao-max/wechat-message-notifier)
15. [ByteTu/wechat_tools（4.x，UIA 消息监控）](https://github.com/ByteTu/wechat_tools)
16. [bj-wang-wei/wechat-pc-auto（纯 UIA，发送工具）](https://github.com/bj-wang-wei/wechat-pc-auto)
17. [pywechat #256：讲述人闸门的注册表解法](https://github.com/Hello-Mr-Crab/pywechat/issues/256)
18. [wechat-automation-api #2：讲述人绕过讨论](https://github.com/LAVARONG/wechat-automation-api/issues/2)
19. [wxauto v3.9 文档（3.9 时代能力）](https://docs.wxauto.org/v3.9/docs/class/WeChat.html)

### 微信：本地库解密与 hook（仅作事实记录，不建议采用）

20. [sjzar/chatlog：收函后移除代码](https://github.com/sjzar/chatlog)
21. [xaoyaoo/PyWxDump：收函后移除代码](https://github.com/xaoyaoo/PyWxDump)
22. [LC044/WeChatMsg：源码移除](https://github.com/LC044/WeChatMsg)
23. [腾讯 DMCA 通知（2026-07-13，wechat-3）](https://github.com/github/dmca/blob/master/2026/07/2026-07-13-wechat-3.md)
24. [gzygood/DbkeyHook](https://github.com/gzygood/DbkeyHook)
25. [baimocn/mosu](https://github.com/baimocn/mosu)
26. [微信本地库加密参数与演化（sarv.blog）](https://sarv.blog/posts/chatlog/)
27. [lich0821/WeChatFerry（已归档，最高 3.9.12.51）](https://github.com/lich0821/WeChatFerry)
28. [ljc545w/ComWeChatRobot](https://github.com/ljc545w/ComWeChatRobot)
29. [billyplus/ntchat](https://github.com/billyplus/ntchat)

### QQ NT

30. [LiteLoaderQQNT（已归档）](https://github.com/LiteLoaderQQNT/LiteLoaderQQNT)
31. [LiteLoaderQQNT 安装说明](https://liteloaderqqnt.github.io/guide/install.html)
32. [NapCatQQ 介绍](https://napcat.napneko.icu/guide/napcat.html)
33. [NapCat Framework 模式（含"不再推荐 LiteLoader"）](https://napneko.pages.dev/guide/boot/Framework)
34. [LLBot / LuckyLilliaBot（HOOK 与纯协议两种模式）](https://luckylillia.com/guide/introduction)
35. [NTQQ 数据库解密教程（标注 9.9.32-51246 已验证）](https://qqbackup.github.io/QQDecrypt/decrypt/NTQQ%20(Windows).html)
36. [QQBackup/qq-win-db-key](https://github.com/QQBackup/qq-win-db-key)
37. [QQ 机器人官方文档](https://bot.q.qq.com/wiki/)
38. [QQ 机器人消息事件概览](https://bot.q.qq.com/wiki/develop/api-v2/server-inter/message/overview.html)
39. [Mrs4s/go-cqhttp（停更）](https://github.com/Mrs4s/go-cqhttp)
40. [mamoe/mirai（停更）](https://github.com/mamoe/mirai)
41. [LagrangeDev/Lagrange.Core（纯 C# 协议实现）](https://github.com/LagrangeDev/Lagrange.Core)

### 合规

42. [腾讯微信软件许可及服务协议](https://weixin.qq.com/agreement/service_agreement)
43. [微信个人帐号使用规范](https://weixin.qq.com/agreement/personal_account)
44. [QQ 软件许可及服务协议](https://ti.qq.com/agreement/)
45. [个人信息保护法（网信办）](https://www.cac.gov.cn/2021-08/20/c_1631050028355286.htm)
46. [数据安全法（中国人大网）](http://www.npc.gov.cn/npc/c2/c30834/202106/t20210610_311888.html)
47. [企业微信会话内容存档（概述）](https://developer.work.weixin.qq.com/document/path/91360)
48. [企业微信获取会话内容](https://developer.work.weixin.qq.com/document/path/91774)
49. [南沙"海贼王"微信外挂案（央视网）](https://news.cctv.com/2021/04/04/ARTI7x1qptiLYLy6IUUs3wd4210404.shtml)
50. [襄城微信外挂案（山东法院网转载）](https://www.sdcourt.gov.cn/lylzqfy/403506/mtjj8017/9034572/index.html)

---

## 附：本机实测环境与原始数据

| 项 | 值 |
| --- | --- |
| 系统 | Windows 11 |
| 微信 | 4.2.0.53（`C:\Program Files\Tencent\Weixin\4.2.0.53`） |
| QQ | NTQQ（`C:\Program Files\Tencent\QQNT`） |
| 通知库 | `%LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db`（1 MB，WAL 70 KB→2.1 MB 增长） |
| 通知库活跃行数 | 5 |
| toast 注册项总数 | 56（含 `QQ`，无微信） |
| winsqlite3 | `C:\Windows\System32\winsqlite3.dll`，1.18 MB，导出 `sqlite3_open_v2` 等 |
| UIA 验证 | `net8.0-windows` + `UseWPF=true` 最小工程，编译 0 警告，运行时 `RootElement` 非空、枚举到 13 个 ListItem |
