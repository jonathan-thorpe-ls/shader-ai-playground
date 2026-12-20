using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// What a component does with a parameter value (<see cref="IGeometryParameterTarget"/>).
    /// Until Phase 7 these were the control slot tests; what a control graph route does is tested
    /// by the bridge package, <c>com.sonosthesia.procgeo.signals</c>.
    /// </summary>
    public sealed class GeometryParameterTests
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

        private static IEnumerable<Type> ComponentTypes() =>
            typeof(HostBoundComponent).Assembly.GetTypes()
                .Where(type => typeof(HostBoundComponent).IsAssignableFrom(type) && !type.IsAbstract)
                .OrderBy(type => type.Name);

        [Test]
        public void EveryComponentDeclaresUniqueTypedParameters()
        {
            GameObject host = new("Parameter Table Host");
            _owned.Add(host);
            HashSet<string> names = new();
            int components = 0;
            foreach (Type type in ComponentTypes())
            {
                GameObject child = new(type.Name);
                child.transform.SetParent(host.transform);
                var component = (HostBoundComponent)child.AddComponent(type);
                IReadOnlyList<GeometryParameter> parameters = component.Parameters;
                Assert.That(parameters.Count, Is.GreaterThan(0), $"{type.Name} exposes no parameter.");
                for (int index = 0; index < parameters.Count; index++)
                {
                    GeometryParameter parameter = parameters[index];
                    Assert.That(parameter.Name, Does.StartWith("procgeo."), parameter.Name);
                    Assert.That(names.Add(parameter.Name), Is.True, $"Duplicate parameter name {parameter.Name}.");
                    Assert.That(component.IndexOf(parameter.Name), Is.EqualTo(index));
                    if (parameter.Kind != GeometryParameterKind.Event)
                        Assert.Throws<ArgumentOutOfRangeException>(() => component.RaiseEvent(index, 0f, 1f));

                    if (parameter.Kind == GeometryParameterKind.Event)
                    {
                        // The surface wave's strike (Phase 8): with no wave running it does nothing.
                        Assert.DoesNotThrow(() => component.RaiseEvent(index, 0f, 1f));
                        Assert.Throws<ArgumentOutOfRangeException>(() => component.SetFloat(index, 0.25f));
                    }
                    else if (parameter.Kind == GeometryParameterKind.Float)
                    {
                        component.SetFloat(index, 0.25f);
                        Assert.Throws<ArgumentOutOfRangeException>(() => component.SetVector3(index, Vector3.one));
                    }
                    else
                    {
                        Assert.That(parameter.Kind, Is.EqualTo(GeometryParameterKind.Vector3));
                        component.SetVector3(index, Vector3.one);
                        Assert.Throws<ArgumentOutOfRangeException>(() => component.SetFloat(index, 0.25f));
                    }
                }
                Assert.Throws<ArgumentOutOfRangeException>(() => component.SetFloat(parameters.Count, 1f));
                Assert.That(component.IndexOf("procgeo.unknown.parameter"), Is.EqualTo(-1));
                components++;
            }
            // Ten deformers, three channel effects, the clip player, the region motion deformer,
            // the attribute weight source, and the three attribute-weighted vertex deformers
            // (model importer phase 2, M9a), and the wave, noise and trail channel effects (M9b), and the shape key deformer (M13),
            // and the surface wave and its channel effect (Reactive Geometry Phase 8, M4), the contact
            // surface and the sphere set (M5).
            Assert.That(components, Is.EqualTo(27));
        }

        [Test]
        public void SettingValuesDoesNotAllocateAfterTheFirst()
        {
            GameObject owner = new("Parameter Allocation");
            _owned.Add(owner);
            PathWaveDeformer wave = owner.AddComponent<PathWaveDeformer>();
            wave.SetFloat(0, 0.1f);
            wave.SetVector3(4, Vector3.up);
            long allocated = PerformanceProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 1000; i++)
                {
                    wave.SetFloat(0, i * 0.001f);
                    wave.SetVector3(4, new Vector3(0f, 1f, i * 0.001f));
                }
            });
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void SetValueOverridesTheSerializedValueUntilCleared()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            GameObject hostObject = new("Parameter Tube");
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

            int index = offset.IndexOf("procgeo.pathOffset.offset");
            Assert.That(index, Is.Not.Negative);
            Assert.That(offset.Parameters[index].Kind, Is.EqualTo(GeometryParameterKind.Vector3));

            Assert.That(offset.TryGetOverride(index, out _), Is.False, "nothing held before a value is set");
            Vector3 set = new(0f, 0.5f, 0f);
            offset.SetVector3(index, set);
            offset.SetVector3(index, new Vector3(float.NaN, 0f, 0f));
            Assert.That(offset.TryGetOverride(index, out Vector3 held), Is.True, "the value is held");
            Assert.That(held, Is.EqualTo(set), "a value that is not finite is ignored");
            host.StepPathDeformation(1f / 60f);
            Vector3[] rest = host.PathData.Positions;
            Vector3[] live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i] + set), Is.LessThan(1e-4f), $"sample {i}");
            Assert.That(offset.Offset, Is.EqualTo(Vector3.zero), "The serialized value is unchanged.");
            Assert.That(host.PathDeformationTime, Is.EqualTo(1f / 60f).Within(1e-6f));

            offset.ClearOverrides();
            Assert.That(offset.TryGetOverride(index, out _), Is.False, "nothing held after clearing");
            host.StepPathDeformation(1f / 60f);
            live = host.CaptureLivePathPositions();
            for (int i = 0; i < rest.Length; i++)
                Assert.That(Vector3.Distance(live[i], rest[i]), Is.LessThan(1e-4f), $"sample {i}");

            host.ResetPathDeformation();
            Assert.That(host.PathDeformationTime, Is.Zero);
        }
    }
}
