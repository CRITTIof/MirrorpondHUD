# 布局模型（LayoutModel）设计

- 日期：2026-12-12
- 任务：task-16（J2 · W1 · I.4 / C3.1），仅设计，不改代码
- 来源：`docs/Prompt.md` C3（180–187）/ C4（188）/ C5（189）/ C6（190–197）/ C23（214–216）/ E1（229）；`docs/planning/plans/2026-12-12-j2-appearance-layout-plan-J2外观与布局地基实施计划.md` §4 W1/W3
- 覆盖实现波次：W3（C3.1 → C23 → C4 → C5），本文件先定稿，后续代码按此实现
- 状态：设计定稿（可直接实现）；本文所有代码片段是**伪代码契约**，不是现存代码

## 0. 一句话结论

把「一条垂直堆叠」抽象成 **布局模式 × 两轴对齐**：`LayoutMode`（纵向 / 横向 / 自由）决定主轴与是否允许跨屏，
`HorizontalAnchor`（左/居中/右/自动左右）与 `VerticalAnchor`（上/中/下/自动上下）决定整叠在横轴与纵轴上的锚定方式；
锚点 `Overlay.X/Y` 永远是「目标屏工作区左上角起的 DIP」，模式切换只改变**排列函数**，不改变锚点语义，
因此旧配置可以零升版迁移（`Style.CardAlign` → `HorizontalAnchor`），且默认值组合与当前行为逐像素等价。

## 1. 范围与非目标

### 1.1 本设计负责

1. `LayoutMode` / `HorizontalAnchor` / `VerticalAnchor` 三个字段的取值域、归一化、合法组合矩阵与默认值。
2. 三模式与 `OverlaySettings` 现有字段（X / Y / Monitor / MonitorDevice / Locked / DisplayMode）的职责边界。
3. 多显示器与 DPI 的坐标口径（持久化 DIP、运行时物理像素、换算公式、夹取顺序）。
4. 卡片顺序 / 间距 / 锚点 / 最大宽度的语义与横向、纵向两个排列算法（含尺寸不一、越界）。
5. `Style.CardAlign` 的迁移规则与 `SchemaVersion` 决策（不升 v8）。
6. 设置页分区、行标签、搜索词（Hint）与上下文显隐。
7. 与 C4（纵向居中）、C5（边缘条手动方向）、C23（尺寸编辑）、C6.1（自由栅格）的接口契约。
8. 单测设计与验收对照。

### 1.2 非目标（明确不做，避免实现时膨胀）

- **不实现横向渲染**：`OverlayWindow` 的窗口尺寸、`OverlaySurface` 绘制、划入动画方向属 C3（W3），本文只给布局函数与契约。
- **不做自由布局栅格**：网格关闭/全屏/跟随卡片、160/80 格、两卡至少 1 格属 C6.1（J3），本文只给 `CardPlacement` 字段占位与挂载点。
- **不做边缘条几何与绘制**：C5 的画面部分不在本文，只给方向解析函数与布局的耦合点。
- **不做横向滚动 / 自动换行**：横向整行超宽时先压缩间距、再夹取、最后溢出告警（见 §7.5），滚动留 J3。
- **不引入 NuGet、不改 P/Invoke、不改插件 ABI**（本设计阶段零代码改动）。

## 2. 术语与坐标口径

| 术语 | 定义 |
| --- | --- |
| 叠层（stack） | 纵向模式下所有可见卡片构成的一列；横向模式下是所有可见卡片构成的一行（条带）。本文用「叠层」泛指两者，用「条带」特指横向。 |
| 主轴（main axis） | 排列方向：纵向 = Y 轴向下生长；横向 = X 轴，`HorizontalAnchor` 决定向右还是向左生长。 |
| 交叉轴（cross axis） | 与主轴垂直的方向：纵向 = X（由 `HorizontalAnchor` 决定每张卡片的左边缘）；横向 = Y（由 `VerticalAnchor` 决定每张卡片的顶边）。 |
| 锚点（anchor） | `OverlaySettings.X` / `.Y`，单位 DIP，**相对目标显示器工作区左上角**，指向第一张可见卡片本体（不含投影留白）的左上角「期望位置」。 |
| 派生锚点（derived anchor） | `HorizontalAnchor=Center` / `VerticalAnchor=Middle` 时，位置由居中公式解算；拖动结束仍会把解算结果反算回 X/Y，使下次切换模式不跳变。 |
| 工作区（work area） | 目标显示器去掉任务栏/停靠栏后的矩形：`ScreenGeometry.WorkLeft/WorkTop/WorkWidth/WorkHeight`（物理像素）。 |
| DIP | 设备无关像素（96 DPI 基准）；卡片窗口内部一律用 DIP。 |
| 卡片尺寸 | `CardWidth`（DIP，卡片本体宽，不含投影）、`BodyHeight`（DIP，内容实测高）、`CardHeight`（DIP，最近一次有效高；`BodyHeight<=0` 时的兜底）。 |
| 投影留白 | `Style.Shadow=true` 时窗口比本体每侧多 10 DIP，故窗口宽 = `CardWidth + 20`。夹取在**窗口矩形**上做，锚点/尺寸仍是本体的。 |
| 间距 | `CardSettings.Spacing`（DIP），语义是「与上一张可见卡片在主轴上的间距」，纵横向共用同一字段。 |

坐标口径三点必须记住（全部沿用现状，不做改变）：

1. **持久化只存 DIP，且只存相对工作区左上角的偏移**；屏幕绝对坐标永不落盘（`PerMonitorV2` 下主屏缩放相乘会跑到屏外，`OverlayWindow.xaml.cs:349-392` 的注释已经记录过这个坑）。
2. **运行时换算逐屏进行**：`physical = WorkLeft + round(dip * ScaleX)`、`top = WorkTop + round(dip * ScaleY)`；反算 `dip = (physical - WorkLeft) / ScaleX`。
3. **同一时刻所有卡片使用同一个屏幕、同一组缩放**（纵向/横向模式禁止跨屏，E1）；自由模式才允许每卡带自己的 `MonitorDevice`。

## 3. 数据模型

### 3.1 新增字段（`OverlaySettings`，`src/Contracts/Core/Settings.cs:663-689`）

```csharp
// 布局方式（全局单一，不按卡片配置）。字符串化以保持 Settings DTO 的零特性、手写 JSON 风格。
public const string LayoutModeVertical   = "Vertical";   // 纵向卡片（默认）
public const string LayoutModeHorizontal = "Horizontal"; // 横向卡片（W3/C3）
public const string LayoutModeFree       = "Free";       // 自由布局（J3/C6.1）

// 水平对齐：横向模式下是条带的水平起点，纵向模式下是每张卡片的 X。
public const string HAnchorLeft   = "Left";
public const string HAnchorCenter = "Center";
public const string HAnchorRight  = "Right";
public const string HAnchorAuto   = "Auto";   // 自动(左右)：整叠/整条在左半边左对齐、右半边右对齐

// 垂直对齐：纵向模式下是整叠的 Y（Top 或 Middle=纵向居中，C4）；横向模式下是条带贴上下边。
public const string VAnchorTop    = "Top";
public const string VAnchorMiddle = "Middle";
public const string VAnchorBottom = "Bottom";
public const string VAnchorAuto   = "Auto";   // 自动(上下)：条带在上半边贴上、下半边贴下

public string LayoutMode = LayoutModeVertical;              // 默认纵向
public string HorizontalAnchor = HAnchorAuto;               // 默认自动(左右)：与现状 Style.CardAlign=Auto 等价
public string VerticalAnchor = VAnchorTop;                  // 默认顶对齐：与现状等价
```

字段放在 `OverlaySettings`（而不是 `StyleSettings`）的理由：

- 这三个字段描述的是**几何/位置**，与 `X/Y/Monitor/MonitorDevice` 同源；`StyleSettings` 是外观令牌（颜色、圆角、模糊），会被外观包快照与 reset 逻辑处理（C21），布局字段进快照会导致切外观把用户布局重置，属于错误耦合。
- 现有 `Style.CardAlign` 是历史错位（对齐被当成外观），本设计借迁移把它挪回几何。

### 3.2 归一化（`Settings.Normalize` 内调用，与 `NormalizeCardAlign` 同风格）

```csharp
// 布局方式：大小写不敏感；空/未知 -> Vertical（默认），不做破坏性兜底到 Free。
public static string NormalizeLayoutMode(string mode) => (mode ?? string.Empty).Trim().ToLowerInvariant() switch
{
    "horizontal" or "h" => LayoutModeHorizontal,
    "free" or "f"      => LayoutModeFree,
    _                  => LayoutModeVertical,
};

// 水平对齐：left/center/right；空、auto、未知 -> Auto（与 NormalizeCardAlign 的兜底一致）。
public static string NormalizeHorizontalAnchor(string anchor) => (anchor ?? string.Empty).Trim().ToLowerInvariant() switch
{
    "left"   => HAnchorLeft,
    "center" => HAnchorCenter,
    "right"  => HAnchorRight,
    _        => HAnchorAuto,
};

// 垂直对齐：top/middle/bottom；空、auto、未知 -> Auto。
// 注意：纵向模式下的非法值（Bottom 或 Auto）由 NormalizeLayout 组合层再收窄，见 §4.3。
public static string NormalizeVerticalAnchor(string anchor) => (anchor ?? string.Empty).Trim().ToLowerInvariant() switch
{
    "top"    => VAnchorTop,
    "middle" or "center" => VAnchorMiddle,
    "bottom" => VAnchorBottom,
    _        => VAnchorAuto,
};
```

写作守卫（与现有 `Normalize()` 风格一致：先归一，越界才钳制；`Settings.cs:43` 首行写 `SchemaVersion`）：

```csharp
public static void NormalizeLayout(OverlaySettings overlay)
{
    if (overlay is null) return;
    overlay.LayoutMode = NormalizeLayoutMode(overlay.LayoutMode);
    overlay.HorizontalAnchor = NormalizeHorizontalAnchor(overlay.HorizontalAnchor);
    overlay.VerticalAnchor = NormalizeVerticalAnchor(overlay.VerticalAnchor);
    ApplyLayoutCombinationRules(overlay); // 见 §4.3：非法组合就地收窄 + 一次 Warn
}
```

### 3.3 不落盘的派生量（`CardLayoutCoordinator` 私有状态，不进设置树）

