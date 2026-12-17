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
    /// <c>09_ImportedShapes</c> (model importer phase 2, M13), played from code: every route
    /// reaches its slot, every host plays its shape keys, the blob's swell is driven past 1
    /// and below 0 and the bounds still hold the mesh, the swallowing tentacle's band lights,
    /// and the coral's tips open and close again.
    /// </summary>
    public sealed class ImportedShapesSceneTests
    {
        private const string ScenePath = "Assets/Scenes/ModelImporter/09_ImportedShapes.unity";
        private const float Frame = 1f / 30f;

        [Test]
        public void EveryRouteReachesItsSlot_AndEveryModelPlaysItsShapes()
        {
            if (!File.Exists(ScenePath))
                Assert.Ignore($"{ScenePath} does not exist: run Sonosthesia > Model Importer > Create Imported Shapes Demo.");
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
                    GeometryControlSlots slots = route.Target as GeometryControlSlots;
                    Assert.That(slots, Is.Not.Null, $"{route.Output} goes to a {route.Target?.GetType().Name}.");
                    Assert.That(slots.Problem, Is.Null.Or.Empty, $"{route.Output}: {slots.Problem}");
                    Assert.That(slots.Target.IndexOf(route.Slot), Is.Not.Negative, $"{route.Output} → {route.Slot}");
                }

                ProceduralMeshRenderer[] hosts = Find<ProceduralMeshRenderer>(scene).ToArray();
                Assert.That(hosts, Has.Length.EqualTo(3));
                foreach (ProceduralMeshRenderer host in hosts)
                {
                    Assert.That(host.IsGenerated, Is.True, $"{host.name}: {host.GenerationError}");
                    Assert.That(host.Shapes, Is.Not.Null, $"{host.name} has shapes");
                    Assert.That(host.ChannelProblems, Is.Empty, $"{host.name}: {string.Join("; ", host.ChannelProblems)}");
                }
                ShapeKeyDeformer[] keys = Find<ShapeKeyDeformer>(scene).ToArray();
                Assert.That(keys, Has.Length.EqualTo(6));
                foreach (ShapeKeyDeformer key in keys)
                {
                    ProceduralMeshRenderer host = key.GetComponentInParent<ProceduralMeshRenderer>();
                    Assert.That(key.ProblemFor(host, host.Resource), Is.Null, $"{key.name}: {key.Shape}");
                }

                ProceduralMeshRenderer blob = hosts.Single(host => host.name.Contains("Blob"));
                ProceduralMeshRenderer tentacle = hosts.Single(host => host.name.Contains("Tentacle"));
                ProceduralMeshRenderer coral = hosts.Single(host => host.name.Contains("Coral"));
                ShapeKeyDeformer swell = keys.Single(key => key.Shape == "Swell");

                float lowestSwell = float.MaxValue, highestSwell = float.MinValue;
                float blobReach = 0f, coralOpen = 0f, tentacleGlow = 0f;
                int frame = 0;
                for (double time = 0; time < 7.9; time += Frame, frame++)
                {
                    director.time = time;
                    director.Evaluate();
                    target.Evaluate();
                    foreach (ProceduralMeshRenderer host in hosts)
                    {
                        if (host.PathDeformation != null) host.StepPathDeformation(Frame);
                        else host.StepSurfaceDeformation(Frame);
                        if (host.ChannelLayout.HasDynamic)
                            host.StepChannels(Frame);
                    }
                    lowestSwell = Mathf.Min(lowestSwell, swell.EffectiveWeight);
                    highestSwell = Mathf.Max(highestSwell, swell.EffectiveWeight);
                    if (frame % 10 != 9)
                        continue;

                    Assert.That(blob.Shapes.LayerCount, Is.GreaterThanOrEqualTo(3), $"blob layers at {time:0.00} s");
                    Assert.That(tentacle.Shapes.LayerCount, Is.EqualTo(1), $"bulge at {time:0.00} s");
                    Bounds bounds = blob.Resource.Mesh.bounds;
                    foreach (Vector3 point in Live(blob))
                        Assert.That(bounds.Contains(point), Is.True, $"blob bounds at {time:0.00} s: {point}");
                    blobReach = Mathf.Max(blobReach, Moved(blob));
                    coralOpen = Mathf.Max(coralOpen, Moved(coral));
                    float[] glow = new float[tentacle.VertexCount * tentacle.ChannelLayout.DynamicStride / sizeof(float)];
                    tentacle.Resource.DynamicChannels.GetData(glow);
                    tentacleGlow = Mathf.Max(tentacleGlow, glow.Max());
                }

                Assert.That(lowestSwell, Is.LessThan(0f), "The swell is driven below 0.");
                Assert.That(highestSwell, Is.GreaterThan(1f), "The swell is driven past 1.");
                Assert.That(highestSwell, Is.LessThanOrEqualTo(swell.WeightRange.y));
                Assert.That(blobReach, Is.GreaterThan(0.2f), "The blob's shapes move it.");
                Assert.That(tentacleGlow, Is.GreaterThan(0.5f), "The swallowing band lights.");
                Assert.That(coralOpen, Is.GreaterThan(0.05f), "The coral's tips open.");
                // At the end of the loop the front is back below the base: the tips are closed.
                Assert.That(Moved(coral), Is.LessThan(1e-3f), "The coral's tips close again.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Vector3[] Live(ProceduralMeshRenderer host)
        {
            float[] live = new float[host.VertexCount * 6];
            host.Resource.Live.DynamicVertices.GetData(live);
            Vector3[] points = new Vector3[host.VertexCount];
            for (int point = 0; point < points.Length; point++)
                points[point] = new Vector3(live[point * 6], live[point * 6 + 1], live[point * 6 + 2]);
            return points;
        }

        /// <summary>The largest distance a point of the host is from rest.</summary>
        private static float Moved(ProceduralMeshRenderer host)
        {
            Vector3[] live = Live(host);
            Vector3[] rest = new Vector3[host.VertexCount];
            host.Resource.Attributes.Require(AttributeIds.RestPosition).Buffer.GetData(rest);
            float largest = 0f;
            for (int point = 0; point < rest.Length; point++)
                largest = Mathf.Max(largest, Vector3.Distance(live[point], rest[point]));
            return largest;
        }

        private static IEnumerable<T> Find<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));
    }
}
