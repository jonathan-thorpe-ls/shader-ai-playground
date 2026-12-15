using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>Phase 10 route groups (plan §7, §11): resolution, problems, allocation and the Inspector.</summary>
    public sealed class ControlRouteGroupTests
    {
        private sealed class TestSource : IControlSource
        {
            private readonly ControlInputDescriptor[] _schema;
            public TestSource(params ControlInputDescriptor[] schema) => _schema = schema;
            public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        }

        private sealed class FloatSlot : MonoBehaviour, IControlSlotTarget, IControlSlotWriter<float>
        {
            public float Value = float.NaN;
            public int Writes;

            public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info)
            {
                handle = 0;
                info = ControlSlotInfo.Continuous<float>();
                return id == ControlSignalId.FromString("value");
            }

            public void Write(int handle, in float value)
            {
                Value = value;
                Writes++;
            }
        }

        private ControlTestGraphs _graphs;
        private ControlSignalTarget _target;
        private ControlSourceBinding _binding;
        private int _lanes;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        // ---- Helpers ------------------------------------------------------------

        /// <summary>A target whose graph publishes bar.0 .. bar.N−1 = x.k, plus one output named other.</summary>
        private ControlSignalTarget Target(int lanes)
        {
            _lanes = lanes;
            var builder = new ControlGraphBuilder();
            string[] names = Enumerable.Range(0, lanes).Select(k => $"x.{k}").ToArray();
            int input = builder.AddInputLanes(names, null, ControlSignalKind.Continuous, ControlValueType.Float);
            int output = builder.AddOutput("bar.{i}", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, output, 0);
            int single = builder.AddInput("y", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(single, 0, builder.AddOutput("other", ControlSignalKind.Continuous, ControlValueType.Float), 0);

            GameObject gameObject = _graphs.GameObject("Target");
            _target = gameObject.AddComponent<ControlSignalTarget>();
            _target.SetGraph(_graphs.Build(builder));
            _binding = _target.Bind(new TestSource(names.Select(name => ControlInputDescriptor.Continuous<float>(name)).ToArray()));
            return _target;
        }

        /// <summary>Lane k of x is k + 1.</summary>
        private void Evaluate()
        {
            _binding.BeginFrame();
            for (int k = 0; k < _lanes; k++)
                _binding.SetContinuous(_binding.GetHandle($"x.{k}"), k + 1f);
            _target.Evaluate(ControlTestGraphs.Initial());
        }

        private Transform Parent(string name, int slots, int withoutSlot = -1)
        {
            GameObject parent = _graphs.GameObject(name);
            for (int index = 0; index < slots + (withoutSlot >= 0 ? 1 : 0); index++)
            {
                var child = new GameObject($"{name} {index}");
                child.transform.SetParent(parent.transform);
                if (index != withoutSlot)
                    child.AddComponent<FloatSlot>();
            }
            return parent.transform;
        }

        private static float[] Values(Transform parent) =>
            parent.GetComponentsInChildren<FloatSlot>().Select(slot => slot.Value).ToArray();

        private static string Problems(ControlSignalTarget target) => string.Join("\n", target.Problems);

        // ---- Resolution ------------------------------------------------------------

        [Test]
        public void Children_GetTheOutputsInSiblingOrder()
        {
            ControlSignalTarget target = Target(4);
            Transform bars = Parent("Bars", 4, withoutSlot: 2);
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", bars, "value"));
            Evaluate();
            Assert.That(target.Problems, Is.Empty, Problems(target));
            Assert.That(target.ResolvedRouteCount, Is.EqualTo(4));
            Assert.That(target.ResolvedGroupRouteCount, Is.EqualTo(4));
            Assert.That(Values(bars), Is.EqualTo(new[] { 1f, 2f, 3f, 4f }), "a child without the slot is skipped");
            Assert.That(target.RouteGroupSummaries, Is.EqualTo(new[] { "4 of 4 routes, bar.0 … bar.3" }));
        }

        [Test]
        public void List_GetsTheOutputsInListOrder()
        {
            ControlSignalTarget target = Target(3);
            Transform bars = Parent("Bars", 3);
            FloatSlot[] slots = bars.GetComponentsInChildren<FloatSlot>();
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", new Object[] { slots[2], slots[1].gameObject, slots[0] }, "value"));
            Evaluate();
            Assert.That(target.Problems, Is.Empty, Problems(target));
            Assert.That(Values(bars), Is.EqualTo(new[] { 3f, 2f, 1f }));
        }

        [Test]
        public void Lanes_NameTheOutputs()
        {
            ControlSignalTarget target = Target(4);
            Transform bars = Parent("Bars", 2);
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", bars, "value", lanes: "3, 1"));
            Evaluate();
            Assert.That(target.Problems, Is.Empty, Problems(target));
            Assert.That(Values(bars), Is.EqualTo(new[] { 4f, 2f }));
        }

        [Test]
        public void SiblingOrder_IsReadAtRebuild()
        {
            ControlSignalTarget target = Target(3);
            Transform bars = Parent("Bars", 3);
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", bars, "value"));
            Transform first = bars.GetChild(0);
            first.SetAsLastSibling();
            target.Rebuild();
            Evaluate();
            Assert.That(first.GetComponent<FloatSlot>().Value, Is.EqualTo(3f), "the moved child now gets the last output");
        }

        [Test]
        public void CountMismatch_IsReported_AndThePairsThatExistAreMade()
        {
            ControlSignalTarget target = Target(4);
            Transform bars = Parent("Bars", 3);
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", bars, "value"));
            Evaluate();
            Assert.That(target.Problems, Is.EqualTo(new[] { "Route group 'bar.{i}': 4 outputs and 3 objects under 'Bars'." }));
            Assert.That(Values(bars), Is.EqualTo(new[] { 1f, 2f, 3f }));
            Assert.That(target.RouteGroupSummaries[0], Does.StartWith("3 of 4 routes"));
        }

        [Test]
        public void NoOutputFits_IsReported()
        {
            ControlSignalTarget target = Target(2);
            target.SetRouteGroups(new ControlRouteGroup("nothing.{i}", Parent("Bars", 2), "value"));
            Assert.That(target.Problems, Is.EqualTo(new[] { "Route group 'nothing.{i}': the graph has no output that fits." }));
            Assert.That(target.ResolvedRouteCount, Is.Zero);
        }

        [Test]
        public void NameWithoutPlaceholder_OrBadLanes_IsReported()
        {
            ControlSignalTarget target = Target(2);
            target.SetRouteGroups(
                new ControlRouteGroup("bar", Parent("A", 2), "value"),
                new ControlRouteGroup("bar.{i}", Parent("B", 2), "value", lanes: "0..x"),
                new ControlRouteGroup("bar.{i}", Parent("C", 2), "value"));
            Assert.That(target.Problems.Count, Is.EqualTo(2), Problems(target));
            Assert.That(target.Problems[0], Does.Contain("needs {i}"));
            Assert.That(target.Problems[1], Does.Contain("Lanes '0..x'"));
            Assert.That(target.ResolvedRouteCount, Is.EqualTo(2), "a bad group does not stop the others");
        }

        [Test]
        public void BadPairs_AreReportedAsRoutesAre_AtMostThree()
        {
            ControlSignalTarget target = Target(8);
            Transform bars = Parent("Bars", 2);
            var objects = new Object[8];
            objects[0] = bars.GetChild(0).gameObject;
            objects[1] = bars.GetChild(1).gameObject;
            for (int index = 2; index < 8; index++)
                objects[index] = _graphs.GameObject($"Plain {index}");
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", objects, "value"));
            Evaluate();
            Assert.That(target.ResolvedRouteCount, Is.EqualTo(2), "the good pairs are made");
            Assert.That(target.Problems, Is.EqualTo(new[]
            {
                "Route group 'bar.{i}': Route 'bar.2': slot 'value' is unavailable on Plain 2.",
                "Route group 'bar.{i}': Route 'bar.3': slot 'value' is unavailable on Plain 3.",
                "Route group 'bar.{i}': Route 'bar.4': slot 'value' is unavailable on Plain 4.",
                "Route group 'bar.{i}': and 3 more."
            }));
            Assert.That(Values(bars), Is.EqualTo(new[] { 1f, 2f }));
        }

        [Test]
        public void DisabledGroup_MakesNoRoutes()
        {
            ControlSignalTarget target = Target(2);
            var group = new ControlRouteGroup("bar.{i}", Parent("Bars", 2), "value") { Enabled = false };
            target.SetRouteGroups(group);
            Assert.That(target.ResolvedRouteCount, Is.Zero);
            Assert.That(target.Problems, Is.Empty);
            Assert.That(target.RouteGroupSummaries, Is.EqualTo(new[] { "disabled" }));
        }

        [Test]
        public void GroupAndRoute_ToTheSameSlot_BothResolve()
        {
            ControlSignalTarget target = Target(2);
            Transform bars = Parent("Bars", 2);
            FloatSlot first = bars.GetChild(0).GetComponent<FloatSlot>();
            target.SetRoutes(new ControlRoute("other", first, "value"));
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", bars, "value"));
            Evaluate();
            Assert.That(target.Problems, Is.Empty, Problems(target));
            Assert.That(target.ResolvedRouteCount, Is.EqualTo(3));
            Assert.That(target.ResolvedGroupRouteCount, Is.EqualTo(2));
            Assert.That(first.Writes, Is.EqualTo(2), "routes then groups, in that order");
            Assert.That(first.Value, Is.EqualTo(1f), "the group writes after the route");
        }

        [Test]
        public void SteadyStateEvaluation_WithLanesAndARouteGroup_DoesNotAllocate()
        {
            ControlSignalTarget target = Target(16);
            Transform bars = Parent("Bars", 16);
            target.SetRouteGroups(new ControlRouteGroup("bar.{i}", bars, "value"));
            Assert.That(target.Problems, Is.Empty, Problems(target));
            var handles = new ControlInputHandle[16];
            for (int k = 0; k < 16; k++)
                handles[k] = _binding.GetHandle($"x.{k}");

            void Frame(int frame)
            {
                _binding.BeginFrame();
                for (int k = 0; k < 16; k++)
                    _binding.SetContinuous(handles[k], (float)(frame + k));
                target.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame / 60.0, 1 / 60.0));
            }

            for (int frame = 0; frame < 10; frame++)
                Frame(frame);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 10; frame < 310; frame++)
                Frame(frame);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(bars.GetChild(15).GetComponent<FloatSlot>().Writes, Is.EqualTo(310));
        }

        // ---- Inspector -----------------------------------------------------------------

        [Test]
        public void Inspector_ShowsGroupRows_TheResolvedLine_AndTheRebuildButton()
        {
            ControlSignalTarget target = Target(4);
            Transform bars = Parent("Bars", 4);
            target.SetRouteGroups(
                new ControlRouteGroup("bar.{i}", bars, "value"),
                new ControlRouteGroup("bar.{i}", new Object[] { bars.GetChild(0).gameObject }, "value"));

            var editor = (ControlSignalTargetEditor)UnityEditor.Editor.CreateEditor(target);
            try
            {
                VisualElement root = editor.CreateInspectorGUI();
                var rebuild = root.Q<Button>(ControlSignalTargetEditor.RebuildButtonName);
                Assert.That(rebuild, Is.Not.Null);
                Assert.That(rebuild.text, Is.EqualTo("Rebuild and Reset"));
                Assert.That(rebuild.tooltip, Does.Contain("Reordering children"));

                var drawer = new ControlRouteGroupDrawer();
                SerializedProperty children = editor.serializedObject.FindProperty("routeGroups.Array.data[0]");
                SerializedProperty list = editor.serializedObject.FindProperty("routeGroups.Array.data[1]");
                Assert.That(children, Is.Not.Null, "routeGroups is serialized");
                VisualElement first = drawer.CreatePropertyGUI(children);
                VisualElement second = drawer.CreatePropertyGUI(list);

                Assert.That(first.Q<Label>(ControlRouteGroupDrawer.ResolvedName).text,
                    Is.EqualTo("Resolved: 4 of 4 routes, bar.0 … bar.3"));
                Assert.That(second.Q<Label>(ControlRouteGroupDrawer.ResolvedName).text, Does.StartWith("Resolved: 1 of 4 routes"));
                Assert.That(first.Q(ControlRouteGroupDrawer.ParentName).style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(first.Q(ControlRouteGroupDrawer.ListName).style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(second.Q(ControlRouteGroupDrawer.ParentName).style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(second.Q(ControlRouteGroupDrawer.ListName).style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(((Foldout)first).text, Is.EqualTo("bar.{i}"));
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        [Test]
        public void TargetWithoutGroups_HasAnEmptyGroupList()
        {
            ControlSignalTarget target = Target(1);
            Assert.That(target.RouteGroups, Is.Empty);
            Assert.That(new SerializedObject(target).FindProperty("routeGroups").arraySize, Is.Zero);
        }
    }
}