| 派生量 | 含义 | 生命周期 |
| --- | --- | --- |
| `_resolvedHAnchor` | 本次解算生效的水平对齐（Auto 已判成 Left/Right） | 每次 `LayoutCore` 重算；设置值变化时清缓存 |
| `_resolvedVAnchor` | 本次解算生效的垂直对齐（Auto 上下已判成 Top/Bottom） | 同上 |
| `_rightEdge` | 右对齐时固定的右边缘（DIP，相对工作区） | 现有字段，`EndDrag` 与宽度齐备时刷新 |
| `_bottomEdge` | 下对齐/自动(上下)判为 Bottom 时固定的底边缘（DIP） | **新增**，与 `_rightEdge` 严格对称 |
| `_focus` | 最近抓住的卡片，用于 Auto 判据取中心 | 现有字段 |
| `_alignOverride` | 拖动松手时用户显式选择的对齐，优先于设置 | 现有字段，改为同时承载 H 与 V 两个覆盖（见 §11.6） |

## 4. 合法组合矩阵与默认值

### 4.1 三模式与两轴的关系

| 模式 | 主轴 | 主轴决定量 | `HorizontalAnchor` 作用 | `VerticalAnchor` 作用 | 允许跨屏 |
| --- | --- | --- | --- | --- | --- |
| 纵向 `Vertical` | Y 向下生长 | 每卡 Y = `StartY + Σ(前序高 + 间距)` | 每卡 X（左边缘 / 居中 / 右边缘 / 自动左右） | 整叠起始 Y（Top / Middle=纵向居中） | 否（E1） |
| 横向 `Horizontal` | X；Left/Center 向右生长，Right 向左生长 | 每卡 X = 起点 + Σ(前序宽 + 间距) | 条带水平起点与生长方向（Left/Right/居中/自动左右） | 每卡 Y（顶 / 居中 / 底 / 自动上下） | 否（E1） |
| 自由 `Free` | 无 | 由 `CardPlacement` 决定（C6.1） | **不参与排列**，仅作新卡默认落点参考 | **不参与排列**，仅作新卡默认落点参考 | 是（C6） |

### 4.2 合法组合矩阵

行 = `LayoutMode`，列 = 各轴取值；✅ 合法生效，⚠️ 合法但被忽略，❌ 非法（归一为标注值并 Warn 一次）。

| LayoutMode | H=Left | H=Center | H=Right | H=Auto | V=Top | V=Middle | V=Bottom | V=Auto |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Vertical | ✅ | ✅ | ✅ | ✅ | ✅ 默认 | ✅（C4 纵向居中） | ❌→Top | ❌→Top |
| Horizontal | ✅ | ✅ | ✅ | ✅ | ✅ 默认 | ✅ 条带垂直居中 | ✅ | ✅ 自动(上下) |
| Free | ⚠️ | ⚠️ | ⚠️ | ⚠️ | ⚠️ | ⚠️ | ⚠️ | ⚠️ |

矩阵要点：

1. **`HorizontalAnchor` 在三模式全部合法**：自由模式仍需要它给新建卡片算默认落点（左半边落左侧、右半边落右侧），也保证切回纵向/横向时用户上次的选择还在。
2. **纵向模式下 `VerticalAnchor` 只有 Top / Middle 两种生效**：Top = 从锚点 Y 向下堆叠（现状）；Middle = 整叠在屏幕垂直居中（C4，仅纵向）。`Bottom` 表示「从底部向上堆叠」，会引起 growth 方向、拖动反算、超高压缩三处语义分叉，收益低于复杂度，**不提供**：归一为 Top，并 `Log.Warn` 一条（每进程只记一次，避免翻日志噪声）。
3. **横向模式下 `VerticalAnchor` 四种全部生效**：Top/Bottom 是「贴上边/贴下边」（C3 上对齐/下对齐），Middle 是条带垂直居中，Auto 是「自动(上下)」。
4. **自由模式两轴都被忽略**：位置由 `CardPlacement` 决定；但归一化不清零（保留用户值），否则「自由 → 纵向」切回来会突然变成自动，无法解释。

### 4.3 组合收窄函数（唯一的「非法组合拒绝」入口）

```csharp
// 在 Normalize 之后调用；只做「值域收窄 + 一次 Warn」，不抛异常、不弹窗（设置加载路径上不能炸）。
static void ApplyLayoutCombinationRules(OverlaySettings o)
{
    if (o.LayoutMode != LayoutModeVertical) return;

    // 纵向：Bottom/Auto 无意义，收窄为 Top；Middle 合法（C4），但当前卡高总和超出工作区时
    // 由 StartY 夹取兜底（同现有一致），不在这里降级。
    if (o.VerticalAnchor is VAnchorBottom or VAnchorAuto)
    {
        if (!_verticalBottomWarned)
        {
            _verticalBottomWarned = true;
            Log.Warn($"布局：纵向模式不支持垂直对齐 {o.VerticalAnchor}，已按顶对齐处理");
        }
        o.VerticalAnchor = VAnchorTop;
    }
}
```

**为什么用 Warn + 收窄而不是拒绝加载**：设置文件是用户可手改的，归一化路径（`Settings.Normalize`）在加载、导入主题、恢复默认三条路上都会跑；抛异常会把整份配置打成损坏（`SettingsLoader` 的损坏分支会备份并重置），代价远大于一个非法枚举值。这与 `NormalizeCardAlign` 的既有口径一致。

### 4.4 默认值与「与现状等价」证明

| 字段 | 默认值 | 现状对应 |
| --- | --- | --- |
| `LayoutMode` | `Vertical` | 现状只有垂直堆叠 |
| `HorizontalAnchor` | `Auto` | `Style.CardAlign` 默认 `Auto`，判据一致（§8.1） |
| `VerticalAnchor` | `Top` | 现状从锚点 Y 向下堆叠 |

等价性断言（W3 单测必须覆盖）：给定同一 `Settings`（`CardAlign` 已迁移为 `HorizontalAnchor`）、同一工作区、同一卡片尺寸集合，
`PlanVertical` 的 `Tops[]` / 每卡 X 与现有 `CardLayoutCoordinator.PlanStack` + `:271-295` 的 X 解算**逐值相等**（容忍 0.5 DIP 的取整差）。

## 5. 与 `OverlaySettings` 现有字段的关系

### 5.1 职责表

| 字段 | 现状 | 与布局模型的关系 | 是否改语义 |
| --- | --- | --- | --- |
| `X`（48） | 叠层锚点 X，DIP，相对工作区左上 | 纵向：每卡 X 基准；横向：条带起点基准；自由：新卡默认落点 | 含义细化（按 H 解算），值域不变（`Clamp(-20000,20000)`） |
| `Y`（48） | 叠层锚点 Y | 纵向：`StartY` 基准（V=Top）；横向：条带顶/中/底基准 | 同上 |
| `Monitor`（0） | 0-based 序号，仅向下兼容与运行时缓存 | 布局只把它当**缓存**；真实身份是 `MonitorDevice` | 不改 |
| `MonitorDevice` | 设备名（`DISPLAY1`），G-14：序号不稳定 | 纵/横模式的**唯一目标屏**；自由模式作为新卡默认屏 | 强化为权威身份（已有） |
| `Locked`（true） | true = 鼠标穿透 | 与排列正交：穿透时不响应拖动，布局照常解算 | 不改 |
| `DisplayMode` | 仅桌面 / 普通 / 置顶 | 与排列正交；换模式只重设 Z 序，不触发重排 | 不改 |
| `CornerRadius` / `Shadow` | 外观 | `Shadow` 影响窗口尺寸 → 影响**夹取**（+20 DIP），不影响锚点 | 不改 |
| `Style.FixedWidth`（0） | 0 = 自适应但只增不减；>0 硬上限 | 每卡宽度上限，横向时同时决定整行宽度；见 §7.3 | 不改（C23 在其上叠覆盖值） |
| `Style.CardAlign` | 左/右/自动 | **迁移源，布局不再读取**（见 §9） | 冻结 |

### 5.2 锚点在四种 H/V 下的解算（纵向为例，横向对称见 §8.3）

```
workWidth  = WorkWidth  / ScaleX   // DIP
workHeight = WorkHeight / ScaleY
stackWidth = max(CardWidth of visible cards)
stackHeight = Σ bodies + Σ spacings * SpacingScale

// X 基准
H=Left   : baseX = Overlay.X
H=Center : baseX = (workWidth - stackWidth) / 2      // 再 Clamp 到 [0, workWidth-stackWidth]
H=Right  : rightEdge = Overlay.X + stackWidth（默认）或 _rightEdge（拖动锁定）
           baseX = max(0, rightEdge - stackWidth)
H=Auto   : 先按 §8.1 判成 Left 或 Right，再走上面两支

// 每卡 X（纵向，交叉轴对齐）
Left   : x = baseX
Center : x = baseX + (stackWidth - cardWidth) / 2
Right  : x = baseX + (stackWidth - cardWidth)
// 每卡 Y 由 Tops[] 给出（§8.2）
```

### 5.3 不变量（实现与单测的检查清单）

| 编号 | 不变量 | 违反后果 |
| --- | --- | --- |
| I1 | `X/Y` 永远是「目标屏工作区左上角起的 DIP」，与模式无关 | 换屏/换 DPI 后整体偏移 |
| I2 | 纵向/横向模式下所有卡片使用同一 `MonitorDevice` 与同一组 `ScaleX/ScaleY` | 混合 DPI 撕裂、行宽跳变 |
| I3 | 解算是纯函数：`(mode, anchors, 卡片尺寸, 间距, 工作区) → 每卡矩形`，不依赖历史位置 | 重排结果随拖动历史漂移 |
| I4 | 解算后窗口矩形落进工作区，除非单个卡片尺寸大于工作区 | 卡片跑到屏幕外，用户找不回来 |
| I5 | 同一输入重复调用结果相同（幂等） | DPI 变化/重排风暴时闪烁 |
| I6 | 布局本身不写设置树；只有「拖动结束反算锚点」与「显式设为默认」才写 | 用户改配置被后台覆盖 |
| I7 | 尺寸未知时用上次有效值（`BodyHeight<=0 → CardHeight`），不因一次未测量而跳位 | 卡片闪烁 |
| I8 | `Auto` 判据只读锚点与静态尺寸，不读窗口实际位置 | 判据自反馈导致左右抖动 |
| I9 | 布局不改 `Locked` / `DisplayMode` / 主题字段 | 重排把用户主题清掉 |

