using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// Touch volumes and actors (Phase 3 §5.3, M4), driven frame by frame in Edit Mode: the
    /// source finds contacts by overlap tests at the colliders' poses, so a test moves its
    /// actors, sets the hub's clock and calls <see cref="TouchSource.Tick"/>.
    /// </summary>
    public sealed class TouchSourceTests
    {
        private readonly List<Object> _made = new();
        private readonly List<StrandEvent> _ended = new();
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private TouchSource _source;
        private bool _record = true;

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            _ended.Clear();
            _record = true;
        }

        /// <summary>
        /// A hub on a manual clock with a channel 'touch', and a pad: a box of 1 m scaled by 2 (a
        /// cube of 2 m), at (1, 0, 0), turned 90° about up. Its local z is world x, its local x is
        /// world -z, and lengths stay in metres (the frame leaves scale out).
        /// </summary>
        private void Build(TouchDistanceMode mode = TouchDistanceMode.FromCentre, float maximum = 0f, int maximumStrands = 1024)
        {
            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: Mathf.Min(16, maximumStrands), maximumStrands: maximumStrands));
            Assert.That(_hub.TryGetChannel("touch", out _channel), Is.True, string.Join("; ", _hub.Problems));

            GameObject pad = new("pad");
            pad.transform.SetParent(root.transform, false);
            pad.transform.SetPositionAndRotation(new Vector3(1f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            pad.transform.localScale = Vector3.one * 2f;
            BoxCollider box = pad.AddComponent<BoxCollider>();
            _source = pad.AddComponent<TouchSource>();
            _source.Configure("touch", box, mode, maximum);
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private TouchActor Actor(string name, Vector3 position, float radius = 0.05f)
        {
            GameObject go = Made(new GameObject(name));
            go.transform.position = position;
            go.AddComponent<SphereCollider>().radius = radius;
            return go.AddComponent<TouchActor>();
        }

        private static readonly Vector3 Outside = new(6f, 0f, 0f);

        /// <summary>One physics step at <paramref name="time"/>: the source reads, then the hub steps.</summary>
        private void Frame(double time)
        {
            _hub.ManualTime = time;
            _source.Tick();
            _hub.StepManual(time);
            if (!_record) return;
            foreach (StrandEvent end in _channel.Ended)
                _ended.Add(end);
        }

        private StreamView View(TouchActor actor)
        {
            StreamId id = _source.StreamOf(actor);
            Assert.That(id.IsValid, Is.True, $"{actor.name} has a stream");
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            return _channel.View(strand);
        }

        private Vector3 V(StreamView view, string field) => view.GetVector3(_channel.Schema.GetHandle(field));
        private float F(StreamView view, string field) => view.GetFloat(_channel.Schema.GetHandle(field));
        private int I(StreamView view, string field) => view.GetId(_channel.Schema.GetHandle(field));

        private static void AreClose(Vector3 actual, Vector3 expected, string what) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-3f), $"{what}: {actual:F4}, expected {expected:F4}");

        private StrandEvent EndOf(StreamId id)
        {
            foreach (StrandEvent end in _ended)
                if (end.Id == id)
                    return end;
            Assert.Fail($"no end for {id}");
            return default;
        }

        [Test]
        public void RawFieldsMatchValuesWorkedOutByHand()
        {
            Build();
            // World offset from the pad (0.3, 0.2, 0.3): local (-0.3, 0.2, 0.3).
            TouchActor actor = Actor("finger", new Vector3(1.3f, 0.2f, 0.3f));
            actor.SetHandValues(0.5f, 0.25f, 1.5f);
            Frame(1.0);
            StreamView view = View(actor);
            Assert.That(I(view, "source"), Is.EqualTo(_source.Endpoint.Id));
            Assert.That(I(view, "actor"), Is.EqualTo(actor.Endpoint.Id));
            AreClose(V(view, "startPosition"), new Vector3(-0.3f, 0.2f, 0.3f), "startPosition");
            AreClose(V(view, "position"), new Vector3(-0.3f, 0.2f, 0.3f), "position");
            AreClose(V(view, "velocity"), Vector3.zero, "velocity at the first sample");
            Assert.That(F(view, "speed"), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(F(view, "distance"), Is.EqualTo(Mathf.Sqrt(0.22f)).Within(1e-4f), "from the centre, in metres: |(-0.3, 0.2, 0.3)|");
            Assert.That(F(view, "twist"), Is.EqualTo(0f).Within(1e-3f));
            Assert.That(F(view, "pinch"), Is.EqualTo(0.5f));
            Assert.That(F(view, "curl"), Is.EqualTo(0.25f));
            Assert.That(F(view, "grip"), Is.EqualTo(1f), "clamped to 1");

            // 0.06 m along world -z (local +x) in 0.1 s, and a turn of 100° about up.
            actor.transform.SetPositionAndRotation(new Vector3(1.3f, 0.2f, 0.24f), Quaternion.Euler(0f, 100f, 0f));
            Frame(1.1);
            view = View(actor);
            AreClose(V(view, "startPosition"), new Vector3(-0.3f, 0.2f, 0.3f), "startPosition is fixed");
            AreClose(V(view, "position"), new Vector3(-0.24f, 0.2f, 0.3f), "position");
            AreClose(V(view, "velocity"), new Vector3(0.6f, 0f, 0f), "velocity, in the pad's axes");
            Assert.That(F(view, "speed"), Is.EqualTo(0.6f).Within(1e-3f));
            Assert.That(F(view, "distance"), Is.EqualTo(Mathf.Sqrt(0.1876f)).Within(1e-4f));
            Assert.That(F(view, "twist"), Is.EqualTo(100f).Within(0.01f));

            // The twist accumulates past 180°.
            actor.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
            Frame(1.2);
            Assert.That(F(View(actor), "twist"), Is.EqualTo(200f).Within(0.01f));
            AreClose(V(View(actor), "velocity"), Vector3.zero, "still");
            actor.transform.rotation = Quaternion.Euler(0f, 300f, 0f);
            Frame(1.3);
            Assert.That(F(View(actor), "twist"), Is.EqualTo(300f).Within(0.01f));
            Assert.That(_channel.Counters.Begun, Is.EqualTo(1));
        }

        [Test]
        public void DistanceAlongUpIsTheHeightAboveTheCentre()
        {
            Build(TouchDistanceMode.AlongUp);
            TouchActor actor = Actor("finger", new Vector3(1.3f, 0.2f, 0.3f));
            Frame(0.0);
            Assert.That(F(View(actor), "distance"), Is.EqualTo(0.2f).Within(1e-4f));
            actor.transform.position = new Vector3(1.3f, -0.4f, 0.3f);
            Frame(0.1);
            Assert.That(F(View(actor), "distance"), Is.EqualTo(-0.4f).Within(1e-4f), "below the centre: negative");
        }

        [Test]
        public void VelocityIsKnownAtEntryWhenTheActorWasSampledOutside()
        {
            Build();
            TouchActor actor = Actor("finger", new Vector3(1f, 1.5f, 0f));
            Frame(0.0);
            Assert.That(_source.Holds(actor), Is.False);
            actor.transform.position = new Vector3(1f, 0.9f, 0f);
            Frame(0.1);
            // 0.6 m down in 0.1 s: -6 m/s along the pad's up axis.
            AreClose(V(View(actor), "velocity"), new Vector3(0f, -6f, 0f), "velocity at entry");
        }

        [Test]
        public void StreamsEndWhenTheActorLeavesOrEitherSideIsDisabled()
        {
            Build();
            TouchActor leaver = Actor("leaver", new Vector3(1f, 0f, 0.5f));
            TouchActor lost = Actor("lost", new Vector3(1f, 0f, -0.5f));
            TouchActor stays = Actor("stays", new Vector3(1.5f, 0f, 0f));
            Frame(0.0);
            StreamId leaverId = _source.StreamOf(leaver), lostId = _source.StreamOf(lost), staysId = _source.StreamOf(stays);
            Assert.That(_channel.LiveCount, Is.EqualTo(3));

            leaver.transform.position = Outside;
            lost.enabled = false;
            Frame(0.1);
            Assert.That(EndOf(leaverId).Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(EndOf(lostId).Reason, Is.EqualTo(StreamEndReason.SourceLost), "a disabled actor");
            Assert.That(_channel.LiveCount, Is.EqualTo(1));

            _source.enabled = false;
            _hub.StepManual(0.2);
            foreach (StrandEvent end in _channel.Ended) _ended.Add(end);
            Assert.That(EndOf(staysId).Reason, Is.EqualTo(StreamEndReason.SourceLost), "a disabled source");
            Assert.That(_channel.LiveCount, Is.EqualTo(0));
        }

        [Test]
        public void AnActorWhoseColliderIsDisabledIsLost()
        {
            Build();
            TouchActor actor = Actor("finger", new Vector3(1f, 0f, 0f));
            Frame(0.0);
            StreamId id = _source.StreamOf(actor);
            actor.Body.enabled = false;
            Frame(0.1);
            Assert.That(EndOf(id).Reason, Is.EqualTo(StreamEndReason.SourceLost));
        }

        /// <summary>
        /// 1.x defect 10: the maximum length ended the streams of others, and a new stream by the
        /// same actor. Here it ends only its own stream, at the exact time the length ran out, and
        /// the actor begins again only after it has left.
        /// </summary>
        [Test]
        public void MaximumLengthEndsOnlyItsOwnStream_AtTheExactTime_Defect10()
        {
            Build(maximum: 1f);
            TouchActor a = Actor("a", new Vector3(1f, 0f, 0.5f));
            TouchActor b = Actor("b", Outside);
            Frame(0.0);
            StreamId first = _source.StreamOf(a);
            Frame(0.3);
            b.transform.position = new Vector3(1f, 0f, -0.5f);
            Frame(0.6);
            StreamId bId = _source.StreamOf(b);
            Frame(0.9);
            Assert.That(_ended, Is.Empty);

            Frame(1.2);
            Assert.That(_ended.Count, Is.EqualTo(1), "only a's stream");
            Assert.That(_ended[0].Id, Is.EqualTo(first));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.TimedOut));
            Assert.That(_ended[0].Time, Is.EqualTo(1.0).Within(1e-9), "at the exact time, not at the step that noticed it");
            Assert.That(_source.StreamOf(b), Is.EqualTo(bId), "b's stream is untouched");
            Assert.That(_channel.IsLive(bId), Is.True);
            Assert.That(_source.TimedOut, Is.EqualTo(1));

            Frame(1.5);
            Assert.That(_source.Holds(a) && !_source.StreamOf(a).IsValid, Is.True, "a stays inside with no stream");
            a.transform.position = Outside;
            Frame(1.65);
            Assert.That(_source.Holds(a), Is.False);

            a.transform.position = new Vector3(1f, 0f, 0.5f);
            Frame(1.8);
            StreamId second = _source.StreamOf(a);
            Assert.That(second.IsValid && second != first, Is.True, "a new stream after a left and came back");
            Assert.That(EndOf(bId).Reason, Is.EqualTo(StreamEndReason.TimedOut));
            Assert.That(EndOf(bId).Time, Is.EqualTo(1.6).Within(1e-9));
            Assert.That(_channel.IsLive(second), Is.True, "the new stream is not ended by b's limit, nor by a's first");

            Frame(2.1);
            Frame(2.4);
            Frame(2.7);
            Assert.That(_channel.IsLive(second), Is.True, "0.9 s old");
            Frame(3.0);
            Assert.That(EndOf(second).Time, Is.EqualTo(2.8).Within(1e-9));
        }

        /// <summary>1.x defect 10, second half: the gates were asked twice per step. Here each gate is asked once.</summary>
        [Test]
        public void GatesAreAskedOncePerStep_Defect10()
        {
            Build();
            CountingGate atBegin = _source.gameObject.AddComponent<CountingGate>();
            TouchActor a = Actor("a", new Vector3(1f, 0f, 0.5f));
            CountingGate continuous = a.gameObject.AddComponent<CountingGate>();
            continuous.Continuous = true;

            Frame(0.0);
            Assert.That(_source.StreamOf(a).IsValid, Is.True);
            Assert.That((atBegin.AskedAtBegin, continuous.AskedAtBegin), Is.EqualTo((1, 1)), "each gate once at the begin");
            for (int i = 1; i <= 5; i++)
                Frame(0.1 * i);
            Assert.That(atBegin.AskedWhileLive, Is.Zero, "a gate that is not continuous is asked at the begin only");
            Assert.That(continuous.AskedWhileLive, Is.EqualTo(5), "a continuous gate once per step");
            Assert.That((atBegin.AskedAtBegin, continuous.AskedAtBegin), Is.EqualTo((1, 1)));

            // A gate that refuses is asked again at each step, once, until it allows.
            atBegin.Allow = false;
            TouchActor b = Actor("b", new Vector3(1f, 0f, -0.5f));
            for (int i = 6; i <= 8; i++)
                Frame(0.1 * i);
            Assert.That(_source.StreamOf(b).IsValid, Is.False);
            Assert.That(atBegin.AskedAtBegin, Is.EqualTo(4), "once per step while b waits");
            atBegin.Allow = true;
            Frame(0.9);
            Assert.That(_source.StreamOf(b).IsValid, Is.True, "b begins once the gate allows it");
            Assert.That(atBegin.AskedAtBegin, Is.EqualTo(5));
        }

        [Test]
        public void EndpointsWhoseLayersDoNotIntersectNeverTouch()
        {
            Build();
            _source.Endpoint.Configure("", InteractionLayers.Layer(1));
            TouchActor a = Actor("a", new Vector3(1f, 0f, 0f));
            a.Endpoint.Configure("", InteractionLayers.Layer(2));
            TouchActor b = Actor("b", new Vector3(1.2f, 0f, 0f));
            b.Endpoint.Configure("", InteractionLayers.Layer(1));
            Frame(0.0);
            Assert.That(_source.StreamOf(a).IsValid, Is.False);
            Assert.That(_source.StreamOf(b).IsValid, Is.True);
            a.Endpoint.Configure("", InteractionLayers.Layer(1).With(2));
            Frame(0.1);
            Assert.That(_source.StreamOf(a).IsValid, Is.True, "asked again at each step: a begins once its layers intersect");
        }

        [Test]
        public void AFullChannelRefusesAndTheActorWaitsUntilItLeaves()
        {
            Build(maximumStrands: 1);
            TouchActor a = Actor("a", new Vector3(1f, 0f, 0.5f));
            TouchActor b = Actor("b", new Vector3(1f, 0f, -0.5f));
            Frame(0.0);
            Assert.That(_channel.LiveCount, Is.EqualTo(1));
            Frame(0.1);
            Frame(0.2);
            Assert.That(_channel.LiveCount, Is.EqualTo(1));
            Assert.That(_channel.Counters.Begun, Is.EqualTo(1), "the refused actor does not knock at every step");
        }

        [Test]
        public void EightActorsAllocateNothingPerStep()
        {
            Build();
            const int count = 8;
            TouchActor[] actors = new TouchActor[count];
            for (int i = 0; i < count; i++)
                actors[i] = Actor($"actor {i}", Outside);
            Vector3 centre = new(1f, 0f, 0f);
            double time = 0;
            // Each actor circles the pad at 1.2 m: inside near the middle of each side, outside
            // near the corners, so streams begin and end while it is measured.
            void Step()
            {
                time += 1.0 / 60.0;
                for (int i = 0; i < count; i++)
                {
                    float angle = (float)(time * 1.5) + i * Mathf.PI * 2f / count;
                    actors[i].transform.SetPositionAndRotation(
                        centre + new Vector3(Mathf.Cos(angle), 0.1f * i - 0.4f, Mathf.Sin(angle)) * 1.2f,
                        Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f));
                }
                Frame(time);
            }
            _record = false;
            for (int i = 0; i < 300; i++)
                Step();
            long begun = _channel.Counters.Begun;
            Action window = () =>
            {
                for (int i = 0; i < 120; i++)
                    Step();
            };
            long bytes = AllocationProbe.SteadyAllocation(window);
            Assert.That(_channel.Counters.Begun, Is.GreaterThan(begun), "streams began while measured");
            Assert.That(bytes, Is.Zero, "bytes over 120 steps of 8 actors");
        }
    }
}
