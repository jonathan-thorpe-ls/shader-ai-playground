using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Touches for authors (Reactive Geometry Phase 9 M8, plan §5.5): listeners on a
    /// <see cref="ContactSurface"/>, the groups and owners a touch names, world space, the counters,
    /// listeners kept when the host generates again, and no allocation while touches are read.
    /// </summary>
    public sealed class ContactSurfaceTouchTests
    {
        private readonly List<Object> _owned = new();

        /// <summary>Counts what it is told, without allocating.</summary>
        private sealed class Counter : IContactTouchListener
        {
            public int Began, Changed, Ended, Resets;
            public ContactTouch LastBegan;

            public void TouchBegan(in ContactTouch touch)
            {
                Began++;
                LastBegan = touch;
            }

            public void TouchChanged(in ContactTouch touch) => Changed++;

            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason)
            {
                Ended++;
                if (reason == ContactTouchEnd.Reset) Resets++;
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
                if (owned != null)
                    Object.DestroyImmediate(owned);
            _owned.Clear();
        }

        private ProceduralMeshRenderer Host(string name)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = true;
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(16, 1f));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            hostObject.AddComponent<SurfaceWave>();
            return host;
        }

        private ContactProbe Probe(ContactSurface surface, Transform parent)
        {
            GameObject probeObject = new("Probe");
            _owned.Add(probeObject);
            probeObject.transform.SetParent(parent, false);
            probeObject.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            ContactProbe probe = probeObject.AddComponent<ContactProbe>();
            probe.Surface = surface;
            return probe;
        }

        private static void Step(ProceduralMeshRenderer host, Transform probe, float height, int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                probe.localPosition = new Vector3(0f, height, 0f);
                host.SingleStepSimulation();
                AsyncGPUReadback.WaitAllRequests();
            }
        }

        /// <summary>
        /// A listener on the surface hears a probe's touch; the touch names the probe as its owner,
        /// and a set's spheres name the set; in world space its point and speeds follow the host's
        /// transform.
        /// </summary>
        [Test]
        public void AListenerHearsTouchesWithTheirOwnersAndInWorldSpace()
        {
            ProceduralMeshRenderer host = Host("Touch Host");
            host.transform.SetPositionAndRotation(new Vector3(2f, 0.5f, -1f), Quaternion.Euler(0f, 30f, 0f));
            host.transform.localScale = Vector3.one * 2f;
            GameObject setObject = new("Spheres");
            setObject.transform.SetParent(host.transform, false);
            ContactSphereSet set = setObject.AddComponent<ContactSphereSet>();
            set.Count = 4;
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            ContactProbe probe = Probe(surface, host.transform);
            host.RefreshDeformers();
            Counter counter = new();
            surface.AddTouchListener(counter);
            Assert.That(surface.TouchListenerCount, Is.EqualTo(1));
            Assert.That(surface.TouchOwner(0), Is.SameAs(set), "sets first");
            Assert.That(surface.TouchOwner(1), Is.SameAs(probe), "then probes, drawn or not");
            Assert.That(surface.TouchOwner(2), Is.Null);

            Step(host, probe.transform, 1.15f, 2);
            int before = counter.Began;
            Step(host, probe.transform, 1.02f);
            Assert.That(counter.Began, Is.EqualTo(before + 1), "the probe's strike");
            ContactTouch touch = counter.LastBegan;
            Assert.That(surface.TouchOwner(touch.Group), Is.SameAs(probe));
            Assert.That(touch.IndexInGroup, Is.Zero);
            Assert.That(touch.Kind, Is.EqualTo(ContactSphereKind.Driven));
            Assert.That(touch.Point.magnitude, Is.EqualTo(1f).Within(0.01f), "on the unit icosphere");

            ContactTouch world = surface.TouchToWorld(touch);
            Transform t = host.transform;
            Assert.That(Vector3.Distance(world.Point, t.TransformPoint(touch.Point)), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(world.Normal, t.rotation * touch.Normal), Is.LessThan(1e-5f));
            Assert.That(world.Normal.magnitude, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(world.ApproachSpeed, Is.EqualTo(2f * touch.ApproachSpeed).Within(1e-4f));
            Assert.That(world.Radius, Is.EqualTo(2f * touch.Radius).Within(1e-6f));
            Assert.That(world.Depth, Is.EqualTo(2f * touch.Depth).Within(1e-6f));
            Assert.That(world.Impulse, Is.EqualTo(touch.Impulse), "the solver's units");
            Assert.That(world.Sequence, Is.EqualTo(touch.Sequence));

            surface.RemoveTouchListener(counter);
            Assert.That(surface.TouchListenerCount, Is.Zero);
        }

        /// <summary>
        /// The surface lays out its sets in the order of the hierarchy, not of their registration:
        /// three sets reversed in the hierarchy after they registered take the groups 0, 1, 2 in
        /// their new sibling order, and a set moved again takes its new place at the next layout. The touches
        /// carry the group, so a rule of the bridge that gives a note per set depends on it.
        /// </summary>
        [Test]
        public void SetsTakeTheirGroupsInTheOrderOfTheHierarchy()
        {
            ProceduralMeshRenderer host = Host("Order Host");
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            ContactSphereSet[] sets = new ContactSphereSet[3];
            for (int i = 0; i < sets.Length; i++)
            {
                GameObject setObject = new($"Set {i}");
                setObject.transform.SetParent(host.transform, false);
                sets[i] = setObject.AddComponent<ContactSphereSet>();
                sets[i].Count = 2;
            }
            host.RefreshDeformers();
            Assume.That(surface.Sets, Is.EqualTo(sets), "registered in the order they were made");
            // Reversed in the hierarchy after they registered.
            sets[2].transform.SetSiblingIndex(0);
            sets[0].transform.SetAsLastSibling();
            surface.MarkLayoutDirty();
            host.SingleStepSimulation();
            Assert.That(surface.TouchOwner(0), Is.SameAs(sets[2]));
            Assert.That(surface.TouchOwner(1), Is.SameAs(sets[1]));
            Assert.That(surface.TouchOwner(2), Is.SameAs(sets[0]));

            sets[1].transform.SetAsFirstSibling();
            surface.MarkLayoutDirty();
            host.SingleStepSimulation();
            Assert.That(surface.TouchOwner(0), Is.SameAs(sets[1]), "a set moved takes its new place at the next layout");
            Assert.That(surface.TouchOwner(1), Is.SameAs(sets[2]));
            Assert.That(surface.TouchOwner(2), Is.SameAs(sets[0]));
        }

        /// <summary>The counters: nothing without a listener; a request a frame with one; none again once it is removed.</summary>
        [Test]
        public void TheCountersFollowTheReading()
        {
            ProceduralMeshRenderer host = Host("Counter Host");
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            ContactProbe probe = Probe(surface, host.transform);
            host.RefreshDeformers();
            Step(host, probe.transform, 1.15f, 3);
            Assert.That(surface.TouchCounters.Requested, Is.Zero);
            Assert.That(surface.Stage.TouchReader.HasArrays, Is.False);

            Counter counter = new();
            surface.AddTouchListener(counter);
            Step(host, probe.transform, 1.15f, 2);
            Step(host, probe.transform, 1.02f, 3);
            Step(host, probe.transform, 1.15f, 1);
            ContactTouchCounters counters = surface.TouchCounters;
            Assert.That(counters.Requested, Is.EqualTo(6));
            Assert.That(counters.Received, Is.EqualTo(6));
            Assert.That(counters.Begun, Is.EqualTo(1));
            Assert.That(counters.Ended, Is.EqualTo(1));
            Assert.That(counters.Lost + counters.Skipped + counters.Discarded + counters.Failed, Is.Zero);
            Assert.That(counters.ToString(), Does.StartWith("1 begun, 1 ended, 0 lost. Snapshots: 6 of 6 received"));
            Assert.That(counter.Changed, Is.EqualTo(2));

            surface.RemoveTouchListener(counter);
            Step(host, probe.transform, 1.15f, 3);
            Assert.That(surface.TouchCounters.Requested, Is.EqualTo(6), "no request once nothing listens");
        }

        /// <summary>
        /// Listeners are kept when the host generates again: the open touch ends as a reset, the
        /// new stage reads for them, and a listener added or removed between steps takes effect at once.
        /// </summary>
        [Test]
        public void ListenersOutliveARegenerationAndComeAndGoBetweenSteps()
        {
            ProceduralMeshRenderer host = Host("Regenerated Host");
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            ContactProbe probe = Probe(surface, host.transform);
            host.RefreshDeformers();
            Counter first = new();
            surface.AddTouchListener(first);
            Step(host, probe.transform, 1.15f, 2);
            Step(host, probe.transform, 1.02f, 2);
            Assert.That(first.Began, Is.EqualTo(1));
            ContactStage before = surface.Stage;

            host.SetGeneratorSettings(new IcosphereGeneratorSettings(8, 1f));
            Assert.That(surface.Stage, Is.Not.Null.And.Not.SameAs(before), "a new stage");
            Assert.That(first.Resets, Is.EqualTo(1), "the open touch ended as a reset");
            Assert.That(surface.Stage.TouchReader.ListenerCount, Is.EqualTo(1));

            Counter second = new();
            Step(host, probe.transform, 1.15f, 2);
            surface.AddTouchListener(second);
            Step(host, probe.transform, 1.02f, 1);
            Assert.That(first.Began, Is.EqualTo(2), "heard on the new stage");
            Assert.That(second.Began, Is.EqualTo(1), "added between steps");
            surface.RemoveTouchListener(second);
            Step(host, probe.transform, 1.15f, 1);
            Assert.That(first.Ended, Is.EqualTo(2));
            Assert.That(second.Ended, Is.Zero, "removed before the touch ended");
            Assert.That(surface.Stage.TouchReader.ListenerCount, Is.EqualTo(1));
        }

        /// <summary>Stepping with a listener, touches beginning and ending, allocates nothing; everything is released.</summary>
        [Test]
        public void ReadingTouchesDoesNotAllocateAndReleasesEverything()
        {
            int buffers = GpuBufferRegistry.Count;
            ProceduralMeshRenderer host = Host("Steady Touches");
            GameObject setObject = new("Spheres");
            setObject.transform.SetParent(host.transform, false);
            setObject.AddComponent<ContactSphereSet>().Count = 16;
            ContactSurface surface = host.gameObject.AddComponent<ContactSurface>();
            ContactProbe probe = Probe(surface, host.transform);
            host.RefreshDeformers();
            Counter counter = new();
            surface.AddTouchListener(counter);
            int frame = 0;
            void Frames()
            {
                for (int i = 0; i < 16; i++)
                {
                    // A new place each cycle, round a circle of latitude: the wave dents the
                    // surface where it was struck, and a probe held at the same height would no
                    // longer reach it.
                    float around = 0.37f * (frame / 4);
                    Vector3 direction = new(Mathf.Sin(0.6f) * Mathf.Cos(around), Mathf.Cos(0.6f), Mathf.Sin(0.6f) * Mathf.Sin(around));
                    probe.transform.localPosition = direction * (frame++ % 4 < 2 ? 1.15f : 1.02f);
                    host.SingleStepSimulation();
                    AsyncGPUReadback.WaitAllRequests();
                }
            }
            Frames();
            int began = counter.Began;
            long allocated = PerformanceProbe.SteadyAllocation(Frames);
            Assert.That(allocated, Is.Zero, "bytes allocated by 16 frames of contact read back");
            Assert.That(counter.Began, Is.GreaterThan(began), "touches were read while measuring");
            Object.DestroyImmediate(surface);
            Assert.That(counter.Resets + counter.Ended, Is.GreaterThan(0));
            Object.DestroyImmediate(host.gameObject);
            AsyncGPUReadback.WaitAllRequests();
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(buffers));
        }
    }
}
