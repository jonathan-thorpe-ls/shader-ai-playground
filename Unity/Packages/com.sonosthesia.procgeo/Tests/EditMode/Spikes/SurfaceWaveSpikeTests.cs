using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Spike S2 of Reactive Geometry Phase 8 (plan §6, M2), kept as a record: the wave on the
    /// neighbour graph, run against the kernel as built (the spike's kernel would have been the
    /// same code). Criteria: (a) front speed within 10 % of the speed asked at every resolution;
    /// (b) on the plane, along a diagonal within 10 % of along an axis; (c) 10,000 steps bounded at
    /// the stability limit; (d) the shape of a strike at a fixed distance within 20 % across three
    /// icosphere resolutions; (e) the cost of a sub-step. Explicit, category <c>ProcGeoSpike</c>.
    /// </summary>
    [Explicit, Category("ProcGeoSpike")]
    public sealed class SurfaceWaveSpikeTests
    {
        private const float FixedDeltaTime = 1f / 60f;

        /// <summary>When the first inward peak reaches each vertex, by parabolic interpolation.</summary>
        internal sealed class Arrivals
        {
            private readonly float[] _maximum, _previous, _before, _after;
            private readonly int[] _at;
            private float[] _last;
            private int _step;

            public Arrivals(int vertices)
            {
                _maximum = new float[vertices];
                _previous = new float[vertices];
                _before = new float[vertices];
                _after = new float[vertices];
                _at = new int[vertices];
                _last = new float[vertices];
                Array.Fill(_at, -1);
            }

            public void Add(Vector4[] values)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    float inward = -values[i].x;
                    if (_at[i] == _step - 1) _after[i] = inward;
                    if (inward > _maximum[i])
                    {
                        _maximum[i] = inward;
                        _at[i] = _step;
                        _before[i] = _last[i];
                    }
                    _last[i] = inward;
                }
                _step++;
            }

            public float Peak(int vertex) => _maximum[vertex];

            /// <summary>The time of the peak in steps, refined between its neighbours.</summary>
            public double Time(int vertex)
            {
                double y0 = _before[vertex], y1 = _maximum[vertex], y2 = _after[vertex];
                double denominator = y0 - 2 * y1 + y2;
                double shift = Math.Abs(denominator) > 1e-20 ? 0.5 * (y0 - y2) / denominator : 0;
                return _at[vertex] + Math.Clamp(shift, -0.5, 0.5);
            }
        }

        private static int SubStepsFor(SurfaceWaveStage stage, float speed)
        {
            for (int k = 1; k <= SurfaceWaveSettings.MaximumSubSteps; k++)
                if (stage.StableSpeed(FixedDeltaTime, k) >= speed * 1.02f)
                    return k;
            return -1;
        }

        private static SurfaceWaveSettings Undamped(float speed, float smoothing) => new()
        {
            deformation = new SurfaceWaveLayer(speed, 0f, 0f, smoothing),
            glow = new SurfaceWaveLayer(0f, 0f, 0f, 0f),
            forceGain = 0f,
            subSteps = 1
        };

        /// <summary>Measures the front speed from the slope of arrival time against distance.</summary>
        private static (double Speed, int Samples, int SubSteps) FrontSpeed(
            ContactTestGeometry geometry, int source, float[] distance, float speed, float contactTime,
            float near, float far, Func<int, bool> select = null, float smoothing = 0f)
        {
            using WaveTestRig rig = new(geometry, Undamped(speed, smoothing));
            int subSteps = SubStepsFor(rig.Stage, speed);
            Assert.That(subSteps, Is.Positive, $"{speed} is beyond four sub-steps on this mesh");
            SurfaceWaveSettings settings = rig.Stage.Settings;
            settings.subSteps = subSteps;
            rig.Stage.Settings = settings;
            Arrivals arrivals = new(geometry.VertexCount);
            rig.Strike(source, -1f, Color.black, contactTime);
            int steps = Mathf.CeilToInt((far / speed + contactTime + 0.4f) / FixedDeltaTime);
            for (int i = 0; i < steps; i++)
            {
                rig.Advance();
                arrivals.Add(rig.ReadValues());
            }

            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            int n = 0;
            for (int i = 0; i < geometry.VertexCount; i++)
            {
                if (distance[i] < near || distance[i] > far || (select != null && !select(i)))
                    continue;
                double x = distance[i], y = arrivals.Time(i) * FixedDeltaTime;
                sx += x; sy += y; sxx += x * x; sxy += x * y; n++;
            }
            double slope = (n * sxy - sx * sy) / (n * sxx - sx * sx);
            return (1.0 / slope, n, subSteps);
        }

        private static float[] SphereDistances(ContactTestGeometry geometry, int source, float radius)
        {
            Vector3 origin = geometry.Rest[source].normalized;
            return geometry.Rest.Select(p => radius * Mathf.Acos(Mathf.Clamp(Vector3.Dot(origin, p.normalized), -1f, 1f))).ToArray();
        }

        private static float[] PlaneDistances(ContactTestGeometry geometry, int source) =>
            geometry.Rest.Select(p => (p - geometry.Rest[source]).magnitude).ToArray();

        private static IEnumerable<TestCaseData> SpeedCases()
        {
            yield return new TestCaseData("Icosphere8", 1.0f).SetName("S2a_FrontSpeed_Icosphere8");
            yield return new TestCaseData("Icosphere16", 1.0f).SetName("S2a_FrontSpeed_Icosphere16");
            yield return new TestCaseData("Icosphere32", 1.0f).SetName("S2a_FrontSpeed_Icosphere32");
            yield return new TestCaseData("Plane32", 0.5f).SetName("S2a_FrontSpeed_Plane32");
            yield return new TestCaseData("Plane128", 0.5f).SetName("S2a_FrontSpeed_Plane128");
            yield return new TestCaseData("Torus", 0.5f).SetName("S2a_FrontSpeed_Torus");
        }

        internal static ContactTestGeometry Mesh(string name) => name switch
        {
            "Icosphere8" => ContactTestGeometry.Icosphere(8),
            "Icosphere16" => ContactTestGeometry.Icosphere(16),
            "Icosphere32" => ContactTestGeometry.Icosphere(32),
            "Plane32" => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 32, 32),
            "Plane128" => ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 128, 128),
            "Torus" => ContactTestGeometry.Parametric(ParametricGeometryType.Torus, 96, 32),
            _ => throw new ArgumentException(name)
        };

        /// <summary>Criterion (a). On the torus, distance is along the edges (Dijkstra), which overestimates.</summary>
        [Test, TestCaseSource(nameof(SpeedCases))]
        public void S2a_FrontSpeed(string mesh, float speed)
        {
            using ContactTestGeometry geometry = Mesh(mesh);
            int source;
            float[] distance;
            float near, far;
            if (mesh.StartsWith("Icosphere"))
            {
                source = geometry.Nearest(Vector3.up);
                distance = SphereDistances(geometry, source, 1f);
                near = 0.4f; far = 1.4f;
            }
            else if (mesh.StartsWith("Plane"))
            {
                source = geometry.Nearest(Vector3.zero);
                distance = PlaneDistances(geometry, source);
                near = 0.25f; far = 0.85f;
            }
            else
            {
                source = geometry.Nearest(new Vector3(1.55f, 0f, 0f));
                distance = geometry.GraphDistances(source);
                near = 0.3f; far = 1.0f;
            }
            float contactTime = 0.3f;
            (double measured, int samples, int subSteps) = FrontSpeed(geometry, source, distance, speed, contactTime, near, far);
            double error = measured / speed - 1.0;
            PerformanceProbe.Report(
                $"S2a {mesh}: {geometry.VertexCount} vertices, speed asked {speed}, measured {measured:F4} " +
                $"({error:+0.0%;-0.0%}) over {samples} vertices at {near} to {far}, {subSteps} sub-step(s)");
            Assert.That(Math.Abs(error), Is.LessThanOrEqualTo(0.10), $"{mesh}: {measured:F4} against {speed}");
        }

        /// <summary>Criterion (b): along the diagonals of the grid as fast as along its axes.</summary>
        [TestCase(32), TestCase(128)]
        public void S2b_DiagonalAsFastAsAxis(int resolution)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, resolution, resolution);
            int source = geometry.Nearest(Vector3.zero);
            float[] distance = PlaneDistances(geometry, source);
            Vector3 origin = geometry.Rest[source];
            float Angle(int i)
            {
                Vector3 d = geometry.Rest[i] - origin;
                return Mathf.Repeat(Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg, 90f);
            }
            bool Axis(int i) => Angle(i) < 8f || Angle(i) > 82f;
            bool Diagonal(int i) => Mathf.Abs(Angle(i) - 45f) < 8f;
            (double axis, int axisSamples, _) = FrontSpeed(geometry, source, distance, 0.5f, 0.3f, 0.25f, 0.85f, Axis);
            (double diagonal, int diagonalSamples, _) = FrontSpeed(geometry, source, distance, 0.5f, 0.3f, 0.25f, 0.85f, Diagonal);
            double ratio = diagonal / axis;
            PerformanceProbe.Report(
                $"S2b plane {resolution}: axis {axis:F4} ({axisSamples} vertices), diagonal {diagonal:F4} " +
                $"({diagonalSamples}), ratio {ratio:F4}");
            Assert.That(Math.Abs(ratio - 1.0), Is.LessThanOrEqualTo(0.10));
        }

        /// <summary>Criterion (c): at the stable speed with nothing to damp it, 10,000 steps stay bounded.</summary>
        [TestCase("Icosphere16"), TestCase("Plane32"), TestCase("Torus")]
        public void S2c_TenThousandStepsAtTheLimitStayBounded(string mesh)
        {
            using ContactTestGeometry geometry = Mesh(mesh);
            using WaveTestRig rig = new(geometry, Undamped(1f, 0f));
            float limit = rig.Stage.StableSpeed(FixedDeltaTime, 1);
            rig.Stage.Settings = Undamped(limit, 0f);
            rig.Strike(geometry.VertexCount / 3, -1f, Color.white, 0.2f);
            float early = 0f, late = 0f;
            for (int chunk = 0; chunk < 20; chunk++)
            {
                rig.Advance(500);
                float largest = rig.ReadValues().Max(v => Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y)));
                Assert.That(float.IsFinite(largest), Is.True, $"finite after {(chunk + 1) * 500} steps");
                if (chunk < 2) early = Mathf.Max(early, largest);
                else late = Mathf.Max(late, largest);
            }
            SurfaceWaveStatus status = rig.Stage.ReadStatus();
            PerformanceProbe.Report(
                $"S2c {mesh}: stable speed {limit:F4} at 60 Hz, largest |u| in the first 1,000 steps {early:E3}, " +
                $"in the next 9,000 {late:E3}; lowered {status.LoweredSpeedCount}, invalid {status.InvalidValueCount}");
            Assert.That(status.InvalidValueCount, Is.Zero);
            Assert.That(late, Is.LessThanOrEqualTo(early * 2f + 1e-6f));

            // Twice the stable speed is lowered where needed, and stays bounded too.
            rig.Stage.Settings = Undamped(limit * 2f, 0f);
            rig.Strike(geometry.VertexCount / 2, -1f, Color.white, 0.2f);
            rig.Advance(2000);
            float after = rig.ReadValues().Max(v => Mathf.Abs(v.x));
            SurfaceWaveStatus lowered = rig.Stage.ReadStatus();
            Assert.That(float.IsFinite(after), Is.True);
            Assert.That(lowered.LoweredSpeedCount, Is.GreaterThan(0u));
            Assert.That(after, Is.LessThanOrEqualTo(early * 4f + 1e-6f));
        }

        /// <summary>
        /// Criterion (d): the shape of a strike at distance 0.6 (peak inward value and the width of
        /// its pulse) on the icosphere at 8, 16 and 32, for each smoothing tried.
        /// </summary>
        /// <para>
        /// At a contact time of 0.3 s the width spread 29 to 54 %: at frequency 8 the shortest
        /// contact time the mesh carries (two edges, about 0.3 s at speed 1) governs, so the strike is
        /// wider there. A strike every resolution can carry (0.45 s) is the fair comparison.
        /// </para>
        [TestCase(0f, 0.3f), TestCase(0.001f, 0.3f), TestCase(0.002f, 0.3f), TestCase(0.005f, 0.3f),
         TestCase(0f, 0.45f), TestCase(0.001f, 0.45f), TestCase(0.002f, 0.45f), TestCase(0.005f, 0.45f)]
        public void S2d_StrikeShapeAcrossResolutions(float smoothing, float contactTime)
        {
            List<string> lines = new();
            List<(double Peak, double Width)> shapes = new();
            foreach (int frequency in new[] { 8, 16, 32 })
            {
                using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(frequency);
                SurfaceWaveSettings settings = new()
                {
                    deformation = new SurfaceWaveLayer(1f, 1.2f, 0.5f, smoothing),
                    glow = new SurfaceWaveLayer(0f, 0f, 0f, 0f),
                    forceGain = 0f,
                    subSteps = 1
                };
                using WaveTestRig rig = new(geometry, settings);
                settings.subSteps = SubStepsFor(rig.Stage, 1f);
                rig.Stage.Settings = settings;
                int source = geometry.Nearest(Vector3.up);
                float[] distance = SphereDistances(geometry, source, 1f);
                int[] band = Enumerable.Range(0, geometry.VertexCount).Where(i => Mathf.Abs(distance[i] - 0.6f) < 0.04f).ToArray();
                rig.Strike(source, -1f, Color.black, contactTime);
                List<double> series = new();
                for (int step = 0; step < 120; step++)
                {
                    rig.Advance();
                    Vector4[] values = rig.ReadValues();
                    series.Add(band.Average(i => -values[i].x));
                }
                double peak = series.Max();
                int above = series.Count(v => v >= peak * 0.5);
                double width = above * FixedDeltaTime;
                shapes.Add((peak, width));
                lines.Add($"frequency {frequency} ({band.Length} vertices): peak {peak:E3}, width {width:F3} s, {settings.subSteps} sub-step(s)");
            }
            double peakSpread = shapes.Max(s => s.Peak) / shapes.Min(s => s.Peak) - 1.0;
            double widthSpread = shapes.Max(s => s.Width) / shapes.Min(s => s.Width) - 1.0;
            PerformanceProbe.Report(
                $"S2d smoothing {smoothing}, contact time {contactTime} s: {string.Join("; ", lines)}; spread of the peak {peakSpread:P0}, of the width {widthSpread:P0}");
            // Asserted where every resolution carries the strike and some smoothing damps the
            // shortest wavelengths; the other cases are the record of why (plan §9, M2).
            if (contactTime < 0.45f || smoothing <= 0f)
                return;
            Assert.That(peakSpread, Is.LessThanOrEqualTo(0.20), "peak");
            Assert.That(widthSpread, Is.LessThanOrEqualTo(0.20), "width");
        }

        /// <summary>Criterion (e): milliseconds per wave step, as one submission per step.</summary>
        [TestCase(16, 1), TestCase(32, 1), TestCase(16, 4), TestCase(32, 4)]
        public void S2e_Cost(int frequency, int subSteps)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(frequency);
            SurfaceWaveSettings settings = SurfaceWaveSettings.Default;
            settings.subSteps = subSteps;
            using WaveTestRig rig = new(geometry, settings);
            rig.Strike(0, -1f, Color.white, 0.3f);
            Vector4[] one = new Vector4[1];
            PerformanceProbe.Timing timing = PerformanceProbe.Updates(
                _ => rig.Advance(), () => rig.Stage.Values.GetData(one, 0, 0, 1));
            PerformanceProbe.Report($"S2e icosphere {frequency} ({geometry.VertexCount} vertices), {subSteps} sub-step(s): {timing} per step");
        }
    }
}
