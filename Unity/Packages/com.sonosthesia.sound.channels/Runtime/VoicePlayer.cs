using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>What became of a stream's voice.</summary>
    public enum SoundVoiceState : byte
    {
        None,
        /// <summary>Begun with its shape; the changing fields are streamed.</summary>
        Sounding,
        /// <summary>Ended normally (released, timed out, gated): released with the shape the final fields give.</summary>
        Releasing,
        /// <summary>Ended by a steal, a kill, a lost source or a reset: cut with the shortest release.</summary>
        Cut,
        /// <summary>The instrument stole the voice, or it fell silent, while the stream lived: nothing more is streamed.</summary>
        Forgotten,
        /// <summary>No voice: the instrument refused it, or the stream ended before there was an instrument.</summary>
        NotPlayed,
        /// <summary>Live, with no voice yet: the instrument has no audio yet, or the stream began before the player listened. It begins as soon as it can.</summary>
        Waiting,
    }

    /// <summary>
    /// Plays each stream of a voice channel (<see cref="SoundVoiceSchema"/>) as one voice of any
    /// synthesizer (Virtual Instrument Design §15): at the begin a note at the stream's time with every
    /// field in force from its first sample; each step the changing fields, streamed; at the end
    /// the final fields, then the note's end, in one frame. A stream that was stolen, killed or lost is
    /// cut with the shortest release. A stream that is held already when the player starts to listen, or
    /// before the synth has its audio, begins its voice as soon as it can, late. It acts in the hub's step, as a listener, and allocates
    /// nothing per stream or per step.
    /// <para>
    /// What a field moves is looked up by name on the patch of now, and again when the patch
    /// changes, voices that sound included. A field the patch or the instrument has nothing for is
    /// left out and named in <see cref="Lacks"/>.
    /// </para>
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Sound/Voice Player")]
    public sealed class VoicePlayer : MonoBehaviour, IChannelListener
    {
        /// <summary>The release offset of a cut voice: the shortest the engine allows (2^−6 of the patch's).</summary>
        public const float CutRelease = -6f;
        /// <summary>The voice destinations a channel's fields can reach together.</summary>
        public const int MaximumDestinations = 64;

        private struct Strand
        {
            public StreamId Stream;
            public int Voice;
            public SoundVoiceState State;
            public int BegunStep;
            /// <summary>One bit per destination that has been sent anything but 0: from then on it is sent every step.</summary>
            public ulong Moved;
            /// <summary>The patch changed: everything is sent once.</summary>
            public bool SendAll;
        }

        private struct Entry
        {
            public ChannelFieldHandle Field;
            public int Destination; // index into _destinations
            public SoundReach Reach;
        }

        [Tooltip("The voice channel whose streams are played: a hub row of schema 'soundVoice'.")]
        [SerializeField] private string channelName = "voices";

        [Tooltip("The synthesizer played: any note instrument, or the resonator.")]
        [SerializeField] private SynthHostBase synth;

        [Tooltip("Ramp: a changing value is heard one frame late, smoothly. Predict: no delay, an overshoot on a sudden change (Sound Design §10.25).")]
        [SerializeField] private StreamMode streamMode = StreamMode.Ramp;

        private readonly ChannelBinding _binding = new();
        private readonly SoundFieldReport _report = new();
        private readonly List<SoundReach> _found = new();
        private ControlChannel _channel;
        private ISoundTarget _sound;
        private IVoiceTarget _override;
        private Strand[] _strands = Array.Empty<Strand>();
        private Entry[] _fixed = Array.Empty<Entry>(), _changing = Array.Empty<Entry>(), _final = Array.Empty<Entry>();
        [NonSerialized] private int[] _destinations = Array.Empty<int>();
        [NonSerialized] private ulong _streamed, _always;
        [NonSerialized] private float[] _sums = Array.Empty<float>(), _finals = Array.Empty<float>();
        private VoiceOffset[] _offsets = Array.Empty<VoiceOffset>();
        private ChannelFieldHandle _pitch, _velocity;
        [NonSerialized] private int _releaseIndex = -1;
        [NonSerialized] private int _version;
        [NonSerialized] private bool _resolved;
        [NonSerialized] private int _lastStep = -1;
        [NonSerialized] private double _lastStepTime = double.NaN;

        public string ChannelName => channelName;
        public ControlChannel Channel => _channel;
        public SynthHostBase Synth => synth;

        /// <summary>What plays the voices in place of the synth (tests, offline renders); names are still those of the synth.</summary>
        public IVoiceTarget TargetOverride
        {
            get => _override;
            set => _override = value;
        }

        public StreamMode StreamMode
        {
            get => streamMode;
            set
            {
                streamMode = value;
                ApplyMode();
            }
        }

        public long VoicesBegun { get; private set; }
        public long VoicesNotPlayed { get; private set; }
        public long VoicesCut { get; private set; }
        public long VoicesForgotten { get; private set; }

        /// <summary>What keeps it from playing, and fields of the hub row that name nothing.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                Refresh();
                Resolve();
                return _report.Problems(_binding.Problem, synth, _sound, _override == null && _sound != null && _sound.Voices == null ? "has no voices: a chain of effects takes a shared channel." : null);
            }
        }

        /// <summary>The common fields that the instrument or its patch of now has nothing for. No error: they do nothing.</summary>
        public IReadOnlyList<string> Lacks
        {
            get
            {
                Refresh();
                Resolve();
                return _report.Lacks;
            }
        }

        /// <summary>Sets the player up; for builders and tests.</summary>
        public void Configure(string channel, SynthHostBase host, StreamMode mode = StreamMode.Ramp)
        {
            Detach();
            channelName = channel;
            synth = host;
            streamMode = mode;
            _binding.Clear();
            _resolved = false;
            if (isActiveAndEnabled) Refresh();
        }

        /// <summary>The state of a strand's voice, for tests and overlays.</summary>
        public SoundVoiceState StateOf(int strand) => strand >= 0 && strand < _strands.Length ? _strands[strand].State : SoundVoiceState.None;

        /// <summary>The instrument's identifier of a strand's voice, or −1.</summary>
        public int VoiceOf(int strand) => StateOf(strand) is SoundVoiceState.None or SoundVoiceState.Waiting ? -1 : _strands[strand].Voice;

        /// <summary>
        /// The instrument's identifier of the voice begun for a stream of another channel (its
        /// <see cref="StreamView.Parent"/>: the gesture a <see cref="SoundMap"/> made it from), or −1.
        /// </summary>
        public int VoiceOfParent(StreamId parent)
        {
            if (_channel == null || !parent.IsValid) return -1;
            foreach (int strand in _channel.ActiveStrands)
                if (_channel.View(strand).Parent == parent) return VoiceOf(strand);
            return -1;
        }

        /// <summary>Resolves the channel again if a hub changed, and follows it. Called each frame; tests call it.</summary>
        public void Refresh()
        {
            SoundVoiceSchema.EnsureRegistered();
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
            _resolved = false;
            Grow(channel.Capacity);
            _lastStep = channel.StepCount;
            _lastStepTime = channel.FrameTime;
            channel.AddListener(this);
            foreach (int s in channel.ActiveStrands)
            {
                StreamView view = channel.View(s);
                if (view.IsLive) _strands[s] = new Strand { Stream = view.Id, Voice = -1, State = SoundVoiceState.Waiting };
            }
        }

        private void Detach()
        {
            if (_channel == null) return;
            _channel.RemoveListener(this);
            EndAll();
            _channel = null;
        }

        /// <summary>Releases every voice it plays, now.</summary>
        public void EndAll()
        {
            IVoiceTarget target = Target;
            for (int s = 0; s < _strands.Length; s++)
            {
                ref Strand strand = ref _strands[s];
                if (strand.State is SoundVoiceState.Sounding or SoundVoiceState.Forgotten && target != null)
                    target.NoteOff(_channel != null ? _channel.FrameTime : 0.0, strand.Voice, ReadOnlySpan<VoiceOffset>.Empty);
                strand = default;
            }
        }

        private void Grow(int capacity)
        {
            if (_strands.Length < capacity) Array.Resize(ref _strands, capacity);
        }

        // ------------------------------------------------------------------ names to destinations

        private ISoundTarget Sound
        {
            get
            {
                if (synth == null) return _sound = null;
                if (_sound != null && _sound.Host == synth) return _sound;
                _sound = SoundTargets.For(synth);
                _resolved = false;
                ApplyMode();
                return _sound;
            }
        }

        private IVoiceTarget Target => _override ?? Sound?.Voices;

        private void ApplyMode()
        {
            if (_sound?.Voices is SynthVoiceTarget notes) notes.Mode = streamMode;
        }

        /// <summary>Looks the names up when something changed; it allocates then, and only then.</summary>
        private void Resolve()
        {
            ISoundTarget sound = Sound;
            int version = sound?.RefreshVersion() ?? 0;
            if (_resolved && version == _version) return;
            _resolved = true;
            _version = version;
            int[] before = _destinations;
            List<int> destinations = new();
            List<Entry> atBegin = new(), changing = new(), final = new();
            _report.Clear();
            _streamed = _always = 0;
            _pitch = _velocity = default;
            if (_channel != null)
            {
                ChannelSchema schema = _channel.Schema;
                _pitch = schema.GetHandle(SoundVoiceSchema.Fields.Pitch, ChannelFieldType.Float);
                _velocity = schema.GetHandle(SoundVoiceSchema.Fields.Velocity, ChannelFieldType.Float);
                if (!_pitch.IsValid || !_velocity.IsValid) _report.WrongSchema(_channel, SoundVoiceSchema.Name);
                foreach (ChannelField field in schema.Fields)
                {
                    bool common = SoundVoiceSchema.Schema.HasField(field.Name);
                    _found.Clear();
                    if (sound == null || sound.Voices == null || !_report.IsNumber(field)) continue;
                    if (!sound.TryReachVoice(field.Name, _found, out string lack))
                    {
                        _report.Lack(lack, common);
                        continue;
                    }
                    foreach (SoundReach reach in _found)
                    {
                        int index = destinations.IndexOf(reach.Target);
                        if (index < 0)
                        {
                            if (destinations.Count == MaximumDestinations - 1)
                            {
                                _report.Lack($"'{field.Name}': a voice takes {MaximumDestinations - 1} destinations at most.", false);
                                continue;
                            }
                            index = destinations.Count;
                            destinations.Add(reach.Target);
                        }
                        Entry entry = new() { Field = field.Handle, Destination = index, Reach = reach };
                        ulong bit = 1ul << index;
                        // A common field costs nothing until it is used; one that a scene added is meant to be.
                        if (!common && field.Mode == ChannelFieldMode.Changing || reach.Absolute) _always |= bit;
                        if (field.Mode == ChannelFieldMode.Changing) _streamed |= bit;
                        (field.Mode switch
                        {
                            ChannelFieldMode.Fixed => atBegin,
                            ChannelFieldMode.Final => final,
                            _ => changing,
                        }).Add(entry);
                    }
                }
            }
            _releaseIndex = -1;
            if (sound != null && sound.ReleaseDestination > 0)
            {
                _releaseIndex = destinations.IndexOf(sound.ReleaseDestination);
                if (_releaseIndex < 0)
                {
                    _releaseIndex = destinations.Count;
                    destinations.Add(sound.ReleaseDestination);
                }
            }
            _destinations = destinations.ToArray();
            _fixed = atBegin.ToArray();
            _changing = changing.ToArray();
            _final = final.ToArray();
            _sums = new float[_destinations.Length];
            _finals = new float[_destinations.Length];
            _offsets = new VoiceOffset[_destinations.Length];
            MoveSounding(before);
        }

        /// <summary>The voices that sound let go of what their fields moved on the last patch, and take what they move on this one.</summary>
        private void MoveSounding(int[] before)
        {
            IVoiceTarget target = Target;
            if (target == null) return;
            for (int s = 0; s < _strands.Length; s++)
            {
                ref Strand strand = ref _strands[s];
                if (strand.State != SoundVoiceState.Sounding) continue;
                ulong moved = 0;
                for (int d = 0; d < before.Length; d++)
                {
                    if ((strand.Moved & 1ul << d) == 0) continue;
                    int now = Array.IndexOf(_destinations, before[d]);
                    if (now < 0) target.Stream(strand.Voice, before[d], 0f);
                    else moved |= 1ul << now;
                }
                strand.Moved = moved;
                strand.SendAll = true;
            }
        }

        private static void Accumulate(Entry[] entries, in StreamView view, float[] sums)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref readonly Entry entry = ref entries[i];
                float value = view.GetFloat(entry.Field);
                if (float.IsFinite(value)) sums[entry.Destination] += entry.Reach.Amount(value);
            }
        }

        /// <summary>What the fixed and the changing fields give now.</summary>
        private void Sum(in StreamView view)
        {
            Array.Clear(_sums, 0, _sums.Length);
            Accumulate(_fixed, view, _sums);
            Accumulate(_changing, view, _sums);
        }

        // ------------------------------------------------------------------ a stream's life

        private void EnsureStep(ControlChannel channel, IVoiceTarget target)
        {
            if (channel.StepCount == _lastStep) return;
            double previous = double.IsNaN(_lastStepTime) || _lastStepTime >= channel.FrameTime
                ? channel.FrameTime - (Time.deltaTime > 0f ? Time.deltaTime : 1.0 / 60.0)
                : _lastStepTime;
            _lastStep = channel.StepCount;
            _lastStepTime = channel.FrameTime;
            target.BeginStep(previous, channel.FrameTime);
            Resolve();
            while (target.TryTakeLost(out int voice))
            {
                for (int s = 0; s < _strands.Length; s++)
                {
                    if (_strands[s].Voice != voice || _strands[s].State != SoundVoiceState.Sounding) continue;
                    _strands[s].State = SoundVoiceState.Forgotten;
                    VoicesForgotten++;
                }
            }
        }

        private void Begin(ControlChannel channel, int strandIndex)
        {
            IVoiceTarget target = Target;
            Grow(strandIndex + 1);
            StreamView view = channel.View(strandIndex);
            ref Strand strand = ref _strands[strandIndex];
            strand = new Strand { Stream = view.Id, Voice = -1, State = SoundVoiceState.Waiting, BegunStep = channel.StepCount };
            if (target == null || !target.IsReady) return;
            EnsureStep(channel, target);
            Resolve();
            Play(ref strand, view, target, view.BeginTime);
        }

        /// <summary>The note of a stream, with every field that is not at rest in force from its first sample.</summary>
        private void Play(ref Strand strand, in StreamView view, IVoiceTarget target, double time)
        {
            strand.State = SoundVoiceState.NotPlayed;

            Sum(view);
            int n = 0;
            for (int d = 0; d < _destinations.Length; d++)
            {
                ulong bit = 1ul << d;
                if (_sums[d] == 0f && (_always & bit) == 0) continue;
                strand.Moved |= bit;
                _offsets[n++] = new VoiceOffset(_destinations[d], _sums[d]);
            }
            float pitch = _pitch.IsValid ? view.GetFloat(_pitch) : SoundVoiceSchema.DefaultPitch;
            float velocity = _velocity.IsValid ? Mathf.Clamp01(view.GetFloat(_velocity)) : SoundVoiceSchema.DefaultVelocity;
            int voice = target.NoteOn(time, pitch, velocity, _offsets.AsSpan(0, n));
            if (voice < 0)
            {
                VoicesNotPlayed++;
                return;
            }
            strand.Voice = voice;
            strand.State = SoundVoiceState.Sounding;
            VoicesBegun++;
        }

        private void Stream(ControlChannel channel, int strandIndex, IVoiceTarget target)
        {
            ref Strand strand = ref _strands[strandIndex];
            if (strand.State == SoundVoiceState.Waiting && target.IsReady)
            {
                StreamView held = channel.View(strandIndex);
                strand.BegunStep = channel.StepCount;
                if (held.IsLive && held.Id == strand.Stream) Play(ref strand, held, target, channel.FrameTime);
                return;
            }
            if (strand.State != SoundVoiceState.Sounding || strand.BegunStep == channel.StepCount || (_streamed == 0 && !strand.SendAll)) return;
            StreamView view = channel.View(strandIndex);
            if (!view.IsLive || view.Id != strand.Stream) return;
            Sum(view);
            ulong send = strand.SendAll ? ulong.MaxValue : _streamed;
            for (int d = 0; d < _destinations.Length; d++)
            {
                ulong bit = 1ul << d;
                if ((send & bit) == 0 || _sums[d] == 0f && ((strand.Moved | _always) & bit) == 0) continue;
                strand.Moved |= bit;
                target.Stream(strand.Voice, _destinations[d], _sums[d]);
            }
            strand.SendAll = false;
        }

        private void End(ControlChannel channel, int strandIndex, StreamEndReason reason)
        {
            if (strandIndex >= _strands.Length) return;
            ref Strand strand = ref _strands[strandIndex];
            StreamView view = channel.View(strandIndex);
            if (strand.Stream != view.Id) return;
            IVoiceTarget target = Target;
            if (target != null) EnsureStep(channel, target);
            if (strand.State == SoundVoiceState.Forgotten && target != null)
            {
                // The instrument took the voice, yet still counts the note as held: a mono patch would
                // come back to it, and a reset would play it again.
                target.NoteOff(view.EndTime, strand.Voice, ReadOnlySpan<VoiceOffset>.Empty);
                return;
            }
            if (strand.State == SoundVoiceState.Waiting)
            {
                strand.State = SoundVoiceState.NotPlayed;
                VoicesNotPlayed++;
                return;
            }
            if (strand.State != SoundVoiceState.Sounding || target == null)
            {
                if (strand.State == SoundVoiceState.Sounding) strand.State = SoundVoiceState.Cut;
                return;
            }
            int n = 0;
            float releaseOffset = 0f;
            if (reason is StreamEndReason.Stolen or StreamEndReason.Killed or StreamEndReason.SourceLost or StreamEndReason.Reset)
            {
                releaseOffset = CutRelease;
                if (_releaseIndex >= 0) _offsets[n++] = new VoiceOffset(_destinations[_releaseIndex], CutRelease);
                strand.State = SoundVoiceState.Cut;
                VoicesCut++;
            }
            else
            {
                // The changing fields' last values, and what the final fields add.
                Sum(view);
                Array.Clear(_finals, 0, _finals.Length);
                Accumulate(_final, view, _finals);
                for (int d = 0; d < _destinations.Length; d++)
                {
                    ulong bit = 1ul << d;
                    bool streamed = (_streamed & bit) != 0 && (_sums[d] != 0f || ((strand.Moved | _always) & bit) != 0);
                    if (!streamed && _finals[d] == 0f) continue;
                    _offsets[n++] = new VoiceOffset(_destinations[d], _sums[d] + _finals[d]);
                }
                if (_releaseIndex >= 0) releaseOffset = _sums[_releaseIndex] + _finals[_releaseIndex];
                strand.State = SoundVoiceState.Releasing;
            }
            target.NoteOff(view.EndTime, strand.Voice, _offsets.AsSpan(0, n));

            // The strand stays as long as its sound.
            float seconds = _sound?.ReleaseSeconds ?? 0f;
            if (seconds > 0f)
                channel.ExtendTail(view.Id, Math.Min(60.0, seconds * Math.Pow(2.0, releaseOffset) + 0.1));
        }

        // ------------------------------------------------------------------ IChannelListener

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity)
        {
            if (channel == _channel) Grow(capacity);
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
            if (channel == _channel && strand < _strands.Length) _strands[strand] = default;
        }

        void IChannelListener.OnStepped(ControlChannel channel)
        {
            if (channel != _channel) return;
            IVoiceTarget target = Target;
            if (target == null) return;
            EnsureStep(channel, target);
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
                if (active[i] < _strands.Length) Stream(channel, active[i], target);
        }

        // ------------------------------------------------------------------ Unity

        private void OnEnable() => Refresh();

        private void OnDisable()
        {
            Detach();
            _binding.Clear();
        }

        private void OnValidate()
        {
            _resolved = false;
            ApplyMode();
        }

        private void Update() => Refresh();
    }
}
