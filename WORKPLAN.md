# WORKPLAN.md — Iteration Plan (Claude Review → Codex Execute)

> North Star: `VISION.md` 是唯一真相源。任何任务必须映射到 VISION 的条款与验收。  
> Workflow: Claude = Reviewer/Planner（产出 Ti 指令包）；Codex = Executor（严格只做一个 Ti）。  
> Guardrails: determinism / save-load continuity / lock safety / data-driven / clean-room.

- VISION: `./VISION.md`
- Reviewer System Prompt: `./prompts/claude_reviewer_system.txt`
- Latest Review: **2026-02-26 全仓审查（本文件已更新为“审查后版本”）**

---

## 0) 项目状态面板（本轮起点）
<!-- AUTOSTATUS:BEGIN -->
## Auto Status (generated)

- 当前 Milestone: **M5**
- 当前分支: `codex/t22-content-layer`
- 最近提交: `5ae929a`
- 最近一次绿色检查: `2026-02-27 12:21:33 CST`
- 当前 NEXT（唯一）：**—**
- 看板统计：DONE `24` / TODO `0`
- 面板更新时间: `2026-02-27 12:21:33 CST`

| Check | Status | Note |
|---|---|---|
| compile_check | ✅ | errors=0 warnings=0 unity=0 |
| Validate Content | ✅ | passed (validate_content.log) |
| EditMode tests | ✅ | 126/126 passed (editmode_results_t22.xml) |
| PlayMode tests | ✅ | 7/7 passed (playmode_results_t24.xml) |
| Determinism Golden | ✅ | 1 passed (editmode_results_t15.xml) |
<!-- AUTOSTATUS:END -->

---

## A) Review Summary（2026-02-26 全仓审查结论）

### ✅ 已经很稳的部分（机制底座）
- **M1 实质完成**：SeededRng（Xorshift32）+ RNG save/load；Deck runtime state；TimeSystem lock safety；Pause/FastForward（simDt）；Z-order serialization；8-step SimulationTickScheduler；Save/Load 精确恢复；均有 EditMode 回归钉死。
- **M2 实质完成**：WorldLoopSystem（seasons/TimePasses/debounce/multipliers）；GreedyCaptureSystem（lock-safe/deterministic）；Uniqueness+UniquenessGroup（deck skip/fallback）；Investigation/Heat（WorldThreatSpawner + seize/cover greedy）；均有测试覆盖。
- **M3 实质完成**：InfluenceMergeSystem（combine→decay，lock-safe，scanInterval）；instance overridesDelta（增量存储/Save/Load）；mutations→xtriggers→induces 严格结算顺序；均有回归测试。

### ✅ 已关闭的审查缺口（2026-02-27 已实现）
1) **Challenges（VISION §F）已完成（T14 / P0）**
   - Recipe 支持 success/failure 分支产出
   - Preview 显示成功率且不消耗 RNG
   - Save/Load 不 reroll（RNG state 恢复一致）
2) **EventQueue（VISION §N/§3.2）已完成（T15 / P1）**
   - PendingEventQueue：pendingEvents + executedEventKeys 可序列化
   - deterministic drain（dueTick asc, key asc）
   - induces → next-tick RunRecipe 已迁移

### ✅ 当前核心缺口
- 审查列出的阻断项已闭合（T14 / T15 / T21 / T22 / T23 / T24 均完成）。
---

## 1) 迭代节奏规则（强制）
- [ ] Codex 每次只执行一个 Ti（不得越界修改其他任务）
- [ ] 每个 Ti 必须包含：Goal/Non-goals/Files/Verification/Manual Checks/Acceptance Mapping
- [ ] 涉及随机/调度/存档：必须显式写 determinism + save/load 策略与验证方式（且有测试）
- [ ] 涉及 lock/slot/greedy/merge/decay：必须写“不会误伤 locked/in-slot/persistent”的证明（测试/断言）
- [ ] 完成 Ti 后必须更新：
  - 状态面板（0）
  - 看板状态（2）
  - Ti 的 DoD/验收勾选（3）

---

## 2) 任务看板（只做一个，其他排队）

