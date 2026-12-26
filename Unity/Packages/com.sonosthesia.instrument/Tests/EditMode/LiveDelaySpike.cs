using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// Spike S1 (plan §5.1), live, in Play Mode: a striker launched onto a bar every 0.5 s of
    /// physics time, its collisions through the collision source, the gesture map and the voice
    /// consumer to a live wavetable generator. For each strike: the engine frame playing when the
    /// physics callback ran, the frame the note was sent for, the lead, the offset within the
    /// frame; and the spacing of the notes against the spacing of the strikes in physics time.
    /// Since Phase 4 (M13) the same strikes go through sound channels too, to be compared: the gesture
    /// map, a sound map and the voice player. Explicit: it needs an audio device and an unlocked machine.
    /// </summary>
    [Explicit, Category("InstrumentSpike")]
    public sealed class LiveDelaySpike
    {
        private const double Every = 0.5;
        private const float Seconds = 9f;

        /// <summary>Launches the striker on a fixed schedule and notes the engine frame of each collision callback.</summary>
        private sealed class StrikerProbe : MonoBehaviour
        {
            public NoteSynthGeneratorBase Synth;
            public Vector3 Launch;
            public readonly List<(double fixedTime, long engine, int frame)> Hits = new();
            private Rigidbody _body;
            private int _step;

            private void Awake() => _body = GetComponent<Rigidbody>();

            private void FixedUpdate()
            {
                int period = (int)Math.Round(Every / Time.fixedDeltaTime);
                int phase = _step++ % period;
                if (phase == 0)
                {
                    _body.isKinematic = false;
                    _body.position = Launch;
                    transform.position = Launch;
                    _body.linearVelocity = new Vector3(0f, -3f, 0f);
                    _body.angularVelocity = Vector3.zero;
                }
                else if (phase == 12)
                {
                    _body.isKinematic = true;
                    _body.position = Launch + new Vector3(0f, 5f, 0f);
                    transform.position = _body.position;
                }
            }

            private void OnCollisionEnter(Collision collision) =>
                Hits.Add((Time.fixedTimeAsDouble, Synth.EstimatedEngineFrame, Time.frameCount));
        }

        /// <summary>The synth target, with each note-on's frame and the engine's frame at that moment written down.</summary>
        private sealed class LoggingTarget : IVoiceTarget
        {
            private readonly SynthVoiceTarget _inner;
            public readonly List<(double time, double offset, long frame, long stream, long engine, int unityFrame, int voice)> NoteOns = new();

            public LoggingTarget(SynthVoiceTarget inner) => _inner = inner;
            public bool IsReady => _inner.IsReady;
            public void BeginStep(double previousStepTime, double stepTime) => _inner.BeginStep(previousStepTime, stepTime);

            public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape)
            {
                int voice = _inner.NoteOn(time, pitch, velocity, shape);
                NoteOns.Add((time, _inner.LastOffset, _inner.LastFrame, _inner.Synth.StreamFrame, _inner.Synth.EstimatedEngineFrame, Time.frameCount, voice));
                return voice;
            }

            public void Stream(int voice, int destination, float value) => _inner.Stream(voice, destination, value);
            public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release) => _inner.NoteOff(time, voice, release);
            public bool TryTakeLost(out int voice) => _inner.TryTakeLost(out voice);
        }

        [UnityTest]
        public IEnumerator S1_TheDelayFromAPhysicsStepToItsNote([Values] bool soundChannels)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var made = new List<Object>();
            try
            {
                made.Add(new GameObject("Listener", typeof(AudioListener)));
                GameObject root = new("S1");
                made.Add(root);
                root.SetActive(false);
                ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
                hub.Configure(ChannelClockMode.Game, true,
                    new ChannelDeclaration("contacts", ChannelSchemas.CollisionName, "", 8, 16),
                    new ChannelDeclaration("gestures", GestureSchema.Name, "", 8, 16),
                    new ChannelDeclaration("voices", SoundVoiceSchema.Name, "", 8, 16));

                TextAsset patchFile = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.sonosthesia.sound/Factory/Patches/Wavetable/WoodKnock.json");
                GestureResponse response = ScriptableObject.CreateInstance<GestureResponse>();
                made.Add(response);
                response.Configure(patchFile, "S1", new Vector2(0.4f, 1f));
                GameObject synthObject = new("Synth");
                synthObject.SetActive(false);
                synthObject.transform.SetParent(root.transform);
                synthObject.AddComponent<AudioSource>().playOnAwake = false;
                WavetableSynthGenerator synth = synthObject.AddComponent<WavetableSynthGenerator>();
                synth.tables = GestureVoicesTests.Tables();
                synth.initialPatch = response.Patch.Clone();

                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "Bar";
                bar.transform.SetParent(root.transform);
                bar.transform.localScale = new Vector3(0.6f, 0.05f, 0.1f);
                bar.AddComponent<CollisionChannelSource>().Configure("contacts", hold: 0.05f);
                bar.AddComponent<ContactPitch>().Configure(64f);

                GameObject striker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                striker.name = "Striker";
                striker.transform.SetParent(root.transform);
                striker.transform.localScale = Vector3.one * 0.04f;
                Rigidbody body = striker.AddComponent<Rigidbody>();
                body.mass = 0.1f;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                StrikerProbe probe = striker.AddComponent<StrikerProbe>();
                probe.Synth = synth;
                probe.Launch = new Vector3(0f, 0.12f, 0f);

                GestureMapping mapping = GestureMappings.DefaultCollision();
                made.Add(mapping);
                GameObject mapObject = new("Map");
                mapObject.transform.SetParent(root.transform);
                mapObject.AddComponent<GestureMap>().Configure("contacts", "gestures", mapping);
                GameObject voicesObject = new("Voices");
                voicesObject.transform.SetParent(root.transform);
                LoggingTarget log = new(new SynthVoiceTarget(synth));
                if (soundChannels)
                {
                    // The player before the map: the order they are made in must not add a frame.
                    VoicePlayer player = voicesObject.AddComponent<VoicePlayer>();
                    player.Configure("voices", synth);
                    player.TargetOverride = log;
                    GameObject soundMap = new("Sound Map");
                    soundMap.transform.SetParent(root.transform);
                    soundMap.AddComponent<SoundMap>().Configure("gestures", "voices", AssetDatabase.LoadAssetAtPath<SoundMapping>(GestureSoundMappings.ToVoicePath));
                }
                else
                {
                    GestureVoices voices = voicesObject.AddComponent<GestureVoices>();
                    voices.Configure("gestures", synth, response);
                    voices.TargetOverride = log;
                }

                root.SetActive(true);
                synthObject.SetActive(true);
                double wait = Time.realtimeSinceStartupAsDouble;
                while (synth.StreamFrame < 0 && Time.realtimeSinceStartupAsDouble - wait < 3) yield return null;
                Assert.That(synth.StreamFrame, Is.GreaterThanOrEqualTo(0), "no audio instance");
                double start = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble - start < Seconds) yield return null;

                int sr = synth.SampleRate;
                var hits = probe.Hits.ToList();
                var notes = log.NoteOns.ToList();
                StringBuilder report = new();
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "S1: {0} strikes, {1} notes, {2} Hz, fixed step {3} ms, path {4}", hits.Count, notes.Count, sr, Time.fixedDeltaTime * 1000, synth.DirectActive ? "direct" : "queue"));
                report.AppendLine("strike  physics time  callback→note ms  lead ms  offset ms  unity frames  spacing error from strike 2 (samples)");
                var delays = new List<double>();
                var spacing = new List<long>();
                int n = Math.Min(hits.Count, notes.Count);
                for (int i = 0; i < n; i++)
                {
                    var h = hits[i];
                    var note = notes[i];
                    double delay = (note.frame - h.engine) * 1000.0 / sr;
                    double lead = (note.stream - note.engine) * 1000.0 / sr;
                    // From the second note: the first is placed as the engine starts, with a longer lead.
                    long space = i < 2 ? 0 : (note.frame - notes[1].frame) - (long)Math.Round((note.time - notes[1].time) * sr);
                    delays.Add(delay);
                    if (i > 1) spacing.Add(space);
                    report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,6}  {1,12:0.000}  {2,16:0.0}  {3,7:0.0}  {4,9:0.0}  {5,12}  {6,10}",
                        i + 1, h.fixedTime, delay, lead, note.offset * 1000, note.unityFrame - h.frame, space));
                }
                if (delays.Count > 0)
                {
                    double mean = delays.Average();
                    double sd = Math.Sqrt(delays.Average(d => (d - mean) * (d - mean)));
                    report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "callback → note: mean {0:0.0} ms, min {1:0.0}, max {2:0.0}, sd {3:0.0}; spacing error: {4} to {5} samples",
                        mean, delays.Min(), delays.Max(), sd, spacing.DefaultIfEmpty().Min(), spacing.DefaultIfEmpty().Max()));
                }
                InstrumentReport.Write(soundChannels ? "S1 Sound Channels" : "S1", report.ToString());

                Assert.That(hits.Count, Is.GreaterThanOrEqualTo(12), "the striker hit the bar");
                Assert.That(notes.Count, Is.EqualTo(hits.Count).Within(1), "a note for every strike");
                Assert.That(notes.All(x => x.voice > 0), Is.True, "every note was played");
                Assert.That(Enumerable.Range(1, n - 1).All(i => notes[i].frame > notes[i - 1].frame), Is.True, "in order");
            }
            finally
            {
                foreach (Object o in made)
                    if (o != null) Object.Destroy(o);
            }
            yield return new ExitPlayMode();
        }
    }
}
