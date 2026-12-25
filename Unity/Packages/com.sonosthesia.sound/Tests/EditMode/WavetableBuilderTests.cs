// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2).

using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The wavetable builder and the sixteen factory recipes (phase 5 plan §5.2, M2).</summary>
    public class WavetableBuilderTests
    {
        public const string RecipeFolder = "Packages/com.sonosthesia.sound/Factory/Wavetables";
        const int N = WavetableBuilder.FrameSize;

        /// <summary>The factory recipes, read from their files (the project's working folder is the project root).</summary>
        public static List<(string file, WavetableRecipe recipe)> FactoryRecipes()
        {
            var list = new List<(string, WavetableRecipe)>();
            foreach (string path in Directory.GetFiles(RecipeFolder, "*.wavetable"))
                list.Add((Path.GetFileName(path), UnityEngine.JsonUtility.FromJson<WavetableRecipe>(File.ReadAllText(path))));
            list.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
            return list;
        }

        static (double[] re, double[] im) Bins(float[] samples, int offset)
        {
            var re = new double[N];
            var im = new double[N];
            for (int i = 0; i < N; i++) re[i] = samples[offset + i];
            WavetableBuilder.Fft(re, im, false);
            return (re, im);
        }

        [Test] // Phase 5, M2
        public void ThereAreSixteenFactoryRecipesWithKnownGenerators()
        {
            List<(string file, WavetableRecipe recipe)> recipes = FactoryRecipes();
            Assert.That(recipes.Count, Is.EqualTo(16));
            var names = new HashSet<string>();
            foreach (var (file, recipe) in recipes)
            {
                Assert.That(Array.IndexOf(WavetableGenerators.Names, recipe.generator), Is.GreaterThanOrEqualTo(0), file);
                Assert.That(recipe.frames, Is.EqualTo(32), file);
                Assert.That(names.Add(recipe.name), Is.True, "two tables named " + recipe.name);
            }
        }

        /// <summary>
        /// Each level of each factory table holds no harmonic above its limit (under -100 dB of
        /// the frame's strongest) and equals level 0 below it (plan M2).
        /// </summary>
        [Test] // Phase 5, M2
        public void EveryLevelIsBandLimitedAndEqualsLevelZeroBelowItsLimit()
        {
            var lines = new List<string>();
            foreach (var (file, recipe) in FactoryRecipes())
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                WavetableData data = WavetableGenerators.Build(recipe);
                double buildMs = watch.Elapsed.TotalMilliseconds;
                double worstAbove = double.NegativeInfinity, worstDifference = 0;
                for (int f = 0; f < data.frameCount; f++)
                {
                    var (re0, im0) = Bins(data.samples, data.Offset(0, f));
                    double strongest = 0;
                    for (int h = 1; h <= N / 2; h++) strongest = Math.Max(strongest, Math.Sqrt(re0[h] * re0[h] + im0[h] * im0[h]));
                    if (strongest <= 0) continue;
                    for (int level = 1; level < WavetableBuilder.LevelCount; level++)
                    {
                        var (re, im) = Bins(data.samples, data.Offset(level, f));
                        int top = WavetableBuilder.LevelHarmonics(level);
                        for (int h = 1; h <= N / 2; h++)
                        {
                            double m = Math.Sqrt(re[h] * re[h] + im[h] * im[h]);
                            if (h > top) worstAbove = Math.Max(worstAbove, 20 * Math.Log10(Math.Max(m, 1e-300) / strongest));
                            else worstDifference = Math.Max(worstDifference, Math.Sqrt(Math.Pow(re[h] - re0[h], 2) + Math.Pow(im[h] - im0[h], 2)) / strongest);
                        }
                    }
                }
                lines.Add(FormattableString.Invariant($"{recipe.name}: above the limit {worstAbove:F0} dB, below it differs by {20 * Math.Log10(Math.Max(worstDifference, 1e-300)):F0} dB; built in {buildMs:F0} ms; {data.samples.Length * 4 / 1048576.0:F2} MB"));
                Assert.That(worstAbove, Is.LessThan(-100), recipe.name + ": a harmonic above a level's limit");
                Assert.That(20 * Math.Log10(Math.Max(worstDifference, 1e-300)), Is.LessThan(-100), recipe.name + ": a level differs from level 0 below its limit");
            }
            Debug.Log("P5M2 tables: " + string.Join("; ", lines));
        }

        [Test] // Phase 5, M2
        public void TheSameRecipeBuildsTheSameBytes()
        {
            foreach (var (file, recipe) in FactoryRecipes())
            {
                WavetableData a = WavetableGenerators.Build(recipe), b = WavetableGenerators.Build(recipe);
                Assert.That(a.samples.Length, Is.EqualTo(b.samples.Length), file);
                for (int i = 0; i < a.samples.Length; i++)
                    if (BitConverter.SingleToInt32Bits(a.samples[i]) != BitConverter.SingleToInt32Bits(b.samples[i]))
                        Assert.Fail($"{file}: sample {i} differs between two builds");
            }
        }

        [Test] // Phase 5, M2
        public void SpectralNoiseFollowsItsSeed()
        {
            WavetableRecipe Recipe(int seed) => new WavetableRecipe { name = "n", generator = "SpectralNoise", frames = 4, seed = seed };
            float[] a = WavetableGenerators.Build(Recipe(7)).samples, b = WavetableGenerators.Build(Recipe(7)).samples, c = WavetableGenerators.Build(Recipe(8)).samples;
            Assert.That(a, Is.EqualTo(b));
            Assert.That(a, Is.Not.EqualTo(c));
        }

        [Test] // Phase 5, M2
        public void AnOversampledCycleLosesOnlyWhatLiesAboveTheFrame()
        {
            // A saw of 3 harmonics drawn at 8192 samples equals the same harmonics drawn at 2048, at every level that holds them.
            var a = new double[WavetableBuilder.MaxHarmonic + 1];
            a[1] = 1; a[2] = 0.5; a[3] = 1 / 3.0;
            float[] at2048 = WavetableBuilder.FromHarmonics(a, null, 2048);
            float[] at8192 = WavetableBuilder.FromHarmonics(a, null, 8192);
            float[] at64 = WavetableBuilder.FromHarmonics(a, null, 64);
            WavetableData x = WavetableBuilder.Build(new[] { at2048 }), y = WavetableBuilder.Build(new[] { at8192 }), z = WavetableBuilder.Build(new[] { at64 });
            for (int i = 0; i < N; i++)
            {
                Assert.That(y.samples[i], Is.EqualTo(x.samples[i]).Within(1e-6), "8192");
                Assert.That(z.samples[i], Is.EqualTo(x.samples[i]).Within(1e-6), "64");
            }
        }

        [Test] // Phase 5, M2
        public void DcIsRemovedAndTheLastLevelIsTheFundamental()
        {
            var cycle = new float[N];
            for (int i = 0; i < N; i++) cycle[i] = 0.3f + (i < N / 4 ? 1f : -0.2f);
            WavetableData d = WavetableBuilder.Build(new[] { cycle });
            for (int level = 0; level < WavetableBuilder.LevelCount; level++)
            {
                double mean = 0;
                for (int i = 0; i < N; i++) mean += d.samples[d.Offset(level, 0) + i];
                Assert.That(mean / N, Is.EqualTo(0).Within(1e-6), "level " + level);
            }
            var (re, im) = Bins(d.samples, d.Offset(WavetableBuilder.LevelCount - 1, 0));
            for (int h = 2; h <= N / 2; h++) Assert.That(Math.Sqrt(re[h] * re[h] + im[h] * im[h]), Is.LessThan(1e-3), "harmonic " + h);
        }
    }
}
