using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Graph.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// What the Link window does to a scene (plan of Phase 5, D11), each from a click and each one
    /// step of Undo. Nothing here saves a scene. A script may call them too.
    /// </summary>
    public static class LinkSceneActions
    {
        // ------------------------------------------------------------------ channels

        /// <summary>A name no row of the hub has: the one given, or with a number after it.</summary>
        public static string FreeChannelName(ControlChannelHub hub, string wanted)
        {
            bool Taken(string n) => hub != null && hub.Declarations.Any(d => d?.name?.Trim() == n);
            string name = wanted;
            for (int i = 2; Taken(name); i++) name = $"{wanted}-{i}";
            return name;
        }

        /// <summary>Why a channel cannot be added as it is written, or null.</summary>
        public static string WhyNotAChannel(ControlChannelHub hub, string name, string schema, string addedFields)
        {
            if (!ChannelSchema.IsValidChannelName(name)) return $"'{name}' is not a channel name: letters, digits, '_' and '-'.";
            if (FreeChannelName(hub, name) != name) return $"'{hub.name}' has a channel '{name}' already.";
            if (!ChannelSchemas.TryGet(schema, out ChannelSchema s)) return $"There is no schema '{schema}'.";
            return ChannelSchema.TryExtend(s, addedFields, out _, out string error) ? null : error;
        }

        /// <summary>
        /// Adds a channel to a channel hub; with no hub, makes one on an object of its own, the
        /// scene's default, so that every component of the scene finds its channels.
        /// </summary>
        public static ControlChannelHub AddChannel(ControlChannelHub hub, string name, string schema, string addedFields = "", params LinkFieldRanges.Row[] ranges)
        {
            if (WhyNotAChannel(hub, name, schema, addedFields) is { } why) throw new ArgumentException(why);
            int group = Begin("Add Channel");
            if (hub == null)
            {
                GameObject o = new("Control Channels");
                Undo.RegisterCreatedObjectUndo(o, "Add Channel");
                hub = Undo.AddComponent<ControlChannelHub>(o);
                hub.Configure(ChannelClockMode.Game, true);
            }
            AddRow(hub, new ChannelDeclaration(name, schema, addedFields));
            foreach (LinkFieldRanges.Row r in ranges) SetRange(hub, name, r.field, r.least, r.most);
            End(group, hub);
            return hub;
        }

        /// <summary>Adds a channel like another one, under the next free name after the one wanted or its own; the name.</summary>
        public static string Duplicate(ControlChannelHub hub, int row, string wanted = null)
        {
            int group = Begin("Duplicate Channel");
            ChannelDeclaration copy = hub.Declarations[row].Clone();
            copy.name = FreeChannelName(hub, wanted ?? copy.name.Trim());
            AddRow(hub, copy);
            End(group, hub);
            return copy.name;
        }

        /// <summary>Names a row, one with no name in particular.</summary>
        public static void RenameRow(ControlChannelHub hub, int row, string name)
        {
            int group = Begin("Name Channel");
            SerializedObject o = new(hub);
            o.FindProperty("channels").GetArrayElementAtIndex(row).FindPropertyRelative("name").stringValue = name;
            o.ApplyModifiedProperties();
            hub.MarkChanged();
            End(group, hub);
        }

        private static void AddRow(ControlChannelHub hub, ChannelDeclaration d)
        {
            // A blank row is filled rather than followed by another.
            SerializedObject o = new(hub);
            SerializedProperty rows = o.FindProperty("channels");
            int at = 0;
            while (at < rows.arraySize && !string.IsNullOrWhiteSpace(rows.GetArrayElementAtIndex(at).FindPropertyRelative("name").stringValue)) at++;
            if (at == rows.arraySize) rows.InsertArrayElementAtIndex(at);
            SerializedProperty p = rows.GetArrayElementAtIndex(at);
            p.FindPropertyRelative("name").stringValue = d.name;
            p.FindPropertyRelative("schema").stringValue = d.schema;
            p.FindPropertyRelative("addedFields").stringValue = d.addedFields;
            p.FindPropertyRelative("initialStrands").intValue = d.initialStrands;
            p.FindPropertyRelative("maximumStrands").intValue = d.maximumStrands;
            p.FindPropertyRelative("whenFull").intValue = (int)d.whenFull;
            p.FindPropertyRelative("rankingField").stringValue = d.rankingField;
            p.FindPropertyRelative("tail").floatValue = d.tail;
            o.ApplyModifiedProperties();
            hub.MarkChanged();
        }

        // ------------------------------------------------------------------ ranges

        /// <summary>Declares the range of a channel's field, in a <see cref="LinkFieldRanges"/> beside the channel hub, made if there is none.</summary>
        public static LinkFieldRanges SetRange(ControlChannelHub hub, string channel, string field, float least, float most)
        {
            int group = Begin("Declare Range");
            // The row that holds the field already, wherever it is; else a component beside the hub.
            LinkFieldRanges ranges = null;
            int at = -1;
            foreach (LinkFieldRanges r in LinkSceneModel.Read().Ranges)
                for (int i = 0; at < 0 && i < r.Rows.Count; i++)
                    if (r.Rows[i].channel?.Trim() == channel && r.Rows[i].field?.Trim() == field)
                        (ranges, at) = (r, i);
            if (ranges == null) ranges = hub.GetComponent<LinkFieldRanges>();
            if (ranges == null) ranges = Undo.AddComponent<LinkFieldRanges>(hub.gameObject);
            SerializedObject o = new(ranges);
            SerializedProperty rows = o.FindProperty("rows");
            if (at < 0) rows.InsertArrayElementAtIndex(at = rows.arraySize);
            SerializedProperty p = rows.GetArrayElementAtIndex(at);
            p.FindPropertyRelative("channel").stringValue = channel;
            p.FindPropertyRelative("field").stringValue = field;
            p.FindPropertyRelative("least").floatValue = least;
            p.FindPropertyRelative("most").floatValue = most;
            o.ApplyModifiedProperties();
            ranges.MarkChanged();
            End(group, ranges);
            return ranges;
        }

        // ------------------------------------------------------------------ the hub's side

        /// <summary>Adds a Link connection to an object: the first hub found, and the scene's name for its client.</summary>
        public static LinkConnection AddConnection(GameObject on)
        {
            int group = Begin("Add Link Connection");
            LinkConnection c = Undo.AddComponent<LinkConnection>(on);
            Undo.RecordObject(c, "Add Link Connection");
            c.ClientName = string.IsNullOrEmpty(on.scene.name) ? Application.productName : on.scene.name;
            End(group, c);
            return c;
        }

        /// <summary>Sets the address a connection goes to; one that is running goes there now.</summary>
        public static void SetAddress(LinkConnection c, string address)
        {
            int group = Begin("Set Hub Address");
            Undo.RecordObject(c, "Set Hub Address");
            c.Hub = LinkConnection.HubChoice.Address;
            c.Address = address;
            End(group, c);
            if (Application.isPlaying || c.ConnectInEditMode) c.Restart();
        }

        /// <summary>What sharing a channel would add to the scene, for a person to agree to; null when nothing is missing.</summary>
        public static string WhatSharingAdds(LinkSceneModel m, LinkSceneModel.Channel c)
        {
            if (SharesFor(m, c) != null) return null;
            return ConnectionFor(m, c) != null ? $"a Link Channel Shares on '{c.Hub.name}'" : $"a Link Connection and a Link Channel Shares on '{c.Hub.name}'";
        }

        private static LinkChannelShares SharesFor(LinkSceneModel m, LinkSceneModel.Channel c) =>
            m.Shares.Find(s => ControlChannelHub.TryFind(s.transform, c.Name, out ControlChannel found, out _) && found == c.Live);

        private static LinkConnection ConnectionFor(LinkSceneModel m, LinkSceneModel.Channel c) =>
            c.Hub.GetComponentInParent<LinkConnection>() is { } above && above != null ? above : m.Connection;

        /// <summary>Shares a channel with the hub, adding what the scene lacks for it (<see cref="WhatSharingAdds"/>).</summary>
        public static LinkChannelShares Share(LinkSceneModel m, LinkSceneModel.Channel c, LinkShareAccess access = LinkShareAccess.Readable)
        {
            int group = Begin("Share Channel");
            LinkChannelShares shares = SharesFor(m, c);
            if (shares == null)
            {
                LinkConnection connection = ConnectionFor(m, c);
                if (connection == null) connection = AddConnection(c.Hub.gameObject);
                shares = Undo.AddComponent<LinkChannelShares>(c.Hub.gameObject);
                if (shares.Connection != connection)
                {
                    SerializedObject o = new(shares);
                    o.FindProperty("connection").objectReferenceValue = connection;
                    o.ApplyModifiedProperties();
                }
            }
            LinkChannelSharesEditor.AddRow(shares, new LinkChannelShares.Row(c.Name, access));
            End(group, shares);
            return shares;
        }

        public static void SetAccess(LinkChannelShares shares, int row, LinkShareAccess access) =>
            EditShare(shares, "Set Access", rows => rows.GetArrayElementAtIndex(row).FindPropertyRelative("access").intValue = (int)access);

        public static void SetShareChannel(LinkChannelShares shares, int row, string channel) => EditShare(shares, "Share Channel", rows =>
        {
            SerializedProperty r = rows.GetArrayElementAtIndex(row);
            r.FindPropertyRelative("channel").stringValue = channel;
            if (r.FindPropertyRelative("access").intValue == 0) r.FindPropertyRelative("access").intValue = (int)LinkShareAccess.Readable;
        });

        public static void RemoveShare(LinkChannelShares shares, int row) => EditShare(shares, "Stop Sharing", rows => rows.DeleteArrayElementAtIndex(row));

        private static void EditShare(LinkChannelShares shares, string what, Action<SerializedProperty> edit)
        {
            int group = Begin(what);
            SerializedObject o = new(shares);
            edit(o.FindProperty("rows"));
            o.ApplyModifiedProperties();
            shares.MarkChanged();
            End(group, shares);
        }

        // ------------------------------------------------------------------ maps

        /// <summary>
        /// Maps a channel to another in the scene: a <see cref="LinkGraphMap"/> on an object of its own
        /// below the channel hub, with the graph given or a new one for the two. Undo takes the object away
        /// and leaves the graph's asset. Refused, with the reason, when something else writes the destination.
        /// </summary>
        public static LinkGraphMap MapTo(LinkSceneModel.Channel from, LinkSceneModel.Channel to, string folder = null, bool open = true, LinkGraphAsset graph = null)
        {
            if (from.Live == to.Live) throw new ArgumentException("A channel is not mapped to itself.");
            if (to.WhyNotWritable() is { } why) throw new ArgumentException(why);
            int group = Begin("Map Channel");
            GameObject o = new($"{from.Name} to {to.Name}");
            o.SetActive(false);
            Undo.RegisterCreatedObjectUndo(o, "Map Channel");
            Undo.SetTransformParent(o.transform, from.Hub.transform, false, "Map Channel");
            LinkGraphMap map = Undo.AddComponent<LinkGraphMap>(o);
            map.Configure(from.Name, to.Name, graph);
            o.SetActive(true);
            if (graph == null) NewGraph(map, folder, open);
            End(group, map);
            return map;
        }

        /// <summary>Why a route of the hub cannot be worked in the scene, or null.</summary>
        public static string WhyNotInScene(LinkSceneModel m, LinkRouteInfo route)
        {
            foreach ((string owner, string channel) in new[] { (route.FromOwner, route.FromChannel), (route.ToOwner, route.ToChannel) })
            {
                if (!m.IsThisScene(owner)) return $"Only a route between two channels of this scene can run in it, and '{owner}/{channel}' is not one.";
                if (m.FindShared(channel) == null) return $"The scene shares no channel '{channel}'.";
            }
            return null;
        }

        /// <summary>
        /// Where a route's graph would write in the scene (D17): its destination, or, when something else writes
        /// that one (its writable share, most often), a channel <c>name-local</c> like it, which is null while there is none.
        /// </summary>
        public static LinkSceneModel.Channel LocalDestination(LinkSceneModel m, LinkRouteInfo route, out string copyName)
        {
            LinkSceneModel.Channel to = m.FindShared(route.ToChannel);
            copyName = null;
            if (to.WhyNotWritable() == null) return to;
            LinkSceneModel.Channel copy = m.Find(to.Name + "-local");
            if (copy != null && copy.Schema.Name == to.Schema.Name && copy.WhyNotWritable() == null) return copy;
            copyName = FreeChannelName(to.Hub, to.Name + "-local");
            return null;
        }

        /// <summary>The map that already works a graph asset from a route's source in the scene, or null.</summary>
        public static LinkGraphMap MapOf(LinkSceneModel m, LinkRouteInfo route, LinkGraphAsset graph) =>
            graph == null ? null : m.Maps.Find(x => x.GraphAsset == graph && x.Input == m.FindShared(route.FromChannel)?.Name);

        /// <summary>
        /// Works a route's graph in the scene, beside the hub (D17): a map from the route's source to
        /// <see cref="LocalDestination"/>, whose copy of the destination is made here. One step of Undo.
        /// </summary>
        public static LinkGraphMap RunInScene(LinkSceneModel m, LinkRouteInfo route, LinkGraphAsset graph)
        {
            if (WhyNotInScene(m, route) is { } why) throw new InvalidOperationException(why);
            if (MapOf(m, route, graph) is { } already) return already;
            int group = Begin("Run Route In Scene");
            LinkSceneModel.Channel to = LocalDestination(m, route, out string copyName);
            if (to == null)
            {
                LinkSceneModel.Channel original = m.FindShared(route.ToChannel);
                Duplicate(original.Hub, original.Row, copyName);
                m = LinkSceneModel.Read();
                to = m.Find(copyName);
            }
            LinkGraphMap map = MapTo(m.FindShared(route.FromChannel), to, null, false, graph);
            End(group, map);
            return map;
        }

        /// <summary>Makes a graph asset for a map's two channels, beside the scene unless a folder is given, and gives it to the map.</summary>
        public static LinkGraphAsset NewGraph(LinkGraphMap map, string folder = null, bool open = false)
        {
            map.Refresh();
            if (!map.IsBound) throw new InvalidOperationException($"'{map.name}' has not found its two channels.");
            ChannelSchema from = map.GetInput(0).Schema, to = map.GetOutput(0).Schema;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder ?? FolderOf(map.gameObject.scene)}/{map.Input} to {map.Output}.{LinkMappingGraph.Extension}");
            LinkMappingGraphs.Create(path, from, to);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);
            int group = Begin("New Graph");
            SerializedObject o = new(map);
            o.FindProperty("graph").objectReferenceValue = asset;
            o.ApplyModifiedProperties();
            map.MarkChanged();
            End(group, map);
            if (open) AssetDatabase.OpenAsset(asset);
            return asset;
        }

        /// <summary>The folder of a scene's file; <c>Assets</c> for a scene not saved yet.</summary>
        public static string FolderOf(Scene scene)
        {
            string path = string.IsNullOrEmpty(scene.path) ? null : Path.GetDirectoryName(scene.path)?.Replace('\\', '/');
            return string.IsNullOrEmpty(path) ? "Assets" : path;
        }

        // ------------------------------------------------------------------ undo

        private static int Begin(string name)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(name);
            s_names.Push(name);
            return Undo.GetCurrentGroup();
        }

        // An action made of others is one step, under its own name.
        private static readonly Stack<string> s_names = new();

        private static void End(int group, Component changed)
        {
            string name = s_names.Pop();
            Undo.SetCurrentGroupName(name);
            Undo.CollapseUndoOperations(group);
            if (changed == null) return;
            EditorUtility.SetDirty(changed);
            if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(changed.gameObject.scene);
        }
    }
}
