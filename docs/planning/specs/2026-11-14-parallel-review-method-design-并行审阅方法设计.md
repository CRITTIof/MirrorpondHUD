# 多 agent 并行处理与审阅工作法（MirrorpondHUD）

- 日期：2026-11-14
- 状态：已按 builder check 修订，待批准
- 适用：本仓库内由「Lead + 若干工作 agent」并行完成审阅、实现/重构、修 bug、文档调研四类工作
- 样板作业：审阅当前未提交改动 + 全仓库红线抽检（本文件 §6），**只读**

---

## 1. 为什么需要它

单 agent 做完整仓库的工作有两个天花板：上下文装不下整个 `src/`，且作者自查存在盲区。多开 agent 不是答案本身——没有收口的多 agent 只会把"漏查"换成"冲突、重复、误报、验证互相踩"。

本仓库的具体形状决定了收口点：

- 代码量约 5.5 万行手写 C#、153 个文件，单 agent 一次审不完；
- 真正共享、且一改就影响全局的东西很少：`Directory.Build.props` 的 `<Version>`、`docs/changelog/version-history-版本记录.md`、Contracts 的序列化 DTO、`bin/obj`；
- 验证链是**单实例串行**的（`--selftest` / `--screenshot` 撞互斥体，build 共享 `bin/obj`），并行 agent 各自跑验证必然互相踩；
- 已有 `docs/archive/reviews/2026/2026-11-12-review-2.44.2-2.44.2代码审阅.md` 这样 1,300 行、P0–P3 四级、带编号与附录的评审成例，格式与口径有先例可循。

## 2. 目标、非目标与反目标

**目标**

1. 让 N 个工作 agent 并行推进互不阻塞，且 Lead 始终是唯一收口人；
2. 让审阅产出可定级、可复核、可追踪（每条 finding 有证据、有编号）；
3. 让验证门禁在并行下仍然可信——不出现"两个 agent 各自绿灯、合起来是红的"；
4. 同一套方法覆盖四类工作，不因工作类型换一套流程。

**非目标**

- 不追求全自动无人值守；Lead 的裁决与汇总不可省；
- 不引入 CI、analyzers、第三方 NuGet（§1 项目约束）；
- 不替代 `docs/planning/plans/` 里的实施计划流程；本方法管"怎么并行干"，plan 管"干什么"。

**反目标**（即使技术上跑通也算失败）

- 并行作业产出一堆无法复现的"疑似问题"，把定级成本推给 Lead；
- 为并行而拆任务，导致一次提交里混进多个主题（违反 §9 提交纪律）；
- 验证门禁被跳过或被伪造绿灯；
- 报告宣称的覆盖范围超过实际做过的范围。

## 3. 约束（来自仓库事实）

| 约束 | 来源 | 对方法的影响 |
| --- | --- | --- |
| `build` 0 警告 0 错误、`TreatWarningsAsErrors` | AGENTS §2 | 每个写者都要独立过 build；build 不能并行在同一 `bin/obj` |
| `--selftest` / `--screenshot` 单实例互斥、已有实例退出 2 | AGENTS §2、`src/App.xaml.cs:90-95` | 验证必须串行，且需先确认无运行实例 |
| `--selftest` 是立即模式，实例在跑时不伪造绿灯 | AGENTS §2 | Verifier 必须先 `tasklist` 检查再跑 |
| 插件无热重载、影子复制加载 | AGENTS §3 | 改插件后必须重启进程再验 |
| 序列化 DTO / P/Invoke 结构体 / XAML 名字不可动 | AGENTS §4 | 审阅红线，写者不得"顺手整理" |
| 空 catch 棘轮（只降不升），基线 31 条 | AGENTS §2、`tools/empty-catch-baseline.txt` | `tools/check-empty-catches.ps1` 必须实跑，不能只读代码 |
| **`tests/` 被 `.gitignore` 忽略、仓库 0 跟踪文件（8 个源码 `.cs` + 2 个 csproj + README 在盘）** | `.gitignore`、AGENTS §2/§7 | 已裁决**纳入版本库**；入库前 worktree 内没有 TestRunner，回归断言无法落地 |
| manifest 由构建生成、只写 `bin/obj` | `MirrorpondHUD.csproj:105,112` | worktree 内构建不会弄脏跟踪文件，隔离方案成立 |
| 一次提交聚焦一个主题 | AGENTS §9 | 写域切片天然对齐提交边界；Lead 合并时按主题拆提交 |

