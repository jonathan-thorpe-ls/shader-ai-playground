// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Sonosthesia.Sound.Editor;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>Patch storage and the generator's events (phase 2 plan §7.2, M2).</summary>
    public unsafe class SynthPatchTests
    {
        static SubtractiveSynthGenerator MakeGenerator(out GameObject go)
        {
            go = new GameObject("Synth");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<SubtractiveSynthGenerator>();
            synth.playOnEnable = false;
            return synth;
        }

        static void AssertSamePatch(SynthPatch expected, SynthPatch actual)
        {
            Assert.That(actual.name, Is.EqualTo(expected.name));
            Assert.That(actual.formatVersion, Is.EqualTo(expected.formatVersion));
            Assert.That(actual.entries.Select(e => e.id), Is.EqualTo(expected.entries.Select(e => e.id)));
            Assert.That(actual.entries.Select(e => e.value), Is.EqualTo(expected.entries.Select(e => e.value)));
        }

        static SynthPatch SamplePatch()
        {
            SynthPatch patch = SynthPatch.CreateDefault("Sample");
            patch.Set(P.CutoffHz, 1234.5f);
            patch.Set(P.Osc2Shape, 1f);
            patch.Set(P.AmpRelease, 0.75f);
            patch.Set(P.MasterGainDb, -20f);
            return patch;
        }

        [Test]
        public void DefaultPatchHoldsEveryPersistedParameterAtItsDefault()
        {
            SynthPatch patch = SynthPatch.CreateDefault();
            Assert.That(patch.entries.Count, Is.EqualTo(SubtractiveParameters.Count - 2), "every parameter but the two performance wheels");
            Assert.That(patch.entries.Any(e => e.id == nameof(P.PitchBendSemitones) || e.id == nameof(P.ModWheel)), Is.False);
            float[] values = patch.Resolve(out int unknown);
            Assert.That(unknown, Is.EqualTo(0));
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                Assert.That(values[p], Is.EqualTo(SubtractiveParameters.Spec((P)p).defaultValue), $"{(P)p}");
        }

        [Test]
        public void PatchSurvivesJson()
        {
            SynthPatch patch = SamplePatch();
            string json = patch.ToJson();
            Assert.That(json, Does.Contain("\"CutoffHz\""));
            AssertSamePatch(patch, SynthPatch.FromJson(json));
        }

        [Test]
        public void PatchSurvivesUnitySerialisation()
        {
            SubtractiveSynthGenerator synth = MakeGenerator(out GameObject go);
            try
            {
                synth.initialPatch = SamplePatch();
                GameObject copy = Object.Instantiate(go);
                try { AssertSamePatch(synth.initialPatch, copy.GetComponent<SubtractiveSynthGenerator>().initialPatch); }
                finally { Object.DestroyImmediate(copy); }
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MissingEntriesTakeDefaultsAndUnknownEntriesAreCounted()
        {
            var patch = new SynthPatch { name = "Old" };
            patch.entries.Add(new PatchEntry(nameof(P.CutoffHz), 1000f));
            patch.entries.Add(new PatchEntry("RemovedParameter", 3f));
            patch.entries.Add(new PatchEntry(nameof(P.PitchBendSemitones), 2f));   // a performance value: never stored
            patch.entries.Add(new PatchEntry(nameof(P.Resonance), 7f));            // clamped to the range
            float[] values = patch.Resolve(out int unknown);
            Assert.That(unknown, Is.EqualTo(2));
            Assert.That(values[(int)P.CutoffHz], Is.EqualTo(1000f));
            Assert.That(values[(int)P.Resonance], Is.EqualTo(1f));
            Assert.That(values[(int)P.PitchBendSemitones], Is.EqualTo(0f));
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if ((P)p != P.CutoffHz && (P)p != P.Resonance)
                    Assert.That(values[p], Is.EqualTo(SubtractiveParameters.Spec((P)p).defaultValue), $"{(P)p}");
        }

        [Test]
        public void SetParameterWithoutAnInstanceWritesTheInitialPatchAndRaisesOneEvent()
        {
            SubtractiveSynthGenerator synth = MakeGenerator(out GameObject go);
            try
            {
                var changes = new List<(P, float)>();
                synth.ParameterChanged += (p, v) => changes.Add((p, v));
                synth.SetParameter(P.CutoffHz, 800f);
                synth.SetParameter(P.Resonance, 5f);
                synth.SetParameter(P.PitchBendSemitones, 1f);
                Assert.That(changes, Is.EqualTo(new[] { (P.CutoffHz, 800f), (P.Resonance, 1f), (P.PitchBendSemitones, 1f) }));
                Assert.That(synth.initialPatch.TryGet(P.CutoffHz, out float cutoff) && cutoff == 800f);
                Assert.That(synth.initialPatch.TryGet(P.Resonance, out float resonance) && resonance == 1f);
                Assert.That(synth.initialPatch.TryGet(P.PitchBendSemitones, out _), Is.False, "a performance value was stored");
                Assert.That(synth.GetParameterTarget(P.CutoffHz), Is.EqualTo(800f));
                Assert.That(synth.GetParameterTarget(P.PitchBendSemitones), Is.EqualTo(1f));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ApplyPatchSetsEveryPersistedParameterOnceAndCaptureReadsThemBack()
        {
            SubtractiveSynthGenerator synth = MakeGenerator(out GameObject go);
            try
            {
                var changes = new List<P>();
                synth.ParameterChanged += (p, v) => changes.Add(p);
                SynthPatch sample = SamplePatch();
                synth.ApplyPatch(sample);
                var persisted = Enumerable.Range(0, SubtractiveParameters.Count).Select(p => (P)p).Where(p => p != P.PitchBendSemitones && p != P.ModWheel);
                Assert.That(changes, Is.EqualTo(persisted));
                Assert.That(synth.initialPatch.name, Is.EqualTo("Sample"));
                AssertSamePatch(sample, synth.CapturePatch("Sample"));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void InitialPatchWrittenDirectlyIsWhatTheTargetsReport()
        {
            SubtractiveSynthGenerator synth = MakeGenerator(out GameObject go);
            try
            {
                Assert.That(synth.GetParameterTarget(P.CutoffHz), Is.EqualTo(4000f));
                synth.initialPatch.Set(P.CutoffHz, 900f);
                Assert.That(synth.GetParameterTarget(P.CutoffHz), Is.EqualTo(900f));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator NoteEventsFireOncePerCall()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, _) = LiveSynth.Create(false);
            var log = new List<string>();
            synth.NoteStarted += (id, pitch, velocity) => log.Add(FormattableString.Invariant($"start {id} {pitch} {velocity}"));
            synth.NoteEnded += id => log.Add($"end {id}");
            synth.AllNotesEnded += () => log.Add("all");
            synth.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"param {p} {v}"));
            yield return LiveSynth.WaitRealtime(0.3f);
            int a = synth.NoteOn(60f, 0.5f);
            int b = synth.NoteOn(60f, 0.25f);
            synth.NoteOff(a);
            synth.SetParameter(P.CutoffHz, 2000f);
            synth.AllNotesOff();
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(a, Is.GreaterThan(0));
            Assert.That(b, Is.Not.EqualTo(a));
            Assert.That(log, Is.EqualTo(new[] { $"start {a} 60 0.5", $"start {b} 60 0.25", $"end {a}", "param CutoffHz 2000", "all" }));
        }

        /// <summary>Phase 1 values of the scene's generator, read from its fields before the migration (2026-12-12).</summary>
        static float[] Phase1SceneValues() => new[]
        {
            0f, 1f, 0f, 0f, 0f, 0f, 0.5f, 0f, 0f, 4000f, 0f, 0f, 0f, 0.005f, 0.2f, 0.8f, 0.2f, 0.005f, 0.3f, 0f, 0.2f, 5f, 0f, 0f, 0f, 0f, -12f,
        };

        /// <summary>One loop of a sequence input's notes and parameter changes from frame 0, ordered as the component orders them.</summary>
        internal static List<SynthEvent> LoopEvents(SequenceSynthInput sequence, int sampleRate)
        {
            long Frame(float seconds) => (long)Math.Round(seconds * sampleRate);
            var timed = new List<(long frame, int kind, int order, SynthEvent e)>();
            int order = 0;
            for (int i = 0; i < sequence.notes.Count; i++)
            {
                SequenceNote n = sequence.notes[i];
                int id = i + 1;
                timed.Add((Frame(n.start), 2, order++, SynthEvent.NoteOn(Frame(n.start), id, n.pitch, n.velocity)));
                timed.Add((Frame(n.start + n.duration), 0, order++, SynthEvent.NoteOff(Frame(n.start + n.duration), id)));
            }
            foreach (SequenceParameter s in sequence.parameters)
                timed.Add((Frame(s.time), 1, order++, SynthEvent.SetParameter(Frame(s.time), s.parameter, s.value)));
            return timed.OrderBy(t => t.frame).ThenBy(t => t.kind).ThenBy(t => t.order).Select(t => t.e).ToList();
        }

        static float[] Render(float[] initial, uint seed, List<SynthEvent> events, int frames)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(48000, seed);
            try
            {
                for (int p = 0; p < SubtractiveParameters.Count; p++) synth->Initialise((P)p, initial[p]);
                var output = new float[frames];
                fixed (float* o = output) OfflineRenderer.Render(synth, events, o, frames, 256);
                return output;
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test]
        public void MigratedSceneRendersAsBefore()
        {
            EditorSceneManager.OpenScene(SoundFolders.Scenes + "/SubtractiveSynth.unity", OpenSceneMode.Single);
            var synth = Object.FindAnyObjectByType<SubtractiveSynthGenerator>();
            var sequence = Object.FindAnyObjectByType<SequenceSynthInput>();
            Assert.That(synth, Is.Not.Null);
            Assert.That(sequence, Is.Not.Null);
            float[] migrated = synth.initialPatch.Resolve(out int unknown);
            Assert.That(unknown, Is.EqualTo(0));
            // Phase 1 had 27 parameters; later ones are appended and take their (neutral) defaults.
            float[] phase1 = Phase1SceneValues();
            for (int p = 0; p < phase1.Length; p++)
                if ((P)p != P.PitchBendSemitones)
                    Assert.That(synth.initialPatch.TryGet((P)p, out _), Is.True, $"phase 1 parameter {(P)p} is stored");
            var expected = new float[SubtractiveParameters.Count];
            for (int p = 0; p < expected.Length; p++)
                expected[p] = p < phase1.Length ? phase1[p] : SubtractiveParameters.Spec((P)p).defaultValue;
            Assert.That(migrated, Is.EqualTo(expected));

            List<SynthEvent> events = LoopEvents(sequence, 48000);
            float[] before = Render(expected, synth.seed, events, 48000 * 9 / 2);
            float[] after = Render(migrated, synth.seed, events, before.Length);
            Assert.That(before.Any(s => s != 0f), Is.True);
            for (int i = 0; i < before.Length; i++)
                if (BitConverter.SingleToInt32Bits(before[i]) != BitConverter.SingleToInt32Bits(after[i]))
                    Assert.Fail($"renders differ from frame {i}");
            LiveSynth.OpenEmptyScene();
        }
    }
}
