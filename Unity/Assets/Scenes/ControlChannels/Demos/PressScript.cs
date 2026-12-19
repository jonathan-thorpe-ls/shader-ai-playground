using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Moves a touch actor through one gesture on a pad, again and again (Control Channels Phase
    /// 6, scene <c>2 Touch Detail</c>): it comes down at a slant into the pad to a set depth,
    /// holds, slides along the pad's x axis, turns half a turn about the pad's up axis, holds,
    /// lifts straight up, and goes back over the top. Each segment moves at a constant speed, so
    /// a test knows every answer. The place is a function of the time only (<see cref="Place"/>);
    /// in Play Mode it follows the physics clock. Positions are in the frame of
    /// <see cref="pad"/>, its scale left out.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PressScript : MonoBehaviour
    {
        [SerializeField] private Transform pad;
        [Tooltip("The height of the pad's top above its centre.")]
        [SerializeField] private float top = 0.05f;
        [Tooltip("The actor's half height: its centre is this far above its lowest point.")]
        [SerializeField] private float halfHeight = 0.03f;
        [SerializeField] private float lane;
        [SerializeField] private float depth = 0.02f;
        [SerializeField] private float startX = -0.6f;
        [SerializeField] private float pressX = -0.45f;
        [SerializeField] private float slide = 0.3f;
        [SerializeField] private float turn = 180f;
        [SerializeField] private float above = 0.25f;

        // The times of the segments, in seconds within the period of 4 s.
        public const float Period = 4f;
        public const float DescendStart = 0.5f, DescendEnd = 1f, SlideStart = 1.3f, SlideEnd = 1.9f;
        public const float TurnStart = 1.9f, TurnEnd = 2.4f, LiftStart = 2.6f, LiftEnd = 3f;

        public float Depth => depth;
        public float Slide => slide;
        public float Turn => turn;

        public void Configure(Transform frame, float padTop, float actorHalfHeight, float laneZ, float pressDepth = 0.02f)
        {
            pad = frame;
            top = padTop;
            halfHeight = actorHalfHeight;
            lane = laneZ;
            depth = pressDepth;
        }

        private float PressedY => top + halfHeight - depth;

        /// <summary>The place and turn at a time within the period, in the pad's frame.</summary>
        public (Vector3 Position, float Angle) LocalAt(double time)
        {
            float t = (float)(time % Period);
            if (t < 0f) t += Period;
            Vector3 start = new(startX, above, lane);
            Vector3 pressed = new(pressX, PressedY, lane);
            Vector3 slid = pressed + new Vector3(slide, 0f, 0f);
            Vector3 lifted = new(slid.x, above, lane);
            if (t < DescendStart) return (start, 0f);
            if (t < DescendEnd) return (Vector3.Lerp(start, pressed, (t - DescendStart) / (DescendEnd - DescendStart)), 0f);
            if (t < SlideStart) return (pressed, 0f);
            if (t < SlideEnd) return (Vector3.Lerp(pressed, slid, (t - SlideStart) / (SlideEnd - SlideStart)), 0f);
            if (t < TurnEnd) return (slid, turn * (t - TurnStart) / (TurnEnd - TurnStart));
            if (t < LiftStart) return (slid, turn);
            if (t < LiftEnd) return (Vector3.Lerp(slid, lifted, (t - LiftStart) / (LiftEnd - LiftStart)), turn);
            float back = (t - LiftEnd) / (Period - LiftEnd);
            return (Vector3.Lerp(lifted, start, back), Mathf.Lerp(turn, 0f, back));
        }

        /// <summary>The slant of the descent above the pad, in degrees: what the stream's incidence is the sine of.</summary>
        public float EntryElevation
        {
            get
            {
                Vector3 drop = new Vector3(pressX, PressedY, lane) - new Vector3(startX, above, lane);
                return Mathf.Atan2(-drop.y, Mathf.Abs(drop.x)) * Mathf.Rad2Deg;
            }
        }

        /// <summary>The speed of the descent and of the lift, m/s.</summary>
        public float DescentSpeed => (new Vector3(pressX, PressedY, lane) - new Vector3(startX, above, lane)).magnitude / (DescendEnd - DescendStart);
        public float LiftSpeed => (above - PressedY) / (LiftEnd - LiftStart);

        /// <summary>Puts the actor where it is at <paramref name="time"/>.</summary>
        public void Place(double time)
        {
            (Vector3 local, float angle) = LocalAt(time);
            Quaternion frame = pad != null ? pad.rotation : Quaternion.identity;
            Vector3 origin = pad != null ? pad.position : Vector3.zero;
            transform.SetPositionAndRotation(origin + frame * local, frame * Quaternion.AngleAxis(angle, Vector3.up));
        }

        private double _start = double.NaN;

        // Before the touch sources sample their actors in the same physics step. The cycle starts
        // at the first step after the script is enabled.
        private void FixedUpdate()
        {
            double now = Time.fixedTimeAsDouble;
            if (double.IsNaN(_start)) _start = now;
            Place(now - _start);
        }

        private void OnEnable() => _start = double.NaN;
    }
}
