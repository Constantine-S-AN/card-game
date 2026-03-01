using System;
using System.Collections.Generic;
using System.IO;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class EventQueueEditModeTests
    {
        [Test]
        public void EventQueue_Enqueue_DedupesByKey()
        {
            var queue = new PendingEventQueue();
            Assert.IsTrue(queue.Enqueue(BuildRunRecipeEvent("event:key:1", dueTick: 3, recipeId: "recipe_a")));
            Assert.IsFalse(queue.Enqueue(BuildRunRecipeEvent("event:key:1", dueTick: 4, recipeId: "recipe_b")));

            var executedOrder = new List<string>();
            var executedCount = queue.Drain(3, pendingEvent =>
            {
                executedOrder.Add(pendingEvent.key);
                return true;
            });

            Assert.AreEqual(1, executedCount);
            CollectionAssert.AreEqual(new[] { "event:key:1" }, executedOrder);
            Assert.IsFalse(queue.Enqueue(BuildRunRecipeEvent("event:key:1", dueTick: 5, recipeId: "recipe_c")));
        }

        [Test]
        public void EventQueue_Drain_OrdersByDueTickThenKey()
        {
            var queue = new PendingEventQueue();
            queue.Enqueue(BuildRunRecipeEvent("event:key:d", dueTick: 3, recipeId: "recipe_d"));
            queue.Enqueue(BuildRunRecipeEvent("event:key:c", dueTick: 2, recipeId: "recipe_c"));
            queue.Enqueue(BuildRunRecipeEvent("event:key:b", dueTick: 2, recipeId: "recipe_b"));
            queue.Enqueue(BuildRunRecipeEvent("event:key:a", dueTick: 1, recipeId: "recipe_a"));

            var order = new List<string>();
            var drained = queue.Drain(3, pendingEvent =>
            {
                order.Add($"{pendingEvent.dueTick}:{pendingEvent.key}");
                return true;
            });

            Assert.AreEqual(4, drained);
            CollectionAssert.AreEqual(
                new[]
                {
                    "1:event:key:a",
                    "2:event:key:b",
                    "2:event:key:c",
                    "3:event:key:d"
                },
                order);
        }

        [Test]
        public void EventQueue_SaveLoad_PendingEventsPersistAndDrainOnce()
        {
            var queue = new PendingEventQueue();
            queue.Enqueue(BuildRunRecipeEvent("persist:key:1", dueTick: 2, recipeId: "recipe_saved"));

            SaveData loadedPayload = null;
            var saveSystem = new SaveSystem(
                () => Array.Empty<CardInstance>(),
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loadedPayload = payload,
                eventQueueTickProvider: () => 1,
                pendingEventsProvider: () => queue.ExportPendingEvents(),
                executedEventKeysProvider: () => queue.ExportExecutedKeys());

            try
            {
                saveSystem.Save();
                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loadedPayload);
                Assert.AreEqual(1, loadedPayload.eventQueueTick);
                Assert.NotNull(loadedPayload.pendingEvents);
                Assert.AreEqual(1, loadedPayload.pendingEvents.Count);
                Assert.NotNull(loadedPayload.executedEventKeys);
                Assert.AreEqual(0, loadedPayload.executedEventKeys.Count);

                var restoredQueue = new PendingEventQueue();
                restoredQueue.ImportState(loadedPayload.pendingEvents, loadedPayload.executedEventKeys);
                var executionLog = new List<string>();
                var beforeDueCount = restoredQueue.Drain(1, pendingEvent =>
                {
                    executionLog.Add(pendingEvent.key);
                    return true;
                });
                var dueCount = restoredQueue.Drain(2, pendingEvent =>
                {
                    executionLog.Add(pendingEvent.key);
                    return true;
                });
                var afterDueCount = restoredQueue.Drain(3, pendingEvent =>
                {
                    executionLog.Add(pendingEvent.key);
                    return true;
                });

                Assert.AreEqual(0, beforeDueCount);
                Assert.AreEqual(1, dueCount);
                Assert.AreEqual(0, afterDueCount);
                CollectionAssert.AreEqual(new[] { "persist:key:1" }, executionLog);
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        [Test]
        public void EventQueue_Determinism_SameInitialStateSameDrainOrder()
        {
            var seedEvents = new List<PendingEvent>
            {
                BuildRunRecipeEvent("det:key:4", dueTick: 4, recipeId: "recipe4"),
                BuildRunRecipeEvent("det:key:2", dueTick: 2, recipeId: "recipe2"),
                BuildRunRecipeEvent("det:key:1", dueTick: 1, recipeId: "recipe1"),
                BuildRunRecipeEvent("det:key:3", dueTick: 2, recipeId: "recipe3")
            };

            var firstQueue = new PendingEventQueue();
            var secondQueue = new PendingEventQueue();
            firstQueue.ImportState(seedEvents, Array.Empty<string>());
            secondQueue.ImportState(seedEvents, Array.Empty<string>());

            var firstOrder = new List<string>();
            var secondOrder = new List<string>();
            firstQueue.Drain(4, pendingEvent =>
            {
                firstOrder.Add($"{pendingEvent.dueTick}:{pendingEvent.key}");
                return true;
            });
            secondQueue.Drain(4, pendingEvent =>
            {
                secondOrder.Add($"{pendingEvent.dueTick}:{pendingEvent.key}");
                return true;
            });

            CollectionAssert.AreEqual(firstOrder, secondOrder);
        }

        [Test]
        public void EventQueue_ExecutedKeyHistory_IsBoundedAndPrunesOldest()
        {
            const int totalExecuted = 4200;
            var queue = new PendingEventQueue();
            for (var index = 0; index < totalExecuted; index += 1)
            {
                var key = $"cap:key:{index:D4}";
                Assert.IsTrue(queue.Enqueue(BuildRunRecipeEvent(key, dueTick: 0, recipeId: "recipe_cap")));
            }

            var drained = queue.Drain(0, _ => true);
            Assert.AreEqual(totalExecuted, drained);

            var executed = queue.ExportExecutedKeys();
            Assert.AreEqual(4096, executed.Count);
            Assert.IsFalse(executed.Contains("cap:key:0000"));
            Assert.IsTrue(executed.Contains($"cap:key:{totalExecuted - 1:D4}"));

            Assert.IsTrue(
                queue.Enqueue(BuildRunRecipeEvent("cap:key:0000", dueTick: 1, recipeId: "recipe_requeue")),
                "Oldest pruned key should be allowed again.");
        }

        [Test]
        public void EventQueue_SaveDuringPending_DoesNotDoubleExecuteAfterLoad()
        {
            var queue = new PendingEventQueue();
            queue.Enqueue(BuildRunRecipeEvent("pending:key:double", dueTick: 1, recipeId: "recipe_once"));

            SaveData firstLoadedPayload = null;
            var firstSave = new SaveSystem(
                () => Array.Empty<CardInstance>(),
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => firstLoadedPayload = payload,
                eventQueueTickProvider: () => 0,
                pendingEventsProvider: () => queue.ExportPendingEvents(),
                executedEventKeysProvider: () => queue.ExportExecutedKeys());

            SaveData secondLoadedPayload = null;
            SaveSystem secondSave = null;

            try
            {
                firstSave.Save();
                Assert.IsTrue(firstSave.Load());
                Assert.NotNull(firstLoadedPayload);

                var resumedQueue = new PendingEventQueue();
                resumedQueue.ImportState(firstLoadedPayload.pendingEvents, firstLoadedPayload.executedEventKeys);

                var resumedExecutions = new List<string>();
                var firstDrainCount = resumedQueue.Drain(1, pendingEvent =>
                {
                    resumedExecutions.Add(pendingEvent.key);
                    return true;
                });
                var secondDrainCount = resumedQueue.Drain(2, pendingEvent =>
                {
                    resumedExecutions.Add(pendingEvent.key);
                    return true;
                });

                Assert.AreEqual(1, firstDrainCount);
                Assert.AreEqual(0, secondDrainCount);
                CollectionAssert.AreEqual(new[] { "pending:key:double" }, resumedExecutions);

                secondSave = new SaveSystem(
                    () => Array.Empty<CardInstance>(),
                    () => Array.Empty<RunningSituation>(),
                    () => 0f,
                    () => new ProgressionSave(),
                    new EventBus(),
                    payload => secondLoadedPayload = payload,
                    eventQueueTickProvider: () => 2,
                    pendingEventsProvider: () => resumedQueue.ExportPendingEvents(),
                    executedEventKeysProvider: () => resumedQueue.ExportExecutedKeys());

                secondSave.Save();
                Assert.IsTrue(secondSave.Load());
                Assert.NotNull(secondLoadedPayload);

                var finalQueue = new PendingEventQueue();
                finalQueue.ImportState(secondLoadedPayload.pendingEvents, secondLoadedPayload.executedEventKeys);
                var finalDrainCount = finalQueue.Drain(3, _ => true);
                Assert.AreEqual(0, finalDrainCount);
            }
            finally
            {
                DeleteSaveFile(firstSave.SavePath);
                if (secondSave != null)
                {
                    DeleteSaveFile(secondSave.SavePath);
                }
            }
        }

        private static PendingEvent BuildRunRecipeEvent(string key, int dueTick, string recipeId)
        {
            return new PendingEvent
            {
                key = key,
                dueTick = dueTick,
                type = PendingEventTypes.RunRecipe,
                recipeId = recipeId,
                sourceRecipeId = "source_recipe",
                stationId = "station_study",
                verbId = "study",
                situationId = "legacy",
                stageKey = "legacy:0:0"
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
