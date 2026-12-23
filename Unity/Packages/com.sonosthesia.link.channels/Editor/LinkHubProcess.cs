using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Sonosthesia.Link.Graph.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The hub started from Unity (plan of Phase 5, D20): the built programs of <c>Link/target/release</c>,
    /// run directly, for a program started by the Editor has none of the terminal's <c>PATH</c> (spike
    /// S4). Nothing is built here: when a program is missing or older than its sources, it says what
    /// to run. Only what was started here is stopped here. After a reload of the scripts the program
    /// is still known, by its id; its earlier output is not.
    /// </summary>
    public static class LinkHubProcess
    {
        private const string IdKey = "Sonosthesia.Link.Hub.Id", StartKey = "Sonosthesia.Link.Hub.Start", AddressKey = "Sonosthesia.Link.Hub.Address", WhatKey = "Sonosthesia.Link.Hub.What";
        private const int KeptLines = 200;
        private static readonly Regex s_listening = new(@"listening on (?<address>\S+:\d+) as", RegexOptions.CultureInvariant);

        private static Process s_process;
        private static readonly ConcurrentQueue<string> s_arrived = new();
        private static readonly List<string> s_lines = new();

        /// <summary>The repository's folder <c>Link</c>, beside the Unity project's.</summary>
        public static string LinkFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Link"));
        public static string SessionsFolder => Path.Combine(LinkFolder, "Sessions");
        public static string GraphsFolder => LinkMappingGraphs.GraphsFolder;

        public static string Program(string name) =>
            Path.Combine(LinkFolder, "target", "release", name + (Application.platform == RuntimePlatform.WindowsEditor ? ".exe" : ""));

        public const string WithWindow = "link-hub-app", Headless = "link-hub", GraphTool = "link-graph";

        /// <summary>What was started, for the window; empty when nothing was.</summary>
        public static string What => Running != null ? SessionState.GetString(WhatKey, "") : "";

        /// <summary>The address the hub started here says it listens on, <c>host:port</c>; empty until it does.</summary>
        public static string Address => Running != null ? SessionState.GetString(AddressKey, "") : "";

        /// <summary>The output of what was started here, the last lines.</summary>
        public static IReadOnlyList<string> Lines
        {
            get
            {
                while (s_arrived.TryDequeue(out string line))
                {
                    s_lines.Add(line);
                    if (s_listening.Match(line) is { Success: true } m)
                        // A hub that listens on every address answers on this machine's own.
                        SessionState.SetString(AddressKey, m.Groups["address"].Value.Replace("0.0.0.0", "127.0.0.1").Replace("[::]", "127.0.0.1"));
                }
                if (s_lines.Count > KeptLines) s_lines.RemoveRange(0, s_lines.Count - KeptLines);
                return s_lines;
            }
        }

        /// <summary>The program started here, while it runs; null otherwise.</summary>
        public static Process Running
        {
            get
            {
                if (s_process == null && SessionState.GetInt(IdKey, 0) is int id and > 0)
                {
                    try
                    {
                        Process p = Process.GetProcessById(id);
                        // The same id may be another program's by now: its start says.
                        if (p.StartTime.Ticks.ToString() == SessionState.GetString(StartKey, "")) s_process = p;
                    }
                    catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        // It has ended.
                    }
                    if (s_process == null) Forget();
                }
                if (s_process != null && HasExited(s_process))
                {
                    s_arrived.Enqueue("(the hub has ended)");
                    s_process.Dispose();
                    s_process = null;
                    Forget();
                }
                return s_process;
            }
        }

        private static bool HasExited(Process p)
        {
            try
            {
                return p.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        private static void Forget()
        {
            SessionState.EraseInt(IdKey);
            SessionState.EraseString(StartKey);
            SessionState.EraseString(AddressKey);
            SessionState.EraseString(WhatKey);
        }

        /// <summary>What to run in a terminal before a program can be started, or null when it is there and no older than its sources.</summary>
        public static string WhatToBuild(string program, out bool missing)
        {
            string file = Program(program);
            missing = !File.Exists(file);
            if (missing) return $"{program} is not built. In a terminal, in the repository: Link/hub.sh build";
            return IsStale(file) ? $"{program} is older than its sources. In a terminal, in the repository: Link/hub.sh build" : null;
        }

        // As Link/hub.sh decides: any source of the hub newer than the program.
        private static readonly string[] s_notSources = { "target", "node_modules", "dist", "captures", "gen", "tests" };

        private static bool IsStale(string file)
        {
            DateTime built = File.GetLastWriteTimeUtc(file);
            string hub = Path.Combine(LinkFolder, "Hub");
            return Directory.Exists(hub) && Newer(new DirectoryInfo(hub)) || File.Exists(Path.Combine(LinkFolder, "Cargo.lock")) && File.GetLastWriteTimeUtc(Path.Combine(LinkFolder, "Cargo.lock")) > built;

            bool Newer(DirectoryInfo d) =>
                d.EnumerateFiles().Any(f => f.LastWriteTimeUtc > built && f.Name != ".DS_Store") ||
                d.EnumerateDirectories().Any(s => Array.IndexOf(s_notSources, s.Name) < 0 && Newer(s));
        }

        /// <summary>The hub sessions of the repository, by name.</summary>
        public static List<string> Sessions() => !Directory.Exists(SessionsFolder)
            ? new List<string>()
            : Directory.GetFiles(SessionsFolder, "*" + LinkSessionFile.Extension).Select(f => Path.GetFileName(f)[..^LinkSessionFile.Extension.Length]).OrderBy(n => n, StringComparer.Ordinal).ToList();

        public static string SessionPath(string name) => Path.Combine(SessionsFolder, name + LinkSessionFile.Extension);

        /// <summary>The options of a start: a session by its name or path, <c>null</c> for the hub's last one, empty for none.</summary>
        public static List<string> Arguments(string session, bool localOnly, params string[] more)
        {
            List<string> args = new();
            if (localOnly) args.Add("--local-only");
            if (session == "") args.Add("--no-session");
            else if (session != null) args.AddRange(new[] { "--hub-session", session });
            args.AddRange(more);
            return args;
        }

        /// <summary>Starts a hub; false, with the reason, when one started here runs already or the program is not built.</summary>
        public static bool Start(string program, IReadOnlyList<string> arguments, out string problem)
        {
            if (Running != null)
            {
                problem = $"{What} is running already: stop it first.";
                return false;
            }
            problem = WhatToBuild(program, out bool missing);
            if (missing) return false;
            string older = problem;
            problem = null;
            ProcessStartInfo info = new(Program(program))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                WorkingDirectory = LinkFolder
            };
            foreach (string a in arguments) info.ArgumentList.Add(a);
            while (s_arrived.TryDequeue(out _)) { }
            s_lines.Clear();
            s_lines.Add($"{program} {string.Join(" ", arguments.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))}");
            if (older != null) s_lines.Add("(" + older + ")");
            Process p = new() { StartInfo = info };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) s_arrived.Enqueue(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) s_arrived.Enqueue(e.Data); };
            try
            {
                p.Start();
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
            {
                problem = e.Message;
                p.Dispose();
                return false;
            }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            s_process = p;
            SessionState.SetInt(IdKey, p.Id);
            SessionState.SetString(StartKey, p.StartTime.Ticks.ToString());
            SessionState.SetString(AddressKey, "");
            SessionState.SetString(WhatKey, program == WithWindow ? "The hub with its window" : "The headless hub");
            return true;
        }

        /// <summary>Stops what <see cref="Start"/> started: the headless hub is asked to, the one with a window is ended (it keeps its session at each change).</summary>
        public static void Stop(int milliseconds = 2000)
        {
            Process p = Running;
            if (p == null) return;
            bool asked = false;
            if (SessionState.GetString(WhatKey, "").Contains("headless"))
                try
                {
                    p.StandardInput.WriteLine("q");
                    p.StandardInput.Flush();
                    asked = p.WaitForExit(milliseconds);
                }
                catch (Exception e) when (e is InvalidOperationException or IOException)
                {
                    // Found again by its id after a reload: its input is gone.
                }
            if (!asked && !HasExited(p))
            {
                p.Kill();
                p.WaitForExit(milliseconds);
            }
            _ = Running;
        }

        /// <summary>Runs a tool to its end and gives its output and exit code; for <c>link-graph check</c>, which takes some milliseconds.</summary>
        public static int Run(string program, IReadOnlyList<string> arguments, out string output)
        {
            if (WhatToBuild(program, out bool missing) is { } build && missing)
            {
                output = build;
                return -1;
            }
            ProcessStartInfo info = new(Program(program)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = LinkFolder };
            foreach (string a in arguments) info.ArgumentList.Add(a);
            using Process p = Process.Start(info);
            System.Threading.Tasks.Task<string> error = p.StandardError.ReadToEndAsync();
            output = p.StandardOutput.ReadToEnd() + error.Result;
            p.WaitForExit();
            return p.ExitCode;
        }
    }
}
