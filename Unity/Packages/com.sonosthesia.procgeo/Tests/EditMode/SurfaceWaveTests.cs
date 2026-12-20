using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The surface wave of Reactive Geometry Phase 8 (plan §5.2, §5.8): its weights, its speed,
    /// that it travels over the surface and not through space, that it stays bounded, and the
    /// force it puts on the solver.
    /// </summary>
    public sealed class SurfaceWaveTests
    {
        private const float FixedDeltaTime = 1f / 60f;

        /// <summary>A U-shaped strip: two sheets <see cref="Gap"/> apart, joined by a fold at x = <see cref="Length"/>.</summary>
        internal sealed class FoldGenerator : CpuGeometryGenerator
        {
            public const float Length = 1f;
            public const float Gap = 0.06f;
            public const float Width = 0.5f;

            public FoldGenerator(int along = 96, int across = 12)
            {
                float radius = Gap * 0.5f;
                float total = 2f * Length + Mathf.PI * radius;
                int rows = along + 1, columns = across + 1;
                Vector3[] positions = new Vector3[rows * columns];
                Vector3[] normals = new Vector3[positions.Length];
                Vector4[] tangents = new Vector4[positions.Length];
                Vector2[] coordinates = new Vector2[positions.Length];
                for (int i = 0; i < rows; i++)
                {
                    float s = total * i / along;
                    Vector3 centre, normal;
                    if (s <= Length)
                    {
                        centre = new Vector3(s, radius, 0f);
                        normal = Vector3.up;
                    }
                    else if (s <= Length + Mathf.PI * radius)
                    {
                        float angle = (s - Length) / radius;
                        normal = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                        centre = new Vector3(Length, 0f, 0f) + normal * radius;
                    }
                    else
                    {
                        centre = new Vector3(Length - (s - Length - Mathf.PI * radius), -radius, 0f);
                        normal = Vector3.down;
                    }
                    for (int j = 0; j < columns; j++)
                    {
                        int index = i * columns + j;
                        positions[index] = centre + new Vector3(0f, 0f, Width * ((float)j / across - 0.5f));
                        normals[index] = normal;
                        tangents[index] = new Vector4(0f, 0f, 1f, 1f);
                        coordinates[index] = new Vector2((float)j / across, s / total);
                    }
                }
                List<Vector3Int> triangles = new();
                HashSet<(int, int)> edges = new();
                void Edge(int a, int b) => edges.Add((Mathf.Min(a, b), Mathf.Max(a, b)));
                for (int i = 0; i < along; i++)
                for (int j = 0; j < across; j++)
                {
                    int a = i * columns + j, b = a + 1, c = a + columns, d = c + 1;
                    triangles.Add(new Vector3Int(a, b, d));
                    triangles.Add(new Vector3Int(a, d, c));
                    Edge(a, b); Edge(b, d); Edge(d, a); Edge(d, c); Edge(c, a);
                }
                Geometry = new CpuGeometryData("Fold", positions, normals, tangents, coordinates,
                    triangles.ToArray(), new uint[triangles.Count], edges.Count, 1, 12,
                    new Bounds(new Vector3(Length * 0.5f, 0f, 0f), new Vector3(Length + Gap, Gap * 2f, Width)), false);
            }

            public override CpuGeometryData Geometry { get; }

            /// <summary>Distance along the surface between the facing points at x on either sheet.</summary>
            public static float AroundTheFold(float x) => 2f * (Length - x) + Mathf.PI * Gap * 0.5f;
        }

        private static IEnumerable<TestCaseData> Surfaces()
        {
            yield return new TestCaseData("Icosphere", ParametricGeometryType.Plane).SetName("Weights_Icosphere");
            foreach (ParametricGeometryType type in new[]
                     {
                         ParametricGeometryType.Plane, ParametricGeometryType.Sine, ParametricGeometryType.Saddle,
                         ParametricGeometryType.Twist, ParametricGeometryType.Cylinder, ParametricGeometryType.Torus,
                         ParametricGeometryType.Mobius
                     })
                yield return new TestCaseData(type.ToString(), type).SetName($"Weights_{type}");
        }

        private static ContactTestGeometry Surface(string name, ParametricGeometryType type) =>
            name == "Icosphere"
                ? ContactTestGeometry.Icosphere(16)
                : ContactTestGeometry.Parametric(type, 32, 16);

        /// <summary>On every simulated generator the weights are finite and not negative, and every vertex has an area.</summary>
        [Test, TestCaseSource(nameof(Surfaces))]
        public void WeightsAreFiniteAndNotNegative(string name, ParametricGeometryType type)
        {
            using ContactTestGeometry geometry = Surface(name, type);
            using SurfaceWaveStage stage = new(geometry.Resource, SurfaceWaveSettings.Default);
            float[] weights = ContactTestGeometry.Read<float>(stage.SlotWeights);
            Vector4[] vertices = ContactTestGeometry.Read<Vector4>(stage.VertexWave);
            int slots = geometry.Offsets[geometry.VertexCount];
            for (int slot = 0; slot < slots; slot++)
                Assert.That(float.IsFinite(weights[slot]) && weights[slot] >= 0f, Is.True, $"slot {slot}: {weights[slot]}");
            for (int i = 0; i < geometry.VertexCount; i++)
            {
                Assert.That(vertices[i].y, Is.GreaterThan(0f), $"vertex {i} area");
                Assert.That(float.IsFinite(vertices[i].x), Is.True, $"vertex {i} sum");
            }
            Assert.That(stage.DegenerateFaceCount, Is.Zero);
            Assert.That(stage.StableSpeed(FixedDeltaTime, 1), Is.GreaterThan(0.1f));
        }

        /// <summary>
        /// On a flat grid the operator is the Laplacian: applied to x² + z² it gives 4 at every
        /// interior vertex, and the diagonals of the quads carry no weight (D6).
        /// </summary>
        [Test]
        public void OnAFlatGridTheOperatorGivesTheLaplacianOfAQuadratic()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using SurfaceWaveStage stage = new(geometry.Resource, SurfaceWaveSettings.Default);
            float[] weights = ContactTestGeometry.Read<float>(stage.SlotWeights);
            float Field(int i) => geometry.Rest[i].x * geometry.Rest[i].x + geometry.Rest[i].z * geometry.Rest[i].z;
            int interior = 0;
            for (int i = 0; i < geometry.VertexCount; i++)
            {
                Vector3 p = geometry.Rest[i];
                if (Mathf.Abs(p.x) > 0.9f || Mathf.Abs(p.z) > 0.9f) continue;
                double laplacian = 0;
                for (int slot = geometry.Offsets[i]; slot < geometry.Offsets[i + 1]; slot++)
                {
                    int j = geometry.Neighbours[slot];
                    laplacian += weights[slot] * (Field(j) - Field(i));
                    Vector3 d = geometry.Rest[j] - p;
                    if (Mathf.Abs(d.x) > 1e-4f && Mathf.Abs(d.z) > 1e-4f)
                        Assert.That(weights[slot], Is.LessThan(1e-3f), $"vertex {i}: a diagonal carries weight");
                }
                Assert.That(laplacian, Is.EqualTo(4.0).Within(1e-2), $"vertex {i}");
                interior++;
            }
            Assert.That(interior, Is.GreaterThan(300));
        }

        private static IEnumerable<TestCaseData> SpeedCases()
        {
            yield return new TestCaseData("Icosphere8").SetName("FrontSpeed_Icosphere8");
            yield return new TestCaseData("Icosphere16").SetName("FrontSpeed_Icosphere16");
            yield return new TestCaseData("Icosphere32").SetName("FrontSpeed_Icosphere32");
            yield return new TestCaseData("Plane32").SetName("FrontSpeed_Plane32");
            yield return new TestCaseData("Plane128").SetName("FrontSpeed_Plane128");
            yield return new TestCaseData("Torus").SetName("FrontSpeed_Torus");
        }

        /// <summary>
        /// A strike's front reaches each distance when the speed says, within the 10 % S2 set (its
        /// worst was 7.3 %, the icosphere at frequency 8).
        /// </summary>
        [Test, TestCaseSource(nameof(SpeedCases))]
        public void FrontTravelsAtTheSpeedAsked(string mesh)
        {
            SurfaceWaveSpikeTests spike = new();
            float speed = mesh.StartsWith("Icosphere") ? 1f : 0.5f;
            spike.S2a_FrontSpeed(mesh, speed);
        }

        /// <summary>
        /// On a thin fold a strike on one sheet reaches the point facing it on the other only by
        /// going round: nothing arrives in the time a straight line across the gap would take, or
        /// long after it.
        /// </summary>
        [Test]
        public void OnAFoldTheWaveGoesRoundAndNeverJumpsTheGap()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Build(new FoldGenerator());
            const float speed = 0.5f;
            SurfaceWaveSettings settings = new()
            {
                deformation = new SurfaceWaveLayer(speed, 0f, 0f, 0.002f),
                glow = new SurfaceWaveLayer(speed, 0f, 0f, 0.002f),
                forceGain = 0f,
                subSteps = 2
            };
            using WaveTestRig rig = new(geometry, settings);
            Assert.That(rig.Stage.StableSpeed(FixedDeltaTime, 2), Is.GreaterThan(speed));
            const float x = 0.3f;
            float half = FoldGenerator.Gap * 0.5f;
            int struck = geometry.Nearest(new Vector3(x, half, 0f));
            int facing = geometry.Nearest(new Vector3(x, -half, 0f));
            Assert.That((geometry.Rest[struck] - geometry.Rest[facing]).magnitude, Is.LessThan(0.07f));
            float around = FoldGenerator.AroundTheFold(x);
            rig.Strike(struck, -1f, Color.white, 0.2f);

            float largestEarly = 0f, largest = 0f;
            int steps = Mathf.CeilToInt((around / speed + 0.6f) / FixedDeltaTime);
            for (int step = 0; step < steps; step++)
            {
                rig.Advance();
                Vector4 value = rig.ReadValues()[facing];
                float magnitude = Mathf.Max(Mathf.Abs(value.x), Mathf.Abs(value.y));
                if (rig.Time < 0.6f * around / speed)
                    largestEarly = Mathf.Max(largestEarly, magnitude);
                largest = Mathf.Max(largest, magnitude);
            }
            Assert.That(largest, Is.GreaterThan(0f), "the wave arrives round the fold");
            Assert.That(largestEarly, Is.LessThan(largest * 0.01f),
                $"before {0.6f * around / speed:F2} s the facing point is still ({largestEarly} of {largest})");
        }

        /// <summary>
        /// 10,000 steps at the highest settings allowed stay finite and bounded on every surface
        /// generator: the fastest speed and four sub-steps, no damping, a strike now and then.
        /// </summary>
        [Test, TestCaseSource(nameof(Surfaces))]
        public void TenThousandStepsAtTheHighestSettingsStayBounded(string name, ParametricGeometryType type)
        {
            using ContactTestGeometry geometry = Surface(name, type);
            SurfaceWaveSettings settings = new()
            {
                deformation = new SurfaceWaveLayer(SurfaceWaveSettings.MaximumSpeed, 0f, 0f, 10f),
                glow = new SurfaceWaveLayer(SurfaceWaveSettings.MaximumSpeed, 0f, 0f, 10f),
                forceGain = 10000f,
                subSteps = SurfaceWaveSettings.MaximumSubSteps
            };
            using WaveTestRig rig = new(geometry, settings);
            float largest = 0f;
            for (int chunk = 0; chunk < 10; chunk++)
            {
                rig.Strike((chunk * 37) % geometry.VertexCount, -50f, Color.white, 0.05f);
                rig.Advance(1000);
                Vector4[] values = rig.ReadValues();
                Assert.That(values.All(v => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z) && float.IsFinite(v.w)),
                    Is.True, $"finite after {(chunk + 1) * 1000} steps");
                largest = Mathf.Max(largest, values.Max(v => Mathf.Abs(v.x)));
            }
            SurfaceWaveStatus status = rig.Stage.ReadStatus();
            Assert.That(status.InvalidValueCount, Is.Zero);
            Assert.That(status.LoweredSpeedCount, Is.GreaterThan(0u), "the asked speed is beyond the stable one");
            Assert.That(status.StepCount, Is.EqualTo(10000u));
            Assert.That(largest, Is.LessThan(1e7f));
        }

        /// <summary>A simulation with the wave as a stage: the solver and the wave stepped together.</summary>
        internal sealed class SolverWithWave : IDisposable
        {
            public readonly NeighbourSimulation Simulation;
            public readonly SurfaceWaveStage Wave;

            public SolverWithWave(ContactTestGeometry geometry, SurfaceWaveSettings settings, bool addStage = true)
            {
                Simulation = new NeighbourSimulation(geometry.Resource);
                Wave = new SurfaceWaveStage(geometry.Resource, settings);
                if (addStage) Simulation.AddStage(Wave);
            }

            public Vector3[] Positions(ContactTestGeometry geometry) =>
                ContactTestGeometry.Read<Vector3>(geometry.Resource.Live.Simulation.Position(Simulation.ReadIndex));

            public void Dispose()
            {
                Wave.Dispose();
                Simulation.Dispose();
            }
        }

        /// <summary>A struck membrane dips inward where it is struck, then returns to rest.</summary>
        [Test]
        public void AStruckMembraneDipsInwardAndReturnsToRest()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using SolverWithWave rig = new(geometry, SurfaceWaveSettings.Default);
            int struck = geometry.Nearest(Vector3.up);
            rig.Wave.Strike(struck, -0.05f, Color.white, 0.2f, rig.Simulation.StepSequence);
            float deepest = 0f;
            for (int step = 0; step < 30; step++)
            {
                rig.Simulation.RecordFixedSteps(1, SimulationParameters.Nominal);
                Vector3[] positions = rig.Positions(geometry);
                float inward = -Vector3.Dot(positions[struck] - geometry.Rest[struck], geometry.Normals[struck]);
                deepest = Mathf.Max(deepest, inward);
            }
            Assert.That(deepest, Is.GreaterThan(1e-3f), "the struck vertex moves inward");
            rig.Simulation.RecordFixedSteps(600, SimulationParameters.Nominal);
            Vector3[] settled = rig.Positions(geometry);
            float largest = settled.Select((p, i) => (p - geometry.Rest[i]).magnitude).Max();
            Assert.That(largest, Is.LessThan(deepest * 0.05f), "back at rest after ten seconds");
            Assert.That(rig.Wave.ReadStatus().InvalidValueCount, Is.Zero);
            Assert.That(SimulationDiagnostics.ReadStatus(geometry.Resource).InvalidValueCount, Is.Zero);
        }

        /// <summary>With zero force gain the solver's output is the same as with no wave, bit for bit.</summary>
        [Test]
        public void WithZeroForceGainTheSolverIsUnchangedBitForBit()
        {
            Vector3[] Run(bool withWave)
            {
                using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(8);
                SurfaceWaveSettings settings = SurfaceWaveSettings.Default;
                settings.forceGain = 0f;
                using SolverWithWave rig = new(geometry, settings, withWave);
                rig.Simulation.ApplyImpulse(5, Vector3.up, 2f);
                rig.Wave.Strike(5, -1f, Color.white, 0.2f, rig.Simulation.StepSequence);
                rig.Simulation.RecordFixedSteps(120, SimulationParameters.Nominal);
                return rig.Positions(geometry);
            }
            Vector3[] without = Run(false), with = Run(true);
            for (int i = 0; i < without.Length; i++)
                Assert.That(BitConverter.SingleToInt32Bits(with[i].x) == BitConverter.SingleToInt32Bits(without[i].x) &&
                            BitConverter.SingleToInt32Bits(with[i].y) == BitConverter.SingleToInt32Bits(without[i].y) &&
                            BitConverter.SingleToInt32Bits(with[i].z) == BitConverter.SingleToInt32Bits(without[i].z),
                    Is.True, $"vertex {i}");
        }

        /// <summary>Reset zeroes the wave and every buffer is released with the stage.</summary>
        [Test]
        public void ResetZeroesTheWaveAndDisposalReleasesEveryBuffer()
        {
            int before = GpuBufferRegistry.Count;
            using (ContactTestGeometry geometry = ContactTestGeometry.Icosphere(8))
            {
                using SolverWithWave rig = new(geometry, SurfaceWaveSettings.Default);
                rig.Wave.Strike(3, -1f, Color.white, 0.1f, rig.Simulation.StepSequence);
                rig.Simulation.RecordFixedSteps(20, SimulationParameters.Nominal);
                Assert.That(ContactTestGeometry.Read<Vector4>(rig.Wave.Values).Any(v => v != Vector4.zero), Is.True);
                rig.Simulation.Reset();
                Assert.That(ContactTestGeometry.Read<Vector4>(rig.Wave.Values).All(v => v == Vector4.zero), Is.True);
                Assert.That(ContactTestGeometry.Read<Vector3>(rig.Wave.Force).All(v => v == Vector3.zero), Is.True);
                rig.Simulation.RecordFixedSteps(20, SimulationParameters.Nominal);
                Assert.That(ContactTestGeometry.Read<Vector4>(rig.Wave.Values).All(v => v == Vector4.zero), Is.True,
                    "a strike made before the reset does not come back");
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(before));
        }
    }
}
