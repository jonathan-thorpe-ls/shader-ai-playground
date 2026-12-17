using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Moves its object along a Lissajous figure about a centre, and turns it about its up axis
    /// (Control Channels Phase 3 scenes: the scripted actors and hands). The place is a function
    /// of the time only, so a test can put it anywhere with <see cref="Place"/>; in Play Mode it
    /// follows <see cref="Time.timeAsDouble"/>.
    /// </summary>
    public sealed class TouchMover : MonoBehaviour
    {
        [SerializeField] private Vector3 centre;
        [SerializeField] private Vector3 amplitude = new(0.5f, 0.1f, 0.3f);
        [Tooltip("Cycles per second on each axis.")]
        [SerializeField] private Vector3 frequency = new(0.2f, 0.5f, 0.3f);
        [Tooltip("Phase on each axis, in cycles.")]
        [SerializeField] private Vector3 phase;
        [Tooltip("Turn about the up axis, in degrees per second.")]
        [SerializeField] private float spin;
        [SerializeField] private Vector3 baseEuler;

        public Vector3 Centre => centre;

        public void Configure(Vector3 middle, Vector3 size, Vector3 cycles, Vector3 offset, float degreesPerSecond = 0f, Vector3 euler = default)
        {
            centre = middle;
            amplitude = size;
            frequency = cycles;
            phase = offset;
            spin = degreesPerSecond;
            baseEuler = euler;
        }

        /// <summary>Where the object is at <paramref name="time"/>.</summary>
        public Vector3 PositionAt(double time) => centre + new Vector3(
            amplitude.x * Mathf.Sin((float)(2.0 * Mathf.PI * (frequency.x * time + phase.x))),
            amplitude.y * Mathf.Sin((float)(2.0 * Mathf.PI * (frequency.y * time + phase.y))),
            amplitude.z * Mathf.Sin((float)(2.0 * Mathf.PI * (frequency.z * time + phase.z))));

        /// <summary>Puts the object where it is at <paramref name="time"/>.</summary>
        public void Place(double time)
        {
            Quaternion turn = Quaternion.AngleAxis((float)(spin * time % 360.0), Vector3.up) * Quaternion.Euler(baseEuler);
            transform.SetPositionAndRotation(PositionAt(time), turn);
        }

        private void Update()
        {
            Place(Time.timeAsDouble);
        }
    }
}
