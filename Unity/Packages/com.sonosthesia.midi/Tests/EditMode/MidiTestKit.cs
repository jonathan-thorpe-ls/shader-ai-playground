using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Midi.Tests
{
    /// <summary>
    /// Allocation and time measurements (plan rule 6, M8). Allocation is read from the profiler
    /// counter <c>GC Allocated In Frame</c>, as <c>ChannelsProbe</c> does in Control Channels
    /// (copied, not referenced: the core package refers to nothing):
    /// <c>GC.GetAllocatedBytesForCurrentThread</c> returns 0 in this Editor.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MidiProbe
    {
        public const string Category = "MidiPerformance";
        public const string Folder = "Temp/MidiPerformance";

        public static long AllocatedBytes(Action action)
        {
            using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
        }

        /// <summary>The smallest of up to <paramref name="attempts"/> runs: the Editor allocates on its own threads now and then.</summary>
        public static long SteadyAllocation(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
                smallest = Math.Min(smallest, AllocatedBytes(window));
            return smallest;
        }

        /// <summary>Microseconds per call: the median of <paramref name="runs"/> runs of <paramref name="calls"/> calls, after a warm-up.</summary>
        public static double MedianMicroseconds(Action operation, int calls, int runs = 7)
        {
            for (int i = 0; i < Math.Min(calls, 1000); i++) operation();
            double[] perRun = new double[runs];
            for (int run = 0; run < runs; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                for (int i = 0; i < calls; i++) operation();
                perRun[run] = watch.Elapsed.TotalMilliseconds * 1000.0 / calls;
            }
            Array.Sort(perRun);
            return perRun[runs / 2];
        }

        public static string Report(string body)
        {
            string test = TestContext.CurrentContext.Test.Name;
            string line = $"[MIDI performance] {test}: {body}; {SystemInfo.processorType.Trim()}, Unity {Application.unityVersion}, " +
                          $"{UnityEditor.Compilation.CompilationPipeline.codeOptimization} code";
            Debug.Log(line);
            TestContext.WriteLine(line);
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, TestContext.CurrentContext.Test.MethodName + ".txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
            }
            catch (IOException)
            {
                // The line is still in the log.
            }
            return line;
        }
    }

    /// <summary>Records what a decoder tells, as text and as values.</summary>
    public sealed class RecordingNoteListener : IMidiNoteListener
    {
        public readonly List<string> Events = new();
        public readonly List<MidiNote> Begins = new();
        public readonly List<MidiNote> Changes = new();
        public readonly List<(MidiNote note, MidiNoteEndReason reason)> Ends = new();
        public readonly List<(int channel, int controller, int value)> Controls = new();

        public void OnNoteBegin(in MidiNote note)
        {
            Begins.Add(note);
            Events.Add($"begin {note.Id} ch{note.Channel + 1} {note.Key}");
        }

        public void OnNoteChange(in MidiNote note, MidiNoteChange changed)
        {
            Changes.Add(note);
            Events.Add($"change {note.Id} {changed}");
        }

        public void OnNoteEnd(in MidiNote note, MidiNoteEndReason reason)
        {
            Ends.Add((note, reason));
            Events.Add($"end {note.Id} {reason}");
        }

        public void OnControl(int channel, int controller, int value, long time) => Controls.Add((channel, controller, value));

        public void Clear()
        {
            Events.Clear();
            Begins.Clear();
            Changes.Clear();
            Ends.Clear();
            Controls.Clear();
        }
    }

    /// <summary>A listener that counts and allocates nothing.</summary>
    public sealed class CountingNoteListener : IMidiNoteListener
    {
        public int Begins, Changes, Ends, Controls;
        public void OnNoteBegin(in MidiNote note) => Begins++;
        public void OnNoteChange(in MidiNote note, MidiNoteChange changed) => Changes++;
        public void OnNoteEnd(in MidiNote note, MidiNoteEndReason reason) => Ends++;
        public void OnControl(int channel, int controller, int value, long time) => Controls++;
    }

    /// <summary>Collects parsed messages.</summary>
    public sealed class ListSink : IMidiMessageSink
    {
        public readonly List<MidiMessage> Messages = new();
        public void Write(in MidiMessage message) => Messages.Add(message);
    }

    /// <summary>
    /// Sequences as recorded: one message per line, "time-in-ms hex bytes", running status
    /// allowed. Lines starting with '#' are comments.
    /// </summary>
    public static class MidiSequences
    {
        public static List<TimedMidiMessage> Parse(string text)
        {
            List<TimedMidiMessage> result = new();
            MidiByteParser parser = new();
            Collector collector = new(result);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                collector.Time = (long)Math.Round(double.Parse(parts[0], CultureInfo.InvariantCulture) * 1000.0);
                byte[] bytes = parts.Skip(1).Select(p => byte.Parse(p, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
                parser.Parse(bytes, collector);
            }
            return result;
        }

        public static ScriptedMidiInput Input(string text)
        {
            ScriptedMidiInput input = new();
            input.AddAll(Parse(text));
            return input;
        }

        private sealed class Collector : IMidiMessageSink
        {
            private readonly List<TimedMidiMessage> _list;
            public long Time;
            public Collector(List<TimedMidiMessage> list) => _list = list;
            public void Write(in MidiMessage message) => _list.Add(new TimedMidiMessage(Time, message));
        }

        /// <summary>
        /// A plain keyboard on channel 1: a chord, the same key twice, bend with the chord held,
        /// polyphonic and channel pressure, the mod wheel and the sustain pedal, running status.
        /// </summary>
        public const string PlainKeyboard = @"
# chord C E G, running status on the second and third notes
0     90 3C 64 40 50 43 46
100   B0 01 20
150   E0 00 50
# the same key twice: two notes
200   90 3C 30
250   A0 3C 60
300   D0 40
350   B0 40 7F
400   80 3C 40
450   80 3C 20
500   90 40 00
550   B0 40 00
600   80 43 00
";

        /// <summary>
        /// An MPE instrument, lower zone of 15: the configuration message, three notes on members
        /// 2, 3 and 4, each with its bend, pressure and slide, and a master bend.
        /// </summary>
        public const string MpeInstrument = @"
0     B0 65 00 64 06 06 0F 65 7F 64 7F
# note 1 on channel 2: expression first, then the note
10    E1 00 40 B1 4A 20 D1 00
11    91 3C 50
# note 2 on channel 3
20    E2 00 40 B2 4A 40 D2 00
21    92 40 60
# note 1 bends up two semitones (48 range: 8192 + 8191*2/48 = 8533 = 0x2155: lsb 55 msb 42)
30    E1 55 42
31    D1 30
32    B1 4A 70
# note 3 on channel 4
40    E4 00 40 B4 4A 10 D4 00
41    94 43 70
# master bend: everything moves (2 range: -1 semitone = 8192 - 4096 = 4096 = 0x1000: lsb 00 msb 20)
50    E0 00 20
# ends
60    81 3C 30
70    82 40 00
80    84 43 7F
";
    }
}
