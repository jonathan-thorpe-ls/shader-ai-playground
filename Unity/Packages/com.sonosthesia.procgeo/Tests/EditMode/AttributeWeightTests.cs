using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The shared attribute weight (model importer phase 2, §1.2): its shapes on the CPU,
    /// and the band effect's kernel against them, with the two-wide (weight, rim) output.
    /// </summary>
    public sealed class AttributeWeightTests
    {
        private static readonly float[] Values = { 0f, 0.25f, 0.5f, 1f };

        [Test]
        public void Shapes_FollowTheirDefinitions()
        {
            AttributeWeight weight = new() { Shape = AttributeWeightShape.Uniform, Amount = 0.5f };
            Assert.That(weight.Evaluate(123f, 0f, 1f), Is.EqualTo(0.5f));

            weight.Shape = AttributeWeightShape.Band;
            weight.Position = 0.5f;
            weight.Width = 0.25f;
            weight.Amount = 1f;
            Assert.That(weight.ShapeAt(0.5f), Is.EqualTo(1f));
            Assert.That(weight.ShapeAt(0.25f), Is.EqualTo(0f).Within(1e-6f), "At a width from the centre");
            Assert.That(weight.ShapeAt(0.375f), Is.EqualTo(0.5f).Within(1e-6f), "Half a width: smoothstep's middle");

            weight.Position = 1.05f;
            weight.Loop = true;
            Assert.That(weight.ShapeAt(0.05f), Is.EqualTo(1f).Within(1e-6f), "A looped band wraps");
            Assert.That(weight.ShapeAt(0.95f), Is.GreaterThan(0.5f), "and reaches round the end");

            weight.Shape = AttributeWeightShape.Front;
            weight.Loop = false;
            weight.Position = 0.5f;
            weight.Width = 0.2f;
            Assert.That(weight.ShapeAt(0.2f), Is.EqualTo(1f), "Behind the front");
            Assert.That(weight.ShapeAt(0.5f), Is.EqualTo(0f), "At the front");
            Assert.That(weight.ShapeAt(0.9f), Is.EqualTo(0f), "Ahead of it");
            Assert.That(weight.ShapeAt(0.4f), Is.EqualTo(0.5f).Within(1e-6f), "Half way through its edge");
            Assert.That(weight.RimAt(0.4f), Is.EqualTo(1f).Within(1e-6f), "The rim peaks half way through the edge");
            Assert.That(weight.RimAt(0.1f), Is.Zero);

            weight.Shape = AttributeWeightShape.Ramp;
            Assert.That(weight.ShapeAt(0.3f), Is.EqualTo(0.3f));
            weight.Invert = true;
            Assert.That(weight.ShapeAt(0.3f), Is.EqualTo(0.7f).Within(1e-6f));
            Assert.That(weight.RimAt(0.5f), Is.Zero, "A ramp has no edge");

            // Values are mapped by the range and clamped to it.
            weight.Invert = false;
            Assert.That(weight.Evaluate(15f, 10f, 20f), Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(weight.Evaluate(40f, 10f, 20f), Is.EqualTo(1f));
        }

        [Test]
        public void Settings_AdvanceThePositionWithTime()
        {
            AttributeWeightSettings settings = AttributeWeightSettings.Default("SurfaceDistance");
            settings.position = 0.1f;
            settings.speed = 0.5f;
            AttributeWeight weight = new();
            weight.Configure(settings, 2f);
            Assert.That(weight.Position, Is.EqualTo(1.1f).Within(1e-6f));
            Assert.That(weight.Shape, Is.EqualTo(AttributeWeightShape.Front));
            Assert.That(weight.Attribute.Value, Is.EqualTo("SurfaceDistance"));
            AttributeId first = weight.Attribute;
            weight.Configure(settings, 3f);
            Assert.That(weight.Attribute, Is.EqualTo(first), "The id is kept while the name is unchanged.");
        }

        [Test]
        public void Source_ExposesItsSlots_AndOverridesItsSettings()
        {
            GameObject owner = new("Weight Source");
            try
            {
                AttributeWeightSource source = owner.AddComponent<AttributeWeightSource>();
                Assert.That(source.Parameters.Count, Is.EqualTo(4));
                Assert.That(source.Parameters[0].Name, Is.EqualTo("procgeo.attributeWeight.position"));
                Assert.That(source.Parameters[1].Name, Is.EqualTo("procgeo.attributeWeight.width"));
                Assert.That(source.Parameters[2].Name, Is.EqualTo("procgeo.attributeWeight.speed"));
                Assert.That(source.Parameters[3].Name, Is.EqualTo("procgeo.attributeWeight.amount"));

                source.Attribute = "SurfaceDistance";
                source.Shape = AttributeWeightShape.Band;
                source.Position = 0.2f;
                source.SetFloat(0, 0.6f);
                source.SetFloat(2, 0.1f);
                source.SetFloat(3, 0.5f);
                AttributeWeight weight = new();
                source.Configure(weight, 2f);
                Assert.That(weight.Shape, Is.EqualTo(AttributeWeightShape.Band));
                Assert.That(weight.Attribute.Value, Is.EqualTo("SurfaceDistance"));
                Assert.That(weight.Position, Is.EqualTo(0.8f).Within(1e-6f), "Controlled position plus speed × time");
                Assert.That(weight.Amount, Is.EqualTo(0.5f));
                source.ClearOverrides();
                source.Configure(weight, 2f);
                Assert.That(weight.Position, Is.EqualTo(0.2f).Within(1e-6f));
                Assert.That(weight.Amount, Is.EqualTo(1f));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void ShapeValues_MatchRegionWeightShape()
        {
            // Region deformers serialized their shape as RegionWeightShape: the numbers must agree.
            Assert.That((int)AttributeWeightShape.Uniform, Is.EqualTo((int)RegionWeightShape.Uniform));
            Assert.That((int)AttributeWeightShape.Band, Is.EqualTo((int)RegionWeightShape.Band));
            Assert.That((int)AttributeWeightShape.Front, Is.EqualTo((int)RegionWeightShape.Front));
        }

        [Test]
        public void BandEffect_WritesEveryShape_AndARimOnATwoWideChannel()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            TestTetrahedron generator = new(data => data.AddVertexAttribute(new AttributeId("Field"), Values));
            GeometryLayout layout = generator.Plan().WithChannels(new ChannelLayout(new[]
            {
                new ChannelDescriptor("Reach", ChannelSlot.Color, 0, 2, ChannelRate.Dynamic),
                new ChannelDescriptor("Level", ChannelSlot.Color, 2, 1, ChannelRate.Dynamic)
            }));
            using GeometryResource resource = new(layout);
            TestTetrahedron.Upload(generator, resource);
            Assert.That(resource.Neutral, Is.Not.Null);
            using ChannelPipeline pipeline = new(resource);

            AttributeBandChannelOperation front = new()
            {
                Channel = "Reach",
                Shape = AttributeWeightShape.Front,
                Attribute = new AttributeId("Field"),
                Minimum = 0f,
                Maximum = 1f,
                Centre = 0.5f,
                Width = 0.5f,
                Amplitude = 1f,
                Blend = ChannelBlend.Replace
            };
            AttributeBandChannelOperation ramp = new()
            {
                Channel = "Level",
                Shape = AttributeWeightShape.Ramp,
                Attribute = new AttributeId("Field"),
                Minimum = 0f,
                Maximum = 1f,
                Invert = true,
                Amplitude = 2f,
                Blend = ChannelBlend.Replace
            };
            pipeline.Execute(new IChannelEffect[] { front, ramp }, null, 0f, 0f);

            AttributeWeight reference = new()
            {
                Shape = AttributeWeightShape.Front, Position = 0.5f, Width = 0.5f, Amount = 1f
            };
            float[] stream = new float[4 * 4];
            resource.DynamicChannels.GetData(stream);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                float a = Values[vertex];
                Assert.That(stream[vertex * 4], Is.EqualTo(reference.ShapeAt(a)).Within(1e-5f), $"Weight {vertex}");
                Assert.That(stream[vertex * 4 + 1], Is.EqualTo(reference.RimAt(a)).Within(1e-5f), $"Rim {vertex}");
                Assert.That(stream[vertex * 4 + 2], Is.EqualTo(2f * (1f - a)).Within(1e-5f), $"Ramp {vertex}");
            }
            Assert.That(stream[1 * 4 + 1], Is.EqualTo(1f).Within(1e-5f), "0.25 is half way through the front's edge.");

            // Uniform reads no attribute: the neutral buffer is bound in its place.
            front.Shape = AttributeWeightShape.Uniform;
            front.Attribute = default;
            front.Amplitude = 0.75f;
            pipeline.Execute(new IChannelEffect[] { front }, null, 0f, 0f);
            resource.DynamicChannels.GetData(stream);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                Assert.That(stream[vertex * 4], Is.EqualTo(0.75f).Within(1e-6f));
                Assert.That(stream[vertex * 4 + 1], Is.Zero, "Uniform has no rim.");
            }
        }

        [Test]
        public void Problem_SaysWhyTheWeightIsZero()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            TestTetrahedron generator = new(data => data.AddVertexAttribute(new AttributeId("Field"), Values));
            using GeometryResource resource = new(generator.Plan());
            TestTetrahedron.Upload(generator, resource);
            AttributeWeight weight = new() { Shape = AttributeWeightShape.Band };
            weight.SetAttribute("Field");
            Assert.That(weight.Problem(resource, AttributeDomain.Vertex), Is.Null);
            Assert.That(weight.Problem(resource, AttributeDomain.Region), Does.Contain("per-region scalar"));
            weight.SetAttribute("Missing");
            Assert.That(weight.Problem(resource, AttributeDomain.Vertex), Does.Contain("no attribute 'Missing'"));
            weight.SetAttribute(AttributeIds.RestPosition.Value);
            Assert.That(weight.Problem(resource, AttributeDomain.Vertex), Does.Contain("Float3"));
            weight.Shape = AttributeWeightShape.Uniform;
            Assert.That(weight.Problem(resource, AttributeDomain.Vertex), Is.Null);
        }
    }
}
