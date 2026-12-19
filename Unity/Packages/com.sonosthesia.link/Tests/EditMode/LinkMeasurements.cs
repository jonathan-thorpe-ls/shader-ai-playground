using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Midi;
using Unity.Profiling;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// Records, each frame, how old each message of an input was when the frame read it, the
    /// frame's length, and the bytes the frame allocated on every thread. Made once; records into
    /// arrays made at set-up.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class LinkFrameRecorder : MonoBehaviour
    {
        public MidiInputComponent Input;
        public long[] Ages = new long[65536];
        public int AgeCount;
        public long Messages;
        public float[] Frames = new float[16384];
        public long[] Allocated = new long[16384];
        public int FrameCount;
        public bool Recording;
        private ProfilerRecorder _allocation;

        private void OnEnable() => _allocation = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
        private void OnDisable() => _allocation.Dispose();

        private void Update()
        {
            long now = Input != null ? Input.Clock.Now : 0;
            ReadOnlySpan<TimedMidiMessage> messages = Input != null ? Input.Messages : default;
            if (!Recording) return;
            foreach (TimedMidiMessage m in messages)
            {
                Messages++;
                if (AgeCount < Ages.Length) Ages[AgeCount++] = now - m.Time;
            }
            if (FrameCount < Frames.Length)
            {
                Frames[FrameCount] = Time.unscaledDeltaTime * 1000f;
                Allocated[FrameCount] = _allocation.LastValue;
                FrameCount++;
            }
        }
    }

    /// <summary>
    /// The measurements of plan M14 (rule 8): the delays in Play Mode, allocation in Play Mode
    /// against the real hub and mock, and the rate of messages before the first is lost. Explicit:
    /// they start the release hub (and mock) built in <c>Link/</c>, on this machine only.
    /// </summary>
    [Explicit]
    [Category(LinkProbe.Category)]
    public class LinkMeasurements
    {
        private static string Ms(long microseconds) => (microseconds / 1000.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Per-second summaries made into one line: samples in all, the median of the seconds' medians, the highest p99, the worst.</summary>
        private static string Seconds(List<LinkDelaySummary> seconds)
        {
            List<long> medians = new();
            long p99 = 0, worst = 0;
            int count = 0;
            foreach (LinkDelaySummary s in seconds)
            {
                if (s.Count == 0) continue;
                medians.Add(s.Median);
                p99 = Math.Max(p99, s.P99);
                worst = Math.Max(worst, s.Worst);
                count += s.Count;
            }
            if (count == 0) return "no sample";
            medians.Sort();
            return $"median of the seconds' medians {Ms(medians[medians.Count / 2])} ms, highest p99 {Ms(p99)} ms, worst {Ms(worst)} ms over {count} in {medians.Count} s";
        }

        private static IEnumerator WaitRealtime(float seconds, Func<bool> until = null)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end && (until == null || !until())) yield return null;
        }

        private static GameObject Connection(int port, out LinkConnection connection)
        {
            GameObject root = new("Link");
            root.SetActive(false);
            connection = root.AddComponent<LinkConnection>();
            connection.Hub = LinkConnection.HubChoice.Address;
            connection.Address = $"127.0.0.1:{port}";
            return root;
        }

        private static T Child<T>(GameObject root, string name) where T : Component
        {
            GameObject o = new(name);
            o.transform.SetParent(root.transform, false);
            return o.AddComponent<T>();
        }

        private static string HubDelay(string summary)
        {
            Match m = Regex.Match(summary, "\"hub_delay\":\\{[^}]*\\}");
            return m.Success ? m.Value : "(no summary)";
        }

        /// <summary>
        /// The delays of Design §7 in Play Mode in the Editor, frames at 60 a second, against the
        /// release hub's test pattern: the client's round trip and age at arrival (each second's
        /// summary), the age of each message when the frame read it (every message), and the
        /// hub delay (the hub's summary).
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator M14_DelaysInPlayMode()
        {
            const float Duration = 30f;
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port, "--test-pattern");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            int vSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            GameObject root = Connection(port, out LinkConnection connection);
            LinkMidiInput input = Child<LinkMidiInput>(root, "MIDI In");
            input.Feed = "midi/in/*";
            LinkFrameRecorder recorder = input.gameObject.AddComponent<LinkFrameRecorder>();
            recorder.Input = input;
            root.SetActive(true);
            yield return WaitRealtime(5f, () => connection.Client.IsConnected && input.IsAvailable);
            LinkClient client = connection.Client;
            Assert.That(client.IsConnected, Is.True, client.LastProblem);
            yield return WaitRealtime(2f);

            List<LinkDelaySummary> roundTrips = new(), arrivals = new(), reads = new();
            recorder.Recording = true;
            int second = -1;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < Duration)
            {
                int now = (int)(Time.realtimeSinceStartup - start);
                if (now != second)
                {
                    second = now;
                    roundTrips.Add(client.LastRoundTrip);
                    arrivals.Add(client.LastArrival);
                    reads.Add(client.LastApplication);
                }
                yield return null;
            }
            recorder.Recording = false;
            string summary = hub.Summary();
            long gaps = client.Gaps;
            Object.Destroy(root);
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = vSync;
            yield return new ExitPlayMode();

            long[] frames = new long[recorder.FrameCount];
            for (int i = 0; i < frames.Length; i++) frames[i] = (long)(recorder.Frames[i] * 1000f);
            LinkProbe.Report($"Play Mode in the Editor, frames at 60 a second, {Duration:0} s against the release hub's test pattern on this machine (127.0.0.1): " +
                             $"{recorder.Messages} messages, gaps {gaps}; " +
                             $"age when the frame read it: {LinkProbe.Describe(recorder.Ages, recorder.AgeCount)}; " +
                             $"round trip: {Seconds(roundTrips)}; age at arrival: {Seconds(arrivals)}; age when read by the input: {Seconds(reads)}; " +
                             $"frame length: {LinkProbe.Describe(frames, frames.Length)}; hub {HubDelay(summary)}");
            Assert.That(recorder.Messages, Is.GreaterThan(100));
            Assert.That(gaps, Is.Zero);
        }

        /// <summary>
        /// Allocation in Play Mode (rule 9): the frames' allocation on every thread, first with
        /// the Link objects inactive, then with them connected to the release hub's test pattern
        /// and the mock (events, time and state flowing, the clock evaluated every frame). The
        /// Editor allocates on its own threads now and then, so both phases are counted.
        /// <para>
        /// With the environment variable <c>LINK_LIVE_HUB</c> set to the address of a hub on this
        /// machine (127.0.0.1:47400; its port is what counts) that Live is connected to (Phase 2 M15), it starts neither the hub nor the mock
        /// and measures Live's session instead: Live playing, with a track sending its notes to the
        /// hub's port.
        /// </para>
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator M14_AllocationInPlayMode()
        {
            const float Duration = 20f;
            string live = Environment.GetEnvironmentVariable("LINK_LIVE_HUB");
            bool withLive = !string.IsNullOrEmpty(live);
            int port = withLive ? int.Parse(live.Substring(live.LastIndexOf(':') + 1), System.Globalization.CultureInfo.InvariantCulture) : LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = withLive ? null : new(port, "--test-pattern");
            using LinkHubEndToEndTests.MockProcess mock = withLive ? null : new(port);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            int vSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            // Phase 1: no Link object.
            GameObject idle = new("Idle");
            LinkFrameRecorder baseline = idle.AddComponent<LinkFrameRecorder>();
            yield return WaitRealtime(1f);
            baseline.Recording = true;
            yield return WaitRealtime(Duration);
            baseline.Recording = false;
            Object.Destroy(idle);

            // Phase 2: events and time.
            GameObject root = Connection(port, out LinkConnection connection);
            LinkMidiInput input = Child<LinkMidiInput>(root, "MIDI In");
            input.Feed = "midi/in/*";
            LinkClock clock = Child<LinkClock>(root, "Clock");
            clock.Feed = "live/time";
            LinkFrameRecorder eventsAndTime = input.gameObject.AddComponent<LinkFrameRecorder>();
            eventsAndTime.Input = input;
            int beats = 0;
            clock.BeatStarted += _ => beats++;
            root.SetActive(true);
            yield return WaitRealtime(5f, () => connection.Client.IsConnected && clock.HasTime);
            LinkClient client = connection.Client;
            Assert.That(clock.HasTime, Is.True, client.LastProblem);
            yield return WaitRealtime(2f);
            eventsAndTime.Recording = true;
            yield return WaitRealtime(Duration);
            eventsAndTime.Recording = false;

            // Phase 3: and the state, with the mock's ramps changing it.
            LinkStateMirror mirror = Child<LinkStateMirror>(root, "State");
            mirror.Feed = "live/state";
            mirror.Paths = new[] { "**" };
            int changes = 0;
            yield return WaitRealtime(5f, () => mirror.IsCurrent);
            Assert.That(mirror.IsCurrent, Is.True);
            mirror.State.ValueChanged += _ => changes++;
            LinkFrameRecorder withState = mirror.gameObject.AddComponent<LinkFrameRecorder>();
            yield return WaitRealtime(2f);
            int nodes = mirror.State.NodeCount;
            changes = 0;
            withState.Recording = true;
            yield return WaitRealtime(Duration);
            withState.Recording = false;
            long gaps = client.Gaps;
            Object.Destroy(root);
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = vSync;
            yield return new ExitPlayMode();

            static string Count(LinkFrameRecorder r)
            {
                long[] bytes = new long[r.FrameCount];
                long total = 0;
                for (int i = 0; i < r.FrameCount; i++)
                {
                    bytes[i] = r.Allocated[i];
                    total += bytes[i];
                }
                Array.Sort(bytes);
                return bytes.Length == 0
                    ? "no frame"
                    : FormattableString.Invariant($"{bytes.Length} frames, per frame least {bytes[0]} B, median {bytes[bytes.Length / 2]} B, most {bytes[^1]} B, {total / (double)bytes.Length:0} B on average, {total} B in all");
            }

            LinkProbe.Report($"Play Mode in the Editor, frames at 60 a second, {Duration:0} s a phase, every thread counted (GC Allocated In Frame); " +
                             $"without Link: {Count(baseline)}; " +
                             (withLive ? $"connected to a hub with Live ({Environment.GetEnvironmentVariable("LINK_LIVE_NOTE")}) " : "connected to the release hub (test pattern) and mock ") +
                             $"with an input on midi/in/* and a clock on live/time: {Count(eventsAndTime)}, {eventsAndTime.Messages} messages read; " +
                             $"and a mirror of live/state ({nodes} nodes, {changes} values changed): {Count(withState)}; {beats} beats in all, gaps {gaps}");
            Assert.That(eventsAndTime.Messages, Is.GreaterThan(50));
            Assert.That(beats, Is.GreaterThan(20));
            Assert.That(gaps, Is.Zero);
        }

        /// <summary>
        /// A command's delay: a set of a parameter's value sent to the release mock through the
        /// release hub, from the call to the result, then to the value coming back as state, one
        /// command at a time, the client read in a tight loop (no frame).
        /// </summary>
        [Test]
        public void M14_TheCommandDelay()
        {
            const int Commands = 200;
            const string Path = "tracks/1/devices/0/parameters/1/value";
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port);
            using LinkHubEndToEndTests.MockProcess mock = new(port, "--no-script");
            using LinkClient client = new(new LinkClientSettings { Name = "M14 commands" });
            LinkStateFeed state = client.SubscribeState("live/state", "tracks/1/devices/**");
            client.ConnectTo(new LinkHubAddress("127.0.0.1", port));

            bool Spin(Func<bool> done, double seconds)
            {
                long until = LinkProbe.Now() + (long)(seconds * 1e6);
                while (LinkProbe.Now() < until)
                {
                    client.Update();
                    if (done()) return true;
                    Thread.Yield();
                }
                return false;
            }

            Assert.That(Spin(() => state.IsCurrent && state.Find(Path) != null, 5), Is.True, client.LastProblem);
            long[] results = new long[Commands], effects = new long[Commands];
            int refused = 0;
            for (int i = 0; i < Commands; i++)
            {
                double value = (i % 2 == 0) ? 0.25 + i * 0.001 : 0.75 - i * 0.001;
                LinkCommandResult result = null;
                long sent = LinkProbe.Now(), resultAt = 0;
                Assert.That(state.Set(Path, LinkValue.Of(value), r =>
                {
                    result = r;
                    resultAt = LinkProbe.Now();
                }), Is.True);
                long effectAt = 0;
                Assert.That(Spin(() =>
                {
                    if (effectAt == 0 && Math.Abs(state.Find(Path).Value.AsDouble - value) < 1e-9) effectAt = LinkProbe.Now();
                    return result != null && effectAt != 0;
                }, 2), Is.True, $"command {i}: {result?.Status} {result?.Text}");
                if (result.Status != LinkCommandStatus.Done) refused++;
                results[i] = resultAt - sent;
                effects[i] = effectAt - sent;
            }
            LinkProbe.Report($"{Commands} sets of {Path}, one at a time, release hub and release mock on this machine (127.0.0.1), the client read in a tight loop: " +
                             $"call to result {LinkProbe.Describe(results, Commands)}; call to the value back as state {LinkProbe.Describe(effects, Commands)}; " +
                             $"the client's last second {client.LastCommand}; refused {refused}");
            Assert.That(refused, Is.Zero);
        }

        /// <summary>
        /// The limits: the hub's load port sends messages at a rate, one a frame, and a client
        /// reads them as a frame would, every 16.7 ms. For each rate, what arrived, what the hub
        /// dropped for the client (gaps), and what the client's ring dropped (overflow), with the
        /// default ring of 1024 and with one of 16,384.
        /// </summary>
        [Test]
        public void M14_TheRateBeforeTheFirstDrop()
        {
            int[] rates = { 1000, 2000, 5000, 10000, 20000, 50000, 100000 };
            int[] rings = { 1024, 16384 };
            StringBuilder table = new();
            int firstLoss = 0;
            TimedMidiMessage[] buffer = new TimedMidiMessage[65536];
            foreach (int ring in rings)
            {
                foreach (int rate in rates)
                {
                    int port = LinkHubSpikes.FreePort();
                    using LinkHubSpikes.HubProcess hub = new(port, $"--load {rate}");
                    using LinkClient client = new(new LinkClientSettings { Name = "M14 load" });
                    LinkEventsFeed input = client.SubscribeEvents("midi/in/Link Load", ring);
                    client.ConnectTo(new LinkHubAddress("127.0.0.1", port));
                    long until = LinkProbe.Now() + 3_000_000;
                    while (!client.IsConnected && LinkProbe.Now() < until)
                    {
                        client.Update();
                        Thread.Sleep(2);
                    }
                    Assert.That(client.IsConnected, Is.True, client.LastProblem);
                    // A second to settle, then three seconds counted, read every 16.7 ms.
                    long read = 0, received0 = 0, overflow0 = 0, gaps0 = 0;
                    long start = LinkProbe.Now(), counting = start + 1_000_000, end = counting + 3_000_000, next = start;
                    bool counted = false;
                    while (LinkProbe.Now() < end)
                    {
                        long now = LinkProbe.Now();
                        if (now < next)
                        {
                            Thread.Sleep(1);
                            continue;
                        }
                        next += 16_667;
                        client.Update();
                        int n = input.Read(buffer);
                        if (!counted && now >= counting)
                        {
                            counted = true;
                            received0 = input.Received;
                            overflow0 = input.Overflowed;
                            gaps0 = client.Gaps;
                        }
                        else if (counted) read += n;
                    }
                    long received = input.Received - received0, overflow = input.Overflowed - overflow0, gaps = client.Gaps - gaps0;
                    bool lost = overflow > 0 || gaps > 0 || received < rate * 3 * 9 / 10;
                    if (lost && firstLoss == 0 && ring == rings[0]) firstLoss = rate;
                    long dropped = 0;
                    foreach (Match m in Regex.Matches(hub.Summary(), "\"dropped\":(\\d+)"))
                        dropped = Math.Max(dropped, long.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
                    table.Append(FormattableString.Invariant(
                        $"\n  ring {ring}, {rate}/s: {received} received of about {rate * 3}, {read} read, ring overflow {overflow}, gaps {gaps}, hub dropped {dropped} (since its start)"));
                }
            }
            LinkProbe.Report($"the hub's load port (one message a frame) to a client read every 16.7 ms, release hub on this machine, 3 s a rate: " +
                             $"first loss with the default ring at {(firstLoss == 0 ? "none up to 100000/s" : firstLoss + "/s")}{table}");
            Assert.That(firstLoss == 0 || firstLoss > 10000, Is.True, "a MIDI port's rate (about 11,000 a second at most) is carried without loss");
        }
    }
}
