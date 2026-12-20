using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The geometry pass of the capacity sweep (Reactive Geometry Phase 9, plan §5.3, D6, D8, D9):
    /// for each size of the icosphere, the swarm of Phase 8 M10 on a host as Play Mode runs it
    /// (one fixed step a frame: the solver, contact, the wave at two sub-steps, the publish, the
    /// glow channel, the sphere mesh, and the touch request when something listens), timed by
    /// <see cref="PerformanceProbe.Updates"/>. The sphere count doubles from 16 until a frame's
    /// median passes 5 ms or the capacity is reached, then is bisected to the nearest 8. Each
    /// point is a line of <c>Temp/ProcGeoCapacity/geometry.csv</c>; a point already there is not
    /// measured again, so an interrupted sweep resumes. <c>ContactCapacitySweep</c> runs these and
    /// the frame-rate pass and joins them. The step rate and the wave's sub-steps are read from
    /// <c>Temp/ProcGeoCapacity/settings.txt</c> (<c>stepRate=60</c>, <c>subSteps=2</c> by default)
    /// and written in every line, so that two tables never mix. So are, since M12, <c>remedies</c>
    /// (1 by default: the wave's footprint of 4 rings and bending of 1, as the scenes have them; 0
    /// gives Phase 8's wave, as M3 measured) and <c>reading</c> (1 by default: a listener reads the
    /// touches back, as in the scenes that sound), named in each line's conditions: move a folder's
    /// files away before measuring with other switches. Explicit.
    /// </summary>
    public sealed class ContactCapacityTests
    {
        public const string Category = "ProcGeoCapacity";
        public const string Folder = "Temp/ProcGeoCapacity";
        public const string GeometryFile = Folder + "/geometry.csv";
        public const string SettingsFile = Folder + "/settings.txt";
        public const double BudgetMilliseconds = 5.0;
        public static readonly int[] Frequencies = { 16, 23, 32, 45, 64, 80 };
        /// <summary>The remedies as the scenes have them (the Phase 8 builder's <c>FootprintRings</c> and <c>Bending</c>).</summary>
        public const int RemedyRings = 4;
        public const float RemedyBending = 1f;

        /// <summary>Counts the touches it is told of, without allocating.</summary>
        private sealed class TouchCount : IContactTouchListener
        {
            public long Began;
            public void TouchBegan(in ContactTouch touch) => Began++;
            public void TouchChanged(in ContactTouch touch) { }
            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason) { }
        }

        private readonly List<Object> _owned = new();

        private static IEnumerable<TestCaseData> Sizes() =>
            Frequencies.Select(f => new TestCaseData(f).SetName($"GeometryPass_Frequency{f}"));

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
                if (owned != null)
                    Object.DestroyImmediate(owned);
            _owned.Clear();
        }

        [Explicit("The capacity sweep: run with the ProcGeoCapacity category or ContactCapacitySweep."), Category(Category)]
        [TestCaseSource(nameof(Sizes))]
        public void GeometryPass(int frequency)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            Directory.CreateDirectory(Folder);
            if (!File.Exists(GeometryFile))
                File.WriteAllText(GeometryFile,
                    "step_rate,sub_steps,frequency,vertices,triangles,spheres,median_ms,min_ms,max_ms,strikes,within,conditions\n");
            (int stepRate, int subSteps) = ReadSettings();
            bool remedies = ReadSwitch(SettingsFile, "remedies"), reading = ReadSwitch(SettingsFile, "reading");
            string conditions = Variant(remedies, reading) + "; " + PerformanceProbe.Conditions;
            Dictionary<int, bool> results = Read(stepRate, subSteps, frequency);
            int cap = ContactStage.MaximumCapacity;
            int vertices = 10 * frequency * frequency + 2, triangles = 20 * frequency * frequency;
            while (true)
            {
                int? next = CapacitySearch.Next(results, cap);
                if (next == null) break;
                int spheres = next.Value;
                (PerformanceProbe.Timing timing, uint strikes, long touches) = Measure(frequency, spheres, stepRate, subSteps, remedies, reading);
                bool within = timing.Median <= BudgetMilliseconds;
                results[spheres] = within;
                File.AppendAllText(GeometryFile, string.Format(CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3},{4},{5},{6:F3},{7:F3},{8:F3},{9},{10},\"{11}\"\n",
                    stepRate, subSteps, frequency, vertices, triangles, spheres, timing.Median, timing.Minimum,
                    timing.Maximum, strikes, within ? 1 : 0, conditions));
                TestContext.WriteLine($"frequency {frequency}, {spheres} spheres: {timing} ({strikes} strikes, {touches} touches read)");
            }
            int frontier = CapacitySearch.Largest(results);
            PerformanceProbe.Report($"geometry pass at {stepRate} steps a second, {subSteps} sub-steps, {Variant(remedies, reading)}, frequency {frequency} ({vertices} vertices, {triangles} triangles): " +
                $"{frontier} spheres within {BudgetMilliseconds} ms{(results.TryGetValue(cap, out bool atCap) && atCap ? " (the capacity)" : "")}; " +
                string.Join(", ", results.OrderBy(r => r.Key).Select(r => $"{r.Key} {(r.Value ? "in" : "out")}")));
        }

        /// <summary>The step rate and sub-steps of the sweep: the settings file's, or 60 and 2.</summary>
        public static (int StepRate, int SubSteps) ReadSettings()
        {
            int stepRate = 60, subSteps = 2;
            if (!File.Exists(SettingsFile)) return (stepRate, subSteps);
            foreach (string line in File.ReadLines(SettingsFile))
            {
                string[] pair = line.Split('=');
                if (pair.Length != 2 || !int.TryParse(pair[1].Trim(), out int value)) continue;
                if (pair[0].Trim() == "stepRate") stepRate = Mathf.Clamp(value, 30, 120);
                else if (pair[0].Trim() == "subSteps") subSteps = Mathf.Clamp(value, 1, SurfaceWaveSettings.MaximumSubSteps);
            }
            return (stepRate, subSteps);
        }

        /// <summary>A switch of the settings file (<c>key=0</c> or <c>key=1</c>); on when absent.</summary>
        public static bool ReadSwitch(string path, string key)
        {
            if (!File.Exists(path)) return true;
            foreach (string line in File.ReadLines(path))
            {
                string[] pair = line.Split('=');
                if (pair.Length == 2 && pair[0].Trim() == key && int.TryParse(pair[1].Trim(), out int value))
                    return value != 0;
            }
            return true;
        }

        /// <summary>The switches as the lines name them.</summary>
        public static string Variant(bool remedies, bool reading) =>
            $"{(remedies ? "remedies" : "no remedies")}, {(reading ? "touches read" : "touches not read")}";

        private static Dictionary<int, bool> Read(int stepRate, int subSteps, int frequency)
        {
            Dictionary<int, bool> results = new();
            if (!File.Exists(GeometryFile)) return results;
            foreach (string line in File.ReadLines(GeometryFile).Skip(1))
            {
                string[] cells = line.Split(',');
                if (cells.Length < 11 || cells[0] != stepRate.ToString(CultureInfo.InvariantCulture) ||
                    cells[1] != subSteps.ToString(CultureInfo.InvariantCulture) ||
                    cells[2] != frequency.ToString(CultureInfo.InvariantCulture))
                    continue;
                if (int.TryParse(cells[5], out int spheres))
                    results[spheres] = cells[10] == "1";
            }
            return results;
        }

        private (PerformanceProbe.Timing, uint, long) Measure(int frequency, int spheres, int stepRate, int subSteps, bool remedies, bool reading)
        {
            ProceduralMeshRenderer host = SwarmHost(frequency, spheres, stepRate, subSteps, _owned);
            ContactSurface surface = host.GetComponent<ContactSurface>();
            Assert.That(surface.Stage, Is.Not.Null, surface.Problem);
            SurfaceWave wave = host.GetComponent<SurfaceWave>();
            SurfaceWaveSettings settings = wave.Settings;
            settings.footprintRings = remedies ? RemedyRings : 0;
            settings.bending = remedies ? RemedyBending : 0f;
            wave.Settings = settings;
            TouchCount count = new();
            if (reading) surface.AddTouchListener(count);
            // The swarm starts on a shell 0.6 out: let it reach the surface first.
            for (int i = 0; i < 90; i++)
            {
                if (reading) UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                Frame(host);
            }
            // With a listener, each frame first takes the snapshot of the frame before, as Unity
            // delivers it a frame or so later in Play Mode: in a test only WaitAllRequests delivers,
            // and without it the reader's ring fills and every later request is skipped. It keeps one
            // frame in flight where the frames without it run ahead to the run's end: a bound on the
            // reading's cost here; the frame-rate pass measures Unity's own delivery.
            PerformanceProbe.Timing timing = reading
                ? PerformanceProbe.Updates(_ => { UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests(); Frame(host); }, () => host.ReadSimulationStatus())
                : PerformanceProbe.Updates(_ => Frame(host), () => host.ReadSimulationStatus());
            uint strikes = surface.Stage.ReadStatus().Strikes;
            if (reading)
            {
                UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                Assert.That(count.Began, Is.GreaterThan(0), $"touches read: {surface.TouchCounters}");
                surface.RemoveTouchListener(count);
            }
            Object.DestroyImmediate(host.gameObject);
            return (timing, strikes, count.Began);
        }

        /// <summary>
        /// A host with the icosphere of <paramref name="frequency"/>, the wave at two sub-steps, the
        /// glow channel and <paramref name="spheres"/> spheres of a swarm: the sphere set's defaults,
        /// seed 7 and a launch of 1, as Phase 8's M10 and the scene <c>Sweep</c> (drawn to the
        /// surface, stirred, thrown off at each strike).
        /// </summary>
        internal static ProceduralMeshRenderer SwarmHost(int frequency, int spheres, int stepRate, int subSteps, List<Object> owned)
        {
            GameObject hostObject = new($"Capacity {frequency} x {spheres}");
            owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = true;
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3) });
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(frequency, 1f));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            SimulationParameters parameters = SimulationParameters.Nominal;
            parameters.fixedDeltaTime = 1f / stepRate;
            host.SetSimulationParameters(parameters);
            SurfaceWave wave = hostObject.AddComponent<SurfaceWave>();
            SurfaceWaveSettings settings = wave.Settings;
            settings.subSteps = subSteps;
            wave.Settings = settings;
            SurfaceWaveChannelEffect effect = hostObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = "Glow";
            GameObject child = new("Swarm");
            child.transform.SetParent(hostObject.transform, false);
            ContactSphereSet set = child.AddComponent<ContactSphereSet>();
            set.Count = spheres;
            set.Seed = 7;
            set.Launch = 1f;
            ContactSurface surface = hostObject.AddComponent<ContactSurface>();
            surface.Capacity = Mathf.Max(spheres, 1);
            host.RefreshDeformers();
            return host;
        }

        /// <summary>One frame of the host as Play Mode runs it with one fixed step: the step, then the channels.</summary>
        internal static void Frame(ProceduralMeshRenderer host)
        {
            host.SingleStepSimulation();
            host.StepChannels(host.Parameters.fixedDeltaTime);
        }
    }

    /// <summary>The search of the sweep (D8): double from 16 to the cap, then bisect to the nearest 8.</summary>
    internal static class CapacitySearch
    {
        public const int First = 16;
        public const int Resolution = 8;

        /// <summary>The next sphere count to measure, or null when the frontier is found.</summary>
        public static int? Next(IReadOnlyDictionary<int, bool> results, int cap)
        {
            int n = Math.Min(First, cap);
            while (results.TryGetValue(n, out bool within) && within && n < cap)
                n = Math.Min(n * 2, cap);
            if (!results.ContainsKey(n)) return n;
            if (results[n]) return null; // within at the cap
            int lo = results.Where(r => r.Value && r.Key < n).Select(r => r.Key).DefaultIfEmpty(0).Max();
            int hi = results.Where(r => !r.Value).Select(r => r.Key).Min();
            while (hi - lo > Resolution)
            {
                int mid = (lo + hi) / 2 / Resolution * Resolution;
                if (mid <= lo) mid = lo + Resolution;
                if (mid >= hi) return null;
                if (!results.TryGetValue(mid, out bool inside)) return mid;
                if (inside) lo = mid; else hi = mid;
            }
            return null;
        }

        public static int Largest(IReadOnlyDictionary<int, bool> results) =>
            results.Where(r => r.Value).Select(r => r.Key).DefaultIfEmpty(0).Max();
    }
}
