using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// What the tests of the operations share (plan M2 to M5): a hub on a manual clock, operations
    /// and sequencers configured before they are enabled, frames stepped as Unity runs them
    /// (sources, then the hub), a writer of the test's own, and the events of a channel gathered
    /// over the frames.
    /// </summary>
    public abstract class OperationFixture
    {
        protected const double Frame = 1.0 / 60.0;

        private readonly List<GameObject> _made = new();
        private readonly List<ChannelSequencer> _sequencers = new();
        private readonly Dictionary<string, List<StrandEvent>> _events = new();
        protected ControlChannelHub Hub;

        [SetUp]
        public void SetUpFixture()
        {
            _sequencers.Clear();
            _events.Clear();
        }

        [TearDown]
        public void TearDownFixture()
        {
            foreach (GameObject made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            _sequencers.Clear();
            _events.Clear();
            Hub = null;
        }

        protected static ChannelDeclaration Row(string name, string addedFields, int initial = 16, int maximum = 1024,
            ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, float tail = 0f, string schema = ChannelSchemas.EmptyName) =>
            new(name, schema, addedFields, initial, maximum, whenFull, "", tail);

        protected ControlChannelHub MakeHub(params ChannelDeclaration[] rows)
        {
            GameObject root = new("hub");
            _made.Add(root);
            Hub = root.AddComponent<ControlChannelHub>();
            Hub.Configure(ChannelClockMode.Manual, false, rows);
            return Hub;
        }

        /// <summary>A component on an inactive child of the hub: configure it, then <see cref="Enable"/>.</summary>
        protected T Add<T>(string name) where T : Component
        {
            GameObject made = new(name);
            made.SetActive(false);
            made.transform.SetParent(Hub.transform, false);
            return made.AddComponent<T>();
        }

        protected static T Enable<T>(T component) where T : Component
        {
            component.gameObject.SetActive(true);
            return component;
        }

        protected ChannelSequencer Sequencer(string channel, float loop, params SequencerStep[] steps)
        {
            ChannelSequencer sequencer = Add<ChannelSequencer>("sequencer " + channel);
            sequencer.Configure(channel, steps, loop);
            Enable(sequencer); // plays on enable
            _sequencers.Add(sequencer);
            return sequencer;
        }

        /// <summary>A writer owned by the test, for inputs whose values change over time.</summary>
        protected ChannelWriter Writer(string channel) => Channel(channel).CreateWriter(this);

        /// <summary>One frame: the sequencers tick, then the hub steps. Every channel's events are gathered.</summary>
        protected void Step(double time)
        {
            Hub.ManualTime = time;
            foreach (ChannelSequencer sequencer in _sequencers)
                if (sequencer != null && sequencer.isActiveAndEnabled)
                    sequencer.Tick();
            Hub.StepManual(time);
            for (int i = 0; i < Hub.ChannelCount; i++)
            {
                ControlChannel channel = Hub.GetChannel(i);
                if (!_events.TryGetValue(channel.Name, out List<StrandEvent> list))
                    _events[channel.Name] = list = new List<StrandEvent>();
                list.AddRange(channel.Begun.ToArray());
                list.AddRange(channel.Ended.ToArray());
            }
        }

        /// <summary>A frame with no event gathered: for the allocation tests.</summary>
        protected void StepQuiet(double time)
        {
            Hub.ManualTime = time;
            for (int i = 0; i < _sequencers.Count; i++)
                if (_sequencers[i] != null && _sequencers[i].isActiveAndEnabled)
                    _sequencers[i].Tick();
            Hub.StepManual(time);
        }

        /// <summary>The managed bytes of <paramref name="frames"/> quiet frames after <paramref name="warmUp"/>, from <paramref name="time"/>.</summary>
        protected long SteadyBytes(ref double time, int warmUp = 300, int frames = 100)
        {
            for (int frame = 0; frame < warmUp; frame++)
                StepQuiet(time += Frame);
            double start = time;
            double at = start;
            Action window = () =>
            {
                for (int frame = 0; frame < frames; frame++)
                    StepQuiet(at += Frame);
            };
            long bytes = AllocationProbe.SteadyAllocation(window);
            time = at;
            return bytes;
        }

        /// <summary>Steps from <paramref name="start"/> by <paramref name="delta"/> until <paramref name="end"/> (included).</summary>
        protected void Run(double start, double end, double delta)
        {
            int frames = (int)Math.Round((end - start) / delta);
            for (int frame = 0; frame <= frames; frame++)
                Step(start + frame * delta);
        }

        /// <summary>The begins and ends of a channel so far, in time order.</summary>
        protected List<StrandEvent> Events(string channel) =>
            _events.TryGetValue(channel, out List<StrandEvent> list)
                ? list.OrderBy(e => e.Time).ThenBy(e => e.Reason == StreamEndReason.None ? 0 : 1).ToList()
                : new List<StrandEvent>();

        protected ControlChannel Channel(string name)
        {
            Assert.That(Hub.TryGetChannel(name, out ControlChannel channel), Is.True, name);
            return channel;
        }

        protected static StreamView Only(ControlChannel channel)
        {
            Assert.That(channel.InUse, Is.EqualTo(1), channel.ToString());
            return channel.View(channel.ActiveStrands[0]);
        }

        protected static float Get(StreamView stream, string field) =>
            stream.GetFloat(stream.Channel.Schema.GetHandle(field));

        protected static Vector2 Get2(StreamView stream, string field) =>
            stream.GetVector2(stream.Channel.Schema.GetHandle(field));

        protected static Color GetColour(StreamView stream, string field) =>
            stream.GetColor(stream.Channel.Schema.GetHandle(field));

        protected static void AssertSameTimes(List<StrandEvent> expected, List<StrandEvent> actual, double tolerance = 1e-9)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Count), "event count");
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.That(actual[i].Time, Is.EqualTo(expected[i].Time).Within(tolerance), $"event {i} time");
                Assert.That(actual[i].Reason, Is.EqualTo(expected[i].Reason), $"event {i} reason");
            }
        }
    }
}
