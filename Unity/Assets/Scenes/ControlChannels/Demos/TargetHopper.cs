using System;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Moves a touch actor over a row of points in a set order (Control Channels Phase 7, scene
    /// <c>1 Pitched Targets</c>): for each point in turn it comes down from <see cref="Rise"/>
    /// above it to the point, stays, goes back up, and travels to the next. The place is a function
    /// of the time only (<see cref="Place"/>); in Play Mode it follows the physics clock, before
    /// the touch sources sample their actors in the same step.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class TargetHopper : MonoBehaviour
    {
        // The parts of a slot, as fractions of the interval.
        public const float DownEnd = 0.2f, UpStart = 0.55f, UpEnd = 0.7f;

        [SerializeField] private Vector3[] points = Array.Empty<Vector3>();
        [Tooltip("The points' indices in the order they are visited, again and again.")]
        [SerializeField] private int[] order = Array.Empty<int>();
        [SerializeField] private float interval = 0.6f;
        [SerializeField] private float rise = 0.3f;

        public float Interval => interval;
        public float Rise => rise;
        public int Count => order.Length;

        public void Configure(Vector3[] row, int[] sequence, float every, float height)
        {
            points = row;
            order = sequence;
            interval = every;
            rise = height;
        }

        /// <summary>The point whose slot holds <paramref name="time"/>, and where the slot is, 0 to 1.</summary>
        public int SlotAt(double time, out float within)
        {
            within = 0f;
            if (order.Length == 0 || interval <= 0f) return -1;
            double t = Math.Max(0.0, time);
            long slot = (long)Math.Floor(t / interval);
            within = (float)(t / interval - slot);
            return (int)(slot % order.Length);
        }

        /// <summary>Where the actor is at <paramref name="time"/>.</summary>
        public Vector3 PositionAt(double time)
        {
            int slot = SlotAt(time, out float u);
            if (slot < 0 || points.Length == 0) return transform.position;
            Vector3 here = points[order[slot]];
            Vector3 next = points[order[(slot + 1) % order.Length]];
            Vector3 up = Vector3.up * rise;
            if (u < DownEnd) return Vector3.Lerp(here + up, here, Smooth(u / DownEnd));
            if (u < UpStart) return here;
            if (u < UpEnd) return Vector3.Lerp(here, here + up, Smooth((u - UpStart) / (UpEnd - UpStart)));
            return Vector3.Lerp(here + up, next + up, Smooth((u - UpEnd) / (1f - UpEnd)));
        }

        private static float Smooth(float u) => u * u * (3f - 2f * u);

        public void Place(double time) => transform.position = PositionAt(time);

        private double _start = double.NaN;

        private void FixedUpdate()
        {
            double now = Time.fixedTimeAsDouble;
            if (double.IsNaN(_start)) _start = now;
            Place(now - _start);
        }
    }
}
