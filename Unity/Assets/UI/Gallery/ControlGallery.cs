// SPDX-License-Identifier: MIT

using System.Globalization;
using Sonosthesia.Sound.UI;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Drives the control gallery (phase 2 plan M3 onwards; the wavetable controls since phase 5, M12): shows each knob's value as text, gives
/// one knob the focus, holds notes on one keyboard and touches on one pad (phase 4, M9), and feeds the monitors a made-up signal, so
/// every state can be seen without input. No audio.
/// </summary>
public sealed class ControlGallery : MonoBehaviour
{
    PanelRenderer _renderer;

    void Awake()
    {
        _renderer = GetComponent<PanelRenderer>();
        _renderer.RegisterUIReloadCallback(OnReload);
    }

    void OnDestroy()
    {
        if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
    }

    void OnReload(PanelRenderer renderer, VisualElement root, int version)
    {
        root.Query<Knob>().ForEach(knob =>
        {
            ShowValue(knob, knob.value);
            knob.RegisterValueChangedCallback(e => ShowValue(knob, e.newValue));
        });
        root.Q<Knob>("knobFocused")?.Focus();
        root.Q<ToggleButtonGroup>("choice")?.SetValueWithoutNotify(ToggleButtonGroupState.CreateFromOptions(new[] { false, true, false, false }));

        Label readout = root.Q<Label>("envelopeReadout");
        root.Query<EnvelopeGraph>().ForEach(graph => graph.changed += (field, value) =>
        {
            if (readout != null)
                readout.text = graph.name + " " + field + " " + value.ToString("0.000", CultureInfo.InvariantCulture);
        });

        PianoKeyboard playing = root.Q<PianoKeyboard>("keyboardPlaying");
        if (playing != null)
            playing.Keys.RegisterCallback<GeometryChangedEvent>(_ => ShowInstances(playing));

        // Phase 4, M9: a grid of 24 semitones with the octaves stronger, and three touches on one pad.
        root.Query<TouchPad>().ForEach(pad => pad.SetGrid(SemitoneLines(24), new[] { 0.5f }, new[] { 0f, 0.5f, 1f }));
        TouchPad padPlaying = root.Q<TouchPad>("padPlaying");
        if (padPlaying != null)
            padPlaying.RegisterCallback<GeometryChangedEvent>(_ => ShowTouches(padPlaying));

        _scope = root.Q<Scope>("scope");
        _meter = root.Q<Meter>("meter");
        _meterClipped = root.Q<Meter>("meterClipped");
        // Phase 5, M12: a made-up table (a saw becoming a square over 32 frames), a held level on
        // the breakpoint editor, and a step marker that moves (in Update).
        Label wavetableReadout = root.Q<Label>("wavetableReadout");
        void Show(string text)
        {
            if (wavetableReadout != null) wavetableReadout.text = text;
        }
        WavetableView view = root.Q<WavetableView>("wavetableView");
        if (view != null)
        {
            view.SetFrames(SawToSquare(32, 256), 32, 256);
            view.changed += p => Show("table position " + p.ToString("0.000", CultureInfo.InvariantCulture));
        }
        BreakpointEditor breakpoints = root.Q<BreakpointEditor>("breakpoints");
        if (breakpoints != null)
        {
            breakpoints.liveLevel = 0.6f;
            breakpoints.changed += (c, v) => Show("envelope " + c + " " + v.ToString("0.000", CultureInfo.InvariantCulture));
        }
        _steps = root.Q<StepEditor>("steps");
        if (_steps != null)
            _steps.changed += (s, v) => Show("step " + s + " " + v.ToString("0.000", CultureInfo.InvariantCulture));

        VoiceLamps lamps = root.Q<VoiceLamps>("lamps");
        if (lamps != null)
        {
            VoiceLampState[] states =
            {
                VoiceLampState.Free, VoiceLampState.Sounding, VoiceLampState.Sounding, VoiceLampState.Released,
                VoiceLampState.Released, VoiceLampState.Stolen, VoiceLampState.Free, VoiceLampState.Sounding,
            };
            float[] levels = { 0f, 1f, 0.1f, 0.7f, 0.1f, 1f, 0f, 0.5f };
            for (int i = 0; i < states.Length; i++) lamps.SetLamp(i, states[i], levels[i]);
        }
    }

