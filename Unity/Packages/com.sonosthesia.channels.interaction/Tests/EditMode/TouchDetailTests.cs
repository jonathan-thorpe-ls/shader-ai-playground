using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The fields of Phase 6 on the touch source (plan §5.3, §5.4, M5), driven frame by frame in
    /// Edit Mode: a scripted actor, a sphere of 2 cm, enters a pad (a box 1 m square and 10 cm
    /// high, its top at 5 cm above its centre) at known angles and speeds, is pressed to a known
    /// depth, slid, turned and lifted, and every field is checked against its answer.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class TouchDetailTests
    {
        private const float Radius = 0.02f;
        private const double Dt = 0.01;
        private readonly List<Object> _made = new();
        private readonly List<StrandEvent> _ended = new();
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private TouchSource _source;
        private TouchActor _actor;
        private Transform _pad;
        private double _now;

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
            _ended.Clear();
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>The hub, the pad at <paramref name="position"/> turned by <paramref name="rotation"/>, and the actor outside.</summary>
        private void Build(Vector3 position, Quaternion rotation, string schema = ChannelSchemas.TouchName)
        {
            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("touch", schema, tail: 10f));
            Assert.That(_hub.TryGetChannel("touch", out _channel), Is.True, string.Join("; ", _hub.Problems));
            GameObject pad = new("pad");
            pad.transform.SetParent(root.transform, false);
            pad.transform.SetPositionAndRotation(position, rotation);
            _pad = pad.transform;
            BoxCollider box = pad.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 0.1f, 1f);
            _source = pad.AddComponent<TouchSource>();
            _source.Configure("touch", box);
            GameObject actor = Made(new GameObject("actor"));
            actor.transform.position = new Vector3(50f, 50f, 50f);
            actor.AddComponent<SphereCollider>().radius = Radius;
            _actor = actor.AddComponent<TouchActor>();
            _now = 10.0;
        }

        /// <summary>Puts the actor at a place given in the pad's frame, and steps.</summary>
        private void At(Vector3 local, Quaternion? localRotation = null)
        {
            _now += Dt;
            _actor.transform.SetPositionAndRotation(_pad.position + _pad.rotation * local,
                _pad.rotation * (localRotation ?? Quaternion.identity));
            _hub.ManualTime = _now;
            _source.Tick();
            _hub.StepManual(_now);
            foreach (StrandEvent end in _channel.Ended) _ended.Add(end);
        }

        private StreamView View()
        {
            StreamId id = _source.StreamOf(_actor);
            Assert.That(id.IsValid, Is.True, "the actor has a stream");
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            return _channel.View(strand);
        }

        private float F(StreamView view, string field) => view.GetFloat(_channel.Schema.GetHandle(field));
        private Vector3 V(StreamView view, string field) => view.GetVector3(_channel.Schema.GetHandle(field));
        private Quaternion Q(StreamView view, string field) => view.GetQuaternion(_channel.Schema.GetHandle(field));

        /// <summary>The height of the actor's centre in the frame when its lowest point is <paramref name="depth"/> under the top.</summary>
        private static float Pressed(float depth) => 0.05f + Radius - depth;

        private static IEnumerable<TestCaseData> Entries() =>
            from elevation in new[] { 10f, 30f, 60f, 90f }
            from speed in new[] { 0.5f, 2f }
            select new TestCaseData(elevation, speed);

        [TestCaseSource(nameof(Entries))]
        public void AnEntry_FixedFieldsMatchTheKnownAnswer(float elevation, float speed)
        {
            Build(Vector3.zero, Quaternion.identity);
            _pad.gameObject.AddComponent<ContactProfile>().Configure(0.1f, 0.7f);
            _actor.gameObject.AddComponent<ContactProfile>().Configure(0.9f, 0.2f, 0.3f);
            Vector3 direction = new(Mathf.Cos(elevation * Mathf.Deg2Rad), -Mathf.Sin(elevation * Mathf.Deg2Rad), 0f);
            // At a constant velocity, its lowest point reaching the top at t = 0.035 s.
            Vector3 reach = new(-0.2f, Pressed(0f), 0f);
            for (int i = 0; i < 8 && !_source.StreamOf(_actor).IsValid; i++)
                At(reach + direction * (speed * (float)((i + 1) * Dt - 0.035)));
            StreamView view = View();
            float sine = Mathf.Sin(elevation * Mathf.Deg2Rad), cosine = Mathf.Cos(elevation * Mathf.Deg2Rad);
            Assert.That(F(view, "incidence"), Is.EqualTo(sine).Within(1e-3f));
            Assert.That(F(view, "approachSpeed"), Is.EqualTo(speed * sine).Within(1e-3f * speed));
            Assert.That(F(view, "grazeSpeed"), Is.EqualTo(speed * cosine).Within(1e-3f * speed));
            Assert.That(F(view, "mass"), Is.EqualTo(0.3f), "the actor's profile: a volume is not moved");
            Assert.That(F(view, "momentum"), Is.EqualTo(0.3f * speed * sine).Within(1e-3f * speed));
            Assert.That(F(view, "sourceSharpness"), Is.EqualTo(0.1f));
            Assert.That(F(view, "sourceHardness"), Is.EqualTo(0.7f));
            Assert.That(F(view, "actorSharpness"), Is.EqualTo(0.9f));
            Assert.That(F(view, "actorHardness"), Is.EqualTo(0.2f));
            Assert.That(Vector3.Distance(V(view, "normal"), Vector3.up), Is.LessThan(1e-4f), $"normal {V(view, "normal"):F4}");
            float depth = 0.05f - (_actor.transform.position.y - Radius);
            Assert.That(F(view, "depth"), Is.EqualTo(depth).Within(1e-4f), "how far its lowest point is under the top");
            Assert.That(F(view, "slide"), Is.EqualTo(0f));
            Assert.That(F(view, "twistRate"), Is.EqualTo(0f));
        }

        [Test]
        public void PressedSlidTurnedAndLifted_EveryFieldMatches()
        {
            // A pad turned 90 degrees about up and moved: every value is in its frame.
            Build(new Vector3(1f, 0.3f, -2f), Quaternion.Euler(0f, 90f, 0f));
            // Down onto the top at 0.5 m/s, to a depth of 1 cm.
            float y = Pressed(-0.01f);
            while (y > Pressed(0.01f) + 1e-6f)
            {
                y = Mathf.Max(Pressed(0.01f), y - 0.005f);
                At(new Vector3(-0.3f, y, 0.1f));
            }
            At(new Vector3(-0.3f, y, 0.1f));
            StreamView view = View();
            Assert.That(F(view, "incidence"), Is.EqualTo(1f).Within(1e-3f), "straight down");
            Assert.That(F(view, "approachSpeed"), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(F(view, "depth"), Is.EqualTo(0.01f).Within(1e-4f));
            Assert.That(Vector3.Distance(V(view, "normal"), Vector3.up), Is.LessThan(1e-4f));
            Assert.That(F(view, "mass"), Is.EqualTo(0f), "no rigidbody and no profile: not known");
            Assert.That(F(view, "actorSharpness"), Is.EqualTo(ContactProfile.Neutral));

            // Slid 30 cm along the frame's x at 1 m/s.
            for (int i = 1; i <= 30; i++)
                At(new Vector3(-0.3f + 0.01f * i, y, 0.1f));
            view = View();
            Assert.That(F(view, "slideSpeed"), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(F(view, "slide"), Is.EqualTo(0.3f).Within(1e-3f));
            Assert.That(F(view, "depth"), Is.EqualTo(0.01f).Within(1e-4f));

            // Turned 90 degrees about up over 0.5 s, in place.
            for (int i = 1; i <= 50; i++)
            {
                At(new Vector3(0f, y, 0.1f), Quaternion.AngleAxis(1.8f * i, Vector3.up));
                if (i == 25)
                    Assert.That(F(View(), "twistRate"), Is.EqualTo(180f).Within(0.1f), "degrees per second about up");
            }
            view = View();
            Assert.That(F(view, "slide"), Is.EqualTo(0.3f).Within(1e-3f), "no slide while it turns in place");
            Assert.That(F(view, "twist"), Is.EqualTo(90f).Within(1e-3f));
            Quaternion rotation = Q(view, "rotation");
            Assert.That(Quaternion.Angle(rotation, Quaternion.AngleAxis(90f, Vector3.up)), Is.LessThan(0.01f), $"rotation {rotation.eulerAngles:F3}");
            Assert.That(F(view, "partSpeed"), Is.EqualTo(0f), "final: the default until the end");

            // Lifted straight up at 0.5 m/s.
            StreamId id = _source.StreamOf(_actor);
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            for (int i = 1; i <= 10 && _ended.Count == 0; i++)
                At(new Vector3(0f, y + 0.005f * i, 0.1f), Quaternion.AngleAxis(90f, Vector3.up));
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(F(_channel.View(strand), "partSpeed"), Is.EqualTo(0.5f).Within(1e-3f), "the speed along the normal it left at");
        }

        [Test]
        public void ADeepPress_TheNormalIsTheShortestWayOut()
        {
            // Past the middle of a 10 cm pad, the shortest way out is through the bottom (spike S3).
            Build(Vector3.zero, Quaternion.identity);
            At(new Vector3(0f, Pressed(0.01f), 0f));
            At(new Vector3(0f, -0.03f, 0f));
            StreamView view = View();
            Assert.That(Vector3.Distance(V(view, "normal"), Vector3.down), Is.LessThan(1e-4f));
            Assert.That(F(view, "depth"), Is.EqualTo(0.05f - 0.03f + Radius).Within(1e-4f));
        }

        [Test]
        public void AnActorWithARigidbody_HasItsMass()
        {
            Build(Vector3.zero, Quaternion.identity);
            Rigidbody body = _actor.gameObject.AddComponent<Rigidbody>();
            body.mass = 2.5f;
            body.isKinematic = false;
            body.useGravity = false;
            _actor.gameObject.AddComponent<ContactProfile>().Configure(0.5f, 0.5f, 9f);
            At(new Vector3(0f, Pressed(-0.01f), 0f));
            At(new Vector3(0f, Pressed(0.01f), 0f));
            Assert.That(F(View(), "mass"), Is.EqualTo(2.5f), "the rigidbody's mass, not the profile's");
            Assert.That(F(View(), "momentum"), Is.EqualTo(2.5f * 2f).Within(1e-3f), "2 cm in 10 ms");
        }

        [Test]
        public void TimedOut_PartSpeedIsZero()
        {
            Build(Vector3.zero, Quaternion.identity);
            _source.Configure("touch", _pad.GetComponent<BoxCollider>(), TouchDistanceMode.FromCentre, 0.05f);
            At(new Vector3(0f, Pressed(0.01f), 0f));
            StreamId id = _source.StreamOf(_actor);
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True);
            for (int i = 0; i < 10; i++) At(new Vector3(0f, Pressed(0.01f), 0f));
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.TimedOut));
            Assert.That(F(_channel.View(strand), "partSpeed"), Is.EqualTo(0f));
        }

        [Test]
        public void ASchemaWithThePhase3FieldsOnly_IsWrittenAsBefore()
        {
            Assert.That(EarlierSchemas.Register(out string error), Is.True, error);
            Build(Vector3.zero, Quaternion.identity, EarlierSchemas.Touch.Name);
            Assert.That(_channel.Schema.Width, Is.EqualTo(17));
            At(new Vector3(0f, Pressed(-0.01f), 0f));
            for (int i = 1; i <= 5; i++) At(new Vector3(0.01f * i, Pressed(0.01f), 0f));
            StreamView view = View();
            Assert.That(_source.Problem, Is.Null);
            Assert.That(V(view, "position").x, Is.EqualTo(0.05f).Within(1e-4f));
            Assert.That(F(view, "speed"), Is.EqualTo(1f).Within(1e-3f));
        }

        [Test]
        public void TheFieldsOfPhase3_KeepTheirPlaces()
        {
            ChannelSchema touch = ChannelSchemas.Touch;
            for (int i = 0; i < EarlierSchemas.Touch.FieldCount; i++)
            {
                Assert.That(touch[i].Name, Is.EqualTo(EarlierSchemas.Touch[i].Name));
                Assert.That(touch[i].Offset, Is.EqualTo(EarlierSchemas.Touch[i].Offset));
                Assert.That(touch[i].Type, Is.EqualTo(EarlierSchemas.Touch[i].Type));
                Assert.That(touch[i].Mode, Is.EqualTo(EarlierSchemas.Touch[i].Mode));
            }
            string[] collision = { "source", "actor", "point", "normal", "impulse", "speed", "relativeVelocity", "force" };
            for (int i = 0; i < collision.Length; i++)
                Assert.That(ChannelSchemas.Collision[i].Name, Is.EqualTo(collision[i]));
            Assert.That(ChannelSchemas.Collision[collision.Length].Offset, Is.EqualTo(14), "the fields of Phase 1 fill 14 floats");
        }
    }
}
