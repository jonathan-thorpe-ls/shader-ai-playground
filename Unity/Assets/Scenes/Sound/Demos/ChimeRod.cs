// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M17: a rod of the Drift scene's chime).

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A rod of <c>Drift</c>'s chime: a capsule hung from its top on a joint, with its own
    /// resonator (a <see cref="SoundEmitter"/> on the same object). It tells the scene each impact
    /// with its impulse and the place along the rod, from inside the physics step. With short
    /// physics steps a contact is often made within the contact offset, before the bodies meet,
    /// and its first step's impulse is 0; the impact comes in a following step, so a touch waits
    /// for its first impulse (as <c>ScrapeTable</c>'s marbles do).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ChimeRod : MonoBehaviour
    {
        public Drift scene;
        public int index;
        public SoundEmitter emitter;

        const int Tracked = 4;
        readonly Collider[] _awaiting = new Collider[Tracked];

        /// <summary>The rod's flash, from 1 at its Struck event down to 0; set by the scene.</summary>
        [System.NonSerialized] public float flash;
        /// <summary>Impacts found and Struck events flashed.</summary>
        public int Impacts { get; internal set; }
        public int Flashes { get; private set; }

        public Rigidbody Body { get; private set; }
        public CapsuleCollider Capsule { get; private set; }
        public Renderer Visual { get; private set; }

        /// <summary>The engine frames of the last <see cref="StruckHeld"/> Struck events, latest last.</summary>
        public const int StruckHeld = 64;
        readonly long[] _struck = new long[StruckHeld];
        ResonatorState _state;

        /// <summary>The engine frame of the <paramref name="back"/>-th latest Struck event (0 the latest).</summary>
        public long StruckFrame(int back) => _struck[((Flashes - 1 - back) % StruckHeld + StruckHeld) % StruckHeld];

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            Capsule = GetComponent<CapsuleCollider>();
            Visual = GetComponent<Renderer>();
            _state = GetComponent<ResonatorState>();
        }

        void OnEnable()
        {
            if (_state != null) _state.Struck += OnStruck;
        }

        void OnDisable()
        {
            if (_state != null) _state.Struck -= OnStruck;
        }

        void OnStruck(VoiceEvent e)
        {
            _struck[Flashes % StruckHeld] = e.frame;
            Flashes++;
            flash = 1f;
        }

        /// <summary>The place along the rod of a world point: 0 at the top, 1 at the bottom.</summary>
        public float Along(Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            float half = Capsule != null ? Capsule.height * 0.5f : 1f;
            return Mathf.Clamp01((half - local.y) / (2f * half));
        }

        void OnCollisionEnter(Collision c)
        {
            if (!TryImpact(c)) Await(c.collider);
        }

        void OnCollisionStay(Collision c)
        {
            if (!IsAwaiting(c.collider)) return;
            if (TryImpact(c)) Clear(c.collider);
        }

        void OnCollisionExit(Collision c) => Clear(c.collider);

        bool TryImpact(Collision c)
        {
            if (scene == null || c.contactCount == 0) return false;
            float impulse = c.impulse.magnitude;
            if (impulse <= 0f) return false;
            Impacts++;
            scene.RodImpact(this, Along(c.GetContact(0).point), impulse);
            return true;
        }

        // References compared with ReferenceEquals: no engine call, no allocation.
        bool IsAwaiting(Collider other)
        {
            for (int i = 0; i < Tracked; i++) if (ReferenceEquals(_awaiting[i], other)) return true;
            return false;
        }

        void Await(Collider other)
        {
            if (IsAwaiting(other)) return;
            for (int i = 0; i < Tracked; i++)
                if (ReferenceEquals(_awaiting[i], null)) { _awaiting[i] = other; return; }
            _awaiting[0] = other;
        }

        void Clear(Collider other)
        {
            for (int i = 0; i < Tracked; i++) if (ReferenceEquals(_awaiting[i], other)) _awaiting[i] = null;
        }
    }
}
