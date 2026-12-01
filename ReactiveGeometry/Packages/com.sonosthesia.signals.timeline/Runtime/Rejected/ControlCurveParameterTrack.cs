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

        public override void ProcessFrame(
            Playable playable,
            FrameData info,
            object playerData)
        {
            _target ??= playerData as ControlSignalTarget;
            if (_target == null)
                return;
            _bank ??= _target.GetComponent<ControlCurveParameterBank>();
            if (_bank == null)
                return;

            _bank.TrySubmit(_target, playable.GetTime(), info.deltaTime);
        }

        public override void OnGraphStop(Playable playable)
        {
            _bank?.ResetEvaluationState();
        }
    }

    [Serializable]
    public sealed class ControlCurveParameterPlayableAsset :
        PlayableAsset,
        ITimelineClipAsset
    {
        [SerializeField, Min(0.001f)] private double clipDuration = 1;

        public ClipCaps clipCaps => ClipCaps.None;
        public override double duration => Math.Max(0.001, clipDuration);

        public void Configure(double duration)
        {
            clipDuration = Math.Max(0.001, duration);
        }

        public override Playable CreatePlayable(
            PlayableGraph graph,
            GameObject owner)
        {
            return ScriptPlayable<ControlCurveParameterPlaybackBehaviour>.Create(
                graph);
        }
    }

    public sealed class ControlCurveParameterPlaybackBehaviour :
        PlayableBehaviour
    {
    }
}
