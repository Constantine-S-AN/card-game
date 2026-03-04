using System;
using System.Globalization;
using CultistTech.Runtime.Model;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CultistTech.Runtime.UI
{
    [DisallowMultipleComponent]
    public sealed class EndingOverlayPanel : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text summaryText;
        [SerializeField] private Button restartButton;
        [SerializeField] private Button backButton;
        [SerializeField] private CanvasGroup overlayCanvasGroup;
        [SerializeField] private float fadeInDurationSec = 0.6f;
        [SerializeField] private string winPrefix = "WIN: ";
        [SerializeField] private string lossPrefix = "LOSS: ";
        [SerializeField] private string winSubtitle = "Victory";
        [SerializeField] private string lossSubtitle = "Defeat";
        [SerializeField] private Color titleDefaultColor = new(0.96f, 0.93f, 0.84f, 1f);
        [SerializeField] private Color titleWinColor = new(0.98f, 0.88f, 0.34f, 1f);
        [SerializeField] private Color titleLossColor = new(0.99f, 0.66f, 0.62f, 1f);

        private Action _onRestart;
        private Action _onBack;
        private string _currentEndingId = string.Empty;
        private string _dismissedEndingId = string.Empty;
        private bool _isFadingIn;
        private float _fadeElapsedSec;

        public bool IsBlockingRaycasts => overlayCanvasGroup != null && overlayCanvasGroup.blocksRaycasts;
        public float CurrentAlpha => overlayCanvasGroup != null ? overlayCanvasGroup.alpha : (gameObject.activeSelf ? 1f : 0f);
        public string CurrentTitleText => titleText != null ? titleText.text : string.Empty;
        public float FadeInDurationSec => fadeInDurationSec;

        private void Awake()
        {
            EnsureCanvasGroup();
            ApplyHiddenCanvasState();
        }

        private void Update()
        {
            if (!_isFadingIn || overlayCanvasGroup == null)
            {
                return;
            }

            var duration = Mathf.Max(0.01f, fadeInDurationSec);
            _fadeElapsedSec = Mathf.Min(duration, _fadeElapsedSec + Mathf.Max(0f, Time.unscaledDeltaTime));
            overlayCanvasGroup.alpha = Mathf.Clamp01(_fadeElapsedSec / duration);
            if (_fadeElapsedSec >= duration)
            {
                _isFadingIn = false;
                overlayCanvasGroup.alpha = 1f;
            }
        }

        public void Configure(TMP_Text title, TMP_Text summary, Button restart, Button back)
        {
            titleText = title;
            summaryText = summary;
            restartButton = restart;
            backButton = back;
            EnsureCanvasGroup();
        }

        public void Initialize(Action onRestart, Action onBack)
        {
            _onRestart = onRestart;
            _onBack = onBack;
            if (restartButton != null)
            {
                restartButton.onClick.RemoveListener(HandleRestartClicked);
                restartButton.onClick.AddListener(HandleRestartClicked);
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveListener(HandleBackClicked);
                backButton.onClick.AddListener(HandleBackClicked);
            }

            ResetDisplayState();
        }

        public void Present(EndingDefinition ending)
        {
            var endingId = ending != null ? (ending.id ?? string.Empty) : string.Empty;
            var endingChanged = !string.Equals(_currentEndingId, endingId, StringComparison.Ordinal);
            if (endingChanged)
            {
                _currentEndingId = endingId;
            }

            if (!string.IsNullOrWhiteSpace(_dismissedEndingId)
                && string.Equals(_dismissedEndingId, _currentEndingId, StringComparison.Ordinal))
            {
                SetVisible(false);
                return;
            }

            if (titleText != null)
            {
                var rawTitle = ending != null && !string.IsNullOrWhiteSpace(ending.title)
                    ? ending.title
                    : "Ending";
                var normalizedOutcome = NormalizeOutcome(ending != null ? ending.outcome : string.Empty);
                titleText.text = $"{GetOutcomePrefix(normalizedOutcome)}{rawTitle}";
                titleText.color = GetTitleColor(normalizedOutcome);
            }

            if (summaryText != null)
            {
                var normalizedOutcome = NormalizeOutcome(ending != null ? ending.outcome : string.Empty);
                var summaryBody = ending != null
                    ? (ending.summaryText ?? string.Empty)
                    : string.Empty;
                var subtitle = GetOutcomeSubtitle(normalizedOutcome);
                summaryText.text = string.IsNullOrWhiteSpace(summaryBody)
                    ? subtitle
                    : $"{subtitle}\n{summaryBody}";
            }

            var shouldRestartFade = endingChanged || !gameObject.activeSelf;
            SetVisible(visible: true, shouldRestartFade);

            if (restartButton != null && restartButton.IsActive() && restartButton.IsInteractable())
            {
                restartButton.Select();
            }
        }

        public void SetVisible(bool visible)
        {
            SetVisible(visible, shouldRestartFade: visible && !gameObject.activeSelf);
        }

        public void DismissCurrentEnding()
        {
            if (!string.IsNullOrWhiteSpace(_currentEndingId))
            {
                _dismissedEndingId = _currentEndingId;
            }

            SetVisible(false);
        }

        public void ResetDisplayState()
        {
            _currentEndingId = string.Empty;
            _dismissedEndingId = string.Empty;
            SetVisible(false, shouldRestartFade: false);
        }

        private void HandleRestartClicked()
        {
            _onRestart?.Invoke();
        }

        private void HandleBackClicked()
        {
            DismissCurrentEnding();
            _onBack?.Invoke();
        }

        private void SetVisible(bool visible, bool shouldRestartFade)
        {
            EnsureCanvasGroup();

            if (!visible)
            {
                _isFadingIn = false;
                ApplyHiddenCanvasState();
                gameObject.SetActive(false);
                return;
            }

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            if (overlayCanvasGroup != null)
            {
                overlayCanvasGroup.interactable = true;
                overlayCanvasGroup.blocksRaycasts = true;

                if (shouldRestartFade)
                {
                    overlayCanvasGroup.alpha = 0f;
                    var duration = Mathf.Max(0f, fadeInDurationSec);
                    _fadeElapsedSec = 0f;
                    _isFadingIn = duration > 0.001f;
                    if (!_isFadingIn)
                    {
                        overlayCanvasGroup.alpha = 1f;
                    }
                }
                else if (!_isFadingIn)
                {
                    overlayCanvasGroup.alpha = 1f;
                }
            }
        }

        private void EnsureCanvasGroup()
        {
            if (overlayCanvasGroup == null)
            {
                overlayCanvasGroup = GetComponent<CanvasGroup>();
            }

            if (overlayCanvasGroup == null)
            {
                overlayCanvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        private void ApplyHiddenCanvasState()
        {
            if (overlayCanvasGroup == null)
            {
                return;
            }

            overlayCanvasGroup.alpha = 0f;
            overlayCanvasGroup.interactable = false;
            overlayCanvasGroup.blocksRaycasts = false;
        }

        private string GetOutcomePrefix(string outcome)
        {
            if (string.Equals(outcome, "win", StringComparison.OrdinalIgnoreCase))
            {
                return NormalizePrefix(winPrefix, "WIN: ");
            }

            return NormalizePrefix(lossPrefix, "LOSS: ");
        }

        private string GetOutcomeSubtitle(string outcome)
        {
            if (string.Equals(outcome, "win", StringComparison.OrdinalIgnoreCase))
            {
                return winSubtitle;
            }

            return lossSubtitle;
        }

        private Color GetTitleColor(string outcome)
        {
            if (string.Equals(outcome, "win", StringComparison.OrdinalIgnoreCase))
            {
                return titleWinColor;
            }

            if (string.Equals(outcome, "loss", StringComparison.OrdinalIgnoreCase))
            {
                return titleLossColor;
            }

            return titleDefaultColor;
        }

        private static string NormalizeOutcome(string outcome)
        {
            if (string.Equals(outcome, "win", StringComparison.OrdinalIgnoreCase))
            {
                return "win";
            }

            return "loss";
        }

        private static string NormalizePrefix(string configuredPrefix, string fallbackPrefix)
        {
            if (string.IsNullOrWhiteSpace(configuredPrefix))
            {
                return fallbackPrefix;
            }

            for (var index = 0; index < configuredPrefix.Length; index += 1)
            {
                var character = configuredPrefix[index];
                if (char.IsSurrogate(character))
                {
                    return fallbackPrefix;
                }

                var category = char.GetUnicodeCategory(character);
                if (category == UnicodeCategory.OtherSymbol)
                {
                    return fallbackPrefix;
                }
            }

            return configuredPrefix;
        }
    }
}
