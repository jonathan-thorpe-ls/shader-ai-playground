using System;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Spike S1 of Reactive Geometry Phase 9, criterion (b), kept as a record: the managed bytes
    /// of a request into a native array of a ring and of its callback, in Edit Mode, where the
    /// Editor does not allocate every frame as it does in Play Mode (about 10 KB a frame there,
    /// which hides any figure). The wait is the test's, never the reader's. Explicit.
    /// </summary>
    public sealed class TouchReadbackAllocationSpike
    {
        private const string ShaderPath = "Packages/com.sonosthesia.procgeo/Tests/PlayMode/Spikes/TouchReadbackSpike.compute";

        [Test, Explicit, Category("ProcGeoSpike")]
        public void S1b_ARequestAndItsCallbackAllocateNothing()
        {
            Assume.That(SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback);
            ComputeShader shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            int kernel = shader.FindKernel("SpikeWrite");
            GraphicsBuffer buffer = new(GraphicsBuffer.Target.Structured, 256 * 20, 4);
            NativeArray<uint>[] ring = new NativeArray<uint>[4];
            for (int i = 0; i < ring.Length; i++) ring[i] = new NativeArray<uint>(256 * 20, Allocator.Persistent);
            int received = 0;
            uint last = 0;
            Action<AsyncGPUReadbackRequest> callback = request =>
            {
                if (!request.hasError)
                {
                    last = request.GetData<uint>()[0];
                    received++;
                }
            };
            int frame = 0;
            Action window = () =>
            {
                for (int i = 0; i < 200; i++)
                {
                    frame++;
                    shader.SetInt("_Frame", frame);
                    shader.SetInt("_RecordCount", 256);
                    shader.SetBuffer(kernel, "_Records", buffer);
                    shader.Dispatch(kernel, 4, 1, 1);
                    AsyncGPUReadback.RequestIntoNativeArray(ref ring[i % ring.Length], buffer, callback);
                    if (i % ring.Length == ring.Length - 1)
                        AsyncGPUReadback.WaitAllRequests();
                }
                AsyncGPUReadback.WaitAllRequests();
            };
            try
            {
                window();
                long bytes = AllocationProbe.SteadyAllocation(window);
                string line = $"S1 (b): {bytes} bytes over 200 requests and their callbacks; received {received}, last frame {last} of {frame}";
                Debug.Log(line);
                TestContext.WriteLine(line);
                System.IO.Directory.CreateDirectory("Temp/ProcGeoSpikes");
                System.IO.File.WriteAllText("Temp/ProcGeoSpikes/S1_allocation.txt", line + "\n");
                Assert.That(last, Is.EqualTo((uint)frame));
                Assert.That(bytes, Is.Zero);
            }
            finally
            {
                AsyncGPUReadback.WaitAllRequests();
                foreach (NativeArray<uint> array in ring) array.Dispose();
                buffer.Release();
            }
        }
    }
}
