// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Runtime synth panel (phase 2 plan §7.5): put it beside a <see cref="PanelRenderer"/> whose
    /// visual tree is <c>SubtractiveSynthPanel.uxml</c>, <c>SubtractiveSynthCompact.uxml</c> (the
    /// phone layout, phase 3 plan §5.3; <see cref="SynthLayoutChooser"/> picks between the two),
    /// or <c>SynthKeyboard.uxml</c> for a keyboard on a panel of its own. Binds the parameter
    /// controls and the monitors to <see cref="synth"/> (<see cref="SubtractiveSynthBinding"/>)
    /// and the keyboard and wheels (<see cref="PianoKeyboardInput"/>), and every frame polls the
    /// monitors and sends the expressions of dragged notes. The compact layout gets its band and
    /// overlay from <see cref="SynthCompactLayout"/>; Android Back (Escape) closes the overlay.
    /// The bindings are made again after a live reload of the UXML, or a change of layout.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Subtractive Synth Panel")]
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
        [Tooltip("Shown in the label named sceneName, where the layout has one (the band of a demo scene, SynthBand.uxml). Empty leaves the label as it is.")]
        public string title = "";
        [Tooltip("How a touch on the pad plays the synth, where the layout has a TouchPad named pad (the TouchSurface scene, phase 4).")]
        public SynthTouchMapping touchMapping = SynthTouchMapping.Default;
        [Tooltip("A resonator the band's switch can give the pad to instead of the synth, where the layout has an instrumentSwitch (the TouchSurface scene, phase 4, M14). None: the switch is hidden.")]
        public ResonatorGenerator resonator;
        [Tooltip("How a touch on the pad plays the resonator.")]
        public ResonatorTouchMapping resonatorMapping = ResonatorTouchMapping.Default;
        [Tooltip("A wavetable instrument the band's switch can also give the pad to (the TouchSurface scene, phase 5, M15). None: its choice is hidden.")]
        public WavetableSynthGenerator wavetable;
        [Tooltip("How a touch on the pad plays the wavetable instrument.")]
        public WavetableTouchMapping wavetableMapping = WavetableTouchMapping.Default;

        PanelRenderer _renderer;
        SubtractiveSynthBinding _binding;
        PianoKeyboardInput _keyboard;
        SynthPresetBar _presetBar;
        SynthCompactLayout _compact;
        SubtractiveTouchSurface _touch;
        TouchInstrumentSwitch _switch;
        TouchInstrument _instrument = TouchInstrument.Synth;

        public SubtractiveSynthBinding Binding => _binding;
        /// <summary>The compact layout's driver, while the compact document is loaded.</summary>
        public SynthCompactLayout Compact => _compact;
        /// <summary>The preset bar, when the synth has a <see cref="SynthPresets"/> and the layout a bar.</summary>
        public SynthPresetBar PresetBar => _presetBar;
        public PianoKeyboardInput KeyboardInput => _keyboard;
        /// <summary>The pad's synth binding, while the layout has a pad named <c>pad</c> and the synth plays it.</summary>
        public SubtractiveTouchSurface TouchSurface => _switch != null ? _switch.SynthSurface : _touch;
        /// <summary>The choice of instrument, when there is a resonator and the layout a switch (phase 4, M14).</summary>
        public TouchInstrumentSwitch InstrumentSwitch => _switch;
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
            _touch?.Dispose();
            _touch = null;
            if (_switch != null) _instrument = _switch.Current;
            _switch?.Dispose();
            _switch = null;
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Unbind();
            Root = root;
            bool compact = root.Q(className: SynthCompactLayout.UssClassName) != null;
            VisualElement top = root.Q(className: PanelUssClassName) ?? root.Q(className: KeyboardPanelUssClassName);
            top?.AddToClassList(ScreenUssClassName);
            root.Q(className: PanelUssClassName)?.EnableInClassList(NoKeyboardUssClassName, !showKeyboard);
            Label sceneName = root.Q<Label>("sceneName");
            if (sceneName != null && !string.IsNullOrEmpty(title)) sceneName.text = title;
            if (synth == null) return;
            _binding = new SubtractiveSynthBinding(root, synth);
            // The compact layout always has its keyboard: it is the phone's play view.
            if (showKeyboard || compact)
            {
                _keyboard = new PianoKeyboardInput(synth, root.Q<PianoKeyboard>("keyboard"), root.Q<Wheel>("pitchWheel"), root.Q<Wheel>("modWheel"))
                {
                    BendRangeSemitones = bendRangeSemitones,
                };
            }
            Label patchName = root.Q<Label>("patchName");
            if (patchName != null) patchName.text = synth.initialPatch != null ? synth.initialPatch.name : "";
            SynthPresets presets = synth.GetComponent<SynthPresets>();
            if (presets != null && root.Q("presetBar") != null) _presetBar = new SynthPresetBar(root, presets);
            else
            {
                // No presets on this synth: the name stays, the preset buttons go.
                root.Query(className: "synth-presets__row").ForEach(e => e.style.display = DisplayStyle.None);
                root.Query(className: "synth-presets__step").ForEach(e => e.style.display = DisplayStyle.None);
            }
            if (compact) _compact = new SynthCompactLayout(root, synth);
            TouchPad pad = root.Q<TouchPad>("pad");
            if (pad != null && resonator != null && root.Q("instrumentSwitch") != null)
                _switch = new TouchInstrumentSwitch(root, pad, synth, touchMapping, resonator, resonatorMapping, _instrument, wavetable, wavetableMapping);
            else
            {
                if (pad != null) _touch = new SubtractiveTouchSurface(synth, pad, touchMapping);
                // No resonator: the switch and the resonator's parts go.
                foreach (string name in new[] { "instrumentSwitch", "resonatorGroup", "resonatorOverlay", "wavetableGroup" })
                {
                    VisualElement e = root.Q(name);
                    if (e != null) e.style.display = DisplayStyle.None;
                }
            }
        }

        void Update()
        {
            _binding?.Poll(Time.unscaledDeltaTime);
            _keyboard?.Flush();
            _touch?.Update();
            _switch?.Update();
            _compact?.Update();
            // Android reports its Back button as the Escape key: the resonator's overlay closes first.
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame && (_switch == null || !_switch.Back())) _compact?.Back();
        }
    }
}
