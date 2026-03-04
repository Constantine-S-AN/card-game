using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using UnityEngine;
using Newtonsoft.Json;

namespace CultistTech.Runtime.Model
{
    [Serializable]
    public sealed class ContentRootElements
    {
        public List<CardDefinition> elements = new();
    }

    [Serializable]
    public sealed class ContentRootVerbs
    {
        public List<VerbDefinition> verbs = new();
    }

    [Serializable]
    public sealed class ContentRootRecipes
    {
        public List<RecipeDefinition> recipes = new();
    }

    [Serializable]
    public sealed class ContentRootDecks
    {
        public List<DeckDefinition> decks = new();
    }

    [Serializable]
    public sealed class ContentRootProgression
    {
        public List<MilestoneDefinition> milestones = new();
    }

    [Serializable]
    public sealed class ContentRootSituations
    {
        public List<SituationDefinition> situations = new();
    }

    [Serializable]
    public sealed class ContentRootWorld
    {
        public WorldDefinition world = new();
    }

    [Serializable]
    public sealed class ContentRootSeasons
    {
        public List<SeasonDefinition> seasons = new();
    }

    [Serializable]
    public sealed class ContentRootInfluences
    {
        public List<InfluenceGroupDefinition> influences = new();
    }

    [Serializable]
    public sealed class ContentRootLegacies
    {
        public List<LegacyDefinition> legacies = new();
    }

    [Serializable]
    public sealed class ContentRootEndings
    {
        public List<EndingDefinition> endings = new();
    }

    [Serializable]
    public sealed class ContentRootThreats
    {
        public List<ThreatDefinition> threats = new();
    }

