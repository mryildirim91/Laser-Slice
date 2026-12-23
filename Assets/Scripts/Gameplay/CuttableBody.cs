using UnityEngine;

namespace LaserSlice.Gameplay
{
    // One piece: a whole toy or a fragment of one, as a 3D body locked to the board plane.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(Rigidbody))]
    [RequireComponent(typeof(MeshCollider))]
    public class CuttableBody : MonoBehaviour
    {
        private const string LAYER = "Piece";

        private SliceSettings _settings;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private MeshCollider _meshCollider;
        private Material _toyMaterial;
        // Made for this piece by a cut. A whole toy shows the pack's own mesh, which is never written to.
        private Mesh _mesh;

        public Rigidbody Body { get; private set; }
        public PieceMesh Shape { get; private set; }
        // Of the collision shape, as the camera sees it.
        public float Area { get; private set; }
        // This piece's share of the level's starting area, set by the field.
        public float Contribution { get; set; }

        // Places the piece's local space on the board. Uses the body's pose, because the Transform is
        // interpolated and lags behind it.
        public Matrix4x4 ToBoard => Matrix4x4.TRS(Body.position, Body.rotation, transform.lossyScale);

        // For a toy placed in a level. Returns false when the toy cannot be cut.
        public bool Initialize(SliceSettings settings)
        {
            SetUpBody(settings);
            var mesh = _meshFilter.sharedMesh;
            if (mesh == null || !mesh.isReadable)
            {
                Debug.LogError($"{name}: The mesh is missing or does not have Read/Write turned on.", this);
                gameObject.SetActive(false);
                return false;
            }

            _toyMaterial = _meshRenderer.sharedMaterial;
            Shape = PieceMesh.From(mesh);
            SetColliderAndMass(mesh);
            return true;
        }

        // For a fragment of the parent, in the same local space.
        public void Initialize(CuttableBody parent, PieceMesh shape)
        {
            _toyMaterial = parent._toyMaterial;
            SetUpBody(parent._settings);
            // Otherwise Unity's defaults apply, and the two halves of a cut fall differently.
            Body.linearDamping = parent.Body.linearDamping;
            Body.angularDamping = parent.Body.angularDamping;
            SetShape(shape);
        }

        public void SetShape(PieceMesh shape)
        {
            Shape = shape;
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Fragment" };
            }

            var toLocal = ToBoard.inverse;
            CutEdgeBand.Write(shape, _mesh, toLocal.MultiplyVector(Vector3.forward).normalized,
                transform.lossyScale.x, _settings.CutEdgeBandWidth);
            _meshFilter.sharedMesh = _mesh;
            // The toy's triangles, then the cut edges.
            _meshRenderer.sharedMaterials = new[] { _toyMaterial, _settings.CutEdgeMaterial };
            SetColliderAndMass(_mesh);
        }

        private void SetUpBody(SliceSettings settings)
        {
            _settings = settings;
            gameObject.layer = LayerMask.NameToLayer(LAYER);
            _meshFilter = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
            _meshCollider = GetComponent<MeshCollider>();

            Body = GetComponent<Rigidbody>();
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            // A new collider can overlap a neighbour, which would otherwise fire it away.
            Body.maxDepenetrationVelocity = settings.MaximumPushOutSpeed;
            Body.sleepThreshold = settings.SleepThreshold;
            // A fragment used again had its collisions turned off when it was collected.
            Body.detectCollisions = true;
        }

        private void SetColliderAndMass(Mesh mesh)
        {
            // Cleared first, or a mesh that was changed in place keeps its old collision shape.
            _meshCollider.sharedMesh = null;
            _meshCollider.convex = true;
            _meshCollider.sharedMesh = mesh;
            _meshCollider.sharedMaterial = _settings.PieceMaterial;
            // Mass follows the area the camera sees, and Unity derives the centre of mass.
            Area = MeshSlicer.ViewArea(Shape, ToBoard, out _);
            Body.mass = Area;
            LockToBoard();
        }

        // Unity applies the rotation locks along the body's principal axes of inertia, not along the board's. So
        // the Z principal axis has to be the view axis, or a toy turned to show its side tips towards the camera.
        private void LockToBoard()
        {
            var view = Quaternion.Inverse(Body.rotation) * Vector3.forward;
            // A locked axis reads as no inertia, so unlock to measure it.
            Body.constraints = RigidbodyConstraints.None;
            Body.ResetInertiaTensor();
            var principal = Quaternion.Inverse(Body.inertiaTensorRotation) * view;
            var aboutView = Vector3.Dot(Body.inertiaTensor, Vector3.Scale(principal, principal));
            Body.inertiaTensorRotation = Quaternion.FromToRotation(Vector3.forward, view);
            Body.inertiaTensor = Vector3.one * aboutView;
            Body.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationX |
                               RigidbodyConstraints.FreezeRotationY;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }
    }
}
