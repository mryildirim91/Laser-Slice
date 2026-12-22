using System.Collections.Generic;
using LaserSlice.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LaserSlice.Tests.Editor
{
    // Models made of boxes, placed with no transform, so local and board space are the same. Each point's UV is
    // its position seen from the camera.
    public class MeshSlicerTests
    {
        private const float MINIMUM_AREA = 0.08f;
        private const float MINIMUM_WIDTH = 0.18f;

        private readonly List<PieceMesh> _pieces = new();

        private static PieceMesh Block() => Model((Vector3.zero, new Vector3(3f, 3f, 1f)));

        // Two arms on a base, with a dent between them. The arm tops are at the given heights.
        private static PieceMesh Fork(float leftTop = 1.5f, float rightTop = 1.5f)
        {
            return Model((new Vector3(0f, -1f), new Vector3(3f, 1f, 1f)),
                (new Vector3(-1f, (leftTop - 0.5f) * 0.5f), new Vector3(1f, leftTop + 0.5f, 1f)),
                (new Vector3(1f, (rightTop - 0.5f) * 0.5f), new Vector3(1f, rightTop + 0.5f, 1f)));
        }

        private static PieceMesh Model(params (Vector3 Centre, Vector3 Size)[] boxes)
        {
            var model = new PieceMesh();
            var normals = new[]
            {
                Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
            };
            foreach (var (centre, size) in boxes)
            {
                foreach (var normal in normals)
                {
                    var right = normal.y == 0f ? Vector3.up : Vector3.right;
                    var up = Vector3.Cross(normal, right);
                    var first = model.Vertices.Count;
                    var corners = new[] { -right - up, right - up, right + up, -right + up };
                    foreach (var corner in corners)
                    {
                        var point = centre + Vector3.Scale(normal + corner, size * 0.5f);
                        model.AddVertex(point, normal, point);
                    }

                    model.Triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                }
            }

            return model;
        }

        private bool Cut(PieceMesh model, Vector2 start, Vector2 end)
        {
            return MeshSlicer.Slice(model, Matrix4x4.identity, start, end, MINIMUM_AREA, MINIMUM_WIDTH, _pieces);
        }

        private static float SurfaceArea(PieceMesh piece)
        {
            var total = 0f;
            for (var i = 0; i < piece.Triangles.Count; i += 3)
            {
                var a = piece.Vertices[piece.Triangles[i]];
                var b = piece.Vertices[piece.Triangles[i + 1]] - a;
                var c = piece.Vertices[piece.Triangles[i + 2]] - a;
                total += Vector3.Cross(b, c).magnitude * 0.5f;
            }

            return total;
        }

        private void AssertAreaKept(PieceMesh source)
        {
            var total = 0f;
            foreach (var piece in _pieces)
            {
                total += SurfaceArea(piece);
            }

            var expected = SurfaceArea(source);
            Assert.AreEqual(expected, total, expected * 0.0001f);
        }

        private static float BandTriangleCount(PieceMesh piece)
        {
            var mesh = new Mesh();
            CutEdgeBand.Write(piece, mesh, Vector3.forward, 1f, 0.08f);
            var count = mesh.GetIndexCount(1) / 3;
            Object.DestroyImmediate(mesh);
            return count;
        }

        [Test]
        public void CentreCut_MakesTwoHalvesWithOneCutEdgeEach()
        {
            var block = Block();

            Assert.IsTrue(Cut(block, new Vector2(0.1f, 5f), new Vector2(0.1f, -5f)));

            Assert.AreEqual(2, _pieces.Count);
            AssertAreaKept(block);
            foreach (var piece in _pieces)
            {
                Assert.AreEqual(1, piece.CutLines.Count);
                Assert.Greater(BandTriangleCount(piece), 0);
            }
        }

        // Stops inside, starts inside, misses, runs along a side, touches one corner, leaves a crumb.
        [TestCase(0f, 5f, 0f, 0f)]
        [TestCase(0f, 0f, 0f, -5f)]
        [TestCase(2f, 5f, 2f, -5f)]
        [TestCase(1.5f, 5f, 1.5f, -5f)]
        [TestCase(0f, 3f, 3f, 0f)]
        [TestCase(1.45f, 5f, 1.45f, -5f)]
        public void StrokeThatDoesNotCutThrough_LeavesThePieceWhole(float fromX, float fromY, float toX, float toY)
        {
            Assert.IsFalse(Cut(Block(), new Vector2(fromX, fromY), new Vector2(toX, toY)));
            Assert.IsEmpty(_pieces);
        }

        [Test]
        public void CutThroughExistingEdges_StillSeparates()
        {
            // Two boxes side by side, cut exactly where they meet.
            var pair = Model((new Vector3(-0.75f, 0f), new Vector3(1.5f, 3f, 1f)),
                (new Vector3(0.75f, 0f), new Vector3(1.5f, 3f, 1f)));

            Assert.IsTrue(Cut(pair, new Vector2(0f, 5f), new Vector2(0f, -5f)));

            Assert.AreEqual(2, _pieces.Count);
            AssertAreaKept(pair);
        }

        [Test]
        public void StrokeAcrossBothArms_MakesThreePieces()
        {
            var fork = Fork();

            Assert.IsTrue(Cut(fork, new Vector2(-5f, 0.5f), new Vector2(5f, 0.5f)));

            Assert.AreEqual(3, _pieces.Count);
            AssertAreaKept(fork);
        }

        [Test]
        public void StrokeEndingInTheDent_CutsOnlyTheArmItCrosses()
        {
            var fork = Fork();

            Assert.IsTrue(Cut(fork, new Vector2(-5f, 0.5f), new Vector2(0f, 0.5f)));

            Assert.AreEqual(2, _pieces.Count);
            AssertAreaKept(fork);
        }

        [Test]
        public void StrokeInsideTheDent_CutsNothing()
        {
            Assert.IsFalse(Cut(Fork(), new Vector2(0f, 3f), new Vector2(0f, 0f)));
        }

        [Test]
        public void StretchThatWouldLeaveACrumb_IsLeftUncutAndTheOtherIsCut()
        {
            // The stroke would take only 0.05 off the right arm.
            var fork = Fork(1.5f, 0.6f);

            Assert.IsTrue(Cut(fork, new Vector2(-5f, 0.55f), new Vector2(5f, 0.55f)));

            Assert.AreEqual(2, _pieces.Count);
            AssertAreaKept(fork);
        }

        [Test]
        public void DetailsStayWithThePieceTheySitOn()
        {
            // A knob poking out of the left side, and a speck floating above the right side.
            var model = Model((Vector3.zero, new Vector3(3f, 3f, 1f)),
                (new Vector3(-1f, 0f, -0.6f), new Vector3(0.4f, 0.4f, 0.4f)),
                (new Vector3(1f, 1.8f), new Vector3(0.1f, 0.1f, 0.1f)));

            Assert.IsTrue(Cut(model, new Vector2(0f, 5f), new Vector2(0f, -5f)));

            Assert.AreEqual(2, _pieces.Count);
            AssertAreaKept(model);
        }

        [Test]
        public void CutThroughADetail_SplitsItWithTheModel()
        {
            var model = Model((Vector3.zero, new Vector3(3f, 3f, 1f)),
                (new Vector3(0f, 0f, -0.6f), new Vector3(0.8f, 0.8f, 0.4f)));

            Assert.IsTrue(Cut(model, new Vector2(0.1f, 5f), new Vector2(0.1f, -5f)));

            Assert.AreEqual(2, _pieces.Count);
            AssertAreaKept(model);
        }

        [Test]
        public void TenCuts_KeepEarlierCutEdgesAndMarkings()
        {
            var pieces = new List<PieceMesh> { Block() };
            var cuts = 0;
            for (var attempt = 0; cuts < 10 && attempt < 100; attempt++)
            {
                // The largest piece, through the middle of its bounds, at a turning angle.
                pieces.Sort((a, b) => SurfaceArea(b).CompareTo(SurfaceArea(a)));
                var target = pieces[0];
                var bounds = new Bounds(target.Vertices[0], Vector3.zero);
                target.Vertices.ForEach(bounds.Encapsulate);
                var direction = (Vector2)(Quaternion.Euler(0f, 0f, attempt * 67f) * Vector3.right);
                if (!Cut(target, (Vector2)bounds.center - direction * 5f, (Vector2)bounds.center + direction * 5f))
                {
                    continue;
                }

                foreach (var piece in _pieces)
                {
                    foreach (var line in target.CutLines)
                    {
                        // A child keeps an earlier edge if it still has points on it.
                        if (piece.Vertices.Exists(v => OnEdge(v, line)))
                        {
                            Assert.IsTrue(piece.CutLines.Contains(line));
                        }
                    }
                }

                pieces.RemoveAt(0);
                pieces.AddRange(_pieces);
                cuts++;
            }

            Assert.AreEqual(10, cuts);
            var total = 0f;
            foreach (var piece in pieces)
            {
                total += SurfaceArea(piece);
                Assert.Greater(piece.CutLines.Count, 0);
                // A piece that had come apart into a front and a back would have no visible band.
                Assert.Greater(BandTriangleCount(piece), 0);
                for (var i = 0; i < piece.Vertices.Count; i++)
                {
                    Assert.Less(Vector2.Distance(piece.Vertices[i], piece.Uvs[i]), 0.0001f);
                }
            }

            Assert.AreEqual(SurfaceArea(Block()), total, total * 0.0001f);
        }

        private static bool OnEdge(Vector3 vertex, CutLine line)
        {
            var offset = vertex - line.Origin;
            var along = Vector3.Dot(offset, line.Along);
            return Mathf.Abs(Vector3.Dot(offset, line.Inward)) < 0.0001f && along >= line.From && along <= line.To;
        }

        // The pack's toys at their starting sizes, seen as they are placed.
        [TestCase("cube_ABCDFE", 3f, 0f, 1f, 0f, 0f, 0f, -1f)]
        [TestCase("cube_567890", 1.1f, 0f, 0f, 1f, 0f, 1f, 0f)]
        [TestCase("duckRubber", 3.8f, 1f, 0f, 0f, 0f, 1f, 0f)]
        [TestCase("trainTrailer_1", 4.4f, 1f, 0f, 0f, 0f, 1f, 0f)]
        public void RandomCutsOfAToy_KeepItsSurfaceArea(string toy, float width, float viewX, float viewY,
            float viewZ, float upX, float upY, float upZ)
        {
            var source = LoadToy(toy, width, new Vector3(viewX, viewY, viewZ), new Vector3(upX, upY, upZ),
                out var toBoard);
            var expected = SurfaceArea(source);
            var random = new System.Random(1);
            var cuts = 0;
            for (var i = 0; i < 1000; i++)
            {
                var angle = (float)random.NextDouble() * Mathf.PI * 2f;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var offset = new Vector2(-direction.y, direction.x) * (((float)random.NextDouble() - 0.5f) * width);
                if (!MeshSlicer.Slice(source, toBoard, offset - direction * 10f, offset + direction * 10f,
                        MINIMUM_AREA, MINIMUM_WIDTH, _pieces))
                {
                    continue;
                }

                cuts++;
                var total = 0f;
                foreach (var piece in _pieces)
                {
                    total += SurfaceArea(piece);
                }

                Assert.AreEqual(expected, total, expected * 0.0001f, $"Cut {i}");
            }

            TestContext.WriteLine($"{toy}: {cuts} of 1000 strokes cut");
            Assert.Greater(cuts, 300);
        }

        private static PieceMesh LoadToy(string name, float width, Vector3 viewFrom, Vector3 screenUp,
            out Matrix4x4 toBoard)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Low-Poly_Mega_Pack/Prefabs/Toys-Low_Poly_Big_Pack/{name}.prefab");
            var filter = prefab.GetComponentInChildren<MeshFilter>();
            var turn = Quaternion.Inverse(Quaternion.LookRotation(-viewFrom, screenUp));
            var view = Matrix4x4.Rotate(turn) * filter.transform.localToWorldMatrix;

            var model = PieceMesh.From(filter.sharedMesh);
            var bounds = new Bounds(view.MultiplyPoint3x4(model.Vertices[0]), Vector3.zero);
            foreach (var vertex in model.Vertices)
            {
                bounds.Encapsulate(view.MultiplyPoint3x4(vertex));
            }

            var scale = width / bounds.size.x;
            toBoard = Matrix4x4.TRS(-bounds.center * scale, Quaternion.identity, Vector3.one * scale) * view;
            return model;
        }
    }
}
