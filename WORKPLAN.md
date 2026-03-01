## Claude 复审总结（2026-02-27）

### Baseline（全部绿）
- `./scripts/compile_check.sh`：CS errors=0 / warnings=0 / Unity exit=0 ✅
- EditMode：最新实际 `118/118` passed ✅（WORKPLAN 曾引用 `126/126`，Claude 说明是 T23/T24 测试重构导致数量变化，但全绿）
- PlayMode：`7/7` passed ✅
- Determinism Golden：`2/2` passed ✅
- Validate Content：passed ✅

### VISION 对齐结论
- **M1–M5 机制底座已基本齐全**：桌面交互、Greedy slots、Recipe FSM、Challenges、EventQueue、RunLoop/Endings、Deck gating、Induces throttle、InfluenceMerge 持久化、Season Copy、Reset 幂等、Content patch layer ——均有测试覆盖。

### 当前 Top Risks（P1/P2/P3）
**P1**
1) Threats 仍有硬编码：`WorldThreatSpawner` 绑死 `"investigation_case"`（违反 VISION §K 数据驱动要求）  
2) Recipe 仍不能用 `globalAspects` gate（阻碍 late-game progression）

**P2**
3) 内容深度不足：verbs/situations/linked chains/legacies 数量偏少，demo 压力曲线不够“像 Cultist”

**P3**
4) ValidateContent 缺少 patch op diff 的 CLI 输出  
5) ContentLoader 未支持 `deleted:true`（目前只有 `disabled:true`）  
6) 作品集 UI polish：速度 HUD、tooltip 更可读、ending overlay 淡入等


---

# WORKPLAN.md（新版本，按 Claude 复审与 VISION 对齐）

> North Star: `VISION.md` 是唯一真相源。任何任务必须映射到 VISION 的条款与验收。  
> Workflow: Claude = Reviewer/Planner（产出 Ti 指令包）；Codex = Executor（严格只做一个 Ti）。  
> Guardrails: determinism / save-load continuity / lock safety / data-driven / clean-room.

- VISION: `./VISION.md`
- Latest Review: **2026-02-27 Full Repo Review & New Roadmap（Claude）**

---

## 0) 项目状态面板
<!-- AUTOSTATUS:BEGIN -->
## Auto Status (generated)

- 当前 Milestone: **M7**
- 当前分支: `release/m9-portfolio-pack` (dirty)
- 最近提交: `6ae9737 Portfolio pack: README + docs + CI + release checklist`
- 最近一次绿色检查: `2026-02-28 19:54:41 CST`
- 当前 NEXT（唯一）：**N/A**
- 看板统计：DONE `7` / TODO `0`
- 面板更新时间: `2026-02-28 19:54:51 CST`

| Check | Status | Note |
|---|---|---|
| compile_check | ✅ | errors=0 warnings=0 unity=0 |
| Validate Content | ✅ | passed (validate_content.log) |
| EditMode tests | ✅ | 156/156 passed (editmode_results.xml) |
| PlayMode tests | ✅ | 11/11 passed (playmode_results_portfolio.xml) |
| Determinism Golden | ✅ | 1 passed (editmode_results.xml) |
<!-- AUTOSTATUS:END -->

---

## A) Review Summary（2026-02-27 全仓复审结论）

### ✅ M1–M5 阻断项已闭合（机制底座）
- Determinism + 精确 Save/Load + 8-step tick 固化 + Golden hash ✅
- Challenges + Preview 成功率（只读、不消耗 RNG）✅
- EventQueue 可序列化 + dedupe keys ✅
- Legacy/RunLoop/Endings（含 4 条 Cultist-like triggers）✅
- Deck gating（loss/trouble/raid + Ending/调查态）✅
- Induces throttle（global cap + cooldown，持久化）✅
- InfluenceMerge scanCountdownSec 持久化 ✅
- Season Copy 语义 + tests ✅
- Reset 幂等 + tests ✅
- core/mod/patch layer（extends/$append/$add/$remove/$replace）✅

### ❗ 新阶段核心缺口（P1/P2/P3）
**P1**
1) Threats 硬编码（`WorldThreatSpawner` → `"investigation_case"`）→ **T25**  
2) Recipe 无法 gate on `globalAspects` → **T26**

**P2**
3) 内容深度偏薄（verbs / situations / linked chains / legacies）→ **T27 / T32**

**P3**
4) `deleted:true` 语义缺失 → **T29**  
5) ValidateContent patch diff CLI 输出缺失 → **T31**  
6) 作品集 polish：速度 HUD、tooltip、更好的 ending overlay → **T28 / T30 / T33**

---

## 1) 迭代节奏规则（强制）
- [ ] Codex 每次只执行一个 Ti（不得越界修改其它任务）
- [ ] 每个 Ti 必须包含：Goal/Non-goals/Files/Verification/Manual Checks/Acceptance Mapping
- [ ] 涉及随机/调度/存档：必须显式写 determinism + save/load 策略与验证（且有测试）
- [ ] 涉及 lock/slot/greedy/merge/decay：必须写“不会误伤 locked/in-slot/persistent”的证明（测试/断言）
- [ ] 完成 Ti 后必须更新：状态面板（0）+ 看板状态（2）+ Ti 的 DoD 勾选（3）

