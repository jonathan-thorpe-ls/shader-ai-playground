// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: an electrode of the Storm environment).

using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// An electrode of <see cref="Storm"/>: a post whose top gathers charge, of one polarity. An
    /// arc joins two of opposite polarity when the charges of both pass the threshold together.
    /// </summary>
    public sealed class StormElectrode : MonoBehaviour
    {
        [Tooltip("Where arcs start and end.")]
        public Transform top;
        public Renderer glow;
        [Tooltip("+1 or −1: arcs join electrodes of opposite polarity.")]
        public int polarity = 1;

        [System.NonSerialized] public int index;

        /// <summary>The gathered charge, from 0; reset by a discharge.</summary>
        public float Charge { get; internal set; }
        /// <summary>Held by a pointer: it charges fast and does not discharge by itself.</summary>
        public bool Held { get; internal set; }
        public int HeldBy { get; internal set; } = -1;
        /// <summary>Arcs this electrode has been an end of.</summary>
        public int Discharges { get; internal set; }

        public Vector3 Tip => top != null ? top.position : transform.position;
    }
}
