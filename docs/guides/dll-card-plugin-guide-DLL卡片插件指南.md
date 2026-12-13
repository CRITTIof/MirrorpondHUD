# DLL 卡片插件开发指南（插件 API v2）

本文面向要在 MirrorpondHUD 里添加**运行时卡片插件**的开发者。插件是一个独立的 .NET 8 WPF 类库（DLL），
通过 `plugins/cards/<id>/manifest.json` 被宿主加载，可以贡献文字卡或富内容卡，并复用宿主的设置页、
热键、拖放、状态存储和 `MirrorpondHUD.UiKit` 里的主题化控件。

> 当前插件 API 版本为 **2**。本文是自包含的制作指南：只读本文即可完成 DLL 卡片，不要求阅读宿主源码。
> 插件必须针对当前 `MirrorpondHUD.Contracts` 重新编译；不保证与旧版编译产物兼容。
> 插件是**可信本地代码**，`AssemblyLoadContext` 只是加载隔离，不是安全沙箱。
>
> **没有热插拔 / 热重载**：安装、更新、删除插件都通过替换插件目录并**重启宿主**生效；
> 没有 `--plugin-dev`，没有插件目录监听，也没有运行期替换注册表。
>
> **9 张内置卡片本身就是 DLL 插件**（`src/Plugins/*`，manifest id `builtin.*`），宿主不再内置任何
> `ICardModule`；你的用户插件和内置插件走同一条加载路径、同一套契约与宿主服务。
>
> **示例工程**：`samples/RuntimeCardExample`（最小文字卡）与 `samples/UiKitGallery`
> （27 个 UiKit 控件类的画廊，用来验证公共控件 API；都不并入宿主构建）。


---

## 0. 内置卡片就是插件

宿主程序集里**没有**任何具体卡片实现：信息与文本 / 数据仪表 / 命令行 / 媒体 / 歌词 / 游戏账号 / AI 对话 / 文件中转站 / 音频可视化
9 张内置卡都在 `src/Plugins/<Name>/` 里，各自编成 `MirrorpondHUD.Cards.<Name>.dll` + `manifest.json`
（id `builtin.*`，`apiVersion=2`）。宿主构建 / 发布时把它们复制到 `<exe>/plugins/cards/builtin.*/`，
启动时和用户插件一起由 `CardPluginLoader.LoadAll()` 加载；干净环境的启动日志是
「已注册卡片模块 9 个（内置 0，运行时插件 9）」。

对你的插件意味着：

- 加载行为、影子复制、manifest 校验、ALC 隔离与内置插件完全一致；
- 内置插件与用户插件走同一条启动加载路径；替换后重启宿主生效；
- 不要依赖「宿主里一定有某个内置卡片类型」——所有卡片（包括内置卡）都经由契约程序集交互；
- 新增内置卡 = 在 `src/Plugins` 新增一个插件工程，不需要改宿主。

## 1. 能力边界

插件可以：

- 新增一种或多种卡片（`ICardModule` / `IRichCardModule`），出现在「添加卡片」菜单里；
- 使用宿主采样数据、时间、按键历史、设置和模板变量渲染文字；
- 用任意 WPF 内容做富卡片（图片、图表、列表、表单、按钮、媒体等）；
- 提供设置数据结构与设置页 UI（`ICardSettingsModule` / `ICardEditorSection`）；
- 声明通用热键（`ICardHotkeySource` / `ICardHotkeyTarget`）；
- 接收拖入 / 提供拖入反馈（`ICardDropTarget` / `ICardDropFeedback`）；
- 读写每张卡片自己的状态文件（`ICardHost`）；
- 使用 `MirrorpondHUD.UiKit` 中主题化的按钮、输入框、列表、状态行、表单控件。

插件不能：

- 直接操作宿主窗口、叠层、毛玻璃、托盘、设置页整体布局；
- 任意注册全局热键、弹系统对话框、打开文件选择器、发托盘通知（目前没有公开服务 API）；
- 访问宿主内部类型或私有状态；
- 突破 ALC 安全边界——插件和宿主同进程、同用户权限。

---

## 2. 工程配置

### 2.1 目标框架

```xml
<TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
<UseWPF>true</UseWPF>
<OutputType>Library</OutputType>
```

插件必须与宿主同 TargetFramework（`net8.0-windows10.0.19041.0`）/ WPF 目标，framework 依赖版本随宿主，否则契约类型无法统一。

### 2.2 引用 Contracts（必须）和 UiKit（可选）

插件**只引用契约程序集**，不要引用宿主 `MirrorpondHUD.dll`：

```xml
<ItemGroup>
  <ProjectReference Include="..\..\src\Contracts\MirrorpondHUD.Contracts.csproj">
    <Private>false</Private>
  </ProjectReference>

  <!-- 需要 CardButton / CardList / CardSlider 等共享控件时再加 -->
  <ProjectReference Include="..\..\src\UiKit\MirrorpondHUD.UiKit.csproj">
    <Private>false</Private>
  </ProjectReference>
</ItemGroup>
```

`Private=false` 表示不要把 Contracts / UiKit 的 DLL 复制进插件目录——运行时由宿主的默认 ALC 提供。
插件自己的第三方依赖可以正常复制到插件目录，由插件的可收集 ALC 加载。

如果插件工程不在宿主源码树里，也可以直接引用**宿主发布目录里的程序集**（不需要源码）：

```xml
<ItemGroup>
  <Reference Include="MirrorpondHUD.Contracts">
    <HintPath>C:\Path\To\MirrorpondHUD\MirrorpondHUD.Contracts.dll</HintPath>
    <Private>false</Private>
  </Reference>
  <Reference Include="MirrorpondHUD.UiKit">
    <HintPath>C:\Path\To\MirrorpondHUD\MirrorpondHUD.UiKit.dll</HintPath>
    <Private>false</Private>
  </Reference>
</ItemGroup>
```

两种方式二选一即可。**不要把 `MirrorpondHUD.Contracts.dll` / `MirrorpondHUD.UiKit.dll` 复制进插件目录**：
它们由宿主默认 ALC 提供；插件目录只放自己的 DLL、manifest 和必要的第三方依赖。

宿主和插件必须使用同一个 `net8.0-windows10.0.19041.0` / WPF 运行时，framework 依赖版本随宿主；不要用 `net8.0`（非 Windows）或其他 TargetFramework。

### 2.3 项目文件完整示例

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
    <UseWPF>true</UseWPF>
    <OutputType>Library</OutputType>
    <Nullable>disable</Nullable>
    <LangVersion>latest</LangVersion>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>MyCard</AssemblyName>
    <RootNamespace>MyCard</RootNamespace>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <DebugType>portable</DebugType>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\Contracts\MirrorpondHUD.Contracts.csproj">
      <Private>false</Private>
    </ProjectReference>
    <ProjectReference Include="..\..\src\UiKit\MirrorpondHUD.UiKit.csproj">
      <Private>false</Private>
    </ProjectReference>
  </ItemGroup>
</Project>
```

（外部工程把两个 `ProjectReference` 换成上面的 `Reference` + `HintPath`；不需要 UiKit 时删掉 UiKit 引用。）


### 2.4 manifest.json

```json
{
  "id": "com.example.my-card",
  "name": "My Card",
  "version": "1.0.0",
  "appVersion": "2.48.1",
  "apiVersion": 2,
  "contractsVersion": "2.45.1",
  "entryType": "MyCard.MyCardModule",
  "assembly": "MyCard.dll",
  "author": "example"
}
```

字段规则：

| 字段 | 规则 |
|---|---|
| `id` | 稳定插件 id，≤100 字符，只允许字母数字与 `.` `-` `_` |
| `name` | 展示名 |
| `version` | **卡片自己的版本**，从 `1.0.0` 开始，按卡片独立递增；不要跟宿主版本联动 |
| `appVersion` | 构建这张卡时匹配的宿主版本；内置卡由 `tools/write-manifests.ps1` 自动写入，第三方插件可省略 |
| `apiVersion` | 必须是 **2** |
| `contractsVersion` | 插件编译时引用的 Contracts 版本（如 `2.45.1`）。缺失视为当前版本；高于宿主时拒绝加载并 Warn，低于宿主时允许但 Warn |
| `entryType` | 入口类型全名，必须实现 `ICardModule`，public 无参构造 |
| `assembly` | 裸 DLL 文件名，不能带路径 |
| `author` | 可选展示信息 |

插件目录：

```text
<exe>/plugins/cards/<id>/         便携目录（推荐）
%LOCALAPPDATA%\MirrorpondHUD\plugins\cards\<id>/   用户级目录
  manifest.json
  MyCard.dll
  MyCard.deps.json
  <依赖>.dll
```

宿主会扫描两个根目录；插件加载前会影子复制到 `%LOCALAPPDATA%\MirrorpondHUD\plugin-cache`，
所以源 DLL 不会被锁住，可以在宿主运行时覆盖/删除。

---

## 3. 最小文字卡

```csharp
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MyCard;

public sealed class MyCardModule : CardModuleBase
{
    public override string Kind => "my-card";
    public override string DisplayName => "我的卡片";
    public override string Icon => "\uE100";
    public override string DefaultContent => "CPU {cpu:0.0}%";
    public override int RefreshIntervalMs(CardSettings config) => 1000;

