using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using NUnit.Framework;
using UnityEngine;

namespace CultistTech.Tests.EditMode
{
    public sealed class InfluenceMergeSaveLoadEditModeTests
    {
        [Test]
        public void InfluenceMerge_SaveLoad_PreservesScanCountdown()
        {
            var content = BuildInfluenceContent();
            var table = new TableSystem(content);
            var mergeSystem = new InfluenceMergeSystem(content, table, new EventBus(), scanIntervalSec: 0.25f);
            mergeSystem.Update(0.1f);
            var expectedCountdown = mergeSystem.CreateSaveState();

            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => table.AllCards,
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                influenceMergeScanCountdownProvider: () => mergeSystem.CreateSaveState());

            try
            {
                saveSystem.Save();
                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loaded);
                Assert.That(loaded.influenceMergeScanCountdownSec, Is.EqualTo(expectedCountdown).Within(0.0001f));

                var restoredMergeSystem = new InfluenceMergeSystem(content, new TableSystem(content), new EventBus(), scanIntervalSec: 0.25f);
                restoredMergeSystem.ApplySaveState(loaded.influenceMergeScanCountdownSec);
                Assert.That(restoredMergeSystem.CreateSaveState(), Is.EqualTo(expectedCountdown).Within(0.0001f));
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        [Test]
        public void InfluenceMerge_Load_DoesNotImmediatelyScanIfCountdownWasNotZero()
        {
            var content = BuildInfluenceContent();
            var table = new TableSystem(content);
            table.SpawnCard("mood_1", Vector2.zero, explicitInstanceId: "mood_a");
            table.SpawnCard("mood_1", new Vector2(18f, 0f), explicitInstanceId: "mood_b");

            var mergeSystem = new InfluenceMergeSystem(content, table, new EventBus(), scanIntervalSec: 0.25f);
            mergeSystem.Update(0.1f);

            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => table.AllCards,
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                influenceMergeScanCountdownProvider: () => mergeSystem.CreateSaveState());

            try
            {
                saveSystem.Save();
                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loaded);
                Assert.That(loaded.influenceMergeScanCountdownSec, Is.EqualTo(0.15f).Within(0.0001f));

                var restoredTable = new TableSystem(content);
                RestoreCards(restoredTable, loaded.cards);
                var restoredMerge = new InfluenceMergeSystem(content, restoredTable, new EventBus(), scanIntervalSec: 0.25f);
                restoredMerge.ApplySaveState(loaded.influenceMergeScanCountdownSec);

                restoredMerge.Update(0.14f);
                Assert.AreEqual(2, CountByDef(restoredTable, "mood_1"));
                Assert.AreEqual(0, CountByDef(restoredTable, "mood_2"));

                restoredMerge.Update(0.02f);
                Assert.AreEqual(0, CountByDef(restoredTable, "mood_1"));
                Assert.AreEqual(1, CountByDef(restoredTable, "mood_2"));
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        [Test]
        public void InfluenceMerge_BackCompat_MissingFieldDefaultsSafely()
        {
            var content = BuildInfluenceContent();
            SaveData loaded = null;
            var saveSystem = new SaveSystem(
                () => Array.Empty<CardInstance>(),
                () => Array.Empty<RunningSituation>(),
                () => 0f,
                () => new ProgressionSave(),
                new EventBus(),
                payload => loaded = payload,
                influenceMergeScanCountdownProvider: null);

            try
            {
                var raw = BuildBackCompatJsonWithoutCountdown();
                File.WriteAllText(saveSystem.SavePath, raw);

                Assert.IsTrue(saveSystem.Load());
                Assert.NotNull(loaded);
                Assert.That(loaded.influenceMergeScanCountdownSec, Is.EqualTo(-1f).Within(0.0001f));

                var restoredTable = new TableSystem(content);
                RestoreCards(restoredTable, loaded.cards);
                var mergeSystem = new InfluenceMergeSystem(content, restoredTable, new EventBus(), scanIntervalSec: 0.25f);
                mergeSystem.ApplySaveState(loaded.influenceMergeScanCountdownSec);

                mergeSystem.Update(0.01f);
                Assert.AreEqual(2, CountByDef(restoredTable, "mood_1"));
                Assert.AreEqual(0, CountByDef(restoredTable, "mood_2"));
            }
            finally
            {
                DeleteSaveFile(saveSystem.SavePath);
            }
        }

