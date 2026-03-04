using System.Collections;
using System.Reflection;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using CultistTech.Runtime.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace CultistTech.Tests.PlayMode
{
    public sealed class TimeHudPlayModeTests
    {
        private const string MainSceneName = "Main";
        private const string MainScenePath = "Assets/Scenes/Main.unity";
        private static readonly BindingFlags InstanceBindingFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator PlayMode_SpeedLabel_Updates_WhenSpeedChanges()
        {
            var tableRoot = default(TableRoot);
            yield return LoadMainSceneAndWaitForTableRoot(value => tableRoot = value);
            EnsureRunStarted(tableRoot);

            Assert.AreEqual("Speed 1×", tableRoot.CurrentSpeedIndicatorText);

            tableRoot.CycleSimulationSpeed();
            yield return null;
            Assert.AreEqual("Speed 2×", tableRoot.CurrentSpeedIndicatorText);

            tableRoot.CycleSimulationSpeed();
            yield return null;
            Assert.AreEqual("Speed 4×", tableRoot.CurrentSpeedIndicatorText);

            tableRoot.CycleSimulationSpeed();
            yield return null;
            Assert.AreEqual("Speed 1×", tableRoot.CurrentSpeedIndicatorText);
        }

        [UnityTest]
        public IEnumerator PlayMode_PauseOverlay_ShowsAndHides()
        {
            var tableRoot = default(TableRoot);
            yield return LoadMainSceneAndWaitForTableRoot(value => tableRoot = value);
            EnsureRunStarted(tableRoot);

            var timePassesView = Object.FindFirstObjectByType<TimePassesView>(FindObjectsInactive.Include);
            Assert.NotNull(timePassesView, "TimePassesView should exist.");

            Assert.IsFalse(tableRoot.IsSimulationPaused);
            Assert.IsFalse(timePassesView.IsPauseOverlayVisible);

            tableRoot.TogglePauseMode();
            yield return null;

            Assert.IsTrue(tableRoot.IsSimulationPaused);
            Assert.IsTrue(timePassesView.IsPauseOverlayVisible);

            tableRoot.TogglePauseMode();
            yield return null;

            Assert.IsFalse(tableRoot.IsSimulationPaused);
            Assert.IsFalse(timePassesView.IsPauseOverlayVisible);
        }

        [UnityTest]
        public IEnumerator PlayMode_TimeDoesNotAdvance_BeforeLegacyIsStarted()
        {
            var tableRoot = default(TableRoot);
            yield return LoadMainSceneAndWaitForTableRoot(value => tableRoot = value);

            tableRoot.ResetToInitialState();
            yield return null;

            var runLoop = GetPrivateField<RunLoopSystem>(tableRoot, "_runLoopSystem");
            Assert.NotNull(runLoop);
            Assert.AreEqual(RunState.SelectingLegacy, runLoop.State);

            var elapsedBefore = GetPrivateField<float>(tableRoot, "_worldElapsedSec");
            var tickBefore = GetPrivateField<int>(tableRoot, "_simulationTick");

            for (var frame = 0; frame < 12; frame += 1)
            {
                yield return null;
            }

            var elapsedAfter = GetPrivateField<float>(tableRoot, "_worldElapsedSec");
            var tickAfter = GetPrivateField<int>(tableRoot, "_simulationTick");

            Assert.AreEqual(elapsedBefore, elapsedAfter, 0.0001f, "World time should stay frozen before legacy start.");
            Assert.AreEqual(tickBefore, tickAfter, "Simulation tick should stay frozen before legacy start.");
            Assert.AreEqual(RunState.SelectingLegacy, runLoop.State);
        }

        [UnityTest]
        public IEnumerator PlayMode_TutorialLegacy_ShowsStepGuidePanel()
        {
            var tableRoot = default(TableRoot);
            yield return LoadMainSceneAndWaitForTableRoot(value => tableRoot = value);

            tableRoot.ResetToInitialState();
            yield return null;

            var runLoop = GetPrivateField<RunLoopSystem>(tableRoot, "_runLoopSystem");
            Assert.NotNull(runLoop);
            Assert.AreEqual(RunState.SelectingLegacy, runLoop.State);

            var worldCycleCount = GetPrivateField<int>(tableRoot, "_worldCycleCount");
            var started = runLoop.StartRun("tutorial", worldCycleCount, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    tableRoot.SpawnCard(definitionId, Vector2.zero, sourceType: "playmode_tutorial", sourceId: "guide_panel");
                }
            });

            Assert.IsTrue(started, "Tutorial legacy should be startable.");
            Assert.AreEqual(RunState.Playing, runLoop.State);
            yield return null;

            var panelRect = GetPrivateField<RectTransform>(tableRoot, "_tutorialGuidePanelRoot");
            Assert.NotNull(panelRect, "Tutorial guide panel should be created.");
            Assert.IsTrue(panelRect.gameObject.activeSelf, "Tutorial guide panel should be visible in tutorial legacy.");

            var stationHighlightRect = GetPrivateField<RectTransform>(tableRoot, "_tutorialStationHighlightRoot");
            Assert.NotNull(stationHighlightRect, "Tutorial station highlight should be created.");
            Assert.IsTrue(stationHighlightRect.gameObject.activeSelf, "Tutorial station highlight should be visible.");

            var cardHighlightsRoot = GetPrivateField<RectTransform>(tableRoot, "_tutorialCardHighlightsRoot");
            Assert.NotNull(cardHighlightsRoot, "Tutorial card highlights root should be created.");
            Assert.IsTrue(cardHighlightsRoot.gameObject.activeSelf, "Tutorial card highlights should be visible.");

            var scaleDownButton = GetPrivateField<Button>(tableRoot, "_tutorialGuideScaleDownButton");
            var scaleUpButton = GetPrivateField<Button>(tableRoot, "_tutorialGuideScaleUpButton");
            Assert.NotNull(scaleDownButton, "Tutorial guide scale-down button should be created.");
            Assert.NotNull(scaleUpButton, "Tutorial guide scale-up button should be created.");
        }

        private static IEnumerator LoadMainSceneAndWaitForTableRoot(System.Action<TableRoot> onReady)
        {
            var loadOperation = LoadMainSceneForPlayMode();
            Assert.NotNull(loadOperation, "Failed to start loading bootstrap scene.");
            while (!loadOperation.isDone)
            {
                yield return null;
            }

            TableRoot tableRoot = null;
            for (var frame = 0; frame < 240; frame += 1)
            {
                tableRoot = Object.FindFirstObjectByType<TableRoot>(FindObjectsInactive.Include);
                if (tableRoot != null && GetPrivateField<bool>(tableRoot, "_isInitialized"))
                {
                    break;
                }

                yield return null;
            }

            Assert.NotNull(tableRoot, "TableRoot should exist in main scene.");
            Assert.IsTrue(GetPrivateField<bool>(tableRoot, "_isInitialized"), "TableRoot did not initialize in time.");
            onReady?.Invoke(tableRoot);
        }

        private static void EnsureRunStarted(TableRoot tableRoot)
        {
            Assert.NotNull(tableRoot);
            var runLoop = GetPrivateField<RunLoopSystem>(tableRoot, "_runLoopSystem");
            Assert.NotNull(runLoop);

            if (runLoop.State == RunState.Playing)
            {
                return;
            }

            Assert.AreEqual(RunState.SelectingLegacy, runLoop.State);
            var worldCycleCount = GetPrivateField<int>(tableRoot, "_worldCycleCount");
            var started = runLoop.StartRun(runLoop.CurrentLegacyId, worldCycleCount, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    tableRoot.SpawnCard(definitionId, Vector2.zero, sourceType: "playmode_t28", sourceId: "hud_test");
                }
            });

            Assert.IsTrue(started);
            Assert.AreEqual(RunState.Playing, runLoop.State);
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

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            var fieldInfo = target.GetType().GetField(fieldName, InstanceBindingFlags);
            Assert.NotNull(fieldInfo, $"Field '{fieldName}' was not found on {target.GetType().Name}.");
            return (T)fieldInfo.GetValue(target);
        }
    }
}
