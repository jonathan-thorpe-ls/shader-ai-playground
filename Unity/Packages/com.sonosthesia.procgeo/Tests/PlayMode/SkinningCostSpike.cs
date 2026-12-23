using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Spike S4 of Docs/ModelImporter: what the path pipeline costs next to Unity's
    /// skinned mesh renderer, on the same tube with the same four influences per vertex.
    /// A measurement, not a check: it asserts nothing about time, takes minutes, and
    /// runs only when named. Results go to Temp/S4-skinning.txt.
    /// <para>
    /// Two measurements. The first queues many pipeline updates and waits once for the
    /// GPU, which gives the cost of one update with little noise. The second runs whole
    /// frames: animate, render one camera into a texture, wait for the GPU. A static
    /// mesh of the same triangles gives the cost of drawing alone, and what a variant
    /// takes beyond that is what its skinning costs.
    /// </para>
    /// </summary>
    public sealed class SkinningCostSpike
    {
        private const int Layer = 31;
        private const int WarmFrames = 12;
        private const int MeasuredFrames = 60;
        private const int QueuedUpdates = 200;
        private const float Step = 1f / 60f;

        private static readonly (int rings, int sides)[] Sizes = { (100, 100), (400, 250), (1000, 500) };
        private static readonly int[] Counts = { 1, 10 };

        private enum Variant
        {
            Static,
            SkinnedMeshRenderer,
            PathSeparateStages,
            PathRecomputedNormals,
            PathSkinnedNormals
        }

        private readonly StringBuilder _report = new();
        private readonly List<Object> _objects = new();
        private string _path;
        private GraphicsBuffer _syncSource;
        private GraphicsBuffer _syncTarget;
        private readonly int[] _one = new int[1];
        private readonly Vector3[] _onePosition = new Vector3[1];
        private long _frameEnd;

        [UnityTest, Explicit("A measurement that takes several minutes."), Category("ProcGeoSpike"), Timeout(3600000)]
        public IEnumerator PathPipelineAgainstSkinnedMeshRenderer()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            _path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "S4-skinning.txt"));
            int vSync = QualitySettings.vSyncCount;
            int frameRate = Application.targetFrameRate;
            SkinWeights skinWeights = QualitySettings.skinWeights;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            QualitySettings.skinWeights = SkinWeights.FourBones;
#if UNITY_EDITOR
            int sceneLayers = UnityEditor.Tools.visibleLayers;
            UnityEditor.Tools.visibleLayers &= ~(1 << Layer);
