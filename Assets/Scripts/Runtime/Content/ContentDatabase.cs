using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Model;

namespace CultistTech.Runtime.Content
{
    public sealed class ContentDatabase
    {
        public readonly Dictionary<string, CardDefinition> CardsById;
        public readonly Dictionary<string, VerbDefinition> VerbsById;
        public readonly Dictionary<string, RecipeDefinition> RecipesById;
        public readonly Dictionary<string, DeckDefinition> DecksById;
        public readonly Dictionary<string, MilestoneDefinition> MilestonesById;
        public readonly Dictionary<string, SituationDefinition> SituationsById;
        public readonly Dictionary<string, LegacyDefinition> LegaciesById;
        public readonly Dictionary<string, EndingDefinition> EndingsById;
        public readonly Dictionary<string, string> LocalizationZh;
        public readonly WorldDefinition World;
        public readonly Dictionary<string, InfluenceTierDefinition> InfluencesById;

        private readonly Dictionary<string, List<RecipeDefinition>> _recipesByVerb;
        private readonly Dictionary<string, SituationDefinition> _situationByVerb;
        private readonly List<MilestoneDefinition> _milestonesInOrder;
        private readonly List<LegacyDefinition> _legaciesInOrder;
        private readonly List<EndingDefinition> _endingsInOrder;
        private readonly Dictionary<string, SeasonDefinition> _seasonsById;
        private readonly List<SeasonDefinition> _seasonsInOrder;
        private readonly Dictionary<string, Dictionary<int, InfluenceTierDefinition>> _influencesByGroupAndTier;
        private readonly Dictionary<string, string> _influenceGroupById;
        private readonly List<ThreatDefinition> _threats = new();
        private readonly Dictionary<string, ThreatDefinition> _threatsById = new(StringComparer.Ordinal);

        public ContentDatabase(
            Dictionary<string, CardDefinition> cardsById,
            Dictionary<string, VerbDefinition> verbsById,
            Dictionary<string, RecipeDefinition> recipesById,
            Dictionary<string, DeckDefinition> decksById,
            Dictionary<string, MilestoneDefinition> milestonesById,
            Dictionary<string, SituationDefinition> situationsById,
            Dictionary<string, string> localizationZh)
            : this(
                cardsById,
                verbsById,
                recipesById,
                decksById,
                milestonesById,
                situationsById,
                localizationZh,
                new WorldDefinition(),
                new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal),
                new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                new Dictionary<string, LegacyDefinition>(StringComparer.Ordinal),
                new Dictionary<string, EndingDefinition>(StringComparer.Ordinal),
                null)
        {
        }

