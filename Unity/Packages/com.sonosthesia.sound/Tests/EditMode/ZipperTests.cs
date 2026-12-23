// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.1, M1).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The targets of the zipper measure, fixed at M1 from the baseline, the reference and the
    /// floor (phase 4 plan §5.1, and its log under M1 for the reasoning). The floor is what linear
    /// ramps (D2) cost by themselves; the targets say how much the engine may add to it.
    /// </summary>
    public static class ZipperTargets
    {
        /// <summary>A stream sent every 800 frames: at most this far above the floor, residual and sidebands.</summary>
        public const double AboveFloor = 1.0;
        /// <summary>A jittered stream: at most this far above the floor.</summary>
        public const double AboveFloorJittered = 3.0;
        /// <summary>
        /// A global parameter ramps in its own unit (dB, Hz) while the trajectory and its floor are in
        /// the signal's (level, octaves): the curvature of the unit adds this much at most.
        /// </summary>
        public const double AboveFloorGlobal = 4.0;
        /// <summary>Absolute residuals of the plan, where the floor leaves room for them (floor at most -41 dB).</summary>
        public const double Residual = -40.0, ResidualJittered = -34.0;
        /// <summary>Sidebands at multiples of 60 Hz, for the routes in real units (the voice's offsets).</summary>
        public const double Sidebands = -60.0;
        /// <summary>
        /// Sidebands through <c>MasterGainDb</c>: no worse than the baseline's -59.4 dB by more than
        /// half a decibel. A level that dips to silence, ramped in decibels, keeps its 60 Hz sidebands.
        /// </summary>
        public const double GlobalSidebands = -58.9;

        public static void Check(ZipperResult r, bool jittered, bool global)
        {
            Assert.That(double.IsNaN(r.residualDb), Is.False, "residual");
            Assert.That(double.IsNaN(r.floorResidualDb), Is.False, "the floor is measured");
            double above = global ? AboveFloorGlobal : jittered ? AboveFloorJittered : AboveFloor;
            Assert.That(r.residualDb, Is.LessThanOrEqualTo(r.floorResidualDb + above), "residual against the floor: " + r);
            if (!global && r.floorResidualDb <= -41.0)
                Assert.That(r.residualDb, Is.LessThanOrEqualTo(jittered ? ResidualJittered : Residual), "residual: " + r);
            if (double.IsNaN(r.sidebandsDb)) return;
            if (global)
            {
                Assert.That(r.sidebandsDb, Is.LessThanOrEqualTo(GlobalSidebands), "sidebands: " + r);
                return;
            }
            Assert.That(r.sidebandsDb, Is.LessThanOrEqualTo(Sidebands), "sidebands: " + r);
            Assert.That(r.sidebandsDb, Is.LessThanOrEqualTo(r.floorSidebandsDb + (jittered ? 1.5 : AboveFloor)), "sidebands against the floor: " + r);
            Assert.That(r.spreadDb, Is.LessThanOrEqualTo(r.floorSpreadDb + 1.5), "20-500 Hz against the floor: " + r);
        }
    }

    /// <summary>
    /// The zipper measure's own checks, the baseline (the four signals sent the ways the engine
    /// allowed before phase 4, M1), and the phase 4 routes against their targets (M2, M3).
    /// Results are logged as <c>P4 zipper</c> lines.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class ZipperTests
    {
        public const string EditorJitter = "FrameIntervals-Editor.txt";
        public const string PlayerJitter = "FrameIntervals-Player.txt";

        static void Log(ZipperResult r) => Debug.Log("P4 zipper: " + r);

        /// <summary>A stream sent every control block is the reference itself: the residual is under -100 dB.</summary>
        [Test] // Phase 4, M1
        public void StreamEveryBlockIsTheReference()
        {
            ZipperRoute route = ZipperMeasure.Expression(ZipperSignal.Z1Level);
            ZipperResult r = ZipperMeasure.Measure(ZipperSignal.Z1Level, route, ZipperMeasure.Uniform(ZipperMeasure.Block), "every 32 frames");
            Log(r);
            Assert.That(r.residualDb, Is.LessThan(-100));
        }

        /// <summary>
        /// The sideband finder on a staircase worked out by hand: a 1 kHz sine whose gain
        /// 0.5 − 0.5 cos(2π 2 t) is held for 800 frames at a time. A zero-order hold at 60 Hz puts
        /// the 2 Hz component's images at 60 k ± 2 Hz, weighted by sinc(f / 60); the strongest,
        /// 0.25 sinc(58/60) at 58 Hz, against the carrier's 0.5, is −35.28 dB.
        /// </summary>
        [Test] // Phase 4, M1
        public void SidebandsOfAStaircaseMatchTheHandValue()
        {
            int n = ZipperMeasure.TotalFrames;
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                int held = i / 800 * 800;
                double gain = 0.5 - 0.5 * Math.Cos(2 * Math.PI * 2.0 * held / ZipperMeasure.SampleRate);
                s[i] = (float)(gain * Math.Sin(2 * Math.PI * ZipperMeasure.CarrierHz * i / ZipperMeasure.SampleRate));
            }
            double x = 58.0 / 60.0;
            double expected = 20 * Math.Log10(0.25 * Math.Sin(Math.PI * x) / (Math.PI * x) / 0.5);
            var (multiples, _) = ZipperMeasure.Sidebands(s, ZipperMeasure.LeadFrames, ZipperMeasure.CarrierHz);
            Debug.Log(FormattableString.Invariant($"P4 zipper: staircase sidebands {multiples:F2} dB, by hand {expected:F2} dB"));
            Assert.That(multiples, Is.EqualTo(expected).Within(1.0));
        }

        /// <summary>The baseline: each signal through each route that existed before phase 4, plain and jittered.</summary>
        [Test] // Phase 4, M1
        public void Baseline([ValueSource(nameof(SynthSignals))] ZipperSignal signal)
        {
            var routes = new List<ZipperRoute>();
            ZipperRoute global = ZipperMeasure.GlobalSet(signal);
            if (global != null) routes.Add(global);
            routes.Add(ZipperMeasure.Expression(signal));
            foreach (ZipperRoute route in routes)
            {
                foreach (var (name, sends) in Schedules())
                {
                    ZipperResult r = ZipperMeasure.Measure(signal, route, sends, name);
                    Log(r);
                    Assert.That(double.IsNaN(r.residualDb), Is.False);
                }
            }
        }

        /// <summary>M2: Z1 and Z3 through <c>RampParameter</c> on their global parameter.</summary>
        [Test] // Phase 4, M2
        public void GlobalRampStreams([Values(ZipperSignal.Z1Level, ZipperSignal.Z3Cutoff)] ZipperSignal signal)
        {
            foreach (var (name, sends) in Schedules())
            {
                ZipperResult r = ZipperMeasure.Measure(signal, ZipperMeasure.GlobalRamp(signal), sends, name, withFloor: true);
                Log(r);
                ZipperTargets.Check(r, name != "every 800 frames", global: true);
            }
        }

        /// <summary>M3: every signal through the note's own offset (<c>VoiceParameter</c>).</summary>
        [Test] // Phase 4, M3
        public void VoiceOffsetStreams([ValueSource(nameof(SynthSignals))] ZipperSignal signal)
        {
            foreach (var (name, sends) in Schedules())
            {
                ZipperResult r = ZipperMeasure.Measure(signal, ZipperMeasure.VoiceOffset(signal), sends, name, withFloor: true);
                Log(r);
                ZipperTargets.Check(r, name != "every 800 frames", global: false);
            }
        }

        /// <summary>The synthesizer's signals, Z1 to Z4 (Z5 and Z6 are the resonator's, M12).</summary>
        public static readonly ZipperSignal[] SynthSignals = { ZipperSignal.Z1Level, ZipperSignal.Z2Pitch, ZipperSignal.Z3Cutoff, ZipperSignal.Z4Pan };

        /// <summary>The schedules of the measure: every 800 frames, and each recorded jitter sequence present.</summary>
        public static IEnumerable<(string name, long[] sends)> Schedules()
        {
            yield return ("every 800 frames", ZipperMeasure.Uniform(800));
            foreach (string fixture in new[] { EditorJitter, PlayerJitter })
                if (ZipperMeasure.HasFixture(fixture))
                    yield return (fixture.Replace("FrameIntervals-", "jitter ").Replace(".txt", ""), ZipperMeasure.FromIntervals(ZipperMeasure.LoadIntervals(fixture)));
        }
    }
}
