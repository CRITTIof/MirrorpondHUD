# 安装器设计（I.5 / F1.2）

> 状态：已实现（C++ 原生引导器在 `installer/`，设计即实现口径）。
> 版本：2.52.0 / 分支 feature/ui-experience。
> 对应 `docs/Prompt.md` F.1、I.5；任务包 J5。

## 0. 结论摘要

| 项 | 决定 |
| --- | --- |
| 安装形态 | framework-dependent 为主路径；self-contained ZIP 为运行时不可用时的回退 |
| 引导器 | 纯 Win32 C++（Unicode，静态 CRT），单文件 `MirrorpondHUD-Setup.exe`，内嵌 payload ZIP |
| 程序目录 | `%LocalAppData%\Programs\MirrorpondHUD`（每用户，不提权） |
| 数据目录 | `%LocalAppData%\MirrorpondHUD`（卸载保留） |
| 提权范围 | 只有 .NET 8 Desktop Runtime 安装走 `runas`；应用安装本体永不提权 |
| 运行时校验 | 版本固定 HTTPS 源 + 内置真实 SHA256；拒绝任意 URL |
| 卸载 | 从 `%TEMP%` 副本运行，删程序目录/快捷方式/注册项，保留数据目录 |
| 签名 | 开发期复用 `sign.ps1` 自签；公开前购买 OV/EV 证书 |

**为什么 persistent 目录不再放 exe 同目录**：安装版 exe 位于 `%LocalAppData%\Programs`，该目录对当前用户可写，
若沿用“exe 同目录优先”的便携逻辑，`settings.json` / `mirrorpond.log` 会落进安装目录，卸载时被整目录删除。
安装器写入 `installed.marker`，`ConfigStore` 与 `Log` 见到标记就固定走数据目录；没有标记的便携版行为逐字节不变。

## 1. 安装形态

### 1.1 保留 publish.bat 的四套产物

`publish.bat` 继续产出：

| 产物 | 运行时 | 用途 |
| --- | --- | --- |
| `publish\x64\MirrorpondHUD.exe` | 自带 | 便携/无 .NET 场景 |
| `publish\arm64\MirrorpondHUD.exe` | 自带 | 同上（ARM64） |
| `publish\x64-requires-dotnet\MirrorpondHUD.exe` | 依赖 .NET 8 Desktop Runtime | 安装器 payload 来源 |
| `publish\arm64-requires-dotnet\MirrorpondHUD.exe` | 依赖 .NET 8 Desktop Runtime | 同上（ARM64，本轮安装器只发 x64） |

本轮安装器只处理 x64（与 `publish.bat` 默认推荐一致）。ARM64 安装包待运行时下载 URL/RID 分支补齐后再开，
不在本轮伪装成“已支持”。

### 1.2 安装器怎么拿到 payload

`installer/build.ps1` 执行：

```
dotnet publish MirrorpondHUD.csproj -c Release -r win-x64 --self-contained false \
  -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o installer/build/payload
Compress-Archive -> installer/build/payload.zip
rc.exe -> payload.zip 作为 RCDATA 编进 MirrorpondHUD-Setup.exe
```

payload 目录除 `MirrorpondHUD.exe` 外还含 `plugins/cards/<id>/`（9 张内置卡的 DLL + manifest），
这一点必须以 ZIP 整体保留，不能只塞单 exe——内置卡是宿主启动后从 `<exe>/plugins/cards` 加载的运行时插件。

### 1.3 回退包的命名契约

安装器在自身同目录查找自带运行时的回退包：

```
MirrorpondHUD-*-selfcontained.zip
```

