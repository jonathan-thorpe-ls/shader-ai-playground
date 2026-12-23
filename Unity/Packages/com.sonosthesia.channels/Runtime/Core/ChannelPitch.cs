using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The range of a <c>pitch</c> field (<see cref="ChannelSchemas.PitchedFields"/>): a note
    /// number, fractions allowed, 60 being middle C. Every package that writes one reads these.
    /// </summary>
    public static class ChannelPitch
    {
        /// <summary>The pitch of a target that has none, unless a source says otherwise: middle C.</summary>
        public const float Default = 60f;
        public const float Minimum = 0f;
        public const float Maximum = 127f;

        /// <summary>A note number held to the range a pitch may take.</summary>
        public static float Clamp(float pitch) => Mathf.Clamp(pitch, Minimum, Maximum);
    }
}
