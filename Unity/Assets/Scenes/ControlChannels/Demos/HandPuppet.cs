using Sonosthesia.Channels.XR;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Plays a scripted hand for scene <c>6 Hands</c> (Control Channels Phase 3) when no headset
    /// is present: the wrist follows a transform (moved by a <see cref="TouchMover"/>), and the
    /// pinch closes for part of each cycle. Everything is a function of the time, so a test can
    /// pose the hand with <see cref="Pose"/>.
    /// </summary>
    public sealed class HandPuppet : MonoBehaviour
    {
        [SerializeField] private ScriptedHandProvider provider;
        [SerializeField] private HandSide side;
        [SerializeField] private Transform wrist;
        [Tooltip("Seconds per pinch cycle.")]
        [SerializeField] private float period = 2.4f;
        [Tooltip("The part of the cycle with the pinch closed (0 to 1).")]
        [SerializeField] private float closed = 0.4f;
        [Tooltip("Where in the cycle the pinch closes (0 to 1).")]
        [SerializeField] private float offset;
        [SerializeField] private float curl = 0.15f;

        public HandSide Side => side;
        public TouchMover Mover => wrist != null ? wrist.GetComponent<TouchMover>() : null;

        public void Configure(ScriptedHandProvider hands, HandSide handSide, Transform wristObject, float cycle, float closedPart, float cycleOffset)
        {
            provider = hands;
            side = handSide;
            wrist = wristObject;
            period = cycle;
            closed = closedPart;
            offset = cycleOffset;
        }

        /// <summary>The pinch at <paramref name="time"/>: 1 for the closed part of the cycle, 0 otherwise.</summary>
        public float PinchAt(double time)
        {
            if (period <= 0f) return 0f;
            double cycle = (time / period + offset) % 1.0;
            return cycle < closed ? 1f : 0f;
        }

        /// <summary>Puts the wrist and the hand's shape where they are at <paramref name="time"/>.</summary>
        public void Pose(double time)
        {
            if (wrist != null && wrist.TryGetComponent(out TouchMover mover))
                mover.Place(time);
            if (provider == null) return;
            float pinch = PinchAt(time);
            provider.Follow(side, wrist, pinch, curl, 0f);
        }

        private void Update() => Pose(Time.timeAsDouble);
    }
}
