using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The CPU reference for contact (Reactive Geometry Phase 8, §5.8 "Closest point"): the
    /// closest point on a triangle in double precision, the brute-force closest triangle, and
    /// the quantum the GPU's packed minimum allows (D2).
    /// </summary>
    internal static class ContactReference
    {
        public const double Levels = 32767.0;

        /// <summary>Distance from <paramref name="p"/> to triangle abc, in double precision.</summary>
        public static double Distance(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 closest)
        {
            double[] P = { p.x, p.y, p.z }, A = { a.x, a.y, a.z }, B = { b.x, b.y, b.z }, C = { c.x, c.y, c.z };
            double[] ab = Sub(B, A), ac = Sub(C, A), ap = Sub(P, A), bp = Sub(P, B), cp = Sub(P, C);
            double d1 = Dot(ab, ap), d2 = Dot(ac, ap), d3 = Dot(ab, bp), d4 = Dot(ac, bp), d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            double va = d3 * d6 - d5 * d4, vb = d5 * d2 - d1 * d6, vc = d1 * d4 - d3 * d2;
            double u, v, w;
            if (d1 <= 0 && d2 <= 0) { u = 1; v = 0; w = 0; }
            else if (d3 >= 0 && d4 <= d3) { u = 0; v = 1; w = 0; }
            else if (vc <= 0 && d1 >= 0 && d3 <= 0) { v = d1 / Math.Max(d1 - d3, 1e-300); u = 1 - v; w = 0; }
            else if (d6 >= 0 && d5 <= d6) { u = 0; v = 0; w = 1; }
            else if (vb <= 0 && d2 >= 0 && d6 <= 0) { w = d2 / Math.Max(d2 - d6, 1e-300); u = 1 - w; v = 0; }
            else if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            {
                w = (d4 - d3) / Math.Max(d4 - d3 + (d5 - d6), 1e-300);
                u = 0; v = 1 - w;
            }
            else
            {
                double denominator = 1.0 / Math.Max(va + vb + vc, 1e-300);
                v = vb * denominator; w = vc * denominator; u = 1 - v - w;
            }
            double[] q = { u * A[0] + v * B[0] + w * C[0], u * A[1] + v * B[1] + w * C[1], u * A[2] + v * B[2] + w * C[2] };
            closest = new Vector3((float)q[0], (float)q[1], (float)q[2]);
            double[] d = Sub(P, q);
            return Math.Sqrt(Dot(d, d));
        }

        /// <summary>The closest triangle to <paramref name="p"/> within <paramref name="range"/>, or -1.</summary>
        public static int ClosestTriangle(Vector3 p, float range, Vector3[] positions, int[] indices, out double distance)
        {
            distance = double.MaxValue;
            int best = -1;
            for (int t = 0; t < indices.Length / 3; t++)
            {
                double d = Distance(p, positions[indices[3 * t]], positions[indices[3 * t + 1]],
                    positions[indices[3 * t + 2]], out _);
                if (d <= range && d < distance)
                {
                    distance = d;
                    best = t;
                }
            }
            return best;
        }

        /// <summary>
        /// How far the distance the GPU reports may be from the true minimum: two levels of the
        /// square-root curve at that distance (the chosen triangle's level is at most the true
        /// minimum's, and each is rounded by half a level), plus single precision.
        /// </summary>
        public static double Quantum(double distance, double range)
        {
            double level = Math.Sqrt(Math.Max(distance, 0) / range) * Levels;
            double upper = (level + 1.0) / Levels, lower = Math.Max(level - 1.0, 0.0) / Levels;
            return (upper * upper - lower * lower) * range + 1e-5 * Math.Max(1.0, distance);
        }

        private static double[] Sub(double[] x, double[] y) => new[] { x[0] - y[0], x[1] - y[1], x[2] - y[2] };
        private static double Dot(double[] x, double[] y) => x[0] * y[0] + x[1] * y[1] + x[2] * y[2];
    }
}
