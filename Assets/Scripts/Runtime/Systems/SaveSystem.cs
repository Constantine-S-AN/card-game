using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Model;
using Newtonsoft.Json;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class SaveSystem
    {
        private const string SaveFileName = "cultist_save.json";
        private const string SaveTempExtension = ".tmp";
        private const string SaveBackupExtension = ".bak";

        private static readonly JsonSerializerSettings SaveJsonSettings = new()
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = Formatting.Indented
        };

        private readonly Func<IEnumerable<CardInstance>> _cardsProvider;
        private readonly Func<IEnumerable<RunningSituation>> _situationsProvider;
        private readonly Func<float> _worldElapsedSecProvider;
        private readonly Func<ProgressionSave> _progressionProvider;
        private readonly Action<SaveData> _loadApplier;
        private readonly Func<WorldState> _worldStateProvider;
        private readonly Func<RngState> _rngStateProvider;
        private readonly Func<List<DeckSave>> _deckStateProvider;
        private readonly Func<CardInstance, int?> _cardZOrderProvider;
        private readonly Func<TimeControlSave> _timeControlProvider;
        private readonly Func<int> _eventQueueTickProvider;
        private readonly Func<List<PendingEvent>> _pendingEventsProvider;
        private readonly Func<List<string>> _executedEventKeysProvider;
        private readonly Func<Dictionary<string, int>> _induceGlobalCountsProvider;
        private readonly Func<Dictionary<string, float>> _induceCooldownUntilProvider;
        private readonly Func<RunLoopSave> _runLoopStateProvider;
        private readonly Func<float> _influenceMergeScanCountdownProvider;
        private readonly EventBus _eventBus;

        public SaveSystem(
            Func<IEnumerable<CardInstance>> cardsProvider,
            Func<IEnumerable<RunningSituation>> situationsProvider,
            Func<float> worldElapsedSecProvider,
            Func<ProgressionSave> progressionProvider,
            EventBus eventBus,
            Action<SaveData> loadApplier,
            Func<WorldState> worldStateProvider = null,
            Func<RngState> rngStateProvider = null,
            Func<List<DeckSave>> deckStateProvider = null,
            Func<CardInstance, int?> cardZOrderProvider = null,
            Func<TimeControlSave> timeControlProvider = null,
            Func<int> eventQueueTickProvider = null,
            Func<List<PendingEvent>> pendingEventsProvider = null,
            Func<List<string>> executedEventKeysProvider = null,
            Func<Dictionary<string, int>> induceGlobalCountsProvider = null,
            Func<Dictionary<string, float>> induceCooldownUntilProvider = null,
            Func<RunLoopSave> runLoopStateProvider = null,
            Func<float> influenceMergeScanCountdownProvider = null)
        {
            _cardsProvider = cardsProvider;
            _situationsProvider = situationsProvider;
            _worldElapsedSecProvider = worldElapsedSecProvider;
            _progressionProvider = progressionProvider;
            _loadApplier = loadApplier;
            _worldStateProvider = worldStateProvider;
            _rngStateProvider = rngStateProvider;
            _deckStateProvider = deckStateProvider;
            _cardZOrderProvider = cardZOrderProvider;
            _timeControlProvider = timeControlProvider;
            _eventQueueTickProvider = eventQueueTickProvider;
            _pendingEventsProvider = pendingEventsProvider;
            _executedEventKeysProvider = executedEventKeysProvider;
            _induceGlobalCountsProvider = induceGlobalCountsProvider;
            _induceCooldownUntilProvider = induceCooldownUntilProvider;
            _runLoopStateProvider = runLoopStateProvider;
            _influenceMergeScanCountdownProvider = influenceMergeScanCountdownProvider;
            _eventBus = eventBus;
        }

        public string SavePath => Path.Combine(Application.persistentDataPath, SaveFileName);

        public void Save()
        {
            var cards = (_cardsProvider?.Invoke() ?? Array.Empty<CardInstance>())
                .Where(card => card != null)
                .OrderBy(card => card.instanceId, StringComparer.Ordinal)
                .ToList();
            var cardSaves = cards
                .Select((card, index) => ToCardSave(card, ResolveCardZOrder(card, index)))
                .OrderBy(item => item.zOrder ?? 0)
                .ThenBy(item => item.instanceId, StringComparer.Ordinal)
                .ToList();
            var runLoopState = CloneRunLoopSave(_runLoopStateProvider?.Invoke());

            var saveData = new SaveData
            {
                worldElapsedSec = Mathf.Max(0f, _worldElapsedSecProvider?.Invoke() ?? 0f),
                cards = cardSaves,
                situations = _situationsProvider()?.Select(ToSituationSave).ToList() ?? new List<SituationSave>(),
                progression = _progressionProvider?.Invoke() ?? new ProgressionSave(),
                worldState = CloneWorldState(_worldStateProvider?.Invoke()),
                rngState = CloneRngState(_rngStateProvider?.Invoke()),
                decks = CloneDeckSaves(_deckStateProvider?.Invoke()),
                timeControl = CloneTimeControlState(_timeControlProvider?.Invoke()),
                eventQueueTick = Mathf.Max(0, _eventQueueTickProvider?.Invoke() ?? 0),
                pendingEvents = ClonePendingEvents(_pendingEventsProvider?.Invoke()),
                executedEventKeys = CloneEventKeys(_executedEventKeysProvider?.Invoke()),
                induceGlobalCountsByKey = CloneInduceGlobalCounts(_induceGlobalCountsProvider?.Invoke()),
                induceCooldownUntilByKey = CloneInduceCooldowns(_induceCooldownUntilProvider?.Invoke()),
                influenceMergeScanCountdownSec = NormalizeInfluenceMergeScanCountdown(_influenceMergeScanCountdownProvider?.Invoke() ?? -1f),
                runState = runLoopState.runState,
                currentLegacyId = runLoopState.currentLegacyId,
                currentEndingId = runLoopState.currentEndingId,
                lossGraceElapsedSec = runLoopState.lossGraceElapsedSec,
                dreadCount = runLoopState.dreadCount,
                fascinationCount = runLoopState.fascinationCount,
                legacyStartApplied = runLoopState.legacyStartApplied,
                runLoopLastProcessedCycleCount = runLoopState.lastProcessedCycleCount
            };

            var plainModel = CreatePlainJsonModel(saveData);
            var json = JsonConvert.SerializeObject(plainModel, SaveJsonSettings);
            WriteSaveAtomically(json);
            Debug.Log($"Saved game state to {SavePath}");
            _eventBus?.Publish(GameEventType.Save, $"Game saved to {SavePath}");
        }

        public bool Load()
        {
            var primaryPath = SavePath;
            var backupPath = GetBackupPath(primaryPath);
            var loadedPath = string.Empty;
            SaveData saveData = null;

            if (!File.Exists(primaryPath) && !File.Exists(backupPath))
            {
                Debug.LogWarning($"No save file found at {primaryPath} or backup {backupPath}");
                return false;
            }

            if (TryReadSaveData(primaryPath, out saveData))
            {
                loadedPath = primaryPath;
            }
            else if (TryReadSaveData(backupPath, out saveData))
            {
                loadedPath = backupPath;
                Debug.LogWarning($"Recovered save data from backup '{backupPath}' after primary load failed.");
                TryRestorePrimaryFromBackup(primaryPath, backupPath);
            }
            else
            {
                Debug.LogWarning($"Failed to load save data from '{primaryPath}' and backup '{backupPath}'.");
                return false;
            }

            saveData.cards ??= new List<CardSave>();
            saveData.situations ??= new List<SituationSave>();
            saveData.progression ??= new ProgressionSave();
            saveData.worldState = CloneWorldState(saveData.worldState);
            saveData.rngState = CloneRngState(saveData.rngState);
            saveData.decks = CloneDeckSaves(saveData.decks);
            saveData.timeControl = CloneTimeControlState(saveData.timeControl);
            saveData.eventQueueTick = Mathf.Max(0, saveData.eventQueueTick);
            saveData.pendingEvents = ClonePendingEvents(saveData.pendingEvents);
            saveData.executedEventKeys = CloneEventKeys(saveData.executedEventKeys);
            saveData.induceGlobalCountsByKey = CloneInduceGlobalCounts(saveData.induceGlobalCountsByKey);
            saveData.induceCooldownUntilByKey = CloneInduceCooldowns(saveData.induceCooldownUntilByKey);
            saveData.influenceMergeScanCountdownSec = NormalizeInfluenceMergeScanCountdown(saveData.influenceMergeScanCountdownSec);
            saveData.worldElapsedSec = Mathf.Max(0f, saveData.worldElapsedSec);
            var normalizedRunLoop = CloneRunLoopSave(new RunLoopSave
            {
                runState = saveData.runState,
                currentLegacyId = saveData.currentLegacyId,
                currentEndingId = saveData.currentEndingId,
                lossGraceElapsedSec = saveData.lossGraceElapsedSec,
                dreadCount = saveData.dreadCount,
                fascinationCount = saveData.fascinationCount,
                legacyStartApplied = saveData.legacyStartApplied,
                lastProcessedCycleCount = saveData.runLoopLastProcessedCycleCount
            });
            saveData.runState = normalizedRunLoop.runState;
            saveData.currentLegacyId = normalizedRunLoop.currentLegacyId;
            saveData.currentEndingId = normalizedRunLoop.currentEndingId;
            saveData.lossGraceElapsedSec = normalizedRunLoop.lossGraceElapsedSec;
            saveData.dreadCount = normalizedRunLoop.dreadCount;
            saveData.fascinationCount = normalizedRunLoop.fascinationCount;
            saveData.legacyStartApplied = normalizedRunLoop.legacyStartApplied;
            saveData.runLoopLastProcessedCycleCount = normalizedRunLoop.lastProcessedCycleCount;
            foreach (var card in saveData.cards)
            {
                if (card == null)
                {
                    continue;
                }

                card.overridesDelta ??= new Dictionary<string, int>(StringComparer.Ordinal);
            }

            _loadApplier?.Invoke(saveData);
            Debug.Log($"Loaded game state from {loadedPath}");
            _eventBus?.Publish(GameEventType.Load, $"Game loaded from {loadedPath}");
            return true;
        }

        private bool TryReadSaveData(string path, out SaveData saveData)
        {
            saveData = null;
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                var raw = File.ReadAllText(path);
                saveData = JsonConvert.DeserializeObject<SaveData>(raw, SaveJsonSettings);
            }
            catch (Exception exception) when (
                exception is JsonException
                || exception is IOException
                || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Failed to read save file '{path}': {exception.Message}");
                return false;
            }

            if (saveData != null)
            {
                return true;
            }

            Debug.LogWarning($"Save file '{path}' failed to deserialize.");
            return false;
        }

        private static string GetBackupPath(string savePath)
        {
            return $"{savePath}{SaveBackupExtension}";
        }

        private static void TryRestorePrimaryFromBackup(string savePath, string backupPath)
        {
            if (!File.Exists(backupPath))
            {
                return;
            }

            try
            {
                File.Copy(backupPath, savePath, overwrite: true);
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is NotSupportedException)
            {
                Debug.LogWarning($"Failed to restore primary save '{savePath}' from backup '{backupPath}': {exception.Message}");
            }
        }

        private void WriteSaveAtomically(string json)
        {
            var savePath = SavePath;
            var directoryPath = Path.GetDirectoryName(savePath);
            if (!string.IsNullOrWhiteSpace(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            var tempPath = $"{savePath}.{Guid.NewGuid():N}{SaveTempExtension}";
            var backupPath = GetBackupPath(savePath);
            File.WriteAllText(tempPath, json);
            var writeCompleted = false;

            try
            {
                if (File.Exists(savePath))
                {
                    try
                    {
                        File.Replace(tempPath, savePath, backupPath);
                        writeCompleted = true;
                        return;
                    }
                    catch (Exception exception) when (
                        exception is PlatformNotSupportedException
                        || exception is NotSupportedException
                        || exception is IOException
                        || exception is UnauthorizedAccessException)
                    {
                        Debug.LogWarning(
                            $"Atomic replace failed for save file '{savePath}', falling back to copy-write. {exception.Message}");
                    }

                    try
                    {
                        File.Copy(savePath, backupPath, overwrite: true);
                    }
                    catch (Exception backupException) when (
                        backupException is IOException
                        || backupException is UnauthorizedAccessException)
                    {
                        Debug.LogWarning(
                            $"Failed to refresh backup save '{backupPath}' before fallback write: {backupException.Message}");
                    }

                    try
                    {
                        File.Copy(tempPath, savePath, overwrite: true);
                        writeCompleted = true;
                        return;
                    }
                    catch (Exception fallbackException) when (
                        fallbackException is IOException
                        || fallbackException is UnauthorizedAccessException
                        || fallbackException is NotSupportedException)
                    {
                        Debug.LogError(
                            $"Fallback save copy failed for '{savePath}': {fallbackException.Message}");
                        if (File.Exists(backupPath))
                        {
                            try
                            {
                                File.Copy(backupPath, savePath, overwrite: true);
                            }
                            catch (Exception restoreException) when (
                                restoreException is IOException
                                || restoreException is UnauthorizedAccessException
                                || restoreException is NotSupportedException)
                            {
                                Debug.LogError(
                                    $"Failed to restore backup save '{backupPath}' after write failure: {restoreException.Message}");
                            }
                        }

                        throw;
                    }
                }

                File.Move(tempPath, savePath);
                writeCompleted = true;
            }
            finally
            {
                if (writeCompleted && File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
                else if (!writeCompleted && File.Exists(tempPath))
                {
                    Debug.LogWarning($"Save write did not complete. Temporary save remains at '{tempPath}'.");
                }
            }
        }

        private int ResolveCardZOrder(CardInstance source, int fallbackOrder)
        {
            var resolved = _cardZOrderProvider?.Invoke(source);
            return resolved ?? fallbackOrder;
        }

        private static CardSave ToCardSave(CardInstance source, int zOrder)
        {
            return new CardSave
            {
                instanceId = source.instanceId,
                defId = source.defId,
                stackCount = source.stackCount,
                remainingLifetime = source.remainingLifetime,
                state = source.state,
                zOrder = zOrder,
                position = Vec2Dto.FromUnity(source.position),
                sourceType = source.sourceType,
                sourceId = source.sourceId,
                overridesDelta = source.overridesDelta != null
                    ? new Dictionary<string, int>(source.overridesDelta, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal)
            };
        }

        private static SituationSave ToSituationSave(RunningSituation source)
        {
            return new SituationSave
            {
                stationId = source.stationId,
                verbId = source.verbId,
                situationId = source.situationId,
                currentPhaseId = source.currentPhaseId,
                phaseTicksDone = source.phaseTicksDone,
                slotCardInstanceIds = source.slotCardInstanceIds != null
                    ? new List<string>(source.slotCardInstanceIds)
                    : new List<string>(),
                progress = source.progress,
                duration = source.duration,
                tickSec = source.tickSec,
                totalTicks = source.totalTicks,
                ticksDone = source.ticksDone,
                elapsedSec = source.elapsedSec,
                nextTickTime = source.nextTickTime,
                counters = source.counters != null
                    ? new Dictionary<string, int>(source.counters, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal),
                committedStageKeys = source.committedStageKeys != null
                    ? new List<string>(source.committedStageKeys)
                    : new List<string>(),
                runningPhase = source.runningPhase,
                baseRecipeId = source.baseRecipeId ?? string.Empty,
                resolveRecipeId = source.resolveRecipeId ?? string.Empty,
                linkedQueue = source.linkedQueue != null
                    ? new List<string>(source.linkedQueue)
                    : new List<string>(),
                altLocked = source.altLocked,
                aborted = source.aborted,
                locked = source.locked
            };
        }

        private static object CreatePlainJsonModel(SaveData saveData)
        {
            var cards = saveData.cards ?? new List<CardSave>();
            var situations = saveData.situations ?? new List<SituationSave>();

            return new
            {
                worldElapsedSec = Mathf.Max(0f, saveData.worldElapsedSec),
                cards = cards.Select(item => new
                {
                    instanceId = item.instanceId,
                    defId = item.defId,
                    stackCount = item.stackCount,
                    remainingLifetime = item.remainingLifetime,
                    state = item.state,
                    zOrder = item.zOrder ?? 0,
                    sourceType = item.sourceType,
                    sourceId = item.sourceId,
                    overridesDelta = item.overridesDelta != null
                        ? item.overridesDelta
                            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
                        : new Dictionary<string, int>(StringComparer.Ordinal),
                    position = new
                    {
                        x = item.position.x,
                        y = item.position.y
                    }
                }).ToList(),
                situations = situations.Select(item => new
                {
                    stationId = item.stationId,
                    verbId = item.verbId,
                    situationId = item.situationId,
                    currentPhaseId = item.currentPhaseId,
                    phaseTicksDone = item.phaseTicksDone,
                    slotCardInstanceIds = item.slotCardInstanceIds?.ToList() ?? new List<string>(),
                    progress = item.progress,
                    duration = item.duration,
                    tickSec = item.tickSec,
                    totalTicks = item.totalTicks,
                    ticksDone = item.ticksDone,
                    elapsedSec = item.elapsedSec,
                    nextTickTime = item.nextTickTime,
                    counters = item.counters ?? new Dictionary<string, int>(),
                    committedStageKeys = item.committedStageKeys?.ToList() ?? new List<string>(),
                    runningPhase = item.runningPhase,
                    baseRecipeId = item.baseRecipeId ?? string.Empty,
                    resolveRecipeId = item.resolveRecipeId ?? string.Empty,
                    linkedQueue = item.linkedQueue?.ToList() ?? new List<string>(),
                    altLocked = item.altLocked,
                    aborted = item.aborted,
                    locked = item.locked
                }).ToList(),
                progression = new
                {
                    unlockedMilestoneIds = saveData.progression?.unlockedMilestoneIds?.ToList() ?? new List<string>(),
                    globalAspects = saveData.progression?.globalAspects ?? new Dictionary<string, int>()
                },
                worldState = new
                {
                    currentSeasonId = saveData.worldState?.currentSeasonId ?? string.Empty,
                    remainingSec = Mathf.Max(0f, saveData.worldState != null ? saveData.worldState.remainingSec : 0f),
                    cycleCount = Mathf.Max(0, saveData.worldState != null ? saveData.worldState.cycleCount : 0),
                    lastSwitchTime = Mathf.Max(0f, saveData.worldState != null ? saveData.worldState.lastSwitchTime : 0f),
                    timePassesSeasonCardInstanceId = saveData.worldState?.timePassesSeasonCardInstanceId ?? string.Empty
                },
                rngState = new
                {
                    seed = saveData.rngState != null ? saveData.rngState.seed : 1,
                    callCount = saveData.rngState != null ? Mathf.Max(0, saveData.rngState.callCount) : 0
                },
                timeControl = new
                {
                    paused = saveData.timeControl != null && saveData.timeControl.paused,
                    speedIndex = saveData.timeControl != null ? Mathf.Max(0, saveData.timeControl.speedIndex) : 0
                },
                eventQueueTick = Mathf.Max(0, saveData.eventQueueTick),
                pendingEvents = (saveData.pendingEvents ?? new List<PendingEvent>())
                    .Where(item => item != null && !string.IsNullOrWhiteSpace(item.key))
                    .OrderBy(item => Mathf.Max(0, item.dueTick))
                    .ThenBy(item => item.key, StringComparer.Ordinal)
                    .ThenBy(item => item.type, StringComparer.Ordinal)
                    .Select(item => new
                    {
                        key = item.key ?? string.Empty,
                        dueTick = Mathf.Max(0, item.dueTick),
                        type = item.type ?? string.Empty,
                        recipeId = item.recipeId ?? string.Empty,
                        sourceRecipeId = item.sourceRecipeId ?? string.Empty,
                        stationId = item.stationId ?? string.Empty,
                        verbId = item.verbId ?? string.Empty,
                        situationId = item.situationId ?? string.Empty,
                        stageKey = item.stageKey ?? string.Empty
                    }).ToList(),
                executedEventKeys = (saveData.executedEventKeys ?? new List<string>())
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Select(item => item.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(item => item, StringComparer.Ordinal)
                    .ToList(),
                induceGlobalCountsByKey = (saveData.induceGlobalCountsByKey ?? new Dictionary<string, int>(StringComparer.Ordinal))
                    .Where(item => !string.IsNullOrWhiteSpace(item.Key) && item.Value > 0)
                    .OrderBy(item => item.Key, StringComparer.Ordinal)
                    .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                induceCooldownUntilByKey = (saveData.induceCooldownUntilByKey ?? new Dictionary<string, float>(StringComparer.Ordinal))
                    .Where(item => !string.IsNullOrWhiteSpace(item.Key) && item.Value > 0f)
                    .OrderBy(item => item.Key, StringComparer.Ordinal)
                    .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                influenceMergeScanCountdownSec = NormalizeInfluenceMergeScanCountdown(saveData.influenceMergeScanCountdownSec),
                runState = string.IsNullOrWhiteSpace(saveData.runState)
                    ? RunState.SelectingLegacy.ToString()
                    : saveData.runState,
                currentLegacyId = saveData.currentLegacyId ?? string.Empty,
                currentEndingId = saveData.currentEndingId ?? string.Empty,
                lossGraceElapsedSec = Mathf.Max(0f, saveData.lossGraceElapsedSec),
                dreadCount = Mathf.Max(0, saveData.dreadCount),
                fascinationCount = Mathf.Max(0, saveData.fascinationCount),
                legacyStartApplied = saveData.legacyStartApplied,
                runLoopLastProcessedCycleCount = Mathf.Max(0, saveData.runLoopLastProcessedCycleCount),
                decks = (saveData.decks ?? new List<DeckSave>())
                    .OrderBy(item => item.deckId, StringComparer.Ordinal)
                    .Select(item => new
                    {
                        version = item.version > 0 ? item.version : 1,
                        deckId = item.deckId ?? string.Empty,
                        countdownSec = Mathf.Max(0f, item.countdownSec),
                        drawnCount = Mathf.Max(0, item.drawnCount),
                        remainingPool = item.remainingPool?.ToList() ?? new List<string>()
                    }).ToList()
            };
        }

        private static WorldState CloneWorldState(WorldState source)
        {
            if (source == null)
            {
                return new WorldState();
            }

            return new WorldState
            {
                currentSeasonId = source.currentSeasonId ?? string.Empty,
                remainingSec = Mathf.Max(0f, source.remainingSec),
                cycleCount = Mathf.Max(0, source.cycleCount),
                lastSwitchTime = Mathf.Max(0f, source.lastSwitchTime),
                timePassesSeasonCardInstanceId = source.timePassesSeasonCardInstanceId ?? string.Empty
            };
        }

        private static RngState CloneRngState(RngState source)
        {
            if (source == null)
            {
                return new RngState();
            }

            return new RngState
            {
                seed = source.seed == 0 ? 1 : source.seed,
                callCount = Mathf.Max(0, source.callCount)
            };
        }

        private static TimeControlSave CloneTimeControlState(TimeControlSave source)
        {
            if (source == null)
            {
                return new TimeControlSave();
            }

            return new TimeControlSave
            {
                paused = source.paused,
                speedIndex = Mathf.Max(0, source.speedIndex)
            };
        }

        private static RunLoopSave CloneRunLoopSave(RunLoopSave source)
        {
            if (source == null)
            {
                return new RunLoopSave();
            }

            var normalizedRunState = source.runState != null ? source.runState.Trim() : string.Empty;
            if (!Enum.TryParse(normalizedRunState, true, out RunState parsedRunState))
            {
                parsedRunState = RunState.SelectingLegacy;
            }

            return new RunLoopSave
            {
                runState = parsedRunState.ToString(),
                currentLegacyId = source.currentLegacyId != null ? source.currentLegacyId.Trim() : string.Empty,
                currentEndingId = source.currentEndingId != null ? source.currentEndingId.Trim() : string.Empty,
                lossGraceElapsedSec = Mathf.Max(0f, source.lossGraceElapsedSec),
                dreadCount = Mathf.Max(0, source.dreadCount),
                fascinationCount = Mathf.Max(0, source.fascinationCount),
                legacyStartApplied = source.legacyStartApplied,
                lastProcessedCycleCount = Mathf.Max(0, source.lastProcessedCycleCount)
            };
        }

        private static List<DeckSave> CloneDeckSaves(IEnumerable<DeckSave> source)
        {
            var cloned = new List<DeckSave>();
            if (source == null)
            {
                return cloned;
            }

            foreach (var item in source
                         .Where(value => value != null && !string.IsNullOrWhiteSpace(value.deckId))
                         .OrderBy(value => value.deckId, StringComparer.Ordinal))
            {
                cloned.Add(new DeckSave
                {
                    version = item.version > 0 ? item.version : 1,
                    deckId = item.deckId ?? string.Empty,
                    countdownSec = Mathf.Max(0f, item.countdownSec),
                    drawnCount = Mathf.Max(0, item.drawnCount),
                    remainingPool = item.remainingPool != null
                        ? new List<string>(item.remainingPool)
                        : new List<string>()
                });
            }

            return cloned;
        }

        private static List<PendingEvent> ClonePendingEvents(IEnumerable<PendingEvent> source)
        {
            var cloned = new List<PendingEvent>();
            if (source == null)
            {
                return cloned;
            }

            foreach (var item in source
                         .Where(value => value != null && !string.IsNullOrWhiteSpace(value.key) && !string.IsNullOrWhiteSpace(value.type))
                         .OrderBy(value => Mathf.Max(0, value.dueTick))
                         .ThenBy(value => value.key, StringComparer.Ordinal)
                         .ThenBy(value => value.type, StringComparer.Ordinal))
            {
                cloned.Add(new PendingEvent
                {
                    key = item.key != null ? item.key.Trim() : string.Empty,
                    dueTick = Mathf.Max(0, item.dueTick),
                    type = item.type != null ? item.type.Trim() : string.Empty,
                    recipeId = item.recipeId != null ? item.recipeId.Trim() : string.Empty,
                    sourceRecipeId = item.sourceRecipeId != null ? item.sourceRecipeId.Trim() : string.Empty,
                    stationId = item.stationId != null ? item.stationId.Trim() : string.Empty,
                    verbId = item.verbId != null ? item.verbId.Trim() : string.Empty,
                    situationId = item.situationId != null ? item.situationId.Trim() : string.Empty,
                    stageKey = item.stageKey != null ? item.stageKey.Trim() : string.Empty
                });
            }

            return cloned;
        }

        private static List<string> CloneEventKeys(IEnumerable<string> source)
        {
            var cloned = new List<string>();
            if (source == null)
            {
                return cloned;
            }

            foreach (var key in source
                         .Where(value => !string.IsNullOrWhiteSpace(value))
                         .Select(value => value.Trim())
                         .Distinct(StringComparer.Ordinal)
                         .OrderBy(value => value, StringComparer.Ordinal))
            {
                cloned.Add(key);
            }

            return cloned;
        }

        private static Dictionary<string, int> CloneInduceGlobalCounts(IReadOnlyDictionary<string, int> source)
        {
            var cloned = new Dictionary<string, int>(StringComparer.Ordinal);
            if (source == null)
            {
                return cloned;
            }

            foreach (var pair in source
                         .Where(item => !string.IsNullOrWhiteSpace(item.Key) && item.Value > 0)
                         .OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                cloned[pair.Key.Trim()] = Mathf.Max(0, pair.Value);
            }

            return cloned;
        }

        private static Dictionary<string, float> CloneInduceCooldowns(IReadOnlyDictionary<string, float> source)
        {
            var cloned = new Dictionary<string, float>(StringComparer.Ordinal);
            if (source == null)
            {
                return cloned;
            }

            foreach (var pair in source
                         .Where(item => !string.IsNullOrWhiteSpace(item.Key) && item.Value > 0f)
                         .OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                cloned[pair.Key.Trim()] = Mathf.Max(0f, pair.Value);
            }

            return cloned;
        }

        private static float NormalizeInfluenceMergeScanCountdown(float value)
        {
            if (value < 0f)
            {
                return -1f;
            }

            return Mathf.Max(0f, value);
        }
    }
}
