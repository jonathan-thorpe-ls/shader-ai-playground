using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// The cost of the path from gestures to a synthesizer through sound channels (Phase 4 plan M13:
    /// measured and reported, with no budget); <see cref="GestureCostTests"/> measures the gesture map
    /// before it. The hub steps on a manual clock with live gestures whose fields change every frame; each
    /// stage adds one part, so the differences are the parts' own. Voices go to a target that only
    /// counts and the pulls to a host with no audio: what the engine costs is not in it.
    /// Explicit: it is a measurement.
    /// </summary>
    [Explicit, Category("InstrumentPerformance")]
    public sealed class SoundChannelCostTests : GestureFixture
    {
        private const string Voices = "voices", Shared = "shared";
        private const string Patch = "Packages/com.sonosthesia.sound/Factory/Patches/Wavetable/HollowLead.json";
        private const int Frames = 600, Repeats = 5;
        private static readonly int[] StreamCounts = { 1, 8, 32, 64 };

        private enum Stage { Channels, VoiceMap, VoicePlayer, SharedMap, SharedPlayer }

        [Test]
        public void TheCostOfEachPartPerStreamAndPerFrame()
        {
            int stages = Enum.GetValues(typeof(Stage)).Length;
            StringBuilder report = new();
            report.AppendLine($"Sound channels: µs per frame (best of {Repeats} runs of {Frames} frames), Editor, Edit Mode; in brackets per stream");
            report.AppendLine("streams  channels        voice map     voice player       shared map    shared player");
            foreach (int streams in StreamCounts)
            {
                double[] us = new double[stages];
                for (int s = 0; s < stages; s++) us[s] = Best(streams, (Stage)s);
                report.Append(string.Format(CultureInfo.InvariantCulture, "{0,7} {1,9:0.0}", streams, us[0]));
                for (int s = 1; s < stages; s++)
                    report.Append(string.Format(CultureInfo.InvariantCulture, "  {0,7:0.0} ({1:0.00})", us[s] - us[s - 1], (us[s] - us[s - 1]) / streams));
                report.AppendLine();
                Assert.That(us[stages - 1], Is.GreaterThan(0));
            }
            InstrumentReport.Write("Sound Channels Cost", report.ToString());
        }

        [Test]
        public void TheWholePathAllocatesNothingWhileItPlays()
        {
            Action<int> frame = Build(32, Stage.SharedPlayer);
            int at = 0;
            for (; at < 300; at++) frame(at);
            long bytes = AllocationProbe.SteadyAllocation(() =>
            {
                for (int f = 0; f < 100; f++) frame(at++);
            });
            InstrumentReport.Write("Sound Channels Allocation", $"32 gestures, two maps and two players, 100 frames: {bytes} bytes");
            Assert.That(bytes, Is.Zero);
        }

        private double Best(int streams, Stage stage)
        {
            double best = double.MaxValue;
            for (int r = 0; r < Repeats; r++)
            {
                TearDownGesture();
                TearDownFixture();
                SetUpFixture();
                SetUpGesture();
                Action<int> frame = Build(streams, stage);
                for (int f = 0; f < 60; f++) frame(f);
                Stopwatch watch = Stopwatch.StartNew();
                for (int f = 0; f < Frames; f++) frame(f);
                watch.Stop();
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds * 1000.0 / Frames);
            }
            return best;
        }

        /// <summary>The scene up to a stage with its gestures begun, and what one frame of it does.</summary>
        private Action<int> Build(int streams, Stage stage)
        {
            SoundVoiceSchema.EnsureRegistered();
            SoundSharedSchema.EnsureRegistered();
            int capacity = Math.Max(16, streams * 2);
            MakeHub(Row(Gestures, "", capacity, capacity, schema: GestureSchema.Name),
                Row(Voices, "", capacity, capacity, schema: SoundVoiceSchema.Name),
                Row(Shared, "", capacity, capacity, schema: SoundSharedSchema.Name));
            GameObject silent = Made("Synth");
            silent.SetActive(false);
            WavetableSynthGenerator synth = silent.AddComponent<WavetableSynthGenerator>();
            synth.tables = GestureToVoiceTests.Tables();
            Assert.That(synth.ApplyPatch(SynthPatch.FromJson(File.ReadAllText(Patch))), Is.True);

            if (stage >= Stage.VoiceMap) AddMap("Voice Map", Voices, GestureSoundMappings.ToVoicePath);
            if (stage >= Stage.VoicePlayer)
            {
                VoicePlayer player = Add<VoicePlayer>("Voice Player");
                player.Configure(Voices, synth);
                player.TargetOverride = new CountingTarget();
                Enable(player);
                player.Refresh();
                Assert.That(player.Problems, Is.Empty);
            }
            if (stage >= Stage.SharedMap) AddMap("Shared Map", Shared, GestureSoundMappings.ToSharedPath);
            if (stage >= Stage.SharedPlayer)
            {
                SharedPlayer player = Add<SharedPlayer>("Shared Player");
                player.Configure(Shared, synth);
                Enable(player);
                player.Refresh();
                Assert.That(player.Problems, Is.Empty);
            }

            ChannelWriter writer = Writer(Gestures);
            Hub.ManualTime = Now + Frame;
            ChannelSchema schema = Channel(Gestures).Schema;
            ChannelFieldHandle pressure = schema.GetHandle("pressure"), motion = schema.GetHandle("motion"), brightness = schema.GetHandle("brightness"), twist = schema.GetHandle("twist");
            Assert.That(pressure.IsValid && motion.IsValid && brightness.IsValid && twist.IsValid, Is.True);
            StreamId[] ids = new StreamId[streams];
            for (int i = 0; i < streams; i++) ids[i] = writer.Begin();
            return f =>
            {
                for (int i = 0; i < streams; i++)
                {
                    float x = f * 0.05f + i;
                    writer.Set(ids[i], pressure, 0.5f + 0.5f * MathF.Sin(x));
                    writer.Set(ids[i], motion, 0.5f + 0.5f * MathF.Sin(x * 1.3f));
                    writer.Set(ids[i], brightness, 0.5f + 0.5f * MathF.Sin(x * 0.7f));
                    writer.Set(ids[i], twist, MathF.Sin(x * 0.4f));
                }
                StepQuiet(Now += Frame);
                Hub.ManualTime = Now + Frame;
            };
        }

        private void AddMap(string name, string output, string path)
        {
            SoundMap map = Add<SoundMap>(name);
            map.Configure(Gestures, output, AssetDatabase.LoadAssetAtPath<SoundMapping>(path));
            Enable(map);
        }

        private sealed class CountingTarget : IVoiceTarget
        {
            private int _next;
            public int Streamed;
            public bool IsReady => true;
            public void BeginStep(double previousStepTime, double stepTime) { }
            public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape) => ++_next;
            public void Stream(int voice, int destination, float value) => Streamed++;
            public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release) { }
            public bool TryTakeLost(out int voice) { voice = -1; return false; }
        }
    }
}
