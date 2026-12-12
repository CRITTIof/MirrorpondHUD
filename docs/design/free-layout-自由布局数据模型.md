# 自由布局数据模型（C6.1）

> 状态：**定稿（W1b / task-23）**，待 Lead 评审后作为 W2 实现依据。
> 范围：只定**数据模型、坐标口径、归属算法、迁移与性能预算**。不含网格绘制实现、吸附动效实现、拖拽实现、设置 UI（这四项归 W2，见 §10 接口清单）。
> 关联：需求 `docs/Prompt.md:190-197`（C6）与 `docs/Prompt.md:274-280`（C6.1 已定结论）；上位契约 `docs/design/layout-model-布局模型.md`（下称"layout-model"）§2/§4/§11.4；实施计划 `docs/planning/plans/2026-12-12-j3-motion-free-layout-plan-J3动效与自由布局实施计划.md` §6.2–6.4。

---

## 0. 结论摘要（先看这一节）

| # | 定稿结论 |
| --- | --- |
| D1 | **位置单位 = 虚拟桌面物理像素**，存的是**卡片本体（Surface 边框矩形）左上角**，允许负坐标；不是窗口左上角。 |
| D2 | **尺寸单位 = DIP**，唯一 owner 仍是 `CardSettings.WidthOverride/HeightOverride`（C23 既有字段），`CardPlacement` **不新增第二份尺寸字段**（消解 layout-model 风险 R8）。 |
| D3 | **单向数据流**：`CardPlacement` 是唯一真值，窗口物理位置永远是"由 placement 导出"的；任何路径都不允许把窗口位置反算回 placement（除"首次播种"这一次性动作）。 |
| D4 | **屏归属 = 卡片本体中心点**所在屏（含则取该屏，否则取中心距离最近屏）；`MonitorDevice` 是派生缓存，权威是中心点。尺寸按该屏 `ScaleX/ScaleY` 换算。 |
| D5 | **首次进入自由布局保留当前视觉位置**：`Placement is null` 时用当前窗口物理矩形反算本体左上播种，**不吸附网格、不夹取**，视觉零位移。冷启动例外：窗口尚未被布局摆好、都在同一锚点，此时按卡片显示顺序叠放播种（P1，见 §12.4）。 |
| D6 | **切走再切回按 placement 重放**（不按当前视觉位置重新播种）；切走时 placement 原样保留、不清空。 |
| D7 | **SchemaVersion 保持 8，不升版、不写迁移键**：全部新字段"缺失即默认"，`Placement=null` 即"未播种"。沿用 `ApplyDisplayModeMigration` 的免升版先例（layout-model §9.3）。 |
| D8 | **网格吸附本体左上角到最近交点**；格宽 `step = WorkWidthPhysical / (Dense?160:80)`，格高 = 格宽（正方形），纵向格数由高度整除得到。 |
| D9 | **最小间距 = 1 整格**：候选卡本体向外扩 1 格后不得与既有卡本体相交（净间距 ≥1 格）；角贴角同样被覆盖。**只在新落位/新播种时校验，不追溯既有布局**（否则切密度会引发卡片乱飞）。 |
| D10 | **密度切换不迁移卡片**：placement 存物理 px，密度只改变网格与吸附步长；禁止任何"批量 SnapToGrid"补偿。 |
| D11 | **边缘条在自由布局新增两个自动值** `AutoHorizontal`（自动（左右））/`AutoVertical`（自动（上下）），逐卡按"更近哪条屏边"解析；非 Free 布局下这两个值降级为 `Auto` 语义参与解析，但**不写回、不丢用户选择**。 |
| D12 | 自由布局的拖动必须走**既有"位置编辑"事务**（`OverlayController.BeginLayoutEdit`）：取消时整体回滚所有 placement，确认时统一落盘。 |

---

## 1. 坐标口径

### 1.1 位置：虚拟桌面物理像素

- 单位：**物理像素（physical pixel）**，整数。存 `int`，不做小数补偿。
- 参考系：**虚拟桌面坐标系**（多屏拼接后的整体坐标空间），原点为主屏左上角，**允许负坐标**（主屏左侧/上侧的副屏区域）。
- 锚点：**卡片本体（`OverlaySurface` 的边框矩形）左上角**。

> 为什么是本体而不是窗口：`OverlaySurface` 的 `Margin` 随外观包在 10/14 DIP 之间变化（`src/Ui/OverlaySurface.cs:926`），投影留白不是卡片的一部分。若持久化窗口坐标，换外观包会让卡片本体整体位移 4–5px；若持久化本体坐标，窗口位置由 `placement - round(margin*scale)` 每次重算，天然免疫。
> 事实澄清（必须纠正 layout-model §2 的表述）：`Overlay.X/Y` 是**窗口**左上角（`OverlayWindow.ApplyPosition` 直接把 `Overlay.X*ScaleX + WorkLeft` 交给 `SetWindowPos`），不是本体左上角。`CardPlacement.X/Y` 与 `Overlay.X/Y` **不是同一种东西**，二者只在旧配置迁移的一次性换算里相遇。

### 1.2 尺寸：DIP

- 单位：**DIP**（96 DPI 逻辑像素），浮点，沿用 `StyleSettings.FontSize` 体系与 C23 的 `WidthOverride/HeightOverride`。
- 语义：卡片**本体**宽高（不含投影留白）。
- 换算到物理像素时，**必须**用"卡片本体中心点所在屏"的 `ScaleX/ScaleY`（见 §1.4），不得用主屏或窗口当前屏。

### 1.3 px ↔ DIP 换算（唯一取整点）

复用 `CardLayoutCoordinator` 既有实现（`src/Ui/CardLayoutCoordinator.cs:827-833`），自由布局不另写一套：

```csharp
// 物理 → DIP：origin 是该屏工作区左上角（WorkLeft / WorkTop）
internal static double PhysicalToDip(int physical, double scale, int origin)
    => (physical - origin) / (scale > 0.1 ? scale : 1.0);

// DIP → 物理：唯一取整点，只在真正写窗口/尺寸时调用一次
internal static int DipToPhysical(double dip, double scale, int origin)
    => origin + (int)Math.Round(dip * (scale > 0.1 ? scale : 1.0));
```

自由布局额外需要两个不含 origin 的版本（因为 placement 是虚拟桌面坐标，不相对工作区）：

```csharp
// 尺寸/偏移换算：DIP × scale → 物理，只在这里取整
internal static int DipToPhysicalRaw(double dip, double scale)
    => (int)Math.Round(dip * (scale > 0.1 ? scale : 1.0));

internal static double PhysicalToDipRaw(int physical, double scale)
    => physical / (scale > 0.1 ? scale : 1.0);
```

**取整纪律**（与 layout-model §6.2 一致，违反即抖动）：

1. 中间过程全程 `double`，**只在写 `SetWindowPos` / `Surface.Width` 时取整一次**；
2. 不允许"取整 → 反算 → 再取整"的往返链；需要往返时先比较 DIP 是否变化，未变化直接采用原始物理落点（既有 `ClampDragTarget` 就是这么消抖的，`src/Ui/SettingsApplier.cs:411-467`）；
3. `placement.X/Y` 本身是整型，`DipToPhysicalRaw` 的取整结果直接写入，不回写 DIP。

**禁止使用**（PerMonitorV2 下全是坑）：

- `GetSystemMetrics(SM_XVIRTUALSCREEN/SM_CXVIRTUALSCREEN/SM_CYSCREEN…)`、`SystemInformation.WorkingArea/VirtualScreen`、`SystemParameters.VirtualScreen*`、`SystemParameters.PrimaryScreen*` —— 均为 DPI 不感知或单屏值；
- `Window.Left/Top`（PerMonitorV2 下 WPF 会按目标屏 DPI 再乘一次）；
- 自算 `96 / dpi` 而不经 `ScreenGeometry`（`GetDpiForMonitor(MdtEffectiveDpi)` 才是权威，且含越界回落）。

**唯一屏幕真值来源**：`src/Ui/ScreenGeometry.cs`（`EnumDisplayMonitors` + `GetDpiForMonitor`，`Ensure()` 按"数量+每屏 bounds/work/主屏"签名缓存，`DpiChanged` 触发 `Invalidate()`）。自由布局**只**通过它取 `ScreenInfo`。

### 1.4 "卡片中心所在屏"的精确公式

本体中心点（物理像素）：

```
bodyWphys = DipToPhysicalRaw(bodyWidthDip,  scale)      // scale 取待判定屏，见下
bodyHphys = DipToPhysicalRaw(bodyHeightDip, scale)
centerX   = placement.X + bodyWphys / 2                 // 整数除法，向下取整，稳定
centerY   = placement.Y + bodyHphys / 2
screen    = ScreenGeometry.ForPoint(centerX, centerY)   // 命中屏 else 最近屏（中心距离平方）
```

**循环依赖陷阱与解法**：`bodyWphys` 依赖 `scale`，`scale` 依赖"中心在哪屏"，中心又依赖 `bodyWphys`。定稿解法：

1. 先按 `placement.MonitorDevice` 缓存的屏取 `scale` 估一次尺寸与中心；
2. 用该中心 `ForPoint` 得到屏 S；
3. 若 S 与第 1 步不同，用 S 的 `scale` 重算一次中心，再 `ForPoint` 确认；
4. **最多迭代 2 次**，仍来回跳变时取第 2 次的屏并 `Log.Warn`（正常布局下 2 次必收敛：卡片宽度 ≪ 屏宽，中心点离屏边界至少半张卡，尺寸按 1.0↔1.5 换算只会移动中心几十像素，不会跨越屏边界）。

判定"是否命中"用 `ScreenInfo.Contains`（`Left/Top/Width/Height` 物理像素，`>= Left && < Left+Width`）；未命中时 `ForPoint` 回退最近屏，**这就是拔屏后的自动兜底**，与 §5.3 回收算法配合。

### 1.5 与窗口几何的桥

```csharp
// 本体左上 → 窗口左上（写 SetWindowPos 用）
int chromeX = DipToPhysicalRaw(surface.Margin.Left,  screen.ScaleX);
int chromeY = DipToPhysicalRaw(surface.Margin.Top,   screen.ScaleY);
int windowX = placement.X - chromeX;
int windowY = placement.Y - chromeY;

// 窗口左上 → 本体左上（只在"首次播种"和"读当前视觉位置"时用）
int bodyX = windowX + chromeX;
int bodyY = windowY + chromeY;
```

