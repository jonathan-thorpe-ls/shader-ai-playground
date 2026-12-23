using System;
using System.Collections.Generic;

namespace Sonosthesia.Link.Graph
{
    /// <summary>
    /// A graph checked against the schemas of the two channels it works between (Graphs.md §5),
    /// compiled into a flat program on two rows of floats a stream: the <b>values</b> (the
    /// source's fields, the Stream node's three, the constants and the value of every output
    /// worked out) and the <b>state</b> of its nodes that remember. A port of
    /// <c>CompiledGraph</c> in <c>link-channels</c> (<c>graph.rs</c>), held to it by the graph
    /// fixtures of <c>Link/Specs/Fixtures/graph</c>. An evaluation allocates nothing.
    /// </summary>
    public sealed partial class LinkCompiledGraph
    {
        private enum OpKind : byte
        {
            Add, Sub, Mul, Div, Min, Max,
            Negate, Abs, Power, Clamp, Mix, Select, Scale, Shape, Quantise, Modulate, Gradient, Gather, Length, Hsv,
            Latch, Change, Smooth, OneEuro, Slew, Speed, Envelope, Tracked
        }

        private sealed class Op
        {
            public OpKind Kind;
            // Places in the values row, by the node's meaning (see Evaluate).
            public int A, B, C, D, Out, Out2, W, St;
            public float F0, F1, F2, F3;
            public bool Flag, Flag2;
            public LinkCurve Curve;
            public LinkStep Step;
            public LinkModulation Mod;
            public LinkStages Stages;
            public LinkKey[] Keys;
            /// <summary>Gradient stops, five floats each; Gather's sources.</summary>
            public float[] Stops;
            public int[] Sources;
        }

        private sealed class NodeState
        {
            public string Id;
            public string Key;
            public int Offset;
            public int Length;
        }

        private readonly List<Op> _ops = new();
        private readonly List<NodeState> _states = new();
        private int _streamAt;

        /// <summary>The values row of a new stream: zeros, the constants in place.</summary>
        public float[] Template { get; private set; } = Array.Empty<float>();
        public int StateWidth { get; private set; }
        /// <summary>The width of the source's row, which begins the values row.</summary>
        public int SourceWidth { get; private set; }
        public readonly List<LinkGraphDestField> Dest = new();
        public readonly List<LinkGraphError> Errors = new();

        /// <summary>What was assumed (Graphs.md §5): it stops nothing.</summary>
        public readonly List<LinkGraphError> Warnings = new();
        /// <summary>The source fields read on a path to a written destination field.</summary>
        public LinkFieldSet Reads;
        /// <summary>The destination fields written.</summary>
        public LinkFieldSet Writes;
        /// <summary>Whether a node worked out depends on time.</summary>
        public bool Time { get; private set; }
        /// <summary>Whether a node worked out may hold its stream.</summary>
        public bool Holds { get; private set; }
        /// <summary>Every output port worked out, the Source's and the Stream's.</summary>
        public readonly List<LinkGraphPortSlot> Ports = new();
        /// <summary>Node ids worked out, in order.</summary>
        public readonly List<string> Order = new();

        public LinkGraphSchema From { get; private set; }
        public LinkGraphSchema To { get; private set; }

        public LinkGraphPortSlot Port(string name)
        {
            foreach (LinkGraphPortSlot p in Ports)
                if (p.Name == name)
                    return p;
            return null;
        }

        /// <summary>
        /// Copies the state of the nodes this graph shares with an earlier one (same id, type and
        /// type option) from that graph's state row (Graphs.md §6.5); the others start anew.
        /// </summary>
        public void CarryState(LinkCompiledGraph old, ReadOnlySpan<float> oldState, Span<float> newState)
        {
            newState.Clear();
            foreach (NodeState s in _states)
                foreach (NodeState o in old._states)
                    if (o.Id == s.Id && o.Key == s.Key && o.Length == s.Length)
                    {
                        oldState.Slice(o.Offset, o.Length).CopyTo(newState.Slice(s.Offset, s.Length));
                        break;
                    }
        }

