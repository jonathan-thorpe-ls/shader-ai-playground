using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.Signals;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Signals.Tests
{
    /// <summary>
    /// <see cref="GeometryControlSlots"/>: a procgeo component's parameters as Control Signals
    /// slots, and what a route does with them. What a component does with a value is tested in
    /// procgeo (<c>GeometryParameterTests</c>); these tests were the routing part of the procgeo
    /// slot tests until Phase 7 M10.
    /// </summary>
    public sealed class GeometryControlSlotsTests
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

        private GameObject Owned(string name)
        {
            GameObject gameObject = new(name);
            _owned.Add(gameObject);
            return gameObject;
        }

        [Test]
        public void EveryParameterBecomesASlotOfItsKind()
        {
            GameObject owner = Owned("Slots");
            PathWaveDeformer wave = owner.AddComponent<PathWaveDeformer>();
            GeometryControlSlots slots = GeometryControlSlots.AddFor(wave);

            Assert.That(slots.Problem, Is.Null);
            Assert.That(slots.Slots.Count, Is.EqualTo(wave.Parameters.Count));
            for (int i = 0; i < wave.Parameters.Count; i++)
            {
                GeometryParameter parameter = wave.Parameters[i];
                Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString(parameter.Name),
                    out int handle, out ControlSlotInfo info), Is.True, parameter.Name);
                Assert.That(handle, Is.EqualTo(i));
                Assert.That(info.Kind, Is.EqualTo(ControlSignalKind.Continuous));
                Assert.That(info.ValueType, Is.EqualTo(parameter.Kind == GeometryParameterKind.Float
                    ? ControlValueTypes.IdOf<float>()
                    : ControlValueTypes.IdOf<Vector3>()));
            }
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString("procgeo.unknown"), out _, out _), Is.False);

            GameObject meshObject = Owned("Mesh Parameters");
            var mesh = meshObject.AddComponent<ProceduralMeshParameters>();
            GeometryControlSlots meshSlots = GeometryControlSlots.AddFor(mesh);
            Assert.That(meshSlots.TryGetControlSlot(ControlSignalId.FromString(ProceduralMeshParameters.PulseAmplitude),
                out _, out ControlSlotInfo amplitude), Is.True);
            Assert.That(amplitude.Kind, Is.EqualTo(ControlSignalKind.Continuous));
            Assert.That(amplitude.ValueType, Is.EqualTo(ControlValueTypes.IdOf<float>()));
            Assert.That(meshSlots.TryGetControlSlot(ControlSignalId.FromString(ProceduralMeshParameters.ImpulseTrigger),
                out int impulse, out ControlSlotInfo trigger), Is.True);
            Assert.That(impulse, Is.EqualTo(4));
            Assert.That(trigger.Kind, Is.EqualTo(ControlSignalKind.Event));
            Assert.That(trigger.ValueType, Is.EqualTo(ControlValueTypes.IdOf<float>()));
        }

        [Test]
        public void AnEmptyTargetIsTheOnlyOneOnItsObject()
        {
            GameObject owner = Owned("One Target");
            PathBendDeformer bend = owner.AddComponent<PathBendDeformer>();
            GeometryControlSlots slots = owner.AddComponent<GeometryControlSlots>();
            Assert.That(ReferenceEquals(slots.Target, bend), Is.True);
            Assert.That(slots.Problem, Is.Null);
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString("procgeo.pathBend.angle"), out _, out _), Is.True);
        }

        [Test]
        public void NoTargetOrSeveralIsAProblemReportedOnce()
        {
            GameObject none = Owned("No Target");
            GeometryControlSlots empty = none.AddComponent<GeometryControlSlots>();
            LogAssert.Expect(LogType.Warning, new Regex("no component with controllable parameters"));
            Assert.That(empty.Slots, Is.Empty);
            Assert.That(empty.Problem, Does.Contain("no component"));
            Assert.That(empty.TryGetControlSlot(ControlSignalId.FromString("procgeo.pathBend.angle"), out _, out _), Is.False);

            GameObject two = Owned("Two Targets");
            two.AddComponent<PathBendDeformer>();
            two.AddComponent<PathTwistDeformer>();
            GeometryControlSlots ambiguous = two.AddComponent<GeometryControlSlots>();
            LogAssert.Expect(LogType.Warning, new Regex("2 components with controllable parameters"));
            Assert.That(ambiguous.Slots, Is.Empty);
            Assert.That(ambiguous.Target, Is.Null);
            LogAssert.NoUnexpectedReceived();

            Assert.Throws<ArgumentException>(() => GeometryControlSlots.AddFor(two.transform));
        }

        [Test]
        public void WritesOfTheWrongKindThrow()
        {
            GameObject owner = Owned("Writes");
            PathTurbulenceDeformer turbulence = owner.AddComponent<PathTurbulenceDeformer>();
            GeometryControlSlots slots = GeometryControlSlots.AddFor(turbulence);
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString("procgeo.pathTurbulence.amplitude"),
                out int amplitude, out _), Is.True);
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString("procgeo.pathTurbulence.windDirection"),
                out int wind, out _), Is.True);

            slots.Write(amplitude, 0.75f);
            slots.Write(wind, Vector3.forward);
            Assert.Throws<ArgumentOutOfRangeException>(() => slots.Write(amplitude, Vector3.one));
            Assert.Throws<ArgumentOutOfRangeException>(() => slots.WriteEvent(amplitude, 0f, 1f));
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
            GameObject hostObject = Owned("Routed Tube");
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 24;
            tube.vSegments = 6;
            host.SetGeneratorSettings(new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            PathOffsetDeformer offset = hostObject.AddComponent<PathOffsetDeformer>();
            GeometryControlSlots slots = GeometryControlSlots.AddFor(offset);
            host.RefreshDeformers();

            (ControlSignalTarget target, ControlSourceBinding binding) = Rig(
                "offset", ControlValueType.Vector3, new ControlRoute("offset", slots, "procgeo.pathOffset.offset"));
            Vector3 routed = new(0.3f, 0f, -0.2f);
            binding.SetContinuous(binding.GetHandle("offset"), routed);
            target.Evaluate(new ControlFrameHeader(0, 0, ControlPlaybackDirection.Stationary, ControlDiscontinuity.Initial));
            Assert.That(target.Problems, Is.Empty);

            host.StepPathDeformation(1f / 60f);
            Vector3[] rest = host.PathData.Positions;
            Vector3[] live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i] + routed), Is.LessThan(1e-4f), $"sample {i}");

            // Disabling the adapter clears the override: the tube goes back to rest. Unity does not
            // call OnDisable in Edit Mode on this component, so the test calls it.
            typeof(GeometryControlSlots)
                .GetMethod("OnDisable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(slots, null);
            host.StepPathDeformation(1f / 60f);
            live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i]), Is.LessThan(1e-4f), $"sample {i} after disable");
        }

        [Test]
        public void RoutedWritesDoNotAllocate()
        {
            GameObject owner = Owned("Allocation");
            PathWaveDeformer wave = owner.AddComponent<PathWaveDeformer>();
            GeometryControlSlots slots = GeometryControlSlots.AddFor(wave);
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString("procgeo.pathWave.amplitude"),
                out int amplitude, out _), Is.True);
            Assert.That(slots.TryGetControlSlot(ControlSignalId.FromString("procgeo.pathWave.direction"),
                out int direction, out _), Is.True);
            IControlSlotWriter<float> floats = slots;
            IControlSlotWriter<Vector3> vectors = slots;
            floats.Write(amplitude, 0.1f);
            vectors.Write(direction, Vector3.up);

            long allocated = long.MaxValue;
            for (int attempt = 0; attempt < 3 && allocated > 0; attempt++)
            {
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                for (int i = 0; i < 1000; i++)
                {
                    floats.Write(amplitude, i * 0.001f);
                    vectors.Write(direction, new Vector3(0f, 1f, i * 0.001f));
                }
                allocated = Math.Min(allocated, recorder.CurrentValue - start);
            }
            Assert.That(allocated, Is.Zero, "bytes allocated by 2,000 routed writes");
        }

        private (ControlSignalTarget, ControlSourceBinding) Rig(string name, int type, params ControlRoute[] routes)
        {
            ControlGraphBuilder builder = new();
            int input = builder.AddInput(name, ControlSignalKind.Continuous, type, ControlCombine.Blend);
            int output = builder.AddOutput(name, ControlSignalKind.Continuous, type);
            builder.Connect(input, 0, output, 0);
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join(", ", result.Errors));
            CompiledControlGraph graph = result.CreateAsset();
            _owned.Add(graph);

            GameObject controlObject = Owned("Control Target");
            ControlSignalTarget target = controlObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(routes);
            return (target, target.Bind(new OffsetSource()));
        }
    }
}