`Margin` 由 `OverlaySurface` 决定（ambient 外观包 14 DIP，其余 10 DIP，无 `Surface` 时按 `Shadow?20:0`），**不要写死 20**（C23 已踩过一次，`src/Ui/OverlayWindow.xaml.cs:1619-1642` 附近注释有记录）。

---

## 2. CardPlacement 字段表

### 2.1 DTO 定义

`src/Contracts/Core/Settings.cs`，与 `CardSettings` 同风格（public 实例字段 + 无参构造，`Json` 只反射字段）：

```csharp
/// <summary>自由布局下每张卡片自己的位置（C6.1）。位置=虚拟桌面物理像素（允许负），尺寸走 CardSettings.WidthOverride/HeightOverride（C23），此处不重复存。</summary>
public sealed class CardPlacement
{
    /// <summary>上次解析出的显示器设备名（\Device\DISPLAYx 形式）。派生缓存：权威是卡片中心点，仅用于跨启动保留物理屏身份与减少枚举。</summary>
    public string MonitorDevice = "";

    /// <summary>卡片本体（不含投影留白）左上角的虚拟桌面物理像素 X，允许负值。</summary>
    public int X;

    /// <summary>卡片本体左上角的虚拟桌面物理像素 Y，允许负值。</summary>
    public int Y;

    /// <summary>边缘条方向覆盖。Auto/空=运行时按布局模式解析；Left/Right/Top/Bottom 为显式覆盖。</summary>
    public string EdgeBarSide = "";

    /// <summary>叠放序：值大者在上；相等时按 Settings.Cards 列表顺序（layout-model §7.1）兜底。</summary>
    public int Z;
}
```

> 必须是 `sealed class` 而非 `struct`：`Json.Bind` 对引用类型 `node is null` 返回 `null`（`src/Contracts/Core/Json.cs:290-292`），`null` 才能表达"未播种"；struct 会退化成全 0 的"已播种 (0,0)"，语义完全不同。已确认 `Json` 能安全往返 `null` 字段（`Write` 对 `null` 写 `"null"`，`src/Contracts/Core/Json.cs:29-31`），**无需改 `Json`**。

### 2.2 字段表

| 字段 | 类型 | 单位 | 默认 | 范围/归一化 | owner（谁写） | 备注 |
| --- | --- | --- | --- | --- | --- | --- |
| `MonitorDevice` | `string` | — | `""` | trim；不认识则运行时重解析 | `FreeLayoutHost` 每次布局写回（仅变化时） | **派生缓存**，不作为归属权威；不参与排序 |
| `X` | `int` | 物理 px | `0`（无意义，见 `null`） | 不 clamp 上下限（可负）；回收时 clamp | 播种 / 拖动落位 / 回收 | 本体左上角 |
| `Y` | `int` | 物理 px | `0` | 同上 | 同上 | 本体左上角 |
| `EdgeBarSide` | `string` | — | `""` | `NormalizeEdgeBarSide`：`""`→`Auto`；`left/right/top/bottom`→常量 | 用户（W2 UI）/ 归一化 | 逐卡覆盖；空串与 `Auto` 等价 |
| `Z` | `int` | — | `0` | 不 clamp；允许重复 | 播种（= 列表索引）/ 用户后续 | 相等时按列表顺序 |
| （尺寸） | — | — | — | — | **不在本类**：`CardSettings.WidthOverride/HeightOverride` | 见 §3.2 D2 |

### 2.3 挂载点

```csharp
// CardSettings 末尾追加（DTO 红线：public 实例字段，不改成属性）
public CardPlacement Placement = null;   // null = 未播种：首次进入自由布局时按当前视觉位置生成
```

- 挂 `CardSettings` 而不是 `OverlaySettings`：位置是逐卡的（需求 C6 明确允许跨屏、逐卡自由），且卡片增删天然跟随（`CardModel.Normalize` 按 `Id` 去重、补全，已是卡片列表的唯一 owner，`src/Cards/CardModel.cs:15-25`）。
- **不影响命名布局**：`CardLayoutStore` 只存 `{Id,Kind,Resident,Hotkey,Spacing}`（layout-model §11.5），`Placement` 属设备相关状态，**不并入命名布局**。

### 2.4 网格设置放哪：`OverlaySettings`，不进 `CardPlacement`

| 新字段 | 类型 | 取值 | 默认 | owner |
| --- | --- | --- | --- | --- |
| `OverlaySettings.GridDensity` | `string` | `"normal"`（横向 80 格）/ `"dense"`（横向 160 格） | `"normal"` | 用户（外观-布局分区） |
| `OverlaySettings.GridDisplay` | `string` | `"off"` / `"full"` / `"follow"`（跟随卡片） | `"follow"` | 用户 |

- 两者是**全局编辑体验**参数（需求 C6 c/d 都是整体行为），逐卡存没有语义；
- 放 `OverlaySettings` 而非 `StyleSettings`：外观包快照/reset 会重置 `Style` 字段（layout-model §3.1 已踩过，`HorizontalAnchor` 同理）；
- 三者（含 `EdgeBarSide` 的两个新自动值）都**不升 SchemaVersion**（§6）。

---

## 3. 与既有契约的边界

### 3.1 与 C3（纵向/横向布局）

| 项 | 纵向/横向 | 自由 | 切换时保留什么 |
| --- | --- | --- | --- |
| 排列权 | 布局引擎（`CardLayoutCoordinator.LayoutCore`） | 每卡 `Placement` | — |
| `HorizontalAnchor`/`VerticalAnchor` | 生效 | **忽略**（不清零，保留给切回） | 原值保留，不写回、不清零（layout-model §4.2-4） |
| `Overlay.X/Y` | 整叠锚点（真实值） | **不再写**（冻结为最后一次纵/横值） | 保留原值，切回即用 |
| `Overlay.Monitor/MonitorDevice`（E1） | 约束整叠所在屏 | **不再约束** | 原值保留 |
| 跨屏 | 不允许 | 允许 | — |
| `Placement` | 不读、不写（**不修改**） | 唯一真值 | 原样保留 |

**挂载点**（`src/Ui/CardLayoutCoordinator.cs:164-172`）：

```csharp
string layoutMode = ...;
if (string.Equals(layoutMode, Settings.LayoutModeFree, StringComparison.Ordinal))
{
    _freeHost.ApplyAll(settings, animate);   // C6.1：把裸 return 换成一句接管
    return;
}
```

**切走（Free → 纵/横）**：`LayoutCore` 立即按锚点重排；`Placement` 原样留在 `CardSettings` 里；不改 `Overlay.X/Y/Monitor`；日志一行 `Log.Info("布局切换：自由→纵向，保留 N 张卡片的自由位置")`。

**切回（纵/横 → Free）**：

- `Placement != null` → **按 placement 重放**（含跨屏），用 `AnimateTo` 做 180ms 过渡，避免"瞬移"观感；日志 `Log.Info("布局切换：纵向→自由，按记录位置恢复 N 张卡片")`；
- `Placement == null`（首次）→ 按 §5.1 从当前视觉位置播种。

> 争议点与决策：切回时"重放旧位置"会与"刚刚在纵/横布局下看到的位置"不同（可能跳变）。选择重放而非重新播种，是因为需求 C6 c 的强约束是**位置必须保持**（密度切换都不许迁移），重新播种会把用户精心摆好的自由布局在"切走看一眼再切回"时全部丢掉。跳变由动画缓解，且只在"纵/横布局把卡片排到别处"时才发生。

### 3.2 与 C23（逐卡尺寸）

- **唯一尺寸入口不变**：`Settings.EffectiveCardSize(card, style, useGlobalGeometry, measuredWidth, measuredHeight, out width, out height)`（`src/Contracts/Core/Settings.cs:494-504`）。
- 自由布局**不引入第二份尺寸字段**。`CardPlacement` 里没有 `Width/Height`，就是要让 layout-model 风险 R8（"自由模式与 C23 尺寸双源"）在数据模型层被物理消灭：一个概念只有一个 owner。
- `useGlobalGeometry` 的取值不变（`OverlaySettings.UseGlobalGeometry`）：开=所有卡同宽（外观页全局值），关=逐卡可拖边改（`ResizeEnabled = !UseGlobalGeometry`，`src/Ui/SettingsApplier.cs:197`）。
- 自由布局唯一新增的约束是**尺寸上限受所在屏工作区约束**：

```csharp
// 自由布局下的尺寸夹取（W2 在 ApplyCardSize/Resize 提交时调用）
double maxW = screen.WorkWidth  / screen.ScaleX - 2 * surface.Margin.Left;   // 本体不得宽于工作区
double maxH = screen.WorkHeight / screen.ScaleY - 2 * surface.Margin.Top;
width  = Math.Clamp(width,  120, Math.Min(4000, Math.Max(120, maxW)));
height = Math.Clamp(height,  40, Math.Min(4000, Math.Max(40,  maxH)));
```

**逐卡尺寸与 placement 的联动**：`CardSettings.WidthOverride` 变化会改变 `bodyWphys` → 中心点移动 → **可能切换归属屏**。规则：尺寸变化后重新跑一次 §1.4 归属解析；若归属屏变了，尺寸按新屏 scale 重算，placement 的 X/Y **保持不动**（左上角锚定，用户拖的是右下角）。这就是"拖右边变宽"的正确手感。

**最小/最大尺寸接口**（C6.1 要求项）：

```csharp
internal static class FreeLayoutSize
{
    internal const double MinWidthDip  = 120;
    internal const double MinHeightDip = 40;
    internal const double MaxWidthDip  = 4000;
    internal const double MaxHeightDip = 4000;

    // 自由布局专用：再叠一层"必须能放进所在屏工作区"的上限
    internal static void ClampToWorkArea(ref double width, ref double height,
        double workWidthDip, double workHeightDip, double chromeXDip, double chromeYDip);
}
```

### 3.3 与 E1（屏幕选择）

- `OverlaySettings.Monitor/MonitorDevice` 在自由布局下**不参与定位、不清零、不写回**；E1 的设置项在自由布局下置灰（与 `HorizontalAnchor/VerticalAnchor` 同一处理，`AppearanceLayoutSection.SyncEnabled()` 已是这个模式）。
- 卡片落哪块屏由 §1.4 中心点决定，**与 E1 无关**。
- 例外：**新卡（`Placement == null` 且从未显示过）的默认落点**参考 E1 指向的屏（§5.4），这是自由布局唯一还读 E1 的地方。

### 3.4 与 C5（边缘条）

