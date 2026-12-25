// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.12, M15), on the pattern of SubtractiveTouchSurfaceTests.cs.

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
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// <see cref="WavetableTouchSurface"/> and its mapping (phase 5, M15): the mapping offline, then
    /// touches made on a pad (through its entry points, as its pointer handlers call them) playing a
    /// live wavetable instrument, read back from the voices' published state: pitch, pan and level
    /// as the synth's surface, the table position from the height, the pressure as note Y once a
    /// device reports one, the cycles drawn at the voices' positions. The pointer route and the
    /// switch are checked by the scene test. Run the live one with the machine unlocked.
    /// </summary>
    public class WavetableTouchSurfaceTests
    {
        const float PadWidth = 800f, PadHeight = 400f;
        static Vector2 Local(float x, float y) => new Vector2(x * PadWidth, (1f - y) * PadHeight);

        [Test] // Phase 5, M15
        public void HeightIsThePositionAndTheRestIsTheSynthsMapping()
        {
            WavetableTouchMapping m = WavetableTouchMapping.Default;
            SynthTouchMapping s = SynthTouchMapping.Default;
            Vector2 start = new Vector2(0.31f, 0.5f);
            Assert.That(m.StartNote(start), Is.EqualTo(s.StartNote(start)), "the same start note as the synth's surface");
            Assert.That(m.Map(start, new Vector2(0.5f, 1f), 0f).position, Is.EqualTo(0.5f), "top: half a table up");
            Assert.That(m.Map(start, new Vector2(0.5f, 0f), 0f).position, Is.EqualTo(-0.5f), "bottom: half a table down");
            Assert.That(m.Map(start, new Vector2(0.5f, 0.5f), 0f).position, Is.EqualTo(0f), "middle: the patch's");
            foreach (var (p, speed) in new[] { (new Vector2(0.35f, 0.2f), 0f), (new Vector2(0.9f, 0.7f), 0.75f), (new Vector2(0f, 0.5f), 9f) })
            {
                WavetableTouchOffsets w = m.Map(start, p, speed);
                TouchOffsets o = s.Map(start, p, speed);
                Assert.That((w.pitch, w.level, w.pan), Is.EqualTo((o.pitch, o.level, o.pan)), Inv($"pitch, level and pan at {p} as the synth's"));
            }
            Assert.That(m.pressureToNoteY, Is.True);
        }

        /// <summary>Calls the surface's update once per frame.</summary>
        sealed class SurfaceDriver : MonoBehaviour
        {
            [System.NonSerialized] public WavetableTouchSurface surface;
            void Update() => surface?.Update();
        }

        static bool Voice(VoiceState[] voices, int n, int id, out VoiceState v)
        {
            for (int i = 0; i < n; i++)
                if (voices[i].voiceId == id) { v = voices[i]; return true; }
            v = default;
            return false;
        }

        /// <summary>
        /// Three touches give three voices with the pitches, pans, levels and table positions the
        /// mapping says; moving one up moves only its voice's position; a touch whose device reports
        /// a pressure sends it as note Y (routed here to oscillator 1's position, 0.2 a unit of Y),
        /// one that reports none sends no note Y; the layer draws a cycle per touch at its voice's
        /// position; lifting a touch ends only its voice.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // Phase 5, M15
        public IEnumerator TouchesAreVoicesWithThePositionFromTheHeight()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Wavetable");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<WavetableSynthGenerator>();
            synth.tables = WavetableHostTests.FactorySet("Basics", "Vowels");
            SynthPatch patch = synth.initialPatch;
            void Set(W parameter, float value) => patch.SetEntry(parameter.ToString(), WavetableParameters.Spec(parameter).Clamp(value));
            Set(W.Osc1Table, 1f);
            Set(W.Osc1Position, 0.5f);
            Set(W.Route1Source, (int)WavetableSource.NoteY);
            Set(W.Route1Destination, (int)WavetableDestination.Osc1Position);
            Set(W.Route1Amount, 0.2f);
            Set(W.MasterGainDb, -24f);
            go.SetActive(true);
            yield return LiveSynth.WaitRealtime(0.5f);

            var pad = new TouchPad();
            pad.Model.Width = PadWidth;
            pad.Model.Height = PadHeight;
            var surface = new WavetableTouchSurface(synth, pad, WavetableTouchMapping.Default);
            go.AddComponent<SurfaceDriver>().surface = surface;
            WavetableTouchMapping m = surface.Mapping;

            Vector2[] places = { new Vector2(0.3f, 0.8f), new Vector2(0.7f, 0.2f), new Vector2(0.5f, 0.5f) };
            pad.Press(1, Local(places[0].x, places[0].y));
            pad.Press(2, Local(places[1].x, places[1].y));
            pad.Press(3, Local(places[2].x, places[2].y), 0.4f);
            yield return LiveSynth.WaitRealtime(0.5f);

            var voices = new VoiceState[WavetableSynth.SlotCount];
            int n = synth.ReadVoices(voices);
            int[] ids = Enumerable.Range(1, 3).Select(p => surface.VoiceIds.TryGetValue(p, out int id) ? id : -1).ToArray();
            var first = new VoiceState[3];
            var report = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                Assert.That(ids[i], Is.GreaterThan(0), $"touch {i + 1} has no voice");
                Assert.That(Voice(voices, n, ids[i], out first[i]), Is.True, $"touch {i + 1}'s voice is not published");
                Assert.That(first[i].stage, Is.Not.EqualTo(EnvelopeStage.Idle), $"touch {i + 1} sounds");
                WavetableTouchOffsets o = m.Map(places[i], places[i], 0f);
                Assert.That(first[i].soundingPitch, Is.EqualTo(m.StartNote(places[i])).Within(0.01f), $"touch {i + 1}: pitch");
                Assert.That(first[i].pan, Is.EqualTo(o.pan).Within(0.01f), $"touch {i + 1}: pan");
                Assert.That(synth.TryGetVoiceOffset(ids[i], (int)WavetableDestination.Level, out float level), Is.True);
                Assert.That(level, Is.EqualTo(-0.5f).Within(0.01f), $"touch {i + 1}: a still touch at half gain");
                Assert.That(synth.TryGetVoiceOffset(ids[i], (int)WavetableDestination.Position, out float position), Is.True);
                Assert.That(position, Is.EqualTo(o.position).Within(1e-4f), $"touch {i + 1}: position offset");
                report.Add(Inv($"touch {i + 1}: pitch {first[i].soundingPitch:F2}, pan {first[i].pan:F3}, position offset {position:F3}, published position {first[i].position:F3}"));
            }
            Assert.That(ids.Distinct().Count(), Is.EqualTo(3));
            // Published positions: the patch's 0.5, plus the offset, plus note Y's route on touch 3 only.
            Assert.That(first[0].position, Is.EqualTo(0.8f).Within(0.01f), "touch 1: 0.5 + 0.3");
            Assert.That(first[1].position, Is.EqualTo(0.2f).Within(0.01f), "touch 2: 0.5 - 0.3");
            Assert.That(first[2].position, Is.EqualTo(0.5f + 0.2f * 0.4f).Within(0.01f), "touch 3: pressure 0.4 as note Y, 0.2 a unit");

            // The cycles: one per touch, at its voice's published position, on oscillator 1's table.
            Assert.That(surface.Cycles.HasTable, Is.True, "the layer has oscillator 1's table");
            Assert.That(surface.Cycles.Count, Is.EqualTo(3));
            var drawn = Enumerable.Range(0, 3).Select(k => surface.Cycles.PositionAt(k)).OrderBy(p => p).ToArray();
            var published = first.Select(v => v.position).OrderBy(p => p).ToArray();
            for (int k = 0; k < 3; k++) Assert.That(drawn[k], Is.EqualTo(published[k]).Within(0.05f), "a cycle drawn at a voice's position");

            // Touch 1 moves up to the top: only its position moves.
            pad.Move(1, Local(places[0].x, 1f));
            yield return LiveSynth.WaitRealtime(0.5f);
            n = synth.ReadVoices(voices);
            var after = new VoiceState[3];
            for (int i = 0; i < 3; i++) Assert.That(Voice(voices, n, ids[i], out after[i]), Is.True);
            Assert.That(after[0].position, Is.EqualTo(1f).Within(0.01f), "touch 1 at the top: 0.5 + 0.5");
            Assert.That(after[1].position, Is.EqualTo(first[1].position).Within(1e-3f), "touch 2 kept its position");
            Assert.That(after[2].position, Is.EqualTo(first[2].position).Within(1e-3f), "touch 3 kept its position");

            // Touch 2 lifts: only its voice ends.
            pad.Release(2);
            yield return LiveSynth.WaitRealtime(0.3f);
            n = synth.ReadVoices(voices);
            bool secondGone = !Voice(voices, n, ids[1], out VoiceState v1) || v1.stage == EnvelopeStage.Idle || v1.stage == EnvelopeStage.Release;
            bool othersSound = Voice(voices, n, ids[0], out VoiceState v0) && v0.stage != EnvelopeStage.Release && v0.stage != EnvelopeStage.Idle
                               && Voice(voices, n, ids[2], out VoiceState v2) && v2.stage != EnvelopeStage.Release && v2.stage != EnvelopeStage.Idle;
            pad.ReleaseAll();
            yield return null;
            int left = surface.VoiceIds.Count;
            surface.Dispose();
            bool layerGone = surface.Cycles.parent == null;
            Object.Destroy(go);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P5M15 wavetable touch surface: {string.Join("; ", report)}; touch 1 at the top: position {after[0].position:F3}"));
            Assert.That(secondGone, Is.True, "touch 2's voice ended");
            Assert.That(othersSound, Is.True, "touches 1 and 3 still sound");
            Assert.That(left, Is.EqualTo(0), "every voice forgotten when its touch ends");
            Assert.That(layerGone, Is.True, "the cycle layer leaves the pad with the surface");
        }
    }
}
