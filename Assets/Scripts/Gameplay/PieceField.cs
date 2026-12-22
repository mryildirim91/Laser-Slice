using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Owns the live pieces and splits them.
    public class PieceField : MonoBehaviour
    {
        [SerializeField] private SliceSettings _settings;
        [Tooltip("Toys already placed in the scene.")]
        [SerializeField] private List<CuttableBody> _pieces = new();

        private readonly List<PieceMesh> _shapes = new();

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
                var fragment = CreateFragment(piece);
                fragment.Initialize(piece, _shapes[i]);
                SetMotion(fragment.Body, velocity, spin, centre);
                _pieces.Add(fragment);
            }

            piece.SetShape(_shapes[0]);
            SetMotion(body, velocity, spin, centre);
            return true;
        }

        private CuttableBody CreateFragment(CuttableBody parent)
        {
            // Placed by the body's pose, not the interpolated Transform.
            var position = parent.Body.position;
            var rotation = parent.Body.rotation;
            var fragment = new GameObject(parent.name);
            fragment.transform.SetParent(transform, false);
            fragment.transform.SetPositionAndRotation(position, rotation);
            // The field itself is not scaled.
            fragment.transform.localScale = parent.transform.lossyScale;
            return fragment.AddComponent<CuttableBody>();
        }

        // Each fragment carries on as that part of the parent was moving.
        private static void SetMotion(Rigidbody body, Vector3 velocity, Vector3 spin, Vector3 parentCentre)
        {
            body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - parentCentre);
            body.angularVelocity = spin;
        }
    }
}
