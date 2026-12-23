using UnityEngine;

namespace LaserSlice.Gameplay
{
    [RequireComponent(typeof(Camera))]
    public class BoardCamera : MonoBehaviour
    {
        // The screen's side edges are the board's walls, so the view is as wide as the board's 9 units.
        private const float VIEW_WIDTH = 9f;
        // The board is 13 units tall; the rest is room for the HUD. Screens wider than 9:16 show more than 9 across.
        private const float MINIMUM_VIEW_HEIGHT = 16f;

        [Tooltip("Kept at the same height above the screen's bottom edge on every screen, like the fire.")]
        [SerializeField] private Transform[] _bottomAnchored;
        [Tooltip("Where the anchored objects sit, from the screen's bottom edge. Negative is below it.")]
        [SerializeField] private float _heightAboveBottom = -0.86f;

        private Camera _camera;
        private float _fittedAspect;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            Fit();
        }

        private void Update()
        {
            if (!Mathf.Approximately(_camera.aspect, _fittedAspect))
            {
                Fit();
            }
        }

        private void Fit()
        {
            _fittedAspect = _camera.aspect;
            _camera.orthographicSize = Mathf.Max(VIEW_WIDTH / _fittedAspect, MINIMUM_VIEW_HEIGHT) * 0.5f;

            var y = transform.position.y - _camera.orthographicSize + _heightAboveBottom;
            foreach (var anchored in _bottomAnchored)
            {
                var position = anchored.position;
                position.y = y;
                anchored.position = position;
            }
        }
    }
}
