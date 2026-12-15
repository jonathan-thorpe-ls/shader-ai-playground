using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline
{
    /// <summary>
    /// Timeline track of named control curves. Channels with the same name
    /// blend across overlapping clips with the Timeline weights; the target
    /// combines them with other tracks and sources.
    /// </summary>
    [TrackColor(0.82f, 0.54f, 0.22f)]
    [TrackClipType(typeof(ControlCurveClip))]
    [TrackBindingType(typeof(ControlSignalTarget))]
    public sealed class ControlCurveTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            ScriptPlayable<ControlCurveMixerBehaviour> mixer = ScriptPlayable<ControlCurveMixerBehaviour>.Create(graph, inputCount);
            mixer.GetBehaviour().Initialize(GetClips(), inputCount);
            return mixer;
        }

        /// <summary>Union of channels across clips, and type conflicts.</summary>
        public void CollectChannels(List<ControlInputDescriptor> schema, List<string> problems)
        {
            ControlCurveMixerBehaviour.BuildSchema(GetClips(), schema, problems, null);
        }
    }

    public sealed class ControlCurveMixerBehaviour : PlayableBehaviour, IControlSource
    {
        private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
        private ControlCurveClip[] _clips = Array.Empty<ControlCurveClip>();
        // Per input, per clip channel: schema entry or -1.
        private int[][] _entries = Array.Empty<int[]>();
        private ControlInputHandle[] _handles = Array.Empty<ControlInputHandle>();
        private readonly List<string> _problems = new();

        private ControlSignalTarget _target;
        private ControlSourceBinding _binding;
        private ControlPlaybackTracker _tracker;

        public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        public IReadOnlyList<string> Problems => _problems;
        public ControlSourceBinding Binding => _binding;

        public void Initialize(IEnumerable<TimelineClip> clips, int inputCount)
        {
            var schema = new List<ControlInputDescriptor>();
            _clips = new ControlCurveClip[inputCount];
            _entries = new int[inputCount][];
            _problems.Clear();
            BuildSchema(clips, schema, _problems, (input, clip, entries) =>
            {
                if (input < inputCount)
                {
                    _clips[input] = clip;
                    _entries[input] = entries;
                }
            });
            _schema = schema.ToArray();
            _handles = new ControlInputHandle[_schema.Length];
            foreach (string problem in _problems)
                Debug.LogWarning($"Control curve track: {problem}");
        }

        internal static void BuildSchema(
            IEnumerable<TimelineClip> clips,
            List<ControlInputDescriptor> schema,
            List<string> problems,
            Action<int, ControlCurveClip, int[]> perClip)
        {
            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            int input = 0;
            foreach (TimelineClip timelineClip in clips)
            {
                if (timelineClip.asset is not ControlCurveClip clip)
                {
                    input++;
                    continue;
                }
                string invalid = clip.Validate();
                if (invalid != null)
                {
                    problems?.Add($"Clip '{timelineClip.displayName}': {invalid}");
                    perClip?.Invoke(input++, null, null);
                    continue;
                }
                var entries = new int[clip.Channels.Count];
                for (int index = 0; index < clip.Channels.Count; index++)
                {
                    ControlCurveChannel channel = clip.Channels[index];
                    entries[index] = -1;
                    if (!channel.Enabled)
                        continue;
                    if (byName.TryGetValue(channel.Name, out int entry))
                    {
                        if (schema[entry].ValueType != channel.ValueType)
                        {
                            problems?.Add(
                                $"Channel '{channel.Name}' is {ControlValueTypes.NameOf(channel.ValueType)} in clip " +
                                $"'{timelineClip.displayName}' but {ControlValueTypes.NameOf(schema[entry].ValueType)} in an earlier clip.");
                            continue;
                        }
                    }
                    else
                    {
                        entry = schema.Count;
                        byName.Add(channel.Name, entry);
                        schema.Add(new ControlInputDescriptor(channel.Name, ControlSignalKind.Continuous, channel.ValueType));
                    }
                    entries[index] = entry;
                }
                perClip?.Invoke(input++, clip, entries);
            }
        }

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var target = playerData as ControlSignalTarget;
            if (target != _target)
                Bind(target);
            if (_binding == null)
                return;

            ControlFrameHeader header = _tracker.Advance(playable.GetTime(), info.deltaTime);
            _binding.BeginFrame();
            Span<float> value = stackalloc float[4];
            int inputCount = Math.Min(playable.GetInputCount(), _clips.Length);
            for (int input = 0; input < inputCount; input++)
            {
                float weight = playable.GetInputWeight(input);
                ControlCurveClip clip = _clips[input];
                if (weight <= 0f || clip == null)
                    continue;
                var clipPlayable = (ScriptPlayable<ControlCurveBehaviour>)playable.GetInput(input);
                ControlCurveBehaviour behaviour = clipPlayable.GetBehaviour();
                if (behaviour == null)
                    continue;
                int[] entries = _entries[input];
                IReadOnlyList<ControlCurveChannel> channels = clip.Channels;
                int channelCount = Math.Min(channels.Count, entries.Length);
                for (int index = 0; index < channelCount; index++)
                {
                    int entry = entries[index];
                    if (entry < 0)
                        continue;
                    ControlCurveChannel channel = channels[index];
                    int width = Read(behaviour, channel, value);
                    _binding.SetContinuous(_handles[entry], value.Slice(0, width), weight);
                }
            }
            _binding.Submit(header);
        }

        private static int Read(ControlCurveBehaviour behaviour, ControlCurveChannel channel, Span<float> value)
        {
            int slot = channel.Slot;
            if (channel.Type == ControlValueTypeOption.Quaternion)
            {
                Quaternion rotation = Quaternion.Euler(behaviour.Get(slot), behaviour.Get(slot + 1), behaviour.Get(slot + 2));
                value[0] = rotation.x;
                value[1] = rotation.y;
                value[2] = rotation.z;
                value[3] = rotation.w;
                return 4;
            }
            int width = channel.Width;
            for (int component = 0; component < width; component++)
                value[component] = behaviour.Get(slot + component);
            return width;
        }

        private void Bind(ControlSignalTarget target)
        {
            _binding?.Dispose();
            _binding = null;
            _target = target;
            _tracker.Clear();
            if (target == null)
                return;
            _binding = target.Bind(this);
            for (int entry = 0; entry < _schema.Length; entry++)
                _binding.TryGetHandle(_schema[entry].Id, out _handles[entry]);
        }

        public override void OnGraphStop(Playable playable)
        {
            _binding?.Clear();
            _tracker.Clear();
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            _binding?.Dispose();
            _binding = null;
            _target = null;
        }
    }
}
