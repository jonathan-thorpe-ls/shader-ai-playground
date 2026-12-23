using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Graph
{
    /// <summary>
    /// Works a mapping graph between two channels of a channel hub (Link plan §5.10, Graphs.md §6),
    /// as a route of the hub works it, with no Link client: each stream of the input begins a
    /// stream of the output, and the graph, run with a row of values and a row of state for each
    /// stream, writes the output's fields.
    /// <para>
    /// The moments of the hub's engine are the channel hub's: the input's begin (age 0), each step
    /// (the step is the tick: a graph of time moves at the frame rate) and the input's end. The
    /// output stream ends when the input does; when a node holds it (an envelope releasing), its
    /// tail is lengthened step by step, one <see cref="Margin"/> past the step, until the graph lets
    /// go or the bound of <see cref="Tail"/> is reached, as Control Channels' <i>Envelope</i> keeps
    /// its output. Final fields are written at the end, from the evaluation at the end; in the hub
    /// they are written when the stream's tail is over. A tail cannot be shortened, so an output
    /// is freed within one margin of the graph letting go.
    /// </para>
    /// <para>
    /// Fields the graph does not write keep their defaults: nothing is copied by name besides
    /// what the graph wires. The graph's errors are in <see cref="GraphErrors"/>, and in
    /// <see cref="ChannelOperation.Problems"/> as one line; the rest of the graph runs, as in the
    /// hub. Nothing is allocated while streams pass.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Link Graph Map")]
    public sealed class LinkGraphMap : FollowOperation
    {
        [Tooltip("The channel read.")]
        [SerializeField] private string input = "input";

        [Tooltip("The channel written: a row of the same hub, written by this operation only.")]
        [SerializeField] private string output = "output";

        [Tooltip("The graph: an asset of the editor's importer, or one holding the text of a .linkgraph.json file.")]
        [SerializeField] private LinkGraphAsset graph;

        [Tooltip("Or a .linkgraph.json file as a text asset, used when no graph asset is given.")]
        [SerializeField] private TextAsset graphFile;

        [Tooltip("Seconds a holding stream's tail is kept past each step: the most it outlives the graph letting go.")]
        [Min(0.001f)] [SerializeField] private float margin = 0.05f;

        [Tooltip("The most seconds an output stream outlives its input, as a route's tail.")]
        [Min(0f)] [SerializeField] private float tail = 10f;

        private LinkGraph _given;
        private LinkCompiledGraph _compiled;
        private LinkGraphSchema _from, _to;
        private readonly List<LinkGraphError> _errors = new();

        // The input's fields: their place in the channel's row and in the graph's.
        private int[] _inChannel = Array.Empty<int>(), _inGraph = Array.Empty<int>(), _inWidth = Array.Empty<int>();
        // The output's fields, by index.
        private ChannelFieldHandle[] _outHandles = Array.Empty<ChannelFieldHandle>();

        // A row of values, of state and of what was written, for each slot.
        private float[][] _values = Array.Empty<float[]>();
        private float[][] _state = Array.Empty<float[]>();
        private float[][] _sent = Array.Empty<float[]>();
        private double[] _lastEval = Array.Empty<double>();
        private bool[] _live = Array.Empty<bool>();
        private bool[] _holding = Array.Empty<bool>();
        private bool[] _letGo = Array.Empty<bool>();
        private int _newest = -1;

        public string Input => input;
        public string Output => output;
        public LinkGraphAsset GraphAsset => graph;
        public TextAsset GraphFile => graphFile;
        public float Margin => margin;
        public float Tail => tail;

        /// <summary>The graph checked against the two channels' schemas; null when there is none.</summary>
        public LinkCompiledGraph Compiled => _compiled;

        /// <summary>
        /// The errors of the graph against the two channels (Graphs.md §5), or a graph that cannot
        /// be read; then its warnings (<see cref="LinkGraphError.IsWarning"/>), which stop nothing
        /// and are not in <see cref="ChannelOperation.Problems"/>.
        /// </summary>
        public IReadOnlyList<LinkGraphError> GraphErrors => _errors;

        /// <summary>Output streams begun, input streams ended, streams the graph let go in their tail, and tails cut at <see cref="Tail"/>, since enabled.</summary>
        public long Begun { get; private set; }
        public long Ended { get; private set; }
        public long LetGo { get; private set; }
        public long TailCut { get; private set; }

        /// <summary>Output streams in their tail, held by the graph.</summary>
        public int Holding
        {
            get
            {
                int n = 0;
                for (int s = 0; s < _live.Length; s++)
                    if (_live[s] && _holding[s] && !_letGo[s])
                        n++;
                return n;
            }
        }

        /// <summary>Sets what the map reads and writes, and its graph asset; for builders and tests.</summary>
        public void Configure(string inputChannel, string outputChannel, LinkGraphAsset graphAsset, float marginSeconds = 0.05f, float tailSeconds = 10f)
        {
            input = inputChannel;
            output = outputChannel;
            graph = graphAsset;
            margin = Mathf.Max(0.001f, marginSeconds);
            tail = Mathf.Max(0f, tailSeconds);
            MarkChanged();
        }

        /// <summary>Sets the text asset of a graph file, used when there is no graph asset.</summary>
        public void SetGraphFile(TextAsset file)
        {
            graphFile = file;
            MarkChanged();
        }

        /// <summary>
        /// Gives the map a graph of its own, before its asset and its file: a graph changed while
        /// streams pass applies at the next step, and the nodes it keeps keep their state (Graphs.md §6.5).
        /// Null goes back to the asset.
        /// </summary>
        public void SetGraph(LinkGraph value)
        {
            _given = value;
            MarkChanged();
        }

        // ---------------------------------------------------------------- FollowOperation

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        private LinkGraph ReadGraph(out string problem)
        {
            problem = null;
            if (_given != null) return _given;
            if (graph != null) return graph.TryRead(out LinkGraph g, out _, out problem) ? g : null;
            if (graphFile != null) return LinkGraphAsset.TryRead(graphFile.text, out LinkGraph g, out _, out problem) ? g : null;
            problem = "No graph: give a graph asset or a .linkgraph.json file.";
            return null;
        }

        /// <summary>Compiles again when the ranges of <see cref="LinkSchemaRanges"/> are not those its schemas were given.</summary>
        public void RefreshRanges()
        {
            if (_from == null || _to == null) return;
            if (Changed(_from) || Changed(_to)) MarkChanged();

            static bool Changed(LinkGraphSchema s)
            {
                foreach (LinkGraphField f in s.Fields)
                {
                    LinkRange? now = LinkSchemaRanges.TryGet(s.Name, f.Name, out LinkRange r) ? r : null;
                    if (!Nullable.Equals(now, f.Range)) return true;
                }
                return false;
            }
        }

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema inSchema = GetInput(0).Schema, outSchema = GetOutput(0).Schema;
            _errors.Clear();
            LinkGraph g = ReadGraph(out string problem);
            LinkCompiledGraph before = _compiled;
            float[][] beforeState = _state;
            _from = LinkGraphChannelSchemas.Of(inSchema);
            _to = LinkGraphChannelSchemas.Of(outSchema);
            if (g == null)
            {
                _compiled = null;
                _errors.Add(new LinkGraphError(null, null, LinkGraphError.Invalid, problem));
                problems.Add(problem);
            }
            else
            {
                _compiled = LinkCompiledGraph.Compile(g, _from, _to);
                _errors.AddRange(_compiled.Errors);
                _errors.AddRange(_compiled.Warnings);
                if (_compiled.Errors.Count > 0)
                    problems.Add(_compiled.Errors.Count == 1 ? $"The graph has an error: {_errors[0].Line}" : $"The graph has {_compiled.Errors.Count} errors; the first: {_errors[0].Line}");
            }

            int n = inSchema.FieldCount;
            _inChannel = new int[n];
            _inGraph = new int[n];
            _inWidth = new int[n];
            for (int i = 0; i < n; i++)
            {
                _inChannel[i] = inSchema[i].Offset;
                _inGraph[i] = _from.Fields[i].Offset;
                _inWidth[i] = inSchema[i].Width;
            }
            _outHandles = new ChannelFieldHandle[outSchema.FieldCount];
            for (int i = 0; i < _outHandles.Length; i++) _outHandles[i] = outSchema[i].Handle;

            // Rows for the new graph; the streams in flight keep their source and the state of the nodes kept.
            int slots = _values.Length;
            float[][] values = new float[slots][], state = new float[slots][], sent = new float[slots][];
            for (int s = 0; s < slots; s++)
            {
                values[s] = NewValues();
                state[s] = new float[_compiled?.StateWidth ?? 0];
                sent[s] = new float[_to.Width];
                _to.WriteDefaults(sent[s]);
                if (!_live[s] || _compiled == null) continue;
                Array.Copy(_values[s], values[s], Math.Min(Math.Min(_values[s].Length, values[s].Length), _from.Width));
                if (before != null && beforeState[s] != null) _compiled.CarryState(before, beforeState[s], state[s]);
                if (_sent[s] != null && _sent[s].Length == sent[s].Length) Array.Copy(_sent[s], sent[s], sent[s].Length);
            }
            _values = values;
            _state = state;
            _sent = sent;
        }

        private float[] NewValues() => _compiled != null ? (float[])_compiled.Template.Clone() : Array.Empty<float>();

        protected override void OnSlotCapacityChanged(int capacity)
        {
            int old = _values.Length;
            if (old >= capacity) return;
            Array.Resize(ref _values, capacity);
            Array.Resize(ref _state, capacity);
            Array.Resize(ref _sent, capacity);
            Array.Resize(ref _lastEval, capacity);
            Array.Resize(ref _live, capacity);
            Array.Resize(ref _holding, capacity);
            Array.Resize(ref _letGo, capacity);
            for (int s = old; s < capacity; s++)
            {
                _values[s] = NewValues();
                _state[s] = new float[_compiled?.StateWidth ?? 0];
                _sent[s] = new float[_to?.Width ?? 0];
            }
        }

        private void CopySource(int slot, in StreamView view)
        {
            if (!view.IsValid) return;
            ReadOnlySpan<float> from = view.Values;
            float[] row = _values[slot];
            for (int i = 0; i < _inChannel.Length; i++)
                from.Slice(_inChannel[i], _inWidth[i]).CopyTo(new Span<float>(row, _inGraph[i], _inWidth[i]));
        }

        private bool Evaluate(int slot, double time, bool begin)
        {
            double b = BeginTimeOf(slot);
            bool ended = HasEnded(slot);
            double e = ended ? EndTimeOf(slot) : 0.0;
            LinkGraphContext ctx = new()
            {
                Age = (float)Math.Max(0.0, time - b),
                Dt = begin ? 0f : (float)Math.Max(0.0, time - _lastEval[slot]),
                Ended = ended,
                SinceEnd = ended ? (float)Math.Max(0.0, time - e) : 0f,
                EndAge = ended ? (float)(e - b) : 0f
            };
            _lastEval[slot] = time;
            return _compiled.Evaluate(_values[slot], _state[slot], ctx);
        }

        /// <summary>Writes the destination fields of a mode: every one, or only those that changed.</summary>
        private void Write(int slot, in ChannelWriter writer, StreamId id, bool fixedToo, bool changing, bool finals, bool onlyChanged)
        {
            float[] row = _values[slot], sent = _sent[slot];
            List<LinkGraphDestField> dest = _compiled.Dest;
            for (int k = 0; k < dest.Count; k++)
            {
                LinkGraphDestField d = dest[k];
                bool due = d.Mode switch
                {
                    LinkGraphMode.Fixed => fixedToo,
                    LinkGraphMode.Changing => changing,
                    _ => finals
                };
                if (!due) continue;
                if (onlyChanged)
                {
                    bool same = true;
                    for (int q = 0; q < d.Width && same; q++) same = row[d.Value + q] == sent[d.Offset + q];
                    if (same) continue;
                }
                writer.Set(id, _outHandles[d.Index], new ReadOnlySpan<float>(row, d.Value, d.Width));
                Array.Copy(row, d.Value, sent, d.Offset, d.Width);
            }
        }

        protected override void OnFollowBegin(int slot, in StreamView inputView, in ChannelWriter writer, StreamId id)
        {
            _live[slot] = true;
            _holding[slot] = false;
            _letGo[slot] = false;
            if (_compiled == null) return;
            float[] row = _values[slot];
            Array.Copy(_compiled.Template, row, _compiled.Template.Length);
            CopySource(slot, inputView);
            Array.Clear(_state[slot], 0, _state[slot].Length);
            _to.WriteDefaults(_sent[slot]);
            Evaluate(slot, BeginTimeOf(slot), begin: true);
            // The stream is pending: its fixed and changing fields are written.
            Write(slot, writer, id, fixedToo: true, changing: true, finals: false, onlyChanged: false);
            _newest = slot;
            Begun++;
        }

        protected override void OnFollowUpdate(int slot, in StreamView inputView, in ChannelWriter writer, StreamId id, double time)
        {
            if (_compiled == null || !_live[slot] || _letGo[slot]) return;
            bool ended = HasEnded(slot);
            if (!ended) CopySource(slot, inputView);
            bool holding = Evaluate(slot, time, begin: false);
            if (ended)
            {
                double since = time - EndTimeOf(slot);
                if (!holding)
                {
                    // The graph lets go: the tail is not lengthened again and lapses within a margin.
                    _letGo[slot] = true;
                    LetGo++;
                    return;
                }
                if (since >= tail)
                {
                    _letGo[slot] = true;
                    TailCut++;
                    return;
                }
                writer.ExtendTail(id, since + margin);
            }
            Write(slot, writer, id, fixedToo: false, changing: true, finals: false, onlyChanged: true);
        }

        protected override void OnFollowEnd(int slot, in StreamView inputView, in ChannelWriter writer, StreamId id)
        {
            Ended++;
            if (_compiled == null || !_live[slot]) return;
            CopySource(slot, inputView);
            _holding[slot] = Evaluate(slot, EndTimeOf(slot), begin: false) && tail > 0f;
            Write(slot, writer, id, fixedToo: false, changing: true, finals: true, onlyChanged: true);
        }

        // At the end only a margin is kept: when the graph lets go is not known yet.
        protected override double KeepUntil(int slot, in StreamView inputView) =>
            _holding[slot] ? inputView.EndTime + margin : inputView.EndTime;

        // ---------------------------------------------------------------- the probe

        /// <summary>The value at a port (<c>node.port</c>) of the newest stream begun, while its slot is followed: for an Inspector or the editor's live values.</summary>
        public bool TryGetPort(string port, out ReadOnlySpan<float> value)
        {
            value = default;
            LinkGraphPortSlot p = _compiled?.Port(port);
            if (p == null || _newest < 0 || _newest >= _live.Length || !_live[_newest]) return false;
            value = new ReadOnlySpan<float>(_values[_newest], p.Offset, p.Width);
            return true;
        }

        /// <summary>The age of the newest stream at its last evaluation, in seconds, and whether its input has ended.</summary>
        public bool TryGetNewest(out double age, out bool ended)
        {
            age = 0;
            ended = false;
            if (_compiled == null || _newest < 0 || _newest >= _live.Length || !_live[_newest]) return false;
            age = _lastEval[_newest] - BeginTimeOf(_newest);
            ended = HasEnded(_newest);
            return true;
        }
    }
}