现状：`Settings.ResolveEdgeBarSide(configured, layoutMode, hAnchor, vAnchor, cardCenterX, workWidth)` 的 `Free` 分支返回 `Left`，注释写着"等 C6.1 给每卡方向"（`src/Contracts/Core/Settings.cs:445-470`）。本节即兑现那句注释。

**新增两个自动值**（`EdgeBarSide` 常量家族，`src/Contracts/Core/Settings.cs`）：

```csharp
public const string EdgeBarSideAutoHorizontal = "auto-h";   // 界面：自动（左右）
public const string EdgeBarSideAutoVertical   = "auto-v";   // 界面：自动（上下）
```

**自由布局下每卡解析**（Contracts 不能引用 host 的 `ScreenInfo`，只收 int 几何）：

```csharp
/// <summary>自由布局的边缘条方向：先看逐卡覆盖，再看"自动（左右/上下）"决定比较哪一对边。</summary>
public static string ResolveFreeEdgeBarSide(string configured, string placementSide,
    int cardCenterX, int cardCenterY, int workLeft, int workTop, int workWidth, int workHeight)
{
    string side = NormalizeEdgeBarSide(placementSide);          // 逐卡覆盖优先
    if (side == EdgeBarSideLeft || side == EdgeBarSideRight ||
        side == EdgeBarSideTop  || side == EdgeBarSideBottom) return side;

    side = NormalizeEdgeBarSide(configured);                    // 全局设置（含两个自动值）
    if (side == EdgeBarSideAutoVertical)
        return (cardCenterY - workTop) <= (workTop + workHeight - cardCenterY)
            ? EdgeBarSideTop : EdgeBarSideBottom;
    // 默认：自动（左右）
    return (cardCenterX - workLeft) <= (workLeft + workWidth - cardCenterX)
        ? EdgeBarSideLeft : EdgeBarSideRight;
}
```

- 并列判定用 `<=`（等距取左/上），保证确定性；
- 比较的是**卡片本体中心**到该屏工作区某一边的像素距离（不像纵/横那样用整叠中心与半宽）；
- 非 Free 布局下 `AutoHorizontal/AutoVertical` 一律降级为 `Auto` 参与既有逻辑，**不写回字段**，切回 Free 时用户选择还在；
- **显示文案**（W2 UI，C11 少写小字）：新增 `Settings.DescribeEdgeBarSide(configured, layoutMode)`，Free 下把 `Auto` 显示为"自动（左右）"，并额外提供"自动（上下）"项；纵/横下不出现这两个项。

### 3.5 与锁定/穿透/编辑态

- `Overlay.Locked = true`（默认）时卡片点击穿透（`src/Ui/OverlayWindow.xaml.cs:778`）；自由布局的拖动**必须**在"位置编辑"态（`_layoutEditing`）下进行，否则用户拖不动或误拖。
- 编辑态由既有的 `OverlayController.BeginLayoutEdit` 开启：它给每张卡设 `SetLayoutEditing(true)` 与 `LayoutSnap` 钩子，并有确认/取消事务（`src/Ui/LayoutEditController.cs`）。
- **C6.1 对编辑事务的唯一改动**：取消时除了回滚 `Overlay.X/Y/Monitor/MonitorDevice`，还要**逐卡回滚 `CardSettings.Placement`**（进入编辑时做一次快照）。确认时统一 `SaveSettings()`，失败走 `HudDialog.ShowWarning("布局保存失败", ConfigStore.LastSaveError)`（既有路径）。
- 若在自由布局下仍保留"整叠"语义会与逐卡位置直接冲突 → 自由布局下"拖动整叠"文案与 `SnapEditingStack` 分支必须禁用（W2 在 `BeginLayoutEdit` 里按模式分流；`LayoutSnap` 在 Free 下置 `null` 或换成自由网格钩子，见 §8.6）。

---

## 4. 单向数据流与布局应用顺序

```
[用户拖动 / 播种 / 回收]  ──写──▶  CardPlacement (X,Y,EdgeBarSide,Z)
                                        │ 唯一真值
                                        ▼
                         FreeLayoutHost.ApplyAll(settings, animate)
                         ├─ ResolveCardScreen(placement, bodySize)  → ScreenInfo
                         ├─ EffectiveCardSize(...) + ClampToWorkArea → 本体 DIP
                         ├─ 本体 DIP → 窗口物理 (placement - chrome)  → SetWindowPos
                         ├─ MonitorDevice 回写（仅变化时）
                         ├─ EdgeBarSide 解析 → OverlaySurface.ApplyEdgeBarSide
                         └─ Z 序应用（仅 Z/列表变化时）
```

**禁止**：

1. 从窗口位置反算 placement（除 §5.1 播种那一次）；
2. 每帧写 `SaveSettings`（松手/确认才落盘）；
3. 每帧遍历窗口求位置（拖动起点已快照，`_dragStartPhys` 既有机制）。

---

## 5. 生命周期

### 5.1 首次进入自由布局：保留当前视觉位置（播种）

触发点：`LayoutMode` 从非 Free 变为 Free，或用户手改配置为 `free` 后首次布局。

```csharp
void SeedFreeLayout(Settings settings)
{
    int index = 0;
    foreach (CardSlot slot in _cards)                       // 列表顺序，确定性
    {
        if (!settings.Overlay.IsFreeLayout) break;
        CardSettings card = slot.Config;
        if (card.Placement is not null) { index++; continue; }   // 已有位置：不动（切回=重放）

        ScreenInfo screen;
        int bodyX, bodyY;
        if (slot.Window is not null && slot.Window.TryGetPhysicalPosition(out int winX, out int winY))
        {
            // 关键：视觉零位移。不吸附、不夹取、不改尺寸。
            int cx = winX + (int)Math.Round(slot.Window.ActualWidth  / 2);
            int cy = winY + (int)Math.Round(slot.Window.ActualHeight / 2);
            screen = ScreenGeometry.ForPoint(cx, cy);
            bodyX = winX + DipToPhysicalRaw(slot.Window.SurfaceMarginLeft, screen.ScaleX);
            bodyY = winY + DipToPhysicalRaw(slot.Window.SurfaceMarginTop,  screen.ScaleY);
        }
        else
        {
            // 卡片未创建窗口（Resident=false / 尚未显示）：按当前纵/横模式试排一次，
            // 得到 Overlay.X/Y（DIP，相对该屏工作区），再换算成本体物理坐标。
            screen = ScreenGeometry.Get(settings.Overlay.Monitor, settings.Overlay.MonitorDevice)
                     ?? ScreenGeometry.Primary;
            (double dipX, double dipY) = _layout.PreviewPositionOf(slot, settings);   // W2 新增的小接口
            bodyX = screen.WorkLeft + DipToPhysical(dipX, screen.ScaleX, 0)
                    + DipToPhysicalRaw(slot.Window?.SurfaceMarginLeft ?? 10, screen.ScaleX);
            bodyY = screen.WorkTop + DipToPhysical(dipY, screen.ScaleY, 0)
                    + DipToPhysicalRaw(slot.Window?.SurfaceMarginTop ?? 10, screen.ScaleY);
        }

        card.Placement = new CardPlacement
        {
            X = bodyX, Y = bodyY,
            MonitorDevice = screen.DeviceName,
            EdgeBarSide = Settings.EdgeBarSideAuto,
            Z = index,
        };
        index++;
    }
    Log.Info($"自由布局：已为 {index} 张卡片记录当前位置（视觉零位移）");
}
```

规则：

1. **不吸附网格**（需求 C6.1 明确"首次进入保留当前视觉位置"，吸附会在进入瞬间移动卡片）；
2. **不夹取**（可能被用户拖到屏边/半出屏，播种照抄，回收另算，§5.3）；
3. **不改尺寸、不改 `Overlay.X/Y/Monitor`**；
4. 播种只写内存，**不立即落盘**（下一次任意 `SaveSettings` 自然写入；日志留痕）；
5. 幂等：`Placement != null` 的卡跳过。

### 5.2 卡片增删

- 新增卡片（`CardSettings.Placement == null`）：按 §5.4 选默认落点。**不做全局重排**。
- 删除卡片：只删该 `CardSettings`，其余 placement 不动（不"补齐空位"）。
- 列表重排：`Z` 不变（`Z` 只在播种时取列表索引，之后是独立数据）；列表顺序仅作 `Z` 相等时的兜底。

### 5.3 拔屏 / 分辨率变化 / DPI 变化：回收算法

触发点：`ScreenGeometry` 签名变化（`Ensure()` 重建）、`DpiChanged` 后 `Invalidate()`、`SystemEvents.DisplaySettingsChanged`（W2 挂一处即可）。

```csharp
int ReclaimPlacements(Settings settings)     // 返回被回收的卡片数
{
    int reclaimed = 0;
    foreach (CardSettings card in settings.Cards)
    {
        CardPlacement p = card.Placement;
        if (p is null) continue;

        // 1) 尺寸按"当前解析屏"算出来（与 §1.4 同一函数，含 2 次迭代）
        (ScreenInfo screen, int bodyW, int bodyH) = ResolveCardScreenAndSize(card, settings);
        if (screen is null) { Log.Warn($"自由布局回收：卡片 {card.Id} 找不到任何显示器，跳过本次回收"); continue; }

        // 2) 可见量：本体矩形与该屏工作区的交集
        int left = screen.WorkLeft, top = screen.WorkTop;
        int right = left + screen.WorkWidth, bottom = top + screen.WorkHeight;
        double visible = IntersectArea(p.X, p.Y, bodyW, bodyH, left, top, right, bottom);
        double area    = (double)bodyW * bodyH;
        int visibleW = IntersectSpan(p.X, bodyW, left, right);
        int visibleH = IntersectSpan(p.Y, bodyH, top, bottom);
        bool tooLittle = area > 0 && (visible / area < 0.08 || visibleW < 16 || visibleH < 16);

        if (visible > 0 && !tooLittle) continue;      // 允许"半露在屏边"，这是合法视觉

        // 3) 目标工作区：离本体中心最近的那块屏（拔掉的屏自然被排除）
        ScreenInfo target = ScreenGeometry.NearestWorkArea(p.X + bodyW / 2, p.Y + bodyH / 2);

        // 4) 按目标屏重算尺寸再夹取（跨 DPI 时尺寸会变）
        (int w2, int h2) = BodyPhysical(WidthDip(card, settings), HeightDip(card, settings), target);
        (int newX, int newY) = ClampIntoWorkArea(p.X, p.Y, w2, h2, target, 0);
        if (newX == p.X && newY == p.Y) continue;      // 幂等：没变化就不写

        Log.Info($"自由布局回收：卡片 {card.Id} 原位置 ({p.X},{p.Y})，" +
                 $"原因={(visible <= 0 ? "完全在工作区外" : "可见区域过小")}，" +
                 $"回收到 {target.DeviceName} ({newX},{newY})");
        p.X = newX; p.Y = newY;
        p.MonitorDevice = target.DeviceName;
        reclaimed++;
    }
    return reclaimed;
}
```

