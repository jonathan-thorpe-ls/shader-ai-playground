// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.7, M6), on the pattern of SemiModularSynthGenerator.cs.

using System;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Burst;
using Unity.IntegerTime;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Graph.Unity
{
    [BurstCompile(CompileSynchronously = true)]
    unsafe struct GraphSynthRealtime : GeneratorInstance.IRealtime
    {
        internal GraphRealtimeCore graph;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public void Update(UpdatedDataContext context, Pipe pipe) => graph.Update(context, pipe);

        public GeneratorInstance.Result Process(in RealtimeContext context, Pipe pipe, ChannelBuffer buffer, GeneratorInstance.Arguments args)
        {
            long start = ProfilerUnsafeUtility.Timestamp;
            graph.core.BeginBlock(start);
            int frames = buffer.frameCount;
            if (!graph.Ready)
            {
                buffer.Clear();
                return frames;
            }
            graph.Begin(start);
            for (int done = 0; done < frames;)
            {
                int n = math.min(SynthRealtimeCore.ScratchFrames, frames - done);
                graph.player->Render(graph.core.scratch, graph.core.scratchRight, n);
                graph.core.Output(ref buffer, done, n, ref graph.peakLeft, ref graph.peakRight, ref graph.nonFinite);
                done += n;
            }
            pipe.SendData(context, graph.End(context.dspTime, frames));
            return frames;
        }
    }

    struct GraphSynthControl : GeneratorInstance.IControl<GraphSynthRealtime>
    {
        internal GraphControlCore graph;

        public void Configure(ControlContext context, ref GraphSynthRealtime realtime, in AudioFormat format, out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            graph.Configure(ref realtime.graph, format);
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Stereo, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe) => graph.core.Update(context, pipe);
        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => graph.core.OnMessage(context, pipe, message);
        public void Dispose(ControlContext context, ref GraphSynthRealtime realtime) => graph.Dispose(ref realtime.graph);
    }

    /// <summary>
    /// An instrument or a drone drawn as a graph, on an <see cref="AudioSource"/> (phase 9 plan §5.7).
    /// It is a note instrument as the others are, so every input that takes a
    /// <see cref="NoteSynthGeneratorBase"/> plays it. What it has of parameters and envelopes is its
    /// graph's to say: <see cref="Host"/> has them, and says when they are others.
    /// <para>
    /// Another graph, or the same one changed, is taken while it sounds: held notes go on, and the
    /// one fades into the other. Main thread only.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Graph Synth Generator")]
    public sealed class GraphSynthGenerator : NoteSynthGeneratorBase, IGraphOwner
    {
        [Tooltip("The graph to play: an instrument or a drone.")]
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

        /// <summary>For tests of the safety stage: the next instance starts with a gain that is not finite.</summary>
        public bool PoisonNextInstance { get; set; }

        /// <summary>The graph's values and envelopes as they are set now.</summary>
        public GraphHost Host
        {
            get
            {
                Follow();
                return _host;
            }
        }

        /// <summary>Plays another graph, at its own values: held notes go on.</summary>
        public void SetGraph(SoundGraphAsset to)
        {
            graph = to;
            Follow();
        }

        /// <summary>Takes the graph when it is another, or was changed.</summary>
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
                _host = new GraphHost(this, false);
                _host.ParameterChanged += OnParameterChanged;
                _host.EnvelopeChanged += _ => RaiseStoredParameterChanged();
                _host.Load(graph, initialPatch);
                return;
            }
            SoundProgram before = _host.Program;
            _host.ChangeTo(graph, initialPatch);
            // What a note was sent for a parameter that is elsewhere now is not sent again after a reset.
            int[] map = GraphPlayer.DestinationMap(before, _host.Program);
            for (int d = GraphLayout.ReservedDestinations; d <= VoiceDestinationCount; d++)
                if (map[d] != d) Streams.ForgetDestinations(d, 1);
            RaiseStoredParameterChanged();
        }

        void OnParameterChanged(int cell, float value)
        {
            if (_host.Persists(cell)) RaiseStoredParameterChanged();
            if (_host.IsPerformance(cell, out PerformanceControl control)) RaisePerformanceChanged(control);
        }

        bool IGraphOwner.Send(SynthEvent e) => HasInstance && Send(e);
        long IGraphOwner.Now => ScheduleFrame();
        long IGraphOwner.StreamNow => StreamFrame;
        int IGraphOwner.StreamRate => StreamSampleRate;
        WavetableSet IGraphOwner.Tables => tables;
        SampleSet IGraphOwner.Samples => samples;

        // ------------------------------------------------------------------ what the note base needs

        public override ParamTable ParameterTable => Host.Table;
        /// <summary>All that a graph can have, since the graph may change.</summary>
        public override int VoiceDestinationCount => GraphLayout.ReservedDestinations + GraphLayout.MaxPerNote - 1;
        public override int SlotCount => EngineLimits.SlotCount;
        /// <summary>A bound is not needed: the base also waits for the note's voice to end.</summary>
        protected override float ReleaseSeconds => 0.5f;

        public override void VoiceOffsetLimits(int destination, out float min, out float max)
        {
            max = Host.Destination(destination).limit;
            min = -max;
        }

        public override float ClampVoiceValue(int destination, float value)
        {
            DestinationSpec d = Host.Destination(destination);
            return math.clamp(value, d.min, d.max);
        }

        /// <summary>
        /// The pitch, the level and the stage factors are every graph's. The cutoff is a parameter
        /// <c>Brightness</c> or <c>Cutoff</c> of the notes that moves by octaves, the resonance and the
        /// pan those of their names.
        /// </summary>
        public override int VoiceDestination(ModDestination destination)
        {
            GraphHost h = Host;
            switch (destination)
            {
                case ModDestination.Pitch: return GraphLayout.PitchDestination;
                case ModDestination.Level: return GraphLayout.LevelDestination;
                case ModDestination.AmpAttack: return GraphLayout.FirstFactor + (int)StageFactor.Attack;
                case ModDestination.AmpDecay: return GraphLayout.FirstFactor + (int)StageFactor.Decay;
                case ModDestination.AmpRelease: return GraphLayout.FirstFactor + (int)StageFactor.Release;
                case ModDestination.AmpPeak: return GraphLayout.FirstFactor + (int)StageFactor.Peak;
                case ModDestination.Cutoff:
                    int d = h.FindDestination("Brightness");
                    if (d == 0) d = h.FindDestination("Cutoff");
                    return d > 0 && h.Destination(d).octaves ? d : 0;
                case ModDestination.Resonance: return h.FindDestination("Resonance");
                case ModDestination.Pan: return h.FindDestination("Pan");
                default: return 0;
            }
        }

        /// <summary>See <see cref="GraphHost"/>; any thread, once the component is enabled.</summary>
        public override bool MapPerformance(PerformanceControl control, float value, float bendRangeSemitones, out int parameter, out float target)
        {
            return (_host ?? Host).MapPerformance(control, value, bendRangeSemitones, out parameter, out target);
        }

        public override float GetPerformance(PerformanceControl control, float bendRangeSemitones) => Host.GetPerformance(control, bendRangeSemitones);
        public override void SetParameterIndex(int parameter, float value) => Host.Set(parameter, value);
        public override void SetParameterIndexAt(int parameter, float value, long engineFrame) => Host.Set(parameter, value, engineFrame);

        public override void NotifyParameterIndexSet(int parameter, float value)
        {
            if ((uint)parameter < (uint)ParameterCount) _host.Raise(parameter, _host.Store(parameter, value));
        }

        // ------------------------------------------------------------------ an instance

        protected override GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat, GeneratorInstance.CreationParameters creationParameters, SynthControlCore core)
        {
            var control = new GraphSynthControl { graph = GraphControlCore.Create(core, Host.Begin(seed, PoisonNextInstance)) };
            PoisonNextInstance = false;
            BeginNoteInstance();
            return context.AllocateGenerator(new GraphSynthRealtime(), control, nestedFormat, creationParameters);
        }

        protected override void OnEnable()
        {
            Follow();
            base.OnEnable();
        }

        protected override void Update()
        {
            base.Update();
            Host.Update();
        }

        // ------------------------------------------------------------------ by name

        public float GetParameterTarget(int parameter) => Host.Target(parameter);
        /// <summary>A parameter's number by its name (<see cref="GraphHost.Find"/>); -1 for none.</summary>
        public int Find(string parameter) => Host.Find(parameter);
        public bool TrySetParameter(string parameter, float value) => Host.Set(Host.Find(parameter), value);
        /// <summary>For a value set every rendered frame: it ramps over the time since its last stream.</summary>
        public void StreamParameter(int parameter, float value) => Host.Stream(parameter, value);
        /// <summary>The number of a parameter for one note, as <c>StreamVoiceParameter</c> and a note's shape take it; 0 when it is not per note.</summary>
        public int FindDestination(string parameter) => Host.FindDestination(parameter);

        // ------------------------------------------------------------------ patches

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

        /// <summary>Takes a patch of this graph while notes sound. What it does not have goes to the graph's own value.</summary>
        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!Host.Accepts(patch, graph)) return false;
            initialPatch = patch.Clone();
            _host.Apply(initialPatch);
            RaiseStoredParameterChanged();
            return true;
        }

        /// <summary>An edit in the Inspector, or an undo, reaches the sound.</summary>
        void OnValidate()
        {
            if (_host == null) return;
            Follow();
            if (_host.Patch == initialPatch && _host.Holds(initialPatch)) return;
            _host.Apply(initialPatch = GraphHost.PatchFor(graph, initialPatch));
        }
    }
}
