// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M8).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Midi.Ports;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Midi;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Stands in for RtMidi (phase 3 plan, M8): ports appear and vanish when a test says so, and
    /// an open port delivers bytes on the thread that calls <see cref="Send"/>. Closing a port
    /// waits for a delivery in progress, as a driver does.
    /// </summary>
    public sealed class FakeMidiPortSource : IMidiPortLibrary
    {
        readonly object _gate = new object();
        readonly List<string> _present = new List<string>();
        readonly Dictionary<string, FakePort> _open = new Dictionary<string, FakePort>();

        public int Lists { get; private set; }

        sealed class FakePort : IMidiInputPort
        {
            public string Name { get; set; }
            public MidiPortBytesHandler handler;
            public FakeMidiPortSource source;
            public bool disposed;
            public readonly object deliver = new object();

            public bool Deliver(byte[] bytes)
            {
                lock (deliver)
                {
                    if (disposed) return false;
                    handler(bytes);
                    return true;
                }
            }

            public void Dispose()
            {
                lock (deliver) disposed = true;
                lock (source._gate)
                    if (source._open.TryGetValue(Name, out FakePort p) && p == this) source._open.Remove(Name);
            }
        }

        public void Add(string name) { lock (_gate) _present.Add(name); }
        public void Remove(string name) { lock (_gate) _present.Remove(name); }
        public bool IsOpen(string name) { lock (_gate) return _open.ContainsKey(name); }

        public int InputCount { get { lock (_gate) return _present.Count; } }
        public int OutputCount => 0;
        public void ListOutputs(List<string> names) => names.Clear();

        public IMidiOutputPort OpenOutput(string name, out string problem)
        {
            problem = "No output.";
            return null;
        }

        public void ListInputs(List<string> names)
        {
            lock (_gate)
            {
                names.Clear();
                names.AddRange(_present);
                Lists++;
            }
        }

        public IMidiInputPort OpenInput(string name, MidiPortBytesHandler handler, out string problem)
        {
            problem = null;
            var port = new FakePort { Name = name, handler = handler, source = this };
            lock (_gate) _open[name] = port;
            return port;
        }

        /// <summary>Delivers bytes on the calling thread; false when the port is not open.</summary>
        public bool Send(string name, params byte[] bytes)
        {
            FakePort port;
            lock (_gate)
                if (!_open.TryGetValue(name, out port)) return false;
            return port.Deliver(bytes);
        }
    }

    /// <summary>Sleeps the main thread once, in <c>Update</c>, when asked.</summary>
    public sealed class MainThreadSleeper : MonoBehaviour
    {
        public int sleepMilliseconds;
        public volatile bool sleeping;
        public volatile bool done;

        void Update()
        {
            if (sleepMilliseconds <= 0 || done) return;
            sleeping = true;
            Thread.Sleep(sleepMilliseconds);
            sleeping = false;
            done = true;
        }
    }

    /// <summary>MIDI on its own thread, and hot-plug (phase 3 plan §5.4, M8), with a fake port source.</summary>
    public class MidiThreadTests
    {
        public const string PortA = "Fake A";

        public static (GameObject listener, SubtractiveSynthGenerator synth, MidiSynthInput midi, FakeMidiPortSource source) Create(
            Action<SubtractiveSynthGenerator> configure = null, params string[] ports)
        {
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.initialPatch.Set(SubtractiveParam.MasterGainDb, -30f);
                configure?.Invoke(s);
            });
            var source = new FakeMidiPortSource();
            foreach (string p in ports) source.Add(p);
            var go = new GameObject("MIDI");
            go.SetActive(false);
            var midi = go.AddComponent<MidiSynthInput>();
            midi.synth = synth;
            MidiPorts.Library = source;
            go.SetActive(true);
            return (listener, synth, midi, source);
        }

        public static void Destroy(GameObject listener, SubtractiveSynthGenerator synth, MidiSynthInput midi)
        {
            if (midi != null) UnityEngine.Object.Destroy(midi.gameObject);
            LiveSynth.Destroy(listener, synth);
        }

        /// <summary>Back to RtMidi's library, made again at its next use.</summary>
        [TearDown]
        public void RestoreTheLibrary() => MidiPorts.Library = null;

        static int OpenPorts(MidiSynthInput midi) => ((MidiEveryPortInput)midi.Source).OpenPorts;

        public static IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (!condition() && Time.realtimeSinceStartup - start < seconds) yield return null;
        }

        /// <summary>A note sent while the main thread sleeps 300 ms reaches the engine on its frame.</summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // M8
        public IEnumerator MidiNoteIsOnTimeWhileTheMainThreadSleeps()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, midi, source) = Create(s => s.captureMargins = 64, PortA);
            yield return WaitUntil(() => midi.ThreadInput != null && midi.ThreadInput.IsLive && source.IsOpen(PortA), 5f);
            yield return LiveSynth.WaitRealtime(0.5f);
            var started = new List<(int id, float pitch, float frameTime)>();
            synth.NoteStarted += (id, pitch, velocity) => started.Add((id, pitch, Time.realtimeSinceStartup));

            var sleeper = synth.gameObject.AddComponent<MainThreadSleeper>();
            bool sent = false;
            var thread = new Thread(() =>
            {
                while (!sleeper.sleeping) Thread.Sleep(1);
                Thread.Sleep(50);
                sent = source.Send(PortA, 0x90, 60, 100);
                Thread.Sleep(100);
                source.Send(PortA, 0x80, 60, 0);
            }) { IsBackground = true };
            thread.Start();
            sleeper.sleepMilliseconds = 300;
            yield return WaitUntil(() => sleeper.done, 5f);
            thread.Join();
            yield return LiveSynth.WaitRealtime(0.3f);

            bool queried = synth.TryQuery(out SynthQuery q);
            long[] margins = queried ? LiveSynth.ReadMargins(q) : Array.Empty<long>();
            SynthRingCounters counters = midi.ThreadInput.Counters;
            Destroy(listener, synth, midi);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"M8 MIDI during a 300 ms main-thread sleep: margins {string.Join(", ", margins)} frames, late {q.latest.eventsLate}; ring applied {counters.applied}; NoteStarted raised {started.Count}"));
            Assert.That(sent, Is.True);
            Assert.That(margins.Length, Is.EqualTo(2), "note-on and note-off reached the engine");
            Assert.That(margins.Min(), Is.GreaterThanOrEqualTo(0), "a MIDI event was late");
            Assert.That(q.latest.eventsLate, Is.EqualTo(0));
            Assert.That(started.Count, Is.EqualTo(1));
            Assert.That(started[0].pitch, Is.EqualTo(60f));
        }

        /// <summary>Keys light (NoteStarted, NoteEnded) and knobs move (ParameterChanged, the patch) for MIDI input, on the main thread.</summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // M8
        public IEnumerator MidiRaisesTheGeneratorsEventsOnTheMainThread()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, midi, source) = Create(null, PortA);
            yield return WaitUntil(() => midi.ThreadInput != null && midi.ThreadInput.IsLive && source.IsOpen(PortA), 5f);
            int mainThread = Thread.CurrentThread.ManagedThreadId;
            var log = new List<string>();
            bool offThread = false;
            synth.NoteStarted += (id, pitch, velocity) => { log.Add(Inv($"on {pitch} {velocity:F3}")); offThread |= Thread.CurrentThread.ManagedThreadId != mainThread; };
            synth.NoteEnded += id => { log.Add("off"); offThread |= Thread.CurrentThread.ManagedThreadId != mainThread; };
            synth.ParameterChanged += (p, v) => { log.Add(Inv($"{p} {v:F1}")); offThread |= Thread.CurrentThread.ManagedThreadId != mainThread; };
            var thread = new Thread(() =>
            {
                source.Send(PortA, 0x90, 64, 127);
                source.Send(PortA, 0xB0, 74, 0);
                source.Send(PortA, 0x80, 64, 0);
            });
            thread.Start();
            thread.Join();
            yield return null;
            yield return null;
            float cutoff = synth.GetParameterTarget(SubtractiveParam.CutoffHz);
            synth.initialPatch.TryGet(SubtractiveParam.CutoffHz, out float patchCutoff);
            Destroy(listener, synth, midi);
            yield return new ExitPlayMode();

            Debug.Log("M8 events for MIDI: " + string.Join("; ", log));
            Assert.That(offThread, Is.False, "an event was raised off the main thread");
            Assert.That(log, Is.EqualTo(new[] { "on 64 1.000", "CutoffHz 20.0", "off" }));
            Assert.That(cutoff, Is.EqualTo(20f));
            Assert.That(patchCutoff, Is.EqualTo(20f));
        }

        /// <summary>Voice identifiers stay unique with notes from a MIDI thread and the main thread at once.</summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // M8
        public IEnumerator VoiceIdsStayUniqueAcrossThreads()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, midi, source) = Create(null, PortA);
            yield return WaitUntil(() => midi.ThreadInput != null && midi.ThreadInput.IsLive && source.IsOpen(PortA), 5f);
            var ids = new List<int>();
            synth.NoteStarted += (id, pitch, velocity) => ids.Add(id);
            bool stop = false;
            int midiNotes = 0;
            var thread = new Thread(() =>
            {
                while (!Volatile.Read(ref stop) && midiNotes < 400)
                {
                    byte key = (byte)(36 + midiNotes % 48);
                    source.Send(PortA, 0x90, key, 90);
                    source.Send(PortA, 0x80, key, 0);
                    midiNotes++;
                    Thread.Sleep(2);
                }
            }) { IsBackground = true };
            thread.Start();
            int mainNotes = 0;
            for (int frame = 0; frame < 80; frame++)
            {
                for (int k = 0; k < 5; k++)
                {
                    int id = synth.NoteOn(72 + k, 0.5f);
                    synth.NoteOff(id);
                    mainNotes++;
                }
                yield return null;
            }
            Volatile.Write(ref stop, true);
            thread.Join();
            yield return null;
            yield return null;
            Destroy(listener, synth, midi);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"M8 voice ids: {mainNotes} notes from the main thread, {midiNotes} from the MIDI thread, {ids.Count} ids, {ids.Distinct().Count()} distinct"));
            Assert.That(ids.Count, Is.EqualTo(mainNotes + midiNotes));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count), "a voice identifier was given twice");
        }

        /// <summary>Disabling the component releases its held notes; no callback runs after it.</summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // M8
        public IEnumerator DisablingReleasesHeldNotesAndStopsCallbacks()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, midi, source) = Create(s => s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.05f), PortA);
            yield return WaitUntil(() => midi.ThreadInput != null && midi.ThreadInput.IsLive && source.IsOpen(PortA), 5f);
            var held = new HashSet<int>();
            synth.NoteStarted += (id, pitch, velocity) => held.Add(id);
            synth.NoteEnded += id => held.Remove(id);
            source.Send(PortA, 0x90, 60, 100);
            source.Send(PortA, 0x90, 64, 100);
            source.Send(PortA, 0x91, 67, 100);
            yield return LiveSynth.WaitRealtime(0.3f);
            int heldBefore = held.Count;
            int voicesBefore = synth.LatestReport.voicesActive;
            midi.enabled = false;
            bool deliveredAfter = source.Send(PortA, 0x90, 72, 100);
            yield return LiveSynth.WaitRealtime(0.5f);
            int voicesAfter = synth.LatestReport.voicesActive;
            long afterClose = midi.MessagesAfterClose;
            bool open = source.IsOpen(PortA);
            Destroy(listener, synth, midi);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"M8 disable: held {heldBefore} then {held.Count}, voices {voicesBefore} then {voicesAfter}, port open {open}, delivered after {deliveredAfter}, handled after close {afterClose}"));
            Assert.That(heldBefore, Is.EqualTo(3));
            Assert.That(voicesBefore, Is.EqualTo(3));
            Assert.That(held, Is.Empty, "a NoteEnded is missing");
            Assert.That(voicesAfter, Is.EqualTo(0), "a voice still sounds");
            Assert.That(open, Is.False);
            Assert.That(deliveredAfter, Is.False);
            Assert.That(afterClose, Is.EqualTo(0));
        }

        /// <summary>A port that appears is opened within the rescan period; one that vanishes is closed and its held notes released.</summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // M8
        public IEnumerator HotPlugOpensNewPortsAndReleasesVanishedOnes()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, midi, source) = Create(s => s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.05f));
            yield return WaitUntil(() => midi.ThreadInput != null && midi.ThreadInput.IsLive, 5f);
            Assert.That(OpenPorts(midi), Is.EqualTo(0));
            var held = new HashSet<int>();
            synth.NoteStarted += (id, pitch, velocity) => held.Add(id);
            synth.NoteEnded += id => held.Remove(id);

            float added = Time.realtimeSinceStartup;
            source.Add(PortA);
            yield return WaitUntil(() => source.IsOpen(PortA), 5f);
            float openedAfter = Time.realtimeSinceStartup - added;
            source.Send(PortA, 0x90, 60, 100);
            source.Send(PortA, 0x90, 67, 100);
            yield return LiveSynth.WaitRealtime(0.2f);
            int heldBefore = held.Count;

            float removed = Time.realtimeSinceStartup;
            source.Remove(PortA);
            yield return WaitUntil(() => !source.IsOpen(PortA), 5f);
            float closedAfter = Time.realtimeSinceStartup - removed;
            yield return LiveSynth.WaitRealtime(0.5f);
            int voices = synth.LatestReport.voicesActive;
            int ports = OpenPorts(midi);
            Destroy(listener, synth, midi);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"M8 hot-plug: opened {openedAfter:F2} s after it appeared, closed {closedAfter:F2} s after it vanished; held {heldBefore} then {held.Count}; voices after {voices}"));
            Assert.That(openedAfter, Is.LessThan(2.2f));
            Assert.That(closedAfter, Is.LessThan(2.2f));
            Assert.That(heldBefore, Is.EqualTo(2));
            Assert.That(held, Is.Empty);
            Assert.That(voices, Is.EqualTo(0));
            Assert.That(ports, Is.EqualTo(0));
        }
    }
}