阈值（定稿，可后续微调但必须有确定数值）：

| 条件 | 判定 | 说明 |
| --- | --- | --- |
| 本体与工作区交集面积 `<= 0` | 回收 | 完全不可见，必须救回 |
| 交集面积 / 本体面积 `< 8%` **或** 可见宽 `< 16px` **或** 可见高 `< 16px` | 回收 | 只剩一条边，抓不住 |
| 其它（含"半露在屏边"） | 保留 | 用户故意贴边是合法视觉，不打扰 |

- **幂等**：`(newX,newY) == (p.X,p.Y)` 时不写、不计数；
- **落盘**：由调用方在所有卡处理完后统一 `SaveSettings()`（一次 IO，不逐卡写）；
- **失败可见**：`SaveSettings` 失败走 `ConfigStore.LastSaveError` → 设置窗状态行 + `HudDialog.ShowWarning`（既有约定）；
- **DPI 变化不迁移位置**：placement 是物理像素，DPI 变化时位置照旧，只有**物理尺寸**变（DIP 不变）；若放大后超出工作区，走同一夹取分支并记日志。这是本模型最重要的不变式之一。
- **拔出后插回**：不自动"还原到旧屏"（`MonitorDevice` 已改成 target）；若用户希望插回即回去，可用 `MonitorDevice` 缓存做 best-effort——本版**不做**，记入 §11 开放问题 O2。

### 5.4 新卡在自由布局下的默认落点

`Placement == null` 且布局已是 Free，且该卡从未显示（无窗口）：

1. 起始屏 = E1 指向的屏（`Overlay.Monitor/MonitorDevice`）→ 失败回退主屏；
2. 起始位置 = 该屏工作区左上 + `16 DIP` 内边距；
3. 若 `CanPlace` 为假，按 `FindNearestFreeSlot`（§7.4）按"上→右→下→左"环序找第一个合法格点；
4. 找不到（极端：屏被占满）→ 放到该屏工作区左上并 `Log.Warn("自由布局：显示器 X 已无 1 格空位，卡片 Y 与新卡重叠")`，不阻塞。

### 5.5 四个验收算例

**算例 1 · 单屏 1920×1080 @100%，任务栏 40px**（工作区 (0,0,1920,1040)；`ScaleX=ScaleY=1.0`；普通密度 `step=1920/80=24px`；本体 DIP 320×200；Margin=10）

| 步骤 | 输入/动作 | 计算 | 结果 |
| --- | --- | --- | --- |
| 播种 | 卡片窗口在 (48,48) | body=(48+10,48+10) | `Placement=(58,58)`，视觉零位移 |
| 吸附 | 拖到本体 (70,90) 松手 | k=round(70/24)=3→72；i=round(90/24)=4→96 | 吸附到 (72,96)，位移 (2,6) |
| 应用 | — | 窗口左上=(72−10, 96−10)，窗口尺寸=340×220 | SetWindowPos(62,86,SWP_NOSIZE) |

**算例 2 · 混合 DPI 双屏**（主 1920×1080@100% 在 (0,0)；副 3840×2160@150% 在 (1920,0)；副屏工作区 (1920,0,3840,2080)；副屏 `step=3840/80=48px`）

卡片 DIP 320×200，`Placement=(2000,100)`：

- 估尺寸：先按主屏 scale=1.0 → body=(320,200)，中心=(2000+160,100+100)=(2160,200) → `ForPoint` 命中副屏；
- 用副屏 scale=1.5 重算：body=(480,300)，中心=(2000+240,100+150)=(2240,250) → 仍在副屏，收敛；
- 结论：本体物理 480×300；窗口左上 =(2000−15, 100−15)=(1985,85)（副屏 Margin 10 DIP × 1.5 = 15px）；窗口尺寸 510×330（由 `Surface.Width/Height` 驱动，不由 SetWindowPos 指定）。

**算例 3 · 跨屏拖动**（100% 主屏 → 150% 副屏，边界 x=1920）

| placement.X | 中心 X | 归属屏 | 本体物理宽 | 观察 |
| --- | --- | --- | --- | --- |
| 1800 | 1800+160=1960 | 副屏（≥1920） | 480 | **宽从 320→480 跳变**，左上角像素不动 → 视觉上向右"长胖"，符合"按目标屏 DPI 换算尺寸"的定义 |
| 1700 | 1860 | 主屏 | 320 | 尺寸变回 320，左上角仍不动 |
| −200（副屏在左侧时） | — | 负坐标屏 | — | 负坐标合法，可直接存放 |

> 跨屏瞬间"尺寸跳变"是需求 C6.1 给定口径的必然结果（位置用物理像素、尺寸用 DIP）。W2 可选做宽度过渡，但**不做**跨屏宽度插值——插值会让网格吸附与命中测试在过渡期失准，先按硬切实现，记入 §11 O3。

**算例 4 · 拔屏回收**（副屏拔出，主屏工作区 (0,0,1920,1040)）

| 卡片原 placement | 原本体物理 | 判定 | 回收结果 |
| --- | --- | --- | --- |
| (2400,300)，480×300 | 480×300 | 主屏交集 = 0 | 最近工作区=主屏；按主屏 scale 重算宽 320 → maxX=1920−320=1600 → (1600,300)，`MonitorDevice`→主屏 |
| (1900,100)，480×300 | 480×300 | 交集 20×300=6000；6000/144000=4.2%<8% | 回收 → (1600,100) |
| (1850,100)，320×200（主屏） | 320×200 | 交集 70×200=14000；21.9% | **保留**（半露，合法） |
| (2500,500)，显示器仍在但 150%→100% | 480×300→320×200 | 重算后仍完全在工作区内 | 位置不变，仅尺寸变（DPI 变化不迁移位置） |

---

## 6. SchemaVersion 与迁移

### 6.1 决策：**不升版（保持 8）**

依据与理由：

1. 全部新增都是**纯追加字段**：`CardSettings.Placement`、`OverlaySettings.GridDensity/GridDisplay`、`EdgeBarSide` 两个新取值。旧配置读入时字段保持构造默认值，不需要键改写、不需要结构变形。
2. 升版会触发 `SettingsLoader` 的 `version < Current` 分支与"高版本只读"互斥逻辑，收益为零、风险非零；layout-model §9.2/§9.3 已有先例：**只加字段/改键不升版**（`ApplyDisplayModeMigration` 就是这个范式，`src/Core/SettingsLoader.cs:265-292`）。
3. 唯一需要"动作"的语义（`Placement == null` → 播种）是**运行时惰性动作**，不是文件迁移，天然幂等、天然免版。

### 6.2 旧配置读入语义表

| 旧配置状态 | 读入后 | 行为 |
| --- | --- | --- |
| 无 `Overlay.LayoutMode` | `Vertical`（既有 `NormalizeLayoutMode`） | 不变，自由布局不激活 |
| `LayoutMode="free"`（用户手改/将来保存） | `Free` | 首次布局即播种（§5.1） |
| 无 `Overlay.GridDensity` | `"normal"`（80 格） | — |
| 无 `Overlay.GridDisplay` | `"follow"`（跟随卡片） | 直接拖动时局部光晕；设置页编辑态整屏 |
| 无 `Overlay.EdgeBarSide` | `Auto` | 纵/横：既有逻辑；Free：按"自动（左右）"解析 |
| 无 `cards[].Placement` | `null` | 未播种 |
| `Placement` 存在但 `MonitorDevice` 为空/失效 | 保留 X/Y，重解析屏并回写 | 日志 `Log.Info("自由布局：卡片 X 的显示器已变化，重新归属")` |
| `Placement.EdgeBarSide` 为空串 | 视作 `Auto` | 与显式 `Auto` 等价 |
| `SchemaVersion = 8` | 8 | 无需迁移 |
| `SchemaVersion >= 9` | 只读 | 既有逻辑，拒绝保存 |

**关于 `Overlay.X/Y` 的旧值**：切到 Free 时**不**用 `Overlay.X/Y` 播种（它是窗口坐标且是整叠锚点），而是用**每张卡当前窗口的真实物理矩形**——这才满足"保留当前视觉位置"。`Overlay.X/Y` 原样冻结，切回纵/横时继续生效。

### 6.3 迁移伪代码（结论：**无文件迁移**，只有归一化）

```csharp
// SettingsLoader：不新增 MigrateV8ToV9，不新增键改写分支。
// 唯一改动是 Normalize 里补默认值（纯内存，幂等）：
static void NormalizeFreeLayout(OverlaySettings overlay)
{
    overlay.GridDensity = NormalizeGridDensity(overlay.GridDensity);   // "dense"→dense，其余→normal
    overlay.GridDisplay = NormalizeGridDisplay(overlay.GridDisplay);   // "full"/"follow"/"off"，其余→follow
}

// CardModel.Normalize 里逐卡补默认（不创建 Placement！创建=播种，属运行时动作）：
static void NormalizePlacement(CardSettings card)
{
    if (card.Placement is null) return;                    // 未播种保持 null
    card.Placement.EdgeBarSide = Settings.NormalizeEdgeBarSideFull(card.Placement.EdgeBarSide);
    card.Placement.MonitorDevice = (card.Placement.MonitorDevice ?? "").Trim();
}
```

**若 Lead 坚持升到 9**：改动面为 `Settings.CurrentSchemaVersion = 9` + `MigrateV8ToV9`（只需 `SetSchemaVersion`）+ 同步 layout-model §9.2 与相关断言；收益为零，仍建议不升。

---

## 7. 关键函数伪代码

以下签名即 W2 的接口契约（放 `src/Ui/FreeLayout/FreeLayoutModel.cs`，`internal static`，纯函数、可单测；依赖 `ScreenInfo` 的封装另放 `FreeLayoutHost`）。

### 7.1 换算

