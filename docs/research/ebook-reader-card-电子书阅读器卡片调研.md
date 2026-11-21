# 电子书阅读器卡片：格式、解析与渲染可行性调研

> 目标：在 MirrorpondHUD 里新增一张「电子书阅读器」卡片，适配多种电子书格式，
> 仍然满足**生产代码零第三方 NuGet**（`AGENTS.md` §1）。
>
> **结论先行：原方案零 NuGet 即可全通；2026-11-20 评审后只对 EPUB 解析破例引入
> `VersOne.Epub`（Unlicense、352 KB、netstandard2.0 零传递依赖），其余能力仍零依赖。**
> 支持面按三档切：**P0 = EPUB 2/3 + TXT + CBZ**，
> **P1 = PDF + FB2**（PDF 借系统 WinRT `Windows.Data.Pdf` 渲染，零依赖），
> **P2 = MOBI/AZW/AZW3(KF8)**（成本 14–20 人日，单独排期），
> **明确放弃 = CBR/CB7/DjVu/KFX 与一切 DRM 书籍**。
> 阅读模式**翻页与滚动都做**，设置里切（见 §12 决策记录）。
>
> 真正的成本不在 ZIP/XML 解析，而在两处：**EPUB 的 XHTML/CSS 排版**（WPF 没有 HTML 引擎，
> 只能做"结构化降级渲染"）与**叠层窗口的渲染约束**（`AllowsTransparency` 分层窗口、
> 穿透态收不到鼠标）。建议的架构核心是一条：**以「章」为排版单元 + 固定版心 + 章内字符偏移存进度**，
> 而不是整本分页、也不是存页码。
>
> 本文只做调研与设计，不改 `src/**`。代码块是**示意签名**，不是最终实现。

## 1. 背景与约束

| 约束 | 证据 | 对本功能的影响 |
| --- | --- | --- |
| 零生产 NuGet（**已批准一条例外**） | `AGENTS.md` §1；2026-11-20 评审决策（§12） | 仅 EPUB 解析引入 `VersOne.Epub`；`PdfPig` / `SharpCompress` / `WebView2` 仍然不用 |
| TFM `net8.0-windows10.0.19041.0` | `Directory.Build.props:13` | **WinRT 投影可直接用**：`Windows.Data.Pdf`、`Windows.Storage` 免 NuGet（§5.3 实测） |
| 叠层是 `AllowsTransparency=true` 分层窗口 | `docs/architecture/cards-architecture-卡片架构.md:371` | `MediaElement`/`D3DImage` 这类合成路径不可用；文字走灰度抗锯齿；位图路径最稳 |
| 卡片默认点击穿透 | `docs/architecture/cards-architecture-卡片架构.md:410` | 穿透态收不到鼠标（含滚轮、hover），阅读交互必须显式进入「阅读态」 |
| 卡片是独立 DLL 插件，`apiVersion=2`，无热重载 | `AGENTS.md` §3、§6.4 | 阅读器做成 `src/Plugins/Reader/`；改完要重启进程才能看到效果 |
| 颜色/字号必须走令牌 | `AGENTS.md` §4 | 「纸质/夜间」不能自造色板，只能组合 `StyleSettings` 或走主题包 |
| 中文界面 / 注释 / 日志 | `AGENTS.md` §1 | 字体默认 `HudFont.Resolve`（`src/UiKit/HudFont.cs:31`），嵌入思源黑体 |
| x64 + ARM64 | `AGENTS.md` §1 | 系统 WinRT PDF 两端都支持；纯托管解析天然一致 |

补充两条**卡片契约**里已经现成、本功能直接复用的能力：

- 富内容卡：`IRichCardModule.CreateContent`（`src/Contracts/Cards/RichCard.cs:22`）返回任意 `FrameworkElement`，
  宿主负责塞进卡片窗口。
