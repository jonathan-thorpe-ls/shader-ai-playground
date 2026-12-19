// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.9, M10).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Debug = UnityEngine.Debug;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// A table chosen while a note sounds (phase 5 plan §5.9, M10): the oscillator crossfades
    /// from the old read to the new over one control block, so the change clicks no more than the
    /// two tables' own difference spread over the block.
    /// </summary>
    public unsafe class WavetableTableChangeTests
    {
        const int Sr = 48000;
        const int Block = WavetableSynth.ControlBlockFrames;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        WavetableTestBank _bank;

        /// <summary>Bank slots: 0 Basics, 1 Vowels, 2 Bell.</summary>
        [OneTimeSetUp]
        public void BuildTables() => _bank = new WavetableTestBank("Basics", "Vowels", "Bell");

        [OneTimeTearDown]
        public void FreeTables() => _bank?.Dispose();

        [Test, Category("P5M10")]
        public void TheOscillatorCrossfadesForOneBlock()
        {
            var osc = new WavetableOscillator();
            osc.Init(Sr);
            osc.SetTable(_bank.Bank[0]);
            osc.SetBlock(220f, 0.5f, 0f);
            Assert.That(osc.Crossfading, Is.False, "the first block after a reset takes its table at once");
            for (int i = 1; i <= Block; i++) osc.Next(i / (float)Block);
            osc.SetTable(_bank.Bank[0]);
            osc.SetBlock(220f, 0.5f, 0f);
            Assert.That(osc.Crossfading, Is.False, "the same table");
            osc.SetTable(_bank.Bank[1]);
            osc.SetBlock(220f, 0.5f, 0f);
            Assert.That(osc.Crossfading, Is.True, "a new table");
            for (int i = 1; i <= Block; i++) osc.Next(i / (float)Block);
            osc.SetTable(_bank.Bank[1]);
            osc.SetBlock(220f, 0.5f, 0f);
            Assert.That(osc.Crossfading, Is.False, "one block only");
        }

        static WavetableSynthTests.Setup Plain(int table) => new WavetableSynthTests.Setup
        {
            [W.Osc1Table] = table,
            [W.Osc1Position] = 0.5f,
            [W.Osc2Level] = 0f,
            [W.Osc3Level] = 0f,
            [W.Filter1Type] = (int)WavetableFilterType.Off,
            [W.Filter2Type] = (int)WavetableFilterType.Off,
            [W.MasterGainDb] = -6f,
        };

        static float LargestStep(float[] x, int from, int to)
        {
            float m = 0f;
            for (int i = from + 1; i < to; i++) m = Math.Max(m, Math.Abs(x[i] - x[i - 1]));
            return m;
        }

        /// <summary>
        /// A note at 57 on Basics; Vowels chosen at frame 9600, and Bell at 19200. Around each
        /// change the largest step between two samples is no larger than either steady table's
        /// largest step plus their largest difference over a block (the crossfade's bound). An abrupt
        /// change could jump by the difference itself; it is reported beside the bound.
        /// </summary>
        [Test, Category("P5M10")]
        public void ATableChangeDoesNotClick()
        {
            const int frames = 28800;
            var events = new List<SynthEvent>
            {
                SynthEvent.NoteOn(0, 1, 57f, 0.8f),
                WavetableEvents.Set(9600, W.Osc1Table, 1f),
                WavetableEvents.Set(19200, W.Osc1Table, 2f),
            };
            float[] changed = WavetableSynthTests.Run(_bank.Bank, Plain(0), events, frames).left;
            var steady = new float[3][];
            for (int t = 0; t < 3; t++) steady[t] = WavetableSynthTests.Run(_bank.Bank, Plain(t), new List<SynthEvent> { events[0] }, frames).left;

            var lines = new List<string>();
            int[] at = { 9600, 19200 };
            for (int k = 0; k < at.Length; k++)
            {
                float[] a = steady[k], b = steady[k + 1];
                int from = at[k] - 4 * Block, to = at[k] + 8 * Block;
                float stepA = LargestStep(a, from, to), stepB = LargestStep(b, from, to);
                float difference = 0f;
                for (int i = from; i < to; i++) difference = Math.Max(difference, Math.Abs(a[i] - b[i]));
                float step = LargestStep(changed, from, to);
                float bound = Math.Max(stepA, stepB) + difference / Block;
                lines.Add(Inv($"change {k + 1} at {at[k]}: largest step {step:F5}; steady {stepA:F5} and {stepB:F5}; the tables differ by up to {difference:F5}; bound {bound:F5}"));
                Assert.That(step, Is.LessThanOrEqualTo(bound * 1.01f + 1e-6f), lines[lines.Count - 1]);
                // Before the change the note is the old table's, and one block after it the new one's (the phase is shared).
                for (int i = at[k] - 2 * Block; i < at[k] - Block; i++) Assert.That(changed[i], Is.EqualTo(a[i]).Within(1e-6f));
                for (int i = at[k] + 3 * Block; i < at[k] + 4 * Block; i++) Assert.That(changed[i], Is.EqualTo(b[i]).Within(1e-6f));
            }
            Debug.Log("P5M10 table change: " + string.Join("; ", lines));
        }
    }
}
