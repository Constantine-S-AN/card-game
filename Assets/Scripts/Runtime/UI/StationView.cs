using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CultistTech.Runtime.UI
{
    [DisallowMultipleComponent]
    public sealed class StationView : MonoBehaviour
    {
        private const int MaxSituationTicksPerFrame = 32;

        [SerializeField] private string stationId = "station";
        [SerializeField] private string verbId = string.Empty;
        [SerializeField] private RectTransform slotContainer;
        [SerializeField] private SlotView slotPrefab;
        [SerializeField] private Button startButton;
        [SerializeField] private Slider progressBar;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text countdownText;
        [SerializeField] private TMP_Text previewText;
        [SerializeField] private TMP_Text countersText;
        [SerializeField] private TMP_Text abortText;
        [SerializeField] private TMP_Text phaseStatusText;
        [SerializeField] private bool disableStartWhenNoRecipe = true;

        private readonly List<SlotView> _slotViews = new();
        private readonly List<string> _lastConditionTrace = new();
        private readonly RecipeFsmSystem _recipeFsmSystem = new();

        private TableRoot _tableRoot;
        private VerbDefinition _verb;
        private bool _isRunning;
        private float _legacyProgress;
        private float _legacyDuration;
        private RecipePreviewResult _latestPreview;
        private RunningSituation _runningSituation;
        private SituationDefinition _activeSituationDefinition;
        private int _runtimeOutputIndex;
        private int _runtimeReturnIndex;

        public string StationId => stationId;
        public string VerbId => verbId;
        public bool IsRunning => _isRunning;
        public bool IsGreedyActive => _isRunning
                                      || _legacyProgress > 0f
                                      || (_runningSituation != null
                                          && (_runningSituation.progress > 0f
                                              || _runningSituation.ticksDone > 0
                                              || _runningSituation.phaseTicksDone > 0));
        public IReadOnlyList<SlotView> SlotViews => _slotViews;
        public ContentDatabase Content => _tableRoot != null ? _tableRoot.Content : null;
        public string CurrentPhaseId => _runningSituation != null ? _runningSituation.currentPhaseId : string.Empty;
        public string RunningStageName => _runningSituation != null ? _runningSituation.runningPhase : string.Empty;
        public IReadOnlyList<string> LastConditionTrace => _lastConditionTrace;
        public float NextTickSeconds => _runningSituation != null ? Mathf.Max(0f, _runningSituation.nextTickTime) : 0f;
        public string RunningSituationSortKey => _runningSituation != null ? (_runningSituation.situationId ?? string.Empty) : string.Empty;
        public bool IsLegacyRecipeFsmRunning => _isRunning
                                                && !IsSituationModeActive()
                                                && _runningSituation != null
                                                && !string.IsNullOrWhiteSpace(_runningSituation.baseRecipeId);
        private bool UseChinese => _tableRoot != null && _tableRoot.IsChineseLanguage;

        private string LocalizeText(string chinese, string english)
        {
            return UseChinese ? chinese : english;
        }

        public string LocalizeSlotLabel(string slotId, string fallback)
        {
            if (_tableRoot == null)
            {
                return fallback;
            }

            return _tableRoot.LocalizeSlotLabel(verbId, slotId, fallback);
        }

        public void ConfigureIdentity(string newStationId, string newVerbId)
        {
            if (!string.IsNullOrWhiteSpace(newStationId))
            {
                stationId = newStationId;
            }

            if (!string.IsNullOrWhiteSpace(newVerbId))
            {
                verbId = newVerbId;
                if (string.IsNullOrWhiteSpace(stationId))
                {
                    stationId = $"station_{newVerbId}";
                }
            }
        }

        public void RefreshLocalization()
        {
            if (titleText != null)
            {
                titleText.text = GetVerbDisplayLabel();
            }

            foreach (var slot in _slotViews)
            {
                slot?.RefreshLocalization();
            }

            ConfigureStartButtonPresentation();
            RefreshPreview();
            RefreshLocalizedRuntimeStateText();
            UpdateCountdownText();
        }

        private void RefreshLocalizedRuntimeStateText()
        {
            if (_tableRoot == null)
            {
                return;
            }

            UpdateSituationProgressUI();

            if (_isRunning)
            {
                SetMessage(IsSituationModeActive()
                    ? LocalizeText($"{GetVerbDisplayLabel()} 运行中。", $"{GetVerbDisplayLabel()} running.")
                    : LocalizeText($"{GetVerbDisplayLabel()} 已开始。", $"{GetVerbDisplayLabel()} started."));

                if (!string.IsNullOrWhiteSpace(abortText != null ? abortText.text : string.Empty))
                {
                    SetAbortMessage(LocalizeText("事件已中止。", "Situation aborted."));
                }

                return;
            }

            if (_tableRoot.IsLossFrozen)
            {
                SetMessage(LocalizeText(
                    "调查已封锁牌桌，无法继续行动。",
                    "Investigation has locked the table. Cannot continue."));
            }
            else if (disableStartWhenNoRecipe
                     && (_latestPreview == null || !_latestPreview.hasMatch)
                     && (_tableRoot.Content == null || !_tableRoot.Content.TryGetSituationForVerb(verbId, out _)))
            {
                SetMessage(LocalizeText("没有可用配方。", "No available recipe."));
            }
            else
            {
                SetMessage(LocalizeText(
                    $"{GetVerbDisplayLabel()} 已就绪。",
                    $"{GetVerbDisplayLabel()} ready."));
            }

            if (!string.IsNullOrWhiteSpace(abortText != null ? abortText.text : string.Empty))
            {
                SetAbortMessage(string.Empty);
            }
        }

        private string GetVerbDisplayLabel()
        {
            var fallback = _verb != null
                ? (string.IsNullOrWhiteSpace(_verb.label) ? (_verb.id ?? verbId) : _verb.label)
                : verbId;

            if (_tableRoot == null)
            {
                return fallback;
            }

            var key = _verb != null && !string.IsNullOrWhiteSpace(_verb.id) ? _verb.id : verbId;
            return _tableRoot.LocalizeVerbLabel(key, fallback);
        }

        public bool IsRunningSituationId(string situationId)
        {
            return _isRunning
                   && _runningSituation != null
                   && string.Equals(_runningSituation.situationId, situationId, StringComparison.Ordinal);
        }

        public bool TryGetRunningSituationSnapshot(out RunningSituation snapshot)
        {
            snapshot = null;
            if (_runningSituation == null)
            {
                return false;
            }

            snapshot = new RunningSituation
            {
                stationId = _runningSituation.stationId,
                verbId = _runningSituation.verbId,
                situationId = _runningSituation.situationId,
                currentPhaseId = _runningSituation.currentPhaseId,
                phaseTicksDone = _runningSituation.phaseTicksDone,
                slotCardInstanceIds = _runningSituation.slotCardInstanceIds != null
                    ? new List<string>(_runningSituation.slotCardInstanceIds)
                    : new List<string>(),
                progress = _runningSituation.progress,
                duration = _runningSituation.duration,
                tickSec = _runningSituation.tickSec,
                totalTicks = _runningSituation.totalTicks,
                ticksDone = _runningSituation.ticksDone,
                elapsedSec = _runningSituation.elapsedSec,
                nextTickTime = _runningSituation.nextTickTime,
                counters = _runningSituation.counters != null
                    ? new Dictionary<string, int>(_runningSituation.counters, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal),
                committedStageKeys = _runningSituation.committedStageKeys != null
                    ? new List<string>(_runningSituation.committedStageKeys)
                    : new List<string>(),
                runningPhase = _runningSituation.runningPhase,
                baseRecipeId = _runningSituation.baseRecipeId,
                resolveRecipeId = _runningSituation.resolveRecipeId,
                linkedQueue = _runningSituation.linkedQueue != null
                    ? new List<string>(_runningSituation.linkedQueue)
                    : new List<string>(),
                altLocked = _runningSituation.altLocked,
                aborted = _runningSituation.aborted,
                locked = _runningSituation.locked
            };
            return true;
        }

        public bool TryApplyRecipeAltSwitch(SeededRng rng)
        {
            if (!IsLegacyRecipeFsmRunning || rng == null || _tableRoot == null)
            {
                return false;
            }

            var slotInputs = GatherSlotInputs();
            return _recipeFsmSystem.TryApplyAltSwitch(
                _runningSituation,
                _tableRoot.RecipeEngine,
                _tableRoot.Content,
                slotInputs,
                rng);
        }

        public bool TryStartSituationFromSystem()
        {
            if (_isRunning || _tableRoot == null || _tableRoot.IsLossFrozen)
            {
                return false;
            }

            if (!_tableRoot.Content.TryGetSituationForVerb(verbId, out var situationDefinition))
            {
                return false;
            }

            var cards = GatherCurrentCards();
            if (situationDefinition.requireInputToStart && cards.Count == 0)
            {
                return false;
            }

            StartSituationMode(situationDefinition);
            return _isRunning;
        }

        public bool TryStartQueuedLegacyRecipe(
            string recipeId,
            string sourceRecipeId,
            string eventKey,
            string situationIdValue,
            string stageKey,
            int dueTick)
        {
            if (_tableRoot == null || string.IsNullOrWhiteSpace(recipeId))
            {
                return true;
            }

            if (!_tableRoot.Content.TryGetRecipe(recipeId, out var recipeDefinition)
                || recipeDefinition == null
                || !string.Equals(recipeDefinition.verbId, verbId, StringComparison.Ordinal))
            {
                return true;
            }

            if (_tableRoot.IsLossFrozen || _isRunning)
            {
                return false;
            }

            var cards = GatherCurrentCards();
            StartLegacyMode(cards);
            if (_runningSituation == null)
            {
                return false;
            }

            _legacyDuration = ResolveLegacyDuration(recipeId);
            _legacyProgress = 0f;
            _runningSituation.baseRecipeId = recipeId;
            _runningSituation.resolveRecipeId = recipeId;
            _runningSituation.progress = 0f;
            _runningSituation.duration = _legacyDuration;
            _runningSituation.runningPhase = "legacy";
            _runningSituation.situationId = situationIdValue ?? string.Empty;
            _runningSituation.linkedQueue ??= new List<string>();
            _runningSituation.linkedQueue.Clear();

            SetMessage(UseChinese
                ? $"{GetVerbDisplayLabel()} 已排入：{recipeId}。"
                : $"{GetVerbDisplayLabel()} queued: {recipeId}.");
            _tableRoot.EventBus?.Publish(
                GameEventType.StationTick,
                $"{GetVerbDisplayLabel()} queued recipe started ({recipeId}) from {sourceRecipeId} key={eventKey} stage={stageKey} dueTick={dueTick}",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                    eventRecord.recipeId = recipeId;
                });

            RefreshPreview();
            UpdateCountdownText();
            return true;
        }

        public void Initialize(TableRoot tableRoot, VerbDefinition verb)
        {
            _tableRoot = tableRoot;
            _verb = verb;
            if (string.IsNullOrWhiteSpace(verbId))
            {
                verbId = verb.id;
            }

            if (string.IsNullOrWhiteSpace(stationId))
            {
                stationId = $"station_{verbId}";
            }

            BuildSlots(verb.slots ?? new List<SlotDefinition>());
            EnsureRuntimeTextWidgets();
            ConfigureStartButtonPresentation();

            if (titleText != null)
            {
                titleText.text = GetVerbDisplayLabel();
            }

            if (startButton != null)
            {
                startButton.onClick.RemoveListener(StartSituation);
                startButton.onClick.AddListener(StartSituation);
            }

            if (progressBar != null)
            {
                progressBar.value = 0f;
            }

            SetAbortMessage(string.Empty);
            SetPhaseStatus(string.Empty);
            SetMessage(UseChinese
                ? $"{GetVerbDisplayLabel()} 已就绪。"
                : $"{GetVerbDisplayLabel()} ready.");
            RefreshPreview();
            UpdateCountdownText();
        }

        public void Tick(float deltaTime)
        {
            if (!_isRunning)
            {
                UpdateCountdownText();
                return;
            }

            if (IsSituationModeActive())
            {
                TickSituationMode(deltaTime);
            }
            else
            {
                TickLegacyMode(deltaTime);
            }

            UpdateCountdownText();
        }

        public bool TryAcceptDrop(SlotView slot, CardView cardView)
        {
            if (_isRunning || slot == null || cardView == null)
            {
                return false;
            }

            var accepted = _tableRoot.TryAssignCardToSlot(slot, cardView);
            if (accepted)
            {
                RefreshPreview();
            }

            return accepted;
        }

        public bool TryAcceptSelectedCard(SlotView slot)
        {
            if (_isRunning || slot == null || _tableRoot == null)
            {
                return false;
            }

            var accepted = _tableRoot.TryPlaceSelectedCardIntoSlot(slot);
            if (accepted)
            {
                RefreshPreview();
            }

            return accepted;
        }

        public RunningSituation CaptureRunningSituation()
        {
            if (!_isRunning)
            {
                return null;
            }

            if (_runningSituation == null)
            {
                _runningSituation = new RunningSituation();
            }

            _runningSituation.stationId = stationId;
            _runningSituation.verbId = verbId;
            _runningSituation.slotCardInstanceIds = BuildSlotInstanceIdSnapshot();
            _runningSituation.locked = true;

            if (IsSituationModeActive())
            {
                if (IsPhasedSituationActive())
                {
                    if (TryGetCurrentPhase(out var phase))
                    {
                        _runningSituation.tickSec = Mathf.Max(0.1f, phase.tickSec);
                        _runningSituation.totalTicks = phase.totalTicks;
                        _runningSituation.duration = Mathf.Max(0f, phase.totalTicks);
                        _runningSituation.progress = _runningSituation.phaseTicksDone;
                    }
                }
                else
                {
                    _runningSituation.progress = _runningSituation.ticksDone;
                    _runningSituation.duration = Mathf.Max(0.1f, _runningSituation.totalTicks);
                }
            }
            else
            {
                _runningSituation.progress = _legacyProgress;
                _runningSituation.duration = _legacyDuration;
                _runningSituation.situationId = string.Empty;
                _runningSituation.currentPhaseId = string.Empty;
                _runningSituation.phaseTicksDone = 0;
                _runningSituation.tickSec = 0f;
                _runningSituation.totalTicks = 0;
                _runningSituation.ticksDone = 0;
                _runningSituation.elapsedSec = 0f;
                _runningSituation.nextTickTime = 0f;
                _runningSituation.counters = new Dictionary<string, int>(StringComparer.Ordinal);
                _runningSituation.committedStageKeys = new List<string>();
                _runningSituation.runningPhase = "legacy";
                var baseRecipeId = !string.IsNullOrWhiteSpace(_runningSituation.baseRecipeId)
                    ? _runningSituation.baseRecipeId
                    : ResolveInitialLegacyRecipeId();
                _runningSituation.baseRecipeId = baseRecipeId;
                _runningSituation.resolveRecipeId = !string.IsNullOrWhiteSpace(_runningSituation.resolveRecipeId)
                    ? _runningSituation.resolveRecipeId
                    : baseRecipeId;
                _runningSituation.linkedQueue ??= new List<string>();
                _runningSituation.aborted = false;
            }

            return new RunningSituation
            {
                stationId = _runningSituation.stationId,
                verbId = _runningSituation.verbId,
                situationId = _runningSituation.situationId,
                currentPhaseId = _runningSituation.currentPhaseId,
                phaseTicksDone = _runningSituation.phaseTicksDone,
                slotCardInstanceIds = _runningSituation.slotCardInstanceIds != null
                    ? new List<string>(_runningSituation.slotCardInstanceIds)
                    : new List<string>(),
                progress = _runningSituation.progress,
                duration = _runningSituation.duration,
                tickSec = _runningSituation.tickSec,
                totalTicks = _runningSituation.totalTicks,
                ticksDone = _runningSituation.ticksDone,
                elapsedSec = _runningSituation.elapsedSec,
                nextTickTime = _runningSituation.nextTickTime,
                counters = _runningSituation.counters != null
                    ? new Dictionary<string, int>(_runningSituation.counters, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal),
                committedStageKeys = _runningSituation.committedStageKeys != null
                    ? new List<string>(_runningSituation.committedStageKeys)
                    : new List<string>(),
                runningPhase = _runningSituation.runningPhase,
                baseRecipeId = _runningSituation.baseRecipeId,
                resolveRecipeId = _runningSituation.resolveRecipeId,
                linkedQueue = _runningSituation.linkedQueue != null
                    ? new List<string>(_runningSituation.linkedQueue)
                    : new List<string>(),
                altLocked = _runningSituation.altLocked,
                aborted = _runningSituation.aborted,
                locked = _runningSituation.locked
            };
        }

        public void RestoreRunningSituation(RunningSituation situation)
        {
            if (situation == null)
            {
                return;
            }

            var assignedIds = AssignSavedCardsToSlots(situation.slotCardInstanceIds, situation.locked);
            var requiredInputs = CountRequiredInputReferences(situation.slotCardInstanceIds, _slotViews.Count);

            var hasSavedSituationId = !string.IsNullOrWhiteSpace(situation.situationId);
            if (hasSavedSituationId
                && _tableRoot.Content.TryGetSituation(situation.situationId, out var situationDefinition)
                && string.Equals(situationDefinition.verbId, verbId, StringComparison.Ordinal))
            {
                _activeSituationDefinition = situationDefinition;
                _runningSituation = new RunningSituation
                {
                    stationId = stationId,
                    verbId = verbId,
                    situationId = situationDefinition.id,
                    currentPhaseId = situation.currentPhaseId,
                    phaseTicksDone = Mathf.Max(0, situation.phaseTicksDone),
                    slotCardInstanceIds = BuildSlotInstanceIdSnapshot(),
                    progress = situation.progress,
                    duration = Mathf.Max(0f, situation.duration),
                    tickSec = Mathf.Max(0f, situation.tickSec),
                    totalTicks = situation.totalTicks,
                    ticksDone = Mathf.Max(0, situation.ticksDone),
                    elapsedSec = Mathf.Max(0f, situation.elapsedSec),
                    nextTickTime = Mathf.Max(0f, situation.nextTickTime),
                    counters = situation.counters != null
                        ? new Dictionary<string, int>(situation.counters, StringComparer.Ordinal)
                        : CloneCounterMap(situationDefinition.countersInit),
                    committedStageKeys = situation.committedStageKeys != null
                        ? new List<string>(situation.committedStageKeys)
                        : new List<string>(),
                    runningPhase = string.Equals(situation.runningPhase, "onEnter", StringComparison.Ordinal)
                        ? "resumed"
                        : (string.IsNullOrWhiteSpace(situation.runningPhase) ? "resumed" : situation.runningPhase),
                    baseRecipeId = situation.baseRecipeId ?? string.Empty,
                    resolveRecipeId = situation.resolveRecipeId ?? string.Empty,
                    linkedQueue = situation.linkedQueue != null
                        ? new List<string>(situation.linkedQueue)
                        : new List<string>(),
                    altLocked = situation.altLocked,
                    aborted = situation.aborted,
                    locked = situation.locked
                };

                if (IsPhasedDefinition(situationDefinition))
                {
                    var phaseId = !string.IsNullOrWhiteSpace(_runningSituation.currentPhaseId)
                        ? _runningSituation.currentPhaseId
                        : ResolveStartPhaseId(situationDefinition);
                    if (!TryGetPhaseById(situationDefinition, phaseId, out var phase))
                    {
                        phaseId = ResolveStartPhaseId(situationDefinition);
                        TryGetPhaseById(situationDefinition, phaseId, out phase);
                    }

                    _runningSituation.currentPhaseId = phaseId;
                    _runningSituation.tickSec = phase != null ? Mathf.Max(0.1f, phase.tickSec) : Mathf.Max(0.1f, situationDefinition.tickSec);
                    _runningSituation.totalTicks = phase != null ? phase.totalTicks : situationDefinition.totalTicks;
                    if (phase != null && phase.totalTicks > 0)
                    {
                        _runningSituation.phaseTicksDone = Mathf.Clamp(_runningSituation.phaseTicksDone, 0, phase.totalTicks);
                    }

                    _runningSituation.nextTickTime = _runningSituation.nextTickTime > 0f
                        ? _runningSituation.nextTickTime
                        : Mathf.Max(0.1f, _runningSituation.tickSec - _runningSituation.elapsedSec);
                    _runningSituation.progress = _runningSituation.phaseTicksDone;
                    _runningSituation.duration = Mathf.Max(0f, _runningSituation.totalTicks);
                    SetPhaseStatus(phase != null ? phase.statusText : phaseId);
                }
                else
                {
                    _runningSituation.tickSec = Mathf.Max(0.1f,
                        _runningSituation.tickSec > 0f ? _runningSituation.tickSec : situationDefinition.tickSec);
                    _runningSituation.totalTicks = _runningSituation.totalTicks > 0
                        ? _runningSituation.totalTicks
                        : Mathf.Max(1, situationDefinition.totalTicks);
                    _runningSituation.ticksDone = Mathf.Clamp(_runningSituation.ticksDone, 0, _runningSituation.totalTicks);
                    _runningSituation.progress = _runningSituation.ticksDone;
                    _runningSituation.duration = Mathf.Max(0.1f, _runningSituation.totalTicks);
                    _runningSituation.nextTickTime = _runningSituation.nextTickTime > 0f
                        ? _runningSituation.nextTickTime
                        : Mathf.Max(0.1f, _runningSituation.tickSec - _runningSituation.elapsedSec);
                    SetPhaseStatus(string.Empty);
                }

                _legacyDuration = 0f;
                _legacyProgress = 0f;
                _isRunning = situation.locked;
                SetAbortMessage(string.Empty);
                UpdateSituationProgressUI();

                if (_isRunning && assignedIds.Count < requiredInputs)
                {
                    CancelInvalidResume(requiredInputs, assignedIds.Count);
                    RefreshPreview();
                    return;
                }

                if (_isRunning)
                {
                    if (IsPhasedSituationActive())
                    {
                        var phaseProgress = BuildPhaseProgressText(_runningSituation.totalTicks, _runningSituation.phaseTicksDone);
                        SetMessage(UseChinese
                            ? $"{GetVerbDisplayLabel()} 已恢复到阶段 {_runningSituation.currentPhaseId} {phaseProgress}."
                            : $"{GetVerbDisplayLabel()} resumed at phase {_runningSituation.currentPhaseId} {phaseProgress}.");
                        _tableRoot.EventBus?.Publish(
                            GameEventType.Load,
                            $"Load resumed situation {_runningSituation.situationId} phase {_runningSituation.currentPhaseId} tick {phaseProgress} (enter effects not replayed)",
                            eventRecord =>
                            {
                                eventRecord.stationId = stationId;
                                eventRecord.verbId = verbId;
                                eventRecord.recipeId = _runningSituation.situationId;
                            });
                    }
                    else
                    {
                        SetMessage(UseChinese
                            ? $"{GetVerbDisplayLabel()} 已恢复。"
                            : $"{GetVerbDisplayLabel()} resumed.");
                    }
                }
            }
            else
            {
                _activeSituationDefinition = null;
                var restoredDuration = Mathf.Max(0.1f, situation.duration);
                var restoredProgress = Mathf.Clamp(situation.progress, 0f, restoredDuration);
                var restoredBaseRecipeId = !string.IsNullOrWhiteSpace(situation.baseRecipeId)
                    ? situation.baseRecipeId
                    : ResolveInitialLegacyRecipeId();
                var restoredResolveRecipeId = !string.IsNullOrWhiteSpace(situation.resolveRecipeId)
                    ? situation.resolveRecipeId
                    : restoredBaseRecipeId;

                _runningSituation = new RunningSituation
                {
                    stationId = stationId,
                    verbId = verbId,
                    situationId = string.Empty,
                    currentPhaseId = string.Empty,
                    phaseTicksDone = 0,
                    slotCardInstanceIds = BuildSlotInstanceIdSnapshot(),
                    progress = restoredProgress,
                    duration = restoredDuration,
                    tickSec = 0f,
                    totalTicks = 0,
                    ticksDone = 0,
                    elapsedSec = 0f,
                    nextTickTime = 0f,
                    counters = new Dictionary<string, int>(StringComparer.Ordinal),
                    committedStageKeys = new List<string>(),
                    runningPhase = string.IsNullOrWhiteSpace(situation.runningPhase) ? "legacy" : situation.runningPhase,
                    baseRecipeId = restoredBaseRecipeId,
                    resolveRecipeId = restoredResolveRecipeId,
                    linkedQueue = situation.linkedQueue != null
                        ? new List<string>(situation.linkedQueue)
                        : new List<string>(),
                    altLocked = situation.altLocked,
                    aborted = false,
                    locked = situation.locked
                };

                _legacyDuration = restoredDuration;
                _legacyProgress = restoredProgress;
                _isRunning = situation.locked && _legacyProgress < _legacyDuration;
                SetAbortMessage(string.Empty);
                SetPhaseStatus(string.Empty);

                if (progressBar != null)
                {
                    progressBar.value = _isRunning ? Mathf.Clamp01(_legacyProgress / _legacyDuration) : 0f;
                }

                if (_isRunning)
                {
                    SetMessage(UseChinese
                        ? $"{GetVerbDisplayLabel()} 已恢复。"
                        : $"{GetVerbDisplayLabel()} resumed.");
                }
                else
                {
                    _runningSituation = null;
                }
            }

            RefreshPreview();
        }

        public void ResetForLoad()
        {
            _isRunning = false;
            _legacyProgress = 0f;
            _legacyDuration = 0f;
            _runningSituation = null;
            _activeSituationDefinition = null;
            _runtimeOutputIndex = 0;
            _runtimeReturnIndex = 0;
            _lastConditionTrace.Clear();

            foreach (var slot in _slotViews)
            {
                slot.ClearCardReference();
            }

            if (progressBar != null)
            {
                progressBar.value = 0f;
            }

            if (countersText != null)
            {
                countersText.text = string.Empty;
            }

            SetAbortMessage(string.Empty);
            SetPhaseStatus(string.Empty);
            RefreshPreview();
            UpdateCountdownText();
        }

        public void RemoveCardReference(CardView view)
        {
            foreach (var slot in _slotViews)
            {
                slot.ClearCardReference(view);
            }

            if (_runningSituation != null)
            {
                _runningSituation.slotCardInstanceIds = BuildSlotInstanceIdSnapshot();
            }

            RefreshPreview();
        }

        public void NotifySlotContentChanged()
        {
            if (_runningSituation != null)
            {
                _runningSituation.slotCardInstanceIds = BuildSlotInstanceIdSnapshot();
            }

            RefreshPreview();
        }

        public void RefreshForContentReload(ContentDatabase content)
        {
            if (content == null)
            {
                return;
            }

            if (!content.TryGetVerb(verbId, out var verbDefinition))
            {
                if (titleText != null)
                {
                    titleText.text = UseChinese ? $"缺失：{verbId}" : $"Missing: {verbId}";
                }

                if (!_isRunning)
                {
                    SetMessage(UseChinese ? $"缺失动词：{verbId}" : $"Missing verb: {verbId}");
                }

                return;
            }

            _verb = verbDefinition;
            if (titleText != null)
            {
                titleText.text = GetVerbDisplayLabel();
            }

            if (_runningSituation != null && !string.IsNullOrWhiteSpace(_runningSituation.situationId))
            {
                if (content.TryGetSituation(_runningSituation.situationId, out var freshSituation))
                {
                    _activeSituationDefinition = freshSituation;
                }
                else
                {
                    _activeSituationDefinition = null;
                    SetPhaseStatus(UseChinese
                        ? $"缺失：{_runningSituation.currentPhaseId}"
                        : $"Missing: {_runningSituation.currentPhaseId}");
                }
            }

            if (!_isRunning)
            {
                SetMessage(UseChinese
                    ? $"{GetVerbDisplayLabel()} 已就绪。"
                    : $"{GetVerbDisplayLabel()} ready.");
            }

            RefreshPreview();
        }

        private void BuildSlots(IReadOnlyList<SlotDefinition> definitions)
        {
            _slotViews.Clear();

            if (slotContainer == null || slotPrefab == null)
            {
                throw new InvalidOperationException($"Station '{name}' is missing slotContainer or slotPrefab.");
            }

            var toDestroy = new List<GameObject>();
            foreach (Transform child in slotContainer)
            {
                toDestroy.Add(child.gameObject);
            }

            foreach (var child in toDestroy)
            {
                Destroy(child);
            }

            foreach (var definition in definitions)
            {
                var slot = Instantiate(slotPrefab, slotContainer);
                slot.name = $"Slot_{definition.id}";
                slot.Configure(this, definition);
                _slotViews.Add(slot);
            }
        }

        private void StartSituation()
        {
            if (_isRunning)
            {
                return;
            }

            if (_tableRoot != null && _tableRoot.IsLossFrozen)
            {
                SetMessage(LocalizeText(
                    "调查已封锁牌桌，无法继续行动。",
                    "Investigation has locked the table. Cannot continue."));
                return;
            }

            var cards = GatherCurrentCards();
            if (_tableRoot.Content.TryGetSituationForVerb(verbId, out var situationDefinition))
            {
                if (situationDefinition.requireInputToStart && cards.Count == 0)
                {
                    SetMessage(LocalizeText(
                        "请至少放入一张卡到槽位。",
                        "Place at least one card into a slot."));
                    return;
                }

                StartSituationMode(situationDefinition);
                return;
            }

            if (cards.Count == 0)
            {
                SetMessage(LocalizeText(
                    "请至少放入一张卡到槽位。",
                    "Place at least one card into a slot."));
                return;
            }

            if (disableStartWhenNoRecipe && (_latestPreview == null || !_latestPreview.hasMatch))
            {
                SetMessage(LocalizeText("没有可用配方。", "No available recipe."));
                RefreshPreview();
                return;
            }

            StartLegacyMode(cards);
        }

        private void StartLegacyMode(IReadOnlyCollection<CardView> cards)
        {
            _activeSituationDefinition = null;
            _runtimeOutputIndex = 0;
            _runtimeReturnIndex = 0;
            var baseRecipeId = ResolveInitialLegacyRecipeId();
            _legacyDuration = ResolveLegacyDuration(baseRecipeId);
            _legacyProgress = 0f;
            _runningSituation = new RunningSituation
            {
                stationId = stationId,
                verbId = verbId,
                situationId = string.Empty,
                currentPhaseId = string.Empty,
                phaseTicksDone = 0,
                slotCardInstanceIds = BuildSlotInstanceIdSnapshot(),
                progress = 0f,
                duration = _legacyDuration,
                tickSec = 0f,
                totalTicks = 0,
                ticksDone = 0,
                elapsedSec = 0f,
                nextTickTime = 0f,
                counters = new Dictionary<string, int>(StringComparer.Ordinal),
                committedStageKeys = new List<string>(),
                runningPhase = "legacy",
                baseRecipeId = baseRecipeId,
                resolveRecipeId = baseRecipeId,
                linkedQueue = new List<string>(),
                altLocked = false,
                aborted = false,
                locked = true
            };
            _isRunning = true;
            SetAbortMessage(string.Empty);
            SetPhaseStatus(string.Empty);

            foreach (var card in cards)
            {
                _tableRoot.SetCardLockState(card, true);
            }

            SetMessage(UseChinese
                ? $"{GetVerbDisplayLabel()} 已开始。"
                : $"{GetVerbDisplayLabel()} started.");
            _tableRoot.EventBus?.Publish(
                GameEventType.StationStarted,
                UseChinese
                    ? $"{GetVerbDisplayLabel()} 已开始。"
                    : $"{GetVerbDisplayLabel()} started.",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                });
            RefreshPreview();
            UpdateCountdownText();
        }

        private void StartSituationMode(SituationDefinition situationDefinition)
        {
            _activeSituationDefinition = situationDefinition;
            _runtimeOutputIndex = 0;
            _runtimeReturnIndex = 0;
            _lastConditionTrace.Clear();

            _runningSituation = new RunningSituation
            {
                stationId = stationId,
                verbId = verbId,
                situationId = situationDefinition.id,
                currentPhaseId = string.Empty,
                phaseTicksDone = 0,
                slotCardInstanceIds = BuildSlotInstanceIdSnapshot(),
                progress = 0f,
                duration = 0f,
                tickSec = Mathf.Max(0.1f, situationDefinition.tickSec),
                totalTicks = Mathf.Max(1, situationDefinition.totalTicks),
                ticksDone = 0,
                elapsedSec = 0f,
                nextTickTime = Mathf.Max(0.1f, situationDefinition.tickSec),
                counters = CloneCounterMap(situationDefinition.countersInit),
                committedStageKeys = new List<string>(),
                runningPhase = "onStart",
                baseRecipeId = string.Empty,
                resolveRecipeId = string.Empty,
                linkedQueue = new List<string>(),
                altLocked = false,
                aborted = false,
                locked = true
            };

            _legacyProgress = 0f;
            _legacyDuration = 0f;
            _isRunning = true;
            SetAbortMessage(string.Empty);

            foreach (var card in GatherCurrentCards())
            {
                _tableRoot.SetCardLockState(card, true);
            }

            _tableRoot.EventBus?.Publish(
                GameEventType.StationStarted,
                $"{GetVerbDisplayLabel()} started ({situationDefinition.id}).",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                        eventRecord.verbId = verbId;
                        eventRecord.recipeId = situationDefinition.id;
                    });
            AppendConditionTrace($"start situation={situationDefinition.id}");

            RunSituationStage("onStart", "onStart:0", situationDefinition.onStart);

            if (IsPhasedDefinition(situationDefinition))
            {
                var startPhaseId = ResolveStartPhaseId(situationDefinition);
                if (!TransitionToPhase(startPhaseId, includeExitFromCurrent: false, reason: "start"))
                {
                    AbortSituation(UseChinese
                        ? $"缺失起始阶段：{startPhaseId}"
                        : $"Missing start phase: {startPhaseId}");
                    return;
                }
            }
            else
            {
                _runningSituation.tickSec = Mathf.Max(0.1f, situationDefinition.tickSec);
                _runningSituation.totalTicks = Mathf.Max(1, situationDefinition.totalTicks);
                _runningSituation.nextTickTime = _runningSituation.tickSec;
                SetPhaseStatus(string.Empty);
            }

            if (_tableRoot.SituationRunner.EvaluateAbort(situationDefinition, _runningSituation, out var abortReason))
            {
                AbortSituation(abortReason);
                return;
            }

            UpdateSituationProgressUI();
            SetMessage(UseChinese
                ? $"{GetVerbDisplayLabel()} 运行中。"
                : $"{GetVerbDisplayLabel()} running.");
            RefreshPreview();
            UpdateCountdownText();
        }

        private void TickLegacyMode(float deltaTime)
        {
            if (_runningSituation == null)
            {
                var fallbackRecipeId = ResolveInitialLegacyRecipeId();
                _runningSituation = new RunningSituation
                {
                    stationId = stationId,
                    verbId = verbId,
                    runningPhase = "legacy",
                    baseRecipeId = fallbackRecipeId,
                    resolveRecipeId = fallbackRecipeId,
                    linkedQueue = new List<string>(),
                    locked = true
                };
            }

            _legacyProgress += deltaTime;
            _runningSituation.progress = _legacyProgress;
            _runningSituation.duration = _legacyDuration;
            if (progressBar != null && _legacyDuration > 0f)
            {
                progressBar.value = Mathf.Clamp01(_legacyProgress / _legacyDuration);
            }

            if (_legacyProgress < _legacyDuration)
            {
                return;
            }

            ResolveLegacySituation();
        }

        private void TickSituationMode(float deltaTime)
        {
            if (_runningSituation == null || _activeSituationDefinition == null)
            {
                _isRunning = false;
                return;
            }

            if (IsPhasedSituationActive())
            {
                TickPhasedSituationMode(deltaTime);
                return;
            }

            TickSimpleSituationMode(deltaTime);
        }

        private void TickSimpleSituationMode(float deltaTime)
        {
            _runningSituation.tickSec = Mathf.Max(0.1f, _runningSituation.tickSec);
            _runningSituation.elapsedSec += Mathf.Max(0f, deltaTime);
            _runningSituation.nextTickTime = Mathf.Max(0f, _runningSituation.tickSec - _runningSituation.elapsedSec);

            var processedTicks = 0;
            while (_isRunning
                   && _runningSituation.ticksDone < _runningSituation.totalTicks
                   && processedTicks < MaxSituationTicksPerFrame)
            {
                var tickSec = Mathf.Max(0.1f, _runningSituation.tickSec);
                _runningSituation.tickSec = tickSec;
                if (_runningSituation.elapsedSec < tickSec)
                {
                    break;
                }

                _runningSituation.elapsedSec -= tickSec;
                _runningSituation.ticksDone += 1;
                _runningSituation.progress = _runningSituation.ticksDone;
                _runningSituation.duration = _runningSituation.totalTicks;
                processedTicks += 1;
                RunSituationStage(
                    "onTick",
                    $"onTick:{_runningSituation.ticksDone}",
                    _activeSituationDefinition.onTick);
                PublishTickEvent("simple", _runningSituation.ticksDone, _runningSituation.totalTicks);

                var abortMatched = _tableRoot.SituationRunner.EvaluateAbort(
                    _activeSituationDefinition,
                    _runningSituation,
                    out var abortReason);
                AppendConditionTrace(abortMatched
                    ? $"abort matched: {abortReason}"
                    : "abort check: no match");
                if (abortMatched)
                {
                    AbortSituation(abortReason);
                    return;
                }

                if (_runningSituation.ticksDone >= _runningSituation.totalTicks)
                {
                    CompleteSituation();
                    return;
                }
            }

            _runningSituation.nextTickTime = Mathf.Max(0f, _runningSituation.tickSec - _runningSituation.elapsedSec);
            UpdateSituationProgressUI();
            RefreshPreview();
        }

        private void TickPhasedSituationMode(float deltaTime)
        {
            if (!TryGetCurrentPhase(out var phase))
            {
                AbortSituation(UseChinese
                    ? $"缺失阶段：{_runningSituation.currentPhaseId}"
                    : $"Missing phase: {_runningSituation.currentPhaseId}");
                return;
            }

            if (phase.totalTicks > 0
                && _runningSituation.phaseTicksDone >= phase.totalTicks
                && string.IsNullOrWhiteSpace(phase.autoNextOnTicksComplete)
                && !phase.autoCompleteOnTicksComplete)
            {
                _runningSituation.nextTickTime = 0f;
                UpdateSituationProgressUI();
                RefreshPreview();
                return;
            }

            _runningSituation.elapsedSec += Mathf.Max(0f, deltaTime);
            _runningSituation.nextTickTime = Mathf.Max(0f, _runningSituation.tickSec - _runningSituation.elapsedSec);

            var processedTicks = 0;
            while (_isRunning && processedTicks < MaxSituationTicksPerFrame)
            {
                if (!TryGetCurrentPhase(out phase))
                {
                    AbortSituation(UseChinese
                        ? $"缺失阶段：{_runningSituation.currentPhaseId}"
                        : $"Missing phase: {_runningSituation.currentPhaseId}");
                    return;
                }

                var tickSec = Mathf.Max(0.1f, _runningSituation.tickSec);
                _runningSituation.tickSec = tickSec;
                if (_runningSituation.elapsedSec < tickSec)
                {
                    break;
                }

                _runningSituation.elapsedSec -= tickSec;
                _runningSituation.phaseTicksDone += 1;
                _runningSituation.ticksDone += 1;
                _runningSituation.progress = _runningSituation.phaseTicksDone;
                _runningSituation.duration = Mathf.Max(0f, phase.totalTicks);
                processedTicks += 1;
                RunSituationStage(
                    $"phase:{phase.id}/onTick",
                    $"phase:{phase.id}/onTick:{_runningSituation.phaseTicksDone}",
                    phase.onTick);
                PublishTickEvent(phase.id, _runningSituation.phaseTicksDone, phase.totalTicks);

                var abortMatched = _tableRoot.SituationRunner.EvaluateAbort(
                    _activeSituationDefinition,
                    _runningSituation,
                    out var abortReason);
                AppendConditionTrace(abortMatched
                    ? $"abort matched: {abortReason}"
                    : "abort check: no match");
                if (abortMatched)
                {
                    AbortSituation(abortReason);
                    return;
                }

                if (TryHandlePhaseTransitions(phase))
                {
                    if (!_isRunning)
                    {
                        return;
                    }

                    continue;
                }

                if (phase.totalTicks > 0 && _runningSituation.phaseTicksDone >= phase.totalTicks)
                {
                    if (!string.IsNullOrWhiteSpace(phase.autoNextOnTicksComplete))
                    {
                        if (!TransitionToPhase(phase.autoNextOnTicksComplete, includeExitFromCurrent: true, reason: "autoNext"))
                        {
                            AbortSituation(UseChinese
                                ? $"缺失阶段：{phase.autoNextOnTicksComplete}"
                                : $"Missing phase: {phase.autoNextOnTicksComplete}");
                            return;
                        }

                        continue;
                    }

                    if (phase.autoCompleteOnTicksComplete)
                    {
                        CompleteSituation();
                        return;
                    }

                    _runningSituation.nextTickTime = 0f;
                    break;
                }
            }

            _runningSituation.nextTickTime = Mathf.Max(0f, _runningSituation.tickSec - _runningSituation.elapsedSec);
            UpdateSituationProgressUI();
            RefreshPreview();
        }

        private bool TryHandlePhaseTransitions(SituationPhaseDefinition phase)
        {
            if (phase == null)
            {
                return false;
            }

            var transitions = phase.transitions ?? new List<SituationTransitionDefinition>();
            foreach (var transition in transitions)
            {
                if (transition == null || string.IsNullOrWhiteSpace(transition.to))
                {
                    continue;
                }

                var allSatisfied = transition.ifAll == null
                                   || transition.ifAll.Count == 0
                                   || _tableRoot.SituationRunner.EvaluateAll(transition.ifAll, _runningSituation);
                var anySatisfied = transition.ifAny == null
                                   || transition.ifAny.Count == 0
                                   || _tableRoot.SituationRunner.EvaluateAny(transition.ifAny, _runningSituation);
                var allText = transition.ifAll != null && transition.ifAll.Count > 0
                    ? string.Join(" & ", transition.ifAll.Select(FormatCondition))
                    : "none";
                var anyText = transition.ifAny != null && transition.ifAny.Count > 0
                    ? string.Join(" | ", transition.ifAny.Select(FormatCondition))
                    : "none";
                AppendConditionTrace(
                    $"transition {phase.id}->{transition.to} all={allSatisfied} ({allText}) any={anySatisfied} ({anyText})");

                if (!allSatisfied)
                {
                    continue;
                }

                if (!anySatisfied)
                {
                    continue;
                }

                if (!TransitionToPhase(transition.to, includeExitFromCurrent: true, reason: "transition"))
                {
                    AbortSituation(UseChinese
                        ? $"缺失阶段：{transition.to}"
                        : $"Missing phase: {transition.to}");
                    return true;
                }

                return true;
            }

            return false;
        }

        private bool TransitionToPhase(string targetPhaseId, bool includeExitFromCurrent, string reason)
        {
            if (_runningSituation == null || _activeSituationDefinition == null)
            {
                return false;
            }

            if (!TryGetPhaseById(_activeSituationDefinition, targetPhaseId, out var targetPhase))
            {
                return false;
            }

            if (includeExitFromCurrent
                && TryGetCurrentPhase(out var currentPhase)
                && currentPhase != null)
            {
                RunSituationStage(
                    $"phase:{currentPhase.id}/onExit",
                    $"phase:{currentPhase.id}/onExit:{_runningSituation.ticksDone}",
                    currentPhase.onExit);
            }

            _runningSituation.currentPhaseId = targetPhase.id;
            _runningSituation.phaseTicksDone = 0;
            _runningSituation.elapsedSec = 0f;
            _runningSituation.tickSec = Mathf.Max(0.1f, targetPhase.tickSec);
            _runningSituation.totalTicks = targetPhase.totalTicks;
            _runningSituation.progress = 0f;
            _runningSituation.duration = Mathf.Max(0f, targetPhase.totalTicks);
            _runningSituation.nextTickTime = _runningSituation.tickSec;
            RunSituationStage(
                $"phase:{targetPhase.id}/onEnter",
                $"phase:{targetPhase.id}/onEnter:{_runningSituation.ticksDone}",
                targetPhase.onEnter);
            SetPhaseStatus(targetPhase.statusText);
            UpdateSituationProgressUI();

            _tableRoot.EventBus?.Publish(
                GameEventType.StationTick,
                $"{GetVerbDisplayLabel()} phase -> {targetPhase.id} ({reason})",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                    eventRecord.recipeId = _runningSituation.situationId;
                });

            return true;
        }

        private void PublishTickEvent(string phaseId, int ticksDone, int totalTicks)
        {
            var counterSummary = BuildCounterSummary(_runningSituation.counters);
            var progress = BuildPhaseProgressText(totalTicks, ticksDone);
            _tableRoot.EventBus?.Publish(
                GameEventType.StationTick,
                $"{GetVerbDisplayLabel()} [{phaseId}] tick {progress}. {counterSummary}",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                    eventRecord.recipeId = _runningSituation.situationId;
                });
        }

        private void CompleteSituation()
        {
            if (!_isRunning || _runningSituation == null || _activeSituationDefinition == null)
            {
                return;
            }

            if (IsPhasedSituationActive() && TryGetCurrentPhase(out var phaseOnComplete) && phaseOnComplete != null)
            {
                RunSituationStage(
                    $"phase:{phaseOnComplete.id}/onExit",
                    $"phase:{phaseOnComplete.id}/onExit:{_runningSituation.ticksDone}",
                    phaseOnComplete.onExit);
            }

            RunSituationStage(
                "onComplete",
                $"onComplete:{_runningSituation.ticksDone}",
                _activeSituationDefinition.onComplete);
            ReleaseRemainingSlotCards();

            _tableRoot.EventBus?.Publish(
                GameEventType.StationCompleted,
                $"{GetVerbDisplayLabel()} completed ({_runningSituation.situationId}).",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                    eventRecord.recipeId = _runningSituation.situationId;
                });

            FinishRun();
            SetMessage(UseChinese
                ? $"{GetVerbDisplayLabel()} 已完成。"
                : $"{GetVerbDisplayLabel()} completed.");
        }

        private void AbortSituation(string abortReason)
        {
            if (!_isRunning || _runningSituation == null || _activeSituationDefinition == null)
            {
                return;
            }

            if (IsPhasedSituationActive() && TryGetCurrentPhase(out var phaseOnAbort) && phaseOnAbort != null)
            {
                RunSituationStage(
                    $"phase:{phaseOnAbort.id}/onExit",
                    $"phase:{phaseOnAbort.id}/onExit:{_runningSituation.ticksDone}",
                    phaseOnAbort.onExit);
            }

            _runningSituation.aborted = true;
            RunSituationStage(
                "onAbort",
                $"onAbort:{_runningSituation.ticksDone}",
                _activeSituationDefinition.onAbort);
            ReleaseRemainingSlotCards();

            var tip = string.IsNullOrWhiteSpace(abortReason)
                ? LocalizeText("事件已中止。", "Situation aborted.")
                : (UseChinese
                    ? $"事件已中止：{abortReason}"
                    : $"Situation aborted: {abortReason}");
            SetAbortMessage(tip);

            _tableRoot.EventBus?.Publish(
                GameEventType.StationAborted,
                $"{GetVerbDisplayLabel()} aborted ({_runningSituation.situationId}): {abortReason}",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                    eventRecord.recipeId = _runningSituation.situationId;
                });

            FinishRun();
            SetMessage(tip);
        }

        private void FinishRun()
        {
            _isRunning = false;
            _legacyProgress = 0f;
            _legacyDuration = 0f;

            if (progressBar != null)
            {
                progressBar.value = 0f;
            }

            if (countersText != null)
            {
                countersText.text = string.Empty;
            }

            SetPhaseStatus(string.Empty);
            _runningSituation = null;
            _activeSituationDefinition = null;
            _runtimeOutputIndex = 0;
            _runtimeReturnIndex = 0;
            RefreshPreview();
            UpdateCountdownText();
        }

        private void ResolveLegacySituation()
        {
            var slotInputs = GatherSlotInputs();
            var activeRecipeId = RecipeFsmSystem.ResolveActiveRecipeId(_runningSituation);
            RecipeResult result;
            if (!string.IsNullOrWhiteSpace(activeRecipeId))
            {
                result = _tableRoot.RecipeEngine.ResolveRecipeById(activeRecipeId, slotInputs);
            }
            else
            {
                result = _tableRoot.RecipeEngine.Resolve(verbId, slotInputs, _tableRoot.GlobalAspects);
            }

            ApplyConsumeAndReturns(result.consumedInstanceIds, result.returnedInstanceIds, result.matchedRecipeId);
            SpawnPlan(result.spawned, result.matchedRecipeId, "recipe");

            if (_runningSituation != null)
            {
                var resolvedRecipeId = !string.IsNullOrWhiteSpace(result.matchedRecipeId)
                    ? result.matchedRecipeId
                    : activeRecipeId;
                QueueInducedRecipesForNextTick(result, resolvedRecipeId);
                var nextRecipeId = _recipeFsmSystem.ApplyCompletion(_runningSituation, resolvedRecipeId, _tableRoot.Content);
                if (!string.IsNullOrWhiteSpace(nextRecipeId))
                {
                    BeginLegacyRecipeLeg(nextRecipeId);
                    _tableRoot.EventBus?.Publish(
                        GameEventType.StationTick,
                        $"{GetVerbDisplayLabel()} chain -> {nextRecipeId}",
                        eventRecord =>
                        {
                            eventRecord.stationId = stationId;
                            eventRecord.verbId = verbId;
                            eventRecord.recipeId = nextRecipeId;
                        });
                    RefreshPreview();
                    UpdateCountdownText();
                    return;
                }
            }

            _isRunning = false;
            _legacyProgress = 0f;
            _legacyDuration = 0f;
            _runningSituation = null;

            if (progressBar != null)
            {
                progressBar.value = 0f;
            }

            SetMessage(result.message);
            _tableRoot.EventBus?.Publish(
                GameEventType.StationCompleted,
                $"{GetVerbDisplayLabel()} completed: {result.message}",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                    eventRecord.recipeId = result.matchedRecipeId;
                });
            RefreshPreview();
            UpdateCountdownText();
        }

        private string ResolveInitialLegacyRecipeId()
        {
            if (_tableRoot == null || _tableRoot.RecipeEngine == null)
            {
                return string.Empty;
            }

            return _tableRoot.RecipeEngine.FindBestRecipeId(verbId, GatherSlotInputs(), _tableRoot.GlobalAspects);
        }

        private void QueueInducedRecipesForNextTick(RecipeResult result, string sourceRecipeId)
        {
            if (_tableRoot == null
                || _runningSituation == null
                || result == null)
            {
                return;
            }

            var inducedEntries = BuildInducedEntries(result);
            if (inducedEntries.Count == 0)
            {
                return;
            }

            var dueTick = _tableRoot.CurrentSimulationTick + 1;
            var stageKey = $"{_runningSituation.runningPhase}:{_runningSituation.ticksDone}:{_runningSituation.phaseTicksDone}";
            for (var index = 0; index < inducedEntries.Count; index += 1)
            {
                var inducedEntry = inducedEntries[index];
                var inducedRecipeId = inducedEntry.recipeId;
                if (string.IsNullOrWhiteSpace(inducedRecipeId))
                {
                    continue;
                }

                var induceDefinition = ResolveInduceDefinitionForThrottle(
                    sourceRecipeId,
                    inducedRecipeId,
                    inducedEntry.induceIndex);
                if (!_tableRoot.TryConsumeInduceThrottle(
                        induceDefinition,
                        sourceRecipeId,
                        inducedRecipeId,
                        inducedEntry.induceIndex,
                        inducedEntry.sourceInstanceId,
                        _runningSituation.situationId))
                {
                    continue;
                }

                var eventKey =
                    $"RunRecipe|station:{stationId}|verb:{verbId}|source:{sourceRecipeId}|target:{inducedRecipeId}|induce:{inducedEntry.induceIndex}|sourceCard:{inducedEntry.sourceInstanceId}|situation:{_runningSituation.situationId}|stage:{stageKey}|due:{dueTick}|index:{index}";
                _tableRoot.EnqueueRunRecipeEvent(
                    eventKey,
                    dueTick,
                    inducedRecipeId,
                    sourceRecipeId,
                    stationId,
                    verbId,
                    _runningSituation.situationId,
                    stageKey);
            }
        }

        private static List<RecipeResult.InducedRecipeEntry> BuildInducedEntries(RecipeResult result)
        {
            if (result == null)
            {
                return new List<RecipeResult.InducedRecipeEntry>();
            }

            if (result.inducedRecipes != null && result.inducedRecipes.Count > 0)
            {
                return result.inducedRecipes
                    .Where(entry => entry != null)
                    .Select(entry => new RecipeResult.InducedRecipeEntry
                    {
                        recipeId = entry.recipeId ?? string.Empty,
                        sourceInstanceId = entry.sourceInstanceId ?? string.Empty,
                        induceIndex = entry.induceIndex
                    })
                    .ToList();
            }

            return (result.inducedRecipeIds ?? new List<string>())
                .Select(recipeId => new RecipeResult.InducedRecipeEntry
                {
                    recipeId = recipeId ?? string.Empty,
                    sourceInstanceId = string.Empty,
                    induceIndex = -1
                })
                .ToList();
        }

        private RecipeInduceDefinition ResolveInduceDefinitionForThrottle(
            string sourceRecipeId,
            string targetRecipeId,
            int induceIndex)
        {
            if (_tableRoot == null
                || _tableRoot.Content == null
                || string.IsNullOrWhiteSpace(sourceRecipeId)
                || !_tableRoot.Content.TryGetRecipe(sourceRecipeId, out var sourceRecipe)
                || sourceRecipe == null)
            {
                return null;
            }

            var induces = sourceRecipe.induces ?? new List<RecipeInduceDefinition>();
            if (induceIndex >= 0 && induceIndex < induces.Count)
            {
                var indexed = induces[induceIndex];
                if (indexed != null
                    && string.Equals(indexed.recipeId, targetRecipeId, StringComparison.Ordinal))
                {
                    return indexed;
                }
            }

            for (var index = 0; index < induces.Count; index += 1)
            {
                var induce = induces[index];
                if (induce != null && string.Equals(induce.recipeId, targetRecipeId, StringComparison.Ordinal))
                {
                    return induce;
                }
            }

            return null;
        }

        private void BeginLegacyRecipeLeg(string recipeId)
        {
            if (_runningSituation == null)
            {
                return;
            }

            _runningSituation.baseRecipeId = recipeId ?? string.Empty;
            _runningSituation.resolveRecipeId = recipeId ?? string.Empty;
            _runningSituation.altLocked = false;
            _runningSituation.runningPhase = "legacy";

            _legacyDuration = ResolveLegacyDuration(recipeId);
            _legacyProgress = 0f;
            _runningSituation.progress = 0f;
            _runningSituation.duration = _legacyDuration;
            _runningSituation.slotCardInstanceIds = BuildSlotInstanceIdSnapshot();

            if (progressBar != null)
            {
                progressBar.value = 0f;
            }

            foreach (var card in GatherCurrentCards())
            {
                _tableRoot.SetCardLockState(card, true);
            }

            SetMessage($"{GetVerbDisplayLabel()} continues.");
        }

        private float ResolveLegacyDuration(string recipeId)
        {
            if (_tableRoot != null
                && _tableRoot.Content != null
                && !string.IsNullOrWhiteSpace(recipeId)
                && _tableRoot.Content.TryGetRecipe(recipeId, out var recipe)
                && recipe != null
                && recipe.durationSec > 0f)
            {
                return recipe.durationSec;
            }

            return _verb.durationSec > 0f ? _verb.durationSec : 5f;
        }

        private void ApplySituationEffects(string phaseName, string stageKey, IReadOnlyList<SituationEffect> effects)
        {
            if (_runningSituation == null || _tableRoot.SituationRunner == null)
            {
                return;
            }

            var plan = _tableRoot.SituationRunner.ExecuteEffects(
                _runningSituation,
                GatherSlotInputs(),
                effects,
                phaseName,
                stageKey);

            if (plan.skippedAsCommitted)
            {
                _runningSituation.runningPhase = phaseName ?? string.Empty;
                UpdateSituationProgressUI();
                return;
            }

            foreach (var pair in plan.globalAspectDeltas)
            {
                _tableRoot.AddGlobalAspect(pair.Key, pair.Value);
            }

            foreach (var logText in plan.logs)
            {
                _tableRoot.EventBus?.Publish(
                    GameEventType.StationTick,
                    $"{GetVerbDisplayLabel()}/{phaseName}: {logText}",
                    eventRecord =>
                    {
                        eventRecord.stationId = stationId;
                        eventRecord.verbId = verbId;
                        eventRecord.recipeId = _runningSituation.situationId;
                    });

                SetMessage(logText);
            }

            foreach (var mutation in plan.mutations)
            {
                if (mutation == null)
                {
                    continue;
                }

                if (!_tableRoot.TableSystem.ReplaceCardDefinition(mutation.instanceId, mutation.toId))
                {
                    continue;
                }

                _tableRoot.EventBus?.Publish(
                    GameEventType.StationTick,
                    $"Input mutated: {mutation.instanceId} -> {mutation.toId}",
                    eventRecord =>
                    {
                        eventRecord.stationId = stationId;
                        eventRecord.verbId = verbId;
                        eventRecord.cardInstanceId = mutation.instanceId;
                        eventRecord.cardDefId = mutation.toId;
                        eventRecord.recipeId = _runningSituation.situationId;
                    });
            }

            ApplyConsumeAndReturns(plan.consumedInstanceIds, plan.returnedInstanceIds, _runningSituation.situationId);
            ApplyConsumeOne(plan.consumeOneInstanceIds, _runningSituation.situationId);
            SpawnPlan(plan.spawned, _runningSituation.situationId, "situation");

            foreach (var deckDraw in plan.deckDraws)
            {
                if (deckDraw == null)
                {
                    continue;
                }

                _tableRoot.DrawFromDeckForSituation(
                    deckDraw.deckId,
                    deckDraw.count,
                    deckDraw.to,
                    transform as RectTransform,
                    _runningSituation.situationId);
            }

            _tableRoot.SituationRunner.CommitStage(_runningSituation, plan);
            _runningSituation.runningPhase = phaseName ?? string.Empty;
            UpdateSituationProgressUI();
        }

        private void RunSituationStage(string stageName, string stageKey, IReadOnlyList<SituationEffect> effects)
        {
            if (_runningSituation == null)
            {
                return;
            }

            ApplySituationEffects(stageName, stageKey, effects);
        }

        private void ApplyConsumeAndReturns(
            IReadOnlyCollection<string> consumedIds,
            IReadOnlyCollection<string> returnedIds,
            string sourceId)
        {
            var consumedSet = new HashSet<string>(consumedIds ?? Array.Empty<string>(), StringComparer.Ordinal);
            var returnedSet = new HashSet<string>(returnedIds ?? Array.Empty<string>(), StringComparer.Ordinal);

            foreach (var slot in _slotViews)
            {
                var card = slot.CurrentCard;
                if (card == null)
                {
                    continue;
                }

                if (consumedSet.Contains(card.Instance.instanceId))
                {
                    slot.ClearCardReference(card);
                    card.SetCurrentSlot(null);

                    _tableRoot.EventBus?.Publish(
                        GameEventType.CardConsumed,
                        $"{card.Instance.defId} consumed by {GetVerbDisplayLabel()}.",
                        eventRecord =>
                        {
                            eventRecord.stationId = stationId;
                            eventRecord.verbId = verbId;
                            eventRecord.cardDefId = card.Instance.defId;
                            eventRecord.cardInstanceId = card.Instance.instanceId;
                            eventRecord.recipeId = sourceId;
                        });

                    _tableRoot.DestroyCard(card.Instance.instanceId);
                    continue;
                }

                if (!returnedSet.Contains(card.Instance.instanceId))
                {
                    continue;
                }

                slot.ClearCardReference(card);
                card.SetCurrentSlot(null);
                var returnPoint = _tableRoot.GetStationReturnPoint(transform as RectTransform, _runtimeReturnIndex);
                _runtimeReturnIndex += 1;
                _tableRoot.ReturnCardToTable(card, returnPoint);

                _tableRoot.EventBus?.Publish(
                    GameEventType.CardReturned,
                    $"{card.Instance.defId} returned by {GetVerbDisplayLabel()}.",
                    eventRecord =>
                    {
                        eventRecord.stationId = stationId;
                        eventRecord.verbId = verbId;
                        eventRecord.cardDefId = card.Instance.defId;
                        eventRecord.cardInstanceId = card.Instance.instanceId;
                        eventRecord.recipeId = sourceId;
                    });
            }
        }

        private void ApplyConsumeOne(IReadOnlyCollection<string> consumeOneIds, string sourceId)
        {
            if (consumeOneIds == null || consumeOneIds.Count == 0)
            {
                return;
            }

            var consumeSet = new HashSet<string>(consumeOneIds, StringComparer.Ordinal);
            foreach (var slot in _slotViews)
            {
                var card = slot.CurrentCard;
                if (card == null || !consumeSet.Contains(card.Instance.instanceId))
                {
                    continue;
                }

                if (!_tableRoot.TableSystem.TryGetCard(card.Instance.instanceId, out var runtimeCard))
                {
                    slot.ClearCardReference(card);
                    card.SetCurrentSlot(null);
                    continue;
                }

                _tableRoot.EventBus?.Publish(
                    GameEventType.CardConsumed,
                    $"{card.Instance.defId} partially consumed by {GetVerbDisplayLabel()}.",
                    eventRecord =>
                    {
                        eventRecord.stationId = stationId;
                        eventRecord.verbId = verbId;
                        eventRecord.cardDefId = card.Instance.defId;
                        eventRecord.cardInstanceId = card.Instance.instanceId;
                        eventRecord.recipeId = sourceId;
                    });

                if (runtimeCard.stackCount > 1)
                {
                    _tableRoot.TableSystem.SetStackCount(runtimeCard.instanceId, runtimeCard.stackCount - 1);
                }
                else
                {
                    slot.ClearCardReference(card);
                    card.SetCurrentSlot(null);
                    _tableRoot.DestroyCard(runtimeCard.instanceId);
                }
            }
        }

        private void SpawnPlan(IReadOnlyList<RecipeResult.SpawnEntry> spawnEntries, string sourceId, string sourceType)
        {
            if (spawnEntries == null)
            {
                return;
            }

            foreach (var spawn in spawnEntries)
            {
                if (spawn == null)
                {
                    continue;
                }

                var spawnCount = Mathf.Max(0, spawn.count);
                for (var index = 0; index < spawnCount; index += 1)
                {
                    var placed = SpawnWithPlacement(
                        spawn.defId,
                        spawn.spawnAt,
                        _runtimeOutputIndex,
                        sourceId,
                        sourceType);

                    if (placed != null)
                    {
                        _runtimeOutputIndex += 1;
                    }
                }

                if (spawnCount > 0)
                {
                    _tableRoot.RegisterProducedCard(spawn.defId, spawnCount);
                }
            }
        }

        private void ReleaseRemainingSlotCards()
        {
            foreach (var slot in _slotViews)
            {
                var card = slot.CurrentCard;
                if (card == null)
                {
                    continue;
                }

                slot.ClearCardReference(card);
                card.SetCurrentSlot(null);
                _tableRoot.SetCardLockState(card, false);
                var returnPoint = _tableRoot.GetStationReturnPoint(transform as RectTransform, _runtimeReturnIndex);
                _runtimeReturnIndex += 1;
                _tableRoot.ReturnCardToTable(card, returnPoint);
            }
        }

        private List<CardView> GatherCurrentCards()
        {
            var cards = new List<CardView>();
            foreach (var slot in _slotViews)
            {
                if (slot.CurrentCard != null)
                {
                    cards.Add(slot.CurrentCard);
                }
            }

            return cards;
        }

        private List<string> BuildSlotInstanceIdSnapshot()
        {
            var slotIds = new List<string>(_slotViews.Count);
            foreach (var slot in _slotViews)
            {
                slotIds.Add(slot.CurrentCard != null ? slot.CurrentCard.Instance.instanceId : string.Empty);
            }

            return slotIds;
        }

        private HashSet<string> AssignSavedCardsToSlots(IReadOnlyList<string> slotCardInstanceIds, bool lockCards)
        {
            var assignedIds = new HashSet<string>(StringComparer.Ordinal);
            var slotIds = slotCardInstanceIds ?? new List<string>();
            for (var index = 0; index < _slotViews.Count; index += 1)
            {
                var slot = _slotViews[index];
                slot.ClearCardReference();

                if (index >= slotIds.Count)
                {
                    continue;
                }

                var cardInstanceId = slotIds[index];
                if (string.IsNullOrWhiteSpace(cardInstanceId)
                    || !_tableRoot.TryGetCardView(cardInstanceId, out var cardView))
                {
                    continue;
                }

                cardView.SetLocked(false);
                _tableRoot.TableSystem.SetCardState(cardInstanceId, CardRuntimeState.Idle);
                if (!slot.CanAcceptCard(cardView))
                {
                    continue;
                }

                if (_tableRoot.TryAssignCardToSlot(slot, cardView))
                {
                    _tableRoot.SetCardLockState(cardView, lockCards);
                    assignedIds.Add(cardInstanceId);
                }
            }

            return assignedIds;
        }

        private static int CountRequiredInputReferences(IReadOnlyList<string> slotCardInstanceIds, int slotCount)
        {
            if (slotCardInstanceIds == null)
            {
                return 0;
            }

            var count = 0;
            var upperBound = Mathf.Max(0, Mathf.Min(slotCount, slotCardInstanceIds.Count));
            for (var index = 0; index < upperBound; index += 1)
            {
                var instanceId = slotCardInstanceIds[index];
                if (!string.IsNullOrWhiteSpace(instanceId))
                {
                    count += 1;
                }
            }

            return count;
        }

        private void CancelInvalidResume(int requiredInputs, int restoredInputs)
        {
            _activeSituationDefinition = null;
            _runningSituation = null;
            _isRunning = false;
            _legacyDuration = 0f;
            _legacyProgress = 0f;

            foreach (var slot in _slotViews)
            {
                if (slot.CurrentCard == null)
                {
                    continue;
                }

                _tableRoot.SetCardLockState(slot.CurrentCard, false);
            }

            if (progressBar != null)
            {
                progressBar.value = 0f;
            }

            SetPhaseStatus(string.Empty);
            SetAbortMessage(LocalizeText(
                "恢复已取消：缺少锁定输入。",
                "Resume canceled: missing locked inputs."));
            SetMessage(UseChinese
                ? $"{GetVerbDisplayLabel()} 恢复失败（已恢复 {restoredInputs}/{requiredInputs} 个输入）。"
                : $"{GetVerbDisplayLabel()} resume failed (restored {restoredInputs}/{requiredInputs} inputs).");

            _tableRoot.EventBus?.Publish(
                GameEventType.Load,
                $"Resume cancelled for situation on station {stationId}: restored {restoredInputs}/{requiredInputs} locked inputs.",
                eventRecord =>
                {
                    eventRecord.stationId = stationId;
                    eventRecord.verbId = verbId;
                });
        }

        private void SetMessage(string message)
        {
            if (messageText != null)
            {
                messageText.text = message;
            }
        }

        private void SetAbortMessage(string message)
        {
            if (abortText == null)
            {
                return;
            }

            abortText.text = message;
            abortText.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
        }

        private void SetPhaseStatus(string message)
        {
            if (phaseStatusText == null)
            {
                return;
            }

            phaseStatusText.text = message ?? string.Empty;
            phaseStatusText.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
        }

        private void UpdateSituationProgressUI()
        {
            if (_runningSituation == null)
            {
                if (progressBar != null)
                {
                    progressBar.value = 0f;
                }

                if (countersText != null)
                {
                    countersText.text = string.Empty;
                }

                SetPhaseStatus(string.Empty);
                return;
            }

            if (IsPhasedSituationActive() && TryGetCurrentPhase(out var phase))
            {
                var totalTicks = phase.totalTicks;
                if (progressBar != null)
                {
                    progressBar.value = totalTicks > 0
                        ? Mathf.Clamp01((float)_runningSituation.phaseTicksDone / Mathf.Max(1, totalTicks))
                        : 0f;
                }

                if (countersText != null)
                {
                    var progress = BuildPhaseProgressText(totalTicks, _runningSituation.phaseTicksDone);
                    countersText.text = UseChinese
                        ? $"阶段进度: {progress}\n{BuildCounterSummary(_runningSituation.counters)}"
                        : $"Phase progress: {progress}\n{BuildCounterSummary(_runningSituation.counters)}";
                }

                SetPhaseStatus(phase.statusText);
                return;
            }

            if (progressBar != null)
            {
                var denominator = Mathf.Max(1, _runningSituation.totalTicks);
                progressBar.value = Mathf.Clamp01((float)_runningSituation.ticksDone / denominator);
            }

            if (countersText != null)
            {
                countersText.text = BuildCounterSummary(_runningSituation.counters);
            }

            SetPhaseStatus(string.Empty);
        }

        private void RefreshPreview()
        {
            if (_tableRoot == null || _verb == null)
            {
                return;
            }

            if (previewText != null)
            {
                if (_isRunning && IsSituationModeActive())
                {
                    previewText.text = BuildRunningSituationPreview();
                }
                else if (!_isRunning && _tableRoot.Content.TryGetSituationForVerb(verbId, out var previewSituation))
                {
                    previewText.text = BuildSituationPreview(previewSituation);
                }
                else
                {
                    _latestPreview = _tableRoot.RecipeEngine.Preview(verbId, GatherSlotInputs(), _tableRoot.GlobalAspects);
                    previewText.text = BuildLegacyPreviewText(_latestPreview);
                }
            }

            if (startButton != null)
            {
                if (_isRunning)
                {
                    startButton.interactable = false;
                }
                else if (_tableRoot.Content.TryGetSituationForVerb(verbId, out var startSituation))
                {
                    var hasCards = GatherCurrentCards().Count > 0;
                    startButton.interactable = !(_tableRoot != null && _tableRoot.IsLossFrozen)
                        && (!startSituation.requireInputToStart || hasCards);
                }
                else if (disableStartWhenNoRecipe)
                {
                    startButton.interactable = _latestPreview != null && _latestPreview.hasMatch;
                }
                else
                {
                    startButton.interactable = true;
                }
            }
        }

        private string BuildLegacyPreviewText(RecipePreviewResult preview)
        {
            var useChinese = UseChinese;
            if (preview == null || !preview.hasMatch)
            {
                return useChinese ? "将触发：无有效配方" : "Will trigger: no valid recipe";
            }

            var outputText = BuildOutputSummary(preview);
            var recipeLabel = preview.bestMatchRecipeId;
            var hasChallenges = false;
            RecipeDefinition matchedRecipe = null;
            if (_tableRoot.Content.TryGetRecipe(preview.bestMatchRecipeId, out var recipe))
            {
                if (!string.IsNullOrWhiteSpace(recipe.label))
                {
                    recipeLabel = $"{recipe.label} ({recipe.id})";
                }

                matchedRecipe = recipe;
                hasChallenges = recipe.challenges != null && recipe.challenges.Count > 0;
            }

            var challengeSuccessText = BuildChallengeSuccessPreviewText(
                hasChallenges,
                preview.challengeSuccessRate,
                _tableRoot != null && _tableRoot.IsChineseLanguage);
            var hints = preview.hints != null && preview.hints.Count > 0
                ? $"\n{string.Join(" | ", preview.hints)}"
                : string.Empty;

            if (hasChallenges && matchedRecipe != null)
            {
                var successOutputs = matchedRecipe.successOutputs != null && matchedRecipe.successOutputs.Count > 0
                    ? matchedRecipe.successOutputs
                    : matchedRecipe.outputs;
                var failureOutputs = matchedRecipe.failureOutputs ?? new List<OutputEntry>();
                var successSection = BuildOutputSummary(successOutputs);
                var failureSection = BuildOutputSummary(failureOutputs);
                var successLine = string.IsNullOrWhiteSpace(challengeSuccessText)
                    ? string.Empty
                    : $"<b>{challengeSuccessText}</b>\n";
                return useChinese
                    ? $"将触发：{recipeLabel}\n{successLine}成功产出：\n{successSection}\n失败产出：\n{failureSection}{hints}"
                    : $"Will trigger: {recipeLabel}\n{successLine}Success outputs:\n{successSection}\nFailure outputs:\n{failureSection}{hints}";
            }

            var outputHeading = preview.predictedOutputs != null && preview.predictedOutputs.Count > 1
                ? (useChinese ? "可能产出（按权重单选）" : "Possible outputs (weighted single pick)")
                : (useChinese ? "预计产出" : "Expected output");
            return useChinese
                ? $"将触发：{recipeLabel}\n{outputHeading}：{outputText}{hints}"
                : $"Will trigger: {recipeLabel}\n{outputHeading}: {outputText}{hints}";
        }

        public static string BuildChallengeSuccessPreviewText(
            bool hasChallenges,
            float challengeSuccessRate,
            bool useChinese = false)
        {
            if (!hasChallenges)
            {
                return string.Empty;
            }

            var rate = Mathf.Clamp01(challengeSuccessRate);
            var percentage = Mathf.RoundToInt(rate * 100f);
            return useChinese ? $"成功率：{percentage}%" : $"Success: {percentage}%";
        }

        private string BuildSituationPreview(SituationDefinition definition)
        {
            var useChinese = UseChinese;
            if (definition == null)
            {
                return useChinese ? "无事件定义" : "No situation definition";
            }

            if (!IsPhasedDefinition(definition))
            {
                var tickHints = _tableRoot.SituationRunner?.BuildPreviewHints(definition.onTick) ?? new List<string>();
                var completeHints = _tableRoot.SituationRunner?.BuildPreviewHints(definition.onComplete) ?? new List<string>();
                var abortHints = definition.abortIfAny != null && definition.abortIfAny.Count > 0
                    ? string.Join(" | ", definition.abortIfAny.Select(condition => FormatCondition(condition, useChinese)))
                    : (useChinese ? "无" : "None");

                var tickHintText = tickHints.Count > 0 ? string.Join(" | ", tickHints) : (useChinese ? "无" : "None");
                var completeHintText = completeHints.Count > 0 ? string.Join(" | ", completeHints) : (useChinese ? "无" : "None");

                return useChinese
                    ? $"将运行 {Mathf.Max(1, definition.totalTicks)} ticks（每 {Mathf.Max(0.1f, definition.tickSec):0.#}s）\n每 tick 可能：{tickHintText}\n完成阶段：{completeHintText}\n中止条件：{abortHints}"
                    : $"Will run {Mathf.Max(1, definition.totalTicks)} ticks (every {Mathf.Max(0.1f, definition.tickSec):0.#}s)\nPer tick: {tickHintText}\nCompletion: {completeHintText}\nAbort conditions: {abortHints}";
            }

            var startPhaseId = ResolveStartPhaseId(definition);
            var phaseIds = (definition.phases ?? new List<SituationPhaseDefinition>())
                .Where(phase => phase != null && !string.IsNullOrWhiteSpace(phase.id))
                .Select(phase => phase.id)
                .ToList();
            var chain = phaseIds.Count > 0 ? string.Join(" -> ", phaseIds) : "(none)";

            var branchTargets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var phase in definition.phases ?? new List<SituationPhaseDefinition>())
            {
                foreach (var transition in phase.transitions ?? new List<SituationTransitionDefinition>())
                {
                    if (transition != null && !string.IsNullOrWhiteSpace(transition.to))
                    {
                        branchTargets.Add(transition.to);
                    }
                }
            }

            var branchText = branchTargets.Count > 0
                ? string.Join(" | ", branchTargets.OrderBy(value => value, StringComparer.Ordinal))
                : (useChinese ? "无" : "None");

            return useChinese
                ? $"起始阶段：{startPhaseId}\n阶段链：{chain}\n可能进入：{branchText}"
                : $"Start phase: {startPhaseId}\nPhase chain: {chain}\nPossible transitions: {branchText}";
        }

        private string BuildRunningSituationPreview()
        {
            var useChinese = UseChinese;
            if (_runningSituation == null)
            {
                return useChinese ? "运行中..." : "Running...";
            }

            if (IsPhasedSituationActive() && TryGetCurrentPhase(out var phase))
            {
                var status = string.IsNullOrWhiteSpace(phase.statusText)
                    ? (useChinese ? "（无状态）" : "(no status)")
                    : phase.statusText;
                var progress = BuildPhaseProgressText(phase.totalTicks, _runningSituation.phaseTicksDone);
                var countersInfo = BuildCounterSummary(_runningSituation.counters);
                return useChinese
                    ? $"阶段：{phase.id} | {status}\n阶段进度：{progress} | 下次Tick：{Mathf.Max(0f, _runningSituation.nextTickTime):0.0}秒\n{countersInfo}"
                    : $"Phase: {phase.id} | {status}\nPhase progress: {progress} | Next tick: {Mathf.Max(0f, _runningSituation.nextTickTime):0.0}s\n{countersInfo}";
            }

            var tickInfo = useChinese
                ? $"进度 {_runningSituation.ticksDone}/{Mathf.Max(1, _runningSituation.totalTicks)}"
                : $"Progress {_runningSituation.ticksDone}/{Mathf.Max(1, _runningSituation.totalTicks)}";
            var nextInfo = useChinese
                ? $"下次Tick：{Mathf.Max(0f, _runningSituation.nextTickTime):0.0}秒"
                : $"Next tick: {Mathf.Max(0f, _runningSituation.nextTickTime):0.0}s";
            var counters = BuildCounterSummary(_runningSituation.counters);
            return useChinese
                ? $"运行中：{tickInfo} | {nextInfo}\n{counters}"
                : $"Running: {tickInfo} | {nextInfo}\n{counters}";
        }

        public string BuildDebugSummary()
        {
            if (_isRunning && _runningSituation != null)
            {
                var phaseId = string.IsNullOrWhiteSpace(_runningSituation.currentPhaseId)
                    ? "legacy"
                    : _runningSituation.currentPhaseId;
                var stage = string.IsNullOrWhiteSpace(_runningSituation.runningPhase)
                    ? "(none)"
                    : _runningSituation.runningPhase;
                var progress = IsPhasedSituationActive() && TryGetCurrentPhase(out var phase)
                    ? BuildPhaseProgressText(phase.totalTicks, _runningSituation.phaseTicksDone)
                    : $"{_runningSituation.ticksDone}/{Mathf.Max(1, _runningSituation.totalTicks)}";
                return $"{verbId} running phase={phaseId} stage={stage} progress={progress}";
            }

            return $"{verbId} idle";
        }

        public string BuildPreviewDebugLine()
        {
            if (_tableRoot != null && _tableRoot.Content.TryGetSituationForVerb(verbId, out var definition))
            {
                return $"{verbId} situation={definition.id} start={ResolveStartPhaseId(definition)}";
            }

            if (_latestPreview == null)
            {
                return $"{verbId} preview unavailable";
            }

            if (!_latestPreview.hasMatch)
            {
                return $"{verbId} recipe=no_match";
            }

            return $"{verbId} recipe={_latestPreview.bestMatchRecipeId} msg={_latestPreview.message}";
        }

        private string BuildCounterSummary(IReadOnlyDictionary<string, int> counters)
        {
            var useChinese = UseChinese;
            if (counters == null || counters.Count == 0)
            {
                return useChinese ? "计数器：无" : "Counters: none";
            }

            var parts = counters
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}:{pair.Value}")
                .ToList();
            return useChinese
                ? $"计数器：{string.Join(" | ", parts)}"
                : $"Counters: {string.Join(" | ", parts)}";
        }

        private static string BuildPhaseProgressText(int totalTicks, int ticksDone)
        {
            return totalTicks > 0
                ? $"{Mathf.Clamp(ticksDone, 0, totalTicks)}/{totalTicks}"
                : $"{ticksDone}/∞";
        }

        private static string FormatCondition(SituationCondition condition, bool useChinese)
        {
            if (condition == null)
            {
                return useChinese ? "未知条件" : "unknown condition";
            }

            return condition.type switch
            {
                "counterAtLeast" => $"{condition.counter} >= {condition.value}",
                "hasGlobalAspectAtLeast" => $"{condition.aspect} >= {condition.value}",
                "tableHasAnyTag" => useChinese
                    ? $"桌面存在标签 {condition.tag}"
                    : $"table has tag {condition.tag}",
                "ticksDoneAtLeast" => $"ticks >= {condition.value}",
                _ => condition.type
            };
        }

        private string BuildOutputSummary(RecipePreviewResult preview)
        {
            if (preview == null || preview.predictedOutputs == null || preview.predictedOutputs.Count == 0)
            {
                return UseChinese ? "无" : "None";
            }

            var candidates = preview.predictedOutputs.Where(item => item != null).ToList();
            var positiveWeights = candidates.Where(item => item.weight > 0).ToList();
            var totalWeight = positiveWeights.Sum(item => item.weight);
            var showProbability = candidates.Count > 1 && totalWeight > 0;

            var parts = new List<string>(preview.predictedOutputs.Count);
            foreach (var output in candidates)
            {
                var label = output.defId;
                if (_tableRoot.Content.TryGetCard(output.defId, out var definition))
                {
                    label = _tableRoot.LocalizeCardLabel(definition.id, string.IsNullOrWhiteSpace(definition.label) ? definition.id : definition.label);
                }

                var range = output.minCount == output.maxCount
                    ? $"x{output.minCount}"
                    : $"x{output.minCount}-{output.maxCount}";
                var destination = string.IsNullOrWhiteSpace(output.spawnAt) ? "stationOutput" : output.spawnAt;
                var probability = string.Empty;
                if (showProbability && output.weight > 0)
                {
                    var ratio = output.weight * 100f / totalWeight;
                    probability = $" ~{ratio:0.#}%";
                }

                parts.Add($"{label} {range}{probability} @{destination}");
            }

            return string.Join(" | ", parts);
        }

        private string BuildOutputSummary(IReadOnlyList<OutputEntry> outputs)
        {
            if (outputs == null || outputs.Count == 0)
            {
                return UseChinese ? "无" : "None";
            }

            var candidates = outputs.Where(item => item != null).ToList();
            if (candidates.Count == 0)
            {
                return UseChinese ? "无" : "None";
            }

            var positiveWeights = candidates.Where(item => item.weight > 0).ToList();
            var totalWeight = positiveWeights.Sum(item => item.weight);
            var showProbability = candidates.Count > 1 && totalWeight > 0;

            var parts = new List<string>(candidates.Count);
            foreach (var output in candidates)
            {
                var label = output.id;
                if (_tableRoot.Content.TryGetCard(output.id, out var definition))
                {
                    label = _tableRoot.LocalizeCardLabel(definition.id, string.IsNullOrWhiteSpace(definition.label) ? definition.id : definition.label);
                }

                var minCount = Mathf.Max(1, output.min);
                var maxCount = Mathf.Max(minCount, output.max);
                var range = minCount == maxCount
                    ? $"x{minCount}"
                    : $"x{minCount}-{maxCount}";
                var destination = string.IsNullOrWhiteSpace(output.spawnAt) ? "stationOutput" : output.spawnAt;
                var probability = string.Empty;
                if (showProbability && output.weight > 0)
                {
                    var ratio = output.weight * 100f / totalWeight;
                    probability = $" ~{ratio:0.#}%";
                }

                parts.Add($"- {label} {range}{probability} @{destination}");
            }

            return string.Join("\n", parts);
        }

        private List<RecipeInputSlot> GatherSlotInputs()
        {
            var slotInputs = new List<RecipeInputSlot>(_slotViews.Count);
            foreach (var slot in _slotViews)
            {
                var slotId = slot.Definition != null ? slot.Definition.id : slot.name;
                slotInputs.Add(new RecipeInputSlot
                {
                    slotId = slotId ?? string.Empty,
                    card = slot.CurrentCard != null ? slot.CurrentCard.Instance : null
                });
            }

            return slotInputs;
        }

        private CardInstance SpawnWithPlacement(
            string defId,
            string spawnAt,
            int index,
            string sourceId,
            string sourceType)
        {
            var stationRect = transform as RectTransform;
            var target = string.IsNullOrWhiteSpace(spawnAt) ? "stationOutput" : spawnAt;
            return _tableRoot.SpawnCardViaMagnet(
                defId,
                target,
                stationRect,
                index,
                sourceType: sourceType,
                sourceId: sourceId);
        }

        private void EnsureRuntimeTextWidgets()
        {
            EnsurePreviewText();
            EnsurePhaseStatusText();
            EnsureCountersText();
            EnsureAbortText();
            EnsureCountdownText();
            RefreshOverlayTextSafetyLayout();
        }

        private void ConfigureStartButtonPresentation()
        {
            if (startButton == null)
            {
                return;
            }

            var isWorkStation = string.Equals(verbId, "work", StringComparison.OrdinalIgnoreCase);
            var buttonRect = startButton.transform as RectTransform;
            if (buttonRect != null)
            {
                var targetWidth = isWorkStation ? 168f : 136f;
                var targetHeight = isWorkStation ? 44f : 42f;
                buttonRect.sizeDelta = new Vector2(
                    Mathf.Max(targetWidth, buttonRect.sizeDelta.x),
                    Mathf.Max(targetHeight, buttonRect.sizeDelta.y));
            }

            var buttonImage = startButton.targetGraphic as Image;
            if (buttonImage != null)
            {
                buttonImage.color = isWorkStation
                    ? new Color(0.34f, 0.45f, 0.64f, 0.96f)
                    : new Color(0.3f, 0.4f, 0.56f, 0.95f);
            }

            var buttonText = startButton.GetComponentInChildren<TextMeshProUGUI>(true);
            var buttonLabel = isWorkStation
                ? (UseChinese ? "开始工作" : "Start Work")
                : (UseChinese ? "开始" : "Start");

            if (buttonText != null)
            {
                buttonText.text = buttonLabel;
                buttonText.alignment = TextAlignmentOptions.Center;
                buttonText.textWrappingMode = TextWrappingModes.NoWrap;
                buttonText.enableAutoSizing = true;
                buttonText.fontSizeMin = 11;
                buttonText.fontSizeMax = 24;
                buttonText.overflowMode = TextOverflowModes.Overflow;
                buttonText.margin = new Vector4(8f, 6f, 8f, 6f);
                buttonText.extraPadding = true;
            }

            var legacyText = startButton.GetComponentInChildren<Text>(true);
            if (legacyText != null)
            {
                legacyText.text = buttonLabel;
                legacyText.alignment = TextAnchor.MiddleCenter;
                legacyText.resizeTextForBestFit = true;
                legacyText.resizeTextMinSize = 11;
                legacyText.resizeTextMaxSize = 24;
            }

            RefreshOverlayTextSafetyLayout();
        }

        private void UpdateCountdownText()
        {
            if (countdownText == null)
            {
                return;
            }

            if (!_isRunning)
            {
                countdownText.text = UseChinese ? "就绪" : "Ready";
                countdownText.color = new Color(0.82f, 0.86f, 0.92f, 0.96f);
                return;
            }

            if (!IsSituationModeActive() || _runningSituation == null)
            {
                var remaining = Mathf.Max(0f, _legacyDuration - _legacyProgress);
                countdownText.text = UseChinese
                    ? $"倒计时 {remaining:0.0}秒"
                    : $"Countdown {remaining:0.0}s";
                countdownText.color = new Color(0.96f, 0.92f, 0.77f, 1f);
                return;
            }

            var nextTickSec = Mathf.Max(0f, _runningSituation.nextTickTime);
            if (IsPhasedSituationActive() && TryGetCurrentPhase(out var phase))
            {
                var remainingTicksText = phase.totalTicks > 0
                    ? Mathf.Max(0, phase.totalTicks - _runningSituation.phaseTicksDone).ToString()
                    : "∞";
                countdownText.text = UseChinese
                    ? $"下次Tick {nextTickSec:0.0}秒 | 剩余 {remainingTicksText}"
                    : $"Next tick {nextTickSec:0.0}s | Remaining {remainingTicksText}";
            }
            else
            {
                var remainingTicks = Mathf.Max(0, _runningSituation.totalTicks - _runningSituation.ticksDone);
                countdownText.text = UseChinese
                    ? $"下次Tick {nextTickSec:0.0}秒 | 剩余 {remainingTicks}"
                    : $"Next tick {nextTickSec:0.0}s | Remaining {remainingTicks}";
            }

            countdownText.color = new Color(0.98f, 0.88f, 0.66f, 1f);
        }

        private void EnsureCountdownText()
        {
            if (countdownText != null)
            {
                return;
            }

            var rootRect = transform as RectTransform;
            if (rootRect == null)
            {
                return;
            }

            var countdownObject = new GameObject("CountdownText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var countdownRect = countdownObject.GetComponent<RectTransform>();
            countdownRect.SetParent(rootRect, false);
            countdownRect.anchorMin = new Vector2(0f, 0f);
            countdownRect.anchorMax = new Vector2(1f, 0f);
            countdownRect.pivot = new Vector2(0.5f, 0f);
            countdownRect.anchoredPosition = new Vector2(0f, 74f);
            countdownRect.sizeDelta = new Vector2(-198f, 24f);

            var text = countdownObject.GetComponent<TextMeshProUGUI>();
            text.fontSize = 12f;
            text.alignment = TextAlignmentOptions.MidlineRight;
            text.color = new Color(0.82f, 0.86f, 0.92f, 0.96f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 15;
            text.overflowMode = TextOverflowModes.Overflow;
            text.margin = new Vector4(8f, 4f, 8f, 4f);
            text.raycastTarget = false;
            text.extraPadding = true;
            text.text = UseChinese ? "就绪" : "Ready";

            countdownText = text;
        }

        private void EnsurePreviewText()
        {
            if (previewText != null)
            {
                return;
            }

            var rootRect = transform as RectTransform;
            if (rootRect == null)
            {
                return;
            }

            var previewObject = new GameObject("PreviewText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var previewRect = previewObject.GetComponent<RectTransform>();
            previewRect.SetParent(rootRect, false);
            previewRect.anchorMin = new Vector2(0f, 0f);
            previewRect.anchorMax = new Vector2(1f, 0f);
            previewRect.pivot = new Vector2(0.5f, 0f);
            previewRect.anchoredPosition = new Vector2(0f, 104f);
            previewRect.sizeDelta = new Vector2(-20f, 56f);

            var text = previewObject.GetComponent<TextMeshProUGUI>();
            text.fontSize = 14f;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = new Color(0.92f, 0.92f, 0.92f, 1f);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 18;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.margin = new Vector4(8f, 6f, 8f, 6f);
            text.raycastTarget = false;
            text.extraPadding = true;

            previewText = text;
        }

        private void EnsurePhaseStatusText()
        {
            if (phaseStatusText != null)
            {
                return;
            }

            var rootRect = transform as RectTransform;
            if (rootRect == null)
            {
                return;
            }

            var statusObject = new GameObject("PhaseStatusText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var statusRect = statusObject.GetComponent<RectTransform>();
            statusRect.SetParent(rootRect, false);
            statusRect.anchorMin = new Vector2(0f, 0f);
            statusRect.anchorMax = new Vector2(1f, 0f);
            statusRect.pivot = new Vector2(0.5f, 0f);
            statusRect.anchoredPosition = new Vector2(0f, 82f);
            statusRect.sizeDelta = new Vector2(-20f, 24f);

            var text = statusObject.GetComponent<TextMeshProUGUI>();
            text.fontSize = 12f;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = new Color(0.94f, 0.9f, 0.78f, 1f);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 14;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.margin = new Vector4(8f, 4f, 8f, 4f);
            text.raycastTarget = false;
            text.extraPadding = true;
            text.text = string.Empty;
            text.gameObject.SetActive(false);

            phaseStatusText = text;
        }

        private void EnsureCountersText()
        {
            if (countersText != null)
            {
                return;
            }

            var rootRect = transform as RectTransform;
            if (rootRect == null)
            {
                return;
            }

            var countersObject = new GameObject("CountersText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var countersRect = countersObject.GetComponent<RectTransform>();
            countersRect.SetParent(rootRect, false);
            countersRect.anchorMin = new Vector2(0f, 0f);
            countersRect.anchorMax = new Vector2(1f, 0f);
            countersRect.pivot = new Vector2(0.5f, 0f);
            countersRect.anchoredPosition = new Vector2(0f, 54f);
            countersRect.sizeDelta = new Vector2(-20f, 30f);

            var text = countersObject.GetComponent<TextMeshProUGUI>();
            text.fontSize = 12f;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = new Color(0.84f, 0.9f, 0.96f, 1f);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 14;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.margin = new Vector4(8f, 4f, 8f, 4f);
            text.raycastTarget = false;
            text.extraPadding = true;
            text.text = string.Empty;

            countersText = text;
        }

        private void EnsureAbortText()
        {
            if (abortText != null)
            {
                return;
            }

            var rootRect = transform as RectTransform;
            if (rootRect == null)
            {
                return;
            }

            var abortObject = new GameObject("AbortText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var abortRect = abortObject.GetComponent<RectTransform>();
            abortRect.SetParent(rootRect, false);
            abortRect.anchorMin = new Vector2(0f, 0f);
            abortRect.anchorMax = new Vector2(1f, 0f);
            abortRect.pivot = new Vector2(0.5f, 0f);
            abortRect.anchoredPosition = new Vector2(0f, 30f);
            abortRect.sizeDelta = new Vector2(-20f, 22f);

            var text = abortObject.GetComponent<TextMeshProUGUI>();
            text.fontSize = 12f;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = new Color(0.94f, 0.32f, 0.32f, 1f);
            text.textWrappingMode = TextWrappingModes.Normal;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 14;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.margin = new Vector4(8f, 4f, 8f, 4f);
            text.raycastTarget = false;
            text.extraPadding = true;
            text.text = string.Empty;
            text.gameObject.SetActive(false);

            abortText = text;
        }

        private bool IsSituationModeActive()
        {
            return _activeSituationDefinition != null
                   && _runningSituation != null
                   && !string.IsNullOrWhiteSpace(_runningSituation.situationId);
        }

        private void RefreshOverlayTextSafetyLayout()
        {
            var leftSafeMargin = CalculateLeftSafeMargin();
            ApplyOverlayTextLayout(messageText, leftSafeMargin, allowMultiLine: false);
            ApplyOverlayTextLayout(previewText, leftSafeMargin, allowMultiLine: true);
            ApplyOverlayTextLayout(phaseStatusText, leftSafeMargin, allowMultiLine: true);
            ApplyOverlayTextLayout(countersText, leftSafeMargin, allowMultiLine: true);
            ApplyOverlayTextLayout(abortText, leftSafeMargin, allowMultiLine: true);
        }

        private float CalculateLeftSafeMargin()
        {
            const float defaultLeftSafeMargin = 204f;
            if (startButton == null)
            {
                return defaultLeftSafeMargin;
            }

            var buttonRect = startButton.transform as RectTransform;
            if (buttonRect == null)
            {
                return defaultLeftSafeMargin;
            }

            return Mathf.Max(defaultLeftSafeMargin, buttonRect.rect.width + 38f);
        }

        private static void ApplyOverlayTextLayout(TMP_Text text, float leftSafeMargin, bool allowMultiLine)
        {
            if (text == null)
            {
                return;
            }

            text.raycastTarget = false;
            text.textWrappingMode = allowMultiLine ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            var margin = text.margin;
            margin.x = Mathf.Max(leftSafeMargin, 8f);
            margin.z = Mathf.Max(8f, margin.z);
            text.margin = margin;
        }

        private bool IsPhasedSituationActive()
        {
            return IsSituationModeActive() && IsPhasedDefinition(_activeSituationDefinition);
        }

        private static bool IsPhasedDefinition(SituationDefinition definition)
        {
            return definition != null && definition.phases != null && definition.phases.Count > 0;
        }

        private bool TryGetCurrentPhase(out SituationPhaseDefinition phase)
        {
            phase = null;
            if (!IsPhasedSituationActive())
            {
                return false;
            }

            return TryGetPhaseById(_activeSituationDefinition, _runningSituation.currentPhaseId, out phase);
        }

        private static bool TryGetPhaseById(
            SituationDefinition definition,
            string phaseId,
            out SituationPhaseDefinition phase)
        {
            phase = null;
            if (definition?.phases == null || string.IsNullOrWhiteSpace(phaseId))
            {
                return false;
            }

            phase = definition.phases.FirstOrDefault(item =>
                item != null && string.Equals(item.id, phaseId, StringComparison.Ordinal));
            return phase != null;
        }

        private static string ResolveStartPhaseId(SituationDefinition definition)
        {
            if (definition == null)
            {
                return string.Empty;
            }

            if (!string.IsNullOrWhiteSpace(definition.startPhase))
            {
                return definition.startPhase;
            }

            var first = definition.phases != null && definition.phases.Count > 0
                ? definition.phases.FirstOrDefault(item => item != null)
                : null;
            return first != null ? first.id : string.Empty;
        }

        private static Dictionary<string, int> CloneCounterMap(IReadOnlyDictionary<string, int> source)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (source == null)
            {
                return result;
            }

            foreach (var pair in source)
            {
                result[pair.Key] = pair.Value;
            }

            return result;
        }

        private void AppendConditionTrace(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            _lastConditionTrace.Add(line);
            if (_lastConditionTrace.Count > 16)
            {
                _lastConditionTrace.RemoveAt(0);
            }
        }
    }
}
