using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.PlayModeTests
{
    /// <summary>
    /// Plays each Reactive Geometry demo scene (Phase 7, plan §5.3): 30 frames, the scene's
    /// action from <see cref="ReactiveGeometryDemoCatalogue"/>, 30 more frames, then one
    /// readback of every host's live positions. They must be finite, and differ from the rest
    /// positions where the scene is meant to move and not where it is not. The Phase 1 to 3
    /// controllers must have bound their panel. Nothing may be logged above a plain message
    /// (the test framework fails an error by itself; warnings are collected here). Each case
    /// appends the largest displacement per host to
    /// <c>Temp/ReactiveGeometryScenes/playmode.txt</c>.
    /// </summary>
    public sealed class ReactiveGeometryScenePlayModeTests
    {
        private const int FramesBefore = 30;
        private const int FramesAfter = 30;
        /// <summary>A scene that moves displaces some vertex by at least this (object space).</summary>
        private const float MovedAtLeast = 1e-3f;
        /// <summary>A still scene displaces no vertex by more than this.</summary>
        private const float StillAtMost = 1e-5f;
        private const string ResultFile = "Temp/ReactiveGeometryScenes/playmode.txt";

        private static IEnumerable<TestCaseData> Scenes() =>
            ReactiveGeometryDemoCatalogue.Scenes.Select(scene =>
                new TestCaseData(scene).SetName($"Play_{scene.Path.Replace('/', '_')}").Returns(null));

        private readonly List<string> _logged = new();

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Log)
                _logged.Add($"{type}: {message}");
        }

        [UnityTest, TestCaseSource(nameof(Scenes))]
        public IEnumerator ScenePlaysAndMovesAsExpected(DemoScene demo)
        {
#if UNITY_EDITOR
            Assume.That(SystemInfo.supportsComputeShaders);
            if (!File.Exists(demo.AssetPath))
                Assert.Ignore($"{demo.AssetPath} does not exist.");
            if (demo.NeedsDemoTrack && !File.Exists(ReactiveGeometryDemoCatalogue.DemoTrackAnalysisPath))
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");

            _logged.Clear();
            Application.logMessageReceived += OnLog;
            try
            {
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    demo.AssetPath, new LoadSceneParameters(LoadSceneMode.Single));
                for (int frame = 0; frame < FramesBefore; frame++)
                    yield return null;

                if (demo.Panel)
                    Assert.That(ControllerBound(demo.Folder), Is.True, "the controller bound its panel");

                Perform(demo.Action);
                for (int frame = 0; frame < FramesAfter; frame++)
                    yield return null;
                if (demo.Action == DemoAction.ContactStrikes)
                    yield return new WaitForSecondsRealtime(ReactiveGeometryDemoCatalogue.ContactSeconds);
                if (demo.Action == DemoAction.PlayDemoTrack)
                {
                    var director = Object.FindAnyObjectByType<UnityEngine.Playables.PlayableDirector>();
                    double from = director.time;
                    yield return new WaitForSecondsRealtime(ReactiveGeometryDemoCatalogue.TrackSeconds);
                    Assert.That(director.state, Is.EqualTo(UnityEngine.Playables.PlayState.Playing), "the director plays");
                    _actionResult += string.Format(CultureInfo.InvariantCulture, "; played {0:0.00} s to {1:0.00} s", from, director.time);
                    Assert.That(director.time - from, Is.GreaterThan(ReactiveGeometryDemoCatalogue.TrackSeconds * 0.5), "the track advanced");
                }

                var report = new List<string>();
                var readings = new List<(string Name, float Displacement, int NotFinite)>();
                var contacts = new List<(string Name, ContactStatus Contact, SurfaceWaveStatus Wave, float LargestWave)>();
                foreach (DemoHost expected in demo.Hosts)
                {
                    GameObject host = GameObject.Find(expected.ObjectName);
                    Assert.That(host, Is.Not.Null, expected.ObjectName);
                    var renderer = host.GetComponent<ProceduralMeshRenderer>();
                    Assert.That(renderer.IsGenerated, Is.True, $"{expected.ObjectName}: generated");
                    float displacement = LargestDisplacement(renderer, out int notFinite);
                    readings.Add((expected.ObjectName, displacement, notFinite));
                    string contact = demo.Action == DemoAction.ContactStrikes ? "; " + ContactReading(renderer, contacts) : "";
                    report.Add(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:G6}\t{3}\t{4}\t{5}",
                        demo.Path, expected.ObjectName, displacement, demo.Moves ? "moves" : "still",
                        Status(renderer), _actionResult + contact));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(ResultFile)!);
                File.AppendAllLines(ResultFile, report);

                foreach ((string name, float displacement, int notFinite) in readings)
                {
                    Assert.That(notFinite, Is.Zero, $"{name}: live positions that are not finite");
                    if (demo.Moves)
                        Assert.That(displacement, Is.GreaterThanOrEqualTo(MovedAtLeast), $"{name}: moved");
                    else
                        Assert.That(displacement, Is.LessThanOrEqualTo(StillAtMost), $"{name}: still");
                }
                foreach ((string name, ContactStatus contact, SurfaceWaveStatus wave, float largestWave) in contacts)
                {
                    Assert.That(contact.Strikes, Is.GreaterThan(0u), $"{name}: strikes");
                    Assert.That(contact.Invalid, Is.Zero, $"{name}: spheres with values that are not finite");
                    Assert.That(wave.InvalidValueCount, Is.Zero, $"{name}: wave values that are not finite");
                    Assert.That(largestWave, Is.GreaterThan(0f), $"{name}: the wave holds something");
                }
                Assert.That(_logged, Is.Empty, "messages logged while the scene played");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        private static bool ControllerBound(string folder) => folder switch
        {
            "Phase1" => Object.FindAnyObjectByType<Phase1SceneController>() is { IsBound: true },
            "Phase2" => Object.FindAnyObjectByType<Phase2SceneController>() is { IsBound: true },
            "Phase3" => Object.FindAnyObjectByType<Phase3SceneController>() is { IsBound: true },
            _ => false
        };

        /// <summary>What the action returned, for the report: the event sequence numbers of the triggers.</summary>
        private string _actionResult = "";

        /// <summary>The host's simulation status, for the report, or "no simulation".</summary>
        private static string Status(ProceduralMeshRenderer renderer)
        {
            if (renderer.Simulation == null)
                return "no simulation";
            SimulationStatus status = renderer.ReadSimulationStatus();
            return string.Format(CultureInfo.InvariantCulture,
                "steps {0}, max displacement {1:G4}, max speed {2:G4}, invalid {3}",
                status.StepSequence, status.MaximumDisplacement, status.MaximumSpeed, status.InvalidValueCount);
        }

        private void Perform(DemoAction action)
        {
            _actionResult = "";
            switch (action)
            {
                case DemoAction.ControllerImpulse:
                    var controller = Object.FindAnyObjectByType<Phase2SceneController>();
                    Assert.That(controller, Is.Not.Null, "the Phase 2 controller");
                    controller.ApplyImpulse();
                    break;
                case DemoAction.PlayDemoTrack:
                    var played = Object.FindAnyObjectByType<UnityEngine.Playables.PlayableDirector>();
                    Assert.That(played, Is.Not.Null, "the director");
                    Assert.That(played.state, Is.EqualTo(UnityEngine.Playables.PlayState.Playing), "the scene's view started the director");
                    _actionResult = string.Format(CultureInfo.InvariantCulture, "initial time {0:0.00} s", played.initialTime);
                    break;
                case DemoAction.TriggerImpulseAndWave:
                    ImpulseWaveSource[] sources = Object.FindObjectsByType<ImpulseWaveSource>();
                    Assert.That(sources, Is.Not.Empty, "the sources to trigger");
                    foreach (ImpulseWaveSource source in sources)
                    {
                        uint impulse = source.TriggerImpulse();
                        uint wave = source.TriggerWave();
                        _actionResult += $"{source.name}: impulse {impulse}, wave {wave}, active {source.ActiveEventCount}; ";
                    }
                    break;
            }
        }

        /// <summary>
        /// The host's contact and wave counters, read back once at the end of a Phase 8 scene (the
        /// scene itself never reads back), and the largest value the wave holds.
        /// </summary>
        private static string ContactReading(ProceduralMeshRenderer renderer,
            List<(string, ContactStatus, SurfaceWaveStatus, float)> into)
        {
            var surface = renderer.GetComponent<ContactSurface>();
            Assert.That(surface, Is.Not.Null, $"{renderer.name}: a contact surface");
            Assert.That(surface.Stage, Is.Not.Null, $"{renderer.name}: contact running ({surface.Problem})");
            Assert.That(surface.Stage.Wave, Is.Not.Null, $"{renderer.name}: the wave the contact strikes");
            ContactStatus contact = surface.Stage.ReadStatus();
            SurfaceWaveStatus wave = surface.Stage.Wave.ReadStatus();
            GraphicsBuffer buffer = surface.Stage.Wave.Values;
            var values = new float[buffer.count * buffer.stride / sizeof(float)];
            buffer.GetData(values);
            float largest = 0f;
            foreach (float value in values)
                largest = Mathf.Max(largest, Mathf.Abs(value));
            into.Add((renderer.name, contact, wave, largest));
            return string.Format(CultureInfo.InvariantCulture,
                "strikes {0}, in contact {1}, resting {2}, limited {3}, invalid {4}, contact steps {5}, largest wave {6:G4}, wave invalid {7}",
                contact.Strikes, contact.InContact, contact.Resting, contact.SpeedLimited, contact.Invalid,
                contact.Steps, largest, wave.InvalidValueCount);
        }

        /// <summary>The largest distance between a live position and its rest position.</summary>
        private static float LargestDisplacement(ProceduralMeshRenderer renderer, out int notFinite)
        {
            int count = renderer.VertexCount;
            var live = new DynamicVertexData[count];
            renderer.Resource.Live.DynamicVertices.GetData(live);
            Assert.That(renderer.Resource.Attributes.TryGet(AttributeIds.RestPosition, out AttributeSet.Entry rest),
                Is.True, $"{renderer.name}: rest positions");
            var restPositions = new Vector3[count];
            rest.Buffer.GetData(restPositions);

            notFinite = 0;
            float largest = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 position = live[i].Position;
                if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z))
                {
                    notFinite++;
                    continue;
                }
                largest = Mathf.Max(largest, Vector3.Distance(position, restPositions[i]));
            }
            return largest;
        }

        /// <summary>One vertex of the host's live stream 0: position and normal (object space).</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct DynamicVertexData
        {
            public Vector3 Position;
            public Vector3 Normal;
        }
    }
}
