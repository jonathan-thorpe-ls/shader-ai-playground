// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.1, M1); moved from the tests into the engine at M11, for the bounce and the audition.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>A note of a phrase, in frames of the render (phase 5 plan §5.1).</summary>
    public struct PhraseNote
    {
        public int id;
        public long start;
        /// <summary>The frame of its release (note-off).</summary>
        public long end;
        public float pitch;
        public float velocity;

        public PhraseNote(int id, long start, long end, float pitch, float velocity)
        {
            this.id = id;
            this.start = start;
            this.end = end;
            this.pitch = pitch;
            this.velocity = velocity;
        }
    }

    /// <summary>
    /// The numbers that describe a render (phase 5 plan §5.1, M1). A sound is described by them,
    /// never by an adjective (rule 7): a category, an energy band or a mood is a claim these test.
    /// </summary>
    public struct SoundDescription
    {
        /// <summary>Largest magnitude of either channel, dBFS.</summary>
        public double peakDb;
        /// <summary>RMS of the mid signal while a note is held, dBFS.</summary>
        public double rmsDb;
        /// <summary>Magnitude-weighted mean frequency, 20 Hz to 20 kHz, averaged over 50 ms frames while a note is held.</summary>
        public double centroidHz;
        /// <summary>The standard deviation of the per-frame centroid, in octaves, while a note is held.</summary>
        public double motion;
        /// <summary>
        /// The share of the energy of the amplitude envelope (10 ms RMS under a Hann weighting, every millisecond) at 20 to
        /// 150 Hz, DC included in the whole, while a note is held, the first 100 ms left out: 0 for a steady tone.
        /// </summary>
        public double roughness;
        /// <summary>From the first note's start to half the peak of the 10 ms RMS envelope, timed at the end of the window that reaches it; -1 if it is never reached.</summary>
        public double attackMs;
        /// <summary>From the last note's end to 40 dB under the level held then; -1 if it is not reached before the render ends.</summary>
        public double releaseMs;
        /// <summary>The side signal's energy over the mid signal's while a note is held, dB (-120 for mono).</summary>
        public double width;
        /// <summary>The energy below 250 Hz over the whole, while a note is held.</summary>
        public double lowShare;
        /// <summary>The mean of the mid signal over the render.</summary>
        public double dc;
        /// <summary>Frames the engine's limiter turned down, when the caller knows it; otherwise -1.</summary>
        public long limitedFrames;
        public long nonFinite;

        // For the common words of the macros (Virtual Instrument phase 4, S4).
        /// <summary>Noise over the whole while a note is held, dB: what fills the spectrum between its peaks, from 250 Hz up.</summary>
        public double noiseDb;
        /// <summary>The standard deviation of the level of the 50 ms frames while a note is held, in dB, a steady rise or fall taken out.</summary>
        public double swayDb;
        /// <summary>The energy below 250 Hz over the energy above it while a note is held, dB. It still tells apart what <see cref="lowShare"/> calls 1.</summary>
        public double lowDb;
        /// <summary>From the loudest moment of the last note to 20 dB under it; -1 if it is not reached before the render ends.</summary>
        public double decayMs;
        /// <summary>How far the most prominent third of an octave from 600 Hz up stands over what is on both sides of it, dB; 0 for none.</summary>
        public double resonanceDb;
        /// <summary>The level of the two seconds after the last note's end against the held level, dB.</summary>
        public double tailDb;

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "peak {0:F1} dB, rms {1:F1} dB, centroid {2:F0} Hz, motion {3:F3} oct, roughness {4:F4}, attack {5:F1} ms, release {6:F0} ms, width {7:F1} dB, low {8:F3}, dc {9:E1}, limited {10}, non-finite {11}, noise {12:F1} dB, sway {13:F1} dB, low/high {14:F1} dB, decay {15:F0} ms, resonance {16:F1} dB, tail {17:F1} dB",
            peakDb, rmsDb, centroidHz, motion, roughness, attackMs, releaseMs, width, lowShare, dc, limitedFrames, nonFinite, noiseDb, swayDb, lowDb, decayMs, resonanceDb, tailDb);
    }

    /// <summary>
    /// Computes a <see cref="SoundDescription"/> from a stereo render and the frames of its notes
    /// (phase 5 plan §5.1, M1). Managed and allocating: for tests and the Editor's bounce, never
    /// the audio thread.
    /// </summary>
    public static class SoundDescriptors
    {
        public const int FrameMs = 50;
        public const int EnvelopeWindowMs = 10;
        public const double MinHz = 20, MaxHz = 20000;
        /// <summary>A 50 ms frame quieter than this (mid RMS, dBFS) is left out of the centroid and the motion.</summary>
        public const double SilentFrameDb = -90;
        /// <summary>Milliseconds after the held span starts that the roughness leaves out (the attack).</summary>
        public const int RoughnessSkipMs = 100;

        static double Db(double x) => 20 * Math.Log10(Math.Max(x, 1e-12));

        /// <summary>
        /// Describes a render. "While a note is held" is from the earliest start to the latest end
        /// of <paramref name="notes"/>; with no note, the whole render.
        /// </summary>
        public static SoundDescription Describe(float[] left, float[] right, IReadOnlyList<PhraseNote> notes, double sampleRate, long limitedFrames = -1)
        {
            int n = left.Length;
            var mid = new float[n];
            var side = new float[n];
            long nonFinite = 0;
            double peak = 0, dcSum = 0;
            for (int i = 0; i < n; i++)
            {
                float l = left[i], r = right[i];
                if (!float.IsFinite(l) || !float.IsFinite(r))
                {
                    nonFinite++;
                    l = float.IsFinite(l) ? l : 0f;
                    r = float.IsFinite(r) ? r : 0f;
                }
                peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
                mid[i] = 0.5f * (l + r);
                side[i] = 0.5f * (l - r);
                dcSum += mid[i];
            }

            long heldStart = 0, heldEnd = n, firstStart = 0, lastEnd = n;
            if (notes != null && notes.Count > 0)
            {
                heldStart = long.MaxValue;
                heldEnd = long.MinValue;
                foreach (PhraseNote note in notes)
                {
                    heldStart = Math.Min(heldStart, note.start);
                    heldEnd = Math.Max(heldEnd, note.end);
                }
                firstStart = heldStart;
                lastEnd = heldEnd;
                heldStart = Math.Max(0, heldStart);
                heldEnd = Math.Min(n, heldEnd);
            }
            int hs = (int)heldStart, he = (int)Math.Max(heldStart, heldEnd);

            var d = new SoundDescription { peakDb = Db(peak), dc = n > 0 ? dcSum / n : 0, limitedFrames = limitedFrames, nonFinite = nonFinite };

            // Levels and width while held.
            double midEnergy = 0, sideEnergy = 0;
            for (int i = hs; i < he; i++)
            {
                midEnergy += (double)mid[i] * mid[i];
                sideEnergy += (double)side[i] * side[i];
            }
            int held = Math.Max(1, he - hs);
            d.rmsDb = Db(Math.Sqrt(midEnergy / held));
            d.width = midEnergy > 0 && sideEnergy > 0 ? Math.Max(-120, 10 * Math.Log10(sideEnergy / midEnergy)) : -120;

            // Centroid, motion and low share from 50 ms frames, Hann window, zero-padded to 4096.
            int frame = (int)Math.Round(sampleRate * FrameMs / 1000.0);
            const int fft = 4096;
            var re = new double[fft];
            var im = new double[fft];
            var centroids = new List<double>();
            double lowPower = 0, allPower = 0;
            for (int start = hs; start + frame <= he; start += frame)
            {
                double frameEnergy = 0;
                for (int i = 0; i < fft; i++)
                {
                    re[i] = 0;
                    im[i] = 0;
                }
                for (int i = 0; i < frame; i++)
                {
                    double x = mid[start + i];
                    frameEnergy += x * x;
                    re[i] = x * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (frame - 1)));
                }
                if (Db(Math.Sqrt(frameEnergy / frame)) < SilentFrameDb) continue;
                Fft(re, im);
                double sum = 0, weighted = 0;
                for (int k = 1; k <= fft / 2; k++)
                {
                    double hz = k * sampleRate / fft;
                    double power = re[k] * re[k] + im[k] * im[k];
                    allPower += power;
                    if (hz < 250) lowPower += power;
                    if (hz < MinHz || hz > MaxHz) continue;
                    double magnitude = Math.Sqrt(power);
                    sum += magnitude;
                    weighted += magnitude * hz;
                }
                if (sum > 0) centroids.Add(weighted / sum);
            }
            if (centroids.Count > 0)
            {
                double mean = 0, meanOct = 0;
                foreach (double c in centroids)
                {
                    mean += c;
                    meanOct += Math.Log(c, 2);
                }
                mean /= centroids.Count;
                meanOct /= centroids.Count;
                double variance = 0;
                foreach (double c in centroids) variance += Math.Pow(Math.Log(c, 2) - meanOct, 2);
                d.centroidHz = mean;
                d.motion = Math.Sqrt(variance / centroids.Count);
            }
            d.lowShare = allPower > 0 ? lowPower / allPower : 0;
            d.lowDb = allPower > 0 ? Math.Clamp(10 * Math.Log10(Math.Max(lowPower, 1e-12) / Math.Max(allPower - lowPower, 1e-12)), -80, 80) : 0;
            d.swayDb = Sway(mid, hs, he, frame);
            DescribeSpectrum(mid, hs, he, sampleRate, out d.noiseDb, out d.resonanceDb);

            // The amplitude envelope: 10 ms RMS every millisecond, over the whole render.
            double[] envelope = Envelope(mid, sampleRate, out int hop);
            // The first 100 ms after the start are left out, so an attack does not count as roughness.
            d.roughness = Roughness(envelope, sampleRate / hop, hs / hop + RoughnessSkipMs, he / hop);

            // Attack: from the first start to half the envelope's peak while held.
            int windowFrames = (int)Math.Round(sampleRate * EnvelopeWindowMs / 1000.0);
            int e0 = (int)Math.Max(0, firstStart / hop), e1 = (int)Math.Min(envelope.Length, Math.Max(e0, lastEnd / hop));
            double envelopePeak = 0;
            for (int i = e0; i < e1; i++) envelopePeak = Math.Max(envelopePeak, envelope[i]);
            d.attackMs = -1;
            // Windows that start before the note and end in it count too.
            for (int i = (int)Math.Max(0, (firstStart - windowFrames) / hop); i < e1; i++)
            {
                if (envelope[i] < 0.5 * envelopePeak) continue;
                // The window ending at hop i: its time is its end, the frame by which the level was reached.
                d.attackMs = Math.Max(0, (i * (double)hop + EnvelopeWindowMs * sampleRate / 1000.0 - firstStart) * 1000.0 / sampleRate);
                break;
            }

            // Release: from the last end to 40 dB under the level held then.
            d.releaseMs = -1;
            int endIndex = (int)(lastEnd / hop) - EnvelopeWindowMs;
            if (endIndex >= 0 && endIndex < envelope.Length)
            {
                double heldLevel = envelope[endIndex];
                double target = heldLevel * 0.01;
                for (int i = (int)(lastEnd / hop); i < envelope.Length; i++)
                {
                    if (envelope[i] > target) continue;
                    d.releaseMs = Math.Max(0, ((i * (double)hop + EnvelopeWindowMs * sampleRate / 1000.0) - lastEnd) * 1000.0 / sampleRate);
                    break;
                }
                if (heldLevel <= 0) d.releaseMs = 0;
            }

            // The last note's decay from its loudest moment, and what is left after it.
            long lastStart = firstStart;
            if (notes != null)
                foreach (PhraseNote note in notes) lastStart = Math.Max(lastStart, note.start);
            int top = (int)Math.Max(0, lastStart / hop);
            for (int i = top; i < e1; i++)
                if (envelope[i] > envelope[Math.Min(top, envelope.Length - 1)]) top = i;
            d.decayMs = -1;
            for (int i = top; i < envelope.Length; i++)
                if (envelope[i] <= 0.1 * envelope[top])
                {
                    d.decayMs = (i - top) * hop * 1000.0 / sampleRate;
                    break;
                }
            double after = 0;
            int t0 = (int)Math.Min(n, lastEnd), t1 = (int)Math.Min(n, lastEnd + 2 * sampleRate);
            for (int i = t0; i < t1; i++) after += (double)mid[i] * mid[i];
            d.tailDb = t1 > t0 ? Math.Max(-120, Db(Math.Sqrt(after / (t1 - t0))) - d.rmsDb) : -120;
            return d;
        }

        /// <summary>The spread of the frames' levels about their own straight line, in dB; a frame 40 dB under the loudest counts as that.</summary>
        static double Sway(float[] mid, int from, int to, int frame)
        {
            int count = Math.Max(0, (to - from) / frame);
            if (count < 3) return 0;
            var level = new double[count];
            double loudest = -240;
            for (int f = 0; f < count; f++)
            {
                double sum = 0;
                for (int i = from + f * frame, e = i + frame; i < e; i++) sum += (double)mid[i] * mid[i];
                level[f] = Db(Math.Sqrt(sum / frame));
                loudest = Math.Max(loudest, level[f]);
            }
            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (int f = 0; f < count; f++)
            {
                level[f] = Math.Max(level[f], loudest - 40);
                sx += f;
                sy += level[f];
                sxx += (double)f * f;
                sxy += f * level[f];
            }
            double slope = (count * sxy - sx * sy) / (count * sxx - sx * sx), at0 = (sy - slope * sx) / count, squares = 0;
            for (int f = 0; f < count; f++) squares += Math.Pow(level[f] - at0 - slope * f, 2);
            return Math.Sqrt(squares / count);
        }

        /// <summary>
        /// The noise and the resonance of a held sound, from 85 ms frames. In a window of some 280 Hz a
        /// tone leaves valleys between its partials and noise does not: a quarter of noise's bins are
        /// under 0.29 of its mean, so the lower quartile over 0.29 is the noise in that window.
        /// </summary>
        static void DescribeSpectrum(float[] mid, int from, int to, double sampleRate, out double noiseDb, out double resonanceDb)
        {
            const int fft = 4096, window = 24;
            const double quartileOfNoise = 0.2877;
            var re = new double[fft];
            var im = new double[fft];
            var bins = new double[window];
            var mean = new double[fft / 2 + 1];
            double noise = 0, whole = 0;
            int first = (int)Math.Ceiling(250 * fft / sampleRate);
            for (int start = from; start + fft <= to; start += fft)
            {
                for (int i = 0; i < fft; i++)
                {
                    re[i] = mid[start + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (fft - 1)));
                    im[i] = 0;
                }
                Fft(re, im);
                for (int k = 1; k <= fft / 2; k++)
                {
                    re[k] = re[k] * re[k] + im[k] * im[k];
                    mean[k] += re[k];
                    whole += re[k];
                }
                for (int k = first; k + window <= fft / 2; k += window)
                {
                    double sum = 0;
                    for (int i = 0; i < window; i++)
                    {
                        bins[i] = re[k + i];
                        sum += bins[i];
                    }
                    Array.Sort(bins);
                    noise += Math.Min(sum, window * bins[window / 4] / quartileOfNoise);
                }
            }
            noiseDb = whole > 0 ? Math.Max(-120, 10 * Math.Log10(noise / whole + 1e-12)) : -120;

            // Thirds of an octave from 150 Hz to 14 kHz, by their mean power; those from 600 Hz against what is on both sides.
            const int bands = 20;
            var band = new double[bands];
            double peak = 1e-12;
            for (int b = 0; b < bands; b++)
            {
                double lo = 150 * Math.Pow(2, b / 3.0), hi = 150 * Math.Pow(2, (b + 1) / 3.0);
                int k0 = (int)Math.Ceiling(lo * fft / sampleRate), k1 = Math.Max(k0 + 1, (int)Math.Ceiling(hi * fft / sampleRate));
                for (int k = k0; k < k1 && k <= fft / 2; k++) band[b] += mean[k];
                peak = Math.Max(peak, band[b]);
            }
            for (int b = 0; b < bands; b++) band[b] = 10 * Math.Log10(Math.Max(band[b], peak * 1e-6));
            resonanceDb = 0;
            // Over the strongest of them: the edge of a steep filter is no peak, and a band can fall between two partials.
            for (int b = 6; b + 3 < bands; b++)
            {
                if (band[b] < 10 * Math.Log10(peak) - 40) continue;
                resonanceDb = Math.Max(resonanceDb, band[b] - Math.Max(Math.Max(band[b - 3], band[b - 2]), Math.Max(band[b + 2], band[b + 3])));
            }
        }

        /// <summary>
        /// The centroid of each 50 ms frame of the mid signal from <paramref name="from"/> to
        /// <paramref name="to"/>, in Hz, as <see cref="Describe"/> computes it (Hann window, 4096
        /// points, 20 Hz to 20 kHz); a silent frame gives NaN (phase 5, M11: the drone window).
        /// </summary>
        public static double[] CentroidTrack(float[] left, float[] right, long from, long to, double sampleRate)
        {
            int frame = (int)Math.Round(sampleRate * FrameMs / 1000.0);
            from = Math.Max(0, from);
            to = Math.Min(left.Length, to);
            int count = (int)Math.Max(0, (to - from) / frame);
            var track = new double[count];
            const int fft = 4096;
            var re = new double[fft];
            var im = new double[fft];
            for (int f = 0; f < count; f++)
            {
                long start = from + (long)f * frame;
                Array.Clear(re, 0, fft);
                Array.Clear(im, 0, fft);
                double frameEnergy = 0;
                for (int i = 0; i < frame; i++)
                {
                    float l = left[start + i], r = right[start + i];
                    double x = float.IsFinite(l) && float.IsFinite(r) ? 0.5 * (l + r) : 0;
                    frameEnergy += x * x;
                    re[i] = x * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (frame - 1)));
                }
                track[f] = double.NaN;
                if (Db(Math.Sqrt(frameEnergy / frame)) < SilentFrameDb) continue;
                Fft(re, im);
                double sum = 0, weighted = 0;
                for (int k = 1; k <= fft / 2; k++)
                {
                    double hz = k * sampleRate / fft;
                    if (hz < MinHz || hz > MaxHz) continue;
                    double magnitude = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                    sum += magnitude;
                    weighted += magnitude * hz;
                }
                if (sum > 0) track[f] = weighted / sum;
            }
            return track;
        }

        /// <summary>The bands of <see cref="Colours"/>: half octaves from 40 Hz.</summary>
        public const int ColourBands = 18;
        const double LowestBandHz = 40;
        /// <summary>A band this far under the whole counts as absent.</summary>
        const double ColourFloorDb = -50;

        /// <summary>
        /// The colour of each second of a render from <paramref name="from"/> to <paramref name="to"/>
        /// (phase 8, M15): the level of each band against the whole, in dB, so that a sound which only
        /// grows louder keeps its colour. A second that is silent gives null.
        /// </summary>
        public static double[][] Colours(float[] left, float[] right, long from, long to, double sampleRate)
        {
            const int fft = 4096;
            int second = (int)sampleRate, count = (int)Math.Max(0, (Math.Min(left.Length, to) - from) / second);
            var colours = new double[count][];
            var re = new double[fft];
            var im = new double[fft];
            for (int s = 0; s < count; s++)
            {
                var power = new double[ColourBands];
                double whole = 0;
                for (long at = from + (long)s * second; at + fft <= from + (s + 1L) * second; at += fft / 2)
                {
                    for (int i = 0; i < fft; i++)
                    {
                        float l = left[at + i], r = right[at + i];
                        double x = float.IsFinite(l) && float.IsFinite(r) ? 0.5 * (l + r) : 0;
                        re[i] = x * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (fft - 1)));
                        im[i] = 0;
                    }
                    Fft(re, im);
                    for (int k = 1; k <= fft / 2; k++)
                    {
                        int band = (int)Math.Floor(2 * Math.Log(k * sampleRate / fft / LowestBandHz, 2));
                        if (band < 0 || band >= ColourBands) continue;
                        double p = re[k] * re[k] + im[k] * im[k];
                        power[band] += p;
                        whole += p;
                    }
                }
                // A full sine gives some 1e7 here.
                if (whole < 1e-2) continue;
                colours[s] = new double[ColourBands];
                for (int b = 0; b < ColourBands; b++) colours[s][b] = Math.Max(ColourFloorDb, 10 * Math.Log10(power[b] / whole + 1e-12));
            }
            return colours;
        }

        /// <summary>How far two colours are apart: the root mean square of their bands' differences, in dB; 0 for a silence.</summary>
        public static double ColourDistance(double[] a, double[] b)
        {
            if (a == null || b == null) return 0;
            double sum = 0;
            for (int i = 0; i < a.Length; i++) sum += (a[i] - b[i]) * (a[i] - b[i]);
            return Math.Sqrt(sum / a.Length);
        }

        /// <summary>
        /// Whether a held sound goes on becoming something else (phase 8, M15): of the seconds from
        /// <paramref name="after"/> on, the one whose colour is the farthest from every colour heard
        /// before <paramref name="after"/>, and how far that is, in dB. A sound that repeats, however
        /// lively, comes near 0.
        /// </summary>
        public static double NewColour(double[][] colours, int after)
        {
            double farthest = 0;
            for (int s = after; s < colours.Length; s++)
            {
                if (colours[s] == null) continue;
                double nearest = double.MaxValue;
                for (int e = 0; e < after && e < colours.Length; e++)
                    if (colours[e] != null) nearest = Math.Min(nearest, ColourDistance(colours[s], colours[e]));
                if (nearest < double.MaxValue) farthest = Math.Max(farthest, nearest);
            }
            return farthest;
        }

        /// <summary>The farthest two colours of a held sound are apart, in dB (phase 8, M15).</summary>
        public static double ColourTravel(double[][] colours)
        {
            double farthest = 0;
            for (int i = 0; i < colours.Length; i++)
                for (int j = i + 1; j < colours.Length; j++) farthest = Math.Max(farthest, ColourDistance(colours[i], colours[j]));
            return farthest;
        }

        /// <summary>
        /// The 10 ms RMS of <paramref name="x"/> under a Hann weighting, one value per millisecond
        /// (<paramref name="hop"/> frames), each for the window that starts there. A plain mean
        /// leaves the ripple of a tone's square (twice its frequency), which the 1 ms hop folds into
        /// the roughness band: 880 Hz to 120 Hz for a 440 Hz sine (M1).
        /// </summary>
        public static double[] Envelope(float[] x, double sampleRate, out int hop)
        {
            hop = Math.Max(1, (int)Math.Round(sampleRate / 1000.0));
            int window = (int)Math.Round(sampleRate * EnvelopeWindowMs / 1000.0);
            int count = Math.Max(0, (x.Length - window) / hop + 1);
            var e = new double[count];
            var weights = new double[window];
            double total = 0;
            for (int i = 0; i < window; i++)
            {
                weights[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i + 0.5) / window);
                total += weights[i];
            }
            for (int k = 0; k < count; k++)
            {
                int s = k * hop;
                double sum = 0;
                for (int i = 0; i < window; i++) sum += weights[i] * x[s + i] * x[s + i];
                e[k] = Math.Sqrt(sum / total);
            }
            return e;
        }

        /// <summary>
        /// The share of the envelope's energy between 20 and 150 Hz (DC in the whole), over [from, to)
        /// of the envelope. The mean is taken out before the transform and the rest goes under a
        /// Hann window: through a plain window, the DC of a steady tone leaked 0.0025 into the band
        /// (M1).
        /// </summary>
        static double Roughness(double[] envelope, double envelopeRate, int from, int to)
        {
            from = Math.Max(0, from);
            to = Math.Min(envelope.Length, to);
            int length = to - from;
            if (length < 64) return 0;
            double mean = 0, total = 0;
            for (int i = 0; i < length; i++)
            {
                mean += envelope[from + i];
                total += envelope[from + i] * envelope[from + i];
            }
            mean /= length;
            double fluctuation = 0;
            for (int i = 0; i < length; i++) fluctuation += Math.Pow(envelope[from + i] - mean, 2);
            if (total <= 0 || fluctuation <= 0) return 0;

            int fft = 1;
            while (fft < length) fft <<= 1;
            var re = new double[fft];
            var im = new double[fft];
            for (int i = 0; i < length; i++)
                re[i] = (envelope[from + i] - mean) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * (i + 0.5) / length));
            Fft(re, im);
            double band = 0, all = 0;
            for (int k = 0; k <= fft / 2; k++)
            {
                double power = re[k] * re[k] + im[k] * im[k];
                // Bins 1 to n/2 - 1 stand for two (positive and negative frequency).
                if (k > 0 && k < fft / 2) power *= 2;
                all += power;
                double hz = k * envelopeRate / fft;
                if (hz >= 20 && hz <= 150) band += power;
            }
            // The band's share of the fluctuation, times the fluctuation's share of the whole.
            return all > 0 ? band / all * (fluctuation / total) : 0;
        }

        /// <summary>In-place iterative radix-2 FFT; the length must be a power of two (the tests' <c>Spectrum.Fft</c>, copied so the descriptors need no test assembly).</summary>
        static void Fft(double[] re, double[] im)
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
            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                double wr = Math.Cos(angle), wi = Math.Sin(angle);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = a + len / 2;
                        double tr = re[b] * cr - im[b] * ci;
                        double ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        double nr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = nr;
                    }
                }
            }
        }
    }
}
