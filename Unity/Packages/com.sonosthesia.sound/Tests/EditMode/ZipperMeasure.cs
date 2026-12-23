// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.1, M1). The residual and sideband measures
// are the plan's; the time map that delays the reference by the stream's intervals is derived
// there. No outside source.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The test signals of the zipper measure (phase 4 plan §5.1).</summary>
    public enum ZipperSignal
    {
        /// <summary>A 1 kHz sine, filter open; <c>Level</c> from -1 to 0 and back at 2 Hz.</summary>
        Z1Level,
        /// <summary>A 440 Hz sine; <c>Pitch</c> ±12 semitones at 1 Hz.</summary>
        Z2Pitch,
        /// <summary>A saw at note 48, state variable low-pass, resonance 0.5; <c>Cutoff</c> ±2 octaves at 2 Hz around 1 kHz.</summary>
        Z3Cutoff,
        /// <summary>A 1 kHz sine; <c>Pan</c> ±1 at 2 Hz.</summary>
        Z4Pan,
        /// <summary>The resonator (M12), one contact at 0.3, roughness 0: <c>Speed</c> 0 to 1 and back at 2 Hz.</summary>
        Z5Speed,
        /// <summary>The resonator (M12), one contact at speed 0.6, roughness 0: <c>Position</c> 0.1 to 0.9 and back at 1 Hz.</summary>
        Z6Position,
        /// <summary>The wavetable synthesizer (phase 5, M8): Basics from sine to square, note 48, filters off; <c>Position</c> 0.1 to 0.9 and back at 1 Hz.</summary>
        Z7Position,
        /// <summary>The wavetable synthesizer: Basics at its saw, note 48, the ladder (LP 24) at 1 kHz, resonance 0.5; <c>Filter1Cutoff</c> ±2 octaves at 2 Hz.</summary>
        Z8FilterCutoff,
        /// <summary>The wavetable synthesizer: Basics at its sine, 1 kHz, filters off; <c>Osc1Level</c> from -1 to 0 and back at 2 Hz.</summary>
        Z9OscLevel,
        /// <summary>The wavetable synthesizer: Basics at its sine, note 48, warp Bend, filters off; <c>Osc1Warp</c> ±0.8 at 1 Hz.</summary>
        Z10Warp,
    }

    /// <summary>
    /// How a trajectory value reaches the engine: one event per send. <c>value</c> is in the
    /// signal's real unit (Z1 a level offset -1..0, Z2 semitones, Z3 octaves, Z4 pan); a route
    /// that has no ramp ignores <c>rampFrames</c>.
    /// </summary>
    public sealed class ZipperRoute
    {
        public string name;
        /// <summary>Events the route needs before the note (a modulation slot, for example).</summary>
        public List<SynthEvent> setup = new List<SynthEvent>();
        public Func<long, float, int, SynthEvent> send;
        /// <summary>Frames searched either side of the reference's alignment (a route with its own smoothing lags more).</summary>
        public int lagWindow = 64;
    }

    /// <summary>One measure: a signal through a route, sent one way, against its reference.</summary>
    public struct ZipperResult
    {
        public ZipperSignal signal;
        public string route;
        public string schedule;
        /// <summary>RMS of (stream − reference) over the RMS of the reference, both channels, at the best lag.</summary>
        public double residualDb;
        public int lag;
        /// <summary>Z1, Z4: the strongest component within 6 Hz of carrier ± k × 60 Hz, k 1 to 8, relative to the carrier (left channel). NaN otherwise.</summary>
        public double sidebandsDb;
        /// <summary>The same measure on the reference render: what the trajectory itself puts there.</summary>
        public double referenceSidebandsDb;
        /// <summary>Z1, Z4: the strongest component anywhere 20 to 500 Hz from the carrier (jitter spreads the steps off the multiples of 60 Hz).</summary>
        public double spreadDb;
        public double referenceSpreadDb;
        /// <summary>
        /// The same three numbers for the <b>floor</b>: the trajectory's straight lines between the
        /// stream's points, sent every control block. What linear ramps (D2) cost by themselves; NaN when not measured.
        /// </summary>
        public double floorResidualDb, floorSidebandsDb, floorSpreadDb;

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "{0} {1} {2}: residual {3:F1} dB (lag {4}){5}{6}",
            signal, route, schedule, residualDb, lag,
            double.IsNaN(floorResidualDb) ? "" : string.Format(CultureInfo.InvariantCulture, " [floor {0:F1}]", floorResidualDb),
            double.IsNaN(sidebandsDb) ? "" : string.Format(CultureInfo.InvariantCulture,
                ", sidebands {0:F1} dB (reference {1:F1}{4}), 20-500 Hz {2:F1} dB (reference {3:F1}{5})",
                sidebandsDb, referenceSidebandsDb, spreadDb, referenceSpreadDb,
                double.IsNaN(floorSidebandsDb) ? "" : string.Format(CultureInfo.InvariantCulture, ", floor {0:F1}", floorSidebandsDb),
                double.IsNaN(floorSpreadDb) ? "" : string.Format(CultureInfo.InvariantCulture, ", floor {0:F1}", floorSpreadDb)));
    }

    /// <summary>
    /// The zipper measure (phase 4 plan §5.1, D7). One voice is rendered offline while one quantity
    /// follows a smooth trajectory, sent two ways: as a <b>stream</b> (targets at the given send
    /// frames, each ramping over the time since the previous send, as the generator's streams do)
    /// and as the <b>reference</b> (a target every control block, ramping over one block, the
    /// engine's own resolution). The stream reaches each value about one interval after it was
    /// sampled, by design, so the reference follows the trajectory through the same time map:
    /// at the frame where the stream's ramp k completes, the reference has the value the stream
    /// sampled at send k. The measure then compares shapes, not delays. A best lag within the
    /// route's window absorbs what remains (the constant offsets of block rounding, or a route's
    /// own smoothing).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static unsafe class ZipperMeasure
    {
        public const int SampleRate = 48000;
        public const int Block = SubtractiveSynth.ControlBlockFrames;
        /// <summary>Frames before the analysed window (the note's attack and the first ramps).</summary>
        public const int LeadFrames = SampleRate / 2;
        /// <summary>Analysed frames: a power of two for the spectrum, 5.46 s (0.18 Hz per bin).</summary>
        public const int WindowFrames = 1 << 18;
        public const int TotalFrames = LeadFrames + WindowFrames + 4800;
        /// <summary>A stream's ramp: the time since its previous send, from one control block to 50 ms (plan §5.3).</summary>
        public const int MinRamp = Block, MaxRamp = 2400;
        public const int VoiceId = 1;
        public const double CarrierHz = 1000.0;

        /// <summary>The tables Z7 to Z10 play, Basics in slot 0 (a <see cref="WavetableTestBank"/> the test owns); null leaves the oscillators silent.</summary>
        public static Dsp.WavetableDescriptor[] WavetableBank;

        static SynthEvent Set(SubtractiveParam p, float v) => SynthEvent.SetParameter(0, p, v);

        /// <summary>Pitch in MIDI note units for a frequency.</summary>
        public static float NoteFor(double hz) => (float)(69.0 + 12.0 * Math.Log(hz / 440.0, 2.0));

        /// <summary>The voice of a signal: its patch and the note, at frame 0. Every envelope is flat (attack 0, sustain 1).</summary>
        public static List<SynthEvent> Voice(ZipperSignal signal)
        {
            var e = new List<SynthEvent>
            {
                Set(SubtractiveParam.AmpAttack, 0f), Set(SubtractiveParam.AmpSustain, 1f), Set(SubtractiveParam.AmpDecay, 0f),
                Set(SubtractiveParam.MasterGainDb, -6f),
            };
            if (IsResonator(signal)) return ResonatorVoice(signal);
            if (IsWavetable(signal)) return WavetableVoice(signal);
            switch (signal)
            {
                case ZipperSignal.Z1Level:
                case ZipperSignal.Z4Pan:
                    e.Add(Set(SubtractiveParam.Osc1Shape, (float)Dsp.OscillatorShape.Sine));
                    e.Add(Set(SubtractiveParam.CutoffHz, 20000f));
                    e.Add(SynthEvent.NoteOn(0, VoiceId, NoteFor(CarrierHz), 1f));
                    break;
                case ZipperSignal.Z2Pitch:
                    e.Add(Set(SubtractiveParam.Osc1Shape, (float)Dsp.OscillatorShape.Sine));
                    e.Add(Set(SubtractiveParam.CutoffHz, 20000f));
                    e.Add(SynthEvent.NoteOn(0, VoiceId, 69f, 1f));
                    break;
                case ZipperSignal.Z3Cutoff:
                    e.Add(Set(SubtractiveParam.Osc1Shape, (float)Dsp.OscillatorShape.Saw));
                    e.Add(Set(SubtractiveParam.FilterType, (float)SynthFilterType.SvfLowPass));
                    e.Add(Set(SubtractiveParam.Resonance, 0.5f));
                    e.Add(Set(SubtractiveParam.CutoffHz, 1000f));
                    e.Add(SynthEvent.NoteOn(0, VoiceId, 48f, 1f));
                    break;
            }
            return e;
        }

        /// <summary>The trajectory, in the signal's real unit, at a time in seconds.</summary>
        public static float Trajectory(ZipperSignal signal, double seconds)
        {
            switch (signal)
            {
                case ZipperSignal.Z1Level: return (float)(-0.5 - 0.5 * Math.Cos(2 * Math.PI * 2.0 * seconds));
                case ZipperSignal.Z2Pitch: return (float)(12.0 * Math.Sin(2 * Math.PI * 1.0 * seconds));
                case ZipperSignal.Z3Cutoff: return (float)(2.0 * Math.Sin(2 * Math.PI * 2.0 * seconds));
                case ZipperSignal.Z4Pan: return (float)Math.Sin(2 * Math.PI * 2.0 * seconds);
                case ZipperSignal.Z5Speed: return (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * 2.0 * seconds));
                case ZipperSignal.Z6Position: return (float)(0.5 - 0.4 * Math.Cos(2 * Math.PI * 1.0 * seconds));
                case ZipperSignal.Z7Position: return (float)(0.5 - 0.4 * Math.Cos(2 * Math.PI * 1.0 * seconds));
                case ZipperSignal.Z8FilterCutoff: return (float)(2.0 * Math.Sin(2 * Math.PI * 2.0 * seconds));
                case ZipperSignal.Z9OscLevel: return (float)(-0.5 - 0.5 * Math.Cos(2 * Math.PI * 2.0 * seconds));
                case ZipperSignal.Z10Warp: return (float)(0.8 * Math.Sin(2 * Math.PI * 1.0 * seconds));
                default: return 0f;
            }
        }

        public static bool IsResonator(ZipperSignal signal) => signal == ZipperSignal.Z5Speed || signal == ZipperSignal.Z6Position;

        public static bool IsWavetable(ZipperSignal signal) => signal >= ZipperSignal.Z7Position;

        static SynthEvent SetW(WavetableParam p, float v) => WavetableEvents.Set(0, p, v);

        /// <summary>The wavetable synthesizer's setup for Z7 to Z10 (plan §5.7): one note at frame 0, envelope 4 at its defaults (sustain 0.8 long before the window), no effect.</summary>
        public static List<SynthEvent> WavetableVoice(ZipperSignal signal)
        {
            var e = new List<SynthEvent>
            {
                SetW(WavetableParam.MasterGainDb, -6f),
                SetW(WavetableParam.Osc1Table, 0f),
                SetW(WavetableParam.UnisonVoices, 1f),
                SetW(WavetableParam.Filter1Type, (float)(signal == ZipperSignal.Z8FilterCutoff ? WavetableFilterType.LowPass24 : WavetableFilterType.Off)),
                SetW(WavetableParam.Filter2Type, (float)WavetableFilterType.Off),
            };
            switch (signal)
            {
                case ZipperSignal.Z7Position:
                    e.Add(SynthEvent.NoteOn(0, VoiceId, 48f, 1f));
                    break;
                case ZipperSignal.Z8FilterCutoff:
                    e.Add(SetW(WavetableParam.Osc1Position, 2f / 3f));
                    e.Add(SetW(WavetableParam.Filter1Cutoff, 1000f));
                    e.Add(SetW(WavetableParam.Filter1Resonance, 0.5f));
                    e.Add(SynthEvent.NoteOn(0, VoiceId, 48f, 1f));
                    break;
                case ZipperSignal.Z9OscLevel:
                    e.Add(SynthEvent.NoteOn(0, VoiceId, NoteFor(CarrierHz), 1f));
                    break;
                case ZipperSignal.Z10Warp:
                    e.Add(SetW(WavetableParam.Osc1Warp, (float)Dsp.WarpMode.Bend));
                    e.Add(SynthEvent.NoteOn(0, VoiceId, 48f, 1f));
                    break;
            }
            return e;
        }

        public static WavetableDestination WavetableDestinationOf(ZipperSignal signal) =>
            signal == ZipperSignal.Z7Position ? WavetableDestination.Position
            : signal == ZipperSignal.Z8FilterCutoff ? WavetableDestination.Filter1Cutoff
            : signal == ZipperSignal.Z9OscLevel ? WavetableDestination.Osc1Level : WavetableDestination.Osc1Warp;

        /// <summary>The wavetable note's own offset (M8), in real units, ramping over the stream's interval.</summary>
        public static ZipperRoute WavetableOffset(ZipperSignal signal)
        {
            WavetableDestination d = WavetableDestinationOf(signal);
            return new ZipperRoute
            {
                name = "VoiceParameter " + d,
                send = (t, v, ramp) => WavetableEvents.Voice(t, VoiceId, d, v, ramp),
            };
        }

        /// <summary>The resonator's setup for Z5 and Z6: roughness 0 (the raw noise, the same in every render), no reverb, one contact at frame 0.</summary>
        public static List<SynthEvent> ResonatorVoice(ZipperSignal signal)
        {
            var e = new List<SynthEvent>
            {
                ResonatorEvents.Set(0, ResonatorParam.Roughness, 0f),
                ResonatorEvents.Set(0, ResonatorParam.ReverbMix, 0f),
                ResonatorEvents.ContactOn(0, VoiceId, signal == ZipperSignal.Z5Speed ? 0.3f : 0.5f, 1f),
            };
            if (signal == ZipperSignal.Z6Position)
                e.Add(ResonatorEvents.Contact(0, VoiceId, ContactParam.Speed, 0.6f, 0));
            return e;
        }

        public static bool HasCarrier(ZipperSignal signal) => signal == ZipperSignal.Z1Level || signal == ZipperSignal.Z4Pan || signal == ZipperSignal.Z9OscLevel;

        // Routes that exist before phase 4 (the baseline, M1).

        /// <summary>
        /// The global parameter that carries the signal through <c>SetParameter</c> and its fixed
        /// smoothing: Z1 <c>MasterGainDb</c> (the level as a gain, floored at -60 dB, around the
        /// voice's -6 dB), Z3 <c>CutoffHz</c>. Null for Z2 and Z4 (the plan's baseline has none).
        /// </summary>
        public static ZipperRoute GlobalSet(ZipperSignal signal)
        {
            if (signal == ZipperSignal.Z1Level)
                return new ZipperRoute
                {
                    name = "SetParameter MasterGainDb", lagWindow = 1024,
                    send = (t, v, ramp) => SynthEvent.SetParameter(t, SubtractiveParam.MasterGainDb, LevelToDb(v)),
                };
            if (signal == ZipperSignal.Z3Cutoff)
                return new ZipperRoute
                {
                    name = "SetParameter CutoffHz", lagWindow = 1024,
                    send = (t, v, ramp) => SynthEvent.SetParameter(t, SubtractiveParam.CutoffHz, OctavesToCutoff(v)),
                };
            return null;
        }

        /// <summary>The voice's -6 dB plus the level offset as a gain (1 + v), floored at -60 dB.</summary>
        public static float LevelToDb(float level) => -6f + 20f * (float)Math.Log10(Math.Max(1e-3, 1.0 + level));

        public static float OctavesToCutoff(float octaves) => 1000f * (float)Math.Pow(2.0, octaves);

        /// <summary>
        /// The destination, slot amount and expression scale that carry the signal through a note
        /// expression routed by modulation slot 1 (its fixed 20 ms smoothing).
        /// </summary>
        public static (ModDestination destination, float amount, float perUnit) ExpressionSlot(ZipperSignal signal)
        {
            switch (signal)
            {
                case ZipperSignal.Z1Level: return (ModDestination.Level, 1f, 1f);
                case ZipperSignal.Z2Pitch: return (ModDestination.Pitch, 0.5f, 1f / 12f);
                case ZipperSignal.Z3Cutoff: return (ModDestination.Cutoff, 0.25f, 0.5f);
                default: return (ModDestination.Pan, 1f, 1f);
            }
        }

        public static ZipperRoute Expression(ZipperSignal signal)
        {
            var (destination, amount, perUnit) = ExpressionSlot(signal);
            return new ZipperRoute
            {
                name = "expression via a slot to " + destination, lagWindow = 1024,
                setup =
                {
                    Set(SubtractiveParam.Mod1Source, (float)ModSource.NoteX),
                    Set(SubtractiveParam.Mod1Destination, (float)destination),
                    Set(SubtractiveParam.Mod1Amount, amount),
                },
                send = (t, v, ramp) => SynthEvent.Expression(t, VoiceId, NoteExpression.X, Math.Max(-1f, Math.Min(1f, v * perUnit))),
            };
        }

        // Routes built in phase 4.

        /// <summary>
        /// The global parameter through <c>RampParameter</c> (M2): Z1 <c>MasterGainDb</c>, Z3
        /// <c>CutoffHz</c>, each ramping over the stream's interval. Null for Z2 and Z4.
        /// </summary>
        public static ZipperRoute GlobalRamp(ZipperSignal signal)
        {
            if (signal == ZipperSignal.Z1Level)
                return new ZipperRoute
                {
                    name = "RampParameter MasterGainDb",
                    send = (t, v, ramp) => SynthEvent.Ramp(t, SubtractiveParam.MasterGainDb, LevelToDb(v), ramp),
                };
            if (signal == ZipperSignal.Z3Cutoff)
                return new ZipperRoute
                {
                    name = "RampParameter CutoffHz",
                    send = (t, v, ramp) => SynthEvent.Ramp(t, SubtractiveParam.CutoffHz, OctavesToCutoff(v), ramp),
                };
            return null;
        }

        public static ModDestination DestinationOf(ZipperSignal signal) =>
            signal == ZipperSignal.Z1Level ? ModDestination.Level
            : signal == ZipperSignal.Z2Pitch ? ModDestination.Pitch
            : signal == ZipperSignal.Z3Cutoff ? ModDestination.Cutoff : ModDestination.Pan;

        /// <summary>The note's own offset through <c>VoiceParameter</c> (M3), in real units, ramping over the stream's interval.</summary>
        public static ZipperRoute VoiceOffset(ZipperSignal signal)
        {
            ModDestination d = DestinationOf(signal);
            return new ZipperRoute
            {
                name = "VoiceParameter " + d,
                send = (t, v, ramp) => SynthEvent.VoiceParameter(t, VoiceId, d, v, ramp),
            };
        }

        /// <summary>The resonator's contact (M12): Z5 its <c>Speed</c>, Z6 its <c>Position</c>, through <c>VoiceParameter</c>, ramping over the stream's interval.</summary>
        public static ZipperRoute ContactRoute(ZipperSignal signal)
        {
            ContactParam p = signal == ZipperSignal.Z5Speed ? ContactParam.Speed : ContactParam.Position;
            return new ZipperRoute
            {
                name = "Contact " + p,
                send = (t, v, ramp) => ResonatorEvents.Contact(t, VoiceId, p, v, ramp),
            };
        }

        // Schedules.

        /// <summary>Send frames every <paramref name="interval"/> frames from 0 to the end of the render.</summary>
        public static long[] Uniform(int interval)
        {
            var frames = new List<long>();
            for (long t = 0; t < TotalFrames; t += interval) frames.Add(t);
            return frames.ToArray();
        }

        /// <summary>
        /// Send frames from recorded frame lengths in milliseconds, each rounded to whole frames,
        /// starting at <paramref name="startIndex"/> of the recording (past its first frames).
        /// </summary>
        public static long[] FromIntervals(IReadOnlyList<float> milliseconds, int startIndex = 600)
        {
            var frames = new List<long> { 0 };
            long t = 0;
            for (int i = startIndex; t < TotalFrames; i = (i + 1) % milliseconds.Count)
            {
                t += Math.Max(1L, (long)Math.Round(milliseconds[i] * SampleRate / 1000.0));
                frames.Add(t);
            }
            return frames.ToArray();
        }

        /// <summary>The recorded frame lengths of a fixture (one length in milliseconds per line).</summary>
        public static float[] LoadIntervals(string fixture)
        {
            string path = Path.Combine("Packages/com.sonosthesia.sound/Tests/EditMode/Fixtures", fixture);
            var values = new List<float>();
            foreach (string line in File.ReadAllLines(path))
                if (float.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) values.Add(v);
            return values.ToArray();
        }

        public static bool HasFixture(string fixture) =>
            File.Exists(Path.Combine("Packages/com.sonosthesia.sound/Tests/EditMode/Fixtures", fixture));

        static long CeilBlock(long t) => (t + Block - 1) / Block * Block;

        /// <summary>The ramp a stream sends: the time since the previous send, between one block and 50 ms; 0 for the first.</summary>
        public static int RampFor(long[] sends, int k) =>
            k == 0 ? 0 : (int)Math.Max(MinRamp, Math.Min(MaxRamp, sends[k] - sends[k - 1]));

        /// <summary>
        /// The control update at which a ramp sent at <paramref name="send"/> reaches its target: it
        /// begins at the first control boundary at or after its frame and lasts its length rounded up
        /// to whole blocks (plan §5.2).
        /// </summary>
        public static long Completion(long send, int ramp) =>
            CeilBlock(send) + (ramp <= Block ? 0 : Block * ((ramp + Block - 1) / Block - 1));

        /// <summary>The stream's events: at each send, the trajectory at that frame, ramping over the interval.</summary>
        public static List<SynthEvent> StreamEvents(ZipperSignal signal, ZipperRoute route, long[] sends)
        {
            var events = new List<SynthEvent>();
            for (int k = 0; k < sends.Length; k++)
            {
                if (sends[k] >= TotalFrames) break;
                events.Add(route.send(sends[k], Trajectory(signal, sends[k] / (double)SampleRate), RampFor(sends, k)));
            }
            return events;
        }

        /// <summary>
        /// The reference's events: a target every control block, ramping over one block, following
        /// the trajectory through the stream's time map (completion of ramp k → send frame k).
        /// </summary>
        /// <param name="linear">
        /// False: the trajectory itself through the time map (the reference). True: the straight lines
        /// between the stream's own points through the same map (the <b>floor</b>: what a stream that
        /// ramps linearly, D2, would give with no control-block steps; the error of the shape that D2 chose).
        /// </param>
        public static List<SynthEvent> ReferenceEvents(ZipperSignal signal, ZipperRoute route, long[] sends, bool linear = false)
        {
            int n = 0;
            while (n < sends.Length && sends[n] < TotalFrames) n++;
            var completion = new long[n];
            for (int k = 0; k < n; k++) completion[k] = Completion(sends[k], RampFor(sends, k));
            var events = new List<SynthEvent>();
            int seg = 0;
            for (long r = 0; r < TotalFrames; r += Block)
            {
                while (seg + 1 < n && completion[seg + 1] <= r) seg++;
                double source;
                float value;
                if (r <= completion[0]) { source = sends[0]; value = Trajectory(signal, source / SampleRate); }
                else if (seg + 1 >= n) { source = sends[n - 1] + (r - completion[n - 1]); value = Trajectory(signal, (linear ? sends[n - 1] : source) / SampleRate); }
                else
                {
                    double a = completion[seg], b = completion[seg + 1];
                    double u = (r - a) / (b - a);
                    source = sends[seg] + (sends[seg + 1] - sends[seg]) * u;
                    if (linear)
                    {
                        float v0 = Trajectory(signal, sends[seg] / (double)SampleRate), v1 = Trajectory(signal, sends[seg + 1] / (double)SampleRate);
                        value = (float)(v0 + (v1 - v0) * u);
                    }
                    else value = Trajectory(signal, source / SampleRate);
                }
                events.Add(route.send(r, value, r == 0 ? 0 : Block));
            }
            return events;
        }

        public static (float[] left, float[] right) Render(ZipperSignal signal, ZipperRoute route, List<SynthEvent> sends,
            Action<IntPtr> configure = null)
        {
            var events = new List<SynthEvent>(route.setup);
            events.InsertRange(0, Voice(signal));
            // The voice's events come first at frame 0: the note-on, then the route's first send.
            events.AddRange(sends);
            if (IsResonator(signal))
            {
                ScrapedResonator* resonator = ScrapedResonator.Create(SampleRate);
                try
                {
                    configure?.Invoke((IntPtr)resonator);
                    var l = new float[TotalFrames];
                    var r = new float[TotalFrames];
                    fixed (float* pl = l)
                    fixed (float* pr = r)
                        OfflineRenderer.RenderStereo(resonator, StableByTime(events), pl, pr, TotalFrames, 256);
                    return (l, r);
                }
                finally { ScrapedResonator.Destroy(resonator); }
            }
            if (IsWavetable(signal))
                return OfflineRenderer.RenderWavetable(StableByTime(events), TotalFrames, WavetableBank, 256, SampleRate, setup: p => configure?.Invoke(p));
            SubtractiveSynth* synth = SubtractiveSynth.Create(SampleRate);
            try
            {
                configure?.Invoke((IntPtr)synth);
                var l = new float[TotalFrames];
                var r = new float[TotalFrames];
                fixed (float* pl = l)
                fixed (float* pr = r)
                    OfflineRenderer.RenderStereo(synth, StableByTime(events), pl, pr, TotalFrames, 256);
                return (l, r);
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>Sorts by time, keeping the order of equal times (<c>OrderBy</c> in the renderer is stable too).</summary>
        static List<SynthEvent> StableByTime(List<SynthEvent> events)
        {
            var indexed = new List<(SynthEvent e, int i)>(events.Count);
            for (int i = 0; i < events.Count; i++) indexed.Add((events[i], i));
            indexed.Sort((a, b) => a.e.time != b.e.time ? a.e.time.CompareTo(b.e.time) : a.i.CompareTo(b.i));
            var sorted = new List<SynthEvent>(events.Count);
            foreach (var (e, _) in indexed) sorted.Add(e);
            return sorted;
        }

        /// <summary>Measures a signal through a route sent at <paramref name="sends"/>.</summary>
        public static ZipperResult Measure(ZipperSignal signal, ZipperRoute route, long[] sends, string schedule,
            Action<IntPtr> configure = null, bool withFloor = false)
        {
            var stream = Render(signal, route, StreamEvents(signal, route, sends), configure);
            var reference = Render(signal, route, ReferenceEvents(signal, route, sends), configure);
            ZipperResult result = CompareAny(signal, stream, reference, route.lagWindow);
            if (withFloor)
            {
                var floor = Render(signal, route, ReferenceEvents(signal, route, sends, linear: true), configure);
                ZipperResult f = CompareAny(signal, floor, reference, route.lagWindow);
                result.floorResidualDb = f.residualDb;
                result.floorSidebandsDb = f.sidebandsDb;
                result.floorSpreadDb = f.spreadDb;
            }
            result.signal = signal;
            result.route = route.name;
            result.schedule = schedule;
            return result;
        }

        /// <summary>The comparison that suits the signal: the pitch tracks for Z2, the waveforms otherwise.</summary>
        static ZipperResult CompareAny(ZipperSignal signal, (float[] left, float[] right) stream, (float[] left, float[] right) reference, int lagWindow)
        {
            if (signal != ZipperSignal.Z2Pitch)
            {
                ZipperResult r = Compare(stream, reference, lagWindow, HasCarrier(signal) ? CarrierHz : 0);
                r.floorResidualDb = r.floorSidebandsDb = r.floorSpreadDb = double.NaN;
                return r;
            }
            var (residual, lag) = PitchResidual(stream.left, reference.left, lagWindow);
            return new ZipperResult
            {
                residualDb = residual, lag = lag,
                sidebandsDb = double.NaN, referenceSidebandsDb = double.NaN, spreadDb = double.NaN, referenceSpreadDb = double.NaN,
                floorResidualDb = double.NaN, floorSidebandsDb = double.NaN, floorSpreadDb = double.NaN,
            };
        }

        /// <summary>The residual at the best lag in ±<paramref name="lagWindow"/>, and the sidebands when a carrier is given.</summary>
        public static ZipperResult Compare((float[] left, float[] right) stream, (float[] left, float[] right) reference,
            int lagWindow, double carrierHz)
        {
            var (residual, lag) = Residual(stream, reference, lagWindow);
            var result = new ZipperResult
            {
                residualDb = residual, lag = lag,
                sidebandsDb = double.NaN, referenceSidebandsDb = double.NaN, spreadDb = double.NaN, referenceSpreadDb = double.NaN,
            };
            if (carrierHz > 0)
            {
                (result.sidebandsDb, result.spreadDb) = Sidebands(stream.left, LeadFrames, carrierHz);
                (result.referenceSidebandsDb, result.referenceSpreadDb) = Sidebands(reference.left, LeadFrames, carrierHz);
            }
            return result;
        }

        /// <summary>10 log10 of the residual energy over the reference's, both channels, over the window; -200 when equal.</summary>
        public static (double db, int lag) Residual((float[] left, float[] right) stream, (float[] left, float[] right) reference, int lagWindow)
        {
            double referenceEnergy = 0;
            for (int i = LeadFrames; i < LeadFrames + WindowFrames; i++)
                referenceEnergy += (double)reference.left[i] * reference.left[i] + (double)reference.right[i] * reference.right[i];
            double Error(int lag)
            {
                double e = 0;
                for (int i = LeadFrames; i < LeadFrames + WindowFrames; i++)
                {
                    double dl = stream.left[i] - reference.left[i - lag];
                    double dr = stream.right[i] - reference.right[i - lag];
                    e += dl * dl + dr * dr;
                }
                return e;
            }
            int window = Math.Min(lagWindow, LeadFrames - 1);
            // Coarse steps of 4 frames (a 1 kHz carrier has 48 per period), then every frame around the best.
            int best = 0;
            double bestError = Error(0);
            for (int lag = -window; lag <= window; lag += 4)
            {
                double e = Error(lag);
                if (e < bestError) { bestError = e; best = lag; }
            }
            int coarse = best;
            for (int lag = Math.Max(-window, coarse - 3); lag <= Math.Min(window, coarse + 3); lag++)
            {
                double e = Error(lag);
                if (e < bestError) { bestError = e; best = lag; }
            }
            if (referenceEnergy <= 0) return (double.NaN, best);
            return (bestError <= 0 ? -200 : 10 * Math.Log10(bestError / referenceEnergy), best);
        }

        /// <summary>
        /// The pitch track of a sine, in semitones from A 440: one point per period, at the middle of
        /// two successive upward zero crossings (each placed by linear interpolation), over the
        /// window with one window's lag either side.
        /// </summary>
        public static (double[] time, double[] semitones) PitchTrack(float[] x, int from, int to)
        {
            var crossings = new List<double>();
            for (int i = Math.Max(1, from); i < Math.Min(x.Length, to); i++)
                if (x[i - 1] < 0f && x[i] >= 0f)
                    crossings.Add(i - 1 + x[i - 1] / (double)(x[i - 1] - x[i]));
            int n = Math.Max(0, crossings.Count - 1);
            var time = new double[n];
            var semitones = new double[n];
            for (int j = 0; j < n; j++)
            {
                time[j] = 0.5 * (crossings[j] + crossings[j + 1]);
                semitones[j] = 12.0 * Math.Log(SampleRate / (crossings[j + 1] - crossings[j]) / 440.0, 2.0);
            }
            return (time, semitones);
        }

        /// <summary>A track's value at a time, by linear interpolation (the track's times increase).</summary>
        static double At((double[] time, double[] value) track, double t, ref int cursor)
        {
            var (time, value) = track;
            if (cursor > 0 && time[cursor] > t) cursor = 0;
            while (cursor + 1 < time.Length - 1 && time[cursor + 1] <= t) cursor++;
            double a = time[cursor], b = time[cursor + 1];
            double u = Math.Max(0, Math.Min(1, (t - a) / (b - a)));
            return value[cursor] + (value[cursor + 1] - value[cursor]) * u;
        }

        /// <summary>
        /// Z2: the RMS of the difference of the two pitch tracks over the RMS of the reference's
        /// excursion from its mean, in dB, at the best lag, sampled every control block over the window.
        /// A residual of the waveform means nothing for pitch: any pitch error integrates into phase.
        /// </summary>
        public static (double db, int lag) PitchResidual(float[] stream, float[] reference, int lagWindow)
        {
            int window = Math.Min(lagWindow, LeadFrames - 1);
            var s = PitchTrack(stream, LeadFrames - 2 * Block, LeadFrames + WindowFrames + 2 * Block);
            var r = PitchTrack(reference, LeadFrames - window - 2 * Block, LeadFrames + WindowFrames + window + 2 * Block);
            double mean = 0, energy = 0;
            int count = 0, cr = 0;
            for (int i = LeadFrames; i < LeadFrames + WindowFrames; i += Block, count++) mean += At(r, i, ref cr);
            mean /= count;
            cr = 0;
            for (int i = LeadFrames; i < LeadFrames + WindowFrames; i += Block)
            {
                double d = At(r, i, ref cr) - mean;
                energy += d * d;
            }
            double Error(int lag)
            {
                double e = 0;
                int cs = 0, c = 0;
                for (int i = LeadFrames; i < LeadFrames + WindowFrames; i += Block)
                {
                    double d = At(s, i, ref cs) - At(r, i - lag, ref c);
                    e += d * d;
                }
                return e;
            }
            int best = 0;
            double bestError = Error(0);
            for (int lag = -window; lag <= window; lag += 8)
            {
                double e = Error(lag);
                if (e < bestError) { bestError = e; best = lag; }
            }
            int coarse = best;
            for (int lag = Math.Max(-window, coarse - 7); lag <= Math.Min(window, coarse + 7); lag++)
            {
                double e = Error(lag);
                if (e < bestError) { bestError = e; best = lag; }
            }
            return (bestError <= 0 ? -200 : 10 * Math.Log10(bestError / energy), best);
        }

        /// <summary>
        /// The strongest component within 6 Hz of carrier ± k × 60 Hz (k 1 to 8), and the strongest
        /// anywhere 20 to 500 Hz from the carrier, both relative to the carrier (the strongest bin within
        /// 1 Hz of it), in dB, over <see cref="WindowFrames"/> from <paramref name="start"/>.
        /// </summary>
        public static (double atMultiples, double spread) Sidebands(float[] signal, int start, double carrierHz)
        {
            double[] magnitude = Spectrum.Magnitudes(new ReadOnlySpan<float>(signal, start, WindowFrames), WindowFrames);
            double binHz = SampleRate / (double)WindowFrames;
            double Max(double fromHz, double toHz)
            {
                int a = Math.Max(0, (int)Math.Floor(fromHz / binHz)), b = Math.Min(magnitude.Length - 1, (int)Math.Ceiling(toHz / binHz));
                double m = 0;
                for (int i = a; i <= b; i++) m = Math.Max(m, magnitude[i]);
                return m;
            }
            double carrier = Max(carrierHz - 1, carrierHz + 1);
            double multiples = 0;
            for (int k = 1; k <= 8; k++)
            {
                multiples = Math.Max(multiples, Max(carrierHz + 60 * k - 6, carrierHz + 60 * k + 6));
                multiples = Math.Max(multiples, Max(carrierHz - 60 * k - 6, carrierHz - 60 * k + 6));
            }
            double spread = Math.Max(Max(carrierHz + 20, carrierHz + 500), Max(carrierHz - 500, carrierHz - 20));
            return (20 * Math.Log10(multiples / carrier), 20 * Math.Log10(spread / carrier));
        }
    }
}