    // Monitors fed with a made-up signal: a 220 Hz tone of six harmonics at 48 kHz whose phase
    // moves every frame (the scope's trigger holds it still), and peaks that swell and fade.
    const int SampleRate = 48000;
    readonly float[] _tone = new float[4096];
    Scope _scope;
    Meter _meter, _meterClipped;
    StepEditor _steps;
    double _phase;
    long _clamps;
    int _meterFrames;

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (_steps != null) _steps.playingStep = (int)(Time.unscaledTime * 4f) % _steps.steps;
        if (_scope != null)
        {
            const double cyclesPerSample = 220.0 / SampleRate;
            for (int i = 0; i < _tone.Length; i++)
            {
                double x = 2 * System.Math.PI * (_phase + i * cyclesPerSample);
                double s = 0;
                for (int h = 1; h <= 6; h++) s += System.Math.Sin(h * x) / h;
                _tone[i] = (float)(0.45 * s);
            }
            _phase = (_phase + dt * 220.0) % 1.0;
            _scope.SetSamples(_tone, _tone.Length);
        }
        float swell = 0.5f + 0.45f * Mathf.Sin(Time.unscaledTime * 1.3f);
        _meter?.Feed(swell, swell * 0.8f, 0, dt);
        if (_meterClipped != null)
        {
            if (++_meterFrames == 30) _clamps = 12;
            _meterClipped.Feed(0.95f, 0.7f, _clamps, dt);
        }
    }

    /// <summary>
    /// Fills a keyboard with note instances made through its model (pointer ids above any real
    /// one) and two external notes, so markers and lit keys can be seen without input.
    /// </summary>
    static void ShowInstances(PianoKeyboard keyboard)
    {
        PianoKeyboardModel model = keyboard.Model;
        model.ReleaseAll();
        Rect c4 = model.KeyRect(60), e4 = model.KeyRect(64), gSharp4 = model.KeyRect(68);
        model.Press(101, new Vector2(c4.center.x - 6f, c4.yMax - 12f), out _);
        model.Press(102, new Vector2(c4.center.x + 6f, c4.yMin + 30f), out _);
        Vector2 e = new Vector2(e4.center.x, e4.yMax - 20f);
        model.Press(103, e, out _);
        model.Move(103, e + new Vector2(70f, -60f));
        model.Press(104, gSharp4.center, out _);
        model.ClearExternalNotes();
        model.SetExternalNote(55, true);
        model.SetExternalNote(76, true);
        keyboard.Keys.MarkDirtyRepaint();
    }


    /// <summary>Frames of one cycle each: odd harmonics to 15 always, the even ones fading out from the first frame to the last.</summary>
    static float[] SawToSquare(int frames, int length)
    {
        var samples = new float[frames * length];
        for (int f = 0; f < frames; f++)
        {
            float even = 1f - f / (float)(frames - 1);
            for (int i = 0; i < length; i++)
            {
                double x = 2 * System.Math.PI * i / length, s = 0;
                for (int h = 1; h <= 15; h++) s += System.Math.Sin(h * x) / h * (h % 2 == 1 ? 1.0 : even);
                samples[f * length + i] = (float)(0.6 * s);
            }
        }
        return samples;
    }

    static float[] SemitoneLines(int semitones)
    {
        var lines = new float[semitones + 1];
        for (int i = 0; i <= semitones; i++) lines[i] = i / (float)semitones;
        return lines;
    }

    /// <summary>
    /// Three touches made through the pad's model (pointer ids above any real one): a tap, a
    /// slow drag and a fast drag, with marks sized and coloured as a binding would.
    /// </summary>
    static void ShowTouches(TouchPad pad)
    {
        TouchPadModel model = pad.Model;
        model.ReleaseAll(0.0);
        Vector2 Local(float x, float y) => model.Local(new Vector2(x, y));
        model.Press(101, Local(0.18f, 0.3f), 0.0);
        model.Press(102, Local(0.45f, 0.55f), 0.0);
        model.Press(103, Local(0.62f, 0.2f), 0.0);
        for (int i = 1; i <= 12; i++)
        {
            double t = i * 0.016;
            model.Move(102, Local(0.45f + 0.006f * i, 0.55f + 0.012f * i), t);
            model.Move(103, Local(0.62f + 0.02f * i, 0.2f + 0.035f * i * (1f - i / 24f)), t);
        }
        model.Flush(0.2);
        pad.SetMark(101, 0.6f, null);
        pad.SetMark(102, 1.0f, new Color(0.2f, 0.85f, 0.75f));
        pad.SetMark(103, 1.4f, new Color(1f, 0.55f, 0.15f));
    }
    static void ShowValue(Knob knob, float value) =>
        knob.valueText = (value * 100f).ToString("0", CultureInfo.InvariantCulture) + " %";
}
