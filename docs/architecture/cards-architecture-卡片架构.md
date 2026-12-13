# 卡片模块化：现在的实现

> 目标：把「桌面信息叠层」做成一组**可添加、可删除、可排序**的卡片。
> **2.16.0 起，9 张内置卡片本身就是 DLL 插件**（`src/Plugins/<Name>/`，manifest id `builtin.*`）；宿主程序集里
> 没有任何具体卡片实现，只保留加载器 / 注册表 / 契约 / 共享控件。用户插件与内置插件走同一条加载路径。

## 0. 2.16.0 架构速览

| 层 | 位置 | 职责 |
|---|---|---|
| 插件契约 | `src/Contracts/Cards/` | `ICardModule` / `IRichCardModule` / `CardModuleBase` / `RichCardModuleBase` / 设置区块契约 / `ICardHost` / `CardHostServices.cs`（通用宿主服务） |
| 通用配置 / 工具 | `src/Contracts/Core/` | `Settings`（通用配置）、`Json` / `Log` / `AsyncProcess`（public 供插件使用）、`SecretStore`（DPAPI，插件与宿主共用） |
| 共享控件 | `src/UiKit/` | `CardButton` / `CardList` / `CardStatus` / `CardHeader` / `CardInput` / `CardTextBox` / `CardDropOverlay` / `CliUi` / 表单控件 `CardFormControls.cs` / 图标字体 `CardIcon` + `LucideIcons`（Lucide ISC）/ 数据展示控件 `CardDataControls.cs`（2.17.0）/ 图表 / 树 / 时间线 `CardChartControls.cs` + `CardTreeTimeline.cs`（2.18.0）/ 浮层与交互 `CardOverlayControls.cs`（2.19.0）/ 媒体控件 `Media/CardMediaView.cs` + `Media/MediaSettings.cs` |
| 内置卡片 | `src/Plugins/{InfoText,Data,Command,Chat,Media,DropStation,Lyrics,Account,AudioVisualizer}/` | 9 张内置卡，各含 `plugin.csproj` + `manifest.json`（id `builtin.*`、`apiVersion=2`），编成 `MirrorpondHUD.Cards.*.dll` |
| 宿主 | `src/App.xaml.cs`、`src/Cards/`、`src/Ui/`、`src/Core/`、`src/Metrics/`、`src/Text/` | 加载器 / 注册表 / 配置模型、叠层窗口与设置页、采样 / 模板等宿主服务；不含具体卡片 |
| 发布 | `MirrorpondHUD.csproj` | 构建 9 个插件工程并复制到 `<exe>/plugins/cards/builtin.*/`；single-file publish 同样复制 |

宿主侧与「具体卡片」解耦的关键契约：

- **`ICardHost`**：状态目录 / 重画 / 布局 / `bool SaveSettings()` / `ICardShellService Shell`；
- **`ICardMetricsHost`**：2.49.1 新增的可选能力，富内容卡读取宿主当前 `MetricsSnapshot`；截图 / 预览拿不到时回落 `CardRenderContext.Snapshot`；
- **`CardHostServices.cs`**：`ICardShellService`（剪贴板 / 图标 / 拖出 / 打开 / 定位）、`ICardEditorCommit`、
  `ICardScreenshotProvider`、`ICardPresetSource` + `CardPreset`、`ICardRuntimeSettingsMerge`、`ICardSelfTest`；
- 宿主实现：`src/Ui/CardShellService.cs`；`CardEditor` / `SettingsWindow` / `Screenshots` 分别通过上述契约与插件交互。

> 注：本文 §1–§9 的其余内容（布局、富内容、热键、生命周期、CLI 面板等）大多仍是现行实现；与 2.16.0 冲突的
> 路径 / 类型以本节为准，下文已同步关键条目。

## 1. 文件结构

