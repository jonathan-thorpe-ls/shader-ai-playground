using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The surface wave for authors (Phase 8 M4): the <see cref="SurfaceWave"/> component on a host,
    /// its parameters, the problems it reports, and the <see cref="SurfaceWaveChannelEffect"/> that
    /// carries its glow to a channel.
    /// </summary>
    public sealed class SurfaceWaveComponentTests
    {
        private readonly List<Object> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
                if (owned != null)
                    Object.DestroyImmediate(owned);
            _owned.Clear();
        }

        private ProceduralMeshRenderer Host(string name, bool simulation = true, int width = 3)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = simulation;
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color, 0, width) });
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(8, 1f));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            return host;
        }

        [Test]
        public void ParametersAreTheOnesThePlanNames()
        {
            GameObject owner = new("Parameters");
            _owned.Add(owner);
            SurfaceWave wave = owner.AddComponent<SurfaceWave>();
            Assert.That(wave.Parameters.Select(p => $"{p.Name}:{p.Kind}"), Is.EqualTo(new[]
            {
                "procgeo.surfaceWave.speed:Float",
                "procgeo.surfaceWave.damping:Float",
                "procgeo.surfaceWave.force:Float",
                "procgeo.surfaceWave.glowSpeed:Float",
                "procgeo.surfaceWave.glowFade:Float",
                "procgeo.surfaceWave.strike:Event"
            }));

            wave.SetFloat(0, 0.7f);
            wave.SetFloat(1, 2f);
            wave.SetFloat(2, 15f);
            wave.SetFloat(3, 0.3f);
            wave.SetFloat(4, 9f);
            SurfaceWaveSettings current = wave.CurrentSettings;
            Assert.That(current.deformation.speed, Is.EqualTo(0.7f));
            Assert.That(current.deformation.damping, Is.EqualTo(2f));
            Assert.That(current.forceGain, Is.EqualTo(15f));
            Assert.That(current.glow.speed, Is.EqualTo(0.3f));
            Assert.That(current.glow.damping, Is.EqualTo(9f));
            Assert.That(wave.Settings.deformation.speed, Is.EqualTo(SurfaceWaveSettings.Default.deformation.speed),
                "the serialized value is unchanged");
            wave.ClearOverrides();
            Assert.That(wave.CurrentSettings.deformation.speed, Is.EqualTo(SurfaceWaveSettings.Default.deformation.speed));

            Assert.Throws<System.ArgumentOutOfRangeException>(() => wave.SetFloat(5, 1f), "the strike is an event");
            Assert.DoesNotThrow(() => wave.RaiseEvent(5, 0f, 1f), "a strike with no wave running does nothing");
        }

        [Test]
        public void TheWaveFollowsTheHostsSimulation()
        {
            int buffers = GpuBufferRegistry.Count;
            ProceduralMeshRenderer host = Host("Wave Host");
            int withHost = GpuBufferRegistry.Count;
            SurfaceWave wave = host.gameObject.AddComponent<SurfaceWave>();
            Assert.That(wave.Stage, Is.Not.Null);
            Assert.That(host.Simulation.Stages, Does.Contain(wave.Stage));
            Assert.That(wave.Problem, Is.Null);
            Assert.That(wave.StableSpeed, Is.GreaterThan(SurfaceWaveSettings.Default.deformation.speed));

            SurfaceWaveStage first = wave.Stage;
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(4, 1f));
            Assert.That(wave.Stage, Is.Not.Null.And.Not.SameAs(first), "a new geometry has a new wave");
            Assert.That(wave.Stage.VertexCount, Is.EqualTo(host.VertexCount));

            wave.enabled = false;
            Assert.That(wave.Stage, Is.Null);
            Assert.That(host.Simulation.Stages, Is.Empty);
            wave.enabled = true;
            Assert.That(wave.Stage, Is.Not.Null);

            host.SimulationEnabled = false;
            Assert.That(wave.Stage, Is.Null);
            wave.RefreshProblem();
            Assert.That(wave.Problem, Does.Contain("no simulation"));
            host.SimulationEnabled = true;
            Assert.That(wave.Stage, Is.Not.Null);

            Object.DestroyImmediate(wave);
            Assert.That(host.Simulation.Stages, Is.Empty);
            Object.DestroyImmediate(host.gameObject);
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffers), $"with the host alone: {withHost - buffers}");
        }

        [Test]
        public void ASecondWaveOnOneHostIsAProblemAndDoesNotRun()
        {
            ProceduralMeshRenderer host = Host("Two Waves");
            SurfaceWave first = host.gameObject.AddComponent<SurfaceWave>();
            GameObject child = new("Second");
            child.transform.SetParent(host.transform, false);
            SurfaceWave second = child.AddComponent<SurfaceWave>();
            Assert.That(first.Stage, Is.Not.Null);
            Assert.That(second.Stage, Is.Null);
            Assert.That(second.Problem, Does.Contain("already has a Surface Wave"));
            Assert.That(host.Simulation.Stages.Count, Is.EqualTo(1));
        }

        [Test]
        public void ASpeedAboveTheStableOneIsReportedWithTheRemedy()
        {
            ProceduralMeshRenderer host = Host("Fast Wave");
            SurfaceWave wave = host.gameObject.AddComponent<SurfaceWave>();
            SurfaceWaveSettings settings = wave.Settings;
            settings.deformation.speed = wave.StableSpeed * 1.5f;
            wave.Settings = settings;
            wave.RefreshProblem();
            Assert.That(wave.Problem, Does.Contain("above the stable").And.Contain("Sub Steps"));
            settings.subSteps = SurfaceWaveSettings.MaximumSubSteps;
            wave.Settings = settings;
            wave.RefreshProblem();
            Assert.That(wave.Problem, Is.Null, "four sub-steps carry it");
        }

        [Test]
        public void TheChannelCarriesTheGlowLayer()
        {
            ProceduralMeshRenderer host = Host("Glow Host");
            SurfaceWave wave = host.gameObject.AddComponent<SurfaceWave>();
            wave.StrikeVertex = 7;
            wave.StrikeColour = new Color(1f, 0.25f, 0f);
            SurfaceWaveChannelEffect effect = host.gameObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = "Glow";
            effect.Blend = ChannelBlend.Replace;
            effect.Value = new Vector4(4f, 4f, 4f, 1f);
            effect.SetFloat(0, 0.5f);
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems, Is.Empty);
            Assert.That(effect.WaveProblem(host), Is.Null);

            wave.RaiseEvent(5, 0f, -0.5f);
            for (int i = 0; i < 12; i++)
                host.SingleStepSimulation();
            host.StepChannels(1f / 60f);

            Vector4[] values = ContactTestGeometry.Read<Vector4>(wave.Stage.Values);
            float[] channel = ContactTestGeometry.Read<Vector4>(host.Resource.DynamicChannels)
                .SelectMany(v => new[] { v.x, v.y, v.z, v.w }).ToArray();
            int stride = channel.Length / host.VertexCount;
            for (int i = 0; i < host.VertexCount; i++)
            {
                Vector3 expected = 2f * new Vector3(Mathf.Max(0f, values[i].y), Mathf.Max(0f, values[i].z), Mathf.Max(0f, values[i].w));
                Vector3 written = new(channel[i * stride], channel[i * stride + 1], channel[i * stride + 2]);
                Assert.That((written - expected).magnitude, Is.LessThan(1e-6f), $"vertex {i}");
            }
            Assert.That(channel[7 * stride], Is.GreaterThan(0f), "the struck vertex glows red");
            Assert.That(channel[7 * stride + 1], Is.GreaterThan(0f).And.LessThan(channel[7 * stride]), "a little green");
            Assert.That(Enumerable.Range(0, host.VertexCount).All(i => channel[i * stride + 2] == 0f), Is.True, "no blue");
            Assert.That(values[7].x, Is.LessThan(0f), "the deformation layer is struck inward");

            effect.Mode = SurfaceWaveChannelMode.Deformation;
            Assert.That(effect.WaveProblem(host), Does.Contain("1 wide"));
        }

        [Test]
        public void TheEffectReportsAMissingWaveAndAChannelOfTheWrongWidth()
        {
            ProceduralMeshRenderer host = Host("Narrow Host", width: 1);
            SurfaceWaveChannelEffect effect = host.gameObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = "Glow";
            Assert.That(effect.WaveProblem(host), Does.Contain("3 wide"));
            effect.Mode = SurfaceWaveChannelMode.Deformation;
            Assert.That(effect.WaveProblem(host), Does.Contain("no Surface Wave"));
            Assert.DoesNotThrow(() => host.StepChannels(1f / 60f), "with no wave it writes nothing");
            host.gameObject.AddComponent<SurfaceWave>();
            Assert.That(effect.WaveProblem(host), Is.Null);
        }

        [Test]
        public void SubStepsAreDispatchesAndSteppingDoesNotAllocate()
        {
            ProceduralMeshRenderer host = Host("Steady Host");
            SurfaceWave wave = host.gameObject.AddComponent<SurfaceWave>();
            SurfaceWaveSettings settings = wave.Settings;
            settings.subSteps = 3;
            wave.Settings = settings;
            SurfaceWaveChannelEffect effect = host.gameObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = "Glow";
            host.RefreshDeformers();

            long before = wave.Stage.DispatchCount;
            for (int i = 0; i < 10; i++)
                host.SingleStepSimulation();
            Assert.That(wave.Stage.DispatchCount - before, Is.EqualTo(30), "three dispatches a step");

            for (int i = 0; i < 4; i++)
            {
                wave.Strike(-0.1f);
                host.SingleStepSimulation();
                host.StepChannels(1f / 60f);
            }
            long allocated = PerformanceProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 16; i++)
                {
                    wave.Strike(-0.1f);
                    wave.SetFloat(0, 0.5f + i * 0.01f);
                    host.SingleStepSimulation();
                    host.StepChannels(1f / 60f);
                }
            });
            Assert.That(allocated, Is.Zero, "bytes allocated by 16 frames of strikes, steps and the channel");
            Assert.That(wave.Stage.ReadStatus().InvalidValueCount, Is.Zero);
        }
    }
}