## 6. 多显示器与 DPI

### 6.1 持久化与运行时分工

| 层 | 表示 | 谁负责 |
| --- | --- | --- |
| `settings.json` / `layouts.json` | DIP + 工作区相对偏移 + `MonitorDevice` 设备名 | `Settings` / `CardLayoutStore` |
| 运行时布局 | DIP（工作区相对），逐帧解算 | `CardLayoutCoordinator` |
| 窗口定位 | 物理像素（工作区绝对） | `OverlayWindow.ApplyPosition` |
| 反向（拖动/吸附） | 物理 → DIP：`(physical - WorkLeft) / ScaleX` | `OverlayController.SnapEditingStack` |

### 6.2 换算与取整

```csharp
// 与现有 DipToPhysical / PhysicalToDip 完全一致（CardLayoutCoordinator:451 附近），不要另写一套。
int DipToPhysical(double dip, double scale, int origin) => origin + (int)Math.Round(dip * scale);
double PhysicalToDip(int physical, double scale, int origin) => (physical - origin) / scale;
```

取整方向：**只在写窗口坐标时取整一次**，中间解算全程用 double。否则 150% 缩放下 10 张卡各差 1px，右对齐会整体漂 10px。

### 6.3 为什么纵向/横向必须禁跨屏（E1）

1. **DPI 不一致**：每张卡片窗口按所在屏 DPI 渲染，跨屏瞬间改变渲染缩放，`BodyHeight` 变化 → 行宽/列高跳变，且 `SizeChanged` 与 `LayoutIfNeeded` 会互相触发。
2. **工作区不一致**：锚点只相对**一个**工作区；跨屏后 x 需要两套钳制区间，`ClampCardLeft` 的「可见 80 DIP」规则不再收敛。
3. **用户体验**：卡片叠层是一块整体，被屏缝切开后既不能整体拖动也难以对齐（`SnapEditingStack` 只用一个工作区做吸附）。

因此：`Vertical` / `Horizontal` 只用 `Overlay.MonitorDevice` 指的那一块屏；单卡不允许自带屏幕。自由模式（C6）允许每卡 `CardPlacement.Monitor`，但仍要求「单卡完整落在某一块屏内」。

### 6.4 变化事件与重解算

| 事件 | 处理 |
| --- | --- |
| 显示器热插拔 / 分辨率变化 / 任务栏移动 | 重读 `ScreenGeometry`，**不写设置树**，只重排；`X/Y` 超出新工作区时夹取并 `Log.Info` 一次 |
| 换目标屏（设置页选显示器） | 保留 DIP 值，按新屏工作区重新夹取；若 `X/Y` 远超新工作区（> 工作区尺寸），视为「不可恢复」夹到 (0,0) 并 Warn |
| DPI 改变（拖到另一屏不适用，因为禁跨屏；缩放设置改变适用） | 只重算物理坐标，DIP 锚点不变 |
| 卡片增删 / 显隐 / 内容高度变化 | `Schedule()` 合并到一次 `DispatcherPriority.Render` 的 `SyncHeights + Layout` |

### 6.5 夹取顺序（固定顺序，不要各写一份）

```
1) 先把每卡解算到 DIP（未夹取）
2) 夹整叠起点：StartY（纵向）/ StartX 或 rightEdge（横向）
3) 逐卡夹取：纵向 ClampCardY，横向 ClampCardX
4) 换算物理坐标并写窗口
5) 只在越界时记日志（LogThrottle，30s）——不静默
```

## 7. 卡片顺序、间距、锚点、最大宽度

### 7.1 顺序

- **顺序 = `Settings.Cards` 列表顺序**，这是唯一权威顺序；布局不排序、不按 Kind 分组。
- 可见性：`CardSlot.Shown`（常驻卡 + 被呼出的卡）；`Resident=false` 且未呼出的卡不占位（现状）。
- 呼出卡片插入到它在列表中的位置，后面卡片整体让开（现状；横向同理，整行右移）。
- C6.1 自由布局给出每卡位置后，列表顺序仍作为**确定性 tie-break**（重叠时按列表顺序决定 Z 序与编辑命中顺序）。

### 7.2 间距与压缩

`Spacing` 的单位与含义在两种模式间**完全一致**：与上一张可见卡片在主轴上的间距（DIP），无模式转换。理由：一维条带只有主轴间距；给每卡两个间距字段（横向/纵向各一个）会让 DTO 变复杂且用户无法理解，切模式还要做单位换算。

空间不足时压缩间距（推广现有 `PlanStack` 的 `SpacingScale`）：

```
gaps = Σ spacing_i（可见卡数量 - 1）
contentSize = Σ sizes；rawSize = contentSize + gaps
if (rawSize > workSize && gaps > 0)
    SpacingScale = clamp((workSize - contentSize) / gaps, 0, 1)   // 只压间距，不缩卡片
else SpacingScale = 1
```

- 压缩到 0 仍超高/超宽 → 走 §7.5 越界策略。
- 压缩是**每次解算的派生值**，不落盘：工作区变大后间距自动恢复。
- 日志：压缩发生时 `LogThrottle.Failure`（30s）记一条「可见卡片总高/总宽 X 超过工作区 Y，已压缩间距」，恢复时记 `Success`（与现状 `_workAreaLog` 口径一致）。

### 7.3 卡片宽度与「最大宽度」语义

| 字段 | 语义 | 布局读取方式 |
| --- | --- | --- |
| `Style.FixedWidth = 0` | 自适应：宽度由内容/`TextCanvas` 上限决定，**只增不减**（防止数字位数变化时整块抖动） | 读 `CardWidth` 现状值 |
| `Style.FixedWidth > 0` | 硬上限，超出用省略号 | 同上 |
| C23 `CardSettings.SizeOverride`（待定） | 单卡宽/高覆盖（`UseGlobalGeometry=false` 时生效） | 统一经 `EffectiveCardSize(card, style)` 取，**布局不直接读字段**（§11.3） |
| 横向整行 | 每卡宽度仍由上表决定；整行超工作区走 §7.5 | `PlanRow` 只累加，不改卡片宽度 |

**不新增「最大宽度」字段**：`FixedWidth` 已经覆盖了「宽度上限」这个语义，再引一个 `MaxWidth` 会与 C23 的单卡覆盖、`TextCanvas` 的内容上限形成三源。

### 7.4 尺寸不一的卡片

| 模式 | 主轴 | 交叉轴 |
| --- | --- | --- |
| 纵向 | 逐卡累加自身高度 + 间距 | 用 `stackWidth = max(可见卡宽)` 做整体对齐基准；`Left/Right/Center` 分别给出每卡 X，**不拉伸卡片** |
| 横向 | 逐卡累加自身宽度 + 间距 | 用 `rowHeight = max(可见卡高)` 做基准；`Top/Middle/Bottom` 给出每卡 Y，**不拉伸卡片** |

结论：交叉轴对齐是「对齐」不是「等高/等宽」。这一点必须在设置页 ToolTip 里说清，否则用户会期待卡片被拉成一样宽。

### 7.5 越界处理策略（按优先级）

| 步骤 | 纵向 | 横向 |
| --- | --- | --- |
| 1 | 压缩间距（§7.2） | 压缩间距 |
| 2 | 平移整叠起点：`StartY = clamp(StartY, 0, workHeight-stackHeight)`；整叠仍超高时取 0 | 平移整行起点：`startX = clamp(startX, 0, workWidth-rowWidth)`；超宽时取 0 |
| 3 | 单卡高于工作区：`y=0` 并 `_cardHeightLog.Failure`（现状） | 单卡宽于工作区：`x=0` 并 `_cardWidthLog.Failure`（现状） |
| 4 | —— | 整行仍超宽：允许右端溢出工作区（不滚动、不换行），`LogThrottle.Warn` 记录一次，设置页不做阻断 |

第 4 步是**已知缺口**（记入 §14 风险 R5）：横向 + 多张宽卡在小屏上会溢出。真正的解（横向滚动或自动换行）由 C3 之后单独排期，不在本设计范围。

## 8. 排列算法伪代码

### 8.1 公共前置：解析生效枚举

```csharp
// 现有 ResolveAlign(settings, stackWidth) 的推广版：同时返回 H/V。
// 顺序与现有实现一致：显式设置 > 拖动覆盖 > Auto 判据 > 异常回落。
(string h, string v) ResolveAnchors(Settings s, double workWidth, double workHeight,
                                   double stackWidth, double rowHeight, CardSlot focus)
{
    string h = Settings.NormalizeHorizontalAnchor(s.Overlay.HorizontalAnchor);
    string v = Settings.NormalizeVerticalAnchor(s.Overlay.VerticalAnchor);

    if (h == HAnchorAuto) h = ResolveAutoHorizontal(s, workWidth, stackWidth, focus);
    if (v == VAnchorAuto && s.Overlay.LayoutMode == LayoutModeHorizontal)
        v = ResolveAutoVertical(s, workHeight, rowHeight, focus);

    return (h, v);
}

string ResolveAutoHorizontal(Settings s, double workWidth, double stackWidth, CardSlot focus)
{
    // 判据只读「锚点 + 静态尺寸/焦点卡中心」，不读窗口实际位置（I8）。
    double center = (focus is not null && focus.Shown)
        ? focus.Dialog.Overlay.X + focus.CardWidth / 2
        : s.Overlay.X + stackWidth / 2;
    return center < workWidth / 2 ? HAnchorLeft : HAnchorRight;   // 严格小于：中线归右，与现状一致
}

string ResolveAutoVertical(Settings s, double workHeight, double rowHeight, CardSlot focus)
{
    // 与 Auto(左右) 严格对称：条带的垂直中心在上半屏 -> 贴上边，否则贴下边。
    double center = (focus is not null && focus.Shown)
        ? focus.Dialog.Overlay.Y + focus.CardHeight / 2
        : s.Overlay.Y + rowHeight / 2;
    return center < workHeight / 2 ? VAnchorTop : VAnchorBottom;
}
```

### 8.2 纵向（保持现状等价，等价改写）

