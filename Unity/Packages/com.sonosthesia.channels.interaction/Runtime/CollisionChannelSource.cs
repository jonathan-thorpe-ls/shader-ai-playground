using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// A source of the <c>collision</c> schema (Design §10.4, Phase 1 §5.8, Phase 6 §5.2): one
    /// stream per other collider touching this body, keyed by that collider (the object itself),
    /// never by the <see cref="Collision"/> object, which Unity reuses (1.x defect 9).
    /// <para>
    /// It begins at the first contact, whose fixed fields are read then: <c>point</c> and
    /// <c>normal</c> of the first contact point, the <c>impulse</c> and the <c>speed</c>, and
    /// since Phase 6 how the bodies met, from the velocities before the solver acted and from
    /// every contact point weighted by its impulse: <c>incidence</c>, <c>approachSpeed</c>,
    /// <c>grazeSpeed</c>, <c>tangent</c>, the pair's effective <c>mass</c> and <c>momentum</c>, and
    /// both bodies' <see cref="ContactProfile"/>. While the contact lasts it follows
    /// <c>relativeVelocity</c> and <c>force</c>, and the number of <c>contacts</c>, the speed
    /// and the distance the bodies slide across the normal at the contact, and the rate and the
    /// angle of their turn about it. When they part, <c>partSpeed</c> is the speed at which they
    /// separate along the last normal.
    /// </para>
    /// <para>
    /// It ends when the bodies part and stay apart (<see cref="StreamEndReason.Released"/>, at the
    /// time they parted), after <see cref="MaximumLength"/> seconds
    /// (<see cref="StreamEndReason.TimedOut"/>, with no new stream until they part), or when
    /// either object is disabled (<see cref="StreamEndReason.SourceLost"/>). Bodies that part
    /// and touch again within <see cref="HoldTime"/>, without moving more than
    /// <see cref="HoldDistance"/> apart along the normal beyond the colliders' contact offsets,
    /// keep their stream (Phase 6, D9): a ball at rest, rolling or rattling is one stream.
    /// Either limit passed ends the stream, stamped at the time the bodies parted. Commands are issued in the physics step, so they carry its fixed time (Design §6).
    /// <c>source</c> names this component and <c>actor</c> the other collider, as the identifiers
    /// of their <see cref="InteractionEndpoint"/>s (on them or above them), or 0 where there is
    /// none (Phase 3 §5.2). On a channel whose schema has a float <c>pitch</c>
    /// (<c>pitchedCollision</c>, Phase 7), each stream begins with the pitch of this body: the
    /// nearest enabled <see cref="ContactPitch"/> on this object or above it, read at the begin,
    /// or <see cref="DefaultPitch"/>.
    /// </para>
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Channels/Collision Channel Source")]
    public sealed class CollisionChannelSource : MonoBehaviour
    {
        /// <summary>The default of <see cref="HoldTime"/>, in seconds (Phase 6 M4).</summary>
        public const float DefaultHoldTime = 0.1f;
        /// <summary>The default of <see cref="HoldDistance"/>, in metres (Phase 6 M4).</summary>
        public const float DefaultHoldDistance = 0.005f;

        private const float Tiny = 1e-6f;

        private struct Contact
        {
            public Collider Other;
            /// <summary>This body's collider that touched it, and the two rigidbodies (null for a static collider).</summary>
            public Collider Self;
            public Rigidbody SelfBody;
            public Rigidbody OtherBody;
            public StreamId Id;
            public double Begin;
            /// <summary>No stream for this contact until the bodies part: too weak, refused, stolen or timed out.</summary>
            public bool Done;
            /// <summary>The time slide and twist were last summed to.</summary>
            public double Last;
            /// <summary>The contact points' centre and normal, weighted by impulse; the normal from this body towards the other.</summary>
            public Vector3 Point;
            public Vector3 Normal;
            public float Slide;
            public float Twist;
            /// <summary>The bodies parted; the contact is held until they touch again or the hold runs out.</summary>
            public bool Parted;
            public double PartTime;
            public float PartSpeed;
            /// <summary>How far apart the bodies were along the normal when they last touched.</summary>
            public float TouchGap;
            /// <summary>The distance at which physics keeps two surfaces in contact: the sum of their contact offsets.</summary>
            public float ContactDistance;
        }

        [Tooltip("The channel the collisions are written to; its schema should be 'collision' or extend it.")]
        [SerializeField] private string channelName = "collision";

        [Tooltip("A first contact whose impulse (N s) is below this begins no stream.")]
        [Min(0)] [SerializeField] private float minimumImpulse;

        [Tooltip("Seconds after which a contact that lasts ends its stream (TimedOut); 0 for no limit.")]
        [Min(0)] [SerializeField] private float maximumLength = 2f;

        [Tooltip("Seconds that bodies which parted may take to touch again and keep their stream (a ball at rest, " +
                 "rolling or rattling); 0 ends the stream as soon as they part.")]
        [Min(0)] [SerializeField] private float holdTime = DefaultHoldTime;

        [Tooltip("Metres the bodies may move apart along the normal while held, beyond the distance at which physics " +
                 "ends a contact (the sum of the colliders' contact offsets); further, the stream ends at once.")]
        [Min(0)] [SerializeField] private float holdDistance = DefaultHoldDistance;

        [Tooltip("On a pitched channel: the pitch written for a body with no Contact Pitch on it or above it (60 is middle C).")]
        [Range(ContactPitch.MinimumPitch, ContactPitch.MaximumPitch)] [SerializeField] private float defaultPitch = ContactPitch.DefaultPitch;

        private static readonly ContactPoint[] s_points = new ContactPoint[32];

        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ChannelFieldHandle _source, _actor, _point, _normal, _impulse, _speed, _relativeVelocity, _force;
        private ChannelFieldHandle _incidence, _approachSpeed, _grazeSpeed, _tangent, _mass, _momentum;
        private ChannelFieldHandle _sourceSharpness, _sourceHardness, _actorSharpness, _actorHardness;
        private ChannelFieldHandle _contactsField, _slideSpeed, _slide, _twistRate, _twist, _partSpeed;
        private ChannelFieldHandle _pitch;
        /// <summary>The channel's schema has at least one field of Phase 6: worth reading the contact points for.</summary>
        private bool _detail;
        private Contact[] _contacts = new Contact[8];
        private int _contactCount;

        public string ChannelName => channelName;
        public float MinimumImpulse => minimumImpulse;
        public float MaximumLength => maximumLength;
        public float HoldTime => holdTime;
        public float HoldDistance => holdDistance;
        public ControlChannel Channel => _binding.Channel;
        /// <summary>Colliders touching now, or parted and held, with or without a stream.</summary>
        public int ContactCount => _contactCount;
        public string Problem => _binding.Problem;
        /// <summary>Streams begun since the source was enabled: the contacts that passed the minimum impulse.</summary>
        public int StreamsBegun { get; private set; }
        /// <summary>Contacts that parted and touched again within the hold, since the source was enabled.</summary>
        public int Rejoined { get; private set; }

        /// <summary>On a pitched channel, the pitch of a stream whose body has no <see cref="ContactPitch"/>; clamped to 0 to 127.</summary>
        public float DefaultPitch
        {
            get => defaultPitch;
            set => defaultPitch = ContactPitch.Clamp(value);
        }

        /// <summary>Streams begun on a pitched channel with <see cref="DefaultPitch"/>, since the source was enabled.</summary>
        public int Defaulted { get; private set; }

        /// <summary>For builders and tests.</summary>
        public void Configure(string channel, float minimum = 0f, float maximum = 2f,
            float hold = DefaultHoldTime, float holdGap = DefaultHoldDistance)
        {
            EndAll(StreamEndReason.Released);
            channelName = channel;
            minimumImpulse = minimum;
            maximumLength = maximum;
            holdTime = Mathf.Max(0f, hold);
            holdDistance = Mathf.Max(0f, holdGap);
            _binding.Clear();
        }

        /// <summary>The stream of the contact with a collider, or none.</summary>
        public StreamId StreamOf(Collider other)
        {
            int index = IndexOf(other);
            return index >= 0 ? _contacts[index].Id : StreamId.None;
        }

        /// <summary>True when the contact with a collider parted and is held.</summary>
        public bool IsHeld(Collider other)
        {
            int index = IndexOf(other);
            return index >= 0 && _contacts[index].Parted;
        }

        /// <summary>
        /// Ends the streams whose other collider is gone or disabled, those whose bodies parted
        /// and stayed apart, and those past the maximum length (a body at rest gets no
        /// <c>OnCollisionStay</c>). Called from <c>FixedUpdate</c>; a test that simulates physics
        /// itself calls it after each step.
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
                    Remove(i);
                    continue;
                }
                if (contact.Parted && (now - contact.PartTime >= holdTime ||
                                       Gap(in contact) - contact.TouchGap >= contact.ContactDistance + holdDistance))
                {
                    EndParted(ref contact, now);
                    Remove(i);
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
            ControlChannel channel = _binding.Channel;
            double now = channel?.Now ?? 0.0;

            int known = IndexOf(other);
            if (known >= 0)
            {
                // Touching again within the hold keeps the stream (D9); otherwise already touching
                // through another of this body's colliders.
                ref Contact held = ref _contacts[known];
                if (held.Parted)
                {
                    held.Parted = false;
                    held.Last = now;
                    Measure(collision, ref held);
                    held.TouchGap = Gap(in held);
                    Rejoined++;
                }
                return;
            }

            if (_contactCount == _contacts.Length)
                System.Array.Resize(ref _contacts, _contacts.Length * 2);
            ref Contact contact = ref _contacts[_contactCount++];
            contact = new Contact { Other = other, OtherBody = other.attachedRigidbody, Id = StreamId.None, Last = now };
            int count = Measure(collision, ref contact);
            if (contact.Self == null) contact.Self = GetComponent<Collider>();
            contact.SelfBody = contact.Self != null ? contact.Self.attachedRigidbody : GetComponentInParent<Rigidbody>();
            contact.TouchGap = Gap(in contact);

            float impulse = collision.impulse.magnitude;
            if (channel == null || impulse < minimumImpulse)
            {
                contact.Done = true;
                return;
            }

            contact.Begin = now;
            StreamId id = _writer.Begin();
            StreamsBegun++;
            contact.Id = id;

            // The relative velocity at the first contact is the one before the solver acted (spike
            // S1): the other body's minus this body's.
            Vector3 relative = collision.relativeVelocity;
            Vector3 normal = contact.Normal;
            float along = Vector3.Dot(relative, normal);
            float approach = Mathf.Max(0f, -along);
            Vector3 across = relative - along * normal;
            float graze = across.magnitude;
            float speed = relative.magnitude;
            float mass = ContactProfile.PairMass(ContactProfile.MassOf(contact.Self), ContactProfile.MassOf(other));
            ContactProfile.Read(contact.Self != null ? contact.Self : this, out float sourceSharpness, out float sourceHardness);
            ContactProfile.Read(other, out float actorSharpness, out float actorHardness);

            ContactPoint first = count > 0 ? s_points[0] : default;
            _writer.SetId(id, _source, InteractionEndpoint.IdOf(this));
            _writer.SetId(id, _actor, InteractionEndpoint.IdOf(other));
            _writer.Set(id, _point, count > 0 ? first.point : other.ClosestPoint(transform.position));
            _writer.Set(id, _normal, first.normal);
            _writer.Set(id, _impulse, impulse);
            _writer.Set(id, _speed, speed);
            _writer.Set(id, _relativeVelocity, relative);
            _writer.Set(id, _force, Force(impulse));
            if (_pitch.IsValid)
            {
                // Phase 7 (D3, D4): the pitch of this body, read at each begin.
                if (!ContactPitch.TryRead(this, out float pitch))
                {
                    pitch = defaultPitch;
                    Defaulted++;
                }
                _writer.Set(id, _pitch, pitch);
            }
            if (!_detail)
                return; // a schema with the fields of Phase 1 only
            _writer.Set(id, _incidence, speed > Tiny ? approach / speed : 0f);
            _writer.Set(id, _approachSpeed, approach);
            _writer.Set(id, _grazeSpeed, graze);
            _writer.Set(id, _tangent, graze > Tiny ? across / graze : Vector3.zero);
            _writer.Set(id, _mass, mass);
            _writer.Set(id, _momentum, mass * approach);
            _writer.Set(id, _sourceSharpness, sourceSharpness);
            _writer.Set(id, _sourceHardness, sourceHardness);
            _writer.Set(id, _actorSharpness, actorSharpness);
            _writer.Set(id, _actorHardness, actorHardness);
            _writer.Set(id, _contactsField, collision.contactCount);
            _writer.Set(id, _slideSpeed, SlipSpeed(in contact));
            _writer.Set(id, _slide, 0f);
            _writer.Set(id, _twistRate, TwistRate(in contact));
            _writer.Set(id, _twist, 0f);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!isActiveAndEnabled) return;
            int index = IndexOf(collision.collider);
            if (index < 0) return;
            ref Contact contact = ref _contacts[index];
            if (contact.Id == StreamId.None) return;
            ControlChannel channel = _binding.Channel;
            double now = channel?.Now ?? 0.0;
            CheckLength(ref contact, now);
            if (contact.Id == StreamId.None) return;
            _writer.Set(contact.Id, _relativeVelocity, collision.relativeVelocity);
            _writer.Set(contact.Id, _force, Force(collision.impulse.magnitude));
            if (!_detail)
            {
                contact.TouchGap = Gap(in contact);
                return;
            }

            Measure(collision, ref contact);
            contact.TouchGap = Gap(in contact);
            // The bodies' velocities here are those after the solver, the ones physics moved them
            // by over this step (spike S1), so summing them over the steps gives the distance and
            // the angle.
            float step = (float)(now - contact.Last);
            contact.Last = now;
            float slip = SlipSpeed(in contact);
            float rate = TwistRate(in contact);
            if (step > 0f)
            {
                contact.Slide += slip * step;
                contact.Twist += rate * step;
            }
            _writer.Set(contact.Id, _contactsField, collision.contactCount);
            _writer.Set(contact.Id, _slideSpeed, slip);
            _writer.Set(contact.Id, _slide, contact.Slide);
            _writer.Set(contact.Id, _twistRate, rate);
            _writer.Set(contact.Id, _twist, contact.Twist);
        }

        private void OnCollisionExit(Collision collision)
        {
            int index = IndexOf(collision.collider);
            if (index < 0) return;
            ref Contact contact = ref _contacts[index];
            Collider other = contact.Other;
            if (other == null || !other.enabled || !other.gameObject.activeInHierarchy)
            {
                if (contact.Id != StreamId.None)
                    _writer.End(contact.Id, StreamEndReason.SourceLost);
                Remove(index);
                return;
            }
            // At the exit the relative velocity is the one after the solver (spike S1).
            double now = _binding.Channel?.Now ?? 0.0;
            contact.Parted = true;
            contact.PartTime = now;
            contact.PartSpeed = Mathf.Max(0f, Vector3.Dot(collision.relativeVelocity, contact.Normal));
            // Physics ends a contact only once the surfaces are further apart than their contact
            // offsets (M4), so the hold's distance is counted beyond that.
            contact.ContactDistance = other.contactOffset + (contact.Self != null ? contact.Self.contactOffset : 0f);
            if (holdTime <= 0f)
            {
                EndParted(ref contact, now);
                Remove(index);
            }
        }

        private void EndParted(ref Contact contact, double now)
        {
            if (contact.Id == StreamId.None || !_writer.IsLive(contact.Id))
                return;
            _writer.Set(contact.Id, _partSpeed, contact.PartSpeed);
            _writer.End(contact.Id, StreamEndReason.Released, System.Math.Min(0.0, contact.PartTime - now));
        }

        /// <summary>
        /// Reads the contact points: their centre and normal weighted by impulse (equally when no
        /// impulse was applied), the normal turned to point from this body towards the other
        /// (Unity's points from the other towards this one: spike S1), and this body's collider.
        /// Returns the number of points read; the first is in <see cref="s_points"/>[0].
        /// </summary>
        private static int Measure(Collision collision, ref Contact contact)
        {
            int count = collision.contactCount > 0 ? collision.GetContacts(s_points) : 0;
            if (count == 0)
                return 0;
            float total = 0f;
            for (int i = 0; i < count; i++)
                total += s_points[i].impulse.magnitude;
            bool weighted = total > Tiny;
            Vector3 point = Vector3.zero, normal = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                float weight = weighted ? s_points[i].impulse.magnitude / total : 1f / count;
                point += weight * s_points[i].point;
                normal += weight * s_points[i].normal;
            }
            float length = normal.magnitude;
            contact.Point = point;
            contact.Normal = length > Tiny ? -normal / length : -s_points[0].normal;
            if (contact.Self == null) contact.Self = s_points[0].thisCollider;
            return count;
        }

        /// <summary>The speed at which the two surfaces slide over each other at the contact, across the normal (m/s).</summary>
        private static float SlipSpeed(in Contact contact)
        {
            Vector3 point = contact.Point;
            Vector3 relative = (contact.OtherBody != null ? contact.OtherBody.GetPointVelocity(point) : Vector3.zero)
                               - (contact.SelfBody != null ? contact.SelfBody.GetPointVelocity(point) : Vector3.zero);
            return (relative - Vector3.Dot(relative, contact.Normal) * contact.Normal).magnitude;
        }

        /// <summary>
        /// The other body's turn relative to this one about the normal (from this body towards the
        /// other), in degrees per second, positive in the sense of Unity's angles about that axis:
        /// with the normal up, as the touch source's <c>twist</c> about its up axis.
        /// </summary>
        private static float TwistRate(in Contact contact)
        {
            Vector3 relative = (contact.OtherBody != null ? contact.OtherBody.angularVelocity : Vector3.zero)
                               - (contact.SelfBody != null ? contact.SelfBody.angularVelocity : Vector3.zero);
            return Vector3.Dot(relative, contact.Normal) * Mathf.Rad2Deg;
        }

        /// <summary>How far the other body is from this one along the contact's normal, to compare with the same at the parting.</summary>
        private static float Gap(in Contact contact)
        {
            Vector3 other = contact.OtherBody != null ? contact.OtherBody.worldCenterOfMass
                : contact.Other != null ? contact.Other.transform.position : Vector3.zero;
            Vector3 self = contact.SelfBody != null ? contact.SelfBody.worldCenterOfMass
                : contact.Self != null ? contact.Self.transform.position : Vector3.zero;
            return Vector3.Dot(other - self, contact.Normal);
        }

        private static float Force(float impulse) => Time.fixedDeltaTime > 0f ? impulse / Time.fixedDeltaTime : 0f;

        private void Remove(int index)
        {
            _contacts[index] = _contacts[--_contactCount];
            _contacts[_contactCount] = default;
        }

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
            _incidence = Handle(schema, ChannelSchemas.CollisionFields.Incidence, ChannelFieldType.Float);
            _approachSpeed = Handle(schema, ChannelSchemas.CollisionFields.ApproachSpeed, ChannelFieldType.Float);
            _grazeSpeed = Handle(schema, ChannelSchemas.CollisionFields.GrazeSpeed, ChannelFieldType.Float);
            _tangent = Handle(schema, ChannelSchemas.CollisionFields.Tangent, ChannelFieldType.Vector3);
            _mass = Handle(schema, ChannelSchemas.CollisionFields.Mass, ChannelFieldType.Float);
            _momentum = Handle(schema, ChannelSchemas.CollisionFields.Momentum, ChannelFieldType.Float);
            _sourceSharpness = Handle(schema, ChannelSchemas.CollisionFields.SourceSharpness, ChannelFieldType.Float);
            _sourceHardness = Handle(schema, ChannelSchemas.CollisionFields.SourceHardness, ChannelFieldType.Float);
            _actorSharpness = Handle(schema, ChannelSchemas.CollisionFields.ActorSharpness, ChannelFieldType.Float);
            _actorHardness = Handle(schema, ChannelSchemas.CollisionFields.ActorHardness, ChannelFieldType.Float);
            _contactsField = Handle(schema, ChannelSchemas.CollisionFields.Contacts, ChannelFieldType.Float);
            _slideSpeed = Handle(schema, ChannelSchemas.CollisionFields.SlideSpeed, ChannelFieldType.Float);
            _slide = Handle(schema, ChannelSchemas.CollisionFields.Slide, ChannelFieldType.Float);
            _twistRate = Handle(schema, ChannelSchemas.CollisionFields.TwistRate, ChannelFieldType.Float);
            _twist = Handle(schema, ChannelSchemas.CollisionFields.Twist, ChannelFieldType.Float);
            _partSpeed = Handle(schema, ChannelSchemas.CollisionFields.PartSpeed, ChannelFieldType.Float);
            _pitch = Handle(schema, ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float);
            _detail = _incidence.IsValid || _approachSpeed.IsValid || _grazeSpeed.IsValid || _tangent.IsValid ||
                      _mass.IsValid || _momentum.IsValid || _sourceSharpness.IsValid || _sourceHardness.IsValid ||
                      _actorSharpness.IsValid || _actorHardness.IsValid || _contactsField.IsValid || _slideSpeed.IsValid ||
                      _slide.IsValid || _twistRate.IsValid || _twist.IsValid || _partSpeed.IsValid;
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
            Rejoined = 0;
            Defaulted = 0;
            Bind();
        }

        private void OnDisable()
        {
            _writer.EndAll(StreamEndReason.SourceLost);
            System.Array.Clear(_contacts, 0, _contactCount);
            _contactCount = 0;
            _binding.Clear();
            _writer = default;
        }

        private void FixedUpdate() => Tick();
    }
}