- 持久状态：`CardHost.StateDirectory` / `ReadState` / `WriteState`（`src/Contracts/Cards/CardHost.cs:18,21,24`），
  状态落在 `<settings.json 目录>\cards\<卡片 Id>\`，**不塞进 `settings.json`**——书库索引和阅读进度会把它撑爆。

## 2. 支持矩阵与优先级

| 格式 | 解析成本（手写） | 渲染路径 | 档位 | 关键原因 |
| --- | --- | --- | --- | --- |
| TXT | 1–2 人日 | FlowDocument | **P0** | 编码探测 + 分章正则，成本最低、覆盖最广 |
| EPUB 2 / 3 | 12–18 人日（自写）/ 2–3（包装 `VersOne.Epub`） | FlowDocument（降级） | **P0** | 规范完整、解析可借库；成本大头在 XHTML/CSS 降级 |
| CBZ | 0.5–1 人日 | `BitmapImage` 逐页 | **P0** | 就是 ZIP 图集；WPF 原生解 JPEG/PNG |
| PDF | 1–2 人日（不手写） | WinRT 渲染成位图 | **P1** | 系统 API 免费给：加载 + 逐页渲染 |
| FB2 / FB2.ZIP | 2–3 人日 | FlowDocument | **P1** | 单文件 XML + base64 图片，中文用户少但俄语书多 |
| MOBI / AZW | 8–12 人日 | FlowDocument | **P2** | PalmDOC 解压 80 行，但 MOBI7 方言 HTML 要单独归一 |
| AZW3 / KF8 | 追加 6–8 人日 | FlowDocument | **P2** | 双格式边界 + FDST 分片 + skeleton 拼接，整章丢失风险高 |
| Markdown / 单文件 HTML | 2 人日 | FlowDocument | **P2** | 清洗后复用 EPUB 管线 |
| CBR / CB7 | 不可行 | — | **放弃** | 零依赖下无 RAR/7z 解码器；提示用户转 CBZ |
| DjVu / KFX / UMD | 10+ 人日 / 无规范 | — | **放弃** | 投入产出比不成立 |

**PDF 为什么算「适配」却不算「手写」**：PDF 的内容流 + CMap + 字体子集 + 加密 + 对象流，
手写渲染不现实（`docs/research` 里同类结论也一致：只抽文本都要处理 ToUnicode 与 CID 字体）。
但 Windows 自带解码器：`Windows.Data.Pdf` 只需 1–2 人日接线，且 x64/ARM64 同一份代码。

## 3. 解析层设计

### 3.1 统一书籍模型（全部格式归一到一个渲染器）

渲染器只认「块」，不认 HTML；解析器负责把各家格式**降级**成块。这样新增一种格式 = 新增一个
`IBookSource`，渲染/分页/进度代码一行不改——和仓库里「新增一张卡 = 新增一个类」的取向一致。

```csharp
// 示意签名：解析层与渲染层的唯一接缝
public interface IBookSource : IDisposable
{
    BookMetadata Metadata { get; }                 // 标题 / 作者 / 语言 / 封面字节
    IReadOnlyList<BookChapterInfo> Chapters { get; } // 目录：标题 + 定位键（spine 序号或字符偏移）
    BookFlow OpenChapter(int index);                // 只解析一章，返回块序列
}

public sealed class BookFlow
{
    public IReadOnlyList<BookBlock> Blocks;  // Paragraph / Heading / Image / Quote / Code / Rule
    public int CharCount;                    // 本章纯文本长度，用于进度百分比
    public string Locator;                   // 章定位键：EPUB 用 CFI（可选），其余用 spine/偏移
}

public sealed class BookBlock
{
    public BookBlockKind Kind;
    public string Text;          // 已归一：换行、空白、全角半角
    public int Level;            // Heading 级别 / 列表缩进
    public byte[] ImageBytes;    // 延迟到渲染时再解码，避免整章图片进堆
    public string ImageAlt;
}
```

### 3.2 EPUB 2 / EPUB 3

**解析已定用 `VersOne.Epub`（§12 决策 D1），本节保留结构要点有两个用途**：出坏书时要能读进它的源码定位；
以及**降级渲染仍要自己走 OPF/spine 语义**（库给的是原始 HTML 片段，排版仍归我们）。

外壳的分工：

| 层 | 谁做 | 说明 |
| --- | --- | --- |
| ZIP/OCF、container.xml、OPF、spine、NCX/nav | `VersOne.Epub` | `EpubBook.ReadBookAsync` 后拿 `ReadingOrder`/`Navigation`/`Content`/`Cover` |
| encryption.xml 与 DRM 判定 | 我们 | 库不代做合规判断；非字体混淆条目一律拒 |
| 字体混淆（IDPF / Adobe） | 我们（若库未覆盖） | 40 行 XOR，见下 |
| XHTML → `BookBlock[]` 降级 | 我们 | 库只给 HTML 字符串 |

**容器到正文的六步**（1–4 由库完成，5–6 是我们的事；出坏书时按这六步对账，每步都要容错、不能崩）：

1. `ZipArchive` 打开，校验 `mimetype` 是第一个条目且 STORE 存储（规范要求；不满足时记 `Log.Debug` 后继续，不拒书）。
2. 读 `META-INF/container.xml` → 第一个 `rootfile@full-path`（**相对容器根目录**，不是相对 META-INF）。
3. 读 OPF：`metadata` 取 `dc:title/creator/language`；`manifest` 建 `id → href/media-type/properties`；
   `spine` 决定阅读顺序（`linear="no"` 的跳过）。
4. 目录：EPUB3 用 `properties="nav"` 的 nav.xhtml（`<nav epub:type="toc">`）；EPUB2 用 NCX；
   两者都没有时用 spine 标题兜底。
5. 逐章取 XHTML → 归一成 `BookBlock[]`：`h1–h6`→Heading、`p/div`→Paragraph、`blockquote`、
   `pre/code`、`img`（含 `srcset` 取第一项）、`ul/ol/li`→带缩进的 Paragraph、`table`→按行拼成文本、
   `ruby`→保留注音为括号、`hr`→Rule。其余元素丢掉正文、记 `Log.Debug`。
6. 加密检测：读 `META-INF/encryption.xml`；只有**字体混淆**两条算法 URI 属正常，其它一律判 DRM 并拒开。

**字体混淆必须实现**（否则正版书字体空白，用户看到的是一堆豆腐块）：

- IDPF：键 = `SHA1(去掉 U+0020/09/0D/0A 的 unique-identifier 的 UTF-8)`，与正文前 1040 字节做 20 字节循环 XOR；
- Adobe：UUID 的 16 字节与正文前 1024 字节 XOR；
- 靠 `encryption.xml` 的 Algorithm URI 区分：`http://www.idpf.org/2008/embedding` / `http://ns.adobe.com/pdf/enc#RC`。

约 40 行，收益是「书能正常显示」，不能省。

**XHTML 解析的坑**（这些都来自真实书，不是理论）：