    public override string Render(CardRenderContext context)
        => $"CPU {context.Snapshot.CpuPercent:0.0}%";
}
```

`Render` 可访问：

- `context.Settings`：全局设置（外观、CLI、采样、行为、热键）；
- `context.Snapshot`：CPU/GPU/内存/磁盘/网络/分区等采样；
- `context.Keys`：按键历史；
- `context.Config`：这张卡片的 `CardSettings`；
- `context.Variables`：模板变量表；
- `context.Render(template)` / `RenderOrDefault(...)`：套用模板。

文字卡可以用 `Context.Render("{time} {cpu:0.0}%")`，也可以自己拼字符串；不要做阻塞 UI 的慢操作。

### 3.1 卡片元数据

`ICardModule` 还可声明：

- `Order`：添加菜单排序；
- `DefaultResident` / `DefaultHotkey`：新卡默认是否常驻 / 呼出热键；
- `IsInteractive`：键盘独占卡片（同时只能有一张）；
- `HandlesOwnDrag`：内容自己处理鼠标拖动；
- `SupportsContent`：是否允许在设置页编辑内容模板；
- `RefreshIntervalMs`：文字卡最小重画间隔。

### 3.2 图标

`Icon` 使用 Lucide 码位（设置页与卡片模块图标统一 Lucide），推荐直接引用 `MirrorpondHUD.Core.Icons`。

| 常量 | 用途 | 常量 | 用途 |
|---|---|---|---|
| `Icons.Terminal` | 命令行 | `Icons.Cpu` | CPU |
| `Icons.Web` / `Icons.App` / `Icons.Game` | 通用应用 | `Icons.Gpu` / `Icons.Ram` / `Icons.Rom` | 硬件 |
| `Icons.Folder` / `Icons.Txt` / `Icons.Image` | 文件 / 文本 / 图片 | `Icons.NetUp` / `Icons.NetDown` | 网络 |
| `Icons.Agent` | AI / 对话 | `Icons.Volume` / `Icons.Microphone` | 音频 |
| `Icons.Add` / `Icons.Search` / `Icons.Trash` / `Icons.Move` | 操作 | `Icons.Video` / `Icons.Clock` / `Icons.Play` / `Icons.PauseMedia` | 媒体 |

也可以直接写任意 Lucide 码位（推荐用 `LucideIcons` 里的常量，或 `LucideIcons.Get("cpu")` 查询）；不要用普通 Unicode emoji，宿主卡片字体里没有对应字形时会变成方框。键帽仍由 Reicon 专门绘制，不要用 Reicon 图标码位充当卡片图标。

---

## 4. 富内容卡

```csharp
using System.Windows;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MyCard;

public sealed class MyRichCard : RichCardModuleBase
{
    public override string Kind => "my-rich-card";
    public override string DisplayName => "我的富卡片";
    public override string Icon => "\uE106";
    public override bool NeedsMouseInput => true;

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        var panel = new System.Windows.Controls.StackPanel();
        panel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = $"CPU {context.Snapshot.CpuPercent:0.0}%"
        });
        return panel;
    }
}
```

宿主负责：

- 把 `FrameworkElement` 放进卡片窗口；
- 卡片外壳的背景、毛玻璃、圆角、阴影、点击穿透；
- 调用 `UpdateContent`、`OnVisibilityChanged`、`OnZOrderChanged`；
- 在配置变化时重建内容（实现了 `ICardStyleAware` 时优先就地换肤）。

富内容卡建议把 UI 做成可重建的轻量控件；视频/动图/后台任务要在 `OnVisibilityChanged`
或 `ICardModuleLifetime.OnPluginUnloading` 里停掉。

### 4.1 `NeedsMouseInput`

- `false`：纯展示卡，窗口默认点击穿透；
- `true`：卡片内按钮/输入框/滑块可点，但卡片会挡住下方桌面。

---

## 5. 设置与表单控件

### 5.1 设置数据用 `CardSettings.Extras`

```csharp
public sealed class MySettings
{
    public bool Enabled = true;      // 必须是 public field，不能是属性
    public double Volume = 0.5;
    public string Mode = "Auto";
}

public override void InitializeCard(CardSettings config)
{
    MySettings settings = config.ExtrasAs<MySettings>("my-card");
    settings.Volume = Math.Max(0, Math.Min(1, settings.Volume));
    config.SetExtras("my-card", settings);
}
```

> `MirrorpondHUD.Core.Json` 通过反射写 **public 字段**，不写属性。DTO 用自动属性会静默丢失。
> 支持的类型：`string` / `bool` / 整数 / `double` / `float` / `decimal` / `enum`（存字符串）、
> `List<T>` / `T[]`、`Dictionary<string, object>` 以及只含 public field 的嵌套 DTO。不要用 `DateTime`、
> `Color`、WPF 控件等无法 JSON 往返的类型。
>
> 从磁盘读进来时 `Extras` 里是原始 JSON 节点；`ExtrasAs<T>` 返回绑定后的实例（可能是副本），
> 修改后必须 `config.SetExtras(key, dto)` 写回，否则不会保存。

### 5.2 设置页 UI：`ICardEditorSection`

```csharp
using System;
using System.Windows;
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

