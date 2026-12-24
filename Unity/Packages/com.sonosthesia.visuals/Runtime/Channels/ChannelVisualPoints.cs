using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Visuals.Channels
{
    /// <summary>
    /// Holds a point for each live stream of a channel (Design §5). At the stream's end the point fades, for
    /// the time the <see cref="VisualPoints"/> say, whatever the channel's tail.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Visuals/Channel Visual Points")]
    public sealed class ChannelVisualPoints : ChannelVisualTarget
    {
        [SerializeField, Tooltip("The points. Left empty, those on this GameObject.")]
        private VisualPoints points;

        [SerializeField, Tooltip("The vector3 field that gives the place, such as world, point or position. Empty: this object's place.")]
        private string positionField = "world";

        [SerializeField, Tooltip("The vector3 field that gives the direction, such as normal. Empty: up.")]
        private string directionField = "";

        [SerializeField, Tooltip("The strength, 0 to 1.")]
        private ChannelRow strength = new();

        [SerializeField, Tooltip("The free value: a pitch, a hue.")]
        private ChannelRow value = new();

        [SerializeField, Tooltip("The radius, in metres.")]
        private ChannelRow radius = new("", 0f, 1f, 0.1f, 0.1f);

        [SerializeField, Tooltip("Keep the greatest strength the stream has had, instead of following it.")]
        private bool holdStrength;

        [NonSerialized] private ChannelFieldHandle _position, _direction;
        [NonSerialized] private long[] _ids;
        [NonSerialized] private float[] _peaks;

        public void Configure(string channel, VisualPoints target, string position = "world", string direction = "",
            ChannelRow strengthRow = null, ChannelRow valueRow = null, ChannelRow radiusRow = null, bool hold = false)
        {
            points = target;
            positionField = position;
            directionField = direction;
            strength = strengthRow ?? new ChannelRow();
            value = valueRow ?? new ChannelRow();
            radius = radiusRow ?? new ChannelRow("", 0f, 1f, 0.1f, 0.1f);
            holdStrength = hold;
            SetChannel(channel);
        }

        protected override void Resolve(ChannelSchema schema, List<string> problems)
        {
            if (points == null) points = GetComponent<VisualPoints>();
            if (points == null) problems.Add("No Visual Points to add to.");
            Add(problems, ChannelRow.ResolveVector(schema, positionField, "Position", out _position));
            Add(problems, ChannelRow.ResolveVector(schema, directionField, "Direction", out _direction));
            Add(problems, strength.Resolve(schema, "Strength"));
            Add(problems, value.Resolve(schema, "Value"));
            Add(problems, radius.Resolve(schema, "Radius"));
        }

        protected override void EnsureStrands(int capacity)
        {
            if (_ids != null && _ids.Length >= capacity) return;
            Array.Resize(ref _ids, capacity);
            Array.Resize(ref _peaks, capacity);
        }

        protected override void Begin(in StreamView view)
        {
            if (points == null) return;
            float strong = strength.Read(in view);
            _peaks[view.Strand] = strong;
            _ids[view.Strand] = points.Begin(Place(in view), Direction(in view), strong, value.Read(in view), radius.Read(in view));
        }

        protected override void Step(in StreamView view)
        {
            if (points == null || _ids[view.Strand] == 0) return;
            float strong = strength.Read(in view);
            _peaks[view.Strand] = Mathf.Max(_peaks[view.Strand], strong);
            points.Move(_ids[view.Strand], Place(in view), Direction(in view), holdStrength ? _peaks[view.Strand] : strong,
                value.Read(in view), radius.Read(in view));
        }

        protected override void End(in StreamView view) => Drop(view.Strand);

        protected override void Drop(int strand)
        {
            if (_ids == null || strand >= _ids.Length || _ids[strand] == 0) return;
            if (points != null) points.End(_ids[strand]);
            _ids[strand] = 0;
        }

        private Vector3 Place(in StreamView view) => _position.IsValid ? view.GetVector3(_position) : transform.position;

        private Vector3 Direction(in StreamView view) => _direction.IsValid ? view.GetVector3(_direction) : Vector3.up;

        private static void Add(List<string> problems, string problem)
        {
            if (problem != null) problems.Add(problem);
        }
    }
}
