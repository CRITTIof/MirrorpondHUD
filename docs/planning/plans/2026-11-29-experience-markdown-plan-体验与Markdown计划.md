# 体验与 Markdown 实施计划

> 执行采用独立写域并行实现、主代理集成与独立交叉审阅。每项有直接验证，构建与立即模式验证串行执行。

目标：交付设计中八项体验改进及AI Markdown原生显示。

设计：`docs/planning/specs/2026-11-29-experience-markdown-design-体验与Markdown设计.md`。

## 全局约束

- .NET8/WPF，生产零NuGet，所有用户文字简体中文。
- 主题令牌统一；不得改变现有DTO字段、P/Invoke布局与XAML命名契约。
- 用户原有SettingsWindow窗口区域修改、README链接和测试空行不纳入提交。
- 每个写域先加入回归，再实现；独立审阅，最终Release 0警告0错误、isolated自检0、全套测试、设置/控件截图和format通过。

## 任务

- [x] 设置操作：SettingsWindow.Experience.cs与SettingsDraft.cs负责全局搜索、字段差异、局部恢复和有界撤销。仅主代理改SettingsWindow各partial与XAML；测试覆盖差异、恢复、撤销及搜索定位。
- [x] Markdown：UiKit新增解析和渲染器，CliUi提供富内容入口，ChatCard使用；测试覆盖常见块、嵌套行内、畸形输入、主题更新与复制。
- [x] 状态及动效：账号/歌词/数据插件提供真实更新状态和重试，动效分区固定演示卡重播；测试覆盖失败保留旧值和卸载停止。
- [x] 热键及布局：快捷键行状态就地显示；独立布局编辑控制器显示辅助几何与吸附，确认/取消与穿透恢复；测试覆盖冲突判定和几何/退出恢复。
- [x] 集成：同步控件指南、架构、主题与版本记录；独立审阅问题已修复，串行验证通过。最终 AOCI 与 Git 收尾由本次提交记录体现。
