using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Visuals.Channels;
using Sonosthesia.Visuals.Demos;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

namespace Sonosthesia.Visuals.PlayModeTests
{
    /// <summary>
    /// The scenes and the opened samples as they run. Pictures go to <c>Temp/VisualsScenes</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    [PrebuildSetup("Sonosthesia.Visuals.SceneTests.OriginalSamples, Sonosthesia.Visuals.SceneTests")]
    [PostBuildCleanup("Sonosthesia.Visuals.SceneTests.OriginalSamples, Sonosthesia.Visuals.SceneTests")]
    public sealed class VisualsPlayModeTests
    {
        private const string Folder = "Assets/Scenes/Visuals/Phase1";
        private const string Originals = "Assets/TestTemporary/VisualsOriginals";
        private const string ResultFolder = "Temp/VisualsScenes";

        // A passage with kicks, for each scene's first track.
        private static readonly (string scene, double time)[] Scenes = { ("01 Periodic Ribbons", 30), ("02 Flowing Ribbons", 62), ("03 Swarm", 62),
            ("04 Dissolving Lion", 32), ("05 Mushrooms", 32), ("06 Roses", 32), ("07 Darts", 62), ("08 Hologram", 66), ("09 Hex Tiles", 62),
            ("10 Ocean", 62), ("11 Flag", 62), ("12 Grass", 66), ("13 Shapes", 62), ("14 Flow", 32), ("15 Windows", 66) };
        private static IEnumerable<TestCaseData> SceneCases() => Scenes.Select(s => new TestCaseData(s.scene, s.time).Returns(null));

        private readonly List<Object> _made = new();
        private float _volume;
        private bool _background;
#if UNITY_EDITOR
        private bool _async;
#endif

        [SetUp]
        public void SetUp()
        {
            _volume = AudioListener.volume;
            AudioListener.volume = 0f;
            _background = Application.runInBackground;
            Application.runInBackground = true;
#if UNITY_EDITOR
            // A shader compiled in the background leaves the first pictures empty.
            _async = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made) Object.Destroy(made);
            _made.Clear();
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = _async;
#endif
            AudioListener.volume = _volume;
            Application.runInBackground = _background;
        }

        [UnityTest, TestCaseSource(nameof(SceneCases))]
        public IEnumerator Scene_FollowsMusicAndTouch_AndRestsWithoutThem(string name, double time)
        {
            yield return Load($"{Folder}/{name}.unity");
            yield return null;
            var stage = Object.FindAnyObjectByType<VisualsStage>();
            VisualControls[] all = Object.FindObjectsByType<VisualControls>();
            var targets = Object.FindObjectsByType<ChannelVisualTarget>();
            stage.Seek(time);
            bool moved = false;
            int streams = 0;
            for (float until = Time.time + 3f; Time.time < until;)
            {
                yield return null;
                foreach (VisualControls controls in all) for (int i = 0; i < controls.Controls.Count; i++)
                    moved |= (controls.OutputOf(i) - controls.Controls[i].rest).magnitude > 0.1f;
                foreach (ChannelVisualTarget target in targets) streams = Math.Max(streams, target.Channel?.LiveCount ?? 0);
            }
            foreach (ChannelVisualTarget target in targets) Assert.That(target.Problems, Is.Empty, target.name);
            Assert.That(stage.Target.Problems, Is.Empty);
            yield return new WaitForEndOfFrame(); // What a script draws, such as the field, is there then.
            Save(Shoot(Camera.main), name);
            Assert.That(moved, Is.True, "The music moved no control.");
            Assert.That(streams, Is.GreaterThan(0), "The script touched nothing.");
            var effect = Object.FindAnyObjectByType<VisualEffect>();
            if (effect != null) Assert.That(effect.aliveParticleCount, Is.GreaterThan(0));

            stage.Music = false;
            stage.Touch = false;
            yield return new WaitForSeconds(Mathf.Max(1f, all.Max(c => c.ReturnTime) * 6f));
            foreach (VisualControls controls in all) for (int i = 0; i < controls.Controls.Count; i++)
            {
                VisualControl control = controls.Controls[i];
                // A rate's rest is a speed of nothing; the place it has come to stays.
                if (control.mode != VisualControlMode.Rate)
                    Assert.That((controls.OutputOf(i) - control.rest).magnitude, Is.LessThan(0.02f * (1f + control.rest.magnitude)), control.name);
            }
        }

