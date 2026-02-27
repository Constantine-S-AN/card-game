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
    public sealed class SeasonGatedRecipesEditModeTests
    {
        private const string CalmRecipeId = "study_calm_lore_consolidate";
        private const string PressureRecipeId = "study_pressure_lore_friction";

        [Test]
        public void SeasonGate_CalmRecipe_DoesNotMatch_WhenNotCalm()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(3201));
            var inputs = BuildStudyInputs("season_pressure");

            Assert.IsFalse(engine.MatchesRecipeById(CalmRecipeId, inputs));
        }

        [Test]
        public void SeasonGate_CalmRecipe_Matches_WhenCalm()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(3202));
            var inputs = BuildStudyInputs("season_calm");

            Assert.IsTrue(engine.MatchesRecipeById(CalmRecipeId, inputs));
            Assert.AreEqual(CalmRecipeId, engine.FindBestRecipeId("study", inputs));
        }

        [Test]
        public void SeasonGate_PressureRecipe_DoesNotMatch_WhenNotPressure()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(3203));
            var inputs = BuildStudyInputs("season_calm");

            Assert.IsFalse(engine.MatchesRecipeById(PressureRecipeId, inputs));
        }

        [Test]
        public void SeasonGate_PressureRecipe_Matches_WhenPressure()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(3204));
            var inputs = BuildStudyInputs("season_pressure");

            Assert.IsTrue(engine.MatchesRecipeById(PressureRecipeId, inputs));
            Assert.AreEqual(PressureRecipeId, engine.FindBestRecipeId("study", inputs));
        }

        [Test]
        public void SeasonGate_Determinism_SameSeasonSameResult()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var rngA = new SeededRng(3205);
            var rngB = new SeededRng(3205);
            var engineA = new RecipeEngine(content, _ => true, rngA);
            var engineB = new RecipeEngine(content, _ => true, rngB);
            var inputs = BuildStudyInputs("season_calm");

            var resultA = engineA.Resolve("study", inputs);
            var resultB = engineB.Resolve("study", inputs);

            Assert.AreEqual(CalmRecipeId, resultA.matchedRecipeId);
            Assert.AreEqual(resultA.matchedRecipeId, resultB.matchedRecipeId);
            Assert.AreEqual(resultA.spawned.Count, resultB.spawned.Count);
            if (resultA.spawned.Count > 0)
            {
                Assert.AreEqual(resultA.spawned[0].defId, resultB.spawned[0].defId);
                Assert.AreEqual(resultA.spawned[0].count, resultB.spawned[0].count);
            }

            Assert.AreEqual(rngA.GetState().callCount, rngB.GetState().callCount);
            Assert.That(rngA.NextFloat(), Is.EqualTo(rngB.NextFloat()));
        }

        private static IReadOnlyList<RecipeInputSlot> BuildStudyInputs(string seasonId)
        {
            var slots = new List<RecipeInputSlot>
            {
                new()
                {
                    slotId = "subject",
                    card = BuildCard("subject_1", "lore")
                },
                new()
                {
                    slotId = "tool",
                    card = BuildCard("tool_1", "tool_pen")
                },
                new()
                {
                    slotId = "season",
                    card = BuildCard("season_1", seasonId)
                }
            };

            return slots
                .OrderBy(slot => slot?.card?.instanceId ?? string.Empty, StringComparer.Ordinal)
                .ToList();
        }

        private static CardInstance BuildCard(string instanceId, string definitionId)
        {
            return new CardInstance
            {
                instanceId = instanceId,
                defId = definitionId,
                stackCount = 1,
                remainingLifetime = 0f,
                state = CardRuntimeState.Idle,
                position = Vector2.zero,
                sourceType = "test",
                sourceId = "t32"
            };
        }
    }
}