| ID  | 状态 | 优先级 | Milestone | 标题 | Owner | 备注 |
|---|---|---:|---|---|---|---|
| T01 | DONE | P0 | M1 | 可序列化 SeededRng：替换 UnityEngine.Random 并保存 RNG 状态 | Codex | 已完成（含 rngState 持久化与 determinism tests） |
| T02 | DONE | P1 | M1 | Deck runtime 状态序列化（countdown/drawnCount/entryPool） | Codex | 已完成 |
| T03 | DONE | P1 | M1 | TimeSystem 跳过 Locked/InSlot（lock safety fix） | Codex | 已完成 |
| T04 | DONE | P1 | M1 | Pause/Unpause/FastForward（统一 simDt，暂停可整理） | Codex | 已完成 |
| T05 | DONE | P1 | M1 | Z-order 序列化与恢复（sibling index / z） | Codex | 已完成 |
| T06 | DONE | P2 | M1 | 全局 Tick 顺序按 VISION 固化（8-step 调度） | Codex | 已完成 |
| T07 | DONE | P2 | M2 | Uniqueness + UniquenessGroup（互斥组）+ deck 跳过/回退 | Codex | 已完成 |
| T08 | DONE | P2 | M3 | overridesDelta + mutations→xtriggers→induces 结算顺序钉死 | Codex | 已完成 |
| T09 | DONE | P2 | M4 | Recipe FSM：Linked/Alt/Chance/Seek | Codex | 已完成 |
| T10 | DONE | P3 | M1 | Determinism Golden：60s 快照 hash（2/2） | Codex | 已完成 |
| T11 | DONE | P3 | M1 | WORKPLAN 状态面板自动化（可选） | Codex | 已完成 |
| T12 | DONE | P2 | M2 | Greedy Slots（贪婪槽位自动吸附） | Codex | 已完成 |
| T13 | DONE | P2 | M2 | Investigation / Heat 威胁线最小闭环 | Codex | 已完成 |
| T14 | DONE | P0 | M4 | Challenges（检定/成功率系统） | Codex | ChallengeDefinition + roll + Preview successRate + 6 tests |
| T15 | DONE | P1 | M4 | EventQueue 可序列化延迟事件队列 + 去重 key | Codex | pendingEvents + executed keys + induces->next-tick RunRecipe |
| T16 | DONE | P1 | M5 | Legacy/RunLoop/Endings（开局配置+胜负+结算） | Codex | RunLoopSystem + legacies/endings + Ending overlay + 9 tests |
| T17 | DONE | P2 | M1–M4 | PlayMode 集成测试扩展（3–5 条 UnityTest） | Codex | Main scene bootstrap + run/save-load/eventqueue/ending/restart |
| T18 | DONE | P2 | M2–M5 | Deck Gating by loss/threat（loss tag 冻结 deck） | Codex | DeckManager.Update 前置 gating：loss/trouble/raid + Ending/调查态 |
| T19 | DONE | P2 | M4 | Induces 节流（global cap / per-card cooldown） | Codex | enqueue 前节流检查 + SaveData 持久化 throttle 状态 |
| T20 | DONE | P3 | M3 | InfluenceMerge scanCountdownSec 序列化 | Codex | SaveData 持久化 countdown + InfluenceMergeSystem ApplySaveState |
| T21 | DONE | P3 | M4 | Challenge UI（Preview 成功率显示 %） | Codex | `StationView.BuildLegacyPreviewText` 显示 `Success: XX%`（调用 `BuildChallengeSuccessPreviewText`） |
| T22 | DONE | P3 | M4–M5 | core/mod/patch layer（extends/$append/$add/$remove） | Codex | `ContentLoader` 新增 core/base->mods->patches 分层与 `$extends/$append/$add/$remove/$replace` |
| T23 | DONE | P3 | M2 | Season Copy 完整测试覆盖 | Codex | `SeasonCopyEditModeTests`：copy 可消耗、original 不可消耗、save/load + determinism |
| T24 | DONE | P4 | M2 | Bootstrap Demo 一键 Reset 幂等 | Codex | `TableRoot.ResetToInitialState()` + HUD `ResetButton`，跨系统状态清理与幂等测试 |

