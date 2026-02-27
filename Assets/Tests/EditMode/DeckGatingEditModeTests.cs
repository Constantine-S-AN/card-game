using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class DeckGatingEditModeTests
    {
        [Test]
        public void DeckGating_BlockedByLossTag_ShouldNotInject()
        {
            var content = BuildDeckContent();
            var table = new TableSystem(content);
            var drawCount = 0;
            var manager = BuildDeckManager(content, table, new SeededRng(101), () => drawCount += 1);

            table.SpawnCard("loss_marker", Vector2.zero, explicitInstanceId: "loss_1");
            manager.Update(2f);

            Assert.AreEqual(0, drawCount);
            Assert.AreEqual(0, CountCards(table, "timer_card"));
        }

        [Test]
        public void DeckGating_BlockedByLossTag_ShouldNotDecrementCountdown()
        {
            var content = BuildDeckContent();
            var table = new TableSystem(content);
            var manager = BuildDeckManager(content, table, new SeededRng(202));

            var countdownBeforeBlock = GetDeckCountdown(manager);
            table.SpawnCard("loss_marker", Vector2.zero, explicitInstanceId: "loss_1");
            manager.Update(0.6f);

            Assert.That(GetDeckCountdown(manager), Is.EqualTo(countdownBeforeBlock).Within(0.0001f));
        }

        [Test]
        public void DeckGating_Unblocked_ResumesCountdownFromSameValue()
        {
            var content = BuildDeckContent();
            var table = new TableSystem(content);
            var drawCount = 0;
            var manager = BuildDeckManager(content, table, new SeededRng(303), () => drawCount += 1);

            manager.Update(0.4f);
            var countdownBeforeBlockedPhase = GetDeckCountdown(manager);

            table.SpawnCard("loss_marker", Vector2.zero, explicitInstanceId: "loss_1");
            manager.Update(3f);
            Assert.That(GetDeckCountdown(manager), Is.EqualTo(countdownBeforeBlockedPhase).Within(0.0001f));

            table.DestroyCard("loss_1");
            manager.Update(0.59f);
            Assert.AreEqual(0, drawCount);

            manager.Update(0.02f);
            Assert.AreEqual(1, drawCount);
        }

        [Test]
        public void DeckGating_BlockedThenUnblocked_InjectionOccursAtExpectedTime()
        {
            var content = BuildDeckContent();
            var table = new TableSystem(content);
            var drawCount = 0;
            var manager = BuildDeckManager(content, table, new SeededRng(404), () => drawCount += 1);

            var initialCountdown = GetDeckCountdown(manager);
            table.SpawnCard("trouble", Vector2.zero, explicitInstanceId: "trouble_1");
            manager.Update(5f);

            Assert.That(GetDeckCountdown(manager), Is.EqualTo(initialCountdown).Within(0.0001f));
            Assert.AreEqual(0, drawCount);

            table.DestroyCard("trouble_1");
            manager.Update(0.99f);
            Assert.AreEqual(0, drawCount);

            manager.Update(0.02f);
            Assert.AreEqual(1, drawCount);
        }

        [Test]
        public void DeckGating_SaveLoad_WhenBlocked_CountdownDoesNotAdvanceAndStillBlocked()
        {
            var content = BuildDeckContent();
            var table = new TableSystem(content);
            var originalDrawCount = 0;
            var originalManager = BuildDeckManager(content, table, new SeededRng(505), () => originalDrawCount += 1);

            originalManager.Update(0.3f);
            var countdownAtSave = GetDeckCountdown(originalManager);
            table.SpawnCard("raid", Vector2.zero, explicitInstanceId: "raid_1");
            originalManager.Update(2f);

            Assert.That(GetDeckCountdown(originalManager), Is.EqualTo(countdownAtSave).Within(0.0001f));
            Assert.AreEqual(0, originalDrawCount);

            var savedDeckState = originalManager.ExportState();
            var resumedDrawCount = 0;
            var resumedManager = BuildDeckManager(content, table, new SeededRng(606), () => resumedDrawCount += 1);
            resumedManager.ImportState(savedDeckState);

            resumedManager.Update(2f);
            Assert.That(GetDeckCountdown(resumedManager), Is.EqualTo(countdownAtSave).Within(0.0001f));
            Assert.AreEqual(0, resumedDrawCount);

            table.DestroyCard("raid_1");
            resumedManager.Update(0.69f);
            Assert.AreEqual(0, resumedDrawCount);

            resumedManager.Update(0.02f);
            Assert.AreEqual(1, resumedDrawCount);
        }

        [Test]
        public void DeckGating_RunStateEnding_BlocksInjection()
        {
            var content = BuildDeckContent();
            var table = new TableSystem(content);
            var drawCount = 0;
            var isEnding = true;
            var manager = BuildDeckManager(
                content,
                table,
                new SeededRng(707),
                () => drawCount += 1,
                () => isEnding);

            var countdownBeforeBlock = GetDeckCountdown(manager);
            manager.Update(2f);

            Assert.AreEqual(0, drawCount);
            Assert.That(GetDeckCountdown(manager), Is.EqualTo(countdownBeforeBlock).Within(0.0001f));

            isEnding = false;
            manager.Update(1.01f);
            Assert.AreEqual(1, drawCount);
        }

        private static float GetDeckCountdown(DeckManager manager)
        {
            return manager.ExportState()
                .First(state => string.Equals(state.deckId, "timer_deck", StringComparison.Ordinal))
                .countdownSec;
        }

        private static int CountCards(TableSystem table, string definitionId)
        {
            return OrderedCards(table)
                .Count(card => string.Equals(card.defId, definitionId, StringComparison.Ordinal));
        }

        private static IReadOnlyList<CardInstance> OrderedCards(TableSystem table)
        {
            return table.AllCards
                .Where(card => card != null)
                .OrderBy(card => card.instanceId ?? string.Empty, StringComparer.Ordinal)
                .ToList();
        }

        private static DeckManager BuildDeckManager(
            ContentDatabase content,
            TableSystem table,
            SeededRng rng,
            Action onSpawn = null,
            Func<bool> isInjectionBlockedByExternalState = null)
        {
            return new DeckManager(
                content,
                table,
                new Rect(-20f, -20f, 40f, 40f),
                () => new Dictionary<string, int>(StringComparer.Ordinal),
                () => table.AllCards,
                _ => true,
                new EventBus(),
                (cardId, position, sourceType, sourceId) =>
                {
                    onSpawn?.Invoke();
                    return table.SpawnCard(cardId, position, sourceType: sourceType, sourceId: sourceId);
                },
                rng,
                isInjectionBlockedByExternalState);
        }

        private static ContentDatabase BuildDeckContent()
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["timer_card"] = BuildCardDefinition("timer_card", Array.Empty<string>()),
                ["loss_marker"] = BuildCardDefinition("loss_marker", new[] { "loss" }),
                ["trouble"] = BuildCardDefinition("trouble", new[] { "hazard", "pressure" }),
                ["raid"] = BuildCardDefinition("raid", new[] { "raid", "loss" })
            };

            var decks = new Dictionary<string, DeckDefinition>(StringComparer.Ordinal)
            {
                ["timer_deck"] = new DeckDefinition
                {
                    id = "timer_deck",
                    type = "cards",
                    label = "Timer Deck",
                    drawEverySec = 1f,
                    cooldownSec = 0f,
                    entries = new List<DeckEntry>
                    {
                        new()
                        {
                            cardId = "timer_card",
                            weight = 1,
                            min = 1,
                            max = 1
                        }
                    }
                }
            };

            return new ContentDatabase(
                cards,
                new Dictionary<string, VerbDefinition>(StringComparer.Ordinal),
                new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal),
                decks,
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal));
        }

        private static CardDefinition BuildCardDefinition(string id, IReadOnlyCollection<string> tags)
        {
            return new CardDefinition
            {
                id = id,
                label = id,
                description = string.Empty,
                icon = id,
                tags = tags != null ? tags.ToList() : new List<string>(),
                aspects = new Dictionary<string, int>(StringComparer.Ordinal),
                hiddenAspects = new List<string>(),
                revealIfAnyTagsOnTable = new List<string>(),
                revealIfGlobalAspects = new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = true,
                maxStack = 99,
                lifetimeSec = 0f,
                decayTo = string.Empty
            };
        }
    }
}
