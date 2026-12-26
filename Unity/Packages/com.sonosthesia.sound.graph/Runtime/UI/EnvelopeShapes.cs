// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M9), out of SoundGraphBinding.cs.

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Graph.UI
{
    /// <summary>A graph's envelope in the editor of phase 8, for the panel and for the graph window.</summary>
    public static class EnvelopeShapes
    {
        public static BreakpointEditor NewEditor(string name)
        {
            var editor = new BreakpointEditor { name = name, detailed = true, tooltip = "Drag a point to move it, a line to bend it. Press twice to add or remove a point. Press the lane below to say where it waits, drag the lane above for a loop." };
            editor.Model.SetMaxSeconds(EnvelopeShape.MaxSeconds);
            return editor;
        }

        public static void Show(this BreakpointEditor editor, in EnvelopeShape envelope)
        {
            var shape = new PatchEnvelope(envelope);
            editor.SetStructureWithoutNotify(shape.points.Count, shape.sustain, shape.loopStart, shape.loopEnd);
            for (int i = 0; i < shape.points.Count; i++)
            {
                editor.SetPointWithoutNotify(BreakpointField.Time, i, shape.points[i].time);
                editor.SetPointWithoutNotify(BreakpointField.Level, i, shape.points[i].level);
                editor.SetPointWithoutNotify(BreakpointField.Curve, i, shape.points[i].curve);
            }
            editor.beats = shape.beats;
        }

        /// <summary>What the editor shows; what it does not (beats, the restart) from the shape before.</summary>
        public static EnvelopeShape Read(this BreakpointEditor editor, in EnvelopeShape before)
        {
            BreakpointEditorModel m = editor.Model;
            var shape = new PatchEnvelope(before) { sustain = m.Sustain, loopStart = m.LoopStart, loopEnd = m.LoopEnd };
            shape.points.Clear();
            for (int i = 0; i < m.Count; i++) shape.points.Add(new PatchPoint { time = m.TimeOf(i), level = m.LevelOf(i), curve = m.CurveOf(i) });
            return shape.ToShape();
        }
    }
}
