using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Channels.Tests
{
    /// <summary>What was sent to a voice target, in order, in place of a synth.</summary>
    internal sealed class VoiceLog : IVoiceTarget
    {
        public enum Kind { On, Stream, Off }

        public readonly struct Entry
        {
            public readonly Kind Kind;
            public readonly int Voice, Destination;
            public readonly float Value;

            public Entry(Kind kind, int voice, int destination, float value)
            {
                Kind = kind;
                Voice = voice;
                Destination = destination;
                Value = value;
            }

            public override string ToString() => $"{Kind} {Voice} {Destination}={Value}";
        }

        public readonly List<Entry> Entries = new();
        public readonly List<(int voice, double time, float pitch, float velocity)> Notes = new();
        public readonly List<(int voice, double time)> Ends = new();
        public readonly Queue<int> Lost = new();
        public bool Refuses, Silent;
        private int _next;

        public bool IsReady => !Refuses;
        public void BeginStep(double previousStepTime, double stepTime) { }

        public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape)
        {
            if (Refuses) return -1;
            int id = ++_next;
            if (Silent) return id;
            Notes.Add((id, time, pitch, velocity));
            foreach (VoiceOffset offset in shape) Entries.Add(new Entry(Kind.On, id, offset.destination, offset.value));
            return id;
        }

        public void Stream(int voice, int destination, float value)
        {
            if (!Silent) Entries.Add(new Entry(Kind.Stream, voice, destination, value));
        }

        public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release)
        {
            if (Silent) return;
            Ends.Add((voice, time));
            foreach (VoiceOffset offset in release) Entries.Add(new Entry(Kind.Off, voice, offset.destination, offset.value));
        }

        public bool TryTakeLost(out int voice) => Lost.TryDequeue(out voice);

        /// <summary>The values sent to a destination, in order.</summary>
        public float[] Sent(Kind kind, int destination) => Entries.Where(e => e.Kind == kind && e.Destination == destination).Select(e => e.Value).ToArray();
    }

    /// <summary>A hub on a manual clock with one channel of a sound schema, a writer of the test's own, and hosts that make no sound.</summary>
    public abstract class SoundChannelFixture : OperationFixture
    {
        internal const string Patches = "Packages/com.sonosthesia.sound/Factory/Patches/";
        internal const string Voices = "voices", Shared = "shared";

        private readonly List<Object> _made = new();
        protected double Now;

        [SetUp]
        public void SetUpSound()
        {
            Assert.That(SoundVoiceSchema.EnsureRegistered(), Is.True, SoundVoiceSchema.Problem);
            Assert.That(SoundSharedSchema.EnsureRegistered(), Is.True, SoundSharedSchema.Problem);
            Now = 0;
        }

        [TearDown]
        public void TearDownSound()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        protected T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>A host on an inactive object: it has its patch and its names, and no audio.</summary>
        protected T Host<T>(string patch = null) where T : SynthHostBase
        {
            GameObject made = Keep(new GameObject(typeof(T).Name));
            made.SetActive(false);
            T host = made.AddComponent<T>();
            if (patch != null) Assert.That(host.ApplyPatch(Load(patch)), Is.True, patch);
            return host;
        }

        protected static SynthPatch Load(string patch) => SynthPatch.FromJson(File.ReadAllText(Patches + patch + ".json"));

        protected static IEnumerable<string> Files(string folder) =>
            Directory.GetFiles(Patches + folder, "*.json").OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => (folder.Length > 0 ? folder + "/" : "") + Path.GetFileNameWithoutExtension(f));

        /// <summary>One frame, as Unity runs it: a step, then the clock on to the frame in which the test writes next.</summary>
        protected void NextFrame()
        {
            Step(Now += Frame);
            Hub.ManualTime = Now + Frame;
        }

        protected void Frames(int count)
        {
            for (int i = 0; i < count; i++) NextFrame();
        }

        protected StreamId Begin(ChannelWriter writer, params (string field, float value)[] values)
        {
            StreamId id = writer.Begin();
            Set(writer, id, values);
            return id;
        }

        protected static void Set(ChannelWriter writer, StreamId id, params (string field, float value)[] values)
        {
            foreach ((string field, float value) in values)
            {
                ChannelFieldHandle handle = writer.Channel.Schema.GetHandle(field);
                Assert.That(handle.IsValid, Is.True, $"no field '{field}'");
                writer.Set(id, handle, value);
            }
        }
    }
}