public sealed class MyEditor : ICardEditorSection
{
    public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
    {
        MySettings data = config.ExtrasAs<MySettings>("my-card");

        var form = new CardSettingsForm();
        var volume = form.AddSlider("音量", 0, 1, data.Volume);
        var enabled = form.AddToggle("启用", data.Enabled);
        var mode = form.AddSelect("模式", new[] { "Auto", "Manual" }, data.Mode);

        volume.ValueChanged += value =>
        {
            data.Volume = value;
            config.SetExtras("my-card", data);
            onChanged();
        };
        enabled.Checked += (s, e) => { data.Enabled = true; config.SetExtras("my-card", data); onChanged(); };
        enabled.Unchecked += (s, e) => { data.Enabled = false; config.SetExtras("my-card", data); onChanged(); };
        mode.SelectionChanged += value =>
        {
            data.Mode = value;
            config.SetExtras("my-card", data);
            onChanged();
        };

        form.ApplyStyle(settings.Style, settings.Overlay.CornerRadius);
        return form;
    }
}
```

模块同时实现 `ICardEditorSection` 即可自动在设置页出现自定义区块。还可以实现：

- `ICardSettingsValidator.Validate(config)`：返回错误文案或 null；
- `ICardSummary.Summary(config)`：设置页标题右侧摘要；
- `ICardSettingsModule.InitializeCard(config)`：补默认值、夹紧范围。

### 5.3 设置编辑器必须用 UiKit 表单控件（P9）

设置页里的卡片设置区块由 **设置页自己的调色板** 驱动，不是卡片本体的主题：

- 宿主传给 `CreateEditor` 的 `Settings` 是副本，其中 `Style` 已替换为设置页配色
  （浅色 / 深色设置页各自的 TextPrimary、CardBg、Accent…），`Overlay.CornerRadius` 换成设置页内层圆角；
- 因此**禁止**在 `CreateEditor` 里 `new TextBlock / TextBox / CheckBox / ComboBox` 后手写颜色，
  也不要拿 `settings.Style.Foreground` 去自绘样式。浅色设置页里会变成“浅色文字压浅色底”，
  换外观包时也不会跟着更新；
- 一律使用 UiKit 的 `CardSettingsForm` / `CardToggle` / `CardTextBox` / `CardSelect` /
  `CardSlider` / `CardNumberInput` 等 `ICardFormControl` 控件，并在末尾调用
  `form.ApplyStyle(settings.Style, settings.Overlay.CornerRadius)`；
- 路径选择行（工作目录 / 本地文件 / 目标目录）统一用 UiKit 的 `CardPathRow`（`CardPathTarget.File` / `Folder`，可选 `filter` 与 `withReset`），只订阅 `PathChanged`；不要手拼 `TextBox` + 「选择…」按钮。
- 确实需要自绘（媒体预览、列表等）时，至少实现 `ICardFormControl` 并在 `ApplyStyle` 里
  重设全部颜色；否则设置页切换明暗 / 外观包时，宿主只能整块重建你的编辑器（会丢焦点与滚动位置）。

```csharp
public FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged)
{
    var form = new CardSettingsForm();
    form.AddToggle("显示单位", ...);
    form.AddSelect("模式", new[] { "Auto", "Manual" }, ...);
    form.ApplyStyle(settings.Style, settings.Overlay.CornerRadius);   // 必须
    return form;
}
```

---

## 6. `MirrorpondHUD.UiKit` 控件（表单 / 媒体 / 数据展示）

`MirrorpondHUD.UiKit` 的控件都使用卡片外观令牌；内容控件在创建 / `ApplyStyle` 时调用：

```csharp
control.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);
```

### 6.0 基础控件索引

| 控件 | 常用 API | 用途 |
|---|---|---|
| `CardIcon` | `CardIcon(LucideIcons.X)`、`Size`、`Icon`、`ApplyStyle` | Lucide 图标（ISC）；详见 §6.6.7 |
| `CardButton` | `new CardButton(text, CardButtonTone.Normal/Primary/Danger)`、`Text`、`Click`、`ApplyStyle` | 卡片内按钮 |
| `CardTextBox` | `Text`、`KeyDown`、`ApplyStyle` | 单行输入框 |
| `CardInput` | `Text`、`Placeholder`、`Submitted`、`TextChanged`、`Submit`、`Clear`、`FocusInput`、`SetError`、`ApplyStyle` | 带提交 / 错误态的输入行 |
| `CardList` | `Items`、`ItemsSource`、`ItemTemplate`、`SelectedItem`、`SelectedItems`、`SelectionMode`、`ItemActivated`、`SetEmptyText`、`ApplyStyle(style, cli)` | 虚拟化列表 |
| `CardStatus` | `SetText(text, CardStatusKind)`、`SetBusy`、`SetProgress`、`ApplyStyle` | 状态 / 进度 / 错误行 |
| `CardSourceState` | `Begin`、`Succeed`、`Fail`、`CancelLoading`、`Describe`、`RegisterRetry` / `RequestRetry` | 新鲜度状态与按稳定卡片 ID 路由的重试；旧结果由调用方保留 |
| `MarkdownView` | `Text`、`ApplyStyle(style)`；`CliEntryPanel.AddMarkdown(text)` | 原生文档支持标题、段落、粗斜体、列表、引用、分隔线、表格、代码与安全链接；文字可选择，代码可复制，换肤保留选区；`style.Markdown` 为正文、H1–H6、代码提供独立排版 |
| `CardHeader` | `Title`、`Badge`、`Actions.Add(text, click, tone, tooltip)`、`ApplyStyle` | 标题 + 动作按钮 |
| `CardDropOverlay` | `Show(count|text, accepted)`、`Hide`、`ApplyStyle` | 拖入高亮层 |
| `CardSlider` | `Value`、`Minimum`、`Maximum`、`Step`、`ValueChanged` | 数值滑块 |
| `CardToggle` | `IsChecked`、`Checked` / `Unchecked` | 开关 |
| `CardSelect` | `ItemsSource`、`SelectedItem`、`SelectedIndex`、`SelectionChanged` | 下拉 |
| `CardNumberInput` | `Value`、`Minimum`、`Maximum`、`ValueChanged` | 数字输入 |
| `CardColorPicker` | `Value`、`ValueChanged` | 颜色选择 |
| `CardSegmentedControl` | `Items`、`SelectedIndex`、`SelectedItem`、`SelectionChanged` | 分段选择 |
| `CardFormRow` / `CardSettingsForm` | `AddSlider` / `AddToggle` / `AddSelect` / `AddNumber` / `AddColor` / `AddSegmented` / `AddDescription` / `AddDivider` | 声明式设置表单 |
| `CardMediaView` + `MediaSettings` | `Bind(settings)`、`Play/Pause`、`ShowPoster`、`HandleHotkey`、`ApplyStyle` | 图片 / 动图 / 视频 |
| `CardTable` | `AddColumn` / `AddRow` / `ItemsSource` / `SortBy` / `SelectedItem` / `SelectionMode` / `ItemActivated` / `SetEmptyText` | 虚拟化表格 |
| `CardBadge` / `CardTag` / `CardMetricTile` | `Text` / `Tone` / `Value` / `Trend` / `ApplyStyle` | 徽标 / 标签 / 指标块 |
| `CardGauge` | `Value`、`Label`、`Unit`、`ValueFormat`、`Tone`、`ApplyStyle` | 仪表（240° 圆弧；**没有 `Cap` / `Shape`**） |
| `CardProgressRing` | `Value`、`Label`、`Unit`、`ValueFormat`、`Cap`、`Shape`、`ApplyStyle` | 圆环（`Shape` 选直角/圆角/分段，见 §数据展示控件） |
| `CardSparkline` / `CardLineChart` / `CardBarChart` | `SetValues` / `Series` / `Labels` / `ApplyStyle` | 趋势 / 折线 / 柱状 |
| `CardTree` / `CardTimeline` | `AddRoot` / `Add` / `SelectedItem` / `ItemActivated` / `ApplyStyle` | 树 / 时间线 |
| `CardModal` / `CardDialog` | `Show(host)` / `ShowAsync(host)` / `Close` / `ApplyStyle` | 卡片内模态 |
| `CardPopover` / `CardTooltip` | `ShowAt(target)` / `Attach(target)` / `Close` / `Detach` | 浮层 / 悬停提示 |
| `CardContextMenu` | `Add` / `AddSeparator` / `AddHeader` / `ShowAt(target)` / `ApplyStyle` | 右键菜单 |
| `CardToast` | `CardToast.Show(host, text, tone, duration, actionText, action)` / `Dismiss` | 非阻塞通知 |

控件全部在命名空间 `MirrorpondHUD.Ui.Controls`；媒体控件在
`MirrorpondHUD.Ui.Controls.Media`（`CardMediaView` / `MediaSettings`）。


所有表单控件都在 `MirrorpondHUD.Ui.Controls`，实现 `ICardFormControl`：

```csharp
public interface ICardFormControl
{
    void ApplyStyle(StyleSettings style, double cornerRadius);
}
```

| 控件 | 主要 API | 用途 |
|---|---|---|
| `CardSlider` | `CardSlider(label, min, max, value)`、`Value`、`ValueChanged` | 音量 / 透明度 / 阈值 |
| `CardToggle` | `CardToggle(text)`、`IsChecked`、`Checked`/`Unchecked` | 开关 |
| `CardSelect` | `CardSelect(label, options)`、`SelectedItem`、`SelectionChanged` | 下拉选择 |
| `CardNumberInput` | `CardNumberInput(label, value, min, max)`、`Value`、`ValueChanged` | 数值 |
| `CardColorPicker` | `CardColorPicker(label, "#FF2F6FEB")`、`Value`、`ValueChanged` | 颜色 |
| `CardSegmentedControl` | `CardSegmentedControl(label, options)`、`SelectedIndex`、`SelectionChanged` | 分段选择 |
| `CardFormRow` | `new CardFormRow(label, content)` | 一行标题 + 控件 |
| `CardPathRow` | `new CardPathRow(label, CardPathTarget.File / Folder, filter, withReset)`、`Path`、`DefaultPath`、`PathChanged` | 路径选择行（文件 / 文件夹） |
| `CardSettingsForm` | `AddRow` / `AddSlider` / `AddToggle` / `AddSelect` / `AddNumber` / `AddColor` / `AddSegmented` / `AddDescription` / `AddDivider` | 声明式设置表单 |

`CardSettingsForm.ApplyStyle(style, cornerRadius)` 会递归应用到所有行和控件。

### 6.1 主题与换肤

卡片外壳由宿主绘制，插件内容区需要自己处理样式。推荐：

```csharp
public sealed class MyRichCard : RichCardModuleBase, ICardStyleAware
{
    CardSettingsForm _form;

    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        _form = new CardSettingsForm();
        _form.AddSlider("音量", 0, 1, 0.5);
        _form.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);
        return _form;
    }

    public void ApplyStyle(FrameworkElement content, CardRenderContext context)
    {
        var form = content as CardSettingsForm;
        if (form != null) form.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);
    }
}
```

其他主题工具：

- `ThemeResolver.Resolve(StyleSettings)` → `ThemeTokens`（Accent/Danger/Muted/Border/Panel/Scrollbar/MonoFont）；
- `CardPalette.TryColor / WithAlpha / Brush / ResolveFont`；
- `CliScrollBars.Apply(scrollViewer, thumb, hot)` 统一滚动条；
- `CardList` / `CardStatus` / `CardButton` / `CardInput` 等自带 `ApplyStyle`。

---

### 6.2 媒体控件（UiKit）

媒体卡片的图片 / 动图 / 视频渲染控件从宿主 `MediaView` 迁入 UiKit，更名为 `CardMediaView`，命名空间
`MirrorpondHUD.Ui.Controls.Media`，同目录还有 `MediaSettings` / `GifAnimator` / `FfmpegPlayer` / `VideoWindow` /
`WaveOutPlayer` / `Decoders`。插件要用媒体能力时引用 UiKit 即可：

```csharp
using MirrorpondHUD.Ui.Controls.Media;

var view = new CardMediaView();
var media = new MediaSettings { Path = "C:\\media\\a.mp4", Fit = "Cover", Loop = true, Muted = true };
media.Normalize();
view.Bind(media);
```

`CardMediaView` 负责文件名行、进度条与圆角内边距；视频子窗口会贴到卡片上（分层窗口画不出 `MediaElement`），
因此视频区域的鼠标事件归子窗口。`MediaCard` 内置插件就是使用它实现的。

### 6.3 数据展示控件（UiKit）

面向监控、行情、日志、任务、文件列表这类信息密度高的卡片。全部实现
`ApplyStyle(StyleSettings style, double cornerRadius)`，换肤时逐个调用即可。

| 控件 | 主要 API | 用途 |
|---|---|---|
| `CardTable` | `AddColumn` / `AddRow` / `ItemsSource` / `SortBy` / `SelectedItem` / `SelectionMode` / `ItemActivated` / `SetEmptyText` | 虚拟化表格：表头、列宽、点击表头排序、单选/多选、空态 |
| `CardBadge` | `new CardBadge(text, tone)`、`Text`、`Tone` | 状态、计数、只读标记 |
| `CardTag` | `new CardTag(text, tone)`、`Removable`、`Removed` | 胶囊标签；可带“×”移除 |
| `CardMetricTile` | `Title` / `Value` / `Unit` / `Delta` / `Caption` / `Icon` / `Trend` / `Tone` | 监控 KPI 块：大数值 + 趋势 |
| `CardGauge` | `Value` / `Minimum` / `Maximum` / `Label` / `Unit` / `ValueFormat` | 240° 单值仪表 |
| `CardProgressRing` | `Value` / `Label` / `ShowValue` / `RingThickness` / `ValueFormat` / `Cap` / `Shape` | 圆环进度 / 配额 / 完成度；`Shape` 见下 |
| `CardProgressBar` | `Value`（0–1）/ `Shape` / `ForcedSegmented` / `BarThickness` / `SquareCap` / `ApplyStyle` | 单条进度：`Shape` 见下；旧属性保留兼容 |
| `CardInlineRing` | `Label` / `Value` / `Minimum` / `Maximum` / `ValueText` / `FractionMode` / `Shape` / `Tone` / `RingSize` / `RingThickness` / `ApplyStyle` | 紧凑圆环：左侧项目名 + 百分数/分数 + 右侧 30–36 DIP 小圆环，适合账号数据行 |

进度条 / 圆环的几何形态统一用 `CardMeterShape`（`MirrorpondHUD.Ui.Controls`）：

```csharp
public enum CardMeterShape { Auto, Square, Round, Segmented }
```

- `Auto`（默认）：沿用旧行为——进度条跟随「终末地视觉 → 分段进度」，圆环沿用 `Cap`（默认 `Round`）。
- `Square`：实心直角条 / 直角环（`PenLineCap.Square`）。
- `Round`：实心圆角条 / 圆角环（半圆端头）。
- `Segmented`：28 段直角块 / 28 段直角环（段间留缝，轨道也分段）。

`CardProgressBar.Shape` 优先级：显式 `Shape` → `ForcedSegmented` → 全局 `ProgressShape` 令牌 → 旧「分段进度」开关；
`CardProgressRing.Shape` 的 `Auto` 回落到 `Cap`，`Square`/`Round` 覆盖线帽，`Segmented` 忽略线帽。
`CardInlineRing.Shape` 直接转发给内层 `CardProgressRing`；`FractionMode=true` 显示 `181/199`，
`ValueText` 赋非空字符串可固定显示文本，赋 null/空串恢复自动文本。

表格示例（`CardTableItem` 按列下标放 Cells；也可以用 `ItemsSource` + 自定义列 `Value`）：

```csharp
using MirrorpondHUD.Ui.Controls;