| 文件 | 职责 |
| --- | --- |
| `src/Contracts/Cards/CardModule.cs` | `ICardModule` 接口、`CardRenderContext`、`CardModuleBase` 默认实现、`ICardDefaultProvider`（2.29.0 默认卡能力） |
| `src/Contracts/Cards/RichCard.cs` | `IRichCardModule` / `RichCardModuleBase`：返回任意 WPF 内容的卡片契约（含 `NeedsMouseInput`） |
| `src/Cards/CardRegistry.cs` | 反射扫描宿主程序集（2.16.0 起为空）+ 合并运行时插件模块，按 `Order` 排序；`ClearExternal()` 供退出 |
| `src/Cards/CardModel.cs` | 卡片列表的创建、补全、校验、名称去重；默认卡由 `ICardDefaultProvider` 收集，宿主不再写死 Kind |
| `src/Contracts/Cards/CardSettingsModule.cs` | 卡片自己的契约：`ICardSettingsModule`、`ICardEditorSection`、`ICardSettingsValidator`、`ICardSummary`、`ICardStyleAware`（旧 `ICardLegacyAlias` 已于 2.14.7 删除） |
| `src/Plugins/InfoText/InfoTextCard.cs` | 信息与文本卡：系统信息 / 时钟 / 按键 / 文本四个预设；实现 `ICardPresetSource` / `ICardSelfTest`（旧 Kind 别名 2.14.7 已删除） |
| `src/Plugins/Command/CommandCard.cs` / `CommandCardEditor.cs` | 命令行卡（富内容面板，见 §9）与它自己的设置区块；设置存在 `CardSettings.Extras.command` |
| `src/Plugins/Media/MediaCard.cs` / `MediaCardSettingsView.xaml(.cs)` | 媒体卡：图片 / 动图 / 视频；文件与缩放参数在 `Extras.media`，内容控件用 UiKit 的 `CardMediaView` |
| `src/Plugins/Chat/ChatCard.cs` / `ChatCardSettingsView.xaml(.cs)` | AI 对话卡；接口 / 模型 / Key 在 `Extras.chat`，设置区块由模块自己提供（`ChatSettings` 在插件工程里） |
| `src/Contracts/Cards/CardHost.cs` | 每卡宿主服务 `ICardHost`（状态目录、重画 / 布局、`SaveSettings()`、`Shell`）；2.16.0 新增宿主服务契约见 `CardHostServices.cs`；`ICardHostAware` 已于 2.29.0 删除 |
| `src/Core/CardStateStore.cs` | 每卡状态文件：`<settings.json 目录>\cards\<Id>\`，临时文件 + 替换的原子写，卡片 Id / 文件名都做路径校验 |
| `src/Ui/GlassBackdrops.cs` | 毛玻璃实现选择：`GlassPolicy`（纯决策）+ `IGlassBackdrop` + 系统亚克力 / 桌面亚克力两块底板（v2.8.1） |
| `src/UiKit/CliUi.cs` | CLI 面板公共件：面板骨架 `CliPanelView`、内部小面板 `CliEntryPanel`、卡片风格滑块 `CliScrollBars`、取色 `CardPalette` |
| `src/Plugins/DropStation/DropStationCard.cs` | 文件中转站：拖入列表、引用 / 复制、状态持久化、设置区块（v2.11.0）；用 `ICardHost.Shell` 做剪贴板 / 图标 / 拖出 |
| `src/Contracts/Core/SecretStore.cs` | 敏感字符串加密：Windows DPAPI（当前用户），settings.json 里只落 `dpapi:…`；2.16.0 起插件与宿主共用 |
| `src/UiKit/CardButton.cs` | 卡片里的按钮：三种语气 + 三态模板，颜色跟随卡片外观 |
| `src/UiKit/CardTextBox.cs` | 卡片里的输入框：底色 / 光标 / 选区跟着卡片文字色 |
| `src/UiKit/CardIcon.cs` | 2.21.0 Lucide 图标控件；`LucideIcons` 码位 / 查询表在 Contracts，字体资源 `assets/icons/Lucide.ttf`（ISC） |
| `src/UiKit/CardDataControls.cs` | 2.17.0 数据展示控件：`CardTable`（虚拟化 / 排序 / 选中）、`CardBadge` / `CardTag` / `CardMetricTile`、`CardGauge` / `CardProgressRing`；均实现 `ApplyStyle` |
| `src/UiKit/CardChartControls.cs` | 2.18.0 图表：`CardSparkline` / `CardLineChart` / `CardBarChart` + `CardChartSeries`；自绘、空数据安全 |
| `src/UiKit/CardTreeTimeline.cs` | 2.18.0 层级与时间线：`CardTree` / `CardTreeItem`、`CardTimeline` / `CardTimelineItem`；主题化、虚拟化、空态 |
| `src/UiKit/CardOverlayControls.cs` | 2.19.0 浮层与交互：`CardModal` / `CardDialog` / `CardPopover` / `CardTooltip` / `CardContextMenu` / `CardToast`；配合 `ICardActivation` + `NeedsMouseInput` |
| `src/UiKit/Media/CardMediaView.cs` | 图片 / 动图 / 视频控件（2.16.0 从宿主 MediaView 迁入 UiKit）：卡片内容的实际绘制者（文件名 + 进度条 + 圆角） |
| `src/UiKit/Media/GifAnimator.cs` | 动图按帧播放（GDI+ 取帧 + `DispatcherTimer`） |
| `src/UiKit/Media/VideoWindow.cs` | 视频子窗口：分层窗口画不出 `MediaElement`，视频单独开窗贴在卡片上 |
| `src/UiKit/Media/Decoders.cs` | 解码器探测：自定义路径 → PATH → 常见安装目录，找 ffmpeg / mpv / VLC |
| `src/UiKit/Media/FfmpegPlayer.cs` | 外部 ffmpeg 解码：原始 BGRA 帧管道、进度、循环、变速、图片兜底 |
| `src/UiKit/Media/WaveOutPlayer.cs` | winmm waveOut 播放 ffmpeg 的 PCM 音频（暂停 / 继续 / 音量） |
| `src/Ui/OverlayController.cs` | 每张卡片一个窗口，负责生命周期编排、显示 / 隐藏、热键、命令行、富内容 |
| `src/Ui/CardSlot.cs` | 单张卡片的运行时模型（配置 / 模块 / 窗口 / 富内容 / 签名）与 `CardHost` |
| `src/Ui/CardLayoutCoordinator.cs` | 垂直堆叠、左右对齐、窗口高度变化合并与延迟布局 |
| `src/Ui/OverlayIntro.cs` | 启动动画：欢迎语 / 内容逐字、停留、擦除、回到实时刷新 |
| `src/Ui/HotkeyRouter.cs` | 全局热键 / 卡片呼出 / 卡片通用动作的注册、回退与分发 |
| `src/Ui/TrayController.cs` | 托盘图标、菜单动作、命令热键同步、位置日志与启动气泡 |
| `src/Ui/CommandModeController.cs` | 快捷命令行会话：交互卡进入 / 退出、激活回调、键盘抑制 |
| `src/Ui/CardEditor.cs` | 设置页「内容」里的通用卡片设置卡：通用字段 + `ICardPresetSource` 预设 + `ICardEditorSection` 区块 + `ICardEditorCommit` 草稿提交；不再认识具体卡片类型 |

## 2. 卡片接口

```csharp
public interface ICardModule
{
    string Kind { get; }            // 配置里的 Kind，稳定标识
    string DisplayName { get; }     // 设置页显示名
    string Icon { get; }            // Lucide 图标字符（见 Core.Icons）
    string DefaultContent { get; }  // 内容模板为空时的默认值
    bool SupportsContent { get; }
    bool IsInteractive { get; }     // 独占键盘（命令行）
    bool DefaultResident { get; }
    string DefaultHotkey { get; }
    int Order { get; }              // 「添加卡片」菜单顺序
    string Render(CardRenderContext context);
}
```

`CardRenderContext` 持有本次采样的 `Settings`、`MetricsSnapshot`、`KeyHistory` 和当前 `CardSettings`；
变量表按需构建一次，卡片拿到的都是同一帧的数据。

新增一个**文字卡插件**（工程放 `src/Plugins/<Name>/`，加 `manifest.json` 与 `apiVersion=2`）：

```csharp
public sealed class WeatherCard : CardModuleBase
{
    public override string Kind { get { return "weather"; } }
    public override string DisplayName { get { return "天气"; } }
    public override string Icon { get { return Icons.Web; } }
    public override string DefaultContent { get { return "{weather_temp}℃ {weather_text}"; } }
    public override int Order { get { return 20; } }

