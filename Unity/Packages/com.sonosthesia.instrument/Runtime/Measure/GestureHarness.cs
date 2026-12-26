using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// The measuring harness: a take played through a gesture mapping and a sound mapping, offline
    /// and with no person. A hidden hub on a manual clock declares the take's contact channel, the
    /// gesture channel and the voice channel, with the fields the sound mapping adds; a
    /// <see cref="TakePlayer"/> writes the take, a <see cref="GestureMap"/> makes the gestures, a
    /// <see cref="SoundMap"/> the voices, and a <see cref="VoicePlayer"/> plays them into a
    /// <see cref="RecordingVoiceTarget"/>, frame by frame at 60 Hz as Unity would run them. The
    /// events are then rendered with the patch and each note measured. The same take through two
    /// mappings gives a comparison. A take of the <c>gesture</c> schema is played straight into the
    /// gesture channel, with no gesture map: to measure a sound mapping one field at a time.
    /// Allocates: a tool for tests and measurements.
    /// </summary>
    public static class GestureHarness
    {
        public const double Frame = 1.0 / 60.0;
        public const string Contacts = "contacts";
        public const string Gestures = "gestures";
        public const string Voices = "voices";

        public sealed class Result
        {
            public RecordingVoiceTarget Target;
            public List<RecordingVoiceTarget.Note> Notes => Target.Notes;
            public List<GestureNoteMeasure> Measures = new();
            public float[] Left, Right;
            public long Frames;
            public long GesturesBegun, VoicesBegun, VoicesNotPlayed, VoicesCut;
            public readonly List<string> Problems = new();
            /// <summary>The gestures as the map wrote them at their begin, in order: the eleven values of <see cref="GestureField"/>.</summary>
            public readonly List<float[]> Gestures = new();
        }

        public sealed class Settings
        {
            public float DefaultPitch = GestureSchema.DefaultPitch;
            /// <summary>Seconds played after the take's last event, for the releases to ring.</summary>
            public double After = 1.5;
            public int MaximumStrands = 16;
            public bool Render = true;
            public StreamMode Mode = StreamMode.Ramp;
            public uint Seed = 1;
        }

        /// <summary>Plays <paramref name="take"/> through <paramref name="mapping"/> and <paramref name="sound"/>, and renders it with a patch of the wavetable instrument.</summary>
        public static Result Run(ChannelTake take, GestureMapping mapping, SoundMapping sound, SynthPatch patch, WavetableSet tables, Settings settings = null)
        {
            if (take == null) throw new ArgumentNullException(nameof(take));
            if (patch == null || !patch.IsWavetable) throw new ArgumentException("A patch of the wavetable instrument is needed.", nameof(patch));
            settings ??= new Settings();
            GestureSchema.EnsureRegistered();
            SoundVoiceSchema.EnsureRegistered();
            bool direct = take.schema == GestureSchema.Name;
            Result result = new() { Target = new RecordingVoiceTarget { Mode = settings.Mode } };
            GameObject root = new("Gesture Harness") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            try
            {
                ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
                ChannelDeclaration gestureRow = new(Gestures, GestureSchema.Name, "", 8, settings.MaximumStrands);
                ChannelDeclaration voiceRow = new(Voices, SoundVoiceSchema.Name, SoundMapping.AddedFields(sound), 8, settings.MaximumStrands);
                if (direct) hub.Configure(ChannelClockMode.Manual, false, gestureRow, voiceRow);
                else hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration(Contacts, take.schema, "", 8, settings.MaximumStrands), gestureRow, voiceRow);
                TakePlayer player = Child<TakePlayer>(root, "take");
                GestureMap map = null;
                if (!direct)
                {
                    map = Child<GestureMap>(root, "map");
                    map.Configure(Contacts, Gestures, mapping, settings.DefaultPitch);
                }
                SoundMap soundMap = Child<SoundMap>(root, "sound map");
                soundMap.Configure(Gestures, Voices, sound);
                // The instrument is there for the names of its fields; it never plays.
                WavetableSynthGenerator synth = Child<WavetableSynthGenerator>(root, "synth");
                synth.gameObject.SetActive(false);
                synth.tables = tables;
                synth.ApplyPatch(patch.Clone());
                VoicePlayer voices = Child<VoicePlayer>(root, "voices");
                voices.Configure(Voices, synth, settings.Mode);
                voices.TargetOverride = result.Target;
                root.SetActive(true);
                player.Play(take, direct ? Gestures : Contacts);
                voices.Refresh();

                ControlChannel gestures = hub.TryGetChannel(Gestures, out ControlChannel g) ? g : null;
                take.Bounds(out _, out double last);
                double end = Math.Max(last, take.duration) + settings.After;
                double time = 0;
                hub.ManualTime = time;
                hub.StepManual(time);
                for (int frame = 1; time < end; frame++)
                {
                    time = frame * Frame;
                    hub.ManualTime = time;
                    player.Tick();
                    hub.StepManual(time);
                    if (gestures == null) continue;
                    foreach (StrandEvent begun in gestures.Begun)
                        result.Gestures.Add(gestures.Values(begun.Strand).Slice(0, GestureSchema.FieldCount).ToArray());
                }
                voices.EndAll();
                result.GesturesBegun = map != null ? map.GesturesBegun : player.StreamsBegun;
                result.VoicesBegun = voices.VoicesBegun;
                result.VoicesNotPlayed = voices.VoicesNotPlayed;
                result.VoicesCut = voices.VoicesCut;
                if (player.Problem != null) result.Problems.Add(player.Problem);
                if (map != null)
                    foreach (string p in map.Problems) result.Problems.Add(p);
                foreach (string p in soundMap.Problems) result.Problems.Add(p);
                foreach (string p in voices.Problems) result.Problems.Add(p);

                result.Frames = (long)Math.Ceiling(end * result.Target.SampleRate) + result.Target.LeadFrames;
                if (settings.Render && tables != null)
                {
                    (result.Left, result.Right) = GestureRender.Render(patch, tables, result.Target.Events, (int)result.Frames, GestureRender.SampleRate, settings.Seed);
                    result.Measures = GestureRender.Measure(result.Left, result.Right, result.Target.Phrase(result.Frames));
                }
                return result;
            }
            finally
            {
                if (Application.isPlaying) Object.Destroy(root);
                else Object.DestroyImmediate(root);
            }
        }

        private static T Child<T>(GameObject root, string name) where T : Component
        {
            GameObject child = new(name) { hideFlags = HideFlags.HideAndDontSave };
            child.transform.SetParent(root.transform, false);
            return child.AddComponent<T>();
        }
    }
}
