using System;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Sonosthesia.Midi;
using UnityEngine;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// The spikes S1 and S5 of the plan (§5.1), against the headless hub of <c>Link/target</c>,
    /// started by the test on this machine only (<c>--local-only</c>: no discovery, no firewall
    /// prompt, no MIDI port). Explicit: they need the hub built (<c>cargo build --release -p
    /// link-hub</c> in <c>Link/</c>), and they write their numbers to <c>Temp/LinkPerformance</c>.
    /// </summary>
    [Explicit]
    [Category(LinkProbe.Category)]
    public class LinkHubSpikes
    {
        private const int Pings = 2000;

        /// <summary>The suffix of an executable built by cargo on this system.</summary>
        public static string Executable => Application.platform == RuntimePlatform.WindowsEditor ? ".exe" : "";

        public sealed class HubProcess : IDisposable
        {
            public readonly Process Process;
            public readonly int Port;
            public readonly System.Collections.Generic.List<string> Output = new();

            /// <summary>
            /// Starts the hub on <paramref name="port"/>, on this machine only, unless
            /// <paramref name="network"/>: then it listens on the network and announces itself,
            /// which shows the system's firewall prompt at its first run (the owner's to answer).
            /// </summary>
            public HubProcess(int port, string extra = "", bool network = false, string name = "Spike")
            {
                Port = port;
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Link", "target"));
                string exe = Path.Combine(root, "release", "link-hub" + Executable);
                if (!File.Exists(exe)) exe = Path.Combine(root, "debug", "link-hub" + Executable);
                if (!File.Exists(exe)) Assert.Ignore($"No hub built in {root}: run cargo build --release -p link-hub in Link/.");
                string where = network ? "" : "--local-only --no-discovery ";
                ProcessStartInfo info = new(exe, $"--port {port} {where}--inputs - --outputs - --name \"{name}\" --for 120 --json {extra}")
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                Process = Process.Start(info);
                Process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (Output) Output.Add(e.Data); };
                Process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (Output) Output.Add("! " + e.Data); };
                Process.BeginOutputReadLine();
                Process.BeginErrorReadLine();
                long until = LinkProbe.Now() + 5_000_000;
                while (LinkProbe.Now() < until)
                {
                    lock (Output)
                        if (Output.Exists(l => l.Contains("listening")))
                            return;
                    Thread.Sleep(20);
                }
                Assert.Fail("the hub did not start: " + string.Join("\n", Output));
            }

            /// <summary>Asks for a summary as JSON on standard output and returns its line.</summary>
            public string Summary()
            {
                int before;
                lock (Output) before = Output.Count;
                Process.StandardInput.WriteLine("s");
                long until = LinkProbe.Now() + 3_000_000;
                while (LinkProbe.Now() < until)
                {
                    lock (Output)
                        for (int i = before; i < Output.Count; i++)
                            if (Output[i].StartsWith("{"))
                                return Output[i];
                    Thread.Sleep(20);
                }
                return "";
            }

            public void Dispose()
            {
                try
                {
                    if (!Process.HasExited)
                    {
                        Process.StandardInput.WriteLine("q");
                        if (!Process.WaitForExit(3000)) Process.Kill();
                    }
                }
                catch (Exception)
                {
                    // gone
                }
                Process.Dispose();
            }
        }

        public static int FreePort()
        {
            System.Net.Sockets.TcpListener l = new(System.Net.IPAddress.Loopback, 0);
            l.Start();
            int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        private sealed class PongWaiter : ILinkTransportHandler
        {
            public readonly ManualResetEventSlim Opened = new(), Welcomed = new(), Pong = new();
            public volatile bool Closed;
            public long PongAt;
            public int ReceiveThread;

            public void OnOpen() => Opened.Set();

            public void OnFrame(ReadOnlySpan<byte> frame)
            {
                ReceiveThread = Thread.CurrentThread.ManagedThreadId;
                if (frame[0] == LinkKind.Welcome) Welcomed.Set();
                if (frame[0] == LinkKind.Pong)
                {
                    PongAt = LinkProbe.Now();
                    Pong.Set();
                }
            }

            public void OnClosed(string reason) => Closed = true;
        }

        private static byte[] Hello(string name) =>
            LinkFrames.Encode(new LinkFrame(LinkKind.Hello, new LinkHello { Role = LinkRole.Client, Name = name, Application = "spike" }));

        [Test]
        public void S5_RoundTripOfTheOwnTransport()
        {
            using HubProcess hub = new(FreePort());
            WebSocketTransport t = new(new LinkHubAddress("127.0.0.1", hub.Port));
            PongWaiter w = new();
            t.Open(w);
            Assert.That(w.Opened.Wait(3000), Is.True, "open");
            t.Send(Hello("S5 own"));
            Assert.That(w.Welcomed.Wait(3000), Is.True, "welcome");
            byte[] ping = new byte[16];
            ping[0] = LinkKind.Ping;
            long[] samples = new long[Pings];

            void Round(int i)
            {
                w.Pong.Reset();
                long sent = LinkProbe.Now();
                BitConverter.TryWriteBytes(new Span<byte>(ping, 8, 8), sent);
                t.Send(ping);
                if (!w.Pong.Wait(1000)) throw new TimeoutException("no pong");
                samples[i] = w.PongAt - sent;
            }

            for (int i = 0; i < 200; i++) Round(0);
            int at = 0;
            long bytes = LinkProbe.AllocatedBytes(() =>
            {
                for (; at < Pings; at++) Round(at);
            });
            t.Close();
            string line = LinkProbe.Report($"own WebSocket over Socket (Nagle off), empty ping: {LinkProbe.Describe(samples, Pings)}; " +
                                           $"allocated {bytes} bytes over {Pings} rounds (all threads); receive thread {w.ReceiveThread}, test thread {Thread.CurrentThread.ManagedThreadId}");
            Assert.That(line, Is.Not.Empty);
        }

        [Test]
        public void S1_RoundTripOfClientWebSocket()
        {
            using HubProcess hub = new(FreePort());
            long[] samples = new long[Pings];
            int receiveThread = 0;
            long bytes = 0;
            string problem = null;
            Task run = Task.Run(async () =>
            {
                try
                {
                    using ClientWebSocket ws = new();
                    ws.Options.AddSubProtocol(LinkProtocol.Subprotocol);
                    await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{hub.Port}{LinkProtocol.WebSocketPath}"), CancellationToken.None);
                    await ws.SendAsync(new ArraySegment<byte>(Hello("S1 ClientWebSocket")), WebSocketMessageType.Binary, true, CancellationToken.None);
                    byte[] buffer = new byte[4096];
                    while (true)
                    {
                        WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                        if (r.Count > 0 && buffer[0] == LinkKind.Welcome) break;
                    }
                    byte[] ping = new byte[16];
                    ping[0] = LinkKind.Ping;
                    async Task Round(int i)
                    {
                        long sent = LinkProbe.Now();
                        BitConverter.TryWriteBytes(new Span<byte>(ping, 8, 8), sent);
                        await ws.SendAsync(new ArraySegment<byte>(ping), WebSocketMessageType.Binary, true, CancellationToken.None);
                        while (true)
                        {
                            WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                            if (r.Count > 0 && buffer[0] == LinkKind.Pong) break;
                        }
                        samples[i] = LinkProbe.Now() - sent;
                        receiveThread = Thread.CurrentThread.ManagedThreadId;
                    }
                    for (int i = 0; i < 200; i++) await Round(0);
                    using (Unity.Profiling.ProfilerRecorder recorder = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                    {
                        long start = recorder.CurrentValue;
                        for (int i = 0; i < Pings; i++) await Round(i);
                        bytes = recorder.CurrentValue - start;
                    }
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                }
                catch (Exception e)
                {
                    problem = e.ToString();
                }
            });
            Assert.That(run.Wait(60_000), Is.True, "the run took too long");
            Assert.That(problem, Is.Null);
            LinkProbe.Report($"ClientWebSocket ({System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}), empty ping: {LinkProbe.Describe(samples, Pings)}; " +
                             $"allocated {bytes} bytes over {Pings} rounds (all threads); continuations on thread {receiveThread}");
        }

        [Test]
        public void S5_TestPatternThroughTheClient()
        {
            using HubProcess hub = new(FreePort(), "--test-pattern");
            using LinkClient client = new(new LinkClientSettings { Name = "S5 client" });
            LinkEventsFeed input = client.SubscribeEvents("midi/in/*", 4096);
            client.ConnectTo(new LinkHubAddress("127.0.0.1", hub.Port));
            long until = LinkProbe.Now() + 3_000_000;
            while (!client.IsConnected && LinkProbe.Now() < until)
            {
                client.Update();
                Thread.Sleep(1);
            }
            Assert.That(client.IsConnected, Is.True, client.LastProblem);
            int messages = 0;
            TimedMidiMessage[] array = new TimedMidiMessage[256];
            // Warm up one second, then measure four, reading as a 1 kHz loop would.
            until = LinkProbe.Now() + 1_000_000;
            while (LinkProbe.Now() < until)
            {
                client.Update();
                input.Read(array);
                Thread.Sleep(1);
            }
            client.ArrivalAges.Summarise(true);
            client.ApplicationAges.Summarise(true);
            client.RoundTrips.Summarise(true);
            long bytes = LinkProbe.AllocatedBytes(() =>
            {
                long end = LinkProbe.Now() + 4_000_000;
                while (LinkProbe.Now() < end)
                {
                    client.Update();
                    messages += input.Read(array);
                    Thread.Sleep(1);
                }
            });
            LinkDelaySummary arrival = client.LastArrival;
            LinkDelaySummary application = client.LastApplication;
            LinkDelaySummary roundTrip = client.LastRoundTrip;
            string summary = hub.Summary();
            client.Disconnect();
            LinkProbe.Report($"test pattern through LinkClient for 4 s: {messages} messages, offset {client.Offset} us; " +
                             $"age at arrival {arrival}; at reading (1 ms loop) {application}; round trip {roundTrip}; " +
                             $"allocated {bytes} bytes (all threads, client and Editor); hub summary {summary}");
            Assert.That(messages, Is.GreaterThan(10));
            Assert.That(client.Gaps, Is.EqualTo(0));
        }
    }
}
