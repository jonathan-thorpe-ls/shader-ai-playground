// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.12, M15).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Plays a <see cref="WavetableSynthGenerator"/> from a <see cref="TouchPad"/> (phase 5 plan
    /// §5.12), as <see cref="SynthTouchSurface"/> plays a note instrument: every touch is a voice,
    /// started at the generator's <c>StreamFrame</c> with its first offsets in force from the first
    /// sample and ended when it lifts. Each frame <see cref="Update"/> streams a touch's four offsets
    /// (<see cref="WavetableTouchMapping"/>: pitch and pan from x, the table position from y, level
    /// from speed) and, once its device has reported a pressure (a value under 1; a mouse, and a
    /// touch that reports none, give 1), the pressure as note Y. The marks are sized by the voice's
    /// peak and coloured by its envelope stage, and a <see cref="TouchCycleLayer"/> over the pad
    /// draws, at each touch, the cycle of oscillator 1's table at the position the voice publishes,
    /// so a finger sees the wave it is on. The grid shows a line per semitone and one across the
    /// middle (the patch's position). <see cref="TouchInstrumentSwitch"/> makes one when the
    /// wavetable instrument is chosen.
    /// </summary>
    public sealed class WavetableTouchSurface : IDisposable
    {
        static readonly WavetableDestination[] Destinations =
            { WavetableDestination.Pitch, WavetableDestination.Position, WavetableDestination.Level, WavetableDestination.Pan };

        readonly WavetableSynthGenerator _synth;
        readonly TouchPad _pad;
        readonly TouchCycleLayer _cycles;
        readonly Dictionary<int, int> _voiceIds = new Dictionary<int, int>();
        readonly VoiceState[] _voices = new VoiceState[WavetableSynth.SlotCount];
        /// <summary>Touches whose note started since the last update: their offsets went with the note.</summary>
        readonly HashSet<int> _fresh = new HashSet<int>();
        /// <summary>Touches whose device has reported a pressure: they stream note Y.</summary>
        readonly HashSet<int> _pressured = new HashSet<int>();
        readonly Dictionary<WavetableAsset, float[]> _drawn = new Dictionary<WavetableAsset, float[]>();
        WavetableAsset _shownTable;

        public WavetableTouchMapping Mapping { get; set; }
        /// <summary>A mark's size at an output peak of 0 and of 1 (a factor of the pad's mark radius).</summary>
        public Vector2 MarkSizes { get; set; } = new Vector2(0.7f, 2f);
        public Color AttackColour { get; set; } = new Color(1f, 0.55f, 0.15f);
        public Color DecayColour { get; set; } = new Color(1f, 0.85f, 0.25f);
        public Color SustainColour { get; set; } = new Color(0.31f, 0.7f, 1f);
        public Color ReleaseColour { get; set; } = new Color(0.45f, 0.4f, 1f);
        public Color IdleColour { get; set; } = new Color(0.55f, 0.59f, 0.64f);

        public TouchPad Pad => _pad;
        /// <summary>The layer over the pad that draws each touch's cycle.</summary>
        public TouchCycleLayer Cycles => _cycles;
        /// <summary>The voice of each touch, by pointer identifier.</summary>
        public IReadOnlyDictionary<int, int> VoiceIds => _voiceIds;

        public WavetableTouchSurface(WavetableSynthGenerator synth, TouchPad pad, WavetableTouchMapping mapping)
        {
            _synth = synth ? synth : throw new ArgumentNullException(nameof(synth));
            _pad = pad ?? throw new ArgumentNullException(nameof(pad));
            Mapping = mapping;
            _cycles = new TouchCycleLayer { MarkRadius = pad.markRadius };
            _pad.Add(_cycles);
            _pad.Model.started += OnStarted;
            _pad.Model.ended += OnEnded;
            ShowGrid();
            ShowTable();
        }

        public void Dispose()
        {
            _pad.Model.started -= OnStarted;
            _pad.Model.ended -= OnEnded;
            _cycles.RemoveFromHierarchy();
            var ids = new List<int>(_voiceIds.Values);
            _voiceIds.Clear();
            _pressured.Clear();
            if (_synth != null) foreach (int id in ids) _synth.NoteOff(id);
        }

        /// <summary>A vertical line per semitone across the pad, the Cs stronger, and one across the middle (the patch's position).</summary>
        public void ShowGrid()
        {
            WavetableTouchMapping m = Mapping;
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

        /// <summary>Gives the cycle layer oscillator 1's table, when the patch changed it.</summary>
        void ShowTable()
        {
            WavetableSet set = _synth.tables;
            int index = Mathf.RoundToInt(_synth.GetParameterTarget(WavetableParam.Osc1Table));
            WavetableAsset asset = set != null && index >= 0 && index < set.Count ? set.tables[index] : null;
            if (asset == _shownTable) return;
            _shownTable = asset;
            if (asset == null || !asset.IsValid)
            {
                _cycles.SetFrames(null, 0, 0);
                return;
            }
            if (!_drawn.TryGetValue(asset, out float[] samples))
            {
                samples = WavetableBinding.DrawnSamples(asset);
                _drawn[asset] = samples;
            }
            _cycles.SetFrames(samples, asset.frameCount, WavetableBinding.DrawnFrameLength);
        }

        void OnStarted(PadTouch touch)
        {
            WavetableTouchMapping m = Mapping;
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
            _pressured.Remove(touch.pointerId);
            if (!_voiceIds.TryGetValue(touch.pointerId, out int id)) return;
            _voiceIds.Remove(touch.pointerId);
            if (!_synth) return; // the instrument went first, as when a scene closes with a touch held
            long frame = _synth.StreamFrame;
            if (frame >= 0) _synth.NoteOffAt(id, frame);
            else _synth.NoteOff(id);
        }

        void Stream(PadTouch touch, int id)
        {
            WavetableTouchOffsets o = Mapping.Map(touch);
            _synth.StreamVoiceParameter(id, (int)Destinations[0], o.pitch);
            _synth.StreamVoiceParameter(id, (int)Destinations[1], o.position);
            _synth.StreamVoiceParameter(id, (int)Destinations[2], o.level);
            _synth.StreamVoiceParameter(id, (int)Destinations[3], o.pan);
            if (!Mapping.pressureToNoteY) return;
            if (touch.pressure < 0.999f) _pressured.Add(touch.pointerId);
            if (!_pressured.Contains(touch.pointerId)) return;
            long frame = _synth.StreamFrame;
            if (frame >= 0) _synth.SetNoteExpressionAt(id, NoteExpression.Y, touch.pressure, frame);
            else _synth.SetNoteExpression(id, NoteExpression.Y, touch.pressure);
        }

        /// <summary>Once per frame: flushes the pad, streams every touch's offsets, and sets the marks and cycles from the voices' state.</summary>
        public void Update()
        {
            ShowTable();
            _pad.Flush();
            IReadOnlyList<PadTouch> touches = _pad.Model.Touches;
            for (int i = 0; i < touches.Count; i++)
                if (!_fresh.Contains(touches[i].pointerId) && _voiceIds.TryGetValue(touches[i].pointerId, out int id)) Stream(touches[i], id);
            _fresh.Clear();

            int n = touches.Count > 0 ? _synth.ReadVoices(_voices) : 0;
            _cycles.MarkRadius = _pad.markRadius;
            _cycles.Clear();
            for (int i = 0; i < touches.Count; i++)
            {
                PadTouch t = touches[i];
                float peak = 0f;
                float position = -1f;
                EnvelopeStage stage = EnvelopeStage.Idle;
                if (_voiceIds.TryGetValue(t.pointerId, out int id))
                {
                    for (int s = 0; s < n; s++)
                    {
                        if (_voices[s].voiceId != id) continue;
                        peak = _voices[s].outputPeak;
                        stage = _voices[s].stage;
                        position = _voices[s].position;
                        break;
                    }
                }
                Color colour = StageColour(stage);
                _pad.SetMark(t.pointerId, Mathf.Lerp(MarkSizes.x, MarkSizes.y, Mathf.Clamp01(peak)), colour);
                if (position >= 0f) _cycles.Add(t.position, position, colour);
            }
            _cycles.MarkDirtyRepaint();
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

    /// <summary>
    /// Draws, over a <see cref="TouchPad"/>, one cycle of a wavetable at each of up to
    /// <see cref="TouchPadModel.MaxTouches"/> points (phase 5 plan §5.12): the cycle at a table
    /// position, as <see cref="WavetableView"/> draws its front cycle, centred on the point, wider
    /// than the mark. Takes no pointer. Main thread only.
    /// </summary>
    public sealed class TouchCycleLayer : VisualElement
    {
        public const string UssClassName = "sound-pad-cycles";
        /// <summary>Points drawn per cycle.</summary>
        public const int Points = 64;

        readonly WavetableViewModel _table = new WavetableViewModel();
        readonly Vector2[] _centres = new Vector2[TouchPadModel.MaxTouches];
        readonly float[] _positions = new float[TouchPadModel.MaxTouches];
        readonly Color[] _colours = new Color[TouchPadModel.MaxTouches];
        int _count;

        /// <summary>The pad's mark radius: a cycle is 3 radii wide on each side of its point, 1.2 high.</summary>
        public float MarkRadius { get; set; } = 22f;
        /// <summary>Cycles to draw this frame.</summary>
        public int Count => _count;
        /// <summary>The table position of a cycle to draw.</summary>
        public float PositionAt(int index) => _positions[index];
        /// <summary>Whether a table is set.</summary>
        public bool HasTable => !_table.IsEmpty;

        public TouchCycleLayer()
        {
            AddToClassList(UssClassName);
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += Draw;
        }

        /// <summary>Sets the table (see <see cref="WavetableViewModel.SetFrames"/>).</summary>
        public void SetFrames(float[] samples, int frameCount, int frameLength)
        {
            _table.SetFrames(samples, frameCount, frameLength);
            MarkDirtyRepaint();
        }

        public void Clear() => _count = 0;

        /// <summary>A cycle at <paramref name="padPosition"/> (0..1, y up, as a touch's) of the table at <paramref name="tablePosition"/> (0..1).</summary>
        public void Add(Vector2 padPosition, float tablePosition, Color colour)
        {
            if (_count >= _centres.Length) return;
            _centres[_count] = padPosition;
            _positions[_count] = Mathf.Clamp01(tablePosition);
            _colours[_count] = colour;
            _count++;
        }

        void Draw(MeshGenerationContext context)
        {
            if (_count == 0 || _table.IsEmpty) return;
            Rect area = contentRect;
            if (area.width < 1f || area.height < 1f) return;
            Painter2D p = context.painter2D;
            float halfWidth = 3f * MarkRadius, halfHeight = 1.2f * MarkRadius;
            p.lineWidth = 2f;
            p.lineJoin = LineJoin.Round;
            for (int k = 0; k < _count; k++)
            {
                Vector2 c = new Vector2(_centres[k].x * area.width, (1f - _centres[k].y) * area.height);
                Color colour = _colours[k];
                p.strokeColor = new Color(colour.r, colour.g, colour.b, 0.8f);
                p.BeginPath();
                for (int j = 0; j < Points; j++)
                {
                    float phase = j / (float)(Points - 1);
                    float v = Mathf.Clamp(_table.Sample(_positions[k], phase), -1f, 1f);
                    var point = new Vector2(c.x - halfWidth + 2f * halfWidth * phase, c.y - halfHeight * v);
                    if (j == 0) p.MoveTo(point);
                    else p.LineTo(point);
                }
                p.Stroke();
            }
        }
    }
}
