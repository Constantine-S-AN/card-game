using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public static class PendingEventTypes
    {
        public const string RunRecipe = "RunRecipe";
    }

    public sealed class PendingEventQueue
    {
        private readonly List<PendingEvent> _pendingEvents = new();
        private readonly HashSet<string> _pendingKeys = new(StringComparer.Ordinal);
        private readonly HashSet<string> _executedKeys = new(StringComparer.Ordinal);

        public bool Enqueue(PendingEvent pendingEvent)
        {
            if (!TryNormalizePendingEvent(pendingEvent, out var normalized))
            {
                return false;
            }

            if (_pendingKeys.Contains(normalized.key) || _executedKeys.Contains(normalized.key))
            {
                return false;
            }

            _pendingEvents.Add(normalized);
            _pendingKeys.Add(normalized.key);
            return true;
        }

        public int Drain(int currentTick, Func<PendingEvent, bool> executor)
        {
            if (executor == null)
            {
                return 0;
            }

            var normalizedCurrentTick = Mathf.Max(0, currentTick);
            var dueEvents = _pendingEvents
                .Where(item => item != null && item.dueTick <= normalizedCurrentTick)
                .OrderBy(item => item.dueTick)
                .ThenBy(item => item.key, StringComparer.Ordinal)
                .ThenBy(item => item.type, StringComparer.Ordinal)
                .ToList();

            var processedCount = 0;
            foreach (var pendingEvent in dueEvents)
            {
                if (pendingEvent == null || string.IsNullOrWhiteSpace(pendingEvent.key))
                {
                    continue;
                }

                var executed = false;
                try
                {
                    executed = executor(ClonePendingEvent(pendingEvent));
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    executed = false;
                }

                if (!executed)
                {
                    continue;
                }

                _pendingEvents.RemoveAll(item => item != null && item.key.Equals(pendingEvent.key, StringComparison.Ordinal));
                _pendingKeys.Remove(pendingEvent.key);
                _executedKeys.Add(pendingEvent.key);
                processedCount += 1;
            }

            return processedCount;
        }

        public List<PendingEvent> ExportPendingEvents()
        {
            return _pendingEvents
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.key))
                .OrderBy(item => item.dueTick)
                .ThenBy(item => item.key, StringComparer.Ordinal)
                .ThenBy(item => item.type, StringComparer.Ordinal)
                .Select(ClonePendingEvent)
                .ToList();
        }

        public List<string> ExportExecutedKeys()
        {
            return _executedKeys
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .OrderBy(item => item, StringComparer.Ordinal)
                .ToList();
        }

        public void ImportState(IEnumerable<PendingEvent> pendingEvents, IEnumerable<string> executedKeys)
        {
            _pendingEvents.Clear();
            _pendingKeys.Clear();
            _executedKeys.Clear();

            foreach (var executedKey in executedKeys ?? Array.Empty<string>())
            {
                var normalizedKey = NormalizeKey(executedKey);
                if (normalizedKey.Length > 0)
                {
                    _executedKeys.Add(normalizedKey);
                }
            }

            foreach (var pendingEvent in pendingEvents ?? Array.Empty<PendingEvent>())
            {
                if (!TryNormalizePendingEvent(pendingEvent, out var normalized))
                {
                    continue;
                }

                if (_executedKeys.Contains(normalized.key) || _pendingKeys.Contains(normalized.key))
                {
                    continue;
                }

                _pendingEvents.Add(normalized);
                _pendingKeys.Add(normalized.key);
            }
        }

        private static bool TryNormalizePendingEvent(PendingEvent source, out PendingEvent normalized)
        {
            normalized = null;
            if (source == null)
            {
                return false;
            }

            var normalizedKey = NormalizeKey(source.key);
            if (normalizedKey.Length == 0)
            {
                return false;
            }

            var normalizedType = source.type != null ? source.type.Trim() : string.Empty;
            if (normalizedType.Length == 0)
            {
                return false;
            }

            normalized = new PendingEvent
            {
                key = normalizedKey,
                dueTick = Mathf.Max(0, source.dueTick),
                type = normalizedType,
                recipeId = source.recipeId != null ? source.recipeId.Trim() : string.Empty,
                sourceRecipeId = source.sourceRecipeId != null ? source.sourceRecipeId.Trim() : string.Empty,
                stationId = source.stationId != null ? source.stationId.Trim() : string.Empty,
                verbId = source.verbId != null ? source.verbId.Trim() : string.Empty,
                situationId = source.situationId != null ? source.situationId.Trim() : string.Empty,
                stageKey = source.stageKey != null ? source.stageKey.Trim() : string.Empty
            };

            return true;
        }

        private static string NormalizeKey(string key)
        {
            return key != null ? key.Trim() : string.Empty;
        }

        private static PendingEvent ClonePendingEvent(PendingEvent source)
        {
            return new PendingEvent
            {
                key = source.key ?? string.Empty,
                dueTick = source.dueTick,
                type = source.type ?? string.Empty,
                recipeId = source.recipeId ?? string.Empty,
                sourceRecipeId = source.sourceRecipeId ?? string.Empty,
                stationId = source.stationId ?? string.Empty,
                verbId = source.verbId ?? string.Empty,
                situationId = source.situationId ?? string.Empty,
                stageKey = source.stageKey ?? string.Empty
            };
        }
    }
}
