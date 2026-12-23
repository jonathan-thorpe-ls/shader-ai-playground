using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The streams in flight of a channel (plan of Phase 5, D12): a line each, with a bar for each number
    /// within the range of its field and a swatch for a colour. It reads the channel's table, which
    /// anyone may, and adds nothing to the channel. Its lines are kept and used again.
    /// </summary>
    public sealed class LinkStreamBars : VisualElement
    {
        /// <summary>The most streams drawn; the line below says how many more there are.</summary>
        public const int Most = 8;

        private sealed class Cell
        {
            public int Offset;
            public float Least, Width;
            public bool IsColour, IsId;
            public VisualElement Fill;
            public Label Value;
            public float[] Shown;
        }

        private sealed class Line
        {
            public VisualElement Root;
            public Label Id;
            public long Shown = long.MinValue;
            public bool Ended;
            public readonly List<Cell> Cells = new();
        }

        private readonly ControlChannel _channel;
        private readonly LinkGraphSchema _schema;
        private readonly List<Line> _lines = new();
        private readonly Label _more = LinkUi.Text("", 0f, LinkUi.Dim, "more");

        public LinkStreamBars(ControlChannel channel, LinkGraphSchema schema)
        {
            _channel = channel;
            _schema = schema;
            name = "streams-" + channel.Name;
            Add(_more);
            Refresh();
        }

        /// <summary>Streams drawn at the last <see cref="Refresh"/>.</summary>
        public int Drawn { get; private set; }

        public void Refresh()
        {
            int n = 0;
            ReadOnlySpan<int> active = _channel.ActiveStrands;
            foreach (int strand in active)
            {
                if (n == Most) break;
                if (n == _lines.Count) _lines.Add(NewLine());
                Write(_lines[n++], strand);
            }
            for (int i = 0; i < _lines.Count; i++) _lines[i].Root.style.display = i < n ? DisplayStyle.Flex : DisplayStyle.None;
            Drawn = n;
            string more = active.Length > n ? $"and {active.Length - n} more" : n == 0 ? "no stream" : "";
            if (_more.text != more) _more.text = more;
        }

        private Line NewLine()
        {
            Line line = new() { Root = LinkUi.Row() };
            line.Root.Add(line.Id = LinkUi.Text("", 52f));
            foreach (LinkGraphField f in _schema.Fields)
            {
                // The orientation of a quaternion says nothing as four bars.
                if (f.Type == LinkGraphType.Quaternion) continue;
                // A field stays whole when the line is too long for the window.
                VisualElement whole = LinkUi.Row();
                whole.style.flexWrap = Wrap.NoWrap;
                whole.style.flexShrink = 0;
                line.Root.Add(whole);
                whole.Add(LinkUi.Text(f.Name, 0f, LinkUi.Dim));
                LinkRange r = f.Range ?? LinkCompiledGraph.NoneDeclared;
                int cells = f.Type == LinkGraphType.Colour ? 1 : f.Width;
                for (int k = 0; k < cells; k++)
                {
                    Cell c = new() { Offset = f.Offset + k, Least = r.Least, Width = r.Most - r.Least, IsColour = f.Type == LinkGraphType.Colour, IsId = f.Type == LinkGraphType.Id };
                    c.Shown = new float[c.IsColour ? 4 : 1];
                    Array.Fill(c.Shown, float.NaN);
                    if (!c.IsId)
                    {
                        VisualElement track = new();
                        track.style.width = c.IsColour ? 18 : 46;
                        track.style.height = 8;
                        track.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
                        track.style.marginRight = 4;
                        c.Fill = new VisualElement();
                        c.Fill.style.height = 8;
                        c.Fill.style.backgroundColor = LinkUi.Accent;
                        if (c.IsColour) c.Fill.style.width = Length.Percent(100f);
                        track.Add(c.Fill);
                        whole.Add(track);
                    }
                    if (!c.IsColour) whole.Add(c.Value = LinkUi.Text("", 46f));
                    line.Cells.Add(c);
                }
            }
            Insert(_lines.Count, line.Root);
            return line;
        }

        private void Write(Line line, int strand)
        {
            StreamView view = _channel.View(strand);
            if (line.Shown != view.Id.Value || line.Ended != view.IsReleased)
            {
                line.Shown = view.Id.Value;
                line.Ended = view.IsReleased;
                line.Id.text = "#" + view.Id.Value;
                line.Root.style.opacity = view.IsReleased ? 0.5f : 1f;
            }
            ReadOnlySpan<float> values = _channel.Values(strand);
            foreach (Cell c in line.Cells)
            {
                bool changed = false;
                for (int k = 0; k < c.Shown.Length; k++)
                {
                    float v = values[c.Offset + k];
                    if (v.Equals(c.Shown[k])) continue;
                    c.Shown[k] = v;
                    changed = true;
                }
                if (!changed) continue;
                if (c.IsColour)
                {
                    c.Fill.style.backgroundColor = new Color(c.Shown[0], c.Shown[1], c.Shown[2], Mathf.Max(c.Shown[3], 0.15f));
                    continue;
                }
                c.Value.text = c.IsId ? ((long)c.Shown[0]).ToString() : LinkUi.Number(c.Shown[0]);
                if (c.Fill != null) c.Fill.style.width = Length.Percent(100f * Mathf.Clamp01(c.Width > 0f ? (c.Shown[0] - c.Least) / c.Width : 0f));
            }
        }
    }
}
