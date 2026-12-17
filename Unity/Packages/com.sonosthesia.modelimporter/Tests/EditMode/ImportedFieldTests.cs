using NUnit.Framework;
using Sonosthesia.ProcGeo;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Fields baked in Blender by Geometry Nodes groups (phase 2, M8): the fixture arch
    /// imports with its attributes, their kinds and their measured ranges.
    /// </summary>
    public sealed class ImportedFieldTests
    {
        private static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            Assert.That(asset, Is.Not.Null, $"The .rglb importer did not produce an asset for {path}.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset;
        }

        private static float[] Scalars(ReactiveModelContent content, string id)
        {
            Assert.That(content.TryFindAttribute(id, out ImportedAttribute attribute), Is.True, id);
            Assert.That((attribute.domain, attribute.format), Is.EqualTo((AttributeDomain.Vertex, AttributeFormat.Float)), id);
            return (float[])attribute.CreateArray();
        }

        [Test]
        public void FieldsFixture_ImportsItsFieldsWithTheirRanges()
        {
            ReactiveModelContent content = Load(ModelFixtures.FieldsAssetPath).Content;
            Assert.That(content.PointCount, Is.EqualTo(138), "Seventeen rings of eight around and the two foot centres.");

            float[] distance = Scalars(content, "SurfaceDistance");
            content.TryFindAttribute("SurfaceDistance", out ImportedAttribute distanceAttribute);
            Assert.That(distanceAttribute.unit, Is.EqualTo("metres"));
            Assert.That(distanceAttribute.hasRange, Is.True, "The recipe declares the measured range.");
            Assert.That(distanceAttribute.minimum, Is.Zero);
            Assert.That(Mathf.Max(distance), Is.EqualTo(distanceAttribute.maximum).Within(1e-5f));
            // Up a leg, over a half circle of radius 0.3 hugged on its inside, and down.
            Assert.That(distanceAttribute.maximum, Is.InRange(0.6f + 0.2f * Mathf.PI, 1.2f + 0.4f * Mathf.PI));

            float[] arrival = Scalars(content, "ArrivalTime");
            Assert.That(Mathf.Min(arrival), Is.Zero.Within(1e-6f));
            Assert.That(Mathf.Max(arrival), Is.EqualTo(1f).Within(1e-6f));

            float[] thickness = Scalars(content, "Thickness");
            content.TryFindAttribute("Thickness", out ImportedAttribute thicknessAttribute);
            Assert.That(thicknessAttribute.minimum, Is.GreaterThan(0f).And.LessThanOrEqualTo(0.2f + 1e-3f));

            Assert.That(content.TryFindAttribute("FlowDirection", out ImportedAttribute flowAttribute), Is.True);
            Assert.That(flowAttribute.kind, Is.EqualTo("direction"));
            Vector3[] flow = (Vector3[])flowAttribute.CreateArray();
            int checkedPoints = 0;
            for (int point = 0; point < content.PointCount; point++)
            {
                Assert.That(flow[point].magnitude, Is.EqualTo(1f).Within(1e-4f), $"Unit flow at {point}");
                // Low on the first leg the surface rises straight up: Blender's +Z is Unity's +Y.
                if (distance[point] > 0.05f && distance[point] < 0.4f)
                {
                    Assert.That(flow[point].y, Is.GreaterThan(0.99f), $"Flow at {point}");
                    Assert.That(thickness[point], Is.EqualTo(0.2f).Within(0.004f), $"Thickness at {point}");
                    checkedPoints++;
                }
            }
            Assert.That(checkedPoints, Is.GreaterThanOrEqualTo(16));
        }

        [Test]
        public void DemoModels_ImportWithTheirFields()
        {
            ReactiveModelContent horseshoe = Load("Assets/Models/Horseshoe.rglb").Content;
            foreach (string id in new[] { "SurfaceDistance", "ArrivalTime", "FlowDirection", "Thickness" })
                Assert.That(horseshoe.TryFindAttribute(id, out _), Is.True, id);
            ReactiveModelContent finned = Load("Assets/Models/Finned.rglb").Content;
            float[] thickness = Scalars(finned, "Thickness");
            Scalars(finned, "Sharpness");
            Assert.That(Mathf.Min(thickness), Is.LessThan(0.04f), "The fins are thin.");
            Assert.That(Mathf.Max(thickness), Is.GreaterThan(0.7f), "The body is not.");
        }
    }
}
