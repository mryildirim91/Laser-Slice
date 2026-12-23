using System.Collections.Generic;
using PrimeTween;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // The laser the player sees: a preview while aiming, a flash for a cut, and a short grey fade for a stroke
    // that cut nothing. It also draws a level's guide, a dashed line to trace.
    public class LaserBeam : MonoBehaviour
    {
        // In front of the toys, which keep their full depth.
        private const float BEAM_Z = -4f;
        // Keeps the outline, core and endpoint from z-fighting.
        private const float LAYER_GAP = 0.01f;
        // Behind the beam, so that the player's own line is drawn over the guide, and still in front of the toys.
        private const float GUIDE_Z = BEAM_Z + 0.5f;
        private const float GUIDE_WIDTH_SCALE = 0.7f;
        private const float GUIDE_DASH_LENGTH = 0.25f;
        private const float GUIDE_GAP_LENGTH = 0.3f;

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
        // Copies of the outline and core, in pairs, made when first needed.
        private readonly List<LineRenderer> _guideLines = new();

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

        // Equal ends mean the level has no guide.
        public void ShowGuide(Stroke stroke)
        {
            HideGuide();
            var length = Vector2.Distance(stroke.Start, stroke.End);
            if (length <= 0f)
            {
                return;
            }

            var direction = (stroke.End - stroke.Start) / length;
            const float period = GUIDE_DASH_LENGTH + GUIDE_GAP_LENGTH;
            var count = Mathf.Max(1, Mathf.FloorToInt((length + GUIDE_GAP_LENGTH) / period));
            // Centred, so that both ends of the stroke look alike.
            var first = stroke.Start + direction * ((length - count * period + GUIDE_GAP_LENGTH) * 0.5f);
            for (var i = 0; i < count; i++)
            {
                var start = first + direction * (i * period);
                var end = start + direction * GUIDE_DASH_LENGTH;
                DrawGuideLine(i * 2, _outline, _outline.sharedMaterial, _outlineWidth, start, end, GUIDE_Z);
                DrawGuideLine(i * 2 + 1, _core, _coreMaterial, _coreWidth, start, end, GUIDE_Z - LAYER_GAP);
            }
        }

        public void HideGuide()
        {
            foreach (var line in _guideLines)
            {
                line.enabled = false;
            }
        }

        private void DrawGuideLine(int index, LineRenderer template, Material material, float width, Vector2 start,
            Vector2 end, float z)
        {
            if (index == _guideLines.Count)
            {
                _guideLines.Add(Instantiate(template, transform));
            }

            var line = _guideLines[index];
            // Set every time: the copied beam may have been mid-flash or grey.
            line.sharedMaterial = material;
            line.widthMultiplier = width * GUIDE_WIDTH_SCALE;
            SetLine(line, start, end, z);
            line.enabled = true;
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
