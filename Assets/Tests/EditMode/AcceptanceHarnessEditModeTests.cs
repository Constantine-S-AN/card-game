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
    public sealed class AcceptanceHarnessEditModeTests
    {
        [Test]
        public void RitualAscension_GlobalProgressFive_ProducesVictoryAndTriggersEnding()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            var progression = new ProgressionSystem(content, new EventBus());
            progression.AddGlobalAspect("globalProgress", 5);

            var table = new TableSystem(content);
            var runLoop = new RunLoopSystem(content, table);
            var started = runLoop.StartRun("aspirant", 0, (definitionId, count) =>
            {
                for (var index = 0; index < Mathf.Max(1, count); index += 1)
                {
                    table.SpawnCard(definitionId, Vector2.zero, sourceType: "legacy", sourceId: "aspirant");
                }
            });

            Assert.IsTrue(started);
            Assert.AreEqual(RunState.Playing, runLoop.State);
            Assert.That(
                progression.GlobalAspects.TryGetValue("globalProgress", out var progressValue) && progressValue >= 5,
                Is.True,
                "Expected globalProgress >= 5 for ritual_ascension gate.");

            var catalyst = table.SpawnCard("tool_pen", Vector2.zero, explicitInstanceId: "ritual_tool");
            var focus = table.SpawnCard("lore", Vector2.zero, explicitInstanceId: "ritual_lore");
            var risk = table.SpawnCard("mystique_1", Vector2.zero, explicitInstanceId: "ritual_mystique");

            Assert.NotNull(catalyst);
            Assert.NotNull(focus);
            Assert.NotNull(risk);

            var recipeEngine = new RecipeEngine(content, progression.IsRecipeUnlocked, new SeededRng(20260301));
            var inputs = new List<RecipeInputSlot>
            {
                new() { slotId = "catalyst", card = catalyst },
                new() { slotId = "focus", card = focus },
                new() { slotId = "risk", card = risk }
            };

            var result = recipeEngine.Resolve("ritual", inputs, progression.GlobalAspects);
            Assert.AreEqual("ritual_ascension", result.matchedRecipeId);
            Assert.IsTrue(
                result.spawned.Any(entry => string.Equals(entry.defId, "victory_mark", StringComparison.Ordinal)),
                "ritual_ascension should spawn victory_mark.");

            foreach (var spawn in result.spawned.Where(entry => entry != null && !string.IsNullOrWhiteSpace(entry.defId)))
            {
                for (var index = 0; index < Mathf.Max(1, spawn.count); index += 1)
                {
                    table.SpawnCard(
                        spawn.defId,
                        Vector2.zero,
                        sourceType: "recipe",
                        sourceId: result.matchedRecipeId);
                }
            }

            Assert.IsTrue(
                table.AllCards.Any(card => card != null && string.Equals(card.defId, "victory_mark", StringComparison.Ordinal)),
                "Table should contain victory_mark after ritual_ascension resolves.");

            Assert.IsTrue(content.TryGetEnding("ascension_minor", out var ending));
            Assert.AreEqual("tag_present", ending.triggerType);
            Assert.AreEqual("victory", ending.triggerTag);

            runLoop.Tick(0.1f, currentCycleCount: 0);

            Assert.AreEqual(RunState.Ending, runLoop.State);
            Assert.AreEqual("ascension_minor", runLoop.CurrentEndingId);
        }
    }
}
