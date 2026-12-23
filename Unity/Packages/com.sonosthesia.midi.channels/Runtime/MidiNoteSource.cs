using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Midi.Channels
{
    /// <summary>
    /// Decodes the notes of a MIDI input and writes them to a control channel (Design §6): a
    /// stream begins at each note-on, at the time of its message within the frame, its fields
    /// follow the note, and it ends with the note. The channel's schema should be <c>note</c> or
    /// extend it; a field it lacks is not written. An interruption of the input ends the streams
    /// with <see cref="StreamEndReason.SourceLost"/>. It reads in <c>Update</c>, before the hub
    /// steps; a test calls <see cref="Tick"/>. Allocates nothing per message.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Note Source")]
    public sealed class MidiNoteSource : ChannelSource, IMidiNoteListener
    {
        public MidiNoteSource() : base("notes") { }

        /// <summary>Notes followed at once; a note beyond it gets no stream and is counted.</summary>
        public const int MaximumStreams = 256;

        [Tooltip("The MIDI input; if none, the first on this object or above it.")]
        [SerializeField] private MidiInputComponent input;

        [Tooltip("Plain MIDI or MPE, the zones and the bend ranges.")]
        [SerializeField] private MidiNoteDecoderSettings decoding = MidiNoteDecoderSettings.Plain;

        private ChannelFieldHandle _pitch, _velocity, _bend, _pressure, _slide, _channel, _release;
        private MidiNoteDecoder _decoder;
        [NonSerialized] private MidiInputComponent _input;
        [NonSerialized] private long _seenInterruptions;
        [NonSerialized] private double _offset;
        private readonly int[] _noteIds = new int[MaximumStreams];
        private readonly StreamId[] _streams = new StreamId[MaximumStreams];
        [NonSerialized] private int _streamCount;

        public MidiNoteDecoderSettings Decoding => decoding;
        public MidiNoteDecoder Decoder => _decoder ??= new MidiNoteDecoder(decoding);
        public MidiInputComponent Input => MidiInputComponent.Find(this, input);
        public override string Problem => MidiNoteSchema.Problem ?? base.Problem;
        public override string Status => $"{MessagesRead} messages read; {_streamCount} notes now; {NotFollowed} not followed.";

        /// <summary>Streams followed now.</summary>
        public int StreamCount => _streamCount;

        /// <summary>Notes that got no stream: more than <see cref="MaximumStreams"/> at once.</summary>
        public long NotFollowed { get; private set; }

        /// <summary>Messages read since the component was made.</summary>
        public long MessagesRead { get; private set; }

        /// <summary>The stream of a note of the decoder, or none.</summary>
        public StreamId StreamOf(int noteId)
        {
            int index = IndexOf(noteId);
            return index < 0 ? StreamId.None : _streams[index];
        }

        /// <summary>Sets the source up; for builders and tests.</summary>
        public void Configure(string channel, MidiInputComponent source, MidiNoteDecoderSettings settings)
        {
            SetChannel(channel);
            input = source;
            decoding = settings;
            Decoder.Configure(settings);
            _input = null;
        }

        /// <summary>Reads the input's messages of this frame into the channel. Called from <c>Update</c> in Play Mode.</summary>
        public void Tick()
        {
            if (!isActiveAndEnabled) return;
            MidiNoteSchema.EnsureRegistered();
            if (!Bind()) return;
            MidiInputComponent source = Input;
            if (source == null)
            {
                SetProblem("No MIDI input: name one, or put one on this object or above it.");
                return;
            }
            SetProblem(null);
            MidiNoteDecoder decoder = Decoder;
            ReadOnlySpan<TimedMidiMessage> messages = source.Messages;
            long interruptions = source.Interruptions;
            long now = source.Clock.Now;
            if (source != _input)
            {
                // A new input: what the last one left sounding ends now.
                if (_input != null) decoder.Interrupt(now, this);
                _input = source;
                _seenInterruptions = interruptions;
            }
            else if (interruptions != _seenInterruptions)
            {
                _seenInterruptions = interruptions;
                _offset = 0;
                decoder.Interrupt(now, this);
            }
            for (int i = 0; i < messages.Length; i++)
            {
                _offset = OffsetOf(messages[i].Time, now);
                decoder.Process(messages[i], this);
            }
            MessagesRead += messages.Length;
            _offset = 0;
        }

        /// <summary>Seconds from now to a message's time on the input's clock: at most 0, and 0 for a time more than a second old (another clock).</summary>
        public static double OffsetOf(long time, long now)
        {
            double offset = (time - now) * 1e-6;
            if (offset < -1.0) return 0.0;
            return Math.Min(0.0, offset);
        }

        // ------------------------------------------------------------------ IMidiNoteListener

        void IMidiNoteListener.OnNoteBegin(in MidiNote note)
        {
            if (_streamCount == MaximumStreams)
            {
                NotFollowed++;
                return;
            }
            StreamId id = Writer.Begin(_offset);
            if (!id.IsValid) return;
            _noteIds[_streamCount] = note.Id;
            _streams[_streamCount] = id;
            _streamCount++;
            Set(id, _pitch, note.Key);
            Set(id, _velocity, note.Velocity);
            Set(id, _bend, note.Bend);
            Set(id, _pressure, note.Pressure);
            Set(id, _slide, note.Slide);
            Set(id, _channel, note.Channel + 1);
        }

        void IMidiNoteListener.OnNoteChange(in MidiNote note, MidiNoteChange changed)
        {
            int index = IndexOf(note.Id);
            if (index < 0) return;
            StreamId id = _streams[index];
            if ((changed & MidiNoteChange.Bend) != 0) Set(id, _bend, note.Bend);
            if ((changed & MidiNoteChange.Pressure) != 0) Set(id, _pressure, note.Pressure);
            if ((changed & MidiNoteChange.Slide) != 0) Set(id, _slide, note.Slide);
        }

        void IMidiNoteListener.OnNoteEnd(in MidiNote note, MidiNoteEndReason reason)
        {
            int index = IndexOf(note.Id);
            if (index < 0) return;
            StreamId id = _streams[index];
            _streamCount--;
            _noteIds[index] = _noteIds[_streamCount];
            _streams[index] = _streams[_streamCount];
            Set(id, _release, note.ReleaseVelocity);
            Writer.End(id, ReasonOf(reason), _offset);
        }

        void IMidiNoteListener.OnControl(int channel, int controller, int value, long time) { }

        public static StreamEndReason ReasonOf(MidiNoteEndReason reason) => reason switch
        {
            MidiNoteEndReason.Released => StreamEndReason.Released,
            MidiNoteEndReason.AllNotesOff => StreamEndReason.Killed,
            MidiNoteEndReason.Reconfigured => StreamEndReason.Killed,
            MidiNoteEndReason.Interrupted => StreamEndReason.SourceLost,
            _ => StreamEndReason.Reset
        };

        // ------------------------------------------------------------------

        private void Set(StreamId id, ChannelFieldHandle field, float value)
        {
            if (field.IsValid) Writer.Set(id, field, value);
        }

        private int IndexOf(int noteId)
        {
            for (int i = 0; i < _streamCount; i++)
                if (_noteIds[i] == noteId)
                    return i;
            return -1;
        }

        // The notes held on the old channel are forgotten.
        protected override void OnStreamsReleased(StreamEndReason reason)
        {
            _decoder?.EndAll(0, MidiNoteEndReason.Reset, null);
            _streamCount = 0;
        }

        protected override void OnChannelChanged(ChannelSchema schema)
        {
            _pitch = NumberField(MidiNoteSchema.Fields.Pitch);
            _velocity = NumberField(MidiNoteSchema.Fields.Velocity);
            _bend = NumberField(MidiNoteSchema.Fields.Bend);
            _pressure = NumberField(MidiNoteSchema.Fields.Pressure);
            _slide = NumberField(MidiNoteSchema.Fields.Slide);
            _channel = NumberField(MidiNoteSchema.Fields.Channel);
            _release = NumberField(MidiNoteSchema.Fields.ReleaseVelocity);
        }

        private void OnEnable()
        {
            MidiNoteSchema.EnsureRegistered();
            _decoder ??= new MidiNoteDecoder(decoding);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _input = null;
        }

        private void OnValidate()
        {
            if (_decoder != null && !_decoder.Settings.Equals(decoding.Sanitised()))
                _decoder.Configure(decoding);
        }

        private void Update()
        {
            if (Application.isPlaying)
                Tick();
        }
    }
}
