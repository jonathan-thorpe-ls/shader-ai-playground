using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Signals;
using Sonosthesia.ControlChannels.Demos;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Testing;
using Unity.GraphToolkit.Editor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase2Builder;

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// The scene tests of Control Channels Phase 2 (plan §5.10, M10). Each opens its scene
    /// additively, puts the hub on a manual clock and drives the sources, operations, pools and
    /// signal targets frame by frame, as Play Mode would: sources write, pools follow, the hub
    /// steps (the operations run in its step), then each active target evaluates. A scene that
    /// has not been generated, or that is open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class ControlChannelsPhase2SceneTests
    {
        private const double Frame60 = 1.0 / 60.0;
        private const double Start = 10.0;
        private Scene _scene;
        private readonly List<Object> _made = new();
        private ChannelSequencer[] _sequencers;
        private PointerChannelSource[] _pointers;
        private StreamPool[] _pools;
        private ControlSignalTarget[] _targets;
        private double _last;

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
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 2/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            _sequencers = All<ChannelSequencer>();
            _pointers = All<PointerChannelSource>();
            _pools = All<StreamPool>();
            _targets = All<ControlSignalTarget>();
            foreach (Camera camera in All<Camera>())
            {
                RenderTexture target = new(1600, 900, 24);
                _made.Add(target);
                camera.targetTexture = target; // a known pixel size for the pointer sources, whatever the Editor's windows
            }
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
        }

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
            hub.ManualTime = Start;
            _last = Start;
            return hub;
        }

        private static ControlChannel Channel(ControlChannelHub hub, string name)
        {
            Assert.That(hub.TryGetChannel(name, out ControlChannel channel), Is.True, $"the hub declares '{name}'");
            return channel;
        }

        /// <summary>Plays every sequencer once from the hub's time, with the steps the scene holds.</summary>
        private void PlayOnce()
        {
            foreach (ChannelSequencer sequencer in _sequencers)
            {
                sequencer.Configure(sequencer.ChannelName, sequencer.Steps.ToArray(), 0f, false);
                sequencer.Play();
            }
        }

        /// <summary>One frame: sources write, pools follow, the hub steps, active targets evaluate.</summary>
        private void Step(ControlChannelHub hub, double time)
        {
            hub.ManualTime = time;
            foreach (ChannelSequencer sequencer in _sequencers) sequencer.Tick();
            foreach (PointerChannelSource source in _pointers) source.Tick();
            foreach (StreamPool pool in _pools) pool.Refresh();
            hub.StepManual(time);
            ControlFrameHeader header = ControlFrameHeader.Forward(time, time - _last > 0 ? time - _last : Frame60);
            foreach (ControlSignalTarget target in _targets)
                if (target.isActiveAndEnabled)
                    target.Evaluate(header);
            _last = time;
        }

        /// <summary>The scene's targets, those of the pool's instances included (made while the test runs).</summary>
        private void FindTargets() => _targets = All<ControlSignalTarget>();

        private static string Problems(IEnumerable<string> problems) => string.Join("\n", problems);

        /// <summary>
        /// The live strand of <paramref name="input"/> with the <c>pointer</c> id of the output stream on
        /// <paramref name="outputStrand"/>: an operation's output stream has a StreamId of its own, and
        /// the pointer id is copied by name.
        /// </summary>
        private static bool TryGetSameFinger(ControlChannel input, ControlChannel output, int outputStrand, out int inputStrand)
        {
            int finger = output.View(outputStrand).GetId(output.Schema.GetHandle("pointer"));
            ChannelFieldHandle pointer = input.Schema.GetHandle("pointer");
            foreach (int strand in input.ActiveStrands)
            {
                if (input.View(strand).IsLive && input.View(strand).GetId(pointer) == finger)
                {
                    inputStrand = strand;
                    return true;
                }
            }
            inputStrand = -1;
            return false;
        }

        // ------------------------------------------------------------------ every scene

        [TestCaseSource(typeof(Builder), nameof(Builder.ChannelSceneNames))]
        public void ChannelScenes_HoldNoComponentOfAnotherSonosthesiaPackage(string name)
        {
            Open(name);
            List<string> foreign = new();
            foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
            {
                Assert.That(behaviour, Is.Not.Null, "a missing script");
                if (!ChannelsOnly(behaviour)) foreign.Add($"{behaviour.name}: {behaviour.GetType().FullName}");
                if (behaviour is StreamPool pool && pool.Prefab != null)
                    foreign.AddRange(pool.Prefab.GetComponentsInChildren<MonoBehaviour>(true)
                        .Where(component => !ChannelsOnly(component))
                        .Select(component => $"{pool.Prefab.name} (prefab): {component.GetType().FullName}"));
            }
            Assert.That(foreign, Is.Empty, "plan §5.10: scenes 1 to 4 hold no Control Signals component");
        }

        private static bool ChannelsOnly(Component component)
        {
            string assembly = component.GetType().Assembly.GetName().Name;
            return !assembly.StartsWith("Sonosthesia") ||
                   (assembly.StartsWith("Sonosthesia.Channels") && !assembly.StartsWith("Sonosthesia.Channels.Signals")) ||
                   assembly.StartsWith("Sonosthesia.ControlChannels");
        }

        /// <summary>No problem on any hub, operation, pool, source, target or bridge component after a second of play.</summary>
        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void EveryScene_NoProblem_AfterASecond(string name)
        {
            Open(name);
            ControlChannelHub hub = ManualHub();
            PlayOnce();
            for (int frame = 1; frame <= 60; frame++)
            {
                Step(hub, Start + frame * Frame60);
                FindTargets();
            }
            Assert.That(hub.Problems, Is.Empty, () => Problems(hub.Problems));
            foreach (ChannelOperation operation in All<ChannelOperation>())
            {
                Assert.That(operation.Problems, Is.Empty, () => $"{operation}: {Problems(operation.Problems)}");
                Assert.That(operation.IsBound, Is.True, operation.ToString());
            }
            foreach (StreamPool pool in _pools) Assert.That(pool.Problem, Is.Null, pool.name);
            foreach (ChannelSequencer sequencer in _sequencers) Assert.That(sequencer.Problem, Is.Null, sequencer.name);
            foreach (PointerChannelSource source in _pointers) Assert.That(source.Problem, Is.Null, source.name);
            foreach (ControlSignalTarget target in _targets)
                Assert.That(target.Problems, Is.Empty, () => $"{target.name}: {Problems(target.Problems)}");
            foreach (ChannelSignals signals in All<ChannelSignals>())
                Assert.That(signals.Problems, Is.Empty, () => Problems(signals.Problems));
            foreach (StreamSignals signals in All<StreamSignals>())
                Assert.That(signals.Problems, Is.Empty, () => Problems(signals.Problems));
            long begun = 0;
            for (int i = 0; i < hub.ChannelCount; i++) begun += hub.GetChannel(i).Counters.Begun;
            Assert.That(begun, Is.GreaterThan(0), "streams were played");
        }

        /// <summary>The bridge scenes' graphs are laid out by the rule of <c>ControlGraphLayoutTests</c> (which reads only the Control Signals scenes).</summary>
        [TestCaseSource(typeof(Builder), nameof(Builder.BridgeSceneNames))]
        public void BridgeGraphs_HaveNoOverlapOrHiddenWire(string name)
        {
            string path = Builder.GraphPath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 2/Create All.");
            ControlSignalGraph graph = GraphDatabase.LoadGraph<ControlSignalGraph>(path);
            Assert.That(graph, Is.Not.Null);
            List<string> problems = ControlGraphLayout.Check(graph).ToList();
            Assert.That(problems, Is.Empty, Problems(problems));
        }

        // ------------------------------------------------------------------ 1 Map

        [Test]
        public void Map_TheFixedStepHoldsWhileTheFingerMoves_BrightnessFollowsIt_TheEnvelopeHolds()
        {
            Open(Builder.Map);
            ControlChannelHub hub = ManualHub();
            ControlChannel pad = Channel(hub, "pad");
            ControlChannel keys = Channel(hub, "keys");
            ControlChannel lit = Channel(hub, "lit");
            StreamPool lamps = _pools.Single(pool => pool.ChannelName == "lit");
            ChannelFieldHandle level = lit.Schema.GetHandle("level");
            var envelope = Builder.MapEnvelope;
            ChannelFieldHandle position = pad.Schema.GetHandle("position");
            ChannelFieldHandle step = keys.Schema.GetHandle("step");
            ChannelFieldHandle bright = keys.Schema.GetHandle("bright");
            ChannelFieldHandle color = keys.Schema.GetHandle("color");
            Gradient colours = Builder.MapColours();

            Dictionary<long, (float step, float x, Color color)> atBegin = new();
            float moved = 0f;
            int checkedFrames = 0, checkedLamps = 0, released = 0;
            for (int frame = 1; frame <= 240; frame++) // 4 s: both fingers down from 1 s, both lifted by 3 s
            {
                Step(hub, Start + frame * Frame60);
                foreach (int strand in keys.ActiveStrands)
                {
                    StreamView key = keys.View(strand);
                    if (!key.IsLive) continue;
                    Assert.That(TryGetSameFinger(pad, keys, strand, out int padStrand), Is.True, "the key carries its finger (pointer, copied by name)");
                    Vector2 finger = pad.View(padStrand).GetVector2(position);
                    if (!atBegin.TryGetValue(key.Id.Value, out var first))
                    {
                        first = (key.GetFloat(step), finger.x, key.GetColor(color));
                        atBegin[key.Id.Value] = first;
                        Assert.That(first.step, Is.EqualTo(Mathf.Round(Mathf.Clamp01(finger.x) * (Builder.MapSteps - 1))),
                            "the step of the touch: position.x over 0 to 1, to 0 to 11, rounded");
                        Color expected = colours.Evaluate(Mathf.Clamp01(finger.x));
                        Assert.That(Vector4.Distance(first.color, expected), Is.LessThan(1e-4f), "the colour along the gradient");
                    }
                    Assert.That(key.GetFloat(step), Is.EqualTo(first.step), "the fixed step holds");
                    Assert.That(Vector4.Distance(key.GetColor(color), first.color), Is.LessThan(1e-6f), "the colour is held (At Begin)");
                    float expectedBright = Mathf.Lerp(Builder.MapBright.x, Builder.MapBright.y,
                        Mathf.InverseLerp(Builder.MapHeight.x, Builder.MapHeight.y, finger.y));
                    Assert.That(key.GetFloat(bright), Is.EqualTo(expectedBright).Within(1e-4f), "the brightness follows the finger (Always)");
                    moved = Mathf.Max(moved, Mathf.Abs(finger.x - first.x));
                    checkedFrames++;
                }

                // The lamps are on lit: the key held by the envelope, released after the finger lifts.
                foreach (int strand in lit.ActiveStrands)
                {
                    StreamView held = lit.View(strand);
                    // keys has a shorter tail (0.6 s) than the release (0.8 s): a released lamp may outlive its key.
                    bool hasKey = TryGetSameFinger(keys, lit, strand, out int keyStrand);
                    Assert.That(hasKey || held.IsReleased, Is.True, "lit carries the finger too");
                    double sinceEnd = held.IsReleased ? held.Release : -1.0;
                    float expectedLevel = ChannelEnvelope.Evaluate(EnvelopeMode.Hold, envelope.attack, envelope.decay,
                        envelope.sustain, envelope.release, held.Age, sinceEnd);
                    Assert.That(held.GetFloat(level), Is.EqualTo(expectedLevel).Within(1e-4f), "the held envelope, from the touch's begin and end");
                    if (held.IsReleased) released++;
                    GameObject lamp = lamps.InstanceOf(strand);
                    float heldStep = held.GetFloat(lit.Schema.GetHandle("step"));
                    Vector3 place = Vector3.Lerp(Builder.MapRowFrom, Builder.MapRowTo, heldStep / (Builder.MapSteps - 1f));
                    Assert.That(Vector3.Distance(lamp.transform.position, place), Is.LessThan(1e-4f), "the lamp stays where the touch began");
                    if (hasKey && keys.View(keyStrand).IsLive)
                    {
                        StreamView key = keys.View(keyStrand);
                        Assert.That(heldStep, Is.EqualTo(key.GetFloat(step)), "the step copied by name");
                        float expectedGlow = Mathf.Clamp01(expectedLevel) * Mathf.Clamp01(key.GetFloat(bright));
                        Assert.That(lamp.GetComponent<StreamGlow>().Level, Is.EqualTo(expectedGlow).Within(1e-4f), "the lamp: envelope times brightness");
                    }
                    checkedLamps++;
                }
            }
            Assert.That(atBegin.Count, Is.EqualTo(2), "two fingers, two keys");
            Assert.That(moved, Is.GreaterThan(1f / (Builder.MapSteps - 1)), "a finger moved further than a step while its key held");
            Assert.That(checkedFrames, Is.GreaterThan(150));
            Assert.That(checkedLamps, Is.GreaterThan(checkedFrames), "every key held, and its release after it");
            Assert.That(released, Is.GreaterThan(30), "the lamps were seen releasing after the fingers lifted");
        }

        // ------------------------------------------------------------------ 2 Envelopes

        /// <summary>The envelopes worked out by hand: linear attack, decay to the sustain (Hold) or to 0 (Pulse), release from the level at the end.</summary>
        private static float ByHand(bool hold, double sinceBegin, double sinceEnd)
        {
            var (a, d, s, r) = Builder.Hold;
            if (!hold) (a, d, s) = (Builder.Pulse.attack, Builder.Pulse.decay, 0f);
            double AttackDecay(double t) => t < a ? t / a : t < a + d ? 1.0 - (1.0 - s) * (t - a) / d : s;
            if (!hold || sinceEnd < 0) return (float)AttackDecay(sinceBegin);
            if (sinceEnd >= r) return 0f;
            return (float)(AttackDecay(sinceBegin - sinceEnd) * (1.0 - sinceEnd / r));
        }

        [TestCase(60)]
        [TestCase(24)]
        public void Envelopes_LevelsMatchTheEnvelopeWorkedOutByHand(int framesPerSecond)
        {
            Open(Builder.Envelopes);
            ControlChannelHub hub = ManualHub();
            SequencerStep[] steps = _sequencers.Single().Steps.ToArray();
            PlayOnce();
            double frame = 1.0 / framesPerSecond;
            double last = Start + steps.Max(s => s.start + s.length) + Builder.Hold.release + 0.2;
            int checkedLevels = 0;
            HashSet<float> pitchesSeen = new();
            for (int index = 1; Start + index * frame <= last; index++)
            {
                double time = Start + index * frame;
                Step(hub, time);
                foreach ((string name, bool hold) in new[] { ("hold", true), ("pulse", false) })
                {
                    ControlChannel channel = Channel(hub, name);
                    StreamPool pool = _pools.Single(p => p.ChannelName == name);
                    ChannelFieldHandle pitch = channel.Schema.GetHandle("pitch");
                    ChannelFieldHandle level = channel.Schema.GetHandle("level");
                    foreach (int strand in channel.ActiveStrands)
                    {
                        StreamView view = channel.View(strand);
                        SequencerStep step = steps.Single(s => s.values[0] == view.GetFloat(pitch));
                        double begin = Start + step.start, end = begin + step.length;
                        float expected = step.values[1] * ByHand(hold, time - begin, time >= end ? time - end : -1.0);
                        Assert.That(view.GetFloat(level), Is.EqualTo(expected).Within(1e-4f),
                            $"{name}, pitch {step.values[0]}, {time - begin:0.000} s after its begin at {framesPerSecond} fps");
                        Assert.That(pool.InstanceOf(strand).GetComponent<StreamGlow>().Level, Is.EqualTo(Mathf.Clamp01(expected)).Within(1e-4f),
                            "the lamp shows the level, with no second fade over the tail");
                        pitchesSeen.Add(step.values[0]);
                        checkedLevels++;
                    }
                }
            }
            Assert.That(pitchesSeen.Count, Is.EqualTo(steps.Length));
            Assert.That(checkedLevels, Is.GreaterThan(framesPerSecond * 4));
            foreach (string name in new[] { "notes", "hold", "pulse" })
            {
                ControlChannel channel = Channel(hub, name);
                Assert.That(channel.Counters.Begun, Is.EqualTo(steps.Length), name);
                Assert.That(channel.InUse, Is.EqualTo(0), $"{name}: every stream freed after its release");
            }
        }

        // ------------------------------------------------------------------ 3 Smooth

        [Test]
        public void Smooth_TheFirstFrameOfAStreamIsItsOwnValue_AndTheJitterIsLess()
        {
            Open(Builder.Smooth);
            ControlChannelHub hub = ManualHub();
            ControlChannel raw = Channel(hub, "raw");
            ControlChannel smooth = Channel(hub, "smooth");
            ChannelFieldHandle world = raw.Schema.GetHandle("world");
            ChannelFieldHandle smoothWorld = smooth.Schema.GetHandle("world");

            List<(long id, int strand, Vector3 place)> begins = new();
            Dictionary<long, Vector3> lastSmooth = new();
            Dictionary<long, List<Vector3>> rawPath = new(), smoothPath = new();
            for (int frame = 1; frame <= (int)(4.4 * 60); frame++)
            {
                Step(hub, Start + frame * Frame60);
                foreach (StrandEvent e in smooth.Begun)
                {
                    Assert.That(TryGetSameFinger(raw, smooth, e.Strand, out int rawStrand), Is.True, "the same finger on the raw channel");
                    Vector3 own = raw.View(rawStrand).GetVector3(world);
                    Vector3 first = smooth.View(e.Strand).GetVector3(smoothWorld);
                    Assert.That(Vector3.Distance(first, own), Is.LessThan(1e-5f), "the first frame of a stream is its own value");
                    begins.Add((e.Id.Value, e.Strand, first));
                }
                foreach (int strand in smooth.ActiveStrands)
                {
                    StreamView view = smooth.View(strand);
                    if (!view.IsLive || !TryGetSameFinger(raw, smooth, strand, out int rawStrand)) continue;
                    long id = view.Id.Value;
                    lastSmooth[id] = view.GetVector3(smoothWorld);
                    (smoothPath.TryGetValue(id, out var s) ? s : smoothPath[id] = new List<Vector3>()).Add(view.GetVector3(smoothWorld));
                    (rawPath.TryGetValue(id, out var r) ? r : rawPath[id] = new List<Vector3>()).Add(raw.View(rawStrand).GetVector3(world));
                }
            }
            Assert.That(begins.Count, Is.EqualTo(2), "two strokes");
            Assert.That(begins[1].strand, Is.EqualTo(begins[0].strand), "the second stream is on the first one's strand");
            Assert.That(Vector3.Distance(begins[1].place, lastSmooth[begins[0].id]), Is.GreaterThan(1f),
                "the second stream starts at its own place, not where the first ended");

            static float Jitter(List<Vector3> path)
            {
                float sum = 0f;
                for (int i = 2; i < path.Count; i++) sum += (path[i] - 2f * path[i - 1] + path[i - 2]).magnitude;
                return sum / Mathf.Max(1, path.Count - 2);
            }
            foreach ((long id, _, _) in begins)
            {
                float rawJitter = Jitter(rawPath[id]), smoothJitter = Jitter(smoothPath[id]);
                Assert.That(smoothJitter, Is.LessThan(rawJitter * 0.5f), $"stream {id}: jitter {rawJitter:0.0000} raw, {smoothJitter:0.0000} smoothed");
            }
        }

        // ------------------------------------------------------------------ 4 Merge Split Limit

        [Test]
        public void MergeSplitLimit_StreamsAndCountersMatchTheValuesWorkedOutByHand()
        {
            Open(Builder.MergeSplitLimit);
            ControlChannelHub hub = ManualHub();
            PlayOnce();
            Dictionary<string, List<float>> pitches = new();
            HashSet<int> origins = new();
            for (int frame = 1; frame <= (int)(Builder.MergeLoop * 60); frame++)
            {
                Step(hub, Start + frame * Frame60);
                foreach (string name in new[] { "all", "low", "high-all", "high" })
                {
                    ControlChannel channel = Channel(hub, name);
                    ChannelFieldHandle pitch = channel.Schema.GetHandle("pitch");
                    foreach (StrandEvent e in channel.Begun)
                    {
                        (pitches.TryGetValue(name, out var list) ? list : pitches[name] = new List<float>()).Add(channel.View(e.Strand).GetFloat(pitch));
                        if (name == "all") origins.Add(channel.View(e.Strand).GetId(channel.Schema.GetHandle("origin")));
                    }
                }
            }
            Assert.That(pitches["all"], Is.EquivalentTo(Builder.LeftSteps().Concat(Builder.RightSteps()).Select(s => s.values[0])), "all: both merged");
            Assert.That(origins.Count, Is.EqualTo(2), "two origins");
            Assert.That(pitches["low"], Is.EqualTo(new[] { 48f, 52f, 55f, 50f }), "low: below 59.5, in order of begin");
            Assert.That(pitches["high-all"], Is.EqualTo(new[] { 62f, 71f, 64f, 74f, 67f }), "above 59.5, in order of begin");
            Assert.That(pitches["high"], Is.EqualTo(new[] { 71f, 74f }), "every second stream admitted");

            ControlChannel low = Channel(hub, "low");
            Assert.That((low.Counters.Begun, low.Counters.Stolen, low.Counters.Refused), Is.EqualTo((4L, 1L, 0L)),
                "a limit of two: the third low note (55) takes the oldest (48)");
            Assert.That(Channel(hub, "all").Counters.Begun, Is.EqualTo(9));
            Assert.That(Channel(hub, "high").Counters.Begun, Is.EqualTo(2));
            for (int i = 0; i < hub.ChannelCount; i++)
            {
                ControlChannel channel = hub.GetChannel(i);
                Assert.That(channel.Counters.Dropped, Is.EqualTo(0), channel.Name);
                Assert.That(channel.InUse, Is.EqualTo(0), $"{channel.Name}: every stream freed");
            }
        }

        // ------------------------------------------------------------------ 5 Summary Graph

        [Test]
        public void SummaryGraph_OutputsMatchTheValuesWorkedOutByHand()
        {
            Open(Builder.SummaryGraph);
            ControlChannelHub hub = ManualHub();
            ControlChannel pad = Channel(hub, "pad");
            ControlSignalTarget target = One<ControlSignalTarget>();
            LightControlSlot room = One<LightControlSlot>();
            ChannelFieldHandle speed = pad.Schema.GetHandle("speed");
            int begun = 0;
            for (int frame = 1; frame <= 150; frame++) // 2.5 s
            {
                Step(hub, Start + frame * Frame60);
                begun += pad.Begun.Length;
            }
            // At 2.5 s the three fingers are down: 1301 (0 to 4 s), 1302 (1 to 3 s), 1303 (2 to 3.5 s).
            Assert.That(begun, Is.EqualTo(3));
            Assert.That(pad.LiveCount, Is.EqualTo(3));
            Assert.That(target.TryGetOutput(Builder.CountOutput, out float count), Is.True);
            Assert.That(count, Is.EqualTo(3f));
            Assert.That(target.TryGetOutput(Builder.RoomIntensityOutput, out float intensity), Is.True);
            Assert.That(intensity, Is.EqualTo(Builder.SummaryIntensity.y).Within(1e-5f), "3 of 3: the top of the range");
            float fastest = pad.ActiveStrands.ToArray().Max(strand => pad.View(strand).GetFloat(speed));
            Assert.That(target.TryGetOutput(Builder.SpeedOutput, out float max), Is.True);
            Assert.That(max, Is.EqualTo(fastest).Within(1e-5f), "the fastest finger");
            Assert.That(fastest, Is.GreaterThan(0.1f), "the fingers move");
            Assert.That(target.TryGetOutput(Builder.RoomColorOutput, out Color colour), Is.True);
            float hue = Mathf.Lerp(Builder.SummaryHue.x, Builder.SummaryHue.y, Mathf.InverseLerp(Builder.SummarySpeed.x, Builder.SummarySpeed.y, fastest));
            Color expected = Color.HSVToRGB(hue, 0.7f, 1f);
            Assert.That(Vector4.Distance(colour, expected), Is.LessThan(2e-3f), "the hue from the fastest speed");
            Assert.That(room.GetComponent<Light>().intensity, Is.EqualTo(room.RestIntensity * intensity).Within(1e-3f), "the room light");
        }

        // ------------------------------------------------------------------ 6 Stream Graphs

        [Test]
        public void StreamGraphs_FortyObjects_EachWithItsOwnStreamsValues()
        {
            Open(Builder.StreamGraphs);
            ControlChannelHub hub = ManualHub();
            ControlChannel notes = Channel(hub, "notes");
            StreamPool pool = One<StreamPool>();
            ChannelFieldHandle hue = notes.Schema.GetHandle("hue");
            ChannelFieldHandle place = notes.Schema.GetHandle("place");
            PlayOnce();
            int peak = 0;
            for (int frame = 1; frame <= 300; frame++) // 5 s: wave A, then all forty of wave B
            {
                Step(hub, Start + frame * Frame60);
                FindTargets();
                peak = Mathf.Max(peak, pool.InUse);
                if (frame == 120) Assert.That(notes.LiveCount, Is.EqualTo(Builder.StreamWaveA), "4 streams at 2 s");
            }
            Assert.That(notes.LiveCount, Is.EqualTo(Builder.StreamWaveB), "40 streams at 5 s");
            Assert.That(pool.InUse, Is.EqualTo(Builder.StreamWaveB), "40 objects");
            HashSet<int> hues = new();
            foreach (int strand in notes.ActiveStrands)
            {
                StreamView view = notes.View(strand);
                GameObject orb = pool.InstanceOf(strand);
                Assert.That(orb.activeSelf, Is.True);
                StreamSignals signals = orb.GetComponent<StreamSignals>();
                Assert.That(signals.HasStream && signals.Stream.Id == view.Id, Is.True, "the object's own stream");
                Assert.That(Vector3.Distance(orb.transform.position, view.GetVector3(place)), Is.LessThan(1e-4f));
                ControlSignalTarget target = orb.GetComponent<ControlSignalTarget>();
                Assert.That(target.Problems, Is.Empty, () => Problems(target.Problems));
                Assert.That(target.TryGetOutput(Builder.ColourOutput, out Color colour), Is.True);
                Assert.That(Vector4.Distance(colour, Color.HSVToRGB(view.GetFloat(hue), 1f, 1f)), Is.LessThan(2e-3f), "its own hue");
                Assert.That(target.TryGetOutput(Builder.IntensityOutput, out float envelope), Is.True);
                Assert.That(envelope, Is.GreaterThan(0f), "the envelope from its own begin");
                hues.Add(Mathf.RoundToInt(view.GetFloat(hue) * 1000f));
            }
            Assert.That(hues.Count, Is.EqualTo(Builder.StreamWaveB), "forty hues, one per object");
            Assert.That(pool.GetComponentsInChildren<ControlSignalTarget>(false).Length, Is.EqualTo(Builder.StreamWaveB),
                "only the objects in use are active");
        }

        // ------------------------------------------------------------------ 7 Strand Lanes

        [Test]
        public void StrandLanes_LampKFollowsStrandK_AndTheNinthIsReported()
        {
            Open(Builder.StrandLanes);
            ControlChannelHub hub = ManualHub();
            ControlChannel notes = Channel(hub, "notes");
            ControlSignalTarget target = One<ControlSignalTarget>();
            MaterialPropertyControlSlot[] lamps = All<MaterialPropertyControlSlot>().OrderBy(l => l.transform.GetSiblingIndex()).ToArray();
            Assert.That(lamps.Length, Is.EqualTo(Builder.LaneCount));
            ChannelFieldHandle pitch = notes.Schema.GetHandle("pitch");
            ChannelFieldHandle level = notes.Schema.GetHandle("level");
            PlayOnce();
            for (int frame = 1; frame <= 90; frame++) // 1.5 s: six streams, begun at 0.005 s + 0.25 s × 0 to 5
                Step(hub, Start + frame * Frame60);
            Assert.That(notes.LiveCount, Is.EqualTo(6));
            Assert.That(target.Problems, Is.Empty, () => Problems(target.Problems));
            for (int frame = 91; frame <= 150; frame++) // 2.5 s: nine
                Step(hub, Start + frame * Frame60);
            Assert.That(notes.LiveCount, Is.EqualTo(Builder.LaneCount + 1));
            Assert.That(notes.View(Builder.LaneCount).IsLive, Is.True, "the ninth stream is on strand 8");
            Assert.That(target.Problems.Any(p => p.StartsWith("Channel Signals:") && p.Contains("notes")), Is.True,
                () => "the target says a stream is not seen: " + Problems(target.Problems));

            MaterialPropertyBlock block = new();
            for (int lane = 0; lane < Builder.LaneCount; lane++)
            {
                StreamView view = notes.View(lane);
                Assert.That(view.IsLive, Is.True, $"strand {lane}");
                Assert.That(view.GetFloat(pitch), Is.EqualTo(48 + 3 * lane), "strands in order of begin");
                float hue = Mathf.Lerp(Builder.LaneHue.x, Builder.LaneHue.y, Mathf.InverseLerp(Builder.LanePitches.x, Builder.LanePitches.y, view.GetFloat(pitch)));
                Color expected = Color.HSVToRGB(hue, 1f, 1f) * view.GetFloat(level);
                Assert.That(target.TryGetOutput(Builder.LaneOutput(lane), out Color glow), Is.True, Builder.LaneOutput(lane));
                Assert.That(Vector3.Distance(new Vector3(glow.r, glow.g, glow.b), new Vector3(expected.r, expected.g, expected.b)), Is.LessThan(2e-3f),
                    $"lamp {lane} follows strand {lane}");
                lamps[lane].GetComponent<Renderer>().GetPropertyBlock(block, 0); // the slot writes the block of material 0
                Color written = block.GetColor("_EmissionColor");
                Assert.That(Vector3.Distance(new Vector3(written.r, written.g, written.b), new Vector3(glow.r, glow.g, glow.b) * Builder.LaneGain),
                    Is.LessThan(2e-3f), $"lamp {lane}: the route group wrote its lane");
            }
        }

        // ------------------------------------------------------------------ allocation (M11)

        /// <summary>
        /// The scene's scripts (sources, hub, operations, pools, handlers, the bridge and its
        /// targets) over a thousand frames after a warm-up of two thousand: 0 bytes, except
        /// scene 6, whose pool deactivates free objects: each begin then costs the target's
        /// rebuild when its object is activated (Design §19; Control Signals is not changed), and
        /// nothing else. The status overlay is not in it: it runs in Play Mode only.
        /// </summary>
        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void TheScenesScriptsAllocateNothingOverAThousandFrames(string name)
        {
            Open(name);
            ControlChannelHub hub = ManualHub();
            foreach (ChannelSequencer sequencer in _sequencers) sequencer.Play();
            double time = Start;
            System.Action frames = () =>
            {
                for (int frame = 0; frame < 1000; frame++)
                {
                    time += Frame60;
                    Step(hub, time);
                }
            };
            frames();
            FindTargets();
            frames();
            FindTargets();
            long begunBefore = 0;
            for (int i = 0; i < hub.ChannelCount; i++) begunBefore += hub.GetChannel(i).Counters.Begun;
            // Scene 6 allocates at each begin: one window, so the bytes and the begins are of the same frames.
            bool rebuilds = name == Builder.StreamGraphs;
            long bytes = rebuilds
                ? Sonosthesia.Testing.AllocationProbe.AllocatedBytes(frames)
                : Sonosthesia.Testing.AllocationProbe.SteadyAllocation(frames);
            long begunAfter = 0;
            for (int i = 0; i < hub.ChannelCount; i++) begunAfter += hub.GetChannel(i).Counters.Begun;
            long streams = begunAfter - begunBefore;
            Assert.That(streams, Is.GreaterThan(0), "streams came and went while measured");
            string perBegin = rebuilds ? $", {bytes / (double)streams:0} bytes per begin" : "";
            Sonosthesia.Channels.Tests.ChannelsProbe.Report($"Phase 2 {name}: {bytes} bytes over 1000 frames after 2000 frames of warm-up, " +
                                                            $"{streams} streams begun while measured (all channels){perBegin}");
            if (rebuilds)
                Assert.That(bytes, Is.LessThanOrEqualTo(streams * 2500), "at most the target's rebuild at each begin, nothing per frame");
            else
                Assert.That(bytes, Is.Zero);
        }
    }
}
