using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Owns the live pieces and splits them.
    public class PieceField : MonoBehaviour
    {
        [SerializeField] private SliceSettings _settings;
        [SerializeField] private CuttableBody _piecePrefab;
        [Tooltip("Pieces already placed in the scene.")]
        [SerializeField] private List<CuttableBody> _pieces = new();

        private readonly FragmentMeshBuilder _meshBuilder = new();
        private readonly List<SlicedOutline> _slices = new();
        private readonly List<Vector2> _velocities = new();

        public IReadOnlyList<CuttableBody> Pieces => _pieces;

        private void Start()
        {
            if (_settings == null || _piecePrefab == null)
            {
                Debug.LogError($"{name}: Settings and Piece Prefab must be assigned.", this);
                enabled = false;
                return;
            }

            InitializePieces();
        }

        public void InitializePieces()
        {
            foreach (var piece in _pieces)
            {
                piece.Initialize(_settings, _meshBuilder);
            }
        }

        // Splits the first piece the segment passes through. Returns false when nothing was split.
        public bool Cut(Vector2 start, Vector2 end)
        {
            for (var i = 0; i < _pieces.Count; i++)
            {
                if (TryCut(_pieces[i], start, end))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryCut(CuttableBody piece, Vector2 start, Vector2 end)
        {
            var body = piece.Body;
            // The body's own pose. The Transform is interpolated and lags behind it.
            var position = body.position;
            var rotation = Quaternion.Euler(0f, 0f, body.rotation);
            var toLocal = Quaternion.Inverse(rotation);
            Vector2 localStart = toLocal * (start - position);
            Vector2 localEnd = toLocal * (end - position);

            var count = PolygonSlicer.Split(piece.Outline, piece.CutEdges, localStart, localEnd,
                _settings.MinimumFragmentArea, _settings.MinimumFragmentWidth, _slices);
            if (count == 0)
            {
                return false;
            }

            // Read the parent's motion before its shape, and with it its centre of mass, changes.
            _velocities.Clear();
            for (var i = 0; i < count; i++)
            {
                Vector2 centre = rotation * PolygonSlicer.Centroid(_slices[i].Points);
                _velocities.Add(body.GetPointVelocity(position + centre));
            }

            var spin = body.angularVelocity;

            // The parent becomes the first piece.
            for (var i = 1; i < count; i++)
            {
                var fragment = Instantiate(_piecePrefab, position, rotation, transform);
                fragment.Initialize(piece, _slices[i].Points, _slices[i].CutEdges);
                _pieces.Add(fragment);
                SetMotion(fragment.Body, _velocities[i], spin);
            }

            piece.SetOutline(_slices[0].Points, _slices[0].CutEdges);
            SetMotion(body, _velocities[0], spin);
            return true;
        }

        private static void SetMotion(Rigidbody2D body, Vector2 velocity, float spin)
        {
            body.WakeUp();
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
        }
    }
}
