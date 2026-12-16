using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>A handler for the tests: records each call, with the stream it was given, in <see cref="Log"/>.</summary>
    [NoAutoStaticsCleanup]
    public sealed class RecordingStreamHandler : MonoBehaviour, IStreamHandler
    {
        /// <summary>The log every instance writes to; a test sets it (instances are made inside a step).</summary>
        public static List<string> Log;

        public bool RecordUpdates = true;
        [System.NonSerialized] public StreamId Current;
        public int Begins, Updates, Ends, Frees;

        public void OnStreamBegin(in StreamView stream)
        {
            Begins++;
            Current = stream.Id;
            Log?.Add($"begin {stream.Id} on {stream.Strand}");
        }

        public void OnStreamUpdate(in StreamView stream)
        {
            Updates++;
            if (RecordUpdates)
                Log?.Add($"update {stream.Id} {stream.Phase}");
        }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason)
        {
            Ends++;
            Log?.Add($"end {stream.Id} {reason}");
        }

        public void OnStreamFree()
        {
            Frees++;
            Log?.Add($"free {Current}");
            Current = default;
        }
    }
}