var table = new CardTable { Width = 340, Height = 180 };
table.AddColumn("文件", null, null, new GridLength(1, GridUnitType.Star));
table.AddColumn("状态", null, null, new GridLength(72));
table.AddColumn("大小", null, null, new GridLength(72), TextAlignment.Right);
table.AddRow("MirrorpondHUD.exe", "运行中", "1.8 MB");
table.AddRow("mirrorpond.log", "写入", "248 KB");
table.SortBy(0, false);
table.SelectionMode = SelectionMode.Extended;
table.ItemActivated += item => { /* CardTableItem.Tag 或自定义数据 */ };
table.SetEmptyText("暂无文件");
table.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);
```

指标块 / 仪表示例：

```csharp
var cpu = new CardMetricTile("CPU", "42")
{
    Unit = "%", Delta = "+3.2", Caption = "较上次",
    Trend = CardMetricTrend.Up, Tone = CardBadgeTone.Accent
};
cpu.ApplyStyle(style, cornerRadius);

var gauge = new CardGauge { Value = 62, Label = "CPU", Unit = "%" };
gauge.ApplyStyle(style, cornerRadius);

var ring = new CardProgressRing { Value = 76, Label = "完成" };
ring.ApplyStyle(style, cornerRadius);

// 三种形态可随卡片任意选：Auto / Square / Round / Segmented。
var segmentedRing = new CardProgressRing
{
    Value = 76, Label = "分段", Shape = CardMeterShape.Segmented
};
segmentedRing.ApplyStyle(style, cornerRadius);

// 紧凑圆环：左侧项目名，右侧 34 DIP 小圆环；分数模式显示 181/199。
var sanity = new CardInlineRing("理智")
{
    Value = 181, Maximum = 199, FractionMode = true,
    Shape = CardMeterShape.Square
};
sanity.ApplyStyle(style, cornerRadius);
```

说明：

- `CardTable` 内部使用 `ListCollectionView` + 虚拟化 `ListBox`，数据量大时只创建可视行；
- 排序默认按 `CardTableItem.Cells[i]` 或列 `SortKey` 比较，点表头会切换升/降序并触发 `SortChanged`；
- `CardTable` / `CardGauge` / `CardProgressRing` 都是 UiKit 控件，不依赖宿主；`CardBadge` / `CardTag` / `CardMetricTile` 可放在任意卡片内容里；
- 这些控件只做数据展示，交互浮层（Dialog / Popover / ContextMenu / Toast）由 6.5 的控件承担。

### 6.4 图表 / 树 / 时间线（UiKit）

面向历史采样、流量、行情、进程树、命令历史、任务时间线。全部控件都实现
`ApplyStyle(StyleSettings style, double cornerRadius)`，并且是自绘 `FrameworkElement`
或主题化 ItemsControl，不依赖宿主窗口。

| 控件 | 主要 API | 用途 |
|---|---|---|
| `CardSparkline` | `SetValues` / `Add` / `Values` / `AutoScale` / `Minimum` / `Maximum` / `Fill` | 极简趋势线，无坐标轴 |
| `CardLineChart` | `Series`（`CardChartSeries`）/ `Labels` / `ShowGrid` / `ShowLegend` / `ShowYLabels` / `ShowXLabels` / `ValueFormat` | 多序列折线 / 面积图 |
| `CardBarChart` | `Series` / `Labels` / `ShowGrid` / `ShowLegend` / `ShowYLabels` / `ShowXLabels` | 分组柱状图 |
| `CardTree` | `Roots` / `AddRoot` / `SelectedItem` / `SelectionChanged` / `ItemActivated` / `ExpandAll` | 主题化树：进程树、目录树、JSON |
| `CardTimeline` | `Items` / `Add(time, title, detail, tone, icon)` / `Count` / `ScrollToEnd` / `ItemActivated` | 时间线：日志、命令历史、任务事件 |

```csharp
using MirrorpondHUD.Ui.Controls;

var spark = new CardSparkline { Width = 320, Height = 40, Fill = true };
spark.SetValues(new double[] { 12, 18, 14, 22, 28, 24, 31 });
spark.ApplyStyle(style, cornerRadius);

var line = new CardLineChart { Width = 480, Height = 220 };
line.Series = new List<CardChartSeries>
{
    new CardChartSeries("CPU")  { Values = new List<double> { 12, 30, 24, 55, 40 } },
    new CardChartSeries("内存") { Values = new List<double> { 40, 42, 44, 47, 50 } }
};
line.Labels = new List<string> { "00", "05", "10", "15", "20" };
line.ApplyStyle(style, cornerRadius);

var tree = new CardTree { Width = 300, Height = 200 };
var root = tree.AddRoot("MirrorpondHUD");
root.Add("Cards").Add("CardTable");
root.Add("Contracts");
tree.ApplyStyle(style, cornerRadius);

var timeline = new CardTimeline { Width = 360, Height = 200 };
timeline.Add("14:01", "启动完成", "已注册 6 个插件", CardTimelineTone.Accent);
timeline.Add("14:03", "警告", "媒体解码器回退", CardTimelineTone.Warning);
timeline.ApplyStyle(style, cornerRadius);
```

说明：

- 图表颜色来自 `ThemeTokens.Accent / Danger / Muted / Border`，`CardChartSeries.Color` 可覆盖；
- 空数据、`NaN` / `Infinity`、宽高 < 2 都不会抛异常；
- `CardTree` / `CardTimeline` 用回收式虚拟化容器，只创建可视行；深层树只保证顶层虚拟化；
- 直接修改 `Series` / `Values` 的 live List 不会自动重绘，改完调用 `SetValues` / `Add` / 重新赋值
  `Series` 或 `ApplyStyle` 触发 `InvalidateVisual`；
- 没有独立的“成功色”令牌，`CardTimelineTone.Success` 复用 Accent。

### 6.5 浮层与交互（UiKit）

数据控件让卡片“好读”，浮层控件让卡片“能操作”。配合 `ICardActivation`（卡片呼出 / 收起）和
`NeedsMouseInput`（关闭点击穿透），卡片可以从展示型升级成可操作的小应用。全部用卡片内 / 独立 Popup
的主题化控件，不建议用系统 `MessageBox`。

| 控件 | 主要 API | 用途 |
|---|---|---|
| `CardModal` | `Body` / `Show(host)` / `Close()` / `IsOpen` / `CloseOnBackdropClick` / `Closed` | 卡片内模态遮罩 + 居中面板；Esc / 点遮罩关闭 |
| `CardDialog` | `Title` / `Message` / `Buttons`（Ok / OkCancel / YesNo）/ `Task<bool> ShowAsync(host)` / `DialogResult` | 确认、删除、表单前确认 |
| `CardPopover` | `Content` / `ShowAt(target)` / `Close()` / `ApplyStyle` | 锚定详情面板 / 二级菜单 |
| `CardTooltip` | `Text` / `DelayMs` / `Attach(target)` / `Detach()` | 截断文本、图标说明、悬停提示 |
| `CardContextMenu` | `Add(text, action, shortcut, danger)` / `AddSeparator()` / `AddHeader()` / `ShowAt(target)` | 主题化右键菜单 |
| `CardToast` | `CardToast.Show(host, text, tone, duration, actionText, action)` / `Dismiss()` | 非阻塞反馈：已复制、保存失败、可撤销 |

```csharp
using MirrorpondHUD.Ui.Controls;

// 确认删除：卡片根 Grid 作为 host，模态层会盖住卡片内容
var dialog = new CardDialog
{
    Title = "删除这张卡片？",
    Message = "卡片配置与状态会一起删除，无法撤销。",
    Buttons = CardDialogButtons.YesNo,
    OkText = "删除",
    CancelText = "取消"
};
dialog.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);
bool ok = await dialog.ShowAsync(this);   // this = 卡片内容的根 Panel

// 非阻塞反馈
CardToast.Show(this, "已复制 3 个文件路径", CardToastTone.Success, 2500);

// 右键菜单
var menu = new CardContextMenu();
menu.Add("打开", () => OpenFile(), "Enter");
menu.Add("复制路径", () => CopyPath());
menu.AddSeparator();
menu.Add("删除", () => DeleteFile(), null, danger: true);
menu.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);
menu.ShowAt(targetElement);
```

说明：

- `CardModal` / `CardDialog` 必须加在**卡片内容根 `Panel`**（Grid / StackPanel）里，才能覆盖内容区；
- `CardPopover` / `CardTooltip` / `CardContextMenu` 是 WPF `Popup` / `ContextMenu`（独立 HWND），
  目标元素必须已进入可视树；关闭 / 卡片销毁时要调 `Close()` / `Detach()` / `Dismiss()`，避免残留窗口和定时器；
- `CardToast.Show` 会自动加入宿主、底部居中、按顺序向上堆叠并自动消失；点击 Action 只执行回调，不自动关闭；
- `CardDialog` 的 Enter = 确认、Esc = 取消；重复 `ShowAsync` 返回同一个 Task，不会叠出第二层遮罩；
- 浮层颜色 / 字体走 `StyleSettings`，弹窗外框固定为 8 DIP 圆角，`CardContextMenu` 的条目是自绘模板，不使用系统白底；
- `CardToastTone.Success` 用内定绿色，Warning 用内定黄色。

### 6.6 控件详解（API / 行为 / 示例）

这一节按控件组补充常用属性、事件、行为边界和完整用法；所有控件都在
`MirrorpondHUD.Ui.Controls`（媒体控件在 `MirrorpondHUD.Ui.Controls.Media`）。
`ApplyStyle(style, cornerRadius)` 是统一换肤入口。

#### 6.6.1 基础控件

| 控件 | 构造 / 关键成员 | 行为与注意 |
|---|---|---|
| `CardButton` | `new CardButton(text, CardButtonTone)`；`Tone`、`Text`、`IsEnabled`、`Click` | `Primary` / `Danger` 只改描边与文字色；默认透明底；`ApplyStyle` 换字体 / 圆角 |
| `CardTextBox` | `Text`、`KeyDown`、`ApplyStyle` | 单行输入；回车 / Esc 由调用方处理；需要占位符 / 提交事件用 `CardInput` |
| `CardInput` | `Text`、`Placeholder`、`IsReadOnly`、`Submitted`、`TextChanged`、`Submit()`、`Clear()`、`FocusInput()`、`SetError(bool)` | 回车触发 `Submitted`；`SetError` 显示错误描边；不要同时用 `CardTextBox` 重复造轮子 |
| `CardList` | `Items`、`ItemsSource`、`ItemTemplate`、`SelectionMode`、`SelectedItem`、`SelectedItems`、`ItemActivated`、`SetEmptyText`、`Inner`、`ApplyStyle(style, cli)` | 回收式虚拟化；行内容由 `ItemTemplate` / 直接放控件决定；`ItemActivated` 双击或回车 |
| `CardStatus` | `SetText(text, CardStatusKind)`、`SetBusy(bool)`、`SetProgress(double?)`、`ApplyStyle(style)` | `CardStatusKind`：Normal / Info / Success / Warning / Error / Busy；Busy 自带转圈定时器 |
| `CardHeader` | `Title`、`Badge`、`Actions.Add(text, click, tone, tooltip)` | 标题 + 计数徽标 + 右侧按钮；`Actions` 是 `CardToolbar` |
| `CardToolbar` | `Add(...)`、`ApplyStyle` | 一排等间距 `CardButton`；适合标题栏操作 |
| `CardDropOverlay` | `Show(count, accepted)`、`Show(text, accepted)`、`Hide()`、`ApplyStyle` | 拖入时覆盖在列表上；配合 `ICardDropTarget` / `ICardDropFeedback` |

```csharp
var input = new CardInput { Placeholder = "输入命令，回车提交" };
input.Submitted += text => Run(text);
input.ApplyStyle(style, cornerRadius);