    [Serializable]
    public sealed class ThreatDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string label = string.Empty;
        public List<string> triggerIfAnyTagsOnTable = new();
        public string situationId = string.Empty;
        public string spawnCardId = string.Empty;
        public List<string> activeIfAnyTagsOnTable = new();
    }

    [Serializable]
    public sealed class CardDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string label = string.Empty;
        public string description = string.Empty;
        public string icon = string.Empty;
        public List<string> tags = new();
        public Dictionary<string, int> aspects = new();
        public List<string> hiddenAspects = new();
        public List<string> revealIfAnyTagsOnTable = new();
        public Dictionary<string, int> revealIfGlobalAspects = new();
        public bool stackable;
        public int maxStack = 1;
        public bool unique;
        public string uniquenessGroup = string.Empty;
        public float lifetimeSec;
        public string decayTo = string.Empty;
    }

    [Serializable]
    public sealed class VerbDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string label = string.Empty;
        public string description = string.Empty;
        public float durationSec = 5f;
        public List<SlotDefinition> slots = new();
    }

    [Serializable]
    public sealed class SlotDefinition
    {
        public string id = string.Empty;
        public string label = string.Empty;
        public int maxCards = 1;
        public List<string> requiredTagsAny = new();
        public List<string> requiredTagsAll = new();
        public List<string> forbiddenTagsAny = new();
        public Dictionary<string, int> minAspects = new();
        public bool greedy;
        public float greedyIntervalSec = 0.25f;
        public List<string> greedyPriorityTags = new();
        public bool stealFromNonLockedSlots;
        public int greedyMaxPerTick = 1;
    }

    [Serializable]
    public sealed class RecipeDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string verbId = string.Empty;
        public string label = string.Empty;
        public int priority;
        public float chance = 1f;
        public List<string> requiresTagsAll = new();
        public List<string> requiresAnyTags = new();
        public List<string> requiresAnyIds = new();
        public List<string> forbidsTagsAny = new();
        public Dictionary<string, int> requiresGlobalAspects = new();
        public Dictionary<string, int> minAspects = new();
        public Dictionary<string, int> minTotalAspects = new();
        public Dictionary<string, Dictionary<string, int>> perSlotMinAspects = new();
        public Dictionary<string, List<string>> perSlotRequiredTagsAny = new();
        public List<string> linked = new();
        public List<RecipeAltDefinition> alts = new();
        public List<RecipeMutationDefinition> mutations = new();
        public List<RecipeXtriggerDefinition> xtriggers = new();
        public List<RecipeInduceDefinition> induces = new();
        public List<ChallengeDefinition> challenges = new();
        public ConsumeRules consume = new();
        public List<MutateByTagEntry> mutateConsumedTo = new();
        public List<MutateByIdEntry> mutateById = new();
        public List<OutputEntry> outputs = new();
        public List<OutputEntry> successOutputs = new();
        public List<OutputEntry> failureOutputs = new();
        public string message = string.Empty;
        public float durationSec;
    }

    [Serializable]
    public sealed class RecipeMutationDefinition
    {
        public string target = "inputs";
        public Dictionary<string, int> delta = new();
    }

    [Serializable]
    public sealed class RecipeXtriggerDefinition
    {
        public string target = "inputs";
        public Dictionary<string, int> ifAspectsAtLeast = new();
        public string transformTo = string.Empty;
        public Dictionary<string, int> delta = new();
    }

    [Serializable]
    public sealed class RecipeInduceDefinition
    {
        public string target = "inputs";
        public string recipeId = string.Empty;
        public float chance = 1f;
        public float cooldownSec;
        public int globalCapPerRun;
    }

    [Serializable]
    public sealed class ChallengeDefinition
    {
        public string aspectKey = string.Empty;
        public int difficulty = 1;
    }

    [Serializable]
    public sealed class RecipeAltDefinition
    {
        public string id = string.Empty;
        public float? chance;
        public bool seek;
        public List<string> requiresTagsAll = new();
        public List<string> requiresAnyTags = new();
        public List<string> requiresAnyIds = new();
        public List<string> forbidsTagsAny = new();
        public Dictionary<string, int> minAspects = new();
        public Dictionary<string, int> minTotalAspects = new();
        public Dictionary<string, Dictionary<string, int>> perSlotMinAspects = new();
        public Dictionary<string, List<string>> perSlotRequiredTagsAny = new();
    }

    [Serializable]
    public sealed class ConsumeRules
    {
        public List<string> byTag = new();
        public List<string> byId = new();
        public bool keepRest = true;
    }

    [Serializable]
    public sealed class OutputEntry
    {
        public string id = string.Empty;
        public int weight = 1;
        public int min = 1;
        public int max = 1;
        public string spawnAt = "stationOutput";
    }

    [Serializable]
    public sealed class MutateByTagEntry
    {
        public string matchTag = string.Empty;
        public string toId = string.Empty;
        public float chance = 1f;
        public string spawnAt = "stationOutput";
    }

    [Serializable]
    public sealed class MutateByIdEntry
    {
        public string fromId = string.Empty;
        public string toId = string.Empty;
        public float chance = 1f;
        public string spawnAt = "stationOutput";
    }

    [Serializable]
    public sealed class DeckDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string type = "cards";
        public string label = string.Empty;
        public float drawEverySec = 20f;
        public Dictionary<string, int> enabledIfAllAspects = new();
        public List<string> enabledIfAnyTagsOnTable = new();
        public List<string> disabledIfAnyTagsOnTable = new();
        public int drawLimit;
        public bool shuffle;
        public float cooldownSec;
        public bool removeOnDraw;
        public string onDrawMessage = string.Empty;
        public List<DeckEntry> entries = new();
    }

    [Serializable]
    public sealed class DeckEntry
    {
        public string cardId = string.Empty;
        public int weight = 1;
        public int min = 1;
        public int max = 1;
        public bool removeOnDraw;
    }

    [Serializable]
    public sealed class LegacyDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string title = string.Empty;
        public string description = string.Empty;
        public List<LegacyStartEntry> startingElements = new();
    }

    [Serializable]
    public sealed class LegacyStartEntry
    {
        public string id = string.Empty;
        public int count = 1;
    }

    [Serializable]
    public sealed class EndingDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string title = string.Empty;
        public string outcome = "loss";
        public string summaryText = string.Empty;
        public string triggerType = string.Empty;
        public string triggerTag = string.Empty;
        public string triggerCounter = string.Empty;
        public int threshold = 1;
        public float graceSec;
    }

    [Serializable]
    public sealed class MilestoneDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public Dictionary<string, int> requiresGlobalAspects = new();
        public List<string> unlockDeckIds = new();
        public List<string> unlockRecipeIds = new();
        public string message = string.Empty;
    }

    [Serializable]
    public sealed class SituationDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string verbId = string.Empty;
        public bool requireInputToStart = true;
        public string startPhase = string.Empty;
        public List<SituationPhaseDefinition> phases = new();
        public float tickSec = 1f;
        public int totalTicks = 1;
        public Dictionary<string, int> countersInit = new();
        public List<SituationEffect> onStart = new();
        public List<SituationEffect> onTick = new();
        public List<SituationEffect> onComplete = new();
        public List<SituationEffect> onAbort = new();
        public List<SituationCondition> abortIfAny = new();
    }

    [Serializable]
    public sealed class SituationPhaseDefinition
    {
        public string id = string.Empty;
        public float tickSec = 1f;
        public int totalTicks = 1;
        public string statusText = string.Empty;
        public List<SituationEffect> onEnter = new();
        public List<SituationEffect> onTick = new();
        public List<SituationEffect> onExit = new();
        public List<SituationTransitionDefinition> transitions = new();
        public string autoNextOnTicksComplete = string.Empty;
        public bool autoCompleteOnTicksComplete;
    }

    [Serializable]
    public sealed class SituationTransitionDefinition
    {
        public string to = string.Empty;
        public List<SituationCondition> ifAll = new();
        public List<SituationCondition> ifAny = new();
    }

    [Serializable]
    public sealed class SituationCondition
    {
        public string type = string.Empty;
        public string counter = string.Empty;
        public string aspect = string.Empty;
        public int value;
        public string tag = string.Empty;
    }

    [Serializable]
    public sealed class SituationEffect
    {
        public string type = string.Empty;

        public string to = "table";
        public string cardId = string.Empty;
        public int count = 1;

        public string counter = string.Empty;
        public int delta;

        public string aspect = string.Empty;
        public string text = string.Empty;
        public int value;

        public float p = 1f;

        // Recursive branches are content-only (JSON) and should not be inspected by Unity's serializer.
        [NonSerialized]
        [JsonProperty("then")]
        public List<SituationEffect> then = new();

        [NonSerialized]
        [JsonProperty("else")]
        public List<SituationEffect> elseEffects = new();

        public string matchTag = string.Empty;
        public string fromId = string.Empty;
        public string toId = string.Empty;
        public float chance = 1f;

        public List<string> byTag = new();
        public List<string> byId = new();
        public bool keepRest = true;

        public string deckId = string.Empty;

        public int minValue = int.MinValue;

        public List<string> tagsPriority = new();
        public bool consume = true;
        public bool onlyIfNoCaptureYet;
        public string blockByInputTag = string.Empty;
        public bool consumeBlockingInput = true;

        [NonSerialized]
        [JsonProperty("onCaptured")]
        public List<SituationEffect> onCaptured = new();

        [NonSerialized]
        [JsonProperty("onMiss")]
        public List<SituationEffect> onMiss = new();
    }

    [Serializable]
    public sealed class CardInstance
    {
        public string instanceId = string.Empty;
        public string defId = string.Empty;
        public int stackCount = 1;
        public float remainingLifetime;
        public string state = CardRuntimeState.Idle;
        public Vector2 position;
        public string sourceType = string.Empty;
        public string sourceId = string.Empty;
        public Dictionary<string, int> overridesDelta = new(StringComparer.Ordinal);

        public Dictionary<string, int> GetEffectiveAspects(ContentDatabase db)
        {
            var effective = new Dictionary<string, int>(StringComparer.Ordinal);
            if (db != null
                && !string.IsNullOrWhiteSpace(defId)
                && db.ResolveCardLike(defId, out var resolved)
                && resolved?.aspects != null)
            {
                foreach (var pair in resolved.aspects)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key))
                    {
                        continue;
                    }

                    effective[pair.Key] = pair.Value;
                }
            }

            if (overridesDelta == null || overridesDelta.Count == 0)
            {
                return effective;
            }

            foreach (var key in overridesDelta.Keys.OrderBy(item => item, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                overridesDelta.TryGetValue(key, out var deltaValue);
                if (!effective.TryGetValue(key, out var current))
                {
                    current = 0;
                }

                var next = current + deltaValue;
                if (next == 0)
                {
                    effective.Remove(key);
                }
                else
                {
                    effective[key] = next;
                }
            }

            return effective;
        }

        public void ApplyDelta(IReadOnlyDictionary<string, int> delta)
        {
            if (delta == null || delta.Count == 0)
            {
                return;
            }

            overridesDelta ??= new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var key in delta.Keys.OrderBy(item => item, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                delta.TryGetValue(key, out var deltaValue);
                if (deltaValue == 0)
                {
                    continue;
                }

                if (!overridesDelta.TryGetValue(key, out var current))
                {
                    current = 0;
                }

                var next = current + deltaValue;
                if (next == 0)
                {
                    overridesDelta.Remove(key);
                }
                else
                {
                    overridesDelta[key] = next;
                }
            }
        }
    }

    [Serializable]
    public sealed class RunningSituation
    {
        public string stationId = string.Empty;
        public string verbId = string.Empty;
        public string situationId = string.Empty;
        public string currentPhaseId = string.Empty;
        public int phaseTicksDone;
        public List<string> slotCardInstanceIds = new();
        public float progress;
        public float duration;
        public float tickSec;
        public int totalTicks;
        public int ticksDone;
        public float elapsedSec;
        public float nextTickTime;
        public Dictionary<string, int> counters = new();
        public List<string> committedStageKeys = new();
        public string runningPhase = string.Empty;
        public string baseRecipeId = string.Empty;
        public string resolveRecipeId = string.Empty;
        public List<string> linkedQueue = new();
        public bool altLocked;
        public bool aborted;
        public bool locked;
    }

    [Serializable]
    public sealed class WorldDefinition
    {
        public string seasonDeckId = string.Empty;
        public string startSeasonId = string.Empty;
        public float defaultSeasonDurationSec = 60f;
        public bool showWorldPanel = true;
    }

    [Serializable]
    public sealed class SeasonDeckBinding
    {
        public string deckId = string.Empty;
        public float weightMultiplier = 1f;
    }

    [Serializable]
    public sealed class SeasonDefinition
    {
        public string id = string.Empty;
        public bool disabled;
        public bool deleted;
        public string label = string.Empty;
        public string icon = string.Empty;
        public List<string> tags = new() { "season" };
        public Dictionary<string, int> aspects = new(StringComparer.Ordinal)
        {
            { "season", 1 }
        };
        public float durationSec = 60f;
        public List<SeasonDeckBinding> activeDecks = new();
        public List<OutputEntry> onStartOutputs = new();
        public List<OutputEntry> onExpireOutputs = new();
    }

    [Serializable]
    public sealed class CardLikeDefinition
    {
        public string id = string.Empty;
        public string label = string.Empty;
        public string icon = string.Empty;
        public List<string> tags = new();
        public Dictionary<string, int> aspects = new(StringComparer.Ordinal);
        public float lifetimeSec;
        public string decayTo = string.Empty;
        public string influenceGroup = string.Empty;
        public int influenceTier;
        public bool isSeason;
        public bool isInfluence;
    }

    [Serializable]
    public sealed class InfluenceGroupDefinition
    {
        public string group = string.Empty;
        public List<InfluenceTierDefinition> tiers = new();
    }

    [Serializable]
    public sealed class InfluenceTierDefinition
    {
        public int tier;
        public string id = string.Empty;
        public string label = string.Empty;
        public string icon = string.Empty;
        public float durationSec;
        public string decayTo = string.Empty;
        public string combineTo = string.Empty;
        public int combineCount = 2;
        public List<string> tags = new() { "influence" };
        public Dictionary<string, int> aspects = new(StringComparer.Ordinal)
        {
            { "tier", 1 }
        };
    }

    [Serializable]
    public sealed class WorldState
    {
        public string currentSeasonId = string.Empty;
        public float remainingSec;
        public int cycleCount;
        public float lastSwitchTime;
        public string timePassesSeasonCardInstanceId = string.Empty;
    }

    public enum RunState
    {
        SelectingLegacy = 0,
        Playing = 1,
        Ending = 2
    }
}