- XHTML 必须良构：`&nbsp;` 这类 HTML 命名实体直接解析失败（只认 5 个 XML 实体 + 数字引用），
  预处理阶段先做实体替换；
- `epub:` 前缀可能没声明，但仍绑定 `http://www.idpf.org/2007/ops`；
- 自闭合语义差异（`<br/>` vs `<script/>`）、内联 SVG/MathML 要切命名空间；
- 固定版式（`rendition:layout=pre-paginated`）的书本质是「每页一张图/一个定宽版面」→ 走 CBZ 那条渲染通道。

**CFI 的定位**：CFI（`/6/4[id]!/4/2/1:3`，偶数步=元素、奇数步=字符数据块，`:` 偏移按 **UTF-16 code unit** 计）
是唯一跨阅读器可移植的锚点，但**自研 MVP 不需要它**：进度用「spine 序号 + 章内字符偏移」就够，
CFI 只在二期做「导出给 Readium/epub.js 互通」时生成。理由：CFI 的 ID 断言/文本断言必须容错（解析不到就丢弃），
完整实现与容错成本高于它带来的收益。

### 3.3 TXT

- 编码探测顺序：`BOM` → **严格 UTF-8 校验**（遇非法序列即否）→ `GB18030` 兜底（GBK/GB2312 是其子集）→ 再试 `UTF-16LE/BE`。
  必须 `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`，否则 `GetEncoding(936)` 直接抛
  `NotSupportedException`（§5.2 已实测：.NET 8 共享框架自带该程序集，**不算 NuGet 依赖**）。
- 分章正则族：`第[一二三四五六七八九十百千0-9]+[章节卷回篇]`、`Chapter\s+\d+`、`^\s*\d{1,4}[、.．]`，
  用「行首 + 行长上限」过滤误命中；一章都没有时整本算一章。
- 超大文件（>20MB）流式分块解码，索引只存章节起始偏移，不把全文读进 `string`。

### 3.4 CBZ / CBR

- CBZ = ZIP 图集：`ZipArchive` 条目按**自然排序**（`1.jpg, 10.jpg, 2.jpg` 必须补零比较），
  `ComicInfo.xml` 存在时取标题/页数提示，不存在就按文件排序。
- 逐页按需解码（`BitmapImage` + `DecodePixelWidth`），不整本解压。
- **CBR/CB7 不做**：Windows 11 起资源管理器原生支持 RAR/7z，但那是 Explorer 的归档处理器，
  **没有公开 API**；`Windows.Storage.Compression` 只覆盖 Deflate/Xpress。检测到就提示「请转为 CBZ」。
- CBZ 里的 webp 页 WPF **解不开**（`BitmapDecoder` 只覆盖 JPEG/PNG/GIF/BMP/TIFF）→ 转成「此页格式不支持」占位 + `Log.Warn`，
  不静默空白。

### 3.5 FB2

单文件 XML：`description`（`title-info`）+ 一个或多个 `body` + `<binary id="…">`（base64 图片）。
`XDocument` 足够；注意俄语书大量 `windows-1251`（同样靠 CodePages 注册）、base64 带换行、`<binary>` 极大要流式解码。

### 3.6 PDF（借系统 API，不手写）

```csharp
// 示意签名：WinRT 投影，零 NuGet
PdfDocument doc = await PdfDocument.LoadFromFileAsync(file);            // 或 LoadFromStreamAsync(IRandomAccessStream)
using PdfPage page = doc.GetPage(index);                                // 页码从 0 开始
await page.RenderToStreamAsync(stream, new PdfPageRenderOptions { DestinationWidth = 1240 });
```

- `PdfPage` 只暴露 `Dimensions/Index/PreferredZoom/Rotation/Size` 与 `Prepare/RenderToStream`，
  **没有文本层**：不能搜索、不能选中复制、不能按段落朗读。这是「用系统 API」的代价，文档里要写死。
- 进度只能按页；加密 PDF 用 `LoadFromFileAsync(file, password)`（密码从设置读，走 `SecretStore` 存）。
- 渲染必须异步 + 限并发：首帧 300ms 级（§5.3），一次只渲染前后 1–3 页，LRU 缓存 `WriteableBitmap`。

### 3.7 MOBI / AZW / AZW3（为什么排 P2）

- PDB 容器（78 字节头 + 记录表）→ record0 的 PalmDOC 头（压缩 1/2，record 4096）→ `MOBI` 头（编码 1252/65001、EXTH flags）
  → EXTH（100 作者 / 121 KF8 边界 / 201 封面）。
- PalmDOC 是 LZ77 变体（11 位距离 + 3 位长度），约 80 行能解压；1/2 号压缩覆盖绝大多数老书，
  17480（HUFF/CDIC）是独立子工程，可后置。
- 真坑：每条记录尾部的 multibyte overlap 与 extra data flag 不剥离会**正文首尾乱码**（难查）；
  KF8 的 FDST 分片 + skeleton 拼接顺序错会**整章丢失**。
- 结论：如果用户书库以 Kindle 购买书为主，先确认这些书**有没有 DRM**——有 DRM 的 AZW/KFX 一律打不开，
  做了解析器也是白做。这是排序 P2 的真正理由，不是难度。

### 3.8 相关库的许可与取舍

调研过的主流库，除 EPUB 解析外都有"不能进生产"的理由：

