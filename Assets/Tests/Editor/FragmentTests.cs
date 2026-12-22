using LaserSlice.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LaserSlice.Tests.Editor
{
    // Pieces in a preview scene, which has its own 2D physics world. The open scene is not touched.
    public class FragmentTests
    {
        private const float BLOCK_SIZE = 3f;
        private const float PEG_RADIUS = 0.3f;
        private const float STEP = 1f / 60f;
        private const float BLOCK_HEIGHT_ON_PEGS = PEG_RADIUS + BLOCK_SIZE * 0.5f;

        private Scene _scene;
        private PhysicsScene2D _physics;
        private SliceSettings _settings;
        private CuttableTemplate _template;
        private PieceField _field;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            _physics = _scene.GetPhysicsScene2D();
            Assert.AreNotEqual(Physics2D.defaultPhysicsScene, _physics);

            _settings = ScriptableObject.CreateInstance<SliceSettings>();
            _template = ScriptableObject.CreateInstance<CuttableTemplate>();
            _template.Initialize(new Vector2[]
                {
                    new(-0.44f, -0.5f), new(0.44f, -0.5f), new(0.5f, -0.44f), new(0.5f, 0.44f),
                    new(0.44f, 0.5f), new(-0.44f, 0.5f), new(-0.5f, 0.44f), new(-0.5f, -0.44f)
                },
                null, new Rect(-0.53f, -0.53f, 1.06f, 1.06f), new Rect(0f, 0f, 1f, 0.9375f),
                new Vector2(0.17f, 0.97f), new Vector2(0.5f, 0.97f), new Vector2(0.83f, 0.97f));

            var prefab = CreatePiece("Prefab", new Vector2(100f, 100f));
            _field = CreateObject("Field", Vector2.zero).AddComponent<PieceField>();
            var serialized = new SerializedObject(_field);
            serialized.FindProperty("_settings").objectReferenceValue = _settings;
            serialized.FindProperty("_piecePrefab").objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var piece in _field.Pieces)
            {
                Object.DestroyImmediate(piece.GetComponentInChildren<MeshFilter>().sharedMesh);
            }

            EditorSceneManager.ClosePreviewScene(_scene);
            Object.DestroyImmediate(_settings);
            Object.DestroyImmediate(_template);
        }

        private GameObject CreateObject(string name, Vector2 position)
        {
            var created = new GameObject(name);
            SceneManager.MoveGameObjectToScene(created, _scene);
            created.transform.position = position;
            return created;
        }

        private CuttableBody CreatePiece(string name, Vector2 position)
        {
            var root = CreateObject(name, position);
            root.layer = LayerMask.NameToLayer("Piece");
            var piece = root.AddComponent<CuttableBody>();
            root.GetComponent<PolygonCollider2D>().sharedMaterial = LoadMaterial("Piece");

            var visual = new GameObject("Visual", typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(root.transform, false);
            return piece;
        }

        private CuttableBody AddBlock(Vector2 position)
        {
            var block = CreatePiece("Block", position);
            var serialized = new SerializedObject(block);
            serialized.FindProperty("_template").objectReferenceValue = _template;
            serialized.FindProperty("_size").floatValue = BLOCK_SIZE;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var field = new SerializedObject(_field);
            var pieces = field.FindProperty("_pieces");
            pieces.arraySize++;
            pieces.GetArrayElementAtIndex(pieces.arraySize - 1).objectReferenceValue = block;
            field.ApplyModifiedPropertiesWithoutUndo();

            _field.InitializePieces();
            return block;
        }

        private void AddPeg(float x)
        {
            var peg = CreateObject("Peg", new Vector2(x, 0f));
            peg.layer = LayerMask.NameToLayer("Hardware");
            var circle = peg.AddComponent<CircleCollider2D>();
            circle.radius = PEG_RADIUS;
            circle.sharedMaterial = LoadMaterial("Hardware");
        }

        private static PhysicsMaterial2D LoadMaterial(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>($"Assets/Settings/{name}.physicsMaterial2D");
            Assert.IsNotNull(material, name);
            return material;
        }

        private bool CutVertically(float x, float y)
        {
            return _field.Cut(new Vector2(x, y + 5f), new Vector2(x, y - 5f));
        }

        private void Simulate(float seconds)
        {
            for (var i = 0; i < Mathf.RoundToInt(seconds / STEP); i++)
            {
                _physics.Simulate(STEP);
            }
        }

        [Test]
        public void Cut_LeavesTwoFragmentsWhoseMassFollowsTheirArea()
        {
            var block = AddBlock(Vector2.zero);
            var area = PolygonSlicer.Area(block.Outline);

            Assert.IsTrue(CutVertically(0.5f, 0f));

            Assert.AreEqual(2, _field.Pieces.Count);
            var total = 0f;
            foreach (var piece in _field.Pieces)
            {
                var pieceArea = PolygonSlicer.Area(piece.Outline);
                total += pieceArea;
                Assert.AreEqual(pieceArea, piece.Body.mass, pieceArea * 0.01f);
            }

            Assert.AreEqual(area, total, area * 0.0001f);
        }

        [Test]
        public void ColliderAndArtwork_FollowTheSameOutline()
        {
            AddBlock(Vector2.zero);

            Assert.IsTrue(CutVertically(0.5f, 0f));

            foreach (var piece in _field.Pieces)
            {
                var path = piece.GetComponent<PolygonCollider2D>().GetPath(0);
                var mesh = piece.GetComponentInChildren<MeshFilter>().sharedMesh;
                Assert.AreEqual(piece.Outline.Count, path.Length);
                for (var i = 0; i < path.Length; i++)
                {
                    var point = piece.Outline[i];
                    Assert.Less(Vector2.Distance(point, path[i]), 0.0001f);
                    // The front face comes first. Its artwork depends only on the local position.
                    Assert.Less(Vector2.Distance(point, mesh.vertices[i]), 0.0001f);
                    Assert.Less(Vector2.Distance(_template.ArtworkUv(point / BLOCK_SIZE), mesh.uv[i]), 0.0001f);
                }
            }
        }

        [Test]
        public void SecondCut_KeepsTheEarlierCutEdge()
        {
            AddBlock(Vector2.zero);
            Assert.IsTrue(CutVertically(0f, 0f));

            // Across the right half only.
            Assert.IsTrue(_field.Cut(new Vector2(0.01f, 0f), new Vector2(5f, 0f))
                || _field.Cut(new Vector2(-0.01f, 0f), new Vector2(5f, 0f)));

            Assert.AreEqual(3, _field.Pieces.Count);
            var piecesWithBothCuts = 0;
            foreach (var piece in _field.Pieces)
            {
                if (piece.CutEdges.FindAll(cut => cut).Count == 2)
                {
                    piecesWithBothCuts++;
                }
            }

            Assert.AreEqual(2, piecesWithBothCuts);
        }

        [Test]
        public void StrokeBesideThePiece_CutsNothing()
        {
            AddBlock(Vector2.zero);

            Assert.IsFalse(CutVertically(2f, 0f));

            Assert.AreEqual(1, _field.Pieces.Count);
        }

        [Test]
        public void CuttingAMovingPiece_ConservesMomentum()
        {
            var block = AddBlock(new Vector2(1f, 2f));
            block.Body.rotation = 30f;
            block.Body.linearVelocity = new Vector2(2f, 3f);
            block.Body.angularVelocity = 120f;
            var linearBefore = LinearMomentum();
            var angularBefore = AngularMomentum();

            Assert.IsTrue(_field.Cut(new Vector2(1.4f, 8f), new Vector2(1.6f, -4f)));

            Assert.Less(Vector2.Distance(linearBefore, LinearMomentum()), linearBefore.magnitude * 0.001f);
            Assert.AreEqual(angularBefore, AngularMomentum(), Mathf.Abs(angularBefore) * 0.01f);
        }

        private Vector2 LinearMomentum()
        {
            var total = Vector2.zero;
            foreach (var piece in _field.Pieces)
            {
                total += piece.Body.mass * piece.Body.linearVelocity;
            }

            return total;
        }

        // About the world origin.
        private float AngularMomentum()
        {
            var total = 0f;
            foreach (var piece in _field.Pieces)
            {
                var body = piece.Body;
                var centre = body.worldCenterOfMass;
                var velocity = body.linearVelocity;
                total += body.mass * (centre.x * velocity.y - centre.y * velocity.x);
                total += body.inertia * body.angularVelocity * Mathf.Deg2Rad;
            }

            return total;
        }

        // Finding A in implementation-plan.md: pegs inside each half's centre of mass let a centre cut clear.
        [TestCase(-0.3f)]
        [TestCase(0f)]
        [TestCase(0.3f)]
        public void OnCloseSetPegs_BothHalvesFall(float cutX)
        {
            var block = AddBlockOnPegs(0.5f);

            Assert.IsTrue(CutVertically(cutX, BLOCK_HEIGHT_ON_PEGS));
            Simulate(5f);

            foreach (var piece in _field.Pieces)
            {
                TestContext.WriteLine($"{piece.name}: {piece.Body.worldCenterOfMass}");
                Assert.Less(piece.Body.worldCenterOfMass.y, -2f, "A half is stuck on the pegs");
            }
        }

        [Test]
        public void OnWideSetPegs_ACentreCutJams()
        {
            AddBlockOnPegs(1.2f);

            Assert.IsTrue(CutVertically(0f, BLOCK_HEIGHT_ON_PEGS));
            Simulate(5f);

            foreach (var piece in _field.Pieces)
            {
                TestContext.WriteLine($"{piece.name}: {piece.Body.worldCenterOfMass}");
                Assert.Greater(piece.Body.worldCenterOfMass.y, 0f, "A half got through");
            }
        }

        private CuttableBody AddBlockOnPegs(float pegX)
        {
            AddPeg(-pegX);
            AddPeg(pegX);
            var block = AddBlock(new Vector2(0f, BLOCK_HEIGHT_ON_PEGS));
            Simulate(0.5f);

            // The block has to stay put until it is cut.
            Assert.AreEqual(BLOCK_HEIGHT_ON_PEGS, block.Body.position.y, 0.05f);
            Assert.AreEqual(0f, block.Body.rotation, 1f);
            return block;
        }
    }
}
