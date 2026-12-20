using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// What the surface wave and contact cost (Reactive Geometry Phase 8 M10, plan §5.8). Each
    /// time is what the part adds to a frame of the nominal simulation at 60 frames per second (one
    /// fixed step a frame), both measured in the same test, one after the other: the median of
    /// five runs of 240 frames, closed by a readback. Budgets are twice the median of three
    /// baseline runs, rounded up to two significant figures (D18). The structural budget (GPU
    /// bytes) is in the regression run.
    /// </summary>
    public sealed class ContactPerformanceTests
    {
        // Budgets: twice the median of three baseline runs of M10 (2026-12-20, Apple M3 Pro,
        // Metal, the windowed Editor), rounded up to two significant figures (D18,
        // PerformanceProbe.BudgetFrom). Medians in Design §13.9 and the plan's log §9.11.

        /// <summary>Milliseconds the wave adds to a frame, at one and four sub-steps.</summary>
        private static IEnumerable<TestCaseData> WaveCases()
        {
            yield return new TestCaseData(16, 1, 0.016).SetName("Wave16K1Time");
            yield return new TestCaseData(16, 4, 0.052).SetName("Wave16K4Time");
            yield return new TestCaseData(32, 1, 0.020).SetName("Wave32K1Time");
            yield return new TestCaseData(32, 4, 0.070).SetName("Wave32K4Time");
        }

        /// <summary>
        /// Milliseconds the wave adds at the scenes' two sub-steps, without and with the remedies
        /// of Phase 9 (R2 footprint rings, R4 bending), as the Phase 8 scenes now have them (4, 1).
        /// Budgets set at Phase 9 M5 from the medians of 2026-12-20 (0.014, 0.053, 0.019, 0.069,
        /// 0.091 and 0.268 ms).
        /// </summary>
        private static IEnumerable<TestCaseData> RemediedWaveCases()
        {
            yield return new TestCaseData(16, 0, 0f, 0.028).SetName("Wave16K2Time");
            yield return new TestCaseData(16, 4, 1f, 0.11).SetName("Wave16K2Rings4Bending1Time");
            yield return new TestCaseData(32, 0, 0f, 0.038).SetName("Wave32K2Time");
            yield return new TestCaseData(32, 4, 1f, 0.14).SetName("Wave32K2Rings4Bending1Time");
            yield return new TestCaseData(64, 0, 0f, 0.19).SetName("Wave64K2Time");
            yield return new TestCaseData(64, 4, 1f, 0.54).SetName("Wave64K2Rings4Bending1Time");
            // Each kept remedy alone (Phase 9 M13): the footprint of 4 rings, the bending of 1.
            // Budgets from the medians of three runs on 2026-12-20 (0.049, 0.020, 0.065, 0.024 ms).
            yield return new TestCaseData(16, 4, 0f, 0.098).SetName("Wave16K2Rings4Time");
            yield return new TestCaseData(16, 0, 1f, 0.04).SetName("Wave16K2Bending1Time");
            yield return new TestCaseData(32, 4, 0f, 0.13).SetName("Wave32K2Rings4Time");
            yield return new TestCaseData(32, 0, 1f, 0.048).SetName("Wave32K2Bending1Time");
        }

        /// <summary>Milliseconds contact adds to a frame of the simulation and the wave.</summary>
        private static IEnumerable<TestCaseData> ContactCases()
        {
            // Two of the three baseline runs read 0.015 ms, below every later run (0.045 to 0.055
            // in seven): the budget is from the median of the ten, 0.0485 ms (§9.11).
            yield return new TestCaseData(16, 16, 0.097).SetName("Contact16Spheres16Time");
            yield return new TestCaseData(16, 64, 0.22).SetName("Contact16Spheres64Time");
            yield return new TestCaseData(16, 256, 0.83).SetName("Contact16Spheres256Time");
            yield return new TestCaseData(32, 16, 0.14).SetName("Contact32Spheres16Time");
            yield return new TestCaseData(32, 64, 0.30).SetName("Contact32Spheres64Time");
            yield return new TestCaseData(32, 256, 1.4).SetName("Contact32Spheres256Time");
        }

        /// <summary>
        /// GPU bytes of the solver, the wave and contact with every slot used (316 and 1,219 KiB
        /// measured), budgets as for time.
        /// </summary>
        private static IEnumerable<TestCaseData> StructuralCases()
        {
            yield return new TestCaseData(16, 64, 640.0 * 1024).SetName("Contact16Spheres64Structure");
            yield return new TestCaseData(32, 256, 2500.0 * 1024).SetName("Contact32Spheres256Structure");
        }

        private readonly List<Object> _owned = new();

        [OneTimeSetUp]
        public void WarmUp()
        {
            // First use loads the kernels and JIT-compiles the rig; keep it out of the budgets. A
            // warm-up on a small sphere left the first timed case three times slower in one run of
            // three (M10), so it is the size of the first case.
            if (!SystemInfo.supportsComputeShaders) return;
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig rig = Rig(geometry, 64, 1);
            PerformanceProbe.Updates(_ => rig.Run(1), () => Synchronise(rig.Simulation, geometry), runs: 1);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
                if (owned != null)
                    Object.DestroyImmediate(owned);
            _owned.Clear();
        }

        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(WaveCases))]
        public void WaveMeetsTimeBudget(int frequency, int subSteps, double budget) =>
            MeasureWave(frequency, WaveSettings(subSteps), $"{subSteps} sub-steps", budget);

        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(RemediedWaveCases))]
        public void RemediedWaveMeetsTimeBudget(int frequency, int rings, float bending, double budget)
        {
            SurfaceWaveSettings settings = WaveSettings(2);
            settings.footprintRings = rings;
            settings.bending = bending;
            MeasureWave(frequency, settings, $"2 sub-steps, {rings} footprint rings, bending {bending}", budget);
        }

        private static void MeasureWave(int frequency, SurfaceWaveSettings settings, string label, double budget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(frequency);
            PerformanceProbe.Timing alone = TimeSimulationAlone(geometry);
            PerformanceProbe.Timing with;
            SimulationParameters parameters = SimulationParameters.Nominal;
            using (NeighbourSimulation simulation = new(geometry.Resource))
            using (SurfaceWaveStage wave = new(geometry.Resource, settings))
            {
                simulation.AddStage(wave);
                with = PerformanceProbe.Updates(_ => simulation.RecordFixedSteps(1, parameters),
                    () => Synchronise(simulation, geometry));
                simulation.RemoveStage(wave);
            }
            double added = with.Median - alone.Median;
            string report = PerformanceProbe.Report(
                $"wave at frequency {frequency} ({geometry.Resource.Layout.VertexCount} vertices), {label}: " +
                $"frame alone {alone}; with the wave {with}; added {added:F3} ms (budget {budget})");
            Assert.That(added, Is.LessThanOrEqualTo(budget), report);
        }

        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCaseSource(nameof(ContactCases))]
        public void ContactMeetsTimeBudget(int frequency, int spheres, double budget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(frequency);
            SimulationParameters parameters = SimulationParameters.Nominal;
            PerformanceProbe.Timing waveOnly;
            using (NeighbourSimulation simulation = new(geometry.Resource))
            using (SurfaceWaveStage wave = new(geometry.Resource, WaveSettings(1)))
            {
                simulation.AddStage(wave);
                waveOnly = PerformanceProbe.Updates(_ => simulation.RecordFixedSteps(1, parameters),
                    () => Synchronise(simulation, geometry));
                simulation.RemoveStage(wave);
            }
            PerformanceProbe.Timing with;
            uint strikes;
            using (ContactTestRig rig = Rig(geometry, spheres, 1))
            {
                with = PerformanceProbe.Updates(_ => rig.Run(1), () => Synchronise(rig.Simulation, geometry));
                strikes = rig.Contact.ReadStatus().Strikes;
            }
            double added = with.Median - waveOnly.Median;
            string report = PerformanceProbe.Report(
                $"contact at frequency {frequency} ({geometry.Resource.Layout.PrimitiveCount} triangles), {spheres} spheres: " +
                $"frame with the wave {waveOnly}; with contact {with}; added {added:F3} ms (budget {budget}); " +
                $"{strikes} strikes; {ContactStage.ResolvePasses} passes of search and resolve a step");
            Assert.That(strikes, Is.GreaterThan(0u), "the spheres touched the surface");
            Assert.That(added, Is.LessThanOrEqualTo(budget), report);
        }

        /// <summary>
        /// The reference frame of plan §5.8 on the host: frequency 16, 64 spheres, the wave, the
        /// glow channel and the sphere mesh written, against the host's simulation alone; drawing
        /// is not in it (no camera renders). Above 0.5 ms it would have been reported to the owner
        /// before its budget was set (D18); it measured 0.108 ms.
        /// </summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCase(0.22, TestName = "ReferenceFrameTime")]
        public void ReferenceFrameMeetsTimeBudget(double budget) => MeasureReferenceFrame(false, false, budget);

        /// <summary>
        /// The reference frame with a listener on the touches (Phase 9 M13): the request of a
        /// snapshot each frame, its copy, and its decoding. In Edit Mode only
        /// <c>AsyncGPUReadback.WaitAllRequests</c> delivers, so each frame first takes the snapshot
        /// of the frame before: one frame in flight, a bound on the reading's cost. The report also
        /// gives the same frame with the wait and no listener, and so what the listener adds.
        /// Budgets from the medians of three runs on 2026-12-20: added 0.277 ms (the listener
        /// 0.135), and with everything 0.313 ms (the listener 0.154).
        /// </summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCase(0.56, TestName = "ReferenceFrameWithTouchesReadTime")]
        public void ReferenceFrameWithTouchesReadMeetsTimeBudget(double budget) => MeasureReferenceFrame(false, true, budget);

        /// <summary>The reference frame with everything of Phase 9: the remedies (4 rings, bending 1) and a listener.</summary>
        [Explicit("Wall-clock budget: run with the ProcGeoPerformance category."), Category(PerformanceProbe.Category)]
        [TestCase(0.63, TestName = "ReferenceFrameWithEverythingTime")]
        public void ReferenceFrameWithEverythingMeetsTimeBudget(double budget) => MeasureReferenceFrame(true, true, budget);

        /// <summary>Counts the touches it is told of, without allocating.</summary>
        private sealed class TouchCount : IContactTouchListener
        {
            public long Began;
            public void TouchBegan(in ContactTouch touch) => Began++;
            public void TouchChanged(in ContactTouch touch) { }
            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason) { }
        }

        /// <summary>
        /// The reference frame of plan §5.8 on the host: frequency 16, 64 spheres, the wave, the
        /// glow channel and the sphere mesh written, against the host's simulation alone; drawing
        /// is not in it (no camera renders). Above 0.5 ms it would have been reported to the owner
        /// before its budget was set (Phase 8 D18); it measured 0.108 ms at Phase 8.
        /// </summary>
        private void MeasureReferenceFrame(bool remedies, bool reading, double budget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            PerformanceProbe.Timing alone;
            ProceduralMeshRenderer plain = Host("Reference Alone");
            alone = PerformanceProbe.Updates(_ => Frame(plain), () => plain.ReadSimulationStatus());
            Object.DestroyImmediate(plain.gameObject);

            ProceduralMeshRenderer host = Host("Reference Frame");
            SurfaceWave wave = host.gameObject.AddComponent<SurfaceWave>();
            if (remedies)
            {
                SurfaceWaveSettings settings = wave.Settings;
                settings.footprintRings = 4;
                settings.bending = 1f;
                wave.Settings = settings;
            }
            SurfaceWaveChannelEffect effect = host.gameObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = "Glow";
            GameObject child = new("Spheres");
            child.transform.SetParent(host.transform, false);
            ContactSphereSet set = child.AddComponent<ContactSphereSet>();
            set.Count = 64;
            set.Seed = 7;
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            host.RefreshDeformers();
            Assert.That(surface.Stage, Is.Not.Null, surface.Problem);
            TouchCount touches = new();
            PerformanceProbe.Timing waited = default, with;
            string counters = "";
            if (reading)
            {
                // With the listener, then the same frame with the wait and no listener: the
                // difference is the request, its copy and its decoding, without the stall. The
                // listener's pass comes first, while the swarm still strikes.
                surface.AddTouchListener(touches);
                with = PerformanceProbe.Updates(_ => { UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests(); Frame(host); }, () => host.ReadSimulationStatus());
                UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                counters = $"; touches {surface.TouchCounters}";
                surface.RemoveTouchListener(touches);
                waited = PerformanceProbe.Updates(_ => { UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests(); Frame(host); }, () => host.ReadSimulationStatus());
            }
            else
            {
                with = PerformanceProbe.Updates(_ => Frame(host), () => host.ReadSimulationStatus());
            }
            uint strikes = surface.Stage.ReadStatus().Strikes;
            double added = with.Median - alone.Median;
            string label = (remedies ? "the remedies (4 rings, bending 1), " : "") + (reading ? "a wait each frame, " : "");
            string listener = reading
                ? $"; the same with no listener {waited}, so the listener adds {with.Median - waited.Median:F3} ms"
                : "";
            string report = PerformanceProbe.Report(
                $"reference frame at frequency 16: host alone {alone}; with the wave, {label}64 spheres, the glow channel " +
                $"and the sphere mesh{(reading ? " and a listener on the touches" : "")} {with}; added {added:F3} ms (budget {budget})" +
                $"{listener}; {strikes} strikes{counters}");
            Assert.That(strikes, Is.GreaterThan(0u), "the spheres touched the surface");
            if (reading) Assert.That(touches.Began, Is.GreaterThan(0), "touches read");
            Assert.That(added, Is.LessThanOrEqualTo(budget), report);
        }

        /// <summary>GPU bytes of the wave and contact, every slot in use, and all of it released.</summary>
        [TestCaseSource(nameof(StructuralCases))]
        public void ContactMeetsStructuralBudget(int frequency, int spheres, double gpuBudget)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            int buffersBefore = GpuBufferRegistry.Count;
            long gpuBytes;
            using (ContactTestGeometry geometry = ContactTestGeometry.Icosphere(frequency))
            {
                // The solver's buffers belong to the geometry's resource, made at the first step.
                long bytesBefore = PerformanceProbe.RegisteredBytes();
                using ContactTestRig rig = Rig(geometry, spheres, spheres);
                for (int i = 0; i < 4; i++)
                    rig.Run(1);
                rig.Contact.ReadStatus();
                gpuBytes = PerformanceProbe.RegisteredBytes() - bytesBefore;
            }
            string report = PerformanceProbe.Report(
                $"frequency {frequency}, {spheres} spheres: the solver, the wave and contact {gpuBytes / 1024.0:F0} KiB " +
                $"(budget {gpuBudget / 1024.0:F0})");
            Assert.That(gpuBytes, Is.LessThanOrEqualTo(gpuBudget), report);
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "every buffer is released");
        }

        private static SurfaceWaveSettings WaveSettings(int subSteps)
        {
            SurfaceWaveSettings settings = SurfaceWaveSettings.Default;
            settings.subSteps = subSteps;
            return settings;
        }

        /// <summary>
        /// The simulation, the wave and contact with <paramref name="spheres"/> spheres on a shell
        /// around the unit icosphere, drawn to it, stirred, thrown off at each strike: a swarm.
        /// </summary>
        private static ContactTestRig Rig(ContactTestGeometry geometry, int spheres, int minimumCapacity)
        {
            int capacity = Mathf.Max(ContactStage.DefaultCapacity, Mathf.Max(spheres, minimumCapacity));
            ContactTestRig rig = new(geometry, capacity: capacity, wave: WaveSettings(1));
            var properties = new ContactStage.SphereProperties[spheres];
            float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < spheres; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / spheres;
                float ring = Mathf.Sqrt(1f - y * y);
                Vector3 direction = new(Mathf.Cos(golden * i) * ring, y, Mathf.Sin(golden * i) * ring);
                properties[i] = ContactTestRig.Sphere(direction * 1.25f, radius: 0.05f, range: 0.6f, seed: (uint)(i + 1));
            }
            rig.Contact.SetSpheres(0, properties, spheres);
            rig.Contact.SetSet(0, new ContactStage.SphereSet
            {
                Attraction = 3f,
                Drag = 0.5f,
                Turbulence = 1f,
                TurbulenceFrequency = 1.5f,
                Launch = 1f
            });
            return rig;
        }

        private static PerformanceProbe.Timing TimeSimulationAlone(ContactTestGeometry geometry)
        {
            SimulationParameters parameters = SimulationParameters.Nominal;
            using NeighbourSimulation simulation = new(geometry.Resource);
            return PerformanceProbe.Updates(_ => simulation.RecordFixedSteps(1, parameters),
                () => Synchronise(simulation, geometry));
        }

        private static void Synchronise(NeighbourSimulation simulation, ContactTestGeometry geometry) =>
            SimulationDiagnostics.ReadStatus(geometry.Resource);

        private ProceduralMeshRenderer Host(string name)
        {
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = true;
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3) });
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(16, 1f));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            return host;
        }

        /// <summary>One frame of the host as Play Mode runs it at 60 fps: one step, then the channels.</summary>
        private static void Frame(ProceduralMeshRenderer host)
        {
            host.SingleStepSimulation();
            host.StepChannels(1f / 60f);
        }
    }
}
