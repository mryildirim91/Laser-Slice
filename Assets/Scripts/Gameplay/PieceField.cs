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
        private readonly List<Vector2> _leftPoints = new();
        private readonly List<bool> _leftCutEdges = new();
        private readonly List<Vector2> _rightPoints = new();
        private readonly List<bool> _rightCutEdges = new();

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

        // Splits the first piece the segment crosses completely. Returns false when nothing was split.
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

            if (!PolygonSlicer.SegmentCrosses(piece.Outline, localStart, localEnd))
            {
                return false;
            }

            PolygonSlicer.Split(piece.Outline, piece.CutEdges, localStart, localEnd,
                _leftPoints, _leftCutEdges, _rightPoints, _rightCutEdges);
            if (!IsViable(_leftPoints) || !IsViable(_rightPoints))
            {
                return false;
            }

            // Read the parent's motion before its shape, and with it its centre of mass, changes.
            var leftVelocity = body.GetPointVelocity(position + (Vector2)(rotation * PolygonSlicer.Centroid(_leftPoints)));
            var rightVelocity = body.GetPointVelocity(position + (Vector2)(rotation * PolygonSlicer.Centroid(_rightPoints)));
            var spin = body.angularVelocity;

            var fragment = Instantiate(_piecePrefab, position, rotation, transform);
            fragment.Initialize(piece, _rightPoints, _rightCutEdges);
            piece.SetOutline(_leftPoints, _leftCutEdges);
            _pieces.Add(fragment);

            SetMotion(body, leftVelocity, spin);
            SetMotion(fragment.Body, rightVelocity, spin);
            return true;
        }

        private bool IsViable(List<Vector2> points)
        {
            return PolygonSlicer.IsViable(points, _settings.MinimumFragmentArea, _settings.MinimumFragmentWidth);
        }

        private static void SetMotion(Rigidbody2D body, Vector2 velocity, float spin)
        {
            body.WakeUp();
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
        }
    }
}
