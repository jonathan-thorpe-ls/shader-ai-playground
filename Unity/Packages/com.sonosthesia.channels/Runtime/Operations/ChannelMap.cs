using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// Writes each stream of its input as a stream of its output, field by field (Design §9.2,
    /// plan §5.2): each assignment sets an output field, or one component of it, from an input
    /// field (or one component), a built-in value or a constant, through an optional range,
    /// curve, step and gradient, at the begin or all through the stream. A fixed output field
    /// takes its value at the begin, a final one at the end. An output field with no assignment
    /// copies the input field of the same name and type, and otherwise keeps its default; with
    /// no assignment at all, the map copies what matches, and into a channel with a lower
    /// maximum it is a limit on the number of streams (D8).
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Channel Map")]
    public sealed class ChannelMap : FollowOperation
    {
        private struct Compiled
        {
            public MapAssignment Assignment;
            public int Component;      // -1 for the whole field
            public int Width;          // the floats written
            public int SourceOffset;
            public int SourceWidth;
            public bool Gradient;
            public bool AtBeginOnly;
        }

        private struct FieldPlan
        {
            public ChannelFieldHandle Handle;
            public int CopyFrom;       // input offset of the field of the same name and type, or -1
            public int First;
            public int Count;
            public int AtBeginMask;    // components held from the begin
            public bool Updates;       // a changing field written every step
        }

        [Tooltip("The channel read.")]
        [SerializeField] private string input = "input";

        [Tooltip("The channel written: a row of the same hub, written by this operation only.")]
        [SerializeField] private string output = "output";

        [Tooltip("Each sets an output field, or one component of it. An output field with no assignment copies the input field of the same name and type.")]
        [SerializeField] private List<MapAssignment> assignments = new();

        private Compiled[] _compiled = Array.Empty<Compiled>();
        private FieldPlan[] _plans = Array.Empty<FieldPlan>();
        private float[] _held = Array.Empty<float>();
        private int _width;

        public string Input => input;
        public string Output => output;
        public IReadOnlyList<MapAssignment> Assignments => assignments;

        /// <summary>Sets the map; for builders and tests.</summary>
        public void Configure(string inputChannel, string outputChannel, params MapAssignment[] list)
        {
            input = inputChannel;
            output = outputChannel;
            assignments = new List<MapAssignment>(list ?? Array.Empty<MapAssignment>());
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        // ---------------------------------------------------------------- configuration

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema source = GetInput(0).Schema;
            ChannelSchema destination = GetOutput(0).Schema;
            _width = destination.Width;
            List<Compiled>[] byField = new List<Compiled>[destination.FieldCount];
            int[] assigned = new int[destination.FieldCount];

            for (int i = 0; i < assignments.Count; i++)
            {
                MapAssignment assignment = assignments[i];
                if (assignment == null) continue;
                string label = $"Assignment {i + 1} ('{assignment.output}')";
                if (!TryParse(destination, assignment.output, out ChannelFieldHandle target, out int component, out string error))
                {
                    problems.Add($"{label}: {error}");
                    continue;
                }
                int targetWidth = component >= 0 ? 1 : target.Width;

                int sourceOffset = 0, sourceWidth = 1;
                if (assignment.source == MapSource.Field)
                {
                    if (!TryParse(source, assignment.field, out ChannelFieldHandle from, out int fromComponent, out error))
                    {
                        problems.Add($"{label}: the input {error}");
                        continue;
                    }
                    sourceOffset = from.Offset + Math.Max(0, fromComponent);
                    sourceWidth = fromComponent >= 0 ? 1 : from.Width;
                }

                bool gradient = assignment.useGradient;
                if (gradient)
                {
                    if (component >= 0 || target.Type != ChannelFieldType.Color || sourceWidth != 1)
                    {
                        problems.Add($"{label}: a gradient writes a whole colour field from a float source.");
                        continue;
                    }
                }
                else if (sourceWidth != targetWidth && sourceWidth != 1)
                {
                    problems.Add($"{label}: the source has {sourceWidth} components and the output {targetWidth}; " +
                                 "name one component of each, or fields of the same type.");
                    continue;
                }

                int mask = component >= 0 ? 1 << component : (1 << target.Width) - 1;
                if ((assigned[target.Index] & mask) != 0)
                    problems.Add($"{label}: '{assignment.output}' is assigned more than once; the last assignment wins.");
                assigned[target.Index] |= mask;

                byField[target.Index] ??= new List<Compiled>();
                byField[target.Index].Add(new Compiled
                {
                    Assignment = assignment,
                    Component = component,
                    Width = targetWidth,
                    SourceOffset = sourceOffset,
                    SourceWidth = sourceWidth,
                    Gradient = gradient,
                    AtBeginOnly = assignment.when == MapWhen.AtBegin || target.Mode == ChannelFieldMode.Fixed,
                });
            }

            List<Compiled> compiled = new();
            List<FieldPlan> plans = new();
            foreach (ChannelField field in destination.Fields)
            {
                List<Compiled> list = byField[field.Index];
                if (list == null) continue;
                ExcludeFromCopy(0, field.Handle);
                FieldPlan plan = new()
                {
                    Handle = field.Handle,
                    CopyFrom = source.TryGetHandle(field.Name, field.Type, out ChannelFieldHandle same) ? same.Offset : -1,
                    First = compiled.Count,
                    Count = list.Count,
                };
                bool always = false;
                foreach (Compiled entry in list)
                {
                    int mask = entry.Component >= 0 ? 1 << entry.Component : (1 << field.Width) - 1;
                    if (entry.AtBeginOnly) plan.AtBeginMask |= mask;
                    else plan.AtBeginMask &= ~mask;
                    always |= !entry.AtBeginOnly;
                }
                plan.Updates = field.Mode == ChannelFieldMode.Changing && (always || plan.CopyFrom >= 0);
                compiled.AddRange(list);
                plans.Add(plan);
            }
            _compiled = compiled.ToArray();
            _plans = plans.ToArray();
            EnsureHeld(SlotCapacity);
        }

        /// <summary>"pitch" or "position.x": the field and the component (-1 for the whole field).</summary>
        private static bool TryParse(ChannelSchema schema, string text, out ChannelFieldHandle field, out int component, out string error)
        {
            field = default;
            component = -1;
            error = null;
            string name = text?.Trim() ?? "";
            int dot = name.IndexOf('.');
            string part = dot >= 0 ? name.Substring(dot + 1) : null;
            if (dot >= 0) name = name.Substring(0, dot);
            if (!schema.TryGetHandle(name, out field))
            {
                error = $"field '{text}' is not in the schema '{schema.Name}' (fields: {FieldNames(schema)}).";
                return false;
            }
            if (part == null) return true;
            component = part.ToLowerInvariant() switch
            {
                "x" or "r" => 0,
                "y" or "g" => 1,
                "z" or "b" => 2,
                "w" or "a" => 3,
                _ => -2,
            };
            if (component < 0 || component >= field.Width)
            {
                error = $"'{text}': '{part}' is not a component of a {field.Type.TextName()} field.";
                return false;
            }
            return true;
        }

        private static string FieldNames(ChannelSchema schema)
        {
            if (schema.FieldCount == 0) return "none";
            string[] names = new string[schema.FieldCount];
            for (int i = 0; i < names.Length; i++) names[i] = schema[i].Name;
            return string.Join(", ", names);
        }

        protected override void OnSlotCapacityChanged(int capacity) => EnsureHeld(capacity);

        private void EnsureHeld(int slots)
        {
            if (_held.Length < slots * _width)
                Array.Resize(ref _held, slots * _width);
        }

        // ---------------------------------------------------------------- following

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowBegin(slot, stream, writer, id);
            Span<float> row = _held.AsSpan(slot * _width, _width);
            foreach (FieldPlan plan in _plans)
            {
                Span<float> values = row.Slice(plan.Handle.Offset, plan.Handle.Width);
                Fill(plan, stream, values, all: true);
                if (plan.Handle.Mode != ChannelFieldMode.Final)
                    writer.Set(id, plan.Handle, values);
            }
        }

        protected override void OnFollowUpdate(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, double time)
        {
            base.OnFollowUpdate(slot, stream, writer, id, time);
            if (!stream.IsValid) return;
            Span<float> row = _held.AsSpan(slot * _width, _width);
            ReadOnlySpan<float> input = stream.Values;
            foreach (FieldPlan plan in _plans)
            {
                if (!plan.Updates) continue;
                Span<float> values = row.Slice(plan.Handle.Offset, plan.Handle.Width);
                if (plan.CopyFrom >= 0)
                    for (int c = 0; c < values.Length; c++)
                        if ((plan.AtBeginMask & (1 << c)) == 0)
                            values[c] = input[plan.CopyFrom + c];
                for (int k = plan.First; k < plan.First + plan.Count; k++)
                    if (!_compiled[k].AtBeginOnly)
                        Apply(_compiled[k], stream, values);
                writer.Set(id, plan.Handle, values);
            }
        }

        protected override void OnFollowEnd(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowEnd(slot, stream, writer, id);
            Span<float> row = _held.AsSpan(slot * _width, _width);
            foreach (FieldPlan plan in _plans)
            {
                if (plan.Handle.Mode != ChannelFieldMode.Final) continue;
                Span<float> values = row.Slice(plan.Handle.Offset, plan.Handle.Width);
                Fill(plan, stream, values, all: true);
                writer.Set(id, plan.Handle, values);
            }
        }

        private void Fill(in FieldPlan plan, in StreamView stream, Span<float> values, bool all)
        {
            plan.Handle.Type.WriteDefault(values);
            if (plan.CopyFrom >= 0)
                stream.Values.Slice(plan.CopyFrom, values.Length).CopyTo(values);
            for (int k = plan.First; k < plan.First + plan.Count; k++)
                if (all || !_compiled[k].AtBeginOnly)
                    Apply(_compiled[k], stream, values);
        }

        private static void Apply(in Compiled entry, in StreamView stream, Span<float> values)
        {
            MapAssignment assignment = entry.Assignment;
            Span<float> one = stackalloc float[1];
            ReadOnlySpan<float> source = one;
            switch (assignment.source)
            {
                case MapSource.Field:
                    source = stream.Values.Slice(entry.SourceOffset, entry.SourceWidth);
                    break;
                case MapSource.BuiltIn:
                    one[0] = stream.GetBuiltIn(assignment.builtIn);
                    break;
                default:
                    one[0] = assignment.constant;
                    break;
            }

            if (entry.Gradient)
            {
                Color colour = assignment.gradient != null ? assignment.gradient.Evaluate(assignment.Normalised(source[0])) : Color.clear;
                values[0] = colour.r;
                values[1] = colour.g;
                values[2] = colour.b;
                values[3] = colour.a;
                return;
            }
            if (entry.Component >= 0)
            {
                values[entry.Component] = assignment.Shape(source[0]);
                return;
            }
            for (int c = 0; c < entry.Width; c++)
                values[c] = assignment.Shape(source[entry.SourceWidth == 1 ? 0 : c]);
        }
    }
}