var status = new CardStatus();
status.SetText("已复制 3 个文件路径", CardStatusKind.Success);
status.SetProgress(null);
status.ApplyStyle(style);

var header = new CardHeader("文件中转站") { Badge = "12 个文件" };
header.Actions.Add("清空", ClearAll, CardButtonTone.Danger, "不删除源文件");
header.ApplyStyle(style, cornerRadius);
```

`CardList` 的 `ItemTemplate` 建议在 XAML 里定义（代码构造 DataTemplate 比较啰嗦）：

```xml
<controls:CardList x:Name="Files" SelectionMode="Extended">
  <controls:CardList.ItemTemplate>
    <DataTemplate>
      <Grid>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width="*"/>
          <ColumnDefinition Width="Auto"/>
        </Grid.ColumnDefinitions>
        <TextBlock Text="{Binding Name}" TextTrimming="CharacterEllipsis"/>
        <TextBlock Grid.Column="1" Text="{Binding Size}" Opacity="0.55"/>
      </Grid>
    </DataTemplate>
  </controls:CardList.ItemTemplate>
</controls:CardList>
```

```csharp
files.ItemsSource = items;               // 有 INotifyCollectionChanged 时自动跟随
files.ItemActivated += item => Open(item);
files.SetEmptyText("把文件拖进来");
files.ApplyStyle(style, settings.Cli);
```

#### 6.6.2 表单控件

| 控件 | 主要构造 / 属性 | 事件 / 方法 |
|---|---|---|
| `CardSlider` | `CardSlider(label, min, max, value)`；`Value`、`Minimum`、`Maximum`、`Step`、`ValueFormat` | `ValueChanged(double)`；`ApplyStyle` |
| `CardToggle` | `CardToggle(text)`；`Text`、`IsChecked` | 标准 `Checked` / `Unchecked`；`ApplyStyle` |
| `CardSelect` | `CardSelect(label, options)`；`ItemsSource`、`SelectedItem`、`SelectedIndex` | `SelectionChanged(string)`；`ApplyStyle` |
| `CardNumberInput` | `CardNumberInput(label, value, min, max)`；`Value`、`ValueFormat` | `ValueChanged(double)`；回车 / 失焦提交 |
| `CardColorPicker` | `CardColorPicker(label, "#AARRGGBB")`；`Value` | `ValueChanged(string)`；非法颜色回退 |
| `CardSegmentedControl` | `CardSegmentedControl(label, options)`；`Items`、`SelectedIndex`、`SelectedItem` | `SelectionChanged(int, string)`；`SetItems` / `Select` |
| `CardFormRow` | `new CardFormRow(label, content)`；`Label` | 一行标题 + 内容 |
| `CardSettingsForm` | `AddRow` / `AddSlider` / `AddToggle` / `AddSelect` / `AddNumber` / `AddColor` / `AddSegmented` / `AddDescription` / `AddDivider` | `ApplyStyle` 递归换肤 |

```csharp
var form = new CardSettingsForm();
var volume = form.AddSlider("音量", 0, 1, data.Volume);
var enabled = form.AddToggle("启用", data.Enabled);
var speed = form.AddNumber("刷新间隔", data.Interval, 100, 10000);
volume.ValueChanged += v => { data.Volume = v; Save(); };
enabled.Checked += (s, e) => { data.Enabled = true; Save(); };
enabled.Unchecked += (s, e) => { data.Enabled = false; Save(); };
speed.ValueChanged += v => { data.Interval = v; Save(); };
form.ApplyStyle(style, cornerRadius);
```

`CardSettingsForm` 只是布局辅助；它不会自动把值写回 `Config.Extras`，每个 `ValueChanged` / `Checked`
里要自己 `SetExtras` 并调用 `onChanged()`。

#### 6.6.3 媒体控件

`CardMediaView` 是 UiKit 的图片 / 动图 / 视频控件：

| 成员 | 说明 |
|---|---|
| `Bind(MediaSettings)` | 绑定文件 / 缩放 / 循环 / 静音 / 速度 / 解码器；同路径重绑保留播放状态 |
| `MediaPath` / `LoadedPath` / `HasVideo` | 当前设置路径、实际加载路径、是否视频 |
| `Play()` / `Pause()` / `TogglePlayPause()` | 播放状态 |
| `SeekBy(seconds)` / `ChangeSpeed(delta)` | 视频跳转 / 变速 |
| `ShowPoster(path)` | 视频首帧封面（截图路径） |
| `HandleHotkey(action)` | 处理 `media.play-pause` / `media.forward` 等 |
| `RaiseVideo()` | 卡片重新置顶后把视频子窗口抬回来 |
| `LayoutChanged` | 内容尺寸变化，宿主可据此重新布局 |
| `ApplyStyle(style, cornerRadius)` / `Dispose()` | 换肤 / 释放解码器、音频、子窗口 |

`MediaSettings` 主要字段：`Path`、`Fit`（Contain / Cover / Fill / None）、`Width` / `Height`、
`Opacity`、`Loop`、`Autoplay`、`Muted`、`Speed`、`Rounded`、`Decoder`（Auto / BuiltIn / FFmpeg）、
`DecoderPath`。视频使用独立子窗口，不能假设它被卡片裁剪；卡片销毁时必须 `Dispose()`。

#### 6.6.4 数据展示控件

`CardTable`：

| 成员 | 说明 |
|---|---|
| `Columns` / `AddColumn(header, value, sortKey, width, alignment)` | 列定义；`Value` 返回单元格文本，`SortKey` 返回排序键 |
| `Rows` / `AddRow(params object[])` | 用 `CardTableItem` 的按列 Cells 添加行 |
| `ItemsSource` | 自定义数据源；配合列 `Value` / `SortKey` |
| `SortBy(index, descending)` / `SortColumnIndex` / `SortDescending` / `SortChanged` | 代码排序；点表头也走这里 |
| `SelectionMode` / `SelectedItem` / `SelectedIndex` / `SelectedItems` / `SelectionChanged` | 单选 / 多选 |
| `ItemActivated` / `GetItem(index)` / `Count` / `IsEmpty` | 双击/回车激活、按视图顺序取项、统计、空态 |
| `SetEmptyText` / `ScrollToEnd` / `ApplyStyle` | 空态、滚动、换肤 |

```csharp
var table = new CardTable { Width = 420, Height = 180 };
table.AddColumn("名称", null, null, new GridLength(1, GridUnitType.Star));
table.AddColumn("状态", null, null, new GridLength(90));
table.AddColumn("大小", null, null, new GridLength(80), TextAlignment.Right);
table.AddRow("MirrorpondHUD.exe", "运行中", "1.8 MB");
table.AddRow("mirrorpond.log", "写入", "248 KB");
table.SortBy(0, false);
table.SelectionMode = SelectionMode.Extended;
table.ItemActivated += item => { var row = item as CardTableItem; Open(row); };
table.SetEmptyText("暂无文件");
table.ApplyStyle(style, cornerRadius);
```

`CardTable` 不提供单元格编辑 / 自定义单元格控件；需要在 `ItemsSource` 之外自行放控件时，
用 `CardList` + `ItemTemplate` 更灵活。

`CardBadge` / `CardTag` / `CardMetricTile`：

- `CardBadge(text, tone)`：单行徽标；`Tone` 取 `CardBadgeTone`；
- `CardTag(text, tone)`：胶囊标签；`Removable` + `Removed` 支持“×”移除；
- `CardMetricTile(title, value)`：`Unit` / `Delta` / `Caption` / `Icon` / `Tone` / `Trend`
  （`CardMetricTrend`：None / Up / Down / Flat）；`SetValue(value, delta, caption)` 一次刷新。

`CardGauge` / `CardProgressRing`：

- `Value` / `Minimum` / `Maximum` / `Label` / `Unit` / `ValueFormat` / `Tone`；
- Gauge 是 240° 圆弧，Ring 是完整圆环；`ValueFormat` 用 .NET 数字格式（Ring 默认 `0'%'`）；
- 值越界会夹在 0–1 的绘制比例里，不会抛异常。

#### 6.6.5 图表 / 树 / 时间线

`CardSparkline`：`Values` / `SetValues` / `Add`、`AutoScale`、`Minimum` / `Maximum`、`LineThickness`、`Fill`。
`CardLineChart` / `CardBarChart`：`Series`（`CardChartSeries`：`Name` / `Values` / `Color`）、`Labels`、
`AutoScale`、`Minimum` / `Maximum`、`ShowGrid`、`ShowLegend`、`ShowYLabels`、`ShowXLabels`、`ValueFormat`、`Fill`（Line）。
`CardTree`：`Roots` / `AddRoot` / `Clear` / `ExpandAll` / `CollapseAll` / `SelectedItem` / `SelectionChanged` /
`ItemActivated` / `EmptyText`；`CardTreeItem` 有 `Text` / `Icon` / `Tooltip` / `Tag` / `IsExpanded` / `Children`。
`CardTimeline`：`Items` / `Add(time, title, detail, tone, icon)` / `Count` / `Clear` / `ScrollToEnd` /
`SelectedItem` / `SelectionChanged` / `ItemActivated`；`CardTimelineTone`：Normal / Accent / Success / Warning / Danger。

```csharp
var line = new CardLineChart { Width = 420, Height = 180 };
line.Series = new List<CardChartSeries>
{
    new CardChartSeries("CPU") { Values = new List<double> { 12, 30, 24, 55, 40 } },
    new CardChartSeries("内存") { Values = new List<double> { 40, 42, 44, 47, 50 } }
};
line.Labels = new List<string> { "00", "05", "10", "15", "20" };
line.ApplyStyle(style, cornerRadius);

