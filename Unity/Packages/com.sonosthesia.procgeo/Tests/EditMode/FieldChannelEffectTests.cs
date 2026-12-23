using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The channel effects of model importer phase 2 (M9b): the wave and noise effects
    /// against their CPU twins, the trail over several frames, across a skipped update and
    /// after a new geometry, the order in which reading effects run, and allocation.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class FieldChannelEffectTests
    {
        private static readonly float[] Values = { 0f, 0.3f, 0.6f, 1f };
        private static readonly AttributeId FieldId = new("Field");

        private static GeometryResource Geometry(params ChannelDescriptor[] channels)
        {
            TestTetrahedron generator = new(data => data.AddVertexAttribute(FieldId, Values));
            GeometryResource resource = new(generator.Plan().WithChannels(new ChannelLayout(channels)));
            TestTetrahedron.Upload(generator, resource);
            return resource;
        }

        private static ChannelDescriptor Dynamic(string name, int component, int width = 1) =>
            new(name, ChannelSlot.Color, component, width, ChannelRate.Dynamic);

        private static float[] Read(GeometryResource resource)
        {
            float[] stream = new float[4 * 4];
            resource.DynamicChannels.GetData(stream);
            return stream;
        }

        private static void Front(AttributeWeight weight)
        {
            weight.Shape = AttributeWeightShape.Front;
            weight.Attribute = FieldId;
            weight.Minimum = 0f;
            weight.Maximum = 1f;
            weight.Position = 0.7f;
            weight.Width = 0.3f;
            weight.Amount = 1f;
        }

        [Test]
        public void WaveEffect_MatchesItsCpuTwin_AndIsInPhaseWithTheWaveDeformer()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry(Dynamic("Glow", 0));
            using ChannelPipeline pipeline = new(resource);
            AttributeWaveChannelOperation wave = new()
            {
                Channel = "Glow", Blend = ChannelBlend.Replace, Amplitude = 2f, Cycles = 1.5f, Speed = 0.4f,
                Sharpness = 3f, PhaseAttribute = FieldId, PhaseMinimum = 0f, PhaseMaximum = 1f
            };
            Front(wave.Weight);

            foreach (float time in new[] { 0f, 0.3f, 1.7f })
            {
                pipeline.Execute(new IChannelEffect[] { wave }, null, 0f, time);
                float[] stream = Read(resource);
                for (int vertex = 0; vertex < 4; vertex++)
                {
                    float expected = wave.Evaluate(Values[vertex], 0f, 1f, time) * wave.WeightAt(Values[vertex], 0f, 1f);
                    Assert.That(stream[vertex * 4], Is.EqualTo(expected).Within(1e-5f), $"Vertex {vertex} at {time} s");
                }
            }

            // With a sharpness of 1, the glow is the deformer's offset moved into 0 to 1: brightest
            // where the surface is pushed furthest out.
            VertexAttributeWaveOperation deformer = new() { Amplitude = 1f, Cycles = 1.5f, Speed = 0.4f };
            wave.Amplitude = 1f;
            wave.Sharpness = 1f;
            for (float value = 0f; value <= 1f; value += 0.05f)
                Assert.That(wave.Evaluate(value, 0f, 1f, 0.9f),
                    Is.EqualTo(0.5f + 0.5f * deformer.Evaluate(value, 0f, 1f, 0.9f)).Within(1e-5f));

            // Without its phase attribute the wave writes nothing and says why.
            wave.PhaseAttribute = new AttributeId("Missing");
            Assert.That(wave.PhaseProblem(resource), Does.Contain("Missing"));
            pipeline.Execute(new IChannelEffect[] { wave }, null, 0f, 0.5f);
            float[] silent = Read(resource);
            for (int vertex = 0; vertex < 4; vertex++)
                Assert.That(silent[vertex * 4], Is.Zero);
        }

        [Test]
        public void NoiseEffect_MatchesItsCpuTwin_AboveItsThreshold()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry(Dynamic("Shimmer", 0));
            using ChannelPipeline pipeline = new(resource);
            Vector3[] rest = new Vector3[4];
            resource.Attributes.Require(AttributeIds.RestPosition).Buffer.GetData(rest);
            AttributeNoiseChannelOperation noise = new()
            {
                Channel = "Shimmer", Blend = ChannelBlend.Replace, Amplitude = 1.5f, Frequency = 3f, Speed = 0.7f, Seed = 5
            };
            noise.Weight.Shape = AttributeWeightShape.Ramp;
            noise.Weight.Attribute = FieldId;
            noise.Weight.Minimum = 0f;
            noise.Weight.Maximum = 1f;
            noise.Weight.Invert = true;

            foreach (float threshold in new[] { 0f, 0.6f })
            foreach (float time in new[] { 0f, 0.45f, 2.2f })
            {
                noise.Threshold = threshold;
                pipeline.Execute(new IChannelEffect[] { noise }, null, 0f, time);
                float[] stream = Read(resource);
                for (int vertex = 0; vertex < 4; vertex++)
                {
                    float expected = noise.Evaluate(rest[vertex], time) * noise.WeightAt(Values[vertex], 0f, 1f);
                    Assert.That(stream[vertex * 4], Is.EqualTo(expected).Within(1e-4f),
                        $"Vertex {vertex}, threshold {threshold}, {time} s");
                    Assert.That(stream[vertex * 4], Is.InRange(0f, 1.5f + 1e-4f));
                }
                Assert.That(stream[3 * 4], Is.Zero, "The inverted ramp is 0 at the field's maximum.");
            }

            // The CPU twin is smooth noise in -1 to 1, and a threshold darkens part of it.
            int dark = 0, samples = 0;
            for (int x = 0; x < 20; x++)
            for (int y = 0; y < 20; y++)
            {
                float value = ValueNoise.Sample(new Vector3(x * 0.37f, y * 0.29f, 0.5f), 5);
                Assert.That(value, Is.InRange(-1f, 1f));
                noise.Threshold = 0.6f;
                if (noise.Evaluate(new Vector3(x * 0.37f, y * 0.29f, 0.5f) / 3f, 0f) == 0f)
                    dark++;
                samples++;
            }
            Assert.That(dark, Is.GreaterThan(samples / 4).And.LessThan(samples), "A threshold of 0.6 darkens some, not all.");
        }

        [Test]
        public void Trail_KeepsTheLargerOfItsDecayedValueAndTheSource_AcrossFramesAndASkippedUpdate()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry(Dynamic("Pulse", 0), Dynamic("Afterglow", 1));
            using ChannelPipeline pipeline = new(resource);
            AttributeBandChannelOperation pulse = new()
            {
                Channel = "Pulse", Blend = ChannelBlend.Replace, Shape = AttributeWeightShape.Ramp,
                Attribute = FieldId, Minimum = 0f, Maximum = 1f
            };
            using TrailChannelOperation trail = new()
            {
                Channel = "Afterglow", Blend = ChannelBlend.Replace, SourceChannel = "Pulse", Decay = 0.2f, Gain = 1f
            };
            // The trail first: the pipeline still runs it after the pulse it reads.
            IChannelEffect[] effects = { trail, pulse };
            float[] kept = new float[4];
            float last = 0f;

            void Step(float time, float amplitude, float deltaTime, string label)
            {
                float elapsed = Mathf.Max(0f, time - last);
                last = Mathf.Max(last, time);
                pulse.Amplitude = amplitude;
                pipeline.Execute(effects, null, deltaTime, time);
                float[] stream = Read(resource);
                for (int vertex = 0; vertex < 4; vertex++)
                {
                    float source = pulse.Enabled ? amplitude * Values[vertex] : 0f;
                    kept[vertex] = Mathf.Max(kept[vertex] * Mathf.Pow(0.2f, elapsed), source);
                    Assert.That(stream[vertex * 4 + 1], Is.EqualTo(kept[vertex]).Within(1e-5f), $"{label}, vertex {vertex}");
                }
            }

            Step(0f, 1f, 0f, "Lit");
            Step(0.5f, 0f, 0.5f, "Half a second later, decayed");
            Step(1f, 0.3f, 0.5f, "A weaker pulse, kept where the trail has fallen below it");
            Assert.That(kept[3], Is.EqualTo(0.3f).Within(1e-6f));
            Step(1.25f, 0f, 0.25f, "Decaying again");

            // Updates skipped out of view: the clock ran on and the next update has no delta of its
            // own. The trail decays by all the time missed.
            pulse.Enabled = false;
            Step(4.25f, 0f, 0f, "After three seconds out of view");
            Assert.That(kept[3], Is.EqualTo(0.3f * Mathf.Pow(0.2f, 0.25f) * Mathf.Pow(0.2f, 3f)).Within(1e-6f));

            // A clock that runs backwards does not rewind the trail.
            float[] before = Read(resource);
            pipeline.Execute(effects, null, 0f, 2f);
            float[] after = Read(resource);
            for (int vertex = 0; vertex < 4; vertex++)
                Assert.That(after[vertex * 4 + 1], Is.EqualTo(before[vertex * 4 + 1]).Within(1e-7f));

            // A new geometry (a host reset) starts with an empty memory.
            using GeometryResource fresh = Geometry(Dynamic("Pulse", 0), Dynamic("Afterglow", 1));
            using ChannelPipeline freshPipeline = new(fresh);
            freshPipeline.Execute(effects, null, 0f, 5f);
            float[] empty = Read(fresh);
            for (int vertex = 0; vertex < 4; vertex++)
                Assert.That(empty[vertex * 4 + 1], Is.Zero);
        }

        [Test]
        public void Trail_ReportsASourceItCannotRead()
        {
            ChannelLayout layout = new(new[]
            {
                new ChannelDescriptor("Field", ChannelSlot.TexCoord1, 0, 1, ChannelRate.Static),
                Dynamic("Glow", 0)
            });
            TrailChannelOperation trail = new() { SourceChannel = "Glow" };
            Assert.That(trail.SourceProblem(layout), Is.Null);
            trail.SourceChannel = "Field";
            Assert.That(trail.SourceProblem(layout), Does.Contain("static"));
            trail.SourceChannel = "Nothing";
            Assert.That(trail.SourceProblem(layout), Does.Contain("does not declare"));
            trail.SourceChannel = "";
            Assert.That(trail.SourceProblem(layout), Does.Contain("names no source"));
            Assert.That(trail.Retain(0f), Is.EqualTo(1f));
            Assert.That(trail.Retain(2f), Is.EqualTo(0.04f).Within(1e-6f));
        }

        [Test]
        public void FieldChannelEffects_DoNotAllocatePerUpdate()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry(Dynamic("Glow", 0), Dynamic("Shimmer", 1), Dynamic("Afterglow", 2));
            using ChannelPipeline pipeline = new(resource);
            AttributeWaveChannelOperation wave = new() { Channel = "Glow", PhaseAttribute = FieldId };
            Front(wave.Weight);
            AttributeNoiseChannelOperation noise = new() { Channel = "Shimmer", Threshold = 0.3f };
            using TrailChannelOperation trail = new() { Channel = "Afterglow", SourceChannel = "Glow" };
            IChannelEffect[] effects = { wave, noise, trail };
            pipeline.Execute(effects, null, 1f / 60f, 0f);
            float time = 0f;
            long bytes = AllocationProbe.SteadyAllocation(() =>
            {
                for (int frame = 0; frame < 30; frame++)
                {
                    time += 1f / 60f;
                    wave.Weight.Position = time;
                    pipeline.Execute(effects, null, 1f / 60f, time);
                }
            });
            Assert.That(bytes, Is.Zero);
        }
    }
}
