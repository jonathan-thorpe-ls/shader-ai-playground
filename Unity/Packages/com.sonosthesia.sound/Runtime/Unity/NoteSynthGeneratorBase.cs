// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.9, M10): extracted from SubtractiveSynthGenerator.cs,
// unchanged in behaviour, so the subtractive and the wavetable synthesizers share their notes.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// The controls every note instrument has, in the words the inputs use (phase 5 plan §5.9):
    /// the pitch bend (an amount -1..1 of a range), the modulation wheel (0..1), the master gain in
    /// decibels (MIDI's CC 7) and the brightness (a cutoff in hertz, MIDI's CC 74).
    /// </summary>
    public enum PerformanceControl
    {
        Bend,
        ModWheel,
        GainDb,
        Brightness,
    }

    /// <summary>
    /// What every note instrument's generator shares (phase 5 plan §5.9, M10), extracted from
    /// <see cref="SubtractiveSynthGenerator"/>: notes and their identifiers, expressions, per-voice
    /// offsets and their streams by destination index, the notes held and their resend after a
    /// reset, <see cref="ReadVoices(VoiceState[])"/>, the note events, and the performance
    /// controls (bend, wheel, gain, brightness) mapped to the instrument's parameters. The inputs
    /// (keyboards, sequences, MIDI, the touch surface, <see cref="NoteSynthState"/>) take this type, so
    /// they play either instrument. An instrument names its destinations' count and limits, its
    /// release time and its parameters. Every method is safe to call without a generator instance.
    /// </summary>
    public abstract class NoteSynthGeneratorBase : SynthGeneratorBase
    {
        /// <summary>A note started and not ended, kept on the main thread to play again after a reset (phase 3 plan §5.6, M12).</summary>
        struct HeldNote
        {
            public float pitch, velocity, x, y;
            public bool hasX, hasY;
            /// <summary>The instance (link generation) the note was last sent to.</summary>
            public int generation;
        }

        readonly Dictionary<int, HeldNote> _held = new Dictionary<int, HeldNote>(64);
        SynthStreams _streams;
        readonly List<int> _restartIds = new List<int>(64);
        /// <summary>Notes played again on the current instance; a thread producer's note-off for one is sent again from here.</summary>
        readonly HashSet<int> _restarted = new HashSet<int>();
        bool _restartPending;
        VoiceState[] _sweepVoices;

        /// <summary>A note was started: voice identifier, pitch, velocity.</summary>
        public event Action<int, float, float> NoteStarted;
        /// <summary>A note-off was sent for this voice identifier.</summary>
        public event Action<int> NoteEnded;
        /// <summary>An all-notes-off was sent.</summary>
        public event Action AllNotesEnded;
        /// <summary>A performance control's target changed, whichever input changed it.</summary>
        public event Action<PerformanceControl> PerformanceChanged;

        // What the instrument names.

        /// <summary>The instrument's per-voice destinations, the first (index 1) to the last; index 0 is none.</summary>
        public abstract int VoiceDestinationCount { get; }
        /// <summary>The limits of a note's offset on a destination (1 to <see cref="VoiceDestinationCount"/>), in its real unit.</summary>
        public abstract void VoiceOffsetLimits(int destination, out float min, out float max);
        /// <summary>A note's absolute value of a destination clamped to what it may be, in the unit of the parameter it replaces (sound phase 6, M5).</summary>
        public abstract float ClampVoiceValue(int destination, float value);
        /// <summary>The instrument's global parameters: their numbers, which <see cref="SetParameterIndex"/> takes, and their ids.</summary>
        public abstract ParamTable ParameterTable { get; }
        public int ParameterCount => ParameterTable.Count;
        /// <summary>The patch's release time now, in seconds: a released note's streams are remembered at least that long, and until its voice ends.</summary>
        protected abstract float ReleaseSeconds { get; }
        /// <summary>The voice slots the engine has, so a reader can size its array for <see cref="ReadVoices(VoiceState[])"/>.</summary>
        public abstract int SlotCount { get; }

        /// <summary>
        /// The instrument's destination for one of the subtractive voice's (the vocabulary the touch
        /// surface and other inputs use: pitch in semitones, cutoff in octaves, level, pan); 0 when
        /// it has none.
        /// </summary>
        public abstract int VoiceDestination(ModDestination destination);

        /// <summary>
        /// The parameter and its clamped target for a performance control: <paramref name="value"/> is
        /// an amount -1..1 for the bend (<paramref name="bendRangeSemitones"/> is the input's range,
        /// used by an instrument without a bend range of its own), 0..1 for the wheel, decibels for
        /// the gain, hertz for the brightness. False when the instrument has no such control. Plain
        /// C#, safe on any thread.
        /// </summary>
        public abstract bool MapPerformance(PerformanceControl control, float value, float bendRangeSemitones,
            out int parameter, out float target);

        /// <summary>A performance control's current target in the words of <see cref="MapPerformance"/>.</summary>
        public abstract float GetPerformance(PerformanceControl control, float bendRangeSemitones);

        /// <summary>Sets a global parameter by its index (clamped), as the instrument's typed setter does.</summary>
        public abstract void SetParameterIndex(int parameter, float value);

        /// <summary><see cref="SetParameterIndex"/> at an engine frame; a negative one means now plus the latency.</summary>
        public abstract void SetParameterIndexAt(int parameter, float value, long engineFrame);

        /// <summary>A parameter set by a thread producer, by its index: target, patch and C# events as <see cref="SetParameterIndex"/>, nothing sent.</summary>
        public abstract void NotifyParameterIndexSet(int parameter, float value);

        /// <summary>Sets a performance control (see <see cref="MapPerformance"/>); nothing when the instrument has none.</summary>
        public void SetPerformance(PerformanceControl control, float value, float bendRangeSemitones = 2f)
        {
            if (MapPerformance(control, value, bendRangeSemitones, out int parameter, out float target)) SetParameterIndex(parameter, target);
        }

        /// <summary>The instrument calls this when a parameter that is a performance control changed.</summary>
        protected void RaisePerformanceChanged(PerformanceControl control) => PerformanceChanged?.Invoke(control);

        /// <summary>Each note's offsets and each stream's last send (phase 4 plan §5.3, M4).</summary>
        protected SynthStreams Streams => _streams ??= new SynthStreams(VoiceDestinationCount, ParameterCount, math.min(MacroCount, VoiceMacros.Capacity));

        /// <summary>The instrument's <c>CreateInstance</c> calls this: the global streams start again and held notes wait to be played again.</summary>
        protected void BeginNoteInstance()
        {
            Streams.ForgetGlobalSends();
            Streams.ForgetAllBut(_held.Keys);
            _restarted.Clear();
            _restartPending = _held.Count > 0;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _held.Clear();
            Streams.Clear();
            _restarted.Clear();
            _restartPending = false;
        }

        /// <summary>
        /// After a new instance starts, plays the held notes again once its schedule frame is known
        /// (M12). Forgets the streams of notes whose release has ended (phase 4, M4): the voices are
        /// read only when a note was released longer ago than the patch's release (phase 7).
        /// </summary>
        protected virtual void Update()
        {
            if (_restartPending && HasInstance) RestartHeldNotes();
            if (Streams.Count > 0)
            {
                long frame = StreamFrame;
                if (frame >= 0)
                {
                    long releaseFrames = (long)math.ceil((ReleaseSeconds + 0.1f) * StreamSampleRate);
                    int voices = 0;
                    long voicesFrame = -1;
                    if (Streams.AnyReleaseDue(frame, releaseFrames))
                        voices = ReadVoices(_sweepVoices ??= new VoiceState[SlotCount], out voicesFrame);
                    Streams.Sweep(frame, releaseFrames, StreamSampleRate, _held.Keys, new ReadOnlySpan<VoiceState>(_sweepVoices, 0, voices), voicesFrame);
                }
            }
        }

        /// <summary>Notes held now (started and not ended), on any input path.</summary>
        public int HeldNoteCount => _held.Count;

        /// <summary>Notes played again after a new instance started, since the component was created.</summary>
        public long RestartedNotes { get; private set; }

        static SynthEvent VoiceEvent(long time, int voiceId, int destination, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = voiceId, parameter = destination, value0 = value, value1 = rampFrames };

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
            int count = VoiceDestinationCount, entries = Streams.EntryCount;
            foreach (int id in _restartIds)
            {
                HeldNote n = _held[id];
                if (!Send(SynthEvent.NoteOn(frame, id, n.pitch, n.velocity))) continue;
                if (n.hasX) Send(SynthEvent.Expression(frame, id, NoteExpression.X, n.x));
                if (n.hasY) Send(SynthEvent.Expression(frame, id, NoteExpression.Y, n.y));
                // Its offsets come back with it, in force from its first sample (phase 4 plan §5.3), and
                // its absolute values (sound phase 6, M5).
                if (Streams.TryGet(id, out SynthStreams.Note s))
                {
                    s.noteOnFrame = frame;
                    for (int k = 0; k < entries; k++)
                    {
                        if (k < count && s.hasAbsolute[k]) Send(SynthEvent.VoiceValue(frame, id, k + 1, s.absolute[k], 0));
                        if (!s.has[k]) continue;
                        Send(VoiceEvent(frame, id, Streams.DestinationAt(k), s.targets[k], 0));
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

        /// <summary>Copies the state of every note slot as of the latest block. Returns the count; 0 without an instance.</summary>
        public int ReadVoices(VoiceState[] destination) => ReadVoices(destination, out _);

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
            Streams.NoteStarted(id, engineFrame);
            NoteStarted?.Invoke(id, pitch, velocity);
            return id;
        }

        /// <summary>
        /// A note sent with its shape (sound phase 6, M7, D5): the note-on, then each offset at the
        /// same frame with a ramp of 0, so the shape is in force from the note's first sample. The
        /// offsets are remembered as any other (sent again after a reset). Allocates nothing.
        /// </summary>
        /// <param name="arrivalTicks">When the input happened, as a Profiler timestamp; 0 for now.</param>
        public int NoteOn(float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape, long arrivalTicks = 0) =>
            HasInstance ? NoteOnAt(pitch, velocity, ScheduleFrame(arrivalTicks), shape) : -1;

        /// <summary>A note sent with its shape at an engine frame (sound phase 6, M7, D5).</summary>
        public int NoteOnAt(float pitch, float velocity, long engineFrame, ReadOnlySpan<VoiceOffset> shape)
        {
            int id = NoteOnAt(pitch, velocity, engineFrame);
            if (id < 0) return id;
            SendOffsets(id, engineFrame, shape);
            return id;
        }

        /// <summary>
        /// A note-off sent with its release (sound phase 6, M7): each offset at the note-off's frame
        /// with a ramp of 0, then the note-off, so the release takes them from its first update
        /// (a stage factor of the release, for example). Without an instance only the note-off acts.
        /// </summary>
        public void NoteOff(int voiceId, ReadOnlySpan<VoiceOffset> release, long arrivalTicks = 0)
        {
            if (HasInstance) NoteOffAt(voiceId, ScheduleFrame(arrivalTicks), release);
            else NoteOff(voiceId, arrivalTicks);
        }

        /// <summary>A note-off at an engine frame, after its release's offsets at the same frame (sound phase 6, M7).</summary>
        public void NoteOffAt(int voiceId, long engineFrame, ReadOnlySpan<VoiceOffset> release)
        {
            SendOffsets(voiceId, engineFrame, release);
            NoteOffAt(voiceId, engineFrame);
        }

        void SendOffsets(int voiceId, long engineFrame, ReadOnlySpan<VoiceOffset> offsets)
        {
            for (int i = 0; i < offsets.Length; i++)
            {
                int d = offsets[i].destination;
                float value = ClampOffset(d, offsets[i].value);
                Streams.VoiceSet(voiceId, d, value, engineFrame);
                if (HasInstance) Send(VoiceEvent(engineFrame, voiceId, d, value, 0));
            }
        }

        /// <summary>Without an instance (during a reset) the note is only forgotten, so it is not played again.</summary>
        public void NoteOff(int voiceId, long arrivalTicks = 0)
        {
            if (HasInstance) NoteOffAt(voiceId, ScheduleFrame(arrivalTicks));
            else
            {
                Streams.Forget(voiceId);
                if (_held.Remove(voiceId)) NoteEnded?.Invoke(voiceId);
            }
        }

        public void NoteOffAt(int voiceId, long engineFrame)
        {
            bool held = _held.Remove(voiceId);
            _restarted.Remove(voiceId);
            Streams.NoteReleased(voiceId, engineFrame);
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
            Streams.Clear();
            _restarted.Clear();
            if ((HasInstance && Send(SynthEvent.AllNotesOff(ScheduleFrame()))) || held) AllNotesEnded?.Invoke();
        }

        // Streams and time offsets (phase 4 plan §5.3, M4), by destination index (phase 5, M10).

        /// <summary>The ramp of <see cref="SetVoiceParameter(int, int, float)"/>: 10 ms.</summary>
        public const float DefaultVoiceRampSeconds = 0.01f;

        /// <summary>Moves one note's offset on a destination (1 to <see cref="VoiceDestinationCount"/>), in real units, over 10 ms.</summary>
        public void SetVoiceParameter(int voiceId, int destination, float value)
        {
            if (!HasInstance)
            {
                Streams.VoiceSet(voiceId, destination, ClampOffset(destination, value), -1);
                return;
            }
            long frame = ScheduleFrame();
            int rate = StreamSampleRate > 0 ? StreamSampleRate : SampleRate;
            SetVoiceParameterAt(voiceId, destination, value, frame, (int)math.round(DefaultVoiceRampSeconds * math.max(rate, 0)));
        }

        /// <summary>Moves one note's offset from an engine frame over a ramp in frames (rounded up to whole 32-frame updates; 0: at once).</summary>
        public void SetVoiceParameterAt(int voiceId, int destination, float value, long engineFrame, int rampFrames)
        {
            value = ClampOffset(destination, value);
            Streams.VoiceSet(voiceId, destination, value, engineFrame);
            if (HasInstance) Send(VoiceEvent(engineFrame, voiceId, destination, value, math.max(0, rampFrames)));
        }

        /// <summary>
        /// How <see cref="StreamVoiceParameter(int, int, float)"/> sends (sound phase 6, M6):
        /// <see cref="StreamMode.Ramp"/> by default, as before.
        /// </summary>
        public StreamMode VoiceStreamMode { get; set; } = StreamMode.Ramp;

        /// <summary>
        /// A stream of one note's offset: call once per frame. The target is sent at
        /// <see cref="SynthGeneratorBase.StreamFrame"/> and ramps over the time since this stream's
        /// last send, one control block to 50 ms; its first send ramps over 0 when the note started
        /// at the same frame, otherwise over 10 ms (phase 4 plan §5.3, D2). No C# event is raised.
        /// In <see cref="VoiceStreamMode"/>.
        /// </summary>
        public void StreamVoiceParameter(int voiceId, int destination, float value) =>
            StreamVoiceParameter(voiceId, destination, value, VoiceStreamMode);

        /// <summary>
        /// A stream of one note's offset in a given mode (sound phase 6, M6, D10): with
        /// <see cref="StreamMode.Predict"/>, each send aims at the value expected one ramp ahead, on
        /// the line through the stream's last two values, clamped to the destination's limits.
        /// </summary>
        public void StreamVoiceParameter(int voiceId, int destination, float value, StreamMode mode)
        {
            value = ClampOffset(destination, value);
            long frame = StreamFrame;
            if (frame < 0)
            {
                Streams.VoiceSet(voiceId, destination, value, -1);
                return;
            }
            int ramp = Streams.VoiceStream(voiceId, destination, value, frame, StreamSampleRate, mode, out float send);
            Send(VoiceEvent(frame, voiceId, destination, mode == StreamMode.Predict ? ClampOffset(destination, send) : value, ramp));
        }

        // Macros per voice (Virtual Instrument phase 4 plan §5.2, M4).

        /// <summary>
        /// The destination number of one note's own amount of macro <paramref name="macro"/> (0-based),
        /// for every method here that moves an offset, and for a <see cref="VoiceOffset"/>; 0 when the
        /// instrument has no such macro. The amount, −2..2, is added to the macro all notes share, and the
        /// sum is held within −1..1. It does not reach what all notes share: a free modulator's rate, an
        /// output slot, an envelope point that follows a macro.
        /// </summary>
        public int VoiceMacroDestination(int macro) =>
            (uint)macro < (uint)math.min(MacroCount, VoiceMacros.Capacity) ? VoiceMacros.FirstDestination + macro : 0;

        /// <summary>Moves one note's own amount of a macro over 10 ms.</summary>
        public void SetVoiceMacro(int voiceId, int macro, float amount)
        {
            int d = VoiceMacroDestination(macro);
            if (d != 0) SetVoiceParameter(voiceId, d, amount);
        }

        /// <summary>A stream of one note's own amount of a macro: call it once per frame.</summary>
        public void StreamVoiceMacro(int voiceId, int macro, float amount)
        {
            int d = VoiceMacroDestination(macro);
            if (d != 0) StreamVoiceParameter(voiceId, d, amount);
        }

        /// <summary>The amount of a macro remembered for a note; false when it has none of its own.</summary>
        public bool TryGetVoiceMacro(int voiceId, int macro, out float amount) => TryGetVoiceOffset(voiceId, VoiceMacroDestination(macro), out amount);

        // Absolute values (sound phase 6, M5, D9).

        /// <summary>
        /// Gives one note its own base value of a destination (1 to <see cref="VoiceDestinationCount"/>),
        /// in the unit of the parameter it replaces, in place of the patch's, over 10 ms; routes
        /// and offsets still add to it. Remembered, and sent again with the note after a reset.
        /// </summary>
        public void SetVoiceValue(int voiceId, int destination, float value)
        {
            int rate = StreamSampleRate > 0 ? StreamSampleRate : SampleRate;
            long frame = HasInstance ? ScheduleFrame() : -1;
            SetVoiceValueAt(voiceId, destination, value, frame, (int)math.round(DefaultVoiceRampSeconds * math.max(rate, 0)));
        }

        /// <summary>One note's own base value of a destination from an engine frame over a ramp in frames (0: at the next update).</summary>
        public void SetVoiceValueAt(int voiceId, int destination, float value, long engineFrame, int rampFrames)
        {
            if (destination < 1 || destination > VoiceDestinationCount) return;
            value = ClampVoiceValue(destination, value);
            Streams.VoiceValue(voiceId, destination, value, engineFrame);
            if (HasInstance && engineFrame >= 0) Send(SynthEvent.VoiceValue(engineFrame, voiceId, destination, value, math.max(0, rampFrames)));
        }

        /// <summary>One note returns to the patch's value of a destination (sound phase 6, M5).</summary>
        public void ClearVoiceValue(int voiceId, int destination) =>
            ClearVoiceValueAt(voiceId, destination, HasInstance ? ScheduleFrame() : -1);

        /// <summary>One note returns to the patch's value of a destination from an engine frame.</summary>
        public void ClearVoiceValueAt(int voiceId, int destination, long engineFrame)
        {
            if (destination < 1 || destination > VoiceDestinationCount) return;
            Streams.VoiceValue(voiceId, destination, float.NaN, engineFrame);
            if (HasInstance && engineFrame >= 0) Send(SynthEvent.ClearVoiceValue(engineFrame, voiceId, destination));
        }

        /// <summary>The absolute value remembered for a note, for tests and followers; false when it follows the patch.</summary>
        public bool TryGetVoiceValue(int voiceId, int destination, out float value)
        {
            value = 0f;
            int k = destination - 1;
            if (k < 0 || k >= VoiceDestinationCount || !Streams.TryGet(voiceId, out SynthStreams.Note n) || !n.hasAbsolute[k]) return false;
            value = n.absolute[k];
            return true;
        }

        /// <summary>The offset clamped to the destination's limits (unchanged for an unknown destination, which the engine ignores).</summary>
        protected float ClampOffset(int destination, float value)
        {
            if (VoiceMacros.TryMacro(destination, out _)) return math.isfinite(value) ? math.clamp(value, -VoiceMacros.Limit, VoiceMacros.Limit) : 0f;
            if (destination < 1 || destination > VoiceDestinationCount) return value;
            VoiceOffsetLimits(destination, out float min, out float max);
            return math.clamp(value, min, max);
        }

        /// <summary>The offsets remembered for a note (its latest targets), for tests and followers; false when none.</summary>
        public bool TryGetVoiceOffset(int voiceId, int destination, out float value)
        {
            value = 0f;
            int k = Streams.EntryOf(destination);
            if (k < 0 || !Streams.TryGet(voiceId, out SynthStreams.Note n) || !n.has[k]) return false;
            value = n.targets[k];
            return true;
        }

        /// <summary>Notes the generator remembers streams or offsets for.</summary>
        public int StreamedNoteCount => Streams.Count;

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
            Streams.NoteReleased(voiceId, LastStreamFrame);
            if (_restarted.Remove(voiceId) && HasInstance) Send(SynthEvent.NoteOff(ScheduleFrame(), voiceId));
            NoteEnded?.Invoke(voiceId);
        }

        /// <summary>An all-notes-off sent by a thread producer: raises <see cref="AllNotesEnded"/>.</summary>
        public void NotifyAllNotesEnded()
        {
            _held.Clear();
            Streams.Clear();
            if (_restarted.Count > 0 && HasInstance)
            {
                long frame = ScheduleFrame();
                foreach (int id in _restarted) Send(SynthEvent.NoteOff(frame, id));
            }
            _restarted.Clear();
            AllNotesEnded?.Invoke();
        }
    }
}
