using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Shapes (model importer phase 2, M13): the data's checks, and the shape pass on the
    /// surface stage of a tetrahedron. The imported models' cases (a shape under a bent skin,
    /// masks, bounds) are in the model importer's <c>ImportedShapeStageTests</c>.
    /// </summary>
    public sealed class ShapeStageTests
    {
        private const float Tolerance = 1e-5f;

        private static GeometryResource Tetrahedron()
        {
            TestTetrahedron generator = new();
            GeometryResource resource = new(generator.Plan());
            TestTetrahedron.Upload(generator, resource);
            return resource;
        }

        // Up: every corner up by 0.1. Pinch: the first corner towards the centre by a third.
        private static ShapeSetData TwoShapes()
        {
            Vector3[] deltas = new Vector3[8];
            for (int i = 0; i < 4; i++)
                deltas[i] = new Vector3(0f, 0.1f, 0f);
            deltas[4] = -TestTetrahedron.Positions[0] / 3f;
            return new ShapeSetData(new[] { "Up", "Pinch" }, deltas, 4);
        }

        [Test]
        public void Data_MeasuresAndRejects()
        {
            ShapeSetData shapes = TwoShapes();
            Assert.That(shapes.Count, Is.EqualTo(2));
            Assert.That(shapes.Find("Pinch"), Is.EqualTo(1));
            Assert.That(shapes.Find("Missing"), Is.EqualTo(-1));
            Assert.That(shapes.Moving, Is.EqualTo(new[] { 4, 1 }).AsCollection);
            Assert.That(shapes.Largest[0], Is.EqualTo(0.1f).Within(Tolerance));
            Assert.That(shapes.Largest[1], Is.EqualTo(TestTetrahedron.Positions[0].magnitude / 3f).Within(Tolerance));
            Assert.That(shapes.DescribeNames(), Is.EqualTo("Up and Pinch"));

            Assert.Throws<ArgumentException>(() => new ShapeSetData(new[] { "A" }, new Vector3[3], 4));
            Assert.Throws<ArgumentException>(() => new ShapeSetData(new[] { "A", "A" }, new Vector3[8], 4));
            Assert.Throws<ArgumentException>(() => new ShapeSetData(new[] { "" }, new Vector3[4], 4));
            Vector3[] broken = new Vector3[4];
            broken[2] = new Vector3(float.NaN, 0f, 0f);
            Assert.Throws<ArgumentException>(() => new ShapeSetData(new[] { "A" }, broken, 4));
        }

        [Test]
        public void SurfaceStage_AddsWeightedShapes_BeforeTheDeformers()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Tetrahedron();
            using SurfaceDeformationPipeline pipeline = new(resource, SurfaceDeformationSettings.Default, TwoShapes());
            ShapeStage shapes = pipeline.Shapes;
            Assert.That(shapes, Is.Not.Null);

            shapes.ClearLayers();
            Assert.That(shapes.AddLayer(0, 0.5f), Is.True);
            Assert.That(shapes.AddLayer(1, 1f), Is.True);
            Assert.That(shapes.AddLayer(1, 0f), Is.False, "A weight of zero adds nothing.");
            pipeline.Execute(Array.Empty<IVertexDeformer>(), 1f / 60f, 0f);
            Assert.That(shapes.DispatchCount, Is.EqualTo(2));
            Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(3), "Shapes take the deformers' path through the stage.");
            Assert.That(shapes.Reach, Is.EqualTo(0.05f + TestTetrahedron.Positions[0].magnitude / 3f).Within(Tolerance));

            TestTetrahedron.ReadLive(resource, out Vector3[] positions, out _);
            for (int i = 0; i < 4; i++)
            {
                Vector3 expected = TestTetrahedron.Positions[i] + new Vector3(0f, 0.05f, 0f);
                if (i == 0)
                    expected -= TestTetrahedron.Positions[0] / 3f;
                Assert.That(Vector3.Distance(positions[i], expected), Is.LessThan(Tolerance), $"Vertex {i}");
            }

            // A uniform mask with amount 0 adds no layer; a reset returns the rest surface.
            AttributeWeight off = new() { Amount = 0f };
            shapes.ClearLayers();
            Assert.That(shapes.AddLayer(0, 1f, off), Is.False);
            pipeline.Reset();
            Assert.That(shapes.Active, Is.False);
            Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(1));
            TestTetrahedron.ReadLive(resource, out positions, out _);
            for (int i = 0; i < 4; i++)
                Assert.That(Vector3.Distance(positions[i], TestTetrahedron.Positions[i]), Is.LessThan(Tolerance));
        }

        [Test]
        public void ShapesThatDoNotMatchTheGeometry_AreRefused()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Tetrahedron();
            ShapeSetData wrong = new(new[] { "A" }, new Vector3[5], 5);
            Assert.Throws<ArgumentException>(() =>
                new SurfaceDeformationPipeline(resource, SurfaceDeformationSettings.Default, wrong).Dispose());
        }
    }
}
