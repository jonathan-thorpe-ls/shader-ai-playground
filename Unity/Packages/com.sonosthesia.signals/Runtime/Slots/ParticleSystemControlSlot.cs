using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// A particle system's emission rate, start speed, size and lifetime as
    /// multiples of their rest values, its start colour, and bursts. Module
    /// values are written through their multipliers, which allocates nothing.
    /// Bursts happen in Play Mode only.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Particle System Control Slot")]
    public sealed class ParticleSystemControlSlot :
        MonoBehaviour,
        IControlSlotTarget,
        IControlSlotWriter<float>,
        IControlSlotWriter<Color>,
        IControlEventSlotWriter<float>
    {
        public const string RateSlot = "particles.rate";
        public const string SpeedSlot = "particles.speed";
        public const string SizeSlot = "particles.size";
        public const string LifetimeSlot = "particles.lifetime";
        public const string ColorSlot = "particles.color";
        public const string BurstSlot = "particles.burst";

        private const int RateHandle = 0, SpeedHandle = 1, SizeHandle = 2, LifetimeHandle = 3, ColorHandle = 4, BurstHandle = 5;

        private static readonly ControlSlotDefinition[] Slots =
        {
            new(RateSlot, ControlSlotInfo.Continuous<float>()),
            new(SpeedSlot, ControlSlotInfo.Continuous<float>()),
            new(SizeSlot, ControlSlotInfo.Continuous<float>()),
            new(LifetimeSlot, ControlSlotInfo.Continuous<float>()),
            new(ColorSlot, ControlSlotInfo.Continuous<Color>()),
            new(BurstSlot, ControlSlotInfo.Event<float>())
        };

        [SerializeField, Tooltip("The particle system. Default: the one on this GameObject.")]
        private ParticleSystem particles;

        [SerializeField, Tooltip("particles.burst emits payload × this many particles.")]
        private float burstCount = 20f;

        [SerializeField, Tooltip("Rest values the multipliers scale. Set by Capture Rest.")]
        private float restRate = 10f, restSpeed = 5f, restSize = 1f, restLifetime = 5f;

        [SerializeField, HideInInspector] private bool captured;

        public ParticleSystem Particles => particles != null ? particles : particles = GetComponent<ParticleSystem>();
        public float BurstCount { get => burstCount; set => burstCount = value; }
        public float RestRate => restRate;
        public float RestSpeed => restSpeed;

        public void Configure(ParticleSystem value, float count = 20f)
        {
            particles = value;
            burstCount = count;
            CaptureRest();
        }

        [ContextMenu("Capture Rest")]
        public void CaptureRest()
        {
            ParticleSystem system = Particles;
            if (system == null)
                return;
            ParticleSystem.MainModule main = system.main;
            restRate = system.emission.rateOverTimeMultiplier;
            restSpeed = main.startSpeedMultiplier;
            restSize = main.startSizeMultiplier;
            restLifetime = main.startLifetimeMultiplier;
            captured = true;
        }

        private void OnEnable()
        {
            if (!captured)
                CaptureRest();
        }

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
            ControlSlotDefinition.TryFind(Slots, id, out handle, out info);

        public void Write(int handle, in float value)
        {
            ParticleSystem system = Particles;
            if (system == null || !float.IsFinite(value))
                return;
            float scale = Mathf.Max(0f, value);
            ParticleSystem.MainModule main = system.main;
            switch (handle)
            {
                case RateHandle:
                {
                    ParticleSystem.EmissionModule emission = system.emission;
                    emission.rateOverTimeMultiplier = restRate * scale;
                    break;
                }
                case SpeedHandle: main.startSpeedMultiplier = restSpeed * value; break;
                case SizeHandle: main.startSizeMultiplier = restSize * scale; break;
                case LifetimeHandle: main.startLifetimeMultiplier = restLifetime * scale; break;
            }
        }

        public void Write(int handle, in Color value)
        {
            ParticleSystem system = Particles;
            if (handle != ColorHandle || system == null || !float.IsFinite(value.r) || !float.IsFinite(value.g)
                || !float.IsFinite(value.b) || !float.IsFinite(value.a))
                return;
            ParticleSystem.MainModule main = system.main;
            main.startColor = new ParticleSystem.MinMaxGradient(value);
        }

        public void WriteEvent(int handle, float timeOffset, in float payload)
        {
            ParticleSystem system = Particles;
            if (handle != BurstHandle || system == null || !float.IsFinite(payload) || !ControlPhysics.Active)
                return;
            int count = Mathf.RoundToInt(payload * burstCount);
            if (count > 0)
                system.Emit(count);
        }
    }
}
