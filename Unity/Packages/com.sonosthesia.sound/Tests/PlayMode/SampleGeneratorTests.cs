// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.7 and D8, M15).

using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>The factory samples: what their generators make, and the set of the eight.</summary>
    public class SampleGeneratorTests
    {
        const int Sr = SampleGenerators.SampleRate;

        [Test]
        public void AGeneratorMakesTheSameSoundEachTime([ValueSource(typeof(SampleGenerators), nameof(SampleGenerators.Names))] string name)
        {
            float[] x = SampleGenerators.Render(name, 3, 1f, 220), again = SampleGenerators.Render(name, 3, 1f, 220), other = SampleGenerators.Render(name, 4, 1f, 220);
            Assert.That(x.Length, Is.EqualTo(Sr));
            Assert.That(x.Max(Math.Abs), Is.EqualTo(0.8f).Within(1e-4));
            Assert.That(Math.Abs(x.Average()), Is.LessThan(1e-3), "DC");
            Assert.That(again, Is.EqualTo(x));
            Assert.That(other, Is.Not.EqualTo(x), "another seed");
        }

        [Test]
        public void TheTunedOnesAreInTune([Values("BowedGlass", "StruckBell", "PluckedWire", "SungVowels", "Breath", "DeepMetal")] string name)
        {
            const double hz = 220;
            // Breath is noise through resonances 5 Hz wide, 40 cents at this note: one take's strongest
            // line falls anywhere in them, so the power of several takes is added up.
            int takes = name == "Breath" ? 16 : 1, frames = name == "Breath" ? Sr / 2 : 2 * Sr;
            double within = name == "Breath" ? 20 : 8;
            var power = new double[101];
            for (int take = 0; take < takes; take++)
            {
                float[] x = SampleGenerators.Render(name, 5 + (uint)take, name == "Breath" ? 1f : 4f, hz);
                for (int k = 0; k < power.Length; k++)
                {
                    double f = hz * Math.Pow(2, (2 * k - 100) / 1200.0), re = 0, im = 0;
                    for (int i = 0; i < frames; i++)
                    {
                        double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / frames), a = 2 * Math.PI * f * i / Sr;
                        re += w * x[i + Sr / 2 - 1] * Math.Cos(a);
                        im += w * x[i + Sr / 2 - 1] * Math.Sin(a);
                    }
                    power[k] += re * re + im * im;
                }
            }
            double at = 2 * Array.IndexOf(power, power.Max()) - 100;
            Assert.That(at, Is.EqualTo(0).Within(within), Inv($"{name} is {at} cents off"));
        }

        [Test]
        public void AWrongRequestSaysSo()
        {
            Assert.That(() => SampleGenerators.Render("Nothing", 1, 1, 220), Throws.ArgumentException.With.Message.Contains("Nothing"));
            Assert.That(() => SampleGenerators.Render("Breath", 1, 11, 220), Throws.ArgumentException);
            Assert.That(() => SampleGenerators.Render("Breath", 1, float.NaN, 220), Throws.ArgumentException);
        }

        [Test]
        public void TheEightFactorySamplesImport()
        {
            SampleSet set = FactorySamples.CreateInMemory();
            try
            {
                Assert.That(set.Count, Is.EqualTo(8));
                long bytes = 0;
                foreach (SampleAsset a in set.samples)
                {
                    Assert.That(a, Is.Not.Null);
                    Assert.That(a.IsValid, Is.True, a.name);
                    Assert.That(a.Seconds, Is.LessThanOrEqualTo(10f), a.name + ": the plan's limit");
                    bytes += a.Bytes;
                    if (a.loopStart < 0) continue;
                    // No step where the loop joins: the guard after the last frame goes on as the sound does.
                    float[] x = a.samples;
                    float step = Math.Abs(x[SampleDescriptor.Pad + a.loopStart] - x[SampleDescriptor.Pad + a.frames - 1]);
                    float usual = Enumerable.Range(a.frames - 2000, 1999).Max(i => Math.Abs(x[SampleDescriptor.Pad + i + 1] - x[SampleDescriptor.Pad + i]));
                    Assert.That(step, Is.LessThanOrEqualTo(1.5f * usual), a.name + ": a step at the loop");
                }
                Assert.That(set.samples.Select(a => a.sampleName).Distinct().Count(), Is.EqualTo(8));
                UnityEngine.Debug.Log(Inv($"P8M15 factory samples: {set.samples.Sum(a => a.Seconds):F0} s, {bytes / 1048576.0:F1} MB"));
            }
            finally { Object.DestroyImmediate(set); }
        }
    }
}
