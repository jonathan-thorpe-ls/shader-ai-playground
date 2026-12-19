using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Tests;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// What the tests of this package share: a hub on a manual clock with a contact channel and a
    /// gesture channel, a gesture map between them, contacts written by the test with values of
    /// known answer, and the gesture streams read back.
    /// </summary>
    public abstract class GestureFixture : OperationFixture
    {
        protected const string Contacts = "contacts";
        protected const string Gestures = "gestures";

        private readonly List<Object> _assets = new();
        private readonly List<GameObject> _objects = new();
        protected GestureMap Map;
        protected ChannelWriter Contact;
        protected double Now;

        [SetUp]
        public void SetUpGesture()
        {
            Assert.That(GestureSchema.EnsureRegistered(), Is.True, GestureSchema.Problem);
            Now = 0;
        }

        [TearDown]
        public void TearDownGesture()
        {
            foreach (Object asset in _assets) if (asset != null) Object.DestroyImmediate(asset);
            foreach (GameObject made in _objects) if (made != null) Object.DestroyImmediate(made);
            _assets.Clear();
            _objects.Clear();
            Map = null;
        }

        protected T Keep<T>(T asset) where T : Object
        {
            _assets.Add(asset);
            return asset;
        }

        protected GameObject Made(string name)
        {
            GameObject made = new(name);
            _objects.Add(made);
            return made;
        }

        /// <summary>A hub with the contact channel (of a schema), a gesture channel and a map with the mapping.</summary>
        protected void Build(string schema, GestureMapping mapping, int maximum = 16, ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse,
            float gestureTail = 0f, float defaultPitch = GestureSchema.DefaultPitch)
        {
            MakeHub(Row(Contacts, "", 8, maximum, schema: schema),
                Row(Gestures, "", 8, maximum, whenFull, gestureTail, schema: GestureSchema.Name));
            Map = Add<GestureMap>("map");
            Map.Configure(Contacts, Gestures, mapping, defaultPitch);
            Enable(Map);
            Contact = Writer(Contacts);
            Hub.ManualTime = Now + Frame;
        }

        protected ChannelFieldHandle In(string field) => Channel(Contacts).Schema.GetHandle(field);

        /// <summary>Begins a contact with float fields set by name (vectors by "name.x" are not accepted here).</summary>
        protected StreamId BeginContact(params (string field, float value)[] values)
        {
            StreamId id = Contact.Begin();
            Set(id, values);
            return id;
        }

        protected void Set(StreamId id, params (string field, float value)[] values)
        {
            foreach (var (field, value) in values)
            {
                ChannelFieldHandle handle = In(field);
                Assert.That(handle.IsValid, Is.True, $"no field '{field}'");
                Contact.Set(id, handle, value);
            }
        }

        /// <summary>
        /// One frame: the hub steps at the next frame's time, then its clock moves on to the frame
        /// after, so that what the test writes next is stamped with the time of the frame it is
        /// written in, as a source's writes are in Unity.
        /// </summary>
        protected void NextFrame()
        {
            Step(Now += Frame);
            Hub.ManualTime = Now + Frame;
        }

        /// <summary>Moves the clock (for a test that starts later); the next frame steps at <paramref name="time"/> + one frame.</summary>
        protected void StartAt(double time)
        {
            Now = time;
            Hub.ManualTime = Now + Frame;
        }

        /// <summary>The gesture stream whose parent is a contact stream.</summary>
        protected StreamView GestureOf(StreamId contact)
        {
            ControlChannel gestures = Channel(Gestures);
            ReadOnlySpan<int> active = gestures.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                StreamView view = gestures.View(active[i]);
                if (view.Parent == contact) return view;
            }
            Assert.Fail($"no gesture for contact {contact}");
            return default;
        }

        protected float Read(in StreamView view, GestureField field)
        {
            ChannelFieldHandle[] handles = new ChannelFieldHandle[GestureSchema.FieldCount];
            int[] components = new int[GestureSchema.FieldCount];
            GestureSchema.Resolve(view.Channel.Schema, handles, components);
            return GestureSchema.Read(view, handles[(int)field], components[(int)field], field);
        }

        /// <summary>A strike of known values, then one frame: its gesture.</summary>
        protected StreamView Strike(params (string field, float value)[] values)
        {
            StreamId id = BeginContact(values);
            NextFrame();
            return GestureOf(id);
        }
    }
}
