// SPDX-License-Identifier: MIT
// Origin: drawn from SubtractiveTouchSurface (phase 4, M10) and WavetableTouchSurface (phase 5, M15), which held it twice.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Plays a note instrument from a <see cref="TouchPad"/> (phase 4 plan §5.5, D13): every touch is
    /// a voice. A touch starts its note at the generator's <c>StreamFrame</c>, with its first offsets
    /// in force from the first sample, and ends it when it lifts. <see cref="Update"/>, once per
    /// frame, flushes the pad, streams each touch's offsets, then sizes each touch's mark by its
    /// voice's output peak and colours it by the envelope stage. What a touch means (its note, its
    /// offsets) is the derived surface's.
    /// </summary>
    public abstract class NoteTouchSurface : IDisposable
    {
        readonly NoteSynthGeneratorBase _synth;
        readonly TouchPad _pad;
        readonly Dictionary<int, int> _voiceIds = new Dictionary<int, int>();
        readonly VoiceState[] _voices = new VoiceState[EngineLimits.SlotCount];
        /// <summary>Touches whose note started since the last update: their offsets went with the note.</summary>
        readonly HashSet<int> _fresh = new HashSet<int>();

        /// <summary>A mark's size at an output peak of 0 and of 1 (a factor of the pad's mark radius).</summary>
        public Vector2 MarkSizes { get; set; } = new Vector2(0.7f, 2f);
        public Color AttackColour { get; set; } = new Color(1f, 0.55f, 0.15f);
        public Color DecayColour { get; set; } = new Color(1f, 0.85f, 0.25f);
        public Color SustainColour { get; set; } = new Color(0.31f, 0.7f, 1f);
        public Color ReleaseColour { get; set; } = new Color(0.45f, 0.4f, 1f);
        public Color IdleColour { get; set; } = new Color(0.55f, 0.59f, 0.64f);

        public TouchPad Pad => _pad;
        /// <summary>The voice of each touch, by pointer identifier.</summary>
        public IReadOnlyDictionary<int, int> VoiceIds => _voiceIds;

        protected NoteTouchSurface(NoteSynthGeneratorBase synth, TouchPad pad)
        {
            _synth = synth ? synth : throw new ArgumentNullException(nameof(synth));
            _pad = pad ?? throw new ArgumentNullException(nameof(pad));
            _pad.Model.started += OnStarted;
            _pad.Model.ended += OnEnded;
        }

        /// <summary>The note a touch starts (a MIDI note number) and its velocity.</summary>
        protected abstract float StartNote(PadTouch touch, out float velocity);

        /// <summary>Sends a touch's offsets to its voice: when its note starts, then once per frame.</summary>
        protected abstract void Stream(PadTouch touch, int voiceId);

        /// <summary>Before a frame's touches are streamed.</summary>
        protected virtual void BeginUpdate() { }

        /// <summary>A touch's mark was set, from <paramref name="voice"/>, the state of its voice; <paramref name="found"/> is false when no slot holds it.</summary>
        protected virtual void OnMarked(PadTouch touch, bool found, in VoiceState voice, Color colour) { }

        /// <summary>After a frame's marks are set.</summary>
        protected virtual void EndUpdate() { }

        /// <summary>A touch lifted, before its note ends.</summary>
        protected virtual void OnLifted(PadTouch touch) { }

        public virtual void Dispose()
        {
            _pad.Model.started -= OnStarted;
            _pad.Model.ended -= OnEnded;
            var ending = new List<int>(_voiceIds.Values);
            _voiceIds.Clear();
            if (_synth != null) foreach (int id in ending) _synth.NoteOff(id);
        }

        /// <summary>A vertical line per semitone across the pad, the Cs stronger, and one across the middle.</summary>
        protected void ShowGrid(float lowestNote, float semitonesAcross)
        {
            var lines = new List<float>();
            var accents = new List<float>();
            if (semitonesAcross > 0f)
            {
                for (int n = Mathf.CeilToInt(lowestNote); n <= lowestNote + semitonesAcross; n++)
                {
                    float x = (n - lowestNote) / semitonesAcross;
                    lines.Add(x);
                    if (((n % 12) + 12) % 12 == 0) accents.Add(x);
                }
            }
            _pad.SetGrid(lines, new[] { 0.5f }, accents);
        }

        void OnStarted(PadTouch touch)
        {
            float note = Mathf.Clamp(StartNote(touch, out float velocity), 0f, 127f);
            long frame = _synth.StreamFrame;
            int id = frame >= 0 ? _synth.NoteOnAt(note, velocity, frame) : _synth.NoteOn(note, velocity);
            if (id <= 0) return;
            _voiceIds[touch.pointerId] = id;
            _fresh.Add(touch.pointerId);
            Stream(touch, id);
        }

        void OnEnded(PadTouch touch)
        {
            OnLifted(touch);
            if (!_voiceIds.TryGetValue(touch.pointerId, out int id)) return;
            _voiceIds.Remove(touch.pointerId);
            if (!_synth) return; // the instrument went first, as when a scene closes with a touch held
            long frame = _synth.StreamFrame;
            if (frame >= 0) _synth.NoteOffAt(id, frame);
            else _synth.NoteOff(id);
        }

        /// <summary>Once per frame: flushes the pad, streams every touch's offsets, and sets the marks from the voices' state.</summary>
        public void Update()
        {
            _pad.Flush();
            BeginUpdate();
            IReadOnlyList<PadTouch> touches = _pad.Model.Touches;
            for (int i = 0; i < touches.Count; i++)
                if (!_fresh.Contains(touches[i].pointerId) && _voiceIds.TryGetValue(touches[i].pointerId, out int id)) Stream(touches[i], id);
            _fresh.Clear();

            int n = touches.Count > 0 ? _synth.ReadVoices(_voices) : 0;
            for (int i = 0; i < touches.Count; i++)
            {
                PadTouch t = touches[i];
                int slot = -1;
                if (_voiceIds.TryGetValue(t.pointerId, out int id))
                    for (int s = 0; s < n && slot < 0; s++)
                        if (_voices[s].voiceId == id) slot = s;
                VoiceState voice = slot >= 0 ? _voices[slot] : default;
                Color colour = slot >= 0 ? StageColour(voice.stage) : IdleColour;
                _pad.SetMark(t.pointerId, Mathf.Lerp(MarkSizes.x, MarkSizes.y, Mathf.Clamp01(voice.outputPeak)), colour);
                OnMarked(t, slot >= 0, voice, colour);
            }
            EndUpdate();
        }

        Color StageColour(EnvelopeStage stage)
        {
            switch (stage)
            {
                case EnvelopeStage.Attack: return AttackColour;
                case EnvelopeStage.Decay: return DecayColour;
                case EnvelopeStage.Sustain: return SustainColour;
                case EnvelopeStage.Release: return ReleaseColour;
                default: return IdleColour;
            }
        }
    }
}
