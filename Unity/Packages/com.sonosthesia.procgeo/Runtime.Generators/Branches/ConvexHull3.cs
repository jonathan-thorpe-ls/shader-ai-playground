using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Incremental 3D convex hull in double precision for small point sets (junction
    /// patches: a few rings and apexes). Faces are wound so that the right-handed
    /// normal (b - a) x (c - a) points outward, the convention used by the mesh.
    /// Points on or inside the current hull are skipped, so callers must check that
    /// every point they need was kept.
    /// </summary>
    internal static class ConvexHull3
    {
        private struct Face
        {
            public int A, B, C;
            public double Nx, Ny, Nz, D;
            public bool Alive;
        }

        /// <summary>Returns hull triangles as point-index triples.</summary>
        public static List<Vector3Int> Build(IReadOnlyList<Vector3d> points, double epsilon)
        {
            int count = points.Count;
            if (count < 4)
                throw new GeometryGenerationException("A convex hull needs at least four points.");

            int[] seed = InitialTetrahedron(points, epsilon);
            List<Face> faces = new();
            Dictionary<long, int> edges = new(EdgeKeyComparer.Instance);
            Vector3d inside = (points[seed[0]] + points[seed[1]] + points[seed[2]] + points[seed[3]]) * 0.25;
            AddOriented(seed[0], seed[1], seed[2]);
            AddOriented(seed[0], seed[3], seed[1]);
            AddOriented(seed[0], seed[2], seed[3]);
            AddOriented(seed[1], seed[3], seed[2]);

            List<int> visible = new();
            List<(int, int)> horizon = new();
            for (int p = 0; p < count; p++)
            {
                if (p == seed[0] || p == seed[1] || p == seed[2] || p == seed[3])
                    continue;
                Vector3d point = points[p];
                visible.Clear();
                for (int f = 0; f < faces.Count; f++)
                {
                    Face face = faces[f];
                    if (face.Alive && Distance(face, point) > epsilon)
                        visible.Add(f);
                }
                if (visible.Count == 0)
                    continue;

                horizon.Clear();
                foreach (int f in visible)
                {
                    Face face = faces[f];
                    CollectHorizon(face.A, face.B, point);
                    CollectHorizon(face.B, face.C, point);
                    CollectHorizon(face.C, face.A, point);
                }
                foreach (int f in visible)
                    Remove(f);
                foreach ((int u, int v) in horizon)
                    Add(u, v, p);
            }

            List<Vector3Int> result = new();
            foreach (Face face in faces)
            {
                if (face.Alive)
                    result.Add(new Vector3Int(face.A, face.B, face.C));
            }
            return result;

            void CollectHorizon(int u, int v, Vector3d point)
            {
                // The face across the directed edge (u, v) owns (v, u).
                if (!edges.TryGetValue(Key(v, u), out int across))
                    throw new GeometryGenerationException("The convex hull lost an edge.");
                if (!faces[across].Alive || Distance(faces[across], point) <= epsilon)
                    horizon.Add((u, v));
            }

            void AddOriented(int a, int b, int c)
            {
                Face face = MakeFace(a, b, c);
                if (Distance(face, inside) > 0.0)
                    Add(a, c, b);
                else
                    Add(a, b, c);
            }

            void Add(int a, int b, int c)
            {
                int index = faces.Count;
                faces.Add(MakeFace(a, b, c));
                edges[Key(a, b)] = index;
                edges[Key(b, c)] = index;
                edges[Key(c, a)] = index;
            }

            void Remove(int f)
            {
                Face face = faces[f];
                face.Alive = false;
                faces[f] = face;
                RemoveEdge(face.A, face.B, f);
                RemoveEdge(face.B, face.C, f);
                RemoveEdge(face.C, face.A, f);
            }

            void RemoveEdge(int a, int b, int f)
            {
                long key = Key(a, b);
                if (edges.TryGetValue(key, out int owner) && owner == f)
                    edges.Remove(key);
            }

            Face MakeFace(int a, int b, int c)
            {
                Vector3d n = Vector3d.Cross(points[b] - points[a], points[c] - points[a]);
                double length = n.Magnitude;
                if (length <= 0.0)
                    throw new GeometryGenerationException("The convex hull produced a degenerate face.");
                n /= length;
                return new Face
                {
                    A = a, B = b, C = c,
                    Nx = n.X, Ny = n.Y, Nz = n.Z,
                    D = Vector3d.Dot(n, points[a]),
                    Alive = true
                };
            }
        }

        private static double Distance(Face face, Vector3d point) =>
            face.Nx * point.X + face.Ny * point.Y + face.Nz * point.Z - face.D;

        private static long Key(int a, int b) => ((long)a << 32) | (uint)b;

        private static int[] InitialTetrahedron(IReadOnlyList<Vector3d> points, double epsilon)
        {
            int a = 0;
            int b = -1;
            double best = 0.0;
            for (int i = 1; i < points.Count; i++)
            {
                double d = (points[i] - points[a]).SqrMagnitude;
                if (d > best) { best = d; b = i; }
            }
            if (b < 0 || best <= epsilon * epsilon)
                throw new GeometryGenerationException("Hull points are coincident.");

            Vector3d ab = points[b] - points[a];
            int c = -1;
            best = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                double d = Vector3d.Cross(ab, points[i] - points[a]).SqrMagnitude;
                if (d > best) { best = d; c = i; }
            }
            if (c < 0 || best <= epsilon * epsilon)
                throw new GeometryGenerationException("Hull points are collinear.");

            Vector3d normal = Vector3d.Cross(ab, points[c] - points[a]).Normalized;
            int d4 = -1;
            best = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                double d = Math.Abs(Vector3d.Dot(normal, points[i] - points[a]));
                if (d > best) { best = d; d4 = i; }
            }
            if (d4 < 0 || best <= epsilon)
                throw new GeometryGenerationException("Hull points are coplanar.");
            return new[] { a, b, c, d4 };
        }
    }

    /// <summary>Minimal double-precision vector for geometry construction.</summary>
    internal readonly struct Vector3d
    {
        public readonly double X, Y, Z;

        public Vector3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public Vector3d(Vector3 v) : this(v.x, v.y, v.z)
        {
        }

        public double SqrMagnitude => X * X + Y * Y + Z * Z;
        public double Magnitude => Math.Sqrt(SqrMagnitude);
        public Vector3d Normalized => this / Magnitude;
        public Vector3 ToVector3() => new((float)X, (float)Y, (float)Z);

        public static Vector3d operator +(Vector3d a, Vector3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3d operator -(Vector3d a, Vector3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3d operator *(Vector3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);
        public static Vector3d operator /(Vector3d a, double s) => new(a.X / s, a.Y / s, a.Z / s);
        public static double Dot(Vector3d a, Vector3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vector3d Cross(Vector3d a, Vector3d b) =>
            new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }
}
