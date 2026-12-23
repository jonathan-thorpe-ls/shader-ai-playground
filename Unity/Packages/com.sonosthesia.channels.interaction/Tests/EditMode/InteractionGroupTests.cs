using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>Groups and kill zones (Phase 3 §5.4, M6), and 1.x defect 11.</summary>
    public sealed class InteractionGroupTests
    {
        private TouchRig _rig;

        [TearDown]
        public void TearDown() => _rig?.Dispose();

        private static Vector3 At(TouchSource pad, float dx = 0f) => pad.transform.position + new Vector3(dx, 0.2f, 0f);

        /// <summary>
        /// An outer group of 3 that refuses, holding an inner group of 2 that steals (pads 1 and 2)
        /// and two pads of its own (3 and 4). Worked out by hand: each begin below asks the inner
        /// group (if it is under it) and the outer one, nearest first, each with its own rule.
        /// </summary>
        [Test]
        public void NestedGroupsEachApplyTheirOwnLimitAndRule_Defect11()
        {
            _rig = new TouchRig("touch");
            GameObject outerNode = _rig.Node("outer");
            InteractionGroup outer = outerNode.AddComponent<InteractionGroup>();
            outer.Configure(3, InteractionGroupFullPolicy.Refuse);
            GameObject innerNode = _rig.Node("inner", outerNode);
            InteractionGroup inner = innerNode.AddComponent<InteractionGroup>();
            inner.Configure(2, InteractionGroupFullPolicy.StealOldest);
            TouchSource p1 = _rig.Pad("p1", new Vector3(0f, 0f, 0f), parent: innerNode);
            TouchSource p2 = _rig.Pad("p2", new Vector3(2f, 0f, 0f), parent: innerNode);
            TouchSource p3 = _rig.Pad("p3", new Vector3(4f, 0f, 0f), parent: outerNode);
            TouchSource p4 = _rig.Pad("p4", new Vector3(6f, 0f, 0f), parent: outerNode);

            TouchActor a1 = _rig.Actor("a1", At(p1, -0.2f));
            _rig.Frame(0.0);
            TouchActor a2 = _rig.Actor("a2", At(p2));
            _rig.Frame(0.1);
            StreamId s1 = p1.StreamOf(a1), s2 = p2.StreamOf(a2);
            Assert.That((inner.Count, outer.Count), Is.EqualTo((2, 2)));

            // The inner group is full and steals its oldest; the outer one has room.
            TouchActor a3 = _rig.Actor("a3", At(p1, 0.2f));
            _rig.Frame(0.2);
            Assert.That(_rig.ReasonOf(s1), Is.EqualTo(StreamEndReason.Stolen), "a1's stream, the oldest of the inner group");
            Assert.That(p1.StreamOf(a3).IsValid, Is.True);
            Assert.That((inner.Count, outer.Count), Is.EqualTo((2, 2)));
            Assert.That(p1.StreamOf(a1).IsValid, Is.False, "a stolen actor waits until it leaves");

            TouchActor a4 = _rig.Actor("a4", At(p3));
            _rig.Frame(0.3);
            Assert.That(p3.StreamOf(a4).IsValid, Is.True);
            Assert.That((inner.Count, outer.Count), Is.EqualTo((2, 3)));

            // The outer group is full and refuses; it does not steal (its own rule, not the inner one's).
            TouchActor a5 = _rig.Actor("a5", At(p4));
            _rig.Frame(0.4);
            Assert.That(p4.StreamOf(a5).IsValid, Is.False);
            Assert.That(outer.Refused, Is.EqualTo(1));

            // Under both: the inner group would steal, but the outer one refuses, so nothing is
            // stolen (1.x defect 11 applied the child's rule to its ancestors).
            TouchActor a6 = _rig.Actor("a6", At(p2, 0.2f));
            _rig.Frame(0.5);
            Assert.That(p2.StreamOf(a6).IsValid, Is.False);
            Assert.That(_rig.ReasonOf(s2), Is.EqualTo(StreamEndReason.None), "nothing stolen when a group refuses");
            Assert.That(outer.Refused, Is.EqualTo(2));
            Assert.That(inner.Stolen, Is.EqualTo(1));
            Assert.That(inner.Refused, Is.Zero);
            Assert.That(p4.Refused + p2.Refused, Is.EqualTo(2));
            Assert.That((inner.Peak, outer.Peak), Is.EqualTo((2, 3)));

            // A stream that ends frees its place in every group above it.
            a4.transform.position = TouchRig.Outside;
            _rig.Frame(0.6);
            Assert.That((inner.Count, outer.Count), Is.EqualTo((2, 2)));
            a5.transform.position = TouchRig.Outside;
            _rig.Frame(0.7);
            a5.transform.position = At(p4);
            _rig.Frame(0.8);
            Assert.That(p4.StreamOf(a5).IsValid, Is.True, "a refused actor begins after it has left and come back");
        }

        [Test]
        public void AGroupStealsAcrossChannels()
        {
            _rig = new TouchRig("left", "right");
            GameObject node = _rig.Node("group");
            InteractionGroup group = node.AddComponent<InteractionGroup>();
            group.Configure(1, InteractionGroupFullPolicy.StealOldest);
            TouchSource left = _rig.Pad("left pad", new Vector3(0f, 0f, 0f), "left", node);
            TouchSource right = _rig.Pad("right pad", new Vector3(2f, 0f, 0f), "right", node);

            TouchActor a = _rig.Actor("a", At(left));
            _rig.Frame(0.0);
            StreamId first = left.StreamOf(a);
            TouchActor b = _rig.Actor("b", At(right));
            _rig.Frame(0.1);
            Assert.That(_rig.ReasonOf(first), Is.EqualTo(StreamEndReason.Stolen));
            Assert.That(_rig.Ended.Exists(e => e.Channel == "left" && e.End.Id == first), Is.True, "ended on its own channel");
            Assert.That(right.StreamOf(b).IsValid, Is.True);
            Assert.That(_rig.Channel("left").LiveCount + _rig.Channel("right").LiveCount, Is.EqualTo(1));
            Assert.That(group.Stolen, Is.EqualTo(1));
        }

        [Test]
        public void AGroupThatIsDisabledLimitsNothing()
        {
            _rig = new TouchRig("touch");
            GameObject node = _rig.Node("group");
            InteractionGroup group = node.AddComponent<InteractionGroup>();
            group.Configure(1, InteractionGroupFullPolicy.Refuse);
            group.enabled = false;
            TouchSource pad = _rig.Pad("pad", Vector3.zero, parent: node);
            _rig.Actor("a", At(pad, -0.2f));
            _rig.Actor("b", At(pad, 0.2f));
            _rig.Frame(0.0);
            Assert.That(_rig.Channel("touch").LiveCount, Is.EqualTo(2));
        }

        [Test]
        public void AKillZoneEndsStreamsAndHoldsBeginsWhileTheActorIsInside()
        {
            _rig = new TouchRig("touch");
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            // The zone covers the +x half of the pad.
            InteractionKillZone zone = _rig.KillZone("zone", new Vector3(0.375f, 0f, 0f), new Vector3(0.25f, 2f, 2f), InteractionLayers.Everything);
            TouchActor a = _rig.Actor("a", new Vector3(-0.3f, 0.2f, 0f));
            TouchActor waits = _rig.Actor("waits", new Vector3(0.4f, 0.2f, 0.2f));
            _rig.Frame(0.0);
            StreamId id = pad.StreamOf(a);
            Assert.That(id.IsValid, Is.True);
            Assert.That(pad.Holds(waits) && !pad.StreamOf(waits).IsValid, Is.True, "nothing begins inside the zone");

            a.transform.position = new Vector3(0.4f, 0.2f, -0.2f);
            _rig.Frame(0.1);
            Assert.That(_rig.ReasonOf(id), Is.EqualTo(StreamEndReason.Killed));
            Assert.That((zone.Killed, pad.Killed), Is.EqualTo((1L, 1L)));

            waits.transform.position = new Vector3(-0.3f, 0.2f, 0.2f);
            a.transform.position = new Vector3(-0.3f, 0.2f, -0.2f);
            _rig.Frame(0.2);
            Assert.That(pad.StreamOf(waits).IsValid, Is.True, "an actor held by the zone begins once it is out");
            Assert.That(pad.StreamOf(a).IsValid, Is.False, "a killed actor waits until it leaves the pad");
        }

        [Test]
        public void AKillZoneActsOnlyOnTheLayersItNames()
        {
            _rig = new TouchRig("touch");
            TouchSource pad = _rig.Pad("pad", Vector3.zero);
            _rig.KillZone("zone", Vector3.zero, Vector3.one * 2f, InteractionLayers.Layer(3));
            TouchActor spared = _rig.Actor("spared", new Vector3(0f, 0.2f, 0f));
            spared.Endpoint.Configure("", InteractionLayers.Layer(1));
            TouchActor killed = _rig.Actor("killed", new Vector3(0.2f, 0.2f, 0f));
            killed.Endpoint.Configure("", InteractionLayers.Layer(1).With(3));
            _rig.Frame(0.0);
            Assert.That(pad.StreamOf(spared).IsValid, Is.True);
            Assert.That(pad.StreamOf(killed).IsValid, Is.False);
        }
    }
}
