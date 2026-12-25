// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.8, M17).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Object = UnityEngine.Object;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>A patch without its reverb, and the bus that gives it back (phase 8, M17), offline.</summary>
    public unsafe class EnvironmentReverbTests
    {
        const int Frames = 3 * 48000;

        static SynthPatch Patch(string path) => SynthPatch.FromJson(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);

        static (float[] left, float[] right) Render(SynthPatch patch)
        {
            if (patch.IsResonator)
            {
                float[] values = patch.ResolveResonator();
                ScrapedResonator* s = ScrapedResonator.Create(48000f, 1);
                try
                {
                    for (int p = 0; p < values.Length; p++) s->Initialise((ResonatorParam)p, values[p]);
                    var left = new float[Frames];
                    var right = new float[Frames];
                    var events = new List<SynthEvent>
                    {
                        new SynthEvent { time = 480, kind = SynthEventKind.Strike, voiceId = 1, value0 = 0.3f, value1 = 0.3f },
                        new SynthEvent { time = 24000, kind = SynthEventKind.Strike, voiceId = 2, value0 = 0.6f, value1 = 0.2f },
                    };
                    fixed (float* l = left)
                    fixed (float* r = right)
                        OfflineRenderer.RenderStereo(s, events, l, r, Frames, 256, null);
                    return (left, right);
                }
                finally { ScrapedResonator.Destroy(s); }
            }
            var tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(SoundFolders.Wavetables + "/FactoryWavetables.asset");
            float[] wave = patch.ResolveWavetable(tables, out _, out _);
            var bank = new WavetableDescriptor[tables.Count];
            for (int i = 0; i < bank.Length; i++) WavetableStore.Acquire(tables.tables[i], out bank[i]);
            try
            {
                var events = new List<SynthEvent>
                {
                    new SynthEvent { time = 480, kind = SynthEventKind.NoteOn, voiceId = 1, value0 = 57f, value1 = 0.6f },
                    new SynthEvent { time = 72000, kind = SynthEventKind.NoteOff, voiceId = 1 },
                };
                return OfflineRenderer.RenderWavetable(events, Frames, bank, 256, 48000, 1u, false, null, ptr =>
                {
                    var s = (WavetableSynth*)ptr;
                    for (int p = 0; p < wave.Length; p++) s->Initialise((WavetableParam)p, wave[p]);
                });
            }
            finally
            {
                foreach (WavetableAsset a in tables.tables) WavetableStore.Release(a);
            }
        }

        /// <summary>
        /// The dry patch, and what the bus makes of the level it sends, add up to the patch with its
        /// own reverb: nothing of the balance is lost. (In a scene the emitter is then panned, and
        /// the reverb is not.)
        /// </summary>
        [TestCase(SoundFolders.WavetablePatches + "/VowelPad.json", 0.3f)]
        [TestCase(SoundFolders.WavetablePatches + "/GlassChoir.json", 0.3f)]
        [TestCase(SoundFolders.WavetablePatches + "/DeepGrowl.json", 0.3f)]
        [TestCase(SoundFolders.Patches + "/BronzePlate.json", 0f)] // the resonator's reverb is not damped
        [TestCase(SoundFolders.Patches + "/LowGong.json", 0f)]
        public void TheDryPatchAndTheBusAreThePatch(string path, float damping)
        {
            SynthPatch patch = Patch(path);
            string before = patch.ToJson();
            EnvironmentReverb dry = EnvironmentReverb.TakeFrom(patch);
            Assert.That(patch.ToJson(), Is.EqualTo(before), "the patch it is made from is not changed");

            float decay = patch.entries.Where(e => e.id == "ReverbDecaySeconds").Select(e => e.value).DefaultIfEmpty(2f).First();
            var (wantLeft, wantRight) = Render(patch);
            var (left, right) = Render(dry.patch);
            float send = dry.sendDb <= SoundSend.MinLevelDb ? 0f : Mathf.Pow(10f, dry.sendDb / 20f);
            var setup = new (int, float)[]
            {
                (E.Of(0, E.Type), (float)ModuleType.Reverb), (E.Of(0, E.On), 1f), (E.Of(0, E.Mix), 1f),
                (E.Cell(0, EnvironmentReverb.DecayCell), decay), (E.Cell(0, EnvironmentReverb.DampingCell), damping),
            };
            var (wetLeft, wetRight) = EffectRenderer.Render(left.Select(x => x * send).ToArray(), right.Select(x => x * send).ToArray(), setup);
            double worst = 0, peak = 0;
            for (int i = 0; i < Frames; i++)
            {
                worst = Math.Max(worst, Math.Max(Math.Abs(left[i] + wetLeft[i] - wantLeft[i]), Math.Abs(right[i] + wetRight[i] - wantRight[i])));
                peak = Math.Max(peak, Math.Abs(wantLeft[i]));
            }
            Debug.Log(Inv($"P8M17 {patch.name}: send {dry.sendDb:F1} dB, master {dry.trimDb:F2} dB; peak {peak:F3}, worst difference {worst:E1}"));
            Assert.That(peak, Is.GreaterThan(0.003), "a sound");
            Assert.That(worst, Is.LessThan(1e-3 * peak));
        }

        static double Decibels(float[] left, float[] right)
        {
            double sum = 0;
            for (int i = 0; i < left.Length; i++) sum += (double)left[i] * left[i] + (double)right[i] * right[i];
            return 10 * Math.Log10(sum / (2 * left.Length) + 1e-20);
        }

        /// <summary>
        /// What is heard of each patch of the moods, placed by the law measured for Unity's panning
        /// (equal power, of the mean of the two channels: Design §10.16): with its own reverb, which is
        /// placed with it, and with the shared one, which is around the listener. In front of the
        /// listener and at the side the level is the same within a decibel.
        /// </summary>
        [TestCase("Drift")]
        [TestCase("Orbits")]
        [TestCase("Storm")]
        public void ThePlacedPatchKeepsItsLevel(string scene)
        {
            EditorSceneManager.OpenScene(SoundFolders.Scene(scene), OpenSceneMode.Single);
            var director = Object.FindAnyObjectByType<EnvironmentDirector>();
            var worst = new List<string>();
            foreach (EnvironmentMood mood in director.moods)
            foreach (RolePatch role in mood.patches)
            {
                SynthPatch patch = SynthPatch.FromJson(role.patch.text);
                EnvironmentReverb dry = EnvironmentReverb.TakeFrom(patch);
                if (dry.trimDb == 0f) continue;
                mood.TryValue(EnvironmentReverb.DecayValue, 0f, out float decay);
                mood.TryValue(EnvironmentReverb.DampingValue, 0f, out float damping);
                var (ownLeft, ownRight) = Render(patch);
                var (left, right) = Render(dry.patch);
                float send = Mathf.Pow(10f, dry.sendDb / 20f);
                foreach (float pan in new[] { 0.5f, 1f })
                {
                    float gl = Mathf.Cos(pan * Mathf.PI / 2f), gr = Mathf.Sin(pan * Mathf.PI / 2f);
                    float[] own = ownLeft.Select((x, i) => 0.5f * (x + ownRight[i])).ToArray(), mid = left.Select((x, i) => 0.5f * (x + right[i])).ToArray();
                    var setup = new (int, float)[]
                    {
                        (E.Of(0, E.Type), (float)ModuleType.Reverb), (E.Of(0, E.On), 1f), (E.Of(0, E.Mix), 1f),
                        (E.Cell(0, EnvironmentReverb.DecayCell), decay), (E.Cell(0, EnvironmentReverb.DampingCell), damping),
                    };
                    var (wetLeft, wetRight) = EffectRenderer.Render(mid.Select(x => x * gl * send).ToArray(), mid.Select(x => x * gr * send).ToArray(), setup);
                    double before = Decibels(own.Select(x => x * gl).ToArray(), own.Select(x => x * gr).ToArray());
                    double after = Decibels(mid.Select((x, i) => x * gl + wetLeft[i]).ToArray(), mid.Select((x, i) => x * gr + wetRight[i]).ToArray());
                    string line = Inv($"{scene} {mood.name} {patch.name} at {(pan < 0.9f ? "the front" : "the side")}: {before:F1} dB, shared {after - before:+0.0;-0.0}");
                    Debug.Log("P8M17 heard " + line);
                    if (Math.Abs(after - before) > 1.0) worst.Add(line);
                }
            }
            Assert.That(worst, Is.Empty);
        }

        [Test]
        public void APatchWithoutAReverbSendsNothing()
        {
            EnvironmentReverb dry = EnvironmentReverb.TakeFrom(Patch(SoundFolders.WavetablePatches + "/StepSweep.json"));
            Assert.That(dry.sendDb, Is.EqualTo(SoundSend.MinLevelDb));
            Assert.That(dry.trimDb, Is.Zero);
        }

        /// <summary>
        /// Each environment as it is saved: one bus with the reverb in it, a send to it on every
        /// emitter, every mood setting its decay and damping, and no patch left with its own on.
        /// </summary>
        [TestCase("Drift")]
        [TestCase("Orbits")]
        [TestCase("Storm")]
        public void TheSceneSharesOneReverb(string scene)
        {
            EditorSceneManager.OpenScene(SoundFolders.Scene(scene), OpenSceneMode.Single);
            var director = Object.FindAnyObjectByType<EnvironmentDirector>();
            SoundBus[] buses = Object.FindObjectsByType<SoundBus>();
            Assert.That(buses.Length, Is.EqualTo(1), "one bus");
            Assert.That(director.bus, Is.SameAs(buses[0]));
            Assert.That(buses[0].ModuleIn(EnvironmentReverb.Slot), Is.EqualTo(ModuleType.Reverb));
            Assert.That(buses[0].GetParameterTarget(E.Of(EnvironmentReverb.Slot, E.Mix)), Is.EqualTo(1f), "only the reverb, no dry sound a second time");
            foreach (SoundEmitter emitter in director.emitters)
            {
                var send = emitter.GetComponent<SoundSend>();
                Assert.That(send != null && send.bus == buses[0], Is.True, emitter.name + " sends to the bus");
                SynthPatch start = emitter.generator.CurrentPatch;
                Assert.That(start.entries.Single(e => e.id == (start.IsResonator ? "ReverbMix" : "ReverbOn")).value, Is.Zero, emitter.name + " starts without a reverb of its own");
            }
            foreach (EnvironmentMood mood in director.moods)
            {
                Assert.That(mood.TryValue(EnvironmentReverb.DecayValue, 0.5f, out float decay) && mood.TryValue(EnvironmentReverb.DampingValue, 0.5f, out _), Is.True, mood.name);
                Assert.That(decay, Is.InRange(0.5f, 10f), mood.name);
                foreach (RolePatch role in mood.patches)
                {
                    SynthPatch dry = EnvironmentReverb.TakeFrom(SynthPatch.FromJson(role.patch.text)).patch;
                    Assert.That(dry.entries.Single(e => e.id == (dry.IsResonator ? "ReverbMix" : "ReverbOn")).value, Is.Zero, mood.name + " " + role.role);
                }
            }
        }
    }
}
