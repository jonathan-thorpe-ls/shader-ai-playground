using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Instrument
{
    /// <summary>What the harness measures of one note (plan §5.4, D14).</summary>
    public struct GestureNoteMeasure
    {
        /// <summary>The note's identifier in its recording.</summary>
        public int Id;
        /// <summary>From 10 % to 90 % of the note's peak, ms, on the 10 ms RMS envelope (so about 5 ms for an instant onset). −1 when the note is silent.</summary>
        public double RiseMs;
        /// <summary>
        /// From the note-on to half of the note's peak, ms, on the 10 ms RMS envelope placed at its
        /// window's centre: the onset's speed, which a level that goes on rising after the attack (a
        /// slow modulation) does not change, as it changes <see cref="RiseMs"/>. −1 when silent.
        /// </summary>
        public double OnsetMs;
        /// <summary>The peak of the 10 ms RMS envelope while it sounds, dBFS.</summary>
        public double LevelDb;
        /// <summary>The mean spectral centroid over the first 200 ms, Hz (the sound section's 50 ms frames).</summary>
        public double CentroidHz;
        /// <summary>From the note-off to 30 dB under the level at the note-off, ms; −1 when not reached before the next note or the end.</summary>
        public double FallMs;
        /// <summary>From the note's start to 30 dB under its peak, ms: how long a note without sustain rings; −1 when not reached.</summary>
        public double RingMs;

        public override string ToString() => FormattableString.Invariant(
            $"note {Id}: onset {OnsetMs:F1} ms, rise {RiseMs:F1} ms, level {LevelDb:F1} dB, centroid {CentroidHz:F0} Hz, fall {FallMs:F0} ms, ring {RingMs:F0} ms");
    }

    /// <summary>
    /// The offline end of the measuring harness (plan §5.4, Design §10): the events a
    /// <see cref="RecordingVoiceTarget"/> recorded, rendered by the wavetable instrument with a
    /// patch and a set of tables, as the host would (its limiter on, its output clamped), and each
    /// note measured: its rise, its level, its centroid, its fall. Managed and allocating: for
    /// tests and the Editor, never the audio thread.
    /// </summary>
    public static unsafe class GestureRender
    {
        public const int SampleRate = 48000;
        /// <summary>The share of the peak at which a rise starts and ends.</summary>
        public const double RiseFrom = 0.1, RiseTo = 0.9;
        /// <summary>The fall and the ring are measured to this many dB under their reference.</summary>
        public const double FallDb = 30;
        public const int CentroidMs = 200;

        /// <summary>Renders events with a patch's values and the tables of a set, both channels, clamped to ±1.</summary>
        public static (float[] left, float[] right) Render(SynthPatch patch, WavetableSet tables, IReadOnlyList<SynthEvent> events,
            int frames, int sampleRate = SampleRate, uint seed = 1)
        {
            if (patch == null) throw new ArgumentNullException(nameof(patch));
            float[] values = tables != null ? patch.ResolveWavetable(tables, out _, out _) : patch.ResolveWavetable();
            int count = tables != null ? Math.Min(tables.Count, WavetableParameters.TableSlots) : 0;
            var bank = new WavetableDescriptor[count];
            for (int i = 0; i < count; i++) WavetableStore.Acquire(tables.tables[i], out bank[i]);
            try
            {
                var (left, right) = OfflineRenderer.RenderWavetable(events, frames, bank, 256, sampleRate, seed, true, null, ptr =>
                {
                    var s = (WavetableSynth*)ptr;
                    for (int p = 0; p < WavetableParameters.Count; p++) s->Initialise((WavetableParam)p, values[p]);
                });
                for (int i = 0; i < frames; i++)
                {
                    left[i] = Math.Max(-1f, Math.Min(1f, float.IsFinite(left[i]) ? left[i] : 0f));
                    right[i] = Math.Max(-1f, Math.Min(1f, float.IsFinite(right[i]) ? right[i] : 0f));
                }
                return (left, right);
            }
            finally
            {
                for (int i = 0; i < count; i++) WavetableStore.Release(tables.tables[i]);
            }
        }

        /// <summary>
        /// Measures each note of a recording in a render. A note is measured up to the start of the
        /// next note (or the end of the render), so notes measured apart should be spaced apart.
        /// </summary>
        public static List<GestureNoteMeasure> Measure(float[] left, float[] right, IReadOnlyList<PhraseNote> notes, int sampleRate = SampleRate)
        {
            int n = left.Length;
            var mid = new float[n];
            for (int i = 0; i < n; i++) mid[i] = 0.5f * (left[i] + right[i]);
            double[] envelope = SoundDescriptors.Envelope(mid, sampleRate, out int hop);
            var sorted = new List<PhraseNote>(notes);
            sorted.Sort((a, b) => a.start.CompareTo(b.start));
            var result = new List<GestureNoteMeasure>(sorted.Count);
            for (int k = 0; k < sorted.Count; k++)
            {
                PhraseNote note = sorted[k];
                long limit = k + 1 < sorted.Count ? sorted[k + 1].start : n;
                result.Add(MeasureNote(left, right, envelope, hop, note, limit, sampleRate));
            }
            return result;
        }

        private static GestureNoteMeasure MeasureNote(float[] left, float[] right, double[] envelope, int hop, PhraseNote note, long limit, int sampleRate)
        {
            GestureNoteMeasure m = new() { Id = note.id, RiseMs = -1, OnsetMs = -1, FallMs = -1, RingMs = -1, LevelDb = -120, CentroidHz = double.NaN };
            int from = (int)Math.Max(0, note.start / hop);
            int to = (int)Math.Min(envelope.Length, limit / hop);
            if (to <= from) return m;
            double peak = 0;
            int peakAt = from;
            for (int i = from; i < to; i++)
                if (envelope[i] > peak)
                {
                    peak = envelope[i];
                    peakAt = i;
                }
            if (peak <= 1e-6) return m;
            m.LevelDb = 20 * Math.Log10(peak);
            // The envelope at i is the window [i, i + 10 ms): the onset is in the windows that start up to 10 ms before the note.
            int window = (int)Math.Round(SoundDescriptors.EnvelopeWindowMs * sampleRate / 1000.0);
            int search = Math.Max(0, from - window / hop);
            for (int i = search; i <= peakAt; i++)
                if (envelope[i] >= 0.5 * peak)
                {
                    m.OnsetMs = Math.Max(0, (i * hop + window / 2.0 - note.start) * 1000.0 / sampleRate);
                    break;
                }
            int rise0 = -1, rise1 = -1;
            for (int i = search; i <= peakAt; i++)
            {
                if (rise0 < 0 && envelope[i] >= RiseFrom * peak) rise0 = i;
                if (envelope[i] >= RiseTo * peak)
                {
                    rise1 = i;
                    break;
                }
            }
            if (rise1 >= 0) m.RiseMs = (rise1 - (rise0 < 0 ? from : rise0)) * hop * 1000.0 / sampleRate;

            double ringLevel = peak * Math.Pow(10, -FallDb / 20);
            for (int i = peakAt; i < to; i++)
                if (envelope[i] <= ringLevel)
                {
                    m.RingMs = (i - from) * hop * 1000.0 / sampleRate;
                    break;
                }

            int end = (int)(note.end / hop);
            if (end >= from && end < to)
            {
                double atEnd = envelope[end];
                double fallLevel = atEnd * Math.Pow(10, -FallDb / 20);
                if (atEnd > 1e-6)
                    for (int i = end; i < to; i++)
                        if (envelope[i] <= fallLevel)
                        {
                            m.FallMs = (i - end) * hop * 1000.0 / sampleRate;
                            break;
                        }
            }

            long centroidEnd = Math.Min(limit, note.start + (long)CentroidMs * sampleRate / 1000);
            double[] track = SoundDescriptors.CentroidTrack(left, right, note.start, centroidEnd, sampleRate);
            double sum = 0;
            int count = 0;
            foreach (double c in track)
                if (!double.IsNaN(c))
                {
                    sum += c;
                    count++;
                }
            if (count > 0) m.CentroidHz = sum / count;
            return m;
        }
    }
}
