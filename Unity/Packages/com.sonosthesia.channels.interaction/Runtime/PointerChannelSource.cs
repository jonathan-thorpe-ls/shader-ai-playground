using System;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>What a <see cref="PointerChannelSource"/> takes as its pad.</summary>
    public enum PointerPadKind
    {
        /// <summary>A collider, seen by a camera: pointers hit it by a ray.</summary>
        Collider,
        /// <summary>A rectangle of the screen (or of a camera's pixel rectangle).</summary>
        ScreenRectangle,
    }

    /// <summary>What happens to a stream when its pointer leaves the pad while pressed.</summary>
    public enum PointerLeaveMode
    {
        /// <summary>The stream ends, with <see cref="StreamEndReason.Gated"/>; the pointer begins a new one if it comes back.</summary>
        End,
        /// <summary>The stream goes on until the pointer is released; <c>position</c> goes outside 0 to 1.</summary>
        KeepUntilRelease,
    }

    /// <summary>
    /// A source of the <c>pointer</c> schema (Design §10.4, plan §5.7): one stream per pointer
    /// pressed on a pad. Fixed fields hold where it started; <c>position</c> is 0 to 1 across the
    /// pad, <c>world</c> the point on the pad, <c>speed</c> in pad widths per second. A stream
    /// ends when its pointer is released, when it leaves the pad (if <see cref="LeaveMode"/> says
    /// so), or when the source is disabled (<see cref="StreamEndReason.SourceLost"/>, 1.x defect 8).
    /// A pointer whose stream was refused or stolen waits for its release before it begins again.
    /// On a channel whose schema has a float <c>pitch</c> (<c>pitchedPointer</c>, Phase 7), each
    /// stream begins with the pitch of the pad: the nearest enabled <see cref="ContactPitch"/> on
    /// this source's object or above it, read at the begin, or <see cref="DefaultPitch"/>.
    /// Reads its provider in <c>Update</c> in Play Mode; a test calls <see cref="Tick"/>.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Channels/Pointer Channel Source")]
    public sealed class PointerChannelSource : ChannelSource
    {
        public PointerChannelSource() : base(ChannelSchemas.PointerName) { }

        /// <summary>The most pointers followed at once; more are ignored.</summary>
        public const int MaximumPointers = 32;

        private struct Track
        {
            public int Pointer;
            public StreamId Id;
            /// <summary>The stream was refused, stolen or ended by leaving: wait for the release.</summary>
            public bool Waiting;
            public bool Seen;
            public Vector2 Position;
            public double Time;
            public Plane Plane;
        }

        [SerializeField] private PointerPadKind padKind = PointerPadKind.Collider;

        [Tooltip("The pad, for a collider pad. Its two longest local axes are the pad's x and y.")]
        [SerializeField] private Collider padCollider;

        [Tooltip("The camera that sees the pad; the main camera if none. For a screen pad, the rectangle is within its pixel rectangle, and 'world' is at 'Screen Depth' from it.")]
        [SerializeField] private Camera padCamera;

        [Tooltip("For a screen pad: the rectangle in viewport coordinates (0 to 1).")]
        [SerializeField] private Rect screenRectangle = new(0, 0, 1, 1);

        [Tooltip("For a screen pad: the distance from the camera at which 'world' is placed.")]
        [SerializeField] private float screenDepth = 10f;

        [SerializeField] private PointerLeaveMode leaveMode = PointerLeaveMode.End;

        [Tooltip("The provider of pointers (Input System or scripted). If none, the first on this object.")]
        [SerializeField] private MonoBehaviour provider;

        [Tooltip("On a pitched channel: the pitch written for a pad with no Contact Pitch on it or above it (60 is middle C).")]
        [Range(ContactPitch.MinimumPitch, ContactPitch.MaximumPitch)] [SerializeField] private float defaultPitch = ContactPitch.DefaultPitch;

        private ChannelFieldHandle _source, _pointer, _startPosition, _startWorld, _position, _world, _speed, _pressure, _pitch;
        private readonly PointerSample[] _samples = new PointerSample[MaximumPointers];
        private readonly Track[] _tracks = new Track[MaximumPointers];
        [NonSerialized] private int _trackCount;

        public PointerPadKind PadKind => padKind;
        public PointerLeaveMode LeaveMode => leaveMode;
        /// <summary>Pointers followed now, with or without a stream.</summary>
        public int TrackedCount => _trackCount;
        public override string Status => $"{_trackCount} pointers followed; {Defaulted} streams begun with the default pitch.";

        /// <summary>On a pitched channel, the pitch of a stream whose pad has no <see cref="ContactPitch"/>; clamped to 0 to 127.</summary>
        public float DefaultPitch
        {
            get => defaultPitch;
            set => defaultPitch = ContactPitch.Clamp(value);
        }

        /// <summary>Streams begun on a pitched channel with <see cref="DefaultPitch"/>, since the source was enabled.</summary>
        public long Defaulted { get; private set; }

        public IPointerProvider Provider
        {
            get
            {
                if (provider is IPointerProvider chosen) return chosen;
                return TryGetComponent(out IPointerProvider found) ? found : null;
            }
        }

        /// <summary>A collider pad; for builders and tests.</summary>
        public void ConfigureCollider(string channel, Collider pad, Camera camera, MonoBehaviour pointers,
            PointerLeaveMode leave = PointerLeaveMode.End)
        {
            SetChannel(channel);
            padKind = PointerPadKind.Collider;
            padCollider = pad;
            padCamera = camera;
            provider = pointers is IPointerProvider ? pointers : null;
            leaveMode = leave;
        }

        /// <summary>A screen pad; <paramref name="viewportRectangle"/> is 0 to 1 of the camera's pixel rectangle (or of the screen).</summary>
        public void ConfigureScreen(string channel, Rect viewportRectangle, Camera camera, MonoBehaviour pointers,
            PointerLeaveMode leave = PointerLeaveMode.End, float depth = 10f)
        {
            SetChannel(channel);
            padKind = PointerPadKind.ScreenRectangle;
            screenRectangle = viewportRectangle;
            padCamera = camera;
            screenDepth = depth;
            provider = pointers is IPointerProvider ? pointers : null;
            leaveMode = leave;
        }

        /// <summary>The stream of a pointer, or none.</summary>
        public StreamId StreamOf(int pointer)
        {
            for (int i = 0; i < _trackCount; i++)
                if (_tracks[i].Pointer == pointer)
                    return _tracks[i].Id;
            return StreamId.None;
        }

        /// <summary>Reads the provider and writes begins, values and ends. Called from <c>Update</c> in Play Mode.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled)
                return;
            if (!Bind())
                return;
            IPointerProvider pointers = Provider;
            if (pointers == null)
            {
                SetProblem("No pointer provider: add one to this object or name it.");
                return;
            }
            Camera camera = padCamera != null ? padCamera : Camera.main;
            if (padKind == PointerPadKind.Collider && (padCollider == null || camera == null))
            {
                SetProblem(padCollider == null ? "No pad collider." : "No camera sees the pad: name one, or tag one MainCamera.");
                return;
            }
            SetProblem(null);
            PointerPad pad = padKind == PointerPadKind.Collider
                ? PointerPad.OfCollider(padCollider, camera)
                : PointerPad.OfScreen(screenRectangle, camera, screenDepth);

            ControlChannel channel = Channel;
            double now = channel.Now;
            int count = Math.Min(pointers.Fill(_samples, now), _samples.Length);

            for (int i = 0; i < _trackCount; i++)
                _tracks[i].Seen = false;

            for (int s = 0; s < count; s++)
            {
                ref PointerSample sample = ref _samples[s];
                if (!sample.Pressed) continue;
                int index = IndexOf(sample.Id);
                double offset = Math.Min(0.0, sample.Time - now);
                if (offset < -1.0) offset = 0.0; // a provider on another clock: use the frame's time
                double time = now + offset;

                if (index < 0)
                {
                    if (_trackCount == _tracks.Length) continue;
                    index = _trackCount++;
                    _tracks[index] = new Track { Pointer = sample.Id, Id = StreamId.None };
                }
                ref Track track = ref _tracks[index];
                track.Seen = true;

                bool onPad = pad.TryLocate(sample.ScreenPosition, ref track.Plane, track.Id != StreamId.None,
                    out Vector2 position, out Vector3 world);

                if (track.Id == StreamId.None)
                {
                    if (track.Waiting || !onPad) continue;
                    track.Id = Writer.Begin(offset);
                    track.Position = position;
                    track.Time = time;
                    Writer.SetId(track.Id, _source, InteractionEndpoint.IdOf(this));
                    Writer.SetId(track.Id, _pointer, sample.Id);
                    Writer.Set(track.Id, _startPosition, position);
                    Writer.Set(track.Id, _startWorld, world);
                    WritePitch(track.Id);
                    Write(track.Id, position, world, 0f, sample.Pressure);
                    continue;
                }

                if (!Writer.IsLive(track.Id))
                {
                    // Refused or stolen: the pointer waits for its release.
                    track.Id = StreamId.None;
                    track.Waiting = true;
                    continue;
                }

                if (!onPad && leaveMode == PointerLeaveMode.End)
                {
                    Writer.End(track.Id, StreamEndReason.Gated, offset);
                    track.Id = StreamId.None;
                    track.Waiting = false;
                    continue;
                }

                double dt = time - track.Time;
                float speed = 0f;
                if (dt > 0)
                {
                    Vector2 delta = position - track.Position;
                    delta.y *= pad.Aspect;
                    speed = (float)(delta.magnitude / dt);
                }
                else
                {
                    speed = channel.TryGetStrand(track.Id, out int strand) && _speed.IsValid
                        ? channel.View(strand).GetFloat(_speed)
                        : 0f;
                }
                track.Position = position;
                track.Time = time;
                Write(track.Id, position, world, speed, sample.Pressure);
            }

            // Pointers that were not pressed this frame: released.
            for (int i = 0; i < _trackCount;)
            {
                if (_tracks[i].Seen)
                {
                    i++;
                    continue;
                }
                if (_tracks[i].Id != StreamId.None)
                    Writer.End(_tracks[i].Id, StreamEndReason.Released);
                _tracks[i] = _tracks[--_trackCount];
            }
        }

        private void Write(StreamId id, Vector2 position, Vector3 world, float speed, float pressure)
        {
            Writer.Set(id, _position, position);
            Writer.Set(id, _world, world);
            Writer.Set(id, _speed, speed);
            Writer.Set(id, _pressure, pressure);
        }

        /// <summary>The pitch of the pad, at the begin, when the channel has the field (Phase 7, D3, D4).</summary>
        private void WritePitch(StreamId id)
        {
            if (!_pitch.IsValid) return;
            if (!ContactPitch.TryRead(this, out float pitch))
            {
                pitch = defaultPitch;
                Defaulted++;
            }
            Writer.Set(id, _pitch, pitch);
        }

        private int IndexOf(int pointer)
        {
            for (int i = 0; i < _trackCount; i++)
                if (_tracks[i].Pointer == pointer)
                    return i;
            return -1;
        }

        // Pointers still pressed on the old channel wait for their release.
        protected override void OnStreamsReleased(StreamEndReason reason) => _trackCount = 0;

        protected override void OnChannelChanged(ChannelSchema schema)
        {
            _source = Field(ChannelSchemas.PointerFields.Source, ChannelFieldType.Id);
            _pointer = Field(ChannelSchemas.PointerFields.Pointer, ChannelFieldType.Id);
            _startPosition = Field(ChannelSchemas.PointerFields.StartPosition, ChannelFieldType.Vector2);
            _startWorld = Field(ChannelSchemas.PointerFields.StartWorld, ChannelFieldType.Vector3);
            _position = Field(ChannelSchemas.PointerFields.Position, ChannelFieldType.Vector2);
            _world = Field(ChannelSchemas.PointerFields.World, ChannelFieldType.Vector3);
            _speed = Field(ChannelSchemas.PointerFields.Speed);
            _pressure = Field(ChannelSchemas.PointerFields.Pressure);
            _pitch = Field(ChannelSchemas.PitchedFields.Pitch);
        }

        private void OnEnable() => Defaulted = 0;

        private void Update()
        {
            if (Application.isPlaying)
                Tick();
        }
    }
}
