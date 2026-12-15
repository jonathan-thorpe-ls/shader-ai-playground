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
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Opens each demo scene, enters Play Mode and checks that it works (phase 3 plan M3): no
    /// error logged; a synth reports blocks and a note started through its keyboard makes an
    /// active voice; a panel has a size and binds every stored parameter once; the probe
    /// produces blocks. The scenes are the ones <c>Assets/Editor/SoundSceneBuilders.cs</c> makes.
    /// </summary>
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
            EditorSceneManager.OpenScene("Assets/Scenes/Sound/" + scene + ".unity", OpenSceneMode.Single);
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

        static IEnumerator AssertNoteSounds(SubtractiveSynthGenerator synth, int voiceId, string how)
        {
            Assert.That(voiceId, Is.GreaterThan(0), how + " did not start a note");
            var voices = new VoiceState[64];
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 1f)
            {
                int n = synth.ReadVoices(voices);
                for (int i = 0; i < n; i++)
                    if (voices[i].voiceId == voiceId && voices[i].stage != EnvelopeStage.Idle) yield break;
                yield return null;
            }
            Assert.Fail(how + ": voice " + voiceId + " never became active");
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
            yield break;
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
