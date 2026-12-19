// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13).

using System.Globalization;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// The wavetable synthesizer's panel as a list for <see cref="ParamPanelBuilder"/> (phase 5
    /// plan §5.11): pages Oscillators, Filters, Envelopes, Modulators, Routes, Effects and Voice,
    /// and the macro strip (<see cref="MacroStripName"/>), built apart for the panel to place above
    /// the keyboard. Three kinds of element stand for parameters the builder cannot make:
    /// a <see cref="WavetableView"/> named by an oscillator's position parameter, a
    /// <see cref="BreakpointEditor"/> per envelope (<see cref="EnvelopeName"/>, its 28 parameters
    /// claimed), and a <see cref="StepEditor"/> per modulator (<see cref="PatternName"/>, its 16
    /// steps claimed). <see cref="WavetableBinding"/> binds them. The performance values (bend
    /// and mod wheel) are the wheels', and not placed.
    /// </summary>
    public static class WavetablePanelLayout
    {
        public const string MacroStripName = "macros";
        public const string EnvelopeSelectorName = "envelopeSelector";
        public const string EnvelopeReadoutName = "envelopeReadout";
        public const string WavetableViewUssClassName = "wavetable-panel__view";
        public const string EnvelopeEditorUssClassName = "wavetable-panel__envelope";
        public const string PatternUssClassName = "wavetable-panel__pattern";
        public const string ColumnUssClassName = "wavetable-panel__column";
        public const string RouteSectionUssClassName = "wavetable-panel__routes";

        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        static int I(WavetableParam p) => (int)p;

        /// <summary>The editor of envelope <paramref name="envelope"/> (0-based).</summary>
        public static string EnvelopeName(int envelope) => "Envelope" + N(envelope + 1);
        /// <summary>The step editor of modulator <paramref name="modulator"/> (0-based); not the name of its step count, <c>ModulatorNSteps</c>.</summary>
        public static string PatternName(int modulator) => "Modulator" + N(modulator + 1) + "Pattern";
        /// <summary>The group of a modulator's controls that only an LFO uses.</summary>
        public static string LfoGroupName(int modulator) => "Modulator" + N(modulator + 1) + "Lfo";
        /// <summary>The group of a modulator's controls that only a step sequence uses.</summary>
        public static string StepsGroupName(int modulator) => "Modulator" + N(modulator + 1) + "Sequence";

        /// <summary>Where a document wants the pages built; without it they go at the end of the root.</summary>
        public const string PagesHostName = "pagesHost";
        /// <summary>Where a document wants the macro strip; without it the strip goes before the pages.</summary>
        public const string MacroStripHostName = "macroStrip";
        /// <summary>The compact layout's tabs, as <see cref="SynthCompactLayout"/> finds them.</summary>
        public const string CompactTabsName = "settingsTabs";

        /// <summary>
        /// Builds the pages and the macro strip into a panel's document (the full panel, the phone's
        /// overlay or an Inspector) and returns what was built. In the compact layout the tabs take
        /// the overlay's classes and a Status tab, as <c>SubtractiveSynthCompact.uxml</c>'s.
        /// </summary>
        public static ParamPanel Populate(VisualElement root)
        {
            bool compact = root.Q(className: SynthCompactLayout.UssClassName) != null;
            var builder = new ParamPanelBuilder(p => WavetableParameters.Info((WavetableParam)p), WavetableParameters.Count);
            ParamPanel panel = builder.Build(Create());
            VisualElement host = root.Q(PagesHostName) ?? root;
            host.Add(panel.Root);
            VisualElement macros = panel.Loose[MacroStripName];
            VisualElement strip = root.Q(MacroStripHostName);
            if (strip != null) strip.Add(macros);
            else host.Insert(host.IndexOf(panel.Root), macros);
            if (compact)
            {
                panel.Root.name = CompactTabsName;
                panel.Root.AddToClassList("synth-compact__tabs");
                panel.Root.Query<ScrollView>(className: ParamPanelBuilder.PageUssClassName).ForEach(s => s.AddToClassList("synth-compact__page"));
                var status = new Tab("Status") { name = SynthCompactLayout.StatusTabName };
                var page = new ScrollView(ScrollViewMode.Vertical);
                page.AddToClassList("synth-compact__page");
                foreach (string line in new[] { "statusAudio", "statusLate" })
                {
                    var label = new Label { name = line };
                    label.AddToClassList("synth-compact__status-line");
                    page.Add(label);
                }
                status.Add(page);
                panel.Root.Add(status);
            }
            return panel;
        }

        public static ParamLayout Create()
        {
            var layout = new ParamLayout();
            Labels(layout);
            layout.dropdowns.Add(I(WavetableParam.Insert1Place));
            layout.dropdowns.Add(I(WavetableParam.Insert2Place));
            layout.dropdowns.Add(I(WavetableParam.Insert1Type));
            layout.dropdowns.Add(I(WavetableParam.Insert2Type));

            ParamPage oscillators = layout.Page("oscillatorsPage", "Oscillators");
            for (int j = 0; j < WavetableParameters.Oscillators; j++)
            {
                int osc = j;
                ParamSection s = oscillators.Section("osc" + N(osc + 1), "Oscillator " + N(osc + 1));
                s.custom = b => Oscillator(b, osc);
            }
            oscillators.Section("modOsc", "Modulation oscillator").Add(
                I(WavetableParam.ModOscPitch), I(WavetableParam.ModOscFixed), I(WavetableParam.ModOscFixedHz),
                I(WavetableParam.RingTarget), I(WavetableParam.RingAmount),
                I(WavetableParam.PhaseTarget), I(WavetableParam.PhaseAmount),
                I(WavetableParam.PositionTarget), I(WavetableParam.PositionAmount),
                I(WavetableParam.FilterFmTarget), I(WavetableParam.FilterFmAmount));
            oscillators.Section("noise", "Noise and feedback").Add(
                I(WavetableParam.NoiseLevel), I(WavetableParam.NoiseColour), I(WavetableParam.NoiseBalance),
                I(WavetableParam.FeedbackAmount), I(WavetableParam.FeedbackBalance));

            ParamPage filters = layout.Page("filtersPage", "Filters");
            for (int f = 0; f < WavetableParameters.Filters; f++)
                filters.Section("filter" + N(f + 1), "Filter " + N(f + 1)).Add(
                    I(WavetableParameters.Filter(f, WavetableParam.Filter1Type)),
                    I(WavetableParameters.Filter(f, WavetableParam.Filter1Cutoff)),
                    I(WavetableParameters.Filter(f, WavetableParam.Filter1Resonance)),
                    I(WavetableParameters.Filter(f, WavetableParam.Filter1KeyTrack)),
                    I(WavetableParameters.Filter(f, WavetableParam.Filter1Level)));
            filters.Section("filterRouting", "Routing").Add(I(WavetableParam.FilterSerial), I(WavetableParam.FilterMix));
            for (int k = 0; k < WavetableParameters.Inserts; k++)
                filters.Section("insert" + N(k + 1), "Insert " + N(k + 1)).Add(
                    I(WavetableParameters.Insert(k, WavetableParam.Insert1Type)),
                    I(WavetableParameters.Insert(k, WavetableParam.Insert1Place)),
                    I(WavetableParameters.Insert(k, WavetableParam.Insert1Amount)),
                    I(WavetableParameters.Insert(k, WavetableParam.Insert1Mix)));

            ParamPage envelopes = layout.Page("envelopesPage", "Envelopes");
            ParamSection env = envelopes.Section("envelopes", "Envelopes");
            env.custom = Envelopes;
            for (int e = 0; e < WavetableParameters.Envelopes; e++)
            {
                int first = I(WavetableParameters.EnvelopeBase(e));
                for (int p = 0; p < WavetableParameters.EnvelopeStride; p++) env.claims.Add(first + p);
            }

            ParamPage modulators = layout.Page("modulatorsPage", "Modulators");
            for (int m = 0; m < WavetableParameters.Modulators; m++)
            {
                int mod = m;
                ParamSection s = modulators.Section("modulator" + N(m + 1), "Modulator " + N(m + 1));
                WavetableParam b = WavetableParameters.ModulatorBase(m);
                s.Add(I(b), I(b + 5), I(b + 2), I(b + 3), I(b + 4)); // kind, trigger, rate, sync, division
                s.custom = builder => Modulator(builder, mod);
                for (int k = 0; k < StepModulator.MaxSteps; k++) s.claims.Add(I(WavetableParameters.Step(m, k)));
            }

            ParamPage routes = layout.Page("routesPage", "Routes");
            int half = WavetableParameters.Routes / 2;
            for (int part = 0; part < 2; part++)
            {
                ParamSection s = routes.Section("routes" + N(part + 1), part == 0 ? "Routes 1 to 8" : "Routes 9 to 16");
                s.headings = new[] { "", "Source", "Scale", "Destination", "Amount" };
                s.firstRow = part * half + 1;
                for (int r = part * half; r < (part + 1) * half; r++)
                    s.rows.Add(new[]
                    {
                        I(WavetableParameters.RouteSource(r)), I(WavetableParameters.RouteScale(r)),
                        I(WavetableParameters.RouteDestination(r)), I(WavetableParameters.RouteAmount(r)),
                    });
            }

            ParamPage effects = layout.Page("effectsPage", "Effects");
            effects.Section("chorus", "Chorus").Add(I(WavetableParam.ChorusOn), I(WavetableParam.ChorusRateHz), I(WavetableParam.ChorusDepth), I(WavetableParam.ChorusMix));
            effects.Section("delay", "Delay").Add(I(WavetableParam.DelayOn), I(WavetableParam.DelayTimeSeconds), I(WavetableParam.DelayFeedback), I(WavetableParam.DelayMix));
            effects.Section("reverb", "Reverb").Add(I(WavetableParam.ReverbOn), I(WavetableParam.ReverbDecaySeconds), I(WavetableParam.ReverbDamping), I(WavetableParam.ReverbMix));
            effects.Section("eq", "EQ").Add(I(WavetableParam.EqOn), I(WavetableParam.EqLowGainDb), I(WavetableParam.EqMidHz), I(WavetableParam.EqMidGainDb), I(WavetableParam.EqHighGainDb));
            effects.Section("output", "Output").Add(I(WavetableParam.MasterGainDb));

            ParamPage voice = layout.Page("voicePage", "Voice");
            voice.Section("amplitude", "Amplitude").Add(I(WavetableParam.AmpLevel), I(WavetableParam.Pan), I(WavetableParam.VelocitySensitivity));
            voice.Section("unison", "Unison").Add(I(WavetableParam.UnisonVoices), I(WavetableParam.UnisonDetuneCents), I(WavetableParam.UnisonSpread), I(WavetableParam.UnisonPositionSpread));
            voice.Section("voicing", "Voicing").Add(I(WavetableParam.VoiceMode), I(WavetableParam.GlideSeconds), I(WavetableParam.BendRange), I(WavetableParam.Tempo));

            var macros = new ParamSection(MacroStripName, "");
            for (int m = 0; m < WavetableParameters.Macros; m++) macros.parameters.Add(I(WavetableParam.Macro1) + m);
            layout.loose.Add(macros);
            return layout;
        }

        /// <summary>Shorter labels where the section says which oscillator, filter, insert, envelope or modulator.</summary>
        static void Labels(ParamLayout layout)
        {
            void Strip(int p, string label) => layout.labels[p] = label;
            for (int j = 0; j < WavetableParameters.Oscillators; j++)
            {
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1Table)), "Table");
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1Warp)), "Warp");
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1WarpAmount)), "Amount");
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1Pitch)), "Pitch");
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1Level)), "Level");
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1Balance)), "Balance");
                Strip(I(WavetableParameters.Osc(j, WavetableParam.Osc1PhaseRestart)), "Restart");
            }
            for (int f = 0; f < WavetableParameters.Filters; f++)
            {
                Strip(I(WavetableParameters.Filter(f, WavetableParam.Filter1Type)), "Type");
                Strip(I(WavetableParameters.Filter(f, WavetableParam.Filter1Cutoff)), "Cutoff");
                Strip(I(WavetableParameters.Filter(f, WavetableParam.Filter1Resonance)), "Resonance");
                Strip(I(WavetableParameters.Filter(f, WavetableParam.Filter1KeyTrack)), "Key Track");
                Strip(I(WavetableParameters.Filter(f, WavetableParam.Filter1Level)), "Level");
            }
            for (int k = 0; k < WavetableParameters.Inserts; k++)
            {
                Strip(I(WavetableParameters.Insert(k, WavetableParam.Insert1Type)), "Type");
                Strip(I(WavetableParameters.Insert(k, WavetableParam.Insert1Place)), "Place");
                Strip(I(WavetableParameters.Insert(k, WavetableParam.Insert1Amount)), "Amount");
                Strip(I(WavetableParameters.Insert(k, WavetableParam.Insert1Mix)), "Mix");
            }
            for (int m = 0; m < WavetableParameters.Modulators; m++)
            {
                WavetableParam b = WavetableParameters.ModulatorBase(m);
                Strip(I(b), "Kind");
                Strip(I(b + 1), "Shape");
                Strip(I(b + 2), "Rate");
                Strip(I(b + 3), "Sync");
                Strip(I(b + 4), "Division");
                Strip(I(b + 5), "Trigger");
                Strip(I(b + 6), "Steps");
                Strip(I(b + 7), "Glide");
            }
            Strip(I(WavetableParam.ModOscPitch), "Pitch");
            Strip(I(WavetableParam.RingTarget), "Ring on");
            Strip(I(WavetableParam.PhaseTarget), "Phase on");
            Strip(I(WavetableParam.PositionTarget), "Position on");
            Strip(I(WavetableParam.FilterFmTarget), "FM on");
            Strip(I(WavetableParam.PositionAmount), "Position");
            Strip(I(WavetableParam.FilterFmAmount), "Filter FM");
            Strip(I(WavetableParam.NoiseBalance), "Balance");
            Strip(I(WavetableParam.FeedbackBalance), "Fb Balance");
            Strip(I(WavetableParam.UnisonPositionSpread), "Pos Spread");
            Strip(I(WavetableParam.EqMidHz), "Mid Hz");
        }

        /// <summary>An oscillator's column: its table, the table drawn at its position, then its knobs.</summary>
        static VisualElement Oscillator(ParamPanelBuilder b, int osc)
        {
            var column = new VisualElement();
            column.AddToClassList(ColumnUssClassName);
            column.Add(b.Control(I(WavetableParameters.Osc(osc, WavetableParam.Osc1Table))));
            var view = new WavetableView { name = WavetableParameters.Osc(osc, WavetableParam.Osc1Position).ToString() };
            view.AddToClassList(ParamControlBinder.ParameterUssClassName);
            view.AddToClassList(WavetableViewUssClassName);
            view.tooltip = "Drag along the frames to move the position.";
            column.Add(view);
            var knobs = new VisualElement();
            knobs.AddToClassList(ParamPanelBuilder.SectionBodyUssClassName);
            column.Add(knobs);
            knobs.Add(b.Control(I(WavetableParameters.Osc(osc, WavetableParam.Osc1Warp))));
            foreach (WavetableParam first in new[]
                     {
                         WavetableParam.Osc1WarpAmount, WavetableParam.Osc1Pitch, WavetableParam.Osc1Level,
                         WavetableParam.Osc1Balance, WavetableParam.Osc1PhaseRestart,
                     })
                knobs.Add(b.Control(I(WavetableParameters.Osc(osc, first))));
            return column;
        }

        /// <summary>The four envelopes: a chooser, one editor shown at a time, and a line of its values.</summary>
        static VisualElement Envelopes(ParamPanelBuilder b)
        {
            var root = new VisualElement();
            var selector = new ToggleButtonGroup { name = EnvelopeSelectorName, label = "Envelope" };
            selector.AddToClassList("synth-choice");
            selector.isMultipleSelection = false;
            selector.allowEmptySelection = false;
            for (int e = 0; e < WavetableParameters.Envelopes; e++) selector.Add(new Button { text = e == 0 ? "1 Amp" : N(e + 1) });
            root.Add(selector);
            var editors = new VisualElement();
            editors.AddToClassList("wavetable-panel__envelopes");
            for (int e = 0; e < WavetableParameters.Envelopes; e++)
            {
                var editor = new BreakpointEditor { name = EnvelopeName(e) };
                editor.AddToClassList(ParamControlBinder.ParameterUssClassName);
                editor.AddToClassList(EnvelopeEditorUssClassName);
                editor.style.display = e == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                editors.Add(editor);
            }
            root.Add(editors);
            var readout = new Label { name = EnvelopeReadoutName };
            readout.AddToClassList("synth-envelope__readout");
            root.Add(readout);
            selector.SetValueWithoutNotify(ToggleButtonGroupState.CreateFromOptions(new[] { true, false, false, false }));
            selector.RegisterValueChangedCallback(e =>
            {
                if (e.target != selector) return;
                for (int k = 0; k < WavetableParameters.Envelopes; k++)
                {
                    VisualElement editor = editors.Q(EnvelopeName(k));
                    if (editor != null) editor.style.display = e.newValue[k] ? DisplayStyle.Flex : DisplayStyle.None;
                }
            });
            return root;
        }

        /// <summary>A modulator's own controls: the LFO's shape, or the sequence's steps, glide and pattern.</summary>
        static VisualElement Modulator(ParamPanelBuilder b, int m)
        {
            WavetableParam first = WavetableParameters.ModulatorBase(m);
            var root = new VisualElement();
            root.AddToClassList("wavetable-panel__modulator");
            var lfo = new VisualElement { name = LfoGroupName(m) };
            lfo.AddToClassList(ParamPanelBuilder.SectionBodyUssClassName);
            lfo.Add(b.Control(I(first + 1)));
            root.Add(lfo);
            var steps = new VisualElement { name = StepsGroupName(m) };
            steps.AddToClassList("wavetable-panel__sequence");
            var knobs = new VisualElement();
            knobs.AddToClassList(ParamPanelBuilder.SectionBodyUssClassName);
            knobs.Add(b.Control(I(first + 6)));
            knobs.Add(b.Control(I(first + 7)));
            steps.Add(knobs);
            var pattern = new StepEditor { name = PatternName(m) };
            pattern.AddToClassList(ParamControlBinder.ParameterUssClassName);
            pattern.AddToClassList(PatternUssClassName);
            steps.Add(pattern);
            root.Add(steps);
            return root;
        }
    }
}
