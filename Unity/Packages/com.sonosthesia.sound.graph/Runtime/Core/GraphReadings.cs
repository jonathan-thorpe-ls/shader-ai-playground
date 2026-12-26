// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M10).

using System.Collections.Generic;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>What a reading is of.</summary>
    public enum GraphReadingKind
    {
        None,
        /// <summary>A value that all notes share.</summary>
        Shared,
        /// <summary>A value of one note.</summary>
        Note,
        /// <summary>How loud a sound of the notes is: the loudest of them.</summary>
        NoteLevel,
        /// <summary>How loud a shared sound is.</summary>
        SharedLevel,
    }

    /// <summary>Where an engine has what an output of a node gives.</summary>
    public readonly struct GraphReading
    {
        public readonly GraphReadingKind kind;
        /// <summary>The place, as its kind counts.</summary>
        public readonly int at;

        public GraphReading(GraphReadingKind kind, int at)
        {
            this.kind = kind;
            this.at = at;
        }

        public bool IsLevel => kind == GraphReadingKind.NoteLevel || kind == GraphReadingKind.SharedLevel;
    }

    /// <summary>Finds where the outputs of a graph's nodes are while its program runs, for a window that shows them.</summary>
    public static class GraphReadings
    {
        /// <summary>The place of each output, by <c>node.port</c>. What is not in the program, because nothing hears it, is not here.</summary>
        /// <param name="model">The graph the program was built from.</param>
        public static Dictionary<string, GraphReading> Of(SoundGraphModel model, SoundProgram program)
        {
            var places = new Dictionary<string, GraphReading>();
            var ops = new Dictionary<string, (bool voice, int index)>();
            Collect(ops, program, program.voiceOps, true);
            Collect(ops, program, program.sharedOps, false);
            foreach (SoundGraphNode node in model.nodes)
            {
                if (!SoundNodeCatalogue.TryFind(node.type, out SoundNodeInfo info)) continue;
                if (info.op == GraphOp.Alias) Alias(places, program, node, info);
                else if (ops.TryGetValue(node.id, out (bool voice, int index) at)) Operation(places, program, node, info, at.voice, at.index);
            }
            return places;
        }

        static void Collect(Dictionary<string, (bool, int)> ops, SoundProgram program, SoundOp[] side, bool voice)
        {
            // Of a loop's two operations the one that gives its sound counts.
            for (int k = 0; k < side.Length; k++)
                if (side[k].node >= 0 && side[k].code != GraphOp.FeedbackWrite) ops[program.nodes[side[k].node]] = (voice, k);
        }

        static void Alias(Dictionary<string, GraphReading> places, SoundProgram program, SoundGraphNode node, SoundNodeInfo info)
        {
            switch (info.id)
            {
                case "Note":
                    if (program.kind != SoundGraphKind.Instrument) return;
                    for (int o = 0; o < info.outputs.Count; o++) places[node.id + "." + info.outputs[o].id] = new GraphReading(GraphReadingKind.Note, GraphLayout.NotePitch + o);
                    return;
                case "Parameter":
                {
                    int k = program.FindParameter(node.Text("Name") ?? "");
                    if (k < 0) return;
                    SoundParameter p = program.parameters[k];
                    places[node.id + "." + info.outputs[0].id] = p.PerNote
                        ? new GraphReading(GraphReadingKind.Note, GraphLayout.NoteValues + p.destination - GraphLayout.ReservedDestinations)
                        : new GraphReading(GraphReadingKind.Shared, p.cell);
                    return;
                }
                default:
                {
                    int cell = info.inputs.Count > 0 ? program.FindCell(node.id, info.inputs[0].id) : -1;
                    if (cell >= 0) places[node.id + "." + info.outputs[0].id] = new GraphReading(GraphReadingKind.Shared, cell);
                    return;
                }
            }
        }

        static void Operation(Dictionary<string, GraphReading> places, SoundProgram program, SoundGraphNode node, SoundNodeInfo info, bool voice, int index)
        {
            SoundOp op = (voice ? program.voiceOps : program.sharedOps)[index];
            bool sounds = index < (voice ? program.voiceSounds : program.sharedSounds);
            int audio = 0, control = 0;
            foreach (NodePortInfo port in info.outputs)
            {
                string name = node.id + "." + port.id;
                if (port.kind == PortKind.Audio)
                {
                    if (sounds && audio < 2) places[name] = new GraphReading(voice ? GraphReadingKind.NoteLevel : GraphReadingKind.SharedLevel, 2 * index + audio);
                    audio++;
                }
                else
                {
                    if (op.control >= 0) places[name] = voice ? new GraphReading(GraphReadingKind.Note, op.control + control) : new GraphReading(GraphReadingKind.Shared, program.cells.Length + op.control + control);
                    control++;
                }
            }
        }
    }
}
