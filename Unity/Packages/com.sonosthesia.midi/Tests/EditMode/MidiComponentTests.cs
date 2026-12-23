using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Midi.Tests
{
    public sealed class MidiComponentTests
    {
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private T Make<T>(string name = null, Transform parent = null) where T : Component
        {
            GameObject go = new(name ?? typeof(T).Name);
            if (parent != null) go.transform.SetParent(parent);
            _made.Add(go);
            return go.AddComponent<T>();
        }

        [Test]
        public void EveryReaderOfAFrameSeesTheSameMessages()
        {
            MidiInputHost host = Make<MidiInputHost>();
            ScriptedMidiInput source = new();
            host.Source = source;
            source.Add(0, MidiMessage.NoteOn(0, 60, 100));
            source.Add(0, MidiMessage.NoteOn(0, 61, 100));

            MidiInputComponent.AdvanceEditFrame();
            Assert.That(host.Messages.Length, Is.EqualTo(2));
            Assert.That(host.Messages.Length, Is.EqualTo(2), "A second reader in the same frame.");
            MidiInputComponent.AdvanceEditFrame();
            Assert.That(host.Messages.Length, Is.Zero, "The next frame has what arrived since.");
        }

        [Test]
        public void AFrameGrowsToHoldABurst()
        {
            MidiInputHost host = Make<MidiInputHost>();
            ScriptedMidiInput source = new(capacity: 5000);
            host.Source = source;
            for (int i = 0; i < 3000; i++) source.Add(0, MidiMessage.ControlChange(0, 1, i & 0x7F));
            MidiInputComponent.AdvanceEditFrame();
            Assert.That(host.Messages.Length, Is.EqualTo(3000));
            Assert.That(host.Grown, Is.EqualTo(2));
            Assert.That(host.Overflowed, Is.Zero);
        }

        [Test]
        public void AComponentFindsItsInputAbove()
        {
            MidiInputHost host = Make<MidiInputHost>();
            Transform child = new GameObject("Child").transform;
            child.SetParent(host.transform);
            Assert.That(MidiInputComponent.Find(child, null), Is.SameAs(host));
            MidiInputHost other = Make<MidiInputHost>("Other");
            Assert.That(MidiInputComponent.Find(child, other), Is.SameAs(other), "A reference wins.");
            Assert.That(MidiInputComponent.Find(other.transform.parent, null), Is.Null);
        }

        [Test]
        public void APatternPlaysAtItsTimesAndLoops()
        {
            MidiPatternInput pattern = Make<MidiPatternInput>();
            ManualMidiClock clock = new(1_000_000);
            pattern.UseClock(clock);
            pattern.Configure("Test", new MidiPattern().Note(0.1f, 0.2f, 0, 60).Note(0.5f, 0.1f, 0, 62).ToList(), loop: 1f, play: false);
            pattern.Play();
            long interruptions = pattern.Interruptions;

            MidiInputComponent.AdvanceEditFrame();
            Assert.That(pattern.Messages.Length, Is.Zero);
            clock.Advance(0.35);
            MidiInputComponent.AdvanceEditFrame();
            Assert.That(pattern.Messages.ToArray().Select(m => (m.Time, m.Message.Kind)), Is.EqualTo(new[]
            {
                (1_100_000L, MidiMessageKind.NoteOn), (1_300_000L, MidiMessageKind.NoteOff)
            }));
            clock.Advance(1.0);
            MidiInputComponent.AdvanceEditFrame();
            Assert.That(pattern.Messages.ToArray().Select(m => m.Time), Is.EqualTo(new long[] { 1_500_000, 1_600_000, 2_100_000, 2_300_000 }),
                "The second loop starts one second after the first, at exact times.");
            Assert.That(pattern.Loops, Is.EqualTo(1));
            Assert.That(pattern.Interruptions, Is.EqualTo(interruptions));

            pattern.Stop();
            MidiInputComponent.AdvanceEditFrame();
            Assert.That(pattern.Interruptions, Is.EqualTo(interruptions + 1), "Stopping is an interruption.");
        }

        [Test]
        public void ASwitchUsesTheFirstInputAvailable()
        {
            MidiInputHost preferred = Make<MidiInputHost>("Port");
            MidiInputHost fallback = Make<MidiInputHost>("Pattern");
            MidiInputSwitch inputSwitch = Make<MidiInputSwitch>();
            inputSwitch.Configure(preferred, fallback);
            ScriptedMidiInput fallbackSource = new();
            fallback.Source = fallbackSource;
            fallbackSource.Add(0, MidiMessage.NoteOn(0, 60, 1));

            MidiInputComponent.AdvanceEditFrame();
            Assert.That(inputSwitch.Messages.Length, Is.EqualTo(1));
            Assert.That(inputSwitch.Chosen, Is.SameAs(fallback));
            long interruptions = inputSwitch.Interruptions;

            ScriptedMidiInput preferredSource = new();
            preferred.Source = preferredSource;
            preferredSource.Add(0, MidiMessage.NoteOn(0, 70, 1));
            fallbackSource.Add(0, MidiMessage.NoteOn(0, 61, 1));
            MidiInputComponent.AdvanceEditFrame();
            Assert.That(inputSwitch.Chosen, Is.SameAs(preferred));
            Assert.That(inputSwitch.Messages.ToArray().Select(m => m.Message.Key), Is.EqualTo(new[] { 70 }));
            Assert.That(inputSwitch.Interruptions, Is.EqualTo(interruptions + 1), "A change of input is an interruption.");
            Assert.That(fallbackSource.Pending, Is.Zero, "The input not chosen was read too, so it holds nothing old.");
        }

        [Test]
        public void AMonitorKeepsTheLastMessagesAndPassesThemOn()
        {
            MidiOutputMonitor monitor = Make<MidiOutputMonitor>();
            MidiOutputHost next = Make<MidiOutputHost>();
            RecordingMidiOutput recording = new();
            next.Target = recording;
            monitor.Configure(next);
            for (int i = 0; i < 100; i++)
                monitor.Send(new TimedMidiMessage(i, MidiMessage.NoteOn(0, i, 100)));
            Assert.That(monitor.Total, Is.EqualTo(100));
            Assert.That(monitor.RecentCount, Is.EqualTo(MidiOutputMonitor.RecentCapacity));
            Assert.That(monitor.Recent(0).Time, Is.EqualTo(100 - MidiOutputMonitor.RecentCapacity));
            Assert.That(monitor.Recent(MidiOutputMonitor.RecentCapacity - 1).Time, Is.EqualTo(99));
            Assert.That(recording.Count, Is.EqualTo(100));
            Assert.That(monitor.Sounding, Is.EqualTo(100));
            monitor.Silence();
            Assert.That(monitor.Sounding, Is.Zero);
            Assert.That(recording.Sounding, Is.Zero, "Silence is passed on.");
        }

        [Test]
        public void GatheringAllocatesNothing()
        {
            MidiInputHost host = Make<MidiInputHost>();
            ScriptedMidiInput source = new(capacity: 1 << 16);
            host.Source = source;
            for (int i = 0; i < 20_000; i++) source.Add(i, MidiMessage.ControlChange(0, 1, i & 0x7F));
            source.ManualClock.Now = 0;
            MidiInputComponent.AdvanceEditFrame();
            _ = host.Messages;
            int sum = 0;
            Action frames = () =>
            {
                for (int f = 0; f < 100; f++)
                {
                    source.ManualClock.Now += 20;
                    MidiInputComponent.AdvanceEditFrame();
                    sum += host.Messages.Length;
                }
            };
            Assert.That(AllocationProbe.SteadyAllocation(frames), Is.Zero);
            Assert.That(sum, Is.GreaterThan(0));
        }
    }
}