```csharp
struct StackPlan { double SpacingScale, StackHeight, StartY; double[] Tops, Heights; double WorkHeight; bool HasWorkArea; }

// 与现有 PlanStack(anchorY, workHeight, heights, spacings) 同签名同语义，只多一个 vAnchor。
StackPlan PlanVertical(double anchorY, double workHeight, double[] heights, double[] spacings, string vAnchor)
{
    double scale = ComputeSpacingScale(workHeight, heights, spacings);   // §7.2
    double[] tops = new double[heights.Length];
    double cursor = 0;
    for (int i = 0; i < heights.Length; i++)
    {
        if (i > 0) cursor += spacings[i - 1] * scale;
        tops[i] = cursor;
        cursor += heights[i];
    }

    double stackHeight = cursor;
    double start = vAnchor == VAnchorMiddle
        ? Math.Max(0, (workHeight - stackHeight) / 2)          // C4 纵向居中
        : ClampStackStart(anchorY, stackHeight, workHeight);    // 现状：Top

    return new StackPlan { SpacingScale = scale, StackHeight = stackHeight, StartY = start,
                           Tops = tops, Heights = heights, WorkHeight = workHeight, HasWorkArea = true };
}
```

每卡最终：`x = BaseX(h, stackWidth) + CrossOffset(h, stackWidth, cardWidth)`，`y = ClampCardY(StartY + Tops[i], heights[i], workHeight)`。

### 8.3 横向

```csharp
struct RowPlan { double SpacingScale, RowWidth, StartX; double[] Lefts, Widths; double WorkWidth; bool Overflow; }

RowPlan PlanRow(double anchorX, double workWidth, double[] widths, double[] spacings,
                string hAnchor, bool rightEdgePinned, double rightEdge)
{
    double scale = ComputeSpacingScale(workWidth, widths, spacings);
    double[] lefts = new double[widths.Length];
    double cursor = 0;
    for (int i = 0; i < widths.Length; i++)
    {
        if (i > 0) cursor += spacings[i - 1] * scale;   // 间距在主轴方向
        lefts[i] = cursor;
        cursor += widths[i];
    }

    double rowWidth = cursor;                       // 最后一张的右边缘
    double start;
    switch (hAnchor)
    {
        case HAnchorRight:
            // 右对齐：整行右边缘固定在 rightEdge（默认 anchorX + rowWidth，拖动后为 _rightEdge）。
            // 让第 i 张的「右边缘」与右边缘对齐，等价于整行从右往左生长。
            double right = rightEdgePinned ? rightEdge : ClampOffset(anchorX + rowWidth, rowWidth, workWidth);
            start = right - rowWidth;
            for (int i = 0; i < widths.Length; i++) lefts[i] = right - rowWidth + lefts[i];
            break;
        case HAnchorCenter:
            start = Math.Clamp((workWidth - rowWidth) / 2, 0, Math.Max(0, workWidth - rowWidth));
            for (int i = 0; i < widths.Length; i++) lefts[i] += start;
            break;
        default: // Left
            start = ClampOffset(anchorX, rowWidth, workWidth);   // 与现状 ClampStackStart 同一算法
            for (int i = 0; i < widths.Length; i++) lefts[i] += start;
            break;
    }

    return new RowPlan { SpacingScale = scale, RowWidth = rowWidth, StartX = start,
                         Lefts = lefts, Widths = widths, WorkWidth = workWidth,
                         Overflow = rowWidth > workWidth + 0.5 };
}

// 每卡最终 Y（交叉轴）：
double CrossY(string vAnchor, double rowHeight, double cardHeight, double anchorY) => vAnchor switch
{
    VAnchorTop    => anchorY,
    VAnchorMiddle => anchorY + (rowHeight - cardHeight) / 2,
    VAnchorBottom => anchorY + rowHeight - cardHeight,
    _             => anchorY,   // 已被 ResolveAnchors 判成 Top/Bottom
};
```

横向注意点：

1. **宽度变化不漂移**：`HAnchorRight` 时固定的是整行右边缘（`_rightEdge`），卡片变宽时整行向左扩，右边缘不动——与纵向 `X = _rightEdge - CardWidth` 的思路一致。
2. **`VAnchorBottom` 同理需要 `_bottomEdge`**：条带底边固定，卡片变高时向上扩。实现时先写 `_bottomEdge`，否则高度变化会导致整行上下跳。
3. **夹取**：`Y` 用窗口高（含阴影）夹到 `[0, workHeight-h]`；横向整行 `Y` 不随每卡变化（除 Middle/Bottom 的交叉轴偏移）。

### 8.4 模式分派

```csharp
void LayoutCore(bool animate, CardSlot appearing, bool preserveX = false)
{
    if (_suspended) return;                                  // 拖动中挂起（现状）
    Settings s = _settings();
    string mode = Settings.NormalizeLayoutMode(s.Overlay.LayoutMode);
    var screen = ScreenGeometry.Get(s.Overlay.Monitor, s.Overlay.MonitorDevice);
    if (mode == LayoutModeFree) { /* 交给 FreeLayoutHost（C6.1）；本设计仅保留挂载点 */ return; }

    if (mode == LayoutModeHorizontal) LayoutRow(animate, appearing);
    else LayoutStack(animate, appearing, preserveX);
}
```

### 8.5 复杂度与性能

- 单次解算是 `O(n)`，`n` = 可见卡片数（当前 ≤ 9），无分配或仅两个 `double[]`；每次 `Schedule` 只跑一次。
- 合并节流沿用现状：`DispatcherPriority.Render` + `_scheduled` 去重，避免 `SizeChanged` 风暴。
- 横向后每帧仍是「一次测量 + 一次定位」，不引入逐卡 `Layout` 递归；性能回归以 J1 基线为准（≤5%，J2 验收 §5）。

## 9. 旧配置迁移

### 9.1 映射表（`Style.CardAlign` → `Overlay.HorizontalAnchor`）

| 旧值（大小写不敏感） | 新 `LayoutMode` | 新 `HorizontalAnchor` | 视觉结果 |
| --- | --- | --- | --- |
| `Left` / `left` | `Vertical` | `Left` | 与现状逐像素相同 |
| `Right` / `right` | `Vertical` | `Right` | 相同 |
| `Auto` / `auto` | `Vertical` | `Auto` | 相同（自动左右判据未变） |
| 空 / 缺失 / 未知 | `Vertical` | `Auto` | 与 `NormalizeCardAlign` 兜底一致 |

`VerticalAnchor` 不在迁移表内：旧配置没有这个概念，一律保持默认 `Top`（与现状等价）。

### 9.2 `SchemaVersion` 决策：**不升**（设计时 7，当前基线已是 8，本次保持 8 不变）

理由（直接引用 `src/Core/SettingsLoader.cs:178` 的既有结论）：升到 v8 会把**所有现有 v7 配置**挡在两条错误分支上——
`version > 当前` 走只读加载（用户改完设置无法保存），`version < 当前` 除 `6→7` 外一律按损坏处理（备份后重置）。
而本次改动是**纯新增字段 + 旧字段语义冻结**，新增字段在旧文件里缺失时反序列化自然取默认值，不需要版本门。

代价与缓解：

- 代价：`v7` 文件里可能同时存在 `style.cardAlign` 与新字段，出现双源。缓解：**明确规定新字段优先**（§9.3），布局代码只读新字段，`CardAlign` 只作为迁移输入。
- 代价：旧版本程序读新文件时，`CardAlign` 若被清空会退回 `Auto`。缓解：迁移**不清空** `CardAlign`（保持原值不动），只写新键；旧版本程序仍能按旧字段工作。

### 9.3 迁移实现范式（复用 `ApplyDisplayModeMigration` 的免升版键改写）

在 `SettingsLoader` 的「反序列化前」阶段执行，与 `ApplyDisplayModeMigration`（`:180-207`）同一位置、同一招式：拿到 root 字典，改写键，返回 `true` 让调用方 `needsSave`。

```csharp
// 返回 true 表示改写了 JSON，需要回写磁盘（needsSave）。
static bool ApplyCardAlignMigration(Dictionary<string, object> root)
{
    var overlay = GetObject(root, "overlay");
    var style = GetObject(root, "style");
    if (overlay is null) return false;

    // 1) 新键已存在且非空 -> 用户已经用新版本保存过，绝不再覆盖（幂等 + 不倒退）。
    string existingMode = ReadString(overlay, "layoutMode");
    if (!string.IsNullOrWhiteSpace(existingMode)) return false;

    // 2) 读旧值（大小写不敏感；缺失/空/未知都按 Auto）。
    string legacy = Settings.NormalizeCardAlign(ReadString(style, "cardAlign"));
    string hAnchor = legacy switch
    {
        Settings.CardAlignLeft  => Settings.HAnchorLeft,
        Settings.CardAlignRight => Settings.HAnchorRight,
        _                       => Settings.HAnchorAuto,
    };

    // 3) 只写新键：layoutMode 明确写 Vertical（旧配置只有垂直堆叠）；verticalAnchor 不写，走默认 Top。
    //    不动 style.cardAlign：旧版本程序回滚时仍能正常工作，不制造双源冲突（新字段优先）。
    overlay["layoutMode"] = Settings.LayoutModeVertical;
    overlay["horizontalAnchor"] = hAnchor;

    Log.Info($"设置迁移：卡片对齐 {legacy} -> 布局纵向 / 水平对齐 {hAnchor}");
    return true;
}
```

顺序约束：`ApplyCardAlignMigration` 必须在 `ApplyDisplayModeMigration` **之后**执行（前者读 `overlay.displayMode` 之外不依赖它，但两者都改 root 字典，固定顺序可避免将来再插一个迁移时分不清谁先谁后；建议在加载器里排成显式的迁移链 `v6ToV7 → displayMode → cardAlign`）。

### 9.4 边界情况

| 情况 | 行为 |
| --- | --- |
| 文件缺 `overlay` 节点 | 不动，走正常反序列化（缺失字段取默认，效果同迁移） |
| `layoutMode` 存在但为空字符串 | 视为缺失，执行迁移 |
| `layoutMode` 存在但未知值（手改如 `Wrap`） | 视为缺失仍执行迁移；迁移后 `NormalizeLayoutMode` 兜底为 `Vertical` |
| 只有 `horizontalAnchor` 没有 `layoutMode` | 视为「用户改过一半」，只补 `layoutMode = Vertical`，**不覆盖** `horizontalAnchor` |
| `version` 缺失但结构是当前格式 | 同样执行迁移（与 `needsSave` 分支一致） |
| `version == 6` | 先 `MigrateV6ToV7`，再跑本迁移（`CardAlign` 在 v6→v7 中未被改动，安全） |
| `version > 7`（更高版本） | 不迁移（只读加载，禁止写回） |

