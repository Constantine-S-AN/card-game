using System;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class ThreatDefinitionEditModeTests
    {
        [Test]
        public void ThreatDefinition_LoadedFromContent()
        {
            var content = ContentLoader.LoadFromStreamingAssets();

            Assert.GreaterOrEqual(content.GetThreats().Count, 1);
            Assert.IsTrue(content.TryGetThreat("investigation", out var investigation));
            Assert.AreEqual("investigation_case", investigation.situationId);
        }

        [Test]
        public void ThreatDefinition_DisabledThreat_NotLoaded()
        {
            WithTempStreamingContentRoot(contentRoot =>
            {
                WriteText(
                    contentRoot,
                    "patches/zz_t25_disable_threat/threats.json",
                    "{\n" +
                    "  \"threats\": [\n" +
                    "    {\n" +
                    "      \"id\": \"investigation\",\n" +
                    "      \"disabled\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var content = ContentLoader.LoadFromPath(contentRoot);

                Assert.IsFalse(content.TryGetThreat("investigation", out _));
                Assert.IsFalse(content.GetThreats().Any(item => item != null && item.id == "investigation"));
            });
        }

        [Test]
        public void ThreatDefinition_SchemaSanity_ContainsTriggerTagsAndSpawn()
        {
            var content = ContentLoader.LoadFromStreamingAssets();

            Assert.IsTrue(content.TryGetThreat("investigation", out var investigation));
            CollectionAssert.Contains(investigation.triggerIfAnyTagsOnTable, "heat");
            Assert.AreEqual("hunter_1", investigation.spawnCardId);
            CollectionAssert.Contains(investigation.activeIfAnyTagsOnTable, "hunter");
        }

        private static void WithTempStreamingContentRoot(Action<string> testBody)
        {
            var sourceRoot = Path.Combine(Application.streamingAssetsPath, "content");
            var tempRoot = Path.Combine(Path.GetTempPath(), $"cultisttech_t25_{Guid.NewGuid():N}");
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
