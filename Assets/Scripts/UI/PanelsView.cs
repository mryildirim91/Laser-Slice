using LaserSlice.Gameplay;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LaserSlice.UI
{
    // The pause, success and fail panels. Each covers the screen, so nothing behind it can be touched.
    public class PanelsView : MonoBehaviour
    {
        [SerializeField] private GameController _gameController;

        [Header("Pause")]
        [SerializeField] private GameObject _pausePanel;
        [SerializeField] private Button _resumeButton;
        [SerializeField] private Button _pauseRetryButton;

        [Header("Success")]
        [SerializeField] private GameObject _wonPanel;
        [SerializeField] private Button _nextButton;
        [Tooltip("The board stays in view this long after the goal is reached.")]
        [SerializeField, Min(0f)] private float _wonDelaySeconds = 0.9f;

        [Header("Fail")]
        [SerializeField] private GameObject _lostPanel;
        [SerializeField] private TMP_Text _lostPercentText;
        [SerializeField] private Button _lostRetryButton;

        private Tween _wonDelay;

        private void Awake()
        {
            if (_gameController == null || _pausePanel == null || _resumeButton == null || _pauseRetryButton == null
                || _wonPanel == null || _nextButton == null || _lostPanel == null || _lostPercentText == null
                || _lostRetryButton == null)
            {
                Debug.LogError($"{name}: Game Controller and every panel, button and text must be assigned.", this);
                enabled = false;
                return;
            }

            _resumeButton.onClick.AddListener(_gameController.Resume);
            _pauseRetryButton.onClick.AddListener(_gameController.Retry);
            _nextButton.onClick.AddListener(_gameController.Next);
            _lostRetryButton.onClick.AddListener(_gameController.Retry);
        }

        public void Refresh()
        {
            var state = _gameController.State;
            _pausePanel.SetActive(_gameController.IsPaused);
            ShowWonPanel(state == GameState.Won);
            _lostPanel.SetActive(state == GameState.Lost);
            if (state == GameState.Lost)
            {
                _lostPercentText.SetText("{0}% collected", _gameController.ProgressPercent);
            }
        }

        private void OnDestroy() => _wonDelay.Stop();

        // Refreshes keep coming while pieces land, so a wait already under way is left to run.
        private void ShowWonPanel(bool hasWon)
        {
            if (!hasWon)
            {
                _wonDelay.Stop();
                _wonPanel.SetActive(false);
            }
            else if (!_wonDelay.isAlive && !_wonPanel.activeSelf)
            {
                _wonDelay = Tween.Delay(this, _wonDelaySeconds, panels => panels._wonPanel.SetActive(true));
            }
        }
    }
}
