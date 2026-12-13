# MirrorpondHUD 文档索引

> 本目录只放文档。文件名统一为 `<英文标识>-<中文标题>.md`：英文在前便于检索与排序，中文在后便于直接阅读；日期或版本号作为前缀放在最前（如 `2026-11-14-…`、`2.44.2-…`）。
> 目录名用英文、按职能划分；正文、注释、日志一律简体中文。**改文档必须同步本索引**（AGENTS §8）。
> 文件名里不要出现 `#` `?` `%` 这类 URL 保留字符（`C#` 写作 `CSharp`），否则 Markdown 链接会被截断。
> 设置窗「关于」页（顶层导航）里的「设置项说明」入口直接打开本索引：文档先在这里登记，用户从界面上才能查到。

## 目录约定

| 目录 | 放什么 |
| --- | --- |
| `architecture/` | 卡片架构、运行时扩展、卡片级功能设计 |
| `design/` | 视觉与主题规范：主题系统 / 动效 / 外观前置，以及 UI 调研与规范 |
| `implementation/` | 已落地里程碑的实现记录（终末地 M1–M8） |
| `research/` | 可行性调研、性能基线、源码审计 |
| `guides/` | 面向开发者的操作指南（插件、UiKit 控件） |
| `planning/` | 计划（`plans/`）与方法规格（`specs/`） |
| `archive/` | 历史归档：评审报告按 `reviews/<年份>/`，被取代或停更的文档直接放根下 |
| `assets/` | 文档与 README 引用的截图 |
| `themes/` | 内置主题源文件；`*.mptheme` 由构建内嵌，**文件名即主题 id，不要改名** |

新增文档：先判断类别 → 按命名规则建文件 → 在对应小节补一行链接。被新文档取代的旧文档移入 `archive/` 并在索引标注「已过时」，不直接删除。

## 架构与扩展

- [卡片架构](architecture/cards-architecture-卡片架构.md)
- [运行时卡片扩展](architecture/runtime-card-extensions-运行时卡片扩展.md)
- [文件中转站设计](architecture/file-transfer-station-文件中转站设计.md)

## 主题与视觉

- [设置页通用设计语言](design/settings-page-design-language-设置页通用设计语言.md)
- [主题系统](design/theme-system-主题系统.md)
- [主题动效](design/theme-motion-主题动效.md)
- [动效盘点](design/motion-audit-动效盘点.md)
- [外观重写前置](design/theme-rewrite-prerequisites-外观重写前置.md)
- [外观包三层 Schema](design/appearance-pack-外观包三层Schema.md)
- [布局模型](design/layout-model-布局模型.md)
- [自由布局数据模型](design/free-layout-自由布局数据模型.md)
- [终末地工业界面（视觉规范）](design/ui-endfield-终末地工业界面.md)
- [终末地动效](design/ui-endfield-motion-终末地动效.md)
- [终末地武陵风格](design/ui-endfield-wuling-终末地武陵界面.md)
- [终末地集成工业（AIC）界面](design/ui-endfield-aic-终末地集成工业界面.md)
- [明日方舟界面](design/ui-arknights-明日方舟界面.md)
- [赛博朋克 2077 界面](design/ui-cyberpunk-赛博朋克2077界面.md)
- [液态玻璃（Liquid Glass）](design/ui-liquid-glass-液态玻璃.md)
- [安装器设计](design/installer-安装器设计.md)
- [界面字符串资源方案（i18n）](design/i18n-界面字符串资源方案.md)

## 落地记录

- [终末地 M1–M6（2.30.0）](implementation/endfield-m1-m6-终末地落地M1-M6.md)
- [终末地 M7 / M8（2.31.0）](implementation/endfield-m7-m8-终末地落地M7-M8.md)
- [终末地 M2–M8（2.35–2.36）](implementation/endfield-m2-m8-终末地落地M2-M8.md)

## 调研与基线

