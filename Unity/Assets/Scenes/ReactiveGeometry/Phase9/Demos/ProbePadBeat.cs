using Sonosthesia.ProcGeo.Channels;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Moves a probe over a flat membrane (Phase 9 <c>04_ProbePad</c>): on a steady beat it strikes a
    /// row of points in turn, so that the timing of the notes can be judged against it; with the
    /// beat off it follows the mouse over the membrane's plane (no collider: the ray meets the
    /// plane), and the left button strikes. The probe's movement is set in <c>Update</c>, so the
    /// host's steps see it at once.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProbePadBeat : MonoBehaviour
    {
        [SerializeField] private ContactProbe probe;
        [SerializeField] private Transform membrane;
        [Tooltip("The row's points, along the membrane's x, from one end to the other.")]
        [SerializeField, Min(1)] private int points = TouchScenes.PadPoints;
        [SerializeField] private float rowHalfLength = TouchScenes.PadHalfRow;
        [Tooltip("Seconds between two strikes.")]
        [SerializeField, Min(0.1f)] private float period = TouchScenes.PadPeriod;
        [Tooltip("The probe's centre above the membrane between strikes.")]
        [SerializeField] private float hover = 0.3f;
        [Tooltip("How far the probe's surface goes into the membrane at a strike.")]
        [SerializeField] private float press = 0.08f;
        [Tooltip("The beat visits the points in this stride (with no common factor with their count): a point struck is still dented for a while, so the next strike lands well away from it.")]
        [SerializeField, Min(1)] private int pointStride = 3;
        [SerializeField] private bool beat = true;

        // The first strike a beat after the scene starts: the surface is not running on the first frames.
        private float _clock = -1f;
        private Camera _camera;

        public bool Beat { get => beat; set => beat = value; }
        public float Period => period;
        public int Points => points;
        /// <summary>Strikes the beat has made (each point reached), since it started.</summary>
        public int Beats { get; private set; }

        public void Configure(ContactProbe target, Transform plane, int count, float halfLength, float seconds)
        {
            probe = target;
            membrane = plane;
            points = Mathf.Max(1, count);
            rowHalfLength = halfLength;
            period = Mathf.Max(0.1f, seconds);
        }

        private void Update()
        {
            if (probe == null || membrane == null) return;
            float radius = probe.Radius;
            float low = radius - press;
            Vector3 local;
            if (beat)
            {
                float before = _clock;
                _clock += Time.deltaTime;
                if (_clock < 0f)
                {
                    probe.transform.position = membrane.TransformPoint(new Vector3(-rowHalfLength, hover, 0f));
                    return;
                }
                int index = Mathf.FloorToInt(_clock / period);
                if (Mathf.FloorToInt(before / period) != index) Beats++;
                float phase = _clock / period - index;
                // Falling in the first tenth (t squared, as Phase 8's probe: it lands with speed),
                // held down for a quarter of the beat (so that a long frame cannot carry it over
                // the membrane without a step in contact), up by three fifths, then clear.
                float height = phase < 0.1f ? Mathf.Lerp(hover, low, (phase / 0.1f) * (phase / 0.1f))
                    : phase < 0.35f ? low
                    : phase < 0.6f ? Mathf.Lerp(low, hover, (phase - 0.35f) / 0.25f)
                    : hover;
                int point = (int)((long)index * pointStride % points);
                float x = points == 1 ? 0f : Mathf.Lerp(-rowHalfLength, rowHalfLength, point / (points - 1f));
                local = new Vector3(x, height, 0f);
            }
            else
            {
                _camera ??= Camera.main;
                Mouse mouse = Mouse.current;
                if (_camera == null || mouse == null) return;
                Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
                Plane plane = new(membrane.up, membrane.position);
                if (!plane.Raycast(ray, out float distance)) return;
                local = membrane.InverseTransformPoint(ray.GetPoint(distance));
                local.y = mouse.leftButton.isPressed ? low : hover;
            }
            probe.transform.position = membrane.TransformPoint(local);
        }
    }
}
