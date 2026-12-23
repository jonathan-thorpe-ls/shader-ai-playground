using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using Sonosthesia.ModelImporter.Format;
using UnityEngine;
using NUnit.Framework;
using UnityEditor;

namespace Sonosthesia.ModelImporter.Tests
{
    internal static class ModelFixtures
    {
        public const string BlobAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureBlob.rglb";

        /// <summary>A curved, capped, tapered tube on one chain of six bones.</summary>
        public const string TentacleAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureTentacle.rglb";
        /// <summary>
        /// A straight open tube matching a procedural line tube: 16 segments along X,
        /// 12 around, length 4, radius 0.3, one bone per segment.
        /// </summary>
        public const string TubeAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureTube.rglb";

        /// <summary>
        /// A closed branching surface: a trunk of six bones and two branches of four
        /// that leave it at its third and fourth points.
        /// </summary>
        public const string CoralAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureCoral.rglb";

        /// <summary>
        /// The tentacle of <see cref="TentacleAssetPath"/> with two looping clips: Curl
        /// (3 s, a bend travelling to the tip) and Swirl (4 s, bones turning about their
        /// length while leaning).
        /// </summary>
        public const string AnimatedAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureAnimated.rglb";

        /// <summary>
        /// A fractured shell: six plates, each a closed piece and a region of its own, with a
        /// per-region axis (outward) and order (0 at the impact point to 1 opposite it).
        /// </summary>
        public const string ShellAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureShell.rglb";

        /// <summary>
        /// A short arch of tube (phase 2, M8): two legs and a half circle, with the fields
        /// SurfaceDistance (from the first foot), ArrivalTime (both feet, the second later),
        /// FlowDirection and Thickness baked from Geometry Nodes groups.
        /// </summary>
        public const string FieldsAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureFields.rglb";

        /// <summary>
        /// The straight tube of <see cref="TubeAssetPath"/> carried as a curve (phase 2, M10):
        /// profile 2, one open path of 17 samples, 12 points around.
        /// </summary>
        public const string CurveTubeAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureCurveTube.rglb";

        /// <summary>A ring of tube round one closed path of 16 samples, 8 points around.</summary>
        public const string RingAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureRing.rglb";

        /// <summary>
        /// A trunk of 9 samples with two branches of 5, attached at its samples 4 and 6, each
        /// a tube of its own, carried as curves.
        /// </summary>
        public const string CurveBranchAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureCurveBranch.rglb";

        /// <summary>
        /// The fixture tentacle (13 rings of 8, six bones) with two shape keys known in closed
        /// form (phase 2, M12): Bulge moves the 40 points of rings 4 to 8 outwards by a tenth of
        /// their radius; Lean moves the 57 points from ring 6 to the tip by 0.15 m along Blender +X.
        /// </summary>
        public const string ShapesAssetPath =
            "Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures/FixtureShapes.rglb";

        public static byte[] BlobBytes() => File.ReadAllBytes(Path.GetFullPath(BlobAssetPath));

        public static byte[] Bytes(string assetPath) => File.ReadAllBytes(Path.GetFullPath(assetPath));

        /// <summary>The file with its JSON changed by <paramref name="edit"/> and its binary chunk kept.</summary>
        public static byte[] Rewrite(byte[] file, Action<JObject> edit)
        {
            JObject json = GlbContainer.Parse(file).Json;
            edit(json);
            int jsonLength = (int)BitConverter.ToUInt32(file, 12);
            int binaryHeader = 20 + jsonLength;
            byte[] text = Encoding.UTF8.GetBytes(json.ToString(Newtonsoft.Json.Formatting.None));
            int padded = (text.Length + 3) / 4 * 4;
            int rest = file.Length - binaryHeader;
            byte[] data = new byte[20 + padded + rest];
            Array.Copy(file, 0, data, 0, 12);
            BitConverter.GetBytes((uint)data.Length).CopyTo(data, 8);
            BitConverter.GetBytes((uint)padded).CopyTo(data, 12);
            BitConverter.GetBytes(0x4E4F534Au).CopyTo(data, 16);
            for (int index = 0; index < padded; index++)
                data[20 + index] = index < text.Length ? text[index] : (byte)' ';
            Array.Copy(file, binaryHeader, data, 20 + padded, rest);
            return data;
        }

        /// <summary>
        /// A skeleton in file conventions (glTF space): a trunk of three unit bones up
        /// the Y axis and a side branch of two half-unit bones leaving the second trunk
        /// bone's tail towards glTF -X, which is Unity +X. Three points are bound to it:
        /// one half way up the first trunk bone, one half way along the last side bone,
        /// and one at the junction shared by the trunk and the branch.
        /// </summary>
        public static ModelSkin Skeleton(string trunk = "trunk", string side = "side", float sideGap = 0f)
        {
            float half = Mathf.Sqrt(0.5f);
            ModelSkin skin = new();
            skin.Joints.Add(new ModelJoint
            {
                Name = "trunk.000", Length = 1f, Chain = trunk, Response = 0.25f,
                HasHeadResponse = true, HeadResponse = 0f
            });
            skin.Joints.Add(new ModelJoint
            {
                Name = "trunk.001", Parent = 0, Translation = new[] { 0f, 1f, 0f }, Length = 1f, Chain = trunk,
                Response = 0.5f
            });
            skin.Joints.Add(new ModelJoint
            {
                Name = "trunk.002", Parent = 1, Translation = new[] { 0f, 1f, 0f }, Length = 1f, Chain = trunk,
                Response = 1f
            });
            skin.Joints.Add(new ModelJoint
            {
                // A quarter turn about Z carries the bone's Y axis to -X.
                Name = "side.000", Parent = 1, Translation = new[] { 0f, 1f + sideGap, 0f },
                Rotation = new[] { 0f, 0f, half, half }, Length = 0.5f, Chain = side, Response = 0.75f
            });
            skin.Joints.Add(new ModelJoint
            {
                Name = "side.001", Parent = 3, Translation = new[] { 0f, 0.5f, 0f }, Length = 0.5f, Chain = side,
                Response = 1f
            });
            skin.JointIndices = new[] { 0, 0, 0, 0, 4, 0, 0, 0, 1, 3, 0, 0 };
            skin.JointWeights = new[] { 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0.5f, 0.5f, 0f, 0f };
            return skin;
        }

