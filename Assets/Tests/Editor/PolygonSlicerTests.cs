using System.Collections.Generic;
using LaserSlice.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace LaserSlice.Tests.Editor
{
    public class PolygonSlicerTests
    {
        private const float MINIMUM_AREA = 0.08f;
        private const float MINIMUM_WIDTH = 0.18f;

        private readonly List<Vector2> _left = new();
        private readonly List<bool> _leftCut = new();
        private readonly List<Vector2> _right = new();
        private readonly List<bool> _rightCut = new();

        // A size-3 block with small chamfers, and a lopsided hexagon.
        private static readonly Vector2[][] OUTLINES =
        {
            new Vector2[]
            {
                new(-1.32f, -1.5f), new(1.32f, -1.5f), new(1.5f, -1.32f), new(1.5f, 1.32f),
                new(1.32f, 1.5f), new(-1.32f, 1.5f), new(-1.5f, 1.32f), new(-1.5f, -1.32f)
            },
            new Vector2[]
            {
                new(-1.9f, -0.6f), new(-0.4f, -1.2f), new(1.6f, -0.9f), new(2.1f, 0.4f),
                new(0.3f, 1.3f), new(-1.5f, 0.8f)
            }
        };

        private static List<Vector2> Outline(int index) => new(OUTLINES[index]);

        private static List<bool> Flags(int count) => new(new bool[count]);

        private bool Cut(List<Vector2> points, List<bool> flags, Vector2 start, Vector2 end)
        {
            if (!PolygonSlicer.SegmentCrosses(points, start, end))
            {
                return false;
            }

            PolygonSlicer.Split(points, flags, start, end, _left, _leftCut, _right, _rightCut);
            return PolygonSlicer.IsViable(_left, MINIMUM_AREA, MINIMUM_WIDTH)
                && PolygonSlicer.IsViable(_right, MINIMUM_AREA, MINIMUM_WIDTH);
        }

        private static void AssertValid(List<Vector2> points, List<bool> flags)
        {
            Assert.AreEqual(points.Count, flags.Count);
            Assert.Greater(PolygonSlicer.Area(points), 0f, "Winding must stay counter-clockwise");

            for (var i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                var c = points[(i + 2) % points.Count];
                Assert.GreaterOrEqual(Vector2.Distance(a, b), PolygonSlicer.ON_LINE_DISTANCE * 0.99f);
                var turn = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                Assert.GreaterOrEqual(turn, -0.00001f, "Outline must stay convex");
            }
        }

        [Test]
        public void CentreCut_SplitsIntoEqualHalves()
        {
            var points = Outline(0);

            Assert.IsTrue(Cut(points, Flags(points.Count), new Vector2(0f, -3f), new Vector2(0f, 3f)));

            Assert.AreEqual(PolygonSlicer.Area(_left), PolygonSlicer.Area(_right), 0.0001f);
            Assert.AreEqual(1, _leftCut.FindAll(cut => cut).Count);
            Assert.AreEqual(1, _rightCut.FindAll(cut => cut).Count);
            Assert.Less(PolygonSlicer.Centroid(_left).x, 0f);
            Assert.Greater(PolygonSlicer.Centroid(_right).x, 0f);
        }

        [Test]
        public void DiagonalCut_ThroughTwoVertices_ConservesArea()
        {
            var points = Outline(0);
            var area = PolygonSlicer.Area(points);

            Assert.IsTrue(Cut(points, Flags(points.Count), points[0] * 2f, points[4] * 2f));

            Assert.AreEqual(area, PolygonSlicer.Area(_left) + PolygonSlicer.Area(_right), area * 0.0001f);
            AssertValid(_left, _leftCut);
            AssertValid(_right, _rightCut);
        }

        [Test]
        public void CutPassingJustBesideAVertex_ConservesArea()
        {
            var points = Outline(0);
            var area = PolygonSlicer.Area(points);
            var offset = new Vector2(0.004f, 0f);

            Assert.IsTrue(Cut(points, Flags(points.Count), points[0] * 2f + offset, points[4] * 2f + offset));

            Assert.AreEqual(area, PolygonSlicer.Area(_left) + PolygonSlicer.Area(_right), area * 0.0001f);
            AssertValid(_left, _leftCut);
            AssertValid(_right, _rightCut);
        }

        [TestCase(0f, -1.5f, 0f)]   // along the bottom edge
        [TestCase(0f, -1.499f, 0f)] // just inside the bottom edge
        [TestCase(0f, -1.49f, 0.02f)] // near-parallel to the bottom edge
        public void CutAlongAnEdge_IsRejected(float x, float y, float rise)
        {
            var points = Outline(0);
            var start = new Vector2(x - 3f, y - rise);
            var end = new Vector2(x + 3f, y + rise);

            Assert.IsFalse(Cut(points, Flags(points.Count), start, end));
        }

        [TestCase(0f, -3f, 0f, 0f, TestName = "Partial stroke")]
        [TestCase(0f, 0f, 0f, 3f, TestName = "Starting inside")]
        [TestCase(-3f, 2f, 3f, 2f, TestName = "Miss")]
        [TestCase(-3f, 1.5f, -1.4f, 1.5f, TestName = "Partial along an edge")]
        [TestCase(-0.3f, 3f, 3f, -0.3f, TestName = "Corner tip below the guard")]
        [TestCase(1.4f, -3f, 1.4f, 3f, TestName = "Slice thinner than the guard")]
        [TestCase(0f, 0f, 0f, 0f, TestName = "Tap")]
        public void InvalidStroke_CutsNothing(float startX, float startY, float endX, float endY)
        {
            var points = Outline(0);

            Assert.IsFalse(Cut(points, Flags(points.Count), new Vector2(startX, startY), new Vector2(endX, endY)));
        }

        [Test]
        public void TangentThroughACornerOnly_DoesNotCross()
        {
            var points = new List<Vector2> { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) };

            Assert.IsFalse(PolygonSlicer.SegmentCrosses(points, new Vector2(0f, 2f), new Vector2(2f, 0f)));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void RandomCuts_ConserveAreaAndStayValid(int outlineIndex)
        {
            var random = new System.Random(1234 + outlineIndex);
            var points = Outline(outlineIndex);
            var flags = Flags(points.Count);
            var area = PolygonSlicer.Area(points);
            var accepted = 0;

            while (accepted < 1000)
            {
                var through = RandomPoint(random, 1.5f);
                var angle = (float)random.NextDouble() * Mathf.PI * 2f;
                var reach = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 10f;
                if (!Cut(points, flags, through - reach, through + reach))
                {
                    continue;
                }

                accepted++;
                Assert.AreEqual(area, PolygonSlicer.Area(_left) + PolygonSlicer.Area(_right), area * 0.0001f);
                AssertValid(_left, _leftCut);
                AssertValid(_right, _rightCut);
            }
        }

        [Test]
        public void TenCutsInARow_KeepEarlierCutFlags()
        {
            var random = new System.Random(99);
            // Ten times the block, or ten halvings would fall below the size guards.
            var points = Outline(0).ConvertAll(point => point * 10f);
            var flags = Flags(points.Count);
            var cuts = 0;

            for (var attempt = 0; attempt < 1000 && cuts < 10; attempt++)
            {
                var through = PolygonSlicer.Centroid(points) + RandomPoint(random, 0.3f);
                var angle = (float)random.NextDouble() * Mathf.PI * 2f;
                var reach = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 100f;
                if (!Cut(points, flags, through - reach, through + reach))
                {
                    continue;
                }

                cuts++;
                var keepLeft = PolygonSlicer.Area(_left) >= PolygonSlicer.Area(_right);
                var childPoints = new List<Vector2>(keepLeft ? _left : _right);
                var childFlags = new List<bool>(keepLeft ? _leftCut : _rightCut);
                AssertInheritedFlags(points, flags, childPoints, childFlags);
                points = childPoints;
                flags = childFlags;
            }

            Assert.AreEqual(10, cuts);
        }

        // A child edge lying on a parent edge keeps that edge's flag. Any other edge is new, so cut.
        private static void AssertInheritedFlags(List<Vector2> parent, List<bool> parentFlags,
            List<Vector2> child, List<bool> childFlags)
        {
            for (var i = 0; i < child.Count; i++)
            {
                var middle = (child[i] + child[(i + 1) % child.Count]) * 0.5f;
                var expected = true;
                for (var j = 0; j < parent.Count; j++)
                {
                    var from = parent[j];
                    var edge = parent[(j + 1) % parent.Count] - from;
                    var time = Mathf.Clamp01(Vector2.Dot(middle - from, edge) / edge.sqrMagnitude);
                    if (Vector2.Distance(middle, from + edge * time) < 0.0001f)
                    {
                        expected = parentFlags[j];
                        break;
                    }
                }

                Assert.AreEqual(expected, childFlags[i], $"Edge {i}");
            }
        }

        private static Vector2 RandomPoint(System.Random random, float extent)
        {
            return new Vector2((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f) * extent;
        }
    }
}