## 4. 备选方案与取舍

**A. 维度切片 + 非作者交叉复核**（选定）
按 AGENTS 红线把审阅维度分成 3 组，每 agent 认领一组，同时下发「必查文件清单」保证覆盖；P0/P1 必须由第二个 agent 独立复核后定级。
- 换取：维度与红线一一对应，三人对"什么算问题"天然一致；只读无写冲突；交叉复核直接压误报。
- 代价：同一文件被多人读；跨维度问题（如空 catch 同时掩盖了文档承诺）要靠 Lead 合并补。

**B. 目录/程序集切片**
每 agent 认领一组 `src/` 子树，红线清单人手一份，Lead 横向审计。
- 换取：覆盖确定、零重叠。
- 代价：三人对红线尺度把握必须完全一致，否则定级打架；切缝（Contracts 引用关系、插件与宿主边界）最易漏。

**C. 两阶段热点深挖**
第一轮快速扫全仓产热点，Lead 收敛 Top N 后第二轮深挖。
- 换取：预算花在真问题上。
- 代价：两轮延迟；本仓库已有大量历史 review 可当先验，冷启动收益低。

选 A，吸收 B 的「必查清单」思路：**维度负责查得深，清单负责查得全**。C 保留为以后全仓大规模审计时升级为 workflow 脚本扇出的路径。

## 5. 方法本体

### 5.1 三个收口

任何并行作业都必须同时满足这三道收口，缺一道就不许开工。

1. **写域收口**：每个任务卡声明写域（文件或目录前缀）。写域重叠 → 串行或拆任务。公共文件（`Directory.Build.props`、`docs/changelog/version-history-版本记录.md`、`AGENTS.md`、`.editorconfig`、`global.json`、`.gitignore`、`tools/*`）只归 Lead。
2. **审阅收口**：作者 ≠ 审阅者。实现类任务完成后由非作者 reviewer 看 diff；审阅类任务由第二个 reviewer 复核 P0/P1。
3. **验证收口**：build / TestRunner / `--selftest --isolated` / 截图 / `dotnet format --verify-no-changes` / 空 catch 棘轮由 Lead 或指定 Verifier **串行**执行，一次一个，粘贴真实输出进报告。禁止并行跑、禁止"我本地跑过了"。

### 5.2 角色

| 角色 | 人数 | 权限 | 职责 |
| --- | --- | --- | --- |
| Lead | 1 | 唯一写公共文件、唯一提交、唯一裁决 | 拆任务卡、分派、裁决争议、去重定级、汇总产出、跑最终门禁 |
| Worker | N（本次 3） | 只写自己任务的写域 | 执行任务、产出结构化结果、自证证据 |
| Reviewer | 由 Worker 交叉担任 | 只读 | 复核他人 P0/P1、审阅他人 diff |
| Verifier | 可由 Lead 兼 | 跑命令 | 串行执行验证链、贴原始输出 |

Worker 是 Lead spawn 的独立 durable teammate（Agent Teams），并行执行、文件系统共享；Lead 不把工作交给"子 subagent 再分发"，因为被委派的 subagent 不能再 spawn。

### 5.3 任务卡契约

每张卡必须含：`ID`、目标（一句话可验收）、输入（文件/文档/清单）、**写域**、验收命令（可为空，只读任务写"只读"）、依赖卡、产出路径、时间盒。

验收命令为空且写域非空 → 直接退回。`--selftest` 类命令在卡片上标注"串行门禁，由 Verifier 执行"。

**结果信封**：Worker 回传的每条 finding 必须是同一形状，缺字段即退回：

```
{ id: "W2-01", level: "P0|P1|P2|P3", file: "相对路径", line: 行号或"文件级",
  触发条件: "...", 后果: "...", 证据: "引用代码/命令输出", 建议: "最小修法或处置" }
```

只读取证类任务另附「覆盖说明」（读过哪些文件、跑过哪些命令）与「待复核」项；实现类任务另附「改动文件清单 + 已跑命令 + 退出码」。

