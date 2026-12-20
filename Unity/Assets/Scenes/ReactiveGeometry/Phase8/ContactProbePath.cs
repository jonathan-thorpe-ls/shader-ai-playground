using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Moves its transform round a loop of touches for <c>Phase8/04_DrivenProbe</c>: down onto a
    /// point of the plane below, a rest there, up, across to the next point, and so on. In Play
    /// Mode only; turn it off to move the probe by hand in the Scene view.
    /// </summary>
    public sealed class ContactProbePath : MonoBehaviour
    {
        [SerializeField, Tooltip("Points on the plane, in the parent's space, touched in turn.")]
        private Vector3[] points =
        {
            new(-0.5f, 0f, -0.4f), new(0.45f, 0f, -0.3f), new(0.1f, 0f, 0.45f), new(-0.4f, 0f, 0.3f)
        };
        [SerializeField, Min(0f), Tooltip("Height above a point the probe travels at.")] private float height = 0.5f;
        [SerializeField, Tooltip("Height of the probe's centre at a touch: less than its radius, so that it overlaps the plane.")]
        private float depth = 0.03f;
        [SerializeField, Min(0.05f)] private float descent = 0.25f;
        [SerializeField, Min(0f)] private float rest = 0.6f;
        [SerializeField, Min(0.05f)] private float ascent = 0.35f;
        [SerializeField, Min(0.05f)] private float travel = 0.5f;

        private float _time;

        public float Cycle => descent + rest + ascent + travel;

        /// <summary>Where the probe is <paramref name="time"/> seconds into the loop, in the parent's space.</summary>
        public Vector3 PositionAt(float time)
        {
            if (points == null || points.Length == 0) return Vector3.zero;
            int index = Mathf.FloorToInt(time / Cycle);
            float t = time - index * Cycle;
            Vector3 point = points[((index % points.Length) + points.Length) % points.Length];
            Vector3 next = points[(((index + 1) % points.Length) + points.Length) % points.Length];
            Vector3 up = Vector3.up * height, down = Vector3.up * depth;
            // Falling onto the plane (t squared): the probe lands with speed and strikes. Eased in,
            // it slowed to nothing before it touched, and its strikes were as weak as the rest speed.
            if (t < descent) return Vector3.Lerp(point + up, point + down, (t / descent) * (t / descent));
            t -= descent;
            if (t < rest) return point + down;
            t -= rest;
            if (t < ascent) return Vector3.Lerp(point + down, point + up, Smooth(t / ascent));
            t -= ascent;
            return Vector3.Lerp(point + up, next + up, Smooth(t / travel));
        }

        private static float Smooth(float x) => x * x * (3f - 2f * x);

        private void OnEnable() => _time = 0f;

        private void Update()
        {
            if (!Application.isPlaying) return;
            _time += Time.deltaTime;
            transform.localPosition = PositionAt(_time);
        }
    }
}
