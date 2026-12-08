using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class DeformerControlSlotTests
    {
        private readonly List<Object> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
            {
                if (owned != null)
                    Object.DestroyImmediate(owned);
            }
            _owned.Clear();
        }

        private static IEnumerable<Type> DeformerTypes() =>
            typeof(SpatialDeformerComponent).Assembly.GetTypes()
                .Where(type => typeof(SpatialDeformerComponent).IsAssignableFrom(type) && !type.IsAbstract)
                .OrderBy(type => type.Name);

        [Test]
        public void EveryDeformerDeclaresUniqueTypedSlots()
        {
            GameObject host = new("Slot Table Host");
            _owned.Add(host);
            HashSet<string> names = new();
            int deformers = 0;
            foreach (Type type in DeformerTypes())
            {
                GameObject child = new(type.Name);
                child.transform.SetParent(host.transform);
                SpatialDeformerComponent deformer = (SpatialDeformerComponent)child.AddComponent(type);
                IReadOnlyList<ControlSlotDefinition> slots = deformer.ControlSlotDefinitions;
                Assert.That(slots.Count, Is.GreaterThan(0), $"{type.Name} exposes no control slot.");
                for (int handle = 0; handle < slots.Count; handle++)
                {
                    ControlSlotDefinition slot = slots[handle];
                    Assert.That(slot.Name, Does.StartWith("procgeo."), slot.Name);
                    Assert.That(names.Add(slot.Name), Is.True, $"Duplicate slot name {slot.Name}.");
                    Assert.That(slot.Info.Kind, Is.EqualTo(ControlSignalKind.Continuous));
                    Assert.That(deformer.TryGetControlSlot(slot.Id, out int resolved, out ControlSlotInfo info), Is.True);
                    Assert.That(resolved, Is.EqualTo(handle));
                    Assert.That(info.ValueType, Is.EqualTo(slot.Info.ValueType));

                    if (slot.Info.ValueType == ControlValueTypes.IdOf<float>())
                    {
                        deformer.Write(handle, 0.25f);
                        Assert.Throws<ArgumentOutOfRangeException>(() => deformer.Write(handle, Vector3.one));
                    }
                    else
                    {
                        Assert.That(slot.Info.ValueType, Is.EqualTo(ControlValueTypes.IdOf<Vector3>()));
                        deformer.Write(handle, Vector3.one);
                        Assert.Throws<ArgumentOutOfRangeException>(() => deformer.Write(handle, 0.25f));
                    }
                }
                Assert.Throws<ArgumentOutOfRangeException>(() => deformer.Write(slots.Count, 1f));
                Assert.That(deformer.TryGetControlSlot(
                    ControlSignalId.FromString("procgeo.unknown.slot"), out _, out _), Is.False);
                deformers++;
            }
            Assert.That(deformers, Is.EqualTo(10));
        }

        [Test]
        public void SlotWritesDoNotAllocateAfterTheFirst()
        {
            GameObject owner = new("Slot Allocation");
            _owned.Add(owner);
            PathWaveDeformer wave = owner.AddComponent<PathWaveDeformer>();
            wave.Write(0, 0.1f);
            wave.Write(4, Vector3.up);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                wave.Write(0, i * 0.001f);
                wave.Write(4, new Vector3(0f, 1f, i * 0.001f));
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }

        [Test]
        public void RoutedValueOverridesTheSerializedValueUntilCleared()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            GameObject hostObject = new("Slot Tube");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 24;
            tube.vSegments = 6;
            host.SetGeneratorSettings(
                new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            Assert.That(host.PathDeformation, Is.Not.Null);
            PathOffsetDeformer offset = hostObject.AddComponent<PathOffsetDeformer>();
            Assert.That(ReferenceEquals(offset.Target, host), Is.True);
            host.RefreshDeformers(); // Edit mode does not call OnEnable on deformer components.

            Assert.That(offset.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.pathOffset.offset"),
                out int handle, out ControlSlotInfo info), Is.True);
            Assert.That(info.ValueType, Is.EqualTo(ControlValueTypes.IdOf<Vector3>()));

            Vector3 routed = new(0f, 0.5f, 0f);
            offset.Write(handle, routed);
            offset.Write(handle, new Vector3(float.NaN, 0f, 0f));
            host.StepPathDeformation(1f / 60f);
            Vector3[] rest = host.PathData.Positions;
            Vector3[] live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i] + routed), Is.LessThan(1e-4f), $"sample {i}");
            Assert.That(offset.Offset, Is.EqualTo(Vector3.zero), "The serialized value is unchanged.");
            Assert.That(host.PathDeformationTime, Is.EqualTo(1f / 60f).Within(1e-6f));

            offset.ClearControlOverrides();
            host.StepPathDeformation(1f / 60f);
            live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i]), Is.LessThan(1e-4f), $"sample {i}");

            host.ResetPathDeformation();
            Assert.That(host.PathDeformationTime, Is.Zero);
        }

        private sealed class OffsetSource : IControlSource
        {
            private readonly ControlInputDescriptor[] _schema = { ControlInputDescriptor.Continuous<Vector3>("offset") };
            public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        }

        [Test]
        public void ControlSignalRouteDrivesAPathDeformer()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            GameObject hostObject = new("Routed Tube");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 24;
            tube.vSegments = 6;
            host.SetGeneratorSettings(
                new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            PathOffsetDeformer offset = hostObject.AddComponent<PathOffsetDeformer>();
            host.RefreshDeformers();

            ControlGraphBuilder builder = new();
            int input = builder.AddInput("offset", ControlSignalKind.Continuous, ControlValueType.Vector3, ControlCombine.Blend);
            int output = builder.AddOutput("offset", ControlSignalKind.Continuous, ControlValueType.Vector3);
            builder.Connect(input, 0, output, 0);
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join(", ", result.Errors));
            CompiledControlGraph graph = result.CreateAsset();
            _owned.Add(graph);

            GameObject controlObject = new("Control Target");
            _owned.Add(controlObject);
            ControlSignalTarget target = controlObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(new ControlRoute("offset", offset, "procgeo.pathOffset.offset"));
            ControlSourceBinding binding = target.Bind(new OffsetSource());
            Vector3 routed = new(0.3f, 0f, -0.2f);
            binding.SetContinuous(binding.GetHandle("offset"), routed);
            target.Evaluate(new ControlFrameHeader(
                0, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Initial));
            Assert.That(target.Problems, Is.Empty);

            host.StepPathDeformation(1f / 60f);
            Vector3[] rest = host.PathData.Positions;
            Vector3[] live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i] + routed), Is.LessThan(1e-4f), $"sample {i}");
        }
    }
}
