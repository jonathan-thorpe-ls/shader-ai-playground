// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.5, M13), on the pattern of WavetableSynthGenerator.cs and EffectHostBase.cs.

using System;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Sound.Dsp;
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
    unsafe struct SemiModularRealtime : GeneratorInstance.IRealtime
    {
        internal SemiModularSynth* synth;
        internal SemiModularBank* bank;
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
                int n = math.min(SynthRealtimeCore.ScratchFrames, frames - done);
                synth->Render(core.scratch, core.scratchRight, n);
                core.Output(ref buffer, done, n, ref peakLeft, ref peakRight, ref nonFinite);
                done += n;
            }
            if (nonFinite)
            {
                synth->Reset();
                core.resets++;
            }
            Volatile.Write(ref bank->taken, synth->ShapesTaken);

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

    unsafe struct SemiModularControl : GeneratorInstance.IControl<SemiModularRealtime>
    {
        internal fixed float initial[SemiModularParameters.Count];
        internal uint seed;
        internal bool poison;
        internal SynthControlCore core;
        /// <summary>The instance's bank (one reference is this control's).</summary>
        internal SemiModularBank* bank;

        SemiModularSynth* _synth;

        public void Configure(ControlContext context, ref SemiModularRealtime realtime, in AudioFormat format,
            out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            if (core.BeginConfigure(format, _synth != null))
            {
                SemiModularSynth.Destroy(_synth);
                _synth = SemiModularSynth.Create(format.sampleRate, seed);
                _synth->limiterOn = true;
                _synth->SetBank(bank->tables, ModuleCatalogue.TableSlots);
                _synth->SetSamples(bank->samples, ModuleCatalogue.TableSlots);
                _synth->SetShapeBank(bank->shapes, SemiModularBank.ShapeCells);
                // In their order: a slot's module comes before its cells.
                for (int p = 0; p < SemiModularParameters.Count; p++) _synth->Initialise(p, initial[p]);
                for (int k = 0; k < SemiModularParameters.Envelopes; k++) _synth->InitialiseShape(k, bank->shapes[SemiModularBank.ShapeCells + k]);
                if (poison) _synth->PoisonForTest();
                poison = false;
            }
            core.EndConfigure(format, ref realtime.core);
            realtime.synth = _synth;
            realtime.bank = bank;
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Stereo, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe) => core.Update(context, pipe);

        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => core.OnMessage(context, pipe, message);

        public void Dispose(ControlContext context, ref SemiModularRealtime realtime)
        {
            realtime.synth = null;
            realtime.bank = null;
            core.Dispose(ref realtime.core);
            SemiModularSynth.Destroy(_synth);
            _synth = null;
            SemiModularBank.Release(bank);
            bank = null;
        }
    }

    /// <summary>
    /// The semi-modular instrument on an <see cref="AudioSource"/> (phase 8 plan §5.5): three
    /// channels, each a source and two inserts, that can move one another; two slots on their sum and
    /// three on the sum of the notes; eight envelopes of up to 64 points; and twenty-four routes. It is
    /// a note instrument as the others are, so every input that takes a
    /// <see cref="NoteSynthGeneratorBase"/> plays it.
    /// <para>
    /// A parameter's number never changes, but what a slot's cells are does, with the slot's module:
    /// <see cref="ParameterTable"/> is made again then, and <see cref="ModuleChanged"/> raised.
    /// <see cref="initialPatch"/> holds what an instance starts with; everything that sets a value writes
    /// it. Main thread only.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Semi-Modular Synth Generator")]
    public sealed class SemiModularSynthGenerator : NoteSynthGeneratorBase
    {
        [Tooltip("The tables the sources and table shapers may choose. At most sixteen.")]
        public WavetableSet tables;
        [Tooltip("The samples the Sample and Grains sources may choose. At most sixteen.")]
        public SampleSet samples;
        [Tooltip("Modules, values and envelopes the instrument starts with. SetModule, SetParameter, SetEnvelope and ApplyPatch write it.")]
        public SynthPatch initialPatch = CreateDefault();

        const int Slots = SemiModularParameters.Slots, PerSlot = SemiModularParameters.PerSlot;
        /// <summary>Frames without the audio thread taking a shape, after which the events are taken for lost.</summary>
        const int LostAfterUpdates = 120;

        [NonSerialized] float[] _targets;
        [NonSerialized] EnvelopeShape[] _envelopes;
        [NonSerialized] ParamTable _table;
        [NonSerialized] ModuleType[] _modules;
        [NonSerialized] SemiModularBankHold _current;
        /// <summary>Envelopes that wait for a free cell, a bit each, and for how many updates.</summary>
        [NonSerialized] int _waiting, _waited;
        [NonSerialized] bool _warnedName;
        /// <summary>The parameter of the first cutoff in the instrument, which the brightness control moves; -1 for none. Read by other threads.</summary>
        [NonSerialized] volatile int _brightness = -1;

        /// <summary>A parameter (its number in <see cref="SemiModularParameters"/>) was set to a value, clamped.</summary>
        public event Action<int, float> ParameterChanged;
        /// <summary>A slot was given another module: <see cref="ParameterTable"/> is another, and the slot's values that module's defaults.</summary>
        public event Action<int> ModuleChanged;
        /// <summary>An envelope (from 0) was given another shape.</summary>
        public event Action<int> EnvelopeChanged;

        /// <summary>For tests of the safety stage: the next instance starts with a non-finite gain, which the safety stage must reset.</summary>
        public bool PoisonNextInstance { get; set; }

        /// <summary>Banks of tables, samples and shapes, of any of these instruments, whose instance has yet to let go (tests).</summary>
        public static int RetiredBanks => SemiModularBankHold.RetiredCount;

        static SynthPatch CreateDefault() => new SynthPatch { instrument = SynthPatch.SemiModularInstrument };

        public override string PatchInstrument => SynthPatch.SemiModularInstrument;
        public override string UserPatchFolderName => "SemiModularPatches";
        public override SynthPatch CurrentPatch => initialPatch;
        public override SynthPatch CreateDefaultPatch() => CreateDefault();

        // ------------------------------------------------------------------ what is set now

        float[] Targets
        {
            get
            {
                Ensure();
                return _targets;
            }
        }

        void Ensure()
        {
            if (_targets == null) Load(initialPatch);
        }

        /// <summary>Everything from the patch, nothing sent.</summary>
        void Load(SynthPatch patch)
        {
            if (patch == null || !patch.IsSemiModular) patch = initialPatch = CreateDefault();
            _targets = SemiModularPatches.Resolve(patch, tables, samples, out _table, out _, out string missing);
            Warn(patch, missing);
            _envelopes = SemiModularPatches.ResolveEnvelopes(patch);
            TakeModules();
        }

        void Warn(SynthPatch patch, string missing)
        {
            if (missing == null || _warnedName) return;
            _warnedName = true;
            Debug.LogWarning($"{name}: patch \"{patch.name}\" names \"{missing}\", which neither the tables nor the samples given here hold; the first is used.", this);
        }

        void TakeModules()
        {
            _modules = SemiModularPatches.ModulesIn(_targets);
            int brightness = -1;
            for (int s = SemiModularParameters.FirstInsert; s < Slots && brightness < 0; s++)
                if (_modules[s] == ModuleType.Filter || _modules[s] == ModuleType.Ladder || _modules[s] == ModuleType.Drive || _modules[s] == ModuleType.LoopFilter)
                    brightness = SemiModularParameters.Cell(s, 0);
            _brightness = brightness;
        }

        public override ParamTable ParameterTable
        {
            get
            {
                Ensure();
                return _table;
            }
        }

        /// <summary>The module in a slot (<see cref="SemiModularPatches.SlotName"/> has their names).</summary>
        public ModuleType ModuleIn(int slot)
        {
            if ((uint)slot >= Slots) throw new ArgumentOutOfRangeException(nameof(slot));
            Ensure();
            return _modules[slot];
        }

        public float GetParameterTarget(int parameter) => (uint)parameter < SemiModularParameters.Count ? Targets[parameter] : -1f;

        /// <summary>The shape of envelope <paramref name="envelope"/> (from 0; the first three are the levels of A, B and C).</summary>
        public EnvelopeShape GetEnvelope(int envelope)
        {
            if ((uint)envelope >= SemiModularParameters.Envelopes) throw new ArgumentOutOfRangeException(nameof(envelope));
            Ensure();
            return _envelopes[envelope];
        }

        // ------------------------------------------------------------------ what the note base needs

        public override int SharedParameterCount => SemiModularParameters.Count;
        /// <summary>A cell is what the module in its slot says it is; none has a name in an empty slot.</summary>
        public override bool TryGetSharedParameter(int parameter, out ParamInfo info)
        {
            bool known = (uint)parameter < SemiModularParameters.Count;
            info = known ? ParameterTable[parameter] : default;
            return known;
        }
        public override float GetRest(int parameter) => GetParameterTarget(parameter);
        /// <summary>The bend's amount is a part of the patch's range, which is also as far as it goes.</summary>
        public override bool TryGetSharedBend(out int parameter, out float perSemitone)
        {
            parameter = SemiModularParameters.PitchBend;
            float range = GetParameterTarget(SemiModularParameters.BendRange);
            perSemitone = range > 0f ? 1f / range : 0f;
            return range > 0f;
        }
        public override int MacroCount => SemiModularParameters.Macros;
        public override int MacroParameter(int macro) => (uint)macro < SemiModularParameters.Macros ? SemiModularParameters.Macro1 + macro : -1;

        public override int VoiceDestinationCount => SemiModularParameters.VoiceDestinations - 1;
        public override int SlotCount => EngineLimits.SlotCount;

        DestinationSpec DestinationNow(int destination)
        {
            Ensure();
            return SemiModularParameters.Destination(destination, SemiModularParameters.CellOf(destination, out int slot, out _) ? _modules[slot] : ModuleType.Off);
        }

        public override void VoiceOffsetLimits(int destination, out float min, out float max)
        {
            max = DestinationNow(destination).limit;
            min = -max;
        }

        public override float ClampVoiceValue(int destination, float value)
        {
            DestinationSpec d = DestinationNow(destination);
            return math.clamp(value, d.min, d.max);
        }

        /// <summary>The longest of the channels' envelopes, every point counted: an upper bound.</summary>
        protected override unsafe float ReleaseSeconds
        {
            get
            {
                Ensure();
                float longest = 0f;
                for (int c = 0; c < SemiModularParameters.Channels; c++)
                {
                    if (_modules[c] == ModuleType.Off) continue;
                    ref EnvelopeShape shape = ref _envelopes[c];
                    float sum = 0f;
                    for (int i = 0; i < shape.count; i++) sum += shape.time[i];
                    longest = math.max(longest, shape.beats ? sum * 60f / _targets[SemiModularParameters.Tempo] : sum);
                }
                return longest;
            }
        }

        /// <summary>
        /// Oscillators 1 and 2 are channels A and B, noise is C, cutoff and resonance are the first
        /// two cells of the instrument's first filter, and the pan is A's. The amplitude's stage factors
        /// are the note's, on every envelope.
        /// </summary>
        public override int VoiceDestination(ModDestination destination)
        {
            Ensure();
            int filter = _brightness >= 0 ? SemiModularParameters.SlotOf(_brightness) : -1;
            bool own = filter >= 0 && filter < SemiModularParameters.VoiceSlots;
            switch (destination)
            {
                case ModDestination.Pitch: return (int)SemiModularDestination.Pitch;
                case ModDestination.Osc2Pitch: return (int)SemiModularDestination.PitchB;
                case ModDestination.Osc1Level: return (int)SemiModularDestination.LevelA;
                case ModDestination.Osc2Level: return (int)SemiModularDestination.LevelB;
                case ModDestination.NoiseLevel: return (int)SemiModularDestination.LevelC;
                case ModDestination.Cutoff: return own ? SemiModularParameters.DestinationOf(filter, 0) : 0;
                case ModDestination.Resonance: return own ? SemiModularParameters.DestinationOf(filter, 1) : 0;
                case ModDestination.Level: return (int)SemiModularDestination.Level;
                case ModDestination.Pan: return (int)SemiModularDestination.PanA;
                case ModDestination.AmpAttack: return (int)SemiModularDestination.Attack;
                case ModDestination.AmpDecay: return (int)SemiModularDestination.Decay;
                case ModDestination.AmpRelease: return (int)SemiModularDestination.Release;
                case ModDestination.AmpPeak: return (int)SemiModularDestination.Peak;
                default: return 0;
            }
        }

        /// <summary>
        /// Bend: <see cref="SemiModularParameters.PitchBend"/>, the amount itself (the patch gives the
        /// range). Wheel, gain: the parameters of the same names. Brightness: the cutoff of the first
        /// filter in the slots, none without one.
        /// </summary>
        public override bool MapPerformance(PerformanceControl control, float value, float bendRangeSemitones, out int parameter, out float target)
        {
            parameter = control switch
            {
                PerformanceControl.Bend => SemiModularParameters.PitchBend,
                PerformanceControl.ModWheel => SemiModularParameters.ModWheel,
                PerformanceControl.GainDb => SemiModularParameters.MasterGainDb,
                PerformanceControl.Brightness => _brightness,
                _ => -1
            };
            target = 0f;
            if (parameter < 0) return false;
            // The filters' cutoffs share a range, near enough: SetParameter clamps to the module's own.
            ParamSpec spec = SemiModularParameters.Spec(parameter, control == PerformanceControl.Brightness ? ModuleType.Filter : ModuleType.Off);
            target = spec.Clamp(value);
            return true;
        }

        public override float GetPerformance(PerformanceControl control, float bendRangeSemitones)
        {
            Ensure();
            return MapPerformance(control, 0f, bendRangeSemitones, out int parameter, out _) ? _targets[parameter] : 0f;
        }

        public override void SetParameterIndex(int parameter, float value) => SetParameter(parameter, value);
        public override void SetParameterIndexAt(int parameter, float value, long engineFrame) => SetParameterAt(parameter, value, engineFrame);

        public override void NotifyParameterIndexSet(int parameter, float value)
        {
            if ((uint)parameter >= SemiModularParameters.Count || IsModule(parameter)) return;
            float v = Store(parameter, value);
            ContributeAgain(parameter);
            Changed(parameter, v);
        }

        // ------------------------------------------------------------------ an instance

        protected override unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core)
        {
            ModuleType[] modulesBefore = _modules;
            KeepPerformance(() => Load(initialPatch));
            for (int s = 0; s < Slots && modulesBefore != null; s++)
                if (_modules[s] != modulesBefore[s]) DropCells(s);
            _current?.Retire();
            _current = new SemiModularBankHold();
            _waiting = _waited = 0;
            for (int p = 0; p < SemiModularParameters.LevelA; p++) EnsureContent(p);
            var control = new SemiModularControl { seed = seed, core = core, poison = PoisonNextInstance, bank = _current.bank };
            PoisonNextInstance = false;
            SemiModularBank.AddRef(_current.bank);
            for (int p = 0; p < SemiModularParameters.Count; p++) control.initial[p] = _targets[p];
            ContributeTo(control.initial);
            for (int k = 0; k < SemiModularParameters.Envelopes; k++) _current.bank->shapes[SemiModularBank.ShapeCells + k] = _envelopes[k];
            BeginNoteInstance();
            return context.AllocateGenerator(new SemiModularRealtime(), control, nestedFormat, creationParameters);
        }

        /// <summary>What no patch stores (the bend, the wheel) stays as it is while a patch is read again.</summary>
        void KeepPerformance(Action load)
        {
            float[] before = _targets;
            ParamTable table = _table;
            load();
            if (before == null) return;
            for (int p = SemiModularParameters.LevelA; p < before.Length; p++)
                if (!table[p].persist) _targets[p] = before[p];
        }

        protected override void Update()
        {
            base.Update();
            if (_waiting != 0) SendWaiting();
            SemiModularBankHold.Settle();
        }

        protected override void OnDestroy()
        {
            _current?.Retire();
            _current = null;
            base.OnDestroy();
        }

        /// <summary>The table or sample a cell chooses is in the bank before an event names it.</summary>
        void EnsureContent(int parameter)
        {
            if (_current == null || parameter >= SemiModularParameters.LevelA) return;
            CellContent content = SemiModularPatches.ContentOf(parameter, _modules[parameter / PerSlot]);
            if (content == CellContent.Table) _current.EnsureTable(tables, (int)_targets[parameter]);
            else if (content == CellContent.Sample) _current.EnsureSample(samples, (int)_targets[parameter]);
        }

        // ------------------------------------------------------------------ modules

        static bool IsModule(int parameter) => parameter < SemiModularParameters.LevelA && parameter % PerSlot == SemiModularParameters.Type;

        /// <summary>
        /// Puts a module in a slot, at the module's defaults; a note that sounds fades from the one to the
        /// other. What the slot has beside its module stays. Nothing changes when it is there already.
        /// </summary>
        public void SetModule(int slot, ModuleType module) => SetModuleAt(slot, module, -1);

        /// <summary>As <see cref="SetModule"/>, at an engine frame; a negative one means now plus the latency.</summary>
        public void SetModuleAt(int slot, ModuleType module, long engineFrame)
        {
            if (ModuleIn(slot) == module) return;
            if (module != ModuleType.Off && SemiModularParameters.IndexOf(SemiModularParameters.KindOf(slot), module) == 0)
                throw new ArgumentOutOfRangeException(nameof(module), module, "slot " + SemiModularPatches.SlotName(slot) + " cannot hold it");
            SemiModularPatches.SetModule(_targets, slot, module);
            TakeModules();
            _table = SemiModularPatches.Table(_modules);
            SemiModularPatches.CaptureSlot(_targets, _table, slot, tables, samples, initialPatch);
            ForgetCells(slot);
            DropCells(slot);
            RaiseNamesChanged();
            for (int k = SemiModularParameters.Cell1; k < PerSlot; k++) EnsureContent(SemiModularParameters.Of(slot, k));
            // The engine gives the slot the same defaults.
            if (HasInstance) SendValue(SemiModularParameters.Of(slot, SemiModularParameters.Type), engineFrame < 0 ? ScheduleFrame() : engineFrame);
            ModuleChanged?.Invoke(slot);
            RaiseStoredParameterChanged();
        }

        /// <summary>What notes were sent for the cells of a slot was meant for the module that is gone.</summary>
        void ForgetCells(int slot)
        {
            if (slot >= SemiModularParameters.VoiceSlots) return;
            Streams.ForgetDestinations(SemiModularParameters.DestinationOf(slot, 0), SemiModularParameters.MovableCells(SemiModularParameters.KindOf(slot)));
        }

        /// <summary>What pulled on the cells of a slot was meant for the module that is gone.</summary>
        void DropCells(int slot) => DropContributions(SemiModularParameters.Of(slot, SemiModularParameters.Cell1), PerSlot - SemiModularParameters.Cell1);

        // ------------------------------------------------------------------ parameters

        void SendValue(int parameter, long frame) => Send(SemiModularEvents.Set(frame, parameter, WithContribution(parameter, _targets[parameter])));

        float Store(int parameter, float value)
        {
            Ensure();
            ref readonly ParamInfo info = ref _table[parameter];
            float v = math.isfinite(value) ? info.spec.Clamp(value) : _targets[parameter];
            _targets[parameter] = v;
            if (!info.persist) return v;
            initialPatch.SetEntry(info.id, v);
            if (parameter < SemiModularParameters.LevelA)
            {
                SemiModularPatches.WriteName(_targets, _table, parameter, _modules[parameter / PerSlot], tables, samples, initialPatch);
                EnsureContent(parameter);
            }
            return v;
        }

        void Changed(int parameter, float value)
        {
            ParameterChanged?.Invoke(parameter, value);
            if (_table[parameter].persist) RaiseStoredParameterChanged();
            if (parameter == SemiModularParameters.PitchBend) RaisePerformanceChanged(PerformanceControl.Bend);
            else if (parameter == SemiModularParameters.ModWheel) RaisePerformanceChanged(PerformanceControl.ModWheel);
            else if (parameter == SemiModularParameters.MasterGainDb) RaisePerformanceChanged(PerformanceControl.GainDb);
            else if (parameter == _brightness) RaisePerformanceChanged(PerformanceControl.Brightness);
        }

        /// <summary>Sets a parameter by its number in <see cref="SemiModularParameters"/>, clamped; it moves there over its own smoothing time.</summary>
        public void SetParameter(int parameter, float value) => SetParameterAt(parameter, value, -1);

        /// <summary>As <see cref="SetParameter"/>, at an engine frame; a negative one means now plus the latency.</summary>
        public void SetParameterAt(int parameter, float value, long engineFrame)
        {
            if ((uint)parameter >= SemiModularParameters.Count) return;
            if (IsModule(parameter))
            {
                int slot = parameter / PerSlot;
                SlotKind kind = SemiModularParameters.KindOf(slot);
                SetModuleAt(slot, SemiModularParameters.ModuleAt(kind, (int)math.clamp(math.round(value), 0f, SemiModularParameters.ModuleCount(kind) - 1)), engineFrame);
                return;
            }
            float v = Store(parameter, value);
            if (HasInstance) SendValue(parameter, engineFrame < 0 ? ScheduleFrame() : engineFrame);
            Changed(parameter, v);
        }

        /// <summary>For a value that is set every rendered frame: it ramps over the time since this parameter's last stream.</summary>
        public void StreamParameter(int parameter, float value)
        {
            if ((uint)parameter >= SemiModularParameters.Count) return;
            long frame = StreamFrame;
            if (frame < 0 || IsModule(parameter))
            {
                SetParameter(parameter, value);
                return;
            }
            float v = Store(parameter, value);
            Send(SemiModularEvents.Ramp(frame, parameter, WithContribution(parameter, v), Streams.GlobalStream(parameter, frame, StreamSampleRate)));
            Changed(parameter, v);
        }

        /// <summary>The number of a parameter by its id with the modules of now (<c>A1.Cutoff</c>, <c>Macro1</c>); -1 when there is none.</summary>
        public int Find(string id) => ParameterTable.TryFind(id, out int p) ? p : -1;

        /// <summary>Sets a parameter by its id. False when the modules of now have none of that name.</summary>
        public bool TrySetParameter(string id, float value)
        {
            int p = Find(id);
            if (p < 0) return false;
            SetParameter(p, value);
            return true;
        }

        // ------------------------------------------------------------------ envelopes

        /// <summary>Gives an envelope (from 0) another shape, with every number brought into its range. Notes that sound follow it from where they are.</summary>
        public void SetEnvelope(int envelope, EnvelopeShape shape)
        {
            if ((uint)envelope >= SemiModularParameters.Envelopes) throw new ArgumentOutOfRangeException(nameof(envelope));
            Ensure();
            // As it would come back from the patch: nothing is left behind its last point.
            shape.Clamp();
            shape = new PatchEnvelope(shape).ToShape();
            _envelopes[envelope] = shape;
            initialPatch.envelopes ??= new List<PatchEnvelope>();
            while (initialPatch.envelopes.Count <= envelope) initialPatch.envelopes.Add(new PatchEnvelope(_envelopes[initialPatch.envelopes.Count]));
            initialPatch.envelopes[envelope] = new PatchEnvelope(shape);
            if (HasInstance) SendShape(envelope, ScheduleFrame());
            EnvelopeChanged?.Invoke(envelope);
            RaiseStoredParameterChanged();
        }

        void SendShape(int envelope, long frame)
        {
            int cell = _current != null ? _current.Write(_envelopes[envelope]) : -1;
            if (cell < 0)
            {
                _waiting |= 1 << envelope;
                return;
            }
            _waiting &= ~(1 << envelope);
            Send(SemiModularEvents.Shape(frame, envelope, cell));
        }

        /// <summary>The shapes that found no free cell, once there is one.</summary>
        void SendWaiting()
        {
            if (!HasInstance || _current == null) return;
            int before = _waiting;
            long frame = ScheduleFrame();
            for (int k = 0; k < SemiModularParameters.Envelopes; k++)
                if ((_waiting >> k & 1) != 0) SendShape(k, frame);
            _waited = _waiting == before ? _waited + 1 : 0;
            if (_waited < LostAfterUpdates) return;
            _current.GiveUpWaiting();
            _waited = 0;
        }

        // ------------------------------------------------------------------ patches

        /// <summary>
        /// Takes a patch while notes sound: a slot whose module stays ramps to its new values, the others
        /// fade out and in. False, with a warning, for a patch of another instrument.
        /// </summary>
        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!AcceptsPatch(patch)) return false;
            Ensure();
            _warnedName = false;
            float[] before = _targets;
            EnvelopeShape[] shapesBefore = _envelopes;
            ModuleType[] modulesBefore = _modules;
            // A copy: what follows writes the patch.
            SynthPatch taken = patch.Clone();
            KeepPerformance(() => Load(taken));
            initialPatch = Captured(taken.name, taken);
            for (int s = 0; s < Slots; s++)
                if (_modules[s] != modulesBefore[s])
                {
                    ForgetCells(s);
                    DropCells(s);
                }
            RaiseNamesChanged();
            for (int p = 0; p < SemiModularParameters.LevelA; p++) EnsureContent(p);
            if (HasInstance)
            {
                long frame = ScheduleFrame();
                for (int p = 0; p < _targets.Length; p++)
                {
                    int slot = SemiModularParameters.SlotOf(p);
                    // A slot that changes takes its module's defaults in the engine, so all of it is sent, its module first.
                    if (_targets[p] != before[p] || (slot >= 0 && _modules[slot] != modulesBefore[slot])) SendValue(p, frame);
                }
                for (int k = 0; k < SemiModularParameters.Envelopes; k++)
                    if (!Same(shapesBefore[k], _envelopes[k])) SendShape(k, frame);
            }
            for (int s = 0; s < Slots; s++) ModuleChanged?.Invoke(s);
            for (int p = 0; p < _targets.Length; p++)
                if (!IsModule(p)) Changed(p, _targets[p]);
            for (int k = 0; k < SemiModularParameters.Envelopes; k++) EnvelopeChanged?.Invoke(k);
            return true;
        }

        static unsafe bool Same(EnvelopeShape a, EnvelopeShape b) =>
            global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.MemCmp(&a, &b, sizeof(EnvelopeShape)) == 0;

        SynthPatch Captured(string patchName, SynthPatch from)
        {
            SynthPatch patch = SemiModularPatches.Capture(_targets, _table, _envelopes, tables, samples, patchName);
            for (int m = 0; m < SemiModularParameters.Macros; m++) patch.SetText(SynthPatch.MacroNameId(m), from.MacroName(m));
            if (from.tags != null) patch.tags.AddRange(from.tags);
            // A name that a missing set could not resolve is kept.
            if (from.texts != null)
                foreach (PatchText t in from.texts)
                    if (_table.TryFind(t.id, out int p) && !patch.TryGetText(t.id, out _) && SemiModularParameters.SlotOf(p) >= 0) patch.SetText(t.id, t.text);
            return patch;
        }

        public override SynthPatch CapturePatch(string patchName)
        {
            Ensure();
            return Captured(patchName, initialPatch);
        }

        /// <summary>An edit in the Inspector, or an undo, reaches the sound.</summary>
        void OnValidate()
        {
            if (_targets == null || initialPatch == null || !initialPatch.IsSemiModular) return;
            RaiseNamesChanged();
            float[] values = SemiModularPatches.Resolve(initialPatch, tables, samples, out ParamTable table, out _, out _);
            bool same = true;
            for (int p = 0; p < values.Length && same; p++) same = values[p] == _targets[p] || !table[p].persist && !IsModule(p);
            EnvelopeShape[] envelopes = SemiModularPatches.ResolveEnvelopes(initialPatch);
            for (int k = 0; k < envelopes.Length && same; k++) same = Same(envelopes[k], _envelopes[k]);
            if (!same) ApplyPatch(initialPatch);
        }

        /// <summary>Macro <paramref name="macro"/>'s (0-based) name in the current patch, or null.</summary>
        public override string GetMacroName(int macro) => initialPatch != null ? initialPatch.MacroName(macro) : null;

        /// <summary>Names macro <paramref name="macro"/> (0-based) in the current patch; null or empty removes the name.</summary>
        public void SetMacroName(int macro, string macroName)
        {
            if ((uint)macro >= SemiModularParameters.Macros) return;
            Ensure();
            if (initialPatch.MacroName(macro) == (string.IsNullOrEmpty(macroName) ? null : macroName)) return;
            initialPatch.SetText(SynthPatch.MacroNameId(macro), macroName);
            RaiseNamesChanged();
            RaiseStoredParameterChanged();
        }

        // ------------------------------------------------------------------ one note, by the instrument's destinations

        /// <summary>An offset of a note's shape or release on one of the note's destinations.</summary>
        public static VoiceOffset Offset(SemiModularDestination destination, float value) => new VoiceOffset((int)destination, value);

        public void SetVoiceParameter(int voiceId, SemiModularDestination destination, float value) => SetVoiceParameter(voiceId, (int)destination, value);
        public void StreamVoiceParameter(int voiceId, SemiModularDestination destination, float value) => StreamVoiceParameter(voiceId, (int)destination, value);
        public void SetVoiceValue(int voiceId, SemiModularDestination destination, float value) => SetVoiceValue(voiceId, (int)destination, value);
        public void ClearVoiceValue(int voiceId, SemiModularDestination destination) => ClearVoiceValue(voiceId, (int)destination);
    }
}
