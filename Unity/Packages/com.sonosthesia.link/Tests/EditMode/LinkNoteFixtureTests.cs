using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Midi;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// The hub's note outputs play as the MIDI section's encoder does (<c>Link/Specs/Channels.md</c>
    /// §8.3): each note fixture of <c>Link/Specs/Fixtures/notes</c> that uses only that encoder's
    /// options is played through <see cref="MidiNoteEncoder"/>, and must give the same messages.
    /// A fixture that uses an option the hub has and the MIDI encoder has not (a least length, a
    /// stream's own channel, channel pressure in plain MIDI, another slide controller) is told
    /// as ignored, with the option.
    /// </summary>
    public sealed class LinkNoteFixtureTests
    {
        private static string Folder => Path.Combine(LinkFixtures.Folder, "notes");

        public static IEnumerable<string> Names() =>
            Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n) : Array.Empty<string>();

        private static double D(object v) => Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture);

        private static double Number(Dictionary<string, object> o, string key, double fallback) =>
            o.TryGetValue(key, out object v) && v != null && !(v is string) && !(v is bool) ? D(v) : fallback;

        private static string Text(Dictionary<string, object> o, string key, string fallback) =>
            o.TryGetValue(key, out object v) && v is string s ? s : fallback;

        private static bool Flag(Dictionary<string, object> o, string key, bool fallback) =>
            o.TryGetValue(key, out object v) && v is bool b ? b : fallback;

        [Test]
        public void TheNoteFixturesAreThere() => Assert.That(Names().Count(), Is.GreaterThanOrEqualTo(3));

        [TestCaseSource(nameof(Names))]
        public void TheMidiEncoderGivesTheBytesOfTheFixture(string name)
        {
            var fixture = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(Path.Combine(Folder, name + ".json")));
            var output = (Dictionary<string, object>)fixture["output"];
            var records = ((List<object>)fixture["in"]).Cast<Dictionary<string, object>>().ToList();
            if (Number(output, "leastLength", 0) > 0) Assert.Ignore("a least length: the MIDI section's encoder has none");
            if (records.Any(r => ((Dictionary<string, object>)r["fields"]).ContainsKey("channel"))) Assert.Ignore("a stream's own channel: the MIDI section's encoder has none");
            if (!Flag(output, "polyPressure", true)) Assert.Ignore("channel pressure in plain MIDI: the MIDI section's encoder has none");
            if (Math.Abs(Number(output, "slideController", 74) - 74) > 0.5) Assert.Ignore("another slide controller: the MIDI section's encoder has none");

            bool mpe = Text(output, "mode", "mpe") != "plain";
            MidiNoteEncoderSettings s = mpe ? MidiNoteEncoderSettings.Mpe : MidiNoteEncoderSettings.Plain;
            s.channel = (int)Number(output, "midiChannel", 1) - 1;
            s.zoneMembers = (int)Number(output, "members", 15);
            s.upperZone = Text(output, "zone", "lower") == "upper";
            s.memberBendRange = (float)Number(output, "bendRange", 48);
            s.plainBendRange = (float)Number(output, "bendRange", 2);
            s.sendConfiguration = true;
            float velocity = (float)Number(output, "velocity", 0.8);
            float release = (float)Number(output, "releaseVelocity", 0.5);

            MidiNoteEncoder encoder = new(s.Sanitised());
            RecordingMidiOutput recording = new();
            Dictionary<long, (int handle, MidiNoteValues values)> notes = new();
            foreach (var r in records)
            {
                long stream = (long)D(r["stream"]);
                long time = (long)D(r["time"]);
                var fields = (Dictionary<string, object>)r["fields"];
                float F(string key, float last) => fields.TryGetValue(key, out object v) ? (float)D(((List<object>)v)[0]) : last;
                switch ((string)r["record"])
                {
                    case "begin":
                    {
                        MidiNoteValues v = new(F("pitch", 60f), F("velocity", velocity), F("bend", 0f), F("pressure", 0f), F("slide", 0f));
                        notes[stream] = (encoder.Begin(v, time, recording), v);
                        break;
                    }
                    case "set":
                    {
                        (int handle, MidiNoteValues last) = notes[stream];
                        MidiNoteValues v = new(F("pitch", last.Pitch), last.Velocity, F("bend", last.Bend), F("pressure", last.Pressure), F("slide", last.Slide));
                        notes[stream] = (handle, v);
                        encoder.Change(handle, v, time, recording);
                        break;
                    }
                    default:
                        encoder.End(notes[stream].handle, F("releaseVelocity", release), time, recording);
                        notes.Remove(stream);
                        break;
                }
            }

            List<string> got = new();
            Span<byte> bytes = stackalloc byte[16];
            for (int i = 0; i < recording.Count; i++)
            {
                int n = MidiBytes.Write(recording[i].Message, bytes);
                got.Add($"{recording[i].Time} {string.Join(" ", bytes.Slice(0, n).ToArray().Select(b => b.ToString("X2")))}");
            }
            List<string> want = ((List<object>)fixture["out"]).Cast<Dictionary<string, object>>().Select(o => $"{(long)D(o["time"])} {o["bytes"]}").ToList();
            Assert.That(got, Is.EqualTo(want));
        }
    }
}
