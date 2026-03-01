using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class RunLoopSystem
    {
        private const string LossTag = "loss";
        private const string DreadCounterKey = "dreadCount";
        private const string FascinationCounterKey = "fascinationCount";
        private const int MaxCyclesProcessedPerTick = 512;

        private readonly ContentDatabase _content;
        private readonly TableSystem _tableSystem;
        private readonly List<LegacyDefinition> _orderedLegacies;
        private readonly List<EndingDefinition> _orderedEndings;

        private RunState _runState = RunState.SelectingLegacy;
        private string _currentLegacyId = string.Empty;
        private string _currentEndingId = string.Empty;
        private float _lossGraceElapsedSec;
        private int _dreadCount;
        private int _fascinationCount;
        private bool _legacyStartApplied;
        private int _lastProcessedCycleCount;
        private bool _didLogCycleCatchUpBudgetWarning;

        public event Action<EndingDefinition> EndingTriggered;

        public RunLoopSystem(ContentDatabase content, TableSystem tableSystem)
        {
            _content = content;
            _tableSystem = tableSystem;
            _orderedLegacies = (_content?.GetLegacies() ?? Array.Empty<LegacyDefinition>())
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.id))
                .OrderBy(item => item.id, StringComparer.Ordinal)
                .ToList();
            _orderedEndings = (_content?.GetEndings() ?? Array.Empty<EndingDefinition>())
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.id))
                .OrderBy(item => item.id, StringComparer.Ordinal)
                .ToList();

            EnsureDefaultLegacySelected();
        }

        public RunState State => _runState;
        public string CurrentLegacyId => _currentLegacyId;
        public string CurrentEndingId => _currentEndingId;
        public float LossGraceElapsedSec => _lossGraceElapsedSec;
        public int DreadCount => _dreadCount;
        public int FascinationCount => _fascinationCount;
        public bool LegacyStartApplied => _legacyStartApplied;
        public int LastProcessedCycleCount => _lastProcessedCycleCount;
        public bool IsEndingActive => _runState == RunState.Ending && !string.IsNullOrWhiteSpace(_currentEndingId);

        public void ApplySaveData(SaveData saveData, int currentCycleCount)
        {
            var normalizedCycleCount = Mathf.Max(0, currentCycleCount);
            if (saveData == null)
            {
                ResetToSelectingLegacy(normalizedCycleCount, _currentLegacyId);
                return;
            }

            _runState = ParseRunState(saveData.runState);
            _currentLegacyId = NormalizeLegacyId(saveData.currentLegacyId);
            _currentEndingId = saveData.currentEndingId != null ? saveData.currentEndingId.Trim() : string.Empty;
            _lossGraceElapsedSec = Mathf.Max(0f, saveData.lossGraceElapsedSec);
            _dreadCount = Mathf.Max(0, saveData.dreadCount);
            _fascinationCount = Mathf.Max(0, saveData.fascinationCount);
            _legacyStartApplied = saveData.legacyStartApplied;
            _lastProcessedCycleCount = Mathf.Clamp(saveData.runLoopLastProcessedCycleCount, 0, normalizedCycleCount);

            EnsureDefaultLegacySelected();

            if (_runState == RunState.Ending && string.IsNullOrWhiteSpace(_currentEndingId))
            {
                _runState = RunState.Playing;
            }

            if (_runState == RunState.Playing && !_legacyStartApplied)
            {
                _runState = RunState.SelectingLegacy;
            }

            if (_runState == RunState.SelectingLegacy)
            {
                _currentEndingId = string.Empty;
            }
        }

        public RunLoopSave CreateSaveState()
        {
            return new RunLoopSave
            {
                runState = _runState.ToString(),
                currentLegacyId = _currentLegacyId ?? string.Empty,
                currentEndingId = _currentEndingId ?? string.Empty,
                lossGraceElapsedSec = Mathf.Max(0f, _lossGraceElapsedSec),
                dreadCount = Mathf.Max(0, _dreadCount),
                fascinationCount = Mathf.Max(0, _fascinationCount),
                legacyStartApplied = _legacyStartApplied,
                lastProcessedCycleCount = Mathf.Max(0, _lastProcessedCycleCount)
            };
        }

        public bool StartRun(string legacyId, int currentCycleCount, Action<string, int> spawnStarterCard)
        {
            var normalizedLegacyId = NormalizeLegacyId(legacyId);
            if (string.IsNullOrWhiteSpace(normalizedLegacyId))
            {
                EnsureDefaultLegacySelected();
                normalizedLegacyId = _currentLegacyId;
            }

            if (!_content.TryGetLegacy(normalizedLegacyId, out var legacyDefinition))
            {
                return false;
            }

            if (_runState == RunState.Playing
                && _legacyStartApplied
                && string.Equals(_currentLegacyId, normalizedLegacyId, StringComparison.Ordinal))
            {
                return false;
            }

            _currentLegacyId = normalizedLegacyId;
            _currentEndingId = string.Empty;
            _runState = RunState.Playing;
            _lossGraceElapsedSec = 0f;
            _dreadCount = 0;
            _fascinationCount = 0;
            _lastProcessedCycleCount = Mathf.Max(0, currentCycleCount);

            if (!_legacyStartApplied)
            {
                foreach (var entry in legacyDefinition.startingElements ?? new List<LegacyStartEntry>())
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.id))
                    {
                        continue;
                    }

                    spawnStarterCard?.Invoke(entry.id, Mathf.Max(1, entry.count));
                }

                _legacyStartApplied = true;
            }

            return true;
        }

        public void ResetToSelectingLegacy(int currentCycleCount, string preferredLegacyId = null)
        {
            _runState = RunState.SelectingLegacy;
            _currentEndingId = string.Empty;
            _lossGraceElapsedSec = 0f;
            _dreadCount = 0;
            _fascinationCount = 0;
            _legacyStartApplied = false;
            _lastProcessedCycleCount = Mathf.Max(0, currentCycleCount);

            if (!string.IsNullOrWhiteSpace(preferredLegacyId)
                && _content.TryGetLegacy(preferredLegacyId, out _))
            {
                _currentLegacyId = preferredLegacyId.Trim();
            }
            else
            {
                EnsureDefaultLegacySelected();
            }
        }

        public EndingDefinition GetCurrentEnding()
        {
            if (!IsEndingActive)
            {
                return null;
            }

            return _content.TryGetEnding(_currentEndingId, out var definition) ? definition : null;
        }

        public void Tick(float simDt, int currentCycleCount)
        {
            if (_runState != RunState.Playing)
            {
                return;
            }

            ProcessWorldCycles(currentCycleCount);
            if (_runState != RunState.Playing)
            {
                return;
            }

            UpdateLossGraceTimer(simDt);
            TryTriggerEnding();
        }

        private void EnsureDefaultLegacySelected()
        {
            if (!string.IsNullOrWhiteSpace(_currentLegacyId))
            {
                return;
            }

            _currentLegacyId = _orderedLegacies.FirstOrDefault()?.id ?? string.Empty;
        }

        private static RunState ParseRunState(string raw)
        {
            if (Enum.TryParse(raw, true, out RunState parsed))
            {
                return parsed;
            }

            return RunState.SelectingLegacy;
        }

        private string NormalizeLegacyId(string legacyId)
        {
            var normalized = legacyId != null ? legacyId.Trim() : string.Empty;
            if (normalized.Length == 0)
            {
                return string.Empty;
            }

            return _content.TryGetLegacy(normalized, out _) ? normalized : string.Empty;
        }

        private void ProcessWorldCycles(int currentCycleCount)
        {
            var normalizedCycleCount = Mathf.Max(0, currentCycleCount);
            var processedCycles = 0;
            while (_lastProcessedCycleCount < normalizedCycleCount
                   && _runState == RunState.Playing
                   && processedCycles < MaxCyclesProcessedPerTick)
            {
                _lastProcessedCycleCount += 1;
                processedCycles += 1;
                if (TryConsumeOneCardByTag("dread"))
                {
                    _dreadCount += 1;
                }

                if (TryConsumeOneCardByTag("fascination"))
                {
                    _fascinationCount += 1;
                }

                TryTriggerCounterThresholdEndingsOnly();
            }

            if (_lastProcessedCycleCount < normalizedCycleCount && _runState == RunState.Playing)
            {
                if (!_didLogCycleCatchUpBudgetWarning)
                {
                    var remainingCycles = normalizedCycleCount - _lastProcessedCycleCount;
                    Debug.LogWarning(
                        $"RunLoop cycle catch-up budget hit ({MaxCyclesProcessedPerTick}); {remainingCycles} cycles deferred to later ticks.");
                    _didLogCycleCatchUpBudgetWarning = true;
                }
            }
            else
            {
                _didLogCycleCatchUpBudgetWarning = false;
            }
        }

        private void UpdateLossGraceTimer(float simDt)
        {
            if (HasAnyCardWithTag(LossTag))
            {
                _lossGraceElapsedSec += Mathf.Max(0f, simDt);
                return;
            }

            _lossGraceElapsedSec = 0f;
        }

        private void TryTriggerCounterThresholdEndingsOnly()
        {
            if (_runState != RunState.Playing)
            {
                return;
            }

            foreach (var ending in _orderedEndings)
            {
                if (ending == null || !string.Equals(ending.triggerType, "counter_threshold", StringComparison.Ordinal))
                {
                    continue;
                }

                if (IsCounterEndingTriggered(ending))
                {
                    EnterEnding(ending);
                    return;
                }
            }
        }

        private void TryTriggerEnding()
        {
            if (_runState != RunState.Playing)
            {
                return;
            }

            foreach (var ending in _orderedEndings)
            {
                if (ending == null || !IsEndingTriggered(ending))
                {
                    continue;
                }

                EnterEnding(ending);
                return;
            }
        }

        private bool IsEndingTriggered(EndingDefinition ending)
        {
            if (ending == null || string.IsNullOrWhiteSpace(ending.triggerType))
            {
                return false;
            }

            if (string.Equals(ending.triggerType, "tag_grace", StringComparison.Ordinal))
            {
                if (!string.Equals(ending.triggerTag, LossTag, StringComparison.Ordinal))
                {
                    return false;
                }

                return _lossGraceElapsedSec >= Mathf.Max(0.01f, ending.graceSec);
            }

            if (string.Equals(ending.triggerType, "counter_threshold", StringComparison.Ordinal))
            {
                return IsCounterEndingTriggered(ending);
            }

            if (string.Equals(ending.triggerType, "tag_present", StringComparison.Ordinal))
            {
                return HasAnyCardWithTag(ending.triggerTag);
            }

            return false;
        }

        private bool IsCounterEndingTriggered(EndingDefinition ending)
        {
            var threshold = Mathf.Max(1, ending != null ? ending.threshold : 1);
            var value = GetCounterValue(ending != null ? ending.triggerCounter : string.Empty);
            return value >= threshold;
        }

        private int GetCounterValue(string counterKey)
        {
            if (string.Equals(counterKey, DreadCounterKey, StringComparison.Ordinal))
            {
                return _dreadCount;
            }

            if (string.Equals(counterKey, FascinationCounterKey, StringComparison.Ordinal))
            {
                return _fascinationCount;
            }

            return 0;
        }

        private void EnterEnding(EndingDefinition ending)
        {
            if (_runState != RunState.Playing || ending == null)
            {
                return;
            }

            _runState = RunState.Ending;
            _currentEndingId = ending.id ?? string.Empty;
            EndingTriggered?.Invoke(ending);
        }

        private bool HasAnyCardWithTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                return false;
            }

            return EnumerateCardsDeterministically().Any(card => CardHasTag(card, tag));
        }

        private bool TryConsumeOneCardByTag(string tag)
        {
            if (_tableSystem == null || string.IsNullOrWhiteSpace(tag))
            {
                return false;
            }

            // Deterministic selection: first matching card ordered by stable instance id.
            var candidate = EnumerateCardsDeterministically().FirstOrDefault(card => CardHasTag(card, tag));
            return candidate != null && _tableSystem.ConsumeOne(candidate);
        }

        private IEnumerable<CardInstance> EnumerateCardsDeterministically()
        {
            if (_tableSystem == null)
            {
                return Enumerable.Empty<CardInstance>();
            }

            return _tableSystem.AllCards
                .Where(card => card != null && !string.IsNullOrWhiteSpace(card.instanceId))
                .OrderBy(card => card.instanceId, StringComparer.Ordinal);
        }

        private bool CardHasTag(CardInstance card, string tag)
        {
            if (card == null || !_content.ResolveCardLike(card.defId, out var definition))
            {
                return false;
            }

            return (definition.tags ?? new List<string>()).Contains(tag);
        }
    }
}
