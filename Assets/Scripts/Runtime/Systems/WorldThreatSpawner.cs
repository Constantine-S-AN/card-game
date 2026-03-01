using System;
using System.Collections.Generic;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class WorldThreatSpawner
    {
        private readonly ContentDatabase _content;
        private readonly TableSystem _table;
        private readonly EventBus _eventBus;
        private readonly Func<string, bool> _isSituationRunning;
        private readonly Func<string, bool> _tryStartSituation;
        private readonly Func<bool> _hasLossFlag;
        private readonly Func<Vector2> _spawnPosition;
        private readonly Func<string, Vector2, string, string, CardInstance> _spawnCard;
        private readonly HashSet<string> _tableTagsBuffer = new(StringComparer.Ordinal);

        public WorldThreatSpawner(
            ContentDatabase content,
            TableSystem table,
            EventBus eventBus,
            Func<string, bool> isSituationRunning,
            Func<string, bool> tryStartSituation,
            Func<bool> hasLossFlag,
            Func<Vector2> spawnPosition,
            Func<string, Vector2, string, string, CardInstance> spawnCard)
        {
            _content = content;
            _table = table;
            _eventBus = eventBus;
            _isSituationRunning = isSituationRunning;
            _tryStartSituation = tryStartSituation;
            _hasLossFlag = hasLossFlag;
            _spawnPosition = spawnPosition;
            _spawnCard = spawnCard;
        }

        public void Update(float deltaTime)
        {
            if (_content == null || _table == null)
            {
                return;
            }

            if (_hasLossFlag != null && _hasLossFlag.Invoke())
            {
                return;
            }

            var tagsOnTable = CollectTagsOnTable();
            foreach (var threat in _content.GetThreats())
            {
                if (threat == null
                    || string.IsNullOrWhiteSpace(threat.situationId)
                    || string.IsNullOrWhiteSpace(threat.spawnCardId))
                {
                    continue;
                }

                if (!HasAnyTag(tagsOnTable, threat.triggerIfAnyTagsOnTable))
                {
                    continue;
                }

                if (HasAnyTag(tagsOnTable, threat.activeIfAnyTagsOnTable))
                {
                    continue;
                }

                if (_isSituationRunning != null && _isSituationRunning.Invoke(threat.situationId))
                {
                    continue;
                }

                if (_tryStartSituation == null || !_tryStartSituation.Invoke(threat.situationId))
                {
                    continue;
                }

                SpawnThreatCard(threat);
                var label = string.IsNullOrWhiteSpace(threat.label) ? threat.id : threat.label;
                _eventBus?.Publish(
                    GameEventType.StationStarted,
                    $"{label} threat has emerged.",
                    record =>
                    {
                        record.recipeId = threat.situationId;
                    });

                return;
            }
        }

        private HashSet<string> CollectTagsOnTable()
        {
            _tableTagsBuffer.Clear();
            foreach (var card in _table.AllCards)
            {
                if (card == null || !_content.ResolveCardLike(card.defId, out var definition))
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
                        _tableTagsBuffer.Add(tag);
                    }
                }
            }

            return _tableTagsBuffer;
        }

        private static bool HasAnyTag(HashSet<string> tagsOnTable, IReadOnlyList<string> tags)
        {
            if (tagsOnTable == null || tags == null || tags.Count == 0)
            {
                return false;
            }

            foreach (var tag in tags)
            {
                if (!string.IsNullOrWhiteSpace(tag) && tagsOnTable.Contains(tag))
                {
                    return true;
                }
            }

            return false;
        }

        private void SpawnThreatCard(ThreatDefinition threat)
        {
            if (_spawnCard == null)
            {
                return;
            }

            if (_content.ResolveCardLike(threat.spawnCardId, out _))
            {
                var position = _spawnPosition != null ? _spawnPosition.Invoke() : Vector2.zero;
                _spawnCard(threat.spawnCardId, position, "threat", threat.situationId);
            }
        }
    }
}
