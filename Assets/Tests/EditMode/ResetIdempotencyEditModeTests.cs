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
    public sealed class ResetIdempotencyEditModeTests
    {
        private const string LegacyId = "aspirant";
        private const string SeasonId = "season_alpha";
        private const string SeasonDeckId = "season_deck";
        private const string DemoDeckId = "demo_deck";
        private const string DeckCardId = "deck_card";
        private const float DemoDeckDrawEverySec = 7f;
        private const float DemoDeckCooldownSec = 30f;

        [Test]
        public void Reset_CalledTwice_ResultsIdentical()
        {
            var context = BuildContext();
            SeedDirtyState(context);

            var firstReset = ApplyReset(context);
            var firstDigest = BuildDigest(context);

            var secondReset = ApplyReset(context);
            var secondDigest = BuildDigest(context);

            Assert.AreEqual(firstReset.worldCycleCount, secondReset.worldCycleCount);
            Assert.AreEqual(firstReset.legacyId, secondReset.legacyId);
            Assert.AreEqual(RunState.Playing, secondReset.runState);
            Assert.AreEqual(firstDigest, secondDigest);
        }

        [Test]
        public void Reset_ClearsPendingEventQueue()
        {
            var context = BuildContext();
            SeedDirtyState(context);

            Assert.Greater(context.pendingEventQueue.ExportPendingEvents().Count, 0);
            Assert.Greater(context.pendingEventQueue.ExportExecutedKeys().Count, 0);

            ApplyReset(context);

            Assert.AreEqual(0, context.pendingEventQueue.ExportPendingEvents().Count);
            Assert.AreEqual(0, context.pendingEventQueue.ExportExecutedKeys().Count);
        }

        [Test]
        public void Reset_ClearsInduceThrottleState()
        {
            var context = BuildContext();
            SeedDirtyState(context);

            Assert.Greater(context.induceThrottleState.ExportGlobalCountsByKey().Count, 0);
            Assert.Greater(context.induceThrottleState.ExportCooldownUntilByKey().Count, 0);

            ApplyReset(context);

            Assert.AreEqual(0, context.induceThrottleState.ExportGlobalCountsByKey().Count);
            Assert.AreEqual(0, context.induceThrottleState.ExportCooldownUntilByKey().Count);
        }

        [Test]
        public void Reset_ClearsDeckCountdownsAndDoesNotInjectImmediately()
        {
            var context = BuildContext();
            SeedDirtyState(context);

            ApplyReset(context);

            var demoDeck = context.deckManager.ExportState()
                .Single(item => item != null && string.Equals(item.deckId, DemoDeckId, StringComparison.Ordinal));
            Assert.That(
                demoDeck.countdownSec,
                Is.EqualTo(Mathf.Max(0.1f, Mathf.Max(DemoDeckDrawEverySec, DemoDeckCooldownSec))).Within(0.0001f));
            Assert.AreEqual(0, demoDeck.drawnCount);

            var deckCardsBefore = CountDeckCards(context.tableSystem);
            context.deckManager.Update(0.25f);
            var deckCardsAfter = CountDeckCards(context.tableSystem);
            Assert.AreEqual(deckCardsBefore, deckCardsAfter, "Reset must not inject deck cards immediately.");
        }

        [Test]
        public void Reset_SaveLoad_AfterResetStateStable()
        {
            var context = BuildContext();
            SeedDirtyState(context);
            ApplyReset(context);
            var expectedDigest = BuildDigest(context);

            var savePath = string.Empty;
            try
            {
                var payload = SaveAndLoad(context, out savePath);
                var restored = BuildContext();
                ApplyPayload(restored, payload);

                var restoredDigest = BuildDigest(restored);
                Assert.AreEqual(expectedDigest, restoredDigest);
            }
            finally
            {
                DeleteSaveFile(savePath);
            }
        }

        private static DemoResetResult ApplyReset(TestContext context)
        {
            return DemoResetSystem.ResetToInitialState(
                context.content,
                context.tableSystem,
                context.progressionSystem,
                context.pendingEventQueue,
                context.induceThrottleState,
                context.deckManager,
                context.worldLoopSystem,
                context.runLoopSystem,
                context.influenceMergeSystem,
                context.seededRng,
                context.runLoopSystem.CurrentLegacyId,
                (definitionId, count) => SpawnLegacyCards(context.tableSystem, definitionId, count, context.runLoopSystem.CurrentLegacyId),
                startRunImmediately: true);
        }

        private static void SeedDirtyState(TestContext context)
        {
            if (context.runLoopSystem.State != RunState.Playing)
            {
                context.runLoopSystem.StartRun(
                    LegacyId,
                    context.worldLoopSystem.CreateSaveState().cycleCount,
                    (definitionId, count) => SpawnLegacyCards(context.tableSystem, definitionId, count, LegacyId));
            }

            context.tableSystem.SpawnCard(
                "raid",
                new Vector2(-24f, 12f),
                explicitInstanceId: "loss_seed",
                sourceType: "test_seed",
                sourceId: "reset_t24");
            context.tableSystem.SpawnCard(
                "dread",
                new Vector2(18f, 6f),
                explicitInstanceId: "dread_seed",
                sourceType: "test_seed",
                sourceId: "reset_t24");

            context.runLoopSystem.Tick(4f, currentCycleCount: 2);

            context.pendingEventQueue.Enqueue(new PendingEvent
            {
                key = "t24:pending",
                dueTick = 5,
                type = PendingEventTypes.RunRecipe,
                recipeId = "noop",
                sourceRecipeId = "source",
                stationId = "station",
                verbId = "study",
                situationId = "legacy",
                stageKey = "stage"
            });
            context.pendingEventQueue.Enqueue(new PendingEvent
            {
                key = "t24:executed",
                dueTick = 0,
                type = PendingEventTypes.RunRecipe,
                recipeId = "noop",
                sourceRecipeId = "source",
                stationId = "station",
                verbId = "study",
                situationId = "legacy",
                stageKey = "stage"
            });
            context.pendingEventQueue.Drain(0, _ => true);

            var induceDefinition = new RecipeInduceDefinition
            {
                recipeId = "induced_recipe",
                globalCapPerRun = 3,
                cooldownSec = 12f
            };
            context.induceThrottleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "induced_recipe",
                induceIndex: 0,
                sourceInstanceId: "seed_instance",
                sourceSituationId: "seed_situation",
                currentSimTimeSec: 8f);

            var dirtyDeckState = DemoResetSystem.BuildDefaultDeckStates(context.content);
            var demoDeckSave = dirtyDeckState.FirstOrDefault(item =>
                item != null && string.Equals(item.deckId, DemoDeckId, StringComparison.Ordinal));
            if (demoDeckSave != null)
            {
                demoDeckSave.countdownSec = 0f;
                demoDeckSave.drawnCount = 9;
                demoDeckSave.remainingPool = new List<string> { DeckCardId };
            }

            context.deckManager.ImportState(dirtyDeckState);

            var worldState = context.worldLoopSystem.CreateSaveState() ?? new WorldState();
            worldState.remainingSec = 1f;
            worldState.cycleCount = 6;
            context.worldLoopSystem.ApplySaveState(worldState);
        }

        private static SaveData SaveAndLoad(TestContext context, out string savePath)
        {
            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => context.tableSystem.AllCards,
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => context.progressionSystem.CreateSavePayload(),
                context.eventBus,
                payload => loaded = payload,
                () => context.worldLoopSystem.CreateSaveState(),
                () => context.seededRng.GetState(),
                () => context.deckManager.ExportState(),
                eventQueueTickProvider: () => 0,
                pendingEventsProvider: () => context.pendingEventQueue.ExportPendingEvents(),
                executedEventKeysProvider: () => context.pendingEventQueue.ExportExecutedKeys(),
                induceGlobalCountsProvider: () => context.induceThrottleState.ExportGlobalCountsByKey(),
                induceCooldownUntilProvider: () => context.induceThrottleState.ExportCooldownUntilByKey(),
                runLoopStateProvider: () => context.runLoopSystem.CreateSaveState(),
                influenceMergeScanCountdownProvider: () => context.influenceMergeSystem.CreateSaveState());
            savePath = saveSystem.SavePath;
            saveSystem.Save();
            Assert.IsTrue(saveSystem.Load());
            Assert.NotNull(loaded);
            return loaded;
        }

        private static void ApplyPayload(TestContext context, SaveData payload)
        {
            Assert.NotNull(payload);
            context.seededRng.ApplyState(payload.rngState);
            context.tableSystem.ClearAll();

            foreach (var card in (payload.cards ?? new List<CardSave>())
                         .Where(item => item != null)
                         .OrderBy(item => item.instanceId ?? string.Empty, StringComparer.Ordinal))
            {
                context.tableSystem.SpawnCard(
                    card.defId,
                    card.position.ToUnity(),
                    card.stackCount,
                    card.instanceId,
                    card.remainingLifetime,
                    card.state,
                    card.sourceType,
                    card.sourceId,
                    card.overridesDelta);
            }

            context.progressionSystem.ApplySavePayload(payload.progression ?? new ProgressionSave());
            context.pendingEventQueue.ImportState(payload.pendingEvents, payload.executedEventKeys);
            context.induceThrottleState.ImportState(payload.induceGlobalCountsByKey, payload.induceCooldownUntilByKey);
            context.worldLoopSystem.ApplySaveState(payload.worldState);
            context.deckManager.ImportState(payload.decks);
            context.influenceMergeSystem.ApplySaveState(payload.influenceMergeScanCountdownSec);
            context.runLoopSystem.ApplySaveData(payload, payload.worldState != null ? payload.worldState.cycleCount : 0);
        }

        private static int CountDeckCards(TableSystem tableSystem)
        {
            return tableSystem.AllCards.Count(card =>
                card != null
                && string.Equals(card.sourceType, "deck", StringComparison.Ordinal)
                && string.Equals(card.sourceId, DemoDeckId, StringComparison.Ordinal));
        }

        private static void SpawnLegacyCards(TableSystem tableSystem, string definitionId, int count, string sourceId)
        {
            var normalizedCount = Mathf.Max(1, count);
            for (var index = 0; index < normalizedCount; index += 1)
            {
                tableSystem.SpawnCard(
                    definitionId,
                    new Vector2(index * 12f, -index * 8f),
                    sourceType: "legacy",
                    sourceId: sourceId ?? LegacyId);
            }
        }

        private static string BuildDigest(TestContext context)
        {
            var cards = context.tableSystem.AllCards
                .Where(card => card != null)
                .OrderBy(card => card.instanceId ?? string.Empty, StringComparer.Ordinal)
                .Select(card => $"{card.instanceId}:{card.defId}:{card.state}:{card.sourceType}:{card.sourceId}")
                .ToList();

            var pending = context.pendingEventQueue.ExportPendingEvents()
                .OrderBy(item => item.key ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(item => item.dueTick)
                .Select(item => $"{item.key}:{item.dueTick}:{item.type}:{item.recipeId}")
                .ToList();
            var executed = context.pendingEventQueue.ExportExecutedKeys()
                .OrderBy(item => item ?? string.Empty, StringComparer.Ordinal)
                .ToList();
            var throttleCounts = context.induceThrottleState.ExportGlobalCountsByKey()
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => $"{item.Key}:{item.Value}")
                .ToList();
            var throttleCooldowns = context.induceThrottleState.ExportCooldownUntilByKey()
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => $"{item.Key}:{item.Value:0.###}")
                .ToList();
            var decks = context.deckManager.ExportState()
                .Where(item => item != null)
                .OrderBy(item => item.deckId ?? string.Empty, StringComparer.Ordinal)
                .Select(item =>
                {
                    var pool = (item.remainingPool ?? new List<string>())
                        .OrderBy(value => value ?? string.Empty, StringComparer.Ordinal);
                    return $"{item.deckId}:{item.countdownSec:0.###}:{item.drawnCount}:{string.Join(",", pool)}";
                })
                .ToList();

            var worldState = context.worldLoopSystem.CreateSaveState() ?? new WorldState();
            var runLoop = context.runLoopSystem;
            var rngState = context.seededRng.GetState() ?? new RngState();

            return string.Join(
                "|",
                $"run={runLoop.State}:{runLoop.CurrentLegacyId}:{runLoop.CurrentEndingId}:{runLoop.DreadCount}:{runLoop.FascinationCount}:{runLoop.LossGraceElapsedSec:0.###}:{runLoop.LastProcessedCycleCount}:{runLoop.LegacyStartApplied}",
                $"world={worldState.currentSeasonId}:{worldState.remainingSec:0.###}:{worldState.cycleCount}:{worldState.timePassesSeasonCardInstanceId}",
                $"rng={rngState.seed}:{rngState.callCount}",
                $"cards={string.Join(";", cards)}",
                $"pending={string.Join(";", pending)}",
                $"executed={string.Join(";", executed)}",
                $"induceCounts={string.Join(";", throttleCounts)}",
                $"induceCooldowns={string.Join(";", throttleCooldowns)}",
                $"decks={string.Join(";", decks)}");
        }

        private static void DeleteSaveFile(string savePath)
        {
            if (!string.IsNullOrWhiteSpace(savePath) && File.Exists(savePath))
            {
                File.Delete(savePath);
            }
        }

        private static TestContext BuildContext()
        {
            var content = BuildContent();
            var tableSystem = new TableSystem(content);
            var eventBus = new EventBus();
            var seededRng = new SeededRng(424242);
            var progressionSystem = new ProgressionSystem(content, eventBus);
            var pendingEventQueue = new PendingEventQueue();
            var induceThrottleState = new InduceThrottleState();
            var deckManager = new DeckManager(
                content,
                tableSystem,
                new Rect(-40f, -40f, 80f, 80f),
                () => progressionSystem.GlobalAspects,
                () => tableSystem.AllCards,
                _ => true,
                eventBus,
                (defId, position, sourceType, sourceId) =>
                    tableSystem.SpawnCard(defId, position, sourceType: sourceType, sourceId: sourceId),
                seededRng);
            var worldLoopSystem = new WorldLoopSystem(
                content,
                tableSystem,
                deckManager,
                () => Vector2.zero,
                eventBus,
                seededRng);
            worldLoopSystem.Update(0f);

            var runLoopSystem = new RunLoopSystem(content, tableSystem);
            runLoopSystem.StartRun(
                LegacyId,
                worldLoopSystem.CreateSaveState().cycleCount,
                (definitionId, count) => SpawnLegacyCards(tableSystem, definitionId, count, LegacyId));
            var influenceMergeSystem = new InfluenceMergeSystem(content, tableSystem, eventBus);

            return new TestContext(
                content,
                tableSystem,
                progressionSystem,
                pendingEventQueue,
                induceThrottleState,
                deckManager,
                worldLoopSystem,
                runLoopSystem,
                influenceMergeSystem,
                seededRng,
                eventBus);
        }

        private static ContentDatabase BuildContent()
        {
            var cardsById = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["note"] = CreateCard("note", "resource"),
                ["tool_pen"] = CreateCard("tool_pen", "tool"),
                ["coin"] = CreateCard("coin", "money"),
                ["raid"] = CreateCard("raid", "loss"),
                ["dread"] = CreateCard("dread", "dread"),
                [DeckCardId] = CreateCard(DeckCardId, "deck_tag")
            };

            var decksById = new Dictionary<string, DeckDefinition>(StringComparer.Ordinal)
            {
                [SeasonDeckId] = new DeckDefinition
                {
                    id = SeasonDeckId,
                    type = "seasons",
                    drawEverySec = 9999f,
                    entries = new List<DeckEntry>
                    {
                        new()
                        {
                            cardId = SeasonId,
                            weight = 1,
                            min = 1,
                            max = 1
                        }
                    }
                },
                [DemoDeckId] = new DeckDefinition
                {
                    id = DemoDeckId,
                    type = "cards",
                    drawEverySec = DemoDeckDrawEverySec,
                    cooldownSec = DemoDeckCooldownSec,
                    entries = new List<DeckEntry>
                    {
                        new()
                        {
                            cardId = DeckCardId,
                            weight = 1,
                            min = 1,
                            max = 1
                        }
                    }
                }
            };

            var seasonsById = new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal)
            {
                [SeasonId] = new SeasonDefinition
                {
                    id = SeasonId,
                    label = "Alpha Season",
                    durationSec = 60f,
                    tags = new List<string> { "season" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["season"] = 1
                    }
                }
            };

            var world = new WorldDefinition
            {
                seasonDeckId = SeasonDeckId,
                startSeasonId = SeasonId,
                defaultSeasonDurationSec = 60f
            };

            var legaciesById = new Dictionary<string, LegacyDefinition>(StringComparer.Ordinal)
            {
                [LegacyId] = new LegacyDefinition
                {
                    id = LegacyId,
                    title = "Aspirant",
                    startingElements = new List<LegacyStartEntry>
                    {
                        new()
                        {
                            id = "note",
                            count = 1
                        },
                        new()
                        {
                            id = "tool_pen",
                            count = 1
                        },
                        new()
                        {
                            id = "coin",
                            count = 1
                        }
                    }
                }
            };

            var endingsById = new Dictionary<string, EndingDefinition>(StringComparer.Ordinal)
            {
                ["arrested"] = new EndingDefinition
                {
                    id = "arrested",
                    triggerType = "tag_grace",
                    triggerTag = "loss",
                    graceSec = 15f
                }
            };

            cardsById[SeasonId] = new CardDefinition
            {
                id = SeasonId,
                label = "Season Alpha",
                tags = new List<string> { "season" },
                aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["season"] = 1
                },
                stackable = false
            };

            return new ContentDatabase(
                cardsById,
                new Dictionary<string, VerbDefinition>(StringComparer.Ordinal),
                new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal),
                decksById,
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                world,
                seasonsById,
                new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                legaciesById,
                endingsById);
        }

        private static CardDefinition CreateCard(string id, string tag)
        {
            return new CardDefinition
            {
                id = id,
                label = id,
                tags = new List<string> { tag },
                aspects = new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = false,
                maxStack = 1
            };
        }

        private sealed class TestContext
        {
            public TestContext(
                ContentDatabase content,
                TableSystem tableSystem,
                ProgressionSystem progressionSystem,
                PendingEventQueue pendingEventQueue,
                InduceThrottleState induceThrottleState,
                DeckManager deckManager,
                WorldLoopSystem worldLoopSystem,
                RunLoopSystem runLoopSystem,
                InfluenceMergeSystem influenceMergeSystem,
                SeededRng seededRng,
                EventBus eventBus)
            {
                this.content = content;
                this.tableSystem = tableSystem;
                this.progressionSystem = progressionSystem;
                this.pendingEventQueue = pendingEventQueue;
                this.induceThrottleState = induceThrottleState;
                this.deckManager = deckManager;
                this.worldLoopSystem = worldLoopSystem;
                this.runLoopSystem = runLoopSystem;
                this.influenceMergeSystem = influenceMergeSystem;
                this.seededRng = seededRng;
                this.eventBus = eventBus;
            }

            public ContentDatabase content { get; }
            public TableSystem tableSystem { get; }
            public ProgressionSystem progressionSystem { get; }
            public PendingEventQueue pendingEventQueue { get; }
            public InduceThrottleState induceThrottleState { get; }
            public DeckManager deckManager { get; }
            public WorldLoopSystem worldLoopSystem { get; }
            public RunLoopSystem runLoopSystem { get; }
            public InfluenceMergeSystem influenceMergeSystem { get; }
            public SeededRng seededRng { get; }
            public EventBus eventBus { get; }
        }
    }
}