---

## 3) 任务详情

> 说明：T01–T13/T10/T11 的“已完成任务档案”保留原内容（见本文件下方 Archive），本次主要新增/更新 **T14–T24**，并刷新面板与风险矩阵。

---

# ✅ T14：Challenges（检定/成功率系统）
**Status**: DONE（P0）  
**Priority**: P0  
**Milestone**: M4  
**Owner**: Codex  
**Depends On**: T01（SeededRng）, T08（effective aspects / overridesDelta）, T09（Recipe FSM）

## Goal（目标）
- 引入 `ChallengeDefinition { aspectKey, difficulty }`，在 `RecipeDefinition` 声明：
  - `challenges`
  - `successOutputs`
  - `failureOutputs`
- `RecipeEngine` 结算时：
  - 计算 successRate（线性：aggregate/difficulty → clamp[0,1]）
  - 使用 `SeededRng.NextFloat()` roll（确定性）
  - 选择 successOutputs 或 failureOutputs
- `RecipePreviewResult` 新增 `challengeSuccessRate`（只读，不消耗 RNG）
- 新增 **6 条 EditMode 测试**：线性成功率、成功路径、失败路径、多 challenge AND、确定性、Save/Load 不 reroll

## Non-goals（明确不做）
- 不做 Challenge UI 视觉（进度条、tooltip）→ T21
- 不做 EventQueue → T15
- 不做 Legacy/Endings → T16
- 不做多级成功（critical/partial），只做二值 success/failure
- 不修改 8-step 调度顺序

## Files（改动清单）
Add:
- `Assets/Tests/EditMode/ChallengesEditModeTests.cs`

Modify:
- `Assets/Scripts/Runtime/Model/ContentModels.cs`
- `Assets/Scripts/Runtime/Systems/RecipeEngine.cs`
- `Assets/Scripts/Runtime/Content/ContentLoader.cs`
- `Assets/StreamingAssets/content/base/recipes.json`
- `WORKPLAN.md`

## Design Notes（关键设计决定）
1) successRate 线性：`rate = clamp01(aggregateAspect / difficulty)`
2) 多 challenge：AND 语义（全部通过才成功）；每条独立 roll，按顺序消耗 RNG（确定性）
3) Preview 只读：只算 successRate，不消耗 RNG，不改状态
4) 有 challenges 时：优先使用 successOutputs/failureOutputs；保留 outputs 作为兼容 fallback
5) failureOutputs 为空：失败“无产出”（不 fallback 到 outputs）

## Verification Commands（必须可复制粘贴）
```bash
cd ~/Desktop/project/card
./scripts/compile_check.sh

/Applications/Unity/Hub/Editor/6000.3.10f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -logFile Logs/test_t14.log \
  -runTests -testPlatform EditMode \
  -testResults Logs/editmode_results_t14.xml \
  -projectPath ~/Desktop/project/card
```

# ✅ T15：EventQueue（可序列化延迟队列）
**Status**: DONE（P1）  
**Priority**: P1  
**Milestone**: M4  
**Owner**: Codex

## Integration Note
- Drain 集成点：`TableRoot.CleanupStep` 内，在 `ProgressionSystem.Update` 前执行 `PendingEventQueue.Drain`。  
- 说明：未改 8-step 调度顺序，仅在既有 `Cleanup` 步骤内部插入固定 drain 点。

## Migration Note
- 已迁移行为：`StationView.ResolveLegacySituation` 中的 `induces` 不再同步写入 `linkedQueue`，改为 enqueue `RunRecipe` 事件（`dueTick = currentTick + 1`）。
- drain 时通过 `StationView.TryStartQueuedLegacyRecipe(...)` 进入已有配方执行入口（`ResolveRecipeById` 路径），避免复制执行逻辑。

# ✅ T16：Legacy / RunLoop / Endings（M5 闭环）
**Status**: DONE（P1）  
**Priority**: P1  
**Milestone**: M5  
**Owner**: Codex

