# J2 外观与布局地基实施计划

- 日期：2026-12-12
- 来源：`docs/Prompt.md` 的 J2（外观与布局地基，35–45 人日）与 `docs/planning/plans/2026-12-09-remaining-large-items-plan-未规划大型项实施计划.md`
- 分支：`codex/experience-markdown`
- 前置：J1 已完成（A2/A4/B2/E4/E5/E6/C11/C18/C19/C20/C22），提交到 `1795176`

## 1. 范围与完成定义

J2 要建立“换外观 / 换布局不改渲染代码”的地基，按依赖分四波：

| 波次 | 条目 | 产出 | 完成定义 |
| --- | --- | --- | --- |
| W1 字体与设计 | C7；I.2；I.4/C3.1；C9；C12/C13 | 嵌入字体回退与混合排版；外观三层 Schema 定稿；布局模型定稿；添加卡片弹窗；关于页与配色分组 | 文档可实施、代码 build/selftest 通过、有截图 |
| W2 外观包 | C16、C21 | 现代外观包；全参数快照与重置 | 切包即全量生效/重置；缺参数有回落；三档主题截图 |
| W3 布局 | C3、C23、C4、C5 | 横向布局；每卡尺寸全局开关；纵向居中；边缘条手动方向 | 单屏多屏、DPI、卡片尺寸不一均可重排且重启保持 |
| W4 收口 | C17、C10 | 拆分“终末地视觉”分组并去重；HudDialog 跟随外观 | 外观页无重复项、分区不提终末地；系统弹窗与卡片同外观 |

C22 已在 J1 完成，不重复做。

## 2. 依赖门

1. **C7 先落地**：字体变化会重置截图基线；在 C7 稳定前不做外观像素级验收。
2. **I.2 定稿先于 C16/C21**：参数必须唯一 owner，避免 .mptheme 与 pack 双写。
3. **C16/C21 先于 C3/C6**：布局与卡片 recipe 读的是快照，不是散落字段。
4. **C3.1 定稿先于 C3**：布局模式/对齐枚举先定，再改 `OverlayWindow`。
5. **C10 最后**：HudDialog 依赖最终 token。

## 3. 写域与并行纪律

- 公共文件（`Settings.cs`、`AppearanceCatalog.cs`、`SettingsAppearanceCatalog.cs`、`SettingsSectionCatalog.cs`、`SettingsWindow.xaml`）同一时间只允许一个 owner。
- 子代理只改任务写域；跨域改动列清单交 Lead。
- 所有 `dotnet build` / `--selftest` / 截图串行，持 `samples/.j2-tools/build-lock.ps1`。
- 作者 ≠ 审阅者；Lead 做最终 build/selftest/截图与提交，不 push。

## 4. 波次明细

### W1（当前）

- task-12 C7：字体入 `assets/fonts`、默认 Noto Sans SC、英文斜体/中文直立；Maple 因 40MB 体积已移除，缺口如实记录。
- task-13 I.2：`docs/design/appearance-pack-外观包三层Schema.md`。
- task-14 C9：`AddCardDialog` 多选搜索弹窗。
- task-15 C12/C13：关于页（独立搜索、不进全局搜索）+ 配色分组。
- task-16 I.4/C3.1：`docs/design/layout-model-布局模型.md`。

### W2

- C21：外观包 = 全参数快照（主题令牌 + chrome + EdgeBar/CornerStyle/Scrollbar/Bracket/字体/阴影/圆角/纹理/几何）。
- C16：modern 包（浅色白底/黑按钮、深色反色、Apple 连续圆角、高透明度、网格纹理、无边缘条），默认切到 modern。
- 迁移：旧 endfield/arknights/wuling 保留；切包重置；缺参数回落。

### W3

- C3.1/C3：`LayoutMode` + 对齐枚举 + 横向卡片排列（上/下边缘条、上/下对齐、自动(上下)、划入动画、设置项、性能）；自由布局留 J3。
- C23：全局“全部使用全局设定”开关；开启时文字卡字号/富内容卡尺寸取外观页，关闭时外观页值只作新卡默认，编辑位置时可拖卡片边缘改本卡尺寸。
- C4：纵向布局的居中排列选项。
- C5：边缘条手动方向（上/下/左/右）。

### W4

- C17：检查“终末地视觉”分组与其他分区的重复项，把剩余设置拆入现有分区或改名的新分组，标题/说明不再出现“终末地”（Prompt.md:208）。
- C10：`HudDialog` 跟随外观包与主题，覆盖确认/错误弹窗。

## 5. 验收

- `dotnet build -c Release` 0 警告 0 错误。
- `bin\Release\MirrorpondHUD.exe --selftest --isolated` 退出码 0。
- 截图：100/150/200/300% DPI（环境限制则记录实际值）、明暗、三个外观包、横向/纵向/自由布局、添加卡片弹窗、关于页。
- 回归：启动时间、空闲 CPU、卡片帧时间相对 J1 基线不超 5%。
- `dotnet format --verify-no-changes --no-restore` 通过。
- 文档同步：`docs/README.md`、主题文档、插件指南（若公共类型变化）。

## 6. 风险

1. 字体资产体积：Maple 40MB 已因克隆体积移除，默认回退 Noto Sans SC（约 17MB 仍常驻）；后续新增字体需先评估发布裁剪。
2. 混合斜体若全量替换 TextBlock 成本过高，先覆盖主路径并登记缺口，避免绑定失效。
3. 外观快照迁移会改变现有用户观感；默认切 modern 属于破坏性行为，需在提交 footer 写 `BREAKING CHANGE`。
4. 布局改动与 DPI/多屏耦合，必须用真实 3840×2160@150% 验证，不能只信虚拟化读数。
