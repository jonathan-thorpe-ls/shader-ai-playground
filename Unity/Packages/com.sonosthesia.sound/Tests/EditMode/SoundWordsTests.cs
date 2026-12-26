// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.3, M5).

using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The seven common words, how a patch's macros are found by them, and the descriptors that tell <c>air</c> and <c>ring</c>.</summary>
    public class SoundWordsTests
    {
        const int Sr = 48000;

        [Test]
        public void TheWordsAreSevenInTheirOrder() =>
            Assert.That(SoundWords.All, Is.EqualTo(new[] { "brightness", "grit", "motion", "air", "body", "ring", "space" }));

        [Test]
        public void ANameIsFoundWhateverItsCaseAndSlot()
        {
            var names = new[] { null, "Sync", "Brightness", "", "SPACE", null, null, null };
            Assert.That(SoundWords.Find("brightness", 8, m => names[m]), Is.EqualTo(2));
            Assert.That(SoundWords.Find("space", 8, m => names[m]), Is.EqualTo(4));
            Assert.That(SoundWords.Find("sync", 8, m => names[m]), Is.EqualTo(1), "a patch's own names too");
            Assert.That(SoundWords.Find("grit", 8, m => names[m]), Is.EqualTo(-1));
            Assert.That(SoundWords.Find("", 8, m => names[m]), Is.EqualTo(-1), "no name is no macro's");
            Assert.That(SoundWords.IndexOf("Ring"), Is.EqualTo(5));
            Assert.That(SoundWords.IsWord("Vowel"), Is.False);
        }

        [Test]
        public void ANameGivenTwiceIsReported()
        {
            var names = new[] { "Air", "Ring", "air", null };
            Assert.That(SoundWords.FindDuplicate(4, m => names[m]), Is.EqualTo("air").IgnoreCase);
            names[2] = null;
            Assert.That(SoundWords.FindDuplicate(4, m => names[m]), Is.Null, "two macros with no name share none");
        }

        // ---------------------------------------------------------------- the descriptors (S4)

        static SoundDescription Describe(Func<int, double> sound, int held = Sr, int frames = 3 * Sr)
        {
            var x = new float[frames];
            for (int i = 0; i < frames; i++) x[i] = (float)sound(i);
            return SoundDescriptors.Describe(x, (float[])x.Clone(), new[] { new PhraseNote(1, 0, held, 48, 0.8f) }, Sr);
        }

        static double Saw(int i, double hz = 130.8) => Enumerable.Range(1, 60).Sum(k => 0.1 * Math.Sin(2 * Math.PI * hz * k * i / Sr) / k);

        [Test]
        public void NoiseIsMeasuredUnderATone()
        {
            var random = new System.Random(1);
            double Under(double db) => Describe(i => Saw(i) + Math.Pow(10, db / 20) * (random.NextDouble() * 2 - 1)).noiseDb;
            double tone = Describe(i => Saw(i)).noiseDb, low = Under(-50), high = Under(-35);
            Assert.That(tone, Is.LessThan(low - 3), "a tone alone has no noise");
            Assert.That(high - low, Is.EqualTo(15).Within(2), "15 dB more noise is 15 dB more");
        }

        [Test]
        public void ANarrowPeakAndALongDecayAreMeasured()
        {
            SoundDescription flat = Describe(i => Saw(i));
            SoundDescription peaked = Describe(i => Saw(i) + 0.1 * Math.Sin(2 * Math.PI * 130.8 * 12 * i / Sr));
            Assert.That(peaked.resonanceDb, Is.GreaterThan(flat.resonanceDb + 3));
            double Decay(double seconds) => Describe(i => 0.5 * Math.Sin(2 * Math.PI * 440 * i / Sr) * Math.Exp(-i / (seconds * Sr)), Sr / 4).decayMs;
            Assert.That(Decay(0.1), Is.EqualTo(230).Within(15), "20 dB is 2.3 time constants");
            Assert.That(Decay(0.2), Is.EqualTo(460).Within(25));
        }

        [Test]
        public void SwayAndTailAreMeasured()
        {
            SoundDescription still = Describe(i => i < Sr ? Saw(i) : 0), swaying = Describe(i => (i < Sr ? 1 : 0.1) * Saw(i) * (1 + 0.5 * Math.Sin(2 * Math.PI * 4 * i / Sr)));
            Assert.That(still.swayDb, Is.LessThan(0.5));
            Assert.That(swaying.swayDb, Is.GreaterThan(2));
            Assert.That(still.tailDb, Is.LessThan(-60));
            Assert.That(swaying.tailDb, Is.EqualTo(-20).Within(1.5));
        }
    }
}
