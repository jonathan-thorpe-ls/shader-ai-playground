// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.2, M2). Band-limited levels of a wavetable by
// truncating each frame's spectrum, one level per octave: the usual "mipmapped" wavetable, as
// described by P. Burk, "Band Limited Oscillators Using Wave Table Synthesis", in K. Greenebaum
// (ed.), "Audio Anecdotes II", 2004 [memory], derived here from the DFT directly. The FFT is the
// iterative radix-2 Cooley-Tukey form.

using System;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The samples of a wavetable (phase 5 plan §5.2): <see cref="frameCount"/> frames of one cycle
    /// each, stored as <see cref="WavetableBuilder.LevelCount"/> levels of
    /// <see cref="WavetableBuilder.FrameSize"/> samples per frame. Level 0 holds every harmonic up
    /// to 1024, level k up to 1024 &gt;&gt; k, the last the fundamental alone. Laid out level by
    /// level, then frame by frame: sample i of frame f at level k is
    /// <c>samples[(k * frameCount + f) * FrameSize + i]</c>.
    /// </summary>
    public sealed class WavetableData
    {
        public int frameCount;
        public float[] samples;

        public int LevelCount => WavetableBuilder.LevelCount;

        /// <summary>The offset of a frame's cycle at a level.</summary>
        public int Offset(int level, int frame) => (level * frameCount + frame) * WavetableBuilder.FrameSize;
    }

    /// <summary>
    /// Builds the levels of a wavetable from its frames (phase 5 plan §5.2). Managed and
    /// allocating: called when a table is imported, by tests and by a later run-time import, never
    /// on the audio thread and never at note-on. The same frames always give the same bytes.
    /// </summary>
    public static class WavetableBuilder
    {
        public const int FrameSize = 2048;
        public const int MaxFrames = 64;
        public const int MinFrames = 1;
        /// <summary>Harmonics of level 0: half the frame size.</summary>
        public const int MaxHarmonic = FrameSize / 2;
        /// <summary>1024, 512, ... 2, 1 harmonics: eleven levels.</summary>
        public const int LevelCount = 11;

        /// <summary>The highest harmonic of a level.</summary>
        public static int LevelHarmonics(int level) => MaxHarmonic >> level;

        /// <summary>
        /// The levels of <paramref name="frames"/>, each one cycle of any power-of-two length of at
        /// least 2 (a longer cycle is brought to <see cref="FrameSize"/> by its spectrum, so an
        /// oversampled cycle loses only harmonics above 1024). DC is removed from every frame.
        /// </summary>
        public static WavetableData Build(float[][] frames)
        {
            if (frames == null || frames.Length < MinFrames || frames.Length > MaxFrames)
                throw new ArgumentException($"A wavetable has {MinFrames} to {MaxFrames} frames.", nameof(frames));
            int count = frames.Length;
            var data = new WavetableData { frameCount = count, samples = new float[LevelCount * count * FrameSize] };
            var re = new double[FrameSize];
            var im = new double[FrameSize];
            var harmonicsRe = new double[MaxHarmonic + 1];
            var harmonicsIm = new double[MaxHarmonic + 1];
            for (int f = 0; f < count; f++)
            {
                Harmonics(frames[f], harmonicsRe, harmonicsIm);
                for (int level = 0; level < LevelCount; level++)
                {
                    int top = LevelHarmonics(level);
                    Array.Clear(re, 0, FrameSize);
                    Array.Clear(im, 0, FrameSize);
                    // Hermitian spectrum of the cycle: bins h and N - h, DC left at 0.
                    for (int h = 1; h <= top; h++)
                    {
                        re[h] = harmonicsRe[h];
                        im[h] = harmonicsIm[h];
                        if (h < FrameSize - h)
                        {
                            re[FrameSize - h] = harmonicsRe[h];
                            im[FrameSize - h] = -harmonicsIm[h];
                        }
                    }
                    // The Nyquist bin of the frame is real: keep its real part only.
                    if (top == MaxHarmonic) im[MaxHarmonic] = 0;
                    Inverse(re, im);
                    int offset = data.Offset(level, f);
                    for (int i = 0; i < FrameSize; i++) data.samples[offset + i] = (float)re[i];
                }
            }
            return data;
        }

        /// <summary>
        /// The complex amplitudes of harmonics 1 to 1024 of one cycle, scaled as bins of a
        /// <see cref="FrameSize"/>-point DFT (so an inverse DFT of them gives the cycle back at
        /// that length). Harmonics a shorter cycle cannot hold are 0.
        /// </summary>
        public static void Harmonics(float[] cycle, double[] outRe, double[] outIm)
        {
            int n = cycle.Length;
            if (n < 2 || (n & (n - 1)) != 0) throw new ArgumentException("A cycle's length is a power of two, 2 or more.", nameof(cycle));
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n; i++) re[i] = cycle[i];
            Fft(re, im, false);
            double scale = (double)FrameSize / n;
            Array.Clear(outRe, 0, outRe.Length);
            Array.Clear(outIm, 0, outIm.Length);
            int top = Math.Min(MaxHarmonic, n / 2);
            for (int h = 1; h <= top; h++)
            {
                outRe[h] = re[h] * scale;
                outIm[h] = h == n / 2 ? 0 : im[h] * scale;
            }
            // A cycle shorter than the frame: its own Nyquist bin (real, A n for a cosine of
            // amplitude A) becomes bin h of the longer frame, which holds A N / 2 on each side.
            if (n < FrameSize) outRe[n / 2] *= 0.5;
        }

        /// <summary>One cycle of <paramref name="length"/> samples from harmonic amplitudes and phases (sine phase 0 at the cycle's start).</summary>
        public static float[] FromHarmonics(double[] amplitude, double[] phase, int length = FrameSize)
        {
            var re = new double[length];
            var im = new double[length];
            int top = Math.Min(amplitude.Length - 1, length / 2 - 1);
            for (int h = 1; h <= top; h++)
            {
                if (amplitude[h] == 0) continue;
                double p = phase != null ? phase[h] : 0;
                // a sin(2 pi h t + p) = (a / 2j) e^{j(...)} - ...: bin h = (a / 2) (sin p - j cos p) * N.
                double c = 0.5 * amplitude[h] * length;
                re[h] = c * Math.Sin(p);
                im[h] = -c * Math.Cos(p);
                re[length - h] = re[h];
                im[length - h] = -im[h];
            }
            Inverse(re, im);
            var cycle = new float[length];
            for (int i = 0; i < length; i++) cycle[i] = (float)re[i];
            return cycle;
        }

        /// <summary>Inverse DFT in place (scaled by 1 / N), real part in <paramref name="re"/>.</summary>
        static void Inverse(double[] re, double[] im)
        {
            Fft(re, im, true);
            double s = 1.0 / re.Length;
            for (int i = 0; i < re.Length; i++)
            {
                re[i] *= s;
                im[i] *= s;
            }
        }

        /// <summary>In-place iterative radix-2 FFT; <paramref name="inverse"/> uses e^{+j}. Unscaled.</summary>
        public static void Fft(double[] re, double[] im, bool inverse)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    (re[i], re[j]) = (re[j], re[i]);
                    (im[i], im[j]) = (im[j], im[i]);
                }
            }
            double sign = inverse ? 1 : -1;
            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = sign * 2 * Math.PI / len;
                for (int i = 0; i < n; i += len)
                {
                    for (int k = 0; k < len / 2; k++)
                    {
                        // Each twiddle from its own angle: no drift over long transforms.
                        double wr = Math.Cos(angle * k), wi = Math.Sin(angle * k);
                        int a = i + k, b = a + len / 2;
                        double tr = re[b] * wr - im[b] * wi;
                        double ti = re[b] * wi + im[b] * wr;
                        re[b] = re[a] - tr;
                        im[b] = im[a] - ti;
                        re[a] += tr;
                        im[a] += ti;
                    }
                }
            }
        }
    }
}
