using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Channels: per-vertex values in extra mesh streams. Static ones are uploaded with
    /// the geometry; dynamic ones are cleared and written by effects every frame.
    /// </summary>
    public sealed class ChannelTests
    {
        private static readonly float[] Radii = { 0.1f, 0.2f, 0.3f, 0.4f };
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

        [Test]
        public void Layout_PlacesChannelsBySlotAndRate()
        {
            ChannelLayout layout = new(new[]
            {
                new ChannelDescriptor("Tint", ChannelSlot.TexCoord2, 0, 3, ChannelRate.Static),
                new ChannelDescriptor("Glow", ChannelSlot.Color, 0, 3, ChannelRate.Dynamic),
                new ChannelDescriptor("Depth", ChannelSlot.TexCoord1, 1, 1, ChannelRate.Static),
                new ChannelDescriptor("Moved", ChannelSlot.Color, 3, 1, ChannelRate.Dynamic),
            });

            Assert.That(layout.StaticSlots, Is.EqualTo(new[] { ChannelSlot.TexCoord1, ChannelSlot.TexCoord2 }));
            Assert.That(layout.DynamicSlots, Is.EqualTo(new[] { ChannelSlot.Color }));
            Assert.That(layout.StaticStride, Is.EqualTo(32));
            Assert.That(layout.DynamicStride, Is.EqualTo(16));
            Assert.That(layout.TryFind("Depth", out ChannelDescriptor depth), Is.True);
            Assert.That(layout.Offset(depth), Is.EqualTo(4), "Second component of the first static slot.");
            Assert.That(layout.TryFind("Tint", out ChannelDescriptor tint), Is.True);
            Assert.That(layout.Offset(tint), Is.EqualTo(16), "First component of the second static slot.");
            Assert.That(layout.TryFind("Moved", out ChannelDescriptor moved), Is.True);
            Assert.That(layout.Offset(moved), Is.EqualTo(12));
            Assert.That(layout.TryFind("Missing", out _), Is.False);
            Assert.That(ChannelLayout.Empty.IsEmpty, Is.True);
        }

        [Test]
        public void Layout_RejectsWhatTheMeshCannotHold()
        {
            ChannelDescriptor glow = new("Glow", ChannelSlot.Color, 0, 3, ChannelRate.Dynamic);
            Assert.That(
                Assert.Throws<ArgumentException>(() => new ChannelLayout(new[]
                {
                    glow, new ChannelDescriptor("Glow", ChannelSlot.TexCoord1, 0, 1, ChannelRate.Dynamic)
                })).Message, Does.Contain("used twice"));
            Assert.That(
                Assert.Throws<ArgumentException>(() => new ChannelLayout(new[]
                {
                    glow, new ChannelDescriptor("Other", ChannelSlot.Color, 2, 2, ChannelRate.Dynamic)
                })).Message, Does.Contain("overlap"));
            Assert.That(
                Assert.Throws<ArgumentException>(() => new ChannelLayout(new[]
                {
                    glow, new ChannelDescriptor("Mask", ChannelSlot.Color, 3, 1, ChannelRate.Static)
                })).Message, Does.Contain("either static or dynamic"));
            Assert.Throws<ArgumentException>(
                () => new ChannelDescriptor("Wide", ChannelSlot.Color, 2, 3, ChannelRate.Dynamic));
            Assert.Throws<ArgumentException>(
                () => new ChannelDescriptor(" ", ChannelSlot.Color, 0, 1, ChannelRate.Dynamic));
        }

        [Test]
        public void StaticChannels_AreUploadedIntoTheirOwnMeshStream()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            float[] tint = new float[12];
            for (int i = 0; i < tint.Length; i++)
                tint[i] = 0.5f + i;
            ChannelGeometryGenerator generator = new(data => data
                .AddStaticChannel(new ChannelDeclaration("Depth", ChannelSlot.TexCoord1, 1, 1), Radii)
                .AddStaticChannel(new ChannelDeclaration("Tint", ChannelSlot.TexCoord2, 0, 3), tint));
            GeometryLayout layout = generator.Plan();
            layout = layout.WithChannels(layout.Channels.With(new[]
            {
                new ChannelDescriptor("Glow", ChannelSlot.Color, 0, 4, ChannelRate.Dynamic)
            }));
            using GeometryResource resource = new(layout);
            Upload(generator, resource);

            Mesh mesh = resource.Mesh;
            Assert.That(mesh.vertexBufferCount, Is.EqualTo(4));
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.TexCoord1), Is.EqualTo(2));
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.TexCoord2), Is.EqualTo(2));
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.Color), Is.EqualTo(3));
            Assert.That(mesh.GetVertexAttributeDimension(VertexAttribute.Color), Is.EqualTo(4));
            Assert.That(mesh.GetVertexAttributeFormat(VertexAttribute.Color), Is.EqualTo(VertexAttributeFormat.Float32));
            Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord3), Is.False);

            float[] stream = Read(resource.StaticChannels, 4 * 8);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                Assert.That(stream[vertex * 8], Is.Zero, "Unused component");
                Assert.That(stream[vertex * 8 + 1], Is.EqualTo(Radii[vertex]));
                for (int component = 0; component < 3; component++)
                    Assert.That(stream[vertex * 8 + 4 + component], Is.EqualTo(tint[vertex * 3 + component]));
                Assert.That(stream[vertex * 8 + 7], Is.Zero, "Unused component");
            }
            Assert.That(Read(resource.DynamicChannels, 16), Is.All.Zero, "A dynamic stream starts at zero.");
        }

        [Test]
        public void StaticChannels_AreCheckedWhenAdded()
        {
            ChannelGeometryGenerator generator = new(data => data);
            CpuGeometryData data = generator.Geometry;
            Assert.Throws<ArgumentException>(
                () => data.AddStaticChannel(new ChannelDeclaration("Depth", ChannelSlot.TexCoord1), new float[3]));
            data.AddStaticChannel(new ChannelDeclaration("Depth", ChannelSlot.TexCoord1), new float[4]);
            Assert.Throws<ArgumentException>(
                () => data.AddStaticChannel(new ChannelDeclaration("Depth", ChannelSlot.TexCoord2), new float[4]),
                "A repeated name");
            Assert.Throws<ArgumentException>(
                () => data.AddStaticChannel(new ChannelDeclaration("Other", ChannelSlot.TexCoord1), new float[4]),
                "An overlapping component");
            Assert.That(data.StaticChannels.Count, Is.EqualTo(1), "A rejected channel is not kept.");
            Assert.That(data.CreateLayout().Channels.Channels.Count, Is.EqualTo(1));
        }

        [Test]
        public void Effects_WriteTheirChannelAndBlendInOrder()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ChannelGeometryGenerator generator = new(data => data);
            GeometryLayout layout = generator.Plan();
            layout = layout.WithChannels(new ChannelLayout(new[]
            {
                new ChannelDescriptor("Glow", ChannelSlot.Color, 0, 3, ChannelRate.Dynamic),
                new ChannelDescriptor("Mask", ChannelSlot.Color, 3, 1, ChannelRate.Dynamic),
                new ChannelDescriptor("Pulse", ChannelSlot.TexCoord1, 2, 1, ChannelRate.Dynamic),
            }));
            using GeometryResource resource = new(layout);
            Upload(generator, resource);
            using ChannelPipeline pipeline = new(resource);

            // The band sits on the second vertex's radius: 0.2 of the 0.1 to 0.4 range.
            AttributeBandChannelOperation band = new()
            {
                Channel = "Glow",
                Attribute = AttributeIds.BranchRadius,
                Minimum = 0.1f,
                Maximum = 0.4f,
                Centre = 1f / 3f,
                Width = 0.5f,
                Amplitude = 2f,
                Value = new Vector4(1f, 0.5f, 0.25f, 9f),
                Blend = ChannelBlend.Replace
            };
            AttributeBandChannelOperation added = new()
            {
                Channel = "Glow",
                Attribute = AttributeIds.BranchRadius,
                Minimum = 0.1f,
                Maximum = 0.4f,
                Centre = 1f,
                Width = 10f,
                Amplitude = 1f,
                Value = new Vector4(0f, 1f, 0f, 0f),
                Blend = ChannelBlend.Add
            };
            AttributeBandChannelOperation pulse = new()
            {
                Channel = "Pulse",
                Attribute = AttributeIds.BranchRadius,
                Minimum = 0.1f,
                Maximum = 0.4f,
                Centre = 0f,
                Width = 0.5f,
                Amplitude = 1f,
                Blend = ChannelBlend.Maximum
            };
            pipeline.Execute(new IChannelEffect[] { band, added, pulse }, null, 1f / 60f, 0f);

            // Color is the first dynamic slot and UV1 the second: eight floats a vertex.
            float[] stream = Read(resource.DynamicChannels, 4 * 8);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                float value = Mathf.Clamp01((Radii[vertex] - 0.1f) / 0.3f);
                float first = 2f * Band(value, 1f / 3f, 0.5f, false);
                float second = Band(value, 1f, 10f, false);
                Assert.That(stream[vertex * 8], Is.EqualTo(first).Within(1e-5f), $"Red {vertex}");
                Assert.That(stream[vertex * 8 + 1], Is.EqualTo(first * 0.5f + second).Within(1e-5f), $"Green {vertex}");
                Assert.That(stream[vertex * 8 + 2], Is.EqualTo(first * 0.25f).Within(1e-5f), $"Blue {vertex}");
                Assert.That(stream[vertex * 8 + 3], Is.Zero, "A three-wide channel leaves the fourth component alone.");
                Assert.That(stream[vertex * 8 + 6], Is.EqualTo(Band(value, 0f, 0.5f, false)).Within(1e-5f), $"Pulse {vertex}");
                Assert.That(stream[vertex * 8 + 4] + stream[vertex * 8 + 5] + stream[vertex * 8 + 7], Is.Zero);
            }

            // Every update starts from zero: nothing lingers when an effect stops.
            band.Enabled = false;
            added.Enabled = false;
            pipeline.Execute(new IChannelEffect[] { band, added, pulse }, null, 1f / 60f, 0f);
            stream = Read(resource.DynamicChannels, 4 * 8);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                Assert.That(stream[vertex * 8] + stream[vertex * 8 + 1] + stream[vertex * 8 + 2], Is.Zero);
                Assert.That(stream[vertex * 8 + 6], Is.GreaterThanOrEqualTo(0f));
            }
            Assert.That(stream[6], Is.EqualTo(1f).Within(1e-5f), "The pulse is still at the first vertex.");
        }

        [Test]
        public void Band_LoopsAndFallsBackToTheDeclaredRange()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ChannelGeometryGenerator generator = new(data => data);
            GeometryLayout layout = generator.Plan().WithChannels(new ChannelLayout(new[]
            {
                new ChannelDescriptor("Glow", ChannelSlot.Color, 0, 1, ChannelRate.Dynamic)
            }));
            using GeometryResource resource = new(layout);
            Upload(generator, resource);
            using ChannelPipeline pipeline = new(resource);

            // No range given: the attribute declares 0 to 0.4. Centre 1.05 wraps to 0.05.
            AttributeBandChannelOperation band = new()
            {
                Channel = "Glow",
                Attribute = AttributeIds.TipWeight,
                Centre = 1.05f,
                Width = 0.3f,
                Loop = true
            };
            pipeline.Execute(new IChannelEffect[] { band }, null, 0f, 0f);
            float[] stream = Read(resource.DynamicChannels, 4 * 4);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                float value = Mathf.Clamp01(Radii[vertex] / 0.4f);
                Assert.That(stream[vertex * 4], Is.EqualTo(Band(value, 0.05f, 0.3f, true)).Within(1e-5f), $"Vertex {vertex}");
            }
            Assert.That(stream[12], Is.GreaterThan(0.5f), "The last vertex is close to the band through the loop.");

            // An attribute the geometry lacks, or one that is not a vertex scalar, writes nothing.
            band.Attribute = new AttributeId("NoSuchAttribute");
            pipeline.Execute(new IChannelEffect[] { band }, null, 0f, 0f);
            Assert.That(Read(resource.DynamicChannels, 16), Is.All.Zero);
            band.Attribute = AttributeIds.RestPosition;
            pipeline.Execute(new IChannelEffect[] { band }, null, 0f, 0f);
            Assert.That(Read(resource.DynamicChannels, 16), Is.All.Zero);
        }

        [Test]
        public void Displacement_MeasuresDistanceFromRest()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ChannelGeometryGenerator generator = new(data => data);
            GeometryLayout layout = generator.Plan().WithChannels(new ChannelLayout(new[]
            {
                new ChannelDescriptor("Moved", ChannelSlot.TexCoord3, 0, 1, ChannelRate.Dynamic)
            }));
            using GeometryResource resource = new(layout);
            Upload(generator, resource);
            using ChannelPipeline pipeline = new(resource);

            // Move the first vertex by 0.5 and the second by 3 in the live stream.
            float[] live = Read(resource.Live.DynamicVertices, 4 * 6);
            live[0] += 0.5f;
            live[6 + 1] -= 3f;
            resource.Live.DynamicVertices.SetData(live);

            DisplacementChannelOperation displacement = new()
            {
                Channel = "Moved", Gain = 0.5f, Maximum = 1f, Blend = ChannelBlend.Replace
            };
            pipeline.Execute(new IChannelEffect[] { displacement }, null, 0f, 0f);
            float[] stream = Read(resource.DynamicChannels, 16);
            Assert.That(stream[0], Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(stream[4], Is.EqualTo(1f).Within(1e-5f), "Limited to the maximum.");
            Assert.That(stream[8], Is.Zero);
            Assert.That(stream[12], Is.Zero);
        }

        [Test]
        public void Pipeline_SkipsEffectsItCannotRunAndSaysWhy()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ChannelGeometryGenerator generator = new(data => data
                .AddStaticChannel(new ChannelDeclaration("Depth", ChannelSlot.TexCoord1), Radii));
            GeometryLayout layout = generator.Plan();
            layout = layout.WithChannels(layout.Channels.With(new[]
            {
                new ChannelDescriptor("Glow", ChannelSlot.Color, 0, 1, ChannelRate.Dynamic)
            }));
            using GeometryResource resource = new(layout);
            Upload(generator, resource);
            using ChannelPipeline pipeline = new(resource);

            DisplacementChannelOperation unknown = new() { Channel = "Glowing" };
            DisplacementChannelOperation onStatic = new() { Channel = "Depth" };
            DisplacementChannelOperation unnamed = new();
            using PathSampleChannelOperation needsPaths = new() { Channel = "Glow" };
            DisplacementChannelOperation fine = new() { Channel = "Glow" };
            ChannelLayout channels = resource.Layout.Channels;

            Assert.That(ChannelPipeline.Problem(channels, unknown, false), Does.Contain("does not declare"));
            Assert.That(ChannelPipeline.Problem(channels, onStatic, false), Does.Contain("is static"));
            Assert.That(ChannelPipeline.Problem(channels, unnamed, false), Does.Contain("names no channel"));
            Assert.That(ChannelPipeline.Problem(channels, needsPaths, false), Does.Contain("not path-bound"));
            Assert.That(ChannelPipeline.Problem(channels, needsPaths, true), Is.Null);
            Assert.That(ChannelPipeline.Problem(channels, fine, false), Is.Null);

            float[] before = Read(resource.StaticChannels, 16);
            Assert.DoesNotThrow(() => pipeline.Execute(
                new IChannelEffect[] { unknown, onStatic, unnamed, needsPaths, null, fine }, null, 0f, 0f));
            Assert.That(Read(resource.StaticChannels, 16), Is.EqualTo(before), "A static channel is never written.");

            ChannelGeometryGenerator plain = new(data => data);
            using GeometryResource withoutChannels = new(plain.Plan());
            Assert.Throws<ArgumentException>(() => new ChannelPipeline(withoutChannels));
        }

        [Test]
        public void Host_RendersWithAnAssignedMaterialAndLeavesItAlone()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ProceduralMeshRenderer host = Tube("Material Tube");
            MeshRenderer renderer = host.GetComponent<MeshRenderer>();
            Material own = renderer.sharedMaterial;
            Assert.That(own, Is.Not.Null);
            Assert.That(own.name, Does.Contain("Procedural Lit"));

            Material authored = new(Shader.Find("Sonosthesia/ProcGeo/ChannelDebug")) { name = "Authored" };
            _owned.Add(authored);
            Color baseColor = authored.GetColor("_BaseColor");
            host.Material = authored;
            Assert.That(renderer.sharedMaterial, Is.SameAs(authored));
            host.SetColor(Color.red);
            Assert.That(authored.GetColor("_BaseColor"), Is.EqualTo(baseColor), "The host's colour is for its own material.");

            host.SetDebugAttribute(AttributeIds.Mass);
            Assert.That(renderer.sharedMaterial, Is.Not.SameAs(authored));
            host.ShowLitMaterial();
            Assert.That(renderer.sharedMaterial, Is.SameAs(authored));

            host.Generate();
            Assert.That(renderer.sharedMaterial, Is.SameAs(authored), "Regeneration keeps the assigned material.");

            host.Material = null;
            Assert.That(renderer.sharedMaterial, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.name, Does.Contain("Procedural Lit"));

            host.Material = authored;
            Object.DestroyImmediate(host.gameObject);
            Assert.That(authored != null, Is.True, "The host does not destroy a material it was given.");
        }

        [Test]
        public void Host_RunsEffectsOnDeclaredChannelsAndReportsTheRest()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ProceduralMeshRenderer host = Tube("Channel Tube",
                new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3),
                new ChannelDeclaration("Moved", ChannelSlot.Color, 3, 1));
            Assert.That(host.Channels, Is.Not.Null);
            Assert.That(host.ChannelLayout.DynamicStride, Is.EqualTo(16));

            GameObject child = new("Effects");
            child.transform.SetParent(host.transform, false);
            PathOffsetDeformer offset = child.AddComponent<PathOffsetDeformer>();
            offset.Offset = new Vector3(0f, 0.5f, 0f);
            PathSampleChannelEffect sampled = child.AddComponent<PathSampleChannelEffect>();
            sampled.Channel = "Glow";
            sampled.Gain = 0.5f;
            sampled.Value = new Vector4(1f, 2f, 0f, 0f);
            GameObject second = new("More Effects");
            second.transform.SetParent(host.transform, false);
            DisplacementChannelEffect moved = second.AddComponent<DisplacementChannelEffect>();
            moved.Channel = "Moved";
            moved.Maximum = 10f;
            GameObject third = new("Wrong Effect");
            third.transform.SetParent(host.transform, false);
            DisplacementChannelEffect wrong = third.AddComponent<DisplacementChannelEffect>();
            wrong.Channel = "Sparkle";
            host.RefreshDeformers(); // Edit mode does not call OnEnable on these components.

            Assert.That(host.ChannelProblems.Count, Is.EqualTo(1));
            Assert.That(host.ChannelProblems[0], Does.Contain("Sparkle").And.Contain("Wrong Effect"));

            host.StepPathDeformation(1f / 60f);
            host.StepChannels(1f / 60f);
            Assert.That(host.ChannelTime, Is.EqualTo(1f / 60f).Within(1e-6f));

            // Every sample moved by 0.5, so every vertex reads the same values.
            int vertexCount = host.VertexCount;
            float[] stream = Read(host.Resource.DynamicChannels, vertexCount * 4);
            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                Assert.That(stream[vertex * 4], Is.EqualTo(0.25f).Within(1e-4f), $"Red {vertex}");
                Assert.That(stream[vertex * 4 + 1], Is.EqualTo(0.5f).Within(1e-4f), $"Green {vertex}");
                Assert.That(stream[vertex * 4 + 2], Is.Zero, $"Blue {vertex}");
                Assert.That(stream[vertex * 4 + 3], Is.EqualTo(0.5f).Within(1e-4f), $"Moved {vertex}");
            }

            wrong.Channel = "Glow";
            Assert.That(host.ChannelProblems, Is.Empty, "Renaming through the property refreshes the report.");

            sampled.EffectEnabled = false;
            wrong.EffectEnabled = false;
            host.StepChannels(1f / 60f);
            stream = Read(host.Resource.DynamicChannels, vertexCount * 4);
            Assert.That(stream[0] + stream[1], Is.Zero, "A disabled effect leaves its channel at zero.");
            Assert.That(stream[3], Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void Host_ReportsBadDeclarationsAndEffectsThatNeedPaths()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GameObject hostObject = new("Channel Sphere");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = false;
            host.SetDynamicChannels(new[]
            {
                new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3),
                new ChannelDeclaration("Mask", ChannelSlot.Color, 2, 1)
            });
            Assert.Throws<GeometryGenerationException>(
                () => host.SetGeneratorSettings(new IcosphereGeneratorSettings(2, 1f)));
            Assert.That(host.GenerationError, Does.Contain("Dynamic channels").And.Contain("overlap"));
            Assert.That(host.IsGenerated, Is.False);

            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3) });
            Assert.That(host.IsGenerated, Is.True);
            Assert.That(host.GenerationError, Is.Null);
            Assert.That(host.PathDeformation, Is.Null);

            PathSampleChannelEffect sampled = hostObject.AddComponent<PathSampleChannelEffect>();
            sampled.Channel = "Glow";
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems.Count, Is.EqualTo(1));
            Assert.That(host.ChannelProblems[0], Does.Contain("not path-bound"));
            Assert.DoesNotThrow(() => host.StepChannels(1f / 60f));
            Assert.That(Read(host.Resource.DynamicChannels, host.VertexCount * 4), Is.All.Zero);

            host.SetDynamicChannels(Array.Empty<ChannelDeclaration>());
            Assert.That(host.Channels, Is.Null);
            Assert.That(host.Resource.Mesh.HasVertexAttribute(VertexAttribute.Color), Is.False);
            Assert.Throws<InvalidOperationException>(() => host.StepChannels(1f / 60f));
        }

        [Test]
        public void Host_ChannelStep_DoesNotAllocate()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ProceduralMeshRenderer host = Tube("Allocation Tube",
                new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3),
                new ChannelDeclaration("Moved", ChannelSlot.Color, 3, 1));
            AttributeBandChannelEffect band = host.gameObject.AddComponent<AttributeBandChannelEffect>();
            band.Channel = "Glow";
            band.Attribute = AttributeIds.Mass.Value;
            band.Speed = 0.5f;
            PathSampleChannelEffect sampled = host.gameObject.AddComponent<PathSampleChannelEffect>();
            sampled.Channel = "Moved";
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems, Is.Empty);

            for (int i = 0; i < 4; i++)
                host.StepChannels(1f / 60f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 16; i++)
                host.StepChannels(1f / 60f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Bytes allocated by 16 channel updates.");
        }

        private ProceduralMeshRenderer Tube(string name, params ChannelDeclaration[] channels)
        {
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            if (channels.Length > 0)
                host.SetDynamicChannels(channels);
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 12;
            tube.vSegments = 6;
            host.SetGeneratorSettings(new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            return host;
        }

        // The CPU mirror of WriteAttributeBand.
        private static float Band(float value, float centre, float width, bool loop)
        {
            float distance = Mathf.Abs(value - centre);
            if (loop)
                distance = Mathf.Min(distance, 1f - distance);
            float t = Mathf.Clamp01(distance / Mathf.Max(width, 1e-5f));
            return 1f - t * t * (3f - 2f * t);
        }

        private static void Upload(IGeometryGenerator generator, GeometryResource resource)
        {
            using GeometryCommandScheduler scheduler = new("Channel Test Upload");
            scheduler.Record(command =>
            {
                generator.Record(command, resource);
                new TopologyBuilder().Record(command, resource);
                new AttributeProcessor().Record(command, resource);
            });
            scheduler.ExecuteOnce();
        }

        private static float[] Read(GraphicsBuffer buffer, int count)
        {
            float[] values = new float[count];
            buffer.GetData(values);
            return values;
        }

        /// <summary>A tetrahedron with a radius attribute and a tip weight that declares a range.</summary>
        private sealed class ChannelGeometryGenerator : CpuGeometryGenerator
        {
            public ChannelGeometryGenerator(Func<CpuGeometryData, CpuGeometryData> configure)
            {
                Vector3[] positions =
                {
                    new(1f, 1f, 1f), new(-1f, -1f, 1f), new(-1f, 1f, -1f), new(1f, -1f, -1f)
                };
                Vector3[] normals = new Vector3[4];
                Vector4[] tangents = new Vector4[4];
                Vector2[] uvs = new Vector2[4];
                for (int i = 0; i < 4; i++)
                {
                    normals[i] = positions[i].normalized;
                    tangents[i] = new Vector4(1f, 0f, 0f, 1f);
                }
                Vector3Int[] triangles =
                {
                    new(0, 2, 1), new(0, 1, 3), new(0, 3, 2), new(1, 2, 3)
                };
                CpuGeometryData data = new CpuGeometryData(
                        "ChannelTetrahedron", positions, normals, tangents, uvs, triangles,
                        new uint[] { 0, 1, 2, 3 }, 6, 4, 1,
                        new Bounds(Vector3.zero, Vector3.one * 2f), closed: true)
                    .AddVertexAttribute(AttributeIds.BranchRadius, (float[])Radii.Clone())
                    .AddAttribute(
                        new AttributeDescriptor(AttributeIds.TipWeight, AttributeDomain.Vertex, AttributeFormat.Float,
                            metadata: new AttributeMetadata(0f, 0.4f)),
                        (float[])Radii.Clone());
                Geometry = configure(data);
            }

            public override CpuGeometryData Geometry { get; }
        }
    }
}
