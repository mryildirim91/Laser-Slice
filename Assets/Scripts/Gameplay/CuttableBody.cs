using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // One piece: a whole toy or a fragment of one. The outline stays in the toy's original local space,
    // so the artwork cannot drift over repeated cuts.
    [RequireComponent(typeof(Rigidbody2D), typeof(PolygonCollider2D))]
    public class CuttableBody : MonoBehaviour
    {
        [SerializeField] private CuttableTemplate _template;
        [Tooltip("Scales the template outline. The transform scale stays 1.")]
        [SerializeField, Min(0.1f)] private float _size = 1f;

        private readonly List<Vector2> _outline = new();
        private readonly List<bool> _cutEdges = new();
        private SliceSettings _settings;
        private FragmentMeshBuilder _meshBuilder;
        private PolygonCollider2D _collider;
        private Mesh _mesh;

        public Rigidbody2D Body { get; private set; }
        public List<Vector2> Outline => _outline;
        public List<bool> CutEdges => _cutEdges;

        // For a piece placed in a level: the whole template outline.
        public void Initialize(SliceSettings settings, FragmentMeshBuilder meshBuilder)
        {
            if (_template == null)
            {
                Debug.LogError($"{name}: Template is not assigned.", this);
                gameObject.SetActive(false);
                return;
            }

            _outline.Clear();
            _cutEdges.Clear();
            foreach (var point in _template.Outline)
            {
                _outline.Add(point * _size);
                _cutEdges.Add(false);
            }

            Build(settings, meshBuilder);
        }

        // For a fragment: part of the parent's outline, in the same local space.
        public void Initialize(CuttableBody parent, List<Vector2> outline, List<bool> cutEdges)
        {
            _template = parent._template;
            _size = parent._size;
            CopyOutline(outline, cutEdges);
            Build(parent._settings, parent._meshBuilder);
        }

        // For the parent of a cut, which becomes one of the two fragments.
        public void SetOutline(List<Vector2> outline, List<bool> cutEdges)
        {
            CopyOutline(outline, cutEdges);
            Rebuild();
        }

        private void CopyOutline(List<Vector2> outline, List<bool> cutEdges)
        {
            _outline.Clear();
            _outline.AddRange(outline);
            _cutEdges.Clear();
            _cutEdges.AddRange(cutEdges);
        }

        private void Build(SliceSettings settings, FragmentMeshBuilder meshBuilder)
        {
            _settings = settings;
            _meshBuilder = meshBuilder;

            Body = GetComponent<Rigidbody2D>();
            // Mass then follows the collider's area, and Unity derives the centre of mass and inertia.
            Body.useAutoMass = true;
            _collider = GetComponent<PolygonCollider2D>();

            _mesh = new Mesh { name = "Fragment" };
            _mesh.MarkDynamic();
            GetComponentInChildren<MeshFilter>().sharedMesh = _mesh;
            // The solid model keeps its own material; the second one colours the cut edges.
            GetComponentInChildren<MeshRenderer>().sharedMaterials = _template.SolidMesh != null
                ? new[] { _template.SolidMaterial, _template.Material }
                : new[] { _template.Material };

            Rebuild();
        }

        private void Rebuild()
        {
            _collider.pathCount = 1;
            _collider.SetPath(0, _outline);
            if (_template.SolidMesh != null)
            {
                _meshBuilder.BuildSolid(_mesh, _outline, _cutEdges, _template, _size, _settings);
            }
            else
            {
                _meshBuilder.Build(_mesh, _outline, _cutEdges, _template, _size, _settings);
            }
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
        }
    }
}
