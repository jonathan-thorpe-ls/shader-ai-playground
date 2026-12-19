using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Draws a collision stream's contact (Control Channels Phase 6, scene <c>1 Strike Detail</c>):
    /// at <c>point</c>, a line along the normal (out of the surface, so against Unity's
    /// <c>normal</c>) as long as <c>approachSpeed</c>, and a line along <c>tangent</c> as long as
    /// <c>grazeSpeed</c>. Both fade over <see cref="fade"/> seconds once the stream has ended.
    /// </summary>
    public sealed class ContactArrows : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private LineRenderer normalLine;
        [SerializeField] private LineRenderer tangentLine;
        [Tooltip("Metres of line per metre per second.")]
        [SerializeField] private float lengthPerSpeed = 0.08f;
        [SerializeField] private float fade = 1.5f;

        private ChannelFieldHandle _point, _normal, _tangent, _approach, _graze;
        private Color _normalColor, _tangentColor;

        public LineRenderer NormalLine => normalLine;
        public LineRenderer TangentLine => tangentLine;

        public void Configure(LineRenderer normal, LineRenderer tangent, float metresPerSpeed, float fadeSeconds)
        {
            normalLine = normal;
            tangentLine = tangent;
            lengthPerSpeed = metresPerSpeed;
            fade = fadeSeconds;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            ChannelSchema schema = stream.Channel.Schema;
            _point = schema.GetHandle(ChannelSchemas.CollisionFields.Point);
            _normal = schema.GetHandle(ChannelSchemas.CollisionFields.Normal);
            _tangent = schema.GetHandle(ChannelSchemas.CollisionFields.Tangent);
            _approach = schema.GetHandle(ChannelSchemas.CollisionFields.ApproachSpeed);
            _graze = schema.GetHandle(ChannelSchemas.CollisionFields.GrazeSpeed);
            if (normalLine != null) _normalColor = normalLine.startColor;
            if (tangentLine != null) _tangentColor = tangentLine.startColor;
            Vector3 point = stream.GetVector3(_point);
            Draw(normalLine, point, -stream.GetVector3(_normal) * (lengthPerSpeed * stream.GetFloat(_approach)));
            Draw(tangentLine, point, stream.GetVector3(_tangent) * (lengthPerSpeed * stream.GetFloat(_graze)));
            Fade(1f);
        }

        public void OnStreamUpdate(in StreamView stream)
        {
            Fade(stream.IsReleased ? Mathf.Clamp01(1f - stream.GetBuiltIn(StreamBuiltIn.Release) / Mathf.Max(fade, 1e-3f)) : 1f);
        }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree()
        {
            if (normalLine != null) normalLine.enabled = false;
            if (tangentLine != null) tangentLine.enabled = false;
        }

        private static void Draw(LineRenderer line, Vector3 from, Vector3 along)
        {
            if (line == null) return;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, from + along);
            line.enabled = true;
        }

        private void Fade(float alpha)
        {
            if (normalLine != null) normalLine.startColor = normalLine.endColor = new Color(_normalColor.r, _normalColor.g, _normalColor.b, _normalColor.a * alpha);
            if (tangentLine != null) tangentLine.startColor = tangentLine.endColor = new Color(_tangentColor.r, _tangentColor.g, _tangentColor.b, _tangentColor.a * alpha);
        }
    }
}
