using LaserSlice.Gameplay;
using PrimeTween;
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

        [Header("Progress tick")]
        [SerializeField, Min(0.01f)] private float _barSeconds = 0.25f;
        [Tooltip("How much the percentage grows as it goes up.")]
        [SerializeField, Min(0f)] private float _tickScale = 0.3f;
        [SerializeField, Min(0.01f)] private float _tickSeconds = 0.25f;

        private Tween _bar;
        private Tween _tick;
        // Impossible values, so that the first ones are always written.
        private float _shownProgress = -1f;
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
                var hasRisen = percent > _shownPercent && _shownPercent >= 0;
                _shownPercent = percent;
                _percentText.SetText("{0}%", percent);
                Tick(hasRisen);
            }

            ShowProgress(_gameController.Progress);
            _collectingStatus.SetActive(_gameController.State == GameState.Settling);
        }

        private void OnDestroy()
        {
            _bar.Stop();
            _tick.Stop();
        }

        // The bar glides up to the new value. A new level empties it at once.
        private void ShowProgress(float progress)
        {
            if (Mathf.Approximately(progress, _shownProgress))
            {
                return;
            }

            var hasRisen = _shownProgress >= 0f && progress > _shownProgress;
            _shownProgress = progress;
            _bar.Stop();
            if (hasRisen)
            {
                _bar = Tween.UISliderValue(_progressBar, progress, _barSeconds);
            }
            else
            {
                _progressBar.value = progress;
            }
        }

        // Completed first, so that the text is back to its own size before it grows again.
        private void Tick(bool hasRisen)
        {
            _tick.Complete();
            if (hasRisen)
            {
                _tick = Tween.PunchScale(_percentText.transform, Vector3.one * _tickScale, _tickSeconds, 1f);
            }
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
