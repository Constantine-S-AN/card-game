using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class DeckManager
    {
        private const int MaxTimedDrawBatchesPerDeckUpdate = 8;
        private const int MaxBurstDrawCountPerBatch = 16;

        private sealed class DeckRuntime
        {
            public DeckDefinition definition;
            public float countdown;
            public int drawnCount;
            public List<DeckEntry> entryPool = new();
            public string statusReason = string.Empty;
        }

        public sealed class DeckStatus
        {
            public string deckId = string.Empty;
            public bool enabled;
            public string reason = string.Empty;
            public int drawnCount;
            public int drawLimit;
            public float weightMultiplier = 1f;
        }

        private readonly ContentDatabase _content;
        private readonly TableSystem _table;
        private readonly List<DeckRuntime> _activeDecks = new();
        private readonly Dictionary<string, DeckRuntime> _runtimeByDeckId = new(StringComparer.Ordinal);
        private readonly Dictionary<string, DeckSave> _nonActiveDeckStates = new(StringComparer.Ordinal);
        private readonly Rect _spawnBounds;
        private readonly Func<IReadOnlyDictionary<string, int>> _globalAspectsProvider;
        private readonly Func<IReadOnlyCollection<CardInstance>> _tableCardsProvider;
        private readonly Func<string, bool> _isDeckUnlocked;
        private readonly Func<bool> _isInjectionBlockedByExternalState;
        private readonly EventBus _eventBus;
        private readonly Func<string, Vector2, string, string, CardInstance> _spawnCard;
        private readonly SeededRng _rng;
        private readonly GreedyScheduler _greedyScheduler = new();
        private readonly Dictionary<string, float> _deckWeightMultipliers = new(StringComparer.Ordinal);
        private readonly HashSet<string> _updateTableTagsBuffer = new(StringComparer.Ordinal);
        private static readonly IReadOnlyDictionary<string, int> EmptyGlobalAspects =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly string[] BlockingSignalKeys = { "loss", "trouble", "raid" };

        public DeckManager(
            ContentDatabase content,
            TableSystem table,
            Rect spawnBounds,
            Func<IReadOnlyDictionary<string, int>> globalAspectsProvider,
            Func<IReadOnlyCollection<CardInstance>> tableCardsProvider,
            Func<string, bool> isDeckUnlocked,
            EventBus eventBus,
            Func<string, Vector2, string, string, CardInstance> spawnCard = null,
            SeededRng rng = null,
            Func<bool> isInjectionBlockedByExternalState = null)
        {
            _content = content;
            _table = table;
            _spawnBounds = spawnBounds;
            _globalAspectsProvider = globalAspectsProvider;
            _tableCardsProvider = tableCardsProvider;
            _isDeckUnlocked = isDeckUnlocked;
            _isInjectionBlockedByExternalState = isInjectionBlockedByExternalState;
            _eventBus = eventBus;
            _rng = rng ?? new SeededRng();
            _spawnCard = spawnCard ?? ((defId, position, sourceType, sourceId) =>
                _table.SpawnCard(
                    defId,
                    position,
                    sourceType: sourceType,
                    sourceId: sourceId));

            foreach (var deck in _content.GetDecks().OrderBy(item => item.id, StringComparer.Ordinal))
            {
                if (deck == null || string.IsNullOrWhiteSpace(deck.id))
                {
                    continue;
                }

                if (IsSeasonDeck(deck))
                {
                    _nonActiveDeckStates[deck.id] = BuildDefaultDeckSave(deck);
                    continue;
                }

                var runtime = new DeckRuntime
                {
                    definition = deck,
                    countdown = GetDrawIntervalSec(deck),
                    drawnCount = 0,
                    entryPool = CloneEntries(deck.entries)
                };

                _activeDecks.Add(runtime);
                _runtimeByDeckId[deck.id] = runtime;
                _deckWeightMultipliers[deck.id] = 1f;
            }
        }

        public IReadOnlyList<DeckStatus> GetStatuses()
        {
            var statuses = new List<DeckStatus>(_activeDecks.Count);
            foreach (var runtime in _activeDecks)
            {
                var enabled = IsDeckEnabled(runtime, out var reason);
                statuses.Add(new DeckStatus
                {
                    deckId = runtime.definition.id,
                    enabled = enabled,
                    reason = reason,
                    drawnCount = runtime.drawnCount,
                    drawLimit = runtime.definition.drawLimit,
                    weightMultiplier = GetDeckWeightMultiplier(runtime.definition.id)
                });
            }

            return statuses;
        }

        public List<DeckSave> ExportState()
        {
            var exported = new List<DeckSave>();
            foreach (var definition in _content.GetDecks().OrderBy(item => item.id, StringComparer.Ordinal))
            {
                if (definition == null || string.IsNullOrWhiteSpace(definition.id))
                {
                    continue;
                }

                if (_runtimeByDeckId.TryGetValue(definition.id, out var runtime))
                {
                    exported.Add(CreateDeckSave(runtime));
                    continue;
                }

                if (_nonActiveDeckStates.TryGetValue(definition.id, out var nonActive))
                {
                    exported.Add(CloneDeckSave(nonActive));
                    continue;
                }

                exported.Add(BuildDefaultDeckSave(definition));
            }

            return exported;
        }

        public void ImportState(IReadOnlyList<DeckSave> saves)
        {
            if (saves == null || saves.Count == 0)
            {
                return;
            }

            foreach (var save in saves
                         .Where(item => item != null && !string.IsNullOrWhiteSpace(item.deckId))
                         .OrderBy(item => item.deckId, StringComparer.Ordinal))
            {
                if (_runtimeByDeckId.TryGetValue(save.deckId, out var runtime))
                {
                    ApplyRuntimeSave(runtime, save);
                    continue;
                }

                if (_content.DecksById.TryGetValue(save.deckId, out var definition))
                {
                    _nonActiveDeckStates[definition.id] = NormalizeDeckSaveForDefinition(definition, save);
                    continue;
                }

                Debug.LogWarning($"Ignoring unknown deck state deckId '{save.deckId}'.");
            }
        }

        public void SetDeckWeightMultiplier(string deckId, float multiplier)
        {
            if (string.IsNullOrWhiteSpace(deckId) || !_deckWeightMultipliers.ContainsKey(deckId))
            {
                return;
            }

            _deckWeightMultipliers[deckId] = Mathf.Max(0f, multiplier);
        }

        public IReadOnlyDictionary<string, float> GetDeckWeightMultipliers()
        {
            return _deckWeightMultipliers;
        }

        public void Update(float deltaTime)
        {
            var tableCards = _tableCardsProvider?.Invoke() ?? _table.AllCards;
            if (IsDeckInjectionBlocked(tableCards))
            {
                foreach (var runtime in _activeDecks)
                {
                    runtime.statusReason = "paused by loss/threat gate";
                }

                return;
            }

            var tableTags = BuildTableTagSet(tableCards, _updateTableTagsBuffer);
            var globalAspects = _globalAspectsProvider?.Invoke() ?? EmptyGlobalAspects;

            foreach (var runtime in _activeDecks)
            {
                if (!IsDeckEnabled(runtime, tableTags, globalAspects, out var reason))
                {
                    // Disabled decks pause and do not accumulate elapsed timer.
                    runtime.countdown = GetDrawIntervalSec(runtime.definition);
                    runtime.statusReason = reason;
                    continue;
                }

                var multiplier = GetDeckWeightMultiplier(runtime.definition.id);
                runtime.statusReason = "enabled";
                runtime.countdown -= Math.Max(0f, deltaTime) * Mathf.Max(0f, multiplier);

                var processedBatches = 0;
                while (runtime.countdown <= 0f && processedBatches < MaxTimedDrawBatchesPerDeckUpdate)
                {
                    if (!TryExecuteTimedDraw(runtime))
                    {
                        runtime.countdown = GetDrawIntervalSec(runtime.definition);
                        break;
                    }

                    runtime.countdown += GetDrawIntervalSec(runtime.definition);
                    processedBatches += 1;
                }
            }
        }

        public List<string> DrawFromDeckNow(string deckId, int count)
        {
            var drawnCardIds = new List<string>();
            if (string.IsNullOrWhiteSpace(deckId) || count <= 0)
            {
                return drawnCardIds;
            }

            var runtime = FindDeckRuntime(deckId);
            if (runtime == null)
            {
                return drawnCardIds;
            }

            _greedyScheduler.Run(count, () =>
            {
                if (!TryDrawOneImmediate(runtime, out var cardId))
                {
                    return false;
                }

                drawnCardIds.Add(cardId);
                return true;
            });

            return drawnCardIds;
        }

        public bool TryDrawOneNow(string deckId, out string cardId)
        {
            cardId = string.Empty;
            if (string.IsNullOrWhiteSpace(deckId))
            {
                return false;
            }

            var runtime = FindDeckRuntime(deckId);
            if (runtime == null)
            {
                return false;
            }

            return TryDrawOneImmediate(runtime, out cardId);
        }

        private DeckRuntime FindDeckRuntime(string deckId)
        {
            if (string.IsNullOrWhiteSpace(deckId))
            {
                return null;
            }

            return _runtimeByDeckId.TryGetValue(deckId, out var runtime) ? runtime : null;
        }

        private bool TryExecuteTimedDraw(DeckRuntime runtime)
        {
            if (!TryPrepareDrawBatch(runtime, allowBurst: true, out var entry, out var plannedCount))
            {
                return false;
            }

            var drawnCards = _greedyScheduler.Run(plannedCount, () =>
                TryEmitSingleCard(
                    runtime,
                    entry,
                    out _,
                    cardId =>
                    {
                        var spawned = _spawnCard(
                            cardId,
                            RandomInBounds(),
                            "deck",
                            runtime.definition.id);
                        return spawned != null;
                    }));

            return drawnCards > 0;
        }

        private bool TryDrawOneImmediate(DeckRuntime runtime, out string cardId)
        {
            cardId = string.Empty;
            if (!TryPrepareDrawBatch(runtime, allowBurst: false, out var entry, out var plannedCount)
                || plannedCount < 1)
            {
                return false;
            }

            return TryEmitSingleCard(runtime, entry, out cardId, null);
        }

        private bool TryPrepareDrawBatch(
            DeckRuntime runtime,
            bool allowBurst,
            out DeckEntry chosenEntry,
            out int plannedCount)
        {
            chosenEntry = null;
            plannedCount = 0;

            if (runtime == null || runtime.definition == null)
            {
                return false;
            }

            if (!IsDeckEnabled(runtime, out var reason))
            {
                runtime.statusReason = reason;
                return false;
            }

            if (!EnsureEntryPool(runtime))
            {
                return false;
            }

            chosenEntry = PickDrawableEntry(runtime, runtime.entryPool, out var blockedByUniqueness);
            if (chosenEntry == null)
            {
                runtime.statusReason = blockedByUniqueness ? "blocked by uniqueness" : "no drawable entries";
                return false;
            }

            if (allowBurst)
            {
                var minDrawCount = Mathf.Max(1, chosenEntry.min);
                var maxDrawCount = Mathf.Max(minDrawCount, chosenEntry.max);
                plannedCount = _rng.NextInt(minDrawCount, maxDrawCount + 1);
                plannedCount = Mathf.Min(plannedCount, MaxBurstDrawCountPerBatch);
            }
            else
            {
                plannedCount = 1;
            }

            if (runtime.definition.drawLimit > 0)
            {
                var remaining = runtime.definition.drawLimit - runtime.drawnCount;
                if (remaining <= 0)
                {
                    runtime.statusReason = "draw limit reached";
                    return false;
                }

                plannedCount = Mathf.Min(plannedCount, remaining);
            }

            if (plannedCount <= 0)
            {
                runtime.statusReason = "draw limit reached";
                return false;
            }

            if (runtime.definition.removeOnDraw || chosenEntry.removeOnDraw)
            {
                runtime.entryPool.Remove(chosenEntry);
            }

            return true;
        }

        private bool EnsureEntryPool(DeckRuntime runtime)
        {
            if (runtime.entryPool.Count > 0)
            {
                return true;
            }

            if (runtime.definition.shuffle)
            {
                runtime.entryPool = CloneEntries(runtime.definition.entries);
                return runtime.entryPool.Count > 0;
            }

            runtime.statusReason = "deck exhausted";
            return false;
        }

        private bool TryEmitSingleCard(
            DeckRuntime runtime,
            DeckEntry chosenEntry,
            out string cardId,
            Func<string, bool> emitCard)
        {
            cardId = string.Empty;
            if (runtime == null || runtime.definition == null || chosenEntry == null)
            {
                return false;
            }

            if (!IsDeckEnabled(runtime, out var reason))
            {
                runtime.statusReason = reason;
                return false;
            }

            if (runtime.definition.drawLimit > 0 && runtime.drawnCount >= runtime.definition.drawLimit)
            {
                runtime.statusReason = "draw limit reached";
                return false;
            }

            cardId = chosenEntry.cardId;
            if (IsUniquenessBlocked(runtime, cardId))
            {
                runtime.statusReason = "blocked by uniqueness";
                return false;
            }

            if (emitCard != null && !emitCard(cardId))
            {
                runtime.statusReason = "draw rejected";
                return false;
            }

            runtime.drawnCount += 1;
            runtime.statusReason = "enabled";
            PublishDeckDraw(runtime, chosenEntry, 1);
            return true;
        }

        private bool IsUniquenessBlocked(DeckRuntime runtime, string cardId)
        {
            if (runtime == null || runtime.definition == null || IsSeasonDeck(runtime.definition))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(cardId) || _table == null || _content == null)
            {
                return false;
            }

            if (!_content.ResolveCardLikeAsCardDefinition(cardId, out var definition))
            {
                return false;
            }

            if (definition.unique && _table.ExistsDefId(cardId))
            {
                return true;
            }

            var group = definition.uniquenessGroup != null
                ? definition.uniquenessGroup.Trim()
                : string.Empty;
            return group.Length > 0 && _table.ExistsUniquenessGroup(group);
        }

        private DeckEntry PickDrawableEntry(
            DeckRuntime runtime,
            IReadOnlyList<DeckEntry> entries,
            out bool blockedByUniqueness)
        {
            blockedByUniqueness = false;
            if (entries == null || entries.Count == 0)
            {
                return null;
            }

            var remainingIndexes = new List<int>(entries.Count);
            for (var index = 0; index < entries.Count; index += 1)
            {
                if (entries[index] == null)
                {
                    continue;
                }

                remainingIndexes.Add(index);
            }

            var maxAttempts = remainingIndexes.Count;
            for (var attempt = 0; attempt < maxAttempts && remainingIndexes.Count > 0; attempt += 1)
            {
                var candidatePosition = PickWeightedCandidatePosition(entries, remainingIndexes);
                if (candidatePosition < 0 || candidatePosition >= remainingIndexes.Count)
                {
                    break;
                }

                var entryIndex = remainingIndexes[candidatePosition];
                var candidate = entries[entryIndex];
                if (candidate == null)
                {
                    remainingIndexes.RemoveAt(candidatePosition);
                    continue;
                }

                if (IsUniquenessBlocked(runtime, candidate.cardId))
                {
                    blockedByUniqueness = true;
                    remainingIndexes.RemoveAt(candidatePosition);
                    continue;
                }

                return candidate;
            }

            return null;
        }

        private void PublishDeckDraw(DeckRuntime runtime, DeckEntry chosenEntry, int quantity)
        {
            var cardLabel = chosenEntry.cardId;
            if (_content.ResolveCardLike(chosenEntry.cardId, out var cardDefinition))
            {
                cardLabel = cardDefinition.label;
            }

            var message = string.IsNullOrWhiteSpace(runtime.definition.onDrawMessage)
                ? $"Deck {runtime.definition.label} drew {cardLabel} x{quantity}."
                : runtime.definition.onDrawMessage;

            _eventBus?.Publish(
                GameEventType.DeckDrew,
                message,
                eventRecord =>
                {
                    eventRecord.deckId = runtime.definition.id;
                    eventRecord.cardDefId = chosenEntry.cardId;
                });
        }

        private bool IsDeckEnabled(DeckRuntime runtime, out string reason)
        {
            var tableTags = BuildTableTagSet();
            var globalAspects = _globalAspectsProvider?.Invoke() ?? EmptyGlobalAspects;
            return IsDeckEnabled(runtime, tableTags, globalAspects, out reason);
        }

        private bool IsDeckEnabled(
            DeckRuntime runtime,
            HashSet<string> tableTags,
            IReadOnlyDictionary<string, int> globalAspects,
            out string reason)
        {
            reason = string.Empty;

            var definition = runtime.definition;
            if (definition == null)
            {
                reason = "missing definition";
                return false;
            }

            if (_isDeckUnlocked != null && !_isDeckUnlocked(definition.id))
            {
                reason = "locked by progression";
                return false;
            }

            if (definition.drawLimit > 0 && runtime.drawnCount >= definition.drawLimit)
            {
                reason = "draw limit reached";
                return false;
            }

            var enabledAspectRequirements = definition.enabledIfAllAspects;
            if (enabledAspectRequirements != null)
            {
                foreach (var requirement in enabledAspectRequirements)
                {
                    globalAspects.TryGetValue(requirement.Key, out var value);
                    if (value < requirement.Value)
                    {
                        reason = $"needs {requirement.Key} >= {requirement.Value}";
                        return false;
                    }
                }
            }

            var requiredAnyTags = definition.enabledIfAnyTagsOnTable;
            if (requiredAnyTags != null && requiredAnyTags.Count > 0)
            {
                var hasAny = requiredAnyTags.Any(tableTags.Contains);
                if (!hasAny)
                {
                    reason = $"needs one of tags: {string.Join("/", requiredAnyTags)}";
                    return false;
                }
            }

            var disabledTags = definition.disabledIfAnyTagsOnTable;
            if (disabledTags != null)
            {
                foreach (var tag in disabledTags)
                {
                    if (!tableTags.Contains(tag))
                    {
                        continue;
                    }

                    reason = $"paused by tag: {tag}";
                    return false;
                }
            }

            var multiplier = GetDeckWeightMultiplier(definition.id);
            if (multiplier <= 0f)
            {
                reason = "paused by season multiplier";
                return false;
            }

            reason = "enabled";
            return true;
        }

        private bool IsDeckInjectionBlocked(IReadOnlyCollection<CardInstance> orderedCards)
        {
            if (_isInjectionBlockedByExternalState != null && _isInjectionBlockedByExternalState())
            {
                return true;
            }

            if (orderedCards == null)
            {
                return false;
            }

            foreach (var card in orderedCards)
            {
                if (card == null)
                {
                    continue;
                }

                if (!_content.ResolveCardLike(card.defId, out var definition))
                {
                    continue;
                }

                if (IsMatchingBlockingSignal(definition))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMatchingBlockingSignal(CardLikeDefinition definition)
        {
            if (definition == null)
            {
                return false;
            }

            foreach (var key in BlockingSignalKeys)
            {
                if (string.Equals(definition.id, key, StringComparison.Ordinal))
                {
                    return true;
                }

                var tags = definition.tags;
                if (tags == null)
                {
                    continue;
                }

                for (var index = 0; index < tags.Count; index += 1)
                {
                    if (string.Equals(tags[index], key, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private HashSet<string> BuildTableTagSet(
            IReadOnlyCollection<CardInstance> tableCards = null,
            HashSet<string> reuseBuffer = null)
        {
            var tagSet = reuseBuffer ?? new HashSet<string>(StringComparer.Ordinal);
            tagSet.Clear();

            var cards = tableCards ?? (_tableCardsProvider?.Invoke() ?? _table.AllCards);
            if (cards == null || cards.Count == 0)
            {
                return tagSet;
            }

            foreach (var card in cards)
            {
                if (card == null)
                {
                    continue;
                }

                if (!_content.ResolveCardLike(card.defId, out var definition))
                {
                    continue;
                }

                var tags = definition.tags;
                if (tags == null)
                {
                    continue;
                }

                for (var index = 0; index < tags.Count; index += 1)
                {
                    var tag = tags[index];
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        tagSet.Add(tag);
                    }
                }
            }

            return tagSet;
        }

        private float GetDrawIntervalSec(DeckDefinition definition)
        {
            if (definition == null)
            {
                return 1f;
            }

            return Mathf.Max(0.1f, Mathf.Max(definition.drawEverySec, definition.cooldownSec));
        }

        private Vector2 RandomInBounds()
        {
            var x = NextFloatInRange(_spawnBounds.xMin, _spawnBounds.xMax);
            var y = NextFloatInRange(_spawnBounds.yMin, _spawnBounds.yMax);
            return new Vector2(x, y);
        }

        private float GetDeckWeightMultiplier(string deckId)
        {
            if (string.IsNullOrWhiteSpace(deckId))
            {
                return 1f;
            }

            if (_deckWeightMultipliers.TryGetValue(deckId, out var value))
            {
                return Mathf.Max(0f, value);
            }

            return 1f;
        }

        private DeckSave CreateDeckSave(DeckRuntime runtime)
        {
            return new DeckSave
            {
                version = 1,
                deckId = runtime.definition != null ? runtime.definition.id : string.Empty,
                countdownSec = Mathf.Max(0f, runtime.countdown),
                drawnCount = Mathf.Max(0, runtime.drawnCount),
                remainingPool = BuildPoolKeysFromRuntime(runtime)
            };
        }

        private void ApplyRuntimeSave(DeckRuntime runtime, DeckSave save)
        {
            if (runtime == null || runtime.definition == null || save == null)
            {
                return;
            }

            runtime.countdown = Mathf.Max(0f, save.countdownSec);
            runtime.drawnCount = Mathf.Max(0, save.drawnCount);
            runtime.entryPool = RestorePoolFromKeys(runtime.definition, save.remainingPool);
            runtime.statusReason = "loaded";
        }

        private DeckSave NormalizeDeckSaveForDefinition(DeckDefinition definition, DeckSave save)
        {
            return new DeckSave
            {
                version = save != null && save.version > 0 ? save.version : 1,
                deckId = definition != null ? definition.id : string.Empty,
                countdownSec = Mathf.Max(0f, save != null ? save.countdownSec : GetDrawIntervalSec(definition)),
                drawnCount = Mathf.Max(0, save != null ? save.drawnCount : 0),
                remainingPool = BuildNormalizedPoolKeys(definition, save != null ? save.remainingPool : null)
            };
        }

        private DeckSave BuildDefaultDeckSave(DeckDefinition definition)
        {
            return new DeckSave
            {
                version = 1,
                deckId = definition != null ? definition.id : string.Empty,
                countdownSec = GetDrawIntervalSec(definition),
                drawnCount = 0,
                remainingPool = BuildFullPoolKeys(definition)
            };
        }

        private static DeckSave CloneDeckSave(DeckSave source)
        {
            if (source == null)
            {
                return new DeckSave();
            }

            return new DeckSave
            {
                version = source.version > 0 ? source.version : 1,
                deckId = source.deckId ?? string.Empty,
                countdownSec = Mathf.Max(0f, source.countdownSec),
                drawnCount = Mathf.Max(0, source.drawnCount),
                remainingPool = source.remainingPool != null
                    ? new List<string>(source.remainingPool)
                    : new List<string>()
            };
        }

        private List<string> BuildPoolKeysFromRuntime(DeckRuntime runtime)
        {
            var keys = new List<string>();
            if (runtime == null || runtime.definition == null || runtime.entryPool == null)
            {
                return keys;
            }

            var sourceEntries = runtime.definition.entries ?? new List<DeckEntry>();
            var used = new HashSet<int>();
            foreach (var entry in runtime.entryPool)
            {
                if (entry == null)
                {
                    continue;
                }

                if (TryFindMatchingIndex(sourceEntries, entry, used, out var index))
                {
                    used.Add(index);
                    keys.Add(BuildEntryKey(index));
                    continue;
                }

                if (TryFindCardIdIndex(sourceEntries, entry.cardId, used, out var fallbackIndex))
                {
                    used.Add(fallbackIndex);
                    keys.Add(BuildEntryKey(fallbackIndex));
                    continue;
                }

                keys.Add(BuildCardFallbackKey(entry.cardId));
            }

            return keys;
        }

        private List<DeckEntry> RestorePoolFromKeys(DeckDefinition definition, IReadOnlyList<string> keys)
        {
            if (definition == null)
            {
                return new List<DeckEntry>();
            }

            if (keys == null)
            {
                return CloneEntries(definition.entries);
            }

            var sourceEntries = definition.entries ?? new List<DeckEntry>();
            var restored = new List<DeckEntry>();
            var used = new HashSet<int>();
            foreach (var key in keys)
            {
                if (TryParseEntryKey(key, out var index)
                    && index >= 0
                    && index < sourceEntries.Count
                    && !used.Contains(index))
                {
                    var sourceEntry = sourceEntries[index];
                    if (sourceEntry != null)
                    {
                        restored.Add(CloneEntry(sourceEntry));
                        used.Add(index);
                    }

                    continue;
                }

                if (TryParseCardFallbackKey(key, out var cardId)
                    && TryFindCardIdIndex(sourceEntries, cardId, used, out var fallbackIndex))
                {
                    var sourceEntry = sourceEntries[fallbackIndex];
                    if (sourceEntry != null)
                    {
                        restored.Add(CloneEntry(sourceEntry));
                        used.Add(fallbackIndex);
                    }
                }
            }

            return restored;
        }

        private List<string> BuildNormalizedPoolKeys(DeckDefinition definition, IReadOnlyList<string> keys)
        {
            if (definition == null)
            {
                return new List<string>();
            }

            if (keys == null)
            {
                return BuildFullPoolKeys(definition);
            }

            var sourceEntries = definition.entries ?? new List<DeckEntry>();
            var normalized = new List<string>();
            var used = new HashSet<int>();
            foreach (var key in keys)
            {
                if (TryParseEntryKey(key, out var index)
                    && index >= 0
                    && index < sourceEntries.Count
                    && !used.Contains(index)
                    && sourceEntries[index] != null)
                {
                    used.Add(index);
                    normalized.Add(BuildEntryKey(index));
                    continue;
                }

                if (TryParseCardFallbackKey(key, out var cardId)
                    && TryFindCardIdIndex(sourceEntries, cardId, used, out var fallbackIndex))
                {
                    used.Add(fallbackIndex);
                    normalized.Add(BuildEntryKey(fallbackIndex));
                }
            }

            return normalized;
        }

        private static bool TryFindMatchingIndex(
            IReadOnlyList<DeckEntry> sourceEntries,
            DeckEntry target,
            ISet<int> used,
            out int index)
        {
            for (index = 0; index < sourceEntries.Count; index += 1)
            {
                if (used.Contains(index))
                {
                    continue;
                }

                var source = sourceEntries[index];
                if (source == null || !EntryEquals(source, target))
                {
                    continue;
                }

                return true;
            }

            index = -1;
            return false;
        }

        private static bool TryFindCardIdIndex(
            IReadOnlyList<DeckEntry> sourceEntries,
            string cardId,
            ISet<int> used,
            out int index)
        {
            for (index = 0; index < sourceEntries.Count; index += 1)
            {
                if (used.Contains(index))
                {
                    continue;
                }

                var source = sourceEntries[index];
                if (source == null || !string.Equals(source.cardId, cardId, StringComparison.Ordinal))
                {
                    continue;
                }

                return true;
            }

            index = -1;
            return false;
        }

        private static bool EntryEquals(DeckEntry left, DeckEntry right)
        {
            return left != null
                   && right != null
                   && string.Equals(left.cardId, right.cardId, StringComparison.Ordinal)
                   && left.weight == right.weight
                   && left.min == right.min
                   && left.max == right.max
                   && left.removeOnDraw == right.removeOnDraw;
        }

        private static string BuildEntryKey(int index)
        {
            return $"entry:{index}";
        }

        private static bool TryParseEntryKey(string key, out int index)
        {
            index = -1;
            if (string.IsNullOrWhiteSpace(key) || !key.StartsWith("entry:", StringComparison.Ordinal))
            {
                return false;
            }

            return int.TryParse(key.Substring("entry:".Length), out index);
        }

        private static string BuildCardFallbackKey(string cardId)
        {
            return $"card:{cardId ?? string.Empty}";
        }

        private static bool TryParseCardFallbackKey(string key, out string cardId)
        {
            cardId = string.Empty;
            if (string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            if (key.StartsWith("card:", StringComparison.Ordinal))
            {
                cardId = key.Substring("card:".Length);
                return !string.IsNullOrWhiteSpace(cardId);
            }

            cardId = key;
            return !string.IsNullOrWhiteSpace(cardId);
        }

        private static List<string> BuildFullPoolKeys(DeckDefinition definition)
        {
            var keys = new List<string>();
            var entries = definition != null ? definition.entries : null;
            if (entries == null)
            {
                return keys;
            }

            for (var index = 0; index < entries.Count; index += 1)
            {
                if (entries[index] == null)
                {
                    continue;
                }

                keys.Add(BuildEntryKey(index));
            }

            return keys;
        }

        private static bool IsSeasonDeck(DeckDefinition definition)
        {
            if (definition == null)
            {
                return false;
            }

            var deckType = string.IsNullOrWhiteSpace(definition.type)
                ? "cards"
                : definition.type.Trim().ToLowerInvariant();
            return deckType.Equals("seasons", StringComparison.Ordinal);
        }

        private static List<DeckEntry> CloneEntries(IReadOnlyList<DeckEntry> source)
        {
            var cloned = new List<DeckEntry>();
            if (source == null)
            {
                return cloned;
            }

            foreach (var entry in source)
            {
                if (entry == null)
                {
                    continue;
                }

                cloned.Add(CloneEntry(entry));
            }

            return cloned;
        }

        private static DeckEntry CloneEntry(DeckEntry entry)
        {
            if (entry == null)
            {
                return null;
            }

            return new DeckEntry
            {
                cardId = entry.cardId,
                weight = entry.weight,
                min = entry.min,
                max = entry.max,
                removeOnDraw = entry.removeOnDraw
            };
        }

        private int PickWeightedCandidatePosition(IReadOnlyList<DeckEntry> entries, IReadOnlyList<int> candidateIndexes)
        {
            if (entries == null || candidateIndexes == null || candidateIndexes.Count == 0)
            {
                return -1;
            }

            var totalWeight = 0;
            for (var position = 0; position < candidateIndexes.Count; position += 1)
            {
                var entry = entries[candidateIndexes[position]];
                if (entry == null || entry.weight <= 0)
                {
                    continue;
                }

                totalWeight += entry.weight;
            }

            if (totalWeight <= 0)
            {
                return 0;
            }

            var roll = _rng.NextInt(0, totalWeight);
            var cursor = 0;
            for (var position = 0; position < candidateIndexes.Count; position += 1)
            {
                var entry = entries[candidateIndexes[position]];
                if (entry == null || entry.weight <= 0)
                {
                    continue;
                }

                cursor += entry.weight;
                if (roll < cursor)
                {
                    return position;
                }
            }

            return candidateIndexes.Count - 1;
        }

        private float NextFloatInRange(float minInclusive, float maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }

            return minInclusive + _rng.NextFloat() * (maxExclusive - minInclusive);
        }
    }
}
