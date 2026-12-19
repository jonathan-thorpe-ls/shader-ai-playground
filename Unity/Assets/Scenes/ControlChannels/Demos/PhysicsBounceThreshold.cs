using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Sets <see cref="Physics.bounceThreshold"/> while it is enabled in Play Mode, and puts the
    /// project's value back when disabled. PhysX bounces nothing that arrives slower than the
    /// threshold along the normal, whatever the materials' bounciness (2 m/s by default; Control
    /// Channels Design §20.20, S5): a scene of gentle strikes lowers it. The setting is global, so
    /// only one scene at a time should hold one of these.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Demos/Physics Bounce Threshold")]
    public sealed class PhysicsBounceThreshold : MonoBehaviour
    {
        [Tooltip("Metres per second along the normal below which nothing bounces.")]
        [Min(0.01f)] [SerializeField] private float threshold = 0.2f;

        private float _previous = float.NaN;

        public float Threshold => threshold;

        public void Configure(float value) => threshold = Mathf.Max(0.01f, value);

        private void OnEnable()
        {
            _previous = Physics.bounceThreshold;
            Physics.bounceThreshold = threshold;
        }

        private void OnDisable()
        {
            if (!float.IsNaN(_previous)) Physics.bounceThreshold = _previous;
            _previous = float.NaN;
        }
    }
}
