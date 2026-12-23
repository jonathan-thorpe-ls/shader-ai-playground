// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M5).

using System;
using System.Globalization;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Drives the compact (phone) layout, <c>SubtractiveSynthCompact.uxml</c> (phase 3 plan §5.3):
    /// the band's octave buttons and range, its status mark, the settings overlay, and the number
    /// of keys. The keyboard shows as many white keys as fit at <see cref="MinWhiteKeyMillimetres"/>
    /// each, counted again whenever its width changes. Opening the settings releases nothing: held
    /// notes keep sounding, and the overlay covers the keyboard so no new note starts under it.
    /// The controls are bound by <see cref="SubtractiveSynthBinding"/> and the preset bar by
    /// <see cref="SynthPresetBar"/>, as in the full panel. Since phase 5 (M13) it drives any
    /// generator's compact layout (the wavetable synth's, <c>WavetableSynthCompact.uxml</c>); the
    /// measurement stays the subtractive synth's. Main thread only.
    /// </summary>
    public sealed class SynthCompactLayout : IDisposable
    {
        public const string UssClassName = "synth-compact";
        public const string SettingsOpenUssClassName = "synth-compact--settings-open";
        public const string StatusLateUssClassName = "synth-compact__status--late";
        /// <summary>The panel units the compact USS is written in: one px is 1/96 inch.</summary>
        public const float DesignDpi = 96f;
        public const float MinWhiteKeyMillimetres = 9f;
        public const string StatusTabName = "statusTab";

        readonly VisualElement _root;
        readonly SynthGeneratorBase _synth;
        readonly PianoKeyboard _keyboard;
        readonly TabView _tabs;
        readonly Label _range;
        readonly Button _status;
        readonly Label _statusAudio;
        readonly Label _statusLate;
        readonly Label _statusMeasure;
        readonly Button _measureButton;
        readonly Action _measure;
        SynthMeasurement _measurement;
        string _shownMeasure;
        readonly Action _open, _close, _down, _up, _showStatus;
        readonly EventCallback<GeometryChangedEvent> _onKeysGeometry;
        readonly Button _openButton, _closeButton, _downButton, _upButton;
        long _lateSeen = -1;
        long _lateNow;
        int _shownBuffer = -1;

        public PianoKeyboard Keyboard => _keyboard;
        public bool IsSettingsOpen => _root != null && _root.ClassListContains(SettingsOpenUssClassName);
        /// <summary>True while the status mark shows that events were late since it was last looked at.</summary>
        public bool ShowsLateEvents => _status != null && _status.ClassListContains(StatusLateUssClassName);

        /// <summary>Raised when the settings open or close.</summary>
        public event Action<bool> SettingsToggled;

        /// <summary>White keys of at least <paramref name="minKeyMillimetres"/> that fit in a width; at least 2.</summary>
        public static int WhiteKeysFor(float widthMillimetres, float minKeyMillimetres = MinWhiteKeyMillimetres) =>
            Math.Max(2, (int)Math.Floor(widthMillimetres / minKeyMillimetres + 1e-4f));

        /// <summary>Millimetres of a length in the compact layout's panel units.</summary>
        public static float ToMillimetres(float panelUnits) => panelUnits * 25.4f / DesignDpi;

        public SynthCompactLayout(VisualElement root, SynthGeneratorBase synth)
        {
            _root = root.Q(className: UssClassName) ?? throw new ArgumentException("not a compact layout", nameof(root));
            _synth = synth;
            _keyboard = _root.Q<PianoKeyboard>("keyboard");
            _tabs = _root.Q<TabView>("settingsTabs");
            _range = _root.Q<Label>("rangeLabel");
            _status = _root.Q<Button>("statusMark");
            _statusAudio = _root.Q<Label>("statusAudio");
            _statusLate = _root.Q<Label>("statusLate");
            _statusMeasure = _root.Q<Label>("statusMeasure");
            _measureButton = _root.Q<Button>("measureButton");
            _measure = () => StartMeasurement();
            if (_measureButton != null) _measureButton.clicked += _measure;
            // The measurement plays the subtractive synth's sequence (phase 3, M6): another instrument has no button.
            if (_measureButton != null && !(synth is SubtractiveSynthGenerator)) _measureButton.style.display = DisplayStyle.None;

            _open = () => OpenSettings();
            _close = CloseSettings;
            _down = () => _keyboard?.ShiftOctave(-1);
            _up = () => _keyboard?.ShiftOctave(1);
            _showStatus = () => OpenSettings(StatusTabName);
            _openButton = _root.Q<Button>("settingsOpen");
            _closeButton = _root.Q<Button>("settingsClose");
            _downButton = _root.Q<Button>("octaveDown");
            _upButton = _root.Q<Button>("octaveUp");
            if (_openButton != null) _openButton.clicked += _open;
            if (_closeButton != null) _closeButton.clicked += _close;
            if (_downButton != null) _downButton.clicked += _down;
            if (_upButton != null) _upButton.clicked += _up;
            if (_status != null) _status.clicked += _showStatus;

            _onKeysGeometry = _ => FitKeys(_keyboard.Keys.contentRect.width);
            if (_keyboard != null)
            {
                _keyboard.rangeChanged += OnRangeChanged;
                _keyboard.Keys.RegisterCallback(_onKeysGeometry);
                if (_keyboard.Keys.contentRect.width > 0f) FitKeys(_keyboard.Keys.contentRect.width);
            }
            OnRangeChanged(0);
            Update();
        }

        public void Dispose()
        {
            if (_openButton != null) _openButton.clicked -= _open;
            if (_closeButton != null) _closeButton.clicked -= _close;
            if (_downButton != null) _downButton.clicked -= _down;
            if (_upButton != null) _upButton.clicked -= _up;
            if (_status != null) _status.clicked -= _showStatus;
            if (_measureButton != null) _measureButton.clicked -= _measure;
            if (_keyboard != null)
            {
                _keyboard.rangeChanged -= OnRangeChanged;
                _keyboard.Keys.UnregisterCallback(_onKeysGeometry);
            }
        }

        /// <summary>Shows as many white keys as fit in a width of the keys' area, in panel units. Returns the count.</summary>
        public int FitKeys(float widthPanelUnits)
        {
            if (_keyboard == null || widthPanelUnits <= 0f) return 0;
            int count = WhiteKeysFor(ToMillimetres(widthPanelUnits));
            if (_keyboard.whiteKeys != count) _keyboard.SetWhiteKeyCount(count);
            OnRangeChanged(0);
            return count;
        }

        void OnRangeChanged(int _)
        {
            if (_range != null && _keyboard != null) _range.text = _keyboard.Model.RangeText;
        }

        /// <summary>Opens the settings, on a tab when one is named. Held notes keep sounding.</summary>
        public void OpenSettings(string tabName = null)
        {
            if (_root == null) return;
            if (tabName != null && _tabs != null)
            {
                Tab tab = _tabs.Q<Tab>(tabName);
                if (tab != null) _tabs.activeTab = tab;
            }
            if (tabName == StatusTabName) MarkLateSeen();
            if (IsSettingsOpen) return;
            _root.AddToClassList(SettingsOpenUssClassName);
            SettingsToggled?.Invoke(true);
        }

        public void CloseSettings()
        {
            if (_root == null || !IsSettingsOpen) return;
            _root.RemoveFromClassList(SettingsOpenUssClassName);
            SettingsToggled?.Invoke(false);
        }

        /// <summary>The measurement the Status tab runs; null until its button is first pressed.</summary>
        public SynthMeasurement Measurement => _measurement;

        /// <summary>
        /// Starts the measurement of phase 3, M6 on the synth (the Status tab's button): five
        /// minutes, held notes stop, the default sequence plays. False when one is running or there
        /// is no synth (or the instance is not the subtractive synth's, phase 5, M13).
        /// </summary>
        public bool StartMeasurement()
        {
            if (!(_synth is SubtractiveSynthGenerator synth)) return false;
            if (_measurement == null) _measurement = synth.GetComponent<SynthMeasurement>();
            if (_measurement == null) _measurement = synth.gameObject.AddComponent<SynthMeasurement>();
            _measurement.synth = synth;
            return _measurement.StartMeasurement();
        }

        /// <summary>What the Status tab says about the measurement, invariant culture.</summary>
        public static string MeasurementText(SynthMeasurement measurement)
        {
            if (measurement != null && measurement.IsRunning)
                return "Measuring (" + measurement.Progress + "). Notes are stopped while it runs.";
            SynthMeasurementResult r = measurement != null ? measurement.Result : null;
            if (r == null) return "No measurement yet. It takes five minutes, stops held notes and plays a test sequence.";
            string text = string.Format(CultureInfo.InvariantCulture,
                "Last measurement: {0} Hz, buffer {1}. Frames: longest {2:F0} ms, {3} over 100 ms. Late events {4}. " +
                "Live note margin min {5} frames. Message to audio median {6:F1} ms. Eight ladder notes: {7:F0} % of a block, {8:F0} % at unison 4.",
                r.sampleRate, r.bufferFrames, r.longestFrameMs, r.framesOver100Ms, r.lateEvents + r.liveLate,
                r.liveMarginMin, r.delayMedianMs, r.unison1Percent, r.unison4Percent);
            if (!string.IsNullOrEmpty(r.failure)) text = "Measurement failed: " + r.failure + ". " + text;
            if (!string.IsNullOrEmpty(r.jsonPath)) text += " Saved to " + r.jsonPath;
            return text;
        }

        /// <summary>Android Back (and Escape): closes the settings. False when they were not open.</summary>
        public bool Back()
        {
            if (!IsSettingsOpen) return false;
            CloseSettings();
            return true;
        }

        void MarkLateSeen()
        {
            _lateSeen = _lateNow;
            _status?.RemoveFromClassList(StatusLateUssClassName);
        }

        /// <summary>Refreshes the status mark and the Status tab from the generator's report; call once a frame.</summary>
        public void Update()
        {
            if (_synth == null) return;
            bool statusShown = IsSettingsOpen && _tabs != null && _tabs.activeTab != null && _tabs.activeTab.name == StatusTabName;
            if (statusShown) UpdateMeasurement(); // also while a measurement restarts the instance
            if (!_synth.TryQuery(out SynthQuery q)) return;
            _lateNow = q.latest.eventsLate;
            if (_lateSeen < 0) _lateSeen = _lateNow;
            if (_status != null)
            {
                if (q.bufferFrameCount != _shownBuffer)
                {
                    _shownBuffer = q.bufferFrameCount;
                    _status.text = _shownBuffer.ToString(CultureInfo.InvariantCulture);
                }
                bool late = _lateNow > _lateSeen;
                if (late != _status.ClassListContains(StatusLateUssClassName))
                    _status.EnableInClassList(StatusLateUssClassName, late);
            }
            if (statusShown)
            {
                MarkLateSeen();
                if (_statusAudio != null)
                    _statusAudio.text = string.Format(CultureInfo.InvariantCulture, "Audio: {0} Hz, buffer {1} frames", q.sampleRate, q.bufferFrameCount);
                if (_statusLate != null)
                    _statusLate.text = string.Format(CultureInfo.InvariantCulture, "Late events since start: {0}", _lateNow);
            }
        }

        void UpdateMeasurement()
        {
            bool running = _measurement != null && _measurement.IsRunning;
            _measureButton?.SetEnabled(!running);
            if (_statusMeasure == null) return;
            string text = MeasurementText(_measurement);
            if (text == _shownMeasure) return;
            _shownMeasure = text;
            _statusMeasure.text = text;
        }
    }
}