| 库 | 用途 | 许可 | 结论 |
| --- | --- | --- | --- |
| VersOne.Epub 3.3.6 | EPUB 解析 | **Unlicense**（无传染） | **已批准引入**（§12-D1）：352.13 KB、纯托管、netstandard2.0 零传递依赖、2026-03 仍在维护 |
| PdfPig 0.1.16 | PDF 解析（不渲染） | Apache-2.0 | 只能抽文本/结构，渲染仍要系统 API；不做 |
| PDFsharp | PDF 生成 | **6.5 起 AGPL-3.0**（≤6.2.4 才是 MIT） | 不可用（AGPL 传染） |
| iText7 / MuPDF | PDF 全套 | AGPL 或商业 | 不可用 |
| Docnet.Core | PDF→位图 | MIT | 只是 PDFium 的 P/Invoke 壳，打包 17 MB 原生库、2023 停更、ARM64 要自备 dll；不可用 |
| SixLabors.ImageSharp | 图像 | Six Labors Split License | 非纯 OSS，闭源桌面工具属付费档；不可用 |
| SkiaSharp | 光栅化 | MIT | 依赖原生 dll，破坏"单文件便携 + ARM64"；不可用 |
| SharpCompress 0.50 | ZIP/RAR/7z | MIT | 纯 C#，零依赖下唯一能读 RAR 的路；但 CBR 本就不做，只读思路 |
| Microsoft.Web.WebView2 | HTML 渲染 | MS 专有 | 是 NuGet；且 HwndHost 在分层窗口有 airspace + 不支持透明；排除 |

结论：**"零依赖"只挡住 RAR/7z、图像 WebP 与 HTML/CSS 排版**——三者都有明确降级方案；
唯一被评审接受的破例是 EPUB 解析，因为它把 P0 关键路径从 12–18 人日压到 2–3 人日，
且许可无传染、零传递依赖、纯托管，随时可以退回"按它源码重写"。

### 3.9 放弃清单与法务边界

- 放弃：CBR/CB7（无解码器）、DjVu（JB2/IW44，10+ 人日）、KFX（无公开规范 + 强 DRM）、UMD（无权威文档）。
- **DRM 一律识别即拒，不做任何解密尝试**：EPUB 的 `encryption.xml` 非字体混淆条目、MOBI 的 encryption type 1/2、
  KFX、以及微信读书/京东/当当等私有加密格式。中国《著作权法》第 49 条禁止故意避开技术措施，没有「个人使用」豁免；
  美国 DMCA 1201 的豁免是三年一续的窄类目，不覆盖普通购书解密。
- 用户可见文案：「本卡片仅支持无 DRM 的 EPUB/PDF/TXT/CBZ；检测到加密书籍不会解密，请用官方阅读器打开。」
  ——措辞不要出现「解密失败」这种引导性表述。

## 4. 渲染与排版（核心决策）

### 4.1 窗口事实决定了可选路径

仓库文档记录：叠层用 `WS_EX_LAYERED` + `AllowsTransparency=true`，`MediaElement` 的视频会被整块丢弃，
所以视频单独开子窗口（`docs/architecture/cards-architecture-卡片架构.md:371-373`）。对阅读器卡片的直接推论：

| 事实 | 后果 |
| --- | --- |
| 分层窗口 + 逐像素 alpha | 文字走灰度抗锯齿（ClearType 失效），14px 以下小字发虚 → 正文字号下限 14–15 |
| 不能用 `D3DImage` | PDF/漫画一律 `WriteableBitmap` 或 `BitmapImage`，不做 D3D 上屏 |
| 穿透态收不到 `WM_MOUSEMOVE` / 滚轮 | 滚动阅读、hover 翻页在穿透态全部不可用；只能热键翻页 |
| `WS_EX_NOACTIVATE` 下收不到键盘 | 阅读态要临时激活窗口，或在穿透态用全局热键 |
| 版心一变就重排 | 必须「固定版心 + 窗口只裁切」，否则每拖一次窗口就全量重排 |

> 叠层到底走软件还是硬件合成，在 .NET 版本之间有差异（仓库文档按「软件渲染」处理）。
> 本方案**不依赖**这个判断，只依赖两条确定事实：`D3DImage`/`MediaElement` 在分层窗口不可用；
> WPF 检测到绘制缓冲可能透明时会**关闭 ClearType**（[ClearTypeHint 文档](https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.renderoptions.cleartypehint)）。

### 4.2 路径对比

| 路径 | 排版能力 | 透明叠层 | 成本 | 结论 |
| --- | --- | --- | --- | --- |
| **FlowDocument + DocumentPaginator** | 中文断行、两端对齐、多列、图、选择复制；无标点挤压/避头尾 | 好 | 8–12 人日 | **选它**（正文 + 分页） |
| `FlowDocumentScrollViewer` 滚动 | 同上，无真分页 | 好 | 3–5 人日 | 作为「滚动模式」备选，但整章一次性布局 |
| `TextBlock` + `ScrollViewer` | 无分页、无选择 | 好 | 2–3 人日 | 只用于纯展示的极简场景 |
| 自绘 `GlyphRun`/`TextFormatter` | 挤压、避头尾、竖排、OpenType 全可得 | 好 | 40–60 人日 | **不做**（中文规则回归无穷） |
| WebView2 | CSS 最强，EPUB 直出 | **差**：HwndHost airspace + 不支持透明 | 10–15 人日 | **排除**（还破零依赖） |
| WinRT `RichEditBox` | RTF 强、无分页 | 不可用：XAML 岛 = 子 HWND | 做不成 | 排除 |