#endif
            _syncSource = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured | GraphicsBuffer.Target.CopySource, 1, sizeof(int));
            _syncTarget = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured | GraphicsBuffer.Target.CopyDestination, 1, sizeof(int));
            _syncSource.SetData(_one);
            RenderTexture texture = new(1920, 1080, 24);
            GameObject cameraObject = new("S4 Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = texture;
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.transform.position = new Vector3(0f, 0f, -7f);
            camera.transform.LookAt(new Vector3(0f, 0f, MeasurementTube.Length * 0.5f));
            camera.farClipPlane = 100f;
            Material material = new(Shader.Find("Universal Render Pipeline/Lit"));
            // The end of the engine's frame: after the late updates, the engine's own skinning
            // and any rendering of its own.
            PlayerLoopSystem playerLoop = PlayerLoop.GetCurrentPlayerLoop();
            PlayerLoopSystem timedLoop = playerLoop;
            timedLoop.subSystemList = (PlayerLoopSystem[])playerLoop.subSystemList.Clone();
            for (int phase = 0; phase < timedLoop.subSystemList.Length; phase++)
            {
                if (timedLoop.subSystemList[phase].type != typeof(PostLateUpdate))
                    continue;
                List<PlayerLoopSystem> systems = new(timedLoop.subSystemList[phase].subSystemList)
                {
                    new PlayerLoopSystem { type = typeof(SkinningCostSpike), updateDelegate = OnFrameEnd }
                };
                timedLoop.subSystemList[phase].subSystemList = systems.ToArray();
            }
            PlayerLoop.SetPlayerLoop(timedLoop);

            Line($"S4 skinning cost, {DateTime.Now:yyyy-MM-dd HH:mm}");
            Line($"{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, " +
                 $"{SystemInfo.graphicsMemorySize} MB; {SystemInfo.processorType}; Unity {Application.unityVersion}");
#if UNITY_EDITOR
            Line($"Editor Play mode. GPU skinning {UnityEditor.PlayerSettings.gpuSkinning}, " +
                 $"mesh deformation {UnityEditor.PlayerSettings.meshDeformation}, " +
                 $"graphics jobs {UnityEditor.PlayerSettings.graphicsJobs}");
#endif
            Line($"Tube: {MeasurementTube.Samples} path samples or bones, four influences per vertex. " +
                 $"Render target {texture.width}x{texture.height}, URP Lit, no light.");
            Line(string.Empty);

            try
            {
                yield return QueuedUpdateCosts(material);
                Line(string.Empty);
                yield return FrameCosts(camera, material);
            }
            finally
            {
                PlayerLoop.SetPlayerLoop(playerLoop);
                Clear();
                Object.Destroy(cameraObject);
                Object.Destroy(material);
                texture.Release();
                Object.Destroy(texture);
                _syncSource.Dispose();
                _syncTarget.Dispose();
                MeasurementTube.ClearCache();
                QualitySettings.vSyncCount = vSync;
                Application.targetFrameRate = frameRate;
                QualitySettings.skinWeights = skinWeights;
#if UNITY_EDITOR
                UnityEditor.Tools.visibleLayers = sceneLayers;
#endif
                File.WriteAllText(_path, _report.ToString());
            }
            Debug.Log($"S4 results written to {_path}\n{_report}");
        }

        /// <summary>
        /// One host per size. For each order of the surface stage, many updates are
        /// queued and the GPU is waited for once, so the average is CPU recording and
        /// submission plus GPU execution, with nothing drawn.
        /// </summary>
        private IEnumerator QueuedUpdateCosts(Material material)
        {
            Line($"A. One pipeline update, averaged over {QueuedUpdates} queued updates (ms)");
            Line("vertices\torder\tvertex deformer\tdispatches\tCPU ms\ttotal ms\tGPU MB");
            foreach ((int rings, int sides) in Sizes)
            {
                long bytesBefore = RegisteredBytes();
                ProceduralMeshRenderer host = CreateHost(rings, sides, PathNormalMode.Recomputed, material, Vector3.zero);
                VertexNormalOffsetDeformer ripple = host.gameObject.AddComponent<VertexNormalOffsetDeformer>();
                ripple.Amplitude = 0.01f;
                host.RefreshDeformers();
                yield return null;
                float megabytes = (RegisteredBytes() - bytesBefore) / (1024f * 1024f);
                PathDeformationPipeline pipeline = host.PathDeformation;
                foreach (bool deforming in new[] { false, true })
                {
                    ripple.DeformationEnabled = deforming;
                    foreach ((string name, bool separate, PathNormalMode normals) in new[]
                             {
                                 ("separate stages", true, PathNormalMode.Recomputed),
                                 ("recomputed normals", false, PathNormalMode.Recomputed),
                                 ("skinned normals", false, PathNormalMode.Skinned)
                             })
                    {
                        PathDeformationSettings settings = pipeline.Settings;
                        settings.normals = normals;
                        pipeline.Settings = settings;
                        pipeline.SeparateStages = separate;
                        for (int warm = 0; warm < 8; warm++)
                            host.StepPathDeformation(Step);
                        WaitFor(pipeline);
                        double cpu = double.MaxValue;
                        double total = double.MaxValue;
                        // The best of three: anything else the machine does only adds time.
                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            long start = Stopwatch.GetTimestamp();
                            for (int update = 0; update < QueuedUpdates; update++)
                                host.StepPathDeformation(Step);
                            long recorded = Stopwatch.GetTimestamp();
                            WaitFor(pipeline);
                            long finished = Stopwatch.GetTimestamp();
                            cpu = Math.Min(cpu, Milliseconds(recorded - start) / QueuedUpdates);
                            total = Math.Min(total, Milliseconds(finished - start) / QueuedUpdates);
                        }
                        // One for the deformer's own dispatch, one for the wave's.
                        int dispatches = pipeline.CoreDispatchCount + 1 + (deforming ? 1 : 0);
                        Line($"{host.VertexCount}\t{name}\t{(deforming ? "yes" : "no")}\t{dispatches}\t" +
                             $"{F(cpu)}\t{F(total)}\t{megabytes.ToString("F0", CultureInfo.InvariantCulture)}");
                        yield return null;
                    }
                }
                Clear();
                yield return null;
            }
        }

        /// <summary>
        /// Whole frames. Each frame: animate (bones, or one pipeline update per object),
        /// render the camera, let the engine finish its frame, wait for the GPU. Unity skins
        /// a skinned mesh renderer at the end of the frame, after the scripts and before it
        /// draws, so the wait is at the end of the engine's frame and not after the camera.
        /// The medians of the three parts and of their sum (the work) are reported, with
        /// what the work takes beyond a static mesh's. The frame period, which also holds
        /// what the Editor does between frames, is there for comparison.
        /// </summary>
        private IEnumerator FrameCosts(Camera camera, Material material)
        {
            Line($"B. Whole frames, median of {MeasuredFrames} (ms)");
            Line("vertices each\tobjects\tvariant\tanimate\trender call\trest of frame and GPU wait\twork\tover static\t" +
                 "frame period\tover static\tnote");
            foreach ((int rings, int sides) in Sizes)
            {
                foreach (int count in Counts)
                {
                    double baseline = 0d;
                    double baselinePeriod = 0d;
                    foreach (Variant variant in (Variant[])Enum.GetValues(typeof(Variant)))
                    {
                        string note = string.Empty;
                        List<Transform[]> bones = new();
                        List<ProceduralMeshRenderer> hosts = new();
                        SkinnedMeshRenderer firstSkinned = null;
                        long bytesBefore = RegisteredBytes();
                        bool skipped = false;
                        Mesh mesh = variant is Variant.Static or Variant.SkinnedMeshRenderer
                            ? Track(MeasurementTube.Get(rings, sides).CreateSkinnedMesh())
                            : null;
                        for (int index = 0; index < count && !skipped; index++)
                        {
                            Vector3 position = new((index - (count - 1) * 0.5f) * 0.7f, 0f, 0f);
                            switch (variant)
                            {
                                case Variant.Static:
                                    CreateStatic(mesh, material, position);
                                    break;
                                case Variant.SkinnedMeshRenderer:
                                    SkinnedMeshRenderer skinned = CreateSkinned(mesh, material, position, out Transform[] chain);
                                    firstSkinned ??= skinned;
                                    bones.Add(chain);
                                    break;
                                default:
                                    ProceduralMeshRenderer host = CreateHost(
                                        rings, sides,
                                        variant == Variant.PathSkinnedNormals ? PathNormalMode.Skinned : PathNormalMode.Recomputed,
                                        material, position);
                                    host.PathDeformation.SeparateStages = variant == Variant.PathSeparateStages;
                                    hosts.Add(host);
                                    if (index == 0)
                                    {
                                        // Do not ask the GPU for more memory than it has.
                                        double needed = (RegisteredBytes() - bytesBefore) * (double)count / (1024d * 1024d);
                                        if (needed > SystemInfo.graphicsMemorySize * 0.6)
                                        {
                                            note = $"skipped: {needed:F0} MB of buffers";
                                            skipped = true;
                                        }
                                    }
                                    break;
                            }
                        }

                        double[] animate = new double[MeasuredFrames];
                        double[] render = new double[MeasuredFrames];
                        double[] wait = new double[MeasuredFrames];
                        double[] frame = new double[MeasuredFrames];
                        double[] period = new double[MeasuredFrames];
                        long start = 0, animated = 0, rendered = 0, previousEnd = 0;
                        int pending = -1;
                        float time = 0f;
                        for (int index = -WarmFrames; index <= MeasuredFrames && !skipped; index++)
                        {
                            yield return null;
                            // The frame before this one ended in OnFrameEnd; its times are complete.
                            if (pending >= 0)
                            {
                                animate[pending] = Milliseconds(animated - start);
                                render[pending] = Milliseconds(rendered - animated);
                                wait[pending] = Milliseconds(_frameEnd - rendered);
                                frame[pending] = Milliseconds(_frameEnd - start);
                                period[pending] = Milliseconds(_frameEnd - previousEnd);
                            }
                            previousEnd = _frameEnd;
                            if (index == MeasuredFrames)
                                break;
                            // What the Editor drew between frames is not part of the work.
                            WaitForGpu();
                            time += Step;
                            start = Stopwatch.GetTimestamp();
                            foreach (Transform[] chain in bones)
                            {
                                for (int bone = 0; bone < chain.Length; bone++)
                                {
                                    Vector3 rest = MeasurementTube.SamplePosition(bone);
                                    chain[bone].localPosition = rest +
                                        Vector3.up * (0.15f * Mathf.Sin(2f * rest.z + time));
                                }
                            }
                            foreach (ProceduralMeshRenderer host in hosts)
                                host.StepPathDeformation(Step);
                            animated = Stopwatch.GetTimestamp();
                            camera.Render();
                            rendered = Stopwatch.GetTimestamp();
                            pending = index;
                        }

                        if (firstSkinned != null)
                        {
                            // Does the renderer's own vertex buffer follow its bones, and when?
                            float[] before = ReadVertex(firstSkinned);
                            foreach (Transform bone in bones[0])
                                bone.localPosition += Vector3.up * 0.5f;
                            camera.Render();
                            float[] sameFrame = ReadVertex(firstSkinned);
                            yield return null;
                            camera.Render();
                            float[] nextFrame = ReadVertex(firstSkinned);
                            note = before == null || sameFrame == null || nextFrame == null
                                ? "skinned buffer not readable"
                                : !before.SequenceEqual(sameFrame) ? "skinned on the GPU in the render that follows"
                                : !before.SequenceEqual(nextFrame) ? "skinned on the GPU a frame after the bones move"
                                : "skinned buffer did not change";
                        }
                        if (skipped)
                        {
                            Line($"{rings * sides}\t{count}\t{variant}\t\t\t\t\t\t\t\t{note}");
                        }
                        else
                        {
                            double total = Median(frame);
                            double whole = Median(period);
                            if (variant == Variant.Static)
                            {
                                baseline = total;
                                baselinePeriod = whole;
                            }
                            Line($"{rings * sides}\t{count}\t{variant}\t{F(Median(animate))}\t{F(Median(render))}\t" +
                                 $"{F(Median(wait))}\t{F(total)}\t{F(total - baseline)}\t" +
                                 $"{F(whole)}\t{F(whole - baselinePeriod)}\t{note}");
                        }
                        Clear();
                        // Buffers are released some frames after they are disposed. Ten large
                        // objects of one variant must be gone before the next ten are made, or
                        // the two together exceed the GPU's memory.
                        for (int settle = 0; settle < 10; settle++)
                        {
                            yield return null;
                            WaitForGpu();
                        }
                    }
                }
            }
        }

        private ProceduralMeshRenderer CreateHost(
            int rings, int sides, PathNormalMode normals, Material material, Vector3 position)
        {
            GameObject gameObject = Track(new GameObject("S4 Path") { layer = Layer });
            gameObject.transform.position = position;
            ProceduralMeshRenderer host = gameObject.AddComponent<ProceduralMeshRenderer>();
            // The spike steps the pipeline itself, inside what it times.
            host.PathDeformationEnabled = false;
            host.SetGeneratorSettings(new MeasurementTubeSettings { rings = rings, sides = sides, normals = normals });
            host.Material = material;
            PathWaveDeformer wave = gameObject.AddComponent<PathWaveDeformer>();
            wave.Amplitude = 0.15f;
            host.RefreshDeformers();
            Assert.That(host.PathDeformation, Is.Not.Null, host.GenerationError);
            return host;
        }

        private void CreateStatic(Mesh mesh, Material material, Vector3 position)
        {
            GameObject gameObject = Track(new GameObject("S4 Static") { layer = Layer });
            gameObject.transform.position = position;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private SkinnedMeshRenderer CreateSkinned(
            Mesh mesh, Material material, Vector3 position, out Transform[] bones)
        {
            GameObject gameObject = Track(new GameObject("S4 Skinned") { layer = Layer });
            gameObject.transform.position = position;
            bones = new Transform[MeasurementTube.Samples];
            for (int bone = 0; bone < bones.Length; bone++)
            {
                bones[bone] = new GameObject($"Bone {bone}").transform;
                bones[bone].SetParent(gameObject.transform, false);
                bones[bone].localPosition = MeasurementTube.SamplePosition(bone);
            }
            SkinnedMeshRenderer renderer = gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = gameObject.transform;
            renderer.sharedMaterial = material;
            renderer.quality = SkinQuality.Bone4;
            renderer.updateWhenOffscreen = false;
            renderer.skinnedMotionVectors = false;
            Bounds bounds = mesh.bounds;
            bounds.Expand(1f);
            renderer.localBounds = bounds;
            return renderer;
        }

        /// <summary>The first vertex of the renderer's own, skinned, vertex buffer.</summary>
        private static float[] ReadVertex(SkinnedMeshRenderer renderer)
        {
            using GraphicsBuffer buffer = renderer.GetVertexBuffer();
            if (buffer == null || buffer.stride % sizeof(float) != 0)
                return null;
            float[] values = new float[buffer.stride / sizeof(float)];
            buffer.GetData(values, 0, 0, values.Length);
            return values;
        }

        // Called by the player loop when the engine has done everything it does in a frame.
        private void OnFrameEnd()
        {
            if (_syncSource == null || !_syncSource.IsValid())
                return;
            WaitForGpu();
            _frameEnd = Stopwatch.GetTimestamp();
        }

        // A copy queued after everything else, then read back: the read returns when the
        // GPU has done all that was submitted before it.
        private void WaitForGpu()
        {
            Graphics.CopyBuffer(_syncSource, _syncTarget);
            _syncTarget.GetData(_one);
        }

        // The final positions are written by the last dispatch of an update.
        private void WaitFor(PathDeformationPipeline pipeline) =>
            pipeline.Buffers.FinalPositions.GetData(_onePosition, 0, 0, 1);

        private T Track<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        private void Clear()
        {
            foreach (Object value in _objects)
            {
                if (value != null)
                    Object.DestroyImmediate(value);
            }
            _objects.Clear();
        }

        private void Line(string text)
        {
            _report.AppendLine(text);
            // Written as it goes, so a run that dies half way still leaves what it measured.
            File.WriteAllText(_path, _report.ToString());
        }

        private static long RegisteredBytes() =>
            GpuBufferRegistry.Snapshot.Where(buffer => buffer.OwnsBuffer).Sum(buffer => buffer.Bytes);

        private static double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;

        private static string F(double value) => value.ToString("F3", CultureInfo.InvariantCulture);

        private static double Median(double[] values)
        {
            double[] sorted = (double[])values.Clone();
            Array.Sort(sorted);
            return sorted[sorted.Length / 2];
        }
    }
}
