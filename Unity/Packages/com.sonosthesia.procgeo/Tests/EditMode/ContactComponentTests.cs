using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Contact for authors (Phase 8 M5 to M8): <see cref="ContactSurface"/>, <see cref="ContactSphereSet"/>
    /// and <see cref="ContactProbe"/> on a host, as a scene has them.
    /// </summary>
    public sealed class ContactComponentTests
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

        private ProceduralMeshRenderer Host(string name, bool wave = true, int frequency = 16)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = true;
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3) });
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(frequency, 1f));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            if (wave)
                hostObject.AddComponent<SurfaceWave>();
            return host;
        }

        private static ContactSphereSet Set(ProceduralMeshRenderer host, int count, uint seed = 3)
        {
            GameObject child = new("Spheres");
            child.transform.SetParent(host.transform, false);
            ContactSphereSet set = child.AddComponent<ContactSphereSet>();
            set.Count = count;
            set.Seed = seed;
            return set;
        }

        [Test]
        public void ParametersAreTheOnesThePlanNames()
        {
            GameObject owner = new("Parameters");
            _owned.Add(owner);
            Assert.That(owner.AddComponent<ContactSurface>().Parameters.Select(p => $"{p.Name}:{p.Kind}"), Is.EqualTo(new[]
            {
                "procgeo.contactSurface.strikeGain:Float", "procgeo.contactSurface.glowGain:Float",
                "procgeo.contactSurface.restitution:Float", "procgeo.contactSurface.tint:Vector3"
            }));
            ContactSphereSet set = owner.AddComponent<ContactSphereSet>();
            Assert.That(set.Parameters.Select(p => p.Name), Is.EqualTo(new[]
            {
                "procgeo.contactSpheres.attraction", "procgeo.contactSpheres.turbulence", "procgeo.contactSpheres.drag"
            }));
            set.SetFloat(0, 7f);
            set.SetFloat(2, 0.25f);
            ContactStage.SphereSet data = set.SetData(owner.transform);
            Assert.That(data.Attraction, Is.EqualTo(7f));
            Assert.That(data.Drag, Is.EqualTo(0.25f));
            Assert.That(data.Turbulence, Is.EqualTo(set.Turbulence));
        }

        [Test]
        public void ASurfaceWithASetRunsAndDrawsItsSpheres()
        {
            ProceduralMeshRenderer host = Host("Contact Host");
            ContactSphereSet set = Set(host, 12);
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            Assert.That(surface.Problem, Is.Null);
            Assert.That(surface.Stage, Is.Not.Null);
            Assert.That(surface.Stage.Wave, Is.SameAs(SurfaceWave.Find(host).Stage), "contact strikes the host's wave");
            Assert.That(host.Simulation.Stages.Select(s => s.Order), Is.EqualTo(new[] { 0, 10 }), "contact, then the wave");
            Assert.That(surface.Stage.SphereCount, Is.EqualTo(12));
            Assert.That(surface.Sets, Does.Contain(set));
            Assert.That(surface.SphereRenderer, Is.Not.Null);
            Assert.That(surface.SphereRenderer.sharedMaterials.Length, Is.EqualTo(1));
            Assert.That(surface.SphereRenderer.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0), Is.EqualTo((uint)(12 * 540)));

            set.Count = 20;
            Assert.That(surface.Stage.SphereCount, Is.EqualTo(20), "a change of the set lays the spheres out again");

            for (int i = 0; i < 240; i++)
                host.SingleStepSimulation();
            ContactStatus status = surface.Stage.ReadStatus();
            Assert.That(status.Steps, Is.EqualTo(240u));
            Assert.That(status.Strikes, Is.GreaterThan(0u), "the swarm reaches the surface and strikes it");
            Assert.That(status.Invalid, Is.Zero);
            Vector4[] wave = ContactTestGeometry.Read<Vector4>(SurfaceWave.Find(host).Stage.Values);
            Assert.That(wave.Any(v => v.x != 0f), Is.True, "the wave is struck");
            Assert.That(wave.Any(v => v.y > 0f), Is.True, "and glows");
        }

        [Test]
        public void TheSameSeedGivesTheSameSpheres()
        {
            ProceduralMeshRenderer first = Host("Seed A");
            ProceduralMeshRenderer second = Host("Seed B");
            Set(first, 8, 42);
            Set(second, 8, 42);
            ContactSurface a = first.gameObject.AddComponent<ContactSurface>();
            ContactSurface b = second.gameObject.AddComponent<ContactSurface>();
            for (int i = 0; i < 8; i++)
                Assert.That(b.Stage.GetSphere(i), Is.EqualTo(a.Stage.GetSphere(i)), $"sphere {i}");
            Assert.That(a.Stage.GetSphere(0).Start.magnitude, Is.EqualTo(1.6f).Within(1e-4f), "on the shell");
        }

        [Test]
        public void ProblemsAreReportedAndContactDoesNothing()
        {
            ProceduralMeshRenderer noWave = Host("No Wave", wave: false);
            ContactSurface surface = noWave.gameObject.AddComponent<ContactSurface>();
            Assert.That(surface.Stage, Is.Null);
            Assert.That(surface.Problem, Does.Contain("Surface Wave"));
            noWave.gameObject.AddComponent<SurfaceWave>();
            Assert.That(surface.Stage, Is.Not.Null, "adding the wave starts contact");
            Assert.That(surface.Problem, Is.Null);

            ProceduralMeshRenderer stretched = Host("Stretched");
            stretched.transform.localScale = new Vector3(1f, 2f, 1f);
            stretched.Generate();
            ContactSurface stretchedSurface = stretched.gameObject.AddComponent<ContactSurface>();
            Assert.That(stretchedSurface.Stage, Is.Null);
            Assert.That(stretchedSurface.Problem, Does.Contain("not uniform"));

            ProceduralMeshRenderer full = Host("Full");
            Set(full, 40);
            Set(full, 40, 5);
            ContactSurface fullSurface = full.gameObject.AddComponent<ContactSurface>();
            fullSurface.Capacity = 64;
            Assert.That(fullSurface.Stage.SphereCount, Is.EqualTo(64));
            Assert.That(fullSurface.Problem, Does.Contain("16 spheres do not fit"));
        }

        [Test]
        public void AProbeFollowsItsTransformAndStrikesOncePerTouch()
        {
            ProceduralMeshRenderer host = Host("Probe Host");
            host.transform.position = new Vector3(3f, 0f, 0f);
            host.transform.localScale = Vector3.one * 2f;
            host.Generate();
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            GameObject probeObject = new("Probe");
            _owned.Add(probeObject);
            probeObject.transform.position = new Vector3(3f, 3f, 0f);
            ContactProbe probe = probeObject.AddComponent<ContactProbe>();
            probe.Radius = 0.05f;
            probe.Surface = surface;
            Assert.That(surface.Stage.SphereCount, Is.EqualTo(1));
            host.SingleStepSimulation();
            Assert.That(surface.Stage.ReadStates()[0].Position, Is.EqualTo(new Vector3(0f, 1.5f, 0f)), "in the host's object space");

            probeObject.transform.position = new Vector3(3f, 2.02f, 0f);
            host.SingleStepSimulation();
            Assert.That(surface.Stage.ReadStatus().Strikes, Is.EqualTo(1u));
            for (int i = 0; i < 10; i++)
                host.SingleStepSimulation();
            Assert.That(surface.Stage.ReadStatus().Strikes, Is.EqualTo(1u), "held, it strikes once");
            // The second touch is on the side, where the first strike's dip has not arrived.
            probeObject.transform.position = new Vector3(3f, 3f, 0f);
            host.SingleStepSimulation();
            probeObject.transform.position = new Vector3(6f, 0f, 0f);
            host.SingleStepSimulation();
            Assert.That(surface.Stage.ReadStatus().Strikes, Is.EqualTo(1u), "clear of the surface");
            probeObject.transform.position = new Vector3(5.02f, 0f, 0f);
            host.SingleStepSimulation();
            Assert.That(surface.Stage.ReadStatus().Strikes, Is.EqualTo(2u), "after leaving, it strikes again");

            probe.enabled = false;
            Assert.That(surface.Stage.SphereCount, Is.Zero);
        }

        [Test]
        public void SteppingWithContactDoesNotAllocateAndReleasesEverything()
        {
            int buffers = GpuBufferRegistry.Count;
            ProceduralMeshRenderer host = Host("Steady Contact");
            Set(host, 16);
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            GameObject probeObject = new("Probe");
            probeObject.transform.SetParent(host.transform, false);
            ContactProbe probe = probeObject.AddComponent<ContactProbe>();
            probe.Surface = surface;
            SurfaceWaveChannelEffect effect = host.gameObject.AddComponent<SurfaceWaveChannelEffect>();
            effect.Channel = "Glow";
            host.RefreshDeformers();
            for (int i = 0; i < 8; i++)
            {
                probeObject.transform.localPosition = new Vector3(0f, 1.2f - i * 0.02f, 0f);
                host.SingleStepSimulation();
                host.StepChannels(1f / 60f);
            }
            int frame = 0;
            long allocated = PerformanceProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 16; i++)
                {
                    probeObject.transform.localPosition = new Vector3(0.01f * (frame++ % 7), 1.1f, 0f);
                    host.SingleStepSimulation();
                    host.StepChannels(1f / 60f);
                }
            });
            Assert.That(allocated, Is.Zero, "bytes allocated by 16 frames of contact, the wave and the channel");
            GameObject drawer = surface.SphereRenderer.gameObject;
            Object.DestroyImmediate(surface);
            Assert.That(drawer == null, Is.True, "the sphere renderer goes with the surface");
            Object.DestroyImmediate(host.gameObject);
            Object.DestroyImmediate(probeObject);
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffers));
        }
    }
}
