using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // Outlines are convex and counter-clockwise. cutEdges[i] belongs to the edge points[i] -> points[i + 1].
    public static class PolygonSlicer
    {
        // A vertex this close to the line counts as on it and goes to both sides as it is.
        // Children then share it, so no area is lost and no two points end up closer than this.
        public const float ON_LINE_DISTANCE = 0.005f;

        // True when the finite segment enters and leaves the outline, with both of its ends outside.
        public static bool SegmentCrosses(List<Vector2> points, Vector2 start, Vector2 end)
        {
            var direction = end - start;
            var enter = float.NegativeInfinity;
            var exit = float.PositiveInfinity;

            for (var i = 0; i < points.Count; i++)
            {
                var inward = -OutwardNormal(points[i], points[(i + 1) % points.Count]);
                var startDistance = Vector2.Dot(start - points[i], inward);
                var approach = Vector2.Dot(direction, inward);

                if (approach == 0f)
                {
                    if (startDistance < 0f)
                    {
                        return false;
                    }

                    continue;
                }

                var time = -startDistance / approach;
                if (approach > 0f)
                {
                    enter = Mathf.Max(enter, time);
                }
                else
                {
                    exit = Mathf.Min(exit, time);
                }
            }

            return enter > 0f && exit < 1f && enter < exit;
        }

        // Cuts along the infinite line through start and end.
        public static void Split(List<Vector2> points, List<bool> cutEdges, Vector2 start, Vector2 end,
            List<Vector2> leftPoints, List<bool> leftCutEdges, List<Vector2> rightPoints, List<bool> rightCutEdges)
        {
            var normal = OutwardNormal(start, end);
            Clip(points, cutEdges, start, -normal, leftPoints, leftCutEdges);
            Clip(points, cutEdges, start, normal, rightPoints, rightCutEdges);
        }

        // Keeps the part on the side the normal points to. The new edge along the line is flagged as cut.
        public static void Clip(List<Vector2> points, List<bool> cutEdges, Vector2 linePoint, Vector2 normal,
            List<Vector2> result, List<bool> resultCutEdges)
        {
            result.Clear();
            resultCutEdges.Clear();

            for (var i = 0; i < points.Count; i++)
            {
                var from = points[i];
                var to = points[(i + 1) % points.Count];
                var fromDistance = Vector2.Dot(from - linePoint, normal);
                var toDistance = Vector2.Dot(to - linePoint, normal);
                var leaving = toDistance < -ON_LINE_DISTANCE;

                if (fromDistance >= -ON_LINE_DISTANCE)
                {
                    var onLine = fromDistance <= ON_LINE_DISTANCE;
                    result.Add(from);
                    resultCutEdges.Add((leaving && onLine) || cutEdges[i]);

                    if (leaving && !onLine)
                    {
                        result.Add(Vector2.Lerp(from, to, fromDistance / (fromDistance - toDistance)));
                        resultCutEdges.Add(true);
                    }
                }
                else if (toDistance > ON_LINE_DISTANCE)
                {
                    result.Add(Vector2.Lerp(from, to, fromDistance / (fromDistance - toDistance)));
                    resultCutEdges.Add(cutEdges[i]);
                }
            }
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

        // The smallest distance between two parallel lines that enclose the outline.
        public static float MinimumWidth(List<Vector2> points)
        {
            var minimum = float.PositiveInfinity;
            for (var i = 0; i < points.Count; i++)
            {
                var inward = -OutwardNormal(points[i], points[(i + 1) % points.Count]);
                var width = 0f;
                for (var j = 0; j < points.Count; j++)
                {
                    width = Mathf.Max(width, Vector2.Dot(points[j] - points[i], inward));
                }

                minimum = Mathf.Min(minimum, width);
            }

            return minimum;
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