- [歌词获取方案](research/lyrics-research-歌词获取方案.md)
- [微信与 QQ 消息获取方式](research/wechat-qq-message-notification-微信与QQ消息获取方式.md)
- [森空岛账号数据](research/arknights-account-明日方舟账号数据.md)
- [米哈游账号数据（原神/星铁/绝区零）](research/mihoyo-account-米哈游账号数据.md)
- [鸣潮账号数据（库洛）](research/kuro-account-鸣潮账号数据.md)
- [三角洲行动账号数据（腾讯）](research/tencent-account-三角洲账号数据.md)
- [账号凭据获取路径](research/account-acquisition-账号凭据获取路径.md)
- [浏览器账号绑定](research/browser-account-binding-浏览器账号绑定.md)
- [B 站字幕与歌词](research/bilibili-subtitle-lyrics-B站字幕与歌词.md)
- [WPF 音频可视化](research/audio-visualizer-wpf-WPF音频可视化.md)
- [毛玻璃实现取舍](research/glass-implementations-毛玻璃实现取舍.md)
- [终末地 M7 / M8 动效可行性](research/endfield-m7-m8-终末地动效可行性.md)
- [性能基线](research/performance-baseline-性能基线.md)
- [模块化现状评审](research/modularity-review-模块化现状评审.md)
- [源码遗留审计](research/legacy-audit-源码遗留审计.md)
- [未来功能候选](research/future-features-未来功能候选.md)
- [电子书阅读器卡片调研](research/ebook-reader-card-电子书阅读器卡片调研.md)

## 开发指南

- [DLL 卡片插件指南](guides/dll-card-plugin-guide-DLL卡片插件指南.md)
- [UiKit 控件速查表](guides/ui-control-catalog-UiKit控件速查表.md)

## 计划与规格

- [未规划大型项实施计划（2026-12-09）](planning/plans/2026-12-09-remaining-large-items-plan-未规划大型项实施计划.md)
- [J2 外观与布局地基实施计划（2026-12-12）](planning/plans/2026-12-12-j2-appearance-layout-plan-J2外观与布局地基实施计划.md)
- [J3 动效与自由布局实施计划（2026-12-12）](planning/plans/2026-12-12-j3-motion-free-layout-plan-J3动效与自由布局实施计划.md)
- [J4 性能与录屏实施计划（2026-12-13）](planning/plans/2026-12-13-j4-performance-recording-plan-J4性能与录屏实施计划.md)
- [设置搜索与修改页计划（2026-11-29）](planning/plans/2026-11-29-settings-results-plan-设置搜索与修改页计划.md)
- [体验与 Markdown 设计（2026-11-29）](planning/specs/2026-11-29-experience-markdown-design-体验与Markdown设计.md)
- [体验与 Markdown 计划（2026-11-29）](planning/plans/2026-11-29-experience-markdown-plan-体验与Markdown计划.md)

- [粒子聚字计划（2026-11-11）](planning/plans/2026-11-11-particle-to-text-plan-粒子聚字计划.md)
- [并行审阅方法计划（2026-11-14）](planning/plans/2026-11-14-parallel-review-method-plan-并行审阅方法计划.md)
- [2.49.3 批次计划（2026-11-14）](planning/plans/2026-11-14-post-2.49-batch-plan-2.49.3批次计划.md)
- [粒子聚字设计（2026-11-11）](planning/specs/2026-11-11-particle-to-text-design-粒子聚字设计.md)
- [并行审阅方法设计（2026-11-14）](planning/specs/2026-11-14-parallel-review-method-design-并行审阅方法设计.md)
- [设置页控件模块化设计（2026-11-21）](planning/specs/2026-11-21-settings-control-modularization-design-设置页控件模块化设计.md)
- [设置页控件套件实施计划（2026-11-21）](planning/plans/2026-11-21-settings-control-kit-plan-设置页控件套件实施计划.md)
- [设置页分区模块阶段2计划（2026-11-22）](planning/plans/2026-11-22-settings-sections-stage2-plan-设置页分区模块阶段2计划.md)

## 归档

历史存档，仅作追溯；结论可能已被后续实现或评审取代。