## Integration Note
- Ending checks 固定集成点：`TableRoot.CleanupStep` 中，`PendingEventQueue.Drain(...)` 之后、`ProgressionSystem.Update(...)` 之前。  
- 说明：未改 8-step 调度顺序，只在既有 `Cleanup` 步骤内部插入固定 RunLoop 检查点。

## Counter Advance Note
- `dreadCount` / `fascinationCount` 不按 frame 增长，而按 `WorldLoopState.cycleCount` 增量推进。  
- 每当 cycle +1：按 `instanceId` 升序确定性选择并 `ConsumeOne` 对应 tag（`dread`/`fascination`）各 1 张，随后做阈值判定。  
- `lastProcessedCycleCount` 持久化到存档，读档后不会重复消费同一 cycle。

# ✅ T17：PlayMode 集成测试（场景级闭环）
**Status**: DONE（P2）  
**Priority**: P2  
**Milestone**: M1–M4  
**Owner**: Codex

## Covered Flows
- `Assets/Scenes/Main.unity` 启动加载 -> `TableRoot` 初始化 -> `RunLoopSystem` 状态可观测
- Legacy starter set 只初始化一次，`Save -> Load` 后不重复刷入
- PendingEventQueue 在 `Save during pending -> Load -> Drain` 后只执行一次（dedupe key 保持）
- `loss` 触发 Arrested 结局的 grace 判定在 PlayMode 下生效
- 结局后 Restart 路径可恢复非 Ending 状态并继续 run

# ✅ T18：Deck Gating by loss/threat（注入冻结）
**Status**: DONE（P2）  
**Priority**: P2  
**Milestone**: M2–M5  
**Owner**: Codex

## Gating Note
- 阻塞信号：`loss` / `trouble` / `raid`（统一在 `DeckManager.BlockingSignalKeys`）。
- 集成点：`DeckManager.Update` 的倒计时递减前置检查；命中后直接返回，保证 **不递减 countdown、不执行注入**。
- 外部阻塞：`TableRoot` 通过回调补充 `RunLoopSystem.IsEndingActive` 与 `investigation_case` 运行态（raid-like 情境）。
- 说明：未改 8-step 调度顺序，只在既有 Deck 更新逻辑内部增加固定 gating 判定。

# ✅ T19：Induces 节流（防连锁爆炸）
**Status**: DONE（P2）  
**Priority**: P2  
**Milestone**: M4  
**Owner**: Codex

## Throttle Note
- 检查位置：`StationView.QueueInducedRecipesForNextTick(...)` 在 enqueue `RunRecipe` 事件前调用 `TableRoot.TryConsumeInduceThrottle(...)`。  
- 说明：未改 8-step 调度顺序，只在既有 induces->EventQueue 路径中增加“允许/跳过”判定。

## Key Scheme
- global key：`recipeInduce:<sourceRecipeId>:<targetRecipeId>:index:<induceIndex>`
- cooldown key：`source:<sourceScope>:recipeInduce:<sourceRecipeId>:<targetRecipeId>:index:<induceIndex>`
- `sourceScope`：优先 `sourceInstanceId`；缺失时回退 `situation:<situationId>`。

# ✅ T20：InfluenceMerge 扫描计时持久化
**Status**: DONE（P3）  
**Priority**: P3  
**Milestone**: M3  
**Owner**: Codex

## Save/Load Note
- 持久化字段：`SaveData.influenceMergeScanCountdownSec`（默认 `-1` 作为旧存档兼容哨兵）。
- 保存来源：`InfluenceMergeSystem.CreateSaveState()`（返回当前 `_scanCountdownSec`）。
- 恢复路径：`TableRoot.ApplyLoadedPayload(...)` 调用 `InfluenceMergeSystem.ApplySaveState(...)`。
- 兼容策略：当字段缺失（旧存档 -> `-1`）时，`ApplySaveState` 将 countdown 设为 `scanInterval`，避免读档后立刻扫描。

# ✅ T21：Challenge UI（Preview 成功率显示 %）
**Status**: DONE（P3）  
**Priority**: P3  
**Milestone**: M4  
**Owner**: Codex