### 4.3 按章簿册 + 固定版心（本设计的关键）

**不整本分页**。实测（§5.1）：10 万字整本分页 663ms（600 宽）/ 576ms（900×1200、420 列宽，外部实测同量级），
30 万字 1284ms——这是同步阻塞 UI，做不得。而**按章**是 2,000 / 4,000 / 8,000 字 → 10.0 / 18.2 / 37.9ms，
一章一页级排版可以在 UI 线程做完，也可以「当前章即时 + 下一章空闲预分页」。

```csharp
// 示意签名：章级簿册
sealed class ChapterBook
{
    readonly IBookSource _source;
    readonly Dictionary<int, ChapterPages> _cache = new(); // 只保当前章 ±1

    public ChapterPages Get(int index, PageLayout layout); // 命中缓存直接返回；否则建 FlowDocument + 分页
}

sealed class ChapterPages
{
    public FlowDocument Document;
    public DocumentPaginator Paginator;
    public IReadOnlyList<int> PageStartOffsets; // pageIndex → 章内字符偏移，进度与跳转都靠它
    public PageLayout Layout;                   // 版心宽/字号/行高/字体，是缓存键的一部分
}
```

- **固定版心**：内容区宽度取卡片内容宽的「设计宽度」（例如 420 DIP），窗口变宽时只露出画布外更多区域，
  **不重排**。这样窗口 resize、DPI 变化、滚动条出现都不会让分页结果失效——一条决策省掉整类 bug。
- 版心变化（用户改字号/字体/行距）才重排：清缓存 + 当前章重排（≈20ms），并保留 `charOffset` 再映射回页码。
- 缓存键 = `(版心宽, 字号, 行高, 字体, 章文本哈希)`。
- **`PageCount` 陷阱**：`DocumentPaginator.PageCount` 在未分页时返回 `0` 且 `IsPageCountValid=false`，
  必须先 `ComputePageCount()`（或等 `PaginationCompleted`），否则首帧是空白页。

### 4.4 滚动模式（与翻页共用同一章文档）

**决策 D3：翻页与滚动都做，设置里切。** 两种模式共用同一个 `ChapterBook`，只换宿主控件，解析层零改动：

| 模式 | 宿主 | 优点 | 代价 |
| --- | --- | --- | --- |
| 翻页（默认） | `PageContent` + `GetPage(i)` | 位置稳定、穿透态可用（热键翻页）、小卡片上更像"书" | 需要分页缓存；改字号要重排当前章 |
| 滚动 | `FlowDocumentScrollViewer` + 当前章 `Document` | 长文阅读自然、不需要预分页 | **穿透态不可用**（收不到滚轮）→ 必须在阅读态；整章一次性布局 |

实现要点：

- 滚动模式仍然**按章加载**，不用整本 `FlowDocumentScrollViewer`——否则打开 30 万字的书要一次布局到底。
- 滚动位置换算成进度：读 `ScrollViewer.VerticalOffset / ScrollableHeight × 章字数` 后与章首 `charOffset` 相加，
  **不存滚动像素**（窗口尺寸一变就失真）。
- 切模式时用 `charOffset` 对齐：翻页 → 滚动 = `ScrollToCharOffset`；滚动 → 翻页 = 二分查页。
  这条"两种模式用同一个定位键"是 §4.5 进度模型成立的直接理由。

### 4.5 进度模型：不存页码

- 存：`(bookId, spineIndex, charOffsetInChapter, progression)`，`progression` 是全书百分比（用于书库展示）。
- **不存页码**：页码随字号/版心变，存了必然错位。
- 载入：`spineIndex` 定位章 → 章内按 `charOffset` 二分查 `PageStartOffsets` 得页码 → 跳到该页。
- 书签/批注同构：`(bookId, spineIndex, charOffset, quote, note, createdAt)`，二期做批注。
- CFI 只在二期「导出互通」时生成，不当主键。

### 4.6 中文排版

- WPF 的 `Typography` 只有 `EastAsianWidths/EastAsianLanguage/EastAsianExpertForms`，**没有 `halt/vhal/palt`**
  → **标点挤压不可得**；避头尾规则 WPF 排版器不完全暴露，需要时自己做文本预处理（插 `WordJoiner` / 调断点），
  一期不做，只在文档里标注为已知限制。
- 两端对齐用 `TextAlignment=Justify` + `IsOptimalParagraphEnabled`（中文开启会变慢，实测再定）。
- 行高、首行缩进、段间距走阅读器自己的排版参数（不是 `StyleSettings` 的 `LineHeight`，那个是卡片文字用的）；
  字号/颜色仍然走 `StyleSettings`，`HudFont.Resolve` 解析字体名。
- **EPUB 内嵌字体**：`FontFamily` 只吃 pack URI 相对形式（`new FontFamily(new Uri("pack://application:,,,/"), "./#Name")`）；
  运行时字体两条路：解包到临时目录 + `Fonts.GetFontFamilies(dir)`，或内存 `Package`+`PackageStore` 造 URI。
  绝对 `pack:` URI 非法、`http` 字体禁止。二期做，一期回退 `HudFont.Default` 并提示「本书字体不受支持」。
- 竖排（`writing-mode: vertical-rl`）WPF 无原生支持 → **明确不支持**，遇到时按横排降级并提示。

### 4.7 图片、封面与位图缓存

