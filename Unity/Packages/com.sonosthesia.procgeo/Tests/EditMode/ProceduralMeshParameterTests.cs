using System;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// <see cref="ProceduralMeshParameters"/>: its five parameters keep the names and kinds that
    /// the control slots of the same name had before Phase 7, and wrong calls throw.
    /// </summary>
    public sealed class ProceduralMeshParameterTests
    {
        [Test]
        public void ExposesStableFloatAndEventParameters()
        {
            var gameObject = new GameObject("Procedural Mesh Parameters");
            try
            {
                var parameters = gameObject.AddComponent<ProceduralMeshParameters>();
                Assert.That(parameters.Parameters.Count, Is.EqualTo(5));
                string[] names =
                {
                    "procgeo.field.pulseAmplitude", "procgeo.field.directionalStrength",
                    "procgeo.simulation.stiffness", "procgeo.simulation.damping", "procgeo.impulse.trigger"
                };
                for (int i = 0; i < names.Length; i++)
                {
                    Assert.That(parameters.IndexOf(names[i]), Is.EqualTo(i), names[i]);
                    Assert.That(parameters.Parameters[i].Kind,
                        Is.EqualTo(i < 4 ? GeometryParameterKind.Float : GeometryParameterKind.Event), names[i]);
                }
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void RejectsUnknownAndMismatchedParameters()
        {
            var gameObject = new GameObject("Procedural Mesh Parameters");
            try
            {
                var parameters = gameObject.AddComponent<ProceduralMeshParameters>();
                Assert.That(parameters.IndexOf("procgeo.unknown"), Is.EqualTo(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => parameters.SetFloat(4, 1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => parameters.SetFloat(5, 1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => parameters.RaiseEvent(0, 0f, 1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => parameters.SetVector3(0, Vector3.one));
                // Without a host, a value is ignored, not an error.
                Assert.DoesNotThrow(() => parameters.SetFloat(0, 1f));
                Assert.DoesNotThrow(() => parameters.RaiseEvent(4, 0f, 1f));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void SetValuesReachTheHostAndClearingRestoresThem()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            var gameObject = new GameObject("Procedural Mesh Parameter Host");
            try
            {
                gameObject.SetActive(false);
                var host = gameObject.AddComponent<ProceduralMeshRenderer>();
                host.SetGeneratorSettings(new IcosphereGeneratorSettings(2, 1f));
                var parameters = gameObject.AddComponent<ProceduralMeshParameters>();
                parameters.Configure(host, null);
                gameObject.SetActive(true);
                float stiffness = host.Parameters.stiffness;
                float damping = host.Parameters.damping;
                float pulse = host.FieldSettings.pulseAmplitude;

                parameters.SetFloat(parameters.IndexOf(ProceduralMeshParameters.Stiffness), stiffness + 10f);
                parameters.SetFloat(parameters.IndexOf(ProceduralMeshParameters.Damping), damping + 1f);
                parameters.SetFloat(parameters.IndexOf(ProceduralMeshParameters.PulseAmplitude), pulse + 2f);
                parameters.SetFloat(parameters.IndexOf(ProceduralMeshParameters.Stiffness), float.NaN);
                Assert.That(host.Parameters.stiffness, Is.EqualTo(stiffness + 10f).Within(1e-4f));
                Assert.That(host.Parameters.damping, Is.EqualTo(damping + 1f).Within(1e-4f));
                Assert.That(host.FieldSettings.pulseAmplitude, Is.EqualTo(pulse + 2f).Within(1e-4f));

                parameters.ClearOverrides();
                Assert.That(host.Parameters.stiffness, Is.EqualTo(stiffness).Within(1e-4f));
                Assert.That(host.Parameters.damping, Is.EqualTo(damping).Within(1e-4f));
                Assert.That(host.FieldSettings.pulseAmplitude, Is.EqualTo(pulse).Within(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }
    }
}
