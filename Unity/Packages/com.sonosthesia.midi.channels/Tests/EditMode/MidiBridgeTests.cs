using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Midi.Channels.Tests
{
    /// <summary>
    /// A hub on a manual clock, a scripted input on a manual MIDI clock that reads the same time
    /// (seconds on the hub, microseconds on the input), a note source, a note output and a
    /// recording output. Components are made on an inactive root, set up, then enabled.
    /// </summary>
    public sealed class BridgeRig : IDisposable
    {
        public readonly GameObject Root;
        public readonly ControlChannelHub Hub;
        public readonly ManualMidiClock Clock = new();
        public readonly ScriptedMidiInput Input;
        public readonly MidiInputHost InputHost;
        public readonly MidiNoteSource Source;
        public readonly RecordingMidiOutput Recording;
        public readonly MidiOutputHost OutputHost;
        public readonly MidiNoteOutput Output;
        public double Time;

        public BridgeRig(MidiNoteDecoderSettings decoding, MidiNoteEncoderSettings encoding,
            string inputChannel = "notes", string outputChannel = "notes", params ChannelDeclaration[] rows)
        {
            Root = new GameObject("Bridge rig");
            Root.SetActive(false);
            Hub = Root.AddComponent<ControlChannelHub>();
            if (rows.Length == 0) rows = new[] { new ChannelDeclaration("notes", MidiNoteSchema.Name) };
            Hub.Configure(ChannelClockMode.Manual, false, rows);
            Input = new ScriptedMidiInput("Scripted", Clock, 1 << 15);
            InputHost = Root.AddComponent<MidiInputHost>();
            InputHost.Source = Input;
            Source = new GameObject("Source").AddComponent<MidiNoteSource>();
            Source.transform.SetParent(Root.transform);
            Source.Configure(inputChannel, InputHost, decoding);
            Recording = new RecordingMidiOutput("Recording", Clock, 1 << 16);
            OutputHost = new GameObject("Output host").AddComponent<MidiOutputHost>();
            OutputHost.transform.SetParent(Root.transform);
            OutputHost.Target = Recording;
            Output = new GameObject("Output").AddComponent<MidiNoteOutput>();
            Output.transform.SetParent(Root.transform);
            Output.Configure(outputChannel, OutputHost, encoding);
            Root.SetActive(true);
        }

        public ControlChannel Channel(string name = "notes") => Hub.TryGetChannel(name, out ControlChannel channel) ? channel : null;

        /// <summary>One frame at a time in seconds: the clocks move, the source reads, the hub steps.</summary>
        public void Frame(double time)
        {
            Time = time;
            Clock.Now = MidiTime.FromSeconds(time);
            Hub.ManualTime = time;
            MidiInputComponent.AdvanceEditFrame();
            Source.Tick();
            Output.Refresh();
            Hub.StepManual(time);
        }

        /// <summary>Frames of 1/60 s up to a time.</summary>
        public void RunTo(double time)
        {
            double t = Time;
            while (t + 1.0 / 60.0 <= time + 1e-9)
            {
                t += 1.0 / 60.0;
                Frame(t);
            }
            if (t < time) Frame(time);
        }

        public void Dispose() => Object.DestroyImmediate(Root);
    }

    /// <summary>Records each end with the release velocity it carried.</summary>
    public sealed class EndListener : IChannelListener
    {
        private readonly ChannelFieldHandle _release;
        public readonly List<(StreamId id, float release, double time, StreamEndReason reason)> Ended = new();

        public EndListener(ChannelFieldHandle release) => _release = release;

        public void OnCapacityChanged(ControlChannel channel, int capacity) { }
        public void OnBegin(ControlChannel channel, int strand) { }
        public void OnFree(ControlChannel channel, int strand) { }
        public void OnStepped(ControlChannel channel) { }

        public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            StreamView view = channel.View(strand);
            Ended.Add((view.Id, view.GetFloat(_release), view.EndTime, reason));
        }
    }

    public sealed class MidiBridgeTests
    {
        private BridgeRig _rig;

        [TearDown]
        public void TearDown()
        {
            _rig?.Dispose();
            _rig = null;
        }

        private static List<TimedMidiMessage> Sequence(string text)
        {
            // Lines: "time-in-ms hex bytes".
            List<TimedMidiMessage> result = new();
            ScriptedMidiInput parser = new(capacity: 512);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                long time = (long)Math.Round(double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) * 1000.0);
                parser.AddBytes(time, parts.Skip(1).Select(p => Convert.ToByte(p, 16)).ToArray());
            }
            parser.ManualClock.Now = long.MaxValue;
            TimedMidiMessage[] buffer = new TimedMidiMessage[512];
            int count = parser.Read(buffer);
            result.AddRange(buffer.Take(count));
            return result;
        }

        private const string Keyboard = @"
