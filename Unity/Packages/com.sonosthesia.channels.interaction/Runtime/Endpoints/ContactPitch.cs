using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// The pitch of a target (Control Channels Phase 7, D2): a note number, fractions allowed,
    /// from 0 to 127 (60 is middle C), on a pad, a touch volume or a body that carries a
    /// collision source. It holds no note name, scale or tuning: whoever lays out an instrument
    /// works those out and writes the number here.
    /// <para>
    /// A pointer, collision or touch source on a channel of a pitched schema
    /// (<c>pitchedPointer</c>, <c>pitchedCollision</c>, <c>pitchedTouch</c>) writes it in the
    /// fixed field <c>pitch</c> at the begin of each stream, from the nearest enabled pitch on
    /// the source's object or above it, read at each begin (D3), so that a pitch changed while a
    /// scene runs is heard at the next contact. A target with none takes the source's default
    /// pitch (D4). A consumer of a plain schema finds the same pitch from a stream's
    /// <c>source</c> with <see cref="TryFind"/> (D6).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Channels/Contact Pitch")]
    [ExecuteAlways]
    public sealed class ContactPitch : MonoBehaviour
    {
        /// <summary>The pitch of a target that has none, unless a source says otherwise: middle C.</summary>
        public const float DefaultPitch = ChannelPitch.Default;
        public const float MinimumPitch = ChannelPitch.Minimum;
        public const float MaximumPitch = ChannelPitch.Maximum;

        [Tooltip("The note number of the target, fractions allowed (60 is middle C).")]
        [Range(MinimumPitch, MaximumPitch)] [SerializeField] private float pitch = DefaultPitch;

        public float Pitch => pitch;

        /// <summary>For builders and tests; clamped to 0 to 127.</summary>
        public void Configure(float notePitch) => pitch = Clamp(notePitch);

        /// <summary>A note number held to the range a pitch may take.</summary>
        public static float Clamp(float notePitch) => ChannelPitch.Clamp(notePitch);

        private void OnValidate() => pitch = Clamp(pitch);

        /// <summary>The nearest enabled pitch on a component's object or above it, or null. A disabled one is passed over.</summary>
        public static ContactPitch Of(Component component)
        {
            if (component == null) return null;
            for (Transform t = component.transform; t != null; t = t.parent)
                if (t.TryGetComponent(out ContactPitch found) && found.isActiveAndEnabled)
                    return found;
            return null;
        }

        /// <summary>The pitch of a component's object, as <see cref="Of"/> finds it; false when it has none.</summary>
        public static bool TryRead(Component component, out float notePitch)
        {
            ContactPitch found = Of(component);
            notePitch = found != null ? found.pitch : 0f;
            return found != null;
        }

        /// <summary>
        /// The pitch of the target an endpoint identifier names (a stream's <c>source</c>): the
        /// nearest enabled pitch on the endpoint's object or above it; false when the identifier
        /// names no enabled endpoint, or the endpoint has no pitch (D6).
        /// </summary>
        public static bool TryFind(int endpointId, out float notePitch)
        {
            notePitch = 0f;
            return endpointId > 0 && InteractionEndpoints.TryGet(endpointId, out InteractionEndpoint endpoint) &&
                   TryRead(endpoint, out notePitch);
        }
    }
}