var timeline = new CardTimeline { Width = 420, Height = 200 };
timeline.Add("14:01", "启动完成", "已注册 6 个插件", CardTimelineTone.Accent);
timeline.Add("14:03", "警告", "媒体解码器回退", CardTimelineTone.Warning);
timeline.ApplyStyle(style, cornerRadius);
```

注意：直接改 `Series` / `Values` 的 live List 不会自动重绘；改完调用 `SetValues` / `Add`、重新赋值
`Series` / `Values` 或 `ApplyStyle`。图表 / 树 / 时间线都只创建可视行，适合数据量较大的卡片。

#### 6.6.6 浮层与交互控件

`CardModal`：`Body`、`Show(Panel host)`、`Close()`、`IsOpen`、`CloseOnBackdropClick`、`Closed`。
`CardDialog`：`Title`、`Message`、`Buttons`（`CardDialogButtons.Ok/OkCancel/YesNo`）、`OkText`、`CancelText`、
`Task<bool> ShowAsync(Panel host)`、`DialogResult`、`CloseWith(bool)`。
`CardPopover`：`Content`、`ShowAt(target, PlacementMode)`、`Close`、`ApplyStyle`。
`CardTooltip`：`Text`、`DelayMs`、`Attach(target)`、`Detach`、`Dispose`。
`CardContextMenu`：`Add(text, action, shortcut, danger)`、`AddSeparator()`、`AddHeader()`、`ShowAt(target)`。
`CardToast`：`CardToast.Show(host, text, tone, duration, actionText, action)`、`Dismiss`、`Closed`。

```csharp
var dialog = new CardDialog
{
    Title = "删除这张卡片？",
    Message = "配置与状态会一起删除，无法撤销。",
    Buttons = CardDialogButtons.YesNo,
    OkText = "删除",
    CancelText = "取消"
};
dialog.ApplyStyle(style, cornerRadius);
bool ok = await dialog.ShowAsync(this);   // this = 卡片内容的根 Panel

CardToast.Show(this, "已复制 3 个文件路径", CardToastTone.Success, 2500);

var tip = new CardTooltip { Text = "完整路径 / 说明" };
tip.ApplyStyle(style, cornerRadius);
tip.Attach(target);
```

约束：Modal / Dialog 必须加到卡片内容根 `Panel`；Popup / Tooltip / ContextMenu 是独立 HWND，目标必须在可视树里，
卡片销毁前要 `Close` / `Detach` / `Dismiss`；Toast 底部居中需要 Grid / StackPanel 宿主，Canvas 要套一层 Grid。

#### 6.6.7 图标字体：Lucide

项目内嵌 **Lucide 1.66.0**（ISC License），字体文件 `assets/icons/Lucide.ttf`，许可证
`assets/icons/LICENSE.txt`，来源 https://lucide.dev 与 `lucide-static` npm 包的 `font/lucide.ttf`。

两种用法：

```csharp
using MirrorpondHUD.Core;
using MirrorpondHUD.Ui.Controls;

// 1) UiKit 的 CardIcon（推荐）
var icon = new CardIcon(LucideIcons.Cpu) { Size = 20 };
icon.ApplyStyle(context.Settings.Style, context.Settings.Overlay.CornerRadius);

// 2) 直接给 TextBlock 设置字体族
var text = new TextBlock
{
    Text = LucideIcons.Get("chart-line"),
    FontFamily = LucideIcons.FontFamily,
    FontSize = 20
};
```

`LucideIcons` 提供：

- 常用常量：`Cpu` / `MemoryStick` / `HardDrive` / `Network` / `Wifi` / `Clock` / `Terminal` /
  `MessageSquare` / `Image` / `Video` / `Folder` / `File` / `Settings` / `Activity` / `ChartLine` /
  `Gauge` / `TriangleAlert` / `Download` / `Upload` / `Play` / `Pause` / `ChevronDown` / `Copy` / `Trash2` 等；
- `Names`：全部 2292 个 CSS 图标名；
- `Get("cpu")` / `Get("icon-cpu")` / `TryGet(...)`，未知返回空串 / false；
- `FontFamily`：宿主内嵌字体，插件无需复制 TTF。

图标字体只负责“字形”；大小用 `FontSize` / `CardIcon.Size`，颜色用 `Foreground`（`CardIcon.ApplyStyle` 自动取卡片前景色）。
Lucide 负责全部卡片 / 设置页图标；ReiconFont 只保留键帽字形（U+E000–U+E056），不再用于新图标。


![Lucide 图标示例](../assets/lucide-icons.png)

## 7. 宿主服务与状态

除了 `ICardHost`（状态目录 / 重画 / 布局 / `SaveSettings()` / `Shell`），Contracts 还提供一组
**通用宿主服务契约**（`src/Contracts/Cards/CardHostServices.cs`），宿主不认具体卡片类型，插件按需实现 / 使用：

| 契约 | 方向 | 用途 |
|---|---|---|
| `ICardShellService` | 宿主 → 插件 | 剪贴板（文件 / 文本）、文件图标、文件拖出、用默认程序打开 / 在资源管理器定位；通过 `ICardHost.Shell` 获取 |
| `ICardEditorCommit` | 插件 → 宿主 | 设置区块里的“失焦才提交”草稿（如 API Key 输入框）；宿主点确定前调用 `CommitPendingEdits()` |
| `ICardScreenshotProvider` | 插件 → 宿主 | 文档截图前把富内容切到可离屏渲染的状态（如视频卡画第一帧封面） |
| `ICardPresetSource` + `CardPreset` | 插件 → 宿主 | 通用预设下拉（信息与文本卡的四个预设）；宿主设置页不再认识具体卡片 |
| `ICardDefaultProvider` | 插件 → 宿主 | 模块自报“全新配置里的默认卡片”；不实现就不进默认配置 |
| `ICardRuntimeSettingsMerge` | 插件 → 宿主 | 卡片有绕过设置窗直接写 live settings 的运行时字段（对话模式）时，保存前做三方合并 |
| `ICardSelfTest` | 插件 → 宿主 | 插件自带回归；`--selftest` 会逐个调用，返回 null / 空串表示通过 |
| `ICardMetricsHost` | 宿主 → 插件 | 可选能力：读取宿主当前 `MetricsSnapshot`（实时 CPU/GPU/内存/磁盘）。富内容卡用 `context.Host as ICardMetricsHost` 探测，截图 / 设置预览拿不到时回落 `CardRenderContext.Snapshot` |

```csharp
public sealed class MyCard : RichCardModuleBase, ICardSelfTest, ICardPresetSource
{
    public override FrameworkElement CreateContent(CardRenderContext context)
    {
        // 富内容控件自己保存 host；模块是单例，不能把 host 存进模块字段。
        return new MyCardView(context.Host);
    }

    // 运行期改了 Extras 需要落盘时：bool saved = context.Host.SaveSettings();
    // 宿主服务（剪贴板 / 图标 / 拖出 / 打开）：context.Host.Shell.TryGetClipboardFiles(out var paths);

    public string RunSelfTest() { return null; }   // 返回失败说明字符串即视为失败
}
```

新插件拿 `ICardHost` 的正确方式是 `CreateContent(CardRenderContext)` 里的 `context.Host`：它和当前这张卡
一一对应，`UpdateContent` / `OnVisibilityChanged` 也能从内容控件拿到同一份宿主服务。

**`ICardHostAware` 已删除**：模块是单例、Attach 不携带卡片标识，同种卡有多张时无法知道
host 属于哪一张，这个扩展点只会被写错。需要宿主服务的插件一律用 `context.Host`，并把它交给当前这张卡
的内容控件（每个内容控件一份）；不要存进模块字段。旧插件若实现了 `ICardHostAware`，升级到本版本后
需要删掉该接口与 `Attach` / `Detach` 方法，改为从 `context.Host` 取。

`ICardHost`：

- `Config`：当前卡片配置（会换对象，不要长期缓存）；
- `StateDirectory`、`ReadState`、`WriteState`、`DeleteState`：原子状态文件；
- `RequestRender`、`RequestLayout`：数据/尺寸变化后通知宿主。

---

## 8. 热键、拖放、激活

### 8.1 热键

```csharp
public sealed class MyCard : CardModuleBase, ICardHotkeySource, ICardHotkeyTarget
{
    public IList<CardHotkeyAction> HotkeyActions
        => new List<CardHotkeyAction> { new CardHotkeyAction("my.refresh", "刷新", "Ctrl+Alt+R") };

