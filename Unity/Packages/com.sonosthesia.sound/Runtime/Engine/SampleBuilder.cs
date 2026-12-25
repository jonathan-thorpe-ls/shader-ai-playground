// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5 and D8, M9). The halvings go through a
// half-band filter designed by the window method with J. F. Kaiser's window (1974).

using System;
using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>A sample ready for native memory, laid out as <see cref="SampleDescriptor"/> reads it.</summary>
    public sealed class SampleData
    {
        public float[] samples;
        public int frames, loopStart;
        public float sampleRate, rootHz;
    }

    /// <summary>Makes a <see cref="SampleData"/> of a recording: its loop joined, its halvings filtered. Main thread, or an importer.</summary>
    public static class SampleBuilder
    {
        /// <summary>Ten minutes at 48 kHz: more is a mistake, not an instrument's sample.</summary>
        public const int MaxFrames = 48000 * 600;
        const int HalfTaps = 47;
        /// <summary>What is worked out past the end, for the filters of every level.</summary>
        const int Margin = SampleDescriptor.Guard + (2 * HalfTaps << SampleDescriptor.LevelCount);
        /// <summary>A sample that plays to its end goes to 0 over this, whatever its recording does.</summary>
        const float ExitSeconds = 0.003f;

        /// <param name="loopStart">The first frame of the loop.</param>
        /// <param name="loopEnd">The frame after its last; 0 or less for no loop.</param>
        /// <param name="crossfadeSeconds">How long, before the loop's end, the sound passes into what comes before its start.</param>
        public static SampleData Build(float[] recording, float sampleRate, float rootHz, int loopStart = 0, int loopEnd = 0, float crossfadeSeconds = 0f)
        {
            if (recording == null || recording.Length < 2) throw new ArgumentException("the sample is empty.");
            if (recording.Length > MaxFrames) throw new ArgumentException($"the sample has {recording.Length} frames, more than {MaxFrames}.");
            if (!(sampleRate > 0f) || !(rootHz > 0f)) throw new ArgumentException("a sample needs a rate and a root above 0.");
            bool looped = loopEnd > 0;
            if (looped && (loopStart < 0 || loopEnd > recording.Length || loopEnd - loopStart < 16))
                throw new ArgumentException($"a loop from {loopStart} to {loopEnd} is not inside {recording.Length} frames, or is under 16.");
            int frames = looped ? loopEnd : recording.Length;
            var level = new float[frames + Margin];
            Array.Copy(recording, level, frames);
            if (looped)
            {
                Join(level, loopStart, loopEnd, Math.Min((int)(crossfadeSeconds * sampleRate), Math.Min(loopStart, loopEnd - loopStart)));
                for (int i = frames; i < level.Length; i++) level[i] = level[i - (loopEnd - loopStart)];
            }
            else
            {
                int exit = Math.Min(frames, (int)(ExitSeconds * sampleRate));
                for (int i = 0; i < exit; i++) level[frames - 1 - i] *= i / (float)exit;
            }

            var data = new SampleData { samples = new float[SampleDescriptor.TotalLength(frames)], frames = frames, loopStart = looped ? loopStart : -1, sampleRate = sampleRate, rootHz = rootHz };
            int at = 0;
            for (int l = 0; l < SampleDescriptor.LevelCount; l++)
            {
                if (l > 0) level = Halve(level);
                int length = SampleDescriptor.LevelLength(frames, l);
                Array.Copy(level, 0, data.samples, at + SampleDescriptor.Pad, Math.Min(level.Length, length - SampleDescriptor.Pad));
                at += length;
            }
            return data;
        }

        /// <summary>
        /// The end of the loop passes into what comes before its start, at even power whatever the two
        /// have in common: a tone in phase keeps its level, and so does a noise.
        /// </summary>
        static void Join(float[] x, int start, int end, int count)
        {
            if (count < 2) return;
            int length = end - start;
            double ab = 0, aa = 1e-20, bb = 1e-20;
            for (int i = end - count; i < end; i++)
            {
                double a = x[i], b = x[i - length];
                ab += a * b;
                aa += a * a;
                bb += b * b;
            }
            double alike = Math.Max(-0.9, Math.Min(1, ab / Math.Sqrt(aa * bb)));
            for (int i = 0; i < count; i++)
            {
                double t = (i + 1.0) / count, u = 1 - t;
                double gain = 1 / Math.Sqrt(t * t + u * u + 2 * alike * t * u);
                x[end - count + i] = (float)((x[end - count + i] * u + x[start - count + i] * t) * gain);
            }
        }

        static readonly double[] Filter = HalfBandFilter();

        /// <summary>The taps at the odd places 1, 3, 5...: the others are 0, and the middle one half.</summary>
        static double[] HalfBandFilter()
        {
            const double beta = 8.0;
            var taps = new double[(HalfTaps + 1) / 2];
            double sum = 0;
            for (int k = 0; k < taps.Length; k++)
            {
                int n = 2 * k + 1;
                double r = n / (HalfTaps + 1.0);
                taps[k] = Math.Sin(0.5 * Math.PI * n) / (Math.PI * n) * Bessel0(beta * Math.Sqrt(1 - r * r)) / Bessel0(beta);
                sum += taps[k];
            }
            for (int k = 0; k < taps.Length; k++) taps[k] *= 0.25 / sum;
            return taps;
        }

        static double Bessel0(double x)
        {
            double term = 1, sum = 1;
            for (int k = 1; k < 60; k++)
            {
                term *= x * x / (4.0 * k * k);
                sum += term;
            }
            return sum;
        }

        /// <summary>Half the rate; sample n of the result is where sample 2n was.</summary>
        static float[] Halve(float[] x)
        {
            var y = new float[(x.Length + 1) / 2];
            for (int n = 0; n < y.Length; n++)
            {
                double sum = 0.5 * x[2 * n];
                for (int k = 0; k < Filter.Length; k++)
                {
                    int d = 2 * k + 1, a = 2 * n - d, b = 2 * n + d;
                    sum += Filter[k] * ((a >= 0 ? x[a] : 0f) + (b < x.Length ? x[b] : 0f));
                }
                y[n] = (float)sum;
            }
            return y;
        }
    }
}
