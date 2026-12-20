using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// A hub on a manual clock with touch channels, pads (box volumes of 1 m, unturned unless
    /// asked) and actors (spheres of 5 cm), stepped frame by frame in Edit Mode: each frame ticks
    /// every pad in the order it was made, then steps the hub. Every end of every channel is kept.
    /// </summary>
    internal sealed class TouchRig : IDisposable
    {
        private readonly List<Object> _made = new();
        private readonly List<TouchSource> _sources = new();
        public readonly ControlChannelHub Hub;
        public readonly List<(string Channel, StrandEvent End)> Ended = new();

        public static readonly Vector3 Outside = new(50f, 50f, 50f);

        public TouchRig(params string[] channels) : this(ChannelSchemas.TouchName, channels) { }

        /// <summary>A rig whose channels are of the <c>pitchedTouch</c> schema (Phase 7).</summary>
        public static TouchRig Pitched(params string[] channels) => new(ChannelSchemas.PitchedTouchName, channels);

        private TouchRig(string schema, string[] channels)
        {
            GameObject root = Made(new GameObject("hub"));
            Hub = root.AddComponent<ControlChannelHub>();
            ChannelDeclaration[] rows = new ChannelDeclaration[channels.Length];
            for (int i = 0; i < channels.Length; i++)
                rows[i] = new ChannelDeclaration(channels[i], schema);
            Hub.Configure(ChannelClockMode.Manual, false, rows);
            foreach (string channel in channels)
                Assert.That(Hub.TryGetChannel(channel, out _), Is.True, string.Join("; ", Hub.Problems));
        }

        public ControlChannel Channel(string name)
        {
            Assert.That(Hub.TryGetChannel(name, out ControlChannel channel), Is.True);
            return channel;
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>An empty object under the hub (or under <paramref name="parent"/>), for groups.</summary>
        public GameObject Node(string name, GameObject parent = null)
        {
            GameObject node = new(name);
            node.transform.SetParent(parent != null ? parent.transform : Hub.transform, false);
            return node;
        }

        public TouchSource Pad(string name, Vector3 position, string channel = "touch", GameObject parent = null,
            Quaternion? rotation = null, TouchDistanceMode mode = TouchDistanceMode.FromCentre)
        {
            GameObject pad = Node(name, parent);
            pad.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
            BoxCollider box = pad.AddComponent<BoxCollider>();
            TouchSource source = pad.AddComponent<TouchSource>();
            source.Configure(channel, box, mode);
            _sources.Add(source);
            return source;
        }

        public TouchActor Actor(string name, Vector3 position)
        {
            GameObject go = Made(new GameObject(name));
            go.transform.position = position;
            go.AddComponent<SphereCollider>().radius = 0.05f;
            return go.AddComponent<TouchActor>();
        }

        public InteractionKillZone KillZone(string name, Vector3 position, Vector3 size, InteractionLayers layers)
        {
            GameObject go = Made(new GameObject(name));
            go.transform.position = position;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
            InteractionKillZone zone = go.AddComponent<InteractionKillZone>();
            zone.Configure(box, layers);
            return zone;
        }

        public void Frame(double time)
        {
            Hub.ManualTime = time;
            foreach (TouchSource source in _sources)
                source.Tick();
            Hub.StepManual(time);
            foreach (ChannelDeclaration row in Hub.Declarations)
                if (Hub.TryGetChannel(row.name, out ControlChannel channel))
                    foreach (StrandEvent end in channel.Ended)
                        Ended.Add((row.name, end));
        }

        /// <summary>The reason a stream ended, or <see cref="StreamEndReason.None"/> if it has not.</summary>
        public StreamEndReason ReasonOf(StreamId id)
        {
            foreach ((string _, StrandEvent end) in Ended)
                if (end.Id == id)
                    return end.Reason;
            return StreamEndReason.None;
        }

        public void Dispose()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            _sources.Clear();
        }
    }
}