- [终末地旧版调研（已被现行规范取代）](archive/ui-endfield-old-终末地旧版调研.md)

### 评审报告（2026）

- [一致性与模块化审阅（2026-12-13）](archive/reviews/2026/2026-12-13-consistency-modularity-review-一致性与模块化审阅.md)
- [设置搜索与修改页审阅（2026-11-29）](archive/reviews/2026/2026-11-29-settings-results-设置搜索与修改页审阅.md)
- [主题、粒子与光标审阅（2026-11-29）](archive/reviews/2026/2026-11-29-theme-particle-caret-主题粒子与光标审阅.md)
- [体验与 Markdown 审阅（2026-11-29）](archive/reviews/2026/2026-11-29-experience-markdown-体验与Markdown审阅.md)
- [设置窗重构审阅（2026-11-21）](archive/reviews/2026/2026-11-21-settings-refactor-review-设置窗重构审阅.md)
- [设置窗卡顿根因与重构方案（2026-11-21）](archive/reviews/2026/2026-11-21-settings-stutter-diagnosis-设置窗卡顿根因与重构方案.md)
- [设置窗性能与渲染审计（2026-11-20）](archive/reviews/2026/2026-11-20-settings-render-performance-设置窗性能与渲染审计.md)
- [深度代码审阅 v2.49.9（2026-11-14）](archive/reviews/2026/2026-11-14-deep-code-audit-深度代码审阅.md)
- [深度审阅取证明细（2026-11-14）](archive/reviews/2026/2026-11-14-deep-code-audit-appendix-深度审阅取证明细.md)
- [游戏账号调研交叉审阅（2026-11-14）](archive/reviews/2026/2026-11-14-game-account-research-游戏账号调研交叉审阅.md)
- [歌词粒子审阅（2026-11-14）](archive/reviews/2026/2026-11-14-lyrics-particle-歌词粒子审阅.md)
- [并行审阅报告（2026-11-14）](archive/reviews/2026/2026-11-14-parallel-review-并行审阅报告.md)
- [2.44.2 代码审阅（2026-11-12）](archive/reviews/2026/2026-11-12-review-2.44.2-2.44.2代码审阅.md)
- [2.44.2 问题修复清单（2026-11-12）](archive/reviews/2026/2026-11-12-review-2.44.2-checklist-问题修复清单.md)
- [2.26.0 代码审阅（2026-11-10）](archive/reviews/2026/2026-11-10-review-2.26.0-2.26.0代码审阅.md)
- [歌词卡评审](archive/reviews/2026/lyrics-card-review-歌词卡评审.md)
- [现代 C# 风格评估（2.33.0）](archive/reviews/2026/2.33.0-modern-csharp-assessment-现代CSharp风格评估.md)
- [现代 C# 改造执行评估（2.34.0）](archive/reviews/2026/2.34.0-modern-csharp-execution-现代CSharp改造执行评估.md)
- [P1 修复记录（2.13.3）](archive/reviews/2026/2.13.3-p1-fixes-P1修复记录.md)
- [P2 修复记录（2.13.4）](archive/reviews/2026/2.13.4-p2-fixes-P2修复记录.md)
- [审阅意见修复记录（2.13.5）](archive/reviews/2026/2.13.5-review-fixes-2.13.4审阅修复记录.md)

- [输入、粒子目标与设置前台快捷键审阅（2026-11-29）](archive/reviews/2026/2026-11-29-input-particle-hotkeys-输入粒子与热键审阅.md)

- [位置编辑与 Markdown 排版审阅（2026-11-29）](archive/reviews/2026/2026-11-29-layout-markdown-布局与排版体验.md)

- [启动修改与外观包分组审阅（2026-11-29）](archive/reviews/2026/2026-11-29-startup-draft-启动修改与外观包分组审阅.md)

## 图片

`assets/` 下是 README 与文档引用的截图，以及卡片、图标和等高线的 SVG / PNG 设计稿；素材说明见设置页通用设计语言。