### 5.4 并行分派规则

- 写域按**程序集边界**切最稳：`src/Contracts/**`、`src/UiKit/**`、`src/Plugins/<Name>/**`、其余 `src/**` 各自独立。
- 一张卡跨多个程序集 → 拆卡或标为"Lead 独占"。
- 写代码的任务每张卡一个 `git worktree` 分支（`using-git-worktrees` 技能），避免 `bin/obj` 与单实例互斥体冲突；只读任务不需要 worktree。
- **同时写卡在途上限 3 张（含 Lead 的公共文件写卡）**，即最多 2 个 Worker 同时写；其余并行能力只用于审阅/调研类只读任务。
- `tests/` 入库后，worktree 内可直接跑 TestRunner；入库前不得给写卡派"加回归断言"的验收条件。
- **判"会不会入库"必须以 `git add -n` 为准**：`git check-ignore` 对带嵌套 `.git` 的目录或带尾斜杠的路径可能误报命中（2026-11-14 实测：报 `.gitignore:49` 命中，而该行为空、`git add` 实际会加入）。
- 未跟踪项计数用 `git status --porcelain -uall`，不加 `-uall` 会把目录折叠成一行，条数少一半以上。

**集成与收口（写卡合并）**

- **只有 Lead 合并**，串行执行：一张卡自测通过 → 合入 → 跑 §5.6 全套 → 绿了才合下一张。写域不相交不改变"串行合并"这条。
- **合并顺序**按依赖卡拓扑序；无依赖按评审 ROI 排。合并前确认该卡 HEAD 是自测过的提交。
- **冲突裁决**：同一文件冲突由 Lead 裁决，公共文件（§5.1）冲突一律保留 Lead 版本；裁决写进 ledger（`Ruling: ...`）。
- **失败与降级**：自测失败不合并，退回 Worker；两轮仍失败则拆卡或由 Lead 接管，并在 ledger 记裁决与代价。
- **合并后变红**：整卡回退（`git revert`/`git reset` 到合并前），不带病继续；修复另起写卡。
- 每张卡合并后在 ledger 记一行：`Task <N>: merged <base7>..<head7>`。

### 5.5 审阅协议

**定级**（沿用 `2026-11-12-review-2.44.2-2.44.2代码审阅.md` 口径）

| 级别 | 含义 | 处置 |
| --- | --- | --- |
| P0 | 启动必崩 / 必丢数据 / 安全 | 立即停线，报告内单列 |
| P1 | 用户可感功能错误、数据风险、验证链说谎 | 本次修（修复另起写卡） |
| P2 | 健壮性、可维护性、明显退化 | 记录，排期 |
| P3 | 风格、注释、文档瑕疵 | 记录，不排期 |

**证据要求**：每条 finding 必须有 `文件:行`、触发条件、可观察后果。没有行号的"感觉不对"不进报告。

**交叉复核**：P0/P1 由提出者以外的 agent 独立核对一次，结论三选一——确认、降级（附理由）、驳回（附理由）。复核是**独立一轮**（预算 20 分钟），不占 Worker 的 40 分钟取证轮；超时不延期，未复核条目单列「待复核」，**不得**进入正文定级。驳回条目留在附录并注明理由，不删除。

**误报率口径**：Lead 从 P1 中随机抽 20%（不足 5 条则全量）独立复核，被驳回或降级的比例即误报率；抽样与结论写进报告附录。预算 15 分钟，计入汇总时间。**P1 为 0 时**退化为从 P2 中随机抽 20%（不足 5 条则全量），并在附录写明抽样池构成（含被降级的原 P1），否则误报率不可复现。

**去重**：Lead 合并时按"同一根因"合并，保留多来源引用（如 `S-01 / C-1` 同根）。

**争议**：复核者与提出者结论不一致时，Lead 裁决；Lead 不得直接采纳任何一方而未读代码。

### 5.6 验证门禁串行协议

顺序固定：`dotnet build -c Release` → `tasklist | findstr MirrorpondHUD`（确认无实例）→ `bin\Release\MirrorpondHUD.exe --selftest --isolated` → `dotnet run --project tests\TestRunner\TestRunner.csproj -c Release` → 按需截图 → `dotnet format --verify-no-changes` → `tools/check-empty-catches.ps1`。

