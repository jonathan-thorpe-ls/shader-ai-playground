using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>One scripted pointer: pressed at <see cref="start"/> for <see cref="length"/> seconds, moving along <see cref="points"/>.</summary>
    [Serializable]
    public class ScriptedStroke
    {
        [Tooltip("The pointer's identifier while it is pressed.")]
        public int pointer = 1;

        [Tooltip("Seconds from the start of the script (or of each loop).")]
        [Min(0)] public float start;

        [Tooltip("Seconds the pointer stays pressed.")]
        [Min(0)] public float length = 1f;

        [Tooltip("The path, at equal times; in viewport coordinates (0 to 1) or in pixels, as the provider says.")]
        public Vector2[] points = { Vector2.one * 0.5f };

        [Range(0, 1)] public float pressure = 1f;

        public ScriptedStroke() { }

        public ScriptedStroke(int pointer, float start, float length, params Vector2[] points)
        {
            this.pointer = pointer;
            this.start = start;
            this.length = length;
            this.points = points;
        }

        /// <summary>Where the stroke is at <paramref name="local"/> seconds from its start.</summary>
        public Vector2 PositionAt(double local)
        {
            if (points == null || points.Length == 0) return Vector2.zero;
            if (points.Length == 1 || length <= 0f) return points[0];
            double u = Math.Clamp(local / length, 0.0, 1.0) * (points.Length - 1);
            int i = Math.Min((int)u, points.Length - 2);
            return Vector2.LerpUnclamped(points[i], points[i + 1], (float)(u - i));
        }
    }

    /// <summary>
    /// Plays a list of strokes, once or in a loop (plan §5.7): for tests and for scenes that must
    /// run without a hand. With a <see cref="LiveProvider"/>, it passes that provider's pointers
    /// through while anyone presses one, and plays its script again from the start after
    /// <see cref="IdleSeconds"/> without a press ("when no one touches").
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Scripted Pointer Provider")]
    public sealed class ScriptedPointerProvider : MonoBehaviour, IPointerProvider
    {
        [SerializeField] private List<ScriptedStroke> strokes = new();

        [Tooltip("Seconds after which the script starts again; 0 plays it once.")]
        [Min(0)] [SerializeField] private float loopLength;

        [Tooltip("Points are in viewport coordinates (0 to 1 of the camera's pixel rectangle, or of the screen without a camera); otherwise in pixels.")]
        [SerializeField] private bool viewportCoordinates = true;

        [Tooltip("The camera whose pixel rectangle the viewport coordinates refer to; the screen if none.")]
        [SerializeField] private Camera referenceCamera;

        [Tooltip("A provider of real pointers (the Input System one). While it has a pointer pressed, its pointers are used and the script waits.")]
        [SerializeField] private MonoBehaviour liveProvider;

        [Tooltip("Seconds without a live press before the script plays again.")]
        [Min(0)] [SerializeField] private float idleSeconds = 2f;

        [NonSerialized] private double _startTime = double.NaN;
        [NonSerialized] private double _lastLive = double.NegativeInfinity;
        private PointerSample[] _live = new PointerSample[16];

        public IReadOnlyList<ScriptedStroke> Strokes => strokes;
        public float LoopLength => loopLength;
        public float IdleSeconds => idleSeconds;
        public IPointerProvider LiveProvider => liveProvider as IPointerProvider;
        /// <summary>True when the last <see cref="Fill"/> gave the live provider's pointers.</summary>
        public bool UsingLive { get; private set; }

        /// <summary>Sets the script; for builders and tests. The script starts at the next <see cref="Fill"/>.</summary>
        public void Configure(IEnumerable<ScriptedStroke> script, float loop = 0f, bool viewport = true,
            Camera reference = null, MonoBehaviour live = null, float idle = 2f)
        {
            strokes = new List<ScriptedStroke>(script ?? Array.Empty<ScriptedStroke>());
            loopLength = loop;
            viewportCoordinates = viewport;
            referenceCamera = reference;
            liveProvider = live is IPointerProvider ? live : null;
            idleSeconds = idle;
            Restart();
        }

        /// <summary>Plays the script from its start at the next <see cref="Fill"/>.</summary>
        public void Restart()
        {
            _startTime = double.NaN;
            _lastLive = double.NegativeInfinity;
        }

        public int Fill(Span<PointerSample> samples, double now)
        {
            if (liveProvider is IPointerProvider live && !ReferenceEquals(live, this))
            {
                int liveCount = live.Fill(_live, now);
                bool pressed = false;
                for (int i = 0; i < liveCount; i++)
                    pressed |= _live[i].Pressed;
                if (pressed)
                {
                    _lastLive = now;
                    _startTime = double.NaN;
                    UsingLive = true;
                    int n = Math.Min(liveCount, samples.Length);
                    _live.AsSpan(0, n).CopyTo(samples);
                    return n;
                }
                UsingLive = false;
                if (now - _lastLive < idleSeconds)
                    return 0;
            }
            UsingLive = false;

            if (double.IsNaN(_startTime))
                _startTime = now;
            double local = now - _startTime;
            if (loopLength > 0f)
                local %= loopLength;

            Rect pixels = viewportCoordinates ? PixelRect() : default;
            int count = 0;
            foreach (ScriptedStroke stroke in strokes)
            {
                if (stroke == null || count == samples.Length) continue;
                double t = local - stroke.start;
                if (t < 0 || t >= stroke.length) continue;
                Vector2 point = stroke.PositionAt(t);
                if (viewportCoordinates)
                    point = pixels.position + Vector2.Scale(point, pixels.size);
                samples[count++] = new PointerSample(stroke.pointer, point, true, stroke.pressure, now);
            }
            return count;
        }

        private Rect PixelRect() =>
            referenceCamera != null ? referenceCamera.pixelRect : new Rect(0, 0, Screen.width, Screen.height);
    }
}
