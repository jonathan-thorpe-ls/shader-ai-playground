using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Midi.Channels
{
    /// <summary>
    /// Reads a control channel and plays each stream as a note to a MIDI output (Design §6), as
    /// plain MIDI or as MPE with a member channel per stream: the note begins with the stream, its
    /// expression follows the stream's fields at each step, and it ends with the stream. Fields
    /// are found by name, so a channel need not have the <c>note</c> schema: a channel without a
    /// velocity field plays at <see cref="DefaultVelocity"/>, one without pitch plays nothing.
    /// It acts in the hub's step, as a listener. Disabling it ends every note it started.
    /// Allocates nothing per stream.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Note Output")]
    public sealed class MidiNoteOutput : MonoBehaviour, IChannelListener
    {
        [Tooltip("The channel whose streams are played.")]
        [SerializeField] private string channelName = "notes";

        [Tooltip("The MIDI output; if none, the first on this object or above it.")]
        [SerializeField] private MidiOutputComponent output;

        [Tooltip("Plain MIDI on one channel, or MPE with a member channel per note.")]
        [SerializeField] private MidiNoteEncoderSettings encoding = MidiNoteEncoderSettings.Mpe;

        [Tooltip("The fields read, by name. An empty or missing field reads as its default.")]
        [SerializeField] private string pitchField = MidiNoteSchema.Fields.Pitch;
        [SerializeField] private string velocityField = MidiNoteSchema.Fields.Velocity;
        [SerializeField] private string bendField = MidiNoteSchema.Fields.Bend;
        [SerializeField] private string pressureField = MidiNoteSchema.Fields.Pressure;
        [SerializeField] private string slideField = MidiNoteSchema.Fields.Slide;
        [SerializeField] private string releaseVelocityField = MidiNoteSchema.Fields.ReleaseVelocity;

        [Tooltip("The velocity of a note when the channel has no velocity field.")]
        [Range(0, 1)] [SerializeField] private float defaultVelocity = 0.8f;

        private readonly ChannelBinding _binding = new();
        private ControlChannel _channel;
        private ChannelFieldHandle _pitch, _velocity, _bend, _pressure, _slide, _release;
        private int[] _handles = Array.Empty<int>();
        private MidiNoteEncoder _encoder;
        private IMidiOutput _sentTo;

        public string ChannelName => channelName;
        public ControlChannel Channel => _channel;
        public MidiNoteEncoderSettings Encoding => encoding;
        public MidiNoteEncoder Encoder => _encoder ??= new MidiNoteEncoder(encoding);
        public float DefaultVelocity => defaultVelocity;

        /// <summary>An output given in code, used before the component's own (tests, Link).</summary>
        public IMidiOutput OutputOverride { get; set; }

        public IMidiOutput Output => OutputOverride ?? MidiOutputComponent.Find(this, output);

        public string Problem
        {
            get
            {
                if (_binding.Problem != null) return _binding.Problem;
                if (_channel != null && !_pitch.IsValid) return $"Channel '{_channel.Name}' has no float field '{pitchField}': no note is played.";
                if (Output == null) return "No MIDI output: name one, or put one on this object or above it.";
                return null;
            }
        }

        /// <summary>Notes begun since the component was made.</summary>
        public long NotesBegun { get; private set; }

        /// <summary>Sets the output up; for builders and tests.</summary>
        public void Configure(string channel, MidiOutputComponent destination, MidiNoteEncoderSettings settings)
        {
            Detach();
            channelName = channel;
            output = destination;
            encoding = settings;
            Encoder.Configure(settings);
            _binding.Clear();
            if (isActiveAndEnabled) Refresh();
        }

        /// <summary>Names the fields read; null keeps a field as it is.</summary>
        public void ConfigureFields(string pitch = null, string velocity = null, string bend = null, string pressure = null,
            string slide = null, string releaseVelocity = null, float? velocityWhenMissing = null)
        {
            pitchField = pitch ?? pitchField;
            velocityField = velocity ?? velocityField;
            bendField = bend ?? bendField;
            pressureField = pressure ?? pressureField;
            slideField = slide ?? slideField;
            releaseVelocityField = releaseVelocity ?? releaseVelocityField;
            if (velocityWhenMissing.HasValue) defaultVelocity = velocityWhenMissing.Value;
            ResolveFields();
        }

        /// <summary>Resolves the channel again if a hub changed, and follows it. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            MidiNoteSchema.EnsureRegistered();
            _binding.Refresh(this, channelName);
            if (!ReferenceEquals(_binding.Channel, _channel))
            {
                Detach();
                Attach(_binding.Channel);
            }
        }

        /// <summary>Ends every note it started, now.</summary>
        public void EndAll()
        {
            IMidiOutput destination = _sentTo ?? Output;
            Encoder.EndAll(destination != null ? destination.Clock.Now : 0, destination);
            Array.Clear(_handles, 0, _handles.Length);
        }

        private void Attach(ControlChannel channel)
        {
            if (channel == null) return;
            _channel = channel;
            Grow(channel.Capacity);
            ResolveFields();
            channel.AddListener(this);
            // Take up the streams in flight.
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                StreamView view = channel.View(active[i]);
                if (view.IsLive) Begin(view);
            }
        }

        private void Detach()
        {
            if (_channel == null) return;
            _channel.RemoveListener(this);
            EndAll();
            _channel = null;
        }

        private void ResolveFields()
        {
            ChannelSchema schema = _channel?.Schema;
            _pitch = Handle(schema, pitchField);
            _velocity = Handle(schema, velocityField);
            _bend = Handle(schema, bendField);
            _pressure = Handle(schema, pressureField);
            _slide = Handle(schema, slideField);
            _release = Handle(schema, releaseVelocityField);
        }

        private static ChannelFieldHandle Handle(ChannelSchema schema, string field) =>
            schema != null && !string.IsNullOrWhiteSpace(field) &&
            schema.TryGetHandle(field.Trim(), ChannelFieldType.Float, out ChannelFieldHandle handle)
                ? handle
                : default;

        private void Grow(int capacity)
        {
            if (_handles.Length < capacity)
                Array.Resize(ref _handles, capacity);
        }

        private MidiNoteValues ValuesOf(in StreamView view) => new()
        {
            Pitch = view.GetFloat(_pitch),
            Velocity = _velocity.IsValid ? view.GetFloat(_velocity) : defaultVelocity,
            Bend = view.GetFloat(_bend),
            Pressure = view.GetFloat(_pressure),
            Slide = view.GetFloat(_slide),
        };

        /// <summary>A time of the channel's clock on the output's clock.</summary>
        private static long OutputTime(IMidiOutput destination, ControlChannel channel, double time) =>
            destination.Clock.Now + (long)Math.Round(Math.Min(0.0, time - channel.FrameTime) * 1e6);

        private void Begin(in StreamView view)
        {
            if (!_pitch.IsValid) return;
            IMidiOutput destination = Output;
            if (destination == null) return;
            _sentTo = destination;
            Grow(view.Strand + 1);
            int handle = Encoder.Begin(ValuesOf(view), OutputTime(destination, _channel, view.BeginTime), destination);
            _handles[view.Strand] = handle;
            if (handle > 0) NotesBegun++;
        }

        // ------------------------------------------------------------------ IChannelListener

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity)
        {
            if (channel == _channel) Grow(capacity);
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (channel == _channel) Begin(channel.View(strand));
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (channel != _channel || strand >= _handles.Length) return;
            int handle = _handles[strand];
            _handles[strand] = 0;
            if (handle <= 0) return;
            IMidiOutput destination = _sentTo ?? Output;
            StreamView view = channel.View(strand);
            float release = _release.IsValid ? view.GetFloat(_release) : 0.5f;
            Encoder.End(handle, release, destination != null ? OutputTime(destination, channel, view.EndTime) : 0, destination);
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand) { }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel) return;
            IMidiOutput destination = _sentTo ?? Output;
            if (destination == null) return;
            long now = destination.Clock.Now;
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                int strand = active[i];
                if (strand >= _handles.Length || _handles[strand] <= 0) continue;
                StreamView view = channel.View(strand);
                if (!view.IsLive) continue;
                Encoder.Change(_handles[strand], ValuesOf(view), now, destination);
            }
        }

        // ------------------------------------------------------------------ Unity

        private void OnEnable()
        {
            MidiNoteSchema.EnsureRegistered();
            _encoder ??= new MidiNoteEncoder(encoding);
            Refresh();
        }

        private void OnDisable()
        {
            Detach();
            _binding.Clear();
        }

        private void Update()
        {
            Refresh();
        }
    }
}
