// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 1; play once, phase 5 plan §5.10, M11).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    [Serializable]
    public struct SequenceNote
    {
        public float start;
        public float duration;
        public float pitch;
        [Range(0f, 1f)] public float velocity;

        public SequenceNote(float start, float duration, float pitch, float velocity)
        {
            this.start = start;
            this.duration = duration;
            this.pitch = pitch;
            this.velocity = velocity;
        }
    }

    [Serializable]
    public struct SequenceParameter
    {
        public float time;
        [Tooltip("The subtractive synthesizer's parameter to set, when no id is given.")]
        public SubtractiveParam parameter;
        public float value;
        [Tooltip("The parameter's id in the instrument played, as patches name it (Filter1Cutoff); empty: the subtractive synthesizer's parameter above.")]
        public string id;

        public SequenceParameter(float time, SubtractiveParam parameter, float value)
        {
            this.time = time;
            this.parameter = parameter;
            this.value = value;
            id = "";
        }

        /// <summary>A change of the parameter an instrument names <paramref name="id"/>, whichever instrument plays.</summary>
        public SequenceParameter(float time, string id, float value)
        {
            this.time = time;
            parameter = default;
            this.value = value;
            this.id = id;
        }
    }

    /// <summary>
    /// Plays a fixed list of timed notes and parameter changes, looped. Event times are absolute
    /// engine frames: the first loop starts at the estimated engine frame plus the generator's
    /// latency (<see cref="SynthGeneratorBase.NextScheduleFrame"/>), and events are sent once they fall within that point plus
    /// <see cref="lookaheadSeconds"/>. Times in seconds from the loop start.
    /// The notes play either note instrument. A parameter change with an id sets the parameter the
    /// instrument played names so, with one warning for an id it does not have; one without names a
    /// parameter of the subtractive synthesizer, and is sent to it only (phase 5, M10).
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Sequence Synth Input")]
    public sealed class SequenceSynthInput : MonoBehaviour
    {
        public NoteSynthGeneratorBase synth;
        [Min(0.1f)] public float loopSeconds = 4f;
        [Tooltip("How far beyond the scheduling point events are sent ahead.")]
        [Min(0f)] public float lookaheadSeconds = 0.1f;
        public List<SequenceNote> notes = DefaultNotes();
        public List<SequenceParameter> parameters = DefaultParameters();
        [Tooltip("Repeat the sequence every loopSeconds; off: play it once (phase 5, M11: the preset bar's Audition).")]
        public bool loop = true;

        enum Kind { NoteOff, Parameter, NoteOn }

        struct Pending
        {
            public long frame;
            public Kind kind;
            public int index;
            public int key;
        }

        readonly List<Pending> _pending = new List<Pending>();
        readonly Dictionary<int, int> _voiceIds = new Dictionary<int, int>();
        int _next;
        int _nextKey;
        long _nextLoopStart = -1;

        /// <summary>Engine frame at which the first loop started; -1 before it is scheduled.</summary>
        public long FirstLoopFrame { get; private set; } = -1;

        int _loopsAppended;
        [NonSerialized] bool _warnedId;

        /// <summary>Played once (<see cref="loop"/> off): every event has been sent.</summary>
        public bool Finished => !loop && _loopsAppended > 0 && _next >= _pending.Count;

        readonly IComparer<Pending> _order = Comparer<Pending>.Create((a, b) =>
            a.frame != b.frame ? a.frame.CompareTo(b.frame) : a.kind.CompareTo(b.kind));

        void OnDisable()
        {
            if (synth != null && _nextLoopStart >= 0) synth.AllNotesOff();
            _pending.Clear();
            _voiceIds.Clear();
            _next = 0;
            _nextLoopStart = -1;
            _loopsAppended = 0;
            _warnedId = false;
            FirstLoopFrame = -1;
        }

        void Update()
        {
            if (synth == null) return;
            // The frame an event sent now is scheduled at, on the generator's input path (phase 3, M7).
            long start = synth.NextScheduleFrame;
            int sampleRate = synth.SampleRate;
            if (start < 0 || sampleRate <= 0) return;

            if (_nextLoopStart < 0)
            {
                _nextLoopStart = start;
                FirstLoopFrame = start;
            }
            long horizon = start + (long)(lookaheadSeconds * sampleRate);
            long loopFrames = Math.Max(1L, (long)Math.Round(loopSeconds * sampleRate));
            while (_nextLoopStart <= horizon && (loop || _loopsAppended == 0))
            {
                AppendLoop(_nextLoopStart, sampleRate);
                _loopsAppended++;
                _nextLoopStart += loopFrames;
            }

            while (_next < _pending.Count && _pending[_next].frame < horizon) Send(_pending[_next++]);
            if (_next > 512)
            {
                _pending.RemoveRange(0, _next);
                _next = 0;
            }
        }

        void AppendLoop(long loopStart, int sampleRate)
        {
            long Frame(float seconds) => loopStart + (long)Math.Round(seconds * sampleRate);
            for (int i = 0; i < notes.Count; i++)
            {
                int key = ++_nextKey;
                _pending.Add(new Pending { frame = Frame(notes[i].start), kind = Kind.NoteOn, index = i, key = key });
                _pending.Add(new Pending { frame = Frame(notes[i].start + notes[i].duration), kind = Kind.NoteOff, index = i, key = key });
            }
            for (int i = 0; i < parameters.Count; i++)
                _pending.Add(new Pending { frame = Frame(parameters[i].time), kind = Kind.Parameter, index = i });
            _pending.Sort(_next, _pending.Count - _next, _order);
        }

        void Send(in Pending p)
        {
            switch (p.kind)
            {
                case Kind.NoteOn:
                {
                    SequenceNote n = notes[p.index];
                    int id = synth.NoteOnAt(n.pitch, n.velocity, p.frame);
                    if (id >= 0) _voiceIds[p.key] = id;
                    break;
                }
                case Kind.NoteOff:
                    if (_voiceIds.TryGetValue(p.key, out int voice))
                    {
                        synth.NoteOffAt(voice, p.frame);
                        _voiceIds.Remove(p.key);
                    }
                    break;
                default:
                {
                    SequenceParameter s = parameters[p.index];
                    if (string.IsNullOrEmpty(s.id))
                    {
                        if (synth is SubtractiveSynthGenerator subtractive) subtractive.SetParameterAt(s.parameter, s.value, p.frame);
                    }
                    else if (synth.ParameterTable.TryFind(s.id, out int parameter)) synth.SetParameterIndexAt(parameter, s.value, p.frame);
                    else if (!_warnedId)
                    {
                        _warnedId = true;
                        Debug.LogWarning($"{name}: the instrument has no parameter \"{s.id}\"; that change of the sequence is not sent.", this);
                    }
                    break;
                }
            }
        }

        /// <summary>
        /// Two bars at 120 bpm: bass, two chords, an arpeggio and a five-note cluster that makes the
        /// eight voices steal. Velocities leave headroom at the default -12 dB: with eight voices
        /// in phase the first version (velocities 0.35 to 0.6) summed past full scale.
        /// </summary>
        static List<SequenceNote> DefaultNotes()
        {
            var list = new List<SequenceNote>();
            float[] bass = { 36, 36, 43, 41, 36, 36, 45, 43 };
            for (int i = 0; i < bass.Length; i++) list.Add(new SequenceNote(0.5f * i, 0.4f, bass[i], 0.4f));
            foreach (float p in new[] { 60f, 64f, 67f }) list.Add(new SequenceNote(0f, 1.5f, p, 0.25f));
            foreach (float p in new[] { 57f, 60f, 64f, 69f }) list.Add(new SequenceNote(2f, 1.5f, p, 0.25f));
            float[] arpeggio = { 72, 76, 79, 84, 79, 76, 72, 76 };
            for (int i = 0; i < arpeggio.Length; i++) list.Add(new SequenceNote(1f + 0.125f * i, 0.1f, arpeggio[i], 0.3f));
            foreach (float p in new[] { 62f, 65f, 69f, 72f, 74f }) list.Add(new SequenceNote(3f, 0.5f, p, 0.2f));
            return list;
        }

        static List<SequenceParameter> DefaultParameters() => new List<SequenceParameter>
        {
            new SequenceParameter(0f, SubtractiveParam.CutoffHz, 1200f),
            new SequenceParameter(0f, SubtractiveParam.Resonance, 0.3f),
            new SequenceParameter(1f, SubtractiveParam.CutoffHz, 3000f),
            new SequenceParameter(2.5f, SubtractiveParam.CutoffHz, 800f),
            new SequenceParameter(2.5f, SubtractiveParam.Resonance, 0.6f),
            new SequenceParameter(3.5f, SubtractiveParam.FilterType, (float)SynthFilterType.LadderLowPass),
            new SequenceParameter(3.9f, SubtractiveParam.FilterType, (float)SynthFilterType.SvfLowPass),
        };
    }
}
