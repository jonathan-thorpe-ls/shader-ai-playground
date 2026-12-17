using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// A source of the <c>collision</c> schema (Design §10.4, plan §5.8): one stream per other
    /// collider touching this body, keyed by that collider (the object itself), never by the <see cref="Collision"/>
    /// object, which Unity reuses (1.x defect 9). It begins at the first contact (the fixed fields
    /// <c>point</c>, <c>normal</c>, <c>impulse</c> and <c>speed</c> are read then), follows
    /// <c>relativeVelocity</c> and <c>force</c> while the contact lasts, and ends when the bodies
    /// part (<see cref="StreamEndReason.Released"/>), after <see cref="MaximumLength"/> seconds
    /// (<see cref="StreamEndReason.TimedOut"/>, with no new stream until they part), or when either
    /// object is disabled (<see cref="StreamEndReason.SourceLost"/>). Commands are issued in the
    /// physics step, so they carry its fixed time (Design §6). <c>source</c> names this component
    /// and <c>actor</c> the other collider, as the identifiers of their <see cref="InteractionEndpoint"/>s
    /// (on them or above them), or 0 where there is none (Phase 3 §5.2).
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Collision Channel Source")]
    public sealed class CollisionChannelSource : MonoBehaviour
    {
        private struct Contact
        {
            public Collider Other;
            public StreamId Id;
            public double Begin;
            /// <summary>No stream for this contact until the bodies part: too weak, refused, stolen or timed out.</summary>
            public bool Done;
        }

        [Tooltip("The channel the collisions are written to; its schema should be 'collision' or extend it.")]
        [SerializeField] private string channelName = "collision";

        [Tooltip("A first contact whose impulse (N s) is below this begins no stream.")]
        [Min(0)] [SerializeField] private float minimumImpulse;

        [Tooltip("Seconds after which a contact that lasts ends its stream (TimedOut); 0 for no limit.")]
        [Min(0)] [SerializeField] private float maximumLength = 2f;

        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ChannelFieldHandle _source, _actor, _point, _normal, _impulse, _speed, _relativeVelocity, _force;
        private Contact[] _contacts = new Contact[8];
        private int _contactCount;

        public string ChannelName => channelName;
        public float MinimumImpulse => minimumImpulse;
        public float MaximumLength => maximumLength;
        public ControlChannel Channel => _binding.Channel;
        /// <summary>Colliders touching now, with or without a stream.</summary>
        public int ContactCount => _contactCount;
        public string Problem => _binding.Problem;
        /// <summary>Streams begun since the source was enabled: the contacts that passed the minimum impulse.</summary>
        public int StreamsBegun { get; private set; }

        /// <summary>For builders and tests.</summary>
        public void Configure(string channel, float minimum = 0f, float maximum = 2f)
        {
            EndAll(StreamEndReason.Released);
            channelName = channel;
            minimumImpulse = minimum;
            maximumLength = maximum;
            _binding.Clear();
        }

        /// <summary>The stream of the contact with a collider, or none.</summary>
        public StreamId StreamOf(Collider other)
        {
            int index = IndexOf(other);
            return index >= 0 ? _contacts[index].Id : StreamId.None;
        }

        /// <summary>
        /// Ends the streams whose other collider is gone or disabled, and those past the maximum
        /// length (a body at rest gets no <c>OnCollisionStay</c>). Called from <c>FixedUpdate</c>;
        /// a test that simulates physics itself calls it after each step.
        /// </summary>
        public void Tick()
        {
            if (!isActiveAndEnabled)
                return;
            Bind();
            ControlChannel channel = _binding.Channel;
            double now = channel?.Now ?? 0.0;
            for (int i = 0; i < _contactCount;)
            {
                ref Contact contact = ref _contacts[i];
                if (contact.Other == null || !contact.Other.enabled || !contact.Other.gameObject.activeInHierarchy)
                {
                    if (contact.Id != StreamId.None)
                        _writer.End(contact.Id, StreamEndReason.SourceLost);
                    _contacts[i] = _contacts[--_contactCount];
                    continue;
                }
                CheckLength(ref contact, now);
                i++;
            }
        }

        private void CheckLength(ref Contact contact, double now)
        {
            if (contact.Id == StreamId.None)
                return;
            if (!_writer.IsLive(contact.Id))
            {
                contact.Id = StreamId.None;
                contact.Done = true;
                return;
            }
            if (maximumLength > 0f && now - contact.Begin >= maximumLength)
            {
                // At the exact time the length ran out, not at the step that noticed it.
                _writer.End(contact.Id, StreamEndReason.TimedOut, System.Math.Min(0.0, contact.Begin + maximumLength - now));
                contact.Id = StreamId.None;
                contact.Done = true;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isActiveAndEnabled) return;
            Bind();
            Collider other = collision.collider;
            if (other == null) return;
            if (IndexOf(other) >= 0) return; // already touching through another of this body's colliders

            if (_contactCount == _contacts.Length)
                System.Array.Resize(ref _contacts, _contacts.Length * 2);
            ref Contact contact = ref _contacts[_contactCount++];
            contact = new Contact { Other = other, Id = StreamId.None };

            ControlChannel channel = _binding.Channel;
            float impulse = collision.impulse.magnitude;
            if (channel == null || impulse < minimumImpulse)
            {
                contact.Done = true;
                return;
            }

            contact.Begin = channel.Now;
            StreamId id = _writer.Begin();
            StreamsBegun++;
            contact.Id = id;
            ContactPoint first = collision.contactCount > 0 ? collision.GetContact(0) : default;
            Vector3 relative = collision.relativeVelocity;
            _writer.SetId(id, _source, InteractionEndpoint.IdOf(this));
            _writer.SetId(id, _actor, InteractionEndpoint.IdOf(other));
            _writer.Set(id, _point, collision.contactCount > 0 ? first.point : other.ClosestPoint(transform.position));
            _writer.Set(id, _normal, first.normal);
            _writer.Set(id, _impulse, impulse);
            _writer.Set(id, _speed, relative.magnitude);
            _writer.Set(id, _relativeVelocity, relative);
            _writer.Set(id, _force, Force(impulse));
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!isActiveAndEnabled) return;
            int index = IndexOf(collision.collider);
            if (index < 0) return;
            ref Contact contact = ref _contacts[index];
            if (contact.Id == StreamId.None) return;
            ControlChannel channel = _binding.Channel;
            CheckLength(ref contact, channel?.Now ?? 0.0);
            if (contact.Id == StreamId.None) return;
            _writer.Set(contact.Id, _relativeVelocity, collision.relativeVelocity);
            _writer.Set(contact.Id, _force, Force(collision.impulse.magnitude));
        }

        private void OnCollisionExit(Collision collision)
        {
            int index = IndexOf(collision.collider);
            if (index < 0) return;
            Collider other = _contacts[index].Other;
            bool lost = other == null || !other.enabled || !other.gameObject.activeInHierarchy;
            if (_contacts[index].Id != StreamId.None)
                _writer.End(_contacts[index].Id, lost ? StreamEndReason.SourceLost : StreamEndReason.Released);
            _contacts[index] = _contacts[--_contactCount];
        }

        private static float Force(float impulse) => Time.fixedDeltaTime > 0f ? impulse / Time.fixedDeltaTime : 0f;

        /// <summary>The contact with a collider, compared as an object: never through the reused <see cref="Collision"/>.</summary>
        private int IndexOf(Collider other)
        {
            if (ReferenceEquals(other, null)) return -1;
            for (int i = 0; i < _contactCount; i++)
                if (ReferenceEquals(_contacts[i].Other, other))
                    return i;
            return -1;
        }

        private void Bind()
        {
            if (!_binding.Refresh(this, channelName))
                return;
            EndAll(StreamEndReason.SourceLost);
            ControlChannel channel = _binding.Channel;
            _writer = channel != null ? channel.CreateWriter(this) : default;
            ChannelSchema schema = channel?.Schema;
            _source = Handle(schema, ChannelSchemas.CollisionFields.Source, ChannelFieldType.Id);
            _actor = Handle(schema, ChannelSchemas.CollisionFields.Actor, ChannelFieldType.Id);
            _point = Handle(schema, ChannelSchemas.CollisionFields.Point, ChannelFieldType.Vector3);
            _normal = Handle(schema, ChannelSchemas.CollisionFields.Normal, ChannelFieldType.Vector3);
            _impulse = Handle(schema, ChannelSchemas.CollisionFields.Impulse, ChannelFieldType.Float);
            _speed = Handle(schema, ChannelSchemas.CollisionFields.Speed, ChannelFieldType.Float);
            _relativeVelocity = Handle(schema, ChannelSchemas.CollisionFields.RelativeVelocity, ChannelFieldType.Vector3);
            _force = Handle(schema, ChannelSchemas.CollisionFields.Force, ChannelFieldType.Float);
        }

        private static ChannelFieldHandle Handle(ChannelSchema schema, string field, ChannelFieldType type) =>
            schema != null && schema.TryGetHandle(field, type, out ChannelFieldHandle handle) ? handle : default;

        private void EndAll(StreamEndReason reason)
        {
            _writer.EndAll(reason);
            // Contacts stay known (with no stream) until the bodies part, so a contact does not begin again mid-way.
            for (int i = 0; i < _contactCount; i++)
            {
                _contacts[i].Id = StreamId.None;
                _contacts[i].Done = true;
            }
        }

        private void OnEnable()
        {
            StreamsBegun = 0;
            Bind();
        }

        private void OnDisable()
        {
            _writer.EndAll(StreamEndReason.SourceLost);
            _contactCount = 0;
            _binding.Clear();
            _writer = default;
        }

        private void FixedUpdate() => Tick();
    }
}
