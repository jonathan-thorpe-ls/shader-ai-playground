// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13): what the generators share. Since phase
// 8 (M5) all of it that is not about generating is in SynthHostBase.

using Unity.IntegerTime;
using UnityEngine;
using UnityEngine.Audio;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What every instrument's generator shares (phase 4 plan §5.6, M13): it plays on its
    /// <see cref="AudioSource"/>, and has all of <see cref="SynthHostBase"/>. An instrument derives
    /// from it, makes its control struct from the <see cref="SynthControlCore"/> it is given in
    /// <see cref="CreateInstance(ControlContext, AudioFormat?, GeneratorInstance.CreationParameters, SynthControlCore)"/>,
    /// and adds its own events and parameters.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public abstract class SynthGeneratorBase : SynthHostBase, IAudioGenerator
    {
        [Header("Playing")]
        [Tooltip("Assigns this generator to the AudioSource and plays it on enable.")]
        public bool playOnEnable = true;
        public uint seed = 1;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        protected sealed override ProcessorInstance Instance => Source.generatorInstance;

        public GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters) => CreateInstance(context, nestedFormat, creationParameters, BeginInstance());

        /// <summary>The instrument's instance, its control struct holding <paramref name="core"/> (the link's reference and the capture are now its own).</summary>
        private protected abstract GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core);

        protected override void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            base.OnEnable();
            if (!playOnEnable) return;
            Source.generator = this;
            Source.Play();
        }

        protected override void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            base.OnDisable();
        }

        /// <summary>A reset of the audio settings disposes the instance and stops the source (plan M4); play again.</summary>
        void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (isActiveAndEnabled && Source.generator == (IAudioGenerator)this) Source.Play();
        }
    }
}