    public override string Render(CardRenderContext context)
    {
        return context.RenderOrDefault(DefaultContent);
    }
}
```

新增一个**富内容卡插件**（图片、动图、视频、以后的自定义面板；工程同样放 `src/Plugins/<Name>/`）：

```csharp
public sealed class MyMediaCard : RichCardModuleBase
{
    public override string Kind { get { return "mymedia"; } }
    public override string DisplayName { get { return "我的媒体"; } }
    public override string Icon { get { return Icons.Image; } }
    public override int Order { get { return 30; } }

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        var view = new CardMediaView()
            .WithCornerRadius(context.Settings.Overlay.CornerRadius)
            .WithStyle(context.Settings.Style);
        // MediaSettings 是 UiKit 里的公共类型；插件自己的 DTO 可以映射到它
        view.Bind(context.Config.ExtrasAs<MediaSettings>("mymedia"));
        return view;
    }
}
```

富内容契约只有三个方法：`CreateContent`（建控件）、`UpdateContent`（设置没变时刷新数据）、
`OnVisibilityChanged` / `OnZOrderChanged`（卡片显示 / 隐藏、重新置顶时通知）。
控件自己不碰窗口；新增卡片 = 新增一个插件工程，宿主不用改。

**渲染节奏**（v2.7.1 起）：文字卡片的 `Render` 由宿主按 120 ms 的 tick 调用，
模块可以实现 `ICardModule.RefreshIntervalMs(CardSettings)` 声明「最快多久重画一次」（0 = 每帧）——
时钟 / 文本 1 s、按键 250 ms、系统信息每帧。同一帧里所有文字卡片共用一份**只读**变量表，
所以同一帧的 `{time}` / `{uptime}` 一定一致；模块不要改写这份表。

**输入能力**（v2.6.3 起拆开，四条各管一件事）：

| 声明 | 含义 | 宿主行为 |
|---|---|---|
| `NeedsMouseInput`（`IRichCardModule`） | 内容要鼠标（按钮 / 画板 / 拖放） | 关掉点击穿透，鼠标能点到卡片里的控件 |
| `IsInteractive` | 独占键盘（命令行提示符） | 单槽、呼出时抢前台与焦点、抑制全局按键钩子 |
| `HandlesOwnDrag` | 内容自己处理拖动（画笔、卡内拖拽排序） | 按住卡片不再移动整叠，鼠标事件全交给内容 |
| `ICardDropTarget` | 接受拖放 | 宿主统一注册 `AllowDrop` / `DragOver` / `Drop`；模块只管「收哪些、收到后做什么」 |

拖放与锁定：锁定状态是点击穿透（`WS_EX_TRANSPARENT`），窗口收不到拖放——这是「锁定 = 不挡鼠标」的既有语义，
需要拖入时先解锁。模块不需要自己碰窗口样式。

**宿主服务**（v2.7.0 起；2.29.0 起唯一入口是 `CardRenderContext.Host`）：需要持久状态或主动刷新时，
在 `CreateContent` / `ApplyStyle` 里把 `context.Host` 交给当前这张卡的内容控件：

```csharp
public override FrameworkElement CreateContent(CardRenderContext context)
{
    // 每个内容控件一份；host.StateDirectory 是 <settings.json 目录>\cards\<卡片 Id>\
    // 状态不要塞进 settings.json（配置会越读越大，还会和 Normalize 打架）
    context.Host.WriteState("draft.json", "{}");
    context.Host.RequestLayout();   // 内容尺寸变了
    return new MyView(context.Settings, context.Config, context.Host);
}
```

模块是单例，所以**不要把 host 存进模块字段**——需要跨次使用的状态放进内容控件或状态文件。
`ICardHostAware` / `Attach` / `Detach` 已于 2.29.0 删除（同种卡有多张时无法把 host 与具体卡片对应，
这个扩展点只会被写错）；旧插件需要改用 `context.Host`。

拿到 host 后可以直接 `RequestLayout()`（列表变长）、`RequestRender()`、`ReadState/WriteState`
（状态目录与 `CardStateStore` 是同一套），以及 2.16.0 新增的 `SaveSettings()`（保存宿主正式持久树）。
2.51.1 实时预览期间，运行树可以承载草稿，但旁路保存仅合并锚点、显示器身份与锁定；
预览卡片内容 / 顺序、外观与数据源不能因此落盘，必须在设置窗正式保存并应用后才能推进持久树
和 `Shell`（剪贴板 / 文件图标 / 拖出 / 打开 / 定位）。

新增一张**带自己设置的卡片**（`Extras` + 自带设置区块，v2.6.0 起）：

```csharp
public sealed class DropStationCard : RichCardModuleBase,
    ICardSettingsModule, ICardEditorSection, ICardSettingsValidator
{
    public const string SettingsKey = "dropstation";

    public override string Kind { get { return "dropstation"; } }
    public override string DisplayName { get { return "文件中转站"; } }
    public override string Icon { get { return Icons.Folder; } }
    public override int Order { get { return 60; } }

    // 数据面：补默认值 / 夹紧，宿主每次归一化都会调用，不能覆盖用户填的值
    public void InitializeCard(CardSettings config)
    {
        StationSettings station = config.ExtrasAs<StationSettings>(SettingsKey);
        station.Normalize();
        config.SetExtras(SettingsKey, station);
    }

    // 界面面：设置页里这张卡片的设置区块由模块自己画
    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        return new DropStationEditor(config, onChanged);
    }

    // 校验：返回给用户看的错误说明，null = 通过
    public string Validate(CardSettings config)
    {
        return config.ExtrasAs<StationSettings>(SettingsKey).Directory.Length > 0
            ? null : "还没选接收目录。";
    }
}
```

四条契约各自只做一件事：**设置归模块**（住在 `CardSettings.Extras`）、**界面归模块**（设置区块是模块给的控件）、
**校验归模块**（`SettingsWindow` 只负责把错误拼上卡片名）、**摘要归模块**（`ICardSummary`，卡片标题右侧那行小字）。
宿主不再认识具体卡片的设置字段，所以 `CardSettings` / `CardModel` / `CardEditor` / `SettingsWindow.xaml` 都不用再改。
（`ICardSummary` 是可选的：不实现就用宿主的通用文案「常驻 / 呼出 F9」。）

把插件放进 `src/Plugins/<Name>/`（含 `plugin.csproj` + `manifest.json`）：宿主 csproj 会构建并复制到 `<exe>/plugins/cards/builtin.*/`，`CardPluginLoader` 启动时加载，
「添加卡片」菜单、设置页编辑、默认内容、热键校验全部自动生效。

### 默认卡片与 `ICardDefaultProvider`（2.29.0）

全新配置的默认卡片不再由宿主写死 Kind。模块实现可选能力 `ICardDefaultProvider`：

```csharp
public interface ICardDefaultProvider
{
    int DefaultOrder { get; }                 // 整叠里的顺序，小的在前
    IList<CardSettings> CreateDefaults();     // 宿主补 Id / Extras / 名称兜底
}
```

`CardModel.CreateDefaultCards()` 遍历 `CardRegistry.Modules`，按 `DefaultOrder` 排序后收集；
InfoText 提供 3 张（系统信息 / 时钟 / 按键），Command 与 Media 各提供 1 张。
没有模块提供默认卡时返回空列表，**不会**伪造「插件不可用」占位卡；宿主里的
`CardDefaults` 与插件里的 `InfoTextDefaults` 已删除，模板只保留在 InfoText 的预设表里。
没实现本接口的模块（Chat / 中转站 / 音频可视化）不进入默认配置，仍可从「添加卡片」手动添加。

> 中转站本身的调研与设计（数据模型、引用 / 复制 / 移动、拖出、锁定语义、分阶段）见
> [file-transfer-station-文件中转站设计.md](file-transfer-station-文件中转站设计.md)。

### 共享控件与平台服务（v2.10.0 – v2.10.3）

多条目 / 交互型卡片先看这里，不要每张卡重写列表、状态行、拖入提示与 Shell 调用：

| 控件 / 服务 | 用途 | 要点 |
|---|---|---|
| `CardList` | 主题化列表：行模板、悬停 / 选中、空状态、双击 / 回车激活 | 用 `ItemTemplate` 或直接放控件；虚拟化需要给固定 / 最大高度；`SelectionMode` 可选 `Extended` |
| `CardStatus` | 状态行：图标 + 文字 + 进度 + 转圈 + 错误态 | `SetText` / `SetBusy` / `SetProgress`；进度由内嵌 `CardProgressBar` 绘制 |
| `CardProgressBar` | 进度条唯一实现：直角分段 / 3px 连续两种形态 | `Value` + `ApplyStyle`；颜色取 `ThemeTokens.Progress`（空 = 强调色，显式指定覆盖成功 / 错误状态色）；「背景 → 进度条」的分段形态（Auto 时回落到旧的分段开关）控制形态 |
| `CardParticleText` | 帧内“粒子聚字”：文字采样成点集后收拢 | `Play(text, color)` 返回不可用 / 首池 / 播放中；收敛触发 `Settled`，调用方恢复原文；用 `Visibility.Hidden` 保留布局 |
| `CardHeader` + `CardToolbar` | 标题 + 徽标 + 右侧动作按钮 | `Actions.Add("清空", handler)`；按钮是细描边幽灵样式，危险语气只染描边 / 文字 |
| `CardInput` | 输入框：占位符、Enter / Ctrl+Enter 提交、错误描边 | 多行构造 `new CardInput(true)`；`TextChanged` 可做实时搜索 |
| `CardDropOverlay` | 拖入高亮与“松开添加 N 个”提示 | 配合 `ICardDropFeedback` 的进入 / 离开回调使用 |
| `ShellIcons` | 文件图标 / 缩略图 | 图标默认按扩展名、不碰磁盘；缩略图在 STA 后台线程，失败返回 null |
| `DragSource` | 文件 / 文本拖出 | `ShouldStart` 阈值 + `BeginFiles` / `BeginText`（UI 线程、阻塞到拖放结束） |
| `ClipboardService` | 文本 / 文件 / 图片剪贴板 | 自动重试被占用；同步方法要求 UI 线程 |
| `CardJobQueue` | 串行可取消后台任务 | 复制大文件排队，`CardJob` 带状态 / 进度 / `Task` |

外观统一走 `ApplyStyle(style, ...)`，颜色来自 `ThemeTokens`；颜色与令牌规则见
[theme-rewrite-prerequisites-外观重写前置.md](../design/theme-rewrite-prerequisites-外观重写前置.md)。
`--screenshot-widgets <png>` 可以离屏预览这一组控件。

## 3. 配置模型

```json
"SchemaVersion": 7,
"Cards": [
  {
    "Id": "3f6c...",
    "Kind": "metrics",
    "Name": "系统信息",
    "Resident": true,
    "Hotkey": "",
    "Spacing": 0,
    "Content": "{cpu_icon} CPU {cpu:0.0}%",
    "Extras": { "command": { "Shell": "cmd", "CustomShell": "cmd.exe /c {cmd}", "WorkingDirectory": "",
                             "Truncate": true, "MaxLineChars": 120, "MaxLines": 30, "TimeoutSeconds": 20 },
                "media": { "Path": "", "Fit": "Contain", "Width": 320, "Height": 0, "Opacity": 1,
                           "Loop": true, "Autoplay": true, "Muted": true, "Speed": 1, "Rounded": true,
                           "Decoder": "Auto", "DecoderPath": "" },
                "chat": { "BaseUrl": "https://api.openai.com/v1", "Model": "", "ApiKey": "",
                          "Mode": "Single", "SystemPrompt": "", "TimeoutSeconds": 60 } }
  }
]
```

- `Id`：稳定标识，热键动作 `card:<Id>` 挂在它上面；删除 / 重排不变
- `Kind`：未知值会被 `CardRegistry.ResolveKind` 归一到系统信息卡
- `Name`：允许重名；为空时用模块显示名
- `Resident`：常驻；`false` 时必须给 `Hotkey`，否则保存时提示
- `Spacing`：与上一张**可见**卡片的间距
- `Content`：内容模板；空 = 用卡片默认内容
- `Extras`：**卡片模块自己的设置**，键由模块自己定，宿主不解释内容。v6 起三种带设置的卡片都在这里：
  - `command`：工具 / 模板 / 工作目录 / 输出上限 `MaxLines` / 超时
  - `media`：文件、缩放方式、宽高、不透明度、循环 / 自动播放 / 静音 / 倍速、圆角、解码器与 `ffmpeg.exe` 路径
  - `chat`：接口地址 / 模型 / DPAPI 加密的 `ApiKey` / 单次或轮询 / 系统提示 / 超时

  模块用 `CardSettings.ExtrasAs<T>("command" | "media" | "chat")` 读、`SetExtras(...)` 写。
  v2 里命令行设置是全局的，v3 拆到卡片上，v5 / v6 起统一搬进 `Extras`——cmd、pwsh、WSL 仍可各放一张卡同时待命
- `Preset`：「信息与文本」卡自己的变体（metrics / clock / keys / text）；旧 Kind 别名 2.14.7 已删除，未知 Kind 走占位卡
- 命令行的**外观与尺寸**不在这里：两块 CLI 面板共用 `Settings.Cli`（最大宽度 / 最大高度 / 内部小面板最大高度 / 最多保留条数）
- 命令行卡强制 `Resident=false`、无内容模板

2.14.7 起**不再按版本链迁移历史 Schema**：`SchemaVersion` 低于当前的配置，除下表两条一次性迁移外一律按损坏处理
（备份为 `.broken-*` 后使用默认设置），只接受当前版本以及「缺版本号但结构符合当前格式」的文件；当前版本是 **8**
（`Settings.CurrentSchemaVersion`）。读取与版本校验在 `src/Core/SettingsLoader.cs`（原 `SettingsMigration`，
2.23.0 更名；0–5 的旧迁移分支已全部删除）。

只剩两条一次性迁移，且都会在成功后把 `SchemaVersion` 写成 8 并立刻回写磁盘：

| 迁移 | 判定 | 做什么 |
| --- | --- | --- |
| **v6→v8**（2.24.0 起合并执行） | 文件版本 = 6 | `Style.AcrylicBlur` / `AcrylicFps` / `GlassBlur` / `GlassFps` 按旧 `GlassMode` 选一组（桌面模式取 `GlassBlur` / `GlassFps`，其余取 `AcrylicBlur` / `AcrylicFps`）合并为 `BlurRadius`（默认 18）/ `BlurFps`（默认 10）；`GlassMode` 的 `Dwm` 更名 `DesktopFeed`（`System` / `Compat` 不变）；`Cards[].Extras.chat.Mode` 的 `continuous` / `poll` / `polling` 改写成 `Context`；外观包 id 一并归一 |
| **v7→v8**（2.52） | 文件版本 = 7 | 只归一外观包 id（`arknights` / `wuling` 保留，其余 → `modern`）：外观参数已改为外观包快照的唯一 owner，视觉字段由启动重放按包写入；不重做 v6→v7 的字段合并（v7 文件里那些字段早已是新形状），也不改写 `Topmost` 之外的行为字段 |

边界：0–5 按损坏处理；9 及以上按更高版本只读加载、拒绝覆盖保存；v7 不是终态，读到就升到 8。

## 4. 布局：一条垂直堆叠

卡片不再各存 X/Y。所有可见卡片从锚点（`Overlay.X/Y`，相对所在显示器工作区）开始向下排：

```
top = 0
for card in Cards where visible:
    if not first: top += card.Spacing
    window.Y = anchor.Y + top
    top += card.BodyHeight      // 不含投影的 10 DIP 透明边
