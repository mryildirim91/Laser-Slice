using System;
using System.Collections.Generic;
using LaserSlice.UI;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    public enum GameState
    {
        Ready,
        Playing,
        Settling,
        Won,
        Lost
    }

    public class GameController : MonoBehaviour
    {
        private const int TARGET_FRAME_RATE = 60;
        // Absorbs rounding once every piece of a 100% goal has been collected.
        private const float FULL_TARGET_TOLERANCE = 0.001f;
        private const string LEVEL_KEY = "LaserSlice.Level";

        [SerializeField] private PieceField _pieceField;
        [SerializeField] private LaserBeam _laserBeam;
        [SerializeField] private CutInput _cutInput;
        [SerializeField] private SliceSettings _settings;
        [Tooltip("Played in order. Left empty, the toys placed in the scene can be cut without limit.")]
        [SerializeField] private List<Level> _levels = new();
        [Tooltip("The HUD, panels and effects may be left empty, as in tests and the stress scene.")]
        [SerializeField] private HudView _hud;
        [SerializeField] private PanelsView _panels;
        [SerializeField] private BoardEffects _effects;

        private int _levelIndex;
        private float _target;
        private float _stateSeconds;
        private float _restSeconds;
        private bool _hasPendingCut;
        private Vector2 _cutStart;
        private Vector2 _cutEnd;

        public GameState State { get; private set; }
        public bool IsPaused { get; private set; }
        public int LevelNumber => _levelIndex + 1;
        public int MovesLeft { get; private set; }
        public float Target => _target;
        // Collected share of the level's starting area.
        public float Progress { get; private set; }
        // Rounded down until the target is reached, so the number never claims a win early.
        public int ProgressPercent => Mathf.FloorToInt(Progress * 100f + (State == GameState.Won ? 0.5f : 0f));
        public bool AcceptsCuts => !IsPaused && State == GameState.Playing;

        private void Awake()
        {
            // Mobile defaults to 30 fps.
            Application.targetFrameRate = TARGET_FRAME_RATE;

            if (_pieceField == null || _laserBeam == null || _cutInput == null || _settings == null
                || _levels.Contains(null))
            {
                Debug.LogError($"{name}: Piece Field, Laser Beam, Cut Input, Settings and every level must be " +
                    "assigned.", this);
                enabled = false;
            }
        }

        private void Start()
        {
            if (_levels.Count > 0)
            {
                // Clamped, in case the list has become shorter since the level was saved.
                LoadLevel(Mathf.Clamp(PlayerPrefs.GetInt(LEVEL_KEY, 0), 0, _levels.Count - 1));
                return;
            }

            // Free cutting, as in the stress scene.
            MovesLeft = int.MaxValue;
            _target = float.PositiveInfinity;
            SetState(GameState.Playing);
        }

        // The time scale outlives the scene.
        private void OnDestroy() => Time.timeScale = 1f;

        public void RequestCut(Vector2 start, Vector2 end)
        {
            if (!AcceptsCuts)
            {
                return;
            }

            _cutStart = start;
            _cutEnd = end;
            _hasPendingCut = true;
        }

        public void Retry()
        {
            if (_levels.Count > 0)
            {
                LoadLevel(_levelIndex);
            }
        }

        // After the last level comes the first one again.
        public void Next()
        {
            if (State != GameState.Won)
            {
                return;
            }

            var next = (_levelIndex + 1) % _levels.Count;
            PlayerPrefs.SetInt(LEVEL_KEY, next);
            // A mobile app can be killed before Unity writes the preferences by itself.
            PlayerPrefs.Save();
            LoadLevel(next);
        }

        public void Pause()
        {
            IsPaused = true;
            Time.timeScale = 0f;
            DropGesture();
            RefreshViews();
        }

        public void Resume()
        {
            IsPaused = false;
            Time.timeScale = 1f;
            RefreshViews();
        }

        // Cuts are applied between physics steps, never in the middle of a frame.
        private void FixedUpdate() => Step();

        // One turn of the rules, before a physics step. Public so that tests can step a level.
        public void Step()
        {
            _stateSeconds += Time.fixedDeltaTime;

            // Collected before the cut, so that a piece that has already arrived is not cut.
            var collected = _pieceField.Collect();
            if (collected > 0f)
            {
                Progress += collected;
                RefreshViews();
                if (_effects != null)
                {
                    _effects.Land(_pieceField.LandingPoints);
                }
            }

            if (State == GameState.Ready)
            {
                if (_stateSeconds >= _settings.ReadySettleSeconds)
                {
                    SetState(GameState.Playing);
                }
            }
            else if (State == GameState.Playing || State == GameState.Settling)
            {
                if (HasReachedTarget())
                {
                    SetState(GameState.Won);
                }
                else if (State == GameState.Playing)
                {
                    ApplyPendingCut();
                }
                else
                {
                    CheckSettled(collected > 0f);
                }
            }
        }

        private void LoadLevel(int index)
        {
            _levelIndex = index;
            var level = _pieceField.Load(_levels[index]);
            MovesLeft = level.Moves;
            _target = level.Target;
            Progress = 0f;
            _laserBeam.Hide();
            _laserBeam.ShowGuide(level.GuideLine);
            if (_effects != null)
            {
                _effects.Clear();
            }

            Resume();
            SetState(GameState.Ready);
        }

        private void ApplyPendingCut()
        {
            if (!_hasPendingCut)
            {
                return;
            }

            _hasPendingCut = false;
            if (!_pieceField.Cut(_cutStart, _cutEnd))
            {
                _laserBeam.Dim(_cutStart, _cutEnd);
                return;
            }

            _laserBeam.Flash(_cutStart, _cutEnd);
            _laserBeam.HideGuide();
            if (_effects != null)
            {
                _effects.Sparks(_pieceField.CutPoints);
            }
#if UNITY_EDITOR
            // To copy into the level's Verified Cuts once the route wins.
            if (_levels.Count > 0)
            {
                Debug.Log(FormattableString.Invariant(
                    $"Cut: start ({_cutStart.x:F3}, {_cutStart.y:F3}) end ({_cutEnd.x:F3}, {_cutEnd.y:F3})"), this);
            }
#endif
            MovesLeft--;
            if (MovesLeft == 0)
            {
                SetState(GameState.Settling);
            }
            else
            {
                RefreshViews();
            }
        }

        // The level is lost once the pile has been at rest, with nothing collected, for a while.
        private void CheckSettled(bool hasCollected)
        {
            _restSeconds = !hasCollected && _pieceField.IsSettled() ? _restSeconds + Time.fixedDeltaTime : 0f;
            if (_restSeconds >= _settings.RestSeconds)
            {
                SetState(GameState.Lost);
            }
            else if (_stateSeconds >= _settings.SettleTimeoutSeconds)
            {
                Debug.LogWarning($"{name}: The pile never came to rest, so the level was ended.", this);
                SetState(GameState.Lost);
            }
        }

        private bool HasReachedTarget()
        {
            var tolerance = _target >= 1f ? FULL_TARGET_TOLERANCE : 0f;
            return Progress >= _target - tolerance;
        }

        private void SetState(GameState state)
        {
            State = state;
            _stateSeconds = 0f;
            _restSeconds = 0f;
            if (state != GameState.Playing)
            {
                DropGesture();
            }

            RefreshViews();
        }

        private void DropGesture()
        {
            _hasPendingCut = false;
            _cutInput.Cancel();
        }

        private void RefreshViews()
        {
            // Free cutting has no level to report on.
            if (_levels.Count == 0)
            {
                return;
            }

            if (_hud != null)
            {
                _hud.Refresh();
            }

            if (_panels != null)
            {
                _panels.Refresh();
            }
        }
    }
}
