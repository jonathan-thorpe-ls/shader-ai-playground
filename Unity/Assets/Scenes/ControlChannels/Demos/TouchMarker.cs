using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Places its object at a touch stream's <c>position</c> (Control Channels Phase 3, scenes 1,
    /// 2, 3 and 6). <c>position</c> is in the frame of the touch source (its position and rotation,
    /// without its scale), so the handler finds the source by the endpoint identifier in the
    /// <c>source</c> field, through the endpoint registry. The object is lifted along the frame's
    /// up axis by <c>distance</c> × <see cref="heightPerMetre"/>, with an optional stem from the
    /// touch point up to it.
    /// </summary>
    public sealed class TouchMarker : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private string positionField = "position";
        [SerializeField] private string heightField = "distance";
        [SerializeField] private float heightPerMetre = 1f;
        [SerializeField] private float lift = 0.02f;
        [Tooltip("A cylinder (height 2) drawn from the touch point up to the object. Optional.")]
        [SerializeField] private Transform stem;
        [SerializeField] private float stemWidth = 0.01f;

        private ChannelFieldHandle _source, _position, _height;

        /// <summary>The touch point in world space, last placed.</summary>
        public Vector3 TouchPoint { get; private set; }

        public void Configure(string position, string height, float perMetre, float raise, Transform stemObject = null, float width = 0.01f)
        {
            positionField = position;
            heightField = height;
            heightPerMetre = perMetre;
            lift = raise;
            stem = stemObject;
            stemWidth = width;
        }

        /// <summary>A point of a source's frame in world space: the frame is the source's position and rotation, no scale.</summary>
        public static Vector3 World(Transform frame, Vector3 local) => frame.position + frame.rotation * local;

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _source = schema.TryGetHandle(ChannelSchemas.TouchFields.Source, out ChannelFieldHandle source) ? source : default;
            _position = schema.TryGetHandle(positionField, out ChannelFieldHandle position) ? position : default;
            _height = !string.IsNullOrEmpty(heightField) && schema.TryGetHandle(heightField, out ChannelFieldHandle height) ? height : default;
            Place(stream);
        }

        public void OnStreamUpdate(in StreamView stream)
        {
            if (stream.IsLive)
                Place(stream);
        }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree() { }

        private void Place(in StreamView stream)
        {
            if (!InteractionEndpoints.TryGet(stream.GetId(_source), out InteractionEndpoint endpoint)) return;
            Transform frame = endpoint.transform;
            TouchPoint = World(frame, stream.GetVector3(_position));
            float height = lift + (_height.IsValid ? stream.GetFloat(_height) * heightPerMetre : 0f);
            Vector3 up = frame.up;
            transform.SetPositionAndRotation(TouchPoint + up * height, frame.rotation);
            if (stem == null) return;
            stem.position = TouchPoint + up * (height * 0.5f);
            stem.rotation = frame.rotation;
            stem.localScale = new Vector3(stemWidth, Mathf.Max(0.0001f, height * 0.5f), stemWidth);
        }
    }
}
