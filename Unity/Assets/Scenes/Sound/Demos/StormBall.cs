// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: a ball of the Storm environment's debris).

using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A steel ball of <see cref="Storm"/>'s debris. It reports its collisions with the plates to
    /// the scene: a landing or a hit strikes the plate (timed from its physics step), and rolling on
    /// the floor scrapes it, as the marbles of <c>ScrapeTable</c> do.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class StormBall : MonoBehaviour
    {
        [System.NonSerialized] public Storm scene;
        [System.NonSerialized] public int index;

        public Rigidbody Body { get; private set; }

        /// <summary>The floor contact this ball holds on the floor's resonator, 0 for none.</summary>
        public int ContactId { get; internal set; }
        public ScrapeContact Slide { get; internal set; }
        public bool Sliding { get; internal set; }
        internal float stillFor;
        internal double touchingSince = -1;
        internal bool awaitingImpact;
        internal double lastStrike = double.NegativeInfinity;
        public int Hits { get; internal set; }

        void Awake() => Body = GetComponent<Rigidbody>();

        void OnCollisionEnter(Collision c)
        {
            if (scene != null) scene.BallEnter(this, c);
        }

        void OnCollisionStay(Collision c)
        {
            if (scene != null) scene.BallStay(this, c);
        }

        void OnCollisionExit(Collision c)
        {
            if (scene != null) scene.BallExit(this, c);
        }
    }
}
