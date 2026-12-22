using UnityEngine;
using UnityEngine.EventSystems;

namespace LaserSlice.Gameplay
{
    // Sits on a full-screen UI panel behind the HUD and turns a drag into a board-space segment.
    public class CutInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private GameController _gameController;
        [SerializeField] private SliceSettings _settings;
        [SerializeField] private Camera _camera;
        [SerializeField] private LaserBeam _laserBeam;

        private int? _pointerId;
        private Vector2 _startScreenPosition;

        private void Awake()
        {
            if (_gameController == null || _settings == null || _camera == null || _laserBeam == null)
            {
                Debug.LogError($"{name}: Game Controller, Settings, Camera and Laser Beam must be assigned.", this);
                enabled = false;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // A second finger is ignored, as is any touch while cuts are not being taken.
            if (_pointerId.HasValue || !_gameController.AcceptsCuts)
            {
                return;
            }

            _pointerId = eventData.pointerId;
            _startScreenPosition = eventData.position;
            ShowPreview(eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId)
            {
                ShowPreview(eventData.position);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId)
            {
                return;
            }

            _pointerId = null;

            var start = ToBoardPoint(_startScreenPosition);
            var end = ToBoardPoint(eventData.position);
            var minimumDrag = _settings.MinimumDragScreenFraction * Screen.width;
            if (Vector2.Distance(_startScreenPosition, eventData.position) >= minimumDrag)
            {
                _gameController.RequestCut(start, end);
            }
            else
            {
                _laserBeam.Dim(start, end);
            }
        }

        // An interrupted gesture must not cut.
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                Cancel();
            }
        }

        // Drops the gesture in progress without cutting.
        public void Cancel()
        {
            // With no gesture, the beam may be showing the last cut.
            if (!_pointerId.HasValue)
            {
                return;
            }

            _pointerId = null;
            if (_laserBeam != null)
            {
                _laserBeam.Hide();
            }
        }

        private void ShowPreview(Vector2 screenPosition)
        {
            _laserBeam.ShowPreview(ToBoardPoint(_startScreenPosition), ToBoardPoint(screenPosition));
        }

        private Vector2 ToBoardPoint(Vector2 screenPosition) => _camera.ScreenToWorldPoint(screenPosition);
    }
}
