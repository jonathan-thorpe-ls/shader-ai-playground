// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14), after SemiModularSynthPanel.

using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Runtime panel of the semi-modular synth (phase 8 plan §5.6): put it beside a
    /// <see cref="PanelRenderer"/> whose visual tree is <c>SemiModularSynthPanel.uxml</c>. On each load
    /// of the document it builds the pages and the macro strip (<see cref="SemiModularPanelLayout"/>),
    /// binds them to <see cref="synth"/> (<see cref="SemiModularBinding"/>), the keyboard and wheels
    /// (<see cref="PianoKeyboardInput"/>) and the preset bar (<see cref="SynthPresetBar"/>, when the
    /// synth has <see cref="SynthPresets"/>). Every frame it polls the monitors and sends the
    /// expressions of dragged notes. It has no phone layout.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Semi-Modular Synth Panel")]
    public sealed class SemiModularSynthPanel : MonoBehaviour
    {
        public SemiModularSynthGenerator synth;
        [Tooltip("Semitones at full pitch wheel.")]
        public float bendRangeSemitones = 2f;

        [System.NonSerialized] PanelRenderer _renderer;
        SemiModularBinding _binding;
        PianoKeyboardInput _keyboard;
        SynthPresetBar _presetBar;

        public SemiModularBinding Binding => _binding;
        /// <summary>What the last load built: the tabs, where each parameter went, and the Other section's parameters.</summary>
        public ParamPanel Pages { get; private set; }
        public SynthPresetBar PresetBar => _presetBar;
        public PianoKeyboardInput KeyboardInput => _keyboard;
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
            _keyboard?.Dispose();
            _keyboard = null;
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Unbind();
            Root = root;
            root.Q(className: SubtractiveSynthPanel.PanelUssClassName)?.AddToClassList(SubtractiveSynthPanel.ScreenUssClassName);
            Pages = SemiModularPanelLayout.Populate(root);
            if (synth == null) return;
            _binding = new SemiModularBinding(root, synth);
            _keyboard = new PianoKeyboardInput(synth, root.Q<PianoKeyboard>("keyboard"), root.Q<Wheel>("pitchWheel"), root.Q<Wheel>("modWheel"))
            {
                BendRangeSemitones = bendRangeSemitones,
            };
            Label patchName = root.Q<Label>("patchName");
            if (patchName != null) patchName.text = synth.initialPatch != null ? synth.initialPatch.name : "";
            SynthPresets presets = synth.GetComponent<SynthPresets>();
            if (presets != null && root.Q("presetBar") != null) _presetBar = new SynthPresetBar(root, presets);
            else
            {
                root.Query(className: "synth-presets__row").ForEach(e => e.style.display = DisplayStyle.None);
                root.Query(className: "synth-presets__step").ForEach(e => e.style.display = DisplayStyle.None);
            }
        }

        void Update()
        {
            _binding?.Poll(Time.unscaledDeltaTime);
            _keyboard?.Flush();
        }
    }
}
