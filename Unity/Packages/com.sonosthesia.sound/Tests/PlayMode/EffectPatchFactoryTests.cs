// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.7, M7): the factory patches of the effects.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using static Sonosthesia.Sound.Tests.SoundChecks;
using E = Sonosthesia.Sound.Engine.EffectChainParameters;

namespace Sonosthesia.Sound.PlayTests
{
    public class EffectPatchFactoryTests
    {
        const int Sr = 48000;

        static IEnumerable<string> Files() => Directory.GetFiles(SoundFolders.EffectPatches, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n);

        static SynthPatch Load(string name) => SynthPatch.FromJson(File.ReadAllText(SoundFolders.EffectPatches + "/" + name + ".json"));

        [Test] // Phase 8, M7
        public void ThereAreTwelveAndEveryNewEffectIsInOne()
        {
            var used = new HashSet<ModuleType>();
            foreach (string f in Files())
            {
                float[] v = EffectPatches.Resolve(Load(f), out _);
                for (int s = 0; s < E.Slots; s++) used.Add(EffectPatches.ModuleIn(v, s));
            }
            Assert.That(Files().Count(), Is.EqualTo(12));
            for (var m = ModuleType.Compressor; m <= ModuleCatalogue.LastEffect; m++) Assert.That(used, Does.Contain(m));
        }

        [Test] // Phase 8, M7
        public void EachStoresAllItsModulesHaveAndNothingElse([ValueSource(nameof(Files))] string name)
        {
            SynthPatch patch = Load(name);
            Assert.That(patch.IsEffects, Is.True);
            float[] values = EffectPatches.Resolve(patch, out int unknown);
            Assert.That(unknown, Is.Zero);
            Assert.That(patch.entries.Select(e => e.id), Is.EquivalentTo(EffectPatches.Capture(values, name).entries.Select(e => e.id)));
            Assert.That(string.Concat(patch.name.Split(' ')), Is.EqualTo(name));
        }

        /// <summary>
        /// On a chord of saws and a beat, at an instrument's level: no patch is much louder or softer
        /// than what goes in, none is held down by the limiter, and what comes after the sound ends dies away.
        /// </summary>
        [Test] // Phase 8, M7
        public void EachIsAsLoudAsWhatItIsGivenAndDiesAway([ValueSource(nameof(Files))] string name)
        {
            const int Sounding = 8 * Sr, Total = 45 * Sr;
            var x = new float[Total];
            uint seed = 7;
            for (int i = 0; i < Sounding; i++)
            {
                double t = i / (double)Sr, beat = t * 2 % 1;
                double chord = 0;
                foreach (double hz in new[] { 130.8, 196.0, 311.1 }) chord += 0.09 * (2 * (hz * t % 1) - 1);
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                x[i] = (float)(chord * (t % 4 < 3 ? 1 : 0) + 0.25 * Math.Exp(-beat * 18) * ((seed >> 8) * (2.0 / 16777216) - 1));
            }
            float[] values = EffectPatches.Resolve(Load(name), out _);
            var (l, r) = EffectRenderer.Render(x, x, values.Select((v, p) => (p, v)));
            double Level(float[] a, int from, int to)
            {
                double s = 0;
                for (int i = from; i < to; i++) s += a[i] * (double)a[i];
                return 10 * Math.Log10(s / (to - from) + 1e-20);
            }
            double dry = Level(x, Sr, Sounding);
            double wet = 10 * Math.Log10(0.5 * (Math.Pow(10, Level(l, Sr, Sounding) / 10) + Math.Pow(10, Level(r, Sr, Sounding) / 10)));
            float peak = Math.Max(l.Max(Math.Abs), r.Max(Math.Abs));
            double end = Level(l, Total - Sr, Total);
            Debug.Log(Inv($"P8M7 {name}: {wet - dry:+0.0;-0.0} dB, peak {peak:F2}, thirty-six seconds after its input {end - dry:F0} dB"));
            Assert.That(wet - dry, Is.InRange(-4.0, 3.0), "loudness");
            Assert.That(peak, Is.LessThan(0.98f), "it does not lean on the limiter");
            Assert.That(end - dry, Is.LessThan(-60), "it dies away");
        }
    }
}