        /// <summary>The points <see cref="Skeleton"/> binds, in Unity space.</summary>
        public static Vector3[] SkeletonPoints(float sideGap = 0f) => new[]
        {
            new Vector3(0.2f, 0.5f, 0f), new Vector3(0.75f, 2.1f + sideGap, 0f), new Vector3(0f, 2f, 0.1f)
        };

        /// <summary>A GLB with the given JSON and an empty binary chunk.</summary>
        public static byte[] Glb(string json)
        {
            byte[] text = Encoding.UTF8.GetBytes(json);
            int padded = (text.Length + 3) / 4 * 4;
            byte[] data = new byte[12 + 8 + padded];
            BitConverter.GetBytes(0x46546C67u).CopyTo(data, 0);
            BitConverter.GetBytes(2u).CopyTo(data, 4);
            BitConverter.GetBytes((uint)data.Length).CopyTo(data, 8);
            BitConverter.GetBytes((uint)padded).CopyTo(data, 12);
            BitConverter.GetBytes(0x4E4F534Au).CopyTo(data, 16);
            for (int index = 0; index < padded; index++)
                data[20 + index] = index < text.Length ? text[index] : (byte)' ';
            return data;
        }

        /// <summary>
        /// A tetrahedron in file conventions (glTF space, counter-clockwise faces),
        /// with three render vertices per face: flat normals and one region per face,
        /// so every point is split three ways.
        /// </summary>
        public static ModelDocument Tetrahedron()
        {
            Vector3[] points =
            {
                new(1f, 1f, 1f), new(1f, -1f, -1f), new(-1f, 1f, -1f), new(-1f, -1f, 1f)
            };
            int[][] faces = { new[] { 0, 1, 2 }, new[] { 0, 1, 3 }, new[] { 0, 2, 3 }, new[] { 1, 2, 3 } };
            List<float> positions = new();
            List<float> normals = new();
            List<float> ids = new();
            List<float> regions = new();
            List<float> up = new();
            List<int> indices = new();
            for (int face = 0; face < faces.Length; face++)
            {
                int a = faces[face][0];
                int b = faces[face][1];
                int c = faces[face][2];
                Vector3 normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized;
                // Right-handed, counter-clockwise: the cross product must point outward.
                if (Vector3.Dot(normal, points[a] + points[b] + points[c]) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }
                foreach (int point in new[] { a, b, c })
                {
                    indices.Add(ids.Count);
                    positions.AddRange(new[] { points[point].x, points[point].y, points[point].z });
                    normals.AddRange(new[] { normal.x, normal.y, normal.z });
                    ids.Add(point);
                    regions.Add(face);
                    // "Up" as Blender has it: +Z.
                    up.AddRange(new[] { 0f, 0f, 1f });
                }
            }

            ModelDocument document = new()
            {
                Name = "Tetrahedron",
                Profile = 1,
                RenderVertexCount = ids.Count,
                Positions = positions.ToArray(),
                Normals = normals.ToArray(),
                Indices = indices.ToArray(),
                Manifest = new ModelManifest { Points = 4, Triangles = 4, Edges = 6, Regions = 4, Closed = true }
            };
            document.Attributes.Add(new ModelAttribute
            {
                FileName = "_POINT_ID", Id = "PointId", Domain = "Vertex", Format = "UInt",
                Interpolation = "Flat", Role = ModelRoles.PointId, Width = 1, Values = ids.ToArray()
            });
            document.Attributes.Add(new ModelAttribute
            {
                FileName = "_REGION_ID", Id = "RegionId", Domain = "Primitive", Format = "UInt",
                Interpolation = "Flat", Role = ModelRoles.RegionId, Width = 1, Values = regions.ToArray()
            });
            document.Attributes.Add(new ModelAttribute
            {
                FileName = "_UP", Id = "Up", Domain = "Vertex", Format = "Float3", Interpolation = "Smooth",
                Kind = "direction", Width = 3, Values = up.ToArray()
            });
            return document;
        }

        public static ModelAttribute Attribute(ModelDocument document, string fileName) =>
            document.Attributes.Find(attribute => attribute.FileName == fileName);

        /// <summary>The asset the importer made of a fixture; fails the test if there is none or it is not valid.</summary>
        public static ReactiveModelAsset Load(string path)
        {
            ReactiveModelAsset asset = AssetDatabase.LoadAssetAtPath<ReactiveModelAsset>(path);
            Assert.That(asset, Is.Not.Null, $"The .rglb importer did not produce an asset for {path}.");
            Assert.That(asset.IsValid, Is.True, string.Join("; ", asset.Report.errors));
            return asset;
        }
    }
}
