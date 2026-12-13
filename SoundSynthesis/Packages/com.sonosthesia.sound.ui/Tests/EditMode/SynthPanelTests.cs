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
    }
}
