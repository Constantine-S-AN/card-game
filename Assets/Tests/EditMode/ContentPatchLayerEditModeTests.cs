using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class ContentPatchLayerEditModeTests
    {
        [Test]
        public void PatchLayer_NoMods_BehaviorUnchanged()
        {
            WithTempContentRoot(contentRoot =>
            {
                var baseline = ContentLoader.LoadFromPath(contentRoot);

                Directory.CreateDirectory(Path.Combine(contentRoot, "mods"));
                Directory.CreateDirectory(Path.Combine(contentRoot, "patches"));

                var withEmptyOptionalFolders = ContentLoader.LoadFromPath(contentRoot);

                Assert.AreEqual(baseline.CardsById.Count, withEmptyOptionalFolders.CardsById.Count);
                Assert.AreEqual(baseline.RecipesById.Count, withEmptyOptionalFolders.RecipesById.Count);
                CollectionAssert.AreEqual(
                    GetOutputIds(baseline, "recipe_base"),
                    GetOutputIds(withEmptyOptionalFolders, "recipe_base"));
            });
        }

        [Test]
        public void PatchLayer_Extends_ClonesBaseAndAppliesOverrides()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/alpha/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_child\",\n" +
                    "      \"$extends\": \"recipe_base\",\n" +
                    "      \"$replace\": {\n" +
                    "        \"label\": \"Child Recipe\",\n" +
                    "        \"priority\": 5\n" +
                    "      }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);
                Assert.IsTrue(content.TryGetRecipe("recipe_child", out var child));
                Assert.NotNull(child);
                Assert.AreEqual("study", child.verbId);
                Assert.AreEqual("Child Recipe", child.label);
                Assert.AreEqual(5, child.priority);
                Assert.IsTrue(child.consume.keepRest);
                CollectionAssert.AreEqual(new[] { "progress" }, child.outputs.Select(output => output.id).ToArray());
            });
        }

        [Test]
        public void PatchLayer_Append_AddsToList()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/alpha/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_base\",\n" +
                    "      \"$append\": {\n" +
                    "        \"outputs\": [\n" +
                    "          { \"id\": \"fatigue\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                    "        ]\n" +
                    "      }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);
                CollectionAssert.AreEqual(new[] { "progress", "fatigue" }, GetOutputIds(content, "recipe_base"));
            });
        }

        [Test]
        public void PatchLayer_Add_DoesNotDuplicateById()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/alpha/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_base\",\n" +
                    "      \"$add\": {\n" +
                    "        \"outputs\": [\n" +
                    "          { \"id\": \"progress\", \"weight\": 9, \"min\": 1, \"max\": 1 },\n" +
                    "          { \"id\": \"fatigue\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                    "        ]\n" +
                    "      }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);
                CollectionAssert.AreEqual(new[] { "progress", "fatigue" }, GetOutputIds(content, "recipe_base"));
            });
        }

        [Test]
        public void PatchLayer_Remove_RemovesById()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/alpha/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_base\",\n" +
                    "      \"$append\": {\n" +
                    "        \"outputs\": [\n" +
                    "          { \"id\": \"fatigue\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                    "        ]\n" +
                    "      },\n" +
                    "      \"$remove\": {\n" +
                    "        \"outputs\": [\"progress\"]\n" +
                    "      }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);
                CollectionAssert.AreEqual(new[] { "fatigue" }, GetOutputIds(content, "recipe_base"));
            });
        }

        [Test]
        public void PatchLayer_Deterministic_ModOrderStable()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/b_mod/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_base\",\n" +
                    "      \"$replace\": { \"label\": \"FromB\" }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteJson(
                    contentRoot,
                    "mods/a_mod/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_base\",\n" +
                    "      \"$replace\": { \"label\": \"FromA\" }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);
                Assert.IsTrue(content.TryGetRecipe("recipe_base", out var recipe));
                Assert.AreEqual("FromB", recipe.label);
            });
        }

        [Test]
        public void PatchLayer_ErrorOnMissingExtendsBase()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/alpha/recipes_patch.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"recipe_broken\",\n" +
                    "      \"$extends\": \"missing_recipe\",\n" +
                    "      \"$replace\": { \"label\": \"Broken\" }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var exception = Assert.Throws<InvalidOperationException>(() => ContentLoader.LoadFromPath(contentRoot));
                StringAssert.Contains("extends target 'missing_recipe' not found", exception.Message);
            });
        }

        [Test]
        public void PatchLayer_ValidateContent_PassesWithExamplePatch()
        {
            var content = ContentLoader.LoadFromStreamingAssets();
            Assert.IsTrue(content.TryGetRecipe("patch_demo_study_variant", out var recipe));
            Assert.NotNull(recipe);
            CollectionAssert.AreEqual(new[] { "progress" }, recipe.outputs.Select(output => output.id).ToArray());
        }

        private static IReadOnlyList<string> GetOutputIds(ContentDatabase content, string recipeId)
        {
            Assert.IsTrue(content.TryGetRecipe(recipeId, out var recipe));
            return (recipe.outputs ?? new List<OutputEntry>())
                .Select(output => output?.id ?? string.Empty)
                .ToList();
        }

        private static void WithTempContentRoot(Action<string> testBody)
        {
            var root = Path.Combine(Path.GetTempPath(), $"cultisttech_t22_{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                WriteMinimalCoreContent(root);
                testBody(root);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static void WriteMinimalCoreContent(string root)
        {
            WriteJson(
                root,
                "base/elements.json",
                "{\n" +
                "  \"elements\": [\n" +
                "    { \"id\": \"note\", \"label\": \"Note\", \"tags\": [\"book\"], \"aspects\": {\"insight\": 1}, \"stackable\": true, \"maxStack\": 10, \"lifetimeSec\": 0, \"decayTo\": \"\" },\n" +
                "    { \"id\": \"progress\", \"label\": \"Progress\", \"tags\": [\"result\"], \"aspects\": {\"progress\": 1}, \"stackable\": true, \"maxStack\": 10, \"lifetimeSec\": 0, \"decayTo\": \"\" },\n" +
                "    { \"id\": \"fatigue\", \"label\": \"Fatigue\", \"tags\": [\"pressure\"], \"aspects\": {\"pressure\": 1}, \"stackable\": true, \"maxStack\": 10, \"lifetimeSec\": 0, \"decayTo\": \"\" }\n" +
                "  ]\n" +
                "}");

            WriteJson(
                root,
                "base/verbs.json",
                "{\n" +
                "  \"verbs\": [\n" +
                "    { \"id\": \"study\", \"label\": \"Study\", \"slots\": [] }\n" +
                "  ]\n" +
                "}");

            WriteJson(
                root,
                "base/recipes.json",
                "{\n" +
                "  \"recipes\": [\n" +
                "    {\n" +
                "      \"id\": \"recipe_base\",\n" +
                "      \"verbId\": \"study\",\n" +
                "      \"label\": \"Base Recipe\",\n" +
                "      \"priority\": 1,\n" +
                "      \"requiresTagsAll\": [],\n" +
                "      \"requiresAnyTags\": [],\n" +
                "      \"requiresAnyIds\": [],\n" +
                "      \"forbidsTagsAny\": [],\n" +
                "      \"minAspects\": {},\n" +
                "      \"minTotalAspects\": {},\n" +
                "      \"perSlotMinAspects\": {},\n" +
                "      \"perSlotRequiredTagsAny\": {},\n" +
                "      \"consume\": {\"byTag\": [], \"byId\": [], \"keepRest\": true},\n" +
                "      \"outputs\": [\n" +
                "        { \"id\": \"progress\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                "      ],\n" +
                "      \"message\": \"Base\"\n" +
                "    }\n" +
                "  ]\n" +
                "}");

            WriteJson(
                root,
                "base/decks.json",
                "{\n" +
                "  \"decks\": [\n" +
                "    {\n" +
                "      \"id\": \"ambient\",\n" +
                "      \"type\": \"cards\",\n" +
                "      \"label\": \"Ambient\",\n" +
                "      \"drawEverySec\": 10,\n" +
                "      \"entries\": [\n" +
                "        { \"cardId\": \"note\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                "      ]\n" +
                "    },\n" +
                "    {\n" +
                "      \"id\": \"season_deck\",\n" +
                "      \"type\": \"seasons\",\n" +
                "      \"label\": \"Season Deck\",\n" +
                "      \"drawEverySec\": 999,\n" +
                "      \"entries\": [\n" +
                "        { \"cardId\": \"season_a\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                "      ]\n" +
                "    }\n" +
                "  ]\n" +
                "}");

            WriteJson(root, "base/progression.json", "{\n  \"milestones\": []\n}");
            WriteJson(root, "base/situations.json", "{\n  \"situations\": []\n}");

            WriteJson(
                root,
                "base/legacies.json",
                "{\n" +
                "  \"legacies\": [\n" +
                "    {\n" +
                "      \"id\": \"legacy_test\",\n" +
                "      \"title\": \"Legacy Test\",\n" +
                "      \"description\": \"\",\n" +
                "      \"startingElements\": [\n" +
                "        { \"id\": \"note\", \"count\": 1 }\n" +
                "      ]\n" +
                "    }\n" +
                "  ]\n" +
                "}");

            WriteJson(
                root,
                "base/endings.json",
                "{\n" +
                "  \"endings\": [\n" +
                "    {\n" +
                "      \"id\": \"ending_loss\",\n" +
                "      \"title\": \"Loss\",\n" +
                "      \"outcome\": \"loss\",\n" +
                "      \"summaryText\": \"\",\n" +
                "      \"triggerType\": \"counter_threshold\",\n" +
                "      \"triggerCounter\": \"dreadCount\",\n" +
                "      \"threshold\": 1,\n" +
                "      \"graceSec\": 0\n" +
                "    }\n" +
                "  ]\n" +
                "}");

            WriteJson(
                root,
                "world.json",
                "{\n" +
                "  \"world\": {\n" +
                "    \"seasonDeckId\": \"season_deck\",\n" +
                "    \"startSeasonId\": \"season_a\",\n" +
                "    \"defaultSeasonDurationSec\": 60,\n" +
                "    \"showWorldPanel\": true\n" +
                "  }\n" +
                "}");

            WriteJson(
                root,
                "seasons.json",
                "{\n" +
                "  \"seasons\": [\n" +
                "    {\n" +
                "      \"id\": \"season_a\",\n" +
                "      \"label\": \"Season A\",\n" +
                "      \"tags\": [\"season\"],\n" +
                "      \"aspects\": {\"season\": 1},\n" +
                "      \"durationSec\": 60,\n" +
                "      \"activeDecks\": [\n" +
                "        { \"deckId\": \"ambient\", \"weightMultiplier\": 1.0 }\n" +
                "      ],\n" +
                "      \"onStartOutputs\": [],\n" +
                "      \"onExpireOutputs\": []\n" +
                "    }\n" +
                "  ]\n" +
                "}");

            WriteJson(
                root,
                "influences.json",
                "{\n" +
                "  \"influences\": [\n" +
                "    {\n" +
                "      \"group\": \"mood\",\n" +
                "      \"tiers\": [\n" +
                "        {\n" +
                "          \"tier\": 1,\n" +
                "          \"id\": \"mood_1\",\n" +
                "          \"label\": \"Mood I\",\n" +
                "          \"durationSec\": 10,\n" +
                "          \"decayTo\": \"\",\n" +
                "          \"combineTo\": \"\",\n" +
                "          \"combineCount\": 0,\n" +
                "          \"tags\": [\"influence\", \"mood\"],\n" +
                "          \"aspects\": {\"tier\": 1, \"mood\": 1}\n" +
                "        }\n" +
                "      ]\n" +
                "    }\n" +
                "  ]\n" +
                "}");
        }

        private static void WriteJson(string root, string relativePath, string content)
        {
            var absolutePath = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            var directoryPath = Path.GetDirectoryName(absolutePath);
            if (!string.IsNullOrWhiteSpace(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            File.WriteAllText(absolutePath, content);
        }
    }
}
