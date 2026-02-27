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
    public sealed class RunLoopEditModeTests
    {
        [Test]
        public void RunLoop_NewGame_DefaultLegacy_StartsSelectingLegacy()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = new RunLoopSystem(content, table);

            Assert.AreEqual(RunState.SelectingLegacy, runLoop.State);
            Assert.AreEqual("aspirant", runLoop.CurrentLegacyId);
            Assert.IsFalse(runLoop.LegacyStartApplied);
            Assert.IsEmpty(table.AllCards);
        }

        [Test]
        public void RunLoop_StartRun_AppliesLegacyExactlyOnce()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = new RunLoopSystem(content, table);

            var firstStart = runLoop.StartRun("aspirant", 0, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    table.SpawnCard(definitionId, Vector2.zero, sourceType: "legacy", sourceId: "aspirant");
                }
            });
            var cardCountAfterFirstStart = table.AllCards.Count;
            var secondStart = runLoop.StartRun("aspirant", 0, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    table.SpawnCard(definitionId, Vector2.zero, sourceType: "legacy", sourceId: "aspirant");
                }
            });

            Assert.IsTrue(firstStart);
            Assert.AreEqual(RunState.Playing, runLoop.State);
            Assert.IsTrue(runLoop.LegacyStartApplied);
            Assert.Greater(cardCountAfterFirstStart, 0);
            Assert.IsFalse(secondStart);
            Assert.AreEqual(cardCountAfterFirstStart, table.AllCards.Count);
        }

        [Test]
        public void RunLoop_SaveLoad_RestoresPlayingState()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = new RunLoopSystem(content, table);
            runLoop.StartRun("aspirant", 0, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    table.SpawnCard(definitionId, Vector2.zero, sourceType: "legacy", sourceId: "aspirant");
                }
            });

            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => table.AllCards,
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                runLoopStateProvider: () => runLoop.CreateSaveState());

            try
            {
                saveSystem.Save();
                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loaded);

                var restoredTable = new TableSystem(content);
                RestoreCards(restoredTable, loaded.cards);
                var restoredRunLoop = new RunLoopSystem(content, restoredTable);
                restoredRunLoop.ApplySaveData(loaded, currentCycleCount: 0);

                Assert.AreEqual(RunState.Playing, restoredRunLoop.State);
                Assert.AreEqual("aspirant", restoredRunLoop.CurrentLegacyId);
                Assert.IsTrue(restoredRunLoop.LegacyStartApplied);
                Assert.IsTrue(string.IsNullOrWhiteSpace(restoredRunLoop.CurrentEndingId));
                Assert.IsFalse(restoredRunLoop.StartRun("aspirant", 0, (_, _) => { }));
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        [Test]
        public void Ending_Arrested_TriggersOnlyAfterGrace()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = StartRun(content, table);

            table.SpawnCard("raid", Vector2.zero, explicitInstanceId: "loss_1");
            runLoop.Tick(10f, currentCycleCount: 0);
            Assert.AreEqual(RunState.Playing, runLoop.State);

            runLoop.Tick(4.9f, currentCycleCount: 0);
            Assert.AreEqual(RunState.Playing, runLoop.State);

            runLoop.Tick(0.2f, currentCycleCount: 0);
            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("arrested", runLoop.CurrentEndingId);
        }

        [Test]
        public void Ending_Arrested_CancelsIfLossRemovedBeforeGrace()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = StartRun(content, table);

            var firstLoss = table.SpawnCard("raid", Vector2.zero, explicitInstanceId: "loss_first");
            runLoop.Tick(8f, currentCycleCount: 0);
            Assert.AreEqual(RunState.Playing, runLoop.State);
            Assert.Greater(runLoop.LossGraceElapsedSec, 0f);

            table.DestroyCard(firstLoss.instanceId);
            runLoop.Tick(0.1f, currentCycleCount: 0);
            Assert.That(runLoop.LossGraceElapsedSec, Is.EqualTo(0f).Within(0.0001f));
            Assert.AreEqual(RunState.Playing, runLoop.State);

            table.SpawnCard("raid", Vector2.zero, explicitInstanceId: "loss_second");
            runLoop.Tick(14f, currentCycleCount: 0);
            Assert.AreEqual(RunState.Playing, runLoop.State);
            runLoop.Tick(1.1f, currentCycleCount: 0);
            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("arrested", runLoop.CurrentEndingId);
        }

        [Test]
        public void Ending_Despair_DreadCountIncrementsOnTimePassesAndTriggersAt3()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = StartRun(content, table);

            table.SpawnCard("dread", Vector2.zero, explicitInstanceId: "dread_1");
            table.SpawnCard("dread", Vector2.zero, explicitInstanceId: "dread_2");
            table.SpawnCard("dread", Vector2.zero, explicitInstanceId: "dread_3");

            runLoop.Tick(0f, currentCycleCount: 1);
            Assert.AreEqual(1, runLoop.DreadCount);
            Assert.AreEqual(2, table.AllCards.Count(card => card.defId == "dread"));
            Assert.AreEqual(RunState.Playing, runLoop.State);

            runLoop.Tick(0f, currentCycleCount: 2);
            Assert.AreEqual(2, runLoop.DreadCount);
            Assert.AreEqual(1, table.AllCards.Count(card => card.defId == "dread"));
            Assert.AreEqual(RunState.Playing, runLoop.State);

            runLoop.Tick(0f, currentCycleCount: 3);
            Assert.AreEqual(3, runLoop.DreadCount);
            Assert.AreEqual(0, table.AllCards.Count(card => card.defId == "dread"));
            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("despair", runLoop.CurrentEndingId);
        }

        [Test]
        public void Ending_Fascinated_FascinationCountIncrementsOnTimePassesAndTriggersAt3()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = StartRun(content, table);

            table.SpawnCard("fascination", Vector2.zero, explicitInstanceId: "fascination_1");
            table.SpawnCard("fascination", Vector2.zero, explicitInstanceId: "fascination_2");
            table.SpawnCard("fascination", Vector2.zero, explicitInstanceId: "fascination_3");

            runLoop.Tick(0f, currentCycleCount: 1);
            runLoop.Tick(0f, currentCycleCount: 2);
            Assert.AreEqual(2, runLoop.FascinationCount);
            Assert.AreEqual(RunState.Playing, runLoop.State);

            runLoop.Tick(0f, currentCycleCount: 3);
            Assert.AreEqual(3, runLoop.FascinationCount);
            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("fascinated", runLoop.CurrentEndingId);
        }

        [Test]
        public void Ending_Ascension_WinTriggersOnVictoryTag()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = StartRun(content, table);

            table.SpawnCard("victory_mark", Vector2.zero, explicitInstanceId: "victory_1");
            runLoop.Tick(0.1f, currentCycleCount: 0);

            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("ascension_minor", runLoop.CurrentEndingId);
        }

        [Test]
        public void SaveLoad_RestoresEndingState_AndDoesNotRetrigger()
        {
            var content = BuildRunLoopContent();
            var table = new TableSystem(content);
            var runLoop = StartRun(content, table);

            var triggeredCount = 0;
            runLoop.EndingTriggered += _ => triggeredCount += 1;
            table.SpawnCard("victory_mark", Vector2.zero, explicitInstanceId: "victory_1");
            runLoop.Tick(0.1f, currentCycleCount: 0);
            Assert.AreEqual(1, triggeredCount);
            Assert.AreEqual(RunState.Ending, runLoop.State);

            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => table.AllCards,
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                runLoopStateProvider: () => runLoop.CreateSaveState());

            try
            {
                saveSystem.Save();
                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loaded);

                var restoredTable = new TableSystem(content);
                RestoreCards(restoredTable, loaded.cards);
                var restoredRunLoop = new RunLoopSystem(content, restoredTable);
                var restoredTriggerCount = 0;
                restoredRunLoop.EndingTriggered += _ => restoredTriggerCount += 1;
                restoredRunLoop.ApplySaveData(loaded, currentCycleCount: 0);
                restoredRunLoop.Tick(1f, currentCycleCount: 10);

                Assert.AreEqual(RunState.Ending, restoredRunLoop.State);
                Assert.AreEqual("ascension_minor", restoredRunLoop.CurrentEndingId);
                Assert.AreEqual(0, restoredTriggerCount);
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        private static RunLoopSystem StartRun(ContentDatabase content, TableSystem table)
        {
            var runLoop = new RunLoopSystem(content, table);
            var started = runLoop.StartRun("aspirant", 0, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    table.SpawnCard(definitionId, Vector2.zero, sourceType: "legacy", sourceId: "aspirant");
                }
            });

            Assert.IsTrue(started);
            Assert.AreEqual(RunState.Playing, runLoop.State);
            return runLoop;
        }

        private static void RestoreCards(TableSystem table, IEnumerable<CardSave> cards)
        {
            foreach (var savedCard in cards ?? Array.Empty<CardSave>())
            {
                if (savedCard == null)
                {
                    continue;
                }

                table.SpawnCard(
                    savedCard.defId,
                    savedCard.position.ToUnity(),
                    savedCard.stackCount,
                    explicitInstanceId: savedCard.instanceId,
                    remainingLifetime: savedCard.remainingLifetime,
                    state: savedCard.state,
                    sourceType: savedCard.sourceType,
                    sourceId: savedCard.sourceId,
                    overridesDelta: savedCard.overridesDelta);
            }
        }

        private static ContentDatabase BuildRunLoopContent()
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["note"] = Card("note", "resource"),
                ["tool_pen"] = Card("tool_pen", "tool"),
                ["coin"] = Card("coin", "money"),
                ["mood_1"] = Card("mood_1", "mood"),
                ["raid"] = Card("raid", "loss"),
                ["dread"] = Card("dread", "dread"),
                ["fascination"] = Card("fascination", "fascination"),
                ["victory_mark"] = Card("victory_mark", "victory")
            };

            var legacies = new Dictionary<string, LegacyDefinition>(StringComparer.Ordinal)
            {
                ["aspirant"] = new LegacyDefinition
                {
                    id = "aspirant",
                    title = "Aspirant",
                    startingElements = new List<LegacyStartEntry>
                    {
                        new() { id = "note", count = 1 },
                        new() { id = "tool_pen", count = 1 },
                        new() { id = "coin", count = 1 }
                    }
                }
            };

            var endings = new Dictionary<string, EndingDefinition>(StringComparer.Ordinal)
            {
                ["arrested"] = new EndingDefinition
                {
                    id = "arrested",
                    title = "Arrested",
                    outcome = "loss",
                    summaryText = "The law catches up.",
                    triggerType = "tag_grace",
                    triggerTag = "loss",
                    graceSec = 15f
                },
                ["despair"] = new EndingDefinition
                {
                    id = "despair",
                    title = "Despair",
                    outcome = "loss",
                    summaryText = "Dread wins.",
                    triggerType = "counter_threshold",
                    triggerCounter = "dreadCount",
                    threshold = 3
                },
                ["fascinated"] = new EndingDefinition
                {
                    id = "fascinated",
                    title = "Fascinated",
                    outcome = "loss",
                    summaryText = "Fascination wins.",
                    triggerType = "counter_threshold",
                    triggerCounter = "fascinationCount",
                    threshold = 3
                },
                ["ascension_minor"] = new EndingDefinition
                {
                    id = "ascension_minor",
                    title = "Ascension",
                    outcome = "win",
                    summaryText = "Victory achieved.",
                    triggerType = "tag_present",
                    triggerTag = "victory"
                }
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
                new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                legacies,
                endings);
        }

        private static CardDefinition Card(string id, string tag)
        {
            return new CardDefinition
            {
                id = id,
                label = id,
                tags = new List<string> { tag },
                aspects = new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = true,
                maxStack = 99
            };
        }

        private static void DeleteSaveFile(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
