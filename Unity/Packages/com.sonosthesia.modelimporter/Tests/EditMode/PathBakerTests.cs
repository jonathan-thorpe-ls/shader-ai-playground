using System.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    public sealed class PathBakerTests
    {
        private static readonly int[] FirstRender = { 0, 1, 2 };

        private static void AssertClose(Vector3 actual, Vector3 expected, string what, float tolerance = 1e-5f) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance),
                $"{what}: expected {expected:F4}, was {actual:F4}");

        private static void AssertHalves(Vector4 weights) =>
            Assert.That(Vector4.Distance(weights, new Vector4(0.5f, 0.5f, 0f, 0f)), Is.LessThan(1e-5f),
                $"weights were {weights:F6}");

        [Test]
        public void NamedChains_BecomeATrunkAndAnAttachedBranch()
        {
            PathBaker.Result baked = PathBaker.Bake(
                ModelFixtures.Skeleton(), ModelFixtures.SkeletonPoints(), FirstRender, 1);
            ImportedPathSet paths = baked.Paths;

            Assert.That(paths.pathNames, Is.EqualTo(new[] { "trunk", "side" }));
            Assert.That(paths.pathSampleOffsets, Is.EqualTo(new[] { 0, 4 }));
            Assert.That(paths.pathSampleCounts, Is.EqualTo(new[] { 4, 3 }));
            Assert.That(paths.pathParents, Is.EqualTo(new[] { -1, 0 }));
            Assert.That(paths.pathParentSamples, Is.EqualTo(new[] { -1, 2 }),
                "The trunk carries on through the junction; the branch attaches inside it.");
            Assert.That(paths.pathDepths, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(baked.Depth, Is.EqualTo(1));
            Assert.That(paths.pathRestLengths, Is.EqualTo(new[] { 3f, 1f }).Within(1e-5f));

            Vector3[] expected =
            {
                new(0f, 0f, 0f), new(0f, 1f, 0f), new(0f, 2f, 0f), new(0f, 3f, 0f),
                // The branch starts on the trunk and runs towards Unity +X.
                new(0f, 2f, 0f), new(0.5f, 2f, 0f), new(1f, 2f, 0f)
            };
            for (int sample = 0; sample < expected.Length; sample++)
                AssertClose(paths.samplePositions[sample], expected[sample], $"sample {sample}");
            Assert.That(paths.sampleDistances, Is.EqualTo(new[] { 0f, 1f, 2f, 3f, 0f, 0.5f, 1f }).Within(1e-5f));
            Assert.That(paths.sampleResponses.Take(4), Is.EqualTo(new[] { 0f, 0.25f, 0.5f, 1f }).Within(1e-6f));
            Assert.That(paths.sampleResponses.Skip(5), Is.EqualTo(new[] { 0.75f, 1f }).Within(1e-6f));

            // Frames: tangent along the path, normal from the first bone's roll
            // (its local Z), binormal completing the pipeline's left-handed frame.
            AssertClose(paths.sampleTangents[1], Vector3.up, "trunk tangent");
            AssertClose(paths.sampleNormals[1], Vector3.forward, "trunk normal");
            AssertClose(paths.sampleBinormals[1], Vector3.right, "trunk binormal");
            AssertClose(paths.sampleTangents[5], Vector3.right, "branch tangent");
            AssertClose(paths.sampleNormals[5], Vector3.forward, "branch normal");

            // The pipeline accepts the layout as it is.
            PathSetData data = paths.CreatePathSet(PathFlags.Inextensible);
            Assert.That((data.PathCount, data.SampleCount, data.MaximumDepth), Is.EqualTo((2, 7, 1)));
            Assert.That(data.Paths[1].Inextensible, Is.True);
        }

        [Test]
        public void BoneWeights_BecomeSampleWeights()
        {
            ImportedPathSet paths = PathBaker.Bake(
                ModelFixtures.Skeleton(), ModelFixtures.SkeletonPoints(), FirstRender, 1).Paths;

            // Half way up the first trunk bone: its two end samples, equally.
            Assert.That(paths.skinIndices.Take(2), Is.EquivalentTo(new[] { 0, 1 }));
            AssertHalves(paths.skinWeights[0]);
            // Half way along the last branch bone.
            Assert.That(paths.skinIndices.Skip(4).Take(2), Is.EquivalentTo(new[] { 5, 6 }));
            AssertHalves(paths.skinWeights[1]);
            // At the junction, weighted half to the trunk and half to the branch: all of it
            // lands on the trunk's sample. The branch's own first sample (4) is in the same
            // place but turns with the branch, and would shear the trunk.
            Assert.That(paths.skinIndices[8], Is.EqualTo(2));
            Assert.That(paths.skinWeights[2].x, Is.EqualTo(1f).Within(1e-5f));

            // Unused slots carry no weight and stay inside the sample range.
            Assert.That(paths.skinIndices.All(index => index >= 0 && index < paths.SampleCount), Is.True);

            Vector3[] points = ModelFixtures.SkeletonPoints();
            Vector3[] normals = { Vector3.right, Vector3.up, Vector3.forward };
            PathSkinningData skinning = paths.CreateSkinning(points, normals);
            for (int point = 0; point < points.Length; point++)
            {
                SkinBindingData.BlendRestFrame(
                    skinning.Paths, skinning.Skin.Indices[point], skinning.Skin.Weights[point],
                    out Vector3 centre, out Vector3 tangent, out Vector3 normal, out Vector3 binormal);
                Vector3 offset = skinning.Skin.Offsets[point];
                AssertClose(centre + tangent * offset.x + normal * offset.y + binormal * offset.z,
                    points[point], $"point {point} at rest");
            }
        }

        [Test]
        public void SamplesPerBone_DividesBonesAndKeepsTheBinding()
        {
            PathBaker.Result baked = PathBaker.Bake(
                ModelFixtures.Skeleton(), ModelFixtures.SkeletonPoints(), FirstRender, 2);
            ImportedPathSet paths = baked.Paths;

            Assert.That(paths.pathSampleCounts, Is.EqualTo(new[] { 7, 5 }));
            Assert.That(paths.pathParentSamples[1], Is.EqualTo(4), "The tail of the second trunk bone.");
            AssertClose(paths.samplePositions[1], new Vector3(0f, 0.5f, 0f), "first added sample");
            Assert.That(paths.sampleResponses[1], Is.EqualTo(0.125f).Within(1e-6f),
                "Responses are interpolated along the bone.");
            AssertClose(paths.samplePositions[7], paths.samplePositions[4], "attachment");
            Assert.That(paths.pathRestLengths, Is.EqualTo(new[] { 3f, 1f }).Within(1e-5f));

            // Half way up the first bone is now exactly on a sample.
            Assert.That(paths.skinIndices[0], Is.EqualTo(1));
            Assert.That(paths.skinWeights[0].x, Is.EqualTo(1f).Within(1e-6f));
        }

        [Test]
        public void BoneThatStartsAwayFromItsParent_GetsABridgingSample()
        {
            ImportedPathSet paths = PathBaker.Bake(
                ModelFixtures.Skeleton(sideGap: 0.25f), ModelFixtures.SkeletonPoints(0.25f), FirstRender, 1).Paths;

            Assert.That(paths.pathSampleCounts, Is.EqualTo(new[] { 4, 4 }));
            AssertClose(paths.samplePositions[4], new Vector3(0f, 2f, 0f), "attachment on the trunk");
            AssertClose(paths.samplePositions[5], new Vector3(0f, 2.25f, 0f), "the branch bone's own head");
            AssertClose(paths.samplePositions[6], new Vector3(0.5f, 2.25f, 0f), "its tail");
            Assert.That(paths.pathRestLengths[1], Is.EqualTo(1.25f).Within(1e-5f));
            // The point on the last branch bone still binds to that bone's samples.
            Assert.That(paths.skinIndices.Skip(4).Take(2), Is.EquivalentTo(new[] { 6, 7 }));
        }

        [Test]
        public void UnnamedBones_ContinueOnlyThroughSingleChildren()
        {
            ImportedPathSet paths = PathBaker.Bake(
                ModelFixtures.Skeleton(trunk: "", side: ""), ModelFixtures.SkeletonPoints(), FirstRender, 1).Paths;

            // The second trunk bone has two children, so its path ends there and
            // both children start their own.
            Assert.That(paths.pathNames, Is.EqualTo(new[] { "trunk.000", "trunk.002", "side.000" }));
            Assert.That(paths.pathSampleCounts, Is.EqualTo(new[] { 3, 2, 3 }));
            Assert.That(paths.pathParents, Is.EqualTo(new[] { -1, 0, 0 }));
            Assert.That(paths.pathParentSamples, Is.EqualTo(new[] { -1, 2, 2 }));
            Assert.That(paths.pathDepths, Is.EqualTo(new[] { 0, 1, 1 }));
            Assert.DoesNotThrow(() => paths.CreatePathSet());
        }

        [Test]
        public void ChainThatForks_IsAnError()
        {
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => PathBaker.Bake(
                ModelFixtures.Skeleton(trunk: "one", side: "one"), ModelFixtures.SkeletonPoints(), FirstRender, 1));
            Assert.That(exception.Message, Does.Contain("forks").And.Contain("trunk.001"));
        }

        [Test]
        public void UnweightedPoint_IsAnError()
        {
            ModelSkin skin = ModelFixtures.Skeleton();
            skin.JointWeights[4] = 0f;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(
                () => PathBaker.Bake(skin, ModelFixtures.SkeletonPoints(), FirstRender, 1));
            Assert.That(exception.Message, Does.Contain("Point 1"));
        }

        [Test]
        public void TubeFixture_IsOnePathAlongXWithRingsOnItsSamples()
        {
            ReactiveModelContent content = ModelBaker.Bake(
                ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.TubeAssetPath)));
            ImportedPathSet paths = content.paths;
            ImportReport report = content.report;

            Assert.That((report.joints, report.paths, report.pathSamples, report.pathDepth, report.trimmedPoints),
                Is.EqualTo((16, 1, 17, 0, 0)));
            Assert.That(content.closed, Is.False);
            Assert.That(content.PointCount, Is.EqualTo(17 * 12));
            Assert.That(paths.pathRestLengths[0], Is.EqualTo(4f).Within(1e-4f));
            for (int sample = 0; sample < 17; sample++)
            {
                AssertClose(paths.samplePositions[sample], new Vector3(-2f + 0.25f * sample, 0f, 0f),
                    $"sample {sample}", 1e-4f);
                AssertClose(paths.sampleTangents[sample], Vector3.right, $"tangent {sample}", 1e-4f);
                AssertClose(paths.sampleNormals[sample], Vector3.up, $"normal {sample}", 1e-4f);
                AssertClose(paths.sampleBinormals[sample], Vector3.forward, $"binormal {sample}", 1e-4f);
                Assert.That(paths.sampleResponses[sample], Is.EqualTo(1f));
            }

            // Every point sits on a ring, and a ring belongs to the sample at its centre.
            for (int point = 0; point < content.PointCount; point++)
            {
                int ring = Mathf.RoundToInt((content.positions[point].x + 2f) / 0.25f);
                Assert.That(paths.skinIndices[point * 4], Is.EqualTo(ring), $"point {point}");
                Assert.That(paths.skinWeights[point].x, Is.EqualTo(1f).Within(1e-3f), $"point {point}");
            }
        }

        [Test]
        public void TentacleFixture_IsHeldAtItsBaseAndFreeAtItsTip()
        {
            ModelDocument document = ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.TentacleAssetPath));
            ReactiveModelContent content = ModelBaker.Bake(document);
            ImportedPathSet paths = content.paths;

            Assert.That((paths.PathCount, paths.SampleCount), Is.EqualTo((1, 7)));
            Assert.That(paths.pathNames[0], Is.EqualTo("spine"));
            AssertClose(paths.samplePositions[0], Vector3.zero, "root", 1e-5f);
            Assert.That(paths.sampleResponses[0], Is.Zero);
            Assert.That(paths.sampleResponses[6], Is.EqualTo(1f));
            Assert.That(paths.sampleResponses, Is.Ordered);
            for (int sample = 0; sample < paths.SampleCount; sample++)
            {
                Vector3 tangent = paths.sampleTangents[sample];
                Vector3 normal = paths.sampleNormals[sample];
                Assert.That(tangent.magnitude, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(normal.magnitude, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(Vector3.Dot(tangent, normal), Is.Zero.Within(1e-5f));
                AssertClose(paths.sampleBinormals[sample], Vector3.Cross(tangent, normal), $"binormal {sample}");
            }
            foreach (Vector4 weights in paths.skinWeights)
                Assert.That(weights.x + weights.y + weights.z + weights.w, Is.EqualTo(1f).Within(1e-5f));

            // The same file with finer paths keeps the same shape.
            ReactiveModelContent finer = ModelBaker.Bake(document, new ModelBakeOptions { samplesPerBone = 4 });
            Assert.That(finer.paths.SampleCount, Is.EqualTo(6 * 4 + 1));
            Assert.That(finer.paths.pathRestLengths[0], Is.EqualTo(paths.pathRestLengths[0]).Within(1e-4f));
        }

        [Test]
        public void CoralFixture_AttachesBranchesInsideTheTrunk()
        {
            ReactiveModelContent content = ModelBaker.Bake(
                ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.CoralAssetPath)));
            ImportedPathSet paths = content.paths;

            Assert.That(content.closed, Is.True);
            Assert.That((content.report.joints, content.report.pathDepth), Is.EqualTo((14, 1)));
            Assert.That(paths.pathNames, Is.EqualTo(new[] { "trunk", "branch0", "branch1" }));
            Assert.That(paths.pathSampleCounts, Is.EqualTo(new[] { 7, 5, 5 }));
            Assert.That(paths.pathParents, Is.EqualTo(new[] { -1, 0, 0 }));
            Assert.That(paths.pathParentSamples, Is.EqualTo(new[] { -1, 2, 3 }));
            for (int path = 1; path < 3; path++)
                AssertClose(paths.samplePositions[paths.pathSampleOffsets[path]],
                    paths.samplePositions[paths.pathParentSamples[path]], $"start of path {path}");
            Assert.That(paths.sampleResponses[0], Is.Zero, "The base is held.");

            // Points are bound near where they are: no point reaches for a sample far away.
            float furthest = 0f;
            for (int point = 0; point < content.PointCount; point++)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    if (paths.skinWeights[point][slot] > 0.05f)
                        furthest = Mathf.Max(furthest, Vector3.Distance(
                            content.positions[point], paths.samplePositions[paths.skinIndices[point * 4 + slot]]));
                }
            }
            Assert.That(furthest, Is.LessThan(0.75f));

            // Every attribute the recipe wrote arrived, with the level of branching as regions.
            Assert.That(content.regionCount, Is.EqualTo(2));
            foreach (string id in new[] { "BranchId", "GenerationDepth", "DistanceFromRoot", "TipWeight" })
                Assert.That(content.TryFindAttribute(id, out _), Is.True, id);
        }

        [Test]
        public void ManifestJointCount_MustMatchTheSkin()
        {
            ModelDocument document = ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.TentacleAssetPath));
            document.Manifest.Joints = 5;
            ModelFormatException exception = Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document));
            Assert.That(exception.Message, Does.Contain("joints"));
        }
    }
}
