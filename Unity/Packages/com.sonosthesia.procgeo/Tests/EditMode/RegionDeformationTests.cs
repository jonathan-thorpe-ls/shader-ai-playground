using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Regions moved as rigid pieces: the binding, the pipeline's transform of every
    /// vertex, the motion deformer's weights, the activity channel and the host's
    /// region stage. The geometry is two separate tetrahedra, one per region.
    /// </summary>
    public sealed class RegionDeformationTests
    {
        private const float Tolerance = 1e-4f;
        private static readonly AttributeId Order = new("RegionOrder");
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

        // --- Binding (CPU) ------------------------------------------------------

        [Test]
        public void VertexRegions_TakeTheLowestRegionAndCountSharedVertices()
        {
            // A strip of two triangles in different regions that share an edge.
            Vector3Int[] triangles = { new(0, 1, 2), new(2, 1, 3) };
            uint[] regions = RegionBindingData.VertexRegionsFromTriangles(
                triangles, new uint[] { 1, 0 }, 5, out int shared);

            Assert.That(regions, Is.EqualTo(new uint[] { 1, 0, 0, 0, 0 }), "Vertex 4 is in no triangle.");
            Assert.That(shared, Is.EqualTo(2));

            RegionBindingData.VertexRegionsFromTriangles(
                ShardGenerator.Triangles, ShardGenerator.TriangleRegions, 8, out shared);
            Assert.That(shared, Is.Zero, "Separate pieces share nothing.");
            Assert.Throws<ArgumentException>(() => RegionBindingData.VertexRegionsFromTriangles(
                triangles, new uint[] { 0 }, 4, out _));
        }

        [Test]
        public void Binding_FindsCentresRadiiAndOutwardAxes()
        {
            Vector3[] positions = ShardGenerator.Positions();
            RegionBindingData binding = RegionBindingData.FromPositions(positions, ShardGenerator.VertexRegions, 2);

            Assert.That(binding.RegionCount, Is.EqualTo(2));
            Assert.That(Vector3.Distance(binding.Centres[0], ShardGenerator.CentreA), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(binding.Centres[1], ShardGenerator.CentreB), Is.LessThan(1e-5f));
            float radius = (Vector3.one * ShardGenerator.Size).magnitude;
            Assert.That(binding.Radii, Is.All.EqualTo(radius).Within(1e-5f));
            Assert.That(binding.MaximumRadius, Is.EqualTo(radius).Within(1e-5f));
            // Without authored axes a region points away from the middle of the mesh.
            Assert.That(Vector3.Distance(binding.Axes[0], Vector3.left), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(binding.Axes[1], Vector3.right), Is.LessThan(1e-5f));

            // An authored axis is kept (and normalised); a zero one falls back.
            binding = RegionBindingData.FromPositions(
                positions, ShardGenerator.VertexRegions, 2, new[] { new Vector3(0f, 3f, 0f), Vector3.zero });
            Assert.That(Vector3.Distance(binding.Axes[0], Vector3.up), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(binding.Axes[1], Vector3.right), Is.LessThan(1e-5f));
        }

        [Test]
        public void Binding_RejectsWhatItCannotUse()
        {
            Vector3[] positions = ShardGenerator.Positions();
            Assert.Throws<ArgumentException>(() => RegionBindingData.FromPositions(
                positions, new uint[] { 0, 0, 0, 0, 1, 1, 1, 2 }, 2));
            Assert.Throws<ArgumentException>(() => RegionBindingData.FromPositions(positions, new uint[3], 2));
            Assert.Throws<ArgumentException>(() => new RegionBindingData(
                new uint[] { 0 }, new[] { Vector3.zero }, new[] { Vector3.zero }, new[] { 1f }));
            Assert.Throws<ArgumentException>(() => new RegionBindingData(
                new uint[] { 1 }, new[] { Vector3.zero }, new[] { Vector3.up }, new[] { 1f }));
            Assert.Throws<ArgumentException>(() => new RegionBindingData(
                new uint[] { 0 }, new[] { Vector3.zero }, new[] { Vector3.up, Vector3.up }, new[] { 1f }));

            using ShardContext context = ShardContext.Build();
            RegionBindingData wrongSize = RegionBindingData.FromPositions(
                new Vector3[3], new uint[3], 1);
            Assert.Throws<ArgumentException>(() => new RegionDeformationPipeline(context.Resource, wrongSize));
        }

        // --- Pipeline -----------------------------------------------------------

        [Test]
        public void WithoutDeformers_TheMeshIsAtRest()
        {
            using ShardContext context = ShardContext.Build();
            // Disturb the live stream, then let the pipeline rebuild it.
            float[] live = context.ReadDynamic();
            live[0] += 5f;
            context.Resource.Live.DynamicVertices.SetData(live);

            context.Pipeline.Reset();

            context.AssertPlaced((vertex, rest) => rest, "Rest");
            Assert.That(context.Pipeline.CoreDispatchCount, Is.EqualTo(2));
            Assert.That(Read<float>(context.Pipeline.Buffers.Activity), Is.All.Zero);
        }

        [Test]
        public void UniformLift_MovesEachRegionAlongItsAxis()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation motion = new() { Lift = 0.5f, Drift = new Vector3(0f, 0f, 0.25f) };

            context.Execute(motion);

            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * 0.5f + new Vector3(0f, 0f, 0.25f), "Lifted");
            Assert.That(Read<float>(context.Pipeline.Buffers.Activity), Is.All.EqualTo(1f));

            // Half the amount, half the way; none, and the mesh is at rest.
            motion.Amount = 0.5f;
            context.Execute(motion);
            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * 0.25f + new Vector3(0f, 0f, 0.125f), "Half");
            motion.Amount = 0f;
            context.Execute(motion);
            context.AssertPlaced((vertex, rest) => rest, "None");
            Assert.That(Read<float>(context.Pipeline.Buffers.Activity), Is.All.Zero);
        }

        [Test]
        public void SpinAndScale_TurnEachRegionAboutItsOwnCentre()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation motion = new() { SpinRadians = Mathf.PI * 0.5f, Scale = 0.5f, Lift = 0.2f };

            context.Execute(motion);

            float[] live = context.ReadDynamic();
            float[] statics = Read<float>(context.Resource.StaticVertices);
            Vector3[] rest = ShardGenerator.Positions();
            Vector3[] restNormals = ShardGenerator.Normals();
            for (int vertex = 0; vertex < rest.Length; vertex++)
            {
                Vector3 axis = ShardContext.Axis(vertex);
                Vector3 centre = ShardContext.Centre(vertex);
                Quaternion turn = Quaternion.AngleAxis(90f, axis);
                Vector3 expected = centre + turn * ((rest[vertex] - centre) * 0.5f) + axis * 0.2f;
                Assert.That(Vector3.Distance(Position(live, vertex), expected), Is.LessThan(Tolerance), $"Position {vertex}");
                Assert.That(
                    Vector3.Distance(Normal(live, vertex), turn * restNormals[vertex]), Is.LessThan(Tolerance),
                    $"Normal {vertex}");
                Vector3 tangent = new(statics[vertex * 6], statics[vertex * 6 + 1], statics[vertex * 6 + 2]);
                Assert.That(
                    Vector3.Distance(tangent, turn * ShardGenerator.Tangent), Is.LessThan(Tolerance), $"Tangent {vertex}");
                Assert.That(statics[vertex * 6 + 3], Is.EqualTo(1f), "The tangent sign is kept.");
            }

            // Back at rest, tangents included.
            context.Pipeline.Reset();
            statics = Read<float>(context.Resource.StaticVertices);
            for (int vertex = 0; vertex < rest.Length; vertex++)
            {
                Vector3 tangent = new(statics[vertex * 6], statics[vertex * 6 + 1], statics[vertex * 6 + 2]);
                Assert.That(Vector3.Distance(tangent, ShardGenerator.Tangent), Is.LessThan(Tolerance));
            }
        }

        [Test]
        public void Tumble_KeepsEveryPointAtItsDistanceFromTheCentre()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation motion = new() { TumbleRadians = 1.3f, Seed = 4 };

            context.Execute(motion);
            float[] first = context.ReadDynamic();
            Vector3[] rest = ShardGenerator.Positions();
            float moved = 0f;
            for (int vertex = 0; vertex < rest.Length; vertex++)
            {
                Vector3 centre = ShardContext.Centre(vertex);
                Assert.That(
                    Vector3.Distance(Position(first, vertex), centre),
                    Is.EqualTo(Vector3.Distance(rest[vertex], centre)).Within(Tolerance), $"Vertex {vertex}");
                Assert.That(Normal(first, vertex).magnitude, Is.EqualTo(1f).Within(Tolerance));
                moved = Mathf.Max(moved, Vector3.Distance(Position(first, vertex), rest[vertex]));
            }
            Assert.That(moved, Is.GreaterThan(0.1f), "The regions turned.");

            // The same seed gives the same turn; another seed, another.
            context.Execute(motion);
            Assert.That(context.ReadDynamic(), Is.EqualTo(first));
            motion.Seed = 5;
            context.Execute(motion);
            Assert.That(context.ReadDynamic(), Is.Not.EqualTo(first));
        }

        [Test]
        public void BandAndFront_ChooseRegionsByAPerRegionScalar()
        {
            using ShardContext context = ShardContext.Build();
            // RegionOrder is 0 for the first region and 1 for the second.
            RegionMotionOperation motion = new()
            {
                Shape = RegionWeightShape.Band, Attribute = Order, Position = 0f, Width = 0.5f, Lift = 0.4f
            };
            Assert.That(motion.ResolvesOn(context.Resource), Is.True);

            context.Execute(motion);
            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * (vertex < 4 ? 0.4f : 0f), "Band at 0");
            Assert.That(Read<float>(context.Pipeline.Buffers.Activity), Is.EqualTo(new[] { 1f, 0f }));

            motion.Position = 0.75f;
            context.Execute(motion);
            float partial = 1f - Mathf.SmoothStep(0f, 1f, 0.5f);
            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * (vertex < 4 ? 0f : 0.4f * partial), "Band at 0.75");

            // A looping band at 1.1 is 0.1 from the first region and 0.1 from the second.
            motion.Position = 1.1f;
            motion.Loop = true;
            context.Execute(motion);
            float near = 1f - Mathf.SmoothStep(0f, 1f, 0.2f);
            context.AssertPlaced((vertex, rest) => rest + ShardContext.Axis(vertex) * (0.4f * near), "Looping band");

            // A front leaves behind it everything it has passed.
            motion.Shape = RegionWeightShape.Front;
            motion.Loop = false;
            motion.Width = 0.25f;
            motion.Position = 0.5f;
            context.Execute(motion);
            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * (vertex < 4 ? 0.4f : 0f), "Front half way");
            motion.Position = 1.3f;
            context.Execute(motion);
            context.AssertPlaced((vertex, rest) => rest + ShardContext.Axis(vertex) * 0.4f, "Front past the end");
            motion.Position = -0.1f;
            context.Execute(motion);
            context.AssertPlaced((vertex, rest) => rest, "Front before the start");

            // An explicit range replaces the declared one: 0 to 2 puts the second region half way.
            motion.Shape = RegionWeightShape.Band;
            motion.Minimum = 0f;
            motion.Maximum = 2f;
            motion.Position = 0.5f;
            motion.Width = 0.25f;
            context.Execute(motion);
            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * (vertex < 4 ? 0f : 0.4f), "Explicit range");
        }

        [Test]
        public void BandWithoutItsAttribute_MovesNothing()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation motion = new() { Shape = RegionWeightShape.Band, Position = 0f, Width = 2f, Lift = 0.4f };
            foreach (AttributeId attribute in new[]
                     {
                         default, new AttributeId("NoSuchAttribute"), AttributeIds.Mass, AttributeIds.RegionId
                     })
            {
                motion.Attribute = attribute;
                Assert.That(motion.ResolvesOn(context.Resource), Is.False, $"'{attribute}'");
                context.Execute(motion);
                context.AssertPlaced((vertex, rest) => rest, $"'{attribute}'");
            }
            motion.Shape = RegionWeightShape.Uniform;
            Assert.That(motion.ResolvesOn(context.Resource), Is.True, "A uniform weight needs no attribute.");
        }

        [Test]
        public void SpatialSource_LimitsTheMotionToRegionsNearIt()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation motion = new()
            {
                Lift = 0.4f,
                Source = new SpatialSourceParameters
                {
                    enabled = true, localCenter = ShardGenerator.CentreB, innerRadius = 0.5f, outerRadius = 1f,
                    weight = 0.5f, falloff = SpatialFalloffMode.Constant
                }
            };

            context.Execute(motion);

            context.AssertPlaced(
                (vertex, rest) => rest + ShardContext.Axis(vertex) * (vertex < 4 ? 0f : 0.2f), "Near the source");
            Assert.That(Read<float>(context.Pipeline.Buffers.Activity), Is.EqualTo(new[] { 0f, 0.5f }));
        }

        [Test]
        public void Deformers_AddUp_WithinTheSettings()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation lift = new() { Lift = 0.3f };
            RegionMotionOperation more = new() { Lift = 0.2f, Scale = 3f };
            RegionMotionOperation disabled = new() { Lift = 5f, Enabled = false };

            context.Pipeline.Execute(new IRegionDeformer[] { lift, null, disabled, more }, 1f / 60f, 0f);
            context.AssertPlaced(
                (vertex, rest) => ShardContext.Centre(vertex) + (rest - ShardContext.Centre(vertex)) * 2f +
                    ShardContext.Axis(vertex) * 0.5f,
                "Two lifts, and a scale limited to the default maximum of 2");

            RegionDeformationSettings settings = RegionDeformationSettings.Default;
            settings.maximumOffset = 0.25f;
            settings.maximumScale = 0.2f; // Below 1 is not a limit: it is raised to 1.
            context.Pipeline.Settings = settings;
            Assert.That(context.Pipeline.Settings.maximumScale, Is.EqualTo(1f));
            context.Pipeline.Execute(new IRegionDeformer[] { lift, more }, 1f / 60f, 0f);
            context.AssertPlaced((vertex, rest) => rest + ShardContext.Axis(vertex) * 0.25f, "Clamped");
            float radius = (Vector3.one * ShardGenerator.Size).magnitude;
            Assert.That(context.Pipeline.MaximumReach, Is.EqualTo(0.25f + 2f * radius).Within(1e-5f));

            Assert.That(RegionDeformationSettings.Validate(default).maximumOffset,
                Is.EqualTo(RegionDeformationSettings.Default.maximumOffset), "Unset settings become the defaults.");
        }

        [Test]
        public void Variation_ChangesHowFarARegionGoes_NotWhichWay()
        {
            using ShardContext context = ShardContext.Build();
            RegionMotionOperation motion = new() { Lift = 1f, Variation = 1f, Seed = 11 };

            context.Execute(motion);

            float[] live = context.ReadDynamic();
            Vector3[] rest = ShardGenerator.Positions();
            float[] distances = new float[2];
            for (int vertex = 0; vertex < rest.Length; vertex++)
            {
                Vector3 moved = Position(live, vertex) - rest[vertex];
                float along = Vector3.Dot(moved, ShardContext.Axis(vertex));
                Assert.That(Vector3.Distance(moved, ShardContext.Axis(vertex) * along), Is.LessThan(Tolerance));
                Assert.That(along, Is.InRange(0f, 1f));
                if (vertex % 4 == 0)
                    distances[vertex / 4] = along;
                else
                    Assert.That(along, Is.EqualTo(distances[vertex / 4]).Within(Tolerance), "A region moves as one.");
            }
            Assert.That(distances[0], Is.Not.EqualTo(distances[1]).Within(1e-3f), "The regions differ.");
            Assert.That(Read<float>(context.Pipeline.Buffers.Activity), Is.All.EqualTo(1f), "Activity is the weight, not the distance.");
        }

        [Test]
        public void Update_DoesNotAllocate()
        {
            using ShardContext context = ShardContext.Build();
            IRegionDeformer[] deformers =
            {
                new RegionMotionOperation
                {
                    Shape = RegionWeightShape.Band, Attribute = Order, Width = 0.4f, Lift = 0.3f, SpinRadians = 1f
                },
                new RegionMotionOperation { TumbleRadians = 0.2f }
            };
            for (int i = 0; i < 4; i++)
                context.Pipeline.Execute(deformers, 1f / 60f, i / 60f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 4; i < 20; i++)
            {
                ((RegionMotionOperation)deformers[0]).Position = i / 20f;
                context.Pipeline.Execute(deformers, 1f / 60f, i / 60f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Bytes allocated by 16 region updates.");
        }

        // --- Channels -----------------------------------------------------------

        [Test]
        public void Activity_ReachesEveryVertexOfItsRegion()
        {
            using ShardContext context = ShardContext.Build(new ChannelLayout(new[]
            {
                new ChannelDescriptor("Glow", ChannelSlot.Color, 0, 1, ChannelRate.Dynamic)
            }));
            using ChannelPipeline channels = new(context.Resource);
            RegionMotionOperation motion = new()
            {
                Shape = RegionWeightShape.Band, Attribute = Order, Position = 0.75f, Width = 0.5f, Lift = 0.4f,
                Amount = 0.8f
            };
            RegionActivityChannelOperation activity = new() { Channel = "Glow", Gain = 2f, Maximum = 0.6f };
            Assert.That(activity.RequiresRegions, Is.True);
            Assert.That(activity.RequiresPaths, Is.False);

            context.Execute(motion);
            channels.Execute(new IChannelEffect[] { activity }, null, 0f, 0f, context.Pipeline);

            float weight = 0.8f * (1f - Mathf.SmoothStep(0f, 1f, 0.5f));
            float[] stream = Read<float>(context.Resource.DynamicChannels);
            for (int vertex = 0; vertex < 8; vertex++)
                Assert.That(
                    stream[vertex * 4], Is.EqualTo(vertex < 4 ? 0f : Mathf.Min(weight * 2f, 0.6f)).Within(1e-5f),
                    $"Vertex {vertex}");

            // Without a region pipeline the effect is skipped, and says why.
            channels.Execute(new IChannelEffect[] { activity }, null, 0f, 0f);
            Assert.That(Read<float>(context.Resource.DynamicChannels), Is.All.Zero);
            ChannelLayout layout = context.Resource.Layout.Channels;
            Assert.That(ChannelPipeline.Problem(layout, activity, false), Does.Contain("not region-bound"));
            Assert.That(ChannelPipeline.Problem(layout, activity, true), Does.Contain("not region-bound"));
            Assert.That(ChannelPipeline.Problem(layout, activity, false, true), Is.Null);
        }

        // --- Host ---------------------------------------------------------------

        [Test]
        public void Host_RunsTheRegionStageForRegionBoundGeometry()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GameObject hostObject = new("Region Host");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color) });
            host.SetGeneratorSettings(new ShardGeneratorSettings());

            Assert.That(host.GenerationError, Is.Null);
            Assert.That(host.RegionDeformation, Is.Not.Null);
            Assert.That(host.RegionCount, Is.EqualTo(2));
            Assert.That(host.PathDeformation, Is.Null);
            Assert.That(host.Simulation, Is.Null, "Regions replace the neighbour simulation.");

            GameObject child = new("Motion");
            child.transform.SetParent(hostObject.transform, false);
            RegionMotionDeformer motion = child.AddComponent<RegionMotionDeformer>();
            motion.Shape = RegionWeightShape.Uniform;
            motion.Lift = 0.5f;
            RegionActivityChannelEffect glow = child.AddComponent<RegionActivityChannelEffect>();
            glow.Channel = "Glow";
            host.RefreshDeformers(); // Edit mode does not call OnEnable on these components.
            Assert.That(motion.Problem(), Is.Null);
            Assert.That(host.ChannelProblems, Is.Empty);

            host.StepRegionDeformation(1f / 60f);
            host.StepChannels(1f / 60f);

            Vector3[] rest = ShardGenerator.Positions();
            float[] live = Read<float>(host.Resource.Live.DynamicVertices);
            for (int vertex = 0; vertex < rest.Length; vertex++)
                Assert.That(
                    Vector3.Distance(Position(live, vertex), rest[vertex] + ShardGenerator.Axes[vertex / 4] * 0.5f),
                    Is.LessThan(Tolerance), $"Vertex {vertex}");
            Assert.That(Read<float>(host.Resource.DynamicChannels)[0], Is.EqualTo(1f).Within(1e-5f));
            Assert.That(host.RegionDeformationTime, Is.EqualTo(1f / 60f).Within(1e-6f));

            // The bounds hold every place a region may reach.
            Bounds bounds = host.Resource.LocalBounds;
            float reach = host.RegionDeformation.MaximumReach;
            Assert.That(bounds.max.x, Is.EqualTo(2f + ShardGenerator.Size + reach).Within(1e-3f));
            Assert.That(bounds.min.y, Is.EqualTo(-ShardGenerator.Size - reach).Within(1e-3f));

            // A routed value overrides the serialized one until cleared.
            Assert.That(motion.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.regionMotion.lift"), out int handle, out ControlSlotInfo info), Is.True);
            Assert.That(info.ValueType, Is.EqualTo(ControlValueTypes.IdOf<float>()));
            motion.Write(handle, 0.1f);
            host.StepRegionDeformation(1f / 60f);
            live = Read<float>(host.Resource.Live.DynamicVertices);
            Assert.That(
                Vector3.Distance(Position(live, 0), rest[0] + ShardGenerator.Axes[0] * 0.1f), Is.LessThan(Tolerance));
            Assert.That(motion.Lift, Is.EqualTo(0.5f), "The serialized value is unchanged.");
            motion.ClearControlOverrides();

            // A drift is given in the component's own space.
            child.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            motion.Lift = 0f;
            motion.Drift = new Vector3(0f, 0f, 0.3f);
            host.StepRegionDeformation(1f / 60f);
            live = Read<float>(host.Resource.Live.DynamicVertices);
            Assert.That(
                Vector3.Distance(Position(live, 0), rest[0] + new Vector3(0.3f, 0f, 0f)), Is.LessThan(Tolerance));

            host.ResetRegionDeformation();
            Assert.That(host.RegionDeformationTime, Is.Zero);
            live = Read<float>(host.Resource.Live.DynamicVertices);
            Assert.That(Vector3.Distance(Position(live, 0), rest[0]), Is.LessThan(Tolerance));
        }

        [Test]
        public void RegionComponents_SayWhyTheyDoNothing()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GameObject hostObject = new("Unbound Host");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color) });
            host.SetGeneratorSettings(new ShardGeneratorSettings { regions = false });
            Assert.That(host.RegionDeformation, Is.Null);
            Assert.That(host.Simulation, Is.Not.Null, "Without a region binding the mesh is simulated.");
            Assert.Throws<InvalidOperationException>(() => host.StepRegionDeformation(0f));

            RegionMotionDeformer motion = hostObject.AddComponent<RegionMotionDeformer>();
            RegionActivityChannelEffect glow = hostObject.AddComponent<RegionActivityChannelEffect>();
            glow.Channel = "Glow";
            host.RefreshDeformers();
            Assert.That(motion.Problem(), Does.Contain("not region-bound"));
            Assert.That(host.ChannelProblems, Has.Count.EqualTo(1));
            Assert.That(host.ChannelProblems[0], Does.Contain("not region-bound"));
            Assert.DoesNotThrow(() => host.StepChannels(1f / 60f));

            host.SetGeneratorSettings(new ShardGeneratorSettings());
            Assert.That(host.ChannelProblems, Is.Empty);
            motion.Shape = RegionWeightShape.Front;
            motion.Attribute = "RegionOrder";
            Assert.That(motion.Problem(), Is.Null);
            motion.Attribute = "Depth";
            Assert.That(motion.Problem(), Does.Contain("no attribute 'Depth'"));
            motion.Attribute = "Mass";
            Assert.That(motion.Problem(), Does.Contain("per-region scalar"));
            motion.Attribute = " ";
            Assert.That(motion.Problem(), Does.Contain("needs a per-region scalar"));
            motion.Shape = RegionWeightShape.Uniform;
            Assert.That(motion.Problem(), Is.Null);

            GameObject orphan = new("Orphan");
            _owned.Add(orphan);
            Assert.That(orphan.AddComponent<RegionMotionDeformer>().Problem(), Does.Contain("No host found"));
        }

        // --- Fixtures -----------------------------------------------------------

        private static T[] Read<T>(GraphicsBuffer buffer) where T : struct
        {
            T[] values = new T[buffer.count * buffer.stride / System.Runtime.InteropServices.Marshal.SizeOf<T>()];
            buffer.GetData(values);
            return values;
        }

        private static Vector3 Position(float[] live, int vertex) =>
            new(live[vertex * 6], live[vertex * 6 + 1], live[vertex * 6 + 2]);

        private static Vector3 Normal(float[] live, int vertex) =>
            new(live[vertex * 6 + 3], live[vertex * 6 + 4], live[vertex * 6 + 5]);

        private sealed class ShardContext : IDisposable
        {
            private ShardContext(GeometryResource resource, RegionDeformationPipeline pipeline)
            {
                Resource = resource;
                Pipeline = pipeline;
            }

            public GeometryResource Resource { get; }
            public RegionDeformationPipeline Pipeline { get; }

            public static Vector3 Axis(int vertex) => ShardGenerator.Axes[vertex / 4];
            public static Vector3 Centre(int vertex) => vertex < 4 ? ShardGenerator.CentreA : ShardGenerator.CentreB;

            public static ShardContext Build(ChannelLayout channels = null)
            {
                Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
                ShardGenerator generator = new();
                GeometryLayout layout = generator.Plan();
                if (channels != null)
                    layout = layout.WithChannels(channels);
                GeometryResource resource = new(layout);
                using (GeometryCommandScheduler scheduler = new("Region Test Upload"))
                {
                    scheduler.Record(command => generator.Record(command, resource));
                    scheduler.ExecuteOnce();
                }
                return new ShardContext(resource, new RegionDeformationPipeline(resource, ShardGenerator.Binding()));
            }

            public void Execute(RegionMotionOperation motion) =>
                Pipeline.Execute(new IRegionDeformer[] { motion }, 1f / 60f, 0f);

            public float[] ReadDynamic() => Read<float>(Resource.Live.DynamicVertices);

            /// <summary>Checks every vertex against where <paramref name="expected"/> puts it.</summary>
            public void AssertPlaced(Func<int, Vector3, Vector3> expected, string what)
            {
                float[] live = ReadDynamic();
                Vector3[] rest = ShardGenerator.Positions();
                for (int vertex = 0; vertex < rest.Length; vertex++)
                    Assert.That(
                        Vector3.Distance(Position(live, vertex), expected(vertex, rest[vertex])),
                        Is.LessThan(Tolerance), $"{what}: vertex {vertex}");
            }

            public void Dispose()
            {
                Pipeline.Dispose();
                Resource.Dispose();
            }
        }
    }

    /// <summary>
    /// Two separate tetrahedra, one per region: the first centred at x = -2 with its
    /// axis up, the second at x = 2 with its axis along x. RegionOrder is 0 and 1.
    /// </summary>
    internal sealed class ShardGenerator : CpuGeometryGenerator
    {
        public const float Size = 0.5f;
        public static readonly Vector3 CentreA = new(-2f, 0f, 0f);
        public static readonly Vector3 CentreB = new(2f, 0f, 0f);
        public static readonly Vector3[] Axes = { Vector3.up, Vector3.right };
        public static readonly Vector3 Tangent = new(0f, 0f, 1f);
        public static readonly uint[] VertexRegions = { 0, 0, 0, 0, 1, 1, 1, 1 };
        public static readonly uint[] TriangleRegions = { 0, 0, 0, 0, 1, 1, 1, 1 };
        public static readonly Vector3Int[] Triangles =
        {
            new(0, 2, 1), new(0, 1, 3), new(0, 3, 2), new(1, 2, 3),
            new(4, 6, 5), new(4, 5, 7), new(4, 7, 6), new(5, 6, 7)
        };

        private static readonly Vector3[] Corners =
        {
            new(1f, 1f, 1f), new(-1f, -1f, 1f), new(-1f, 1f, -1f), new(1f, -1f, -1f)
        };

        public ShardGenerator()
        {
            Vector3[] positions = Positions();
            Vector4[] tangents = new Vector4[8];
            for (int vertex = 0; vertex < 8; vertex++)
                tangents[vertex] = new Vector4(Tangent.x, Tangent.y, Tangent.z, 1f);
            Bounds bounds = new(positions[0], Vector3.zero);
            foreach (Vector3 position in positions)
                bounds.Encapsulate(position);
            Geometry = new CpuGeometryData(
                    "Shards", positions, Normals(), tangents, new Vector2[8], Triangles,
                    (uint[])TriangleRegions.Clone(), 12, 2, 1, bounds, closed: true)
                .AddAttribute(
                    new AttributeDescriptor(
                        new AttributeId("RegionOrder"), AttributeDomain.Region, AttributeFormat.Float,
                        AttributeInterpolation.Flat, AttributeLifetime.Static,
                        new AttributeMetadata(0f, 1f, "normalised", "test")),
                    new[] { 0f, 1f });
        }

        public override CpuGeometryData Geometry { get; }

        public static Vector3[] Positions()
        {
            Vector3[] positions = new Vector3[8];
            for (int corner = 0; corner < 4; corner++)
            {
                positions[corner] = CentreA + Corners[corner] * Size;
                positions[4 + corner] = CentreB + Corners[corner] * Size;
            }
            return positions;
        }

        public static Vector3[] Normals()
        {
            Vector3[] normals = new Vector3[8];
            for (int vertex = 0; vertex < 8; vertex++)
                normals[vertex] = Corners[vertex % 4].normalized;
            return normals;
        }

        public static RegionBindingData Binding() => RegionBindingData.FromPositions(
            Positions(), (uint[])VertexRegions.Clone(), 2, (Vector3[])Axes.Clone());
    }

    /// <summary>Host settings for the two tetrahedra, region-bound unless <see cref="regions"/> is off.</summary>
    [Serializable]
    internal sealed class ShardGeneratorSettings : GeometryGeneratorSettings
    {
        public bool regions = true;

        public override string DisplayName => "Test Shards";
        public override bool IsRegionBound => regions;
        public override IGeometryGenerator CreateGenerator() => new ShardGenerator();

        public override RegionBindingData CreateRegionBinding(IGeometryGenerator generator) =>
            regions ? ShardGenerator.Binding() : null;
    }
}
