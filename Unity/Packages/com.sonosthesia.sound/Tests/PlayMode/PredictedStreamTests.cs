// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan §5.4: M6, spike S4).

using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;

using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Streams without their interval of delay (sound phase 6, D10): a send aims at where the
    /// value will be when its ramp ends, <c>v + (v − previous) × ramp / interval</c>. These tests
    /// check the rule, then measure (spike S4) what it costs and gains against the ramped stream:
    /// the delay, the overshoot on a step, and the residual and sidebands of the zipper measure's
    /// Z1, against the trajectory itself sent every control block with no delay.
    /// </summary>
    public class PredictedStreamTests
    {
        const int Sr = 48000;

        static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        [Test, Category("P6M6")]
        public void ThePredictionExtendsTheLastChange()
        {
            Assert.That(SynthStreams.Predict(0.2f, 1000, 0.3f, 1800, 800, Sr), Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(SynthStreams.Predict(0.2f, 1000, 0.3f, 1800, 400, Sr), Is.EqualTo(0.35f).Within(1e-6f), "half an interval ahead");
        }

        [Test, Category("P6M6")]
        public void NoPredictionWithoutAHistoryAPauseOrARamp()
        {
            Assert.That(SynthStreams.Predict(0f, -1, 0.3f, 1800, 800, Sr), Is.EqualTo(0.3f), "a first send");
            Assert.That(SynthStreams.Predict(0.2f, 1000, 0.3f, 1000 + 2401, 800, Sr), Is.EqualTo(0.3f), "after a pause longer than 50 ms");
            Assert.That(SynthStreams.Predict(0.2f, 1000, 0.3f, 1800, 0, Sr), Is.EqualTo(0.3f), "a ramp of 0");
            Assert.That(SynthStreams.Predict(0.2f, 1800, 0.3f, 1800, 800, Sr), Is.EqualTo(0.3f), "two sends at one frame");
        }

        [Test, Category("P6M6")]
        public void TheStreamRemembersTheValueNotThePrediction()
        {
            var streams = new SynthStreams();
            streams.VoiceStream(1, (int)ModDestination.Cutoff, 0f, 0, Sr, StreamMode.Predict, out float first);
            streams.VoiceStream(1, (int)ModDestination.Cutoff, 0.1f, 800, Sr, StreamMode.Predict, out float second);
            streams.VoiceStream(1, (int)ModDestination.Cutoff, 0.2f, 1600, Sr, StreamMode.Predict, out float third);
            Assert.That(first, Is.EqualTo(0f));
            Assert.That(second, Is.EqualTo(0.2f).Within(1e-6f));
            Assert.That(third, Is.EqualTo(0.3f).Within(1e-6f), "from 0.1, the value sent before, not from 0.2, its prediction");
        }

        // ================================================================== spike S4

        /// <summary>
        /// The offset a voice follows, frame by frame, from sends that each ramp linearly from the
        /// present value to their target over their ramp (as the engine does, without its blocks).
        /// </summary>
        static double[] Follow(long[] sends, Func<long, double> trajectory, bool predict, int frames)
        {
            var y = new double[frames];
            double value = trajectory(0), from = value, to = value;
            long start = 0;
            int ramp = 0, k = 0;
            for (int t = 0; t < frames; t++)
            {
                while (k < sends.Length && sends[k] == t)
                {
                    double v = trajectory(t);
                    int r = ZipperMeasure.RampFor(sends, k);
                    double target = v;
                    if (predict && k > 0) target = SynthStreams.Predict((float)trajectory(sends[k - 1]), sends[k - 1], (float)v, t, r, Sr);
                    from = value;
                    to = target;
                    start = t;
                    ramp = r;
                    k++;
                }
                value = ramp <= 0 || t - start >= ramp ? to : from + (to - from) * (t - start + 1) / ramp;
                y[t] = value;
            }
            return y;
        }

        /// <summary>The shift in frames, within ±<paramref name="window"/>, at which <paramref name="y"/> best matches the trajectory, and the RMS error there.</summary>
        static (int lag, double rms) BestLag(double[] y, Func<long, double> trajectory, int from, int to, int window)
        {
            int best = 0;
            double bestRms = double.MaxValue;
            for (int lag = -window; lag <= window; lag += 4)
            {
                double e = 0;
                for (int t = from; t < to; t++)
                {
                    double d = y[t] - trajectory(t - lag);
                    e += d * d;
                }
                double rms = Math.Sqrt(e / (to - from));
                if (rms < bestRms) { bestRms = rms; best = lag; }
            }
            return (best, bestRms);
        }

        static double Sine(long t) => Math.Sin(2 * Math.PI * 2.0 * t / Sr);

        /// <summary>
        /// Spike S4, the control: on a 2 Hz sine sent every 800 frames, the ramped stream lags by an
        /// interval and the predicted one by none; on a step, the ramped stream never overshoots and
        /// the predicted one overshoots by the step times ramp over interval, for one interval.
        /// </summary>
        [Test, Category("P6M6"), Category("P6Spike")]
        public void PredictionRemovesTheDelayAndOvershootsASingleStep()
        {
            long[] sends = ZipperMeasure.Uniform(800);
            int frames = Sr * 2;
            double[] ramped = Follow(sends, Sine, false, frames), predicted = Follow(sends, Sine, true, frames);
            var (rampLag, rampRms) = BestLag(ramped, Sine, Sr / 2, frames - 4000, 2000);
            var (predictLag, predictRms) = BestLag(predicted, Sine, Sr / 2, frames - 4000, 2000);
            double rampRaw = BestLagAt(ramped, 0), predictRaw = BestLagAt(predicted, 0);
            Debug.Log(Inv($"P6 S4 2 Hz sine every 800 frames: ramped lags {rampLag} frames (error there {rampRms:E2}, at no lag {rampRaw:E2}); predicted lags {predictLag} frames (error there {predictRms:E2}, at no lag {predictRaw:E2})"));
            Assert.That(rampLag, Is.EqualTo(800).Within(40), "the ramped stream is an interval late");
            Assert.That(Math.Abs(predictLag), Is.LessThanOrEqualTo(40), "the predicted one is not");
            Assert.That(predictRaw, Is.LessThan(rampRaw / 5), "against the trajectory as it is");

            // A step of 1 at frame 8000, sent every 800 frames.
            double Step(long t) => t >= 8000 ? 1.0 : 0.0;
            double[] stepRamp = Follow(sends, Step, false, 16000), stepPredict = Follow(sends, Step, true, 16000);
            double rampMax = 0, predictMax = 0;
            int predictAbove = 0;
            for (int t = 0; t < 16000; t++)
            {
                rampMax = Math.Max(rampMax, stepRamp[t]);
                predictMax = Math.Max(predictMax, stepPredict[t]);
                if (stepPredict[t] > 1.0 + 1e-6) predictAbove++;
            }
            Debug.Log(Inv($"P6 S4 a step of 1 every 800 frames: ramped peak {rampMax:F3}; predicted peak {predictMax:F3}, above the step for {predictAbove} frames ({predictAbove * 1000.0 / Sr:F1} ms)"));
            Assert.That(rampMax, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(predictMax, Is.EqualTo(2.0).Within(1e-6), "ramp equals interval: the step again");
            Assert.That(predictAbove, Is.LessThanOrEqualTo(1600), "and back within two intervals");

            double BestLagAt(double[] y, int lag)
            {
                double e = 0;
                for (int t = Sr / 2; t < frames - 4000; t++) { double d = y[t] - Sine(t - lag); e += d * d; }
                return Math.Sqrt(e / (frames - 4000 - Sr / 2));
            }
        }

        static IEnumerable<SynthEvent> PredictedEvents(ZipperSignal signal, ZipperRoute route, long[] sends)
        {
            for (int k = 0; k < sends.Length; k++)
            {
                if (sends[k] >= ZipperMeasure.TotalFrames) break;
                float v = ZipperMeasure.Trajectory(signal, sends[k] / (double)Sr);
                int ramp = ZipperMeasure.RampFor(sends, k);
                float send = v;
                if (k > 0)
                {
                    float previous = ZipperMeasure.Trajectory(signal, sends[k - 1] / (double)Sr);
                    send = Math.Clamp(SynthStreams.Predict(previous, sends[k - 1], v, sends[k], ramp, Sr), -1f, 1f);
                }
                yield return route.send(sends[k], send, ramp);
            }
        }

        /// <summary>The trajectory itself, every control block, ramping over one block, with no delay.</summary>
        static List<SynthEvent> Truth(ZipperSignal signal, ZipperRoute route)
        {
            var events = new List<SynthEvent>();
            for (long r = 0; r < ZipperMeasure.TotalFrames; r += ZipperMeasure.Block)
                events.Add(route.send(r, ZipperMeasure.Trajectory(signal, r / (double)Sr), r == 0 ? 0 : ZipperMeasure.Block));
            return events;
        }

        /// <summary>
        /// Spike S4, the sound: Z1 (a level offset on a 1 kHz carrier) through the voice offset,
        /// sent every 800 frames and with the recorded jitter, ramped and predicted, each against
        /// the trajectory itself. Logged for Design.md; it asserts only that prediction is no
        /// further from the trajectory than the ramped stream is.
        /// </summary>
        [Test, Category("P6M6"), Category("P6Spike")]
        public void ZipperOfPredictedStreams()
        {
            const ZipperSignal signal = ZipperSignal.Z1Level;
            ZipperRoute route = ZipperMeasure.VoiceOffset(signal);
            var truth = ZipperMeasure.Render(signal, route, Truth(signal, route));
            foreach (var (name, sends) in ZipperTests.Schedules())
            {
                var ramped = ZipperMeasure.Render(signal, route, ZipperMeasure.StreamEvents(signal, route, sends));
                var predicted = ZipperMeasure.Render(signal, route, new List<SynthEvent>(PredictedEvents(signal, route, sends)));
                ZipperResult r = ZipperMeasure.Compare(ramped, truth, 1600, ZipperMeasure.CarrierHz);
                ZipperResult p = ZipperMeasure.Compare(predicted, truth, 1600, ZipperMeasure.CarrierHz);
                ZipperResult r0 = ZipperMeasure.Compare(ramped, truth, 0, ZipperMeasure.CarrierHz);
                ZipperResult p0 = ZipperMeasure.Compare(predicted, truth, 0, ZipperMeasure.CarrierHz);
                Debug.Log(Inv($"P6 S4 Z1 {name}: ramped residual {r0.residualDb:F1} dB at no lag, {r.residualDb:F1} dB at its best lag {r.lag}, sidebands {r.sidebandsDb:F1} dB, 20-500 Hz {r.spreadDb:F1} dB; predicted residual {p0.residualDb:F1} dB at no lag, {p.residualDb:F1} dB at its best lag {p.lag}, sidebands {p.sidebandsDb:F1} dB, 20-500 Hz {p.spreadDb:F1} dB; the trajectory's own sidebands {r.referenceSidebandsDb:F1} dB, 20-500 Hz {r.referenceSpreadDb:F1} dB"));
                Assert.That(p0.residualDb, Is.LessThan(r0.residualDb), name + ": predicted is closer to the trajectory as it is");
            }
        }
    }
}
