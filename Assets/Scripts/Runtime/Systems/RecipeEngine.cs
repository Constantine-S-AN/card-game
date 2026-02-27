using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public sealed class RecipeInputSlot
    {
        public string slotId = string.Empty;
        public CardInstance card;
    }

    public sealed class RecipeResult
    {
        public sealed class SpawnEntry
        {
            public string defId = string.Empty;
            public int count;
            public string spawnAt = "stationOutput";
        }

        public sealed class DeltaEntry
        {
            public string instanceId = string.Empty;
            public Dictionary<string, int> delta = new(StringComparer.Ordinal);
        }

        public sealed class TransformEntry
        {
            public string instanceId = string.Empty;
            public string toId = string.Empty;
            public bool clearOverrides = true;
        }

        public sealed class InducedRecipeEntry
        {
            public string recipeId = string.Empty;
            public string sourceInstanceId = string.Empty;
            public int induceIndex = -1;
        }

        public string message = string.Empty;
        public string matchedRecipeId = string.Empty;
        public List<string> consumedInstanceIds = new();
        public List<string> returnedInstanceIds = new();
        public List<SpawnEntry> spawned = new();
        public List<DeltaEntry> mutationsApplied = new();
        public List<DeltaEntry> xtriggerDeltasApplied = new();
        public List<TransformEntry> xtriggerTransforms = new();
        public List<InducedRecipeEntry> inducedRecipes = new();
        public List<string> inducedRecipeIds = new();
        public List<string> pipelineSteps = new();
    }

        public sealed class RecipePreviewResult
        {
            public sealed class OutputPrediction
            {
                public string defId = string.Empty;
                public int minCount = 1;
                public int maxCount = 1;
                public int weight = 1;
                public string spawnAt = "stationOutput";
            }

        public bool hasMatch;
        public string bestMatchRecipeId = string.Empty;
        public string message = string.Empty;
        public float challengeSuccessRate = 1f;
        public List<OutputPrediction> predictedOutputs = new();
        public List<string> hints = new();
    }

    public sealed class RecipeEngine
    {
        private static readonly IReadOnlyDictionary<string, int> EmptyGlobalAspects =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly ContentDatabase _content;
        private readonly Func<string, bool> _isRecipeEnabled;
        private readonly SeededRng _rng;

        public RecipeEngine(ContentDatabase content, Func<string, bool> isRecipeEnabled)
            : this(content, isRecipeEnabled, null)
        {
        }

        public RecipeEngine(ContentDatabase content, Func<string, bool> isRecipeEnabled, SeededRng rng)
        {
            _content = content;
            _isRecipeEnabled = isRecipeEnabled;
            _rng = rng ?? new SeededRng();
        }

        public RecipeResult Resolve(
            string verbId,
            IReadOnlyList<CardInstance> slotCards,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            var syntheticSlots = new List<RecipeInputSlot>();
            for (var index = 0; index < slotCards.Count; index += 1)
            {
                syntheticSlots.Add(new RecipeInputSlot
                {
                    slotId = $"slot_{index}",
                    card = slotCards[index]
                });
            }

            return Resolve(verbId, syntheticSlots, globalAspects);
        }

        public RecipeResult Resolve(
            string verbId,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            var normalizedInputs = NormalizeSlots(slotInputs);
            var match = FindBestMatch(verbId, normalizedInputs, globalAspects);
            if (match == null)
            {
                var result = new RecipeResult();
                result.message = "No recipe matched.";
                result.returnedInstanceIds = normalizedInputs
                    .Where(slot => slot.card != null)
                    .Select(slot => slot.card.instanceId)
                    .ToList();
                return result;
            }

            return ResolveMatchedRecipe(match, normalizedInputs);
        }

        public RecipeResult ResolveRecipeById(string recipeId, IReadOnlyList<RecipeInputSlot> slotInputs)
        {
            var normalizedInputs = NormalizeSlots(slotInputs);
            if (!_content.TryGetRecipe(recipeId ?? string.Empty, out var recipe) || recipe == null)
            {
                var fallback = new RecipeResult
                {
                    message = $"Recipe '{recipeId}' not found."
                };
                fallback.returnedInstanceIds = normalizedInputs
                    .Where(slot => slot.card != null)
                    .Select(slot => slot.card.instanceId)
                    .ToList();
                return fallback;
            }

            return ResolveMatchedRecipe(recipe, normalizedInputs);
        }

        public string FindBestRecipeId(
            string verbId,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            var normalizedInputs = NormalizeSlots(slotInputs);
            var match = FindBestMatch(verbId, normalizedInputs, globalAspects);
            return match != null ? match.id ?? string.Empty : string.Empty;
        }

        public bool MatchesRecipeById(
            string recipeId,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            if (string.IsNullOrWhiteSpace(recipeId))
            {
                return false;
            }

            if (!_content.TryGetRecipe(recipeId, out var recipe) || recipe == null)
            {
                return false;
            }

            return MatchesRecipeConstraints(recipe, slotInputs, globalAspects);
        }

        public bool MatchesAlt(
            RecipeAltDefinition alt,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            if (alt == null)
            {
                return false;
            }

            var constraints = new RecipeDefinition
            {
                requiresTagsAll = alt.requiresTagsAll != null
                    ? new List<string>(alt.requiresTagsAll)
                    : new List<string>(),
                requiresAnyTags = alt.requiresAnyTags != null
                    ? new List<string>(alt.requiresAnyTags)
                    : new List<string>(),
                requiresAnyIds = alt.requiresAnyIds != null
                    ? new List<string>(alt.requiresAnyIds)
                    : new List<string>(),
                forbidsTagsAny = alt.forbidsTagsAny != null
                    ? new List<string>(alt.forbidsTagsAny)
                    : new List<string>(),
                minAspects = alt.minAspects != null
                    ? new Dictionary<string, int>(alt.minAspects, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal),
                minTotalAspects = alt.minTotalAspects != null
                    ? new Dictionary<string, int>(alt.minTotalAspects, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal),
                perSlotMinAspects = alt.perSlotMinAspects != null
                    ? ClonePerSlotAspects(alt.perSlotMinAspects)
                    : new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal),
                perSlotRequiredTagsAny = alt.perSlotRequiredTagsAny != null
                    ? ClonePerSlotTags(alt.perSlotRequiredTagsAny)
                    : new Dictionary<string, List<string>>(StringComparer.Ordinal)
            };

            return MatchesRecipeConstraints(constraints, slotInputs, globalAspects);
        }

        public RecipePreviewResult Preview(
            string verbId,
            IReadOnlyList<CardInstance> slotCards,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            var syntheticSlots = new List<RecipeInputSlot>();
            for (var index = 0; index < slotCards.Count; index += 1)
            {
                syntheticSlots.Add(new RecipeInputSlot
                {
                    slotId = $"slot_{index}",
                    card = slotCards[index]
                });
            }

            return Preview(verbId, syntheticSlots, globalAspects);
        }

        public RecipePreviewResult Preview(
            string verbId,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            var normalizedInputs = NormalizeSlots(slotInputs);
            var preview = new RecipePreviewResult();
            var match = FindBestMatch(verbId, normalizedInputs, globalAspects);
            if (match == null)
            {
                preview.hasMatch = false;
                preview.bestMatchRecipeId = string.Empty;
                preview.message = "无有效配方";
                return preview;
            }

            preview.hasMatch = true;
            preview.bestMatchRecipeId = match.id;
            preview.message = string.IsNullOrWhiteSpace(match.message)
                ? $"将触发：{match.id}"
                : match.message;
            var previewChallengeInputs = CloneSlotsWithCards(normalizedInputs);
            ApplyInstanceDeltaMutations(match, previewChallengeInputs, new RecipeResult());
            ApplyXtriggers(match, previewChallengeInputs, new RecipeResult());
            preview.challengeSuccessRate = ComputeSuccessRate(match, previewChallengeInputs);

            foreach (var output in match.outputs ?? new List<OutputEntry>())
            {
                preview.predictedOutputs.Add(new RecipePreviewResult.OutputPrediction
                {
                    defId = output.id,
                    minCount = Mathf.Max(1, output.min),
                    maxCount = Mathf.Max(Mathf.Max(1, output.min), output.max),
                    weight = Mathf.Max(0, output.weight),
                    spawnAt = NormalizeSpawnAt(output.spawnAt)
                });
            }

            if (preview.predictedOutputs.Count > 1)
            {
                preview.hints.Add("单次执行按权重只会产出其中一条。");
            }

            var previewPlan = new RecipeResult();
            BuildConsumePlan(match.consume ?? new ConsumeRules(), normalizedInputs, previewPlan);
            preview.hints.AddRange(BuildMutationHints(match, normalizedInputs, previewPlan));
            return preview;
        }

        public RecipeResult ResolveConsumeOnly(ConsumeRules rules, IReadOnlyList<RecipeInputSlot> slotInputs)
        {
            var normalizedInputs = NormalizeSlots(slotInputs);
            var result = new RecipeResult
            {
                message = "consume_only"
            };

            BuildConsumePlan(rules ?? new ConsumeRules(), normalizedInputs, result);
            return result;
        }

        private RecipeDefinition FindBestMatch(
            string verbId,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects)
        {
            var recipes = GetCandidateRecipes(verbId);
            var context = BuildMatchContext(slotInputs, globalAspects);

            foreach (var candidate in recipes)
            {
                if (Matches(candidate, context))
                {
                    return candidate;
                }
            }

            return null;
        }

        private bool MatchesRecipeConstraints(
            RecipeDefinition recipe,
            IReadOnlyList<RecipeInputSlot> slotInputs,
            IReadOnlyDictionary<string, int> globalAspects = null)
        {
            if (recipe == null)
            {
                return false;
            }

            var normalizedInputs = NormalizeSlots(slotInputs);
            var context = BuildMatchContext(normalizedInputs, globalAspects);
            return Matches(recipe, context);
        }

        private IReadOnlyList<RecipeDefinition> GetCandidateRecipes(string verbId)
        {
            var allRecipes = _content.GetRecipesForVerb(verbId);
            if (_isRecipeEnabled == null)
            {
                return allRecipes;
            }

            var filtered = new List<RecipeDefinition>();
            foreach (var recipe in allRecipes)
            {
                if (_isRecipeEnabled(recipe.id))
                {
                    filtered.Add(recipe);
                }
            }

            return filtered;
        }

        private MatchContext BuildMatchContext(
            IReadOnlyList<RecipeInputSlot> slots,
            IReadOnlyDictionary<string, int> globalAspects)
        {
            var context = new MatchContext
            {
                globalAspects = NormalizeGlobalAspects(globalAspects)
            };
            foreach (var inputSlot in slots)
            {
                if (inputSlot?.card == null)
                {
                    continue;
                }

                var card = inputSlot.card;
                context.cardIds.Add(card.defId);

                if (!_content.ResolveCardLike(card.defId, out var definition))
                {
                    continue;
                }

                var slotId = inputSlot.slotId ?? string.Empty;
                if (!context.slotTags.ContainsKey(slotId))
                {
                    context.slotTags[slotId] = new HashSet<string>(StringComparer.Ordinal);
                }

                if (!context.slotAspects.ContainsKey(slotId))
                {
                    context.slotAspects[slotId] = new Dictionary<string, int>(StringComparer.Ordinal);
                }

                foreach (var tag in definition.tags ?? new List<string>())
                {
                    context.tags.Add(tag);
                    context.slotTags[slotId].Add(tag);
                }

                var effectiveAspects = card.GetEffectiveAspects(_content);
                foreach (var pair in effectiveAspects)
                {
                    var scaledValue = pair.Value * Mathf.Max(1, card.stackCount);
                    AddAspect(context.totalAspects, pair.Key, scaledValue);
                    AddAspect(context.slotAspects[slotId], pair.Key, scaledValue);
                }
            }

            return context;
        }

        private static IReadOnlyDictionary<string, int> NormalizeGlobalAspects(
            IReadOnlyDictionary<string, int> globalAspects)
        {
            if (globalAspects == null || globalAspects.Count == 0)
            {
                return EmptyGlobalAspects;
            }

            var normalized = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in globalAspects)
            {
                var key = pair.Key != null ? pair.Key.Trim() : string.Empty;
                if (key.Length == 0)
                {
                    continue;
                }

                normalized[key] = pair.Value;
            }

            return normalized.Count > 0 ? normalized : EmptyGlobalAspects;
        }

        private static void AddAspect(IDictionary<string, int> aspects, string aspectId, int value)
        {
            if (string.IsNullOrWhiteSpace(aspectId))
            {
                return;
            }

            if (!aspects.TryGetValue(aspectId, out var current))
            {
                current = 0;
            }

            aspects[aspectId] = current + value;
        }

        private static bool Matches(RecipeDefinition recipe, MatchContext context)
        {
            foreach (var requiredTag in recipe.requiresTagsAll ?? new List<string>())
            {
                if (!context.tags.Contains(requiredTag))
                {
                    return false;
                }
            }

            var anyTags = recipe.requiresAnyTags ?? new List<string>();
            if (anyTags.Count > 0 && !anyTags.Any(context.tags.Contains))
            {
                return false;
            }

            var anyIds = recipe.requiresAnyIds ?? new List<string>();
            if (anyIds.Count > 0 && !anyIds.Any(context.cardIds.Contains))
            {
                return false;
            }

            foreach (var forbiddenTag in recipe.forbidsTagsAny ?? new List<string>())
            {
                if (context.tags.Contains(forbiddenTag))
                {
                    return false;
                }
            }

            foreach (var aspectRequirement in recipe.requiresGlobalAspects ?? new Dictionary<string, int>())
            {
                var key = aspectRequirement.Key != null ? aspectRequirement.Key.Trim() : string.Empty;
                if (key.Length == 0)
                {
                    return false;
                }

                context.globalAspects.TryGetValue(key, out var currentValue);
                if (currentValue < aspectRequirement.Value)
                {
                    return false;
                }
            }

            foreach (var aspectRequirement in recipe.minAspects ?? new Dictionary<string, int>())
            {
                context.totalAspects.TryGetValue(aspectRequirement.Key, out var currentValue);
                if (currentValue < aspectRequirement.Value)
                {
                    return false;
                }
            }

            foreach (var aspectRequirement in recipe.minTotalAspects ?? new Dictionary<string, int>())
            {
                context.totalAspects.TryGetValue(aspectRequirement.Key, out var currentValue);
                if (currentValue < aspectRequirement.Value)
                {
                    return false;
                }
            }

            foreach (var pair in recipe.perSlotRequiredTagsAny ?? new Dictionary<string, List<string>>())
            {
                var slotId = pair.Key ?? string.Empty;
                if (!context.slotTags.TryGetValue(slotId, out var slotTagSet))
                {
                    return false;
                }

                var requiredTags = pair.Value ?? new List<string>();
                if (requiredTags.Count > 0 && !requiredTags.Any(slotTagSet.Contains))
                {
                    return false;
                }
            }

            foreach (var pair in recipe.perSlotMinAspects ?? new Dictionary<string, Dictionary<string, int>>())
            {
                var slotId = pair.Key ?? string.Empty;
                if (!context.slotAspects.TryGetValue(slotId, out var slotAspectMap))
                {
                    return false;
                }

                foreach (var aspectRequirement in pair.Value ?? new Dictionary<string, int>())
                {
                    slotAspectMap.TryGetValue(aspectRequirement.Key, out var slotValue);
                    if (slotValue < aspectRequirement.Value)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void BuildConsumePlan(
            ConsumeRules rules,
            IReadOnlyList<RecipeInputSlot> slots,
            RecipeResult result)
        {
            var cards = slots.Where(slot => slot?.card != null).Select(slot => slot.card).ToList();
            var consumedSet = new HashSet<string>(StringComparer.Ordinal);

            foreach (var requestedId in rules.byId ?? new List<string>())
            {
                var matchedCard = cards.FirstOrDefault(card =>
                    !consumedSet.Contains(card.instanceId) && card.defId == requestedId);

                if (matchedCard != null)
                {
                    consumedSet.Add(matchedCard.instanceId);
                }
            }

            var consumeTags = new HashSet<string>(rules.byTag ?? new List<string>(), StringComparer.Ordinal);
            if (consumeTags.Count > 0)
            {
                foreach (var card in cards)
                {
                    if (consumedSet.Contains(card.instanceId))
                    {
                        continue;
                    }

                    if (!_content.ResolveCardLike(card.defId, out var definition))
                    {
                        continue;
                    }

                    if (definition.tags.Any(consumeTags.Contains))
                    {
                        consumedSet.Add(card.instanceId);
                    }
                }
            }

            if (!rules.keepRest)
            {
                foreach (var card in cards)
                {
                    consumedSet.Add(card.instanceId);
                }
            }

            foreach (var card in cards)
            {
                if (consumedSet.Contains(card.instanceId))
                {
                    result.consumedInstanceIds.Add(card.instanceId);
                }
                else
                {
                    result.returnedInstanceIds.Add(card.instanceId);
                }
            }
        }

        private void ApplyMutations(
            RecipeDefinition recipe,
            IReadOnlyList<RecipeInputSlot> slots,
            RecipeResult result)
        {
            if ((recipe.mutateById == null || recipe.mutateById.Count == 0)
                && (recipe.mutateConsumedTo == null || recipe.mutateConsumedTo.Count == 0))
            {
                return;
            }

            var cardByInstanceId = slots
                .Where(slot => slot?.card != null)
                .Select(slot => slot.card)
                .ToDictionary(card => card.instanceId, card => card, StringComparer.Ordinal);

            foreach (var consumedId in result.consumedInstanceIds)
            {
                if (!cardByInstanceId.TryGetValue(consumedId, out var consumedCard))
                {
                    continue;
                }

                if (!TryBuildMutationEntry(recipe, consumedCard, rollChance: true, out var entry))
                {
                    continue;
                }

                result.spawned.Add(entry);
            }
        }

        private IReadOnlyList<string> BuildMutationHints(
            RecipeDefinition recipe,
            IReadOnlyList<RecipeInputSlot> slots,
            RecipeResult previewPlan)
        {
            var hints = new List<string>();
            if ((recipe.mutateById == null || recipe.mutateById.Count == 0)
                && (recipe.mutateConsumedTo == null || recipe.mutateConsumedTo.Count == 0))
            {
                return hints;
            }

            var cardByInstanceId = slots
                .Where(slot => slot?.card != null)
                .Select(slot => slot.card)
                .ToDictionary(card => card.instanceId, card => card, StringComparer.Ordinal);

            foreach (var consumedId in previewPlan.consumedInstanceIds)
            {
                if (!cardByInstanceId.TryGetValue(consumedId, out var consumedCard))
                {
                    continue;
                }

                if (TryBuildMutationEntry(recipe, consumedCard, rollChance: false, out var entry, out var chance))
                {
                    var hint = $"可能变形：{consumedCard.defId} -> {entry.defId} ({Mathf.RoundToInt(chance * 100f)}%)";
                    if (!hints.Contains(hint))
                    {
                        hints.Add(hint);
                    }
                }
            }

            return hints;
        }

        private bool TryBuildMutationEntry(
            RecipeDefinition recipe,
            CardInstance consumedCard,
            bool rollChance,
            out RecipeResult.SpawnEntry entry)
        {
            return TryBuildMutationEntry(recipe, consumedCard, rollChance, out entry, out _);
        }

        private bool TryBuildMutationEntry(
            RecipeDefinition recipe,
            CardInstance consumedCard,
            bool rollChance,
            out RecipeResult.SpawnEntry entry,
            out float chance)
        {
            entry = null;
            chance = 0f;
            if (consumedCard == null)
            {
                return false;
            }

            foreach (var mutate in recipe.mutateById ?? new List<MutateByIdEntry>())
            {
                if (string.IsNullOrWhiteSpace(mutate.fromId)
                    || string.IsNullOrWhiteSpace(mutate.toId)
                    || !mutate.fromId.Equals(consumedCard.defId, StringComparison.Ordinal))
                {
                    continue;
                }

                chance = Mathf.Clamp01(mutate.chance <= 0f ? 1f : mutate.chance);
                if (rollChance && _rng.NextFloat() > chance)
                {
                    return false;
                }

                entry = new RecipeResult.SpawnEntry
                {
                    defId = mutate.toId,
                    count = Mathf.Max(1, consumedCard.stackCount),
                    spawnAt = NormalizeSpawnAt(mutate.spawnAt)
                };
                return true;
            }

            if (!_content.ResolveCardLike(consumedCard.defId, out var definition))
            {
                return false;
            }

            foreach (var mutate in recipe.mutateConsumedTo ?? new List<MutateByTagEntry>())
            {
                if (string.IsNullOrWhiteSpace(mutate.matchTag)
                    || string.IsNullOrWhiteSpace(mutate.toId))
                {
                    continue;
                }

                if (!(definition.tags ?? new List<string>()).Contains(mutate.matchTag))
                {
                    continue;
                }

                chance = Mathf.Clamp01(mutate.chance <= 0f ? 1f : mutate.chance);
                if (rollChance && _rng.NextFloat() > chance)
                {
                    return false;
                }

                entry = new RecipeResult.SpawnEntry
                {
                    defId = mutate.toId,
                    count = Mathf.Max(1, consumedCard.stackCount),
                    spawnAt = NormalizeSpawnAt(mutate.spawnAt)
                };
                return true;
            }

            return false;
        }

        private float ComputeSuccessRate(RecipeDefinition recipe, IReadOnlyList<RecipeInputSlot> normalizedInputs)
        {
            var challengeList = recipe?.challenges;
            if (challengeList == null || challengeList.Count == 0)
            {
                return 1f;
            }

            var overallRate = 1f;
            for (var challengeIndex = 0; challengeIndex < challengeList.Count; challengeIndex += 1)
            {
                overallRate *= ComputeChallengeRate(challengeList[challengeIndex], normalizedInputs);
            }

            return Mathf.Clamp01(overallRate);
        }

        private bool EvaluateChallenges(RecipeDefinition recipe, IReadOnlyList<RecipeInputSlot> normalizedInputs)
        {
            var challengeList = recipe?.challenges;
            if (challengeList == null || challengeList.Count == 0)
            {
                return true;
            }

            var allPassed = true;
            for (var challengeIndex = 0; challengeIndex < challengeList.Count; challengeIndex += 1)
            {
                var rate = ComputeChallengeRate(challengeList[challengeIndex], normalizedInputs);
                var roll = _rng.NextFloat();
                var passed = roll <= rate;
                allPassed = allPassed && passed;
            }

            return allPassed;
        }

        private float ComputeChallengeRate(ChallengeDefinition challenge, IReadOnlyList<RecipeInputSlot> normalizedInputs)
        {
            if (challenge == null)
            {
                return 1f;
            }

            var aspectKey = challenge.aspectKey != null ? challenge.aspectKey.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(aspectKey))
            {
                return 0f;
            }

            var aggregateAspect = GetAggregateAspect(normalizedInputs, aspectKey);
            var difficulty = Mathf.Max(1, challenge.difficulty);
            return Mathf.Clamp01((float)aggregateAspect / difficulty);
        }

        private int GetAggregateAspect(IReadOnlyList<RecipeInputSlot> normalizedInputs, string aspectKey)
        {
            if (string.IsNullOrWhiteSpace(aspectKey) || normalizedInputs == null)
            {
                return 0;
            }

            var totalValue = 0;
            for (var slotIndex = 0; slotIndex < normalizedInputs.Count; slotIndex += 1)
            {
                var card = normalizedInputs[slotIndex]?.card;
                if (card == null)
                {
                    continue;
                }

                var effectiveAspects = card.GetEffectiveAspects(_content);
                if (!effectiveAspects.TryGetValue(aspectKey, out var aspectValue))
                {
                    continue;
                }

                totalValue += aspectValue * Mathf.Max(1, card.stackCount);
            }

            return totalValue;
        }

        private static List<RecipeInputSlot> CloneSlotsWithCards(IReadOnlyList<RecipeInputSlot> sourceSlots)
        {
            var clonedSlots = new List<RecipeInputSlot>();
            if (sourceSlots == null)
            {
                return clonedSlots;
            }

            for (var slotIndex = 0; slotIndex < sourceSlots.Count; slotIndex += 1)
            {
                var sourceSlot = sourceSlots[slotIndex];
                CardInstance clonedCard = null;
                if (sourceSlot?.card != null)
                {
                    var sourceCard = sourceSlot.card;
                    clonedCard = new CardInstance
                    {
                        instanceId = sourceCard.instanceId ?? string.Empty,
                        defId = sourceCard.defId ?? string.Empty,
                        stackCount = sourceCard.stackCount,
                        remainingLifetime = sourceCard.remainingLifetime,
                        state = sourceCard.state ?? string.Empty,
                        position = sourceCard.position,
                        sourceType = sourceCard.sourceType ?? string.Empty,
                        sourceId = sourceCard.sourceId ?? string.Empty,
                        overridesDelta = sourceCard.overridesDelta != null
                            ? new Dictionary<string, int>(sourceCard.overridesDelta, StringComparer.Ordinal)
                            : new Dictionary<string, int>(StringComparer.Ordinal)
                    };
                }

                clonedSlots.Add(new RecipeInputSlot
                {
                    slotId = sourceSlot?.slotId ?? string.Empty,
                    card = clonedCard
                });
            }

            return clonedSlots;
        }

        private RecipeResult ResolveMatchedRecipe(RecipeDefinition recipe, IReadOnlyList<RecipeInputSlot> normalizedInputs)
        {
            var result = new RecipeResult
            {
                matchedRecipeId = recipe.id ?? string.Empty,
                message = string.IsNullOrWhiteSpace(recipe.message)
                    ? $"Recipe '{recipe.id}' executed."
                    : recipe.message
            };

            result.pipelineSteps.Add("mutations");
            ApplyInstanceDeltaMutations(recipe, normalizedInputs, result);

            result.pipelineSteps.Add("xtriggers");
            ApplyXtriggers(recipe, normalizedInputs, result);

            result.pipelineSteps.Add("induces");
            ApplyInduces(recipe, normalizedInputs, result);

            IReadOnlyList<OutputEntry> outputsToUse = recipe.outputs ?? new List<OutputEntry>();
            var hasChallenges = recipe.challenges != null && recipe.challenges.Count > 0;
            if (hasChallenges)
            {
                var passed = EvaluateChallenges(recipe, normalizedInputs);
                if (passed)
                {
                    if (recipe.successOutputs != null && recipe.successOutputs.Count > 0)
                    {
                        outputsToUse = recipe.successOutputs;
                    }
                }
                else
                {
                    outputsToUse = recipe.failureOutputs != null && recipe.failureOutputs.Count > 0
                        ? recipe.failureOutputs
                        : Array.Empty<OutputEntry>();
                }
            }

            result.pipelineSteps.Add("effects");
            var consumeRules = recipe.consume ?? new ConsumeRules();
            BuildConsumePlan(consumeRules, normalizedInputs, result);

            if (outputsToUse.Count > 0)
            {
                var pickedOutput = PickWeighted(outputsToUse);
                var quantity = _rng.NextInt(
                    Mathf.Max(1, pickedOutput.min),
                    Mathf.Max(Mathf.Max(1, pickedOutput.min), pickedOutput.max) + 1);

                result.spawned.Add(new RecipeResult.SpawnEntry
                {
                    defId = pickedOutput.id,
                    count = quantity,
                    spawnAt = NormalizeSpawnAt(pickedOutput.spawnAt)
                });
            }

            ApplyMutations(recipe, normalizedInputs, result);
            return result;
        }

        private void ApplyInstanceDeltaMutations(
            RecipeDefinition recipe,
            IReadOnlyList<RecipeInputSlot> normalizedInputs,
            RecipeResult result)
        {
            foreach (var mutation in recipe.mutations ?? new List<RecipeMutationDefinition>())
            {
                if (mutation == null)
                {
                    continue;
                }

                var normalizedDelta = NormalizeDeltaMap(mutation.delta);
                if (normalizedDelta.Count == 0)
                {
                    continue;
                }

                var targets = ResolveTargetCards(mutation.target, normalizedInputs);
                foreach (var target in targets)
                {
                    target.ApplyDelta(normalizedDelta);
                    result.mutationsApplied.Add(new RecipeResult.DeltaEntry
                    {
                        instanceId = target.instanceId ?? string.Empty,
                        delta = new Dictionary<string, int>(normalizedDelta, StringComparer.Ordinal)
                    });
                }
            }
        }

        private void ApplyXtriggers(
            RecipeDefinition recipe,
            IReadOnlyList<RecipeInputSlot> normalizedInputs,
            RecipeResult result)
        {
            foreach (var trigger in recipe.xtriggers ?? new List<RecipeXtriggerDefinition>())
            {
                if (trigger == null)
                {
                    continue;
                }

                var threshold = NormalizeDeltaMap(trigger.ifAspectsAtLeast);
                var delta = NormalizeDeltaMap(trigger.delta);
                var targets = ResolveTargetCards(trigger.target, normalizedInputs);
                foreach (var target in targets)
                {
                    if (!MeetsAspectThreshold(target, threshold))
                    {
                        continue;
                    }

                    if (delta.Count > 0)
                    {
                        target.ApplyDelta(delta);
                        result.xtriggerDeltasApplied.Add(new RecipeResult.DeltaEntry
                        {
                            instanceId = target.instanceId ?? string.Empty,
                            delta = new Dictionary<string, int>(delta, StringComparer.Ordinal)
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(trigger.transformTo)
                        && _content.ResolveCardLikeAsCardDefinition(trigger.transformTo, out var transformed))
                    {
                        target.defId = transformed.id;
                        target.remainingLifetime = transformed.lifetimeSec;
                        target.stackCount = transformed.stackable
                            ? Mathf.Clamp(target.stackCount, 1, Mathf.Max(1, transformed.maxStack))
                            : 1;
                        // Transform starts from the new base definition; previous deltas are discarded.
                        target.overridesDelta?.Clear();
                        target.overridesDelta ??= new Dictionary<string, int>(StringComparer.Ordinal);
                        result.xtriggerTransforms.Add(new RecipeResult.TransformEntry
                        {
                            instanceId = target.instanceId ?? string.Empty,
                            toId = transformed.id,
                            clearOverrides = true
                        });
                    }
                }
            }
        }

        private void ApplyInduces(
            RecipeDefinition recipe,
            IReadOnlyList<RecipeInputSlot> normalizedInputs,
            RecipeResult result)
        {
            var induces = recipe.induces ?? new List<RecipeInduceDefinition>();
            for (var induceIndex = 0; induceIndex < induces.Count; induceIndex += 1)
            {
                var induce = induces[induceIndex];
                if (induce == null || string.IsNullOrWhiteSpace(induce.recipeId))
                {
                    continue;
                }

                if (!_content.TryGetRecipe(induce.recipeId, out _))
                {
                    continue;
                }

                var chance = Mathf.Clamp01(induce.chance);
                var targets = ResolveTargetCards(induce.target, normalizedInputs);
                for (var targetIndex = 0; targetIndex < targets.Count; targetIndex += 1)
                {
                    if (_rng.NextFloat() > chance)
                    {
                        continue;
                    }

                    result.inducedRecipes.Add(new RecipeResult.InducedRecipeEntry
                    {
                        recipeId = induce.recipeId,
                        sourceInstanceId = targets[targetIndex].instanceId ?? string.Empty,
                        induceIndex = induceIndex
                    });
                    result.inducedRecipeIds.Add(induce.recipeId);
                }
            }
        }

        private bool MeetsAspectThreshold(CardInstance card, IReadOnlyDictionary<string, int> threshold)
        {
            if (card == null)
            {
                return false;
            }

            if (threshold == null || threshold.Count == 0)
            {
                return true;
            }

            var effective = card.GetEffectiveAspects(_content);
            foreach (var key in threshold.Keys.OrderBy(item => item, StringComparer.Ordinal))
            {
                threshold.TryGetValue(key, out var required);
                effective.TryGetValue(key, out var current);
                if (current < required)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<CardInstance> ResolveTargetCards(
            string target,
            IReadOnlyList<RecipeInputSlot> normalizedInputs)
        {
            var selected = new List<CardInstance>();
            if (normalizedInputs == null || normalizedInputs.Count == 0)
            {
                return selected;
            }

            var normalizedTarget = string.IsNullOrWhiteSpace(target)
                ? "inputs"
                : target.Trim();
            var isInputs = string.Equals(normalizedTarget, "inputs", StringComparison.OrdinalIgnoreCase);
            var slotTargetId = string.Empty;
            if (!isInputs && normalizedTarget.StartsWith("slot:", StringComparison.OrdinalIgnoreCase))
            {
                slotTargetId = normalizedTarget.Substring(5).Trim();
            }

            foreach (var slot in normalizedInputs)
            {
                if (slot?.card == null)
                {
                    continue;
                }

                if (isInputs)
                {
                    selected.Add(slot.card);
                    continue;
                }

                if (slotTargetId.Length > 0
                    && string.Equals(slot.slotId ?? string.Empty, slotTargetId, StringComparison.Ordinal))
                {
                    selected.Add(slot.card);
                }
            }

            selected.Sort((left, right) => string.Compare(left.instanceId, right.instanceId, StringComparison.Ordinal));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var unique = new List<CardInstance>(selected.Count);
            foreach (var card in selected)
            {
                if (card == null || string.IsNullOrWhiteSpace(card.instanceId) || !seen.Add(card.instanceId))
                {
                    continue;
                }

                unique.Add(card);
            }

            return unique;
        }

        private static Dictionary<string, int> NormalizeDeltaMap(IReadOnlyDictionary<string, int> source)
        {
            var normalized = new Dictionary<string, int>(StringComparer.Ordinal);
            if (source == null)
            {
                return normalized;
            }

            foreach (var key in source.Keys.OrderBy(item => item, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                source.TryGetValue(key, out var value);
                if (value != 0)
                {
                    normalized[key] = value;
                }
            }

            return normalized;
        }

        private static Dictionary<string, Dictionary<string, int>> ClonePerSlotAspects(
            IReadOnlyDictionary<string, Dictionary<string, int>> source)
        {
            var clone = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            if (source == null)
            {
                return clone;
            }

            foreach (var pair in source)
            {
                clone[pair.Key ?? string.Empty] = pair.Value != null
                    ? new Dictionary<string, int>(pair.Value, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal);
            }

            return clone;
        }

        private static Dictionary<string, List<string>> ClonePerSlotTags(
            IReadOnlyDictionary<string, List<string>> source)
        {
            var clone = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (source == null)
            {
                return clone;
            }

            foreach (var pair in source)
            {
                clone[pair.Key ?? string.Empty] = pair.Value != null
                    ? new List<string>(pair.Value)
                    : new List<string>();
            }

            return clone;
        }

        private static string NormalizeSpawnAt(string spawnAt)
        {
            if (string.IsNullOrWhiteSpace(spawnAt))
            {
                return "stationOutput";
            }

            var value = spawnAt.Trim();
            if (value.Equals("table", StringComparison.OrdinalIgnoreCase))
            {
                return "table";
            }

            if (value.Equals("stationOutput", StringComparison.OrdinalIgnoreCase))
            {
                return "stationOutput";
            }

            if (value.StartsWith("slot:", StringComparison.OrdinalIgnoreCase))
            {
                return $"slot:{value.Substring(5)}";
            }

            return "stationOutput";
        }

        private OutputEntry PickWeighted(IReadOnlyList<OutputEntry> outputs)
        {
            var filtered = outputs.Where(output => output.weight > 0).ToList();
            if (filtered.Count == 0)
            {
                return outputs[0];
            }

            var totalWeight = filtered.Sum(output => output.weight);
            var roll = _rng.NextInt(0, totalWeight);
            var cursor = 0;
            foreach (var output in filtered)
            {
                cursor += output.weight;
                if (roll < cursor)
                {
                    return output;
                }
            }

            return filtered[filtered.Count - 1];
        }

        private static List<RecipeInputSlot> NormalizeSlots(IReadOnlyList<RecipeInputSlot> slots)
        {
            var normalized = new List<RecipeInputSlot>();
            if (slots == null)
            {
                return normalized;
            }

            for (var index = 0; index < slots.Count; index += 1)
            {
                var input = slots[index];
                if (input == null)
                {
                    continue;
                }

                normalized.Add(new RecipeInputSlot
                {
                    slotId = string.IsNullOrWhiteSpace(input.slotId) ? $"slot_{index}" : input.slotId,
                    card = input.card
                });
            }

            return normalized;
        }

        private sealed class MatchContext
        {
            public HashSet<string> tags = new(StringComparer.Ordinal);
            public HashSet<string> cardIds = new(StringComparer.Ordinal);
            public IReadOnlyDictionary<string, int> globalAspects = EmptyGlobalAspects;
            public Dictionary<string, int> totalAspects = new(StringComparer.Ordinal);
            public Dictionary<string, HashSet<string>> slotTags = new(StringComparer.Ordinal);
            public Dictionary<string, Dictionary<string, int>> slotAspects = new(StringComparer.Ordinal);
        }
    }
}