### 9.5 迁移的单测（`tests/TestRunner`）

1. 构造 `{ version: 7, style: { cardAlign: Left }, overlay: { x: 48, y: 48 } }` → 迁移后 `layoutMode == Vertical`、`horizontalAnchor == Left`、`cardAlign` 仍为 `Left`。
2. `Right` / `Auto` / 缺失 / `XYZ` / `null` 五种输入各自映射正确。
3. 幂等：连续两次迁移，第二次返回 `false`（不重复写）。
4. 新键已存在（`layoutMode=Horizontal`）时，`cardAlign=Left` 不被覆盖，返回 `false`。
5. 迁移后 `Settings.SchemaVersion == 7`（不升版断言）。
6. 迁移后完整往返 `Json.Serialize → Deserialize` 结果稳定。

## 10. 设置页设计

### 10.1 分区归属

新增分区 **`appearance.layout`（外观 › 布局）**，`Order = 13`（排在「卡片」12 之后、「文字」15 之前），注册到 `SettingsSectionCatalog.CreateAppearancePage()`。

为什么独立成分区，而不是塞进「卡片」：

1. 「卡片」分区的语义是**卡片外观**（有效性标记等），布局是**几何**；混在一起后，`AppearanceChanged` 回调（标脏 + 清主题身份 + 重建预览）会被几何改动触发，把用户的主题名清掉（`SettingsSectionContext.AppearanceChanged` 的注释已明确这是硬约束）。
2. 布局分区后续要接 C4（居中）、C5（边缘条方向）、C23（全局尺寸开关），三波改动都在同一分区内落地，避免三个 owner 抢同一个文件。
3. 搜索可达性：分区标题「布局」参与搜索结果标题（`页面 › 分区 › 行`），比埋在「卡片」里更容易命中。

**过渡期约束（重要）**：现有「外观 › 卡片 › 对齐方式」行写的是 `Style.CardAlign`（`AppearanceCardsSection.cs:50-51`）。C3 实现时必须**同一批**完成两件事：

- 在 `AppearanceCardsSection` 删除「对齐方式」行（连同 `_align`、`WriteAlign`、`Reload` 里的 `SelectedIndex` 回填）；
- 在 `appearance.layout` 新增「水平对齐」行。

否则两行会双写（一行写废弃字段、一行写新字段），用户改一处、另一处回填旧值，出现「设置不生效」。此文件属公共文件，按 J2 计划 §3 需由 Lead 定序，不能与其它 owner 并行改。

### 10.2 行设计（目标态）

全部使用 `CardSettingsForm` 的 `Add*` 控件（`AddSegmented` / `HostCombo` / `AddToggle`），不手摆 `Grid`、不 `new ComboBox`（AGENTS §4.1 棘轮）。

| 行标签 | 控件 | 选项 / 值域 | 写回字段 | 搜索词（Hint） | 显隐条件 |
| --- | --- | --- | --- | --- | --- |
| 布局方式 | `AddSegmented`（或 `HostCombo(220)`） | 纵向卡片 / 横向卡片 / 自由布局 | `Overlay.LayoutMode` | 布局方式 排列 纵向 横向 自由 卡片 | 恒显示 |
| 水平对齐 | `HostCombo(220)` | 左对齐 / 居中 / 右对齐 / 自动（左右） | `Overlay.HorizontalAnchor` | 水平对齐 左 居中 右 自动 左右 边缘条 | 恒显示；自由布局时置灰并加 ToolTip「自由布局下由卡片位置决定」 |
| 垂直对齐 | `HostCombo(220)` | 顶对齐 / 居中 / 底对齐 / 自动（上下） | `Overlay.VerticalAnchor` | 垂直对齐 上 下 顶 底 居中 自动 上下 边缘条 | 纵向：只列「顶对齐 / 居中」；横向：四档；自由：置灰 |
| 全部使用全局设定 | `AddToggle`（C23） | 开 / 关 | `Style.UseGlobalGeometry`（C23 定名） | 全局 尺寸 全局设定 卡片尺寸 拖边缘 | 恒显示（后续 C23） |

文案与现有页一致：标签用 2–4 个汉字，枚举值用「X对齐」；`Auto` 的两个语义必须在文字上分开写成 **自动（左右）** 与 **自动（上下）**，否则用户无法区分两个同名字段（风险 R1）。

不写小字说明（AGENTS §10）：三种布局的差别用选项名 + ToolTip 表达；不要 `AddDescription` 解释「纵向是从上到下」这类用户能直接推出来的事。

### 10.3 上下文关联（显隐矩阵）

| 当前 LayoutMode | 布局方式 | 水平对齐 | 垂直对齐 | 全局尺寸开关 |
| --- | --- | --- | --- | --- |
| Vertical | 纵向卡片 | 可用（4 档） | 可用（顶/居中） | 可用 |
| Horizontal | 横向卡片 | 可用（4 档） | 可用（4 档） | 可用 |
| Free | 自由布局 | 置灰 | 置灰 | 可用（自由布局同样需要尺寸来源） |

实现方式（避免双控件同步问题）：**同一个 `ComboBox`，模式切换时重建 `Items`**，重建前把当前语义值记下、重建后按值回填 `SelectedIndex`；**不要**用两个控件互相显隐（会出现两处 `SelectedIndex` 各写一次、回填顺序依赖）。

纵向 → 横向时 `VerticalAnchor=Bottom` 需要处理：纵向分支原本不提供 Bottom 选项，但用户可能从横向带值切过来。此处**不收窄字段值**，只让 combo 在纵向分支显示为「顶对齐」；切回横向时恢复 Bottom。这与 §4.2「自由模式不清零」同一原则：不丢用户选择，只改显示。

### 10.4 写回与立即重排

现状：外观字段改动走 `context.AppearanceChanged`（标脏 + 清主题身份 + 重建预览）；几何字段（如「应用位置」）走 `context.OnPosition` 立即移动。

布局字段属于**几何**，需要新回调：

```csharp
// SettingsSectionContext 新增（最小改动，不碰 AppearanceChanged 语义）
public Action LayoutChanged { get; init; }   // 布局字段改动：标脏（Changed）+ 立即重排
```

接线（`SettingsWindow` → `OverlayController`）：

```csharp
LayoutChanged = () =>
{
    Changed?.Invoke();          // 只标脏：不清主题身份
    _controller.RelayoutNow();  // = _layout.EndDrag(null, null) 的等价入口：清拖动覆盖 + 立即 LayoutCore
};
```

**不写 `AppearanceChanged`**：布局不是外观令牌，接上去会把 `Style.ThemeName` / `AppearanceId` 清空并随保存落盘（`SettingsSectionContext` 的注释写明过 C-1 事故）。

### 10.5 搜索可达性清单

设置搜索是**字符子序列**匹配（`SettingsSearch.cs`，不分大小写、按空白分词），候选标题是「页面 › 分区 › 行」，匹配串是 `标题 + Hint`。因此：

- 「布局」必须出现在分区 `Title` 里（已满足）；
- 「上下」「左右」必须出现在对应行的 Hint（否则用户搜「上下」找不到自动上下）；
- 「边缘条」「居中」「跨屏」建议进 Hint，方便 C4/C5/E1 落地后仍复用同一入口；
- 不要指望用户搜「Auto」：中文 Hint 里不要出现英文枚举名。

## 11. 与 C4 / C5 / C23 / C6.1 的接口

### 11.1 C4（纵向居中）：不新增字段

C4 的「卡片居中排列（仅纵向）」= `Overlay.VerticalAnchor = Middle` 且 `LayoutMode = Vertical`：

| C4 需要的 | 本设计提供 |
| --- | --- |
| 设置项 | 报「垂直对齐 = 居中」；纵向分支已放开 Middle 选项 |
| 算法 | `PlanVertical(..., vAnchor=Middle)` → `StartY = max(0, (workHeight - stackHeight)/2)`（§8.2） |
| 边界 | 整叠超高时先压缩间距（§7.2），仍超高 `StartY=0` + 形态日志（现状口径） |
| 与拖动的关系 | 居中位置是派生锚点：拖动结束把解算出的 `StartY` 反算回 `Overlay.Y`，使切到 Top 时不跳变（§5.2） |

**禁止** C4 另加一个 `bool VerticalCenter` 字段：会出现两个真源（bool 与 VerticalAnchor 谁优先），且与横向的居中语义无法统一。

### 11.2 C5（边缘条手动方向）

边缘条与布局的关系是**「方向来自布局/卡片，几何来自 C5」**：

```csharp
// C5 字段（`StyleSettings`，由 C5 owner 添加）：
public const string EdgeBarSideAuto = "Auto";    // 由布局决定
public const string EdgeBarSideLeft = "Left";
public const string EdgeBarSideRight = "Right";
public const string EdgeBarSideTop = "Top";
public const string EdgeBarSideBottom = "Bottom";
public string EdgeBarSide = EdgeBarSideAuto;      // C5；本设计只定义 Auto 的解析规则

// 解析函数在布局侧（因为需要 resolved 对齐与卡片在条带中的位置）：
string ResolveEdgeBarSide(string configured, string mode, string hAnchor, string vAnchor,
                           double cardCenterX, double workWidth)
{
    if (configured != EdgeBarSideAuto) return configured;
    // 自动：纵向布局 -> 左右条（由 resolved H 决定）；横向布局 -> 上下条（由 resolved V 决定）。
    if (mode == Settings.LayoutModeVertical)
        return hAnchor == Settings.HAnchorRight ? EdgeBarSideRight
             : hAnchor == Settings.HAnchorCenter
               ? (cardCenterX < workWidth / 2 ? EdgeBarSideLeft : EdgeBarSideRight)
               : EdgeBarSideLeft;
    if (mode == Settings.LayoutModeHorizontal)
        return vAnchor == Settings.VAnchorBottom ? EdgeBarSideBottom : EdgeBarSideTop;
    return Settings.EdgeBarSideLeft;   // Free 由 C6.1 的每卡方向覆盖
}
```

契约要点：