- **写卡合入前**：作者自测 `build` + 与本卡相关的断言/截图（允许在 worktree 内跑）。
- **合并后**：Verifier 在主线工作区跑全套一次，结果进报告。
- 每步贴命令 + 退出码 + 关键输出行；失败即停，不跳过后续步骤继续"看看再说"。
- 只读审阅任务不要求跑全套；但若审阅中发现构建/自检相关断言，Verifier 需跑一次以确认结论。

### 5.7 四类工作的形态

| 类型 | 并行方式 | 写域 | 审阅者 | 门禁 |
| --- | --- | --- | --- | --- |
| 审阅 | 按维度扇出，只读 | 无 | 交叉复核 P0/P1 | 不需要（必要时补跑） |
| 实现 / 重构 | 按程序集/卡插件切片 | 互斥前缀；公共文件归 Lead | 非作者看 diff | 写卡自测 + 合并后全套 |
| 修 bug | 按缺陷簇切片，先复现再改 | 同上 | 修复者与复核者分离 | 写卡自测 + 合并后全套 + 回归断言进 `tests/` |
| 文档 / 调研 | 按文档域切片 | `docs/` 下互斥 | 对照代码核对事实 | 不需要 |

### 5.8 产出与落点

- 审阅产出：`docs/archive/reviews/<年份>/YYYY-MM-DD-<英文标识>-<中文主题>.md`，含一页结论、数字表、分维度条目、附录（复核记录、驳回项、误报率抽样、历史项复核）。
- 方法沉淀：本文件；AGENTS.md 末尾加一节引用（我的裁决，见 §7.1）。
- 样板作业报告：`docs/archive/reviews/2026/2026-11-14-parallel-review-并行审阅报告.md`。

### 5.9 失败模式与禁止事项

- 禁止 agent 自行改版本号、`AGENTS.md`、`.editorconfig`、`.gitignore`、`tools/` 基线；
- 禁止并行跑 `--selftest` / `--screenshot`；禁止伪造绿灯；
- 禁止"顺手整理"无关代码、批量合并空 catch、重排 P/Invoke；
- 禁止把未经复核的 P0/P1 直接写进报告正文；
- 禁止在一次提交里混多个主题；纯格式化单独提交并进 `.git-blame-ignore-revs`。

## 6. 样板作业：本次立即执行（只读）

### 6.1 范围

**硬约束：本次只读，不修改任何代码或配置。**发现 P0/P1 只记录，修复另起写卡；`tests/` 入库、报告提交等写操作也在报告之后单独执行（见 §6.5）。

1. **未提交改动**（全部）：`.gitignore` 的 BOM 移除与新增排除项、`docs/research/lyrics-research-歌词获取方案.md` 的 78 行改动、以及 `git status -uall` 里 36 个未跟踪文件（`.tmp/` 18、`assets/` 10、`docs/` 6、`samples/arknights-ui/` 1、`scroll-fix.png` 1）。**口径提醒**：`git status --porcelain` 会把整个目录折叠成一行，必须用 `-uall` 才得真实条数。
2. **全仓库代码红线抽检**：按 5.7 的维度分三组。

### 6.2 切片（3 个 Worker + Lead）

- **W1 入库卫生与文档一致性**：`.gitignore` 是否覆盖全部应排除项（尤其 `.tmp/`、`scroll-fix.png`、`samples/*`、第三方克隆）；根目录散落资产是否该归位；`docs/research/lyrics-research-歌词获取方案.md` 与 `docs/archive/reviews/2026/lyrics-card-review-歌词卡评审.md` 的结论是否与代码一致；`docs/changelog/version-history-版本记录.md` 是否覆盖 2.48.0 的四个提交。
- **W2 失败可见性与日志纪律**：实跑 `tools/check-empty-catches.ps1` 取真实计数（基线 31）；空 catch 与 `catch { return null; }` 清单；`LogThrottle` 使用点；`LastSaveError` / `ApplySettings` 失败是否真透传 UI；降级原因是否进日志。
- **W3 边界、存储、线程与原生**：Contracts 有无反向引用；序列化 DTO 形状与 P/Invoke 结构体是否被改动；`AtomicFile` / `ConfigStore` 原子写与只读高版本路径；代次与 `SafeRelease` 收尾；`SelfTest` 是否真跑（复核 `2026-11-12-review-2.44.2-2.44.2代码审阅.md` X-1 是否已被修）。
- **Lead**：必查清单统筹、争议裁决、去重定级、最终报告与误报率抽样；不参与上述三组的具体取证。

