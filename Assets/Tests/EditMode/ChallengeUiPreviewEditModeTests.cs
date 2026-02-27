using System;
using System.Collections.Generic;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using CultistTech.Runtime.UI;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class ChallengeUiPreviewEditModeTests
    {
        [Test]
        public void ChallengeUI_Preview_ShowsPercent_WhenChallengesPresent()
        {
            var recipe = BuildRecipe("recipe_ui_percent", difficulty: 3);
            var content = BuildContent(recipe, subjectInsight: 2);
            var rng = new SeededRng(20260227);
            var engine = new RecipeEngine(content, _ => true, rng);
            var subject = BuildSubject("subject_ui_percent");

            var preview = engine.Preview("study", BuildInputs(subject));

            Assert.IsTrue(preview.hasMatch);
            Assert.That(preview.challengeSuccessRate, Is.EqualTo(2f / 3f).Within(0.0001f));
            Assert.AreEqual("Success: 67%", StationView.BuildChallengeSuccessPreviewText(true, preview.challengeSuccessRate));
        }

        [Test]
        public void ChallengeUI_Preview_DoesNotAdvanceRngState()
        {
            var recipe = BuildRecipe("recipe_ui_rng", difficulty: 2);
            var content = BuildContent(recipe, subjectInsight: 1);
            var rng = new SeededRng(9090);
            var control = new SeededRng(9090);
            var engine = new RecipeEngine(content, _ => true, rng);
            var subject = BuildSubject("subject_ui_rng");
            var callCountBefore = rng.GetState().callCount;

            var preview = engine.Preview("study", BuildInputs(subject));
            var successText = StationView.BuildChallengeSuccessPreviewText(true, preview.challengeSuccessRate);
            var callCountAfter = rng.GetState().callCount;

            Assert.IsTrue(preview.hasMatch);
            Assert.AreEqual("Success: 50%", successText);
            Assert.AreEqual(callCountBefore, callCountAfter);
            Assert.That(rng.NextFloat(), Is.EqualTo(control.NextFloat()));
        }

        private static RecipeDefinition BuildRecipe(string recipeId, int difficulty)
        {
            return new RecipeDefinition
            {
                id = recipeId,
                verbId = "study",
                label = recipeId,
                priority = 100,
                challenges = new List<ChallengeDefinition>
                {
                    new()
                    {
                        aspectKey = "insight",
                        difficulty = difficulty
                    }
                },
                outputs = new List<OutputEntry> { Output("out_legacy") },
                successOutputs = new List<OutputEntry> { Output("out_success") },
                failureOutputs = new List<OutputEntry> { Output("out_failure") },
                consume = new ConsumeRules
                {
                    keepRest = true
                }
            };
        }

        private static CardInstance BuildSubject(string instanceId)
        {
            return new CardInstance
            {
                instanceId = instanceId,
                defId = "subject_card"
            };
        }

        private static List<RecipeInputSlot> BuildInputs(CardInstance subject)
        {
            return new List<RecipeInputSlot>
            {
                new()
                {
                    slotId = "subject",
                    card = subject
                }
            };
        }

        private static OutputEntry Output(string cardId)
        {
            return new OutputEntry
            {
                id = cardId,
                min = 1,
                max = 1,
                weight = 1
            };
        }

        private static ContentDatabase BuildContent(RecipeDefinition recipe, int subjectInsight)
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["subject_card"] = new CardDefinition
                {
                    id = "subject_card",
                    label = "Subject",
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["insight"] = subjectInsight
                    },
                    tags = new List<string> { "subject" }
                },
                ["out_success"] = new CardDefinition
                {
                    id = "out_success",
                    label = "Success"
                },
                ["out_failure"] = new CardDefinition
                {
                    id = "out_failure",
                    label = "Failure"
                },
                ["out_legacy"] = new CardDefinition
                {
                    id = "out_legacy",
                    label = "Legacy"
                }
            };

            var verbs = new Dictionary<string, VerbDefinition>(StringComparer.Ordinal)
            {
                ["study"] = new VerbDefinition
                {
                    id = "study",
                    label = "Study",
                    durationSec = 1f
                }
            };

            var recipes = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal)
            {
                [recipe.id] = recipe
            };

            return new ContentDatabase(
                cards,
                verbs,
                recipes,
                new Dictionary<string, DeckDefinition>(StringComparer.Ordinal),
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal));
        }
    }
}
