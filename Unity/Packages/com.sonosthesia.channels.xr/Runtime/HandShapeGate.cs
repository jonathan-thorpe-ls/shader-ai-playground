using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Channels.XR
{
    /// <summary>
    /// Allows a stream only while the actor's hand values are within ranges (plan §5.5): a pad
    /// that needs a pinch (pinch at least 0.7, the default), or an open hand (grip at most 0.3).
    /// The one 1.x gate that needed XR. It reads the candidate's <c>pinch</c>, <c>curl</c> and
    /// <c>grip</c>, which are 0 for an actor that is not a hand, so a non-hand actor passes only
    /// ranges that hold 0. Put it on a touch source's object, or on a hand actor's endpoint.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Channels/XR/Hand Shape Gate")]
    public sealed class HandShapeGate : InteractionGate
    {
        [SerializeField] private Vector2 pinch = new(0.7f, 1f);
        [SerializeField] private Vector2 curl = new(0f, 1f);
        [SerializeField] private Vector2 grip = new(0f, 1f);

        public Vector2 PinchRange => pinch;
        public Vector2 CurlRange => curl;
        public Vector2 GripRange => grip;

        /// <summary>For builders and tests: each range is (minimum, maximum).</summary>
        public void Configure(Vector2 pinchRange, Vector2 curlRange, Vector2 gripRange, bool isContinuous)
        {
            pinch = pinchRange;
            curl = curlRange;
            grip = gripRange;
            Continuous = isContinuous;
        }

        public override bool Allows(in InteractionCandidate candidate) =>
            Within(candidate.Pinch, pinch) && Within(candidate.Curl, curl) && Within(candidate.Grip, grip);

        private static bool Within(float value, Vector2 range) => value >= range.x && value <= range.y;
    }
}
