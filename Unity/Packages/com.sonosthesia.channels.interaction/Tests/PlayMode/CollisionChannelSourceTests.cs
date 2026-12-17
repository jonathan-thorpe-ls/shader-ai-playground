using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The collision source (plan §5.8, M8), in Play Mode with physics simulated by the test
    /// (<see cref="Physics.Simulate"/>) and the hub on a manual clock: each physics step is given
    /// its own time, so the stamps of the commands can be checked against it.
    /// </summary>
    public sealed class CollisionChannelSourceTests
    {
        private const float Step = 0.02f;

        private readonly List<Object> _made = new();
        private SimulationMode _mode;
        private bool _reuse;
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private CollisionChannelSource _source;
        private double _now;
        /// <summary>Begins and ends seen at the hub's steps, with their times.</summary>
        private readonly List<StrandEvent> _begun = new();
        private readonly List<StrandEvent> _ended = new();
        /// <summary>The physics step times at which the source saw a new contact.</summary>
        private readonly List<double> _contactTimes = new();

        [SetUp]
        public void SetUp()
        {
            _begun.Clear();
            _ended.Clear();
            _contactTimes.Clear();
            _mode = Physics.simulationMode;
            _reuse = Physics.reuseCollisionCallbacks;
            Physics.simulationMode = SimulationMode.Script;
            Physics.reuseCollisionCallbacks = true; // Unity reuses one Collision object: the key must not be it (1.x defect 9)

            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("collision", ChannelSchemas.CollisionName));
            Assert.That(_hub.TryGetChannel("collision", out _channel), Is.True);

            GameObject floor = Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "floor";
            floor.transform.SetParent(root.transform, false);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            _source = floor.AddComponent<CollisionChannelSource>();
            _source.Configure("collision", 0f, 10f);
            _now = 100.0;
            _hub.StepManual(_now);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            Physics.simulationMode = _mode;
            Physics.reuseCollisionCallbacks = _reuse;
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private Rigidbody Ball(float x, float height)
        {
            GameObject ball = Made(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            ball.name = $"ball {x}";
            ball.transform.position = new Vector3(x, height + 0.5f, 0f);
            Rigidbody body = ball.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            return body;
        }

        /// <summary>
        /// One frame of two physics steps: each step is given its time on the hub's clock, the
        /// source checks its contacts after it, and the hub steps at the end of the frame.
        /// </summary>
        private void Frame()
        {
            for (int sub = 0; sub < 2; sub++)
            {
                _now += Step;
                _hub.ManualTime = _now;
                int before = _channel.PendingBegins;
                Physics.Simulate(Step);
                _source.Tick();
                for (int i = before; i < _channel.PendingBegins; i++)
                    _contactTimes.Add(_now);
            }
            _hub.StepManual(_now);
            foreach (StrandEvent e in _channel.Begun) _begun.Add(e);
            foreach (StrandEvent e in _channel.Ended) _ended.Add(e);
        }

        private string History()
        {
            System.Text.StringBuilder text = new();
            foreach (StrandEvent e in _begun) text.Append($"begin s{e.Strand} {e.Time - 100.0:0.000}; ");
            foreach (StrandEvent e in _ended) text.Append($"end s{e.Strand} {e.Time - 100.0:0.000} {e.Reason}; ");
            return text.ToString();
        }

        private void Frames(float seconds)
        {
            int count = Mathf.RoundToInt(seconds / (2 * Step));
            for (int i = 0; i < count; i++)
                Frame();
        }

        [Test]
        public void OneStreamPerPair_TwoSimultaneousContactsStayTwoStreams()
        {
            Rigidbody left = Ball(-3f, 0.5f);
            Rigidbody right = Ball(3f, 0.5f);
            // Endpoints (Phase 3 §5.2): the left ball has one, the right none; the floor's is on the
            // object above it.
            InteractionEndpoint leftEndpoint = left.gameObject.AddComponent<InteractionEndpoint>();
            InteractionEndpoint floorEndpoint = _hub.gameObject.AddComponent<InteractionEndpoint>();
            Frames(1f);
            Assert.That(_begun.Count, Is.EqualTo(2), "two balls landing in the same step: two streams. " + History());
            Assert.That(_begun[0].Time, Is.EqualTo(_begun[1].Time), "in the same physics step");
            Assert.That(_channel.LiveCount, Is.EqualTo(2));
            Assert.That(_source.StreamOf(left.GetComponent<Collider>()), Is.Not.EqualTo(_source.StreamOf(right.GetComponent<Collider>())));

            ChannelFieldHandle actor = _channel.Schema.GetHandle("actor");
            ChannelFieldHandle point = _channel.Schema.GetHandle("point");
            ChannelFieldHandle normal = _channel.Schema.GetHandle("normal");
            ChannelFieldHandle impulse = _channel.Schema.GetHandle("impulse");
            ChannelFieldHandle speed = _channel.Schema.GetHandle("speed");
            ChannelFieldHandle source = _channel.Schema.GetHandle("source");
            foreach (Rigidbody ball in new[] { left, right })
            {
                Collider collider = ball.GetComponent<Collider>();
                Assert.That(_channel.TryGetStrand(_source.StreamOf(collider), out int strand), Is.True);
                StreamView view = _channel.View(strand);
                Assert.That(view.GetId(actor), Is.EqualTo(ball == left ? leftEndpoint.Id : 0));
                Assert.That(view.GetId(source), Is.EqualTo(floorEndpoint.Id));
                Assert.That(view.GetVector3(point).x, Is.EqualTo(ball.position.x).Within(0.05f), "the contact is under the ball");
                Assert.That(view.GetVector3(point).y, Is.EqualTo(0f).Within(0.05f));
                Assert.That(Mathf.Abs(view.GetVector3(normal).y), Is.EqualTo(1f).Within(0.01f));
                Assert.That(view.GetFloat(impulse), Is.GreaterThan(0f));
                Assert.That(view.GetFloat(speed), Is.GreaterThan(1f), "a fall of half a metre: about 3 m/s");
            }
        }

        [Test]
        public void OffsetsEqualThePhysicsStepTimes()
        {
            Ball(0f, 0.31f);
            Ball(5f, 0.6f);
            Frames(1f);
            Assert.That(_begun.Count, Is.EqualTo(2));
            Assert.That(_contactTimes.Count, Is.EqualTo(2));
            _contactTimes.Sort();
            List<double> begun = new() { _begun[0].Time, _begun[1].Time };
            begun.Sort();
            for (int i = 0; i < 2; i++)
                Assert.That(begun[i], Is.EqualTo(_contactTimes[i]).Within(1e-9), "a begin carries the time of its physics step, not of the frame");
            Assert.That(begun[0], Is.Not.EqualTo(begun[1]));
        }

        [Test]
        public void EndsWhenTheBodiesPart()
        {
            Rigidbody ball = Ball(0f, 0.5f);
            Frames(1f);
            Assert.That(_begun.Count, Is.EqualTo(1));
            ball.position = new Vector3(0f, 3f, 0f);
            ball.linearVelocity = Vector3.zero;
            Frame();
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(_source.ContactCount, Is.EqualTo(0));
            Frames(2f);
            Assert.That(_begun.Count, Is.EqualTo(2), "it lands again: a new stream");
        }

        [Test]
        public void EndsAtTheMaximumLength_AndDoesNotBeginAgainWhileTouching()
        {
            _source.Configure("collision", 0f, 0.5f);
            Ball(0f, 0.5f);
            Frames(3f);
            Assert.That(_begun.Count, Is.EqualTo(1), "one stream for the whole contact");
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.TimedOut));
            Assert.That(_ended[0].Time - _begun[0].Time, Is.EqualTo(0.5).Within(1e-6), "ended at the begin plus the maximum length");
            Assert.That(_source.ContactCount, Is.EqualTo(1), "still touching");
            Assert.That(_channel.LiveCount, Is.EqualTo(0));
        }

        [Test]
        public void DisablingTheSourceEndsTheStream()
        {
            Ball(0f, 0.5f);
            Frames(1f);
            Assert.That(_channel.LiveCount, Is.EqualTo(1));
            _source.enabled = false;
            Frame();
            Assert.That(_channel.LiveCount, Is.EqualTo(0));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.SourceLost));
        }

        [Test]
        public void DisablingTheOtherObjectEndsTheStream()
        {
            Rigidbody ball = Ball(0f, 0.5f);
            Frames(1f);
            Assert.That(_channel.LiveCount, Is.EqualTo(1));
            ball.gameObject.SetActive(false);
            Frame();
            Assert.That(_channel.LiveCount, Is.EqualTo(0));
            Assert.That(_ended.Count, Is.EqualTo(1));
            Assert.That(_source.ContactCount, Is.EqualTo(0));
            Assert.That(_ended[0].Reason, Is.EqualTo(StreamEndReason.SourceLost));
        }

        [Test]
        public void AContactBelowTheMinimumImpulseBeginsNoStream()
        {
            _source.Configure("collision", 1000f, 2f);
            Ball(0f, 0.5f);
            Frames(1f);
            Assert.That(_source.ContactCount, Is.EqualTo(1));
            Assert.That(_begun.Count, Is.EqualTo(0));
        }
    }
}