        /// <summary>
        /// One evaluation of one stream (Graphs.md §6). The caller has written the source's
        /// fields at the start of <paramref name="row"/>. Returns whether a node holds the stream (§6.4).
        /// </summary>
        public bool Evaluate(Span<float> row, Span<float> state, in LinkGraphContext x)
        {
            int s = _streamAt;
            row[s] = x.Ended ? 0f : 1f;
            row[s + 1] = x.Age;
            row[s + 2] = x.SinceEnd;
            bool holding = false;
            for (int n = 0; n < _ops.Count; n++)
            {
                Op op = _ops[n];
                int w = op.W, o = op.Out, st = op.St;
                switch (op.Kind)
                {
                    case OpKind.Add:
                        for (int q = 0; q < w; q++) row[o + q] = row[op.A + q] + row[op.B + q];
                        break;
                    case OpKind.Sub:
                        for (int q = 0; q < w; q++) row[o + q] = row[op.A + q] - row[op.B + q];
                        break;
                    case OpKind.Mul:
                        for (int q = 0; q < w; q++) row[o + q] = row[op.A + q] * row[op.B + q];
                        break;
                    case OpKind.Div:
                        for (int q = 0; q < w; q++)
                        {
                            float v = row[op.B + q];
                            row[o + q] = v == 0f ? 0f : row[op.A + q] / v;
                        }
                        break;
                    case OpKind.Min:
                        for (int q = 0; q < w; q++) row[o + q] = LinkGraphMath.Min(row[op.A + q], row[op.B + q]);
                        break;
                    case OpKind.Max:
                        for (int q = 0; q < w; q++) row[o + q] = LinkGraphMath.Max(row[op.A + q], row[op.B + q]);
                        break;
                    case OpKind.Negate:
                        for (int q = 0; q < w; q++) row[o + q] = -row[op.A + q];
                        break;
                    case OpKind.Abs:
                        for (int q = 0; q < w; q++) row[o + q] = MathF.Abs(row[op.A + q]);
                        break;
                    case OpKind.Power:
                    {
                        float b = row[op.A], e = row[op.B];
                        row[o] = b > 0f ? MathF.Pow(b, e) : b == 0f && e == 0f ? 1f : 0f;
                        break;
                    }
                    case OpKind.Clamp:
                        row[o] = LinkGraphMath.Min(LinkGraphMath.Max(row[op.A], row[op.B]), row[op.C]);
                        break;
                    case OpKind.Mix:
                    {
                        float t = row[op.C];
                        for (int q = 0; q < w; q++) row[o + q] = row[op.A + q] + (row[op.B + q] - row[op.A + q]) * t;
                        break;
                    }
                    case OpKind.Select:
                    {
                        int pick = row[op.A] >= row[op.B] ? op.C : op.D;
                        for (int q = 0; q < w; q++) row[o + q] = row[pick + q];
                        break;
                    }
                    case OpKind.Scale:
                    {
                        float k = row[op.B];
                        for (int q = 0; q < w; q++) row[o + q] = row[op.A + q] * k;
                        break;
                    }
                    case OpKind.Shape:
                    {
                        // F0, F1: in; F2, F3: out.
                        float span = (float)(op.F1 - op.F0);
                        float t = span == 0f ? 0f : (float)((float)(row[op.A] - op.F0) / span);
                        if (op.Flag) t = LinkGraphMath.Clamp(t, 0f, 1f);
                        row[o] = op.F2 + op.Curve.Apply(t) * (op.F3 - op.F2);
                        break;
                    }
                    case OpKind.Quantise:
                        row[o] = op.Step.Apply(row[op.A]);
                        break;
                    case OpKind.Modulate:
                        row[o] = LinkGraphMath.Modulate(op.Mod, row[op.A], op.F0, row[op.B]);
                        break;
                    case OpKind.Gradient:
                    {
                        float t = row[op.A];
                        float[] p = op.Stops;
                        int count = p.Length / 5;
                        if (t <= p[0])
                            for (int q = 0; q < 4; q++) row[o + q] = p[1 + q];
                        else if (t >= p[(count - 1) * 5])
                            for (int q = 0; q < 4; q++) row[o + q] = p[(count - 1) * 5 + 1 + q];
                        else
                        {
                            for (int q = 0; q < 4; q++) row[o + q] = 0f;
                            for (int i = 0; i < count - 1; i++)
                            {
                                int a = i * 5, b = a + 5;
                                if (t < p[b])
                                {
                                    float u = p[b] > p[a] ? (t - p[a]) / (p[b] - p[a]) : 1f;
                                    for (int q = 0; q < 4; q++) row[o + q] = p[a + q + 1] + (p[b + q + 1] - p[a + q + 1]) * u;
                                    break;
                                }
                            }
                        }
                        break;
                    }
                    case OpKind.Gather:
                        for (int q = 0; q < w; q++) row[o + q] = row[op.Sources[q]];
                        break;
                    case OpKind.Length:
                    {
                        float sum = 0f;
                        for (int q = 0; q < w; q++) sum += row[op.A + q] * row[op.A + q];
                        row[o] = MathF.Sqrt(sum);
                        break;
                    }
                    case OpKind.Hsv:
                    {
                        float h = row[op.A] - MathF.Floor(row[op.A]);
                        float sat = LinkGraphMath.Clamp(row[op.B], 0f, 1f), val = LinkGraphMath.Clamp(row[op.C], 0f, 1f), alpha = row[op.D];
                        float h6 = h * 6f;
                        float f = h6 - MathF.Floor(h6);
                        int i = (((int)MathF.Floor(h6)) % 6 + 6) % 6;
                        float p = val * (1f - sat), q = val * (1f - f * sat), u = val * (1f - (1f - f) * sat);
                        float r, g, b;
                        switch (i)
                        {
                            case 0: r = val; g = u; b = p; break;
                            case 1: r = q; g = val; b = p; break;
                            case 2: r = p; g = val; b = u; break;
                            case 3: r = p; g = q; b = val; break;
                            case 4: r = u; g = p; b = val; break;
                            default: r = val; g = p; b = q; break;
                        }
                        row[o] = r;
                        row[o + 1] = g;
                        row[o + 2] = b;
                        row[o + 3] = alpha;
                        break;
                    }
                    case OpKind.Latch:
                        // At the begin: taken at the first evaluation. At the end: passed through
                        // while the source lives, taken at the first evaluation after its end.
                        if (op.Flag && !x.Ended)
                        {
                            for (int q = 0; q < w; q++) row[o + q] = row[op.A + q];
                            break;
                        }
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            for (int q = 0; q < w; q++) state[st + 1 + q] = row[op.A + q];
                        }
                        for (int q = 0; q < w; q++) row[o + q] = state[st + 1 + q];
                        break;
                    case OpKind.Change:
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            for (int q = 0; q < w; q++) state[st + 1 + q] = row[op.A + q];
                        }
                        for (int q = 0; q < w; q++)
                        {
                            float now = row[op.A + q], first = state[st + 1 + q];
                            row[o + q] = op.Flag ? first == 0f ? 0f : now / first : now - first;
                        }
                        break;
                    case OpKind.Smooth:
                        // F0 rise, F1 fall.
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            for (int q = 0; q < w; q++) state[st + 1 + q] = row[op.A + q];
                        }
                        else if (x.Dt > 0f)
                            for (int q = 0; q < w; q++)
                            {
                                float target = row[op.A + q], y = state[st + 1 + q];
                                float tau = target > y ? op.F0 : op.F1;
                                float k = tau <= 0f ? 1f : 1f - MathF.Exp(-x.Dt / tau);
                                state[st + 1 + q] = y + (target - y) * k;
                            }
                        for (int q = 0; q < w; q++) row[o + q] = state[st + 1 + q];
                        break;
                    case OpKind.OneEuro:
                        // F0 minCutoff, F1 beta, F2 dCutoff.
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            for (int q = 0; q < w; q++)
                            {
                                state[st + 1 + q] = row[op.A + q];
                                state[st + 1 + w + q] = 0f;
                            }
                        }
                        else if (x.Dt > 0f)
                            for (int q = 0; q < w; q++)
                            {
                                float val = row[op.A + q], y = state[st + 1 + q], d = state[st + 1 + w + q];
                                d += Alpha(op.F2, x.Dt) * ((val - y) / x.Dt - d);
                                float c = op.F0 + op.F1 * MathF.Abs(d);
                                state[st + 1 + w + q] = d;
                                state[st + 1 + q] = y + Alpha(c, x.Dt) * (val - y);
                            }
                        for (int q = 0; q < w; q++) row[o + q] = state[st + 1 + q];
                        break;
                    case OpKind.Slew:
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            state[st + 1] = row[op.A];
                        }
                        else if (x.Dt > 0f)
                        {
                            float d = row[op.A] - state[st + 1];
                            float up = op.F0 > 0f ? op.F0 * x.Dt : float.PositiveInfinity;
                            float down = op.F1 > 0f ? op.F1 * x.Dt : float.PositiveInfinity;
                            state[st + 1] += LinkGraphMath.Clamp(d, -down, up);
                        }
                        row[o] = state[st + 1];
                        break;
                    case OpKind.Speed:
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            state[st + 1] = 0f;
                            state[st + 2] = row[op.A];
                        }
                        else if (x.Dt > 0f)
                        {
                            float v = (row[op.A] - state[st + 2]) / x.Dt;
                            state[st + 2] = row[op.A];
                            float k = op.F0 <= 0f ? 1f : 1f - MathF.Exp(-x.Dt / op.F0);
                            state[st + 1] += (v - state[st + 1]) * k;
                        }
                        row[o] = state[st + 1];
                        break;
                    case OpKind.Envelope:
                    {
                        // A amplitude, B time, C modulation; Out value, Out2 weight; F0 amount; Flag holds.
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            state[st + 1] = row[op.A];
                            state[st + 2] = row[op.B] > 0f ? row[op.B] : 1f;
                        }
                        float a = state[st + 1], t = state[st + 2];
                        float wgt;
                        bool done;
                        if (op.Keys == null) wgt = op.Stages.Pulse(x.Age, t, out done);
                        else
                        {
                            float u = (float)(x.Age / t);
                            wgt = LinkGraphMath.Keys(op.Keys, u);
                            done = u >= op.Keys[op.Keys.Length - 1].T;
                        }
                        row[op.Out2] = wgt;
                        row[o] = LinkGraphMath.Modulate(op.Mod, wgt * a, op.F0, row[op.C]);
                        if (op.Flag && !done) holding = true;
                        break;
                    }
                    case OpKind.Tracked:
                    {
                        // A amplitude, B time, C releaseTime, D modulation; Flag holds, Flag2 track.
                        // State: begun, amplitude, time, released, level reached, release time.
                        if (state[st] == 0f)
                        {
                            state[st] = 1f;
                            state[st + 1] = row[op.A];
                            state[st + 2] = row[op.B];
                        }
                        if (op.Flag2 && !x.Ended) state[st + 1] = row[op.A];
                        if (x.Ended && state[st + 3] == 0f)
                        {
                            state[st + 3] = 1f;
                            if (op.Flag2) state[st + 1] = row[op.A];
                            state[st + 4] = op.Stages.Ads(x.EndAge, state[st + 2]);
                            state[st + 5] = LinkGraphMath.Stage((float)(op.Stages.Release * row[op.C]));
                        }
                        float wgt;
                        bool done = false;
                        if (!x.Ended) wgt = op.Stages.Ads(x.Age, state[st + 2]);
                        else
                        {
                            float l = state[st + 4], r = state[st + 5];
                            if (x.SinceEnd >= r)
                            {
                                wgt = 0f;
                                done = true;
                            }
                            else wgt = (float)(l * (float)(1f - LinkGraphMath.Ease(op.Stages.ReleaseEase, (float)(x.SinceEnd / r))));
                        }
                        row[op.Out2] = wgt;
                        row[o] = LinkGraphMath.Modulate(op.Mod, wgt * state[st + 1], op.F0, row[op.D]);
                        if (op.Flag && !done) holding = true;
                        break;
                    }
                }
            }
            return holding;
        }

        private static float Alpha(float cutoff, float dt) => 1f / (1f + 1f / (2f * MathF.PI * cutoff * dt));
    }
}
