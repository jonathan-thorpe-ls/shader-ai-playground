// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M5).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using S = Sonosthesia.Sound.Engine.SemiModularParameters;
using D = Sonosthesia.Sound.Engine.SemiModularDestination;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>
    /// A setting of the semi-modular instrument drawn as a graph, node for node: the second proof
    /// (plan §6, M5). It draws only what the setting uses, as a person would.
    /// </summary>
    sealed class SemiModularGraph
    {
        readonly SoundGraphModel _g = new SoundGraphModel { name = "SemiModular" };
        readonly Func<int, float> _v;
        readonly EnvelopeShape[] _shapes;
        readonly string[] _tables;
        readonly Dictionary<int, SoundGraphPort> _sources = new Dictionary<int, SoundGraphPort>();
        SoundGraphNode _note;

        SemiModularGraph(Func<int, float> values, EnvelopeShape[] shapes, string[] tables)
        {
            _v = values;
            _shapes = shapes;
            _tables = tables;
        }

        /// <param name="values">The instrument's values, by <see cref="S"/>.</param>
        /// <param name="tables">The names of the tables in the instrument's bank.</param>
        public static SoundGraphModel Of(Func<int, float> values, EnvelopeShape[] shapes, string[] tables) => new SemiModularGraph(values, shapes, tables).Draw();

        ModuleType Module(int slot) => S.ModuleAt(S.KindOf(slot), (int)_v(S.Of(slot, S.Type)));

        SoundGraphNode Two(string type, SoundGraphPort a, SoundGraphPort b)
        {
            SoundGraphNode node = _g.Add(type);
            _g.Connect(a, node["A"]).Connect(b, node["B"]);
            return node;
        }

        SoundGraphNode Two(string type, SoundGraphPort a, float b)
        {
            SoundGraphNode node = _g.Add(type).Set("B", b);
            _g.Connect(a, node["A"]);
            return node;
        }

        SoundGraphPort Source(int source)
        {
            if (_sources.TryGetValue(source, out SoundGraphPort port)) return port;
            return _sources[source] = MakeSource((SemiModularSource)source);
        }

        SoundGraphPort MakeSource(SemiModularSource source)
        {
            switch (source)
            {
                case SemiModularSource.Velocity: return _note["Velocity"];
                case SemiModularSource.Random: return _note["Random"];
                case SemiModularSource.NoteX: return _note["X"];
                case SemiModularSource.NoteY: return _note["Y"];
                case SemiModularSource.Key:
                    SoundGraphNode key = _g.Add("Scale", "Key").Set("InMin", 60f).Set("InMax", 120f);
                    _g.Connect(_note["Pitch"], key["In"]);
                    return key["Out"];
                case SemiModularSource.ModWheel: return _g.Add("Constant", "ModWheel").Set("Value", _v(S.ModWheel))["Out"];
            }
            if (source >= SemiModularSource.Macro1) return _g.Add("Constant", source.ToString()).Set("Value", _v(S.Macro1 + (source - SemiModularSource.Macro1)))["Out"];
            if (source >= SemiModularSource.Modulator1)
            {
                int at = S.Modulator(source - SemiModularSource.Modulator1);
                SoundGraphNode m = _g.Add("Modulator", source.ToString()).Set("Kind", _v(at)).Set("Shape", _v(at + 1)).Set("Rate", _v(at + 2)).Set("Sync", _v(at + 3)).Set("Division", _v(at + 4)).Set("Glide", _v(at + 7));
                var steps = new List<string>();
                for (int k = 0; k < (int)_v(at + 6); k++) steps.Add(_v(at + WavetableParameters.ModulatorHeader + k).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                if (_v(at) >= 0.5f) m.Set("Steps", string.Join(" ", steps));
                if (_v(at + 5) >= 0.5f) _g.Connect(_note["Gate"], m["Reset"]);
                return m["Out"];
            }
            return _g.Add("Envelope", source.ToString()).Set("Points", EnvelopeText.Write(_shapes[source - SemiModularSource.Envelope1]))["Out"];
        }

        /// <summary>The routes to a destination, added; false when there is none.</summary>
        bool Routes(D destination, float unit, out SoundGraphPort sum)
        {
            sum = default;
            bool any = false;
            for (int r = 0; r < S.Routes; r++)
            {
                int at = S.Route(r), from = (int)_v(at), scale = (int)_v(at + 1);
                float amount = _v(at + 3);
                if (from == 0 || amount == 0f || (int)_v(at + 2) != (int)destination) continue;
                SoundGraphPort one = Source(from);
                if (scale > 0) one = Two("Times", one, Source(scale))["Out"];
                one = Two("Times", one, amount * unit)["Out"];
                sum = any ? Two("Add", sum, one)["Out"] : one;
                any = true;
            }
            return any;
        }

        /// <summary>Gives an input a value, and what the routes add to it.</summary>
        void Feed(SoundGraphPort input, D destination, ModuleType module, float value)
        {
            SoundGraphNode node = _g.Find(input.node);
            DestinationSpec spec = destination == D.None ? default : S.Destination((int)destination, module);
            if (destination == D.None || spec.unit == 0f || !Routes(destination, spec.unit, out SoundGraphPort moved))
            {
                node.Set(input.port, value);
                return;
            }
            if (spec.octaves)
            {
                SoundGraphNode octaves = _g.Add("Octaves").Set("In", value);
                _g.Connect(moved, octaves["Shift"]).Connect(octaves["Out"], input);
            }
            else _g.Connect(Clamped(Two("Add", moved, value)["Out"], spec), input);
        }

        SoundGraphPort Clamped(SoundGraphPort value, in DestinationSpec spec)
        {
            SoundGraphNode clamp = _g.Add("Clamp").Set("Min", spec.min).Set("Max", spec.max);
            _g.Connect(value, clamp["In"]);
            return clamp["Out"];
        }

        /// <summary>A slot's module as a node, its cells given; its sound is still to be fed.</summary>
        SoundGraphNode Node(int slot, string id)
        {
            ModuleType module = Module(slot);
            ModuleInfo info = ModuleInfo.Of(module);
            SoundGraphNode node = _g.Add(SoundNodeCatalogue.IdOf(module), id);
            SoundNodeInfo type = SoundNodeCatalogue.Of(node.type);
            SlotKind kind = S.KindOf(slot);
            int movable = kind == SlotKind.Output ? S.PerOutput - 1 : S.MovableCells(kind);
            for (int k = 0; k < info.cells.Count; k++)
            {
                string cell = info.cells[k].id;
                float value = _v(S.Cell(slot, k));
                if (type.Input(cell) >= 0) Feed(node[cell], k < movable ? (D)S.DestinationOf(slot, k) : D.None, module, value);
                else if (info.cells[k].content == CellContent.Table) node.Set(cell, _tables[(int)value]);
                else node.Set(cell, value);
            }
            if (kind == SlotKind.Source) return node;
            Feed(node["Mix"], kind == SlotKind.Output ? (D)S.DestinationOf(slot, S.PerOutput - 1) : D.None, module, _v(S.Of(slot, S.Mix)));
            float db = _v(S.Of(slot, S.LevelDb));
            node.Set("Level", db == 0f ? 1f : EngineMath.DbToGain(db));
            return node;
        }

        bool Used(int slot) => Module(slot) != ModuleType.Off && (slot < S.Channels || _v(S.Of(slot, S.On)) >= 0.5f);

        SoundGraphModel Draw()
        {
            _note = _g.Add("Note");
            SoundGraphPort pitch = _note["Pitch"];
            if (Routes(D.Pitch, 24f, out SoundGraphPort bend)) pitch = Two("Add", pitch, bend)["Out"];

            // How loud the note is, which the three channels share.
            float sensitivity = _v(S.VelocitySensitivity);
            SoundGraphNode velocity = _g.Add("Scale", "Loudness").Set("OutMin", 1f - sensitivity).Set("OutMax", 1f);
            _g.Connect(_note["Velocity"], velocity["In"]);
            SoundGraphPort loudness = velocity["Out"];
            if (Routes(D.Level, 1f, out SoundGraphPort louder)) loudness = Two("Times", loudness, Clamped(Two("Add", louder, 1f)["Out"], S.Destination((int)D.Level, ModuleType.Off)))["Out"];

            var raw = new SoundGraphPort[S.Channels];
            var pitches = new SoundGraphPort[S.Channels];
            SoundGraphNode left = _g.Add("Mix", "SumLeft"), right = _g.Add("Mix", "SumRight");
            for (int c = 0; c < S.Channels; c++)
            {
                if (!Used(c)) continue;
                string name = "ABC".Substring(c, 1);
                float transpose = _v(S.Of(c, S.Pitch));
                pitches[c] = pitch;
                if (Routes(D.PitchA + c, 24f, out SoundGraphPort more)) pitches[c] = Two("Add", Two("Add", pitch, more)["Out"], transpose)["Out"];
                else if (transpose != 0f) pitches[c] = Two("Add", pitch, transpose)["Out"];
                SoundGraphNode source = Node(c, name);
                _g.Connect(pitches[c], source["Pitch"]);
                int from = c == 0 ? 0 : (int)_v(S.Of(c, S.CrossFrom));
                if (from > 0 && Used(from - 1))
                {
                    _g.Connect(raw[from - 1], source["Mod"]).Connect(pitches[from - 1], source["ModPitch"]);
                    Feed(source["ModAmount"], D.CrossB + c - 1, ModuleType.Off, _v(S.Of(c, S.CrossAmount)));
                }
                raw[c] = source["Out"];
                SoundGraphPort sound = raw[c];
                for (int k = 0; k < S.InsertsPerChannel; k++)
                {
                    int slot = S.InsertOf(c, k);
                    if (!Used(slot)) continue;
                    SoundGraphNode insert = Node(slot, name + (k + 1));
                    _g.Connect(sound, insert["In"]);
                    if (SoundNodeCatalogue.Of(insert.type).Input("Pitch") >= 0) _g.Connect(pitches[c], insert["Pitch"]);
                    sound = insert["Out"];
                }
                SoundGraphNode level = Two("Times", Source((int)SemiModularSource.Envelope1 + c), _v(S.LevelA + c));
                if (Routes(D.LevelA + c, 1f, out _))
                {
                    level = _g.Add("Times");
                    _g.Connect(Source((int)SemiModularSource.Envelope1 + c), level["A"]);
                    Feed(level["B"], D.LevelA + c, ModuleType.Off, _v(S.LevelA + c));
                }
                SoundGraphNode amp = _g.Add("Amp", "Amp" + name), pan = _g.Add("Pan", "Pan" + name);
                _g.Connect(sound, amp["In"]).Connect(Two("Times", level["Out"], loudness)["Out"], amp["Gain"]).Connect(amp["Out"], pan["In"]);
                Feed(pan["Pan"], D.PanA + c, ModuleType.Off, _v(S.PanA + c));
                _g.Connect(pan["Left"], left[name]).Connect(pan["Right"], right[name]);
            }

            SoundGraphPort l = left["Out"], r = right["Out"];
            for (int k = 0; k < S.NoteSlots; k++)
            {
                int slot = S.FirstNoteSlot + k;
                if (!Used(slot)) continue;
                foreach (string side in new[] { "Left", "Right" })
                {
                    SoundGraphNode insert = Node(slot, "N" + (k + 1) + side);
                    _g.Connect(side == "Left" ? l : r, insert["In"]);
                    if (SoundNodeCatalogue.Of(insert.type).Input("Pitch") >= 0) _g.Connect(pitch, insert["Pitch"]);
                    if (side == "Left") l = insert["Out"];
                    else r = insert["Out"];
                }
            }
            SoundGraphNode voices = _g.Add("VoiceMix"), output = _g.Add("Output");
            _g.Connect(l, voices["Left"]).Connect(r, voices["Right"]);
            l = voices["Left"];
            r = voices["Right"];
            for (int k = 0; k < S.OutputSlots; k++)
            {
                int slot = S.FirstOutputSlot + k;
                if (!Used(slot)) continue;
                SoundGraphNode effect = Node(slot, "O" + (k + 1));
                _g.Connect(l, effect["Left"]).Connect(r, effect["Right"]);
                l = effect["Left"];
                r = effect["Right"];
            }
            return _g.Connect(l, output["Left"]).Connect(r, output["Right"]);
        }
    }
}
