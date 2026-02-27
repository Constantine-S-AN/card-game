using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class InvestigationEditModeTests
    {
        [Test]
        public void HeatPresent_SpawnsInvestigation()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            table.SpawnCard("notoriety_1", Vector2.zero, explicitInstanceId: "n_1");

            var isRunning = false;
            var started = false;
            var spawner = new WorldThreatSpawner(
                content,
                table,
                new EventBus(),
                _ => isRunning,
                _ =>
                {
                    started = true;
                    isRunning = true;
                    return true;
                },
                () => false,
                () => Vector2.zero,
                (defId, pos, sourceType, sourceId) => table.SpawnCard(defId, pos, sourceType: sourceType, sourceId: sourceId));

            spawner.Update(0.1f);

            Assert.IsTrue(started);
        }

        [Test]
        public void Seize_PullsNotoriety_ProducesEvidence_AndIncrementsCounter()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            var greedy = new GreedyCaptureSystem();
            var runtime = NewRuntime();

            table.SpawnCard("mystique_1", Vector2.zero, explicitInstanceId: "m_1");
            table.SpawnCard("notoriety_1", Vector2.zero, explicitInstanceId: "n_1");

            var slotStates = new Dictionary<string, TestSlotState>(StringComparer.Ordinal)
            {
                ["seize"] = new TestSlotState { definition = BuildSeizeSlot(), active = true }
            };

            greedy.Tick(
                0.5f,
                BuildGreedySlots(slotStates),
                slot => BuildCandidates(content, table, slot, slotStates),
                (slot, candidate) => CaptureIntoSlot(table, slotStates, slot, candidate));

            Assert.IsNotNull(slotStates["seize"].currentCard);
            Assert.AreEqual("notoriety_1", slotStates["seize"].currentCard.defId);

            var plan = runner.ExecuteEffects(
                runtime,
                BuildSlotInputs(slotStates),
                BuildTrackingTickEffects(),
                "phase:tracking/onTick",
                "phase:tracking/onTick:1");

            ApplyExecutionPlan(table, slotStates, plan);
            runner.CommitStage(runtime, plan);

            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "notoriety_1"));
            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "mystique_1"));
            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "evidence_1"));
            Assert.AreEqual(1, runtime.counters["evidenceCount"]);
        }

        [Test]
        public void Seize_PullsMystique_WhenNoNotoriety()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            var greedy = new GreedyCaptureSystem();
            var runtime = NewRuntime();

            table.SpawnCard("mystique_1", Vector2.zero, explicitInstanceId: "m_1");

            var slotStates = new Dictionary<string, TestSlotState>(StringComparer.Ordinal)
            {
                ["seize"] = new TestSlotState { definition = BuildSeizeSlot(), active = true }
            };

            greedy.Tick(
                0.5f,
                BuildGreedySlots(slotStates),
                slot => BuildCandidates(content, table, slot, slotStates),
                (slot, candidate) => CaptureIntoSlot(table, slotStates, slot, candidate));

            Assert.IsNotNull(slotStates["seize"].currentCard);
            Assert.AreEqual("mystique_1", slotStates["seize"].currentCard.defId);

            var plan = runner.ExecuteEffects(
                runtime,
                BuildSlotInputs(slotStates),
                BuildTrackingTickEffects(),
                "phase:tracking/onTick",
                "phase:tracking/onTick:1");

            ApplyExecutionPlan(table, slotStates, plan);
            runner.CommitStage(runtime, plan);

            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "mystique_1"));
            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "evidence_1"));
            Assert.AreEqual(0, runtime.counters["evidenceCount"]);
        }

        [Test]
        public void Cover_ConsumesCoin_DecrementsEvidenceCounter()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            var greedy = new GreedyCaptureSystem();
            var runtime = NewRuntime();
            runtime.counters["evidenceCount"] = 2;

            table.SpawnCard("coin", Vector2.zero, explicitInstanceId: "c_1");

            var slotStates = new Dictionary<string, TestSlotState>(StringComparer.Ordinal)
            {
                ["cover"] = new TestSlotState { definition = BuildCoverSlot(), active = true }
            };

            greedy.Tick(
                0.5f,
                BuildGreedySlots(slotStates),
                slot => BuildCandidates(content, table, slot, slotStates),
                (slot, candidate) => CaptureIntoSlot(table, slotStates, slot, candidate));

            Assert.IsNotNull(slotStates["cover"].currentCard);
            Assert.AreEqual("coin", slotStates["cover"].currentCard.defId);

            var plan = runner.ExecuteEffects(
                runtime,
                BuildSlotInputs(slotStates),
                BuildTrackingTickEffects(),
                "phase:tracking/onTick",
                "phase:tracking/onTick:1");

            ApplyExecutionPlan(table, slotStates, plan);
            runner.CommitStage(runtime, plan);

            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "coin"));
            Assert.AreEqual(1, runtime.counters["evidenceCount"]);
        }

        [Test]
        public void Raid_TriggersAtThreshold_SpawnsRaidAndSetsLossFlag()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            var runtime = NewRuntime();
            runtime.counters["evidenceCount"] = 3;
            runtime.counters["raidThreshold"] = 3;

            var shouldRaid = runner.EvaluateConditionNow(
                new SituationCondition
                {
                    type = "counterAtLeast",
                    counter = "evidenceCount",
                    value = 3
                },
                runtime);

            Assert.IsTrue(shouldRaid);

            var raidPlan = runner.ExecuteEffects(
                runtime,
                new List<RecipeInputSlot>(),
                BuildRaidOnEnterEffects(),
                "phase:raid/onEnter",
                "phase:raid/onEnter:0");

            ApplyExecutionPlan(table, new Dictionary<string, TestSlotState>(StringComparer.Ordinal), raidPlan);

            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "raid"));
            Assert.IsTrue(table.AllCards.Any(card =>
                content.ResolveCardLike(card.defId, out var definition)
                && (definition.tags ?? new List<string>()).Contains("loss")));
        }

        [Test]
        public void SaveLoad_ContinuesInvestigationState()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            table.SpawnCard("evidence_1", Vector2.zero, explicitInstanceId: "e_1");

            var running = new RunningSituation
            {
                stationId = "station_investigation",
                verbId = "investigation",
                situationId = "investigation_case",
                currentPhaseId = "tracking",
                phaseTicksDone = 2,
                tickSec = 10f,
                totalTicks = 6,
                ticksDone = 2,
                elapsedSec = 4f,
                nextTickTime = 6f,
                counters = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["evidenceCount"] = 2,
                    ["raidThreshold"] = 3
                },
                committedStageKeys = new List<string> { "phase:tracking/onEnter:0" },
                locked = true
            };

            SaveData loaded = null;
            var save = new SaveSystem(
                () => table.AllCards,
                () => new[] { running },
                () => 25f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload);

            try
            {
                save.Save();
                Assert.IsTrue(save.Load());
                Assert.NotNull(loaded);
                Assert.NotNull(loaded.situations);

                var restored = loaded.situations.FirstOrDefault(item => item.situationId == "investigation_case");
                Assert.NotNull(restored);
                Assert.AreEqual("tracking", restored.currentPhaseId);
                Assert.AreEqual(2, restored.phaseTicksDone);
                Assert.That(restored.nextTickTime, Is.EqualTo(6f).Within(0.001f));
                Assert.AreEqual(2, restored.counters["evidenceCount"]);
                Assert.AreEqual(3, restored.counters["raidThreshold"]);
            }
            finally
            {
                if (File.Exists(save.SavePath))
                {
                    File.Delete(save.SavePath);
                }
            }
        }

        private static SituationRunner BuildRunner(ContentDatabase content, TableSystem table)
        {
            return new SituationRunner(
                content,
                new RecipeEngine(content, _ => true),
                table,
                () => table.AllCards,
                () => new Dictionary<string, int>(StringComparer.Ordinal));
        }

        private static RunningSituation NewRuntime()
        {
            return new RunningSituation
            {
                counters = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["evidenceCount"] = 0,
                    ["raidThreshold"] = 3
                },
                committedStageKeys = new List<string>()
            };
        }

        private static SlotDefinition BuildSeizeSlot()
        {
            return new SlotDefinition
            {
                id = "seize",
                label = "Seize",
                maxCards = 1,
                requiredTagsAny = new List<string> { "notoriety", "mystique" },
                requiredTagsAll = new List<string>(),
                forbiddenTagsAny = new List<string>(),
                minAspects = new Dictionary<string, int>(StringComparer.Ordinal),
                greedy = true,
                greedyIntervalSec = 0.5f,
                greedyPriorityTags = new List<string> { "notoriety", "mystique" },
                stealFromNonLockedSlots = false,
                greedyMaxPerTick = 1
            };
        }

        private static SlotDefinition BuildCoverSlot()
        {
            return new SlotDefinition
            {
                id = "cover",
                label = "Cover",
                maxCards = 1,
                requiredTagsAny = new List<string> { "money", "resource" },
                requiredTagsAll = new List<string>(),
                forbiddenTagsAny = new List<string>(),
                minAspects = new Dictionary<string, int>(StringComparer.Ordinal),
                greedy = true,
                greedyIntervalSec = 0.5f,
                greedyPriorityTags = new List<string> { "money", "resource" },
                stealFromNonLockedSlots = false,
                greedyMaxPerTick = 1
            };
        }

        private static List<GreedySlotRuntime> BuildGreedySlots(IReadOnlyDictionary<string, TestSlotState> slotStates)
        {
            var slots = new List<GreedySlotRuntime>();
            foreach (var pair in slotStates.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var slotId = pair.Key;
                var state = pair.Value;
                slots.Add(new GreedySlotRuntime
                {
                    stationId = "station_investigation",
                    slotId = slotId,
                    definition = state.definition,
                    IsActive = () => state.active,
                    IsFull = () => state.currentCard != null,
                    context = slotId
                });
            }

            return slots;
        }

        private static List<GreedyCandidateRuntime> BuildCandidates(
            ContentDatabase content,
            TableSystem table,
            GreedySlotRuntime slot,
            IReadOnlyDictionary<string, TestSlotState> slotStates)
        {
            var slotId = slot.context as string ?? string.Empty;
            var candidates = new List<GreedyCandidateRuntime>();
            foreach (var card in table.AllCards)
            {
                if (card == null || !content.ResolveCardLike(card.defId, out var definition))
                {
                    continue;
                }

                var isInSlot = card.state == CardRuntimeState.InSlot || card.state == CardRuntimeState.Locked;
                var inTargetSlot = false;
                if (slotStates.TryGetValue(slotId, out var state)
                    && state.currentCard != null
                    && string.Equals(state.currentCard.instanceId, card.instanceId, StringComparison.Ordinal))
                {
                    inTargetSlot = true;
                }

                candidates.Add(new GreedyCandidateRuntime
                {
                    instanceId = card.instanceId,
                    state = card.state,
                    sourceType = card.sourceType,
                    isLocked = card.state == CardRuntimeState.Locked,
                    isInSlot = isInSlot,
                    isInTargetSlot = inTargetSlot,
                    isFromRunningStation = false,
                    sourcePriority = isInSlot ? 1 : 0,
                    stackCount = Mathf.Max(1, card.stackCount),
                    tags = definition.tags != null ? new List<string>(definition.tags) : new List<string>(),
                    aspects = definition.aspects != null
                        ? new Dictionary<string, int>(definition.aspects, StringComparer.Ordinal)
                        : new Dictionary<string, int>(StringComparer.Ordinal)
                });
            }

            return candidates;
        }

        private static bool CaptureIntoSlot(
            TableSystem table,
            IDictionary<string, TestSlotState> slotStates,
            GreedySlotRuntime slot,
            GreedyCandidateRuntime candidate)
        {
            var slotId = slot.context as string ?? string.Empty;
            if (!slotStates.TryGetValue(slotId, out var state) || state.currentCard != null)
            {
                return false;
            }

            if (!table.TryGetCard(candidate.instanceId, out var card) || card == null)
            {
                return false;
            }

            state.currentCard = card;
            table.SetCardState(card.instanceId, CardRuntimeState.InSlot);
            return true;
        }

        private static List<RecipeInputSlot> BuildSlotInputs(IReadOnlyDictionary<string, TestSlotState> slotStates)
        {
            var inputs = new List<RecipeInputSlot>();
            foreach (var pair in slotStates.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var slotId = pair.Key;
                var state = pair.Value;
                inputs.Add(new RecipeInputSlot
                {
                    slotId = slotId,
                    card = state.currentCard
                });
            }

            return inputs;
        }

        private static void ApplyExecutionPlan(
            TableSystem table,
            IDictionary<string, TestSlotState> slotStates,
            SituationExecutionPlan plan)
        {
            foreach (var consumeOneId in plan.consumeOneInstanceIds ?? new List<string>())
            {
                foreach (var slot in slotStates.Values)
                {
                    if (slot.currentCard == null
                        || !string.Equals(slot.currentCard.instanceId, consumeOneId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    slot.currentCard = null;
                    break;
                }

                if (table.TryGetCard(consumeOneId, out var consumeCard) && consumeCard != null)
                {
                    table.ConsumeOne(consumeCard);
                }
            }

            foreach (var consumedId in plan.consumedInstanceIds ?? new List<string>())
            {
                foreach (var slot in slotStates.Values)
                {
                    if (slot.currentCard == null
                        || !string.Equals(slot.currentCard.instanceId, consumedId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    slot.currentCard = null;
                    break;
                }

                table.DestroyCard(consumedId);
            }

            foreach (var spawn in plan.spawned ?? new List<RecipeResult.SpawnEntry>())
            {
                if (spawn == null)
                {
                    continue;
                }

                var count = Mathf.Max(1, spawn.count);
                for (var index = 0; index < count; index += 1)
                {
                    table.SpawnCard(spawn.defId, Vector2.zero, sourceType: "test", sourceId: "investigation");
                }
            }
        }

        private static List<SituationEffect> BuildTrackingTickEffects()
        {
            return new List<SituationEffect>
            {
                new()
                {
                    type = "consumeInputOne",
                    byTag = new List<string> { "resource", "money" },
                    byId = new List<string>(),
                    counter = "evidenceCount",
                    delta = -1,
                    minValue = 0
                },
                new()
                {
                    type = "consumeInputOne",
                    byTag = new List<string> { "notoriety" },
                    byId = new List<string>(),
                    onCaptured = new List<SituationEffect>
                    {
                        new()
                        {
                            type = "spawnCard",
                            to = "table",
                            cardId = "evidence_1",
                            count = 1
                        },
                        new()
                        {
                            type = "addCounter",
                            counter = "evidenceCount",
                            delta = 1
                        }
                    }
                },
                new()
                {
                    type = "consumeInputOne",
                    byTag = new List<string> { "mystique" },
                    byId = new List<string>()
                }
            };
        }

        private static List<SituationEffect> BuildRaidOnEnterEffects()
        {
            return new List<SituationEffect>
            {
                new()
                {
                    type = "spawnCard",
                    to = "table",
                    cardId = "raid",
                    count = 1
                }
            };
        }

        private static ContentDatabase BuildContent()
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["mystique_1"] = Card("mystique_1", new[] { "mystique", "heat" }, new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["mystique"] = 1,
                    ["heat"] = 1
                }),
                ["notoriety_1"] = Card("notoriety_1", new[] { "notoriety", "heat" }, new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["notoriety"] = 1,
                    ["heat"] = 2
                }),
                ["evidence_1"] = Card("evidence_1", new[] { "evidence", "heat" }, new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["evidence"] = 1,
                    ["heat"] = 1
                }),
                ["coin"] = Card("coin", new[] { "resource", "money" }, new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["resource"] = 1,
                    ["money"] = 1
                }),
                ["raid"] = Card("raid", new[] { "raid", "loss" }, new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["loss"] = 1
                }, stackable: false, maxStack: 1),
                ["hunter_1"] = Card("hunter_1", new[] { "hunter" }, new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["hunter"] = 1
                }, stackable: false, maxStack: 1)
            };

            return new ContentDatabase(
                cards,
                new Dictionary<string, VerbDefinition>(StringComparer.Ordinal),
                new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal),
                new Dictionary<string, DeckDefinition>(StringComparer.Ordinal),
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                new WorldDefinition(),
                new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal),
                threats: BuildThreats());
        }

        private static List<ThreatDefinition> BuildThreats()
        {
            return new List<ThreatDefinition>
            {
                new()
                {
                    id = "investigation",
                    label = "Investigation",
                    triggerIfAnyTagsOnTable = new List<string> { "heat", "evidence", "notoriety", "mystique" },
                    situationId = "investigation_case",
                    spawnCardId = "hunter_1",
                    activeIfAnyTagsOnTable = new List<string> { "hunter" }
                }
            };
        }

        private static CardDefinition Card(
            string id,
            IEnumerable<string> tags,
            Dictionary<string, int> aspects,
            bool stackable = true,
            int maxStack = 99)
        {
            return new CardDefinition
            {
                id = id,
                label = id,
                tags = tags != null ? new List<string>(tags) : new List<string>(),
                aspects = aspects ?? new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = stackable,
                maxStack = maxStack
            };
        }

        private sealed class TestSlotState
        {
            public bool active;
            public SlotDefinition definition = new();
            public CardInstance currentCard;
        }
    }
}
