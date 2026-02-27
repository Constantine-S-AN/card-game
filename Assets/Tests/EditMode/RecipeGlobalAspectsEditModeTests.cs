using System;
using System.Collections.Generic;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class RecipeGlobalAspectsEditModeTests
    {
        [Test]
        public void Recipe_RequiresGlobalAspects_NotMet_NoMatch()
        {
            var content = BuildContent();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(7));

            var result = engine.Resolve("study", Array.Empty<RecipeInputSlot>(), new Dictionary<string, int>(StringComparer.Ordinal));

            Assert.AreEqual("recipe_fallback", result.matchedRecipeId);
        }

        [Test]
        public void Recipe_RequiresGlobalAspects_Met_Matches()
        {
            var content = BuildContent();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(11));
            var globalAspects = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["demo_gate"] = 1
            };

            var result = engine.Resolve("study", Array.Empty<RecipeInputSlot>(), globalAspects);

            Assert.AreEqual("recipe_gated", result.matchedRecipeId);
        }

        [Test]
        public void Recipe_RequiresGlobalAspects_Preview_ReflectsGate()
        {
            var content = BuildContent();
            var engine = new RecipeEngine(content, _ => true, new SeededRng(13));

            var withoutGate = engine.Preview(
                "study",
                Array.Empty<RecipeInputSlot>(),
                new Dictionary<string, int>(StringComparer.Ordinal));
            var withGate = engine.Preview(
                "study",
                Array.Empty<RecipeInputSlot>(),
                new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["demo_gate"] = 1
                });

            Assert.IsTrue(withoutGate.hasMatch);
            Assert.IsTrue(withGate.hasMatch);
            Assert.AreEqual("recipe_fallback", withoutGate.bestMatchRecipeId);
            Assert.AreEqual("recipe_gated", withGate.bestMatchRecipeId);
        }

        [Test]
        public void Recipe_RequiresGlobalAspects_Determinism_NoRngConsumption()
        {
            var content = BuildContent();
            var rngA = new SeededRng(17);
            var rngB = new SeededRng(17);
            var engineA = new RecipeEngine(content, _ => true, rngA);
            var engineB = new RecipeEngine(content, _ => true, rngB);

            var noGateA = engineA.Resolve(
                "study",
                Array.Empty<RecipeInputSlot>(),
                new Dictionary<string, int>(StringComparer.Ordinal));
            var gateA = engineA.Resolve(
                "study",
                Array.Empty<RecipeInputSlot>(),
                new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["demo_gate"] = 1
                });

            var noGateB = engineB.Resolve(
                "study",
                Array.Empty<RecipeInputSlot>(),
                new Dictionary<string, int>(StringComparer.Ordinal));
            var gateB = engineB.Resolve(
                "study",
                Array.Empty<RecipeInputSlot>(),
                new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["demo_gate"] = 1
                });

            Assert.AreEqual("recipe_fallback", noGateA.matchedRecipeId);
            Assert.AreEqual("recipe_gated", gateA.matchedRecipeId);
            Assert.AreEqual(noGateA.matchedRecipeId, noGateB.matchedRecipeId);
            Assert.AreEqual(gateA.matchedRecipeId, gateB.matchedRecipeId);
            Assert.AreEqual(rngA.GetState().callCount, rngB.GetState().callCount);
            Assert.That(rngA.NextFloat(), Is.EqualTo(rngB.NextFloat()));
        }

        private static ContentDatabase BuildContent()
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["gated_result"] = Card("gated_result"),
                ["fallback_result"] = Card("fallback_result")
            };

            var verbs = new Dictionary<string, VerbDefinition>(StringComparer.Ordinal)
            {
                ["study"] = new()
                {
                    id = "study",
                    label = "Study",
                    slots = new List<SlotDefinition>()
                }
            };

            var recipes = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal)
            {
                ["recipe_gated"] = new()
                {
                    id = "recipe_gated",
                    verbId = "study",
                    label = "Gated",
                    priority = 100,
                    requiresGlobalAspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["demo_gate"] = 1
                    },
                    consume = new ConsumeRules
                    {
                        byTag = new List<string>(),
                        byId = new List<string>(),
                        keepRest = true
                    },
                    outputs = new List<OutputEntry>
                    {
                        new()
                        {
                            id = "gated_result",
                            weight = 1,
                            min = 1,
                            max = 1
                        }
                    }
                },
                ["recipe_fallback"] = new()
                {
                    id = "recipe_fallback",
                    verbId = "study",
                    label = "Fallback",
                    priority = 1,
                    consume = new ConsumeRules
                    {
                        byTag = new List<string>(),
                        byId = new List<string>(),
                        keepRest = true
                    },
                    outputs = new List<OutputEntry>
                    {
                        new()
                        {
                            id = "fallback_result",
                            weight = 1,
                            min = 1,
                            max = 1
                        }
                    }
                }
            };

            return new ContentDatabase(
                cards,
                verbs,
                recipes,
                new Dictionary<string, DeckDefinition>(StringComparer.Ordinal),
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                new WorldDefinition(),
                new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal));
        }

        private static CardDefinition Card(string id)
        {
            return new CardDefinition
            {
                id = id,
                label = id,
                tags = new List<string>(),
                aspects = new Dictionary<string, int>(StringComparer.Ordinal),
                stackable = true,
                maxStack = 99
            };
        }
    }
}
