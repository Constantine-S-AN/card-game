using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class InfluenceMergeSystem
    {
        private const string MergeSourceType = "influence_merge";

        private readonly ContentDatabase _content;
        private readonly TableSystem _table;
        private readonly EventBus _eventBus;
        private readonly float _scanIntervalSec;
        private readonly int _maxMergeOperationsPerTick;

        private float _scanCountdownSec;

        private sealed class MergeBucket
        {
            public string group = string.Empty;
            public int tier;
            public string sourceId = string.Empty;
            public string combineTo = string.Empty;
            public int combineCount;
            public readonly List<CardInstance> cards = new();
            public int totalCount;
        }

        public InfluenceMergeSystem(
            ContentDatabase content,
            TableSystem table,
            EventBus eventBus,
            float scanIntervalSec = 0.25f,
            int maxMergeOperationsPerTick = 8)
        {
            _content = content;
            _table = table;
            _eventBus = eventBus;
            _scanIntervalSec = Mathf.Max(0.05f, scanIntervalSec);
            _maxMergeOperationsPerTick = Mathf.Max(1, maxMergeOperationsPerTick);
            _scanCountdownSec = _scanIntervalSec;
        }

        public void Update(float deltaTime)
        {
            if (_content == null || _table == null)
            {
                return;
            }

            _scanCountdownSec -= Mathf.Max(0f, deltaTime);
            if (_scanCountdownSec > 0f)
            {
                return;
            }

            _scanCountdownSec += _scanIntervalSec;
            ProcessMergeTick();
        }

        public float CreateSaveState()
        {
            return Mathf.Clamp(_scanCountdownSec, 0f, _scanIntervalSec);
        }

        public void ApplySaveState(float scanCountdownSec)
        {
            if (scanCountdownSec < 0f)
            {
                _scanCountdownSec = _scanIntervalSec;
                return;
            }

            _scanCountdownSec = Mathf.Clamp(scanCountdownSec, 0f, _scanIntervalSec);
        }

        private void ProcessMergeTick()
        {
            for (var operation = 0; operation < _maxMergeOperationsPerTick; operation += 1)
            {
                if (!TryMergeOnce())
                {
                    break;
                }
            }
        }

        private bool TryMergeOnce()
        {
            var buckets = BuildBuckets();
            if (buckets.Count == 0)
            {
                return false;
            }

            foreach (var bucket in buckets)
            {
                if (bucket.combineCount < 2
                    || bucket.totalCount < bucket.combineCount
                    || string.IsNullOrWhiteSpace(bucket.combineTo)
                    || string.Equals(bucket.sourceId, bucket.combineTo, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!_content.ResolveCardLike(bucket.combineTo, out _))
                {
                    continue;
                }

                if (!TryConsumeBucketCount(bucket, bucket.combineCount, out var spawnPosition))
                {
                    continue;
                }

                var spawned = _table.SpawnCard(
                    bucket.combineTo,
                    spawnPosition,
                    stackCount: 1,
                    sourceType: MergeSourceType,
                    sourceId: bucket.group);
                if (spawned == null)
                {
                    return false;
                }

                _eventBus?.Publish(
                    GameEventType.CardSpawned,
                    $"{bucket.sourceId} merged into {bucket.combineTo}.",
                    record =>
                    {
                        record.cardDefId = bucket.combineTo;
                        record.cardInstanceId = spawned.instanceId;
                    });

                return true;
            }

            return false;
        }

        private List<MergeBucket> BuildBuckets()
        {
            var byKey = new Dictionary<string, MergeBucket>(StringComparer.Ordinal);
            foreach (var card in _table.AllCards)
            {
                if (card == null || card.stackCount <= 0)
                {
                    continue;
                }

                if (!string.Equals(card.state, CardRuntimeState.Idle, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(card.sourceType, "time_passes", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!_content.TryGetInfluence(card.defId, out var tierDefinition))
                {
                    continue;
                }

                if (!_content.TryGetInfluenceGroup(card.defId, out var group)
                    || string.IsNullOrWhiteSpace(group))
                {
                    continue;
                }

                var combineTo = tierDefinition.combineTo ?? string.Empty;
                var combineCount = Mathf.Max(0, tierDefinition.combineCount);
                if (combineCount < 2 || string.IsNullOrWhiteSpace(combineTo))
                {
                    continue;
                }

                var key = $"{group}:{tierDefinition.tier}";
                if (!byKey.TryGetValue(key, out var bucket))
                {
                    bucket = new MergeBucket
                    {
                        group = group,
                        tier = tierDefinition.tier,
                        sourceId = tierDefinition.id,
                        combineTo = combineTo,
                        combineCount = combineCount
                    };
                    byKey[key] = bucket;
                }

                bucket.cards.Add(card);
                bucket.totalCount += card.stackCount;
            }

            return byKey.Values
                .OrderBy(item => item.group, StringComparer.Ordinal)
                .ThenBy(item => item.tier)
                .ToList();
        }

        private bool TryConsumeBucketCount(MergeBucket bucket, int count, out Vector2 spawnPosition)
        {
            spawnPosition = Vector2.zero;
            if (bucket == null || count <= 0)
            {
                return false;
            }

            var remaining = count;
            var weightedPosition = Vector2.zero;
            var weightedCount = 0;

            var orderedCards = bucket.cards
                .Where(card => card != null && card.stackCount > 0)
                .OrderByDescending(card => card.stackCount)
                .ThenBy(card => card.instanceId, StringComparer.Ordinal)
                .ToList();

            foreach (var card in orderedCards)
            {
                if (remaining <= 0)
                {
                    break;
                }

                if (!_table.TryGetCard(card.instanceId, out var liveCard) || liveCard.stackCount <= 0)
                {
                    continue;
                }

                var consumeAmount = Mathf.Min(remaining, liveCard.stackCount);
                if (consumeAmount <= 0)
                {
                    continue;
                }

                remaining -= consumeAmount;
                weightedPosition += liveCard.position * consumeAmount;
                weightedCount += consumeAmount;

                var left = liveCard.stackCount - consumeAmount;
                if (left <= 0)
                {
                    _table.DestroyCard(liveCard.instanceId);
                }
                else
                {
                    _table.SetStackCount(liveCard.instanceId, left);
                }
            }

            if (remaining > 0)
            {
                return false;
            }

            if (weightedCount > 0)
            {
                spawnPosition = weightedPosition / weightedCount;
            }

            return true;
        }
    }
}
