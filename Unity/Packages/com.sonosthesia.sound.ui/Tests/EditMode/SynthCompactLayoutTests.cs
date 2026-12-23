// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M5).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>The compact (phone) layout, its overlay and the layout chooser (phase 3 plan M5).</summary>
    public class SynthCompactLayoutTests
    {
        const string CompactUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveSynthCompact.uxml";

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

        static VisualElement LoadCompact(TestPanel panel)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(CompactUxml);
            Assert.That(tree, Is.Not.Null, CompactUxml);
            VisualElement root = tree.Instantiate();
            root.style.flexGrow = 1f;
            panel.Root.Add(root);
            return root;
        }

        [Test]
        public void EveryPersistedParameterHasExactlyOneBoundControl()
        {
            using var panel = new TestPanel(600f, 260f);
            VisualElement root = LoadCompact(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            try
            {
                using var binding = new SubtractiveSynthBinding(root, synth);
                Assert.That(binding.UnknownNames, Is.Empty, "every bound control names a real parameter or envelope group");
                for (int i = 0; i < SubtractiveParameters.Count; i++)
                {
                    var p = (SubtractiveParam)i;
                    int count = binding.BoundParameters.Count(b => b == p);
                    Assert.That(count, Is.EqualTo(SubtractiveParameters.Info(p).persist ? 1 : 0), p.ToString());
                }
                Assert.That(root.Q<PianoKeyboard>("keyboard"), Is.Not.Null);
                Assert.That(root.Q<Wheel>("modWheel"), Is.Not.Null, "the mod wheel is in the Modulation tab (D3)");
                Assert.That(root.Q<Wheel>("pitchWheel"), Is.Null, "no pitch wheel on the phone (D3)");
                string[] tabs = root.Query<Tab>().ToList().Select(t => t.label).ToArray();
                Assert.That(tabs, Is.EqualTo(new[] { "Oscillators", "Filter", "Envelopes", "LFO and voice", "Effects", "Modulation", "Patches", "Status" }), "the tabs of D4");
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        /// <summary>Phase 3, M6: the Status tab's measurement button and its text before any run.</summary>
        [Test]
        public void TheStatusTabOffersTheMeasurement()
        {
            using var panel = new TestPanel(600f, 260f);
            VisualElement root = LoadCompact(panel);
            SubtractiveSynthGenerator synth = CreateSynth(false);
            try
            {
                Tab status = root.Q<Tab>(SynthCompactLayout.StatusTabName);
                Assert.That(status, Is.Not.Null);
                Assert.That(status.Q<Button>("measureButton"), Is.Not.Null, "the measurement button is in the Status tab");
                Assert.That(status.Q<Label>("statusMeasure"), Is.Not.Null);
                using var layout = new SynthCompactLayout(root, synth);
                Assert.That(layout.Measurement, Is.Null, "nothing is added to the synth before the button is pressed");
                Assert.That(synth.GetComponent<SynthMeasurement>(), Is.Null);
                StringAssert.StartsWith("No measurement yet", SynthCompactLayout.MeasurementText(null));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void WhiteKeysAreAtLeastNineMillimetresAndOneMoreWouldBeNarrower(
            [Values(2400, 2340, 1600)] int widthPixels)
        {
            // A 6.5-inch phone in landscape: 2400 x 1080, 2340 x 1080 or 1600 x 720.
            int heightPixels = widthPixels == 1600 ? 720 : 1080;
            float dpi = Mathf.Sqrt(widthPixels * widthPixels + heightPixels * heightPixels) / 6.5f;
            float panelUnits = widthPixels / (dpi / SynthCompactLayout.DesignDpi) - 8f; // the layout's side padding
            float millimetres = SynthCompactLayout.ToMillimetres(panelUnits);
            int keys = SynthCompactLayout.WhiteKeysFor(millimetres);
            Assert.That(millimetres / keys, Is.GreaterThanOrEqualTo(SynthCompactLayout.MinWhiteKeyMillimetres));
            Assert.That(millimetres / (keys + 1), Is.LessThan(SynthCompactLayout.MinWhiteKeyMillimetres));
            Assert.That(keys, Is.InRange(15, 17), "about 16 white keys on a 6.5-inch phone (§5.3)");
        }

        [Test]
        public void TheChooserPicksByThePhysicalSize()
        {
            // Unknown DPI: Full. Forced layouts are kept.
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 0f, 2400, 1080), Is.EqualTo(SynthLayout.Full));
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Full, 405f, 2400, 1080), Is.EqualTo(SynthLayout.Full));
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Compact, 96f, 1920, 1080), Is.EqualTo(SynthLayout.Compact));
            // A 6.5-inch phone: 1080 px at 405 dpi is 6.8 cm. A tablet: 1536 px at 264 dpi is 14.8 cm.
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 405f, 2400, 1080), Is.EqualTo(SynthLayout.Compact));
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 405f, 1080, 2400), Is.EqualTo(SynthLayout.Compact), "portrait: the shorter side");
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 264f, 2048, 1536), Is.EqualTo(SynthLayout.Full));
            // Both sides of 9 cm at 300 dpi: 1063 px.
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 300f, 1920, 1050), Is.EqualTo(SynthLayout.Compact), "8.9 cm");
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 300f, 1920, 1075), Is.EqualTo(SynthLayout.Full), "9.1 cm");
            // A desktop monitor.
            Assert.That(SynthLayoutChooser.Choose(SynthLayout.Auto, 96f, 1920, 1080), Is.EqualTo(SynthLayout.Full));
        }

        static void Click(Button button)
        {
            using var e = new NavigationSubmitEvent { target = button };
            button.SendEvent(e);
        }

        [UnityTest]
        public IEnumerator TheOverlayKeepsHeldNotesAndCoversTheKeys()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var listener = new GameObject("Listener", typeof(AudioListener));
            SubtractiveSynthGenerator synth = CreateSynth(true);
            float start = Time.realtimeSinceStartup;
            while (synth.EstimatedEngineFrame < 0 && Time.realtimeSinceStartup - start < 5f) yield return null;

            var log = new List<string>();
            synth.NoteStarted += (id, pitch, velocity) => log.Add(FormattableString.Invariant($"start {pitch}"));
            synth.NoteEnded += id => log.Add("end");

            var panel = new TestPanel(600f, 260f);
            VisualElement root = LoadCompact(panel);
            var keyboard = root.Q<PianoKeyboard>("keyboard");
            var input = new SynthKeyboardInput(synth, keyboard, null, root.Q<Wheel>("modWheel"));
            var compact = new SynthCompactLayout(root, synth);
            for (int i = 0; i < 5; i++) yield return null; // layout

            int keys = keyboard.Model.WhiteKeyCount;
            Rect c3 = keyboard.Model.KeyRect(48);
            Vector2 onKey = new Vector2(c3.center.x, c3.yMax - 4f);
            Vector2 world = keyboard.Keys.LocalToWorld(onKey);
            VisualElement pickedClosed = root.panel.Pick(world);

            keyboard.Press(1, onKey);
            Click(root.Q<Button>("settingsOpen"));
            bool open = compact.IsSettingsOpen;
            VisualElement pickedOpen = root.panel.Pick(world);
            int startsWhileOpen = log.Count(l => l.StartsWith("start", StringComparison.Ordinal));
            bool endedWhileOpen = log.Contains("end");
            bool backClosed = compact.Back();
            bool backAgain = compact.Back();

            // The octave buttons move the range; the held note keeps its pitch.
            string before = root.Q<Label>("rangeLabel").text;
            Click(root.Q<Button>("octaveUp"));
            string after = root.Q<Label>("rangeLabel").text;
            int lowestAfter = keyboard.Model.LowestNote;
            NoteInstance held = keyboard.Model.Instances.FirstOrDefault();
            keyboard.Release(1);
            Click(root.Q<Button>("octaveDown"));

            compact.Dispose();
            input.Dispose();
            panel.Dispose();
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Assert.That(keys, Is.GreaterThanOrEqualTo(2), "the keyboard fitted its keys");
            Assert.That(pickedClosed, Is.Not.Null);
            Assert.That(keyboard.Keys == pickedClosed || keyboard.Keys.Contains(pickedClosed), Is.True, "closed: a press on the key reaches the keys");
            Assert.That(open, Is.True, "the band's button opens the settings");
            Assert.That(pickedOpen == null || !(keyboard.Keys == pickedOpen || keyboard.Keys.Contains(pickedOpen)), Is.True,
                "open: the overlay covers the keys, so no new note starts under it");
            Assert.That(startsWhileOpen, Is.EqualTo(1));
            Assert.That(endedWhileOpen, Is.False, "opening the settings releases nothing");
            Assert.That(backClosed, Is.True, "Back closes the settings");
            Assert.That(backAgain, Is.False, "Back with the settings closed does nothing");
            Assert.That(lowestAfter, Is.EqualTo(60), "octave up moves the range by 12 semitones");
            Assert.That(after, Is.Not.EqualTo(before));
            Assert.That(after, Does.StartWith("C4-"));
            Assert.That(held, Is.Not.Null);
            Assert.That(held.note, Is.EqualTo(48), "the held note keeps its pitch across the octave change");
            Assert.That(log, Is.EqualTo(new[] { "start 48", "end" }), "one note, started before the settings opened and ended at its release");
        }
    }
}
