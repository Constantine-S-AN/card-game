using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class InduceThrottleEditModeTests
    {
        [Test]
        public void InduceThrottle_GlobalCap_SkipsAfterCapReached()
        {
            var throttleState = new InduceThrottleState();
            var induceDefinition = new RecipeInduceDefinition
            {
                recipeId = "target_recipe",
                globalCapPerRun = 1
            };

            var firstAllowed = throttleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "target_recipe",
                0,
                "card_1",
                "situation_a",
                currentSimTimeSec: 5f);
            var secondAllowed = throttleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "target_recipe",
                0,
                "card_2",
                "situation_a",
                currentSimTimeSec: 6f);

            Assert.IsTrue(firstAllowed);
            Assert.IsFalse(secondAllowed);
            var counts = throttleState.ExportGlobalCountsByKey();
            var globalKey = InduceThrottleState.BuildGlobalKey("source_recipe", "target_recipe", 0);
            Assert.AreEqual(1, counts[globalKey]);
        }

        [Test]
        public void InduceThrottle_Cooldown_SkipsUntilCooldownExpires()
        {
            var throttleState = new InduceThrottleState();
            var induceDefinition = new RecipeInduceDefinition
            {
                recipeId = "target_recipe",
                cooldownSec = 10f
            };

            Assert.IsTrue(throttleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "target_recipe",
                1,
                "card_1",
                "situation_a",
                currentSimTimeSec: 20f));
            Assert.IsFalse(throttleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "target_recipe",
                1,
                "card_1",
                "situation_a",
                currentSimTimeSec: 29.999f));
        }

        [Test]
        public void InduceThrottle_Cooldown_AllowsAfterTimePasses()
        {
            var throttleState = new InduceThrottleState();
            var induceDefinition = new RecipeInduceDefinition
            {
                recipeId = "target_recipe",
                cooldownSec = 10f
            };

            Assert.IsTrue(throttleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "target_recipe",
                2,
                "card_1",
                "situation_a",
                currentSimTimeSec: 3f));
            Assert.IsTrue(throttleState.TryConsume(
                induceDefinition,
                "source_recipe",
                "target_recipe",
                2,
                "card_1",
                "situation_a",
                currentSimTimeSec: 13f));
        }

        [Test]
        public void InduceThrottle_SaveLoad_PreservesCountsAndCooldown()
        {
            var originalThrottleState = new InduceThrottleState();
            var cappedDefinition = new RecipeInduceDefinition
            {
                recipeId = "target_cap",
                globalCapPerRun = 1
            };
            var cooldownDefinition = new RecipeInduceDefinition
            {
                recipeId = "target_cooldown",
                cooldownSec = 10f
            };

            Assert.IsTrue(originalThrottleState.TryConsume(
                cappedDefinition,
                "source_recipe",
                "target_cap",
                0,
                "card_cap",
                "situation_a",
                currentSimTimeSec: 100f));
            Assert.IsTrue(originalThrottleState.TryConsume(
                cooldownDefinition,
                "source_recipe",
                "target_cooldown",
                1,
                "card_cooldown",
                "situation_a",
                currentSimTimeSec: 100f));

            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => Array.Empty<CardInstance>(),
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                induceGlobalCountsProvider: () => originalThrottleState.ExportGlobalCountsByKey(),
                induceCooldownUntilProvider: () => originalThrottleState.ExportCooldownUntilByKey());

            try
            {
                saveSystem.Save();
                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loaded);

                var restoredThrottleState = new InduceThrottleState();
                restoredThrottleState.ImportState(
                    loaded.induceGlobalCountsByKey,
                    loaded.induceCooldownUntilByKey);

                Assert.IsFalse(restoredThrottleState.TryConsume(
                    cappedDefinition,
                    "source_recipe",
                    "target_cap",
                    0,
                    "card_cap_2",
                    "situation_a",
                    currentSimTimeSec: 101f));
                Assert.IsFalse(restoredThrottleState.TryConsume(
                    cooldownDefinition,
                    "source_recipe",
                    "target_cooldown",
                    1,
                    "card_cooldown",
                    "situation_a",
                    currentSimTimeSec: 109f));
                Assert.IsTrue(restoredThrottleState.TryConsume(
                    cooldownDefinition,
                    "source_recipe",
                    "target_cooldown",
                    1,
                    "card_cooldown",
                    "situation_a",
                    currentSimTimeSec: 110f));
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        [Test]
        public void InduceThrottle_Determinism_SameSeedSameResult_NoExtraRngConsumption()
        {
            var firstRun = RunDeterministicSequence(seed: 20260301);
            var secondRun = RunDeterministicSequence(seed: 20260301);

            CollectionAssert.AreEqual(firstRun.drainOrder, secondRun.drainOrder);
            Assert.AreEqual(firstRun.rngCallCount, secondRun.rngCallCount);

            var controlContent = BuildInduceContent(firstRun.sourceRecipe);
            var controlRng = new SeededRng(20260301);
            var controlEngine = new RecipeEngine(controlContent, _ => true, controlRng);
            var inputs = BuildInputs("control_subject");
            for (var index = 0; index < firstRun.resolveCount; index += 1)
            {
                controlEngine.ResolveRecipeById(firstRun.sourceRecipe.id, inputs);
            }

            Assert.AreEqual(controlRng.GetState().callCount, firstRun.rngCallCount);
        }

        [Test]
        public void InduceThrottle_WithEventQueue_EnqueuesAtMostOnceWhenCapped()
        {
            var throttleState = new InduceThrottleState();
            var queue = new PendingEventQueue();
            var induceDefinition = new RecipeInduceDefinition
            {
                recipeId = "target_recipe",
                globalCapPerRun = 1
            };

            var enqueueFirst = TryEnqueueThrottledEvent(
                queue,
                throttleState,
                induceDefinition,
                "source_recipe",
                "target_recipe",
                induceIndex: 0,
                sourceInstanceId: "card_1",
                sourceSituationId: "situation_a",
                currentSimTimeSec: 10f,
                eventKey: "event:1",
                dueTick: 11);
            var enqueueSecond = TryEnqueueThrottledEvent(
                queue,
                throttleState,
                induceDefinition,
                "source_recipe",
                "target_recipe",
                induceIndex: 0,
                sourceInstanceId: "card_2",
                sourceSituationId: "situation_a",
                currentSimTimeSec: 11f,
                eventKey: "event:2",
                dueTick: 12);

            Assert.IsTrue(enqueueFirst);
            Assert.IsFalse(enqueueSecond);
            Assert.AreEqual(1, queue.ExportPendingEvents().Count);

            var executed = new List<string>();
            queue.Drain(20, pendingEvent =>
            {
                executed.Add(pendingEvent.key);
                return true;
            });

            CollectionAssert.AreEqual(new[] { "event:1" }, executed);
        }

        [Test]
        public void InduceThrottle_MultipleInduces_OrderIsDeterministic()
        {
            var induceA = new RecipeInduceDefinition
            {
                recipeId = "target_a",
                globalCapPerRun = 1
            };
            var induceB = new RecipeInduceDefinition
            {
                recipeId = "target_b",
                globalCapPerRun = 1
            };
            var entries = new List<(RecipeInduceDefinition induce, string targetRecipeId, int induceIndex, string sourceInstanceId)>
            {
                (induceA, "target_a", 0, "card_a"),
                (induceA, "target_a", 0, "card_a_2"),
                (induceB, "target_b", 1, "card_b")
            };

            var firstOrder = ExecuteInOrder(entries);
            var secondOrder = ExecuteInOrder(entries);

            CollectionAssert.AreEqual(firstOrder, secondOrder);
            CollectionAssert.AreEqual(new[] { "target_a", "target_b" }, firstOrder);
        }

        private static (List<string> drainOrder, int rngCallCount, int resolveCount, RecipeDefinition sourceRecipe) RunDeterministicSequence(int seed)
        {
            var sourceRecipe = new RecipeDefinition
            {
                id = "source_recipe",
                verbId = "study",
                label = "source",
                priority = 100,
                consume = new ConsumeRules
                {
                    keepRest = true
                },
                outputs = new List<OutputEntry>(),
                induces = new List<RecipeInduceDefinition>
                {
                    new()
                    {
                        target = "inputs",
                        recipeId = "target_cap",
                        chance = 0.5f,
                        globalCapPerRun = 1
                    },
                    new()
                    {
                        target = "inputs",
                        recipeId = "target_cooldown",
                        chance = 0.5f,
                        cooldownSec = 2f
                    }
                }
            };

            var content = BuildInduceContent(sourceRecipe);
            var rng = new SeededRng(seed);
            var engine = new RecipeEngine(content, _ => true, rng);
            var throttleState = new InduceThrottleState();
            var queue = new PendingEventQueue();
            var inputs = BuildInputs("subject_instance");
            var resolveCount = 6;

            for (var pass = 0; pass < resolveCount; pass += 1)
            {
                var result = engine.ResolveRecipeById(sourceRecipe.id, inputs);
                var inducedEntries = result.inducedRecipes ?? new List<RecipeResult.InducedRecipeEntry>();
                for (var index = 0; index < inducedEntries.Count; index += 1)
                {
                    var entry = inducedEntries[index];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.recipeId))
                    {
                        continue;
                    }

                    var induceDefinition = sourceRecipe.induces[entry.induceIndex];
                    if (!throttleState.TryConsume(
                            induceDefinition,
                            sourceRecipe.id,
                            entry.recipeId,
                            entry.induceIndex,
                            entry.sourceInstanceId,
                            "legacy_situation",
                            currentSimTimeSec: pass))
                    {
                        continue;
                    }

                    queue.Enqueue(new PendingEvent
                    {
                        key = $"det:{pass}:{index}:{entry.recipeId}",
                        dueTick = pass + 1,
                        type = PendingEventTypes.RunRecipe,
                        recipeId = entry.recipeId,
                        sourceRecipeId = sourceRecipe.id,
                        stationId = "station_study",
                        verbId = "study",
                        situationId = "legacy_situation",
                        stageKey = $"legacy:{pass}:0"
                    });
                }
            }

            var drainOrder = new List<string>();
            queue.Drain(999, pendingEvent =>
            {
                drainOrder.Add(pendingEvent.recipeId);
                return true;
            });

            return (drainOrder, rng.GetState().callCount, resolveCount, sourceRecipe);
        }

        private static List<string> ExecuteInOrder(
            IReadOnlyList<(RecipeInduceDefinition induce, string targetRecipeId, int induceIndex, string sourceInstanceId)> entries)
        {
            var throttleState = new InduceThrottleState();
            var accepted = new List<string>();
            for (var index = 0; index < entries.Count; index += 1)
            {
                var entry = entries[index];
                if (!throttleState.TryConsume(
                        entry.induce,
                        "source_recipe",
                        entry.targetRecipeId,
                        entry.induceIndex,
                        entry.sourceInstanceId,
                        "situation_a",
                        currentSimTimeSec: 1f))
                {
                    continue;
                }

                accepted.Add(entry.targetRecipeId);
            }

            return accepted;
        }

        private static bool TryEnqueueThrottledEvent(
            PendingEventQueue queue,
            InduceThrottleState throttleState,
            RecipeInduceDefinition induceDefinition,
            string sourceRecipeId,
            string targetRecipeId,
            int induceIndex,
            string sourceInstanceId,
            string sourceSituationId,
            float currentSimTimeSec,
            string eventKey,
            int dueTick)
        {
            if (!throttleState.TryConsume(
                    induceDefinition,
                    sourceRecipeId,
                    targetRecipeId,
                    induceIndex,
                    sourceInstanceId,
                    sourceSituationId,
                    currentSimTimeSec))
            {
                return false;
            }

            return queue.Enqueue(new PendingEvent
            {
                key = eventKey,
                dueTick = dueTick,
                type = PendingEventTypes.RunRecipe,
                recipeId = targetRecipeId,
                sourceRecipeId = sourceRecipeId,
                stationId = "station_study",
                verbId = "study",
                situationId = sourceSituationId,
                stageKey = "legacy:0:0"
            });
        }

        private static ContentDatabase BuildInduceContent(RecipeDefinition sourceRecipe)
        {
            var recipes = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal)
            {
                [sourceRecipe.id] = sourceRecipe,
                ["target_cap"] = BuildTargetRecipe("target_cap"),
                ["target_cooldown"] = BuildTargetRecipe("target_cooldown"),
                ["target_recipe"] = BuildTargetRecipe("target_recipe"),
                ["target_a"] = BuildTargetRecipe("target_a"),
                ["target_b"] = BuildTargetRecipe("target_b")
            };

            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["subject_card"] = new CardDefinition
                {
                    id = "subject_card",
                    label = "subject",
                    description = string.Empty,
                    icon = "subject",
                    tags = new List<string> { "book" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal),
                    hiddenAspects = new List<string>(),
                    revealIfAnyTagsOnTable = new List<string>(),
                    revealIfGlobalAspects = new Dictionary<string, int>(StringComparer.Ordinal),
                    stackable = true,
                    maxStack = 99,
                    lifetimeSec = 0f,
                    decayTo = string.Empty
                }
            };

            return new ContentDatabase(
                cards,
                new Dictionary<string, VerbDefinition>(StringComparer.Ordinal),
                recipes,
                new Dictionary<string, DeckDefinition>(StringComparer.Ordinal),
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal));
        }

        private static RecipeDefinition BuildTargetRecipe(string recipeId)
        {
            return new RecipeDefinition
            {
                id = recipeId,
                verbId = "study",
                label = recipeId,
                priority = 1,
                consume = new ConsumeRules
                {
                    keepRest = true
                },
                outputs = new List<OutputEntry>(),
                induces = new List<RecipeInduceDefinition>()
            };
        }

        private static List<RecipeInputSlot> BuildInputs(string instanceId)
        {
            return new List<RecipeInputSlot>
            {
                new()
                {
                    slotId = "subject",
                    card = new CardInstance
                    {
                        instanceId = instanceId,
                        defId = "subject_card",
                        stackCount = 1
                    }
                }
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
