using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Midi.Ports.Tests
{
    /// <summary>
    /// The port components against <see cref="ScriptedPortLibrary"/> (plan §5.5): no test opens a
    /// real port or needs a device. Each test sets the library and restores the one before.
    /// </summary>
    public sealed class MidiPortTests
    {
        private ScriptedPortLibrary _library;
        private GameObject _root;
        private readonly ManualMidiClock _clock = new();

        [SetUp]
        public void SetUp()
        {
            _library = new ScriptedPortLibrary();
            MidiPorts.Library = _library;
            _root = new GameObject("Ports");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            // Back to RtMidi's library, made again at its next use.
            MidiPorts.Library = null;
        }


        private MidiPortInput Input(string port)
        {
            MidiPortInput input = _root.AddComponent<MidiPortInput>();
            input.Configure(port, inEditMode: true);
            input.UseClock(_clock);
            return input;
        }

        private MidiPortOutput Output(string port)
        {
            MidiPortOutput output = _root.AddComponent<MidiPortOutput>();
            output.Configure(port, inEditMode: true);
            output.UseClock(_clock);
            return output;
        }

        private static TimedMidiMessage[] Frame(MidiInputComponent input)
        {
            MidiInputComponent.AdvanceEditFrame();
            return input.Messages.ToArray();
        }

        [Test]
        public void AnInputOpensItsPortAndGivesItsMessagesStamped()
        {
            _library.AddInput("Keys");
            _library.AddInput("Pads");
            MidiPortInput input = Input("Pads");
            Assert.That(Frame(input), Is.Empty);
            Assert.That(input.OpenPort, Is.EqualTo("Pads"));
            Assert.That(input.IsAvailable, Is.True);

            _clock.Now = 1000;
            Assert.That(_library.Play("Pads", 0x90, 60, 100), Is.True);
            _clock.Now = 2000;
            _library.Play("Pads", 62, 90); // running status
            _library.Play("Pads", 0xB0, 74, 64);
            TimedMidiMessage[] frame = Frame(input);
            Assert.That(frame.Select(m => m.Message), Is.EqualTo(new[]
            {
                MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOn(0, 62, 90), MidiMessage.ControlChange(0, 74, 64),
            }));
            Assert.That(frame.Select(m => m.Time), Is.EqualTo(new long[] { 1000, 2000, 2000 }));
            Assert.That(Frame(input), Is.Empty, "What a frame gave, the next does not.");
        }

        [Test]
        public void TheFirstPortIsTakenForAStarAndNoneForNothing()
        {
            MidiPortInput star = Input(MidiPorts.FirstPort);
            Frame(star);
            Assert.That(star.OpenPort, Is.Null);
            Assert.That(star.Problem, Is.EqualTo("No input port."));
            _library.AddInput("Keys");
            Frame(star);
            Assert.That(star.OpenPort, Is.EqualTo("Keys"), "A port that appears is seen by its count.");

            MidiPortInput none = Input("");
            Frame(none);
            Assert.That(none.OpenPort, Is.Null);
            Assert.That(none.IsAvailable, Is.False);
            Assert.That(none.Problem, Is.Null);
        }

        [Test]
        public void APortThatGoesAwayInterruptsTheInputAndIsOpenedAgainWhenItComesBack()
        {
            _library.AddInput("Keys");
            MidiPortInput input = Input("Keys");
            Frame(input);
            long before = input.Interruptions;
            _library.RemoveInput("Keys");
            Frame(input);
            Assert.That(input.OpenPort, Is.Null);
            Assert.That(input.Interruptions, Is.EqualTo(before + 1));
            Assert.That(input.Problem, Does.Contain("went away"));
            Assert.That(_library.IsInputOpen("Keys"), Is.False, "The component let the port go.");

            _library.AddInput("Keys");
            Frame(input);
            Assert.That(input.OpenPort, Is.EqualTo("Keys"));
            Assert.That(input.Opened, Is.EqualTo(2));
            _library.Play("Keys", 0x90, 60, 1);
            Assert.That(Frame(input).Length, Is.EqualTo(1));
        }

        [Test]
        public void APortHeldByAnotherCannotBeOpenedAndTheProblemSaysSo()
        {
            _library.AddInput("Keys");
            MidiPortInput first = Input("Keys");
            MidiPortInput second = Input("Keys");
            Frame(first);
            Frame(second);
            Assert.That(first.OpenPort, Is.EqualTo("Keys"));
            Assert.That(second.OpenPort, Is.Null);
            Assert.That(second.Problem, Does.Contain("in use"));
        }

        [Test]
        public void TheInputOpensInPlayModeOnlyUnlessAskedTo()
        {
            _library.AddInput("Keys");
            MidiPortInput input = _root.AddComponent<MidiPortInput>();
            input.Configure("Keys");
            Frame(input);
            Assert.That(input.OpenPort, Is.Null);
            Assert.That(input.Problem, Does.Contain("Play Mode"));
            Assert.That(_library.InputsOpened, Is.Zero);
        }

        [Test]
        public void DisablingClosesThePort()
        {
            _library.AddInput("Keys");
            MidiPortInput input = Input("Keys");
            Frame(input);
            input.enabled = false;
            Assert.That(_library.IsInputOpen("Keys"), Is.False);
            input.enabled = true;
            Frame(input);
            Assert.That(_library.IsInputOpen("Keys"), Is.True);
        }

        [Test]
        public void AFullRingDropsTheNewestAndCountsThem()
        {
            _library.AddInput("Keys");
            MidiPortInput input = _root.AddComponent<MidiPortInput>();
            input.Configure("Keys", inEditMode: true, capacity: 64);
            Frame(input);
            for (int i = 0; i < 100; i++) _library.Play("Keys", 0x90, (byte)(i % 128), 1);
            TimedMidiMessage[] frame = Frame(input);
            Assert.That(frame.Length, Is.EqualTo(64));
            Assert.That(frame.Last().Message.Key, Is.EqualTo(63));
            Assert.That(input.Dropped, Is.EqualTo(36));
        }

        private sealed class CountingReceiver : IMidiReceiver
        {
            public int Count;
            public int ThreadId;
            public void Receive(in TimedMidiMessage message)
            {
                Count++;
                ThreadId = Thread.CurrentThread.ManagedThreadId;
            }
        }

        [Test]
        public void ReceiversHearEachMessageOnTheLibrarysThread()
        {
            _library.AddInput("Keys");
            MidiPortInput input = Input("Keys");
            Frame(input);
            CountingReceiver receiver = new();
            input.AddReceiver(receiver);
            Thread thread = new(() =>
            {
                _library.Play("Keys", 0x90, 60, 100);
                _library.Play("Keys", 0x80, 60, 0);
            });
            thread.Start();
            thread.Join();
            Assert.That(receiver.Count, Is.EqualTo(2));
            Assert.That(receiver.ThreadId, Is.EqualTo(thread.ManagedThreadId));
            Assert.That(Frame(input).Length, Is.EqualTo(2), "The frame has them too.");
            input.RemoveReceiver(receiver);
            _library.Play("Keys", 0x90, 60, 100);
            Assert.That(receiver.Count, Is.EqualTo(2));
        }

        [Test]
        public void AnOutputSendsBytesAndEndsItsSoundingNotes()
        {
            _library.AddOutput("Synth");
            MidiPortOutput output = Output("Synth");
            output.Poll();
            Assert.That(output.OpenPort, Is.EqualTo("Synth"));
            output.SendNow(MidiMessage.NoteOn(1, 60, 100));
            output.SendNow(MidiMessage.NoteOn(1, 64, 100));
            output.SendNow(MidiMessage.PitchBendMessage(1, 8192 + 100));
            output.SendNow(MidiMessage.NoteOff(1, 60, 0));
            Assert.That(_library.Sent("Synth").Select(b => BitConverter.ToString(b)), Is.EqualTo(new[]
            {
                "91-3C-64", "91-40-64", "E1-64-40", "81-3C-00",
            }), "Never running status.");
            Assert.That(output.Sounding, Is.EqualTo(1));
            output.Silence();
            Assert.That(BitConverter.ToString(_library.Sent("Synth").Last()), Is.EqualTo("81-40-00"));
            Assert.That(output.Sounding, Is.Zero);

            output.SendNow(MidiMessage.NoteOn(0, 50, 100));
            output.enabled = false;
            Assert.That(BitConverter.ToString(_library.Sent("Synth").Last()), Is.EqualTo("80-32-00"), "Disabling ends its notes.");
            Assert.That(_library.IsOutputOpen("Synth"), Is.False);
        }

        [Test]
        public void AnOutputWithoutAPortCountsWhatItCouldNotSend()
        {
            MidiPortOutput output = Output("Synth");
            output.SendNow(MidiMessage.NoteOn(0, 60, 100));
            Assert.That(output.Unsent, Is.EqualTo(1));
            Assert.That(output.Problem, Is.EqualTo("No output port."));
            _library.AddOutput("Synth");
            output.SendNow(MidiMessage.NoteOn(0, 60, 100));
            Assert.That(output.Sent, Is.EqualTo(1), "The port appeared: its count changed.");
            _library.RemoveOutput("Synth");
            output.Poll();
            Assert.That(output.OpenPort, Is.Null);
            Assert.That(output.Sounding, Is.Zero, "The notes of a lost port are forgotten.");
        }

        [Test]
        public void ReadingAndSendingAllocateNothing()
        {
            _library.AddInput("Keys");
            _library.AddOutput("Synth");
            MidiPortInput input = Input("Keys");
            MidiPortOutput output = Output("Synth");
            Frame(input);
            output.Poll();
            byte[] on = { 0x90, 60, 100 }, off = { 0x80, 60, 0 }, bend = { 0xE0, 0, 64 };
            void Window()
            {
                for (int frame = 0; frame < 60; frame++)
                {
                    _library.Play("Keys", on);
                    _library.Play("Keys", bend);
                    _library.Play("Keys", off);
                    MidiInputComponent.AdvanceEditFrame();
                    foreach (TimedMidiMessage message in input.Messages)
                        output.Send(message);
                }
            }
            Window();
            // The scripted library keeps what is sent; only the components are measured here.
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < 3 && smallest > 0; attempt++)
            {
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                _library.KeepSent = false;
                long start = recorder.CurrentValue;
                Window();
                smallest = Math.Min(smallest, recorder.CurrentValue - start);
                _library.KeepSent = true;
            }
            Assert.That(smallest, Is.Zero);
            Assert.That(output.Sent, Is.GreaterThan(0));
        }
    }
}
