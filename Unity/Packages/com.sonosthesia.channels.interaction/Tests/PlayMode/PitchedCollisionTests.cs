using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// Control Channels Phase 7 (plan §5.3, §5.5, M2): the collision source on a channel of the
    /// <c>pitchedCollision</c> schema writes the pitch of its body at each begin: a
    /// <see cref="ContactPitch"/> on the body, one above it, the source's default for a body with
    /// none, and a pitch changed between two strikes. On a plain channel it writes what it wrote
    /// before (the tests of phases 1 and 6, unchanged). It allocates nothing per step on a pitched
    /// channel. Physics is simulated by the test, each step given its own time on the hub's manual
    /// clock, as in <see cref="CollisionDetailTests"/>.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class PitchedCollisionTests
    {
        private const float Step = 0.02f;

        private readonly List<Object> _made = new();
        private SimulationMode _mode;
        private bool _reuse;
        private Vector3 _gravity;
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private readonly List<CollisionChannelSource> _sources = new();
        private double _now;
        private int _begun;

        [SetUp]
        public void SetUp()
        {
            _sources.Clear();
            _begun = 0;
            _mode = Physics.simulationMode;
            _reuse = Physics.reuseCollisionCallbacks;
            _gravity = Physics.gravity;
            Physics.simulationMode = SimulationMode.Script;
            Physics.reuseCollisionCallbacks = true;
            Physics.gravity = new Vector3(0f, -9.81f, 0f);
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

        private void Hub(string schema)
        {
            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("bars", schema, maximumStrands: 32, tail: 1f));
            Assert.That(_hub.TryGetChannel("bars", out _channel), Is.True, string.Join("; ", _hub.Problems));
            _now = 100.0;
            _hub.StepManual(_now);
        }

        /// <summary>
        /// A static bar 2 m square, its top at y = 0, at <paramref name="x"/>, carrying a collision
        /// source on <c>bars</c> that ends a stream as soon as the bodies part. Its pitch is on the
        /// bar, on the object above it, or nowhere.
        /// </summary>
        private CollisionChannelSource Bar(string name, float x, float? pitch, float? parentPitch = null)
        {
            GameObject holder = new($"{name} holder");
            holder.SetActive(false); // enabled once its source is configured, so it binds 'bars' only
            holder.transform.SetParent(_hub.transform, false); // the hub is found above the source
            if (parentPitch.HasValue) holder.AddComponent<ContactPitch>().Configure(parentPitch.Value);
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(holder.transform, false);
            bar.transform.position = new Vector3(x, -0.5f, 0f);
            bar.transform.localScale = new Vector3(2f, 1f, 2f);
            if (pitch.HasValue) bar.AddComponent<ContactPitch>().Configure(pitch.Value);
            CollisionChannelSource source = bar.AddComponent<CollisionChannelSource>();
            source.Configure("bars", 0f, 0f, 0f);
            holder.SetActive(true);
            _sources.Add(source);
            return source;
        }

        private Rigidbody Ball(float x, float height = 0.15f)
        {
            GameObject ball = Made(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            ball.name = $"ball {x}";
            ball.transform.position = new Vector3(x, height, 0f);
            ball.transform.localScale = Vector3.one * 0.2f;
            Rigidbody body = ball.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.linearVelocity = new Vector3(0f, -2f, 0f);
            return body;
        }

        private void Lift(Rigidbody ball, float height = 1.5f)
        {
            ball.position = new Vector3(ball.position.x, height, 0f);
            ball.transform.position = ball.position;
            ball.linearVelocity = new Vector3(0f, -2f, 0f);
            ball.angularVelocity = Vector3.zero;
        }

        private void PhysicsStep()
        {
            _now += Step;
            _hub.ManualTime = _now;
            Physics.Simulate(Step);
            foreach (CollisionChannelSource source in _sources) source.Tick();
            _hub.StepManual(_now);
            _begun += _channel.Begun.Length;
        }

        private void Steps(int count)
        {
            for (int i = 0; i < count; i++) PhysicsStep();
        }

        private float PitchOf(CollisionChannelSource source, Rigidbody ball)
        {
            StreamId id = source.StreamOf(ball.GetComponent<Collider>());
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True, $"{ball.name} on {source.name} has a stream");
            return _channel.View(strand).GetFloat(_channel.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch));
        }

        [Test]
        public void AStrikeTakesThePitchOfItsBar_OnItOrAboveIt_OrTheDefault()
        {
            Hub(ChannelSchemas.PitchedCollisionName);
            CollisionChannelSource own = Bar("own", -3f, 64.5f);
            CollisionChannelSource above = Bar("above", 0f, null, 45f);
            CollisionChannelSource none = Bar("none", 3f, null);
            none.DefaultPitch = 72f;
            Rigidbody a = Ball(-3f), b = Ball(0f), c = Ball(3f);
            Steps(4);
            Assert.That(_begun, Is.EqualTo(3), "a strike on each bar");
            Assert.That(PitchOf(own, a), Is.EqualTo(64.5f), "a pitch on the bar");
            Assert.That(PitchOf(above, b), Is.EqualTo(45f), "a pitch above it");
            Assert.That(PitchOf(none, c), Is.EqualTo(72f), "no pitch: the source's default");
            Assert.That((own.Defaulted, above.Defaulted, none.Defaulted), Is.EqualTo((0, 0, 1)));
        }

        [Test]
        public void APitchChangedBetweenTwoStrikes_IsTheSecondStrikePitch()
        {
            Hub(ChannelSchemas.PitchedCollisionName);
            CollisionChannelSource bar = Bar("bar", 0f, 50f);
            Rigidbody ball = Ball(0f);
            Steps(4);
            StreamId first = bar.StreamOf(ball.GetComponent<Collider>());
            Assert.That(PitchOf(bar, ball), Is.EqualTo(50f));
            bar.GetComponent<ContactPitch>().Configure(57f);
            Steps(2);
            Assert.That(PitchOf(bar, ball), Is.EqualTo(50f), "fixed: the stream keeps the pitch it began with");
            Lift(ball);
            Steps(40);
            StreamId second = bar.StreamOf(ball.GetComponent<Collider>());
            Assert.That(second.IsValid && second != first, Is.True, "a second strike, a second stream");
            Assert.That(PitchOf(bar, ball), Is.EqualTo(57f));
            Assert.That(bar.Defaulted, Is.Zero);
        }

        [Test]
        public void OnAPlainCollisionChannel_NothingIsWrittenOrCounted()
        {
            Hub(ChannelSchemas.CollisionName);
            CollisionChannelSource bar = Bar("bar", 0f, null);
            Ball(0f);
            Steps(4);
            Assert.That(_begun, Is.EqualTo(1));
            Assert.That(bar.Problem, Is.Null);
            Assert.That(bar.Defaulted, Is.Zero);
        }

        /// <summary>
        /// Invariant 3, as <see cref="CollisionDetailTests.TheSourceAllocatesNothingPerStep"/>
        /// counts it: three pitched bars (one without a pitch), a ball over each lifted and thrown
        /// down in turn; after a warm-up, 120 steps counted in the steps in which the profiler
        /// counter <c>GC Allocated In Frame</c> moved. A few are allowed for the Editor's other
        /// threads (Design §20.18).
        /// </summary>
        [Test]
        public void TheCollisionSourceAllocatesNothingPerStepOnAPitchedChannel()
        {
            Hub(ChannelSchemas.PitchedCollisionName);
            Bar("a", -3f, 60f);
            Bar("b", 0f, null, 62f);
            Bar("c", 3f, null);
            Rigidbody[] balls = { Ball(-3f), Ball(0f), Ball(3f) };
            int step = 0;
            void Run(int count)
            {
                for (int i = 0; i < count; i++, step++)
                {
                    if (step % 10 == 0)
                        Lift(balls[(step / 10) % balls.Length], 0.4f);
                    PhysicsStep();
                }
            }
            Run(200);
            int begunBefore = _begun, allocating = 0;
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
            int begun = _begun - begunBefore;
            Assert.That(begun, Is.GreaterThanOrEqualTo(8), "strikes kept beginning");
            Assert.That(allocating, Is.LessThanOrEqualTo(3), $"{allocating} of 120 steps allocated, with {begun} begins");
        }
    }
}
