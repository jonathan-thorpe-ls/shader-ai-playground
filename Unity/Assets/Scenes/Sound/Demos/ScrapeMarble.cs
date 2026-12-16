// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, M15).

using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A marble of the <c>ScrapeTable</c> scene: hands its collisions to the <see cref="ScrapeTable"/>
    /// that dropped it, which turns a landing on the bar into a strike and a marble resting on the
    /// bar into a contact. Holds the state the table keeps for it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ScrapeMarble : MonoBehaviour
    {
        public ScrapeTable table;

        Rigidbody _body;
        Renderer _renderer;

        public Rigidbody Body => _body != null ? _body : _body = GetComponent<Rigidbody>();
        public Renderer Renderer => _renderer != null ? _renderer : _renderer = GetComponent<Renderer>();

        /// <summary>The order the marble was dropped in, from 1.</summary>
        public int Number { get; internal set; }
        /// <summary>The resonator contact it holds while resting on the bar; 0 for none.</summary>
        public int ContactId { get; internal set; }
        /// <summary>Strikes it made.</summary>
        public int Strikes { get; internal set; }
        /// <summary>Times it flashed at its <c>Struck</c> event.</summary>
        public int Flashes { get; internal set; }
        /// <summary>The contact it would hold, from its last physics step on the bar.</summary>
        public ScrapeContact Slide { get; internal set; }
        /// <summary>True while it rests on the bar (in contact longer than the table's settle time).</summary>
        public bool Sliding { get; internal set; }

        internal double touchingSince = -1;
        /// <summary>True from the start of a touch of the bar until its impact is found (or the touch settles).</summary>
        internal bool awaitingImpact;
        internal float flash;
        /// <summary>Seconds it has been on the bar and still (or off it), reset while it rolls or slides.</summary>
        internal float stillFor;

        void OnCollisionEnter(Collision collision)
        {
            if (table != null) table.MarbleHit(this, collision);
        }

        void OnCollisionStay(Collision collision)
        {
            if (table != null) table.MarbleStay(this, collision);
        }

        void OnCollisionExit(Collision collision)
        {
            if (table != null) table.MarbleLeft(this, collision);
        }
    }
}
