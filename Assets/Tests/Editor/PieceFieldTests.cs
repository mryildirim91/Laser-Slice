using System.Collections.Generic;
using LaserSlice.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LaserSlice.Tests.Editor
{
    // The pack's toys in a preview scene, which has its own physics world. The open scene is not touched.
    public class PieceFieldTests
    {
        private const float BLOCK_WIDTH = 3f;
        private const float PEG_RADIUS = 0.3f;
        private const float STEP = 1f / 60f;
        private const float BLOCK_HEIGHT_ON_PEGS = PEG_RADIUS + BLOCK_WIDTH * 0.5f;

        private readonly List<Object> _assets = new();
        private Scene _scene;
        private PhysicsScene _physics;
        private SliceSettings _settings;
        private PieceField _field;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            _physics = _scene.GetPhysicsScene();
            Assert.AreNotEqual(Physics.defaultPhysicsScene, _physics);

            _settings = Own(ScriptableObject.CreateInstance<SliceSettings>());
            var serialized = new SerializedObject(_settings);
            serialized.FindProperty("_cutEdgeMaterial").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Toys/CutEdge.mat");
            serialized.FindProperty("_pieceMaterial").objectReferenceValue = Own(new PhysicsMaterial("Piece")
                { dynamicFriction = 0.4f, staticFriction = 0.4f, bounciness = 0.1f });
            serialized.ApplyModifiedPropertiesWithoutUndo();

            _field = CreateObject("Field", Vector3.zero).AddComponent<PieceField>();
            SetField("_settings", property => property.objectReferenceValue = _settings);
        }

        [TearDown]
        public void TearDown()
        {
            var pieces = new HashSet<CuttableBody>(_field.Pieces);
            // Pooled fragments are not among the live pieces.
            pieces.UnionWith(_field.GetComponentsInChildren<CuttableBody>(true));
            foreach (var piece in pieces)
            {
                var mesh = piece.GetComponent<MeshFilter>().sharedMesh;
                // The pack's own meshes must survive.
                if (mesh != null && !AssetDatabase.Contains(mesh))
                {
                    Object.DestroyImmediate(mesh);
                }
            }

            EditorSceneManager.ClosePreviewScene(_scene);
            foreach (var asset in _assets)
            {
                Object.DestroyImmediate(asset);
            }

            _assets.Clear();
        }

        private T Own<T>(T asset) where T : Object
        {
            _assets.Add(asset);
            return asset;
        }

        private GameObject CreateObject(string name, Vector3 position)
        {
            var created = new GameObject(name);
            SceneManager.MoveGameObjectToScene(created, _scene);
            created.transform.position = position;
            return created;
        }

        private void SetField(string name, System.Action<SerializedProperty> set)
        {
            var serialized = new SerializedObject(_field);
            set(serialized.FindProperty(name));
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // A toy as a level would hold it: turned and sized on its root, centred on the given point.
        private CuttableBody AddToy(string name, float width, Quaternion view, Vector2 centre)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Low-Poly_Mega_Pack/Prefabs/Toys-Low_Poly_Big_Pack/{name}.prefab");
            var root = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(root, _scene);
            root.transform.SetPositionAndRotation(Vector3.zero, view);

            var toy = root.GetComponentInChildren<MeshFilter>();
            var renderer = toy.GetComponent<MeshRenderer>();
            root.transform.localScale *= width / renderer.bounds.size.x;
            root.transform.position = (Vector3)centre - new Vector3(renderer.bounds.center.x,
                renderer.bounds.center.y, 0f);

            var piece = toy.gameObject.AddComponent<CuttableBody>();
            SetField("_pieces", pieces =>
            {
                pieces.arraySize++;
                pieces.GetArrayElementAtIndex(pieces.arraySize - 1).objectReferenceValue = piece;
            });

            Physics.SyncTransforms();
            Assert.IsTrue(piece.Initialize(_settings));
            return piece;
        }

        private CuttableBody AddBlock(Vector2 centre, float width = BLOCK_WIDTH) =>
            AddToy("cube_ABCDFE", width, Quaternion.Euler(0f, 180f, 0f), centre);

        private CuttableBody AddDuck() => AddToy("duckRubber", 3.8f, Quaternion.Euler(0f, 90f, 0f), Vector2.zero);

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
        public void Cut_GivesEachHalfItsOwnMeshColliderAndMass()
        {
            var block = AddBlock(Vector2.zero);
            var packMesh = block.GetComponent<MeshFilter>().sharedMesh;
            var packVertices = packMesh.vertexCount;
            var mass = block.Body.mass;
            Assert.AreEqual(BLOCK_WIDTH * BLOCK_WIDTH, mass, mass * 0.02f);

            Assert.IsTrue(CutVertically(0.5f, 0f));

            Assert.AreEqual(2, _field.Pieces.Count);
            var total = 0f;
            foreach (var piece in _field.Pieces)
            {
                var mesh = piece.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreNotSame(packMesh, mesh);
                Assert.AreSame(mesh, piece.GetComponent<MeshCollider>().sharedMesh);
                Assert.AreEqual(2, mesh.subMeshCount);
                Assert.Greater(mesh.GetIndexCount(1), 0, "No cut edge");
                Assert.AreSame(_settings.CutEdgeMaterial, piece.GetComponent<MeshRenderer>().sharedMaterials[1]);
                total += piece.Body.mass;
            }

            Assert.AreEqual(mass, total, mass * 0.01f);
            Assert.AreEqual(packVertices, packMesh.vertexCount);
        }

        [Test]
        public void StrokeThroughTwoToys_CutsBoth()
        {
            AddBlock(new Vector2(-2f, 0f));
            AddBlock(new Vector2(2f, 0f));

            Assert.IsTrue(_field.Cut(new Vector2(-6f, 0f), new Vector2(6f, 0f)));

            Assert.AreEqual(4, _field.Pieces.Count);
        }

        [Test]
        public void CutThatWouldExceedTheBudget_IsNotMade()
        {
            var serialized = new SerializedObject(_settings);
            serialized.FindProperty("_livePieceBudget").intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AddBlock(Vector2.zero);

            Assert.IsFalse(CutVertically(0f, 0f));

            Assert.AreEqual(1, _field.Pieces.Count);
        }

        [Test]
        public void StrokeThroughThreeToys_CutsAllThree()
        {
            AddBlock(new Vector2(-3f, 0f), 1.1f);
            AddBlock(Vector2.zero, 1.1f);
            AddBlock(new Vector2(3f, 0f), 1.1f);

            Assert.IsTrue(_field.Cut(new Vector2(-6f, 0f), new Vector2(6f, 0f)));

            Assert.AreEqual(6, _field.Pieces.Count);
        }

        [Test]
        public void ClearedFragments_AreUsedAgain()
        {
            AddBlock(Vector2.zero);
            Assert.IsTrue(CutVertically(0f, 0f));
            var fragment = _field.Pieces[1];

            _field.Clear();

            Assert.IsEmpty(_field.Pieces);
            Assert.IsFalse(fragment.gameObject.activeSelf);

            var block = AddBlock(new Vector2(4f, 2f), 1.1f);
            Assert.IsTrue(CutVertically(4f, 2f));

            Assert.AreSame(fragment, _field.Pieces[1]);
            Assert.IsTrue(fragment.gameObject.activeSelf);
            Assert.Less(Vector3.Distance(block.Body.position, fragment.Body.position), 0.001f);
            Assert.AreEqual(block.Body.mass, fragment.Body.mass, block.Body.mass * 0.02f);
            Assert.AreEqual(Vector3.zero, fragment.Body.linearVelocity);
        }

        // A dozen level toys on a walled floor, sliced at random, several times over.
        [Test]
        public void TwoHundredRandomCuts_StayInBudgetAndComeToRest()
        {
            AddWalls();
            var random = new System.Random(1);
            var budget = _settings.LivePieceBudget;
            var slowest = 0.0;
            var cuts = 0;
            var most = 0;
            var watch = new System.Diagnostics.Stopwatch();
            for (var round = 0; round < 5; round++)
            {
                AddToyPile();
                Simulate(2f);
                for (var stroke = 0; stroke < 40; stroke++)
                {
                    // Through a random piece, at a random angle.
                    var target = _field.Pieces[random.Next(_field.Pieces.Count)].Body.worldCenterOfMass;
                    var angle = (float)random.NextDouble() * Mathf.PI * 2f;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

                    watch.Restart();
                    var hasCut = _field.Cut((Vector2)target - direction * 12f, (Vector2)target + direction * 12f);
                    watch.Stop();

                    if (hasCut)
                    {
                        cuts++;
                        slowest = System.Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
                    }

                    most = Mathf.Max(most, _field.Pieces.Count);
                    Assert.LessOrEqual(_field.Pieces.Count, budget);
                    Simulate(0.2f);
                }

                AssertComesToRest(round);
                RemoveToys();
            }

            TestContext.WriteLine($"{cuts} of 200 strokes cut, {most} pieces at most, slowest {slowest:F1} ms");
            Assert.Greater(cuts, 50);
        }

        // Rest as the level rules will judge it, within their time limit.
        private void AssertComesToRest(int round)
        {
            var moving = 0;
            for (var second = 0; second < _settings.SettleTimeoutSeconds; second++)
            {
                Simulate(1f);
                moving = 0;
                foreach (var piece in _field.Pieces)
                {
                    var position = piece.Body.position;
                    Assert.Less(Mathf.Abs(position.x), 7f, $"Round {round}: a piece was fired through a wall");
                    Assert.Greater(position.y, -3f, $"Round {round}: a piece was fired through the floor");
                    if (!piece.Body.IsSleeping()
                        && (piece.Body.linearVelocity.magnitude > _settings.RestLinearSpeed
                            || piece.Body.angularVelocity.magnitude * Mathf.Rad2Deg > _settings.RestAngularSpeed))
                    {
                        moving++;
                    }
                }

                if (moving == 0)
                {
                    return;
                }
            }

            Assert.Fail($"Round {round}: {moving} of {_field.Pieces.Count} pieces never came to rest");
        }

        private void AddToyPile()
        {
            var toys = new[]
            {
                "Block_A", "Duck", "Block_0",
                "Wagon", "Block_A", "Duck",
                "Block_0", "Block_A", "Wagon",
                "Duck", "Block_0", "Block_A"
            };
            for (var i = 0; i < toys.Length; i++)
            {
                AddLevelToy(toys[i], 2.2f, new Vector2((i % 3 - 1) * 3f, 1.5f + i / 3 * 2.7f));
            }

            Physics.SyncTransforms();
            _field.InitializePieces();
        }

        // A toy prefab as a level places it, shrunk or grown to the given width.
        private void AddLevelToy(string name, float width, Vector2 centre)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Toys/{name}.prefab");
            var root = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(root, _scene);
            var piece = root.GetComponentInChildren<CuttableBody>();
            var renderer = piece.GetComponent<MeshRenderer>();
            root.transform.localScale *= width / renderer.bounds.size.x;
            var offset = (Vector3)centre - renderer.bounds.center;
            root.transform.position += new Vector3(offset.x, offset.y, 0f);
            SetField("_pieces", pieces =>
            {
                pieces.arraySize++;
                pieces.GetArrayElementAtIndex(pieces.arraySize - 1).objectReferenceValue = piece;
            });
        }

        // What a level change will do: the fragments go back to the pool and the placed toys are destroyed.
        private void RemoveToys()
        {
            var placed = new List<CuttableBody>();
            foreach (var piece in _field.Pieces)
            {
                if (piece.transform.parent != _field.transform)
                {
                    placed.Add(piece);
                }
            }

            _field.Clear();
            foreach (var piece in placed)
            {
                var mesh = piece.GetComponent<MeshFilter>().sharedMesh;
                if (!AssetDatabase.Contains(mesh))
                {
                    Object.DestroyImmediate(mesh);
                }

                Object.DestroyImmediate(piece.transform.root.gameObject);
            }
        }

        private void AddWalls()
        {
            AddBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(12f, 1f, 6f));
            AddBox("Left Wall", new Vector3(-5.5f, 20f, 0f), new Vector3(1f, 42f, 6f));
            AddBox("Right Wall", new Vector3(5.5f, 20f, 0f), new Vector3(1f, 42f, 6f));
        }

        private void AddBox(string name, Vector3 position, Vector3 size)
        {
            var box = CreateObject(name, position);
            box.layer = LayerMask.NameToLayer("Hardware");
            box.AddComponent<BoxCollider>().size = size;
        }

        // The acceptance strokes. The duck is centred on the origin, tail to the left.
        [Test]
        public void StrokeInTheDucksNape_CutsNothing()
        {
            AddDuck();

            Assert.IsFalse(_field.Cut(new Vector2(-0.9f, 3f), new Vector2(-0.9f, 0.45f)));
        }

        [Test]
        public void StrokeStoppingInTheNape_CutsOnlyTheTail()
        {
            AddDuck();

            Assert.IsTrue(_field.Cut(new Vector2(-3f, 0.34f), new Vector2(-0.75f, 0.34f)));

            Assert.AreEqual(2, _field.Pieces.Count);
        }

        [Test]
        public void StrokeThroughNapeAndHead_MakesThreePieces()
        {
            AddDuck();

            Assert.IsTrue(_field.Cut(new Vector2(-3f, 0.34f), new Vector2(3f, 0.34f)));

            Assert.AreEqual(3, _field.Pieces.Count);
        }

        [Test]
        public void CuttingAMovingPiece_KeepsItsMomentum()
        {
            var block = AddBlock(new Vector2(1f, 2f));
            block.Body.linearVelocity = new Vector3(2f, 3f, 0f);
            block.Body.angularVelocity = new Vector3(0f, 0f, 2f);
            var before = Momentum();

            Assert.IsTrue(_field.Cut(new Vector2(1.4f, 8f), new Vector2(1.6f, -4f)));

            Assert.AreEqual(2, _field.Pieces.Count);
            Assert.Less(Vector3.Distance(before, Momentum()), before.magnitude * 0.01f);
            foreach (var piece in _field.Pieces)
            {
                Assert.AreEqual(2f, piece.Body.angularVelocity.z, 0.001f);
            }
        }

        private Vector3 Momentum()
        {
            var total = Vector3.zero;
            foreach (var piece in _field.Pieces)
            {
                total += piece.Body.mass * piece.Body.linearVelocity;
            }

            return total;
        }

        [Test]
        public void CutSupport_LetsTheBlockOnTopFall()
        {
            AddBlockOnPegs(0.5f);
            var top = AddBlock(new Vector2(0f, BLOCK_HEIGHT_ON_PEGS + BLOCK_WIDTH * 0.5f + 0.55f), 1.1f);
            // Long enough for the pile to fall asleep, so the cut has to wake it.
            Simulate(3f);
            Assert.IsTrue(top.Body.IsSleeping());
            var height = top.Body.position.y;

            // Below the small block, so only the support is cut.
            Assert.IsTrue(_field.Cut(new Vector2(0f, BLOCK_HEIGHT_ON_PEGS + 1.51f), new Vector2(0f, -5f)));
            Simulate(3f);

            Assert.Less(top.Body.position.y, height - 1f);
        }

        // The duck is turned a quarter to show its side, which is where a lock on the wrong axis shows.
        [Test]
        public void Pieces_RollOnTheBoardAndNeverTipOutOfIt()
        {
            AddPeg(0.4f);
            var duck = AddDuck();
            duck.transform.root.position += Vector3.up * 3f;
            Physics.SyncTransforms();
            var view = Quaternion.Inverse(duck.Body.rotation) * Vector3.forward;
            var start = duck.Body.rotation;
            Simulate(1f);

            Assert.Greater(Quaternion.Angle(start, duck.Body.rotation), 5f, "The duck did not roll off the peg");

            var centre = duck.Body.worldCenterOfMass;
            Assert.IsTrue(_field.Cut((Vector2)centre + new Vector2(-4f, -2.5f), (Vector2)centre + new Vector2(4f, 2.5f)));
            for (var i = 0; i < 180; i++)
            {
                Simulate(STEP);
                foreach (var piece in _field.Pieces)
                {
                    Assert.Less(Vector3.Angle(piece.Body.rotation * view, Vector3.forward), 0.5f);
                    Assert.AreEqual(0f, piece.Body.position.z, 0.001f);
                }
            }
        }

        // Finding A in implementation-plan.md: pegs inside each half's centre of mass let a centre cut clear.
        [TestCase(-0.3f)]
        [TestCase(0f)]
        [TestCase(0.3f)]
        public void OnCloseSetPegs_BothHalvesFall(float cutX)
        {
            AddBlockOnPegs(0.5f);

            Assert.IsTrue(CutVertically(cutX, BLOCK_HEIGHT_ON_PEGS));
            Simulate(5f);

            foreach (var piece in _field.Pieces)
            {
                TestContext.WriteLine($"{piece.Body.worldCenterOfMass}");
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
                TestContext.WriteLine($"{piece.Body.worldCenterOfMass}");
                Assert.Greater(piece.Body.worldCenterOfMass.y, 0f, "A half got through");
            }
        }

        private void AddBlockOnPegs(float pegX)
        {
            AddPeg(-pegX);
            AddPeg(pegX);
            var block = AddBlock(new Vector2(0f, BLOCK_HEIGHT_ON_PEGS));
            var height = block.Body.position.y;
            Simulate(0.5f);

            // The block has to stay put until it is cut.
            Assert.AreEqual(height, block.Body.position.y, 0.05f);
            Assert.AreEqual(0f, block.Body.worldCenterOfMass.x, 0.05f);
        }

        private void AddPeg(float x)
        {
            var peg = CreateObject("Peg", new Vector3(x, 0f, 0f));
            peg.layer = LayerMask.NameToLayer("Hardware");
            var capsule = peg.AddComponent<CapsuleCollider>();
            // Lying along the view axis, long enough to catch pieces at any depth.
            capsule.direction = 2;
            capsule.radius = PEG_RADIUS;
            capsule.height = 4f;
            capsule.sharedMaterial = Own(new PhysicsMaterial("Hardware")
            {
                dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0.1f,
                frictionCombine = PhysicsMaterialCombine.Minimum
            });
        }

    }
}
