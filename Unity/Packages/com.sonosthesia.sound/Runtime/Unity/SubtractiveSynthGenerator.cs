// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.IntegerTime;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SubtractiveSynthRealtime : GeneratorInstance.IRealtime
    {
        public const int ScratchFrames = SynthRealtimeCore.ScratchFrames;
        public const int DrainCapacity = SynthRealtimeCore.DrainCapacity;

        internal SubtractiveSynth* synth;
        /// <summary>What every instrument's host shares (phase 4, M13): the direct path, the safety stage, the capture, the monitor, the band meter.</summary>
        internal SynthRealtimeCore core;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public void Update(UpdatedDataContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out SynthEvent e))
                {
                    if (synth == null) continue;
                    core.Arrive(e.time, synth->Frame);
                    synth->Enqueue(e);
                }
                else if (element.TryGetData(out SynthStamp s)) core.Stamp(s.ticks);
                else if (element.TryGetData(out SynthBandRequest b)) core.BandRequest(b.on);
            }
        }

        public GeneratorInstance.Result Process(in RealtimeContext context, Pipe pipe,
            ChannelBuffer buffer, GeneratorInstance.Arguments args)
        {
            long start = ProfilerUnsafeUtility.Timestamp;
            core.BeginBlock(start);

            int frames = buffer.frameCount;
            if (synth == null || !core.Ready)
            {
                buffer.Clear();
                return frames;
            }
            if (core.Direct)
            {
                core.Publish(synth->Frame, start);
                DrainRing(SynthDirectLink.MainRing, start);
                DrainRing(SynthDirectLink.ThreadRing, start);
            }

            long engineFrame = synth->Frame;
            float peakLeft = 0f, peakRight = 0f;
            bool nonFinite = false;
            for (int done = 0; done < frames;)
            {
                int n = math.min(ScratchFrames, frames - done);
                synth->Render(core.scratch, core.scratchRight, n);
                core.Output(ref buffer, done, n, ref peakLeft, ref peakRight, ref nonFinite);
                done += n;
            }
            if (nonFinite)
            {
                synth->Reset();
                core.resets++;
            }

            int voices = synth->ActiveVoices;
            if (core.monitor != null)
            {
                core.WriteBands();
                core.monitor->EndBlock(peakLeft, peakRight, core.clamped, synth);
                core.monitor->TakeEvents(synth->VoiceEvents, synth->Frame);
            }
            else
            {
                synth->ClearVoicePeaks();
                synth->ConsumeVoiceEvents(synth->SortReadyVoiceEvents());
            }
            core.WriteBlockRecord(engineFrame, context.dspTime, frames, voices, start, ProfilerUnsafeUtility.Timestamp);

            pipe.SendData(context, new SynthReport
            {
                blockCounter = core.blocks++,
                engineFrame = engineFrame,
                dspTime = context.dspTime,
                frames = frames,
                voicesActive = voices,
                eventsDropped = synth->EventsDropped,
                eventsLate = core.late,
                peak = math.max(peakLeft, peakRight),
                clampedSamples = core.clamped,
                nonFiniteResets = core.resets,
                limitedFrames = synth->LimitedFrames,
                voiceEventsUnmatched = synth->VoiceEventsUnmatched,
                voiceEventsDropped = synth->VoiceEventsDropped
            });
            return frames;
        }

        /// <summary>Takes a ring's events into the engine's queue, as <see cref="Update"/> does for the pipe's.</summary>
        void DrainRing(int ring, long start)
        {
            int n = core.Drain(ring, start, EventQueue.Capacity - synth->QueuedEvents);
            for (int i = 0; i < n; i++)
            {
                SynthEvent e = core.drain[i].e;
                core.Arrive(e.time, synth->Frame);
                synth->Enqueue(e);
            }
        }
    }

    public unsafe struct SubtractiveSynthControl : GeneratorInstance.IControl<SubtractiveSynthRealtime>
    {
        internal fixed float initial[SubtractiveParameters.Count];
        internal uint seed;
        internal SynthControlCore core;

        SubtractiveSynth* _synth;

        public void Configure(ControlContext context, ref SubtractiveSynthRealtime realtime, in AudioFormat format,
            out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            if (core.BeginConfigure(format, _synth != null))
            {
                SubtractiveSynth.Destroy(_synth);
                _synth = SubtractiveSynth.Create(format.sampleRate, seed);
                // Always on in the generator (phase 3 plan D7): transparent under -1 dBFS.
                _synth->limiterOn = true;
                for (int p = 0; p < SubtractiveParameters.Count; p++) _synth->Initialise((SubtractiveParam)p, initial[p]);
            }
            core.EndConfigure(format, ref realtime.core);
            realtime.synth = _synth;
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Stereo, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe) => core.Update(context, pipe);

        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => core.OnMessage(context, pipe, message);

        public void Dispose(ControlContext context, ref SubtractiveSynthRealtime realtime)
        {
            realtime.synth = null;
            core.Dispose(ref realtime.core);
            SubtractiveSynth.Destroy(_synth);
            _synth = null;
        }
    }

    /// <summary>
    /// The subtractive synthesizer on an <see cref="AudioSource"/> (plan §6.7, phase 2 plan §7.2).
    /// <see cref="initialPatch"/> holds the parameter values an instance starts with;
    /// <see cref="SetParameter"/> and <see cref="ApplyPatch"/> write it, and also send to the
    /// engine when an instance exists. Events are scheduled at <see cref="SynthGeneratorBase.EstimatedEngineFrame"/>
    /// plus <see cref="SynthGeneratorBase.latencyFrames"/>. Every method is safe to call without a generator
    /// instance: it sends nothing and returns -1 where a value is expected. The C# events are
    /// raised on the main thread by every call that changes state, whichever input made it.
    /// Notes, their offsets and streams, and the notes held across a reset are the
    /// <see cref="NoteSynthGeneratorBase"/>'s (phase 5, M10); the typed methods here call it.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Subtractive Synth Generator")]
    public sealed class SubtractiveSynthGenerator : NoteSynthGeneratorBase
    {
        [Tooltip("Parameter values the synthesizer starts with. SetParameter and ApplyPatch write it.")]
        public SynthPatch initialPatch = SynthPatch.CreateDefault();

        readonly ParameterTargets _targets = new ParameterTargets(SubtractiveParameters.Table);

        /// <summary>A parameter's target changed: parameter, new target (clamped).</summary>
        public event Action<SubtractiveParam, float> ParameterChanged;

        /// <summary>Parameter values the current instance was created with.</summary>
        public IReadOnlyList<float> InitialValues => _targets.Initial;

        void Changed(SubtractiveParam parameter, float v)
        {
            ParameterChanged?.Invoke(parameter, v);
            if (_targets.Persists((int)parameter)) RaiseStoredParameterChanged();
            switch (parameter)
            {
                case SubtractiveParam.PitchBendSemitones: RaisePerformanceChanged(PerformanceControl.Bend); break;
                case SubtractiveParam.ModWheel: RaisePerformanceChanged(PerformanceControl.ModWheel); break;
                case SubtractiveParam.MasterGainDb: RaisePerformanceChanged(PerformanceControl.GainDb); break;
                case SubtractiveParam.CutoffHz: RaisePerformanceChanged(PerformanceControl.Brightness); break;
            }
        }

        public override string PatchInstrument => "";
        public override string UserPatchFolderName => "Patches";
        public override SynthPatch CurrentPatch => initialPatch;
        public override SynthPatch CreateDefaultPatch() => SynthPatch.CreateDefault();

        // What the note base needs (phase 5, M10).

        public override int SharedParameterCount => SubtractiveParameters.Count;
        public override bool TryGetSharedParameter(int parameter, out ParamInfo info)
        {
            bool known = (uint)parameter < SubtractiveParameters.Count;
            info = known ? SubtractiveParameters.Table[parameter] : default;
            return known;
        }
        public override float GetRest(int parameter) => GetParameterTarget((SubtractiveParam)parameter);
        public override bool TryGetSharedBend(out int parameter, out float perSemitone)
        {
            parameter = (int)SubtractiveParam.PitchBendSemitones;
            perSemitone = 1f;
            return true;
        }
        public override int MacroCount => SubtractiveParameters.Macros;
        public override int MacroParameter(int macro) => (uint)macro < SubtractiveParameters.Macros ? (int)SubtractiveParam.Macro1 + macro : -1;
        public override string GetMacroName(int macro) => initialPatch != null ? initialPatch.MacroName(macro) : null;

        /// <summary>Names macro <paramref name="macro"/> (0-based) in the current patch; null or empty removes the name.</summary>
        public void SetMacroName(int macro, string macroName)
        {
            if ((uint)macro >= SubtractiveParameters.Macros || initialPatch == null) return;
            if (initialPatch.MacroName(macro) == (string.IsNullOrEmpty(macroName) ? null : macroName)) return;
            initialPatch.SetText(SynthPatch.MacroNameId(macro), macroName);
            RaiseNamesChanged();
            RaiseStoredParameterChanged();
        }

        public override int VoiceDestinationCount => SubtractiveVoice.OffsetCount;
        public override void VoiceOffsetLimits(int destination, out float min, out float max) =>
            SubtractiveVoice.OffsetLimits((ModDestination)destination, out min, out max);
        public override float ClampVoiceValue(int destination, float value) =>
            SubtractiveParameters.ClampAbsolute((ModDestination)destination, value);
        public override ParamTable ParameterTable => SubtractiveParameters.Table;
        protected override float ReleaseSeconds => _targets[(int)SubtractiveParam.AmpRelease];
        public override int SlotCount => SubtractiveSynth.SlotCount;
        public override int VoiceDestination(ModDestination destination) =>
            destination > ModDestination.None && (int)destination <= SubtractiveVoice.OffsetCount ? (int)destination : 0;

        /// <summary>Bend: <c>PitchBendSemitones</c> = amount × the input's range; wheel, gain, brightness: <c>ModWheel</c>, <c>MasterGainDb</c>, <c>CutoffHz</c>.</summary>
        public override bool MapPerformance(PerformanceControl control, float value, float bendRangeSemitones, out int parameter, out float target)
        {
            SubtractiveParam p;
            switch (control)
            {
                case PerformanceControl.Bend: p = SubtractiveParam.PitchBendSemitones; value *= bendRangeSemitones; break;
                case PerformanceControl.ModWheel: p = SubtractiveParam.ModWheel; break;
                case PerformanceControl.GainDb: p = SubtractiveParam.MasterGainDb; break;
                case PerformanceControl.Brightness: p = SubtractiveParam.CutoffHz; break;
                default:
                    parameter = -1;
                    target = 0f;
                    return false;
            }
            parameter = (int)p;
            target = SubtractiveParameters.Spec(p).Clamp(value);
            return true;
        }

        public override float GetPerformance(PerformanceControl control, float bendRangeSemitones)
        {
            switch (control)
            {
                case PerformanceControl.Bend:
                    return bendRangeSemitones > 0f ? GetParameterTarget(SubtractiveParam.PitchBendSemitones) / bendRangeSemitones : 0f;
                case PerformanceControl.ModWheel: return GetParameterTarget(SubtractiveParam.ModWheel);
                case PerformanceControl.GainDb: return GetParameterTarget(SubtractiveParam.MasterGainDb);
                case PerformanceControl.Brightness: return GetParameterTarget(SubtractiveParam.CutoffHz);
                default: return 0f;
            }
        }

        public override void SetParameterIndex(int parameter, float value) => SetParameter((SubtractiveParam)parameter, value);

        public override void SetParameterIndexAt(int parameter, float value, long engineFrame) =>
            SetParameterAt((SubtractiveParam)parameter, value, engineFrame);

        public override void NotifyParameterIndexSet(int parameter, float value) => NotifyParameterSet((SubtractiveParam)parameter, value);

        /// <summary>Targets start as the initial patch's values (performance parameters at their defaults).</summary>
        void EnsureTargets()
        {
            if (_targets.TryBegin()) SyncPersistedTargets();
        }

        /// <summary>Persisted parameters' targets take the initial patch's values, which a script may have written directly.</summary>
        void SyncPersistedTargets()
        {
            initialPatch ??= SynthPatch.CreateDefault();
            _targets.Load(initialPatch.Resolve());
        }

        protected override unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core)
        {
            EnsureTargets();
            SyncPersistedTargets();
            var control = new SubtractiveSynthControl { seed = seed, core = core };
            _targets.BeginInstance(control.initial);
            ContributeTo(control.initial);
            _targets.RememberInitial(control.initial);
            BeginNoteInstance();
            return context.AllocateGenerator(new SubtractiveSynthRealtime(), control, nestedFormat, creationParameters);
        }

        /// <summary>
        /// The initial patch was edited (Inspector, undo, a script): each persisted parameter whose
        /// value differs from its target becomes the new target, is sent when an instance exists,
        /// and raises <see cref="ParameterChanged"/>.
        /// </summary>
        void OnValidate()
        {
            if (!_targets.Ready)
            {
                EnsureTargets();
                return;
            }
            initialPatch ??= SynthPatch.CreateDefault();
            RaiseNamesChanged();
            float[] values = initialPatch.Resolve();
            for (int p = 0; p < values.Length; p++)
                if (_targets.Differs(p, values)) SetParameter((SubtractiveParam)p, values[p]);
        }

        /// <summary>
        /// Sets every persisted parameter to the patch's value (its default where the patch has no
        /// entry). Notes keep sounding. Another instrument's patch is refused with a warning (phase
        /// 4, M13): false.
        /// </summary>
        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!AcceptsPatch(patch)) return false;
            float[] values = patch.Resolve();
            string patchName = patch.name;
            EnsureTargets();
            for (int m = 0; m < SubtractiveParameters.Macros; m++) initialPatch.SetText(SynthPatch.MacroNameId(m), patch.MacroName(m));
            RaiseNamesChanged();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_targets.Persists(p)) SetParameter((SubtractiveParam)p, values[p]);
            initialPatch.name = patchName;
            return true;
        }

        /// <summary>A patch of the current targets of every persisted parameter, with the macros' names.</summary>
        public override SynthPatch CapturePatch(string patchName)
        {
            EnsureTargets();
            SynthPatch patch = _targets.Capture(patchName, PatchInstrument);
            for (int m = 0; m < SubtractiveParameters.Macros; m++) patch.SetText(SynthPatch.MacroNameId(m), GetMacroName(m));
            return patch;
        }

        // Per-voice offsets by the subtractive voice's destinations (phase 4 plan §5.2); the base does the work.

        /// <summary>Moves one note's offset on a modulation destination (phase 4 plan §5.2), in real units, over 10 ms.</summary>
        public void SetVoiceParameter(int voiceId, ModDestination destination, float value) =>
            SetVoiceParameter(voiceId, (int)destination, value);

        /// <summary>Moves one note's offset from an engine frame over a ramp in frames (rounded up to whole 32-frame updates; 0: at once).</summary>
        public void SetVoiceParameterAt(int voiceId, ModDestination destination, float value, long engineFrame, int rampFrames) =>
            SetVoiceParameterAt(voiceId, (int)destination, value, engineFrame, rampFrames);

        /// <summary>A stream of one note's offset (see <see cref="NoteSynthGeneratorBase.StreamVoiceParameter(int, int, float)"/>).</summary>
        public void StreamVoiceParameter(int voiceId, ModDestination destination, float value) =>
            StreamVoiceParameter(voiceId, (int)destination, value);

        /// <summary>The offsets remembered for a note (its latest targets), for tests and followers; false when none.</summary>
        public bool TryGetVoiceOffset(int voiceId, ModDestination destination, out float value) =>
            TryGetVoiceOffset(voiceId, (int)destination, out value);

        // Sound phase 6 (M5 to M7): a note's shape, its absolute values and predicted streams, by the subtractive voice's destinations.

        /// <summary>An offset of a note's shape or release on one of the subtractive voice's destinations (sound phase 6, D5).</summary>
        public static VoiceOffset Offset(ModDestination destination, float value) => new VoiceOffset((int)destination, value);

        public void StreamVoiceParameter(int voiceId, ModDestination destination, float value, StreamMode mode) =>
            StreamVoiceParameter(voiceId, (int)destination, value, mode);

        public void SetVoiceValue(int voiceId, ModDestination destination, float value) =>
            SetVoiceValue(voiceId, (int)destination, value);

        public void SetVoiceValueAt(int voiceId, ModDestination destination, float value, long engineFrame, int rampFrames) =>
            SetVoiceValueAt(voiceId, (int)destination, value, engineFrame, rampFrames);

        public void ClearVoiceValue(int voiceId, ModDestination destination) => ClearVoiceValue(voiceId, (int)destination);

        public void ClearVoiceValueAt(int voiceId, ModDestination destination, long engineFrame) =>
            ClearVoiceValueAt(voiceId, (int)destination, engineFrame);

        public bool TryGetVoiceValue(int voiceId, ModDestination destination, out float value) =>
            TryGetVoiceValue(voiceId, (int)destination, out value);

        /// <summary>
        /// A stream of a global parameter: the parameter itself moving (D6). It does what
        /// <see cref="SetParameter"/> does (clamp, write the patch, raise
        /// <see cref="ParameterChanged"/>) and sends a ramp over the time since its last send.
        /// </summary>
        public void StreamParameter(SubtractiveParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            long frame = StreamFrame;
            if (frame < 0)
            {
                SetParameterAt(parameter, value, -1);
                return;
            }
            float v = Target(parameter, value);
            int ramp = Streams.GlobalStream(parameter, frame, StreamSampleRate);
            Send(SynthEvent.Ramp(frame, parameter, WithContribution(p, v), ramp));
            Changed(parameter, v);
        }

        /// <summary>Sets a parameter at an engine frame with a ramp of its own, in frames (0: at once), instead of its smoothing time.</summary>
        public void SetParameterAt(SubtractiveParam parameter, float value, long engineFrame, int rampFrames)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            float v = Target(parameter, value);
            if (HasInstance) Send(SynthEvent.Ramp(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, WithContribution(p, v), math.max(0, rampFrames)));
            Changed(parameter, v);
        }

        /// <summary>The clamped value becomes the target, and the patch's for a persisted parameter.</summary>
        float Target(SubtractiveParam parameter, float value)
        {
            EnsureTargets();
            return _targets.Set(initialPatch, (int)parameter, value);
        }

        public void SetParameter(SubtractiveParam parameter, float value) => SetParameterAt(parameter, value, -1);

        /// <summary>
        /// Sets a parameter's target (clamped) at an engine frame; a negative frame means now plus
        /// the latency. A persisted parameter is also written to <see cref="initialPatch"/>.
        /// Raises <see cref="ParameterChanged"/> once.
        /// </summary>
        public void SetParameterAt(SubtractiveParam parameter, float value, long engineFrame)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            float v = Target(parameter, value);
            if (HasInstance) Send(SynthEvent.SetParameter(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, WithContribution(p, v)));
            Changed(parameter, v);
        }

        public float GetParameterTarget(SubtractiveParam parameter)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return -1f;
            EnsureTargets();
            if (_targets.Persists(p) && !HasInstance) SyncPersistedTargets();
            return _targets[p];
        }

        /// <summary>
        /// A parameter set by a thread producer: the target (clamped) and, for a persisted
        /// parameter, the patch take the value, and <see cref="ParameterChanged"/> is raised.
        /// </summary>
        public void NotifyParameterSet(SubtractiveParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            float v = Target(parameter, value);
            ContributeAgain(p);
            Changed(parameter, v);
        }
    }
}
