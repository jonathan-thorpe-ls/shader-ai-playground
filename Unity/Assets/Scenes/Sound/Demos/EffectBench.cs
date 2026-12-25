// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 8 plan §5.7, M7: the EffectBench scene).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>Something the bench plays through its effects: a clip, or a patch of the wavetable instrument.</summary>
    [Serializable]
    public sealed class BenchSource
    {
        public string label = "";
        [Tooltip("A clip, looped. None: the patch below is played.")]
        public AudioClip clip;
        [Tooltip("Where in the clip to begin, in seconds.")]
        public float startSeconds;
        [Tooltip("A factory patch of the wavetable instrument, played with its category's phrase.")]
        public TextAsset patch;
    }

    /// <summary>
    /// The EffectBench scene (sound phase 8, M7): one <see cref="AudioSource"/> with a
    /// <see cref="SoundEffects"/> beside it, whose sound is a track, a stem or an instrument playing a
    /// phrase, chosen by a button; and a bypass, which is the component switched off. The panel of
    /// the effects and its presets are the <c>EffectsPanel</c> beside this.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class EffectBench : MonoBehaviour
    {
        const string ActiveUssClassName = "effect-bench__source--active";
        /// <summary>Between the end of a phrase and its next start: room for a tail to be heard.</summary>
        const float PhraseRest = 1.5f;

        public SoundEffects effects;
        public WavetableSynthGenerator synth;
        public SequenceSynthInput sequence;
        public List<BenchSource> sources = new List<BenchSource>();
        [Tooltip("The source that plays at the start.")]
        public int first;

        readonly List<Button> _buttons = new List<Button>();
        [NonSerialized] PanelRenderer _renderer;
        Toggle _bypass;
        Slider _volume;

        /// <summary>The source playing, an index into <see cref="sources"/>; -1 before the first.</summary>
        public int Current { get; private set; } = -1;

        void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
        }

        void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
        }

        void Start() => Choose(first);

        /// <summary>Plays another source through the same effects, whose tail of the last one goes on.</summary>
        public void Choose(int index)
        {
            if (index < 0 || index >= sources.Count || index == Current) return;
            BenchSource chosen = sources[index];
            AudioSource source = effects.Source;
            sequence.enabled = false;
            if (chosen.clip != null)
            {
                source.Stop();
                source.generator = null;
                source.clip = chosen.clip;
                source.loop = true;
                source.time = Mathf.Clamp(chosen.startSeconds, 0f, Mathf.Max(0f, chosen.clip.length - 0.1f));
                source.Play();
            }
            else
            {
                SynthPatch patch = SynthPatch.FromJson(chosen.patch.text);
                synth.ApplyPatch(patch);
                if (!ReferenceEquals(source.generator, synth) || !source.isPlaying)
                {
                    source.Stop();
                    source.clip = null;
                    source.generator = synth;
                    source.Play();
                }
                sequence.synth = synth;
                sequence.parameters = new List<SequenceParameter>();
                sequence.notes = SynthPresets.SequenceOf(StandardPhrases.ForCategory(patch.Category), out float seconds);
                sequence.loop = true;
                sequence.loopSeconds = seconds + PhraseRest;
                sequence.enabled = true;
            }
            Current = index;
            Show();
        }

        /// <summary>The sound without its effects.</summary>
        public bool Bypass
        {
            get => !effects.enabled;
            set
            {
                effects.enabled = !value;
                Show();
            }
        }

        void OnReload(PanelRenderer panel, VisualElement root, int version)
        {
            _buttons.Clear();
            VisualElement row = root.Q("benchSources");
            _bypass = root.Q<Toggle>("benchBypass");
            _volume = root.Q<Slider>("benchVolume");
            if (row != null)
            {
                row.Clear();
                for (int i = 0; i < sources.Count; i++)
                {
                    int index = i;
                    var button = new Button(() => Choose(index)) { text = sources[i].label, name = "source" + i };
                    button.AddToClassList("effect-bench__source");
                    row.Add(button);
                    _buttons.Add(button);
                }
            }
            _bypass?.RegisterValueChangedCallback(e => Bypass = e.newValue);
            _volume?.RegisterValueChangedCallback(e => effects.Source.volume = e.newValue);
            Show();
        }

        void Show()
        {
            for (int i = 0; i < _buttons.Count; i++) _buttons[i].EnableInClassList(ActiveUssClassName, i == Current);
            _bypass?.SetValueWithoutNotify(Bypass);
            if (effects != null) _volume?.SetValueWithoutNotify(effects.Source.volume);
        }
    }
}
