using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Link.Channels
{
    /// <summary>
    /// The pitch of a target (<c>Link/Specs/Channels.md</c> §2): a note number, fractions
    /// allowed, on a pad, a touch volume or a body that carries a collision source.
    /// <see cref="LinkPitchOperation"/> reads a stream's <c>source</c> at its begin, finds that
    /// endpoint, and takes the nearest enabled pitch on its object or above. Virtual Instrument has
    /// a component of the same purpose, <c>GesturePitch</c>; one should serve both in the end
    /// (Docs/Link/Backlog.md §8).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Link/Link Pitch")]
    public sealed class LinkPitch : MonoBehaviour
    {
        [Tooltip("The note number of the target, fractions allowed (60 is middle C).")]
        [Range(0f, 127f)] [SerializeField] private float pitch = 60f;

        public float Pitch => pitch;

        /// <summary>For builders and tests.</summary>
        public void Configure(float notePitch) => pitch = Mathf.Clamp(notePitch, 0f, 127f);

        /// <summary>The nearest enabled pitch on a component's object or above it, or null.</summary>
        public static LinkPitch Of(Component component)
        {
            if (component == null) return null;
            for (Transform t = component.transform; t != null; t = t.parent)
                if (t.TryGetComponent(out LinkPitch found) && found.isActiveAndEnabled)
                    return found;
            return null;
        }

        /// <summary>The pitch of the target an endpoint identifier names; false when it has none.</summary>
        public static bool TryFind(int endpointId, out float notePitch)
        {
            notePitch = 0f;
            if (endpointId <= 0 || !InteractionEndpoints.TryGet(endpointId, out InteractionEndpoint endpoint)) return false;
            LinkPitch found = Of(endpoint);
            if (found == null) return false;
            notePitch = found.pitch;
            return true;
        }
    }
}
