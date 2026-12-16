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
                core.monitor->TakeEvents(synth);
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
            int n = core.Drain(ring, start);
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
    /// engine when an instance exists. Events are scheduled at <see cref="EstimatedEngineFrame"/>
    /// plus <see cref="latencyFrames"/>. Every method is safe to call without a generator
    /// instance: it sends nothing and returns -1 where a value is expected. The C# events are
    /// raised on the main thread by every call that changes state, whichever input made it.
    /// The notes started and not ended are kept here; when a new instance starts (after an audio
    /// configuration reset) they are sent to it again with their identifiers (phase 3, M12).
    /// </summary>
    public sealed class SubtractiveSynthGenerator : SynthGeneratorBase
    {
        [Tooltip("Parameter values the synthesizer starts with. SetParameter and ApplyPatch write it.")]
        public SynthPatch initialPatch = SynthPatch.CreateDefault();

        readonly float[] _targets = new float[SubtractiveParameters.Count];
        readonly bool[] _persist = new bool[SubtractiveParameters.Count];
        readonly float[] _initial = new float[SubtractiveParameters.Count];
        /// <summary>Each parameter's enum name, read once, so a stream writes the patch without allocating.</summary>
        readonly string[] _ids = new string[SubtractiveParameters.Count];
        bool _targetsReady;

        /// <summary>A note started and not ended, kept on the main thread to play again after a reset (phase 3 plan §5.6, M12).</summary>
        struct HeldNote
        {
            public float pitch, velocity, x, y;
            public bool hasX, hasY;
            /// <summary>The instance (link generation) the note was last sent to.</summary>
            public int generation;
        }

        readonly Dictionary<int, HeldNote> _held = new Dictionary<int, HeldNote>(64);
        /// <summary>Each note's offsets and each stream's last send (phase 4 plan §5.3, M4).</summary>
        readonly SynthStreams _streams = new SynthStreams();
        readonly List<int> _restartIds = new List<int>(64);
        /// <summary>Notes played again on the current instance; a thread producer's note-off for one is sent again from here.</summary>
        readonly HashSet<int> _restarted = new HashSet<int>();
        bool _restartPending;

        /// <summary>A note was started: voice identifier, pitch, velocity.</summary>
        public event Action<int, float, float> NoteStarted;
        /// <summary>A note-off was sent for this voice identifier.</summary>
        public event Action<int> NoteEnded;
        /// <summary>An all-notes-off was sent.</summary>
        public event Action AllNotesEnded;
        /// <summary>A parameter's target changed: parameter, new target (clamped).</summary>
        public event Action<SubtractiveParam, float> ParameterChanged;

        /// <summary>Parameter values the current instance was created with.</summary>
        public IReadOnlyList<float> InitialValues => _initial;

        void Changed(SubtractiveParam parameter, float v)
        {
            ParameterChanged?.Invoke(parameter, v);
            if (_persist[(int)parameter]) RaiseStoredParameterChanged();
        }

        public override string PatchInstrument => "";
        public override string UserPatchFolderName => "Patches";
        public override SynthPatch CurrentPatch => initialPatch;
        public override SynthPatch CreateDefaultPatch() => SynthPatch.CreateDefault();

        /// <summary>Targets start as the initial patch's values (performance parameters at their defaults).</summary>
        void EnsureTargets()
        {
            if (_targetsReady) return;
            _targetsReady = true;
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                ParamInfo info = SubtractiveParameters.Info((SubtractiveParam)p);
                _persist[p] = info.persist;
                _ids[p] = info.id;
                _targets[p] = SubtractiveParameters.Spec((SubtractiveParam)p).defaultValue;
            }
            SyncPersistedTargets();
        }

        /// <summary>Persisted parameters' targets take the initial patch's values, which a script may have written directly.</summary>
        void SyncPersistedTargets()
        {
            initialPatch ??= SynthPatch.CreateDefault();
            float[] values = initialPatch.Resolve();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_persist[p]) _targets[p] = values[p];
        }

        private protected override unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core)
        {
            EnsureTargets();
            SyncPersistedTargets();
            var control = new SubtractiveSynthControl { seed = seed, core = core };
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                float v = _targets[p];
                control.initial[p] = v;
                _initial[p] = v;
            }
            _streams.ForgetGlobalSends();
            _restarted.Clear();
            _restartPending = _held.Count > 0;
            return context.AllocateGenerator(new SubtractiveSynthRealtime(), control, nestedFormat, creationParameters);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _held.Clear();
            _streams.Clear();
            _restarted.Clear();
            _restartPending = false;
        }

        /// <summary>
        /// After a new instance starts, plays the held notes again once its schedule frame is known
        /// (M12). Forgets the streams of notes whose release has had time to end (phase 4, M4).
        /// </summary>
        void Update()
        {
            if (_restartPending && HasInstance) RestartHeldNotes();
            if (_streams.Count > 0)
            {
                long frame = StreamFrame;
                if (frame >= 0)
                {
                    float release = _targets[(int)SubtractiveParam.AmpRelease];
                    long releaseFrames = (long)math.ceil((release + 0.1f) * StreamSampleRate);
                    _streams.Sweep(frame, releaseFrames, StreamSampleRate, _held.Keys);
                }
            }
        }

        /// <summary>Notes held now (started and not ended), on any input path.</summary>
        public int HeldNoteCount => _held.Count;

        /// <summary>Notes played again after a new instance started, since the component was created.</summary>
        public long RestartedNotes { get; private set; }

        /// <summary>
        /// Sends each held note of an earlier instance to the current one with its identifier,
        /// pitch, velocity and expressions, at one frame, oldest first. The notes start again from
        /// their attack; <see cref="NoteStarted"/> is not raised, since they never ended.
        /// </summary>
        void RestartHeldNotes()
        {
            long frame = NextScheduleFrame;
            if (frame < 0) return;
            _restartPending = false;
            _restartIds.Clear();
            foreach (KeyValuePair<int, HeldNote> pair in _held)
                if (pair.Value.generation != InstanceGeneration) _restartIds.Add(pair.Key);
            _restartIds.Sort();
            foreach (int id in _restartIds)
            {
                HeldNote n = _held[id];
                if (!Send(SynthEvent.NoteOn(frame, id, n.pitch, n.velocity))) continue;
                if (n.hasX) Send(SynthEvent.Expression(frame, id, NoteExpression.X, n.x));
                if (n.hasY) Send(SynthEvent.Expression(frame, id, NoteExpression.Y, n.y));
                // Its offsets come back with it, in force from its first sample (phase 4 plan §5.3).
                if (_streams.TryGet(id, out SynthStreams.Note s))
                {
                    s.noteOnFrame = frame;
                    for (int k = 0; k < SubtractiveVoice.OffsetCount; k++)
                    {
                        if (!s.has[k]) continue;
                        Send(SynthEvent.VoiceParameter(frame, id, (ModDestination)(k + 1), s.targets[k], 0));
                        s.lastSend[k] = frame;
                    }
                }
                n.generation = InstanceGeneration;
                _held[id] = n;
                _restarted.Add(id);
                RestartedNotes++;
            }
        }

        void Hold(int id, float pitch, float velocity, int generation) =>
            _held[id] = new HeldNote { pitch = pitch, velocity = velocity, generation = generation };

        void HoldExpression(int id, NoteExpression expression, float value)
        {
            if (!_held.TryGetValue(id, out HeldNote n)) return;
            if (expression == NoteExpression.X) { n.x = value; n.hasX = true; }
            else { n.y = value; n.hasY = true; }
            _held[id] = n;
        }

        /// <summary>
        /// The initial patch was edited (Inspector, undo, a script): each persisted parameter whose
        /// value differs from its target becomes the new target, is sent when an instance exists,
        /// and raises <see cref="ParameterChanged"/>.
        /// </summary>
        void OnValidate()
        {
            if (!_targetsReady)
            {
                EnsureTargets();
                return;
            }
            initialPatch ??= SynthPatch.CreateDefault();
            float[] values = initialPatch.Resolve();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                if (!_persist[p] || values[p] == _targets[p]) continue;
                SetParameter((SubtractiveParam)p, values[p]);
            }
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
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_persist[p]) SetParameter((SubtractiveParam)p, values[p]);
            initialPatch.name = patchName;
            return true;
        }

        /// <summary>A patch of the current targets of every persisted parameter.</summary>
        public override SynthPatch CapturePatch(string patchName)
        {
            EnsureTargets();
            var patch = new SynthPatch { name = patchName };
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_persist[p]) patch.entries.Add(new PatchEntry(((SubtractiveParam)p).ToString(), _targets[p]));
            return patch;
        }

        /// <summary>Copies the state of every note slot as of the latest block. Returns the count; 0 without an instance.</summary>
        public unsafe int ReadVoices(VoiceState[] destination) => ReadVoices(destination, out _);

        /// <summary>
        /// Copies the state of every note slot, all from the latest block, and the engine frame at
        /// the end of that block (phase 4, M5). Returns the count; 0, with
        /// <paramref name="engineFrame"/> -1, without an instance.
        /// </summary>
        public unsafe int ReadVoices(VoiceState[] destination, out long engineFrame)
        {
            engineFrame = -1;
            if (destination == null || !TryQuery(out SynthQuery q) || q.monitor == null) return 0;
            return q.monitor->CopySlots(destination, out engineFrame);
        }

        /// <param name="arrivalTicks">When the input happened, as a Profiler timestamp (<see cref="SynthArrival"/>); 0 for now. Used by the direct path.</param>
        public int NoteOn(float pitch, float velocity, long arrivalTicks = 0) =>
            HasInstance ? NoteOnAt(pitch, velocity, ScheduleFrame(arrivalTicks)) : -1;

        public int NoteOnAt(float pitch, float velocity, long engineFrame)
        {
            int id = NextVoiceId();
            if (!Send(SynthEvent.NoteOn(engineFrame, id, pitch, velocity))) return -1;
            Hold(id, pitch, velocity, InstanceGeneration);
            _streams.NoteStarted(id, engineFrame);
            NoteStarted?.Invoke(id, pitch, velocity);
            return id;
        }

        /// <summary>Without an instance (during a reset) the note is only forgotten, so it is not played again.</summary>
        public void NoteOff(int voiceId, long arrivalTicks = 0)
        {
            if (HasInstance) NoteOffAt(voiceId, ScheduleFrame(arrivalTicks));
            else
            {
                _streams.Forget(voiceId);
                if (_held.Remove(voiceId)) NoteEnded?.Invoke(voiceId);
            }
        }

        public void NoteOffAt(int voiceId, long engineFrame)
        {
            bool held = _held.Remove(voiceId);
            _restarted.Remove(voiceId);
            _streams.NoteReleased(voiceId, engineFrame);
            if (Send(SynthEvent.NoteOff(engineFrame, voiceId)) || held) NoteEnded?.Invoke(voiceId);
        }

        /// <summary>Sets an expression of one note, -1..1 (phase 2 plan §7.8); it reaches the value over 20 ms.</summary>
        public void SetNoteExpression(int voiceId, NoteExpression expression, float value, long arrivalTicks = 0)
        {
            if (HasInstance) SetNoteExpressionAt(voiceId, expression, value, ScheduleFrame(arrivalTicks));
            else HoldExpression(voiceId, expression, math.clamp(value, -1f, 1f));
        }

        public void SetNoteExpressionAt(int voiceId, NoteExpression expression, float value, long engineFrame)
        {
            value = math.clamp(value, -1f, 1f);
            HoldExpression(voiceId, expression, value);
            Send(SynthEvent.Expression(engineFrame, voiceId, expression, value));
        }

        public void AllNotesOff()
        {
            bool held = _held.Count > 0;
            _held.Clear();
            _streams.Clear();
            _restarted.Clear();
            if ((HasInstance && Send(SynthEvent.AllNotesOff(ScheduleFrame()))) || held) AllNotesEnded?.Invoke();
        }

        // Streams and time offsets (phase 4 plan §5.3, M4).

        /// <summary>The ramp of <see cref="SetVoiceParameter"/>: 10 ms.</summary>
        public const float DefaultVoiceRampSeconds = 0.01f;

        /// <summary>Moves one note's offset on a modulation destination (phase 4 plan §5.2), in real units, over 10 ms.</summary>
        public void SetVoiceParameter(int voiceId, ModDestination destination, float value)
        {
            if (!HasInstance)
            {
                _streams.VoiceSet(voiceId, destination, Clamped(destination, value), -1);
                return;
            }
            long frame = ScheduleFrame();
            int rate = StreamSampleRate > 0 ? StreamSampleRate : SampleRate;
            SetVoiceParameterAt(voiceId, destination, value, frame, (int)math.round(DefaultVoiceRampSeconds * math.max(rate, 0)));
        }

        /// <summary>Moves one note's offset from an engine frame over a ramp in frames (rounded up to whole 32-frame updates; 0: at once).</summary>
        public void SetVoiceParameterAt(int voiceId, ModDestination destination, float value, long engineFrame, int rampFrames)
        {
            value = Clamped(destination, value);
            _streams.VoiceSet(voiceId, destination, value, engineFrame);
            if (HasInstance) Send(SynthEvent.VoiceParameter(engineFrame, voiceId, destination, value, math.max(0, rampFrames)));
        }

        /// <summary>
        /// A stream of one note's offset: call once per frame. The target is sent at
        /// <see cref="StreamFrame"/> and ramps over the time since this stream's last send, one
        /// control block to 50 ms; its first send ramps over 0 when the note started at the same
        /// frame, otherwise over 10 ms (phase 4 plan §5.3, D2). No C# event is raised.
        /// </summary>
        public void StreamVoiceParameter(int voiceId, ModDestination destination, float value)
        {
            value = Clamped(destination, value);
            long frame = StreamFrame;
            if (frame < 0)
            {
                _streams.VoiceSet(voiceId, destination, value, -1);
                return;
            }
            int ramp = _streams.VoiceStream(voiceId, destination, value, frame, StreamSampleRate);
            Send(SynthEvent.VoiceParameter(frame, voiceId, destination, value, ramp));
        }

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
            int ramp = _streams.GlobalStream(parameter, frame, StreamSampleRate);
            Send(SynthEvent.Ramp(frame, parameter, v, ramp));
            Changed(parameter, v);
        }

        /// <summary>Sets a parameter at an engine frame with a ramp of its own, in frames (0: at once), instead of its smoothing time.</summary>
        public void SetParameterAt(SubtractiveParam parameter, float value, long engineFrame, int rampFrames)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            float v = Target(parameter, value);
            if (HasInstance) Send(SynthEvent.Ramp(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, v, math.max(0, rampFrames)));
            Changed(parameter, v);
        }

        /// <summary>The clamped value becomes the target, and the patch's for a persisted parameter.</summary>
        float Target(SubtractiveParam parameter, float value)
        {
            EnsureTargets();
            float v = SubtractiveParameters.Spec(parameter).Clamp(value);
            _targets[(int)parameter] = v;
            if (_persist[(int)parameter]) initialPatch.SetEntry(_ids[(int)parameter], v);
            return v;
        }

        static float Clamped(ModDestination destination, float value)
        {
            SubtractiveVoice.OffsetLimits(destination, out float min, out float max);
            return math.clamp(value, min, max);
        }

        /// <summary>The offsets remembered for a note (its latest targets), for tests and followers; false when none.</summary>
        public bool TryGetVoiceOffset(int voiceId, ModDestination destination, out float value)
        {
            value = 0f;
            int k = (int)destination - 1;
            if (k < 0 || k >= SubtractiveVoice.OffsetCount || !_streams.TryGet(voiceId, out SynthStreams.Note n) || !n.has[k]) return false;
            value = n.targets[k];
            return true;
        }

        /// <summary>Notes the generator remembers streams or offsets for.</summary>
        public int StreamedNoteCount => _streams.Count;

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
            EnsureTargets();
            float v = SubtractiveParameters.Spec(parameter).Clamp(value);
            _targets[p] = v;
            if (_persist[p]) initialPatch.Set(parameter, v);
            if (HasInstance) Send(SynthEvent.SetParameter(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, v));
            Changed(parameter, v);
        }

        public float GetParameterTarget(SubtractiveParam parameter)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return -1f;
            EnsureTargets();
            if (_persist[p] && !HasInstance) SyncPersistedTargets();
            return _targets[p];
        }

        // For producers on other threads (phase 3 plan §5.4, M8): they send through the thread ring
        // and hand what needs the main thread to it, which calls these. Main thread only; nothing
        // is sent to the engine, except a note-off for a note the generator played again after a
        // reset (M12).

        /// <summary>
        /// A note started by a thread producer: it is held (to be played again after a reset, M12)
        /// and <see cref="NoteStarted"/> is raised. <paramref name="generation"/> is the instance it
        /// was sent to (<see cref="SynthThreadInput.LastGeneration"/>); 0 means the current one.
        /// </summary>
        public void NotifyNoteStarted(int voiceId, float pitch, float velocity, int generation = 0)
        {
            Hold(voiceId, pitch, velocity, generation != 0 ? generation : InstanceGeneration);
            NoteStarted?.Invoke(voiceId, pitch, velocity);
        }

        /// <summary>
        /// A note-off sent by a thread producer: raises <see cref="NoteEnded"/>. If the note was
        /// played again on this instance by the generator, the note-off is sent again from the main
        /// thread, since the producer's may have been scheduled before the restart.
        /// </summary>
        public void NotifyNoteEnded(int voiceId)
        {
            _held.Remove(voiceId);
            _streams.NoteReleased(voiceId, LastStreamFrame);
            if (_restarted.Remove(voiceId) && HasInstance) Send(SynthEvent.NoteOff(ScheduleFrame(), voiceId));
            NoteEnded?.Invoke(voiceId);
        }

        /// <summary>An all-notes-off sent by a thread producer: raises <see cref="AllNotesEnded"/>.</summary>
        public void NotifyAllNotesEnded()
        {
            _held.Clear();
            _streams.Clear();
            if (_restarted.Count > 0 && HasInstance)
            {
                long frame = ScheduleFrame();
                foreach (int id in _restarted) Send(SynthEvent.NoteOff(frame, id));
            }
            _restarted.Clear();
            AllNotesEnded?.Invoke();
        }

        /// <summary>
        /// A parameter set by a thread producer: the target (clamped) and, for a persisted
        /// parameter, the patch take the value, and <see cref="ParameterChanged"/> is raised.
        /// </summary>
        public void NotifyParameterSet(SubtractiveParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            EnsureTargets();
            float v = SubtractiveParameters.Spec(parameter).Clamp(value);
            _targets[p] = v;
            if (_persist[p]) initialPatch.Set(parameter, v);
            Changed(parameter, v);
        }
    }
}