- C5 **只画**，不改排列；边缘条宽度/颜色/擦除动画仍走现有 `Style.EdgeBar*` 字段。
- 自动方向的判据必须复用布局已 resolved 的 H/V（`OverlaySurface` 现有 `SetResolvedCardAlignment` 就是这条通道的雏形，`OverlaySurface.cs:378-421`），不要另算一遍，否则边缘条与布局对不上。
- C6 描述的「边缘条自动状态两种（左右/上下）由单卡决定」：单卡在自由模式下带自己的 `CardPlacement.EdgeBarSide`，布局侧不参与。

实现补充（task-19 落地）：`StyleSettings.EdgeBarSide` 已加，取值 `Auto/Left/Right/Top/Bottom`，`Settings.NormalizeEdgeBarSide` 归一（未知 → Auto）。解析函数签名与设计一致：`Settings.ResolveEdgeBarSide(configured, layoutMode, hAnchor, vAnchor, cardCenterX, workWidth)`。表面层 `OverlaySurface.ResolveEdgeBarSide` 调用它，`ApplyEdgeBarSide` 负责竖条（固定 `Width`、`Height=NaN`）与横条（固定 `Height`、`Width=NaN`）的两种几何；`CardShapeGeometry.Build` 的第四个参数从 `bool barRight` 改为 `string barSide`，四向直角/切角都做了闭合。设置页在「外观 › 背景 › 边缘条」组里加「方向」下拉，仅边缘条开启时可见，默认「跟随布局」。

### 11.3 C23（全局尺寸开关 + 拖边缘改大小）

接口原则：**布局不认识 C23 的字段，只调用一个统一的尺寸函数**。

```csharp
// 布局侧唯一读取卡片尺寸的入口（契约层，C23 已落地，见 src/Contracts/Core/Settings.cs）：
//   Settings.EffectiveCardSize(card, style, useGlobal, measuredWidth, measuredHeight, out width, out height)
//     useGlobal            = Overlay.UseGlobalGeometry（true = 全部使用全局设定）
//     宽度：!useGlobal 且 card.WidthOverride > 0 -> 覆盖值；否则 measuredWidth（<=0 时回落 style.FixedWidth）
//     高度：!useGlobal 且 card.HeightOverride > 0 -> 覆盖值；否则 measuredHeight
// 字段：CardSettings.WidthOverride / HeightOverride（0 = 未覆盖，归一时 clamp 宽 120..4000、高 40..4000）
// 开关放 OverlaySettings.UseGlobalGeometry 而不是 StyleSettings：外观包快照只重置 Style 字段，
// 放 Style 里会被换包/应用外观连带重置（与布局三字段同理，见 §3.1）。
```

拖边缘改大小的归属：

| 环节 | owner | 与布局的关系 |
| --- | --- | --- |
| 进入编辑位置（`BeginLayoutEdit`） | `OverlayController`（已有） | 布局挂起（`_suspended=true`），不重排 |
| 拖卡片本体 | `OverlayController` | 布局在松手时反算锚点（`SnapEditingStack`，已有） |
| 拖卡片边缘改尺寸 | C23 | `OverlayWindow.TryBeginResize/PollResize` 只在 `_layoutEditing && ResizeEnabled` 时接管；松手 `FinishResize` → `Moved` → `SettingsApplier.OnCardMoved` 先 `ConsumeResize` 再写覆盖值、重排、保存 |
| 尺寸写回 | C23 | 写 `CardSettings.WidthOverride/HeightOverride` 后走 `context.Changed`（不是 `AppearanceChanged`），再 `RefreshSlot` + `Layout()` |

实现补充（task-19 落地）：

- 命中区只在右边与下边各 12 DIP，右下角双轴；悬停光标 `SizeWE/SizeNS/SizeNWSE`。
- 预览期直接改 `Surface.Width/Height`（布局挂起），松手才归一化写回；变化小于 0.5 DIP 视为点击，回 `ApplyCardSize` 不产生覆盖。
- 「全部使用全局设定」关闭后，`ResizeEnabled` 才为 true（由 `CardLayoutCoordinator.CommitSlot` 与 `SettingsApplier` 注入），所以全局模式拖边缘不会改到单卡尺寸。
- 卡片窗口宽高读取改为 `ActualWidth - (Surface.Margin.Left + Surface.Margin.Right)`：投影留白随外观包在 10 / 14 DIP 间变化，写死 20 会让同尺寸卡片在不同包下差 8 DIP。

约束：`Overlay.Locked = true`（鼠标穿透）时卡片不可交互，C23 的拖边缘必须先在设置里关闭穿透或走「编辑位置」入口（现状 `BeginLayoutEdit` 已有该语义），本设计不改变这条。

### 11.4 C6.1（自由栅格）的占位契约

本设计只声明自由模式的**挂载点与字段草案**，字段由 C6.1 定稿：

```csharp
// 草案：CardSettings 新增（C6.1 定稿后替换）
public sealed class CardPlacement
{
    public string MonitorDevice;   // 允许跨屏（E1 只约束纵/横模式）
    public int TileX, TileY;       // 网格坐标（稠密 160 / 普通 80）
    public int SpanX = 1, SpanY = 1;
    public double? Width, Height;  // 覆盖尺寸（与 C23 的 SizeOverride 合并为同一字段，不双源）
    public string EdgeBarSide;     // 单卡边缘条方向（C6「由单卡决定」）
    public int Z;                  // 叠放序，默认按 Cards 列表顺序
}
```

挂载点：`LayoutCoordinator` 在 `LayoutMode == Free` 时**直接 return**，由 `FreeLayoutHost`（C6.1）产生每卡矩形；两者共用 `ApplyPosition` / 夹取 / DPI 换算（§6.2），不重复实现定位。

### 11.5 与 `CardLayoutStore`（命名布局）的关系

`CardLayoutEntry{Id,Kind,Resident,Hotkey,Spacing}`（`src/Core/CardLayoutStore.cs`）保存的是**卡片集合与间距**，不含屏幕/锚点/模式。
布局字段（`X/Y/Monitor/MonitorDevice/LayoutMode/HorizontalAnchor/VerticalAnchor`）留在 `settings.json` 的 `overlay` 节点，不并入命名布局：

理由：命名布局是「换一套卡片组合」，屏幕与锚点是设备相关状态；把锚点存进可分享的布局文件，会在换机器后被错误应用（`CardLayoutStore` 的注释已明确「只存布局字段，绝不写凭据」的同类顾虑）。

### 11.6 与拖动覆盖（`_alignOverride`）的对接

现状 `BeginDrag/EndDrag` 用单个 `_alignOverride` 承载「松手时吸附到哪边」。横向布局后需要**两个轴各自的覆盖**，否则横向松手会同时把 X 和 Y 吸附。

设计：把 `_alignOverride` 拆成 `_hOverride` / `_vOverride`（`null` 表示不覆盖）；`EndDrag(slot, resolvedH, resolvedV)` 签名扩展。这是 W3/C3 的代码改动点，本文只规定语义：

- 拖动期间布局挂起，松手时按「离哪边近」求 resolved，写入对应轴的覆盖；
- 设置里的对齐值变化会清空两个覆盖（现有 `_lastAlignSetting` 判据推广到两个字段）；
- 抹除覆盖（`EndDrag(null, null, null)`）→ 回到设置值 + 清 `_rightEdge/_bottomEdge`。

## 12. 实现落点清单（W3，按序）

| 序 | 文件 | 改动 | 归属 |
| --- | --- | --- | --- |
| 1 | `src/Contracts/Core/Settings.cs` | 新增常量与三字段、`NormalizeLayoutMode/HorizontalAnchor/VerticalAnchor`、`ApplyLayoutCombinationRules`、`Normalize` 调用 | 公共文件（Lead 定序） |
| 2 | `src/Core/SettingsLoader.cs` | `ApplyCardAlignMigration`（免升版键改写），排在 `ApplyDisplayModeMigration` 之后 | 与 1 同批 |
| 3 | `src/Ui/CardLayoutCoordinator.cs` | `ResolveAnchors` 推广、`PlanVertical` 增 `vAnchor`、新增 `PlanRow`、`_bottomEdge`、`_hOverride/_vOverride` | C3 |
| 4 | `src/Ui/OverlayController.cs` | `EndDrag` 签名扩展、`RelayoutNow()` 入口 | C3 |
| 5 | `src/Ui/Settings/SettingsSectionContext.cs` | 新增 `LayoutChanged` 回调 | C3 |
| 6 | `src/Ui/Settings/Sections/AppearanceCardsSection.cs` | 删除「对齐方式」行与 `WriteAlign` | 与 7 同批 |
| 7 | `src/Ui/Settings/Sections/AppearanceLayoutSection.cs`（新） | 布局分区（§10.2/10.3） | C3 |
| 8 | `src/Ui/Settings/SettingsSectionCatalog.cs` | 注册 `appearance.layout` | 与 7 同批 |
| 9 | `src/Ui/OverlaySurface.cs` | 只把边缘条/描边的方向改为读 `ResolveEdgeBarSide`（C5 才真正生效） | C5 |

注意：8 个文件里有 4 个是 J2 计划 §3 列出的公共文件，**必须串行、同一 owner**。本文不请求任何代码改动。

## 13. 单测设计（`tests/TestRunner`，纯逻辑，无 UI）

