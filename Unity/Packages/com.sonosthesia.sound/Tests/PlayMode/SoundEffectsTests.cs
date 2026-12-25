// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3, M5).

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using static Sonosthesia.Sound.Tests.SoundChecks;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    public class SoundEffectsTests
    {
        readonly List<GameObject> _objects = new List<GameObject>();
        string _folder;

        [SetUp]
        public void SetUp()
        {
            _objects.Clear();
            _folder = Path.Combine(Application.temporaryCachePath, "EffectPatchTests");
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
                if (go != null) Object.DestroyImmediate(go);
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        SoundEffects Make(Action<GameObject> with = null)
        {
            var go = new GameObject("Effects");
            _objects.Add(go);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var effects = go.AddComponent<SoundEffects>();
            with?.Invoke(go);
            go.SetActive(true);
            return effects;
        }

        static float[] Targets(SoundEffects e) => Enumerable.Range(0, E.Count).Select(e.GetParameterTarget).ToArray();

        [Test] // Phase 8, M5
        public void EveryModuleRoundTripsThroughAPatchsJson()
        {
            var random = new System.Random(5);
            for (var module = ModuleType.Chorus; module <= ModuleCatalogue.LastEffect; module++)
            {
                SoundEffects a = Make(), b = Make();
                int slot = (int)module % E.Slots;
                a.SetModule(slot, module);
                a.SetSlotOn(slot, false);
                for (int k = E.Mix; k < E.PerSlot; k++)
                {
                    int p = E.Of(slot, k);
                    ParamSpec spec = a.Info(p).spec;
                    float v = Mathf.Lerp(spec.min, spec.max, (float)random.NextDouble());
                    a.SetParameter(p, a.Info(p).kind == ParamKind.Choice ? Mathf.Round(v) : v);
                }
                a.SetParameter(E.OutputGainDb, -7f);
                SynthPatch patch = SynthPatch.FromJson(a.CapturePatch("Trip").ToJson());
                EffectPatches.Resolve(patch, out int unknown);
                Assert.That(unknown, Is.Zero, module.ToString());
                Assert.That(b.ApplyPatch(patch), Is.True);
                Assert.That(Targets(b), Is.EqualTo(Targets(a)), module.ToString());
                Assert.That(a.CurrentPatch.entries.Select(e => e.id), Is.Unique, module.ToString());
            }
        }

        [Test] // Phase 8, M5
        public void APatchOnlyHoldsWhatItsModulesUse()
        {
            SoundEffects e = Make();
            e.SetModule(0, ModuleType.Plate);
            e.SetModule(0, ModuleType.Delay);
            SynthPatch patch = e.CurrentPatch;
            Assert.That(patch.TryGetText("Slot1", out string name) ? name : "", Is.EqualTo("Delay"));
            Assert.That(patch.entries.Where(x => x.id.StartsWith("Slot1.")).Select(x => x.id), Is.EquivalentTo(new[] { "Slot1.On", "Slot1.Mix", "Slot1.Level", "Slot1.Time", "Slot1.Feedback" }));
            Assert.That(e.GetParameterTarget(E.Of(0, E.Mix)), Is.EqualTo(ModuleCatalogue.DefaultMix(ModuleType.Delay)));
            e.SetModule(0, ModuleType.Off);
            Assert.That(patch.TryGetText("Slot1", out _), Is.False);
            Assert.That(patch.entries.Any(x => x.id.StartsWith("Slot1.")), Is.False);
        }

        [Test] // Phase 8, M5
        public void WhatIsNotKnownIsCountedAndLeavesTheSlotEmpty()
        {
            var patch = new SynthPatch { instrument = SynthPatch.EffectsInstrument };
            patch.SetText("Slot2", "Teleporter");
            patch.SetText("Slot3", "Delay");
            patch.SetEntry("Slot2.Mix", 0.5f);
            patch.SetEntry("Slot3.Damping", 0.5f);
            patch.SetEntry("Slot3.Feedback", 9f);
            float[] values = EffectPatches.Resolve(patch, out int unknown);
            Assert.That(EffectPatches.ModuleIn(values, 1), Is.EqualTo(ModuleType.Off));
            Assert.That(EffectPatches.ModuleIn(values, 2), Is.EqualTo(ModuleType.Delay));
            Assert.That(values[E.Cell(2, 1)], Is.EqualTo(ModuleCatalogue.Cell(ModuleType.Delay, 1).max), "clamped");
            Assert.That(unknown, Is.EqualTo(2), "the module and a cell it does not have; the mix of an empty slot is known");
        }

        [Test] // Phase 8, M5
        public void PresetsOfTheEffectsAndOfTheInstrumentBesideThemStayApart()
        {
            SynthPresets forSynth = null, forEffects = null;
            SoundEffects e = Make(go =>
            {
                go.AddComponent<SubtractiveSynthGenerator>().playOnEnable = false;
                forSynth = go.AddComponent<SynthPresets>();
                forEffects = go.AddComponent<SynthPresets>();
                forEffects.host = go.GetComponent<SoundEffects>();
                forSynth.userFolderOverride = Path.Combine(_folder, "Synth");
                forEffects.userFolderOverride = Path.Combine(_folder, "Effects");
            });
            Assert.That(forSynth.Generator, Is.InstanceOf<SubtractiveSynthGenerator>());
            Assert.That(forEffects.Generator, Is.SameAs(e));
            // Outside Play Mode presets begin to listen when their library is read.
            Assert.That(forSynth.Library.Entries, Is.Empty);
            Assert.That(forEffects.Library.Entries, Is.Empty);
            e.SetModule(1, ModuleType.Echoes);
            Assert.That(forEffects.Modified, Is.True);
            Assert.That(forSynth.Modified, Is.False);
            Assert.That(forEffects.SaveAs("Three Echoes", out string error), Is.True, error);
            forEffects.Initialise();
            Assert.That(e.ModuleIn(1), Is.EqualTo(ModuleType.Off));
            Assert.That(forEffects.Select(forEffects.Library.IndexOf("Three Echoes")), Is.True);
            Assert.That(e.ModuleIn(1), Is.EqualTo(ModuleType.Echoes));
            LogAssert.ignoreFailingMessages = true;
            Assert.That(e.ApplyPatch(SynthPatch.CreateDefault()), Is.False, "a synth's patch");
            LogAssert.ignoreFailingMessages = false;
        }

        [Test] // Phase 8, M5
        public void SettingAndStreamingAValueAllocatesNothing()
        {
            SoundEffects e = Make();
            e.SetModule(0, ModuleType.Phaser);
            int p = E.Cell(0, 0);
            e.StreamParameter(p, 700f);
            float v = 700f;
            Assert.That(() => { e.SetParameter(p, v += 1f); e.StreamParameter(p, v += 1f); }, Is.Not.AllocatingGCMemory());
        }

        /// <summary>
        /// The live chain is the offline one: an instrument plays through the effects while their
        /// modules, values and switches change, both record, and the instrument's recording rendered
        /// through the same events gives the effects' recording.
        /// </summary>
        [UnityTest, Timeout(60000)] // Phase 8, M5
        public IEnumerator LiveEqualsOfflineWhileEverythingChanges()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            const int frames = 4 * 48000;
            SoundEffects effects = null;
            (GameObject listener, SubtractiveSynthGenerator synth, _) = LiveSynth.Create(false, s =>
            {
                s.captureFrames = frames;
                s.captureBlocks = 2048;
                LiveSynth.WideMargin(s);
                effects = s.gameObject.AddComponent<SoundEffects>();
                effects.captureFrames = frames;
                effects.captureBlocks = 2048;
                effects.captureMargins = 1024;
                effects.recordEvents = true;
                effects.latencyFrames = 2 * 1056;
                effects.directLatencyFrames = 2 * 384;
                effects.SetModule(0, ModuleType.Chorus);
                effects.SetModule(3, ModuleType.Plate);
            });
            float[] setup = Targets(effects);
            yield return LiveSynth.WaitRealtime(0.4f);
            effects.RequestBands();
            int note = synth.NoteOn(57, 0.9f);
            yield return LiveSynth.WaitRealtime(0.2f);
            effects.SetModule(1, ModuleType.Phaser);
            yield return LiveSynth.WaitRealtime(0.1f);
            for (int i = 0; i < 40; i++)
            {
                effects.StreamParameter(E.Cell(1, 0), 400f + 60f * i);
                yield return null;
            }
            effects.SetCell(1, 4, 5f);
            effects.SetModule(0, ModuleType.Echoes);
            effects.SetCell(0, 0, 0.11f);
            yield return LiveSynth.WaitRealtime(0.3f);
            synth.NoteOff(note);
            effects.SetSlotOn(3, false);
            yield return LiveSynth.WaitRealtime(0.2f);
            effects.SetSlotOn(3, true);
            var patch = new SynthPatch { name = "Other", instrument = SynthPatch.EffectsInstrument };
            patch.SetText("Slot1", "Echoes");
            patch.SetText("Slot2", "CombBank");
            patch.SetEntry("Slot1.Time", 0.2f);
            Assert.That(effects.ApplyPatch(patch), Is.True);
            yield return LiveSynth.WaitRealtime(0.5f);

            Assert.That(synth.TryQuery(out SynthQuery sq) && effects.TryQuery(out SynthQuery eq), Is.True, "both live");
            effects.TryQuery(out eq);
            (float[] wetLeft, float[] wetRight) = LiveSynth.ReadStereo(eq);
            (float[] dryLeft, float[] dryRight) = LiveSynth.ReadStereo(sq);
            SynthBlockRecord[] dryBlocks = LiveSynth.ReadBlocks(sq), wetBlocks = LiveSynth.ReadBlocks(eq);
            long shift = (long)wetBlocks[0].dspTime - (long)dryBlocks[0].dspTime;
            var events = new List<SynthEvent>(effects.RecordedEvents);
            SynthReport report = eq.latest;
            var bands = new float[Dsp.BandEnergyMeter.Bands];
            bool banded = effects.ReadBands(bands, out _);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(report.eventsLate, Is.Zero, "late events");
            Assert.That(report.eventsDropped, Is.Zero, "dropped events");
            Assert.That(report.nonFiniteResets, Is.Zero);
            Assert.That(banded && bands.Sum() > 0f, Is.True, "band energies");
            Assert.That(shift, Is.GreaterThanOrEqualTo(0L), "the effect began before its source");
            int n = (int)Math.Min(wetLeft.Length, dryLeft.Length - shift);
            Assert.That(n, Is.GreaterThan(48000), "frames both recorded");
            float[] left = dryLeft.Skip((int)shift).Take(n).ToArray(), right = dryRight.Skip((int)shift).Take(n).ToArray();
            var (l, r) = EffectRenderer.Render(left, right, setup.Select((v, p) => (p, v)), events);
            double worst = 0;
            int at = 0;
            for (int i = 0; i < n; i++)
            {
                double d = Math.Max(Math.Abs(l[i] - wetLeft[i]), Math.Abs(r[i] - wetRight[i]));
                if (d > worst) { worst = d; at = i; }
            }
            Debug.Log(Inv($"P8M5 live and offline: {n} frames, {events.Count} events, shift {shift}, worst difference {worst:E2} at {at}"));
            Assert.That(l.Max(), Is.GreaterThan(0.02f), "a sound");
            Assert.That(worst, Is.LessThan(1e-5), Inv($"at frame {at}"));
        }

        /// <summary>With every slot empty the sound passes as it came.</summary>
        [UnityTest, Timeout(60000)] // Phase 8, M5
        public IEnumerator EmptyItPassesTheSoundBitForBit()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            SoundEffects effects = null;
            (GameObject listener, SubtractiveSynthGenerator synth, _) = LiveSynth.Create(false, s =>
            {
                s.captureFrames = 48000;
                s.captureBlocks = 512;
                effects = s.gameObject.AddComponent<SoundEffects>();
                effects.captureFrames = 48000;
                effects.captureBlocks = 512;
            });
            yield return LiveSynth.WaitRealtime(0.3f);
            synth.NoteOn(50, 1f);
            yield return LiveSynth.WaitRealtime(0.6f);
            Assert.That(synth.TryQuery(out SynthQuery sq), Is.True);
            Assert.That(effects.TryQuery(out SynthQuery eq), Is.True);
            (float[] wet, _) = LiveSynth.ReadStereo(eq);
            (float[] dry, _) = LiveSynth.ReadStereo(sq);
            long shift = (long)LiveSynth.ReadBlocks(eq)[0].dspTime - (long)LiveSynth.ReadBlocks(sq)[0].dspTime;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();
            int n = (int)Math.Min(wet.Length, dry.Length - shift);
            Assert.That(n, Is.GreaterThan(20000));
            Assert.That(dry.Max(), Is.GreaterThan(0.02f), "a sound");
            Assert.That(wet.Take(n), Is.EqualTo(dry.Skip((int)shift).Take(n)));
        }
    }
}
