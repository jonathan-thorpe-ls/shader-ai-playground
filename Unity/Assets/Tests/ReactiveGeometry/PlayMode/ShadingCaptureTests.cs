using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.PlayModeTests
{
    /// <summary>
    /// Reactive Geometry Phase 9 (plan §5.1, "Captures"): the contact scenes played at a fixed 60
    /// frames a second (<c>Time.captureFramerate</c>, so one fixed step a frame and the same frames
    /// every run), each camera rendered at fixed frames into
    /// <c>Temp/ReactiveGeometryScenes/p9_&lt;label&gt;_&lt;scene&gt;_&lt;frame&gt;.png</c>, and the share
    /// of lit vertices whose emission clips (C6) read from every membrane's wave. The label is
    /// <c>before</c>, or the first line of <c>Temp/ReactiveGeometryScenes/capture_label.txt</c>.
    /// For the owner's eye; not committed. Explicit.
    /// </summary>
    public sealed class ShadingCaptureTests
    {
        public const string Category = "ProcGeoShading";
        private const string Folder = "Temp/ReactiveGeometryScenes";
        private static readonly int[] CaptureFrames = { 60, 120, 180 };

        private static IEnumerable<TestCaseData> Scenes() =>
            ReactiveGeometryDemoCatalogue.Scenes
                .Where(scene => scene.Action is DemoAction.ContactStrikes or DemoAction.WaveStrikes)
                .Select(scene => new TestCaseData(scene).SetName($"Capture_{scene.Path.Replace('/', '_')}").Returns(null));

        private static string Label
        {
            get
            {
                string path = Path.Combine(Folder, "capture_label.txt");
                if (!File.Exists(path)) return "before";
                string line = File.ReadLines(path).FirstOrDefault()?.Trim();
                return string.IsNullOrEmpty(line) ? "before" : line;
            }
        }

        [UnityTest, Explicit, Category(Category), TestCaseSource(nameof(Scenes))]
        public IEnumerator CapturesTheScene(DemoScene demo)
        {
#if UNITY_EDITOR
            Assume.That(SystemInfo.supportsComputeShaders);
            if (!File.Exists(demo.AssetPath))
                Assert.Ignore($"{demo.AssetPath} does not exist.");
            string label = Label;
            string name = demo.Path.Replace('/', '_');
            Directory.CreateDirectory(Folder);
            int previousCapture = Time.captureFramerate;
            Time.captureFramerate = 60;
            try
            {
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    demo.AssetPath, new LoadSceneParameters(LoadSceneMode.Single));
                int frame = 0;
                List<string> lines = new();
                foreach (int target in CaptureFrames)
                {
                    while (frame < target)
                    {
                        yield return null;
                        frame++;
                    }
                    yield return new WaitForEndOfFrame();
                    Capture(Path.Combine(Folder, $"p9_{label}_{name}_{target}.png"));
                    lines.AddRange(Clipping(demo, target));
                }
                File.AppendAllLines(Path.Combine(Folder, $"p9_{label}_clipped.txt"), lines);
                foreach (string line in lines) TestContext.WriteLine(line);
            }
            finally
            {
                Time.captureFramerate = previousCapture;
            }
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        private static void Capture(string path)
        {
            Camera camera = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
            Assert.That(camera, Is.Not.Null, "a camera");
            RenderTexture target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            RenderTexture previous = camera.targetTexture;
            RenderTexture active = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                Texture2D image = new(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        /// <summary>
        /// C6: the share of lit vertices whose emission (glow channel x material intensity, after the
        /// material's soft knee where it has one, Phase 9 R6) is over 1 in a channel, before tone
        /// mapping. What the display shows is read from the captures.
        /// </summary>
        private static IEnumerable<string> Clipping(DemoScene demo, int frame)
        {
            foreach (DemoHost expected in demo.Hosts)
            {
                GameObject host = GameObject.Find(expected.ObjectName);
                if (host == null) continue;
                SurfaceWave wave = host.GetComponentInChildren<SurfaceWave>();
                ProceduralMeshRenderer renderer = host.GetComponent<ProceduralMeshRenderer>();
                if (wave == null || wave.Stage == null || renderer == null) continue;
                SurfaceWaveChannelEffect effect = host.GetComponentInChildren<SurfaceWaveChannelEffect>();
                float gain = effect != null ? effect.Gain : 1f;
                Material material = renderer.Material;
                float intensity = material != null && material.HasProperty("_GlowIntensity") ? material.GetFloat("_GlowIntensity") : 1f;
                bool knee = material != null && material.HasProperty("_KneeStart") && material.HasProperty("_KneeLimit");
                float start = knee ? material.GetFloat("_KneeStart") : float.MaxValue;
                float limit = knee ? material.GetFloat("_KneeLimit") : float.MaxValue;
                float Knee(float m)
                {
                    float over = Mathf.Max(m - start, 0f);
                    return over <= 0f ? m : start + over / (1f + over / Mathf.Max(limit - start, 1e-6f));
                }
                Vector4[] values = new Vector4[wave.Stage.VertexCount];
                wave.Stage.Values.GetData(values);
                float peak = 0f;
                foreach (Vector4 v in values) peak = Mathf.Max(peak, Mathf.Max(v.y, Mathf.Max(v.z, v.w)));
                int lit = 0, clipped = 0;
                foreach (Vector4 v in values)
                {
                    float m = Mathf.Max(v.y, Mathf.Max(v.z, v.w));
                    if (peak <= 0f || m < 0.01f * peak) continue;
                    lit++;
                    if (Knee(m * gain * intensity) > 1f) clipped++;
                }
                yield return string.Format(CultureInfo.InvariantCulture,
                    "{0}\t{1}\tframe {2}\tlit {3}\tclipped {4}\tshare {5:0.000}\tpeak emission {6:0.00}",
                    demo.Path, expected.ObjectName, frame, lit, clipped, lit > 0 ? (float)clipped / lit : 0f, Knee(peak * gain * intensity));
            }
        }
    }
}
