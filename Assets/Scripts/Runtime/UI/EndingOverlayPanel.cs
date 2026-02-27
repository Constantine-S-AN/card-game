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

        private Action _onRestart;

        public void Configure(TMP_Text title, TMP_Text summary, Button restart)
        {
            titleText = title;
            summaryText = summary;
            restartButton = restart;
        }

        public void Initialize(Action onRestart)
        {
            _onRestart = onRestart;
            if (restartButton != null)
            {
                restartButton.onClick.RemoveListener(HandleRestartClicked);
                restartButton.onClick.AddListener(HandleRestartClicked);
            }

            SetVisible(false);
        }

        public void Present(EndingDefinition ending)
        {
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

        private void HandleRestartClicked()
        {
            _onRestart?.Invoke();
        }
    }
}
