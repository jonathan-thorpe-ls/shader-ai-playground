// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.7, M7), after SemiModularSynthPanel.

using System;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.UI
{
    /// <summary>
    /// The panel of whatever graph a component runs (phase 9 plan §5.7): put it beside a
    /// <see cref="PanelRenderer"/> whose visual tree is <c>SoundGraphPanel.uxml</c> and name a
    /// <see cref="GraphSynthGenerator"/> or a <see cref="SoundGraphEffect"/>. The keyboard and the lamps
    /// are there for an instrument only, the pad (<see cref="SoundGraphPad"/>) for a drone and an effect.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Sound Graph Panel")]
    public sealed class SoundGraphPanel : MonoBehaviour
    {
        [Tooltip("A Graph Synth Generator or a Sound Graph Effect.")]
        public SynthHostBase source;
        [Tooltip("Semitones at full pitch wheel.")]
        public float bendRangeSemitones = 2f;

        [NonSerialized] PanelRenderer _renderer;
        SoundGraphBinding _binding;
        PianoKeyboardInput _keyboard;
        SynthPresetBar _presetBar;
        SoundGraphPad _pad;

        public SoundGraphBinding Binding => _binding;
        public PianoKeyboardInput KeyboardInput => _keyboard;
        public SynthPresetBar PresetBar => _presetBar;
        public SoundGraphPad Pad => _pad;
        public VisualElement Root { get; private set; }

        /// <summary>The graph a component runs; null for one that runs none.</summary>
        public static GraphHost HostOf(SynthHostBase component) => component is GraphSynthGenerator g ? g.Host : component is SoundGraphEffect e ? e.Host : null;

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
            _pad?.Dispose();
            _pad = null;
            _binding?.Dispose();
            _binding = null;
            _keyboard?.Dispose();
            _keyboard = null;
        }

        /// <summary>Shows another component.</summary>
        public void Show(SynthHostBase component)
        {
            source = component;
            if (Root != null) OnReload(_renderer, Root, 0);
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Unbind();
            Root = root;
            root.Q(className: SubtractiveSynthPanel.PanelUssClassName)?.AddToClassList(SubtractiveSynthPanel.ScreenUssClassName);
            GraphHost host = source != null ? HostOf(source) : null;
            if (host == null) return;
            _binding = new SoundGraphBinding(root, host, source);
            if (source is NoteSynthGeneratorBase notes)
                _keyboard = new PianoKeyboardInput(notes, root.Q<PianoKeyboard>("keyboard"), root.Q<Wheel>("pitchWheel"), root.Q<Wheel>("modWheel")) { BendRangeSemitones = bendRangeSemitones };
            if (root.Q(SoundGraphPad.PadName) != null) _pad = new SoundGraphPad(root, host);
            void ShowNotes() => ShowNotesOf(root, host);
            _binding.Rebuilt += ShowNotes;
            ShowNotes();
            SynthPresets presets = PresetsOf(source);
            DisplayStyle shown = presets != null ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (string part in new[] { "presetBar", "presetActions", "presetSaveAsRow" })
                if (root.Q(part) != null) root.Q(part).style.display = shown == DisplayStyle.None ? shown : new StyleEnum<DisplayStyle>(StyleKeyword.Null);
            if (presets != null && root.Q("presetBar") != null) _presetBar = new SynthPresetBar(root, presets);
        }

        static void ShowNotesOf(VisualElement root, GraphHost host)
        {
            bool notes = host.Program.kind == SoundGraphKind.Instrument;
            DisplayStyle shown = notes ? DisplayStyle.Flex : DisplayStyle.None;
            VisualElement pad = root.Q(SoundGraphPad.AreaName);
            if (pad != null) pad.style.display = notes || host.Program.parameters.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            foreach (string part in new[] { "keyboardArea", "voiceBlock" })
            {
                VisualElement e = root.Q(part);
                if (e != null) e.style.display = shown;
            }
        }

        static SynthPresets PresetsOf(SynthHostBase component)
        {
            foreach (SynthPresets p in component.GetComponents<SynthPresets>())
                if (p.Generator == component) return p;
            return null;
        }

        void Update()
        {
            _binding?.Poll(Time.unscaledDeltaTime);
            _keyboard?.Flush();
            _pad?.Flush();
        }
    }
}
