using System;
using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // One piece made by a cut. CutEdges[i] belongs to the edge Points[i] -> Points[i + 1].
    public class SlicedOutline
    {
        public List<Vector2> Points { get; } = new();
        public List<bool> CutEdges { get; } = new();
    }

    // Outlines are counter-clockwise, may have dents, and never cross themselves.
    public static class PolygonSlicer
    {
        // A cut line passing this close to a corner is shifted until it does not. That removes the awkward
        // cases, and no two points of a piece end up closer than this.
        public const float ON_LINE_DISTANCE = 0.005f;

        // What _partners holds for a ring point that has no partner across the cut.
        private const int CORNER = -2;
        private const int UNUSED_CROSSING = -1;

        // Buffers, reused so that a cut does not allocate.
        // The outline with the points where the cut line crosses it.
        private static readonly List<Vector2> _ring = new();
        private static readonly List<bool> _ringCutEdges = new();
        // For a crossing that is cut: the crossing at the other end of the same cut.
        private static readonly List<int> _partners = new();
        private static readonly List<bool> _visited = new();
        private static readonly List<int> _crossings = new();
        private static readonly List<float> _crossingTimes = new();
        // For each traced piece: one crossing on its boundary.
        private static readonly List<int> _pieceCuts = new();
        private static readonly List<Vector2> _sorted = new();
        private static readonly List<Vector2> _hull = new();
        private static readonly List<int> _remaining = new();

        private static readonly Comparison<Vector2> LEFT_TO_RIGHT =
            (a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);

        // Cuts every place where the finite segment passes right through the outline. Both of its ends must be
        // outside. A cut that would leave a piece below the size guards is left out.
        // Writes the pieces into results, reusing its entries, and returns how many there are: 0 if nothing
        // was cut.
        public static int Split(List<Vector2> points, List<bool> cutEdges, Vector2 start, Vector2 end,
            float minimumArea, float minimumWidth, List<SlicedOutline> results)
        {
            if (start == end || Contains(points, start) || Contains(points, end))
            {
                return 0;
            }

            BuildRing(points, cutEdges, start, end);

            while (true)
            {
                var count = TracePieces(results);
                if (count < 2)
                {
                    return 0;
                }

                var tooSmall = -1;
                for (var i = 0; i < count && tooSmall < 0; i++)
                {
                    if (!IsViable(results[i].Points, minimumArea, minimumWidth))
                    {
                        tooSmall = i;
                    }
                }

                if (tooSmall < 0)
                {
                    return count;
                }

                var crossing = _pieceCuts[tooSmall];
                _partners[_partners[crossing]] = UNUSED_CROSSING;
                _partners[crossing] = UNUSED_CROSSING;
            }
        }

        private static void BuildRing(List<Vector2> points, List<bool> cutEdges, Vector2 start, Vector2 end)
        {
            var direction = end - start;
            var normal = OutwardNormal(start, end);
            var offset = 0f;
            while (IsAnyNearLine(points, start, normal, offset))
            {
                offset += ON_LINE_DISTANCE * 2f;
            }

            _ring.Clear();
            _ringCutEdges.Clear();
            _partners.Clear();
            _crossings.Clear();
            _crossingTimes.Clear();

            for (var i = 0; i < points.Count; i++)
            {
                var from = points[i];
                var to = points[(i + 1) % points.Count];
                var fromDistance = Vector2.Dot(from - start, normal) - offset;
                var toDistance = Vector2.Dot(to - start, normal) - offset;

                AddRingPoint(from, cutEdges[i], CORNER);
                if (fromDistance > 0f == toDistance > 0f)
                {
                    continue;
                }

                var crossing = Vector2.Lerp(from, to, fromDistance / (fromDistance - toDistance));
                var time = Vector2.Dot(crossing - start, direction) / direction.sqrMagnitude;

                // Kept in order along the stroke.
                var place = _crossingTimes.Count;
                while (place > 0 && _crossingTimes[place - 1] > time)
                {
                    place--;
                }

                _crossingTimes.Insert(place, time);
                _crossings.Insert(place, _ring.Count);
                AddRingPoint(crossing, cutEdges[i], UNUSED_CROSSING);
            }

            // Along the line, the outline is solid between the first and second crossing, third and fourth, etc.
            for (var i = 0; i + 1 < _crossings.Count; i += 2)
            {
                if (_crossingTimes[i] > 0f && _crossingTimes[i + 1] < 1f)
                {
                    _partners[_crossings[i]] = _crossings[i + 1];
                    _partners[_crossings[i + 1]] = _crossings[i];
                }
            }
        }

        private static void AddRingPoint(Vector2 point, bool isCutEdge, int partner)
        {
            _ring.Add(point);
            _ringCutEdges.Add(isCutEdge);
            _partners.Add(partner);
        }

        // Walks round the ring, and jumps along the cut wherever one starts.
        private static int TracePieces(List<SlicedOutline> results)
        {
            _visited.Clear();
            for (var i = 0; i < _ring.Count; i++)
            {
                _visited.Add(false);
            }

            _pieceCuts.Clear();
            var count = 0;

            // Every piece keeps at least one of the original corners.
            for (var first = 0; first < _ring.Count; first++)
            {
                if (_partners[first] != CORNER || _visited[first])
                {
                    continue;
                }

                if (results.Count == count)
                {
                    results.Add(new SlicedOutline());
                }

                var piece = results[count++];
                piece.Points.Clear();
                piece.CutEdges.Clear();
                _pieceCuts.Add(-1);

                var current = first;
                do
                {
                    _visited[current] = true;
                    if (_partners[current] != UNUSED_CROSSING)
                    {
                        piece.Points.Add(_ring[current]);
                        piece.CutEdges.Add(_ringCutEdges[current]);
                    }

                    var next = (current + 1) % _ring.Count;
                    if (_partners[next] >= 0)
                    {
                        piece.Points.Add(_ring[next]);
                        piece.CutEdges.Add(true);
                        _pieceCuts[count - 1] = next;
                        next = _partners[next];
                    }

                    current = next;
                }
                while (current != first);
            }

            return count;
        }

        private static bool IsAnyNearLine(List<Vector2> points, Vector2 linePoint, Vector2 normal, float offset)
        {
            foreach (var point in points)
            {
                if (Mathf.Abs(Vector2.Dot(point - linePoint, normal) - offset) <= ON_LINE_DISTANCE)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool Contains(List<Vector2> points, Vector2 point)
        {
            var inside = false;
            for (var i = 0; i < points.Count; i++)
            {
                var from = points[i];
                var to = points[(i + 1) % points.Count];
                if (from.y > point.y != to.y > point.y
                    && point.x < Mathf.Lerp(from.x, to.x, (point.y - from.y) / (to.y - from.y)))
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        // Ear clipping. The triangles are counter-clockwise indices into points.
        public static void Triangulate(List<Vector2> points, List<int> triangles)
        {
            triangles.Clear();
            _remaining.Clear();
            for (var i = 0; i < points.Count; i++)
            {
                _remaining.Add(i);
            }

            while (_remaining.Count >= 3)
            {
                var ear = _remaining.Count == 3 ? 1 : FindEar(points);
                triangles.Add(_remaining[(ear + _remaining.Count - 1) % _remaining.Count]);
                triangles.Add(_remaining[ear]);
                triangles.Add(_remaining[(ear + 1) % _remaining.Count]);
                _remaining.RemoveAt(ear);
            }
        }

        // A corner that turns left and whose triangle holds no other corner can be cut off.
        private static int FindEar(List<Vector2> points)
        {
            var sharpest = 0;
            var largest = float.NegativeInfinity;

            for (var i = 0; i < _remaining.Count; i++)
            {
                var previous = (i + _remaining.Count - 1) % _remaining.Count;
                var next = (i + 1) % _remaining.Count;
                var a = points[_remaining[previous]];
                var b = points[_remaining[i]];
                var c = points[_remaining[next]];

                var turn = Cross(b - a, c - a);
                if (turn > largest)
                {
                    largest = turn;
                    sharpest = i;
                }

                if (turn <= 0f)
                {
                    continue;
                }

                var isEar = true;
                for (var j = 0; j < _remaining.Count && isEar; j++)
                {
                    var p = points[_remaining[j]];
                    isEar = j == previous || j == i || j == next
                        || Cross(b - a, p - a) < 0f || Cross(c - b, p - b) < 0f || Cross(a - c, p - c) < 0f;
                }

                if (isEar)
                {
                    return i;
                }
            }

            // Only rounding can lead here. Clip something, so the loop always ends.
            return sharpest;
        }

        public static bool IsViable(List<Vector2> points, float minimumArea, float minimumWidth)
        {
            return points.Count >= 3 && Area(points) >= minimumArea && MinimumWidth(points) >= minimumWidth;
        }

        public static float Area(List<Vector2> points)
        {
            var doubleArea = 0f;
            for (var i = 0; i < points.Count; i++)
            {
                // Relative to the first point, which keeps float precision away from the origin.
                doubleArea += Cross(points[i] - points[0], points[(i + 1) % points.Count] - points[0]);
            }

            return doubleArea * 0.5f;
        }

        public static Vector2 Centroid(List<Vector2> points)
        {
            var sum = Vector2.zero;
            var doubleArea = 0f;
            for (var i = 0; i < points.Count; i++)
            {
                var a = points[i] - points[0];
                var b = points[(i + 1) % points.Count] - points[0];
                var cross = Cross(a, b);
                sum += (a + b) * cross;
                doubleArea += cross;
            }

            return points[0] + sum / (3f * doubleArea);
        }

        // The smallest distance between two parallel lines that enclose the outline, dents and all.
        public static float MinimumWidth(List<Vector2> points)
        {
            BuildHull(points);

            var minimum = float.PositiveInfinity;
            for (var i = 0; i < _hull.Count; i++)
            {
                var inward = -OutwardNormal(_hull[i], _hull[(i + 1) % _hull.Count]);
                var width = 0f;
                for (var j = 0; j < _hull.Count; j++)
                {
                    width = Mathf.Max(width, Vector2.Dot(_hull[j] - _hull[i], inward));
                }

                minimum = Mathf.Min(minimum, width);
            }

            return minimum;
        }

        // Andrew's monotone chain: the lower side from left to right, then the upper side back again.
        private static void BuildHull(List<Vector2> points)
        {
            _sorted.Clear();
            _sorted.AddRange(points);
            _sorted.Sort(LEFT_TO_RIGHT);
            _hull.Clear();

            for (var pass = 0; pass < 2; pass++)
            {
                var sideStart = _hull.Count;
                foreach (var point in _sorted)
                {
                    while (_hull.Count >= sideStart + 2
                        && Cross(_hull[^1] - _hull[^2], point - _hull[^2]) <= 1e-7f)
                    {
                        _hull.RemoveAt(_hull.Count - 1);
                    }

                    _hull.Add(point);
                }

                // The next side starts with this side's last point.
                _hull.RemoveAt(_hull.Count - 1);
                _sorted.Reverse();
            }
        }

        // True when no two edges cross.
        public static bool IsSimple(List<Vector2> points)
        {
            for (var i = 0; i < points.Count; i++)
            {
                for (var j = i + 1; j < points.Count; j++)
                {
                    if (EdgesCross(points[i], points[(i + 1) % points.Count], points[j], points[(j + 1) % points.Count]))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // True when the two edges pass through each other. Touching does not count.
        public static bool EdgesCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            return Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0;
        }

        // Which side of the line through from and to a point lies on: -1, 1, or 0 for on the line. Without
        // the tolerance, rounding makes two cut edges on one line look as if they cross.
        private static int Side(Vector2 from, Vector2 to, Vector2 point)
        {
            var cross = Cross(to - from, point - from);
            return Mathf.Abs(cross) <= 1e-5f ? 0 : cross > 0f ? 1 : -1;
        }

        public static Vector2 OutwardNormal(Vector2 from, Vector2 to)
        {
            var edge = to - from;
            var length = edge.magnitude;
            // Not Vector2.normalized: it returns zero for very short edges.
            return length > 0f ? new Vector2(edge.y, -edge.x) / length : Vector2.zero;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }
    }
}
