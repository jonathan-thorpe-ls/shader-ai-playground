using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Timeline.Tests.Spikes
{
    // Records the animated clone values of ControlCurveClip slots.
    [TrackClipType(typeof(ControlCurveClip))]
    public sealed class SpikeSlotTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<SpikeSlotMixer>.Create(graph, inputCount);
        }
    }

    [NoAutoStaticsCleanup]
    public sealed class SpikeSlotMixer : PlayableBehaviour
    {
        public const int SlotCount = 16;
        public static readonly float[] Recorded = new float[SlotCount];
        public static int Frames;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            Frames++;
            for (int input = 0; input < playable.GetInputCount(); input++)
            {
                if (playable.GetInputWeight(input) <= 0f)
                    continue;
                var behaviour = ((ScriptPlayable<ControlCurveBehaviour>)playable.GetInput(input)).GetBehaviour();
                for (int slot = 0; slot < SlotCount; slot++)
                    Recorded[slot] = behaviour.Get(slot);
            }
        }
    }
}