```csharp
// 本体 DIP → 本体物理（不含 chrome）
internal static (int W, int H) BodyPhysical(double widthDip, double heightDip, ScreenInfo screen)
    => (DipToPhysicalRaw(widthDip, screen.ScaleX), DipToPhysicalRaw(heightDip, screen.ScaleY));

// placement（本体物理左上）→ 窗口物理左上
internal static (int X, int Y) BodyToWindow(CardPlacement p, ScreenInfo screen, double marginXDip, double marginYDip)
    => (p.X - DipToPhysicalRaw(marginXDip, screen.ScaleX),
        p.Y - DipToPhysicalRaw(marginYDip, screen.ScaleY));

// 窗口物理左上 → placement（只用于播种/读当前视觉位置）
internal static (int X, int Y) WindowToBody(int windowX, int windowY, ScreenInfo screen, double marginXDip, double marginYDip)
    => (windowX + DipToPhysicalRaw(marginXDip, screen.ScaleX),
        windowY + DipToPhysicalRaw(marginYDip, screen.ScaleY));
```

### 7.2 `ResolveCardScreen`

```csharp
internal sealed class ResolvedCard
{
    internal ScreenInfo Screen;
    internal int BodyWidthPhysical;
    internal int BodyHeightPhysical;
}

/// <summary>按"本体中心所在屏"解析归属；MonitorDevice 只作第一次迭代的加速。最多 2 次迭代。</summary>
internal static ResolvedCard ResolveCardScreen(CardPlacement p, double widthDip, double heightDip)
{
    ScreenInfo screen = ScreenGeometry.ByDevice(p.MonitorDevice) ?? ScreenGeometry.Primary;

    for (int i = 0; i < 2; i++)
    {
        (int w, int h) = BodyPhysical(widthDip, heightDip, screen);
        int cx = p.X + w / 2, cy = p.Y + h / 2;
        ScreenInfo next = ScreenGeometry.ForPoint(cx, cy) ?? screen;
        if (ReferenceEquals(next, screen))
            return new ResolvedCard { Screen = screen, BodyWidthPhysical = w, BodyHeightPhysical = h };
        screen = next;
    }
    (int fw, int fh) = BodyPhysical(widthDip, heightDip, screen);
    Log.Warn($"自由布局：卡片归属在屏间来回跳变，按 {screen.DeviceName} 处理（位置 ({p.X},{p.Y})）");
    return new ResolvedCard { Screen = screen, BodyWidthPhysical = fw, BodyHeightPhysical = fh };
}
```

### 7.3 `SnapToGrid` 与 `GridMetrics`

```csharp
internal readonly struct GridMetrics
{
    internal double OriginX, OriginY;   // = 该屏工作区左上（物理 px）
    internal double Step;               // 格宽 = 格高（物理 px）
    internal int Columns, Rows;         // 横向格数（输入）、纵向格数（导出）
    internal int BodyWidth, BodyHeight; // 当前卡本体物理尺寸

    internal static GridMetrics For(ScreenInfo s, string density, int bodyW, int bodyH)
    {
        int columns = string.Equals(density, "dense", StringComparison.OrdinalIgnoreCase) ? 160 : 80;
        double step = (double)s.WorkWidth / columns;        // 不取整：1920/80=24、3840/160=24
        int rows = Math.Max(1, (int)Math.Floor(s.WorkHeight / step));
        return new GridMetrics { OriginX = s.WorkLeft, OriginY = s.WorkTop, Step = step,
                                 Columns = columns, Rows = rows, BodyWidth = bodyW, BodyHeight = bodyH };
    }
}

/// <summary>本体左上角吸附到最近网格交点；返回格索引，像素用 GridToPhysical 还原。</summary>
internal static (int K, int I) SnapToGrid(int bodyX, int bodyY, in GridMetrics g)
{
    int k = (int)Math.Round((bodyX - g.OriginX) / g.Step);
    int i = (int)Math.Round((bodyY - g.OriginY) / g.Step);
    int maxK = Math.Max(0, g.Columns - CeilDiv(g.BodyWidth,  g.Step));
    int maxI = Math.Max(0, g.Rows    - CeilDiv(g.BodyHeight, g.Step));
    return (Math.Clamp(k, 0, maxK), Math.Clamp(i, 0, maxI));
}

internal static int GridToPhysical(int index, double origin, double step) => (int)Math.Round(origin + index * step);
```

### 7.4 `CanPlace`（1 格间距 + 角不贴）

**统一判据**：两卡本体各向外扩 1 格后**不得相交**。这一条同时覆盖"边贴边太近"与"角贴角"。

```csharp
/// <summary>候选位置是否与其它卡保持至少 1 整格间距。step 取当屏当前密度的格宽（物理 px）。</summary>
internal static bool CanPlace(int x, int y, int w, int h, IReadOnlyList<CardRect> others, string selfId, int step)
{
    int expandedL = x - step, expandedT = y - step;
    int expandedR = x + w + step, expandedB = y + h + step;
    foreach (CardRect o in others)
    {
        if (string.Equals(o.CardId, selfId, StringComparison.Ordinal)) continue;   // 跳过自己
        bool overlap = expandedL < o.X + o.W && o.X < expandedR
                    && expandedT < o.Y + o.H && o.Y < expandedB;
        if (overlap) return false;
    }
    return true;
}
```

ASCII 校验（`step=24`，两卡 40×40）：

```
合法（间距 24）              非法（间距 23，边太近）        非法（角贴角）
┌──┐        ┌──┐             ┌──┐       ┌──┐                ┌──┐
│A │        │B │             │A │       │B │                │A │
└──┘        └──┘             └──┘       └──┘                 └──┘┌──┐
   ← 24 →                      ← 23→                          └──┘│B │
                                                                    └──┘
```

> 为什么用"外扩 1 格"而不是"两轴间隙各自 `>= step`"：两者对边贴边等价，但对**斜对角**不同——外扩判据自然把"角贴角"杀掉（需求 C6 e 的第二个分句），且只有一个不等式，好测好解释。

**落位流程**（松手时，在 `OnCardMoved` 的 Free 分支里）：

```csharp
CardPlacement CommitFreePlacement(CardSlot slot, int rawBodyX, int rawBodyY, Settings settings, ScreenInfo screen)
{
    GridMetrics g = GridMetrics.For(screen, settings.Overlay.GridDensity, bodyW, bodyH);
    (int k, int i) = SnapToGrid(rawBodyX, rawBodyY, g);
    int x = GridToPhysical(k, g.OriginX, g.Step), y = GridToPhysical(i, g.OriginY, g.Step);

    if (CanPlace(x, y, bodyW, bodyH, others, slot.Config.Id, (int)Math.Round(g.Step)))
        return new CardPlacement { X = x, Y = y, MonitorDevice = screen.DeviceName };   // 常规：吸附

    (bool ok, int nx, int ny) = FindNearestFreeSlot(x, y, bodyW, bodyH, others, slot.Config.Id, g);  // 被占：推出
    if (ok) { Log.Debug($"自由布局：目标 ({x},{y}) 与其它卡间距不足，推出到 ({nx},{ny})"); return new CardPlacement { X = nx, Y = ny }; }

    Log.Info($"自由布局：{screen.DeviceName} 已无合法空位，{slot.Config.Id} 回到拖动起点");
    return startPlacement;                                                       // 兜底：原位不动
}
```

`FindNearestFreeSlot`：以候选格 `(k,i)` 为中心，按切比雪夫半径 `r=1,2,…` 枚举环上格点，环内按"上→右→下→左→四角"固定方向序，返回第一个 `CanPlace` 为真的格点；`r` 上限 = `max(Columns,Rows)`，全失败返回 `ok=false`。**确定性**：同样输入必得同样输出，可单测。

### 7.5 `ClampIntoWorkArea`

```csharp
/// <summary>把本体矩形夹进工作区；padding 为额外内边距（物理 px），一般 0。</summary>
internal static (int X, int Y) ClampIntoWorkArea(int x, int y, int w, int h, ScreenInfo screen, int padding)
{
    int minX = screen.WorkLeft + padding, minY = screen.WorkTop + padding;
    int maxX = Math.Max(minX, screen.WorkLeft + screen.WorkWidth  - w - padding);
    int maxY = Math.Max(minY, screen.WorkTop  + screen.WorkHeight - h - padding);
    return (Math.Clamp(x, minX, maxX), Math.Clamp(y, minY, maxY));
}
```

回收主流程见 §5.3（含 8%/16px 阈值与幂等要求）。

### 7.6 单测设计（`tests/MirrorpondHUD.Tests/FreeLayoutModelTests.cs`，`[Collection("布局与热键体验")]`）

纯逻辑测试**不依赖真实多屏**：`ScreenInfo` 是 `internal`、构造简单，用假屏数组注入（`LayoutModelTests` 已有先例，测试工程可见 `MirrorpondHUD.Core`/`MirrorpondHUD.Ui`）。

| # | 用例 | 断言 |
| --- | --- | --- |
| T1 | `BodyToWindow`/`WindowToBody` 往返 @1.0 与 @1.5 | 恒等；含负坐标；1.5 屏误差 ≤1px |
| T2 | §5.5 算例 1 全链路 | `Placement=(58,58)`；吸附 → (72,96) |
| T3 | §5.5 算例 2 归属 | 解析副屏、`body=480×300`、窗口左上 (1985,85) |
| T4 | §1.4 迭代收敛 | 跨 1920 边界的 3 组坐标，2 次内收敛且归属与 `ForPoint(中心)` 一致 |
| T5 | `SnapToGrid` 边界 | 负坐标、右/下越界夹取、`step` 为小数时四舍五入 |
| T6 | `CanPlace` | 边距 24 合法 / 23 非法 / 角贴角非法 / 自己跳过 |
| T7 | `FindNearestFreeSlot` | 目标被占时推出 1 格；整屏占满返回 `ok=false`；结果确定性 |
| T8 | 密度切换不迁移 | `Step` 24→12 或 12→24，placement 数值不变、不触发任何写 |
| T9 | 回收阈值 | 交集 0 / 4.2% / 21.9% → 回收、回收、保留；再跑一次不计数（幂等） |
| T10 | 边缘条解析 | 左近→Left、右近→Right；`auto-v` 只比上下；逐卡覆盖优先；等距取左/上 |
| T11 | 归一化 | `GridDensity/GridDisplay/EdgeBarSide` 未知值→默认；`""` 与 `Auto` 等价 |
| T12 | 迁移 | 空 `Placement` 保持 `null`（不创建）；有 `Placement` 时归一化不改 X/Y |
| T13 | `DragPerfSampler.Summarize` | p95 索引 = `ceil(0.95*n)-1`，单元素/空集合不抛 |

### 7.7 `SelfTest` 新领域

`--selftest` 增加"自由布局模型"段（纯逻辑 + 环境冒烟）：换算往返、`CanPlace`、`SnapToGrid` 夹取、回收幂等；环境部分断言 `ScreenGeometry` 至少 1 屏且每屏 `ScaleX>0`。失败计入失败数并输出 `FAIL:` 行（AGENTS §7）。

