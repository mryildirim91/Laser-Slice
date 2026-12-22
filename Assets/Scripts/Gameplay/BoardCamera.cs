using UnityEngine;

namespace LaserSlice.Gameplay
{
    [RequireComponent(typeof(Camera))]
    public class BoardCamera : MonoBehaviour
    {
        // The board is 9 units wide; the extra unit leaves room for the frame.
        private const float VIEW_WIDTH = 10f;
        // The board is 13 units tall; the rest is room for the HUD.
        private const float MINIMUM_VIEW_HEIGHT = 17.6f;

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
        }
    }
}