| 组 | 用例 | 断言要点 |
| --- | --- | --- |
| 归一化 | `NormalizeLayoutMode`：Vertical/vErTiCaL/H/FREE/空/null/`Wrap` | 未知一律 Vertical；大小写不敏感 |
| 归一化 | `NormalizeHorizontalAnchor`：Left/center/Right/auto/空/`middle` | `middle` 在 H 轴是未知 → Auto（不能误映射成 Center） |
| 归一化 | `NormalizeVerticalAnchor`：top/middle/bottom/auto/`center`/空 | `center` 兼容映射到 Middle（旧文案兼容） |
| 组合 | 纵向 + Bottom / 纵向 + Auto | 收窄为 Top；`Log.Warn` 只记一次（用日志桩断言次数） |
| 组合 | 自由 + 任意 H/V | 值不被清零 |
| 默认 | 新建 `Settings` | `LayoutMode=Vertical`、`H=Auto`、`V=Top` |
| 纵向等价 | 与现有 `PlanStack` 同输入 | `Tops/StartY/SpacingScale` 逐值相等（0.5 DIP 容差） |
| 纵向居中 | V=Middle，stackHeight < workHeight | `StartY == (workHeight-stackHeight)/2` |
| 纵向居中 | V=Middle，stackHeight > workHeight | 间距已压缩到 0；`StartY == 0` |
| 横向 | 宽度不一 3 张 + H=Left | `Lefts == [x, x+w0+s, x+w0+s+w1+s]`、`RowWidth` 正确 |
| 横向 | H=Right + `_rightEdge` 固定 | 最后一张右边缘 == rightEdge；首张随宽度向左扩 |
| 横向 | H=Center | 整行居中；`(workWidth-RowWidth)/2` |
| 横向 | V=Top/Middle/Bottom | 每卡 Y 分别为 `Y`、`Y+(rowH-h)/2`、`Y+rowH-h` |
| 自动(上下) | 条带中心 < 半屏 / > 半屏 / 恰等于半屏 | Top / Bottom / Top（严格小于，与左右自动一致） |
| 自动(上下) | 焦点卡在另一半屏 | 以焦点卡中心为准 |
| 越界 | 整行超宽 | `Overflow == true`；间距已压到 0；不抛异常 |
| 越界 | 单卡高于/宽于工作区 | 夹到 0；节流日志 Failure 一条 |
| DPI | 100/125/150/200/300% 往返 | `DipToPhysical→PhysicalToDip` 误差 < 1/scale；负 WorkLeft（左侧副屏）正确 |
| 序列化 | 新三字段往返 + 缺键取默认 | `SchemaVersion` 仍 7 |
| 迁移 | §9.5 的 6 条 | 见上 |

测试纪律：这些用例不依赖 WPF 窗口，直接构造 `Settings` 与尺寸数组调用静态计划函数；`Log` 用现有测试桩（`tests/README.md` 的口径）。

## 14. 风险与未决问题

| 编号 | 风险 / 未决 | 影响 | 缓解 |
| --- | --- | --- | --- |
| R1 | 两个 `Auto` 同名不同轴 | 用户与实现都可能误读；搜索「自动」两行都命中 | 标签与 Hint 强制写成「自动（左右）」「自动（上下）」；代码里用 `HAnchorAuto`/`VAnchorAuto` 两个常量，不用裸 `Auto` |
| R2 | 横向 `H=Right` 向左生长 | 宽度变化时整行左边缘跳动（若忘记 `_rightEdge`）；V=Bottom 同理需要 `_bottomEdge` | 两个边缘都做成显式字段 + 单测覆盖「宽度变化右/下边缘不动」 |
| R3 | 迁移双写窗口 | 若旧设置页行未同批删除，会出现「改了不生效」 | C3 实施时把 §12 的 1/2/6/7/8 作为一次原子改动；验收加一条人工检查 |
| R4 | 纵向 + Bottom 被静默收窄 | 用户手改 JSON 后设置被改但无提示 | 归一化时 `Log.Warn` 一次（§4.3）；设置页纵向分支不提供该选项 |
| R5 | 横向整行超宽只告警、不滚动 | 小屏 + 多张宽卡会溢出屏外 | 明确列为已知缺口；C3 之后单独排期「横向滚动/换行」 |
| R6 | C4 若另加 bool 字段 | 两个真源，切换时跳变 | 本文明确禁止；C4 owner 按 §11.1 只用 `VerticalAnchor` |
| R7 | 混合 DPI / 多屏真机缺口 | 本设计只能给公式，无法在单屏环境证明 | W3 验收要求真实 3840×2160@150% 与至少双屏；做不到就在交付里如实记缺口（J2 计划 §6.4 同一要求） |
| R8 | 自由模式与 C23 的尺寸字段可能双源 | `CardPlacement.Width` 与 `SizeOverride` 语义重叠 | §11.4 明确「C23 与 C6.1 合并为同一字段」，由 C6.1 定稿时收口 |
| R9 | `Locked=true` 时拖边缘不可用 | 用户以为 C23 坏了 | C23 的 ToolTip 与设置状态行给出「鼠标穿透开启时无法拖动」提示；不新增字段 |

## 15. 验收对照（I.4 验收项 → 章节）

| 验收项 | 本文章节 | 判定方式 |
| --- | --- | --- |
| 旧 `Left/Right/Auto` 映射表 | §9.1 | 表格存在且与 `NormalizeCardAlign` 一致；§9.5 单测 |
| 非法组合拒绝策略 | §4.2 / §4.3 | 矩阵 + `ApplyLayoutCombinationRules` 伪代码 |
| 默认「纵向 + 自动(左右)」 | §3.1 / §4.4 | 默认值表 + 等价性断言 |
| C6.1 可直接引用 | §11.4 | `CardPlacement` 字段草案 + 挂载点 |
| 单测设计 | §13 | 21 条用例表 |
| 纵向/横向/自由三态 | §4.1 | 模式×轴关系表 |
| 与 X/Y/Monitor/Locked/DisplayMode 关系 | §5.1 | 职责表 |
| 多显示器与 DPI 坐标口径 | §6 | 四层表示 + 换算公式 + 禁跨屏理由 |
| 顺序/间距/锚点/最大宽度 | §7 | 四张小节 + 不变量 I3/I7 |
| 排列算法伪代码 | §8 | PlanVertical / PlanRow / ResolveAnchors |
| 设置页标签/搜索词/上下文关联 | §10 | 行表 + 显隐矩阵 + Hint 清单 |
| SchemaVersion 决策 | §9.2 | 保持当前版本不变 + 理由引用 |
| 与 C4/C5/C23 接口 | §11 | 三个子节 + 禁止事项 |

## 16. 实现状态（task-18 / W3，2026-12-12）

本节记录代码落地后与设计正文的**实际差异与缺口**。正文描述目标契约，仍以正文为准；实现偏离处在此显式列出，避免后续按设计读代码时对不上。

### 16.1 落地文件

| 文件 | 状态 | 说明 |
| --- | --- | --- |
| `src/Contracts/Core/Settings.cs` | 已实现 | 三字段 + 常量 + 六个归一/解析函数；迁移放在 `Normalize`（见 16.2） |
| `src/Ui/CardLayoutCoordinator.cs` | 已重写 | `LayoutCore` 按模式分派 `SimulateStack` / `SimulateRow`；新增 `RowPlan`、`PlanRow`、`ResolveStart`、`CrossOffset`、`ClampRowStartX`、`ClampRowRight`、`ClampCardX`、`ClampCardLeftInRow`、`ResolveHorizontalAnchor`、`ResolveVerticalAnchor`、`_bottomEdge` |
| `src/Ui/CardFrame.cs` | 已改 | `CardShapeGeometry.Build` 改为 `string barSide`，四向直角 + 切角；`CardFrame.BarSide` |
| `src/Ui/OverlaySurface.cs` | 已改 | `_barSide` 替代 `_barRight`；`ApplyEdgeBarSide` 竖条/横条两种 Auto 尺寸；`ResolveEdgeBarSide` 复用 `Settings.ResolveEdgeBarSide` |
| `src/Ui/Settings/Sections/AppearanceLayoutSection.cs` | 新增 | Id `appearance.layout`、Order 13，三行 HostCombo |
| `src/Ui/Settings/Sections/AppearanceCardsSection.cs` | 已改 | 删除「对齐方式」整行（含 `_align`、`WriteAlign`、Reload 回填），只留 C20 有效性标记 |
| `src/Ui/Settings/SettingsSectionCatalog.cs` | 已改 | `CreateAppearancePage` 在卡片与文字之间注册 layout |
| `src/Ui/SettingsApplier.cs` | 已改 | 拖动夹取与松手反算按横向/纵向分支；`PlanRowVisible` + `ClampCardLeftInRow` + 行锚点反算 |
| `src/SelfTest.cs` | 已改 | `RunCardLayoutChecks` 新增归一化、组合收窄、边缘条方向、PlanRow 主轴/交叉轴、间距压缩、行内夹取断言 |
| `tests/MirrorpondHUD.Tests/LayoutModelTests.cs` | 新增 | 归一化 / 迁移 / 收窄 / 边缘条 / PlanRow 共 30 例 |
| `tests/MirrorpondHUD.Tests/WindowRegionGeometryTests.cs` | 已改 | 适配 `Build` 新签名，并覆盖四向边缘条几何闭合 |

### 16.2 与正文的差异（有意为之）

1. **迁移位置**：§9.3 原计划在 `SettingsLoader` 增加 `ApplyLayoutMigration`（改 root 字典、返回 `needsSave`）。实际实现改在 `Settings.Normalize`：`HorizontalAnchor` 为空串时按 `Style.CardAlign` 推导一次，写回后恒非空。
   - 理由：契约层纯函数可被单测直接断言，且不必碰加载器；空串本身就是「该键从未写过」的天然标记，幂等无需额外位。
   - 差别：不会触发 `needsSave`（旧文件在用户第一次保存前不落新键）。行为上等价——每次加载都会得到同一结果，且不会覆盖用户已写入的新值。
   - 因此 `SchemaVersion` **完全没动**（保持 8），`CardAlign` 保持原值不清空（旧版本回滚仍可读）。
2. **设置页控件**：§10.2 允许 `AddSegmented` 或 `HostCombo`，实现选 `HostCombo`（三行 220 宽），与相邻分区一致；未做分段控件。
3. **自由模式**：`LayoutCore` 在 `LayoutMode == Free` 时直接 `return`（C6.1 挂载点）。切到自由后卡片停在最后位置，两轴值保留不清零——与 §11.4 一致。
4. **纵向 `Bottom/Auto` 收窄**：由 `Settings.Normalize` 的 `ApplyLayoutCombination` 执行（`Log.Warn` + 改 `Top`），不是布局层临时兜底；所以布局层看到的纵向 `VerticalAnchor` 只会是 `Top`/`Middle`。
5. **自动（上下）判据**：`ResolveVerticalAnchor` 与 `ResolveHorizontalAnchor` 完全对称，读锚点与静态尺寸（焦点卡中心或整行中心对工作区中线），不读窗口实际位置，避免自反馈抖动。

### 16.3 已知缺口（未实现 / 未验证）

