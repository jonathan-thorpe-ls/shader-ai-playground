// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The synth panel's bindings and keyboard input (phase 2 plan M7).</summary>
    public class SynthPanelTests
    {
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthPanel.uxml";

        static SubtractiveSynthGenerator CreateSynth(bool play)
        {
            var go = new GameObject("Synth");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<SubtractiveSynthGenerator>();
            synth.playOnEnable = play;
            go.SetActive(true);
            return synth;
        }

        static VisualElement LoadPanel(TestPanel panel)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PanelUxml);
            Assert.That(tree, Is.Not.Null, PanelUxml);
            VisualElement root = tree.Instantiate();
            panel.Root.Add(root);
            return root;
        }

        [Test]
        public void EveryPersistedParameterHasExactlyOneBoundControl()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                Assert.That(binding.UnknownNames, Is.Empty, "every bound control names a real parameter or envelope group");
                int marked = root.Query(className: SubtractiveSynthBinding.ParameterUssClassName).ToList().Count;
                int graphs = root.Query<EnvelopeGraph>(className: SubtractiveSynthBinding.ParameterUssClassName).ToList().Count;
                Assert.That(binding.BoundParameters.Count, Is.EqualTo(marked - graphs + 4 * graphs));
                for (int i = 0; i < SubtractiveParameters.Count; i++)
                {
                    var p = (SubtractiveParam)i;
                    int count = binding.BoundParameters.Count(b => b == p);
                    Assert.That(count, Is.EqualTo(SubtractiveParameters.Info(p).persist ? 1 : 0), p.ToString());
                }
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void MovingAControlSendsTheParameterOnce()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            var log = new List<string>();
            synth.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"{p} {v}"));
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth, p => log.Add("before " + p));
                ParamInfo cutoff = SubtractiveParameters.Info(SubtractiveParam.CutoffHz);
                var knob = root.Q<Knob>("CutoffHz");
                knob.value = 0.5f;
                float expected = cutoff.FromNormalised(0.5f);
                Assert.That(log, Is.EqualTo(new[] { "before CutoffHz", FormattableString.Invariant($"CutoffHz {expected}") }));
                Assert.That(synth.initialPatch.TryGet(SubtractiveParam.CutoffHz, out float stored) && stored == expected, Is.True);
                Assert.That(knob.valueText, Is.EqualTo(cutoff.Format(expected)));
                Assert.That(knob.label, Is.EqualTo("Cutoff"));

                log.Clear();
                var shape = root.Q<ToggleButtonGroup>("Osc1Shape");
                Assert.That(shape.Query<Button>().ToList().Select(b => b.text), Is.EqualTo(new[] { "Saw", "Pulse", "Triangle", "Sine" }));
                shape.value = ToggleButtonGroupState.CreateFromOptions(new[] { false, false, true, false });
                Assert.That(log, Is.EqualTo(new[] { "before Osc1Shape", "Osc1Shape 2" }));

                log.Clear();
                var amp = root.Q<EnvelopeGraph>("AmpEnvelope");
                amp.SetValue(EnvelopeField.Sustain, 0.25f);
                amp.SetValue(EnvelopeField.Release, 1.5f);
                Assert.That(log, Is.EqualTo(new[] { "before AmpSustain", "AmpSustain 0.25", "before AmpRelease", "AmpRelease 1.5" }));
                Label readout = amp.parent.Q<Label>(className: "synth-envelope__readout");
                Assert.That(readout.text, Does.Contain("S 25 %").And.Contain("R 1.50 s"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void AChangeFromElsewhereMovesTheControlWithoutAnEcho()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            int events = 0;
            synth.ParameterChanged += (p, v) => events++;
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                var knob = root.Q<Knob>("CutoffHz");
                var filterType = root.Q<ToggleButtonGroup>("FilterType");
                var amp = root.Q<EnvelopeGraph>("AmpEnvelope");
                int controlEvents = 0;
                knob.RegisterValueChangedCallback(_ => controlEvents++);
                filterType.RegisterValueChangedCallback(_ => controlEvents++);
                amp.changed += (_, _) => controlEvents++;

                synth.SetParameter(SubtractiveParam.CutoffHz, 1000f);
                synth.SetParameter(SubtractiveParam.FilterType, 3f);
                synth.SetParameter(SubtractiveParam.AmpSustain, 0.25f);

                Assert.That(events, Is.EqualTo(3), "one ParameterChanged per call, none echoed back");
                Assert.That(controlEvents, Is.Zero);
                ParamInfo cutoff = SubtractiveParameters.Info(SubtractiveParam.CutoffHz);
                Assert.That(knob.value, Is.EqualTo(cutoff.ToNormalised(1000f)).Within(1e-6f));
                Assert.That(knob.valueText, Is.EqualTo("1.00 kHz"));
                Assert.That(filterType.value[3], Is.True);
                Assert.That(filterType.value[0], Is.False);
                Assert.That(amp.sustain, Is.EqualTo(0.25f));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void AnEffectToggleSendsOnAndOffAndFollowsChangesFromElsewhere()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            var log = new List<string>();
            synth.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"{p} {v}"));
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                var delay = root.Q<Toggle>("DelayOn");
                Assert.That(delay.label, Is.EqualTo("Delay"));
                Assert.That(delay.value, Is.False, "effects are off by default");
                int toggleEvents = 0;
                delay.RegisterValueChangedCallback(_ => toggleEvents++);

                delay.value = true;
                Assert.That(log, Is.EqualTo(new[] { "DelayOn 1" }));
                Assert.That(synth.initialPatch.TryGet(SubtractiveParam.DelayOn, out float stored) && stored == 1f, Is.True);

                log.Clear();
                synth.SetParameter(SubtractiveParam.DelayOn, 0f);
                Assert.That(delay.value, Is.False, "the toggle follows a change from elsewhere");
                Assert.That(toggleEvents, Is.EqualTo(1), "without raising its own change event");
                Assert.That(log, Is.EqualTo(new[] { "DelayOn 0" }));

                Assert.That(root.Q<Knob>("DelayTimeSeconds").valueText, Is.EqualTo("350 ms"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void ASlowDragOfASteppedKnobStillStepsTheParameter()
        {
            // The binding does not write the knob back while the knob itself sends, so the knob's
            // unquantised drag position survives each step.
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                var knob = root.Q<Knob>("Osc2Semitones");
                Assert.That(knob.steps, Is.EqualTo(48));
                var at = new Vector2(10f, 300f);
                TestPanel.SendTouch<PointerDownEvent>(knob, 0, at, TouchPhase.Began);
                for (int y = 299; y >= 279; y--) // 1 px at a time, 20 px in all; a step is 200 / 48 px
                    TestPanel.SendTouch<PointerMoveEvent>(knob, 0, new Vector2(at.x, y), TouchPhase.Moved);
                TestPanel.SendTouch<PointerUpEvent>(knob, 0, new Vector2(at.x, 279f), TouchPhase.Ended);
                Assert.That(synth.GetParameterTarget(SubtractiveParam.Osc2Semitones), Is.EqualTo(5f), "21 px of upward travel is 5 steps");
                Assert.That(knob.valueText, Is.EqualTo("+5 st"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void TheMatrixSendsSlotsAndShowsAmountsInTheDestinationsUnit()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            var log = new List<string>();
            synth.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"{p} {v}"));
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                for (int slot = 0; slot < SubtractiveParameters.ModSlots; slot++)
                {
                    Assert.That(root.Q<DropdownField>(SubtractiveParameters.SlotSource(slot).ToString()), Is.Not.Null);
                    Assert.That(root.Q<DropdownField>(SubtractiveParameters.SlotDestination(slot).ToString()), Is.Not.Null);
                    Assert.That(root.Q<Slider>(SubtractiveParameters.SlotAmount(slot).ToString()), Is.Not.Null);
                    Assert.That(root.Q<DropdownField>(SubtractiveParameters.SlotScale(slot).ToString()), Is.Not.Null, "the scale column (phase 3, M16)");
                }

                var source = root.Q<DropdownField>("Mod3Source");
                var destination = root.Q<DropdownField>("Mod3Destination");
                var amount = root.Q<Slider>("Mod3Amount");
                Label readout = amount.parent.Q<Label>(className: SubtractiveSynthBinding.ReadoutUssClassName);
                Assert.That(source.choices, Is.EqualTo(ModulationText.SourceLabels()));
                Assert.That(destination.choices, Is.EqualTo(ModulationText.DestinationLabels()));
                Assert.That(source.value, Is.EqualTo("None"), "slots are empty by default");
                Assert.That(amount.value, Is.EqualTo(0.5f), "amount 0 is the middle of the slider");

                source.index = (int)ModSource.NoteX;
                destination.index = (int)ModDestination.Pitch;
                amount.value = 0.75f;
                Assert.That(log, Is.EqualTo(new[] { "Mod3Source 7", "Mod3Destination 1", "Mod3Amount 0.5" }));
                Assert.That(readout.text, Is.EqualTo("+12.0 st"), "half the amount on pitch is 12 semitones");

                destination.index = (int)ModDestination.Cutoff;
                Assert.That(readout.text, Is.EqualTo("+4.0 oct"), "a new destination changes the amount's unit");

                log.Clear();
                int sliderEvents = 0;
                amount.RegisterValueChangedCallback(_ => sliderEvents++);
                synth.SetParameter(SubtractiveParam.Mod3Amount, -0.25f);
                synth.SetParameter(SubtractiveParam.Mod3Destination, (float)ModDestination.Pan);
                synth.SetParameter(SubtractiveParam.Mod3Source, (float)ModSource.Macro2);
                Assert.That(amount.value, Is.EqualTo(0.375f).Within(1e-6f));
                Assert.That(destination.value, Is.EqualTo("Pan"));
                Assert.That(source.value, Is.EqualTo("Macro 2"));
                Assert.That(readout.text, Is.EqualTo("-0.25"));
                Assert.That(sliderEvents, Is.Zero, "a change from elsewhere does not raise the slider's event");
                Assert.That(log, Has.Count.EqualTo(3), "nothing echoed back");

                // The scale column (phase 3, M16): the source labels, None by default, both ways.
                var scale = root.Q<DropdownField>("Mod3Scale");
                Assert.That(scale.choices, Is.EqualTo(ModulationText.SourceLabels()));
                Assert.That(scale.value, Is.EqualTo("None"));
                log.Clear();
                scale.index = (int)ModSource.ModWheel;
                Assert.That(log, Is.EqualTo(new[] { "Mod3Scale 9" }));
                synth.SetParameter(SubtractiveParam.Mod3Scale, (float)ModSource.Lfo1);
                Assert.That(scale.value, Is.EqualTo("LFO 1"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void TheUnisonKnobsSendWholeVoicesDetuneAndSpread()
        {
            using var panel = new TestPanel();
            VisualElement root = LoadPanel(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                var voices = root.Q<Knob>("UnisonVoices");
                Assert.That(voices.steps, Is.EqualTo(3));
                Assert.That(voices.label, Is.EqualTo("Voices"));
                Assert.That(voices.valueText, Is.EqualTo("1"));
                voices.value = 0.7f;
                Assert.That(synth.GetParameterTarget(SubtractiveParam.UnisonVoices), Is.EqualTo(3f), "a whole number of voices");
                Assert.That(voices.valueText, Is.EqualTo("3"));
                Assert.That(root.Q<Knob>("UnisonDetuneCents").valueText, Is.EqualTo("12 ct"));
                Assert.That(root.Q<Knob>("UnisonSpread").valueText, Is.EqualTo("50 %"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void LampStatesFromSlotFlags()
        {
            Assert.That(SubtractiveSynthBinding.LampState(VoiceFlags.None), Is.EqualTo(VoiceLampState.Free));
            Assert.That(SubtractiveSynthBinding.LampState(VoiceFlags.Active), Is.EqualTo(VoiceLampState.Sounding));
            Assert.That(SubtractiveSynthBinding.LampState(VoiceFlags.Active | VoiceFlags.Released), Is.EqualTo(VoiceLampState.Released));
            Assert.That(SubtractiveSynthBinding.LampState(VoiceFlags.Active | VoiceFlags.Stolen | VoiceFlags.Pending), Is.EqualTo(VoiceLampState.Stolen));
        }

        [UnityTest]
        public IEnumerator KeyboardInstancesGetTheirOwnVoicesAndOtherInputsLightKeys()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SubtractiveSynthGenerator synth = CreateSynth(true);
            float start = Time.realtimeSinceStartup;
            while (synth.EstimatedEngineFrame < 0 && Time.realtimeSinceStartup - start < 5f) yield return null;

            var log = new List<string>();
            var started = new List<int>();
            synth.NoteStarted += (id, pitch, velocity) => { started.Add(id); log.Add(FormattableString.Invariant($"start {pitch}")); };
            synth.NoteEnded += id => log.Add("end " + (started.IndexOf(id) + 1));
            synth.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"{p} {v}"));

            var panel = new TestPanel();
            var keyboard = new PianoKeyboard();
            var pitch = new Wheel { bipolar = true, springBack = true };
            var mod = new Wheel();
            panel.Root.Add(keyboard);
            panel.Root.Add(pitch);
            panel.Root.Add(mod);
            var input = new SynthKeyboardInput(synth, keyboard, pitch, mod);
            int wheelEvents = 0;
            pitch.RegisterValueChangedCallback(_ => wheelEvents++);

            Vector2 onC4 = keyboard.Model.KeyRect(60).center;
            keyboard.Press(1, onC4);
            keyboard.Press(2, onC4 + new Vector2(0f, 20f));
            bool ownLit = keyboard.Model.IsExternal(60);
            int[] ids = input.VoiceIds.Values.ToArray();
            keyboard.Release(1);
            keyboard.Release(2);

            int other = synth.NoteOn(64f, 0.5f);
            bool externalLit = keyboard.Model.IsExternal(64);
            synth.NoteOff(other);
            bool externalUnlit = !keyboard.Model.IsExternal(64);

            pitch.value = 0.5f;
            synth.SetParameter(SubtractiveParam.PitchBendSemitones, -2f);
            float pitchShown = pitch.value;
            synth.SetParameter(SubtractiveParam.PitchBendSemitones, 0f);

            input.Dispose();
            panel.Dispose();
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Assert.That(ids, Has.Length.EqualTo(2));
            Assert.That(ids[0], Is.Not.EqualTo(ids[1]), "two instances of one key get distinct voice identifiers");
            Assert.That(ownLit, Is.False, "a note started by the keyboard is not lit as external");
            Assert.That(externalLit, Is.True, "a note started by another input lights its key");
            Assert.That(externalUnlit, Is.True);
            Assert.That(pitchShown, Is.EqualTo(-1f));
            Assert.That(wheelEvents, Is.EqualTo(1), "only the wheel's own change; the bend from elsewhere did not echo");
            Assert.That(log, Is.EqualTo(new[]
            {
                "start 60", "start 60", "end 1", "end 2", "start 64", "end 3",
                "PitchBendSemitones 1", "PitchBendSemitones -2", "PitchBendSemitones 0",
            }));
        }

        [UnityTest]
        public IEnumerator ADragOnAHeldKeyIsThatNotesExpressionSentOncePerFlush()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SubtractiveSynthGenerator synth = CreateSynth(true);
            synth.recordEvents = true;
            float start = Time.realtimeSinceStartup;
            while (synth.EstimatedEngineFrame < 0 && Time.realtimeSinceStartup - start < 5f) yield return null;

            var panel = new TestPanel();
            var keyboard = new PianoKeyboard();
            var mod = new Wheel();
            panel.Root.Add(keyboard);
            panel.Root.Add(mod);
            var input = new SynthKeyboardInput(synth, keyboard, null, mod);
            var wheelLog = new List<string>();
            synth.ParameterChanged += (p, v) => wheelLog.Add(FormattableString.Invariant($"{p} {v}"));

            Vector2 onC4 = keyboard.Model.KeyRect(60).center;
            NoteInstance first = keyboard.Press(1, onC4);
            NoteInstance second = keyboard.Press(2, onC4 + new Vector2(0f, 10f));
            int firstId = input.VoiceIds[first], secondId = input.VoiceIds[second];
            int beforeDrags = synth.RecordedEvents.Count;

            // Three moves of the first note between two flushes: one value each for X and Y, the latest.
            keyboard.Move(1, onC4 + new Vector2(10f, -5f));
            keyboard.Move(1, onC4 + new Vector2(20f, -10f));
            keyboard.Move(1, onC4 + new Vector2(40f, -20f));
            keyboard.Move(2, onC4 + new Vector2(-30f, 30f)); // pressed 10 px lower, so 20 px down
            (float x, float y) firstAt = (first.x, first.y), secondAt = (second.x, second.y);
            int sent = input.Flush();
            int sentWithoutMoves = input.Flush();
            keyboard.Move(1, onC4 + new Vector2(60f, -20f)); // only X changes
            int sentXOnly = input.Flush();
            float firstX = first.x;
            keyboard.Move(2, onC4 + new Vector2(0f, 40f));
            keyboard.Release(2);
            int sentAfterRelease = input.Flush();
            List<SynthEvent> expressions = synth.RecordedEvents.Skip(beforeDrags)
                .Where(e => e.kind == SynthEventKind.NoteExpression).ToList();

            mod.value = 0.5f;

            keyboard.Release(1);
            input.Dispose();
            panel.Dispose();
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Assert.That(firstAt.x, Is.GreaterThan(0f));
            Assert.That(firstAt.y, Is.GreaterThan(0f), "upward is positive");
            Assert.That(secondAt.x, Is.LessThan(0f));
            Assert.That(secondAt.y, Is.LessThan(0f));
            Assert.That((sent, sentWithoutMoves, sentXOnly, sentAfterRelease), Is.EqualTo((4, 0, 1, 0)));
            string Describe(SynthEvent e) => FormattableString.Invariant($"{e.voiceId} {(NoteExpression)e.parameter} {e.value0:0.0000}");
            Assert.That(expressions.Select(Describe), Is.EqualTo(new[]
            {
                FormattableString.Invariant($"{firstId} X {firstAt.x:0.0000}"),
                FormattableString.Invariant($"{firstId} Y {firstAt.y:0.0000}"),
                FormattableString.Invariant($"{secondId} X {secondAt.x:0.0000}"),
                FormattableString.Invariant($"{secondId} Y {secondAt.y:0.0000}"),
                FormattableString.Invariant($"{firstId} X {firstX:0.0000}"),
            }), "each note's expression goes to its own voice only");
            Assert.That(wheelLog, Is.EqualTo(new[] { "ModWheel 0.5" }), "the modulation wheel sets the mod wheel source");
        }
    }
}
