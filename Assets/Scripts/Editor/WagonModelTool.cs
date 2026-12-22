using System.Collections.Generic;
using LaserSlice.Gameplay;
using UnityEditor;
using UnityEngine;

namespace LaserSlice.Editor
{
    // Saves a copy of the pack's wagon with a longer middle and without its couplers and studs, so it has a
    // wide flat top. The copy keeps the original's local space, so it drops into the toy in place of it.
    public static class WagonModelTool
    {
        private const string SOURCE_PATH =
            "Assets/Low-Poly_Mega_Pack/Prefabs/Toys-Low_Poly_Big_Pack/trainTrailer_1.prefab";
        private const string TARGET_PATH = "Assets/Art/Toys/WagonModel.asset";

        // Parts cut off, as a fraction of the side view's width or height.
        private const float CROP_SIDE = 0.27f;
        private const float CROP_TOP = 0.09f;
        // Width / height after the middle is lengthened.
        private const float ASPECT = 1.913f;

        [MenuItem("Laser Slice/Build Wagon Model")]
        private static void Save()
        {
            var mesh = Build();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(TARGET_PATH);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, TARGET_PATH);
                existing = mesh;
            }
            else
            {
                // Copied into the old asset, so references to it survive.
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
            }

            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(existing);
        }

        private static Mesh Build()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SOURCE_PATH);
            var filter = prefab.GetComponentInChildren<MeshFilter>();
            var source = PieceMesh.From(filter.sharedMesh);
            // The wagon is seen from its +X side, so in view space x runs along it and y is up.
            var toView = Matrix4x4.Rotate(Quaternion.Euler(0f, 90f, 0f)) * filter.transform.localToWorldMatrix;

            var view = new PieceMesh();
            var bounds = new Bounds(toView.MultiplyPoint3x4(source.Vertices[0]), Vector3.zero);
            for (var i = 0; i < source.Vertices.Count; i++)
            {
                var position = toView.MultiplyPoint3x4(source.Vertices[i]);
                view.AddVertex(position, toView.MultiplyVector(source.Normals[i]).normalized, source.Uvs[i]);
                bounds.Encapsulate(position);
            }

            var left = bounds.min.x + bounds.size.x * CROP_SIDE;
            var right = bounds.max.x - bounds.size.x * CROP_SIDE;
            var top = bounds.max.y - bounds.size.y * CROP_TOP;
            // The two halves move apart, so whatever does not span the middle keeps its shape.
            var stretch = Mathf.Max(0f, ASPECT * (top - bounds.min.y) - (right - left)) * 0.5f;

            // The cut-off ends are left open. Their edges are seen edge-on, so the holes never show.
            var toLocal = toView.inverse;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var polygon = new List<Corner>();
            var spare = new List<Corner>();
            for (var t = 0; t < source.Triangles.Count; t += 3)
            {
                polygon.Clear();
                for (var k = 0; k < 3; k++)
                {
                    polygon.Add(view.CornerAt(source.Triangles[t + k]));
                }

                Corner.Clip(polygon, spare, Vector3.right, left);
                Corner.Clip(polygon, spare, Vector3.left, -right);
                Corner.Clip(polygon, spare, Vector3.down, -top);

                for (var i = 2; i < polygon.Count; i++)
                {
                    foreach (var corner in new[] { polygon[0], polygon[i - 1], polygon[i] })
                    {
                        var position = corner.Position;
                        position.x += position.x > bounds.center.x ? stretch : -stretch;
                        triangles.Add(vertices.Count);
                        vertices.Add(toLocal.MultiplyPoint3x4(position));
                        normals.Add(toLocal.MultiplyVector(corner.Normal).normalized);
                        uvs.Add(corner.Uv);
                    }
                }
            }

            var mesh = new Mesh { name = "WagonModel" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }
    }
}
