using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // A piece is the toy's 3D model trimmed to the piece's outline, with a coloured strip along each cut edge.
    // The cut faces are left open, because the camera looks along them and never sees inside.
    public class FragmentMeshBuilder
    {
        private const float CUT_LINE_FRACTION = 0.25f;
        private const float BAND_LIFT = 0.01f;
        private const float LINE_LIFT = 0.02f;
        // Keeps the bands of two cut edges from z-fighting where they overlap in a corner.
        private const float EDGE_LIFT_STEP = 0.0002f;

        // The two halves of the cut edge texture.
        private static readonly Vector2 CUT_COLOR_UV = new(0.25f, 0.5f);
        private static readonly Vector2 CUT_LINE_UV = new(0.75f, 0.5f);

        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _modelTriangles = new();
        private readonly List<int> _bandTriangles = new();

        private readonly List<Vector3> _sourceVertices = new();
        private readonly List<Vector3> _sourceNormals = new();
        private readonly List<Vector2> _sourceUvs = new();
        private readonly List<int> _sourceTriangles = new();
        private readonly List<int> _faceTriangles = new();
        private List<Corner> _part = new();
        private List<Corner> _strip = new();
        private List<Corner> _spare = new();

        public void Build(Mesh mesh, List<Vector2> outline, List<bool> cutEdges, CuttableTemplate template,
            float size, SliceSettings settings)
        {
            _vertices.Clear();
            _normals.Clear();
            _uvs.Clear();
            _modelTriangles.Clear();
            _bandTriangles.Clear();

            var model = template.Model;
            model.GetVertices(_sourceVertices);
            model.GetNormals(_sourceNormals);
            model.GetUVs(0, _sourceUvs);
            model.GetTriangles(_sourceTriangles, 0);

            // The model is squashed into the piece depth. Seen straight on, this changes nothing.
            var scale = new Vector3(size, size, settings.PieceDepth / model.bounds.size.z);
            // A dented outline is trimmed to one triangle of it at a time.
            PolygonSlicer.Triangulate(outline, _faceTriangles);

            for (var t = 0; t < _sourceTriangles.Count; t += 3)
            {
                var a = Source(_sourceTriangles[t], scale);
                var b = Source(_sourceTriangles[t + 1], scale);
                var c = Source(_sourceTriangles[t + 2], scale);
                var min = Vector2.Min(a.Position, Vector2.Min(b.Position, c.Position));
                var max = Vector2.Max(a.Position, Vector2.Max(b.Position, c.Position));

                for (var f = 0; f < _faceTriangles.Count; f += 3)
                {
                    var first = outline[_faceTriangles[f]];
                    var second = outline[_faceTriangles[f + 1]];
                    var third = outline[_faceTriangles[f + 2]];
                    var faceMin = Vector2.Min(first, Vector2.Min(second, third));
                    var faceMax = Vector2.Max(first, Vector2.Max(second, third));
                    if (max.x < faceMin.x || min.x > faceMax.x || max.y < faceMin.y || min.y > faceMax.y)
                    {
                        continue;
                    }

                    _part.Clear();
                    _part.Add(a);
                    _part.Add(b);
                    _part.Add(c);
                    Trim(ref _part, first, -PolygonSlicer.OutwardNormal(first, second));
                    Trim(ref _part, second, -PolygonSlicer.OutwardNormal(second, third));
                    Trim(ref _part, third, -PolygonSlicer.OutwardNormal(third, first));
                    if (_part.Count < 3)
                    {
                        continue;
                    }

                    AddPart();
                    AddBands(outline, cutEdges, settings.CutEdgeBandWidth);
                }
            }

            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(_modelTriangles, 0);
            mesh.SetTriangles(_bandTriangles, 1);
        }

        private Corner Source(int index, Vector3 scale)
        {
            return new Corner(Vector3.Scale(_sourceVertices[index], scale), _sourceNormals[index], _sourceUvs[index]);
        }

        private void AddPart()
        {
            var first = _vertices.Count;
            foreach (var corner in _part)
            {
                AddVertex(corner.Position, corner.Normal, corner.Uv);
            }

            AddFan(_modelTriangles, first, _part.Count);
        }

        // Colours what lies next to a cut. The colour sits on the model's surface, so it follows the toy's shape
        // and never crosses empty space.
        private void AddBands(List<Vector2> outline, List<bool> cutEdges, float width)
        {
            for (var i = 0; i < outline.Count; i++)
            {
                if (!cutEdges[i])
                {
                    continue;
                }

                var lift = i * EDGE_LIFT_STEP;
                AddBand(outline, i, width, BAND_LIFT + lift, CUT_COLOR_UV);
                AddBand(outline, i, width * CUT_LINE_FRACTION, LINE_LIFT + lift, CUT_LINE_UV);
            }
        }

        private void AddBand(List<Vector2> outline, int edge, float width, float lift, Vector2 uv)
        {
            var from = outline[edge];
            var to = outline[(edge + 1) % outline.Count];
            var outward = PolygonSlicer.OutwardNormal(from, to);
            var along = new Vector2(-outward.y, outward.x);
            var normal = new Vector3(outward.x, outward.y, -1f).normalized;

            _strip.Clear();
            _strip.AddRange(_part);
            Trim(ref _strip, from - outward * width, outward);
            // Running past both ends closes the gap at a blunt corner.
            Trim(ref _strip, from - along * width, along);
            Trim(ref _strip, to + along * width, -along);

            var first = _vertices.Count;
            foreach (var corner in _strip)
            {
                // Lifted towards the camera, which looks along +Z.
                AddVertex(corner.Position + Vector3.back * lift, normal, uv);
            }

            AddFan(_bandTriangles, first, _strip.Count);
        }

        // Keeps the part of a polygon on the side of the line that the normal points to.
        private void Trim(ref List<Corner> polygon, Vector2 linePoint, Vector2 normal)
        {
            _spare.Clear();
            for (var i = 0; i < polygon.Count; i++)
            {
                var from = polygon[i];
                var to = polygon[(i + 1) % polygon.Count];
                var fromDistance = Vector2.Dot((Vector2)from.Position - linePoint, normal);
                var toDistance = Vector2.Dot((Vector2)to.Position - linePoint, normal);

                if (fromDistance >= 0f)
                {
                    _spare.Add(from);
                }

                if (fromDistance >= 0f != toDistance >= 0f)
                {
                    _spare.Add(Corner.Lerp(from, to, fromDistance / (fromDistance - toDistance)));
                }
            }

            (polygon, _spare) = (_spare, polygon);
        }

        private void AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
        {
            _vertices.Add(position);
            _normals.Add(normal);
            _uvs.Add(uv);
        }

        // Keeps the winding of the model's triangle.
        private static void AddFan(List<int> triangles, int first, int count)
        {
            for (var i = 1; i < count - 1; i++)
            {
                triangles.Add(first);
                triangles.Add(first + i);
                triangles.Add(first + i + 1);
            }
        }

        private readonly struct Corner
        {
            public Vector3 Position { get; }
            public Vector3 Normal { get; }
            public Vector2 Uv { get; }

            public Corner(Vector3 position, Vector3 normal, Vector2 uv)
            {
                Position = position;
                Normal = normal;
                Uv = uv;
            }

            public static Corner Lerp(Corner from, Corner to, float time)
            {
                return new Corner(Vector3.Lerp(from.Position, to.Position, time),
                    Vector3.Lerp(from.Normal, to.Normal, time), Vector2.Lerp(from.Uv, to.Uv, time));
            }
        }
    }
}
