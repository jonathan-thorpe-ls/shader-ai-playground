using System;
using System.Collections.Generic;
using System.Text;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The open scenes as Link sees them, read from their components (plan of Phase 5, §5.4): the
    /// channels with who writes and who reads each, their shares, the graph maps, the ranges and the
    /// connection. Read again whenever the window looks; it holds nothing open and changes nothing.
    /// </summary>
    public sealed class LinkSceneModel
    {
        /// <summary>Someone who writes or reads a channel: the words, and the object a click selects.</summary>
        public readonly struct Who
        {
            public readonly string Text;
            public readonly Object What;

            public Who(string text, Object what)
            {
                Text = text;
                What = what;
            }
        }

        public sealed class Channel
        {
            public ControlChannelHub Hub;
            /// <summary>The index of its row in its hub.</summary>
            public int Row;
            public string Name;
            public ControlChannel Live;
            /// <summary>Its schema with the ranges known now.</summary>
            public LinkGraphSchema Schema;
            public readonly List<Who> Writers = new(), Readers = new();
            /// <summary>The operation that writes it: no one else may.</summary>
            public ChannelOperation WriterOperation;
            public LinkChannelShares Shares;
            public int ShareRow = -1;
            public LinkShareAccess Access;
            public string SharedAs = "";
            public bool IsShared => ShareRow >= 0;
            public bool HubReads => IsShared && ((byte)Access & LinkAccess.Readable) != 0;
            public bool HubWrites => IsShared && ((byte)Access & LinkAccess.Writable) != 0;
            public string AccessText => !IsShared ? "–" : HubReads && HubWrites ? "RW" : HubReads ? "R" : HubWrites ? "W" : "none";

            /// <summary>Why a map may not write it, or null (one writer for a channel).</summary>
            public string WhyNotWritable(Object except = null) =>
                WriterOperation != null && WriterOperation != except ? $"'{Name}' is written by '{WriterOperation.name}' already, and an operation is a channel's only writer."
                : HubWrites ? $"'{Name}' is written by the hub (its share is writable), and an operation is a channel's only writer."
                : null;
        }

        public readonly List<ControlChannelHub> Hubs = new();
        public readonly List<Channel> Channels = new();
        public readonly List<LinkGraphMap> Maps = new();
        public readonly List<LinkChannelShares> Shares = new();
        public readonly List<LinkFieldRanges> Ranges = new();
        public readonly List<ChannelSource> Sources = new();
        public readonly List<StreamPool> Pools = new();
        public readonly List<ChannelOperation> Operations = new();
        public readonly List<LinkConnection> Connections = new();

        /// <summary>The scene's connection: the one its shares use, else the first; null when there is none.</summary>
        public LinkConnection Connection { get; private set; }

        /// <summary>The name the hub knows the scene by; empty with no connection.</summary>
        public string ClientName { get; private set; } = "";

        public Channel Find(string name) => Channels.Find(c => c.Name == name);
        public Channel Find(ControlChannel channel) => channel == null ? null : Channels.Find(c => c.Live == channel);

        /// <summary>The channel shared under a name, or null.</summary>
        public Channel FindShared(string sharedAs) => Channels.Find(c => c.IsShared && c.SharedAs == sharedAs);

        /// <summary>True when an end of a route, <c>owner/channel</c>'s owner, is this scene.</summary>
        public bool IsThisScene(string owner) => ClientName.Length > 0 && owner == ClientName;

        public static string ClientNameOf(LinkConnection c) => c == null ? "" : string.IsNullOrEmpty(c.ClientName) ? Application.productName : c.ClientName;

        private static void Gather<T>(List<T> into) where T : Component
        {
            into.AddRange(Object.FindObjectsByType<T>(FindObjectsInactive.Exclude));
            into.RemoveAll(c => c is Behaviour b && !b.isActiveAndEnabled);
            // The search gives no order that lasts: by scene and place in the Hierarchy.
            if (into.Count > 1) into.Sort((a, b) => string.CompareOrdinal(PathOf(a), PathOf(b)));
        }

        private static string PathOf(Component c)
        {
            StringBuilder s = new();
            for (Transform t = c.transform; t != null; t = t.parent) s.Insert(0, $"/{t.GetSiblingIndex():D5}");
            return c.gameObject.scene.name + s;
        }

        public static LinkSceneModel Read()
        {
            LinkSceneModel m = new();
            Gather(m.Hubs);
            Gather(m.Maps);
            Gather(m.Shares);
            Gather(m.Ranges);
            Gather(m.Sources);
            Gather(m.Pools);
            Gather(m.Operations);
            Gather(m.Connections);
            foreach (LinkChannelShares s in m.Shares)
                if (s.Connection != null)
                {
                    m.Connection = s.Connection;
                    break;
                }
            if (m.Connection == null && m.Connections.Count > 0) m.Connection = m.Connections[0];
            m.ClientName = ClientNameOf(m.Connection);

            foreach (ControlChannelHub hub in m.Hubs)
                for (int i = 0; i < hub.Declarations.Count; i++)
                {
                    string name = hub.Declarations[i]?.name?.Trim();
                    // A row that makes no channel (no name, an unknown schema, a second of its name) is one of the hub's problems.
                    if (!hub.TryGetChannel(name, out ControlChannel live) || m.Channels.Exists(c => c.Live == live)) continue;
                    m.Channels.Add(new Channel { Hub = hub, Row = i, Name = name, Live = live, Schema = LinkGraphChannelSchemas.Of(live.Schema) });
                }

            foreach (ChannelOperation op in m.Operations)
            {
                string who = $"{op.name} ({Words(op.GetType().Name)})";
                foreach (string name in op.OutputNames)
                    if (m.Resolve(op, name) is { } c)
                    {
                        c.WriterOperation ??= op;
                        c.Writers.Add(new Who(who, op));
                    }
                foreach (string name in op.InputNames) m.Resolve(op, name)?.Readers.Add(new Who(who, op));
            }
            foreach (ChannelSource s in m.Sources) m.Resolve(s, s.ChannelName)?.Writers.Add(new Who($"{s.name} ({Words(s.GetType().Name)})", s));
            foreach (StreamPool p in m.Pools) m.Resolve(p, p.ChannelName)?.Readers.Add(new Who($"{p.name} (Stream Pool)", p));
            foreach (LinkChannelShares s in m.Shares)
                for (int i = 0; i < s.Rows.Count; i++)
                {
                    LinkChannelShares.Row r = s.Rows[i];
                    if (m.Resolve(s, r.channel?.Trim()) is not { } c || c.IsShared) continue;
                    c.Shares = s;
                    c.ShareRow = i;
                    c.Access = r.access;
                    c.SharedAs = LinkShareProblems.SharedName(r);
                    if (c.HubWrites) c.Writers.Add(new Who("the hub", s));
                    if (c.HubReads) c.Readers.Add(new Who("the hub", s));
                }

            // In Play Mode whoever asked a channel for a writer is known, scripts included.
            foreach (Channel c in m.Channels)
                for (int i = 0; i < c.Live.WriterOwnerCount; i++)
                {
                    object owner = c.Live.GetWriterOwner(i);
                    if (owner is ChannelOperation or ChannelSource or LinkChannelShare or null) continue;
                    c.Writers.Add(owner is Component o && o != null ? new Who($"{o.name} ({Words(o.GetType().Name)})", o) : new Who(Words(owner.GetType().Name), owner as Object));
                }
            return m;
        }

        /// <summary>The channel a component means by a name, as the channel hubs resolve it.</summary>
        private Channel Resolve(Component from, string name) =>
            ControlChannelHub.TryFind(from.transform, name, out ControlChannel channel, out _) ? Find(channel) : null;

        /// <summary><c>LinkGraphMap</c> as the Inspector writes it: <c>Link Graph Map</c>.</summary>
        public static string Words(string typeName) => UnityEditor.ObjectNames.NicifyVariableName(typeName);

        /// <summary>Everything the window shows of the scene that is not a value in flight: it draws again when this changes.</summary>
        public string Key
        {
            get
            {
                StringBuilder s = new();
                s.Append(ClientName).Append('|').Append(Connection != null ? Connection.GetHashCode() : 0).Append(Application.isPlaying);
                foreach (Channel c in Channels)
                {
                    s.Append('\n').Append(c.Hub.GetHashCode()).Append(c.Hub.name).Append('/').Append(c.Name).Append(' ').Append(c.Schema.Name).Append(' ').Append(c.AccessText).Append(c.SharedAs);
                    foreach (LinkGraphField f in c.Schema.Fields) s.Append(' ').Append((byte)f.Type).Append((byte)f.Mode).Append(f.Range);
                    foreach (Who w in c.Writers) s.Append(" w ").Append(w.Text);
                    foreach (Who r in c.Readers) s.Append(" r ").Append(r.Text);
                }
                foreach (ControlChannelHub h in Hubs) s.Append("\nhub ").Append(h.name);
                return s.ToString();
            }
        }
    }
}
