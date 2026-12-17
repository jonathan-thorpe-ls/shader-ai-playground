using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.ProcGeo;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.Signals;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace Sonosthesia.ModelImporter.SceneTests
{
    /// <summary>
    /// <c>07_ImportedFields</c> (model importer phase 2, M9b), played from code: every route
    /// reaches its slot, every host generates with its channels, and over seven seconds of
    /// the Timeline the frost swells the blob while the coat's material position and the
    /// weight source's position stay one value, and every dynamic channel lights somewhere.
    /// </summary>
    public sealed class ImportedFieldsSceneTests
    {
        private const string ScenePath = "Assets/Scenes/ModelImporter/07_ImportedFields.unity";
        private const float Frame = 1f / 30f;

        [Test]
        public void EveryRouteReachesItsSlot_AndTheTimelineMovesAndLightsEveryModel()
        {
            if (!File.Exists(ScenePath))
                Assert.Ignore($"{ScenePath} does not exist: run Sonosthesia > Model Importer > Create Imported Fields Demo.");
            if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
                Assert.Ignore($"{ScenePath} is open in the Editor: open another scene first.");
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");

            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                PlayableDirector director = Find<PlayableDirector>(scene).Single();
                ControlSignalTarget target = Find<ControlSignalTarget>(scene).Single();
                director.RebuildGraph();
                target.Evaluate();
                Assert.That(target.Problems, Is.Empty, () => string.Join("\n", target.Problems));
                foreach (ControlRoute route in target.Routes)
                {
                    switch (route.Target)
                    {
                        case GeometryControlSlots slots:
                            Assert.That(slots.Problem, Is.Null.Or.Empty, $"{route.Output}: {slots.Problem}");
                            Assert.That(slots.Target.IndexOf(route.Slot), Is.Not.Negative, $"{route.Output} → {route.Slot}");
                            break;
                        case MaterialPropertyControlSlot material:
                            Assert.That(material.TryGetControlSlot(ControlSignalId.FromString(route.Slot), out _, out _), Is.True,
                                $"{route.Output} → {route.Slot}");
                            break;
                        default:
                            Assert.Fail($"{route.Output} goes to a {route.Target?.GetType().Name}.");
                            break;
                    }
                }

                ProceduralMeshRenderer[] hosts = Find<ProceduralMeshRenderer>(scene).ToArray();
                Assert.That(hosts, Has.Length.EqualTo(5));
                foreach (ProceduralMeshRenderer host in hosts)
                {
                    Assert.That(host.IsGenerated, Is.True, $"{host.name}: {host.GenerationError}");
                    Assert.That(host.ChannelProblems, Is.Empty, $"{host.name}: {string.Join("; ", host.ChannelProblems)}");
                }

                ProceduralMeshRenderer blob = hosts.Single(host => host.name.StartsWith("Frost"));
                AttributeWeightSource front = blob.GetComponent<AttributeWeightSource>();
                MaterialPropertyControlSlot coat = blob.GetComponentInChildren<MaterialPropertyControlSlot>();
                int position = front.IndexOf("procgeo.attributeWeight.position");

                // The brightest each dynamic channel component has been, per host.
                Dictionary<ProceduralMeshRenderer, float[]> brightest = hosts.ToDictionary(
                    host => host, host => new float[host.ChannelLayout.DynamicStride / sizeof(float)]);
                float swelling = 0f;
                int frame = 0;
                for (double time = 0; time < 7.0; time += Frame, frame++)
                {
                    director.time = time;
                    director.Evaluate();
                    target.Evaluate();
                    foreach (ProceduralMeshRenderer host in hosts)
                    {
                        if (host.PathDeformation != null) host.StepPathDeformation(Frame);
                        else host.StepSurfaceDeformation(Frame);
                        host.StepChannels(Frame);
                    }
                    if (frame % 10 != 9)
                        continue;

                    // One signal places the front for the deformer and the coat.
                    Assert.That(front.TryGetOverride(position, out Vector3 routed), Is.True, "The front's position is routed.");
                    Assert.That(coat.TryReadBlock("material.frostPosition", out Vector4 written), Is.True);
                    Assert.That(written.x, Is.EqualTo(routed.x).Within(1e-5f), $"Coat and front at {time:0.00} s");

                    foreach (ProceduralMeshRenderer host in hosts)
                    {
                        float[] stream = new float[host.VertexCount * brightest[host].Length];
                        host.Resource.DynamicChannels.GetData(stream);
                        for (int index = 0; index < stream.Length; index++)
                        {
                            int component = index % brightest[host].Length;
                            brightest[host][component] = Mathf.Max(brightest[host][component], stream[index]);
                        }
                    }
                    swelling = Mathf.Max(swelling, Swelling(blob));
                }

                Assert.That(swelling, Is.GreaterThan(0.03f), "The frost swells the blob.");
                foreach (ProceduralMeshRenderer host in hosts)
                {
                    foreach (ChannelDescriptor channel in host.ChannelLayout.Channels)
                    {
                        if (channel.Rate != ChannelRate.Dynamic)
                            continue;
                        int component = host.ChannelLayout.Offset(channel) / sizeof(float);
                        Assert.That(brightest[host][component], Is.GreaterThan(0.05f), $"{host.name}: {channel.Name} lights");
                    }
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>The largest distance a point of the host has moved from rest.</summary>
        private static float Swelling(ProceduralMeshRenderer host)
        {
            float[] live = new float[host.VertexCount * 6];
            host.Resource.Live.DynamicVertices.GetData(live);
            Vector3[] rest = new Vector3[host.VertexCount];
            host.Resource.Attributes.Require(AttributeIds.RestPosition).Buffer.GetData(rest);
            float largest = 0f;
            for (int point = 0; point < rest.Length; point++)
            {
                Vector3 moved = new(live[point * 6] - rest[point].x, live[point * 6 + 1] - rest[point].y,
                    live[point * 6 + 2] - rest[point].z);
                largest = Mathf.Max(largest, moved.magnitude);
            }
            return largest;
        }

        private static IEnumerable<T> Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));
    }
}
