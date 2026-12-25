using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Rendering;
#endif

namespace LaserSlice.Gameplay
{
    // One cut drawn across the board, in board space.
    [Serializable]
    public struct Stroke
    {
        [SerializeField] private Vector2 _start;
        [SerializeField] private Vector2 _end;

        public Vector2 Start => _start;
        public Vector2 End => _end;
    }

    // On the root of a level prefab. The toys and hardware are its children, and the level's rules are here.
    public class Level : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _moves = 3;
        [Tooltip("Share of the starting area that has to be collected. 1 is all of it.")]
        [SerializeField, Range(0.01f, 1f)] private float _target = 1f;
        [Tooltip("A dashed line shown until the first cut. Equal ends mean no guide.")]
        [SerializeField] private Stroke _guideLine;
        [Tooltip("A route that wins, in order. A test replays it, letting the pile come to rest between cuts.")]
        [SerializeField] private List<Stroke> _verifiedCuts = new();

        public int Moves => _moves;
        public float Target => _target;
        public Stroke GuideLine => _guideLine;
        public IReadOnlyList<Stroke> VerifiedCuts => _verifiedCuts;

#if UNITY_EDITOR
        private const float BOARD_HALF_WIDTH = 4.5f;
        private const float BOARD_HEIGHT = 13f;
        // Toys resting on a peg or on each other may sink in by this much.
        private const float OVERLAP_TOLERANCE = 0.02f;
        // How far off the board plane the middle of a toy's mesh may be.
        private const float DEPTH_TOLERANCE = 0.05f;

        // What is wrong with the authored layout. Empty when nothing is.
        public List<string> FindProblems()
        {
            var problems = new List<string>();
            var toys = GetComponentsInChildren<CuttableBody>();
            if (toys.Length == 0)
            {
                problems.Add("There are no toys.");
            }

            if (_verifiedCuts.Count > _moves)
            {
                problems.Add($"The verified route takes {_verifiedCuts.Count} cuts, and there are {_moves} moves.");
            }

            foreach (var child in GetComponentsInChildren<Transform>())
            {
                if (PrefabUtility.IsPrefabAssetMissing(child.gameObject))
                {
                    problems.Add($"{child.name}: its prefab is missing.");
                }
            }

            // A pack prefab dragged in as it is would fall, but could not be cut or collected.
            foreach (var body in GetComponentsInChildren<Rigidbody>())
            {
                if (!body.TryGetComponent<CuttableBody>(out _))
                {
                    problems.Add($"{body.name}: has no Cuttable Body. Use a prefab from Prefabs/Toys.");
                }
            }

            foreach (var toy in toys)
            {
                var mesh = toy.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null || !mesh.isReadable)
                {
                    problems.Add($"{toy.name}: the mesh is missing or does not have Read/Write turned on.");
                    continue;
                }

                // A box or sphere left over from the pack would stay whole when the toy is cut, unseen.
                if (toy.GetComponentsInChildren<Collider>().Length > 1)
                {
                    problems.Add($"{toy.name}: has another collider besides its Mesh Collider.");
                }

                var depthOffset = toy.GetComponent<MeshRenderer>().bounds.center.z;
                if (Mathf.Abs(depthOffset) > DEPTH_TOLERANCE)
                {
                    problems.Add($"{toy.name}: its mesh is {depthOffset:F2} off the board plane.");
                }

                // The collider's, because a turned toy's renderer bounds are larger than the toy.
                var bounds = toy.GetComponent<Collider>().bounds;
                if (Mathf.Max(-bounds.min.x, bounds.max.x) > BOARD_HALF_WIDTH + OVERLAP_TOLERANCE || bounds.min.y < 0f)
                {
                    problems.Add($"{toy.name}: reaches outside the board.");
                }
            }

            AddOverlaps(problems);
            return problems;
        }

        // Toys against toys and hardware. Hardware may overlap itself.
        private void AddOverlaps(List<string> problems)
        {
            var colliders = GetComponentsInChildren<Collider>();
            for (var i = 0; i < colliders.Length; i++)
            {
                for (var j = i + 1; j < colliders.Length; j++)
                {
                    var first = colliders[i];
                    var second = colliders[j];
                    if (!first.TryGetComponent<CuttableBody>(out _) && !second.TryGetComponent<CuttableBody>(out _))
                    {
                        continue;
                    }

                    if (Physics.ComputePenetration(first, first.transform.position, first.transform.rotation,
                            second, second.transform.position, second.transform.rotation, out _, out var depth)
                        && depth > OVERLAP_TOLERANCE)
                    {
                        problems.Add($"{first.name} overlaps {second.name} by {depth:F2}.");
                    }
                }
            }
        }

        private void OnDrawGizmos()
        {
            // In play the toys are being cut, and the numbers would describe pieces.
            if (Application.isPlaying)
            {
                return;
            }

            // Prefab mode has no board to place things against.
            Gizmos.color = Color.grey;
            Gizmos.DrawWireCube(new Vector3(0f, BOARD_HEIGHT * 0.5f), new Vector3(BOARD_HALF_WIDTH * 2f, BOARD_HEIGHT));

            DrawStroke(_guideLine, Color.cyan, "Guide");
            for (var i = 0; i < _verifiedCuts.Count; i++)
            {
                DrawStroke(_verifiedCuts[i], Color.yellow, $"Cut {i + 1}");
            }

            var style = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white } };
            var totalArea = DrawShares(style);
            var header = $"Moves {_moves}   Target {Mathf.RoundToInt(_target * 100f)}%   Total area {totalArea:F1}";
            Handles.Label(new Vector3(-BOARD_HALF_WIDTH, BOARD_HEIGHT + 1.5f), header, style);

            var problems = FindProblems();
            if (problems.Count > 0)
            {
                style.normal.textColor = Color.red;
                Handles.Label(new Vector3(-BOARD_HALF_WIDTH, BOARD_HEIGHT + 1f), string.Join("\n", problems), style);
            }
        }

        // Labels each toy with its share of the level, measured as the field will. Returns the total area.
        private float DrawShares(GUIStyle style)
        {
            var toys = GetComponentsInChildren<CuttableBody>();
            var areas = new float[toys.Length];
            var total = 0f;
            for (var i = 0; i < toys.Length; i++)
            {
                var mesh = toys[i].GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null || !mesh.isReadable)
                {
                    continue;
                }

                areas[i] = MeshSlicer.ViewArea(PieceMesh.From(mesh), toys[i].transform.localToWorldMatrix, out _);
                total += areas[i];
            }

            for (var i = 0; i < toys.Length; i++)
            {
                if (areas[i] > 0f)
                {
                    var centre = toys[i].GetComponent<MeshRenderer>().bounds.center;
                    // In front of the toy, or the toy would hide it in a perspective view.
                    centre.z = 0f;
                    Handles.Label(centre, $"{areas[i] / total * 100f:F0}%", style);
                }
            }

            return total;
        }

        private static void DrawStroke(Stroke stroke, Color colour, string label)
        {
            if (stroke.Start == stroke.End)
            {
                return;
            }

            // Handles, so that the line shows over the toys it cuts through. A gizmo line would be hidden inside them.
            var zTest = Handles.zTest;
            Handles.zTest = CompareFunction.Always;
            Handles.color = colour;
            Handles.DrawLine(stroke.Start, stroke.End, 2f);
            Handles.DrawSolidDisc(stroke.Start, Vector3.forward, 0.1f);
            Handles.Label(stroke.Start, label);
            Handles.zTest = zTest;
        }
#endif
    }
}
