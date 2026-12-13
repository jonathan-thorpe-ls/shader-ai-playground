// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Runtime synth panel (phase 2 plan §7.5): put it beside a <see cref="PanelRenderer"/> whose
    /// visual tree is <c>SubtractiveSynthPanel.uxml</c>, or <c>SynthKeyboard.uxml</c> for a
    /// keyboard on a panel of its own. Binds the parameter controls and the
    /// monitors to <see cref="synth"/> (<see cref="SubtractiveSynthBinding"/>) and the keyboard
    /// and wheels (<see cref="SynthKeyboardInput"/>), and polls the monitors every frame. The
    /// bindings are made again after a live reload of the UXML.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class SubtractiveSynthPanel : MonoBehaviour
    {
        public const string PanelUssClassName = "synth-panel";
        /// <summary>Added by this component: the panel fills its runtime panel.</summary>
        public const string ScreenUssClassName = "synth-panel--screen";
        /// <summary>Added by the Inspector: no keyboard, scope or meter.</summary>
        public const string InspectorUssClassName = "synth-panel--inspector";
        /// <summary>Added when <see cref="showKeyboard"/> is off: the keyboard is shown by another panel.</summary>
        public const string NoKeyboardUssClassName = "synth-panel--no-keyboard";
        /// <summary>The root of <c>SynthKeyboard.uxml</c>, when it is a panel of its own.</summary>
        public const string KeyboardPanelUssClassName = "synth-keyboard-panel";

        public SubtractiveSynthGenerator synth;
        [Tooltip("Show and connect the keyboard and wheels of this panel. Off when another panel shows them.")]
        public bool showKeyboard = true;
        [Tooltip("Semitones at full pitch wheel.")]
        public float bendRangeSemitones = 2f;
        [Tooltip("LFO to pitch, in semitones, at full modulation wheel.")]
        public float modWheelSemitones = 1f;

        PanelRenderer _renderer;
        SubtractiveSynthBinding _binding;
        SynthKeyboardInput _keyboard;
        SynthPresetBar _presetBar;

        public SubtractiveSynthBinding Binding => _binding;
        /// <summary>The preset bar, when the synth has a <see cref="SynthPresets"/> and the layout a bar.</summary>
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
            VisualElement top = root.Q(className: PanelUssClassName) ?? root.Q(className: KeyboardPanelUssClassName);
            top?.AddToClassList(ScreenUssClassName);
            root.Q(className: PanelUssClassName)?.EnableInClassList(NoKeyboardUssClassName, !showKeyboard);
            if (synth == null) return;
            _binding = new SubtractiveSynthBinding(root, synth);
            if (showKeyboard)
            {
                _keyboard = new SynthKeyboardInput(synth, root.Q<PianoKeyboard>("keyboard"), root.Q<Wheel>("pitchWheel"), root.Q<Wheel>("modWheel"))
                {
                    BendRangeSemitones = bendRangeSemitones,
                    ModWheelSemitones = modWheelSemitones,
                };
            }
            Label title = root.Q<Label>("patchName");
            if (title != null) title.text = synth.initialPatch != null ? synth.initialPatch.name : "";
            SynthPresets presets = synth.GetComponent<SynthPresets>();
            if (presets != null && root.Q("presetBar") != null) _presetBar = new SynthPresetBar(root, presets);
            else
            {
                // No presets on this synth: the name stays, the preset buttons go.
                root.Query(className: "synth-presets__row").ForEach(e => e.style.display = DisplayStyle.None);
                root.Query(className: "synth-presets__step").ForEach(e => e.style.display = DisplayStyle.None);
            }
        }

        void Update()
        {
            _binding?.Poll(Time.unscaledDeltaTime);
        }
    }
}
