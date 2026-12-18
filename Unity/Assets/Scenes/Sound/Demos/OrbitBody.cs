// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M18: a body of the Orbits environment).

using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A body of <see cref="Orbits"/>: a rigid body in the orbital plane holding one note on its own
    /// wavetable emitter. Its readings and the offsets last streamed are kept for the visuals and
    /// the tests; a contact with another body is reported to the scene once, by the body of the
    /// lower index, from inside the physics step.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class OrbitBody : MonoBehaviour
    {
        public Orbits scene;
        public int index;
        public SoundEmitter emitter;
        public TrailRenderer trail;
        public Renderer glow;

        /// <summary>The offsets last streamed on the body's voice.</summary>
        public struct Offsets
        {
            public float pitch, position, cutoff, level, warp, phase, modPitch;
        }

        public Rigidbody Body { get; private set; }
        public WavetableSynthGenerator Synth => emitter != null ? emitter.generator as WavetableSynthGenerator : null;

        public int VoiceId { get; internal set; }
        /// <summary>The note the voice was started on.</summary>
        public int BaseNote { get; internal set; }
        /// <summary>Distance to its home attractor, speed, acceleration from the attractors, in the plane.</summary>
        public float Distance { get; internal set; }
        public float Speed { get; internal set; }
        public float Acceleration { get; internal set; }
        /// <summary>Distance to the nearest other body, and its index (-1 for none).</summary>
        public float Nearest { get; internal set; }
        public int NearestIndex { get; internal set; }
        /// <summary>The pitch offset before the scale's steps, and the one sent.</summary>
        public float FreePitch { get; internal set; }
        public Offsets Sent { get; internal set; }
        public float VoicePeak { get; internal set; }
        public float VoicePosition { get; internal set; }
        public int Contacts { get; internal set; }

        void Awake() => Body = GetComponent<Rigidbody>();

        void OnCollisionEnter(Collision c)
        {
            if (scene == null || c.contactCount == 0) return;
            var other = c.rigidbody != null ? c.rigidbody.GetComponent<OrbitBody>() : null;
            if (other == null || other.index < index) return;
            Contacts++;
            scene.BodyImpact(this, other, c.GetContact(0).point, c.impulse.magnitude);
        }
    }
}
