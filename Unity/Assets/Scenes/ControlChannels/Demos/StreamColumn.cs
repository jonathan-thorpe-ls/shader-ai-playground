using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Puts a part of its pooled object at the next place of the <see cref="ColumnRow"/> above it,
    /// at the begin of each stream (Control Channels Phase 6, scene <c>1 Strike Detail</c>), and
    /// leaves it there: a history of the streams, one column each.
    /// </summary>
    public sealed class StreamColumn : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private Transform column;

        /// <summary>The place taken for the current stream.</summary>
        public int Place { get; private set; } = -1;

        public void Configure(Transform placed) => column = placed;

        public void OnStreamBegin(in StreamView stream)
        {
            ColumnRow row = GetComponentInParent<ColumnRow>();
            if (row == null || column == null) return;
            Place = row.Take();
            column.position = row.PlaceOf(Place);
            column.gameObject.SetActive(true);
        }

        public void OnStreamUpdate(in StreamView stream) { }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree()
        {
            Place = -1;
            if (column != null) column.gameObject.SetActive(false);
        }
    }
}
