// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, M14: the resonator on the touch surface).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// <see cref="ResonatorTouchSurface"/>, its mapping and the <see cref="TouchInstrumentSwitch"/>
    /// (phase 4, M14): the mapping offline, then touches made on a pad through its entry points
    /// (the ones its pointer handlers call) playing a live resonator. The pointer route is checked
    /// by <c>SceneTests.TouchSurfaceWorks</c>. Run the live ones with the machine unlocked.
    /// </summary>
    public unsafe class ResonatorTouchSurfaceTests
    {
        const float PadWidth = 800f, PadHeight = 400f;
        static Vector2 Local(float x, float y) => new Vector2(x * PadWidth, (1f - y) * PadHeight);

        [Test] // Phase 4, M14
        public void TheMappingGivesPositionSpeedPressureAndStrength()
        {
            ResonatorTouchMapping m = ResonatorTouchMapping.Default;
            TouchContact c = m.Map(new Vector2(0.3f, 0f), 0f);
            Assert.That(c.position, Is.EqualTo(0.3f));
            Assert.That(c.speed, Is.EqualTo(0f), "still");
            Assert.That(c.pressure, Is.EqualTo(0.2f).Within(1e-6f), "bottom: the lightest");
            Assert.That(m.Map(new Vector2(0.3f, 1f), 1f).speed, Is.EqualTo(0.5f), "one width a second is half speed");
            Assert.That(m.Map(new Vector2(0.3f, 1f), 2f).speed, Is.EqualTo(1f), "two widths a second is full speed");
            Assert.That(m.Map(new Vector2(0.3f, 1f), 9f).speed, Is.EqualTo(1f), "beyond");
            Assert.That(m.Map(new Vector2(0.3f, 1f), 0f).pressure, Is.EqualTo(1f), "top: full pressure");
            Assert.That(m.Map(new Vector2(0.3f, 0.5f), 0f).pressure, Is.EqualTo(0.6f).Within(1e-6f));
            Assert.That(m.StrikeStrength(0f), Is.EqualTo(0.25f));
            Assert.That(m.StrikeStrength(1f), Is.EqualTo(1f));
            Assert.That(m.tapSeconds, Is.EqualTo(0.12f));
        }

        [Test] // Phase 4, M14
        public void TheSurfaceSetsThePadsTapRuleAndPutsItBack()
        {
            var pad = new TouchPad();
            float seconds = pad.Model.TapSeconds, distance = pad.Model.TapDistance;
            var go = new GameObject("Resonator");
            try
            {
                go.SetActive(false);
                go.AddComponent<AudioSource>().playOnAwake = false;
                var resonator = go.AddComponent<ResonatorGenerator>();
                resonator.playOnEnable = false;
                var surface = new ResonatorTouchSurface(resonator, pad, ResonatorTouchMapping.Default);
                Assert.That(pad.Model.TapSeconds, Is.EqualTo(0.12f));
                surface.Dispose();
                Assert.That(pad.Model.TapSeconds, Is.EqualTo(seconds));
                Assert.That(pad.Model.TapDistance, Is.EqualTo(distance));
            }
            finally { Object.DestroyImmediate(go); }
        }

        sealed class Driver : MonoBehaviour
        {
            public Action step;
            void Update() => step?.Invoke();
        }

        static (GameObject listener, ResonatorGenerator resonator) CreateResonator(Action<ResonatorGenerator> configure = null)
        {
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Resonator");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var resonator = go.AddComponent<ResonatorGenerator>();
            resonator.initialPatch.Set(ResonatorParam.ReverbMix, 0f);
            configure?.Invoke(resonator);
            go.SetActive(true);
            return (listener, resonator);
        }

        static float Peak(float[] samples, int from = 0)
        {
            float p = 0f;
            for (int i = from; i < samples.Length; i++) p = Math.Max(p, Math.Abs(samples[i]));
            return p;
        }

        /// <summary>
        /// A touch held still makes a contact once it can no longer be a tap, and is silent; moved,
        /// its contact takes the position, speed and pressure the mapping gives; lifted, the
        /// contact ends. A tap is one strike, at its x, and no contact.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // Phase 4, M14
        public IEnumerator TouchesAreContactsAndATapIsAStrike()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, resonator) = CreateResonator(r => r.captureFrames = 48000 * 8);
            var started = new List<int>();
            var strikes = new List<(float position, float strength)>();
            resonator.ContactStarted += (id, position, pressure) => started.Add(id);
            resonator.StrikeSent += (position, strength, frame) => strikes.Add((position, strength));
            yield return LiveSynth.WaitRealtime(0.5f);
            var pad = new TouchPad();
            pad.Model.Width = PadWidth;
            pad.Model.Height = PadHeight;
            var surface = new ResonatorTouchSurface(resonator, pad, ResonatorTouchMapping.Default);
            var driver = resonator.gameObject.AddComponent<Driver>();
            driver.step = surface.Update;

            // Held still: a contact after the tap time, and silence.
            pad.Press(1, Local(0.3f, 0.75f));
            yield return null;
            bool contactAtOnce = surface.ContactIds.ContainsKey(1);
            yield return LiveSynth.WaitRealtime(1f);
            Assert.That(resonator.TryQuery(out SynthQuery q1), Is.True);
            int stillFrom = LiveSynth.ReadStereo(q1).left.Length;
            yield return LiveSynth.WaitRealtime(0.5f);
            Assert.That(resonator.TryQuery(out SynthQuery q2), Is.True);
            var (stillLeft, stillRight) = LiveSynth.ReadStereo(q2);
            float stillPeak = Math.Max(Peak(stillLeft, stillFrom), Peak(stillRight, stillFrom));
            Assert.That(surface.ContactIds.TryGetValue(1, out int id), Is.True, "a held touch has a contact");
            resonator.TryGetContact(id, ContactParam.Position, out float stillPosition);
            resonator.TryGetContact(id, ContactParam.Pressure, out float stillPressure);
            resonator.TryGetContact(id, ContactParam.Speed, out float stillSpeed);

            // Moved steadily to the right at 0.6 widths a second for 0.5 s.
            float t0 = Time.realtimeSinceStartup;
            driver.step = () =>
            {
                float t = Time.realtimeSinceStartup - t0;
                if (t < 0.5f) pad.Move(1, Local(0.3f + 0.6f * t, 0.75f));
                surface.Update();
            };
            yield return LiveSynth.WaitRealtime(0.45f);
            PadTouch touch = pad.Model.Find(1);
            TouchContact expected = surface.Mapping.Map(touch);
            resonator.TryGetContact(id, ContactParam.Position, out float movedPosition);
            resonator.TryGetContact(id, ContactParam.Speed, out float movedSpeed);
            resonator.TryGetContact(id, ContactParam.Pressure, out float movedPressure);
            yield return LiveSynth.WaitRealtime(0.1f);
            Assert.That(resonator.TryQuery(out SynthQuery q3), Is.True);
            int movedFrom = stillLeft.Length;
            float movedPeak = Peak(LiveSynth.ReadStereo(q3).left, movedFrom);
            driver.step = surface.Update;
            pad.Release(1);
            yield return null;
            int contactsAfterLift = resonator.ContactCount;

            // A tap.
            pad.Press(2, Local(0.6f, 1f));
            pad.Release(2);
            yield return LiveSynth.WaitRealtime(0.3f);
            surface.Dispose();
            Object.Destroy(driver);
            int contactsAfterTap = resonator.ContactCount;
            Destroy(listener, resonator);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P4M14 resonator touch: contact at once {contactAtOnce}; held still: position {stillPosition:F3}, pressure {stillPressure:F3}, speed {stillSpeed:F3}, output peak {stillPeak:E2}; ") +
                      Inv($"moving: position {movedPosition:F3} ({expected.position:F3}), speed {movedSpeed:F3} ({expected.speed:F3}), pressure {movedPressure:F3} ({expected.pressure:F3}), output peak {movedPeak:F4}; ") +
                      Inv($"contacts started {started.Count}, strikes {strikes.Count} ({string.Join(", ", strikes.Select(s => Inv($"{s.position:F2} at {s.strength:F2}")))})"));
            Assert.That(contactAtOnce, Is.False, "a touch that could still be a tap makes no contact");
            Assert.That(stillPosition, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(stillPressure, Is.EqualTo(0.8f).Within(1e-4f), "y 0.75: 0.2 + 0.8 × 0.75");
            Assert.That(stillSpeed, Is.EqualTo(0f).Within(0.01f));
            Assert.That(stillPeak, Is.LessThan(1e-6f), "a still touch is silent");
            Assert.That(movedPosition, Is.EqualTo(expected.position).Within(0.02f));
            Assert.That(movedSpeed, Is.EqualTo(expected.speed).Within(0.05f));
            Assert.That(movedSpeed, Is.EqualTo(0.3f).Within(0.08f), "0.6 widths a second is 0.3");
            Assert.That(movedPressure, Is.EqualTo(0.8f).Within(1e-4f));
            Assert.That(movedPeak, Is.GreaterThan(1e-4f), "a moving touch sounds");
            Assert.That(contactsAfterLift, Is.EqualTo(0), "lifting ends the contact");
            Assert.That(started.Count, Is.EqualTo(1), "one contact in all: the tap made none");
            Assert.That(strikes.Count, Is.EqualTo(1), "a tap is one strike");
            Assert.That(strikes[0].position, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(strikes[0].strength, Is.EqualTo(1f).Within(1e-4f), "a tap at the top strikes at full strength");
            Assert.That(contactsAfterTap, Is.EqualTo(0));
        }

        static void Destroy(GameObject listener, Component generator)
        {
            if (generator != null) Object.Destroy(generator.gameObject);
            if (listener != null) Object.Destroy(listener);
        }

        /// <summary>
        /// The switch on the touch surface's document: two touches on the synth are two notes;
        /// choosing the resonator ends them and gives it the pad; its touches become contacts;
        /// choosing the synth again ends them. The overlay binds every resonator parameter once and
        /// the synth's binding none of them.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // Phase 4, M14
        public IEnumerator SwitchingTheInstrumentEndsTheTouchesOfTheOneLeft()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false);
            var (resonatorListener, resonator) = CreateResonator();
            Object.Destroy(resonatorListener);
            yield return LiveSynth.WaitRealtime(0.5f);
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.sonosthesia.sound.ui/Runtime/Synth/SubtractiveTouchSurface.uxml");
            VisualElement root = tree.Instantiate();
            var pad = root.Q<TouchPad>("pad");
            pad.Model.Width = PadWidth;
            pad.Model.Height = PadHeight;
            var synthBinding = new SubtractiveSynthBinding(root, synth);
            var instruments = new TouchInstrumentSwitch(root, pad, synth, SynthTouchMapping.Default, resonator, ResonatorTouchMapping.Default);
            var driver = synth.gameObject.AddComponent<Driver>();
            driver.step = instruments.Update;
            var ended = new List<int>();
            var contactsEnded = new List<int>();
            synth.NoteEnded += id => ended.Add(id);
            resonator.ContactEnded += id => contactsEnded.Add(id);

            pad.Press(1, Local(0.2f, 0.5f));
            pad.Press(2, Local(0.7f, 0.5f));
            yield return null;
            int[] notes = { instruments.SynthSurface.VoiceIds[1], instruments.SynthSurface.VoiceIds[2] };
            bool resonatorHiddenAtFirst = root.Q("resonatorGroup").ClassListContains(TouchInstrumentSwitch.HiddenUssClassName);
            instruments.Choose(TouchInstrument.Resonator);
            int touchesAfterSwitch = pad.Model.Touches.Count;
            bool synthHidden = root.Q("synthGroup").ClassListContains(TouchInstrumentSwitch.HiddenUssClassName);
            pad.Press(3, Local(0.5f, 0.5f));
            yield return LiveSynth.WaitRealtime(0.3f);
            bool contact = instruments.ResonatorSurface.ContactIds.TryGetValue(3, out int contactId);
            int contactsBefore = resonator.ContactCount;
            instruments.Choose(TouchInstrument.Synth);
            int contactsAfter = resonator.ContactCount;
            List<ResonatorParam> overlay = instruments.OverlayBinding.BoundParameters;
            instruments.Dispose();
            synthBinding.Dispose();
            Object.Destroy(driver);
            Destroy(null, resonator);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(resonatorHiddenAtFirst, Is.True);
            Assert.That(ended, Is.SupersetOf(notes), "choosing the resonator ended the synth's touches");
            Assert.That(touchesAfterSwitch, Is.EqualTo(0));
            Assert.That(synthHidden, Is.True, "the synth's band group is hidden");
            Assert.That(contact, Is.True, "a touch on the resonator became a contact");
            Assert.That(contactsBefore, Is.EqualTo(1));
            Assert.That(contactsEnded, Does.Contain(contactId), "choosing the synth ended the resonator's touch");
            Assert.That(contactsAfter, Is.EqualTo(0));
            for (int p = 0; p < ResonatorParameters.Count; p++)
                Assert.That(overlay.Count(b => b == (ResonatorParam)p), Is.EqualTo(1), ((ResonatorParam)p).ToString());
            Assert.That(synthBinding.UnknownNames, Is.Empty, "the synth's binding left the overlay's controls alone");
        }
    }
}
