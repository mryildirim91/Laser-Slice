using LaserSlice.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LaserSlice.UI
{
    // Moves, level number, pause and progress. Text is written only when its number changes.
    public class HudView : MonoBehaviour
    {
        [SerializeField] private GameController _gameController;
        [SerializeField] private Button _pauseButton;
        [SerializeField] private TMP_Text _levelText;
        [SerializeField] private TMP_Text _movesText;
        [SerializeField] private TMP_Text _percentText;
        [SerializeField] private Slider _progressBar;
        [Tooltip("A child of the bar. Its horizontal anchors are moved to the target.")]
        [SerializeField] private RectTransform _targetMarker;
        [Tooltip("Shown while the pile plays out after the last cut.")]
        [SerializeField] private GameObject _collectingStatus;

        // Impossible values, so that the first ones are always written.
        private int _shownLevel = -1;
        private int _shownMoves = -1;
        private int _shownPercent = -1;

        private void Awake()
        {
            if (_gameController == null || _pauseButton == null || _levelText == null || _movesText == null
                || _percentText == null || _progressBar == null || _targetMarker == null || _collectingStatus == null)
            {
                Debug.LogError($"{name}: Game Controller, Pause Button, Level Text, Moves Text, Percent Text, " +
                    "Progress Bar, Target Marker and Collecting Status must be assigned.", this);
                enabled = false;
                return;
            }

            _pauseButton.onClick.AddListener(_gameController.Pause);
        }

        public void Refresh()
        {
            var level = _gameController.LevelNumber;
            if (level != _shownLevel)
            {
                _shownLevel = level;
                _levelText.SetText("Level {0}", level);
                PlaceTargetMarker(_gameController.Target);
            }

            var moves = _gameController.MovesLeft;
            if (moves != _shownMoves)
            {
                _shownMoves = moves;
                _movesText.SetText("Cuts {0}", moves);
            }

            var percent = _gameController.ProgressPercent;
            if (percent != _shownPercent)
            {
                _shownPercent = percent;
                _percentText.SetText("{0}%", percent);
            }

            _progressBar.value = _gameController.Progress;
            _collectingStatus.SetActive(_gameController.State == GameState.Settling);
        }

        // A full bar already says 100%, so only a lower target is marked.
        private void PlaceTargetMarker(float target)
        {
            _targetMarker.gameObject.SetActive(target < 1f);
            _targetMarker.anchorMin = new Vector2(target, _targetMarker.anchorMin.y);
            _targetMarker.anchorMax = new Vector2(target, _targetMarker.anchorMax.y);
            _targetMarker.anchoredPosition = new Vector2(0f, _targetMarker.anchoredPosition.y);
        }
    }
}
