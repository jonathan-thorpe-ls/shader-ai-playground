using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Measures each path sample and carries the result to the vertices through the
    /// skin, as positions are carried. Needs path-bound geometry.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Path Sample Channel Effect")]
    public sealed class PathSampleChannelEffect : ChannelEffectComponent
    {
        [SerializeField] private PathSampleSource source = PathSampleSource.Displacement;
        [SerializeField, Min(0f), Tooltip("Channel value per unit of distance.")]
        private float gain = 1f;
        [SerializeField, Min(0f), Tooltip("Upper limit of the value before it is scaled.")]
        private float maximum = 1f;

        private readonly PathSampleChannelOperation _operation = new();

        public PathSampleSource Source
        {
            get => source;
            set => source = value;
        }

        public float Gain
        {
            get => gain;
            set => gain = Mathf.Max(0f, value);
        }

        public float Maximum
        {
            get => maximum;
            set => maximum = Mathf.Max(0f, value);
        }

        private const int GainSlot = 0;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("channelPathSample", "gain"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override ChannelEffectOperation Operation => _operation;

        protected override void Configure(in ChannelEffectContext context)
        {
            _operation.Source = source;
            _operation.Gain = Mathf.Max(0f, Controlled(GainSlot, gain));
            _operation.Maximum = maximum;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _operation.Dispose();
        }
    }
}