    public void ExecuteHotkey(string action, FrameworkElement content) { /* ... */ }
}
```

### 8.2 拖放

```csharp
public sealed class MyCard : CardModuleBase, ICardDropTarget
{
    public bool CanDrop(IDataObject data) { return data.GetDataPresent(DataFormats.FileDrop); }
    public void Drop(IDataObject data, FrameworkElement content) { /* ... */ }
}
```

锁定（点击穿透）状态下窗口收不到拖放；需要拖入时先解锁。

### 8.3 交互卡

`IsInteractive=true` 的卡片键盘独占，同时只能存在一张；可实现 `ICardActivation` 在呼出/收起时初始化/收尾，
CLI 面板可实现 `IClifFocusTarget`（`CliPanelView` 已实现）。

---

## 9. 生命周期、重启与卸载

**没有热插拔 / 热重载。** 安装、替换、更新、删除插件都必须关闭宿主、替换
`plugins/cards/<id>/`，再重新启动。宿主不会监听插件目录，也没有 `--plugin-dev`。

生命周期约定：

- 模块实例是**单例**，一张卡的富内容控件按卡片分别创建；不要把某张卡的 `ICardHost` /
  `CardSettings` / 控件存进模块字段；
- 新插件优先在 `CreateContent` 里用 `context.Host` 拿宿主服务；不再有
  `ICardHostAware.Attach / Detach`，宿主服务只跟着内容控件走；
- 富内容控件实现 `IDisposable` 时，卡片销毁会调用 `Dispose()`；`OnVisibilityChanged(content, false)`
  适合暂停视频 / 动图 / 轮询；
- `ICardHost.RequestRender()` / `RequestLayout()` 通知宿主数据或尺寸变化；
- 退出时宿主先调用 `ICardModuleLifetime.OnPluginUnloading()`，再请求卸载可收集 ALC。这里必须停掉
  自己的线程 / 定时器、注销静态事件、释放文件句柄；否则 ALC 可能延迟回收。内置卡没有常驻线程，
  都不实现这个接口；它是给需要自己持有资源的第三方插件保留的稳定扩展点；
- 插件的 `Content` / `Extras` / 状态文件在重启后继续有效；不会因为插件缺失被宿主改写。

更新插件的推荐步骤：

1. 关闭宿主；
2. 替换 `plugins/cards/<id>/` 下的 DLL / manifest / 依赖；
3. 启动宿主，看日志确认新版本已加载；
4. 如果新插件加载失败，旧配置仍保留，卡片显示「插件不可用」，修好后重启恢复。

> 影子复制意味着宿主运行时可以覆盖源 DLL，但**新 DLL 只在下次启动时加载**；不要指望运行中生效。

## 10. 构建、安装、调试

```bat
dotnet build MyCard\MyCard.csproj -c Release
mkdir bin\Release\plugins\cards\my-card
copy MyCard\bin\Release\MyCard.dll bin\Release\plugins\cards\my-card\
copy MyCard\bin\Release\MyCard.deps.json bin\Release\plugins\cards\my-card\
copy MyCard\manifest.json bin\Release\plugins\cards\my-card\
```

启动 `bin\Release\MirrorpondHUD.exe`，日志（`bin\Release\mirrorpond.log`）应出现：

```text
已加载卡片插件 My Card 1.0.0（Kind=my-card，entry=MyCard.MyCardModule，文字卡，影子副本）
运行时插件加载完成：成功 1 个，失败 0 个（com.example.my-card）
已注册卡片模块 ... my-card ...
```

常见失败：

| 日志 | 原因 |
|---|---|
| `插件引用了宿主程序集` | 改引用 `MirrorpondHUD.Contracts`，不要引用 `MirrorpondHUD.dll` |
| `API 版本不兼容 api=1（宿主支持 2）` | manifest 的 `apiVersion` 改为 2 |
| `入口类型不存在` / `不符合 ICardModule 契约` | `entryType` / 基类 / public 无参构造不对 |
| `Kind 重复 / 与其它插件冲突` | 注册表启动合并时后者被告警丢弃；换一个自己的 Kind |
| `assembly 字段非法` / `程序集不存在` | manifest 的 `assembly` 只能是裸 DLL 文件名且文件存在 |
| `manifest.json 解析为空` / `读取失败` | JSON 格式或大小（≤256KB） |

---

## 11. 安全与兼容性

当前插件 API 版本为 **2**。宿主服务契约（`CardHostServices.cs`）与 `ICardHost.SaveSettings()` /
`Shell` 都是**加法**：旧插件不需要改 manifest，重新编译时引用最新 Contracts / UiKit 即可。

- 只加载**可信本地插件**；ALC 不是沙箱，插件可执行当前用户权限内的任意代码；
- 签名/哈希/白名单目前未实现；
- 插件 API 2：旧插件必须重编译；引用宿主的插件会被明确拒绝；
- 插件 DTO 必须使用 public field（`Json` 限制）；
- 插件卸载只发生在宿主退出时；请实现 `ICardModuleLifetime` 停线程 / 解绑事件，避免 ALC 延迟回收；
- 插件替换 / 更新后**重启宿主**生效；本项目不提供热插拔。

---

## 12. 契约签名速查（完整）

这一节是制作插件时真正需要的公开 API；不需要打开宿主源码。所有类型在
`MirrorpondHUD.Contracts`（命名空间 `MirrorpondHUD.Cards` / `MirrorpondHUD.Core` /
`MirrorpondHUD.Ui`）或 `MirrorpondHUD.UiKit`（`MirrorpondHUD.Ui.Controls`）里。

### 12.1 `ICardModule` / `CardModuleBase`

```csharp
public interface ICardModule
{
    string Kind { get; }
    string DisplayName { get; }
    string Icon { get; }
    string DefaultContent { get; }
    bool SupportsContent { get; }
    bool IsInteractive { get; }
    bool HandlesOwnDrag { get; }
    bool DefaultResident { get; }
    string DefaultHotkey { get; }
    int Order { get; }
    int RefreshIntervalMs(CardSettings config);
    string Render(CardRenderContext context);
}

public abstract class CardModuleBase : ICardModule
{
    public abstract string Kind { get; }
    public abstract string DisplayName { get; }
    public abstract string Icon { get; }
    public virtual string DefaultContent { get; }       // ""
    public virtual bool SupportsContent { get; }        // true
    public virtual bool IsInteractive { get; }          // false
    public virtual bool HandlesOwnDrag { get; }         // false
    public virtual bool DefaultResident { get; }        // true
    public virtual string DefaultHotkey { get; }        // ""
    public virtual int Order { get; }                   // 50
    public virtual int RefreshIntervalMs(CardSettings config); // 0 = 每个渲染 tick
    public abstract string Render(CardRenderContext context);
}
```

### 12.2 富内容卡

```csharp
public interface IRichCardModule : ICardModule
{
    bool NeedsMouseInput { get; }
    FrameworkElement CreateContent(CardRenderContext context);
    void UpdateContent(FrameworkElement content, CardRenderContext context);
    void OnVisibilityChanged(FrameworkElement content, bool visible);
    void OnZOrderChanged(FrameworkElement content);
}

public abstract class RichCardModuleBase : CardModuleBase, IRichCardModule
{
    public override bool SupportsContent { get; }       // false
    public virtual bool NeedsMouseInput { get; }        // false
    public override string Render(CardRenderContext context); // ""
    public abstract FrameworkElement CreateContent(CardRenderContext context);
    public virtual void UpdateContent(...);             // 空实现
    public virtual void OnVisibilityChanged(...);       // 空实现
    public virtual void OnZOrderChanged(...);           // 空实现
}
```

### 12.3 `CardRenderContext`

```csharp
public sealed class CardRenderContext
{
    public Settings Settings { get; }
    public MetricsSnapshot Snapshot { get; }
    public KeyHistory Keys { get; }          // 可能为 null
    public CardSettings Config { get; }
    public ICardHost Host { get; }           // 文字 / 截图路径为 null
    public IDictionary<string, object> Variables { get; }
    public string Render(string template);
    public string RenderOrDefault(string defaultContent);
}
```

### 12.4 `CardSettings` / `Extras`

```csharp
public sealed class CardSettings
{
    public string Id;          // 宿主生成的稳定标识
    public string Kind;        // 模块 Kind
    public string Name;
    public bool Resident;
    public string Hotkey;
    public double Spacing;
    public string Content;
    public string Preset;      // 通用预设字段，模块可自用
    public Dictionary<string, object> Extras;

    public T ExtrasAs<T>(string key) where T : class, new();
    public void SetExtras<T>(string key, T value) where T : class;
}
```

`Settings` 里常用的只读参考字段：

- `Settings.Style`：`StyleSettings`（`FontFamily` / `FontSize` / `Foreground` / `Accent` / `Danger` / `Padding` 等）
- `Settings.Overlay.CornerRadius` / `Shadow` / `BackgroundOpacity` 等外观参数
- `Settings.Cli`：CLI 面板尺寸（`MaxWidth` / `MaxHeight`）
- `Settings.Data`：采样配置
- `Settings.Hotkeys`：全局 / 卡片动作热键

### 12.5 设置 / 编辑器 / 样式 / 生命周期

```csharp
public interface ICardSettingsModule
{
    void InitializeCard(CardSettings config);
}

public interface ICardEditorSection
{
    FrameworkElement CreateEditor(CardSettings config, Settings settings, Action onChanged);
}

public interface ICardEditorCommit
{
    void CommitPendingEdits();
}

public interface ICardSettingsValidator
{
    string Validate(CardSettings config);   // null = 通过
}

public interface ICardSummary
{
    string Summary(CardSettings config);
}

public interface ICardStyleAware
{
    void ApplyStyle(FrameworkElement content, CardRenderContext context);
}

public interface ICardModuleLifetime
{
    void OnPluginUnloading();
}
```

### 12.6 宿主服务

`ICardHostAware` 已删除；通过 `CardRenderContext.Host` 获取宿主服务，见 §7。

```csharp
public interface ICardHost
{
    CardSettings Config { get; }
    string StateDirectory { get; }
    string ReadState(string fileName);
    bool WriteState(string fileName, string text);
    bool DeleteState(string fileName);
    void RequestRender();
    void RequestLayout();
    bool SaveSettings();
    ICardShellService Shell { get; }
}

public interface ICardMetricsHost
{
    MetricsSnapshot Snapshot { get; }   // 可能为 null：宿主尚未完成首轮采样
}

