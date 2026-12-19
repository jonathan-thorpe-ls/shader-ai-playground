using System;
using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// The measuring harness (plan M5): a take played through a mapping and a response, offline
    /// and with no person. A hidden hub on a manual clock declares the take's contact channel and
    /// the gesture channel; a <see cref="TakePlayer"/> writes the take, a <see cref="GestureMap"/>
    /// makes the gestures, a <see cref="GestureVoices"/> plays them into a
    /// <see cref="RecordingVoiceTarget"/>, frame by frame at 60 Hz as Unity would run them. The
    /// events are then rendered with the response's patch and each note measured. The same take
    /// through two mappings or two responses gives the comparison the plan asks for (D13). A take
    /// of the <c>gesture</c> schema is played straight into the gesture channel, with no map: to
    /// measure a response one gesture field at a time.
    /// Allocates: a tool for tests and measurements.
    /// </summary>
    public static class GestureHarness
    {
        public const double Frame = 1.0 / 60.0;
        public const string Contacts = "contacts";
        public const string Gestures = "gestures";

        public sealed class Result
        {
            public RecordingVoiceTarget Target;
            public List<RecordingVoiceTarget.Note> Notes => Target.Notes;
            public List<GestureNoteMeasure> Measures = new();
            public float[] Left, Right;
            public long Frames;
            public long GesturesBegun, NotesBegun, NotesNotPlayed, NotesCut;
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

        /// <summary>Plays <paramref name="take"/> through <paramref name="mapping"/> and <paramref name="response"/>.</summary>
        public static Result Run(ChannelTake take, GestureMapping mapping, GestureResponse response, WavetableSet tables, Settings settings = null)
        {
            if (take == null) throw new ArgumentNullException(nameof(take));
            settings ??= new Settings();
            GestureSchema.EnsureRegistered();
            bool direct = take.schema == GestureSchema.Name;
            Result result = new() { Target = new RecordingVoiceTarget { Mode = settings.Mode } };
            GameObject root = new("Gesture Harness") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            try
            {
                ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
                ChannelDeclaration gestureRow = new(Gestures, GestureSchema.Name, "", 8, settings.MaximumStrands);
                if (direct) hub.Configure(ChannelClockMode.Manual, false, gestureRow);
                else hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration(Contacts, take.schema, "", 8, settings.MaximumStrands), gestureRow);
                TakePlayer player = Child<TakePlayer>(root, "take");
                GestureMap map = null;
                if (!direct)
                {
                    map = Child<GestureMap>(root, "map");
                    map.Configure(Contacts, Gestures, mapping, settings.DefaultPitch);
                }
                GestureVoices voices = Child<GestureVoices>(root, "voices");
                voices.Configure(Gestures, null, response, settings.Mode);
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
                result.NotesBegun = voices.NotesBegun;
                result.NotesNotPlayed = voices.NotesNotPlayed;
                result.NotesCut = voices.NotesCut;
                if (player.Problem != null) result.Problems.Add(player.Problem);
                if (map != null)
                    foreach (string p in map.Problems) result.Problems.Add(p);
                foreach (string p in voices.Problems) result.Problems.Add(p);

                result.Frames = (long)Math.Ceiling(end * result.Target.SampleRate) + result.Target.LeadFrames;
                if (settings.Render && response != null && response.Patch != null && tables != null)
                {
                    (result.Left, result.Right) = GestureRender.Render(response.Patch, tables, result.Target.Events, (int)result.Frames, GestureRender.SampleRate, settings.Seed);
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
