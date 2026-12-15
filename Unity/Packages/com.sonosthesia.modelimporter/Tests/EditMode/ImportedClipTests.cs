using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// Armature animations: read from the file, then baked to path samples. Nothing
    /// here needs a graphics device.
    /// </summary>
    public sealed class ImportedClipTests
    {
        private static ModelDocument Animated() =>
            ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.AnimatedAssetPath));

        private static void AssertClose(Vector3 actual, Vector3 expected, string what, float tolerance = 1e-4f) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance),
                $"{what}: expected {expected:F4}, was {actual:F4}");

        // --- Reading -------------------------------------------------------------

        [Test]
        public void AnimatedFixture_ReadsClipsAndWhatBlenderSaidOfThem()
        {
            ModelDocument document = Animated();
            ModelSkin skin = document.Skin;
            Assert.That(skin.Joints.Count, Is.EqualTo(6));
            Assert.That(skin.Clips.ConvertAll(clip => clip.Name), Is.EquivalentTo(new[] { "Curl", "Swirl" }));
            Assert.That(document.Manifest.Clips, Is.EquivalentTo(new[] { "Curl", "Swirl" }));

            ModelClip curl = skin.Clips.Find(clip => clip.Name == "Curl");
            ModelClip swirl = skin.Clips.Find(clip => clip.Name == "Swirl");
            Assert.That(curl.Start, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(curl.End, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(swirl.End - swirl.Start, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(curl.ScalesJoints, Is.False, "Scale keys that stay at one are not scale animation.");
            for (int joint = 0; joint < 6; joint++)
            {
                Assert.That(curl.Rotations[joint], Is.Not.Null, $"joint {joint}");
                Assert.That(curl.Rotations[joint].Times.Length, Is.EqualTo(91), "One key per frame at 30 a second.");
                Assert.That(curl.Rotations[joint].Width, Is.EqualTo(4));
                Assert.That(swirl.Rotations[joint].Times.Length, Is.EqualTo(121));
            }

            Assert.That(document.Manifest.ClipProbes.Length, Is.EqualTo(2));
            ModelClipProbe probe = Array.Find(document.Manifest.ClipProbes, candidate => candidate.Clip == "Curl");
            Assert.That(probe.Time, Is.EqualTo(1.1f).Within(1e-5f));
            Assert.That(probe.Bones.Length, Is.EqualTo(6));
            Assert.That(probe.Tails.Length, Is.EqualTo(18));
            Assert.That(probe.Rolls.Length, Is.EqualTo(18));
        }

        [Test]
        public void MalformedAnimations_AreRejectedWithAReason()
        {
            byte[] file = ModelFixtures.Bytes(ModelFixtures.AnimatedAssetPath);
            void Rejects(Action<JObject> edit, string reason)
            {
                ModelFormatException exception = Assert.Throws<ModelFormatException>(
                    () => ModelReader.Read(ModelFixtures.Rewrite(file, edit)), reason);
                Assert.That(exception.Message, Does.Contain(reason));
            }

            Rejects(json => json["animations"][0]["samplers"][0]["interpolation"] = "CUBICSPLINE", "CUBICSPLINE");
            Rejects(json => json["animations"][0]["channels"][0]["target"]["path"] = "weights", "rotation and translation");
            Rejects(json => json["animations"][1]["name"] = (string)json["animations"][0]["name"], "Two animations");
            Rejects(json => ((JObject)json["animations"][0]).Remove("name"), "has no name");
            Rejects(json => json["animations"][0]["channels"][0]["sampler"] = 9999, "sampler that does not exist");
            Rejects(json =>
            {
                HashSet<int> joints = new();
                foreach (JToken joint in json["skins"][0]["joints"])
                    joints.Add((int)joint);
                int other = 0;
                while (joints.Contains(other))
                    other++;
                json["animations"][0]["channels"][0]["target"]["node"] = other;
            }, "not a joint");
            Rejects(json =>
            {
                JArray channels = (JArray)json["animations"][0]["channels"];
                foreach (JToken channel in channels)
                {
                    if ((string)channel["target"]["path"] != "rotation")
                        continue;
                    channels.Add(channel.DeepClone());
                    break;
                }
            }, "has two rotation channels");
            Rejects(json => ((JObject)json["meshes"][0]["extras"]["sonosthesia_rgeo"]["manifest"]["clip_probes"]["Curl"])
                .Remove("rolls"), "needs a tail and a roll");
        }

        [Test]
        public void Track_BlendsKeysAndHoldsOutsideThem()
        {
            ModelTrack line = new() { Times = new[] { 1f, 2f, 4f }, Values = new[] { 0f, 0f, 0f, 2f, 4f, 6f, 2f, 4f, 10f }, Width = 3 };
            float[] value = new float[3];
            line.Evaluate(0f, value);
            Assert.That(value, Is.EqualTo(new[] { 0f, 0f, 0f }), "Before the first key.");
            line.Evaluate(1.5f, value);
            Assert.That(value, Is.EqualTo(new[] { 1f, 2f, 3f }).Within(1e-6f));
            line.Evaluate(3f, value);
            Assert.That(value, Is.EqualTo(new[] { 2f, 4f, 8f }).Within(1e-6f));
            line.Evaluate(9f, value);
            Assert.That(value, Is.EqualTo(new[] { 2f, 4f, 10f }), "After the last key.");
            line.Step = true;
            line.Evaluate(3.9f, value);
            Assert.That(value, Is.EqualTo(new[] { 2f, 4f, 6f }), "A stepped key holds until the next.");

            // A rotation and its negative are one rotation: the blend goes the short way.
            float half = Mathf.Sqrt(0.5f);
            ModelTrack turn = new() { Times = new[] { 0f, 1f }, Values = new[] { 0f, 0f, 0f, 1f, 0f, -half, 0f, -half }, Width = 4 };
            float[] rotation = new float[4];
            turn.Evaluate(0.5f, rotation);
            Quaternion blended = new(rotation[0], rotation[1], rotation[2], rotation[3]);
            Assert.That(Quaternion.Angle(blended, Quaternion.AngleAxis(45f, Vector3.up)), Is.LessThan(0.01f));
            Assert.That(Quaternion.Dot(blended, blended), Is.EqualTo(1f).Within(1e-5f));
        }

        // --- Baking --------------------------------------------------------------

        [Test]
        public void BakedClips_KeepBoneLengthsAndLoop()
        {
            ReactiveModelContent content = ModelBaker.Bake(Animated());
            Assert.That(content.report.clips, Is.EqualTo(2));
            Assert.That(content.clips.Length, Is.EqualTo(2));
            int samples = content.paths.SampleCount;
            Assert.That(samples, Is.EqualTo(7));

            ImportedClip curl = Array.Find(content.clips, clip => clip.name == "Curl");
            ImportedClip swirl = Array.Find(content.clips, clip => clip.name == "Swirl");
            Assert.That(curl.frameCount, Is.EqualTo(91));
            Assert.That(curl.frameRate, Is.EqualTo(30f).Within(1e-3f));
            Assert.That(curl.Duration, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(swirl.frameCount, Is.EqualTo(121));
            Assert.That(curl.loops && swirl.loops, Is.True, "Both recipes end where they start.");

            foreach (ImportedClip clip in content.clips)
            {
                Assert.That(clip.frames.Length, Is.EqualTo(clip.frameCount * samples));
                float moved = 0f;
                for (int frame = 0; frame < clip.frameCount; frame++)
                {
                    for (int sample = 1; sample < samples; sample++)
                    {
                        float length = Vector3.Distance(
                            clip.frames[frame * samples + sample], clip.frames[frame * samples + sample - 1]);
                        float rest = Vector3.Distance(
                            content.paths.samplePositions[sample], content.paths.samplePositions[sample - 1]);
                        Assert.That(length, Is.EqualTo(rest).Within(1e-4f), $"{clip.name} frame {frame} bone {sample - 1}");
                    }
                    AssertClose(clip.frames[frame * samples], content.paths.samplePositions[0], "The base stays put");
                    moved = Mathf.Max(moved, Vector3.Distance(
                        clip.frames[frame * samples + samples - 1], content.paths.samplePositions[samples - 1]));
                }
                Assert.That(moved, Is.GreaterThan(0.5f), $"{clip.name} moves the tip.");
            }

            // The set the pipeline plays.
            PathClipSetData set = content.CreateClipSet();
            Assert.That(set.ClipCount, Is.EqualTo(2));
            Assert.That(set.SampleCount, Is.EqualTo(samples));
            Assert.That(set.Clips[set.Find("Swirl")].Loops, Is.True);
        }

        [Test]
        public void BakedClips_PutTheBonesWhereBlenderHadThem()
        {
            // The exporter records the pose Blender evaluated at one frame of each clip.
            // This is the only ground truth from outside the importer's own arithmetic.
            ModelDocument document = Animated();
            ReactiveModelContent content = ModelBaker.Bake(document);
            int samples = content.paths.SampleCount;
            foreach (ModelClipProbe probe in document.Manifest.ClipProbes)
            {
                ImportedClip clip = Array.Find(content.clips, candidate => candidate.name == probe.Clip);
                float position = probe.Time * clip.frameRate;
                int frame = Mathf.RoundToInt(position);
                Assert.That(position, Is.EqualTo(frame).Within(1e-3f), "The probe is taken on a frame.");
                for (int bone = 0; bone < probe.Bones.Length; bone++)
                {
                    // One chain, one segment per bone: the tail of bone n is sample n + 1.
                    int sample = int.Parse(probe.Bones[bone].Substring(probe.Bones[bone].Length - 3)) + 1;
                    Vector3 expected = ModelBaker.BlenderToUnity(
                        probe.Tails[bone * 3], probe.Tails[bone * 3 + 1], probe.Tails[bone * 3 + 2]);
                    AssertClose(clip.frames[frame * samples + sample], expected, $"{probe.Clip} {probe.Bones[bone]}", 1e-3f);
                }
            }
        }

        [Test]
        public void BakedTwists_TurnTheFrameAsTheBonesRoll()
        {
            // At a path's last sample the tangent is the last bone's direction, so the
            // frame there must be exactly the rest frame turned as that bone turned.
            // Blender's record of the bone's axes says how that is.
            ModelDocument document = Animated();
            ReactiveModelContent content = ModelBaker.Bake(document);
            PathSetData paths = content.paths.CreatePathSet();
            int samples = paths.SampleCount;
            int last = samples - 1;

            int joint = document.Skin.Joints.FindIndex(candidate => candidate.Name == "spine.005");
            Quaternion rest = RestRotation(document.Skin, joint);
            Vector3 restY = Mirror(rest * Vector3.up);
            Vector3 restZ = Mirror(rest * Vector3.forward);
            Vector3 restX = Vector3.Cross(restY, restZ);
            Vector3 restNormal = paths.Normals[last];
            Assert.That(Mathf.Abs(Vector3.Dot(restNormal, restY)), Is.LessThan(1e-3f));

            float largestTwist = 0f;
            foreach (ModelClipProbe probe in document.Manifest.ClipProbes)
            {
                ImportedClip clip = Array.Find(content.clips, candidate => candidate.name == probe.Clip);
                int frame = Mathf.RoundToInt(probe.Time * clip.frameRate);
                Vector3[] positions = new Vector3[samples];
                float[] twists = new float[samples];
                for (int sample = 0; sample < samples; sample++)
                {
                    positions[sample] = clip.frames[frame * samples + sample];
                    twists[sample] = clip.frames[frame * samples + sample].w;
                    largestTwist = Mathf.Max(largestTwist, Mathf.Abs(twists[sample]));
                }
                Vector3[] tangents = new Vector3[samples], normals = new Vector3[samples], binormals = new Vector3[samples];
                PathFrames.BuildPose(paths, positions, twists, tangents, normals, binormals);

                int bone = Array.IndexOf(probe.Bones, "spine.005");
                int before = Array.IndexOf(probe.Bones, "spine.004");
                Vector3 poseZ = ModelBaker.BlenderToUnity(
                    probe.Rolls[bone * 3], probe.Rolls[bone * 3 + 1], probe.Rolls[bone * 3 + 2]);
                Vector3 poseY = (ModelBaker.BlenderToUnity(
                                     probe.Tails[bone * 3], probe.Tails[bone * 3 + 1], probe.Tails[bone * 3 + 2]) -
                                 ModelBaker.BlenderToUnity(
                                     probe.Tails[before * 3], probe.Tails[before * 3 + 1], probe.Tails[before * 3 + 2]))
                    .normalized;
                Vector3 poseX = Vector3.Cross(poseY, poseZ);
                Vector3 expected = poseX * Vector3.Dot(restNormal, restX) + poseZ * Vector3.Dot(restNormal, restZ);
                AssertClose(tangents[last], poseY, $"{probe.Clip} tip tangent", 1e-3f);
                AssertClose(normals[last], expected, $"{probe.Clip} tip normal", 5e-3f);
            }
            Assert.That(largestTwist, Is.GreaterThan(0.1f), "The clips do turn bones about their length.");
        }

        [Test]
        public void ClipOnASkeleton_BakesPositionsAndTwists()
        {
            // The skeleton of ModelFixtures: a trunk up Y and a branch from its second
            // bone towards Unity +X. The clip turns the root a quarter turn about Y.
            ModelSkin skin = ModelFixtures.Skeleton();
            float half = Mathf.Sqrt(0.5f);
            ModelClip spin = new()
            {
                Name = "Spin", Start = 0f, End = 1f,
                Rotations = new ModelTrack[5], Translations = new ModelTrack[5]
            };
            spin.Rotations[0] = new ModelTrack
            {
                Times = new[] { 0f, 1f }, Values = new[] { 0f, 0f, 0f, 1f, 0f, half, 0f, half }, Width = 4
            };
            ModelClip still = new()
            {
                Name = "Still", Start = 0f, End = 2f,
                Rotations = new ModelTrack[5], Translations = new ModelTrack[5]
            };
            still.Translations[1] = new ModelTrack
            {
                Times = new[] { 0f, 2f }, Values = new[] { 0f, 1f, 0f, 0f, 1f, 0f }, Width = 3
            };
            skin.Clips.Add(spin);
            skin.Clips.Add(still);

            PathBaker.Result baked = PathBaker.Bake(skin, ModelFixtures.SkeletonPoints(), new[] { 0, 1, 2 }, 1);
            List<string> warnings = new();
            ImportedClip[] clips = ClipBaker.Bake(skin, baked, 2f, Array.Empty<ModelClipProbe>(), warnings);
            Assert.That(warnings, Is.Empty);
            Vector3[] rest = baked.Paths.samplePositions;
            int samples = rest.Length;
            Assert.That(samples, Is.EqualTo(7));

            ImportedClip bakedStill = clips[1];
            Assert.That(bakedStill.frameCount, Is.EqualTo(5));
            Assert.That(bakedStill.loops, Is.True);
            for (int index = 0; index < bakedStill.frames.Length; index++)
            {
                AssertClose(bakedStill.frames[index], rest[index % samples], $"still {index}");
                Assert.That(bakedStill.frames[index].w, Is.EqualTo(0f).Within(1e-5f), $"still twist {index}");
            }

            ImportedClip bakedSpin = clips[0];
            Assert.That(bakedSpin.frameCount, Is.EqualTo(3));
            Assert.That(bakedSpin.frameRate, Is.EqualTo(2f).Within(1e-6f));
            Assert.That(bakedSpin.loops, Is.False);
            // The trunk turns in place. Its normal, Unity +Z at rest, swings to -X: a
            // quarter turn backwards about the tangent, all of it at the first sample.
            for (int frame = 0; frame < 3; frame++)
            {
                for (int sample = 0; sample < 4; sample++)
                {
                    Vector4 value = bakedSpin.frames[frame * samples + sample];
                    AssertClose(value, rest[sample], $"trunk {sample} frame {frame}");
                    Assert.That(value.w, Is.EqualTo(sample == 0 ? -frame * Mathf.PI / 4f : 0f).Within(1e-4f),
                        $"trunk twist {sample} frame {frame}");
                }
            }
            // The branch swings round the trunk, from Unity +X to +Z, and needs no twist
            // of its own: it starts from the trunk's frame.
            AssertClose(bakedSpin.frames[2 * samples + 4], new Vector3(0f, 2f, 0f), "branch start");
            AssertClose(bakedSpin.frames[2 * samples + 5], new Vector3(0f, 2f, 0.5f), "branch middle");
            AssertClose(bakedSpin.frames[2 * samples + 6], new Vector3(0f, 2f, 1f), "branch tip");
            AssertClose(bakedSpin.frames[samples + 6], new Vector3(half, 2f, half), "branch tip half way");
            for (int sample = 4; sample < 7; sample++)
                Assert.That(bakedSpin.frames[2 * samples + sample].w, Is.EqualTo(0f).Within(1e-4f), $"branch twist {sample}");
        }

        [Test]
        public void ClipFrameRate_SetsHowManyFramesAreBaked()
        {
            ReactiveModelContent content = ModelBaker.Bake(Animated(), new ModelBakeOptions { clipFrameRate = 10f });
            ImportedClip curl = Array.Find(content.clips, clip => clip.name == "Curl");
            Assert.That(curl.frameCount, Is.EqualTo(31));
            Assert.That(curl.frameRate, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(curl.Duration, Is.EqualTo(3f).Within(1e-4f), "The clip is as long as it was.");
            Assert.That(curl.loops, Is.True);

            // Rates outside the importer's range are clamped, not refused.
            content = ModelBaker.Bake(Animated(), new ModelBakeOptions { clipFrameRate = 0f });
            Assert.That(Array.Find(content.clips, clip => clip.name == "Curl").frameCount, Is.EqualTo(4));
        }

        [Test]
        public void ClipsThatDisagreeWithTheManifest_AreRejected()
        {
            ModelDocument document = Animated();
            document.Manifest.Clips = new[] { "Curl" };
            Assert.That(Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document)).Message,
                Does.Contain("'Swirl' that the manifest does not list"));

            document = Animated();
            document.Manifest.Clips = new[] { "Curl", "Swirl", "Wave" };
            Assert.That(Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document)).Message,
                Does.Contain("promises clip 'Wave'"));

            // A pose the bake does not reproduce: axes or rotation order went wrong.
            document = Animated();
            document.Manifest.ClipProbes[0].Tails[4] += 0.05f;
            Assert.That(Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document)).Message,
                Does.Contain("where Blender had it"));

            document = Animated();
            float[] rolls = document.Manifest.ClipProbes[1].Rolls;
            (rolls[0], rolls[1]) = (-rolls[1], rolls[0]);
            Assert.That(Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document)).Message,
                Does.Contain("rolled"));

            document = Animated();
            document.Manifest.ClipProbes[0].Clip = "Wave";
            Assert.That(Assert.Throws<ModelFormatException>(() => ModelBaker.Bake(document)).Message,
                Does.Contain("which the file does not hold"));
        }

        [Test]
        public void ScaleKeys_AreIgnoredWithAWarning()
        {
            ModelDocument document = Animated();
            document.Skin.Clips[0].ScalesJoints = true;
            ReactiveModelContent content = ModelBaker.Bake(document);
            Assert.That(content.report.warnings, Has.Some.Contains("animates bone scale"));
            Assert.That(ModelBaker.Bake(Animated()).report.warnings, Has.None.Contains("scale"));
        }

        [Test]
        public void ModelWithoutClips_HasNone()
        {
            ReactiveModelContent content = ModelBaker.Bake(
                ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.TentacleAssetPath)));
            Assert.That(content.clips, Is.Empty);
            Assert.That(content.report.clips, Is.Zero);
            Assert.That(content.CreateClipSet(), Is.Null);
        }

        private static Vector3 Mirror(Vector3 gltf) => ModelBaker.GltfToUnity(gltf.x, gltf.y, gltf.z);

        /// <summary>A joint's rest rotation in the model's space, glTF axes.</summary>
        private static Quaternion RestRotation(ModelSkin skin, int joint)
        {
            Quaternion rotation = Quaternion.identity;
            for (int at = joint; at >= 0; at = skin.Joints[at].Parent)
            {
                float[] local = skin.Joints[at].Rotation;
                rotation = new Quaternion(local[0], local[1], local[2], local[3]).normalized * rotation;
            }
            return rotation;
        }
    }
}
