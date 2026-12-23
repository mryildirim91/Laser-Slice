using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Owns the level and its live pieces: splits them and retires the collected ones.
    public class PieceField : MonoBehaviour
    {
        // The bottom of the board, in board space. The collection line when there is no collector.
        private const float BOARD_BOTTOM_Y = 0f;
        // Collected pieces stay in view until here, below the bottom of any phone screen.
        private const float SINK_LINE_Y = -8f;
        private static readonly ProfilerMarker CUT_MARKER = new("LaserSlice.Cut");

        [SerializeField] private SliceSettings _settings;
        [Tooltip("Pieces are collected at its top edge. Left empty, as in tests, at the bottom of the board.")]
        [SerializeField] private Transform _collector;
        [Tooltip("Toys placed straight in the scene. Levels bring their own.")]
        [SerializeField] private List<CuttableBody> _pieces = new();

        private readonly List<PieceMesh> _shapes = new();
        // Pooled fragments: those in play, and those waiting for a cut.
        private readonly List<CuttableBody> _fragments = new();
        private readonly Stack<CuttableBody> _spares = new();
        // Collected, so out of play, but still falling.
        private readonly List<CuttableBody> _sinking = new();
        private Level _level;

        public IReadOnlyList<CuttableBody> Pieces => _pieces;

        // The collector is a unit cube, so its height is its scale.
        private float CollectionLineY =>
            _collector == null ? BOARD_BOTTOM_Y : _collector.position.y + _collector.lossyScale.y * 0.5f;

        // Where the last cut split each piece, and where the last collected pieces were when taken. For effects.
        public List<Vector2> CutPoints { get; } = new();
        public List<Vector2> LandingPoints { get; } = new();

        // In Awake, so that the pool is ready before the game controller loads a level.
        private void Awake()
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

        private void FixedUpdate()
        {
            for (var i = _sinking.Count - 1; i >= 0; i--)
            {
                var piece = _sinking[i];
                if (piece.Body.worldCenterOfMass.y >= SINK_LINE_Y)
                {
                    continue;
                }

                _sinking.RemoveAt(i);
                piece.gameObject.SetActive(false);
                if (_fragments.Remove(piece))
                {
                    _spares.Push(piece);
                }
            }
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

            ShareOutProgress();
        }

        // Replaces whatever is on the board with a fresh copy of the level.
        public Level Load(Level prefab)
        {
            Clear();
            _level = Instantiate(prefab, transform);
            _level.GetComponentsInChildren(_pieces);
            // The pieces read their bodies' poses before the next physics step.
            Physics.SyncTransforms();
            InitializePieces();
            return _level;
        }

        // Splits every piece the segment passes through. Returns false when nothing was split.
        public bool Cut(Vector2 start, Vector2 end)
        {
            using var marker = CUT_MARKER.Auto();
            CutPoints.Clear();
            var hasCut = false;
            // Fragments made by this stroke wait for the next one.
            var count = _pieces.Count;
            for (var i = 0; i < count; i++)
            {
                hasCut |= TryCut(_pieces[i], start, end);
            }

            if (hasCut)
            {
                WakeAll();
            }

            return hasCut;
        }

        // Removes the level, forgets every piece and returns the fragments to the pool. Toys placed straight in
        // the scene stay where they are.
        public void Clear()
        {
            foreach (var fragment in _fragments)
            {
                fragment.gameObject.SetActive(false);
                _spares.Push(fragment);
            }

            _fragments.Clear();
            _pieces.Clear();
            _sinking.Clear();
            if (_level == null)
            {
                return;
            }

            // Its colliders go at once; Destroy only takes effect at the end of the frame.
            _level.gameObject.SetActive(false);
            if (Application.isPlaying)
            {
                Destroy(_level.gameObject);
            }
            else
            {
                DestroyImmediate(_level.gameObject);
            }

            _level = null;
        }

        // Takes every piece that is below the collection line out of play, and returns their share of the level.
        public float Collect()
        {
            LandingPoints.Clear();
            var line = CollectionLineY;
            var collected = 0f;
            var hasRetired = false;
            for (var i = _pieces.Count - 1; i >= 0; i--)
            {
                var piece = _pieces[i];
                if (piece.Body.worldCenterOfMass.y >= line)
                {
                    continue;
                }

                collected += piece.Contribution;
                hasRetired = true;
                LandingPoints.Add(piece.Body.worldCenterOfMass);
                _pieces.RemoveAt(i);
                // It falls on out of sight without getting in the way of the pieces still in play.
                piece.Body.detectCollisions = false;
                _sinking.Add(piece);
            }

            if (hasRetired)
            {
                WakeAll();
            }

            return collected;
        }

        // True when no piece is moving faster than the rest speeds.
        public bool IsSettled()
        {
            foreach (var piece in _pieces)
            {
                var body = piece.Body;
                if (!body.IsSleeping()
                    && (body.linearVelocity.magnitude > _settings.RestLinearSpeed
                        || body.angularVelocity.magnitude * Mathf.Rad2Deg > _settings.RestAngularSpeed))
                {
                    return false;
                }
            }

            return true;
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
            // The stroke's nearest point to the piece is where it went through, near enough for sparks.
            var along = end - start;
            var share = Mathf.Clamp01(Vector2.Dot((Vector2)centre - start, along) / along.sqrMagnitude);
            CutPoints.Add(start + along * share);

            // The parent becomes the first piece.
            var firstFragment = _pieces.Count;
            for (var i = 1; i < _shapes.Count; i++)
            {
                var fragment = TakeFragment(piece);
                fragment.Initialize(piece, _shapes[i]);
                SetMotion(fragment.Body, velocity, spin, centre);
                _pieces.Add(fragment);
            }

            piece.SetShape(_shapes[0]);
            SetMotion(body, velocity, spin, centre);
            SplitContribution(piece, firstFragment);
            return true;
        }

        // Every toy's share of the level is its share of the starting area.
        private void ShareOutProgress()
        {
            var total = 0f;
            foreach (var piece in _pieces)
            {
                total += piece.Area;
            }

            foreach (var piece in _pieces)
            {
                piece.Contribution = piece.Area / total;
            }
        }

        // The pieces of a split share what the parent was worth, by area. The parent takes the remainder, so
        // that nothing is gained or lost.
        private void SplitContribution(CuttableBody parent, int firstFragment)
        {
            var area = parent.Area;
            for (var i = firstFragment; i < _pieces.Count; i++)
            {
                area += _pieces[i].Area;
            }

            var remainder = parent.Contribution;
            for (var i = firstFragment; i < _pieces.Count; i++)
            {
                _pieces[i].Contribution = parent.Contribution * _pieces[i].Area / area;
                remainder -= _pieces[i].Contribution;
            }

            parent.Contribution = remainder;
        }

        // Changing or removing a collider does not wake what was resting on it.
        private void WakeAll()
        {
            foreach (var piece in _pieces)
            {
                piece.Body.WakeUp();
            }
        }

        // Made ahead of time, so that a cut creates no objects.
        private void FillPool()
        {
            for (var i = 0; i < _settings.LivePieceBudget; i++)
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
