using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Signals;
using Sonosthesia.Channels.XR;
using Sonosthesia.ControlChannels.Demos;
using Sonosthesia.ProcGeo;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase3Builder;
#if SONOSTHESIA_R3
using Sonosthesia.ControlChannels.Demos.Reactive;
#endif

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// The scene tests of Control Channels Phase 3 (plan §5.6, M9). Each opens its scene
    /// additively, puts the hub on a manual clock and drives it frame by frame as Play Mode would:
    /// the scripted actors and hands move to where they are at that time, the hands place their
    /// actors, the touch sources test their volumes, the pools follow, the hub steps (its
    /// operations with it), and each active signal target evaluates. A scene that has not been
    /// generated, or that is open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class ControlChannelsPhase3SceneTests
    {
        private const double Frame60 = 1.0 / 60.0;
        private const double Start = 12.0;
        private Scene _scene;
        private TouchMover[] _movers;
        private TapPattern[] _taps;
        private HandPuppet[] _puppets;
        private HandTouchActors[] _hands;
        private TouchSource[] _sources;
        private StreamPool[] _pools;
        private ControlSignalTarget[] _targets;
        private ControlChannelHub _hub;
        private readonly List<StrandEvent> _ended = new();
        private double _last;
        private int _made;
        private bool _recordEnds = true;

        [TearDown]
        public void TearDown()
        {
#if SONOSTHESIA_R3
            if (_scene.IsValid() && _scene.isLoaded)
                foreach (DoubleTapRule rule in All<DoubleTapRule>())
                    rule.Disconnect();
#endif
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
            _made = 0;
            _recordEnds = true;
            _ended.Clear();
        }

        private void Open(string name)
        {
            string path = B.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 3/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            _movers = All<TouchMover>();
            _taps = All<TapPattern>();
            _puppets = All<HandPuppet>();
            _hands = All<HandTouchActors>();
            _sources = All<TouchSource>();
            _pools = All<StreamPool>();
            _targets = All<ControlSignalTarget>();
            _hub = One<ControlChannelHub>();
            Assert.That(_hub.Problems, Is.Empty, () => string.Join("\n", _hub.Problems));
            _hub.ClockMode = ChannelClockMode.Manual;
            _hub.ManualTime = Start;
            _last = Start;
#if SONOSTHESIA_R3
            // Play Mode connects the rule from Update; Edit Mode does not run it.
            foreach (DoubleTapRule rule in All<DoubleTapRule>())
                Assert.That(rule.Connect(), Is.True, "the rule found its two channels");
#endif
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        private T Named<T>(string name) where T : Component
        {
            T found = All<T>().FirstOrDefault(c => c.name == name);
            Assert.That(found, Is.Not.Null, $"a {typeof(T).Name} named '{name}'");
            return found;
        }

        private ControlChannel Channel(string name)
        {
            Assert.That(_hub.TryGetChannel(name, out ControlChannel channel), Is.True, $"the hub declares '{name}'");
            return channel;
        }

        /// <summary>One frame, as Play Mode orders it.</summary>
        private void Step(double time)
        {
            _hub.ManualTime = time;
            foreach (TouchMover mover in _movers) mover.Place(time);
            foreach (TapPattern tap in _taps) tap.Place(time);
            foreach (HandPuppet puppet in _puppets) puppet.Pose(time);
            foreach (HandTouchActors hand in _hands) hand.Tick();
            foreach (TouchSource source in _sources) source.Tick();
            foreach (StreamPool pool in _pools) pool.Refresh();
            _hub.StepManual(time);
            if (_recordEnds)
                for (int i = 0; i < _hub.ChannelCount; i++)
                    foreach (StrandEvent end in _hub.GetChannel(i).Ended)
                        _ended.Add(end);
            int made = 0;
            foreach (StreamPool pool in _pools) made += pool.Made;
            if (made != _made)
            {
                _made = made;
                _targets = All<ControlSignalTarget>(); // the pools' new instances included
            }
            ControlFrameHeader header = ControlFrameHeader.Forward(time, time - _last > 0 ? time - _last : Frame60);
            foreach (ControlSignalTarget target in _targets)
                if (target.isActiveAndEnabled)
                    target.Evaluate(header);
            _last = time;
        }

        private void Run(double seconds, System.Action<double> each = null, double frame = Frame60)
        {
            int frames = (int)System.Math.Round(seconds / frame);
            for (int i = 1; i <= frames; i++)
            {
                double time = _last + frame;
                Step(time);
                each?.Invoke(time);
            }
        }

        private static List<int> Live(ControlChannel channel)
        {
            List<int> live = new();
            foreach (int strand in channel.ActiveStrands)
                if (channel.View(strand).IsLive)
                    live.Add(strand);
            return live;
        }

        private static int SourceOf(ControlChannel channel, int strand) =>
            channel.View(strand).GetId(channel.Schema.GetHandle(ChannelSchemas.TouchFields.Source));

        private static int ActorOf(ControlChannel channel, int strand) =>
            channel.View(strand).GetId(channel.Schema.GetHandle(ChannelSchemas.TouchFields.Actor));

        private static float Float(ControlChannel channel, int strand, string field) =>
            channel.View(strand).GetFloat(channel.Schema.GetHandle(field));

        /// <summary>The Remap operation: unclamped, as the graph computes it.</summary>
        private static float Remap(float value, Vector2 from, Vector2 to) => to.x + (value - from.x) / (from.y - from.x) * (to.y - to.x);

        // ------------------------------------------------------------------ every scene

        [TestCaseSource(typeof(B), nameof(B.SceneNames))]
        public void Scene_PlaysTenSeconds_WithStreamsAndNoProblem(string name)
        {
            Open(name);
            Run(10.0);
            long begun = 0;
            for (int i = 0; i < _hub.ChannelCount; i++)
                begun += _hub.GetChannel(i).Counters.Begun;
            Assert.That(begun, Is.GreaterThan(0), "streams were played");
            foreach (TouchSource source in _sources)
                Assert.That(source.Problem, Is.Null, source.name);
            foreach (StreamPool pool in _pools)
                Assert.That(pool.Problem, Is.Null, pool.name);
            foreach (ChannelOperation operation in All<ChannelOperation>())
                Assert.That(operation.Problems, Is.Empty, () => $"{operation.name}: {string.Join("\n", operation.Problems)}");
            foreach (StreamSignals signals in All<StreamSignals>())
                Assert.That(signals.Problems, Is.Empty, () => string.Join("\n", signals.Problems));
            foreach (ControlSignalTarget target in _targets)
                Assert.That(target.Problems, Is.Empty, () => $"{target.name}: {string.Join("\n", target.Problems)}");
        }

        [TestCaseSource(typeof(B), nameof(B.ChannelSceneNames))]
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
            Assert.That(foreign, Is.Empty, "plan §5.6: scenes 1 to 3, 6 and 7 use the channels packages alone");
        }

        private static bool ChannelsOnly(Component component)
        {
            string assembly = component.GetType().Assembly.GetName().Name;
            return !assembly.StartsWith("Sonosthesia") ||
                   (assembly.StartsWith("Sonosthesia.Channels") && !assembly.StartsWith("Sonosthesia.Channels.Signals")) ||
                   assembly.StartsWith("Sonosthesia.ControlChannels");
        }

        [TestCaseSource(typeof(B), nameof(B.BridgeGraphNames))]
        public void BridgeGraphs_HaveNoOverlapOrHiddenWire(string name)
        {
            string path = B.GraphPath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 3/Create All.");
            ControlSignalGraph graph = GraphDatabase.LoadGraph<ControlSignalGraph>(path);
            Assert.That(graph, Is.Not.Null);
            List<string> problems = ControlGraphLayout.Check(graph).ToList();
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        /// <summary>
        /// Frames of a thousand in which the Editor's other threads may allocate, for scenes that
        /// allocate nothing: the Editor allocated about 3.5 KB/s on other threads on 2026-12-17,
        /// with the main thread asleep and after a restart.
        /// </summary>
        private const int MaximumNoisyFrames = 10;

        /// <summary>
        /// The scene's scripts (actors, hands, sources, pools, the hub and its operations, the
        /// targets) over a thousand frames after a warm-up of two thousand: no frame allocates
        /// but a few that the Editor's own threads account for (at most
        /// <see cref="MaximumNoisyFrames"/>, and fewer than half the begins), except where
        /// each begin costs something by design: scene 5, whose pool deactivates free objects (a
        /// target rebuilds when its object comes back, Design §19), and scene 7, whose rule is
        /// written with R3 (an allocation per stream and per operator, Design §20.16).
        /// </summary>
        [TestCaseSource(typeof(B), nameof(B.SceneNames))]
        public void TheScenesScriptsAllocateNothingOverAThousandFrames(string name)
        {
            Open(name);
            _recordEnds = false;
            Run(1000 * Frame60);
            Run(1000 * Frame60);
            long begunBefore = 0;
            for (int i = 0; i < _hub.ChannelCount; i++) begunBefore += _hub.GetChannel(i).Counters.Begun;
            bool perBegin = name == B.Deform || name == B.DoubleTap;
            // Frame by frame: the bytes, and how many frames allocated at all. The Editor
            // allocates on its own threads (about 3.5 KB/s on 2026-12-17, measured with the main
            // thread asleep), and the meter counts every thread, so a long window is rarely 0
            // even when the scene allocates nothing. A cost per frame shows in every frame, a
            // cost per begin in each frame that begins; the Editor's in a few.
            long bytes = 0;
            int allocating = 0;
            Sonosthesia.Channels.Tests.ChannelsProbe.AllocationMeter meter = Sonosthesia.Channels.Tests.ChannelsProbe.AllocationMeter.Start();
            long last = meter.Bytes;
            for (int i = 0; i < 1000; i++)
            {
                Step(_last + Frame60);
                long now = meter.Bytes;
                if (now != last)
                {
                    allocating++;
                    bytes += now - last;
                }
                last = now;
            }
            meter.Dispose();
            long begunAfter = 0;
            for (int i = 0; i < _hub.ChannelCount; i++) begunAfter += _hub.GetChannel(i).Counters.Begun;
            long streams = begunAfter - begunBefore;
            Assert.That(streams, Is.GreaterThanOrEqualTo(6), "streams came and went while measured, enough to show a cost per begin");
            string each = perBegin ? $", {bytes / (double)streams:0} bytes per begin" : "";
            Sonosthesia.Channels.Tests.ChannelsProbe.Report($"Phase 3 {name}: {bytes} bytes in {allocating} of 1000 frames after 2000 frames of warm-up, " +
                                                            $"{streams} streams begun while measured (all channels){each}");
            if (perBegin)
                Assert.That(bytes, Is.LessThanOrEqualTo(streams * 2500), "at most a cost at each begin, nothing per frame");
            else
                // Fewer than half the begins, so a cost at each begin cannot pass as noise.
                Assert.That(allocating, Is.LessThanOrEqualTo(System.Math.Min(MaximumNoisyFrames, streams / 2)),
                    $"frames that allocated ({bytes} bytes): more than the Editor's own threads account for");
        }

        // ------------------------------------------------------------------ 1 Touch Pads

        [Test]
        public void TouchPads_EveryPadIsTouched_AndEachMarkerIsAtItsStreamsTouchPoint()
        {
            Open(B.TouchPads);
            ControlChannel touch = Channel("touch");
            StreamPool pool = One<StreamPool>();
            int checks = 0;
            Run(20.0, _ =>
            {
                foreach (int strand in Live(touch))
                {
                    Assert.That(InteractionEndpoints.TryGet(SourceOf(touch, strand), out InteractionEndpoint pad), Is.True);
                    Vector3 local = touch.View(strand).GetVector3(touch.Schema.GetHandle(ChannelSchemas.TouchFields.Position));
                    Vector3 half = B.PadSize * 0.5f + Vector3.one * (B.ActorRadius + 0.005f);
                    Assert.That(Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z, Is.True,
                        $"{local} is within {pad.name}, in its frame");
                    TouchMarker marker = pool.InstanceOf(strand).GetComponent<TouchMarker>();
                    Assert.That(Vector3.Distance(marker.TouchPoint, pad.transform.position + local), Is.LessThan(1e-4f));
                    checks++;
                }
            });
            foreach (TouchSource pad in _sources)
                Assert.That(pad.StreamsBegun, Is.GreaterThan(0), $"{pad.name} was touched");
            Assert.That(checks, Is.GreaterThan(300), "live streams were checked");
            Assert.That(Named<PointerTouchFollower>("Mouse Actor").transform.position.y, Is.LessThan(-1f), "the mouse actor is parked");
        }

        // ------------------------------------------------------------------ 2 Gates

        [Test]
        public void Gates_ApproachFromAboveOnly_AndLayersIgnoreEachOther()
        {
            Open(B.Gates);
            ControlChannel touch = Channel("touch");
            TouchSource approach = Named<TouchSource>("Approach Pad");
            TouchSource layer1 = Named<TouchSource>("Layer 1 Pad");
            TouchSource layer2 = Named<TouchSource>("Layer 2 Pad");
            int above = InteractionEndpoint.IdOf(Named<TouchActor>("From Above"));
            int side = InteractionEndpoint.IdOf(Named<TouchActor>("From The Side"));
            int red = InteractionEndpoint.IdOf(Named<TouchActor>("Layer 1 Actor"));
            int blue = InteractionEndpoint.IdOf(Named<TouchActor>("Layer 2 Actor"));
            HashSet<(int pad, int actor)> pairs = new();
            Vector3 reach = B.GatePadSize * 0.5f + Vector3.one * B.ActorRadius;
            Transform sideBody = Named<TouchActor>("From The Side").transform;
            int sideInside = 0;
            Run(20.0, _ =>
            {
                foreach (int strand in Live(touch))
                    pairs.Add((SourceOf(touch, strand), ActorOf(touch, strand)));
                Vector3 d = sideBody.position - approach.transform.position;
                if (Mathf.Abs(d.x) < reach.x && Mathf.Abs(d.y) < reach.y && Mathf.Abs(d.z) < reach.z) sideInside++;
            });
            Assert.That(sideInside, Is.GreaterThan(60), "the side actor went into the approach pad");
            Assert.That(pairs, Has.Member((approach.Endpoint.Id, above)), "the actor from above touches the approach pad");
            Assert.That(pairs, Has.No.Member((approach.Endpoint.Id, side)), "the actor from the side never does");
            Assert.That(pairs, Has.Member((layer1.Endpoint.Id, red)));
            Assert.That(pairs, Has.Member((layer2.Endpoint.Id, blue)));
            Assert.That(pairs, Has.No.Member((layer1.Endpoint.Id, blue)), "layer 2 does not touch layer 1");
            Assert.That(pairs, Has.No.Member((layer2.Endpoint.Id, red)), "layer 1 does not touch layer 2");
        }

        // ------------------------------------------------------------------ 3 Groups And Kill Zone

        [Test]
        public void GroupsAndKillZone_LimitsHoldEveryFrame_AndEachRuleActs()
        {
            Open(B.GroupsAndKillZone);
            ControlChannel touch = Channel("touch");
            HashSet<int> inner = new(Enumerable.Range(1, 3).Select(i => Named<TouchSource>($"Pad {i}").Endpoint.Id));
            int peakInner = 0, peakAll = 0;
            Run(30.0, _ =>
            {
                int[] live = Live(touch).ToArray();
                int inside = live.Count(s => inner.Contains(SourceOf(touch, s)));
                Assert.That(inside, Is.LessThanOrEqualTo(B.InnerLimit), "the inner group's limit");
                Assert.That(live.Length, Is.LessThanOrEqualTo(B.OuterLimit), "the outer group's limit");
                peakInner = Mathf.Max(peakInner, inside);
                peakAll = Mathf.Max(peakAll, live.Length);
            });
            int refused = _sources.Sum(s => s.Refused);
            int stolen = _ended.Count(e => e.Reason == StreamEndReason.Stolen);
            int killed = _ended.Count(e => e.Reason == StreamEndReason.Killed);
            TestContext.WriteLine($"peaks {peakInner} inner, {peakAll} in all; {refused} refused, {stolen} stolen, {killed} killed, {touch.Counters.Begun} begun");
            Assert.That(peakInner, Is.EqualTo(B.InnerLimit), "the inner group filled");
            Assert.That(peakAll, Is.EqualTo(B.OuterLimit), "the outer group filled");
            Assert.That(refused, Is.GreaterThan(0), "the outer group refused");
            Assert.That(stolen, Is.GreaterThan(0), "the inner group stole");
            Assert.That(killed, Is.GreaterThan(0), "the kill zone ended streams");
        }

        // ------------------------------------------------------------------ 4 Drag And Torque

        [Test]
        public void DragAndTorque_ALinePerStream_AndTheTorqueFollowsTheLatestTwist()
        {
            Open(B.DragAndTorque);
            ControlChannel touch = Channel("touch");
            StreamPool lines = One<StreamPool>();
            ControlSignalTarget target = Named<ControlSignalTarget>("Signals");
            int checks = 0, turning = 0;
            Run(20.0, _ =>
            {
                int latest = -1;
                double begin = double.MinValue;
                long latestId = 0;
                foreach (int strand in Live(touch))
                {
                    TouchLine line = lines.InstanceOf(strand).GetComponent<TouchLine>();
                    Assert.That(line.Connected, Is.True, "the line found both endpoints");
                    Assert.That(line.Line.enabled, Is.True);
                    Assert.That(InteractionEndpoints.TryGet(ActorOf(touch, strand), out InteractionEndpoint actor), Is.True);
                    Assert.That(Vector3.Distance(line.Line.GetPosition(1), actor.transform.position), Is.LessThan(1e-4f));
                    StreamView view = touch.View(strand);
                    if (latest < 0 || view.BeginTime > begin || (view.BeginTime == begin && view.Id.Value > latestId))
                    {
                        begin = view.BeginTime;
                        latestId = view.Id.Value;
                        latest = strand;
                    }
                }
                if (latest < 0) return;
                float twist = Float(touch, latest, ChannelSchemas.TouchFields.Twist);
                Assert.That(target.TryGetOutput(B.TorqueOutput, out Vector3 torque), Is.True);
                float expected = Remap(twist, B.TwistRange, B.TorqueRange);
                Assert.That(torque.y, Is.EqualTo(expected).Within(1e-4f), $"twist {twist:F1}");
                Assert.That(torque.x == 0f && torque.z == 0f, Is.True);
                checks++;
                if (Mathf.Abs(torque.y) > 0.01f) turning++;
            });
            Assert.That(checks, Is.GreaterThan(200), "frames with a live stream");
            Assert.That(turning, Is.GreaterThan(50), "the twist turned the wheel");
        }

        // ------------------------------------------------------------------ 5 Deform

        [Test]
        public void Deform_EachStreamsDeformerIsAtItsTouch_AndItsSlotReceivesTheStreamsValue()
        {
            Open(B.Deform);
            ControlChannel touch = Channel("touch");
            StreamPool pool = One<StreamPool>();
            ProceduralMeshRenderer host = One<ProceduralMeshRenderer>();
            // Vertex deformers run only on geometry bound to paths or on the surface stage: a
            // parametric plane has neither, and a deformer on it does nothing (found by the capture).
            Assert.That(host.GeneratorSettings.IsPathBound || host.GeneratorSettings.UsesSurfaceStage, Is.True,
                "the host runs vertex deformers");
            int checks = 0;
            Run(20.0, _ =>
            {
                foreach (int strand in Live(touch))
                {
                    GameObject instance = pool.InstanceOf(strand);
                    Assert.That(instance.transform.parent, Is.EqualTo(host.transform), "the deformer is under the surface's host");
                    VertexNormalOffsetDeformer deformer = instance.GetComponent<VertexNormalOffsetDeformer>();
                    Assert.That(ReferenceEquals(deformer.Target, host), Is.True, "the deformer is registered with the host");
                    TouchMarker place = instance.GetComponent<TouchMarker>();
                    Assert.That(Vector3.Distance(instance.transform.position, place.TouchPoint), Is.LessThan(1e-4f));
                    // The target evaluated after the step: the stream's speed of this frame, through the graph.
                    float speed = Float(touch, strand, ChannelSchemas.TouchFields.Speed);
                    float expected = Remap(speed, B.SpeedRange, B.AmplitudeRange);
                    Assert.That(deformer.TryGetOverride(0, out Vector3 amplitude), Is.True, "the amplitude slot was written");
                    Assert.That(amplitude.x, Is.EqualTo(expected).Within(1e-4f), $"speed {speed:F3}");
                    checks++;
                }
            });
            Assert.That(checks, Is.GreaterThan(300), "live streams were checked");
            Assert.That(pool.Made, Is.GreaterThanOrEqualTo(2), "several deformers at once");
        }

        // ------------------------------------------------------------------ 6 Hands

        [Test]
        public void Hands_FingertipsTouchThePads_ThePinchPadNeedsAPinch_AndTheMarkersFollowTheSmoothedStreams()
        {
            Open(B.Hands);
            ControlChannel raw = Channel("touch");
            ControlChannel smooth = Channel("touch-smooth");
            TouchSource pinchPad = Named<TouchSource>($"Pad {B.GatedPad + 1}");
            StreamPool markers = One<StreamPool>();
            int pinched = 0, smoothed = 0;
            Run(30.0, _ =>
            {
                foreach (int strand in Live(raw))
                {
                    if (SourceOf(raw, strand) != pinchPad.Endpoint.Id) continue;
                    Assert.That(Float(raw, strand, ChannelSchemas.TouchFields.Pinch), Is.GreaterThanOrEqualTo(0.7f), "only a pinch touches the middle pad");
                    pinched++;
                }
                foreach (int strand in Live(smooth))
                {
                    TouchMarker marker = markers.InstanceOf(strand).GetComponent<TouchMarker>();
                    Assert.That(InteractionEndpoints.TryGet(SourceOf(smooth, strand), out InteractionEndpoint pad), Is.True);
                    Vector3 local = smooth.View(strand).GetVector3(smooth.Schema.GetHandle(ChannelSchemas.TouchFields.Position));
                    Assert.That(Vector3.Distance(marker.TouchPoint, pad.transform.position + local), Is.LessThan(1e-4f));
                    smoothed++;
                }
            });
            foreach (HandTouchActors hand in _hands)
                Assert.That(hand.Joints.All(j => hand.ActorOf(j) != null), Is.True, $"{hand.Side}: an actor per joint");
            foreach (TouchSource pad in _sources)
                Assert.That(pad.StreamsBegun, Is.GreaterThan(0), $"{pad.name} was touched");
            Assert.That(pinchPad.Gated, Is.GreaterThan(0), "an open hand was refused or let go on the pinch pad");
            Assert.That(pinched, Is.GreaterThan(30), "pinching fingers touched the middle pad");
            Assert.That(smoothed, Is.GreaterThan(300));
            Assert.That(smooth.Counters.Begun, Is.EqualTo(raw.Counters.Begun), "a smoothed stream per raw stream");
        }

        // ------------------------------------------------------------------ 7 Double Tap

#if SONOSTHESIA_R3
        [TestCase(1.0 / 30.0)]
        [TestCase(1.0 / 60.0)]
        [TestCase(1.0 / 120.0)]
        public void DoubleTap_TwoDoubleTapsALoop_OnlyOnTheFastPad_AtAnyFrameRate(double frame)
        {
            Open(B.DoubleTap);
            DoubleTapRule rule = One<DoubleTapRule>();
            Assert.That(rule.Connect(), Is.True, "the rule found its two channels");
            ControlChannel doubles = Channel("double");
            const int loops = 3;
            // Start % TapLoop == 0: the run begins at the start of a loop.
            Run(loops * B.TapLoop - frame / 2, null, frame);
            rule.Disconnect();
            Assert.That(rule.DoubleTaps, Is.EqualTo(loops * B.DoubleTapsPerLoop));
            Assert.That(doubles.Counters.Begun, Is.EqualTo(loops * B.DoubleTapsPerLoop), "a stream per double tap");
            Assert.That(Named<TouchSource>("Single Pad").StreamsBegun, Is.EqualTo(loops * B.SingleTaps.Length), "every single tap was a touch");
        }
#endif
    }
}
