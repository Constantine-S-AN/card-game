using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class InduceThrottleState
    {
        private readonly Dictionary<string, int> _globalCountsByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _cooldownUntilByKey = new(StringComparer.Ordinal);

        public bool TryConsume(
            RecipeInduceDefinition induceDefinition,
            string sourceRecipeId,
            string targetRecipeId,
            int induceIndex,
            string sourceInstanceId,
            string sourceSituationId,
            float currentSimTimeSec)
        {
            if (induceDefinition == null)
            {
                return true;
            }

            var normalizedSourceRecipeId = NormalizeKeyPart(sourceRecipeId);
            var normalizedTargetRecipeId = NormalizeKeyPart(targetRecipeId);
            var normalizedIndex = induceIndex;
            var globalCapPerRun = Mathf.Max(0, induceDefinition.globalCapPerRun);
            var cooldownSec = Mathf.Max(0f, induceDefinition.cooldownSec);
            if (globalCapPerRun <= 0 && cooldownSec <= 0f)
            {
                return true;
            }

            var sourceScope = BuildSourceScope(sourceInstanceId, sourceSituationId);
            var globalKey = BuildGlobalKey(normalizedSourceRecipeId, normalizedTargetRecipeId, normalizedIndex);
            var cooldownKey = BuildCooldownKey(sourceScope, normalizedSourceRecipeId, normalizedTargetRecipeId, normalizedIndex);

            if (globalCapPerRun > 0)
            {
                _globalCountsByKey.TryGetValue(globalKey, out var currentCount);
                if (currentCount >= globalCapPerRun)
                {
                    return false;
                }
            }

            if (cooldownSec > 0f
                && _cooldownUntilByKey.TryGetValue(cooldownKey, out var cooldownUntil)
                && currentSimTimeSec < cooldownUntil)
            {
                return false;
            }

            if (globalCapPerRun > 0)
            {
                _globalCountsByKey.TryGetValue(globalKey, out var currentCount);
                _globalCountsByKey[globalKey] = currentCount + 1;
            }

            if (cooldownSec > 0f)
            {
                _cooldownUntilByKey[cooldownKey] = Mathf.Max(0f, currentSimTimeSec) + cooldownSec;
            }

            return true;
        }

        public void Clear()
        {
            _globalCountsByKey.Clear();
            _cooldownUntilByKey.Clear();
        }

        public void ImportState(
            IReadOnlyDictionary<string, int> globalCountsByKey,
            IReadOnlyDictionary<string, float> cooldownUntilByKey)
        {
            _globalCountsByKey.Clear();
            _cooldownUntilByKey.Clear();

            if (globalCountsByKey != null)
            {
                foreach (var pair in globalCountsByKey.OrderBy(item => item.Key, StringComparer.Ordinal))
                {
                    var key = NormalizeKeyPart(pair.Key);
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    var value = Mathf.Max(0, pair.Value);
                    if (value > 0)
                    {
                        _globalCountsByKey[key] = value;
                    }
                }
            }

            if (cooldownUntilByKey != null)
            {
                foreach (var pair in cooldownUntilByKey.OrderBy(item => item.Key, StringComparer.Ordinal))
                {
                    var key = NormalizeKeyPart(pair.Key);
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    var value = Mathf.Max(0f, pair.Value);
                    if (value > 0f)
                    {
                        _cooldownUntilByKey[key] = value;
                    }
                }
            }
        }

        public Dictionary<string, int> ExportGlobalCountsByKey()
        {
            return _globalCountsByKey
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        }

        public Dictionary<string, float> ExportCooldownUntilByKey()
        {
            return _cooldownUntilByKey
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        }

        public static string BuildGlobalKey(string sourceRecipeId, string targetRecipeId, int induceIndex)
        {
            return $"recipeInduce:{NormalizeKeyPart(sourceRecipeId)}:{NormalizeKeyPart(targetRecipeId)}:index:{induceIndex}";
        }

        public static string BuildCooldownKey(
            string sourceScope,
            string sourceRecipeId,
            string targetRecipeId,
            int induceIndex)
        {
            return
                $"source:{NormalizeKeyPart(sourceScope)}:recipeInduce:{NormalizeKeyPart(sourceRecipeId)}:{NormalizeKeyPart(targetRecipeId)}:index:{induceIndex}";
        }

        private static string BuildSourceScope(string sourceInstanceId, string sourceSituationId)
        {
            var normalizedSourceInstanceId = NormalizeKeyPart(sourceInstanceId);
            if (normalizedSourceInstanceId.Length > 0)
            {
                return normalizedSourceInstanceId;
            }

            var normalizedSituationId = NormalizeKeyPart(sourceSituationId);
            if (normalizedSituationId.Length > 0)
            {
                return $"situation:{normalizedSituationId}";
            }

            return "situation:none";
        }

        private static string NormalizeKeyPart(string value)
        {
            return value != null ? value.Trim() : string.Empty;
        }
    }
}
