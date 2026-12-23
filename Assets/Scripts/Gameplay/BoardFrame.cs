using UnityEngine;

namespace LaserSlice.Gameplay
{
    // On the board: makes the screen's side edges its walls. The invisible wall colliders sit just off-screen, and
    // what lies between them is as wide as the screen.
    public class BoardFrame : MonoBehaviour
    {
        private const float WALL_WIDTH = 0.5f;
        // How far the backdrop reaches past each edge of the screen.
        private const float BACKDROP_OVERHANG = 1f;

        [SerializeField] private Transform _wallLeft;
        [SerializeField] private Transform _wallRight;
        [SerializeField] private Transform _collector;
        [SerializeField] private Transform _backdrop;
        [Tooltip("Set on the scene's board. Leave empty in a scene without effects.")]
        [SerializeField] private Transform _collectorGlow;

        private Camera _camera;
        private float _fittedHalfWidth;

        private void Awake()
        {
            _camera = Camera.main;
            if (_camera == null || _wallLeft == null || _wallRight == null || _collector == null || _backdrop == null)
            {
                Debug.LogError($"{name}: Wall Left, Wall Right, Collector and Backdrop must be assigned, " +
                    "and the scene needs a main camera.", this);
                enabled = false;
            }
        }

        // Before the first physics step; the camera has fitted itself in Awake.
        private void Start() => Fit();

        // After the camera has refitted to a new screen shape.
        private void LateUpdate() => Fit();

        private void Fit()
        {
            var halfWidth = _camera.orthographicSize * _camera.aspect;
            if (Mathf.Approximately(halfWidth, _fittedHalfWidth))
            {
                return;
            }

            _fittedHalfWidth = halfWidth;
            var wallX = halfWidth + WALL_WIDTH * 0.5f;
            SetX(_wallLeft, -wallX);
            SetX(_wallRight, wallX);

            SetWidth(_collector, halfWidth * 2f);
            SetWidth(_backdrop, (halfWidth + BACKDROP_OVERHANG) * 2f);
            if (_collectorGlow != null)
            {
                SetWidth(_collectorGlow, halfWidth * 2f);
            }
        }

        private static void SetX(Transform target, float x)
        {
            var position = target.localPosition;
            position.x = x;
            target.localPosition = position;
        }

        private static void SetWidth(Transform target, float width)
        {
            var scale = target.localScale;
            scale.x = width;
            target.localScale = scale;
        }
    }
}