        // The frame looked at is one where the effect shows most of what it does, and the camera one that sees it.
        private static readonly (string sample, int frames, Vector3 eye, Vector3 at)[] Effects =
        {
            ("PeriodicRibbons/MultiStripsPeriodicBurst", 90, new Vector3(0f, 1.5f, -5f), new Vector3(0f, 1.5f, 0f)),
            ("FlowingRibbons/MultiStripsSpawnRate", 120, new Vector3(0f, 1.5f, -5f), new Vector3(0f, 1.5f, 0f)),
            ("Swarm/OrientAdvanced", 90, new Vector3(0f, 1.5f, -5f), new Vector3(0f, 1.5f, 0f)),
            ("DissolvingLion/SampleMesh", 200, new Vector3(0f, 1f, -2.6f), new Vector3(0f, 0.8f, 0f)),
            ("Mushrooms/StripGPUEvent", 270, new Vector3(0f, 1.2f, -3f), new Vector3(0f, 0.8f, 0f)),
            ("Roses/PivotAdvanced", 420, new Vector3(0f, 1.4f, -2f), new Vector3(0f, 1f, 0f)),
            ("Darts/TriggerEventCollide", 130, new Vector3(0.6f, 0.2f, 1.6f), Vector3.zero),
            ("Hologram/TexIndexAdvanced", 200, new Vector3(0f, 1.2f, -3f), new Vector3(0f, 1f, 0f))
        };
        private static IEnumerable<TestCaseData> EffectCases() => Effects.Select((e, i) => new TestCaseData(i).SetName($"AtRest_TheOpenedEffect_IsUnitys({e.sample.Split('/')[0]})").Returns(null));

        [UnityTest, TestCaseSource(nameof(EffectCases))]
        public IEnumerator AtRest_TheOpenedEffect_IsUnitys(int index)
        {
            (string sample, int frames, Vector3 eye, Vector3 at) = Effects[index];
            Time.captureFramerate = 60;
            string name = sample.Split('/')[0], opened = $"{Folder}/Samples/{sample}.vfx", original = $"{Originals}/{sample}.vfx";
            Camera camera = Eye(eye, at);
            Light sun = Keep(new GameObject("Light")).AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            // One after the other at one place: Unity's several times, for what its runs differ by, then the opened copy.
            // Two runs of the mushrooms are 1.5 to 3.5 % of the pixels apart, so two would say little about them.
            int runs = name == "Mushrooms" ? 4 : 2;
            var pictures = new List<Color[]>();
            foreach (string path in Enumerable.Repeat(original, runs).Append(opened))
            {
                VisualEffect effect = Effect(path);
                effect.Reinit();
                yield return Frames(frames);
                Texture2D shot = Shoot(camera);
                Save(shot, $"Rest {name} {(pictures.Count < runs ? "Unity" : "opened")}");
                pictures.Add(shot.GetPixels());
                Object.DestroyImmediate(effect.gameObject);
            }
            Assert.That(pictures[0].Count(p => p.maxColorComponent > 0.05f), Is.GreaterThan(200), "The original shows nothing.");
            float own = 0f, copy = 1f;
            for (int a = 0; a < runs; a++)
            {
                copy = Mathf.Min(copy, Different(pictures[a], pictures[runs]));
                for (int b = a + 1; b < runs; b++) own = Mathf.Max(own, Different(pictures[a], pictures[b]));
            }
            Assert.That(copy, Is.LessThanOrEqualTo(own + 0.002f), $"The originals differ in up to {own:P2} of the pixels.");
        }

        // The object each is on, how it stands and where the camera is.
        private static readonly (string name, string shader, string model, PrimitiveType shape, string keyword, Vector3 eye)[] Surfaces =
        {
            ("DartBoard", "Darts/SG_DartBoard", "Darts/ST_DartBoard.fbx", default, null, new Vector3(0f, 0f, 1.8f)),
            ("Ocean", "Ocean/GerstnerWave", "Ocean/waterPlane2x2.fbx", default, null, new Vector3(0f, 1.2f, -2f)),
            ("Flag", "Flag/AnimatedFlag", "Flag/flag.fbx", default, null, new Vector3(0f, 0f, 2f)),
            ("Grass", "Grass/BendDeformer", "Grass/grass_bladeNoLOD10.fbx", default, null, new Vector3(0f, 0.2f, -0.5f)),
            ("Shapes Ellipse", "Shapes/SDFShapes", null, PrimitiveType.Quad, "_SHAPE_ELLIPSE", new Vector3(0f, 0f, -1.4f)),
            ("Shapes Polygon", "Shapes/SDFShapes", null, PrimitiveType.Quad, "_SHAPE_POLYGON", new Vector3(0f, 0f, -1.4f)),
            ("Shapes Rectangle", "Shapes/SDFShapes", null, PrimitiveType.Quad, "_SHAPE_RECTANGLE", new Vector3(0f, 0f, -1.4f)),
            ("Shapes Rounded Polygon", "Shapes/SDFShapes", null, PrimitiveType.Quad, "_SHAPE_ROUNDED_POLYGON", new Vector3(0f, 0f, -1.4f)),
            ("Shapes Rounded Rectangle", "Shapes/SDFShapes", null, PrimitiveType.Quad, "_SHAPE_ROUNDED_RECTANGLE", new Vector3(0f, 0f, -1.4f)),
            ("Flow", "Flow/FlowMapping", null, PrimitiveType.Quad, "_TEMPORAL_MODE_TIME_ONLY", new Vector3(0f, 0f, -1.4f)),
            ("Windows", "Windows/InteriorCubemapping", null, PrimitiveType.Cube, null, new Vector3(1f, 0.6f, -1.6f))
        };
        private static IEnumerable<TestCaseData> SurfaceCases() => Surfaces.Select((c, i) => new TestCaseData(i).SetName($"AtRest_TheOpenedSurface_IsUnitys({c.name})").Returns(null));

