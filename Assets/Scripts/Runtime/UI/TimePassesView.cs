using System;
using System.Collections.Generic;
using System.Globalization;
using CultistTech.Runtime.Content;
using CultistTech.Runtime.Model;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CultistTech.Runtime.UI
{
    [DisallowMultipleComponent]
    public sealed class TimePassesView : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text seasonText;
        [SerializeField] private TMP_Text countdownText;
        [SerializeField] private Image countdownFill;
        [SerializeField] private Image slotFrame;
        [SerializeField] private RectTransform slotAnchor;
        [SerializeField] private Button spawnCopyButton;
        [SerializeField] private GameObject pauseOverlayRoot;
        [SerializeField] private TMP_Text pauseOverlayText;
        [SerializeField] private string pauseOverlayLabel = "已暂停";
        [SerializeField] private Color slotIdleColor = new(0.62f, 0.62f, 0.62f, 0.92f);
        [SerializeField] private Color slotActiveColor = new(0.34f, 0.74f, 0.42f, 0.95f);

        private TableRoot _tableRoot;
        private ContentDatabase _content;
        private string _currentSeasonId = string.Empty;
        private string _currentSeasonLabel = string.Empty;
        private string _seasonCardInstanceId = string.Empty;
        private float _remainingSec;
        private float _durationSec = 1f;
        private float _pulseRemainingSec;
        private bool _isPaused;
        private Vector3 _baseScale = Vector3.one;

        public bool IsPauseOverlayVisible => pauseOverlayRoot != null && pauseOverlayRoot.activeSelf;

        private void Awake()
        {
            _baseScale = transform.localScale;
            if (titleText != null && string.IsNullOrWhiteSpace(titleText.text))
            {
                titleText.text = "时光流逝";
            }

            if (spawnCopyButton != null)
            {
                spawnCopyButton.onClick.RemoveListener(SpawnSeasonCopy);
                spawnCopyButton.onClick.AddListener(SpawnSeasonCopy);
            }

            EnsurePauseOverlay();
            SetPaused(paused: false);
            UpdateView();
        }

        private void OnDestroy()
        {
            if (spawnCopyButton != null)
            {
                spawnCopyButton.onClick.RemoveListener(SpawnSeasonCopy);
            }
        }

        private void Update()
        {
            if (_pulseRemainingSec <= 0f)
            {
                transform.localScale = _baseScale;
            }
            else
            {
                _pulseRemainingSec = Mathf.Max(0f, _pulseRemainingSec - Time.unscaledDeltaTime);
                var progress = 1f - (_pulseRemainingSec / 0.22f);
                var wave = Mathf.Sin(progress * Mathf.PI);
                transform.localScale = _baseScale * (1f + 0.025f * wave);
            }

            if (_tableRoot == null)
            {
                return;
            }

            var pausedNow = _tableRoot.IsSimulationPaused;
            if (pausedNow != _isPaused)
            {
                SetPaused(pausedNow);
            }
        }

        public void Initialize(TableRoot tableRoot, ContentDatabase content)
        {
            _tableRoot = tableRoot;
            _content = content;
            if (titleText != null)
            {
                titleText.text = _tableRoot != null && _tableRoot.IsChineseLanguage ? "时光流逝" : "Time Passes";
            }

            EnsurePauseOverlay();
            SetPaused(_tableRoot != null && _tableRoot.IsSimulationPaused);
            TryAttachCardById();
            UpdateView();
        }

        public void ApplyState(SeasonDefinition season, WorldState state)
        {
            var previousSeasonId = _currentSeasonId;

            _currentSeasonId = season != null ? season.id ?? string.Empty : string.Empty;
            _currentSeasonLabel = season != null
                ? LocalizeSeasonLabel(_currentSeasonId, string.IsNullOrWhiteSpace(season.label) ? _currentSeasonId : season.label)
                : string.Empty;
            _seasonCardInstanceId = state != null ? state.timePassesSeasonCardInstanceId ?? string.Empty : string.Empty;
            _remainingSec = Mathf.Max(0f, state != null ? state.remainingSec : 0f);

            if (season != null && season.durationSec > 0f)
            {
                _durationSec = Mathf.Max(1f, season.durationSec);
            }
            else if (_content != null)
            {
                _durationSec = Mathf.Max(1f, _content.GetWorld().defaultSeasonDurationSec);
            }
            else
            {
                _durationSec = 60f;
            }

            if (!string.Equals(previousSeasonId, _currentSeasonId, StringComparison.Ordinal))
            {
                _pulseRemainingSec = 0.22f;
            }

            TryAttachCardById();
            UpdateView();
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            UpdatePauseOverlay();
        }

        public void RefreshLocalization()
        {
            if (titleText != null)
            {
                titleText.text = _tableRoot != null && _tableRoot.IsChineseLanguage ? "时光流逝" : "Time Passes";
            }

            if (!string.IsNullOrWhiteSpace(_currentSeasonId))
            {
                var fallback = _currentSeasonLabel;
                if (_content != null && _content.TryGetSeasonById(_currentSeasonId, out var seasonDefinition) && seasonDefinition != null)
                {
                    fallback = string.IsNullOrWhiteSpace(seasonDefinition.label) ? _currentSeasonId : seasonDefinition.label;
                }

                _currentSeasonLabel = LocalizeSeasonLabel(_currentSeasonId, fallback);
            }

            UpdatePauseOverlay();
            UpdateView();
        }

        public bool TryAttachSeasonCard(CardInstance instance, CardView cardView)
        {
            if (instance == null || cardView == null || slotAnchor == null || _content == null)
            {
                return false;
            }

            if (!CanAcceptSeasonCard(instance.defId))
            {
                return false;
            }

            var isExpectedCard = !string.IsNullOrWhiteSpace(_seasonCardInstanceId)
                && string.Equals(_seasonCardInstanceId, instance.instanceId, StringComparison.Ordinal);
            var isTimePassesSource = string.Equals(instance.sourceType, "time_passes", StringComparison.Ordinal);
            if (!isExpectedCard && !isTimePassesSource)
            {
                return false;
            }

            cardView.transform.SetParent(slotAnchor, false);
            cardView.RectTransform.anchoredPosition = Vector2.zero;
            cardView.SetCurrentSlot(null);
            cardView.SetLocked(true);

            _seasonCardInstanceId = instance.instanceId;
            UpdateSlotFrame(active: true);
            return true;
        }

        public void HandleCardRemoved(string instanceId)
        {
            if (string.IsNullOrWhiteSpace(instanceId))
            {
                return;
            }

            if (!string.Equals(_seasonCardInstanceId, instanceId, StringComparison.Ordinal))
            {
                return;
            }

            _seasonCardInstanceId = string.Empty;
            UpdateSlotFrame(active: false);
        }

        private bool CanAcceptSeasonCard(string definitionId)
        {
            if (_content == null || string.IsNullOrWhiteSpace(definitionId))
            {
                return false;
            }

            if (!_content.ResolveCardLike(definitionId, out var cardLike))
            {
                return false;
            }

            return (cardLike.tags ?? new List<string>()).Contains("season");
        }

        private void TryAttachCardById()
        {
            if (_tableRoot == null || string.IsNullOrWhiteSpace(_seasonCardInstanceId))
            {
                UpdateSlotFrame(active: false);
                return;
            }

            if (!_tableRoot.TryGetCardView(_seasonCardInstanceId, out var view) || view == null)
            {
                UpdateSlotFrame(active: false);
                return;
            }

            TryAttachSeasonCard(view.Instance, view);
        }

        private void SpawnSeasonCopy()
        {
            if (_tableRoot == null || string.IsNullOrWhiteSpace(_currentSeasonId))
            {
                return;
            }

            _tableRoot.SpawnCard(
                _currentSeasonId,
                _tableRoot.GetRandomTablePosition(),
                sourceType: "time_passes_copy",
                sourceId: _currentSeasonId);
        }

        private void UpdateView()
        {
            var isChinese = _tableRoot != null && _tableRoot.IsChineseLanguage;

            if (seasonText != null)
            {
                seasonText.text = isChinese
                    ? (string.IsNullOrWhiteSpace(_currentSeasonLabel)
                        ? "季节：（无）"
                        : $"季节：{_currentSeasonLabel}")
                    : (string.IsNullOrWhiteSpace(_currentSeasonLabel)
                        ? "Season: (none)"
                        : $"Season: {_currentSeasonLabel}");
            }

            if (countdownText != null)
            {
                countdownText.text = isChinese
                    ? $"剩余：{_remainingSec:00.0}秒"
                    : $"Remaining: {_remainingSec:00.0}s";
            }

            if (countdownFill != null)
            {
                var duration = Mathf.Max(1f, _durationSec);
                countdownFill.fillAmount = Mathf.Clamp01(_remainingSec / duration);
            }
        }

        private void EnsurePauseOverlay()
        {
            if (pauseOverlayRoot == null)
            {
                var overlayObject = new GameObject("PauseOverlay", typeof(RectTransform), typeof(Image));
                var overlayRect = overlayObject.GetComponent<RectTransform>();
                overlayRect.SetParent(transform, false);
                overlayRect.anchorMin = Vector2.zero;
                overlayRect.anchorMax = Vector2.one;
                overlayRect.offsetMin = Vector2.zero;
                overlayRect.offsetMax = Vector2.zero;

                var overlayImage = overlayObject.GetComponent<Image>();
                overlayImage.color = new Color(0.02f, 0.04f, 0.07f, 0.56f);
                overlayImage.raycastTarget = false;

                pauseOverlayRoot = overlayObject;
            }

            if (pauseOverlayText == null && pauseOverlayRoot != null)
            {
                var textObject = new GameObject("PauseOverlayText", typeof(RectTransform), typeof(TextMeshProUGUI));
                var textRect = textObject.GetComponent<RectTransform>();
                textRect.SetParent(pauseOverlayRoot.transform, false);
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(8f, 8f);
                textRect.offsetMax = new Vector2(-8f, -8f);

                pauseOverlayText = textObject.GetComponent<TextMeshProUGUI>();
                pauseOverlayText.alignment = TextAlignmentOptions.Center;
                pauseOverlayText.enableAutoSizing = true;
                pauseOverlayText.fontSizeMin = 13f;
                pauseOverlayText.fontSizeMax = 28f;
                pauseOverlayText.textWrappingMode = TextWrappingModes.NoWrap;
                pauseOverlayText.overflowMode = TextOverflowModes.Overflow;
                pauseOverlayText.margin = new Vector4(8f, 6f, 8f, 6f);
                pauseOverlayText.color = new Color(0.99f, 0.97f, 0.88f, 1f);
                pauseOverlayText.raycastTarget = false;
            }
        }

        private void UpdatePauseOverlay()
        {
            if (pauseOverlayRoot == null)
            {
                return;
            }

            if (pauseOverlayText != null)
            {
                var isChinese = _tableRoot != null && _tableRoot.IsChineseLanguage;
                pauseOverlayText.text = isChinese
                    ? NormalizePauseLabel(pauseOverlayLabel, "已暂停")
                    : "PAUSED";
            }

            if (pauseOverlayRoot.activeSelf != _isPaused)
            {
                pauseOverlayRoot.SetActive(_isPaused);
            }
        }

        private void UpdateSlotFrame(bool active)
        {
            if (slotFrame == null)
            {
                return;
            }

            slotFrame.color = active ? slotActiveColor : slotIdleColor;
        }

        private string LocalizeSeasonLabel(string seasonId, string fallback)
        {
            if (_tableRoot == null)
            {
                return fallback;
            }

            return _tableRoot.LocalizeSeasonLabel(seasonId, fallback);
        }

        private static string NormalizePauseLabel(string configuredLabel, string fallbackLabel)
        {
            if (string.IsNullOrWhiteSpace(configuredLabel))
            {
                return fallbackLabel;
            }

            for (var index = 0; index < configuredLabel.Length; index += 1)
            {
                var character = configuredLabel[index];
                if (char.IsSurrogate(character))
                {
                    return fallbackLabel;
                }

                var category = char.GetUnicodeCategory(character);
                if (category == UnicodeCategory.OtherSymbol)
                {
                    return fallbackLabel;
                }
            }

            return configuredLabel;
        }
    }
}
