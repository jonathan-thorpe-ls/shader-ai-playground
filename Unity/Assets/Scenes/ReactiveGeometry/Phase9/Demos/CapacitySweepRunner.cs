using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The frame-rate pass of the capacity sweep (Reactive Geometry Phase 9, plan §5.3, D7, D8): in
    /// the scene <c>Sweep</c>, with vertical sync off and no frame-rate target, it first measures
    /// the scene with its host off (the empty-scene check), then for each size of the icosphere
    /// doubles the swarm from 16 spheres until the median frame passes 10 ms or the capacity is
    /// reached, and bisects to the nearest 8. Each point is 2 s to settle and 10 s measured, after
    /// the host has generated; no frame in which it changed something is measured. Each point is
    /// a line of <c>frame.csv</c> in its folder (the Editor's <c>Temp/ProcGeoCapacity</c>, or the
    /// player's <c>-capacityOut</c>); a point already there is not measured again. When done it
    /// writes <c>frame.done</c> and leaves Play Mode, or quits the player. Since M12 the settings'
    /// switches <c>remedies</c> and <c>reading</c> (both on by default) give the wave the scenes'
    /// remedies or Phase 8's bits, and put a listener on the surface's touches or none; they are
    /// named in each line's conditions.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    public sealed class CapacitySweepRunner : MonoBehaviour
    {
        public const string EditorFolder = "Temp/ProcGeoCapacity";
        public const string FrameFile = "frame.csv";
        public const string EmptyFile = "empty.txt";
        public const string DoneFile = "frame.done";
        public const string SettingsFile = "settings.txt";
        public const double BudgetMilliseconds = 10.0;
        public static readonly int[] Frequencies = { 16, 23, 32, 45, 64, 80 };
        /// <summary>The remedies as the scenes have them (the Phase 8 builder's <c>FootprintRings</c> and <c>Bending</c>).</summary>
        public const int RemedyRings = 4;
        public const float RemedyBending = 1f;

        /// <summary>The switches of the run, as its lines name them; touches read so far.</summary>
        public string Variant =>
            $"{(_remedies ? "remedies" : "no remedies")}, {(_reading ? $"touches read ({_touches.Began} so far)" : "touches not read")}";

        [SerializeField] private ProceduralMeshRenderer host;
        [SerializeField] private ContactSurface surface;
        [SerializeField] private ContactSphereSet set;
        [SerializeField, Min(0f)] private float settleSeconds = 2f;
        [SerializeField, Min(0.5f)] private float measureSeconds = 10f;
        [SerializeField, Tooltip("Leave Play Mode, or quit the player, when the sweep is done.")]
        private bool stopWhenDone = true;

        private readonly List<float> _frames = new(16384);
        private readonly List<float> _stepped = new(4096);
        private int _framesWithoutStep;
        private int _steps;
        private bool _remedies = true, _reading = true;
        private readonly TouchCount _touches = new();

        /// <summary>Counts the touches it is told of, without allocating.</summary>
        private sealed class TouchCount : IContactTouchListener
        {
            public long Began;
            public void TouchBegan(in ContactTouch touch) => Began++;
            public void TouchChanged(in ContactTouch touch) { }
            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason) { }
        }

        public bool Done { get; private set; }
        public string Status { get; private set; } = "starting";

        public ProceduralMeshRenderer Host { get => host; set => host = value; }
        public ContactSurface Surface { get => surface; set => surface = value; }
        public ContactSphereSet Set { get => set; set => set = value; }

        /// <summary>The folder the runner writes to: <c>-capacityOut &lt;folder&gt;</c>, or the Editor's.</summary>
        public static string OutputFolder
        {
            get
            {
                string[] arguments = Environment.GetCommandLineArgs();
                for (int i = 0; i < arguments.Length - 1; i++)
                    if (arguments[i] == "-capacityOut")
                        return arguments[i + 1];
                return Application.isEditor ? EditorFolder : Path.Combine(Application.persistentDataPath, "ProcGeoCapacity");
            }
        }

        private IEnumerator Start()
        {
            if (host == null || surface == null || set == null)
            {
                Status = "the runner needs its host, surface and set";
                Debug.LogError($"{nameof(CapacitySweepRunner)}: {Status}.", this);
                yield break;
            }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            string folder = OutputFolder;
            Directory.CreateDirectory(folder);
            string framePath = Path.Combine(folder, FrameFile);
            if (!File.Exists(framePath))
                File.WriteAllText(framePath, "step_rate,sub_steps,frequency,vertices,triangles,spheres,median_ms,p95_ms,max_ms," +
                    "mean_ms,stepped_median_ms,frames,steps_per_frame,frames_without_step,strikes,within,void,screen,conditions\n");
            (int stepRate, int subSteps) = ReadSettings(Path.Combine(folder, SettingsFile));
            _remedies = ReadSwitch(Path.Combine(folder, SettingsFile), "remedies");
            _reading = ReadSwitch(Path.Combine(folder, SettingsFile), "reading");
            if (_reading) surface.AddTouchListener(_touches);

            // The empty-scene check: the host off, the camera and the light alone.
            Status = "measuring the empty scene";
            host.gameObject.SetActive(false);
            yield return Settle();
            yield return Measure(false);
            double emptyMedian = Percentile(0.5);
            bool isVoid = emptyMedian > BudgetMilliseconds;
            File.WriteAllText(Path.Combine(folder, EmptyFile), string.Format(CultureInfo.InvariantCulture,
                "empty scene: median {0:F2} ms, 95th percentile {1:F2}, worst {2:F2}, {3} frames, {4}; {5}\n{6}\n",
                emptyMedian, Percentile(0.95), Percentile(1.0), _frames.Count, ScreenSize, Conditions,
                isVoid ? "void: the empty scene alone is under 100 frames a second here" : "valid"));
            host.gameObject.SetActive(true);

            int cap = ContactStage.MaximumCapacity;
            foreach (int frequency in Frequencies)
            {
                Dictionary<int, bool> results = Read(framePath, stepRate, subSteps, frequency);
                while (true)
                {
                    int? next = CapacitySweepSearch.Next(results, cap);
                    if (next == null) break;
                    int spheres = next.Value;
                    Status = $"frequency {frequency}, {spheres} spheres";
                    Configure(frequency, spheres, stepRate, subSteps);
                    float waited = 0f;
                    while (!Ready(spheres) && waited < 10f)
                    {
                        waited += Time.unscaledDeltaTime;
                        yield return null;
                    }
                    if (!Ready(spheres))
                    {
                        Debug.LogError($"{nameof(CapacitySweepRunner)}: frequency {frequency}, {spheres} spheres not ready: " +
                            $"{host.GenerationError} {surface.Problem}", this);
                        results[spheres] = false;
                        continue;
                    }
                    yield return Settle();
                    uint strikesBefore = surface.Stage.ReadStatus().Strikes;
                    yield return null; // the frame of the readback is not measured
                    yield return Measure(true);
                    uint strikes = surface.Stage.ReadStatus().Strikes - strikesBefore;
                    double median = Percentile(0.5);
                    bool within = median <= BudgetMilliseconds;
                    results[spheres] = within;
                    File.AppendAllText(framePath, string.Format(CultureInfo.InvariantCulture,
                        "{0},{1},{2},{3},{4},{5},{6:F3},{7:F3},{8:F3},{9:F3},{10:F3},{11},{12:F3},{13},{14},{15},{16},{17},\"{18}\"\n",
                        stepRate, subSteps, frequency, 10 * frequency * frequency + 2, 20 * frequency * frequency, spheres,
                        median, Percentile(0.95), Percentile(1.0), Mean(), SteppedMedian(), _frames.Count,
                        (double)_steps / Math.Max(1, _frames.Count), _framesWithoutStep, strikes, within ? 1 : 0, isVoid ? 1 : 0,
                        ScreenSize, Variant + "; " + Conditions));
                }
            }

            File.WriteAllText(Path.Combine(folder, DoneFile), Conditions + "\n");
            Status = "done";
            Done = true;
            if (stopWhenDone) Stop();
        }

        private void Configure(int frequency, int spheres, int stepRate, int subSteps)
        {
            SimulationParameters parameters = SimulationParameters.Nominal;
            parameters.fixedDeltaTime = 1f / stepRate;
            host.SetSimulationParameters(parameters);
            SurfaceWave wave = host.GetComponent<SurfaceWave>();
            if (wave != null)
            {
                SurfaceWaveSettings settings = wave.Settings;
                settings.subSteps = subSteps;
                settings.footprintRings = _remedies ? RemedyRings : 0;
                settings.bending = _remedies ? RemedyBending : 0f;
                wave.Settings = settings;
            }
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(frequency, 1f));
            surface.Capacity = spheres;
            set.Count = spheres;
        }

        private bool Ready(int spheres) =>
            host.IsGenerated && surface.Stage != null && surface.Stage.Capacity == spheres && surface.Stage.SphereCount == spheres;

        private IEnumerator Settle()
        {
            float settled = 0f;
            while (settled < settleSeconds)
            {
                settled += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private IEnumerator Measure(bool countSteps)
        {
            _frames.Clear();
            _stepped.Clear();
            _steps = 0;
            _framesWithoutStep = 0;
            yield return null; // the first delta spans the frame before the window
            // A frame's delta is the length of the frame before it, so it is paired with the
            // steps that frame took.
            int previousSteps = -1;
            float measured = 0f;
            while (measured < measureSeconds)
            {
                float delta = Time.unscaledDeltaTime;
                measured += delta;
                _frames.Add(delta * 1000f);
                if (countSteps)
                {
                    if (previousSteps > 0) _stepped.Add(delta * 1000f);
                    int steps = host.LastSimulationStepCount;
                    _steps += steps;
                    if (steps == 0) _framesWithoutStep++;
                    previousSteps = steps;
                }
                yield return null;
            }
        }

        private double Percentile(double fraction)
        {
            if (_frames.Count == 0) return double.NaN;
            float[] sorted = _frames.ToArray();
            Array.Sort(sorted);
            int index = Mathf.Clamp((int)Math.Ceiling(fraction * sorted.Length) - 1, 0, sorted.Length - 1);
            return sorted[index];
        }

        private double Mean()
        {
            double sum = 0;
            foreach (float frame in _frames) sum += frame;
            return _frames.Count == 0 ? double.NaN : sum / _frames.Count;
        }

        private double SteppedMedian()
        {
            if (_stepped.Count == 0) return double.NaN;
            float[] sorted = _stepped.ToArray();
            Array.Sort(sorted);
            return sorted[(sorted.Length - 1) / 2];
        }

        private static string ScreenSize => $"{Screen.width}x{Screen.height}";

        private static string Conditions =>
            $"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), Unity {Application.unityVersion}, " +
            $"{(Application.isEditor ? "Editor" : "player")}{(Debug.isDebugBuild ? " (development)" : "")}, " +
            $"{(Application.isFocused ? "focused" : "not focused")}";

        /// <summary>The step rate and sub-steps of the sweep: the settings file's, or 60 and 2.</summary>
        public static (int StepRate, int SubSteps) ReadSettings(string path)
        {
            int stepRate = 60, subSteps = 2;
            if (!File.Exists(path)) return (stepRate, subSteps);
            foreach (string line in File.ReadLines(path))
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

        private void OnDestroy()
        {
            if (surface != null) surface.RemoveTouchListener(_touches);
        }

        private static Dictionary<int, bool> Read(string path, int stepRate, int subSteps, int frequency)
        {
            Dictionary<int, bool> results = new();
            if (!File.Exists(path)) return results;
            string rate = stepRate.ToString(CultureInfo.InvariantCulture);
            string sub = subSteps.ToString(CultureInfo.InvariantCulture);
            string size = frequency.ToString(CultureInfo.InvariantCulture);
            foreach (string line in File.ReadLines(path).Skip(1))
            {
                string[] cells = line.Split(',');
                if (cells.Length < 16 || cells[0] != rate || cells[1] != sub || cells[2] != size) continue;
                if (int.TryParse(cells[5], out int spheres))
                    results[spheres] = cells[15] == "1";
            }
            return results;
        }

        private static void Stop()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>
    /// The search of the sweep (plan D8): double from 16 to the cap, then bisect to the nearest 8.
    /// The geometry pass has the same search in the package's tests, which cannot refer to a scene's
    /// assembly.
    /// </summary>
    public static class CapacitySweepSearch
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
            if (results[n]) return null;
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

        /// <summary>The largest count within the budget, or 0.</summary>
        public static int Largest(IReadOnlyDictionary<int, bool> results) =>
            results.Where(r => r.Value).Select(r => r.Key).DefaultIfEmpty(0).Max();
    }
}
