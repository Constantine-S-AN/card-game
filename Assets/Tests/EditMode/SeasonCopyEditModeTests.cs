using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class SeasonCopyEditModeTests
    {
        private const string SeasonId = "season_alpha";
        private const string BookId = "book_note";
        private const string StudyVerbId = "study";
        private const string RecipeId = "study_consume_season";
        private const string BookInstanceId = "book_1";
        private const string SeasonCopyInstanceId = "season_copy_1";
        private static readonly IReadOnlyList<string> SeasonTagPriority = new[] { "season" };

        [Test]
        public void SeasonCopy_CopyIsGeneratedOrIdentifiable()
        {
            var context = BuildContext();
            var original = GetOriginalSeasonCard(context.table, context.worldLoop);

            Assert.AreEqual("time_passes", original.sourceType);
            Assert.AreEqual(CardRuntimeState.Locked, original.state);

            var copy = SpawnSeasonCopy(context.table, context.worldLoop, SeasonCopyInstanceId);
            Assert.NotNull(copy);
            Assert.AreEqual("time_passes_copy", copy.sourceType);
            Assert.AreEqual(SeasonId, copy.defId);

            Assert.IsTrue(context.content.ResolveCardLike(copy.defId, out var cardLike));
            CollectionAssert.Contains(cardLike.tags, "season");
        }

        [Test]
        public void SeasonCopy_CopyCanBeConsumedByRecipe()
        {
            var context = BuildContext();
            var copy = SpawnSeasonCopy(context.table, context.worldLoop, SeasonCopyInstanceId);
            Assert.NotNull(copy);

            var candidate = SelectConsumableSeason(context.table);
            Assert.NotNull(candidate);
            Assert.AreEqual(copy.instanceId, candidate.instanceId);

            var result = ResolveAndApplySeasonConsumption(context.recipeEngine, context.table, context.book, candidate);
            Assert.AreEqual(RecipeId, result.matchedRecipeId);
            CollectionAssert.Contains(result.consumedInstanceIds, copy.instanceId);
            Assert.IsFalse(context.table.TryGetCard(copy.instanceId, out _), "Season copy should be removed after consume.");
        }

        [Test]
        public void SeasonCopy_OriginalCannotBeConsumed()
        {
            var context = BuildContext();
            var original = GetOriginalSeasonCard(context.table, context.worldLoop);

            var candidate = SelectConsumableSeason(context.table);
            Assert.IsNull(candidate, "Locked time_passes season should not be a consumable candidate.");

            var result = ResolveAndApplySeasonConsumption(context.recipeEngine, context.table, context.book, candidate);
            Assert.IsTrue(string.IsNullOrWhiteSpace(result.matchedRecipeId), "Recipe should not match without a consumable season input.");
            CollectionAssert.DoesNotContain(result.consumedInstanceIds, original.instanceId);
            Assert.IsTrue(context.table.TryGetCard(original.instanceId, out var stillOriginal));
            Assert.AreEqual(CardRuntimeState.Locked, stillOriginal.state);
        }

        [Test]
        public void SeasonCopy_OriginalRemainsAfterRecipeUsingCopy()
        {
            var context = BuildContext();
            var original = GetOriginalSeasonCard(context.table, context.worldLoop);
            var copy = SpawnSeasonCopy(context.table, context.worldLoop, SeasonCopyInstanceId);
            Assert.NotNull(copy);

            var candidate = SelectConsumableSeason(context.table);
            Assert.NotNull(candidate);

            var result = ResolveAndApplySeasonConsumption(context.recipeEngine, context.table, context.book, candidate);
            CollectionAssert.Contains(result.consumedInstanceIds, copy.instanceId);
            Assert.IsTrue(context.table.TryGetCard(original.instanceId, out var remainingOriginal));
            Assert.AreEqual("time_passes", remainingOriginal.sourceType);
            Assert.AreEqual(CardRuntimeState.Locked, remainingOriginal.state);
        }

        [Test]
        public void SeasonCopy_SaveLoad_PreservesOriginalAndCopySemantics()
        {
            var context = BuildContext();
            var original = GetOriginalSeasonCard(context.table, context.worldLoop);
            var copy = SpawnSeasonCopy(context.table, context.worldLoop, SeasonCopyInstanceId);
            Assert.NotNull(copy);

            SaveData loaded = null;
            var save = new SaveSystem(
                () => context.table.AllCards,
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                worldStateProvider: () => context.worldLoop.CreateSaveState(),
                rngStateProvider: () => context.recipeRng.GetState());

            try
            {
                save.Save();
                Assert.IsTrue(save.Load());
                Assert.NotNull(loaded);
                Assert.NotNull(loaded.worldState);

                var restoredTable = new TableSystem(context.content);
                foreach (var card in (loaded.cards ?? new List<CardSave>())
                             .Where(item => item != null)
                             .OrderBy(item => item.instanceId ?? string.Empty, StringComparer.Ordinal))
                {
                    restoredTable.SpawnCard(
                        card.defId,
                        card.position.ToUnity(),
                        card.stackCount,
                        card.instanceId,
                        card.remainingLifetime,
                        card.state,
                        card.sourceType,
                        card.sourceId,
                        card.overridesDelta);
                }

                var restoredManager = BuildDeckManager(context.content, restoredTable);
                var restoredWorldLoop = new WorldLoopSystem(
                    context.content,
                    restoredTable,
                    restoredManager,
                    () => Vector2.zero,
                    new EventBus(),
                    new SeededRng(7777));
                restoredWorldLoop.ApplySaveState(loaded.worldState);

                var restoredOriginalId = loaded.worldState.timePassesSeasonCardInstanceId;
                Assert.IsFalse(string.IsNullOrWhiteSpace(restoredOriginalId));
                Assert.IsTrue(restoredTable.TryGetCard(restoredOriginalId, out var restoredOriginal));
                Assert.AreEqual("time_passes", restoredOriginal.sourceType);
                Assert.AreEqual(CardRuntimeState.Locked, restoredOriginal.state);
                Assert.AreEqual(original.instanceId, restoredOriginal.instanceId);

                Assert.IsTrue(restoredTable.TryGetCard(BookInstanceId, out var restoredBook));
                var restoredCandidate = SelectConsumableSeason(restoredTable);
                Assert.NotNull(restoredCandidate);
                Assert.AreEqual(copy.instanceId, restoredCandidate.instanceId);
                Assert.AreEqual("time_passes_copy", restoredCandidate.sourceType);

                var restoredEngine = new RecipeEngine(context.content, _ => true, new SeededRng(2026));
                var result = ResolveAndApplySeasonConsumption(restoredEngine, restoredTable, restoredBook, restoredCandidate);
                CollectionAssert.Contains(result.consumedInstanceIds, restoredCandidate.instanceId);
                CollectionAssert.DoesNotContain(result.consumedInstanceIds, restoredOriginal.instanceId);
                Assert.IsTrue(restoredTable.TryGetCard(restoredOriginal.instanceId, out _));
                Assert.IsFalse(restoredTable.TryGetCard(restoredCandidate.instanceId, out _));
            }
            finally
            {
                if (File.Exists(save.SavePath))
                {
                    File.Delete(save.SavePath);
                }
            }
        }

        [Test]
        public void SeasonCopy_Determinism_SameSetupSameOutcome()
        {
            var first = RunScenarioDigest();
            var second = RunScenarioDigest();
            Assert.AreEqual(first, second);
        }

        private static string RunScenarioDigest()
        {
            var context = BuildContext();
            var copy = SpawnSeasonCopy(context.table, context.worldLoop, SeasonCopyInstanceId);
            var candidate = SelectConsumableSeason(context.table);
            var result = ResolveAndApplySeasonConsumption(context.recipeEngine, context.table, context.book, candidate);

            var consumed = (result.consumedInstanceIds ?? new List<string>())
                .OrderBy(item => item ?? string.Empty, StringComparer.Ordinal)
                .ToList();
            var remaining = DescribeCardsByInstanceId(context.table);
            return $"{result.matchedRecipeId}|{string.Join(",", consumed)}|{string.Join(",", remaining)}|copy={copy.instanceId}";
        }

        private static RecipeResult ResolveAndApplySeasonConsumption(
            RecipeEngine engine,
            TableSystem table,
            CardInstance book,
            CardInstance seasonCandidate)
        {
            var result = engine.Resolve(StudyVerbId, BuildStudyInputs(book, seasonCandidate));
            foreach (var consumedId in (result.consumedInstanceIds ?? new List<string>())
                         .OrderBy(item => item ?? string.Empty, StringComparer.Ordinal))
            {
                table.DestroyCard(consumedId);
            }

            return result;
        }

        private static List<RecipeInputSlot> BuildStudyInputs(CardInstance book, CardInstance season)
        {
            return new List<RecipeInputSlot>
            {
                new()
                {
                    slotId = "subject",
                    card = book
                },
                new()
                {
                    slotId = "season",
                    card = season
                }
            };
        }

        private static CardInstance SelectConsumableSeason(TableSystem table)
        {
            return table.FindFirstIdleByTagPriority(SeasonTagPriority);
        }

        private static CardInstance GetOriginalSeasonCard(TableSystem table, WorldLoopSystem worldLoop)
        {
            var state = worldLoop.CreateSaveState();
            Assert.IsFalse(string.IsNullOrWhiteSpace(state.timePassesSeasonCardInstanceId));
            Assert.IsTrue(table.TryGetCard(state.timePassesSeasonCardInstanceId, out var original));
            return original;
        }

        private static CardInstance SpawnSeasonCopy(
            TableSystem table,
            WorldLoopSystem worldLoop,
            string instanceId)
        {
            var state = worldLoop.CreateSaveState();
            Assert.IsFalse(string.IsNullOrWhiteSpace(state.currentSeasonId));
            return table.SpawnCard(
                state.currentSeasonId,
                new Vector2(64f, 24f),
                explicitInstanceId: instanceId,
                sourceType: "time_passes_copy",
                sourceId: state.currentSeasonId);
        }

        private static List<string> DescribeCardsByInstanceId(TableSystem table)
        {
            return table.AllCards
                .Where(card => card != null)
                .OrderBy(card => card.instanceId ?? string.Empty, StringComparer.Ordinal)
                .Select(card => $"{card.instanceId}:{card.defId}:{card.state}:{card.sourceType}")
                .ToList();
        }

        private static TestContext BuildContext()
        {
            var content = BuildContent();
            var table = new TableSystem(content);
            var deckManager = BuildDeckManager(content, table);
            var worldLoop = new WorldLoopSystem(
                content,
                table,
                deckManager,
                () => Vector2.zero,
                new EventBus(),
                new SeededRng(7777));
            worldLoop.Update(0f);

            var book = table.SpawnCard(
                BookId,
                new Vector2(-48f, 8f),
                explicitInstanceId: BookInstanceId,
                sourceType: "test",
                sourceId: "season_copy_tests");

            var recipeRng = new SeededRng(2026);
            var recipeEngine = new RecipeEngine(content, _ => true, recipeRng);
            return new TestContext(content, table, worldLoop, recipeEngine, recipeRng, book);
        }

        private static DeckManager BuildDeckManager(ContentDatabase content, TableSystem table)
        {
            return new DeckManager(
                content,
                table,
                new Rect(-16f, -16f, 32f, 32f),
                () => new Dictionary<string, int>(StringComparer.Ordinal),
                () => table.AllCards,
                _ => true,
                new EventBus(),
                (defId, position, sourceType, sourceId) =>
                    table.SpawnCard(defId, position, sourceType: sourceType, sourceId: sourceId),
                rng: new SeededRng(4444));
        }

        private static ContentDatabase BuildContent()
        {
            var cardsById = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                [BookId] = new CardDefinition
                {
                    id = BookId,
                    label = "Book",
                    tags = new List<string> { "book" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["insight"] = 1
                    },
                    stackable = false,
                    maxStack = 1
                }
            };

            var verbsById = new Dictionary<string, VerbDefinition>(StringComparer.Ordinal)
            {
                [StudyVerbId] = new VerbDefinition
                {
                    id = StudyVerbId,
                    label = "Study",
                    durationSec = 5f,
                    slots = new List<SlotDefinition>
                    {
                        new()
                        {
                            id = "subject",
                            label = "Subject",
                            requiredTagsAny = new List<string> { "book" },
                            maxCards = 1
                        },
                        new()
                        {
                            id = "season",
                            label = "Season",
                            requiredTagsAny = new List<string> { "season" },
                            minAspects = new Dictionary<string, int>(StringComparer.Ordinal)
                            {
                                ["season"] = 1
                            },
                            maxCards = 1
                        }
                    }
                }
            };

            var recipesById = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal)
            {
                [RecipeId] = new RecipeDefinition
                {
                    id = RecipeId,
                    verbId = StudyVerbId,
                    label = "Consume Season",
                    priority = 100,
                    requiresTagsAll = new List<string> { "book", "season" },
                    consume = new ConsumeRules
                    {
                        byTag = new List<string> { "season" },
                        byId = new List<string>(),
                        keepRest = true
                    },
                    outputs = new List<OutputEntry>(),
                    successOutputs = new List<OutputEntry>(),
                    failureOutputs = new List<OutputEntry>()
                }
            };

            var decksById = new Dictionary<string, DeckDefinition>(StringComparer.Ordinal)
            {
                ["seasons"] = new DeckDefinition
                {
                    id = "seasons",
                    type = "seasons",
                    label = "Season Deck",
                    drawEverySec = 9999f,
                    entries = new List<DeckEntry>
                    {
                        new()
                        {
                            cardId = SeasonId,
                            weight = 1,
                            min = 1,
                            max = 1
                        }
                    }
                }
            };

            var world = new WorldDefinition
            {
                seasonDeckId = "seasons",
                startSeasonId = SeasonId,
                defaultSeasonDurationSec = 20f
            };

            var seasonsById = new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal)
            {
                [SeasonId] = new SeasonDefinition
                {
                    id = SeasonId,
                    label = "Alpha Season",
                    durationSec = 20f,
                    tags = new List<string> { "season", "calm" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["season"] = 1,
                        ["calm"] = 1
                    },
                    activeDecks = new List<SeasonDeckBinding>(),
                    onStartOutputs = new List<OutputEntry>(),
                    onExpireOutputs = new List<OutputEntry>()
                }
            };

            return new ContentDatabase(
                cardsById,
                verbsById,
                recipesById,
                decksById,
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                world,
                seasonsById);
        }

        private sealed class TestContext
        {
            public TestContext(
                ContentDatabase content,
                TableSystem table,
                WorldLoopSystem worldLoop,
                RecipeEngine recipeEngine,
                SeededRng recipeRng,
                CardInstance book)
            {
                this.content = content;
                this.table = table;
                this.worldLoop = worldLoop;
                this.recipeEngine = recipeEngine;
                this.recipeRng = recipeRng;
                this.book = book;
            }

            public ContentDatabase content { get; }
            public TableSystem table { get; }
            public WorldLoopSystem worldLoop { get; }
            public RecipeEngine recipeEngine { get; }
            public SeededRng recipeRng { get; }
            public CardInstance book { get; }
        }
    }
}
