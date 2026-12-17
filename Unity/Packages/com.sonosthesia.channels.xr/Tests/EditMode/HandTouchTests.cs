using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Channels.XR.Tests
{
    /// <summary>
    /// Hands and controllers as touch actors (Phase 3 §5.5, M7 and M8), with scripted providers
    /// only: no test needs a device (rule 5). Each frame moves the hands, then ticks the pad,
    /// then steps the hub, as the execution order does in Play Mode.
    /// </summary>
    public sealed class HandTouchTests
    {
        private readonly List<Object> _made = new();
        private readonly List<StrandEvent> _ended = new();
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private TouchSource _pad;
        private ScriptedHandProvider _hands;
        private HandTouchActors _right;

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            _ended.Clear();
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>A hub with 'touch', a pad (a box of 20 cm at the origin) and a scripted right hand.</summary>
        private void Build(params HandJoint[] joints)
        {
            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("touch", ChannelSchemas.TouchName));
            Assert.That(_hub.TryGetChannel("touch", out _channel), Is.True);
            GameObject pad = new("pad");
            pad.transform.SetParent(root.transform, false);
            BoxCollider box = pad.AddComponent<BoxCollider>();
            box.size = Vector3.one * 0.2f;
            _pad = pad.AddComponent<TouchSource>();
            _pad.Configure("touch", box);

            GameObject rig = Made(new GameObject("hands"));
            _hands = rig.AddComponent<ScriptedHandProvider>();
            _right = rig.AddComponent<HandTouchActors>();
            _right.Configure(_hands, HandSide.Right, joints.Length > 0 ? joints : null);
        }

        private void Frame(double time)
        {
            _hub.ManualTime = time;
            _right.Tick();
            _pad.Tick();
            _hub.StepManual(time);
            foreach (StrandEvent end in _channel.Ended)
                _ended.Add(end);
        }

        private StreamView ViewOf(TouchActor actor)
        {
            StreamId id = _pad.StreamOf(actor);
            Assert.That(id.IsValid, Is.True, $"{actor.name} has a stream");
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            return _channel.View(strand);
        }

        private float F(StreamView view, string field) => view.GetFloat(_channel.Schema.GetHandle(field));

        /// <summary>A hand given in full: every joint far away, the index tip at <paramref name="indexTip"/>.</summary>
        private static HandState Given(Vector3 indexTip, float pinch, float indexCurl, float grip, bool tracked = true)
        {
            HandState state = new() { Tracked = tracked, Pinch = pinch, Grip = grip };
            for (int j = 0; j < HandState.JointCount; j++)
                state.Joints[j] = new Pose(new Vector3(5f + j, 5f, 5f), Quaternion.identity);
            state[HandJoint.IndexTip] = new Pose(indexTip, Quaternion.identity);
            for (int f = 0; f < HandState.FingerCount; f++)
                state.Curl[f] = 0.1f * f;
            state.Curl[(int)HandFinger.Index] = indexCurl;
            return state;
        }

        [Test]
        public void TheScriptedHandProviderGivesWhatItWasGiven()
        {
            Build();
            HandState given = Given(new Vector3(0.01f, 0.02f, 0.03f), 0.8f, 0.4f, 0.6f);
            _hands.SetJoints(HandSide.Right, given);
            HandState read = new();
            _hands.ReadHand(HandSide.Right, read);
            Assert.That(read.Tracked, Is.True);
            for (int j = 0; j < HandState.JointCount; j++)
                Assert.That(read.Joints[j], Is.EqualTo(given.Joints[j]), ((HandJoint)j).ToString());
            Assert.That((read.Pinch, read.Grip, read.Curl[1], read.Curl[4]), Is.EqualTo((0.8f, 0.6f, 0.4f, 0.4f)));

            // A computed hand: the palm 8 cm along the wrist's forward axis; a full pinch brings
            // the thumb to the index.
            Pose wrist = new(new Vector3(1f, 1f, 1f), Quaternion.Euler(0f, 90f, 0f));
            _hands.SetHand(HandSide.Right, true, wrist, pinch: 0f);
            _hands.ReadHand(HandSide.Right, read);
            Assert.That(Vector3.Distance(read[HandJoint.Palm].position, new Vector3(1.08f, 1f, 1f)), Is.LessThan(1e-5f));
            float open = Vector3.Distance(read[HandJoint.ThumbTip].position, read[HandJoint.IndexTip].position);
            _hands.SetHand(HandSide.Right, true, wrist, pinch: 1f);
            _hands.ReadHand(HandSide.Right, read);
            float closed = Vector3.Distance(read[HandJoint.ThumbTip].position, read[HandJoint.IndexTip].position);
            Assert.That(closed, Is.LessThan(0.2f * open), $"pinched {closed:F3} m against {open:F3} m open");

            _hands.SetTracked(HandSide.Right, false);
            _hands.ReadHand(HandSide.Right, read);
            Assert.That(read.Tracked, Is.False);
            _hands.ReadHand(HandSide.Left, read);
            Assert.That(read.Tracked, Is.True, "the left hand is tracked at its pose by default");
        }

        [Test]
        public void TheScriptedControllerProviderGivesWhatItWasGiven()
        {
            GameObject go = Made(new GameObject("controllers"));
            ScriptedControllerProvider provider = go.AddComponent<ScriptedControllerProvider>();
            Pose pose = new(new Vector3(0.1f, 1.2f, 0.3f), Quaternion.Euler(10f, 20f, 30f));
            provider.SetController(HandSide.Left, true, pose, 0.7f, 0.2f);
            ControllerState state = provider.ReadController(HandSide.Left);
            Assert.That(state.Tracked, Is.True);
            Assert.That(state.Pose, Is.EqualTo(pose));
            Assert.That((state.Trigger, state.Grip), Is.EqualTo((0.7f, 0.2f)));

            GameObject target = Made(new GameObject("target"));
            target.transform.position = new Vector3(2f, 0f, 0f);
            provider.Follow(HandSide.Right, target.transform);
            Assert.That(provider.ReadController(HandSide.Right).Pose.position, Is.EqualTo(new Vector3(2f, 0f, 0f)));
            target.SetActive(false);
            Assert.That(provider.ReadController(HandSide.Right).Tracked, Is.False, "an inactive target is not tracked");
        }

        [Test]
        public void AnActorPerChosenJointFollowsItsPose()
        {
            Build(HandJoint.IndexTip, HandJoint.ThumbTip, HandJoint.Palm);
            Pose wrist = new(new Vector3(0f, 0.3f, -0.1f), Quaternion.Euler(30f, 0f, 0f));
            _hands.SetHand(HandSide.Right, true, wrist, pinch: 0.3f, curl: 0.2f);
            Frame(0.0);
            HandState expected = new();
            _hands.ReadHand(HandSide.Right, expected);
            foreach (HandJoint joint in new[] { HandJoint.IndexTip, HandJoint.ThumbTip, HandJoint.Palm })
            {
                TouchActor actor = _right.ActorOf(joint);
                Assert.That(actor, Is.Not.Null, joint.ToString());
                Assert.That(actor.enabled, Is.True);
                Assert.That(Vector3.Distance(actor.transform.position, expected[joint].position), Is.LessThan(1e-5f), joint.ToString());
            }
            Assert.That(_right.ActorOf(HandJoint.MiddleTip), Is.Null, "a joint not chosen has no actor");
            Assert.That(((SphereCollider)_right.ActorOf(HandJoint.Palm).Body).radius, Is.EqualTo(0.03f));
            Assert.That(((SphereCollider)_right.ActorOf(HandJoint.IndexTip).Body).radius, Is.EqualTo(0.01f));
            Assert.That(_right.ActorOf(HandJoint.IndexTip).gameObject.hideFlags & HideFlags.DontSave, Is.EqualTo(HideFlags.DontSave), "not saved with the scene");
        }

        [Test]
        public void PinchCurlAndGripReachTheTouchFields()
        {
            Build(HandJoint.IndexTip, HandJoint.Palm);
            _hands.SetJoints(HandSide.Right, Given(new Vector3(0f, 0.05f, 0f), 0.8f, 0.4f, 0.6f));
            Frame(0.0);
            StreamView view = ViewOf(_right.ActorOf(HandJoint.IndexTip));
            Assert.That(F(view, "pinch"), Is.EqualTo(0.8f).Within(1e-6f));
            Assert.That(F(view, "curl"), Is.EqualTo(0.4f).Within(1e-6f), "the index tip's curl is the index finger's");
            Assert.That(F(view, "grip"), Is.EqualTo(0.6f).Within(1e-6f));
            Assert.That(_pad.StreamOf(_right.ActorOf(HandJoint.Palm)).IsValid, Is.False, "the palm is far away");
            Assert.That(_right.State.CurlOf(HandJoint.Palm), Is.EqualTo(0.25f * (0.4f + 0.2f + 0.3f + 0.4f)).Within(1e-6f), "the palm's curl is the mean of the four fingers");

            HandState stronger = Given(new Vector3(0f, 0.04f, 0f), 1f, 0.9f, 0.2f);
            _hands.SetJoints(HandSide.Right, stronger);
            Frame(0.1);
            view = ViewOf(_right.ActorOf(HandJoint.IndexTip));
            Assert.That((F(view, "pinch"), F(view, "curl"), F(view, "grip")), Is.EqualTo((1f, 0.9f, 0.2f)), "changing fields follow");
        }

        [Test]
        public void AHandThatLosesTrackingEndsItsStreamsWithSourceLost()
        {
            Build(HandJoint.IndexTip, HandJoint.ThumbTip);
            HandState hand = Given(new Vector3(0f, 0.05f, 0f), 0f, 0f, 0f);
            hand[HandJoint.ThumbTip] = new Pose(new Vector3(0.05f, 0.05f, 0f), Quaternion.identity);
            _hands.SetJoints(HandSide.Right, hand);
            Frame(0.0);
            StreamId index = _pad.StreamOf(_right.ActorOf(HandJoint.IndexTip));
            StreamId thumb = _pad.StreamOf(_right.ActorOf(HandJoint.ThumbTip));
            Assert.That(index.IsValid && thumb.IsValid, Is.True);

            _hands.SetTracked(HandSide.Right, false);
            Frame(0.1);
            Assert.That(_ended.Count, Is.EqualTo(2));
            Assert.That(_ended.TrueForAll(e => e.Reason == StreamEndReason.SourceLost), Is.True);
            Assert.That(_right.ActorOf(HandJoint.IndexTip).enabled, Is.False);

            _hands.SetTracked(HandSide.Right, true);
            Frame(0.2);
            StreamView view = ViewOf(_right.ActorOf(HandJoint.IndexTip));
            Assert.That(view.GetVector3(_channel.Schema.GetHandle("velocity")), Is.EqualTo(Vector3.zero), "found again: a new stream, its velocity from a fresh sample");
        }

        [Test]
        public void TheHandShapeGateNeedsAPinch_ContinuousOrNot()
        {
            Build(HandJoint.IndexTip);
            HandShapeGate gate = _pad.gameObject.AddComponent<HandShapeGate>();
            gate.Configure(new Vector2(0.7f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), true);
            Vector3 inside = new(0f, 0.05f, 0f);
            _hands.SetJoints(HandSide.Right, Given(inside, 0.5f, 0f, 0f));
            Frame(0.0);
            TouchActor index = _right.ActorOf(HandJoint.IndexTip);
            Assert.That(_pad.StreamOf(index).IsValid, Is.False, "no pinch, no stream");
            _hands.SetJoints(HandSide.Right, Given(inside, 0.8f, 0f, 0f));
            Frame(0.1);
            StreamId id = _pad.StreamOf(index);
            Assert.That(id.IsValid, Is.True, "a pinch begins it");
            _hands.SetJoints(HandSide.Right, Given(inside, 0.5f, 0f, 0f));
            Frame(0.2);
            Assert.That(_ended.Exists(e => e.Id == id && e.Reason == StreamEndReason.Gated), Is.True, "continuous: the pinch let go, the stream ends");

            // Not continuous: asked at the begin only.
            gate.Continuous = false;
            _hands.SetJoints(HandSide.Right, Given(new Vector3(5f, 5f, 5f), 0.8f, 0f, 0f));
            Frame(0.3);
            _hands.SetJoints(HandSide.Right, Given(inside, 0.8f, 0f, 0f));
            Frame(0.4);
            id = _pad.StreamOf(index);
            Assert.That(id.IsValid, Is.True);
            _hands.SetJoints(HandSide.Right, Given(inside, 0.2f, 0f, 0f));
            Frame(0.5);
            Assert.That(_pad.StreamOf(index), Is.EqualTo(id), "goes on after the pinch lets go");

            // An actor that is not a hand reads a pinch of 0.
            GameObject plain = Made(new GameObject("plain"));
            plain.transform.position = new Vector3(0.05f, 0f, 0.05f);
            plain.AddComponent<SphereCollider>().radius = 0.01f;
            TouchActor stone = plain.AddComponent<TouchActor>();
            Frame(0.6);
            Assert.That(_pad.StreamOf(stone).IsValid, Is.False);
        }

        [Test]
        public void AControllerIsATouchActor_TriggerIsPinch()
        {
            Build(HandJoint.IndexTip);
            GameObject go = Made(new GameObject("controllers"));
            ScriptedControllerProvider provider = go.AddComponent<ScriptedControllerProvider>();
            GameObject body = Made(new GameObject("controller"));
            body.AddComponent<SphereCollider>().radius = 0.03f;
            ControllerTouchActor controller = body.AddComponent<ControllerTouchActor>();
            controller.Configure(provider, HandSide.Left);
            provider.SetController(HandSide.Left, true, new Pose(new Vector3(0f, 0.05f, 0f), Quaternion.identity), 0.9f, 0.4f);
            void Step(double t)
            {
                _hub.ManualTime = t;
                controller.Tick();
                _pad.Tick();
                _hub.StepManual(t);
                foreach (StrandEvent end in _channel.Ended) _ended.Add(end);
            }
            Step(0.0);
            StreamView view = ViewOf(controller.Actor);
            Assert.That((F(view, "pinch"), F(view, "curl"), F(view, "grip")), Is.EqualTo((0.9f, 0f, 0.4f)));
            StreamId id = _pad.StreamOf(controller.Actor);
            provider.SetController(HandSide.Left, false, Pose.identity);
            Step(0.1);
            Assert.That(_ended.Exists(e => e.Id == id && e.Reason == StreamEndReason.SourceLost), Is.True);
        }

        [Test]
        public void TheXRProvidersReportNothingTrackedWhileXRIsNotRunning()
        {
            GameObject go = Made(new GameObject("xr"));
            XRControllerPoseProvider controllers = go.AddComponent<XRControllerPoseProvider>();
            Assert.That(controllers.ReadController(HandSide.Left).Tracked, Is.False);
            Assert.That(controllers.ReadController(HandSide.Right).Tracked, Is.False);
#if SONOSTHESIA_XR_HANDS
            XRHandsPoseProvider hands = go.AddComponent<XRHandsPoseProvider>();
            HandState state = new() { Tracked = true };
            hands.ReadHand(HandSide.Left, state);
            Assert.That(state.Tracked, Is.False);
#endif
        }
    }
}
