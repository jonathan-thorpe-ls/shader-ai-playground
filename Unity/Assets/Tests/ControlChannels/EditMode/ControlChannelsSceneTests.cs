using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using Sonosthesia.ControlChannels.Editor;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase1Builder;

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// The scene tests of Control Channels Phase 1 (plan §5.9, M9). Each opens its scene
    /// additively, puts the hub on a manual clock and drives the sources, pools and listeners
    /// frame by frame at 60 frames per second, as Play Mode would. A scene that has not been
    /// generated, or that is open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class ControlChannelsSceneTests
    {
        private const double Frame = 1.0 / 60.0;
        private Scene _scene;
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        private void Open(string name)
        {
            string path = Builder.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 1/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            _sequencers = All<ChannelSequencer>();
            _pointers = All<PointerChannelSource>();
            _pools = All<StreamPool>();
            _trails = All<StreamTrails>();
        }

        private ChannelSequencer[] _sequencers;
        private PointerChannelSource[] _pointers;
        private StreamPool[] _pools;
        private StreamTrails[] _trails;

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        private ControlChannelHub ManualHub()
        {
            ControlChannelHub hub = One<ControlChannelHub>();
            Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
            hub.ClockMode = ChannelClockMode.Manual;
            return hub;
        }

        private static ControlChannel Channel(ControlChannelHub hub, string name)
        {
            Assert.That(hub.TryGetChannel(name, out ControlChannel channel), Is.True, $"the hub declares '{name}'");
            return channel;
        }

        /// <summary>Plays sequencers once from <paramref name="start"/>, with the steps the scene holds.</summary>
        private static void PlayOnce(ControlChannelHub hub, double start, params ChannelSequencer[] sequencers)
        {
            hub.ManualTime = start;
            foreach (ChannelSequencer sequencer in sequencers)
            {
                sequencer.Configure(sequencer.ChannelName, sequencer.Steps.ToArray(), 0f, false);
                sequencer.Play();
            }
        }

        /// <summary>One frame: sources write, consumers follow the hubs, the hub steps.</summary>
        private void Step(ControlChannelHub hub, double time)
        {
            hub.ManualTime = time;
            foreach (ChannelSequencer sequencer in _sequencers) sequencer.Tick();
            foreach (PointerChannelSource source in _pointers) source.Tick();
            foreach (StreamPool pool in _pools) pool.Refresh();
            foreach (StreamTrails trails in _trails) trails.Refresh();
            hub.StepManual(time);
        }

        // ------------------------------------------------------------------ every scene

        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void NoComponentOfAnotherSonosthesiaPackage_AndNoProblem(string name)
        {
            Open(name);
            List<string> foreign = new();
            foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
            {
                Assert.That(behaviour, Is.Not.Null, "a missing script");
                if (!Allowed(behaviour)) foreign.Add($"{behaviour.name}: {behaviour.GetType().FullName}");
                if (behaviour is StreamPool pool && pool.Prefab != null)
                    foreign.AddRange(pool.Prefab.GetComponentsInChildren<MonoBehaviour>(true)
                        .Where(component => !Allowed(component))
                        .Select(component => $"{pool.Prefab.name} (prefab): {component.GetType().FullName}"));
            }
            Assert.That(foreign, Is.Empty, "rule 2: channels packages and the scene's own scripts only");

            ControlChannelHub hub = One<ControlChannelHub>();
            Assert.That(hub.Problems, Is.Empty, () => string.Join("\n", hub.Problems));
            foreach (StreamPool pool in All<StreamPool>())
            {
                pool.Refresh();
                Assert.That(pool.Problem, Is.Null, pool.name);
            }
            foreach (ChannelSequencer sequencer in All<ChannelSequencer>())
            {
                sequencer.Tick();
                Assert.That(sequencer.Problem, Is.Null, sequencer.name);
            }
            foreach (PointerChannelSource source in All<PointerChannelSource>())
            {
                source.Tick();
                Assert.That(source.Problem, Is.Null, source.name);
            }
            foreach (CollisionChannelSource source in All<CollisionChannelSource>())
            {
                source.Tick();
                Assert.That(source.Problem, Is.Null, source.name);
            }
        }

        private static bool Allowed(Component component)
        {
            string assembly = component.GetType().Assembly.GetName().Name;
            return !assembly.StartsWith("Sonosthesia") ||
                   assembly.StartsWith("Sonosthesia.Channels") ||
                   assembly.StartsWith("Sonosthesia.ControlChannels");
        }

        // ------------------------------------------------------------------ 1 Sequencer Lamps

        [Test]
        public void SequencerLamps_ALampPerStreamAtItsPitch_ExactTimes_NoneLitAfterTheLastTail()
        {
            Open(Builder.SequencerLamps);
            ControlChannelHub hub = ManualHub();
            ControlChannel notes = Channel(hub, "notes");
            StreamPool pool = One<StreamPool>();
            ChannelSequencer sequencer = One<ChannelSequencer>();
            SequencerStep[] steps = sequencer.Steps.ToArray();
            ChannelFieldHandle pitch = notes.Schema.GetHandle("pitch");

            const double start = 10.0;
            PlayOnce(hub, start, sequencer);
            List<double> begins = new(), ends = new();
            double last = start + steps.Max(s => s.start + s.length) + Builder.LampTail + 0.1;
            int checkedLamps = 0;
            for (int frame = 0; start + frame * Frame <= last; frame++)
            {
                Step(hub, start + frame * Frame);
                foreach (StrandEvent e in notes.Begun) begins.Add(e.Time);
                foreach (StrandEvent e in notes.Ended) ends.Add(e.Time);
                Assert.That(pool.InUse, Is.EqualTo(notes.InUse), "a lamp per strand in use");
                foreach (int strand in notes.ActiveStrands)
                {
                    GameObject lamp = pool.InstanceOf(strand);
                    Assert.That(lamp, Is.Not.Null);
                    Assert.That(lamp.activeSelf, Is.True);
                    StreamView view = notes.View(strand);
                    if (!view.IsLive) continue;
                    float x = Mathf.Lerp(Builder.LampFrom.x, Builder.LampTo.x,
                        Mathf.InverseLerp(Builder.LampPitches.x, Builder.LampPitches.y, view.GetFloat(pitch)));
                    Assert.That(lamp.transform.position.x, Is.EqualTo(x).Within(1e-4f), "placed by its pitch");
                    Assert.That(lamp.GetComponent<StreamGlow>().Level, Is.GreaterThan(0f), "lit while it lives");
                    checkedLamps++;
                }
            }

            Assert.That(checkedLamps, Is.GreaterThan(100));
            double[] expectedBegins = steps.Select(s => start + s.start).OrderBy(t => t).ToArray();
            double[] expectedEnds = steps.Select(s => start + s.start + s.length).OrderBy(t => t).ToArray();
            begins.Sort();
            ends.Sort();
            Assert.That(begins, Is.EqualTo(expectedBegins).Within(1e-6), "begins at the authored times, not the frames'");
            Assert.That(ends, Is.EqualTo(expectedEnds).Within(1e-6));
            Assert.That(notes.InUse, Is.EqualTo(0));
            Assert.That(pool.InUse, Is.EqualTo(0), "none lit after the last tail");
            Assert.That(pool.GetComponentsInChildren<StreamGlow>(false), Is.Empty, "every lamp put away");
        }

        // ------------------------------------------------------------------ 2 Pointer Pad

        [Test]
        public void PointerPad_ThreeScriptedFingers_ThreeMarkers_LinesStartAtTheFixedField()
        {
            Open(Builder.PointerPad);
            ControlChannelHub hub = ManualHub();
            ControlChannel pointer = Channel(hub, "pointer");
            StreamPool pool = One<StreamPool>();
            PointerChannelSource source = One<PointerChannelSource>();
            ScriptedPointerProvider script = One<ScriptedPointerProvider>();
            Camera camera = One<Camera>();
            RenderTexture target = new(1600, 900, 24);
            _made.Add(target);
            camera.targetTexture = target; // a known pixel size, whatever the Editor's windows
            script.Restart();

            ChannelFieldHandle startWorld = pointer.Schema.GetHandle("startWorld");
            ChannelFieldHandle world = pointer.Schema.GetHandle("world");
            ChannelFieldHandle id = pointer.Schema.GetHandle("pointer");
            Dictionary<long, Vector3> firstWorld = new();

            const double start = 10.0;
            for (int frame = 0; frame <= 90; frame++) // 1.5 s: the three fingers are down
            {
                Step(hub, start + frame * Frame);
                foreach (StrandEvent e in pointer.Begun)
                    firstWorld[e.Id.Value] = pointer.View(e.Strand).GetVector3(world);
            }
            Assert.That(source.Problem, Is.Null);
            Assert.That(script.UsingLive, Is.False, "no one touches during the test");
            Assert.That(pointer.LiveCount, Is.EqualTo(3), "three fingers, three streams");
            Assert.That(pool.InUse, Is.EqualTo(3), "three markers");

            List<int> ids = new();
            foreach (int strand in pointer.ActiveStrands)
            {
                StreamView view = pointer.View(strand);
                ids.Add(view.GetId(id));
                GameObject marker = pool.InstanceOf(strand);
                Assert.That(Vector3.Distance(marker.transform.position, view.GetVector3(world) + new Vector3(0f, 0.2f, 0f)), Is.LessThan(1e-4f),
                    "the marker is at the finger");
                LineRenderer line = marker.GetComponent<StreamLine>().Line;
                Assert.That(line.enabled, Is.True);
                Assert.That(Vector3.Distance(line.GetPosition(0), view.GetVector3(startWorld) + Builder.LineLift), Is.LessThan(1e-4f),
                    "the line starts where the fixed field says");
                Assert.That(Vector3.Distance(view.GetVector3(startWorld), firstWorld[view.Id.Value]), Is.LessThan(1e-4f),
                    "the fixed field holds where the finger first touched");
                Assert.That(Vector3.Distance(line.GetPosition(1), view.GetVector3(world) + Builder.LineLift), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(view.GetVector3(startWorld), view.GetVector3(world)), Is.GreaterThan(0.05f), "the finger moved");
            }
            ids.Sort();
            Assert.That(ids, Is.EqualTo(new[] { 1001, 1002, 1003 }));
        }

        // ------------------------------------------------------------------ 3 Collisions (static part; Play Mode has the rest)

        [Test]
        public void Collisions_TheFloorWritesTheChannel_AndTheDropperHasItsBalls()
        {
            Open(Builder.Collisions);
            ControlChannelHub hub = ManualHub();
            ControlChannel collision = Channel(hub, "collision");
            Assert.That(collision.Schema.Name, Is.EqualTo(ChannelSchemas.CollisionName));
            Assert.That(collision.Tail, Is.EqualTo(Builder.CollisionTail).Within(1e-6));
            CollisionChannelSource source = One<CollisionChannelSource>();
            Assert.That(source.ChannelName, Is.EqualTo("collision"));
            Assert.That(source.MaximumLength, Is.EqualTo(Builder.MaximumContact));
            Assert.That(One<BallDropper>().GetComponentsInChildren<Rigidbody>(true).Length, Is.EqualTo(Builder.BallCount));
            Assert.That(One<StreamPool>().Prefab.GetComponent<StreamBurst>(), Is.Not.Null);
        }

        // ------------------------------------------------------------------ 4 Limits And Growth

        [Test]
        public void LimitsAndGrowth_CountersMatchTheValuesWorkedOutByHand()
        {
            Open(Builder.LimitsAndGrowth);
            ControlChannelHub hub = ManualHub();
            ControlChannel refuse = Channel(hub, "refuse");
            ControlChannel oldest = Channel(hub, "steal-oldest");
            ControlChannel lowest = Channel(hub, "steal-lowest");
            ControlChannel grow = Channel(hub, "grow");
            ChannelSequencer[] sequencers = All<ChannelSequencer>();
            Assert.That(sequencers.Length, Is.EqualTo(4));

            const double start = 10.0;
            PlayOnce(hub, start, sequencers);
            int[] Lanes(ControlChannel channel)
            {
                ChannelFieldHandle lane = channel.Schema.GetHandle("lane");
                List<int> lanes = new();
                foreach (int strand in channel.ActiveStrands)
                    if (channel.View(strand).IsLive)
                        lanes.Add((int)channel.View(strand).GetFloat(lane));
                lanes.Sort();
                return lanes.ToArray();
            }

            int frame = 0;
            for (; start + frame * Frame <= start + 1.0; frame++)
                Step(hub, start + frame * Frame);
            // Wave A: six streams within 50 ms on four strands.
            Assert.That(Lanes(refuse), Is.EqualTo(new[] { 0, 1, 2, 3 }), "Refuse keeps the first four");
            Assert.That(Lanes(oldest), Is.EqualTo(new[] { 2, 3, 4, 5 }), "Steal Oldest keeps the last four");
            Assert.That(Lanes(lowest), Is.EqualTo(new[] { 0, 2, 4, 5 }), "Steal Lowest keeps the four highest levels (0.9, 0.8, 0.7, 0.3)");
            Assert.That(Lanes(grow), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5 }));
            Assert.That(grow.Capacity, Is.EqualTo(8), "grown once, from 4 to 8");

            for (; start + frame * Frame <= start + Builder.LimitsLoop; frame++)
                Step(hub, start + frame * Frame);
            // Wave B: forty streams within 400 ms.
            Assert.That((refuse.Counters.Begun, refuse.Counters.Refused, refuse.Counters.Stolen), Is.EqualTo((8L, 38L, 0L)),
                "Refuse: 4 + 4 begun, 2 + 36 refused");
            Assert.That((oldest.Counters.Begun, oldest.Counters.Refused, oldest.Counters.Stolen), Is.EqualTo((46L, 0L, 38L)),
                "Steal Oldest: all begun, 2 + 36 stolen");
            Assert.That((lowest.Counters.Begun, lowest.Counters.Refused, lowest.Counters.Stolen), Is.EqualTo((46L, 0L, 38L)),
                "Steal Lowest: all begun, 2 + 36 stolen");
            Assert.That((grow.Counters.Begun, grow.Counters.Refused, grow.Counters.Stolen), Is.EqualTo((46L, 0L, 0L)),
                "the fourth refuses nothing");
            Assert.That(grow.Capacity, Is.EqualTo(64), "4, 8, 16, 32, 64");
            Assert.That(grow.Counters.PeakInUse, Is.EqualTo(40));
            foreach (ControlChannel channel in new[] { refuse, oldest, lowest, grow })
            {
                Assert.That(channel.Counters.Dropped, Is.EqualTo(0), $"{channel.Name}: no frame held more begins than the pending list");
                Assert.That(channel.Counters.TailsCut, Is.EqualTo(0), channel.Name);
                Assert.That(channel.InUse, Is.EqualTo(0), channel.Name);
                Assert.That(channel.Counters.Begun, Is.EqualTo(channel.Counters.Ended), channel.Name);
            }
            Assert.That(refuse.Capacity, Is.EqualTo(4));
            foreach (StreamPool pool in All<StreamPool>())
                Assert.That(pool.InUse, Is.EqualTo(0), pool.name);
        }

        // ------------------------------------------------------------------ 5 Listener

        [Test]
        public void Listener_OneTrailPerBegin_NoneLeftAfterTheTails()
        {
            Open(Builder.Listener);
            ControlChannelHub hub = ManualHub();
            ControlChannel sparks = Channel(hub, "sparks");
            StreamTrails trails = One<StreamTrails>();
            ChannelSequencer sequencer = One<ChannelSequencer>();
            SequencerStep[] steps = sequencer.Steps.ToArray();

            const double start = 10.0;
            PlayOnce(hub, start, sequencer);
            trails.Refresh();
            int begunBefore = trails.Begun;
            int longest = 0;
            double last = start + steps.Max(s => s.start + s.length) + Builder.ListenerTail + 0.1;
            for (int frame = 0; start + frame * Frame <= last; frame++)
            {
                Step(hub, start + frame * Frame);
                Assert.That(trails.InUse, Is.EqualTo(sparks.InUse), "a trail per strand in use");
                foreach (int strand in sparks.ActiveStrands)
                {
                    LineRenderer line = trails.LineOf(strand);
                    Assert.That(line, Is.Not.Null);
                    Assert.That(line.gameObject.activeSelf, Is.True);
                    longest = Mathf.Max(longest, line.positionCount);
                }
            }
            Assert.That(trails.Begun - begunBefore, Is.EqualTo(steps.Length), "one trail per begin");
            Assert.That(sparks.Counters.Begun, Is.EqualTo(steps.Length));
            Assert.That(longest, Is.GreaterThan(30), "trails grow while their streams live");
            Assert.That(trails.InUse, Is.EqualTo(0), "none left after the tails");
            Assert.That(trails.Made, Is.LessThan(steps.Length), "lines are reused");
        }

        // ------------------------------------------------------------------ allocation (M10)

        /// <summary>
        /// The scene's scripts (sources, hub, pools, handlers, the listener) over a thousand frames
        /// after a warm-up: 0 bytes, measured with a meter that is shown to count (rule 5,
        /// <c>ChannelsProbeTests</c>). The status overlay is not in it: it runs in Play Mode only
        /// and makes its text again only when a number changes. Scene 3 is measured in Play Mode.
        /// </summary>
        [TestCase(Builder.SequencerLamps)]
        [TestCase(Builder.PointerPad)]
        [TestCase(Builder.LimitsAndGrowth)]
        [TestCase(Builder.Listener)]
        public void TheScenesScriptsAllocateNothingOverAThousandFrames(string name)
        {
            Open(name);
            ControlChannelHub hub = ManualHub();
            foreach (Camera camera in All<Camera>())
            {
                RenderTexture target = new(1600, 900, 24);
                _made.Add(target);
                camera.targetTexture = target;
            }
            double time = 10.0;
            hub.ManualTime = time;
            foreach (ChannelSequencer sequencer in All<ChannelSequencer>()) sequencer.Play();
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
            System.Action frames = () =>
            {
                for (int frame = 0; frame < 1000; frame++)
                {
                    time += Frame;
                    Step(hub, time);
                }
            };
            // Warm-up: a thousand frames, two loops of the longest sequence at least; growth done.
            frames();
            long begunBefore = 0;
            for (int i = 0; i < hub.ChannelCount; i++) begunBefore += hub.GetChannel(i).Counters.Begun;
            long bytes = Sonosthesia.Testing.AllocationProbe.SteadyAllocation(frames);
            long begunAfter = 0;
            for (int i = 0; i < hub.ChannelCount; i++) begunAfter += hub.GetChannel(i).Counters.Begun;
            Assert.That(begunAfter, Is.GreaterThan(begunBefore), "streams came and went while measured");
            Sonosthesia.Channels.Tests.ChannelsProbe.Report($"{name}: {bytes} bytes over 1000 frames after 1000 frames of warm-up, " +
                                                            $"{begunAfter - begunBefore} streams begun while measured");
            Assert.That(bytes, Is.Zero);
        }

        // ------------------------------------------------------------------ the ten-line examples of Demos.md

        [Test]
        public void TheTenLineExamplesWork()
        {
            GameObject root = new("hub");
            _made.Add(root);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("pulses", ChannelSchemas.EmptyName, "level"));
            ControlChannel pulses = Channel(hub, "pulses");

            GameObject template = new("bar");
            template.SetActive(false);
            template.transform.SetParent(root.transform, false);
            template.AddComponent<ExampleLevelHandler>();
            GameObject poolObject = new("bars");
            poolObject.transform.SetParent(root.transform, false);
            StreamPool pool = poolObject.AddComponent<StreamPool>();
            pool.Configure("pulses", template);
            GameObject writerObject = new("writer");
            writerObject.transform.SetParent(root.transform, false);
            ExamplePulseWriter writer = writerObject.AddComponent<ExamplePulseWriter>();

            float highest = 0f;
            for (int frame = 0; frame <= 132; frame++) // 2.2 s
            {
                double time = 5.0 + frame * Frame;
                hub.ManualTime = time;
                writer.Tick();
                pool.Refresh();
                hub.StepManual(time);
                foreach (int strand in pulses.ActiveStrands)
                    highest = Mathf.Max(highest, pool.InstanceOf(strand).transform.localPosition.y);
            }
            Assert.That(pulses.Counters.Begun, Is.EqualTo(3), "a pulse each second");
            Assert.That(pulses.Counters.Ended, Is.EqualTo(2));
            Assert.That(highest, Is.EqualTo(1f).Within(0.05f), "the level rises to 1 in half a second");
            Assert.That(pulses.LiveCount, Is.EqualTo(1));
            // The writer's OnDisable (EndAll) runs in Play Mode only: it is not [ExecuteAlways].
        }
    }
}
