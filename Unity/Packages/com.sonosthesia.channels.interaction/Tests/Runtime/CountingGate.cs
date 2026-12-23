using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>A gate for tests: allows what <see cref="Allow"/> says, and counts how often it is asked.</summary>
    [AddComponentMenu("")]
    public sealed class CountingGate : InteractionGate
    {
        /// <summary>The answer the gate gives.</summary>
        public bool Allow = true;

        /// <summary>Times asked at the begin, and on a live stream.</summary>
        public int AskedAtBegin, AskedWhileLive;

        /// <summary>The last candidate asked about.</summary>
        [System.NonSerialized] public InteractionCandidate Last;

        public override bool Allows(in InteractionCandidate candidate)
        {
            if (candidate.AtBegin) AskedAtBegin++;
            else AskedWhileLive++;
            Last = candidate;
            return Allow;
        }
    }
}
