// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14), after WavetablePanelLayout.

using System.Globalization;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine.UIElements;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Where the semi-modular instrument's parameters go (phase 8 plan §5.6): a page with the patch as
    /// a diagram and the chosen slot beside it, then its envelopes, modulators, routes, and voice and
    /// output, with the eight macros in a strip. The slots' own controls are made by
    /// <see cref="SemiModularBinding"/>, since they change with the module.
    /// </summary>
    public static class SemiModularPanelLayout
    {
        public const string MacroStripName = "macros";
        public const string DiagramName = "diagram", SlotName = "slot";
        public const string EnvelopeSelectorName = "shapeSelector", EnvelopeEditorName = "shapeEditor", EnvelopeReadoutName = "shapeReadout";
        public const string BeatsName = "shapeBeats", AgainName = "shapeAgain", ZoomInName = "shapeZoomIn", ZoomOutName = "shapeZoomOut", ShowAllName = "shapeShowAll";
        public const string PointName = "shapePoint", TimeMacroName = "pointTimeMacro", LevelMacroName = "pointLevelMacro", TimeAmountName = "pointTimeAmount", LevelAmountName = "pointLevelAmount";
        /// <summary>How the eight envelopes are called: the first three are the channels' levels.</summary>
        static readonly string[] EnvelopeNames = { "1 (A)", "2 (B)", "3 (C)", "4", "5", "6", "7", "8" };

        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>Builds the pages and the macro strip into a panel's document or an Inspector, and returns what was built.</summary>
        public static ParamPanel Populate(VisualElement root)
        {
            ParamTable table = SemiModularPatches.Table(SemiModularPatches.ModulesIn(SemiModularPatches.Defaults()));
            var builder = new ParamPanelBuilder(p => table[p], P.Count);
            ParamPanel panel = builder.Build(Create());
            VisualElement host = root.Q(WavetablePanelLayout.PagesHostName) ?? root;
            host.Add(panel.Root);
            VisualElement macros = panel.Loose[MacroStripName];
            VisualElement strip = root.Q(WavetablePanelLayout.MacroStripHostName);
            if (strip != null) strip.Add(macros);
            else host.Insert(host.IndexOf(panel.Root), macros);
            return panel;
        }

        public static ParamLayout Create()
        {
            var layout = new ParamLayout();

            ParamPage patch = layout.Page("patchPage", "Patch");
            ParamSection diagram = patch.Section("diagramSection", "");
            diagram.custom = _ => new SemiModularDiagram { name = DiagramName };
            for (int p = 0; p < P.VelocitySensitivity; p++) diagram.claims.Add(p);
            patch.Section("slotSection", "").custom = _ => new VisualElement { name = SlotName };

            ParamPage envelopes = layout.Page("envelopesPage", "Envelopes");
            envelopes.Section("envelopes", "").custom = _ => Envelopes();

            ParamPage modulators = layout.Page("modulatorsPage", "Modulators");
            for (int m = 0; m < P.Modulators; m++)
            {
                int mod = m, b = P.Modulator(m);
                ParamSection s = modulators.Section("modulator" + N(m + 1), "Modulator " + N(m + 1));
                s.Add(b, b + 5, b + 2, b + 3, b + 4); // kind, trigger, rate, sync, division
                s.custom = builder => Modulator(builder, mod);
                for (int k = 0; k < StepModulator.MaxSteps; k++) s.claims.Add(b + WavetableParameters.ModulatorHeader + k);
                foreach ((int k, string label) in new[] { (0, "Kind"), (1, "Shape"), (2, "Rate"), (3, "Sync"), (4, "Division"), (5, "Trigger"), (6, "Steps"), (7, "Glide") })
                    layout.labels[b + k] = label;
            }

            ParamPage routes = layout.Page("routesPage", "Routes");
            const int parts = 3, each = P.Routes / parts;
            for (int part = 0; part < parts; part++)
            {
                ParamSection s = routes.Section("routes" + N(part + 1), "Routes " + N(part * each + 1) + " to " + N((part + 1) * each));
                s.headings = new[] { "", "From", "Scaled by", "To", "Amount" };
                s.firstRow = part * each + 1;
                for (int r = part * each; r < (part + 1) * each; r++) s.rows.Add(new[] { P.Route(r), P.Route(r) + 1, P.Route(r) + 2, P.Route(r) + 3 });
            }

            ParamPage voice = layout.Page("voicePage", "Voice and output");
            voice.Section("voicing", "Voice").Add(P.VoiceMode, P.GlideSeconds, P.VelocitySensitivity, P.BendRange, P.Tempo);
            voice.Section("output", "Output").Add(P.MasterGainDb);

            var macros = new ParamSection(MacroStripName, "");
            for (int m = 0; m < P.Macros; m++) macros.parameters.Add(P.Macro1 + m);
            layout.loose.Add(macros);
            return layout;
        }

        static VisualElement Of(string ussClass, params VisualElement[] children)
        {
            var e = new VisualElement();
            e.AddToClassList(ussClass);
            foreach (VisualElement c in children) e.Add(c);
            return e;
        }

        /// <summary>The eight envelopes: a chooser, one editor of up to 64 points, and what the chosen point follows.</summary>
        static VisualElement Envelopes()
        {
            var root = new VisualElement();
            var selector = new ToggleButtonGroup { name = EnvelopeSelectorName, label = "Envelope", isMultipleSelection = false, allowEmptySelection = false };
            selector.AddToClassList("synth-choice");
            var first = new bool[P.Envelopes];
            first[0] = true;
            for (int e = 0; e < P.Envelopes; e++) selector.Add(new Button { text = EnvelopeNames[e] });
            selector.SetValueWithoutNotify(ToggleButtonGroupState.CreateFromOptions(first));
            var again = new DropdownField { name = AgainName, label = "Starts again", tooltip = "While the note is held" };
            again.AddToClassList(ParamPanelBuilder.DropdownUssClassName);
            var beats = new Toggle { name = BeatsName, label = "In beats", tooltip = "The times are beats of the tempo, not seconds" };
            beats.AddToClassList(ParamPanelBuilder.ToggleUssClassName);
            root.Add(Of("shape-page__head", selector, beats, again, Of("shape-page__zoom",
                new Button { name = ZoomOutName, text = "-", tooltip = "Show more" },
                new Button { name = ZoomInName, text = "+", tooltip = "Show less, larger; the wheel does it too" },
                new Button { name = ShowAllName, text = "All" })));
            var editor = new BreakpointEditor { name = EnvelopeEditorName, detailed = true };
            editor.Model.SetMaxSeconds(EnvelopeShape.MaxSeconds);
            editor.AddToClassList("shape-page__editor");
            root.Add(editor);
            var readout = new Label { name = EnvelopeReadoutName };
            readout.AddToClassList("synth-envelope__readout");
            var point = new VisualElement { name = PointName };
            point.AddToClassList("shape-page__point");
            point.Add(Follow(TimeMacroName, TimeAmountName, "Its time follows"));
            point.Add(Follow(LevelMacroName, LevelAmountName, "Its level follows"));
            root.Add(Of("shape-page__foot", readout, point));
            return root;
        }

        static VisualElement Follow(string macro, string amount, string label)
        {
            var choice = new DropdownField { name = macro, label = label };
            choice.AddToClassList(ParamPanelBuilder.DropdownUssClassName);
            var slider = new Slider(-1f, 1f) { name = amount };
            slider.AddToClassList(ParamPanelBuilder.SliderUssClassName);
            var readout = new Label { name = amount + "Text" };
            readout.AddToClassList(ParamControlBinder.ReadoutUssClassName);
            return Of("shape-page__follow", choice, slider, readout);
        }

        /// <summary>A modulator's own controls, as the wavetable panel's: the shape of an LFO, or the steps, glide and pattern of a sequence.</summary>
        static VisualElement Modulator(ParamPanelBuilder b, int m)
        {
            int first = P.Modulator(m);
            var lfo = Of(ParamPanelBuilder.SectionBodyUssClassName, b.Control(first + 1));
            lfo.name = WavetablePanelLayout.LfoGroupName(m);
            var pattern = new StepEditor { name = WavetablePanelLayout.PatternName(m) };
            pattern.AddToClassList(WavetablePanelLayout.PatternUssClassName);
            var steps = new VisualElement { name = WavetablePanelLayout.StepsGroupName(m) };
            steps.Add(Of(ParamPanelBuilder.SectionBodyUssClassName, b.Control(first + 6), b.Control(first + 7)));
            steps.Add(pattern);
            return Of("wavetable-panel__modulator", lfo, steps);
        }
    }
}