0     90 3C 64 40 50
110   90 3C 30
150   E0 00 50
212   80 3C 40
250   B0 4A 7F
300   80 3C 20
350   80 40 00
";

        // ------------------------------------------------------------------ S1

        [Test]
        public void SpikeS1_APackageOutsideChannelsRegistersASchemaAndUsesItThroughThePublicInterface()
        {
            Assert.That(MidiNoteSchema.EnsureRegistered(), Is.True, MidiNoteSchema.Problem);
            Assert.That(ChannelSchemas.TryGet(MidiNoteSchema.Name, out ChannelSchema registered), Is.True);
            Assert.That(registered, Is.SameAs(MidiNoteSchema.Schema));
            Assert.That(ChannelSchemas.Register(MidiNoteSchema.Schema, out _), Is.True, "Registering the same schema again is accepted.");

            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Plain);
            Assert.That(_rig.Hub.Problems, Is.Empty);
            ControlChannel channel = _rig.Channel();
            Assert.That(channel, Is.Not.Null);
            Assert.That(channel.Schema.Fields.ToArray().Select(f => f.Name), Is.EqualTo(new[]
            {
                "pitch", "velocity", "bend", "pressure", "slide", "channel", "releaseVelocity"
            }));
            // A writer and a listener from outside the package, through the public interface alone.
            ChannelWriter writer = channel.CreateWriter(this);
            StreamId id = writer.Begin();
            writer.Set(id, channel.Schema.GetHandle("pitch"), 64.5f);
            _rig.Frame(0.1);
            Assert.That(channel.TryGetStrand(id, out int strand), Is.True);
            Assert.That(channel.View(strand).GetFloat(channel.Schema.GetHandle("pitch")), Is.EqualTo(64.5f));
            writer.Release(StreamEndReason.Released);
        }

        // ------------------------------------------------------------------ note source

        [Test]
        public void NotesBecomeStreamsWithTheirValues()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Plain);
            _rig.Input.AddAll(Sequence(Keyboard));
            ControlChannel channel = _rig.Channel();
            ChannelSchema schema = channel.Schema;
            EndListener ends = new(schema.GetHandle("releaseVelocity"));
            channel.AddListener(ends);

            _rig.RunTo(0.12);
            Assert.That(channel.LiveCount, Is.EqualTo(3), "C, E, and C again: the same key twice is two streams.");
            StreamView[] live = channel.ActiveStrands.ToArray().Select(channel.View).OrderBy(v => v.Id).ToArray();
            StreamId[] ids = live.Select(v => v.Id).ToArray();
            Assert.That(live.Select(v => v.GetFloat(schema.GetHandle("pitch"))), Is.EqualTo(new[] { 60f, 64f, 60f }));
            Assert.That(live[0].GetFloat(schema.GetHandle("velocity")), Is.EqualTo(100 / 127f).Within(1e-6));
            Assert.That(live[0].GetId(schema.GetHandle("channel")), Is.EqualTo(1));
            Assert.That(live[2].BeginTime, Is.EqualTo(0.11).Within(1e-6), "The begin is at the message's time, not the frame's.");

            _rig.RunTo(0.2);
            float bend = (0x50 * 128 - 8192) / 8191f * 2f;
            Assert.That(live.Select(v => v.GetFloat(schema.GetHandle("bend"))), Is.All.EqualTo(bend).Within(1e-5));

            _rig.RunTo(0.26);
            Assert.That(channel.LiveCount, Is.EqualTo(2));
            Assert.That(ends.Ended.Select(e => e.id), Is.EqualTo(new[] { ids[0] }), "The note-off ended the oldest C.");
            Assert.That(ends.Ended[0].release, Is.EqualTo(0x40 / 127f).Within(1e-6));
            Assert.That(ends.Ended[0].time, Is.EqualTo(0.212).Within(1e-6));
            Assert.That(ends.Ended[0].reason, Is.EqualTo(StreamEndReason.Released));
            Assert.That(live[2].GetFloat(schema.GetHandle("slide")), Is.EqualTo(1f));

            _rig.RunTo(0.4);
            Assert.That(channel.LiveCount, Is.Zero);
            Assert.That(ends.Ended.Select(e => e.id), Is.EqualTo(new[] { ids[0], ids[2], ids[1] }));
            Assert.That(_rig.Source.StreamCount, Is.Zero);
            Assert.That(channel.Counters.Begun, Is.EqualTo(3));
            channel.RemoveListener(ends);
        }

        [Test]
        public void MpeNotesKeepTheirOwnExpressionOnTheirStreams()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Mpe, MidiNoteEncoderSettings.Mpe);
            MidiPattern pattern = new MidiPattern()
                .MpeNote(0.0f, 0.5f, 1, 60, 0.8f, bendTo: 12f, pressurePeak: 1f)
                .MpeNote(0.1f, 0.5f, 2, 67, 0.6f, bendTo: -5f, pressurePeak: 0.5f);
            foreach (MidiPatternStep step in pattern.ToList())
                _rig.Input.AddBytes(MidiTime.FromSeconds(step.time), step.bytes);
            ControlChannel channel = _rig.Channel();
            ChannelFieldHandle bend = channel.Schema.GetHandle("bend");
            ChannelFieldHandle pitch = channel.Schema.GetHandle("pitch");
            ChannelFieldHandle midiChannel = channel.Schema.GetHandle("channel");

            _rig.RunTo(0.47);
            StreamView[] live = channel.ActiveStrands.ToArray().Select(channel.View).OrderBy(v => v.Id).ToArray();
            Assert.That(live.Length, Is.EqualTo(2));
            Assert.That(live.Select(v => v.GetId(midiChannel)), Is.EqualTo(new[] { 2, 3 }));
            Assert.That(live[0].GetFloat(pitch), Is.EqualTo(60f));
            Assert.That(live[0].GetFloat(bend), Is.EqualTo(12f).Within(0.01f));
            Assert.That(live[1].GetFloat(bend), Is.GreaterThan(-5f).And.LessThan(-3f), "Gliding down, its own.");
        }

        [Test]
        public void AnInterruptionEndsTheStreams()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Plain);
            _rig.Input.Add(0, MidiMessage.NoteOn(0, 60, 100));
            _rig.Input.Add(0, MidiMessage.NoteOn(0, 62, 100));
            _rig.RunTo(0.05);
            ControlChannel channel = _rig.Channel();
            Assert.That(channel.LiveCount, Is.EqualTo(2));
            _rig.Input.Interrupt();
            _rig.RunTo(0.1);
            Assert.That(channel.LiveCount, Is.Zero);
            Assert.That(channel.ActiveStrands.Length, Is.Zero, "No tail: the strands are free.");
            Assert.That(channel.Counters.Ended, Is.EqualTo(2));
        }

        [Test]
        public void DisablingTheSourceEndsItsStreams()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Plain);
            _rig.Input.Add(0, MidiMessage.NoteOn(0, 60, 100));
            _rig.RunTo(0.05);
            _rig.Source.enabled = false;
            _rig.RunTo(0.1);
            Assert.That(_rig.Channel().LiveCount, Is.Zero);
        }

        // ------------------------------------------------------------------ note output

        [Test]
        public void StreamsBecomeMpeNotesEachOnItsMemberChannel()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Mpe, inputChannel: "unused");
            ControlChannel channel = _rig.Channel();
            ChannelSchema schema = channel.Schema;
            ChannelWriter writer = channel.CreateWriter(this);
            StreamId a = writer.Begin();
            writer.Set(a, schema.GetHandle("pitch"), 60f);
            writer.Set(a, schema.GetHandle("velocity"), 1f);
            StreamId b = writer.Begin();
            writer.Set(b, schema.GetHandle("pitch"), 64.5f);
            writer.Set(b, schema.GetHandle("velocity"), 0.5f);
            _rig.Frame(0.1);

            List<MidiMessage> ons = _rig.Recording.OfKind(MidiMessageKind.NoteOn);
            Assert.That(ons.Select(m => m.Key), Is.EquivalentTo(new[] { 60, 65 }));
            Assert.That(ons.Select(m => m.Channel).Distinct().Count(), Is.EqualTo(2), "A member channel each.");
            Assert.That(ons.Select(m => m.Channel), Is.All.InRange(1, 15));
            Assert.That(_rig.Recording.OfKind(MidiMessageKind.ControlChange).Any(m => m.Controller == 6 && m.Value == 15), Is.True,
                "The MPE configuration message came first.");

            // The pitch glides: the key stays, the bend follows.
            int count = _rig.Recording.Count;
            writer.Set(a, schema.GetHandle("pitch"), 62f);
            writer.Set(a, schema.GetHandle("pressure"), 0.5f);
            _rig.Frame(0.2);
            MidiMessage[] changes = _rig.Recording.Messages.ToArray().Skip(count).Select(m => m.Message).ToArray();
            Assert.That(changes.Select(m => m.Kind), Is.EquivalentTo(new[] { MidiMessageKind.PitchBend, MidiMessageKind.ChannelPressure }));
            Assert.That(MidiValues.BendToUnit(changes.First(m => m.Kind == MidiMessageKind.PitchBend).PitchBend) * 48f, Is.EqualTo(2f).Within(0.01f));

            writer.Set(a, schema.GetHandle("releaseVelocity"), 1f);
            writer.End(a);
            _rig.Frame(0.3);
            MidiMessage off = _rig.Recording.OfKind(MidiMessageKind.NoteOff).Single();
            Assert.That(off.Key, Is.EqualTo(60));
            Assert.That(off.Velocity, Is.EqualTo(127));
            writer.Release(StreamEndReason.Released);
        }

        [Test]
        public void AChannelWithoutVelocityPlaysAtTheDefault()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Plain, "unused", "pad",
                new ChannelDeclaration("pad", ChannelSchemas.EmptyName, "pitch, pressure"));
            ControlChannel channel = _rig.Channel("pad");
            ChannelWriter writer = channel.CreateWriter(this);
            StreamId id = writer.Begin();
            writer.Set(id, channel.Schema.GetHandle("pitch"), 50f);
            _rig.Frame(0.1);
            Assert.That(_rig.Output.Problem, Is.Null);
            MidiMessage on = _rig.Recording.OfKind(MidiMessageKind.NoteOn).Single();
            Assert.That(on.Key, Is.EqualTo(50));
            Assert.That(on.Velocity, Is.EqualTo(MidiValues.UnitToSevenBit(_rig.Output.DefaultVelocity)));
            writer.Release(StreamEndReason.Released);
        }

        [Test]
        public void AChannelWithoutPitchIsAProblem()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Plain, "unused", "level",
                new ChannelDeclaration("level", ChannelSchemas.EmptyName, "level"));
            ControlChannel channel = _rig.Channel("level");
            ChannelWriter writer = channel.CreateWriter(this);
            writer.Begin();
            _rig.Frame(0.1);
            Assert.That(_rig.Output.Problem, Does.Contain("pitch"));
            Assert.That(_rig.Recording.Count, Is.Zero);
            writer.Release(StreamEndReason.Released);
        }

        [Test]
        public void DisablingTheOutputEndsItsNotes()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Plain, MidiNoteEncoderSettings.Mpe);
            _rig.Input.Add(0, MidiMessage.NoteOn(0, 60, 100));
            _rig.Input.Add(0, MidiMessage.NoteOn(0, 64, 100));
            _rig.RunTo(0.05);
            Assert.That(_rig.Recording.Sounding, Is.EqualTo(2));
            _rig.Output.enabled = false;
            Assert.That(_rig.Recording.Sounding, Is.Zero);
        }

        // ------------------------------------------------------------------ through

        [Test]
        public void NotesThroughAChannelComeOutAsTheyWentIn()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Mpe, MidiNoteEncoderSettings.Mpe);
            MidiPattern pattern = new MidiPattern()
                .MpeNote(0.00f, 0.4f, 1, 48, 0.9f, bendTo: 7f)
                .MpeNote(0.05f, 0.3f, 2, 55, 0.7f, bendTo: -2f)
                .MpeNote(0.10f, 0.5f, 3, 62, 0.5f, bendTo: 0.5f);
            foreach (MidiPatternStep step in pattern.ToList())
                _rig.Input.AddBytes(MidiTime.FromSeconds(step.time), step.bytes);

            MidiNoteDecoder decoded = new(MidiNoteDecoderSettings.Mpe);

            _rig.RunTo(0.3);
            foreach (TimedMidiMessage message in _rig.Recording.Messages.ToArray())
                decoded.Process(message, null);
            MidiNote[] heard = decoded.Notes.ToArray();
            MidiNote[] played = _rig.Source.Decoder.Notes.ToArray();
            Assert.That(heard.Length, Is.EqualTo(3));
            for (int i = 0; i < 3; i++)
            {
                Assert.That(heard[i].Key, Is.EqualTo(played[i].Key));
                Assert.That(heard[i].Pitch, Is.EqualTo(played[i].Pitch).Within(0.01f), $"note {i}");
                Assert.That(heard[i].Pressure, Is.EqualTo(played[i].Pressure).Within(1f / 127f));
                Assert.That(heard[i].Slide, Is.EqualTo(played[i].Slide).Within(1f / 127f));
                Assert.That(heard[i].Velocity, Is.EqualTo(played[i].Velocity).Within(1f / 127f));
            }
            _rig.RunTo(1.0);
            Assert.That(_rig.Recording.Sounding, Is.Zero);
        }

        [Test]
        public void TheBridgeAllocatesNothingInSteadyState()
        {
            _rig = new BridgeRig(MidiNoteDecoderSettings.Mpe, MidiNoteEncoderSettings.Mpe);
            // Four seconds of MPE notes, four at a time, every 0.25 s.
            MidiPattern pattern = new();
            for (int n = 0; n < 16; n++)
                pattern.MpeNote(n * 0.25f, 0.9f, 1 + n % 8, 48 + (n * 5) % 24, 0.8f, bendTo: (n % 5) - 2f);
            foreach (MidiPatternStep step in pattern.ToList())
                _rig.Input.AddBytes(MidiTime.FromSeconds(step.time), step.bytes);
            _rig.RunTo(1.0); // warm up: the tables have grown

            double t = _rig.Time;
            int frames = 0;
            Action window = () =>
            {
                for (int i = 0; i < 30; i++)
                {
                    t += 1.0 / 60.0;
                    _rig.Frame(t);
                    frames++;
                }
            };
            long bytes = AllocatedBytes(window);
            Assert.That(bytes, Is.Zero, $"over {frames} frames");
            Assert.That(_rig.Channel().LiveCount, Is.GreaterThan(0));
        }

        private static long AllocatedBytes(Action window)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < 3 && smallest > 0; attempt++)
            {
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                window();
                smallest = Math.Min(smallest, recorder.CurrentValue - start);
            }
            return smallest;
        }
    }
}
