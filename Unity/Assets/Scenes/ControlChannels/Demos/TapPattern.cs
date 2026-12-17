using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Taps a pad on a loop (Control Channels Phase 3, scene <c>7 Double Tap</c>): its object rests
    /// above the pad and goes down into it for <see cref="press"/> seconds at each time of
    /// <see cref="taps"/>. A function of the time only: a test puts it anywhere with
    /// <see cref="Place"/>.
    /// </summary>
    public sealed class TapPattern : MonoBehaviour
    {
        [SerializeField] private Vector3 rest = new(0f, 0.2f, 0f);
        [SerializeField] private Vector3 down = new(0f, 0f, 0f);
        [Tooltip("The times of the taps within the loop, in seconds.")]
        [SerializeField] private float[] taps = { 0f, 0.2f };
        [SerializeField] private float press = 0.08f;
        [SerializeField] private float loop = 2f;

        public float Loop => loop;
        public float Press => press;
        public float[] Taps => taps;

        public void Configure(Vector3 restPosition, Vector3 downPosition, float pressSeconds, float loopSeconds, params float[] tapTimes)
        {
            rest = restPosition;
            down = downPosition;
            press = pressSeconds;
            loop = loopSeconds;
            taps = tapTimes;
        }

        /// <summary>True while a tap holds the object down at <paramref name="time"/>.</summary>
        public bool IsDownAt(double time)
        {
            double within = loop > 0f ? time % loop : time;
            foreach (float tap in taps)
                if (within >= tap && within < tap + press)
                    return true;
            return false;
        }

        public void Place(double time) => transform.position = IsDownAt(time) ? down : rest;

        private void Update() => Place(Time.timeAsDouble);
    }
}
