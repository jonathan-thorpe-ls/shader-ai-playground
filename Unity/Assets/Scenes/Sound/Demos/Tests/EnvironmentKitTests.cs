// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16: the environment kit's checks).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Sonosthesia.Sound.Editor;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>
    /// The environment kit (phase 5 plan §5.13, M16), live, in an empty scene: an emitter moved
    /// round the listener; a mood change with notes sounding; energy at its ends; the rig's way
    /// back to its path; the band at five sizes. Run with the machine unlocked.
    /// </summary>
    public class EnvironmentKitTests
    {
        const string WavetablePatches = SoundFolders.WavetablePatches + "/";
        const string Patches = SoundFolders.Patches + "/";
        const string FactoryTables = SoundFolders.Wavetables + "/FactoryWavetables.asset";

        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, "missing " + path);
            return asset;
        }

        static double Rms(float[] x)
        {
            double s = 0;
            foreach (float v in x) s += (double)v * v;
            return Math.Sqrt(s / x.Length);
        }

        static (double l, double r) ListenerRms(float[] buffer)
        {
            AudioListener.GetOutputData(buffer, 0);
            double l = Rms(buffer);
            AudioListener.GetOutputData(buffer, 1);
            return (l, Rms(buffer));
        }

        /// <summary>Waits for the listener's output to settle at a position, then averages six reads (as spike 2).</summary>
        static IEnumerator Settle(float[] buffer, List<(double l, double r)> into)
        {
            yield return LiveSynth.WaitRealtime(0.3f);
            double l = 0, r = 0;
            const int reads = 6;
            for (int i = 0; i < reads; i++)
            {
                var (a, b) = ListenerRms(buffer);
                l += a;
                r += b;
                yield return LiveSynth.WaitRealtime(0.05f);
            }
            into.Add((l / reads, r / reads));
        }

        static SoundEmitter Emitter<T>(string name, string role, Action<T> setup = null) where T : SynthGeneratorBase
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            T generator = go.AddComponent<T>();
            setup?.Invoke(generator);
            var emitter = go.AddComponent<SoundEmitter>();
            emitter.generator = generator;
            emitter.role = role;
            go.SetActive(true);
            return emitter;
        }

        /// <summary>
        /// An emitter holding a 440 Hz sine, moved round the listener: the level against distance
        /// and the balance against azimuth are those spike 2 measured (Design §10.16) with the
        /// emitter's own settings of the source: -20 log10 d re 1 m, within 0.5 dB; at 0° the two
        /// sides within 0.3 dB; at ±90° the far side more than 40 dB under the near one, and the
        /// near sides of the two within 0.5 dB.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)] // Phase 5, M16
        public IEnumerator EmitterRoundTheListenerFollowsSpikeTwo()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            SoundEmitter emitter = Emitter<SubtractiveSynthGenerator>("Emitter", "tone");
            var synth = (SubtractiveSynthGenerator)emitter.generator;
            AudioSource source = emitter.Source;
            Assert.That(source.spatialBlend, Is.EqualTo(1f));
            Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Logarithmic));
            Assert.That(source.dopplerLevel, Is.EqualTo(0f));
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.SetParameter(SubtractiveParam.Osc1Shape, 3f);
            synth.SetParameter(SubtractiveParam.CutoffHz, 20000f);
            synth.SetParameter(SubtractiveParam.AmpSustain, 1f);
            synth.SetParameter(SubtractiveParam.MasterGainDb, -12f);
            synth.NoteOn(69, 1f);
            // The master gain's smoothing and the attack settle before the first reading (the first run read 1 m 1.7 dB low).
            yield return LiveSynth.WaitRealtime(1f);
            var buffer = new float[4096];
            var reads = new List<(double l, double r)>();
            // The reference at 1 m is read until two readings in a row agree within 0.2 dB: a run at
            // M16 read it 1.8 dB low after a second, once, and passed the run before and after.
            emitter.transform.position = new Vector3(0, 0, 1);
            var settling = new List<(double l, double r)>();
            int settleReads = 0;
            do
            {
                yield return Settle(buffer, settling);
                settleReads++;
            } while (settleReads < 10 && (settling.Count < 2 ||
                     Math.Abs(Db(0.5 * (settling[^1].l + settling[^1].r)) - Db(0.5 * (settling[^2].l + settling[^2].r))) > 0.2));
            float[] distances = { 1, 2, 4, 8 };
            foreach (float d in distances)
            {
                emitter.transform.position = new Vector3(0, 0, d);
                yield return Settle(buffer, reads);
            }
            double reference = Db(0.5 * (reads[0].l + reads[0].r));
            double[] levels = reads.Select(x => Db(0.5 * (x.l + x.r)) - reference).ToArray();
            reads.Clear();
            float[] angles = { -90, 0, 90 };
            foreach (float a in angles)
            {
                float rad = a * Mathf.Deg2Rad;
                emitter.transform.position = new Vector3(2 * Mathf.Sin(rad), 0, 2 * Mathf.Cos(rad));
                yield return Settle(buffer, reads);
            }
            float peak = emitter.Peak;
            Object.Destroy(emitter.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P5M16 emitter: level re 1 m at {string.Join(", ", distances.Select((d, i) => Inv($"{d} m {levels[i]:F1} dB")))}; azimuth at 2 m (L/R dB) {string.Join(", ", angles.Select((a, i) => Inv($"{a} deg {Db(reads[i].l):F1}/{Db(reads[i].r):F1}")))}; emitter peak {peak:F3}; 1 m settled after {settleReads} readings ({string.Join(", ", settling.Select(x => Inv($"{Db(0.5 * (x.l + x.r)):F2}")))} dB)"));
            for (int i = 0; i < distances.Length; i++)
                Assert.That(levels[i], Is.EqualTo(-20 * Math.Log10(distances[i])).Within(0.5), $"level at {distances[i]} m");
            Assert.That(Db(reads[1].l) - Db(reads[1].r), Is.EqualTo(0).Within(0.3), "balanced in front");
            Assert.That(Db(reads[0].l) - Db(reads[0].r), Is.GreaterThan(40), "left at -90 deg");
            Assert.That(Db(reads[2].r) - Db(reads[2].l), Is.GreaterThan(40), "right at 90 deg");
            Assert.That(Db(reads[0].l) - Db(reads[2].r), Is.EqualTo(0).Within(0.5), "the two sides alike");
            Assert.That(peak, Is.GreaterThan(0.01f), "the emitter reads its generator's peak");
        }

        /// <summary>Holds two notes of the mood's scale while enabled: a scene script for the capture.</summary>
        sealed class NoteHolder : MonoBehaviour
        {
            public WavetableSynthGenerator synth;
            public EnvironmentDirector director;
            public int[] ids = new int[2];

            void Update()
            {
                long frame = synth.StreamFrame;
                if (frame < 0 || ids[0] > 0) return;
                ids[0] = synth.NoteOnAt(director.Note(0), 0.8f, frame);
                ids[1] = synth.NoteOnAt(director.Note(2), 0.8f, frame);
            }

            void OnDisable()
            {
                for (int i = 0; i < ids.Length; i++)
                    if (ids[i] > 0) synth.NoteOff(ids[i]);
                ids[0] = ids[1] = 0;
            }
        }

        /// <summary>Strikes a resonator every half second from Update while enabled, with the kit's strike bound.</summary>
        sealed class Striker : MonoBehaviour
        {
            public ResonatorGenerator resonator;
            public int strikes;
            float _next;

            void OnEnable() => _next = 0f;

            void Update()
            {
                _next -= Time.deltaTime;
                if (_next > 0f) return;
                _next = 0.5f;
                long frame = resonator.StreamFrame;
                if (frame < 0) return;
                float scale = ResonatorStrikeBound.Scale(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), resonator.GetParameterTarget(ResonatorParam.MasterGainDb));
                resonator.StrikeAt(0.3f, scale, frame);
                strikes++;
            }
        }

        static EnvironmentMood Mood(string name, TextAsset lead, TextAsset body, MoodMacro[] macros, MoodValue[] values, int root)
        {
            return new EnvironmentMood
            {
                name = name,
                patches = new List<RolePatch> { new RolePatch("lead", lead), new RolePatch("body", body) },
                macros = macros.ToList(),
                values = values.ToList(),
                root = root,
                scale = new[] { 0, 2, 4, 7, 9 },
                palette = new[] { Color.red, Color.blue },
            };
        }

        /// <summary>
        /// A director over a wavetable emitter (two notes held) and a resonator emitter (struck
        /// every half second), both captured from new instances. A mood change half way applies
        /// the new mood's patches (the patch names change) with the two notes still sounding and
        /// still the same voices; the scene's value eases over two seconds; each capture equals its
        /// offline render, both channels, with nothing late and no non-finite sample. Then energy 0
        /// and 1 give the mood's macro range ends exactly, and a mood range that is not a macro is
        /// reported and left out.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 5, M16
        public IEnumerator MoodChangeKeepsTheNotesAndEnergyGivesTheMacroEnds()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var tables = Load<WavetableSet>(FactoryTables);
            SoundEmitter lead = Emitter<WavetableSynthGenerator>("Lead", "lead", w => w.tables = tables);
            SoundEmitter body = Emitter<ResonatorGenerator>("Body", "body");
            lead.transform.position = new Vector3(-1f, 0f, 2f);
            body.transform.position = new Vector3(1f, 0f, 2f);
            var directorObject = new GameObject("Director");
            directorObject.SetActive(false);
            var director = directorObject.AddComponent<EnvironmentDirector>();
            director.emitters = new List<SoundEmitter> { lead, body };
            director.breatheDepth = 0f;
            director.energy = 0.5f;
            director.moods = new List<EnvironmentMood>
            {
                Mood("Calm", Load<TextAsset>(WavetablePatches + "VowelPad.json"), Load<TextAsset>(Patches + "WoodenBar.json"),
                    new[] { new MoodMacro("lead", "Macro1", 0.1f, 0.9f) }, new[] { new MoodValue("wind", 0f, 1f) }, 57),
                Mood("Bright", Load<TextAsset>(WavetablePatches + "SyncLead.json"), Load<TextAsset>(Patches + "BrightChime.json"),
                    new[] { new MoodMacro("lead", "Macro2", 0.2f, 0.8f), new MoodMacro("lead", "MasterGainDb", -60f, 0f) },
                    new[] { new MoodValue("wind", 2f, 3f) }, 60),
            };
            directorObject.SetActive(true);
            var holder = directorObject.AddComponent<NoteHolder>();
            holder.synth = (WavetableSynthGenerator)lead.generator;
            holder.director = director;
            var striker = directorObject.AddComponent<Striker>();
            striker.resonator = (ResonatorGenerator)body.generator;
            var emitters = new List<SoundEmitter> { lead, body };
            yield return EnvironmentChecks.EmittersReportBlocks(emitters, "kit");
            Assert.That(director.MoodIndex, Is.EqualTo(0));
            Assert.That(lead.generator.CurrentPatch.name, Is.EqualTo("Vowel Pad"));

            const float seconds = 6f;
            yield return EnvironmentChecks.StartCapture(new[] { lead.generator, body.generator }, new Behaviour[] { holder, striker }, seconds);
            yield return LiveSynth.WaitRealtime(2.5f);
            int[] ids = (int[])holder.ids.Clone();
            Assert.That(ids.All(id => id > 0), Is.True, "the two notes started");
            director.SetMood(1);
            // The new patch's own master gain: energy must leave it there (the mood's range on it is not a macro).
            float masterBefore = ((WavetableSynthGenerator)lead.generator).GetParameterTarget(WavetableParam.MasterGainDb);
            float valueJustAfter = director.Value("wind");
            yield return LiveSynth.WaitRealtime(0.6f);
            var voices = new VoiceState[WavetableSynth.SlotCount];
            int n = ((WavetableSynthGenerator)lead.generator).ReadVoices(voices);
            var held = voices.Take(n).Where(v => ids.Contains(v.voiceId)).ToList();
            string leadPatch = lead.generator.CurrentPatch.name, bodyPatch = body.generator.CurrentPatch.name;
            yield return LiveSynth.WaitRealtime(2f);
            float valueEased = director.Value("wind");
            yield return LiveSynth.WaitRealtime(seconds - 2.5f - 0.6f - 2f + 0.5f);
            string leadLine = EnvironmentChecks.AssertLiveEqualsOffline(lead.generator, "kit lead", seconds - 1f);
            string bodyLine = EnvironmentChecks.AssertLiveEqualsOffline(body.generator, "kit body", seconds - 1f);
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "kit");

            // Energy at its ends gives the mood's macro range ends.
            var synth = (WavetableSynthGenerator)lead.generator;
            director.energy = 0f;
            yield return null;
            yield return null;
            float atZero = synth.GetParameterTarget(WavetableParam.Macro2);
            director.energy = 1f;
            yield return null;
            yield return null;
            float atOne = synth.GetParameterTarget(WavetableParam.Macro2);
            float masterAfter = synth.GetParameterTarget(WavetableParam.MasterGainDb);
            director.SetMood(0);
            director.energy = 1f;
            yield return null;
            yield return null;
            float firstAtOne = synth.GetParameterTarget(WavetableParam.Macro1);
            List<string> problems = director.Problems.ToList();
            int strikes = striker.strikes;

            Object.Destroy(directorObject);
            Object.Destroy(lead.gameObject);
            Object.Destroy(body.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P5M16 mood change: patches after it {leadPatch} and {bodyPatch}; held voices after it {held.Count} ({string.Join(", ", held.Select(v => Inv($"id {v.voiceId} {v.stage} peak {v.outputPeak:F3}")))}); value 'wind' just after {valueJustAfter:F3}, after 2.6 s {valueEased:F3}; strikes {strikes}; energy 0 and 1 on Macro2 {atZero:F3} and {atOne:F3}, Macro1 of the first mood at 1 {firstAtOne:F3}; master {masterBefore:F1} dB before, {masterAfter:F1} after; problems [{string.Join("; ", problems)}]"));
            Assert.That(leadPatch, Is.EqualTo("Sync Lead"));
            Assert.That(bodyPatch, Is.EqualTo("Bright Chime"));
            Assert.That(held.Count, Is.EqualTo(2), "both notes still held after the mood change");
            Assert.That(held.All(v => v.stage != Sonosthesia.Sound.Dsp.EnvelopeStage.Idle && v.stage != Sonosthesia.Sound.Dsp.EnvelopeStage.Release), Is.True, "still sounding, not released");
            Assert.That(held.All(v => v.outputPeak > 0f), Is.True, "still sounding");
            Assert.That(valueJustAfter, Is.LessThan(2f * 0.1f + 0.5f + 0.01f), "the value starts from the mood left");
            Assert.That(valueEased, Is.EqualTo(2.5f).Within(1e-4f), "eased to the new mood's value");
            Assert.That(strikes, Is.GreaterThanOrEqualTo(8));
            Assert.That(atZero, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(atOne, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(firstAtOne, Is.EqualTo(0.9f).Within(1e-5f));
            Assert.That(masterAfter, Is.EqualTo(masterBefore).Within(1e-4f), "a range that is not a macro is left out");
            Assert.That(problems.Any(p => p.Contains("MasterGainDb")), Is.True, "and reported");
        }

        /// <summary>
        /// The rig follows its path; a look and a move take it off; it stays off while used and,
        /// after its idle time, eases back: within 2 cm and half a degree of its path's pose.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(60000)] // Phase 5, M16
        public IEnumerator RigRejoinsItsPath()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var go = new GameObject("Rig", typeof(Camera));
            var rig = go.AddComponent<ListenerRig>();
            rig.radii = new Vector2(6f, 4f);
            rig.periodSeconds = 20f;
            rig.idleSeconds = 0.5f;
            rig.returnSeconds = 0.25f;
            yield return LiveSynth.WaitRealtime(0.3f);
            rig.PathPose(rig.PathTime, out Vector3 onPath, out _);
            float startError = Vector3.Distance(go.transform.position, onPath);
            rig.Look(new Vector2(30f, 10f));
            rig.Move(new Vector2(2f, 1f));
            yield return null;
            float offDistance = rig.DistanceFromPath, offAngle = rig.AngleFromPath;
            yield return LiveSynth.WaitRealtime(0.3f);
            float stillOff = rig.DistanceFromPath;
            yield return LiveSynth.WaitRealtime(2.5f);
            float backDistance = rig.DistanceFromPath, backAngle = rig.AngleFromPath;
            rig.PathPose(rig.PathTime, out onPath, out _);
            float backError = Vector3.Distance(go.transform.position, onPath);
            double travelled = rig.PathTime;
            Object.Destroy(go);
            yield return new ExitPlayMode();
            Debug.Log(Inv($"P5M16 rig: on its path to {startError:E1} m; after a look of 30, 10 deg and a move of (2, 1) m: {offDistance:F2} m and {offAngle:F1} deg off, {stillOff:F2} m within its idle time; after 2.8 s {backDistance:F4} m and {backAngle:F2} deg off ({backError:F4} m from the path's point); path time {travelled:F2} s"));
            Assert.That(startError, Is.LessThan(1e-3f));
            Assert.That(offDistance, Is.EqualTo(Mathf.Sqrt(5f)).Within(1e-3f));
            Assert.That(offAngle, Is.GreaterThan(25f));
            Assert.That(stillOff, Is.EqualTo(offDistance).Within(1e-3f), "it stays off within its idle time");
            Assert.That(backDistance, Is.LessThan(0.02f));
            Assert.That(backAngle, Is.LessThan(0.5f));
            Assert.That(backError, Is.LessThan(0.02f));
        }

        /// <summary>Takes pointers that start in the left half of the screen (a scene's touch handler).</summary>
        sealed class LeftHalfTouch : MonoBehaviour, IEnvironmentTouch
        {
            public readonly List<string> log = new List<string>();
            public bool TouchDown(int pointerId, Ray ray)
            {
                Vector3 screen = Camera.main.WorldToScreenPoint(ray.origin + ray.direction);
                if (screen.x >= Screen.width * 0.5f) return false;
                log.Add("down " + pointerId);
                return true;
            }
            public void TouchMove(int pointerId, Ray ray) => log.Add("move " + pointerId);
            public void TouchUp(int pointerId) => log.Add("up " + pointerId);
            public void Tap(Ray ray) => log.Add("tap");
        }

        /// <summary>
        /// The band at the five sizes, with four emitters and a scene menu: nothing outside the panel,
        /// no overlap, every target 9 mm on a phone (<see cref="PanelLayoutChecks"/>); the lamps
        /// one per emitter; the mood's name shown; the slider sets the energy; a pointer on the
        /// stage goes to the scene's touch first, else turns the view, and a second one moves the
        /// rig. Explicit: it needs a windowed Editor with a Game view.
        /// </summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(180000)] // Phase 5, M16
        public IEnumerator BandAtEverySize()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            var rig = cameraObject.AddComponent<ListenerRig>();
            var tables = Load<WavetableSet>(FactoryTables);
            var emitters = new List<SoundEmitter>
            {
                Emitter<WavetableSynthGenerator>("Lead A", "lead", w => w.tables = tables),
                Emitter<WavetableSynthGenerator>("Lead B", "lead", w => w.tables = tables),
                Emitter<ResonatorGenerator>("Body A", "body"),
                Emitter<ResonatorGenerator>("Body B", "body"),
            };
            var directorObject = new GameObject("Director");
            directorObject.SetActive(false);
            var director = directorObject.AddComponent<EnvironmentDirector>();
            director.emitters = emitters;
            director.moods = new List<EnvironmentMood>
            {
                Mood("Dusk", Load<TextAsset>(WavetablePatches + "VowelPad.json"), Load<TextAsset>(Patches + "WoodenBar.json"), new MoodMacro[0], new MoodValue[0], 57),
                Mood("Glass", Load<TextAsset>(WavetablePatches + "GlassChoir.json"), Load<TextAsset>(Patches + "BrightChime.json"), new MoodMacro[0], new MoodValue[0], 60),
            };
            directorObject.SetActive(true);
            var touch = directorObject.AddComponent<LeftHalfTouch>();

            var bandObject = new GameObject("Environment Band");
            bandObject.SetActive(false);
            var renderer = bandObject.AddComponent<PanelRenderer>();
            renderer.panelSettings = Load<PanelSettings>("Assets/UI/ScreenPanelSettings.asset");
            renderer.visualTreeAsset = Load<VisualTreeAsset>(SoundFolders.Scenes + "/Demos/EnvironmentBand.uxml");
            var chooser = bandObject.AddComponent<SynthLayoutChooser>();
            chooser.fullDocument = renderer.visualTreeAsset;
            chooser.fullSettings = renderer.panelSettings;
            chooser.compactDocument = Load<VisualTreeAsset>(SoundFolders.Scenes + "/Demos/EnvironmentBandCompact.uxml");
            chooser.compactSettings = Load<PanelSettings>("Assets/UI/CompactPanelSettings.asset");
            var band = bandObject.AddComponent<EnvironmentBand>();
            band.title = "Kit";
            band.director = director;
            band.rig = rig;
            band.touch = touch;
            var menu = bandObject.AddComponent<SceneMenu>();
            menu.entries = new List<SceneMenuEntry> { new SceneMenuEntry("SynthPlay", "Synth", "") };
            bandObject.SetActive(true);
            yield return EnvironmentChecks.EmittersReportBlocks(emitters, "kit band");

            UnityEditor.PlayModeWindow.GetRenderingResolution(out uint oldWidth, out uint oldHeight);
            var problems = new List<string>();
            var report = new List<string>();
            try
            {
                foreach (var (width, height, dpi) in PanelLayoutChecks.Sizes)
                {
                    UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "Environment band check");
                    bool phone = dpi > 0f;
                    chooser.layout = phone ? SynthLayout.Compact : SynthLayout.Full;
                    chooser.simulatedDpi = dpi;
                    for (int i = 0; i < 10 && (Screen.width != width || Screen.height != height); i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)), "the Game view did not take the size");
                    chooser.Apply();
                    for (int i = 0; i < 10; i++) yield return null;
                    string where = Inv($"band {width} x {height} at {dpi} DPI: ");
                    VisualElement root = band.Root;
                    Assert.That(root, Is.Not.Null, where + "no document");
                    foreach (string p in PanelLayoutChecks.Problems(root, phone)) problems.Add(where + p);
                    foreach (string p in EnvironmentChecks.TextOverflows(root)) problems.Add(where + p);
                    Assert.That(band.Lamps.count, Is.EqualTo(4), where + "a lamp per emitter");
                    Assert.That(band.MoodLabel.text, Is.EqualTo(director.Mood.name), where + "the mood's name");
                    Assert.That(menu.OpenButton, Is.Not.Null, where + "no Scenes button");
                    Rect bar = root.Q("band").worldBound, slider = band.EnergySlider.worldBound, button = menu.OpenButton.worldBound;
                    report.Add(Inv($"{width} x {height} at {dpi}: band {bar.height:F1} high, slider {slider.width:F0} x {slider.height:F1}, Scenes {button.width:F0} x {button.height:F1}"));
                }
            }
            finally
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution(oldWidth, oldHeight, "Environment band check");
            }
            for (int i = 0; i < 10; i++) yield return null;

            // The slider sets the energy; the walker's step changes the mood and its name.
            band.EnergySlider.value = 0.8f;
            float energy = director.energy;
            director.Step(1);
            yield return null;
            string moodShown = band.MoodLabel.text;
            // Pointers: one on the right half turns the view, a second moves the rig, one on the left half is the scene's.
            Rect panel = band.Root.worldBound;
            Vector2 right = new Vector2(panel.xMin + panel.width * 0.75f, panel.yMin + panel.height * 0.6f);
            Vector2 left = new Vector2(panel.xMin + panel.width * 0.25f, panel.yMin + panel.height * 0.6f);
            band.PointerDown(1, right);
            band.PointerMove(1, right + new Vector2(100f, 0f));
            Vector2 look = rig.LookOffset;
            band.PointerDown(2, right + new Vector2(0f, 50f));
            band.PointerMove(2, right + new Vector2(0f, 0f));
            float moved = rig.DistanceFromPath;
            band.PointerDown(3, left);
            band.PointerMove(3, left + new Vector2(10f, 0f));
            band.PointerUp(3);
            band.PointerUp(2);
            band.PointerUp(1);
            // A press on the right half lifted at once, without moving: a tap, told to the scene.
            band.PointerDown(4, right);
            band.PointerMove(4, right + new Vector2(3f, 0f));
            band.PointerUp(4);
            List<string> touches = touch.log.ToList();
            int taps = band.Taps;

            Object.Destroy(bandObject);
            Object.Destroy(directorObject);
            foreach (SoundEmitter e in emitters) Object.Destroy(e.gameObject);
            Object.Destroy(cameraObject);
            yield return new ExitPlayMode();

            Debug.Log("P5M16 band: " + string.Join("; ", report) + Inv($"; energy from the slider {energy:F2}; mood shown after a step {moodShown}; look after a 100-unit drag {look.x:F1}, {look.y:F1} deg; moved {moved:F2} m by a 50-unit drag; scene touches [{string.Join(", ", touches)}]"));
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(energy, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(moodShown, Is.EqualTo("Glass"));
            Assert.That(look.x, Is.EqualTo(100f * band.degreesPerUnit).Within(1e-3f));
            Assert.That(moved, Is.EqualTo(50f * band.metresPerUnit).Within(1e-3f));
            Assert.That(touches, Is.EqualTo(new[] { "down 3", "move 3", "up 3", "tap" }), "the scene's pointer to the scene, the drags not taps, the last press a tap");
            Assert.That(taps, Is.EqualTo(1));
        }
    }
}
