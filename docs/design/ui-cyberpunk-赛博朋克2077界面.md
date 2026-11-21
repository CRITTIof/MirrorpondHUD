# 《赛博朋克 2077》界面风格调研与落地

> 目的：把《赛博朋克 2077》（下称 2077）那套界面语言拆到**可以照着画的粒度**，并给出落到 MirrorpondHUD（镜潭一览）的方案。
> 边界：只谈**静态视觉语言 + 交互节奏**；材质（毛玻璃 / 桌面取样 / 取图后端）不在此列——
> 按 [`theme-system-主题系统.md`](theme-system-主题系统.md) 的划界，那是「能力」而不是「外观」。
> **判据**：取舍以**美观与可读**为第一标准，成本只在 §6 的先后顺序里起作用。
> **重要前提**：本项目是**桌面常驻卡片叠层**，不是整屏游戏 HUD。只借「数据面板」这一种载体的规则，
> 不借「四角驻留的全屏版式」——把整屏 HUD 搬进 400px 宽的卡片，只会得到一团噪点。

---

## 1. 一句话结论

**它的「赛博感」不来自霓虹粉紫，而来自五条可复用的规则：**

1. **近黑、不透明、带色相的面板**：`#111221`（轮盘卡）/ `#040F23`（地图）/ `#180D06`（扫描面板）——
   不是纯黑，也不是毛玻璃；容器靠 1–2px 细边与切角建立。
2. **颜色有职权，红是本体**：红承担标题、描边、未选中、血条；黄 `#FCEE0A` 只给导航 / 任务 / 选中 / 价格；
   青 `#00F0FF` 给可点 / 链接 / 系统态；绿只给弹药；橙只做警示。
3. **几何只有三样**：直角、**45° 单角切**、1–2px 细线。**圆角为 0**。
4. **层级靠字号断层**：全大写 + 6–8% 字距 + 约 2.2 倍行距；7–9px 微字当纹理，不当信息读。
5. **「脏」是低频的**：扫描线周期约 2px、对比 <2/255；故障只在受伤 / 切换模式的一瞬间出现，
   不是常驻循环。

三条与直觉相反、且直接影响做法的事实（证据见 §3）：

| 直觉 | 实际 |
|---|---|
| 主色是黄，满屏金黄 | **界面本体是红**；黄只占「信号」位。2077 的红既表示标题又表示不可用，这正是它被 UX 批评的原因，也说明红不是「错误色」 |
| 赛博朋克＝霓虹粉紫 + 满屏故障 | 官方站点 CSS 里只有**黄（49 次）+ 青（19 次）**两根信号色；粉紫来自夜之城环境光，不是 UI |
| 面板半透明 + 毛玻璃 | 面板**几乎不透明**，看不到背景透视；靠 1px 亮边、切角、单侧遮罩分层 |

---

## 2. 证据与方法

**结论优先的一手材料是官方站点构建 CSS**：`home12-*.css` 里 `#FCEE0A` 出现 49 次、`#00F0FF` 19 次，
比例约 2.6:1。这比任何二手色板都可靠——它证明「官方黄 + 科技青」是**成对使用**的品牌信号色。

