using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Channels
{
    /// <summary>When a <see cref="SurfaceTouchSource"/> writes a touch (Reactive Geometry Phase 9, D19).</summary>
    public enum SurfaceTouchTiming
    {
        /// <summary>At the strike's time plus the source's delay: notes keep the spacing of their strikes.</summary>
        Aligned,
        /// <summary>In the frame the touch arrives, at that frame's time.</summary>
        Soonest,
    }

    /// <summary>
    /// Writes a stream of the <c>surfaceTouch</c> schema for each touch of a
    /// <see cref="ContactSurface"/> (Reactive Geometry Phase 9, plan §5.6). It registers as the
    /// surface's touch listener (which starts the reading), keeps what it is told in a fixed queue,
    /// and writes it in <c>Update</c>, before the hub steps, in the frame it falls due:
    /// <list type="bullet">
    /// <item><b>Aligned</b> (the default): a stream begins at its strike's time plus
    /// <see cref="Delay"/>, placed in its frame by the offset, so that two strikes a step apart are
    /// two begins a step apart whatever frames their snapshots came in. A touch that arrives after
    /// its time is sent at once and counted late.</item>
    /// <item><b>Soonest</b>: each touch is written in the frame it arrives.</item>
    /// </list>
    /// A change of the rule acts from the next touch. Changes and ends are placed the same way,
    /// never before their begin. Touches with a smaller impulse than <see cref="SmallestImpulse"/>
    /// are not sent; a stream that lives longer than <see cref="LongestLife"/> ends
    /// (<see cref="StreamEndReason.TimedOut"/>). The pitch is asked of the <see cref="Pitch"/>
    /// component at each begin; with none, or none it can give, the stream carries
    /// <see cref="DefaultPitch"/>. Allocates nothing per touch.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Surface Touch Source")]
    public sealed class SurfaceTouchSource : MonoBehaviour, IContactTouchListener
    {
        /// <summary>Begins, changes and ends waiting to be written; a begin beyond it is dropped and counted.</summary>
        public const int MaximumPending = 2048;

        /// <summary>
        /// The default delay of the Aligned rule: two frames at 60 frames a second, the age that
        /// 99 touches in 100 were under when spike S1 measured the reading on Metal (plan §9.2),
        /// rounded up to a frame, with a frame to spare.
        /// </summary>
        public const float DefaultDelay = 0.05f;

        private const byte BeginEvent = 0, ChangeEvent = 1, EndEvent = 2;

        [Tooltip("The surface whose touches are written; if none, the first on this object or above it.")]
        [SerializeField] private ContactSurface surface;

        [Tooltip("The channel the touches are written to; its schema must be 'surfaceTouch'.")]
        [SerializeField] private string channelName = "surfaceTouches";

        [Tooltip("Aligned: each touch at its strike's time plus the delay, so notes keep the spacing of their strikes. Soonest: each touch in the frame it arrives.")]
        [SerializeField] private SurfaceTouchTiming timing = SurfaceTouchTiming.Aligned;

        [Tooltip("Seconds after its strike that an Aligned touch is written: longer than a touch takes to arrive, or it is late.")]
        [SerializeField, Min(0f)] private float delay = DefaultDelay;

        [Tooltip("A touch whose impulse is smaller is not sent.")]
        [SerializeField, Min(0f)] private float smallestImpulse;

        [Tooltip("Seconds after which a stream that lasts (a resting sphere, a held probe) ends (TimedOut); 0 for no limit.")]
        [SerializeField, Min(0f)] private float longestLife = 2f;

        [Tooltip("Gives each touch its pitch; if none, every touch carries the default pitch.")]
        [SerializeField] private SurfaceTouchPitch pitch;

        [Tooltip("The pitch of a touch when no pitch source gives one (60 is middle C).")]
        [SerializeField] private float defaultPitch = 60f;

        private struct Pending
        {
            public byte Kind;
            public int Slot;
            public uint Sequence;
            public double Due;
            public float Pitch;
            public StreamEndReason Reason;
            public Vector3 Place;
            public ContactTouch Touch;
        }

        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ChannelFieldHandle _set, _sphere, _point, _normal, _place, _incidence, _approach, _graze, _surfaceSpeed,
            _mass, _momentum, _impulse, _radius, _softness, _bounciness, _colour, _depth, _slide, _part, _pitch;
        private readonly Pending[] _pending = new Pending[MaximumPending];
        private int _pendingCount;
        private readonly StreamId[] _streams = new StreamId[ContactStage.MaximumCapacity];
        private readonly uint[] _streamSequence = new uint[ContactStage.MaximumCapacity];
        private readonly double[] _streamBegin = new double[ContactStage.MaximumCapacity];
        private readonly uint[] _queuedSequence = new uint[ContactStage.MaximumCapacity];
        private readonly double[] _queuedBeginDue = new double[ContactStage.MaximumCapacity];
        private readonly int[] _live = new int[ContactStage.MaximumCapacity];
        private int _liveCount;
        private ContactSurface _listening;
        private double _lastNow;
        private bool _hasLastNow;
        private string _problem;
        private string _reported;

        public ContactSurface Surface
        {
            get => surface != null ? surface : GetComponentInParent<ContactSurface>();
            set
            {
                surface = value;
                if (isActiveAndEnabled) Listen();
            }
        }

        public string ChannelName
        {
            get => channelName;
            set
            {
                channelName = value;
                _binding.Clear();
            }
        }

        /// <summary>The rule for when a touch is written; a change acts from the next touch.</summary>
        public SurfaceTouchTiming Timing { get => timing; set => timing = value; }
        public float Delay { get => delay; set => delay = Mathf.Max(0f, value); }
        public float SmallestImpulse { get => smallestImpulse; set => smallestImpulse = Mathf.Max(0f, value); }
        public float LongestLife { get => longestLife; set => longestLife = Mathf.Max(0f, value); }
        public SurfaceTouchPitch Pitch { get => pitch; set => pitch = value; }
        public float DefaultPitch { get => defaultPitch; set => defaultPitch = value; }

        public ControlChannel Channel => _binding.Channel;

        /// <summary>What keeps the source from writing (no surface, no channel, a channel of another schema), or null.</summary>
        public string Problem => SurfaceTouchSchema.Problem ?? _problem ?? _binding.Problem;

        /// <summary>Streams begun and ended on the channel.</summary>
        public long Begun { get; private set; }
        public long Ended { get; private set; }
        /// <summary>Touches not sent: an impulse under <see cref="SmallestImpulse"/>.</summary>
        public long Filtered { get; private set; }
        /// <summary>Aligned touches that arrived after their time and were sent at once.</summary>
        public long Late { get; private set; }
        /// <summary>Touches dropped because the queue was full.</summary>
        public long Dropped { get; private set; }
        /// <summary>Streams ended because they lived longer than <see cref="LongestLife"/>.</summary>
        public long TimedOut { get; private set; }
        /// <summary>Begins the channel refused (every strand live and its policy refusing).</summary>
        public long Refused { get; private set; }
        /// <summary>Begins, changes and ends waiting for their time.</summary>
        public int PendingCount => _pendingCount;
        /// <summary>Streams live on the channel now.</summary>
        public int LiveCount => _liveCount;

        /// <summary>The live stream of a sphere's slot, or none.</summary>
        public StreamId StreamOf(int slot) =>
            (uint)slot < (uint)_streams.Length && IsLiveSlot(slot) ? _streams[slot] : StreamId.None;

        /// <summary>Writes what has fallen due. Called from <c>Update</c> in Play Mode; a test calls it before the hub's step.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled) return;
            SurfaceTouchSchema.EnsureRegistered();
            if (_listening == null) Listen();
            if (!Bind()) return;
            double now = _writer.Channel.Now;
            double frameStart = _hasLastNow && _lastNow <= now ? _lastNow : now;
            int kept = 0;
            for (int i = 0; i < _pendingCount; i++)
            {
                if (_pending[i].Due <= now)
                    Write(in _pending[i], now, frameStart);
                else
                    _pending[kept++] = _pending[i];
            }
            _pendingCount = kept;
            if (longestLife > 0f)
            {
                for (int i = _liveCount - 1; i >= 0; i--)
                {
                    int slot = _live[i];
                    double end = _streamBegin[slot] + longestLife;
                    if (end > now) continue;
                    _writer.End(_streams[slot], StreamEndReason.TimedOut, Math.Max(end, frameStart) - now);
                    TimedOut++;
                    Ended++;
                    RemoveLive(i);
                }
            }
            _lastNow = now;
            _hasLastNow = true;
        }

        // ------------------------------------------------------------------ IContactTouchListener

        void IContactTouchListener.TouchBegan(in ContactTouch touch)
        {
            if (!Bind() || (uint)touch.Slot >= (uint)_streams.Length) return;
            if (Mathf.Abs(touch.Impulse) < smallestImpulse)
            {
                Filtered++;
                return;
            }
            if (_pendingCount == MaximumPending)
            {
                Dropped++;
                return;
            }
            double now = _writer.Channel.Now;
            double due = timing == SurfaceTouchTiming.Aligned ? now - touch.Age + delay : now;
            ContactSurface source = _listening;
            Vector3 place = PlaceOf(source, touch.RestPoint);
            float note = defaultPitch;
            if (pitch != null && pitch.isActiveAndEnabled && pitch.TryPitch(touch.Group, place, out float given))
                note = given;
            _queuedSequence[touch.Slot] = touch.Sequence;
            _queuedBeginDue[touch.Slot] = due;
            ref Pending entry = ref _pending[_pendingCount++];
            entry.Kind = BeginEvent;
            entry.Slot = touch.Slot;
            entry.Sequence = touch.Sequence;
            entry.Due = due;
            entry.Pitch = note;
            entry.Reason = StreamEndReason.None;
            entry.Place = place;
            entry.Touch = source != null ? source.TouchToWorld(touch) : touch;
            if (source != null)
            {
                Color tint = source.CurrentSettings.tint;
                entry.Touch.Colour = new Color(touch.Colour.r * tint.r, touch.Colour.g * tint.g, touch.Colour.b * tint.b, 1f);
            }
        }

        void IContactTouchListener.TouchChanged(in ContactTouch touch)
        {
            if (!Queued(touch)) return;
            double due = DueAfterBegin(touch);
            // A held touch changes every snapshot: one change waiting per touch is enough.
            for (int i = _pendingCount - 1; i >= 0; i--)
            {
                ref Pending waiting = ref _pending[i];
                if (waiting.Slot != touch.Slot || waiting.Sequence != touch.Sequence) continue;
                if (waiting.Kind != ChangeEvent) break;
                waiting.Due = due;
                CopyNow(ref waiting.Touch, touch);
                return;
            }
            Enqueue(ChangeEvent, touch, due, StreamEndReason.None);
        }

        void IContactTouchListener.TouchEnded(in ContactTouch touch, ContactTouchEnd reason)
        {
            if (!Queued(touch)) return;
            StreamEndReason end = reason switch
            {
                ContactTouchEnd.Reset => StreamEndReason.Reset,
                // Clear, or Lost: a touch that ended, seen or not.
                _ => StreamEndReason.Released,
            };
            Enqueue(EndEvent, touch, DueAfterBegin(touch), end);
            _queuedSequence[touch.Slot] = 0;
        }

        // ------------------------------------------------------------------

        private bool Queued(in ContactTouch touch) =>
            _writer.IsValid && (uint)touch.Slot < (uint)_streams.Length && touch.Sequence != 0 &&
            _queuedSequence[touch.Slot] == touch.Sequence;

        private double DueAfterBegin(in ContactTouch touch)
        {
            double now = _writer.Channel.Now;
            double due = timing == SurfaceTouchTiming.Aligned ? now - touch.StateAge + delay : now;
            return Math.Max(due, _queuedBeginDue[touch.Slot]);
        }

        private void Enqueue(byte kind, in ContactTouch touch, double due, StreamEndReason reason)
        {
            if (_pendingCount == MaximumPending)
            {
                // The stream ends by its longest life instead.
                return;
            }
            ref Pending entry = ref _pending[_pendingCount++];
            entry.Kind = kind;
            entry.Slot = touch.Slot;
            entry.Sequence = touch.Sequence;
            entry.Due = due;
            entry.Reason = reason;
            CopyNow(ref entry.Touch, touch);
        }

        /// <summary>The state of <paramref name="touch"/> (depth, slide, part speed), in the world.</summary>
        private void CopyNow(ref ContactTouch into, in ContactTouch touch)
        {
            ContactTouch world = _listening != null ? _listening.TouchToWorld(touch) : touch;
            into.Depth = world.Depth;
            into.SlideSpeed = world.SlideSpeed;
            into.PartSpeed = world.PartSpeed;
        }

        private void Write(in Pending entry, double now, double frameStart)
        {
            double offset = Math.Max(entry.Due, frameStart) - now;
            int slot = entry.Slot;
            switch (entry.Kind)
            {
                case BeginEvent:
                {
                    if (entry.Due < frameStart && timing == SurfaceTouchTiming.Aligned)
                        Late++;
                    if (IsLiveSlot(slot))
                    {
                        // The slot's last touch has not ended yet (its end comes later in this
                        // snapshot's order, or was dropped): it ends where this one begins.
                        _writer.End(_streams[slot], StreamEndReason.Released, offset);
                        Ended++;
                        RemoveLive(IndexOfLive(slot));
                    }
                    StreamId id = _writer.Begin(offset);
                    if (!id.IsValid)
                    {
                        Refused++;
                        return;
                    }
                    ref readonly ContactTouch touch = ref entry.Touch;
                    float speed = Mathf.Sqrt(touch.ApproachSpeed * touch.ApproachSpeed + touch.GrazeSpeed * touch.GrazeSpeed);
                    SetId(id, _set, touch.Group < 0 ? 0 : touch.Group);
                    SetId(id, _sphere, slot);
                    Set(id, _point, touch.Point);
                    Set(id, _normal, touch.Normal);
                    Set(id, _place, entry.Place);
                    Set(id, _incidence, speed > 1e-6f ? touch.ApproachSpeed / speed : 0f);
                    Set(id, _approach, touch.ApproachSpeed);
                    Set(id, _graze, touch.GrazeSpeed);
                    Set(id, _surfaceSpeed, touch.SurfaceSpeed);
                    Set(id, _mass, touch.Mass);
                    Set(id, _momentum, touch.Momentum);
                    Set(id, _impulse, Mathf.Abs(touch.Impulse));
                    Set(id, _radius, touch.Radius);
                    Set(id, _softness, touch.Softness);
                    Set(id, _bounciness, touch.Bounciness);
                    if (_colour.IsValid) _writer.Set(id, _colour, touch.Colour);
                    Set(id, _depth, touch.Depth);
                    Set(id, _slide, touch.SlideSpeed);
                    Set(id, _pitch, entry.Pitch);
                    _streams[slot] = id;
                    _streamSequence[slot] = entry.Sequence;
                    _streamBegin[slot] = now + offset;
                    _live[_liveCount++] = slot;
                    Begun++;
                    break;
                }
                case ChangeEvent:
                    if (!IsLiveSlot(slot) || _streamSequence[slot] != entry.Sequence) return;
                    Set(_streams[slot], _depth, entry.Touch.Depth);
                    Set(_streams[slot], _slide, entry.Touch.SlideSpeed);
                    break;
                default:
                    if (!IsLiveSlot(slot) || _streamSequence[slot] != entry.Sequence) return;
                    Set(_streams[slot], _depth, entry.Touch.Depth);
                    Set(_streams[slot], _slide, entry.Touch.SlideSpeed);
                    Set(_streams[slot], _part, entry.Touch.PartSpeed);
                    _writer.End(_streams[slot], entry.Reason, offset);
                    Ended++;
                    RemoveLive(IndexOfLive(slot));
                    break;
            }
        }

        /// <summary>A rest point over the surface's rest bounds, each axis from −1 to 1.</summary>
        public static Vector3 PlaceOf(ContactSurface surface, Vector3 restPoint)
        {
            if (surface == null) return Vector3.zero;
            Bounds bounds = surface.RestBounds;
            Vector3 extents = bounds.extents;
            Vector3 d = restPoint - bounds.center;
            return new Vector3(
                extents.x > 1e-6f ? Mathf.Clamp(d.x / extents.x, -1f, 1f) : 0f,
                extents.y > 1e-6f ? Mathf.Clamp(d.y / extents.y, -1f, 1f) : 0f,
                extents.z > 1e-6f ? Mathf.Clamp(d.z / extents.z, -1f, 1f) : 0f);
        }

        private bool IsLiveSlot(int slot)
        {
            if (!_streams[slot].IsValid) return false;
            return IndexOfLive(slot) >= 0;
        }

        private int IndexOfLive(int slot)
        {
            for (int i = 0; i < _liveCount; i++)
                if (_live[i] == slot)
                    return i;
            return -1;
        }

        private void RemoveLive(int index)
        {
            if (index < 0) return;
            int slot = _live[index];
            _streams[slot] = StreamId.None;
            _live[index] = _live[--_liveCount];
        }

        private void Set(StreamId id, ChannelFieldHandle field, float value)
        {
            if (field.IsValid) _writer.Set(id, field, value);
        }

        private void Set(StreamId id, ChannelFieldHandle field, Vector3 value)
        {
            if (field.IsValid) _writer.Set(id, field, value);
        }

        private void SetId(StreamId id, ChannelFieldHandle field, int value)
        {
            if (field.IsValid) _writer.SetId(id, field, value);
        }

        /// <summary>Registers on the surface named, or found above; the last one is left.</summary>
        private void Listen()
        {
            ContactSurface target = isActiveAndEnabled ? Surface : null;
            if (target == _listening) return;
            if (_listening != null)
            {
                _listening.RemoveTouchListener(this);
                ClearStreams(StreamEndReason.SourceLost);
            }
            _listening = target;
            if (_listening != null)
                _listening.AddTouchListener(this);
            RefreshProblem();
        }

        /// <summary>Resolves the channel if anything changed; false while there is none to write to.</summary>
        private bool Bind()
        {
            if (_binding.Refresh(this, channelName))
            {
                // A new channel: the streams on the old one end, and what waits is forgotten.
                _writer.Release(StreamEndReason.SourceLost);
                ForgetAll();
                ControlChannel channel = _binding.Channel;
                ChannelSchema schema = channel?.Schema;
                bool ours = schema != null && schema.Name == SurfaceTouchSchema.Name;
                _writer = ours ? channel.CreateWriter(this) : default;
                _set = Handle(schema, SurfaceTouchSchema.Fields.Set, ChannelFieldType.Id);
                _sphere = Handle(schema, SurfaceTouchSchema.Fields.Sphere, ChannelFieldType.Id);
                _point = Handle(schema, SurfaceTouchSchema.Fields.Point, ChannelFieldType.Vector3);
                _normal = Handle(schema, SurfaceTouchSchema.Fields.Normal, ChannelFieldType.Vector3);
                _place = Handle(schema, SurfaceTouchSchema.Fields.Place, ChannelFieldType.Vector3);
                _incidence = Handle(schema, SurfaceTouchSchema.Fields.Incidence, ChannelFieldType.Float);
                _approach = Handle(schema, SurfaceTouchSchema.Fields.ApproachSpeed, ChannelFieldType.Float);
                _graze = Handle(schema, SurfaceTouchSchema.Fields.GrazeSpeed, ChannelFieldType.Float);
                _surfaceSpeed = Handle(schema, SurfaceTouchSchema.Fields.SurfaceSpeed, ChannelFieldType.Float);
                _mass = Handle(schema, SurfaceTouchSchema.Fields.Mass, ChannelFieldType.Float);
                _momentum = Handle(schema, SurfaceTouchSchema.Fields.Momentum, ChannelFieldType.Float);
                _impulse = Handle(schema, SurfaceTouchSchema.Fields.Impulse, ChannelFieldType.Float);
                _radius = Handle(schema, SurfaceTouchSchema.Fields.Radius, ChannelFieldType.Float);
                _softness = Handle(schema, SurfaceTouchSchema.Fields.Softness, ChannelFieldType.Float);
                _bounciness = Handle(schema, SurfaceTouchSchema.Fields.Bounciness, ChannelFieldType.Float);
                _colour = Handle(schema, SurfaceTouchSchema.Fields.Colour, ChannelFieldType.Color);
                _depth = Handle(schema, SurfaceTouchSchema.Fields.Depth, ChannelFieldType.Float);
                _slide = Handle(schema, SurfaceTouchSchema.Fields.SlideSpeed, ChannelFieldType.Float);
                _part = Handle(schema, SurfaceTouchSchema.Fields.PartSpeed, ChannelFieldType.Float);
                _pitch = Handle(schema, SurfaceTouchSchema.Fields.Pitch, ChannelFieldType.Float);
                RefreshProblem();
            }
            return _writer.IsValid && _listening != null;
        }

        private static ChannelFieldHandle Handle(ChannelSchema schema, string field, ChannelFieldType type) =>
            schema != null && schema.TryGetHandle(field, type, out ChannelFieldHandle handle) ? handle : default;

        private void RefreshProblem()
        {
            ControlChannel channel = _binding.Channel;
            if (_listening == null)
                _problem = "No contact surface: name one, or put this on or below one.";
            else if (channel != null && channel.Schema.Name != SurfaceTouchSchema.Name)
                _problem = $"Channel '{channel.Name}' has the schema '{channel.Schema.Name}'; a surface touch source writes '{SurfaceTouchSchema.Name}'.";
            else
                _problem = null;
            string problem = Problem;
            if (problem == _reported) return;
            _reported = problem;
            if (problem != null)
                Debug.LogWarning($"{name}: {problem}", this);
        }

        private void ClearStreams(StreamEndReason reason)
        {
            for (int i = 0; i < _liveCount; i++)
            {
                _writer.End(_streams[_live[i]], reason);
                _streams[_live[i]] = StreamId.None;
                Ended++;
            }
            _liveCount = 0;
            ForgetAll();
        }

        private void ForgetAll()
        {
            for (int i = 0; i < _liveCount; i++)
                _streams[_live[i]] = StreamId.None;
            _liveCount = 0;
            _pendingCount = 0;
            Array.Clear(_queuedSequence, 0, _queuedSequence.Length);
            _hasLastNow = false;
        }

        private void OnEnable()
        {
            SurfaceTouchSchema.EnsureRegistered();
            Listen();
        }

        private void OnDisable()
        {
            if (_listening != null)
            {
                _listening.RemoveTouchListener(this);
                _listening = null;
            }
            ClearStreams(StreamEndReason.SourceLost);
            _writer.Release(StreamEndReason.SourceLost);
            _writer = default;
            _binding.Clear();
            _reported = null;
        }

        private void OnValidate()
        {
            delay = Mathf.Max(0f, delay);
            smallestImpulse = Mathf.Max(0f, smallestImpulse);
            longestLife = Mathf.Max(0f, longestLife);
            if (isActiveAndEnabled && surface != _listening && surface != null)
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.delayCall += () => { if (this != null && isActiveAndEnabled) Listen(); };
#endif
            }
        }

        private void Update()
        {
            if (Application.isPlaying)
                Tick();
        }
    }
}
