// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.7, M14).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>The instrument a touch surface plays.</summary>
    public enum TouchInstrument
    {
        Synth,
        Resonator,
    }

    /// <summary>
    /// The touch surface's choice between the synth and the resonator (phase 4 plan §5.7, M14):
    /// the band's <c>#instrumentSwitch</c> chooses; the pad is given to a
    /// <see cref="SynthTouchSurface"/> or a <see cref="ResonatorTouchSurface"/>, one at a time.
    /// Switching lifts every touch first, so the instrument left ends its notes or contacts and
    /// rings out; both generators keep running. The band shows the chosen instrument's group
    /// (<c>#synthGroup</c>, bound by the panel; <c>#resonatorGroup</c>: its preset walker when the
    /// resonator has <see cref="SynthPresets"/>, its contact lamps and meter). The resonator's
    /// parameters open from <c>#resonatorParameters</c> as an overlay of one scrolling page
    /// (<c>#resonatorOverlay</c>, controls of class
    /// <see cref="ResonatorBinding.ResonatorParameterUssClassName"/>), closed by its Close button or
    /// <see cref="Back"/>. <see cref="SubtractiveSynthPanel"/> makes it when it has a resonator and
    /// its document a switch. Main thread only.
    /// </summary>
    public sealed class TouchInstrumentSwitch : IDisposable
    {
        public const string HiddenUssClassName = "synth-touch--hidden";

        readonly VisualElement _root;
        readonly TouchPad _pad;
        readonly SubtractiveSynthGenerator _synth;
        readonly ResonatorGenerator _resonator;
        readonly ToggleButtonGroup _switch;
        readonly VisualElement _synthGroup, _resonatorGroup, _overlay;
        readonly ResonatorBinding _bandBinding, _overlayBinding;
        readonly SynthPresetBar _resonatorPresets;
        readonly List<Action> _unregister = new List<Action>();
        SynthTouchSurface _synthSurface;
        ResonatorTouchSurface _resonatorSurface;
        SynthTouchMapping _synthMapping;
        ResonatorTouchMapping _resonatorMapping;

        /// <summary>The instrument chosen, the parameter overlay opened or closed.</summary>
        public event Action Changed;

        public TouchInstrument Current { get; private set; }
        public bool OverlayOpen => _overlay != null && !_overlay.ClassListContains(HiddenUssClassName);
        public TouchPad Pad => _pad;
        /// <summary>The synth's surface, while the synth is chosen.</summary>
        public SynthTouchSurface SynthSurface => _synthSurface;
        /// <summary>The resonator's surface, while the resonator is chosen.</summary>
        public ResonatorTouchSurface ResonatorSurface => _resonatorSurface;
        /// <summary>The band's resonator group (lamps, meter).</summary>
        public ResonatorBinding BandBinding => _bandBinding;
        /// <summary>The overlay's parameter controls.</summary>
        public ResonatorBinding OverlayBinding => _overlayBinding;
        public SynthPresetBar ResonatorPresets => _resonatorPresets;

        public TouchInstrumentSwitch(VisualElement root, TouchPad pad, SubtractiveSynthGenerator synth, SynthTouchMapping synthMapping,
            ResonatorGenerator resonator, ResonatorTouchMapping resonatorMapping, TouchInstrument initial = TouchInstrument.Synth)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _pad = pad ?? throw new ArgumentNullException(nameof(pad));
            _synth = synth ? synth : throw new ArgumentNullException(nameof(synth));
            _resonator = resonator ? resonator : throw new ArgumentNullException(nameof(resonator));
            _synthMapping = synthMapping;
            _resonatorMapping = resonatorMapping;
            _switch = root.Q<ToggleButtonGroup>("instrumentSwitch");
            _synthGroup = root.Q("synthGroup");
            _resonatorGroup = root.Q("resonatorGroup");
            _overlay = root.Q("resonatorOverlay");

            if (_resonatorGroup != null)
            {
                _bandBinding = new ResonatorBinding(_resonatorGroup, resonator);
                SynthPresets presets = resonator.GetComponent<SynthPresets>();
                if (presets != null && _resonatorGroup.Q("presetBar") != null) _resonatorPresets = new SynthPresetBar(_resonatorGroup, presets);
                else _resonatorGroup.Query(className: "synth-presets__step").ForEach(e => e.style.display = DisplayStyle.None);
            }
            if (_overlay != null) _overlayBinding = new ResonatorBinding(_overlay, resonator, parameterClassName: ResonatorBinding.ResonatorParameterUssClassName);
            On(root.Q<Button>("resonatorParameters"), OpenParameters);
            On(root.Q<Button>("resonatorOverlayClose"), CloseParameters);
            if (_switch != null)
            {
                _switch.isMultipleSelection = false;
                _switch.allowEmptySelection = false;
                EventCallback<ChangeEvent<ToggleButtonGroupState>> onChange = e =>
                {
                    if (e.target != _switch) return;
                    for (int i = 0; i < e.newValue.length; i++)
                        if (e.newValue[i]) { Choose((TouchInstrument)i); return; }
                };
                _switch.RegisterValueChangedCallback(onChange);
                _unregister.Add(() => _switch.UnregisterValueChangedCallback(onChange));
            }
            Current = initial == TouchInstrument.Synth ? TouchInstrument.Resonator : TouchInstrument.Synth;
            Choose(initial);
        }

        public void Dispose()
        {
            _pad.ReleaseAll();
            _synthSurface?.Dispose();
            _synthSurface = null;
            _resonatorSurface?.Dispose();
            _resonatorSurface = null;
            _resonatorPresets?.Dispose();
            _bandBinding?.Dispose();
            _overlayBinding?.Dispose();
            foreach (Action a in _unregister) a();
            _unregister.Clear();
        }

        void On(Button button, Action action)
        {
            if (button == null) return;
            button.clicked += action;
            _unregister.Add(() => button.clicked -= action);
        }

        /// <summary>The synth's mapping, for its surface now and when it is chosen again.</summary>
        public SynthTouchMapping SynthMapping
        {
            get => _synthMapping;
            set
            {
                _synthMapping = value;
                if (_synthSurface != null) _synthSurface.Mapping = value;
            }
        }

        public ResonatorTouchMapping ResonatorMapping
        {
            get => _resonatorMapping;
            set
            {
                _resonatorMapping = value;
                if (_resonatorSurface != null) _resonatorSurface.Mapping = value;
            }
        }

        /// <summary>Gives the pad to an instrument. The touches on the pad end first, on the instrument left.</summary>
        public void Choose(TouchInstrument instrument)
        {
            if (instrument == Current) return;
            _pad.ReleaseAll();
            _synthSurface?.Dispose();
            _synthSurface = null;
            _resonatorSurface?.Dispose();
            _resonatorSurface = null;
            Current = instrument;
            if (instrument == TouchInstrument.Synth) _synthSurface = new SynthTouchSurface(_synth, _pad, _synthMapping);
            else _resonatorSurface = new ResonatorTouchSurface(_resonator, _pad, _resonatorMapping);
            _synthGroup?.EnableInClassList(HiddenUssClassName, instrument != TouchInstrument.Synth);
            _resonatorGroup?.EnableInClassList(HiddenUssClassName, instrument != TouchInstrument.Resonator);
            if (instrument != TouchInstrument.Resonator) _overlay?.AddToClassList(HiddenUssClassName);
            if (_switch != null)
            {
                var options = new bool[2];
                options[(int)instrument] = true;
                _switch.SetValueWithoutNotify(ToggleButtonGroupState.CreateFromOptions(options));
            }
            Changed?.Invoke();
        }

        public void OpenParameters()
        {
            if (_overlay == null || Current != TouchInstrument.Resonator) return;
            _pad.ReleaseAll();
            _overlay.RemoveFromClassList(HiddenUssClassName);
            Changed?.Invoke();
        }

        public void CloseParameters()
        {
            if (!OverlayOpen) return;
            _overlay.AddToClassList(HiddenUssClassName);
            Changed?.Invoke();
        }

        /// <summary>Android Back (Escape): closes the overlay. False when there was nothing to close.</summary>
        public bool Back()
        {
            if (!OverlayOpen) return false;
            CloseParameters();
            return true;
        }

        /// <summary>Once per frame: the chosen surface, then the resonator's band.</summary>
        public void Update()
        {
            _synthSurface?.Update();
            _resonatorSurface?.Update();
            if (Current == TouchInstrument.Resonator) _bandBinding?.Poll(UnityEngine.Time.unscaledDeltaTime);
        }
    }
}
