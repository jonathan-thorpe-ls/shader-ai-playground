using System;

namespace Sonosthesia.Signals
{
    public enum ControlPlaybackDirection : byte
    {
        Forward = 0,
        Reverse = 1,
        Stationary = 2
    }

    /// <summary>Why a frame does not continue from the previous one.</summary>
    public enum ControlDiscontinuity : byte
    {
        None = 0,
        Initial = 1,
        Seek = 2,
        DirectionChange = 3,
        Rebuild = 4,
        ClockChange = 5,
        GraphChange = 6,
        Reset = 7
    }

    public readonly struct ControlFrameHeader
    {
        public readonly double Time;
        public readonly double DeltaTime;
        public readonly ControlPlaybackDirection Direction;
        public readonly ControlDiscontinuity Discontinuity;

        public ControlFrameHeader(
            double time,
            double deltaTime,
            ControlPlaybackDirection direction,
            ControlDiscontinuity discontinuity)
        {
            Time = time;
            DeltaTime = deltaTime;
            Direction = direction;
            Discontinuity = discontinuity;
        }

        public bool IsDiscontinuous => Discontinuity != ControlDiscontinuity.None;

        public static ControlFrameHeader Forward(double time, double deltaTime) =>
            new(time, deltaTime, deltaTime > 0 ? ControlPlaybackDirection.Forward : ControlPlaybackDirection.Stationary,
                ControlDiscontinuity.None);
    }

    /// <summary>
    /// The only way stateful operations learn how much time to integrate.
    /// Forward continuous frames integrate their delta; stationary and
    /// reverse frames hold; discontinuities reset.
    /// </summary>
    public readonly struct ControlTimeStep
    {
        public readonly double Time;
        public readonly float Integrate;
        public readonly bool Reset;
        public readonly ControlDiscontinuity Reason;

        private ControlTimeStep(double time, float integrate, bool reset, ControlDiscontinuity reason)
        {
            Time = time;
            Integrate = integrate;
            Reset = reset;
            Reason = reason;
        }

        public bool Advancing => Integrate > 0f;

        public static ControlTimeStep From(in ControlFrameHeader header)
        {
            if (header.IsDiscontinuous)
                return new ControlTimeStep(header.Time, 0f, true, header.Discontinuity);
            float integrate = header.Direction == ControlPlaybackDirection.Forward && header.DeltaTime > 0
                ? (float)header.DeltaTime
                : 0f;
            return new ControlTimeStep(header.Time, integrate, false, ControlDiscontinuity.None);
        }
    }

    /// <summary>
    /// Shared playback-time tracker for Timeline mixers and other time sources.
    /// Reports a discontinuity on the first frame, on jumps beyond the
    /// tolerance, and when the non-stationary direction changes, including
    /// reverse, pause, forward sequences.
    /// </summary>
    public struct ControlPlaybackTracker
    {
        public const double MinimumJumpTolerance = 0.05;

        private double _previousTime;
        private bool _hasPrevious;
        private ControlPlaybackDirection _lastMovingDirection;
        private bool _hasMovingDirection;
        private ControlDiscontinuity _pending;

        /// <summary>Forces the next frame to be discontinuous with the given reason.</summary>
        public void Invalidate(ControlDiscontinuity reason)
        {
            _pending = reason;
        }

        public void Clear()
        {
            _hasPrevious = false;
            _hasMovingDirection = false;
            _pending = ControlDiscontinuity.None;
        }

        public ControlFrameHeader Advance(double time, double frameDeltaTime)
        {
            if (!_hasPrevious)
            {
                _hasPrevious = true;
                _hasMovingDirection = false;
                _previousTime = time;
                _pending = ControlDiscontinuity.None;
                return new ControlFrameHeader(time, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Initial);
            }

            double delta = time - _previousTime;
            ControlPlaybackDirection direction = delta > 0
                ? ControlPlaybackDirection.Forward
                : delta < 0
                    ? ControlPlaybackDirection.Reverse
                    : ControlPlaybackDirection.Stationary;

            ControlDiscontinuity reason = _pending;
            _pending = ControlDiscontinuity.None;
            double tolerance = Math.Max(Math.Abs(frameDeltaTime) * 4, MinimumJumpTolerance);
            if (reason == ControlDiscontinuity.None && Math.Abs(delta) > tolerance)
                reason = ControlDiscontinuity.Seek;
            if (direction != ControlPlaybackDirection.Stationary)
            {
                if (reason == ControlDiscontinuity.None
                    && _hasMovingDirection
                    && direction != _lastMovingDirection)
                {
                    reason = ControlDiscontinuity.DirectionChange;
                }
                _lastMovingDirection = direction;
                _hasMovingDirection = true;
            }

            _previousTime = time;
            return new ControlFrameHeader(time, delta, direction, reason);
        }
    }
}
