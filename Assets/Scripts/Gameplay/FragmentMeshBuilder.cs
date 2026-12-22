using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Front face with the baked artwork, a bevel along each cut edge, and sides for shadows.
    public class FragmentMeshBuilder
    {
        private const float CUT_LINE_FRACTION = 0.25f;
        private const float BAND_LIFT = 0.01f;
        private const float LINE_LIFT = 0.02f;
        // Keeps the bands of two cut edges from z-fighting where they overlap in a corner.
        private const float EDGE_LIFT_STEP = 0.0002f;

        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _triangles = new();
        private readonly List<Vector2> _band = new();
        private readonly List<bool> _bandCutEdges = new();

        public void Build(Mesh mesh, List<Vector2> outline, List<bool> cutEdges, CuttableTemplate template,
            float size, SliceSettings settings)
        {
            _vertices.Clear();
            _normals.Clear();
            _uvs.Clear();
            _triangles.Clear();

            // The camera looks along +Z, so the front face has the smallest Z.
            var front = -settings.PieceDepth * 0.5f;
            AddFront(outline, template, size, front);

            for (var i = 0; i < outline.Count; i++)
            {
                if (!cutEdges[i])
                {
                    continue;
                }

                var width = settings.CutEdgeBandWidth;
                var lift = i * EDGE_LIFT_STEP;
                AddBand(outline, cutEdges, i, width, front - BAND_LIFT - lift, template.CutColorUv);
                AddBand(outline, cutEdges, i, width * CUT_LINE_FRACTION, front - LINE_LIFT - lift,
                    template.CutLineUv);
            }

            AddSides(outline, template.SideColorUv, front, -front);

            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_triangles, 0);
        }

        private void AddFront(List<Vector2> outline, CuttableTemplate template, float size, float z)
        {
            var first = _vertices.Count;
            foreach (var point in outline)
            {
                AddVertex(point, z, Vector3.back, template.ArtworkUv(point / size));
            }

            AddFan(first, outline.Count);
        }

        private void AddBand(List<Vector2> outline, List<bool> cutEdges, int edge, float width, float z,
            Vector2 uv)
        {
            var from = outline[edge];
            var outward = PolygonSlicer.OutwardNormal(from, outline[(edge + 1) % outline.Count]);
            PolygonSlicer.Clip(outline, cutEdges, from - outward * width, outward, _band, _bandCutEdges);

            var first = _vertices.Count;
            var normal = new Vector3(outward.x, outward.y, -1f).normalized;
            foreach (var point in _band)
            {
                AddVertex(point, z, normal, uv);
            }

            AddFan(first, _band.Count);
        }

        private void AddSides(List<Vector2> outline, Vector2 uv, float front, float back)
        {
            for (var i = 0; i < outline.Count; i++)
            {
                var from = outline[i];
                var to = outline[(i + 1) % outline.Count];
                Vector3 normal = PolygonSlicer.OutwardNormal(from, to);

                var first = _vertices.Count;
                AddVertex(from, front, normal, uv);
                AddVertex(to, front, normal, uv);
                AddVertex(from, back, normal, uv);
                AddVertex(to, back, normal, uv);

                AddTriangle(first, first + 1, first + 2);
                AddTriangle(first + 1, first + 3, first + 2);
            }
        }

        private void AddVertex(Vector2 point, float z, Vector3 normal, Vector2 uv)
        {
            _vertices.Add(new Vector3(point.x, point.y, z));
            _normals.Add(normal);
            _uvs.Add(uv);
        }

        // The outline is counter-clockwise and Unity's front faces are clockwise, hence the order.
        private void AddFan(int first, int count)
        {
            for (var i = 1; i < count - 1; i++)
            {
                AddTriangle(first, first + i + 1, first + i);
            }
        }

        private void AddTriangle(int a, int b, int c)
        {
            _triangles.Add(a);
            _triangles.Add(b);
            _triangles.Add(c);
        }
    }
}
