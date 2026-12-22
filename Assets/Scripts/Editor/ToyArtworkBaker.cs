using System.Collections.Generic;
using System.IO;
using LaserSlice.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LaserSlice.Editor
{
    // One asset per toy, so its settings survive between bakes. Captures the toy's front view and writes
    // the textures, material and template its pieces use.
    [CreateAssetMenu(fileName = "ToyBake", menuName = "Laser Slice/Toy Artwork Bake")]
    public class ToyArtworkBaker : ScriptableObject
    {
        private const int TEXTURE_SIZE = 1024;
        // The rows above the artwork hold the flat colours, so a piece needs only one material.
        private const int ARTWORK_HEIGHT = 960;
        // The captured area is a little wider than the outline, so mipmaps do not bleed into its edges.
        private const float CAPTURE_SIZE = 1.06f;
        private const int COLOR_PASS = 0;
        private const int NORMAL_PASS = 1;

        private static readonly Color FLAT_NORMAL = new(0.5f, 0.5f, 1f, 1f);

        [SerializeField] private GameObject _toyPrefab;
        [SerializeField] private string _templateName = "Block_A";

        [Header("View")]
        [Tooltip("The side of the toy that faces the camera, in the toy's own space.")]
        [SerializeField] private Vector3 _viewFrom = Vector3.up;
        [SerializeField] private Vector3 _screenUp = Vector3.back;

        [Header("Shape")]
        [Tooltip("Above 0, the outline is a square with corners this big, for blocks. 0 follows the toy.")]
        [SerializeField, Range(0f, 0.2f)] private float _cornerChamfer = 0.06f;
        [SerializeField, Range(3, 16)] private int _maximumVertices = 12;
        [Tooltip("Parts cut off each side, as a fraction of the front view's width or height.")]
        [SerializeField, Range(0f, 0.45f)] private float _cropLeft;
        [SerializeField, Range(0f, 0.45f)] private float _cropRight;
        [SerializeField, Range(0f, 0.45f)] private float _cropBottom;
        [SerializeField, Range(0f, 0.45f)] private float _cropTop;
        [Tooltip("Lengthens the middle until width / height reaches this. 0 leaves the toy as it is.")]
        [SerializeField, Min(0f)] private float _stretchToAspect;
        [Tooltip("Keeps the template's current outline, for one that was edited by hand.")]
        [SerializeField] private bool _keepOutline;
        [Tooltip("Trial: pieces show the trimmed 3D model instead of the baked picture. Ignores cropping.")]
        [SerializeField] private bool _solidModel;

        [Header("Colours")]
        [Tooltip("Shows wherever the outline is larger than the toy. Use the toy's body colour.")]
        [SerializeField] private Color _fillColor = new(0.937f, 0.204f, 0.141f);
        [Tooltip("Replaces the fill colour below Lower Fill Height.")]
        [SerializeField] private Color _lowerFillColor = new(0.16f, 0.11f, 0.14f);
        [SerializeField, Range(0f, 1f)] private float _lowerFillHeight;
        [SerializeField] private Color _sideColor = new(0.62f, 0.13f, 0.09f);
        [SerializeField] private Color _cutColor = new(1f, 0.93f, 0.76f);
        [SerializeField] private Color _cutLineColor = new(0.22f, 0.14f, 0.1f);

        [ContextMenu("Bake")]
        private void Bake()
        {
            if (_toyPrefab == null || string.IsNullOrWhiteSpace(_templateName))
            {
                Debug.LogError($"{name}: Toy Prefab and Template Name must be set.", this);
                return;
            }

            var folder = $"Assets/Art/Toys/{_templateName}";
            var templatePath = $"{folder}/{_templateName}.asset";
            var template = AssetDatabase.LoadAssetAtPath<CuttableTemplate>(templatePath);

            Capture(out var color, out var normal, out var outline);
            if (_keepOutline && template != null)
            {
                outline = new List<Vector2>(template.Outline);
            }

            if (!IsConvex(outline))
            {
                Debug.LogError($"{name}: The outline has no area, is not convex or is not counter-clockwise.", this);
                DestroyImmediate(color);
                DestroyImmediate(normal);
                return;
            }

            Directory.CreateDirectory(folder);
            var colorMap = SaveTexture($"{folder}/{_templateName}_Color.png", color, TextureImporterType.Default);
            var normalMap = SaveTexture($"{folder}/{_templateName}_Normal.png", normal, TextureImporterType.NormalMap);
            var material = SaveMaterial($"{folder}/{_templateName}.mat", colorMap, normalMap);

            var isNew = template == null;
            if (isNew)
            {
                template = CreateInstance<CuttableTemplate>();
            }

            var artworkHeight = (float)ARTWORK_HEIGHT / TEXTURE_SIZE;
            var stripV = (1f + artworkHeight) * 0.5f;
            template.Initialize(outline.ToArray(), material,
                new Rect(-CAPTURE_SIZE * 0.5f, -CAPTURE_SIZE * 0.5f, CAPTURE_SIZE, CAPTURE_SIZE),
                new Rect(0f, 0f, 1f, artworkHeight),
                new Vector2(1f / 6f, stripV), new Vector2(0.5f, stripV), new Vector2(5f / 6f, stripV));

            template.SetSolidModel(
                _solidModel ? SaveMesh($"{folder}/{_templateName}_Mesh.asset") : null,
                _solidModel ? _toyPrefab.GetComponentInChildren<MeshRenderer>().sharedMaterial : null);

            if (isNew)
            {
                AssetDatabase.CreateAsset(template, templatePath);
            }
            else
            {
                EditorUtility.SetDirty(template);
            }

            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(template);
        }

        // Public so the result can be looked at without writing any asset.
        public void Capture(out Texture2D color, out Texture2D normal, out List<Vector2> outline)
        {
            var mesh = ViewMesh(out var kept);
            var sourceMaterial = _toyPrefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            var material = new Material(Shader.Find("Hidden/LaserSlice/ArtworkCapture"));
            material.SetTexture("_BaseMap", sourceMaterial.GetTexture("_BaseMap"));
            material.SetColor("_BaseColor", sourceMaterial.GetColor("_BaseColor"));

            color = Render(mesh, material, COLOR_PASS, false);
            PaintColor(color, kept);
            normal = Render(mesh, material, NORMAL_PASS, true);
            PaintNormal(normal, kept);
            outline = _cornerChamfer > 0f ? ChamferedSquare() : SimplifiedHull(mesh, kept);

            DestroyImmediate(material);
            DestroyImmediate(mesh);
        }

        // The turned and framed copy of the model, which lines up with the template's outline.
        private Mesh SaveMesh(string path)
        {
            var mesh = ViewMesh(out _);
            mesh.name = $"{_templateName}_Mesh";

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            // Copied into the old asset, so references to it survive.
            EditorUtility.CopySerialized(mesh, existing);
            DestroyImmediate(mesh);
            return existing;
        }

        // A copy of the toy's mesh, turned to face the camera and lengthened. The part to keep ends up
        // centred, with its longer side 1 unit.
        private Mesh ViewMesh(out Rect kept)
        {
            var filter = _toyPrefab.GetComponentInChildren<MeshFilter>();
            var source = filter.sharedMesh;
            var toToy = _toyPrefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var turn = Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(-_viewFrom, _screenUp)));
            var toView = turn * toToy;
            var normalToView = toView.inverse.transpose;

            var vertices = source.vertices;
            var normals = source.normals;
            var bounds = new Bounds(toView.MultiplyPoint3x4(vertices[0]), Vector3.zero);
            for (var i = 0; i < vertices.Length; i++)
            {
                vertices[i] = toView.MultiplyPoint3x4(vertices[i]);
                normals[i] = normalToView.MultiplyVector(normals[i]).normalized;
                bounds.Encapsulate(vertices[i]);
            }

            var min = (Vector2)bounds.min;
            var size = (Vector2)bounds.size;
            kept = Rect.MinMaxRect(min.x + size.x * _cropLeft, min.y + size.y * _cropBottom,
                min.x + size.x * (1f - _cropRight), min.y + size.y * (1f - _cropTop));

            // The two halves move apart, so whatever does not span the middle keeps its shape.
            var stretch = Mathf.Max(0f, _stretchToAspect * kept.height - kept.width) * 0.5f;
            for (var i = 0; i < vertices.Length; i++)
            {
                vertices[i].x += vertices[i].x > bounds.center.x ? stretch : -stretch;
            }

            kept.xMin -= stretch;
            kept.xMax += stretch;

            var centre = new Vector3(kept.center.x, kept.center.y, bounds.center.z);
            var scale = 1f / Mathf.Max(kept.width, kept.height);
            for (var i = 0; i < vertices.Length; i++)
            {
                vertices[i] = (vertices[i] - centre) * scale;
            }

            var keptSize = kept.size * scale;
            kept = new Rect(-keptSize * 0.5f, keptSize);

            return new Mesh { vertices = vertices, normals = normals, uv = source.uv, triangles = source.triangles };
        }

        private static Texture2D Render(Mesh mesh, Material material, int pass, bool linear)
        {
            var target = new RenderTexture(TEXTURE_SIZE, ARTWORK_HEIGHT, 24, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB) { antiAliasing = 4 };

            // The camera sits on -Z and looks along +Z, as the game camera does.
            var view = Matrix4x4.TRS(new Vector3(0f, 0f, -10f), Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
            var half = CAPTURE_SIZE * 0.5f;
            var commands = new CommandBuffer();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(view, Matrix4x4.Ortho(-half, half, -half, half, 0.1f, 100f));
            commands.DrawMesh(mesh, Matrix4x4.identity, material, 0, pass);
            Graphics.ExecuteCommandBuffer(commands);

            var texture = new Texture2D(TEXTURE_SIZE, TEXTURE_SIZE, TextureFormat.RGBA32, false, linear);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0f, 0f, TEXTURE_SIZE, ARTWORK_HEIGHT), 0, 0);
            RenderTexture.active = previous;

            commands.Release();
            target.Release();
            DestroyImmediate(target);
            return texture;
        }

        // Fills behind the toy and writes the flat colour strip.
        private void PaintColor(Texture2D texture, Rect kept)
        {
            var lowerTop = _lowerFillHeight > 0f ? kept.yMin + kept.height * _lowerFillHeight : float.NegativeInfinity;
            var pixels = texture.GetPixels();
            for (var i = 0; i < pixels.Length; i++)
            {
                var x = i % TEXTURE_SIZE;
                var y = i / TEXTURE_SIZE;
                if (y >= ARTWORK_HEIGHT)
                {
                    pixels[i] = x < TEXTURE_SIZE / 3 ? _cutColor
                        : x < TEXTURE_SIZE * 2 / 3 ? _cutLineColor
                        : _sideColor;
                    continue;
                }

                var point = PixelPosition(x, y);
                var toy = kept.Contains(point) ? pixels[i] : Color.clear;
                var fill = point.y < lowerTop ? _lowerFillColor : _fillColor;
                // Blend in linear space, or the toy's edge would get a dark fringe.
                var blended = (toy.linear + fill.linear * (1f - toy.a)).gamma;
                blended.a = 1f;
                pixels[i] = blended;
            }

            texture.SetPixels(pixels);
            texture.Apply();
        }

        // The filled areas and the colour strip are flat.
        private static void PaintNormal(Texture2D texture, Rect kept)
        {
            var pixels = texture.GetPixels();
            for (var i = 0; i < pixels.Length; i++)
            {
                var x = i % TEXTURE_SIZE;
                var y = i / TEXTURE_SIZE;
                var toy = y < ARTWORK_HEIGHT && kept.Contains(PixelPosition(x, y)) ? pixels[i] : Color.clear;
                var blended = toy + FLAT_NORMAL * (1f - toy.a);
                blended.a = 1f;
                pixels[i] = blended;
            }

            texture.SetPixels(pixels);
            texture.Apply();
        }

        // Where an artwork pixel lies, in template units.
        private static Vector2 PixelPosition(int x, int y)
        {
            return new Vector2((x + 0.5f) / TEXTURE_SIZE - 0.5f, (y + 0.5f) / ARTWORK_HEIGHT - 0.5f) * CAPTURE_SIZE;
        }

        private List<Vector2> ChamferedSquare()
        {
            const float HALF = 0.5f;
            var inner = HALF - _cornerChamfer;
            return new List<Vector2>
            {
                new(-inner, -HALF), new(inner, -HALF), new(HALF, -inner), new(HALF, inner),
                new(inner, HALF), new(-inner, HALF), new(-HALF, inner), new(-HALF, -inner)
            };
        }

        // The convex hull of the kept part, reduced by dropping whichever corner loses the least area.
        private List<Vector2> SimplifiedHull(Mesh mesh, Rect kept)
        {
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var points = new List<Vector2>();
            for (var i = 0; i < triangles.Length; i += 3)
            {
                var triangle = new List<Vector2>
                {
                    vertices[triangles[i]], vertices[triangles[i + 1]], vertices[triangles[i + 2]]
                };
                // Clipping the triangles, not the finished hull, keeps the shape right where a part is cropped.
                triangle = Clip(triangle, kept.min, Vector2.right);
                triangle = Clip(triangle, kept.min, Vector2.up);
                triangle = Clip(triangle, kept.max, Vector2.left);
                triangle = Clip(triangle, kept.max, Vector2.down);
                points.AddRange(triangle);
            }

            var hull = ConvexHull(points);
            while (hull.Count > _maximumVertices)
            {
                var flattest = 0;
                var smallest = float.PositiveInfinity;
                for (var i = 0; i < hull.Count; i++)
                {
                    var previous = hull[(i + hull.Count - 1) % hull.Count];
                    var area = Cross(hull[i] - previous, hull[(i + 1) % hull.Count] - previous);
                    if (area < smallest)
                    {
                        smallest = area;
                        flattest = i;
                    }
                }

                hull.RemoveAt(flattest);
            }

            return hull;
        }

        private static List<Vector2> Clip(List<Vector2> points, Vector2 linePoint, Vector2 normal)
        {
            var result = new List<Vector2>();
            PolygonSlicer.Clip(points, new List<bool>(new bool[points.Count]), linePoint, normal, result,
                new List<bool>());
            return result;
        }

        // Andrew's monotone chain. Counter-clockwise, without points that lie on an edge.
        private static List<Vector2> ConvexHull(List<Vector2> points)
        {
            var sorted = new List<Vector2>(points);
            sorted.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));

            var hull = new List<Vector2>();
            // The lower side from left to right, then the upper side back again.
            for (var pass = 0; pass < 2; pass++)
            {
                var start = hull.Count;
                foreach (var point in sorted)
                {
                    while (hull.Count >= start + 2
                        && Cross(hull[^1] - hull[^2], point - hull[^2]) <= 1e-7f)
                    {
                        hull.RemoveAt(hull.Count - 1);
                    }

                    hull.Add(point);
                }

                // The next side starts with this side's last point.
                hull.RemoveAt(hull.Count - 1);
                sorted.Reverse();
            }

            return hull;
        }

        // A dent or a clockwise order makes the area differ from the hull's.
        private static bool IsConvex(List<Vector2> outline)
        {
            return outline.Count >= 3 && PolygonSlicer.Area(outline) > 0.001f
                && PolygonSlicer.Area(ConvexHull(outline)) - PolygonSlicer.Area(outline) < 0.0001f;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }

        private static Texture2D SaveTexture(string path, Texture2D texture, TextureImporterType type)
        {
            File.WriteAllBytes(path, texture.EncodeToPNG());
            DestroyImmediate(texture);
            AssetDatabase.Refresh();

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = TEXTURE_SIZE;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material SaveMaterial(string path, Texture2D colorMap, Texture2D normalMap)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetTexture("_BaseMap", colorMap);
            material.SetTexture("_BumpMap", normalMap);
            material.EnableKeyword("_NORMALMAP");
            // 1 is "no specular highlights".
            material.SetFloat("_SpecularHighlights", 1f);
            material.DisableKeyword("_SPECGLOSSMAP");
            material.DisableKeyword("_SPECULAR_COLOR");
            // The same faint glow as the pack's atlas material.
            material.SetTexture("_EmissionMap", colorMap);
            material.SetColor("_EmissionColor", new Color(0.1f, 0.1f, 0.1f));
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(material);
            return material;
        }

        // For outlines edited by hand: Edit Collider on an uncut piece in Play Mode, then run this.
        [MenuItem("CONTEXT/PolygonCollider2D/Copy Outline To Template")]
        private static void CopyOutlineToTemplate(MenuCommand command)
        {
            var collider = (PolygonCollider2D)command.context;
            var piece = collider.GetComponent<CuttableBody>();
            if (piece == null || piece.Outline.Count == 0 || piece.CutEdges.Contains(true))
            {
                Debug.LogError($"{collider.name}: Use this on an uncut piece in Play Mode.", collider);
                return;
            }

            var serializedPiece = new SerializedObject(piece);
            var template = (CuttableTemplate)serializedPiece.FindProperty("_template").objectReferenceValue;
            var size = serializedPiece.FindProperty("_size").floatValue;

            var points = new List<Vector2>();
            foreach (var point in collider.GetPath(0))
            {
                points.Add((point + collider.offset) / size);
            }

            if (PolygonSlicer.Area(points) < 0f)
            {
                points.Reverse();
            }

            if (!IsConvex(points))
            {
                Debug.LogError($"{collider.name}: The outline has no area or is not convex.", collider);
                return;
            }

            var serializedTemplate = new SerializedObject(template);
            var outline = serializedTemplate.FindProperty("_outline");
            outline.arraySize = points.Count;
            for (var i = 0; i < points.Count; i++)
            {
                outline.GetArrayElementAtIndex(i).vector2Value = points[i];
            }

            serializedTemplate.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(template);
            Debug.Log($"{template.name}: Outline updated. Tick Keep Outline on its bake asset.", template);
        }
    }
}