        public ContentDatabase(
            Dictionary<string, CardDefinition> cardsById,
            Dictionary<string, VerbDefinition> verbsById,
            Dictionary<string, RecipeDefinition> recipesById,
            Dictionary<string, DeckDefinition> decksById,
            Dictionary<string, MilestoneDefinition> milestonesById,
            Dictionary<string, SituationDefinition> situationsById,
            Dictionary<string, string> localizationZh,
            WorldDefinition world,
            Dictionary<string, SeasonDefinition> seasonsById,
            Dictionary<string, InfluenceTierDefinition> influencesById = null,
            Dictionary<string, string> influenceGroupById = null,
            Dictionary<string, LegacyDefinition> legaciesById = null,
            Dictionary<string, EndingDefinition> endingsById = null,
            IEnumerable<ThreatDefinition> threats = null)
        {
            CardsById = cardsById;
            VerbsById = verbsById;
            RecipesById = recipesById;
            DecksById = decksById;
            MilestonesById = milestonesById;
            SituationsById = situationsById;
            LegaciesById = legaciesById ?? new Dictionary<string, LegacyDefinition>(StringComparer.Ordinal);
            EndingsById = endingsById ?? new Dictionary<string, EndingDefinition>(StringComparer.Ordinal);
            LocalizationZh = localizationZh;
            World = world ?? new WorldDefinition();
            _seasonsById = seasonsById ?? new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal);
            _seasonsInOrder = _seasonsById.Values.OrderBy(item => item.id, StringComparer.Ordinal).ToList();
            _legaciesInOrder = LegaciesById.Values.OrderBy(item => item.id, StringComparer.Ordinal).ToList();
            _endingsInOrder = EndingsById.Values.OrderBy(item => item.id, StringComparer.Ordinal).ToList();
            InfluencesById = influencesById ?? new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal);
            _influenceGroupById = influenceGroupById ?? new Dictionary<string, string>(StringComparer.Ordinal);
            _influencesByGroupAndTier = new Dictionary<string, Dictionary<int, InfluenceTierDefinition>>(StringComparer.Ordinal);
            foreach (var influence in InfluencesById)
            {
                var id = influence.Key;
                var tierDefinition = influence.Value;
                if (tierDefinition == null)
                {
                    continue;
                }

                if (!_influenceGroupById.TryGetValue(id, out var group) || string.IsNullOrWhiteSpace(group))
                {
                    continue;
                }

                if (!_influencesByGroupAndTier.TryGetValue(group, out var byTier))
                {
                    byTier = new Dictionary<int, InfluenceTierDefinition>();
                    _influencesByGroupAndTier[group] = byTier;
                }

                byTier[tierDefinition.tier] = tierDefinition;
            }

            _recipesByVerb = recipesById.Values
                .GroupBy(recipe => recipe.verbId)
                .ToDictionary(
                    group => group.Key,
                    group => group.OrderByDescending(recipe => recipe.priority).ToList());

            _situationByVerb = situationsById.Values
                .Where(situation => !string.IsNullOrWhiteSpace(situation.verbId))
                .GroupBy(situation => situation.verbId, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .OrderBy(situation => situation.id, StringComparer.Ordinal)
                        .First(),
                    StringComparer.Ordinal);

            _milestonesInOrder = new List<MilestoneDefinition>(milestonesById.Values);
            SetThreats(threats);
        }

        public bool TryGetCard(string cardId, out CardDefinition definition)
        {
            return CardsById.TryGetValue(cardId, out definition);
        }

        public bool TryGetVerb(string verbId, out VerbDefinition definition)
        {
            return VerbsById.TryGetValue(verbId, out definition);
        }

        public IReadOnlyList<RecipeDefinition> GetRecipesForVerb(string verbId)
        {
            if (_recipesByVerb.TryGetValue(verbId, out var recipes))
            {
                return recipes;
            }

            return Array.Empty<RecipeDefinition>();
        }

        public IReadOnlyCollection<DeckDefinition> GetDecks()
        {
            return DecksById.Values;
        }

        public IReadOnlyCollection<RecipeDefinition> GetAllRecipes()
        {
            return RecipesById.Values;
        }

        public bool TryGetRecipe(string recipeId, out RecipeDefinition definition)
        {
            return RecipesById.TryGetValue(recipeId, out definition);
        }

        public bool TryGetMilestone(string milestoneId, out MilestoneDefinition definition)
        {
            return MilestonesById.TryGetValue(milestoneId, out definition);
        }

        public IReadOnlyList<MilestoneDefinition> GetMilestones()
        {
            return _milestonesInOrder;
        }

        public bool TryGetSituation(string situationId, out SituationDefinition definition)
        {
            return SituationsById.TryGetValue(situationId, out definition);
        }

        public bool TryGetSituationForVerb(string verbId, out SituationDefinition definition)
        {
            return _situationByVerb.TryGetValue(verbId, out definition);
        }

        public IReadOnlyCollection<SituationDefinition> GetSituations()
        {
            return SituationsById.Values;
        }

        public IReadOnlyList<ThreatDefinition> GetThreats()
        {
            return _threats;
        }

        public bool TryGetThreat(string id, out ThreatDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            return _threatsById.TryGetValue(id, out definition);
        }

        internal void SetThreats(IEnumerable<ThreatDefinition> items)
        {
            _threats.Clear();
            _threatsById.Clear();

            if (items == null)
            {
                return;
            }

            foreach (var threat in items
                         .Where(item => item != null && !item.disabled && !string.IsNullOrWhiteSpace(item.id))
                         .OrderBy(item => item.id, StringComparer.Ordinal))
            {
                threat.id = threat.id.Trim();
                if (threat.id.Length == 0 || _threatsById.ContainsKey(threat.id))
                {
                    continue;
                }

                _threatsById[threat.id] = threat;
                _threats.Add(threat);
            }
        }

        public IReadOnlyList<LegacyDefinition> GetLegacies()
        {
            return _legaciesInOrder;
        }

        public bool TryGetLegacy(string legacyId, out LegacyDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(legacyId))
            {
                return false;
            }

            return LegaciesById.TryGetValue(legacyId, out definition);
        }

        public IReadOnlyList<EndingDefinition> GetEndings()
        {
            return _endingsInOrder;
        }

        public bool TryGetEnding(string endingId, out EndingDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(endingId))
            {
                return false;
            }

            return EndingsById.TryGetValue(endingId, out definition);
        }

        public WorldDefinition GetWorld()
        {
            return World ?? new WorldDefinition();
        }

        public IReadOnlyList<SeasonDefinition> GetSeasons()
        {
            return _seasonsInOrder;
        }

        public bool TryGetSeasonById(string seasonId, out SeasonDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(seasonId))
            {
                return false;
            }

            return _seasonsById.TryGetValue(seasonId, out definition);
        }

        public bool TryGetSeason(string seasonId, out SeasonDefinition definition)
        {
            return TryGetSeasonById(seasonId, out definition);
        }

        public bool ResolveCardLike(string definitionId, out CardLikeDefinition resolved)
        {
            resolved = null;
            if (string.IsNullOrWhiteSpace(definitionId))
            {
                return false;
            }

            if (TryGetCard(definitionId, out var card))
            {
                resolved = new CardLikeDefinition
                {
                    id = card.id ?? definitionId,
                    label = string.IsNullOrWhiteSpace(card.label) ? definitionId : card.label,
                    icon = card.icon ?? string.Empty,
                    tags = card.tags != null ? new List<string>(card.tags) : new List<string>(),
                    aspects = card.aspects != null
                        ? new Dictionary<string, int>(card.aspects, StringComparer.Ordinal)
                        : new Dictionary<string, int>(StringComparer.Ordinal),
                    lifetimeSec = card.lifetimeSec,
                    decayTo = card.decayTo ?? string.Empty,
                    isSeason = false,
                    isInfluence = false
                };
                return true;
            }

            if (TryGetSeasonById(definitionId, out var season))
            {
                var tags = new HashSet<string>(StringComparer.Ordinal);
                foreach (var tag in season.tags ?? new List<string>())
                {
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        tags.Add(tag);
                    }
                }

                tags.Add("season");

                var aspects = season.aspects != null
                    ? new Dictionary<string, int>(season.aspects, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal);

                if (!aspects.TryGetValue("season", out var seasonValue) || seasonValue < 1)
                {
                    aspects["season"] = 1;
                }

                resolved = new CardLikeDefinition
                {
                    id = season.id ?? definitionId,
                    label = string.IsNullOrWhiteSpace(season.label) ? (season.id ?? definitionId) : season.label,
                    icon = season.icon ?? string.Empty,
                    tags = tags.OrderBy(item => item, StringComparer.Ordinal).ToList(),
                    aspects = aspects,
                    lifetimeSec = 0f,
                    decayTo = string.Empty,
                    isSeason = true,
                    isInfluence = false
                };
                return true;
            }

            if (!TryGetInfluence(definitionId, out var influence))
            {
                return false;
            }

            var influenceTags = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tag in influence.tags ?? new List<string>())
            {
                if (!string.IsNullOrWhiteSpace(tag))
                {
                    influenceTags.Add(tag);
                }
            }

            influenceTags.Add("influence");

            var influenceAspects = influence.aspects != null
                ? new Dictionary<string, int>(influence.aspects, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal);
            if (!influenceAspects.TryGetValue("tier", out var tierAspect))
            {
                tierAspect = 0;
            }

            if (tierAspect <= 0)
            {
                influenceAspects["tier"] = Math.Max(1, influence.tier);
            }

            if (_influenceGroupById.TryGetValue(definitionId, out var influenceGroup)
                && !string.IsNullOrWhiteSpace(influenceGroup))
            {
                if (!influenceAspects.ContainsKey(influenceGroup))
                {
                    influenceAspects[influenceGroup] = Math.Max(1, influence.tier);
                }
            }

            resolved = new CardLikeDefinition
            {
                id = influence.id ?? definitionId,
                label = string.IsNullOrWhiteSpace(influence.label) ? (influence.id ?? definitionId) : influence.label,
                icon = influence.icon ?? string.Empty,
                tags = influenceTags.OrderBy(item => item, StringComparer.Ordinal).ToList(),
                aspects = influenceAspects,
                lifetimeSec = influence.durationSec < 0f ? 0f : influence.durationSec,
                decayTo = influence.decayTo ?? string.Empty,
                influenceGroup = _influenceGroupById.TryGetValue(definitionId, out var groupName)
                    ? groupName
                    : string.Empty,
                influenceTier = Math.Max(1, influence.tier),
                isSeason = false,
                isInfluence = true
            };
            return true;
        }

        public bool ResolveCardLikeAsCardDefinition(string definitionId, out CardDefinition definition)
        {
            definition = null;
            if (!ResolveCardLike(definitionId, out var resolved))
            {
                return false;
            }

            if (!resolved.isSeason && TryGetCard(definitionId, out var card))
            {
                definition = card;
                return true;
            }

            definition = new CardDefinition
            {
                id = resolved.id ?? definitionId,
                label = string.IsNullOrWhiteSpace(resolved.label) ? definitionId : resolved.label,
                description = resolved.isSeason ? "Time Passes season card." : string.Empty,
                icon = resolved.icon ?? string.Empty,
                tags = resolved.tags != null ? new List<string>(resolved.tags) : new List<string>(),
                aspects = resolved.aspects != null
                    ? new Dictionary<string, int>(resolved.aspects, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = resolved.isInfluence,
                maxStack = resolved.isInfluence ? 99 : 1,
                lifetimeSec = resolved.lifetimeSec < 0f ? 0f : resolved.lifetimeSec,
                decayTo = resolved.decayTo ?? string.Empty
            };

            return true;
        }

        public bool TryGetInfluence(string influenceId, out InfluenceTierDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(influenceId))
            {
                return false;
            }

            return InfluencesById.TryGetValue(influenceId, out definition);
        }

        public bool TryGetInfluenceGroupTier(string group, int tier, out InfluenceTierDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(group) || tier <= 0)
            {
                return false;
            }

            if (!_influencesByGroupAndTier.TryGetValue(group, out var byTier))
            {
                return false;
            }

            return byTier.TryGetValue(tier, out definition);
        }

        public bool TryGetInfluenceGroup(string influenceId, out string group)
        {
            group = string.Empty;
            if (string.IsNullOrWhiteSpace(influenceId))
            {
                return false;
            }

            return _influenceGroupById.TryGetValue(influenceId, out group);
        }

        public string GetSeasonDeckId()
        {
            return World != null ? World.seasonDeckId ?? string.Empty : string.Empty;
        }
    }
}
