using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Owns the live pieces and splits them.
    public class PieceField : MonoBehaviour
    {
        private static readonly ProfilerMarker CUT_MARKER = new("LaserSlice.Cut");

        [SerializeField] private SliceSettings _settings;
        [Tooltip("Toys already placed in the scene.")]
        [SerializeField] private List<CuttableBody> _pieces = new();

        private readonly List<PieceMesh> _shapes = new();
        // Pooled fragments: those in play, and those waiting for a cut.
        private readonly List<CuttableBody> _fragments = new();
        private readonly Stack<CuttableBody> _spares = new();

        public IReadOnlyList<CuttableBody> Pieces => _pieces;

        private void Start()
        {
            if (_settings == null || _settings.CutEdgeMaterial == null || _settings.PieceMaterial == null)
            {
                Debug.LogError($"{name}: Settings, with its Cut Edge Material and Piece Material, must be assigned.",
                    this);
                enabled = false;
                return;
            }

            InitializePieces();
            FillPool();
        }

        public void InitializePieces()
        {
            for (var i = _pieces.Count - 1; i >= 0; i--)
            {
                if (!_pieces[i].Initialize(_settings))
                {
                    _pieces.RemoveAt(i);
                }
            }
        }

        // Splits every piece the segment passes through. Returns false when nothing was split.
        public bool Cut(Vector2 start, Vector2 end)
        {
            using var marker = CUT_MARKER.Auto();
            var hasCut = false;
            // Fragments made by this stroke wait for the next one.
            var count = _pieces.Count;
            for (var i = 0; i < count; i++)
            {
                hasCut |= TryCut(_pieces[i], start, end);
            }

            if (hasCut)
            {
                // Changing a collider does not wake what was resting on it.
                foreach (var piece in _pieces)
                {
                    piece.Body.WakeUp();
                }
            }

            return hasCut;
        }

        // Forgets every piece and returns the fragments to the pool. Toys placed in the scene stay where they
        // are; they are the level's to remove.
        public void Clear()
        {
            foreach (var fragment in _fragments)
            {
                fragment.gameObject.SetActive(false);
                _spares.Push(fragment);
            }

            _fragments.Clear();
            _pieces.Clear();
        }

        private bool TryCut(CuttableBody piece, Vector2 start, Vector2 end)
        {
            if (!MeshSlicer.Slice(piece.Shape, piece.ToBoard, start, end, _settings.MinimumFragmentArea,
                    _settings.MinimumFragmentWidth, _shapes)
                || _pieces.Count + _shapes.Count - 1 > _settings.LivePieceBudget)
            {
                return false;
            }

            // Read the parent's motion before its shape, and with it its centre of mass, changes.
            var body = piece.Body;
            var velocity = body.linearVelocity;
            var spin = body.angularVelocity;
            var centre = body.worldCenterOfMass;

            // The parent becomes the first piece.
            for (var i = 1; i < _shapes.Count; i++)
            {
                var fragment = TakeFragment(piece);
                fragment.Initialize(piece, _shapes[i]);
                SetMotion(fragment.Body, velocity, spin, centre);
                _pieces.Add(fragment);
            }

            piece.SetShape(_shapes[0]);
            SetMotion(body, velocity, spin, centre);
            return true;
        }

        // Made ahead of time, so that a cut creates no objects.
        private void FillPool()
        {
            for (var i = _pieces.Count; i < _settings.LivePieceBudget; i++)
            {
                _spares.Push(CreateFragment());
            }
        }

        private CuttableBody CreateFragment()
        {
            var fragment = new GameObject("Fragment");
            fragment.transform.SetParent(transform, false);
            var piece = fragment.AddComponent<CuttableBody>();
            fragment.SetActive(false);
            return piece;
        }

        private CuttableBody TakeFragment(CuttableBody parent)
        {
            var fragment = _spares.Count > 0 ? _spares.Pop() : CreateFragment();
            _fragments.Add(fragment);
            fragment.name = parent.name;
            // Placed by the body's pose, not the interpolated Transform, and before it wakes up there.
            fragment.transform.SetPositionAndRotation(parent.Body.position, parent.Body.rotation);
            // The field itself is not scaled.
            fragment.transform.localScale = parent.transform.lossyScale;
            fragment.gameObject.SetActive(true);
            return fragment;
        }

        // Each fragment carries on as that part of the parent was moving.
        private static void SetMotion(Rigidbody body, Vector3 velocity, Vector3 spin, Vector3 parentCentre)
        {
            body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - parentCentre);
            body.angularVelocity = spin;
        }
    }
}
