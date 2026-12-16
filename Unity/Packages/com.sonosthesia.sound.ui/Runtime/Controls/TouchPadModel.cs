// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.5, M9).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Sound.UI
{
    /// <summary>
    /// One pointer on a <see cref="TouchPad"/>, from its press to its release. Positions are in
    /// 0..1 across the pad, x to the right and y upwards; a pointer that leaves the pad keeps its
    /// touch, its position held at the edge.
    /// </summary>
    public sealed class PadTouch
    {
        /// <summary>Unique within the model that made it, increasing.</summary>
        public int serial;
        public int pointerId;
        /// <summary>Where the touch started, 0..1.</summary>
        public Vector2 startPosition;
        /// <summary>Where it is now, 0..1.</summary>
        public Vector2 position;
        /// <summary>Speed in pad widths per second, smoothed (<see cref="TouchPadModel.SpeedSmoothingSeconds"/>).</summary>
        public float speed;
        /// <summary>The pointer's pressure where the device reports one, 1 otherwise.</summary>
        public float pressure = 1f;
        /// <summary>True while the touch is short and nearly still; once false, it stays false.</summary>
        public bool isTap = true;
        /// <summary>Seconds, on the clock of the model's caller.</summary>
        public double startTime;
        public double lastTime;
        /// <summary>The size of the touch's mark, a factor of the pad's mark radius, set from outside (a binding shows its voice).</summary>
        public float markSize = 1f;
        /// <summary>The colour of the touch's mark, set from outside; the pad's mark colour when unset.</summary>
        public Color? markColor;
        /// <summary>The last positions, oldest first, for the mark's trail (at most <see cref="TouchPadModel.TrailLength"/>).</summary>
        public readonly List<Vector2> trail = new List<Vector2>();
        internal bool movedSinceFlush;
    }

    /// <summary>
    /// The pointers on a pad, without any visual element (phase 4 plan §5.5): up to
    /// <see cref="MaxTouches"/> at once, each with its position, speed, pressure and whether it is
    /// a tap so far. <see cref="started"/> and <see cref="ended"/> are raised at once;
    /// <see cref="moved"/> once per <see cref="Flush"/> for each touch that moved, as the keyboard
    /// sends its expressions once per frame. Points given to it are in the pad's local
    /// coordinates (pixels, y down, from 0 to <see cref="Width"/> and <see cref="Height"/>); times
    /// are in seconds on any clock the caller keeps.
    /// </summary>
    public sealed class TouchPadModel
    {
        public const int MaxTouches = 10;

        readonly List<PadTouch> _touches = new List<PadTouch>(MaxTouches);
        int _nextSerial;

        public float Width { get; set; } = 400f;
        public float Height { get; set; } = 300f;
        /// <summary>A touch shorter than this, which has not moved further than <see cref="TapDistance"/>, is a tap.</summary>
        public float TapSeconds { get; set; } = 0.25f;
        /// <summary>In pad widths.</summary>
        public float TapDistance { get; set; } = 0.02f;
        /// <summary>Time constant of the speed's smoothing.</summary>
        public float SpeedSmoothingSeconds { get; set; } = 0.05f;
        public int TrailLength { get; set; } = 24;

        public IReadOnlyList<PadTouch> Touches => _touches;

        public event Action<PadTouch> started;
        public event Action<PadTouch> moved;
        public event Action<PadTouch> ended;

        /// <summary>A local point as a position in 0..1, y upwards, held at the edges.</summary>
        public Vector2 Normalise(Vector2 local) => new Vector2(
            Width > 0f ? Mathf.Clamp01(local.x / Width) : 0f,
            Height > 0f ? Mathf.Clamp01(1f - local.y / Height) : 0f);

        /// <summary>A position in 0..1 as a local point.</summary>
        public Vector2 Local(Vector2 position) => new Vector2(position.x * Width, (1f - position.y) * Height);

        public PadTouch Find(int pointerId)
        {
            for (int i = 0; i < _touches.Count; i++)
                if (_touches[i].pointerId == pointerId) return _touches[i];
            return null;
        }

        /// <summary>A pointer pressed: a new touch, raising <see cref="started"/>; null when the pad holds ten or the pointer already has one.</summary>
        public PadTouch Press(int pointerId, Vector2 local, double time, float pressure = 1f)
        {
            if (_touches.Count >= MaxTouches || Find(pointerId) != null) return null;
            Vector2 p = Normalise(local);
            var touch = new PadTouch
            {
                serial = _nextSerial++,
                pointerId = pointerId,
                startPosition = p,
                position = p,
                pressure = pressure,
                startTime = time,
                lastTime = time,
            };
            touch.trail.Add(p);
            _touches.Add(touch);
            started?.Invoke(touch);
            return touch;
        }

        /// <summary>The pointer moved: its position, speed, pressure and tap state; <see cref="moved"/> waits for <see cref="Flush"/>.</summary>
        public PadTouch Move(int pointerId, Vector2 local, double time, float pressure = 1f)
        {
            PadTouch touch = Find(pointerId);
            if (touch == null) return null;
            Vector2 p = Normalise(local);
            Advance(touch, p, time);
            touch.pressure = pressure;
            if (p != touch.position) touch.movedSinceFlush = true;
            touch.position = p;
            AddTrail(touch, p);
            UpdateTap(touch, time);
            return touch;
        }

        /// <summary>The pointer was released or cancelled: raises <see cref="ended"/> and forgets the touch.</summary>
        public PadTouch Release(int pointerId, double time)
        {
            PadTouch touch = Find(pointerId);
            if (touch == null) return null;
            UpdateTap(touch, time);
            _touches.Remove(touch);
            ended?.Invoke(touch);
            return touch;
        }

        /// <summary>Ends every touch, raising <see cref="ended"/> for each; returns them.</summary>
        public List<PadTouch> ReleaseAll(double time)
        {
            var all = new List<PadTouch>(_touches);
            foreach (PadTouch t in all) Release(t.pointerId, time);
            return all;
        }

        /// <summary>
        /// Once per frame: raises <see cref="moved"/> for each touch that moved since the last
        /// flush, lets the speed of the still ones fall, and ends the tap state of long touches.
        /// </summary>
        public void Flush(double time)
        {
            for (int i = 0; i < _touches.Count; i++)
            {
                PadTouch touch = _touches[i];
                // A touch that did not move since its last event slows down as time passes.
                if (time > touch.lastTime) Advance(touch, touch.position, time);
                UpdateTap(touch, time);
                if (!touch.movedSinceFlush) continue;
                touch.movedSinceFlush = false;
                moved?.Invoke(touch);
            }
        }

        /// <summary>The speed's one-pole smoothing towards the speed of the step from the last point to <paramref name="p"/>.</summary>
        void Advance(PadTouch touch, Vector2 p, double time)
        {
            double dt = time - touch.lastTime;
            if (dt <= 0.0) return;
            float aspect = Width > 0f ? Height / Width : 1f;
            Vector2 step = new Vector2(p.x - touch.position.x, (p.y - touch.position.y) * aspect);
            float instant = (float)(step.magnitude / dt);
            float k = SpeedSmoothingSeconds > 0f ? 1f - Mathf.Exp((float)(-dt / SpeedSmoothingSeconds)) : 1f;
            touch.speed += (instant - touch.speed) * k;
            touch.lastTime = time;
        }

        void UpdateTap(PadTouch touch, double time)
        {
            if (!touch.isTap) return;
            float aspect = Width > 0f ? Height / Width : 1f;
            Vector2 d = touch.position - touch.startPosition;
            d.y *= aspect;
            if (time - touch.startTime > TapSeconds || d.magnitude > TapDistance) touch.isTap = false;
        }

        void AddTrail(PadTouch touch, Vector2 p)
        {
            touch.trail.Add(p);
            int excess = touch.trail.Count - Math.Max(1, TrailLength);
            if (excess > 0) touch.trail.RemoveRange(0, excess);
        }
    }
}
