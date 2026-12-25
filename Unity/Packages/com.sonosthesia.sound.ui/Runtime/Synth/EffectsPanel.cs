// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M7), after ResonatorPanel.

using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Runtime panel of a chain of effects (phase 8 plan §5.6): put it beside a
    /// <see cref="PanelRenderer"/> whose visual tree is <c>EffectsPanel.uxml</c>, or one that holds
    /// it, and name the <see cref="SoundEffects"/> or the <see cref="SoundBus"/> it shows. The preset
    /// bar shows the <see cref="SynthPresets"/> that is for these effects, when there is one.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Effects Panel")]
    public sealed class EffectsPanel : MonoBehaviour
    {
        public const string PanelUssClassName = "effects-panel";

        public EffectHostBase effects;
        [Tooltip("Shown in the label named effectsTitle. Empty leaves the label as it is.")]
        public string title = "";

        [System.NonSerialized] PanelRenderer _renderer;
        EffectsBinding _binding;
        SynthPresetBar _presetBar;

        public EffectsBinding Binding => _binding;
        public SynthPresetBar PresetBar => _presetBar;
        public VisualElement Root { get; private set; }

        void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
        }

        void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
            Unbind();
        }

        void Unbind()
        {
            _presetBar?.Dispose();
            _presetBar = null;
            _binding?.Dispose();
            _binding = null;
        }

        /// <summary>The presets on the effects' object that are for them, and not for an instrument beside them.</summary>
        public static SynthPresets PresetsOf(EffectHostBase effects)
        {
            foreach (SynthPresets p in effects.GetComponents<SynthPresets>())
                if (p.Generator == effects) return p;
            return null;
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Unbind();
            Root = root;
            root.Q(className: PanelUssClassName)?.AddToClassList(SubtractiveSynthPanel.ScreenUssClassName);
            Label heading = root.Q<Label>("effectsTitle");
            if (heading != null && !string.IsNullOrEmpty(title)) heading.text = title;
            if (effects == null) return;
            _binding = new EffectsBinding(root, effects);
            SynthPresets presets = PresetsOf(effects);
            if (presets != null && root.Q("presetBar") != null) _presetBar = new SynthPresetBar(root, presets);
            else root.Query(className: "synth-presets__row").ForEach(e => e.style.display = DisplayStyle.None);
        }

        void Update() => _binding?.Poll(Time.unscaledDeltaTime);
    }
}