- 章节内图片：`BitmapImage` + `DecodePixelWidth = 显示宽 × 1.25` + `CacheOption=OnLoad`，避免整章图片同时解码。
- 封面：**缓存成 PNG**（WPF 原生可解；webp 不解），宽 320、落在状态目录 `covers/<sha1>.png`，LRU 200MB。
- PDF 页：`WriteableBitmap` 或 `BitmapImage`，LRU 前后 3 页；**跨线程注意** `WriteableBitmap` 必须在创建线程写，
  后台渲染完回 `Dispatcher` 一次 `WritePixels`。

## 5. 实测数据（本机 .NET 8 / x64，2026-11-20）

### 5.1 FlowDocument 分页

| 条件 | 页数 | 耗时 |
| --- | --- | --- |
| 10 万字、版宽 600、字号 14、行高 26 | 76 | **663 ms** |
| 10 万字、版宽 900 | 33 | **267 ms** |
| 单章 2,000 字 | 2 | 10.0 ms |
| 单章 4,000 字 | 4 | 18.2 ms |
| 单章 8,000 字 | 7 | 37.9 ms |
| 外部交叉验证：10 万字、900×1200、列宽 420、17px/行高 30 | 50 | 576 ms |
| 外部交叉验证：30 万字（同上） | 148 | 1284 ms |

内存（外部实测）：纯文本树约 +0.8MB，分页后托管堆 +1.3MB；进程工作集首本 +45MB（WPF/字体初始化）、次本 +12MB。
**「10 万字 FlowDocument 吃几百 MB」是讹传**，膨胀来自「成千上万 `Run`/`Paragraph` 对象 + 长期持有页面视觉」。

### 5.2 编码

- `Encoding.GetEncoding(936)` 未注册时抛 `NotSupportedException`；
  注册 `CodePagesEncodingProvider.Instance` 后 `gb2312` / `gb18030` 均可用，**无需安装任何包**——
  `System.Text.Encoding.CodePages.dll` 在 `shared\Microsoft.NETCore.App\8.0.3x\` 与参考程序集里都存在。

### 5.3 WinRT PDF（零依赖）

| 项目 | 结果 |
| --- | --- |
| 首次 `LoadFromFileAsync`（单页 PDF） | 60 ms |
| `GetPage(0)` + `RenderToStreamAsync(DestinationWidth=1240)` | 326 ms（含渲染器预热） |
| 输出 | PNG 19,559 字节，头部正确 |
| 同进程二次加载 | 1 ms |

结论：**`Windows.Data.Pdf` 在现有 TFM 下编译即用，不需要 NuGet、不需要 P/Invoke**——
这是本方案能「零依赖支持 PDF」的唯一支点。

## 6. 卡片落点（文件级）

### 6.1 新增插件工程 `src/Plugins/Reader/`

| 文件 | 职责 |
| --- | --- |
| `MirrorpondHUD.Cards.Reader.csproj` | 引用 Contracts（必须）+ UiKit（可选）；`manifest.json` 的 `apiVersion=2` |
| `ReaderCard.cs` | `RichCardModuleBase` + `ICardSettingsModule` + `ICardEditorSection` + `ICardHotkeySource/Target` + `ICardDropTarget` |
| `ReaderSettings.cs` | `Extras` DTO：字号/行距/边距/阅读模式/每页字符上限/书库根目录/是否记进度；带 `Normalize` 夹紧 |
| `ReaderView.xaml(.cs)` | 卡片内容：标题行 + 正文宿主 + 底部进度条（`CardProgressBar`）+ 空态/错误态 |
| `Books/IBookSource.cs` | §3.1 的接缝 |
| `Books/EpubBookSource.cs` | 包装 `VersOne.Epub`：阅读顺序/目录/封面 + XHTML→Block 降级 + 加密检测 |
| `Books/TxtBookSource.cs` | 编码探测 + 分章 |
| `Books/CbzBookSource.cs` | ZIP 图集 |
| `Books/Fb2BookSource.cs` | FB2（P1） |
| `Books/PdfBookSource.cs` | WinRT PDF（P1） |
| `Books/BookLibrary.cs` | 书库索引：扫描、封面、失效 |
| `Books/ReadingProgress.cs` | spine + charOffset 读写 |
| `Books/CoverCache.cs` | 封面 PNG 缓存 + LRU |

### 6.2 UiKit 新增控件

`src/UiKit/Reader/CardReaderView.cs`：把「分页宿主 + 翻页 + 滚动 + 章切换」做成可复用控件
（`ApplyStyle` 跟随令牌），**按 `AGENTS.md` §4.1 同步登记到 `docs/guides/ui-control-catalog-UiKit控件速查表.md`**。
正文页显示用 `PageContent`（承载 `DocumentPage.Visual`），翻页时换 `PageContent.Child`，不做位图快照——
位图快照会在浅色主题下发虚，也与「不做 D3D」一致。

### 6.3 契约缺口：穿透态与交互态的切换

`NeedsMouseInput` 是**模块级静态属性**（`src/Contracts/Cards/RichCard.cs:19`），宿主在**建立/重建富内容**时读一次
（`src/Ui/OverlayController.cs:320,353`）。阅读器卡片需要两种态：

- **展示态**（默认，穿透）：只显示当前页，热键翻页，不挡桌面；
- **阅读态**（临时）：可滚轮、可选中复制、可点书签，此时才关穿透。

两种做法：

1. 读设置 + 重建卡片（`NeedsMouseInput` 从静态字段读）→ 能跑但**同种多卡互相干扰**，且重建会丢滚动位置；
2. **推荐**：新增一个**可选接口**由内容控件实现（不是模块），宿主在重建与「请求刷新输入态」时读取，
   旧卡片不实现则回退到 `NeedsMouseInput`。属于**附加式**契约变化，不改已有成员，`contractsVersion` 可不升，
   但必须在插件指南里登记。

```csharp
// 示意签名：内容控件可以随时改变自己的鼠标策略
public interface ICardInputPolicy
{
    bool WantsMouseInput { get; }   // 阅读态 = true，展示态 = false
    event Action InputPolicyChanged;
}
```

### 6.4 热键、拖放与入口

- 热键动作（`ICardHotkeySource`）：`reader.next-page` / `reader.prev-page` / `reader.toggle-mode` / `reader.bookmark` /
  `reader.next-book`。热键是可选的（`ReadOnly` 默认空），与媒体卡同一套设置页分组。
- 拖放（`ICardDropTarget`）：拖入 `*.epub|*.txt|*.cbz|*.fb2|*.pdf` → 入库 + 直接打开；锁定（穿透）态收不到拖放，
  与文件中转站语义一致。
- 设置窗入口：书库列表（`CardTable`）+「选择文件夹」+ 每本的「打开/移除」。

## 7. 数据与持久化

状态全部走 `context.Host.StateDirectory`（`<settings.json 目录>\cards\<卡片 Id>\`），JSON 只反射字段（仓库 `Json` 约束）。

```jsonc
// books.json：书库索引（只存元数据，不存正文）
{
  "version": 1,
  "roots": ["D:\\Books"],
  "books": [
    { "id": "3f2a…", "path": "D:\\Books\\三体.epub", "format": "epub",
      "title": "三体", "creator": "刘慈欣", "language": "zh",
      "size": 1843200, "mtime": "2026-11-20T10:00:00", "chapterCount": 36,
      "cover": "covers/3f2a….png", "status": "ok" }
  ]
}

