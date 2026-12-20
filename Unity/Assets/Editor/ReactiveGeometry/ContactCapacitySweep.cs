using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// The capacity sweep of Reactive Geometry Phase 9 (plan §5.3, D9): runs the geometry pass
    /// (the explicit tests of the category <c>ProcGeoCapacity</c>), then the frame-rate pass
    /// (the scene <c>Phase9/Sweep</c> in Play Mode, where <see cref="CapacitySweepRunner"/>
    /// measures), then joins the two into <c>Temp/ProcGeoCapacity/frontier.csv</c> and
    /// <c>frontier.md</c>. Both passes resume from the points already written; delete the folder's
    /// CSV files to measure again. From the CLI:
    /// <c>unity command script eval --code "return Sonosthesia.ProcGeo.DemoTools.ContactCapacitySweep.Run();"</c>,
    /// then wait for <c>frontier.md</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ContactCapacitySweep
    {
        public const string Folder = CapacitySweepRunner.EditorFolder;
        public const string Category = "ProcGeoCapacity";
        public const string SweepScenePath = ReactiveGeometryDemoUtility.SceneRoot + "/Phase9/Sweep.unity";
        public const double GeometryBudget = 5.0;
        private const string PendingKey = "Sonosthesia.ProcGeo.CapacitySweep.FrameRatePending";

        [MenuItem(ReactiveGeometryDemoUtility.MenuRoot + "Phase 9/Run Capacity Sweep")]
        private static void Menu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Debug.Log(Run());
        }

        [MenuItem(ReactiveGeometryDemoUtility.MenuRoot + "Phase 9/Join Capacity Sweep")]
        private static void JoinMenu() => Debug.Log(Join());

        public const string PlayerPath = "Builds/CapacitySweep/CapacitySweep.app";

        [MenuItem(ReactiveGeometryDemoUtility.MenuRoot + "Phase 9/Build Capacity Sweep Player (macOS)")]
        private static void BuildPlayerMenu() => Debug.Log(BuildPlayer());

        /// <summary>
        /// Builds the scene <c>Sweep</c> alone as a macOS player, not a development build (D7):
        /// a player's frame rate is the one that counts. Run it with
        /// <c>-capacityOut &lt;folder&gt; -screen-width 1920 -screen-height 1080 -screen-fullscreen 0</c>;
        /// it reads <c>settings.txt</c> there, writes <c>frame.csv</c> and quits. The active build
        /// target is put back.
        /// </summary>
        public static string BuildPlayer()
        {
            BuildTarget previous = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup previousGroup = BuildPipeline.GetBuildTargetGroup(previous);
            Directory.CreateDirectory(Path.GetDirectoryName(PlayerPath));
            try
            {
                UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { SweepScenePath },
                    locationPathName = PlayerPath,
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                });
                UnityEditor.Build.Reporting.BuildSummary s = report.summary;
                string messages = string.Join("\n", report.steps.SelectMany(step => step.messages)
                    .Where(m => m.type == LogType.Error || m.type == LogType.Exception).Select(m => m.content).Take(20));
                return string.Format(CultureInfo.InvariantCulture, "Capacity sweep player: {0}, {1:F1} MB, {2:F0} s, {3} errors, at {4}\n{5}",
                    s.result, s.totalSize / (1024.0 * 1024.0), s.totalTime.TotalSeconds, s.totalErrors, Path.GetFullPath(PlayerPath), messages);
            }
            finally
            {
                if (EditorUserBuildSettings.activeBuildTarget != previous)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(previousGroup, previous);
            }
        }

        /// <summary>
        /// Starts the sweep at <paramref name="stepRate"/> steps a second and
        /// <paramref name="subSteps"/> wave sub-steps; returns at once. Either pass can be left out.
        /// </summary>
        public static string Run(int stepRate = 60, int subSteps = 2, bool geometry = true, bool frameRate = true,
            bool remedies = true, bool reading = true)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Leave Play Mode first.";
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, CapacitySweepRunner.SettingsFile),
                $"stepRate={stepRate}\nsubSteps={subSteps}\nremedies={(remedies ? 1 : 0)}\nreading={(reading ? 1 : 0)}\n");
            File.Delete(Path.Combine(Folder, "frontier.md"));
            File.Delete(Path.Combine(Folder, CapacitySweepRunner.DoneFile));
            if (geometry)
            {
                TestRunnerApi api = ScriptableObject.CreateInstance<TestRunnerApi>();
                api.RegisterCallbacks(new GeometryCallbacks(api, frameRate));
                api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode, categoryNames = new[] { Category } }));
                return $"Capacity sweep started at {stepRate} steps a second, {subSteps} sub-steps: the geometry pass.";
            }
            if (frameRate)
            {
                EditorApplication.delayCall += StartFrameRate;
                return $"Capacity sweep started at {stepRate} steps a second, {subSteps} sub-steps: the frame-rate pass.";
            }
            return Join();
        }

        private sealed class GeometryCallbacks : ICallbacks
        {
            private readonly TestRunnerApi _api;
            private readonly bool _frameRate;

            public GeometryCallbacks(TestRunnerApi api, bool frameRate)
            {
                _api = api;
                _frameRate = frameRate;
            }

            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                _api.UnregisterCallbacks(this);
                Debug.Log($"Capacity sweep: the geometry pass finished, {result.PassCount} passed, {result.FailCount} failed, " +
                    $"{result.SkipCount} skipped.");
                if (_frameRate)
                    EditorApplication.delayCall += StartFrameRate;
                else
                    Debug.Log(Join());
            }
        }

        private static void StartFrameRate()
        {
            if (!File.Exists(SweepScenePath))
            {
                Debug.LogError($"Capacity sweep: no scene at {SweepScenePath}; run Phase 9 > Create Sweep Scene. Joining the geometry pass alone.");
                Debug.Log(Join());
                return;
            }
            EditorSceneManager.OpenScene(SweepScenePath);
            SessionState.SetBool(PendingKey, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            Debug.Log(Join());
        }

        private readonly struct Point
        {
            public readonly int Spheres;
            public readonly double Median;
            public readonly bool Within;
            public readonly bool Void;
            public readonly string[] Cells;

            public Point(int spheres, double median, bool within, bool isVoid, string[] cells)
            {
                Spheres = spheres;
                Median = median;
                Within = within;
                Void = isVoid;
                Cells = cells;
            }

            public double Number(int index) =>
                index < Cells.Length && double.TryParse(Cells[index], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    ? value
                    : double.NaN;
        }

        // Columns of frame.csv (CapacitySweepRunner).
        private const int FrameMean = 9, FrameStepped = 10, FrameWithin = 15, FrameVoid = 16;

        /// <summary>
        /// Joins the two passes for the settings in the folder: for each size, the largest count
        /// within 5 ms of geometry, within a 10 ms median frame, the smaller and which broke first.
        /// </summary>
        public static string Join()
        {
            (int stepRate, int subSteps) = CapacitySweepRunner.ReadSettings(Path.Combine(Folder, CapacitySweepRunner.SettingsFile));
            Dictionary<int, List<Point>> geometry = ReadPoints(Path.Combine(Folder, "geometry.csv"), stepRate, subSteps,
                spheres: 5, median: 6, within: 10, isVoid: -1);
            Dictionary<int, List<Point>> frames = ReadPoints(Path.Combine(Folder, CapacitySweepRunner.FrameFile), stepRate, subSteps,
                spheres: 5, median: 6, within: FrameWithin, isVoid: FrameVoid);
            int cap = ContactStage.MaximumCapacity;
            bool frameVoid = frames.Values.SelectMany(p => p).Any(p => p.Void);

            StringBuilder csv = new("step_rate,sub_steps,frequency,vertices,triangles,spheres_at_5ms,spheres_at_100fps,frontier,first_to_break," +
                "geometry_ms_at_frontier,frame_point,frame_median_ms,frame_mean_ms,frame_stepped_median_ms\n");
            StringBuilder md = new();
            string settingsPath = Path.Combine(Folder, CapacitySweepRunner.SettingsFile);
            bool remedies = CapacitySweepRunner.ReadSwitch(settingsPath, "remedies"), reading = CapacitySweepRunner.ReadSwitch(settingsPath, "reading");
            md.AppendLine($"# Capacity sweep: {stepRate} steps a second, {subSteps} wave sub-steps, " +
                $"{(remedies ? "remedies" : "no remedies")}, {(reading ? "touches read" : "touches not read")}");
            md.AppendLine();
            md.AppendLine($"Sphere capacity {cap}, triangle cap {ContactStage.MaximumTriangles}. Budgets: {GeometryBudget} ms of geometry " +
                $"(one frame with one step), a median frame of {CapacitySweepRunner.BudgetMilliseconds} ms.");
            md.AppendLine();
            md.AppendLine("Geometry ms: one frame with one step at the frontier. Frame: at the smallest count measured in the frame-rate " +
                "pass at or above the frontier, its median frame, its mean (1000 / frames a second) and the median of the frames that step.");
            md.AppendLine();
            md.AppendLine("| Vertices | Triangles | Spheres at 5 ms | Spheres at 100 fps | Frontier | First to break | Geometry ms | Frame at | Median | Mean | Stepping |");
            md.AppendLine("| ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: |");
            foreach (int frequency in CapacitySweepRunner.Frequencies)
            {
                int vertices = 10 * frequency * frequency + 2, triangles = 20 * frequency * frequency;
                geometry.TryGetValue(frequency, out List<Point> g);
                frames.TryGetValue(frequency, out List<Point> f);
                if (g == null && f == null) continue;
                int atGeometry = Largest(g), atFrame = Largest(f);
                bool hasGeometry = g != null, hasFrame = f != null && !frameVoid;
                int frontier = hasGeometry && hasFrame ? Math.Min(atGeometry, atFrame) : hasGeometry ? atGeometry : atFrame;
                string breaks = FirstToBreak(hasGeometry, hasFrame, atGeometry, atFrame, cap);
                double geometryMs = At(g, frontier);
                Point? framePoint = AtOrAbove(f, frontier);
                double frameMedian = framePoint?.Median ?? double.NaN, frameMean = framePoint?.Number(FrameMean) ?? double.NaN,
                    frameStepped = framePoint?.Number(FrameStepped) ?? double.NaN;
                csv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9:F3},{10},{11:F3},{12:F3},{13:F3}",
                    stepRate, subSteps, frequency, vertices, triangles, hasGeometry ? atGeometry.ToString() : "",
                    f != null ? atFrame.ToString() : "", frontier, breaks, geometryMs, framePoint?.Spheres.ToString() ?? "",
                    frameMedian, frameMean, frameStepped));
                md.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0:N0} | {1:N0} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | {9} | {10} |",
                    vertices, triangles, hasGeometry ? atGeometry.ToString() : "-",
                    f == null ? "-" : frameVoid ? $"{atFrame} (void)" : atFrame.ToString(), frontier, breaks, Ms(geometryMs),
                    framePoint?.Spheres.ToString() ?? "-", Ms(frameMedian), Ms(frameMean), Ms(frameStepped)));
            }
            md.AppendLine();
            string empty = Path.Combine(Folder, CapacitySweepRunner.EmptyFile);
            if (File.Exists(empty))
                md.AppendLine("Frame-rate pass: " + File.ReadAllText(empty).Trim().Replace("\n", " ") + ".");
            if (frameVoid)
                md.AppendLine("The Editor's frame rates are void: only a player's count (plan §5.3).");
            md.AppendLine();
            md.AppendLine("Conditions: geometry `" + LastConditions(Path.Combine(Folder, "geometry.csv")) + "`; frame rate `" +
                LastConditions(Path.Combine(Folder, CapacitySweepRunner.FrameFile)) + "`.");
            File.WriteAllText(Path.Combine(Folder, "frontier.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(Folder, "frontier.md"), md.ToString());
            return $"Capacity sweep joined: {Path.GetFullPath(Path.Combine(Folder, "frontier.md"))}";
        }

        private static string FirstToBreak(bool hasGeometry, bool hasFrame, int atGeometry, int atFrame, int cap)
        {
            bool geometryAtCap = hasGeometry && atGeometry >= cap, frameAtCap = hasFrame && atFrame >= cap;
            if ((!hasGeometry || geometryAtCap) && (!hasFrame || frameAtCap)) return "the sphere cap";
            if (!hasFrame) return "5 ms (no frame rate)";
            if (!hasGeometry) return "100 fps (no geometry)";
            if (atGeometry < atFrame) return "5 ms";
            if (atFrame < atGeometry) return "100 fps";
            return "5 ms and 100 fps";
        }

        private static string Ms(double value) =>
            double.IsNaN(value) ? "-" : value.ToString("F2", CultureInfo.InvariantCulture);

        private static Point? AtOrAbove(List<Point> points, int spheres)
        {
            if (points == null) return null;
            Point? best = null;
            foreach (Point point in points)
                if (point.Spheres >= spheres && (best == null || point.Spheres < best.Value.Spheres))
                    best = point;
            return best;
        }

        private static int Largest(List<Point> points) =>
            points == null ? 0 : points.Where(p => p.Within).Select(p => p.Spheres).DefaultIfEmpty(0).Max();

        private static double At(List<Point> points, int spheres)
        {
            if (points == null) return double.NaN;
            foreach (Point point in points)
                if (point.Spheres == spheres)
                    return point.Median;
            return double.NaN;
        }

        private static Dictionary<int, List<Point>> ReadPoints(string path, int stepRate, int subSteps,
            int spheres, int median, int within, int isVoid)
        {
            Dictionary<int, List<Point>> points = new();
            if (!File.Exists(path)) return points;
            string rate = stepRate.ToString(CultureInfo.InvariantCulture), sub = subSteps.ToString(CultureInfo.InvariantCulture);
            foreach (string line in File.ReadLines(path).Skip(1))
            {
                string[] cells = line.Split(',');
                if (cells.Length <= within || cells[0] != rate || cells[1] != sub) continue;
                if (!int.TryParse(cells[2], out int frequency) || !int.TryParse(cells[spheres], out int count)) continue;
                double.TryParse(cells[median], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms);
                if (!points.TryGetValue(frequency, out List<Point> list))
                    points[frequency] = list = new List<Point>();
                list.RemoveAll(p => p.Spheres == count);
                list.Add(new Point(count, ms, cells[within] == "1", isVoid >= 0 && cells.Length > isVoid && cells[isVoid] == "1", cells));
            }
            return points;
        }

        private static string LastConditions(string path)
        {
            if (!File.Exists(path)) return "none";
            string last = File.ReadLines(path).LastOrDefault() ?? "";
            int quote = last.IndexOf('"');
            return quote < 0 ? "none" : last.Substring(quote).Trim('"');
        }
    }
}
