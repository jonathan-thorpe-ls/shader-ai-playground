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
    public sealed class PointerChannelSource : MonoBehaviour
    {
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

        [Tooltip("The channel the pointers are written to; its schema should be 'pointer' or extend it.")]
        [SerializeField] private string channelName = "pointer";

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

        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ChannelSchema _schema;
        private ChannelFieldHandle _source, _pointer, _startPosition, _startWorld, _position, _world, _speed, _pressure, _pitch;
        private readonly PointerSample[] _samples = new PointerSample[MaximumPointers];
        private readonly Track[] _tracks = new Track[MaximumPointers];
        private int _trackCount;
        private string _problem;

        public string ChannelName => channelName;
        public PointerPadKind PadKind => padKind;
        public PointerLeaveMode LeaveMode => leaveMode;
        public ControlChannel Channel => _binding.Channel;
        /// <summary>Pointers followed now, with or without a stream.</summary>
        public int TrackedCount => _trackCount;
        /// <summary>Why the source writes nothing; null when it works.</summary>
        public string Problem => _binding.Problem ?? _problem;

        /// <summary>On a pitched channel, the pitch of a stream whose pad has no <see cref="ContactPitch"/>; clamped to 0 to 127.</summary>
        public float DefaultPitch
        {
            get => defaultPitch;
            set => defaultPitch = ContactPitch.Clamp(value);
        }

        /// <summary>Streams begun on a pitched channel with <see cref="DefaultPitch"/>, since the source was enabled.</summary>
        public int Defaulted { get; private set; }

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
            EndAll(StreamEndReason.Released);
            channelName = channel;
            padKind = PointerPadKind.Collider;
            padCollider = pad;
            padCamera = camera;
            provider = pointers is IPointerProvider ? pointers : null;
            leaveMode = leave;
            _binding.Clear();
        }

        /// <summary>A screen pad; <paramref name="viewportRectangle"/> is 0 to 1 of the camera's pixel rectangle (or of the screen).</summary>
        public void ConfigureScreen(string channel, Rect viewportRectangle, Camera camera, MonoBehaviour pointers,
            PointerLeaveMode leave = PointerLeaveMode.End, float depth = 10f)
        {
            EndAll(StreamEndReason.Released);
            channelName = channel;
            padKind = PointerPadKind.ScreenRectangle;
            screenRectangle = viewportRectangle;
            padCamera = camera;
            screenDepth = depth;
            provider = pointers is IPointerProvider ? pointers : null;
            leaveMode = leave;
            _binding.Clear();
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
            Bind();
            ControlChannel channel = _binding.Channel;
            if (channel == null)
                return;
            IPointerProvider pointers = Provider;
            if (pointers == null)
            {
                _problem = "No pointer provider: add one to this object or name it.";
                return;
            }
            Camera camera = padCamera != null ? padCamera : Camera.main;
            if (padKind == PointerPadKind.Collider && (padCollider == null || camera == null))
            {
                _problem = padCollider == null ? "No pad collider." : "No camera sees the pad: name one, or tag one MainCamera.";
                return;
            }
            _problem = null;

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

                bool onPad = TryLocate(camera, sample.ScreenPosition, ref track, track.Id != StreamId.None,
                    out Vector2 position, out Vector3 world);

                if (track.Id == StreamId.None)
                {
                    if (track.Waiting || !onPad) continue;
                    track.Id = _writer.Begin(offset);
                    track.Position = position;
                    track.Time = time;
                    _writer.SetId(track.Id, _source, InteractionEndpoint.IdOf(this));
                    _writer.SetId(track.Id, _pointer, sample.Id);
                    _writer.Set(track.Id, _startPosition, position);
                    _writer.Set(track.Id, _startWorld, world);
                    WritePitch(track.Id);
                    Write(track.Id, position, world, 0f, sample.Pressure);
                    continue;
                }

                if (!_writer.IsLive(track.Id))
                {
                    // Refused or stolen: the pointer waits for its release.
                    track.Id = StreamId.None;
                    track.Waiting = true;
                    continue;
                }

                if (!onPad && leaveMode == PointerLeaveMode.End)
                {
                    _writer.End(track.Id, StreamEndReason.Gated, offset);
                    track.Id = StreamId.None;
                    track.Waiting = false;
                    continue;
                }

                double dt = time - track.Time;
                float speed = 0f;
                if (dt > 0)
                {
                    Vector2 delta = position - track.Position;
                    delta.y *= PadAspect(camera);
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
                    _writer.End(_tracks[i].Id, StreamEndReason.Released);
                _tracks[i] = _tracks[--_trackCount];
            }
        }

        private void Write(StreamId id, Vector2 position, Vector3 world, float speed, float pressure)
        {
            _writer.Set(id, _position, position);
            _writer.Set(id, _world, world);
            _writer.Set(id, _speed, speed);
            _writer.Set(id, _pressure, pressure);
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
            _writer.Set(id, _pitch, pitch);
        }

        private int IndexOf(int pointer)
        {
            for (int i = 0; i < _trackCount; i++)
                if (_tracks[i].Pointer == pointer)
                    return i;
            return -1;
        }

        /// <summary>
        /// Where a screen point is on the pad. Returns whether it is on the pad; when it is not and
        /// <paramref name="keep"/> is set, still gives a position (outside 0 to 1) on the pad's plane.
        /// </summary>
        private bool TryLocate(Camera camera, Vector2 screen, ref Track track, bool keep, out Vector2 position, out Vector3 world)
        {
            if (padKind == PointerPadKind.ScreenRectangle)
            {
                Rect pixels = PadPixels(camera);
                position = new Vector2(
                    pixels.width > 0 ? (screen.x - pixels.xMin) / pixels.width : 0f,
                    pixels.height > 0 ? (screen.y - pixels.yMin) / pixels.height : 0f);
                world = camera != null
                    ? camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, screenDepth))
                    : new Vector3(position.x, position.y, 0f);
                return position.x >= 0f && position.x <= 1f && position.y >= 0f && position.y <= 1f;
            }

            Ray ray = camera.ScreenPointToRay(screen);
            if (padCollider.Raycast(ray, out RaycastHit hit, camera.farClipPlane))
            {
                world = hit.point;
                position = PadPosition(world);
                track.Plane = new Plane(hit.normal, hit.point);
                return true;
            }
            if (keep && track.Plane.normal != Vector3.zero && track.Plane.Raycast(ray, out float distance))
            {
                world = ray.GetPoint(distance);
                position = PadPosition(world);
                return false;
            }
            world = default;
            position = default;
            return false;
        }

        private Rect PadPixels(Camera camera)
        {
            Rect area = camera != null ? camera.pixelRect : new Rect(0, 0, Screen.width, Screen.height);
            return new Rect(area.x + screenRectangle.x * area.width, area.y + screenRectangle.y * area.height,
                screenRectangle.width * area.width, screenRectangle.height * area.height);
        }

        /// <summary>The pad's height over its width, so that speed is in pad widths per second.</summary>
        private float PadAspect(Camera camera)
        {
            if (padKind == PointerPadKind.ScreenRectangle)
            {
                Rect pixels = PadPixels(camera);
                return pixels.width > 0 ? pixels.height / pixels.width : 1f;
            }
            PadAxes(out _, out int xAxis, out int yAxis, out Vector3 size);
            return size[xAxis] > 0 ? size[yAxis] / size[xAxis] : 1f;
        }

        /// <summary>A world point as 0 to 1 across the collider's two longest local axes.</summary>
        private Vector2 PadPosition(Vector3 world)
        {
            PadAxes(out Bounds bounds, out int xAxis, out int yAxis, out Vector3 size);
            Vector3 local = padCollider.transform.InverseTransformPoint(world);
            Vector3 min = bounds.min;
            Vector3 extent = bounds.size;
            return new Vector2(
                extent[xAxis] > 0 ? (local[xAxis] - min[xAxis]) / extent[xAxis] : 0f,
                extent[yAxis] > 0 ? (local[yAxis] - min[yAxis]) / extent[yAxis] : 0f);
        }

        /// <summary>
        /// The pad's local bounds and its axes: x is the longest of the local axes in world size,
        /// y the next (the shortest is the pad's thickness); ties keep the order x, y, z, so a flat
        /// box on the ground gives x and z, a quad x and y.
        /// </summary>
        private void PadAxes(out Bounds bounds, out int xAxis, out int yAxis, out Vector3 size)
        {
            bounds = LocalBounds(padCollider);
            Vector3 scale = padCollider.transform.lossyScale;
            size = Vector3.Scale(bounds.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            // The thinnest axis is the thickness; ties go to z, then y, so a quad (no z) gives x and y.
            int thin = 2;
            if (size.y < size[thin]) thin = 1;
            if (size.x < size[thin]) thin = 0;
            xAxis = thin == 0 ? 1 : 0;
            yAxis = thin == 2 ? 1 : 2;
        }

        private static Bounds LocalBounds(Collider collider)
        {
            switch (collider)
            {
                case BoxCollider box:
                    return new Bounds(box.center, box.size);
                case MeshCollider mesh when mesh.sharedMesh != null:
                    return mesh.sharedMesh.bounds;
                case SphereCollider sphere:
                    return new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                default:
                {
                    Bounds world = collider.bounds;
                    Transform t = collider.transform;
                    Vector3 scale = t.lossyScale;
                    Vector3 size = new(
                        scale.x != 0 ? world.size.x / Mathf.Abs(scale.x) : 0f,
                        scale.y != 0 ? world.size.y / Mathf.Abs(scale.y) : 0f,
                        scale.z != 0 ? world.size.z / Mathf.Abs(scale.z) : 0f);
                    return new Bounds(t.InverseTransformPoint(world.center), size);
                }
            }
        }

        private void Bind()
        {
            if (!_binding.Refresh(this, channelName))
                return;
            // A new channel: the streams on the old one end; pointers still pressed wait for their release.
            EndAll(StreamEndReason.SourceLost);
            ControlChannel channel = _binding.Channel;
            _writer = channel != null ? channel.CreateWriter(this) : default;
            _schema = channel?.Schema;
            _source = Handle(ChannelSchemas.PointerFields.Source, ChannelFieldType.Id);
            _pointer = Handle(ChannelSchemas.PointerFields.Pointer, ChannelFieldType.Id);
            _startPosition = Handle(ChannelSchemas.PointerFields.StartPosition, ChannelFieldType.Vector2);
            _startWorld = Handle(ChannelSchemas.PointerFields.StartWorld, ChannelFieldType.Vector3);
            _position = Handle(ChannelSchemas.PointerFields.Position, ChannelFieldType.Vector2);
            _world = Handle(ChannelSchemas.PointerFields.World, ChannelFieldType.Vector3);
            _speed = Handle(ChannelSchemas.PointerFields.Speed, ChannelFieldType.Float);
            _pressure = Handle(ChannelSchemas.PointerFields.Pressure, ChannelFieldType.Float);
            _pitch = Handle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float);
        }

        private ChannelFieldHandle Handle(string field, ChannelFieldType type) =>
            _schema != null && _schema.TryGetHandle(field, type, out ChannelFieldHandle handle) ? handle : default;

        private void EndAll(StreamEndReason reason)
        {
            _writer.EndAll(reason);
            _trackCount = 0;
        }

        private void OnEnable() => Defaulted = 0;

        private void OnDisable()
        {
            EndAll(StreamEndReason.SourceLost);
            _binding.Clear();
            _writer = default;
        }

        private void Update()
        {
            if (Application.isPlaying)
                Tick();
        }
    }
}