## UI Note
- 显示位置：`Assets/Scripts/Runtime/UI/StationView.cs` 的 `BuildLegacyPreviewText(...)`（同一 preview 文本块内新增一行）。
- 格式：`Success: XX%`，百分比来自 `RecipePreviewResult.challengeSuccessRate`，按 `Mathf.RoundToInt(rate * 100f)` 四舍五入。
- 规则：仅当匹配 recipe 含 `challenges` 时显示；无 challenge 时不显示该行。

# ✅ T22：core/mod/patch layer（内容分层加载）
**Status**: DONE（P3）  
**Priority**: P3  
**Milestone**: M4–M5  
**Owner**: Codex

## Conventions + Determinism
- 目录约定：
  - `Assets/StreamingAssets/content/base/*.json`（core）
  - `Assets/StreamingAssets/content/mods/<modId>/*.json`
  - `Assets/StreamingAssets/content/patches/<patchId>/*.json`
- 包加载顺序（确定性）：`base` → `mods`（`modId` 字典序）→ `patches`（`patchId` 字典序）
- 包内文件顺序（确定性）：`*.json` 按文件名字典序加载（忽略 `manifest.json`）

## Supported Ops
- 条目级：`id`（必填），`$extends`（兼容旧字段 `extends`）
- 字段级：`$append` / `$add` / `$remove` / `$replace`（并保留旧语法 `field: { \"$add\": ... }` 兼容）
- 语义：
  - 目标 id 已存在：在现有条目上按顺序应用 patch
  - 目标 id 不存在且 `$extends` 存在：克隆 base 后应用 patch
  - 目标 id 不存在且无 `$extends`：按新条目处理（后续由内容校验保证必填字段）
  - 列表 `$add`：对象优先按 `id` 去重；无 `id` 时按值去重
  - 列表 `$remove`：支持按对象 `id` 或按精确值移除

## Implementation Note
- 入口：`Assets/Scripts/Runtime/Content/ContentLoader.cs`
  - 新增 `LoadFromPath(string contentRoot)`（`LoadFromStreamingAssets()` 调用该入口）
  - `DiscoverPackages(...)` 固化分层顺序
  - seasons/influences 也接入分层文件扫描（保留 root 文件回退兼容）

# ✅ T23：Season Copy 完整测试覆盖
**Status**: DONE（P3）  
**Priority**: P3  
**Milestone**: M2  
**Owner**: Codex

## Test Note
- 新增 `Assets/Tests/EditMode/SeasonCopyEditModeTests.cs`，覆盖 6 条回归：
  - `SeasonCopy_CopyIsGeneratedOrIdentifiable`
  - `SeasonCopy_CopyCanBeConsumedByRecipe`
  - `SeasonCopy_OriginalCannotBeConsumed`
  - `SeasonCopy_OriginalRemainsAfterRecipeUsingCopy`
  - `SeasonCopy_SaveLoad_PreservesOriginalAndCopySemantics`
  - `SeasonCopy_Determinism_SameSetupSameOutcome`
- 语义锚点：`time_passes` 原件保持 `Locked`，`time_passes_copy` 作为可消费季节输入；验证 Save/Load 与确定性一致。

# ✅ T24：Bootstrap Demo 一键 Reset 幂等
**Status**: DONE（P4）  
**Priority**: P4  
**Milestone**: M2  
**Owner**: Codex

## Reset Entry Point
- 方法：`Assets/Scripts/Runtime/UI/TableRoot.cs` → `ResetToInitialState()`
- UI 按钮：同文件 `EnsureTimeControlButtons()` 创建并绑定 `ResetButton`（HUD ButtonsRow）
- 核心重置：`Assets/Scripts/Runtime/Systems/DemoResetSystem.cs` → `ResetToInitialState(...)`
  - 清空 table / pending queue（pending+executed）/ induce throttle / deck runtime / influence merge scan countdown
  - `RunLoopSystem` 重置到 SelectingLegacy 并重新 StartRun（default legacy start）
  - RNG 采用 legacyId 派生 deterministic seed，重复 Reset 结果一致
