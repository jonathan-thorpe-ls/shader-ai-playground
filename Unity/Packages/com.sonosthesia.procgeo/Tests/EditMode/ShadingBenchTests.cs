using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Reactive Geometry Phase 9 M1 (plan §5.1): the measures of the shading bench on known
    /// fields, the welding of the generated meshes, and the diagnosis of the jagged ripples
    /// (explicit, category <see cref="Category"/>), which writes its tables to
    /// <c>Temp/ProcGeoShading/diagnosis.md</c>.
    /// </summary>
    public sealed class ShadingBenchTests
    {
        public const string Category = "ProcGeoShading";
        private const string Folder = "Temp/ProcGeoShading";
        private static readonly int[] ReadingSteps = { 5, 15, 30, 60 };
        /// <summary>The glow intensity of the Phase 8 membranes' material.</summary>
        private const float GlowIntensity = 3f;

        // ------------------------------------------------------------------ the measures

        [Test]
        public void Roughness_IsZeroForAConstant_HighForACheckerboard_LowForASmoothBump()
        {
            using ContactTestGeometry plane = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 32, 32);
            float[] areas = ShadingMeasures.VertexAreas(plane.Rest, plane.Indices);
            float[] constant = Enumerable.Repeat(0.7f, plane.VertexCount).ToArray();
            Assert.That(ShadingMeasures.Roughness(constant, areas, plane.Offsets, plane.Neighbours), Is.EqualTo(0f).Within(1e-6f));

            // A checkerboard by grid parity: every vertex differs from most of its neighbours.
            float[] checker = new float[plane.VertexCount];
            for (int i = 0; i < checker.Length; i++)
                checker[i] = (Mathf.RoundToInt(plane.Rest[i].x * 1000f) + Mathf.RoundToInt(plane.Rest[i].z * 1000f)) % 2 == 0 ? 1f : -1f;
            int side = Mathf.RoundToInt(Mathf.Sqrt(plane.VertexCount));
            for (int i = 0; i < checker.Length; i++)
                checker[i] = ((i % side) + (i / side)) % 2 == 0 ? 1f : -1f;
            float rough = ShadingMeasures.Roughness(checker, areas, plane.Offsets, plane.Neighbours);
            Assert.That(rough, Is.GreaterThan(0.5f), "A checkerboard is rough.");

            // A smooth bump, several edges wide, is far smoother, and smoother on a finer mesh.
            float Bump(ContactTestGeometry g, out float r)
            {
                float[] a = ShadingMeasures.VertexAreas(g.Rest, g.Indices);
                Bounds bounds = new(g.Rest[0], Vector3.zero);
                foreach (Vector3 p in g.Rest) bounds.Encapsulate(p);
                float width = 0.15f * bounds.size.x;
                float[] f = g.Rest.Select(p => Mathf.Exp(-(p - bounds.center).sqrMagnitude / (width * width))).ToArray();
                r = ShadingMeasures.Roughness(f, a, g.Offsets, g.Neighbours);
                return r;
            }
            Bump(plane, out float coarse);
            using ContactTestGeometry fine = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 64, 64);
            Bump(fine, out float finer);
            TestContext.WriteLine($"checkerboard {rough:F3}, bump {coarse:F4} at 32, {finer:F4} at 64");
            Assert.That(coarse, Is.LessThan(0.1f));
            Assert.That(finer, Is.LessThan(coarse * 0.5f), "A smooth field is smoother on a finer mesh.");
        }

        [Test]
        public void GeometricSphere_HoldsTheVerticesOfACoarserOne()
        {
            using ContactTestGeometry coarse = ContactTestGeometry.Icosphere(16);
            using ContactTestGeometry fine = ContactTestGeometry.Icosphere(64);
            int[] match = ShadingMeasures.Match(coarse.Rest, fine.Rest);
            float worst = 0f;
            for (int i = 0; i < match.Length; i++)
                worst = Mathf.Max(worst, (coarse.Rest[i] - fine.Rest[match[i]]).magnitude);
            TestContext.WriteLine($"largest distance from a vertex of frequency 16 to one of 64: {worst:E2}");
            Assert.That(worst, Is.LessThan(1e-4f));
        }

        // ------------------------------------------------------------------ welding

        private static IEnumerable<TestCaseData> WeldedSurfaces()
        {
            yield return new TestCaseData("Icosphere 16", 0, ParametricGeometryType.Plane, 0, 0);
            foreach (ParametricGeometryType type in new[]
                     {
                         ParametricGeometryType.Plane, ParametricGeometryType.Sine, ParametricGeometryType.Saddle,
                         ParametricGeometryType.Twist, ParametricGeometryType.Cylinder, ParametricGeometryType.Torus,
                         ParametricGeometryType.Mobius
                     })
                yield return new TestCaseData(type.ToString(), 1, type, 32, 16);
        }

        /// <summary>
        /// The owner's candidate "welded vertices" (plan §5.1): every generated surface shares
        /// its vertices, so no two vertices sit at one place and the lighting cannot break at an
        /// edge for want of a shared normal.
        /// </summary>
        [TestCaseSource(nameof(WeldedSurfaces))]
        public void GeneratedSurface_SharesItsVertices(string name, int kind, ParametricGeometryType type, int u, int v)
        {
            using ContactTestGeometry geometry = kind == 0
                ? ContactTestGeometry.Icosphere(16)
                : ContactTestGeometry.Parametric(type, u, v);
            Dictionary<Vector3Int, int> seen = new();
            List<string> duplicates = new();
            for (int i = 0; i < geometry.VertexCount; i++)
            {
                Vector3 p = geometry.Rest[i];
                Vector3Int key = new(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
                if (seen.TryGetValue(key, out int other))
                    duplicates.Add($"{other} and {i} at {p}");
                else
                    seen.Add(key, i);
            }
            int flipped = FlippedNeighbourNormals(geometry);
            TestContext.WriteLine($"{name}: {geometry.VertexCount} vertices, {duplicates.Count} sharing a position, " +
                $"{flipped} neighbour pairs whose rest normals point apart");
            Assert.That(duplicates, Is.Empty, $"{name}: vertices at one place.");
            if (type != ParametricGeometryType.Mobius || kind == 0)
                Assert.That(flipped, Is.Zero, $"{name}: neighbours whose normals point apart.");
        }

        /// <summary>Pairs of neighbours whose rest normals point more than 90 degrees apart (the Möbius join, C12).</summary>
        private static int FlippedNeighbourNormals(ContactTestGeometry geometry)
        {
            int count = 0;
            for (int i = 0; i < geometry.VertexCount; i++)
            for (int slot = geometry.Offsets[i]; slot < geometry.Offsets[i + 1]; slot++)
            {
                int j = geometry.Neighbours[slot];
                if (j > i && Vector3.Dot(geometry.Normals[i], geometry.Normals[j]) < 0f) count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ the diagnosis

        /// <summary>What an experiment changes (plan §5.1).</summary>
        internal struct Variant
        {
            public string Name;
            /// <summary>C2: spread over the footprint on the graph.</summary>
            public bool Spread;
            /// <summary>C3: the impulse times this (a tenth: no limit reached).</summary>
            public float ImpulseScale;
            /// <summary>C8: the deformation layer at the glow's speed, so the glow's floor is on its own speed.</summary>
            public bool GlowFloorOwnSpeed;
            /// <summary>Wave sub-steps; 0 for the scenes' two. The finest meshes take four, or their wave runs slower.</summary>
            public int SubSteps;
            /// <summary>R2: rings of the graph a strike spreads over (the wave's setting).</summary>
            public int FootprintRings;
            /// <summary>R4: the wave's bending stiffness.</summary>
            public float Bending;

            public static Variant Baseline => new() { Name = "baseline", ImpulseScale = 1f };
        }

        internal sealed class Reading
        {
            public int Step;
            public float RDisplacement, RLayer, RGlow, RGlowRaw, RNormalArea, RNormalAngle;
            public float Clipped, PeakGlow, PeakDisplacement, NegativeShare, Anisotropy;
            /// <summary>Area-weighted totals of the deformation layer and the red glow layer.</summary>
            public float LayerTotal, GlowTotal;
            public int Knee;
            public float[] Displacement, Glow, Layer;
        }

        internal sealed class Run
        {
            public string Surface;
            public BenchStrike Strike;
            public Variant Variant;
            public Reading[] Readings;
            public SimulationStatus Solver;
            public SurfaceWaveStatus Wave;
            public uint ClampedWeights;
            public Vector3[] Rest;
            public int Vertex;
        }

        private static SurfaceWaveSettings SceneWave
        {
            get
            {
                SurfaceWaveSettings wave = SurfaceWaveSettings.Default;
                wave.subSteps = 2;
                return wave;
            }
        }

        /// <summary>The vertex the bench strikes: nearest a fixed direction or point of the surface.</summary>
        internal static int StrikeVertex(ContactTestGeometry geometry, string surface)
        {
            Bounds bounds = new(geometry.Rest[0], Vector3.zero);
            foreach (Vector3 p in geometry.Rest) bounds.Encapsulate(p);
            if (surface.StartsWith("plane", StringComparison.Ordinal))
                return geometry.Nearest(bounds.center + Vector3.Scale(bounds.size, new Vector3(0.08f, 0f, 0.06f)));
            Vector3 direction = surface.StartsWith("torus", StringComparison.Ordinal)
                ? new Vector3(0.8f, 0.5f, 0.33f).normalized
                : new Vector3(0.36f, 0.8f, 0.48f).normalized;
            int best = 0;
            float bestDot = float.MinValue;
            for (int i = 0; i < geometry.VertexCount; i++)
            {
                float d = Vector3.Dot(geometry.Rest[i] - bounds.center, direction);
                if (d > bestDot) { bestDot = d; best = i; }
            }
            return best;
        }

        internal static Run Measure(ContactTestGeometry geometry, string surface, BenchStrike strike, Variant variant)
        {
            SurfaceWaveSettings waveSettings = SceneWave;
            if (variant.GlowFloorOwnSpeed)
                waveSettings.deformation.speed = waveSettings.glow.speed;
            if (variant.SubSteps > 0)
                waveSettings.subSteps = variant.SubSteps;
            waveSettings.footprintRings = variant.FootprintRings;
            waveSettings.bending = variant.Bending;
            using ShadingBench bench = new(geometry, waveSettings);
            ContactSurfaceSettings surfaceSettings = ContactSurfaceSettings.Default;
            int vertex = StrikeVertex(geometry, surface);
            // Contact time is drawn from the deformation layer's speed (Contact.compute), the scene's.
            float speed = SceneWave.deformation.speed;
            bench.Strike(variant.Spread
                ? strike.Spread(bench, vertex, surfaceSettings, speed, variant.ImpulseScale)
                : strike.AtVertex(vertex, surfaceSettings, speed, variant.ImpulseScale));
            List<Reading> readings = new();
            int done = 0;
            foreach (int step in ReadingSteps)
            {
                bench.Run(step - done);
                done = step;
                readings.Add(Read(bench, step, vertex));
            }
            return new Run
            {
                Surface = surface, Strike = strike, Variant = variant, Readings = readings.ToArray(),
                Solver = SimulationDiagnostics.ReadStatus(geometry.Resource), Wave = bench.Wave.ReadStatus(),
                ClampedWeights = bench.Wave.ClampedWeightCount, Rest = geometry.Rest, Vertex = vertex
            };
        }

        private static Reading Read(ShadingBench bench, int step, int vertex)
        {
            ContactTestGeometry g = bench.Geometry;
            Vector3[] positions = bench.Positions();
            Vector4[] wave = bench.WaveValues();
            int n = g.VertexCount;
            float[] displacement = new float[n], layer = new float[n], glow = new float[n], glowRaw = new float[n];
            Vector3[] normalArea = ShadingMeasures.AreaNormals(positions, g.Indices);
            Vector3[] normalAngle = ShadingMeasures.AngleNormals(positions, g.Indices);
            Vector3[] restArea = ShadingMeasures.AreaNormals(g.Rest, g.Indices);
            Vector3[] restAngle = ShadingMeasures.AngleNormals(g.Rest, g.Indices);
            Vector3[] deviationArea = new Vector3[n], deviationAngle = new Vector3[n];
            int knee = 0, negative = 0;
            double negativeEnergy = 0, energy = 0, layerTotal = 0, glowTotal = 0;
            for (int i = 0; i < n; i++)
            {
                displacement[i] = Vector3.Dot(positions[i] - g.Rest[i], g.Normals[i]);
                if (-displacement[i] > 0.5f * SimulationParameters.Nominal.maximumInwardDisplacement) knee++;
                layer[i] = wave[i].x;
                glowRaw[i] = wave[i].y;
                glow[i] = Mathf.Max(0f, wave[i].y);
                energy += (double)wave[i].y * wave[i].y;
                if (wave[i].y < 0f) { negative++; negativeEnergy += (double)wave[i].y * wave[i].y; }
                layerTotal += (double)bench.Areas[i] * wave[i].x;
                glowTotal += (double)bench.Areas[i] * wave[i].y;
                deviationArea[i] = normalArea[i] - restArea[i];
                deviationAngle[i] = normalAngle[i] - restAngle[i];
            }
            float[] areas = bench.Areas;
            return new Reading
            {
                Step = step,
                RDisplacement = ShadingMeasures.Roughness(displacement, areas, g.Offsets, g.Neighbours),
                RLayer = ShadingMeasures.Roughness(layer, areas, g.Offsets, g.Neighbours),
                RGlow = ShadingMeasures.Roughness(glow, areas, g.Offsets, g.Neighbours),
                RGlowRaw = ShadingMeasures.Roughness(glowRaw, areas, g.Offsets, g.Neighbours),
                RNormalArea = ShadingMeasures.Roughness(deviationArea, areas, g.Offsets, g.Neighbours),
                RNormalAngle = ShadingMeasures.Roughness(deviationAngle, areas, g.Offsets, g.Neighbours),
                Clipped = ShadingMeasures.ClippedShare(glow, GlowIntensity),
                PeakGlow = ShadingMeasures.Peak(glow),
                PeakDisplacement = ShadingMeasures.Peak(displacement),
                NegativeShare = energy > 0 ? (float)(negativeEnergy / energy) : 0f,
                Anisotropy = ShadingMeasures.Anisotropy(glow, g.Rest, g.Rest[vertex], g.Normals[vertex]),
                Knee = knee,
                LayerTotal = (float)layerTotal, GlowTotal = (float)glowTotal,
                Displacement = displacement, Glow = glow, Layer = layer
            };
        }

        private static string F(float value) => value.ToString(value != 0f && Mathf.Abs(value) < 0.01f ? "0.0000" : "0.000", CultureInfo.InvariantCulture);

        /// <summary>
        /// The remedies of M5 (plan §5.2), each configuration on the scenes' meshes against the
        /// D3 target: roughness within twice that of the baseline strike on the finest mesh of the
        /// family (four sub-steps). Mean over steps 15 and 30 and the three spheres. Also the
        /// resolution error against that finest strike, the totals against the baseline (a footprint
        /// keeps them) and the clipped share. Written to <c>Temp/ProcGeoShading/remedies.md</c>.
        /// Explicit: about a minute per configuration.
        /// </summary>
        [Test, Explicit, Category(Category)]
        public void Remedies_MeasureEachAgainstTheTarget()
        {
            var families = new (string Scene, Func<ContactTestGeometry> MakeScene, string Finest, Func<ContactTestGeometry> MakeFinest)[]
            {
                ("icosphere 16", () => ContactTestGeometry.Icosphere(16), "icosphere 64", () => ContactTestGeometry.Icosphere(64)),
                ("plane 32", () => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 32, 32),
                    "plane 128", () => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 128, 128)),
                ("torus 72x24", () => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 72, 24),
                    "torus 288x96", () => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 288, 96)),
            };
            Variant[] configurations = Remedies;

            StringBuilder report = new();
            report.AppendLine($"# Phase 9 M5, remedies ({DateTime.Now:yyyy-MM-dd HH:mm})");
            report.AppendLine();
            report.AppendLine($"Conditions: {PerformanceProbe.Conditions}. As the diagnosis (§9.1 of the plan). R/T is the roughness over the " +
                "target, twice the baseline's on the finest mesh: 1 or less meets it. Error: the resolution error against the finest " +
                "baseline at shared vertices, relative to its peak. Totals: the area-weighted deformation and red glow layers over the " +
                "baseline's, at step 5. Clipped: the share of lit vertices with a channel over 1 at intensity 3.");
            report.AppendLine();
            report.AppendLine("| Surface | Configuration | R(d) | R/T d | R(g) | R/T g | R(n) | R/T n | error d | error g | totals u, g | clipped | peak g |");
            report.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (var family in families)
            {
                Dictionary<string, Run> fine = new();
                Vector3[] fineRest;
                using (ContactTestGeometry geometry = family.MakeFinest())
                {
                    foreach (BenchStrike strike in BenchStrike.All)
                    {
                        Variant variant = Variant.Baseline;
                        variant.SubSteps = SurfaceWaveSettings.MaximumSubSteps;
                        fine[strike.Name] = Measure(geometry, family.Finest, strike, variant);
                    }
                    fineRest = geometry.Rest;
                }
                using ContactTestGeometry scene = family.MakeScene();
                int[] match = ShadingMeasures.Match(scene.Rest, fineRest);
                Dictionary<string, Run> baseline = new();
                foreach (Variant configuration in configurations)
                {
                    Dictionary<string, Run> runs = new();
                    foreach (BenchStrike strike in BenchStrike.All)
                        runs[strike.Name] = Measure(scene, family.Scene, strike, configuration);
                    if (configuration.Name == Variant.Baseline.Name) baseline = runs;
                    float Mean(Dictionary<string, Run> set, Func<Reading, float> f) =>
                        BenchStrike.All.Average(s => new[] { 1, 2 }.Average(k => f(set[s.Name].Readings[k])));
                    float Error(Func<Reading, float[]> field) => BenchStrike.All.Average(s => new[] { 1, 2 }.Average(k =>
                        ShadingMeasures.ResolutionError(field(runs[s.Name].Readings[k]), scene.Rest,
                            field(fine[s.Name].Readings[k]), fineRest, match, out _)));
                    float Total(Func<Reading, float> f) => baseline.Count == 0 ? 1f : BenchStrike.All.Average(s =>
                        f(runs[s.Name].Readings[0]) / Mathf.Max(Mathf.Abs(f(baseline[s.Name].Readings[0])), 1e-9f) *
                        Mathf.Sign(f(baseline[s.Name].Readings[0])));
                    string Ratio(Func<Reading, float> f) => F(Mean(runs, f) / Mathf.Max(2f * Mean(fine, f), 1e-6f));
                    report.AppendLine($"| {family.Scene} | {configuration.Name} | {F(Mean(runs, r => r.RDisplacement))} | {Ratio(r => r.RDisplacement)} | " +
                        $"{F(Mean(runs, r => r.RGlow))} | {Ratio(r => r.RGlow)} | {F(Mean(runs, r => r.RNormalArea))} | {Ratio(r => r.RNormalArea)} | " +
                        $"{F(Error(r => r.Displacement))} | {F(Error(r => r.Glow))} | {F(Total(r => r.LayerTotal))}, {F(Total(r => r.GlowTotal))} | " +
                        $"{F(Mean(runs, r => r.Clipped))} | {F(Mean(runs, r => r.PeakGlow))} |");
                }
            }
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, "remedies.md");
            File.WriteAllText(path, report.ToString());
            TestContext.WriteLine(report.ToString());
        }

        /// <summary>The configurations M5 measures, the baseline first.</summary>
        private static Variant[] Remedies => new[]
        {
            Variant.Baseline,
            new Variant { Name = "R2 rings 3", ImpulseScale = 1f, FootprintRings = 3 },
            new Variant { Name = "R2 3, R4 0.3", ImpulseScale = 1f, FootprintRings = 3, Bending = 0.3f },
            new Variant { Name = "R2 4, R4 0.3", ImpulseScale = 1f, FootprintRings = 4, Bending = 0.3f },
            new Variant { Name = "R2 4, R4 1", ImpulseScale = 1f, FootprintRings = 4, Bending = 1f },
            new Variant { Name = "R2 6, R4 0.3", ImpulseScale = 1f, FootprintRings = 6, Bending = 0.3f },
            new Variant { Name = "R2 6, R4 1", ImpulseScale = 1f, FootprintRings = 6, Bending = 1f },
            new Variant { Name = "R2 6, R4 3", ImpulseScale = 1f, FootprintRings = 6, Bending = 3f },
        };

        /// <summary>
        /// D4: a remedy's default gives the old bits. Writes a hash of the bench's positions and
        /// wave values after each sphere's strike, with the scenes' wave settings and the defaults
        /// of everything else, to <c>Temp/ProcGeoShading/bits.txt</c>; run before and after a
        /// change to a kernel and compare. Explicit.
        /// </summary>
        [Test, Explicit, Category(Category)]
        public void DefaultBits_WritesTheirHash()
        {
            StringBuilder report = new();
            foreach ((string name, Func<ContactTestGeometry> make) in new (string, Func<ContactTestGeometry>)[]
            {
                ("icosphere 16", () => ContactTestGeometry.Icosphere(16)),
                ("torus 72x24", () => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 72, 24)),
            })
            {
                using ContactTestGeometry geometry = make();
                foreach (BenchStrike strike in BenchStrike.All)
                {
                    using ShadingBench bench = new(geometry, SceneWave);
                    int vertex = StrikeVertex(geometry, name);
                    bench.Strike(strike.AtVertex(vertex, ContactSurfaceSettings.Default, SceneWave.deformation.speed, 1f));
                    bench.Run(30);
                    ulong hash = 14695981039346656037UL;
                    void Mix(float value)
                    {
                        hash ^= (uint)BitConverter.SingleToInt32Bits(value);
                        hash *= 1099511628211UL;
                    }
                    foreach (Vector3 p in bench.Positions()) { Mix(p.x); Mix(p.y); Mix(p.z); }
                    foreach (Vector4 w in bench.WaveValues()) { Mix(w.x); Mix(w.y); Mix(w.z); Mix(w.w); }
                    report.AppendLine($"{name} | {strike.Name} | {hash:X16}");
                }
            }
            System.IO.Directory.CreateDirectory("Temp/ProcGeoShading");
            System.IO.File.WriteAllText("Temp/ProcGeoShading/bits.txt", report.ToString());
            TestContext.WriteLine(report.ToString());
        }

        /// <summary>
        /// The diagnosis of M1: every experiment of §5.1 that the bench can run, its tables
        /// written to <c>Temp/ProcGeoShading/diagnosis.md</c>. Explicit: about a minute.
        /// </summary>
        [Test, Explicit, Category(Category)]
        public void Diagnosis_WritesTheShareOfEachCandidate()
        {
            StringBuilder report = new();
            report.AppendLine($"# Phase 9 M1, shading diagnosis ({DateTime.Now:yyyy-MM-dd HH:mm})");
            report.AppendLine();
            report.AppendLine($"Conditions: {PerformanceProbe.Conditions}. Nominal preset, wave as the Phase 8 scenes " +
                "(defaults, two sub-steps, force gain 60), contact surface defaults (strike gain 0.05, contact scale 3, " +
                "glow gain 20, limit 4), sphere mass 1 at 2 m/s, glow white, material intensity 3. " +
                "Roughness of the displacement along the rest normal (d), the deformation layer (u), the glow channel " +
                "max(0, glow) (g), the raw glow layer (g raw), the normal's change from rest, area weights as the publish " +
                "kernel (n) and angle weights (n∠).");
            report.AppendLine();

            var icospheres = new (string Name, Func<ContactTestGeometry> Make)[]
            {
                ("icosphere 16", () => ContactTestGeometry.Icosphere(16)),
                ("icosphere 32", () => ContactTestGeometry.Icosphere(32)),
                ("icosphere 64", () => ContactTestGeometry.Icosphere(64)),
            };
            var planes = new (string Name, Func<ContactTestGeometry> Make)[]
            {
                ("plane 32", () => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 32, 32)),
                ("plane 64", () => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 64, 64)),
                ("plane 128", () => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 128, 128)),
            };
            var tori = new (string Name, Func<ContactTestGeometry> Make)[]
            {
                ("torus 72x24", () => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 72, 24)),
                ("torus 144x48", () => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 144, 48)),
                ("torus 288x96", () => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 288, 96)),
            };

            Variant baseline = Variant.Baseline;
            Variant spread = new() { Name = "C2 spread", Spread = true, ImpulseScale = 1f };
            Variant gentle = new() { Name = "C3 tenth", ImpulseScale = 0.1f };
            Variant ownFloor = new() { Name = "C8 own floor", ImpulseScale = 1f, GlowFloorOwnSpeed = true };
            Variant all = new() { Name = "all removed", Spread = true, ImpulseScale = 0.1f, GlowFloorOwnSpeed = true };

            Dictionary<string, Run> runs = new();
            foreach (var family in new[] { icospheres, planes, tori })
            {
                Vector3[] fineRest = null;
                Dictionary<string, Run> fineRuns = new();
                // Finest first, so the coarse runs can be compared with it.
                foreach ((string name, Func<ContactTestGeometry> make) in family.Reverse())
                {
                    using ContactTestGeometry geometry = make();
                    bool finest = name == family[^1].Name;
                    foreach (BenchStrike strike in BenchStrike.All)
                    {
                        foreach (Variant each in new[] { baseline, spread, gentle, ownFloor, all })
                        {
                            Variant variant = each;
                            variant.SubSteps = finest ? SurfaceWaveSettings.MaximumSubSteps : 0;
                            Run run = Measure(geometry, name, strike, variant);
                            runs[$"{name}|{strike.Name}|{variant.Name}"] = run;
                        }
                    }
                    if (fineRest == null) fineRest = geometry.Rest;
                }
            }

            // ---- Baseline per surface
            report.AppendLine("The finest mesh of each family runs the wave at four sub-steps (the scenes' meshes at two), so that its " +
                "wave is not slowed for stability and it is a fair reference. Every variant is compared with the same variant on the finest mesh.");
            report.AppendLine();
            report.AppendLine("## Baseline (step after the strike: 5 / 15 / 30 / 60)");
            report.AppendLine();
            report.AppendLine("| Surface | Sphere | d | u | g | g raw | n | n∠ | clipped | peak g | peak d | anisotropy |");
            report.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (Run run in runs.Values.Where(r => r.Variant.Name == baseline.Name))
            {
                string Cells(Func<Reading, float> f) => string.Join(" / ", run.Readings.Select(r => F(f(r))));
                report.AppendLine($"| {run.Surface} | {run.Strike.Name} | {Cells(r => r.RDisplacement)} | {Cells(r => r.RLayer)} | " +
                    $"{Cells(r => r.RGlow)} | {Cells(r => r.RGlowRaw)} | {Cells(r => r.RNormalArea)} | {Cells(r => r.RNormalAngle)} | " +
                    $"{Cells(r => r.Clipped)} | {Cells(r => r.PeakGlow)} | {Cells(r => r.PeakDisplacement)} | {Cells(r => r.Anisotropy)} |");
            }
            report.AppendLine();

            // ---- C1: resolution error against the finest of each family
            report.AppendLine("## C1, resolution: the error against the finest mesh of the family (steps 15 / 30), and the roughness ratio to it");
            report.AppendLine();
            report.AppendLine("| Surface | Sphere | error d | error g | error u | R(d) / fine | R(g) / fine | R(n) / fine |");
            report.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (var family in new[] { icospheres, planes, tori })
            {
                string fineName = family[^1].Name;
                foreach ((string name, _) in family.Take(family.Length - 1))
                foreach (BenchStrike strike in BenchStrike.All)
                {
                    Run coarse = runs[$"{name}|{strike.Name}|baseline"];
                    Run fine = runs[$"{fineName}|{strike.Name}|baseline"];
                    int[] match = ShadingMeasures.Match(coarse.Rest, fine.Rest);
                    string Error(Func<Reading, float[]> field) => string.Join(" / ", new[] { 1, 2 }.Select(k =>
                        F(ShadingMeasures.ResolutionError(field(coarse.Readings[k]), coarse.Rest, field(fine.Readings[k]), fine.Rest, match, out _))));
                    string Ratio(Func<Reading, float> f) => string.Join(" / ", new[] { 1, 2 }.Select(k =>
                        F(f(coarse.Readings[k]) / Mathf.Max(f(fine.Readings[k]), 1e-6f))));
                    report.AppendLine($"| {name} | {strike.Name} | {Error(r => r.Displacement)} | {Error(r => r.Glow)} | {Error(r => r.Layer)} | " +
                        $"{Ratio(r => r.RDisplacement)} | {Ratio(r => r.RGlow)} | {Ratio(r => r.RNormalArea)} |");
                }
            }
            report.AppendLine();

            // ---- Candidates on the coarsest of each family
            report.AppendLine("## Candidates on the scenes' meshes (steps 5 / 15 / 30 / 60)");
            report.AppendLine();
            report.AppendLine("| Surface | Sphere | Variant | d | u | g | g raw | n | n∠ | clipped | knee | solver clamps (speed, displacement) | lowered speeds |");
            report.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (Run run in runs.Values.Where(r => r.Surface == icospheres[0].Name || r.Surface == planes[0].Name || r.Surface == tori[0].Name))
            {
                string Cells(Func<Reading, float> f) => string.Join(" / ", run.Readings.Select(r => F(f(r))));
                report.AppendLine($"| {run.Surface} | {run.Strike.Name} | {run.Variant.Name} | {Cells(r => r.RDisplacement)} | {Cells(r => r.RLayer)} | " +
                    $"{Cells(r => r.RGlow)} | {Cells(r => r.RGlowRaw)} | {Cells(r => r.RNormalArea)} | {Cells(r => r.RNormalAngle)} | " +
                    $"{Cells(r => r.Clipped)} | {string.Join(" / ", run.Readings.Select(r => r.Knee))} | " +
                    $"{run.Solver.ClampedVelocityCount}, {run.Solver.ClampedDisplacementCount} | {run.Wave.LoweredSpeedCount} |");
            }
            report.AppendLine();

            // ---- Shares: how much of the excess over the fine mesh each candidate removes
            report.AppendLine("## Shares (reading at step 15 and 30, mean over the three spheres)");
            report.AppendLine();
            report.AppendLine("The target (D3) is a roughness within twice that of the same strike on the finest mesh. The distance to it is " +
                "R(scene's mesh) − 2 R(finest), at the baseline. A candidate's share is the part of that distance its experiment takes " +
                "away on the scene's mesh: (R(baseline) − R(experiment)) / distance. C5 and C7 are read from the same runs (angle " +
                "normals; the raw glow instead of max(0, glow)). 'all' removes C2, C3, C5, C7 and C8 together; what it leaves is C1's. " +
                "A negative share: the experiment made the field rougher.");
            report.AppendLine();
            report.AppendLine("| Surface | Field | R scene | R finest | distance | C2 | C3 | C5 | C7 | C8 | all | left (C1) |");
            report.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (var family in new[] { icospheres, planes, tori })
            {
                string coarseName = family[0].Name, fineName = family[^1].Name;
                foreach ((string field, Func<Reading, float> measure, Func<Reading, float> c5, Func<Reading, float> c7) in new (string, Func<Reading, float>, Func<Reading, float>, Func<Reading, float>)[]
                         {
                             ("d", r => r.RDisplacement, r => r.RDisplacement, r => r.RDisplacement),
                             ("g", r => r.RGlow, r => r.RGlow, r => r.RGlowRaw),
                             ("n", r => r.RNormalArea, r => r.RNormalAngle, r => r.RNormalArea),
                         })
                {
                    float Mean(string surface, string variant, Func<Reading, float> f) => BenchStrike.All.Average(s =>
                        new[] { 1, 2 }.Average(k => f(runs[$"{surface}|{s.Name}|{variant}"].Readings[k])));
                    float scene = Mean(coarseName, "baseline", measure);
                    float fine = Mean(fineName, "baseline", measure);
                    float distance = scene - 2f * fine;
                    string Share(float value) => distance > 1e-4f ? $"{(scene - value) / distance * 100f:F0} %" : "met";
                    float allValue = Mean(coarseName, all.Name, field == "n" ? c5 : field == "g" ? c7 : measure);
                    report.AppendLine($"| {coarseName} | {field} | {F(scene)} | {F(fine)} | {F(distance)} | " +
                        $"{Share(Mean(coarseName, spread.Name, measure))} | {Share(Mean(coarseName, gentle.Name, measure))} | " +
                        $"{Share(Mean(coarseName, "baseline", c5))} | {Share(Mean(coarseName, "baseline", c7))} | " +
                        $"{Share(Mean(coarseName, ownFloor.Name, measure))} | {Share(allValue)} | " +
                        $"{(distance > 1e-4f ? $"{(allValue - 2f * fine) / distance * 100f:F0} %" : "-")} |");
                }
            }
            report.AppendLine();

            // ---- C4: the solver against the wave's own layer, with no limit reached
            report.AppendLine("## C4, no bending: R(d) / R(u) at a tenth of the force (no limit reached), steps 5 / 15 / 30 / 60");
            report.AppendLine();
            foreach (Run run in runs.Values.Where(r => r.Variant.Name == gentle.Name))
                report.AppendLine($"- {run.Surface}, {run.Strike.Name}: " +
                    string.Join(" / ", run.Readings.Select(r => F(r.RDisplacement / Mathf.Max(r.RLayer, 1e-6f)))));
            report.AppendLine();

            // ---- C9: weights and lowered speeds
            report.AppendLine("## C9, the wave's weights");
            report.AppendLine();
            report.AppendLine("Anisotropy: the fourfold component of the lit patch, 0 for a round front (a square front is about 0.1 to 0.2).");
            report.AppendLine();
            foreach (Run run in runs.Values.Where(r => r.Variant.Name == baseline.Name && r.Strike.Name == BenchStrike.Middle.Name))
                report.AppendLine($"- {run.Surface}: {run.ClampedWeights} slot weights clamped to zero, {run.Wave.LoweredSpeedCount} " +
                    $"vertex-steps at a lowered speed in 60 steps; anisotropy of the glow at steps 5 / 15 / 30 / 60: " +
                    string.Join(" / ", run.Readings.Select(r => F(r.Anisotropy))));
            report.AppendLine();

            // ---- C12: the Möbius join
            using (ContactTestGeometry mobius = ContactTestGeometry.Parametric(ParametricGeometryType.Mobius, 96, 12))
                report.AppendLine($"## C12\n\n- Möbius strip 96 x 12: {FlippedNeighbourNormals(mobius)} neighbour pairs whose rest normals point apart (the join).");
            report.AppendLine();

            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, "diagnosis.md");
            File.WriteAllText(path, report.ToString());
            TestContext.WriteLine(report.ToString());
            Debug.Log($"[ProcGeo shading] diagnosis written to {path}");
        }
    }
}
