using System;
using System.Collections.Generic;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// Timeline track of XAS version 2 clips, bound to a
    /// <see cref="ControlSignalTarget"/>. It provides whatever the target's
    /// graph asks for in the track's namespace.
    /// </summary>
    [TrackColor(0.16f, 0.72f, 0.66f)]
    [TrackClipType(typeof(Xas2Clip))]
    [TrackBindingType(typeof(ControlSignalTarget))]
    public sealed class Xas2Track : TrackAsset
    {
        [SerializeField, Tooltip("Graph inputs named '<namespace>:...' are answered by this track. Give two tracks different namespaces to play two analyses side by side.")]
        private string signalNamespace = Xas2Request.DefaultNamespace;

        public string SignalNamespace
        {
            get => string.IsNullOrEmpty(signalNamespace) ? Xas2Request.DefaultNamespace : signalNamespace;
            set => signalNamespace = value;
        }

        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            ScriptPlayable<Xas2TrackMixerBehaviour> mixer = ScriptPlayable<Xas2TrackMixerBehaviour>.Create(graph, inputCount);
            mixer.GetBehaviour().Namespace = SignalNamespace;
            return mixer;
        }

        protected override Playable CreatePlayable(PlayableGraph graph, GameObject gameObject, TimelineClip clip)
        {
            Playable playable = base.CreatePlayable(graph, gameObject, clip);
            if (playable.IsValid() && playable.GetPlayableType() == typeof(Xas2ClipBehaviour))
            {
                Xas2ClipBehaviour behaviour = ((ScriptPlayable<Xas2ClipBehaviour>)playable).GetBehaviour();
                behaviour.ClipIn = clip.clipIn;
                behaviour.TimeScale = clip.timeScale;
                behaviour.Duration = clip.duration;
            }
            return playable;
        }
    }

    /// <summary>
    /// XAS version 2 source. Its schema is what the graph asks for
    /// (<see cref="IControlRequestSource"/>): each graph input named in the
    /// track's namespace is a request, matched to each clip's file when the
    /// clip first plays. Continuous requests are functions of the clip's
    /// source time and blend across clips by the Timeline weights; trigger
    /// requests fire by the frame rules of the version 1 track.
    /// </summary>
    public sealed class Xas2TrackMixerBehaviour : PlayableBehaviour, IControlRequestSource
    {
        public const int EventsPerRequest = 16;
        public const int MaximumEventCapacity = 1024;

        private readonly Xas2RequestSet _requests = new();
        private ControlInputHandle[] _handles = Array.Empty<ControlInputHandle>();
        private bool _handlesStale = true;
        private int _version;
        private int _preparedVersion = -1;

        private ControlSignalTarget _target;
        private ControlSourceBinding _binding;
        private ControlPlaybackTracker _tracker;
        private readonly List<string> _scratchProblems = new();
        private readonly List<string> _scratchWarnings = new();

        public string Namespace
        {
            get => _requests.Namespace;
            set => _requests.Namespace = string.IsNullOrEmpty(value) ? Xas2Request.DefaultNamespace : value;
        }

        public ReadOnlySpan<ControlInputDescriptor> Schema => _requests.Schema;
        public Xas2RequestSet Requests => _requests;
        public ControlSourceBinding Binding => _binding;

        public int EventCapacity => Math.Min(
            Math.Max(ControlSourceBinding.EventCapacity, _requests.EventCount * EventsPerRequest),
            MaximumEventCapacity);

        /// <summary>Setup: reads the graph's inputs, claims those in the namespace. Allocates.</summary>
        public void Resolve(in ControlRequestContext context)
        {
            _requests.Clear();
            int inputs = context.InputCount;
            for (int index = 0; index < inputs; index++)
                if (!_requests.TryAdd(context.GetInput(index), out string problem) && problem != null)
                    context.Report(problem);
            _handles = new ControlInputHandle[_requests.Count];
            _handlesStale = true;
            _version++;
        }

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var target = playerData as ControlSignalTarget;
            if (target != _target)
                Bind(target);
            if (_binding == null)
                return;

            // Make the target rebuild now if its graph changed, so the schema
            // written to below is the one that will be read.
            _ = target.Executor;
            if (_handlesStale)
            {
                for (int entry = 0; entry < _handles.Length; entry++)
                    _handles[entry] = _binding.GetHandle(entry);
                _handlesStale = false;
            }
            if (_preparedVersion != _version)
            {
                _preparedVersion = _version;
                Prepare(playable);
            }

            ControlFrameHeader header = _tracker.Advance(playable.GetTime(), info.deltaTime);
            _binding.BeginFrame();
            int inputCount = playable.GetInputCount();
            for (int inputIndex = 0; inputIndex < inputCount; inputIndex++)
            {
                Playable input = playable.GetInput(inputIndex);
                if (!input.IsValid() || input.GetPlayableType() != typeof(Xas2ClipBehaviour))
                    continue;
                Xas2ClipBehaviour behaviour = ((ScriptPlayable<Xas2ClipBehaviour>)input).GetBehaviour();
                float weight = playable.GetInputWeight(inputIndex);
                if (behaviour == null || behaviour.Clip == null || weight <= 0f)
                {
                    behaviour?.ResetPlayback();
                    continue;
                }
                Sample(behaviour, input.GetTime(), weight, header);
            }
            _binding.Submit(header);
        }

        private void Sample(Xas2ClipBehaviour behaviour, double sourceTime, float weight, in ControlFrameHeader header)
        {
            Xas2Analysis analysis = behaviour.Clip.Analysis;
            Xas2File file = analysis != null ? analysis.File : null;
            if (file == null)
            {
                if (!behaviour.Failed && analysis != null)
                {
                    behaviour.Failed = true;
                    _target.ReportProblem($"XAS clip '{analysis.name}' cannot play: {analysis.Error}");
                }
                return;
            }
            if (behaviour.SamplerVersion != _version || behaviour.SamplerFile != file || behaviour.Samplers == null)
                BindClip(behaviour, analysis, file);

            Xas2Sampler[] samplers = behaviour.Samplers;
            Span<float> value = stackalloc float[ControlValueType.MaximumWidth];
            int events = 0;
            for (int entry = 0; entry < samplers.Length; entry++)
            {
                Xas2Sampler sampler = samplers[entry];
                if (sampler == null)
                    continue;
                if (sampler.IsEvent)
                {
                    events++;
                    continue;
                }
                sampler.Evaluate(sourceTime, value);
                _binding.SetContinuous(_handles[entry], value.Slice(0, sampler.Width), weight);
            }

            if (events > 0)
                Fire(behaviour, samplers, file, sourceTime, header);

            behaviour.PreviousSourceTime = sourceTime;
            behaviour.HasPrevious = true;
        }

        // Which records fire this frame (Phase 7 design 8.4):
        //   forward, continuous            fire time in (previous, t]
        //   discontinuity                  fire time equal to t
        //   clip became active while playing   fire time in [t - dt, t], not before the clip's start
        //   reverse or paused              none
        private void Fire(Xas2ClipBehaviour behaviour, Xas2Sampler[] samplers, Xas2File file, double sourceTime,
            in ControlFrameHeader header)
        {
            double windowStart;
            bool inclusive;
            if (header.IsDiscontinuous)
            {
                inclusive = true;
                windowStart = sourceTime;
            }
            else if (header.Direction != ControlPlaybackDirection.Forward)
            {
                return;
            }
            else if (behaviour.HasPrevious)
            {
                inclusive = false;
                windowStart = behaviour.PreviousSourceTime;
            }
            else
            {
                Xas2ClipRange range = behaviour.Range(file);
                inclusive = true;
                windowStart = Math.Max(range.Start, sourceTime - header.DeltaTime * range.Speed);
            }
            if (windowStart > sourceTime)
                return;
            float maximumOffset = (float)Math.Max(header.DeltaTime, 0);
            for (int entry = 0; entry < samplers.Length; entry++)
            {
                Xas2Sampler sampler = samplers[entry];
                if (sampler != null && sampler.IsEvent)
                    sampler.Fire(sourceTime, windowStart, inclusive, maximumOffset, _binding, _handles[entry]);
            }
        }

        // Setup, on the first frame after the requests change: matches them to the file of every clip
        // of the track, playing or not. Decoding the streams asked for costs milliseconds per file, so it
        // is paid when the graph is built and not when a clip starts playing; and what a file cannot
        // answer is in Problems before its clip is reached. Allocates.
        private void Prepare(Playable playable)
        {
            int inputCount = playable.GetInputCount();
            for (int inputIndex = 0; inputIndex < inputCount; inputIndex++)
            {
                Playable input = playable.GetInput(inputIndex);
                if (!input.IsValid() || input.GetPlayableType() != typeof(Xas2ClipBehaviour))
                    continue;
                Xas2ClipBehaviour behaviour = ((ScriptPlayable<Xas2ClipBehaviour>)input).GetBehaviour();
                Xas2Analysis analysis = behaviour != null && behaviour.Clip != null ? behaviour.Clip.Analysis : null;
                Xas2File file = analysis != null ? analysis.File : null;
                if (file != null && (behaviour.SamplerVersion != _version || behaviour.SamplerFile != file || behaviour.Samplers == null))
                    BindClip(behaviour, analysis, file);
            }
        }

        // Setup, once per clip and graph: matches the requests to the clip's file. Allocates.
        private void BindClip(Xas2ClipBehaviour behaviour, Xas2Analysis analysis, Xas2File file)
        {
            _scratchProblems.Clear();
            _scratchWarnings.Clear();
            behaviour.Samplers = _requests.Bind(file, behaviour.Range(file), _scratchProblems, _scratchWarnings);
            behaviour.SamplerVersion = _version;
            behaviour.SamplerFile = file;
            behaviour.Problems.Clear();
            behaviour.Problems.AddRange(_scratchProblems);
            foreach (string problem in _scratchProblems)
                _target.ReportProblem($"XAS '{analysis.name}': {problem}");
            foreach (string warning in _scratchWarnings)
                _target.ReportProblem($"XAS '{analysis.name}': {warning}");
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
            _handlesStale = true;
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