### 6.3 必查清单（Lead 下发，**穷尽执行**）

- `git status --porcelain` 全量对照 `.gitignore`
- `docs/research/lyrics-research-歌词获取方案.md` 与 `docs/archive/reviews/2026/lyrics-card-review-歌词卡评审.md` 的代码引用
- token/cred 相关文件是否被意外跟踪（森空岛登录相关）
- `tools/check-empty-catches.ps1` 实跑结果
- `src/Contracts/**` 的 `using` 是否有宿主/UiKit 引用
- `SelfTest.Run()` 的调用前置条件与实例检查
- `docs/changelog/version-history-版本记录.md` 最近 4 个提交的覆盖情况

清单内 7 项是**全覆盖**，不是抽样；清单外按维度抽样，报告必须写明抽样比例（见 §6.4 的覆盖口径）。

### 6.4 覆盖口径、时间盒与验收

- **覆盖口径**：报告一页结论只允许写"必查清单 7 项全覆盖 + 抽样 N 个文件/维度"，不得宣称"全仓无 P0"。
- 每 Worker 取证轮 ≤ 40 分钟；交叉复核独立一轮 ≤ 20 分钟；Lead 汇总（含误报率抽样）≤ 20 分钟。
- 超时规则：到点即交已核实部分，未核实内容单列"待复核"，不得为了凑完整而延期或降低证据标准。
- 验收：P0/P1 100% 交叉复核；每条 finding 有 `文件:行`；误报率按 §5.5 口径计算并写入附录；产出一份 `docs/archive/reviews/2026/2026-11-14-parallel-review-并行审阅报告.md`；未提交改动的处置建议明确到"入库 / 排除 / 归位"。

### 6.5 样板之后的写卡（不属于本次只读作业）

1. `tests/` 入库：改 `.gitignore`（去掉 `tests/`）、纳入 8 个源码 `.cs`、2 个 csproj 与 README、跑一次 TestRunner——Lead 独占公共文件，单独提交。
2. 方法文档 + 本报告提交到新分支 `docs/parallel-review-method`（从当前 HEAD 起），两次提交（方法/规范一次，报告一次）。
3. `AGENTS.md` 加一节引用本方法（与第 1 项同属公共文件改动，可同提交或独立提交）。

## 7. 已裁决与仍待确认

### 7.1 我的裁决（builder check 问题 5 条 + 2 条收尾）

1. **执行载体**（Q3）：Worker 用 Lead spawn 的 durable teammate 真并行，不用 workflow 脚本、不串行。
2. **门禁粒度**（Q4）：写卡合入前自测 build + 相关断言；全套串行门禁在合并后跑一次。写卡在途上限 3 张（含 Lead）。
3. **复核轮次**（Q5）：交叉复核独立一轮 20 分钟，超时未复核项单列"待复核"，不进正文定级。
4. **覆盖口径**（Q6）：必查清单 7 项穷尽，清单外抽样；报告不得宣称全仓无 P0。
5. **误报率**（Q7）：随机抽 20% P1（不足 5 条全量）由 Lead 复核，驳回/降级比例即误报率，写入附录。
6. **样板只读**（Q2）：本次作业不改代码；
7. **AGENTS.md 引用**（§7.1 原项）：加一节指向本方法，与 `tests/` 入库同批提交，归 Lead。

### 7.2 已由你确认

- `tests/` **纳入版本库**（§6.5 第 1 项）。
- 产出**新建分支后提交**：`docs/parallel-review-method`。

### 7.3 仍待批准

- 本文件整体（批准后交由 `writing-plans` 出执行计划，再开跑）。

## 8. 之后可升级的方向

