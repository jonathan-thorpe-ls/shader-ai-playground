// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §6, M1, spikes S1 and S2): what Unity's manual
// does not say about effects and root outputs, found out by probes that count, time and listen.
// Explicit: about twenty seconds each in Play Mode; the findings are "P8M1" lines in the log.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Sound.Unity;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using static UnityEngine.Audio.ProcessorInstance;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>What one probe saw, in native memory: written on the audio thread, read by the test.</summary>
    internal unsafe struct ProbeRecord
    {
        public const int Held = 4096;
        public int who;
        public float gain;
        public long blocks;
        public int channelsIn, channelsOut, frames, thread;
        public ulong dspTime;
        /// <summary>Mean square of the last block, by channel.</summary>
        public double left, right;
        public int state;
        public int disposed;
    }

    /// <summary>The order in which every probe ran: a ring shared by all of them.</summary>
    internal unsafe struct ProbeOrder
    {
        public const int Capacity = 1 << 16;
        public int written;
        public fixed long entries[Capacity];

        public void Write(int who, ulong dspTime)
        {
            int at = Interlocked.Increment(ref written) - 1;
            if (at < Capacity) entries[at] = ((long)dspTime << 8) | (uint)who;
        }
    }

    internal unsafe struct ProbeEffectRealtime : EffectInstance.IRealtime
    {
        public ProbeRecord* record;
        public ProbeOrder* order;

        public void Update(UpdatedDataContext context, Pipe pipe) { }

        public EffectInstance.Result Process(in RealtimeContext context, ChannelBuffer inputBuffer, ChannelBuffer outputBuffer, EffectInstance.Arguments args)
        {
            ProbeRecord* r = record;
            order->Write(r->who, context.dspTime);
            double left = 0, right = 0;
            int channels = inputBuffer.channelCount, frames = inputBuffer.frameCount;
            for (int f = 0; f < frames; f++)
                for (int c = 0; c < channels; c++)
                {
                    float x = inputBuffer[c, f];
                    if (c == 0) left += x * (double)x;
                    else if (c == 1) right += x * (double)x;
                    if (c < outputBuffer.channelCount) outputBuffer[c, f] = x * r->gain;
                }
            r->left = left / Math.Max(1, frames);
            r->right = right / Math.Max(1, frames);
            r->channelsIn = channels;
            r->channelsOut = outputBuffer.channelCount;
            r->frames = frames;
            r->thread = Thread.CurrentThread.ManagedThreadId;
            r->dspTime = context.dspTime;
            r->state++;
            r->blocks++;
            return default;
        }
    }

    internal unsafe struct ProbeEffectControl : EffectInstance.IControl<ProbeEffectRealtime>
    {
        public ProbeRecord* record;

        public void Configure(ControlContext context, ref ProbeEffectRealtime realtime, in AudioConfiguration configuration, out EffectInstance.Setup setup) => setup = default;
        public void Update(ControlContext context, Pipe pipe) { }
        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => Response.Unhandled;
        public void Dispose(ControlContext context, ref ProbeEffectRealtime realtime) => record->disposed++;
    }

    /// <summary>A gain that writes down what it is given. Its memory belongs to the test.</summary>
    internal sealed unsafe class ProbeEffect : MonoBehaviour, IAudioEffect
    {
        public ProbeRecord* record;
        public ProbeOrder* order;
        public int instances;

        // The component needs an enabled state to be switched off by.
        void OnEnable() { }

        public EffectInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat, EffectInstance.CreationParameters creationParameters)
        {
            instances++;
            return context.AllocateEffect(new ProbeEffectRealtime { record = record, order = order }, new ProbeEffectControl { record = record }, nestedFormat, creationParameters);
        }
    }

    /// <summary>A root output that writes down its three stages, what it is handed, and adds a sine.</summary>
    internal unsafe struct ProbeRootRealtime : RootOutputInstance.IRealtime
    {
        public ProbeRecord* record;
        public ProbeOrder* order;
        double _phase;

        public void Update(UpdatedDataContext context, Pipe pipe) { }

        public JobHandle EarlyProcessing(in RealtimeContext context, Pipe pipe)
        {
            order->Write(record->who, context.dspTime);
            return default;
        }

        public void Process(in RealtimeContext context, Pipe pipe, JobHandle input)
        {
            input.Complete();
            order->Write(record->who + 1, context.dspTime);
        }

        public void EndProcessing(in RealtimeContext context, Pipe pipe, ChannelBuffer output)
        {
            order->Write(record->who + 2, context.dspTime);
            double left = 0, right = 0;
            for (int f = 0; f < output.frameCount; f++)
            {
                float s = record->gain * (float)Math.Sin(2 * Math.PI * _phase);
                _phase += 1000.0 / 48000.0;
                _phase -= Math.Floor(_phase);
                left += output[0, f] * (double)output[0, f];
                if (output.channelCount > 1) right += output[1, f] * (double)output[1, f];
                for (int c = 0; c < output.channelCount; c++) output[c, f] += s;
            }
            record->left = left / Math.Max(1, output.frameCount);
            record->right = right / Math.Max(1, output.frameCount);
            record->channelsOut = output.channelCount;
            record->frames = output.frameCount;
            record->thread = Thread.CurrentThread.ManagedThreadId;
            record->dspTime = context.dspTime;
            record->blocks++;
        }

        public void RemovedFromProcessing() => record->state = -1;
    }

    internal unsafe struct ProbeRootControl : RootOutputInstance.IControl<ProbeRootRealtime>
    {
        public ProbeRecord* record;

        public JobHandle Configure(ControlContext context, ref ProbeRootRealtime realtime, in AudioFormat format) => default;
        public void Update(ControlContext context, Pipe pipe) { }
        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => Response.Unhandled;
        public void Dispose(ControlContext context, ref ProbeRootRealtime realtime) => record->disposed++;
    }

    public unsafe class EffectAndBusSpikes
    {
        ProbeRecord* _records;
        ProbeOrder* _order;
        int _used;

        [SetUp]
        public void SetUp()
        {
            _used = 0;
            _records = null;
            _order = null;
        }

        /// <summary>After Play Mode is entered: the domain's native memory of before is not relied on.</summary>
        void Allocate()
        {
            _records = (ProbeRecord*)UnsafeUtility.Malloc(sizeof(ProbeRecord) * 16, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(_records, sizeof(ProbeRecord) * 16);
            _order = (ProbeOrder*)UnsafeUtility.Malloc(sizeof(ProbeOrder), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(_order, sizeof(ProbeOrder));
            _used = 0;
        }

        void Free()
        {
            UnsafeUtility.Free(_records, Allocator.Persistent);
            UnsafeUtility.Free(_order, Allocator.Persistent);
            _records = null;
            _order = null;
        }

        ProbeEffect AddProbe(GameObject go, int who, float gain = 1f)
        {
            var e = go.AddComponent<ProbeEffect>();
            e.record = _records + _used++;
            e.record->who = who;
            e.record->gain = gain;
            e.order = _order;
            return e;
        }

        static double LevelDb(double meanSquare) => 10 * Math.Log10(Math.Max(meanSquare, 1e-12));
        static string See(ProbeEffect e) => SeeAt(e.record);
        static string SeeAt(ProbeRecord* r) => Inv($"{r->channelsIn} in, {r->channelsOut} out, L {LevelDb(r->left):F1} dB, R {LevelDb(r->right):F1} dB");
        static long Blocks(ProbeEffect e) => e.record->blocks;
        static int State(ProbeEffect e) => e.record->state;
        static int Disposed(ProbeEffect e) => e.record->disposed;

        static double ListenerDb()
        {
            var l = new float[2048];
            AudioListener.GetOutputData(l, 0);
            double s = 0;
            foreach (float x in l) s += x * (double)x;
            return LevelDb(s / l.Length);
        }

        static AudioClip SineClip(int channels)
        {
            var clip = AudioClip.Create("Sine", 48000, channels, 48000, false);
            var data = new float[48000 * channels];
            for (int f = 0; f < 48000; f++)
                for (int c = 0; c < channels; c++) data[f * channels + c] = 0.5f * Mathf.Sin(2 * Mathf.PI * 440 * f / 48000f);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// S1: an effect beside a clip and beside each instrument: the channels and the level it is
        /// given as the source's volume, pan and place change, two of them in order, switched off,
        /// and what is left of it when its source stops and plays again.
        /// </summary>
        [UnityTest, Explicit, Category("SoundSpike"), Timeout(120000)] // Phase 8, M1
        public IEnumerator EffectsBesideASource()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Allocate();
            var lines = new List<string>();
            var listener = new GameObject("Listener", typeof(AudioListener));

            foreach (string kind in new[] { "mono clip", "stereo clip", "subtractive", "wavetable", "resonator" })
            {
                var go = new GameObject(kind);
                go.SetActive(false);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.dopplerLevel = 0f;
                NoteSynthGeneratorBase synth = null;
                ResonatorGenerator resonator = null;
                if (kind == "subtractive") synth = go.AddComponent<SubtractiveSynthGenerator>();
                else if (kind == "wavetable") synth = go.AddComponent<WavetableSynthGenerator>();
                else if (kind == "resonator") resonator = go.AddComponent<ResonatorGenerator>();
                else
                {
                    source.clip = SineClip(kind == "mono clip" ? 1 : 2);
                    source.loop = true;
                }
                ProbeEffect first = AddProbe(go, 1, 0.5f), second = AddProbe(go, 2);
                go.SetActive(true);
                if (synth == null && resonator == null) source.Play();
                yield return LiveSynth.WaitRealtime(0.4f);
                synth?.NoteOn(69, 1f);
                yield return LiveSynth.WaitRealtime(0.4f);
                lines.Add($"{kind}: {first.instances} instance(s); at volume 1: first {See(first)}; second, after a gain of 0.5, {See(second)}; the listener {ListenerDb():F1} dB");
                if (resonator != null)
                {
                    Assert.That(Blocks(first), Is.GreaterThan(0), "no effect beside the resonator");
                    Object.Destroy(go);
                    yield return null;
                    continue;
                }
                source.volume = 0.1f;
                yield return LiveSynth.WaitRealtime(0.25f);
                lines.Add($"  volume 0.1: first {See(first)}; the listener {ListenerDb():F1} dB");
                source.volume = 1f;
                source.panStereo = -1f;
                yield return LiveSynth.WaitRealtime(0.25f);
                lines.Add($"  panned left: first {See(first)}");
                source.panStereo = 0f;
                source.spatialBlend = 1f;
                go.transform.position = new Vector3(10f, 0f, 0f);
                yield return LiveSynth.WaitRealtime(0.25f);
                lines.Add($"  3D, 10 m to the right: first {See(first)}; the listener {ListenerDb():F1} dB");
                source.spatialBlend = 0f;
                first.enabled = false;
                yield return LiveSynth.WaitRealtime(0.25f);
                long bypassed = Blocks(first);
                yield return LiveSynth.WaitRealtime(0.25f);
                lines.Add($"  first switched off: {Blocks(first) - bypassed} of its blocks in 0.25 s; second {See(second)}");
                first.enabled = true;
                yield return LiveSynth.WaitRealtime(0.25f);
                int stateBefore = State(first), instancesBefore = first.instances;
                source.Stop();
                yield return LiveSynth.WaitRealtime(0.1f);
                long stopped = Blocks(first);
                yield return LiveSynth.WaitRealtime(0.25f);
                long after = Blocks(first) - stopped;
                int disposed = Disposed(first);
                source.Play();
                yield return LiveSynth.WaitRealtime(0.25f);
                lines.Add($"  stopped: {after} blocks in the next 0.25 s, disposed {disposed} times; played again: {first.instances - instancesBefore} new instance(s), its count {stateBefore} before and {State(first)} after");
                Object.Destroy(go);
                yield return null;
            }
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.2f);
            Free();
            Debug.Log("P8M1 S1:\n" + string.Join("\n", lines));
            yield return new ExitPlayMode();
        }

        RootOutputInstance MakeRoot()
        {
            Root->who = 10;
            Root->gain = 0f;
            return ControlContext.builtIn.AllocateRootOutput(new ProbeRootRealtime { record = Root, order = _order }, new ProbeRootControl { record = Root });
        }

        /// <summary>One block's order of probes, and how many blocks had that order.</summary>
        string Orders(int from)
        {
            int n = Math.Min(_order->written, ProbeOrder.Capacity);
            var blocks = new Dictionary<long, List<int>>();
            for (int i = from; i < n; i++)
            {
                long time = _order->entries[i] >> 8;
                if (!blocks.TryGetValue(time, out List<int> who)) blocks[time] = who = new List<int>();
                who.Add((int)(_order->entries[i] & 0xFF));
            }
            return string.Join("; ", blocks.Values.Select(b => string.Join(" ", b)).GroupBy(b => b).OrderByDescending(g => g.Count()).Take(4).Select(g => $"[{g.Key}] {g.Count()} blocks"));
        }

        int Written() => _order->written;

        /// <summary>
        /// S2: in what order and on which threads three sources (1 to 3), a fourth 2D source that
        /// would carry the bus (4) and a root output (10 early, 11 process, 12 end) run in a block,
        /// whether the root output is handed the sources' mix, and whether the listener's volume and
        /// pause reach it.
        /// </summary>
        [UnityTest, Explicit, Category("SoundSpike"), Timeout(120000)] // Phase 8, M1
        public IEnumerator SourcesAndARootOutput()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Allocate();
            var lines = new List<string>();
            var listener = new GameObject("Listener", typeof(AudioListener));
            AudioClip clip = SineClip(2);
            var probes = new List<ProbeEffect>();
            // The bus's source is made second, so that its place in the order says something.
            foreach (int who in new[] { 1, 4, 2, 3 })
            {
                var go = new GameObject("Source " + who);
                go.SetActive(false);
                var source = go.AddComponent<AudioSource>();
                source.clip = clip;
                source.loop = true;
                source.volume = 0.2f;
                source.spatialBlend = who == 4 ? 0f : 1f;
                probes.Add(AddProbe(go, who));
                go.SetActive(true);
                source.Play();
            }
            RootOutputInstance root = MakeRoot();
            yield return LiveSynth.WaitRealtime(0.5f);
            int from = Written();
            yield return LiveSynth.WaitRealtime(2f);
            lines.Add("order in a block: " + Orders(from));
            lines.Add("threads: " + Threads(probes));
            lines.Add(RootSees("with four sources"));
            AudioListener.volume = 0f;
            yield return LiveSynth.WaitRealtime(0.4f);
            lines.Add(RootSees("listener volume 0"));
            lines.Add($"  the listener reads {ListenerDb():F1} dB");
            SetRootGain(0.25f);
            yield return LiveSynth.WaitRealtime(0.4f);
            lines.Add($"  the root output adding a sine at -15 dB, listener volume 0: the listener reads {ListenerDb():F1} dB; {RootSees("then")}");
            AudioListener.volume = 1f;
            yield return LiveSynth.WaitRealtime(0.4f);
            lines.Add($"  listener volume 1: the listener reads {ListenerDb():F1} dB");
            AudioListener.pause = true;
            yield return LiveSynth.WaitRealtime(0.2f);
            long pausedRoot = RootBlocks(), pausedSource = Blocks(probes[0]);
            yield return LiveSynth.WaitRealtime(0.4f);
            lines.Add($"listener paused, 0.4 s: {RootBlocks() - pausedRoot} blocks of the root output, {Blocks(probes[0]) - pausedSource} of a source");
            AudioListener.pause = false;
            yield return LiveSynth.WaitRealtime(0.3f);

            // Does the order follow the order of play? The bus's source played again comes last.
            AudioSource bus = probes[1].GetComponent<AudioSource>();
            bus.Stop();
            yield return null;
            bus.Play();
            yield return LiveSynth.WaitRealtime(0.3f);
            from = Written();
            yield return LiveSynth.WaitRealtime(1f);
            lines.Add("order after the bus's source was played again: " + Orders(from));

            ControlContext.builtIn.Destroy(root);
            foreach (ProbeEffect p in probes) Object.Destroy(p.gameObject);
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.3f);
            Free();
            Debug.Log("P8M1 S2:\n" + string.Join("\n", lines));
            yield return new ExitPlayMode();
        }

        ProbeRecord* Root => _records + 4;
        long RootBlocks() => Root->blocks;
        void SetRootGain(float gain) => Root->gain = gain;
        string RootSees(string when) => Inv($"{when}: the root output is handed {Root->channelsOut} channels, L {LevelDb(Root->left):F1} dB, R {LevelDb(Root->right):F1} dB");

        string Threads(List<ProbeEffect> probes) =>
            string.Join(", ", probes.Select(p => $"source {p.record->who} on {p.record->thread}")) + $", the root output on {Root->thread}";
    }
}
