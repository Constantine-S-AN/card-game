using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using CultistTech.Runtime.Systems;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CultistTech.Runtime.UI
{
    [DisallowMultipleComponent]
    public sealed class TableRoot : MonoBehaviour
    {
        private static readonly IReadOnlyDictionary<string, int> EmptyGlobalAspects =
            new Dictionary<string, int>(StringComparer.Ordinal);

        [Header("Layout")]
        [SerializeField] private RectTransform tableArea;
        [SerializeField] private RectTransform cardLayer;
        [SerializeField] private RectTransform dragLayer;
        [SerializeField] private CardView cardViewPrefab;

        [Header("Controls")]
        [SerializeField] private Button spawnStarterButton;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button loadButton;
        [SerializeField] private Button reloadContentButton;
        [SerializeField] private Button resetButton;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Button speedButton;
        [SerializeField] private TMP_Text speedIndicatorText;

        [Header("Stations")]
        [SerializeField] private List<StationView> stations = new();

        [Header("Deck Spawn")]
        [SerializeField] private Rect deckSpawnRect = new Rect(-380f, -220f, 760f, 360f);

        [Header("Tooltip")]
        [SerializeField] private GameObject tooltipPanel;
        [SerializeField] private TMP_Text tooltipText;
        [SerializeField] private Image tooltipLifetimeFill;
        [SerializeField] private Vector2 tooltipPointerOffsetPx = new(18f, -18f);
        [SerializeField] private float tooltipScreenPaddingPx = 12f;

        [Header("Table Feel")]
        [SerializeField] private bool enableGridSnap = true;
        [SerializeField] private float gridSizePx = 10f;
        [SerializeField] private bool avoidOverlap = true;
        [SerializeField] private float overlapStepPx = 18f;
        [SerializeField] private float autoMergeRadiusPx = 40f;
        [SerializeField] private float slotDropMagnetRadiusPx = 148f;
        [SerializeField] private bool enableClickToPlaceIntoSlot = true;

        [Header("Status")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private float dayDurationSec = 60f;

        [Header("Log")]
        [SerializeField] private LogPanel logPanel;

        [Header("Inspector")]
        [SerializeField] private AspectsInspectorPanel aspectsInspectorPanel;

        [Header("Debug")]
        [SerializeField] private DebugOverlayPanel debugOverlayPanel;

        [Header("World")]
        [SerializeField] private WorldPanelView worldPanelView;
        [SerializeField] private TimePassesView timePassesView;
        [SerializeField] private InvestigationView investigationView;

        [Header("Run Loop")]
        [SerializeField] private EndingOverlayPanel endingOverlayPanel;

        private readonly Dictionary<string, CardView> _cardViews = new(StringComparer.Ordinal);
        private readonly MagnetPipeline _magnetPipeline = new();
        private readonly Dictionary<string, PendingMagnetSpawn> _pendingMagnetSpawns = new(StringComparer.Ordinal);
        private readonly SimulationTickScheduler _tickScheduler = new();
        private readonly GreedyCaptureSystem _greedyCaptureSystem = new();
        private readonly PendingEventQueue _pendingEventQueue = new();
        private readonly InduceThrottleState _induceThrottleState = new();

        private ContentDatabase _content;
        private TableSystem _tableSystem;
        private RecipeEngine _recipeEngine;
        private DeckManager _deckManager;
        private TimeSystem _timeSystem;
        private InfluenceMergeSystem _influenceMergeSystem;
        private SaveSystem _saveSystem;
        private SituationRunner _situationRunner;
        private WorldLoopSystem _worldLoopSystem;
        private WorldThreatSpawner _worldThreatSpawner;
        private RunLoopSystem _runLoopSystem;
        private SeededRng _seededRng;
        private EventBus _eventBus;
        private GameLog _gameLog;
        private ProgressionSystem _progressionSystem;
        private TimeControlSystem _timeControl;

        private bool _isInitialized;
        private bool _suppressMergeOnSpawn;
        private bool _isApplyingLoad;
        private bool _isLossFrozen;
        private bool _legacySelectionPanelVisible;
        private float _worldElapsedSec;
        private int _simulationTick;
        private int _worldCycleCount;
        private CardView _selectedCard;
        private MagnetDecision _lastMagnetDecision;
        private TableTickStepAdapter _tickStepAdapter;
        private RectTransform _legacySelectionPanelRoot;
        private RectTransform _legacySelectionListRoot;
        private readonly List<LegacySelectionEntryView> _legacySelectionEntries = new();

        private sealed class PendingMagnetSpawn
        {
            public string preferredTarget = "table";
            public Vector2 fallbackPosition;
            public RectTransform stationRect;
            public string preferredSlotId = string.Empty;
            public int laneIndex;
            public bool allowMerge = true;
        }

        private sealed class LegacySelectionEntryView
        {
            public string legacyId = string.Empty;
            public Button button;
            public Image background;
            public TMP_Text label;
        }

        private readonly struct SavedCardLoadEntry
        {
            public SavedCardLoadEntry(CardSave card, int sourceIndex, int effectiveZOrder)
            {
                Card = card;
                SourceIndex = sourceIndex;
                EffectiveZOrder = effectiveZOrder;
            }

            public CardSave Card { get; }
            public int SourceIndex { get; }
            public int EffectiveZOrder { get; }
        }

        private sealed class TableTickStepAdapter : ISimulationTickSteps
        {
            private readonly TableRoot _owner;

            public TableTickStepAdapter(TableRoot owner)
            {
                _owner = owner;
            }

            public void WorldLoop(float simDt)
            {
                _owner.TickWorldLoopStep(simDt);
            }

            public void Situations(float simDt)
            {
                _owner.TickSituationsStep(simDt);
            }

            public void AltSwitch(float simDt)
            {
                _owner.AltSwitchStep(simDt);
            }

            public void GreedyCapture(float simDt)
            {
                _owner.GreedyCaptureStep(simDt);
            }

            public void InfluenceMerge(float simDt)
            {
                _owner.TickInfluenceMergeStep(simDt);
            }

            public void TimeSystem(float simDt)
            {
                _owner.TickTimeSystemStep(simDt);
            }

            public void Decks(float simDt)
            {
                _owner.TickDecksStep(simDt);
            }

            public void Cleanup(float simDt)
            {
                _owner.CleanupStep(simDt);
            }
        }

        public ContentDatabase Content => _content;
        public TableSystem TableSystem => _tableSystem;
        public RecipeEngine RecipeEngine => _recipeEngine;
        public SituationRunner SituationRunner => _situationRunner;
        public EventBus EventBus => _eventBus;
        public GameLog GameLog => _gameLog;
        public ProgressionSystem Progression => _progressionSystem;
        public IReadOnlyDictionary<string, int> GlobalAspects =>
            _progressionSystem != null ? _progressionSystem.GlobalAspects : EmptyGlobalAspects;
        public RectTransform DragLayer => dragLayer != null ? dragLayer : cardLayer;
        public RectTransform CardLayer => cardLayer != null ? cardLayer : tableArea;
        public MagnetDecision LastMagnetDecision => _lastMagnetDecision;
        public IReadOnlyList<StationView> Stations => stations;
        public CardView SelectedCard => _selectedCard;
        public bool IsLossFrozen => _isLossFrozen || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);
        public int CurrentSimulationTick => Mathf.Max(0, _simulationTick);
        public bool IsSimulationPaused => _timeControl != null && _timeControl.IsPaused;
        public string CurrentSpeedIndicatorText => speedIndicatorText != null ? speedIndicatorText.text : string.Empty;

        private void Start()
        {
            Initialize();
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            if (_timeSystem == null || _deckManager == null)
            {
                Debug.LogWarning("TableRoot lost subsystem references; reinitializing.");
                _isInitialized = false;
                Initialize();
                if (!_isInitialized || _timeSystem == null || _deckManager == null)
                {
                    return;
                }
            }

            HandleTimeControlShortcuts();
            var unscaledDt = Time.unscaledDeltaTime;
            var simDt = _timeControl != null ? _timeControl.GetSimDt(unscaledDt) : Mathf.Max(0f, unscaledDt);

            _worldElapsedSec += Mathf.Max(0f, simDt);
            if (simDt > 0f)
            {
                _simulationTick += 1;
            }

            _tickStepAdapter ??= new TableTickStepAdapter(this);
            _tickScheduler.Tick(simDt, _tickStepAdapter);
            investigationView?.Refresh();

            UpdateTimeMarkerText();
            RefreshLegacySelectionPanel();
        }

        private void TickWorldLoopStep(float simDt)
        {
            if (simDt <= 0f)
            {
                return;
            }

            _worldLoopSystem?.Update(simDt);
            _worldThreatSpawner?.Update(simDt);
        }

        private void TickSituationsStep(float simDt)
        {
            _isLossFrozen = HasTableTag("loss") || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);
            if (_isLossFrozen || simDt <= 0f)
            {
                return;
            }

            foreach (var station in stations)
            {
                station?.Tick(simDt);
            }
        }

        private void AltSwitchStep(float simDt)
        {
            if (simDt <= 0f || _seededRng == null)
            {
                return;
            }

            _isLossFrozen = HasTableTag("loss") || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);
            if (_isLossFrozen)
            {
                return;
            }

            foreach (var station in stations
                         .Where(item => item != null && item.IsRunning)
                         .OrderBy(item => item.StationId ?? string.Empty, StringComparer.Ordinal)
                         .ThenBy(item => item.RunningSituationSortKey ?? string.Empty, StringComparer.Ordinal))
            {
                station.TryApplyRecipeAltSwitch(_seededRng);
            }
        }

        private void GreedyCaptureStep(float simDt)
        {
            if (simDt <= 0f || _isLossFrozen || _tableSystem == null || _content == null)
            {
                return;
            }

            var greedySlots = BuildGreedySlotRuntimes();
            if (greedySlots.Count == 0)
            {
                return;
            }

            _greedyCaptureSystem.Tick(
                simDt,
                greedySlots,
                BuildGreedyCandidatesForSlot,
                TryCaptureGreedyCandidate);
        }

        private void TickInfluenceMergeStep(float simDt)
        {
            if (simDt <= 0f)
            {
                return;
            }

            _influenceMergeSystem?.Update(simDt);
        }

        private void TickTimeSystemStep(float simDt)
        {
            if (simDt <= 0f || _timeSystem == null)
            {
                return;
            }

            _timeSystem.Update(simDt);
        }

        private void TickDecksStep(float simDt)
        {
            _isLossFrozen = HasTableTag("loss") || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);
            if (_isLossFrozen || simDt <= 0f || _deckManager == null)
            {
                return;
            }

            _deckManager.Update(simDt);
        }

        private void CleanupStep(float simDt)
        {
            if (simDt <= 0f)
            {
                return;
            }

            // PendingEventQueue drains here for deterministic, save/load-stable cross-tick effects.
            _pendingEventQueue?.Drain(CurrentSimulationTick, ExecutePendingEvent);

            // RunLoopSystem ending checks happen here for deterministic, save/load-stable run closure.
            _runLoopSystem?.Tick(simDt, _worldCycleCount);
            RefreshEndingOverlay();
            _isLossFrozen = HasTableTag("loss") || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);

            if (_progressionSystem == null)
            {
                return;
            }

            _progressionSystem.Update(simDt);
        }

        private List<GreedySlotRuntime> BuildGreedySlotRuntimes()
        {
            var runtimes = new List<GreedySlotRuntime>();
            foreach (var station in stations
                         .Where(item => item != null)
                         .OrderBy(item => item.StationId ?? string.Empty, StringComparer.Ordinal)
                         .ThenBy(item => item.VerbId ?? string.Empty, StringComparer.Ordinal))
            {
                if (!station.IsGreedyActive)
                {
                    continue;
                }

                foreach (var slot in station.SlotViews
                             .Where(item => item != null && item.Definition != null && item.Definition.greedy)
                             .OrderBy(item => item.Definition.id ?? string.Empty, StringComparer.Ordinal))
                {
                    var slotDefinition = slot.Definition;
                    runtimes.Add(new GreedySlotRuntime
                    {
                        stationId = station.StationId ?? string.Empty,
                        slotId = slotDefinition.id ?? string.Empty,
                        definition = slotDefinition,
                        IsActive = () => station.IsGreedyActive,
                        IsFull = () => slot.CurrentCard != null,
                        context = slot
                    });
                }
            }

            return runtimes;
        }

        private IReadOnlyList<GreedyCandidateRuntime> BuildGreedyCandidatesForSlot(GreedySlotRuntime slotRuntime)
        {
            var candidates = new List<GreedyCandidateRuntime>();
            if (slotRuntime == null || slotRuntime.context is not SlotView targetSlot)
            {
                return candidates;
            }

            foreach (var card in _tableSystem.AllCards)
            {
                if (card == null
                    || string.IsNullOrWhiteSpace(card.instanceId)
                    || !_cardViews.TryGetValue(card.instanceId, out var view)
                    || view == null)
                {
                    continue;
                }

                var currentSlot = view.CurrentSlot;
                if (currentSlot == targetSlot)
                {
                    continue;
                }

                var definition = view.Definition;
                if (definition == null && !_content.ResolveCardLikeAsCardDefinition(card.defId, out definition))
                {
                    definition = BuildMissingDefinition(card.defId);
                }

                var tags = definition.tags != null
                    ? new List<string>(definition.tags)
                    : new List<string>();
                var aspects = definition.aspects != null
                    ? new Dictionary<string, int>(definition.aspects, StringComparer.Ordinal)
                    : new Dictionary<string, int>(StringComparer.Ordinal);
                var isInSlot = currentSlot != null
                               || string.Equals(card.state, CardRuntimeState.InSlot, StringComparison.Ordinal)
                               || string.Equals(card.state, CardRuntimeState.Locked, StringComparison.Ordinal);
                var isLocked = view.IsLocked || string.Equals(card.state, CardRuntimeState.Locked, StringComparison.Ordinal);

                candidates.Add(new GreedyCandidateRuntime
                {
                    instanceId = card.instanceId,
                    state = card.state ?? string.Empty,
                    sourceType = card.sourceType ?? string.Empty,
                    isLocked = isLocked,
                    isInSlot = isInSlot,
                    isInTargetSlot = false,
                    isFromRunningStation = currentSlot != null && currentSlot.Station != null && currentSlot.Station.IsRunning,
                    sourcePriority = isInSlot ? 1 : 0,
                    stackCount = Mathf.Max(1, card.stackCount),
                    tags = tags,
                    aspects = aspects,
                    context = view
                });
            }

            return candidates;
        }

        private bool TryCaptureGreedyCandidate(GreedySlotRuntime slotRuntime, GreedyCandidateRuntime candidate)
        {
            if (slotRuntime == null
                || candidate == null
                || slotRuntime.context is not SlotView targetSlot
                || candidate.context is not CardView cardView
                || cardView.Instance == null
                || targetSlot.CurrentCard != null)
            {
                return false;
            }

            if (cardView.IsLocked
                || string.Equals(cardView.Instance.state, CardRuntimeState.Locked, StringComparison.Ordinal)
                || string.Equals(cardView.Instance.sourceType, "time_passes", StringComparison.Ordinal))
            {
                return false;
            }

            if (cardView.CurrentSlot != null && cardView.CurrentSlot != targetSlot)
            {
                if (!TryAssignCardToSlotForGreedy(targetSlot, cardView))
                {
                    return false;
                }
            }
            else
            {
                if (!TryAssignCardToSlot(targetSlot, cardView))
                {
                    return false;
                }
            }

            _eventBus?.Publish(
                GameEventType.StationTick,
                $"Greedy slot pulled {cardView.Instance.defId} into {slotRuntime.slotId}.",
                eventRecord =>
                {
                    eventRecord.stationId = slotRuntime.stationId ?? string.Empty;
                    eventRecord.verbId = targetSlot.Station != null ? targetSlot.Station.VerbId : string.Empty;
                    eventRecord.cardDefId = cardView.Instance.defId;
                    eventRecord.cardInstanceId = cardView.Instance.instanceId;
                });
            return true;
        }

        private bool TryAssignCardToSlotForGreedy(SlotView targetSlot, CardView cardView)
        {
            if (targetSlot == null || cardView == null || _tableSystem == null)
            {
                return false;
            }

            var originSlot = cardView.CurrentSlot;
            if (originSlot == null || originSlot == targetSlot)
            {
                return false;
            }

            if (targetSlot.Definition == null || !targetSlot.Definition.stealFromNonLockedSlots)
            {
                return false;
            }

            if (originSlot.Station != null && originSlot.Station.IsRunning)
            {
                return false;
            }

            if (cardView.IsLocked || !targetSlot.CanAcceptCardIgnoringCurrentSlot(cardView))
            {
                return false;
            }

            originSlot.ClearCardReference(cardView);
            cardView.SetCurrentSlot(null);
            targetSlot.AssignCard(cardView);
            cardView.SetCurrentSlot(targetSlot);
            cardView.SetLocked(false);
            _tableSystem.SetCardState(cardView.Instance.instanceId, CardRuntimeState.InSlot);
            return true;
        }

        public CardInstance SpawnCard(
            string definitionId,
            Vector2 position,
            int stackCount = 1,
            string sourceType = "",
            string sourceId = "")
        {
            if (_tableSystem == null)
            {
                return null;
            }

            var explicitId = CreateMagnetSpawnInstanceId();
            _pendingMagnetSpawns[explicitId] = new PendingMagnetSpawn
            {
                preferredTarget = "table",
                fallbackPosition = position,
                stationRect = null,
                preferredSlotId = string.Empty,
                laneIndex = 0,
                allowMerge = true
            };

            return _tableSystem.SpawnCard(
                definitionId,
                position,
                stackCount,
                explicitInstanceId: explicitId,
                state: CardRuntimeState.Idle,
                sourceType: sourceType,
                sourceId: sourceId);
        }

        public CardInstance SpawnCardViaMagnet(
            string definitionId,
            string preferredTarget,
            RectTransform stationRect,
            int laneIndex,
            string sourceType = "",
            string sourceId = "",
            int stackCount = 1)
        {
            if (_tableSystem == null)
            {
                return null;
            }

            var target = NormalizeMagnetTarget(preferredTarget);
            var fallbackPosition = target.StartsWith("slot:", StringComparison.OrdinalIgnoreCase)
                ? GetRandomTablePositionNear(stationRect, 20f)
                : target.Equals("stationOutput", StringComparison.Ordinal)
                    ? GetStationOutputPoint(stationRect, laneIndex)
                    : GetRandomTablePositionNear(stationRect, 160f);

            var explicitId = CreateMagnetSpawnInstanceId();
            _pendingMagnetSpawns[explicitId] = new PendingMagnetSpawn
            {
                preferredTarget = target,
                fallbackPosition = fallbackPosition,
                stationRect = stationRect,
                preferredSlotId = target.StartsWith("slot:", StringComparison.Ordinal) ? target.Substring(5) : string.Empty,
                laneIndex = laneIndex,
                allowMerge = true
            };

            return _tableSystem.SpawnCard(
                definitionId,
                fallbackPosition,
                stackCount,
                explicitInstanceId: explicitId,
                state: CardRuntimeState.Idle,
                sourceType: sourceType,
                sourceId: sourceId);
        }

        public void DestroyCard(string instanceId)
        {
            if (_tableSystem == null)
            {
                return;
            }

            _tableSystem.DestroyCard(instanceId);
        }

        public bool TryGetCardView(string instanceId, out CardView view)
        {
            return _cardViews.TryGetValue(instanceId, out view);
        }

        public StationView FindStationByVerbId(string targetVerbId)
        {
            if (string.IsNullOrWhiteSpace(targetVerbId))
            {
                return null;
            }

            return stations.FirstOrDefault(station =>
                station != null && string.Equals(station.VerbId, targetVerbId, StringComparison.Ordinal));
        }

        public bool HasTableTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag) || _tableSystem == null || _content == null)
            {
                return false;
            }

            foreach (var card in _tableSystem.AllCards)
            {
                if (!_content.ResolveCardLike(card.defId, out var definition))
                {
                    continue;
                }

                if ((definition.tags ?? new List<string>()).Contains(tag))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsDeckInjectionBlockedBySystemState()
        {
            if (_runLoopSystem != null && _runLoopSystem.IsEndingActive)
            {
                return true;
            }

            var investigationStation = FindStationByVerbId("investigation");
            return investigationStation != null
                   && investigationStation.IsRunningSituationId("investigation_case");
        }

        public Vector2 GetRandomTablePosition()
        {
            var target = CardLayer;
            if (target == null)
            {
                return Vector2.zero;
            }

            var rect = target.rect;
            var x = NextFloatInRange(rect.xMin + 60f, rect.xMax - 60f);
            var y = NextFloatInRange(rect.yMin + 40f, rect.yMax - 40f);
            return new Vector2(x, y);
        }

        public Vector2 GetRandomTablePositionNear(RectTransform pivot, float radius = 120f)
        {
            var target = CardLayer;
            if (pivot == null || target == null)
            {
                return GetRandomTablePosition();
            }

            var world = pivot.TransformPoint(pivot.rect.center);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                target,
                RectTransformUtility.WorldToScreenPoint(null, world),
                null,
                out var local);

            local += NextInsideUnitCircle() * radius;
            return ResolveTablePosition(local, new Vector2(132f, 176f), string.Empty);
        }

        public Vector2 GetStationReturnPoint(RectTransform stationRect, int index)
        {
            return GetStationLanePoint(stationRect, false, index);
        }

        public Vector2 GetStationOutputPoint(RectTransform stationRect, int index)
        {
            return GetStationLanePoint(stationRect, true, index);
        }

        public void ReturnCardToTable(CardView cardView, Vector2 position)
        {
            if (cardView == null)
            {
                return;
            }

            PlaceCardViewOnTable(cardView, position, true);
        }

        public bool TryPrepareSplitDrag(CardView draggingView)
        {
            if (draggingView == null || draggingView.CurrentSlot != null || _tableSystem == null || _content == null)
            {
                return false;
            }

            var instance = draggingView.Instance;
            if (instance == null || instance.stackCount <= 1)
            {
                return false;
            }

            if (!_content.ResolveCardLikeAsCardDefinition(instance.defId, out var definition) || !definition.stackable)
            {
                return false;
            }

            var originalInstanceId = instance.instanceId;
            CardInstance splitInstance;
            var previousSuppressFlag = _suppressMergeOnSpawn;
            _suppressMergeOnSpawn = true;
            try
            {
                if (!_tableSystem.TrySplitStack(originalInstanceId, 1, out splitInstance) || splitInstance == null)
                {
                    return false;
                }
            }
            finally
            {
                _suppressMergeOnSpawn = previousSuppressFlag;
            }

            if (!_cardViews.TryGetValue(splitInstance.instanceId, out var splitView) || splitView == null)
            {
                return false;
            }

            if (!_tableSystem.TryGetCard(originalInstanceId, out var remainingOriginal))
            {
                return false;
            }

            splitView.Bind(this, remainingOriginal, definition);
            splitView.SetLocked(false);
            splitView.SetCurrentSlot(null);
            splitView.transform.SetParent(CardLayer, false);
            splitView.RectTransform.anchoredPosition = remainingOriginal.position;

            draggingView.Bind(this, splitInstance, definition);
            draggingView.SetLocked(false);
            draggingView.SetCurrentSlot(null);

            _cardViews[originalInstanceId] = splitView;
            _cardViews[splitInstance.instanceId] = draggingView;

            return true;
        }

        public void SetCardDraggingState(CardView cardView, bool dragging)
        {
            if (cardView == null)
            {
                return;
            }

            _tableSystem.SetCardState(
                cardView.Instance.instanceId,
                dragging ? CardRuntimeState.Dragging : CardRuntimeState.Idle);
        }

        public void DropDraggedCardToTable(CardView cardView, PointerEventData eventData)
        {
            if (cardView == null)
            {
                return;
            }

            var layer = CardLayer;
            if (layer == null)
            {
                return;
            }

            Vector2 dropLocal;
            if (eventData == null)
            {
                dropLocal = cardView.RectTransform.anchoredPosition;
            }
            else if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                         layer,
                         eventData.position,
                         eventData.pressEventCamera,
                         out dropLocal))
            {
                dropLocal = cardView.RectTransform.anchoredPosition;
            }

            var candidates = new List<MagnetCandidate>
            {
                new()
                {
                    kind = MagnetTargetKind.Tabletop,
                    targetId = "table",
                    position = dropLocal,
                    isAvailable = true,
                    priorityBias = 0,
                    reason = "pointer drop"
                }
            };
            AppendSlotMagnetCandidates(cardView, dropLocal, candidates);

            var request = new MagnetRequest
            {
                source = "drag_drop",
                anchor = dropLocal,
                candidates = candidates
            };
            ResolveAndApplyMagnetPlacement(cardView, request, allowMerge: true);
        }

        public bool TryPlaceSelectedCardIntoSlot(SlotView slot)
        {
            if (!enableClickToPlaceIntoSlot || slot == null)
            {
                return false;
            }

            if (_selectedCard == null || _selectedCard.IsDragging || _selectedCard.IsLocked)
            {
                return false;
            }

            return TryAssignCardToSlot(slot, _selectedCard);
        }

        public void ShowTooltip(CardView cardView)
        {
            if (tooltipPanel == null || tooltipText == null || cardView == null)
            {
                return;
            }

            var definition = cardView.Definition;
            if (definition == null)
            {
                definition = BuildMissingDefinition(cardView.Instance.defId);
            }

            var details = BuildCardInfoText(cardView.Instance, definition);
            tooltipText.text = details;

            if (tooltipLifetimeFill != null)
            {
                if (definition.lifetimeSec > 0f && cardView.Instance.remainingLifetime > 0f)
                {
                    tooltipLifetimeFill.fillAmount = Mathf.Clamp01(cardView.Instance.remainingLifetime / definition.lifetimeSec);
                    if (tooltipLifetimeFill.transform.parent != null)
                    {
                        tooltipLifetimeFill.transform.parent.gameObject.SetActive(true);
                    }
                }
                else
                {
                    tooltipLifetimeFill.fillAmount = 0f;
                    if (tooltipLifetimeFill.transform.parent != null)
                    {
                        tooltipLifetimeFill.transform.parent.gameObject.SetActive(false);
                    }
                }
            }

            tooltipPanel.SetActive(true);
            tooltipPanel.transform.SetAsLastSibling();
            ClampTooltipToScreen();
        }

        public void HideTooltip()
        {
            if (tooltipPanel != null)
            {
                tooltipPanel.SetActive(false);
            }
        }

        public void SelectCard(CardView cardView)
        {
            if (cardView == null)
            {
                return;
            }

            _selectedCard = cardView;
            var definition = cardView.Definition ?? BuildMissingDefinition(cardView.Instance.defId);
            var details = BuildCardInfoText(cardView.Instance, definition);
            aspectsInspectorPanel?.ShowCardInfo(definition.label, details);
        }

        public void RefreshViewsFromContent(ContentDatabase newContent)
        {
            if (newContent == null)
            {
                return;
            }

            EnsureEventInfrastructure();
            _content = newContent;

            foreach (var station in stations)
            {
                station?.RefreshForContentReload(newContent);
            }

            foreach (var pair in _cardViews)
            {
                var view = pair.Value;
                if (view == null)
                {
                    continue;
                }

                if (view.TryRefreshDefinition(newContent, out var missingDefinitionId))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(missingDefinitionId))
                {
                    _eventBus?.Publish(
                        GameEventType.CardSpawned,
                        $"Missing:{missingDefinitionId}",
                        eventRecord =>
                        {
                            eventRecord.cardDefId = missingDefinitionId;
                            eventRecord.cardInstanceId = view.Instance != null ? view.Instance.instanceId : string.Empty;
                        });
                    Debug.LogWarning($"Missing definition while refreshing cards: {missingDefinitionId}");
                }
            }

            if (_selectedCard != null)
            {
                SelectCard(_selectedCard);
            }
        }

        public bool TryAssignCardToSlot(SlotView slot, CardView cardView)
        {
            if (!_isInitialized || slot == null || cardView == null)
            {
                return false;
            }

            if (cardView.IsLocked)
            {
                return false;
            }

            if (!slot.CanAcceptCard(cardView))
            {
                return false;
            }

            if (cardView.CurrentSlot != null && cardView.CurrentSlot != slot)
            {
                return false;
            }

            slot.AssignCard(cardView);
            cardView.SetCurrentSlot(slot);
            cardView.SetLocked(false);
            _tableSystem.SetCardState(cardView.Instance.instanceId, CardRuntimeState.InSlot);
            return true;
        }

        public void SetCardLockState(CardView cardView, bool locked)
        {
            if (cardView == null)
            {
                return;
            }

            cardView.SetLocked(locked);
            _tableSystem.SetCardState(
                cardView.Instance.instanceId,
                locked ? CardRuntimeState.Locked : CardRuntimeState.InSlot);
        }

        public void TogglePauseMode()
        {
            if (_timeControl == null)
            {
                return;
            }

            _timeControl.TogglePause();
            RefreshTimeControlButtonLabels();
            timePassesView?.SetPaused(_timeControl.IsPaused);
            SetStatus(_timeControl.IsPaused ? "Simulation paused." : "Simulation resumed.");
        }

        public void CycleSimulationSpeed()
        {
            if (_timeControl == null)
            {
                return;
            }

            _timeControl.CycleSpeed();
            RefreshTimeControlButtonLabels();
        }

        private void HandleTimeControlShortcuts()
        {
            if (_timeControl == null)
            {
                return;
            }

#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Space))
            {
                TogglePauseMode();
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                CycleSimulationSpeed();
            }
#endif
        }

        public void SaveGame()
        {
            _saveSystem?.Save();
            SetStatus("Game saved.");
        }

        public void LoadGame()
        {
            if (_saveSystem == null)
            {
                return;
            }

            var loaded = _saveSystem.Load();
            SetStatus(loaded ? "Game loaded." : "No save found.");
        }

        public void SpawnStarterCards()
        {
            if (!_isInitialized)
            {
                return;
            }

            SpawnCard("note", GetStarterSpawnPosition("note"), sourceType: "starter", sourceId: "starter_pack");
            SpawnCard("tool_pen", GetRandomTablePosition(), sourceType: "starter", sourceId: "starter_pack");
            SpawnCard("coin", GetStarterSpawnPosition("coin"), sourceType: "starter", sourceId: "starter_pack");
            SpawnCard("mood_1", GetRandomTablePosition(), sourceType: "starter", sourceId: "starter_pack");
            SpawnCard("mood_1", GetRandomTablePosition(), sourceType: "starter", sourceId: "starter_pack");
            SetStatus("Starter cards spawned.");
        }

        private void Initialize()
        {
            if (_isInitialized)
            {
                return;
            }

            try
            {
                _content = ContentLoader.LoadFromStreamingAssets();
            }
            catch (Exception exception)
            {
                Debug.LogError(exception);
                SetStatus($"Content load failed:\n{exception.Message}");
                return;
            }

            _tableSystem = new TableSystem(_content);
            EnsureEventInfrastructure();
            _simulationTick = 0;
            _pendingEventQueue.ImportState(Array.Empty<PendingEvent>(), Array.Empty<string>());
            _induceThrottleState.Clear();
            _seededRng ??= new SeededRng(Environment.TickCount);
            _timeControl ??= new TimeControlSystem();
            _progressionSystem = new ProgressionSystem(_content, _eventBus);
            _recipeEngine = new RecipeEngine(_content, recipeId => _progressionSystem.IsRecipeUnlocked(recipeId), _seededRng);
            _situationRunner = new SituationRunner(
                _content,
                _recipeEngine,
                _tableSystem,
                () => _tableSystem.AllCards,
                () => _progressionSystem.GlobalAspects,
                _seededRng);
            _timeSystem = new TimeSystem(_content, _tableSystem, _eventBus);
            _influenceMergeSystem = new InfluenceMergeSystem(_content, _tableSystem, _eventBus);
            _deckManager = new DeckManager(
                _content,
                _tableSystem,
                deckSpawnRect,
                () => _progressionSystem.GlobalAspects,
                () => _tableSystem.AllCards,
                deckId => _progressionSystem.IsDeckUnlocked(deckId),
                _eventBus,
                (definitionId, suggestedPosition, sourceType, sourceId) =>
                    SpawnCard(definitionId, suggestedPosition, 1, sourceType, sourceId),
                _seededRng,
                IsDeckInjectionBlockedBySystemState);
            _worldLoopSystem = new WorldLoopSystem(
                _content,
                _tableSystem,
                _deckManager,
                GetRandomTablePosition,
                _eventBus,
                _seededRng);
            _worldLoopSystem.StateChanged += HandleWorldLoopStateChanged;
            _runLoopSystem = new RunLoopSystem(_content, _tableSystem);
            _runLoopSystem.EndingTriggered += HandleRunLoopEndingTriggered;
            _saveSystem = new SaveSystem(
                () => _tableSystem.AllCards,
                CaptureRunningSituations,
                () => _worldElapsedSec,
                _progressionSystem.CreateSavePayload,
                _eventBus,
                ApplyLoadedPayload,
                () => _worldLoopSystem.CreateSaveState(),
                () => _seededRng.GetState(),
                () => _deckManager.ExportState(),
                ResolveCardZOrderForSave,
                () => _timeControl.ExportState(),
                () => CurrentSimulationTick,
                () => _pendingEventQueue.ExportPendingEvents(),
                () => _pendingEventQueue.ExportExecutedKeys(),
                () => _induceThrottleState.ExportGlobalCountsByKey(),
                () => _induceThrottleState.ExportCooldownUntilByKey(),
                () => _runLoopSystem != null ? _runLoopSystem.CreateSaveState() : new RunLoopSave(),
                () => _influenceMergeSystem != null ? _influenceMergeSystem.CreateSaveState() : -1f);

            _tableSystem.CardSpawned += HandleCardSpawned;
            _tableSystem.CardUpdated += HandleCardUpdated;
            _tableSystem.CardRemoved += HandleCardRemoved;

            if (stations.Count == 0)
            {
                stations = FindObjectsByType<StationView>(FindObjectsSortMode.None).ToList();
            }

            foreach (var station in stations)
            {
                if (!_content.TryGetVerb(station.VerbId, out var verbDefinition))
                {
                    Debug.LogError($"Station '{station.name}' references missing verb '{station.VerbId}'.");
                    continue;
                }

                station.Initialize(this, verbDefinition);
            }

            _worldThreatSpawner = new WorldThreatSpawner(
                _content,
                _tableSystem,
                _eventBus,
                situationId =>
                {
                    if (!_content.TryGetSituation(situationId, out var definition)
                        || string.IsNullOrWhiteSpace(definition.verbId))
                    {
                        return false;
                    }

                    var station = FindStationByVerbId(definition.verbId);
                    return station != null && station.IsRunningSituationId(situationId);
                },
                situationId =>
                {
                    if (!_content.TryGetSituation(situationId, out var definition)
                        || string.IsNullOrWhiteSpace(definition.verbId))
                    {
                        return false;
                    }

                    if (!_content.TryGetSituationForVerb(definition.verbId, out var mappedSituation)
                        || !string.Equals(mappedSituation.id, situationId, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    var station = FindStationByVerbId(definition.verbId);
                    return station != null && station.TryStartSituationFromSystem();
                },
                () => HasTableTag("loss"),
                () => GetRandomTablePosition(),
                (definitionId, position, sourceType, sourceId) =>
                    SpawnCard(definitionId, position, sourceType: sourceType, sourceId: sourceId));

            if (logPanel == null)
            {
                logPanel = FindFirstObjectByType<LogPanel>();
            }

            logPanel?.Initialize(_gameLog);

            if (aspectsInspectorPanel == null)
            {
                aspectsInspectorPanel = FindFirstObjectByType<AspectsInspectorPanel>();
            }

            aspectsInspectorPanel?.Initialize();
            aspectsInspectorPanel?.ShowCardInfo("Inspector", "Click a card to inspect details.");

            if (debugOverlayPanel == null)
            {
                debugOverlayPanel = FindFirstObjectByType<DebugOverlayPanel>();
            }

            if (debugOverlayPanel == null)
            {
                debugOverlayPanel = EnsureDebugOverlayPanel();
            }

            debugOverlayPanel?.Initialize(this);

            if (endingOverlayPanel == null)
            {
                endingOverlayPanel = FindFirstObjectByType<EndingOverlayPanel>(FindObjectsInactive.Include);
            }

            if (endingOverlayPanel == null)
            {
                endingOverlayPanel = EnsureEndingOverlayPanel();
            }

            endingOverlayPanel?.Initialize(HandleEndingRestartRequested, HandleEndingBackRequested);
            RefreshEndingOverlay();

            if (worldPanelView == null)
            {
                worldPanelView = FindFirstObjectByType<WorldPanelView>(FindObjectsInactive.Include);
            }

            if (timePassesView == null)
            {
                timePassesView = FindFirstObjectByType<TimePassesView>(FindObjectsInactive.Include);
            }

            if (investigationView == null)
            {
                investigationView = FindFirstObjectByType<InvestigationView>(FindObjectsInactive.Include);
            }

            timePassesView?.Initialize(this, _content);
            timePassesView?.SetPaused(IsSimulationPaused);
            investigationView?.Initialize(this, _content, FindStationByVerbId("investigation"));
            worldPanelView?.SetVisible(_content.GetWorld().showWorldPanel);
            _worldLoopSystem?.Update(0f);
            RefreshLegacySelectionPanel(forceRefresh: true);

            if (spawnStarterButton != null)
            {
                spawnStarterButton.onClick.RemoveListener(SpawnStarterCards);
                spawnStarterButton.onClick.AddListener(SpawnStarterCards);
            }

            if (saveButton != null)
            {
                saveButton.onClick.RemoveListener(SaveGame);
                saveButton.onClick.AddListener(SaveGame);
            }

            if (loadButton != null)
            {
                loadButton.onClick.RemoveListener(LoadGame);
                loadButton.onClick.AddListener(LoadGame);
            }

            if (reloadContentButton != null)
            {
                reloadContentButton.onClick.RemoveListener(RequestReloadOutsidePlayMode);
                reloadContentButton.onClick.AddListener(RequestReloadOutsidePlayMode);
            }

            EnsureTimeControlButtons();

            if (pauseButton != null)
            {
                pauseButton.onClick.RemoveListener(TogglePauseMode);
                pauseButton.onClick.AddListener(TogglePauseMode);
            }

            if (speedButton != null)
            {
                speedButton.onClick.RemoveListener(CycleSimulationSpeed);
                speedButton.onClick.AddListener(CycleSimulationSpeed);
            }

            if (resetButton != null)
            {
                resetButton.onClick.RemoveListener(ResetToInitialState);
                resetButton.onClick.AddListener(ResetToInitialState);
            }

            EnsureTimeTextReference();
            HideTooltip();
            _isInitialized = true;
            SetStatus("Content loaded. Deck timers are active.");
            RefreshTimeControlButtonLabels();
            UpdateTimeMarkerText();
        }

        private void EnsureEventInfrastructure()
        {
            if (_eventBus == null)
            {
                _eventBus = new EventBus();
            }

            if (_gameLog == null)
            {
                _gameLog = new GameLog(_eventBus, 200);
            }
        }

        private void HandleCardSpawned(CardInstance card)
        {
            var hasDefinition = _content.ResolveCardLikeAsCardDefinition(card.defId, out var definition);
            definition ??= BuildMissingDefinition(card.defId);

            var parent = CardLayer != null ? CardLayer : transform as RectTransform;
            var view = Instantiate(cardViewPrefab, parent);
            view.name = $"Card_{card.instanceId}";
            view.Bind(this, card, definition);
            view.SetLocked(card.state == CardRuntimeState.Locked);

            _cardViews[card.instanceId] = view;
            TryAttachCardToTimePasses(card, view);

            if (!_isApplyingLoad)
            {
                if (!hasDefinition)
                {
                    _eventBus?.Publish(
                        GameEventType.CardSpawned,
                        $"Missing definition detected: {card.defId}",
                        eventRecord =>
                        {
                            eventRecord.cardDefId = card.defId;
                            eventRecord.cardInstanceId = card.instanceId;
                        });
                }

                _eventBus?.Publish(
                    GameEventType.CardSpawned,
                    $"{definition.label} appeared{(card.stackCount > 1 ? $" x{card.stackCount}" : string.Empty)}.",
                    eventRecord =>
                    {
                        eventRecord.cardDefId = card.defId;
                        eventRecord.cardInstanceId = card.instanceId;
                    });
            }

            if (_suppressMergeOnSpawn || card.state == CardRuntimeState.InSlot || card.state == CardRuntimeState.Locked)
            {
                if (view.transform.parent == CardLayer || view.transform.parent == DragLayer || view.transform.parent == null)
                {
                    view.RectTransform.SetParent(CardLayer, false);
                    view.RectTransform.anchoredPosition = card.position;
                }
                return;
            }

            if (_pendingMagnetSpawns.TryGetValue(card.instanceId, out var pendingSpawn))
            {
                _pendingMagnetSpawns.Remove(card.instanceId);
                if (TryApplyPendingMagnetSpawn(view, pendingSpawn))
                {
                    return;
                }
            }

            var defaultRequest = new MagnetRequest
            {
                source = $"spawn:{card.sourceType}",
                anchor = card.position,
                candidates = new List<MagnetCandidate>
                {
                    new()
                    {
                        kind = MagnetTargetKind.Tabletop,
                        targetId = "table",
                        position = card.position,
                        isAvailable = true,
                        priorityBias = 0,
                        reason = "default tabletop fallback"
                    }
                }
            };
            ResolveAndApplyMagnetPlacement(view, defaultRequest, allowMerge: true);
        }

        private void HandleCardUpdated(CardInstance card)
        {
            if (!_cardViews.TryGetValue(card.instanceId, out var view))
            {
                return;
            }

            if (_content.ResolveCardLikeAsCardDefinition(card.defId, out var definition))
            {
                view.UpdateView(card, definition);
            }
            else
            {
                view.UpdateView(card, BuildMissingDefinition(card.defId));
            }

            view.SetLocked(card.state == CardRuntimeState.Locked);
            TryAttachCardToTimePasses(card, view);

            if (!view.IsDragging && card.state == CardRuntimeState.Idle)
            {
                view.RectTransform.anchoredPosition = card.position;
                if (view.transform.parent != CardLayer)
                {
                    view.transform.SetParent(CardLayer, false);
                }
            }

            if (_selectedCard == view)
            {
                SelectCard(view);
            }
        }

        private void HandleCardRemoved(CardInstance card)
        {
            if (!_cardViews.TryGetValue(card.instanceId, out var view))
            {
                return;
            }

            timePassesView?.HandleCardRemoved(card.instanceId);

            foreach (var station in stations)
            {
                station.RemoveCardReference(view);
            }

            _cardViews.Remove(card.instanceId);
            if (view != null)
            {
                if (_selectedCard == view)
                {
                    _selectedCard = null;
                    aspectsInspectorPanel?.ShowCardInfo("Inspector", "Click a card to inspect details.");
                }

                Destroy(view.gameObject);
            }
        }

        private IEnumerable<RunningSituation> CaptureRunningSituations()
        {
            var snapshots = new List<RunningSituation>();
            foreach (var station in stations)
            {
                var snapshot = station.CaptureRunningSituation();
                if (snapshot != null)
                {
                    snapshots.Add(snapshot);
                }
            }

            return snapshots;
        }

        public bool EnqueueRunRecipeEvent(
            string key,
            int dueTick,
            string recipeId,
            string sourceRecipeId,
            string stationIdValue,
            string verbIdValue,
            string situationIdValue,
            string stageKey)
        {
            return _pendingEventQueue.Enqueue(new PendingEvent
            {
                key = key ?? string.Empty,
                dueTick = Mathf.Max(CurrentSimulationTick, dueTick),
                type = PendingEventTypes.RunRecipe,
                recipeId = recipeId ?? string.Empty,
                sourceRecipeId = sourceRecipeId ?? string.Empty,
                stationId = stationIdValue ?? string.Empty,
                verbId = verbIdValue ?? string.Empty,
                situationId = situationIdValue ?? string.Empty,
                stageKey = stageKey ?? string.Empty
            });
        }

        public bool TryConsumeInduceThrottle(
            RecipeInduceDefinition induceDefinition,
            string sourceRecipeId,
            string targetRecipeId,
            int induceIndex,
            string sourceInstanceId,
            string sourceSituationId)
        {
            return _induceThrottleState.TryConsume(
                induceDefinition,
                sourceRecipeId,
                targetRecipeId,
                induceIndex,
                sourceInstanceId,
                sourceSituationId,
                _worldElapsedSec);
        }

        private bool ExecutePendingEvent(PendingEvent pendingEvent)
        {
            if (pendingEvent == null || string.IsNullOrWhiteSpace(pendingEvent.type))
            {
                return true;
            }

            if (pendingEvent.type.Equals(PendingEventTypes.RunRecipe, StringComparison.Ordinal))
            {
                return ExecuteRunRecipePendingEvent(pendingEvent);
            }

            return true;
        }

        private bool ExecuteRunRecipePendingEvent(PendingEvent pendingEvent)
        {
            if (pendingEvent == null || string.IsNullOrWhiteSpace(pendingEvent.recipeId))
            {
                return true;
            }

            var targetStation = stations.FirstOrDefault(item =>
                item != null && string.Equals(item.StationId, pendingEvent.stationId, StringComparison.Ordinal));
            if (targetStation == null && !string.IsNullOrWhiteSpace(pendingEvent.verbId))
            {
                targetStation = stations.FirstOrDefault(item =>
                    item != null && string.Equals(item.VerbId, pendingEvent.verbId, StringComparison.Ordinal));
            }

            if (targetStation == null)
            {
                return true;
            }

            return targetStation.TryStartQueuedLegacyRecipe(
                pendingEvent.recipeId,
                pendingEvent.sourceRecipeId,
                pendingEvent.key,
                pendingEvent.situationId,
                pendingEvent.stageKey,
                pendingEvent.dueTick);
        }

        private void ApplyLoadedPayload(SaveData payload)
        {
            _isApplyingLoad = true;
            try
            {
                _seededRng?.ApplyState(payload?.rngState);
                _timeControl?.ImportState(payload?.timeControl);
                RefreshTimeControlButtonLabels();
                timePassesView?.SetPaused(IsSimulationPaused);
                _pendingMagnetSpawns.Clear();
                foreach (var station in stations)
                {
                    station.ResetForLoad();
                }

                _tableSystem.ClearAll();

                var orderedCards = BuildStableLoadedCardOrder(payload?.cards);
                if (orderedCards.Count > 0)
                {
                    _suppressMergeOnSpawn = true;
                    try
                    {
                        foreach (var entry in orderedCards)
                        {
                            var savedCard = entry.Card;
                            _tableSystem.SpawnCard(
                                savedCard.defId,
                                savedCard.position.ToUnity(),
                                savedCard.stackCount,
                                savedCard.instanceId,
                                savedCard.remainingLifetime,
                                NormalizeState(savedCard.state),
                                savedCard.sourceType,
                                savedCard.sourceId,
                                savedCard.overridesDelta);
                        }
                    }
                    finally
                    {
                        _suppressMergeOnSpawn = false;
                    }
                }

                RestoreLoadedCardSiblingOrder(orderedCards);

                if (payload?.situations != null)
                {
                    foreach (var situation in payload.situations)
                    {
                        var station = stations.FirstOrDefault(item => item.StationId == situation.stationId)
                            ?? stations.FirstOrDefault(item => item.VerbId == situation.verbId);

                        if (station == null)
                        {
                            continue;
                        }

                        station.RestoreRunningSituation(new RunningSituation
                        {
                            stationId = situation.stationId,
                            verbId = situation.verbId,
                            situationId = situation.situationId,
                            currentPhaseId = situation.currentPhaseId,
                            phaseTicksDone = situation.phaseTicksDone,
                            slotCardInstanceIds = situation.slotCardInstanceIds != null
                                ? new List<string>(situation.slotCardInstanceIds)
                                : new List<string>(),
                            progress = situation.progress,
                            duration = situation.duration,
                            tickSec = situation.tickSec,
                            totalTicks = situation.totalTicks,
                            ticksDone = situation.ticksDone,
                            elapsedSec = situation.elapsedSec,
                            nextTickTime = situation.nextTickTime,
                            counters = situation.counters != null
                                ? new Dictionary<string, int>(situation.counters, StringComparer.Ordinal)
                                : new Dictionary<string, int>(StringComparer.Ordinal),
                            committedStageKeys = situation.committedStageKeys != null
                                ? new List<string>(situation.committedStageKeys)
                                : new List<string>(),
                            runningPhase = situation.runningPhase,
                            baseRecipeId = situation.baseRecipeId ?? string.Empty,
                            resolveRecipeId = situation.resolveRecipeId ?? string.Empty,
                            linkedQueue = situation.linkedQueue != null
                                ? new List<string>(situation.linkedQueue)
                                : new List<string>(),
                            altLocked = situation.altLocked,
                            aborted = situation.aborted,
                            locked = situation.locked
                        });
                    }
                }

                _progressionSystem?.ApplySavePayload(payload?.progression ?? new ProgressionSave());
                _worldElapsedSec = Mathf.Max(0f, payload != null ? payload.worldElapsedSec : 0f);
                _simulationTick = Mathf.Max(0, payload != null ? payload.eventQueueTick : 0);
                _pendingEventQueue.ImportState(payload?.pendingEvents, payload?.executedEventKeys);
                _induceThrottleState.ImportState(payload?.induceGlobalCountsByKey, payload?.induceCooldownUntilByKey);
                _worldLoopSystem?.ApplySaveState(payload?.worldState);
                _worldCycleCount = Mathf.Max(0, payload?.worldState != null ? payload.worldState.cycleCount : _worldCycleCount);
                _deckManager?.ImportState(payload?.decks);
                _influenceMergeSystem?.ApplySaveState(payload != null ? payload.influenceMergeScanCountdownSec : -1f);
                _runLoopSystem?.ApplySaveData(payload, _worldCycleCount);
                RefreshEndingOverlay();
                _isLossFrozen = HasTableTag("loss") || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);
                UpdateTimeMarkerText();
                RefreshLegacySelectionPanel(forceRefresh: true);
            }
            finally
            {
                _isApplyingLoad = false;
            }
        }

        private string NormalizeState(string state)
        {
            if (string.IsNullOrWhiteSpace(state))
            {
                return CardRuntimeState.Idle;
            }

            if (state.Equals("table", StringComparison.OrdinalIgnoreCase))
            {
                return CardRuntimeState.Idle;
            }

            if (state.Equals("slot", StringComparison.OrdinalIgnoreCase))
            {
                return CardRuntimeState.InSlot;
            }

            if (state.Equals("locked", StringComparison.OrdinalIgnoreCase))
            {
                return CardRuntimeState.Locked;
            }

            if (state.Equals(CardRuntimeState.Dragging, StringComparison.OrdinalIgnoreCase))
            {
                return CardRuntimeState.Idle;
            }

            return state;
        }

        private int? ResolveCardZOrderForSave(CardInstance card)
        {
            if (card == null
                || !_cardViews.TryGetValue(card.instanceId, out var view)
                || view == null
                || view.RectTransform == null)
            {
                return 0;
            }

            var siblingIndex = view.RectTransform.GetSiblingIndex();
            if (view.RectTransform.parent == CardLayer || CardLayer == null)
            {
                return siblingIndex;
            }

            return CardLayer.childCount + siblingIndex + 1;
        }

        private static List<SavedCardLoadEntry> BuildStableLoadedCardOrder(IReadOnlyList<CardSave> cards)
        {
            var ordered = new List<SavedCardLoadEntry>();
            if (cards == null)
            {
                return ordered;
            }

            for (var index = 0; index < cards.Count; index += 1)
            {
                var card = cards[index];
                if (card == null)
                {
                    continue;
                }

                var effectiveZOrder = card.zOrder ?? index;
                ordered.Add(new SavedCardLoadEntry(card, index, effectiveZOrder));
            }

            ordered.Sort((left, right) =>
            {
                var zCompare = left.EffectiveZOrder.CompareTo(right.EffectiveZOrder);
                if (zCompare != 0)
                {
                    return zCompare;
                }

                var sourceCompare = left.SourceIndex.CompareTo(right.SourceIndex);
                if (sourceCompare != 0)
                {
                    return sourceCompare;
                }

                return string.CompareOrdinal(left.Card.instanceId, right.Card.instanceId);
            });

            return ordered;
        }

        private void RestoreLoadedCardSiblingOrder(IReadOnlyList<SavedCardLoadEntry> orderedCards)
        {
            if (orderedCards == null || orderedCards.Count == 0 || CardLayer == null)
            {
                return;
            }

            var siblingIndex = 0;
            foreach (var entry in orderedCards)
            {
                if (!_cardViews.TryGetValue(entry.Card.instanceId, out var view)
                    || view == null
                    || view.RectTransform == null
                    || view.RectTransform.parent != CardLayer)
                {
                    continue;
                }

                var maxIndex = Mathf.Max(0, CardLayer.childCount - 1);
                view.RectTransform.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, maxIndex));
                siblingIndex += 1;
            }
        }

        private bool TryApplyPendingMagnetSpawn(CardView cardView, PendingMagnetSpawn pendingSpawn)
        {
            if (cardView == null || pendingSpawn == null)
            {
                return false;
            }

            var preferredTarget = NormalizeMagnetTarget(pendingSpawn.preferredTarget);
            var fallbackPosition = pendingSpawn.fallbackPosition;
            var candidates = new List<MagnetCandidate>();

            var tableBias = preferredTarget.Equals("table", StringComparison.Ordinal) ? -10 : 0;
            candidates.Add(new MagnetCandidate
            {
                kind = MagnetTargetKind.Tabletop,
                targetId = "table",
                position = fallbackPosition,
                isAvailable = true,
                priorityBias = tableBias,
                reason = "table fallback"
            });

            if (pendingSpawn.stationRect != null)
            {
                var outputPosition = GetStationOutputPoint(pendingSpawn.stationRect, pendingSpawn.laneIndex);
                var outputBias = preferredTarget.Equals("stationOutput", StringComparison.Ordinal) ? -10 : 0;
                candidates.Add(new MagnetCandidate
                {
                    kind = MagnetTargetKind.Output,
                    targetId = "stationOutput",
                    position = outputPosition,
                    isAvailable = true,
                    priorityBias = outputBias,
                    reason = "station output lane"
                });

                if (!string.IsNullOrWhiteSpace(pendingSpawn.preferredSlotId)
                    && TryFindSlotView(pendingSpawn.stationRect, pendingSpawn.preferredSlotId, out var slotView))
                {
                    var slotPosition = GetRandomTablePositionNear(slotView.CardAnchor, 18f);
                    var canAccept = slotView.CurrentCard == null && slotView.CanAcceptCard(cardView);
                    candidates.Add(new MagnetCandidate
                    {
                        kind = MagnetTargetKind.Slot,
                        targetId = pendingSpawn.preferredSlotId,
                        position = slotPosition,
                        context = slotView,
                        isAvailable = canAccept,
                        priorityBias = -10,
                        reason = canAccept ? "slot available" : "slot unavailable"
                    });
                }
            }

            var request = new MagnetRequest
            {
                source = $"spawn:{cardView.Instance.sourceType}",
                anchor = fallbackPosition,
                candidates = candidates
            };

            return ResolveAndApplyMagnetPlacement(cardView, request, pendingSpawn.allowMerge);
        }

        private void AppendSlotMagnetCandidates(
            CardView cardView,
            Vector2 anchor,
            List<MagnetCandidate> candidates)
        {
            if (cardView == null || candidates == null || CardLayer == null)
            {
                return;
            }

            var magnetRadius = Mathf.Max(16f, slotDropMagnetRadiusPx);
            foreach (var station in stations)
            {
                if (station == null || station.IsRunning)
                {
                    continue;
                }

                var slotViews = station.GetComponentsInChildren<SlotView>(true);
                foreach (var slotView in slotViews)
                {
                    if (slotView == null || slotView.Definition == null)
                    {
                        continue;
                    }

                    var slotAnchor = slotView.CardAnchor != null
                        ? slotView.CardAnchor
                        : slotView.transform as RectTransform;
                    if (slotAnchor == null)
                    {
                        continue;
                    }

                    var slotWorld = slotAnchor.TransformPoint(slotAnchor.rect.center);
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                            CardLayer,
                            RectTransformUtility.WorldToScreenPoint(null, slotWorld),
                            null,
                            out var slotLocal))
                    {
                        continue;
                    }

                    var distance = Vector2.Distance(anchor, slotLocal);
                    if (distance > magnetRadius)
                    {
                        continue;
                    }

                    var canAccept = slotView.CanAcceptCard(cardView);
                    candidates.Add(new MagnetCandidate
                    {
                        kind = MagnetTargetKind.Slot,
                        targetId = slotView.Definition.id,
                        position = slotLocal,
                        context = slotView,
                        isAvailable = canAccept,
                        priorityBias = canAccept ? -4 : 0,
                        distanceHint = distance,
                        reason = canAccept
                            ? $"slot magnet ({distance:0.#}/{magnetRadius:0.#})"
                            : $"slot reject ({distance:0.#}/{magnetRadius:0.#})"
                    });
                }
            }
        }

        private bool ResolveAndApplyMagnetPlacement(
            CardView cardView,
            MagnetRequest request,
            bool allowMerge)
        {
            if (cardView == null)
            {
                return false;
            }

            _lastMagnetDecision = _magnetPipeline.Resolve(request);
            if (_lastMagnetDecision == null || !_lastMagnetDecision.hasTarget)
            {
                PlaceCardViewOnTable(cardView, request != null ? request.anchor : cardView.RectTransform.anchoredPosition, allowMerge);
                return false;
            }

            if (_lastMagnetDecision.kind == MagnetTargetKind.Slot
                && _lastMagnetDecision.context is SlotView slotView
                && slotView != null
                && slotView.CurrentCard == null
                && TryAssignCardToSlot(slotView, cardView))
            {
                cardView.transform.SetAsLastSibling();
                return true;
            }

            PlaceCardViewOnTable(cardView, _lastMagnetDecision.position, allowMerge);
            return true;
        }

        private bool TryFindSlotView(RectTransform stationRect, string slotId, out SlotView slotView)
        {
            slotView = null;
            if (stationRect == null || string.IsNullOrWhiteSpace(slotId))
            {
                return false;
            }

            foreach (var station in stations)
            {
                if (station == null || station.transform != stationRect)
                {
                    continue;
                }

                var slots = station.GetComponentsInChildren<SlotView>(true);
                foreach (var candidate in slots)
                {
                    if (candidate?.Definition == null)
                    {
                        continue;
                    }

                    if (string.Equals(candidate.Definition.id, slotId, StringComparison.Ordinal))
                    {
                        slotView = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        private void PlaceCardViewOnTable(CardView cardView, Vector2 desiredPosition, bool allowMerge)
        {
            if (cardView == null || !_tableSystem.TryGetCard(cardView.Instance.instanceId, out var instance))
            {
                return;
            }

            if (CardLayer == null)
            {
                return;
            }

            if (cardView.CurrentSlot != null)
            {
                cardView.CurrentSlot.ClearCardReference(cardView);
                cardView.SetCurrentSlot(null);
            }

            var cardSize = GetCardSize(cardView);
            cardView.SetLocked(false);
            _tableSystem.SetCardState(instance.instanceId, CardRuntimeState.Idle);

            var rect = cardView.RectTransform;
            rect.SetParent(CardLayer, false);
            rect.SetAsLastSibling();

            if (allowMerge)
            {
                var merged = TryAutoMerge(cardView, desiredPosition, cardSize);
                if (merged)
                {
                    return;
                }
            }

            var finalPosition = ResolveTablePosition(desiredPosition, cardSize, instance.instanceId);
            rect.anchoredPosition = finalPosition;
            _tableSystem.SetCardPosition(instance.instanceId, finalPosition);
        }

        private bool TryAutoMerge(CardView sourceView, Vector2 dropPosition, Vector2 sourceSize)
        {
            if (sourceView == null || !_tableSystem.TryGetCard(sourceView.Instance.instanceId, out var source))
            {
                return false;
            }

            if (!_content.ResolveCardLikeAsCardDefinition(source.defId, out var definition) || !definition.stackable)
            {
                return false;
            }

            var sourceInstanceId = source.instanceId;
            var candidates = _tableSystem.AllCards
                .Where(card =>
                    card.instanceId != sourceInstanceId
                    && card.defId == source.defId
                    && card.state == CardRuntimeState.Idle)
                .OrderBy(card => Vector2.Distance(dropPosition, card.position))
                .ToList();

            var mergedAny = false;
            foreach (var candidate in candidates)
            {
                var distance = Vector2.Distance(dropPosition, candidate.position);
                if (distance > autoMergeRadiusPx)
                {
                    break;
                }

                if (_tableSystem.TryMergeStacks(candidate.instanceId, sourceInstanceId, out var movedCount) && movedCount > 0)
                {
                    mergedAny = true;
                }

                if (!_tableSystem.TryGetCard(sourceInstanceId, out source))
                {
                    return true;
                }
            }

            if (!mergedAny)
            {
                return false;
            }

            if (!_tableSystem.TryGetCard(sourceInstanceId, out _))
            {
                return true;
            }

            var overflowPosition = ResolveTablePosition(dropPosition + new Vector2(28f, -24f), sourceSize, sourceInstanceId);
            _tableSystem.SetCardPosition(sourceInstanceId, overflowPosition);
            if (_cardViews.TryGetValue(sourceInstanceId, out var overflowView))
            {
                overflowView.RectTransform.SetParent(CardLayer, false);
                overflowView.RectTransform.anchoredPosition = overflowPosition;
                overflowView.RectTransform.SetAsLastSibling();
            }

            return true;
        }

        private Vector2 ResolveTablePosition(Vector2 desiredPosition, Vector2 cardSize, string ignoreInstanceId)
        {
            var snapped = enableGridSnap ? SnapToGrid(desiredPosition) : desiredPosition;
            var clamped = ClampToTableBounds(snapped, cardSize);
            if (!avoidOverlap)
            {
                return clamped;
            }

            return FindNearestFreePosition(clamped, cardSize, ignoreInstanceId);
        }

        private Vector2 SnapToGrid(Vector2 position)
        {
            var step = Mathf.Max(1f, gridSizePx);
            return new Vector2(
                Mathf.Round(position.x / step) * step,
                Mathf.Round(position.y / step) * step);
        }

        private Vector2 ClampToTableBounds(Vector2 position, Vector2 cardSize)
        {
            var table = CardLayer;
            if (table == null)
            {
                return position;
            }

            var rect = table.rect;
            var halfWidth = Mathf.Max(10f, cardSize.x * 0.5f);
            var halfHeight = Mathf.Max(10f, cardSize.y * 0.5f);

            return new Vector2(
                Mathf.Clamp(position.x, rect.xMin + halfWidth, rect.xMax - halfWidth),
                Mathf.Clamp(position.y, rect.yMin + halfHeight, rect.yMax - halfHeight));
        }

        private Vector2 FindNearestFreePosition(Vector2 startPosition, Vector2 cardSize, string ignoreInstanceId)
        {
            if (!WouldOverlap(startPosition, cardSize, ignoreInstanceId))
            {
                return startPosition;
            }

            for (var index = 1; index <= 180; index += 1)
            {
                var angle = index * 0.65f;
                var radius = overlapStepPx * Mathf.Sqrt(index);
                var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                var candidate = startPosition + offset;
                candidate = enableGridSnap ? SnapToGrid(candidate) : candidate;
                candidate = ClampToTableBounds(candidate, cardSize);

                if (!WouldOverlap(candidate, cardSize, ignoreInstanceId))
                {
                    return candidate;
                }
            }

            return startPosition;
        }

        private bool WouldOverlap(Vector2 candidatePosition, Vector2 cardSize, string ignoreInstanceId)
        {
            var candidateRect = BuildRect(candidatePosition, cardSize);

            foreach (var card in _tableSystem.AllCards)
            {
                if (card.instanceId == ignoreInstanceId)
                {
                    continue;
                }

                if (card.state != CardRuntimeState.Idle && card.state != CardRuntimeState.Dragging)
                {
                    continue;
                }

                var otherSize = GetCardSize(card.instanceId);
                var otherRect = BuildRect(card.position, otherSize);
                if (candidateRect.Overlaps(otherRect))
                {
                    return true;
                }
            }

            return false;
        }

        private Rect BuildRect(Vector2 center, Vector2 size)
        {
            var width = Mathf.Max(8f, size.x);
            var height = Mathf.Max(8f, size.y);
            return new Rect(
                center.x - width * 0.5f,
                center.y - height * 0.5f,
                width,
                height);
        }

        private Vector2 GetCardSize(CardView view)
        {
            if (view == null || view.RectTransform == null)
            {
                return new Vector2(132f, 176f);
            }

            var rectSize = view.RectTransform.rect.size;
            if (rectSize.x <= 1f || rectSize.y <= 1f)
            {
                rectSize = view.RectTransform.sizeDelta;
            }

            if (rectSize.x <= 1f || rectSize.y <= 1f)
            {
                return new Vector2(132f, 176f);
            }

            return rectSize;
        }

        private Vector2 GetCardSize(string instanceId)
        {
            return _cardViews.TryGetValue(instanceId, out var view)
                ? GetCardSize(view)
                : new Vector2(132f, 176f);
        }

        private Vector2 GetStationLanePoint(RectTransform stationRect, bool outputLane, int index)
        {
            if (stationRect == null || CardLayer == null)
            {
                return GetRandomTablePosition();
            }

            var laneX = outputLane
                ? stationRect.rect.xMax + 26f
                : stationRect.rect.xMin - 26f;

            var laneWorld = stationRect.TransformPoint(new Vector3(laneX, stationRect.rect.center.y, 0f));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                CardLayer,
                RectTransformUtility.WorldToScreenPoint(null, laneWorld),
                null,
                out var laneLocal);

            var column = index % 3;
            var row = index / 3;
            var direction = outputLane ? 1f : -1f;
            laneLocal += new Vector2(direction * column * 36f, -row * 48f);

            return ResolveTablePosition(laneLocal, new Vector2(132f, 176f), string.Empty);
        }

        private Vector2 GetStarterSpawnPosition(string definitionId)
        {
            if (_tableSystem == null || string.IsNullOrWhiteSpace(definitionId))
            {
                return GetRandomTablePosition();
            }

            CardInstance anchor = null;
            foreach (var card in _tableSystem.AllCards)
            {
                if (!card.defId.Equals(definitionId, StringComparison.Ordinal) || card.state != CardRuntimeState.Idle)
                {
                    continue;
                }

                anchor = card;
                break;
            }

            if (anchor == null)
            {
                return GetRandomTablePosition();
            }

            var offsetRadius = Mathf.Max(6f, autoMergeRadiusPx * 0.25f);
            var offset = NextInsideUnitCircle() * offsetRadius;
            var target = anchor.position + offset;
            return ResolveTablePosition(target, new Vector2(132f, 176f), string.Empty);
        }

        private float NextFloatInRange(float minInclusive, float maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }

            return minInclusive + EnsureRng().NextFloat() * (maxExclusive - minInclusive);
        }

        private Vector2 NextInsideUnitCircle()
        {
            var angle = NextFloatInRange(0f, Mathf.PI * 2f);
            var radius = Mathf.Sqrt(NextFloatInRange(0f, 1f));
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        private SeededRng EnsureRng()
        {
            _seededRng ??= new SeededRng(1);
            return _seededRng;
        }

        private string BuildCardInfoText(CardInstance instance, CardDefinition definition)
        {
            var builder = new StringBuilder(256);
            builder.AppendLine(definition.label);

            var tags = definition.tags != null && definition.tags.Count > 0
                ? string.Join(", ", definition.tags)
                : "none";
            builder.AppendLine($"Tags: {tags}");

            var aspects = instance != null
                ? instance.GetEffectiveAspects(_content)
                : new Dictionary<string, int>(StringComparer.Ordinal);
            builder.AppendLine(BuildTooltipAspectsSection(
                aspects,
                aspectId => ShouldHideAspect(definition, aspectId)));

            if (definition.lifetimeSec > 0f)
            {
                builder.AppendLine($"Lifetime: {Mathf.Max(0f, instance.remainingLifetime):0.#}s");
            }
            else
            {
                builder.AppendLine("Lifetime: permanent");
            }

            if (instance.stackCount > 1)
            {
                builder.AppendLine($"Stack: {instance.stackCount}");
            }

            builder.AppendLine($"State: {instance.state}");

            if (!string.IsNullOrWhiteSpace(instance.sourceType) || !string.IsNullOrWhiteSpace(instance.sourceId))
            {
                var source = $"{instance.sourceType}:{instance.sourceId}".Trim(':');
                builder.AppendLine($"Source: {source}");
            }

            return builder.ToString().TrimEnd();
        }

        private static string BuildTooltipAspectsSection(
            IReadOnlyDictionary<string, int> aspects,
            Func<string, bool> shouldHideAspect)
        {
            if (aspects == null || aspects.Count == 0)
            {
                return "Aspects: none";
            }

            var aspectLines = aspects
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Value != 0)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair =>
                {
                    var valueText = shouldHideAspect != null && shouldHideAspect(pair.Key)
                        ? "???"
                        : pair.Value.ToString();
                    return $"- {pair.Key}: {valueText}";
                })
                .ToList();

            if (aspectLines.Count == 0)
            {
                return "Aspects: none";
            }

            var builder = new StringBuilder();
            builder.AppendLine("Aspects");
            foreach (var line in aspectLines)
            {
                builder.AppendLine(line);
            }

            return builder.ToString().TrimEnd();
        }

        private void ClampTooltipToScreen()
        {
            if (tooltipPanel == null)
            {
                return;
            }

            var tooltipRect = tooltipPanel.transform as RectTransform;
            if (tooltipRect == null)
            {
                return;
            }

            var parentRect = tooltipRect.parent as RectTransform;
            if (parentRect == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipRect);

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRect,
                    Input.mousePosition,
                    null,
                    out var localPoint))
            {
                localPoint = tooltipRect.anchoredPosition;
            }

            var unclamped = localPoint + tooltipPointerOffsetPx;
            var parentBounds = parentRect.rect;
            var size = tooltipRect.rect.size;
            var pivot = tooltipRect.pivot;

            var minX = parentBounds.xMin + tooltipScreenPaddingPx + (size.x * pivot.x);
            var maxX = parentBounds.xMax - tooltipScreenPaddingPx - (size.x * (1f - pivot.x));
            var minY = parentBounds.yMin + tooltipScreenPaddingPx + (size.y * pivot.y);
            var maxY = parentBounds.yMax - tooltipScreenPaddingPx - (size.y * (1f - pivot.y));

            var clampedX = minX <= maxX
                ? Mathf.Clamp(unclamped.x, minX, maxX)
                : (parentBounds.xMin + parentBounds.xMax) * 0.5f;
            var clampedY = minY <= maxY
                ? Mathf.Clamp(unclamped.y, minY, maxY)
                : (parentBounds.yMin + parentBounds.yMax) * 0.5f;

            tooltipRect.anchoredPosition = new Vector2(clampedX, clampedY);
        }

        private bool ShouldHideAspect(CardDefinition definition, string aspectId)
        {
            if (definition == null || string.IsNullOrWhiteSpace(aspectId))
            {
                return false;
            }

            var hiddenSet = definition.hiddenAspects ?? new List<string>();
            if (!hiddenSet.Contains(aspectId))
            {
                return false;
            }

            var revealByTags = definition.revealIfAnyTagsOnTable ?? new List<string>();
            if (revealByTags.Count > 0)
            {
                var tableTags = BuildTableTagSet();
                if (revealByTags.Any(tableTags.Contains))
                {
                    return false;
                }
            }

            var revealByGlobalAspects = definition.revealIfGlobalAspects ?? new Dictionary<string, int>();
            if (revealByGlobalAspects.Count > 0)
            {
                var globalAspects = _progressionSystem != null
                    ? _progressionSystem.GlobalAspects
                    : new Dictionary<string, int>();

                var satisfied = true;
                foreach (var requirement in revealByGlobalAspects)
                {
                    globalAspects.TryGetValue(requirement.Key, out var currentValue);
                    if (currentValue < requirement.Value)
                    {
                        satisfied = false;
                        break;
                    }
                }

                if (satisfied)
                {
                    return false;
                }
            }

            return true;
        }

        private HashSet<string> BuildTableTagSet()
        {
            var tagSet = new HashSet<string>(StringComparer.Ordinal);
            if (_tableSystem == null || _content == null)
            {
                return tagSet;
            }

            foreach (var card in _tableSystem.AllCards)
            {
                if (!_content.ResolveCardLike(card.defId, out var definition))
                {
                    continue;
                }

                foreach (var tag in definition.tags ?? new List<string>())
                {
                    tagSet.Add(tag);
                }
            }

            return tagSet;
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
            {
                statusText.text = message;
            }
        }

        private void EnsureTimeTextReference()
        {
            if (timeText != null)
            {
                return;
            }

            var allTexts = GetComponentsInChildren<TMP_Text>(true);
            foreach (var text in allTexts)
            {
                if (text != null && text.name.Equals("TimeText", StringComparison.OrdinalIgnoreCase))
                {
                    timeText = text;
                    break;
                }
            }

            if (timeText != null)
            {
                return;
            }

            if (statusText == null || statusText.transform.parent == null)
            {
                return;
            }

            var statusRect = statusText.rectTransform;
            var timeObject = new GameObject("TimeText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var timeRect = timeObject.GetComponent<RectTransform>();
            timeRect.SetParent(statusText.transform.parent, false);
            timeRect.anchorMin = statusRect.anchorMin;
            timeRect.anchorMax = statusRect.anchorMax;
            timeRect.pivot = statusRect.pivot;
            timeRect.anchoredPosition = statusRect.anchoredPosition + new Vector2(0f, -34f);
            timeRect.sizeDelta = new Vector2(statusRect.sizeDelta.x, Mathf.Max(30f, statusRect.sizeDelta.y - 6f));

            var timeLabel = timeObject.GetComponent<TextMeshProUGUI>();
            timeLabel.alignment = TextAlignmentOptions.Left;
            timeLabel.color = new Color(0.84f, 0.9f, 0.98f, 0.98f);
            timeLabel.textWrappingMode = TextWrappingModes.NoWrap;
            timeLabel.enableAutoSizing = true;
            timeLabel.fontSizeMin = 10f;
            timeLabel.fontSizeMax = 20f;
            timeLabel.overflowMode = TextOverflowModes.Overflow;
            timeLabel.margin = new Vector4(8f, 4f, 8f, 4f);
            timeLabel.raycastTarget = false;
            timeText = timeLabel;
        }

        private void EnsureTimeControlButtons()
        {
            var buttonsRow = ResolveButtonsRowRect();
            if (buttonsRow == null)
            {
                return;
            }

            if (pauseButton == null)
            {
                pauseButton = CreateTimeControlButton(buttonsRow, "PauseButton", "Pause");
            }
            else
            {
                pauseButton.transform.SetParent(buttonsRow, false);
            }

            if (speedButton == null)
            {
                speedButton = CreateTimeControlButton(buttonsRow, "SpeedButton", "1×");
            }
            else
            {
                speedButton.transform.SetParent(buttonsRow, false);
            }

            EnsureSpeedIndicatorLabel(buttonsRow);

            if (resetButton == null)
            {
                resetButton = CreateTimeControlButton(buttonsRow, "ResetButton", "Reset");
            }
            else
            {
                resetButton.transform.SetParent(buttonsRow, false);
            }
        }

        private RectTransform ResolveButtonsRowRect()
        {
            var knownButtons = new[] { spawnStarterButton, saveButton, loadButton, reloadContentButton, resetButton };
            foreach (var button in knownButtons)
            {
                if (button != null && button.transform.parent is RectTransform parentRect)
                {
                    return parentRect;
                }
            }

            var rootRect = statusText != null
                ? statusText.transform.parent as RectTransform
                : tableArea;
            if (rootRect == null)
            {
                return null;
            }

            var existing = rootRect
                .GetComponentsInChildren<RectTransform>(true)
                .FirstOrDefault(item => item.name.Equals("ButtonsRow", StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                return existing;
            }

            var rowObject = new GameObject(
                "ButtonsRow",
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup),
                typeof(ContentSizeFitter));
            var rowRect = rowObject.GetComponent<RectTransform>();
            rowRect.SetParent(rootRect, false);
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(0f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = Vector2.zero;
            rowRect.sizeDelta = Vector2.zero;

            var layout = rowObject.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(0, 0, 0, 0);

            var fitter = rowObject.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            return rowRect;
        }

        private static Button CreateTimeControlButton(RectTransform parent, string name, string label)
        {
            var buttonObject = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            var rect = buttonObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(96f, 32f);

            var layout = buttonObject.GetComponent<LayoutElement>();
            layout.minWidth = 80f;
            layout.preferredWidth = 96f;
            layout.minHeight = 28f;
            layout.preferredHeight = 32f;
            layout.flexibleWidth = 0f;
            layout.flexibleHeight = 0f;

            var image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.24f, 0.31f, 0.42f, 0.95f);
            image.raycastTarget = true;

            var labelObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            var labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            labelRect.anchoredPosition = Vector2.zero;
            labelRect.sizeDelta = Vector2.zero;

            var labelText = labelObject.GetComponent<TextMeshProUGUI>();
            labelText.text = label;
            labelText.alignment = TextAlignmentOptions.Center;
            labelText.textWrappingMode = TextWrappingModes.NoWrap;
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = 10f;
            labelText.fontSizeMax = 22f;
            labelText.overflowMode = TextOverflowModes.Overflow;
            labelText.margin = new Vector4(8f, 6f, 8f, 6f);
            labelText.color = new Color(0.95f, 0.95f, 0.95f, 1f);
            labelText.raycastTarget = false;

            return buttonObject.GetComponent<Button>();
        }

        private void EnsureSpeedIndicatorLabel(RectTransform parent)
        {
            if (parent == null)
            {
                return;
            }

            if (speedIndicatorText == null)
            {
                speedIndicatorText = parent.GetComponentsInChildren<TMP_Text>(true)
                    .FirstOrDefault(item => item != null && item.name.Equals("SpeedIndicatorText", StringComparison.Ordinal));
            }

            if (speedIndicatorText == null)
            {
                var textObject = new GameObject(
                    "SpeedIndicatorText",
                    typeof(RectTransform),
                    typeof(TextMeshProUGUI),
                    typeof(LayoutElement));
                var rect = textObject.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(112f, 32f);

                var layout = textObject.GetComponent<LayoutElement>();
                layout.minWidth = 104f;
                layout.preferredWidth = 112f;
                layout.minHeight = 28f;
                layout.preferredHeight = 32f;
                layout.flexibleWidth = 0f;
                layout.flexibleHeight = 0f;

                speedIndicatorText = textObject.GetComponent<TextMeshProUGUI>();
                speedIndicatorText.alignment = TextAlignmentOptions.Center;
                speedIndicatorText.textWrappingMode = TextWrappingModes.NoWrap;
                speedIndicatorText.enableAutoSizing = true;
                speedIndicatorText.fontSizeMin = 10f;
                speedIndicatorText.fontSizeMax = 20f;
                speedIndicatorText.overflowMode = TextOverflowModes.Overflow;
                speedIndicatorText.margin = new Vector4(6f, 4f, 6f, 4f);
                speedIndicatorText.color = new Color(0.86f, 0.93f, 0.99f, 0.98f);
                speedIndicatorText.raycastTarget = false;
            }
            else if (speedIndicatorText.transform.parent != parent)
            {
                speedIndicatorText.transform.SetParent(parent, false);
            }
        }

        private void RefreshTimeControlButtonLabels()
        {
            if (_timeControl == null)
            {
                return;
            }

            SetButtonLabel(pauseButton, _timeControl.IsPaused ? "Resume" : "Pause");
            var speedText = FormatSpeedScale(_timeControl.CurrentScale);
            SetButtonLabel(speedButton, speedText);
            if (speedIndicatorText != null)
            {
                speedIndicatorText.text = $"Speed {speedText}";
            }
        }

        internal static string FormatSpeedScale(float scale)
        {
            var clamped = Mathf.Max(0f, scale);
            var rounded = Mathf.Round(clamped);
            if (Mathf.Abs(clamped - rounded) <= 0.001f)
            {
                return $"{Mathf.Max(0, Mathf.RoundToInt(rounded))}×";
            }

            return $"{clamped:0.#}×";
        }

        private static void SetButtonLabel(Button button, string text)
        {
            if (button == null)
            {
                return;
            }

            var labelText = button.GetComponentInChildren<TMP_Text>(true);
            if (labelText != null)
            {
                labelText.text = text;
            }
        }

        private void UpdateTimeMarkerText()
        {
            if (timeText == null)
            {
                return;
            }

            var daySec = Mathf.Max(1f, dayDurationSec);
            var elapsed = Mathf.Max(0f, _worldElapsedSec);
            var dayIndex = Mathf.FloorToInt(elapsed / daySec) + 1;
            var secondsIntoDay = elapsed - (dayIndex - 1) * daySec;
            timeText.text = $"Day {dayIndex} | {secondsIntoDay:00.0}/{daySec:0.#}s";
        }

        private void HandleRunLoopEndingTriggered(EndingDefinition ending)
        {
            RefreshEndingOverlay();
            if (ending == null)
            {
                SetStatus("Run ended.");
                return;
            }

            var title = string.IsNullOrWhiteSpace(ending.title) ? ending.id : ending.title;
            SetStatus($"Ending reached: {title}");
        }

        private void SpawnLegacyStarterCard(string definitionId, int count)
        {
            var normalizedCount = Mathf.Max(1, count);
            for (var index = 0; index < normalizedCount; index += 1)
            {
                SpawnCard(
                    definitionId,
                    GetStarterSpawnPosition(definitionId),
                    sourceType: "legacy",
                    sourceId: _runLoopSystem != null ? _runLoopSystem.CurrentLegacyId : "legacy");
            }
        }

        public void ResetToInitialState()
        {
            if (!_isInitialized
                || _tableSystem == null
                || _runLoopSystem == null
                || _worldLoopSystem == null
                || _deckManager == null)
            {
                return;
            }

            var preferredLegacyId = _runLoopSystem.CurrentLegacyId;
            _pendingMagnetSpawns.Clear();
            foreach (var station in stations)
            {
                station?.ResetForLoad();
            }

            var resetResult = DemoResetSystem.ResetToInitialState(
                _content,
                _tableSystem,
                _progressionSystem,
                _pendingEventQueue,
                _induceThrottleState,
                _deckManager,
                _worldLoopSystem,
                _runLoopSystem,
                _influenceMergeSystem,
                _seededRng,
                preferredLegacyId,
                SpawnLegacyStarterCard,
                startRunImmediately: false);

            _simulationTick = 0;
            _worldElapsedSec = 0f;
            _worldCycleCount = Mathf.Max(0, resetResult.worldCycleCount);
            _timeControl?.ImportState(new TimeControlSave
            {
                paused = false,
                speedIndex = 0
            });
            RefreshTimeControlButtonLabels();
            timePassesView?.SetPaused(IsSimulationPaused);
            endingOverlayPanel?.ResetDisplayState();
            RefreshEndingOverlay();
            _isLossFrozen = HasTableTag("loss") || (_runLoopSystem != null && _runLoopSystem.IsEndingActive);
            UpdateTimeMarkerText();
            RefreshLegacySelectionPanel(forceRefresh: true);
            SetStatus("Run reset. Select a legacy to begin.");
        }

        private void HandleEndingRestartRequested()
        {
            ResetToInitialState();
        }

        private void HandleEndingBackRequested()
        {
            SetStatus("Ending summary hidden.");
        }

        private void RefreshEndingOverlay()
        {
            if (endingOverlayPanel == null)
            {
                return;
            }

            if (_runLoopSystem != null && _runLoopSystem.IsEndingActive)
            {
                endingOverlayPanel.Present(_runLoopSystem.GetCurrentEnding());
                return;
            }

            endingOverlayPanel.ResetDisplayState();
        }

        private void TryStartLegacyFromSelection(string legacyId)
        {
            if (_runLoopSystem == null || string.IsNullOrWhiteSpace(legacyId))
            {
                return;
            }

            if (!_runLoopSystem.StartRun(legacyId, _worldCycleCount, SpawnLegacyStarterCard))
            {
                return;
            }

            if (_content != null && _content.TryGetLegacy(legacyId, out var legacy))
            {
                var title = string.IsNullOrWhiteSpace(legacy.title) ? legacy.id : legacy.title;
                SetStatus($"Legacy selected: {title}");
            }
            else
            {
                SetStatus("Legacy selected.");
            }

            RefreshLegacySelectionPanel(forceRefresh: true);
        }

        private void RefreshLegacySelectionPanel(bool forceRefresh = false)
        {
            if (_runLoopSystem == null || _content == null)
            {
                return;
            }

            var panelRoot = EnsureLegacySelectionPanelRoot();
            if (panelRoot == null)
            {
                return;
            }

            var shouldShow = _runLoopSystem.State == RunState.SelectingLegacy;
            if (panelRoot.gameObject.activeSelf != shouldShow)
            {
                panelRoot.gameObject.SetActive(shouldShow);
            }

            if (!shouldShow)
            {
                _legacySelectionPanelVisible = false;
                return;
            }

            if (forceRefresh || _legacySelectionEntries.Count == 0)
            {
                RebuildLegacySelectionEntries();
            }

            var currentLegacyId = _runLoopSystem.CurrentLegacyId ?? string.Empty;
            foreach (var entry in _legacySelectionEntries)
            {
                if (entry == null || entry.label == null || entry.background == null)
                {
                    continue;
                }

                if (!_content.TryGetLegacy(entry.legacyId, out var legacy))
                {
                    continue;
                }

                var title = string.IsNullOrWhiteSpace(legacy.title) ? legacy.id : legacy.title;
                var description = string.IsNullOrWhiteSpace(legacy.description)
                    ? "No description."
                    : legacy.description.Trim();
                var isSelected = string.Equals(entry.legacyId, currentLegacyId, StringComparison.Ordinal);
                entry.label.text = $"{title}\n<size=74%>{description}</size>";
                entry.background.color = isSelected
                    ? new Color(0.34f, 0.58f, 0.38f, 0.98f)
                    : new Color(0.19f, 0.24f, 0.32f, 0.96f);
            }

            if (!_legacySelectionPanelVisible || forceRefresh)
            {
                SetStatus("Select a legacy to begin.");
            }

            _legacySelectionPanelVisible = true;
        }

        private void RebuildLegacySelectionEntries()
        {
            if (_legacySelectionListRoot == null)
            {
                return;
            }

            foreach (var entry in _legacySelectionEntries)
            {
                if (entry?.button != null)
                {
                    entry.button.onClick.RemoveAllListeners();
                }
            }

            for (var index = _legacySelectionListRoot.childCount - 1; index >= 0; index -= 1)
            {
                var child = _legacySelectionListRoot.GetChild(index);
                if (child == null)
                {
                    continue;
                }

                child.SetParent(null, false);

                if (Application.isPlaying)
                {
                    Destroy(child.gameObject);
                }
                else
                {
                    DestroyImmediate(child.gameObject);
                }
            }

            _legacySelectionEntries.Clear();

            foreach (var legacy in _content.GetLegacies()
                         .Where(item => item != null && !string.IsNullOrWhiteSpace(item.id))
                         .OrderBy(item => item.id, StringComparer.Ordinal))
            {
                var entry = CreateLegacySelectionEntry(_legacySelectionListRoot, legacy.id);
                if (entry?.button == null)
                {
                    continue;
                }

                var localLegacyId = legacy.id;
                entry.button.onClick.AddListener(() => TryStartLegacyFromSelection(localLegacyId));
                _legacySelectionEntries.Add(entry);
            }
        }

        private RectTransform EnsureLegacySelectionPanelRoot()
        {
            if (_legacySelectionPanelRoot != null && _legacySelectionListRoot != null)
            {
                return _legacySelectionPanelRoot;
            }

            var root = tableArea != null ? tableArea.parent as RectTransform : transform as RectTransform;
            if (root == null)
            {
                return null;
            }

            if (_legacySelectionPanelRoot == null)
            {
                var panelObject = new GameObject("LegacySelectionPanel", typeof(RectTransform), typeof(Image));
                _legacySelectionPanelRoot = panelObject.GetComponent<RectTransform>();
                _legacySelectionPanelRoot.SetParent(root, false);
                _legacySelectionPanelRoot.anchorMin = Vector2.zero;
                _legacySelectionPanelRoot.anchorMax = Vector2.one;
                _legacySelectionPanelRoot.offsetMin = Vector2.zero;
                _legacySelectionPanelRoot.offsetMax = Vector2.zero;

                var panelImage = panelObject.GetComponent<Image>();
                panelImage.color = new Color(0f, 0f, 0f, 0.55f);
                panelImage.raycastTarget = true;

                var cardObject = new GameObject(
                    "LegacySelectionCard",
                    typeof(RectTransform),
                    typeof(Image),
                    typeof(VerticalLayoutGroup),
                    typeof(ContentSizeFitter));
                var cardRect = cardObject.GetComponent<RectTransform>();
                cardRect.SetParent(_legacySelectionPanelRoot, false);
                cardRect.anchorMin = new Vector2(0.5f, 0.5f);
                cardRect.anchorMax = new Vector2(0.5f, 0.5f);
                cardRect.pivot = new Vector2(0.5f, 0.5f);
                cardRect.sizeDelta = new Vector2(720f, 0f);

                var cardImage = cardObject.GetComponent<Image>();
                cardImage.color = new Color(0.08f, 0.12f, 0.17f, 0.98f);

                var cardLayout = cardObject.GetComponent<VerticalLayoutGroup>();
                cardLayout.padding = new RectOffset(28, 28, 24, 24);
                cardLayout.spacing = 12f;
                cardLayout.childControlWidth = true;
                cardLayout.childControlHeight = true;
                cardLayout.childForceExpandWidth = true;
                cardLayout.childForceExpandHeight = false;

                var cardFitter = cardObject.GetComponent<ContentSizeFitter>();
                cardFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                cardFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var titleObject = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                var titleRect = titleObject.GetComponent<RectTransform>();
                titleRect.SetParent(cardRect, false);
                titleRect.sizeDelta = new Vector2(0f, 44f);
                var titleLayout = titleObject.GetComponent<LayoutElement>();
                titleLayout.preferredHeight = 44f;
                var titleText = titleObject.GetComponent<TextMeshProUGUI>();
                titleText.text = "Choose Legacy";
                titleText.alignment = TextAlignmentOptions.Left;
                titleText.enableAutoSizing = true;
                titleText.fontSizeMin = 22f;
                titleText.fontSizeMax = 40f;
                titleText.color = new Color(0.94f, 0.92f, 0.86f, 1f);

                var hintObject = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                var hintRect = hintObject.GetComponent<RectTransform>();
                hintRect.SetParent(cardRect, false);
                var hintLayout = hintObject.GetComponent<LayoutElement>();
                hintLayout.preferredHeight = 32f;
                var hintText = hintObject.GetComponent<TextMeshProUGUI>();
                hintText.text = "Select one legacy to start the run.";
                hintText.alignment = TextAlignmentOptions.Left;
                hintText.enableAutoSizing = true;
                hintText.fontSizeMin = 14f;
                hintText.fontSizeMax = 24f;
                hintText.color = new Color(0.8f, 0.86f, 0.92f, 1f);

                var listObject = new GameObject(
                    "LegacyList",
                    typeof(RectTransform),
                    typeof(VerticalLayoutGroup),
                    typeof(ContentSizeFitter));
                _legacySelectionListRoot = listObject.GetComponent<RectTransform>();
                _legacySelectionListRoot.SetParent(cardRect, false);
                _legacySelectionListRoot.anchorMin = new Vector2(0f, 1f);
                _legacySelectionListRoot.anchorMax = new Vector2(1f, 1f);
                _legacySelectionListRoot.pivot = new Vector2(0.5f, 1f);
                _legacySelectionListRoot.sizeDelta = new Vector2(0f, 0f);

                var listLayout = listObject.GetComponent<VerticalLayoutGroup>();
                listLayout.spacing = 10f;
                listLayout.padding = new RectOffset(0, 0, 4, 0);
                listLayout.childControlWidth = true;
                listLayout.childControlHeight = true;
                listLayout.childForceExpandWidth = true;
                listLayout.childForceExpandHeight = false;

                var listFitter = listObject.GetComponent<ContentSizeFitter>();
                listFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                listFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            if (_legacySelectionPanelRoot != null)
            {
                _legacySelectionPanelRoot.gameObject.SetActive(false);
            }

            return _legacySelectionPanelRoot;
        }

        private static LegacySelectionEntryView CreateLegacySelectionEntry(RectTransform parent, string legacyId)
        {
            if (parent == null || string.IsNullOrWhiteSpace(legacyId))
            {
                return null;
            }

            var buttonObject = new GameObject(
                $"LegacyEntry_{legacyId}",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            var buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.SetParent(parent, false);
            buttonRect.anchorMin = new Vector2(0f, 1f);
            buttonRect.anchorMax = new Vector2(1f, 1f);
            buttonRect.pivot = new Vector2(0.5f, 1f);
            buttonRect.sizeDelta = new Vector2(0f, 78f);

            var layout = buttonObject.GetComponent<LayoutElement>();
            layout.preferredHeight = 78f;
            layout.minHeight = 72f;
            layout.flexibleWidth = 1f;

            var image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.19f, 0.24f, 0.32f, 0.96f);
            image.raycastTarget = true;

            var button = buttonObject.GetComponent<Button>();

            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.SetParent(buttonRect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(14f, 8f);
            labelRect.offsetMax = new Vector2(-14f, -8f);

            var labelText = labelObject.GetComponent<TextMeshProUGUI>();
            labelText.text = legacyId;
            labelText.alignment = TextAlignmentOptions.TopLeft;
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = 11f;
            labelText.fontSizeMax = 24f;
            labelText.textWrappingMode = TextWrappingModes.Normal;
            labelText.overflowMode = TextOverflowModes.Overflow;
            labelText.color = new Color(0.95f, 0.96f, 0.97f, 1f);
            labelText.raycastTarget = false;

            return new LegacySelectionEntryView
            {
                legacyId = legacyId,
                button = button,
                background = image,
                label = labelText
            };
        }

        private void HandleWorldLoopStateChanged(
            SeasonDefinition season,
            WorldState state,
            IReadOnlyDictionary<string, float> multipliers)
        {
            _worldCycleCount = Mathf.Max(0, state != null ? state.cycleCount : _worldCycleCount);
            if (worldPanelView == null)
            {
                timePassesView?.ApplyState(season, state);
                return;
            }

            worldPanelView.ApplyState(season, state, multipliers);
            timePassesView?.ApplyState(season, state);
        }

        private void TryAttachCardToTimePasses(CardInstance card, CardView view)
        {
            if (timePassesView == null || card == null || view == null)
            {
                return;
            }

            timePassesView.TryAttachSeasonCard(card, view);
        }

        private void OnDestroy()
        {
            if (_worldLoopSystem != null)
            {
                _worldLoopSystem.StateChanged -= HandleWorldLoopStateChanged;
            }

            if (_runLoopSystem != null)
            {
                _runLoopSystem.EndingTriggered -= HandleRunLoopEndingTriggered;
            }
        }

        public void RegisterProducedCard(string definitionId, int count)
        {
            if (_content == null || _progressionSystem == null || string.IsNullOrWhiteSpace(definitionId))
            {
                return;
            }

            if (!_content.TryGetCard(definitionId, out var definition))
            {
                return;
            }

            _progressionSystem.RegisterCardProduced(definition, Math.Max(1, count));
        }

        public void AddGlobalAspect(string aspectId, int delta)
        {
            if (_progressionSystem == null || string.IsNullOrWhiteSpace(aspectId) || delta == 0)
            {
                return;
            }

            _progressionSystem.AddGlobalAspect(aspectId, delta);
        }

        public IReadOnlyList<DeckManager.DeckStatus> GetDeckStatuses()
        {
            return _deckManager != null
                ? _deckManager.GetStatuses()
                : Array.Empty<DeckManager.DeckStatus>();
        }

        public int DrawFromDeckForSituation(
            string deckId,
            int count,
            string destination,
            RectTransform stationRect,
            string sourceId)
        {
            if (_deckManager == null || string.IsNullOrWhiteSpace(deckId) || count <= 0)
            {
                return 0;
            }

            var useStationOutput = destination != null
                && destination.Equals("stationOutput", StringComparison.OrdinalIgnoreCase);

            var spawnedCount = 0;
            var drawnCardIds = _deckManager.DrawFromDeckNow(deckId, count);
            foreach (var cardDefId in drawnCardIds)
            {
                var target = useStationOutput ? "stationOutput" : "table";
                var spawned = SpawnCardViaMagnet(
                    cardDefId,
                    target,
                    stationRect,
                    spawnedCount,
                    sourceType: "situationDeck",
                    sourceId: string.IsNullOrWhiteSpace(sourceId) ? deckId : sourceId);

                if (spawned != null)
                {
                    spawnedCount += 1;
                }
            }

            return spawnedCount;
        }

        private EndingOverlayPanel EnsureEndingOverlayPanel()
        {
            var root = tableArea != null ? tableArea.parent as RectTransform : transform as RectTransform;
            if (root == null)
            {
                return null;
            }

            var overlayObject = new GameObject("EndingOverlayPanel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(EndingOverlayPanel));
            var overlayRect = overlayObject.GetComponent<RectTransform>();
            overlayRect.SetParent(root, false);
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            var overlayImage = overlayObject.GetComponent<Image>();
            overlayImage.color = new Color(0f, 0f, 0f, 0.74f);
            overlayImage.raycastTarget = true;

            var cardObject = new GameObject("EndingCard", typeof(RectTransform), typeof(Image));
            var cardRect = cardObject.GetComponent<RectTransform>();
            cardRect.SetParent(overlayRect, false);
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(620f, 380f);

            var cardImage = cardObject.GetComponent<Image>();
            cardImage.color = new Color(0.08f, 0.1f, 0.14f, 0.98f);

            var titleObject = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            var titleRect = titleObject.GetComponent<RectTransform>();
            titleRect.SetParent(cardRect, false);
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.offsetMin = new Vector2(28f, -92f);
            titleRect.offsetMax = new Vector2(-28f, -28f);

            var titleText = titleObject.GetComponent<TextMeshProUGUI>();
            titleText.alignment = TextAlignmentOptions.TopLeft;
            titleText.enableAutoSizing = true;
            titleText.fontSizeMin = 22f;
            titleText.fontSizeMax = 42f;
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.overflowMode = TextOverflowModes.Overflow;
            titleText.margin = new Vector4(2f, 2f, 2f, 2f);
            titleText.color = new Color(0.96f, 0.93f, 0.84f, 1f);
            titleText.text = "Ending";

            var summaryObject = new GameObject("Summary", typeof(RectTransform), typeof(TextMeshProUGUI));
            var summaryRect = summaryObject.GetComponent<RectTransform>();
            summaryRect.SetParent(cardRect, false);
            summaryRect.anchorMin = new Vector2(0f, 0f);
            summaryRect.anchorMax = new Vector2(1f, 1f);
            summaryRect.pivot = new Vector2(0.5f, 0.5f);
            summaryRect.offsetMin = new Vector2(28f, 108f);
            summaryRect.offsetMax = new Vector2(-28f, -104f);

            var summaryText = summaryObject.GetComponent<TextMeshProUGUI>();
            summaryText.alignment = TextAlignmentOptions.TopLeft;
            summaryText.textWrappingMode = TextWrappingModes.Normal;
            summaryText.enableAutoSizing = true;
            summaryText.fontSizeMin = 15f;
            summaryText.fontSizeMax = 28f;
            summaryText.overflowMode = TextOverflowModes.Overflow;
            summaryText.margin = new Vector4(2f, 2f, 2f, 2f);
            summaryText.color = new Color(0.88f, 0.92f, 0.96f, 1f);
            summaryText.text = string.Empty;

            var buttonRowObject = new GameObject(
                "ButtonsRow",
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup),
                typeof(ContentSizeFitter));
            var buttonRowRect = buttonRowObject.GetComponent<RectTransform>();
            buttonRowRect.SetParent(cardRect, false);
            buttonRowRect.anchorMin = new Vector2(0f, 0f);
            buttonRowRect.anchorMax = new Vector2(1f, 0f);
            buttonRowRect.pivot = new Vector2(0.5f, 0f);
            buttonRowRect.offsetMin = new Vector2(28f, 28f);
            buttonRowRect.offsetMax = new Vector2(-28f, 84f);

            var rowLayout = buttonRowObject.GetComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 14f;
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;
            rowLayout.padding = new RectOffset(0, 0, 0, 0);

            var rowFitter = buttonRowObject.GetComponent<ContentSizeFitter>();
            rowFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            rowFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var backButton = CreateOverlayActionButton(
                buttonRowRect,
                "BackButton",
                "Back",
                new Color(0.27f, 0.31f, 0.4f, 0.98f));
            var restartButton = CreateOverlayActionButton(
                buttonRowRect,
                "RestartButton",
                "Restart Run",
                new Color(0.23f, 0.45f, 0.28f, 0.98f));

            var panel = overlayObject.GetComponent<EndingOverlayPanel>();
            panel.Configure(titleText, summaryText, restartButton, backButton);
            panel.ResetDisplayState();
            return panel;
        }

        private static Button CreateOverlayActionButton(
            RectTransform parent,
            string objectName,
            string label,
            Color backgroundColor)
        {
            var buttonObject = new GameObject(
                objectName,
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(LayoutElement));
            var buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.SetParent(parent, false);
            buttonRect.anchorMin = new Vector2(0f, 0.5f);
            buttonRect.anchorMax = new Vector2(1f, 0.5f);
            buttonRect.pivot = new Vector2(0.5f, 0.5f);
            buttonRect.sizeDelta = new Vector2(0f, 48f);

            var layout = buttonObject.GetComponent<LayoutElement>();
            layout.minHeight = 46f;
            layout.preferredHeight = 50f;
            layout.flexibleWidth = 1f;

            var buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = backgroundColor;
            buttonImage.raycastTarget = true;
            var button = buttonObject.GetComponent<Button>();

            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.SetParent(buttonRect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var labelText = labelObject.GetComponent<TextMeshProUGUI>();
            labelText.text = label;
            labelText.alignment = TextAlignmentOptions.Center;
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = 13f;
            labelText.fontSizeMax = 26f;
            labelText.textWrappingMode = TextWrappingModes.NoWrap;
            labelText.overflowMode = TextOverflowModes.Overflow;
            labelText.margin = new Vector4(8f, 6f, 8f, 6f);
            labelText.color = new Color(0.97f, 0.97f, 0.97f, 1f);
            labelText.raycastTarget = false;

            return button;
        }

        private DebugOverlayPanel EnsureDebugOverlayPanel()
        {
            var root = tableArea != null ? tableArea.parent as RectTransform : transform as RectTransform;
            if (root == null)
            {
                return null;
            }

            var panelObject = new GameObject("DebugOverlayPanel", typeof(RectTransform), typeof(Image), typeof(DebugOverlayPanel));
            var panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.SetParent(root, false);
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.pivot = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-12f, 12f);
            panelRect.sizeDelta = new Vector2(520f, 250f);

            var panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.04f, 0.07f, 0.11f, 0.78f);

            var toggleObject = new GameObject("ToggleButton", typeof(RectTransform), typeof(Image), typeof(Button));
            var toggleRect = toggleObject.GetComponent<RectTransform>();
            toggleRect.SetParent(panelRect, false);
            toggleRect.anchorMin = new Vector2(0f, 1f);
            toggleRect.anchorMax = new Vector2(0f, 1f);
            toggleRect.pivot = new Vector2(0f, 1f);
            toggleRect.anchoredPosition = new Vector2(8f, -8f);
            toggleRect.sizeDelta = new Vector2(88f, 24f);

            var toggleImage = toggleObject.GetComponent<Image>();
            toggleImage.color = new Color(0.24f, 0.33f, 0.46f, 0.92f);
            var toggleButtonRef = toggleObject.GetComponent<Button>();

            var toggleLabelObject = new GameObject("ToggleLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            var toggleLabelRect = toggleLabelObject.GetComponent<RectTransform>();
            toggleLabelRect.SetParent(toggleRect, false);
            toggleLabelRect.anchorMin = Vector2.zero;
            toggleLabelRect.anchorMax = Vector2.one;
            toggleLabelRect.sizeDelta = Vector2.zero;
            var toggleLabelRef = toggleLabelObject.GetComponent<TextMeshProUGUI>();
            toggleLabelRef.text = "Debug -";
            toggleLabelRef.alignment = TextAlignmentOptions.Center;
            toggleLabelRef.enableAutoSizing = true;
            toggleLabelRef.fontSizeMin = 10;
            toggleLabelRef.fontSizeMax = 18;
            toggleLabelRef.textWrappingMode = TextWrappingModes.NoWrap;
            toggleLabelRef.overflowMode = TextOverflowModes.Overflow;
            toggleLabelRef.margin = new Vector4(6f, 4f, 6f, 4f);

            var contentRootObject = new GameObject("ContentRoot", typeof(RectTransform));
            var contentRootRect = contentRootObject.GetComponent<RectTransform>();
            contentRootRect.SetParent(panelRect, false);
            contentRootRect.anchorMin = new Vector2(0f, 0f);
            contentRootRect.anchorMax = new Vector2(1f, 1f);
            contentRootRect.offsetMin = new Vector2(8f, 8f);
            contentRootRect.offsetMax = new Vector2(-8f, -36f);

            var contentTextObject = new GameObject("ContentText", typeof(RectTransform), typeof(TextMeshProUGUI));
            var contentTextRect = contentTextObject.GetComponent<RectTransform>();
            contentTextRect.SetParent(contentRootRect, false);
            contentTextRect.anchorMin = Vector2.zero;
            contentTextRect.anchorMax = Vector2.one;
            contentTextRect.sizeDelta = Vector2.zero;
            var contentTextRef = contentTextObject.GetComponent<TextMeshProUGUI>();
            contentTextRef.alignment = TextAlignmentOptions.TopLeft;
            contentTextRef.textWrappingMode = TextWrappingModes.NoWrap;
            contentTextRef.enableAutoSizing = true;
            contentTextRef.fontSizeMin = 9;
            contentTextRef.fontSizeMax = 16;
            contentTextRef.overflowMode = TextOverflowModes.Overflow;
            contentTextRef.margin = new Vector4(6f, 6f, 6f, 6f);
            contentTextRef.text = "Debug overlay initializing...";

            var overlay = panelObject.GetComponent<DebugOverlayPanel>();
            overlay.Configure(toggleButtonRef, toggleLabelRef, contentRootRect, contentTextRef);
            return overlay;
        }

        private static string NormalizeMagnetTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                return "table";
            }

            if (target.Equals("table", StringComparison.OrdinalIgnoreCase))
            {
                return "table";
            }

            if (target.Equals("stationOutput", StringComparison.OrdinalIgnoreCase))
            {
                return "stationOutput";
            }

            if (target.StartsWith("slot:", StringComparison.OrdinalIgnoreCase))
            {
                return $"slot:{target.Substring(5)}";
            }

            return "table";
        }

        private static string CreateMagnetSpawnInstanceId()
        {
            return $"card_{Guid.NewGuid():N}";
        }

        private void RequestReloadOutsidePlayMode()
        {
            SetStatus("Exit Play Mode, then run Tools/CultistTech/Reload Content (Editor).");
        }

        private static CardDefinition BuildMissingDefinition(string defId)
        {
            return new CardDefinition
            {
                id = defId,
                label = $"Missing:{defId}",
                description = "Missing content definition.",
                icon = "missing",
                tags = new List<string> { "missing" },
                aspects = new Dictionary<string, int>(),
                stackable = true,
                maxStack = 99,
                lifetimeSec = 0f,
                decayTo = string.Empty
            };
        }
    }
}
