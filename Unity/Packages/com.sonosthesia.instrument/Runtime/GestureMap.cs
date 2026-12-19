using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// Follows a contact channel (<c>collision</c> or <c>touch</c>) and writes a gesture channel,
    /// one stream for each, through a <see cref="GestureMapping"/> (Design §6). The fixed fields
    /// are worked out at the begin, the changing ones at every step while the contact lasts, and
    /// <c>lift</c> at the end. The pitch is that of the object hit: the stream's <c>source</c>
    /// endpoint, or the object above it, carries a <see cref="GesturePitch"/> (D8). A gesture
    /// stream remembers its contact as its parent.
    /// <para>
    /// The mapping is read again when it changes, so it can be edited while a scene plays. Terms
    /// that do not fit the input channel are reported in <see cref="ChannelOperation.Problems"/>
    /// and left out. Nothing allocates per stream or per step once the slots have grown.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Instrument/Gesture Map")]
    public sealed class GestureMap : FollowOperation
    {
        private enum InputKind : byte { Field, SurfaceX, SurfaceY }

        private struct CompiledTerm
        {
            public GestureTerm Term;
            public InputKind Kind;
            public int Offset;
            public int Entry;
            public int Index;
        }

        private struct CompiledField
        {
            public GestureField Field;
            public GestureCombine Combine;
            public float OutputFrom, OutputTo, Min, Max;
            public int First, Count, Entry;
        }

        private enum PointKind : byte { None, World, Unscaled }

        private struct SlotState
        {
            public SurfaceFrame Surface;
            public float Pitch;
        }

        [Tooltip("The contact channel read: a collision or touch channel of the same hub.")]
        [SerializeField] private string input = "collision";

        [Tooltip("The gesture channel written: a row of schema 'gesture' of the same hub, written by this operation only.")]
        [SerializeField] private string output = "gestures";

        [Tooltip("What each gesture field is made of.")]
        [SerializeField] private GestureMapping mapping;

        [Tooltip("The pitch of a stream whose object hit has no Gesture Pitch.")]
        [Range(0f, 127f)] [SerializeField] private float defaultPitch = GestureSchema.DefaultPitch;

        private CompiledTerm[] _terms = Array.Empty<CompiledTerm>();
        private CompiledField[] _fixed = Array.Empty<CompiledField>();
        private CompiledField[] _changing = Array.Empty<CompiledField>();
        private CompiledField[] _final = Array.Empty<CompiledField>();
        private readonly ChannelFieldHandle[] _out = new ChannelFieldHandle[GestureSchema.FieldCount];
        private readonly int[] _outComponents = new int[GestureSchema.FieldCount];
        private float[] _values = Array.Empty<float>();
        private SlotState[] _slotStates = Array.Empty<SlotState>();
        private ChannelFieldHandle _source, _point;
        private PointKind _pointKind;
        private int _configuredVersion = int.MinValue;
        private GestureMapping _configuredMapping;

        public string Input => input;
        public string Output => output;
        public GestureMapping Mapping => mapping;
        public float DefaultPitch => defaultPitch;

        /// <summary>Gesture streams begun since the map was enabled.</summary>
        public long GesturesBegun { get; private set; }

        /// <summary>Sets the map; for builders and tests.</summary>
        public void Configure(string inputChannel, string outputChannel, GestureMapping gestureMapping, float pitchWhenNone = GestureSchema.DefaultPitch)
        {
            input = inputChannel;
            output = outputChannel;
            mapping = gestureMapping;
            defaultPitch = Mathf.Clamp(pitchWhenNone, 0f, 127f);
            MarkChanged();
        }

        /// <summary>Changes the mapping while it runs (the comparison scene).</summary>
        public void SetMapping(GestureMapping gestureMapping)
        {
            mapping = gestureMapping;
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        protected override void OnEnable()
        {
            GestureSchema.EnsureRegistered();
            base.OnEnable();
        }

        // ------------------------------------------------------------------ configuration

        protected override void OnConfigureFollow(List<string> problems)
        {
            ChannelSchema source = GetInput(0).Schema;
            ChannelSchema destination = GetOutput(0).Schema;
            _configuredMapping = mapping;
            _configuredVersion = mapping != null ? mapping.Version : int.MinValue;

            GestureSchema.Resolve(destination, _out, _outComponents);
            for (int f = 0; f < GestureSchema.FieldCount; f++)
            {
                if (!_out[f].IsValid)
                {
                    string name = GestureSchema.FieldName((GestureField)f, out _);
                    problems.Add($"The output channel '{GetOutput(0).Name}' has no field '{name}': it should be of schema '{GestureSchema.Name}'.");
                    continue;
                }
                // Every gesture field is this map's to write: none is copied from the contact.
                ExcludeFromCopy(0, _out[f]);
            }

            _source = source.TryGetHandle(ChannelSchemas.CollisionFields.Source, ChannelFieldType.Id, out ChannelFieldHandle id) ? id : default;
            if (source.TryGetHandle(ChannelSchemas.CollisionFields.Point, ChannelFieldType.Vector3, out ChannelFieldHandle point))
            {
                _point = point;
                _pointKind = PointKind.World;
            }
            else if (source.TryGetHandle(ChannelSchemas.TouchFields.Position, ChannelFieldType.Vector3, out ChannelFieldHandle position))
            {
                _point = position;
                _pointKind = PointKind.Unscaled;
            }
            else
            {
                _point = default;
                _pointKind = PointKind.None;
            }

            List<CompiledTerm> terms = new();
            List<CompiledField> fixedFields = new(), changing = new(), final = new();
            if (mapping == null)
            {
                problems.Add("No gesture mapping: every field is neutral.");
            }
            else
            {
                string expected = mapping.InputSchema?.Trim();
                if (!string.IsNullOrEmpty(expected) && source.Name != expected && !source.Name.StartsWith(expected + "+", StringComparison.Ordinal))
                    problems.Add($"The mapping '{mapping.name}' is written for '{expected}' and reads '{source.Name}'.");
                IReadOnlyList<GestureFieldMapping> entries = mapping.Fields;
                bool[] seen = new bool[GestureSchema.FieldCount];
                for (int e = 0; e < entries.Count; e++)
                {
                    GestureFieldMapping entry = entries[e];
                    if (entry == null) continue;
                    string label = $"'{entry.field}'";
                    if (entry.field == GestureField.Pitch)
                    {
                        problems.Add($"{label}: the pitch is the object's (a Gesture Pitch), not mapped; the entry is left out.");
                        continue;
                    }
                    if (seen[(int)entry.field])
                        problems.Add($"{label} is mapped more than once; the first entry is used.");
                    if (seen[(int)entry.field]) continue;
                    seen[(int)entry.field] = true;
                    if (entry.terms != null && entry.terms.Count > GestureMapping.MaximumTerms)
                        problems.Add($"{label} has {entry.terms.Count} terms; the first {GestureMapping.MaximumTerms} are used.");

                    GestureSchema.RangeOf(entry.field, out float min, out float max);
                    CompiledField field = new()
                    {
                        Field = entry.field,
                        Combine = entry.combine,
                        OutputFrom = entry.outputFrom,
                        OutputTo = entry.outputTo,
                        Min = min,
                        Max = max,
                        First = terms.Count,
                        Entry = e,
                    };
                    int count = entry.terms == null ? 0 : Math.Min(entry.terms.Count, GestureMapping.MaximumTerms);
                    for (int t = 0; t < count; t++)
                    {
                        GestureTerm term = entry.terms[t];
                        if (term == null) continue;
                        if (!TryResolve(source, _pointKind != PointKind.None, term.input, out InputKind kind, out int offset, out string error))
                        {
                            problems.Add($"{label}, term {t + 1}: {error}");
                            continue;
                        }
                        if (term.scale == TermScale.Logarithmic && (term.from <= 0f || term.to <= 0f))
                            problems.Add($"{label}, term {t + 1}: a logarithmic range needs both ends above 0; it is read as linear.");
                        terms.Add(new CompiledTerm { Term = term, Kind = kind, Offset = offset, Entry = e, Index = t });
                    }
                    field.Count = terms.Count - field.First;
                    if (field.Count == 0)
                    {
                        if (count > 0) problems.Add($"{label}: no term resolved; the field is neutral.");
                        continue;
                    }
                    switch (GestureSchema.ModeOf(entry.field))
                    {
                        case ChannelFieldMode.Fixed: fixedFields.Add(field); break;
                        case ChannelFieldMode.Final: final.Add(field); break;
                        default: changing.Add(field); break;
                    }
                }
            }
            _terms = terms.ToArray();
            _fixed = fixedFields.ToArray();
            _changing = changing.ToArray();
            _final = final.ToArray();
            EnsureSlotArrays(SlotCapacity);
        }

        /// <summary>
        /// Whether a term's input names something of a contact schema: a field, one component of
        /// a vector field (<c>point.x</c>), or <c>surface.x</c> and <c>surface.y</c> where the
        /// schema has a point. The same check the map makes when it configures; for the Inspector.
        /// </summary>
        public static bool CheckInput(ChannelSchema schema, string text, out string error)
        {
            bool hasPoint = schema.TryGetHandle(ChannelSchemas.CollisionFields.Point, ChannelFieldType.Vector3, out _)
                            || schema.TryGetHandle(ChannelSchemas.TouchFields.Position, ChannelFieldType.Vector3, out _);
            return TryResolve(schema, hasPoint, text, out _, out _, out error);
        }

        private static bool TryResolve(ChannelSchema schema, bool hasPoint, string text, out InputKind kind, out int offset, out string error)
        {
            kind = InputKind.Field;
            offset = 0;
            error = null;
            string name = text?.Trim() ?? "";
            if (name == "surface.x" || name == "surface.y")
            {
                kind = name == "surface.x" ? InputKind.SurfaceX : InputKind.SurfaceY;
                if (!hasPoint)
                {
                    error = $"'{name}' needs a 'point' or 'position' vector field, which '{schema.Name}' does not have.";
                    return false;
                }
                return true;
            }
            int dot = name.IndexOf('.');
            string part = dot >= 0 ? name.Substring(dot + 1) : null;
            string fieldName = dot >= 0 ? name.Substring(0, dot) : name;
            if (string.IsNullOrEmpty(fieldName) || !schema.TryGetHandle(fieldName, out ChannelFieldHandle handle))
            {
                error = $"'{text}' is not a field of '{schema.Name}'.";
                return false;
            }
            int component = 0;
            if (part != null)
            {
                component = part.ToLowerInvariant() switch { "x" => 0, "y" => 1, "z" => 2, "w" => 3, _ => -1 };
                if (component < 0 || component >= handle.Width)
                {
                    error = $"'{text}': '{part}' is not a component of a {handle.Type} field.";
                    return false;
                }
            }
            else if (handle.Width != 1)
            {
                error = $"'{text}' is a {handle.Type} field: name one component ('{fieldName}.x').";
                return false;
            }
            offset = handle.Offset + component;
            return true;
        }

        protected override void OnSlotCapacityChanged(int capacity) => EnsureSlotArrays(capacity);

        private void EnsureSlotArrays(int slots)
        {
            if (_slotStates.Length < slots) Array.Resize(ref _slotStates, slots);
            if (_values.Length < slots * GestureSchema.FieldCount) Array.Resize(ref _values, slots * GestureSchema.FieldCount);
        }

        // ------------------------------------------------------------------ following

        protected override void OnRun(double time)
        {
            if (mapping != _configuredMapping || (mapping != null && mapping.Version != _configuredVersion))
            {
                // Edited in the Inspector: the hub configures this map again before its next run.
                _configuredMapping = mapping;
                _configuredVersion = mapping != null ? mapping.Version : int.MinValue;
                MarkChanged();
            }
            base.OnRun(time);
        }

        protected override void OnFollowBegin(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowBegin(slot, stream, writer, id);
            GesturesBegun++;
            ref SlotState state = ref _slotStates[slot];
            state = default;
            int sourceId = _source.IsValid ? stream.GetId(_source) : 0;
            state.Pitch = GesturePitch.TryFind(sourceId, out float pitch) ? pitch : defaultPitch;
            if (_pointKind != PointKind.None && sourceId > 0 && InteractionEndpoints.TryGet(sourceId, out InteractionEndpoint endpoint))
                state.Surface = SurfaceFrame.Of(ColliderOf(endpoint));

            Span<float> values = _values.AsSpan(slot * GestureSchema.FieldCount, GestureSchema.FieldCount);
            for (int f = 0; f < GestureSchema.FieldCount; f++)
                values[f] = GestureSchema.NeutralOf((GestureField)f);
            values[(int)GestureField.Pitch] = state.Pitch;
            Evaluate(_fixed, slot, stream, values);
            Evaluate(_changing, slot, stream, values);
            Write(writer, id, values, ChannelFieldMode.Fixed);
            Write(writer, id, values, ChannelFieldMode.Changing);
            Present(values);
        }

        protected override void OnFollowUpdate(int slot, in StreamView stream, in ChannelWriter writer, StreamId id, double time)
        {
            base.OnFollowUpdate(slot, stream, writer, id, time);
            if (!stream.IsValid || !stream.IsLive || HasEnded(slot)) return;
            Span<float> values = _values.AsSpan(slot * GestureSchema.FieldCount, GestureSchema.FieldCount);
            Evaluate(_changing, slot, stream, values);
            Write(writer, id, values, ChannelFieldMode.Changing);
            Present(values);
        }

        protected override void OnFollowEnd(int slot, in StreamView stream, in ChannelWriter writer, StreamId id)
        {
            base.OnFollowEnd(slot, stream, writer, id);
            Span<float> values = _values.AsSpan(slot * GestureSchema.FieldCount, GestureSchema.FieldCount);
            if (stream.IsValid)
            {
                Evaluate(_changing, slot, stream, values);
                Evaluate(_final, slot, stream, values);
            }
            Write(writer, id, values, ChannelFieldMode.Changing);
            Write(writer, id, values, ChannelFieldMode.Final);
            Present(values);
        }

        private static Collider ColliderOf(InteractionEndpoint endpoint)
        {
            if (endpoint.TryGetComponent(out Collider own)) return own;
            return endpoint.GetComponentInChildren<Collider>();
        }

        private void Evaluate(CompiledField[] fields, int slot, in StreamView stream, Span<float> values)
        {
            if (fields.Length == 0) return;
            ReadOnlySpan<float> row = stream.Values;
            ref SlotState state = ref _slotStates[slot];
            Vector2 surface = default;
            bool surfaceRead = false;
            for (int i = 0; i < fields.Length; i++)
            {
                ref readonly CompiledField field = ref fields[i];
                float combined = field.Combine is GestureCombine.Product or GestureCombine.Mean ? 1f : 0f;
                for (int k = field.First; k < field.First + field.Count; k++)
                {
                    ref readonly CompiledTerm term = ref _terms[k];
                    float x;
                    if (term.Kind == InputKind.Field)
                    {
                        x = term.Offset < row.Length ? row[term.Offset] : 0f;
                    }
                    else
                    {
                        if (!surfaceRead)
                        {
                            surface = ReadSurface(state.Surface, row);
                            surfaceRead = true;
                        }
                        x = term.Kind == InputKind.SurfaceX ? surface.x : surface.y;
                    }
                    float shaped = term.Term.Shape(x);
                    if (mapping != null) mapping.WritePresentTerm(term.Entry, term.Index, shaped);
                    combined = field.Combine switch
                    {
                        GestureCombine.Product or GestureCombine.Mean => combined * shaped,
                        GestureCombine.Sum => combined + shaped,
                        _ => Mathf.Max(combined, shaped),
                    };
                }
                if (field.Combine == GestureCombine.Mean && field.Count > 1) combined = Mathf.Pow(Mathf.Max(0f, combined), 1f / field.Count);
                combined = Mathf.Clamp01(combined);
                values[(int)field.Field] = Mathf.Clamp(Mathf.LerpUnclamped(field.OutputFrom, field.OutputTo, combined), field.Min, field.Max);
            }
        }

        private Vector2 ReadSurface(in SurfaceFrame frame, ReadOnlySpan<float> row)
        {
            if (!frame.IsValid || !_point.IsValid || _point.Offset + 3 > row.Length) return default;
            Vector3 p = new(row[_point.Offset], row[_point.Offset + 1], row[_point.Offset + 2]);
            return _pointKind == PointKind.World ? frame.FromWorld(p) : frame.FromUnscaled(p);
        }

        private void Write(in ChannelWriter writer, StreamId id, ReadOnlySpan<float> values, ChannelFieldMode mode)
        {
            for (int f = 0; f < GestureSchema.FieldCount; f++)
            {
                GestureField field = (GestureField)f;
                if (GestureSchema.ModeOf(field) != mode || !_out[f].IsValid) continue;
                if (field == GestureField.PositionY) continue; // written with x
                if (field == GestureField.PositionX)
                {
                    writer.Set(id, _out[f], new Vector2(values[(int)GestureField.PositionX], values[(int)GestureField.PositionY]));
                    continue;
                }
                writer.Set(id, _out[f], values[f]);
            }
        }

        private void Present(ReadOnlySpan<float> values)
        {
            if (mapping == null) return;
            for (int f = 0; f < GestureSchema.FieldCount; f++)
                mapping.WritePresent((GestureField)f, values[f]);
        }

        /// <summary>The gesture a stream was given, as this map worked it out; for tests and overlays.</summary>
        public bool TryGetGesture(StreamId outputId, Span<float> destination)
        {
            for (int s = 0; s < SlotCapacity; s++)
            {
                if (OutputIdOf(s) != outputId) continue;
                _values.AsSpan(s * GestureSchema.FieldCount, GestureSchema.FieldCount).CopyTo(destination);
                return true;
            }
            return false;
        }
    }
}
