using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Editor;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using Sonosthesia.Signals;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>An imported model's clips, played by a host on the GPU.</summary>
    public sealed class ImportedClipHostTests
    {
        private const float Frame = 1f / 30f;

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

        private ProceduralMeshRenderer Host(ReactiveModelAsset asset, bool preserveLength = false)
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            GameObject hostObject = new($"Imported {asset.name}");
            _owned.Add(hostObject);
            ProceduralMeshRenderer host = hostObject.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(new ImportedModelGeneratorSettings(asset, preserveLength: preserveLength));
            Assert.That(host.GenerationError, Is.Null);
            return host;
        }

        /// <summary>A player on the host, holding its clock until a test moves it.</summary>
        private static PathClipPlayer Player(ProceduralMeshRenderer host, string clip)
        {
            PathClipPlayer player = host.gameObject.AddComponent<PathClipPlayer>();
            player.Clip = clip;
            player.Playing = false;
            host.RefreshDeformers(); // Edit mode does not call OnEnable on components.
            return player;
        }

        private static Vector3[] FinalPositions(ProceduralMeshRenderer host)
        {
            Vector3[] positions = new Vector3[host.VertexCount];
            host.PathDeformation.Buffers.FinalPositions.GetData(positions);
            return positions;
        }

        private static float LargestDistance(Vector3[] a, Vector3[] b)
        {
            float largest = 0f;
            for (int index = 0; index < a.Length; index++)
                largest = Mathf.Max(largest, Vector3.Distance(a[index], b[index]));
            return largest;
        }

        /// <summary>The clip's sample positions at a time, blended between frames as the pose stage blends them.</summary>
        private static Vector3[] ClipPositions(ReactiveModelContent content, string name, float time)
        {
            ImportedClip clip = Array.Find(content.clips, candidate => candidate.name == name);
            int samples = content.paths.SampleCount;
            float position = Mathf.Clamp(time, 0f, clip.Duration) * clip.frameRate;
            int frame = Mathf.Min((int)position, clip.frameCount - 2);
            float blend = position - frame;
            Vector3[] result = new Vector3[samples];
            for (int sample = 0; sample < samples; sample++)
                result[sample] = Vector3.Lerp(
                    clip.frames[frame * samples + sample], clip.frames[(frame + 1) * samples + sample], blend);
            return result;
        }

        [Test]
        public void AnimatedModel_OffersItsClipsAndRestsUntilOnePlays()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            Assert.That(host.Clips, Is.Not.Null);
            Assert.That(host.Clips.ClipCount, Is.EqualTo(2));
            Assert.That(host.Clips.Find("Curl"), Is.GreaterThanOrEqualTo(0));

            host.StepPathDeformation(Frame);
            Assert.That(host.PathDeformation.Paths.PoseActive, Is.False);
            Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-5f),
                "Without a player the model is as it was modelled.");

            // A model without clips has no pose stage at all.
            ProceduralMeshRenderer plain = Host(Load(ModelFixtures.TentacleAssetPath));
            Assert.That(plain.Clips, Is.Null);
            Assert.That(plain.PathDeformation.Pose, Is.Null);
        }

        [Test]
        public void Player_PutsThePathsWhereBlenderHadTheBones()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ModelDocument document = ModelReader.Read(ModelFixtures.Bytes(ModelFixtures.AnimatedAssetPath));
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Curl");
            foreach (ModelClipProbe probe in document.Manifest.ClipProbes)
            {
                player.Clip = probe.Clip;
                player.Time = probe.Time;
                host.StepPathDeformation(Frame);
                Assert.That(player.Problem, Is.Null);
                Assert.That(host.PathDeformation.Paths.PoseActive, Is.True);
                Vector3[] live = host.CaptureLivePathPositions();
                for (int bone = 0; bone < probe.Bones.Length; bone++)
                {
                    int sample = int.Parse(probe.Bones[bone].Substring(probe.Bones[bone].Length - 3)) + 1;
                    Vector3 expected = ModelBaker.BlenderToUnity(
                        probe.Tails[bone * 3], probe.Tails[bone * 3 + 1], probe.Tails[bone * 3 + 2]);
                    Assert.That(Vector3.Distance(live[sample], expected), Is.LessThan(1e-3f),
                        $"{probe.Clip} {probe.Bones[bone]}");
                }
                Vector3[] surface = FinalPositions(host);
                foreach (Vector3 point in surface)
                    Assert.That(float.IsFinite(point.x + point.y + point.z), Is.True);
                Assert.That(LargestDistance(surface, asset.Content.positions), Is.GreaterThan(0.3f),
                    "The surface follows.");
            }

            // No weight: rest again.
            player.Weight = 0f;
            host.StepPathDeformation(Frame);
            Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-5f));
        }

        [Test]
        public void Player_ClockRunsLoopsHoldsAndReverses()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Curl");
            host.StepPathDeformation(0.5f);
            Assert.That(player.Time, Is.EqualTo(0f), "Not playing: the clock holds.");

            player.Playing = true;
            for (int i = 0; i < 30; i++)
                host.StepPathDeformation(Frame);
            Assert.That(player.Time, Is.EqualTo(1f).Within(1e-4f));
            Vector3[] live = host.CaptureLivePathPositions();
            Assert.That(LargestDistance(live, ClipPositions(asset.Content, "Curl", 1f)), Is.LessThan(1e-3f));

            player.Speed = 2f;
            host.StepPathDeformation(0.5f);
            Assert.That(player.Time, Is.EqualTo(2f).Within(1e-4f));

            // Curl is three seconds long.
            host.StepPathDeformation(0.75f);
            Assert.That(player.Time, Is.EqualTo(0.5f).Within(1e-4f), "Looping, the clock wraps.");
            player.Speed = -1f;
            host.StepPathDeformation(1f);
            Assert.That(player.Time, Is.EqualTo(2.5f).Within(1e-4f), "And backwards.");

            player.Loop = false;
            host.StepPathDeformation(5f);
            Assert.That(player.Time, Is.EqualTo(0f), "Held, it stops at an end.");
            player.Speed = 1f;
            host.StepPathDeformation(5f);
            Assert.That(player.Time, Is.EqualTo(3f).Within(1e-5f));
            live = host.CaptureLivePathPositions();
            Assert.That(LargestDistance(live, ClipPositions(asset.Content, "Curl", 3f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void Player_SlotsReplaceTheClockTheWeightAndTheSpeed()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Swirl");
            Vector3[] rest = host.PathData.Positions;

            Assert.That(player.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.clip.time"), out int time, out ControlSlotInfo info), Is.True);
            Assert.That(info.ValueType, Is.EqualTo(ControlValueTypes.IdOf<float>()));
            Assert.That(player.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.clip.weight"), out int weight, out _), Is.True);
            Assert.That(player.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.clip.speed"), out int speed, out _), Is.True);

            // A routed time scrubs the clip, whatever the clock says.
            player.Write(time, 1.7f);
            host.StepPathDeformation(Frame);
            Vector3[] scrubbed = ClipPositions(asset.Content, "Swirl", 1.7f);
            Assert.That(LargestDistance(host.CaptureLivePathPositions(), scrubbed), Is.LessThan(1e-3f));
            Assert.That(player.Time, Is.EqualTo(0f), "The clock itself is untouched.");

            // A routed weight scales the difference from rest.
            player.Write(weight, 0.25f);
            host.StepPathDeformation(Frame);
            Vector3[] live = host.CaptureLivePathPositions();
            for (int sample = 0; sample < rest.Length; sample++)
                Assert.That(
                    Vector3.Distance(live[sample], Vector3.Lerp(rest[sample], scrubbed[sample], 0.25f)),
                    Is.LessThan(1e-3f), $"sample {sample}");
            Assert.That(player.Weight, Is.EqualTo(1f), "The serialized value is unchanged.");

            // A routed speed drives the clock.
            player.ClearControlOverrides();
            player.Playing = true;
            player.Write(speed, 3f);
            host.StepPathDeformation(0.5f);
            Assert.That(player.Time, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(player.Speed, Is.EqualTo(1f));
        }

        [Test]
        public void Player_NamesTheClipsWhenItsOwnIsMissing()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Wave");
            host.StepPathDeformation(Frame);
            Assert.That(player.Problem, Does.Contain("'Wave'"));
            Assert.That(player.Problem, Does.Contain("Curl").And.Contain("Swirl"));
            Assert.That(host.PathDeformation.Paths.PoseActive, Is.False);
            Assert.That(LargestDistance(FinalPositions(host), asset.Content.positions), Is.LessThan(1e-5f));

            // No name plays the first clip.
            player.Clip = string.Empty;
            player.Time = 1f;
            host.StepPathDeformation(Frame);
            Assert.That(player.Problem, Is.Null);
            string first = host.Clips.Clips[0].Name;
            Assert.That(LargestDistance(host.CaptureLivePathPositions(), ClipPositions(asset.Content, first, 1f)),
                Is.LessThan(1e-3f));
        }

        [Test]
        public void Play_FadesFromTheClipThatShows()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Curl");
            Vector3[] rest = host.PathData.Positions;
            player.Time = 1f;
            host.StepPathDeformation(Frame);

            // Four frames of fade. Two frames in, each clip shows by half.
            player.Play("Swirl", 4f * Frame);
            Assert.That(player.Playing, Is.True);
            host.StepPathDeformation(Frame);
            host.StepPathDeformation(Frame);
            Vector3[] curl = ClipPositions(asset.Content, "Curl", 1f + 2f * Frame);
            Vector3[] swirl = ClipPositions(asset.Content, "Swirl", 2f * Frame);
            Vector3[] live = host.CaptureLivePathPositions();
            for (int sample = 0; sample < rest.Length; sample++)
            {
                Vector3 expected = rest[sample] + 0.5f * (curl[sample] - rest[sample]) +
                                   0.5f * (swirl[sample] - rest[sample]);
                Assert.That(Vector3.Distance(live[sample], expected), Is.LessThan(2e-3f), $"sample {sample}");
            }

            // Once the fade is over only the new clip shows.
            for (int i = 0; i < 4; i++)
                host.StepPathDeformation(Frame);
            Assert.That(LargestDistance(
                    host.CaptureLivePathPositions(), ClipPositions(asset.Content, "Swirl", 6f * Frame)),
                Is.LessThan(1e-3f));
        }

        [Test]
        public void Deformers_AddToTheClip()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Curl");
            player.Time = 2.2f;
            host.StepPathDeformation(Frame);
            Vector3[] posedSurface = FinalPositions(host);

            // Next to nothing: the surface must not jump when a deformer wakes up.
            PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
            offset.Offset = new Vector3(1e-4f, 0f, 0f);
            host.RefreshDeformers();
            host.StepPathDeformation(Frame);
            Assert.That(LargestDistance(FinalPositions(host), posedSurface), Is.LessThan(2e-3f));

            // Then each sample moves from where the clip puts it, by its response.
            offset.Offset = new Vector3(0f, 0f, 0.5f);
            host.StepPathDeformation(Frame);
            Vector3[] clip = ClipPositions(asset.Content, "Curl", 2.2f);
            Vector3[] live = host.CaptureLivePathPositions();
            float[] responses = asset.Content.paths.sampleResponses;
            for (int sample = 0; sample < clip.Length; sample++)
                Assert.That(
                    Vector3.Distance(live[sample], clip[sample] + offset.Offset * responses[sample]),
                    Is.LessThan(1e-3f), $"sample {sample}");
        }

        [Test]
        public void Bounds_EncloseEveryFrameOfEveryClip()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Curl");
            Bounds rest = asset.Content.bounds;
            foreach (ImportedClip clip in asset.Content.clips)
            {
                player.Clip = clip.name;
                for (float time = 0f; time < clip.Duration; time += clip.Duration / 12f)
                {
                    player.Time = time;
                    host.StepPathDeformation(Frame);
                    Bounds bounds = host.Resource.LocalBounds;
                    bounds.Expand(1e-3f);
                    int outside = 0;
                    bool leftRest = false;
                    foreach (Vector3 point in FinalPositions(host))
                    {
                        if (!bounds.Contains(point))
                            outside++;
                        leftRest |= !rest.Contains(point);
                    }
                    Assert.That(outside, Is.Zero, $"{clip.name} at {time}: points outside the mesh bounds.");
                    if (time > clip.Duration * 0.2f && time < clip.Duration * 0.3f)
                        Assert.That(leftRest, Is.True, "The clip leaves the rest bounds, or this test proves nothing.");
                }
            }
        }

        [Test]
        public void RigidClipOnABranchingModel_MovesItWhole()
        {
            // The coral has no clips of its own. Give it one that turns and moves the
            // whole path set: branches, junctions and all must come along exactly.
            ReactiveModelAsset coral = Load(ModelFixtures.CoralAssetPath);
            ReactiveModelContent content = JsonUtility.FromJson<ReactiveModelContent>(JsonUtility.ToJson(coral.Content));
            PathSetData paths = content.paths.CreatePathSet();
            Assert.That(paths.PathCount, Is.EqualTo(3));
            int samples = paths.SampleCount;
            Quaternion turn = Quaternion.Euler(35f, -80f, 20f);
            Vector3 move = new(0.4f, 0.1f, -0.3f);

            Vector3[] positions = new Vector3[samples], targets = new Vector3[samples];
            for (int sample = 0; sample < samples; sample++)
            {
                positions[sample] = turn * paths.Positions[sample] + move;
                targets[sample] = turn * paths.Normals[sample];
            }
            float[] twists = new float[samples];
            Vector3[] tangents = new Vector3[samples], normals = new Vector3[samples], binormals = new Vector3[samples];
            PathFrames.BuildPose(paths, positions, twists, tangents, normals, binormals, targets);
            Vector4[] frames = new Vector4[2 * samples];
            for (int sample = 0; sample < samples; sample++)
            {
                Vector3 rest = paths.Positions[sample];
                frames[sample] = new Vector4(rest.x, rest.y, rest.z, 0f);
                frames[samples + sample] = new Vector4(
                    positions[sample].x, positions[sample].y, positions[sample].z, twists[sample]);
            }
            content.clips = new[]
            {
                new ImportedClip { name = "Placed", frameRate = 1f, frameCount = 2, frames = frames }
            };
            ReactiveModelAsset posed = ScriptableObject.CreateInstance<ReactiveModelAsset>();
            _owned.Add(posed);
            posed.name = "Posed Coral";
            posed.SetContent(content);

            foreach (bool preserveLength in new[] { false, true })
            {
                ProceduralMeshRenderer host = Host(posed, preserveLength);
                PathClipPlayer player = Player(host, "Placed");
                player.Loop = false;
                player.Time = 1f;
                host.StepPathDeformation(Frame);

                Vector3[] expected = new Vector3[content.positions.Length];
                for (int point = 0; point < expected.Length; point++)
                    expected[point] = turn * content.positions[point] + move;
                Assert.That(LargestDistance(FinalPositions(host), expected), Is.LessThan(1e-3f),
                    $"preserveLength {preserveLength}");

                PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
                offset.Offset = new Vector3(0f, 1e-4f, 0f);
                host.RefreshDeformers();
                host.StepPathDeformation(Frame);
                Assert.That(LargestDistance(FinalPositions(host), expected), Is.LessThan(3e-3f),
                    $"preserveLength {preserveLength}, with a deformer awake");
            }
        }

        [Test]
        public void PlayingHost_DoesNotAllocate()
        {
            ReactiveModelAsset asset = Load(ModelFixtures.AnimatedAssetPath);
            ProceduralMeshRenderer host = Host(asset);
            PathClipPlayer player = Player(host, "Curl");
            player.Playing = true;
            PathOffsetDeformer offset = host.gameObject.AddComponent<PathOffsetDeformer>();
            offset.Offset = new Vector3(0f, 0f, 0.1f);
            host.RefreshDeformers();
            player.Play("Swirl", 10f);
            Assert.That(player.TryGetControlSlot(
                ControlSignalId.FromString("procgeo.clip.weight"), out int weight, out _), Is.True);

            for (int i = 0; i < 4; i++)
                host.StepPathDeformation(Frame);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 16; i++)
            {
                player.Write(weight, 0.5f + i * 0.01f);
                host.StepPathDeformation(Frame);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero, "Bytes allocated by 16 updates with a cross-fade and a deformer.");
        }
    }
}
