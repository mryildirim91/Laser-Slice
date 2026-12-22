using UnityEngine;

namespace LaserSlice.Gameplay
{
    public class GameController : MonoBehaviour
    {
        private const int TARGET_FRAME_RATE = 60;

        [SerializeField] private PieceField _pieceField;

        private bool _hasPendingCut;
        private Vector2 _cutStart;
        private Vector2 _cutEnd;

        private void Awake()
        {
            // Mobile defaults to 30 fps.
            Application.targetFrameRate = TARGET_FRAME_RATE;

            if (_pieceField == null)
            {
                Debug.LogError($"{name}: Piece Field is not assigned.", this);
                enabled = false;
            }
        }

        public void RequestCut(Vector2 start, Vector2 end)
        {
            _cutStart = start;
            _cutEnd = end;
            _hasPendingCut = true;
        }

        // Cuts are applied between physics steps, never in the middle of a frame.
        private void FixedUpdate()
        {
            if (_hasPendingCut)
            {
                _hasPendingCut = false;
                _pieceField.Cut(_cutStart, _cutEnd);
            }
        }
    }
}
