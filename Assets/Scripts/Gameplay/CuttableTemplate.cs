using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Written by the toy baker. Positions are in template units, before a piece's size is applied.
    public class CuttableTemplate : ScriptableObject
    {
        [Tooltip("Counter-clockwise, may have dents, no crossing edges.")]
        [SerializeField] private Vector2[] _outline;
        [Tooltip("The toy's model in template units, facing -Z. Pieces show it trimmed to their outlines.")]
        [SerializeField] private Mesh _model;
        [SerializeField] private Material _modelMaterial;
        [Tooltip("Cream on the left half of its texture, the dark cut line on the right.")]
        [SerializeField] private Material _cutEdgeMaterial;

        public Vector2[] Outline => _outline;
        public Mesh Model => _model;
        public Material ModelMaterial => _modelMaterial;
        public Material CutEdgeMaterial => _cutEdgeMaterial;

        public void Initialize(Vector2[] outline, Mesh model, Material modelMaterial, Material cutEdgeMaterial)
        {
            _outline = outline;
            _model = model;
            _modelMaterial = modelMaterial;
            _cutEdgeMaterial = cutEdgeMaterial;
        }
    }
}
