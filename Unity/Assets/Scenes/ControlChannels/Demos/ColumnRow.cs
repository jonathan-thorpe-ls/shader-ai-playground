using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// A row of places for the columns of <see cref="StreamColumn"/> (Control Channels Phase 6):
    /// each new stream takes the next place, from left to right, and the row starts again at the
    /// left when it is full, so the last <see cref="Count"/> streams stand side by side.
    /// </summary>
    public sealed class ColumnRow : MonoBehaviour
    {
        [SerializeField] private int count = 8;
        [SerializeField] private Vector3 spacing = new(0.25f, 0f, 0f);

        private int _next;

        public int Count => count;
        /// <summary>Places taken since the start.</summary>
        public int Taken => _next;

        public void Configure(int places, Vector3 step)
        {
            count = Mathf.Max(1, places);
            spacing = step;
        }

        /// <summary>The world position of a place.</summary>
        public Vector3 PlaceOf(int index) => transform.TransformPoint(spacing * (index % count));

        /// <summary>Takes the next place and returns its index.</summary>
        public int Take() => _next++ % count;

        private void OnEnable() => _next = 0;
    }
}
