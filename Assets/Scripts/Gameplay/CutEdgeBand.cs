using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LaserSlice.Gameplay
{
    // Writes a piece into a mesh: the toy's triangles, then a coloured band on the surface beside each cut
    // edge. The cut faces are left open, because the camera looks along them and never sees inside.
    public static class CutEdgeBand
    {
        // In board units.
        private const float BAND_LIFT = 0.01f;
        private const float LINE_LIFT = 0.02f;
        // Keeps the bands of two cut edges from z-fighting where they overlap in a corner.
        private const float LINE_LIFT_STEP = 0.0002f;
        private const float LINE_FRACTION = 0.25f;

        // The two halves of the cut edge texture.
        private static readonly Vector2 BAND_UV = new(0.25f, 0.5f);
        private static readonly Vector2 LINE_UV = new(0.75f, 0.5f);

        // view is the camera's direction in the piece's local space, and scale the piece's size on the board.
        public static void Write(PieceMesh piece, Mesh mesh, Vector3 view, float scale, float width)
        {
            var bands = new PieceMesh();
            var polygon = new List<Corner>();
            var spare = new List<Corner>();
            for (var i = 0; i < piece.CutLines.Count; i++)
            {
                var line = piece.CutLines[i];
                var lift = i * LINE_LIFT_STEP;
                Add(bands, piece, line, view, width / scale, (BAND_LIFT + lift) / scale, BAND_UV, polygon, spare);
                Add(bands, piece, line, view, width * LINE_FRACTION / scale, (LINE_LIFT + lift) / scale, LINE_UV,
                    polygon, spare);
            }

            var vertices = new List<Vector3>(piece.Vertices);
            vertices.AddRange(bands.Vertices);
            var normals = new List<Vector3>(piece.Normals);
            normals.AddRange(bands.Normals);
            var uvs = new List<Vector2>(piece.Uvs);
            uvs.AddRange(bands.Uvs);

            mesh.Clear();
            mesh.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(piece.Triangles, 0);
            mesh.SetTriangles(bands.Triangles, 1, true, piece.Vertices.Count);
        }

        private static void Add(PieceMesh bands, PieceMesh piece, CutLine line, Vector3 view, float width,
            float lift, Vector2 uv, List<Corner> polygon, List<Corner> spare)
        {
            var normal = -(line.Inward + view).normalized;
            var start = Vector3.Dot(line.Origin, line.Inward);
            var along = Vector3.Dot(line.Origin, line.Along);
            var triangles = piece.Triangles;
            for (var t = 0; t < triangles.Count; t += 3)
            {
                var a = piece.Vertices[triangles[t]];
                var b = piece.Vertices[triangles[t + 1]];
                var c = piece.Vertices[triangles[t + 2]];
                // Pieces turn only around the view axis, so a face turned away never comes into sight.
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), view) >= 0f)
                {
                    continue;
                }

                var first = Vector3.Dot(a, line.Inward) - start;
                var second = Vector3.Dot(b, line.Inward) - start;
                var third = Vector3.Dot(c, line.Inward) - start;
                if ((first < 0f && second < 0f && third < 0f) || (first > width && second > width && third > width))
                {
                    continue;
                }

                polygon.Clear();
                polygon.Add(piece.CornerAt(triangles[t]));
                polygon.Add(piece.CornerAt(triangles[t + 1]));
                polygon.Add(piece.CornerAt(triangles[t + 2]));
                Corner.Clip(polygon, spare, line.Inward, start);
                Corner.Clip(polygon, spare, -line.Inward, -(start + width));
                // Running past both ends closes the gap at a blunt corner.
                Corner.Clip(polygon, spare, line.Along, along + line.From - width);
                Corner.Clip(polygon, spare, -line.Along, -(along + line.To + width));
                if (polygon.Count < 3)
                {
                    continue;
                }

                var offset = bands.Vertices.Count;
                foreach (var corner in polygon)
                {
                    // Lifted towards the camera. Indices are relative to the band's first vertex.
                    bands.AddVertex(corner.Position - view * lift, normal, uv);
                }

                for (var i = 1; i < polygon.Count - 1; i++)
                {
                    bands.Triangles.Add(offset);
                    bands.Triangles.Add(offset + i);
                    bands.Triangles.Add(offset + i + 1);
                }
            }
        }
    }
}
