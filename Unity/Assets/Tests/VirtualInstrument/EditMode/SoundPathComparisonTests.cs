using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// The old path against the new one (Phase 4 plan §5.8, D15): each response of Phase 1's four
    /// patches turned into a sound mapping whose rows name voice destinations, one take of gestures
    /// through both at once, and the events the synth would get, compared one by one.
    /// </summary>
    public sealed class SoundPathComparisonTests
    {
        private const string Gestures = "gestures", Voices = "voices";
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>The rows of a response between names, and the fields the hub row needs for them.</summary>
        private SoundMapping Convert(GestureResponse response, out string extras)
        {
            // A destination changes when any of its rows does; otherwise it is known at the begin, or at the end.
            extras = string.Join(", ", response.Rows.GroupBy(r => r.destination).Select(g =>
                g.Key + (g.Any(r => GestureSchema.ModeOf(r.field) == ChannelFieldMode.Changing) ? "" :
                    g.All(r => GestureSchema.ModeOf(r.field) == ChannelFieldMode.Fixed) ? ":fixed" : ":final")));
            var rows = new List<SoundMappingRow>();
            foreach (GestureResponseRow row in response.Rows)
            {
                string field = GestureSchema.FieldName(row.field, out int component) + (component < 0 ? "" : component == 0 ? ".x" : ".y");
                GestureSchema.RangeOf(row.field, out float min, out float max);
                rows.Add(new SoundMappingRow(field, min, GestureSchema.NeutralOf(row.field), max, row.destination.ToString(), row.low, row.high, row.curve));
            }
            // The velocity is a straight line over the energy: the row's neutral is where the line crosses the voice's.
            Vector2 v = response.VelocityRange;
            const float rest = SoundVoiceSchema.DefaultVelocity;
            rows.Add(new SoundMappingRow("energy", 0f, (rest - v.x) / (v.y - v.x), 1f, "velocity", v.x - rest, v.y - rest));
            SoundMapping mapping = Keep(ScriptableObject.CreateInstance<SoundMapping>());
            mapping.Configure(GestureSchema.Name, SoundVoiceSchema.Name, "", rows.ToArray());
            return mapping;
        }

        /// <summary>Strikes and holds whose every field moves: 24 of them, some overlapping, some shorter than a frame.</summary>
        private static void Play(ControlChannelHub hub, ChannelWriter writer, Action<double> step)
        {
            const double frame = 1.0 / 60.0;
            var random = new System.Random(11);
            float R(float from, float to) => from + (to - from) * (float)random.NextDouble();
            ChannelSchema schema = writer.Channel.Schema;
            var live = new List<(StreamId id, double end)>();
            double now = 0, next = 0.1;
            int begun = 0;
            while (begun < 24 || live.Count > 0)
            {
                hub.ManualTime = now + frame;
                foreach ((StreamId id, double end) in live.ToArray())
                {
                    foreach (string field in new[] { "pressure", "motion", "damping" }) writer.Set(id, schema.GetHandle(field), R(0f, 1f));
                    writer.Set(id, schema.GetHandle("twist"), R(-1f, 1f));
                    writer.Set(id, schema.GetHandle("position"), new Vector2(R(-1f, 1f), R(-1f, 1f)));
                    if (end > now + frame) continue;
                    writer.Set(id, schema.GetHandle("lift"), R(0f, 1f));
                    writer.End(id, live.Count % 5 == 4 ? StreamEndReason.Killed : StreamEndReason.Released, end - (now + frame));
                    live.Remove((id, end));
                }
                while (begun < 24 && next <= now + frame)
                {
                    StreamId id = writer.Begin(next - (now + frame));
                    writer.Set(id, schema.GetHandle("pitch"), R(40f, 80f));
                    foreach (string field in new[] { "energy", "hardness", "brightness", "pressure" }) writer.Set(id, schema.GetHandle(field), R(0f, 1f));
                    live.Add((id, next + R(0.02f, 0.6f)));
                    next += R(0.005f, 0.25f);
                    begun++;
                }
                step(now += frame);
            }
        }

        [Test]
        public void TheSameTakeGivesTheSameEvents([Values] Phase1Patch patch)
        {
            GestureResponse response = Keep(VirtualInstrumentPhase1Patches.MakeResponse(patch));
            SoundMapping mapping = Convert(response, out string extras);
            GameObject root = Keep(new GameObject("comparison"));
            root.SetActive(false);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration(Gestures, GestureSchema.Name, "", 8, 32),
                new ChannelDeclaration(Voices, SoundVoiceSchema.Name, extras, 8, 32));
            WavetableSynthGenerator synth = Keep(new GameObject("synth")).AddComponent<WavetableSynthGenerator>();
            synth.gameObject.SetActive(false);
            Assert.That(synth.ApplyPatch(response.Patch.Clone()), Is.True);

            GestureVoices old = Child<GestureVoices>(root);
            RecordingVoiceTarget before = new(), after = new();
            old.Configure(Gestures, null, response);
            old.TargetOverride = before;
            SoundMap map = Child<SoundMap>(root);
            map.Configure(Gestures, Voices, mapping);
            VoicePlayer player = Child<VoicePlayer>(root);
            player.Configure(Voices, synth);
            player.TargetOverride = after;
            root.SetActive(true);
            old.Refresh();
            player.Refresh();
            Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
            Assert.That(player.Problems, Is.Empty, string.Join("; ", player.Problems));

            hub.TryGetChannel(Gestures, out ControlChannel gestures);
            Play(hub, gestures.CreateWriter(this), hub.StepManual);

            Assert.That(before.Notes.Count, Is.EqualTo(24));
            List<SynthEvent> a = InOrder(before.Events), b = InOrder(after.Events);
            Assert.That(b.Count, Is.EqualTo(a.Count), "as many events");
            for (int i = 0; i < a.Count; i++)
            {
                string at = $"event {i}: {a[i].kind} {a[i].voiceId} {a[i].parameter} at {a[i].time}";
                Assert.That((b[i].kind, b[i].voiceId, b[i].time, b[i].parameter), Is.EqualTo((a[i].kind, a[i].voiceId, a[i].time, a[i].parameter)), at);
                Assert.That(b[i].value0, Is.EqualTo(a[i].value0).Within(2e-5f), at);
                Assert.That(b[i].value1, Is.EqualTo(a[i].value1).Within(2e-5f), at);
            }
            Assert.That(after.Events.Count(e => e.kind == SynthEventKind.VoiceParameter), Is.GreaterThan(500), "it is a comparison of something");
        }

        /// <summary>By time, voice, then on, values and off: the order of values sent at one frame does not matter.</summary>
        private static List<SynthEvent> InOrder(List<SynthEvent> events) => events
            .OrderBy(e => e.time).ThenBy(e => e.voiceId)
            .ThenBy(e => e.kind == SynthEventKind.NoteOn ? 0 : e.kind == SynthEventKind.NoteOff ? 2 : 1).ThenBy(e => e.parameter).ToList();

        private static T Child<T>(GameObject root) where T : Component
        {
            GameObject child = new(typeof(T).Name);
            child.transform.SetParent(root.transform, false);
            return child.AddComponent<T>();
        }

        // ------------------------------------------------------------------ the default mappings and the patches' words

        [Test]
        public void TheDefaultAssetsAreTheCodesAndANeutralGestureChangesNothing([Values(false, true)] bool shared)
        {
            string path = shared ? GestureSoundMappings.ToSharedPath : GestureSoundMappings.ToVoicePath;
            SoundMapping asset = AssetDatabase.LoadAssetAtPath<SoundMapping>(path);
            Assert.That(asset, Is.Not.Null, path);
            SoundMapping code = Keep(shared ? GestureSoundMappings.ToShared() : GestureSoundMappings.ToVoice());
            Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(EditorJsonUtility.ToJson(code)));
            ChannelSchema output = shared ? SoundSharedSchema.Schema : SoundVoiceSchema.Schema;
            foreach (SoundMappingRow row in asset.Rows)
            {
                Assert.That(SoundMapping.TryResolve(row, GestureSchema.Schema, output, out _, out _, out _, out string error), Is.True, error);
                GestureField field = ((GestureField[])Enum.GetValues(typeof(GestureField))).First(f =>
                    GestureSchema.FieldName(f, out int c) + (c < 0 ? "" : c == 0 ? ".x" : ".y") == row.input);
                Assert.That(row.Amount(GestureSchema.NeutralOf(field)), Is.EqualTo(0f), $"{row.input} to {row.output}");
                GestureSchema.RangeOf(field, out float min, out float max);
                Assert.That((row.from, row.to), Is.EqualTo((min, max)), $"{row.input}: its whole range");
            }
        }

        [Test]
        public void ThePatchesHaveTheCommonWords([Values] Phase1Patch patch)
        {
            SynthPatch made = GestureResponse.Parse(VirtualInstrumentPhase1Patches.LoadPatch(patch));
            Assert.That(SoundWords.FindDuplicate(WavetableParameters.Macros, made.MacroName), Is.Null);
            string[] words = SoundWords.All.Where(w => SoundWords.Find(w, WavetableParameters.Macros, made.MacroName) >= 0).ToArray();
            string[] expected = patch switch
            {
                Phase1Patch.BowedGlass => new[] { "brightness", "motion", "air", "body", "ring" },
                Phase1Patch.Breath => new[] { "brightness", "motion", "air", "ring" },
                _ => new[] { "brightness", "grit", "motion", "air", "ring" },
            };
            Assert.That(words, Is.EqualTo(expected));
        }
    }
}
