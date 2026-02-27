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
    public sealed class InvestigationThreatEditModeTests
    {
        [Test]
        public void HeatCardOnTable_StartsInvestigationThreat()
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
                () => new Vector2(5f, 5f),
                (defId, position, sourceType, sourceId) => table.SpawnCard(defId, position, sourceType: sourceType, sourceId: sourceId));

            spawner.Update(0.1f);

            Assert.IsTrue(started);
            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "hunter_1"));
        }

        [Test]
        public void TickCapturesNotoriety_AndProducesEvidence()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            table.SpawnCard("notoriety_1", Vector2.zero, explicitInstanceId: "n_1");

            var runtime = NewRuntime();
            var plan = runner.ExecuteEffects(runtime, new List<RecipeInputSlot>(), BuildTrackingTickEffects(), "tick", "tick:1");
            runner.CommitStage(runtime, plan);
            ApplySpawnPlan(table, plan.spawned);

            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "notoriety_1"));
            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "evidence_1"));
            Assert.AreEqual(1, runtime.counters["evidenceCount"]);
        }

        [Test]
        public void TickCapturesMystique_WhenNotorietyMissing()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            table.SpawnCard("mystique_1", Vector2.zero, explicitInstanceId: "m_1");

            var runtime = NewRuntime();
            var plan = runner.ExecuteEffects(runtime, new List<RecipeInputSlot>(), BuildTrackingTickEffects(), "tick", "tick:1");
            runner.CommitStage(runtime, plan);
            ApplySpawnPlan(table, plan.spawned);

            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "mystique_1"));
            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "evidence_1"));
            Assert.AreEqual(0, runtime.counters["evidenceCount"]);
        }

        [Test]
        public void LockedOrInSlotNotoriety_IsNotCaptured()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var runner = BuildRunner(content, table);
            table.SpawnCard("notoriety_1", Vector2.zero, explicitInstanceId: "n_locked", state: CardRuntimeState.Locked);
            table.SpawnCard("notoriety_1", Vector2.zero, explicitInstanceId: "n_slot", state: CardRuntimeState.InSlot);

            var runtime = NewRuntime();
            var plan = runner.ExecuteEffects(runtime, new List<RecipeInputSlot>(), BuildTrackingTickEffects(), "tick", "tick:1");
            runner.CommitStage(runtime, plan);
            ApplySpawnPlan(table, plan.spawned);

            Assert.AreEqual(2, table.AllCards.Count(card => card.defId == "notoriety_1"));
            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "evidence_1"));
            Assert.AreEqual(0, runtime.counters["evidenceCount"]);
        }

        [Test]
        public void EvidenceAtThreshold_TriggersRaidAndLossTag()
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

            var raidEffects = new List<SituationEffect>
            {
                new()
                {
                    type = "spawnCard",
                    cardId = "raid",
                    count = 1,
                    to = "table"
                }
            };

            var plan = runner.ExecuteEffects(runtime, new List<RecipeInputSlot>(), raidEffects, "raid", "raid:onEnter");
            ApplySpawnPlan(table, plan.spawned);

            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "raid"));
            Assert.IsTrue(table.AllCards.Any(card =>
                content.ResolveCardLike(card.defId, out var def)
                && (def.tags ?? new List<string>()).Contains("loss")));
        }

        [Test]
        public void SaveLoad_PreservesInvestigationTicksAndEvidence()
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

        private static void ApplySpawnPlan(TableSystem table, IReadOnlyList<RecipeResult.SpawnEntry> spawned)
        {
            foreach (var item in spawned ?? new List<RecipeResult.SpawnEntry>())
            {
                if (item == null)
                {
                    continue;
                }

                var count = Mathf.Max(1, item.count);
                for (var index = 0; index < count; index += 1)
                {
                    table.SpawnCard(item.defId, Vector2.zero, sourceType: "test", sourceId: "spawn");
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

        private static List<SituationEffect> BuildTrackingTickEffects()
        {
            return new List<SituationEffect>
            {
                new()
                {
                    type = "tableCapture",
                    onlyIfNoCaptureYet = true,
                    tagsPriority = new List<string> { "notoriety" },
                    consume = true,
                    onCaptured = new List<SituationEffect>
                    {
                        new()
                        {
                            type = "spawnCard",
                            cardId = "evidence_1",
                            count = 1,
                            to = "table"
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
                    type = "tableCapture",
                    onlyIfNoCaptureYet = true,
                    tagsPriority = new List<string> { "mystique" },
                    consume = true
                }
            };
        }

        private static ContentDatabase BuildContent()
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["mystique_1"] = Card("mystique_1", new[] { "mystique", "heat" }),
                ["notoriety_1"] = Card("notoriety_1", new[] { "notoriety", "heat" }),
                ["evidence_1"] = Card("evidence_1", new[] { "evidence" }),
                ["hunter_1"] = Card("hunter_1", new[] { "hunter" }, stackable: false, maxStack: 1),
                ["raid"] = Card("raid", new[] { "raid", "loss" }, stackable: false, maxStack: 1),
                ["coin"] = Card("coin", new[] { "resource", "money" })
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
            bool stackable = true,
            int maxStack = 99)
        {
            return new CardDefinition
            {
                id = id,
                label = id,
                tags = tags != null ? new List<string>(tags) : new List<string>(),
                aspects = new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = stackable,
                maxStack = maxStack
            };
        }
    }
}
