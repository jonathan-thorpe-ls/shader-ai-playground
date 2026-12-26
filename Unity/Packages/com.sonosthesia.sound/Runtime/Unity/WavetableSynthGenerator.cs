// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.9, M10), on the pattern of SubtractiveSynthGenerator.cs.

using System;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.IntegerTime;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// An instance's bank of table descriptors (phase 5 plan §5.2), in native memory that the
    /// engine reads through a pointer. Slot i holds table i of the generator's
    /// <see cref="WavetableSet"/>, written whole when the table is first chosen and never
    /// rewritten while the bank lives. Reference counted: the generator and the instance's control
    /// part each hold one; the generator releases the tables' memory once the instance has let go.
    /// </summary>
    public unsafe struct WavetableBank
    {
        public WavetableDescriptor* slots;
        int _references;

        public int References => Volatile.Read(ref _references);

        public static WavetableBank* Create()
        {
            var bank = (WavetableBank*)UnsafeUtility.Malloc(sizeof(WavetableBank), 16, Allocator.Persistent);
            long bytes = (long)sizeof(WavetableDescriptor) * WavetableParameters.TableSlots;
            bank->slots = (WavetableDescriptor*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(bank->slots, bytes);
            bank->_references = 1;
            return bank;
        }

        public static void AddRef(WavetableBank* bank) => Interlocked.Increment(ref bank->_references);

        /// <summary>Drops a reference; the last one frees the bank (not the tables, which the generator releases).</summary>
        public static void Release(WavetableBank* bank)
        {
            if (bank == null || Interlocked.Decrement(ref bank->_references) > 0) return;
            UnsafeUtility.Free(bank->slots, Allocator.Persistent);
            UnsafeUtility.Free(bank, Allocator.Persistent);
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct WavetableSynthRealtime : GeneratorInstance.IRealtime
    {
        public const int ScratchFrames = SynthRealtimeCore.ScratchFrames;

        internal WavetableSynth* synth;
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

    public unsafe struct WavetableSynthControl : GeneratorInstance.IControl<WavetableSynthRealtime>
    {
        internal fixed float initial[WavetableParameters.Count];
        internal uint seed;
        internal bool poison;
        internal SynthControlCore core;
        /// <summary>The instance's bank (one reference is this control's).</summary>
        internal WavetableBank* bank;

        WavetableSynth* _synth;

        public void Configure(ControlContext context, ref WavetableSynthRealtime realtime, in AudioFormat format,
            out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            if (core.BeginConfigure(format, _synth != null))
            {
                WavetableSynth.Destroy(_synth);
                _synth = WavetableSynth.Create(format.sampleRate, seed);
                // Always on in the generator, as the other instruments' (phase 3 plan D7).
                _synth->limiterOn = true;
                _synth->SetBank(bank != null ? bank->slots : null);
                for (int p = 0; p < WavetableParameters.Count; p++) _synth->Initialise((WavetableParam)p, initial[p]);
                if (poison) _synth->PoisonForTest();
                poison = false;
            }
            core.EndConfigure(format, ref realtime.core);
            realtime.synth = _synth;
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Stereo, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe) => core.Update(context, pipe);

        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => core.OnMessage(context, pipe, message);

        public void Dispose(ControlContext context, ref WavetableSynthRealtime realtime)
        {
            realtime.synth = null;
            core.Dispose(ref realtime.core);
            WavetableSynth.Destroy(_synth);
            _synth = null;
            WavetableBank.Release(bank);
            bank = null;
        }
    }

    /// <summary>
    /// The wavetable synthesizer on an <see cref="AudioSource"/> (phase 5 plan §5.9, M10): the
    /// third generator, a note instrument as the subtractive synth is, so every input that takes a
    /// <see cref="NoteSynthGeneratorBase"/> plays it. <see cref="initialPatch"/> holds the values an
    /// instance starts with; the setters and <see cref="ApplyPatch"/> write it. <see cref="tables"/>
    /// lists the tables its oscillators may choose: <c>Osc1Table</c> to <c>Osc3Table</c> are indices
    /// into it, at most <see cref="WavetableParameters.TableSlots"/>. A table is copied to native
    /// memory (<see cref="WavetableStore"/>) and written into the instance's bank when first chosen,
    /// before the parameter that chooses it is sent; its memory is released once every instance
    /// that was given it has been disposed. The limiter is always on.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Wavetable Synth Generator")]
    public sealed class WavetableSynthGenerator : NoteSynthGeneratorBase
    {
        [Tooltip("The tables the oscillators may choose, by index (Osc1Table to Osc3Table). At most sixteen.")]
        public WavetableSet tables;
        [Tooltip("Parameter values the synthesizer starts with. SetParameter and ApplyPatch write it.")]
        public SynthPatch initialPatch = SynthPatch.CreateWavetableDefault();

        readonly ParameterTargets _targets = new ParameterTargets(WavetableParameters.Table);

        /// <summary>A bank and the tables written into it.</summary>
        sealed unsafe class BankHold
        {
            public WavetableBank* bank;
            public readonly WavetableAsset[] assets = new WavetableAsset[WavetableParameters.TableSlots];
        }

        BankHold _current;
        readonly List<BankHold> _retired = new List<BankHold>();
        bool _warnedSlots;

        /// <summary>A parameter's target changed: parameter, new target (clamped).</summary>
        public event Action<WavetableParam, float> ParameterChanged;

        /// <summary>Parameter values the current instance was created with.</summary>
        public IReadOnlyList<float> InitialValues => _targets.Initial;

        /// <summary>For tests of the safety stage: the next instance starts with a non-finite gain, which the safety stage must reset.</summary>
        public bool PoisonNextInstance { get; set; }

        /// <summary>Banks of disposed or live instances still held (tests: the tables' memory is released once an instance lets go).</summary>
        public int BanksHeld => _retired.Count + (_current != null ? 1 : 0);

        public override string PatchInstrument => SynthPatch.WavetableInstrument;
        public override string UserPatchFolderName => "WavetablePatches";
        public override SynthPatch CurrentPatch => initialPatch;
        public override SynthPatch CreateDefaultPatch() => SynthPatch.CreateWavetableDefault();

        // What the note base needs.

        public override int SharedParameterCount => WavetableParameters.Count;
        public override bool TryGetSharedParameter(int parameter, out ParamInfo info)
        {
            bool known = (uint)parameter < WavetableParameters.Count;
            info = known ? WavetableParameters.Table[parameter] : default;
            return known;
        }
        public override float GetRest(int parameter) => GetParameterTarget((WavetableParam)parameter);
        /// <summary>The bend's amount is a part of the patch's range, which is also as far as it goes.</summary>
        public override bool TryGetSharedBend(out int parameter, out float perSemitone)
        {
            parameter = (int)WavetableParam.PitchBend;
            float range = GetParameterTarget(WavetableParam.BendRange);
            perSemitone = range > 0f ? 1f / range : 0f;
            return range > 0f;
        }
        public override int MacroCount => WavetableParameters.Macros;
        public override int MacroParameter(int macro) => (uint)macro < WavetableParameters.Macros ? (int)WavetableParam.Macro1 + macro : -1;

        public override int VoiceDestinationCount => WavetableParameters.DestinationCount - 1;
        public override void VoiceOffsetLimits(int destination, out float min, out float max) =>
            WavetableModulation.OffsetLimits((WavetableDestination)destination, out min, out max);
        public override float ClampVoiceValue(int destination, float value) =>
            WavetableModulation.ClampAbsolute((WavetableDestination)destination, value);
        public override ParamTable ParameterTable => WavetableParameters.Table;
        public override int SlotCount => WavetableSynth.SlotCount;

        /// <summary>The release of envelope 4 (the amplitude): the times of its points, an upper bound.</summary>
        protected override float ReleaseSeconds
        {
            get
            {
                float sum = 0f;
                int points = (int)_targets[(int)WavetableParam.Env4Points];
                int stride = WavetableParam.Env4Point2Time - WavetableParam.Env4Point1Time;
                for (int k = 0; k < points && k < 8; k++) sum += _targets[(int)WavetableParam.Env4Point1Time + k * stride];
                return sum;
            }
        }

        public override int VoiceDestination(ModDestination destination)
        {
            switch (destination)
            {
                case ModDestination.Pitch: return (int)WavetableDestination.Pitch;
                case ModDestination.Osc2Pitch: return (int)WavetableDestination.Osc2Pitch;
                case ModDestination.Osc1Level: return (int)WavetableDestination.Osc1Level;
                case ModDestination.Osc2Level: return (int)WavetableDestination.Osc2Level;
                case ModDestination.NoiseLevel: return (int)WavetableDestination.NoiseLevel;
                case ModDestination.Cutoff: return (int)WavetableDestination.Cutoff;
                case ModDestination.Resonance: return (int)WavetableDestination.Filter1Resonance;
                case ModDestination.Level: return (int)WavetableDestination.Level;
                case ModDestination.Pan: return (int)WavetableDestination.Pan;
                // The amplitude envelope's stage factors are envelope 4's (sound phase 6); the filter envelope has no single equivalent.
                case ModDestination.AmpAttack: return (int)WavetableDestination.Env4Attack;
                case ModDestination.AmpDecay: return (int)WavetableDestination.Env4Decay;
                case ModDestination.AmpRelease: return (int)WavetableDestination.Env4Release;
                case ModDestination.AmpPeak: return (int)WavetableDestination.Env4Peak;
                default: return 0;
            }
        }

        /// <summary>
        /// Bend: <c>PitchBend</c>, the amount itself (the patch's <c>BendRange</c> gives the
        /// semitones; the input's range is not used). Wheel, gain: <c>ModWheel</c>,
        /// <c>MasterGainDb</c>. Brightness: <c>Filter1Cutoff</c>.
        /// </summary>
        public override bool MapPerformance(PerformanceControl control, float value, float bendRangeSemitones, out int parameter, out float target)
        {
            WavetableParam p;
            switch (control)
            {
                case PerformanceControl.Bend: p = WavetableParam.PitchBend; break;
                case PerformanceControl.ModWheel: p = WavetableParam.ModWheel; break;
                case PerformanceControl.GainDb: p = WavetableParam.MasterGainDb; break;
                case PerformanceControl.Brightness: p = WavetableParam.Filter1Cutoff; break;
                default:
                    parameter = -1;
                    target = 0f;
                    return false;
            }
            parameter = (int)p;
            target = WavetableParameters.Spec(p).Clamp(value);
            return true;
        }

        public override float GetPerformance(PerformanceControl control, float bendRangeSemitones)
        {
            switch (control)
            {
                case PerformanceControl.Bend: return GetParameterTarget(WavetableParam.PitchBend);
                case PerformanceControl.ModWheel: return GetParameterTarget(WavetableParam.ModWheel);
                case PerformanceControl.GainDb: return GetParameterTarget(WavetableParam.MasterGainDb);
                case PerformanceControl.Brightness: return GetParameterTarget(WavetableParam.Filter1Cutoff);
                default: return 0f;
            }
        }

        public override void SetParameterIndex(int parameter, float value) => SetParameter((WavetableParam)parameter, value);

        public override void SetParameterIndexAt(int parameter, float value, long engineFrame) =>
            SetParameterAt((WavetableParam)parameter, value, engineFrame);

        public override void NotifyParameterIndexSet(int parameter, float value) => NotifyParameterSet((WavetableParam)parameter, value);

        void Changed(WavetableParam parameter, float v)
        {
            ParameterChanged?.Invoke(parameter, v);
            if (_targets.Persists((int)parameter)) RaiseStoredParameterChanged();
            switch (parameter)
            {
                case WavetableParam.PitchBend: RaisePerformanceChanged(PerformanceControl.Bend); break;
                case WavetableParam.ModWheel: RaisePerformanceChanged(PerformanceControl.ModWheel); break;
                case WavetableParam.MasterGainDb: RaisePerformanceChanged(PerformanceControl.GainDb); break;
                case WavetableParam.Filter1Cutoff: RaisePerformanceChanged(PerformanceControl.Brightness); break;
            }
        }

        void EnsureTargets()
        {
            if (_targets.TryBegin()) SyncPersistedTargets();
        }

        /// <summary>Persisted parameters' targets take the initial patch's values, which a script may have written directly.</summary>
        void SyncPersistedTargets()
        {
            if (initialPatch == null || !initialPatch.IsWavetable) initialPatch = SynthPatch.CreateWavetableDefault();
            _targets.Load(initialPatch.ResolveWavetable(tables, out _, out _));
        }

        // Tables and banks.

        /// <summary>
        /// Makes sure the current bank holds table <paramref name="index"/> of <see cref="tables"/>:
        /// acquired from the store and written into its slot, before an event names the slot. False
        /// (with one warning) when there is no such table.
        /// </summary>
        unsafe bool EnsureTable(int index)
        {
            if (_current == null) return false;
            if (index < 0 || index >= WavetableParameters.TableSlots || tables == null || index >= tables.Count)
            {
                if (!_warnedSlots && tables != null)
                {
                    Debug.LogWarning($"{name}: no table {index} in the set \"{tables.name}\" (at most {WavetableParameters.TableSlots}); the oscillator reads nothing.", this);
                    _warnedSlots = true;
                }
                return false;
            }
            if (_current.assets[index] != null) return true;
            WavetableAsset asset = tables.tables[index];
            if (!WavetableStore.Acquire(asset, out WavetableDescriptor d)) return false;
            _current.bank->slots[index] = d;
            _current.assets[index] = asset;
            return true;
        }

        void EnsureChosenTables()
        {
            for (int j = 0; j < 3; j++)
                EnsureTable((int)_targets[(int)WavetableParameters.Osc(j, WavetableParam.Osc1Table)]);
        }

        static bool IsTableParameter(WavetableParam p) =>
            p == WavetableParam.Osc1Table || p == WavetableParameters.Osc(1, WavetableParam.Osc1Table) || p == WavetableParameters.Osc(2, WavetableParam.Osc1Table);

        /// <summary>Releases the tables of banks whose instance has let go (only the generator's reference is left).</summary>
        unsafe void SweepBanks()
        {
            for (int i = _retired.Count - 1; i >= 0; i--)
            {
                BankHold h = _retired[i];
                if (h.bank->References > 1) continue;
                foreach (WavetableAsset a in h.assets)
                    if (a != null) WavetableStore.Release(a);
                WavetableBank.Release(h.bank);
                _retired.RemoveAt(i);
            }
        }

        protected override unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core)
        {
            EnsureTargets();
            SyncPersistedTargets();
            if (_current != null) _retired.Add(_current);
            _current = new BankHold { bank = WavetableBank.Create() };
            EnsureChosenTables();
            var control = new WavetableSynthControl { seed = seed, core = core, poison = PoisonNextInstance };
            PoisonNextInstance = false;
            WavetableBank.AddRef(_current.bank);
            control.bank = _current.bank;
            _targets.BeginInstance(control.initial);
            ContributeTo(control.initial);
            _targets.RememberInitial(control.initial);
            BeginNoteInstance();
            return context.AllocateGenerator(new WavetableSynthRealtime(), control, nestedFormat, creationParameters);
        }

        protected override void Update()
        {
            base.Update();
            if (_retired.Count > 0) SweepBanks();
            if (WavetableStore.PendingBanks > 0) WavetableStore.Settle();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (_retired.Count > 0) SweepBanks();
        }

        /// <summary>
        /// The current bank is retired too; the tables of every bank whose instance has let go are
        /// released. A bank an instance still holds is handed to the store
        /// (<see cref="WavetableStore.ReleaseWhenFree"/>), which releases it once the instance lets go.
        /// </summary>
        protected override unsafe void OnDestroy()
        {
            if (_current != null)
            {
                _retired.Add(_current);
                _current = null;
            }
            SweepBanks();
            // A bank an instance still holds goes to the store, which releases it once the instance lets go.
            foreach (BankHold h in _retired) WavetableStore.ReleaseWhenFree(h.bank, h.assets);
            _retired.Clear();
            base.OnDestroy();
        }

        void OnValidate()
        {
            if (!_targets.Ready)
            {
                EnsureTargets();
                return;
            }
            if (initialPatch == null || !initialPatch.IsWavetable) return;
            RaiseNamesChanged();
            float[] values = initialPatch.ResolveWavetable(tables, out _, out _);
            for (int p = 0; p < values.Length; p++)
                if (_targets.Differs(p, values)) SetParameter((WavetableParam)p, values[p]);
        }

        /// <summary>Every persisted parameter to the patch's value (its default where the patch has none). Another instrument's patch is refused with a warning: false.</summary>
        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!AcceptsPatch(patch)) return false;
            float[] values = Resolve(patch);
            string patchName = patch.name;
            EnsureTargets();
            // The texts and tags first, so the table names follow the values set below.
            initialPatch.texts = patch.texts != null ? new List<PatchText>(patch.texts) : new List<PatchText>();
            initialPatch.tags = patch.tags != null ? new List<string>(patch.tags) : new List<string>();
            RaiseNamesChanged();
            for (int p = 0; p < WavetableParameters.Count; p++)
                if (_targets.Persists(p)) SetParameter((WavetableParam)p, values[p]);
            initialPatch.name = patchName;
            return true;
        }

        /// <summary>A patch's values with its table names resolved against <see cref="tables"/>; an unknown name gives the first table and one warning.</summary>
        float[] Resolve(SynthPatch patch)
        {
            float[] values = patch.ResolveWavetable(tables, out _, out string unknownTable);
            if (unknownTable != null)
                Debug.LogWarning($"{name}: patch \"{patch.name}\" names the table \"{unknownTable}\", which the set \"{(tables != null ? tables.name : "none")}\" does not hold; the first table is used.", this);
            return values;
        }

        /// <summary>A patch of the current targets of every persisted parameter, with the chosen tables' names, the macros' names and the tags of the current patch.</summary>
        public override SynthPatch CapturePatch(string patchName)
        {
            EnsureTargets();
            SynthPatch patch = _targets.Capture(patchName, PatchInstrument);
            for (int j = 0; j < WavetableParameters.Oscillators; j++)
            {
                WavetableParam t = WavetableParameters.Osc(j, WavetableParam.Osc1Table);
                patch.SetText(WavetableParameters.Table[(int)t].id, TableName((int)_targets[(int)t]));
            }
            for (int m = 0; m < WavetableParameters.Macros; m++) patch.SetText(SynthPatch.MacroNameId(m), initialPatch.MacroName(m));
            if (initialPatch.tags != null) patch.tags.AddRange(initialPatch.tags);
            return patch;
        }

        /// <summary>Macro <paramref name="macro"/>'s (0-based) name in the current patch, or null.</summary>
        public override string GetMacroName(int macro) => initialPatch != null ? initialPatch.MacroName(macro) : null;

        /// <summary>Names macro <paramref name="macro"/> (0-based) in the current patch; null or empty removes the name.</summary>
        public void SetMacroName(int macro, string macroName)
        {
            if (macro < 0 || macro >= WavetableParameters.Macros || initialPatch == null) return;
            if (initialPatch.MacroName(macro) == (string.IsNullOrEmpty(macroName) ? null : macroName)) return;
            initialPatch.SetText(SynthPatch.MacroNameId(macro), macroName);
            RaiseNamesChanged();
            RaiseStoredParameterChanged();
        }

        /// <summary>The name of table <paramref name="index"/> of <see cref="tables"/>, or null.</summary>
        string TableName(int index) =>
            tables != null && index >= 0 && index < tables.Count && tables.tables[index] != null ? tables.tables[index].tableName : null;

        // Parameters.

        public void SetParameter(WavetableParam parameter, float value) => SetParameterAt(parameter, value, -1);

        /// <summary>
        /// Sets a parameter's target (clamped) at an engine frame (negative: now plus the latency),
        /// over its smoothing time. A table choice writes the table into the bank first. A persisted
        /// parameter is also written to <see cref="initialPatch"/>.
        /// </summary>
        public void SetParameterAt(WavetableParam parameter, float value, long engineFrame)
        {
            int p = (int)parameter;
            if (p < 0 || p >= WavetableParameters.Count) return;
            float v = Target(parameter, value);
            if (IsTableParameter(parameter)) EnsureTable((int)v);
            if (HasInstance) Send(WavetableEvents.Set(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, WithContribution(p, v)));
            Changed(parameter, v);
        }

        /// <summary>Sets a parameter at an engine frame with a ramp of its own, in frames (0: at once), instead of its smoothing time.</summary>
        public void SetParameterAt(WavetableParam parameter, float value, long engineFrame, int rampFrames)
        {
            int p = (int)parameter;
            if (p < 0 || p >= WavetableParameters.Count) return;
            float v = Target(parameter, value);
            if (IsTableParameter(parameter)) EnsureTable((int)v);
            if (HasInstance) Send(WavetableEvents.Ramp(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, WithContribution(p, v), math.max(0, rampFrames)));
            Changed(parameter, v);
        }

        /// <summary>A stream of a global parameter (phase 4 plan §5.3, D6): a ramp over the time since its last send.</summary>
        public void StreamParameter(WavetableParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= WavetableParameters.Count) return;
            long frame = StreamFrame;
            if (frame < 0)
            {
                SetParameterAt(parameter, value, -1);
                return;
            }
            float v = Target(parameter, value);
            if (IsTableParameter(parameter)) EnsureTable((int)v);
            int ramp = Streams.GlobalStream(p, frame, StreamSampleRate);
            Send(WavetableEvents.Ramp(frame, parameter, WithContribution(p, v), ramp));
            Changed(parameter, v);
        }

        float Target(WavetableParam parameter, float value)
        {
            EnsureTargets();
            float v = _targets.Set(initialPatch, (int)parameter, value);
            // A table chosen by index renames it in the patch, which would otherwise choose the old name again (M11).
            // With no set the name is kept: there is nothing to resolve it against.
            if (IsTableParameter(parameter) && tables != null) initialPatch.SetText(WavetableParameters.Table[(int)parameter].id, TableName((int)v));
            return v;
        }

        public float GetParameterTarget(WavetableParam parameter)
        {
            int p = (int)parameter;
            if (p < 0 || p >= WavetableParameters.Count) return -1f;
            EnsureTargets();
            if (_targets.Persists(p) && !HasInstance) SyncPersistedTargets();
            return _targets[p];
        }

        /// <summary>A parameter set by a thread producer: target, patch and <see cref="ParameterChanged"/>, nothing sent.</summary>
        public void NotifyParameterSet(WavetableParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= WavetableParameters.Count) return;
            Target(parameter, value);
            ContributeAgain(p);
            Changed(parameter, _targets[p]);
        }

        // Per-voice offsets by the wavetable voice's destinations (phase 5 plan §5.7).

        public void SetVoiceParameter(int voiceId, WavetableDestination destination, float value) =>
            SetVoiceParameter(voiceId, (int)destination, value);

        public void SetVoiceParameterAt(int voiceId, WavetableDestination destination, float value, long engineFrame, int rampFrames) =>
            SetVoiceParameterAt(voiceId, (int)destination, value, engineFrame, rampFrames);

        public void StreamVoiceParameter(int voiceId, WavetableDestination destination, float value) =>
            StreamVoiceParameter(voiceId, (int)destination, value);

        public bool TryGetVoiceOffset(int voiceId, WavetableDestination destination, out float value) =>
            TryGetVoiceOffset(voiceId, (int)destination, out value);

        // Sound phase 6 (M5 to M7): a note's shape, its absolute values and predicted streams, by the wavetable voice's destinations.

        /// <summary>An offset of a note's shape or release on one of the wavetable voice's destinations (sound phase 6, D5).</summary>
        public static VoiceOffset Offset(WavetableDestination destination, float value) => new VoiceOffset((int)destination, value);

        /// <summary>An offset on a stage factor of envelope <paramref name="envelope"/> (0-based; 3 is the amplitude's).</summary>
        public static VoiceOffset Offset(int envelope, StageFactor factor, float value) =>
            new VoiceOffset((int)WavetableParameters.StageDestination(envelope, factor), value);

        public void StreamVoiceParameter(int voiceId, WavetableDestination destination, float value, StreamMode mode) =>
            StreamVoiceParameter(voiceId, (int)destination, value, mode);

        public void SetVoiceValue(int voiceId, WavetableDestination destination, float value) =>
            SetVoiceValue(voiceId, (int)destination, value);

        public void SetVoiceValueAt(int voiceId, WavetableDestination destination, float value, long engineFrame, int rampFrames) =>
            SetVoiceValueAt(voiceId, (int)destination, value, engineFrame, rampFrames);

        public void ClearVoiceValue(int voiceId, WavetableDestination destination) => ClearVoiceValue(voiceId, (int)destination);

        public void ClearVoiceValueAt(int voiceId, WavetableDestination destination, long engineFrame) =>
            ClearVoiceValueAt(voiceId, (int)destination, engineFrame);

        public bool TryGetVoiceValue(int voiceId, WavetableDestination destination, out float value) =>
            TryGetVoiceValue(voiceId, (int)destination, out value);
    }
}
