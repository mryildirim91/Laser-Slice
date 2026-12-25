using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LaserSlice.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LaserSlice.Tests.Editor
{
    // The level rules, stepped by hand: one rules step and then one physics step, as in play.
    public class LevelTests
    {
        private const float STEP = 1f / 60f;
        private const float PEG_Y = 8f;
        private const float PEG_RADIUS = 0.3f;
        private const float BLOCK_WIDTH = 3f;
        private const float BLOCK_Y = PEG_Y + PEG_RADIUS + BLOCK_WIDTH * 0.5f;
        // Pegs inside each half's centre of mass let a centre cut clear, and pegs outside it jam it.
        private const float CLEARING_PEG_X = 0.5f;
        private const float JAMMING_PEG_X = 1.2f;
        private const string LEVEL_FOLDER = "Assets/Prefabs/Levels";
        private const string GAME_SCENE = "Assets/Scenes/Game.unity";
        // How inaccurately a player may draw a verified cut, and how often the route still has to win.
        private const float CUT_SHIFT = 0.15f;
        private const float CUT_TURN = 3f;
        private const float WIN_RATE = 0.8f;
        private const float RECOVERY_WIN_RATE = 0.9f;
        private static readonly string[] RECOVERY_LEVELS =
            { "Level_07", "Level_17", "Level_21", "Level_27", "Level_37", "Level_47" };

        private readonly List<Object> _assets = new();
        private Scene _scene;
        // Level templates stand in for prefabs, in a scene that is never simulated.
        private Scene _templates;
        private PhysicsScene _physics;
        private SliceSettings _settings;
        private PieceField _field;
        private LaserBeam _laserBeam;
        private GameController _controller;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            _templates = EditorSceneManager.NewPreviewScene();
            _physics = _scene.GetPhysicsScene();

            _settings = Own(ScriptableObject.CreateInstance<SliceSettings>());
            Set(_settings, "_cutEdgeMaterial",
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Toys/CutEdge.mat"));
            Set(_settings, "_pieceMaterial", Own(new PhysicsMaterial("Piece")
                { dynamicFriction = 0.4f, staticFriction = 0.4f, bounciness = 0.1f }));

            _field = CreateObject("Field", _scene).AddComponent<PieceField>();
            Set(_field, "_settings", _settings);
            _laserBeam = CreateLaserBeam();
            _controller = CreateObject("GameController", _scene).AddComponent<GameController>();
            Set(_controller, "_pieceField", _field);
            Set(_controller, "_laserBeam", _laserBeam);
            Set(_controller, "_cutInput", CreateObject("CutInput", _scene).AddComponent<CutInput>());
            Set(_controller, "_settings", _settings);
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            // Stops the beam's tween.
            _laserBeam.Hide();
            // Removes the level and every piece in play.
            var pieces = _field.GetComponentsInChildren<CuttableBody>(true);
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
            EditorSceneManager.ClosePreviewScene(_templates);
            foreach (var asset in _assets)
            {
                Object.DestroyImmediate(asset);
            }

            _assets.Clear();
        }

        [Test]
        public void CutsAreTakenOnlyAfterTheReadySettle()
        {
            Load(CLEARING_PEG_X, 3);
            Assert.AreEqual(GameState.Ready, _controller.State);

            CutBlockDownTheMiddle();
            Run(1f);

            Assert.AreEqual(GameState.Playing, _controller.State);
            Assert.AreEqual(1, _field.Pieces.Count);
            Assert.AreEqual(3, _controller.MovesLeft);
        }

        [Test]
        public void AStrokeCostsOneMove_HoweverManyPiecesItCuts()
        {
            Load(CLEARING_PEG_X, 3);
            Run(1f);
            CutBlockDownTheMiddle();
            Run(STEP);
            Assert.AreEqual(2, _field.Pieces.Count);
            Assert.AreEqual(2, _controller.MovesLeft);

            Cut(new Vector2(-6f, BLOCK_Y), new Vector2(6f, BLOCK_Y));
            Run(STEP);

            Assert.AreEqual(4, _field.Pieces.Count);
            Assert.AreEqual(1, _controller.MovesLeft);
            // Slicing alone changes no progress.
            Assert.AreEqual(0f, _controller.Progress);
            var total = 0f;
            foreach (var piece in _field.Pieces)
            {
                total += piece.Contribution;
            }

            Assert.AreEqual(1f, total, 0.0001f);
        }

        [Test]
        public void AStrokeThatCutsNothing_IsFree()
        {
            Load(CLEARING_PEG_X, 3);
            Run(1f);

            Cut(new Vector2(-6f, 2f), new Vector2(6f, 2f));
            Run(STEP);

            Assert.AreEqual(3, _controller.MovesLeft);
        }

        [TestCase(3)]
        [TestCase(1)]
        public void CollectingTheTarget_Wins(int moves)
        {
            Load(CLEARING_PEG_X, moves);
            Run(1f);

            CutBlockDownTheMiddle();
            Run(STEP);
            Assert.AreEqual(moves == 1 ? GameState.Settling : GameState.Playing, _controller.State);
            Run(5f);

            Assert.AreEqual(GameState.Won, _controller.State);
            Assert.AreEqual(1f, _controller.Progress, 0.001f);
            Assert.IsEmpty(_field.Pieces);
        }

        [Test]
        public void AJamOnTheLastCut_Loses()
        {
            Load(JAMMING_PEG_X, 1);
            Run(1f);

            CutBlockDownTheMiddle();
            Run(8f);

            Assert.AreEqual(GameState.Lost, _controller.State);
            Assert.AreEqual(0f, _controller.Progress);
        }

        [Test]
        public void Pause_DiscardsTheStroke_AndResumeKeepsThePlace()
        {
            Load(CLEARING_PEG_X, 3);
            Run(1f);
            CutBlockDownTheMiddle();

            _controller.Pause();

            Assert.AreEqual(0f, Time.timeScale);
            CutBlockDownTheMiddle();
            _controller.Resume();
            Assert.AreEqual(1f, Time.timeScale);
            Run(STEP);
            Assert.AreEqual(1, _field.Pieces.Count);
            Assert.AreEqual(3, _controller.MovesLeft);
        }

        [Test]
        public void TenRetries_StartTheSame()
        {
            Load(CLEARING_PEG_X, 3);
            var start = _field.Pieces[0].Body.position;
            for (var i = 0; i < 10; i++)
            {
                Run(1f);
                CutBlockDownTheMiddle();
                // Long enough for some of it to be collected on some rounds, and not on others.
                Run(i * 0.2f);

                _controller.Retry();

                Assert.AreEqual(GameState.Ready, _controller.State);
                Assert.AreEqual(3, _controller.MovesLeft);
                Assert.AreEqual(0f, _controller.Progress);
                Assert.AreEqual(1, _field.Pieces.Count);
                Assert.AreEqual(1f, _field.Pieces[0].Contribution);
                Assert.Less(Vector3.Distance(start, _field.Pieces[0].Body.position), 0.001f);
                var active = _field.GetComponentsInChildren<CuttableBody>();
                Assert.AreEqual(1, active.Length, "A fragment was left behind");
            }
        }

        [Test]
        public void APieceCutAsItCrossesTheLine_ScoresOnce()
        {
            Load(CLEARING_PEG_X, 3);
            Run(1f);
            var block = _field.Pieces[0];
            // Its centre is just above the collection line.
            block.transform.root.position += Vector3.down * (block.Body.worldCenterOfMass.y - 0.01f);
            Physics.SyncTransforms();

            Cut(new Vector2(-6f, 0.5f), new Vector2(6f, 0.5f));
            Run(3f);

            Assert.IsEmpty(_field.Pieces);
            Assert.AreEqual(1f, _controller.Progress, 0.001f);
        }

        [Test]
        public void ABlockRestingOnItsPegs_HasNoProblems()
        {
            Assert.IsEmpty(BuildLevel(CLEARING_PEG_X, 3).FindProblems());
        }

        [Test]
        public void AToySunkIntoAPeg_IsReported()
        {
            var level = BuildLevel(CLEARING_PEG_X, 3);
            // The toy alone, or the pegs would move down with it.
            level.GetComponentInChildren<CuttableBody>().transform.position += Vector3.down * 0.2f;
            Physics.SyncTransforms();

            Assert.That(level.FindProblems(), Has.Some.Contains("overlaps"));
        }

        [Test]
        public void TwoToysInOnePlace_AreReported()
        {
            var level = BuildLevel(CLEARING_PEG_X, 3);
            AddBlock(level.transform);
            Physics.SyncTransforms();

            Assert.That(level.FindProblems(), Has.Count.EqualTo(1).And.Some.Contains("overlaps"));
        }

        [Test]
        public void ALevelWithoutToys_IsReported()
        {
            var level = CreateObject("Level", _templates).AddComponent<Level>();

            Assert.That(level.FindProblems(), Has.Some.Contains("no toys"));
        }

        [Test]
        public void AVerifiedRoute_WinsWhenReplayed()
        {
            var level = BuildLevel(CLEARING_PEG_X, 3);
            SetRoute(level, new Vector2(0f, BLOCK_Y + 5f), new Vector2(0f, BLOCK_Y - 5f));
            Play(level);

            Replay(level);
        }

        [TestCaseSource(nameof(LevelPrefabNames))]
        public void LevelPrefab_HasNoProblems(string prefabName)
        {
            var level = Object.Instantiate(LoadLevelPrefab(prefabName));
            SceneManager.MoveGameObjectToScene(level.gameObject, _templates);
            Physics.SyncTransforms();

            Assert.IsEmpty(level.FindProblems());
        }

        [TestCaseSource(nameof(LevelPrefabNames))]
        public void LevelPrefab_IsWonByItsVerifiedCuts(string prefabName)
        {
            var level = LoadLevelPrefab(prefabName);
            if (level.VerifiedCuts.Count == 0)
            {
                Assert.Ignore("No verified cuts are recorded.");
            }

            SetUpGame();
            Play(level);

            Replay(level);
        }

        // Slow, so it runs only when asked for.
        [Explicit]
        [TestCaseSource(nameof(LevelPrefabNames))]
        public void LevelPrefab_ToleratesInaccurateCuts(string prefabName)
        {
            var level = LoadLevelPrefab(prefabName);
            if (level.VerifiedCuts.Count == 0)
            {
                Assert.Ignore("No verified cuts are recorded.");
            }

            var wins = 0;
            var tries = 0;
            // Every cut of the route is off in the same way, in each of the eight ways around the exact one.
            for (var shift = -1; shift <= 1; shift++)
            {
                for (var turn = -1; turn <= 1; turn++)
                {
                    if (shift == 0 && turn == 0)
                    {
                        continue;
                    }

                    // A physics scene that has been used before plays the same cuts differently.
                    TearDown();
                    SetUp();
                    SetUpGame();
                    Play(level);
                    MakeCuts(level, shift * CUT_SHIFT, turn * CUT_TURN);
                    tries++;
                    wins += _controller.State == GameState.Won ? 1 : 0;
                }
            }

            var rate = (float)wins / tries;
            var needed = System.Array.IndexOf(RECOVERY_LEVELS, prefabName) < 0 ? WIN_RATE : RECOVERY_WIN_RATE;
            TestContext.WriteLine($"{prefabName}: won {wins} of {tries}.");
            Assert.GreaterOrEqual(rate, needed, $"Won {wins} of {tries}.");
        }

        // The levels the game plays, as listed in its scene. An unsolved one fails here instead of being skipped.
        [Test]
        public void EveryCampaignLevel_HasVerifiedCuts()
        {
            var game = EditorSceneManager.OpenPreviewScene(GAME_SCENE);
            try
            {
                GameController controller = null;
                foreach (var root in game.GetRootGameObjects())
                {
                    controller ??= root.GetComponentInChildren<GameController>(true);
                }

                Assert.IsNotNull(controller, $"{GAME_SCENE} has no Game Controller.");
                var levels = new SerializedObject(controller).FindProperty("_levels");
                Assert.Greater(levels.arraySize, 0, "No levels are registered.");

                var previousNumber = 0;
                for (var i = 0; i < levels.arraySize; i++)
                {
                    var level = levels.GetArrayElementAtIndex(i).objectReferenceValue as Level;
                    Assert.IsNotNull(level, $"Entry {i} of the level list is empty.");
                    var number = int.Parse(level.name.Substring("Level_".Length));
                    Assert.Greater(number, previousNumber, $"{level.name} is listed twice or out of order.");
                    Assert.IsNotEmpty(level.VerifiedCuts, $"{level.name} has no verified cuts.");
                    previousNumber = number;
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(game);
            }
        }

        private static IEnumerable<string> LevelPrefabNames()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { LEVEL_FOLDER }))
            {
                yield return Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid));
            }
        }

        private static Level LoadLevelPrefab(string prefabName)
        {
            var level = AssetDatabase.LoadAssetAtPath<Level>($"{LEVEL_FOLDER}/{prefabName}.prefab");
            Assert.IsNotNull(level, $"{prefabName} has no Level component on its root.");
            return level;
        }

        // The settings and walls of the real game, so that the pile behaves as it does in play.
        private void SetUpGame()
        {
            var settings = AssetDatabase.LoadAssetAtPath<SliceSettings>("Assets/Settings/SliceSettings.asset");
            Set(_field, "_settings", settings);
            Set(_controller, "_settings", settings);
            var board = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Board.prefab"));
            SceneManager.MoveGameObjectToScene(board, _scene);
        }

        // Expects the route to win as it was recorded.
        private void Replay(Level level)
        {
            var wastedCut = MakeCuts(level, 0f, 0f);

            Assert.AreEqual(0, wastedCut, $"Cut {wastedCut} of the route split nothing.");
            Assert.AreEqual(GameState.Won, _controller.State, $"Collected {_controller.Progress:P1}.");
        }

        // Makes each cut of the route once the pile has come to rest, each moved sideways by the shift and turned
        // about its middle. Returns the number of the first cut that split nothing, or 0.
        private int MakeCuts(Level level, float shift, float degrees)
        {
            Run(1f);
            for (var i = 0; i < level.VerifiedCuts.Count && _controller.State == GameState.Playing; i++)
            {
                var stroke = level.VerifiedCuts[i];
                var half = (Vector2)(Quaternion.Euler(0f, 0f, degrees) * (stroke.End - stroke.Start)) * 0.5f;
                var middle = (stroke.Start + stroke.End) * 0.5f
                             + Vector2.Perpendicular(stroke.End - stroke.Start).normalized * shift;
                var moves = _controller.MovesLeft;
                Cut(middle - half, middle + half);
                Run(STEP);
                if (_controller.MovesLeft == moves)
                {
                    return i + 1;
                }

                RunUntilAtRest();
            }

            return 0;
        }

        private void RunUntilAtRest()
        {
            var restSeconds = 0f;
            for (var seconds = 0f; seconds < _settings.SettleTimeoutSeconds && restSeconds < _settings.RestSeconds;
                 seconds += STEP)
            {
                var progress = _controller.Progress;
                Run(STEP);
                if (_controller.State == GameState.Won || _controller.State == GameState.Lost)
                {
                    return;
                }

                restSeconds = _field.IsSettled() && Mathf.Approximately(progress, _controller.Progress)
                    ? restSeconds + STEP
                    : 0f;
            }
        }

        private void Run(float seconds)
        {
            for (var i = 0; i < Mathf.RoundToInt(seconds / STEP); i++)
            {
                _controller.Step();
                _physics.Simulate(STEP);
            }
        }

        private void Cut(Vector2 start, Vector2 end) => _controller.RequestCut(start, end);

        private void CutBlockDownTheMiddle() => Cut(new Vector2(0f, BLOCK_Y + 5f), new Vector2(0f, BLOCK_Y - 5f));

        private void Load(float pegX, int moves) => Play(BuildLevel(pegX, moves));

        // Level 1's layout: the large block on two pegs.
        private Level BuildLevel(float pegX, int moves)
        {
            var level = CreateObject("Level", _templates).AddComponent<Level>();
            Set(level, "_moves", moves);
            AddPeg(level.transform, -pegX);
            AddPeg(level.transform, pegX);
            AddBlock(level.transform);
            Physics.SyncTransforms();
            return level;
        }

        private void Play(Level level)
        {
            var serialized = new SerializedObject(_controller);
            var levels = serialized.FindProperty("_levels");
            levels.arraySize = 1;
            levels.GetArrayElementAtIndex(0).objectReferenceValue = level;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            // Loads the first level.
            _controller.Retry();
        }

        private void AddBlock(Transform level)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Toys/Block_A.prefab");
            var root = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(root, _templates);
            root.transform.SetParent(level, true);
            var renderer = root.GetComponentInChildren<MeshRenderer>();
            root.transform.localScale *= BLOCK_WIDTH / renderer.bounds.size.x;
            var offset = new Vector3(0f, BLOCK_Y, 0f) - renderer.bounds.center;
            root.transform.position += new Vector3(offset.x, offset.y, 0f);
        }

        private void AddPeg(Transform level, float x)
        {
            var peg = CreateObject("Peg", _templates);
            peg.transform.SetParent(level, false);
            peg.transform.position = new Vector3(x, PEG_Y, 0f);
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

        // Awake does not run outside play, and the beam needs it.
        private LaserBeam CreateLaserBeam()
        {
            var beam = CreateObject("LaserBeam", _scene).AddComponent<LaserBeam>();
            Set(beam, "_outline", CreateObject("Outline", _scene).AddComponent<LineRenderer>());
            Set(beam, "_core", CreateObject("Core", _scene).AddComponent<LineRenderer>());
            Set(beam, "_endpoint", CreateObject("Endpoint", _scene).transform);
            Set(beam, "_dimMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Toys/CutEdge.mat"));
            typeof(LaserBeam).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(beam, null);
            return beam;
        }

        private static void SetRoute(Level level, Vector2 start, Vector2 end)
        {
            var serialized = new SerializedObject(level);
            var cuts = serialized.FindProperty("_verifiedCuts");
            cuts.arraySize = 1;
            cuts.GetArrayElementAtIndex(0).FindPropertyRelative("_start").vector2Value = start;
            cuts.GetArrayElementAtIndex(0).FindPropertyRelative("_end").vector2Value = end;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private T Own<T>(T asset) where T : Object
        {
            _assets.Add(asset);
            return asset;
        }

        private static GameObject CreateObject(string name, Scene scene)
        {
            var created = new GameObject(name);
            SceneManager.MoveGameObjectToScene(created, scene);
            return created;
        }

        private static void Set(Object target, string field, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(Object target, string field, int value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
