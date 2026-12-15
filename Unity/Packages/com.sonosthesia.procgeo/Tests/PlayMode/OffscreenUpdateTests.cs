using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// A host with Update When Offscreen off does no GPU work while no camera sees its
    /// mesh, keeps its clocks running, and is brought to the present by the render that
    /// sees it again. The test owns the only camera that can see the layer it uses and
    /// renders it by hand, so what is visible does not depend on the Editor's windows.
    /// </summary>
    public sealed class OffscreenUpdateTests
    {
        private const int Layer = 30;

        [UnityTest]
        public IEnumerator HostOutOfView_SkipsUpdates_AndIsCurrentWhenSeenAgain()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
#if UNITY_EDITOR
            int sceneLayers = UnityEditor.Tools.visibleLayers;
            UnityEditor.Tools.visibleLayers &= ~(1 << Layer);
#endif
            RenderTexture texture = new(64, 64, 16);
            GameObject cameraObject = new("Offscreen Test Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = texture;
            camera.cullingMask = 1 << Layer;
            ProceduralMeshRenderer gated = CreateHost("Gated", new Vector3(-1f, 0f, 10f));
            gated.UpdateWhenOffscreen = false;
            ProceduralMeshRenderer always = CreateHost("Always", new Vector3(1f, 0f, 10f));
            try
            {
                Assert.That(always.UpdateWhenOffscreen, Is.True, "Hosts keep updating unless told otherwise.");

                // In view.
                for (int frame = 0; frame < 3; frame++)
                {
                    yield return null;
                    camera.Render();
                }
                Assert.That(gated.SkippedUpdateCount, Is.LessThanOrEqualTo(1), "Only the frame before it was first drawn.");
                AssertSame(gated.CaptureLivePathPositions(), always.CaptureLivePathPositions(), "in view");

                // Out of view: the camera turns its back.
                cameraObject.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                yield return null;
                camera.Render();
                int skipped = gated.SkippedUpdateCount;
                float clock = gated.PathDeformationTime;
                Vector3[] left = gated.CaptureLivePathPositions();
                Vector3[] leftAlways = always.CaptureLivePathPositions();
                for (int frame = 0; frame < 5; frame++)
                {
                    yield return null;
                    camera.Render();
                }
                Assert.That(gated.SkippedUpdateCount, Is.EqualTo(skipped + 5));
                Assert.That(gated.PathDeformationTime, Is.GreaterThan(clock), "The clock runs on.");
                Assert.That(gated.PathDeformationTime, Is.EqualTo(always.PathDeformationTime).Within(1e-5f));
                AssertSame(gated.CaptureLivePathPositions(), left, "out of view");
                Assert.That(always.SkippedUpdateCount, Is.Zero);
                Assert.That(Moved(always.CaptureLivePathPositions(), leftAlways), Is.GreaterThan(1e-3f),
                    "A host that updates when offscreen keeps moving.");

                // In view again: the render that sees it brings it to the present.
                cameraObject.transform.rotation = Quaternion.identity;
                camera.Render();
                Vector3[] seen = gated.CaptureLivePathPositions();
                Assert.That(Moved(seen, left), Is.GreaterThan(1e-3f));
                AssertSame(seen, always.CaptureLivePathPositions(), "seen again");
                skipped = gated.SkippedUpdateCount;
                yield return null;
                camera.Render();
                Assert.That(gated.SkippedUpdateCount, Is.EqualTo(skipped));
                AssertSame(gated.CaptureLivePathPositions(), always.CaptureLivePathPositions(), "back in view");
            }
            finally
            {
                Object.Destroy(gated.gameObject);
                Object.Destroy(always.gameObject);
                Object.Destroy(cameraObject);
                texture.Release();
                Object.Destroy(texture);
#if UNITY_EDITOR
                UnityEditor.Tools.visibleLayers = sceneLayers;
#endif
            }
            yield return null;
        }

        private static ProceduralMeshRenderer CreateHost(string name, Vector3 position)
        {
            GameObject gameObject = new(name) { layer = Layer };
            gameObject.transform.position = position;
            ProceduralMeshRenderer host = gameObject.AddComponent<ProceduralMeshRenderer>();
            ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
            settings.uSegments = 16;
            settings.vSegments = 8;
            host.SetGeneratorSettings(new ParametricGeneratorSettings(ParametricGeometryType.LineTube, settings));
            // A travelling wave: the shape depends on the host's clock.
            PathWaveDeformer wave = gameObject.AddComponent<PathWaveDeformer>();
            wave.Amplitude = 0.2f;
            host.RefreshDeformers();
            Assert.That(host.PathDeformation, Is.Not.Null, host.GenerationError);
            return host;
        }

        private static float Moved(Vector3[] values, Vector3[] from)
        {
            float largest = 0f;
            for (int index = 0; index < values.Length; index++)
                largest = Mathf.Max(largest, Vector3.Distance(values[index], from[index]));
            return largest;
        }

        private static void AssertSame(Vector3[] actual, Vector3[] expected, string when) =>
            Assert.That(Moved(actual, expected), Is.LessThan(1e-5f), when);
    }
}
