// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M5).

using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    public enum SynthLayout
    {
        /// <summary>Compact when the screen's shorter side is under <see cref="SynthLayoutChooser.CompactBelowCentimetres"/>; Full when the DPI is unknown.</summary>
        Auto,
        Full,
        Compact,
    }

    /// <summary>
    /// Chooses the synth panel's layout from the screen's physical size (phase 3 plan §5.3, D1):
    /// the full panel, or the compact one for a phone. Sets its <see cref="PanelRenderer"/>'s
    /// document and Panel Settings before the panel is built, and again when the screen's size
    /// changes the choice; the <see cref="SubtractiveSynthPanel"/> on the same object binds
    /// whichever is loaded. <see cref="simulatedDpi"/> lets the Editor lay the compact panel out
    /// as a phone of that density would.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Synth Layout Chooser")]
    public sealed class SynthLayoutChooser : MonoBehaviour
    {
        public const float CompactBelowCentimetres = 9f;

        public SynthLayout layout = SynthLayout.Auto;
        public VisualTreeAsset fullDocument;
        public PanelSettings fullSettings;
        public VisualTreeAsset compactDocument;
        [Tooltip("Panel Settings of constant physical size, with a reference DPI of 96.")]
        public PanelSettings compactSettings;
        [Tooltip("Editor testing: the DPI of the phone to lay out for; 0 uses Screen.dpi.")]
        public float simulatedDpi;

        PanelRenderer _renderer;
        PanelSettings _simulatedSettings;
        int _width, _height;
        float _dpi = -1f;

        /// <summary>The layout in use, Full or Compact.</summary>
        public SynthLayout Current { get; private set; }

        /// <summary>
        /// The layout for a request and a screen: Full or Compact as asked; for Auto, Compact when
        /// the shorter side is under <see cref="CompactBelowCentimetres"/>, Full when the DPI is
        /// unknown (0).
        /// </summary>
        public static SynthLayout Choose(SynthLayout requested, float dpi, int widthPixels, int heightPixels)
        {
            if (requested != SynthLayout.Auto) return requested;
            if (dpi <= 0f) return SynthLayout.Full;
            float shorterCentimetres = Mathf.Min(widthPixels, heightPixels) / dpi * 2.54f;
            return shorterCentimetres < CompactBelowCentimetres ? SynthLayout.Compact : SynthLayout.Full;
        }

        float Dpi => simulatedDpi > 0f ? simulatedDpi : Screen.dpi;

        void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            Apply();
        }

        void Update()
        {
            if (Screen.width != _width || Screen.height != _height || !Mathf.Approximately(Dpi, _dpi)) Apply();
        }

        void OnDestroy()
        {
            if (_simulatedSettings != null) Destroy(_simulatedSettings);
        }

        /// <summary>Chooses again and loads the chosen document if it changed.</summary>
        public void Apply()
        {
            if (_renderer == null) _renderer = GetComponent<PanelRenderer>();
            _width = Screen.width;
            _height = Screen.height;
            _dpi = Dpi;
            SynthLayout chosen = Choose(layout, _dpi, _width, _height);
            VisualTreeAsset document = chosen == SynthLayout.Compact ? compactDocument : fullDocument;
            PanelSettings settings = chosen == SynthLayout.Compact ? CompactSettings() : fullSettings;
            if (document == null || settings == null) return;
            Current = chosen;
            if (_renderer.panelSettings != settings) _renderer.panelSettings = settings;
            if (_renderer.visualTreeAsset != document) _renderer.visualTreeAsset = document;
        }

        // With a simulated DPI the compact panel is scaled as on the phone: one panel unit is then
        // simulatedDpi / 96 screen pixels, as it would be there (Screen.dpi / referenceDpi).
        PanelSettings CompactSettings()
        {
            if (simulatedDpi <= 0f || compactSettings == null) return compactSettings;
            float screenDpi = Screen.dpi > 0f ? Screen.dpi : compactSettings.fallbackDpi;
            if (_simulatedSettings == null)
            {
                _simulatedSettings = Instantiate(compactSettings);
                _simulatedSettings.name = compactSettings.name + " (simulated)";
            }
            _simulatedSettings.referenceDpi = SynthCompactLayout.DesignDpi * screenDpi / simulatedDpi;
            _simulatedSettings.fallbackDpi = screenDpi;
            return _simulatedSettings;
        }
    }
}
