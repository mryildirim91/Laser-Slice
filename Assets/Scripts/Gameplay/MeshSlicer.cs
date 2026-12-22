using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Cuts a piece's 3D geometry along a stroke on the board. The cut plane holds the stroke and the view
    // axis, so the camera sees it edge-on. No scene objects are touched.
    public static class MeshSlicer
    {
        // Parts of a model that the camera sees closer than this, in board units, stay together: the duck's eyes
        // and beak, a block's letters. Also the smallest gap the stroke can tell apart.
        private const float TOUCHING_DISTANCE = 0.03f;
        private const float ON_LINE_DISTANCE = 0.0001f;
        private const float WELD_PER_UNIT = 10000f;

        // Fills pieces and returns true when the stroke splits the source into at least two of them.
        // toBoard places the source on the board. Its scale must be uniform.
        public static bool Slice(PieceMesh source, Matrix4x4 toBoard, Vector2 start, Vector2 end,
            float minimumArea, float minimumWidth, List<PieceMesh> pieces)
        {
            pieces.Clear();
            var cutter = new Cutter(source, toBoard, start, end);
            if (!cutter.FindStretches(out var cut))
            {
                return false;
            }

            while (cut.Count > 0)
            {
                var parts = cutter.Split(cut);
                if (parts.Count < 2)
                {
                    return false;
                }

                var crumbStretch = cutter.StretchToLeaveUncut(parts, minimumArea, minimumWidth);
                if (crumbStretch < 0)
                {
                    foreach (var part in parts)
                    {
                        pieces.Add(cutter.Build(part));
                    }

                    return true;
                }

                cut.Remove(crumbStretch);
            }

            return false;
        }

        // The area of the piece's collision shape as the camera sees it, and that shape's thinnest width.
        public static float ViewArea(PieceMesh piece, Matrix4x4 toBoard, out float width)
        {
            var points = new List<Vector2>(piece.Vertices.Count);
            foreach (var vertex in piece.Vertices)
            {
                points.Add(toBoard.MultiplyPoint3x4(vertex));
            }

            return HullArea(points, out width);
        }

        private static float HullArea(List<Vector2> points, out float width)
        {
            width = 0f;
            var hull = ConvexHull(points);
            if (hull.Count < 3)
            {
                return 0f;
            }

            var area = 0f;
            width = float.PositiveInfinity;
            for (var i = 0; i < hull.Count; i++)
            {
                var from = hull[i];
                var to = hull[(i + 1) % hull.Count];
                area += Cross(from, to) * 0.5f;

                // Two points a rounding error apart have no direction to measure from.
                if ((to - from).sqrMagnitude < ON_LINE_DISTANCE * ON_LINE_DISTANCE)
                {
                    continue;
                }

                var edge = (to - from).normalized;
                var farthest = 0f;
                foreach (var point in hull)
                {
                    farthest = Mathf.Max(farthest, Mathf.Abs(Cross(edge, point - from)));
                }

                width = Mathf.Min(width, farthest);
            }

            return area;
        }

        // Monotone chain. Counter-clockwise, without repeated or in-line points.
        private static List<Vector2> ConvexHull(List<Vector2> points)
        {
            points.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var hull = new List<Vector2>();
            for (var pass = 0; pass < 2; pass++)
            {
                var first = hull.Count;
                for (var i = 0; i < points.Count; i++)
                {
                    var point = points[pass == 0 ? i : points.Count - 1 - i];
                    while (hull.Count >= first + 2
                        && Cross(hull[^1] - hull[^2], point - hull[^2]) <= 0f)
                    {
                        hull.RemoveAt(hull.Count - 1);
                    }

                    hull.Add(point);
                }

                // Each half ends where the other begins.
                hull.RemoveAt(hull.Count - 1);
            }

            return hull;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        // Loose parts of the clipped geometry that will become one piece.
        private class Part
        {
            public List<int> Triangles { get; } = new();
            // Which cut stretches bound this part, and from which side: +1 or -1.
            public HashSet<(int Stretch, int Side)> Edges { get; } = new();
            public Bounds Bounds { get; private set; }

            public Part(Bounds bounds)
            {
                Bounds = bounds;
            }

            public void Include(Bounds other)
            {
                var bounds = Bounds;
                bounds.Encapsulate(other);
                Bounds = bounds;
            }

            public void Absorb(Part other)
            {
                Triangles.AddRange(other.Triangles);
                Edges.UnionWith(other.Edges);
                Include(other.Bounds);
            }
        }

        // The working data of one Slice call.
        private class Cutter
        {
            private readonly PieceMesh _source;
            private readonly Matrix4x4 _toBoard;
            private readonly Vector2 _start;
            private readonly Vector2 _direction;
            private readonly Vector2 _across;
            private readonly float _length;

            // The source's vertices, followed by those the current split adds on the line.
            private readonly PieceMesh _vertices = new();
            private readonly List<Vector3> _board = new();
            // Signed distance from the line, and distance along it from the start of the stroke.
            private readonly List<float> _distances = new();
            private readonly List<float> _alongs = new();

            // The parts of the line that lie inside the model, and the one each source triangle belongs to.
            private readonly List<Vector2> _stretches = new();
            private readonly int[] _triangleStretches;

            // The triangles after the current split, three corners each, with the side of the line they are on.
            // Side 0 is a triangle left whole across the line.
            private readonly List<int> _corners = new();
            private readonly List<int> _sides = new();
            private readonly List<Bounds> _triangleBounds = new();
            private readonly Dictionary<(int, int), int> _crossings = new();
            private readonly List<int> _polygon = new();

            public Cutter(PieceMesh source, Matrix4x4 toBoard, Vector2 start, Vector2 end)
            {
                _source = source;
                _toBoard = toBoard;
                _start = start;
                _length = Vector2.Distance(start, end);
                _direction = (end - start).normalized;
                _across = new Vector2(-_direction.y, _direction.x);
                _triangleStretches = new int[source.Triangles.Count / 3];

                for (var i = 0; i < source.Vertices.Count; i++)
                {
                    AddVertex(source.Vertices[i], source.Normals[i], source.Uvs[i]);
                }
            }

            // False when the stroke cannot cut this piece: an end lies inside it, or nothing lies between them.
            public bool FindStretches(out List<int> cut)
            {
                cut = new List<int>();
                var intervals = new List<(float From, float To, int Triangle)>();
                for (var triangle = 0; triangle < _triangleStretches.Length; triangle++)
                {
                    _triangleStretches[triangle] = -1;
                    if (TryGetInterval(triangle, out var from, out var to))
                    {
                        intervals.Add((from, to, triangle));
                    }
                }

                intervals.Sort((a, b) => a.From.CompareTo(b.From));
                foreach (var (from, to, triangle) in intervals)
                {
                    var last = _stretches.Count - 1;
                    if (last >= 0 && from <= _stretches[last].y + TOUCHING_DISTANCE)
                    {
                        _stretches[last] = new Vector2(_stretches[last].x, Mathf.Max(_stretches[last].y, to));
                    }
                    else
                    {
                        _stretches.Add(new Vector2(from, to));
                    }

                    _triangleStretches[triangle] = _stretches.Count - 1;
                }

                for (var i = 0; i < _stretches.Count; i++)
                {
                    var stretch = _stretches[i];
                    if (Contains(stretch, 0f) || Contains(stretch, _length))
                    {
                        return false;
                    }

                    if (stretch.x > 0f && stretch.y < _length)
                    {
                        cut.Add(i);
                    }
                }

                return cut.Count > 0;
            }

            private static bool Contains(Vector2 stretch, float along) => along >= stretch.x && along <= stretch.y;

            // Where the triangle meets the line, measured along the stroke.
            private bool TryGetInterval(int triangle, out float from, out float to)
            {
                from = float.PositiveInfinity;
                to = float.NegativeInfinity;
                var onLine = 0;
                var crossings = 0;
                for (var k = 0; k < 3; k++)
                {
                    var a = _source.Triangles[triangle * 3 + k];
                    var b = _source.Triangles[triangle * 3 + (k + 1) % 3];
                    if (_distances[a] == 0f)
                    {
                        onLine++;
                        from = Mathf.Min(from, _alongs[a]);
                        to = Mathf.Max(to, _alongs[a]);
                    }
                    else if (_distances[a] * _distances[b] < 0f)
                    {
                        crossings++;
                        var along = Mathf.Lerp(_alongs[a], _alongs[b], _distances[a] / (_distances[a] - _distances[b]));
                        from = Mathf.Min(from, along);
                        to = Mathf.Max(to, along);
                    }
                }

                // One corner touching the line is not a cut. A whole side lying on it is, because the mesh is
                // already divided there.
                return crossings > 0 || onLine >= 2;
            }

            // Clips the triangles at the chosen stretches and groups what is left into loose pieces.
            public List<Part> Split(List<int> cut)
            {
                Truncate(_source.Vertices.Count);
                _corners.Clear();
                _sides.Clear();
                _triangleBounds.Clear();
                _crossings.Clear();

                for (var triangle = 0; triangle < _triangleStretches.Length; triangle++)
                {
                    var a = _source.Triangles[triangle * 3];
                    var b = _source.Triangles[triangle * 3 + 1];
                    var c = _source.Triangles[triangle * 3 + 2];
                    var min = Mathf.Min(_distances[a], Mathf.Min(_distances[b], _distances[c]));
                    var max = Mathf.Max(_distances[a], Mathf.Max(_distances[b], _distances[c]));

                    if (min == 0f && max == 0f)
                    {
                        // A face lying on the line. It belongs with what is behind it, away from its normal.
                        var normal = Vector3.Cross(_board[b] - _board[a], _board[c] - _board[a]);
                        AddTriangle(a, b, c, Vector2.Dot(normal, _across) > 0f ? -1 : 1);
                    }
                    else if (min >= 0f || max <= 0f)
                    {
                        AddTriangle(a, b, c, min < 0f ? -1 : 1);
                    }
                    else if (cut.Contains(_triangleStretches[triangle]))
                    {
                        AddClipped(a, b, c, 1);
                        AddClipped(a, b, c, -1);
                    }
                    else
                    {
                        AddTriangle(a, b, c, 0);
                    }
                }

                var parts = Connected(cut);
                MergeTouching(parts);
                MergeLoose(parts);
                return parts;
            }

            private void AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
            {
                _vertices.AddVertex(position, normal, uv);
                Vector3 board = _toBoard.MultiplyPoint3x4(position);
                var offset = (Vector2)board - _start;
                var distance = Vector2.Dot(offset, _across);
                _board.Add(board);
                _distances.Add(Mathf.Abs(distance) < ON_LINE_DISTANCE ? 0f : distance);
                _alongs.Add(Vector2.Dot(offset, _direction));
            }

            private void Truncate(int count)
            {
                var extra = _board.Count - count;
                _vertices.Vertices.RemoveRange(count, extra);
                _vertices.Normals.RemoveRange(count, extra);
                _vertices.Uvs.RemoveRange(count, extra);
                _board.RemoveRange(count, extra);
                _distances.RemoveRange(count, extra);
                _alongs.RemoveRange(count, extra);
            }

            private void AddTriangle(int a, int b, int c, int side)
            {
                _corners.Add(a);
                _corners.Add(b);
                _corners.Add(c);
                _sides.Add(side);

                var bounds = new Bounds(_board[a], Vector3.zero);
                bounds.Encapsulate(_board[b]);
                bounds.Encapsulate(_board[c]);
                _triangleBounds.Add(bounds);
            }

            // Adds the part of a crossing triangle on one side of the line, keeping its winding.
            private void AddClipped(int a, int b, int c, int side)
            {
                _polygon.Clear();
                AddEdge(a, b, side);
                AddEdge(b, c, side);
                AddEdge(c, a, side);
                for (var i = 2; i < _polygon.Count; i++)
                {
                    AddTriangle(_polygon[0], _polygon[i - 1], _polygon[i], side);
                }
            }

            private void AddEdge(int from, int to, int side)
            {
                if (_distances[from] * side >= 0f)
                {
                    _polygon.Add(from);
                }

                if (_distances[from] * _distances[to] < 0f)
                {
                    _polygon.Add(Crossing(from, to));
                }
            }

            private int Crossing(int a, int b)
            {
                // Always measured from the positive end, so both sides get exactly the same point.
                if (_distances[a] < 0f)
                {
                    (a, b) = (b, a);
                }

                if (_crossings.TryGetValue((a, b), out var vertex))
                {
                    return vertex;
                }

                var time = _distances[a] / (_distances[a] - _distances[b]);
                vertex = _board.Count;
                AddVertex(Vector3.Lerp(_vertices.Vertices[a], _vertices.Vertices[b], time),
                    Vector3.Lerp(_vertices.Normals[a], _vertices.Normals[b], time).normalized,
                    Vector2.Lerp(_vertices.Uvs[a], _vertices.Uvs[b], time));
                _distances[vertex] = 0f;
                _crossings.Add((a, b), vertex);
                return vertex;
            }

            // The cut stretch a point on the line belongs to, or -1.
            private int CutStretchAt(int vertex, List<int> cut)
            {
                if (_distances[vertex] != 0f)
                {
                    return -1;
                }

                foreach (var i in cut)
                {
                    var stretch = _stretches[i];
                    if (_alongs[vertex] >= stretch.x - ON_LINE_DISTANCE && _alongs[vertex] <= stretch.y + ON_LINE_DISTANCE)
                    {
                        return i;
                    }
                }

                return -1;
            }

            // Triangles that share a point are one part, except across a cut.
            private List<Part> Connected(List<int> cut)
            {
                var nodes = new Dictionary<(Vector3Int, int), int>();
                var parents = new List<int>();
                var cornerNodes = new int[_corners.Count];
                var cornerStretches = new int[_corners.Count];
                for (var i = 0; i < _corners.Count; i++)
                {
                    var vertex = _corners[i];
                    cornerStretches[i] = CutStretchAt(vertex, cut);
                    var key = (Vector3Int.RoundToInt(_board[vertex] * WELD_PER_UNIT),
                        cornerStretches[i] < 0 ? 0 : _sides[i / 3]);
                    if (!nodes.TryGetValue(key, out var node))
                    {
                        node = parents.Count;
                        nodes.Add(key, node);
                        parents.Add(node);
                    }

                    cornerNodes[i] = node;
                }

                for (var i = 0; i < _corners.Count; i += 3)
                {
                    parents[Root(parents, cornerNodes[i])] = Root(parents, cornerNodes[i + 1]);
                    parents[Root(parents, cornerNodes[i + 1])] = Root(parents, cornerNodes[i + 2]);
                }

                var parts = new List<Part>();
                var byRoot = new Dictionary<int, Part>();
                for (var i = 0; i < _corners.Count; i += 3)
                {
                    var triangle = i / 3;
                    var root = Root(parents, cornerNodes[i]);
                    if (!byRoot.TryGetValue(root, out var part))
                    {
                        part = new Part(_triangleBounds[triangle]);
                        byRoot.Add(root, part);
                        parts.Add(part);
                    }

                    part.Triangles.Add(triangle);
                    part.Include(_triangleBounds[triangle]);
                    for (var k = i; k < i + 3; k++)
                    {
                        if (cornerStretches[k] >= 0 && _sides[triangle] != 0)
                        {
                            part.Edges.Add((cornerStretches[k], _sides[triangle]));
                        }
                    }
                }

                return parts;
            }

            private static int Root(List<int> parents, int node)
            {
                while (parents[node] != node)
                {
                    parents[node] = parents[parents[node]];
                    node = parents[node];
                }

                return node;
            }

            // Joins parts that touch as the camera sees them. The pack's toys are built from separate shells, and
            // because cut faces are left open, the front and back of a fragment may share no surface at all.
            private void MergeTouching(List<Part> parts)
            {
                for (var i = 0; i < parts.Count; i++)
                {
                    for (var j = parts.Count - 1; j > i; j--)
                    {
                        if (Touch(parts[i], parts[j]))
                        {
                            parts[i].Absorb(parts[j]);
                            parts.RemoveAt(j);
                            // The part grew, so those already passed over may touch it now.
                            j = parts.Count;
                        }
                    }
                }
            }

            private bool Touch(Part first, Part second)
            {
                foreach (var a in first.Triangles)
                {
                    var bounds = _triangleBounds[a];
                    bounds.Expand(TOUCHING_DISTANCE * 2f);
                    if (!OverlapInView(bounds, second.Bounds))
                    {
                        continue;
                    }

                    foreach (var b in second.Triangles)
                    {
                        // Opposite sides of the line only meet at a cut, which is what separates them.
                        if (_sides[a] * _sides[b] >= 0 && OverlapInView(bounds, _triangleBounds[b])
                            && (Reaches(a, b) || Reaches(b, a)))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }

            private static bool OverlapInView(Bounds a, Bounds b)
            {
                return a.min.x <= b.max.x && a.max.x >= b.min.x && a.min.y <= b.max.y && a.max.y >= b.min.y;
            }

            // Whether a corner of one triangle is on or near the other, or their sides cross, seen from the camera.
            private bool Reaches(int from, int triangle)
            {
                Vector2 a = _board[_corners[triangle * 3]];
                Vector2 b = _board[_corners[triangle * 3 + 1]];
                Vector2 c = _board[_corners[triangle * 3 + 2]];
                for (var k = 0; k < 3; k++)
                {
                    Vector2 point = _board[_corners[from * 3 + k]];
                    Vector2 next = _board[_corners[from * 3 + (k + 1) % 3]];
                    if (Contains(a, b, c, point) || Near(point, a, b) || Near(point, b, c) || Near(point, c, a)
                        || Crosses(point, next, a, b) || Crosses(point, next, b, c) || Crosses(point, next, c, a))
                    {
                        return true;
                    }
                }

                return false;
            }

            // A triangle seen edge-on contains nothing.
            private static bool Contains(Vector2 a, Vector2 b, Vector2 c, Vector2 point)
            {
                var winding = Cross(b - a, c - a);
                return Mathf.Abs(winding) > ON_LINE_DISTANCE * ON_LINE_DISTANCE
                    && Cross(b - a, point - a) * winding >= 0f
                    && Cross(c - b, point - b) * winding >= 0f
                    && Cross(a - c, point - c) * winding >= 0f;
            }

            private static bool Near(Vector2 point, Vector2 from, Vector2 to)
            {
                var side = to - from;
                var time = side.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(point - from, side) / side.sqrMagnitude) : 0f;
                return (from + side * time - point).sqrMagnitude <= TOUCHING_DISTANCE * TOUCHING_DISTANCE;
            }

            private static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                return Cross(b - a, c - a) * Cross(b - a, d - a) < 0f && Cross(d - c, a - c) * Cross(d - c, b - c) < 0f;
            }

            // A part that no cut bounds was never attached by its surface, such as a floating detail. The
            // stroke did not sever it, so it stays with whatever is nearest.
            private void MergeLoose(List<Part> parts)
            {
                for (var i = parts.Count - 1; i >= 0 && parts.Count > 1; i--)
                {
                    if (parts[i].Edges.Count > 0)
                    {
                        continue;
                    }

                    var nearest = -1;
                    var smallest = float.PositiveInfinity;
                    for (var j = 0; j < parts.Count; j++)
                    {
                        if (j == i)
                        {
                            continue;
                        }

                        var distance = Distance(parts[i], parts[j]);
                        if (distance < smallest)
                        {
                            smallest = distance;
                            nearest = j;
                        }
                    }

                    parts[nearest].Absorb(parts[i]);
                    parts.RemoveAt(i);
                }
            }

            private float Distance(Part first, Part second)
            {
                var smallest = float.PositiveInfinity;
                foreach (var a in first.Triangles)
                {
                    foreach (var b in second.Triangles)
                    {
                        for (var k = 0; k < 3; k++)
                        {
                            var offset = _board[_corners[a * 3 + k]] - _board[_corners[b * 3 + k]];
                            smallest = Mathf.Min(smallest, offset.sqrMagnitude);
                        }
                    }
                }

                return smallest;
            }

            // The stretch whose cut would leave a crumb, or -1 when every part is big enough.
            public int StretchToLeaveUncut(List<Part> parts, float minimumArea, float minimumWidth)
            {
                var points = new List<Vector2>();
                foreach (var part in parts)
                {
                    points.Clear();
                    foreach (var triangle in part.Triangles)
                    {
                        for (var k = 0; k < 3; k++)
                        {
                            points.Add(_board[_corners[triangle * 3 + k]]);
                        }
                    }

                    if (HullArea(points, out var width) >= minimumArea && width >= minimumWidth)
                    {
                        continue;
                    }

                    // The shortest of the stretches around the crumb.
                    var shortest = -1;
                    foreach (var (stretch, _) in part.Edges)
                    {
                        if (shortest < 0 || Length(stretch) < Length(shortest))
                        {
                            shortest = stretch;
                        }
                    }

                    return shortest;
                }

                return -1;
            }

            private float Length(int stretch) => _stretches[stretch].y - _stretches[stretch].x;

            public PieceMesh Build(Part part)
            {
                var piece = new PieceMesh();
                var copies = new Dictionary<int, int>();
                foreach (var triangle in part.Triangles)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        var vertex = _corners[triangle * 3 + k];
                        if (!copies.TryGetValue(vertex, out var copy))
                        {
                            copy = piece.AddVertex(_vertices.Vertices[vertex], _vertices.Normals[vertex],
                                _vertices.Uvs[vertex]);
                            copies.Add(vertex, copy);
                        }

                        piece.Triangles.Add(copy);
                    }
                }

                var scale = _toBoard.MultiplyVector(Vector3.right).magnitude;
                var toLocal = _toBoard.inverse;
                foreach (var line in _source.CutLines)
                {
                    if (HasEdge(piece, line, ON_LINE_DISTANCE * 10f / scale))
                    {
                        piece.CutLines.Add(line);
                    }
                }

                var origin = toLocal.MultiplyPoint3x4(_start);
                var along = toLocal.MultiplyVector(_direction).normalized;
                foreach (var (stretch, side) in part.Edges)
                {
                    piece.CutLines.Add(new CutLine(origin, toLocal.MultiplyVector(_across * side).normalized, along,
                        _stretches[stretch].x / scale, _stretches[stretch].y / scale));
                }

                return piece;
            }

            // Whether the piece still reaches an earlier cut edge.
            private static bool HasEdge(PieceMesh piece, CutLine line, float tolerance)
            {
                foreach (var vertex in piece.Vertices)
                {
                    var offset = vertex - line.Origin;
                    var along = Vector3.Dot(offset, line.Along);
                    if (Mathf.Abs(Vector3.Dot(offset, line.Inward)) <= tolerance
                        && along >= line.From - tolerance && along <= line.To + tolerance)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
