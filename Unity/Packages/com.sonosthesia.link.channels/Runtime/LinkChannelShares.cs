using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine;

namespace Sonosthesia.Link.Channels
{
    /// <summary>
    /// Shares control channels of a scene with the Link hub (plan D14): a row per channel, with
    /// the channel's name, the name it is shared under (its own when empty) and its access. It
    /// finds its channel hub and its connection in its parents. It writes what the hub sent in
    /// <c>Update</c>, before the channel hub steps; what goes out is sent at each step of the
    /// channel. Problems are reported on the component, never thrown. It runs in Play Mode, and
    /// in Edit Mode when its connection connects there; a test calls <see cref="Tick"/>.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-900)]
    [AddComponentMenu("Sonosthesia/Link/Link Channel Shares")]
    public sealed class LinkChannelShares : MonoBehaviour
    {
        [Serializable]
        public struct Row
        {
            [Tooltip("The control channel, as its channel hub declares it.")]
            public string channel;

            [Tooltip("The name it is shared under: channel/<client>/<this>. The channel's own when empty. One segment, no '/'.")]
            public string sharedAs;

            [Tooltip("Readable: the scene's streams go to the hub. Writable: the streams of the hub's routes come into the channel. Both: each, with no echo.")]
            public LinkShareAccess access;

            public Row(string channel, LinkShareAccess access, string sharedAs = "")
            {
                this.channel = channel;
                this.sharedAs = sharedAs;
                this.access = access;
            }
        }

        [Tooltip("The connection; if none, the first on this object or above it.")]
        [SerializeField] private LinkConnection connection;

        [Tooltip("The channels shared, one row each.")]
        [SerializeField] private List<Row> rows = new();

        private sealed class Slot
        {
            public readonly ChannelBinding Binding = new();
            public LinkChannelShare Share;
            public LinkClient Client;
            public Row Row;
            public string Problem;
            public int Ranges;
        }

        private readonly List<Slot> _slots = new();
        private bool _rowsChanged = true;

        public LinkConnection Connection => LinkConnection.Find(this, connection);
        public IReadOnlyList<Row> Rows => rows;
        public int Count => _slots.Count;

        /// <summary>The share of a row, while its channel resolves; null otherwise.</summary>
        public LinkChannelShare ShareAt(int row) => row >= 0 && row < _slots.Count ? _slots[row].Share : null;

        /// <summary>Why a row does not work; null when it does.</summary>
        public string ProblemAt(int row)
        {
            if (row < 0 || row >= _slots.Count) return null;
            Slot s = _slots[row];
            if (!string.IsNullOrEmpty(s.Problem)) return s.Problem;
            if (s.Binding.Problem != null) return s.Binding.Problem;
            return s.Share != null && !string.IsNullOrEmpty(s.Share.Problem) ? s.Share.Problem : null;
        }

        /// <summary>The first problem of a row, or null.</summary>
        public string Problem
        {
            get
            {
                if (Connection == null) return "No Link connection: name one, or put one on this object or above it.";
                for (int i = 0; i < _slots.Count; i++)
                    if (ProblemAt(i) is string p)
                        return $"{_slots[i].Row.channel}: {p}";
                return null;
            }
        }

        /// <summary>The share of a channel by its name in this scene, or null.</summary>
        public LinkChannelShare Find(string channelName)
        {
            foreach (Slot s in _slots)
                if (s.Row.channel == channelName)
                    return s.Share;
            return null;
        }

        /// <summary>Sets the component up; for builders and tests.</summary>
        public void Configure(LinkConnection link, params Row[] shared)
        {
            connection = link;
            rows.Clear();
            rows.AddRange(shared);
            _rowsChanged = true;
        }

        /// <summary>
        /// The row a new share starts from (plan of Phase 5, D6): readable, with the first channel
        /// of the channel hub on this object or above it that no row shares yet; its name is empty
        /// when every channel is shared or there is no hub.
        /// </summary>
        public Row NewRow()
        {
            ControlChannelHub hub = GetComponentInParent<ControlChannelHub>();
            if (hub == null || !hub.IsUsable) hub = ControlChannelHub.SceneDefaultOf(gameObject.scene);
            if (hub != null)
                foreach (ChannelDeclaration d in hub.Declarations)
                {
                    string name = d?.name?.Trim();
                    if (hub.TryGetChannel(name, out _) && !rows.Exists(r => r.channel?.Trim() == name))
                        return new Row(name, LinkShareAccess.Readable);
                }
            return new Row("", LinkShareAccess.Readable);
        }

        /// <summary>Call after changing the rows in place: they are resolved again at the next <see cref="Tick"/>.</summary>
        public void MarkChanged() => _rowsChanged = true;

        /// <summary>Resolves the rows, then writes what the hub sent into the channels. Called from <c>Update</c>.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled) return;
            LinkConnection link = Connection;
            LinkClient client = link != null ? link.Client : null;
            if (_rowsChanged) Rebuild();
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                Refresh(s, client);
                s.Share?.Tick();
            }
        }

        private void Rebuild()
        {
            _rowsChanged = false;
            foreach (Slot s in _slots) Drop(s);
            _slots.Clear();
            foreach (Row r in rows) _slots.Add(new Slot { Row = r });
        }

        private void Refresh(Slot s, LinkClient client)
        {
            bool changed = s.Binding.Refresh(this, s.Row.channel);
            // The ranges travel in the channel's description: other ranges are another description.
            if (s.Ranges != LinkSchemaRanges.Version)
            {
                s.Ranges = LinkSchemaRanges.Version;
                changed |= s.Share != null && s.Binding.Channel != null && !s.Share.DescribesTheRangesOf(s.Binding.Channel);
            }
            if (!changed && s.Client == client && (s.Share != null || s.Problem != null)) return;
            Drop(s);
            s.Client = client;
            ControlChannel channel = s.Binding.Channel;
            if (channel == null || client == null) return;
            string name = string.IsNullOrEmpty(s.Row.sharedAs) ? s.Row.channel : s.Row.sharedAs;
            if (name.Contains("/"))
            {
                s.Problem = $"'{name}' is not one segment: a shared name has no '/'.";
                return;
            }
            if (s.Row.access == 0)
            {
                s.Problem = "No access: readable, writable or both.";
                return;
            }
            s.Share = new LinkChannelShare(client, channel, name, s.Row.access);
        }

        private static void Drop(Slot s)
        {
            s.Share?.Dispose();
            s.Share = null;
            s.Problem = null;
        }

        private void Update()
        {
            LinkConnection link = Connection;
            if (Application.isPlaying || link != null && link.ConnectInEditMode)
                Tick();
        }

        private void OnDisable()
        {
            foreach (Slot s in _slots)
            {
                Drop(s);
                s.Binding.Clear();
                s.Client = null;
            }
        }

        private void OnValidate() => _rowsChanged = true;
    }
}