| 来源 | 类型 | 实际取到什么 | 等级 |
|---|---|---|---|
| [official build CSS](https://www.cyberpunk.net/build/home12-3b94f7e0cacd94d9d9fd.css) | 官方源码 | 黄 `#FCEE0A` ×49、青 `#00F0FF` ×19、黄按下态 `#F2E900` ×19、橙 `#FF6000`、洋红 `#FE1038` | 实测（grep 统计） |
| 暂停菜单 1080p PNG | 实机截图 | 字号 27–28px、行距 61px（≈2.2×）、字距 +6–8%、切角 ≈14px、扫描线 ≈2px 周期且对比 <2/255 | 实测（取样 + 行带检测） |
| 2560×1600 实机 HUD | 实机截图 | 血条 `#FF6158`、可用青 `#5DF5FF`、面板底 `#111221` | 实测（像素取样） |
| [Interface In Game 截图库](https://interfaceingame.com/games/cyberpunk-2077/) | 社区（逐屏档案） | 扫描 / 轮盘 / 驾驶 / 通话 / 地图 / 脑舞 / 入侵各模式版式与配色 | 观察 |
| [prototypr · HUD 拆解](https://prototypr.io/post/a-ux-analysis-of-cyberpunk-2077s-hud) | 一手媒体 | 四角驻留版式、按需显隐（满血不显血条）、HUD 可逐区关闭 | 观察 |
| [Fonts In Use](https://fontsinuse.com/uses/60926/cyberpunk-2077-video-game) | 社区（编辑审核档案） | 游戏内主体 **Rajdhani** 四字重、次字 **Orbitron**、官网 **Refinery / Blender** | 社区 |
| [CDPR 无障碍支持页](https://support.cdprojektred.com/en/cyberpunk/pc/gameplay/issue/1661/accessibility-features-1) | 官方 | 2.02 起的完整无障碍清单 + 2.1 新增 HUD 开关 | 官方 |
| [Update 2.0 补丁说明](https://www.cyberpunk.net/en/news/49060/update-2-0) · [Patch 1.5](https://www.cyberpunk.net/en/news/41435/patch-1-5-next-generation-update-list-of-changes) | 官方 | 任务日志 / 手机 / 技能树 / 提示条 / 小地图 / HUD 安全区 等 UI 改动原文 | 官方 |
| [GDC 2023 · User Interface in Cyberpunk 2077](https://www.gdcvault.com/play/1034167/User-Interface-in-Cyberpunk-2077) | 官方（演讲） | 「UI 技术从零自建，支持夜之城上千个独立 UI 实例」——技术架构，不是美术宣言 | 官方 |
| [redmodding wiki](https://wiki.redmodding.org/cyberpunk-2077-modding/for-mod-creators-theory/files-and-what-they-do/file-formats/inkwidgets-a-custom-interface) | 社区（事实标准） | UI = `.inkwidget` 控件树 + `.inkstyle` 样式 + `.inkatlas` 图集，经 `WorldWidgetComponent` 挂到世界物件 | 社区 |
| [CDPR 粉丝内容政策](https://cdprojektred.com/en/fan-content) | 官方 | 非商业、须标注非官方、不得纳入第三方产品 | 官方 |
| 本文脚本 | 可复现 | §3.2 / §5.4 全部 WCAG 对比度 | 实测 |

**证据分级**沿用项目内规范：`实测` / `观察` / `社区` / `推断`。

**没拿到的东西（诚实边界）**：

- **动效数值**：GIF 素材的 CDN 拒绝直连，无法逐帧计时。§3.6 里除「存在」之外的时长一律标「未确认」，
  文档不以它们做验收标准。
- **简中 UI 的字体名**：官方未公开；只能确认「中文字体是可替换的独立资源」。
- **官方 UI 规范**：不存在公开版本。任何「2077 UI 设计规范」都是第三方风格指南或粉丝自制。
- 快速破解列表 / 商店 / 义体医生的专用截图；派系色与 hex 的对应关系（未确认，不做断言）。
- **2019 宣传期 HUD ≠ 成品**：早期预告是离屏红色低保真风格，成品才转成红 + 青 + 黄的多色分职。
  拿预告画面当规范会做出一套不存在的界面。

---

## 3. 设计语言解剖

### 3.1 前提：四种载体，四套规则

2077 的界面不是一套规则，至少四种，混着抄就会自相矛盾：

| 载体 | 任务 | 基底 | 主色 | 几何 |
|---|---|---|---|---|
| 主 HUD / 战斗 HUD | 实时读状态 | 透明，只有文字与细线 | 红（状态）+ 青（可用）+ 白（正文） | 无容器，全靠贴边与字号 |
| 菜单 / 背包 / 任务日志 | 浏览与比较 | 近黑不透明面板 | 红（标题/描边）+ 黄（选中/价格）+ 青（标签） | 直角 + 45° 单角切 |
| Kiroshi 扫描器 | 辨识目标 | **整屏绿滤镜** + 暖黑面板 | 绿滤镜 + 红框 + 黄名 + 青阵营 | 红方块角标 + 括号框 |
| 场景内屏幕 / 全息 | 叙事（diegetic） | 发光、低分辨率 | 青绿为主 | 点阵、条码、扫描线 |

> 落到本项目：只取**第二行**（面板）。第一行没有容器、第三行是整屏滤镜、第四行需要 3D 世界锚定——
> 三者都不属于桌面卡片叠层。这一点决定了后面所有取舍。

### 3.2 颜色：红是本体，黄是信号，青是交互

**官方原始值（站点构建 CSS，实测统计）**：

| 角色 | hex | 次数 | 用途 |
|---|---|---|---|
| **信号黄** | **`#FCEE0A`** | 49 | 导航 / 任务 / 选中 / 价格 / 品牌字标 |
| 黄·按下态 | `#F2E900` | 19 | 同一黄的同系压暗，不是第二个主色 |
| **科技青** | **`#00F0FF`** | 19 | 链接 / 描边高亮 / 系统态 |
| 洋红红 | `#FE1038` | 1 | 危险 / 品牌红 |
| 橙 | `#FF6000` | 1 | 次要警示 |
| 中性灰 | `#4C4C4C` / `#CBCBCB` / `#D9D9D9` | 9 / 5 / 2 | 次级文字与分隔 |

**游戏内渲染实测（像素取样；已受泛光与色调映射影响，不等于素材值）**：

| 用途 | 实测 hex | 取样位置 |
|---|---|---|
| HUD 血条 / 状态红 | `#FF6158` | 2560×1600 实机，左上血条 |
| 地图顶栏红 | `#FC605C` | 与血条几乎同色 → 同一红令牌 |
| 菜单文字红 | `#FF3B25` | 暂停菜单笔画 |
| 可用青 | `#5DF5FF` | 弹药数字 / 按键提示 |
| 入侵青柠 | `#DCFC5C` | Breach 顶部实心条 |
| 弹药点绿 | `#1CED83` | 轮盘武器卡 |
| 地图底 | `#040F23` | 地图空白区 |
| 地图建筑红块 | `#580800` | 城市区块 |
| 扫描面板底 | `#180D06` | 面板内部（偏暖） |
| 轮盘卡片底 | `#111221` | 武器卡内部（偏蓝紫） |

**黄色到底是哪个**：`#FCEE0A` 是官方值（CSS 49 次 + 多份二创色板互证）；`#F2E900` 是按下态；
`#FFEF00` 是泛光饱和后的渲染值；二创常见的 `#FCE300` / `#FFE600` 未在官方 CSS 或实测中出现，
**不要当官方值**。

**对比度验算（本文脚本，前景 on `#111221`）**：

| 组合 | 对比度 | 判定 |
|---|---|---|
| 正文 `#F2F4F7` | **16.83:1** | ✅ |
| 信号黄 `#FCEE0A` | **15.34:1** | ✅ 暗底直接当文字 |
| 界面红 `#FF3B25` | **5.21:1** | ✅ 刚过 AA，够当错误与危险 |
| 弹药绿 `#1CED83` | **11.91:1** | ✅ |
| 橙 `#FF6000` | **6.12:1** | ✅ |
| 科技青 `#00F0FF` | **13.17:1** | ✅ 但本项目暂无令牌承载（§5.3） |
| 黄作填充 + 墨字 `#111221` | **15.34:1** | ✅ 全 UI 唯一的大面积黄 |
| 次要文字（前景 0.62 派生 ≈ `#9C9EA6`） | **6.94:1** | ✅ |

**三条颜色纪律**：

1. **黄不做底、不做大面积填充**，除「选中」这一处（黄底墨字）；
2. **红不做装饰**——它可以当描边与标题（那是本体色），但一旦用于「装饰花纹」，与错误态就不可区分；
3. **次级信息靠降不透明度，不换灰色**：游戏里正文是白，次要信息是更暗的白，不是另一支灰阶。

> 代价：红被当成本体色，导致「标题红 / 描述红 / 不可用红」同色，玩家无法区分状态。
> 这是 CDPR 自己踩的坑（[Interface In Game 批评](https://interfaceingame.com/articles/cyberpunk-2077-ux-ui-critique/)、
> [prototypr](https://prototypr.io/post/a-ux-analysis-of-cyberpunk-2077s-hud) 都点到了）。
> 本项目抄它的**分工**，不抄它的**同色滥用**：红只出现在「危险 / 错误 / 描边」两类位置。

### 3.3 几何：直角、45° 单角切、1–2px 细线

| 元素 | 做法 | 数值 |
|---|---|---|
| 圆角 | **0** | 全程直角 |
| 切角 | **45° 斜切，只切一个角**（默认右下） | 详情面板 ≈14px @1080p（约面板高 6%）；武器卡 30–40px |
| 描边 | 内外双层框 | 外 1px 亮边 + 内框留白；1px 分隔线、1.5px 面板边 |
| 面板底 | 平涂近黑带色相 | `#111221` / `#180D06` / `#040F23` |
| 角标 | 扫描态红色空心小方块沿轮廓排布 + 括号角标 | 方块 6–8px |
| 特殊形状 | 扫描面板是「带凸出标签页的 L 形」；武器卡是梯形 | 标签凸出 左上 |

**「只切一个角」是对二创最常见的纠偏**：2077 不是四角全切，也不是切角越多越赛博。
四角全切的观感反而接近科幻模板，而不是 2077。

### 3.4 排版：字号断层，而不是加粗

暂停菜单 1080p 实测：字形高 19–20px（字号 ≈27–28px）、基线间距 61px（≈2.2 倍字号）。

| 层级 | 字号量级 @1080p | 字重 / 字距 | 颜色 | 例 |
|---|---|---|---|---|
| 巨型数字 / 姓名 | 40–56px | Bold，紧 | 青 / 黄 | 轮盘 `50.4`、扫描姓名 |
| 区块标题 | 24–28px | SemiBold，大写，宽距 | 红 / 青 | `SELECTED ITEM` |
| 正文 / 菜单项 | 26–28px | Medium，大写，宽距 | 红 / 白 | `RESUME` |
| 数值 | 20–28px | Bold | 白 / 青 | 弹药 `030 0363` |
| 标签 | 12–14px | 大写，超宽距 | 红 / 青 | `SCAN RESULTS` |
| 微字 / 装饰 | 7–9px | Regular | 红（半透明） | `CONNECTION 415.10.28` |

- **全大写是默认**：菜单、标签、任务标题、按键提示全部大写；只有句子型文案（字幕、物品描述）用句首大写。
- **标签小 + 宽距，数值大 + 紧距**：`SCAN RESULTS` 是 12px 宽距红字，姓名是 48px 黄字——
  层级靠**字号断层**，不靠字重堆叠。
- **中文字距要另定**：Rajdhani 不含 CJK 字形，简中必然回退到另一套中文字族，字面率与重心都不同，
  所以「英文那种紧凑节奏」在简中不会原样复现；本项目的中文排版要单独调（§5.6 第 3 条）。

### 3.5 纹理：扫描线极弱，故障是事件

| 效果 | 2077 的真实做法 | 本项目静态页的等价表达 |
|---|---|---|
| 扫描线 | 周期约 2px，**亮度差 <2/255**；4× 放大才可见 | 2px 周期、不透明度压到 3–5%，**不要做成显眼的 CRT 电视** |
| 噪点 / 颗粒 | 全局 film grain，HUD 一并受影响 | 低透明度单色噪点，固定种子 |
| 故障 / datamosh | **瞬时、局部**：受伤、进入扫描、切换模式时出现横向撕裂，持续约 80–200ms（未确认） | 事件触发的一次性切片错位，**不要循环** |
| 色差 RGB split | 脑舞里很强；常规 HUD 是**可选**图形设置 | 只对标题做 1–2px 红青偏移，且默认可关 |
| VHS / CRT | **没有**弯屏与磁迹，只有扫描线 + 轻微暗角 | 不要加弯曲、跟踪噪声 |
| 点阵 / 条码 / 刻度 | 装饰带用，入侵界面最密集 | 4–6px 点阵、单色 |

> 一句话：**2077 的「脏」是低频、局部的**。满屏故障 + 常驻噪点 + 霓虹粉，是把「氛围层」当成「界面层」。

### 3.6 动效：硬切、无过冲

| 项目 | 观察到 | 数值 |
|---|---|---|
| 血条变化 | 即时跳变到新值（分段块整块消失） | 未确认 |
| 菜单进入 | 左侧面板从边缘滑入 + 扫描线亮起 + 红色遮罩淡入 | 未确认 |
| 扫描器进入 | 整屏绿滤镜淡入 + 一次横向抖动 + 角标逐个弹出 | 未确认 |
| 文字更新 | 字符先以噪点 / 错字闪现再稳定 | 未确认 |
| 过冲 | **未见明显回弹**；切角与边框都是硬切 | — |

诚实说明：均未能逐帧计时，**只作为「有 / 无」的方向依据**，不作为时长规范。

### 3.7 信息架构：四角驻留、按需显隐、可逐区关闭

```
┌ 血条/等级（战斗才出）                      小地图 + 时钟 ┐
│                                                          │
│                                    任务名 + 目标（黄）    │
│                                                          │
│ 手机/载具/道具（左下）          弹药/姿态/按键提示（右下）│
└──────────────────────────────────────────────────────────┘
```

| 规则 | 内容 |
|---|---|
| 四角驻留、中央留空 | 战斗信息贴边，中央永远让给世界 |
| 按需显隐 | 满血不显示血条；体力只在消耗时出现；驾驶时隐藏姿态 |
| 玩家可关 | 设置里可逐区关闭 HUD 模块（2.1 又加了「减少 HUD 装饰元素」） |
| 世界锚定 | 导航图标浮在 3D 世界里指向目标（会满屏乱跑，被批评） |
| 叙事层 | 四角大量不可读微字，作为「这是 V 的光学植入物」的暗示 |

> 桌面叠层的对应物不是「四角」，而是「**一张卡片只用一角承载微字**」——把叙事层压到一个角落，
> 中央留给读数。这是本项目对 §3.7 的转译，不是照搬。

### 3.8 官方自己的可用性补丁史（值得抄的是这段）

- **1.5（2022-02）**：地图图标缩放 / 提示 / 过滤器、跳过时间界面重做、UI 面板与通知可读性、
  血条旁 buff 层数、手柄导航。
- **2.0（2023-09）**：任务日志重做（分 Tab、显示距离）、手机 UI 重做、技能树重做、提示条改为条形图、
  小地图按速度缩放与动态视野锥、**HUD 安全区可调**、HUD 显示义体状态。
- **2.1（2023-12）**：设置里新增「无障碍」页，加入 **Larger Fonts / Larger HUD Elements /
  Remove HUD Visual Effects（去掉色差与重影）/ Reduce HUD Decorative Elements / Remove HUD Lens Distortion**。

**没有专门的抗闪烁开关**。最接近的是上面三个「去 HUD 视觉特效 / 去装饰元素 / 去畸变」。
这条对项目最有用：官方自己承认初版 HUD 太花，才补了五个「减法」开关——
本项目应当**默认低干扰 + 装饰可关 + 字号档位**，而不是先做满再让用户关。

---

## 4. 十条流行说法，逐条校正

| # | 说法 | 实际 |
|---|---|---|
| 1 | 「2077 全用等宽字体，所以赛博朋克＝等宽」 | 主体是 **Rajdhani**（方形窄体无衬线，**非等宽**）；等宽观感只来自数字局部 |
| 2 | 「游戏用的是 Blender Pro」 | **Blender**（Binnenland 商业字体）用于官网与宣传物料；游戏内 HUD 是 Rajdhani。「Blender Pro」具体商品名未核到 |
| 3 | 「用的是 Refrigerator」 | 无任何一手或可靠二手来源；Fonts In Use 清单里没有它 |
| 4 | 「有 Cyberpunk 字体可以下载」 | Logo 是**定制字标**，没有公开可购买字体；所有「下载」都是第三方仿制，有商标风险 |
| 5 | 「官方把 UI 定义为 diegetic」 | 官方可核文本里没有这句；diegetic 是评论界的概括，不是官方定义 |
| 6 | 「官方 UI 设计规范流出过」 | 查无实据；2021 年的数据泄露不等于规范公开，且使用泄露材料有法律风险 |
| 7 | 「2077 有减少闪烁 / 抗光敏模式」 | 官方无障碍清单里**没有**；只有去色差 / 去装饰 / 去畸变 |
| 8 | 「简中 UI 用思源黑体」 | 未证实；只能确认「中文字体是可替换的独立资源」 |
| 9 | 「赛博朋克就是满屏故障抖动」 | 故障是**事件触发**、局部、短促；静息态几乎不可见 |
| 10 | 「面板是毛玻璃 / 半透明」 | 面板**几乎不透明**，无背景透视；分层靠细边、切角、单侧遮罩 |

---

## 5. 落到 MirrorpondHUD

### 5.1 先说坏消息：一份 `.mptheme` 只能到「色 + 字 + 扫描线 + 直角」

主题文件的能力边界（已核对 `src/Core/ThemeFile.cs`）：

| 2077 的要素 | 主题文件能否表达 | 说明 |
|---|---|---|
| 近黑底、白字、黄/红/绿/橙 | ✅ | `colors.*` |
| 红细边（而不是白细边） | ⚠️ 部分 | `border` 可写 `#AARRGGBB` 指定红，但**卡片最外圈 1px 轮廓写死 `foreground@0.22`**，主题改不到 |
| 圆角为 0 | ✅ | `shape.cornerRadius` |
| 45° 切角 | ❌ | `CornerStyle` 只存在于 `settings.json`，不在主题里 |
| 角括号 / 选中左缘条 / 实心按钮 / 分段进度 | ❌ | 由外观包的 `EndfieldStyleSettings` 七个开关控制；`SegmentProgress` 与 `Buttons` 只在控件层生效 |
| 分段进度条形态 | ✅ | `shape.progressShape = Segmented` |
| 扫描线纹样 | ✅ | `industrial.decoration = Scanline` |
| 扫描带循环 | ✅ | `motion.effect = Scanline`（600–20000ms、线粗 1–10） |
| 硬切动效 | ✅ | `motion.profile = Cut`（80/90ms、零位移） |
| 全大写 + 6–8% 字距 | ❌ | `FormattedText` 不支持字距；要逐字排版 |
| 7–9px 微字 | ⚠️ | 页脚有 `fontSize-3` 派生，但有下限 8 |
| 故障文字 / 色差 | ❌ | 枚举封闭（`textEffect` 只有 `None / Particle`），无 glitch 通道 |

**结论**：本次交付 = **一份能直接导入的主题 + 这篇文档**；真正的「切角 HUD」还需要 §6 的 M1
（登记外观包，约 20 行）。这个先后顺序必须先讲清楚，否则用户导入主题后会觉得「不像」。

### 5.2 定位：每张卡 = 一枚 Kiroshi 数据面板

| 卡片 | 对标的 2077 界面 | 主角 |
|---|---|---|
| 硬件指标 | 扫描面板 `DATA` 区块 | 当前读数与异常项 |
| 时钟 | 小地图旁时钟 | 时间本身 |
| 按键回显 | 右下按键提示 | 刚按下的键 |
| 命令行 / AI | 入侵界面（`BUFFER` + 代码矩阵） | 当前输入与结果 |
| 媒体 / 文件中转站 | 轮盘武器卡 | 当前物品 |

**要抄的**：面板几何、颜色职权、字号断层、微字叙事层、分段读数。
**不要抄的**：整屏绿滤镜、四角驻留、世界锚定图标、满屏装饰微字。

### 5.3 令牌映射

| 2077 令牌 | 本项目字段 | 状态 |
|---|---|---|
| `#111221` 近黑面板 | `Style.Background` + `BackgroundOpacity` | ✅ |
| 白字 / 降透明度次级字 | `Style.Foreground` + `Muted` | ✅ |
| 信号黄 `#FCEE0A` | `Style.Accent` | ✅ |
| 界面红 `#FF3B25` | `Style.Danger` | ✅ 语义刚好重合 |
| 红细边 `#FF3B254D` | `Style.Border`（可写颜色串） | ✅ 但最外圈轮廓改不到 |
| 弹药绿 `#1CED83` | `Style.Success` | ✅ |
| 橙 `#FF6000` | `Style.Warning` | ✅ |
| 科技青 `#00F0FF` | **缺** | 需新增 `Style.Info`；短期内只能借用 `Accent` 或不表达 |
| 入侵青柠 `#DCFC5C` | **缺** | 与青同属「系统态」，不单独立令牌 |
| 1–2px 细线 | `Style.Border` + 写死的轮廓 0.22 | ⚠️ |
| 45° 单角切 | `settings.json → Style.CornerStyle = Cut` | 需外观包（§5.5） |
| 直角 / 零圆角 | `shape.cornerRadius = 0` | ✅ |
| 扫描线 | `industrial.decoration = Scanline` | ✅ |
| 硬切动效 | `motion.profile = Cut` | ✅ |
| 分段进度 | `shape.progressShape = Segmented` | ✅ |
| 全大写宽字距 | **缺**（无 tracking 令牌） | 需控件层逐字排版 |

### 5.4 主题文件与验算

已交付 [`docs/themes/cyberpunk.mptheme`](../themes/cyberpunk.mptheme)（构建期嵌入，`id = cyberpunk`）：

```json
{
  "schema": 1,
  "name": "赛博 · 铬",
  "author": "MirrorpondHUD",
  "description": "赛博朋克风格：近黑蓝底 #111221、信号黄 #FCEE0A、界面红、弹药绿；直角、扫描线、硬切动效。只取风格规律，不含任何 CDPR 素材。",
  "appearance": {
    "colors": {
      "foreground": "#F2F4F7",
      "background": "#111221",
      "backgroundOpacity": 0.92,
      "accent": "#FCEE0A",
      "danger": "#FF3B25",
      "success": "#1CED83",
      "warning": "#FF6000",
      "muted": 0.62,
      "border": "#33FF3B25",
      "panel": "#14FF6158",
      "scrollbar": 0.22,
      "scrollbarHot": 0.45
    },
    "typography": {
      "fontFamily": "Rajdhani, Microsoft YaHei UI",
      "monoFont": "Cascadia Mono, Consolas, Microsoft YaHei UI",
      "fontSize": 15,
      "bold": false,
      "iconScale": 1.1,
      "lineHeight": 0,
      "textAlign": "Left"
    },
    "shape": {
      "cornerRadius": 0,
      "padding": 12,
      "shadow": false,
      "progressShape": "Segmented",
      "ringShape": "Auto"
    },
    "outline": { "enabled": false, "color": "#000000", "thickness": 1.2 },
    "cliPanel": { "maxWidth": 460, "maxHeight": 420, "entryMaxHeight": 140, "maxEntries": 12 },
    "industrial": {
      "monoReadouts": true,
      "decoration": "Scanline",
      "decorationDensity": 0.3
    },
    "motion": {
      "profile": "Cut",
      "textEffect": "None",
      "effect": "Scanline",
      "durationMs": 9000,
      "amplitude": 0.08,
      "scanlineThickness": 1
    }
  }
}
```

**验算（本文脚本，前景 on `#111221`）**：

| 组合 | 对比度 | 判定 |
|---|---|---|
| 正文 `#F2F4F7` | 16.83:1 | ✅ |
| 强调 `#FCEE0A` | 15.34:1 | ✅ |
| 危险 `#FF3B25` | 5.21:1 | ✅ 刚过 AA |
| 成功 `#1CED83` | 11.91:1 | ✅ |
| 警告 `#FF6000` | 6.12:1 | ✅ |
| 次要文字（0.62 派生 ≈ `#9C9EA6`） | 6.94:1 | ✅ |

**四处刻意取舍**：

1. **`shadow: false`**：2077 的面板是「贴在目镜上的图层」，不是浮起的卡片。投影一加，就变成通用
   玻璃卡片；改由近黑底 0.92 + 红细边 + 切角分界。若将来实现零偏移阴影，可再开。
2. **`progressShape: Segmented`**：2077 的血条是分段短块阵列。但**不要把血条的红色语义搬给进度条**——
   本项目进度条用于任务与加载，红色会读成「出错」，所以 `progress` 令牌不写，跟随强调黄。
3. **`border` 用红而不是白**：红细边是面板本体的识别点。写 `#33FF3B25`（20% 红），
   比把描边留白更像 2077。最外圈 1px 轮廓仍是写死的 0.22 前景色（§5.6 第 1 条）。
4. **`effect: Scanline` 慢速循环**：9 秒一条 1px 扫描带，是现有循环效果里填充率最低的一档；
   想静默就去设置里关（`LoopEffect = None`），不要靠主题删掉这个键——主题不写等于保持当前值。

### 5.5 外观包 chrome 配方（M1，需要代码）

`.mptheme` 管不到切角与角括号。要得到「完整外形」，需要在 `src/Core/AppearanceCatalog.cs`
登记一个包，chrome 取这组开关：

| 开关 | 取值 | 理由 |
|---|---|---|
| `Shadow` | `false` | 2077 面板无投影（§5.4 取舍 1） |
| `SelectionBar` | `true` | 选中左缘条 = 2077 的「红/黄左缘」 |
| `Buttons` | `true` | 实心主行动 + 深色次行动，主次一眼可分 |
| `SegmentProgress` | `true` | 分段进度与血条同构 |
| `Meta` | `true` | `// 03` 编号 + 页脚微字，正是叙事层 |
| `CornerBrackets` | `true` | 2077 的角标记号 |
| `CutCorners` | `true` | 45° 切角，本风格的核心 |

登记形状照 `arknights` / `wuling` 两包的写法（`AppearancePack` → `ThemeId = "cyberpunk"`），
约 20 行；改的是 `src/Core/AppearanceCatalog.cs`，属于代码改动，**不在本次交付内**。
在登记完成前，用户选中 `cyberpunk` 主题只会得到「直角 + 红细边 + 扫描线 + 硬切」，没有切角。

### 5.6 还缺的几何（按视觉收益排序）

| # | 项 | 现状（可核对） | 2077 要求 | 收益 |
|---|---|---|---|---|
| 1 | 卡片最外圈轮廓颜色 | `OverlaySurface.cs` 写死 `foreground@0.22` | 红色 1px 轮廓，主题可控 | 立刻从「白边卡片」变「红边面板」 |
| 2 | 切角尺寸 | `CardShapeGeometry.CutFor` = 卡的 7%，夹 8–28 DIP | ≈面板高 6%，即 14px @1080p | 现成算法已落在区间内，**不用改**；只有「四角全切」需要改 |
| 3 | 字距（tracking） | 无令牌，`FormattedText` 不支持 | 全大写 +6–8%、标签 +10% | 「仪表盘感」的一半来自字距 |
| 4 | 微字行 | 页脚 `fontSize-3`，下限 8px | 7–9px 半透明 | 叙事层最便宜的来源 |
| 5 | 故障文字揭示 | `textEffect` 枚举封闭 | 事件触发 ≤200ms | 差异化最强，但成本最高（§5.7） |
| 6 | 色差（RGB split） | 无 | 仅标题 1–2px 红青偏移，可关 | 只在截图里明显，日常易糊 |
| 7 | 红/黄「选中反转」 | 左缘条 + 淡底 | 黄底墨字的整块反转 | 与 §5.5 的 `SelectionBar` 二选一，不要叠加 |

> 第 2 条特意写「不用改」，是为了防止后来者照着本文去动 `CutFor`——那会把所有风格一起改掉。

### 5.7 WPF 的等价做法与性能红线

| 2077 做法 | WPF 等价物 | 坑 |
|---|---|---|
| 45° 单角切 | `StreamGeometry` 多边形 + 外层留焦点环 | 直接 `Clip` 会把描边与焦点框一起裁掉 |
| 切角带描边 | 两层 Path（外描边、内缩 1px） | 斜边本来没有线，要叠层补 |
| 角标方块 | 4 条细 `Rectangle`/`Line`，2px × 6–8px | 不要用 `Border` 圆角冒充 |
| 红细边 | 独立 `Border` 或自绘 `Pen` | 与内容层分离，避免被背景盖住 |
| 扫描线 | 冻结 `DrawingBrush` 平铺（已有） | 纹样层统一 0.32 不透明度，密度靠 `decorationDensity` |
| 故障文字 | 逐字符偏移 + alpha 闪烁 | `TextCanvas` 按整段 `FormattedText` 缓存，逐字位移会让缓存全失效 |
| 色差 | 同段文字画 2 遍、偏移 1–2px | 文字绘制成本 ×2；软件渲染下不可接受常驻 |
| 外发光 | 多遍 `DropShadowEffect` | **最贵**：叠层窗口整棵树软件渲染，每卡一个 Effect |

**红线（都来自现有代码与文档）**：

- 叠层是 `AllowsTransparency=true`，**整棵树软件渲染**；每帧 2–4ms 是实打实的，不能同时开三四个动画
  （[`theme-motion-主题动效.md`](theme-motion-主题动效.md) §2.1）。
- `DropShadowEffect` 每卡一个已是现状；**禁止再拿它造层级或做霓虹**。
- 循环效果成本：`Pulse < Scanline < Breath < Contour`；Contour 约 30fps 重算几何。
- 交互卡片不做窗口位移动画；`ReduceMotion` 一票否决循环与截图模式。
- 装饰层必须 `IsHitTestVisible = false`，否则鼠标穿透失效。

### 5.8 卡片信息架构：一块「扫描面板」

```
// 03 / 硬件                        ● LINK
─────────────────────────────────────────
CPU    42%   ▮▮▮▮▯▯▯▯
GPU    11%   ▮▮▯▯▯▯▯▯
内存   61%   ▮▮▮▮▮▮▯▯
─────────────────────────────────────────
SIGNAL 04 · MON 1              v2.51 12ms
```

| 位置 | 元素 | 依据 |
|---|---|---|
| 左上 | `// 03` 编号 + 中文功能名 | §3.4 微字、§3.7 叙事层 |
| 右上 | `● LINK` 等宽大写小标 | §3.4 标签 |
| 分区 | 1px 发丝线，不通顶 | §3.3 线宽 |
| 读数 | `monoReadouts` 开，单位小一号 | §3.4 数字 |
| 异常 | 该读数**就地**标红 + 角标，不做全局弹条 | §3.8「减法」原则 |
| 左下 | 2px 左缘条 + 一句话状态 | §3.3 |
| 右下 | 连接码 / 版本 / 延迟，7–9px 微字 | §3.4、§3.5 |

### 5.9 动效

- 用 `MotionProfile = Cut`（80/90ms、零位移）：2077 是硬切，`Current` 的 160ms + 8px 位移太软，
  `Industrial` 的 120ms 仍带 2px 位移。
- 状态记号进出 80ms，位置变化 90ms，`ease-out`，**不用过冲**。
- 扫描带循环默认开、9 秒一条 1px；开启毛玻璃时关掉（模糊重绘远贵于动画）。
- 故障抖动只做「事件触发一次」，不做常驻循环——与 §3.5 一致，也是性能红线。

### 5.10 验收十问

1. 把信号黄全部去掉，结构与交互还成立吗？（红是本体，黄只是信号）
2. 全卡是否**零圆角**？切角是否只切 1–2 个角，而不是四角全切？
3. 青色是否只出现在「可点 / 链接 / 系统态」？有没有拿它当装饰？
4. 是否**没有**毛玻璃、没有渐变、没有大面积发光？
5. 扫描线是否 2px 周期、弱到「4 倍放大才看见」？有没有做成 CRT 电视？
6. 故障是否只在事件瞬间（≤200ms），而不是常驻循环？
7. 大写拉丁是否带 6–8% 字距？标签与数值之间是否有明显字号断层？
8. 7–9px 微字是否只当纹理，没有被当成信息读？
9. 读数是否等宽对齐、单位是否小一号？
10. 装饰能否一键关掉（关循环 / ReduceMotion）后界面仍然成立？

> 十条里任何一条答「否」，就还没做出 2077 味——尤其是第 2、3、5 条，是二创翻车的三处高发地。

### 5.11 版权与素材

- **只借风格规律**（配色方法、布局规律、几何语言），不搬素材：不带 CDPR Logo / 字标 / 图标贴图 /
  `.inkatlas` 图集 / UI 截图。
- **主题命名避开商标**：id 用 `cyberpunk`（通用类型词），显示名「赛博 · 铬」；不要在设置页写
  「Cyberpunk 2077」或仿制字标。
- **字体只有一条合法路线**：Rajdhani / Orbitron 均为 SIL OFL，可随软件分发（保留许可声明、
  不单独售卖、遵守保留字体名）；**不碰** Binnenland 的 Blender（商业字体）。
- 本项目 Apache-2.0；CDPR 粉丝政策要求非商业、标注非官方、不得纳入第三方产品——
  因此本主题是**风格致敬**，不含任何官方资产，也不以「2077」作为产品名。
- 若将来自托管 Rajdhani 子集，放 `assets/` 或 UiKit 字体资源，与现有 Lucide 字体同一条路，
  不破坏「零第三方依赖」。

---

## 6. 落地路线（按视觉收益排序）

| 阶段 | 视觉收益 | 内容 | 验收 |
|---|---|---|---|
| **M0** | 全局 | 本次交付：`docs/themes/cyberpunk.mptheme` + 本文 + 文档索引 | 设置页「主题」出现「赛博 · 铬」；导入无报错 |
| **M1** | 全局 | 登记外观包 `cyberpunk`（chrome 七开关，§5.5） | 选中后七项外形生效；`--screenshot-cards` 出图 |
| **M2** | 卡片 | 卡片最外圈轮廓改读令牌（§5.6 第 1 条） | 主题改 `border` 能改变最外圈颜色 |
| **M3** | 排版 | 字距令牌 + 标签/微字字号档位（逐字排版，成本中） | 大写标题 6–8% 字距可配 |
| **M4** | 局部 | 故障文字揭示（事件触发、≤200ms、逐字符偏移） | 目视 + 关掉后无残留 |
| **M5** | 局部 | 标题色差（2 遍绘制、可关） | 截图对比；常驻默认关 |
| **M6** | 全局 | 自托管 Rajdhani 子集（OFL） | 未安装字体的机器也出正确字形 |
| **M7** | 不做 | 整屏霓虹快捷键 UI、世界锚定图标、红黄闪烁告警 | — |

- M2–M5 改 `src/UiKit` / `src/Ui` / `src/Core`：插件无热重载，验证须整进程重启；
  每阶段收尾跑 `dotnet build -c Release`（0 警告 0 错误）→ `--selftest --isolated` → 对应 `--screenshot-*`。
- M6 的字体文件属资产，需单独确认许可文件随仓库分发（OFL 允许，但要带 LICENSE）。
- M7 一律不做：它们会破坏「常驻低干扰」的项目定位，也会撞上软件渲染的性能红线。

---

## 7. 参考资料

**官方**

- [Update 2.0 补丁说明](https://www.cyberpunk.net/en/news/49060/update-2-0) —— 任务日志 / 手机 / 技能树 / HUD 安全区原文
- [Patch 1.5 说明](https://www.cyberpunk.net/en/news/41435/patch-1-5-next-generation-update-list-of-changes) —— 地图过滤、UI 可读性
- [CDPR 无障碍功能清单](https://support.cdprojektred.com/en/cyberpunk/pc/gameplay/issue/1661/accessibility-features-1) —— 2.1 的五个 HUD 减法开关
- [GDC 2023 · User Interface in Cyberpunk 2077](https://www.gdcvault.com/play/1034167/User-Interface-in-Cyberpunk-2077) —— UI 技术架构（非美术）
- [官方粉丝内容政策](https://cdprojektred.com/en/fan-content) —— 非商业、标注非官方、不得纳入第三方产品

**拆解与分析**

- [Interface In Game · UX/UI Critique](https://interfaceingame.com/articles/cyberpunk-2077-ux-ui-critique/) —— 信息过载、红色单色地图（1.0 时期，须标注时点）
- [prototypr · HUD 分析](https://prototypr.io/post/a-ux-analysis-of-cyberpunk-2077s-hud) —— 四角版式、按需显隐
- [indienova ·《Cyberpunk 2077》UI 有话好好说](https://indienova.com/indie-game-development/cyberpunk-2077-ui-design/) —— 色彩颤动与 diegetic 三分法
- [Fonts In Use · Cyberpunk 2077](https://fontsinuse.com/uses/60926/cyberpunk-2077-video-game) —— Rajdhani / Orbitron / Blender 分工
- [HUDS+GUIS · 2019 早期 HUD](https://www.hudsandguis.com/home/2019/cyberpunk-2077) —— 宣传期与成品的差异

**技术佐证**

- [redmodding wiki · inkwidget](https://wiki.redmodding.org/cyberpunk-2077-modding/for-mod-creators-theory/files-and-what-they-do/file-formats/inkwidgets-a-custom-interface) —— 控件树 + 样式 + 图集
- [redmodding wiki · inkatlas](https://wiki.redmodding.org/cyberpunk-2077-modding/for-mod-creators-theory/files-and-what-they-do/file-formats/game-icons-the-inkatlas-file) —— 图标切片
- [OFL · Rajdhani](https://raw.githubusercontent.com/google/fonts/main/ofl/rajdhani/OFL.txt) · [OFL · Orbitron](https://raw.githubusercontent.com/google/fonts/main/ofl/orbitron/OFL.txt)

**本项目内**

- [`theme-system-主题系统.md`](theme-system-主题系统.md) —— 主题格式与「材质不属于外观」
- [`theme-motion-主题动效.md`](theme-motion-主题动效.md) —— 软渲染成本与动效档位
- [`ui-arknights-明日方舟界面.md`](ui-arknights-明日方舟界面.md) —— 同为「相机终端 / 铭牌」定位的对照案例
- [`themes/cyberpunk.mptheme`](../themes/cyberpunk.mptheme) —— 本次交付的主题
- [`src/Core/ThemeFile.cs`](../../src/Core/ThemeFile.cs) · [`src/Core/AppearanceCatalog.cs`](../../src/Core/AppearanceCatalog.cs) · [`src/Ui/CardFrame.cs`](../../src/Ui/CardFrame.cs)
