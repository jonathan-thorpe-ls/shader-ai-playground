using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>What became of a gesture stream's note (Design §8).</summary>
    public enum GestureNoteState : byte
    {
        None,
        /// <summary>Begun with its shape; the changing fields are streamed.</summary>
        Sounding,
        /// <summary>Ended normally (released, timed out, gated): released with the shape <c>lift</c> gives.</summary>
        Releasing,
        /// <summary>Ended by a steal, a kill, a lost source or a reset: cut with the shortest release.</summary>
        Cut,
        /// <summary>The instrument stole the voice, or it fell silent, while the stream lived: nothing more is sent.</summary>
        Forgotten,
        /// <summary>No note: no audio instance, or the instrument refused it.</summary>
        NotPlayed,
    }

    /// <summary>
    /// Plays each stream of a gesture channel as a note of a note instrument (Design §8): at the
    /// begin a note-on at the stream's time, with the velocity <c>energy</c> gives and the offsets
    /// of every row of the response, in force from its first sample; each step the rows of the
    /// changing fields, streamed; at the end the rows of <c>lift</c>, then the note-off, in one
    /// frame. A stream that was stolen, killed or lost is cut with the shortest release. It acts
    /// in the hub's step, as a listener. Allocates nothing per stream or per step.
    /// <para>
    /// A strand is a voice. When the instrument steals one or it falls silent while its stream
    /// lives, the stream's voice is forgotten. At an end the strand's tail is lengthened to the
    /// note's release, so it lasts as long as the sound.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Instrument/Gesture Voices")]
    public sealed class GestureVoices : MonoBehaviour, IChannelListener
    {
        /// <summary>The release offset of a cut note: the shortest the engine allows (2^−6 of the patch's).</summary>
        public const float CutRelease = -6f;

        private struct Strand
        {
            public StreamId Stream;
            public int Voice;
            public GestureNoteState State;
            public int BegunStep;
        }

        private struct CompiledRow
        {
            public GestureResponseRow Row;
            public int Destination; // index into _destinations
        }

        [Tooltip("The gesture channel whose streams are played.")]
        [SerializeField] private string channelName = "gestures";

        [Tooltip("The note instrument played.")]
        [SerializeField] private NoteSynthGeneratorBase synth;

        [Tooltip("What each gesture field does to the instrument.")]
        [SerializeField] private GestureResponse response;

        [Tooltip("Ramp: a changing value is heard one frame late, smoothly. Predict: no delay, an overshoot on a sudden change (Sound Design §10.25).")]
        [SerializeField] private StreamMode streamMode = StreamMode.Ramp;

        private readonly ChannelBinding _binding = new();
        private ControlChannel _channel;
        private readonly ChannelFieldHandle[] _fields = new ChannelFieldHandle[GestureSchema.FieldCount];
        private readonly int[] _components = new int[GestureSchema.FieldCount];
        private Strand[] _strands = Array.Empty<Strand>();
        [NonSerialized] private float[] _fixedSums = Array.Empty<float>();
        [NonSerialized] private float[] _last = Array.Empty<float>();
        [NonSerialized] private int[] _destinations = Array.Empty<int>();
        [NonSerialized] private bool[] _streamed = Array.Empty<bool>();
        private CompiledRow[] _fixedRows = Array.Empty<CompiledRow>();
        private CompiledRow[] _changingRows = Array.Empty<CompiledRow>();
        private CompiledRow[] _finalRows = Array.Empty<CompiledRow>();
        [NonSerialized] private float[] _scratch = Array.Empty<float>();
        private VoiceOffset[] _offsets = Array.Empty<VoiceOffset>();
        [NonSerialized] private int _releaseDestination = -1;
        [NonSerialized] private int _compiledVersion = int.MinValue;
        [NonSerialized] private GestureResponse _compiledFor;
        [NonSerialized] private float _envelopeSeconds;
        private IGestureVoiceTarget _target;
        private SynthVoiceTarget _synthTarget;
        [NonSerialized] private int _lastStep = -1;
        [NonSerialized] private double _lastStepTime = double.NaN;
        private readonly List<string> _problems = new();

        public string ChannelName => channelName;
        public ControlChannel Channel => _channel;
        public NoteSynthGeneratorBase Synth => synth;
        public GestureResponse Response => response;

        /// <summary>A target given in code (tests, the offline harness), used before the synth.</summary>
        public IGestureVoiceTarget TargetOverride
        {
            get => _target;
            set => _target = value;
        }

        public IGestureVoiceTarget Target
        {
            get
            {
                if (_target != null) return _target;
                if (synth == null) return null;
                if (_synthTarget == null || _synthTarget.Synth != synth) _synthTarget = new SynthVoiceTarget(synth);
                _synthTarget.Mode = streamMode;
                return _synthTarget;
            }
        }

        public StreamMode StreamMode
        {
            get => streamMode;
            set
            {
                streamMode = value;
                if (_synthTarget != null) _synthTarget.Mode = value;
            }
        }

        public long NotesBegun { get; private set; }
        public long NotesNotPlayed { get; private set; }
        public long NotesCut { get; private set; }
        public long VoicesForgotten { get; private set; }

        public IReadOnlyList<string> Problems
        {
            get
            {
                _problems.Clear();
                if (_binding.Problem != null) _problems.Add(_binding.Problem);
                if (response == null) _problems.Add("No gesture response: notes play the patch as it is, at the velocity of a neutral gesture.");
                else _problems.AddRange(response.Check());
                if (_target == null && synth == null) _problems.Add("No synth to play.");
                return _problems;
            }
        }

        /// <summary>Sets the consumer up; for builders and tests.</summary>
        public void Configure(string channel, NoteSynthGeneratorBase instrument, GestureResponse gestureResponse, StreamMode mode = StreamMode.Ramp)
        {
            Detach();
            channelName = channel;
            synth = instrument;
            response = gestureResponse;
            streamMode = mode;
            _binding.Clear();
            _compiledVersion = int.MinValue;
            if (isActiveAndEnabled) Refresh();
        }

        /// <summary>Plays another response from the next note on; its patch is applied to the synth if asked.</summary>
        public void SetResponse(GestureResponse gestureResponse, bool applyPatch)
        {
            response = gestureResponse;
            _compiledVersion = int.MinValue;
            if (applyPatch && synth != null && response != null && response.Patch != null)
                synth.ApplyPatch(response.Patch.Clone());
        }

        /// <summary>The note state of a strand, for tests and overlays.</summary>
        public GestureNoteState StateOf(int strand) => strand >= 0 && strand < _strands.Length ? _strands[strand].State : GestureNoteState.None;

        /// <summary>The voice of a strand's note, or −1.</summary>
        public int VoiceOf(int strand) => strand >= 0 && strand < _strands.Length && _strands[strand].State != GestureNoteState.None ? _strands[strand].Voice : -1;

        /// <summary>Resolves the channel again if a hub changed, and follows it. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            GestureSchema.EnsureRegistered();
            _binding.Refresh(this, channelName);
            if (!ReferenceEquals(_binding.Channel, _channel))
            {
                Detach();
                Attach(_binding.Channel);
            }
        }

        private void Attach(ControlChannel channel)
        {
            if (channel == null) return;
            _channel = channel;
            GestureSchema.Resolve(channel.Schema, _fields, _components);
            Grow(channel.Capacity);
            _lastStep = channel.StepCount;
            _lastStepTime = channel.FrameTime;
            channel.AddListener(this);
        }

        private void Detach()
        {
            if (_channel == null) return;
            _channel.RemoveListener(this);
            EndAll();
            _channel = null;
        }

        /// <summary>Releases every note it plays, now.</summary>
        public void EndAll()
        {
            IGestureVoiceTarget target = Target;
            for (int s = 0; s < _strands.Length; s++)
            {
                ref Strand strand = ref _strands[s];
                if (strand.State == GestureNoteState.Sounding && target != null && strand.Voice >= 0)
                    target.NoteOff(_channel != null ? _channel.FrameTime : 0.0, strand.Voice, ReadOnlySpan<VoiceOffset>.Empty);
                strand = default;
            }
        }

        private void Grow(int capacity)
        {
            if (_strands.Length >= capacity) return;
            Array.Resize(ref _strands, capacity);
            Array.Resize(ref _fixedSums, capacity * Math.Max(1, _destinations.Length));
            Array.Resize(ref _last, capacity * Math.Max(1, _destinations.Length));
        }

        // ------------------------------------------------------------------ the response, compiled

        private void Compile()
        {
            int version = response != null ? response.Version : int.MinValue;
            if (version == _compiledVersion && ReferenceEquals(response, _compiledFor)) return;
            // Only when the response changes: allocates.
            _compiledVersion = version;
            _compiledFor = response;
            List<int> destinations = new();
            List<CompiledRow> fixedRows = new(), changing = new(), final = new();
            if (response != null)
            {
                foreach (GestureResponseRow row in response.Rows)
                {
                    if (row == null || row.field == GestureField.Pitch) continue;
                    int d = (int)row.destination;
                    if (d <= 0 || d >= WavetableParameters.DestinationCount) continue;
                    int index = destinations.IndexOf(d);
                    if (index < 0)
                    {
                        index = destinations.Count;
                        destinations.Add(d);
                    }
                    CompiledRow compiled = new() { Row = row, Destination = index };
                    switch (GestureSchema.ModeOf(row.field))
                    {
                        case ChannelFieldMode.Fixed: fixedRows.Add(compiled); break;
                        case ChannelFieldMode.Final: final.Add(compiled); break;
                        default: changing.Add(compiled); break;
                    }
                }
            }
            int release = (int)WavetableParameters.StageDestination(WavetableParameters.Envelopes - 1, StageFactor.Release);
            _releaseDestination = destinations.IndexOf(release);
            if (_releaseDestination < 0)
            {
                _releaseDestination = destinations.Count;
                destinations.Add(release);
            }
            _destinations = destinations.ToArray();
            _fixedRows = fixedRows.ToArray();
            _changingRows = changing.ToArray();
            _finalRows = final.ToArray();
            _streamed = new bool[_destinations.Length];
            foreach (CompiledRow row in _changingRows) _streamed[row.Destination] = true;
            _scratch = new float[_destinations.Length];
            _offsets = new VoiceOffset[_destinations.Length];
            int capacity = Math.Max(_strands.Length, 1);
            _fixedSums = new float[capacity * _destinations.Length];
            _last = new float[capacity * _destinations.Length];
            _envelopeSeconds = response != null ? response.AmplitudeEnvelopeSeconds() : 0f;
        }

        private float Field(in StreamView view, GestureField field) =>
            GestureSchema.Read(view, _fields[(int)field], _components[(int)field], field);

        private void Accumulate(CompiledRow[] rows, in StreamView view, Span<float> sums)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                GestureResponseRow row = rows[i].Row;
                sums[rows[i].Destination] += row.Offset(Field(view, row.field));
            }
        }

        // ------------------------------------------------------------------ the stream's life

        private void EnsureStep(ControlChannel channel, IGestureVoiceTarget target)
        {
            if (channel.StepCount == _lastStep) return;
            double previous = double.IsNaN(_lastStepTime) || _lastStepTime >= channel.FrameTime
                ? channel.FrameTime - (Time.deltaTime > 0f ? Time.deltaTime : 1.0 / 60.0)
                : _lastStepTime;
            _lastStep = channel.StepCount;
            _lastStepTime = channel.FrameTime;
            target.BeginStep(previous, channel.FrameTime);
            while (target.TryTakeLost(out int voice))
            {
                for (int s = 0; s < _strands.Length; s++)
                {
                    if (_strands[s].Voice != voice || _strands[s].State != GestureNoteState.Sounding) continue;
                    _strands[s].State = GestureNoteState.Forgotten;
                    VoicesForgotten++;
                }
            }
        }

        private void Begin(ControlChannel channel, int strandIndex)
        {
            IGestureVoiceTarget target = Target;
            Compile();
            Grow(strandIndex + 1);
            StreamView view = channel.View(strandIndex);
            ref Strand strand = ref _strands[strandIndex];
            strand = new Strand { Stream = view.Id, Voice = -1, State = GestureNoteState.NotPlayed, BegunStep = channel.StepCount };
            if (target == null) return;
            EnsureStep(channel, target);

            int count = _destinations.Length;
            Span<float> fixedSums = _fixedSums.AsSpan(strandIndex * count, count);
            Span<float> last = _last.AsSpan(strandIndex * count, count);
            fixedSums.Clear();
            Accumulate(_fixedRows, view, fixedSums);
            Span<float> sums = _scratch.AsSpan(0, count);
            fixedSums.CopyTo(sums);
            Accumulate(_changingRows, view, sums);
            sums.CopyTo(last);
            int n = 0;
            for (int d = 0; d < count; d++)
                if (sums[d] != 0f || _streamed[d])
                    _offsets[n++] = new VoiceOffset(_destinations[d], sums[d]);

            float pitch = Field(view, GestureField.Pitch);
            float energy = Field(view, GestureField.Energy);
            float velocity = response != null ? response.Velocity(energy) : 0.7f;
            int voice = target.NoteOn(view.BeginTime, pitch, velocity, _offsets.AsSpan(0, n));
            if (voice < 0)
            {
                NotesNotPlayed++;
                return;
            }
            strand.Voice = voice;
            strand.State = GestureNoteState.Sounding;
            NotesBegun++;
        }

        private void Stream(ControlChannel channel, int strandIndex, IGestureVoiceTarget target)
        {
            ref Strand strand = ref _strands[strandIndex];
            if (strand.State != GestureNoteState.Sounding || strand.BegunStep == channel.StepCount || _changingRows.Length == 0) return;
            StreamView view = channel.View(strandIndex);
            if (!view.IsLive || view.Id != strand.Stream) return;
            int count = _destinations.Length;
            Span<float> sums = _scratch.AsSpan(0, count);
            _fixedSums.AsSpan(strandIndex * count, count).CopyTo(sums);
            Accumulate(_changingRows, view, sums);
            Span<float> last = _last.AsSpan(strandIndex * count, count);
            for (int d = 0; d < count; d++)
            {
                if (!_streamed[d]) continue;
                last[d] = sums[d];
                target.Stream(strand.Voice, _destinations[d], sums[d]);
            }
        }

        private void End(ControlChannel channel, int strandIndex, StreamEndReason reason)
        {
            if (strandIndex >= _strands.Length) return;
            ref Strand strand = ref _strands[strandIndex];
            StreamView view = channel.View(strandIndex);
            if (strand.Stream != view.Id) return;
            IGestureVoiceTarget target = Target;
            bool sounding = strand.State == GestureNoteState.Sounding && strand.Voice >= 0 && target != null;
            if (!sounding)
            {
                if (strand.State == GestureNoteState.Sounding) strand.State = GestureNoteState.Cut;
                return;
            }
            EnsureStep(channel, target);
            int count = _destinations.Length;
            Span<float> last = _last.AsSpan(strandIndex * count, count);
            int n = 0;
            bool cut = reason is StreamEndReason.Stolen or StreamEndReason.Killed or StreamEndReason.SourceLost or StreamEndReason.Reset;
            float releaseOffset;
            if (cut)
            {
                releaseOffset = CutRelease;
                _offsets[n++] = new VoiceOffset(_destinations[_releaseDestination], CutRelease);
                strand.State = GestureNoteState.Cut;
                NotesCut++;
            }
            else
            {
                Span<float> sums = _scratch.AsSpan(0, count);
                // The changing fields' last values, then lift's rows.
                _fixedSums.AsSpan(strandIndex * count, count).CopyTo(sums);
                Accumulate(_changingRows, view, sums);
                Span<float> finals = stackalloc float[count];
                finals.Clear();
                Accumulate(_finalRows, view, finals);
                for (int d = 0; d < count; d++)
                {
                    bool touched = finals[d] != 0f || _streamed[d];
                    sums[d] += finals[d];
                    if (touched) _offsets[n++] = new VoiceOffset(_destinations[d], sums[d]);
                }
                releaseOffset = sums[_releaseDestination];
                strand.State = GestureNoteState.Releasing;
            }
            target.NoteOff(view.EndTime, strand.Voice, _offsets.AsSpan(0, n));

            // The strand stays as long as its sound (Design §8, the tail).
            if (_envelopeSeconds > 0f)
            {
                double seconds = Math.Min(60.0, _envelopeSeconds * Math.Pow(2.0, Math.Max(0f, releaseOffset)) + 0.1);
                double keep = view.EndTime + seconds - channel.FrameTime;
                if (keep > view.Tail) channel.ExtendTail(view.Id, keep);
            }
        }

        // ------------------------------------------------------------------ IChannelListener

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity)
        {
            if (channel != _channel) return;
            Compile();
            Grow(capacity);
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (channel == _channel) Begin(channel, strand);
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (channel == _channel) End(channel, strand, reason);
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand)
        {
            if (channel != _channel || strand >= _strands.Length) return;
            _strands[strand] = default;
        }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel) return;
            IGestureVoiceTarget target = Target;
            if (target == null) return;
            EnsureStep(channel, target);
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                int strand = active[i];
                if (strand < _strands.Length) Stream(channel, strand, target);
            }
        }

        // ------------------------------------------------------------------ Unity

        private void OnEnable()
        {
            GestureSchema.EnsureRegistered();
            Refresh();
        }

        private void OnDisable()
        {
            Detach();
            _binding.Clear();
        }

        private void OnValidate() => _compiledVersion = int.MinValue;

        private void Update() => Refresh();
    }
}