发布时把 `publish\x64\` 打包成 `MirrorpondHUD-2.52.0-selfcontained.zip` 与该 Setup.exe 并列即可，
无需改安装器。也可用 `--self-contained <zip>` 显式指定。

## 2. 目录布局

### 2.1 程序目录：`%LocalAppData%\Programs\MirrorpondHUD`

```
MirrorpondHUD.exe          # framework-dependent 单文件（或 self-contained 回退）
plugins\cards\<id>\       # 9 张内置卡（payload 的一部分）
uninstall.exe              # 安装器自身副本，卸载入口
installed.marker           # 安装形态标记（见 2.4）
```

**为什么不用 `%ProgramFiles%\MirrorpondHUD`：**

1. Program Files 的写入需要管理员。应用要写 `installed.marker` 之外的运行时文件吗？不需要；
   但升级、快捷方式修复、插件影子复制都要求安装目录可写，提权安装会让“应用本体每用户安装”这条边界失效。
2. 提权安装 → 卸载也要提权 → 每用户注册项/快捷方式归属混乱（HKCU 与 HKLM 混用）。
3. Program Files 对当前用户默认只读，Window 的“程序兼容性助手”文件/注册表虚拟化会把写入重定向到
   `%LocalAppData%\VirtualStore`，产生“配置到底写哪了”的不可诊断状态。
4. `%LocalAppData%\Programs` 是 Windows 对“当前用户安装”的既有约定（VS Code、Chrome 用户级安装同款），
   不需要任何 ACL 改动，也不触发 UAC。
5. 多用户机器上每个账户独立安装/卸载，互不影响；代价是每用户一份（framework-dependent 单文件约
   十余 MB，可接受）。

### 2.2 数据目录：`%LocalAppData%\MirrorpondHUD`

```
settings.json / settings.json.bak
layouts.json / layouts.json.bak
cards\<cardId>\...            # CardStateStore（卡片私有状态）
plugins\cards\<id>\          # 用户自装插件（内置卡不在数据目录）
plugin-cache\                 # 插件影子副本，启动时清理
mirrorpond.log (+ .1/.2/.3)   # 应用日志
install.log                   # 安装/卸载日志（保留到下次安装追加）
```

与程序目录分离的唯一目的：**卸载丢程序、不丢配置**。数据目录不参与安装器清理，卸载流程只字不提它。

### 2.3 文件归属表

| 路径 | 写入方 | 卸载时 |
| --- | --- | --- |
| 程序目录下所有文件（含 uninstall.exe） | 安装器 | 删除（从 TEMP 副本删） |
| `installed.marker` | 安装器 | 删除（随程序目录） |
| 数据目录 `settings.json` / `layouts.json` / `cards\` | 应用 | 保留 |
| 数据目录 `plugins\cards\` | 用户 / 安装器迁移 | 保留 |
| 数据目录 `mirrorpond.log` / `install.log` | 应用 / 安装器 | 保留 |
| 开始菜单、桌面快捷方式 | 安装器 | 删除 |
| `HKCU\...\Uninstall\MirrorpondHUD` | 安装器 | 删除 |

### 2.4 installed.marker 契约

安装器在解压 payload 后写入 `<installDir>\installed.marker`（UTF-8，无 BOM）：

```text
# MirrorpondHUD 安装标记：存在即表示“安装版”，数据/日志固定 %LocalAppData%\MirrorpondHUD。
# 删除本文件会让程序按便携版处理（数据回到 exe 同目录）。
version=2.52.0
flavor=framework-dependent
installed_at=2026-12-13T16:41:05+08:00
install_dir=C:\Users\<user>\AppData\Local\Programs\MirrorpondHUD
```

消费方（本批修改）：

- `src/Core/ConfigStore.cs`：`Path` 在覆盖目录与缓存之后、便携探测之前判断 marker，
  命中则固定 `%LocalAppData%\MirrorpondHUD\settings.json`。`layouts.json` 与 `cards\`
  都以 `settings.json` 所在目录为基准（`CardLayoutStore`、`CardStateStore`），因此自动跟随。
- `src/Contracts/Core/Log.cs`：`ResolvePath` 命中 marker 时跳过“exe 同目录”这一步，
  直接走 `%LocalAppData%\MirrorpondHUD\mirrorpond.log`。

两处都只做“文件存在性”判断，不解析内容；marker 损坏/空文件也按安装版处理（宁可数据进数据目录，
也不要在安装目录里生出第二份配置）。`MIRRORPONDHUD_LOG` 与 `--selftest --isolated` 的目录覆盖
优先级仍高于 marker。

## 3. 五种运行时时序

运行时检测口径（任一命中即视为“已装 8.x”）：

1. 注册表 `HKLM\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App`
   下的值名（`8.0.34` 等）以 `8.` 开头且数据非 0；
2. `%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\8.*` 目录存在。

只认 x64 共享框架（安装器只发 x64）。**不要求精确小版本**：8.0.x 任一补丁都接受，
避免“用户装了 8.0.35 但安装器只认 8.0.34”这类假缺失。

| # | 时序 | 触发/检测 | 用户可见文案（UI 与日志同源） | 退出码 | 回退路径 |
| --- | --- | --- | --- | --- | --- |
| A | 运行时已装 | 检测命中，取到版本号 | “已检测到 .NET 8 桌面运行时 8.0.34，继续安装。” | 0 | 无需回退；直接装 framework-dependent payload |
| B | 缺失，可提权并安装成功 | 检测未命中；同目录/下载拿到安装包；UAC 通过；安装器退出码 0 或 3010；装后复检命中 | “正在安装 .NET 8 桌面运行时（需要管理员授权）…”→“运行时安装完成。” | 0 | 无；3010 记为“需重启”警告，复检通过即继续 |
| C | 缺失，无管理员/用户拒绝 UAC | `ShellExecuteEx(runas)` 失败且 `GetLastError()==1223`，或运行时安装器返回 1602/1603 | “未获得管理员授权，无法安装 .NET 运行时。” + 回退/失败结论 | 0（回退成功）或 8（无回退） | 有 `MirrorpondHUD-*-selfcontained.zip` → 静默改装箱内自带运行时版本，UI 明说“已改用自带运行时版本”；无 → 失败并给便携版下载地址 |
| D | 离线（无法下载） | WinHTTP 连接/发送/接收失败，或代理不可用 | “无法连接下载服务器（错误码 N）。可把 windowsdesktop-runtime-8.0.34-win-x64.exe 放到安装包同目录后重试。” | 8（无回退）/ 0（同目录离线包或 SC 回退成功） | ① 同目录固定版本离线包（哈希必须等于内置值）② self-contained ZIP ③ 失败给便携地址 |
| E | 下载成功但 SHA256 不符 | 边下边算，落盘后比对内置哈希 | “运行时安装包校验失败（SHA256 不匹配），已删除下载文件，本次安装中止。” | 7 | 删除坏文件（绝不留着被误用）；若能找到同目录离线包/SC 包则回退，否则失败并提示手动放置官方安装包 |

**失败绝不静默继续**：任何一条回退都在 UI 与 `install.log` 里留一条 `result=fallback` 记录，
说明“为什么回退、回退成了什么”。没有回退就返回非 0 并给出下一步（便携版地址、手动放离线包）。

### 3.1 运行时安装细节

- 进程：`ShellExecuteExW`，`lpVerb=L"runas"`，参数 `/install /quiet /norestart`，`SEE_MASK_NOCLOSEPROCESS`。
- 等待：最长 15 分钟；超时记 ERROR，不杀死对方进程（半装的运行时会自己失败回滚），返回失败并进入回退。
- 退出码：`0` 与 `3010`（需要重启）视为成功；`1602` 用户取消、`1603` 致命错误、`1618` 另一安装进行中、
  `1619` 安装包无法打开，均按失败处理并把数字写进日志与 UI。
- 安装后**必须复检**检测口径；复检失败即使安装器返回 0 也算失败（避免“安装器说成功但运行时不可用”）。
- 下载文件在安装结束后删除；校验失败立即删除。

### 3.2 .NET 8 生命周期说明

本轮写这份设计时 8.0 已过支持期（2026-11-10 EOL），2.52.0 仍按 Prompt 要求装 8.x。
固定版本 `8.0.34` 是**最后一个 8.0 补丁**，因此这是一个可长期复现的固定目标；升级到 .NET 10
需要改 `src/version.h` 的 URL/SHA256（或 `build.ps1 -RuntimeUrl/-RuntimeSha256`）并重跑 3 种时序，
不在本轮伪造“已支持 10”。

## 4. 运行时来源与校验

### 4.1 三条来源，优先级固定

1. `--runtime <exe>`：显式指定（自动化/内网分发）。不校验内置哈希，但要过 PE 头检查；
   若同时给了 `--runtime-sha256`，必须匹配。计算出的 SHA256 写进日志便于事后核对。
2. 安装包同目录 `windowsdesktop-runtime-*-win-x64.exe`（自动发现）：**必须**匹配内置 SHA256，
   不匹配则 `WARN` 跳过并继续尝试下载（避免拿错版本硬装）。
3. 固定 HTTPS 下载：编译期常量 `MIRRORPOND_RUNTIME_URL`，无任何 `--url` 参数——**安装器不接受任意 URL**。

固定值（真实值，实测）：

```
版本   : 8.0.34（= release-metadata 8.0 的 latest-runtime）
URL    : https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.34/windowsdesktop-runtime-8.0.34-win-x64.exe
SHA256 : 37aa8a02acc1973ddd7e3de993a02007ccef26b48fa35b09d087fa8ab4602795
SHA512 : e5d9049668425fdf88029005b33b563cd4793d5afc6841c9b9e1622119a06466536a60cb09708e0b6d58457c1c0c49ac415decba47ec7a06ebdf828aff903f62
```

ARM64（本轮不发布安装器，仅登记官方元数据，供后续分支使用；未在本机下载，因此只有 SHA512，
没有本地算出的 SHA256——不要把那串 SHA512 当 SHA256 用）：

```
URL    : https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.34/windowsdesktop-runtime-8.0.34-win-arm64.exe
SHA512 : 7ac7224c9ab6a22f2bb0087379f5c5ef0a5a0ea01a637c042c687da46563c289bbc74c52261ae7b200f9ca4000a2fba497c35e5061255656246e5c64105830c3
SHA256 : 未计算（后续做 ARM64 安装器时下载该文件后本地计算，再写进 version.h）
```

**如何跟随 .NET 补丁更新**（刻意不做运行期元数据抓取）：

1. 从 <https://builds.dotnet.microsoft.com/dotnet/release-metadata/8.0/releases.json> 取
   `latest-runtime` 与对应 `windowsdesktop-runtime-<版本>-win-x64.exe` 的 `hash`（SHA512）；
2. 下载该 exe，本地计算 SHA256，并用 SHA512 交叉核对文件身份；
3. 改 `installer/src/version.h` 的 `MIRRORPOND_RUNTIME_VERSION / _URL / _SHA256` 三个常量
   （或打包时 `build.ps1 -RuntimeVersion/-RuntimeUrl/-RuntimeSha256` 覆盖，只影响本次构建）；
4. 重跑 §11.1 的安装/校验失败/回退三条路径。

**为什么不在安装时去读 releases.json 再信它给的 URL**：那等于让“网络上的 JSON”决定安装器下载并
提权执行哪个二进制，是典型的远程任意代码执行面；也违背 Prompt 0.10“安装器只允许固定 HTTPS 源”。
硬编码常量 + 每次发版人工核对，代价是一次人工更新，收益是安装包的下载目标不可被中间人或服务端篡改。

SHA256 由下载后本地计算，并与 Microsoft `release-metadata/8.0/releases.json` 里同文件的 SHA512
交叉核对一致（SHA512 匹配 → 文件身份可信 → 本地 SHA256 即真实值）。`build.ps1 -RuntimeSha256`
可在打包时覆盖（写进生成的 `version.generated.h`），但源码里的默认值必须是可用的真实值。

### 4.2 下载实现

- WinHTTP，`WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY` 打开会话，`WINHTTP_OPTION_REDIRECT_POLICY_ALWAYS` 跟随重定向（只允许 HTTPS/HTTP 重定向到最终 CDN）。
- 系统代理：`WinHttpGetIEProxyConfigForCurrentUser` 读当前用户 IE/WinHTTP 配置
  → 静态代理走 `WINHTTP_OPTION_PROXY`；自动检测走 `AUTOPROXY_AUTO_DETECT`；
  PAC 脚本走 `WinHttpGetProxyForUrl`；直连则不动。日志只记“static/auto/pac/direct”，不记代理地址。
- 边读边写边算 SHA256（单遍，BCrypt），下载完成比对；不匹配 → 删除 + 退出码 7。
- 下载目标 `%TEMP%\MirrorpondHUD-Setup\<pid>\windowsdesktop-runtime.exe`，安装结束删除整个临时目录。
- 支持取消：每个 64KB 块检查取消标志，取消则删除半成品并退出码 6。

### 4.3 离线形态

运维把**固定版本**的 `windowsdesktop-runtime-8.0.34-win-x64.exe` 与 Setup.exe 放同一目录即可：
安装器先查本地、哈希命中就不联网。若内网用的是别的补丁版本，打包时用
`build.ps1 -RuntimeSha256 <该文件的 sha256> -RuntimeUrl <内网固定地址>` 重新出安装器，
而不是允许运行期随意填 URL。

## 5. UAC 边界

- 安装器自身清单 `requestedExecutionLevel level="asInvoker"`：**应用安装全程不提权**。
- 唯一提权点：`windowsdesktop-runtime-*.exe /install`，由 `runas` 触发系统 UAC，用户可见、可拒绝。
- 拒绝 UAC 不是错误弹窗循环：只尝试一次，转回退（self-contained）或明确失败。**不静默重试、不绕过**。
- 不做“安装器整体提权”：那会把程序目录推到 Program Files、把 HKCU 注册项写到管理员账户下，
  与“每用户安装、卸载不提权”矛盾。
- 提权进程的返回值全部记录（PID/退出码/耗时），用户拒绝时日志写 `code=1223 result=denied`。

## 6. 安装流程与失败矩阵

```
解析参数 → 打开日志 → 解析目录
  → 检查目录可写 / 应用是否在运行
  → 检测运行时（或显式 self-contained）
  → [需要时] 准备运行时（本地 → 下载 → 校验 → UAC 安装 → 复检）
      └ 失败 → 找 self-contained ZIP → 有则改装箱内版本，无则失败退出
  → 解压 payload 到程序目录（tar.exe -xf）
  → 清理旧的内置卡目录（builtin.*，保留用户卡）
  → 写 installed.marker
  → 复制自身为 uninstall.exe
  → 创建开始菜单/桌面快捷方式
  → 写 HKCU 卸载注册项（EstimatedSize 用程序目录实际字节数）
  → 迁移便携数据（skip-existing）
  → 完成（默认启动应用）
