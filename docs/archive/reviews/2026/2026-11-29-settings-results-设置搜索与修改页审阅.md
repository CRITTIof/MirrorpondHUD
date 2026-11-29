# 设置搜索与修改页审阅（P2 UX-33）

本轮落实侧栏搜索、右侧可编辑结果、「修改」导航及底栏重排。代码基线为 `d07f199`，审阅对象为本轮工作区差异。

## 独立审阅

审阅者 `/root/review_settings_results` 只读检查 `SettingsWindow.Results`、`SettingsResultProjection`、`SettingsSearch`、`SettingsWindow.Experience`、XAML 和生命周期接线。首次发现条件父级被移出后未继承显隐，以及结果内输入时 Esc 清空搜索受焦点守卫阻挡；现已分别通过原父链显隐绑定和先聚焦搜索框修复。

复核结论：无剩余可证 P0–P3 问题；确认搜索退出焦点、父级条件显隐、空结果卡及隐藏修改恢复入口已处理。审阅者未运行测试，以下动态验证由主代理执行，不据此声称全仓无问题。

## 复用与模块化

结果页借用原 `CardFormRow` 与热键输入框，保留草稿绑定和提交对象；未创建第二套设置表单。匹配与字符高亮统一在 `SettingsSearch`，迁移与原位归还统一在 `SettingsResultProjection`；结果页仅负责宿主信息组织。复用导航、恢复按钮和 `SettingsPageScroll` 样式，未新增 UiKit 公共类型或修改插件 ABI。

## 验证

- Release 构建：0 警告、0 错误。
- TestRunner：247 通过、0 失败；新增匹配位置、绑定及原顺序归还、条件显隐与禁用状态回归。
- `--selftest --isolated`：退出 0；真实窗口探针包含整行与热键搜索、高亮归还、结果内编辑、修改页、Esc 退出、撤销恢复、位置编辑和底部留白。
- 明暗两套设置截图成功；最小 1000×700 窗口的内容、搜索、修改页已目检，长状态换行且按钮完整。
- `dotnet format --verify-no-changes --no-restore`、空 catch 与设置控件棘轮均退出 0。

未使用桌面输入自动操作；真实输入法候选窗交互未人工验收。用户原有 Win10 圆角回退、文档链接和测试空行不纳入本次业务提交。