```

- 拖动任意卡片：算出位移，移动锚点，所有卡片一起走（`OnCardMoved`）
- 非常驻卡片被呼出时插入自己的位置，后面的卡片自动让开
- 文本变长、命令行展开、视频换分辨率后，每次渲染后 `LayoutIfNeeded()` 校正一次高度，不依赖 `SizeChanged` 的时序

### 4.1 卡片对齐（外观 → 卡片 → 对齐方式）

`Style.CardAlign` 只决定每张卡片的 **X**，不改变锚点语义：

```
stackWidth = max(可见卡片宽度)          // CardWidth，不含投影的 10 DIP 留白
align      = Left | Right | Auto
for card in Cards where visible:
    window.X = anchor.X + (align == "Right" ? stackWidth - card.CardWidth : 0)
```

- **左对齐**：所有卡片共用锚点 X，左边缘一条线；
- **右对齐**：`X = 锚点 + (最宽 - 自己宽度)`，所有卡片右边缘一条线，整叠仍然占同一块外框；
- **自动**：拿整叠卡片的中心（`anchor.X + stackWidth / 2`）和所在显示器工作区的中线比较，
  在左半边就整叠左对齐、右半边就整叠右对齐；
- 宽度变化（系统信息位数变多、媒体换分辨率）会触发 `SizeChanged → ScheduleLayout`，X 跟着重算；
- 卡片内部文字的对齐仍由 `Style.TextAlignment` 单独控制，两者互不影响。

## 5. 富内容与视频子窗口

媒体卡片和文字卡片共用同一块「底层」：卡片窗口照常由 `OverlaySurface` 画底色 / 毛玻璃 / 圆角 /
投影，`CardMediaView` 在四周留出和文字一样的内边距，所以媒体卡看起来仍是同一叠卡片里的一张：

```
┌──────────────────────────────┐  ← OverlaySurface：tint / 毛玻璃 / 圆角 / 投影
│  clip.mkv                    │  ← 顶部：文件名，超长 TextTrimming=CharacterEllipsis
│  ┌────────────────────────┐  │
│  │      媒体画面          │  │  ← 按外观圆角裁剪（MediaSettings.Rounded）
│  └────────────────────────┘  │
│  ▬▬▬▬▬▬▬▬▬▬▬▬▬▬░░░░░░░░░░░░  │  ← 底部：视频进度条（250 ms 刷新，图片不显示）
└──────────────────────────────┘
```

| 内容 | 承载方式 |
| --- | --- |
| 静态图片 | `Image` + `BitmapDecoder`（png / jpg / bmp / tif / ico），高质量缩放；WPF 解不开时交给 ffmpeg 转一帧 |
| 动图 GIF | `GifAnimator`：GDI+ 逐帧合成、按 GIF 自带延时切换，卡片隐藏时停表 |
| 视频（系统） | `VideoWindow`：**独立的不透明子窗口**，`Owner` = 卡片，跟随位置并做圆角 |
| 视频（ffmpeg） | `FfmpegPlayer`：`-re -f rawvideo -pix_fmt bgra` 管道逐帧画回卡片，不需要子窗口 |

媒体默认按外观里的圆角把四个角裁圆（`MediaSettings.Rounded`，可在卡片里关掉）；
图片 / 动图 / ffmpeg 帧用 `RectangleGeometry` 裁剪，视频子窗口用 `SetWindowRgn` 得到同样的圆角。

视频为什么要单独开窗：叠层用 `AllowsTransparency=true`（`WS_EX_LAYERED`），WPF 在这种窗口上用软件渲染，
`MediaElement` 的视频画面会被整块丢弃。子窗口不透明、`WS_EX_TRANSPARENT|NOACTIVATE|TOOLWINDOW`
（鼠标穿透、不抢焦点、不进 Alt+Tab），`SetWindowRgn` 做圆角，视觉上仍然是一张圆角卡片。
卡片每次 `EnsureTopmost()` 之后会通过 `RaisedTopmost` 事件让子窗口重新 `SetWindowPos(HWND_TOPMOST)`，
否则会被卡片自己压住。

### 解码器

系统自带的 Media Foundation 能放 mp4 / wmv，但 mkv / webm / av1 / 部分 hevc 取决于系统与扩展；
ffmpeg 路线把视频解成逐帧原始像素，什么格式都能放（代价是没有声音、固定 1×、走 CPU）。

- `MediaSettings.Decoder`：`Auto`（系统优先，失败自动换 ffmpeg）/ `BuiltIn`（只用系统）/
  `FFmpeg`（只用 ffmpeg）；
- `MediaSettings.DecoderPath`：自定义 `ffmpeg.exe`，留空则 `Decoders` 依次查
  自定义路径 → `PATH` → 常见安装目录（Program Files、Chocolatey、Scoop、WinGet Links…）；
- 设置页展示探测结果（版本 + 路径），「检测」按钮强制重新扫描；
- 系统解码失败（`MediaElement.MediaFailed`）且 `Auto` 时，自动 `ReleaseVideo()` 并切到
  `FfmpegPlayer`；图片（webp / avif / heic）解不开时同样用 `ffmpeg -frames:v 1` 转一帧；
- ffmpeg 逐帧解码的进度 = 已读帧数 / 探测到的帧率，卡片底部进度条直接用这个值；
- ffmpeg 路线有声音：第二条 ffmpeg 进程只取音频，`atempo` 跟随倍速，输出 48 kHz / 立体声 / 16 bit PCM
  交给 `WaveOutPlayer`；暂停时同时停读管道与音频设备；
- 右上角状态行：播放 / 暂停图标（Lucide `Play` / `PauseMedia`）+ `当前 / 总时长`，
  速度不是 1× 时追加 `· 1.5×`，垫一层深色圆角小底保证浅色背景上也看得清。

### 媒体卡通用热键

`MediaCard`（`src/Plugins/Media/`）实现 `ICardHotkeySource`（声明动作）与 `ICardHotkeyTarget`（执行动作）：

| 动作 | 默认 | 说明 |
| --- | --- | --- |
| `media.play-pause` | 空 | 播放 / 暂停 |
| `media.forward` / `media.backward` | 空 | 前进 / 后退 5 秒 |
| `media.speed-up` / `media.speed-down` | 空 | 变速 ±0.25×（0.25–4） |

设置页「热键」在「全局」下面按卡片种类分组（组间有分割线），只需要卡片模块声明
`ICardHotkeySource.HotkeyActions`；新增卡片类型不用改设置页或宿主代码。

### 卡片里的按钮与输入框

叠层默认是**点击穿透**的（`WS_EX_TRANSPARENT`），这样卡片不会挡住桌面。要让卡片里能点按钮、能打字，
模块声明 `IRichCardModule.NeedsMouseInput = true`，宿主据此做三件事：

| 位置 | 变化 |
| --- | --- |
| `OverlayWindow.Interactive` | 这张卡的窗口不再加 `WS_EX_TRANSPARENT` / `WS_EX_NOACTIVATE` |
| `OverlaySurface.ContentHitTestVisible` | 内容层参与命中测试（默认 `false`，图片 / 视频不该挡住桌面） |
| `OverlayWindow.UpdateClickThrough` | 锁定状态下也不穿透；光标改成箭头（不是移动手势） |

代价写在卡片实现里：**它会挡住自己身下的桌面点击**，所以交互卡片通常尺寸克制、默认常驻。

控件在 `src/UiKit/`，颜色 / 字号 / 圆角都跟着卡片外观走，不依赖设置窗口那套浅色资源：

- `CardButton`：`Normal` / `Primary` / `Danger` 三种语气，自定义模板画圆角底 + hover / pressed /
  键盘焦点三态；`SetActive(bool)` 用于「多选 / 当前模式」这类选中态。
- `CardTextBox`：单行 / 多行输入，底色是前景色的 7%，光标、选区、边框都跟着卡片文字色。

最小验证看现有的富内容卡片：`CommandCard`（`src/Plugins/Command/`）用 `CardButton` 做工具切换、
`CardTextBox` 做输入，`DropStationCard` 用 `CardButton` 做批量操作 —— 点击、键盘、禁用态与样式跟随都由这些控件负责，
卡片本身不再手写按钮模板。

### AI 对话卡片

`ChatCard`（`src/Plugins/Chat/`）是第一个「有状态」的富内容卡片：一张卡片一套接口与上下文，样子做成**终端**。

![AI 对话卡片](../assets/chat-card.png)

- 布局：第一行模型名（等宽字体）+ 右侧模式标记 `[单次]` / `[轮询]`，一条细横线，下面 `> ` 提示符的输入行，
  再下面是终端风格的记录区（`ScrollViewer`，最多 `AnswerLines` 行高，底纹是前景色 5%、圆角边框）。
  用户行是 `> 内容`（暗一点，像打过的命令），回复行是亮色正文 —— 一眼能分清谁说的。
- 卡片上**没有按钮**：单次 / 轮询、清空上下文都在「设置 → 热键 → AI 对话卡片」里（`ICardHotkeySource`），
  默认 `Ctrl+Alt+Shift+M` 切换模式。四键组合是故意的：三键的 `Ctrl+Alt+M` / `Ctrl+Shift+M`
  很容易被输入法、录屏、IDE 占掉或抢走。
- 请求：`POST {Chat.BaseUrl}/chat/completions`，`Authorization: Bearer <明文 Key>`（可空），
  响应取 `choices[0].message.content`（也兼容 `content` 是 `[{type,text}]` 数组、以及 `choices[0].text`）。
- `ChatSettings.Mode`：`Single` 每次只发当前提问；`Context`（轮询）把最近 12 条消息一起发回去，
  形成连续对话。2.24.0 起只接受 `Single` / `Context`，原来的 `polling` / `poll` / `continuous` 别名已移除，
  旧配置由 v6→v8（或 v7→v8）迁移一次性改写。热键切换会写回设置并立刻落盘，重启还是那个模式；切模式时清空这一张卡的上下文。
- 上下文只在内存里：卡片隐藏 / 重建 / 重启就清空。回答期间输入框只读而不禁用，
  焦点一直留在提示符后面，连着问不用重新点；点卡片任意位置都会把焦点拉回输入行。
- 每张卡片自己的 `Chat.SystemPrompt` / `TimeoutSeconds` / `Width` 都在「设置 → 内容 → AI 接口」里。

### API Key 怎么存

`ChatSettings.ApiKey` 里存的是 `dpapi:<base64>`，由 `Contracts/Core/SecretStore.cs` 调 `crypt32.dll` 的
`CryptProtectData`（当前用户 + 附加熵）加密：

- 同一台机器、同一个 Windows 用户：能解开；换用户 / 换机器就解不开，卡片和设置页都会提示重填；
- 别人拿到 `settings.json`：只有一串 base64，没有明文；
- 2.4.0 及更早版本是明文存的：`ChatSettings.Normalize` 读入时自动加密，`ConfigStore.Load` 立刻回写，
  磁盘上不留明文；
- 明文的解密结果只放在 `ChatSettings.PlainApiKey`（内存，不参与序列化，`Json` 只写公共字段）；
- 设置页的 Key 输入框永远不回显：已存 Key 时框里是灰字「已填写 API Key，重新输入以更换」，
  旁边一个「清除」；只有真的打了新内容（失焦或点「保存并应用」）才替换，空着不动原来的 Key。

## 6. 热键

- 全局热键：`toggle-overlay` / `open-settings` / `toggle-lock`；**无修饰键**的组合被占用时退到
  `Ctrl+Alt+原键`，带修饰键的组合（如 `Ctrl+Alt+Shift+M`）不做兜底，只提示本次未生效
- 卡片热键：动作名 `card:<Id>`，关闭常驻的卡片各注册一个；同样只在无修饰键时用 `Ctrl+Alt+原键` 兜底，
  兜底成功后把实际生效的组合键写回卡片设置
- 卡片**通用动作**热键（`ICardHotkeySource` / `ICardHotkeyTarget`）：动作名形如
  `media.play-pause`、`chat.toggle-mode`，一个动作作用于**所有同类卡片**，设置页「热键」按卡片分组列出。
  只在真的有这种卡片时才注册，删掉全部同类卡片就释放组合键
- AI 对话的两个动作：`chat.toggle-mode`（切换单次 / 轮询，默认 `Ctrl+Alt+Shift+M`）、
  `chat.clear`（清空上下文，默认留空）
- `HotkeyManager` 支持**同一组合键挂多个动作**：两张卡片设成同一个热键，按一次同时呼出
- 删除卡片后重新注册时会先 `UnregisterAll()`，不会留下失效热键

## 7. 生命周期

`OverlayController` 持有 `List<CardSlot>`；`CardSlot`（`src/Ui/CardSlot.cs`）=
`CardSettings` + `ICardModule` + `OverlayWindow` + 富内容控件。堆叠布局由
`CardLayoutCoordinator` 负责，启动动画由 `OverlayIntro` 负责，控制器只决定“何时调用”。
命令行 / AI 对话面板的**记录与取消令牌都在面板自己身上**（`CliPanelView`），
宿主只负责「唤起 / 收起」并把键盘焦点交过去。

`ApplySettings` 时按 `Id` 对齐：

- 仍在列表里：复用窗口，换 `Dialog` / `Module` / `Config`，保留呼出状态；
  富内容控件按新设置重建（换图片 / 换视频路径立即生效）
- 新增：创建窗口并接入事件
- 删除：释放富内容（停视频 / 停动图）、关闭窗口；如果删的是正在输入的命令行卡片，先退出命令行模式

设置窗口只编辑一份克隆，点「保存并应用」才回到宿主；卡片结构与外观都是显式保存。

## 8. 还没做的

### 8.1 卡片控件（已实现 / 未实现）

已经有 `CardButton`（三种语气）和 `CardTextBox`（单行输入），它们靠
`IRichCardModule.NeedsMouseInput` 让宿主关掉点击穿透。下面是还没做的控件，按「加进来的代价」排：

| 控件 | 用途 | 加进来的代价 / 备注 |
| --- | --- | --- |
| 开关 `CardToggle` | 一个开关切换某个行为（静音、锁定、跟随） | 轻：Button 换模板 + 两态；但卡片默认穿透，仍然要 `NeedsMouseInput` |
| 复选框 / 单选组 `CardCheck`、`CardRadio` | 多选、互斥选择（如选择要显示的数据源） | 轻：样式跟 `CardButton` 一致即可 |
| 分段控件 `CardSegmented` | 模式切换（单次 / 轮询、日 / 周 / 月） | 中：一组按钮 + 选中态 + 键盘左右移动；AI 卡目前用设置页下拉 + 全局热键顶替 |
| 滑块 `CardSlider` | 连续值（音量、透明度、阈值） | 中：要一套细轨道模板 + 数值气泡，拖动时不能触发卡片拖动 |
| 数字步进 `CardStepper` | 精确小整数（数量、间隔秒数） | 轻：输入框 + 两个小按钮，需要输入校验 |
| 下拉框 `CardCombo` | 枚举选择（模型、来源、单位） | 中：弹出层在分层窗口里容易被裁剪，得自己画 Popup（或用 `Popup`） |
| 状态灯 / 徽标 `CardBadge` | 「在线 / 离线 / 有 3 条待处理」 | 轻：纯显示，配合 `NeedsMouseInput = false` 也能用 |
| 小图表 `CardSparkline` | CPU / 网络的历史曲线、环形进度 | 中：要维护环形缓冲 + 自绘；值变化频繁时注意不要每帧重建几何 |
| 图标按钮 `CardIconButton` | 用 Lucide 字形代替文字的紧凑按钮 | 轻：`CardButton` 多一个 ctor，字体换成 LucideFont、字号按 `IconScale` |
| 可折叠面板 `CardExpander` | 收起长内容（问答历史、命令历史） | 中：展开时要重算卡片高度，`SizeToContent` 会整窗跳；需要动画的话更麻烦 |
| 卡片内标签页 `CardTabs` | 一张卡里放多页内容（信息 / 设置 / 日志） | 中：内容宿主 + 选中态；和「一张卡一个内容」的现有契约冲突，得改宿主 |
| 滚动列表 `CardList`（虚拟化） | 多行列表（进程、下载、消息） | 重：分层窗口里滚动 + 焦点 + 虚拟化都要自己接；卡片高度要固定 |
| 多行输入 `CardTextArea` | 长文本（提示词、命令模板） | 轻：`CardTextBox` 打开 `AcceptsReturn`；难点是 Enter 提交与换行的区别 |
| 密码框 `CardPassword` | Key / 口令输入 | 轻：换成 `PasswordBox` 模板（现在靠「不回显 + 失焦才提交」实现，磁盘上已经是 DPAPI 密文） |
| 搜索框 `CardSearch` | 带清除按钮 + 过滤回调 | 轻：输入框 + 图标按钮 + 防抖 |
| 自动完成 / 建议列表 | 输入命令、模型名时的候选 | 重：Popup + 键盘导航 + 定位到框下面，分层窗口里容易画到窗外 |
| 日期时间选择 `CardDateTime` | 选一个时间点（闹钟、定时） | 重：日历控件整套样式要跟着卡片配色重做 |
| 颜色选择 `CardColor` | 选颜色（卡片底色、描边） | 中：色板 + 十六进制输入；弹层同样受窗口裁剪限制 |
| 工具提示 `CardToolTip` | 悬停显示解释 | 中：`ToolTip` 是独立窗口，跟随卡片坐标；卡片移动时要重算 |
| 卡片内右键菜单 `CardContextMenu` | 对一行内容做操作（复制、删除） | 中：`ContextMenu` 也是独立窗口；要处理点击穿透与锁定态 |
| 拖放目标 `CardDropTarget` | 把文件拖到卡片上（图片卡换图、命令行读文件） | 重：`AllowDrop` + `DragEnter/Drop`，分层窗口接收 OLE 拖放要额外验证 |
| 拖拽排序 | 卡片内列表拖动排序 | 重：命中测试 + 插入指示线；和卡片整体拖动冲突 |
| 通知条 `CardToast` | 卡片内短暂提示（保存成功、请求失败） | 轻：一个自动消失的 Border；要避免每帧重建 |
| 富文本只读 + 可复制 | 答案、日志可选中复制 | 中：`TextBlock` 不支持选择，得用只读 `TextBox` 或 `RichTextBox`（那套样式很重） |
| 键盘可达性 | Tab 顺序、焦点环、Esc 取消 | 中：一张卡一个窗口，`TabIndex` 要自己排；现在只有 `CardButton` 有焦点态 |
| 无障碍 | `AutomationPeer`、读屏器能念出按钮 / 输入 | 中：WPF 默认有一半，自定义模板要补 `AutomationProperties` |
| 主题跟随（深浅色） | 控件随系统深浅色切换 | 中：现在颜色来自卡片设置，系统主题切换要额外监听 |
| 统一的间距 / 圆角 token | 控件对齐、间距一致 | 轻：把 `Style` 里的 padding / corner 抽成一组常量 |

### 8.2 其它没做的

| 事项 | 说明 |
| --- | --- |
| 运行期插件 | `plugins/cards/*.dll` + `AssemblyLoadContext` + ApiVersion 校验；先留接口。调研与分阶段方案见 [runtime-card-extensions-运行时卡片扩展.md](runtime-card-extensions-运行时卡片扩展.md) |
| 每卡独立样式 | `Style` 目前全局共享（字体、颜色、图标倍率、毛玻璃都是全局）；需要时给 `CardSettings` 加可空的样式覆盖 |
| 卡片内滚动 | 长内容现在由 CLI 面板的内部小面板各自滚动（见 §9）；文字卡仍是固定内容，没有内滚动 |
| 托盘增删 | 现在只能从设置页增删卡片 |
| 卡片尺寸约束 | CLI 面板有「最大高度 / 内部小面板最大高度」；文字卡除了 `FixedWidth` 仍然没有高度上限，长答案会把卡片撑得很高 |

## 9. CLI 交互面板（AI 对话 / 命令行）

两块面板是**同一类卡片**：终端样式、同一套版式、同一套滑块与尺寸设置。

```
CliPanelView（src/UiKit/CliUi.cs）
├── 标题行     名称（模型名 / shell 工具名）+ 状态徽标（[轮询] / [就绪] / [运行中]）
├── 分隔线
├── 记录区     ScrollViewer（外层滑块，超过 Cli.MaxHeight 才出现）
│   └── CliEntryPanel × N   每轮问答 / 每条命令一块
│       ├── 自己的内边距与圆角
│       ├── 自己的 ScrollViewer（超过 Cli.EntryMaxHeight 各自滚动）
│       └── 自己的滑块
├── 输入行     `>`（或命令提示符）+ CardTextBox
└── 状态行     就绪 / 思考中 / 完成 / 出错
```

- **滑块**：`CliScrollBars.For(foreground)` 按前景色生成一次 `ScrollBar` 样式并缓存，挂到子树的
  `Resources[typeof(ScrollBar)]` 上 —— 只影响这块面板，不是全局替换；颜色从卡片前景色派生（0.18 / 悬停 0.40）。
- **尺寸**：`Settings.Cli` = `MaxWidth`（面板宽度，也是上限）、`MaxHeight`（整块上限）、
  `EntryMaxHeight`（单块记录上限）、`MaxEntries`（最多保留几条）；设置页在「外观 → CLI 交互面板」。
- **焦点**：`ICliFocusTarget.Begin / FocusInput / Cancel`。命令行是热键唤起的，宿主先让窗口抢到前台，
  再在 `DispatcherPriority.Input` 把焦点交给面板输入行（等激活流程走完才要焦点，否则会被抢走）。
  命令行面板**禁用输入法**——中文输入法开着时回车只会确认候选词，命令根本发不出去。
- **两个子类只差一件事**：`SubmitInput()`。`ChatView` 发 `POST /chat/completions` 并把回答回填进这一轮的小面板；
  `CommandView` 在后台线程跑 `CommandRunner.Run`，把输出回填进这条命令的小面板。
- **为什么统一**：以前命令行是 `TextCanvas` 自绘文本 + 窗口里的隐藏输入框，AI 对话是 WPF 控件，两套外观、
  两套间距；统一之后颜色、间距、滑块、圆角只有一处定义，而且每条记录能独立滚动（以前所有记录挤在一根滑块上）。
  代价：命令行面板不再按文字长度自动量宽，宽度由 `Cli.MaxWidth` 决定。

验收方式（卡片在桌面亚克力模式下不进截图，所以不能靠屏幕截图）：

- `--screenshot-cards` + `MIRRORPOND_CLI_DEMO=1`：离屏渲染面板，塞两条样张记录，检查内部小面板与两层滑块；
- F9 端到端：模拟热键唤起 → 敲 `echo hello` → 回车，再截窗口画面，确认焦点、执行、回显（脚本在验收仓库里）。




### 数据仪表数值过渡与设置页（2026-11-28）

侧栏按内容、外观、动效、数据源、行为、热键排列。动效页注册在 `SettingsSectionCatalog`，沿用分区提交、校验、工作树替换和实时预览生命周期。
数据插件使用本地 `DataMeterTransition` 按实际时间推进条形、大环及紧凑环的显示值，采样不变时不重启动画。首次采样/不可用占位不插值；隐藏、卸载、遮挡后停止，离屏预览无采样宿主也不启动。`Behavior.DataMeterMotion` 默认 true，`DataMeterDurationMs` 默认 220，范围 80–1000。减少动效及 Off 档优先禁用。
行为设置变化不改变宿主内容/样式签名，数据插件必须在 `UpdateContent` 中接收新工作树，不能永久持有构造时的旧 Behavior。

### 命令行输入与设置前台快捷键（2026-11-29）

命令行卡片通过 `Extras.command.DisableIme` 控制输入法，默认 false，允许中文路径与参数。该字段为插件私有配置，沿用公开字段序列化与克隆，不增加 Contracts 或 UiKit 公共成员，插件 apiVersion 保持 2。

设置窗口及其拥有的弹窗位于前台时，宿主统一暂停全局、卡片呼出和卡片动作快捷键，并释放系统组合键；设置可见期间复核原生 owner 链，切换到其它程序或隐藏后恢复。暂停期间保存新绑定仍先验证系统注册可用性，冲突保留旧键；恢复期间被其它程序抢占则记录日志并提示，重新保存可重试。

### 设置体验、布局事务与 AI 回复（2026-11-29）

`SettingsWindow.Experience` 在工作副本上维护已修改字段、局部恢复及有界草稿历史。`SettingsDraft` 以公开字段递归比较，卡片字段按稳定 Id 定位，恢复会克隆上次保存值；卡片新增与排序以列表快照撤销。输入框保留原生文字撤销，窗口 Ctrl+S/Ctrl+F 不抢占热键录制框。

侧栏搜索与「修改」共用 `SettingsWindow.Results` 的右侧结果页。搜索遍历逻辑树及视觉树，包含卡片模板、整行开关和热键标签，`SettingsSearch` 为匹配与高亮提供同源字符位置。`SettingsResultProjection` 临时借用原设置控件并留下原插槽，保留绑定、数据上下文及父级条件显隐与禁用状态；导航、保存、换树、换肤与释放前归还，避免复制编辑器造成多份草稿。结果输入期间不整页重挂。同一行关联的多处改动归组恢复，隐藏或失效的修改仍显示标题与单项恢复入口；底栏独占自动高度，提示换行不遮挡页区。

布局编辑入口先保存设置草稿，再由 `OverlayController` 开启临时位置事务。边框/角手柄移动整叠，按横纵各五条工作区参考线对齐边缘与中心；确认才持久化，取消恢复锚点及右对齐布局缓存。其它保存入口先取消临时事务，避免未确认位置经自动启动、锚点或插件保存漏入配置；退出恢复原穿透策略。

AI 回答经 `CliEntryPanel.AddMarkdown` 创建 `MarkdownView` 原生文档，命令输出仍用 `AddText`。文本可选择，代码块可复制；换肤只更新属性，保留文档与选区。账号、歌词及指标通过 `CardSourceState` 表达新鲜度、失败后旧结果与来源重试，异步结果仍遵循代次及停止校验。

位置编辑交接先停实时预览，成功打开工具窗才隐藏设置窗；隐藏期间禁止重新安排预览，避免旧草稿回调取消位置事务。用户确认、取消或关闭工具窗后返回设置；程序性的事务释放不重新打开设置。绘制与吸附统一读取 `LayoutEditGeometry.Guides`。设置页滚动复用 `SettingsPageScroll`，渐变只覆盖内容列，滚动条在独立上层列；普通页和卡片列表均保留可滚动尾部空间。

Markdown 的排版配置位于 Contracts 的 `StyleSettings.Markdown`；外观页独立 `appearance.markdown` 分区复用表单、下拉与共享数字行，通过类别切换编辑正文、H1–H6 和代码。原生文档仅更新排版属性，保留选区；主题文件支持这八类排版的增量导入与完整导出。

外观包切换在 `AppearanceThemeSection` 完成外观增量落树后，按真实前后差异报告字段集合；修改页复用 `SettingsSection` 样式默认折叠这组字段，提供展开、逐项恢复和整组恢复。草稿历史同时保存设置快照与分组归属，后续手工修改脱离分组，撤销重做时一并恢复；不新增持久化字段或插件接口。行为页锚点用当前文化的往返数值格式回填，避免首次预览把 DPI 小数坐标取整而制造未保存修改。
