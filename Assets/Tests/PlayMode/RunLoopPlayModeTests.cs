using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using CultistTech.Runtime.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace CultistTech.Tests.PlayMode
{
    public sealed class RunLoopPlayModeTests
    {
        private const string MainSceneName = "Main";
        private const string MainScenePath = "Assets/Scenes/Main.unity";
        private const string SaveFileName = "cultist_save.json";

        private static readonly BindingFlags InstanceBindingFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly string[] CanonicalTickMethods =
        {
            "TickWorldLoopStep",
            "TickSituationsStep",
            "AltSwitchStep",
            "GreedyCaptureStep",
            "TickInfluenceMergeStep",
            "TickTimeSystemStep",
            "TickDecksStep",
            "CleanupStep"
        };

        private TableRoot _activeTableRoot;

        [SetUp]
        public void SetUp()
        {
            DeleteSaveFile();
            _activeTableRoot = null;
            LogAssert.ignoreFailingMessages = true;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            DeleteSaveFile();
            _activeTableRoot = null;
        }

        [UnityTest]
        public IEnumerator PlayMode_Bootstrap_LoadsAndStartsSelectingLegacy()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            Assert.NotNull(runLoop, "RunLoopSystem should be initialized in bootstrap scene.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(runLoop.CurrentLegacyId));
            Assert.IsTrue(
                runLoop.State == RunState.SelectingLegacy || runLoop.State == RunState.Playing,
                $"Unexpected initial run state: {runLoop.State}");
        }

        [UnityTest]
        public IEnumerator PlayMode_StartRun_SpawnsLegacyStarterSet_ExactlyOnce()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            EnsureRunIsPlaying(_activeTableRoot, runLoop);

            var starterCountsBeforeSave = SnapshotStarterCounts(_activeTableRoot);
            AssertStarterSetPresent(starterCountsBeforeSave);

            _activeTableRoot.SaveGame();
            yield return null;

            _activeTableRoot.LoadGame();
            yield return null;

            var starterCountsAfterLoad = SnapshotStarterCounts(_activeTableRoot);
            CollectionAssert.AreEquivalent(starterCountsBeforeSave, starterCountsAfterLoad,
                "Legacy starter set should not duplicate after save/load.");
        }

        [UnityTest]
        public IEnumerator PlayMode_SaveLoad_ContinuesPendingEventQueueAndRunLoop()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            EnsureRunIsPlaying(_activeTableRoot, runLoop);

            var queue = GetPrivateField<PendingEventQueue>(_activeTableRoot, "_pendingEventQueue");
            var dueTick = _activeTableRoot.CurrentSimulationTick + 3;
            var eventKey = $"playmode:t17:{Guid.NewGuid():N}";
            var enqueued = queue.Enqueue(new PendingEvent
            {
                key = eventKey,
                dueTick = dueTick,
                type = PendingEventTypes.RunRecipe,
                recipeId = "study_fallback",
                sourceRecipeId = "playmode_source",
                stationId = "missing_station",
                verbId = "study",
                situationId = "legacy",
                stageKey = "playmode:pending"
            });

            Assert.IsTrue(enqueued, "Pending event should be enqueued before save.");
            Assert.IsTrue(queue.ExportPendingEvents().Any(item => item.key == eventKey));

            _activeTableRoot.SaveGame();
            yield return null;
            _activeTableRoot.LoadGame();
            yield return null;

            StepSimulation(_activeTableRoot, simDt: 1f, steps: 5);
            var executedAfterFirstLoad = queue.ExportExecutedKeys();
            var pendingAfterFirstLoad = queue.ExportPendingEvents();

            Assert.AreEqual(1, executedAfterFirstLoad.Count(item => item == eventKey));
            Assert.IsFalse(pendingAfterFirstLoad.Any(item => item.key == eventKey));

            _activeTableRoot.SaveGame();
            yield return null;
            _activeTableRoot.LoadGame();
            yield return null;

            StepSimulation(_activeTableRoot, simDt: 1f, steps: 2);
            var executedAfterSecondLoad = queue.ExportExecutedKeys();
            var pendingAfterSecondLoad = queue.ExportPendingEvents();

            Assert.AreEqual(1, executedAfterSecondLoad.Count(item => item == eventKey),
                "Executed key must remain idempotent after reload.");
            Assert.IsFalse(pendingAfterSecondLoad.Any(item => item.key == eventKey));
        }

        [UnityTest]
        public IEnumerator PlayMode_Ending_Arrested_RespectsGraceAndTriggers()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            EnsureRunIsPlaying(_activeTableRoot, runLoop);
            RemoveCardsByTag(_activeTableRoot, "loss");

            _activeTableRoot.SpawnCard("raid", Vector2.zero, sourceType: "playmode_test", sourceId: "t17_arrested");
            StepSimulation(_activeTableRoot, simDt: 1f, steps: 14);

            Assert.AreEqual(RunState.Playing, runLoop.State,
                "Arrested ending should not trigger before grace is reached.");

            StepSimulation(_activeTableRoot, simDt: 1f, steps: 2);

            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("arrested", runLoop.CurrentEndingId);
        }

        [UnityTest]
        public IEnumerator PlayMode_Ending_Restart_ResetsToSelectingLegacy()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            EnsureRunIsPlaying(_activeTableRoot, runLoop);
            RemoveCardsByTag(_activeTableRoot, "loss");

            _activeTableRoot.SpawnCard("raid", Vector2.zero, sourceType: "playmode_test", sourceId: "t17_restart");
            StepSimulation(_activeTableRoot, simDt: 1f, steps: 16);

            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("arrested", runLoop.CurrentEndingId);

            var overlay = GetPrivateField<EndingOverlayPanel>(_activeTableRoot, "endingOverlayPanel");
            Assert.NotNull(overlay);
            Assert.IsTrue(overlay.gameObject.activeSelf, "Ending overlay should be visible before restart.");

            InvokePrivateMethod(_activeTableRoot, "HandleEndingRestartRequested");
            yield return null;

            Assert.AreNotEqual(RunState.Ending, runLoop.State, "Run state should exit Ending after restart.");
            Assert.IsTrue(string.IsNullOrWhiteSpace(runLoop.CurrentEndingId));
            Assert.IsFalse(overlay.gameObject.activeSelf, "Ending overlay should be hidden after restart.");

            if (runLoop.State == RunState.SelectingLegacy)
            {
                var worldCycleCount = GetPrivateField<int>(_activeTableRoot, "_worldCycleCount");
                var started = runLoop.StartRun(runLoop.CurrentLegacyId, worldCycleCount, (definitionId, count) =>
                {
                    for (var index = 0; index < Mathf.Max(1, count); index += 1)
                    {
                        _activeTableRoot.SpawnCard(definitionId, Vector2.zero, sourceType: "playmode_restart", sourceId: "t17_restart");
                    }
                });

                Assert.IsTrue(started, "Run should be startable again after restart.");
            }

            Assert.AreEqual(RunState.Playing, runLoop.State);
            AssertStarterSetPresent(SnapshotStarterCounts(_activeTableRoot));
        }

        [UnityTest]
        public IEnumerator PlayMode_EndingOverlay_FadesIn_AndBlocksRaycasts()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            EnsureRunIsPlaying(_activeTableRoot, runLoop);
            RemoveCardsByTag(_activeTableRoot, "loss");

            _activeTableRoot.SpawnCard("raid", Vector2.zero, sourceType: "playmode_test", sourceId: "t33_overlay_fade");
            StepSimulation(_activeTableRoot, simDt: 1f, steps: 16);

            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("arrested", runLoop.CurrentEndingId);

            var overlay = GetPrivateField<EndingOverlayPanel>(_activeTableRoot, "endingOverlayPanel");
            Assert.NotNull(overlay);
            Assert.IsTrue(overlay.gameObject.activeSelf, "Ending overlay should be visible.");
            Assert.IsTrue(overlay.IsBlockingRaycasts, "Ending overlay should block interactions behind it.");
            StringAssert.StartsWith("LOSS: ", overlay.CurrentTitleText);

            var maxWaitSec = Mathf.Max(0.8f, overlay.FadeInDurationSec + 0.25f);
            var deadline = Time.realtimeSinceStartup + maxWaitSec;
            while (Time.realtimeSinceStartup < deadline && overlay.CurrentAlpha < 0.95f)
            {
                yield return null;
            }

            Assert.GreaterOrEqual(overlay.CurrentAlpha, 0.95f, "Ending overlay alpha should reach full visibility.");
            Assert.IsTrue(overlay.IsBlockingRaycasts, "Ending overlay should keep blocking raycasts while visible.");
        }

        [UnityTest]
        public IEnumerator PlayMode_EndingOverlay_ShowsOutcomeCue()
        {
            yield return LoadMainSceneAndWaitForTableRoot();

            var runLoop = GetPrivateField<RunLoopSystem>(_activeTableRoot, "_runLoopSystem");
            EnsureRunIsPlaying(_activeTableRoot, runLoop);
            RemoveCardsByTag(_activeTableRoot, "loss");
            RemoveCardsByTag(_activeTableRoot, "victory");

            _activeTableRoot.SpawnCard("victory_mark", Vector2.zero, sourceType: "playmode_test", sourceId: "t33_overlay_outcome");
            StepSimulation(_activeTableRoot, simDt: 1f, steps: 2);

            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("ascension_minor", runLoop.CurrentEndingId);

            var overlay = GetPrivateField<EndingOverlayPanel>(_activeTableRoot, "endingOverlayPanel");
            Assert.NotNull(overlay);
            Assert.IsTrue(overlay.gameObject.activeSelf, "Ending overlay should be visible.");
            StringAssert.StartsWith("WIN: ", overlay.CurrentTitleText);
            StringAssert.Contains("Ascension", overlay.CurrentTitleText);
        }

        private IEnumerator LoadMainSceneAndWaitForTableRoot()
        {
            var loadOperation = LoadMainSceneForPlayMode();
            Assert.NotNull(loadOperation, "Failed to start loading bootstrap scene.");
            while (!loadOperation.isDone)
            {
                yield return null;
            }

            _activeTableRoot = null;
            for (var frame = 0; frame < 240; frame += 1)
            {
                _activeTableRoot = UnityEngine.Object.FindFirstObjectByType<TableRoot>(FindObjectsInactive.Include);
                if (_activeTableRoot != null && GetPrivateField<bool>(_activeTableRoot, "_isInitialized"))
                {
                    break;
                }

                yield return null;
            }

            Assert.NotNull(_activeTableRoot, "TableRoot should exist in bootstrap scene.");
            Assert.IsTrue(GetPrivateField<bool>(_activeTableRoot, "_isInitialized"), "TableRoot did not initialize in time.");

            // Disable MonoBehaviour Update and drive the simulation with deterministic manual ticks.
            _activeTableRoot.enabled = false;
            yield return null;
        }

        private static AsyncOperation LoadMainSceneForPlayMode()
        {
#if UNITY_EDITOR
            return EditorSceneManager.LoadSceneAsyncInPlayMode(
                MainScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            return SceneManager.LoadSceneAsync(MainSceneName, LoadSceneMode.Single);
#endif
        }

        private static void EnsureRunIsPlaying(TableRoot tableRoot, RunLoopSystem runLoop)
        {
            Assert.NotNull(tableRoot);
            Assert.NotNull(runLoop);
            if (runLoop.State == RunState.Ending)
            {
                Assert.Fail("Run is unexpectedly already in ending state.");
            }

            if (runLoop.State == RunState.Playing)
            {
                return;
            }

            Assert.AreEqual(RunState.SelectingLegacy, runLoop.State,
                $"Unexpected run state before start: {runLoop.State}");
            Assert.IsFalse(string.IsNullOrWhiteSpace(runLoop.CurrentLegacyId));

            var worldCycleCount = GetPrivateField<int>(tableRoot, "_worldCycleCount");
            var started = runLoop.StartRun(runLoop.CurrentLegacyId, worldCycleCount, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    tableRoot.SpawnCard(definitionId, Vector2.zero, sourceType: "playmode_start", sourceId: "runloop_test");
                }
            });

            Assert.IsTrue(started, "Run should start when tests execute from SelectingLegacy.");
            Assert.AreEqual(RunState.Playing, runLoop.State);
        }

        private static Dictionary<string, int> SnapshotStarterCounts(TableRoot tableRoot)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["note"] = 0,
                ["tool_pen"] = 0,
                ["coin"] = 0,
                ["mood_1"] = 0
            };

            foreach (var card in tableRoot.TableSystem.AllCards
                         .Where(item => item != null)
                         .OrderBy(item => item.instanceId, StringComparer.Ordinal))
            {
                if (counts.ContainsKey(card.defId))
                {
                    counts[card.defId] += Mathf.Max(1, card.stackCount);
                }
            }

            return counts;
        }

        private static void AssertStarterSetPresent(IReadOnlyDictionary<string, int> starterCounts)
        {
            Assert.GreaterOrEqual(starterCounts["note"], 1);
            Assert.GreaterOrEqual(starterCounts["tool_pen"], 1);
            Assert.GreaterOrEqual(starterCounts["coin"], 1);
            Assert.GreaterOrEqual(starterCounts["mood_1"], 1);
        }

        private static void RemoveCardsByTag(TableRoot tableRoot, string tag)
        {
            var removeIds = tableRoot.TableSystem.AllCards
                .Where(card => card != null && CardHasTag(tableRoot, card.defId, tag))
                .OrderBy(card => card.instanceId, StringComparer.Ordinal)
                .Select(card => card.instanceId)
                .ToList();

            foreach (var instanceId in removeIds)
            {
                tableRoot.DestroyCard(instanceId);
            }
        }

        private static bool CardHasTag(TableRoot tableRoot, string definitionId, string tag)
        {
            if (tableRoot == null || tableRoot.Content == null || string.IsNullOrWhiteSpace(definitionId))
            {
                return false;
            }

            if (!tableRoot.Content.ResolveCardLike(definitionId, out var definition))
            {
                return false;
            }

            return (definition.tags ?? new List<string>()).Contains(tag);
        }

        private static void StepSimulation(TableRoot tableRoot, float simDt, int steps)
        {
            var normalizedSimDt = Mathf.Max(0f, simDt);
            for (var step = 0; step < Mathf.Max(0, steps); step += 1)
            {
                if (normalizedSimDt > 0f)
                {
                    var worldElapsed = GetPrivateField<float>(tableRoot, "_worldElapsedSec");
                    SetPrivateField(tableRoot, "_worldElapsedSec", worldElapsed + normalizedSimDt);

                    var currentTick = GetPrivateField<int>(tableRoot, "_simulationTick");
                    SetPrivateField(tableRoot, "_simulationTick", currentTick + 1);
                }

                foreach (var methodName in CanonicalTickMethods)
                {
                    InvokePrivateMethod(tableRoot, methodName, normalizedSimDt);
                }
            }
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            var fieldInfo = target.GetType().GetField(fieldName, InstanceBindingFlags);
            Assert.NotNull(fieldInfo, $"Field '{fieldName}' was not found on {target.GetType().Name}.");
            return (T)fieldInfo.GetValue(target);
        }

        private static void SetPrivateField<T>(object target, string fieldName, T value)
        {
            var fieldInfo = target.GetType().GetField(fieldName, InstanceBindingFlags);
            Assert.NotNull(fieldInfo, $"Field '{fieldName}' was not found on {target.GetType().Name}.");
            fieldInfo.SetValue(target, value);
        }

        private static object InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            var methodInfo = target.GetType().GetMethod(methodName, InstanceBindingFlags);
            Assert.NotNull(methodInfo, $"Method '{methodName}' was not found on {target.GetType().Name}.");
            return methodInfo.Invoke(target, args);
        }

        private static void DeleteSaveFile()
        {
            var path = Path.Combine(Application.persistentDataPath, SaveFileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
