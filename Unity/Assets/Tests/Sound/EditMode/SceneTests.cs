// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M3).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Probe;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Unity.Scripting.LifecycleManagement;
using Sonosthesia.Sound.Editor;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Opens each demo scene, enters Play Mode and checks that it works (phase 3 plan M3): no
    /// error logged; a synth reports blocks and a note started through its keyboard makes an
    /// active voice; a panel has a size and binds every stored parameter once; the probe
    /// produces blocks. The scenes are the ones <c>Assets/Editor/SoundSceneBuilders.cs</c> makes.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class SceneTests
    {
        const int SettleFrames = 60;

        readonly List<string> _errors = new List<string>();

        void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                lock (_errors) _errors.Add(type + ": " + condition);
        }

        ExceptionDispatchInfo _failure;

        // Each test: Open, yield EnterPlayMode, yield Check, yield ExitPlayMode, Close. EnterPlayMode
        // and ExitPlayMode act only when the test's own enumerator yields them; Check holds a
        // failed check until Play Mode is left, so a failure does not leave the Editor playing.

        void Open(string scene)
        {
            _errors.Clear();
            _failure = null;
            EditorSceneManager.OpenScene(SoundFolders.Scene(scene), OpenSceneMode.Single);
            Application.logMessageReceivedThreaded += OnLog;
        }

        /// <summary>Waits <see cref="SettleFrames"/> frames, then runs the checks, nested enumerators included, keeping the first failure.</summary>
        IEnumerator Check(Func<IEnumerator> checks)
        {
            for (int i = 0; i < SettleFrames; i++) yield return null;
            var stack = new Stack<IEnumerator>();
            stack.Push(checks());
            while (stack.Count > 0)
            {
                bool more;
                try { more = stack.Peek().MoveNext(); }
                catch (Exception e)
                {
                    _failure = ExceptionDispatchInfo.Capture(e);
                    yield break;
                }
                if (!more) stack.Pop();
                else if (stack.Peek().Current is IEnumerator nested) stack.Push(nested);
                else yield return stack.Peek().Current;
            }
        }

        void Close(string scene)
        {
            Application.logMessageReceivedThreaded -= OnLog;
            LiveSynth.OpenEmptyScene();
            _failure?.Throw();
            lock (_errors) Assert.That(_errors, Is.Empty, scene + " logged errors");
        }

        [TearDown]
        public void TearDown() => Application.logMessageReceivedThreaded -= OnLog;

        static IEnumerator AssertBlocksRise(Func<long> blocks, string what)
        {
            // The audio output may start some frames after Play Mode does.
            float start = Time.realtimeSinceStartup;
            while (blocks() <= 0 && Time.realtimeSinceStartup - start < 5f) yield return null;
            long first = blocks();
            Assert.That(first, Is.GreaterThan(0), what + " reported no block in 5 s");
            yield return LiveSynth.WaitRealtime(0.25f);
            Assert.That(blocks(), Is.GreaterThan(first), what + " stopped reporting blocks");
        }

        static IEnumerator AssertNoteSounds(NoteSynthGeneratorBase synth, int voiceId, string how)
        {
            Assert.That(voiceId, Is.GreaterThan(0), how + " did not start a note");
            var voices = new VoiceState[64];
            float start = Time.realtimeSinceStartup;
            int read = 0;
            while (Time.realtimeSinceStartup - start < 1f)
            {
                read = synth.ReadVoices(voices);
                for (int i = 0; i < read; i++)
                    if (voices[i].voiceId == voiceId && voices[i].stage != EnvelopeStage.Idle) yield break;
                yield return null;
            }
            SynthReport report = synth.LatestReport;
            string seen = string.Join(", ", voices.Take(read).Where(v => v.voiceId != 0).Select(v => v.voiceId + " " + v.stage));
            Assert.Fail(how + ": voice " + voiceId + " never became active (slots read " + read + ": " + seen + "; events late " +
                        report.eventsLate + ", dropped " + report.eventsDropped + ", blocks " + report.blockCounter + ")");
        }

        /// <summary>The panels of the scene have a size, and between them bind every stored parameter once.</summary>
        static void AssertPanels(SubtractiveSynthPanel[] panels, string scene)
        {
            Assert.That(panels, Is.Not.Empty, scene + " has no panel");
            var bound = new List<SubtractiveParam>();
            foreach (SubtractiveSynthPanel panel in panels)
            {
                Assert.That(panel.Root, Is.Not.Null, panel.name + " has no root");
                Rect r = panel.Root.layout;
                Assert.That(r.width > 0f && r.height > 0f, Is.True, FormattableString.Invariant($"{panel.name} root is {r.width} x {r.height}"));
                Assert.That(panel.Binding, Is.Not.Null, panel.name + " is not bound");
                Assert.That(panel.Binding.UnknownNames, Is.Empty, panel.name + " names unknown parameters");
                bound.AddRange(panel.Binding.BoundParameters);
                // Every note slot has a lamp, the spare slot included (phase 3, M11).
                foreach (VoiceLamps lamps in panel.Root.Query<VoiceLamps>().ToList())
                    Assert.That(lamps.count, Is.EqualTo(SubtractiveSynth.SlotCount), panel.name + " voice lamps");
            }
            for (int i = 0; i < SubtractiveParameters.Count; i++)
            {
                var p = (SubtractiveParam)i;
                Assert.That(bound.Count(b => b == p), Is.EqualTo(SubtractiveParameters.Info(p).persist ? 1 : 0), scene + " binding of " + p);
            }
        }

        /// <summary>Presses the lowest key of the panel's on-screen keyboard as a pointer would, through its model.</summary>
        static IEnumerator PressKey(SubtractiveSynthPanel[] panels, SubtractiveSynthGenerator synth)
        {
            SubtractiveSynthPanel panel = panels.FirstOrDefault(p => p.KeyboardInput != null);
            Assert.That(panel, Is.Not.Null, "no panel shows a keyboard");
            var keyboard = panel.Root.Q<PianoKeyboard>("keyboard");
            Assert.That(keyboard, Is.Not.Null, "the keyboard panel has no keyboard");
            Rect key = keyboard.Model.KeyRect(keyboard.Model.LowestNote);
            Assert.That(key.width > 0f && key.height > 0f, Is.True, "the keyboard has no size");
            const int pointer = 7;
            NoteInstance instance = keyboard.Press(pointer, new Vector2(key.center.x, key.yMin + key.height * 0.9f));
            Assert.That(instance, Is.Not.Null, "the press hit no key");
            Assert.That(panel.KeyboardInput.VoiceIds.TryGetValue(instance, out int id), Is.True, "the press started no note");
            yield return AssertNoteSounds(synth, id, "the on-screen keyboard");
            keyboard.Release(pointer);
        }

        static IEnumerator CheckSynthScene(string scene)
        {
            SubtractiveSynthGenerator synth = Object.FindAnyObjectByType<SubtractiveSynthGenerator>();
            Assert.That(synth, Is.Not.Null, scene + " has no synth");
            yield return AssertBlocksRise(() => synth.LatestReport.blockCounter, scene + "'s synth");
            SubtractiveSynthPanel[] panels = Object.FindObjectsByType<SubtractiveSynthPanel>();
            AssertPanels(panels, scene);
            yield return PressKey(panels, synth);
        }


        static IEnumerator CheckSubtractiveSynth()
        {
            SubtractiveSynthGenerator synth = Object.FindAnyObjectByType<SubtractiveSynthGenerator>();
            Assert.That(synth, Is.Not.Null, "no synth");
            yield return AssertBlocksRise(() => synth.LatestReport.blockCounter, "the synth");
            // No on-screen keyboard here, and the computer keyboard needs a key press: the note
            // is started through the generator, as the keyboard input would.
            int id = synth.NoteOn(60, 0.8f);
            yield return AssertNoteSounds(synth, id, "NoteOn");
            synth.NoteOff(id);
        }

        static IEnumerator CheckProbe()
        {
            ProbeGenerator probe = Object.FindAnyObjectByType<ProbeGenerator>();
            Assert.That(probe, Is.Not.Null, "no probe");
            yield return AssertBlocksRise(() => probe.TryQuery(out ProbeQuery q) ? q.latest.blockCounter : 0, "the probe");
        }

        static IEnumerator CheckControlGallery()
        {
            Assert.That(Object.FindAnyObjectByType<SubtractiveSynthGenerator>(), Is.Null, "the gallery has a synth");
            var renderer = Object.FindAnyObjectByType<PanelRenderer>();
            Assert.That(renderer, Is.Not.Null, "no panel");
            // The renderer gives its root only to its reload callbacks, which ran before the test
            // could register one; the test reads its internal property instead (Unity 6000.7).
            var property = typeof(PanelRenderer).GetProperty("rootVisualElement",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assert.That(property, Is.Not.Null, "PanelRenderer.rootVisualElement is gone: find another way to the root");
            var root = property.GetValue(renderer) as VisualElement;
            Assert.That(root, Is.Not.Null, "the panel has no root");
            Assert.That(root.layout.width > 0f && root.layout.height > 0f, Is.True,
                FormattableString.Invariant($"the gallery root is {root.layout.width} x {root.layout.height}"));
            Knob knob = root.Q<Knob>();
            Assert.That(knob, Is.Not.Null, "the gallery shows no knob");
            Assert.That(knob.layout.width > 0f && knob.layout.height > 0f, Is.True, "the gallery's knob has no size");
            // Phase 5, M12: the wavetable instrument's three controls, laid out and fed.
            foreach (VisualElement control in new VisualElement[] { root.Q<WavetableView>(), root.Q<BreakpointEditor>(), root.Q<StepEditor>() })
            {
                Assert.That(control, Is.Not.Null, "the gallery lacks one of the wavetable controls");
                Assert.That(control.layout.width > 1f && control.layout.height > 1f, Is.True, control.GetType().Name + " has no size");
            }
            Assert.That(root.Q<WavetableView>().Model.FrameCount, Is.EqualTo(32), "the gallery gave the view its table");
            Assert.That(root.Q<BreakpointEditor>().Model.Count, Is.EqualTo(5), "the UXML's points");
            Assert.That((root.Q<BreakpointEditor>().Model.LoopStart, root.Q<BreakpointEditor>().Model.LoopEnd, root.Q<BreakpointEditor>().Model.Sustain), Is.EqualTo((2, 3, 3)));
            Assert.That(root.Q<StepEditor>().Model.Count, Is.EqualTo(16));
            yield break;
        }

        static void SendTouch<T>(VisualElement target, int finger, Vector2 panelPosition, TouchPhase phase)
            where T : PointerEventBase<T>, new()
        {
            var touch = new Touch
            {
                fingerId = finger, position = panelPosition, phase = phase, pressure = 1f, maximumPossiblePressure = 1f,
                type = TouchType.Direct, tapCount = 1,
            };
            using T e = PointerEventBase<T>.GetPooled(touch, EventModifiers.None);
            e.target = target;
            target.SendEvent(e);
        }

        /// <summary>
        /// TouchSurface (phase 4, M10): the synth runs; the panel made a touch surface; the pad
        /// takes most of the height; three touches sent through the pad as pointer events become
        /// three sounding voices, and lifting them ends them. Since M14, the resonator
        /// too: chosen by the switch, a dragged touch scrapes and a tap strikes, its parameters open
        /// in the overlay, and the synth has the pad again when chosen.
        /// </summary>
        static IEnumerator CheckTouchSurface()
        {
            SubtractiveSynthGenerator synth = Object.FindAnyObjectByType<SubtractiveSynthGenerator>();
            Assert.That(synth, Is.Not.Null, "no synth");
            yield return AssertBlocksRise(() => synth.LatestReport.blockCounter, "the synth");
            SubtractiveSynthPanel panel = Object.FindAnyObjectByType<SubtractiveSynthPanel>();
            Assert.That(panel, Is.Not.Null, "no panel");
            Assert.That(panel.TouchSurface, Is.Not.Null, "the panel made no touch surface");
            Assert.That(panel.Binding.UnknownNames, Is.Empty);
            TouchPad pad = panel.TouchSurface.Pad;
            float rootHeight = panel.Root.layout.height, padHeight = pad.layout.height;
            Assert.That(padHeight, Is.GreaterThanOrEqualTo(0.8f * rootHeight),
                FormattableString.Invariant($"the pad is {padHeight} of {rootHeight} high"));

            Vector2[] places = { new Vector2(0.2f, 0.3f), new Vector2(0.5f, 0.7f), new Vector2(0.8f, 0.5f) };
            Vector2 Panel(Vector2 p) => pad.LocalToWorld(new Vector2(p.x * pad.layout.width, (1f - p.y) * pad.layout.height));
            for (int i = 0; i < places.Length; i++) SendTouch<PointerDownEvent>(pad, i, Panel(places[i]), TouchPhase.Began);
            var ids = new List<int>();
            for (int i = 0; i < places.Length; i++)
            {
                Assert.That(panel.TouchSurface.VoiceIds.TryGetValue(PointerId.touchPointerIdBase + i, out int id), Is.True, $"touch {i} started no voice");
                ids.Add(id);
            }
            Assert.That(ids.Distinct().Count(), Is.EqualTo(3));
            foreach (int id in ids) yield return AssertNoteSounds(synth, id, "a touch on the pad");
            for (int i = 0; i < places.Length; i++) SendTouch<PointerUpEvent>(pad, i, Panel(places[i]), TouchPhase.Ended);
            Assert.That(panel.TouchSurface.VoiceIds, Is.Empty, "lifting the touches ended their voices");
            yield return LiveSynth.WaitRealtime(1.5f);
            var voices = new VoiceState[SubtractiveSynth.SlotCount];
            int n = synth.ReadVoices(voices);
            for (int i = 0; i < n; i++)
                Assert.That(ids.Contains(voices[i].voiceId) && voices[i].stage != EnvelopeStage.Idle, Is.False, $"voice {voices[i].voiceId} still sounds 1.5 s after its touch lifted");

            // The resonator (phase 4, M14): the switch gives the pad to it; a dragged touch scrapes,
            // a tap strikes; its parameters open as an overlay; switching back ends its contacts.
            ResonatorGenerator resonator = Object.FindAnyObjectByType<ResonatorGenerator>();
            Assert.That(resonator, Is.Not.Null, "no resonator");
            yield return AssertBlocksRise(() => resonator.LatestReport.blockCounter, "the resonator");
            TouchInstrumentSwitch instruments = panel.InstrumentSwitch;
            Assert.That(instruments, Is.Not.Null, "the panel made no instrument switch");
            Assert.That(instruments.Current, Is.EqualTo(TouchInstrument.Synth));
            instruments.Choose(TouchInstrument.Resonator);
            Assert.That(panel.TouchSurface, Is.Null, "the synth's surface was let go");
            ResonatorTouchSurface scraper = instruments.ResonatorSurface;
            Assert.That(scraper, Is.Not.Null);
            Assert.That(scraper.Pad, Is.SameAs(pad));

            int finger = 5, pointer = PointerId.touchPointerIdBase + finger;
            SendTouch<PointerDownEvent>(pad, finger, Panel(new Vector2(0.2f, 0.6f)), TouchPhase.Began);
            float peak = 0f;
            for (int frame = 0; frame <= 60; frame++)
            {
                yield return null;
                SendTouch<PointerMoveEvent>(pad, finger, Panel(new Vector2(0.2f + 0.6f * frame / 60f, 0.6f)), TouchPhase.Moved);
                peak = Mathf.Max(peak, resonator.LatestReport.peak);
            }
            Assert.That(scraper.ContactIds.ContainsKey(pointer), Is.True, "a dragged touch made no contact");
            Assert.That(resonator.ContactCount, Is.EqualTo(1));
            Assert.That(peak, Is.GreaterThan(1e-4f), "scraping made no sound");
            Assert.That(pad.WaveCount, Is.EqualTo(ResonatorTouchSurface.WavePoints), "the pad draws the standing wave");
            SendTouch<PointerUpEvent>(pad, finger, Panel(new Vector2(0.8f, 0.6f)), TouchPhase.Ended);
            Assert.That(scraper.ContactIds, Is.Empty, "lifting ended the contact");
            Assert.That(resonator.ContactCount, Is.EqualTo(0));

            // A tap: down and up in the same frame.
            SendTouch<PointerDownEvent>(pad, finger, Panel(new Vector2(0.4f, 0.5f)), TouchPhase.Began);
            SendTouch<PointerUpEvent>(pad, finger, Panel(new Vector2(0.4f, 0.5f)), TouchPhase.Ended);
            Assert.That(scraper.StrikesSent, Is.EqualTo(1), "a tap is a strike");
            Assert.That(resonator.ContactCount, Is.EqualTo(0), "and no contact");

            instruments.OpenParameters();
            Assert.That(instruments.OverlayOpen, Is.True);
            Assert.That(instruments.OverlayBinding.UnknownNames, Is.Empty);
            for (int p = 0; p < ResonatorParameters.Count; p++)
                Assert.That(instruments.OverlayBinding.BoundParameters.Count(b => b == (ResonatorParam)p), Is.EqualTo(1), ((ResonatorParam)p).ToString());
            Assert.That(instruments.Back(), Is.True);
            Assert.That(instruments.OverlayOpen, Is.False);

            // The wavetable instrument (phase 5, M15): the switch gives the pad to it; two touches
            // are two sounding voices with their own positions, a cycle drawn at each; its band
            // group binds the patch's first four macros; switching away ends its touches.
            WavetableSynthGenerator wavetable = Object.FindAnyObjectByType<WavetableSynthGenerator>();
            Assert.That(wavetable, Is.Not.Null, "no wavetable instrument");
            yield return AssertBlocksRise(() => wavetable.LatestReport.blockCounter, "the wavetable instrument");
            Assert.That(instruments.HasWavetable, Is.True);
            instruments.Choose(TouchInstrument.Wavetable);
            Assert.That(instruments.Current, Is.EqualTo(TouchInstrument.Wavetable));
            Assert.That(instruments.ResonatorSurface, Is.Null, "the resonator's surface was let go");
            WavetableTouchSurface waves = instruments.WavetableSurface;
            Assert.That(waves, Is.Not.Null);
            Assert.That(waves.Pad, Is.SameAs(pad));
            Assert.That(instruments.WavetableBinding.UnknownNames, Is.Empty);
            if (!panel.Root.ClassListContains("synth-touch--compact") && panel.Root.Q(className: "synth-touch--compact") == null)
            {
                Assert.That(instruments.WavetableBinding.BoundParameters, Is.EqualTo(new[] { WavetableParam.Macro1, WavetableParam.Macro2, WavetableParam.Macro3, WavetableParam.Macro4 }),
                    "the band binds the first four macros");
                Knob macro = panel.Root.Q("wavetableGroup").Q<Knob>("Macro1");
                Assert.That(macro.label, Is.EqualTo(wavetable.GetMacroName(0)), "named by the patch");
                Assert.That(panel.Binding.BoundParameters, Is.Empty, "the synth's binding left the wavetable's macros alone (the band has no synth knob)");
            }
            var wavePlaces = new[] { new Vector2(0.3f, 0.8f), new Vector2(0.7f, 0.2f) };
            for (int i = 0; i < wavePlaces.Length; i++) SendTouch<PointerDownEvent>(pad, 6 + i, Panel(wavePlaces[i]), TouchPhase.Began);
            var waveIds = new List<int>();
            for (int i = 0; i < wavePlaces.Length; i++)
            {
                Assert.That(waves.VoiceIds.TryGetValue(PointerId.touchPointerIdBase + 6 + i, out int id), Is.True, $"wavetable touch {i} started no voice");
                waveIds.Add(id);
            }
            Assert.That(waveIds.Distinct().Count(), Is.EqualTo(2));
            foreach (int id in waveIds) yield return AssertNoteSounds(wavetable, id, "a touch on the pad, wavetable");
            Assert.That(wavetable.TryGetVoiceOffset(waveIds[0], (int)WavetableDestination.Position, out float high), Is.True);
            Assert.That(wavetable.TryGetVoiceOffset(waveIds[1], (int)WavetableDestination.Position, out float low), Is.True);
            Assert.That(high, Is.GreaterThan(low), "the higher touch has the higher position");
            for (int f = 0; f < 5; f++) yield return null; // the surface reads the voices once a frame
            Assert.That(waves.Cycles.Count, Is.EqualTo(2), "a cycle drawn at each touch");
            Assert.That(waves.Cycles.HasTable, Is.True);
            // Switching away with the touches held ends their notes.
            instruments.Choose(TouchInstrument.Synth);
            Assert.That(instruments.WavetableSurface, Is.Null);
            Assert.That(waves.Cycles.parent, Is.Null, "the cycle layer left the pad");
            yield return LiveSynth.WaitRealtime(0.3f);
            var waveVoices = new VoiceState[WavetableSynth.SlotCount];
            int wn = wavetable.ReadVoices(waveVoices);
            for (int i = 0; i < wn; i++)
                if (waveIds.Contains(waveVoices[i].voiceId))
                    Assert.That(waveVoices[i].stage == EnvelopeStage.Release || waveVoices[i].stage == EnvelopeStage.Idle, Is.True,
                        $"wavetable voice {waveVoices[i].voiceId} still held after the switch");

            Assert.That(panel.TouchSurface, Is.Not.Null, "the synth has the pad again");
        }

        [UnityTest, Category("SoundLive")] // Phase 4, M10; phase 4, M14; phase 5, M15
        public IEnumerator TouchSurfaceWorks()
        {
            NeedsAGameView();
            Open("TouchSurface");
            yield return new EnterPlayMode();
            yield return Check(CheckTouchSurface);
            yield return new ExitPlayMode();
            Close("TouchSurface");
        }

        [UnityTest]
        public IEnumerator SynthPlayWorks()
        {
            Open("SynthPlay");
            yield return new EnterPlayMode();
            yield return Check(() => CheckSynthScene("SynthPlay"));
            yield return new ExitPlayMode();
            Close("SynthPlay");
        }

        /// <summary>SynthPlay with its layout forced to Compact in Play Mode (phase 3, M5): the same checks on the phone layout.</summary>
        static IEnumerator CheckSynthPlayCompact()
        {
            SynthLayoutChooser chooser = Object.FindAnyObjectByType<SynthLayoutChooser>();
            Assert.That(chooser, Is.Not.Null, "SynthPlay has no layout chooser");
            chooser.layout = SynthLayout.Compact;
            chooser.Apply();
            Assert.That(chooser.Current, Is.EqualTo(SynthLayout.Compact));
            for (int i = 0; i < 10; i++) yield return null;
            SubtractiveSynthPanel panel = Object.FindAnyObjectByType<SubtractiveSynthPanel>();
            Assert.That(panel.Compact, Is.Not.Null, "the compact layout is not driven");
            yield return CheckSynthScene("SynthPlay (compact)");
        }

        [UnityTest]
        public IEnumerator SynthPlayCompactWorks()
        {
            Open("SynthPlay");
            yield return new EnterPlayMode();
            yield return Check(CheckSynthPlayCompact);
            yield return new ExitPlayMode();
            Close("SynthPlay");
        }

        /// <summary>The wavetable panel's pages, in order (phase 5, M13).</summary>
        static readonly string[] WavetablePages =
            { "oscillatorsPage", "filtersPage", "envelopesPage", "modulatorsPage", "routesPage", "effectsPage", "voicePage" };

        /// <summary>
        /// WavetablePlay (phase 5, M13): the synth reports blocks; the panel binds every stored
        /// parameter once with nothing in Other; the macro knobs carry the patch's names; a table
        /// chosen in the panel is sent to the instance; a key of the panel's keyboard starts a voice;
        /// every page passes the layout checks at the Game view's size (and, compact, the 9 mm targets).
        /// </summary>
        static IEnumerator CheckWavetablePlay(string scene, bool compact)
        {
            WavetableSynthGenerator synth = Object.FindAnyObjectByType<WavetableSynthGenerator>();
            Assert.That(synth, Is.Not.Null, scene + " has no wavetable synth");
            Assert.That(synth.tables, Is.Not.Null, scene + "'s synth has no table set");
            yield return AssertBlocksRise(() => synth.LatestReport.blockCounter, scene + "'s synth");
            WavetableSynthPanel panel = Object.FindAnyObjectByType<WavetableSynthPanel>();
            Assert.That(panel, Is.Not.Null, scene + " has no wavetable panel");
            Assert.That(panel.Root, Is.Not.Null, "no root");
            Rect r = panel.Root.layout;
            Assert.That(r.width > 0f && r.height > 0f, Is.True, FormattableString.Invariant($"root is {r.width} x {r.height}"));
            Assert.That(panel.Binding, Is.Not.Null, "not bound");
            Assert.That(panel.Binding.UnknownNames, Is.Empty);
            Assert.That(panel.Pages.Other, Is.Empty, "the Other section");
            for (int i = 0; i < WavetableParameters.Count; i++)
            {
                var p = (WavetableParam)i;
                Assert.That(panel.Binding.BoundParameters.Count(b => b == p), Is.EqualTo(WavetableParameters.Info(p).persist ? 1 : 0), scene + " binding of " + p);
            }
            foreach (VoiceLamps lamps in panel.Root.Query<VoiceLamps>().ToList())
                Assert.That(lamps.count, Is.EqualTo(WavetableSynth.SlotCount), "voice lamps");
            Assert.That(panel.Root.Q<Label>("patchName").text, Does.StartWith(synth.initialPatch.name), "the patch, marked when changed");
            for (int m = 0; m < WavetableParameters.Macros; m++)
            {
                string expected = synth.GetMacroName(m) ?? WavetableParameters.Info(WavetableParam.Macro1 + m).label;
                Assert.That(panel.Root.Q<Knob>((WavetableParam.Macro1 + m).ToString()).label, Is.EqualTo(expected), "macro " + (m + 1));
            }
            Assert.That(panel.PresetBar, Is.Not.Null, "the preset bar");
            if (!compact)
            {
                // The full panel has the category chooser and the audition button of M11.
                var category = panel.Root.Q<DropdownField>("presetCategory");
                Assert.That(category, Is.Not.Null, "the category chooser");
                Assert.That(category.choices.Count, Is.GreaterThan(1), "the categories of the eight patches");
                Assert.That(panel.Root.Q<Button>("presetAudition"), Is.Not.Null, "the audition button");
            }

            // A table chosen in the panel is sent to the instance.
            synth.recordEvents = true;
            synth.RecordedEvents.Clear();
            var chooser = panel.Root.Q<DropdownField>(nameof(WavetableParam.Osc1Table));
            int table = ((int)synth.GetParameterTarget(WavetableParam.Osc1Table) + 3) % synth.tables.Count;
            chooser.index = table;
            Assert.That(synth.GetParameterTarget(WavetableParam.Osc1Table), Is.EqualTo(table));
            Assert.That(synth.RecordedEvents.Any(e => e.kind == SynthEventKind.SetParameter && e.parameter == (int)WavetableParam.Osc1Table && e.value0 == table),
                Is.True, "the table choice was sent to the instance");
            synth.recordEvents = false;

            // A key of the panel's keyboard.
            var keyboard = panel.Root.Q<PianoKeyboard>("keyboard");
            Assert.That(keyboard, Is.Not.Null, "no keyboard");
            Rect key = keyboard.Model.KeyRect(keyboard.Model.LowestNote);
            Assert.That(key.width > 0f && key.height > 0f, Is.True, "the keyboard has no size");
            const int pointer = 7;
            NoteInstance instance = keyboard.Press(pointer, new Vector2(key.center.x, key.yMin + key.height * 0.9f));
            Assert.That(instance, Is.Not.Null, "the press hit no key");
            Assert.That(panel.KeyboardInput.VoiceIds.TryGetValue(instance, out int id), Is.True, "the press started no note");
            yield return AssertNoteSounds(synth, id, "the on-screen keyboard");
            keyboard.Release(pointer);

            // Every page, laid out.
            var problems = new List<string>();
            if (compact)
            {
                problems.AddRange(PanelLayoutChecks.Problems(panel.Root, phone: true).Select(p => "closed: " + p));
                panel.Compact.OpenSettings();
            }
            var tabs = panel.Pages.Root;
            VisualElement checkedRoot = compact ? panel.Root.Q(className: "synth-compact__settings") : panel.Root;
            foreach (string page in WavetablePages)
            {
                tabs.activeTab = tabs.Q<Tab>(page);
                for (int i = 0; i < 3; i++) yield return null;
                problems.AddRange(PanelLayoutChecks.Problems(checkedRoot, compact).Select(p => page + ": " + p));
            }
            if (compact) panel.Compact.CloseSettings();
            Assert.That(problems, Is.Empty, FormattableString.Invariant($"{scene} at {Screen.width} x {Screen.height}"));
        }

        /// <summary>A headless Editor has no Game view: the panels are laid out for no size, so these checks cannot pass there (phase 7, F4).</summary>
        static void NeedsAGameView()
        {
            if (Application.isBatchMode) Assert.Ignore("needs a windowed Editor: a headless one lays the panel out for no Game view");
        }

        /// <summary>
        /// Runs a check with the Game view at 1920 x 1080, then puts its size back (phase 7, F1): the
        /// full panel is laid out for a landscape window, and in a nearly square one its rows meet.
        /// </summary>
        static IEnumerator AtDesktopSize(Func<IEnumerator> check)
        {
            UnityEditor.PlayModeWindow.GetRenderingResolution(out uint oldWidth, out uint oldHeight);
            try
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "Sound scene check");
                for (int i = 0; i < 10 && (Screen.width != 1920 || Screen.height != 1080); i++) yield return null;
                yield return check();
            }
            finally
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(oldWidth, oldHeight, "Sound scene check");
            }
        }

        [UnityTest, Category("SoundLive")] // Phase 5, M13
        public IEnumerator WavetablePlayWorks()
        {
            NeedsAGameView();
            Open("WavetablePlay");
            yield return new EnterPlayMode();
            yield return Check(() => AtDesktopSize(() => CheckWavetablePlay("WavetablePlay", false)));
            yield return new ExitPlayMode();
            Close("WavetablePlay");
        }

        /// <summary>
        /// SemiModularPlay (phase 8, M15): the instrument reports blocks with its tables and samples
        /// loaded; its panel shows the patch as the diagram, opens a slot's controls beside it, and
        /// passes the layout checks on every page; every factory patch can be chosen and sounds.
        /// </summary>
        static IEnumerator CheckSemiModularPlay()
        {
            const string scene = "SemiModularPlay";
            var synth = Object.FindAnyObjectByType<SemiModularSynthGenerator>();
            Assert.That(synth, Is.Not.Null, scene + " has no instrument");
            Assert.That(synth.tables.Count, Is.EqualTo(16));
            Assert.That(synth.samples.Count, Is.EqualTo(8));
            yield return AssertBlocksRise(() => synth.LatestReport.blockCounter, scene + "'s instrument");
            var panel = Object.FindAnyObjectByType<SemiModularSynthPanel>();
            Assert.That(panel, Is.Not.Null, scene + " has no panel");
            Assert.That(panel.Binding, Is.Not.Null, "not bound");
            Assert.That(panel.Pages.Other, Is.Empty, "the Other section");
            Assert.That(panel.PresetBar, Is.Not.Null, "the preset bar");
            var diagram = panel.Root.Q<SemiModularDiagram>(SemiModularPanelLayout.DiagramName);
            Assert.That(diagram, Is.Not.Null, "no diagram");

            var keyboard = panel.Root.Q<PianoKeyboard>("keyboard");
            Rect key = keyboard.Model.KeyRect(keyboard.Model.LowestNote);
            const int pointer = 7;
            NoteInstance instance = keyboard.Press(pointer, new Vector2(key.center.x, key.yMin + key.height * 0.9f));
            Assert.That(instance, Is.Not.Null, "the press hit no key");
            Assert.That(panel.KeyboardInput.VoiceIds.TryGetValue(instance, out int id), Is.True, "the press started no note");
            yield return AssertNoteSounds(synth, id, "the on-screen keyboard");
            keyboard.Release(pointer);

            // Every page, and on the first every slot's controls.
            var problems = new List<string>();
            var tabs = panel.Pages.Root;
            foreach (Tab page in tabs.Query<Tab>().ToList())
            {
                tabs.activeTab = page;
                for (int i = 0; i < 3; i++) yield return null;
                problems.AddRange(PanelLayoutChecks.Problems(panel.Root, false).Select(p => page.name + ": " + p));
            }
            tabs.activeTab = tabs.Query<Tab>().First();
            for (int slot = 0; slot < SemiModularParameters.Slots; slot++)
            {
                panel.Binding.Choose(slot);
                for (int i = 0; i < 3; i++) yield return null;
                string name = SemiModularPatches.SlotName(slot);
                problems.AddRange(PanelLayoutChecks.Problems(panel.Root, false).Select(p => "slot " + name + ": " + p));
                Assert.That(diagram.ModuleShown(slot), Is.Not.Empty, name);
            }
            Assert.That(problems, Is.Empty, FormattableString.Invariant($"{scene} at {Screen.width} x {Screen.height}"));

            // Every patch, a note of each.
            var presets = synth.GetComponent<SynthPresets>();
            foreach (TextAsset file in presets.factoryPatches)
            {
                SynthPatch patch = SynthPatch.FromJson(file.text);
                Assert.That(synth.ApplyPatch(patch), Is.True, file.name);
                yield return null;
                int note = synth.NoteOn(48f, 0.8f);
                yield return AssertNoteSounds(synth, note, file.name);
                synth.NoteOff(note);
            }
            Assert.That(synth.LatestReport.eventsDropped, Is.Zero, "events dropped");
        }

        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 8, M15
        public IEnumerator SemiModularPlayWorks()
        {
            NeedsAGameView();
            Open("SemiModularPlay");
            yield return new EnterPlayMode();
            yield return Check(() => AtDesktopSize(CheckSemiModularPlay));
            yield return new ExitPlayMode();
            Close("SemiModularPlay");
        }

        static IEnumerator CheckWavetablePlayCompact()
        {
            SynthLayoutChooser chooser = Object.FindAnyObjectByType<SynthLayoutChooser>();
            Assert.That(chooser, Is.Not.Null, "WavetablePlay has no layout chooser");
            chooser.layout = SynthLayout.Compact;
            chooser.Apply();
            Assert.That(chooser.Current, Is.EqualTo(SynthLayout.Compact));
            for (int i = 0; i < 10; i++) yield return null;
            WavetableSynthPanel panel = Object.FindAnyObjectByType<WavetableSynthPanel>();
            Assert.That(panel.Compact, Is.Not.Null, "the compact layout is not driven");
            yield return CheckWavetablePlay("WavetablePlay (compact)", true);
        }

        [UnityTest, Category("SoundLive")] // Phase 5, M13
        public IEnumerator WavetablePlayCompactWorks()
        {
            NeedsAGameView();
            Open("WavetablePlay");
            yield return new EnterPlayMode();
            yield return Check(CheckWavetablePlayCompact);
            yield return new ExitPlayMode();
            Close("WavetablePlay");
        }

        /// <summary>The sizes of the layout checks: phase 2's desktops (DPI 0: the full panel) and phase 3's phones.</summary>
        static (int width, int height, float dpi)[] LayoutSizes => PanelLayoutChecks.Sizes;

        /// <summary>WavetablePlay's checks at each size of <see cref="LayoutSizes"/>, the Game view resized; then its size is put back.</summary>
        static IEnumerator CheckWavetablePlayAtEverySize()
        {
            UnityEditor.PlayModeWindow.GetRenderingResolution(out uint oldWidth, out uint oldHeight);
            SynthLayoutChooser chooser = Object.FindAnyObjectByType<SynthLayoutChooser>();
            try
            {
                foreach (var (width, height, dpi) in LayoutSizes)
                {
                    UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "WavetablePlay check");
                    bool phone = dpi > 0f;
                    chooser.layout = phone ? SynthLayout.Compact : SynthLayout.Full;
                    chooser.simulatedDpi = dpi;
                    for (int i = 0; i < 10 && (Screen.width != width || Screen.height != height); i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)), "the Game view did not take the size");
                    chooser.Apply();
                    for (int i = 0; i < 10; i++) yield return null;
                    yield return CheckWavetablePlay(FormattableString.Invariant($"WavetablePlay {width} x {height} at {dpi} DPI"), phone);
                }
            }
            finally
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(oldWidth, oldHeight, "WavetablePlay check");
            }
        }

        /// <summary>The layout checks at the five sizes (phase 5, M13). Explicit: it needs a windowed Editor with a Game view.</summary>
        [UnityTest, Explicit, Category("SoundLong")] // Phase 5, M13
        public IEnumerator WavetablePlayLayoutAtEverySize()
        {
            Open("WavetablePlay");
            yield return new EnterPlayMode();
            yield return Check(CheckWavetablePlayAtEverySize);
            yield return new ExitPlayMode();
            Close("WavetablePlay");
        }

        /// <summary>
        /// TouchSurface at each size of <see cref="LayoutSizes"/> with each of its three instruments
        /// chosen (phase 5, M15): the band and the pad laid out with nothing outside the panel, no
        /// overlap and, on a phone, every target 9 mm (<see cref="PanelLayoutChecks"/>).
        /// </summary>
        static IEnumerator CheckTouchSurfaceAtEverySize()
        {
            UnityEditor.PlayModeWindow.GetRenderingResolution(out uint oldWidth, out uint oldHeight);
            SynthLayoutChooser chooser = Object.FindAnyObjectByType<SynthLayoutChooser>();
            SubtractiveSynthPanel panel = Object.FindAnyObjectByType<SubtractiveSynthPanel>();
            var problems = new List<string>();
            try
            {
                foreach (var (width, height, dpi) in LayoutSizes)
                {
                    UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "TouchSurface check");
                    bool phone = dpi > 0f;
                    chooser.layout = phone ? SynthLayout.Compact : SynthLayout.Full;
                    chooser.simulatedDpi = dpi;
                    for (int i = 0; i < 10 && (Screen.width != width || Screen.height != height); i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)), "the Game view did not take the size");
                    chooser.Apply();
                    for (int i = 0; i < 10; i++) yield return null;
                    foreach (TouchInstrument instrument in new[] { TouchInstrument.Synth, TouchInstrument.Resonator, TouchInstrument.Wavetable })
                    {
                        panel.InstrumentSwitch.Choose(instrument);
                        for (int i = 0; i < 5; i++) yield return null;
                        string where = FormattableString.Invariant($"TouchSurface {width} x {height} at {dpi} DPI, {instrument}: ");
                        foreach (string p in PanelLayoutChecks.Problems(panel.Root, phone)) problems.Add(where + p);
                    }
                    panel.InstrumentSwitch.Choose(TouchInstrument.Synth);
                }
            }
            finally
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(oldWidth, oldHeight, "TouchSurface check");
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        /// <summary>The touch surface's layout at the five sizes and three instruments (phase 5, M15). Explicit: it needs a windowed Editor with a Game view.</summary>
        [UnityTest, Explicit, Category("SoundLong")] // Phase 5, M15
        public IEnumerator TouchSurfaceLayoutAtEverySize()
        {
            Open("TouchSurface");
            yield return new EnterPlayMode();
            yield return Check(CheckTouchSurfaceAtEverySize);
            yield return new ExitPlayMode();
            Close("TouchSurface");
        }

        [UnityTest]
        public IEnumerator SynthWorldSpaceWorks()
        {
            Open("SynthWorldSpace");
            yield return new EnterPlayMode();
            yield return Check(() => CheckSynthScene("SynthWorldSpace"));
            yield return new ExitPlayMode();
            Close("SynthWorldSpace");
        }

        [UnityTest]
        public IEnumerator SubtractiveSynthWorks()
        {
            Open("SubtractiveSynth");
            yield return new EnterPlayMode();
            yield return Check(CheckSubtractiveSynth);
            yield return new ExitPlayMode();
            Close("SubtractiveSynth");
        }

        [UnityTest]
        public IEnumerator ProbeWorks()
        {
            Open("Probe");
            yield return new EnterPlayMode();
            yield return Check(CheckProbe);
            yield return new ExitPlayMode();
            Close("Probe");
        }

        [UnityTest]
        public IEnumerator ControlGalleryWorks()
        {
            Open("ControlGallery");
            yield return new EnterPlayMode();
            yield return Check(CheckControlGallery);
            yield return new ExitPlayMode();
            Close("ControlGallery");
        }
    }
}
