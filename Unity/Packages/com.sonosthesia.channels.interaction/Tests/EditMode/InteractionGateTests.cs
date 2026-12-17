using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>Gates (Phase 3 §5.4, M5): the built-in ones, continuous gates, and 1.x defect 12.</summary>
    public sealed class InteractionGateTests
    {
        private TouchRig _rig;

        [SetUp]
        public void SetUp() => _rig = new TouchRig("touch");

        [TearDown]
        public void TearDown() => _rig.Dispose();

        [Test]
        public void ApproachAnswersOnlyFromAbove()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            pad.gameObject.AddComponent<ApproachGate>().Configure(Vector3.up, 60f);
            TouchActor above = _rig.Actor("above", new Vector3(0f, 0.8f, 0f));
            TouchActor side = _rig.Actor("side", new Vector3(0.8f, 0f, 0f));
            TouchActor slanted = _rig.Actor("slanted", new Vector3(-0.8f, 0.8f, 0.3f));
            _rig.Frame(0.0);
            // In 0.1 s: straight down; from +x; down and across at 45°.
            above.transform.position = new Vector3(0f, 0.4f, 0f);
            side.transform.position = new Vector3(0.4f, 0f, 0f);
            slanted.transform.position = new Vector3(-0.4f, 0.4f, 0.3f);
            _rig.Frame(0.1);
            Assert.That(pad.StreamOf(above).IsValid, Is.True, "from above");
            Assert.That(pad.StreamOf(side).IsValid, Is.False, "from the side: 90° from the axis");
            Assert.That(pad.StreamOf(slanted).IsValid, Is.True, "45°, within the cone of 60°");
            Assert.That(pad.Holds(side), Is.True, "inside, without a stream");

            side.transform.position = new Vector3(0.4f, 0.3f, 0f);
            _rig.Frame(0.2);
            Assert.That(pad.StreamOf(side).IsValid, Is.False, "the entry is what counts, not where it goes after");
        }

        [Test]
        public void ApproachUsesTheEntryPositionForASlowEntry()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            pad.gameObject.AddComponent<ApproachGate>().Configure(Vector3.up, 60f);
            // Never sampled outside: a velocity of 0 at entry, so where it entered decides.
            TouchActor top = _rig.Actor("top", new Vector3(0.1f, 0.4f, 0f));
            TouchActor flank = _rig.Actor("flank", new Vector3(0.4f, 0.1f, 0f));
            _rig.Frame(0.0);
            Assert.That(pad.StreamOf(top).IsValid, Is.True);
            Assert.That(pad.StreamOf(flank).IsValid, Is.False);
        }

        [Test]
        public void ApproachIsInThePadsFrame()
        {
            // The pad turned 90° about z: its up axis is world -x.
            TouchSource pad = _rig.Pad("pad", Vector3.zero, rotation: Quaternion.Euler(0f, 0f, 90f));
            pad.gameObject.AddComponent<ApproachGate>().Configure(Vector3.up, 30f);
            TouchActor fromMinusX = _rig.Actor("from -x", new Vector3(-0.8f, 0f, 0f));
            TouchActor fromAbove = _rig.Actor("from above", new Vector3(0f, 0.8f, 0f));
            _rig.Frame(0.0);
            fromMinusX.transform.position = new Vector3(-0.4f, 0f, 0f);
            fromAbove.transform.position = new Vector3(0f, 0.4f, 0f);
            _rig.Frame(0.1);
            Assert.That(pad.StreamOf(fromMinusX).IsValid, Is.True, "world -x is the pad's up");
            Assert.That(pad.StreamOf(fromAbove).IsValid, Is.False, "world up is the pad's side");
        }

        [Test]
        public void AContinuousDistanceGateEndsTheStreamWithGated()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            pad.gameObject.AddComponent<DistanceGate>().Configure(0f, 0.3f);
            TouchActor actor = _rig.Actor("actor", new Vector3(0f, 0.2f, 0f));
            _rig.Frame(0.0);
            StreamId first = pad.StreamOf(actor);
            Assert.That(first.IsValid, Is.True);

            actor.transform.position = new Vector3(0f, 0.4f, 0f);
            _rig.Frame(0.1);
            Assert.That(_rig.ReasonOf(first), Is.EqualTo(StreamEndReason.Gated));
            Assert.That(pad.Gated, Is.EqualTo(1));

            actor.transform.position = new Vector3(0f, 0.2f, 0f);
            _rig.Frame(0.2);
            Assert.That(pad.StreamOf(actor).IsValid, Is.False, "after a gated end the actor waits until it leaves");
            actor.transform.position = TouchRig.Outside;
            _rig.Frame(0.3);
            actor.transform.position = new Vector3(0f, 0.2f, 0f);
            _rig.Frame(0.4);
            Assert.That(pad.StreamOf(actor).IsValid, Is.True, "and begins again when it comes back");
        }

        [Test]
        public void ADistanceGateThatIsNotContinuousIsAskedAtTheBeginOnly()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            pad.gameObject.AddComponent<DistanceGate>().Configure(0f, 0.3f, false);
            TouchActor actor = _rig.Actor("actor", new Vector3(0f, 0.2f, 0f));
            _rig.Frame(0.0);
            StreamId id = pad.StreamOf(actor);
            actor.transform.position = new Vector3(0f, 0.4f, 0f);
            _rig.Frame(0.1);
            Assert.That(pad.StreamOf(actor), Is.EqualTo(id), "goes on outside the range");

            TouchActor far = _rig.Actor("far", new Vector3(0.4f, 0.4f, 0f));
            _rig.Frame(0.2);
            Assert.That(pad.StreamOf(far).IsValid, Is.False, "refused at the begin");
        }

        [Test]
        public void TheActorsGatesCountAsWellAsTheSources()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            TouchActor actor = _rig.Actor("actor", new Vector3(0f, 0.2f, 0f));
            CountingGate gate = actor.gameObject.AddComponent<CountingGate>();
            gate.Allow = false;
            _rig.Frame(0.0);
            Assert.That(pad.StreamOf(actor).IsValid, Is.False);
            gate.Allow = true;
            _rig.Frame(0.1);
            Assert.That(pad.StreamOf(actor).IsValid, Is.True);
            Assert.That(gate.Last.Source, Is.SameAs(pad.Endpoint));
            Assert.That(gate.Last.Actor, Is.SameAs(actor.Endpoint));
            Assert.That(gate.Last.Body, Is.SameAs(actor));
        }

        /// <summary>1.x defect 12: an affordance gate was asked once, at the begin, and never again.</summary>
        [Test]
        public void AGateThatClosesAfterTheBeginEndsTheStream_Defect12()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            CountingGate gate = pad.gameObject.AddComponent<CountingGate>();
            gate.Continuous = true;
            TouchActor actor = _rig.Actor("actor", new Vector3(0f, 0.2f, 0f));
            _rig.Frame(0.0);
            StreamId id = pad.StreamOf(actor);
            _rig.Frame(0.1);
            Assert.That(_rig.Channel("touch").IsLive(id), Is.True);
            gate.Allow = false;
            _rig.Frame(0.2);
            Assert.That(_rig.ReasonOf(id), Is.EqualTo(StreamEndReason.Gated));
            Assert.That(gate.AskedWhileLive, Is.EqualTo(2));
        }

        /// <summary>
        /// 1.x defect 12, second half: a gate could be asked about a stream that had no value yet,
        /// and threw. Here a gate is asked about the actor's state at the step, and the stream is
        /// written in full in the step it begins: nothing to throw on, whatever happens to gates
        /// and actors between steps.
        /// </summary>
        [Test]
        public void AGateIsNeverAskedAboutAStreamWithNoValue_Defect12()
        {
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            CountingGate gate = pad.gameObject.AddComponent<CountingGate>();
            gate.Continuous = true;
            TouchActor actor = _rig.Actor("actor", new Vector3(0.1f, 0.2f, 0f));
            _rig.Frame(0.0);
            Assert.That(gate.Last.AtBegin, Is.True);
            Assert.That(Vector3.Distance(gate.Last.Position, new Vector3(0.1f, 0.2f, 0f)), Is.LessThan(1e-4f), "the candidate has the actor's position");
            ControlChannel channel = _rig.Channel("touch");
            Assert.That(channel.TryGetStrand(pad.StreamOf(actor), out int strand), Is.True);
            Vector3 written = channel.View(strand).GetVector3(channel.Schema.GetHandle("position"));
            Assert.That(Vector3.Distance(written, gate.Last.Position), Is.LessThan(1e-4f), "the stream holds it from its first step");

            Assert.DoesNotThrow(() =>
            {
                Object.DestroyImmediate(gate);
                _rig.Frame(0.1);
                TouchActor other = _rig.Actor("other", new Vector3(-0.1f, 0.2f, 0f));
                other.gameObject.AddComponent<CountingGate>().Continuous = true;
                _rig.Frame(0.2);
                Object.DestroyImmediate(other.gameObject);
                _rig.Frame(0.3);
                Object.DestroyImmediate(actor.gameObject);
                _rig.Frame(0.4);
            });
            Assert.That(_rig.Channel("touch").LiveCount, Is.Zero);
        }
    }
}
