// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13): the resonator's counterpart of SubtractiveSynthPanel.

using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Runtime resonator panel (phase 4 plan §5.6): put it beside a <see cref="PanelRenderer"/>
    /// whose visual tree is <c>ResonatorPanel.uxml</c>. Binds the parameter controls and the
    /// monitors to <see cref="resonator"/> (<see cref="ResonatorBinding"/>), and the preset bar to
    /// its <see cref="SynthPresets"/> when it has one; every frame polls the monitors. The bindings
    /// are made again after a live reload of the UXML.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Resonator Panel")]
    public sealed class ResonatorPanel : MonoBehaviour
    {
        public const string PanelUssClassName = "resonator-panel";

        public ResonatorGenerator resonator;
        [Tooltip("Shown in the label named sceneName, where the layout has one. Empty leaves the label as it is.")]
        public string title = "";

        PanelRenderer _renderer;
        ResonatorBinding _binding;
        SynthPresetBar _presetBar;

        public ResonatorBinding Binding => _binding;
        /// <summary>The preset bar, when the resonator has a <see cref="SynthPresets"/> and the layout a bar.</summary>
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

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Unbind();
            Root = root;
            root.Q(className: PanelUssClassName)?.AddToClassList(SubtractiveSynthPanel.ScreenUssClassName);
            Label sceneName = root.Q<Label>("sceneName");
            if (sceneName != null && !string.IsNullOrEmpty(title)) sceneName.text = title;
            if (resonator == null) return;
            _binding = new ResonatorBinding(root, resonator);
            Label patchName = root.Q<Label>("patchName");
            if (patchName != null) patchName.text = resonator.initialPatch != null ? resonator.initialPatch.name : "";
            SynthPresets presets = resonator.GetComponent<SynthPresets>();
            if (presets != null && root.Q("presetBar") != null) _presetBar = new SynthPresetBar(root, presets);
            else
            {
                root.Query(className: "synth-presets__row").ForEach(e => e.style.display = DisplayStyle.None);
                root.Query(className: "synth-presets__step").ForEach(e => e.style.display = DisplayStyle.None);
            }
        }

        void Update() => _binding?.Poll(Time.unscaledDeltaTime);
    }
}
