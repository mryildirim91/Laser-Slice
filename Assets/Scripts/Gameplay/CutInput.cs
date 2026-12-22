using UnityEngine;
using UnityEngine.EventSystems;

namespace LaserSlice.Gameplay
{
    // Sits on a full-screen UI panel behind the HUD and turns a drag into a board-space segment.
    public class CutInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        // In front of the toys, which keep their full depth.
        private const float PREVIEW_Z = -4f;

        [SerializeField] private GameController _gameController;
        [SerializeField] private SliceSettings _settings;
        [SerializeField] private Camera _camera;
        [SerializeField] private LineRenderer _previewLine;

        private int? _pointerId;
        private Vector2 _startScreenPosition;

        private void Awake()
        {
            if (_gameController == null || _settings == null || _camera == null || _previewLine == null)
            {
                Debug.LogError($"{name}: Game Controller, Settings, Camera and Preview Line must be assigned.", this);
                enabled = false;
                return;
            }

            _previewLine.useWorldSpace = true;
            _previewLine.positionCount = 2;
            _previewLine.enabled = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // A second finger is ignored.
            if (_pointerId.HasValue)
            {
                return;
            }

            _pointerId = eventData.pointerId;
            _startScreenPosition = eventData.position;
            var start = ToPreviewPoint(eventData.position);
            _previewLine.SetPosition(0, start);
            _previewLine.SetPosition(1, start);
            _previewLine.enabled = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId)
            {
                _previewLine.SetPosition(1, ToPreviewPoint(eventData.position));
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId)
            {
                return;
            }

            Cancel();

            var minimumDrag = _settings.MinimumDragScreenFraction * Screen.width;
            if (Vector2.Distance(_startScreenPosition, eventData.position) >= minimumDrag)
            {
                _gameController.RequestCut(ToPreviewPoint(_startScreenPosition), ToPreviewPoint(eventData.position));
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

        private void Cancel()
        {
            _pointerId = null;
            if (_previewLine != null)
            {
                _previewLine.enabled = false;
            }
        }

        private Vector3 ToPreviewPoint(Vector2 screenPosition)
        {
            var point = _camera.ScreenToWorldPoint(screenPosition);
            point.z = PREVIEW_Z;
            return point;
        }
    }
}