---

## 8. 网格数学

### 8.1 格宽/格数/原点

- **横向格数是输入**（80/160），**纵向格数是导出**（`floor(WorkHeight/step)`），格子天然正方形，同一屏两密度的格宽严格 2 倍（24↔12 @1920）。
- 原点 = 该屏**工作区**左上（不是显示器左上）：任务栏不占格，网格线贴着可用区域边。
- 数值参考：1920 @80 → 24px，@160 → 12px；3840 @80 → 48px，@160 → 24px；1040 高 @24px → 43 行。
- **step 允许小数**（2560/80=32、1366/80=17.075）：绘制与吸附都用 `double`，只在写窗口时取整；不要为凑整数格宽而 `floor`，否则右侧会留一条宽窄不一的残格。

### 8.2 三种显示范围

| `GridDisplay` | 绘制范围 | 实现要点 |
| --- | --- | --- |
| `off` | 不绘制，**且不创建网格窗口**（零成本） | — |
| `full` | 每块屏的**整个工作区** | 一屏一个网格窗口，`SetWindowPos` 到该屏 `WorkLeft/WorkTop/WorkWidth/WorkHeight` |
| `follow` | 直接拖动时只在**卡片本体外扩 3 格**内可见，离卡片越远越淡 | 独立局部光晕窗口，见 §8.4 |

**两套触发路径**：

- **设置页「位置调整 / 布局编辑」**：一律全屏网格（即使 `GridDisplay=follow`）——编辑是"对齐画布"，用户需要看整块工作区；退出编辑即 `Hide()` 并保留缓存（不销毁）。
- **不经设置页、直接拖动卡片**（只发生在自由布局）：按 `GridDisplay` 分流，`off` 不画、`full` 全屏、`follow` 局部光晕。非自由布局的直接拖动仍走整叠刚性跟随，不涉及网格。
- 非拖动 / 非编辑态不常显网格，避免挡住用户且白烧 GPU。

网格窗口属性（照抄既有 `LayoutEditController._guides` 的成熟套路，`src/Ui/LayoutEditController.cs:42-50`）：

- `WindowStyle=None, AllowsTransparency=True, Background=Transparent, ShowActivated=false, ShowInTaskbar=false, Topmost=true, ResizeMode=NoResize, IsHitTestVisible=false`；
- `SourceInitialized` 里加 `WsExTransparent | WsExNoActivate`（点击穿透、不抢焦点），失败 `Log.Warn("网格层穿透设置失败")`；
- `SetWindowPos(handle, 0, WorkLeft, WorkTop, WorkWidth, WorkHeight, SWP_NOZORDER|SWP_NOACTIVATE)`，失败 `Log.Warn("网格层定位失败")`；
- 每屏一个窗口（屏签名变化时重建）。**不用**单窗跨虚拟桌面：负坐标 + 混合 DPI 下单窗的 DIP 坐标系无法与各屏物理像素对齐。
- **不要**给网格窗口加 `WDA_EXCLUDEFROMCAPTURE`：截图验证（`--screenshot-*`）需要看到网格；主叠层窗口的排除设置不影响网格窗。

### 8.3 交点画"点"而非"十字相交"

需求 C6 b：白色细线，**交点处不直接交界，而是一个点**。规则：

```
线宽 1 DIP（按 scale 反算成物理 1px，避免 1.5 屏画成 1.5px 灰线）
每条线在每个交点两侧各留 gap = 3 DIP 的空白段（线与线不接触）
每个交点画一个半径 1 DIP 的实心圆点
颜色 = ThemeResolver.Resolve(style) 的 Muted 派生：
    全屏窗口整体不透明度固定 0.18
    跟随光晕线色本身不透明，由窗口内径向遮罩做"近亮远淡"（不作为全屏窗口常驻）
禁止硬编码 #FFFFFF（AGENTS §4：颜色必须走 StyleSettings + ThemeResolver）
```

绘制实现（性能关键，见 §9）：

- 一次构建 `StreamGeometry`（含所有短线段 + 所有圆点），`Freeze()`，缓存到 `GridGeometryCache`；
- 每帧只做"容器 `Transform` 更新 + `InvalidateVisual`"，**绝不重建几何**；
- 全屏 160 格 @4K：竖线 161 段、横线 ~91 段、交点 ~14.6k 个 → 单次构建约 1–2ms，之后常驻；若真机测得构建超 8ms，降级：只在 `k%5==0 && i%5==0` 的交点画点（记入 §11 O4）。

### 8.4 直接拖动：局部光晕窗口

设置页「位置调整」不走这里（见 §8.2，编辑态一律全屏）；自由布局下**不经过设置页直接拖动卡片**时，
跟随模式用一块只覆盖「卡片本体 + 外扩 3 格」的局部窗口画网格，离卡片越远越淡：

| 参数 | 值 | 说明 |
| --- | --- | --- |
| 跟随范围 `R1` | `3 * step` | 本体外扩 3 格；与工作区求交，跨屏时取被拖卡所在屏 |
| 载体 | `GridHaloWindow` 独立局部窗口 | 不是全屏网格窗口；尺寸随卡片移动，几何只随窗口尺寸增长重建 |
| 边界过渡 | 径向 `OpacityMask` | 中心=卡片本体中心；半径=光晕半宽/半高；stops `255@0 / 225@0.55 / 90@0.82 / 0@1`，实现近亮远淡 |
| 卡片本体 | `CombinedGeometry(Exclude, halo, body)` | 光晕窗口裁剪掉卡片本体，网格线不压在卡片内容上 |
| 格线对齐 | `TranslateTransform(-Mod(halo.X, step), -Mod(halo.Y, step))` | 窗口内几何按"窗口尺寸 + 1 格"构建，平移后线仍落在全局格线上 |
| 显隐 | 淡入 140ms / 淡出 160ms | 拖动开始显示，松手 `ClearDrag` 淡出；编辑态进入前强制隐藏 |

实现约束：

- 静态网格与候选高亮仍是两层；直接拖动时只创建光晕窗口，不创建全屏 `GridLayerWindow`；
- 径向遮罩只作用于局部窗口（约卡片 + 6 格），不覆盖 4K 全屏；这是与"全屏 OpacityMask"的关键差别——后者会强制 WPF 每帧合成整屏；
- 光晕的 `SetLayout` 每帧只更新裁剪/遮罩/平移，几何在 `_entryWidth/_entryHeight` 不足时才重建；
- 线宽按屏缩放反算成物理 1px（`1 / ScaleX` DIP）；
- 失败路径：窗口定位失败 `Log.Warn("网格光晕定位失败")`，穿透设置失败 `Log.Warn("网格光晕穿透设置失败")`。

**实测（3840×2160@150%，数据卡 500×200，GridDisplay=follow）**：稳定态第二次拖动回调 p50=0.96ms、p95=2.15ms、max=2.23ms；首次拖动因创建窗口 / 首次渲染，p95=12.98ms、max=32.22ms（一次性预热，后续拖动不再出现）。设置页位置编辑时截图确认整屏网格与候选高亮同时存在。

### 8.5 密度切换

- 切换只改 `OverlaySettings.GridDensity` → 重建 `GridMetrics`/几何缓存 → **placement 一个字节都不写**（需求 C6 c）；
- 稠密→普通后旧坐标多半不落在新格点：**允许**，下一次吸附才对齐；**禁止**批量 `SnapToGrid` 补偿（会引发全屏卡片乱飞）；
- 同理"最小间距"随 `step` 变大（12→24）后既有卡片可能不再满足 1 格间距：**不追溯校验**（`CanPlace` 只用于新落位/新播种），日志不刷屏；
- 编辑态中切换要立即重绘（`GridLayerWindow.InvalidateGrid()`）。

### 8.6 编辑态钩子怎么接

- 自由布局下 `OverlayWindow.LayoutSnap` **置 `null`**（避免既有"5 条参考线"逻辑插一脚），改为：拖动中自由跟随光标（`UpdateDragFromCursor` 既有），网格层画"候选交点高亮"，**松手**时在 `OnCardMoved` 的 Free 分支里 `SnapToGrid` + `AnimateTo` 180ms 完成磁吸。
- 理由：需求原文是"对齐**松手时**有磁吸动效"。若像参考线那样逐帧吸附，卡片会一路被格子"粘着走"，松手动效永远 0 位移，等于没有。
- 候选高亮：网格层维护一个 4×4 DIP 的方块 visual，随 `Dragging(dx,dy)` 更新 `Transform`（不重建）；候选非法时换成描边色（`danger`）。

---

## 9. 性能预算

### 9.1 门槛

**拖动（单卡自由跟随）+ 全屏网格**：布局回调 p95 ≤ **4ms**（J3 计划 6.4）。计划要求 1080p 与 4K 各测一次并记录 CPU；本机只有单块 3840×2160@150% 屏，实测仅覆盖 4K，1080p 与 CPU 未采集（见 §12.3，不代填）。超标 `Log.Warn`（失败可见）。

### 9.2 每帧做什么 / 不做什么

| 每帧**可以**做 | 每帧**禁止**做 |
| --- | --- |
| 1 次 `SetWindowPos`（被拖卡） | 枚举所有窗口 / 全量 `GetWindowRect`（起点已快照 `_dragStartPhys`） |
| 直接拖动改用局部光晕窗口，遮罩只合成卡片 + 6 格 | 重建 `StreamGeometry`（只在光晕尺寸增长时）；每帧只改窗口位置、`Clip`、遮罩与 `TranslateTransform` |
| 候选交点 visual 平移 | `SaveSettings`（松手才写） |
| `CanPlace` 对 N 张卡（N≈9，纯数学） | 每帧 `ScreenGeometry` 枚举显示器（签名缓存已解决，别绕开） |
| `SnapToGrid`（O(1)） | 重新 `ThemeResolver.Resolve`（缓存 tokens） |

### 9.3 必须缓存的东西

| 缓存 | 失效条件 | 位置 |
| --- | --- | --- |
| `GridMetrics`（step/rows/origin） | 屏签名变化、密度切换、DPI 变化 | `GridLayerWindow` per screen |
| 网格几何（含点） | `GridMetrics` 或主题色变化 | `GridGeometryCache` |
| 网格画笔（`Freeze()`） | `StyleSettings` 变化 | 同上 |
| 屏列表 | 签名变化（`ScreenGeometry` 已有） | `ScreenGeometry` |
| 拖动起点物理矩形 | 每次 `BeginCardDrag` | `SettingsApplier`（已有） |
| 每卡 `ResolvedCard` | placement/尺寸/屏签名变化 | `FreeLayoutHost`（可选，别过早优化） |

