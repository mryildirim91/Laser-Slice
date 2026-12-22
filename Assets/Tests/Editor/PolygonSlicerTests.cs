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

        private readonly List<SlicedOutline> _pieces = new();

        // A size-3 block with small chamfers, a lopsided hexagon, and a U with a deep dent between two arms.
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
            },
            new Vector2[]
            {
                new(-2f, -1.5f), new(2f, -1.5f), new(2f, 1.5f), new(1f, 1.5f),
                new(0.6f, -0.2f), new(-0.6f, -0.2f), new(-1f, 1.5f), new(-2f, 1.5f)
            }
        };

        private const int DENTED = 2;

        private static List<Vector2> Outline(int index) => new(OUTLINES[index]);

        private static List<bool> Flags(int count) => new(new bool[count]);

        private int Cut(List<Vector2> points, List<bool> flags, Vector2 start, Vector2 end)
        {
            return PolygonSlicer.Split(points, flags, start, end, MINIMUM_AREA, MINIMUM_WIDTH, _pieces);
        }

        private void AssertValidPieces(int count, float expectedArea)
        {
            var total = 0f;
            for (var piece = 0; piece < count; piece++)
            {
                var points = _pieces[piece].Points;
                Assert.AreEqual(points.Count, _pieces[piece].CutEdges.Count);
                Assert.Greater(PolygonSlicer.Area(points), 0f, "Winding must stay counter-clockwise");
                Assert.IsTrue(PolygonSlicer.IsSimple(points), "Edges must not cross");
                for (var i = 0; i < points.Count; i++)
                {
                    Assert.GreaterOrEqual(Vector2.Distance(points[i], points[(i + 1) % points.Count]),
                        PolygonSlicer.ON_LINE_DISTANCE * 0.99f);
                }

                AssertTrianglesCover(points);
                total += PolygonSlicer.Area(points);
            }

            Assert.AreEqual(expectedArea, total, expectedArea * 0.0001f);
        }

        // The face of a piece: the triangles add up to the outline, so none lies in a dent.
        private static void AssertTrianglesCover(List<Vector2> points)
        {
            var triangles = new List<int>();
            PolygonSlicer.Triangulate(points, triangles);

            var total = 0f;
            for (var i = 0; i < triangles.Count; i += 3)
            {
                var area = PolygonSlicer.Area(new List<Vector2>
                {
                    points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]]
                });
                Assert.GreaterOrEqual(area, -0.00001f);
                total += area;
            }

            Assert.AreEqual(PolygonSlicer.Area(points), total, PolygonSlicer.Area(points) * 0.0001f);
        }

        private bool HasPoint(int piece, Vector2 point)
        {
            return _pieces[piece].Points.Exists(other => Vector2.Distance(other, point) < 0.0001f);
        }

        [Test]
        public void CentreCut_SplitsIntoEqualHalves()
        {
            var points = Outline(0);

            Assert.AreEqual(2, Cut(points, Flags(points.Count), new Vector2(0f, -3f), new Vector2(0f, 3f)));

            Assert.AreEqual(PolygonSlicer.Area(_pieces[0].Points), PolygonSlicer.Area(_pieces[1].Points), 0.0001f);
            Assert.AreEqual(1, _pieces[0].CutEdges.FindAll(cut => cut).Count);
            Assert.AreEqual(1, _pieces[1].CutEdges.FindAll(cut => cut).Count);
            Assert.Less(PolygonSlicer.Centroid(_pieces[0].Points).x * PolygonSlicer.Centroid(_pieces[1].Points).x, 0f);
        }

        [TestCase(0f)]
        [TestCase(0.004f)] // just beside the two corners
        public void DiagonalCut_ThroughTwoVertices_ConservesArea(float offset)
        {
            var points = Outline(0);
            var beside = new Vector2(offset, 0f);

            var count = Cut(points, Flags(points.Count), points[0] * 2f + beside, points[4] * 2f + beside);

            Assert.AreEqual(2, count);
            AssertValidPieces(count, PolygonSlicer.Area(points));
        }

        [TestCase(0f, -1.5f, 0f)]   // along the bottom edge
        [TestCase(0f, -1.499f, 0f)] // just inside the bottom edge
        [TestCase(0f, -1.49f, 0.02f)] // near-parallel to the bottom edge
        public void CutAlongAnEdge_IsRejected(float x, float y, float rise)
        {
            var points = Outline(0);
            var start = new Vector2(x - 3f, y - rise);
            var end = new Vector2(x + 3f, y + rise);

            Assert.AreEqual(0, Cut(points, Flags(points.Count), start, end));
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

            Assert.AreEqual(0, Cut(points, Flags(points.Count), new Vector2(startX, startY), new Vector2(endX, endY)));
        }

        [Test]
        public void TangentThroughACornerOnly_DoesNotCross()
        {
            var points = new List<Vector2> { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) };

            Assert.AreEqual(0, Cut(points, Flags(points.Count), new Vector2(0f, 2f), new Vector2(2f, 0f)));
        }

        [Test]
        public void StrokeThroughBothArms_MakesThreePieces()
        {
            var points = Outline(DENTED);

            var count = Cut(points, Flags(points.Count), new Vector2(-3f, 1f), new Vector2(3f, 1f));

            Assert.AreEqual(3, count);
            AssertValidPieces(count, PolygonSlicer.Area(points));
        }

        [Test]
        public void StrokeStoppingInTheDent_CutsOnlyTheArmItPassed()
        {
            var points = Outline(DENTED);

            var count = Cut(points, Flags(points.Count), new Vector2(-3f, 1f), new Vector2(0f, 1f));

            Assert.AreEqual(2, count);
            AssertValidPieces(count, PolygonSlicer.Area(points));
            // The top of the other arm is still joined to the base.
            var right = HasPoint(0, new Vector2(2f, 1.5f)) ? 0 : 1;
            Assert.IsTrue(HasPoint(right, new Vector2(2f, -1.5f)));
        }

        [TestCase(-0.3f, 1f, 0.3f, 1f, TestName = "Only across the dent")]
        [TestCase(-3f, 1f, 1.5f, 1f, TestName = "Ending inside the second arm")]
        public void InvalidStroke_OnADentedOutline_CutsNothing(float startX, float startY, float endX, float endY)
        {
            var points = Outline(DENTED);

            Assert.AreEqual(0, Cut(points, Flags(points.Count), new Vector2(startX, startY), new Vector2(endX, endY)));
        }

        [Test]
        public void CutThatWouldLeaveACrumb_IsSkipped_AndTheOtherStillCuts()
        {
            var points = Outline(DENTED);

            // Nicks the inner tip of the left arm and takes a large part off the right one.
            var count = Cut(points, Flags(points.Count), new Vector2(-3f, 2f), new Vector2(3f, 0.2f));

            Assert.AreEqual(2, count);
            AssertValidPieces(count, PolygonSlicer.Area(points));
            var left = HasPoint(0, new Vector2(-1f, 1.5f)) ? 0 : 1;
            Assert.IsTrue(HasPoint(left, new Vector2(-2f, -1.5f)), "The left tip must stay on");
        }

        [Test]
        public void CutThroughCornersOfADentedOutline_ConservesArea()
        {
            var points = Outline(DENTED);

            // Through the outer corner (-2, -1.5) and the dent's corner (0.6, -0.2).
            var count = Cut(points, Flags(points.Count), new Vector2(-4f, -2.5f), new Vector2(4f, 1.5f));

            Assert.GreaterOrEqual(count, 2);
            AssertValidPieces(count, PolygonSlicer.Area(points));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(DENTED)]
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
                var count = Cut(points, flags, through - reach, through + reach);
                if (count == 0)
                {
                    continue;
                }

                accepted++;
                AssertValidPieces(count, area);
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
                if (Cut(points, flags, through - reach, through + reach) == 0)
                {
                    continue;
                }

                cuts++;
                var largest = PolygonSlicer.Area(_pieces[0].Points) >= PolygonSlicer.Area(_pieces[1].Points) ? 0 : 1;
                var childPoints = new List<Vector2>(_pieces[largest].Points);
                var childFlags = new List<bool>(_pieces[largest].CutEdges);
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