public interface ICardShellService
{
    bool TryGetClipboardFiles(out string[] paths);
    bool TrySetClipboardText(string text);
    ImageSource GetFileIcon(string path, int size, bool extensionOnly);
    DragDropEffects BeginDragFiles(FrameworkElement source, IList<string> paths, DragDropEffects allowed);
    void OpenPath(string path);
    void RevealPath(string path);
}
```

### 12.7 热键 / 拖放 / 激活

```csharp
public sealed class CardHotkeyAction
{
    public CardHotkeyAction(string action, string label, string defaultHotkey);
    public string Action { get; }
    public string Label { get; }
    public string DefaultHotkey { get; }
}

public interface ICardHotkeySource { IList<CardHotkeyAction> HotkeyActions { get; } }
public interface ICardHotkeyTarget { void ExecuteHotkey(string action, FrameworkElement content); }

public interface ICardDropTarget
{
    bool CanDrop(IDataObject data);
    void Drop(IDataObject data, FrameworkElement content);
}

public interface ICardDropFeedback
{
    void OnDropStateChanged(FrameworkElement content, bool over, IDataObject data);
}

public interface ICardActivation
{
    string OnActivated(CardSettings config);
    void OnDeactivated(CardSettings config);
}
```

### 12.8 预设 / 截图 / 运行时设置合并 / 自检

```csharp
public sealed class CardPreset
{
    public CardPreset(string id, string label, string defaultContent, string icon);
    public string Id { get; }
    public string Label { get; }
    public string DefaultContent { get; }
    public string Icon { get; }
    public bool EditableContent { get; set; }
}

public interface ICardPresetSource
{
    IList<CardPreset> Presets { get; }
    string CurrentPreset(CardSettings config);
    void ApplyPreset(CardSettings config, string presetId);
}
public interface ICardDefaultProvider
{
    int DefaultOrder { get; }                 // 整叠里的顺序，小的在前
    IList<CardSettings> CreateDefaults();     // 宿主补 Id / Extras / 名称兜底
}

public interface ICardScreenshotProvider
{
    void PrepareScreenshot(FrameworkElement content);
}

public interface ICardRuntimeSettingsMerge
{
    void MergeRuntimeFields(CardSettings target, CardSettings live, CardSettings baseline);
}

public interface ICardSelfTest
{
    string RunSelfTest();   // null / 空串 = 通过
}
```

### 12.9 采样与模板

`CardRenderContext.Snapshot`（`MetricsSnapshot`）常用字段：

- `CpuPercent` / `MemUsedGb` / `MemTotalGb` / `MemPercent`
- `GpuAvailable` / `GpuPercent` / `GpuTempC` / `GpuPowerW` / `VramUsedMb` / `VramTotalMb`
- `DiskPercent` / `DiskReadBps` / `DiskWriteBps`
- `NetDownBps` / `NetUpBps` / `NetAdapter`

`CardRenderContext.Variables` 支持模板变量（CPU / 内存 / GPU / 磁盘 / 网络 / 时间 / 日期 / 星期 / 运行时长 /
主机名 / 用户名 / 按键历史 / 分区等）；`context.Render("{cpu:0.0}%")` 直接套用，`RenderOrDefault` 在
`Config.Content` 为空时回退默认模板。

---

## 13. 开发检查清单

- [ ] 目标 `net8.0-windows10.0.19041.0` + `UseWPF`（与宿主同 TargetFramework），引用 Contracts（需要控件时加 UiKit），不引用宿主；
- [ ] `manifest.json`：id / apiVersion=2 / entryType / assembly 正确；
- [ ] 只使用 `MirrorpondHUD.Cards` / `MirrorpondHUD.Core` / `MirrorpondHUD.Ui` 公开契约；
- [ ] DTO 使用 public field，通过 `ExtrasAs<T>` / `SetExtras` 读写；
- [ ] 富内容卡在 `ICardStyleAware.ApplyStyle` 里重套 UiKit 控件样式；
- [ ] 线程/定时器在 `OnVisibilityChanged` / `ICardModuleLifetime` 里停止；
- [ ] 不依赖当前用户配置迁移（旧 Schema 不再迁移）；
- [ ] 插件目录可被宿主影子复制，源 DLL 不锁定；
- [ ] 在真实宿主里用日志验证加载、显示、设置保存、热键；
- [ ] 更新插件后重启验证新 DLL 生效；不要依赖热重载。

---

## 14. 复制即用：最小插件工程

目录：

```text
MyCard/
  MyCard.csproj
  manifest.json
  MyCardModule.cs
```

`MyCard.csproj`（把 `HintPath` 改成你的宿主发布目录；宿主必须已经构建过一次）：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
    <UseWPF>true</UseWPF>
    <OutputType>Library</OutputType>
    <Nullable>disable</Nullable>
    <LangVersion>latest</LangVersion>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>MyCard</AssemblyName>
    <RootNamespace>MyCard</RootNamespace>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>

  <ItemGroup>
    <Reference Include="MirrorpondHUD.Contracts">
      <HintPath>C:\Path\To\MirrorpondHUD\MirrorpondHUD.Contracts.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

`manifest.json`：

```json
{
  "id": "com.example.my-card",
  "name": "我的卡片",
  "version": "1.0.0",
  "appVersion": "2.48.1",
  "apiVersion": 2,
  "contractsVersion": "2.45.1",
  "entryType": "MyCard.MyCardModule",
  "assembly": "MyCard.dll",
  "author": "example"
}
```

`MyCardModule.cs`：

```csharp
using MirrorpondHUD.Cards;
using MirrorpondHUD.Core;

namespace MyCard;

public sealed class MyCardModule : CardModuleBase
{
    public override string Kind => "my-card";
    public override string DisplayName => "我的卡片";
    public override string Icon => Icons.Txt;
    public override string DefaultContent => "CPU {cpu:0.0}%";
    public override int Order => 40;

    public override string Render(CardRenderContext context)
        => context.RenderOrDefault(DefaultContent);
}
```

构建与安装：

```bat
dotnet build MyCard\MyCard.csproj -c Release
mkdir <MirrorpondHUD>\plugins\cards\com.example.my-card
copy MyCard\bin\Release\MyCard.dll <MirrorpondHUD>\plugins\cards\com.example.my-card\
copy MyCard\manifest.json <MirrorpondHUD>\plugins\cards\com.example.my-card\
```

**重启**宿主的 `MirrorpondHUD.exe`；日志应出现：

```text
已加载卡片插件 我的卡片 1.0.0（Kind=my-card，entry=MyCard.MyCardModule，文字卡，影子副本）
运行时插件加载完成：成功 1 个，失败 0 个（com.example.my-card）
```

然后在「设置 → 内容 → 添加卡片」里添加「我的卡片」。

> 没有热重载：改完代码重新 build → 覆盖插件目录 → 重启宿主。

---

## 已知限制：Extras 与 ALC

P-6（2.44.2 审阅）确认：`CardSettings.Extras` 在运行期会缓存插件的强类型设置对象，
因此插件 `AssemblyLoadContext` 在进程退出时**不一定能回收**。这是已知取舍，不是泄漏：

- 宿主退出时只报告“上下文按预期保留”；只有“上下文已回收但模块仍被引用”才视为异常。
- 插件不要把需要确定性释放的资源放在 `Extras`；模块级资源请在 `ICardModuleLifetime.OnPluginUnloading`
  里释放（`Discard` 路径也会调用）。
- 未来若改为“Extras 只存 JSON 节点”，会作为 `apiVersion` 变更单独发布。


### 共用窗口弹窗的主题边界

`HudDialog` 和 `HudColorPicker` 在可见 owner 内优先调用其资源中的 `HudDialogStyleProvider`（`Func<StyleSettings>`），打开时读取最新设置页主题；未提供时使用传入样式。自绘设置弹窗也应现取该资源，不能缓存创建编辑器时的卡片配色。表面始终不透明。无 owner 或 owner 不可见时使用独立中性白底黑字、黑色主按钮。两者外框及卡片内浮层统一 8 DIP 圆角，不再由卡片圆角决定；公开成员形状、apiVersion 和 contractsVersion 不变。

CLI 基类的输入行自动使用平滑视觉光标，打字和退格约 90ms 缓出；输入法组合期间保留原生光标，减少动效、Off 和截图模式关闭移动过渡。文本编辑、选区和输入法仍由原 TextBox 处理。命令行卡片的 `Extras.command.DisableIme` 默认 `false`，允许中文路径和参数；设置中的「禁用中文输入法」开启后才限制输入法，AI 对话不受影响。输入法处理的候选确认和翻页按键不触发 CLI 提交或历史召回。

`CardParticleText` 与宿主文字层只要求粒子的**目标中心**落在真实字形填充内：先按像素覆盖率采样，再用字形几何核验，排除描边和字腔。运动途中允许经过文字外的空白，保留从上一句粒子位置飞向下一句的轨迹，不再给整段动画套字形裁剪或透明度遮罩。点数不足时不重复补点。

设置窗口及其拥有的弹窗位于前台时，宿主暂停全部全局、卡片呼出及卡片动作快捷键，同时释放系统组合键以支持编辑和录制。切换到其它程序或关闭设置后恢复当前绑定；暂停期间改键仍验证冲突并在失败时保留旧绑定，恢复被其它程序抢占时记录日志并提示用户重新保存热键。此行为由宿主统一管理，不增加插件 ABI 成员。

Markdown 排版通过新增的 `StyleSettings.Markdown` 与 Contracts DTO `MarkdownStyleSettings` / `MarkdownTextStyle` 提供。正文、六级标题和代码分别设置字体、字号、加粗、行高；`GetTextStyle(0..7)` 依次取得正文、H1–H6、代码，`Normalize()` 修复空对象并约束数值。全部可序列化数据保持公开实例字段和无参构造。UiKit 的 `MarkdownView` 继续使用原构造函数、`Text` 与 `ApplyStyle`；生产依赖与插件 `apiVersion=2` 不变。本次 Contracts 为增量成员，无既有签名变化；使用新字段编译的插件应重新构建，manifest 的 `contractsVersion` 由构建写入当前宿主版本。
