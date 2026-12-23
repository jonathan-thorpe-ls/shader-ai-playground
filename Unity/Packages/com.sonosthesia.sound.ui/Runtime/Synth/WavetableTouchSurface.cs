// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.12, M15).

using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// A <see cref="NoteTouchSurface"/> for a <see cref="WavetableSynthGenerator"/> (phase 5 plan
    /// §5.12). Each frame it streams a touch's four offsets (<see cref="WavetableTouchMapping"/>:
    /// pitch and pan from x, the table position from y, level from speed) and, once its device has
    /// reported a pressure (a value under 1; a mouse, and a touch that reports none, give 1), the
    /// pressure as note Y. A <see cref="TouchCycleLayer"/> over the pad draws, at each touch, the
    /// cycle of oscillator 1's table at the position the voice publishes, so a finger sees the wave
    /// it is on. The line across the middle of the pad is the patch's position.
    /// <see cref="TouchInstrumentSwitch"/> makes one when the wavetable instrument is chosen.
    /// </summary>
    public sealed class WavetableTouchSurface : NoteTouchSurface
    {
        readonly WavetableSynthGenerator _synth;
        readonly TouchCycleLayer _cycles;
        /// <summary>Touches whose device has reported a pressure: they stream note Y.</summary>
        readonly HashSet<int> _pressured = new HashSet<int>();
        readonly Dictionary<WavetableAsset, float[]> _drawn = new Dictionary<WavetableAsset, float[]>();
        WavetableAsset _shownTable;

        public WavetableTouchMapping Mapping { get; set; }
        /// <summary>The layer over the pad that draws each touch's cycle.</summary>
        public TouchCycleLayer Cycles => _cycles;

        public WavetableTouchSurface(WavetableSynthGenerator synth, TouchPad pad, WavetableTouchMapping mapping) : base(synth, pad)
        {
            _synth = synth;
            Mapping = mapping;
            _cycles = new TouchCycleLayer { MarkRadius = pad.markRadius };
            pad.Add(_cycles);
            ShowGrid();
            ShowTable();
        }

        public override void Dispose()
        {
            _cycles.RemoveFromHierarchy();
            _pressured.Clear();
            base.Dispose();
        }

        /// <summary>The pad's grid for the mapping, to call again when it changed.</summary>
        public void ShowGrid() => ShowGrid(Mapping.lowestNote, Mapping.semitonesAcross);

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

        protected override float StartNote(PadTouch touch, out float velocity)
        {
            velocity = Mapping.velocity;
            return Mapping.StartNote(touch.startPosition);
        }

        protected override void OnLifted(PadTouch touch) => _pressured.Remove(touch.pointerId);

        protected override void Stream(PadTouch touch, int voiceId)
        {
            WavetableTouchOffsets o = Mapping.Map(touch);
            _synth.StreamVoiceParameter(voiceId, WavetableDestination.Pitch, o.pitch);
            _synth.StreamVoiceParameter(voiceId, WavetableDestination.Position, o.position);
            _synth.StreamVoiceParameter(voiceId, WavetableDestination.Level, o.level);
            _synth.StreamVoiceParameter(voiceId, WavetableDestination.Pan, o.pan);
            if (!Mapping.pressureToNoteY) return;
            if (touch.pressure < 0.999f) _pressured.Add(touch.pointerId);
            if (!_pressured.Contains(touch.pointerId)) return;
            long frame = _synth.StreamFrame;
            if (frame >= 0) _synth.SetNoteExpressionAt(voiceId, NoteExpression.Y, touch.pressure, frame);
            else _synth.SetNoteExpression(voiceId, NoteExpression.Y, touch.pressure);
        }

        protected override void BeginUpdate()
        {
            ShowTable();
            _cycles.MarkRadius = Pad.markRadius;
            _cycles.ClearCycles();
        }

        protected override void OnMarked(PadTouch touch, bool found, in VoiceState voice, Color colour)
        {
            if (found) _cycles.Add(touch.position, voice.position, colour);
        }

        protected override void EndUpdate() => _cycles.MarkDirtyRepaint();
    }
}
