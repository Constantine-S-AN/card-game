using System;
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

        private Action _onRestart;
        private Action _onBack;
        private string _currentEndingId = string.Empty;
        private string _dismissedEndingId = string.Empty;

        public void Configure(TMP_Text title, TMP_Text summary, Button restart, Button back)
        {
            titleText = title;
            summaryText = summary;
            restartButton = restart;
            backButton = back;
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
            if (!string.Equals(_currentEndingId, endingId, StringComparison.Ordinal))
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
                titleText.text = ending != null && !string.IsNullOrWhiteSpace(ending.title)
                    ? ending.title
                    : "Ending";
            }

            if (summaryText != null)
            {
                summaryText.text = ending != null
                    ? (ending.summaryText ?? string.Empty)
                    : string.Empty;
            }

            SetVisible(true);
        }

        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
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
            SetVisible(false);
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
    }
}
