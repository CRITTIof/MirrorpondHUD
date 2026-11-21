<h1 align="center">MirrorpondHUD · 镜潭一览</h1>

<p align="center">
  <b>Windows 桌面卡片叠层：系统数据、时钟、按键、命令行、媒体、歌词、游戏账号，各一张独立小窗，默认鼠标穿透。</b><br>
  <sub>Always-on-top desktop cards with live stats, a clock, keystrokes, a terminal, media, lyrics and game account profiles.</sub>
</p>

<p align="center">
  <img alt="platform" src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white">
  <img alt="dotnet" src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white">
  <img alt="arch" src="https://img.shields.io/badge/arch-x64%20%7C%20ARM64-555">
  <img alt="ui" src="https://img.shields.io/badge/UI-WPF-2C8EBB">
  <img alt="license" src="https://img.shields.io/badge/license-Apache_2.0-3DA639">
</p>

<p align="center">
  <img src="docs/assets/overlay.png" width="580" alt="卡片效果">
</p>

## 功能

- **卡片化**：信息与文本 / 数据仪表 / 命令行 / 媒体 / 歌词 / 游戏账号 / AI 对话 / 文件中转站 / 音频可视化，九种卡片可增删、排序、常驻或绑定热键。
- **实时数据**：CPU / GPU / 内存 / 磁盘 / 网络 / 分区 / 时间 / 运行时长，PDH 采样，独立线程。
- **模板内容**：`{cpu:0.0}%`、`{net_down}`、`{cpu_icon}` 等占位符，支持 .NET 格式串。
- **外观**：主题令牌、外观包、字体 / 描边 / 圆角 / 投影 / 毛玻璃 / 卡片动效 / 粒子聚字；边缘条可选出场擦入。
- **布局快照**：保存卡片顺序 / 常驻 / 热键 / 间距，恢复时不复制内容或账号凭据。
- **插件化**：内置卡也是运行时 DLL 插件；每张卡有独立版本（从 `1.0.0` 开始），manifest 的 `appVersion` 记录匹配的宿主版本。
- **单文件**：一个 exe + `plugins/cards/`，发布页只提供依赖 .NET 8 桌面运行时的版本。

## 九张卡片

| 卡片 | 内容 |
| --- | --- |
| 信息与文本 | 系统信息 / 时钟 / 按键 / 任意文本，四种预设共用占位符 |
| 数据仪表 | CPU / 内存 / GPU / 磁盘；进度条 / 圆环 / 紧凑圆环 × 直角 / 圆角 / 分段 9 种组合，可选数据项 |
| 命令行 | 每张卡独立工具、目录与超时；内部小面板各自滚动 |
| 媒体 | 图片 / GIF / 视频，系统解码失败自动改用 ffmpeg |
| 歌词 | SMTC 当前播放；本地 LRC / LRCLIB；B 站 BV/链接、字幕（需登录 SESSDATA）或匿名 BGM；播放暂停在设置内 |
| 游戏账号 | 只读展示方舟 / 终末地 / 鸣潮 / 原神 / 星铁 / 绝区零；游戏与数据项可选、紧凑圆环 / 圆环 / 进度条；扫码或网页登录后从剪贴板导入 |
| AI 对话 | OpenAI 兼容接口，每张卡独立地址 / 模型 / Key（DPAPI） |
| 文件中转站 | 拖入 / 复制 / 移动 / 批量移除，递归文件夹 |
| 音频可视化 | WASAPI 系统音频回环；柱状 / 波形 / 环形三模式，精简频率/灵敏度/平滑/峰值设置 |

## 快速开始

到 [Releases](https://github.com/CRITTIof/MirrorpondHUD/releases) 下载最新版，先安装
[.NET 8 桌面运行时](https://dotnet.microsoft.com/download/dotnet/8.0)，再解压运行：

| 文件 | 适用 |
| --- | --- |
| `MirrorpondHUD-x64-requires-dotnet.zip` | 普通电脑（x64） |
| `MirrorpondHUD-arm64-requires-dotnet.zip` | Windows on ARM |

从源码运行：

```bat
git clone https://github.com/CRITTIof/MirrorpondHUD.git
cd MirrorpondHUD
run.bat
```

配置与日志在 `bin\Release\settings.json`、`bin\Release\mirrorpond.log`。

## 快捷键

| 操作 | 默认 |
| --- | --- |
| 打开设置 | `F10` |
| 锁定 / 解锁鼠标穿透 | `F8` |
| 命令行卡片 | `F9`（每张卡可改） |
| 显示 / 隐藏全部 | 未设置（托盘菜单） |
| AI 对话切换单次 / 轮询 | `Ctrl+Alt+Shift+M` |

所有热键留空 = 不启用；**无修饰键**的热键被占用时会改注册 `Ctrl+Alt+原键`，带修饰键的组合不做兜底（只提示本次未生效）。

## 配置

`settings.json` 当前 `SchemaVersion=7`，保存时保留 `.bak`，损坏时另存 `.broken-时间戳`。
`Cards` 顺序即叠层顺序；`Extras.command` / `Extras.media` / `Extras.lyrics` / `Extras.account` / `Extras.data` 属于各自卡片。
外观（`Style`）是全局的；卡片只负责内容与位置。

## 编译与发布

需要 .NET 8 SDK：

```bat
dotnet build MirrorpondHUD.csproj -c Release
run.bat        :: 编译并运行
build.bat      :: 只编译
publish.bat    :: 生成四个单文件包（x64 / ARM64 × 自带 / 依赖运行时）
```

完整插件开发见 [卡片插件指南](docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md)，文档索引见 [docs/README.md](docs/README.md)。

## 已知限制

- 开发阶段以最终效果优先，不保留旧版配置兼容；2.14.7 起只保留 v6→v7 迁移。
- 视频子窗口无法画在分层窗口内，视频区域不支持卡片内拖动 / 点击。
- 需要输入或点击的卡片（AI / 命令行 / 中转站 / 按钮）不穿透，会挡住桌面点击。
- AI 上下文只在内存，重启 / 隐藏即清空；回答为非流式。
- 毛玻璃默认关闭，详见 [毛玻璃实现](docs/research/glass-implementations-毛玻璃实现取舍.md)。
- 歌词粒子聚字与 SMTC 兜底时钟在部分播放器上无法感知 seek。

## English

MirrorpondHUD is a Windows 10/11 WPF desktop-card overlay: eight card types, live hardware stats, a terminal,
media, synced lyrics, an Arknights profile and always-on-top stacking. Download the `*-requires-dotnet.zip`
for your architecture and install the .NET 8 Desktop Runtime first. Build with `run.bat` / `publish.bat`.
Docs: [docs/README.md](docs/README.md).

## License

Apache License 2.0，见 [LICENSE](LICENSE) 与 [NOTICE](NOTICE)；第三方字体许可见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
