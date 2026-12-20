using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Channels;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Channels.Tests
{
    /// <summary>
    /// A host (icosphere, frequency 16, radius 1) with a wave, a contact surface and a probe, a hub
    /// on a manual clock declaring one <c>surfaceTouch</c> channel, and a source on the host. A
    /// frame advances the clock by <see cref="FrameSeconds"/>, steps the host once, waits for the
    /// snapshot (delivered in the same frame), ticks the source and steps the hub, in the order a
    /// frame has them (the hub steps in <c>LateUpdate</c>).
    /// </summary>
    internal sealed class SurfaceTouchTestRig : IDisposable, IChannelListener
    {
        public const string ChannelName = "surfaceTouches";
        public const double FrameSeconds = 1.0 / 60.0;

        private readonly List<Object> _owned = new();

        public readonly ProceduralMeshRenderer Host;
        public readonly ContactSurface Surface;
        public readonly ContactProbe Probe;
        public readonly ControlChannelHub Hub;
        public readonly SurfaceTouchSource Source;
        public readonly ControlChannel Channel;
        public double Time = 10.0;
        /// <summary>Whether the rig keeps what the channel tells it (which allocates); off while measuring allocation.</summary>
        public bool Recording = true;

        public readonly List<(int Strand, StreamId Id, double Time)> Begins = new();
        public readonly List<(StreamId Id, double Time, StreamEndReason Reason)> Ends = new();
        /// <summary>The field values of each stream as it began.</summary>
        public readonly List<float[]> Values = new();

        public SurfaceTouchTestRig(string schema = SurfaceTouchSchema.Name, bool withSource = true, int streams = 0)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            Assert.That(SurfaceTouchSchema.EnsureRegistered(), Is.True, SurfaceTouchSchema.Problem);

            GameObject hubObject = Own(new GameObject("Hub"));
            Hub = hubObject.AddComponent<ControlChannelHub>();
            Hub.Configure(ChannelClockMode.Manual, true, streams > 0
                ? new Sonosthesia.Channels.ChannelDeclaration(ChannelName, schema, "", streams, streams)
                : new Sonosthesia.Channels.ChannelDeclaration(ChannelName, schema));
            Hub.ManualTime = Time;
            Assert.That(Hub.TryGetChannel(ChannelName, out Channel), Is.True);
            Channel.AddListener(this);

            GameObject hostObject = Own(new GameObject("Touch Host"));
            Host = hostObject.AddComponent<ProceduralMeshRenderer>();
            Host.SimulationEnabled = true;
            Host.SetGeneratorSettings(new IcosphereGeneratorSettings(16, 1f));
            Assert.That(Host.IsGenerated, Is.True, Host.GenerationError);
            hostObject.AddComponent<SurfaceWave>();
            Surface = hostObject.AddComponent<ContactSurface>();
            GameObject probeObject = Own(new GameObject("Probe"));
            probeObject.transform.SetParent(Host.transform, false);
            probeObject.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            Probe = probeObject.AddComponent<ContactProbe>();
            Probe.Surface = Surface;
            Host.RefreshDeformers();
            if (!withSource) return;
            GameObject sourceObject = new("Source");
            sourceObject.transform.SetParent(Host.transform, false);
            Source = sourceObject.AddComponent<SurfaceTouchSource>();
            Source.Surface = Surface;
            Source.ChannelName = ChannelName;
        }

        private T Own<T>(T made) where T : Object
        {
            _owned.Add(made);
            return made;
        }

        /// <summary>Frames with the probe at <paramref name="height"/> above the host's centre, along +y.</summary>
        public void Frames(float height, int frames = 1) => Frames(Vector3.up * height, frames);

        public void Frames(Vector3 probe, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Time += FrameSeconds;
                Hub.ManualTime = Time;
                Probe.transform.localPosition = probe;
                Host.SingleStepSimulation();
                AsyncGPUReadback.WaitAllRequests();
                Tick();
            }
        }

        /// <summary>A frame with no step of the host: the clock, the source and the hub.</summary>
        public void Idle(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                Time += FrameSeconds;
                Hub.ManualTime = Time;
                Tick();
            }
        }

        public void Tick()
        {
            Source?.Tick();
            Hub.StepManual(Time);
        }

        public float[] Field(int stream, string name)
        {
            Assert.That(Channel.Schema.TryGetHandle(name, out ChannelFieldHandle handle), Is.True, name);
            return new ReadOnlySpan<float>(Values[stream], handle.Offset, handle.Type.Width()).ToArray();
        }

        public float Float(int stream, string name) => Field(stream, name)[0];

        public Vector3 Vector(int stream, string name)
        {
            float[] v = Field(stream, name);
            return new Vector3(v[0], v[1], v[2]);
        }

        public void Dispose()
        {
            Channel.RemoveListener(this);
            for (int i = _owned.Count - 1; i >= 0; i--)
                if (_owned[i] != null)
                    Object.DestroyImmediate(_owned[i]);
            AsyncGPUReadback.WaitAllRequests();
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            if (!Recording) return;
            StreamView view = channel.View(strand);
            Begins.Add((strand, view.Id, view.BeginTime));
            Values.Add(view.Values.ToArray());
        }

        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
        {
            if (!Recording) return;
            StreamView view = channel.View(strand);
            Ends.Add((view.Id, view.EndTime, reason));
        }

        void IChannelListener.OnFree(ControlChannel channel, int strand) { }
        void IChannelListener.OnStepped(ControlChannel channel) { }
    }

    /// <summary>Managed bytes allocated on any thread, through the profiler counter, as the other sections' probes count them.</summary>
    internal static class BridgeAllocation
    {
        public static long Steady(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
            {
                using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                long start = recorder.CurrentValue;
                window();
                smallest = Math.Min(smallest, recorder.CurrentValue - start);
            }
            return smallest;
        }
    }
}
