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

        // +X along the surface and +Y as its bitangent, as the normal map was baked. Only the front face
        // samples a part of the map that is not flat, so this one tangent serves every vertex.
        private static readonly Vector4 TANGENT = new(1f, 0f, 0f, -1f);

        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector4> _tangents = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _triangles = new();
        private readonly List<Vector2> _band = new();
        private readonly List<bool> _bandCutEdges = new();

        // Only used for the solid model.
        private readonly List<Vector3> _sourceVertices = new();
        private readonly List<Vector3> _sourceNormals = new();
        private readonly List<Vector2> _sourceUvs = new();
        private readonly List<int> _sourceTriangles = new();
        private readonly List<int> _bandTriangles = new();
        private List<Corner> _polygon = new();
        private List<Corner> _clipped = new();
        private List<Corner> _strip = new();

        public void Build(Mesh mesh, List<Vector2> outline, List<bool> cutEdges, CuttableTemplate template,
            float size, SliceSettings settings)
        {
            _vertices.Clear();
            _normals.Clear();
            _tangents.Clear();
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
            mesh.SetTangents(_tangents);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_triangles, 0);
        }

        // Trial: the toy's own model, trimmed along each cut. The cut faces are left open, because the camera
        // looks along them and never sees inside.
        public void BuildSolid(Mesh mesh, List<Vector2> outline, List<bool> cutEdges, CuttableTemplate template,
            float size, SliceSettings settings)
        {
            _vertices.Clear();
            _normals.Clear();
            _tangents.Clear();
            _uvs.Clear();
            _triangles.Clear();
            _bandTriangles.Clear();

            var model = template.SolidMesh;
            model.GetVertices(_sourceVertices);
            model.GetNormals(_sourceNormals);
            model.GetUVs(0, _sourceUvs);
            model.GetTriangles(_sourceTriangles, 0);

            // The model is squashed into the same depth as a flat piece. Seen straight on, this changes nothing.
            var depthScale = settings.PieceDepth / model.bounds.size.z;
            var scale = new Vector3(size, size, depthScale);

            for (var t = 0; t < _sourceTriangles.Count; t += 3)
            {
                _polygon.Clear();
                for (var i = t; i < t + 3; i++)
                {
                    var index = _sourceTriangles[i];
                    _polygon.Add(new Corner(Vector3.Scale(_sourceVertices[index], scale), _sourceNormals[index],
                        _sourceUvs[index]));
                }

                for (var edge = 0; edge < outline.Count && _polygon.Count > 0; edge++)
                {
                    if (cutEdges[edge])
                    {
                        var normal = PolygonSlicer.OutwardNormal(outline[edge], outline[(edge + 1) % outline.Count]);
                        ClipCorners(_polygon, outline[edge], -normal, _clipped);
                        (_polygon, _clipped) = (_clipped, _polygon);
                    }
                }

                AddCorners(_polygon);
                AddSolidBands(outline, cutEdges, template, settings);
            }

            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetTangents(_tangents);
            mesh.SetUVs(0, _uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(_triangles, 0);
            mesh.SetTriangles(_bandTriangles, 1);
        }

        private void AddCorners(List<Corner> corners)
        {
            var first = _vertices.Count;
            foreach (var corner in corners)
            {
                _vertices.Add(corner.Position);
                _normals.Add(corner.Normal);
                _tangents.Add(TANGENT);
                _uvs.Add(corner.Uv);
            }

            // Same winding as the source triangle.
            for (var i = 1; i < corners.Count - 1; i++)
            {
                AddTriangle(first, first + i, first + i + 1);
            }
        }

        // Colours the part of this triangle that lies next to a cut, so the edge follows the model's shape
        // and never crosses empty space. Triangles facing away keep their winding and are culled.
        private void AddSolidBands(List<Vector2> outline, List<bool> cutEdges, CuttableTemplate template,
            SliceSettings settings)
        {
            var front = -settings.PieceDepth * 0.5f;
            for (var edge = 0; edge < outline.Count; edge++)
            {
                if (!cutEdges[edge])
                {
                    continue;
                }

                var outward = PolygonSlicer.OutwardNormal(outline[edge], outline[(edge + 1) % outline.Count]);
                var lift = edge * EDGE_LIFT_STEP;
                var width = settings.CutEdgeBandWidth;
                AddSolidBand(outline[edge], outward, width, front - BAND_LIFT - lift, template.CutColorUv);
                AddSolidBand(outline[edge], outward, width * CUT_LINE_FRACTION, front - LINE_LIFT - lift,
                    template.CutLineUv);
            }
        }

        private void AddSolidBand(Vector2 linePoint, Vector2 outward, float width, float z, Vector2 uv)
        {
            ClipCorners(_polygon, linePoint - outward * width, outward, _strip);

            var first = _vertices.Count;
            var normal = new Vector3(outward.x, outward.y, -1f).normalized;
            foreach (var corner in _strip)
            {
                AddVertex(new Vector2(corner.Position.x, corner.Position.y), z, normal, uv);
            }

            for (var i = 1; i < _strip.Count - 1; i++)
            {
                _bandTriangles.Add(first);
                _bandTriangles.Add(first + i);
                _bandTriangles.Add(first + i + 1);
            }
        }

        // Keeps the part of a polygon on the side of the line that the normal points to.
        private static void ClipCorners(List<Corner> polygon, Vector2 linePoint, Vector2 normal,
            List<Corner> result)
        {
            result.Clear();
            for (var i = 0; i < polygon.Count; i++)
            {
                var from = polygon[i];
                var to = polygon[(i + 1) % polygon.Count];
                var fromDistance = Vector2.Dot((Vector2)from.Position - linePoint, normal);
                var toDistance = Vector2.Dot((Vector2)to.Position - linePoint, normal);

                if (fromDistance >= 0f)
                {
                    result.Add(from);
                }

                if (fromDistance >= 0f != toDistance >= 0f)
                {
                    result.Add(Corner.Lerp(from, to, fromDistance / (fromDistance - toDistance)));
                }
            }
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
            _tangents.Add(TANGENT);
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

        private readonly struct Corner
        {
            public Corner(Vector3 position, Vector3 normal, Vector2 uv)
            {
                Position = position;
                Normal = normal;
                Uv = uv;
            }

            public Vector3 Position { get; }
            public Vector3 Normal { get; }
            public Vector2 Uv { get; }

            public static Corner Lerp(Corner from, Corner to, float time)
            {
                return new Corner(Vector3.Lerp(from.Position, to.Position, time),
                    Vector3.Lerp(from.Normal, to.Normal, time).normalized, Vector2.Lerp(from.Uv, to.Uv, time));
            }
        }
    }
}
