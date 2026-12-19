using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// The pitch of an object that can be hit (Design §6, D8): a note number, fractions allowed.
    /// A gesture map reads the stream's <c>source</c> at the begin, finds that endpoint, and takes
    /// the nearest enabled <see cref="GesturePitch"/> on its object or above. Where it hits does
    /// not change the pitch.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Instrument/Gesture Pitch")]
    public sealed class GesturePitch : MonoBehaviour
    {
        [Tooltip("The note number of the object, fractions allowed (60 is middle C).")]
        [Range(0f, 127f)] [SerializeField] private float pitch = GestureSchema.DefaultPitch;

        public float Pitch => pitch;

        /// <summary>For builders and tests.</summary>
        public void Configure(float notePitch) => pitch = Mathf.Clamp(notePitch, 0f, 127f);

        /// <summary>The nearest enabled pitch on a component's object or above it, or null.</summary>
        public static GesturePitch Of(Component component)
        {
            if (component == null) return null;
            for (Transform t = component.transform; t != null; t = t.parent)
                if (t.TryGetComponent(out GesturePitch found) && found.isActiveAndEnabled)
                    return found;
            return null;
        }

        /// <summary>The pitch of the object an endpoint identifier names; false when it has none.</summary>
        public static bool TryFind(int endpointId, out float notePitch)
        {
            notePitch = GestureSchema.DefaultPitch;
            if (endpointId <= 0 || !InteractionEndpoints.TryGet(endpointId, out InteractionEndpoint endpoint)) return false;
            GesturePitch found = Of(endpoint);
            if (found == null) return false;
            notePitch = found.pitch;
            return true;
        }
    }
}
