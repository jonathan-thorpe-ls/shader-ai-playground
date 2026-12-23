using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sonosthesia.Json;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Xas
{
    public enum Xas2JsonKind : byte
    {
        Null = 0,
        Boolean = 1,
        Number = 2,
        String = 3,
        Array = 4,
        Object = 5
    }

    /// <summary>
    /// One value of a parsed JSON document. The XAS version 2 descriptor has
    /// free-form parts (metadata, recipes, analyser parameters) that typed
    /// deserialisation cannot hold, so the reader keeps the whole tree.
    /// Members keep the order of the document.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class Xas2JsonValue
    {
        public static readonly Xas2JsonValue Null = new(Xas2JsonKind.Null);

        private readonly List<Xas2JsonValue> _items;
        private readonly List<string> _names;
        private readonly double _number;
        private readonly string _string;
        /// <summary>The object or array as it was read, to be written.</summary>
        private readonly object _source;

        private Xas2JsonValue(Xas2JsonKind kind, object source = null)
        {
            Kind = kind;
            _source = source;
            if (kind is Xas2JsonKind.Array or Xas2JsonKind.Object)
                _items = new List<Xas2JsonValue>();
            if (kind == Xas2JsonKind.Object)
                _names = new List<string>();
        }

        private Xas2JsonValue(double number) : this(Xas2JsonKind.Number) => _number = number;
        private Xas2JsonValue(string text) : this(Xas2JsonKind.String) => _string = text;
        private Xas2JsonValue(bool flag) : this(Xas2JsonKind.Boolean) => _number = flag ? 1 : 0;

        public Xas2JsonKind Kind { get; }
        public bool IsNull => Kind == Xas2JsonKind.Null;
        public bool IsObject => Kind == Xas2JsonKind.Object;
        public bool IsArray => Kind == Xas2JsonKind.Array;
        public bool IsNumber => Kind == Xas2JsonKind.Number;
        public bool IsString => Kind == Xas2JsonKind.String;
        public bool IsBoolean => Kind == Xas2JsonKind.Boolean;

        /// <summary>Items of an array or members of an object; 0 otherwise.</summary>
        public int Count => _items?.Count ?? 0;

        /// <summary>Item of an array, or member of an object in document order.</summary>
        public Xas2JsonValue this[int index] => _items != null && (uint)index < (uint)_items.Count ? _items[index] : Null;

        /// <summary>Member of an object, or <see cref="Null"/> when absent.</summary>
        public Xas2JsonValue this[string name] => TryGet(name, out Xas2JsonValue value) ? value : Null;

        public string NameAt(int index) => _names != null && (uint)index < (uint)_names.Count ? _names[index] : null;

        public bool TryGet(string name, out Xas2JsonValue value)
        {
            if (_names != null)
            {
                for (int index = 0; index < _names.Count; index++)
                {
                    if (string.Equals(_names[index], name, StringComparison.Ordinal))
                    {
                        value = _items[index];
                        return true;
                    }
                }
            }
            value = null;
            return false;
        }

        public bool Has(string name) => TryGet(name, out _);

        public double AsDouble(double fallback = 0) => Kind switch
        {
            Xas2JsonKind.Number => _number,
            Xas2JsonKind.Boolean => _number,
            _ => fallback
        };

        public float AsFloat(float fallback = 0f) => Kind is Xas2JsonKind.Number or Xas2JsonKind.Boolean ? (float)_number : fallback;
        public int AsInt(int fallback = 0) => Kind == Xas2JsonKind.Number ? (int)_number : fallback;
        public long AsLong(long fallback = 0) => Kind == Xas2JsonKind.Number ? (long)_number : fallback;
        public bool AsBool(bool fallback = false) => Kind == Xas2JsonKind.Boolean ? _number != 0 : fallback;
        public string AsString(string fallback = null) => Kind == Xas2JsonKind.String ? _string : fallback;

        /// <summary>Strings of an array of strings; other items are skipped.</summary>
        public string[] AsStringArray()
        {
            if (Kind != Xas2JsonKind.Array)
                return Array.Empty<string>();
            var result = new List<string>(_items.Count);
            foreach (Xas2JsonValue item in _items)
                if (item.Kind == Xas2JsonKind.String)
                    result.Add(item._string);
            return result.ToArray();
        }

        /// <summary>Follows a path of member names separated by dots; array items by index.</summary>
        public Xas2JsonValue Path(string path)
        {
            Xas2JsonValue current = this;
            if (string.IsNullOrEmpty(path))
                return current;
            foreach (string part in path.Split('.'))
            {
                if (current.Kind == Xas2JsonKind.Object)
                    current = current[part];
                else if (current.Kind == Xas2JsonKind.Array
                         && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                    current = current[index];
                else
                    return Null;
            }
            return current;
        }

        // ---- Reading ----------------------------------------------------------

        public static Xas2JsonValue Parse(byte[] utf8, int offset, int count) =>
            Parse(new UTF8Encoding(false, true).GetString(utf8, offset, count));

        /// <summary>Reads a document; a wrong one is an <see cref="InvalidDataException"/> that says what is wrong.</summary>
        public static Xas2JsonValue Parse(string text)
        {
            try
            {
                // Python's writer gives NaN and Infinity for numbers that are not finite.
                return Of(JsonText.Parse(text, true));
            }
            catch (FormatException exception)
            {
                throw new InvalidDataException(exception.Message, exception);
            }
        }

        private static Xas2JsonValue Of(object value)
        {
            switch (value)
            {
                case null: return Null;
                case bool flag: return new Xas2JsonValue(flag);
                case double number: return new Xas2JsonValue(number);
                case string text: return new Xas2JsonValue(text);
                case List<object> items:
                {
                    var array = new Xas2JsonValue(Xas2JsonKind.Array, value);
                    foreach (object item in items)
                        array._items.Add(Of(item));
                    return array;
                }
                default:
                {
                    var result = new Xas2JsonValue(Xas2JsonKind.Object, value);
                    foreach (KeyValuePair<string, object> member in (JsonObject)value)
                    {
                        result._names.Add(member.Key);
                        result._items.Add(Of(member.Value));
                    }
                    return result;
                }
            }
        }

        /// <summary>This value as JSON text on one line, to be read in a label.</summary>
        public override string ToString() => JsonText.Write(Kind switch
        {
            Xas2JsonKind.Boolean => _number != 0,
            Xas2JsonKind.Number => _number,
            Xas2JsonKind.String => _string,
            _ => _source
        }, JsonStyle.Spaced);
    }
}
