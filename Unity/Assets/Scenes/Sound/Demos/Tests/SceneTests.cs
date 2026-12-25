// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M8: the VoiceSwarm scene's checks).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Unity;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Sonosthesia.Sound.Editor;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>
    /// The demo scenes of phase 4 (plan §5.5), opened from <c>Assets/Scenes/Sound</c> and played:
    /// the same frame as <c>Sonosthesia.Sound.PlayTests.SceneTests</c> (no error logged; checks
    /// after 60 frames; a failed check is held until Play Mode is left). Here rather than in the
    /// package's scene tests because the scenes' scripts are in <c>Sonosthesia.Sound.Demos</c>,
    /// which a package cannot reference. Run with the machine unlocked (plan §3, rule 5).
    /// </summary>
    public partial class SceneTests
    {
        const string SceneFolder = SoundFolders.Scenes + "/";
        const int SettleFrames = 60;

        readonly List<string> _errors = new List<string>();
        ExceptionDispatchInfo _failure;

        void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                lock (_errors) _errors.Add(type + ": " + condition);
        }

        void Open(string scene)
        {
            _errors.Clear();
            _failure = null;
            string path = SceneFolder + scene + ".unity";
            if (!System.IO.File.Exists(path)) Assert.Ignore(path + " is missing: run Sonosthesia > Sound > Scenes > " + scene);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Application.logMessageReceivedThreaded += OnLog;
        }

        IEnumerator Check(Func<IEnumerator> checks)
        {
            for (int i = 0; i < SettleFrames; i++) yield return null;
            var stack = new Stack<IEnumerator>();
            stack.Push(checks());
            while (stack.Count > 0)
            {
                bool more;
                try { more = stack.Peek().MoveNext(); }
                catch (Exception e)
                {
                    _failure = ExceptionDispatchInfo.Capture(e);
                    yield break;
                }
                if (!more) stack.Pop();
                else if (stack.Peek().Current is IEnumerator nested) stack.Push(nested);
                else yield return stack.Peek().Current;
            }
        }

        void Close(string scene)
        {
            Application.logMessageReceivedThreaded -= OnLog;
            LiveSynth.OpenEmptyScene();
            _failure?.Throw();
            lock (_errors) Assert.That(_errors, Is.Empty, scene + " logged errors");
        }

        [TearDown]
        public void TearDown() => Application.logMessageReceivedThreaded -= OnLog;

        static IEnumerator WaitForSwarm(VoiceSwarm swarm)
        {
            float start = Time.realtimeSinceStartup;
            while (swarm.FirstFrame < 0 && Time.realtimeSinceStartup - start < 5f) yield return null;
            Assert.That(swarm.FirstFrame, Is.GreaterThanOrEqualTo(0), "the swarm did not start in 5 s");
        }

        static double Correlation(IReadOnlyList<float> a, IReadOnlyList<float> b)
        {
            double ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
            for (int i = 0; i < a.Count; i++)
            {
                sab += (a[i] - ma) * (b[i] - mb);
                saa += (a[i] - ma) * (a[i] - ma);
                sbb += (b[i] - mb) * (b[i] - mb);
            }
            return saa > 0 && sbb > 0 ? sab / Math.Sqrt(saa * sbb) : 0;
        }

        static IEnumerator CheckVoiceSwarm()
        {
            var swarm = Object.FindAnyObjectByType<VoiceSwarm>();
            Assert.That(swarm, Is.Not.Null, "no VoiceSwarm");
            SubtractiveSynthGenerator synth = swarm.synth;
            NoteSynthState state = swarm.state;
            Assert.That(synth, Is.Not.Null, "the swarm has no synth");
            Assert.That(state, Is.Not.Null, "the swarm has no NoteSynthState");
            Assert.That(state.bands, Is.True, "the scene's NoteSynthState asks for band energies");
            yield return WaitForSwarm(swarm);
            yield return LiveSynth.WaitRealtime(1f);

            // Six active voices, each the voice of its body, each with a non-zero output peak (the
            // largest over a few frames: a block's peak may be read just after a voice's start).
            int n = VoiceSwarmTrajectory.Voices;
            var peaks = new float[n];
            for (int f = 0; f < 10; f++)
            {
                for (int i = 0; i < n; i++)
                    if (state.TryGetVoice(swarm.VoiceId(i), out VoiceState v)) peaks[i] = Math.Max(peaks[i], v.outputPeak);
                yield return null;
            }
            int active = state.Voices.Count(v => v.voiceId > 0 && v.stage != EnvelopeStage.Idle);
            Assert.That(active, Is.EqualTo(n), "active voices");

            // The offsets the engine holds are the bodies' places through the mapping: the generator's
            // memory of the streams exactly; the published state within the motion of a few blocks.
            var report = new List<string>();
            for (int i = 0; i < n; i++)
            {
                int id = swarm.VoiceId(i);
                Assert.That(state.TryGetVoice(id, out VoiceState voice), Is.True, $"body {i}'s voice {id} is not published");
                Assert.That(voice.stage, Is.Not.EqualTo(EnvelopeStage.Idle), $"body {i}");
                Assert.That(peaks[i], Is.GreaterThan(0f), $"body {i}'s voice has no output peak");
                SwarmOffsets mapped = swarm.mapping.Map(swarm.BoxPosition(i), swarm.Speed(i));
                SwarmOffsets sent = swarm.SentOffsets(i);
                for (int k = 0; k < VoiceSwarmTrajectory.Destinations.Length; k++)
                {
                    ModDestination d = VoiceSwarmTrajectory.Destinations[k];
                    Assert.That(VoiceSwarmTrajectory.Value(sent, k), Is.EqualTo(VoiceSwarmTrajectory.Value(mapped, k)), $"body {i} {d}: sent and mapped");
                    Assert.That(synth.TryGetVoiceOffset(id, d, out float held), Is.True, $"body {i} {d}: not held");
                    Assert.That(held, Is.EqualTo(VoiceSwarmTrajectory.Value(sent, k)), $"body {i} {d}: held");
                }
                float expectedPitch = VoiceSwarmTrajectory.BaseNote(i) + sent.pitch;
                Assert.That(voice.pan, Is.EqualTo(sent.pan).Within(0.15f), $"body {i}: pan at the engine");
                Assert.That(voice.soundingPitch, Is.EqualTo(expectedPitch).Within(0.6f), $"body {i}: sounding pitch at the engine");
                report.Add(Inv($"body {i}: pan {voice.pan:F3} (sent {sent.pan:F3}), pitch {voice.soundingPitch:F2} (base + sent {expectedPitch:F2}), cutoff {voice.cutoffHz:F0} Hz, peak {peaks[i]:F3}"));
            }

            // A body's scale follows its voice's level: over a release and a restart, the scales of
            // the bodies against their voices' output peaks.
            var scales = new List<float>();
            var levels = new List<float>();
            int releasesBefore = swarm.Releases, flashesBefore = swarm.Flashes;
            float watch = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - watch < 5f)
            {
                yield return null;
                for (int i = 0; i < n; i++)
                {
                    int id = swarm.VoiceId(i);
                    float peak = id > 0 && state.TryGetVoice(id, out VoiceState v) ? v.outputPeak : 0f;
                    levels.Add(peak);
                    scales.Add(swarm.bodies[i].localScale.x);
                }
            }
            double correlation = Correlation(levels, scales);
            float smallest = scales.Min(), largest = scales.Max();
            int releases = swarm.Releases - releasesBefore, flashes = swarm.Flashes - flashesBefore;
            float[] bands = state.Bands.ToArray();
            Debug.Log(Inv($"P4 VoiceSwarm scene: {active} active voices; {string.Join("; ", report)}; scale against peak over 5 s: correlation {correlation:F3}, scale {smallest:F3} to {largest:F3} m; releases {releases}, flashes {flashes}; bands block {state.BandsBlock}, dB {string.Join(" ", Enumerable.Range(0, bands.Length).Select(b => state.BandDb(b).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))}; events lost {state.EventsLost}"));
            Assert.That(releases, Is.GreaterThanOrEqualTo(1), "no release in 5 s");
            Assert.That(flashes, Is.GreaterThanOrEqualTo(1), "no ring flashed on a restart");
            Assert.That(correlation, Is.GreaterThan(0.8), "scale against output peak");
            Assert.That(largest - smallest, Is.GreaterThan(0.2f * swarm.bodyDiameter), "the scales hardly change");
            Assert.That(state.BandsBlock, Is.GreaterThanOrEqualTo(0), "no band energies");
            Assert.That(bands.Max(), Is.GreaterThan(0f), "the bands are silent");
            Assert.That(state.EventsLost, Is.EqualTo(0), "voice events lost");
        }

        /// <summary>
        /// Phase 4, M8: the VoiceSwarm scene plays without error; six active voices, each with an
        /// output peak; the offsets at the engine are the bodies' places through the mapping; a
        /// body's scale follows its voice's level; a ring flashes on a restart; the bands sound.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 4, M8
        public IEnumerator VoiceSwarmWorks()
        {
            Open("VoiceSwarm");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckVoiceSwarm);
            yield return new ExitPlayMode();
            Close("VoiceSwarm");
        }

        static IEnumerator CheckVoiceSwarmLiveEqualsOffline()
        {
            var swarm = Object.FindAnyObjectByType<VoiceSwarm>();
            Assert.That(swarm, Is.Not.Null, "no VoiceSwarm");
            SubtractiveSynthGenerator synth = swarm.synth;
            // A new instance that captures and records, then the swarm from its start.
            swarm.enabled = false;
            yield return null;
            synth.captureFrames = 48000 * 11;
            synth.recordEvents = true;
            synth.Source.Stop();
            synth.Source.Play();
            // The old instance's stream frame must not be taken for the new one's.
            yield return null;
            yield return null;
            float start = Time.realtimeSinceStartup;
            while (synth.StreamFrame < 0 && Time.realtimeSinceStartup - start < 5f) yield return null;
            Assert.That(synth.StreamFrame, Is.GreaterThanOrEqualTo(0), "the new instance did not start");
            swarm.enabled = true;
            yield return LiveSynth.WaitRealtime(10f);
            int releases = swarm.Releases;

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            long late = query.latest.eventsLate, dropped = query.latest.eventsDropped;
            SynthRingCounters ring = synth.ReadRingCounters(SynthDirectLink.MainRing);
            long refused = ring.full + ring.noInstance + query.pipeRefusals;
            int sampleRate = query.sampleRate;
            var (left, right) = SynthHostTests.RenderOfflineStereo(synth, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate);
            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            int notes = events.Count(e => e.kind == SynthEventKind.NoteOn), offs = events.Count(e => e.kind == SynthEventKind.NoteOff);
            int streams = events.Count(e => e.kind == SynthEventKind.VoiceParameter);
            Debug.Log(Inv($"P4 VoiceSwarm live against offline: {liveLeft.Length} frames ({liveLeft.Length / (double)sampleRate:F2} s), {events.Count} events ({notes} note-ons, {offs} note-offs, {streams} offsets), releases {releases}; late {late}, dropped {dropped}, refused {refused}; first difference left {firstLeft}, right {firstRight}; RMS left {Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft):F4}"));
            Assert.That(liveLeft.Length, Is.GreaterThanOrEqualTo(sampleRate * 9), "less than nine seconds captured");
            Assert.That(late, Is.EqualTo(0), "late");
            Assert.That(dropped, Is.EqualTo(0), "dropped");
            Assert.That(refused, Is.EqualTo(0), "refused");
            Assert.That(releases, Is.GreaterThanOrEqualTo(2), "releases in ten seconds");
            Assert.That(Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft), Is.GreaterThan(0.005));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
        }

        /// <summary>
        /// Phase 4, M8: ten seconds of the VoiceSwarm scene, captured live from a fresh instance,
        /// equal the offline render of the events it sent, on both channels; nothing late.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 4, M8
        public IEnumerator VoiceSwarmLiveEqualsOffline()
        {
            Open("VoiceSwarm");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckVoiceSwarmLiveEqualsOffline);
            yield return new ExitPlayMode();
            Close("VoiceSwarm");
        }

        // ---- ScrapeTable (phase 4, M15) ----

        static void SendTouch<T>(VisualElement target, int finger, Vector2 panelPosition, TouchPhase phase)
            where T : PointerEventBase<T>, new()
        {
            var touch = new Touch
            {
                fingerId = finger, position = panelPosition, phase = phase, pressure = 1f, maximumPossiblePressure = 1f,
                type = TouchType.Direct, tapCount = 1,
            };
            using T e = PointerEventBase<T>.GetPooled(touch, EventModifiers.None);
            e.target = target;
            target.SendEvent(e);
        }

        static IEnumerator WaitForBlocks(ResonatorGenerator resonator)
        {
            float start = Time.realtimeSinceStartup;
            while (resonator.LatestReport.blockCounter <= 0 && Time.realtimeSinceStartup - start < 5f) yield return null;
            long first = resonator.LatestReport.blockCounter;
            Assert.That(first, Is.GreaterThan(0), "the resonator reported no block in 5 s");
            yield return LiveSynth.WaitRealtime(0.25f);
            Assert.That(resonator.LatestReport.blockCounter, Is.GreaterThan(first), "the resonator stopped reporting blocks");
        }

        static ScrapeTable FindTable()
        {
            var table = Object.FindAnyObjectByType<ScrapeTable>();
            Assert.That(table, Is.Not.Null, "no ScrapeTable");
            Assert.That(table.resonator, Is.Not.Null, "the table has no resonator");
            Assert.That(table.state, Is.Not.Null, "the table has no ResonatorState");
            return table;
        }

        static IEnumerator CheckScrapeTable()
        {
            ScrapeTable table = FindTable();
            ResonatorGenerator resonator = table.resonator;
            ResonatorState state = table.state;
            yield return WaitForBlocks(resonator);
            Assert.That(table.Stage, Is.Not.Null, "the band's stage is not bound");
            Assert.That(table.BandRoot.Q<Button>("drop"), Is.Not.Null, "the band has no Drop button");
            var struck = new List<VoiceEvent>();
            state.Struck += e => struck.Add(e);
            long lateAtStart = resonator.LatestReport.eventsLate;

            // A touch pointer dragged along the bar's centre line, from 0.2 to 0.8 over 60 frames,
            // through the band's stage as the scene's pointers come.
            const int finger = 7;
            int pointer = PointerId.touchPointerIdBase + finger;
            SendTouch<PointerDownEvent>(table.Stage, finger, table.PanelPosition(table.BarPoint(0.2f)), TouchPhase.Began);
            yield return null;
            int contact = table.PointerContactId(pointer);
            float worstPosition = 0f, excitation = 0f, outputPeak = 0f;
            int followed = 0;
            for (int f = 1; f <= 60; f++)
            {
                float along = 0.2f + 0.6f * f / 60f;
                SendTouch<PointerMoveEvent>(table.Stage, finger, table.PanelPosition(table.BarPoint(along)), TouchPhase.Moved);
                yield return null;
                int id = table.PointerContactId(pointer);
                if (id > 0 && resonator.TryGetContact(id, ContactParam.Position, out float position))
                {
                    worstPosition = Math.Max(worstPosition, Math.Abs(position - along));
                    followed++;
                }
                if (id > 0 && state.TryGetContact(id, out ContactState cs)) excitation = Math.Max(excitation, cs.excitationPeak);
                outputPeak = Math.Max(outputPeak, resonator.LatestReport.peak);
            }
            int dragged = table.PointerContactId(pointer);
            bool markShown = table.pointerMarks[0] != null && table.pointerMarks[0].gameObject.activeSelf;
            SendTouch<PointerUpEvent>(table.Stage, finger, table.PanelPosition(table.BarPoint(0.8f)), TouchPhase.Ended);
            yield return null;
            int contactsAfterLift = resonator.ContactCount;
            long lateAfterDrag = resonator.LatestReport.eventsLate;

            // Drop: three marbles fall on the bar and strike it.
            int strikesBefore = table.StrikesSent;
            table.Drop();
            float wavePeak = 0f, dropStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - dropStart < 2f)
            {
                yield return null;
                wavePeak = Math.Max(wavePeak, table.WavePeak);
            }
            int strikes = table.StrikesSent - strikesBefore;
            int flashes = table.Flashes;

            // Slots: six more marbles land and roll; a pointer put down then still gets a contact
            // (a pointer comes first), and marbles that have come to rest give their slots back.
            float[] places = { 0.15f, 0.3f, 0.45f, 0.6f, 0.75f, 0.9f };
            for (int i = 0; i < places.Length; i++) table.DropAt(places[i], 0.12f + 0.03f * i, 0.4f * (i % 2 == 0 ? 1f : -1f), 0.12f * (i % 2 == 0 ? 1f : -1f));
            float landStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - landStart < 0.5f) yield return null;
            int marbleContactsRolling = table.Marbles.Count(m => m != null && m.ContactId > 0);
            Vector3 eye = table.sceneCamera.transform.position;
            Vector3 target = table.BarPoint(0.5f);
            table.PointerDown(pointer + 1, new Ray(eye, target - eye));
            yield return null;
            yield return null;
            int priorityContact = table.PointerContactId(pointer + 1);
            table.PointerUp(pointer + 1);
            float restStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - restStart < 2.5f) yield return null;
            int marbleContactsAtRest = table.Marbles.Count(m => m != null && m.ContactId > 0);
            int stillHolding = table.Marbles.Count(m => m != null && m.ContactId > 0 && m.Slide.speed * table.mapping.slideFullSpeed < table.stillSpeed);
            Debug.Log(Inv($"P4M15 ScrapeTable slots: {table.Marbles.Count} marbles, {marbleContactsRolling} marble contacts 0.5 s after six landed, the pointer's contact {priorityContact}, marble contacts 2.5 s later {marbleContactsAtRest} ({stillHolding} of them still), sliding contacts started {table.SlidingContactsStarted}"));
            long late = resonator.LatestReport.eventsLate;
            table.Clear();
            Assert.That(priorityContact, Is.GreaterThan(0), "a pointer on the bar got no contact while marbles held slots");
            Assert.That(stillHolding, Is.EqualTo(0), "a marble at rest still holds a contact");
            Assert.That(marbleContactsRolling, Is.LessThanOrEqualTo(ScrapedResonator.MaxContacts), "more contacts than touch at once");
            Assert.That(marbleContactsAtRest, Is.LessThanOrEqualTo(ScrapedResonator.MaxContacts), "more contacts than touch at once");
            Debug.Log(Inv($"P4M15 ScrapeTable scene: drag contact {dragged} (at its first frame {contact}), position followed in {followed} of 60 frames within {worstPosition:F4}, excitation peak {excitation:F4}, output peak {outputPeak:F4}, mark shown {markShown}; contacts after the lift {contactsAfterLift}; ") +
                      Inv($"Drop: {strikes} strikes sent, {struck.Count} Struck events, {flashes} flashes, wave peak {wavePeak:F4}; strikes [{string.Join("; ", table.StrikeLog.Select(s => Inv($"marble {s.marble} at {s.position:F2} strength {s.strength:F2} impulse {s.impulse:F4} offset {s.offset * 1000:F1} ms")))}]; late at the start {lateAtStart}, after the drag {lateAfterDrag}, at the end {late}"));
            Assert.That(dragged, Is.GreaterThan(0), "the dragged pointer has no contact");
            Assert.That(followed, Is.GreaterThanOrEqualTo(55), "the contact's position was not read back");
            Assert.That(worstPosition, Is.LessThan(0.01f), "the contact's position follows the pointer");
            Assert.That(excitation, Is.GreaterThan(1e-4f), "scraping excited nothing");
            Assert.That(outputPeak, Is.GreaterThan(1e-4f), "scraping made no sound");
            Assert.That(markShown, Is.True, "the pointer's mark was not shown");
            Assert.That(contactsAfterLift, Is.EqualTo(0), "lifting ended the contact");
            Assert.That(strikes, Is.GreaterThanOrEqualTo(3), "three marbles dropped, fewer strikes");
            Assert.That(struck.Count, Is.GreaterThanOrEqualTo(3), "Struck events");
            Assert.That(flashes, Is.GreaterThanOrEqualTo(1), "no marble flashed at its Struck event");
            Assert.That(late, Is.EqualTo(0), "late events");
        }

        /// <summary>
        /// Phase 4, M15: the ScrapeTable scene plays without error; a touch pointer dragged along the
        /// bar through the band's stage is a contact whose position follows it and whose excitation
        /// is non-zero; lifting it ends the contact; Drop gives strikes and Struck events.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 4, M15
        public IEnumerator ScrapeTableWorks()
        {
            Open("ScrapeTable");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckScrapeTable);
            yield return new ExitPlayMode();
            Close("ScrapeTable");
        }

        static IEnumerator CheckScrapeTableStrikeTiming()
        {
            ScrapeTable table = FindTable();
            ResonatorGenerator resonator = table.resonator;
            yield return WaitForBlocks(resonator);
            var struckFrames = new List<long>();
            table.state.Struck += e => struckFrames.Add(e.frame);
            int sampleRate = resonator.SampleRate;
            // Long frames and short steps: some sixteen physics steps per rendered frame. Two marbles
            // dropped together from 0.30 m and 0.33 m land some 12 ms (three steps) apart.
            float fixedStep = Time.fixedDeltaTime;
            Time.fixedDeltaTime = 0.004f;
            Application.targetFrameRate = 15;
            ScrapeTable.StrikeRecord first = default, second = default;
            bool found = false;
            int attempts = 0;
            var report = new List<string>();
            try
            {
                while (!found && attempts < 8)
                {
                    attempts++;
                    table.Clear();
                    yield return null;
                    int logStart = table.StrikeLog.Count;
                    ScrapeMarble a = table.DropAt(0.3f, 0.30f), b = table.DropAt(0.7f, 0.33f);
                    float start = Time.realtimeSinceStartup;
                    while ((a.Strikes == 0 || b.Strikes == 0) && Time.realtimeSinceStartup - start < 2f) yield return null;
                    var log = table.StrikeLog.Skip(logStart).ToList();
                    var fa = log.FirstOrDefault(s => s.marble == a.Number);
                    var fb = log.FirstOrDefault(s => s.marble == b.Number);
                    report.Add(Inv($"attempt {attempts}: marble {a.Number} step {fa.fixedTime:F4} frame {fa.renderedFrame}, marble {b.Number} step {fb.fixedTime:F4} frame {fb.renderedFrame}"));
                    if (fa.marble == 0 || fb.marble == 0) continue;
                    if (fa.renderedFrame == fb.renderedFrame && fa.fixedTime != fb.fixedTime)
                    {
                        first = fa;
                        second = fb;
                        found = true;
                    }
                }
                yield return LiveSynth.WaitRealtime(0.5f);
            }
            finally
            {
                Time.fixedDeltaTime = fixedStep;
                Application.targetFrameRate = 60;
            }
            var all = table.StrikeLog.ToList();
            double worstClock = all.Count > 0 ? all.Max(s => Math.Abs(s.timeInCallback - s.fixedTime)) : -1;
            double expected = (second.fixedTime - first.fixedTime) * sampleRate;
            long spacing = second.frame - first.frame;
            long late = resonator.LatestReport.eventsLate;
            table.Clear();
            Debug.Log(Inv($"P4M15 strike timing: {string.Join("; ", report)}; ") +
                      Inv($"found {found}: steps {first.fixedTime:F4} and {second.fixedTime:F4} ({(second.fixedTime - first.fixedTime) * 1000:F1} ms, {expected:F1} samples), offsets {first.offset * 1000:F2} and {second.offset * 1000:F2} ms, frames {first.frame} and {second.frame} ({spacing} apart); ") +
                      Inv($"in every callback |Time.time - Time.fixedTime| at most {worstClock:E2} s over {all.Count} strikes; engine Struck at the sent frames: {struckFrames.Contains(first.frame)} {struckFrames.Contains(second.frame)}; late {late}"));
            Assert.That(found, Is.True, "no two landings in different steps of one frame in eight attempts");
            Assert.That(worstClock, Is.EqualTo(0.0), "Time.time reads the step's time inside a collision callback");
            Assert.That(first.offset, Is.GreaterThan(0.0), "the offsets are from the previous frame's time, so positive");
            Assert.That((double)spacing, Is.EqualTo(expected).Within(1.0), "the strikes are the steps' spacing apart, within one sample");
            Assert.That(struckFrames.Contains(first.frame) && struckFrames.Contains(second.frame), Is.True, "the engine struck at the frames sent");
            Assert.That(late, Is.EqualTo(0), "late events");
        }

        /// <summary>
        /// Phase 4, M15: two marbles landing in different physics steps of one rendered frame are
        /// struck the steps' spacing apart in samples, within one sample; inside a collision
        /// callback <c>Time.time</c> reads the step's time.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 4, M15
        public IEnumerator ScrapeTableStrikesKeepTheirPhysicsSteps()
        {
            Open("ScrapeTable");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckScrapeTableStrikeTiming);
            yield return new ExitPlayMode();
            Close("ScrapeTable");
        }

        static IEnumerator CheckScrapeTableLiveEqualsOffline()
        {
            ScrapeTable table = FindTable();
            ResonatorGenerator resonator = table.resonator;
            yield return WaitForBlocks(resonator);
            // A new instance that captures and records; then ten seconds of drops and a pointer.
            table.enabled = false;
            yield return null;
            resonator.captureFrames = 48000 * 11;
            resonator.captureMargins = 8192;
            resonator.recordEvents = true;
            resonator.Source.Stop();
            resonator.Source.Play();
            yield return null;
            yield return null;
            float wait = Time.realtimeSinceStartup;
            while (resonator.StreamFrame < 0 && Time.realtimeSinceStartup - wait < 5f) yield return null;
            Assert.That(resonator.StreamFrame, Is.GreaterThanOrEqualTo(0), "the new instance did not start");
            table.enabled = true;
            var struck = new List<long>();
            table.state.Struck += e => struck.Add(e.frame);
            Vector3 eye = table.sceneCamera.transform.position;
            const int pointer = 101;
            bool[] dropped = new bool[3];
            float[] dropTimes = { 0.3f, 4.5f, 7f };
            bool down = false, up = false;
            int upFrame = -1;
            int strikesBefore = table.StrikesSent, contactsBefore = table.ContactsStarted;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 10f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                for (int k = 0; k < dropTimes.Length; k++)
                    if (!dropped[k] && t >= dropTimes[k]) { dropped[k] = true; table.Drop(); }
                Vector3 target = table.BarPoint(0.5f + 0.3f * Mathf.Sin(2.5f * t), 0.2f * Mathf.Sin(1.7f * t));
                var ray = new Ray(eye, target - eye);
                if (!down && t >= 1f) { down = true; table.PointerDown(pointer, ray); }
                else if (down && !up) table.PointerMove(pointer, ray);
                if (down && !up && t >= 4f) { up = true; upFrame = Time.frameCount; table.PointerUp(pointer); }
            }
            int strikes = table.StrikesSent - strikesBefore, contacts = table.ContactsStarted - contactsBefore, slides = table.SlidingContactsStarted;
            Assert.That(resonator.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(resonator.RecordedEvents);
            long late = query.latest.eventsLate, dropped2 = query.latest.eventsDropped;
            int sampleRate = query.sampleRate;
            var (left, right) = ResonatorHostTests.RenderOffline(resonator, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate);
            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            int strikeEvents = events.Count(e => e.kind == SynthEventKind.Strike);
            // The late events, if any: margins arrive in the order the events were sent (events at time 0 write none).
            long[] margins = LiveSynth.ReadMargins(query);
            var timed = events.Where(e => e.time != 0).ToList();
            var lateOnes = new List<string>();
            for (int i = 0; i < margins.Length && i < timed.Count; i++)
                if (margins[i] < 0)
                {
                    // The neighbours in send order, with their margins: was it sent with an old time, or delivered late?
                    var around = new List<string>();
                    for (int j = Math.Max(0, i - 3); j <= Math.Min(timed.Count - 1, i + 3); j++)
                        around.Add(Inv($"{timed[j].kind}/{timed[j].voiceId}@{timed[j].time}({(j < margins.Length ? margins[j] : 0)})"));
                    int lateId = timed[i].voiceId;
                    string ends = string.Join(" ", table.ContactEnds.Where(c => c.contactId == lateId).Select(c => Inv($"{(c.pointer ? "pointer" : "marble")} frame {c.frame} in rendered frame {c.renderedFrame}")));
                    lateOnes.Add(Inv($"{timed[i].kind} id {timed[i].voiceId} param {timed[i].parameter} at {timed[i].time} by {-margins[i]} frames; around it {string.Join(" ", around)}; the table ended it: {ends}; the test lifted the pointer in rendered frame {upFrame}"));
                }
            int streams = events.Count(e => e.kind == SynthEventKind.VoiceParameter);
            table.Clear();
            Debug.Log(Inv($"P4M15 ScrapeTable live against offline: {liveLeft.Length} frames ({liveLeft.Length / (double)sampleRate:F2} s), {events.Count} events ({strikeEvents} strikes, {streams} contact streams); strikes sent {strikes}, contacts {contacts} ({slides} from resting marbles), Struck {struck.Count}; late {late}, dropped {dropped2}; first difference left {firstLeft}, right {firstRight}; RMS left {Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft):F4}; margins {margins.Length}, late ones [{string.Join("; ", lateOnes)}]"));
            Assert.That(liveLeft.Length, Is.GreaterThanOrEqualTo(sampleRate * 9), "less than nine seconds captured");
            Assert.That(late, Is.EqualTo(0), "late");
            Assert.That(dropped2, Is.EqualTo(0), "dropped");
            Assert.That(strikeEvents, Is.GreaterThanOrEqualTo(6), "three drops of three marbles");
            Assert.That(contacts, Is.GreaterThanOrEqualTo(1), "the pointer's contact");
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
        }

        /// <summary>
        /// Phase 4, M15: ten seconds of the ScrapeTable scene (three drops, a pointer scraping for
        /// three seconds, whatever marbles rest on the bar), captured live from a fresh instance,
        /// equal the offline render of the events it sent, on both channels; nothing late.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 4, M15
        public IEnumerator ScrapeTableLiveEqualsOffline()
        {
            Open("ScrapeTable");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckScrapeTableLiveEqualsOffline);
            yield return new ExitPlayMode();
            Close("ScrapeTable");
        }

        // ---- Phase 4, M16: the scene menu ----

        static IEnumerator WaitForScene(string scene)
        {
            float start = Time.realtimeSinceStartup;
            while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup - start < 10f) yield return null;
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Is.EqualTo(scene), "the scene did not load in 10 s");
            for (int i = 0; i < 30; i++) yield return null;
        }

        /// <summary>Every generator of the scene reports blocks, and they keep coming; returns them.</summary>
        static IEnumerator CheckGenerators(string scene, List<SynthGeneratorBase> found)
        {
            found.Clear();
            found.AddRange(Object.FindObjectsByType<SynthGeneratorBase>(FindObjectsSortMode.None));
            Assert.That(found, Is.Not.Empty, scene + " has no generator");
            float start = Time.realtimeSinceStartup;
            while (found.Any(g => g.LatestReport.blockCounter <= 0) && Time.realtimeSinceStartup - start < 5f) yield return null;
            long[] first = found.Select(g => g.LatestReport.blockCounter).ToArray();
            Assert.That(first.All(b => b > 0), Is.True, scene + ": a generator reported no block in 5 s");
            yield return LiveSynth.WaitRealtime(0.25f);
            for (int i = 0; i < found.Count; i++)
                Assert.That(found[i].LatestReport.blockCounter, Is.GreaterThan(first[i]), scene + ": " + found[i].name + " stopped reporting blocks");
        }

        static IEnumerator CheckSceneMenu()
        {
            // Phase 5 (M20, plan §5.15): the play scenes in the menu's order, and back to the first.
            string[] scenes = { "SynthPlay", "WavetablePlay", "TouchSurface", "VoiceSwarm", "ScrapeTable", "Drift", "Orbits", "Storm", "ShapePlay" };
            string[] order = scenes.Concat(new[] { "SynthPlay" }).ToArray();
            var report = new List<string>();
            var generators = new List<SynthGeneratorBase>();
            var previous = new List<SynthGeneratorBase>();
            for (int step = 0; step < order.Length; step++)
            {
                string scene = order[step];
                if (step > 0) yield return WaitForScene(scene);
                // The scene left ended its sound: its generators went with it.
                Assert.That(previous.All(g => g == null), Is.True, "a generator of the scene left is still there");
                yield return CheckGenerators(scene, generators);
                var menu = Object.FindAnyObjectByType<UI.Synth.SceneMenu>();
                Assert.That(menu, Is.Not.Null, scene + " has no scene menu");
                Assert.That(menu.Entries.Select(e => e.scene), Is.EqualTo(scenes), scene + ": the menu's list");
                Assert.That(menu.OpenButton, Is.Not.Null, scene + ": no Scenes button");
                // Back closes the list only: every band has a phone layout since phase 5 (M16), so none opens the list on Back.
                Assert.That(menu.backOpens, Is.False, scene + ": Back opens the list");
                Rect button = menu.OpenButton.worldBound;
                Assert.That(button.width > 0f && button.height > 0f, Is.True, scene + ": the Scenes button has no size");
                Assert.That(menu.IsOpen, Is.False, scene + ": the list is open at the start");
                menu.Open();
                yield return null;
                yield return null;
                Assert.That(menu.IsOpen, Is.True, scene + ": the list did not open");
                Rect list = menu.Menu.worldBound;
                Rect root = menu.Menu.parent.worldBound;
                Assert.That(menu.Rows.Count, Is.EqualTo(scenes.Length), scene + ": rows");
                float smallestRow = menu.Rows.Min(r => r.worldBound.height);
                int current = menu.Rows.Count(r => r.ClassListContains(UI.Synth.SceneMenu.CurrentRowUssClassName));
                Assert.That(current, Is.EqualTo(1), scene + ": one row is the current scene");
                Assert.That(list.width, Is.EqualTo(root.width).Within(1f), scene + ": the list covers the document's width");
                Assert.That(smallestRow, Is.GreaterThanOrEqualTo(40f), scene + ": rows at least 40 units");
                report.Add(Inv($"{scene}: {generators.Count} generator(s) reporting, Scenes button {button.width:F0} x {button.height:F0}, list {list.width:F0} x {list.height:F0}, rows from {smallestRow:F0} units"));
                Assert.That(menu.Back(), Is.True, scene + ": Back did not close the list");
                Assert.That(menu.IsOpen, Is.False, scene + ": the list stayed open");
                if (step == order.Length - 1) break;
                // Choosing the current scene only closes the list; choosing the next loads it.
                menu.Open();
                Assert.That(menu.Choose(menu.Entries.ToList().FindIndex(e => e.scene == scene)), Is.True, scene + ": choosing the current scene");
                Assert.That(menu.IsOpen, Is.False, scene + ": choosing the current scene leaves the list open");
                Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Is.EqualTo(scene));
                previous.Clear();
                previous.AddRange(generators);
                string next = order[step + 1];
                Assert.That(menu.Choose(menu.Entries.ToList().FindIndex(e => e.scene == next)), Is.True, scene + ": " + next + " could not be loaded (Build Settings: Sonosthesia > Sound > Scenes > Set Build Settings)");
            }
            Debug.Log("P4M16 scene menu: " + string.Join("; ", report));
        }

        /// <summary>
        /// A scene's band at each size of <see cref="PanelLayoutChecks.Sizes"/> (phase 5, M16): the
        /// full band on a desktop, the compact one on a phone, with nothing outside the panel, no
        /// overlap and, on a phone, every target 9 mm; the scene's script bound to the document shown.
        /// </summary>
        static IEnumerator CheckBandAtEverySize(string scene, Func<VisualElement> bandRoot, Func<VisualElement> boundRoot)
        {
            UnityEditor.PlayModeWindow.GetRenderingResolution(out uint oldWidth, out uint oldHeight);
            var chooser = Object.FindAnyObjectByType<UI.Synth.SynthLayoutChooser>();
            Assert.That(chooser, Is.Not.Null, scene + " has no layout chooser");
            var problems = new List<string>();
            var report = new List<string>();
            try
            {
                foreach (var (width, height, dpi) in PanelLayoutChecks.Sizes)
                {
                    UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, scene + " band check");
                    bool phone = dpi > 0f;
                    chooser.layout = phone ? UI.Synth.SynthLayout.Compact : UI.Synth.SynthLayout.Full;
                    chooser.simulatedDpi = dpi;
                    for (int i = 0; i < 10 && (Screen.width != width || Screen.height != height); i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)), "the Game view did not take the size");
                    chooser.Apply();
                    for (int i = 0; i < 10; i++) yield return null;
                    string where = Inv($"{scene} {width} x {height} at {dpi} DPI: ");
                    VisualElement root = bandRoot();
                    Assert.That(root, Is.Not.Null, where + "no document");
                    Assert.That(root.Q(className: "env-band--compact") != null, Is.EqualTo(phone), where + "the layout shown");
                    if (boundRoot != null) Assert.That(boundRoot(), Is.SameAs(root), where + "the scene's script is bound to another document");
                    foreach (string p in PanelLayoutChecks.Problems(root, phone)) problems.Add(where + p);
                    foreach (string p in EnvironmentChecks.TextOverflows(root)) problems.Add(where + p);
                    var menu = Object.FindAnyObjectByType<UI.Synth.SceneMenu>();
                    Assert.That(menu.OpenButton, Is.Not.Null, where + "no Scenes button");
                    Rect button = menu.OpenButton.worldBound;
                    report.Add(Inv($"{width} x {height} at {dpi}: band {root.Q(className: "synth-band__bar")?.worldBound.height ?? root.worldBound.height:F1} high, Scenes {button.width:F0} x {button.height:F1}"));
                }
            }
            finally
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(oldWidth, oldHeight, scene + " band check");
            }
            Debug.Log("P5M16 " + scene + " band: " + string.Join("; ", report));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        /// <summary>The VoiceSwarm band at the five sizes (phase 5, M16). Explicit: it needs a windowed Editor with a Game view.</summary>
        [UnityTest, Explicit, Category("SoundLong")] // Phase 5, M16
        public IEnumerator VoiceSwarmBandAtEverySize()
        {
            Open("VoiceSwarm");
            yield return new EnterPlayMode();
            yield return Check(() => CheckBandAtEverySize("VoiceSwarm", () => Object.FindAnyObjectByType<UI.Synth.SubtractiveSynthPanel>().Root, null));
            yield return new ExitPlayMode();
            Close("VoiceSwarm");
        }

        /// <summary>The ScrapeTable band at the five sizes (phase 5, M16), with the table bound to the band shown. Explicit, as above.</summary>
        [UnityTest, Explicit, Category("SoundLong")] // Phase 5, M16
        public IEnumerator ScrapeTableBandAtEverySize()
        {
            Open("ScrapeTable");
            yield return new EnterPlayMode();
            yield return Check(() => CheckBandAtEverySize("ScrapeTable", () => Object.FindAnyObjectByType<UI.Synth.ResonatorPanel>().Root,
                () => Object.FindAnyObjectByType<ScrapeTable>().BandRoot));
            yield return new ExitPlayMode();
            Close("ScrapeTable");
        }

        /// <summary>
        /// Phase 4, M16: from SynthPlay, each play scene is loaded through the scene menu, its
        /// generators report blocks, the scene left has no generator left, the list opens over the
        /// document with a row per scene, the current one marked, and Back closes it; and the way back.
        /// Since phase 5 (M20) round every play scene; nine since phase 7.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 4, M16; phase 5, M20
        public IEnumerator SceneMenuSwitches()
        {
            Open("SynthPlay");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckSceneMenu);
            yield return new ExitPlayMode();
            Close("SceneMenu");
        }
    }
}