        private static string BuildBackCompatJsonWithoutCountdown()
        {
            return $@"{{
  ""worldElapsedSec"": 0,
  ""cards"": [
    {{
      ""instanceId"": ""mood_a"",
      ""defId"": ""mood_1"",
      ""stackCount"": 1,
      ""remainingLifetime"": 0,
      ""state"": ""{CardRuntimeState.Idle}"",
      ""zOrder"": 0,
      ""sourceType"": """",
      ""sourceId"": """",
      ""overridesDelta"": {{}},
      ""position"": {{ ""x"": 0, ""y"": 0 }}
    }},
    {{
      ""instanceId"": ""mood_b"",
      ""defId"": ""mood_1"",
      ""stackCount"": 1,
      ""remainingLifetime"": 0,
      ""state"": ""{CardRuntimeState.Idle}"",
      ""zOrder"": 1,
      ""sourceType"": """",
      ""sourceId"": """",
      ""overridesDelta"": {{}},
      ""position"": {{ ""x"": 16, ""y"": 0 }}
    }}
  ],
  ""situations"": [],
  ""progression"": {{
    ""unlockedMilestoneIds"": [],
    ""globalAspects"": {{}}
  }},
  ""worldState"": {{
    ""currentSeasonId"": """",
    ""remainingSec"": 0,
    ""cycleCount"": 0,
    ""lastSwitchTime"": 0,
    ""timePassesSeasonCardInstanceId"": """"
  }},
  ""rngState"": {{ ""seed"": 1, ""callCount"": 0 }},
  ""timeControl"": {{ ""paused"": false, ""speedIndex"": 0 }},
  ""eventQueueTick"": 0,
  ""pendingEvents"": [],
  ""executedEventKeys"": [],
  ""induceGlobalCountsByKey"": {{}},
  ""induceCooldownUntilByKey"": {{}},
  ""runState"": ""{RunState.SelectingLegacy}"",
  ""currentLegacyId"": """",
  ""currentEndingId"": """",
  ""lossGraceElapsedSec"": 0,
  ""dreadCount"": 0,
  ""fascinationCount"": 0,
  ""legacyStartApplied"": false,
  ""runLoopLastProcessedCycleCount"": 0,
  ""decks"": []
}}";
        }

        private static void RestoreCards(TableSystem table, IEnumerable<CardSave> cards)
        {
            foreach (var savedCard in cards ?? Array.Empty<CardSave>())
            {
                if (savedCard == null)
                {
                    continue;
                }

                table.SpawnCard(
                    savedCard.defId,
                    savedCard.position.ToUnity(),
                    savedCard.stackCount,
                    explicitInstanceId: savedCard.instanceId,
                    remainingLifetime: savedCard.remainingLifetime,
                    state: savedCard.state,
                    sourceType: savedCard.sourceType,
                    sourceId: savedCard.sourceId,
                    overridesDelta: savedCard.overridesDelta);
            }
        }

        private static int CountByDef(TableSystem table, string definitionId)
        {
            return table.AllCards.Count(card => string.Equals(card.defId, definitionId, StringComparison.Ordinal));
        }

        private static ContentDatabase BuildInfluenceContent()
        {
            var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal)
            {
                ["mood_1"] = new CardDefinition
                {
                    id = "mood_1",
                    label = "Mood I",
                    icon = "mood_1",
                    tags = new List<string> { "influence", "mood" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["mood"] = 1
                    },
                    stackable = true,
                    maxStack = 20
                },
                ["mood_2"] = new CardDefinition
                {
                    id = "mood_2",
                    label = "Mood II",
                    icon = "mood_2",
                    tags = new List<string> { "influence", "mood" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["mood"] = 2
                    },
                    stackable = true,
                    maxStack = 20
                }
            };

            var influences = new Dictionary<string, InfluenceTierDefinition>(StringComparer.Ordinal)
            {
                ["mood_1"] = new InfluenceTierDefinition
                {
                    id = "mood_1",
                    label = "Mood I",
                    tier = 1,
                    durationSec = 60f,
                    combineTo = "mood_2",
                    combineCount = 2,
                    decayTo = string.Empty,
                    tags = new List<string> { "influence", "mood" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["mood"] = 1
                    }
                },
                ["mood_2"] = new InfluenceTierDefinition
                {
                    id = "mood_2",
                    label = "Mood II",
                    tier = 2,
                    durationSec = 60f,
                    combineTo = string.Empty,
                    combineCount = 0,
                    decayTo = string.Empty,
                    tags = new List<string> { "influence", "mood" },
                    aspects = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["mood"] = 2
                    }
                }
            };

            var influenceGroups = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["mood_1"] = "mood",
                ["mood_2"] = "mood"
            };

            return new ContentDatabase(
                cards,
                new Dictionary<string, VerbDefinition>(StringComparer.Ordinal),
                new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal),
                new Dictionary<string, DeckDefinition>(StringComparer.Ordinal),
                new Dictionary<string, MilestoneDefinition>(StringComparer.Ordinal),
                new Dictionary<string, SituationDefinition>(StringComparer.Ordinal),
                new Dictionary<string, string>(StringComparer.Ordinal),
                world: new WorldDefinition(),
                seasonsById: new Dictionary<string, SeasonDefinition>(StringComparer.Ordinal),
                influencesById: influences,
                influenceGroupById: influenceGroups,
                legaciesById: new Dictionary<string, LegacyDefinition>(StringComparer.Ordinal),
                endingsById: new Dictionary<string, EndingDefinition>(StringComparer.Ordinal));
        }

        private static void DeleteSaveFile(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
