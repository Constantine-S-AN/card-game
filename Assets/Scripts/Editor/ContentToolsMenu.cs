using System;
using System.IO;
using System.Linq;
using System.Text;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

namespace CultistTech.Editor
{
    public static class ContentToolsMenu
    {
        [MenuItem("Tools/CultistTech/Validate Content")]
        public static void ValidateContent()
        {
            try
            {
                var content = ContentLoader.LoadFromStreamingAssets();
                var world = content.GetWorld();
                Debug.Log(
                    $"Content validation passed. schema={ContentLoader.SupportedSchemaVersion}, cards={content.CardsById.Count}, verbs={content.VerbsById.Count}, recipes={content.RecipesById.Count}, decks={content.DecksById.Count}, milestones={content.MilestonesById.Count}, situations={content.SituationsById.Count}, seasons={content.GetSeasons().Count}, seasonDeck={world.seasonDeckId}");

                if (Application.isBatchMode)
                {
                    var report = ContentLoader.BuildMergeDebugReport();
                    var diffBlock = ContentLoader.BuildPatchDiffLogBlock(report, maxLines: 300);
                    Debug.Log(diffBlock);
                }
            }
            catch (Exception exception)
            {
                Debug.LogError($"Content validation failed:\n{exception.Message}");
            }
        }

        [MenuItem("Tools/CultistTech/Content Diff Report")]
        public static void BuildContentDiffReport()
        {
            var report = ContentLoader.BuildMergeDebugReport();
            var builder = new StringBuilder(4096);
            builder.AppendLine("Content Diff Report");
            builder.AppendLine("===================");
            builder.AppendLine($"schemaVersion(supported): {report.schemaVersion}");
            builder.AppendLine();
            builder.AppendLine("Package Order");
            builder.AppendLine("-------------");
            foreach (var package in report.packageOrder)
            {
                builder.AppendLine(package);
            }

            builder.AppendLine();
            builder.AppendLine("Base vs Final Diffs");
            builder.AppendLine("-------------------");
            if (report.diffLines.Count == 0)
            {
                builder.AppendLine("No differences.");
            }
            else
            {
                foreach (var line in report.diffLines.OrderBy(value => value, StringComparer.Ordinal))
                {
                    builder.AppendLine(line);
                }
            }

            builder.AppendLine();
            builder.AppendLine("Conflicts / Multi-package Touches");
            builder.AppendLine("---------------------------------");
            if (report.conflictLines.Count == 0)
            {
                builder.AppendLine("No conflicts.");
            }
            else
            {
                foreach (var line in report.conflictLines.OrderBy(value => value, StringComparer.Ordinal))
                {
                    builder.AppendLine(line);
                }
            }

            builder.AppendLine();
            builder.AppendLine("Errors");
            builder.AppendLine("------");
            if (report.errors.Count == 0)
            {
                builder.AppendLine("None");
            }
            else
            {
                foreach (var error in report.errors)
                {
                    builder.AppendLine(error);
                }
            }

            var outputPath = WriteReportFile("content_diff_report.txt", builder.ToString());
            Debug.Log($"Content diff report written: {outputPath}");
        }

        [MenuItem("Tools/CultistTech/Content Conflict Report")]
        public static void BuildContentConflictReport()
        {
            var report = ContentLoader.BuildMergeDebugReport();
            var builder = new StringBuilder(4096);
            builder.AppendLine("Content Conflict Report");
            builder.AppendLine("======================");
            builder.AppendLine($"schemaVersion(supported): {report.schemaVersion}");
            builder.AppendLine();
            builder.AppendLine("Conflicts");
            builder.AppendLine("---------");
            if (report.conflictLines.Count == 0)
            {
                builder.AppendLine("No conflicts detected.");
            }
            else
            {
                foreach (var line in report.conflictLines.OrderBy(value => value, StringComparer.Ordinal))
                {
                    builder.AppendLine(line);
                }
            }

            builder.AppendLine();
            builder.AppendLine("Operation Timeline");
            builder.AppendLine("------------------");
            foreach (var step in report.steps)
            {
                builder.AppendLine(
                    $"{step.entryType}:{step.entryId} | {step.packageId} | {step.operation} | {step.file}{(string.IsNullOrWhiteSpace(step.note) ? string.Empty : $" | {step.note}")}");
            }

            if (report.errors.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine("Errors");
                builder.AppendLine("------");
                foreach (var error in report.errors)
                {
                    builder.AppendLine(error);
                }
            }

            var outputPath = WriteReportFile("content_conflict_report.txt", builder.ToString());
            Debug.Log($"Content conflict report written: {outputPath}");
        }

        [MenuItem("Tools/CultistTech/Reload Content (Editor)")]
        public static void ReloadContentEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Reload Content (Editor) is only available outside Play Mode.");
                return;
            }

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning("No active scene loaded.");
                return;
            }

            ContentDatabase content;
            try
            {
                content = ContentLoader.LoadFromStreamingAssets();
            }
            catch (Exception exception)
            {
                Debug.LogError($"Reload content failed:\n{exception.Message}");
                return;
            }

            var refreshedStations = 0;
            var refreshedCards = 0;
            var missingCards = 0;

            var tableRoots = UObject.FindObjectsByType<TableRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var tableRoot in tableRoots)
            {
                if (tableRoot == null)
                {
                    continue;
                }

                if (tableRoot.gameObject.scene != scene)
                {
                    continue;
                }

                tableRoot.RefreshViewsFromContent(content);
                EditorUtility.SetDirty(tableRoot);
            }

            var stationViews = UObject.FindObjectsByType<StationView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var station in stationViews)
            {
                if (station == null)
                {
                    continue;
                }

                if (station.gameObject.scene != scene)
                {
                    continue;
                }

                station.RefreshForContentReload(content);
                EditorUtility.SetDirty(station);
                refreshedStations += 1;
            }

            var cardViews = UObject.FindObjectsByType<CardView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var cardView in cardViews)
            {
                if (cardView == null)
                {
                    continue;
                }

                if (cardView.gameObject.scene != scene)
                {
                    continue;
                }

                refreshedCards += 1;
                if (!cardView.TryRefreshDefinition(content, out var missingDefId)
                    && !string.IsNullOrWhiteSpace(missingDefId))
                {
                    Debug.LogWarning($"Missing definition on card instance: {missingDefId}");
                    missingCards += 1;
                }

                EditorUtility.SetDirty(cardView);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log(
                $"Content reloaded. stations={refreshedStations}, cardViews={refreshedCards}, missingCards={missingCards}");
        }

        [MenuItem("Tools/CultistTech/Reload Content (Editor)", true)]
        private static bool ValidateReloadContentEditor()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        private static string WriteReportFile(string fileName, string content)
        {
            var logsPath = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
            Directory.CreateDirectory(logsPath);
            var outputPath = Path.Combine(logsPath, fileName);
            File.WriteAllText(outputPath, content ?? string.Empty);
            return outputPath;
        }
    }
}
