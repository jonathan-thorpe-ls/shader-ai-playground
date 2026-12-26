// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14): the semi-modular synth's panel, its
// diagram, the slot chosen in it, the routes, the envelopes and the Inspector.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Editor;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using L = Sonosthesia.Sound.UI.Synth.SemiModularPanelLayout;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.UI.Tests
{
    public class SemiModularPanelTests
    {
        const string PanelUxml = "Packages/com.sonosthesia.sound.ui/Runtime/Synth/SemiModularSynthPanel.uxml";

        TestPanel _panel;
        VisualElement _root;
        SemiModularSynthGenerator _synth;

        [SetUp]
        public void SetUp()
        {
            _panel = new TestPanel(1920f, 1080f);
            _root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PanelUxml).Instantiate();
            _root.style.flexGrow = 1f;
            _panel.Root.Add(_root);
            var go = new GameObject("Semi-Modular Synth");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            _synth = go.AddComponent<SemiModularSynthGenerator>();
            _synth.playOnEnable = false;
            _synth.tables = FactoryWavetables.CreateInMemory();
            go.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            _panel.Dispose();
            Object.DestroyImmediate(_synth.gameObject);
        }

        SemiModularBinding Bind()
        {
            L.Populate(_root);
            return new SemiModularBinding(_root, _synth);
        }

        static int Slot(string name) => SemiModularPatches.SlotNamed(name);
        int Id(string id) => _synth.Find(id);
        SemiModularDiagram Diagram => _root.Q<SemiModularDiagram>(L.DiagramName);
        VisualElement ChosenSlot => _root.Q(L.SlotName);

        void Route(int route, SemiModularSource source, SemiModularDestination to, float amount)
        {
            _synth.SetParameter(P.Route(route), (float)source);
            _synth.SetParameter(P.Route(route) + 2, (float)to);
            _synth.SetParameter(P.Route(route) + 3, amount);
        }

        [Test]
        public void TheRoutesListTheMacrosByNameAndOnesThatMoveNothingAreDimmed()
        {
            using SemiModularBinding binding = Bind();
            var source = _root.Q<DropdownField>("Route1Source");
            Knob first = _root.Q<Knob>("Macro1"), second = _root.Q<Knob>("Macro2"), third = _root.Q<Knob>("Macro3");
            for (int r = 0; r < P.Routes; r++) Route(r, SemiModularSource.None, SemiModularDestination.None, 0f);
            _synth.SetMacroName(0, "Bloom");
            Assert.That(source.choices[(int)SemiModularSource.Macro1], Is.EqualTo("Bloom"));
            Assert.That((first.idle, second.idle, third.idle), Is.EqualTo((true, true, true)));

            _synth.SetModule(Slot("A1"), ModuleType.Filter);
            Route(0, SemiModularSource.Macro1, SemiModularDestination.A1Cell1, 0.25f);
            Assert.That(source.value, Is.EqualTo("Bloom"));
            Assert.That(first.idle, Is.False);
            _synth.SetModule(Slot("A1"), ModuleType.Off);
            Assert.That(first.idle, Is.True, "an empty slot is no target");

            var shape = new PatchEnvelope(_synth.GetEnvelope(0));
            PatchPoint point = shape.points[1];
            point.levelMacro = 2;
            point.levelAmount = 0.5f;
            shape.points[1] = point;
            _synth.SetEnvelope(0, shape.ToShape());
            Assert.That((second.idle, third.idle), Is.EqualTo((false, true)), "a point of an envelope is a target");
        }

        [Test]
        public void AKnobShowsWhereTheMacrosTakeIt()
        {
            using SemiModularBinding binding = Bind();
            for (int r = 0; r < P.Routes; r++) Route(r, SemiModularSource.None, SemiModularDestination.None, 0f);
            int slot = Slot("A1");
            _synth.SetModule(slot, ModuleType.Filter);
            int cutoff = P.Cell(slot, 0);
            ParamInfo info = _synth.ParameterTable[cutoff];
            _synth.SetParameter(cutoff, 1000f);
            Route(0, SemiModularSource.Macro1, SemiModularDestination.A1Cell1, 0.25f);
            _synth.SetParameter(P.Macro1, -0.5f);
            binding.Choose(slot);
            var knob = _root.Q<Knob>(info.id);
            Assert.That(knob.value, Is.EqualTo(info.ToNormalised(1000f)).Within(1e-4f));
            Assert.That(knob.movedTo, Is.EqualTo(info.ToNormalised(500f)).Within(1e-4f), "a slot's knobs show it as soon as they are made");
            _synth.SetParameter(P.Macro1, 1f);
            Assert.That(knob.movedTo, Is.EqualTo(info.ToNormalised(4000f)).Within(1e-4f));
            Route(0, SemiModularSource.None, SemiModularDestination.None, 0f);
            Assert.That(knob.movedTo, Is.NaN);
        }

        [Test]
        public void TheLayoutPlacesEveryStoredParameterAndOtherIsEmpty()
        {
            ParamPanel panel = L.Populate(_root);
            Assert.That(panel.Other, Is.Empty);
            Assert.That(panel.Root.Query<Tab>().ToList().Select(t => t.label), Is.EqualTo(new[] { "Patch", "Envelopes", "Modulators", "Routes", "Voice and output" }));
            Assert.That(_root.Q(WavetablePanelLayout.MacroStripHostName).Query<Knob>().ToList().Count, Is.EqualTo(P.Macros));
            Assert.That(panel.Root.Query<Slider>(className: ParamControlBinder.ParameterUssClassName).ToList().Count, Is.EqualTo(P.Routes));
        }

        [Test]
        public void EveryCellOfEveryModuleHasOneControlOfItsKind()
        {
            using SemiModularBinding binding = Bind();
            foreach (string name in new[] { "B", "A2", "N1", "O3" })
            {
                int slot = Slot(name);
                binding.Choose(slot);
                SlotKind kind = P.KindOf(slot);
                for (int k = 0; k < P.ModuleCount(kind); k++)
                {
                    ModuleType module = P.ModuleAt(kind, k);
                    _synth.SetModule(slot, module);
                    var controls = ChosenSlot.Query(className: ParamControlBinder.ParameterUssClassName).ToList().Select(c => c.name).ToList();
                    var wanted = new List<string>();
                    if (module != ModuleType.Off)
                    {
                        wanted.AddRange(ModuleInfo.Of(module).cells.Select(c => name + "." + c.id));
                        wanted.AddRange(kind == SlotKind.Source ? new[] { "LevelB", "PanB", "B.Transpose", "B.MovedBy", "B.MovedByAmount" } : new[] { name + ".On", name + ".Mix", name + ".Level" });
                    }
                    Assert.That(controls, Is.EquivalentTo(wanted), name + " " + module);
                    Assert.That(ChosenSlot.Q<DropdownField>("module").value, Is.EqualTo(SemiModularPatches.ModulesOf(slot)[k]));
                    Assert.That(Diagram.ModuleShown(slot), Is.EqualTo(module == ModuleType.Off ? "Empty" : SemiModularPatches.ModulesOf(slot)[k]));
                }
            }
        }

        [Test]
        public void ChoosingAModuleBesideTheDiagramChangesTheSlotAndTheDestinations()
        {
            using SemiModularBinding binding = Bind();
            binding.Choose(Slot("A1"));
            Assert.That(ChosenSlot.Q<DropdownField>("module").value, Is.EqualTo("Off"));
            var to = _root.Q<DropdownField>("Route1Destination");
            Assert.That(to.choices, Does.Not.Contain("A1 Cutoff"));
            Assert.That(to.choices.Any(c => c.EndsWith(" -")), Is.False, "nothing that does not move is offered");

            ChosenSlot.Q<DropdownField>("module").value = "Filter";
            Assert.That(_synth.ModuleIn(Slot("A1")), Is.EqualTo(ModuleType.Filter));
            Assert.That(to.choices, Does.Contain("A1 Cutoff"));
            to.value = "A1 Cutoff";
            Assert.That(_synth.GetParameterTarget(P.Route1 + 2), Is.EqualTo((float)SemiModularDestination.A1Cell1));
            _synth.SetModule(Slot("A1"), ModuleType.Ladder);
            Assert.That(to.value, Is.EqualTo("A1 Cutoff"), "by its place in the slot");
            _synth.SetModule(Slot("A1"), ModuleType.Off);
            Assert.That(to.value, Is.EqualTo("A1 -"), "a route that leads nowhere is still shown");
        }

        [Test]
        public void AControlSetsItsParameterAndAChangeElsewhereMovesTheControl()
        {
            using SemiModularBinding binding = Bind();
            _synth.SetModule(Slot("A1"), ModuleType.Filter);
            binding.Choose(Slot("A1"));
            int cutoff = Id("A1.Cutoff");
            ParamInfo info = _synth.ParameterTable[cutoff];
            ChosenSlot.Q<Knob>("A1.Cutoff").value = info.ToNormalised(2000f);
            Assert.That(_synth.GetParameterTarget(cutoff), Is.EqualTo(2000f).Within(2f));
            _synth.SetParameter(cutoff, 500f);
            Assert.That(ChosenSlot.Q<Knob>("A1.Cutoff").value, Is.EqualTo(info.ToNormalised(500f)).Within(1e-4f));
            ChosenSlot.Q<Toggle>("A1.On").value = false;
            Assert.That(_synth.GetParameterTarget(Id("A1.On")), Is.Zero);
            Assert.That(Diagram.Q(SemiModularDiagram.BoxName(Slot("A1"))).ClassListContains(SemiModularDiagram.OffUssClassName), Is.True);

            // A macro is signed, and rests in the middle of its knob.
            Assert.That(_root.Q<Knob>("Macro3").value, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(_root.Q<Knob>("Macro3").bipolar, Is.True);
            _root.Q<Knob>("Macro3").value = 0.7f;
            Assert.That(_synth.GetParameterTarget(P.Macro1 + 2), Is.EqualTo(0.4f).Within(1e-5f));
            _synth.SetMacroName(2, "Breath");
            Assert.That(_root.Q<Knob>("Macro3").label, Is.EqualTo("Breath"));
            binding.Choose(0);
            ChosenSlot.Q<Knob>("LevelA").value = 0.5f;
            Assert.That(_synth.GetParameterTarget(P.LevelA), Is.EqualTo(0.5f).Within(1e-5f));
            // A table is chosen by its name.
            var table = ChosenSlot.Q<DropdownField>("A.Table");
            Assert.That(table.choices, Is.EqualTo(_synth.tables.tables.Select(t => t.tableName)));
        }

        [Test]
        public void TheDiagramSaysWhatMovesASlot()
        {
            using SemiModularBinding binding = Bind();
            int a1 = Slot("A1");
            _synth.SetModule(a1, ModuleType.Filter);
            _synth.SetMacroName(0, "Bloom");
            Route(0, SemiModularSource.Envelope4, SemiModularDestination.A1Cell1, 0.6f);
            Route(1, SemiModularSource.Macro1, SemiModularDestination.A1Cell1, 0.2f);
            Route(2, SemiModularSource.Modulator1, SemiModularDestination.PanA, 0.3f);
            Assert.That(Diagram.MoversShown(a1), Is.EqualTo("Envelope 4, Bloom"));
            Assert.That(Diagram.MoversShown(0), Is.EqualTo("Modulator 1"), "what moves a channel is written on its source");
            binding.Choose(a1);
            string text = _root.Q<Label>("slotRoutes").text;
            Assert.That(text, Does.Contain("Envelope 4 moves Cutoff by 60 %"));
            Assert.That(text, Does.Contain("Bloom moves Cutoff by 20 %"));
            // A note's own source cannot move what all notes share.
            _synth.SetModule(Slot("O1"), ModuleType.Reverb);
            Route(3, SemiModularSource.Velocity, SemiModularDestination.O1Mix, 0.5f);
            VisualElement row = _root.Q("Route4Destination").parent;
            Assert.That(row.ClassListContains(SemiModularBinding.IdleRouteUssClassName), Is.True);
            _synth.SetParameter(P.Route(3), (float)SemiModularSource.ModWheel);
            Assert.That(row.ClassListContains(SemiModularBinding.IdleRouteUssClassName), Is.False);
        }

        [Test]
        public void AGestureOnTheEditorGivesTheInstrumentItsShape()
        {
            using SemiModularBinding binding = Bind();
            SemiModularEnvelopeBinding page = binding.Envelopes;
            page.Show(3);
            BreakpointEditor editor = page.Editor;
            Assert.That(editor.points, Is.EqualTo(4), "the default shape");
            var shape = new PatchEnvelope(EnvelopeShape.Default());
            shape.points.Clear();
            for (int i = 0; i < 40; i++) shape.points.Add(new PatchPoint { time = i == 0 ? 0f : 0.5f, level = i % 2 });
            _synth.SetEnvelope(3, shape.ToShape());
            Assert.That(editor.points, Is.EqualTo(40));

            // The macro of a point, from the page.
            editor.Select(5);
            _root.Q<DropdownField>(L.TimeMacroName).index = 2;
            var back = new PatchEnvelope(_synth.GetEnvelope(3));
            Assert.That(back.points[5].timeMacro, Is.EqualTo(2));
            Assert.That(back.points[5].timeAmount, Is.EqualTo(0.5f), "something to hear at once");
            _root.Q<Slider>(L.TimeAmountName).value = -0.25f;
            Assert.That(new PatchEnvelope(_synth.GetEnvelope(3)).points[5].timeAmount, Is.EqualTo(-0.25f));

            // Counted in beats it sounds the same.
            _synth.SetParameter(P.Tempo, 90f);
            _root.Q<Toggle>(L.BeatsName).value = true;
            back = new PatchEnvelope(_synth.GetEnvelope(3));
            Assert.That(back.beats, Is.True);
            Assert.That(back.points[1].time, Is.EqualTo(0.75f).Within(1e-5f), "half a second at 90 beats a minute");
            Assert.That(editor.beats, Is.True);
            _root.Q<DropdownField>(L.AgainName).value = "Every 4 beats";
            Assert.That(new PatchEnvelope(_synth.GetEnvelope(3)).retriggerBeats, Is.EqualTo(4f));
            Assert.That(_synth.CurrentPatch.envelopes[3].points.Count, Is.EqualTo(40), "and the patch has it");
        }

        [Test]
        public void APatchRebuildsThePanel()
        {
            using SemiModularBinding binding = Bind();
            var patch = new SynthPatch { name = "Two", instrument = SynthPatch.SemiModularInstrument };
            patch.SetText("A", "Fm");
            patch.SetText("B", "Noise");
            patch.SetText("O2", "Plate");
            Assert.That(_synth.ApplyPatch(patch), Is.True);
            Assert.That(new[] { "A", "B", "C", "O2" }.Select(s => Diagram.ModuleShown(Slot(s))), Is.EqualTo(new[] { "FM", "Noise", "Empty", "Plate" }));
            Assert.That(ChosenSlot.Q("A.Index"), Is.Not.Null);
        }

        [Test]
        public void TheInspectorChangesAModuleAndAnEnvelopeAndUndoesThem()
        {
            var editor = (SemiModularSynthGeneratorEditor)UnityEditor.Editor.CreateEditor(_synth);
            try
            {
                VisualElement inspector = editor.CreateInspectorGUI();
                _panel.Root.Clear();
                _panel.Root.Add(inspector);
                Assert.That(editor.Pages.Other, Is.Empty);
                Undo.IncrementCurrentGroup();
                inspector.Q<DropdownField>("module").value = "Ring";
                Assert.That(_synth.ModuleIn(0), Is.EqualTo(ModuleType.Ring));
                Undo.PerformUndo();
                Assert.That(_synth.ModuleIn(0), Is.EqualTo(ModuleType.Wave), "and the sound follows");
                Undo.IncrementCurrentGroup();
                inspector.Q<Toggle>(L.BeatsName).value = true;
                Assert.That(_synth.GetEnvelope(0).beats, Is.True);
                Undo.PerformUndo();
                Assert.That(_synth.GetEnvelope(0).beats, Is.False);
            }
            finally { Object.DestroyImmediate(editor); }
        }
    }

    // Phase 8, M14
    public class DetailedBreakpointEditorTests
    {
        static BreakpointEditorModel Model(int points = 64)
        {
            var m = new BreakpointEditorModel { Width = 1020f, Height = 236f, Detailed = true };
            m.SetMaxSeconds(120f);
            m.SetCount(points);
            for (int i = 1; i < points; i++)
            {
                m.SetPoint(BreakpointField.Time, i, 1f);
                m.SetPoint(BreakpointField.Level, i, i % 2);
            }
            return m;
        }

        [Test]
        public void ItHasSixtyFourPointsAndAPlainOneEight()
        {
            Assert.That(Model().Count, Is.EqualTo(64));
            var plain = new BreakpointEditorModel();
            plain.SetCount(64);
            Assert.That(plain.Count, Is.EqualTo(8));
            BreakpointEditorModel m = Model();
            m.Detailed = false;
            Assert.That(m.Count, Is.EqualTo(8));
        }

        [Test]
        public void ItZoomsAboutThePointerAndScrolls()
        {
            BreakpointEditorModel m = Model();
            float x = m.Area.x + 0.25f * m.Area.width, at = m.TimeAt(x);
            m.ZoomAt(4f, x);
            Assert.That(m.Zoomed, Is.True);
            Assert.That(m.VisibleSpan, Is.EqualTo(m.Span / 4f).Within(1e-3f));
            Assert.That(m.TimeAt(x), Is.EqualTo(at).Within(1e-3f), "what is under the pointer stays");
            float start = m.ViewStart;
            m.ScrollBy(0.5f);
            Assert.That(m.ViewStart, Is.EqualTo(start + 0.5f * m.VisibleSpan).Within(1e-3f));
            m.ScrollBy(1000f);
            Assert.That(m.ViewStart + m.VisibleSpan, Is.EqualTo(m.Span).Within(1e-3f), "not past the end");
            m.ZoomAt(0.001f, x);
            Assert.That(m.Zoomed, Is.False);
        }

        [Test]
        public void APointDragsUnderAZoomAndTheViewStays()
        {
            BreakpointEditorModel m = Model();
            var changed = new List<BreakpointChange>();
            m.ShowPart(10f, 8f);
            Assert.That(m.PointAt(m.PointPosition(12)), Is.EqualTo(12));
            Assert.That(m.PointAt(m.PointPosition(30)), Is.EqualTo(-1), "out of sight, out of reach");
            Vector2 from = m.PointPosition(12);
            Assert.That(m.BeginDrag(1, from, changed), Is.True);
            m.Drag(1, new Vector2(m.TimeX(12.5f), from.y), changed);
            Assert.That(m.StartTime(12), Is.EqualTo(12.5f).Within(1e-3f));
            m.EndDrag(1, changed);
            Assert.That(m.ViewStart, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(m.VisibleSpan, Is.EqualTo(8f).Within(1e-3f));
            Assert.That(m.Selected, Is.EqualTo(12));
            // The empty area scrolls: a pull to the right shows what came before.
            var empty = new Vector2(m.TimeX(14.5f), m.LevelY(0.98f));
            Assert.That(m.BeginDrag(1, empty, changed), Is.True);
            Assert.That(m.Grab, Is.EqualTo(BreakpointGrab.View));
            m.Drag(1, empty + new Vector2(m.Area.width / 8f, 0f), changed);
            m.EndDrag(1, changed);
            Assert.That(m.ViewStart, Is.EqualTo(9f).Within(1e-2f));
        }

        [Test]
        public void TheGridHasRoundStepsAtEveryZoom()
        {
            BreakpointEditorModel m = Model();
            var seconds = new HashSet<string> { "1", "2", "5" };
            for (float span = 70f; span > 0.02f; span *= 0.7f)
            {
                m.ShowPart(0f, span);
                float step = m.GridStep(false), beats = m.GridStep(true);
                Assert.That(m.VisibleSpan / step, Is.InRange(3.5f, 10.01f));
                Assert.That(seconds, Does.Contain(step.ToString("E3", System.Globalization.CultureInfo.InvariantCulture).Substring(0, 5).TrimEnd('0').TrimEnd('.')), "step " + step);
                Assert.That(m.VisibleSpan / beats, Is.InRange(4.9f, 10.01f));
                Assert.That(Mathf.Log(beats, 2f), Is.EqualTo(Mathf.Round(Mathf.Log(beats, 2f))).Within(1e-3f));
            }
        }

        [Test]
        public void WhatAPointFollowsMovesWithIt()
        {
            BreakpointEditorModel m = Model(6);
            var changed = new List<BreakpointChange>();
            m.SetMacro(3, true, 5, 0.5f);
            Assert.That(m.DoubleTap(new Vector2(m.TimeX(1.5f), m.LevelY(0.95f)), changed), Is.True);
            Assert.That(m.Count, Is.EqualTo(7));
            Assert.That(m.Selected, Is.EqualTo(2), "the new point");
            Assert.That(m.MacroOf(4, true, out float amount), Is.EqualTo(5));
            Assert.That(amount, Is.EqualTo(0.5f));
            Assert.That(m.MacroOf(2, true, out _), Is.Zero);
            Assert.That(m.DoubleTap(m.PointPosition(2), changed), Is.True);
            Assert.That(m.MacroOf(3, true, out _), Is.EqualTo(5));
        }
    }
}
