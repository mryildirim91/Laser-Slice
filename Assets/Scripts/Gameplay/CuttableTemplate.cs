using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Written by the artwork baker. Positions are in template units, before a piece's size is applied.
    public class CuttableTemplate : ScriptableObject
    {
        [Tooltip("Convex, counter-clockwise.")]
        [SerializeField] private Vector2[] _outline;
        [SerializeField] private Material _material;
        [Tooltip("The area the artwork covers, in template units.")]
        [SerializeField] private Rect _artworkArea;
        [Tooltip("Where that artwork sits in the texture.")]
        [SerializeField] private Rect _artworkUv;
        [SerializeField] private Vector2 _cutColorUv;
        [SerializeField] private Vector2 _cutLineUv;
        [SerializeField] private Vector2 _sideColorUv;

        [Header("3D trial")]
        [Tooltip("When set, pieces show this model trimmed along their cuts. In template units, facing -Z.")]
        [SerializeField] private Mesh _solidMesh;
        [SerializeField] private Material _solidMaterial;

        public Vector2[] Outline => _outline;
        public Material Material => _material;
        public Vector2 CutColorUv => _cutColorUv;
        public Vector2 CutLineUv => _cutLineUv;
        public Vector2 SideColorUv => _sideColorUv;
        public Mesh SolidMesh => _solidMesh;
        public Material SolidMaterial => _solidMaterial;

        public void Initialize(Vector2[] outline, Material material, Rect artworkArea, Rect artworkUv,
            Vector2 cutColorUv, Vector2 cutLineUv, Vector2 sideColorUv)
        {
            _outline = outline;
            _material = material;
            _artworkArea = artworkArea;
            _artworkUv = artworkUv;
            _cutColorUv = cutColorUv;
            _cutLineUv = cutLineUv;
            _sideColorUv = sideColorUv;
        }

        public void SetSolidModel(Mesh mesh, Material material)
        {
            _solidMesh = mesh;
            _solidMaterial = material;
        }

        public Vector2 ArtworkUv(Vector2 templatePoint)
        {
            return _artworkUv.position
                + Vector2.Scale(Rect.PointToNormalized(_artworkArea, templatePoint), _artworkUv.size);
        }
    }
}
