using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>The pointer source with the scripted provider (plan §5.7, M7).</summary>
    public sealed class PointerChannelSourceTests
    {
        private readonly List<Object> _made = new();
        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private PointerChannelSource _source;
        private ScriptedPointerProvider _script;
        private Camera _camera;
        private BoxCollider _pad;
        private double _now;

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>
        /// A hub with a manual clock and a channel 'pointer'; a camera 10 m above a pad of 10 m by
        /// 10 m that it sees whole, drawn into 200 by 200 pixels; a source with a scripted provider.
        /// </summary>
        private void Build(int maximum = 1024, ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, string ranking = "")
        {
            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("pointer", ChannelSchemas.PointerName, initialStrands: Mathf.Min(16, maximum),
                    maximumStrands: maximum, whenFull: whenFull, rankingField: ranking));
            Assert.That(_hub.TryGetChannel("pointer", out _channel), Is.True, string.Join("; ", _hub.Problems));

            GameObject eye = Made(new GameObject("camera"));
            eye.transform.SetPositionAndRotation(new Vector3(0, 10, 0), Quaternion.Euler(90, 0, 0));
            _camera = eye.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 5f;
            _camera.targetTexture = Made(new RenderTexture(200, 200, 0));
            _camera.enabled = false;

            GameObject pad = Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            pad.transform.localScale = new Vector3(10f, 0.1f, 10f);
            _pad = pad.GetComponent<BoxCollider>();
            Physics.SyncTransforms();

            GameObject source = new("source");
            source.transform.SetParent(root.transform, false);
            _script = source.AddComponent<ScriptedPointerProvider>();
            _source = source.AddComponent<PointerChannelSource>();
            _source.ConfigureCollider("pointer", _pad, _camera, _script);
            _now = 0;
        }

        private void Script(float loop, params ScriptedStroke[] strokes) =>
            _script.Configure(strokes, loop, true, _camera);

        /// <summary>One frame at <paramref name="time"/>: the source reads, then the hub steps.</summary>
        private void Frame(double time)
        {
            _now = time;
            _hub.ManualTime = time;
            _source.Tick();
            _hub.StepManual(time);
        }

        private StreamView ViewOf(int pointer)
        {
            StreamId id = _source.StreamOf(pointer);
            Assert.That(_channel.TryGetStrand(id, out int strand), Is.True, $"pointer {pointer} has no live stream");
            return _channel.View(strand);
        }

        private Vector2 Vector2Of(StreamView view, string field) => view.GetVector2(_channel.Schema.GetHandle(field));
        private Vector3 Vector3Of(StreamView view, string field) => view.GetVector3(_channel.Schema.GetHandle(field));
        private float FloatOf(StreamView view, string field) => view.GetFloat(_channel.Schema.GetHandle(field));

        private List<int> LivePointers()
        {
            ChannelFieldHandle pointer = _channel.Schema.GetHandle(ChannelSchemas.PointerFields.Pointer);
            List<int> pointers = new();
            foreach (int strand in _channel.ActiveStrands)
            {
                StreamView view = _channel.View(strand);
                if (view.IsLive)
                    pointers.Add(view.GetId(pointer));
            }
            pointers.Sort();
            return pointers;
        }

        [Test]
        public void OneStreamPerPointer()
        {
            Build();
            Script(0f,
                new ScriptedStroke(1, 0f, 1f, new Vector2(0.2f, 0.2f)),
                new ScriptedStroke(2, 0f, 1f, new Vector2(0.8f, 0.8f)),
                new ScriptedStroke(3, 0.5f, 1f, new Vector2(0.5f, 0.5f)));
            Frame(1.0);
            Assert.That(LivePointers(), Is.EqualTo(new[] { 1, 2 }));
            Frame(1.1);
            Assert.That(_channel.Counters.Begun, Is.EqualTo(2), "a pointer held down begins once");
            Frame(1.5);
            Assert.That(LivePointers(), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(_source.StreamOf(1), Is.Not.EqualTo(_source.StreamOf(2)));
            Frame(2.0);
            Assert.That(LivePointers(), Is.EqualTo(new[] { 3 }), "1 and 2 released after a second");
            Assert.That(_channel.Ended.ToArray().Count(e => e.Reason == StreamEndReason.Released), Is.EqualTo(2));
            Frame(2.5);
            Assert.That(LivePointers(), Is.Empty);
            Assert.That(_channel.Counters.Begun, Is.EqualTo(3));
        }

        [Test]
        public void SourceIsTheIdentifierOfTheEndpointAboveTheSource()
        {
            Build();
            InteractionEndpoint endpoint = _hub.gameObject.AddComponent<InteractionEndpoint>();
            Script(0f, new ScriptedStroke(4, 0f, 1f, new Vector2(0.5f, 0.5f)));
            Frame(3.0);
            Assert.That(endpoint.Id, Is.GreaterThan(0));
            Assert.That(ViewOf(4).GetId(_channel.Schema.GetHandle("source")), Is.EqualTo(endpoint.Id));
            Assert.That(InteractionEndpoints.TryGet(endpoint.Id, out InteractionEndpoint found) && found == endpoint, Is.True);
        }

        [Test]
        public void FixedFieldsHoldTheStart_PositionAndWorldFollow()
        {
            Build();
            // Across the pad's x, at mid y, in one second: 0.25 to 0.75 of the view.
            Script(0f, new ScriptedStroke(4, 0f, 1f, new Vector2(0.25f, 0.5f), new Vector2(0.75f, 0.5f)));
            Frame(3.0);
            StreamView view = ViewOf(4);
            Assert.That(Vector2Of(view, "startPosition").x, Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(Vector2Of(view, "position").x, Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(Vector3Of(view, "startWorld").x, Is.EqualTo(-2.5f).Within(1e-2f));
            Assert.That(Vector3Of(view, "world").y, Is.EqualTo(0.05f).Within(1e-3f), "on the pad's top face");
            Assert.That(view.GetId(_channel.Schema.GetHandle("source")), Is.Zero, "no endpoint: 0 (Phase 3 §5.2)");

            Frame(3.25);
            Frame(3.5);
            view = ViewOf(4);
            Assert.That(Vector2Of(view, "startPosition").x, Is.EqualTo(0.25f).Within(1e-3f), "fixed: still the start");
            Assert.That(Vector3Of(view, "startWorld").x, Is.EqualTo(-2.5f).Within(1e-2f));
            Assert.That(Vector2Of(view, "position").x, Is.EqualTo(0.5f).Within(1e-3f), "follows");
            Assert.That(Vector2Of(view, "position").y, Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(Vector3Of(view, "world").x, Is.EqualTo(0f).Within(1e-2f));
            Assert.That(FloatOf(view, "speed"), Is.EqualTo(0.5f).Within(1e-3f), "half a pad width per second");
            Assert.That(FloatOf(view, "pressure"), Is.EqualTo(1f));
        }

        [TestCase(PointerLeaveMode.End)]
        [TestCase(PointerLeaveMode.KeepUntilRelease)]
        public void LeavingThePad(PointerLeaveMode mode)
        {
            Build();
            _source.ConfigureCollider("pointer", _pad, _camera, _script, mode);
            // From the middle to beyond the right edge (the view is exactly the pad), then back.
            Script(0f, new ScriptedStroke(5, 0f, 2f, new Vector2(0.5f, 0.5f), new Vector2(1.5f, 0.5f), new Vector2(0.5f, 0.5f)));
            Frame(0.0);
            StreamId first = _source.StreamOf(5);
            Frame(0.25);
            Assert.That(_channel.IsLive(first), Is.True);
            Frame(0.75); // at 1.25 of the view: off the pad
            if (mode == PointerLeaveMode.End)
            {
                Assert.That(_channel.IsLive(first), Is.False);
                Assert.That(_channel.Ended.ToArray().Single().Reason, Is.EqualTo(StreamEndReason.Gated));
                Frame(1.75); // back on the pad, still pressed: a new stream
                StreamId second = _source.StreamOf(5);
                Assert.That(second, Is.Not.EqualTo(first));
                Assert.That(_channel.IsLive(second), Is.True);
                Assert.That(_channel.Counters.Begun, Is.EqualTo(2));
            }
            else
            {
                Assert.That(_channel.IsLive(first), Is.True, "kept until release");
                Assert.That(Vector2Of(ViewOf(5), "position").x, Is.EqualTo(1.25f).Within(1e-3f), "on the pad's plane, outside 0 to 1");
                Frame(1.75);
                Assert.That(_source.StreamOf(5), Is.EqualTo(first));
                Assert.That(_channel.Counters.Begun, Is.EqualTo(1));
            }
            Frame(2.5);
            Assert.That(LivePointers(), Is.Empty);
            Assert.That(_channel.Ended.ToArray().Single().Reason, Is.EqualTo(StreamEndReason.Released));
        }

        [Test]
        public void ScreenRectanglePad()
        {
            Build();
            // The right half of the view is the pad.
            _source.ConfigureScreen("pointer", new Rect(0.5f, 0f, 0.5f, 1f), _camera, _script);
            Script(0f,
                new ScriptedStroke(1, 0f, 1f, new Vector2(0.25f, 0.5f)),
                new ScriptedStroke(2, 0f, 1f, new Vector2(0.75f, 0.25f)));
            Frame(0.0);
            Assert.That(LivePointers(), Is.EqualTo(new[] { 2 }), "the left half is not the pad");
            Vector2 position = Vector2Of(ViewOf(2), "position");
            Assert.That(position.x, Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(position.y, Is.EqualTo(0.25f).Within(1e-3f));
        }

        [Test]
        public void Defect8_DisablingTheSourceEndsItsStreams()
        {
            Build();
            Script(0f,
                new ScriptedStroke(1, 0f, 5f, new Vector2(0.2f, 0.2f)),
                new ScriptedStroke(2, 0f, 5f, new Vector2(0.8f, 0.8f)));
            Frame(0.0);
            Assert.That(LivePointers().Count, Is.EqualTo(2));
            _source.enabled = false;
            Frame(0.1);
            Assert.That(LivePointers(), Is.Empty);
            Assert.That(_channel.Ended.Length, Is.EqualTo(2));
            Assert.That(_channel.Ended.ToArray().All(e => e.Reason == StreamEndReason.SourceLost), Is.True);
        }

        [Test]
        public void Defect8_AgeIsRightFromTheFirstFrame()
        {
            Build();
            Script(0f, new ScriptedStroke(1, 0f, 5f, new Vector2(0.5f, 0.5f)));
            Frame(100.0);
            StreamView view = ViewOf(1);
            Assert.That(view.BeginTime, Is.EqualTo(100.0));
            Assert.That(view.Age, Is.EqualTo(0f).Within(1e-6f), "1.x StartTime returned 0, so the first age was the clock");
            Frame(100.1);
            Assert.That(ViewOf(1).Age, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [TestCase(ChannelFullPolicy.Refuse, new[] { 1, 2 }, 1, 0)]
        [TestCase(ChannelFullPolicy.StealOldest, new[] { 2, 3 }, 0, 1)]
        [TestCase(ChannelFullPolicy.StealLowest, new[] { 1, 3 }, 0, 1)]
        public void ThreePointersOnTwoStrands(ChannelFullPolicy policy, int[] expected, int refused, int stolen)
        {
            Build(2, policy, "pressure");
            Script(0f,
                new ScriptedStroke(1, 0.0f, 5f, new Vector2(0.2f, 0.2f)) { pressure = 0.9f },
                new ScriptedStroke(2, 0.1f, 5f, new Vector2(0.5f, 0.5f)) { pressure = 0.2f },
                new ScriptedStroke(3, 0.2f, 5f, new Vector2(0.8f, 0.8f)) { pressure = 0.5f });
            for (int frame = 0; frame <= 30; frame++)
                Frame(frame * 0.1);
            Assert.That(LivePointers(), Is.EqualTo(expected));
            Assert.That(_channel.Counters.Refused, Is.EqualTo(refused), "a refused pointer waits for its release, it does not ask every frame");
            Assert.That(_channel.Counters.Stolen, Is.EqualTo(stolen), "a stolen pointer does not begin again while pressed");
            Assert.That(_channel.Counters.Begun, Is.EqualTo(3 - refused));
        }

        [Test]
        public void ScriptLoops()
        {
            Build();
            Script(1f, new ScriptedStroke(1, 0.1f, 0.5f, new Vector2(0.5f, 0.5f)));
            for (int frame = 0; frame < 30; frame++)
                Frame(frame * 0.1);
            Assert.That(_channel.Counters.Begun, Is.EqualTo(3), "three loops of a second");
            Assert.That(_channel.Counters.Ended, Is.EqualTo(3));
        }

        [Test]
        public void AProblemIsReportedWithoutAPad()
        {
            Build();
            _source.ConfigureCollider("pointer", null, _camera, _script);
            Frame(0.0);
            Assert.That(_source.Problem, Does.Contain("pad"));
            _source.ConfigureCollider("nothing", _pad, _camera, _script);
            Frame(0.1);
            Assert.That(_source.Problem, Does.Contain("nothing"));
        }
    }
}
