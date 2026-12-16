using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Emits particles once, at the begin of its stream (plan §5.6): at a Vector3 field, as many as
    /// <c>count + perUnit × field</c>, at most <c>maximum</c>. <see cref="TotalBursts"/> counts the
    /// bursts of every instance, for the scene test.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class StreamBurst : MonoBehaviour, IStreamHandler
    {
        [SerializeField] private ParticleSystem system;
        [SerializeField] private string positionField = "point";
        [SerializeField] private string countField = "impulse";
        [SerializeField] private int count = 8;
        [SerializeField] private float perUnit = 4f;
        [SerializeField] private int maximum = 60;

        /// <summary>Bursts emitted by every instance since the last <see cref="ResetTotal"/>.</summary>
        public static int TotalBursts { get; private set; }

        public static void ResetTotal() => TotalBursts = 0;

        public void Configure(ParticleSystem particles, string position, string amount, int baseCount, float perValue, int most)
        {
            system = particles;
            positionField = position;
            countField = amount;
            count = baseCount;
            perUnit = perValue;
            maximum = most;
        }

        public void OnStreamBegin(in StreamView stream)
        {
            TotalBursts++;
            if (system == null) return;
            ChannelSchema schema = stream.Channel.Schema;
            ChannelFieldHandle position = schema.TryGetHandle(positionField, out ChannelFieldHandle p) ? p : default;
            ChannelFieldHandle amount = schema.TryGetHandle(countField, out ChannelFieldHandle a) ? a : default;
            if (position.IsValid)
                system.transform.position = stream.GetVector3(position);
            int emitted = Mathf.Clamp(count + Mathf.RoundToInt(perUnit * stream.GetFloat(amount)), 0, maximum);
            system.Emit(emitted);
        }

        public void OnStreamUpdate(in StreamView stream) { }

        public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

        public void OnStreamFree() { }
    }
}
