// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.3, M4). Counts per instrument: phase 5, M10.

using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Unity
{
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

            public Note() : this(SubtractiveVoice.OffsetCount) { }

            public Note(int offsetCount)
            {
                targets = new float[offsetCount];
                has = new bool[offsetCount];
                lastSend = new long[offsetCount];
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
            }
        }

        readonly Dictionary<int, Note> _notes = new Dictionary<int, Note>(64);
        readonly Stack<Note> _pool = new Stack<Note>(64);
        readonly long[] _globalLastSend;
        readonly int _offsetCount;
        readonly List<int> _remove = new List<int>(64);

        public SynthStreams() : this(SubtractiveVoice.OffsetCount, SubtractiveParameters.Count) { }

        /// <summary>Streams for an instrument with <paramref name="offsetCount"/> per-voice destinations and <paramref name="parameterCount"/> global parameters.</summary>
        public SynthStreams(int offsetCount, int parameterCount)
        {
            _offsetCount = offsetCount;
            _globalLastSend = new long[parameterCount];
            for (int p = 0; p < _globalLastSend.Length; p++) _globalLastSend[p] = -1;
        }

        public int Count => _notes.Count;
        public Dictionary<int, Note>.ValueCollection Notes => _notes.Values;

        public bool TryGet(int id, out Note note) => _notes.TryGetValue(id, out note);

        Note GetOrAdd(int id)
        {
            if (_notes.TryGetValue(id, out Note note)) return note;
            note = _pool.Count > 0 ? _pool.Pop() : new Note(_offsetCount);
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
        public int VoiceStream(int id, int destination, float target, long frame, int sampleRate)
        {
            int k = destination - 1;
            if (k < 0 || k >= _offsetCount) return 0;
            Note n = GetOrAdd(id);
            int ramp = StreamRamp(frame, n.lastSend[k], sampleRate, n.noteOnFrame == frame);
            Record(n, k, target, frame);
            return ramp;
        }

        /// <summary>Records a send of a note's offset that is not a stream (its ramp chosen by the caller).</summary>
        public void VoiceSet(int id, ModDestination destination, float target, long frame) =>
            VoiceSet(id, (int)destination, target, frame);

        /// <summary>Records a send of a note's offset on a destination by index.</summary>
        public void VoiceSet(int id, int destination, float target, long frame)
        {
            int k = destination - 1;
            if (k < 0 || k >= _offsetCount) return;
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

        /// <summary>
        /// Forgets the notes whose release has had time to end (released more than
        /// <paramref name="releaseFrames"/> before <paramref name="frame"/>), and the notes not held
        /// that have been idle for <see cref="IdleSeconds"/>.
        /// </summary>
        public void Sweep(long frame, long releaseFrames, int sampleRate, ICollection<int> held)
        {
            if (_notes.Count == 0 || frame < 0) return;
            long idle = (long)(IdleSeconds * sampleRate);
            _remove.Clear();
            foreach (Note n in _notes.Values)
            {
                bool released = n.releasedFrame >= 0 && frame - n.releasedFrame > releaseFrames;
                bool stale = n.releasedFrame < 0 && !held.Contains(n.id) && n.lastActivity >= 0 && frame - n.lastActivity > idle;
                if (released || stale) _remove.Add(n.id);
            }
            foreach (int id in _remove) Forget(id);
        }
    }
}
