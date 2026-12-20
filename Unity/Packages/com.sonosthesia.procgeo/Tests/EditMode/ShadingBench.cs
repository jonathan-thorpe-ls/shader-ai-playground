using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The shading bench of Reactive Geometry Phase 9 (plan §5.1): the solver and the surface wave
    /// on one surface, struck from code by records written straight into the wave's strike buffer,
    /// so the same strike can be repeated on any mesh, spread by hand (C2) or weakened (C3). Reads
    /// back freely: it is a test.
    /// </summary>
    internal sealed class ShadingBench : IDisposable
    {
        public readonly ContactTestGeometry Geometry;
        public readonly NeighbourSimulation Simulation;
        public readonly SurfaceWaveStage Wave;
        public SimulationParameters Parameters = SimulationParameters.Nominal;
        /// <summary>A third of the rest area of the faces at each vertex.</summary>
        public readonly float[] Areas;
        public readonly float MeanEdge;

        public ShadingBench(ContactTestGeometry geometry, SurfaceWaveSettings wave)
        {
            Geometry = geometry;
            Simulation = new NeighbourSimulation(geometry.Resource);
            Wave = new SurfaceWaveStage(geometry.Resource, wave);
            Simulation.AddStage(Wave);
            Areas = ShadingMeasures.VertexAreas(geometry.Rest, geometry.Indices);
            MeanEdge = ShadingMeasures.MeanEdge(geometry);
        }

        public uint Step => Simulation.StepSequence;

        /// <summary>Writes <paramref name="records"/> as contact records, starting at the next step.</summary>
        public void Strike(IReadOnlyList<SurfaceWaveStage.StrikeRecord> records)
        {
            SurfaceWaveStage.StrikeRecord[] array = new SurfaceWaveStage.StrikeRecord[records.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = records[i];
                array[i].StartStep = Step;
            }
            Wave.Strikes.SetData(array, 0, 0, array.Length);
            Wave.ContactStrikeCount = array.Length;
        }

        public void Run(int steps)
        {
            for (int i = 0; i < steps; i++)
                Simulation.RecordFixedSteps(1, Parameters);
        }

        public Vector3[] Positions() =>
            ContactTestGeometry.Read<Vector3>(Geometry.Resource.Live.Simulation.Position(Simulation.ReadIndex));

        public Vector4[] WaveValues() => ContactTestGeometry.Read<Vector4>(Wave.Values);

        public void Dispose()
        {
            Wave.Dispose();
            Simulation.Dispose();
        }
    }

    /// <summary>A sphere's strike as contact computes it (Design §6.4), for the bench.</summary>
    [NoAutoStaticsCleanup]
    internal readonly struct BenchStrike
    {
        public readonly string Name;
        public readonly float Radius;
        public readonly float Softness;
        public readonly float Mass;
        public readonly float Approach;

        public BenchStrike(string name, float radius, float softness, float mass = 1f, float approach = 2f)
        {
            Name = name;
            Radius = radius;
            Softness = softness;
            Mass = mass;
            Approach = approach;
        }

        /// <summary>The scenes' smallest, middle and largest spheres (Phase 8 `02_TouchProperties`).</summary>
        public static readonly BenchStrike Small = new("small hard", 0.045f, 0f);
        public static readonly BenchStrike Middle = new("middle", 0.075f, 0.5f);
        public static readonly BenchStrike Large = new("large soft", 0.11f, 1f);
        public static readonly BenchStrike[] All = { Small, Middle, Large };

        public float Footprint => Radius * (0.5f + 1.5f * Mathf.Clamp01(Softness));

        /// <summary>The impulse, glow and contact time contact writes (WriteStrike in Contact.compute).</summary>
        public void Totals(ContactSurfaceSettings surface, float waveSpeed, out float impulse, out float glow, out float contactTime)
        {
            float magnitude = Mass * Approach * surface.strikeGain;
            impulse = -magnitude;
            float brightness = Mathf.Min(1f * surface.glowGain * magnitude, surface.glowLimit);
            glow = brightness * Mathf.PI * Footprint * Footprint;
            contactTime = surface.contactScale * Footprint / Mathf.Max(waveSpeed, 1e-4f);
        }

        /// <summary>The strike at one vertex, as <c>SurfaceWave.Strike</c> gives it.</summary>
        public List<SurfaceWaveStage.StrikeRecord> AtVertex(int vertex, ContactSurfaceSettings surface, float waveSpeed,
            float impulseScale = 1f)
        {
            Totals(surface, waveSpeed, out float impulse, out float glow, out float contactTime);
            uint v = (uint)vertex;
            return new List<SurfaceWaveStage.StrikeRecord>
            {
                new()
                {
                    VertexA = v, VertexB = v, VertexC = v,
                    Weights = new Vector3(1f, 0f, 0f),
                    Impulse = impulse * impulseScale,
                    Glow = new Vector3(glow, glow, glow),
                    ContactTime = contactTime
                }
            };
        }

        /// <summary>
        /// C2: the same totals spread over the vertices within the footprint (at least two mean
        /// edges), walked on the graph (rule 4), by a smooth bump whose weights sum to 1.
        /// </summary>
        public List<SurfaceWaveStage.StrikeRecord> Spread(ShadingBench bench, int vertex, ContactSurfaceSettings surface,
            float waveSpeed, float impulseScale = 1f)
        {
            Totals(surface, waveSpeed, out float impulse, out float glow, out float contactTime);
            float reach = Mathf.Max(Footprint, 2f * bench.MeanEdge);
            float[] distance = bench.Geometry.GraphDistances(vertex);
            List<(int Vertex, float Weight)> weights = new();
            float sum = 0f;
            for (int i = 0; i < distance.Length; i++)
            {
                if (distance[i] >= reach) continue;
                float x = distance[i] / reach;
                float w = (1f - x * x) * (1f - x * x);
                weights.Add((i, w));
                sum += w;
            }
            List<SurfaceWaveStage.StrikeRecord> records = new();
            for (int i = 0; i < weights.Count; i += 3)
            {
                SurfaceWaveStage.StrikeRecord record = new()
                {
                    Impulse = impulse * impulseScale,
                    Glow = new Vector3(glow, glow, glow),
                    ContactTime = contactTime
                };
                Vector3 w = Vector3.zero;
                uint a = (uint)weights[i].Vertex, b = a, c = a;
                w.x = weights[i].Weight / sum;
                if (i + 1 < weights.Count) { b = (uint)weights[i + 1].Vertex; w.y = weights[i + 1].Weight / sum; }
                if (i + 2 < weights.Count) { c = (uint)weights[i + 2].Vertex; w.z = weights[i + 2].Weight / sum; }
                record.VertexA = a; record.VertexB = b; record.VertexC = c;
                record.Weights = w;
                records.Add(record);
            }
            if (records.Count > SurfaceWaveStage.MaximumContactStrikes)
                throw new InvalidOperationException($"The spread needs {records.Count} records.");
            return records;
        }
    }

    /// <summary>The measures of plan §5.1, on fields read from the bench.</summary>
    internal static class ShadingMeasures
    {
        public const float LitShare = 0.01f;

        public static float[] VertexAreas(Vector3[] rest, int[] indices)
        {
            float[] areas = new float[rest.Length];
            for (int t = 0; t < indices.Length; t += 3)
            {
                int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                float area = 0.5f * Vector3.Cross(rest[b] - rest[a], rest[c] - rest[a]).magnitude / 3f;
                areas[a] += area;
                areas[b] += area;
                areas[c] += area;
            }
            return areas;
        }

        public static float MeanEdge(ContactTestGeometry geometry)
        {
            double sum = 0;
            int count = 0;
            for (int i = 0; i < geometry.VertexCount; i++)
            for (int slot = geometry.Offsets[i]; slot < geometry.Offsets[i + 1]; slot++)
            {
                sum += (geometry.Rest[geometry.Neighbours[slot]] - geometry.Rest[i]).magnitude;
                count++;
            }
            return count > 0 ? (float)(sum / count) : 0f;
        }

        /// <summary>
        /// √(Σ A_i (f_i − mean of f over the neighbours of i)²) / √(Σ A_i f_i²), over the vertices
        /// where |f| is above a hundredth of its peak. 0 for a constant; near 1 for saw teeth.
        /// </summary>
        public static float Roughness(float[] field, float[] areas, int[] offsets, int[] neighbours)
        {
            float peak = 0f;
            for (int i = 0; i < field.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(field[i]));
            if (peak <= 0f) return 0f;
            double rough = 0, energy = 0;
            for (int i = 0; i < field.Length; i++)
            {
                if (Mathf.Abs(field[i]) < LitShare * peak) continue;
                int count = offsets[i + 1] - offsets[i];
                if (count == 0) continue;
                double mean = 0;
                for (int slot = offsets[i]; slot < offsets[i + 1]; slot++) mean += field[neighbours[slot]];
                mean /= count;
                double d = field[i] - mean;
                rough += areas[i] * d * d;
                energy += areas[i] * (double)field[i] * field[i];
            }
            return energy > 0 ? (float)Math.Sqrt(rough / energy) : 0f;
        }

        /// <summary>The same for a vector field, by its length.</summary>
        public static float Roughness(Vector3[] field, float[] areas, int[] offsets, int[] neighbours)
        {
            float peak = 0f;
            for (int i = 0; i < field.Length; i++) peak = Mathf.Max(peak, field[i].magnitude);
            if (peak <= 0f) return 0f;
            double rough = 0, energy = 0;
            for (int i = 0; i < field.Length; i++)
            {
                if (field[i].magnitude < LitShare * peak) continue;
                int count = offsets[i + 1] - offsets[i];
                if (count == 0) continue;
                Vector3 mean = Vector3.zero;
                for (int slot = offsets[i]; slot < offsets[i + 1]; slot++) mean += field[neighbours[slot]];
                mean /= count;
                rough += areas[i] * (double)(field[i] - mean).sqrMagnitude;
                energy += areas[i] * (double)field[i].sqrMagnitude;
            }
            return energy > 0 ? (float)Math.Sqrt(rough / energy) : 0f;
        }

        /// <summary>Normals as the publish kernel gives them: the sum of the faces' cross products (area weights).</summary>
        public static Vector3[] AreaNormals(Vector3[] positions, int[] indices)
        {
            Vector3[] normals = new Vector3[positions.Length];
            for (int t = 0; t < indices.Length; t += 3)
            {
                int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                Vector3 n = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                normals[a] += n;
                normals[b] += n;
                normals[c] += n;
            }
            for (int i = 0; i < normals.Length; i++) normals[i] = normals[i].normalized;
            return normals;
        }

        /// <summary>Normals weighted by the angle of each face at the vertex.</summary>
        public static Vector3[] AngleNormals(Vector3[] positions, int[] indices)
        {
            Vector3[] normals = new Vector3[positions.Length];
            for (int t = 0; t < indices.Length; t += 3)
            {
                int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                Vector3 n = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                if (n.sqrMagnitude <= 1e-24f) continue;
                n.Normalize();
                normals[a] += n * Angle(positions[a], positions[b], positions[c]);
                normals[b] += n * Angle(positions[b], positions[c], positions[a]);
                normals[c] += n * Angle(positions[c], positions[a], positions[b]);
            }
            for (int i = 0; i < normals.Length; i++) normals[i] = normals[i].normalized;
            return normals;
        }

        private static float Angle(Vector3 at, Vector3 p, Vector3 q)
        {
            Vector3 u = (p - at).normalized, v = (q - at).normalized;
            return Mathf.Acos(Mathf.Clamp(Vector3.Dot(u, v), -1f, 1f));
        }

        public static float Peak(float[] field)
        {
            float peak = 0f;
            for (int i = 0; i < field.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(field[i]));
            return peak;
        }

        /// <summary>The share of lit vertices (glow above a hundredth of its peak) whose emission is over 1.</summary>
        public static float ClippedShare(float[] glow, float intensity)
        {
            float peak = Peak(glow);
            if (peak <= 0f) return 0f;
            int lit = 0, clipped = 0;
            for (int i = 0; i < glow.Length; i++)
            {
                if (glow[i] < LitShare * peak) continue;
                lit++;
                if (glow[i] * intensity > 1f) clipped++;
            }
            return lit > 0 ? (float)clipped / lit : 0f;
        }

        /// <summary>
        /// RMS of (coarse − fine) at the coarse vertices, each matched to the nearest fine vertex,
        /// over the fine field's peak. Returns the largest match distance in <paramref name="worstMatch"/>.
        /// </summary>
        public static float ResolutionError(float[] coarse, Vector3[] coarseRest, float[] fine, Vector3[] fineRest,
            int[] match, out float worstMatch)
        {
            float peak = Peak(fine);
            worstMatch = 0f;
            if (peak <= 0f) return 0f;
            double sum = 0;
            int count = 0;
            for (int i = 0; i < coarse.Length; i++)
            {
                int j = match[i];
                worstMatch = Mathf.Max(worstMatch, (coarseRest[i] - fineRest[j]).magnitude);
                if (Mathf.Abs(coarse[i]) < LitShare * peak && Mathf.Abs(fine[j]) < LitShare * peak) continue;
                double d = coarse[i] - fine[j];
                sum += d * d;
                count++;
            }
            return count > 0 ? (float)(Math.Sqrt(sum / count) / peak) : 0f;
        }

        /// <summary>For each coarse vertex, the nearest fine vertex (brute force on a spatial hash).</summary>
        public static int[] Match(Vector3[] coarse, Vector3[] fine)
        {
            Dictionary<Vector3Int, List<int>> grid = new();
            const float cell = 0.05f;
            Vector3Int Key(Vector3 p) => new(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            for (int j = 0; j < fine.Length; j++)
            {
                Vector3Int k = Key(fine[j]);
                if (!grid.TryGetValue(k, out List<int> list)) grid[k] = list = new List<int>();
                list.Add(j);
            }
            int[] match = new int[coarse.Length];
            for (int i = 0; i < coarse.Length; i++)
            {
                Vector3Int k = Key(coarse[i]);
                float best = float.MaxValue;
                int bestIndex = 0;
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    if (!grid.TryGetValue(k + new Vector3Int(x, y, z), out List<int> list)) continue;
                    foreach (int j in list)
                    {
                        float d = (fine[j] - coarse[i]).sqrMagnitude;
                        if (d < best) { best = d; bestIndex = j; }
                    }
                }
                match[i] = bestIndex;
            }
            return match;
        }

        /// <summary>
        /// How square a lit patch is (C9, "fronts follow the grid"): the glow-weighted fourfold
        /// component of the positions about <paramref name="centre"/>, in the tangent plane of
        /// <paramref name="normal"/>, |Σ w r² e^{4iθ}| / Σ w r². 0 for a round front; a second
        /// moment cannot see a square, which has the symmetry of a circle to second order.
        /// </summary>
        public static float Anisotropy(float[] weight, Vector3[] rest, Vector3 centre, Vector3 normal)
        {
            Vector3 u = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(normal, u);
            float peak = Peak(weight);
            double re = 0, im = 0, total = 0;
            for (int i = 0; i < rest.Length; i++)
            {
                float w = weight[i];
                if (w < LitShare * peak) continue;
                Vector3 d = rest[i] - centre;
                // Only the patch near the strike: a sphere wraps round.
                if (Vector3.Dot(d, normal) < -0.5f) continue;
                double x = Vector3.Dot(d, u), y = Vector3.Dot(d, v);
                double r2 = x * x + y * y;
                if (r2 <= 0) continue;
                double theta = Math.Atan2(y, x);
                re += w * r2 * Math.Cos(4 * theta);
                im += w * r2 * Math.Sin(4 * theta);
                total += w * r2;
            }
            return total > 0 ? (float)(Math.Sqrt(re * re + im * im) / total) : 0f;
        }
    }
}