```

失败矩阵（退出码定义见 §12）：

| 失败点 | 退出码 | 现场处理 | 用户看到 |
| --- | --- | --- | --- |
| 参数非法 | 2 | 打印用法 | 用法说明 |
| 目录不可写 / 创建失败 | 5 | 回滚已建目录（尽力） | “无法写入安装目录 …，请换一个目录或检查权限。” |
| 应用正在运行（exe 被占用） | 9 | 不动任何文件 | “请先退出 MirrorpondHUD 再安装。” |
| 运行时不可用且无回退 | 8 | 删除临时文件 | 失败原因 + 便携版地址 |
| 运行时 SHA256 不符 | 7 | 删除下载文件 | 校验失败文案 |
| payload 解压失败（tar 缺失/非 0） | 4 | 保留临时 zip 路径进日志 | “安装包解压失败（tar 退出码 N）。” |
| 快捷方式/注册表失败 | 0 + WARN | 继续安装 | “已安装，但创建快捷方式/卸载项失败（详见日志）。” |
| 迁移失败 | 0 + WARN | 跳过该项继续 | “部分便携数据未能迁移（详见日志），不影响使用。” |
| 启动失败 | 10 | 已安装 | “安装完成，但启动失败，请双击快捷方式。” |

## 7. 便携版迁移

源 = **Setup.exe 所在目录**（用户把安装器放进便携版目录里运行即可）。目标 = 数据目录。
只在 `源 != 数据目录` 时执行；逐项处理，单项失败不中断安装。

| 源 | 目标 | 规则 | 冲突 |
| --- | --- | --- | --- |
| `settings.json` | `<data>\settings.json` | 复制 | 目标已存在 → 保留目标，记 `skipped-existing` |
| `layouts.json` | `<data>\layouts.json` | 复制 | 同上 |
| `cards\**` | `<data>\cards\**` | 递归复制 | 逐文件 skip-existing；不删目标多余文件 |
| `plugins\cards\<id>\` | `<data>\plugins\cards\<id>\` | 只复制目录；`builtin.*` 跳过（安装包自带） | 目标同名目录存在 → 整目录跳过 |

为什么这样定：

- **不覆盖**是唯一安全策略：安装器无法判断“目标里的新版”和“源里的旧版”谁更该留；
  用户手动复制即可覆盖。
- 内置卡（`builtin.*`）不迁移：它们随 payload 进程序目录，复制到数据目录会变成
  “插件 id 重复”被 `CardPluginLoader` 拒绝加载（见 `CardPluginLoader.LoadAll` 的重复判定）。
- 插件迁到数据目录而不是程序目录：程序目录卸载即删，用户自装插件不该被卸载带走。
- 失败可见：每个失败项写 `WARN step=migrate`，UI 汇总“迁移 N 项，失败 M 项（详见日志）”。

## 8. 卸载

- 入口：`installer HKCU ...\Uninstall\MirrorpondHUD` 的 `UninstallString` → `<installDir>\uninstall.exe --uninstall`。
- `uninstall.exe` 是安装器自身的副本（含 payload，因此多占一份安装包体积；换取“卸载不依赖外部文件”）。
- **从临时副本运行**：进程无法删除自己所在目录里的 exe。`--uninstall` 先把自己复制到
  `%TEMP%\MirrorpondHUD-Setup\<pid>\MirrorpondHUD-Uninstall.exe`，用 `--uninstall-run --dir <installDir>`
  启动子进程并等待，父进程最后删临时副本。这样安装目录可以整棵删除。
- 顺序：查占用 → 删快捷方式 → 删注册项 → 删程序目录 → 写日志。数据目录不动。
- 程序在运行时：`CreateFile(GENERIC_WRITE, share=0)` 探测被占用 → 退出码 9、UI 提示先退出应用，
  不做强杀（用户可能正有未保存的状态）。
- 部分文件删不掉（杀软/权限）：退出码 5，日志列出首个失败路径，UI 提示重启后手动删除该目录。
- 卸载后残留：数据目录（配置/日志/用户插件）、桌面/开始菜单若用户自己另建的快捷方式。

注册项（`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\MirrorpondHUD`）：

| 值 | 内容 |
| --- | --- |
| DisplayName | `MirrorpondHUD 镜潭一览` |
| DisplayVersion | `<Version>`（来自 Directory.Build.props） |
| Publisher | `CRITTIof` |
| DisplayIcon | `<installDir>\MirrorpondHUD.exe,0` |
| InstallLocation | `<installDir>` |
| UninstallString | `"<installDir>\uninstall.exe" --uninstall` |
| QuietUninstallString | `"<installDir>\uninstall.exe" --uninstall --silent` |
| EstimatedSize | 程序目录字节数 / 1024（DWORD，KB） |
| NoModify / NoRepair | 1（没有修复/修改入口，避免“应用更改”点了没反应） |

## 9. 日志

- 路径：`<dataDir>\install.log`（默认 `%LocalAppData%\MirrorpondHUD\install.log`），
  `--log <path>` 可覆盖（测试用）。
- 追加写、UTF-8 无 BOM、`\r\n`、每条立即落盘（安装器写入量小，宁可慢也不丢）。
- 字段固定：`时间 [级别] step=<步骤> result=<start|ok|skip|fallback|fail|info> code=<数字> detail=<说明>`。
- 级别：`INFO/WARN/ERROR`。失败必写 ERROR（或 WARN + 明确回退），并在 UI 同步。
- 脱敏：不记代理地址、不记用户口令、不记完整 URL 查询串；只记固定 URL 的文件名。
- 日志本身打不开时退回 `%TEMP%\MirrorpondHUD-Setup\install.log`；两处都失败也必须继续安装并在 UI 提示。

示例：

```text
2026-12-13 16:41:02.113 [INFO] step=start result=info code=0 detail=MirrorpondHUD 2.52.0 / --silent --dir .tmp\install-test
2026-12-13 16:41:02.145 [INFO] step=detect-runtime result=ok code=0 detail=已装 8.0.21 (registry)
2026-12-13 16:41:02.161 [INFO] step=payload result=ok code=0 detail=embedded payload 41 文件
2026-12-13 16:41:03.902 [INFO] step=extract result=ok code=0 detail=tar exit=0
2026-12-13 16:41:03.980 [INFO] step=shortcut result=ok code=0 detail=开始菜单
2026-12-13 16:41:04.001 [WARN] step=migrate result=skip code=0 detail=settings.json 已存在，保留目标
2026-12-13 16:41:04.055 [INFO] step=done result=ok code=0 detail=安装完成
```

## 10. 代码签名与 SmartScreen

- 开发期：复用仓库根 `sign.ps1`（自签证书 `CN=CRITTIof`，装到 `CurrentUser\Root/TrustedPublisher`），
  `build.ps1 -Sign` 对生成的 Setup.exe 调它。自签只对本机/信任该证书的机器有效，**不消除 SmartScreen 警告**。
- 公开前：购买 OV 或 EV 代码签名证书（EV 立即获得较高信誉；OV 需累积下载量）。
  必须用 SHA256 + RFC3161 时间戳（`signtool sign /fd SHA256 /tr <ts> /td SHA256`），
  证书过期后旧版本仍有效。
- 签名对象：`MirrorpondHUD-Setup.exe`、`MirrorpondHUD.exe`、`uninstall.exe`（后者是前者副本，签一次即可
  但复制后签名仍有效，因为是同一份字节）。
- SmartScreen：新证书/低下载量仍会警告，提示“更多信息 → 仍要运行”；这不是缺陷，是信誉过程。
  文档明说，不让用户以为“安装器坏了”。
- 安装器不联网校验签名（离线可用），依赖 Windows 自身的 Authenticode 校验与用户信任链。

## 11. 验证与验收

### 11.1 本机实跑结果（2026-12-13，全部在 `.tmp` 下，未触碰真实用户数据）

| 项 | 命令摘要 | 结果 |
| --- | --- | --- |
| 构建 | `installer\build.ps1`（dotnet publish + rc/cl/link） | exit 0，产物 19.0 MB，内嵌 payload.zip 18.7 MB |
| 帮助 | `--help` | exit 0，1589 字节中文用法 |
| 主路径（运行时已装） | `--silent --dir .tmp\install-fd --no-launch --no-shortcut` | exit 0；检测到“已装 .NET 桌面运行时 8.0.31（dir）”；释放内嵌 payload 19,584,699 字节；`tar exit=0`；marker `flavor=framework-dependent` |
| 显式自带运行时 | `--self-contained installer\build\payload.zip` | exit 0；marker `flavor=self-contained`；程序目录 64 MB |
| 覆盖安装 | 同目录原地再装一次 | exit 0；旧内置卡目录按 `builtin.*` 清理后重铺 |
| 便携迁移 | setup 同目录放 settings.json/layouts.json/cards/plugins | 日志“迁移 4 项，跳过 0 项，失败 0 项”，嵌套目录与插件均复制 |
| 迁移冲突 | 改源 settings.json 后重装 | 日志“迁移 0 项，跳过 4 项”，目标文件保持原内容 |
| 卸载 | `--uninstall --silent --dir … --data-dir …` | exit 0；程序目录消失，数据目录（settings/layouts/cards/plugins/install.log）完整保留；`installer-tmp` 空壳已清 |
| SHA256 不符 | `--force-runtime-install --runtime <exe> --runtime-sha256 000…0` | exit 7；`ERROR step=runtime-sha256` 记录期望值/实际值；未产生安装文件 |
| 运行时失败回退 | 同上 + 同目录 `MirrorpondHUD-*-selfcontained.zip` | exit 0；日志 `runtime-fallback result=ok 改用同目录自带运行时安装包`；marker `flavor=self-contained` |
| C# 契约侧 | `dotnet build -c Release` / `--selftest --isolated` | 0 警告 0 错误；自检 `失败项: 0`（日志 `bin/Release/mirrorpond.log`） |

**本机沙箱限制（不是产品缺陷，但意味着下列项“未验证”，不写“已验证”）**：
本会话里从工作区编译出的 exe 对工作区外路径写入一律 `ERROR_ACCESS_DENIED`，`HKCU` 写同样被拒
（安装日志确实出现 `[WARN] step=registry result=skip …（拒绝访问。（5））`，退出码仍 0，符合“失败可见但不阻断”）。
因此以下只能靠普通桌面会话/VM 复核：

- 默认 `%LocalAppData%\Programs\MirrorpondHUD` 与 `%LocalAppData%\MirrorpondHUD` 的实际落盘；
- HKCU 卸载注册项与开始菜单/桌面快捷方式的真实创建（代码路径 `RegCreateKeyExW`/`IShellLinkW`，本机被拒）；
- 安装版 `ConfigStore`/`Log` 的 marker 分支在真实 `%LocalAppData%` 下的写入（代码已随 `dotnet build` 编译，自检 0）；
- 真实 UAC 弹窗与拒绝、真实 HTTPS 下载（本轮用已装运行时/本地 ZIP 走通流程，下载分支未联网跑）；
- 安装窗口视觉（`--ui-preview` 可人工看；本会话截图被阻塞，未截图）。

### 11.2 干净无 .NET 的 Win10/11（本机无法完成，需 VM）

准备：VM 快照（Win10 22H2 x64 与 Win11 23H2+ 各一），确认 `dotnet --list-runtimes` 无
`Microsoft.WindowsDesktop.App 8.x`，删除 `%ProgramFiles%\dotnet`，断网/联网各一轮。

| 步骤 | 期望 |
| --- | --- |
| 1. 断网，双击 Setup | UI 明确“无法连接下载服务器”，若旁边放了离线运行时/SC 包则装成功；否则失败并给便携地址 |
| 2. 联网（或放离线包），双击 Setup → UAC | 运行时装完自动继续，应用启动 |
| 3. UAC 点“否” | 不循环弹窗；有 SC 包则改装箱内版本，无则失败并给便携版 |
| 4. 装完看“应用和功能” | 出现 MirrorpondHUD，版本/大小正确，可卸载 |
| 5. 卸载 | 程序目录/快捷方式/注册项消失；`%LocalAppData%\MirrorpondHUD` 保留 |
| 6. 卸载后重装 | 旧设置直接生效（数据目录还在） |
| 7. 查看 `install.log` | 每步有 result/code；UAC 拒绝有 code=1223 |

已知无法在本机完成的部分：真实无 .NET + 真实 UAC 交互 + SmartScreen 提示 + Win10 1803 以下无 tar 的场景。
这些只能靠 VM 与发布前手动验收；本轮不写“已验证”。

### 11.3 边界

- Windows 10 1803 之前没有 `tar.exe`：安装器明确报“缺少 tar.exe（需要 Win10 1803+）”，退出码 4。
  项目本身要求 Win10 19041+，不是实际负担。
- ARM64 安装包：未提供（publish 产物仍在），见 §1.1。
- 无 .NET 且无网络的机器：只能靠离线运行时包或 self-contained ZIP，安装器不会自行“发明”运行时。

## 12. 退出码

| 码 | 含义 |
| --- | --- |
| 0 | 成功（可能带 WARN：快捷方式/注册表/迁移/启动失败的单点警告） |
| 1 | 一般失败（未归类的 I/O 错误） |
| 2 | 参数错误（未知参数/缺值） |
| 3 | 运行时缺失且没有可用回退（保留） |
| 4 | 安装包解压失败（tar 缺失或非 0） |
| 5 | 文件/目录写入失败（权限、占用、磁盘满） |
| 6 | 用户取消 |
| 7 | SHA256 校验失败 |
| 8 | 运行时安装失败/被拒绝且无回退 |
| 9 | 应用正在运行，文件被占用 |
| 10 | 已安装但启动失败 |

`--silent` 下错误只进日志与标准错误（有控制台时），不弹窗——CI 与批处理靠退出码判断。

## 13. 未做 / 后续

- ARM64 安装器分支（URL/RID/payload 三处都要参数化）。
- 增量更新/自动更新：本轮只做“装/覆盖装/卸载”，不含自更新器。
- 安装器 UI 的键盘 Tab 顺序与高对比度主题未做专项验收（白底黑按钮 + 单一主按钮，风险低）。
- 卸载时可选“同时删除用户数据”复选框：本轮明确不做（Prompt 要求卸载保留数据）。
- 签名采购、SmartScreen 信誉积累、干净机验证属于发布流程，不在本轮代码交付内。
