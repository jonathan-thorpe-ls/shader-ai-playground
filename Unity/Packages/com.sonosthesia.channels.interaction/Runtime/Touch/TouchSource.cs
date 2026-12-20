using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>What the <c>distance</c> field of a touch measures.</summary>
    public enum TouchDistanceMode
    {
        /// <summary>From the centre of the source's frame (its transform's position).</summary>
        FromCentre,
        /// <summary>Along the frame's up axis: the actor's height above (or below) the centre.</summary>
        AlongUp,
    }

    /// <summary>
    /// A touch volume (Design §10.4, plan §5.3): one stream of the <c>touch</c> schema per
    /// <see cref="TouchActor"/> inside its collider. Contacts are found at each physics step by
    /// an overlap test at the colliders' poses (<see cref="TouchGeometry"/>), never by trigger
    /// callbacks, so a test drives the source by calling <see cref="Tick"/>. Raw fields are in
    /// the source's frame of reference: its transform's position and rotation, without its
    /// scale, so lengths are in metres.
    /// <para>
    /// A stream begins when an actor is inside and the admission rules allow it: no kill zone
    /// holds the actor, the two endpoints may interact (layers, domains), every gate of both
    /// endpoints allows it (asked again at each step until they do), and every group above the
    /// source admits it (a group that refuses makes the actor wait until it leaves). It ends
    /// when the actor leaves (<see cref="StreamEndReason.Released"/>), after
    /// <see cref="MaximumLength"/> (<see cref="StreamEndReason.TimedOut"/>, at the exact time),
    /// when a continuous gate closes (<see cref="StreamEndReason.Gated"/>), when the actor enters
    /// a kill zone (<see cref="StreamEndReason.Killed"/>), when a group steals it
    /// (<see cref="StreamEndReason.Stolen"/>), or when either side is disabled
    /// (<see cref="StreamEndReason.SourceLost"/>). After any end but a release, the actor begins
    /// no new stream here until it leaves.
    /// </para>
    /// <para>
    /// On a channel whose schema has a float <c>pitch</c> (<c>pitchedTouch</c>, Phase 7), each
    /// stream begins with the pitch of the volume: the nearest enabled <see cref="ContactPitch"/>
    /// on this object or above it, read at the begin, or <see cref="DefaultPitch"/>.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InteractionEndpoint))]
    [AddComponentMenu("Sonosthesia/Channels/Touch Source")]
    [ExecuteAlways]
    public sealed class TouchSource : MonoBehaviour, IInteractionStreamOwner
    {
        private struct Contact
        {
            public TouchActor Actor;
            public StreamId Id;
            /// <summary>No stream for this actor until it leaves: refused, stolen, timed out, gated or killed.</summary>
            public bool Done;
            public bool Seen;
            public double Begin;
            public Vector3 EntryPosition;
            public Vector3 EntryVelocity;
            public float Twist;
            public float TwistAngle;
            /// <summary>Phase 6: the overlap's outward normal in the frame, the time of the last step, the distance slid, the rotation at the begin.</summary>
            public Vector3 Normal;
            public double Last;
            public float Slide;
            public Quaternion BeginRotation;
        }

        [Tooltip("The channel the touches are written to; its schema should be 'touch' or extend it.")]
        [SerializeField] private string channelName = "touch";

        [Tooltip("The volume actors enter; the first collider on this object if none.")]
        [SerializeField] private Collider volume;

        [Tooltip("What 'distance' measures: from the centre of this transform, or along its up axis.")]
        [SerializeField] private TouchDistanceMode distanceMode = TouchDistanceMode.FromCentre;

        [Tooltip("Seconds after which a touch that lasts ends its stream (TimedOut); 0 for no limit.")]
        [Min(0)] [SerializeField] private float maximumLength;

        [Tooltip("On a pitched channel: the pitch written for a volume with no Contact Pitch on it or above it (60 is middle C).")]
        [Range(ContactPitch.MinimumPitch, ContactPitch.MaximumPitch)] [SerializeField] private float defaultPitch = ContactPitch.DefaultPitch;

        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ChannelFieldHandle _source, _actor, _startPosition, _position, _velocity, _speed, _distance, _twist, _pinch, _curl, _grip;
        private ChannelFieldHandle _incidence, _approachSpeed, _grazeSpeed, _mass, _momentum;
        private ChannelFieldHandle _sourceSharpness, _sourceHardness, _actorSharpness, _actorHardness;
        private ChannelFieldHandle _depth, _normal, _slideSpeed, _slide, _rotation, _twistRate, _partSpeed;
        private ChannelFieldHandle _pitch;
        /// <summary>The channel's schema has at least one field of Phase 6.</summary>
        private bool _detail;
        private Contact[] _contacts = new Contact[8];
        private int _contactCount;
        private string _problem;
        private InteractionEndpoint _endpoint;

        public string ChannelName => channelName;
        public Collider Volume => volume != null ? volume : volume = GetComponent<Collider>();
        public TouchDistanceMode DistanceMode => distanceMode;
        public float MaximumLength => maximumLength;
        public ControlChannel Channel => _binding.Channel;
        public InteractionEndpoint Endpoint => _endpoint != null ? _endpoint : _endpoint = GetComponent<InteractionEndpoint>();
        /// <summary>Actors inside now, with or without a stream.</summary>
        public int ContactCount => _contactCount;
        public string Problem => _binding.Problem ?? _problem;

        /// <summary>Streams begun since the source was enabled.</summary>
        public int StreamsBegun { get; private set; }
        /// <summary>Begins a group refused since the source was enabled.</summary>
        public int Refused { get; private set; }
        /// <summary>Streams ended by a continuous gate since the source was enabled.</summary>
        public int Gated { get; private set; }
        /// <summary>Streams ended by a kill zone since the source was enabled.</summary>
        public int Killed { get; private set; }
        /// <summary>Streams ended at the maximum length since the source was enabled.</summary>
        public int TimedOut { get; private set; }
        /// <summary>Streams begun on a pitched channel with <see cref="DefaultPitch"/>, since the source was enabled.</summary>
        public int Defaulted { get; private set; }

        /// <summary>On a pitched channel, the pitch of a stream whose volume has no <see cref="ContactPitch"/>; clamped to 0 to 127.</summary>
        public float DefaultPitch
        {
            get => defaultPitch;
            set => defaultPitch = ContactPitch.Clamp(value);
        }

        /// <summary>For builders and tests.</summary>
        public void Configure(string channel, Collider zone = null, TouchDistanceMode mode = TouchDistanceMode.FromCentre, float maximum = 0f)
        {
            EndAll(StreamEndReason.Released);
            channelName = channel;
            volume = zone;
            distanceMode = mode;
            maximumLength = Mathf.Max(0f, maximum);
            _binding.Clear();
        }

        public void ResetCounters() => StreamsBegun = Refused = Gated = Killed = TimedOut = Defaulted = 0;

        /// <summary>The stream of an actor inside, or none.</summary>
        public StreamId StreamOf(TouchActor actor)
        {
            int index = IndexOf(actor);
            return index >= 0 ? _contacts[index].Id : StreamId.None;
        }

        /// <summary>True when the actor is inside, with or without a stream.</summary>
        public bool Holds(TouchActor actor) => IndexOf(actor) >= 0;

        /// <summary>
        /// One physics step: finds the actors inside, begins, writes and ends streams. Called from
        /// <c>FixedUpdate</c>; a test moves its actors and calls it, with the hub's clock set.
        /// </summary>
        public void Tick()
        {
            if (!isActiveAndEnabled)
                return;
            Bind();
            ControlChannel channel = _binding.Channel;
            if (channel == null)
                return;
            Collider zone = Volume;
            if (zone == null)
            {
                _problem = "No volume: add a collider to this object, or name one.";
                return;
            }
            _problem = null;

            double now = channel.Now;
            Transform frame = transform;
            Vector3 origin = frame.position;
            Quaternion inverse = Quaternion.Inverse(frame.rotation);

            for (int i = 0; i < _contactCount; i++)
                _contacts[i].Seen = false;

            IReadOnlyList<TouchActor> actors = TouchActor.Enabled;
            for (int a = 0; a < actors.Count; a++)
            {
                TouchActor actor = actors[a];
                if (actor == null) continue;
                actor.Sample(now);
                if (!TouchGeometry.Overlaps(zone, actor.Body, out Vector3 outward, out float depth)) continue;

                Transform actorTransform = actor.transform;
                Vector3 local = inverse * (actorTransform.position - origin);
                Vector3 velocity = inverse * actor.Velocity;
                Quaternion rotation = inverse * actorTransform.rotation;
                float angle = TwistAngle(rotation);
                int index = IndexOf(actor);
                if (index < 0)
                {
                    if (_contactCount == _contacts.Length)
                        Array.Resize(ref _contacts, _contacts.Length * 2);
                    index = _contactCount++;
                    _contacts[index] = new Contact
                    {
                        Actor = actor,
                        Id = StreamId.None,
                        EntryPosition = local,
                        EntryVelocity = velocity,
                        TwistAngle = angle,
                    };
                }
                ref Contact contact = ref _contacts[index];
                contact.Seen = true;
                Follow(ref contact, now, local, velocity, angle, rotation, inverse * outward, depth);
            }

            // Actors that are no longer inside: released, or lost when they were disabled.
            for (int i = 0; i < _contactCount;)
            {
                if (_contacts[i].Seen)
                {
                    i++;
                    continue;
                }
                ref Contact gone = ref _contacts[i];
                if (gone.Id != StreamId.None)
                {
                    TouchActor actor = gone.Actor;
                    bool lost = actor == null || !actor.isActiveAndEnabled || actor.Body == null || !actor.Body.enabled;
                    // The speed along the last normal at which it left, from its velocity over the step it left in.
                    if (!lost)
                        _writer.Set(gone.Id, _partSpeed, Mathf.Max(0f, Vector3.Dot(inverse * actor.Velocity, gone.Normal)));
                    _writer.End(gone.Id, lost ? StreamEndReason.SourceLost : StreamEndReason.Released);
                    InteractionGroups.Forget(gone.Id);
                }
                _contacts[i] = _contacts[--_contactCount];
                _contacts[_contactCount] = default;
            }
        }

        private void Follow(ref Contact contact, double now, Vector3 local, Vector3 velocity, float angle,
            Quaternion rotation, Vector3 normal, float depth)
        {
            TouchActor actor = contact.Actor;
            InteractionEndpoint self = Endpoint;
            InteractionEndpoint other = actor.Endpoint;

            if (contact.Id == StreamId.None)
            {
                if (contact.Done) return;
                // Conditions of the touch: asked at every step until they allow it.
                if (InteractionKillZone.Holding(actor) != null) return;
                if (!InteractionEndpoints.CanInteract(self, other)) return;
                InteractionCandidate candidate = Candidate(in contact, actor, local, velocity, true);
                if (!self.GatesAllow(candidate, false) || !other.GatesAllow(candidate, false)) return;
                // Limits: a refusal makes the actor wait until it leaves.
                if (!InteractionGroups.TryAdmit(transform, out _))
                {
                    contact.Done = true;
                    Refused++;
                    return;
                }
                StreamId id = _writer.Begin();
                contact.Id = id;
                contact.Begin = now;
                contact.Twist = 0f;
                contact.TwistAngle = angle;
                contact.Normal = normal;
                contact.Last = now;
                contact.Slide = 0f;
                contact.BeginRotation = rotation;
                StreamsBegun++;
                _writer.SetId(id, _source, self.Id);
                _writer.SetId(id, _actor, other.Id);
                _writer.Set(id, _startPosition, local);
                if (_pitch.IsValid)
                {
                    // Phase 7 (D3, D4): the pitch of the volume, read at each begin.
                    if (!ContactPitch.TryRead(this, out float pitch))
                    {
                        pitch = defaultPitch;
                        Defaulted++;
                    }
                    _writer.Set(id, _pitch, pitch);
                }
                if (_detail)
                    WriteEntry(id, actor, velocity, normal);
                Write(id, actor, local, velocity, 0f);
                WriteDetail(id, in contact, velocity, rotation, depth, 0f);
                InteractionGroups.Register(transform, this, _binding.Channel, id);
                return;
            }

            if (!_writer.IsLive(contact.Id))
            {
                // Refused or stolen by the channel: wait until the actor leaves.
                InteractionGroups.Forget(contact.Id);
                contact.Id = StreamId.None;
                contact.Done = true;
                return;
            }

            InteractionKillZone killer = InteractionKillZone.Holding(actor);
            if (killer != null)
            {
                killer.CountKill();
                Killed++;
                End(ref contact, StreamEndReason.Killed, 0.0);
                return;
            }

            if (maximumLength > 0f && now - contact.Begin >= maximumLength)
            {
                // At the exact time the length ran out, not at the step that noticed it.
                TimedOut++;
                End(ref contact, StreamEndReason.TimedOut, Math.Min(0.0, contact.Begin + maximumLength - now));
                return;
            }

            float turn = Mathf.DeltaAngle(contact.TwistAngle, angle);
            contact.Twist += turn;
            contact.TwistAngle = angle;
            float step = (float)(now - contact.Last);
            contact.Last = now;
            contact.Normal = normal;
            float rate = step > 0f ? turn / step : 0f;
            if (step > 0f)
                contact.Slide += Across(velocity, normal).magnitude * step;

            InteractionCandidate live = Candidate(in contact, actor, local, velocity, false);
            if (!self.GatesAllow(live, true) || !other.GatesAllow(live, true))
            {
                Gated++;
                End(ref contact, StreamEndReason.Gated, 0.0);
                return;
            }

            Write(contact.Id, actor, local, velocity, contact.Twist);
            WriteDetail(contact.Id, in contact, velocity, rotation, depth, rate);
        }

        /// <summary>
        /// The fixed fields of Phase 6 (§5.3), at the begin: how the actor came in, from its
        /// velocity and the overlap's outward normal (both in the frame), its mass and momentum,
        /// and the two profiles.
        /// </summary>
        private void WriteEntry(StreamId id, TouchActor actor, Vector3 velocity, Vector3 normal)
        {
            float along = Vector3.Dot(velocity, normal);
            float approach = Mathf.Max(0f, -along);
            float graze = (velocity - along * normal).magnitude;
            float speed = velocity.magnitude;
            float mass = ActorMass(actor);
            ContactProfile.Read(Volume, out float sourceSharpness, out float sourceHardness);
            ContactProfile.Read(actor.Body != null ? actor.Body : actor, out float actorSharpness, out float actorHardness);
            _writer.Set(id, _incidence, speed > 1e-6f ? approach / speed : 0f);
            _writer.Set(id, _approachSpeed, approach);
            _writer.Set(id, _grazeSpeed, graze);
            _writer.Set(id, _mass, mass);
            _writer.Set(id, _momentum, mass * approach);
            _writer.Set(id, _sourceSharpness, sourceSharpness);
            _writer.Set(id, _sourceHardness, sourceHardness);
            _writer.Set(id, _actorSharpness, actorSharpness);
            _writer.Set(id, _actorHardness, actorHardness);
        }

        /// <summary>The changing fields of Phase 6 (§5.3).</summary>
        private void WriteDetail(StreamId id, in Contact contact, Vector3 velocity, Quaternion rotation, float depth, float twistRate)
        {
            if (!_detail) return;
            _writer.Set(id, _depth, depth);
            _writer.Set(id, _normal, contact.Normal);
            _writer.Set(id, _slideSpeed, Across(velocity, contact.Normal).magnitude);
            _writer.Set(id, _slide, contact.Slide);
            _writer.Set(id, _rotation, rotation * Quaternion.Inverse(contact.BeginRotation));
            _writer.Set(id, _twistRate, twistRate);
        }

        private static Vector3 Across(Vector3 velocity, Vector3 normal) => velocity - Vector3.Dot(velocity, normal) * normal;

        /// <summary>
        /// The actor's mass (D4, D5): its rigidbody's when physics moves it, otherwise its
        /// profile's, otherwise 0, not known. A volume is not moved, so this is the pair's mass.
        /// </summary>
        public static float ActorMass(TouchActor actor)
        {
            if (actor == null) return 0f;
            float mass = ContactProfile.MassOf(actor.Body);
            if (float.IsPositiveInfinity(mass) && actor.Body == null)
            {
                ContactProfile profile = ContactProfile.Of(actor);
                mass = profile != null && profile.Mass > 0f ? profile.Mass : float.PositiveInfinity;
            }
            return float.IsPositiveInfinity(mass) ? 0f : mass;
        }

        private InteractionCandidate Candidate(in Contact contact, TouchActor actor, Vector3 local, Vector3 velocity, bool atBegin) =>
            new(Endpoint, actor.Endpoint, actor, local, velocity, contact.EntryPosition, contact.EntryVelocity, Distance(local), atBegin);

        private float Distance(Vector3 local) => distanceMode == TouchDistanceMode.AlongUp ? local.y : local.magnitude;

        private void Write(StreamId id, TouchActor actor, Vector3 local, Vector3 velocity, float twist)
        {
            _writer.Set(id, _position, local);
            _writer.Set(id, _velocity, velocity);
            _writer.Set(id, _speed, velocity.magnitude);
            _writer.Set(id, _distance, Distance(local));
            _writer.Set(id, _twist, twist);
            _writer.Set(id, _pinch, actor.Pinch);
            _writer.Set(id, _curl, actor.Curl);
            _writer.Set(id, _grip, actor.Grip);
        }

        /// <summary>The rotation about the frame's up axis of a rotation given in the frame, in degrees, -180 to 180 (the twist of a swing-twist split).</summary>
        public static float TwistAngle(Quaternion local) =>
            Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(local.y, local.w) * Mathf.Rad2Deg);

        private void End(ref Contact contact, StreamEndReason reason, double offset)
        {
            _writer.End(contact.Id, reason, offset);
            InteractionGroups.Forget(contact.Id);
            contact.Id = StreamId.None;
            contact.Done = true;
        }

        /// <summary>Ends one of this source's streams, as a group asks (a steal).</summary>
        public void EndStream(StreamId id, StreamEndReason reason)
        {
            for (int i = 0; i < _contactCount; i++)
            {
                if (_contacts[i].Id != id) continue;
                End(ref _contacts[i], reason, 0.0);
                return;
            }
        }

        private int IndexOf(TouchActor actor)
        {
            if (ReferenceEquals(actor, null)) return -1;
            for (int i = 0; i < _contactCount; i++)
                if (ReferenceEquals(_contacts[i].Actor, actor))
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
            _source = Handle(schema, ChannelSchemas.TouchFields.Source, ChannelFieldType.Id);
            _actor = Handle(schema, ChannelSchemas.TouchFields.Actor, ChannelFieldType.Id);
            _startPosition = Handle(schema, ChannelSchemas.TouchFields.StartPosition, ChannelFieldType.Vector3);
            _position = Handle(schema, ChannelSchemas.TouchFields.Position, ChannelFieldType.Vector3);
            _velocity = Handle(schema, ChannelSchemas.TouchFields.Velocity, ChannelFieldType.Vector3);
            _speed = Handle(schema, ChannelSchemas.TouchFields.Speed, ChannelFieldType.Float);
            _distance = Handle(schema, ChannelSchemas.TouchFields.Distance, ChannelFieldType.Float);
            _twist = Handle(schema, ChannelSchemas.TouchFields.Twist, ChannelFieldType.Float);
            _pinch = Handle(schema, ChannelSchemas.TouchFields.Pinch, ChannelFieldType.Float);
            _curl = Handle(schema, ChannelSchemas.TouchFields.Curl, ChannelFieldType.Float);
            _grip = Handle(schema, ChannelSchemas.TouchFields.Grip, ChannelFieldType.Float);
            _incidence = Handle(schema, ChannelSchemas.TouchFields.Incidence, ChannelFieldType.Float);
            _approachSpeed = Handle(schema, ChannelSchemas.TouchFields.ApproachSpeed, ChannelFieldType.Float);
            _grazeSpeed = Handle(schema, ChannelSchemas.TouchFields.GrazeSpeed, ChannelFieldType.Float);
            _mass = Handle(schema, ChannelSchemas.TouchFields.Mass, ChannelFieldType.Float);
            _momentum = Handle(schema, ChannelSchemas.TouchFields.Momentum, ChannelFieldType.Float);
            _sourceSharpness = Handle(schema, ChannelSchemas.TouchFields.SourceSharpness, ChannelFieldType.Float);
            _sourceHardness = Handle(schema, ChannelSchemas.TouchFields.SourceHardness, ChannelFieldType.Float);
            _actorSharpness = Handle(schema, ChannelSchemas.TouchFields.ActorSharpness, ChannelFieldType.Float);
            _actorHardness = Handle(schema, ChannelSchemas.TouchFields.ActorHardness, ChannelFieldType.Float);
            _depth = Handle(schema, ChannelSchemas.TouchFields.Depth, ChannelFieldType.Float);
            _normal = Handle(schema, ChannelSchemas.TouchFields.Normal, ChannelFieldType.Vector3);
            _slideSpeed = Handle(schema, ChannelSchemas.TouchFields.SlideSpeed, ChannelFieldType.Float);
            _slide = Handle(schema, ChannelSchemas.TouchFields.Slide, ChannelFieldType.Float);
            _rotation = Handle(schema, ChannelSchemas.TouchFields.Rotation, ChannelFieldType.Quaternion);
            _twistRate = Handle(schema, ChannelSchemas.TouchFields.TwistRate, ChannelFieldType.Float);
            _partSpeed = Handle(schema, ChannelSchemas.TouchFields.PartSpeed, ChannelFieldType.Float);
            _pitch = Handle(schema, ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float);
            _detail = _incidence.IsValid || _approachSpeed.IsValid || _grazeSpeed.IsValid || _mass.IsValid || _momentum.IsValid ||
                      _sourceSharpness.IsValid || _sourceHardness.IsValid || _actorSharpness.IsValid || _actorHardness.IsValid ||
                      _depth.IsValid || _normal.IsValid || _slideSpeed.IsValid || _slide.IsValid || _rotation.IsValid ||
                      _twistRate.IsValid || _partSpeed.IsValid;
        }

        private static ChannelFieldHandle Handle(ChannelSchema schema, string field, ChannelFieldType type) =>
            schema != null && schema.TryGetHandle(field, type, out ChannelFieldHandle handle) ? handle : default;

        private void EndAll(StreamEndReason reason)
        {
            _writer.EndAll(reason);
            // Actors stay known (with no stream) until they leave, so a touch does not begin again mid-way.
            for (int i = 0; i < _contactCount; i++)
            {
                InteractionGroups.Forget(_contacts[i].Id);
                _contacts[i].Id = StreamId.None;
                _contacts[i].Done = true;
            }
        }

        private void OnEnable()
        {
            ResetCounters();
            Bind();
        }

        private void OnDisable()
        {
            _writer.EndAll(StreamEndReason.SourceLost);
            for (int i = 0; i < _contactCount; i++)
                InteractionGroups.Forget(_contacts[i].Id);
            Array.Clear(_contacts, 0, _contactCount);
            _contactCount = 0;
            _binding.Clear();
            _writer = default;
        }

        private void FixedUpdate()
        {
            if (Application.isPlaying) Tick();
        }
    }
}
