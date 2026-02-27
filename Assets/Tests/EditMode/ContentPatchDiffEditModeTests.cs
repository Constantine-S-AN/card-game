using System;
using System.IO;
using CultistTech.Runtime.Content;
using NUnit.Framework;

namespace CultistTech.Tests.EditMode
{
    public sealed class ContentPatchDiffEditModeTests
    {
        [Test]
        public void PatchDiffLines_AreDeterministic_OrderStable()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/moda/elements.json",
                    "{\n" +
                    "  \"elements\": [\n" +
                    "    {\n" +
                    "      \"id\": \"alpha\",\n" +
                    "      \"$append\": { \"tags\": [\"mod_tag\"] }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteJson(
                    contentRoot,
                    "patches/patch_a/elements.json",
                    "{\n" +
                    "  \"elements\": [\n" +
                    "    {\n" +
                    "      \"id\": \"beta\",\n" +
                    "      \"disabled\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteJson(
                    contentRoot,
                    "patches/patch_b/elements.json",
                    "{\n" +
                    "  \"elements\": [\n" +
                    "    {\n" +
                    "      \"id\": \"alpha\",\n" +
                    "      \"deleted\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var summaryA = ContentLoader.BuildPatchDiffSummary(ContentLoader.BuildMergeDebugReport(contentRoot));
                var summaryB = ContentLoader.BuildPatchDiffSummary(ContentLoader.BuildMergeDebugReport(contentRoot));

                CollectionAssert.AreEqual(summaryA.lines, summaryB.lines);
                Assert.AreEqual(3, summaryA.totalLines);
                Assert.IsFalse(summaryA.truncated);

                StringAssert.Contains("type=elements id=alpha", summaryA.lines[0]);
                StringAssert.Contains("src=mods/moda", summaryA.lines[0]);
                StringAssert.Contains("op=append", summaryA.lines[0]);

                StringAssert.Contains("type=elements id=alpha", summaryA.lines[1]);
                StringAssert.Contains("src=patches/patch_b", summaryA.lines[1]);
                StringAssert.Contains("op=delete", summaryA.lines[1]);

                StringAssert.Contains("type=elements id=beta", summaryA.lines[2]);
                StringAssert.Contains("src=patches/patch_a", summaryA.lines[2]);
                StringAssert.Contains("op=disable", summaryA.lines[2]);
            });
        }

        [Test]
        public void ValidateContentFormatter_EmitsPatchDiffHeaderAndTruncation()
        {
            WithTempContentRoot(contentRoot =>
            {
                WriteJson(
                    contentRoot,
                    "mods/moda/elements.json",
                    "{\n" +
                    "  \"elements\": [\n" +
                    "    {\n" +
                    "      \"id\": \"alpha\",\n" +
                    "      \"$append\": { \"tags\": [\"mod_tag\"] }\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteJson(
                    contentRoot,
                    "patches/patch_a/elements.json",
                    "{\n" +
                    "  \"elements\": [\n" +
                    "    {\n" +
                    "      \"id\": \"beta\",\n" +
                    "      \"disabled\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                WriteJson(
                    contentRoot,
                    "patches/patch_b/elements.json",
                    "{\n" +
                    "  \"elements\": [\n" +
                    "    {\n" +
                    "      \"id\": \"alpha\",\n" +
                    "      \"deleted\": true\n" +
                    "    }\n" +
                    "  ]\n" +
                    "}");

                var report = ContentLoader.BuildMergeDebugReport(contentRoot);
                var block = ContentLoader.BuildPatchDiffLogBlock(report, maxLines: 1);

                StringAssert.Contains("=== Content Patch Diff (3 lines) ===", block);
                StringAssert.Contains("type=elements id=alpha", block);
                StringAssert.Contains("... truncated 2 lines (max=1)", block);
                StringAssert.Contains("=== End Content Patch Diff ===", block);
            });
        }

        private static void WithTempContentRoot(Action<string> testBody)
        {
            var root = Path.Combine(Path.GetTempPath(), $"cultisttech_t31_{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                WriteMinimalBase(root);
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

        private static void WriteMinimalBase(string root)
        {
            WriteJson(
                root,
                "base/elements.json",
                "{\n" +
                "  \"elements\": [\n" +
                "    {\n" +
                "      \"id\": \"alpha\",\n" +
                "      \"label\": \"Alpha\",\n" +
                "      \"tags\": [\"a\"],\n" +
                "      \"aspects\": { \"insight\": 1 },\n" +
                "      \"stackable\": true,\n" +
                "      \"maxStack\": 10,\n" +
                "      \"lifetimeSec\": 0,\n" +
                "      \"decayTo\": \"\"\n" +
                "    },\n" +
                "    {\n" +
                "      \"id\": \"beta\",\n" +
                "      \"label\": \"Beta\",\n" +
                "      \"tags\": [\"b\"],\n" +
                "      \"aspects\": { \"calm\": 1 },\n" +
                "      \"stackable\": true,\n" +
                "      \"maxStack\": 10,\n" +
                "      \"lifetimeSec\": 0,\n" +
                "      \"decayTo\": \"\"\n" +
                "    }\n" +
                "  ]\n" +
                "}");
        }

        private static void WriteJson(string contentRoot, string relativePath, string json)
        {
            var fullPath = Path.Combine(contentRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
            var folder = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(fullPath, json);
        }
    }
}
