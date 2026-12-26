// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.3, M4). Counts per instrument: phase 5, M10.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>How a stream's value reaches the engine (sound phase 6, M6, D10).</summary>
    public enum StreamMode
    {
        /// <summary>The value ramps over the time since the last send: heard one interval late (phase 4).</summary>
        Ramp,
        /// <summary>
        /// The ramp aims at the value expected one interval ahead, by a straight line through the
        /// last two values, clamped to the destination's limits: no delay on a steady movement, an
        /// overshoot on a sudden one.
        /// </summary>
        Predict,
    }

    /// <summary>
    /// The main thread's memory of streams (phase 4 plan §5.3, M4): for each note, its ten latest
    /// offset targets and the schedule frame of each stream's last send; for each global parameter,
    /// the frame of its stream's last send. A stream's ramp is the time since its last send, between
    /// one control block and 50 ms; its first send ramps over 0 when its note starts at the same
    /// frame, otherwise over 10 ms. Allocates only when a note is first seen (entries are pooled).
    /// Main thread only; plain C#, so tests use it without a generator. Its counts are the
    /// subtractive synth's unless given (phase 5, M10: each note instrument has its own).
    /// </summary>
    public sealed class SynthStreams
    {
        public const int MinRampFrames = SubtractiveSynth.ControlBlockFrames;
        public const float MaxRampSeconds = 0.05f;
        public const float FirstRampSeconds = 0.01f;
        /// <summary>A note that is not held and has not been streamed for this long is forgotten.</summary>
        public const float IdleSeconds = 5f;

        /// <summary>What is remembered of one note.</summary>
        public sealed class Note
        {
            public int id;
            /// <summary>The schedule frame of its note-on; -1 when not started here.</summary>
            public long noteOnFrame = -1;
            /// <summary>The schedule frame of its note-off; -1 while held.</summary>
            public long releasedFrame = -1;
            /// <summary>The latest frame anything was sent for it.</summary>
            public long lastActivity = -1;
            public readonly float[] targets;
            public readonly bool[] has;
            public readonly long[] lastSend;
            /// <summary>Absolute values (sound phase 6, M5), by destination index less one: sent again with the note after a reset.</summary>
            public readonly float[] absolute;
            public readonly bool[] hasAbsolute;

            public Note() : this(SubtractiveVoice.OffsetCount) { }

            public Note(int offsetCount) : this(offsetCount, 0) { }

            /// <summary>The macros' amounts follow the destinations' offsets in the first three arrays (<see cref="DestinationAt"/>).</summary>
            public Note(int offsetCount, int macroCount)
            {
                targets = new float[offsetCount + macroCount];
                has = new bool[offsetCount + macroCount];
                lastSend = new long[offsetCount + macroCount];
                absolute = new float[offsetCount];
                hasAbsolute = new bool[offsetCount];
            }

            internal void Clear(int noteId)
            {
                id = noteId;
                noteOnFrame = releasedFrame = lastActivity = -1;
                for (int k = 0; k < targets.Length; k++)
                {
                    targets[k] = 0f;
                    has[k] = false;
                    lastSend[k] = -1;
                }
                for (int k = 0; k < absolute.Length; k++)
                {
                    absolute[k] = 0f;
                    hasAbsolute[k] = false;
                }
            }
        }

        readonly Dictionary<int, Note> _notes = new Dictionary<int, Note>(64);
        readonly Stack<Note> _pool = new Stack<Note>(64);
        readonly long[] _globalLastSend;
        readonly int _offsetCount, _macroCount;
        readonly List<int> _remove = new List<int>(64);

        public SynthStreams() : this(SubtractiveVoice.OffsetCount, SubtractiveParameters.Count) { }

        /// <summary>Streams for an instrument with <paramref name="offsetCount"/> per-voice destinations and <paramref name="parameterCount"/> global parameters.</summary>
        public SynthStreams(int offsetCount, int parameterCount) : this(offsetCount, parameterCount, 0) { }

        /// <summary>As above, for an instrument whose notes also have amounts of their own of <paramref name="macroCount"/> macros.</summary>
        public SynthStreams(int offsetCount, int parameterCount, int macroCount)
        {
            _offsetCount = offsetCount;
            _macroCount = macroCount;
            _globalLastSend = new long[parameterCount];
            for (int p = 0; p < _globalLastSend.Length; p++) _globalLastSend[p] = -1;
        }

        public int Count => _notes.Count;

        /// <summary>What a note remembers: its offsets, then its macros.</summary>
        public int EntryCount => _offsetCount + _macroCount;

        /// <summary>Where a note keeps what it was sent for a destination, a macro's number included (<see cref="VoiceMacros"/>); -1 for one the instrument does not have.</summary>
        public int EntryOf(int destination)
        {
            if (destination >= 1 && destination <= _offsetCount) return destination - 1;
            return VoiceMacros.TryMacro(destination, out int macro) && macro < _macroCount ? _offsetCount + macro : -1;
        }

        /// <summary>The destination number of an entry: the inverse of <see cref="EntryOf"/>.</summary>
        public int DestinationAt(int entry) => entry < _offsetCount ? entry + 1 : VoiceMacros.FirstDestination + entry - _offsetCount;
        public Dictionary<int, Note>.ValueCollection Notes => _notes.Values;

        public bool TryGet(int id, out Note note) => _notes.TryGetValue(id, out note);

        Note GetOrAdd(int id)
        {
            if (_notes.TryGetValue(id, out Note note)) return note;
            note = _pool.Count > 0 ? _pool.Pop() : new Note(_offsetCount, _macroCount);
            note.Clear(id);
            _notes.Add(id, note);
            return note;
        }

        public void NoteStarted(int id, long frame)
        {
            Note n = GetOrAdd(id);
            n.Clear(id);
            n.noteOnFrame = frame;
            n.lastActivity = frame;
        }

        public void NoteReleased(int id, long frame)
        {
            if (!_notes.TryGetValue(id, out Note n)) return;
            n.releasedFrame = frame;
            n.lastActivity = math.max(n.lastActivity, frame);
        }

        public void Forget(int id)
        {
            if (!_notes.TryGetValue(id, out Note n)) return;
            _notes.Remove(id);
            _pool.Push(n);
        }

        /// <summary>What every note was sent for some destinations (the first from 1) is forgotten: they mean something else from now on (phase 8, M13).</summary>
        public void ForgetDestinations(int first, int count)
        {
            foreach (Note n in _notes.Values)
                for (int k = first - 1; k < first - 1 + count && k < _offsetCount; k++)
                {
                    n.targets[k] = n.absolute[k] = 0f;
                    n.has[k] = n.hasAbsolute[k] = false;
                    n.lastSend[k] = -1;
                }
        }

        /// <summary>Every note is forgotten (an all-notes-off); the global streams' memory stays.</summary>
        public void Clear()
        {
            foreach (Note n in _notes.Values) _pool.Push(n);
            _notes.Clear();
        }

        /// <summary>The ramp of a stream sent at <paramref name="frame"/> whose last send was at <paramref name="last"/> (-1: none).</summary>
        public static int StreamRamp(long frame, long last, int sampleRate, bool startsWithNote)
        {
            if (last < 0) return startsWithNote ? 0 : (int)math.round(FirstRampSeconds * sampleRate);
            long max = (long)math.round(MaxRampSeconds * sampleRate);
            return (int)math.clamp(frame - last, MinRampFrames, max);
        }

        /// <summary>Records a stream's send of a note's offset and returns its ramp.</summary>
        public int VoiceStream(int id, ModDestination destination, float target, long frame, int sampleRate) =>
            VoiceStream(id, (int)destination, target, frame, sampleRate);

        /// <summary>Records a stream's send of a note's offset on a destination by index (1 to the count) and returns its ramp.</summary>
        public int VoiceStream(int id, int destination, float target, long frame, int sampleRate) =>
            VoiceStream(id, destination, target, frame, sampleRate, StreamMode.Ramp, out _);

        /// <summary>
        /// Records a stream's send of a note's offset and returns its ramp; <paramref name="send"/>
        /// is the value to send: the target itself (<see cref="StreamMode.Ramp"/>), or the value
        /// predicted one ramp ahead (<see cref="StreamMode.Predict"/>, sound phase 6, M6), not yet
        /// clamped. What is remembered is the target, never the prediction.
        /// </summary>
        public int VoiceStream(int id, int destination, float target, long frame, int sampleRate, StreamMode mode, out float send)
        {
            send = target;
            int k = EntryOf(destination);
            if (k < 0) return 0;
            Note n = GetOrAdd(id);
            int ramp = StreamRamp(frame, n.lastSend[k], sampleRate, n.noteOnFrame == frame);
            if (mode == StreamMode.Predict && n.has[k])
                send = Predict(n.targets[k], n.lastSend[k], target, frame, ramp, sampleRate);
            Record(n, k, target, frame);
            return ramp;
        }

        /// <summary>
        /// The value a stream expects <paramref name="ramp"/> frames after <paramref name="frame"/>
        /// (sound phase 6, D10): on the straight line through the previous value at
        /// <paramref name="previousFrame"/> and this one. The value itself after a first send, a
        /// pause longer than the longest ramp, or a ramp of 0.
        /// </summary>
        public static float Predict(float previous, long previousFrame, float value, long frame, int ramp, int sampleRate)
        {
            long interval = frame - previousFrame;
            long longest = (long)math.round(MaxRampSeconds * sampleRate);
            if (previousFrame < 0 || interval <= 0 || interval > longest || ramp <= 0) return value;
            return value + (value - previous) * (ramp / (float)interval);
        }

        /// <summary>Records a note's absolute value of a destination by index (sound phase 6, M5); NaN forgets it.</summary>
        public void VoiceValue(int id, int destination, float value, long frame)
        {
            int k = destination - 1;
            if (k < 0 || k >= _offsetCount) return;
            Note n = GetOrAdd(id);
            n.absolute[k] = value;
            n.hasAbsolute[k] = !float.IsNaN(value);
            if (frame >= 0) n.lastActivity = math.max(n.lastActivity, frame);
        }

        /// <summary>Records a send of a note's offset that is not a stream (its ramp chosen by the caller).</summary>
        public void VoiceSet(int id, ModDestination destination, float target, long frame) =>
            VoiceSet(id, (int)destination, target, frame);

        /// <summary>Records a send of a note's offset on a destination by index.</summary>
        public void VoiceSet(int id, int destination, float target, long frame)
        {
            int k = EntryOf(destination);
            if (k < 0) return;
            Record(GetOrAdd(id), k, target, frame);
        }

        static void Record(Note n, int k, float target, long frame)
        {
            n.targets[k] = target;
            n.has[k] = true;
            if (frame >= 0)
            {
                n.lastSend[k] = frame;
                n.lastActivity = math.max(n.lastActivity, frame);
            }
        }

        /// <summary>The global streams start again (a new instance, whose frames count from 0): each next send is a first send.</summary>
        public void ForgetGlobalSends()
        {
            for (int p = 0; p < _globalLastSend.Length; p++) _globalLastSend[p] = -1;
        }

        /// <summary>Records a global parameter's stream send and returns its ramp.</summary>
        public int GlobalStream(SubtractiveParam parameter, long frame, int sampleRate) => GlobalStream((int)parameter, frame, sampleRate);

        /// <summary>Records a global parameter's stream send, by index, and returns its ramp.</summary>
        public int GlobalStream(int parameter, long frame, int sampleRate)
        {
            int p = parameter;
            if (p < 0 || p >= _globalLastSend.Length) return 0;
            int ramp = StreamRamp(frame, _globalLastSend[p], sampleRate, false);
            _globalLastSend[p] = frame;
            return ramp;
        }

        /// <summary>Forgets every note not in <paramref name="held"/> (a new instance: the notes released on the last one ended with it).</summary>
        public void ForgetAllBut(ICollection<int> held)
        {
            _remove.Clear();
            foreach (Note n in _notes.Values)
                if (!held.Contains(n.id)) _remove.Add(n.id);
            foreach (int id in _remove) Forget(id);
        }

        /// <summary>Whether a note was released more than <paramref name="releaseFrames"/> before <paramref name="frame"/>: the only case where <see cref="Sweep"/> needs the voices.</summary>
        public bool AnyReleaseDue(long frame, long releaseFrames)
        {
            foreach (Note n in _notes.Values)
                if (n.releasedFrame >= 0 && frame - n.releasedFrame > releaseFrames) return true;
            return false;
        }

        /// <summary>
        /// Forgets the notes whose release has ended, and the notes not held that have been idle for
        /// <see cref="IdleSeconds"/>. A release has ended when the patch's release has had time to end
        /// (<paramref name="releaseFrames"/>) and no slot of <paramref name="voices"/>, the state the
        /// engine published at <paramref name="voicesFrame"/>, still carries the note: a stage factor,
        /// a route or an absolute value may make a note's release longer than the patch's (phase 7).
        /// Without voices the time decides alone.
        /// </summary>
        public void Sweep(long frame, long releaseFrames, int sampleRate, ICollection<int> held,
            ReadOnlySpan<VoiceState> voices = default, long voicesFrame = -1)
        {
            if (_notes.Count == 0 || frame < 0) return;
            long idle = (long)(IdleSeconds * sampleRate);
            _remove.Clear();
            foreach (Note n in _notes.Values)
            {
                bool released = n.releasedFrame >= 0 && frame - n.releasedFrame > releaseFrames &&
                                (voices.Length == 0 || voicesFrame > n.releasedFrame && !Sounds(n.id, voices));
                bool stale = n.releasedFrame < 0 && !held.Contains(n.id) && n.lastActivity >= 0 && frame - n.lastActivity > idle;
                if (released || stale) _remove.Add(n.id);
            }
            foreach (int id in _remove) Forget(id);
        }

        static bool Sounds(int id, ReadOnlySpan<VoiceState> voices)
        {
            for (int v = 0; v < voices.Length; v++)
                if (voices[v].voiceId == id) return true;
            return false;
        }
    }
}
