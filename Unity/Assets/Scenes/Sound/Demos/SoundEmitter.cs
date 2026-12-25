// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16).

using System;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A generator on a positioned source (phase 5 plan §5.13, D17): an instrument of an
    /// environment that Unity places in space. It sets its <see cref="AudioSource"/> to Unity's own
    /// 3D panning (spatial blend 1, logarithmic roll-off, Doppler 0, no spread), which phase 5's
    /// spike 2 measured: the level falls as -20 log10 of the distance past
    /// <see cref="minDistance"/>, the balance follows the azimuth, and a stereo generator is summed
    /// to mono. Each frame it reads the generator's output peaks, for the visuals and the band.
    /// Its <see cref="role"/> names its part in the scene's moods (<see cref="EnvironmentDirector"/>).
    /// It also streams a parameter named by its id to whichever instrument it holds. Its
    /// <see cref="Send"/>, when it has one, takes the place of its patches' own reverbs
    /// (<see cref="EnvironmentReverb"/>).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class SoundEmitter : MonoBehaviour
    {
        public SynthGeneratorBase generator;
        [Tooltip("The emitter's part in the moods: each mood gives a patch and energy ranges per role.")]
        public string role = "";
        [Tooltip("Distance, in metres, within which the level does not fall (AudioSource.minDistance).")]
        public float minDistance = 1f;
        [Tooltip("Distance, in metres, past which the level stops falling (AudioSource.maxDistance).")]
        public float maxDistance = 200f;
        [Tooltip("Release of the peak follower, in seconds.")]
        public float peakRelease = 0.12f;

        long _cursor;
        float _peak;

        /// <summary>The output peak of both channels, held and released over <see cref="peakRelease"/> (linear, 0 when silent).</summary>
        public float Peak => _peak;
        /// <summary>The peaks of the blocks read this frame (linear), for a meter.</summary>
        public float FramePeakLeft { get; private set; }
        public float FramePeakRight { get; private set; }
        /// <summary>The samples the host clamped since the instance started.</summary>
        public long ClampedSamples { get; private set; }
        /// <summary>The send to the reverb the scene shares; null where each patch keeps its own.</summary>
        public SoundSend Send { get; private set; }
        /// <summary>What the director took from the patch's master gain with its reverb, in decibels (0 or less).</summary>
        public float ReverbTrimDb { get; internal set; }
        public AudioSource Source => generator != null ? generator.Source : GetComponent<AudioSource>();

        void Awake()
        {
            if (generator == null) generator = GetComponent<SynthGeneratorBase>();
            Send = GetComponent<SoundSend>();
            Configure();
        }

        /// <summary>Sets the source to the environments' spatial settings (D17).</summary>
        public void Configure()
        {
            AudioSource source = GetComponent<AudioSource>();
            if (source == null) return;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = Mathf.Max(0.01f, minDistance);
            source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
            source.dopplerLevel = 0f;
            source.spread = 0f;
        }

        void Update()
        {
            float left = 0f, right = 0f;
            if (generator != null && generator.ReadPeaks(ref _cursor, out left, out right, out long clamped))
                ClampedSamples = clamped;
            FramePeakLeft = left;
            FramePeakRight = right;
            float fall = peakRelease > 0f ? Mathf.Exp(-Time.unscaledDeltaTime / peakRelease) : 0f;
            _peak = Mathf.Max(Mathf.Max(left, right), _peak * fall);
        }

        /// <summary>
        /// The factor for a strike on the emitter's resonator (<see cref="ResonatorStrikeBound"/>), 1 for
        /// another instrument. The master gain is the one its patch asks for: what was taken from it
        /// with the reverb lowers the strike's sound and must not raise its strength.
        /// </summary>
        public float StrikeScale => generator is ResonatorGenerator r
            ? ResonatorStrikeBound.Scale(r.GetParameterTarget(ResonatorParam.DecaySeconds), r.GetParameterTarget(ResonatorParam.MasterGainDb) - ReverbTrimDb)
            : 1f;

        // ---- Parameters by id, whatever the instrument ----

        /// <summary>
        /// The index of a parameter of the emitter's instrument from its id (as in a patch, for
        /// example <c>Macro1</c>). Resolve once, at setup: it compares strings.
        /// </summary>
        public bool TryParameter(string id, out int index)
        {
            index = -1;
            switch (generator)
            {
                case WavetableSynthGenerator _:
                    if (!WavetableParameters.TryParse(id, out WavetableParam w)) return false;
                    index = (int)w;
                    return true;
                case ResonatorGenerator _:
                    if (!ResonatorParameters.TryParse(id, out ResonatorParam r)) return false;
                    index = (int)r;
                    return true;
                case SubtractiveSynthGenerator _:
                    if (!Enum.TryParse(id, false, out SubtractiveParam s) || !Enum.IsDefined(typeof(SubtractiveParam), s)) return false;
                    index = (int)s;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Streams a parameter (from <see cref="TryParameter"/>): ramped from its last value to this one over the frame.</summary>
        public void StreamParameter(int index, float value)
        {
            switch (generator)
            {
                case WavetableSynthGenerator w: w.StreamParameter((WavetableParam)index, value); break;
                case ResonatorGenerator r: r.StreamParameter((ResonatorParam)index, value); break;
                case SubtractiveSynthGenerator s: s.StreamParameter((SubtractiveParam)index, value); break;
            }
        }

        /// <summary>The value a parameter is moving to (from <see cref="TryParameter"/>); NaN for an unknown instrument.</summary>
        public float GetParameterTarget(int index)
        {
            switch (generator)
            {
                case WavetableSynthGenerator w: return w.GetParameterTarget((WavetableParam)index);
                case ResonatorGenerator r: return r.GetParameterTarget((ResonatorParam)index);
                case SubtractiveSynthGenerator s: return s.GetParameterTarget((SubtractiveParam)index);
                default: return float.NaN;
            }
        }
    }
}