// progress.json：阅读进度（每本一条）
{ "version": 1, "lastBookId": "3f2a…",
  "items": [ { "bookId": "3f2a…", "spine": 3, "charOffset": 1204,
               "progression": 0.42, "updatedAt": "2026-11-20T19:00:00" } ] }
```

- 写入走 `Host.WriteState`（与 `CardStateStore` 同一套原子写：临时文件 → `File.Replace` → 回退 Copy+Move）。
- 失效处理：`stat` 失败标 `status="missing"`，**不删条目**，给「重新定位」；静默删条目是最伤信任的做法。
- 增量扫描：按「目录 mtime + 文件 size/mtime」比对，不全量重读 OPF。
- 查重：先按 `size` 分组，再比首尾 64KB 哈希，全等才全量哈希。

## 8. 性能预算与验收

| 指标 | 预算 | 依据 |
| --- | --- | --- |
| 打开 10MB EPUB 到首屏 | ≤ 400 ms | 后台解析 OPF + 首章，先渲染标题与第一章 |
| 翻页（已分页章） | ≤ 60 ms | 单页视觉构建 6–11 ms |
| 换章 | ≤ 150 ms | 章分页 18 ms + 布局 |
| PDF 单页首渲染 | ≤ 500 ms | 实测 326 ms（含预热） |
| PDF 翻页（缓存命中） | ≤ 5 ms | 位图复用 |
| 常驻内存增量 | ≤ 150 MB | 首本 +45MB 初始化，之后每本 +12MB |

验收门禁（按 `AGENTS.md` §2、§7）：

- `dotnet build -c Release` 0 警告 0 错误；
- `--selftest --isolated` 退出码 0，**新增「电子书解析」领域**：内嵌最小 EPUB/TXT/CBZ 字节流，
  断言 OPF 解析、编码探测、分章偏移、进度回环、加密书拒绝；
- `tests/MirrorpondHUD.Tests` 纯逻辑单测覆盖：编码探测顺序、分章正则、`charOffset ↔ 页码` 映射、
  `books.json`/`progress.json` 的版本迁移与损坏恢复；
- UI 自查：`--screenshot-cards` 出一张阅读卡截图（正文 + 进度条 + 空态）；
- **插件依赖加载冒烟**（R9 的验证，必须最先做）：造一张引用 `VersOne.Epub` 的空卡，确认
  `bin\Release\plugins\reader\` 里同时有 `VersOne.Epub.dll` 与 `*.deps.json`，且 `--selftest --isolated`
  能真的解析一本内嵌 EPUB——影子复制 + `AssemblyDependencyResolver` 这套只在运行时才暴露问题。

## 9. 分期

| 期 | 内容 | 人日 |
| --- | --- | --- |
| **M1** | TXT + EPUB（`VersOne.Epub` + 降级渲染）+ 按章分页 + **翻页/滚动双模式** + 进度 + 热键翻页 + 拖放 + 书库索引/封面 + 错误与空态 | 10–14 |
| **M2** | PDF（WinRT）+ CBZ + FB2 + 阅读态/滚动模式 + 内嵌字体 + 书签 | 10–14 |
| **M3** | MOBI/AZW3、CFI 导入导出、TTS（WinRT `Windows.Media.SpeechSynthesis` 或 SAPI COM，均零依赖）、本地词典 | 15–25 |

M1 内部建议顺序：依赖加载冒烟（R9）→ TXT → 书库/进度骨架 → EPUB 接线 → 分页宿主 → 滚动模式 → UiKit 控件与速查表登记。
**先用 TXT 打通「解析 → 分页 → 进度 → 渲染」全链路**，EPUB 只是换一个 `IBookSource`，风险被隔离在解析层。

## 10. 风险与已知失败模式

| 编号 | 风险 | 处理 |
| --- | --- | --- |
| R1 | EPUB 降级渲染错版（长尾书） | 设置里给「简化渲染」开关；采样若干真实书做回归 |
| R2 | 未调 `ComputePageCount` → 首帧空白 | 单测断言 `IsPageCountValid` |
| R3 | 窗口 resize 触发全量重排 | 固定版心 + 只裁切（§4.3） |
| R4 | 穿透/交互两态切换（契约缺口） | §6.3 的附加式接口 |
| R5 | 分层窗口小字发虚 | 正文字号下限 14–15；`RenderOptions.ClearTypeHint` 只在纯色底上开 |
| R6 | PDF 首渲染 300ms、句柄泄漏 | 异步 + LRU + `SafeRelease` 纪律 |
| R7 | 整章 `Run` 对象过多 → GC 抖动 | 合并相邻同一样式 `Run`；单章上限 8,000 字 |
| R8 | DRM 书被当成「解析失败」 | 单独分支 + 明确文案（§3.9） |
| R9 | **第三方依赖在插件加载期解析失败** | 插件 ALC 用 `AssemblyDependencyResolver` + **整目录影子复制**（`src/Cards/CardPluginLoader.cs:601-614,744`），只要 `VersOne.Epub.dll` 与 `.deps.json` 随插件输出一起落地就能解析；M1 第一步先做加载冒烟（§8） |
| R10 | 新增内置卡漏同步 | 必须同改 `src/SelfTest.cs:2081` 的 `BuiltinKinds`（唯一清单）、`tools/write-manifests.ps1`、`docs/README.md` 与卡片文档；漏了会「假绿」 |
| R11 | `VersOne.Epub` 给的是原始 XHTML，脏书仍要自己清洗 | 降级渲染层自带容错（实体替换、未知标签丢弃），不依赖库的解析宽容度 |

## 11. 参考与证据

- EPUB 3.3（W3C REC，2026-01-13）：<https://www.w3.org/TR/epub-33/>
- OCF ZIP 字节级要求：<https://www.w3.org/publishing/epub32/epub-ocf.html#sec-container-zip>
- EPUB CFI 1.1：<https://idpf.org/epub/linking/cfi/epub-cfi.html>
- MOBI 头/EXTH 字段表：<https://wiki.mobileread.com/wiki/MOBI>
- KF8 双格式与 FDST：<https://wiki.mobileread.com/wiki/KF8>
- `Windows.Data.Pdf.PdfPage`：<https://learn.microsoft.com/en-us/uwp/api/windows.data.pdf.pdfpage>
- `DocumentPaginator.PageCount` 语义：<https://learn.microsoft.com/en-us/dotnet/api/system.windows.documents.documentpaginator.pagecount>
- WPF 文本性能（FlowDocument 开销）：<https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-text>
- `CodePagesEncodingProvider`：<https://learn.microsoft.com/en-us/dotnet/api/system.text.codepagesencodingprovider>
- WPF 字体打包（pack URI 约束）：<https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/packaging-fonts-with-applications>
- W3C 中文排版需求（clreq）：<https://www.w3.org/TR/clreq/>
- Readium 定位模型（CFI + progression）：<https://readium.org/architecture/models/locators/>
- 仓库内证据：`Directory.Build.props:13`、`src/Contracts/Cards/RichCard.cs:19`、
  `src/Contracts/Cards/CardHost.cs:18-24`、`src/Ui/OverlayController.cs:320,353`、
  `docs/architecture/cards-architecture-卡片架构.md:371`。

> 说明：第 5 节数据是本机实测，外部交叉验证数据来自并行检索；格式与库的许可结论以各仓库 LICENSE 为准。

## 12. 决策记录（2026-11-20）

| 编号 | 决策 | 理由 | 后果 |
| --- | --- | --- | --- |
| **D1** | EPUB 解析引入 `VersOne.Epub` 3.3.6 | Unlicense 无传染、纯托管、netstandard2.0 零传递依赖、352 KB；把 P0 关键路径从 12–18 人日压到 2–3 人日；随时可退回自写 | 破了 `AGENTS.md` §1 的零依赖；插件加载器要多解析一个依赖（R9）；渲染降级仍自己写 |
| **D2** | 格式按三档推进：P0（TXT/EPUB/CBZ）→ P1（PDF/FB2）→ P2（MOBI/AZW3） | 先打通全链路再扩格式，把长尾风险关在解析层 | 首发不含 Kindle 书与漫画 CBR，需在空态与文档里说清楚 |
| **D3** | 翻页与滚动都做，设置里切 | 常驻小卡片适合翻页，长文阅读适合滚动；两者共用 `charOffset` 定位，增量成本可控 | M1 多 3–5 人日；滚动模式必须进阅读态（穿透态收不到滚轮） |

**待同步项**：`AGENTS.md` §1「零第三方依赖」需要补上 D1 这一条例外（注明库名、版本、许可证、用途与退出条件）。
本文落盘时没有改 `AGENTS.md`——该文件当前存在未提交改动，避免和正在进行的工作冲突；实现落地前补这一句。
