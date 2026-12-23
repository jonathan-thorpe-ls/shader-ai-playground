// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13), after SubtractiveSynthPanel.

using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Runtime panel of the wavetable synth (phase 5 plan §5.11): put it beside a
    /// <see cref="PanelRenderer"/> whose visual tree is <c>WavetableSynthPanel.uxml</c> or
    /// <c>WavetableSynthCompact.uxml</c> (the phone layout; <see cref="SynthLayoutChooser"/> picks
    /// between the two). On each load of the document it builds the pages and the macro strip
    /// (<see cref="WavetablePanelLayout.Populate"/>), binds them to <see cref="synth"/>
    /// (<see cref="WavetableBinding"/>), the keyboard and wheels
    /// (<see cref="SynthKeyboardInput"/>), the preset bar (<see cref="SynthPresetBar"/>, when the
    /// synth has <see cref="SynthPresets"/>) and, on the phone, the band and overlay
    /// (<see cref="SynthCompactLayout"/>). Every frame it polls the monitors and sends the
    /// expressions of dragged notes; Android Back (Escape) closes the overlay.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Wavetable Synth Panel")]
    public sealed class WavetableSynthPanel : MonoBehaviour
    {
        public WavetableSynthGenerator synth;
        [Tooltip("Semitones at full pitch wheel.")]
        public float bendRangeSemitones = 2f;

        PanelRenderer _renderer;
        WavetableBinding _binding;
        SynthKeyboardInput _keyboard;
        SynthPresetBar _presetBar;
        SynthCompactLayout _compact;

        public WavetableBinding Binding => _binding;
        /// <summary>What the last load built: the tabs, where each parameter went, and the Other section's parameters.</summary>
        public ParamPanel Pages { get; private set; }
        public SynthCompactLayout Compact => _compact;
        public SynthPresetBar PresetBar => _presetBar;
        public SynthKeyboardInput KeyboardInput => _keyboard;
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
            _compact?.Dispose();
            _compact = null;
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
            bool compact = root.Q(className: SynthCompactLayout.UssClassName) != null;
            root.Q(className: SubtractiveSynthPanel.PanelUssClassName)?.AddToClassList(SubtractiveSynthPanel.ScreenUssClassName);
            Pages = WavetablePanelLayout.Populate(root);
            if (synth == null) return;
            _binding = new WavetableBinding(root, synth);
            _keyboard = new SynthKeyboardInput(synth, root.Q<PianoKeyboard>("keyboard"), root.Q<Wheel>("pitchWheel"), root.Q<Wheel>("modWheel"))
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
            if (compact) _compact = new SynthCompactLayout(root, synth);
        }

        void Update()
        {
            _binding?.Poll(Time.unscaledDeltaTime);
            _keyboard?.Flush();
            _compact?.Update();
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) _compact?.Back();
        }
    }
}
