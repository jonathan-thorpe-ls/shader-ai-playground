using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    [CreateAssetMenu(
        menuName = "Sonosthesia/Control Signals/Pulse Envelope Shape",
        fileName = "PulseEnvelopeShape")]
    public sealed class PulseEnvelopeShape : ScriptableObject
    {
        [SerializeField] private AnimationCurve curve =
            AnimationCurve.EaseInOut(0f, 0f, 1f, 0f);

        public AnimationCurve Curve => curve;

        public void Configure(AnimationCurve newCurve)
        {
            curve = new AnimationCurve(newCurve?.keys ?? System.Array.Empty<Keyframe>());
            curve.postWrapMode = newCurve?.postWrapMode ?? WrapMode.Clamp;
            curve.preWrapMode = newCurve?.preWrapMode ?? WrapMode.Clamp;
        }
    }
}
