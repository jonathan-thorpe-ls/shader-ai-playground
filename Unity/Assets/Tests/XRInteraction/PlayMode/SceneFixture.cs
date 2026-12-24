using System.Collections;
using System.IO;
using NUnit.Framework;
using Sonosthesia.XR;
using Sonosthesia.XRInteraction.Demos;
using Unity.Profiling;
using Unity.XR.CoreUtils;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR;

namespace Sonosthesia.XRInteraction.SceneTests
{
    /// <summary>What the tests of the section's scenes share: the scene, each frame 1/72 s of its time; pictures; a frame at rest.</summary>
    public abstract class SceneFixture
    {
        protected abstract string ScenePath { get; }

        /// <summary>Set to a folder to keep pictures from the head's camera, to be looked at.</summary>
        private static string Captures => System.Environment.GetEnvironmentVariable("SONOSTHESIA_XR_CAPTURES")
            ?? UnityEditor.EditorPrefs.GetString("Sonosthesia.XR.Captures", "");

        protected IEnumerator Load()
        {
            Time.captureDeltaTime = 1f / 72f;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            SceneManager.SetActiveScene(SceneManager.GetSceneByPath(ScenePath));
            Assert.IsFalse(XRSettings.isDeviceActive, "XR never starts by itself.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded) yield break;
            SceneManager.SetActiveScene(SceneManager.GetSceneAt(0));
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        /// <summary>The rig with devices that are there and still: neither the show nor the Toolkit's simulator.</summary>
        protected static SimulationDirector Still()
        {
            SimulationDirector director = Object.FindAnyObjectByType<SimulationDirector>();
            director.enabled = false;
            director.Simulator.SetActive(false);
            director.Devices.gameObject.SetActive(true);
            return director;
        }

        /// <summary>
        /// Nobody holds, points or presses (Phase 1, rule 6). The counter sees all the Editor does on the
        /// main thread, now and then more: what a script allocates each time shows in every frame.
        /// </summary>
        protected IEnumerator AtRest(XRMode mode, System.Action<XRWorkspace> prepare = null)
        {
            yield return Load();
            Scene scene = SceneManager.GetActiveScene();
            Still();
            yield return null;
            XRWorkspace workspace = XRWorkspace.Of(scene);
            workspace.SetMode(mode);
            prepare?.Invoke(workspace);
            long[] rest = new long[1], empty = new long[1], noRig = new long[1];
            yield return LeastInAFrame(rest);
            GameObject rig = Object.FindAnyObjectByType<XROrigin>().gameObject;
            // With no camera at all the Game view draws a notice, which allocates and would hide as much of ours.
            GameObject camera = new("Camera", typeof(Camera));
            rig.SetActive(false);
            yield return LeastInAFrame(noRig);
            foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(root == camera);
            yield return LeastInAFrame(empty);
            // The measure itself, shown to see one allocation a frame.
            GameObject one = new("Allocates");
            one.AddComponent<AllocatesOnce>();
            long[] seen = new long[1];
            yield return LeastInAFrame(seen);
            Object.Destroy(one);
            string found = $"{scene.name} at rest, {mode}: {rest[0]} allocations a frame; without the rig {noRig[0]}; with the whole scene off {empty[0]}; with one script that allocates once {seen[0]}.";
            TestContext.WriteLine(found);
            Debug.Log(found);
            Assert.AreEqual(empty[0] + 1, seen[0], "The measure does not see one allocation. " + found);
            Assert.LessOrEqual(rest[0], empty[0], found);
        }

        private sealed class AllocatesOnce : MonoBehaviour
        {
            private object _made;
            private void Update() => _made = new object();
        }

        /// <summary>The fewest allocations of the main thread in one of many frames.</summary>
        private static IEnumerator LeastInAFrame(long[] least)
        {
            for (int i = 0; i < 40; i++) yield return null;
            using ProfilerRecorder recorder = new(ProfilerCategory.Memory, "GC.Alloc", 1,
                ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
            least[0] = long.MaxValue;
            for (int i = 0; i < 100; i++)
            {
                yield return null;
                // The first value may be of a frame before the counter ran.
                if (i > 1 && recorder.Count > 0) least[0] = System.Math.Min(least[0], recorder.GetSample(0).Count);
            }
        }

        /// <summary>The number the scene's name begins with, for the names of its pictures.</summary>
        private static string Number => SceneManager.GetActiveScene().name.Split(' ')[0];

        protected static void CaptureSimulator(string name)
        {
            if (!string.IsNullOrEmpty(Captures)) ScreenCapture.CaptureScreenshot(Path.Combine(Captures, $"{Number} Simulator {name}.png"));
        }

        protected static void Capture(string name)
        {
            if (string.IsNullOrEmpty(Captures)) return;
            Camera camera = Object.FindAnyObjectByType<XROrigin>().Camera;
            RenderTexture texture = new(1280, 800, 24);
            RenderTexture target = camera.targetTexture, active = RenderTexture.active;
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            Texture2D picture = new(texture.width, texture.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            picture.Apply();
            camera.targetTexture = target;
            RenderTexture.active = active;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
            File.WriteAllBytes(Path.Combine(Captures, $"{Number} {name.Replace(':', '-')}.png"), picture.EncodeToPNG());
            Object.Destroy(picture);
            texture.Release();
            Object.Destroy(texture);
        }
    }
}
