// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.6, M12).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Notes held across an audio configuration reset (phase 3 plan §5.6, M12).</summary>
    public class NotesAcrossResetTests
    {
        static int[] SoundingIds(SubtractiveSynthGenerator synth)
        {
            var voices = new VoiceState[SubtractiveSynth.SlotCount];
            int n = synth.ReadVoices(voices);
            return voices.Take(n).Where(v => v.voiceId >= 0 && v.stage != EnvelopeStage.Release && v.stage != EnvelopeStage.Idle)
                .Select(v => v.voiceId).OrderBy(id => id).ToArray();
        }

        /// <summary>
        /// Four notes held, from the on-screen keyboard (two, one dragged), the computer keyboard and
        /// a MIDI port; the audio settings are reset and one on-screen note is released before the
        /// new instance has its notes back. The other three sound again with the same identifiers
        /// and the dragged note's expressions, and their releases end them.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // M12
        public IEnumerator HeldNotesContinueAcrossAnAudioReset()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, midi, source) = MidiThreadTests.Create(s =>
            {
                s.recordEvents = true;
                s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.05f);
            }, MidiThreadTests.PortA);
            yield return MidiThreadTests.WaitUntil(() => midi.ThreadInput != null && midi.ThreadInput.IsLive && source.IsOpen(MidiThreadTests.PortA), 5f);
            yield return LiveSynth.WaitRealtime(0.5f);

            var started = new Dictionary<int, float>();
            var ended = new List<int>();
            synth.NoteStarted += (id, pitch, velocity) => started[id] = pitch;
            synth.NoteEnded += id => ended.Add(id);

            // On-screen keyboard: C4 held and dragged, C5 held (released during the reset).
            var keyboard = new PianoKeyboard { lowestNote = 48, octaves = 2 };
            keyboard.Model.Width = 700f;
            keyboard.Model.Height = 160f;
            var screen = new PianoKeyboardInput(synth, keyboard);
            Vector2 c4 = keyboard.Model.KeyRect(60).center;
            NoteInstance dragged = keyboard.Press(1, c4);
            keyboard.Move(1, c4 + new Vector2(6f, -30f));
            int expressionsSent = screen.Flush();
            float x = dragged.x, y = dragged.y;
            NoteInstance releasedDuringReset = keyboard.Press(2, keyboard.Model.KeyRect(72).center);

            // Computer keyboard: Z (note 48), through a keyboard device added for the test.
            var device = InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            device.MakeCurrent();
            var computer = synth.gameObject.AddComponent<ComputerKeyboardInput>();
            computer.synth = synth;
            computer.baseNote = 48;
            InputSystem.QueueStateEvent(device, new KeyboardState(Key.Z));
            yield return null;
            yield return null;

            // MIDI: E4 from the fake port's thread (the test's thread stands for it).
            source.Send(MidiThreadTests.PortA, 0x90, 64, 100);
            yield return LiveSynth.WaitRealtime(0.3f);

            int idScreen = screen.VoiceIds.TryGetValue(dragged, out int a) ? a : -1;
            int idReleased = screen.VoiceIds.TryGetValue(releasedDuringReset, out int b) ? b : -1;
            int idComputer = started.FirstOrDefault(p => p.Value == 48f).Key;
            int idMidi = started.FirstOrDefault(p => p.Value == 64f).Key;
            // An Editor in batch mode, or behind another application, may get no input from a keyboard
            // device: the test then holds the other two inputs to the rule (phase 7, F4 and F35).
            bool noKeyboard = idComputer == 0 && (Application.isBatchMode || !UnityEditorInternal.InternalEditorUtility.isApplicationActive);
            int restarts = noKeyboard ? 2 : 3;
            int[] before = SoundingIds(synth);
            int heldBefore = synth.HeldNoteCount;

            AudioSettings.Reset(AudioSettings.GetConfiguration());
            keyboard.Release(2);
            yield return MidiThreadTests.WaitUntil(() => synth.RestartedNotes >= restarts, 5f);
            yield return LiveSynth.WaitRealtime(0.3f);
            int[] after = SoundingIds(synth);
            long restarted = synth.RestartedNotes;
            List<SynthEvent> sent = synth.RecordedEvents.ToList();

            keyboard.Release(1);
            InputSystem.QueueStateEvent(device, new KeyboardState());
            source.Send(MidiThreadTests.PortA, 0x80, 64, 0);
            yield return LiveSynth.WaitRealtime(0.5f);
            int[] afterRelease = SoundingIds(synth);
            int voicesAtEnd = synth.LatestReport.voicesActive;
            int heldAtEnd = synth.HeldNoteCount;

            screen.Dispose();
            InputSystem.RemoveDevice(device);
            MidiThreadTests.Destroy(listener, synth, midi);
            Sonosthesia.Midi.Ports.MidiPorts.Library = null;
            yield return new ExitPlayMode();

            var expected = (noKeyboard ? new[] { idScreen, idMidi } : new[] { idScreen, idComputer, idMidi }).OrderBy(id => id).ToArray();
            var noteOns = sent.Where(e => e.kind == SynthEventKind.NoteOn).ToList();
            var expressions = sent.Where(e => e.kind == SynthEventKind.NoteExpression && e.voiceId == idScreen).ToList();
            Debug.Log(Inv($"M12 notes across a reset{(noKeyboard ? " (no keyboard input: the Editor is not the active application)" : "")}: ids screen {idScreen}, released during the reset {idReleased}, computer keyboard {idComputer}, MIDI {idMidi}; ") +
                      Inv($"held {heldBefore}, sounding before [{string.Join(", ", before)}], after [{string.Join(", ", after)}] ({restarted} played again), ") +
                      Inv($"after the releases [{string.Join(", ", afterRelease)}], voices {voicesAtEnd}, held {heldAtEnd}; ") +
                      Inv($"note-ons to the new instance: {string.Join("; ", noteOns.Select(e => Inv($"{e.voiceId} pitch {e.value0} vel {e.value1:F3}")))}; ") +
                      Inv($"expressions sent before {expressionsSent} (x {x:F3}, y {y:F3}), restored: {string.Join("; ", expressions.Select(e => Inv($"{(NoteExpression)e.parameter} {e.value0:F3}")))}"));

            Assert.That(idScreen, Is.GreaterThan(0), "on-screen note");
            Assert.That(idReleased, Is.GreaterThan(0), "second on-screen note");
            if (!noKeyboard) Assert.That(idComputer, Is.GreaterThan(0), "computer keyboard note");
            Assert.That(idMidi, Is.GreaterThan(0), "MIDI note");
            Assert.That(heldBefore, Is.EqualTo(restarts + 1));
            Assert.That(before.Length, Is.EqualTo(restarts + 1));
            Assert.That(expressionsSent, Is.GreaterThan(0));
            Assert.That(restarted, Is.EqualTo(restarts));
            Assert.That(after, Is.EqualTo(expected), "the held notes sound again with the same identifiers");
            Assert.That(noteOns.Select(e => e.voiceId).OrderBy(id => id), Is.EqualTo(expected));
            Assert.That(noteOns.Any(e => e.voiceId == idReleased), Is.False, "a note released during the reset was played again");
            Assert.That(ended, Does.Contain(idReleased));
            Assert.That(expressions.Any(e => e.parameter == (int)NoteExpression.X && e.value0 == x), Is.True, "X restored");
            Assert.That(expressions.Any(e => e.parameter == (int)NoteExpression.Y && e.value0 == y), Is.True, "Y restored");
            Assert.That(afterRelease, Is.Empty, "a note played again was not ended by its release");
            Assert.That(voicesAtEnd, Is.EqualTo(0));
            Assert.That(heldAtEnd, Is.EqualTo(0));
        }
    }
}
