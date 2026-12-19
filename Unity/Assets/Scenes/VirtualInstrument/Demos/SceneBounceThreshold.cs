using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// Lowers <see cref="Physics.bounceThreshold"/> while the scene plays and puts the project's
    /// back when it stops: PhysX bounces nothing slower than the threshold (2 m/s in this project),
    /// and a soft strike should bounce off a bar rather than rest on it.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Scene Bounce Threshold")]
    public sealed class SceneBounceThreshold : MonoBehaviour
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
