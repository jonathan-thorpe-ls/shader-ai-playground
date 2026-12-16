using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A consumer written in code against <see cref="IChannelListener"/> (scene <c>5 Listener</c>,
    /// Design §11.2): a trail per stream, drawn by a line of its own. Each stream turns around the
    /// centre from its fixed <c>angle</c> (in turns), its radius growing with its age from its
    /// fixed <c>radius</c>, in the colour of its <c>hue</c>; the trail fades over the tail and its
    /// line goes back to a pool of lines when the strand is freed.
    /// </summary>
    [ExecuteAlways]
    public sealed class StreamTrails : MonoBehaviour, IChannelListener
    {
        private sealed class Trail
        {
            public LineRenderer Line;
            public Vector3[] Points;
            public int Count;
        }

        [SerializeField] private string channelName = "sparks";
        [SerializeField] private Material lineMaterial;
        [SerializeField] private float turnsPerSecond = 0.35f;
        [SerializeField] private float growth = 1.2f;
        [SerializeField] private float width = 0.12f;
        [SerializeField] [Range(4, 256)] private int points = 64;

        private readonly ChannelBinding _binding = new();
        private ControlChannel _channel;
        private Trail[] _byStrand = Array.Empty<Trail>();
        private readonly Stack<Trail> _free = new();
        private ChannelFieldHandle _angle, _radius, _hue;

        public ControlChannel Channel => _channel;
        /// <summary>Lines made so far.</summary>
        public int Made { get; private set; }
        /// <summary>Trails drawn now, tails included.</summary>
        public int InUse { get; private set; }
        /// <summary>Trails begun since enabled: one per stream.</summary>
        public int Begun { get; private set; }

        public void Configure(string channel, Material material, float turns, float radiusPerSecond, float lineWidth, int length)
        {
            Detach();
            channelName = channel;
            lineMaterial = material;
            turnsPerSecond = turns;
            growth = radiusPerSecond;
            width = lineWidth;
            points = length;
            _binding.Clear();
            if (isActiveAndEnabled) Refresh();
        }

        /// <summary>The trail of a strand, for tests.</summary>
        public LineRenderer LineOf(int strand) =>
            strand >= 0 && strand < _byStrand.Length ? _byStrand[strand]?.Line : null;

        /// <summary>Follows the channel if a hub changed. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            _binding.Refresh(this, channelName);
            if (ReferenceEquals(_binding.Channel, _channel)) return;
            Detach();
            _channel = _binding.Channel;
            if (_channel == null) return;
            ChannelSchema schema = _channel.Schema;
            _angle = schema.TryGetHandle("angle", out ChannelFieldHandle angle) ? angle : default;
            _radius = schema.TryGetHandle("radius", out ChannelFieldHandle radius) ? radius : default;
            _hue = schema.TryGetHandle("hue", out ChannelFieldHandle hue) ? hue : default;
            _byStrand = new Trail[_channel.Capacity];
            _channel.AddListener(this);
        }

        public void OnCapacityChanged(ControlChannel channel, int capacity) => Array.Resize(ref _byStrand, capacity);

        public void OnBegin(ControlChannel channel, int strand)
        {
            Trail trail = _free.Count > 0 ? _free.Pop() : Make();
            trail.Count = 0;
            trail.Line.positionCount = 0;
            trail.Line.gameObject.SetActive(true);
            _byStrand[strand] = trail;
            InUse++;
            Begun++;
        }

        public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }

        public void OnFree(ControlChannel channel, int strand)
        {
            Trail trail = _byStrand[strand];
            if (trail == null) return;
            _byStrand[strand] = null;
            trail.Line.gameObject.SetActive(false);
            _free.Push(trail);
            InUse--;
        }

        public void OnStepped(ControlChannel channel)
        {
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                int strand = active[i];
                Trail trail = _byStrand[strand];
                if (trail == null) continue;
                StreamView view = channel.View(strand);
                if (view.IsLive)
                    Append(trail, PointOf(view));
                float alpha = view.IsReleased ? 1f - view.TailProgress : 1f;
                Color color = Color.HSVToRGB(Mathf.Repeat(view.GetFloat(_hue), 1f), 0.7f, 1f);
                color.a = alpha;
                Color faded = color;
                faded.a = 0f;
                trail.Line.startColor = faded;
                trail.Line.endColor = color;
            }
        }

        /// <summary>Where a live stream is now.</summary>
        public Vector3 PointOf(in StreamView view)
        {
            float turns = view.GetFloat(_angle) + view.Age * turnsPerSecond;
            float radius = view.GetFloat(_radius) + view.Age * growth;
            float angle = turns * Mathf.PI * 2f;
            return transform.position + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }

        private void Append(Trail trail, Vector3 point)
        {
            if (trail.Count == trail.Points.Length)
            {
                Array.Copy(trail.Points, 1, trail.Points, 0, trail.Points.Length - 1);
                trail.Count--;
            }
            trail.Points[trail.Count++] = point;
            trail.Line.positionCount = trail.Count;
            trail.Line.SetPositions(trail.Points);
        }

        private Trail Make()
        {
            GameObject made = new($"Trail {Made}");
            made.transform.SetParent(transform, false);
            if (!Application.isPlaying) made.hideFlags = HideFlags.DontSave;
            LineRenderer line = made.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = lineMaterial;
            line.widthMultiplier = width;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Made++;
            return new Trail { Line = line, Points = new Vector3[Mathf.Max(4, points)] };
        }

        private void Detach()
        {
            if (_channel != null)
                _channel.RemoveListener(this);
            _channel = null;
            for (int strand = 0; strand < _byStrand.Length; strand++)
            {
                Trail trail = _byStrand[strand];
                if (trail == null) continue;
                _byStrand[strand] = null;
                if (trail.Line != null) trail.Line.gameObject.SetActive(false);
                _free.Push(trail);
            }
            InUse = 0;
        }

        private void OnEnable()
        {
            Begun = 0;
            Refresh();
        }

        private void OnDisable()
        {
            Detach();
            _binding.Clear();
        }

        private void OnDestroy()
        {
            foreach (Trail trail in _free)
            {
                if (trail.Line == null) continue;
                if (Application.isPlaying) Destroy(trail.Line.gameObject);
                else DestroyImmediate(trail.Line.gameObject);
            }
            _free.Clear();
        }

        private void Update() => Refresh();
    }
}
