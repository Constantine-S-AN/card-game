using System;
using System.Collections.Generic;
using System.Linq;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using UnityEngine;

namespace CultistTech.Runtime.Systems
{
    public readonly struct DemoResetResult
    {
        public DemoResetResult(int worldCycleCount, string legacyId, RunState runState)
        {
            this.worldCycleCount = Mathf.Max(0, worldCycleCount);
            this.legacyId = legacyId ?? string.Empty;
            this.runState = runState;
        }

        public int worldCycleCount { get; }
        public string legacyId { get; }
        public RunState runState { get; }
    }

    public static class DemoResetSystem
    {
        private const uint FnvOffset = 2166136261u;
        private const uint FnvPrime = 16777619u;
        private const string DefaultLegacySeedKey = "legacy:default";

        public static DemoResetResult ResetToInitialState(
            ContentDatabase content,
            TableSystem tableSystem,
            ProgressionSystem progressionSystem,
            PendingEventQueue pendingEventQueue,
            InduceThrottleState induceThrottleState,
            DeckManager deckManager,
            WorldLoopSystem worldLoopSystem,
            RunLoopSystem runLoopSystem,
            InfluenceMergeSystem influenceMergeSystem,
            SeededRng seededRng,
            string preferredLegacyId,
            Action<string, int> spawnLegacyStarterCard,
            bool startRunImmediately = true)
        {
            if (tableSystem == null || deckManager == null || worldLoopSystem == null || runLoopSystem == null)
            {
                return new DemoResetResult(0, string.Empty, RunState.SelectingLegacy);
            }

            var normalizedLegacyId = NormalizeLegacyId(runLoopSystem, preferredLegacyId);
            var deterministicSeed = ComputeDeterministicSeed(normalizedLegacyId);
            seededRng?.ApplyState(new RngState
            {
                seed = deterministicSeed,
                callCount = 0
            });

            tableSystem.ClearAll();
            progressionSystem?.ApplySavePayload(new ProgressionSave());
            pendingEventQueue?.ImportState(Array.Empty<PendingEvent>(), Array.Empty<string>());
            induceThrottleState?.Clear();

            worldLoopSystem.ApplySaveState(new WorldState());
            var worldState = worldLoopSystem.CreateSaveState();
            var worldCycleCount = Mathf.Max(0, worldState != null ? worldState.cycleCount : 0);

            if (content != null)
            {
                deckManager.ImportState(BuildDefaultDeckStates(content));
            }

            influenceMergeSystem?.ApplySaveState(-1f);
            runLoopSystem.ResetToSelectingLegacy(worldCycleCount, normalizedLegacyId);

            if (startRunImmediately && !string.IsNullOrWhiteSpace(runLoopSystem.CurrentLegacyId))
            {
                runLoopSystem.StartRun(runLoopSystem.CurrentLegacyId, worldCycleCount, spawnLegacyStarterCard);
            }

            return new DemoResetResult(worldCycleCount, runLoopSystem.CurrentLegacyId, runLoopSystem.State);
        }

        public static List<DeckSave> BuildDefaultDeckStates(ContentDatabase content)
        {
            var defaults = new List<DeckSave>();
            if (content == null)
            {
                return defaults;
            }

            foreach (var deck in content.GetDecks().OrderBy(item => item.id, StringComparer.Ordinal))
            {
                if (deck == null || string.IsNullOrWhiteSpace(deck.id))
                {
                    continue;
                }

                defaults.Add(new DeckSave
                {
                    version = 1,
                    deckId = deck.id,
                    countdownSec = Mathf.Max(0.1f, Mathf.Max(deck.drawEverySec, deck.cooldownSec)),
                    drawnCount = 0,
                    remainingPool = (deck.entries ?? new List<DeckEntry>())
                        .Where(entry => entry != null && !string.IsNullOrWhiteSpace(entry.cardId))
                        .Select(entry => entry.cardId)
                        .ToList()
                });
            }

            return defaults;
        }

        public static int ComputeDeterministicSeed(string legacyId)
        {
            var normalized = string.IsNullOrWhiteSpace(legacyId)
                ? DefaultLegacySeedKey
                : legacyId.Trim();

            unchecked
            {
                var hash = FnvOffset;
                for (var index = 0; index < normalized.Length; index += 1)
                {
                    hash ^= normalized[index];
                    hash *= FnvPrime;
                }

                if (hash == 0u)
                {
                    hash = 1u;
                }

                return unchecked((int)hash);
            }
        }

        private static string NormalizeLegacyId(RunLoopSystem runLoopSystem, string preferredLegacyId)
        {
            if (!string.IsNullOrWhiteSpace(preferredLegacyId))
            {
                return preferredLegacyId.Trim();
            }

            return runLoopSystem != null
                ? runLoopSystem.CurrentLegacyId ?? string.Empty
                : string.Empty;
        }
    }
}
