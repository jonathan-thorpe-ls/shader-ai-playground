using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Imported attributes as static channels, and channel effects on an imported model.
    /// </summary>
    public sealed class ImportedChannelTests
    {
        private readonly List<GameObject> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject owned in _owned)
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

        private ProceduralMeshRenderer NewHost(string name)
        {
            GameObject hostObject = new(name);
            _owned.Add(hostObject);
            return hostObject.AddComponent<ProceduralMeshRenderer>();
        }

        private static ImportedAttribute Attribute(ReactiveModelAsset asset, string id) =>
            asset.Content.attributes.First(attribute => attribute.id == id);

        private static float[] Read(GraphicsBuffer buffer, int count)
        {
            float[] values = new float[count];
            buffer.GetData(values);
            return values;
        }

        [Test]
        public void StaticChannels_PutModelAttributesInTheMesh()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.CoralAssetPath);
            ImportedAttribute distance = Attribute(asset, "DistanceFromRoot");
            ImportedAttribute tip = Attribute(asset, "TipWeight");
            Assert.That(distance.hasRange, Is.True, "The fixture declares a range for distance from the root.");
            Assert.That(distance.maximum, Is.GreaterThan(1f), "Distances are in model units, not normalised.");

            ImportedModelGeneratorSettings settings = new(asset);
            settings.staticChannels.Add(new ImportedStaticChannel("DistanceFromRoot", ChannelSlot.TexCoord1, 0));
            settings.staticChannels.Add(new ImportedStaticChannel("TipWeight", ChannelSlot.TexCoord1, 1));
            settings.staticChannels.Add(new ImportedStaticChannel("DistanceFromRoot", ChannelSlot.TexCoord2, 3, normalise: false));
            ProceduralMeshRenderer host = NewHost("Static Channels");
            // The same attribute twice needs two names, so this one must fail...
            Assert.Throws<GeometryGenerationException>(() => host.SetGeneratorSettings(settings));
            Assert.That(host.GenerationError, Does.Contain("DistanceFromRoot").And.Contain("used twice"));

            // ...and with mass in its place the model generates.
            settings.staticChannels[2] = new ImportedStaticChannel("Mass", ChannelSlot.TexCoord2, 3, normalise: false);
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);

            Mesh mesh = host.Resource.Mesh;
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.TexCoord1), Is.EqualTo(2));
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.TexCoord2), Is.EqualTo(2));
            Assert.That(mesh.HasVertexAttribute(VertexAttribute.Color), Is.False);
            Assert.That(host.ChannelLayout.Channels.Select(channel => channel.Name),
                Is.EquivalentTo(new[] { "DistanceFromRoot", "TipWeight", "Mass" }));
            Assert.That(host.Channels, Is.Null, "Static channels alone need no per-frame pipeline.");

            int points = host.VertexCount;
            float[] stream = Read(host.Resource.StaticChannels, points * 8);
            float range = distance.maximum - distance.minimum;
            float largest = 0f;
            for (int point = 0; point < points; point++)
            {
                float expected = Mathf.Clamp01((distance.values[point] - distance.minimum) / range);
                Assert.That(stream[point * 8], Is.EqualTo(expected).Within(1e-6f), $"Distance {point}");
                Assert.That(stream[point * 8 + 1], Is.EqualTo(tip.values[point]).Within(1e-6f), $"Tip {point}");
                Assert.That(stream[point * 8 + 7], Is.EqualTo(asset.Content.masses[point]).Within(1e-6f), $"Mass {point}");
                largest = Mathf.Max(largest, stream[point * 8]);
            }
            Assert.That(largest, Is.GreaterThan(0.9f).And.LessThanOrEqualTo(1f), "Normalised to the declared range.");
        }

        [Test]
        public void StaticChannels_NameWhatTheModelHasWhenAnAttributeIsMissing()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.CoralAssetPath);
            ImportedModelGeneratorSettings settings = new(asset);
            settings.staticChannels.Add(new ImportedStaticChannel("Glowiness", ChannelSlot.TexCoord1));
            ProceduralMeshRenderer host = NewHost("Missing Attribute");
            Assert.Throws<GeometryGenerationException>(() => host.SetGeneratorSettings(settings));
            Assert.That(host.GenerationError,
                Does.Contain("no per-point attribute 'Glowiness'").And.Contain("DistanceFromRoot").And.Contain("Mass"));

            // An id per face is not something a vertex stream can carry.
            settings.staticChannels[0] = new ImportedStaticChannel("RegionId", ChannelSlot.TexCoord1);
            Assert.Throws<GeometryGenerationException>(() => host.SetGeneratorSettings(settings));

            ImportedModelGeneratorSettings changed = (ImportedModelGeneratorSettings)settings.Clone();
            Assert.That(changed.SameAs(settings), Is.True);
            changed.staticChannels[0] = new ImportedStaticChannel("TipWeight", ChannelSlot.TexCoord1);
            Assert.That(changed.SameAs(settings), Is.False, "Changing the channels changes the mesh.");
        }

        [Test]
        public void ChannelEffects_RunOnAnImportedPathModel()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            ReactiveModelAsset asset = Load(ModelFixtures.CoralAssetPath);
            ImportedAttribute distance = Attribute(asset, "DistanceFromRoot");
            ImportedModelGeneratorSettings settings = new(asset);
            settings.staticChannels.Add(new ImportedStaticChannel("TipWeight", ChannelSlot.TexCoord1));
            ProceduralMeshRenderer host = NewHost("Glowing Coral");
            host.SetDynamicChannels(new[]
            {
                new ChannelDeclaration("Glow", ChannelSlot.Color, 0, 3),
                new ChannelDeclaration("Motion", ChannelSlot.Color, 3, 1)
            });
            host.SetGeneratorSettings(settings);
            Assert.That(host.GenerationError, Is.Null);
            Assert.That(host.PathDeformation, Is.Not.Null);
            Mesh mesh = host.Resource.Mesh;
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.TexCoord1), Is.EqualTo(2));
            Assert.That(mesh.GetVertexAttributeStream(VertexAttribute.Color), Is.EqualTo(3));

            AttributeBandChannelEffect band = host.gameObject.AddComponent<AttributeBandChannelEffect>();
            band.Channel = "Glow";
            band.Attribute = "DistanceFromRoot";
            band.Position = 0.5f;
            band.Width = 0.2f;
            band.Loop = false;
            band.Value = new Vector4(1f, 0.5f, 0f, 0f);
            PathSampleChannelEffect motion = host.gameObject.AddComponent<PathSampleChannelEffect>();
            motion.Channel = "Motion";
            motion.Maximum = 10f;
            PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
            offset.Offset = new Vector3(0.3f, 0f, 0f);
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems, Is.Empty);

            host.StepPathDeformation(1f / 60f);
            host.StepChannels(0f);

            int points = host.VertexCount;
            float[] stream = Read(host.Resource.DynamicChannels, points * 4);
            float range = distance.maximum - distance.minimum;
            float[] sampleMotion = SampleDisplacements(host);
            ImportedPathSet paths = asset.Content.paths;
            float brightest = 0f, largestMotion = 0f;
            for (int point = 0; point < points; point++)
            {
                float value = Mathf.Clamp01((distance.values[point] - distance.minimum) / range);
                float t = Mathf.Clamp01(Mathf.Abs(value - 0.5f) / 0.2f);
                float expected = 1f - t * t * (3f - 2f * t);
                Assert.That(stream[point * 4], Is.EqualTo(expected).Within(1e-4f), $"Glow red {point}");
                Assert.That(stream[point * 4 + 1], Is.EqualTo(expected * 0.5f).Within(1e-4f), $"Glow green {point}");
                Assert.That(stream[point * 4 + 2], Is.Zero);

                // The value of each sample, carried by the same weights as the position.
                float carried = 0f;
                for (int slot = 0; slot < 4; slot++)
                    carried += sampleMotion[paths.skinIndices[point * 4 + slot]] * paths.skinWeights[point][slot];
                Assert.That(stream[point * 4 + 3], Is.EqualTo(carried).Within(1e-4f), $"Motion {point}");
                brightest = Mathf.Max(brightest, stream[point * 4]);
                largestMotion = Mathf.Max(largestMotion, stream[point * 4 + 3]);
            }
            Assert.That(brightest, Is.GreaterThan(0.95f), "Some point sits on the band.");
            Assert.That(largestMotion, Is.GreaterThan(0.2f), "The tips moved by about the offset.");
            Assert.That(sampleMotion[0], Is.LessThan(1e-4f), "The root sample is held.");
        }

        private static float[] SampleDisplacements(ProceduralMeshRenderer host)
        {
            Vector3[] rest = host.PathData.Positions;
            Vector3[] live = host.CaptureLivePathPositions();
            float[] moved = new float[rest.Length];
            for (int sample = 0; sample < rest.Length; sample++)
                moved[sample] = Vector3.Distance(live[sample], rest[sample]);
            return moved;
        }
    }
}
