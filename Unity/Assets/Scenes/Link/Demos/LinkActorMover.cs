using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>Phase 3 scene 2: moves a touch actor on a Lissajous figure, so the scene plays by itself. Tests call <see cref="Place"/>.</summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Actor Mover")]
    public sealed class LinkActorMover : MonoBehaviour
    {
        [SerializeField] private Vector3 centre;
        [SerializeField] private Vector3 size = new(0.4f, 0.1f, 0.3f);
        [Tooltip("Cycles a second on each axis.")]
        [SerializeField] private Vector3 cycles = new(0.13f, 0.5f, 0.31f);
        [SerializeField] private Vector3 phase;

        public void Configure(Vector3 middle, Vector3 extent, Vector3 perSecond, Vector3 offset)
        {
            centre = middle;
            size = extent;
            cycles = perSecond;
            phase = offset;
        }

        /// <summary>Where the actor is at a time, in seconds.</summary>
        public void Place(double time)
        {
            Vector3 p;
            p.x = Mathf.Sin((float)(2.0 * System.Math.PI * (cycles.x * time + phase.x))) * size.x * 0.5f;
            p.y = Mathf.Sin((float)(2.0 * System.Math.PI * (cycles.y * time + phase.y))) * size.y * 0.5f;
            p.z = Mathf.Sin((float)(2.0 * System.Math.PI * (cycles.z * time + phase.z))) * size.z * 0.5f;
            transform.position = centre + p;
        }

        private void Update()
        {
            if (Application.isPlaying) Place(Time.timeAsDouble);
        }
    }
}
