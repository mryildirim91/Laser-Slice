using PrimeTween;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // The laser the player sees: a preview while aiming, a flash for a cut, and a short grey fade for a stroke
    // that cut nothing.
    public class LaserBeam : MonoBehaviour
    {
        // In front of the toys, which keep their full depth.
        private const float BEAM_Z = -4f;
        // Keeps the outline, core and endpoint from z-fighting.
        private const float LAYER_GAP = 0.01f;

        [SerializeField] private LineRenderer _outline;
        [SerializeField] private LineRenderer _core;
        [Tooltip("Marks the end of the beam under the finger.")]
        [SerializeField] private Transform _endpoint;
        [Tooltip("Replaces the core's material when a stroke cuts nothing.")]
        [SerializeField] private Material _dimMaterial;
        [SerializeField, Min(1f)] private float _flashWidthScale = 3f;
        [SerializeField, Min(0.01f)] private float _flashSeconds = 0.18f;
        [SerializeField, Range(0.1f, 1f)] private float _dimWidthScale = 0.6f;
        [SerializeField, Min(0.01f)] private float _dimSeconds = 0.25f;

        private Material _coreMaterial;
        private float _outlineWidth;
        private float _coreWidth;
        private Vector3 _endpointScale;
        private Tween _fade;

        private void Awake()
        {
            if (_outline == null || _core == null || _endpoint == null || _dimMaterial == null)
            {
                Debug.LogError($"{name}: Outline, Core, Endpoint and Dim Material must be assigned.", this);
                enabled = false;
                return;
            }

            SetUp(_outline);
            SetUp(_core);
            _coreMaterial = _core.sharedMaterial;
            _outlineWidth = _outline.widthMultiplier;
            _coreWidth = _core.widthMultiplier;
            _endpointScale = _endpoint.localScale;
            Hide();
        }

        private void OnDestroy() => _fade.Stop();

        public void ShowPreview(Vector2 start, Vector2 end)
        {
            Show(start, end, _coreMaterial, true);
            SetSize(1f);
        }

        public void Flash(Vector2 start, Vector2 end)
        {
            Show(start, end, _coreMaterial, false);
            Fade(_flashWidthScale, _flashSeconds);
        }

        // The endpoint stays, so that a tap, which has almost no line, still gets an answer.
        public void Dim(Vector2 start, Vector2 end)
        {
            Show(start, end, _dimMaterial, true);
            Fade(_dimWidthScale, _dimSeconds);
        }

        public void Hide()
        {
            _fade.Stop();
            _outline.enabled = false;
            _core.enabled = false;
            _endpoint.gameObject.SetActive(false);
        }

        private static void SetUp(LineRenderer line)
        {
            line.useWorldSpace = true;
            line.positionCount = 2;
        }

        private void Show(Vector2 start, Vector2 end, Material coreMaterial, bool hasEndpoint)
        {
            _fade.Stop();
            SetLine(_outline, start, end, BEAM_Z);
            SetLine(_core, start, end, BEAM_Z - LAYER_GAP);
            _core.sharedMaterial = coreMaterial;
            _outline.enabled = true;
            _core.enabled = true;
            _endpoint.position = new Vector3(end.x, end.y, BEAM_Z - LAYER_GAP * 2f);
            _endpoint.gameObject.SetActive(hasEndpoint);
        }

        private static void SetLine(LineRenderer line, Vector2 start, Vector2 end, float z)
        {
            line.SetPosition(0, new Vector3(start.x, start.y, z));
            line.SetPosition(1, new Vector3(end.x, end.y, z));
        }

        // Shrinks the beam away to nothing.
        private void Fade(float from, float seconds)
        {
            SetSize(from);
            _fade = Tween.Custom(this, from, 0f, seconds, (beam, size) => beam.SetSize(size))
                .OnComplete(this, beam => beam.Hide());
        }

        private void SetSize(float size)
        {
            _outline.widthMultiplier = _outlineWidth * size;
            _core.widthMultiplier = _coreWidth * size;
            _endpoint.localScale = _endpointScale * size;
        }
    }
}