### 9.4 采集方式

```csharp
internal sealed class DragPerfSampler
{
    readonly List<double> _frames = new(600);
    internal void Reset() => _frames.Clear();
    internal void Add(double ms) { if (_frames.Count < 600) _frames.Add(ms); }
    internal (double P50, double P95, double Max) Summarize();   // p95 = 排序后 ceil(0.95*n)-1
}
```

- `OnCardDragging` 首尾各一个 `Stopwatch.GetTimestamp()`，差值 `Add` 到**回调**采样器；另用独立采样器记录相邻拖动事件之间的**帧间隔**，只作诊断，不参与门槛。
- 松手时输出一行：`自由布局拖动性能：帧=… 回调 p50=… p95=… max=…；帧间隔 p50=… p95=… max=…（门槛 4ms，屏=…x…@…%）`；只有回调 p95 超标才 `Log.Warn`。
- 仅在编辑态启用，正常运行时零开销；`Summarize` 的索引算法进单测（T13）。实测见 §12。

---

## 10. W2 实现清单（接口级）

> ⚠️ 写域提醒（给 Lead）：标 ★ 的文件**不在 task-24 当前写域**（只有 `src/Ui/FreeLayout`、`Contracts/Core/Settings.cs`、`CardLayoutCoordinator.cs`、`AppearanceLayoutSection.cs`、`tests`、`SelfTest.cs`），需要扩写域或拆子任务，否则 W2 会撞墙。

| 文件 | 动作 |
| --- | --- |
| `src/Contracts/Core/Settings.cs` | 新增 `CardPlacement`；`CardSettings.Placement`；`OverlaySettings.GridDensity/GridDisplay`；`EdgeBarSideAutoHorizontal/Vertical` + 归一化；`ResolveFreeEdgeBarSide`；`DescribeEdgeBarSide`；`NormalizeFreeLayout` |
| ★ `src/Core/SettingsLoader.cs` | **无改动**（不升版）；若 Lead 决定升版才动 |
| ★ `src/Cards/CardModel.cs` | 逐卡 `NormalizePlacement`（不创建 `Placement`） |
| `src/Ui/FreeLayout/FreeLayoutModel.cs`（新） | §7 全部纯函数 + `GridMetrics` + `DragPerfSampler` |
| `src/Ui/FreeLayout/FreeLayoutHost.cs`（新） | `ApplyAll`/`SeedFreeLayout`/`CommitFreePlacement`/`ReclaimPlacements`/`ApplyZOrder` |
| `src/Ui/FreeLayout/GridLayerWindow.cs` + `GridGeometryCache.cs`（新） | §8 绘制与缓存 |
| `src/Ui/CardLayoutCoordinator.cs` | `LayoutCore` 的 Free 裸 return → `_freeHost.ApplyAll`；`PreviewPositionOf` |
| ★ `src/Ui/SettingsApplier.cs` | `OnCardDragging`/`ClampDragTarget`/`OnCardMoved` 的 Free 分支（**不走整叠刚性跟随**） |
| ★ `src/Ui/OverlayController.cs` | `BeginLayoutEdit`：Free 下快照/回滚 `Placement`、网格层生命周期、禁用"整叠"文案 |
| ★ `src/Ui/OverlayWindow.xaml.cs` | Free 下 `LayoutSnap=null`；尺寸上限按屏 |
| `src/Ui/Settings/Sections/AppearanceLayoutSection.cs` | 网格密度/显示（`CardToggle`/`CardCombo` 家族）+ 自由布局下的边缘条文案；C11：不写小字，用 ToolTip |
| `tests/MirrorpondHUD.Tests/FreeLayoutModelTests.cs`（新） | §7.6 T1–T13 |
| `src/SelfTest.cs` | "自由布局模型"段 |
| `docs/design/layout-model-布局模型.md` §11.4 | 用本文替换占位契约（**Lead 收口**，W2 不直接改） |
| `docs/README.md` | 索引新增本文档（**Lead 收口**） |

---

## 11. 开放问题与决策记录

### 11.1 决策记录（含被否方案）

| # | 决策 | 备选与被否理由 |
| --- | --- | --- |
| D1 | placement 存**本体**左上物理 px | 存窗口左上：外观包改 Margin 会让本体漂移 4–5px；存 DIP：混合 DPI 跨屏必须换算，物理 px 才是"跨屏不变"的量 |
| D2 | 尺寸仍归 C23 字段，不双源 | 在 `CardPlacement` 里再存 `Width/Height`：两处写入路径不同，layout-model R8 风险实体化 |
| D3 | 单向数据流 | 双向同步（窗口↔placement）：取整误差累积漂移，拖动中无法判定真值 |
| D5 | 播种不吸附、不夹取 | 吸附：进入瞬间位移违背"保留视觉位置"；夹取：把用户故意贴边的卡推走 |
| D6 | 切回重放 placement | 重新播种：切走看一眼就丢布局，违背"位置保持"主诉求 |
| D7 | 不升 SchemaVersion | 升版触发只读/迁移分支，纯追加字段无收益 |
| D8 | 吸附本体左上到交点 | 吸附四边/中心：卡片宽度通常非格宽整数倍，坐标不连续 |
| D9 | 外扩 1 格判据统一覆盖两种非法 | 分两套判据（边距+角距）：需额外几何，两套阈值易打架 |
| D10 | 密度切换零迁移 | 批量对齐：全屏卡片会跳，需求 C6 c 明确禁止 |
| D11 | 新增 `auto-h`/`auto-v` 两个值 | 新增独立字段 `FreeEdgeBarAxis`：多一个字段与归一化路径；写回降级会丢用户选择 |
| D12 | 松手才吸附（非逐帧吸附） | 逐帧吸附：与光标打架，"松手磁吸动效"变成 0 位移 |

### 11.2 开放问题（需 Lead 决 / W2 验证）

| # | 问题 | 建议 |
| --- | --- | --- |
| O1 | 逐卡 `EdgeBarSide` 的 UI 是否在 W2 提供 | W2 只做全局三态（自动左右/自动上下/显式四向），逐卡覆盖先只留字段 |
| O2 | 拔出再插回是否自动回到原屏 | 本版不做（不"猜屏"），日志提示；要做靠 `MonitorDevice` 反查 |
| O3 | 跨屏瞬间宽度硬切是否要过渡 | 先硬切（插值会让吸附/命中失准），真机观感差再评估 |
| O4 | 4K 160 格网格构建是否超 8ms | 真机测；超则点降级为每 5 格一个 |
| O5 | 多屏全屏网格 = 每屏一窗，3 屏 3 窗是否可接受 | 可接受（都是穿透不激活窗）；若嫌多，后续合并为单窗 + 多 `SetWindowPos` |
| O6 | `GridDisplay` 默认 `follow` 是否合适 | 是（编辑时信息足够、性能最省、视觉最干净） |
| O7 | `Z` 是否提供"置顶/置底"操作 | 本版只存与排序，不做 UI；将来在设置列表加两个按钮 |
| O8 | 自由布局下是否保留"5 条参考线" | 不保留（网格替代）；切回纵/横恢复 |

### 11.2.1 Lead 裁决（2026-12-12，W2 按此执行）

| # | 裁决 |
| --- | --- |
| O1 | 采纳。W2 只提供全局选项：`自动（左右）`/`自动（上下）`/`左`/`右`/`上`/`下`；`CardPlacement.EdgeBarSide` 字段保留并优先解析，但本版不出逐卡 UI。 |
| O2 | 采纳。拔屏回收后不自动回原屏；日志说明已重新归属。 |
| O3 | 采纳。跨屏宽度硬切，不做插值。 |
| O4 | 采纳。4K/160 格真机测构建耗时；超过 8ms 才把交点降级为每 5 格一个，并在 REPORT 记录实测值与降级开关。 |
| O5 | 采纳。每屏一个网格窗（穿透、不激活）。 |
| O6 | 采纳。`GridDisplay` 默认 `follow`。 |
| O7 | 采纳。`Z` 只存与排序，本版不做置顶/置底 UI。 |
| O8 | 采纳。自由布局不保留 5 条参考线；切回纵/横恢复。 |

补充约束（Lead 复核发现，W2 必须处理）：

1. `ScreenGeometry` 当前没有 `ForPoint`/`NearestWorkArea`/`Primary`/`ByIndex` 公开入口；W2 可补 `ForPoint(int,int)`、`NearestWorkArea(int,int)`，`Primary` 可改为 `internal` 可见，但**不得改变既有枚举/缓存/回退语义**。
2. `ResolveCardScreen` 直接调用静态 `ScreenGeometry` 会让 T3/T4 无法用假屏单测；W2 应提供接受 `IReadOnlyList<ScreenInfo>` 的纯函数重载（生产入口再委托给 `ScreenGeometry.All`），测试只测纯函数。
3. `LayoutEditController` 的 `"移动整叠"`/`"横纵各 5 条对齐线"` 文案与 `_guides` 单窗只适用于纵/横；Free 下改为逐卡提示与网格层，`LayoutGuides` 不显示。
4. 写域已扩到 `src/Ui/OverlayController.cs`、`src/Ui/OverlayWindow.xaml.cs`、`src/Ui/SettingsApplier.cs`、`src/Cards/CardModel.cs`、`src/Ui/LayoutEditController.cs`；仍不得改 `docs/guides/**`、`docs/planning/specs/**`、`docs/design/settings-page-design-language*`。

### 11.3 遗留风险

1. **混合 DPI 真机缺口**：layout-model R7 已记，W3 验收要求真实 3840×2160@150% + 双屏；无设备时算例 2/3 只能靠单测覆盖，需如实记缺口。
2. **chrome（`Surface.Margin`）在运行中变化**：目前只在外观包切换时变。若变化后未重新 `ApplyPosition`，本体位置会偏 4–5px。W2 必须在 `ApplyCardSize`/`ApplySurface` 之后触发 Free 的 `ApplyAll`（既有外观变更路径会 `Layout()`，但要确认链路上没有提前 return）。
3. **task-24 写域不覆盖 `SettingsApplier`/`OverlayController`/`OverlayWindow`/`CardModel`/`SettingsLoader`**（见 §10 ★）：必须先与 Lead 对齐，否则 W2 在"以为能改"的文件上撞墙。
4. **`SizeToContent=WidthAndHeight`**：窗口尺寸由本体内容驱动，写 `SetWindowPos` 带尺寸会被 WPF 覆盖 → 自由布局只发位置（`SWP_NOSIZE`），尺寸一律走 `Surface.Width/Height`（既有 `ApplyCardSize` 路径）。
5. **`Placement` 挂在 `CardSettings` 上会随 `Settings.Cards` 共享引用**（`SettingsApplier.BuildDialog` 深拷贝 Overlay 但 Cards 共享，`src/Ui/SettingsApplier.cs:98-136`）：运行时写 `Placement` 天然同步到设置窗；但设置窗里改卡片顺序/删除卡要保证不把未确认的 placement 写坏。建议在 `MergeRuntimeOverlay` 附近补一条注释，未来若 Cards 改深拷贝再补合并（不写旧树回滚用户配置，AGENTS §6.2）。

