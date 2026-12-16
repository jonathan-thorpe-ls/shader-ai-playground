using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>A handler that would keep its object if it could: it reactivates the object when freed.</summary>
    public sealed class StubbornHandler : MonoBehaviour, IStreamHandler
    {
        public void OnStreamBegin(in StreamView stream) { }
        public void OnStreamUpdate(in StreamView stream) { }
        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }
        public void OnStreamFree() => gameObject.SetActive(true);
    }
}
