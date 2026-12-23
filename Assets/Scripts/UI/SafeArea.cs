using UnityEngine;

namespace LaserSlice.UI
{
    // Keeps its RectTransform, a child of the canvas, clear of notches and the home indicator.
    [RequireComponent(typeof(RectTransform))]
    public class SafeArea : MonoBehaviour
    {
        private RectTransform _rectTransform;
        private Rect _fittedArea;

        private void Awake()
        {
            _rectTransform = (RectTransform)transform;
            Fit();
        }

        private void Update()
        {
            if (Screen.safeArea != _fittedArea)
            {
                Fit();
            }
        }

        private void Fit()
        {
            _fittedArea = Screen.safeArea;
            var screenSize = new Vector2(Screen.width, Screen.height);
            _rectTransform.anchorMin = _fittedArea.min / screenSize;
            _rectTransform.anchorMax = _fittedArea.max / screenSize;
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