- 审阅规模再上一个量级（全仓 × 更多维度）时，用 `workflow` 脚本扇出只读 subagent，输出固定 schema 的 findings，再交给复核阶段。
- 把「必查清单」沉淀成 `tools/` 下的脚本（如未跟踪资产对照 `.gitignore` 的检查），减少 Lead 手工对照。

## 9. 执行效率优化（2026-11-22 复盘）

### 9.1 上次为什么慢

设置页控件套件（8 个任务）实际墙钟约 7 小时，分解：

| 环节 | 约耗时 | 主要成本 |
| --- | ---: | --- |
| 实现 | 3 h | Task 4 47 min、Task 6 35 min、Task 7 18 min |
| Task 级 review | 1.5 h | 8 次，单次 10–25 min，全部串行等待 |
| Fix + 二次 review | 1.5 h | Task 3/4/6/7 各一轮；Task 3 两次子代理失败由 Lead 兜底 |
| 整分支 final review + fix wave | 1 h | 5 条 Important 最后才暴露 |
| 构建/截图/等待/空转 | 1 h | 每任务全量 build/test/screenshot |

**结论：串行 review 与晚期返工占约一半，不是实现本身。**

### 9.2 下一阶段强制规则

1. **先预研，再开工（30–60 min）**：仓库外 WPF 探针验证 XAML 可实例化、隐式样式对派生控件、本地值优先级、读回归一化、ScrollViewer/ScrollBar 拖动。预研失败不改仓库。
2. **不要从低完整性副本跑 GUI**：子代理/沙箱复制出的 `bin\Release` 可能带 Low 完整性标签，复制目录不等于修复；截图/selftest 用仓库主 `bin\Release` 的立即模式，真实 GUI 交互交给 Medium 完整性会话。低完整性下托盘/全局热键/键盘钩子会被系统拒绝，不要把由此产生的权限弹窗当成产品缺陷。
2. **按写域分 lane，不按任务排队**：同一文件只能有一个 implementer；不同 lane 用独立 worktree/branch，Lead 顺序 merge。文档/门禁 lane 从第一天并行。
3. **评审批量化**：每 2–3 个同域任务一批 review，批内 implementer 自测 + TDD；保留一次整分支 final review。P0/P1 仍必须独立复核。
4. **时间盒 + 检查点提交**：单任务 20–30 min；子代理每完成可编译小步就 commit；控制器 10 min 无 commit 即检查/重派，不静默等待。
5. **一条 verify 命令**：`tools/verify-settings.ps1` 串行跑 build / TestRunner / selftest / 截图 / format / 空 catch / 控件棘轮；实现时只跑聚焦测试，里程碑跑全量。
6. **失败模式前置**：brief 必须带“已知坑”清单和对应 acceptance probe，不把 WPF 机制问题留给 reviewer 发现。

### 9.3 阶段 2 lane 划分

| Lane | 写域 | 依赖 | 并行度 |
| --- | --- | --- | --- |
| A | `SettingsControlStyles` / `CardFormControls` / Theme 控件层 | 无 | 与 D 并行 |
| B | `ISettingsSection`、`SettingsSectionHost`、`SettingsPageHost`、`SettingsSectionCatalog` | A 的接口冻结 | A 完成后单写 |
| C1 | 行为 + 热键页模块 | B 壳 + `SettingsFormProfile.SettingsPage` | C1 与 C2 可并行（不同文件） |
| C2 | 数据源页模块 + `ISettingsDeviceSource` | B 壳 | 与 C1 并行 |
| C3 | 外观页 11 个分区 | B 壳 + A 外观 key | 按子批串行，内部可拆 2 个 lane |
| C4 | 内容页外壳 | B 壳 | 最后 |
| D | 文档、速查表、门禁、AOCI | 无 | 从第一天并行 |

### 9.4 评审节奏

- 每个 lane 完成一个里程碑（如“框架 + 试点页”）派一个 reviewer 读累积 diff；review 与下一个不冲突 lane 的实现重叠。
- 每批 review 必须同时给 spec compliance 与 quality 两个 verdict；Critical/Important 修完再 merge。
- final whole-branch review 保留；只修 Critical/Important，Minor 记账。

### 9.5 预期

同等规模从 7 h 降到 **3.5–4.5 h**；阶段 2 更大，拆成 2–3 个半天，不排成一次长串行。
