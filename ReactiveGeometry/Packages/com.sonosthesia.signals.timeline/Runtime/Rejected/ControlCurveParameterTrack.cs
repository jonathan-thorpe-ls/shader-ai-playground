using System;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [TrackColor(0.32f, 0.72f, 0.58f)]
    [TrackClipType(typeof(ControlCurveParameterPlayableAsset))]
    [TrackBindingType(typeof(ControlSignalTarget))]
    public sealed class ControlCurveParameterTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(
            PlayableGraph graph,
            GameObject go,
            int inputCount)
        {
            return ScriptPlayable<ControlCurveParameterTrackMixerBehaviour>.Create(
                graph,
                inputCount);
        }
    }

    public sealed class ControlCurveParameterTrackMixerBehaviour :
        PlayableBehaviour
    {
        private ControlSignalTarget _target;
        private ControlCurveParameterBank _bank;
        private bool _missingBankReported;

        public override void ProcessFrame(
            Playable playable,
            FrameData info,
            object playerData)
        {
            _target ??= playerData as ControlSignalTarget;
            if (_target == null)
                return;
            _bank = null;
            for (int inputIndex = 0;
                 inputIndex < playable.GetInputCount();
                 inputIndex++)
            {
                if (playable.GetInputWeight(inputIndex) <= 0f)
                    continue;
                var input =
                    (ScriptPlayable<ControlCurveParameterPlaybackBehaviour>)
                    playable.GetInput(inputIndex);
                _bank = input.GetBehaviour().Bank;
                if (_bank != null)
                    break;
            }
            if (_bank == null)
            {
                if (!_missingBankReported)
                {
                    Debug.LogError(
                        "ControlCurveParameterPlayableAsset has no parameter bank reference.",
                        playerData as UnityEngine.Object);
                    _missingBankReported = true;
                }
                return;
            }

            _bank.TrySubmit(_target, playable.GetTime(), info.deltaTime);
        }

        public override void OnGraphStop(Playable playable)
        {
            _bank?.ResetEvaluationState();
            _bank = null;
            _missingBankReported = false;
        }
    }

    [Serializable]
    public sealed class ControlCurveParameterPlayableAsset :
        PlayableAsset,
        ITimelineClipAsset
    {
        [SerializeField] private ExposedReference<ControlCurveParameterBank>
            parameterBank;
        [SerializeField, Min(0.001f)] private double clipDuration = 1;

        public ClipCaps clipCaps => ClipCaps.None;
        public override double duration => Math.Max(0.001, clipDuration);
        public PropertyName ParameterBankProperty => parameterBank.exposedName;

        public void Configure(
            double duration,
            string exposedName = null)
        {
            clipDuration = Math.Max(0.001, duration);
            if (parameterBank.exposedName == default
                && !string.IsNullOrWhiteSpace(exposedName))
            {
                parameterBank.exposedName = new PropertyName(exposedName);
            }
        }

        public override Playable CreatePlayable(
            PlayableGraph graph,
            GameObject owner)
        {
            ScriptPlayable<ControlCurveParameterPlaybackBehaviour> playable =
                ScriptPlayable<ControlCurveParameterPlaybackBehaviour>.Create(
                graph);
            playable.GetBehaviour().Initialize(
                parameterBank.Resolve(graph.GetResolver()));
            return playable;
        }
    }

    public sealed class ControlCurveParameterPlaybackBehaviour :
        PlayableBehaviour
    {
        public ControlCurveParameterBank Bank { get; private set; }

        public void Initialize(ControlCurveParameterBank bank)
        {
            Bank = bank;
        }
    }
}
