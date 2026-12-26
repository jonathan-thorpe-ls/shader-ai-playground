// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M2 and M4).

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph
{
    public sealed partial class SoundGraphBuilder
    {
        /// <summary>One side of a program while it is written.</summary>
        sealed class Side
        {
            public readonly List<SoundOp> ops = new List<SoundOp>();
            public readonly List<int> free = new List<int>();
            public int buffers, controls;

            public int Take()
            {
                if (free.Count == 0) return buffers++;
                // The one used last is the likeliest to be near.
                int b = free[free.Count - 1];
                free.RemoveAt(free.Count - 1);
                return b;
            }
        }

        /// <summary>Where a value is, before the number of cells is known.</summary>
        struct Place
        {
            public bool ofNote, output;
            public int index;
        }

        readonly Side _voice = new Side(), _shared = new Side();
        readonly List<Place> _args = new List<Place>();
        readonly List<SoundCell> _cells = new List<SoundCell>();
        readonly List<string> _nodeIds = new List<string>(), _tables = new List<string>(), _samples = new List<string>();
        readonly List<SoundEnvelope> _envelopes = new List<SoundEnvelope>();
        readonly List<float> _numbers = new List<float>();
        readonly HashSet<Item> _ending = new HashSet<Item>();

        Place _zero, _one;

        static Place Cell(int index) => new Place { index = index };
        static Place OfNote(int index) => new Place { ofNote = true, index = index };

        SoundProgram Emit(List<Item> values, List<Item> sounds)
        {
            var program = new SoundProgram
            {
                name = _model.name ?? "",
                kind = Of(GraphOp.AudioIn).Any() ? SoundGraphKind.Effect : Of(GraphOp.VoiceMix).Any() ? SoundGraphKind.Instrument : SoundGraphKind.Drone,
            };
            ParamSpec master = SemiModularParameters.Spec(SemiModularParameters.MasterGainDb, ModuleType.Off), tempo = SemiModularParameters.Spec(SemiModularParameters.Tempo, ModuleType.Off);
            // An effect leaves the loudness of what it is given.
            AddCell(program.kind == SoundGraphKind.Effect ? new ParamSpec(master.min, master.max, 0f, master.smoothingSeconds) : master);
            AddCell(tempo);
            AddCell(new ParamSpec(-48f, 48f, 0f, GraphLayout.ParameterSmoothing));
            // The parameters come next, so that what a host counts is what an event names.
            program.parameters = Parameters();
            _zero = Cell(AddCell(default));
            _one = Cell(AddCell(new ParamSpec(1f, 1f, 1f, 0f)));
            _voice.controls = GraphLayout.NoteValues + _items.Count(i => i.PerNote);

            FindEndings(sounds);
            foreach (Item i in _items)
            {
                if (i.IsWriter || i.info.op == GraphOp.Alias) continue;
                int controls = i.info.outputs.Count(o => o.kind != PortKind.Audio);
                if (controls == 0) continue;
                Side side = i.voice ? _voice : _shared;
                i.control = side.controls;
                side.controls += controls;
            }

            // What the notes are added into exists before any of them sounds.
            foreach (Item mix in Of(GraphOp.VoiceMix)) mix.buffers = new[] { _shared.Take(), _shared.Take() };
            CountReaders();
            foreach (bool notes in new[] { true, false })
                foreach (Item i in sounds)
                    if (IsOfNotes(i) == notes) EmitSound(i);
            program.voiceSounds = _voice.ops.Count;
            program.sharedSounds = _shared.ops.Count;
            foreach (Item i in values)
                if (!HasSound(i) && i.info.op != GraphOp.Alias && i.info.op != GraphOp.Mode) EmitOp(i, NewOp(i));
            foreach (Item w in _items.Where(i => i.IsWriter))
            {
                Side side = w.voice ? _voice : _shared;
                SoundOp write = side.ops[w.op], read = side.ops[w.reader.op];
                write.data = w.reader.op;
                read.data = (int)w.latency;
                side.ops[w.op] = write;
                side.ops[w.reader.op] = read;
            }

            Item mode = Of(GraphOp.Mode).FirstOrDefault();
            if (mode != null) program.voiceMode = (int)Number(mode, "Voices");
            Place glide = mode != null ? ValueOf(mode, mode.info.Input("Glide")) : _zero;
            Item voiceMix = Of(GraphOp.VoiceMix).FirstOrDefault();
            if (voiceMix != null) program.tailSeconds = Of(GraphOp.VoiceMix).Max(m => Number(m, "Tail"));

            // The number of cells is known: every place becomes a number.
            int Settle(Place p) => p.ofNote ? GraphLayout.OfNote(p.index) : p.output ? _cells.Count + p.index : p.index;
            program.glide = Settle(glide);
            program.args = _args.Select(Settle).ToArray();
            program.voiceOps = _voice.ops.ToArray();
            program.sharedOps = _shared.ops.ToArray();
            program.voiceUpdates = values.Where(i => i.op >= 0 && !i.IsWriter && IsOfNotes(i)).Select(i => i.op).ToArray();
            program.sharedUpdates = values.Where(i => i.op >= 0 && !i.IsWriter && !IsOfNotes(i)).Select(i => i.op).ToArray();
            program.cells = _cells.ToArray();
            program.envelopes = _envelopes.ToArray();
            program.numbers = _numbers.ToArray();
            program.tables = _tables.ToArray();
            program.samples = _samples.ToArray();
            program.nodes = _nodeIds.ToArray();
            program.voiceBuffers = _voice.buffers;
            program.sharedBuffers = _shared.buffers;
            program.voiceControls = _voice.controls;
            program.sharedControls = _shared.controls;
            GraphCosts.Estimate(program);
            return program;
        }

        /// <summary>A Voice Mix runs with the notes, though what it writes is shared.</summary>
        static bool IsOfNotes(Item i) => i.voice || i.info.op == GraphOp.VoiceMix;

        int AddCell(ParamSpec spec, string input = "")
        {
            _cells.Add(new SoundCell { min = spec.min, max = spec.max, value = spec.defaultValue, smoothing = spec.smoothingSeconds, input = input });
            return _cells.Count - 1;
        }

        SoundParameter[] Parameters()
        {
            var list = new List<SoundParameter>();
            int destination = GraphLayout.ReservedDestinations;
            foreach (Item i in _items.Where(i => i.info.id == "Parameter"))
            {
                i.parameter = list.Count;
                var p = new SoundParameter
                {
                    name = Words(i, "Name"), group = Words(i, "Group"), unit = (ParamUnit)(int)Number(i, "Unit"), taper = (ParamTaper)(int)Number(i, "Taper"),
                    min = Number(i, "Minimum"), max = Number(i, "Maximum"), defaultValue = Number(i, "Default"), destination = i.PerNote ? destination++ : 0,
                };
                p.cell = AddCell(p.Spec);
                list.Add(p);
            }
            return list.ToArray();
        }

        // ------------------------------------------------------------------ values

        Place ValueOf(Item i, int input)
        {
            NodePortInfo port = i.info.inputs[input];
            Feed feed = i.feeds[input];
            if (feed != null) return OutputOf(feed);
            switch (port.rest)
            {
                case PortRest.NotePitch when i.voice: return OfNote(GraphLayout.NotePitch);
                case PortRest.NoteGate: return i.voice ? OfNote(GraphLayout.NoteGate) : _one;
                case PortRest.Nothing: return _zero;
            }
            ParamSpec spec = port.spec;
            spec.defaultValue = Number(i, port.id);
            return Cell(AddCell(spec, i.Id + "." + port.id));
        }

        readonly Dictionary<Item, Place> _constants = new Dictionary<Item, Place>();

        Place OutputOf(Feed feed)
        {
            Item from = feed.from;
            switch (from.info.id)
            {
                case "Note": return OfNote(GraphLayout.NotePitch + feed.output);
                case "Parameter":
                    return from.PerNote ? OfNote(GraphLayout.NoteValues + _items.Count(i => i.PerNote && i.index < from.index)) : Cell(GraphLayout.ReservedCells + from.parameter);
                case "Constant":
                    if (!_constants.TryGetValue(from, out Place place)) _constants.Add(from, place = ValueOf(from, 0));
                    return place;
            }
            int control = from.control + from.info.outputs.Take(feed.output).Count(o => o.kind != PortKind.Audio);
            return new Place { ofNote = from.voice, output = true, index = control };
        }

        void Arg(Item i, string port)
        {
            int input = i.info.Input(port);
            _args.Add(input < 0 ? _zero : ValueOf(i, input));
        }

        /// <summary>The eight cells of a module, in its order: values and choices alike.</summary>
        void Cells(Item i)
        {
            IReadOnlyList<ModuleCellInfo> cells = ModuleInfo.Of(i.info.module).cells;
            for (int k = 0; k < ModuleContext.CellCount; k++)
            {
                NodeOptionInfo option = i.info.options.Find(o => o.cell == k);
                if (option == null)
                {
                    if (k < cells.Count) Arg(i, cells[k].id);
                    else _args.Add(_zero);
                    continue;
                }
                float value = option.kind == NodeOptionKind.Table ? Name(_tables, Words(i, option.id))
                    : option.kind == NodeOptionKind.Sample ? Name(_samples, Words(i, option.id)) : Number(i, option.id);
                if (_tables.Count > ModuleCatalogue.TableSlots || _samples.Count > ModuleCatalogue.SampleSlots)
                    Error(i.Id, option.id, "a graph can name " + ModuleCatalogue.TableSlots + " tables and " + ModuleCatalogue.SampleSlots + " samples");
                _args.Add(Cell(AddCell(new ParamSpec(value, value, value, 0f))));
            }
        }

        static int Name(List<string> names, string name)
        {
            int at = names.IndexOf(name);
            if (at >= 0) return at;
            names.Add(name);
            return names.Count - 1;
        }

        // ------------------------------------------------------------------ operations

        SoundOp NewOp(Item i)
        {
            _nodeIds.Add(i.Id);
            return new SoundOp
            {
                code = i.Code, module = i.info.module, node = _nodeIds.Count - 1, in0 = -1, in1 = -1, in2 = -1, in3 = -1, out0 = -1, out1 = -1,
                args = _args.Count, control = i.control, ends = _ending.Contains(i),
            };
        }

        /// <summary>Gives an operation its values and its choices, and adds it to its side.</summary>
        void EmitOp(Item i, SoundOp op)
        {
            op.args = _args.Count;
            switch (op.code)
            {
                case GraphOp.Source:
                    foreach (string port in new[] { "Pitch", "Transpose", "ModAmount", "ModPitch" }) Arg(i, port);
                    Cells(i);
                    break;
                case GraphOp.Insert:
                case GraphOp.Effect:
                    foreach (string port in new[] { "Pitch", "Mix", "Level" }) Arg(i, port);
                    Cells(i);
                    break;
                case GraphOp.FeedbackWrite: break;
                default:
                    for (int k = 0; k < i.feeds.Length; k++)
                        if (i.info.inputs[k].kind != PortKind.Audio) _args.Add(ValueOf(i, k));
                    break;
            }
            switch (op.code)
            {
                case GraphOp.Oscillator: op.choice = (int)Number(i, "Shape"); break;
                case GraphOp.Filter: op.choice = (int)Number(i, "Response"); break;
                case GraphOp.Crossfade: op.choice = (int)Number(i, "Law"); break;
                case GraphOp.DelayLine: op.length = Number(i, "Longest"); break;
                case GraphOp.FeedbackRead:
                    op.choice = (int)Number(i, "Tuned");
                    // A tuned loop is at most one cycle of the lowest note.
                    op.length = op.choice == 1 ? 1f / EngineMath.MidiToHz(SoundNodeCatalogue.LowestPitch) : Number(i, "Longest");
                    break;
                case GraphOp.Envelope:
                    op.data = _envelopes.Count;
                    string text = Words(i, "Points");
                    if (!EnvelopeText.TryParse(text, out _, out string problem)) Error(i.Id, "Points", "this is not an envelope: " + problem);
                    _envelopes.Add(new SoundEnvelope { name = Words(i, "Name"), text = text, node = op.node });
                    break;
                case GraphOp.Modulator:
                    op.data = _numbers.Count;
                    Modulator(i);
                    break;
            }
            Side side = IsOfNotes(i) ? _voice : _shared;
            i.op = side.ops.Count;
            side.ops.Add(op);
        }

        void Modulator(Item i)
        {
            var p = new float[WavetableParameters.ModulatorStride];
            if (!EnvelopeText.TryParseSteps(Words(i, "Steps"), out float[] steps, out string problem))
            {
                Error(i.Id, "Steps", "these are not steps: " + problem);
                steps = new float[1];
            }
            p[0] = Number(i, "Kind");
            p[1] = Number(i, "Shape");
            p[3] = Number(i, "Sync");
            p[4] = Number(i, "Division");
            p[6] = steps.Length;
            p[7] = Number(i, "Glide");
            steps.CopyTo(p, WavetableParameters.ModulatorHeader);
            _numbers.AddRange(p);
        }

        // ------------------------------------------------------------------ sounds, their buffers and their delays

        void CountReaders()
        {
            foreach (Item i in _items) i.readers = new int[i.info.outputs.Count];
            foreach (Item i in _items)
            {
                if (i.info.op == GraphOp.FeedbackRead && !i.IsWriter) continue;
                for (int k = 0; k < i.feeds.Length; k++)
                    if (i.feeds[k] != null && i.info.inputs[k].kind == PortKind.Audio) i.feeds[k].from.readers[i.feeds[k].output]++;
            }
        }

        /// <summary>A sound that can be written over the one it was made from: each sample is read before it is written.</summary>
        static bool InPlace(GraphOp code) =>
            code == GraphOp.Filter || code == GraphOp.Ladder || code == GraphOp.Amp || code == GraphOp.Insert || code == GraphOp.Effect || code == GraphOp.DcBlock ||
            code == GraphOp.Mix || code == GraphOp.Pan || code == GraphOp.MultiplyAudio || code == GraphOp.Crossfade;

        void EmitSound(Item i)
        {
            Side side = IsOfNotes(i) ? _voice : _shared;
            SoundOp op = NewOp(i);
            var inputs = new int[4] { -1, -1, -1, -1 };
            var feeds = new Feed[4];
            var latencies = new float[4];
            bool reader = i.info.op == GraphOp.FeedbackRead && !i.IsWriter;
            int count = 0;
            float latest = 0f;
            for (int k = 0; k < i.feeds.Length && !reader; k++)
            {
                if (i.info.inputs[k].kind != PortKind.Audio) continue;
                Feed f = i.feeds[k];
                if (f != null)
                {
                    feeds[count] = f;
                    inputs[count] = f.from.buffers[AudioIndex(f)];
                    latencies[count] = f.from.latency;
                    if (!i.info.inputs[k].modulates) latest = Math.Max(latest, f.from.latency);
                }
                count++;
            }

            // Where paths of different delay meet, the shorter waits. A sound that only moves another is not on the path.
            for (int k = 0; k < count; k++)
            {
                if (feeds[k] == null || latencies[k] >= latest || i.info.op == GraphOp.Source) continue;
                int wait = side.Take();
                side.ops.Add(new SoundOp { code = GraphOp.Align, node = -1, in0 = inputs[k], in1 = -1, in2 = -1, in3 = -1, out0 = wait, out1 = -1, control = -1, args = _args.Count, length = latest - latencies[k] });
                Release(side, feeds[k]);
                feeds[k] = null;
                inputs[k] = wait;
                latencies[k] = -1f;
            }
            i.latency = i.info.op == GraphOp.Source ? 0f : latest + GraphDelays.Of(i.info.module);
            if (i.IsWriter) i.latency = latest;

            op.in0 = inputs[0];
            op.in1 = inputs[1];
            op.in2 = inputs[2];
            op.in3 = inputs[3];

            var mine = new List<int>();
            if (!i.IsWriter && i.info.op != GraphOp.VoiceMix)
            {
                int sounds = i.info.outputs.Count(o => o.kind == PortKind.Audio);
                i.buffers = new int[sounds];
                for (int o = 0; o < sounds; o++)
                {
                    bool over = InPlace(i.info.op) && inputs[o] >= 0 && inputs.Count(b => b == inputs[o]) == 1 && !mine.Contains(inputs[o])
                        && (feeds[o] == null || feeds[o].from.readers[AudioPort(feeds[o])] == 1)
                        // Only a pair of sides is written over side by side; elsewhere the first input alone.
                        && (o == 0 || i.info.op == GraphOp.Effect);
                    i.buffers[o] = over ? inputs[o] : side.Take();
                    if (over) mine.Add(inputs[o]);
                }
                op.out0 = sounds > 0 ? i.buffers[0] : -1;
                op.out1 = sounds > 1 ? i.buffers[1] : -1;
            }
            else if (i.info.op == GraphOp.VoiceMix)
            {
                op.out0 = i.buffers[0];
                op.out1 = i.buffers[1];
            }

            for (int k = 0; k < count; k++)
            {
                if (inputs[k] < 0) continue;
                if (feeds[k] != null) Release(side, feeds[k], mine.Contains(inputs[k]));
                else if (!mine.Contains(inputs[k]) && latencies[k] < 0f) side.free.Add(inputs[k]);
            }
            // What nothing reads is written and forgotten.
            if (!i.IsWriter && i.info.op != GraphOp.VoiceMix)
                for (int o = 0, port = 0; port < i.info.outputs.Count; port++)
                {
                    if (i.info.outputs[port].kind != PortKind.Audio) continue;
                    if (i.readers[port] == 0) side.free.Add(i.buffers[o]);
                    o++;
                }
            EmitOp(i, op);
        }

        static int AudioIndex(Feed f) => f.from.info.outputs.Take(f.output).Count(o => o.kind == PortKind.Audio);
        static int AudioPort(Feed f) => f.output;

        static void Release(Side side, Feed f, bool taken = false)
        {
            if (--f.from.readers[f.output] == 0 && !taken) side.free.Add(f.from.buffers[AudioIndex(f)]);
        }

        // ------------------------------------------------------------------ how a note ends

        /// <summary>
        /// Finds the envelopes a note's loudness follows: those that reach the gain of an <c>Amp</c>, a
        /// level of a <c>Mix</c> or the level of a <c>Voice Mix</c>, on the path of its sound.
        /// </summary>
        void FindEndings(List<Item> sounds)
        {
            var heard = new HashSet<Item>();
            var stack = new Stack<Item>(Of(GraphOp.VoiceMix));
            while (stack.Count > 0)
            {
                Item i = stack.Pop();
                if (!heard.Add(i)) continue;
                for (int k = 0; k < i.feeds.Length; k++)
                {
                    NodePortInfo port = i.info.inputs[k];
                    if (i.feeds[k] != null && port.kind == PortKind.Audio && !port.modulates) stack.Push(i.feeds[k].from);
                }
            }
            foreach (Item i in heard)
                for (int k = 0; k < i.feeds.Length; k++)
                    if (i.feeds[k] != null && IsLoudness(i, k)) Envelopes(i.feeds[k].from, new HashSet<Item>());
        }

        static bool IsLoudness(Item i, int input)
        {
            string port = i.info.inputs[input].id;
            return (i.info.op == GraphOp.Amp && port == "Gain") || (i.info.op == GraphOp.VoiceMix && port == "Level")
                || (i.info.op == GraphOp.Mix && i.info.inputs[input].kind == PortKind.Control);
        }

        void Envelopes(Item i, HashSet<Item> seen)
        {
            if (!i.voice || !seen.Add(i)) return;
            if (i.info.op == GraphOp.Envelope || i.info.op == GraphOp.Adsr)
            {
                _ending.Add(i);
                return;
            }
            if (i.info.MakesAudio || i.info.op == GraphOp.Follower) return;
            for (int k = 0; k < i.feeds.Length; k++)
                if (i.feeds[k] != null && i.info.inputs[k].kind == PortKind.Control) Envelopes(i.feeds[k].from, seen);
        }

        /// <summary>Whether a value is 0 once the envelopes have ended.</summary>
        bool Vanishes(Feed f)
        {
            if (f == null) return false;
            Item i = f.from;
            return _ending.Contains(i) || (i.info.op == GraphOp.Times && (Vanishes(i.feeds[0]) || Vanishes(i.feeds[1]))) || (i.info.op == GraphOp.Curve && Vanishes(i.feeds[0]));
        }

        /// <summary>Whether a sound is nothing at all once the envelopes have ended: then the note ends with them.</summary>
        bool Silent(Feed f)
        {
            if (f == null) return true;
            Item i = f.from;
            switch (i.info.op)
            {
                case GraphOp.Amp: return Vanishes(i.feeds[i.info.Input("Gain")]) || Silent(i.feeds[0]);
                case GraphOp.Mix:
                    for (int k = 0; k < 4; k++) if (!Silent(i.feeds[k]) && !Vanishes(i.feeds[4 + k])) return false;
                    return true;
                case GraphOp.MultiplyAudio: return Silent(i.feeds[0]) || Silent(i.feeds[1]);
                case GraphOp.Pan: return Silent(i.feeds[0]);
                case GraphOp.Crossfade: return Silent(i.feeds[0]) && Silent(i.feeds[1]);
                default: return false;
            }
        }

        void CheckSize(SoundProgram program)
        {
            if (program.kind == SoundGraphKind.Instrument)
            {
                program.gated = _ending.Count == 0;
                foreach (Item mix in Of(GraphOp.VoiceMix))
                    if (!Vanishes(mix.feeds[mix.info.Input("Level")]) && !(Silent(mix.feeds[0]) && Silent(mix.feeds[1]))) program.rings = true;
                if (program.gated) Warn(Of(GraphOp.VoiceMix).First().Id, "Level", "no envelope shapes how loud a note is: it stops as soon as its key does");
            }
            long bytes = GraphMemory.BytesFor(program, 48000f);
            if (bytes > MostBytes)
            {
                Error(null, null, "it needs " + (bytes >> 20) + " MB, and can have " + (MostBytes >> 20) + ". The most is taken by " + string.Join(", ", GraphMemory.Largest(program, 48000f, 3)));
                return;
            }
            if (program.voiceCost > Budget)
                Warn(null, null, "a note costs about " + (int)program.voiceCost + " ns a sample, over the " + (int)Budget + " that eight can have. The most is taken by " + string.Join(", ", GraphCosts.Dearest(program, 3)));
        }
    }
}
