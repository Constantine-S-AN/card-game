using System;
using System.Collections.Generic;
using UnityEngine;

namespace CultistTech.Runtime.Model
{
    [Serializable]
    public struct Vec2Dto
    {
        public float x;
        public float y;

        public static Vec2Dto FromUnity(Vector2 value)
        {
            return new Vec2Dto
            {
                x = value.x,
                y = value.y
            };
        }

        public Vector2 ToUnity()
        {
            return new Vector2(x, y);
        }
    }

    [Serializable]
    public sealed class CardSave
    {
        public string instanceId = string.Empty;
        public string defId = string.Empty;
        public int stackCount = 1;
        public float remainingLifetime;
        public string state = CardRuntimeState.Idle;
        public int? zOrder;
        public Vec2Dto position;
        public string sourceType = string.Empty;
        public string sourceId = string.Empty;
        public Dictionary<string, int> overridesDelta = new();
    }

    [Serializable]
    public sealed class SituationSave
    {
        public string stationId = string.Empty;
        public string verbId = string.Empty;
        public string situationId = string.Empty;
        public string currentPhaseId = string.Empty;
        public int phaseTicksDone;
        public List<string> slotCardInstanceIds = new();
        public float progress;
        public float duration;
        public float tickSec;
        public int totalTicks;
        public int ticksDone;
        public float elapsedSec;
        public float nextTickTime;
        public Dictionary<string, int> counters = new();
        public List<string> committedStageKeys = new();
        public string runningPhase = string.Empty;
        public string baseRecipeId = string.Empty;
        public string resolveRecipeId = string.Empty;
        public List<string> linkedQueue = new();
        public bool altLocked;
        public bool aborted;
        public bool locked;
    }

    [Serializable]
    public sealed class SaveData
    {
        public float worldElapsedSec;
        public List<CardSave> cards = new();
        public List<SituationSave> situations = new();
        public ProgressionSave progression = new();
        public WorldState worldState = new();
        public RngState rngState = new();
        public List<DeckSave> decks = new();
        public TimeControlSave timeControl = new();
        public int eventQueueTick;
        public List<PendingEvent> pendingEvents = new();
        public List<string> executedEventKeys = new();
        public Dictionary<string, int> induceGlobalCountsByKey = new();
        public Dictionary<string, float> induceCooldownUntilByKey = new();
        public float influenceMergeScanCountdownSec = -1f;
        public string runState = RunState.SelectingLegacy.ToString();
        public string currentLegacyId = string.Empty;
        public string currentEndingId = string.Empty;
        public float lossGraceElapsedSec;
        public int dreadCount;
        public int fascinationCount;
        public bool legacyStartApplied;
        public int runLoopLastProcessedCycleCount;
    }

    [Serializable]
    public sealed class PendingEvent
    {
        public string key = string.Empty;
        public int dueTick;
        public string type = string.Empty;
        public string recipeId = string.Empty;
        public string sourceRecipeId = string.Empty;
        public string stationId = string.Empty;
        public string verbId = string.Empty;
        public string situationId = string.Empty;
        public string stageKey = string.Empty;
    }

    [Serializable]
    public sealed class RunLoopSave
    {
        public string runState = RunState.SelectingLegacy.ToString();
        public string currentLegacyId = string.Empty;
        public string currentEndingId = string.Empty;
        public float lossGraceElapsedSec;
        public int dreadCount;
        public int fascinationCount;
        public bool legacyStartApplied;
        public int lastProcessedCycleCount;
    }

    [Serializable]
    public sealed class DeckSave
    {
        public int version = 1;
        public string deckId = string.Empty;
        public float countdownSec;
        public int drawnCount;
        public List<string> remainingPool = new();
    }

    [Serializable]
    public sealed class RngState
    {
        public int seed = 1;
        public int callCount;
    }

    [Serializable]
    public sealed class TimeControlSave
    {
        public bool paused;
        public int speedIndex;
    }

    [Serializable]
    public sealed class ProgressionSave
    {
        public List<string> unlockedMilestoneIds = new();
        public Dictionary<string, int> globalAspects = new();
    }
}
