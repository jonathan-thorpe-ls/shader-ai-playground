// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13): the generated panel, its binding to
// the wavetable synth, its reuse for another instrument, the phone form and the Inspector.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Editor;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Measure;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.UI.Tests
{
    // Phase 5, M13
    public class WavetablePanelTests
    {
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/WavetableSynthPanel.uxml";
        const string CompactUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/WavetableSynthCompact.uxml";

        static WavetableSynthGenerator CreateSynth(WavetableSet set)
        {
            var go = new GameObject("Wavetable Synth");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<WavetableSynthGenerator>();
            synth.playOnEnable = false;
            synth.tables = set;
            go.SetActive(true);
            return synth;
        }

        static VisualElement Load(TestPanel panel, string path)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.That(tree, Is.Not.Null, path);
            VisualElement root = tree.Instantiate();
            root.style.flexGrow = 1f;
            panel.Root.Add(root);
            return root;
        }

        static void AssertEachStoredParameterOnce(IEnumerable<int> placed, string what)
        {
            int[] counts = new int[WavetableParameters.Count];
            foreach (int p in placed) counts[p]++;
            for (int p = 0; p < WavetableParameters.Count; p++)
            {
                var parameter = (WavetableParam)p;
                Assert.That(counts[p], Is.EqualTo(WavetableParameters.Info(parameter).persist ? 1 : 0), what + ": " + parameter);
            }
        }

        [Test]
        public void TheLayoutPlacesEveryStoredParameterOnceAndOtherIsEmpty()
        {
            var builder = new ParamPanelBuilder(p => WavetableParameters.Info((WavetableParam)p), WavetableParameters.Count);
            ParamPanel panel = builder.Build(WavetablePanelLayout.Create());
            Assert.That(panel.Other.Select(p => ((WavetableParam)p).ToString()), Is.Empty, "the Other section");
            Assert.That(panel.Section(ParamPanelBuilder.OtherSectionName), Is.Null);
            AssertEachStoredParameterOnce(panel.Placed, "placed");
            Assert.That(panel.Root.Query<Tab>().ToList().Select(t => t.label),
                Is.EqualTo(new[] { "Oscillators", "Filters", "Envelopes", "Modulators", "Routes", "Effects", "Voice" }));
            Assert.That(panel.Loose[WavetablePanelLayout.MacroStripName].Query<Knob>().ToList().Count, Is.EqualTo(WavetableParameters.Macros));
        }

        [Test]
        public void AParameterTheLayoutLeavesOutLandsInOther()
        {
            var builder = new ParamPanelBuilder(p => WavetableParameters.Info((WavetableParam)p), WavetableParameters.Count);
            ParamLayout layout = WavetablePanelLayout.Create();
            layout.pages.First(p => p.name == "effectsPage").sections.First(s => s.name == "output").parameters.Clear();
            ParamPanel panel = builder.Build(layout);
            Assert.That(panel.Other, Is.EqualTo(new[] { (int)WavetableParam.MasterGainDb }));
            VisualElement other = panel.Section(ParamPanelBuilder.OtherSectionName);
            Assert.That(other, Is.Not.Null);
            Assert.That(other.Q<Knob>(nameof(WavetableParam.MasterGainDb)), Is.Not.Null);
            Assert.That(panel.Root.Query<Tab>().Last().Q(ParamPanelBuilder.OtherSectionName), Is.SameAs(other), "on the last page");
        }

        [Test]
        public void TheControlsFollowTheKindOfEachParameter()
        {
            var builder = new ParamPanelBuilder(p => WavetableParameters.Info((WavetableParam)p), WavetableParameters.Count);
            ParamPanel panel = builder.Build(WavetablePanelLayout.Create());
            VisualElement root = panel.Root;
            Assert.That(root.Q(nameof(WavetableParam.Filter1Cutoff)), Is.InstanceOf<Knob>());
            Assert.That(root.Q(nameof(WavetableParam.Filter1Type)), Is.InstanceOf<DropdownField>(), "eight choices");
            Assert.That(root.Q(nameof(WavetableParam.VoiceMode)), Is.InstanceOf<ToggleButtonGroup>(), "three choices");
            Assert.That(root.Q(nameof(WavetableParam.Insert1Place)), Is.InstanceOf<DropdownField>(), "long choices, a drop-down by the layout");
            Assert.That(root.Q(nameof(WavetableParam.ChorusOn)), Is.InstanceOf<Toggle>());
            Assert.That(root.Q(nameof(WavetableParam.Route7Amount)), Is.InstanceOf<Slider>(), "an amount in a table row");
            Assert.That(root.Q(nameof(WavetableParam.Route7Source)), Is.InstanceOf<DropdownField>());
            Assert.That(root.Q(nameof(WavetableParam.Osc2Position)), Is.InstanceOf<WavetableView>());
            Assert.That(root.Q(WavetablePanelLayout.EnvelopeName(2)), Is.InstanceOf<BreakpointEditor>());
            Assert.That(root.Q(WavetablePanelLayout.PatternName(3)), Is.InstanceOf<StepEditor>());
            Assert.That(((Knob)root.Q(nameof(WavetableParam.Osc3Pitch))).label, Is.EqualTo("Pitch"), "the section names the oscillator");
            List<Label> indices = root.Query<Label>(className: ParamPanelBuilder.RowIndexUssClassName).ToList().Where(l => l.text.Length > 0).ToList();
            Assert.That(indices.Select(l => l.text), Is.EqualTo(Enumerable.Range(1, 16).Select(i => i.ToString())), "routes numbered 1 to 16 over two tables");
        }

        [Test]
        public void EveryStoredParameterIsBoundOnceAndTheTablesAreTheSets()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSet set = FactoryWavetables.CreateInMemory();
            WavetableSynthGenerator synth = CreateSynth(set);
            try
            {
                ParamPanel pages = WavetablePanelLayout.Populate(root);
                Assert.That(pages.Other, Is.Empty);
                Assert.That(root.Q(WavetablePanelLayout.MacroStripHostName).Q<Knob>(nameof(WavetableParam.Macro8)), Is.Not.Null, "the strip in its place");
                using var binding = new WavetableBinding(root, synth);
                Assert.That(binding.UnknownNames, Is.Empty);
                AssertEachStoredParameterOnce(binding.BoundParameters.Select(p => (int)p), "bound");

                // The chooser lists the set; a choice sets the parameter and draws the table.
                var chooser = root.Q<DropdownField>(nameof(WavetableParam.Osc2Table));
                Assert.That(chooser.choices, Is.EqualTo(set.tables.Select(t => t.tableName).ToList()));
                var log = new List<string>();
                synth.ParameterChanged += (p, v) => log.Add(FormattableString.Invariant($"{p} {v}"));
                chooser.index = 5;
                Assert.That(log, Does.Contain("Osc2Table 5"));
                Assert.That(synth.GetParameterTarget(WavetableParam.Osc2Table), Is.EqualTo(5f));
                Assert.That(synth.initialPatch.TryGetText(nameof(WavetableParam.Osc2Table), out string tableName) ? tableName : null,
                    Is.EqualTo(set.tables[5].tableName), "the patch names the table");
                var view = root.Q<WavetableView>(nameof(WavetableParam.Osc2Position));
                Assert.That(view.Model.FrameCount, Is.EqualTo(set.tables[5].frameCount), "the view draws the chosen table");

                // A change from elsewhere moves the chooser and the view, without an echo.
                log.Clear();
                synth.SetParameter(WavetableParam.Osc2Table, 2f);
                synth.SetParameter(WavetableParam.Osc2Position, 0.75f);
                Assert.That(chooser.value, Is.EqualTo(set.tables[2].tableName));
                Assert.That(view.position, Is.EqualTo(0.75f));
                Assert.That(view.Model.FrameCount, Is.EqualTo(set.tables[2].frameCount));
                Assert.That(log, Is.EqualTo(new[] { "Osc2Table 2", "Osc2Position 0.75" }), "no echo");

                // Dragging the view sets the position.
                log.Clear();
                view.SetValue(0.25f);
                Assert.That(log, Is.EqualTo(new[] { "Osc2Position 0.25" }));
            }
            finally
            {
                Object.DestroyImmediate(synth.gameObject);
                Object.DestroyImmediate(set);
            }
        }

        [Test]
        public void ABreakpointDragWritesItsPointsParametersAndAPatchLoadMovesTheEditor()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                var tabs = root.Q<TabView>("pages");
                tabs.activeTab = tabs.Q<Tab>("envelopesPage");
                var editor = root.Q<BreakpointEditor>(WavetablePanelLayout.EnvelopeName(0));
                Mouse.Layout(panel);
                Assert.That(editor.contentRect.width, Is.GreaterThan(100f), "the editor is laid out");
                BreakpointEditorModel m = editor.Model;
                Assert.That(m.Count, Is.EqualTo((int)synth.GetParameterTarget(WavetableParam.Env1Points)));
                Assert.That(m.Sustain, Is.EqualTo((int)synth.GetParameterTarget(WavetableParam.Env1Sustain) - 1), "1-based in the parameters");

                var log = new List<string>();
                synth.ParameterChanged += (p, v) => log.Add(p.ToString());
                // Point 2 (index 1) moves later and lower; then its segment's middle bends the curve.
                Vector2 from = m.PointPosition(1);
                Vector2 to = from + new Vector2(30f, 25f);
                Mouse.Send<PointerDownEvent>(editor, EventType.MouseDown, editor.LocalToWorld(from));
                Mouse.Send<PointerMoveEvent>(editor, EventType.MouseDrag, editor.LocalToWorld(to));
                Mouse.Send<PointerUpEvent>(editor, EventType.MouseUp, editor.LocalToWorld(to));
                Vector2 handle = m.CurveHandle(1);
                Mouse.Send<PointerDownEvent>(editor, EventType.MouseDown, editor.LocalToWorld(handle));
                Mouse.Send<PointerMoveEvent>(editor, EventType.MouseDrag, editor.LocalToWorld(handle + new Vector2(0f, -30f)));
                Mouse.Send<PointerUpEvent>(editor, EventType.MouseUp, editor.LocalToWorld(handle + new Vector2(0f, -30f)));
                Assert.That(log.Distinct(), Is.EquivalentTo(new[] { "Env1Point2Time", "Env1Point2Level", "Env1Point2Curve" }));
                Assert.That(synth.GetParameterTarget(WavetableParam.Env1Point2Time), Is.EqualTo(m.TimeOf(1)).Within(1e-6f));
                Assert.That(synth.GetParameterTarget(WavetableParam.Env1Point2Level), Is.EqualTo(m.LevelOf(1)).Within(1e-6f));
                Assert.That(synth.GetParameterTarget(WavetableParam.Env1Point2Curve), Is.EqualTo(m.CurveOf(1)).Within(1e-6f));

                // A patch moves the editor: its points, its count, its sustain and loop.
                SynthPatch patch = synth.CapturePatch("Moved");
                patch.SetEntry(nameof(WavetableParam.Env1Points), 5f);
                patch.SetEntry(nameof(WavetableParam.Env1Point3Time), 0.75f);
                patch.SetEntry(nameof(WavetableParam.Env1Point3Level), 0.2f);
                patch.SetEntry(nameof(WavetableParam.Env1Sustain), 4f);
                patch.SetEntry(nameof(WavetableParam.Env1LoopStart), 2f);
                patch.SetEntry(nameof(WavetableParam.Env1LoopEnd), 3f);
                Assert.That(synth.ApplyPatch(patch), Is.True);
                Assert.That(m.Count, Is.EqualTo(5));
                Assert.That(m.TimeOf(2), Is.EqualTo(0.75f).Within(1e-6f));
                Assert.That(m.LevelOf(2), Is.EqualTo(0.2f).Within(1e-6f));
                Assert.That(m.Sustain, Is.EqualTo(3));
                Assert.That((m.LoopStart, m.LoopEnd), Is.EqualTo((1, 2)));
                Assert.That(root.Q<Label>(WavetablePanelLayout.EnvelopeReadoutName).text, Does.StartWith("Envelope 1: 5 points, sustain 4, loop 2 to 3"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void AModulatorShowsItsKindsControlsAndItsSteps()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                VisualElement lfo = root.Q(WavetablePanelLayout.LfoGroupName(1));
                VisualElement sequence = root.Q(WavetablePanelLayout.StepsGroupName(1));
                synth.SetParameter(WavetableParam.Modulator2Kind, (float)ModulatorKind.Lfo);
                Assert.That((lfo.style.display.value, sequence.style.display.value), Is.EqualTo((DisplayStyle.Flex, DisplayStyle.None)));
                var kind = root.Q<ToggleButtonGroup>(nameof(WavetableParam.Modulator2Kind));
                kind.value = ToggleButtonGroupState.CreateFromOptions(new[] { false, true });
                Assert.That(synth.GetParameterTarget(WavetableParam.Modulator2Kind), Is.EqualTo((float)ModulatorKind.Steps));
                Assert.That((lfo.style.display.value, sequence.style.display.value), Is.EqualTo((DisplayStyle.None, DisplayStyle.Flex)), "a choice from the panel shows the sequence");

                var pattern = root.Q<StepEditor>(WavetablePanelLayout.PatternName(1));
                synth.SetParameter(WavetableParam.Modulator2Steps, 6f);
                Assert.That(pattern.steps, Is.EqualTo(6));
                synth.SetParameter(WavetableParam.Modulator2Step4, -0.5f);
                Assert.That(pattern.Model.ValueOf(3), Is.EqualTo(-0.5f));
                // A tap on the third bar, a quarter of the way up, sets that step only.
                var tabs = root.Q<TabView>("pages");
                tabs.activeTab = tabs.Q<Tab>("modulatorsPage");
                Mouse.Layout(panel);
                Assert.That(pattern.contentRect.width, Is.GreaterThan(50f), "the pattern is laid out");
                var log = new List<string>();
                synth.ParameterChanged += (p, v) => log.Add(p.ToString());
                StepEditorModel model = pattern.Model;
                Vector2 at = new Vector2(model.Slot(2).center.x, model.ValueY(0.25f));
                Mouse.Send<PointerDownEvent>(pattern, EventType.MouseDown, pattern.LocalToWorld(at));
                Mouse.Send<PointerUpEvent>(pattern, EventType.MouseUp, pattern.LocalToWorld(at));
                Assert.That(log, Is.EqualTo(new[] { "Modulator2Step3" }));
                Assert.That(synth.GetParameterTarget(WavetableParam.Modulator2Step3), Is.EqualTo(model.ValueOf(2)).Within(1e-6f));
                Assert.That(model.ValueOf(2), Is.EqualTo(0.25f).Within(0.02f));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        /// <summary>
        /// The editors show nothing live without a note (phase 7, item 31), also after one was shown:
        /// a Poll without an instance clears what an earlier note left.
        /// </summary>
        [Test]
        public void ThePanelShowsNoLiveLevelOrStepWithoutANote()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                var editor = root.Q<BreakpointEditor>(WavetablePanelLayout.EnvelopeName(3));
                var pattern = root.Q<StepEditor>(WavetablePanelLayout.PatternName(0));
                editor.liveLevel = 0.5f;
                pattern.playingStep = 2;
                binding.Poll(0.016f);
                Assert.That(float.IsNaN(editor.liveLevel), Is.True, "no level");
                Assert.That(pattern.playingStep, Is.EqualTo(-1), "no step");
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        static void Route(WavetableSynthGenerator synth, int r, WavetableSource source, WavetableDestination to, float amount, WavetableSource scale = WavetableSource.None)
        {
            synth.SetParameter(WavetableParameters.RouteSource(r), (float)source);
            synth.SetParameter(WavetableParameters.RouteScale(r), (float)scale);
            synth.SetParameter(WavetableParameters.RouteDestination(r), (float)to);
            synth.SetParameter(WavetableParameters.RouteAmount(r), amount);
        }

        [Test]
        public void TheRoutesListTheMacrosByName()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                var source = root.Q<DropdownField>(nameof(WavetableParam.Route1Source));
                var scale = root.Q<DropdownField>(nameof(WavetableParam.Route1Scale));
                Route(synth, 0, WavetableSource.Macro2, WavetableDestination.Pan, 0.5f, WavetableSource.Macro3);
                Assert.That((source.value, scale.value), Is.EqualTo(("Macro 2", "Macro 3")));
                synth.SetMacroName(1, "Growl");
                synth.SetMacroName(2, "Velocity");
                Assert.That((source.value, scale.value), Is.EqualTo(("Growl", "Velocity (3)")), "a name that another source has gets its number");
                Assert.That(source.choices, Has.Count.EqualTo(WavetableParameters.SourceCount).And.No.Member("Macro 2"));
                source.index = (int)WavetableSource.Macro3;
                Assert.That(synth.GetParameterTarget(WavetableParam.Route1Source), Is.EqualTo((float)WavetableSource.Macro3));
                source.index = (int)WavetableSource.Velocity;
                Assert.That(synth.GetParameterTarget(WavetableParam.Route1Source), Is.EqualTo((float)WavetableSource.Velocity));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void AMacroThatMovesNothingIsDimmed()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                var first = root.Q<Knob>(nameof(WavetableParam.Macro1));
                var second = root.Q<Knob>(nameof(WavetableParam.Macro2));
                synth.SetMacroName(0, "Growl");
                Assert.That((first.idle, second.idle), Is.EqualTo((true, true)), "a name moves nothing");
                Route(synth, 0, WavetableSource.Macro1, WavetableDestination.Pan, 0.5f);
                Route(synth, 1, WavetableSource.Modulator1, WavetableDestination.Pitch, 0.5f, WavetableSource.Macro2);
                Assert.That((first.idle, second.idle), Is.EqualTo((false, false)), "the source of a route, and the scale of one");
                synth.SetParameter(WavetableParam.Route1Amount, 0f);
                synth.SetParameter(WavetableParam.Route2Destination, 0f);
                Assert.That((first.idle, second.idle), Is.EqualTo((true, true)), "no amount, nowhere to go");
                Assert.That(first.enabledSelf, Is.True, "it still turns");
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void AKnobShowsWhereTheMacrosTakeIt()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                ParamInfo info = WavetableParameters.Info(WavetableParam.Filter1Cutoff);
                var cutoff = root.Q<Knob>(nameof(WavetableParam.Filter1Cutoff));
                synth.SetParameter(WavetableParam.Filter1Cutoff, 1000f);
                Assert.That(cutoff.movedTo, Is.NaN);
                Route(synth, 0, WavetableSource.Macro1, WavetableDestination.Cutoff, 0.25f);
                Assert.That(cutoff.movedTo, Is.EqualTo(cutoff.value).Within(1e-5f), "the macro rests at 0");
                Assert.That(cutoff.reachLow, Is.EqualTo(info.ToNormalised(250f)).Within(1e-5f), "two octaves down");
                Assert.That(cutoff.reachHigh, Is.EqualTo(info.ToNormalised(4000f)).Within(1e-5f));

                synth.SetParameter(WavetableParam.Macro1, 0.5f);
                Assert.That(cutoff.movedTo, Is.EqualTo(info.ToNormalised(2000f)).Within(1e-5f));
                Assert.That(cutoff.value, Is.EqualTo(info.ToNormalised(1000f)).Within(1e-5f), "the knob keeps the patch's value");
                Assert.That(root.Q<Knob>(nameof(WavetableParam.Filter2Cutoff)).movedTo, Is.Not.NaN, "both filters");

                synth.StreamContribution(synth.MacroParameter(0), -1f);
                binding.Poll(0.02f);
                Assert.That(cutoff.movedTo, Is.EqualTo(info.ToNormalised(500f)).Within(1e-5f), "what pulls on the macro is in it");
                synth.StreamContribution(synth.MacroParameter(0), 0f);

                Route(synth, 1, WavetableSource.ModWheel, WavetableDestination.Osc1Position, 0.4f);
                var position = root.Q<WavetableView>(nameof(WavetableParam.Osc1Position));
                synth.SetParameter(WavetableParam.ModWheel, 1f);
                binding.Poll(0.02f);
                Assert.That(position.movedTo - position.position, Is.EqualTo(0.4f).Within(1e-5f), "a table's position too");
                Assert.That(position.reachLow, Is.EqualTo(position.position).Within(1e-5f), "the wheel goes one way");

                synth.SetParameter(WavetableParam.Route1Scale, (float)WavetableSource.Velocity);
                Assert.That(cutoff.movedTo, Is.NaN, "scaled by the note's own source it is another for each note");
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void TheMacroKnobsAreNamedByThePatch()
        {
            using var panel = new TestPanel(1920f, 1080f);
            VisualElement root = Load(panel, PanelUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                WavetablePanelLayout.Populate(root);
                using var binding = new WavetableBinding(root, synth);
                var first = root.Q<Knob>(nameof(WavetableParam.Macro1));
                var third = root.Q<Knob>(nameof(WavetableParam.Macro3));
                Assert.That(first.label, Is.EqualTo("Macro 1"), "no name: the parameter's label");
                SynthPatch patch = synth.CapturePatch("Named");
                patch.SetText(SynthPatch.MacroNameId(0), "Growl");
                patch.SetText(SynthPatch.MacroNameId(2), "Air");
                synth.ApplyPatch(patch);
                Assert.That((first.label, third.label), Is.EqualTo(("Growl", "Air")));
                synth.SetMacroName(2, "Shimmer");
                Assert.That(third.label, Is.EqualTo("Shimmer"));
                synth.SetMacroName(2, null);
                Assert.That(third.label, Is.EqualTo("Macro 3"));
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void TheResonatorsTwelveParametersFromAThreeLineLayout()
        {
            // Proof of reuse (phase 5 plan §5.11): the builder knows no instrument.
            var layout = new ParamLayout();
            ParamPage page = layout.Page("resonatorPage", "Resonator");
            for (int s = 0; s < 3; s++)
                page.Section("part" + s, "Part " + s).parameters.AddRange(Enumerable.Range(s * 4, 4));
            var builder = new ParamPanelBuilder(p => ResonatorParameters.Info((ResonatorParam)p), ResonatorParameters.Count);
            ParamPanel built = builder.Build(layout);
            Assert.That(ResonatorParameters.Count, Is.EqualTo(12));
            Assert.That(built.Other, Is.Empty);

            using var panel = new TestPanel();
            panel.Root.Add(built.Root);
            var go = new GameObject("Resonator");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var resonator = go.AddComponent<ResonatorGenerator>();
            resonator.playOnEnable = false;
            go.SetActive(true);
            try
            {
                using var binding = new ResonatorBinding(built.Root, resonator);
                Assert.That(binding.UnknownNames, Is.Empty);
                Assert.That(binding.BoundParameters.Distinct().Count(), Is.EqualTo(12));
                Assert.That(binding.BoundParameters.Count, Is.EqualTo(12));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ThePhoneFormPutsThePagesInTheOverlayWithAStatusTab()
        {
            using var panel = new TestPanel(569f, 256f);
            VisualElement root = Load(panel, CompactUxml);
            WavetableSynthGenerator synth = CreateSynth(null);
            try
            {
                ParamPanel pages = WavetablePanelLayout.Populate(root);
                Assert.That(pages.Root.name, Is.EqualTo(WavetablePanelLayout.CompactTabsName));
                Assert.That(root.Q(className: "synth-compact__settings").Q<TabView>(WavetablePanelLayout.CompactTabsName), Is.SameAs(pages.Root));
                Assert.That(pages.Root.Q<Tab>(SynthCompactLayout.StatusTabName), Is.Not.Null);
                using var binding = new WavetableBinding(root, synth);
                AssertEachStoredParameterOnce(binding.BoundParameters.Select(p => (int)p), "bound on the phone");
                using var compact = new SynthCompactLayout(root, synth);
                compact.OpenSettings(SynthCompactLayout.StatusTabName);
                Assert.That(compact.IsSettingsOpen, Is.True);
                Assert.That(compact.StartMeasurement(), Is.False, "the measurement is the subtractive synth's");
                Assert.That(synth.GetComponent<SynthMeasurement>(), Is.Null);
            }
            finally { Object.DestroyImmediate(synth.gameObject); }
        }

        [Test]
        public void TheInspectorOpensWithEveryStoredParameterBound()
        {
            WavetableSet set = FactoryWavetables.CreateInMemory();
            WavetableSynthGenerator synth = CreateSynth(set);
            var errors = new List<string>();
            void OnLog(string condition, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception) errors.Add(condition);
            }
            Application.logMessageReceived += OnLog;
            try
            {
                var editor = (WavetableSynthGeneratorEditor)UnityEditor.Editor.CreateEditor(synth);
                try
                {
                    using var panel = new TestPanel(420f, 900f);
                    VisualElement root = editor.CreateInspectorGUI();
                    panel.Root.Add(root);
                    Mouse.Layout(panel);
                    Assert.That(editor.Binding, Is.Not.Null);
                    Assert.That(editor.Binding.UnknownNames, Is.Empty);
                    AssertEachStoredParameterOnce(editor.Binding.BoundParameters.Select(p => (int)p), "the Inspector");
                    Assert.That(root.Q<Knob>(nameof(WavetableParam.Filter1Cutoff)), Is.Not.Null);
                    root.Q<Knob>(nameof(WavetableParam.Filter1Cutoff)).value = 0.5f;
                    Assert.That(EditorUtility.IsDirty(synth), Is.True, "an edit marks the object");
                }
                finally { Object.DestroyImmediate(editor); }
                Assert.That(errors, Is.Empty);
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                Object.DestroyImmediate(synth.gameObject);
                Object.DestroyImmediate(set);
            }
        }
    }
}
