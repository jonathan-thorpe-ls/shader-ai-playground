// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.7, M7), on the pattern of SoundEffects.cs.

using System;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Burst;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Graph.Unity
{
    [BurstCompile(CompileSynchronously = true)]
    unsafe struct GraphEffectRealtime : EffectInstance.IRealtime
    {
        internal GraphRealtimeCore graph;
        /// <summary>The clock of the block that should come next; 0 before the first.</summary>
        ulong _next;

        public void Update(UpdatedDataContext context, Pipe pipe) => graph.Update(context, pipe);

        public EffectInstance.Result Process(in RealtimeContext context, ChannelBuffer input, ChannelBuffer output, EffectInstance.Arguments args)
        {
            long start = ProfilerUnsafeUtility.Timestamp;
            int frames = math.min(input.frameCount, output.frameCount), channelsIn = input.channelCount, channelsOut = output.channelCount;
            if (channelsIn == 0)
            {
                output.Clear();
                return default;
            }
            if (!graph.Ready)
            {
                for (int c = 0; c < channelsOut; c++)
                    for (int i = 0; i < frames; i++) output[c, i] = c < channelsIn ? input[c, i] : 0f;
                return default;
            }
            graph.core.BeginBlock(start);
            // The source stood still and the clock the main thread schedules by did not.
            if (_next != 0 && context.dspTime > _next) graph.player->Skip((long)(context.dspTime - _next));
            _next = context.dspTime + (ulong)frames;
            graph.Begin(start);
            float* left = graph.core.scratch;
            float* right = graph.core.scratchRight;
            for (int done = 0; done < frames;)
            {
                int n = math.min(SynthRealtimeCore.ScratchFrames, frames - done);
                for (int i = 0; i < n; i++)
                {
                    // What a source hands over that is not finite would stay in every line of the graph.
                    float l = input[0, done + i], r = channelsIn > 1 ? input[1, done + i] : l;
                    left[i] = math.isfinite(l) ? l : 0f;
                    right[i] = math.isfinite(r) ? r : 0f;
                }
                graph.player->Render(left, right, n);
                graph.core.Output(ref output, done, n, ref graph.peakLeft, ref graph.peakRight, ref graph.nonFinite);
                for (int c = 2; c < channelsOut; c++)
                    for (int i = 0; i < n; i++) output[c, done + i] = c < channelsIn ? input[c, done + i] : 0f;
                done += n;
            }
            SynthReport report = graph.End(context.dspTime, frames);
            if (graph.core.monitor != null) graph.core.monitor->WriteReport(report);
            return default;
        }
    }

    struct GraphEffectControl : EffectInstance.IControl<GraphEffectRealtime>
    {
        internal GraphControlCore graph;

        public void Configure(ControlContext context, ref GraphEffectRealtime realtime, in AudioConfiguration configuration, out EffectInstance.Setup setup)
        {
            graph.Configure(ref realtime.graph, new AudioFormat(configuration));
            setup = default;
        }

        public void Update(ControlContext context, Pipe pipe) => graph.core.TakeReport();

        public Response OnMessage(ControlContext context, Pipe pipe, Message message)
        {
            if (message.Is<SynthQuery>()) graph.core.TakeReport();
            return graph.core.OnMessage(context, pipe, message);
        }

        public void Dispose(ControlContext context, ref GraphEffectRealtime realtime) => graph.Dispose(ref realtime.graph);
    }

    /// <summary>
    /// A graph with an Audio In, on the sound of the <see cref="AudioSource"/> beside it, whatever plays
    /// there (phase 9 plan §5.7). It hears two channels after the source's volume and place, and stops
    /// with its source, tail and all, as <c>SoundEffects</c> does. Without a graph, or with one that is
    /// no effect, the sound passes. Main thread only.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    [AddComponentMenu("Sonosthesia/Sound/Sound Graph Effect")]
    public sealed class SoundGraphEffect : SynthHostBase, IAudioEffect, IGraphOwner
    {
        [Tooltip("The graph to run: one with an Audio In.")]
        public SoundGraphAsset graph;
        [Tooltip("The wavetables the graph may name.")]
        public WavetableSet tables;
        [Tooltip("The samples the graph may name.")]
        public SampleSet samples;
        [Tooltip("What is set otherwise than in the graph. Everything that sets a value writes it.")]
        public SynthPatch initialPatch = new SynthPatch { instrument = "" };

        [NonSerialized] GraphHost _host;
        [NonSerialized] SoundGraphAsset _followed;
        [NonSerialized] int _revision;
        [NonSerialized] string _instrument;

        /// <summary>The graph's values and envelopes as they are set now.</summary>
        public GraphHost Host
        {
            get
            {
                Follow();
                return _host;
            }
        }

        public void SetGraph(SoundGraphAsset to)
        {
            graph = to;
            Follow();
        }

        void Follow()
        {
            int revision = graph != null ? graph.Revision : 0;
            if (_host != null && _followed == graph && _revision == revision) return;
            _followed = graph;
            _revision = revision;
            _instrument = GraphHost.InstrumentOf(graph);
            initialPatch = GraphHost.PatchFor(graph, initialPatch);
            if (_host == null)
            {
                _host = new GraphHost(this, true);
                _host.ParameterChanged += (cell, _) => { if (_host.Persists(cell)) RaiseStoredParameterChanged(); };
                _host.EnvelopeChanged += _ => RaiseStoredParameterChanged();
                _host.Load(graph, initialPatch);
                return;
            }
            _host.ChangeTo(graph, initialPatch);
            RaiseStoredParameterChanged();
        }

        bool IGraphOwner.Send(SynthEvent e) => HasInstance && Send(e);
        long IGraphOwner.Now => ScheduleFrame();
        long IGraphOwner.StreamNow => StreamFrame;
        int IGraphOwner.StreamRate => StreamSampleRate;
        WavetableSet IGraphOwner.Tables => tables;
        SampleSet IGraphOwner.Samples => samples;

        protected override ProcessorInstance Instance => Source.GetEffectInstance(this);

        public EffectInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat, EffectInstance.CreationParameters creationParameters) =>
            context.AllocateEffect(new GraphEffectRealtime(), new GraphEffectControl { graph = GraphControlCore.Create(BeginInstance(), Host.Begin(1, false)) }, nestedFormat, creationParameters);

        void Update() => Host.Update();

        public int Find(string parameter) => Host.Find(parameter);
        public bool TrySetParameter(string parameter, float value) => Host.Set(Host.Find(parameter), value);
        public void StreamParameter(int parameter, float value) => Host.Stream(parameter, value);

        public override string PatchInstrument
        {
            get
            {
                Follow();
                return _instrument;
            }
        }

        public override string UserPatchFolderName => "GraphPatches";
        public override SynthPatch CurrentPatch
        {
            get
            {
                Follow();
                return initialPatch;
            }
        }

        public override SynthPatch CreateDefaultPatch() => new SynthPatch { instrument = PatchInstrument };
        public override SynthPatch CapturePatch(string patchName) => Host.Capture(patchName);

        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!Host.Accepts(patch, graph)) return false;
            initialPatch = patch.Clone();
            _host.Apply(initialPatch);
            RaiseStoredParameterChanged();
            return true;
        }

        void OnValidate()
        {
            if (_host == null) return;
            Follow();
            if (_host.Patch == initialPatch && _host.Holds(initialPatch)) return;
            _host.Apply(initialPatch = GraphHost.PatchFor(graph, initialPatch));
        }
    }
}
