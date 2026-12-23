// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.9, M10), first in WavetableHostTests.cs.

using System.Collections;
using NUnit.Framework;
using Sonosthesia.Midi.Ports;
using Sonosthesia.Sound.Midi;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.PlayTests.WavetableHostTests;
using static Sonosthesia.Sound.Tests.SoundChecks;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>The wavetable synthesizer played through the MIDI input. Live: it enters Play Mode itself.</summary>
    public class WavetableMidiTests
    {
        /// <summary>Back to RtMidi's library, made again at its next use.</summary>
        [TearDown]
        public void RestoreTheLibrary() => MidiPorts.Library = null;

        /// <summary>
        /// Each input plays the new instrument (phase 5, M10): a sequence and the MIDI input start
        /// notes on it, and the MIDI input's bend, wheel and volume reach its parameters.
        /// </summary>
        [UnityTest, Category("SoundLive")] // Phase 5, M10
        public IEnumerator SequenceAndMidiPlayTheWavetableSynth()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var fake = new FakeMidiPortSource();
            fake.Add("Fake");
            MidiPorts.Library = fake;
            SequenceSynthInput sequence = null;
            MidiSynthInput midi = null;
            int started = 0;
            var (listener, synth, _) = Create(s =>
            {
                Configure(s);
                sequence = s.gameObject.AddComponent<SequenceSynthInput>();
                sequence.synth = s;
                midi = s.gameObject.AddComponent<MidiSynthInput>();
                midi.synth = s;
                s.NoteStarted += (_, _, _) => started++;
            });
            yield return LiveSynth.WaitRealtime(1.2f);
            int fromSequence = started;
            sequence.enabled = false;
            yield return LiveSynth.WaitRealtime(0.3f);
            float waited = 0f;
            while (!(midi.ThreadInput != null && midi.ThreadInput.IsLive && fake.IsOpen("Fake")) && waited < 5f)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            started = 0;
            fake.Send("Fake", new byte[] { 0x90, 60, 100 });
            fake.Send("Fake", new byte[] { 0xE0, 0x7F, 0x7F });
            fake.Send("Fake", new byte[] { 0xB0, 1, 127 });
            fake.Send("Fake", new byte[] { 0xB0, 7, 127 });
            yield return LiveSynth.WaitRealtime(0.3f);
            int fromMidi = started;
            float bend = synth.GetParameterTarget(W.PitchBend);
            float wheel = synth.GetParameterTarget(W.ModWheel);
            float gain = synth.GetParameterTarget(W.MasterGainDb);
            fake.Send("Fake", new byte[] { 0x80, 60, 0 });
            yield return LiveSynth.WaitRealtime(0.2f);
            int held = synth.HeldNoteCount;
            Object.Destroy(midi);
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P5M10 inputs: the sequence started {fromSequence} notes in 1.2 s; MIDI started {fromMidi}; bend {bend:F4}, wheel {wheel:F4}, gain {gain:F2} dB; held after the note-off {held}"));
            Assert.That(fromSequence, Is.GreaterThan(5));
            Assert.That(fromMidi, Is.EqualTo(1));
            Assert.That(bend, Is.EqualTo(1f).Within(1e-4f), "full bend is the patch's range");
            Assert.That(wheel, Is.EqualTo(1f));
            Assert.That(gain, Is.EqualTo(-12f).Within(1e-4f));
            Assert.That(held, Is.EqualTo(0));
        }
    }
}
