using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Carries the host's <see cref="SurfaceWave"/> to its material (Phase 8, plan §5.6): the glow
    /// layer into a dynamic channel three wide, or the deformation layer's magnitude into one
    /// one wide, times the effect's value. Writes nothing while the host has no wave.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Surface Wave Channel Effect")]
    public sealed class SurfaceWaveChannelEffect : ChannelEffectComponent
    {
        [SerializeField, Tooltip("Glow: the glow layer as red, green and blue (a channel three wide). Deformation: how far the deformation layer is from zero (one wide).")]
        private SurfaceWaveChannelMode mode = SurfaceWaveChannelMode.Glow;
        [SerializeField, Min(0f), Tooltip("Channel value per unit of the wave, times the value above.")]
        private float gain = 1f;

        private const int GainSlot = 0;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("surfaceWaveChannel", "gain"),
        };

        private readonly SurfaceWaveChannelOperation _operation = new();

        public SurfaceWaveChannelMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public float Gain
        {
            get => gain;
            set => gain = Mathf.Max(0f, value);
        }

        protected override GeometryParameter[] ParameterTable => ParameterList;
        protected override ChannelEffectOperation Operation => _operation;

        protected override void Configure(in ChannelEffectContext context)
        {
            _operation.Value *= Mathf.Max(0f, Controlled(GainSlot, gain));
            _operation.Mode = mode;
            _operation.Wave = SurfaceWave.Find(Target)?.Stage;
        }

        /// <summary>
        /// Why this effect writes nothing, or writes into a channel of the wrong width; null when
        /// it writes what it says.
        /// </summary>
        public string WaveProblem(ProceduralMeshRenderer host)
        {
            if (host == null) return null;
            if (host.ChannelLayout.TryFind(Channel, out ChannelDescriptor channel))
            {
                int width = SurfaceWaveChannelOperation.RequiredWidth(mode);
                if (channel.Width != width)
                    return $"The {mode} mode writes a channel {width} wide; '{Channel}' is {channel.Width} wide.";
            }
            SurfaceWave wave = SurfaceWave.Find(host);
            if (wave == null)
                return "The host has no Surface Wave: add one to the host or below it.";
            if (wave.Stage == null)
                return wave.Problem ?? "The Surface Wave is not running yet.";
            return null;
        }
    }
}
