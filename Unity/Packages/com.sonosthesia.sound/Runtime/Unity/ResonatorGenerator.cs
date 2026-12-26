// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13): the scraped resonator's host, on the
// shared host of SynthGeneratorBase and SynthHostCore.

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
    public unsafe struct ResonatorRealtime : GeneratorInstance.IRealtime
    {
        internal ScrapedResonator* resonator;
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
                    if (resonator == null) continue;
                    core.Arrive(e.time, resonator->Frame);
                    resonator->Enqueue(e);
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
            if (resonator == null || !core.Ready)
            {
                buffer.Clear();
                return frames;
            }
            if (core.Direct)
            {
                core.Publish(resonator->Frame, start);
                DrainRing(SynthDirectLink.MainRing, start);
                DrainRing(SynthDirectLink.ThreadRing, start);
            }

            long engineFrame = resonator->Frame;
            float peakLeft = 0f, peakRight = 0f;
            bool nonFinite = false;
            for (int done = 0; done < frames;)
            {
                int n = math.min(SynthRealtimeCore.ScratchFrames, frames - done);
                resonator->Render(core.scratch, core.scratchRight, n);
                core.Output(ref buffer, done, n, ref peakLeft, ref peakRight, ref nonFinite);
                done += n;
            }
            if (nonFinite)
            {
                resonator->Reset();
                core.resets++;
            }

            int contacts = resonator->ActiveContacts;
            if (core.monitor != null)
            {
                core.WriteBands();
                core.monitor->WriteResonator(resonator);
                core.monitor->EndBlock(peakLeft, peakRight, core.clamped);
                core.monitor->TakeEvents(resonator->VoiceEvents, resonator->Frame);
            }
            else
            {
                resonator->TakeModePeaks();
                resonator->ConsumeVoiceEvents(resonator->SortReadyVoiceEvents());
            }
            core.WriteBlockRecord(engineFrame, context.dspTime, frames, contacts, start, ProfilerUnsafeUtility.Timestamp);

            pipe.SendData(context, new SynthReport
            {
                blockCounter = core.blocks++,
                engineFrame = engineFrame,
                dspTime = context.dspTime,
                frames = frames,
                voicesActive = contacts,
                eventsDropped = resonator->EventsDropped,
                eventsLate = core.late,
                peak = math.max(peakLeft, peakRight),
                clampedSamples = core.clamped,
                nonFiniteResets = core.resets,
                limitedFrames = resonator->LimitedFrames,
                voiceEventsUnmatched = resonator->VoiceEventsUnmatched,
                voiceEventsDropped = resonator->VoiceEventsDropped
            });
            return frames;
        }

        void DrainRing(int ring, long start)
        {
            int n = core.Drain(ring, start, EventQueue.Capacity - resonator->QueuedEvents);
            for (int i = 0; i < n; i++)
            {
                SynthEvent e = core.drain[i].e;
                core.Arrive(e.time, resonator->Frame);
                resonator->Enqueue(e);
            }
        }
    }

    public unsafe struct ResonatorControl : GeneratorInstance.IControl<ResonatorRealtime>
    {
        internal fixed float initial[ResonatorParameters.Count];
        internal uint seed;
        internal SynthControlCore core;
        /// <summary>For tests of the safety stage: the engine's state is made non-finite once, when it is created.</summary>
        internal bool poison;

        ScrapedResonator* _resonator;

        public void Configure(ControlContext context, ref ResonatorRealtime realtime, in AudioFormat format,
            out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            if (core.BeginConfigure(format, _resonator != null))
            {
                ScrapedResonator.Destroy(_resonator);
                _resonator = ScrapedResonator.Create(format.sampleRate, seed);
                // Always on in the generator, as the synth's (phase 3 plan D7).
                _resonator->limiterOn = true;
                for (int p = 0; p < ResonatorParameters.Count; p++) _resonator->Initialise((ResonatorParam)p, initial[p]);
                if (poison) _resonator->PoisonForTest();
                poison = false;
            }
            core.EndConfigure(format, ref realtime.core);
            realtime.resonator = _resonator;
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Stereo, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe) => core.Update(context, pipe);

        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => core.OnMessage(context, pipe, message);

        public void Dispose(ControlContext context, ref ResonatorRealtime realtime)
        {
            realtime.resonator = null;
            core.Dispose(ref realtime.core);
            ScrapedResonator.Destroy(_resonator);
            _resonator = null;
        }
    }

    /// <summary>
    /// The scraped resonator (<see cref="ScrapedResonator"/>) on an <see cref="AudioSource"/>
    /// (phase 4 plan §5.6, M13). Contacts begin with <see cref="ContactOn"/> (an identifier is
    /// returned at once), move by <see cref="StreamContact"/> (once per frame, each ramping over
    /// the time since its last send) or <see cref="SetContactAt"/>, and end with
    /// <see cref="ContactOff"/>; strikes land at <see cref="StrikeAt"/>'s frame.
    /// <see cref="initialPatch"/> (a patch whose instrument is
    /// <see cref="SynthPatch.ResonatorInstrument"/>) holds the parameter values an instance starts
    /// with; <see cref="SetParameter"/> and <see cref="ApplyPatch"/> write it. The output limiter is
    /// always on, as in the synth's generator. Contacts touching at an audio reset are begun again on
    /// the new instance, with their identifiers and latest values, as the synth's held notes are
    /// (phase 7); disabling the component ends them.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Resonator Generator")]
    public sealed class ResonatorGenerator : SynthGeneratorBase
    {
        [Tooltip("Parameter values the resonator starts with. SetParameter and ApplyPatch write it.")]
        public SynthPatch initialPatch = SynthPatch.CreateResonatorDefault();

        /// <summary>The ramp of a contact's first stream send when it did not start in the same frame, and of <see cref="SetContact"/>: 10 ms.</summary>
        public const float DefaultContactRampSeconds = 0.01f;
        /// <summary>A stream's ramp: the time since its previous send, between one control block and 50 ms (phase 4 plan §5.3).</summary>
        public const int MinStreamRampFrames = ScrapedResonator.ControlBlockFrames;
        public const float MaxStreamRampSeconds = 0.05f;

        readonly ParameterTargets _targets = new ParameterTargets(ResonatorParameters.Table);
        readonly long[] _globalSends = new long[ResonatorParameters.Count];

        /// <summary>A contact begun and not ended: when it started and each stream's last send.</summary>
        sealed class Contact
        {
            public long startFrame;
            /// <summary>The instance (link generation) the contact was last begun on.</summary>
            public int generation;
            public readonly long[] lastSend = new long[ResonatorParameters.ContactParamCount];
            public readonly float[] values = new float[ResonatorParameters.ContactParamCount];
        }

        readonly Dictionary<int, Contact> _contacts = new Dictionary<int, Contact>(8);
        readonly Stack<Contact> _spare = new Stack<Contact>();
        readonly List<int> _restartIds = new List<int>(8);
        [NonSerialized] bool _restartPending;

        /// <summary>A contact began: identifier, position, pressure.</summary>
        public event Action<int, float, float> ContactStarted;
        /// <summary>A contact-off was sent for this identifier.</summary>
        public event Action<int> ContactEnded;
        /// <summary>A strike was sent: position, strength, engine frame.</summary>
        public event Action<float, float, long> StrikeSent;
        /// <summary>A parameter's target changed: parameter, new target (clamped).</summary>
        public event Action<ResonatorParam, float> ParameterChanged;

        /// <summary>Parameter values the current instance was created with.</summary>
        public IReadOnlyList<float> InitialValues => _targets.Initial;

        void Changed(ResonatorParam parameter, float v)
        {
            ParameterChanged?.Invoke(parameter, v);
            RaiseStoredParameterChanged();
        }

        public override string PatchInstrument => SynthPatch.ResonatorInstrument;
        public override string UserPatchFolderName => "ResonatorPatches";
        public override SynthPatch CurrentPatch => initialPatch;
        public override SynthPatch CreateDefaultPatch() => SynthPatch.CreateResonatorDefault();

        /// <summary>Contacts begun and not ended.</summary>
        public int ContactCount => _contacts.Count;

        /// <summary>For tests of the safety stage: the next instance's engine starts with a non-finite state, which the safety stage must reset.</summary>
        public bool PoisonNextInstance { get; set; }

        public override int SharedParameterCount => ResonatorParameters.Count;
        public override bool TryGetSharedParameter(int parameter, out ParamInfo info)
        {
            bool known = (uint)parameter < ResonatorParameters.Count;
            info = known ? ResonatorParameters.Table[parameter] : default;
            return known;
        }
        public override float GetRest(int parameter) => GetParameterTarget((ResonatorParam)parameter);

        void EnsureTargets()
        {
            if (_targets.TryBegin()) SyncTargets();
        }

        /// <summary>Targets take the initial patch's values, which a script may have written directly.</summary>
        void SyncTargets()
        {
            if (initialPatch == null || !initialPatch.IsResonator) initialPatch = SynthPatch.CreateResonatorDefault();
            _targets.Load(initialPatch.ResolveResonator());
        }

        protected override unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core)
        {
            EnsureTargets();
            SyncTargets();
            var control = new ResonatorControl { seed = seed, core = core };
            _targets.BeginInstance(control.initial);
            ContributeTo(control.initial);
            _targets.RememberInitial(control.initial);
            for (int p = 0; p < _globalSends.Length; p++) _globalSends[p] = -1;
            control.poison = PoisonNextInstance;
            PoisonNextInstance = false;
            // The contacts of an earlier instance begin again once this one's frame is known.
            _restartPending = _contacts.Count > 0;
            return context.AllocateGenerator(new ResonatorRealtime(), control, nestedFormat, creationParameters);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            ForgetContacts();
        }

        void ForgetContacts()
        {
            foreach (Contact c in _contacts.Values) _spare.Push(c);
            _contacts.Clear();
            _restartPending = false;
        }

        /// <summary>Contacts begun again after a new instance started, since the component was created.</summary>
        public long RestartedContacts { get; private set; }

        void Update()
        {
            if (_restartPending && HasInstance) RestartContacts();
        }

        /// <summary>
        /// Begins each contact of an earlier instance again on the current one, with its identifier
        /// and its latest position, pressure and speed, at one frame, oldest first.
        /// <see cref="ContactStarted"/> is not raised, since they never ended.
        /// </summary>
        void RestartContacts()
        {
            long frame = NextScheduleFrame;
            if (frame < 0) return;
            _restartPending = false;
            _restartIds.Clear();
            foreach (KeyValuePair<int, Contact> pair in _contacts)
                if (pair.Value.generation != InstanceGeneration) _restartIds.Add(pair.Key);
            _restartIds.Sort();
            foreach (int id in _restartIds)
            {
                Contact c = _contacts[id];
                if (!Send(ResonatorEvents.ContactOn(frame, id, c.values[(int)ContactParam.Position], c.values[(int)ContactParam.Pressure]))) continue;
                Send(ResonatorEvents.Contact(frame, id, ContactParam.Speed, c.values[(int)ContactParam.Speed], 0));
                c.startFrame = frame;
                c.generation = InstanceGeneration;
                for (int k = 0; k < ResonatorParameters.ContactParamCount; k++) c.lastSend[k] = frame;
                RestartedContacts++;
            }
        }

        /// <summary>Whether the contact was begun on the current instance; one that waits to begin again only records its values.</summary>
        bool OnThisInstance(Contact c) => c.generation == InstanceGeneration;

        void OnValidate()
        {
            if (!_targets.Ready)
            {
                EnsureTargets();
                return;
            }
            if (initialPatch == null || !initialPatch.IsResonator) return;
            RaiseNamesChanged();
            float[] values = initialPatch.ResolveResonator();
            for (int p = 0; p < values.Length; p++)
                if (_targets.Differs(p, values)) SetParameter((ResonatorParam)p, values[p]);
        }

        /// <summary>
        /// Sets every parameter to the patch's value (its default where the patch has no entry).
        /// Contacts keep sounding. A patch for another instrument is refused with a warning: false.
        /// </summary>
        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!AcceptsPatch(patch)) return false;
            float[] values = patch.ResolveResonator();
            string patchName = patch.name;
            EnsureTargets();
            RaiseNamesChanged();
            for (int p = 0; p < ResonatorParameters.Count; p++) SetParameter((ResonatorParam)p, values[p]);
            initialPatch.name = patchName;
            return true;
        }

        /// <summary>A patch of the current targets.</summary>
        public override SynthPatch CapturePatch(string patchName)
        {
            EnsureTargets();
            return _targets.Capture(patchName, PatchInstrument);
        }

        // Parameters.

        public void SetParameter(ResonatorParam parameter, float value) => SetParameterAt(parameter, value, -1);

        /// <summary>Sets a parameter's target (clamped) at an engine frame (negative: now plus the latency), over its smoothing time.</summary>
        public void SetParameterAt(ResonatorParam parameter, float value, long engineFrame)
        {
            int p = (int)parameter;
            if (p < 0 || p >= ResonatorParameters.Count) return;
            float v = Target(parameter, value);
            if (HasInstance) Send(ResonatorEvents.Set(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, WithContribution(p, v)));
            Changed(parameter, v);
        }

        /// <summary>
        /// A stream of a parameter: call once per frame. The target is sent at
        /// <see cref="SynthGeneratorBase.StreamFrame"/> and ramps over the time since this
        /// parameter's last send (one control block to 50 ms; the first, over 10 ms).
        /// </summary>
        public void StreamParameter(ResonatorParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= ResonatorParameters.Count) return;
            long frame = StreamFrame;
            if (frame < 0)
            {
                SetParameterAt(parameter, value, -1);
                return;
            }
            float v = Target(parameter, value);
            int ramp = StreamRamp(_globalSends[p], frame, false);
            _globalSends[p] = frame;
            Send(ResonatorEvents.Ramp(frame, parameter, WithContribution(p, v), ramp));
            Changed(parameter, v);
        }

        public float GetParameterTarget(ResonatorParam parameter)
        {
            int p = (int)parameter;
            if (p < 0 || p >= ResonatorParameters.Count) return -1f;
            EnsureTargets();
            if (!HasInstance) SyncTargets();
            return _targets[p];
        }

        float Target(ResonatorParam parameter, float value)
        {
            EnsureTargets();
            float v = _targets.Set(initialPatch, (int)parameter, value);
            return v;
        }

        /// <summary>The ramp of a stream send at <paramref name="frame"/> after one at <paramref name="last"/> (-1: none).</summary>
        int StreamRamp(long last, long frame, bool startedNow)
        {
            int rate = StreamSampleRate > 0 ? StreamSampleRate : 48000;
            int max = (int)math.round(MaxStreamRampSeconds * rate);
            if (last < 0) return startedNow ? 0 : (int)math.round(DefaultContactRampSeconds * rate);
            return (int)math.clamp(frame - last, MinStreamRampFrames, max);
        }

        // Contacts and strikes.

        /// <summary>A contact begins now (plus the latency) at a position and pressure, 0..1. Returns its identifier; -1 without an instance.</summary>
        public int ContactOn(float position, float pressure, long arrivalTicks = 0) =>
            HasInstance ? ContactOnAt(position, pressure, ScheduleFrame(arrivalTicks)) : -1;

        public int ContactOnAt(float position, float pressure, long engineFrame)
        {
            position = math.saturate(position);
            pressure = math.saturate(pressure);
            int id = NextVoiceId();
            if (!Send(ResonatorEvents.ContactOn(engineFrame, id, position, pressure))) return -1;
            Contact c = _spare.Count > 0 ? _spare.Pop() : new Contact();
            c.startFrame = engineFrame;
            c.generation = InstanceGeneration;
            for (int k = 0; k < ResonatorParameters.ContactParamCount; k++) c.lastSend[k] = -1;
            c.values[(int)ContactParam.Speed] = 0f;
            c.values[(int)ContactParam.Pressure] = pressure;
            c.values[(int)ContactParam.Position] = position;
            _contacts[id] = c;
            ContactStarted?.Invoke(id, position, pressure);
            return id;
        }

        public void ContactOff(int contactId, long arrivalTicks = 0)
        {
            if (HasInstance) ContactOffAt(contactId, ScheduleFrame(arrivalTicks));
            else if (Forget(contactId)) ContactEnded?.Invoke(contactId);
        }

        public void ContactOffAt(int contactId, long engineFrame)
        {
            bool waiting = _contacts.TryGetValue(contactId, out Contact c) && !OnThisInstance(c);
            bool known = Forget(contactId);
            if (!waiting && Send(ResonatorEvents.ContactOff(engineFrame, contactId)) || known) ContactEnded?.Invoke(contactId);
        }

        bool Forget(int contactId)
        {
            if (!_contacts.TryGetValue(contactId, out Contact c)) return false;
            _contacts.Remove(contactId);
            _spare.Push(c);
            return true;
        }

        public void AllContactsOff()
        {
            ForgetContacts();
            if (HasInstance) Send(ResonatorEvents.AllContactsOff(ScheduleFrame()));
        }

        /// <summary>
        /// A stream of one contact's speed, pressure or position (0..1): call once per frame. The
        /// target is sent at <see cref="SynthGeneratorBase.StreamFrame"/> and ramps over the time
        /// since this stream's last send, one control block to 50 ms; its first send ramps over 0
        /// when the contact began at the same frame, otherwise over 10 ms.
        /// </summary>
        public void StreamContact(int contactId, ContactParam parameter, float value)
        {
            value = math.saturate(value);
            int k = (int)parameter;
            if (k < 0 || k >= ResonatorParameters.ContactParamCount) return;
            if (!_contacts.TryGetValue(contactId, out Contact c)) return;
            c.values[k] = value;
            long frame = StreamFrame;
            if (frame < 0 || !OnThisInstance(c)) return;
            int ramp = StreamRamp(c.lastSend[k], frame, c.startFrame == frame);
            c.lastSend[k] = frame;
            Send(ResonatorEvents.Contact(frame, contactId, parameter, value, ramp));
        }

        /// <summary>Moves a contact's speed, pressure or position from an engine frame over a ramp in frames (rounded up to whole 32-frame updates; 0: at once).</summary>
        public void SetContactAt(int contactId, ContactParam parameter, float value, long engineFrame, int rampFrames)
        {
            value = math.saturate(value);
            int k = (int)parameter;
            if (k < 0 || k >= ResonatorParameters.ContactParamCount) return;
            if (_contacts.TryGetValue(contactId, out Contact c))
            {
                c.values[k] = value;
                if (!OnThisInstance(c)) return;
                c.lastSend[k] = engineFrame;
            }
            if (HasInstance) Send(ResonatorEvents.Contact(engineFrame, contactId, parameter, value, math.max(0, rampFrames)));
        }

        /// <summary>Moves a contact's value now (plus the latency) over 10 ms.</summary>
        public void SetContact(int contactId, ContactParam parameter, float value)
        {
            if (!HasInstance)
            {
                if ((int)parameter >= 0 && (int)parameter < ResonatorParameters.ContactParamCount && _contacts.TryGetValue(contactId, out Contact c))
                    c.values[(int)parameter] = math.saturate(value);
                return;
            }
            int rate = StreamSampleRate > 0 ? StreamSampleRate : SampleRate;
            SetContactAt(contactId, parameter, value, ScheduleFrame(), (int)math.round(DefaultContactRampSeconds * math.max(rate, 0)));
        }

        /// <summary>The latest value sent for a contact, for tests and followers; false for an unknown contact.</summary>
        public bool TryGetContact(int contactId, ContactParam parameter, out float value)
        {
            value = 0f;
            int k = (int)parameter;
            if (k < 0 || k >= ResonatorParameters.ContactParamCount || !_contacts.TryGetValue(contactId, out Contact c)) return false;
            value = c.values[k];
            return true;
        }

        /// <summary>A strike now (plus the latency) at a position, with a strength, 0..1.</summary>
        public void Strike(float position, float strength, long arrivalTicks = 0)
        {
            if (HasInstance) StrikeAt(position, strength, ScheduleFrame(arrivalTicks));
        }

        /// <summary>A strike at an engine frame (from <see cref="SynthGeneratorBase.FrameAfter(double)"/>, for a physics step's time).</summary>
        public void StrikeAt(float position, float strength, long engineFrame)
        {
            position = math.saturate(position);
            strength = math.saturate(strength);
            if (Send(ResonatorEvents.Strike(engineFrame, position, strength))) StrikeSent?.Invoke(position, strength, engineFrame);
        }

        // State (monitor reads).

        /// <summary>
        /// Copies each contact slot's state, all from the latest block, and the engine frame at its
        /// end. Returns the count (<see cref="ScrapedResonator.ContactSlots"/>); 0, with
        /// <paramref name="engineFrame"/> -1, without an instance.
        /// </summary>
        public unsafe int ReadContacts(ContactState[] destination, out long engineFrame)
        {
            engineFrame = -1;
            if (destination == null || !TryQuery(out SynthQuery q) || q.monitor == null) return 0;
            return q.monitor->CopyContacts(destination, out engineFrame);
        }

        /// <summary>
        /// Copies each mode's peak over the latest block and its frequency. Returns the modes
        /// sounding; 0, with <paramref name="engineFrame"/> -1, without an instance.
        /// </summary>
        public unsafe int ReadModes(float[] levels, float[] frequencies, out long engineFrame)
        {
            engineFrame = -1;
            if (levels == null || frequencies == null || !TryQuery(out SynthQuery q) || q.monitor == null) return 0;
            return q.monitor->CopyModes(levels, frequencies, out engineFrame);
        }
    }
}
