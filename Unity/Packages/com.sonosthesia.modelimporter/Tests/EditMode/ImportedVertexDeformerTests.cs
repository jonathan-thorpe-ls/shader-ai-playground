using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// The attribute-weighted vertex deformers on imported models (phase 2, M9a): a wave
    /// whose phase is Blender's surface distance, a direction attribute that turns with a
    /// path-skinned surface, and Blender's surface distance against the framework's own
    /// graph distance.
    /// </summary>
    public sealed class ImportedVertexDeformerTests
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

        private static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            Assert.That(asset, Is.Not.Null, $"The .rglb importer did not produce an asset for {path}.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset;
        }

        private ProceduralMeshRenderer Host(ImportedModelGeneratorSettings settings)
        {
            GameObject hostObject = new("Vertex Deformer Host");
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

        private static Vector3[] Read(GraphicsBuffer buffer, int count)
        {
            Vector3[] values = new Vector3[count];
            buffer.GetData(values);
            return values;
        }

        [Test]
        public void Wave_OverSurfaceDistance_HasItsPhaseAtEveryPoint()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset fields = Load(ModelFixtures.FieldsAssetPath);
            ProceduralMeshRenderer host = Host(new ImportedModelGeneratorSettings(fields) { useSurface = true });
            VertexAttributeWaveDeformer wave = host.gameObject.AddComponent<VertexAttributeWaveDeformer>();
            wave.Amplitude = 0.02f;
            wave.Cycles = 3f;
            wave.Speed = 0.5f;
            Assert.That(wave.Problem(host.Resource), Is.Null);
            host.RefreshDeformers();
            host.StepSurfaceDeformation(0.4f);

            ReactiveModelContent content = fields.Content;
            Assert.That(content.TryFindAttribute("SurfaceDistance", out ImportedAttribute distance), Is.True);
            Assert.That(distance.hasRange, Is.True);
            float time = host.SurfaceDeformationTime;
            Vector3[] positions = LivePositions(host);
            for (int point = 0; point < positions.Length; point++)
            {
                float along = wave.WaveOperation.Evaluate(distance.values[point], distance.minimum, distance.maximum, time);
                Vector3 expected = content.positions[point] + along * content.normals[point];
                Assert.That(Vector3.Distance(positions[point], expected), Is.LessThan(1e-4f), $"point {point}");
            }
        }

        [Test]
        public void DirectionAttribute_TurnsWithAPathSkinnedSurface()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset tentacle = Load(ModelFixtures.TentacleAssetPath);
            ProceduralMeshRenderer host = Host(new ImportedModelGeneratorSettings(tentacle));
            Assert.That(host.PathDeformation, Is.Not.Null);
            PathBendDeformer bend = host.gameObject.AddComponent<PathBendDeformer>();
            bend.Angle = 70f;
            // Any field of vectors will do: the rest positions, as directions.
            const float amount = 0.01f;
            VertexAttributeOffsetDeformer offset = host.gameObject.AddComponent<VertexAttributeOffsetDeformer>();
            offset.Amount = amount;
            offset.Direction = VertexOffsetDirection.Attribute;
            offset.DirectionAttribute = AttributeIds.RestPosition.Value;
            offset.Weight = AttributeWeightSettings.Default(null, AttributeWeightShape.Uniform);
            Assert.That(offset.Problem(host.Resource), Is.Null);
            host.RefreshDeformers();
            for (int frame = 0; frame < 3; frame++)
                host.StepPathDeformation(1f / 60f);

            int count = host.VertexCount;
            Vector3[] offsets = Read(host.PathDeformation.Buffers.VertexOffsets, count);
            Vector3[] baseNormals = Read(host.PathDeformation.Buffers.BaseNormals, count);
            Vector3[] rest = tentacle.Content.positions;
            Vector3[] restNormals = tentacle.Content.normals;
            float turned = 0f;
            for (int point = 0; point < count; point++)
            {
                Vector3 authored = amount * rest[point];
                // The frames are orthonormal: the length is kept, and so is the part along the normal.
                Assert.That(offsets[point].magnitude, Is.EqualTo(authored.magnitude).Within(2e-5f), $"length {point}");
                Assert.That(Vector3.Dot(offsets[point], baseNormals[point].normalized),
                    Is.EqualTo(Vector3.Dot(authored, restNormals[point])).Within(2e-5f), $"normal part {point}");
                turned = Mathf.Max(turned, Vector3.Angle(offsets[point], authored));
            }
            Assert.That(turned, Is.GreaterThan(20f), "Where the tentacle bends, the direction turns with it.");
        }

        [Test]
        public void SurfaceDistance_IsBoundedByTheFrameworksGraphDistance()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset fields = Load(ModelFixtures.FieldsAssetPath);
            ReactiveModelContent content = fields.Content;
            Assert.That(content.TryFindAttribute("SurfaceDistance", out ImportedAttribute distance), Is.True);
            List<int> sources = new();
            for (int point = 0; point < content.PointCount; point++)
            {
                if (distance.values[point] < 1e-6f)
                    sources.Add(point);
            }
            Assert.That(sources, Is.Not.Empty, "The field starts somewhere.");

            float shortest = float.MaxValue, longest = 0f;
            foreach (Vector3Int triangle in content.triangles)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    float length = Vector3.Distance(content.positions[triangle[corner]],
                        content.positions[triangle[(corner + 1) % 3]]);
                    shortest = Mathf.Min(shortest, length);
                    longest = Mathf.Max(longest, length);
                }
            }

            ProceduralMeshRenderer host = Host(new ImportedModelGeneratorSettings(fields) { useSurface = true });
            using GraphDistanceOperator graph = new(sources);
            graph.Execute(host.Resource);
            float[] hops = new float[content.PointCount];
            host.Resource.Attributes.Require(AttributeIds.GraphDistance).Buffer.GetData(hops);
            // Shortest paths over the same edges: one counts edges, the other adds their lengths.
            for (int point = 0; point < hops.Length; point++)
            {
                Assert.That(distance.values[point], Is.GreaterThanOrEqualTo(hops[point] * shortest - 1e-4f), $"point {point}");
                Assert.That(distance.values[point], Is.LessThanOrEqualTo(hops[point] * longest + 1e-4f), $"point {point}");
            }
        }
    }
}
