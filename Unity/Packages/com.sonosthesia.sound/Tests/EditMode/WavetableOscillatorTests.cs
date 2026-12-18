// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.3, M3).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections.LowLevel.Unsafe;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The wavetable oscillator and its warps (phase 5 plan §5.3, M3).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public unsafe class WavetableOscillatorTests
    {
        const int Sr = 48000;
        const int Block = SubtractiveSynth.ControlBlockFrames;
        const int Start = 1024;

        // ------------------------------------------------------------------ tables

        /// <summary>A table built from its recipe, copied to native memory as the store does.</summary>
        public sealed class Table : IDisposable
        {
            public readonly string name;
            public readonly WavetableDescriptor descriptor;

            public Table(string name, WavetableData data)
            {
                this.name = name;
                long bytes = (long)data.samples.Length * sizeof(float);
                var p = (float*)UnsafeUtility.Malloc(bytes, 64, Unity.Collections.Allocator.Persistent);
                fixed (float* s = data.samples) UnsafeUtility.MemCpy(p, s, bytes);
                descriptor = new WavetableDescriptor { samples = p, frameCount = data.frameCount };
            }

            public void Dispose()
            {
                if (descriptor.samples != null) UnsafeUtility.Free(descriptor.samples, Unity.Collections.Allocator.Persistent);
            }
        }

        static Dictionary<string, Table> _tables;

        /// <summary>The sixteen factory tables, by name, built once for the fixture.</summary>
        static Dictionary<string, Table> Tables()
        {
            if (_tables != null) return _tables;
            _tables = new Dictionary<string, Table>();
            foreach (var (_, recipe) in WavetableBuilderTests.FactoryRecipes())
                _tables[recipe.name] = new Table(recipe.name, WavetableGenerators.Build(recipe));
            return _tables;
        }

        [OneTimeTearDown]
        public void FreeTables()
        {
            if (_tables == null) return;
            foreach (Table t in _tables.Values) t.Dispose();
            _tables = null;
        }

        static Table Get(string name) => Tables()[name];

        // ------------------------------------------------------------------ rendering

        public static double Hz(double note) => 440.0 * Math.Pow(2.0, (note - 69.0) / 12.0);

        /// <summary>The settings of one render; <see cref="position"/> may follow a function of time in seconds.</summary>
        public struct Setup
        {
            public WarpMode warp;
            public float amount;
            public float position;
            public Func<double, float> positionAt;
            public bool linear;
            public float extraLevels;
            /// <summary>Levels below this read through the sinc kernel; 0 for the oscillator's default.</summary>
            public int sincBelow;
        }

        /// <summary>
        /// <paramref name="frames"/> samples of one oscillator at a sample rate, in control blocks of
        /// 32 frames at 48 kHz (scaled with the rate, so the ramps match). The position, if it moves,
        /// is the value at each block's end, ramped within it.
        /// </summary>
        public static float[] Render(WavetableDescriptor table, double hz, Setup s, int frames, int sampleRate = Sr, float foldFloorHz = 20000f)
        {
            var osc = new WavetableOscillator { warp = s.warp, linear = s.linear };
            osc.Init(sampleRate, foldFloorHz);
            if (s.sincBelow > 0) osc.sincBelow = s.sincBelow;
            osc.SetTable(table);
            int block = Block * sampleRate / Sr;
            var y = new float[frames];
            for (int start = 0; start < frames; start += block)
            {
                int n = Math.Min(block, frames - start);
                float position = s.positionAt != null ? s.positionAt((start + n) / (double)sampleRate) : s.position;
                osc.SetBlock((float)hz, position, s.amount, s.extraLevels);
                for (int i = 0; i < n; i++) y[start + i] = osc.Next((i + 1) / (float)n);
            }
            return y;
        }

        /// <summary>The oversampled aliasing measure (§5.1) of one oscillator setup.</summary>
        public static OversampledAliasing.Result Aliasing(WavetableDescriptor table, double hz, Setup s)
        {
            int frames = Start + Spectrum.AliasingFftSize;
            float[] r48 = Render(table, hz, s, frames);
            // The reference lets nothing fold: harmonics up to 96 kHz at 192 kHz, the decimator keeps 0 to 20 kHz.
            float[] r192 = Render(table, hz, s, OversampledAliasing.ReferenceFrames(frames), Sr * OversampledAliasing.Factor, Sr * OversampledAliasing.Factor / 2f);
            return OversampledAliasing.Measure(r48, r192, Start, hz);
        }

        // ------------------------------------------------------------------ frequency and purity

        /// <summary>Frequency within 0.01 cent at notes 24, 60 and 108 (plan M3), from upward zero crossings over 10 s.</summary>
        [Test, Category("P5M3")]
        public void FrequencyIsWithinAHundredthOfACent([Values(24, 60, 108)] int note)
        {
            double hz = Hz(note);
            float[] y = Render(Get("Basics").descriptor, hz, new Setup(), 10 * Sr);
            double first = -1, last = -1;
            int count = 0;
            for (int i = Start; i < y.Length; i++)
            {
                if (y[i - 1] < 0 && y[i] >= 0)
                {
                    double t = i - 1 + y[i - 1] / (double)(y[i - 1] - y[i]);
                    if (first < 0) first = t;
                    else count++;
                    last = t;
                }
            }
            double measured = count * (double)Sr / (last - first);
            double cents = 1200 * Math.Log(measured / hz, 2);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "P5M3 frequency, note {0}: {1:F6} Hz against {2:F6} Hz, {3:F5} cent", note, measured, hz, cents));
            Assert.That(Math.Abs(cents), Is.LessThan(0.01));
        }

        /// <summary>
        /// At position 0 of Basics (a sine) the output is a sine: what is left after the best fit
        /// of a sine at the note's frequency is under -100 dB (plan M3), which bounds every other component.
        /// </summary>
        [Test, Category("P5M3")]
        public void PositionZeroOfBasicsIsASine([Values(24, 60, 96)] int note, [Values(false, true)] bool linear)
        {
            double hz = Hz(note);
            // The oscillator runs at its single-precision increment (3.5e-8 off at most): fit at that
            // frequency, or the fit's own drift over a second is what is measured.
            var probe = new WavetableOscillator();
            probe.Init(Sr);
            probe.SetBlock((float)hz, 0f, 0f);
            double actual = probe.IncrementTarget * (double)Sr;
            int n = Sr;
            float[] y = Render(Get("Basics").descriptor, hz, new Setup { linear = linear }, Start + n);
            // Least squares on sin and cos at the known frequency.
            double ss = 0, cc = 0, sc = 0, ys = 0, yc = 0;
            for (int i = Start; i < Start + n; i++)
            {
                double w = 2 * Math.PI * actual * i / Sr;
                double s = Math.Sin(w), c = Math.Cos(w);
                ss += s * s; cc += c * c; sc += s * c; ys += y[i] * s; yc += y[i] * c;
            }
            double det = ss * cc - sc * sc;
            double a = (ys * cc - yc * sc) / det, b = (yc * ss - ys * sc) / det;
            double residual = 0, energy = 0;
            for (int i = Start; i < Start + n; i++)
            {
                double w = 2 * Math.PI * actual * i / Sr;
                double fit = a * Math.Sin(w) + b * Math.Cos(w);
                residual += (y[i] - fit) * (y[i] - fit);
                energy += fit * fit;
            }
            double db = 10 * Math.Log10(residual / energy);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "P5M3 sine purity, note {0}, {1}: residual {2:F1} dB", note, linear ? "linear" : "Hermite", db));
            Assert.That(db, Is.LessThan(-100));
        }

        /// <summary>Each warp at amount 0 gives the samples of no warp (plan M3).</summary>
        [Test, Category("P5M3")]
        public void EachWarpAtAmountZeroIsNoWarp([Values(WarpMode.Bend, WarpMode.Sync, WarpMode.Mirror, WarpMode.Squeeze, WarpMode.Spectrum)] WarpMode warp)
        {
            WavetableDescriptor t = Get("Vowels").descriptor;
            float[] none = Render(t, Hz(57), new Setup { position = 0.4f }, Sr / 4);
            float[] zero = Render(t, Hz(57), new Setup { position = 0.4f, warp = warp, amount = 0f }, Sr / 4);
            for (int i = 0; i < none.Length; i++)
                Assert.That(BitConverter.SingleToInt32Bits(zero[i]), Is.EqualTo(BitConverter.SingleToInt32Bits(none[i])), "sample " + i);
        }

        /// <summary>
        /// Each warp's map stays in the cycle, reports its own slope, and from an amount of a tenth
        /// on has no jump of slope anywhere, the cycle's join included (M3: the kinks of the first
        /// design aliased at -26 to -37 dB).
        /// </summary>
        [Test, Category("P5M3")]
        public void WarpsMapTheCycleSmoothlyAndReportTheirSlope([Values(WarpMode.Bend, WarpMode.Mirror, WarpMode.Squeeze, WarpMode.Sync)] WarpMode warp,
            [Values(-1f, -0.5f, 0.1f, 0.5f, 1f)] float amount)
        {
            if (warp != WarpMode.Bend && amount < 0) amount = -amount;
            const int n = 200000;
            double worstSlopeError = 0, worstSlopeJump = 0;
            double maxSlope = 0;
            float previousW = WavetableOscillator.Warp(warp, 0f, amount, out float previousSlope, out _);
            float firstSlope = previousSlope;
            for (int i = 1; i <= n; i++)
            {
                float p = i == n ? 0.9999999f : i / (float)n;
                float w = WavetableOscillator.Warp(warp, p, amount, out float slope, out float gain);
                Assert.That(w, Is.InRange(0f, 1f));
                Assert.That(gain, Is.InRange(0f, 1f));
                // The change of the map over one step, taken round the cycle (1 and 0 are the same point).
                double dw = w - previousW;
                if (warp == WarpMode.Sync || warp == WarpMode.Squeeze) dw -= Math.Round(dw);
                double numeric = dw * n;
                if (Math.Abs(numeric - 0.5 * (slope + previousSlope)) > worstSlopeError && i < n)
                    worstSlopeError = Math.Abs(numeric - 0.5 * (slope + previousSlope));
                worstSlopeJump = Math.Max(worstSlopeJump, Math.Abs(slope - previousSlope));
                maxSlope = Math.Max(maxSlope, Math.Abs(slope));
                previousW = w;
                previousSlope = slope;
            }
            worstSlopeJump = Math.Max(worstSlopeJump, Math.Abs(previousSlope - firstSlope));
            Debug.Log(FormattableString.Invariant($"P5M3 warp map {warp} {amount}: slope error {worstSlopeError:E2}, largest slope step {worstSlopeJump:E2}"));
            Assert.That(worstSlopeError, Is.LessThan(0.05 * (1 + maxSlope)), "the reported slope is the map's");
            // Sync resets the cycle on purpose (its window closes there); the others join smoothly.
            if (warp != WarpMode.Sync) Assert.That(worstSlopeJump, Is.LessThan(0.02), "no jump of slope");
        }

        // ------------------------------------------------------------------ aliasing

        public static readonly int[] Notes = { 24, 36, 48, 60, 72, 84, 96, 108 };
        public static readonly int[] WarpNotes = { 24, 36, 48, 60, 72, 84 };
        static readonly float[] Positions = { 0f, 0.5f, 1f };
        /// <summary>Tables whose frames are steps on purpose: reported, not held to the targets (plan §5.3).</summary>
        static readonly HashSet<string> Reported = new HashSet<string> { "Bit Steps" };

        // The targets, fixed at M3 (plan §5.3 gave them as starting values; the log of M3 has the reasoning).
        public const double NoWarpBelow10k = -80, NoWarpUpTo20k = -60, WarpBelow10k = -60;

        static Func<double, float> Sweep => t => (float)Math.Min(1.0, t);

        struct Row
        {
            public string table, setup;
            public int note;
            public OversampledAliasing.Result r;
            public bool held;
        }

        static string Format(List<Row> rows)
        {
            var lines = new List<string>();
            foreach (Row row in rows)
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} | {1} | {2} | {3:F1} | {4:F1} | {5:F0}{6}",
                    row.table, row.setup, row.note, row.r.below10kDb, row.r.upTo20kDb, row.r.worstHz, row.held ? "" : " (reported)"));
            return string.Join("\n", lines);
        }

        static List<Row> MeasureNoWarp(IEnumerable<string> tables, int[] notes, bool linear, int sincBelow = 0)
        {
            var rows = new List<Row>();
            foreach (string name in tables)
            {
                Table table = Get(name);
                foreach (int note in notes)
                {
                    foreach (float p in Positions)
                        rows.Add(new Row { table = name, setup = "position " + p.ToString(CultureInfo.InvariantCulture), note = note,
                            r = Aliasing(table.descriptor, Hz(note), new Setup { position = p, linear = linear, sincBelow = sincBelow }), held = !Reported.Contains(name) });
                    rows.Add(new Row { table = name, setup = "sweep", note = note,
                        r = Aliasing(table.descriptor, Hz(note), new Setup { positionAt = Sweep, linear = linear, sincBelow = sincBelow }), held = !Reported.Contains(name) });
                }
            }
            return rows;
        }

        static List<Row> MeasureWarps(IEnumerable<string> tables, int[] notes)
        {
            var rows = new List<Row>();
            foreach (string name in tables)
            {
                Table table = Get(name);
                foreach (WarpMode warp in new[] { WarpMode.Bend, WarpMode.Sync, WarpMode.Mirror, WarpMode.Squeeze, WarpMode.Spectrum })
                foreach (float amount in new[] { 0.5f, 1f })
                foreach (int note in notes)
                    rows.Add(new Row { table = name, setup = warp + " " + amount.ToString(CultureInfo.InvariantCulture), note = note,
                        r = Aliasing(table.descriptor, Hz(note), new Setup { position = 0.5f, warp = warp, amount = amount }),
                        held = !Reported.Contains(name) && note <= 84 });
            }
            return rows;
        }

        static void AssertNoWarp(List<Row> rows)
        {
            foreach (Row row in rows)
            {
                if (!row.held) continue;
                Assert.That(row.r.below10kDb, Is.LessThanOrEqualTo(NoWarpBelow10k), $"{row.table}, {row.setup}, note {row.note}: {row.r}");
                Assert.That(row.r.upTo20kDb, Is.LessThanOrEqualTo(NoWarpUpTo20k), $"{row.table}, {row.setup}, note {row.note}: {row.r}");
            }
        }

        /// <summary>A quick subset of the targets, in every run: three tables of different kinds.</summary>
        [Test, Category("P5M3")]
        public void ThreeTablesMeetTheTargetsWithNoWarp()
        {
            List<Row> rows = MeasureNoWarp(new[] { "Basics", "Spectral Noise", "Vowels" }, new[] { 24, 60, 96, 108 }, false);
            Debug.Log("P5M3 aliasing, three tables (table | setup | note | below 10 kHz | up to 20 kHz | worst Hz):\n" + Format(rows));
            AssertNoWarp(rows);
        }

        [Test, Category("P5M3")]
        public void TwoTablesMeetTheWarpTargets()
        {
            List<Row> rows = MeasureWarps(new[] { "Basics", "Vowels" }, new[] { 36, 60, 84 });
            Debug.Log("P5M3 aliasing, warps (table | setup | note | below 10 kHz | up to 20 kHz | worst Hz):\n" + Format(rows));
            foreach (Row row in rows)
                if (row.held) Assert.That(row.r.below10kDb, Is.LessThanOrEqualTo(WarpBelow10k), $"{row.table}, {row.setup}, note {row.note}: {row.r}");
        }

        /// <summary>Every factory table, positions 0, 0.5, 1 and a sweep, notes 24 to 108 (plan §5.3). About a minute.</summary>
        [Test, Explicit("Every table, about four minutes"), Category("P5M3Table"), Timeout(1800000)]
        public void EveryTableMeetsTheTargetsWithNoWarp()
        {
            var names = new List<string>(Tables().Keys);
            names.Sort(StringComparer.Ordinal);
            List<Row> rows = MeasureNoWarp(names, Notes, false);
            Debug.Log("P5M3 aliasing, every table, no warp (table | setup | note | below 10 kHz | up to 20 kHz | worst Hz):\n" + Format(rows));
            AssertNoWarp(rows);
        }

        /// <summary>Every factory table under each warp at amounts 0.5 and 1, position 0.5, notes 24 to 84 held, above reported.</summary>
        [Test, Explicit("Every table and warp, about nine minutes"), Category("P5M3Table"), Timeout(1800000)]
        public void EveryTableMeetsTheWarpTargets()
        {
            var names = new List<string>(Tables().Keys);
            names.Sort(StringComparer.Ordinal);
            List<Row> rows = MeasureWarps(names, new[] { 24, 48, 72, 84, 96, 108 });
            Debug.Log("P5M3 aliasing, every table, warps (table | setup | note | below 10 kHz | up to 20 kHz | worst Hz):\n" + Format(rows));
            var failures = new List<string>();
            foreach (Row row in rows)
                if (row.held && row.r.below10kDb > WarpBelow10k) failures.Add($"{row.table}, {row.setup}, note {row.note}: {row.r}");
            Assert.That(failures, Is.Empty);
        }

        /// <summary>
        /// The read along the cycle (plan M3: Hermite against linear, and since M3 which levels go
        /// through the sinc kernel): the worst no-warp figures of each choice over four tables and
        /// four notes, and its cost a sample at a note that reads a sinc level (36) and one that does
        /// not (72).
        /// </summary>
        [Test, Explicit("Six choices, about four minutes"), Category("P5M3Table"), Timeout(1800000)]
        public void ReadChoices()
        {
            string[] tables = { "Basics", "Spectral Noise", "Vowels", "Glass" };
            int[] notes = { 24, 36, 48, 60, 72, 96 };
            var choices = new (string name, int sincBelow, bool linear)[]
            {
                ("sinc below level 4, Hermite above (kept)", 4, false),
                ("sinc below level 3, Hermite above", 3, false),
                ("sinc below level 5, Hermite above", 5, false),
                ("Hermite everywhere", 1, false),
                ("sinc below level 4, linear above", 4, true),
                ("linear everywhere", 1, true),
            };
            var lines = new List<string>();
            double kept = 0;
            foreach (var (name, sincBelow, linear) in choices)
            {
                List<Row> rows = MeasureNoWarp(tables, notes, linear, sincBelow);
                double b = -300, u = -300;
                string where = "";
                foreach (Row r in rows)
                {
                    if (r.r.below10kDb > b) { b = r.r.below10kDb; where = $"{r.table}, {r.setup}, note {r.note}"; }
                    u = Math.Max(u, r.r.upTo20kDb);
                }
                if (sincBelow == WavetableOscillator.DefaultSincBelow && !linear) kept = b;
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: worst {1:F1} dB below 10 kHz ({2}), {3:F1} dB up to 20 kHz; {4:F2} ns a sample at note 36, {5:F2} at note 72",
                    name, b, where, u, CostPerSample(WarpMode.None, linear, sincBelow, 36), CostPerSample(WarpMode.None, linear, sincBelow, 72)));
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "P5M3 read choices ({0}; notes {1}; positions 0, 0.5, 1 and a sweep):\n{2}",
                string.Join(", ", tables), string.Join(", ", notes), string.Join("\n", lines)));
            Assert.That(kept, Is.LessThanOrEqualTo(NoWarpBelow10k));
        }

        // ------------------------------------------------------------------ stepping (Z7)

        /// <summary>
        /// Z7 (plan §5.3): Vowels at note 60, its position from 0.2 to 0.8 and back at 2 Hz, sent
        /// every 800 frames (60 Hz) and ramped over each interval as the voice's smoother does (one
        /// interval late), against the floor: straight lines between the same points through the same
        /// delay, read exactly at every sample. Both are compared with the trajectory itself, delayed alike.
        /// </summary>
        [Test, Category("P5M3")]
        public void StreamedPositionIsWithinOneDecibelOfItsFloor()
        {
            const int interval = 800, frames = Sr * 3, lead = Sr / 2;
            WavetableDescriptor table = Get("Vowels").descriptor;
            double hz = Hz(60);
            static double Trajectory(double seconds) => 0.5 - 0.3 * Math.Cos(2 * Math.PI * 2 * seconds);
            // Exact per-sample readings through the per-sample offset: the block value is 0.
            float[] Exact(Func<int, double> positionAt)
            {
                var osc = new WavetableOscillator();
                osc.Init(Sr);
                osc.SetTable(table);
                var y = new float[frames];
                for (int s = 0; s < frames; s += Block)
                {
                    osc.SetBlock((float)hz, 0f, 0f);
                    for (int i = 0; i < Block; i++) y[s + i] = osc.Next((i + 1) / (float)Block, 0f, (float)positionAt(s + i + 1));
                }
                return y;
            }
            // The send at frame k·interval holds the trajectory there; it is reached one interval later.
            double Line(int frame)
            {
                double u = frame / (double)interval - 1;
                if (u <= 0) return Trajectory(0);
                int k = (int)Math.Floor(u);
                double f = u - k;
                double a = Trajectory(k * interval / (double)Sr), b = Trajectory((k + 1) * interval / (double)Sr);
                return a + (b - a) * f;
            }
            float[] reference = Exact(frame => Trajectory(Math.Max(0, frame - interval) / (double)Sr));
            float[] floor = Exact(Line);

            var smoother = new LinearSmoother();
            smoother.Init(Sr / (float)Block, 0f, (float)Trajectory(0));
            var stream = new float[frames];
            {
                var osc = new WavetableOscillator();
                osc.Init(Sr);
                osc.SetTable(table);
                for (int s = 0; s < frames; s += Block)
                {
                    if (s % interval == 0) smoother.SetTargetOver((float)Trajectory(s / (double)Sr), interval / Block);
                    osc.SetBlock((float)hz, smoother.Next(), 0f);
                    for (int i = 0; i < Block; i++) stream[s + i] = osc.Next((i + 1) / (float)Block);
                }
            }
            double Residual(float[] x)
            {
                double e = 0, r = 0;
                for (int i = lead; i < frames; i++)
                {
                    e += (x[i] - reference[i]) * (double)(x[i] - reference[i]);
                    r += reference[i] * (double)reference[i];
                }
                return 10 * Math.Log10(Math.Max(e, 1e-30) / r);
            }
            double streamDb = Residual(stream), floorDb = Residual(floor);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "P5M3 Z7: stream {0:F2} dB, floor of straight lines {1:F2} dB", streamDb, floorDb));
            Assert.That(streamDb, Is.LessThanOrEqualTo(floorDb + 1.0));
        }

        // ------------------------------------------------------------------ cost

        static double CostPerSample(WarpMode warp, bool linear, int sincBelow = 0, int note = 60)
        {
            WavetableDescriptor table = Get("Vowels").descriptor;
            const int frames = 1 << 16;
            var osc = new WavetableOscillator { warp = warp, linear = linear };
            osc.Init(Sr);
            if (sincBelow > 0) osc.sincBelow = sincBelow;
            osc.SetTable(table);
            var y = new float[frames];
            fixed (float* py = y)
            {
                WavetablePrimitivesBurst.ProcessOscillator(&osc, py, frames, Block, (float)Hz(note), 0.37f, 0.6f);
                double best = double.MaxValue;
                for (int run = 0; run < 7; run++)
                {
                    var sw = Stopwatch.StartNew();
                    WavetablePrimitivesBurst.ProcessOscillator(&osc, py, frames, Block, (float)Hz(note), 0.37f, 0.6f);
                    sw.Stop();
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds * 1e6 / frames);
                }
                return best;
            }
        }

        /// <summary>One oscillator, nanoseconds a sample through Burst, with and without each warp (plan M3).</summary>
        [Test, Category("P5M3")]
        public void CostPerSampleThroughBurst()
        {
            var parts = new List<string>();
            foreach (WarpMode warp in new[] { WarpMode.None, WarpMode.Bend, WarpMode.Sync, WarpMode.Mirror, WarpMode.Squeeze, WarpMode.Spectrum })
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:F2}", warp, CostPerSample(warp, false)));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "None linear {0:F2}", CostPerSample(WarpMode.None, true)));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "None at note 36 (a sinc level) {0:F2}", CostPerSample(WarpMode.None, false, 0, 36)));
            parts.Add(string.Format(CultureInfo.InvariantCulture, "Mirror at note 36 {0:F2}", CostPerSample(WarpMode.Mirror, false, 0, 36)));
            Debug.Log("P5M3 cost, ns a sample (Vowels, note 60, position 0.37 between frames, amount 0.6, best of 7 runs of 65 536 samples): " + string.Join(", ", parts));
            Assert.That(CostPerSample(WarpMode.None, false), Is.LessThan(100), "a voice of three oscillators must stay far inside a block");
        }
    }
}
