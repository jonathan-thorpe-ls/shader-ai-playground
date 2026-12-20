using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Touches read back (Reactive Geometry Phase 9 M7, plan §5.4, §5.8): the touch record Resolve
    /// writes, the simulation unchanged by reading, and what <see cref="ContactTouchReader"/> tells
    /// its listeners. The tests wait for the snapshots (<c>AsyncGPUReadback.WaitAllRequests</c>,
    /// which also runs their callbacks); the code under test never waits.
    /// </summary>
    public sealed class ContactTouchTests
    {
        /// <summary>Records what it is told, in order.</summary>
        internal sealed class Recorder : IContactTouchListener
        {
            public readonly List<(string Event, ContactTouch Touch, ContactTouchEnd Reason)> Events = new();
            public int Began, Changed, Ended;

            public void TouchBegan(in ContactTouch touch)
            {
                Began++;
                Events.Add(("began", touch, default));
            }

            public void TouchChanged(in ContactTouch touch)
            {
                Changed++;
                Events.Add(("changed", touch, default));
            }

            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason)
            {
                Ended++;
                Events.Add(("ended", touch, reason));
            }
        }

        private static readonly Vector3 Above = new(0.31f, 0.3f, -0.22f);
        private static readonly Vector3 Into = new(0.31f, 0.02f, -0.22f);

        private static ContactStage.SphereProperties Probe(Vector3 start) =>
            ContactTestRig.Sphere(start, 0.05f, 1f, ContactSphereKind.Driven, range: 0.5f, softness: 0.5f);

        private static void Frame(ContactTestRig rig, Vector3 position, int frames = 1, bool wait = true, int steps = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                rig.Contact.SetDrive(0, position);
                rig.Run(1, steps);
                if (wait) AsyncGPUReadback.WaitAllRequests();
            }
        }

        /// <summary>
        /// At a strike the record holds that strike: its step, the point, the normal, the speeds,
        /// the impulse and contact time; the sequence rises by one per strike; the state follows
        /// the life cycle; depth and slide are zero when clear; the part speed is set at the step
        /// the sphere clears and taken back at the next strike.
        /// </summary>
        [Test]
        public void TheTouchRecordHoldsItsStrikeAndFollowsTheLifeCycle()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            rig.SetSpheres(Probe(Above));
            rig.Run(2);
            Assert.That(rig.Contact.ReadTouches()[0].Sequence, Is.Zero, "never struck");

            Frame(rig, Into);
            ContactStage.TouchRecord touch = rig.Contact.ReadTouches()[0];
            ContactStage.SphereState state = rig.States()[0];
            float dt = rig.FixedDeltaTime;
            Assert.That(touch.Sequence, Is.EqualTo(1u));
            Assert.That(touch.StrikeStep, Is.EqualTo(2u), "the third step");
            Assert.That(touch.State, Is.EqualTo(ContactTouchState.InContact));
            Assert.That(touch.Triangle, Is.EqualTo((int)state.Primitive));
            Assert.That(Vector3.Distance(touch.Position, state.Closest), Is.LessThan(1e-5f), "the point struck");
            Assert.That(Mathf.Abs(touch.Normal.y), Is.EqualTo(1f).Within(1e-4f), "the plane's normal");
            Assert.That(touch.Normal.y, Is.GreaterThan(0f), "from the surface to the sphere");
            Assert.That(Vector3.Distance(touch.RestPosition, touch.Position), Is.LessThan(1e-4f), "a plane at rest");
            Assert.That(touch.ApproachSpeed, Is.EqualTo(0.28f / dt).Within(0.01f));
            Assert.That(touch.ApproachSpeed, Is.EqualTo(state.Approach));
            Assert.That(touch.GrazeSpeed, Is.LessThan(1e-3f), "straight down");
            Assert.That(touch.SurfaceSpeed, Is.EqualTo(0f).Within(1e-4f), "the surface at rest");
            ContactSurfaceSettings surface = ContactSurfaceSettings.Default;
            Assert.That(Mathf.Abs(touch.Impulse), Is.EqualTo(1f * touch.ApproachSpeed * surface.strikeGain).Within(1e-4f));
            float footprint = 0.05f * (0.5f + 1.5f * 0.5f);
            Assert.That(touch.ContactTime, Is.EqualTo(surface.contactScale * footprint / 1f).Within(1e-5f),
                "with no wave the contact time is over a wave speed of 1");
            Assert.That(touch.Depth, Is.EqualTo(0.03f).Within(1e-4f), "0.02 above the plane, radius 0.05");
            Assert.That(touch.SlideSpeed, Is.LessThan(1e-3f));
            Assert.That(touch.PartSpeed, Is.Zero);

            Frame(rig, Into + new Vector3(0.01f, 0f, 0f));
            touch = rig.Contact.ReadTouches()[0];
            Assert.That(touch.Sequence, Is.EqualTo(1u), "held: no new strike");
            Assert.That(touch.State, Is.EqualTo(ContactTouchState.InContact));
            Assert.That(touch.SlideSpeed, Is.EqualTo(0.01f / dt).Within(1e-3f), "sliding along the plane");
            Assert.That(touch.StrikeStep, Is.EqualTo(2u), "the strike's fields are frozen");

            Frame(rig, Above);
            touch = rig.Contact.ReadTouches()[0];
            Assert.That(touch.State, Is.EqualTo(ContactTouchState.Clear));
            Assert.That(touch.Depth, Is.Zero);
            Assert.That(touch.SlideSpeed, Is.Zero);
            Assert.That(touch.PartSpeed, Is.EqualTo(0.28f / dt).Within(0.01f), "the speed it left at");

            Frame(rig, Above, 2);
            Frame(rig, Into);
            touch = rig.Contact.ReadTouches()[0];
            Assert.That(touch.Sequence, Is.EqualTo(2u));
            Assert.That(touch.StrikeStep, Is.EqualTo(rig.Simulation.StepSequence - 1u));
            Assert.That(touch.PartSpeed, Is.Zero, "taken back at the new strike");
        }

        /// <summary>A swarm on an icosphere: spheres drawn to the surface, stirred, thrown off at each strike.</summary>
        internal static ContactTestRig Swarm(ContactTestGeometry geometry, int spheres)
        {
            ContactTestRig rig = new(geometry, capacity: Mathf.Max(spheres, 1));
            ContactStage.SphereProperties[] properties = new ContactStage.SphereProperties[spheres];
            ContactRandom random = new(7);
            for (int i = 0; i < spheres; i++)
            {
                Vector3 direction = random.Direction();
                properties[i] = ContactTestRig.Sphere(direction * 1.5f, 0.04f + 0.04f * random.Value(), 1f,
                    range: 1f, seed: (uint)i + 1u);
            }
            rig.Contact.SetSpheres(0, properties, spheres);
            rig.Contact.SetSet(0, new ContactStage.SphereSet
            {
                Attraction = 2f,
                Turbulence = 2f,
                TurbulenceFrequency = 1f,
                Drag = 0.3f,
                Launch = 1.2f
            });
            return rig;
        }

        /// <summary>
        /// D: reading is a switch on the CPU only. The same 600 steps with and without a listener
        /// give the same spheres, wave, touch records and surface, bit for bit.
        /// </summary>
        [Test]
        public void ReadingOnOrOffLeavesTheSimulationBitForBit()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig off = Swarm(geometry, 48);
            using ContactTestGeometry geometryOn = ContactTestGeometry.Icosphere(16);
            using ContactTestRig on = Swarm(geometryOn, 48);
            Recorder recorder = new();
            on.Contact.TouchReader.AddListener(recorder);
            for (int frame = 0; frame < 300; frame++)
            {
                off.Run(1, 2);
                on.Run(1, 2);
                AsyncGPUReadback.WaitAllRequests();
            }
            Assert.That(on.Contact.TouchReader.Counters.Received, Is.EqualTo(300));
            Assert.That(off.Contact.TouchReader.Counters.Requested, Is.Zero, "no listener, no request");
            Assert.That(off.Contact.TouchReader.HasArrays, Is.False);
            Assert.That(recorder.Began, Is.GreaterThan(10), "the swarm struck");
            Assert.That(Bytes(on.Contact.States), Is.EqualTo(Bytes(off.Contact.States)), "sphere states");
            Assert.That(Bytes(on.Contact.Touches), Is.EqualTo(Bytes(off.Contact.Touches)), "touch records");
            Assert.That(Bytes(on.Wave.Values), Is.EqualTo(Bytes(off.Wave.Values)), "wave");
            Assert.That(on.Positions(), Is.EqualTo(off.Positions()), "surface");
        }

        private static uint[] Bytes(GraphicsBuffer buffer)
        {
            uint[] words = new uint[buffer.count * buffer.stride / 4];
            buffer.GetData(words);
            return words;
        }

        /// <summary>One began and one ended for each bounce of a free sphere; each began a sequence one higher.</summary>
        [Test]
        public void OneBeganAndOneEndedForEachBounce()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            Recorder recorder = new();
            rig.Contact.TouchReader.AddListener(recorder);
            rig.SetSpheres(ContactTestRig.Sphere(new Vector3(0.1f, 0.4f, 0.1f), 0.1f, bounciness: 1f));
            rig.Contact.SetSet(0, ContactTestRig.Falling());
            for (int frame = 0; frame < 200; frame++)
            {
                rig.Run(1);
                AsyncGPUReadback.WaitAllRequests();
            }
            uint strikes = rig.Contact.ReadStatus().Strikes;
            bool inContact = rig.States()[0].InContact;
            Assert.That(strikes, Is.GreaterThanOrEqualTo(4u));
            Assert.That(recorder.Began, Is.EqualTo((int)strikes), "one began per strike");
            Assert.That(recorder.Ended, Is.EqualTo(recorder.Began - (inContact ? 1 : 0)), "one ended per bounce");
            uint expected = 1;
            foreach ((string name, ContactTouch touch, ContactTouchEnd reason) in recorder.Events)
            {
                if (name == "began")
                {
                    Assert.That(touch.Sequence, Is.EqualTo(expected++));
                    Assert.That(touch.Kind, Is.EqualTo(ContactSphereKind.Free));
                    Assert.That(touch.Radius, Is.EqualTo(0.1f));
                }
                if (name == "ended")
                {
                    Assert.That(reason, Is.EqualTo(ContactTouchEnd.Clear));
                    Assert.That(touch.PartSpeed, Is.GreaterThan(0f), "it bounced away");
                }
            }
            Assert.That(rig.Contact.TouchReader.Counters.Lost, Is.Zero);
        }

        /// <summary>A probe held in the surface: began, changed at each snapshot, and ended only when it leaves.</summary>
        [Test]
        public void AHeldProbeChangesUntilItLeaves()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            Recorder recorder = new();
            rig.SetSpheres(Probe(Above));
            rig.Contact.TouchReader.AddListener(recorder);
            Frame(rig, Above, 2);
            Frame(rig, Into);
            Assert.That(recorder.Began, Is.EqualTo(1));
            Frame(rig, Into, 10);
            Assert.That(recorder.Changed, Is.EqualTo(10));
            Assert.That(recorder.Ended, Is.Zero, "held");
            Assert.That(recorder.Events[^1].Touch.Depth, Is.EqualTo(0.03f).Within(1e-4f));
            Frame(rig, Above);
            Assert.That(recorder.Ended, Is.EqualTo(1));
            (string name, ContactTouch touch, ContactTouchEnd reason) = recorder.Events[^1];
            Assert.That(name, Is.EqualTo("ended"));
            Assert.That(reason, Is.EqualTo(ContactTouchEnd.Clear));
            Assert.That(touch.State, Is.EqualTo(ContactTouchState.Clear));
            Assert.That(touch.PartSpeed, Is.EqualTo(0.28f / rig.FixedDeltaTime).Within(0.01f));
            Assert.That(touch.Slot, Is.Zero);
        }

        /// <summary>
        /// Snapshots skipped while every array is in flight: a touch that begins and ends between
        /// two snapshots gives both in one delivery, in that order; a second strike between them is
        /// counted lost, and the touch it ended ends as lost.
        /// </summary>
        [Test]
        public void TouchesBetweenSnapshotsGiveBothAndCountTheLost()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            Recorder recorder = new();
            rig.SetSpheres(Probe(Above));
            rig.Contact.TouchReader.AddListener(recorder);
            Frame(rig, Above, 1);
            // Four requests in flight, then frames with no request.
            Frame(rig, Above, ContactTouchReader.RingSize, wait: false);
            Frame(rig, Into, 1, wait: false);
            Frame(rig, Above, 1, wait: false);
            Assert.That(rig.Contact.TouchReader.Counters.Skipped, Is.EqualTo(2));
            AsyncGPUReadback.WaitAllRequests();
            Assert.That(recorder.Began, Is.Zero, "the snapshots in flight were taken before");
            Frame(rig, Above);
            Assert.That(recorder.Events, Has.Count.EqualTo(2));
            Assert.That(recorder.Events[0].Event, Is.EqualTo("began"));
            Assert.That(recorder.Events[1].Event, Is.EqualTo("ended"));
            Assert.That(recorder.Events[1].Reason, Is.EqualTo(ContactTouchEnd.Clear));

            // Two strikes between snapshots, the second still in contact: one lost.
            Frame(rig, Above, ContactTouchReader.RingSize, wait: false);
            Frame(rig, Into, 1, wait: false);
            Frame(rig, Above, 1, wait: false);
            Frame(rig, Into, 1, wait: false);
            AsyncGPUReadback.WaitAllRequests();
            Frame(rig, Into);
            Assert.That(rig.Contact.TouchReader.Counters.Lost, Is.EqualTo(1));
            Assert.That(recorder.Events[^1].Event, Is.EqualTo("began"));
            Assert.That(recorder.Events[^1].Touch.Sequence, Is.EqualTo(3u));

            // An open touch whose end is not seen, then two more strikes unseen: it ends as lost, one
            // is lost, the last begins. The ring fills while the probe is still in.
            Frame(rig, Into, ContactTouchReader.RingSize, wait: false);
            Frame(rig, Above, 1, wait: false);
            Frame(rig, Into, 1, wait: false);
            Frame(rig, Above, 1, wait: false);
            Frame(rig, Into, 1, wait: false);
            AsyncGPUReadback.WaitAllRequests();
            int before = recorder.Events.Count;
            Frame(rig, Into);
            Assert.That(recorder.Events[before].Event, Is.EqualTo("ended"));
            Assert.That(recorder.Events[before].Reason, Is.EqualTo(ContactTouchEnd.Lost));
            Assert.That(recorder.Events[before + 1].Event, Is.EqualTo("began"));
            Assert.That(recorder.Events[before + 1].Touch.Sequence, Is.EqualTo(5u));
            Assert.That(rig.Contact.TouchReader.Counters.Lost, Is.EqualTo(2));
        }

        /// <summary>A reset ends every open touch and drops the snapshots in flight.</summary>
        [Test]
        public void AResetEndsEveryOpenTouch()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            Recorder recorder = new();
            rig.SetSpheres(Probe(Above));
            rig.Contact.TouchReader.AddListener(recorder);
            Frame(rig, Above);
            Frame(rig, Into, 2);
            Assert.That(recorder.Began, Is.EqualTo(1));
            Frame(rig, Into, 2, wait: false);
            rig.Simulation.Reset();
            Assert.That(recorder.Ended, Is.EqualTo(1));
            Assert.That(recorder.Events[^1].Reason, Is.EqualTo(ContactTouchEnd.Reset));
            AsyncGPUReadback.WaitAllRequests();
            Assert.That(rig.Contact.TouchReader.Counters.Discarded, Is.EqualTo(2), "taken before the reset");
            Assert.That(recorder.Ended, Is.EqualTo(1));
            Frame(rig, Above, 2);
            Frame(rig, Into);
            Assert.That(recorder.Began, Is.EqualTo(2), "a touch after the reset begins");
            Assert.That(recorder.Events[^1].Touch.Sequence, Is.EqualTo(1u), "counted from the reset");
        }

        /// <summary>A strike's time is its step's on the host's clock, at 1, 2 and 3 steps a frame.</summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TheStrikeTimeIsItsStepsTime(int stepsPerFrame)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            Recorder recorder = new();
            rig.SetSpheres(ContactTestRig.Sphere(new Vector3(0.1f, 0.4f, 0.1f), 0.1f, bounciness: 1f));
            rig.Contact.SetSet(0, ContactTestRig.Falling());
            rig.Contact.TouchReader.AddListener(recorder);
            for (int frame = 0; frame < 150 / stepsPerFrame; frame++)
            {
                rig.Run(1, stepsPerFrame);
                AsyncGPUReadback.WaitAllRequests();
            }
            Assert.That(recorder.Began, Is.GreaterThanOrEqualTo(3));
            float dt = rig.FixedDeltaTime;
            foreach ((string name, ContactTouch touch, ContactTouchEnd _) in recorder.Events)
            {
                if (name != "began") continue;
                Assert.That(touch.StrikeTime, Is.EqualTo((touch.StrikeStep + 1) * (double)dt).Within(1e-4),
                    $"strike at step {touch.StrikeStep}");
                Assert.That(touch.Age, Is.GreaterThanOrEqualTo(0.0));
                Assert.That(touch.Age, Is.LessThan(stepsPerFrame * dt + 1e-4), "read in the frame it struck");
            }
        }

        /// <summary>
        /// Nothing lost in the usual case: 240 steps of a swarm recorded 1, 2 and 4 to a frame, the
        /// touches begun equal the strike counter.
        /// </summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(4)]
        public void NothingIsLostInTheUsualCase(int stepsPerFrame)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig rig = Swarm(geometry, 64);
            Recorder recorder = new();
            rig.Contact.TouchReader.AddListener(recorder);
            for (int frame = 0; frame < 240 / stepsPerFrame; frame++)
            {
                rig.Run(1, stepsPerFrame);
                AsyncGPUReadback.WaitAllRequests();
            }
            uint strikes = rig.Contact.ReadStatus().Strikes;
            ContactTouchCounters counters = rig.Contact.TouchReader.Counters;
            Assert.That(strikes, Is.GreaterThan(20u));
            Assert.That(counters.Lost, Is.Zero);
            Assert.That(counters.Skipped, Is.Zero);
            Assert.That(recorder.Began, Is.EqualTo((int)strikes));
        }

        /// <summary>
        /// No listener, no request and no arrays; a listener added starts the reading without
        /// reporting strikes made before; removed, the reading stops.
        /// </summary>
        [Test]
        public void ReadingRunsOnlyWhileSomethingListens()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            rig.SetSpheres(Probe(Above));
            ContactTouchReader reader = rig.Contact.TouchReader;
            Frame(rig, Above);
            Frame(rig, Into, 3);
            Assert.That(reader.Counters.Requested, Is.Zero);
            Assert.That(reader.HasArrays, Is.False);

            Recorder recorder = new();
            reader.AddListener(recorder);
            Frame(rig, Into, 3);
            Assert.That(reader.Counters.Requested, Is.EqualTo(3));
            Assert.That(recorder.Events, Is.Empty, "the touch began before anyone listened");
            Frame(rig, Above);
            Frame(rig, Into);
            Assert.That(recorder.Began, Is.EqualTo(1));

            reader.RemoveListener(recorder);
            long requested = reader.Counters.Requested;
            Frame(rig, Above, 3);
            Assert.That(reader.Counters.Requested, Is.EqualTo(requested));
            Assert.That(reader.ListenerCount, Is.Zero);
        }

        /// <summary>A listener removed while it is being told is not told again; the others still are.</summary>
        [Test]
        public void AListenerMayRemoveItselfWhileBeingTold()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            rig.SetSpheres(Probe(Above));
            ContactTouchReader reader = rig.Contact.TouchReader;
            SelfRemover remover = new(reader);
            Recorder recorder = new();
            reader.AddListener(remover);
            reader.AddListener(recorder);
            Frame(rig, Above);
            Frame(rig, Into);
            Frame(rig, Above);
            Assert.That(remover.Calls, Is.EqualTo(1));
            Assert.That(recorder.Began, Is.EqualTo(1));
            Assert.That(recorder.Ended, Is.EqualTo(1));
            Assert.That(reader.ListenerCount, Is.EqualTo(1));
        }

        private sealed class SelfRemover : IContactTouchListener
        {
            private readonly ContactTouchReader _reader;
            public int Calls;
            public SelfRemover(ContactTouchReader reader) => _reader = reader;

            public void TouchBegan(in ContactTouch touch)
            {
                Calls++;
                _reader.RemoveListener(this);
            }

            public void TouchChanged(in ContactTouch touch) => Calls++;
            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason) => Calls++;
        }

        /// <summary>
        /// Lifecycle: disposing with requests in flight ends the open touches, drops the requests
        /// without error when they arrive, and releases every buffer and array.
        /// </summary>
        [Test]
        public void DisposalDropsTheRequestsInFlightAndReleasesEverything()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            int buffersBefore = GpuBufferRegistry.Count;
            ContactTestRig rig = new(geometry, withWave: false);
            Recorder recorder = new();
            rig.SetSpheres(Probe(Above));
            ContactTouchReader reader = rig.Contact.TouchReader;
            reader.AddListener(recorder);
            Frame(rig, Above);
            Frame(rig, Into);
            Frame(rig, Into, 3, wait: false);
            Assert.That(reader.InFlight, Is.EqualTo(3));
            rig.Dispose();
            Assert.That(recorder.Ended, Is.EqualTo(1));
            Assert.That(recorder.Events[^1].Reason, Is.EqualTo(ContactTouchEnd.Reset));
            AsyncGPUReadback.WaitAllRequests();
            Assert.That(reader.InFlight, Is.Zero);
            Assert.That(recorder.Events, Has.Count.EqualTo(2), "nothing after the disposal");
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffersBefore), "every buffer released");
            LogAssert.NoUnexpectedReceived();
        }
    }
}
