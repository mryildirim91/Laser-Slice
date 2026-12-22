using System.Collections.Generic;
using System.IO;
using LaserSlice.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LaserSlice.Editor
{
    // One asset per toy, so its settings survive between bakes. Writes what the toy's pieces use: a readable
    // copy of the model, turned to face the camera, and the outline for cutting and physics.
    [CreateAssetMenu(fileName = "ToyBake", menuName = "Laser Slice/Toy Bake")]
    public class ToyArtworkBaker : ScriptableObject
    {
        private const int SILHOUETTE_SIZE = 1024;
        // The captured area is a little wider than the model, so its edges trace cleanly.
        private const float CAPTURE_SIZE = 1.06f;
        // One small texture and material for the cut edges of every toy.
        private const string CUT_EDGE_PATH = "Assets/Art/Toys/CutEdge";

        private static readonly Color CUT_COLOR = new(1f, 0.93f, 0.76f);
        private static readonly Color CUT_LINE_COLOR = new(0.22f, 0.14f, 0.1f);

        [SerializeField] private GameObject _toyPrefab;
        [SerializeField] private string _templateName = "Block_A";

        [Header("View")]
        [Tooltip("The side of the toy that faces the camera, in the toy's own space.")]
        [SerializeField] private Vector3 _viewFrom = Vector3.up;
        [SerializeField] private Vector3 _screenUp = Vector3.back;

        [Header("Shape")]
        [Tooltip("Above 0, the outline is a square with corners this big, for blocks. 0 follows the toy.")]
        [SerializeField, Range(0f, 0.2f)] private float _cornerChamfer = 0.06f;
        [Tooltip("More corners follow the toy more closely.")]
        [SerializeField, Range(3, 40)] private int _maximumVertices = 20;
        [Tooltip("Parts cut off each side, as a fraction of the front view's width or height.")]
        [SerializeField, Range(0f, 0.45f)] private float _cropLeft;
        [SerializeField, Range(0f, 0.45f)] private float _cropRight;
        [SerializeField, Range(0f, 0.45f)] private float _cropBottom;
        [SerializeField, Range(0f, 0.45f)] private float _cropTop;
        [Tooltip("Lengthens the middle until width / height reaches this. 0 leaves the toy as it is.")]
        [SerializeField, Min(0f)] private float _stretchToAspect;
        [Tooltip("Keeps the template's current outline, for one that was edited by hand.")]
        [SerializeField] private bool _keepOutline;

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
            var mesh = ViewMesh(out var kept);

            List<Vector2> outline;
            if (_keepOutline && template != null)
            {
                outline = new List<Vector2>(template.Outline);
            }
            else if (_cornerChamfer > 0f)
            {
                outline = ChamferedSquare();
            }
            else
            {
                outline = TracedOutline(mesh, kept);
                Enclose(outline, mesh.vertices, kept);
            }

            if (!IsValidOutline(outline))
            {
                Debug.LogError($"{name}: The outline has no area, crosses itself or is not counter-clockwise.", this);
                DestroyImmediate(mesh);
                return;
            }

            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();

            var isNew = template == null;
            if (isNew)
            {
                template = CreateInstance<CuttableTemplate>();
            }

            template.Initialize(outline.ToArray(), SaveMesh(mesh, $"{folder}/{_templateName}_Mesh.asset"),
                _toyPrefab.GetComponentInChildren<MeshRenderer>().sharedMaterial, CutEdgeMaterial());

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

        private Mesh SaveMesh(Mesh mesh, string path)
        {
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

        // Unity's sprite tracing of the model's silhouette, reduced to the corner limit.
        private List<Vector2> TracedOutline(Mesh mesh, Rect kept)
        {
            var silhouette = Silhouette(mesh, kept);
            var sprite = Sprite.Create(silhouette, new Rect(0f, 0f, SILHOUETTE_SIZE, SILHOUETTE_SIZE),
                new Vector2(0.5f, 0.5f), SILHOUETTE_SIZE, 0, SpriteMeshType.Tight, Vector4.zero, true);

            // Loose specks trace as paths of their own, so take the largest.
            var outline = new List<Vector2>();
            var path = new List<Vector2>();
            for (var i = 0; i < sprite.GetPhysicsShapeCount(); i++)
            {
                sprite.GetPhysicsShape(i, path);
                if (Mathf.Abs(PolygonSlicer.Area(path)) > Mathf.Abs(PolygonSlicer.Area(outline)))
                {
                    outline = new List<Vector2>(path);
                }
            }

            DestroyImmediate(sprite);
            DestroyImmediate(silhouette);

            // Sprite units are texture widths from the centre.
            for (var i = 0; i < outline.Count; i++)
            {
                outline[i] *= CAPTURE_SIZE;
            }

            if (PolygonSlicer.Area(outline) < 0f)
            {
                outline.Reverse();
            }

            Simplify(outline);
            return outline;
        }

        // The kept part of the model, seen from the front, on a transparent background.
        private static Texture2D Silhouette(Mesh mesh, Rect kept)
        {
            var target = new RenderTexture(SILHOUETTE_SIZE, SILHOUETTE_SIZE, 24, RenderTextureFormat.ARGB32)
                { antiAliasing = 4 };
            var material = new Material(Shader.Find("Hidden/LaserSlice/ArtworkCapture"));

            // The camera sits on -Z and looks along +Z, as the game camera does.
            var view = Matrix4x4.TRS(new Vector3(0f, 0f, -10f), Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
            var half = CAPTURE_SIZE * 0.5f;
            var commands = new CommandBuffer();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(view, Matrix4x4.Ortho(-half, half, -half, half, 0.1f, 100f));
            commands.DrawMesh(mesh, Matrix4x4.identity, material);
            Graphics.ExecuteCommandBuffer(commands);

            var texture = new Texture2D(SILHOUETTE_SIZE, SILHOUETTE_SIZE, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0f, 0f, SILHOUETTE_SIZE, SILHOUETTE_SIZE), 0, 0);
            RenderTexture.active = previous;

            commands.Release();
            target.Release();
            DestroyImmediate(target);
            DestroyImmediate(material);

            // Cropped parts must not be traced.
            var pixels = texture.GetPixels32();
            for (var i = 0; i < pixels.Length; i++)
            {
                var pixel = new Vector2(i % SILHOUETTE_SIZE + 0.5f, i / SILHOUETTE_SIZE + 0.5f);
                if (!kept.Contains((pixel / SILHOUETTE_SIZE - Vector2.one * 0.5f) * CAPTURE_SIZE))
                {
                    pixels[i] = default;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        // Drops whichever corner changes the area least, without making two edges cross.
        private void Simplify(List<Vector2> outline)
        {
            while (outline.Count > _maximumVertices)
            {
                var flattest = -1;
                var smallest = float.PositiveInfinity;
                for (var i = 0; i < outline.Count; i++)
                {
                    var previous = outline[(i + outline.Count - 1) % outline.Count];
                    var next = outline[(i + 1) % outline.Count];
                    var a = outline[i] - previous;
                    var b = next - previous;
                    var area = Mathf.Abs(a.x * b.y - a.y * b.x);
                    if (area < smallest && !CrossesOutline(outline, previous, next))
                    {
                        smallest = area;
                        flattest = i;
                    }
                }

                if (flattest < 0)
                {
                    return;
                }

                outline.RemoveAt(flattest);
            }
        }

        // Pushes each edge out until no corner of the model lies beyond it, or trimming would shave the toy.
        private static void Enclose(List<Vector2> outline, Vector3[] vertices, Rect kept)
        {
            // How far the model reaches past each edge. A vertex counts for the edge nearest to it.
            var reach = new float[outline.Count];
            foreach (Vector2 vertex in vertices)
            {
                if (!kept.Contains(vertex) || PolygonSlicer.Contains(outline, vertex))
                {
                    continue;
                }

                var edge = NearestEdge(outline, vertex, out var distance);
                reach[edge] = Mathf.Max(reach[edge], distance);
            }

            var original = new List<Vector2>(outline);
            for (var i = 0; i < outline.Count; i++)
            {
                var previous = (i + outline.Count - 1) % outline.Count;
                var before = PolygonSlicer.OutwardNormal(original[previous], original[i]);
                var after = PolygonSlicer.OutwardNormal(original[i], original[(i + 1) % original.Count]);
                var cosine = Vector2.Dot(before, after);
                // Where the two moved edges meet. Nearly straight corners have no steady meeting point.
                outline[i] = Mathf.Abs(cosine) > 0.9f
                    ? original[i] + (before + after).normalized * Mathf.Max(reach[previous], reach[i])
                    : original[i] + (before * (reach[previous] - reach[i] * cosine)
                        + after * (reach[i] - reach[previous] * cosine)) / (1f - cosine * cosine);
            }
        }

        private static int NearestEdge(List<Vector2> outline, Vector2 point, out float distance)
        {
            var nearest = 0;
            distance = float.PositiveInfinity;
            for (var i = 0; i < outline.Count; i++)
            {
                var from = outline[i];
                var edge = outline[(i + 1) % outline.Count] - from;
                var time = Mathf.Clamp01(Vector2.Dot(point - from, edge) / edge.sqrMagnitude);
                var toEdge = Vector2.Distance(point, from + edge * time);
                if (toEdge < distance)
                {
                    distance = toEdge;
                    nearest = i;
                }
            }

            return nearest;
        }

        private static bool CrossesOutline(List<Vector2> outline, Vector2 from, Vector2 to)
        {
            for (var i = 0; i < outline.Count; i++)
            {
                if (PolygonSlicer.EdgesCross(from, to, outline[i], outline[(i + 1) % outline.Count]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsValidOutline(List<Vector2> outline)
        {
            return outline.Count >= 3 && PolygonSlicer.Area(outline) > 0.001f && PolygonSlicer.IsSimple(outline);
        }

        // Made once, so its colours can then be changed by hand.
        private static Material CutEdgeMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{CUT_EDGE_PATH}.mat");
            if (material != null)
            {
                return material;
            }

            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            for (var i = 0; i < 16; i++)
            {
                texture.SetPixel(i % 4, i / 4, i % 4 < 2 ? CUT_COLOR : CUT_LINE_COLOR);
            }

            var texturePath = $"{CUT_EDGE_PATH}.png";
            File.WriteAllBytes(texturePath, texture.EncodeToPNG());
            DestroyImmediate(texture);
            AssetDatabase.Refresh();

            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var colors = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);

            material = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            material.SetTexture("_BaseMap", colors);
            // 1 is "no specular highlights".
            material.SetFloat("_SpecularHighlights", 1f);
            material.DisableKeyword("_SPECGLOSSMAP");
            material.DisableKeyword("_SPECULAR_COLOR");
            // The same faint glow as the pack's atlas material.
            material.SetTexture("_EmissionMap", colors);
            material.SetColor("_EmissionColor", new Color(0.1f, 0.1f, 0.1f));
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            AssetDatabase.CreateAsset(material, $"{CUT_EDGE_PATH}.mat");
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

            if (!IsValidOutline(points))
            {
                Debug.LogError($"{collider.name}: The outline has no area or crosses itself.", collider);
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
