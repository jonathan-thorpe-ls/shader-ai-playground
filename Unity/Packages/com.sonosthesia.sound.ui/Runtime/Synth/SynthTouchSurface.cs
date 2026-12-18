// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5, M10).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Plays a <see cref="NoteSynthGeneratorBase"/> (since phase 5, M10, either note instrument) from a <see cref="TouchPad"/> (phase 4 plan
    /// §5.5, D13): every touch is a voice. A touch starts its note at the generator's
    /// <c>StreamFrame</c>, with its first offsets in force from the first sample, and ends it when
    /// it lifts. <see cref="Update"/>, once per frame, flushes the pad and streams each touch's
    /// four offsets (<see cref="SynthTouchMapping"/>: pitch and pan from x, cutoff from y, level
    /// from speed), then sizes each touch's mark by its voice's output peak and colours it by
    /// the envelope stage. The pad's grid shows a line per semitone, the Cs stronger.
    /// <see cref="SubtractiveSynthPanel"/> makes one when its document has a pad named
    /// <c>pad</c>.
    /// </summary>
    public sealed class SynthTouchSurface : IDisposable
    {
        static readonly ModDestination[] Destinations = { ModDestination.Pitch, ModDestination.Cutoff, ModDestination.Level, ModDestination.Pan };

        readonly NoteSynthGeneratorBase _synth;
        /// <summary>The instrument's destinations for <see cref="Destinations"/>; 0 where it has none, which is not sent.</summary>
        readonly int[] _destinations = new int[4];
        readonly TouchPad _pad;
        readonly Dictionary<int, int> _voiceIds = new Dictionary<int, int>();
        readonly VoiceState[] _voices = new VoiceState[SubtractiveSynth.SlotCount];
        readonly List<int> _ending = new List<int>();
        /// <summary>Touches whose note started since the last update: their offsets went with the note.</summary>
        readonly HashSet<int> _fresh = new HashSet<int>();

        public SynthTouchMapping Mapping { get; set; }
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

        public SynthTouchSurface(NoteSynthGeneratorBase synth, TouchPad pad, SynthTouchMapping mapping)
        {
            _synth = synth ? synth : throw new ArgumentNullException(nameof(synth));
            for (int i = 0; i < Destinations.Length; i++) _destinations[i] = synth.VoiceDestination(Destinations[i]);
            _pad = pad ?? throw new ArgumentNullException(nameof(pad));
            Mapping = mapping;
            _pad.Model.started += OnStarted;
            _pad.Model.ended += OnEnded;
            ShowGrid();
        }

        public void Dispose()
        {
            _pad.Model.started -= OnStarted;
            _pad.Model.ended -= OnEnded;
            _ending.Clear();
            _ending.AddRange(_voiceIds.Values);
            _voiceIds.Clear();
            if (_synth != null) foreach (int id in _ending) _synth.NoteOff(id);
        }

        /// <summary>A vertical line per semitone across the pad, the Cs stronger, and one across the middle (the patch's cutoff).</summary>
        public void ShowGrid()
        {
            SynthTouchMapping m = Mapping;
            var lines = new List<float>();
            var accents = new List<float>();
            if (m.semitonesAcross > 0f)
            {
                for (int n = Mathf.CeilToInt(m.lowestNote); n <= m.lowestNote + m.semitonesAcross; n++)
                {
                    float x = (n - m.lowestNote) / m.semitonesAcross;
                    lines.Add(x);
                    if (((n % 12) + 12) % 12 == 0) accents.Add(x);
                }
            }
            _pad.SetGrid(lines, new[] { 0.5f }, accents);
        }

        void OnStarted(PadTouch touch)
        {
            SynthTouchMapping m = Mapping;
            float note = Mathf.Clamp(m.StartNote(touch.startPosition), 0f, 127f);
            long frame = _synth.StreamFrame;
            int id = frame >= 0 ? _synth.NoteOnAt(note, m.velocity, frame) : _synth.NoteOn(note, m.velocity);
            if (id <= 0) return;
            _voiceIds[touch.pointerId] = id;
            _fresh.Add(touch.pointerId);
            Stream(touch, id);
        }

        void OnEnded(PadTouch touch)
        {
            if (!_voiceIds.TryGetValue(touch.pointerId, out int id)) return;
            _voiceIds.Remove(touch.pointerId);
            long frame = _synth.StreamFrame;
            if (frame >= 0) _synth.NoteOffAt(id, frame);
            else _synth.NoteOff(id);
        }

        void Stream(PadTouch touch, int id)
        {
            TouchOffsets o = Mapping.Map(touch);
            StreamOne(id, 0, o.pitch);
            StreamOne(id, 1, o.cutoff);
            StreamOne(id, 2, o.level);
            StreamOne(id, 3, o.pan);
        }

        void StreamOne(int id, int k, float value)
        {
            if (_destinations[k] > 0) _synth.StreamVoiceParameter(id, _destinations[k], value);
        }

        /// <summary>Once per frame: flushes the pad, streams every touch's offsets, and sets the marks from the voices' state.</summary>
        public void Update()
        {
            _pad.Flush();
            IReadOnlyList<PadTouch> touches = _pad.Model.Touches;
            for (int i = 0; i < touches.Count; i++)
                if (!_fresh.Contains(touches[i].pointerId) && _voiceIds.TryGetValue(touches[i].pointerId, out int id)) Stream(touches[i], id);
            _fresh.Clear();

            int n = touches.Count > 0 ? _synth.ReadVoices(_voices) : 0;
            for (int i = 0; i < touches.Count; i++)
            {
                PadTouch t = touches[i];
                float peak = 0f;
                EnvelopeStage stage = EnvelopeStage.Idle;
                if (_voiceIds.TryGetValue(t.pointerId, out int id))
                {
                    for (int s = 0; s < n; s++)
                    {
                        if (_voices[s].voiceId != id) continue;
                        peak = _voices[s].outputPeak;
                        stage = _voices[s].stage;
                        break;
                    }
                }
                _pad.SetMark(t.pointerId, Mathf.Lerp(MarkSizes.x, MarkSizes.y, Mathf.Clamp01(peak)), StageColour(stage));
            }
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
