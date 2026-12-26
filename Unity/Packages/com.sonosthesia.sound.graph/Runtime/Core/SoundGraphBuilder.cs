// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M2 and M4).

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// The one compiler of sound graphs: checks a <see cref="SoundGraphModel"/> and makes a
    /// <see cref="SoundProgram"/>, or says what is wrong and where. It never repairs: a value out of
    /// range is an error, not a clamp.
    /// </summary>
    /// <remarks>
    /// The steps: the nodes and wires by themselves; what reaches the output (the rest is left out,
    /// with a warning); which side of <c>Voice Mix</c> each node is on; the order of the values and
    /// that of the sounds, where a loop is found; then the operations, with the delays lined up and
    /// the buffers used again.
    /// </remarks>
    public sealed partial class SoundGraphBuilder
    {
        /// <summary>The time a note may take, in nanoseconds a sample: eight of them at four times real time.</summary>
        public const float Budget = 651f;
        public const long MostBytes = 32L << 20;

        /// <summary>A node on its way to being an operation. A <c>Feedback</c> is two: what comes out of it, and what goes in.</summary>
        sealed class Item
        {
            public SoundGraphNode node;
            public SoundNodeInfo info;
            /// <summary>What feeds each input; null for nothing.</summary>
            public Feed[] feeds;
            public int index;
            public bool reached, voice, post;
            /// <summary>The other half of a feedback: the one that reads, for the one that writes.</summary>
            public Item reader;
            public bool IsWriter => reader != null;

            public string Id => node.id;
            public GraphOp Code => IsWriter ? GraphOp.FeedbackWrite : info.op;
            public bool PerNote => info.id == "Parameter" && Number(this, "PerNote") >= 0.5f;

            // What it became.
            public int op = -1, control = -1, parameter = -1;
            public int[] buffers, readers;
            public float latency;
        }

        sealed class Feed
        {
            public Item from;
            public int output;
        }

        readonly SoundGraphBuild _build = new SoundGraphBuild();
        readonly List<Item> _items = new List<Item>();
        readonly Dictionary<string, Item> _byId = new Dictionary<string, Item>(StringComparer.Ordinal);
        readonly SoundGraphModel _model;

        SoundGraphBuilder(SoundGraphModel model) => _model = model;

        /// <summary>Checks and compiles a graph. The model is not changed.</summary>
        public static SoundGraphBuild Build(SoundGraphModel model)
        {
            var builder = new SoundGraphBuilder(model ?? throw new ArgumentNullException(nameof(model)));
            builder.Run();
            return builder._build;
        }

        /// <summary>What is wrong with the nodes and wires by themselves, for a graph that is not whole.</summary>
        public static List<SoundGraphMessage> CheckNodes(SoundGraphModel model)
        {
            var builder = new SoundGraphBuilder(model ?? throw new ArgumentNullException(nameof(model)));
            builder.Collect();
            return builder._build.messages;
        }

        bool Failed => _build.messages.Exists(m => m.isError);
        void Error(string node, string port, string text) => _build.messages.Add(new SoundGraphMessage(true, node, port, text));
        void Warn(string node, string port, string text) => _build.messages.Add(new SoundGraphMessage(false, node, port, text));

        void Run()
        {
            Collect();
            if (Failed) return;
            Item output = FindEnds();
            if (output == null) return;
            Reach(output);
            CheckReached();
            if (Failed) return;
            Divide();
            if (Failed) return;
            Split();
            List<Item> values = Order(false), sounds = Order(true);
            if (Failed) return;
            SoundProgram program = Emit(values, sounds);
            if (Failed) return;
            CheckSize(program);
            if (!Failed) _build.program = program;
        }

        // ------------------------------------------------------------------ nodes and wires by themselves

        void Collect()
        {
            foreach (SoundGraphNode node in _model.nodes)
            {
                if (node == null || string.IsNullOrEmpty(node.id))
                {
                    Error(null, null, "a node has no id");
                    continue;
                }
                if (_byId.ContainsKey(node.id))
                {
                    Error(node.id, null, "two nodes have this id");
                    continue;
                }
                if (!SoundNodeCatalogue.TryFind(node.type, out SoundNodeInfo info))
                {
                    Error(node.id, null, "there is no node of the type \"" + node.type + "\"");
                    continue;
                }
                var item = new Item { node = node, info = info, feeds = new Feed[info.inputs.Count], index = _items.Count };
                _items.Add(item);
                _byId.Add(node.id, item);
                CheckValues(item);
            }
            foreach (SoundGraphWire w in _model.wires)
            {
                if (w.from.node == null || !_byId.TryGetValue(w.from.node, out Item from) || w.to.node == null || !_byId.TryGetValue(w.to.node, out Item to))
                {
                    // A node that was refused above has said so already.
                    if (_model.Find(w.from.node) == null || _model.Find(w.to.node) == null) Error(null, null, "a wire from " + w.from + " to " + w.to + " has an end that does not exist");
                    continue;
                }
                int output = from.info.Output(w.from.port), input = to.info.Input(w.to.port);
                if (output < 0) Error(from.Id, w.from.port, "it has no output of this name");
                if (input < 0) Error(to.Id, w.to.port, "it has no input of this name");
                if (output < 0 || input < 0) continue;
                PortKind gives = from.info.outputs[output].kind, takes = to.info.inputs[input].kind;
                if (gives != takes) Error(to.Id, w.to.port, "it takes " + Name(takes) + ", and " + w.from + " gives " + Name(gives) + Bridge(gives, takes));
                else if (to.feeds[input] != null) Error(to.Id, w.to.port, "two wires reach it: add them first, with a " + (takes == PortKind.Audio ? "Mix" : "Add"));
                else to.feeds[input] = new Feed { from = from, output = output };
            }
        }

        static string Name(PortKind kind) => kind == PortKind.Audio ? "sound" : kind == PortKind.Gate ? "a gate" : "a value";

        static string Bridge(PortKind gives, PortKind takes) =>
            gives == PortKind.Audio && takes == PortKind.Control ? ": a Follower turns a sound into a value"
            : gives == PortKind.Control && takes == PortKind.Audio ? ": a To Audio turns a value into a sound"
            : gives == PortKind.Control && takes == PortKind.Gate ? ": a Compare turns a value into a gate"
            : gives == PortKind.Gate && takes == PortKind.Control ? ": an Envelope turns a gate into a value" : "";

        void CheckValues(Item item)
        {
            foreach (NodeValue v in item.node.values)
            {
                int input = item.info.Input(v.name);
                NodeOptionInfo option = item.info.Option(v.name);
                if (option != null && !option.IsText)
                {
                    bool whole = option.kind == NodeOptionKind.Choice || option.kind == NodeOptionKind.Toggle || option.kind == NodeOptionKind.Whole;
                    if (!(v.value >= option.min && v.value <= option.max) || (whole && v.value != Math.Round(v.value)))
                        Error(item.Id, v.name, Text(v.value) + " is not one of its values, " + Text(option.min) + " to " + Text(option.max));
                }
                else if (input >= 0 && item.info.inputs[input].kind == PortKind.Control)
                {
                    ParamSpec spec = item.info.inputs[input].spec;
                    if (!(v.value >= spec.min && v.value <= spec.max)) Error(item.Id, v.name, Text(v.value) + " is outside its range, " + Text(spec.min) + " to " + Text(spec.max));
                }
                else Error(item.Id, v.name, "it has no value of this name");
            }
            foreach (NodeText t in item.node.texts)
                if (item.info.Option(t.name) == null || !item.info.Option(t.name).IsText) Error(item.Id, t.name, "it has no text of this name");
        }

        static string Text(float v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A number the node holds, or the default of its option or input.</summary>
        static float Number(Item item, string name)
        {
            if (item.node.TryGet(name, out float value)) return value;
            NodeOptionInfo option = item.info.Option(name);
            return option != null ? option.defaultValue : item.info.inputs[item.info.Input(name)].spec.defaultValue;
        }

        static string Words(Item item, string name) => item.node.Text(name) ?? item.info.Option(name).defaultText ?? "";

        // ------------------------------------------------------------------ what is heard

        IEnumerable<Item> Of(GraphOp code) => _items.Where(i => i.info.op == code);

        Item FindEnds()
        {
            List<Item> outputs = Of(GraphOp.Output).ToList();
            if (outputs.Count == 0) Error(null, null, "there is no Output: nothing would be heard");
            for (int k = 1; k < outputs.Count; k++) Error(outputs[k].Id, null, "there is another Output: a graph has one");
            foreach (GraphOp code in new[] { GraphOp.AudioIn, GraphOp.Mode })
                foreach (Item extra in Of(code).Skip(1)) Error(extra.Id, null, "there is another " + extra.info.label + ": a graph has one");
            return outputs.Count == 1 && !Failed ? outputs[0] : null;
        }

        static void Reach(Item item)
        {
            var stack = new Stack<Item>();
            stack.Push(item);
            while (stack.Count > 0)
            {
                Item i = stack.Pop();
                if (i.reached) continue;
                i.reached = true;
                foreach (Feed f in i.feeds) if (f != null) stack.Push(f.from);
            }
        }

        void CheckReached()
        {
            Item mode = Of(GraphOp.Mode).FirstOrDefault();
            if (mode != null) Reach(mode);
            foreach (Item i in _items)
                if (!i.reached) Warn(i.Id, null, "it reaches no Output, and is left out");
            _items.RemoveAll(i => !i.reached);
            foreach (Item i in _items)
                for (int k = 0; k < i.feeds.Length; k++)
                    if (i.feeds[k] == null && i.info.inputs[k].required) Error(i.Id, i.info.inputs[k].id, "nothing feeds it");

            bool mixes = Of(GraphOp.VoiceMix).Any(), effect = Of(GraphOp.AudioIn).Any();
            foreach (Item i in _items)
            {
                bool ofNotes = i.info.id == "Note" || i.info.op == GraphOp.VoiceMix || i.PerNote;
                if (!ofNotes) continue;
                if (effect) Error(i.Id, null, "an effect has no notes: a graph has an Audio In or notes, not both");
                else if (!mixes) Error(i.Id, null, "it belongs to a note, and no Voice Mix adds the notes together");
            }
            if (mode != null && !mixes) Warn(mode.Id, null, "there are no notes, so it does nothing");
            CheckParameters();
        }

        void CheckParameters()
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Item i in _items)
            {
                bool parameter = i.info.id == "Parameter";
                if (!parameter && i.info.op != GraphOp.Envelope) continue;
                string name = Words(i, "Name");
                if (name.Length == 0)
                {
                    if (parameter) Error(i.Id, "Name", "a parameter needs a name");
                }
                else if (name.Contains(".")) Error(i.Id, "Name", "a name has no full stop: those with one are the instrument's own");
                else if (names.TryGetValue(name, out string other)) Error(i.Id, "Name", "\"" + name + "\" is already the name of " + other);
                else names.Add(name, i.Id);
                if (!parameter) continue;
                float min = Number(i, "Minimum"), max = Number(i, "Maximum"), start = Number(i, "Default");
                if (min >= max) Error(i.Id, "Maximum", "the maximum must be above the minimum");
                else if (start < min || start > max) Error(i.Id, "Default", "the default is outside the range");
                if ((ParamTaper)(int)Number(i, "Taper") == ParamTaper.Exponential && min <= 0f) Error(i.Id, "Taper", "an exponential taper needs a minimum above 0");
            }
            int perNote = _items.Count(i => i.PerNote);
            if (perNote > GraphLayout.MaxPerNote) Error(null, null, perNote + " parameters are per note, and a graph can have " + GraphLayout.MaxPerNote);
        }

        // ------------------------------------------------------------------ the two sides of Voice Mix

        static bool HasRestOfNote(Item i)
        {
            for (int k = 0; k < i.feeds.Length; k++)
                if (i.feeds[k] == null && (i.info.inputs[k].rest == PortRest.NotePitch || i.info.inputs[k].rest == PortRest.NoteGate)) return true;
            return false;
        }

        /// <summary>
        /// A node belongs to the notes when something of a note reaches it, and when its sound goes
        /// into a Voice Mix. All others are shared, a free modulator that moves the notes included.
        /// </summary>
        void Divide()
        {
            var readers = _items.ToDictionary(i => i, i => new List<Item>());
            foreach (Item i in _items)
                foreach (Feed f in i.feeds) if (f != null) readers[f.from].Add(i);

            // After the notes: all that hears a Voice Mix. A Follower there makes a value, and values may go back.
            var stack = new Stack<Item>(Of(GraphOp.VoiceMix).SelectMany(m => readers[m]));
            while (stack.Count > 0)
            {
                Item i = stack.Pop();
                if (i.post || i.info.op == GraphOp.VoiceMix) continue;
                i.post = true;
                if (i.info.op != GraphOp.Follower) foreach (Item r in readers[i]) stack.Push(r);
            }

            // Before them: all that a Voice Mix hears.
            var before = new HashSet<Item>();
            foreach (Item mix in Of(GraphOp.VoiceMix))
                foreach (Feed f in mix.feeds) if (f != null) stack.Push(f.from);
            while (stack.Count > 0)
            {
                Item i = stack.Pop();
                if (i.post || i.info.op == GraphOp.VoiceMix || !before.Add(i)) continue;
                foreach (Feed f in i.feeds) if (f != null) stack.Push(f.from);
            }

            foreach (Item i in _items)
                if (i.info.id == "Note" || i.PerNote || (before.Contains(i) && (i.info.MakesAudio || HasRestOfNote(i)))) stack.Push(i);
            while (stack.Count > 0)
            {
                Item i = stack.Pop();
                if (i.voice) continue;
                i.voice = true;
                foreach (Item r in readers[i])
                    if (!r.post && r.info.op != GraphOp.VoiceMix && r.info.op != GraphOp.Output && r.info.op != GraphOp.Mode) stack.Push(r);
            }

            foreach (Item i in _items)
                for (int k = 0; k < i.feeds.Length; k++)
                {
                    Item from = i.feeds[k]?.from;
                    if (from == null) continue;
                    string port = i.info.inputs[k].id;
                    bool mix = i.info.op == GraphOp.VoiceMix;
                    if (from.voice && !i.voice && !mix)
                        Error(i.Id, port, from.Id + " belongs to a note, and this is shared by all of them: " + (i.info.inputs[k].kind == PortKind.Audio ? "let it go through a Voice Mix" : "do this before the Voice Mix"));
                    else if (i.info.inputs[k].kind == PortKind.Audio && (i.voice || mix) && !from.voice)
                        Error(i.Id, port, from.Id + " is heard after the notes are added together: its sound cannot go back into a note");
                }
        }

        // ------------------------------------------------------------------ the order

        /// <summary>A feedback becomes two items, so that the loop is cut between them.</summary>
        void Split()
        {
            foreach (Item i in _items.Where(i => i.info.op == GraphOp.FeedbackRead).ToList())
                _items.Add(new Item { node = i.node, info = i.info, feeds = i.feeds, index = _items.Count, reached = true, voice = i.voice, post = i.post, reader = i });
        }

        /// <summary>What must have run before an item, of the sounds or of the values.</summary>
        static IEnumerable<Item> Needs(Item i, bool sounds)
        {
            // Values: a writer takes none. Sounds: a reader waits for none.
            if (sounds ? i.info.op == GraphOp.FeedbackRead && !i.IsWriter : i.IsWriter) yield break;
            // What goes round is read before more is written, even when no loop is closed.
            if (sounds && i.IsWriter) yield return i.reader;
            for (int k = 0; k < i.feeds.Length; k++)
                if (i.feeds[k] != null && i.info.inputs[k].kind == PortKind.Audio == sounds) yield return i.feeds[k].from;
        }

        static bool HasSound(Item i) => i.info.MakesAudio || i.info.op == GraphOp.Follower || i.info.op == GraphOp.Output || i.info.op == GraphOp.VoiceMix;

        List<Item> Order(bool sounds)
        {
            List<Item> all = _items.Where(i => !sounds || HasSound(i)).ToList();
            var waits = all.ToDictionary(i => i, i => new HashSet<Item>(Needs(i, sounds)));
            var order = new List<Item>();
            var done = new HashSet<Item>();
            // The notes first, then what hears them; among those that could run, one that continues the last.
            while (order.Count < all.Count)
            {
                Item next = null;
                Item last = order.Count > 0 ? order[order.Count - 1] : null;
                foreach (Item i in all)
                {
                    if (done.Contains(i) || !waits[i].IsSubsetOf(done)) continue;
                    if (next == null) next = i;
                    if (last == null || !waits[i].Contains(last)) continue;
                    next = i;
                    break;
                }
                if (next == null)
                {
                    ReportLoops(all.Where(i => !done.Contains(i)).ToList(), waits, sounds);
                    return order;
                }
                done.Add(next);
                order.Add(next);
            }
            return order;
        }

        void ReportLoops(List<Item> left, Dictionary<Item, HashSet<Item>> waits, bool sounds)
        {
            // What only waits for a loop, or only feeds one, is not in it.
            for (bool changed = true; changed;)
                changed = left.RemoveAll(i => !waits[i].Any(left.Contains) || !left.Any(j => waits[j].Contains(i))) > 0;
            string names = string.Join(", ", left.Select(i => i.Id));
            foreach (Item i in left)
                Error(i.Id, null, "it is in a loop: " + names + ". " + (sounds ? "A loop of sound goes through a Feedback" : "Values cannot go round: a loop can only be one of sound"));
        }
    }
}
