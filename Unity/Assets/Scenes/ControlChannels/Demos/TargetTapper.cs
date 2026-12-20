using System;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A scripted pointer that taps a row of targets in a set order (Control Channels Phase 7,
    /// scene <c>1 Pitched Targets</c>): one tap every <see cref="Interval"/> seconds, held for
    /// <see cref="Press"/>, at the point of the screen where its camera sees the target's centre,
    /// worked out at each frame so that it does not depend on the Game view's size. A function of
    /// the time only (the clock starts at the first <see cref="Fill"/>): a test knows every tap.
    /// </summary>
    public sealed class TargetTapper : MonoBehaviour, IPointerProvider
    {
        [SerializeField] private Transform[] targets = Array.Empty<Transform>();
        [Tooltip("The targets' indices in the order they are tapped, again and again.")]
        [SerializeField] private int[] order = Array.Empty<int>();
        [SerializeField] private Camera view;
        [SerializeField] private float interval = 0.5f;
        [SerializeField] private float press = 0.3f;

        private double _start = double.NaN;

        public float Interval => interval;
        public float Press => press;
        public int Count => order.Length;

        public void Configure(Transform[] tapped, int[] sequence, Camera camera, float every, float held)
        {
            targets = tapped;
            order = sequence;
            view = camera;
            interval = every;
            press = held;
            _start = double.NaN;
        }

        /// <summary>The target pressed at <paramref name="local"/> seconds from the start, or -1 between taps.</summary>
        public int TargetAt(double local)
        {
            if (order.Length == 0 || interval <= 0f || local < 0) return -1;
            long slot = (long)Math.Floor(local / interval);
            return local - slot * interval < press ? order[slot % order.Length] : -1;
        }

        public int Fill(Span<PointerSample> samples, double now)
        {
            if (double.IsNaN(_start)) _start = now;
            int index = TargetAt(now - _start);
            Camera camera = view != null ? view : Camera.main;
            if (index < 0 || index >= targets.Length || targets[index] == null || camera == null || samples.Length == 0)
                return 0;
            Vector3 screen = camera.WorldToScreenPoint(targets[index].position);
            samples[0] = new PointerSample(1, new Vector2(screen.x, screen.y), true, 1f, now);
            return 1;
        }
    }
}
