using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Midi.Channels;
using Sonosthesia.Midi.Demos;
using Sonosthesia.Midi.Ports;
using Sonosthesia.Midi.Tests;
using Sonosthesia.Testing;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.Midi.Demos.Editor.MidiPhase1Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Midi.SceneTests
{
    /// <summary>
    /// The scene tests of MIDI Phase 1 (plan §5.5, M7). Each opens its scene additively, puts the
    /// hub (if any) on a manual clock, gives the pattern a manual MIDI clock and drives every
    /// component frame by frame at 60 frames per second, as Play Mode would. No port is opened:
    /// the scenes' ports name none. A scene that has not been generated, or that is open in the
    /// Editor, is reported as ignored.
    /// </summary>
    public sealed class MidiSceneTests
    {
        private const double Frame = 1.0 / 60.0;
        private Scene _scene;
        private readonly List<Object> _made = new();
        private readonly ManualMidiClock _clock = new();
        private double _time;
        private ControlChannelHub _hub;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
            _log = null;
            _logged = null;
            _loggedTotal = 0;
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private void Open(string name)
        {
            string path = Builder.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/MIDI/Phase 1/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        private ControlChannel Channel(string name)
        {
            Assert.That(_hub.TryGetChannel(name, out ControlChannel channel), Is.True, $"the hub declares '{name}'");
            return channel;
        }

        /// <summary>Puts the scene on manual clocks from time 10 s, the pattern started then.</summary>
        private void Start()
        {
            _time = 10.0;
            _clock.Now = MidiTime.FromSeconds(_time);
            _hub = All<ControlChannelHub>().FirstOrDefault();
            if (_hub != null)
            {
                Assert.That(_hub.Problems, Is.Empty, () => string.Join("\n", _hub.Problems));
                _hub.ClockMode = ChannelClockMode.Manual;
                _hub.ManualTime = _time;
            }
            foreach (MidiPatternInput pattern in All<MidiPatternInput>())
            {
                pattern.UseClock(_clock);
                pattern.Play();
            }
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
            foreach (Camera camera in All<Camera>())
            {
                RenderTexture target = new(1600, 900, 24);
                _made.Add(target);
                camera.targetTexture = target;
            }
        }

        /// <summary>One frame: inputs gather anew, sources write, the hub steps, the displays follow.</summary>
        private void Step()
        {
            _time += Frame;
            _clock.Now = MidiTime.FromSeconds(_time);
            MidiInputComponent.AdvanceEditFrame();
            if (_hub != null) _hub.ManualTime = _time;
            foreach (MidiNoteSource source in _sources) source.Tick();
            foreach (PointerChannelSource source in _pointers) source.Tick();
            foreach (MidiNoteOutput output in _outputs) output.Refresh();
            foreach (StreamPool pool in _pools) pool.Refresh();
            if (_hub != null) _hub.StepManual(_time);
            foreach (MidiKeysDisplay display in _keys) display.Tick();
            foreach (MpeNoteDisplay display in _mpe) display.Tick((float)Frame);
            if (_log != null) Log();
        }

        private MidiNoteSource[] _sources;
        private PointerChannelSource[] _pointers;
        private MidiNoteOutput[] _outputs;
        private StreamPool[] _pools;
        private MidiKeysDisplay[] _keys;
        private MpeNoteDisplay[] _mpe;
        private List<MidiMessage> _log;
        private MidiOutputMonitor _logged;
        private long _loggedTotal;

        /// <summary>Keeps every message the monitor recorded since the last frame (only where a test asks: it allocates).</summary>
        private void Log()
        {
            long fresh = _logged.Total - _loggedTotal;
            _loggedTotal = _logged.Total;
            Assert.That(fresh, Is.LessThanOrEqualTo(_logged.RecentCount), "more sent in a frame than the monitor keeps");
            for (int i = _logged.RecentCount - (int)fresh; i < _logged.RecentCount; i++) _log.Add(_logged.Recent(i).Message);
        }

        private void Gather()
        {
            _sources = All<MidiNoteSource>();
            _pointers = All<PointerChannelSource>();
            _outputs = All<MidiNoteOutput>();
            _pools = All<StreamPool>();
            _keys = All<MidiKeysDisplay>();
            _mpe = All<MpeNoteDisplay>();
        }

        private void RunFor(double seconds)
        {
            double end = _time + seconds;
            while (_time + Frame <= end + 1e-9) Step();
        }

        private void OpenAndStart(string name)
        {
            Open(name);
            Gather();
            Start();
        }

        // ------------------------------------------------------------------ every scene

        private static bool FromMidi(Component component) =>
            component.GetType().Namespace?.StartsWith("Sonosthesia.Midi", StringComparison.Ordinal) == true;

        private static bool FromChannels(Component component) =>
            component.GetType().Namespace?.StartsWith("Sonosthesia.Channels", StringComparison.Ordinal) == true;

        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void OnlyMidiAndChannelsComponents_AndNoProblem(string name)
        {
            Open(name);
            bool usesChannels = name is Builder.NotesAsStreams or Builder.PadToNotes or Builder.Through;
            List<string> foreign = new();
            foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
            {
                Assert.That(behaviour, Is.Not.Null, "a missing script");
                bool sonosthesia = behaviour.GetType().Namespace?.StartsWith("Sonosthesia", StringComparison.Ordinal) == true;
                if (sonosthesia && !FromMidi(behaviour) && !(usesChannels && FromChannels(behaviour)))
                    foreign.Add($"{behaviour.name}: {behaviour.GetType().FullName}");
            }
            Assert.That(foreign, Is.Empty, usesChannels ? "MIDI and Control Channels only" : "MIDI only: no hub, no channel");

            foreach (MidiPortInput port in All<MidiPortInput>())
                Assert.That(port.PortName, Is.Empty, "a scene names no port: the pattern plays");
            foreach (MidiPortOutput port in All<MidiPortOutput>())
                Assert.That(port.PortName, Is.Empty);
            foreach (MidiInputSwitch inputSwitch in All<MidiInputSwitch>())
                Assert.That(inputSwitch.Inputs.Select(i => i.GetType()), Is.EqualTo(new[] { typeof(MidiPortInput), typeof(MidiPatternInput) }),
                    "the port first, the pattern when no port is open");
            foreach (MidiSceneStatus status in All<MidiSceneStatus>())
                Assert.That(status.Caption, Does.StartWith(name));

            ControlChannelHub hub = All<ControlChannelHub>().FirstOrDefault();
            if (hub != null) Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
            foreach (MidiNoteSource source in All<MidiNoteSource>())
            {
                source.Tick();
                Assert.That(source.Problem, Is.Null, source.name);
            }
            foreach (MidiNoteOutput output in All<MidiNoteOutput>())
            {
                output.Refresh();
                Assert.That(output.Problem, Is.Null, output.name);
            }
            foreach (StreamPool pool in All<StreamPool>())
            {
                pool.Refresh();
                Assert.That(pool.Problem, Is.Null, pool.name);
            }
            foreach (PointerChannelSource source in All<PointerChannelSource>())
            {
                source.Tick();
                Assert.That(source.Problem, Is.Null, source.name);
            }
        }

        // ------------------------------------------------------------------ 1 Monitor

        [Test]
        public void Monitor_KeysLightAndChannelsShowBendPressureAndModulation()
        {
            OpenAndStart(Builder.Monitor);
            MidiKeysDisplay keys = One<MidiKeysDisplay>();

            RunFor(0.3);
            Assert.That(keys.Held, Is.EqualTo(3), "the first chord");
            Assert.That(keys.LevelOf(48), Is.GreaterThan(0f));
            Assert.That(keys.LevelOf(49), Is.Zero);
            RunFor(0.3);
            Assert.That(keys.LevelOf(72), Is.GreaterThan(0f), "the line on channel 2");
            // Read after the frames: reading it first would gather a frame the display never sees.
            Assert.That(One<MidiInputSwitch>().Chosen, Is.TypeOf<MidiPatternInput>(), "no port: the pattern");

            int maxHeld = 0;
            float maxBend = 0f, maxModulation = 0f, maxPressure = 0f, maxPoly = 0f;
            for (int frame = 0; frame < 8 * 60; frame++)
            {
                Step();
                maxHeld = Math.Max(maxHeld, keys.Held);
                maxBend = Math.Max(maxBend, keys.BendOf(1));
                maxModulation = Math.Max(maxModulation, keys.ControlOf(0));
                maxPressure = Math.Max(maxPressure, keys.PressureOf(1));
                maxPoly = Math.Max(maxPoly, keys.LevelOf(84));
            }
            Assert.That(maxHeld, Is.GreaterThanOrEqualTo(4));
            Assert.That(maxBend, Is.EqualTo(1f).Within(0.01f), "bent up a whole tone, the top of its range of 2");
            Assert.That(maxModulation, Is.EqualTo(1f));
            Assert.That(maxPressure, Is.GreaterThan(0.9f));
            Assert.That(maxPoly, Is.GreaterThan(Mathf.Lerp(0.35f, 0.8f, 0.7f) + 0.15f), "polyphonic pressure brightens the held key");
        }

        // ------------------------------------------------------------------ 2 MPE Notes

        [Test]
        public void MpeNotes_EachNoteHasItsObjectMovedByItsOwnBend()
        {
            OpenAndStart(Builder.MpeNotes);
            MpeNoteDisplay display = One<MpeNoteDisplay>();
            RunFor(1.5);
            Assert.That(display.Decoder.Count, Is.EqualTo(3));
            Assert.That(display.Shown, Is.EqualTo(3));
            MidiNote[] notes = display.Decoder.Notes.ToArray();
            Assert.That(notes.Select(n => n.Channel), Is.EqualTo(new[] { 1, 2, 3 }), "members 2 to 4");
            Assert.That(notes.Select(n => n.Role), Is.All.EqualTo(MpeChannelRole.LowerMember));
            Vector3 low = display.MarkerOf(notes[0].Id).transform.position;
            RunFor(1.2);
            MidiNote low2 = display.Decoder.Notes.ToArray().First(n => n.Id == notes[0].Id);
            Assert.That(low2.Bend, Is.GreaterThan(3f), "the low C glides up to a fifth");
            Assert.That(display.MarkerOf(low2.Id).transform.position.x, Is.GreaterThan(low.x + 0.5f));
            MidiNote other = display.Decoder.Notes.ToArray().First(n => n.Key == 60);
            Assert.That(other.Bend, Is.LessThan(0f), "while the middle C glides down: its own bend");
            RunFor(6.0);
            Assert.That(display.Unshown, Is.Zero);
        }

        // ------------------------------------------------------------------ 3 Notes As Streams

        [Test]
        public void NotesAsStreams_EachNoteIsAStreamWithItsValues()
        {
            OpenAndStart(Builder.NotesAsStreams);
            ControlChannel notes = Channel("notes");
            ChannelSchema schema = notes.Schema;
            RunFor(1.5);
            Assert.That(notes.LiveCount, Is.EqualTo(3));
            StreamView[] live = notes.ActiveStrands.ToArray().Select(notes.View).Where(v => v.IsLive).OrderBy(v => v.Id).ToArray();
            Assert.That(live.Select(v => v.GetFloat(schema.GetHandle("pitch"))), Is.EqualTo(new[] { 48f, 60f, 64f }));
            Assert.That(live.Select(v => v.GetId(schema.GetHandle("channel"))), Is.EqualTo(new[] { 2, 3, 4 }));
            Assert.That(live[0].GetFloat(schema.GetHandle("bend")), Is.GreaterThan(0.5f));
            Assert.That(live[2].GetFloat(schema.GetHandle("slide")), Is.LessThan(0.9f).And.GreaterThan(0.2f));
            RunFor(8.0);
            Assert.That(notes.Counters.Begun, Is.EqualTo(6 + 3), "six notes a loop");
            Assert.That(One<MidiNoteSource>().NotFollowed, Is.Zero);
        }

        // ------------------------------------------------------------------ 4 Pad To Notes

        [Test]
        public void PadToNotes_TouchesBecomeMpeNotesSent()
        {
            OpenAndStart(Builder.PadToNotes);
            MidiOutputMonitor monitor = One<MidiOutputMonitor>();
            ControlChannel notes = Channel("notes");
            // Every message sent, frame by frame: the monitor keeps only the last 64.
            _log = new List<MidiMessage>();
            _logged = monitor;
            RunFor(1.5);
            Assert.That(notes.LiveCount, Is.EqualTo(2), "two scripted fingers down");
            Assert.That(monitor.CountOf(MidiMessageKind.NoteOn), Is.EqualTo(2));
            Assert.That(monitor.Sounding, Is.EqualTo(2));
            Assert.That(_log.Take(5).Select(m => m.Controller), Is.EqualTo(new[] { 101, 100, 6, 101, 100 }), "the MPE configuration first");
            Assert.That(_log[2].Value, Is.EqualTo(15), "fifteen members");
            int[] channels = _log.Where(m => m.Kind == MidiMessageKind.NoteOn).Select(m => m.Channel).ToArray();
            Assert.That(channels.Distinct().Count(), Is.EqualTo(2), "a member channel each");
            Assert.That(channels, Is.All.InRange(1, 15));
            Assert.That(monitor.CountOf(MidiMessageKind.PitchBend), Is.GreaterThan(4), "the fingers glide: the notes bend");
            Assert.That(One<MidiKeysDisplay>().Held, Is.EqualTo(2));
            RunFor(4.3); // to 5.8 s: the last finger lifted at 5.5 s, the loop starts again at 6 s
            Assert.That(monitor.Sounding, Is.Zero, "every finger lifted, every note ended");
            Assert.That(monitor.CountOf(MidiMessageKind.NoteOn), Is.EqualTo(3));
        }
        // ------------------------------------------------------------------ 5 Through

        [Test]
        public void Through_NotesComeOutAFifthUp()
        {
            OpenAndStart(Builder.Through);
            MidiOutputMonitor monitor = One<MidiOutputMonitor>();
            ControlChannel input = Channel("in"), output = Channel("out");
            RunFor(1.5);
            Assert.That(output.LiveCount, Is.EqualTo(input.LiveCount).And.EqualTo(3));
            int[] keys = Enumerable.Range(0, monitor.RecentCount).Select(monitor.Recent)
                .Where(m => m.Message.Kind == MidiMessageKind.NoteOn).Select(m => m.Message.Key).ToArray();
            Assert.That(keys, Is.EqualTo(new[] { 55, 67, 71 }), "48, 60 and 64 a fifth up");

            // The pitch of a note out is its note in, a fifth up, bend included.
            ChannelFieldHandle inPitch = input.Schema.GetHandle("pitch"), outPitch = output.Schema.GetHandle("pitch");
            float[] pitchesIn = input.ActiveStrands.ToArray().Select(input.View).Where(v => v.IsLive)
                .Select(v => v.GetFloat(inPitch)).OrderBy(p => p).ToArray();
            float[] pitchesOut = output.ActiveStrands.ToArray().Select(output.View).Where(v => v.IsLive)
                .Select(v => v.GetFloat(outPitch)).OrderBy(p => p).ToArray();
            Assert.That(pitchesOut, Is.EqualTo(pitchesIn.Select(p => p + Builder.Transpose)).Within(1e-4f));

            RunFor(8.0);
            Assert.That(output.Counters.Begun, Is.EqualTo(input.Counters.Begun));
            Assert.That(monitor.CountOf(MidiMessageKind.NoteOn), Is.EqualTo(output.Counters.Begun));
            Assert.That(One<MidiNoteSource>().Decoder.UnmatchedEnds, Is.Zero);
        }

        // ------------------------------------------------------------------ allocation

        /// <summary>
        /// The scene's scripts (pattern, source, hub, map, output, pools, displays) over a thousand
        /// frames after a thousand of warm-up: 0 bytes. The status text is not in it: it runs in
        /// Play Mode only, twice a second.
        /// </summary>
        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void TheScenesScriptsAllocateNothingOverAThousandFrames(string name)
        {
            OpenAndStart(name);
            Action frames = () =>
            {
                for (int frame = 0; frame < 1000; frame++) Step();
            };
            frames();
            long gathered = All<MidiInputComponent>().Sum(i => i.Gathered);
            long bytes = AllocationProbe.SteadyAllocation(frames);
            long after = All<MidiInputComponent>().Sum(i => i.Gathered);
            MidiOutputMonitor monitor = All<MidiOutputMonitor>().FirstOrDefault();
            Assert.That(after > gathered || (monitor != null && monitor.Total > 0), Is.True, "MIDI moved while measured");
            MidiProbe.Report($"scene {name}: {bytes} bytes over 1000 frames after 1000 frames of warm-up");
            Assert.That(bytes, Is.Zero);
        }
    }
}
