using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LaserSlice.Gameplay
{
    // A trial: cuts the pack's own 3D toys, with 3D physics locked to the board plane.
    public class Trial3DCutter : MonoBehaviour
    {
        private const float MINIMUM_PIECE_SIZE = 0.25f;
        private const float TOUCHING_DISTANCE = 0.02f;
        // A new piece's convex collider can overlap a neighbour, which would otherwise fire it away.
        private const float MAXIMUM_PUSH_OUT_SPEED = 1f;
        private const float WELD_SCALE = 100000f;
        private const float PREVIEW_DEPTH = -4f;

        [SerializeField] private List<Rigidbody> _toys = new List<Rigidbody>();
        [SerializeField] private LineRenderer _preview;

        private Camera _camera;
        private Vector2 _strokeStart;
        private bool _isAiming;

        public IReadOnlyList<Rigidbody> Toys => _toys;

        private void Awake()
        {
            _camera = Camera.main;
            _preview.positionCount = 2;
            _preview.enabled = false;
            foreach (Rigidbody toy in _toys)
            {
                LockToBoard(toy);
            }
        }

        private void Update()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null)
            {
                return;
            }

            Vector2 point = _camera.ScreenToWorldPoint(pointer.position.ReadValue());
            if (pointer.press.wasPressedThisFrame)
            {
                _strokeStart = point;
                _isAiming = true;
                _preview.enabled = true;
            }

            if (!_isAiming)
            {
                return;
            }

            _preview.SetPosition(0, new Vector3(_strokeStart.x, _strokeStart.y, PREVIEW_DEPTH));
            _preview.SetPosition(1, new Vector3(point.x, point.y, PREVIEW_DEPTH));
            if (pointer.press.wasReleasedThisFrame)
            {
                _isAiming = false;
                _preview.enabled = false;
                Cut(_strokeStart, point);
            }
        }

        // Returns how many toys the stroke cut.
        public int Cut(Vector2 start, Vector2 end)
        {
            int cutCount = 0;
            for (int i = _toys.Count - 1; i >= 0; i--)
            {
                if (TryCut(_toys[i], start, end))
                {
                    cutCount++;
                }
            }

            return cutCount;
        }

        private bool TryCut(Rigidbody toy, Vector2 start, Vector2 end)
        {
            Mesh mesh = toy.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] positions = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uvs = mesh.uv;
            int[] triangles = mesh.triangles;

            // The cut plane holds the stroke and the view direction, so the camera sees it edge-on.
            Vector2 direction = (end - start).normalized;
            var across = new Vector2(-direction.y, direction.x);
            float length = Vector2.Distance(start, end);

            var vertices = new Vertex[positions.Length];
            var distances = new float[positions.Length];
            var alongStroke = new float[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                Vector2 world = toy.transform.TransformPoint(positions[i]);
                vertices[i] = new Vertex(positions[i], normals[i], uvs[i]);
                distances[i] = Vector2.Dot(world - start, across);
                alongStroke[i] = Vector2.Dot(world - start, direction);
            }

            if (!StrokeGoesThrough(triangles, distances, alongStroke, length))
            {
                return false;
            }

            float scale = toy.transform.lossyScale.x;
            var parts = new List<List<Vertex>>();
            parts.AddRange(Separate(Keep(vertices, triangles, distances, 1f), TOUCHING_DISTANCE / scale));
            parts.AddRange(Separate(Keep(vertices, triangles, distances, -1f), TOUCHING_DISTANCE / scale));
            foreach (List<Vertex> part in parts)
            {
                Vector3 size = BoundsOf(part).size * scale;
                if (Mathf.Max(size.x, size.y, size.z) < MINIMUM_PIECE_SIZE)
                {
                    return false;
                }
            }

            Material material = toy.GetComponent<MeshRenderer>().sharedMaterial;
            foreach (List<Vertex> part in parts)
            {
                _toys.Add(CreatePiece(toy, part, material, toy.mass / parts.Count));
            }

            _toys.Remove(toy);
            toy.gameObject.SetActive(false);
            Destroy(toy.gameObject);
            return true;
        }

        // Every place where the line crosses the toy must lie between the two ends of the stroke.
        private static bool StrokeGoesThrough(int[] triangles, float[] distances, float[] alongStroke, float length)
        {
            bool isCrossed = false;
            for (int i = 0; i < triangles.Length; i++)
            {
                int a = triangles[i];
                int b = triangles[i % 3 == 2 ? i - 2 : i + 1];
                if (distances[a] >= 0f == distances[b] >= 0f)
                {
                    continue;
                }

                float along = Mathf.Lerp(alongStroke[a], alongStroke[b], distances[a] / (distances[a] - distances[b]));
                if (along <= 0f || along >= length)
                {
                    return false;
                }

                isCrossed = true;
            }

            return isCrossed;
        }

        // The triangles, clipped to one side of the plane, three vertices each.
        private static List<Vertex> Keep(Vertex[] vertices, int[] triangles, float[] distances, float side)
        {
            var result = new List<Vertex>();
            var polygon = new List<Vertex>(4);
            for (int first = 0; first < triangles.Length; first += 3)
            {
                polygon.Clear();
                for (int k = 0; k < 3; k++)
                {
                    int a = triangles[first + k];
                    int b = triangles[first + (k + 1) % 3];
                    float distanceA = distances[a] * side;
                    float distanceB = distances[b] * side;
                    if (distanceA >= 0f)
                    {
                        polygon.Add(vertices[a]);
                    }

                    if (distanceA >= 0f != distanceB >= 0f)
                    {
                        polygon.Add(Vertex.Lerp(vertices[a], vertices[b], distanceA / (distanceA - distanceB)));
                    }
                }

                for (int k = 2; k < polygon.Count; k++)
                {
                    result.Add(polygon[0]);
                    result.Add(polygon[k - 1]);
                    result.Add(polygon[k]);
                }
            }

            return result;
        }

        // One stroke can leave several loose parts on the same side, such as a head and a tail.
        private static List<List<Vertex>> Separate(List<Vertex> soup, float touchingDistance)
        {
            var ids = new Dictionary<Vector3Int, int>();
            var parents = new List<int>();
            var vertexIds = new int[soup.Count];
            for (int i = 0; i < soup.Count; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(soup[i].Position * WELD_SCALE);
                if (!ids.TryGetValue(key, out int id))
                {
                    id = parents.Count;
                    ids.Add(key, id);
                    parents.Add(id);
                }

                vertexIds[i] = id;
            }

            for (int i = 0; i < soup.Count; i += 3)
            {
                parents[Root(parents, vertexIds[i])] = Root(parents, vertexIds[i + 1]);
                parents[Root(parents, vertexIds[i + 1])] = Root(parents, vertexIds[i + 2]);
            }

            var byRoot = new Dictionary<int, List<Vertex>>();
            for (int i = 0; i < soup.Count; i++)
            {
                int root = Root(parents, vertexIds[i]);
                if (!byRoot.TryGetValue(root, out List<Vertex> part))
                {
                    part = new List<Vertex>();
                    byRoot.Add(root, part);
                }

                part.Add(soup[i]);
            }

            var parts = new List<List<Vertex>>(byRoot.Values);
            MergeTouching(parts, touchingDistance);
            return parts;
        }

        // The pack's toys are built from separate shells (eyes, beak, block faces) that must stay together.
        private static void MergeTouching(List<List<Vertex>> parts, float touchingDistance)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                for (int j = parts.Count - 1; j > i; j--)
                {
                    Bounds bounds = BoundsOf(parts[i]);
                    bounds.Expand(touchingDistance);
                    if (bounds.Intersects(BoundsOf(parts[j])))
                    {
                        parts[i].AddRange(parts[j]);
                        parts.RemoveAt(j);
                        j = parts.Count;
                    }
                }
            }
        }

        private static int Root(List<int> parents, int id)
        {
            while (parents[id] != id)
            {
                parents[id] = parents[parents[id]];
                id = parents[id];
            }

            return id;
        }

        private static Bounds BoundsOf(List<Vertex> part)
        {
            var bounds = new Bounds(part[0].Position, Vector3.zero);
            foreach (Vertex vertex in part)
            {
                bounds.Encapsulate(vertex.Position);
            }

            return bounds;
        }

        private static Rigidbody CreatePiece(Rigidbody source, List<Vertex> part, Material material, float mass)
        {
            var positions = new Vector3[part.Count];
            var normals = new Vector3[part.Count];
            var uvs = new Vector2[part.Count];
            var triangles = new int[part.Count];
            for (int i = 0; i < part.Count; i++)
            {
                positions[i] = part[i].Position;
                normals[i] = part[i].Normal;
                uvs[i] = part[i].Uv;
                triangles[i] = i;
            }

            var mesh = new Mesh { vertices = positions, normals = normals, uv = uvs, triangles = triangles };

            var piece = new GameObject("Piece", typeof(MeshFilter), typeof(MeshRenderer));
            piece.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            piece.transform.localScale = source.transform.lossyScale;
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            piece.GetComponent<MeshRenderer>().sharedMaterial = material;

            MeshCollider meshCollider = piece.AddComponent<MeshCollider>();
            meshCollider.convex = true;
            meshCollider.sharedMesh = mesh;

            Rigidbody body = piece.AddComponent<Rigidbody>();
            body.mass = mass;
            LockToBoard(body);
            body.linearVelocity = source.GetPointVelocity(piece.transform.TransformPoint(mesh.bounds.center));
            body.angularVelocity = source.angularVelocity;
            return body;
        }

        private static void LockToBoard(Rigidbody body)
        {
            body.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationX |
                               RigidbodyConstraints.FreezeRotationY;
            body.maxDepenetrationVelocity = MAXIMUM_PUSH_OUT_SPEED;
        }

        private readonly struct Vertex
        {
            public Vertex(Vector3 position, Vector3 normal, Vector2 uv)
            {
                Position = position;
                Normal = normal;
                Uv = uv;
            }

            public Vector3 Position { get; }
            public Vector3 Normal { get; }
            public Vector2 Uv { get; }

            public static Vertex Lerp(Vertex a, Vertex b, float t) => new Vertex(
                Vector3.Lerp(a.Position, b.Position, t),
                Vector3.Lerp(a.Normal, b.Normal, t).normalized,
                Vector2.Lerp(a.Uv, b.Uv, t));
        }
    }
}
