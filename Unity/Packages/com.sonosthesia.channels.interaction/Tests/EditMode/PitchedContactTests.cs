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
    /// Control Channels Phase 7 (plan §5.3, §5.5, M2): the pointer and touch sources on a channel
    /// of a pitched schema write the pitch of their target at each begin: a <see cref="ContactPitch"/>
    /// on the target, one above it, the source's default for a target with none, and a pitch
    /// changed between two contacts. On a plain channel they write what they wrote before (the
    /// tests of phases 1 to 6, unchanged). Neither allocates per step on a pitched channel. The
    /// collision source's are in Play Mode (<c>PitchedCollisionTests</c>), where physics calls it.
    /// </summary>
    public sealed class PitchedContactTests
    {
        private readonly List<Object> _made = new();
        private TouchRig _rig;

        [TearDown]
        public void TearDown()
        {
            _rig?.Dispose();
            _rig = null;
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

        private static float PitchOf(ControlChannel channel, StreamId id)
        {
            Assert.That(channel.TryGetStrand(id, out int strand), Is.True, "the stream is live");
            return channel.View(strand).GetFloat(channel.Schema.GetHandle(ChannelSchemas.PitchedFields.Pitch));
        }

        // ------------------------------------------------------------------ pointer

        private ControlChannelHub _hub;
        private ControlChannel _channel;
        private Camera _camera;

        /// <summary>
        /// A hub on a manual clock with one channel of <paramref name="schema"/>, and a camera 10 m
        /// above the ground that sees 10 m across, drawn into 200 by 200 pixels.
        /// </summary>
        private void PointerRig(string schema)
        {
            GameObject root = Made(new GameObject("hub"));
            _hub = root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("pads", schema, initialStrands: 8, maximumStrands: 16));
            Assert.That(_hub.TryGetChannel("pads", out _channel), Is.True, string.Join("; ", _hub.Problems));
            GameObject eye = Made(new GameObject("camera"));
            eye.transform.SetPositionAndRotation(new Vector3(0, 10, 0), Quaternion.Euler(90, 0, 0));
            _camera = eye.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 5f;
            _camera.targetTexture = Made(new RenderTexture(200, 200, 0));
            _camera.enabled = false;
        }

        /// <summary>
        /// A pad of 2 m by 2 m at <paramref name="x"/> (viewport 0.1 + 0.1·x across), with the
        /// pointer source on the pad's own object (or on its child, if <paramref name="child"/>),
        /// read by a scripted pointer that presses its middle from 0 to 0.2 s, 0.5 to 0.7 s and 1 to 1.2 s.
        /// </summary>
        private PointerChannelSource Pad(string name, float x, float? pitch, float? parentPitch = null, bool child = false)
        {
            GameObject holder = new($"{name} holder");
            holder.transform.SetParent(_hub.transform, false); // the hub is found above the source
            if (parentPitch.HasValue) holder.AddComponent<ContactPitch>().Configure(parentPitch.Value);
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = name;
            pad.transform.SetParent(holder.transform, false);
            pad.transform.position = new Vector3(x, 0f, 0f);
            pad.transform.localScale = new Vector3(2f, 0.1f, 2f);
            if (pitch.HasValue) pad.AddComponent<ContactPitch>().Configure(pitch.Value);
            Physics.SyncTransforms();
            GameObject host = pad;
            if (child)
            {
                host = new GameObject($"{name} source");
                host.transform.SetParent(pad.transform, false);
            }
            ScriptedPointerProvider script = host.AddComponent<ScriptedPointerProvider>();
            Vector2 middle = new(0.5f + x / 10f, 0.5f);
            script.Configure(new[]
            {
                new ScriptedStroke(1, 0f, 0.2f, middle),
                new ScriptedStroke(1, 0.5f, 0.2f, middle),
                new ScriptedStroke(1, 1f, 0.2f, middle),
            }, 0f, true, _camera);
            PointerChannelSource source = host.AddComponent<PointerChannelSource>();
            source.ConfigureCollider("pads", pad.GetComponent<Collider>(), _camera, script);
            return source;
        }

        private void PointerFrame(double time, params PointerChannelSource[] sources)
        {
            _hub.ManualTime = time;
            foreach (PointerChannelSource source in sources) source.Tick();
            _hub.StepManual(time);
        }

        [Test]
        public void APointerTakesThePitchOfItsPad_OnItOrAboveIt_OrTheDefault()
        {
            PointerRig(ChannelSchemas.PitchedPointerName);
            PointerChannelSource own = Pad("own", -3f, 62.5f);
            PointerChannelSource above = Pad("above", 0f, null, 48f, child: true);
            PointerChannelSource none = Pad("none", 3f, null);
            none.DefaultPitch = 55f;
            PointerFrame(1.0, own, above, none);
            Assert.That(own.Problem, Is.Null);
            Assert.That(_channel.LiveCount, Is.EqualTo(3), "a stream on each pad");
            Assert.That(PitchOf(_channel, own.StreamOf(1)), Is.EqualTo(62.5f), "a pitch on the pad");
            Assert.That(PitchOf(_channel, above.StreamOf(1)), Is.EqualTo(48f), "a pitch above the source");
            Assert.That(PitchOf(_channel, none.StreamOf(1)), Is.EqualTo(55f), "no pitch: the source's default");
            Assert.That((own.Defaulted, above.Defaulted, none.Defaulted), Is.EqualTo((0L, 0L, 1L)));
        }

        [Test]
        public void APitchChangedBetweenTwoPresses_IsTheSecondPressPitch()
        {
            PointerRig(ChannelSchemas.PitchedPointerName);
            PointerChannelSource pad = Pad("pad", 0f, 60f);
            PointerFrame(1.0, pad);
            StreamId first = pad.StreamOf(1);
            Assert.That(PitchOf(_channel, first), Is.EqualTo(60f));
            pad.GetComponent<ContactPitch>().Configure(67f);
            PointerFrame(1.1, pad);
            Assert.That(PitchOf(_channel, first), Is.EqualTo(60f), "fixed: the stream keeps the pitch it began with");
            PointerFrame(1.3, pad); // released
            PointerFrame(1.55, pad); // the second press
            StreamId second = pad.StreamOf(1);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(PitchOf(_channel, second), Is.EqualTo(67f));
            pad.GetComponent<ContactPitch>().enabled = false;
            PointerFrame(1.8, pad);
            PointerFrame(2.05, pad);
            Assert.That(PitchOf(_channel, pad.StreamOf(1)), Is.EqualTo(ContactPitch.DefaultPitch), "a disabled pitch is passed over");
            Assert.That(pad.Defaulted, Is.EqualTo(1));
        }

        [Test]
        public void OnAPlainPointerChannel_NothingIsWrittenOrCounted()
        {
            PointerRig(ChannelSchemas.PointerName);
            PointerChannelSource pad = Pad("pad", 0f, null);
            PointerFrame(1.0, pad);
            Assert.That(_channel.LiveCount, Is.EqualTo(1));
            Assert.That(_channel.Schema.HasField(ChannelSchemas.PitchedFields.Pitch), Is.False);
            Assert.That(pad.Defaulted, Is.Zero, "no pitch field, no default taken");
        }

        /// <summary>Invariant 3: 120 frames of three pads pressed in turn, streams beginning and ending, allocate nothing.</summary>
        [Test]
        public void ThePointerSourceAllocatesNothingPerStepOnAPitchedChannel()
        {
            PointerRig(ChannelSchemas.PitchedPointerName);
            PointerChannelSource[] pads = { Pad("a", -3f, 60f), Pad("b", 0f, null), Pad("c", 3f, null, 64f, child: true) };
            ((ScriptedPointerProvider)pads[0].Provider).Configure(new[] { new ScriptedStroke(1, 0f, 0.2f, new Vector2(0.2f, 0.5f)) }, 0.5f, true, _camera);
            ((ScriptedPointerProvider)pads[1].Provider).Configure(new[] { new ScriptedStroke(1, 0.1f, 0.2f, new Vector2(0.5f, 0.5f)) }, 0.5f, true, _camera);
            ((ScriptedPointerProvider)pads[2].Provider).Configure(new[] { new ScriptedStroke(1, 0.25f, 0.2f, new Vector2(0.8f, 0.5f)) }, 0.5f, true, _camera);
            double time = 1.0;
            void Step()
            {
                time += 1.0 / 60.0;
                PointerFrame(time, pads);
            }
            for (int i = 0; i < 120; i++) Step();
            long begun = _channel.Counters.Begun;
            Action window = () =>
            {
                for (int i = 0; i < 120; i++) Step();
            };
            long bytes = AllocationProbe.SteadyAllocation(window);
            Assert.That(_channel.Counters.Begun, Is.GreaterThan(begun), "streams began while measured");
            Assert.That(bytes, Is.Zero, "bytes over 120 steps of three pads");
        }

        // ------------------------------------------------------------------ touch

        [Test]
        public void ATouchTakesThePitchOfItsVolume_OnItOrAboveIt_OrTheDefault()
        {
            _rig = TouchRig.Pitched("touch");
            ControlChannel channel = _rig.Channel("touch");
            TouchSource own = _rig.Pad("own", new Vector3(-3f, 0f, 0f), "touch");
            own.gameObject.AddComponent<ContactPitch>().Configure(61f);
            GameObject group = _rig.Node("pitched group");
            group.AddComponent<ContactPitch>().Configure(43.25f);
            TouchSource above = _rig.Pad("above", new Vector3(0f, 0f, 0f), "touch", group);
            TouchSource none = _rig.Pad("none", new Vector3(3f, 0f, 0f), "touch");
            none.DefaultPitch = 70f;
            TouchActor a = _rig.Actor("a", new Vector3(-3f, 0f, 0f));
            TouchActor b = _rig.Actor("b", new Vector3(0f, 0f, 0f));
            TouchActor c = _rig.Actor("c", new Vector3(3f, 0f, 0f));
            _rig.Frame(1.0);
            Assert.That(PitchOf(channel, own.StreamOf(a)), Is.EqualTo(61f), "a pitch on the volume");
            Assert.That(PitchOf(channel, above.StreamOf(b)), Is.EqualTo(43.25f), "a pitch above it");
            Assert.That(PitchOf(channel, none.StreamOf(c)), Is.EqualTo(70f), "no pitch: the source's default");
            Assert.That((own.Defaulted, above.Defaulted, none.Defaulted), Is.EqualTo((0L, 0L, 1L)));
            Assert.That(ContactPitch.TryFind(own.Endpoint.Id, out float found), Is.True, "a consumer finds it from 'source'");
            Assert.That(found, Is.EqualTo(61f));
            Assert.That(ContactPitch.TryFind(none.Endpoint.Id, out _), Is.False);
            Assert.That(ContactPitch.TryFind(0, out _), Is.False);
        }

        [Test]
        public void APitchChangedBetweenTwoTouches_IsTheSecondTouchPitch()
        {
            _rig = TouchRig.Pitched("touch");
            ControlChannel channel = _rig.Channel("touch");
            TouchSource key = _rig.Pad("key", Vector3.zero, "touch");
            ContactPitch pitch = key.gameObject.AddComponent<ContactPitch>();
            pitch.Configure(50f);
            TouchActor actor = _rig.Actor("actor", Vector3.zero);
            _rig.Frame(1.0);
            StreamId first = key.StreamOf(actor);
            Assert.That(PitchOf(channel, first), Is.EqualTo(50f));
            pitch.Configure(52f);
            _rig.Frame(1.02);
            Assert.That(PitchOf(channel, first), Is.EqualTo(50f), "fixed: the stream keeps the pitch it began with");
            actor.transform.position = TouchRig.Outside;
            _rig.Frame(1.04);
            actor.transform.position = Vector3.zero;
            _rig.Frame(1.06);
            StreamId second = key.StreamOf(actor);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(PitchOf(channel, second), Is.EqualTo(52f));
            Assert.That(key.Defaulted, Is.Zero);
        }

        [Test]
        public void OnAPlainTouchChannel_NothingIsWrittenOrCounted()
        {
            _rig = new TouchRig("touch");
            TouchSource key = _rig.Pad("key", Vector3.zero);
            TouchActor actor = _rig.Actor("actor", Vector3.zero);
            _rig.Frame(1.0);
            Assert.That(key.StreamOf(actor).IsValid, Is.True);
            Assert.That(key.Defaulted, Is.Zero);
        }

        /// <summary>Invariant 3: 120 steps of four actors crossing five pitched volumes allocate nothing.</summary>
        [Test]
        public void TheTouchSourceAllocatesNothingPerStepOnAPitchedChannel()
        {
            _rig = TouchRig.Pitched("touch");
            ControlChannel channel = _rig.Channel("touch");
            TouchSource[] keys = new TouchSource[5];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = _rig.Pad($"key {i}", new Vector3(1.5f * i, 0f, 0f), "touch");
                if (i % 2 == 0) keys[i].gameObject.AddComponent<ContactPitch>().Configure(60 + i);
            }
            TouchActor[] actors = new TouchActor[4];
            for (int i = 0; i < actors.Length; i++)
                actors[i] = _rig.Actor($"actor {i}", TouchRig.Outside);
            double time = 0;
            void Step()
            {
                time += 1.0 / 60.0;
                for (int i = 0; i < actors.Length; i++)
                {
                    // Along the row and back, so that each actor goes in and out of the volumes.
                    float x = Mathf.PingPong((float)time * 2f + i * 1.7f, 7f) - 0.5f;
                    actors[i].transform.position = new Vector3(x, 0.2f * i - 0.3f, 0f);
                }
                // The rig's own frame keeps every end in a list; here only the sources and the hub run.
                _rig.Hub.ManualTime = time;
                foreach (TouchSource key in keys) key.Tick();
                _rig.Hub.StepManual(time);
            }
            for (int i = 0; i < 300; i++) Step();
            long begun = channel.Counters.Begun;
            Action window = () =>
            {
                for (int i = 0; i < 120; i++) Step();
            };
            long bytes = AllocationProbe.SteadyAllocation(window);
            Assert.That(channel.Counters.Begun, Is.GreaterThan(begun), "streams began while measured");
            Assert.That(bytes, Is.Zero, "bytes over 120 steps of four actors");
        }
    }
}
