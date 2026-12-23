using System.Collections;
using System.Collections.Generic;

namespace Sonosthesia.Json
{
    /// <summary>
    /// A JSON object that keeps the order of its members, so that a document read and written
    /// again keeps the order it had. A member it does not have reads as null.
    /// </summary>
    public sealed class JsonObject : IEnumerable<KeyValuePair<string, object>>
    {
        private readonly List<string> _keys = new();
        private readonly Dictionary<string, object> _values = new();

        public int Count => _keys.Count;
        public IReadOnlyList<string> Keys => _keys;

        public object this[string key]
        {
            get => _values.TryGetValue(key, out object v) ? v : null;
            set
            {
                if (!_values.ContainsKey(key)) _keys.Add(key);
                _values[key] = value;
            }
        }

        public bool Has(string key) => _values.ContainsKey(key);

        public bool TryGet(string key, out object value) => _values.TryGetValue(key, out value);

        public bool Remove(string key)
        {
            if (!_values.Remove(key)) return false;
            _keys.Remove(key);
            return true;
        }

        /// <summary>The members, in order.</summary>
        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            foreach (string k in _keys) yield return new KeyValuePair<string, object>(k, _values[k]);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public JsonObject Clone()
        {
            JsonObject o = new();
            foreach (string k in _keys) o[k] = JsonText.Clone(_values[k]);
            return o;
        }
    }
}