---

## 附录 A · 常量速查

| 常量 | 值 | 位置 |
| --- | --- | --- |
| `MinWidthDip` | 120 | `FreeLayoutSize` |
| `MinHeightDip` | 40 | 同上 |
| `MaxWidthDip`/`MaxHeightDip` | 4000 / 4000 | 同上（C23 既有口径） |
| 密度列数 | 80（normal）/ 160（dense） | `GridMetrics.For` |
| `GridDisplay` | `off`/`full`/`follow`，默认 `follow` | `OverlaySettings` |
| 网格线宽 | 1 DIP | `GridLayerWindow` |
| 交点 gap | 3 DIP | 同上 |
| 交点圆点半径 | 1 DIP | 同上 |
| 网格透明度 | 全屏 0.18；局部光晕由径向遮罩近亮远淡 | 同上 |
| 跟随范围 | `R0 = 1*step`，`R1 = 3*step` | 同上 |
| 回收阈值 | 可见面积 < 8% 或可见宽/高 < 16px | `ReclaimPlacements` |
| 最小间距 | 1 整格（外扩判据） | `CanPlace` |
| 性能门槛 | p95 ≤ 4ms | `DragPerfSampler` |
| 磁吸动效 | `CardMotion.LayoutDurationMs`（180ms，随动效档位） | `CardMotion` |

## 附录 B · 与既有代码的接点索引

| 接点 | 文件:行 | 动作 |
| --- | --- | --- |
| 布局分发 | `src/Ui/CardLayoutCoordinator.cs:164-172` | Free 裸 return → `_freeHost.ApplyAll` |
| 拖动落位 | `src/Ui/SettingsApplier.cs:488-615`（`OnCardMoved`） | `ConsumeResize` 之后插 Free 分支 |
| 拖动预览 | `src/Ui/SettingsApplier.cs:382-405`（`OnCardDragging`） | Free 下不联动其它卡 |
| 夹取 | `src/Ui/SettingsApplier.cs:411-467`（`ClampDragTarget`） | Free 下换成 `ClampIntoWorkArea` |
| 编辑事务 | `src/Ui/OverlayController.cs:1080-1115`（`BeginLayoutEdit`） | 快照/回滚 `Placement` |
| 编辑窗 | `src/Ui/LayoutEditController.cs` | Free 文案 + 网格窗口复用其穿透套路 |
| Snap 钩子 | `src/Ui/OverlayWindow.xaml.cs:1572-1589`（`SnapLayoutTarget`） | Free 下 `LayoutSnap=null` |
| 参考线几何 | `src/Ui/LayoutEditGeometry.cs` | Free 不用；保留给纵/横 |
| 边缘条 | `src/Contracts/Core/Settings.cs:445-470` | Free 分支替换为逐卡解析 |
| 尺寸 | `src/Contracts/Core/Settings.cs:494-504` | 不变 |
| 位置应用 | `src/Ui/OverlayWindow.xaml.cs:376-419`（`ApplyPosition`） | Free 由 `FreeLayoutHost` 调用 `SetPhysicalPosition` |
| 屏幕真值 | `src/Ui/ScreenGeometry.cs` | 唯一来源 |
| 归一化钩子 | `src/Cards/CardModel.cs:15-25` | 补 `NormalizePlacement` |
| 设置窗布局分区 | `src/Ui/Settings/Sections/AppearanceLayoutSection.cs` | 网格两项 + 边缘条文案 |

---

## 12. 实现与实测（2026-12-12）

### 12.1 交付

- `src/Ui/FreeLayout/FreeLayoutModel.cs`：网格数学、吸附、占位校验、越界回收、Z 序、`DragPerfSampler`。
- `src/Ui/FreeLayout/FreeLayoutHost.cs`：播种、整屏应用、落位提交、跨屏回收、候选框与实时本体矩形。
- `src/Ui/FreeLayout/GridLayer.cs`：全屏网格窗口（编辑态 / full）；静态线点层与高亮层分离。
- `src/Ui/FreeLayout/GridHaloLayer.cs`：直接拖动的局部光晕窗口；径向遮罩近亮远淡，裁剪排除卡片本体。
- `src/Ui/SettingsApplier.cs`：自由布局只移动被拖卡；回调与帧间隔分开采样；松手提交并落盘，p95 超标 Warn。
- `src/Ui/OverlayController.cs`：进入编辑先播种并快照 `Placement`，取消恢复；编辑期间显示网格层。
- `src/Ui/CardLayoutCoordinator.cs`、`OverlayWindow.xaml.cs`、`OverlaySurface.cs`、`ScreenGeometry.cs`：Free 分支接入布局、尺寸、边缘条与屏签名。
- `src/Contracts/Core/Settings.cs`：`CardPlacement`、`GridDensity`、`GridDisplay`、自由布局下的边缘条方向与归一化。
- `tests/MirrorpondHUD.Tests/FreeLayoutModelTests.cs`：模型与采样器单测；`src/SelfTest.cs` 增加自由布局域。

### 12.2 实测（单屏 3840×2160@150%，两张卡）

| 项 | 结果 |
| --- | --- |
| 网格几何构建 | 80×45 格，step=32 DIP，5.9ms，交点未降级 |
| 首次拖动（全屏网格） | 32 帧；回调 p50=0.20ms，p95=1.32ms，max=4.82ms |
| 第二次拖动（跟随裁剪） | 32 帧；回调 p50=0.18ms，p95=0.85ms，max=0.95ms |
| 帧间隔（仅参考） | p50=12.85ms，p95=82.63ms，max=432.75ms（含截图与首次合成） |
| 视觉 | 跟随态网格只在被拖卡一周显示，其余区域无网格（`samples/.j3-free/shots/free-grid-follow-drag.png`） |
| 吸附落位 | 松手后卡片回到网格交点，日志给出本体物理坐标与显示器 |

两项回调 p95 均低于 4ms 门槛；帧间隔受 4K 分层窗口合成与截图影响，不作为布局回调指标。

### 12.3 未覆盖 / 限制

- 1080p 未实测：本机单屏 3840×2160@150%，没有第二块 1080p 屏，也没有改分辨率（会打断桌面）。
- CPU 未单独采样：只在拖动窗口内测了回调与帧间隔，没有取 `GetProcessTimes` 差值。
- 跨屏拖动未做双屏实机：`FreeLayoutModel` 的单测覆盖跨屏换算与回收，但没有真实第二块屏。
- 直接拖动光晕只在 4K 150% 验证；100%/200%/300% 缩放未实测。

### 12.4 复核修复（P1，2026-12-12 夜）

交叉复核发现并修复「冷启动即在自由布局时 placement 不重放」：

- 现象：全新进程、`LayoutMode=Free`、placement 全为 null 时，两张卡都落在锚点并重叠；显式 placement 时只有一张生效，另一张被迟到的 `ApplyPosition` 拉回锚点。
- 根因：`OnSourceInitialized` / `DpiChanged` 触发的 `ApplyPosition` 无条件按 `Overlay.X/Y` 写锚点，时序上晚于 `FreeLayoutHost.ApplyAll` 的 `SetWindowPos`，把刚播种的 placement 覆盖。
- 修复：`OverlayWindow.ShouldApplyAnchor(layoutMode)` 让 Free 下 `ApplyPosition` 与 `DpiChanged` 的锚点写入直接返回；冷启动播种改为等卡片显示后按 `PreviewPositionOf` 叠放（`SeedFromWindows(false, null) == false`），只有运行中从纵向 / 横向切到自由才按窗口实际位置播种；启动布局完成后 `OverlayController.PersistColdStartFreePlacements()` 把首次播种写盘一次。
- 实测：显式 placement 两张卡分别落在 (75,75) 与 (603,459)；全新 Free 首次播种写盘后重启，两张卡位置逐像素一致；`--selftest` 增加 `ShouldApplyAnchor` 与 `SeedFromWindows` 断言，`FreeLayoutModelTests` 增加三例。
- 同批复核修正：网格线宽按 `1/ScaleX` 反算物理 1px；§8.4 改为矩形 `Clip` 实现并以本节偏差说明为准；§11 D5/D9 措辞按实现校正；动效分级统计改为 M1 9 / M2 10 / M3 4 / NoNeed 3（另 4 条“—”）；`--perf-settings` 注释与页签期望改为 8。

### 12.5 直接拖动局部光晕（2026-12-13）

需求：不经过设置页直接拖动卡片时也要看到网格，且离卡片越远越淡；设置页位置编辑仍整屏网格。

实现：跟随模式不再给全屏网格窗套 `Clip`，改为独立 `GridHaloWindow`（卡片本体 + 外扩 3 格），
径向 `OpacityMask` 做近亮远淡，`CombinedGeometry(Exclude)` 排除卡片本体；编辑态继续走每屏全屏窗。

| 项 | 结果 |
| --- | --- |
| 稳定态拖动（第二次） | 28 帧；回调 p50=0.96ms，p95=2.15ms，max=2.23ms |
| 首次拖动 | 30 帧；回调 p50=0.95ms，p95=12.98ms，max=32.22ms（创建光晕窗口 + 首次渲染，一次性预热） |
| 设置页位置编辑 | 截图确认整屏网格与候选高亮同时显示（`samples/.j4-halo/evidence/halo-edit-grid.png`） |
| 直接拖动视觉 | 网格只出现在被拖卡周围，边缘渐隐（`samples/.j4-halo/evidence/halo-drag-crop.png`） |

首次拖动的 12.98ms 只出现在本次进程第一次拖动；后续拖动稳定在 2.15ms，低于 4ms 门槛。
若后续把"首次拖动也纳入门槛"作为硬要求，需要在拖动开始前预创建 / 预显示光晕窗口，当前未做。
