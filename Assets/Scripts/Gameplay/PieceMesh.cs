using System.Collections.Generic;
using UnityEngine;

namespace LaserSlice.Gameplay
{
    // The drawn geometry of one piece, in the toy's original local space, so markings never drift over cuts.
    public class PieceMesh
    {
        public List<Vector3> Vertices { get; } = new();
        public List<Vector3> Normals { get; } = new();
        public List<Vector2> Uvs { get; } = new();
        public List<int> Triangles { get; } = new();
        // The edges that cuts have made. Their coloured bands are drawn from these.
        public List<CutLine> CutLines { get; } = new();

        public static PieceMesh From(Mesh mesh)
        {
            var piece = new PieceMesh();
            mesh.GetVertices(piece.Vertices);
            mesh.GetNormals(piece.Normals);
            mesh.GetUVs(0, piece.Uvs);
            mesh.GetTriangles(piece.Triangles, 0);
            return piece;
        }

        public int AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
        {
            Vertices.Add(position);
            Normals.Add(normal);
            Uvs.Add(uv);
            return Vertices.Count - 1;
        }

        public Corner CornerAt(int vertex) => new(Vertices[vertex], Normals[vertex], Uvs[vertex]);
    }

    // One cut edge, in the piece's local space.
    public readonly struct CutLine
    {
        public Vector3 Origin { get; }
        // Points from the edge into the piece.
        public Vector3 Inward { get; }
        public Vector3 Along { get; }
        // The cut stretch, measured from Origin in the Along direction.
        public float From { get; }
        public float To { get; }

        public CutLine(Vector3 origin, Vector3 inward, Vector3 along, float from, float to)
        {
            Origin = origin;
            Inward = inward;
            Along = along;
            From = from;
            To = to;
        }
    }

    // A corner of a polygon being clipped.
    public readonly struct Corner
    {
        public Vector3 Position { get; }
        public Vector3 Normal { get; }
        public Vector2 Uv { get; }

        public Corner(Vector3 position, Vector3 normal, Vector2 uv)
        {
            Position = position;
            Normal = normal;
            Uv = uv;
        }

        // Keeps the part of the polygon where Dot(position, normal) is at least minimum.
        public static void Clip(List<Corner> polygon, List<Corner> spare, Vector3 normal, float minimum)
        {
            spare.Clear();
            spare.AddRange(polygon);
            polygon.Clear();
            for (var i = 0; i < spare.Count; i++)
            {
                var from = spare[i];
                var to = spare[(i + 1) % spare.Count];
                var fromDistance = Vector3.Dot(from.Position, normal) - minimum;
                var toDistance = Vector3.Dot(to.Position, normal) - minimum;

                if (fromDistance >= 0f)
                {
                    polygon.Add(from);
                }

                if (fromDistance >= 0f != toDistance >= 0f)
                {
                    var time = fromDistance / (fromDistance - toDistance);
                    polygon.Add(new Corner(Vector3.Lerp(from.Position, to.Position, time),
                        Vector3.Lerp(from.Normal, to.Normal, time).normalized,
                        Vector2.Lerp(from.Uv, to.Uv, time)));
                }
            }
        }
    }
}
