using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// Spike S4 (plan §5.1): a changing field streamed per voice at the frame rate, in the ramped
    /// and the predicted form, rendered offline. A plain patch (no modulation, sustain at full)
    /// whose level follows pressure; pressure moves along a 2 Hz sine, on frames of uneven length
    /// with one hitch of 50 ms, then jumps. For each form: the lag of the level behind the
    /// gesture, its error against the gesture once the lag is taken away, the roughness (what
    /// remains after a 20 ms average), and the overshoot after the jump.
    /// </summary>
    public sealed class StreamSmoothnessTests : GestureFixture
    {
        private const int Sr = 48000;
        private const int Hop = 96; // 2 ms
        private const int Window = 480; // 10 ms: four whole periods at 400 Hz
        private static readonly float Pitch = 69f + 12f * Mathf.Log(400f / 440f, 2f);
        private const float Depth = -0.6f; // the level's offset at pressure 1

        private static readonly double[] Lengths = { 1.0 / 60, 1.3 / 60, 0.7 / 60, 1.0 / 60, 1.15 / 60, 0.85 / 60 };

        private static SynthPatch PlainPatch()
        {
            SynthPatch patch = new() { name = "Plain", instrument = SynthPatch.WavetableInstrument };
            patch.entries.Add(new PatchEntry("Osc1Position", 0f));
            patch.entries.Add(new PatchEntry("Env4Point2Time", 0.005f));
            patch.entries.Add(new PatchEntry("Env4Point3Time", 0.005f));
            patch.entries.Add(new PatchEntry("Env4Point3Level", 1f));
            patch.entries.Add(new PatchEntry("Env4Point4Time", 0.1f));
            patch.entries.Add(new PatchEntry("MasterGainDb", -12f));
            return patch;
        }

        private static double Gesture(double t) => t < 2.0 ? 0.5 + 0.4 * Math.Sin(2 * Math.PI * 2 * t) : t < 2.5 ? 0.2 : 0.9;

        private sealed class Outcome
        {
            public StreamMode Mode;
            public double LagMs, ErrorPercent, RoughnessPercent, OvershootPercent, HitchErrorPercent;
            public float[] Left;
        }

        private Outcome Run(StreamMode mode)
        {
            const string voiceChannel = "voices";
            SoundVoiceSchema.EnsureRegistered();
            MakeHub(Row(Gestures, "", 8, 16, ChannelFullPolicy.Refuse, 0f, schema: GestureSchema.Name),
                Row(voiceChannel, "", 8, 16, ChannelFullPolicy.Refuse, 0f, schema: SoundVoiceSchema.Name));
            SoundMapping mapping = Keep(ScriptableObject.CreateInstance<SoundMapping>());
            mapping.Configure(GestureSchema.Name, SoundVoiceSchema.Name, "S4", GestureSoundMappings.Row(GestureField.Pressure, SoundVoiceSchema.Fields.Level, 0f, Depth));
            SoundMap map = Add<SoundMap>("map");
            map.Configure(Gestures, voiceChannel, mapping);
            Enable(map);
            GameObject silent = Made("synth");
            silent.SetActive(false);
            WavetableSynthGenerator synth = silent.AddComponent<WavetableSynthGenerator>();
            synth.tables = GestureToVoiceTests.Tables();
            Assert.That(synth.ApplyPatch(PlainPatch()), Is.True);
            VoicePlayer voices = Add<VoicePlayer>("voices");
            voices.Configure(voiceChannel, synth, mode);
            RecordingVoiceTarget target = new() { Mode = mode };
            voices.TargetOverride = target;
            Enable(voices);
            voices.Refresh();
            ChannelWriter writer = Writer(Gestures);
            ChannelFieldHandle pitch = GestureSchema.Schema.GetHandle("pitch"), pressure = GestureSchema.Schema.GetHandle("pressure");

            double now = 0;
            Hub.ManualTime = now;
            StreamId id = writer.Begin();
            writer.Set(id, pitch, Pitch);
            writer.Set(id, pressure, (float)Gesture(0));
            Hub.StepManual(now);
            for (int frame = 0; now < 3.2; frame++)
            {
                double dt = Math.Abs(now - 1.0) < 0.01 ? 0.05 : Lengths[frame % Lengths.Length]; // one hitch near 1 s
                now += dt;
                Hub.ManualTime = now;
                writer.Set(id, pressure, (float)Gesture(now));
                Hub.StepManual(now);
            }
            writer.End(id);
            Hub.StepManual(now + 1.0 / 60);

            int frames = (int)((now + 0.3) * Sr);
            var (left, _) = GestureRender.Render(PlainPatch(), GestureToVoiceTests.Tables(), target.Events, frames);
            return Measure(mode, left);
        }

        private static Outcome Measure(StreamMode mode, float[] left)
        {
            List<double> times = new(), env = new();
            for (int start = 0; start + Window < left.Length; start += Hop)
            {
                double sum = 0;
                for (int i = start; i < start + Window; i++) sum += left[i] * left[i];
                times.Add((start + Window / 2.0) / Sr);
                env.Add(Math.Sqrt(sum / Window));
            }
            // The level at pressure 0 and at 1, read where the gesture holds (0.2 from 2.1 to 2.5 s, 0.9 after 2.8 s).
            double At(double from, double to) => Enumerable.Range(0, times.Count).Where(i => times[i] >= from && times[i] < to).Average(i => env[i]);
            double low = At(2.2, 2.45), high = At(2.85, 3.15);
            // Level as a straight line of pressure (the offset is linear in the level): a + b·p.
            double b = (high - low) / 0.7, a = low - 0.2 * b;
            double Expected(double t) => a + b * Gesture(t);

            // The lag: the shift of the gesture that best matches the level on the sine, 0 to 60 ms in steps of 1 ms.
            double best = double.MaxValue, lag = 0;
            for (double l = 0; l <= 0.06; l += 0.001)
            {
                double e = 0;
                int n = 0;
                for (int i = 0; i < times.Count; i++)
                {
                    if (times[i] < 0.2 || times[i] > 1.9 || Math.Abs(times[i] - 1.0) < 0.15) continue;
                    double d = env[i] - Expected(times[i] - l);
                    e += d * d;
                    n++;
                }
                e = Math.Sqrt(e / n);
                if (e < best)
                {
                    best = e;
                    lag = l;
                }
            }
            double span = Math.Abs(b) * 0.8; // the sine's swing in level
            // The error near the hitch, with the lag taken away.
            double hitch = 0;
            for (int i = 0; i < times.Count; i++)
                if (Math.Abs(times[i] - 1.03) < 0.08)
                    hitch = Math.Max(hitch, Math.Abs(env[i] - Expected(times[i] - lag)));
            // Roughness: the level less its 20 ms average, on the sine away from the hitch.
            double rough = 0;
            int count = 0;
            for (int i = 5; i < times.Count - 5; i++)
            {
                if (times[i] < 0.2 || times[i] > 1.9 || Math.Abs(times[i] - 1.0) < 0.15) continue;
                double avg = 0;
                for (int k = -5; k <= 5; k++) avg += env[i + k];
                avg /= 11;
                rough += (env[i] - avg) * (env[i] - avg);
                count++;
            }
            rough = Math.Sqrt(rough / count);
            // Overshoot after the jump at 2.5 s: how far past the new level, in the direction of the jump.
            double jump = high - low;
            double past = Enumerable.Range(0, times.Count).Where(i => times[i] > 2.5 && times[i] < 2.7)
                .Max(i => (env[i] - high) * Math.Sign(jump));
            return new Outcome
            {
                Mode = mode, LagMs = lag * 1000, ErrorPercent = 100 * best / span, RoughnessPercent = 100 * rough / span,
                OvershootPercent = 100 * Math.Max(0, past) / Math.Abs(jump), HitchErrorPercent = 100 * hitch / span, Left = left,
            };
        }

        [Test]
        public void S4_AStreamedFieldIsSmoothInTheRampedAndThePredictedForm()
        {
            Outcome ramp = Run(StreamMode.Ramp);
            TearDownFixture();
            Outcome predict = Run(StreamMode.Predict);
            string Line(Outcome o) => string.Format(CultureInfo.InvariantCulture,
                "{0,-8} lag {1,5:0} ms, error {2,5:0.0} %, roughness {3,5:0.00} %, error at the hitch {4,5:0.0} %, overshoot on the jump {5,5:0.0} %",
                o.Mode, o.LagMs, o.ErrorPercent, o.RoughnessPercent, o.HitchErrorPercent, o.OvershootPercent);
            InstrumentReport.Write("S4", "S4: pressure → level on a 2 Hz sine at about 60 Hz (uneven frames, one hitch of 50 ms), then a jump; " +
                                         "percentages of the sine's swing (of the jump for the overshoot)\n" + Line(ramp) + "\n" + Line(predict));
            foreach (Outcome o in new[] { ramp, predict })
            {
                Assert.That(o.Left.All(float.IsFinite), Is.True);
                Assert.That(o.RoughnessPercent, Is.LessThan(5), $"{o.Mode}: no zipper at the frame rate");
                Assert.That(o.ErrorPercent, Is.LessThan(10), $"{o.Mode}: the level follows the gesture");
            }
            Assert.That(predict.LagMs, Is.LessThan(ramp.LagMs), "the predicted form takes the interval's delay away");
        }
    }
}
