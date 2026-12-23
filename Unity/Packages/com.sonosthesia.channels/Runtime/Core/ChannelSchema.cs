using System;
using System.Collections.Generic;
using System.Text;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// An ordered list of fields (Design §4.1). Immutable. Made once, in code
    /// (<see cref="Create"/>), registered by name in <see cref="ChannelSchemas"/>, and extended by
    /// the text of a hub row (<see cref="TryExtend"/>), which appends fields so that the base's
    /// handles stay valid.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ChannelSchema
    {
        /// <summary>
        /// Names no field may take: the built-in values of a stream and the names of a channel's
        /// events and counters (Design §4.1).
        /// </summary>
        public static readonly string[] ReservedNames =
        {
            "gate", "active", "age", "release",
            "begin", "end", "count", "refused", "stolen", "begun", "ended"
        };

        private static readonly char[] Separators = { ',', ';', ' ', '\t', '\n', '\r' };

        private readonly ChannelField[] _fields;
        private readonly Dictionary<string, int> _byName;

        public string Name { get; }
        public int FieldCount => _fields.Length;
        /// <summary>The number of floats in a stream's row.</summary>
        public int Width { get; }
        public ReadOnlySpan<ChannelField> Fields => _fields;
        public ChannelField this[int index] => _fields[index];

        private ChannelSchema(string name, ChannelField[] fields, int width)
        {
            Name = name;
            _fields = fields;
            Width = width;
            _byName = new Dictionary<string, int>(fields.Length, StringComparer.Ordinal);
            for (int i = 0; i < fields.Length; i++)
                _byName.Add(fields[i].Name, i);
        }

        /// <summary>The handle of a field, or an invalid handle if the schema has none of that name.</summary>
        public ChannelFieldHandle GetHandle(string fieldName) =>
            TryGetHandle(fieldName, out ChannelFieldHandle handle) ? handle : default;

        public bool TryGetHandle(string fieldName, out ChannelFieldHandle handle)
        {
            if (fieldName != null && _byName.TryGetValue(fieldName, out int index))
            {
                handle = _fields[index].Handle;
                return true;
            }
            handle = default;
            return false;
        }

        /// <summary>The handle of a field of that name and type; false if the field is missing or of another type.</summary>
        public bool TryGetHandle(string fieldName, ChannelFieldType type, out ChannelFieldHandle handle)
        {
            if (TryGetHandle(fieldName, out handle) && handle.Type == type)
                return true;
            handle = default;
            return false;
        }

        /// <summary>The handle of a field of that name and type, or an invalid handle, on which a set does nothing.</summary>
        public ChannelFieldHandle GetHandle(string fieldName, ChannelFieldType type) =>
            TryGetHandle(fieldName, type, out ChannelFieldHandle handle) ? handle : default;

        /// <summary>The handle of a field of one component that holds a number (a float or an identifier), or an invalid handle.</summary>
        public ChannelFieldHandle GetNumberHandle(string fieldName) =>
            TryGetHandle(fieldName, out ChannelFieldHandle handle) &&
            handle.Type is ChannelFieldType.Float or ChannelFieldType.Id
                ? handle
                : default;

        /// <summary>
        /// Splits <c>position.x</c> into a field's name and a component's index: x, y, z, w or r,
        /// g, b, a, whatever the case. <paramref name="component"/> is -1 when none is named. False
        /// when what follows the dot, given in <paramref name="part"/>, names no component; whether
        /// the field is wide enough is the caller's to check.
        /// </summary>
        public static bool TryParseComponent(string text, out string field, out string part, out int component)
        {
            field = text?.Trim() ?? "";
            part = null;
            component = -1;
            int dot = field.IndexOf('.');
            if (dot < 0) return true;
            part = field.Substring(dot + 1);
            field = field.Substring(0, dot);
            component = part.ToLowerInvariant() switch
            {
                "x" or "r" => 0,
                "y" or "g" => 1,
                "z" or "b" => 2,
                "w" or "a" => 3,
                _ => -1,
            };
            return component >= 0;
        }

        /// <summary>"point, normal, speed", or "none": the names of the fields, for a problem's message.</summary>
        public string FieldNames()
        {
            if (_fields.Length == 0) return "none";
            string[] names = new string[_fields.Length];
            for (int i = 0; i < names.Length; i++) names[i] = _fields[i].Name;
            return string.Join(", ", names);
        }

        public bool HasField(string fieldName) => fieldName != null && _byName.ContainsKey(fieldName);

        /// <summary>The field a handle names; false if the handle does not belong to this schema.</summary>
        public bool TryGetField(ChannelFieldHandle handle, out ChannelField field)
        {
            if (handle.IsValid && handle.Index < _fields.Length && _fields[handle.Index].Offset == handle.Offset)
            {
                field = _fields[handle.Index];
                return true;
            }
            field = default;
            return false;
        }

        /// <summary>"pointer (source:id:fixed, ...)".</summary>
        public override string ToString()
        {
            StringBuilder builder = new StringBuilder(Name).Append(" (");
            for (int i = 0; i < _fields.Length; i++)
            {
                if (i > 0) builder.Append(", ");
                builder.Append(_fields[i]);
            }
            return builder.Append(')').ToString();
        }

        /// <summary>Makes a schema; throws <see cref="ArgumentException"/> on an invalid definition (a programming error).</summary>
        public static ChannelSchema Create(string name, params ChannelFieldDefinition[] fields)
        {
            if (!TryCreate(name, fields, out ChannelSchema schema, out string error))
                throw new ArgumentException(error);
            return schema;
        }

        /// <summary>Makes a schema, or says why it cannot: a bad or reserved name, a duplicate.</summary>
        public static bool TryCreate(string name, IReadOnlyList<ChannelFieldDefinition> fields,
            out ChannelSchema schema, out string error)
        {
            schema = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "A schema needs a name.";
                return false;
            }
            fields ??= Array.Empty<ChannelFieldDefinition>();
            ChannelField[] built = new ChannelField[fields.Count];
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            int offset = 0;
            for (int i = 0; i < fields.Count; i++)
            {
                ChannelFieldDefinition definition = fields[i];
                if (!IsValidFieldName(definition.Name))
                {
                    error = $"Schema '{name}': '{definition.Name}' is not a valid field name " +
                            "(a letter or '_', then letters, digits or '_').";
                    return false;
                }
                if (IsReservedName(definition.Name))
                {
                    error = $"Schema '{name}': '{definition.Name}' is a reserved name " +
                            $"({string.Join(", ", ReservedNames)}).";
                    return false;
                }
                if (!seen.Add(definition.Name))
                {
                    error = $"Schema '{name}': the field '{definition.Name}' is declared twice.";
                    return false;
                }
                if (!Enum.IsDefined(typeof(ChannelFieldType), definition.Type))
                {
                    error = $"Schema '{name}': the field '{definition.Name}' has an unknown type ({(int)definition.Type}).";
                    return false;
                }
                if (!Enum.IsDefined(typeof(ChannelFieldMode), definition.Mode))
                {
                    error = $"Schema '{name}': the field '{definition.Name}' has an unknown mode ({(int)definition.Mode}).";
                    return false;
                }
                built[i] = new ChannelField(definition.Name, definition.Type, definition.Mode, i, offset);
                offset += built[i].Width;
            }
            schema = new ChannelSchema(name, built, offset);
            error = null;
            return true;
        }

        /// <summary>
        /// The schema with the fields of a hub row added at the end (Design §8): text such as
        /// <c>level, hue:color, key:float:fixed</c>. A field is a changing float unless it says
        /// otherwise. Empty text gives the schema itself.
        /// </summary>
        public static bool TryExtend(ChannelSchema schema, string text, out ChannelSchema extended, out string error)
        {
            extended = null;
            if (schema == null)
            {
                error = "No schema to extend.";
                return false;
            }
            if (!TryParseFields(text, out List<ChannelFieldDefinition> added, out error))
                return false;
            if (added.Count == 0)
            {
                extended = schema;
                return true;
            }
            List<ChannelFieldDefinition> all = new List<ChannelFieldDefinition>(schema.FieldCount + added.Count);
            foreach (ChannelField field in schema._fields)
                all.Add(new ChannelFieldDefinition(field.Name, field.Type, field.Mode));
            foreach (ChannelFieldDefinition field in added)
            {
                if (schema.HasField(field.Name))
                {
                    error = $"The added field '{field.Name}' is already a field of the schema '{schema.Name}'.";
                    return false;
                }
                all.Add(field);
            }
            StringBuilder name = new StringBuilder(schema.Name);
            foreach (ChannelFieldDefinition field in added)
                name.Append('+').Append(field.Name);
            return TryCreate(name.ToString(), all, out extended, out error);
        }

        /// <summary>Throws on text that does not parse; for code. A hub uses <see cref="TryExtend"/> and reports.</summary>
        public static ChannelSchema Extend(ChannelSchema schema, string text)
        {
            if (!TryExtend(schema, text, out ChannelSchema extended, out string error))
                throw new ArgumentException(error);
            return extended;
        }

        /// <summary>Reads the text of added fields: <c>name[:type][:mode]</c>, separated by commas or spaces.</summary>
        public static bool TryParseFields(string text, out List<ChannelFieldDefinition> fields, out string error)
        {
            fields = new List<ChannelFieldDefinition>();
            error = null;
            if (string.IsNullOrWhiteSpace(text))
                return true;
            foreach (string entry in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split(':');
                string name = parts[0].Trim();
                ChannelFieldType type = ChannelFieldType.Float;
                ChannelFieldMode mode = ChannelFieldMode.Changing;
                bool hasType = false, hasMode = false;
                for (int i = 1; i < parts.Length; i++)
                {
                    string part = parts[i].Trim();
                    if (!hasType && ChannelFieldTypes.TryParse(part, out ChannelFieldType parsedType))
                    {
                        type = parsedType;
                        hasType = true;
                    }
                    else if (!hasMode && ChannelFieldTypes.TryParseMode(part, out ChannelFieldMode parsedMode))
                    {
                        mode = parsedMode;
                        hasMode = true;
                    }
                    else
                    {
                        error = $"In '{entry}': '{part}' is not a type (float, vector2, vector3, quaternion, color, id) " +
                                "or a mode (fixed, changing, final), or is given twice.";
                        return false;
                    }
                }
                if (!IsValidFieldName(name))
                {
                    error = $"In '{entry}': '{name}' is not a valid field name.";
                    return false;
                }
                if (IsReservedName(name))
                {
                    error = $"In '{entry}': '{name}' is a reserved name ({string.Join(", ", ReservedNames)}).";
                    return false;
                }
                foreach (ChannelFieldDefinition earlier in fields)
                {
                    if (earlier.Name == name)
                    {
                        error = $"The added field '{name}' is given twice.";
                        return false;
                    }
                }
                fields.Add(new ChannelFieldDefinition(name, type, mode));
            }
            return true;
        }

        public static bool IsReservedName(string name) => Array.IndexOf(ReservedNames, name) >= 0;

        /// <summary>A letter or '_', then letters, digits or '_'.</summary>
        public static bool IsValidFieldName(string name)
        {
            if (string.IsNullOrEmpty(name) || !(char.IsLetter(name[0]) || name[0] == '_'))
                return false;
            foreach (char c in name)
            {
                if (!(char.IsLetterOrDigit(c) || c == '_'))
                    return false;
            }
            return true;
        }

        /// <summary>Letters, digits, '_' and '-', and no dot (Design §4.1).</summary>
        public static bool IsValidChannelName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            foreach (char c in name)
            {
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-'))
                    return false;
            }
            return true;
        }
    }
}