| 编号 | 缺口 | 影响 | 建议 |
| --- | --- | --- | --- |
| G1 | 横向整行超宽只压缩间距 + `LogThrottle.Warn`，不换行、不滚动 | 小屏 + 多张宽卡会溢出屏外（R5 的既定取舍） | 后续单独排期「横向滚动/换行」 |
| G2 | 上/下边缘条的擦入动画仍按横向矩形（`OverlayWindow.AnimateEdgeWipe` 只读 `EdgeBarOnRight`） | 上/下条的 wipe 从左右擦入，方向不一致 | `OverlayWindow.xaml.cs` 不在本次写域，需另开任务改为纵向 `RectAnimation` |
| G3 | 表面层解析「自动（上下）」时用卡片自身中心估算 `Top/Bottom`，拿不到布局层的真解算 | 边缘条在极少数临界位置可能与排列解算差一档（配色/几何不受影响） | 扩 `SetResolvedCardAlignment` 通道传两轴，或让布局层直接下发边缘条方向 |
| G4 | 多显示器 / 混合 DPI 只有公式与单屏验证 | 单屏 3840×2160@150% 实测正常；双屏与 100%/200% 混合未真机验证（R7） | 需真机双屏验收 |
| G5 | 内置截图模式无法呈现横向/纵向居中布局 | `--screenshot-cards` 自建垂直 `StackPanel`（`src/Ui/Screenshots.cs:119-266`），`--screenshot` 只画单卡，均不经过 `CardLayoutCoordinator`；本次另用临时脚本启动真实叠层并抓物理屏幕留档（见 16.4），未扩展截图模式本身 | 若需长期留档能力，另开任务给截图模式加「按当前 `LayoutMode` 排列」 |
| G6 | ~~C23 未做~~ → 已由 task-19 落地（见 16.5），不再是缺口 | — | — |
| G7 | C6.1 自由栅格未做 | 自由模式无自动排列 | 归 C6.1 |
| G8 | 拖边缘改尺寸没有 CLI 截图能力 | `--screenshot-*` 不进入「编辑位置」态，无法留档拖边过程；只能用运行期矩形枚举自证（16.5） | 若要长期留档，另开任务给截图模式加 resize 演示 |
| G9 | 尺寸覆盖不做内容重排，只改窗口与画布宽高 | 富内容（Markdown 长文、媒体）在覆盖高度内可能被裁切 | 属卡片渲染管线，非布局层职责 |
| G10 | 取消「编辑位置」只回滚预览尺寸，不还原已松手落盘的覆盖值 | 已保存的单卡尺寸需要再拖一次或删除覆盖字段 | 是否需要「本次编辑事务回滚」由 C23 后续定 |

### 16.4 验证记录（持 `samples/.j2-tools/build-lock.ps1` 串行）

- `dotnet build -c Release`：**0 警告 0 错误**。
- `bin/Release/MirrorpondHUD.exe --selftest --isolated`：**退出码 0**。
- `dotnet run --project tests/TestRunner/TestRunner.csproj -c Release`：**passed=298 failed=0 skipped=0**。中途曾出现 10 个既有断言失败（关于页新增、进度色/悬停色改名、字体混排后 `TextBlock.Text` 读回空串），已在本提交内一并修正；新增 49 例全绿。
- 截图（本机 3840×2160@150%）：
  - `--screenshot-settings`：外观页依次显示「卡片 › 有效性标记」与新增「布局 › 布局方式 / 水平对齐 / 垂直对齐」，默认纵向卡片 + 自动（左右）+ 顶对齐。
  - `--screenshot-cards`：纵向默认布局与改动前逐像素观感一致（等价性的人工对照）。
  - `--screenshot-dialog`：对话框外观不受影响。
  - 横向运行期：临时把 `Overlay` 设为 `Horizontal` / `Left` / `Middle`、`X=220`、`Y=200`，启动真实叠层；DPI-aware 枚举两张卡窗口矩形为 `(330,978)-(930,1211)` 与 `(918,908)-(1650,1282)`（物理像素，150%），并抓取 3840×2160 物理屏幕 `bin/Release/shots-j2-w3/horizontal-physical.png`。两卡左右并排、整行垂直居中，验证“垂直对齐 = 居中”生效。验证后 `settings.json` 已还原为原 `X/Y` 并删除测试用布局字段。
- `dotnet format --verify-no-changes --include <本任务改动文件>`：通过。收口时把 8 个由脚本新建、工作树仍为 LF 的文件（`src/Core/AppearanceBaseline.cs`、`AppearanceCatalog.cs`、`AppearanceStartup.cs`、`SettingsAppearanceCatalog.cs`、`SettingsPagePacks.cs`、`src/Ui/AddCardDialog.cs`、`AddCardDialogPanel.cs`、`src/Ui/SettingsTheme.cs`）按 `.gitattributes` 规范为 CRLF；索引内容不变，现整仓 format 通过。

### 16.5 task-19 增量（C23 每卡尺寸 + C5 方向）

落地文件：`src/Contracts/Core/Settings.cs`（`OverlaySettings.UseGlobalGeometry`、`CardSettings.WidthOverride/HeightOverride`、`NormalizeCardGeometry`、`EffectiveCardSize`）、`src/Ui/OverlayWindow.xaml.cs`（resize 手势 + `ApplyCardSize` + 投影留白读取）、`src/Ui/OverlaySurface.cs`（`ApplyCardWidth`）、`src/Ui/SettingsApplier.cs`（`CommitCardResize`）、`src/Ui/CardLayoutCoordinator.cs`（`CommitSlot` 注入每卡尺寸）、`src/Ui/Settings/Sections/AppearanceLayoutSection.cs`（「全局尺寸 / 全部使用全局设定」）、`src/Ui/Settings/Sections/AppearanceBackgroundSection.cs`（C5「方向」行）。

运行期自证（100% 缩放，投影留白 14 DIP/边；`UseGlobalGeometry=false` + 数据卡 `500×200`）：

| 开关 | 卡片窗口 rect（物理像素） | 结论 |
| --- | --- | --- |
| 关闭（应用覆盖） | `(1841,111) 528×228` | 500+28 × 200+28，覆盖值生效 |
| 开启（忽略覆盖） | `(1841,111) 400×155` | 回到内容自适应，开关反向也可验证 |

- `dotnet build -c Release`：0 警告 0 错误；`--selftest --isolated`：退出码 0。
- `tests/TestRunner`：收口时 passed=310 / failed=0 / skipped=0；先前两个 `DialogThemeTests` 失败已由 j2-dialog 的 C10 修正，新增尺寸断言全绿。
- 设置页截图：`j2-c23-settings-tab1.png`（布局分区：布局方式/水平对齐/垂直对齐/全局尺寸）、`j2-c5-edgebar-tab1-bottom.png`（终末地包开启边缘条后出现「方向 = 跟随布局」）。
- 遗留偏差：`bin/Release/settings.json` 在多轮脚本中被临时改过，验证后已还原为 `AppearanceId=modern`、`EdgeBar=false`、`UseGlobalGeometry=true`，且删除两张卡的覆盖键（原文件本就无这些键）。
- 修过的隐性 bug：`SettingsApplier.CopyOverlay` 逐字段拷贝 `OverlaySettings` 时漏了新字段，导致卡片窗口读不到 `UseGlobalGeometry` 而静默回落 `true`（新增 Overlay 字段必须同步此处，已补注释提醒）。

## 附录 A：常量与字段速查

| 名字 | 位置 | 值域 / 默认 |
| --- | --- | --- |
| `LayoutMode` | `OverlaySettings` | Vertical / Horizontal / Free；默认 Vertical |
| `HorizontalAnchor` | `OverlaySettings` | Left / Center / Right / Auto；默认 Auto |
| `VerticalAnchor` | `OverlaySettings` | Top / Middle / Bottom / Auto；默认 Top |
| `Style.CardAlign` | `StyleSettings` | 冻结（仅迁移输入） |
| `_rightEdge` / `_bottomEdge` | `CardLayoutCoordinator` | 运行时 DIP |
| `SpacingScale` | `StackPlan` / `RowPlan` | 0..1 派生 |

## 附录 B：现状代码索引（实现时对照）

| 主题 | 位置 |
| --- | --- |
| 锚点/显示器/穿透字段 | `src/Contracts/Core/Settings.cs:663-689` |
| 卡片对齐归一 + 旧注释 | `src/Contracts/Core/Settings.cs:256-268`（注意 W2-17：`NormalizeCornerStyle` 上挂着两个 `<summary>`，`NormalizeCardAlign` 的文档被吃掉，实现时顺手修正） |
| 现有垂直堆叠 | `src/Ui/CardLayoutCoordinator.cs:356`（`PlanStack`）、`:403`（`ClampStackStartY`）、`:414`（`ClampCardY`） |
| 现有自动左右判据 | `src/Ui/CardLayoutCoordinator.cs:541`（`ResolveAlign`） |
| DPI 换算 | `src/Ui/CardLayoutCoordinator.cs`（`DipToPhysical` / `PhysicalToDip`）、`src/Ui/OverlayWindow.xaml.cs:349-392` |
| 拖动反算锚点 | `src/Ui/OverlayController.cs:1124-1145`（`SnapEditingStack`） |
| 迁移范式 | `src/Core/SettingsLoader.cs:178-207`（`ApplyDisplayModeMigration`） |
| 设置页对齐行 | 原 `src/Ui/Settings/Sections/AppearanceCardsSection.cs:42-51`（C3 已删除，改由 `AppearanceLayoutSection` 承担） |
| 设置搜索 | `src/Ui/Settings/SettingsSearch.cs`、`src/Ui/SettingsWindow.Results.cs:106-118` |
| 分区注册 | `src/Ui/Settings/SettingsSectionCatalog.cs` |
| 命名布局存储 | `src/Core/CardLayoutStore.cs` |

## 附录 C：文档同步（交办 Lead）

- `docs/README.md` 新增本文件条目（AGENTS §8：新增文档必须同步索引）。本任务只写本文件，`docs/README.md` 属公共文件，未改动。
- 本设计与 `docs/architecture/cards-architecture-卡片架构.md` §4（布局：一条垂直堆叠）/ §4.1（卡片对齐）冲突：C3 实现后需把该节更新为「布局模型」，并注明 §4.1 的 `CardAlign` 已迁移。该文件不在本任务写域。
- `docs/guides/ui-control-catalog-UiKit控件速查表.md`：若新分区引入新的公开控件类型需登记；本设计只复用 `CardSettingsForm` / `HostCombo`，预计无新增公开类型。
