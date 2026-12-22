using System.IO;
using LaserSlice.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LaserSlice.Editor
{
    // Captures a toy's front view and writes the texture, material and template its pieces use.
    public class ToyArtworkBaker : ScriptableWizard
    {
        private const int TEXTURE_SIZE = 512;
        // The rows above the artwork hold the flat colours, so a piece needs only one material.
        private const int ARTWORK_HEIGHT = 480;
        // The captured area is a little wider than the outline, so mipmaps do not bleed into its edges.
        private const float CAPTURE_SIZE = 1.06f;

        [SerializeField] private GameObject _toyPrefab;
        [SerializeField] private string _templateName = "Block_A";
        [Tooltip("The side of the toy that faces the camera, in the toy's own space.")]
        [SerializeField] private Vector3 _viewFrom = Vector3.up;
        [SerializeField] private Vector3 _screenUp = Vector3.back;
        [Tooltip("Shows wherever the outline is larger than the toy. Use the toy's body colour.")]
        [SerializeField] private Color _fillColor = new(0.937f, 0.204f, 0.141f);
        [SerializeField] private Color _sideColor = new(0.62f, 0.13f, 0.09f);
        [SerializeField] private Color _cutColor = new(1f, 0.93f, 0.76f);
        [SerializeField] private Color _cutLineColor = new(0.22f, 0.14f, 0.1f);
        [Tooltip("Corner size of the square outline, as a fraction of its width.")]
        [SerializeField, Range(0.01f, 0.2f)] private float _cornerChamfer = 0.06f;

        [MenuItem("Laser Slice/Bake Toy Artwork")]
        private static void Open()
        {
            DisplayWizard<ToyArtworkBaker>("Bake Toy Artwork", "Bake");
        }

        private void OnWizardUpdate()
        {
            isValid = _toyPrefab != null && !string.IsNullOrWhiteSpace(_templateName);
        }

        private void OnWizardCreate()
        {
            var folder = $"Assets/Art/Toys/{_templateName}";
            Directory.CreateDirectory(folder);

            var texturePath = $"{folder}/{_templateName}_Color.png";
            var artwork = Capture(_toyPrefab, _viewFrom, _screenUp, _fillColor, _sideColor, _cutColor, _cutLineColor);
            File.WriteAllBytes(texturePath, artwork.EncodeToPNG());
            DestroyImmediate(artwork);
            AssetDatabase.Refresh();

            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = TEXTURE_SIZE;
            importer.SaveAndReimport();

            var material = SaveMaterial($"{folder}/{_templateName}.mat",
                AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            var template = SaveTemplate($"{folder}/{_templateName}.asset", material);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(template);
        }

        // Public so the result can be looked at without writing any asset.
        public static Texture2D Capture(GameObject prefab, Vector3 viewFrom, Vector3 screenUp,
            Color fill, Color side, Color cut, Color cutLine)
        {
            var mesh = prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
            var sourceMaterial = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            var material = new Material(Shader.Find("Hidden/LaserSlice/ArtworkCapture"));
            material.SetTexture("_BaseMap", sourceMaterial.GetTexture("_BaseMap"));
            material.SetColor("_BaseColor", sourceMaterial.GetColor("_BaseColor"));

            var target = new RenderTexture(TEXTURE_SIZE, ARTWORK_HEIGHT, 24, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB) { antiAliasing = 4 };

            // The camera sits on -Z and looks along +Z, as the game camera does.
            var view = Matrix4x4.TRS(new Vector3(0f, 0f, -10f), Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
            var half = CAPTURE_SIZE * 0.5f;
            var commands = new CommandBuffer();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(view, Matrix4x4.Ortho(-half, half, -half, half, 0.1f, 100f));
            var model = ModelMatrix(prefab, viewFrom, screenUp);
            for (var i = 0; i < mesh.subMeshCount; i++)
            {
                commands.DrawMesh(mesh, model, material, i);
            }

            Graphics.ExecuteCommandBuffer(commands);

            var texture = new Texture2D(TEXTURE_SIZE, TEXTURE_SIZE, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0f, 0f, TEXTURE_SIZE, ARTWORK_HEIGHT), 0, 0);
            RenderTexture.active = previous;

            Paint(texture, fill, side, cut, cutLine);

            commands.Release();
            target.Release();
            DestroyImmediate(target);
            DestroyImmediate(material);
            return texture;
        }

        // Turns the chosen side to the camera, centres the toy and makes its front view 1 unit wide.
        private static Matrix4x4 ModelMatrix(GameObject prefab, Vector3 viewFrom, Vector3 screenUp)
        {
            var filter = prefab.GetComponentInChildren<MeshFilter>();
            var toToy = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var turn = Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(-viewFrom, screenUp)));
            var toView = turn * toToy;

            var meshBounds = filter.sharedMesh.bounds;
            var bounds = new Bounds(toView.MultiplyPoint3x4(meshBounds.center), Vector3.zero);
            for (var corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                bounds.Encapsulate(toView.MultiplyPoint3x4(meshBounds.center + Vector3.Scale(meshBounds.extents, sign)));
            }

            var scale = 1f / Mathf.Max(bounds.size.x, bounds.size.y);
            return Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-bounds.center) * toView;
        }

        // Fills behind the toy and writes the flat colour strip.
        private static void Paint(Texture2D texture, Color fill, Color side, Color cut, Color cutLine)
        {
            var pixels = texture.GetPixels();
            for (var i = 0; i < pixels.Length; i++)
            {
                var x = i % TEXTURE_SIZE;
                if (i / TEXTURE_SIZE >= ARTWORK_HEIGHT)
                {
                    pixels[i] = x < TEXTURE_SIZE / 3 ? cut : x < TEXTURE_SIZE * 2 / 3 ? cutLine : side;
                    continue;
                }

                // Blend in linear space, or the toy's edge would get a dark fringe.
                var blended = (pixels[i].linear + fill.linear * (1f - pixels[i].a)).gamma;
                blended.a = 1f;
                pixels[i] = blended;
            }

            texture.SetPixels(pixels);
            texture.Apply();
        }

        private static Material SaveMaterial(string path, Texture2D texture)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetTexture("_BaseMap", texture);
            // 1 is "no specular highlights".
            material.SetFloat("_SpecularHighlights", 1f);
            material.DisableKeyword("_SPECGLOSSMAP");
            material.DisableKeyword("_SPECULAR_COLOR");
            // The same faint glow as the pack's atlas material.
            material.SetTexture("_EmissionMap", texture);
            material.SetColor("_EmissionColor", new Color(0.1f, 0.1f, 0.1f));
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(material);
            return material;
        }

        private CuttableTemplate SaveTemplate(string path, Material material)
        {
            var template = AssetDatabase.LoadAssetAtPath<CuttableTemplate>(path);
            var isNew = template == null;
            if (isNew)
            {
                template = CreateInstance<CuttableTemplate>();
            }

            var half = 0.5f;
            var inner = half - _cornerChamfer;
            var outline = new Vector2[]
            {
                new(-inner, -half), new(inner, -half), new(half, -inner), new(half, inner),
                new(inner, half), new(-inner, half), new(-half, inner), new(-half, -inner)
            };

            var artworkHeight = (float)ARTWORK_HEIGHT / TEXTURE_SIZE;
            var stripV = (1f + artworkHeight) * 0.5f;
            template.Initialize(outline, material,
                new Rect(-CAPTURE_SIZE * 0.5f, -CAPTURE_SIZE * 0.5f, CAPTURE_SIZE, CAPTURE_SIZE),
                new Rect(0f, 0f, 1f, artworkHeight),
                new Vector2(1f / 6f, stripV), new Vector2(0.5f, stripV), new Vector2(5f / 6f, stripV));

            if (isNew)
            {
                AssetDatabase.CreateAsset(template, path);
            }
            else
            {
                EditorUtility.SetDirty(template);
            }

            return template;
        }
    }
}
