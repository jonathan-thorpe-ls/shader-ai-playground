using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Sonosthesia.VirtualInstrument.Demos;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using B = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase4Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// The four scenes of Phase 4 (plan §5.9): that each is what its builder says, and that it does what
    /// it shows while it plays, with a picture of each in <c>Temp/VirtualInstrument</c>.
    /// </summary>
    public sealed class SoundChannelSceneTests
    {
        private static string Folder => StrikeBenchTests.ResultFolder;

        private static string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
        private static float Db(float peak) => 20f * Mathf.Log10(Mathf.Max(peak, 1e-6f));

        private static IEnumerator Capture(string scene)
        {
            Directory.CreateDirectory(Folder);
            string path = $"{Folder}/{scene}.png";
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(path));
            for (int f = 0; f < 30 && !File.Exists(path); f++) yield return null;
        }

        private static void Open(string name)
        {
            string path = B.ScenePath(name);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }

        private static T One<T>() where T : Component => Object.FindAnyObjectByType<T>();

        private static List<string> Problems()
        {
            var problems = new List<string>();
            foreach (VoicePlayer p in Object.FindObjectsByType<VoicePlayer>(FindObjectsInactive.Exclude)) if (p.enabled) problems.AddRange(p.Problems);
            foreach (SharedPlayer p in Object.FindObjectsByType<SharedPlayer>(FindObjectsInactive.Exclude)) problems.AddRange(p.Problems);
            foreach (SoundMap m in Object.FindObjectsByType<SoundMap>(FindObjectsInactive.Exclude)) problems.AddRange(m.Problems);
            foreach (ChannelSource s in Object.FindObjectsByType<ChannelSource>(FindObjectsInactive.Exclude)) problems.AddRange(s.Problems);
            return problems;
        }

        // ------------------------------------------------------------------ as built

        [Test]
        public void TheTakeIsWhatTheBuilderWrites() =>
            Assert.That(File.ReadAllText(B.TakePath), Is.EqualTo(B.MakeTake().ToJson()));

        [Test]
        public void EachSceneUsesTheMappingsThePackagesShip([ValueSource(typeof(B), nameof(B.SceneNames))] string name)
        {
            Open(name);
            string[] expected = name switch
            {
                B.OneMappingScene => new[] { "Gesture To Voice" },
                B.TugOfWarScene => new string[0],
                B.VoiceAndRoomScene => new[] { "Gesture To Voice", "Gesture To Shared" },
                _ => new[] { "Gesture To Voice", "Note To Voice" },
            };
            Assert.That(Object.FindObjectsByType<SoundMap>(FindObjectsInactive.Include).Select(m => m.Mapping.name), Is.EquivalentTo(expected));
            Assert.That(Object.FindObjectsByType<VoicePlayer>(FindObjectsInactive.Include).Length, Is.EqualTo(name == B.OneMappingScene ? 4 : 1));
            Assert.That(Object.FindObjectsByType<GestureVoices>(FindObjectsInactive.Include), Is.Empty, "the old path is not in them");
        }

        // ------------------------------------------------------------------ as played

        [UnityTest]
        public IEnumerator OneMappingPlaysFourInstrumentsInTurn()
        {
            Open(B.OneMappingScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            InstrumentRound round = One<InstrumentRound>();
            TakePlayer take = One<TakePlayer>();
            int streams = take.Take.streams.Count, lanes = round.LaneCount;
            float start = Time.realtimeSinceStartup, limit = (float)(lanes * take.Period) + 3f;
            bool captured = false;
            var problems = new List<string>();
            while (Time.realtimeSinceStartup - start < limit && !(take.Pass == lanes - 1 && take.PassTime > take.Take.duration + 0.25))
            {
                if (!captured && take.Pass == 2 && take.PassTime > 9.0)
                {
                    captured = true;
                    problems = Problems();
                    yield return Capture(B.OneMappingScene);
                }
                yield return null;
            }
            var notes = Enumerable.Range(0, lanes).Select(round.NotesOf).ToList();
            var peaks = Enumerable.Range(0, lanes).Select(l => Db(round.PeakOf(l))).ToList();
            var lost = Enumerable.Range(0, lanes).Select(l => round.LaneAt(l).player.VoicesNotPlayed).ToList();
            bool bright = Enumerable.Range(0, 3).All(l => round.Has(l, SoundWords.Brightness)), chime = round.Has(3, SoundWords.Brightness);
            yield return new ExitPlayMode();
            string report = string.Join("\n", Enumerable.Range(0, lanes).Select(l => $"{B.Instruments[l].patch}: {notes[l]} notes, {lost[l]} not played, loudest {F(peaks[l])} dB"));
            File.WriteAllText($"{Folder}/{B.OneMappingScene}.txt", report);
            TestContext.WriteLine(report);
            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(notes, Is.All.EqualTo(streams), "each instrument plays the whole take");
            Assert.That(lost, Is.All.Zero);
            Assert.That(peaks, Is.All.GreaterThan(-40f), "each is heard");
            Assert.That(peaks.Max() - peaks.Min(), Is.LessThan(12f), "and none drowns the others");
            Assert.That(bright, Is.True);
            Assert.That(chime, Is.False, "a strike on the resonator has no brightness of its own");
        }

        [UnityTest]
        public IEnumerator OppositePadsCancelAndLettingGoReturnsToRest()
        {
            Open(B.TugOfWarScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            TugOfWar tug = One<TugOfWar>();
            PadPlayer player = One<PadPlayer>();
            VoicePlayer voices = One<VoicePlayer>();
            var log = new List<(double t, TugOfWar.Reading bright, TugOfWar.Reading motion)>();
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            double last = -1;
            while (Time.realtimeSinceStartup - start < B.TugLoop + 3f && player.LoopTime >= last)
            {
                last = player.LoopTime;
                log.Add((last, tug.Read(0), tug.Read(1)));
                if (!captured && last > 7.8)
                {
                    captured = true;
                    yield return Capture(B.TugOfWarScene);
                }
                yield return null;
            }
            float restBright = tug.PatchRest(0), restMotion = tug.PatchRest(1);
            var problems = Problems();
            long begun = voices.VoicesBegun, forgotten = voices.VoicesForgotten;
            yield return new ExitPlayMode();

            TugOfWar.Reading At(double t, int word) => log.Where(l => l.t >= t).Select(l => word == 0 ? l.bright : l.motion).First();
            StringBuilder report = new();
            foreach (double t in new[] { 2.5, 5.0, 8.0, 11.0, 13.5, 16.0, 19.0, 22.0, 24.5, 26.8, 28.5, 31.0, 33.5 })
                report.AppendLine($"{F(t)} s  brightness: rest {F(At(t, 0).Rest)} sum {F(At(t, 0).Sum)} sounds {F(At(t, 0).Sounding)}   motion: rest {F(At(t, 1).Rest)} sum {F(At(t, 1).Sum)} sounds {F(At(t, 1).Sounding)}");
            File.WriteAllText($"{Folder}/{B.TugOfWarScene}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());
            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(begun, Is.EqualTo(3), "the chord is held through all of it");
            Assert.That(forgotten, Is.Zero);
            for (int w = 0; w < 2; w++)
            {
                float rest = w == 0 ? restBright : restMotion;
                double from = w == 0 ? 3 : 14;
                Assert.That(At(from - 0.5, w).Sounding, Is.EqualTo(rest), "at rest before");
                Assert.That(At(from + 2, w).Sum, Is.EqualTo(0.7f).Within(1e-3f), "one pulls up");
                Assert.That(At(from + 5, w).Sum, Is.EqualTo(0f).Within(1e-3f), "two cancel");
                Assert.That(At(from + 8, w).Sum, Is.EqualTo(-0.7f).Within(1e-3f), "the other is left");
                Assert.That(At(from + 10.5, w).Sum, Is.EqualTo(0f), "nobody pulls");
                Assert.That(At(from + 10.5, w).Sounding, Is.EqualTo(rest), "and it rests where the patch says, to the bit");
            }
            TugOfWar.Reading held = At(26.8, 0), turned = At(28.5, 0);
            Assert.That(turned.Rest, Is.EqualTo(restBright - 0.7f).Within(1e-3f), "the knob moved");
            Assert.That(turned.Sum, Is.EqualTo(held.Sum).Within(1e-3f), "the pull did not");
            Assert.That(turned.Sounding, Is.EqualTo(turned.Rest + turned.Sum).Within(1e-3f));
            Assert.That(At(33.5, 0).Sounding, Is.EqualTo(restBright));
        }

        [UnityTest]
        public IEnumerator APressShapesItsNoteAndOpensTheRoom()
        {
            Open(B.VoiceAndRoomScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            PadPlayer player = One<PadPlayer>();
            SoundBus bus = One<SoundBus>();
            ControlChannelHub hub = One<ControlChannelHub>();
            VoicePlayer voices = One<VoicePlayer>();
            int mix = EffectChainParameters.Of(0, EffectChainParameters.Mix);
            float rest = bus.GetRest(mix);
            var log = new List<(double t, float mix, float[] brightness)>();
            long cursor = 0;
            float busPeak = 0f, start = Time.realtimeSinceStartup;
            bool captured = false;
            double last = -1;
            while (Time.realtimeSinceStartup - start < B.RoomLoop + 3f && player.LoopTime >= last)
            {
                last = player.LoopTime;
                float[] bright = Array.Empty<float>();
                if (hub.TryGetChannel(B.Voices, out ControlChannel channel))
                {
                    int field = channel.Schema.GetHandle(SoundWords.Brightness).Offset;
                    bright = Enumerable.Range(0, channel.Capacity).Where(s => channel.View(s).IsLive).Select(s => channel.Values(s)[field]).OrderBy(b => b).ToArray();
                }
                log.Add((last, bus.GetSoundingValue(mix), bright));
                if (bus.ReadPeaks(ref cursor, out float l, out float r, out _)) busPeak = Mathf.Max(busPeak, Mathf.Max(l, r));
                if (!captured && last > 11.5)
                {
                    captured = true;
                    yield return Capture(B.VoiceAndRoomScene);
                }
                yield return null;
            }
            var problems = Problems();
            long begun = voices.VoicesBegun, lost = voices.VoicesNotPlayed;
            yield return new ExitPlayMode();
            (double t, float mix, float[] brightness) At(double t) => log.First(l => l.t >= t);
            string report = string.Join("\n", new[] { 0.5, 2.5, 3.9, 6.0, 8.0, 11.5, 14.0, 17.0, 19.5 }.Select(t =>
                $"{F(t)} s  room {F(At(t).mix)}  notes' brightness [{string.Join(", ", At(t).brightness.Select(b => F(b)))}]")) + $"\nbus peak {F(Db(busPeak))} dB";
            File.WriteAllText($"{Folder}/{B.VoiceAndRoomScene}.txt", report);
            TestContext.WriteLine(report);
            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(begun, Is.EqualTo(B.RoomSteps.Length));
            Assert.That(lost, Is.Zero);
            Assert.That(At(0.5).mix, Is.EqualTo(rest));
            Assert.That(At(6.0).mix, Is.GreaterThan(At(2.5).mix + 0.1f), "a full press opens the room more than a light one");
            Assert.That(At(17.0).mix, Is.GreaterThan(At(6.0).mix + 0.1f), "and four more than one");
            Assert.That(At(8.0).mix, Is.EqualTo(rest), "let go, it is back at rest, to the bit");
            Assert.That(At(19.5).mix, Is.EqualTo(rest));
            float[] two = At(11.5).brightness;
            Assert.That(two.Length, Is.EqualTo(2));
            Assert.That(two[1] - two[0], Is.GreaterThan(1f), "two notes at once, one dark and one bright");
            Assert.That(Db(busPeak), Is.GreaterThan(-50f), "the room is heard");
        }

        [UnityTest]
        public IEnumerator KeysAndStrikesPlayOneSynth()
        {
            Open(B.KeysAndStrikesScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            ControlChannelHub hub = One<ControlChannelHub>();
            VoicePlayer voices = One<VoicePlayer>();
            WavetableSynthGenerator synth = One<WavetableSynthGenerator>();
            hub.TryGetChannel(B.Voices, out ControlChannel channel);
            Gatherer gatherer = new();
            channel.AddListener(gatherer);
            float start = Time.realtimeSinceStartup, peak = 0f;
            long cursor = 0;
            bool captured = false;
            while (Time.realtimeSinceStartup - start < 2f * B.KeysLoop)
            {
                if (synth.ReadPeaks(ref cursor, out float l, out float r, out _)) peak = Mathf.Max(peak, Mathf.Max(l, r));
                if (!captured && Time.realtimeSinceStartup - start > 5.2f)
                {
                    captured = true;
                    yield return Capture(B.KeysAndStrikesScene);
                }
                yield return null;
            }
            channel.RemoveListener(gatherer);
            var problems = Problems();
            long begun = voices.VoicesBegun, lost = voices.VoicesNotPlayed;
            yield return new ExitPlayMode();
            int strikes = gatherer.Pitches.Count(p => p == B.StrikePitch), keys = gatherer.Pitches.Count - strikes;
            string report = $"{keys} keys and {strikes} strikes, {begun} voices, {lost} not played, bends to {F(gatherer.Bend)}, levels to {F(gatherer.Level)}, motion to {F(gatherer.Motion)}, loudest {F(Db(peak))} dB";
            File.WriteAllText($"{Folder}/{B.KeysAndStrikesScene}.txt", report);
            TestContext.WriteLine(report);
            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(keys, Is.GreaterThanOrEqualTo(11), "six notes a loop");
            Assert.That(strikes, Is.GreaterThanOrEqualTo(10));
            Assert.That(lost, Is.Zero);
            Assert.That(gatherer.Bend, Is.EqualTo(2f).Within(0.05f), "a key bends by what it says");
            Assert.That(gatherer.Motion, Is.GreaterThan(0.5f), "a slide moves its note");
            Assert.That(Db(peak), Is.InRange(-30f, 0f));
        }

        private sealed class Gatherer : IChannelListener
        {
            public readonly List<float> Pitches = new();
            public float Bend, Level, Motion;

            void IChannelListener.OnBegin(ControlChannel channel, int strand) => Pitches.Add(Of(channel, strand, SoundVoiceSchema.Fields.Pitch));

            void IChannelListener.OnStepped(ControlChannel channel)
            {
                for (int s = 0; s < channel.Capacity; s++)
                {
                    if (!channel.View(s).IsLive) continue;
                    Bend = Mathf.Max(Bend, Mathf.Abs(Of(channel, s, SoundVoiceSchema.Fields.Bend)));
                    Level = Mathf.Max(Level, Of(channel, s, SoundVoiceSchema.Fields.Level));
                    Motion = Mathf.Max(Motion, Of(channel, s, SoundWords.Motion));
                }
            }

            private static float Of(ControlChannel channel, int strand, string field) => channel.Values(strand)[channel.Schema.GetHandle(field).Offset];

            void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
            void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            void IChannelListener.OnFree(ControlChannel channel, int strand) { }
        }
    }
}
