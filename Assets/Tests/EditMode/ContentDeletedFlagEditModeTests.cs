using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class ContentDeletedFlagEditModeTests
    {
        [Test]
        public void DeletedTrue_RemovesEntry_FromFinalContent()
        {
            WithTempStreamingContentRoot(contentRoot =>
            {
                WriteText(
                    contentRoot,
                    "patches/zz_t29_delete_recipe/recipes.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"patch_demo_study_variant\",\n" +
                    "      \"deleted\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);

                Assert.IsFalse(content.TryGetRecipe("patch_demo_study_variant", out _));
                Assert.IsTrue(content.TryGetRecipe("study_fallback", out _));
            });
        }

        [Test]
        public void DeletedTrue_IsDeterministic_WithPackageOrder()
        {
            WithTempStreamingContentRoot(contentRoot =>
            {
                WriteText(
                    contentRoot,
                    "patches/aa_t29_disable_recipe/recipes.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"patch_demo_study_variant\",\n" +
                    "      \"disabled\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteText(
                    contentRoot,
                    "patches/bb_t29_delete_recipe/recipes.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"patch_demo_study_variant\",\n" +
                    "      \"deleted\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteText(
                    contentRoot,
                    "patches/cc_t29_resurrect_recipe/recipes.json",
                    "{\n" +
                    "  \"recipes\": [\n" +
                    "    {\n" +
                    "      \"id\": \"patch_demo_study_variant\",\n" +
                    "      \"verbId\": \"study\",\n" +
                    "      \"label\": \"Resurrected\",\n" +
                    "      \"priority\": -100,\n" +
                    "      \"consume\": { \"byTag\": [], \"byId\": [], \"keepRest\": true },\n" +
                    "      \"outputs\": [\n" +
                    "        { \"id\": \"progress\", \"weight\": 1, \"min\": 1, \"max\": 1 }\n" +
                    "      ]\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var firstLoad = ContentLoader.LoadFromPath(contentRoot);
                var secondLoad = ContentLoader.LoadFromPath(contentRoot);

                Assert.IsFalse(firstLoad.TryGetRecipe("patch_demo_study_variant", out _));
                Assert.IsFalse(secondLoad.TryGetRecipe("patch_demo_study_variant", out _));

                var firstRecipeIds = firstLoad.RecipesById.Keys.OrderBy(key => key, StringComparer.Ordinal).ToList();
                var secondRecipeIds = secondLoad.RecipesById.Keys.OrderBy(key => key, StringComparer.Ordinal).ToList();
                CollectionAssert.AreEqual(firstRecipeIds, secondRecipeIds);
            });
        }

        private static void WithTempStreamingContentRoot(Action<string> testBody)
        {
            var sourceRoot = Path.Combine(Application.streamingAssetsPath, "content");
            var tempRoot = Path.Combine(Path.GetTempPath(), $"cultisttech_t29_{Guid.NewGuid():N}");
            CopyDirectory(sourceRoot, tempRoot);

            try
            {
                testBody(tempRoot);
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        private static void CopyDirectory(string sourcePath, string destinationPath)
        {
            Directory.CreateDirectory(destinationPath);
            foreach (var file in Directory.GetFiles(sourcePath))
            {
                var fileName = Path.GetFileName(file);
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    continue;
                }

                var destinationFile = Path.Combine(destinationPath, fileName);
                File.Copy(file, destinationFile, overwrite: true);
            }

            foreach (var directory in Directory.GetDirectories(sourcePath))
            {
                var folderName = Path.GetFileName(directory);
                if (string.IsNullOrWhiteSpace(folderName))
                {
                    continue;
                }

                CopyDirectory(directory, Path.Combine(destinationPath, folderName));
            }
        }

        private static void WriteText(string root, string relativePath, string content)
        {
            var filePath = Path.Combine(root, relativePath);
            var folder = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(filePath, content);
        }
    }
}
