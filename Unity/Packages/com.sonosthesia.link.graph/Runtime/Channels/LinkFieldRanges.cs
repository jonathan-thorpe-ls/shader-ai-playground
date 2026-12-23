using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Link.Graph
{
    /// <summary>
    /// Declares the ranges of a scene's own fields (Link plan of Phase 5, D4): a row for a channel, a
    /// field, a least and a most, beside the channel hub or below it. A field added to a channel's
    /// row declares no range, so a graph's <i>declared</i> has nothing to take but 0 to 1; with a
    /// row here, a <see cref="LinkGraphMap"/> and a share find the range as they find those of
    /// <c>pointer</c>, in <see cref="LinkSchemaRanges"/>.
    /// <para>
    /// A range belongs to a <b>schema</b>, and a channel's schema is named after its fields
    /// (<c>empty+x+level</c>): two channels with the same fields share their ranges. When rows
    /// disagree the first enabled holds, and the other says so in <see cref="Problems"/>. Works in
    /// Edit Mode and Play Mode; what it registered is taken back when it is disabled.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-2000)]
    [AddComponentMenu("Sonosthesia/Link/Link Field Ranges")]
    [NoAutoStaticsCleanup]
    public sealed class LinkFieldRanges : MonoBehaviour
    {
        [Serializable]
        public struct Row
        {
            [Tooltip("The control channel, as its channel hub declares it.")]
            public string channel;

            [Tooltip("The field: one added to the channel, or one of its schema whose range is to be another.")]
            public string field;

            [Tooltip("The least value expected. Nothing is held to it.")]
            public float least;

            [Tooltip("The most expected.")]
            public float most;

            public Row(string channel, string field, float least = 0f, float most = 1f)
            {
                this.channel = channel;
                this.field = field;
                this.least = least;
                this.most = most;
            }
        }

        [Tooltip("The ranges declared, one row each.")]
        [SerializeField] private List<Row> rows = new();

        // The components enabled, in the order they were: the first holds. They leave in OnDisable,
        // so the list is right without a domain reload, and so is what they registered.
        private static readonly List<LinkFieldRanges> s_enabled = new();
        private static readonly Dictionary<(string schema, string field), (LinkRange range, LinkFieldRanges owner)> s_held = new();

        private readonly List<string> _problems = new();
        [NonSerialized] private int _hubs = int.MinValue;
        [NonSerialized] private bool _changed = true;

        public IReadOnlyList<Row> Rows => rows;

        /// <summary>A channel or a field that is not there, a least above its most, and a range another row holds.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                Tick();
                return _problems;
            }
        }

        /// <summary>Sets the rows; for builders and tests.</summary>
        public void Configure(params Row[] ranges)
        {
            rows.Clear();
            rows.AddRange(ranges);
            MarkChanged();
        }

        /// <summary>Call after changing the rows in place.</summary>
        public void MarkChanged()
        {
            _changed = true;
            Tick();
        }

        /// <summary>Registers the rows again when they or the channel hubs changed. Two comparisons when nothing did.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled || !_changed && _hubs == ControlChannelHub.Version) return;
            RegisterAll();
        }

        private void OnEnable()
        {
            if (!s_enabled.Contains(this)) s_enabled.Add(this);
            _changed = true;
            RegisterAll();
        }

        private void OnDisable()
        {
            s_enabled.Remove(this);
            RegisterAll();
        }

        private void Update() => Tick();
        private void OnValidate() => _changed = true;

        /// <summary>Works out what every enabled component declares, and changes the table where that differs from what it held.</summary>
        private static void RegisterAll()
        {
            s_enabled.RemoveAll(c => c == null);
            Dictionary<(string, string), (LinkRange, LinkFieldRanges)> want = new();
            foreach (LinkFieldRanges c in s_enabled) c.Gather(want);

            int before = LinkSchemaRanges.Version;
            foreach (KeyValuePair<(string schema, string field), (LinkRange range, LinkFieldRanges owner)> held in s_held)
                if (!want.ContainsKey(held.Key))
                    LinkSchemaRanges.Unregister(held.Key.schema, held.Key.field);
            foreach (KeyValuePair<(string schema, string field), (LinkRange range, LinkFieldRanges owner)> w in want)
                LinkSchemaRanges.Register(w.Key.schema, w.Key.field, w.Value.range.Least, w.Value.range.Most);
            s_held.Clear();
            foreach (KeyValuePair<(string, string), (LinkRange, LinkFieldRanges)> w in want) s_held.Add(w.Key, w.Value);

            // The maps copied the ranges when they were bound; a share compares the version itself.
            if (before != LinkSchemaRanges.Version)
                foreach (LinkGraphMap map in FindObjectsByType<LinkGraphMap>(FindObjectsInactive.Exclude))
                    map.RefreshRanges();
            // Read last: a map that compiles again changes it.
            foreach (LinkFieldRanges c in s_enabled) c._hubs = ControlChannelHub.Version;
        }

        private void Gather(Dictionary<(string, string), (LinkRange range, LinkFieldRanges owner)> want)
        {
            _changed = false;
            _problems.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                string label = $"Row {i + 1}";
                if (string.IsNullOrWhiteSpace(r.channel) || string.IsNullOrWhiteSpace(r.field))
                {
                    _problems.Add($"{label}: give a channel and a field.");
                    continue;
                }
                if (!ControlChannelHub.TryFind(transform, r.channel, out ControlChannel channel, out ControlChannelHub hub))
                {
                    _problems.Add(hub == null
                        ? $"{label}: no channel hub on this object or above it, and no scene default hub."
                        : $"{label}: channel '{r.channel}' is not declared by '{hub.name}' (declared: {hub.DeclaredNames()}).");
                    continue;
                }
                string field = r.field.Trim();
                if (!channel.Schema.HasField(field))
                {
                    _problems.Add($"{label}: '{r.channel}' has no field '{field}' (it has: {channel.Schema.FieldNames()}).");
                    continue;
                }
                if (r.least > r.most)
                {
                    _problems.Add($"{label}: the least of '{field}', {r.least}, is above its most, {r.most}.");
                    continue;
                }
                LinkRange range = new(r.least, r.most);
                (string, string) key = (channel.Schema.Name, field);
                if (want.TryGetValue(key, out (LinkRange range, LinkFieldRanges owner) first))
                {
                    if (!first.range.Equals(range))
                        _problems.Add($"{label}: the schema '{channel.Schema.Name}' already has the range {first.range} for '{field}'{(first.owner != this ? $", from '{first.owner.name}'" : "")}: channels with the same fields share their ranges, and the first holds.");
                    continue;
                }
                // A range a script registered itself is its own: it is neither replaced nor taken back.
                if (!s_held.ContainsKey(key) && LinkSchemaRanges.TryGetRegistered(key.Item1, key.Item2, out LinkRange scripted))
                {
                    if (!scripted.Equals(range))
                        _problems.Add($"{label}: a script registered the range {scripted} for '{field}' of the schema '{channel.Schema.Name}', and it holds.");
                    continue;
                }
                want.Add(key, (range, this));
            }
        }
    }
}
