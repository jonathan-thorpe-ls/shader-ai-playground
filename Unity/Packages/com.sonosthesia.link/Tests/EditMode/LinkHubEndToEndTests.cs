using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Midi;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// The client against the real hub, started as a process (plan M7): reconnection to a hub
    /// that stops and starts again, and discovery. Explicit: they need the hub built
    /// (<c>cargo build --release -p link-hub</c> in <c>Link/</c>) and are ignored without it.
    /// </summary>
    [Explicit]
    [Category(LinkProbe.Category)]
    public class LinkHubEndToEndTests
    {
        private static bool Until(LinkClient client, System.Func<bool> done, double seconds, LinkEventsFeed input = null, TimedMidiMessage[] buffer = null)
        {
            long until = LinkProbe.Now() + (long)(seconds * 1e6);
            while (LinkProbe.Now() < until)
            {
                client.Update();
                if (input != null) input.Read(buffer);
                if (done()) return true;
                Thread.Sleep(2);
            }
            return false;
        }

        [Test]
        public void M7_TheClientComesBackWhenTheHubStopsAndStartsAgain()
        {
            int port = LinkHubSpikes.FreePort();
            using LinkClient client = new(new LinkClientSettings { Name = "M7 reconnect" });
            LinkEventsFeed input = client.SubscribeEvents("midi/in/*", 4096);
            TimedMidiMessage[] buffer = new TimedMidiMessage[256];
            int read = 0;
            bool Reading()
            {
                read += input.Read(buffer);
                return read > 0;
            }

            LinkHubSpikes.HubProcess hub = new(port, "--test-pattern");
            client.ConnectTo(new LinkHubAddress("127.0.0.1", port));
            Assert.That(Until(client, () => client.IsConnected, 3), Is.True, client.LastProblem);
            Assert.That(Until(client, Reading, 3), Is.True, "events before the stop");
            long interruptions = input.Interruptions;

            hub.Dispose(); // "q": the hub says goodbye and stops
            long stopped = LinkProbe.Now();
            Assert.That(Until(client, () => !client.IsConnected, 3), Is.True, "the client saw the hub go");
            Assert.That(client.State, Is.EqualTo(LinkConnectionState.Waiting));
            string problem = client.LastProblem;
            Assert.That(input.Interruptions, Is.GreaterThan(interruptions), "the feed was interrupted");

            // Down for a second, then the same hub again on the same port.
            Until(client, () => false, 1);
            using LinkHubSpikes.HubProcess again = new(port, "--test-pattern");
            long restarted = LinkProbe.Now();
            Assert.That(Until(client, () => client.IsConnected, 10), Is.True, client.LastProblem);
            long back = LinkProbe.Now();
            read = 0;
            Assert.That(Until(client, Reading, 3), Is.True, "events after the restart, with no new subscription");
            Assert.That(client.Connections, Is.EqualTo(2));
            LinkProbe.Report($"hub stopped, restarted 1 s later on the same port: the client saw '{problem}', was back " +
                             $"{(back - restarted) / 1000.0:0} ms after the new hub listened ({(back - stopped) / 1000.0:0} ms after the stop), " +
                             $"{client.Connections} connections, {read} messages read after, gaps {client.Gaps}");
        }

        /// <summary>
        /// Musical time from MIDI clock, end to end (plan M10): the hub's test pattern sends
        /// clock, the hub's follower makes a time feed of it, and the client reads the beat. The
        /// pattern's notes are sent on its eighth notes, on the same thread at the same time as
        /// their clock, so the beat the client gives at each note's time says how far the client's
        /// musical time is from the clock's.
        /// </summary>
        [Test]
        public void M10_TheClientFollowsTheHubsMidiClock()
        {
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port, "--test-pattern --clock-port \"Link Test Pattern\"");
            using LinkClient client = new(new LinkClientSettings { Name = "M10 clock" });
            LinkTimeFeed time = client.SubscribeTime("time/midi-clock/*");
            LinkEventsFeed notes = client.SubscribeEvents("midi/in/*", 4096);
            TimedMidiMessage[] buffer = new TimedMidiMessage[256];
            client.ConnectTo(new LinkHubAddress("127.0.0.1", port));
            Assert.That(Until(client, () => client.IsConnected, 3), Is.True, client.LastProblem);

            // Two seconds for the follower to settle (its window is two beats), then eight.
            Until(client, () => false, 2, notes, buffer);
            long[] errors = new long[64];
            int count = 0;
            double tempo = 0, worstBeat = 0;
            long until = LinkProbe.Now() + 8_000_000;
            while (LinkProbe.Now() < until)
            {
                client.Update();
                int n = notes.Read(buffer);
                for (int i = 0; i < n; i++)
                {
                    TimedMidiMessage m = buffer[i];
                    if (m.Message.Kind != MidiMessageKind.NoteOn || count == errors.Length) continue;
                    Assert.That(time.TryGetSegment(m.Time, out LinkSegment s), Is.True, "time at a note");
                    Assert.That(s.Playing, Is.True);
                    double beat = s.BeatAt(m.Time);
                    double off = beat - Math.Round(beat * 2.0) / 2.0;
                    worstBeat = Math.Max(worstBeat, Math.Abs(off));
                    errors[count++] = (long)Math.Round(Math.Abs(off) * 60_000_000.0 / s.Tempo);
                    tempo = s.Tempo;
                }
                Thread.Sleep(2);
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(28), "eight seconds of eighth notes at 120");
            Assert.That(tempo, Is.EqualTo(120.0).Within(1.0));
            Assert.That(worstBeat, Is.LessThan(0.02), "each note on its eighth note, within a fiftieth of a beat");
            Assert.That(client.Gaps, Is.EqualTo(0));
            LinkProbe.Report(FormattableString.Invariant($"M10 MIDI clock from the test pattern (120, 24 a beat) through the hub's follower: tempo {tempo:0.00}; ") +
                             $"distance of each note from its eighth note on the client's beat, {LinkProbe.Describe(errors, count)}");
        }

        /// <summary>The mock of Live as a process, connected to a hub on this machine.</summary>
        public sealed class MockProcess : IDisposable
        {
            private readonly System.Diagnostics.Process _process;
            public readonly List<string> Output = new();

            public MockProcess(int hubPort, string extra = "")
            {
                string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath, "..", "..", "Link", "target"));
                string exe = System.IO.Path.Combine(root, "release", "link-mock" + LinkHubSpikes.Executable);
                if (!System.IO.File.Exists(exe)) Assert.Ignore($"No mock built in {root}: run cargo build --release -p link-mock in Link/.");
                System.Diagnostics.ProcessStartInfo info = new(exe, $"--hub 127.0.0.1:{hubPort} --for 120 {extra}")
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                _process = System.Diagnostics.Process.Start(info);
                _process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (Output) Output.Add(e.Data); };
                _process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (Output) Output.Add("! " + e.Data); };
                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();
                long until = LinkProbe.Now() + 5_000_000;
                while (LinkProbe.Now() < until)
                {
                    lock (Output)
                        if (Output.Exists(l => l.Contains("connected to")))
                            return;
                    Thread.Sleep(20);
                }
                Assert.Fail("the mock did not connect: " + string.Join("\n", Output));
            }

            public void Dispose()
            {
                try
                {
                    if (!_process.HasExited)
                    {
                        _process.StandardInput.WriteLine("q");
                        if (!_process.WaitForExit(3000)) _process.Kill();
                    }
                }
                catch (Exception)
                {
                    // gone
                }
                _process.Dispose();
            }
        }

        /// <summary>
        /// The mock's session through the real hub (plan M11 and M12): the client's mirror of its
        /// part, the mock's musical time with what it announces, and commands whose effect comes
        /// back as changes, or a refusal with the mock's reason.
        /// </summary>
        [Test]
        public void M11_M12_TheMirrorAndTheClockFollowTheMockAndItsCommandsTakeEffect()
        {
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port);
            using MockProcess mock = new(port);
            using LinkClient client = new(new LinkClientSettings { Name = "M11 mirror" });
            LinkStateFeed state = client.SubscribeState("live/state", "song/**", "tracks/*/name", "tracks/*/clips/**");
            LinkTimeFeed time = client.SubscribeTime("live/time");
            client.ConnectTo(new LinkHubAddress("127.0.0.1", port));
            Assert.That(Until(client, () => state.IsCurrent && time.TryGetSegment(client.HubClock.Now, out _), 3), Is.True, client.LastProblem);

            // The part, and only the part.
            Assert.That(state.Find("tracks/1/name")?.Value.AsText, Is.EqualTo("Bass"));
            Assert.That(state.Find("tracks/1/clips/0/playing")?.Value.AsBool, Is.True, "the script launched it at bar 1");
            Assert.That(state.Find("tracks/1/devices"), Is.Null, "outside the part");
            Assert.That(state.Find("tracks/1/clips/0")?.Actions, Does.Contain("launch"));

            // Musical time, with the tempo change of bar 9 already announced.
            Assert.That(time.TryGetSegment(client.HubClock.Now, out LinkSegment now), Is.True);
            Assert.That(now.Playing, Is.True);
            LinkSegment[] segments = new LinkSegment[16];
            int n = time.CopySegments(segments);
            Assert.That(Array.Exists(segments, s => s.Tempo == 96.0), Is.True, $"bar 9 announced in {n} segments");

            // A launch: its result, then its effect from the next bar (at most 2 s at 120).
            LinkCommandResult launched = null;
            long sent = LinkProbe.Now();
            long resultAt = 0, triggeredAt = 0, playingAt = 0;
            Assert.That(state.Call("tracks/2/clips/2", "launch", r => { launched = r; resultAt = LinkProbe.Now(); }), Is.True);
            Assert.That(Until(client, () =>
            {
                if (triggeredAt == 0 && state.Find("tracks/2/clips/2/triggered").Value.AsBool) triggeredAt = LinkProbe.Now();
                if (playingAt == 0 && state.Find("tracks/2/clips/2/playing").Value.AsBool) playingAt = LinkProbe.Now();
                return launched != null && playingAt != 0;
            }, 3), Is.True, "the launch took no effect");
            Assert.That(launched.Status, Is.EqualTo(LinkCommandStatus.Done), launched.Text);
            Assert.That(triggeredAt, Is.Not.Zero, "triggered before it played");
            Assert.That(state.Find("tracks/2/clips/0/playing").Value.AsBool, Is.False, "the track's other clip ended");

            // A tempo set: the time and the node move together.
            LinkCommandResult tempo = null;
            state.Set("song/tempo", LinkValue.Of(135.0), r => tempo = r);
            Assert.That(Until(client, () => tempo != null && state.Find("song/tempo").Value.AsDouble == 135.0
                                             && time.TryGetSegment(client.HubClock.Now, out LinkSegment s) && s.Tempo == 135.0, 3), Is.True);
            Assert.That(tempo.Status, Is.EqualTo(LinkCommandStatus.Done));

            // Refused by the mock, with its reason.
            LinkCommandResult wrong = null;
            state.Set("tracks/2/name", LinkValue.Of("Organ"), r => wrong = r);
            Assert.That(Until(client, () => wrong != null, 3), Is.True);
            Assert.That((wrong.Status, wrong.Reason), Is.EqualTo((LinkCommandStatus.Refused, LinkCommandReason.ReadOnly)));

            Assert.That(client.Gaps, Is.EqualTo(0));
            LinkProbe.Report(FormattableString.Invariant(
                $"M11/M12 against the release hub and mock: {state.NodeCount} nodes in the part, {n} segments announced; a launch's result came {(resultAt - sent) / 1000.0:0.0} ms after it was sent, ") +
                FormattableString.Invariant($"its triggered state {(triggeredAt - sent) / 1000.0:0.0} ms after, and it played {(playingAt - sent) / 1000.0:0} ms after (the next bar)"));
        }

        /// <summary>
        /// The browser finds the real hub by DNS-SD and the client connects to it by name. The hub
        /// listens on the network for this: at its first run, the system asks whether it may (the
        /// owner's answer, plan rule 11). The query and its answer stay on this machine.
        /// </summary>
        [Test]
        public void M7_TheBrowserFindsTheRealHub()
        {
            int port = LinkHubSpikes.FreePort();
            string name = $"M7 Discovery {port}";
            using LinkHubSpikes.HubProcess hub = new(port, network: true, name: name);
            using DnsSdBrowser browser = new();
            browser.Start();
            List<LinkHubInfo> hubs = new();
            long started = LinkProbe.Now();
            LinkHubInfo found = default;
            bool seen = false;
            while (!seen && LinkProbe.Now() < started + 10_000_000)
            {
                hubs.Clear();
                browser.CopyHubs(hubs);
                foreach (LinkHubInfo h in hubs)
                    if (h.Name == name)
                    {
                        found = h;
                        seen = true;
                    }
                Thread.Sleep(20);
            }
            long foundAfter = LinkProbe.Now() - started;
            Assert.That(seen, Is.True, $"not found; seen: {string.Join(", ", hubs)}; browser: {browser.LastProblem}");
            Assert.That(found.Address.Port, Is.EqualTo(port));

            using LinkClient client = new(new LinkClientSettings { Name = "M7 discovery" });
            client.ConnectToHub(name, browser);
            Assert.That(Until(client, () => client.IsConnected, 5), Is.True, client.LastProblem);
            Assert.That(client.HubName, Is.EqualTo(name));
            LinkProbe.Report($"DnsSdBrowser found '{name}' at {found.Address} after {foundAfter / 1000.0:0} ms; connected by name");
        }
    }
}
