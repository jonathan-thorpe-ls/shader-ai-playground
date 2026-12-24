using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Visuals.Channels
{
    /// <summary>
    /// Sends an event to an effect when a stream begins, when it ends, and at an interval while it lives
    /// (Design §4). A row per attribute says which field gives it.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Visuals/Channel Visual Events")]
    public sealed class ChannelVisualEvents : ChannelVisualTarget
    {
        [SerializeField, Tooltip("The events of the effect. Left empty, those on this GameObject.")]
        private VisualEvents events;

        [SerializeField, Tooltip("The event sent when a stream begins. Empty: none.")]
        private string beginEvent = "";

        [SerializeField, Tooltip("The event sent when a stream ends. Empty: none.")]
        private string endEvent = "";

        [SerializeField, Min(0f), Tooltip("Seconds between the begin event and the same again while the stream lives. 0: once.")]
        private float repeat;

        [SerializeField, Tooltip("The vector3 field that gives the place, such as world, point or position. Empty: this object's place.")]
        private string positionField = "world";

        [SerializeField, Tooltip("The vector3 field that gives the velocity. Empty: none.")]
        private string velocityField = "";

        [SerializeField, Tooltip("The strength, 0 to 1.")]
        private ChannelRow strength = new();

        [SerializeField, Tooltip("What multiplies the event's count.")]
        private ChannelRow count = new();

        [SerializeField, Tooltip("Where in the gradient the colour is read, 0 to 1.")]
        private ChannelRow colour = new();

        [SerializeField, Tooltip("The colours.")]
        private Gradient gradient = new();

        [NonSerialized] private ChannelFieldHandle _position, _velocity;
        [NonSerialized] private int _begin = -1, _end = -1;
        [NonSerialized] private float[] _last;

        public void Configure(string channel, VisualEvents target, string begin, string end = "", float repeatSeconds = 0f,
            string position = "world", string velocity = "", ChannelRow strengthRow = null, ChannelRow countRow = null,
            ChannelRow colourRow = null, Gradient colours = null)
        {
            events = target;
            beginEvent = begin;
            endEvent = end;
            repeat = Mathf.Max(0f, repeatSeconds);
            positionField = position;
            velocityField = velocity;
            strength = strengthRow ?? new ChannelRow();
            count = countRow ?? new ChannelRow();
            colour = colourRow ?? new ChannelRow();
            gradient = colours ?? new Gradient();
            SetChannel(channel);
        }

        protected override void Resolve(ChannelSchema schema, List<string> problems)
        {
            if (events == null) events = GetComponent<VisualEvents>();
            _begin = Find(beginEvent, problems);
            _end = Find(endEvent, problems);
            Add(problems, ChannelRow.ResolveVector(schema, positionField, "Position", out _position));
            Add(problems, ChannelRow.ResolveVector(schema, velocityField, "Velocity", out _velocity));
            Add(problems, strength.Resolve(schema, "Strength"));
            Add(problems, count.Resolve(schema, "Count"));
            Add(problems, colour.Resolve(schema, "Colour"));
        }

        protected override void EnsureStrands(int capacity)
        {
            if (_last == null || _last.Length < capacity) Array.Resize(ref _last, capacity);
        }

        protected override void Begin(in StreamView view)
        {
            _last[view.Strand] = view.Age;
            Send(_begin, in view);
        }

        protected override void Step(in StreamView view)
        {
            if (repeat <= 0f || view.Age - _last[view.Strand] < repeat) return;
            // On the grid of the begin, so that the interval does not drift with the frame rate; one a frame at most.
            _last[view.Strand] += repeat * Mathf.Floor((view.Age - _last[view.Strand]) / repeat);
            Send(_begin, in view);
        }

        protected override void End(in StreamView view) => Send(_end, in view);

        protected override void Drop(int strand)
        {
        }

        private void Send(int handle, in StreamView view)
        {
            if (handle < 0 || events == null) return;
            events.Send(handle, new VisualPayload(_position.IsValid ? view.GetVector3(_position) : transform.position, strength.Read(in view))
            {
                Velocity = view.GetVector3(_velocity),
                Color = gradient.Evaluate(colour.Read(in view)),
                Count = count.Read(in view)
            });
        }

        private int Find(string eventName, List<string> problems)
        {
            if (string.IsNullOrWhiteSpace(eventName)) return -1;
            if (events == null) problems.Add("No Visual Events to send to.");
            else if (events.TryFind(eventName, out int handle)) return handle;
            else problems.Add($"Visual Events has no '{eventName}'.");
            return -1;
        }

        private static void Add(List<string> problems, string problem)
        {
            if (problem != null) problems.Add(problem);
        }
    }
}
