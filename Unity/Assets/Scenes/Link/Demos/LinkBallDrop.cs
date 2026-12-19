using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Phase 3 scene 3: drops balls on the floor, one after the other, again and again. Each ball
    /// is lifted to its next place above the floor every <see cref="Period"/> seconds, staggered
    /// so that one falls every period divided by their count; the places and heights go round a
    /// fixed list, so a run is the same each time. Physics does the rest. A ball waits, kinematic,
    /// until its first turn.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Ball Drop")]
    public sealed class LinkBallDrop : MonoBehaviour
    {
        [SerializeField] private Rigidbody[] balls = new Rigidbody[0];
        [Tooltip("Where the balls are dropped, in turn: x and z above the floor, y the height.")]
        [SerializeField] private Vector3[] places = new Vector3[0];
        [Min(0.1f)] [SerializeField] private float period = 4f;

        private double _start = double.NaN;
        private int[] _drops = new int[0];

        public float Period => period;
        public int Count => balls.Length;
        /// <summary>The balls dropped since the start.</summary>
        public int Dropped { get; private set; }

        public void Configure(Rigidbody[] bodies, Vector3[] at, float seconds)
        {
            balls = bodies;
            places = at;
            period = seconds;
            _start = double.NaN;
        }

        private void OnEnable() => _start = double.NaN;

        private void FixedUpdate() => Step(Time.fixedTimeAsDouble);

        /// <summary>Drops each ball whose turn has come by <paramref name="time"/>. Called from <c>FixedUpdate</c>; tests call it.</summary>
        public void Step(double time)
        {
            if (balls.Length == 0 || places.Length == 0) return;
            if (_drops.Length != balls.Length) _drops = new int[balls.Length];
            if (double.IsNaN(_start))
            {
                _start = time;
                for (int i = 0; i < _drops.Length; i++) _drops[i] = 0;
            }
            for (int i = 0; i < balls.Length; i++)
            {
                double due = _start + (i * period / balls.Length) + _drops[i] * period;
                if (time < due || balls[i] == null) continue;
                Vector3 p = places[(_drops[i] * balls.Length + i) % places.Length];
                Rigidbody body = balls[i];
                body.isKinematic = false;
                body.position = p;
                body.transform.position = p;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
                _drops[i]++;
                Dropped++;
            }
        }
    }
}