        [UnityTest, TestCaseSource(nameof(SurfaceCases))]
        public IEnumerator AtRest_TheOpenedSurface_IsUnitys(int index)
        {
            var c = Surfaces[index];
            var made = Keep(new GameObject(c.name));
            var filter = made.AddComponent<MeshFilter>();
            var renderer = made.AddComponent<MeshRenderer>();
            if (c.model != null) filter.sharedMesh = MeshNamed($"{Originals}/{c.model}", c.name == "DartBoard" ? "ST_DartBoard" : null);
            else
            {
                GameObject shape = Keep(GameObject.CreatePrimitive(c.shape));
                filter.sharedMesh = shape.GetComponent<MeshFilter>().sharedMesh;
                shape.SetActive(false);
            }
            Light sun = Keep(new GameObject("Light")).AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(0.2f, -0.6f, -Mathf.Sign(c.eye.z)));
            Vector3 centre = made.transform.TransformPoint(filter.sharedMesh.bounds.center);
            Camera eye = Eye(centre + c.eye, centre);
            eye.nearClipPlane = 0.05f;
            yield return new WaitForSeconds(0.7f);
            // The clock stands, so that both are at one moment of their motion.
            Time.timeScale = 0f;
            var looks = new List<Color[]>();
            foreach (string folder in new[] { Originals, $"{Folder}/Samples" })
            {
                Material material = Keep(new Material(Asset<Shader>($"{folder}/{c.shader}.shadergraph")));
                if (c.keyword != null)
                {
                    foreach (string keyword in material.shaderKeywords) material.DisableKeyword(keyword);
                    material.EnableKeyword(c.keyword);
                }
                renderer.sharedMaterial = material;
                yield return Frames(2); // A new material's values reach the renderer with the next frame.
                Texture2D shot = Shoot(eye);
                Save(shot, $"Rest {c.name} {(folder == Originals ? "Unity" : "opened")}");
                looks.Add(shot.GetPixels());
            }
            Color[] original = looks[0], opened = looks[1];
            Assert.That(original.Count(p => p.maxColorComponent > 0.05f), Is.GreaterThan(200), "The original shows nothing.");
            Assert.That(Different(original, opened), Is.LessThan(0.001f));
        }

        [UnityTest]
        public IEnumerator AtRest_TheOpenedTiles_AreUnitys()
        {
            Camera eye = Eye(new Vector3(0f, 9f, -7f), Vector3.zero);
            GameObject floor = Floor($"{Originals}/HexTiles/HexGrid.shadergraph");
            yield return Frames(3);
            Color[] original = Shoot(eye).GetPixels();
            floor.GetComponent<Renderer>().material = new Material(Asset<Shader>($"{Folder}/Samples/HexTiles/HexGrid.shadergraph"));
            yield return Frames(3);
            Assert.That(original.Count(p => p.maxColorComponent > 0.05f), Is.GreaterThan(200), "The original shows nothing.");
            Assert.That(Different(original, Shoot(eye).GetPixels()), Is.LessThan(0.001f));
        }

        [UnityTest]
        public IEnumerator APoint_LightsTheTilesWhereItIs_AndNotFarFromIt()
        {
            Time.captureFramerate = 60;
            Camera eye = Eye(new Vector3(0f, 9f, -0.01f), Vector3.zero);
            GameObject floor = Floor($"{Folder}/Samples/HexTiles/HexGrid.shadergraph");
            var points = floor.AddComponent<VisualPoints>();
            points.Configure(VisualPoints.MaterialCapacity, 1f, null, new Renderer[] { floor.GetComponent<Renderer>() });
            yield return Frames(3);
            Texture2D before = Shoot(eye);
            points.Begin(new Vector3(-2f, 0f, 0f), Vector3.up, 1f, 0f, 0.2f);
            yield return Frames(3);
            Texture2D after = Shoot(eye);
            Vector3 near = eye.WorldToViewportPoint(new Vector3(-2f, 0f, 0f)), far = eye.WorldToViewportPoint(new Vector3(3f, 0f, 0f));
            Assert.That(Change(before, after, near), Is.GreaterThan(0.05f), "The patch may hold some of the dark line between tiles.");
            Assert.That(Change(before, after, far), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator ALaunch_MakesParticles()
        {
            Time.captureFramerate = 60;
            VisualEffect effect = Effect($"{Folder}/Samples/PeriodicRibbons/MultiStripsPeriodicBurst.vfx");
            Eye(new Vector3(0f, 1.5f, -5f), Vector3.up);
            effect.SetFloat("OwnSpawn", 0f);
            effect.Reinit();
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Launch", 50f, new VisualEventAttribute("lifetime", VisualAttributeMode.Random, 1f, 1.6f)));
            yield return Frames(90);
            Assert.That(effect.aliveParticleCount, Is.Zero, "Its own spawning is off.");
            Assert.That(events.TryFind("Launch", out int launch), Is.True);
            events.Send(launch, new VisualPayload(Vector3.up, 1f));
            // The count is read back from the GPU, some frames late.
            for (int i = 0; i < 60 && effect.aliveParticleCount == 0; i++) yield return null;
            Assert.That(effect.aliveParticleCount, Is.EqualTo(50));
        }

        // ---- helpers ------------------------------------------------------------------------------

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator Load(string path)
        {
#if UNITY_EDITOR
            if (!File.Exists(path)) Assert.Ignore($"{path} has not been generated: run Sonosthesia/Visuals/Phase 1/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }

        /// <summary>The mesh of a model: the first, or the one of that name in a model with several.</summary>
        private static Mesh MeshNamed(string path, string name)
        {
#if UNITY_EDITOR
            if (name != null) return UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().Single(m => m.name == name);
#endif
            return Asset<Mesh>(path);
        }

        private static T Asset<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
#else
            Assert.Ignore("Needs the Editor to load an asset by path.");
            return null;
#endif
        }

        private VisualEffect Effect(string path)
        {
            var effect = Keep(new GameObject(path)).AddComponent<VisualEffect>();
            effect.visualEffectAsset = Asset<VisualEffectAsset>(path);
            effect.resetSeedOnPlay = false;
            effect.startSeed = 1234;
            return effect;
        }

        private GameObject Floor(string shader)
        {
            GameObject floor = Keep(GameObject.CreatePrimitive(PrimitiveType.Plane));
            floor.GetComponent<Renderer>().material = new Material(Asset<Shader>(shader));
            var light = Keep(new GameObject("Light")).AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(60f, 0f, 0f);
            return floor;
        }

        private Camera Eye(Vector3 from, Vector3 at)
        {
            var camera = Keep(new GameObject("Eye")).AddComponent<Camera>();
            camera.transform.position = from;
            camera.transform.LookAt(at);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.aspect = 480f / 270f; // The picture's, for places looked up in it.
            return camera;
        }

        private Texture2D Shoot(Camera camera)
        {
            var target = new RenderTexture(480, 270, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture before = camera.targetTexture, active = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            Texture2D picture = Keep(new Texture2D(target.width, target.height, TextureFormat.RGB24, false));
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            picture.Apply();
            RenderTexture.active = active;
            camera.targetTexture = before;
            Object.Destroy(target);
            return picture;
        }

        private static void Save(Texture2D picture, string name)
        {
            Directory.CreateDirectory(ResultFolder);
            File.WriteAllBytes($"{ResultFolder}/{name}.png", picture.EncodeToPNG());
        }

        /// <summary>The share of pixels that differ to the eye.</summary>
        private static float Different(Color[] a, Color[] b) =>
            a.Where((pixel, i) => Math.Abs(pixel.r - b[i].r) + Math.Abs(pixel.g - b[i].g) + Math.Abs(pixel.b - b[i].b) > 0.06f).Count() / (float)a.Length;

        /// <summary>The mean change around a place of the picture.</summary>
        private static float Change(Texture2D a, Texture2D b, Vector3 viewport)
        {
            int x = (int)(viewport.x * a.width) - 4, y = (int)(viewport.y * a.height) - 4;
            Color[] p = a.GetPixels(x, y, 8, 8), q = b.GetPixels(x, y, 8, 8);
            return p.Zip(q, (u, v) => Math.Abs(u.r - v.r) + Math.Abs(u.g - v.g) + Math.Abs(u.b - v.b)).Average();
        }

        private T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }
    }
}
