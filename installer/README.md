# MirrorpondHUD 安装器（installer/）

纯 Win32 C++（Unicode）实现的单文件安装器，产出 `MirrorpondHUD-Setup.exe`：

- 主路径：framework-dependent 应用 + 需要 .NET 8 桌面运行时；缺运行时先装运行时（UAC 只用于这一步）。
- 回退：运行时装不上/用户拒绝 UAC 时，用安装包旁的自带运行时 ZIP（`MirrorpondHUD-*-selfcontained.zip`）。
- 每用户安装到 `%LocalAppData%\Programs\MirrorpondHUD`，数据留在 `%LocalAppData%\MirrorpondHUD`；卸载不删数据。
- 不引入 WiX / NuGet / 第三方库；解压用系统自带 `%SystemRoot%\System32\tar.exe`。

设计（五种运行时时序、退出码、注册表值、迁移规则、签名与验证步骤）见
[`docs/design/installer-安装器设计.md`](../docs/design/installer-安装器设计.md)。

## 构建

前置：VS2022 BuildTools（含 C++ 工具链）、.NET SDK 8.0.4xx、PowerShell 5.1+。

```bat
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1
```

产物：`installer\build\MirrorpondHUD-Setup.exe`（内嵌 `payload.zip`）。

常用参数：

| 参数 | 作用 |
| --- | --- |
| `-SkipAppPublish` | 复用上次 `dotnet publish` 的 payload，只重编 C++（改安装器时快很多） |
| `-RuntimeVersion` / `-RuntimeUrl` / `-RuntimeSha256` | 覆盖内嵌的 .NET 运行时来源（默认取 `src/version.h`） |
| `-Sign` | 构建后调用仓库根 `sign.ps1` 自签 |
| `-Configuration` | 传给 `dotnet publish`，默认 `Release` |

## 命令行

```text
--silent                 静默安装（无窗口，结果看退出码与日志）
--dir <路径>             安装目录
--data-dir <路径>        数据目录（测试隔离）
--no-launch              安装后不启动应用
--no-shortcut            不创建开始菜单/桌面快捷方式
--no-registry            不写 HKCU 卸载项（测试隔离）
--runtime <exe>          指定本地 .NET 桌面运行时安装包
--runtime-sha256 <hex>   强校验本地运行时安装包
--self-contained <zip>   指定自带运行时应用 ZIP
--force-runtime-install  跳过“已安装”判断，强制走运行时准备（测试用）
--uninstall              卸载（保留用户数据）
--log <路径>             指定日志路径
--ui-preview             只显示安装窗口，不做改动
--help / --version
```

退出码：`0` 成功、`1` 一般失败、`2` 参数错误、`3` 缺运行时且无回退、`4` 解压失败、
`5` 写入失败、`6` 取消、`7` SHA256 校验失败、`8` 运行时安装失败、`9` 应用在运行、`10` 启动失败。

## 自测（不要碰真实 %LocalAppData%）

```bat
set SETUP=%CD%\installer\build\MirrorpondHUD-Setup.exe

%SETUP% --help

%SETUP% --silent --dir .tmp\install-test --data-dir .tmp\install-data --no-launch --no-shortcut --no-registry --self-contained installer\build\payload.zip
echo EXIT=%ERRORLEVEL%

%SETUP% --silent --uninstall --dir .tmp\install-test --data-dir .tmp\install-data --no-registry
echo EXIT=%ERRORLEVEL%
```

- `--self-contained` 指向构建出的 `payload.zip` 可以跳过“检查/安装 .NET 运行时”，让安装/卸载/迁移
  逻辑在没有运行时改动的机器上也能完整自测。
- 测试安装目录必须在 `.tmp` 下，并显式传 `--data-dir`，否则会在真实
  `%LocalAppData%\MirrorpondHUD` 里写日志与数据。
- 运行时下载/提权安装路径无法在无干净 Win10/11 虚拟机上完整验证，见设计文档 §11「验证与验收」。

## 验证状态（2026-12-13）

已实跑（全部落 `.tmp`）：构建 19.0 MB / `--help` / framework-dependent 主路径（检测到 8.0.31）/
显式 `--self-contained` / 覆盖安装 / 便携迁移（4 项）/ 迁移跳过（4 项）/ 静默卸载（程序目录消失、数据保留）/
SHA256 不符（exit 7）/ 运行时失败回退自带运行时 ZIP（exit 0）以及 `dotnet build` + `--selftest --isolated`（0 失败）。

未验证（本机沙箱对工作区外写入与 HKCU 写入一律拒绝，不是代码缺陷）：默认
`%LocalAppData%` 两个目录的真实落盘、卸载注册项与快捷方式创建、真实 UAC 交互、真实 HTTPS 下载、
安装窗口截图（可用 `--ui-preview` 人工查看）。

## 目录结构

```text
installer/
  src/
    main.cpp        参数解析、分发、进度/取消通道
    setup.cpp       安装/卸载/迁移/快捷方式/注册表的主流程
    runtime.cpp     .NET 桌面运行时检测、下载+校验、提权安装
    payload.cpp     内嵌 ZIP 落盘 + tar.exe 解压
    ui.cpp          白底黑字安装窗口（自绘按钮与进度条）
    log.cpp         安装日志（UTF-8，追加写）
    util.cpp        Win32 包装（进程、哈希、目录、路径）
    version.h       版本与运行时来源默认值（构建时被生成的覆盖）
  resources.rc      图标（版本信息资源由 build.ps1 生成到 build/generated/）
  installer.manifest  asInvoker + DPI 感知 + Win10/11
  build.ps1         构建脚本
```
