// SPDX-License-Identifier: MIT
//
// Segment shapes follow the definition stated in the header of the core package's
// AdsrEnvelope.cs (exponential approach to an aim point beyond the target, ending at the target
// after the stated time); this file restates that formula and shares no code with it.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Sound.UI
{
    public enum EnvelopeField
    {
        Attack,
        Decay,
        Sustain,
        Release,
    }

    public enum EnvelopeHandle
    {
        None = -1,
        /// <summary>The attack peak: its x is the attack time.</summary>
        Attack,
        /// <summary>The decay end, at the sustain level: x is the decay time, y the sustain level.</summary>
        DecaySustain,
        /// <summary>The release end: its x is the release time.</summary>
        Release,
    }

    /// <summary>One drawn piece of the envelope, from one level to another across an x span.</summary>
    public struct EnvelopeSegment
    {
        public float x0, x1;
        public float level0, level1;
        /// <summary>The overshoot ratio r of the segment (see <see cref="EnvelopeGraphModel.SegmentLevel"/>).</summary>
        public float overshoot;

        /// <summary>Level at a fraction 0..1 of the segment's time.</summary>
        public float LevelAt(float u) => EnvelopeGraphModel.SegmentLevel(level0, level1, overshoot, u);
    }

    /// <summary>
    /// Behaviour and geometry of an <see cref="EnvelopeGraph"/> without a visual element (phase 2
    /// plan §7.3). Values: attack, decay and release in seconds, sustain level 0..1. The drawing
    /// area is split into fixed shares: attack, decay and release each take <see cref="TimeShare"/>
    /// of the width and sustain the rest; within its share a time maps to x through the time
    /// taper, so dragging one handle never moves another and nothing rescales under the pointer.
    /// Points are in local coordinates (pixels, y down); the area is inset by <see cref="Inset"/>
    /// so the handles stay inside.
    /// </summary>
    public sealed class EnvelopeGraphModel
    {
        public const float TimeShare = 0.27f;
        public const float SustainShare = 1f - 3f * TimeShare;
        public const float Inset = 10f;
        public const float HandleHitRadius = 14f;
        /// <summary>Normalised movement below which a drag leaves a value as it is (float round trips).</summary>
        public const float PositionTolerance = 1e-5f;
        /// <summary>Overshoot ratios of the segments, as in the core package's AdsrEnvelope.</summary>
        public const float AttackOvershoot = 0.3f;
        public const float DecayReleaseOvershoot = 0.001f;

        readonly float[] _values = { 0.005f, 0.2f, 0.8f, 0.2f };
        readonly List<EnvelopeSegment> _segments = new List<EnvelopeSegment>(4);
        float _minSeconds;
        float _maxSeconds = 10f;
        Func<float, float> _toNormalised;
        Func<float, float> _fromNormalised;
        int _pointerId = -1;
        Vector2 _grabOffset;

        /// <summary>
        /// Distance from a handle within which a press takes it; <see cref="HandleHitRadius"/> by
        /// default, larger on a phone (phase 3, M5: 17 units, a 9 mm target).
        /// </summary>
        public float HitRadius { get; set; } = HandleHitRadius;

        public EnvelopeGraphModel() => SetTimeScale(0f, 10f, null, null);

        public float Width { get; set; } = 320f;
        public float Height { get; set; } = 140f;

        public float Attack => _values[(int)EnvelopeField.Attack];
        public float Decay => _values[(int)EnvelopeField.Decay];
        public float Sustain => _values[(int)EnvelopeField.Sustain];
        public float Release => _values[(int)EnvelopeField.Release];

        public float MinSeconds => _minSeconds;
        public float MaxSeconds => _maxSeconds;
        public EnvelopeHandle ActiveHandle { get; private set; } = EnvelopeHandle.None;
        public bool IsDragging => _pointerId >= 0;
        public int DragPointerId => _pointerId;

        /// <summary>The drawing area inside the inset.</summary>
        public Rect Area => new Rect(Inset, Inset, Mathf.Max(0f, Width - 2f * Inset), Mathf.Max(0f, Height - 2f * Inset));

        /// <summary>
        /// Sets the time range and taper shared by attack, decay and release. Without functions
        /// the taper is cubic (normalised = cube root of the fraction of the range), the taper the
        /// core package gives its envelope times. Values already set are clamped to the range.
        /// </summary>
        public void SetTimeScale(float minSeconds, float maxSeconds, Func<float, float> toNormalised, Func<float, float> fromNormalised)
        {
            _minSeconds = Mathf.Max(0f, minSeconds);
            _maxSeconds = Mathf.Max(_minSeconds, maxSeconds);
            float min = _minSeconds, max = _maxSeconds;
            _toNormalised = toNormalised ?? (s => max <= min ? 0f : Mathf.Pow(Mathf.Clamp01((s - min) / (max - min)), 1f / 3f));
            _fromNormalised = fromNormalised ?? (t => { t = Mathf.Clamp01(t); return min + (max - min) * t * t * t; });
            foreach (EnvelopeField f in new[] { EnvelopeField.Attack, EnvelopeField.Decay, EnvelopeField.Release })
                _values[(int)f] = ClampValue(f, _values[(int)f]);
        }

        public float Get(EnvelopeField field) => _values[(int)field];

        float ClampValue(EnvelopeField field, float value)
        {
            if (float.IsNaN(value)) value = 0f;
            return field == EnvelopeField.Sustain
                ? Mathf.Clamp01(value)
                : Mathf.Clamp(value, _minSeconds, _maxSeconds);
        }

        /// <summary>Sets a value, clamped to its range. True if it changed.</summary>
        public bool Set(EnvelopeField field, float value)
        {
            float v = ClampValue(field, value);
            if (v == _values[(int)field]) return false;
            _values[(int)field] = v;
            return true;
        }

        /// <summary>Normalised position 0..1 of a time within its share.</summary>
        public float TimeToNormalised(float seconds) => Mathf.Clamp01(_toNormalised(seconds));

        float SegmentStart(int share) => Area.x + Area.width * TimeShare * share;
        float SustainEnd => Area.x + Area.width * (2f * TimeShare + SustainShare);
        float TimeX(float boxStart, float seconds) => boxStart + Area.width * TimeShare * TimeToNormalised(seconds);
        float LevelY(float level) => Area.yMax - Area.height * level;

        public Vector2 HandlePosition(EnvelopeHandle handle)
        {
            switch (handle)
            {
                case EnvelopeHandle.Attack: return new Vector2(TimeX(SegmentStart(0), Attack), LevelY(1f));
                case EnvelopeHandle.DecaySustain: return new Vector2(TimeX(SegmentStart(1), Decay), LevelY(Sustain));
                case EnvelopeHandle.Release: return new Vector2(TimeX(SustainEnd, Release), LevelY(0f));
                default: return new Vector2(float.NaN, float.NaN);
            }
        }

        /// <summary>The handle nearest a point within <see cref="HitRadius"/>, or none.</summary>
        public EnvelopeHandle HandleAt(Vector2 p)
        {
            EnvelopeHandle best = EnvelopeHandle.None;
            float bestDistance = HitRadius;
            foreach (EnvelopeHandle h in new[] { EnvelopeHandle.Attack, EnvelopeHandle.DecaySustain, EnvelopeHandle.Release })
            {
                float d = Vector2.Distance(HandlePosition(h), p);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = h;
                }
            }
            return best;
        }

        /// <summary>Starts dragging the handle under a point. False when there is none or another pointer drags.</summary>
        public bool BeginDrag(int pointerId, Vector2 p)
        {
            if (_pointerId >= 0) return false;
            EnvelopeHandle h = HandleAt(p);
            if (h == EnvelopeHandle.None) return false;
            _pointerId = pointerId;
            ActiveHandle = h;
            _grabOffset = HandlePosition(h) - p;
            return true;
        }

        /// <summary>
        /// Moves the dragged handle with the pointer (keeping the offset at which it was grabbed)
        /// and adds the fields that changed to <paramref name="changed"/>. Only the values the
        /// handle stands for change; each is clamped to its range.
        /// </summary>
        public void Drag(int pointerId, Vector2 p, List<EnvelopeField> changed)
        {
            if (pointerId != _pointerId) return;
            Vector2 at = p + _grabOffset;
            float share = Area.width * TimeShare;
            void Apply(EnvelopeField f, float v)
            {
                if (Set(f, v)) changed?.Add(f);
            }
            // A time changes only when its handle's normalised position does, so a move along the
            // other axis never alters it through a round trip of the taper.
            void ApplyTime(EnvelopeField f, float boxStart)
            {
                if (share <= 0f) return;
                float t = Mathf.Clamp01((at.x - boxStart) / share);
                if (Mathf.Abs(t - TimeToNormalised(Get(f))) < PositionTolerance) return;
                Apply(f, _fromNormalised(t));
            }
            switch (ActiveHandle)
            {
                case EnvelopeHandle.Attack:
                    ApplyTime(EnvelopeField.Attack, SegmentStart(0));
                    break;
                case EnvelopeHandle.DecaySustain:
                    ApplyTime(EnvelopeField.Decay, SegmentStart(1));
                    if (Area.height > 0f)
                    {
                        float level = Mathf.Clamp01((Area.yMax - at.y) / Area.height);
                        if (Mathf.Abs(level - Sustain) >= PositionTolerance) Apply(EnvelopeField.Sustain, level);
                    }
                    break;
                case EnvelopeHandle.Release:
                    ApplyTime(EnvelopeField.Release, SustainEnd);
                    break;
            }
        }

        public bool EndDrag(int pointerId)
        {
            if (pointerId != _pointerId) return false;
            _pointerId = -1;
            ActiveHandle = EnvelopeHandle.None;
            return true;
        }

        /// <summary>
        /// The pieces to draw, left to right: attack from 0 to 1, decay from 1 to the sustain
        /// level, sustain held, release from the sustain level to 0. A drawing iterates them.
        /// </summary>
        public IReadOnlyList<EnvelopeSegment> Segments
        {
            get
            {
                Vector2 a = HandlePosition(EnvelopeHandle.Attack);
                Vector2 d = HandlePosition(EnvelopeHandle.DecaySustain);
                Vector2 r = HandlePosition(EnvelopeHandle.Release);
                _segments.Clear();
                _segments.Add(new EnvelopeSegment { x0 = Area.x, x1 = a.x, level0 = 0f, level1 = 1f, overshoot = AttackOvershoot });
                _segments.Add(new EnvelopeSegment { x0 = a.x, x1 = d.x, level0 = 1f, level1 = Sustain, overshoot = DecayReleaseOvershoot });
                _segments.Add(new EnvelopeSegment { x0 = d.x, x1 = SustainEnd, level0 = Sustain, level1 = Sustain, overshoot = DecayReleaseOvershoot });
                _segments.Add(new EnvelopeSegment { x0 = SustainEnd, x1 = r.x, level0 = Sustain, level1 = 0f, overshoot = DecayReleaseOvershoot });
                return _segments;
            }
        }

        /// <summary>A point of a segment at a fraction of its time, in local coordinates.</summary>
        public Vector2 SegmentPoint(EnvelopeSegment s, float u) =>
            new Vector2(Mathf.Lerp(s.x0, s.x1, u), LevelY(s.LevelAt(u)));

        /// <summary>
        /// Level of a segment from v0 to target T with overshoot ratio r, at a fraction u of its
        /// time: T + (v0 - T)((1 + r) q^u - r) with q = r / (1 + r). This is the envelope's value
        /// after update k of n at u = k / n: A + (v0 - A) c^k with aim A = T + r (T - v0) and
        /// c = q^(1/n).
        /// </summary>
        public static float SegmentLevel(float from, float to, float overshoot, float u)
        {
            float q = overshoot / (1f + overshoot);
            return to + (from - to) * ((1f + overshoot) * Mathf.Pow(q, Mathf.Clamp01(u)) - overshoot);
        }
    }
}
