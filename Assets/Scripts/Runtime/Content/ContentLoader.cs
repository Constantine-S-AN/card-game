using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CultistTech.Runtime.Model;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CultistTech.Runtime.Content
{
    public static class ContentLoader
    {
        private const string ContentFolderName = "content";
        private const string BaseFolderName = "base";
        private const string ModsFolderName = "mods";
        private const string PatchesFolderName = "patches";
        private const string ManifestFileName = "manifest.json";
        private const string WorldFileName = "world.json";
        private const string SeasonsFileName = "seasons.json";
        private const string InfluencesFileName = "influences.json";
        private const string LegaciesFileName = "legacies.json";
        private const string EndingsFileName = "endings.json";
        private const string ThreatsFileName = "threats.json";
        public const int SupportedSchemaVersion = 1;
        private static readonly HashSet<string> AllowedElementInfluenceIdOverlaps = new(StringComparer.Ordinal)
        {
            "mood_1",
            "rumor_1"
        };

        private sealed class PackageDescriptor
        {
            public string packageId = string.Empty;
            public string rootPath = string.Empty;
        }

        public sealed class ContentPatchStep
        {
            public string entryType = string.Empty;
            public string entryId = string.Empty;
            public string packageId = string.Empty;
            public string file = string.Empty;
            public string operation = string.Empty;
            public string operationDetail = string.Empty;
            public string note = string.Empty;
            public string snapshotJson = string.Empty;
            public string deletedByPackageId = string.Empty;
            public string beforeSummary = string.Empty;
            public string afterSummary = string.Empty;
        }

        public sealed class ContentMergeDebugReport
        {
            public int schemaVersion = SupportedSchemaVersion;
            public List<string> packageOrder = new();
            public List<string> diffLines = new();
            public List<string> conflictLines = new();
            public List<string> errors = new();
            public List<ContentPatchStep> steps = new();
        }

        public sealed class ContentDryRunResult
        {
            public bool found;
            public string entryType = string.Empty;
            public string entryId = string.Empty;
            public List<string> steps = new();
            public string finalJson = string.Empty;
            public List<string> errors = new();
        }

        public sealed class ContentPatchDiffSummary
        {
            public int totalLines;
            public bool truncated;
            public List<string> lines = new();
        }

        private sealed class EntryTypeDescriptor
        {
            public string typeName = string.Empty;
            public string fileName = string.Empty;
            public string rootFieldName = string.Empty;
        }

        public static ContentDatabase LoadFromStreamingAssets()
        {
            var contentRoot = Path.Combine(Application.streamingAssetsPath, ContentFolderName);
            return LoadFromPath(contentRoot);
        }

        public static ContentDatabase LoadFromPath(string contentRoot)
        {
            var errors = new List<string>();
            var packages = DiscoverPackages(contentRoot, errors);

            var mergedCards = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedVerbs = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedRecipes = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedDecks = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedMilestones = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedSituations = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedLegacies = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedEndings = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var mergedThreats = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var deletedCardIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedVerbIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedRecipeIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedDeckIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedMilestoneIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedSituationIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedLegacyIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedEndingIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedThreatIds = new HashSet<string>(StringComparer.Ordinal);

            var cardOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var verbOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var recipeOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var deckOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var milestoneOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var situationOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var legacyOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var endingOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var threatOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var localizationZh = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var package in packages)
            {
                MergeJsonEntries(
                    package,
                    "elements.json",
                    "elements",
                    mergedCards,
                    cardOrigins,
                    errors,
                    contentRoot,
                    "element",
                    deletedCardIds);

                MergeJsonEntries(
                    package,
                    "verbs.json",
                    "verbs",
                    mergedVerbs,
                    verbOrigins,
                    errors,
                    contentRoot,
                    "verb",
                    deletedVerbIds);

                MergeJsonEntries(
                    package,
                    "recipes.json",
                    "recipes",
                    mergedRecipes,
                    recipeOrigins,
                    errors,
                    contentRoot,
                    "recipe",
                    deletedRecipeIds);

                MergeJsonEntries(
                    package,
                    "decks.json",
                    "decks",
                    mergedDecks,
                    deckOrigins,
                    errors,
                    contentRoot,
                    "deck",
                    deletedDeckIds);

                MergeJsonEntries(
                    package,
                    "progression.json",
                    "milestones",
                    mergedMilestones,
                    milestoneOrigins,
                    errors,
                    contentRoot,
                    "milestone",
                    deletedMilestoneIds);

                MergeJsonEntries(
                    package,
                    "situations.json",
                    "situations",
                    mergedSituations,
                    situationOrigins,
                    errors,
                    contentRoot,
                    "situation",
                    deletedSituationIds);

                MergeJsonEntries(
                    package,
                    LegaciesFileName,
                    "legacies",
                    mergedLegacies,
                    legacyOrigins,
                    errors,
                    contentRoot,
                    "legacy",
                    deletedLegacyIds);

                MergeJsonEntries(
                    package,
                    EndingsFileName,
                    "endings",
                    mergedEndings,
                    endingOrigins,
                    errors,
                    contentRoot,
                    "ending",
                    deletedEndingIds);

                MergeJsonEntries(
                    package,
                    ThreatsFileName,
                    "threats",
                    mergedThreats,
                    threatOrigins,
                    errors,
                    contentRoot,
                    "threat",
                    deletedThreatIds);

                MergeLocalization(package, localizationZh, errors, contentRoot);
            }

            var cardsById = DeserializeMergedEntries<CardDefinition>(
                mergedCards,
                cardOrigins,
                "elements.json",
                errors);
            var verbsById = DeserializeMergedEntries<VerbDefinition>(
                mergedVerbs,
                verbOrigins,
                "verbs.json",
                errors);
            var recipesById = DeserializeMergedEntries<RecipeDefinition>(
                mergedRecipes,
                recipeOrigins,
                "recipes.json",
                errors);
            var decksById = DeserializeMergedEntries<DeckDefinition>(
                mergedDecks,
                deckOrigins,
                "decks.json",
                errors);
            var milestonesById = DeserializeMergedEntries<MilestoneDefinition>(
                mergedMilestones,
                milestoneOrigins,
                "progression.json",
                errors);
            var situationsById = DeserializeMergedEntries<SituationDefinition>(
                mergedSituations,
                situationOrigins,
                "situations.json",
                errors);
            var legaciesById = DeserializeMergedEntries<LegacyDefinition>(
                mergedLegacies,
                legacyOrigins,
                LegaciesFileName,
                errors);
            var endingsById = DeserializeMergedEntries<EndingDefinition>(
                mergedEndings,
                endingOrigins,
                EndingsFileName,
                errors);
            var threatsById = DeserializeMergedEntries<ThreatDefinition>(
                mergedThreats,
                threatOrigins,
                ThreatsFileName,
                errors);
            var world = LoadWorldDefinition(contentRoot, errors);
            var seasonsById = LoadSeasons(packages, contentRoot, errors);
            var influencesById = LoadInfluences(packages, contentRoot, errors, out var influenceGroupById);

            ValidateResolvedGraph(
                cardsById,
                cardOrigins,
                verbsById,
                verbOrigins,
                recipesById,
                recipeOrigins,
                decksById,
                deckOrigins,
                milestonesById,
                milestoneOrigins,
                situationsById,
                situationOrigins,
                legaciesById,
                legacyOrigins,
                endingsById,
                endingOrigins,
                threatsById,
                threatOrigins,
                world,
                seasonsById,
                influencesById,
                influenceGroupById,
                errors);

            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    "Content validation failed:\n" + string.Join("\n", errors));
            }

            return new ContentDatabase(
                cardsById,
                verbsById,
                recipesById,
                decksById,
                milestonesById,
                situationsById,
                localizationZh,
                world,
                seasonsById,
                influencesById,
                influenceGroupById,
                legaciesById,
                endingsById,
                threatsById.Values);
        }

        public static ContentMergeDebugReport BuildMergeDebugReport()
        {
            var contentRoot = Path.Combine(Application.streamingAssetsPath, ContentFolderName);
            return BuildMergeDebugReport(contentRoot);
        }

        public static ContentMergeDebugReport BuildMergeDebugReport(string contentRoot)
        {
            var report = new ContentMergeDebugReport();
            var errors = report.errors;
            var packages = DiscoverPackages(contentRoot, errors);
            foreach (var package in packages)
            {
                report.packageOrder.Add($"{package.packageId} ({ToRelativePath(contentRoot, package.rootPath)})");
            }

            foreach (var descriptor in GetEntryTypeDescriptors())
            {
                BuildTypeMergeDebugReport(descriptor, packages, contentRoot, report);
            }

            return report;
        }

        public static ContentPatchDiffSummary BuildPatchDiffSummary(ContentMergeDebugReport report, int maxLines = 300)
        {
            var summary = new ContentPatchDiffSummary();
            if (report == null)
            {
                return summary;
            }

            var lines = report.steps
                .Where(IsPatchDiffReportableStep)
                .OrderBy(step => step.entryType ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(step => step.entryId ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(step => step.packageId ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(step => step.file ?? string.Empty, StringComparer.Ordinal)
                .Select(FormatPatchDiffStepLine)
                .ToList();

            summary.totalLines = lines.Count;

            var cappedLimit = Mathf.Max(0, maxLines);
            if (cappedLimit <= 0)
            {
                summary.truncated = lines.Count > 0;
                return summary;
            }

            if (lines.Count > cappedLimit)
            {
                summary.truncated = true;
                summary.lines.AddRange(lines.Take(cappedLimit));
                return summary;
            }

            summary.lines.AddRange(lines);
            return summary;
        }

        public static string BuildPatchDiffLogBlock(ContentMergeDebugReport report, int maxLines = 300)
        {
            var summary = BuildPatchDiffSummary(report, maxLines);
            var builder = new StringBuilder(2048);
            builder.AppendLine($"=== Content Patch Diff ({summary.totalLines} lines) ===");
            if (summary.lines.Count == 0)
            {
                builder.AppendLine("(no patch diff lines)");
            }
            else
            {
                foreach (var line in summary.lines)
                {
                    builder.AppendLine(line);
                }
            }

            if (summary.truncated)
            {
                builder.AppendLine($"... truncated {Mathf.Max(0, summary.totalLines - summary.lines.Count)} lines (max={Mathf.Max(0, maxLines)})");
            }

            builder.Append("=== End Content Patch Diff ===");
            return builder.ToString();
        }

        public static ContentDryRunResult DryRunEntry(string entryType, string entryId)
        {
            var result = new ContentDryRunResult
            {
                entryType = NormalizeEntryTypeName(entryType),
                entryId = entryId ?? string.Empty
            };

            if (string.IsNullOrWhiteSpace(result.entryType) || string.IsNullOrWhiteSpace(result.entryId))
            {
                result.errors.Add("entryType and entryId are required.");
                return result;
            }

            var report = BuildMergeDebugReport();
            result.errors.AddRange(report.errors);

            var filteredSteps = report.steps
                .Where(step =>
                    step.entryType.Equals(result.entryType, StringComparison.OrdinalIgnoreCase)
                    && step.entryId.Equals(result.entryId, StringComparison.Ordinal))
                .ToList();

            foreach (var step in filteredSteps)
            {
                result.steps.Add(
                    $"{step.packageId} -> {step.operation} ({step.file}){(string.IsNullOrWhiteSpace(step.note) ? string.Empty : $" [{step.note}]")}");
            }

            if (filteredSteps.Count == 0)
            {
                return result;
            }

            result.found = true;
            for (var index = filteredSteps.Count - 1; index >= 0; index -= 1)
            {
                var step = filteredSteps[index];
                if (step.operation.Equals("deleted", StringComparison.Ordinal))
                {
                    result.finalJson = "<deleted>";
                    return result;
                }

                if (step.operation.Equals("disabled", StringComparison.Ordinal))
                {
                    result.finalJson = "<disabled>";
                    return result;
                }

                if (!string.IsNullOrWhiteSpace(step.snapshotJson))
                {
                    result.finalJson = step.snapshotJson;
                    return result;
                }
            }

            return result;
        }

        private static List<PackageDescriptor> DiscoverPackages(string contentRoot, List<string> errors)
        {
            var packages = new List<PackageDescriptor>();
            if (!Directory.Exists(contentRoot))
            {
                errors.Add($"Missing content directory: {contentRoot}");
                return packages;
            }

            var preferredBasePath = Path.Combine(contentRoot, BaseFolderName);
            var legacyRootPath = contentRoot;
            var basePath = ShouldUseLegacyBase(preferredBasePath, legacyRootPath)
                ? legacyRootPath
                : preferredBasePath;

            // Deterministic package order:
            // 1) core/base
            // 2) mods/<modId> in alphabetical modId order
            // 3) patches/<patchId> in alphabetical patchId order
            packages.Add(new PackageDescriptor
            {
                packageId = BaseFolderName,
                rootPath = basePath
            });

            var modsRoot = Path.Combine(contentRoot, ModsFolderName);
            if (Directory.Exists(modsRoot))
            {
                var modDirectories = Directory.GetDirectories(modsRoot)
                    .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
                    .ToList();

                foreach (var modDirectory in modDirectories)
                {
                    var modId = Path.GetFileName(modDirectory) ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(modId))
                    {
                        continue;
                    }

                    packages.Add(new PackageDescriptor
                    {
                        packageId = $"{ModsFolderName}/{modId}",
                        rootPath = modDirectory
                    });
                }
            }

            var patchesRoot = Path.Combine(contentRoot, PatchesFolderName);
            if (Directory.Exists(patchesRoot))
            {
                var patchDirectories = Directory.GetDirectories(patchesRoot)
                    .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
                    .ToList();

                foreach (var patchDirectory in patchDirectories)
                {
                    var patchId = Path.GetFileName(patchDirectory) ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(patchId))
                    {
                        continue;
                    }

                    packages.Add(new PackageDescriptor
                    {
                        packageId = $"{PatchesFolderName}/{patchId}",
                        rootPath = patchDirectory
                    });
                }
            }

            return packages;
        }

        private static IReadOnlyList<EntryTypeDescriptor> GetEntryTypeDescriptors()
        {
            return new[]
            {
                new EntryTypeDescriptor
                {
                    typeName = "elements",
                    fileName = "elements.json",
                    rootFieldName = "elements"
                },
                new EntryTypeDescriptor
                {
                    typeName = "verbs",
                    fileName = "verbs.json",
                    rootFieldName = "verbs"
                },
                new EntryTypeDescriptor
                {
                    typeName = "recipes",
                    fileName = "recipes.json",
                    rootFieldName = "recipes"
                },
                new EntryTypeDescriptor
                {
                    typeName = "decks",
                    fileName = "decks.json",
                    rootFieldName = "decks"
                },
                new EntryTypeDescriptor
                {
                    typeName = "milestones",
                    fileName = "progression.json",
                    rootFieldName = "milestones"
                },
                new EntryTypeDescriptor
                {
                    typeName = "situations",
                    fileName = "situations.json",
                    rootFieldName = "situations"
                },
                new EntryTypeDescriptor
                {
                    typeName = "seasons",
                    fileName = SeasonsFileName,
                    rootFieldName = "seasons"
                },
                new EntryTypeDescriptor
                {
                    typeName = "legacies",
                    fileName = LegaciesFileName,
                    rootFieldName = "legacies"
                },
                new EntryTypeDescriptor
                {
                    typeName = "endings",
                    fileName = EndingsFileName,
                    rootFieldName = "endings"
                },
                new EntryTypeDescriptor
                {
                    typeName = "threats",
                    fileName = ThreatsFileName,
                    rootFieldName = "threats"
                }
            };
        }

        private static string NormalizeEntryTypeName(string entryType)
        {
            var normalized = (entryType ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized == "element")
            {
                return "elements";
            }

            if (normalized == "verb")
            {
                return "verbs";
            }

            if (normalized == "recipe")
            {
                return "recipes";
            }

            if (normalized == "deck")
            {
                return "decks";
            }

            if (normalized == "milestone")
            {
                return "milestones";
            }

            if (normalized == "situation")
            {
                return "situations";
            }

            if (normalized == "season")
            {
                return "seasons";
            }

            if (normalized == "legacy")
            {
                return "legacies";
            }

            if (normalized == "ending")
            {
                return "endings";
            }

            if (normalized == "threat")
            {
                return "threats";
            }

            return normalized;
        }

        private static void BuildTypeMergeDebugReport(
            EntryTypeDescriptor descriptor,
            IReadOnlyList<PackageDescriptor> packages,
            string contentRoot,
            ContentMergeDebugReport report)
        {
            var merged = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var baseSnapshot = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var touchedByPackages = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var deletedByPackage = new Dictionary<string, string>(StringComparer.Ordinal);

            for (var packageIndex = 0; packageIndex < packages.Count; packageIndex += 1)
            {
                var package = packages[packageIndex];
                var files = EnumeratePackageJsonFiles(package);
                foreach (var path in files)
                {
                    var rootToken = ReadJsonTokenOrNull(path, report.errors, contentRoot);
                    if (rootToken == null)
                    {
                        continue;
                    }

                    ValidateSchemaVersion(rootToken, path, report.errors, contentRoot);
                    var entries = TryGetEntryArrayForMerge(
                        rootToken,
                        descriptor.rootFieldName,
                        descriptor.fileName,
                        path,
                        report.errors,
                        contentRoot);
                    if (entries == null)
                    {
                        continue;
                    }

                    foreach (var token in entries)
                    {
                        if (token is not JObject incomingEntry)
                        {
                            continue;
                        }

                        var id = incomingEntry.Value<string>("id") ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(id))
                        {
                            continue;
                        }

                        if (!touchedByPackages.TryGetValue(id, out var packageSet))
                        {
                            packageSet = new HashSet<string>(StringComparer.Ordinal);
                            touchedByPackages[id] = packageSet;
                        }

                        packageSet.Add(package.packageId);

                        var step = new ContentPatchStep
                        {
                            entryType = descriptor.typeName,
                            entryId = id,
                            packageId = package.packageId,
                            file = ToRelativePath(contentRoot, path)
                        };

                        var hadExisting = merged.TryGetValue(id, out var currentEntry);
                        step.beforeSummary = SummarizePatchSnapshot(currentEntry);

                        if (incomingEntry.Value<bool?>("deleted") == true)
                        {
                            merged.Remove(id);
                            deletedByPackage[id] = package.packageId;
                            step.operation = "deleted";
                            step.operationDetail = "delete";
                            step.note = "entry removed permanently";
                            step.snapshotJson = string.Empty;
                            step.deletedByPackageId = package.packageId;
                            step.afterSummary = "<deleted>";
                            report.steps.Add(step);
                            continue;
                        }

                        if (deletedByPackage.TryGetValue(id, out var deletedBy))
                        {
                            step.operation = "ignored";
                            step.note = $"entry was deleted by {deletedBy}";
                            step.snapshotJson = string.Empty;
                            step.deletedByPackageId = deletedBy;
                            step.afterSummary = "<ignored>";
                            report.steps.Add(step);
                            continue;
                        }

                        if (incomingEntry.Value<bool?>("disabled") == true)
                        {
                            merged.Remove(id);
                            step.operation = "disabled";
                            step.operationDetail = "disable";
                            step.note = "entry removed";
                            step.snapshotJson = string.Empty;
                            step.afterSummary = "<disabled>";
                            report.steps.Add(step);
                            continue;
                        }

                        var hasExtends = !string.IsNullOrWhiteSpace(GetExtendsId(incomingEntry));
                        step.operation = hasExtends ? "extends" : (hadExisting ? "patch" : "add");
                        step.operationDetail = DetermineOperationDetail(incomingEntry, step.operation);

                        var mergedObject = BuildMergedObject(
                            id,
                            incomingEntry,
                            merged,
                            path,
                            contentRoot,
                            report.errors,
                            descriptor.typeName);
                        if (mergedObject == null)
                        {
                            step.note = "merge failed";
                            step.afterSummary = "<merge_failed>";
                            report.steps.Add(step);
                            continue;
                        }

                        merged[id] = mergedObject;
                        step.snapshotJson = mergedObject.ToString(Formatting.Indented);
                        step.afterSummary = SummarizePatchSnapshot(mergedObject);
                        report.steps.Add(step);
                    }
                }

                if (packageIndex == 0)
                {
                    baseSnapshot = merged.ToDictionary(
                        pair => pair.Key,
                        pair => (JObject)pair.Value.DeepClone(),
                        StringComparer.Ordinal);
                }
            }

            foreach (var touched in touchedByPackages)
            {
                if (touched.Value.Count <= 1)
                {
                    continue;
                }

                var sortedPackages = touched.Value.OrderBy(value => value, StringComparer.Ordinal);
                report.conflictLines.Add(
                    $"{descriptor.typeName}:{touched.Key} touched by [{string.Join(", ", sortedPackages)}]");
            }

            var allIds = new HashSet<string>(baseSnapshot.Keys, StringComparer.Ordinal);
            foreach (var id in merged.Keys)
            {
                allIds.Add(id);
            }

            foreach (var id in allIds.OrderBy(value => value, StringComparer.Ordinal))
            {
                var hasBase = baseSnapshot.TryGetValue(id, out var baseToken);
                var hasFinal = merged.TryGetValue(id, out var finalToken);
                if (!hasBase && hasFinal)
                {
                    report.diffLines.Add($"{descriptor.typeName}:{id} added by overlays");
                    continue;
                }

                if (hasBase && !hasFinal)
                {
                    if (deletedByPackage.TryGetValue(id, out var deletedBy))
                    {
                        report.diffLines.Add($"{descriptor.typeName}:{id} deleted by overlays ({deletedBy})");
                    }
                    else
                    {
                        report.diffLines.Add($"{descriptor.typeName}:{id} disabled/removed by overlays");
                    }
                    continue;
                }

                if (hasBase && hasFinal && !JToken.DeepEquals(baseToken, finalToken))
                {
                    report.diffLines.Add($"{descriptor.typeName}:{id} changed by overlays");
                }
            }
        }

        private static bool IsPatchDiffReportableStep(ContentPatchStep step)
        {
            if (step == null)
            {
                return false;
            }

            if (string.Equals(step.packageId, BaseFolderName, StringComparison.Ordinal))
            {
                return false;
            }

            return !string.Equals(step.operation, "ignored", StringComparison.Ordinal);
        }

        private static string FormatPatchDiffStepLine(ContentPatchStep step)
        {
            var operationText = !string.IsNullOrWhiteSpace(step.operationDetail)
                ? step.operationDetail
                : NormalizeOperationName(step.operation);

            return $"type={step.entryType} id={step.entryId} src={step.packageId} file={step.file} op={operationText} before={step.beforeSummary} after={step.afterSummary}";
        }

        private static string DetermineOperationDetail(JObject incomingEntry, string fallbackOperation)
        {
            if (incomingEntry == null)
            {
                return NormalizeOperationName(fallbackOperation);
            }

            if (incomingEntry.Value<bool?>("deleted") == true)
            {
                return "delete";
            }

            if (incomingEntry.Value<bool?>("disabled") == true)
            {
                return "disable";
            }

            var operationKinds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in incomingEntry.Properties())
            {
                if (IsRootOperationField(property.Name))
                {
                    operationKinds.Add(MapOperationDirectiveToKind(property.Name));
                    continue;
                }

                if (property.Value is not JObject fieldObject || !IsOperationObject(fieldObject))
                {
                    continue;
                }

                foreach (var opProperty in fieldObject.Properties())
                {
                    if (!IsSupportedOp(opProperty.Name))
                    {
                        continue;
                    }

                    operationKinds.Add(MapOperationDirectiveToKind(opProperty.Name));
                }
            }

            if (operationKinds.Count == 0)
            {
                return NormalizeOperationName(fallbackOperation);
            }

            var orderedKinds = operationKinds
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .OrderBy(GetOperationSortKey)
                .ThenBy(value => value, StringComparer.Ordinal)
                .ToList();
            if (orderedKinds.Count == 1)
            {
                return orderedKinds[0];
            }

            return string.Join("+", orderedKinds);
        }

        private static string MapOperationDirectiveToKind(string directiveName)
        {
            if (string.Equals(directiveName, "$replace", StringComparison.Ordinal))
            {
                return "replace";
            }

            if (string.Equals(directiveName, "$append", StringComparison.Ordinal)
                || string.Equals(directiveName, "$prepend", StringComparison.Ordinal))
            {
                return "append";
            }

            if (string.Equals(directiveName, "$add", StringComparison.Ordinal))
            {
                return "add";
            }

            if (string.Equals(directiveName, "$remove", StringComparison.Ordinal))
            {
                return "remove";
            }

            return string.Empty;
        }

        private static string NormalizeOperationName(string operationName)
        {
            if (string.Equals(operationName, "deleted", StringComparison.Ordinal))
            {
                return "delete";
            }

            if (string.Equals(operationName, "disabled", StringComparison.Ordinal))
            {
                return "disable";
            }

            if (string.Equals(operationName, "extends", StringComparison.Ordinal))
            {
                return "patch";
            }

            return (operationName ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static int GetOperationSortKey(string operationName)
        {
            if (string.Equals(operationName, "delete", StringComparison.Ordinal))
            {
                return 0;
            }

            if (string.Equals(operationName, "disable", StringComparison.Ordinal))
            {
                return 1;
            }

            if (string.Equals(operationName, "replace", StringComparison.Ordinal))
            {
                return 2;
            }

            if (string.Equals(operationName, "append", StringComparison.Ordinal))
            {
                return 3;
            }

            if (string.Equals(operationName, "remove", StringComparison.Ordinal))
            {
                return 4;
            }

            if (string.Equals(operationName, "add", StringComparison.Ordinal))
            {
                return 5;
            }

            if (string.Equals(operationName, "patch", StringComparison.Ordinal))
            {
                return 6;
            }

            return 100;
        }

        private static string SummarizePatchSnapshot(JObject snapshot)
        {
            if (snapshot == null)
            {
                return "<none>";
            }

            var summaryParts = new List<string>(8)
            {
                $"keys={snapshot.Properties().Count()}"
            };

            var label = snapshot.Value<string>("label");
            if (!string.IsNullOrWhiteSpace(label))
            {
                summaryParts.Add($"label=\"{CompactForSummary(label, 24)}\"");
            }

            AppendCountSummary(snapshot, "tags", summaryParts);
            AppendCountSummary(snapshot, "aspects", summaryParts);
            AppendCountSummary(snapshot, "slots", summaryParts);
            AppendCountSummary(snapshot, "outputs", summaryParts);
            AppendCountSummary(snapshot, "entries", summaryParts);
            AppendCountSummary(snapshot, "phases", summaryParts);
            summaryParts.Add($"sig={ComputeStableSignatureHex(snapshot.ToString(Formatting.None))}");

            return string.Join(",", summaryParts);
        }

        private static void AppendCountSummary(JObject snapshot, string fieldName, ICollection<string> summaryParts)
        {
            if (!snapshot.TryGetValue(fieldName, StringComparison.Ordinal, out var token) || token == null)
            {
                return;
            }

            if (token is JArray list && list.Count > 0)
            {
                summaryParts.Add($"{fieldName}={list.Count}");
                return;
            }

            if (token is JObject map && map.Properties().Any())
            {
                summaryParts.Add($"{fieldName}={map.Properties().Count()}");
            }
        }

        private static string CompactForSummary(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var normalized = value
                .Replace('\n', ' ')
                .Replace('\r', ' ')
                .Trim();
            if (normalized.Length <= maxLength)
            {
                return normalized;
            }

            return normalized.Substring(0, Mathf.Max(0, maxLength - 3)) + "...";
        }

        private static string ComputeStableSignatureHex(string value)
        {
            unchecked
            {
                var hash = 2166136261u;
                for (var index = 0; index < (value?.Length ?? 0); index += 1)
                {
                    hash ^= value[index];
                    hash *= 16777619u;
                }

                return hash.ToString("x8");
            }
        }

        private static bool ShouldUseLegacyBase(string preferredBasePath, string legacyRootPath)
        {
            if (Directory.Exists(preferredBasePath) && ContainsAnyContentFile(preferredBasePath))
            {
                return false;
            }

            return ContainsAnyContentFile(legacyRootPath);
        }

        private static bool ContainsAnyContentFile(string folderPath)
        {
            if (!Directory.Exists(folderPath))
            {
                return false;
            }

            var expectedFiles = new[]
            {
                "elements.json",
                "verbs.json",
                "recipes.json",
                "decks.json",
                "influences.json",
                "progression.json",
                "situations.json",
                ThreatsFileName,
                LegaciesFileName,
                EndingsFileName
            };

            foreach (var fileName in expectedFiles)
            {
                if (File.Exists(Path.Combine(folderPath, fileName)))
                {
                    return true;
                }
            }

            return false;
        }

        private static IReadOnlyList<string> EnumeratePackageJsonFiles(PackageDescriptor package)
        {
            if (package == null || string.IsNullOrWhiteSpace(package.rootPath) || !Directory.Exists(package.rootPath))
            {
                return Array.Empty<string>();
            }

            // Deterministic within-package file order: alphabetical filename.
            return Directory
                .GetFiles(package.rootPath, "*.json", SearchOption.TopDirectoryOnly)
                .Where(path =>
                    !Path.GetFileName(path).Equals(ManifestFileName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToList();
        }

        private static JArray TryGetEntryArrayForMerge(
            JToken rootToken,
            string rootFieldName,
            string expectedFileName,
            string filePath,
            ICollection<string> errors,
            string contentRoot)
        {
            var isExpectedFile = Path.GetFileName(filePath)
                .Equals(expectedFileName, StringComparison.OrdinalIgnoreCase);

            if (rootToken is JArray directArray)
            {
                return isExpectedFile ? directArray : null;
            }

            if (rootToken is not JObject rootObject)
            {
                if (isExpectedFile)
                {
                    errors.Add($"{ToRelativePath(contentRoot, filePath)}: root JSON must be an object or array.");
                }

                return null;
            }

            if (!rootObject.TryGetValue(rootFieldName, StringComparison.Ordinal, out var nestedToken))
            {
                if (isExpectedFile)
                {
                    errors.Add($"{ToRelativePath(contentRoot, filePath)}: missing array field '{rootFieldName}'.");
                }

                return null;
            }

            if (nestedToken is JArray nestedArray)
            {
                return nestedArray;
            }

            errors.Add($"{ToRelativePath(contentRoot, filePath)}: field '{rootFieldName}' must be an array.");
            return null;
        }

        private static void MergeJsonEntries(
            PackageDescriptor package,
            string fileName,
            string rootFieldName,
            IDictionary<string, JObject> merged,
            IDictionary<string, string> origins,
            ICollection<string> errors,
            string contentRoot,
            string itemName,
            ISet<string> deletedIds)
        {
            foreach (var path in EnumeratePackageJsonFiles(package))
            {
                var rootToken = ReadJsonTokenOrNull(path, errors, contentRoot);
                if (rootToken == null)
                {
                    continue;
                }

                ValidateSchemaVersion(rootToken, path, errors, contentRoot);

                var entries = TryGetEntryArrayForMerge(
                    rootToken,
                    rootFieldName,
                    fileName,
                    path,
                    errors,
                    contentRoot);
                if (entries == null)
                {
                    continue;
                }

                var seenInFile = new HashSet<string>(StringComparer.Ordinal);
                foreach (var token in entries)
                {
                    if (token is not JObject incomingEntry)
                    {
                        errors.Add(
                            $"{ToRelativePath(contentRoot, path)} entry '<null>': invalid non-object entry for {itemName}.");
                        continue;
                    }

                    var id = incomingEntry.Value<string>("id") ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        errors.Add(
                            $"{ToRelativePath(contentRoot, path)} entry '<unknown>': missing field 'id' for {itemName}.");
                        continue;
                    }

                    if (!seenInFile.Add(id))
                    {
                        errors.Add($"{ToRelativePath(contentRoot, path)} entry '{id}': duplicated id in same file.");
                        continue;
                    }

                    if (incomingEntry.Value<bool?>("deleted") == true)
                    {
                        merged.Remove(id);
                        origins.Remove(id);
                        if (deletedIds != null)
                        {
                            deletedIds.Add(id);
                        }

                        continue;
                    }

                    if (deletedIds != null && deletedIds.Contains(id))
                    {
                        continue;
                    }

                    if (incomingEntry.Value<bool?>("disabled") == true)
                    {
                        merged.Remove(id);
                        origins.Remove(id);
                        continue;
                    }

                    var mergedObject = BuildMergedObject(
                        id,
                        incomingEntry,
                        merged,
                        path,
                        contentRoot,
                        errors,
                        itemName);
                    if (mergedObject == null)
                    {
                        continue;
                    }

                    merged[id] = mergedObject;
                    origins[id] = ToRelativePath(contentRoot, path);
                }
            }
        }

        private static JObject BuildMergedObject(
            string id,
            JObject incomingEntry,
            IDictionary<string, JObject> merged,
            string filePath,
            string contentRoot,
            ICollection<string> errors,
            string itemName)
        {
            JObject working;
            if (merged.TryGetValue(id, out var existingEntry))
            {
                working = (JObject)existingEntry.DeepClone();
            }
            else
            {
                var extendsId = GetExtendsId(incomingEntry);
                if (!string.IsNullOrWhiteSpace(extendsId))
                {
                    if (!merged.TryGetValue(extendsId, out var extendsEntry))
                    {
                        errors.Add(
                            $"{ToRelativePath(contentRoot, filePath)} entry '{id}': extends target '{extendsId}' not found for {itemName}.");
                        return null;
                    }

                    working = (JObject)extendsEntry.DeepClone();
                }
                else
                {
                    working = new JObject();
                }
            }

            ApplyPatchObject(working, incomingEntry, filePath, contentRoot, errors);
            working["id"] = id;
            working.Remove("extends");
            working.Remove("$extends");
            working.Remove("disabled");
            working.Remove("deleted");
            return working;
        }

        private static string GetExtendsId(JObject entry)
        {
            var rawExtends = entry?.Value<string>("$extends");
            if (string.IsNullOrWhiteSpace(rawExtends))
            {
                rawExtends = entry?.Value<string>("extends");
            }

            return rawExtends != null ? rawExtends.Trim() : string.Empty;
        }

        private static void ApplyPatchObject(
            JObject target,
            JObject patch,
            string filePath,
            string contentRoot,
            ICollection<string> errors)
        {
            var deferredFieldOperations = new List<(string fieldName, JObject operations)>();
            foreach (var property in patch.Properties())
            {
                if (IsMetaField(property.Name))
                {
                    continue;
                }

                if (IsRootOperationField(property.Name))
                {
                    continue;
                }

                if (property.Value is JObject operationObject && IsOperationObject(operationObject))
                {
                    deferredFieldOperations.Add((property.Name, operationObject));
                }
                else
                {
                    if (property.Name.StartsWith("$", StringComparison.Ordinal))
                    {
                        errors.Add(
                            $"{ToRelativePath(contentRoot, filePath)}: unknown directive '{property.Name}'.");
                        continue;
                    }

                    target[property.Name] = property.Value?.DeepClone();
                }
            }

            foreach (var operation in deferredFieldOperations)
            {
                ApplyFieldOperations(
                    target,
                    operation.fieldName,
                    operation.operations,
                    filePath,
                    contentRoot,
                    errors);
            }

            ApplyRootOperationMap(target, patch, "$replace", filePath, contentRoot, errors);
            ApplyRootOperationMap(target, patch, "$append", filePath, contentRoot, errors);
            ApplyRootOperationMap(target, patch, "$add", filePath, contentRoot, errors);
            ApplyRootOperationMap(target, patch, "$remove", filePath, contentRoot, errors);
        }

        private static bool IsMetaField(string fieldName)
        {
            return fieldName.Equals("id", StringComparison.Ordinal)
                   || fieldName.Equals("extends", StringComparison.Ordinal)
                   || fieldName.Equals("$extends", StringComparison.Ordinal)
                   || fieldName.Equals("disabled", StringComparison.Ordinal)
                   || fieldName.Equals("deleted", StringComparison.Ordinal);
        }

        private static bool IsRootOperationField(string fieldName)
        {
            return fieldName.Equals("$append", StringComparison.Ordinal)
                   || fieldName.Equals("$add", StringComparison.Ordinal)
                   || fieldName.Equals("$remove", StringComparison.Ordinal)
                   || fieldName.Equals("$replace", StringComparison.Ordinal);
        }

        private static bool IsOperationObject(JObject value)
        {
            foreach (var property in value.Properties())
            {
                if (IsSupportedOp(property.Name))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSupportedOp(string operationName)
        {
            return operationName.Equals("$append", StringComparison.Ordinal)
                   || operationName.Equals("$prepend", StringComparison.Ordinal)
                   || operationName.Equals("$add", StringComparison.Ordinal)
                   || operationName.Equals("$remove", StringComparison.Ordinal)
                   || operationName.Equals("$replace", StringComparison.Ordinal);
        }

        private static void ApplyFieldOperations(
            JObject target,
            string fieldName,
            JObject operations,
            string filePath,
            string contentRoot,
            ICollection<string> errors)
        {
            var hasReplace = operations["$replace"] != null;
            var hasAdditionalOps = operations["$append"] != null
                                   || operations["$prepend"] != null
                                   || operations["$add"] != null
                                   || operations["$remove"] != null;
            if (operations["$replace"] != null)
            {
                target[fieldName] = operations["$replace"]?.DeepClone();
            }

            if (hasReplace && !hasAdditionalOps)
            {
                return;
            }

            var current = target[fieldName];
            var treatAsObject = current is JObject
                                || operations["$add"] is JObject;

            if (treatAsObject)
            {
                ApplyObjectFieldOps(target, fieldName, operations, filePath, contentRoot, errors);
                return;
            }

            ApplyArrayFieldOps(target, fieldName, operations, filePath, contentRoot, errors);
        }

        private static void ApplyRootOperationMap(
            JObject target,
            JObject patch,
            string operationName,
            string filePath,
            string contentRoot,
            ICollection<string> errors)
        {
            if (!patch.TryGetValue(operationName, StringComparison.Ordinal, out var operationToken)
                || operationToken == null
                || operationToken.Type == JTokenType.Null)
            {
                return;
            }

            if (operationToken is not JObject operationMap)
            {
                errors.Add(
                    $"{ToRelativePath(contentRoot, filePath)}: '{operationName}' must be a JSON object.");
                return;
            }

            foreach (var pair in operationMap.Properties())
            {
                if (string.IsNullOrWhiteSpace(pair.Name))
                {
                    errors.Add($"{ToRelativePath(contentRoot, filePath)}: '{operationName}' has an empty field name.");
                    continue;
                }

                if (operationName.Equals("$replace", StringComparison.Ordinal))
                {
                    target[pair.Name] = pair.Value?.DeepClone();
                    continue;
                }

                var fieldOps = new JObject
                {
                    [operationName] = pair.Value?.DeepClone()
                };
                ApplyFieldOperations(target, pair.Name, fieldOps, filePath, contentRoot, errors);
            }
        }

        private static bool IsObjectKeyRemoveToken(JToken token)
        {
            if (token == null)
            {
                return false;
            }

            if (token.Type == JTokenType.String)
            {
                return true;
            }

            if (token is not JArray array)
            {
                return false;
            }

            return array.All(item => item != null && item.Type == JTokenType.String);
        }

        private static void ApplyObjectFieldOps(
            JObject target,
            string fieldName,
            JObject operations,
            string filePath,
            string contentRoot,
            ICollection<string> errors)
        {
            var map = target[fieldName] is JObject currentMap
                ? (JObject)currentMap.DeepClone()
                : new JObject();

            var addToken = operations["$add"];
            if (addToken is JObject additions)
            {
                foreach (var pair in additions.Properties())
                {
                    map[pair.Name] = pair.Value?.DeepClone();
                }
            }
            else if (addToken != null)
            {
                errors.Add(
                    $"{ToRelativePath(contentRoot, filePath)} field '{fieldName}': object $add must be a JSON object.");
            }

            var removeToken = operations["$remove"];
            if (removeToken is JArray removeArray)
            {
                foreach (var token in removeArray)
                {
                    if (token.Type == JTokenType.String)
                    {
                        map.Remove(token.Value<string>());
                    }
                    else
                    {
                        errors.Add(
                            $"{ToRelativePath(contentRoot, filePath)} field '{fieldName}': object $remove only accepts string keys.");
                    }
                }
            }
            else if (removeToken != null && removeToken.Type == JTokenType.String)
            {
                map.Remove(removeToken.Value<string>());
            }
            else if (removeToken != null)
            {
                errors.Add(
                    $"{ToRelativePath(contentRoot, filePath)} field '{fieldName}': object $remove must be string or string array.");
            }

            foreach (var property in operations.Properties())
            {
                if (!IsSupportedOp(property.Name))
                {
                    errors.Add(
                        $"{ToRelativePath(contentRoot, filePath)} field '{fieldName}': unknown op '{property.Name}'.");
                    continue;
                }

                if (property.Name.Equals("$append", StringComparison.Ordinal)
                    || property.Name.Equals("$prepend", StringComparison.Ordinal))
                {
                    errors.Add(
                        $"{ToRelativePath(contentRoot, filePath)} field '{fieldName}': $append/$prepend are array-only ops.");
                }
            }

            target[fieldName] = map;
        }

        private static void ApplyArrayFieldOps(
            JObject target,
            string fieldName,
            JObject operations,
            string filePath,
            string contentRoot,
            ICollection<string> errors)
        {
            var list = target[fieldName] is JArray currentList
                ? (JArray)currentList.DeepClone()
                : new JArray();

            if (operations["$prepend"] != null)
            {
                var prependValues = EnumerateOperationValues(operations["$prepend"]).ToList();
                for (var index = prependValues.Count - 1; index >= 0; index -= 1)
                {
                    list.Insert(0, prependValues[index].DeepClone());
                }
            }

            if (operations["$append"] != null)
            {
                foreach (var value in EnumerateOperationValues(operations["$append"]))
                {
                    list.Add(value.DeepClone());
                }
            }

            if (operations["$add"] != null)
            {
                foreach (var value in EnumerateOperationValues(operations["$add"]))
                {
                    if (!list.Any(existing => AreListEntriesEquivalent(existing, value)))
                    {
                        list.Add(value.DeepClone());
                    }
                }
            }

            if (operations["$remove"] != null)
            {
                var removeValues = EnumerateOperationValues(operations["$remove"]).ToList();
                for (var index = list.Count - 1; index >= 0; index -= 1)
                {
                    if (removeValues.Any(value => DoesRemoveTokenMatch(value, list[index])))
                    {
                        list.RemoveAt(index);
                    }
                }
            }

            foreach (var property in operations.Properties())
            {
                if (!IsSupportedOp(property.Name))
                {
                    errors.Add(
                        $"{ToRelativePath(contentRoot, filePath)} field '{fieldName}': unknown op '{property.Name}'.");
                }
            }

            target[fieldName] = list;
        }

        private static IEnumerable<JToken> EnumerateOperationValues(JToken token)
        {
            if (token == null)
            {
                yield break;
            }

            if (token is JArray array)
            {
                foreach (var item in array)
                {
                    yield return item;
                }

                yield break;
            }

            yield return token;
        }

        private static bool AreListEntriesEquivalent(JToken left, JToken right)
        {
            var leftId = TryGetTokenId(left);
            var rightId = TryGetTokenId(right);
            if (!string.IsNullOrWhiteSpace(leftId) && !string.IsNullOrWhiteSpace(rightId))
            {
                return leftId.Equals(rightId, StringComparison.Ordinal);
            }

            return JToken.DeepEquals(left, right);
        }

        private static bool DoesRemoveTokenMatch(JToken removeToken, JToken existing)
        {
            if (removeToken == null)
            {
                return false;
            }

            if (removeToken.Type == JTokenType.String)
            {
                var removeId = removeToken.Value<string>() ?? string.Empty;
                var existingId = TryGetTokenId(existing);
                if (!string.IsNullOrWhiteSpace(existingId))
                {
                    return existingId.Equals(removeId, StringComparison.Ordinal);
                }

                return existing?.Type == JTokenType.String
                       && string.Equals(existing.Value<string>(), removeId, StringComparison.Ordinal);
            }

            return AreListEntriesEquivalent(removeToken, existing);
        }

        private static string TryGetTokenId(JToken token)
        {
            if (token is not JObject tokenObject)
            {
                return string.Empty;
            }

            var id = tokenObject.Value<string>("id");
            return id != null ? id.Trim() : string.Empty;
        }

        private static JToken ReadJsonTokenOrNull(string filePath, ICollection<string> errors, string contentRoot)
        {
            try
            {
                var raw = File.ReadAllText(filePath);
                return JToken.Parse(raw);
            }
            catch (Exception exception)
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: {exception.Message}");
                return null;
            }
        }

        private static JArray GetEntryArray(
            JToken rootToken,
            string rootFieldName,
            string filePath,
            ICollection<string> errors,
            string contentRoot)
        {
            if (rootToken is JArray directArray)
            {
                return directArray;
            }

            if (rootToken is not JObject rootObject)
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: root JSON must be an object or array.");
                return null;
            }

            if (rootObject[rootFieldName] is JArray nestedArray)
            {
                return nestedArray;
            }

            errors.Add($"{ToRelativePath(contentRoot, filePath)}: missing array field '{rootFieldName}'.");
            return null;
        }

        private static void ValidateSchemaVersion(
            JToken rootToken,
            string filePath,
            ICollection<string> errors,
            string contentRoot)
        {
            if (rootToken is not JObject rootObject)
            {
                return;
            }

            if (!rootObject.TryGetValue("schemaVersion", StringComparison.Ordinal, out var versionToken))
            {
                return;
            }

            if (versionToken == null || versionToken.Type == JTokenType.Null)
            {
                return;
            }

            if (!int.TryParse(versionToken.ToString(), out var schemaVersion))
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: schemaVersion must be an integer.");
                return;
            }

            if (schemaVersion < 1)
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: schemaVersion must be >= 1.");
                return;
            }

            if (schemaVersion > SupportedSchemaVersion)
            {
                errors.Add(
                    $"{ToRelativePath(contentRoot, filePath)}: schemaVersion {schemaVersion} is newer than runtime support ({SupportedSchemaVersion}).");
            }
        }

        private static Dictionary<string, T> DeserializeMergedEntries<T>(
            IReadOnlyDictionary<string, JObject> mergedEntries,
            IReadOnlyDictionary<string, string> origins,
            string fallbackFileName,
            ICollection<string> errors)
            where T : class
        {
            var typed = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (var pair in mergedEntries)
            {
                try
                {
                    var value = pair.Value.ToObject<T>();
                    if (value == null)
                    {
                        throw new InvalidDataException("failed to deserialize entry.");
                    }

                    typed[pair.Key] = value;
                }
                catch (Exception exception)
                {
                    var entryPath = BuildEntryPath(fallbackFileName, pair.Key, origins);
                    errors.Add($"{entryPath}: {exception.Message}");
                }
            }

            return typed;
        }

        private static void MergeLocalization(
            PackageDescriptor package,
            IDictionary<string, string> merged,
            List<string> errors,
            string contentRoot)
        {
            var localizationDirectory = Path.Combine(package.rootPath, "loc");
            if (!Directory.Exists(localizationDirectory))
            {
                return;
            }

            var files = Directory.GetFiles(localizationDirectory, "*.json")
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToList();

            foreach (var file in files)
            {
                Dictionary<string, string> dictionary;
                try
                {
                    dictionary = DeserializeFile<Dictionary<string, string>>(file) ?? new Dictionary<string, string>();
                }
                catch (Exception exception)
                {
                    errors.Add($"{ToRelativePath(contentRoot, file)}: {exception.Message}");
                    continue;
                }

                foreach (var pair in dictionary)
                {
                    merged[pair.Key] = pair.Value;
                }
            }
        }

        private static WorldDefinition LoadWorldDefinition(string contentRoot, ICollection<string> errors)
        {
            var filePath = Path.Combine(contentRoot, WorldFileName);
            if (!File.Exists(filePath))
            {
                errors.Add($"Missing required content file: {WorldFileName}");
                return new WorldDefinition();
            }

            var rootToken = ReadJsonTokenOrNull(filePath, errors, contentRoot);
            if (rootToken == null)
            {
                return new WorldDefinition();
            }

            ValidateSchemaVersion(rootToken, filePath, errors, contentRoot);
            if (rootToken is not JObject rootObject)
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: root JSON must be an object.");
                return new WorldDefinition();
            }

            if (rootObject["world"] is not JObject worldToken)
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: missing object field 'world'.");
                return new WorldDefinition();
            }

            try
            {
                var world = worldToken.ToObject<WorldDefinition>();
                return world ?? new WorldDefinition();
            }
            catch (Exception exception)
            {
                errors.Add($"{ToRelativePath(contentRoot, filePath)}: {exception.Message}");
                return new WorldDefinition();
            }
        }

        private static Dictionary<string, SeasonDefinition> LoadSeasons(
            IReadOnlyList<PackageDescriptor> packages,
            string contentRoot,
            ICollection<string> errors)
        {
            var mergedSeasons = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var seasonOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var deletedSeasonIds = new HashSet<string>(StringComparer.Ordinal);
            var hasAnySource = false;

            void MergeSeasonFile(string filePath)
            {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                    return;
                }

                var normalizedPath = Path.GetFullPath(filePath);
                if (!seenFiles.Add(normalizedPath))
                {
                    return;
                }

                if (!File.Exists(normalizedPath))
                {
                    return;
                }

                hasAnySource = true;
                var rootToken = ReadJsonTokenOrNull(normalizedPath, errors, contentRoot);
                if (rootToken == null)
                {
                    return;
                }

                ValidateSchemaVersion(rootToken, normalizedPath, errors, contentRoot);
                var entries = TryGetEntryArrayForMerge(
                    rootToken,
                    "seasons",
                    SeasonsFileName,
                    normalizedPath,
                    errors,
                    contentRoot);
                if (entries == null)
                {
                    return;
                }

                var seenInFile = new HashSet<string>(StringComparer.Ordinal);
                for (var index = 0; index < entries.Count; index += 1)
                {
                    if (entries[index] is not JObject seasonObject)
                    {
                        errors.Add($"{ToRelativePath(contentRoot, normalizedPath)} seasons[{index}]: entry must be an object.");
                        continue;
                    }

                    var seasonId = seasonObject.Value<string>("id") ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(seasonId))
                    {
                        errors.Add($"{ToRelativePath(contentRoot, normalizedPath)} seasons[{index}]: missing field 'id'.");
                        continue;
                    }

                    if (!seenInFile.Add(seasonId))
                    {
                        errors.Add($"{ToRelativePath(contentRoot, normalizedPath)} seasons[{index}]: duplicated id '{seasonId}' in same file.");
                        continue;
                    }

                    if (seasonObject.Value<bool?>("deleted") == true)
                    {
                        mergedSeasons.Remove(seasonId);
                        seasonOrigins.Remove(seasonId);
                        deletedSeasonIds.Add(seasonId);
                        continue;
                    }

                    if (deletedSeasonIds.Contains(seasonId))
                    {
                        continue;
                    }

                    if (seasonObject.Value<bool?>("disabled") == true)
                    {
                        mergedSeasons.Remove(seasonId);
                        seasonOrigins.Remove(seasonId);
                        continue;
                    }

                    var mergedObject = BuildMergedObject(
                        seasonId,
                        seasonObject,
                        mergedSeasons,
                        normalizedPath,
                        contentRoot,
                        errors,
                        "season");
                    if (mergedObject == null)
                    {
                        continue;
                    }

                    mergedSeasons[seasonId] = mergedObject;
                    seasonOrigins[seasonId] = ToRelativePath(contentRoot, normalizedPath);
                }
            }

            // Backward compatibility for existing projects: keep root-level seasons.json support.
            MergeSeasonFile(Path.Combine(contentRoot, SeasonsFileName));
            foreach (var package in packages ?? Array.Empty<PackageDescriptor>())
            {
                foreach (var jsonFile in EnumeratePackageJsonFiles(package))
                {
                    MergeSeasonFile(jsonFile);
                }
            }

            if (!hasAnySource)
            {
                errors.Add($"Missing required content file: {SeasonsFileName}");
                return new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal);
            }

            var seasonsById = DeserializeMergedEntries<SeasonDefinition>(
                mergedSeasons,
                seasonOrigins,
                SeasonsFileName,
                errors);
            foreach (var season in seasonsById.Values)
            {
                ApplySeasonDefaults(season);
            }

            return seasonsById;
        }

        private static void ApplySeasonDefaults(SeasonDefinition season)
        {
            if (season == null)
            {
                return;
            }

            season.tags ??= new List<string>();
            season.aspects ??= new Dictionary<string, int>(StringComparer.Ordinal);

            if (!season.tags.Any(tag => string.Equals(tag, "season", StringComparison.Ordinal)))
            {
                season.tags.Add("season");
            }

            if (!season.aspects.TryGetValue("season", out var seasonValue) || seasonValue < 1)
            {
                season.aspects["season"] = 1;
            }
        }

        private static Dictionary<string, InfluenceTierDefinition> LoadInfluences(
            IReadOnlyList<PackageDescriptor> packages,
            string contentRoot,
            ICollection<string> errors,
            out Dictionary<string, string> influenceGroupById)
        {
            influenceGroupById = new Dictionary<string, string>(StringComparer.Ordinal);
            var mergedGroups = new Dictionary<string, JObject>(StringComparer.Ordinal);
            var groupOrigins = new Dictionary<string, string>(StringComparer.Ordinal);
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var deletedGroupIds = new HashSet<string>(StringComparer.Ordinal);

            var hasAnySource = false;
            void MergeInfluenceFile(string filePath)
            {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                    return;
                }

                var normalizedPath = Path.GetFullPath(filePath);
                if (!seenFiles.Add(normalizedPath))
                {
                    return;
                }

                if (!File.Exists(normalizedPath))
                {
                    return;
                }

                hasAnySource = true;
                var rootToken = ReadJsonTokenOrNull(normalizedPath, errors, contentRoot);
                if (rootToken == null)
                {
                    return;
                }

                ValidateSchemaVersion(rootToken, normalizedPath, errors, contentRoot);
                var entries = TryGetEntryArrayForMerge(
                    rootToken,
                    "influences",
                    InfluencesFileName,
                    normalizedPath,
                    errors,
                    contentRoot);
                if (entries == null)
                {
                    return;
                }

                var seenInFile = new HashSet<string>(StringComparer.Ordinal);
                for (var index = 0; index < entries.Count; index += 1)
                {
                    if (entries[index] is not JObject incomingGroup)
                    {
                        errors.Add($"{ToRelativePath(contentRoot, normalizedPath)} influences[{index}]: entry must be an object.");
                        continue;
                    }

                    var groupId = (incomingGroup.Value<string>("group") ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(groupId))
                    {
                        errors.Add($"{ToRelativePath(contentRoot, normalizedPath)} influences[{index}]: missing field 'group'.");
                        continue;
                    }

                    if (!seenInFile.Add(groupId))
                    {
                        errors.Add($"{ToRelativePath(contentRoot, normalizedPath)} influences[{index}]: duplicated group '{groupId}' in same file.");
                        continue;
                    }

                    if (incomingGroup.Value<bool?>("deleted") == true)
                    {
                        mergedGroups.Remove(groupId);
                        groupOrigins.Remove(groupId);
                        deletedGroupIds.Add(groupId);
                        continue;
                    }

                    if (deletedGroupIds.Contains(groupId))
                    {
                        continue;
                    }

                    if (incomingGroup.Value<bool?>("disabled") == true)
                    {
                        mergedGroups.Remove(groupId);
                        groupOrigins.Remove(groupId);
                        continue;
                    }

                    var entryWithSyntheticId = (JObject)incomingGroup.DeepClone();
                    entryWithSyntheticId["id"] = groupId;
                    var mergedObject = BuildMergedObject(
                        groupId,
                        entryWithSyntheticId,
                        mergedGroups,
                        normalizedPath,
                        contentRoot,
                        errors,
                        "influence group");
                    if (mergedObject == null)
                    {
                        continue;
                    }

                    mergedObject.Remove("id");
                    mergedObject["group"] = groupId;
                    mergedGroups[groupId] = mergedObject;
                    groupOrigins[groupId] = ToRelativePath(contentRoot, normalizedPath);
                }
            }

            MergeInfluenceFile(Path.Combine(contentRoot, InfluencesFileName));
            foreach (var package in packages ?? Array.Empty<PackageDescriptor>())
            {
                foreach (var jsonFile in EnumeratePackageJsonFiles(package))
                {
                    MergeInfluenceFile(jsonFile);
                }
            }

            if (!hasAnySource)
            {
                errors.Add($"Missing required content file: {InfluencesFileName}");
                return new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal);
            }

            var influenceById = new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal);
            foreach (var pair in mergedGroups.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var groupId = pair.Key;
                var groupObject = pair.Value;
                var sourcePath = groupOrigins.TryGetValue(groupId, out var origin)
                    ? origin
                    : InfluencesFileName;

                InfluenceGroupDefinition groupDefinition;
                try
                {
                    groupDefinition = groupObject.ToObject<InfluenceGroupDefinition>();
                }
                catch (Exception exception)
                {
                    errors.Add($"{sourcePath} influences group '{groupId}': {exception.Message}");
                    continue;
                }

                if (groupDefinition == null)
                {
                    errors.Add($"{sourcePath} influences group '{groupId}': invalid group object.");
                    continue;
                }

                groupDefinition.group = string.IsNullOrWhiteSpace(groupDefinition.group)
                    ? groupId
                    : groupDefinition.group.Trim();

                var tiers = groupDefinition.tiers ?? new List<InfluenceTierDefinition>();
                if (tiers.Count == 0)
                {
                    errors.Add($"{sourcePath} influences group '{groupDefinition.group}': tiers must not be empty.");
                    continue;
                }

                for (var tierIndex = 0; tierIndex < tiers.Count; tierIndex += 1)
                {
                    var tierDefinition = tiers[tierIndex];
                    var tierPath = $"{sourcePath} influences group '{groupDefinition.group}' tiers[{tierIndex}]";
                    if (tierDefinition == null || string.IsNullOrWhiteSpace(tierDefinition.id))
                    {
                        errors.Add($"{tierPath}: missing field 'id'.");
                        continue;
                    }

                    if (tierDefinition.tier <= 0)
                    {
                        errors.Add($"{tierPath}: tier must be >= 1.");
                    }

                    ApplyInfluenceDefaults(groupDefinition.group, tierDefinition);

                    if (influenceById.ContainsKey(tierDefinition.id))
                    {
                        errors.Add($"{tierPath}: duplicated influence id '{tierDefinition.id}'.");
                        continue;
                    }

                    influenceById[tierDefinition.id] = tierDefinition;
                    influenceGroupById[tierDefinition.id] = groupDefinition.group;
                }
            }

            return influenceById;
        }

        private static void ApplyInfluenceDefaults(string groupId, InfluenceTierDefinition definition)
        {
            if (definition == null)
            {
                return;
            }

            definition.tags ??= new List<string>();
            definition.aspects ??= new Dictionary<string, int>(StringComparer.Ordinal);

            if (!definition.tags.Any(tag => string.Equals(tag, "influence", StringComparison.Ordinal)))
            {
                definition.tags.Add("influence");
            }

            if (!definition.aspects.TryGetValue("tier", out var tierValue) || tierValue <= 0)
            {
                definition.aspects["tier"] = Math.Max(1, definition.tier);
            }

            if (!string.IsNullOrWhiteSpace(groupId) && !definition.aspects.ContainsKey(groupId))
            {
                definition.aspects[groupId] = Math.Max(1, definition.tier);
            }
        }

        private static void ValidateWorldAndSeasons(
            WorldDefinition world,
            IReadOnlyDictionary<string, SeasonDefinition> seasonsById,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, DeckDefinition> decksById,
            ICollection<string> errors)
        {
            if (world == null)
            {
                errors.Add($"{WorldFileName}: world object is required.");
                return;
            }

            if (seasonsById == null || seasonsById.Count == 0)
            {
                errors.Add($"{SeasonsFileName}: at least one season is required.");
            }

            if (string.IsNullOrWhiteSpace(world.seasonDeckId))
            {
                errors.Add($"{WorldFileName}: world.seasonDeckId is required.");
            }
            else if (!decksById.TryGetValue(world.seasonDeckId, out var seasonDeck))
            {
                errors.Add($"{WorldFileName}: world.seasonDeckId '{world.seasonDeckId}' missing in decks.");
            }
            else if (!NormalizeDeckType(seasonDeck.type).Equals("seasons", StringComparison.Ordinal))
            {
                errors.Add($"{WorldFileName}: world.seasonDeckId '{world.seasonDeckId}' must reference a deck with type='seasons'.");
            }

            if (!string.IsNullOrWhiteSpace(world.startSeasonId)
                && (seasonsById == null || !seasonsById.ContainsKey(world.startSeasonId)))
            {
                errors.Add($"{WorldFileName}: world.startSeasonId '{world.startSeasonId}' missing in seasons.");
            }

            if (world.defaultSeasonDurationSec <= 0f)
            {
                errors.Add($"{WorldFileName}: world.defaultSeasonDurationSec must be > 0.");
            }

            foreach (var season in seasonsById ?? new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal))
            {
                var seasonId = season.Key;
                var definition = season.Value ?? new SeasonDefinition();
                var seasonPath = $"{SeasonsFileName} entry '{seasonId}'";

                if (definition.durationSec <= 0f)
                {
                    errors.Add($"{seasonPath}: durationSec must be > 0.");
                }

                foreach (var binding in definition.activeDecks ?? new List<SeasonDeckBinding>())
                {
                    if (binding == null || string.IsNullOrWhiteSpace(binding.deckId))
                    {
                        errors.Add($"{seasonPath}: activeDecks.deckId is required.");
                        continue;
                    }

                    if (!decksById.ContainsKey(binding.deckId))
                    {
                        errors.Add($"{seasonPath}: activeDecks.deckId '{binding.deckId}' missing in decks.");
                    }
                }

                ValidateSeasonOutputEntries(definition.onStartOutputs, $"{seasonPath} onStartOutputs", cardsById, influencesById, errors);
                ValidateSeasonOutputEntries(definition.onExpireOutputs, $"{seasonPath} onExpireOutputs", cardsById, influencesById, errors);
            }
        }

        private static void ValidateSeasonOutputEntries(
            IReadOnlyList<OutputEntry> outputs,
            string pathPrefix,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            ICollection<string> errors)
        {
            if (outputs == null)
            {
                return;
            }

            for (var index = 0; index < outputs.Count; index += 1)
            {
                var output = outputs[index];
                var path = $"{pathPrefix}[{index}]";
                if (output == null || string.IsNullOrWhiteSpace(output.id))
                {
                    errors.Add($"{path}: output id is required.");
                    continue;
                }

                if (!IsCardOrInfluenceId(output.id, cardsById, influencesById))
                {
                    errors.Add($"{path}: missing output id '{output.id}'.");
                }
            }
        }

        private static bool IsCardOrInfluenceId(
            string definitionId,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById)
        {
            if (string.IsNullOrWhiteSpace(definitionId))
            {
                return false;
            }

            return cardsById.ContainsKey(definitionId)
                   || (influencesById != null && influencesById.ContainsKey(definitionId));
        }

        private static bool IsCardLikeId(
            string definitionId,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, SeasonDefinition> seasonsById)
        {
            return IsCardOrInfluenceId(definitionId, cardsById, influencesById)
                   || (seasonsById != null && seasonsById.ContainsKey(definitionId));
        }

        private static bool IsSupportedDeckType(string deckType)
        {
            return deckType.Equals("cards", StringComparison.Ordinal)
                   || deckType.Equals("seasons", StringComparison.Ordinal);
        }

        private static string NormalizeDeckType(string deckType)
        {
            if (string.IsNullOrWhiteSpace(deckType))
            {
                return "cards";
            }

            return deckType.Trim().ToLowerInvariant();
        }

        private static List<string> NormalizeStringList(IEnumerable<string> values)
        {
            var normalized = new List<string>();
            if (values == null)
            {
                return normalized;
            }

            foreach (var value in values)
            {
                var item = value != null ? value.Trim() : string.Empty;
                if (item.Length == 0 || normalized.Contains(item))
                {
                    continue;
                }

                normalized.Add(item);
            }

            return normalized;
        }

        private static Dictionary<string, int> NormalizeAspectDeltaMap(IReadOnlyDictionary<string, int> values)
        {
            var normalized = new Dictionary<string, int>(StringComparer.Ordinal);
            if (values == null)
            {
                return normalized;
            }

            foreach (var key in values.Keys.OrderBy(item => item, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                values.TryGetValue(key, out var value);
                if (value != 0)
                {
                    normalized[key] = value;
                }
            }

            return normalized;
        }

        private static string NormalizeRecipeTarget(string target)
        {
            return string.IsNullOrWhiteSpace(target) ? "inputs" : target.Trim();
        }

        private static bool IsValidRecipeTarget(
            string target,
            IReadOnlyCollection<string> verbSlotIds)
        {
            if (string.Equals(target, "inputs", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!target.StartsWith("slot:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var slotId = target.Substring(5).Trim();
            return slotId.Length > 0 && verbSlotIds.Contains(slotId);
        }

        private static void ValidateResolvedGraph(
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, string> cardOrigins,
            IReadOnlyDictionary<string, VerbDefinition> verbsById,
            IReadOnlyDictionary<string, string> verbOrigins,
            IReadOnlyDictionary<string, RecipeDefinition> recipesById,
            IReadOnlyDictionary<string, string> recipeOrigins,
            IReadOnlyDictionary<string, DeckDefinition> decksById,
            IReadOnlyDictionary<string, string> deckOrigins,
            IReadOnlyDictionary<string, MilestoneDefinition> milestonesById,
            IReadOnlyDictionary<string, string> milestoneOrigins,
            IReadOnlyDictionary<string, SituationDefinition> situationsById,
            IReadOnlyDictionary<string, string> situationOrigins,
            IReadOnlyDictionary<string, LegacyDefinition> legaciesById,
            IReadOnlyDictionary<string, string> legacyOrigins,
            IReadOnlyDictionary<string, EndingDefinition> endingsById,
            IReadOnlyDictionary<string, string> endingOrigins,
            IReadOnlyDictionary<string, ThreatDefinition> threatsById,
            IReadOnlyDictionary<string, string> threatOrigins,
            WorldDefinition world,
            IReadOnlyDictionary<string, SeasonDefinition> seasonsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, string> influenceGroupById,
            ICollection<string> errors)
        {
            foreach (var card in cardsById.Values)
            {
                var cardPath = BuildEntryPath("elements.json", card.id, cardOrigins);
                if (card.uniquenessGroup != null)
                {
                    var trimmedGroup = card.uniquenessGroup.Trim();
                    if (card.uniquenessGroup.Length > 0 && trimmedGroup.Length == 0)
                    {
                        errors.Add($"{cardPath}: uniquenessGroup must not be whitespace-only.");
                    }

                    card.uniquenessGroup = trimmedGroup;
                }

                if (!string.IsNullOrWhiteSpace(card.decayTo)
                    && !IsCardOrInfluenceId(card.decayTo, cardsById, influencesById))
                {
                    errors.Add($"{cardPath}: missing decayTo target '{card.decayTo}'.");
                }

                foreach (var hiddenAspect in card.hiddenAspects ?? new List<string>())
                {
                    if (string.IsNullOrWhiteSpace(hiddenAspect))
                    {
                        errors.Add($"{cardPath}: hiddenAspects contains empty value.");
                    }
                }
            }

            foreach (var verb in verbsById.Values)
            {
                var verbPath = BuildEntryPath("verbs.json", verb.id, verbOrigins);
                var seenSlotIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var slot in verb.slots ?? new List<SlotDefinition>())
                {
                    if (string.IsNullOrWhiteSpace(slot.id))
                    {
                        errors.Add($"{verbPath}: slot missing field 'id'.");
                        continue;
                    }

                    if (!seenSlotIds.Add(slot.id))
                    {
                        errors.Add($"{verbPath}: duplicated slot id '{slot.id}'.");
                    }

                    if (slot.maxCards < 1)
                    {
                        errors.Add($"{verbPath} slot '{slot.id}': maxCards must be >= 1.");
                        continue;
                    }

                    if (slot.maxCards != 1)
                    {
                        errors.Add($"{verbPath} slot '{slot.id}': runtime currently supports maxCards == 1.");
                    }

                    if (slot.greedyIntervalSec <= 0f)
                    {
                        errors.Add($"{verbPath} slot '{slot.id}': greedyIntervalSec must be > 0.");
                    }

                    if (slot.greedyMaxPerTick < 1)
                    {
                        errors.Add($"{verbPath} slot '{slot.id}': greedyMaxPerTick must be >= 1.");
                    }

                    slot.greedyIntervalSec = Mathf.Max(0.01f, slot.greedyIntervalSec);
                    slot.greedyMaxPerTick = Mathf.Max(1, slot.greedyMaxPerTick);

                    if (slot.greedyPriorityTags == null)
                    {
                        slot.greedyPriorityTags = new List<string>();
                    }
                    else
                    {
                        var normalizedGreedyTags = new List<string>();
                        foreach (var tag in slot.greedyPriorityTags)
                        {
                            var normalizedTag = tag != null ? tag.Trim() : string.Empty;
                            if (normalizedTag.Length == 0 || normalizedGreedyTags.Contains(normalizedTag))
                            {
                                continue;
                            }

                            normalizedGreedyTags.Add(normalizedTag);
                        }

                        slot.greedyPriorityTags = normalizedGreedyTags;
                    }
                }
            }

            foreach (var recipe in recipesById.Values)
            {
                var recipePath = BuildEntryPath("recipes.json", recipe.id, recipeOrigins);
                if (!verbsById.TryGetValue(recipe.verbId, out var verb))
                {
                    errors.Add($"{recipePath}: missing verbId '{recipe.verbId}'.");
                    continue;
                }

                var verbSlotIds = new HashSet<string>(
                    (verb.slots ?? new List<SlotDefinition>()).Select(slot => slot.id),
                    StringComparer.Ordinal);

                if (recipe.chance < 0f || recipe.chance > 1f)
                {
                    errors.Add($"{recipePath}: chance must be in [0,1].");
                }

                recipe.chance = Mathf.Clamp01(recipe.chance);
                var normalizedGlobalRequirements = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var requirement in recipe.requiresGlobalAspects ?? new Dictionary<string, int>())
                {
                    var key = requirement.Key != null ? requirement.Key.Trim() : string.Empty;
                    if (key.Length == 0)
                    {
                        errors.Add($"{recipePath}: requiresGlobalAspects contains an empty key.");
                        continue;
                    }

                    if (requirement.Value < 1)
                    {
                        errors.Add($"{recipePath}: requiresGlobalAspects['{key}'] must be >= 1.");
                        continue;
                    }

                    if (!normalizedGlobalRequirements.TryGetValue(key, out var existingValue)
                        || requirement.Value > existingValue)
                    {
                        normalizedGlobalRequirements[key] = requirement.Value;
                    }
                }

                recipe.requiresGlobalAspects = normalizedGlobalRequirements;
                recipe.linked ??= new List<string>();
                var normalizedLinked = new List<string>();
                foreach (var linkedIdRaw in recipe.linked)
                {
                    var linkedId = linkedIdRaw != null ? linkedIdRaw.Trim() : string.Empty;
                    if (linkedId.Length == 0 || normalizedLinked.Contains(linkedId))
                    {
                        continue;
                    }

                    if (!recipesById.TryGetValue(linkedId, out var linkedRecipe))
                    {
                        errors.Add($"{recipePath}: linked recipe '{linkedId}' not found.");
                    }
                    else if (!string.Equals(linkedRecipe.verbId, recipe.verbId, StringComparison.Ordinal))
                    {
                        errors.Add($"{recipePath}: linked recipe '{linkedId}' must share verbId '{recipe.verbId}'.");
                    }

                    normalizedLinked.Add(linkedId);
                }

                recipe.linked = normalizedLinked;
                recipe.alts ??= new List<RecipeAltDefinition>();
                for (var altIndex = 0; altIndex < recipe.alts.Count; altIndex += 1)
                {
                    var alt = recipe.alts[altIndex];
                    if (alt == null)
                    {
                        continue;
                    }

                    alt.id = alt.id != null ? alt.id.Trim() : string.Empty;
                    var altPath = $"{recipePath}: alts[{altIndex}]";
                    if (alt.id.Length == 0)
                    {
                        errors.Add($"{altPath}.id is required.");
                        continue;
                    }

                    if (!recipesById.TryGetValue(alt.id, out var altRecipe))
                    {
                        errors.Add($"{altPath}.id '{alt.id}' not found.");
                    }
                    else if (!string.Equals(altRecipe.verbId, recipe.verbId, StringComparison.Ordinal))
                    {
                        errors.Add($"{altPath}.id '{alt.id}' must share verbId '{recipe.verbId}'.");
                    }

                    if (alt.chance.HasValue && (alt.chance.Value < 0f || alt.chance.Value > 1f))
                    {
                        errors.Add($"{altPath}.chance must be in [0,1].");
                    }

                    alt.requiresTagsAll = NormalizeStringList(alt.requiresTagsAll);
                    alt.requiresAnyTags = NormalizeStringList(alt.requiresAnyTags);
                    alt.requiresAnyIds = NormalizeStringList(alt.requiresAnyIds);
                    alt.forbidsTagsAny = NormalizeStringList(alt.forbidsTagsAny);

                    foreach (var slotPair in alt.perSlotRequiredTagsAny ?? new Dictionary<string, List<string>>())
                    {
                        if (!verbSlotIds.Contains(slotPair.Key ?? string.Empty))
                        {
                            errors.Add($"{altPath}: perSlotRequiredTagsAny references missing slot '{slotPair.Key}'.");
                        }
                    }

                    foreach (var slotPair in alt.perSlotMinAspects ?? new Dictionary<string, Dictionary<string, int>>())
                    {
                        if (!verbSlotIds.Contains(slotPair.Key ?? string.Empty))
                        {
                            errors.Add($"{altPath}: perSlotMinAspects references missing slot '{slotPair.Key}'.");
                        }
                    }
                }

                recipe.mutations ??= new List<RecipeMutationDefinition>();
                for (var mutationIndex = 0; mutationIndex < recipe.mutations.Count; mutationIndex += 1)
                {
                    var mutation = recipe.mutations[mutationIndex];
                    if (mutation == null)
                    {
                        continue;
                    }

                    mutation.target = NormalizeRecipeTarget(mutation.target);
                    if (!IsValidRecipeTarget(mutation.target, verbSlotIds))
                    {
                        errors.Add($"{recipePath}: mutations[{mutationIndex}].target '{mutation.target}' is invalid for verb '{recipe.verbId}'.");
                    }

                    mutation.delta = NormalizeAspectDeltaMap(mutation.delta);
                }

                recipe.xtriggers ??= new List<RecipeXtriggerDefinition>();
                for (var triggerIndex = 0; triggerIndex < recipe.xtriggers.Count; triggerIndex += 1)
                {
                    var trigger = recipe.xtriggers[triggerIndex];
                    if (trigger == null)
                    {
                        continue;
                    }

                    trigger.target = NormalizeRecipeTarget(trigger.target);
                    if (!IsValidRecipeTarget(trigger.target, verbSlotIds))
                    {
                        errors.Add($"{recipePath}: xtriggers[{triggerIndex}].target '{trigger.target}' is invalid for verb '{recipe.verbId}'.");
                    }

                    trigger.ifAspectsAtLeast = NormalizeAspectDeltaMap(trigger.ifAspectsAtLeast);
                    trigger.delta = NormalizeAspectDeltaMap(trigger.delta);
                    trigger.transformTo = trigger.transformTo != null ? trigger.transformTo.Trim() : string.Empty;
                    if (!string.IsNullOrWhiteSpace(trigger.transformTo)
                        && !IsCardLikeId(trigger.transformTo, cardsById, influencesById, seasonsById))
                    {
                        errors.Add($"{recipePath}: xtriggers[{triggerIndex}].transformTo '{trigger.transformTo}' missing in card-like definitions.");
                    }
                }

                recipe.induces ??= new List<RecipeInduceDefinition>();
                for (var induceIndex = 0; induceIndex < recipe.induces.Count; induceIndex += 1)
                {
                    var induce = recipe.induces[induceIndex];
                    if (induce == null)
                    {
                        continue;
                    }

                    induce.target = NormalizeRecipeTarget(induce.target);
                    if (!IsValidRecipeTarget(induce.target, verbSlotIds))
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].target '{induce.target}' is invalid for verb '{recipe.verbId}'.");
                    }

                    induce.recipeId = induce.recipeId != null ? induce.recipeId.Trim() : string.Empty;
                    if (induce.recipeId.Length == 0)
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].recipeId is required.");
                    }
                    else if (!recipesById.TryGetValue(induce.recipeId, out var induceRecipe))
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].recipeId '{induce.recipeId}' not found.");
                    }
                    else if (!string.Equals(induceRecipe.verbId, recipe.verbId, StringComparison.Ordinal))
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].recipeId '{induce.recipeId}' must share verbId '{recipe.verbId}'.");
                    }

                    if (induce.chance < 0f || induce.chance > 1f)
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].chance must be in [0,1].");
                    }

                    induce.chance = Mathf.Clamp01(induce.chance);

                    if (induce.cooldownSec < 0f)
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].cooldownSec must be >= 0.");
                    }

                    induce.cooldownSec = Mathf.Max(0f, induce.cooldownSec);

                    if (induce.globalCapPerRun < 0)
                    {
                        errors.Add($"{recipePath}: induces[{induceIndex}].globalCapPerRun must be >= 0.");
                    }

                    induce.globalCapPerRun = Mathf.Max(0, induce.globalCapPerRun);
                }

                recipe.challenges ??= new List<ChallengeDefinition>();
                for (var challengeIndex = 0; challengeIndex < recipe.challenges.Count; challengeIndex += 1)
                {
                    var challenge = recipe.challenges[challengeIndex];
                    if (challenge == null)
                    {
                        continue;
                    }

                    challenge.aspectKey = challenge.aspectKey != null ? challenge.aspectKey.Trim() : string.Empty;
                    if (string.IsNullOrWhiteSpace(challenge.aspectKey))
                    {
                        errors.Add($"{recipePath}: challenges[{challengeIndex}].aspectKey must not be empty.");
                    }

                    if (challenge.difficulty < 1)
                    {
                        errors.Add($"{recipePath}: challenges[{challengeIndex}].difficulty must be >= 1.");
                    }

                    challenge.difficulty = Mathf.Max(1, challenge.difficulty);
                }

                recipe.successOutputs ??= new List<OutputEntry>();
                recipe.failureOutputs ??= new List<OutputEntry>();
                if (recipe.challenges.Count > 0 && (recipe.outputs ?? new List<OutputEntry>()).Count > 0)
                {
                    Debug.LogWarning($"{recipePath}: challenges is not empty and outputs is also set; outputs is only used as success fallback.");
                }

                foreach (var output in recipe.outputs ?? new List<OutputEntry>())
                {
                    if (output == null)
                    {
                        continue;
                    }

                    if (!IsCardOrInfluenceId(output.id, cardsById, influencesById))
                    {
                        errors.Add($"{recipePath}: missing output id '{output.id}'.");
                    }

                    var spawnAt = NormalizeSpawnAt(output.spawnAt);
                    if (!IsSpawnAtValid(spawnAt, verb))
                    {
                        errors.Add($"{recipePath}: invalid outputs.spawnAt '{output.spawnAt}'.");
                    }
                }

                foreach (var output in recipe.successOutputs)
                {
                    if (output == null)
                    {
                        continue;
                    }

                    if (!IsCardOrInfluenceId(output.id, cardsById, influencesById))
                    {
                        errors.Add($"{recipePath}: missing successOutputs id '{output.id}'.");
                    }

                    var spawnAt = NormalizeSpawnAt(output.spawnAt);
                    if (!IsSpawnAtValid(spawnAt, verb))
                    {
                        errors.Add($"{recipePath}: invalid successOutputs.spawnAt '{output.spawnAt}'.");
                    }
                }

                foreach (var output in recipe.failureOutputs)
                {
                    if (output == null)
                    {
                        continue;
                    }

                    if (!IsCardOrInfluenceId(output.id, cardsById, influencesById))
                    {
                        errors.Add($"{recipePath}: missing failureOutputs id '{output.id}'.");
                    }

                    var spawnAt = NormalizeSpawnAt(output.spawnAt);
                    if (!IsSpawnAtValid(spawnAt, verb))
                    {
                        errors.Add($"{recipePath}: invalid failureOutputs.spawnAt '{output.spawnAt}'.");
                    }
                }

                foreach (var mutate in recipe.mutateById ?? new List<MutateByIdEntry>())
                {
                    if (string.IsNullOrWhiteSpace(mutate.fromId))
                    {
                        errors.Add($"{recipePath}: mutateById.fromId is required.");
                    }

                    if (string.IsNullOrWhiteSpace(mutate.toId) || !IsCardOrInfluenceId(mutate.toId, cardsById, influencesById))
                    {
                        errors.Add($"{recipePath}: mutateById.toId '{mutate.toId}' missing in elements/influences.");
                    }

                    if (!IsSpawnAtValid(NormalizeSpawnAt(mutate.spawnAt), verb))
                    {
                        errors.Add($"{recipePath}: invalid mutateById.spawnAt '{mutate.spawnAt}'.");
                    }
                }

                foreach (var mutate in recipe.mutateConsumedTo ?? new List<MutateByTagEntry>())
                {
                    if (string.IsNullOrWhiteSpace(mutate.matchTag))
                    {
                        errors.Add($"{recipePath}: mutateConsumedTo.matchTag is required.");
                    }

                    if (string.IsNullOrWhiteSpace(mutate.toId) || !IsCardOrInfluenceId(mutate.toId, cardsById, influencesById))
                    {
                        errors.Add($"{recipePath}: mutateConsumedTo.toId '{mutate.toId}' missing in elements/influences.");
                    }

                    if (!IsSpawnAtValid(NormalizeSpawnAt(mutate.spawnAt), verb))
                    {
                        errors.Add($"{recipePath}: invalid mutateConsumedTo.spawnAt '{mutate.spawnAt}'.");
                    }
                }

                foreach (var slotPair in recipe.perSlotRequiredTagsAny ?? new Dictionary<string, List<string>>())
                {
                    if (!verbSlotIds.Contains(slotPair.Key ?? string.Empty))
                    {
                        errors.Add($"{recipePath}: perSlotRequiredTagsAny references missing slot '{slotPair.Key}'.");
                    }
                }

                foreach (var slotPair in recipe.perSlotMinAspects ?? new Dictionary<string, Dictionary<string, int>>())
                {
                    if (!verbSlotIds.Contains(slotPair.Key ?? string.Empty))
                    {
                        errors.Add($"{recipePath}: perSlotMinAspects references missing slot '{slotPair.Key}'.");
                    }
                }
            }

            foreach (var deck in decksById.Values)
            {
                var deckPath = BuildEntryPath("decks.json", deck.id, deckOrigins);
                var deckType = NormalizeDeckType(deck.type);
                if (!IsSupportedDeckType(deckType))
                {
                    errors.Add($"{deckPath}: unsupported deck type '{deck.type}'.");
                    continue;
                }

                foreach (var entry in deck.entries ?? new List<DeckEntry>())
                {
                    var targetId = entry != null ? entry.cardId ?? string.Empty : string.Empty;
                    if (string.IsNullOrWhiteSpace(targetId))
                    {
                        errors.Add($"{deckPath}: entries.cardId is required.");
                        continue;
                    }

                    if (deckType.Equals("seasons", StringComparison.Ordinal))
                    {
                        if (!seasonsById.ContainsKey(targetId))
                        {
                            errors.Add($"{deckPath}: missing season id '{targetId}' for seasons deck.");
                        }
                    }
                    else if (!IsCardOrInfluenceId(targetId, cardsById, influencesById))
                    {
                        errors.Add($"{deckPath}: missing cardId '{targetId}'.");
                    }
                }
            }

            ValidateInfluences(influencesById, influenceGroupById, cardsById, seasonsById, errors);

            foreach (var milestone in milestonesById.Values)
            {
                var milestonePath = BuildEntryPath("progression.json", milestone.id, milestoneOrigins);
                foreach (var deckId in milestone.unlockDeckIds ?? new List<string>())
                {
                    if (!decksById.ContainsKey(deckId))
                    {
                        errors.Add($"{milestonePath}: missing unlockDeckIds reference '{deckId}'.");
                    }
                }

                foreach (var recipeId in milestone.unlockRecipeIds ?? new List<string>())
                {
                    if (!recipesById.ContainsKey(recipeId))
                    {
                        errors.Add($"{milestonePath}: missing unlockRecipeIds reference '{recipeId}'.");
                    }
                }
            }

            foreach (var situation in situationsById.Values)
            {
                var situationPath = BuildEntryPath("situations.json", situation.id, situationOrigins);
                if (!verbsById.ContainsKey(situation.verbId))
                {
                    errors.Add($"{situationPath}: missing verbId '{situation.verbId}'.");
                }

                ValidateSituationConditions(
                    situation,
                    situation.abortIfAny,
                    $"{situationPath} abortIfAny",
                    errors);
                ValidateSituationEffects(situation, situationPath, cardsById, influencesById, decksById, errors);

                var hasPhases = situation.phases != null && situation.phases.Count > 0;
                if (hasPhases)
                {
                    ValidateSituationPhases(situation, situationPath, cardsById, influencesById, decksById, errors);
                }
                else
                {
                    if (situation.totalTicks < 1)
                    {
                        errors.Add($"{situationPath}: totalTicks must be >= 1 for non-phased situations.");
                    }

                    if (situation.tickSec <= 0f)
                    {
                        errors.Add($"{situationPath}: tickSec must be > 0 for non-phased situations.");
                    }
                }
            }

            ValidateThreats(
                threatsById,
                threatOrigins,
                situationsById,
                cardsById,
                influencesById,
                errors);

            if (legaciesById == null || legaciesById.Count == 0)
            {
                errors.Add($"{LegaciesFileName}: at least one legacy is required.");
            }
            else
            {
                foreach (var legacy in legaciesById.Values)
                {
                    var legacyPath = BuildEntryPath(LegaciesFileName, legacy.id, legacyOrigins);
                    legacy.title = legacy.title != null ? legacy.title.Trim() : string.Empty;
                    legacy.description = legacy.description != null ? legacy.description.Trim() : string.Empty;
                    legacy.startingElements ??= new List<LegacyStartEntry>();
                    if (legacy.startingElements.Count == 0)
                    {
                        errors.Add($"{legacyPath}: startingElements must not be empty.");
                    }

                    for (var index = 0; index < legacy.startingElements.Count; index += 1)
                    {
                        var entry = legacy.startingElements[index];
                        var entryPath = $"{legacyPath}: startingElements[{index}]";
                        if (entry == null || string.IsNullOrWhiteSpace(entry.id))
                        {
                            errors.Add($"{entryPath}.id is required.");
                            continue;
                        }

                        entry.id = entry.id.Trim();
                        if (!IsCardLikeId(entry.id, cardsById, influencesById, seasonsById))
                        {
                            errors.Add($"{entryPath}.id '{entry.id}' missing in card-like definitions.");
                        }

                        if (entry.count < 1)
                        {
                            errors.Add($"{entryPath}.count must be >= 1.");
                            entry.count = Mathf.Max(1, entry.count);
                        }
                    }
                }
            }

            if (endingsById == null || endingsById.Count == 0)
            {
                errors.Add($"{EndingsFileName}: at least one ending is required.");
            }
            else
            {
                foreach (var ending in endingsById.Values)
                {
                    var endingPath = BuildEntryPath(EndingsFileName, ending.id, endingOrigins);
                    ending.title = ending.title != null ? ending.title.Trim() : string.Empty;
                    ending.summaryText = ending.summaryText != null ? ending.summaryText.Trim() : string.Empty;
                    ending.triggerType = ending.triggerType != null ? ending.triggerType.Trim().ToLowerInvariant() : string.Empty;
                    ending.triggerTag = ending.triggerTag != null ? ending.triggerTag.Trim() : string.Empty;
                    ending.triggerCounter = ending.triggerCounter != null ? ending.triggerCounter.Trim() : string.Empty;

                    var normalizedOutcome = ending.outcome != null ? ending.outcome.Trim().ToLowerInvariant() : string.Empty;
                    var rawThreshold = ending.threshold;
                    var rawGraceSec = ending.graceSec;
                    if (normalizedOutcome.Length == 0)
                    {
                        normalizedOutcome = "loss";
                    }

                    if (!normalizedOutcome.Equals("loss", StringComparison.Ordinal)
                        && !normalizedOutcome.Equals("win", StringComparison.Ordinal))
                    {
                        errors.Add($"{endingPath}: outcome must be 'win' or 'loss'.");
                    }

                    ending.outcome = normalizedOutcome;
                    ending.threshold = Mathf.Max(1, rawThreshold);
                    ending.graceSec = Mathf.Max(0f, rawGraceSec);

                    if (ending.triggerType.Length == 0)
                    {
                        errors.Add($"{endingPath}: triggerType is required.");
                        continue;
                    }

                    if (ending.triggerType.Equals("tag_grace", StringComparison.Ordinal))
                    {
                        if (string.IsNullOrWhiteSpace(ending.triggerTag))
                        {
                            errors.Add($"{endingPath}: triggerTag is required for tag_grace.");
                        }

                        if (rawGraceSec <= 0f)
                        {
                            errors.Add($"{endingPath}: graceSec must be > 0 for tag_grace.");
                        }
                    }
                    else if (ending.triggerType.Equals("counter_threshold", StringComparison.Ordinal))
                    {
                        if (string.IsNullOrWhiteSpace(ending.triggerCounter))
                        {
                            errors.Add($"{endingPath}: triggerCounter is required for counter_threshold.");
                        }

                        if (rawThreshold < 1)
                        {
                            errors.Add($"{endingPath}: threshold must be >= 1 for counter_threshold.");
                        }
                    }
                    else if (ending.triggerType.Equals("tag_present", StringComparison.Ordinal))
                    {
                        if (string.IsNullOrWhiteSpace(ending.triggerTag))
                        {
                            errors.Add($"{endingPath}: triggerTag is required for tag_present.");
                        }
                    }
                    else
                    {
                        errors.Add($"{endingPath}: unsupported triggerType '{ending.triggerType}'.");
                    }
                }
            }

            ValidateWorldAndSeasons(world, seasonsById, cardsById, influencesById, decksById, errors);

        }

        private static void ValidateThreats(
            IReadOnlyDictionary<string, ThreatDefinition> threatsById,
            IReadOnlyDictionary<string, string> threatOrigins,
            IReadOnlyDictionary<string, SituationDefinition> situationsById,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            ICollection<string> errors)
        {
            if (threatsById == null || threatsById.Count == 0)
            {
                return;
            }

            foreach (var threat in threatsById.Values)
            {
                if (threat == null)
                {
                    continue;
                }

                var threatPath = BuildEntryPath(ThreatsFileName, threat.id, threatOrigins);
                if (string.IsNullOrWhiteSpace(threat.situationId))
                {
                    errors.Add($"{threatPath}: situationId is required.");
                }
                else if (!situationsById.ContainsKey(threat.situationId))
                {
                    errors.Add($"{threatPath}: situationId '{threat.situationId}' missing in situations.");
                }

                if (string.IsNullOrWhiteSpace(threat.spawnCardId))
                {
                    errors.Add($"{threatPath}: spawnCardId is required.");
                }
                else if (!IsCardOrInfluenceId(threat.spawnCardId, cardsById, influencesById))
                {
                    errors.Add($"{threatPath}: spawnCardId '{threat.spawnCardId}' missing in elements/influences.");
                }
            }
        }

        private static void ValidateInfluences(
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, string> influenceGroupById,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, SeasonDefinition> seasonsById,
            ICollection<string> errors)
        {
            if (influencesById == null || influencesById.Count == 0)
            {
                return;
            }

            var groups = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
            foreach (var pair in influencesById)
            {
                var id = pair.Key ?? string.Empty;
                var definition = pair.Value ?? new InfluenceTierDefinition();
                var path = $"{InfluencesFileName} entry '{id}'";

                if (string.IsNullOrWhiteSpace(id))
                {
                    errors.Add($"{path}: id is required.");
                    continue;
                }

                var conflictsWithSeason = seasonsById != null && seasonsById.ContainsKey(id);
                if (conflictsWithSeason)
                {
                    // Never allow overlap with seasons (keeps original guardrail)
                    errors.Add($"{path}: influence id '{id}' conflicts with existing season id '{id}'.");
                }

                var conflictsWithElement = cardsById != null && cardsById.ContainsKey(id);
                if (conflictsWithElement)
                {
                    if (AllowedElementInfluenceIdOverlaps.Contains(id))
                    {
                        Debug.LogWarning(
                            $"{path}: influence id '{id}' overlaps element id '{id}' (whitelisted compatibility overlap).");
                    }
                    else
                    {
                        errors.Add($"{path}: influence id '{id}' conflicts with existing element id '{id}'.");
                    }
                }

                if (definition.tier <= 0)
                {
                    errors.Add($"{path}: tier must be >= 1.");
                }

                if (definition.combineCount < 0)
                {
                    errors.Add($"{path}: combineCount must be >= 0.");
                }

                if (!string.IsNullOrWhiteSpace(definition.combineTo)
                    && !IsCardOrInfluenceId(definition.combineTo, cardsById, influencesById))
                {
                    errors.Add($"{path}: combineTo target '{definition.combineTo}' missing in elements/influences.");
                }

                if (!string.IsNullOrWhiteSpace(definition.decayTo)
                    && !IsCardOrInfluenceId(definition.decayTo, cardsById, influencesById))
                {
                    errors.Add($"{path}: decayTo target '{definition.decayTo}' missing in elements/influences.");
                }

                if (string.IsNullOrWhiteSpace(definition.combineTo) && definition.combineCount > 0)
                {
                    errors.Add($"{path}: combineCount requires non-empty combineTo.");
                }

                if (!string.IsNullOrWhiteSpace(definition.combineTo) && definition.combineCount < 2)
                {
                    errors.Add($"{path}: combineTo requires combineCount >= 2.");
                }

                if (influenceGroupById == null
                    || !influenceGroupById.TryGetValue(id, out var group)
                    || string.IsNullOrWhiteSpace(group))
                {
                    errors.Add($"{path}: missing influence group mapping.");
                    continue;
                }

                if (!groups.TryGetValue(group, out var tiersByNumber))
                {
                    tiersByNumber = new Dictionary<int, string>();
                    groups[group] = tiersByNumber;
                }

                if (tiersByNumber.ContainsKey(definition.tier))
                {
                    errors.Add($"{path}: duplicated tier value {definition.tier} within group '{group}'.");
                }
                else
                {
                    tiersByNumber[definition.tier] = id;
                }
            }

            foreach (var groupPair in groups)
            {
                var group = groupPair.Key;
                var orderedTiers = groupPair.Value.Keys.OrderBy(value => value).ToList();
                for (var index = 0; index < orderedTiers.Count; index += 1)
                {
                    if (orderedTiers[index] != index + 1)
                    {
                        errors.Add($"{InfluencesFileName} group '{group}': tier sequence must be continuous starting from 1.");
                        break;
                    }
                }
            }
        }

        private static void ValidateSituationConditions(
            SituationDefinition situation,
            IReadOnlyList<SituationCondition> conditions,
            string pathPrefix,
            ICollection<string> errors)
        {
            if (conditions == null)
            {
                return;
            }

            for (var index = 0; index < conditions.Count; index += 1)
            {
                var condition = conditions[index];
                var path = $"{pathPrefix}[{index}]";
                if (condition == null)
                {
                    errors.Add($"{path}: null condition.");
                    continue;
                }

                var type = (condition.type ?? string.Empty).Trim();
                switch (type)
                {
                    case "counterAtLeast":
                        if (string.IsNullOrWhiteSpace(condition.counter))
                        {
                            errors.Add($"{path}: missing field 'counter'.");
                        }
                        break;
                    case "hasGlobalAspectAtLeast":
                        if (string.IsNullOrWhiteSpace(condition.aspect))
                        {
                            errors.Add($"{path}: missing field 'aspect'.");
                        }
                        break;
                    case "tableHasAnyTag":
                        if (string.IsNullOrWhiteSpace(condition.tag))
                        {
                            errors.Add($"{path}: missing field 'tag'.");
                        }
                        break;
                    case "ticksDoneAtLeast":
                        break;
                    default:
                        errors.Add($"{path}: unknown condition type '{condition.type}'.");
                        break;
                }
            }
        }

        private static void ValidateSituationPhases(
            SituationDefinition situation,
            string situationPath,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, DeckDefinition> decksById,
            ICollection<string> errors)
        {
            var phases = situation.phases ?? new List<SituationPhaseDefinition>();
            var phaseById = new Dictionary<string, SituationPhaseDefinition>(StringComparer.Ordinal);
            foreach (var phase in phases)
            {
                if (phase == null)
                {
                    errors.Add($"{situationPath}: phase cannot be null.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(phase.id))
                {
                    errors.Add($"{situationPath}: phase missing field 'id'.");
                    continue;
                }

                if (!phaseById.TryAdd(phase.id, phase))
                {
                    errors.Add($"{situationPath}: duplicated phase id '{phase.id}'.");
                }
            }

            if (phaseById.Count == 0)
            {
                errors.Add($"{situationPath}: phases must contain at least one valid phase.");
                return;
            }

            if (string.IsNullOrWhiteSpace(situation.startPhase))
            {
                errors.Add($"{situationPath}: startPhase is required when phases are present.");
            }
            else if (!phaseById.ContainsKey(situation.startPhase))
            {
                errors.Add($"{situationPath}: startPhase '{situation.startPhase}' does not exist.");
            }

            foreach (var phase in phaseById.Values)
            {
                if (phase.tickSec <= 0f)
                {
                    errors.Add($"{situationPath} phase '{phase.id}': tickSec must be > 0.");
                }

                ValidateSituationEffectList(
                    situation,
                    phase.onEnter,
                    $"{situationPath} phase '{phase.id}' onEnter",
                    cardsById,
                    influencesById,
                    decksById,
                    errors);
                ValidateSituationEffectList(
                    situation,
                    phase.onTick,
                    $"{situationPath} phase '{phase.id}' onTick",
                    cardsById,
                    influencesById,
                    decksById,
                    errors);
                ValidateSituationEffectList(
                    situation,
                    phase.onExit,
                    $"{situationPath} phase '{phase.id}' onExit",
                    cardsById,
                    influencesById,
                    decksById,
                    errors);

                if (!string.IsNullOrWhiteSpace(phase.autoNextOnTicksComplete)
                    && !phaseById.ContainsKey(phase.autoNextOnTicksComplete))
                {
                    errors.Add($"{situationPath} phase '{phase.id}': autoNextOnTicksComplete target '{phase.autoNextOnTicksComplete}' missing.");
                }

                var transitions = phase.transitions ?? new List<SituationTransitionDefinition>();
                for (var transitionIndex = 0; transitionIndex < transitions.Count; transitionIndex += 1)
                {
                    var transition = transitions[transitionIndex];
                    var transitionPath =
                        $"{situationPath} phase '{phase.id}' transitions[{transitionIndex}]";
                    if (transition == null)
                    {
                        errors.Add($"{transitionPath}: transition cannot be null.");
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(transition.to))
                    {
                        errors.Add($"{transitionPath}: missing field 'to'.");
                    }
                    else if (!phaseById.ContainsKey(transition.to))
                    {
                        errors.Add($"{transitionPath}: target phase '{transition.to}' not found.");
                    }

                    ValidateSituationConditions(situation, transition.ifAll, $"{transitionPath}.ifAll", errors);
                    ValidateSituationConditions(situation, transition.ifAny, $"{transitionPath}.ifAny", errors);
                }
            }
        }

        private static void ValidateSituationEffects(
            SituationDefinition situation,
            string situationPath,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, DeckDefinition> decksById,
            ICollection<string> errors)
        {
            ValidateSituationEffectList(
                situation,
                situation.onStart,
                $"{situationPath} onStart",
                cardsById,
                influencesById,
                decksById,
                errors);
            ValidateSituationEffectList(
                situation,
                situation.onTick,
                $"{situationPath} onTick",
                cardsById,
                influencesById,
                decksById,
                errors);
            ValidateSituationEffectList(
                situation,
                situation.onComplete,
                $"{situationPath} onComplete",
                cardsById,
                influencesById,
                decksById,
                errors);
            ValidateSituationEffectList(
                situation,
                situation.onAbort,
                $"{situationPath} onAbort",
                cardsById,
                influencesById,
                decksById,
                errors);
        }

        private static void ValidateSituationEffectList(
            SituationDefinition situation,
            IReadOnlyList<SituationEffect> effects,
            string phase,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, DeckDefinition> decksById,
            ICollection<string> errors)
        {
            if (effects == null)
            {
                return;
            }

            for (var index = 0; index < effects.Count; index += 1)
            {
                var effect = effects[index];
                var path = $"{phase}[{index}]";
                ValidateSituationEffect(
                    situation,
                    effect,
                    path,
                    cardsById,
                    influencesById,
                    decksById,
                    errors);
            }
        }

        private static void ValidateSituationEffect(
            SituationDefinition situation,
            SituationEffect effect,
            string path,
            IReadOnlyDictionary<string, CardDefinition> cardsById,
            IReadOnlyDictionary<string, InfluenceTierDefinition> influencesById,
            IReadOnlyDictionary<string, DeckDefinition> decksById,
            ICollection<string> errors)
        {
            if (effect == null)
            {
                errors.Add($"{path}: null effect.");
                return;
            }

            var type = (effect.type ?? string.Empty).Trim();
            switch (type)
            {
                case "spawnCard":
                    if (string.IsNullOrWhiteSpace(effect.cardId))
                    {
                        errors.Add($"{path}: spawnCard missing 'cardId'.");
                    }
                    else if (!IsCardOrInfluenceId(effect.cardId, cardsById, influencesById))
                    {
                        errors.Add($"{path}: spawnCard.cardId '{effect.cardId}' missing in elements/influences.");
                    }

                    if (!IsSituationSpawnTargetValid(effect.to))
                    {
                        errors.Add($"{path}: spawnCard.to '{effect.to}' must be 'table' or 'stationOutput'.");
                    }
                    break;

                case "addCounter":
                    if (string.IsNullOrWhiteSpace(effect.counter))
                    {
                        errors.Add($"{path}: addCounter missing 'counter'.");
                    }
                    break;

                case "setCounter":
                    if (string.IsNullOrWhiteSpace(effect.counter))
                    {
                        errors.Add($"{path}: setCounter missing 'counter'.");
                    }
                    break;

                case "addGlobalAspect":
                    if (string.IsNullOrWhiteSpace(effect.aspect))
                    {
                        errors.Add($"{path}: addGlobalAspect missing 'aspect'.");
                    }
                    break;

                case "log":
                    break;

                case "chance":
                    if (effect.p < 0f || effect.p > 1f)
                    {
                        errors.Add($"{path}: chance.p must be within [0,1].");
                    }

                    ValidateSituationEffectList(
                        situation,
                        effect.then,
                        $"{path}.then",
                        cardsById,
                        influencesById,
                        decksById,
                        errors);
                    ValidateSituationEffectList(
                        situation,
                        effect.elseEffects,
                        $"{path}.else",
                        cardsById,
                        influencesById,
                        decksById,
                        errors);
                    break;

                case "mutateInput":
                    if (string.IsNullOrWhiteSpace(effect.toId))
                    {
                        errors.Add($"{path}: mutateInput missing 'toId'.");
                    }
                    else if (!IsCardOrInfluenceId(effect.toId, cardsById, influencesById))
                    {
                        errors.Add($"{path}: mutateInput.toId '{effect.toId}' missing in elements/influences.");
                    }

                    if (string.IsNullOrWhiteSpace(effect.matchTag) && string.IsNullOrWhiteSpace(effect.fromId))
                    {
                        errors.Add($"{path}: mutateInput requires 'matchTag' or 'fromId'.");
                    }

                    if (!string.IsNullOrWhiteSpace(effect.fromId)
                        && !IsCardOrInfluenceId(effect.fromId, cardsById, influencesById))
                    {
                        errors.Add($"{path}: mutateInput.fromId '{effect.fromId}' missing in elements/influences.");
                    }
                    break;

                case "consumeInput":
                    break;

                case "consumeInputOne":
                    break;

                case "drawFromDeck":
                    if (string.IsNullOrWhiteSpace(effect.deckId))
                    {
                        errors.Add($"{path}: drawFromDeck missing 'deckId'.");
                    }
                    else if (!decksById.TryGetValue(effect.deckId, out var effectDeck))
                    {
                        errors.Add($"{path}: drawFromDeck.deckId '{effect.deckId}' missing in decks.");
                    }
                    else if (NormalizeDeckType(effectDeck.type).Equals("seasons", StringComparison.Ordinal))
                    {
                        errors.Add($"{path}: drawFromDeck.deckId '{effect.deckId}' cannot target a seasons deck.");
                    }

                    if (!IsSituationSpawnTargetValid(effect.to))
                    {
                        errors.Add($"{path}: drawFromDeck.to '{effect.to}' must be 'table' or 'stationOutput'.");
                    }
                    break;

                case "tableCapture":
                    var priorities = effect.tagsPriority ?? new List<string>();
                    if (priorities.Count == 0 || priorities.All(string.IsNullOrWhiteSpace))
                    {
                        errors.Add($"{path}: tableCapture.tagsPriority requires at least one non-empty tag.");
                    }

                    ValidateSituationEffectList(
                        situation,
                        effect.onCaptured,
                        $"{path}.onCaptured",
                        cardsById,
                        influencesById,
                        decksById,
                        errors);
                    ValidateSituationEffectList(
                        situation,
                        effect.onMiss,
                        $"{path}.onMiss",
                        cardsById,
                        influencesById,
                        decksById,
                        errors);
                    break;

                default:
                    errors.Add($"{path}: unknown effect type '{effect.type}'.");
                    break;
            }
        }

        private static bool IsSituationSpawnTargetValid(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return true;
            }

            return value.Equals("table", StringComparison.OrdinalIgnoreCase)
                   || value.Equals("stationOutput", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSpawnAtValid(string spawnAt, VerbDefinition verb)
        {
            if (spawnAt.Equals("table", StringComparison.Ordinal)
                || spawnAt.Equals("stationOutput", StringComparison.Ordinal))
            {
                return true;
            }

            if (spawnAt.StartsWith("slot:", StringComparison.Ordinal))
            {
                var slotId = spawnAt.Substring(5);
                return (verb.slots ?? new List<SlotDefinition>()).Any(slot =>
                    string.Equals(slot.id, slotId, StringComparison.Ordinal));
            }

            return false;
        }

        private static string NormalizeSpawnAt(string spawnAt)
        {
            if (string.IsNullOrWhiteSpace(spawnAt))
            {
                return "stationOutput";
            }

            var value = spawnAt.Trim();
            if (value.Equals("table", StringComparison.OrdinalIgnoreCase))
            {
                return "table";
            }

            if (value.Equals("stationOutput", StringComparison.OrdinalIgnoreCase))
            {
                return "stationOutput";
            }

            if (value.StartsWith("slot:", StringComparison.OrdinalIgnoreCase))
            {
                return $"slot:{value.Substring(5)}";
            }

            return value;
        }

        private static string BuildEntryPath(
            string fallbackFileName,
            string entryId,
            IReadOnlyDictionary<string, string> origins)
        {
            var fileName = fallbackFileName;
            if (!string.IsNullOrWhiteSpace(entryId)
                && origins != null
                && origins.TryGetValue(entryId, out var originPath)
                && !string.IsNullOrWhiteSpace(originPath))
            {
                fileName = originPath;
            }

            return $"{fileName} entry '{entryId}'";
        }

        private static T DeserializeFile<T>(string absolutePath)
            where T : class
        {
            if (!File.Exists(absolutePath))
            {
                throw new FileNotFoundException($"Missing content file: {absolutePath}");
            }

            var raw = File.ReadAllText(absolutePath);
            var data = JsonConvert.DeserializeObject<T>(raw);
            if (data == null)
            {
                throw new InvalidDataException("file is empty or invalid JSON root.");
            }

            return data;
        }

        private static string ToRelativePath(string root, string absolutePath)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(absolutePath))
            {
                return absolutePath;
            }

            var normalizedRoot = root.Replace("\\", "/").TrimEnd('/');
            var normalizedPath = absolutePath.Replace("\\", "/");
            if (normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return normalizedPath.Substring(normalizedRoot.Length).TrimStart('/');
            }

            return normalizedPath;
        }
    }
}
