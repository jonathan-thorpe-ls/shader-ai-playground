using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using Sonosthesia.Signals;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Regions (M5): per-region attributes, the region tables the importer bakes, and a
    /// host that moves a fractured shell as rigid plates.
    /// </summary>
    public sealed class ImportedRegionTests
    {
        private const float Frame = 1f / 60f;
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

        private static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            Assert.That(asset, Is.Not.Null, $"The .rglb importer did not produce an asset for {path}.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset;
        }

        private ProceduralMeshRenderer Host(ImportedModelGeneratorSettings settings, string name = "Region Host")
        {
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            return host;
        }

        private static Vector3[] LivePositions(ProceduralMeshRenderer host)
        {
            float[] live = new float[host.VertexCount * 6];
            host.Resource.Live.DynamicVertices.GetData(live);
            Vector3[] positions = new Vector3[host.VertexCount];
            for (int point = 0; point < positions.Length; point++)
                positions[point] = new Vector3(live[point * 6], live[point * 6 + 1], live[point * 6 + 2]);
            return positions;
        }

        /// <summary>The tetrahedron, whose four faces are four regions, with a value and an axis per region.</summary>
        private static ModelDocument TetrahedronWithRegionValues()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            float[] regions = ModelFixtures.Attribute(document, "_REGION_ID").Values;
            float[] order = new float[regions.Length];
            float[] axis = new float[regions.Length * 3];
            for (int vertex = 0; vertex < regions.Length; vertex++)
            {
                order[vertex] = regions[vertex] / 3f;
                axis[vertex * 3 + 2] = 2f; // Blender +Z, and not unit length.
            }
            document.Attributes.Add(new ModelAttribute
            {
                FileName = "_REGION_ORDER", Id = "RegionOrder", Domain = "Region", Format = "Float",
                Interpolation = "Smooth", Width = 1, Values = order, HasRange = true, Minimum = 0f, Maximum = 1f
            });
            document.Attributes.Add(new ModelAttribute
            {
                FileName = "_REGION_AXIS", Id = "RegionAxis", Domain = "Region", Format = "Float3",
                Interpolation = "Smooth", Kind = "direction", Width = 3, Values = axis
            });
            return document;
        }

        // --- Baking ---------------------------------------------------------------

        [Test]
        public void RegionAttributes_BecomeOneValuePerRegion()
        {
            ReactiveModelContent content = ModelBaker.Bake(TetrahedronWithRegionValues());

            Assert.That(content.TryFindAttribute("RegionOrder", out ImportedAttribute order), Is.True);
            Assert.That((order.domain, order.format, order.ElementCount),
                Is.EqualTo((AttributeDomain.Region, AttributeFormat.Float, 4)));
            Assert.That(order.values, Is.EqualTo(new[] { 0f, 1f / 3f, 2f / 3f, 1f }).Within(1e-6f));
            Assert.That(order.CreateDescriptor("test").Metadata.HasRange, Is.True);

            Assert.That(content.TryFindAttribute("RegionAxis", out ImportedAttribute axis), Is.True);
            Assert.That((axis.domain, axis.ElementCount), Is.EqualTo((AttributeDomain.Region, 4)));
            Assert.That((Vector3[])axis.CreateArray(), Has.All.EqualTo(new Vector3(0f, 2f, 0f)),
                "A direction is converted from Blender's axes and otherwise kept as written.");

            // The pipeline takes them in the region domain.
            CpuGeometryData geometry = ImportedModelGenerator.CreateGeometry(content);
            Assert.That(geometry.DomainCount(AttributeDomain.Region), Is.EqualTo(4));
            Assert.That(
                geometry.ExtraAttributes.Single(extra => extra.Descriptor.Id.Value == "RegionOrder").Descriptor.Domain,
                Is.EqualTo(AttributeDomain.Region));
        }

        [Test]
        public void RegionTables_AreBakedFromTheTriangles()
        {
            ReactiveModelContent content = ModelBaker.Bake(TetrahedronWithRegionValues());
            ImportedRegionSet regions = content.regionSet;

            Assert.That(regions.RegionCount, Is.EqualTo(4));
            Assert.That(regions.HasRegions, Is.True);
            // Every corner of a tetrahedron is in three faces: each goes with its lowest region.
            Assert.That(regions.pointRegions, Is.EqualTo(new uint[] { 0, 0, 0, 1 }));
            Assert.That(regions.sharedPoints, Is.EqualTo(4));
            Assert.That(content.report.sharedRegionPoints, Is.EqualTo(4));
            Assert.That(regions.authoredAxes, Is.True);
            Assert.That(regions.axes, Has.All.EqualTo(Vector3.up), "Authored axes are normalised.");
            Assert.That(regions.areas, Has.All.EqualTo(2f * Mathf.Sqrt(3f)).Within(1e-4f));
            for (int triangle = 0; triangle < 4; triangle++)
            {
                Vector3Int corners = content.triangles[triangle];
                Vector3 middle = (content.positions[corners.x] + content.positions[corners.y] +
                                  content.positions[corners.z]) / 3f;
                int region = (int)content.regions[triangle];
                Assert.That(Vector3.Distance(regions.centres[region], middle), Is.LessThan(1e-5f), $"Region {region}");
            }
            Assert.That(ReactiveModelAssetEditor.Summary(content),
                Does.Contain("Regions: 4, 4 point(s) shared between regions").And.Contain("axes from RegionAxis"));

            RegionBindingData binding = regions.CreateBinding();
            Assert.That((binding.VertexCount, binding.RegionCount), Is.EqualTo((4, 4)));
            binding.Axes[0] = Vector3.right;
            Assert.That(regions.axes[0], Is.EqualTo(Vector3.up), "A binding owns its arrays.");
        }

        [Test]
        public void WithoutAnAuthoredAxis_RegionsPointAwayFromTheMiddle()
        {
            ModelDocument document = TetrahedronWithRegionValues();
            document.Attributes.Remove(ModelFixtures.Attribute(document, "_REGION_AXIS"));
            ReactiveModelContent content = ModelBaker.Bake(document);

            Assert.That(content.regionSet.authoredAxes, Is.False);
            for (int region = 0; region < 4; region++)
                Assert.That(
                    Vector3.Distance(content.regionSet.axes[region], content.regionSet.centres[region].normalized),
                    Is.LessThan(1e-4f), $"Region {region}");
            Assert.That(ReactiveModelAssetEditor.Summary(content), Does.Contain("axes point outward"));
        }

        [Test]
        public void AModelWithoutRegionIds_HasNoRegionTables()
        {
            ModelDocument document = ModelFixtures.Tetrahedron();
            document.Attributes.Remove(ModelFixtures.Attribute(document, "_REGION_ID"));
            document.Manifest.Regions = 1;
            ReactiveModelContent content = ModelBaker.Bake(document);

            Assert.That(content.regionSet.HasRegions, Is.False);
            Assert.That(content.regionSet.RegionCount, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => content.regionSet.CreateBinding());
            Assert.That(ReactiveModelAssetEditor.Summary(content), Does.Contain("Regions: 1\n").Or.Contain("Regions: 1\r"));
        }

        [Test]
        public void RegionAttributes_ThatTheRegionsCannotCarry_AreErrors()
        {
            // Two faces in one region with different values.
            ModelDocument document = TetrahedronWithRegionValues();
            float[] ids = ModelFixtures.Attribute(document, "_REGION_ID").Values;
            for (int vertex = 0; vertex < ids.Length; vertex++)
                ids[vertex] = Mathf.Max(0f, ids[vertex] - 1f); // 0, 0, 1, 2
            document.Manifest.Regions = 3;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("_REGION_ORDER").And.Contain("faces of region 0 disagree"));

            // A value that changes across one face.
            document = TetrahedronWithRegionValues();
            ModelFixtures.Attribute(document, "_REGION_ORDER").Values[1] = 0.9f;
            exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("_REGION_ORDER").And.Contain("triangle 0"));

            // No region ids to hang the values on.
            document = TetrahedronWithRegionValues();
            document.Attributes.Remove(ModelFixtures.Attribute(document, "_REGION_ID"));
            document.Manifest.Regions = 1;
            exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("no region ids"));

            // A region id nothing uses.
            document = TetrahedronWithRegionValues();
            ids = ModelFixtures.Attribute(document, "_REGION_ID").Values;
            for (int vertex = 0; vertex < ids.Length; vertex++)
            {
                if (ids[vertex] == 3f)
                    ids[vertex] = 4f;
            }
            document.Manifest.Regions = 5;
            exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("Region 3 has no faces"));
        }

        [Test]
        public void Reader_TakesTheRegionDomainAndNoOther()
        {
            byte[] file = ModelFixtures.Bytes(ModelFixtures.ShellAssetPath);
            ModelDocument document = ModelReader.Read(file);
            Assert.That(ModelFixtures.Attribute(document, "_REGION_ORDER").Domain, Is.EqualTo("Region"));
            Assert.That(ModelFixtures.Attribute(document, "_REGION_AXIS").Domain, Is.EqualTo("Region"));
            Assert.That(ModelFixtures.Attribute(document, "_OUTSIDE").Domain, Is.EqualTo("Vertex"));

            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelReader.Read(
                ModelFixtures.Rewrite(file, json =>
                    json["meshes"][0]["extras"]["sonosthesia_rgeo"]["attributes"]["_REGION_ORDER"]["domain"] = "Island")));
            Assert.That(exception.Message, Does.Contain("_REGION_ORDER").And.Contain("Island"));
        }

        // --- The shell fixture ------------------------------------------------------

        [Test]
        public void Shell_ImportsAsSeparatePlates()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.ShellAssetPath);
            ReactiveModelContent content = asset.Content;
            ImportedRegionSet regions = content.regionSet;

            Assert.That((content.regionCount, content.closed), Is.EqualTo((6, true)));
            Assert.That(regions.RegionCount, Is.EqualTo(6));
            Assert.That(regions.sharedPoints, Is.Zero, "Every plate is a piece of its own.");
            Assert.That(regions.authoredAxes, Is.True);
            Assert.That(regions.pointRegions.Length, Is.EqualTo(content.PointCount));
            for (int triangle = 0; triangle < content.TriangleCount; triangle++)
            {
                Vector3Int corners = content.triangles[triangle];
                uint region = content.regions[triangle];
                Assert.That(
                    (regions.pointRegions[corners.x], regions.pointRegions[corners.y], regions.pointRegions[corners.z]),
                    Is.EqualTo((region, region, region)), $"Triangle {triangle}");
            }
            for (int region = 0; region < 6; region++)
            {
                // The shell is a unit sphere about the origin: a plate's axis points out through it.
                Assert.That(
                    Vector3.Dot(regions.axes[region], regions.centres[region].normalized), Is.GreaterThan(0.99f),
                    $"Axis {region}");
                Assert.That(regions.centres[region].magnitude, Is.InRange(0.6f, 1f));
                Assert.That(regions.radii[region], Is.InRange(0.3f, 1.6f));
                Assert.That(regions.areas[region], Is.GreaterThan(0.5f));
            }

            Assert.That(content.TryFindAttribute("RegionOrder", out ImportedAttribute order), Is.True);
            Assert.That((order.domain, order.ElementCount), Is.EqualTo((AttributeDomain.Region, 6)));
            Assert.That(order.values, Has.All.InRange(0f, 1f));
            Assert.That(order.values.Max() - order.values.Min(), Is.GreaterThan(0.3f));
            Assert.That(content.TryFindAttribute("Outside", out ImportedAttribute outside), Is.True);
            Assert.That(outside.domain, Is.EqualTo(AttributeDomain.Vertex));
            Assert.That(ReactiveModelAssetEditor.Summary(content),
                Does.Contain("Regions: 6, separate pieces, axes from RegionAxis"));
            Assert.That(ReactiveModelAssetEditor.AttributeTable(content), Does.Contain("RegionOrder: Region Float"));
        }

        // --- Hosts ------------------------------------------------------------------

        [Test]
        public void Host_MovesTheShellAsRigidPlates()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.ShellAssetPath);
            ImportedRegionSet regions = asset.Content.regionSet;
            ImportedModelGeneratorSettings settings = new(asset) { useRegions = true };
            Assert.That(settings.IsRegionBound, Is.True);
            ProceduralMeshRenderer host = Host(settings);

            Assert.That(host.RegionDeformation, Is.Not.Null);
            Assert.That(host.RegionCount, Is.EqualTo(6));
            Assert.That(host.Simulation, Is.Null);
            Assert.That(host.PathDeformation, Is.Null);
            Assert.That(settings.Describe(host.Generator, host.Resource.Layout), Does.Contain("moved as 6 regions"));
            AttributeSet.Entry order = host.Resource.Attributes.Require(new AttributeId("RegionOrder"));
            Assert.That((order.Descriptor.Domain, order.Buffer.count), Is.EqualTo((AttributeDomain.Region, 6)));

            RegionMotionDeformer motion = host.gameObject.AddComponent<RegionMotionDeformer>();
            motion.Shape = RegionWeightShape.Uniform;
            motion.Lift = 0.25f;
            motion.Spin = 30f;
            host.RefreshDeformers();
            Assert.That(motion.Problem(), Is.Null);
            host.StepRegionDeformation(Frame);

            Vector3[] rest = asset.Content.positions;
            Vector3[] live = LivePositions(host);
            for (int point = 0; point < rest.Length; point++)
            {
                int region = (int)regions.pointRegions[point];
                Vector3 centre = regions.centres[region];
                Vector3 axis = regions.axes[region];
                Vector3 expected = centre + Quaternion.AngleAxis(30f, axis) * (rest[point] - centre) + axis * 0.25f;
                Assert.That(Vector3.Distance(live[point], expected), Is.LessThan(2e-4f), $"Point {point}");
            }

            // A band on the plates' order lifts the plates near it and leaves the rest.
            asset.Content.TryFindAttribute("RegionOrder", out ImportedAttribute imported);
            int nearest = Array.IndexOf(imported.values, imported.values.Min());
            motion.Spin = 0f;
            motion.Shape = RegionWeightShape.Band;
            motion.Attribute = "RegionOrder";
            motion.Position = imported.values[nearest];
            motion.Width = 0.2f;
            Assert.That(motion.Problem(), Is.Null);
            host.StepRegionDeformation(Frame);
            live = LivePositions(host);
            int lifted = 0;
            for (int point = 0; point < rest.Length; point++)
            {
                int region = (int)regions.pointRegions[point];
                float distance = Mathf.Abs(imported.values[region] - imported.values[nearest]);
                float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(distance / 0.2f));
                Assert.That(
                    Vector3.Distance(live[point], rest[point] + regions.axes[region] * (0.25f * weight)),
                    Is.LessThan(2e-4f), $"Point {point}");
                if (weight > 0.99f)
                    lifted++;
            }
            Assert.That(lifted, Is.GreaterThan(0).And.LessThan(rest.Length));

            host.ResetRegionDeformation();
            live = LivePositions(host);
            for (int point = 0; point < rest.Length; point++)
                Assert.That(Vector3.Distance(live[point], rest[point]), Is.LessThan(1e-5f), $"Rest {point}");
        }

        [Test]
        public void RegionsAreAChoice_AndPathsComeFirst()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset shell = Load(ModelFixtures.ShellAssetPath);
            ImportedModelGeneratorSettings settings = new(shell);
            Assert.That(settings.useRegions, Is.False);
            Assert.That(settings.IsRegionBound, Is.False);
            ProceduralMeshRenderer simulated = Host(settings, "Simulated Shell");
            Assert.That(simulated.RegionDeformation, Is.Null);
            Assert.That(simulated.Simulation, Is.Not.Null, "Left alone, a shell is simulated like any other model.");

            // Regions that share points can still be moved; the report says what that costs.
            ReactiveModelAsset blob = Load(ModelFixtures.BlobAssetPath);
            Assert.That(blob.Content.regionSet.sharedPoints, Is.GreaterThan(0));
            Assert.That(blob.Report.sharedRegionPoints, Is.EqualTo(blob.Content.regionSet.sharedPoints));
            ProceduralMeshRenderer blobHost = Host(new ImportedModelGeneratorSettings(blob) { useRegions = true }, "Blob");
            Assert.That(blobHost.RegionCount, Is.EqualTo(4));

            // A model driven by its paths is not also moved by regions.
            ReactiveModelAsset tentacle = Load(ModelFixtures.TentacleAssetPath);
            ImportedModelGeneratorSettings skinned = new(tentacle) { useRegions = true };
            Assert.That(skinned.IsPathBound, Is.True);
            Assert.That(skinned.IsRegionBound, Is.False);
            ProceduralMeshRenderer tentacleHost = Host(skinned, "Tentacle");
            Assert.That(tentacleHost.PathDeformation, Is.Not.Null);
            Assert.That(tentacleHost.RegionDeformation, Is.Null);

            ImportedModelGeneratorSettings changed = (ImportedModelGeneratorSettings)settings.Clone();
            changed.useRegions = true;
            Assert.That(changed.SameAs(settings), Is.False, "Changing the mode regenerates the host.");
        }

        [Test]
        public void StaticChannel_CarriesARegionValueToEveryPointOfTheRegion()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.ShellAssetPath);
            ImportedModelGeneratorSettings settings = new(asset) { useRegions = true };
            settings.staticChannels.Add(new ImportedStaticChannel("RegionOrder", ChannelSlot.TexCoord1));
            settings.staticChannels.Add(new ImportedStaticChannel("Outside", ChannelSlot.TexCoord1, 1));
            ProceduralMeshRenderer host = Host(settings);

            asset.Content.TryFindAttribute("RegionOrder", out ImportedAttribute order);
            asset.Content.TryFindAttribute("Outside", out ImportedAttribute outside);
            int points = host.VertexCount;
            float[] stream = new float[points * 4];
            host.Resource.StaticChannels.GetData(stream);
            for (int point = 0; point < points; point++)
            {
                uint region = asset.Content.regionSet.pointRegions[point];
                Assert.That(stream[point * 4], Is.EqualTo(order.values[region]).Within(1e-6f), $"Order {point}");
                Assert.That(stream[point * 4 + 1], Is.EqualTo(outside.values[point]).Within(1e-6f), $"Outside {point}");
            }

            // A vector per region is as welcome as a scalar; an id is not.
            settings.staticChannels[1] = new ImportedStaticChannel("RegionAxis", ChannelSlot.TexCoord2);
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            settings.staticChannels[1] = new ImportedStaticChannel("Missing", ChannelSlot.TexCoord2);
            Assert.Throws<GeometryGenerationException>(() => host.SetGeneratorSettings(settings));
            Assert.That(host.GenerationError, Does.Contain("RegionOrder").And.Contain("RegionAxis").And.Contain("Outside"));
        }

        [Test]
        public void ActivityChannel_LightsThePlatesThatMove()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.ShellAssetPath);
            GameObject hostObject = new("Glowing Shell");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color) });
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(asset) { useRegions = true });

            asset.Content.TryFindAttribute("RegionOrder", out ImportedAttribute order);
            RegionMotionDeformer motion = hostObject.AddComponent<RegionMotionDeformer>();
            motion.Shape = RegionWeightShape.Front;
            motion.Attribute = "RegionOrder";
            motion.Width = 0.05f;
            // Half way between the second and third plates in order: two are behind the front.
            float[] sorted = order.values.OrderBy(value => value).ToArray();
            motion.Position = (sorted[1] + sorted[2]) * 0.5f + 0.05f;
            Assume.That(sorted[2] - sorted[1], Is.GreaterThan(0.11f), "The fixture's plates are spread in order.");
            RegionActivityChannelEffect glow = hostObject.AddComponent<RegionActivityChannelEffect>();
            glow.Channel = "Glow";
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems, Is.Empty);

            host.StepRegionDeformation(Frame);
            host.StepChannels(Frame);

            float[] stream = new float[host.VertexCount * 4];
            host.Resource.DynamicChannels.GetData(stream);
            int lit = 0;
            for (int point = 0; point < host.VertexCount; point++)
            {
                uint region = asset.Content.regionSet.pointRegions[point];
                bool behind = order.values[region] <= sorted[1];
                Assert.That(stream[point * 4], Is.EqualTo(behind ? 1f : 0f).Within(1e-5f), $"Point {point}");
                if (behind)
                    lit++;
            }
            Assert.That(lit, Is.GreaterThan(0).And.LessThan(host.VertexCount));
        }

        [Test]
        public void MovingShell_DoesNotAllocate()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.ShellAssetPath);
            GameObject hostObject = new("Allocation Shell");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetDynamicChannels(new[] { new ChannelDeclaration("Glow", ChannelSlot.Color) });
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(asset) { useRegions = true });
            RegionMotionDeformer motion = hostObject.AddComponent<RegionMotionDeformer>();
            motion.Attribute = "RegionOrder";
            motion.Tumble = 40f;
            RegionActivityChannelEffect glow = hostObject.AddComponent<RegionActivityChannelEffect>();
            glow.Channel = "Glow";
            host.RefreshDeformers();
            Assert.That(motion.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.regionMotion.position"), out int position, out _), Is.True);

            for (int i = 0; i < 4; i++)
            {
                host.StepRegionDeformation(Frame);
                host.StepChannels(Frame);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 16; i++)
            {
                motion.Write(position, i / 16f);
                host.StepRegionDeformation(Frame);
                host.StepChannels(Frame);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Bytes allocated by 16 updates of a region deformer and its channel.");
        }
    }
}
