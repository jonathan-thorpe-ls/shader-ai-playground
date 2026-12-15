using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class PathFramesTests
    {
        private static void AssertClose(Vector3 actual, Vector3 expected, string what, float tolerance = 1e-5f) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance),
                $"{what}: expected {expected:F4}, was {actual:F4}");

        private static void AssertOrthonormal(Vector3[] tangents, Vector3[] normals, Vector3[] binormals)
        {
            for (int sample = 0; sample < tangents.Length; sample++)
            {
                Assert.That(tangents[sample].magnitude, Is.EqualTo(1f).Within(1e-5f), $"tangent {sample}");
                Assert.That(normals[sample].magnitude, Is.EqualTo(1f).Within(1e-5f), $"normal {sample}");
                Assert.That(Vector3.Dot(tangents[sample], normals[sample]), Is.Zero.Within(1e-5f), $"sample {sample}");
                AssertClose(binormals[sample], Vector3.Cross(tangents[sample], normals[sample]), $"binormal {sample}");
            }
        }

        [Test]
        public void StraightPath_KeepsTheSeedNormal()
        {
            Vector3[] positions = { new(0f, 0f, 0f), new(1f, 0f, 0f), new(2f, 0f, 0f), new(3f, 0f, 0f) };
            Vector3[] tangents = new Vector3[4];
            Vector3[] normals = new Vector3[4];
            Vector3[] binormals = new Vector3[4];
            // The seed leans along the path; only its perpendicular part counts.
            PathFrames.Build(positions, 0, 4, false, new Vector3(0.5f, 1f, 0f), tangents, normals, binormals);
            for (int sample = 0; sample < 4; sample++)
            {
                AssertClose(tangents[sample], Vector3.right, $"tangent {sample}");
                AssertClose(normals[sample], Vector3.up, $"normal {sample}");
                AssertClose(binormals[sample], Vector3.forward, $"binormal {sample}");
            }
        }

        [Test]
        public void SeedAlongThePath_FallsBackToAFixedHelper()
        {
            Vector3[] positions = { Vector3.zero, Vector3.up, Vector3.up * 2f };
            Vector3[] tangents = new Vector3[3];
            Vector3[] normals = new Vector3[3];
            Vector3[] binormals = new Vector3[3];
            PathFrames.Build(positions, 0, 3, false, Vector3.up, tangents, normals, binormals);
            // The kernel's fallback for a vertical tangent: cross(tangent, right).
            AssertClose(normals[0], Vector3.Cross(Vector3.up, Vector3.right), "fallback normal");
            AssertOrthonormal(tangents, normals, binormals);
        }

        [Test]
        public void OpenCurve_UsesCentralDifferencesAndCarriesTheNormal()
        {
            const int count = 24;
            Vector3[] positions = new Vector3[count + 2];
            for (int sample = 0; sample < count; sample++)
            {
                float angle = sample * 0.3f;
                positions[sample + 1] = new Vector3(Mathf.Cos(angle), sample * 0.1f, Mathf.Sin(angle));
            }
            Vector3[] tangents = new Vector3[count + 2];
            Vector3[] normals = new Vector3[count + 2];
            Vector3[] binormals = new Vector3[count + 2];
            // A range inside larger arrays, as paths are packed in a path set.
            PathFrames.Build(positions, 1, count, false, Vector3.up, tangents, normals, binormals);

            Assert.That(tangents[0], Is.EqualTo(Vector3.zero), "Samples outside the range are untouched.");
            Assert.That(tangents[count + 1], Is.EqualTo(Vector3.zero));
            AssertClose(tangents[1], (positions[2] - positions[1]).normalized, "clamped start");
            AssertClose(tangents[5], (positions[6] - positions[4]).normalized, "central difference");
            AssertClose(tangents[count], (positions[count] - positions[count - 1]).normalized, "clamped end");
            for (int sample = 2; sample <= count; sample++)
            {
                Vector3 carried = Vector3.ProjectOnPlane(normals[sample - 1], tangents[sample]).normalized;
                AssertClose(normals[sample], carried, $"normal {sample}");
            }
            Vector3[] t = new Vector3[count];
            Vector3[] n = new Vector3[count];
            Vector3[] b = new Vector3[count];
            System.Array.Copy(tangents, 1, t, 0, count);
            System.Array.Copy(normals, 1, n, 0, count);
            System.Array.Copy(binormals, 1, b, 0, count);
            AssertOrthonormal(t, n, b);
        }

        [Test]
        public void ClosedLoop_HasNoSeamInItsNormals()
        {
            const int count = 32;
            Vector3[] positions = new Vector3[count];
            for (int sample = 0; sample < count; sample++)
            {
                // A loop that leaves its plane, so plain transport would not close.
                float angle = sample * Mathf.PI * 2f / count;
                positions[sample] = new Vector3(Mathf.Cos(angle), 0.4f * Mathf.Sin(2f * angle), Mathf.Sin(angle));
            }
            Vector3[] tangents = new Vector3[count];
            Vector3[] normals = new Vector3[count];
            Vector3[] binormals = new Vector3[count];
            PathFrames.Build(positions, 0, count, true, Vector3.up, tangents, normals, binormals);

            AssertOrthonormal(tangents, normals, binormals);
            AssertClose(tangents[0], (positions[1] - positions[count - 1]).normalized, "wrapped tangent");
            Vector3 carried = Vector3.ProjectOnPlane(normals[count - 1], tangents[0]).normalized;
            Assert.That(Vector3.Angle(carried, normals[0]), Is.LessThan(0.5f),
                "The last normal, carried to the first sample, meets the first normal.");
        }

        [Test]
        public void LineTubeGenerator_AgreesWithTheBuilder()
        {
            ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
            settings.uSegments = 12;
            PathGeometryData tube = new ParametricGeometryGenerator(ParametricGeometryType.LineTube, settings)
                .CreatePathGeometryData();
            int count = tube.Positions.Length;
            Vector3[] tangents = new Vector3[count];
            Vector3[] normals = new Vector3[count];
            Vector3[] binormals = new Vector3[count];
            PathFrames.Build(tube.Positions, 0, count, false, tube.Normals[0], tangents, normals, binormals);
            for (int sample = 0; sample < count; sample++)
            {
                AssertClose(tangents[sample], tube.Tangents[sample], $"tangent {sample}");
                AssertClose(normals[sample], tube.Normals[sample], $"normal {sample}");
                AssertClose(binormals[sample], tube.Binormals[sample], $"binormal {sample}");
            }
        }

        [Test]
        public void BadRanges_AreRejected()
        {
            Vector3[] three = new Vector3[3];
            Assert.Throws<System.ArgumentException>(
                () => PathFrames.Build(three, 0, 1, false, Vector3.up, three, three, three));
            Assert.Throws<System.ArgumentException>(
                () => PathFrames.Build(three, 2, 2, false, Vector3.up, three, three, three));
        }
    }
}
