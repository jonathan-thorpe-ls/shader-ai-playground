using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Looks that follow motion on an imported model (phase 2, M9b): a wave channel effect in
    /// phase with the wave deformer it follows, and a front shared by a deformer, a coverage
    /// and rim channel and a trail through one weight source (the frost use case).
    /// </summary>
    public sealed class ImportedFieldLookTests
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

        private ProceduralMeshRenderer Host(ReactiveModelAsset asset, params ChannelDeclaration[] channels)
        {
            GameObject hostObject = new("Field Look Host");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetDynamicChannels(channels);
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(asset) { useSurface = true });
            Assert.That(host.GenerationError, Is.Null);
            return host;
        }

        /// <summary>How far each point has moved along its rest normal.</summary>
        private static float[] Along(ProceduralMeshRenderer host, ReactiveModelContent content)
        {
            float[] live = new float[host.VertexCount * 6];
            host.Resource.Live.DynamicVertices.GetData(live);
            float[] along = new float[host.VertexCount];
            for (int point = 0; point < along.Length; point++)
            {
                Vector3 moved = new Vector3(live[point * 6], live[point * 6 + 1], live[point * 6 + 2]) -
                                content.positions[point];
                along[point] = Vector3.Dot(moved, content.normals[point]);
            }
            return along;
        }

        private static float[] Channels(ProceduralMeshRenderer host, out int stride)
        {
            stride = host.ChannelLayout.DynamicStride / sizeof(float);
            float[] stream = new float[host.VertexCount * stride];
            host.Resource.DynamicChannels.GetData(stream);
            return stream;
        }

        private static int Offset(ProceduralMeshRenderer host, string channel)
        {
            Assert.That(host.ChannelLayout.TryFind(channel, out ChannelDescriptor descriptor), Is.True, channel);
            return host.ChannelLayout.Offset(descriptor) / sizeof(float);
        }

        [Test]
        public void WaveEffect_FollowingTheWaveDeformer_GlowsWhereTheSurfaceIsPushedOut()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset fields = Load(ModelFixtures.FieldsAssetPath);
            ProceduralMeshRenderer host = Host(fields, new ChannelDeclaration("Crest", ChannelSlot.Color, 0, 1));
            const float amplitude = 0.02f;
            VertexAttributeWaveDeformer wave = host.gameObject.AddComponent<VertexAttributeWaveDeformer>();
            wave.Amplitude = amplitude;
            wave.Cycles = 3f;
            wave.Speed = 0.5f;
            AttributeWaveChannelEffect crest = host.gameObject.AddComponent<AttributeWaveChannelEffect>();
            crest.Channel = "Crest";
            crest.Blend = ChannelBlend.Replace;
            // Its own cycles and speed differ: following the deformer replaces them.
            crest.Cycles = 7f;
            crest.Speed = -2f;
            crest.Follow = wave;
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems, Is.Empty);
            Assert.That(crest.Problem(host.Resource), Is.Null);

            for (int frame = 0; frame < 24; frame++)
            {
                host.StepSurfaceDeformation(Frame);
                host.StepChannels(Frame);
            }
            Assert.That(host.ChannelTime, Is.EqualTo(host.SurfaceDeformationTime).Within(1e-5f),
                "Both clocks advance together, so the crests stay on the wave.");

            float[] along = Along(host, fields.Content);
            float[] stream = Channels(host, out int stride);
            int offset = Offset(host, "Crest");
            float brightest = 0f, darkest = 1f;
            for (int point = 0; point < along.Length; point++)
            {
                float glow = stream[point * stride + offset];
                Assert.That(glow, Is.EqualTo(0.5f + 0.5f * along[point] / amplitude).Within(2e-3f), $"point {point}");
                brightest = Mathf.Max(brightest, glow);
                darkest = Mathf.Min(darkest, glow);
            }
            Assert.That(brightest, Is.GreaterThan(0.9f));
            Assert.That(darkest, Is.LessThan(0.1f));
        }

        [Test]
        public void Frost_OneWeightSourceMovesTheSurface_LightsItsCoverageAndRim_AndLeavesATrail()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ReactiveModelAsset fields = Load(ModelFixtures.FieldsAssetPath);
            ReactiveModelContent content = fields.Content;
            Assert.That(content.TryFindAttribute("ArrivalTime", out ImportedAttribute arrival), Is.True);
            ProceduralMeshRenderer host = Host(fields,
                new ChannelDeclaration("Frost", ChannelSlot.Color, 0, 2),
                new ChannelDeclaration("Afterglow", ChannelSlot.Color, 2, 1));

            AttributeWeightSource front = host.gameObject.AddComponent<AttributeWeightSource>();
            AttributeWeightSettings settings = AttributeWeightSettings.Default("ArrivalTime");
            settings.position = 0.2f;
            settings.speed = 0.6f;
            settings.width = 0.1f;
            front.Settings = settings;

            const float amount = 0.03f;
            VertexAttributeOffsetDeformer swell = host.gameObject.AddComponent<VertexAttributeOffsetDeformer>();
            swell.Amount = amount;
            swell.WeightSource = front;
            AttributeBandChannelEffect coat = host.gameObject.AddComponent<AttributeBandChannelEffect>();
            coat.Channel = "Frost";
            coat.Blend = ChannelBlend.Replace;
            coat.WeightSource = front;
            coat.Amplitude = 1f;
            TrailChannelEffect trail = host.gameObject.AddComponent<TrailChannelEffect>();
            trail.Channel = "Afterglow";
            trail.Blend = ChannelBlend.Replace;
            trail.SourceChannel = "Frost";
            trail.Decay = 0.5f;
            host.RefreshDeformers();
            Assert.That(host.ChannelProblems, Is.Empty);
            Assert.That(trail.SourceProblem(host.ChannelLayout), Is.Null);

            AttributeWeight reference = new();
            int stride = 0, coverage = Offset(host, "Frost"), afterglow = Offset(host, "Afterglow");
            float[] highest = new float[host.VertexCount];
            int behind = 0, ahead = 0;
            for (int frame = 0; frame < 30; frame++)
            {
                host.StepSurfaceDeformation(Frame);
                host.StepChannels(Frame);
                if (frame % 10 != 9)
                    continue;
                front.Configure(reference, host.ChannelTime);
                float[] along = Along(host, content);
                float[] stream = Channels(host, out stride);
                behind = ahead = 0;
                for (int point = 0; point < along.Length; point++)
                {
                    float weight = reference.Evaluate(arrival.values[point], arrival.minimum, arrival.maximum);
                    // The surface swells by the weight; the coat is the same weight, its rim the edge.
                    Assert.That(along[point], Is.EqualTo(amount * weight).Within(1e-4f), $"swell {point}");
                    Assert.That(stream[point * stride + coverage], Is.EqualTo(weight).Within(1e-4f), $"coat {point}");
                    float a = Mathf.Clamp01((arrival.values[point] - arrival.minimum) /
                                            Mathf.Max(arrival.maximum - arrival.minimum, 1e-6f));
                    Assert.That(stream[point * stride + coverage + 1], Is.EqualTo(reference.RimAt(a)).Within(1e-4f),
                        $"rim {point}");
                    // The trail holds the brightest the coat has been, decayed: never below the coat.
                    highest[point] = Mathf.Max(highest[point], weight);
                    Assert.That(stream[point * stride + afterglow],
                        Is.GreaterThanOrEqualTo(stream[point * stride + coverage] - 1e-4f)
                            .And.LessThanOrEqualTo(highest[point] + 1e-4f), $"trail {point}");
                    if (weight > 0.999f) behind++;
                    if (weight < 0.001f) ahead++;
                }
            }
            Assert.That(behind, Is.GreaterThan(0), "The front has passed some points.");
            Assert.That(ahead, Is.GreaterThan(0), "Some points are still ahead of it.");
        }
    }
}
