// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.10, M11; one harness for two instruments since phase 8, M15).

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>What the checks of the factory patches ask of an instrument with a patch on it.</summary>
    abstract class PatchPlayer
    {
        public const int Macros = 8;
        public SynthPatch patch;
        /// <summary>What the instrument did not know of the patch.</summary>
        public readonly List<string> problems = new List<string>();

        public abstract bool NoteXMoves { get; }
        public abstract bool NoteYMoves { get; }
        public abstract bool NoteXBends { get; }
        public abstract bool IsPoly { get; }
        /// <summary>Steps, or an envelope that repeats, move something.</summary>
        public abstract bool HasRhythm { get; }
        public abstract bool MacroMoves(int macro);
        public abstract int MacroParameter(int macro);
        public abstract PatchRender Render(string phrase, List<SynthEvent> events, int frames, IReadOnlyList<PhraseNote> notes);

        public PatchRender Render(Phrase phrase) => Render(phrase.name, phrase.Events(phrase.macro >= 0 ? MacroParameter(phrase.macro) : -1), phrase.frames, phrase.notes);

        /// <summary>A phrase with a macro held at a value from its start.</summary>
        public PatchRender Render(Phrase phrase, int macro, float value)
        {
            List<SynthEvent> events = phrase.Events();
            events.Insert(0, SemiModularEvents.Set(0, MacroParameter(macro), value));
            return Render(phrase.name, events, phrase.frames, phrase.notes);
        }

        /// <summary>Whether a route in use goes from (or is scaled by) such a source to such a destination.</summary>
        protected static bool Routes(float[] v, int first, int stride, int count, Func<int, bool> source, Func<int, bool> destination)
        {
            for (int r = first; r < first + stride * count; r += stride)
                if (v[r + 2] != 0f && v[r + 3] != 0f && (source((int)v[r]) || source((int)v[r + 1])) && destination((int)v[r + 2])) return true;
            return false;
        }
    }

    sealed class WavetablePatchPlayer : PatchPlayer
    {
        readonly WavetableSet _set;
        readonly float[] _values;

        public WavetablePatchPlayer(SynthPatch patch, WavetableSet set)
        {
            this.patch = patch;
            _set = set;
            _values = patch.ResolveWavetable(set, out int unknown, out string unknownTable);
            if (unknown > 0) problems.Add(unknown + " unknown entries");
            if (unknownTable != null) problems.Add("unknown table " + unknownTable);
        }

        bool Moves(WavetableSource source, Func<int, bool> destination = null) => Any(s => s == (int)source, destination);
        bool Any(Func<int, bool> source, Func<int, bool> destination = null) =>
            Routes(_values, (int)WavetableParam.Route1Source, WavetableParameters.RouteStride, WavetableParameters.Routes, source, destination ?? (_ => true));

        public override bool NoteXMoves => Moves(WavetableSource.NoteX);
        public override bool NoteYMoves => Moves(WavetableSource.NoteY);
        public override bool NoteXBends => Moves(WavetableSource.NoteX, d => d >= (int)WavetableDestination.Pitch && d <= (int)WavetableDestination.Osc3Pitch);
        public override bool IsPoly => (int)_values[(int)WavetableParam.VoiceMode] == (int)WavetableVoiceMode.Poly;
        public override bool MacroMoves(int macro) => Moves(WavetableSource.Macro1 + macro);
        public override int MacroParameter(int macro) => (int)WavetableParam.Macro1 + macro;

        public override bool HasRhythm =>
            Any(s => s >= (int)WavetableSource.Modulator1 && s <= (int)WavetableSource.Modulator4
                     && (int)_values[(int)WavetableParameters.ModulatorBase(s - (int)WavetableSource.Modulator1)] == (int)ModulatorKind.Steps)
            || Any(s => s >= (int)WavetableSource.Envelope1 && s <= (int)WavetableSource.Envelope3
                        && _values[(int)WavetableParameters.EnvelopeBase(s - (int)WavetableSource.Envelope1) + 3] > 0);

        public override PatchRender Render(string phrase, List<SynthEvent> events, int frames, IReadOnlyList<PhraseNote> notes) =>
            PatchRenderer.Wavetable(patch, _set, phrase, events, frames, notes);
    }

    sealed class SemiModularPatchPlayer : PatchPlayer
    {
        readonly WavetableSet _tables;
        readonly SampleSet _samples;
        readonly float[] _values;
        readonly EnvelopeShape[] _shapes;

        public unsafe SemiModularPatchPlayer(SynthPatch patch, WavetableSet tables, SampleSet samples)
        {
            this.patch = patch;
            _tables = tables;
            _samples = samples;
            _values = SemiModularPatches.Resolve(patch, tables, samples, out ParamTable table, out int unknown, out string missing);
            _shapes = SemiModularPatches.ResolveEnvelopes(patch);
            if (unknown > 0) problems.Add(unknown + " unknown entries: " + string.Join(", ", patch.entries.Where(e => !table.TryFind(e.id, out _)).Select(e => e.id)));
            if (missing != null) problems.Add("no table or sample " + missing);
            foreach (PatchEntry e in patch.entries)
                if (table.TryFind(e.id, out int p) && Math.Abs(table[p].spec.Clamp(e.value) - e.value) > 1e-4f * Math.Max(1f, Math.Abs(e.value))) problems.Add(e.id + " is out of its range");
            // A route to a cell that its module does not move does nothing.
            ModuleType[] modules = SemiModularPatches.ModulesIn(_values);
            for (int r = 0; r < SemiModularParameters.Routes; r++)
            {
                int route = SemiModularParameters.Route(r), d = (int)_values[route + 2];
                if (_values[route] == 0f || d == 0) continue;
                ModuleType module = SemiModularParameters.CellOf(d, out int slot, out _) ? modules[slot] : ModuleType.Off;
                if (SemiModularParameters.Destination(d, module).unit == 0f) problems.Add("route " + (r + 1) + " moves nothing");
                bool shared = SemiModularParameters.IsShared((int)_values[route]) || (_values[route] >= (int)SemiModularSource.Modulator1 && _values[route] <= (int)SemiModularSource.Modulator4);
                if (d >= SemiModularParameters.VoiceDestinations && !shared) problems.Add("route " + (r + 1) + " goes from a note to an output slot");
            }
        }

        bool Moves(SemiModularSource source, Func<int, bool> destination = null) => Any(s => s == (int)source, destination);
        bool Any(Func<int, bool> source, Func<int, bool> destination = null) =>
            Routes(_values, SemiModularParameters.Route1, SemiModularParameters.RouteStride, SemiModularParameters.Routes, source, destination ?? (_ => true));

        public override bool NoteXMoves => Moves(SemiModularSource.NoteX);
        public override bool NoteYMoves => Moves(SemiModularSource.NoteY);
        public override bool NoteXBends => Moves(SemiModularSource.NoteX, d => d == (int)SemiModularDestination.Pitch || (d >= (int)SemiModularDestination.PitchA && d <= (int)SemiModularDestination.PitchC));
        public override bool IsPoly => (int)_values[SemiModularParameters.VoiceMode] == (int)WavetableVoiceMode.Poly;
        public override int MacroParameter(int macro) => SemiModularParameters.Macro1 + macro;

        /// <summary>By a route, or by a point of an envelope that follows it.</summary>
        public override unsafe bool MacroMoves(int macro)
        {
            if (Moves(SemiModularSource.Macro1 + macro)) return true;
            foreach (EnvelopeShape shape in _shapes)
                for (int i = 0; i < shape.count; i++)
                    if ((shape.timeMacro[i] == macro + 1 && shape.timeAmount[i] != 0f) || (shape.levelMacro[i] == macro + 1 && shape.levelAmount[i] != 0f)) return true;
            return false;
        }

        public override bool HasRhythm
        {
            get
            {
                bool Repeats(int k) => _shapes[k].loopEnd > 0 || _shapes[k].retriggerBeats > 0f;
                for (int c = 0; c < SemiModularParameters.Channels; c++)
                    if (Repeats(c) && SemiModularPatches.ModuleIn(_values, c) != ModuleType.Off) return true;
                return Any(s => s >= (int)SemiModularSource.Modulator1 && s <= (int)SemiModularSource.Modulator4
                                && (int)_values[SemiModularParameters.Modulator(s - (int)SemiModularSource.Modulator1)] == (int)ModulatorKind.Steps)
                       || Any(s => s >= (int)SemiModularSource.Envelope1 && s <= (int)SemiModularSource.Envelope8 && Repeats(s - (int)SemiModularSource.Envelope1));
            }
        }

        public override PatchRender Render(string phrase, List<SynthEvent> events, int frames, IReadOnlyList<PhraseNote> notes) =>
            PatchRenderer.SemiModular(patch, _tables, _samples, phrase, events, frames, notes);
    }
}