---

## 2) 任务看板（只做一个，其他排队）

| ID  | 状态 | 优先级 | Milestone | 标题 | Owner | 备注 |
|---|---|---:|---|---|---|---|
| T01–T24 | DONE | — | M1–M5 | 历史任务（引擎底座、确定性、存档、闭环、patch layer、reset等） | Codex | 已完成；详见 Archive/历史记录 |
| **T25** | DONE | **P1** | **M6** | ThreatDefinition：数据驱动威胁配置 | Codex | ✅ 已完成：新增 `threats.json` + `ThreatDefinition`；`WorldThreatSpawner` 改为读取 ThreatDefinition（无硬编码 `investigation_case`） |
| **T26** | DONE | **P1** | **M6** | Recipe `requiresGlobalAspects`：world-scope gate | Codex | ✅ 已完成：RecipeEngine 在 Resolve+Preview 匹配阶段评估 `requiresGlobalAspects`；StationView 传入 Progression globalAspects；新增 4 个 EditMode 测试 |
| T27 | DONE | P2 | M7 | 内容扩展 Phase 1：多 Legacy + Recipe 长链 | Codex | ✅ 已完成：新增 legacies `scholar/renegade`；verbs `ritual/rest/explore`；situations `ritual_situation/ritual_aftermath/rest_situation/explore_situation/explore_encounter`；linked chains `ritual_prepare→ritual_complete`、`ritual_invocation→ritual_seal`、`rest_brief→rest_deep`、`explore_depart→explore_find→explore_return`、`explore_scout→explore_report`；TableRoot 增加 legacy 选择面板 |
| T28 | DONE | P2 | M8 | HUD 速度指示 + 暂停视觉 | Codex | ✅ 已完成：`TableRoot` 的 `TopControls/SpeedIndicatorText` 显示 `Speed 1×/2×/4×`；`TimePassesView` 的 `PauseOverlay` 在 `IsPaused=true` 时显示、恢复后隐藏；新增 2 个 PlayMode 测试 |
| T29 | DONE | P3 | M6 | `deleted:true` 支持（ContentLoader） | Codex | ✅ 已完成：`deleted:true` 在合并层执行硬删除（移出最终 merged content/lookup），并在 debug/dry-run 结构中可见 |
| T30 | DONE | P3 | M8 | Tooltip aspects 列表优化 | Codex | ✅ 已完成：Tooltip 显示排序后的 `Aspects` 多行列表（`key: value`）、`Lifetime: Ns`、`Stack: N`，并在显示时做屏幕边界 clamp |
| T31 | DONE | P3 | M8 | ValidateContent patch diff CLI 输出 | Codex | ✅ 已完成：`ValidateContent` 在 batchmode 输出 `=== Content Patch Diff (...) ===`，按 `entryType/id/package` 稳定排序，包含 `op` + `before/after` 摘要并支持截断 |
| T32 | DONE | P3 | M7 | Season-gated recipe 内容（calm/pressure 分路） | Codex | ✅ 已完成：新增 `study_calm_lore_consolidate`（`calm`）与 `study_pressure_lore_friction`（`pressure`）season-gated 配方，并补充 Season gate EditMode 测试 |
| T33 | DONE | P3 | M8 | Ending overlay 淡入 + restart UX 优化 | Codex | ✅ 已完成：`EndingOverlayPanel.SetVisible(...)` + `EndingOverlayPanel.Update()` 使用 CanvasGroup 做 `0.6s`（unscaled）淡入；标题使用文本前缀 `WIN:/LOSS:`（emoji prefix 由 `NormalizePrefix` 过滤以保证字体/平台兼容）；overlay 可见时 `blocksRaycasts=true` 并聚焦 `Restart` |

---

## 3) 里程碑定义（M6–M8）

### M6 — Engine Completeness
**Exit Criteria (DoD)**
- T25 完成：ThreatDefinition 数据驱动（WorldThreatSpawner 零硬编码威胁）
- T26 完成：Recipe world-scope gate（requiresGlobalAspects）
- T29 完成：`deleted:true` 语义（工具链可见）
- 全部测试全绿 + ValidateContent 通过

### M7 — Content Depth
**Exit Criteria (DoD)**
- ≥3 legacies + legacy selection UI（T27）
- ≥6 verbs + ≥8 situations + ≥5 linked chains（T27）
- Season-gated recipes 至少 2 条（T32）
- ValidateContent 无错误；RunLoop/RecipeFsm/SeasonCopy 全绿
- Hotfix: Fixed PlayMode regressions after T32; PlayMode back to green.

### M8 — Portfolio Polish
**Exit Criteria (DoD)**
- HUD 速度指示（T28）
- Tooltip 可读性（T30）
- ValidateContent patch diff CLI 输出（T31）
- Ending overlay 淡入与 UX（T33）
- 全部测试全绿

---

## 4) Archive（历史任务）
- T01–T24：已全部 DONE（详见你现有 WORKPLAN 的历史段落/或迁移到 WORKPLAN_ARCHIVE.md）
