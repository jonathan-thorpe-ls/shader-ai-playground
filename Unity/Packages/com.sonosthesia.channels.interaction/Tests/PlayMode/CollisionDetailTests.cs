using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The fields of Phase 6 on the collision source (plan §5.2, §5.4, M3 and M4), against
    /// contacts whose answer is known: a ball sent at a static plate at a set angle, speed and
    /// mass, with gravity off so that the velocity at the contact is the one it was given; a box
    /// spun and slid on the plate; a bounce; a ball at rest and one rolling. Physics is simulated
    /// by the test (<see cref="Physics.Simulate"/>), each step given its own time on the hub's
    /// manual clock, with <see cref="Physics.reuseCollisionCallbacks"/> on.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class CollisionDetailTests
    {
        private const float Step = 0.02f;
        private const float Radius = 0.1f;
        private static readonly float[] Elevations = { 10f, 20f, 30f, 45f, 60f, 75f, 90f };
        private static readonly float[] Speeds = { 1f, 3f, 6f };
        private static readonly float[] Masses = { 0.2f, 1f, 5f };

        private readonly List<Object> _made = new();
        private SimulationMode _mode;
        private bool _reuse;
        private Vector3 _gravity;
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private CollisionChannelSource _source;
        private GameObject _plate;
        private double _now;
        private readonly List<StrandEvent> _begun = new();
        private readonly List<StrandEvent> _ended = new();

        [SetUp]
        public void SetUp()
        {
            _begun.Clear();
            _ended.Clear();
            _mode = Physics.simulationMode;
            _reuse = Physics.reuseCollisionCallbacks;
            _gravity = Physics.gravity;
            Physics.simulationMode = SimulationMode.Script;
            Physics.reuseCollisionCallbacks = true;
            Physics.gravity = new Vector3(0f, -9.81f, 0f);

            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("collision", ChannelSchemas.CollisionName, tail: 10f));
            Assert.That(_hub.TryGetChannel("collision", out _channel), Is.True);

            // A static plate, 20 m square, its top at y = 0.
            _plate = Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            _plate.name = "plate";
            _plate.transform.SetParent(root.transform, false);
            Object.DestroyImmediate(_plate.GetComponent<BoxCollider>());
            _plate.transform.position = new Vector3(0f, -0.5f, 0f);
            _plate.transform.localScale = new Vector3(20f, 1f, 20f);
            _plate.AddComponent<BoxCollider>();
            _source = _plate.AddComponent<CollisionChannelSource>();
            _source.Configure("collision", 0f, 0f);
            _now = 100.0;
            _hub.StepManual(_now);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
            Physics.simulationMode = _mode;
            Physics.reuseCollisionCallbacks = _reuse;
            Physics.gravity = _gravity;
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private PhysicsMaterial Slippery() => Made(new PhysicsMaterial("slippery")
            { dynamicFriction = 0.1f, staticFriction = 0.1f, frictionCombine = PhysicsMaterialCombine.Minimum });

        private Rigidbody Body(PrimitiveType type, Vector3 position, float size, float mass, bool gravity, float bounciness = 0f)
        {
            GameObject go = Made(GameObject.CreatePrimitive(type));
            go.name = type.ToString().ToLowerInvariant();
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = Vector3.one * size;
            Collider collider = type == PrimitiveType.Sphere ? go.AddComponent<SphereCollider>() : go.AddComponent<BoxCollider>();
            if (bounciness > 0f)
                collider.sharedMaterial = Made(new PhysicsMaterial("bouncy")
                    { bounciness = bounciness, bounceCombine = PhysicsMaterialCombine.Maximum });
            Rigidbody body = go.AddComponent<Rigidbody>();
            body.mass = mass;
            body.useGravity = gravity;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            return body;
        }

        /// <summary>One physics step at its own time, the source's check, then the hub's step.</summary>
        private void PhysicsStep()
        {
            _now += Step;
            _hub.ManualTime = _now;
            Physics.Simulate(Step);
            _source.Tick();
            _hub.StepManual(_now);
            foreach (StrandEvent e in _channel.Begun) _begun.Add(e);
            foreach (StrandEvent e in _channel.Ended) _ended.Add(e);
        }

        private void Steps(int count)
        {
            for (int i = 0; i < count; i++) PhysicsStep();
        }

        private StreamView View(Collider other)
        {
            StreamId id = _source.StreamOf(other);
            Assert.That(id.IsValid, Is.True, $"{other.name} has a stream");
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            return _channel.View(strand);
        }

        private float F(StreamView view, string field) => view.GetFloat(_channel.Schema.GetHandle(field));
        private Vector3 V(StreamView view, string field) => view.GetVector3(_channel.Schema.GetHandle(field));

        private static IEnumerable<TestCaseData> Strikes() =>
            from elevation in Elevations
            from speed in Speeds
            from mass in Masses
            select new TestCaseData(elevation, speed, mass);

        [TestCaseSource(nameof(Strikes))]
        public void AStrike_FixedFieldsMatchTheKnownAnswer(float elevation, float speed, float mass)
        {
            _plate.AddComponent<ContactProfile>().Configure(0.2f, 0.9f);
            // Along +x and down at the elevation; it reaches the plate in the third step.
            Vector3 direction = new(Mathf.Cos(elevation * Mathf.Deg2Rad), -Mathf.Sin(elevation * Mathf.Deg2Rad), 0f);
            Vector3 atContact = new(0f, Radius, 0f);
            float fall = speed * Step * 2.5f * Mathf.Sin(elevation * Mathf.Deg2Rad);
            Rigidbody ball = Body(PrimitiveType.Sphere, atContact - direction * (fall / Mathf.Sin(elevation * Mathf.Deg2Rad)),
                2f * Radius, mass, false);
            ball.gameObject.AddComponent<ContactProfile>().Configure(0.8f, 0.3f);
            ball.linearVelocity = direction * speed;
            Steps(4);
            Assert.That(_begun.Count, Is.EqualTo(1), () => $"one stream; contacts {_source.ContactCount}, problem {_source.Problem}, " +
                $"channel {_source.Channel?.Name}, live {_channel.LiveCount}, ball at {ball.position:F3} v {ball.linearVelocity:F3}, begun {_source.StreamsBegun}");

            StreamView view = View(ball.GetComponent<Collider>());
            float sine = Mathf.Sin(elevation * Mathf.Deg2Rad), cosine = Mathf.Cos(elevation * Mathf.Deg2Rad);
            Assert.That(F(view, "incidence"), Is.EqualTo(sine).Within(1e-3f), "incidence");
            Assert.That(F(view, "approachSpeed"), Is.EqualTo(speed * sine).Within(1e-3f * speed), "approachSpeed");
            Assert.That(F(view, "grazeSpeed"), Is.EqualTo(speed * cosine).Within(1e-3f * speed), "grazeSpeed");
            Vector3 tangent = V(view, "tangent");
            if (elevation < 90f)
                Assert.That(Vector3.Distance(tangent, Vector3.right), Is.LessThan(1e-3f), $"tangent {tangent:F4}");
            else
                Assert.That(tangent.magnitude, Is.LessThan(1e-3f), "no tangent for a perpendicular strike");
            Assert.That(F(view, "mass"), Is.EqualTo(mass).Within(1e-5f), "a static plate: the pair's mass is the ball's");
            Assert.That(F(view, "momentum"), Is.EqualTo(mass * speed * sine).Within(1e-3f * mass * speed), "momentum");
            Assert.That(F(view, "sourceSharpness"), Is.EqualTo(0.2f));
            Assert.That(F(view, "sourceHardness"), Is.EqualTo(0.9f));
            Assert.That(F(view, "actorSharpness"), Is.EqualTo(0.8f));
            Assert.That(F(view, "actorHardness"), Is.EqualTo(0.3f));
            Assert.That(F(view, "contacts"), Is.EqualTo(1f));
            // The fields of Phase 1 keep their meaning.
            Assert.That(F(view, "speed"), Is.EqualTo(speed).Within(1e-3f * speed), "speed");
            Assert.That(V(view, "normal").y, Is.EqualTo(-1f).Within(1e-3f), "Unity's normal, from the ball towards the plate");
            // The impulse at the first contact is not the whole impact: the solver spreads it over
            // the next steps (0 to 0.6 of m·v·sin here), which is why momentum is given.
            Assert.That(F(view, "impulse"), Is.GreaterThanOrEqualTo(0f).And.LessThanOrEqualTo(1.001f * mass * speed * sine));
        }

        [Test]
        public void TwoMovingBodies_TheMassIsThePairs()
        {
            // The source on a floating box of 3 kg, struck by a ball of 1 kg: 3·1/(3+1).
            Rigidbody box = Body(PrimitiveType.Cube, new Vector3(5f, 2f, 0f), 0.5f, 3f, false);
            box.transform.SetParent(_hub.transform, true);
            CollisionChannelSource source = box.gameObject.AddComponent<CollisionChannelSource>();
            source.Configure("collision", 0f, 0f);
            Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(5f, 2f + 0.25f + Radius + 0.05f, 0f), 2f * Radius, 1f, false);
            ball.linearVelocity = new Vector3(0f, -2f, 0f);
            for (int i = 0; i < 4; i++)
            {
                PhysicsStep();
                source.Tick();
            }
            StreamId id = source.StreamOf(ball.GetComponent<Collider>());
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            StreamView view = _channel.View(strand);
            Assert.That(F(view, "mass"), Is.EqualTo(0.75f).Within(1e-5f));
            Assert.That(F(view, "approachSpeed"), Is.EqualTo(2f).Within(1e-3f));
            Assert.That(F(view, "momentum"), Is.EqualTo(1.5f).Within(1e-3f));
            Assert.That(F(view, "sourceSharpness"), Is.EqualTo(ContactProfile.Neutral), "no profile reads neutral");
            Assert.That(F(view, "actorHardness"), Is.EqualTo(ContactProfile.Neutral));
        }

        [TestCase(0f, 1f)]
        [TestCase(4f, 0.8f)]
        public void AKinematicPlate_IsInfinitelyHeavyUnlessItsProfileGivesAMass(float profileMass, float expected)
        {
            Rigidbody plate = _plate.AddComponent<Rigidbody>();
            plate.isKinematic = true;
            _plate.AddComponent<ContactProfile>().Configure(0.5f, 0.5f, profileMass);
            Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(0f, Radius + 0.05f, 0f), 2f * Radius, 1f, false);
            ball.linearVelocity = new Vector3(0f, -2f, 0f);
            Steps(4);
            Assert.That(F(View(ball.GetComponent<Collider>()), "mass"), Is.EqualTo(expected).Within(1e-5f));
        }

        /// <summary>The Y angle of a rotation, -180 to 180, as the touch source measures it.</summary>
        private static float Yaw(Quaternion rotation) => TouchSource.TwistAngle(rotation);

        [Test]
        public void ABoxSpunOnThePlate_TwistIsItsTurn()
        {
            Rigidbody box = Body(PrimitiveType.Cube, new Vector3(0f, 0.25f + 0.002f, 0f), 0.5f, 1f, true);
            box.GetComponent<Collider>().sharedMaterial = Slippery();
            Steps(10);
            Assert.That(_begun.Count, Is.EqualTo(1));
            box.angularVelocity = new Vector3(0f, 6f, 0f);
            float turned = 0f, last = Yaw(box.rotation);
            PhysicsStep();
            float firstRate = F(View(box.GetComponent<Collider>()), "twistRate");
            turned += Mathf.DeltaAngle(last, last = Yaw(box.rotation));
            for (int i = 0; i < 50; i++)
            {
                PhysicsStep();
                turned += Mathf.DeltaAngle(last, last = Yaw(box.rotation));
            }
            StreamView view = View(box.GetComponent<Collider>());
            Assert.That(turned, Is.GreaterThan(30f), "the box turned");
            Assert.That(F(view, "twist"), Is.EqualTo(turned).Within(1f), $"twist {F(view, "twist"):F2}, turned {turned:F2}");
            Assert.That(firstRate, Is.GreaterThan(100f), "turning the way Unity's angles about up go: a positive rate");
            Assert.That(_begun.Count, Is.EqualTo(1));
        }

        /// <summary>
        /// Spike S4: a box kept spinning for a minute on a kinematic plate that tilts by ±5° and
        /// turns about its own up axis at 20°/s. <c>twist</c>, summed step by step about the moving
        /// normal, against the box's turn relative to the plate about the plate's up axis.
        /// </summary>
        [Test]
        public void S4_TwistAboutAMovingNormal_DoesNotDriftOverAMinute()
        {
            Rigidbody plate = _plate.AddComponent<Rigidbody>();
            plate.isKinematic = true;
            // A flat slab, 60 by 10 by 60 cm, 2 kg: it stays flat on the plate.
            Rigidbody box = Body(PrimitiveType.Cube, new Vector3(0f, 0.05f + 0.002f, 0f), 1f, 2f, true);
            box.transform.localScale = new Vector3(0.6f, 0.1f, 0.6f);
            box.GetComponent<Collider>().sharedMaterial = Slippery();
            Physics.SyncTransforms();
            Steps(10);
            Assert.That(_begun.Count, Is.EqualTo(1));
            float plateRead = 0f;
            float Relative() => TouchSource.TwistAngle(Quaternion.Inverse(plate.rotation) * box.rotation);
            float turned = 0f, last = Relative(), worst = 0f;
            double start = _now;
            const int seconds = 60;
            for (int i = 0; i < seconds * 50; i++)
            {
                float t = (float)(_now + Step - start);
                plate.MoveRotation(Quaternion.AngleAxis(5f * Mathf.Sin(2f * Mathf.PI * t / 6f), Vector3.right) *
                                   Quaternion.AngleAxis(20f * t, Vector3.up));
                Vector3 up = plate.rotation * Vector3.up;
                float relativeRate = Vector3.Dot(box.angularVelocity - plate.angularVelocity, up);
                box.AddTorque(up * (3f - relativeRate) * 0.5f, ForceMode.VelocityChange);
                // Kept near the middle of the plate, across its normal.
                Vector3 offset = Vector3.ProjectOnPlane(box.position, up);
                Vector3 drift = Vector3.ProjectOnPlane(box.linearVelocity - plate.GetPointVelocity(box.position), up);
                box.AddForce(-2f * offset - 2f * drift, ForceMode.Acceleration);
                PhysicsStep();
                plateRead = Mathf.Max(plateRead, plate.angularVelocity.magnitude);
                turned += Mathf.DeltaAngle(last, last = Relative());
                if (_source.StreamOf(box.GetComponent<Collider>()).IsValid)
                    worst = Mathf.Max(worst, Mathf.Abs(F(View(box.GetComponent<Collider>()), "twist") - turned));
            }
            Assert.That(_source.StreamOf(box.GetComponent<Collider>()).IsValid, Is.True, () =>
                $"the stream lasts; ended {string.Join(", ", _ended.Select(e => $"{e.Reason} at {e.Time - start:F2}"))}, " +
                $"begun {_begun.Count}, box at {box.position:F3}, turned {turned:F1}, worst {worst:F3}, held {_source.IsHeld(box.GetComponent<Collider>())}, plate angular velocity read up to {plateRead:F3} rad/s");
            StreamView view = View(box.GetComponent<Collider>());
            float twist = F(view, "twist");
            System.IO.Directory.CreateDirectory("Temp/ChannelsSpikes");
            System.IO.File.WriteAllText("Temp/ChannelsSpikes/S4.txt", $"S4: turned {turned:F2} degrees in {seconds} s, twist {twist:F2}, " +
                $"largest difference {worst:F3}, plate angular velocity read up to {plateRead:F3} rad/s, streams {_begun.Count}\n");
            TestContext.WriteLine($"S4: turned {turned:F2} degrees in {seconds} s, twist {twist:F2}, largest difference {worst:F3}, " +
                                  $"plate angular velocity read up to {plateRead:F3} rad/s, streams {_begun.Count}");
            Assert.That(_begun.Count, Is.EqualTo(1), "one contact for the minute");
            Assert.That(Mathf.Abs(turned), Is.GreaterThan(3000f), "it kept turning");
            Assert.That(twist, Is.EqualTo(turned).Within(0.005f * Mathf.Abs(turned)), $"twist {twist:F2}, turned {turned:F2}, worst {worst:F2}");
        }

        [Test]
        public void ABoxSlidOnThePlate_SlideIsTheDistance()
        {
            Rigidbody box = Body(PrimitiveType.Cube, new Vector3(0f, 0.25f + 0.002f, 0f), 0.5f, 1f, true);
            box.GetComponent<Collider>().sharedMaterial = Slippery();
            Steps(10);
            Vector3 start = box.position;
            box.linearVelocity = new Vector3(2f, 0f, 1f);
            PhysicsStep();
            float firstSpeed = F(View(box.GetComponent<Collider>()), "slideSpeed");
            Steps(150);
            StreamView view = View(box.GetComponent<Collider>());
            Vector3 moved = box.position - start;
            moved.y = 0f;
            Assert.That(moved.magnitude, Is.GreaterThan(0.2f), "it slid");
            Assert.That(F(view, "slide"), Is.EqualTo(moved.magnitude).Within(0.03f * moved.magnitude),
                $"slide {F(view, "slide"):F4}, moved {moved.magnitude:F4}");
            Assert.That(firstSpeed, Is.GreaterThan(1.5f).And.LessThan(Mathf.Sqrt(5f) + 0.01f), "the speed across, after one step of friction");
            Assert.That(F(view, "slideSpeed"), Is.LessThan(0.01f), "stopped");
            Assert.That(F(view, "twist"), Is.EqualTo(0f).Within(1f), "no turn");
            Assert.That(_begun.Count, Is.EqualTo(1));
        }

        [Test]
        public void ABounce_PartSpeedIsTheSpeedItLeavesAt_AndTheEndHasTheTimeItParted()
        {
            Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(0f, Radius + 0.1f, 0f), 2f * Radius, 1f, false, 0.8f);
            ball.linearVelocity = new Vector3(0f, -3f, 0f);
            StreamId id = StreamId.None;
            int strand = -1;
            double parted = 0.0;
            for (int i = 0; i < 10; i++)
            {
                PhysicsStep();
                if (!id.IsValid && _source.StreamOf(ball.GetComponent<Collider>()).IsValid)
                {
                    id = _source.StreamOf(ball.GetComponent<Collider>());
                    Assert.That(_channel.TryGetStrand(id, out strand), Is.True);
                }
                if (id.IsValid && parted == 0.0 && (_source.IsHeld(ball.GetComponent<Collider>()) || _ended.Count > 0))
                    parted = _now;
            }
            Assert.That(_ended.Count, Is.EqualTo(1), "it left");
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(_ended[0].Time, Is.EqualTo(parted).Within(1e-9), "stamped at the step it parted in");
            StreamView view = _channel.View(strand);
            Assert.That(F(view, "partSpeed"), Is.EqualTo(ball.linearVelocity.y).Within(1e-3f), "the speed along the normal it left at");
            Assert.That(F(view, "partSpeed"), Is.EqualTo(2.4f).Within(0.01f), "0.8 of 3 m/s");
        }

        [Test]
        public void TimedOut_PartSpeedIsZero()
        {
            _source.Configure("collision", 0f, 0.1f);
            Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(0f, Radius + 0.05f, 0f), 2f * Radius, 1f, true);
            Steps(20);
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.TimedOut));
            Assert.That(_channel.TryGetStrand(_ended[0].Id, out int strand), Is.True);
            Assert.That(F(_channel.View(strand), "partSpeed"), Is.EqualTo(0f));
        }

        /// <summary>
        /// M4: the gaps of bodies at rest, rolling and bouncing, with no hold, so that each parting
        /// is seen: how long the bodies stay apart and how high the ball rises, for the defaults
        /// of <see cref="CollisionChannelSource.HoldTime"/> and <see cref="CollisionChannelSource.HoldDistance"/>.
        /// Reports to <c>Temp/ChannelsSpikes/M4.txt</c>.
        /// </summary>
        [Test, Explicit]
        public void M4_GapsOfBallsAtRestRollingAndBouncing()
        {
            _source.Configure("collision", 0f, 0f, 0f);
            ContactRecorder recorder = _plate.AddComponent<ContactRecorder>();
            System.Text.StringBuilder text = new();
            void Measure(string name, Rigidbody ball, int steps)
            {
                recorder.Entries.Clear();
                int begunBefore = _begun.Count;
                Collider collider = ball.GetComponent<Collider>();
                float[] heights = new float[steps];
                for (int i = 0; i < steps; i++)
                {
                    recorder.Step = i;
                    PhysicsStep();
                    heights[i] = ball.position.y;
                }
                List<string> gaps = new();
                int exit = -1;
                foreach (ContactRecorder.Entry e in recorder.Entries)
                {
                    if (e.Other != collider) continue;
                    if (e.Kind == ContactRecorder.Kind.Exit) exit = e.Step;
                    else if (e.Kind == ContactRecorder.Kind.Enter && exit >= 0)
                    {
                        float rise = 0f;
                        for (int i = exit; i < e.Step; i++) rise = Mathf.Max(rise, heights[i] - heights[System.Math.Max(0, exit - 1)]);
                        gaps.Add($"{(e.Step - exit) * Step * 1000f:0}ms/{rise * 1000f:0.0}mm");
                        exit = -1;
                    }
                }
                text.Append($"{name}: {_begun.Count - begunBefore} streams with no hold, {gaps.Count} gaps (duration/rise): {string.Join(" ", gaps)}\n");
                Object.DestroyImmediate(ball.gameObject);
                Steps(2);
            }
            Measure("at rest", Body(PrimitiveType.Sphere, new Vector3(0f, 0.252f, 0f), 0.5f, 1f, true), 500);
            Rigidbody rolling = Body(PrimitiveType.Sphere, new Vector3(0f, 0.252f, -5f), 0.5f, 1f, true);
            rolling.linearVelocity = new Vector3(0f, 0f, 1f);
            rolling.angularVelocity = new Vector3(4f, 0f, 0f);
            Measure("rolling at 1 m/s", rolling, 500);
            foreach (float bounciness in new[] { 0f, 0.3f, 0.55f })
                Measure($"dropped 0.5 m, bounciness {bounciness}", Body(PrimitiveType.Sphere, new Vector3(0f, 0.75f, 0f), 0.5f, 1f, true, bounciness), 500);
            // The balls of scene 3 (Phase 1): 0.5 m, 1 kg, bounciness 0.55, angular damping 0.8, dropped from 2 to 4 m.
            foreach (float height in new[] { 2f, 4f })
            {
                Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(0.3f, height, 0f), 0.5f, 1f, true, 0.55f);
                ball.angularDamping = 0.8f;
                ball.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                ball.interpolation = RigidbodyInterpolation.Interpolate;
                ball.angularVelocity = new Vector3(1f, 0f, 2f);
                Measure($"scene 3's ball dropped from {height} m", ball, 500);
            }
            System.IO.Directory.CreateDirectory("Temp/ChannelsSpikes");
            System.IO.File.WriteAllText("Temp/ChannelsSpikes/M4.txt", text.ToString());
            TestContext.WriteLine(text.ToString());
        }

        [Test]
        public void ABallAtRest_AndOneRolling_EachKeepOneStream()
        {
            Body(PrimitiveType.Sphere, new Vector3(-3f, 0.252f, 0f), 0.5f, 1f, true);
            Rigidbody rolling = Body(PrimitiveType.Sphere, new Vector3(3f, 0.252f, -5f), 0.5f, 1f, true);
            rolling.linearVelocity = new Vector3(0f, 0f, 1f);
            rolling.angularVelocity = new Vector3(4f, 0f, 0f);
            Steps(500);
            Assert.That(_begun.Count, Is.EqualTo(2), $"one stream each over 10 s; {_source.Rejoined} rejoined in the hold");
            Assert.That(_ended.Count, Is.EqualTo(0));
            Assert.That(rolling.position.z, Is.GreaterThan(-1f), "it rolled");
            StreamView view = View(rolling.GetComponent<Collider>());
            Assert.That(F(view, "slideSpeed"), Is.LessThan(0.05f), "rolling without slipping slides nothing");
        }

        /// <summary>A ball at rest on the plate, its stream begun, lifted by <paramref name="lift"/> beyond the contact distance.</summary>
        private Rigidbody Lifted(float lift, out double parted)
        {
            Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(0f, 0.252f, 0f), 0.5f, 1f, true);
            Steps(25);
            Assert.That(_begun.Count, Is.EqualTo(1));
            Collider collider = ball.GetComponent<Collider>();
            float contactDistance = collider.contactOffset + _plate.GetComponent<Collider>().contactOffset;
            ball.position += new Vector3(0f, contactDistance + lift, 0f);
            ball.linearVelocity = Vector3.zero;
            parted = _now + Step;
            return ball;
        }

        [Test]
        public void ABallLiftedALittle_KeepsItsStream()
        {
            Rigidbody ball = Lifted(0.002f, out _);
            PhysicsStep();
            Assert.That(_source.IsHeld(ball.GetComponent<Collider>()), Is.True, "parted and held");
            Steps(25);
            Assert.That(_begun.Count, Is.EqualTo(1), "it fell back within the hold");
            Assert.That(_ended.Count, Is.EqualTo(0));
            Assert.That(_source.Rejoined, Is.EqualTo(1));
        }

        [Test]
        public void ABallLiftedPastTheHoldDistance_EndsAtTheTimeItParted()
        {
            Rigidbody ball = Lifted(0.02f, out double parted);
            PhysicsStep();
            Assert.That(_ended.Count, Is.EqualTo(1), "ended in the step it parted in");
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(_ended[0].Time, Is.EqualTo(parted).Within(1e-9));
            Steps(25);
            Assert.That(_begun.Count, Is.EqualTo(2), "it lands again: a new stream");
            Assert.That(_source.Rejoined, Is.EqualTo(0));
        }

        [Test]
        public void ABallHeldApartPastTheHoldTime_EndsAtTheTimeItParted()
        {
            Rigidbody ball = Lifted(0.002f, out double parted);
            ball.isKinematic = true;
            int steps = Mathf.CeilToInt(_source.HoldTime / Step) + 2;
            Steps(steps);
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(_ended[0].Time, Is.EqualTo(parted).Within(1e-9), "stamped at the parting, not when the hold ran out");
            ball.isKinematic = false;
            Steps(25);
            Assert.That(_begun.Count, Is.EqualTo(2));
        }

        [Test]
        public void WithNoHold_EachPartingEndsTheStream()
        {
            _source.Configure("collision", 0f, 0f, 0f);
            Lifted(0.002f, out double parted);
            Steps(25);
            Assert.That(_begun.Count, Is.EqualTo(2), "it fell back: a new stream, as in Phase 1");
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Time, Is.EqualTo(parted).Within(1e-9));
            Assert.That(_source.Rejoined, Is.EqualTo(0));
        }

        /// <summary>
        /// Invariant 3: six balls on the plate, one lifted and thrown down every ten steps so that
        /// contacts begin, slide, part and end; after a warm-up, 120 steps counted in the steps in
        /// which the profiler counter <c>GC Allocated In Frame</c> moved. The Editor's other threads
        /// allocate now and then by themselves (Design §20.18), so a few are allowed; a cost per
        /// step or per begin would show in many.
        /// </summary>
        [Test]
        public void TheSourceAllocatesNothingPerStep()
        {
            _source.Configure("collision", 0f, 0f);
            Rigidbody[] balls = new Rigidbody[6];
            for (int i = 0; i < balls.Length; i++)
                balls[i] = Body(PrimitiveType.Sphere, new Vector3(i - 2.5f, 0.6f, 0f), 0.5f, 1f, true, 0.4f);
            int step = 0;
            void Run(int count)
            {
                for (int i = 0; i < count; i++, step++)
                {
                    if (step % 10 == 0)
                    {
                        Rigidbody ball = balls[(step / 10) % balls.Length];
                        ball.position = new Vector3(ball.position.x, 0.8f, 0f);
                        ball.linearVelocity = new Vector3(1f, -2f, 0.5f);
                        ball.angularVelocity = new Vector3(0f, 3f, 0f);
                    }
                    PhysicsStep();
                }
            }
            Run(200);
            int begunBefore = _begun.Count, allocating = 0;
            using (Unity.Profiling.ProfilerRecorder recorder = Unity.Profiling.ProfilerRecorder.StartNew(
                       Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1))
            {
                long last = recorder.CurrentValue;
                for (int i = 0; i < 120; i++)
                {
                    Run(1);
                    long now = recorder.CurrentValue;
                    if (now != last) allocating++;
                    last = now;
                }
            }
            int begun = _begun.Count - begunBefore;
            Assert.That(begun, Is.GreaterThanOrEqualTo(10), "contacts kept beginning");
            Assert.That(allocating, Is.LessThanOrEqualTo(3), $"{allocating} of 120 steps allocated, with {begun} begins");
        }

        [Test]
        public void ASchemaWithThePhase1FieldsOnly_IsWrittenAsBefore()
        {
            Assert.That(EarlierSchemas.Register(out string error), Is.True, error);
            _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("collision", EarlierSchemas.Collision.Name, tail: 10f));
            Assert.That(_hub.TryGetChannel("collision", out _channel), Is.True, string.Join("; ", _hub.Problems));
            Assert.That(_channel.Schema.Width, Is.EqualTo(14));
            Rigidbody ball = Body(PrimitiveType.Sphere, new Vector3(0f, Radius + 0.05f, 0f), 2f * Radius, 1f, false);
            ball.linearVelocity = new Vector3(0f, -2f, 0f);
            Steps(6);
            Assert.That(_begun.Count, Is.EqualTo(1));
            Assert.That(_source.Problem, Is.Null);
            StreamView view = View(ball.GetComponent<Collider>());
            Assert.That(F(view, "speed"), Is.EqualTo(2f).Within(1e-3f));
            Assert.That(V(view, "relativeVelocity").y, Is.Not.EqualTo(0f));
        }

        /// <summary>
        /// M8: the cost of a physics step with 64 boxes sliding and turning on the plate, each a
        /// live stream: the source writing the fields of Phase 6, those of Phase 1 only (a schema
        /// with the 14 floats), and disabled (physics and the callbacks' dispatch alone). Each is
        /// the median of 7 runs of 50 steps; the whole step (simulation, the source's check, the
        /// hub's step) is timed. Explicit; reports to
        /// <c>Temp/ChannelsPerformance/M8_ACollisionStep.txt</c>.
        /// </summary>
        [Test, Explicit, Category("ChannelsPerformance")]
        public void M8_ACollisionStep_Phase6AgainstPhase1Fields()
        {
            const int Count = 64, Runs = 7, StepsPerRun = 50;
            Assert.That(EarlierSchemas.Register(out string error), Is.True, error);
            PhysicsMaterial slippery = Slippery();
            Rigidbody[] boxes = new Rigidbody[Count];
            for (int i = 0; i < Count; i++)
            {
                boxes[i] = Body(PrimitiveType.Cube, Vector3.zero, 0.3f, 1f, true);
                boxes[i].GetComponent<Collider>().sharedMaterial = slippery;
            }

            void Place()
            {
                for (int i = 0; i < Count; i++)
                {
                    Rigidbody box = boxes[i];
                    box.position = new Vector3((i % 8) * 1.5f - 6f, 0.15f, (i / 8) * 1.5f - 6f);
                    box.rotation = Quaternion.identity;
                    box.linearVelocity = new Vector3(0.3f, 0f, 0.1f);
                    box.angularVelocity = new Vector3(0f, 2f, 0f);
                }
                Physics.SyncTransforms();
            }

            double Measure(string schema, bool enabled, out int live)
            {
                _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("collision", schema, tail: 1f));
                Assert.That(_hub.TryGetChannel("collision", out _channel), Is.True);
                _source.enabled = enabled;
                _hub.StepManual(_now);
                // Off the plate, so that every contact ends and begins again on the new channel: a
                // pair already touching gets no new enter.
                foreach (Rigidbody box in boxes) box.position += new Vector3(0f, 5f, 0f);
                Physics.SyncTransforms();
                Steps(15);
                Place();
                Steps(25); // settle, begin every stream
                double[] runs = new double[Runs];
                System.Diagnostics.Stopwatch watch = new();
                for (int r = 0; r < Runs; r++)
                {
                    Place();
                    PhysicsStep();
                    watch.Restart();
                    for (int i = 0; i < StepsPerRun; i++)
                        PhysicsStep();
                    watch.Stop();
                    runs[r] = watch.Elapsed.TotalMilliseconds / StepsPerRun;
                }
                live = 0;
                foreach (int strand in _channel.ActiveStrands)
                    if (_channel.View(strand).IsLive) live++;
                System.Array.Sort(runs);
                return runs[Runs / 2];
            }

            double phase6 = Measure(ChannelSchemas.CollisionName, true, out int live6);
            double phase1 = Measure(EarlierSchemas.Collision.Name, true, out int live1);
            double off = Measure(ChannelSchemas.CollisionName, false, out _);
            double phase6Again = Measure(ChannelSchemas.CollisionName, true, out _);
            Assert.That(live6, Is.EqualTo(Count), "every box a live stream");
            Assert.That(live1, Is.EqualTo(Count), "every box a live stream");
            string report = $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss} M8_ACollisionStep: a physics step of {Count} boxes sliding and turning on a plate, each a live stream " +
                            $"(median of {Runs} runs of {StepsPerRun} steps): source off {off:0.0000} ms; Phase 1 fields {phase1:0.0000} ms " +
                            $"({(phase1 - off) / Count * 1e6:0} ns per stream over off); Phase 6 fields {phase6:0.0000} ms, again {phase6Again:0.0000} ms " +
                            $"({(System.Math.Min(phase6, phase6Again) - off) / Count * 1e6:0} ns per stream over off); {SystemInfo.processorType}, Unity {Application.unityVersion}";
            System.IO.Directory.CreateDirectory("Temp/ChannelsPerformance");
            System.IO.File.WriteAllText("Temp/ChannelsPerformance/M8_ACollisionStep.txt", report);
            TestContext.WriteLine(report);
        }
    }
}
