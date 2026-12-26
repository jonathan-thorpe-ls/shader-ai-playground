using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.ProcGeo.Channels;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using F = Sonosthesia.ProcGeo.Channels.SurfaceTouchSchema.Fields;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.SceneTests
{
    /// <summary>
    /// The Phase 9 scenes that sound, in Edit Mode (plan §5.8, §5.9): the scale adapter; the
    /// gesture map on <c>surfaceTouch</c>; the whole path offline, a take of touches through the
    /// mapping and each patch's sound mapping; and in each scene, the source, its pitch, the channels
    /// and their limits, the mapping and the patches. What the scenes do when played is in
    /// <c>ReactiveGeometryScenePlayModeTests</c>.
    /// </summary>
    public sealed class TouchSceneTests
    {
        private static IEnumerable<TestCaseData> SoundScenes() =>
            ReactiveGeometryDemoCatalogue.Scenes.Where(s => s.Action == DemoAction.TouchNotes)
                .Select(s => new TestCaseData(s).SetName($"Sound_{s.Path.Replace('/', '_')}"));

        // ------------------------------------------------------------------ the adapter

        [Test]
        public void TheAdapterGivesThePitchSetsNotesInOrder()
        {
            PitchLibrary library = AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);
            Assert.That(library, Is.Not.Null, "the instrument's pitch library");
            GameObject made = new("adapter") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                SurfaceTouchPitch pitch = made.AddComponent<SurfaceTouchPitch>();
                TouchScaleFromPitchSet adapter = made.AddComponent<TouchScaleFromPitchSet>();
                adapter.Configure(library, TouchScenes.Tuning, TouchScenes.Pentatonic, 72f, 2, 11, pitch);
                adapter.Apply();
                Assert.That(adapter.Problem, Is.Null);
                Assert.That(adapter.Set, Is.Not.Null);
                float[] expected = Enumerable.Range(2, 11).Select(step => (float)adapter.Set.Pitch(step)).ToArray();
                Assert.That(adapter.Notes.ToArray(), Is.EqualTo(expected).Within(1e-4f));
                Assert.That(pitch.Scale.ToArray(), Is.EqualTo(expected).Within(1e-4f), "the pitch source's scale");
                Assert.That(expected, Is.Ordered.Ascending);
                // The major pentatonic from 72, from its third step: 76, 79, 81, 84, ...
                Assert.That(expected[0], Is.EqualTo(76f).Within(1e-3f));

                adapter.Configure(library, TouchScenes.Tuning, TouchScenes.Major, 60f, 0, 8, pitch);
                adapter.Apply();
                Assert.That(pitch.Scale.ToArray(), Is.EqualTo(new[] { 60f, 62f, 64f, 65f, 67f, 69f, 71f, 72f }).Within(1e-3f),
                    "a change of scale reaches the pitch source");

                adapter.Configure(library, TouchScenes.Tuning, "no-such-scale", 60f, 0, 8, pitch);
                adapter.Apply();
                Assert.That(adapter.Problem, Does.Contain("no-such-scale"), "an unknown scale is reported");
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
        }

        // ------------------------------------------------------------------ the mapping and the patches

        [Test]
        public void TheMappingFitsTheSchemaAndEachPatchIsFound()
        {
            SurfaceTouchSchema.EnsureRegistered();
            Assert.That(ChannelSchemas.TryGet(SurfaceTouchSchema.Name, out ChannelSchema schema), Is.True);
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(TouchScenePatches.MappingPath);
            Assert.That(mapping, Is.Not.Null, "the mapping asset: run Phase 9 > Create Sound Scenes");
            Assert.That(mapping.InputSchema, Is.EqualTo(SurfaceTouchSchema.Name));
            foreach (GestureFieldMapping field in mapping.Fields)
            foreach (GestureTerm term in field.terms)
                Assert.That(GestureMap.CheckInput(schema, term.input, out string error), Is.True, $"{field.field}: {error}");
            Assert.That(mapping.Find(GestureField.Twist), Is.Null, "a sphere does not turn: no twist");
            foreach (TouchPatch patch in TouchScenePatches.All)
            {
                SoundMapping sound = AssetDatabase.LoadAssetAtPath<SoundMapping>(TouchScenePatches.SoundMappingPath(patch));
                Assert.That(sound, Is.Not.Null, $"{patch}: the sound mapping's asset");
                SoundMapping code = TouchScenePatches.MakeSoundMapping(patch);
                Assert.That(EditorJsonUtility.ToJson(sound), Is.EqualTo(EditorJsonUtility.ToJson(code)), $"{patch}: the asset is the code's");
                Object.DestroyImmediate(code);
                Assert.That(PatchOf(patch).IsWavetable, Is.True, $"{patch}: its patch");
            }
        }

        // ------------------------------------------------------------------ the whole path, offline

        /// <summary>One strike of a sphere of the scenes, every field at a middle value but the one asked.</summary>
        private static ChannelTake Strike(System.Action<TakeBuilder.Values> change, float pitch = 69f)
        {
            SurfaceTouchSchema.EnsureRegistered();
            ChannelSchemas.TryGet(SurfaceTouchSchema.Name, out ChannelSchema schema);
            TakeBuilder builder = new(schema);
            builder.Hold(0.1, 0.1, v =>
            {
                v.Set(F.Point, new Vector3(0f, 1f, 0f)).Set(F.Normal, Vector3.up).Set(F.Place, new Vector3(0f, 1f, 0f));
                v.Set(F.Incidence, 0.7f).Set(F.ApproachSpeed, 1.5f).Set(F.GrazeSpeed, 0.3f).Set(F.Mass, 1f)
                    .Set(F.Momentum, 1.5f).Set(F.Impulse, 1.5f).Set(F.Radius, 0.075f).Set(F.Softness, 0.5f)
                    .Set(F.Bounciness, 0.9f).Set(F.Pitch, pitch);
                change(v);
            });
            return builder.Take;
        }

        private static SynthPatch PatchOf(TouchPatch patch) => SynthPatch.FromJson(AssetDatabase.LoadAssetAtPath<TextAsset>(TouchScenePatches.PatchPath(patch)).text);

        private static GestureHarness.Result Play(ChannelTake take, TouchPatch patch)
        {
            GestureMapping mapping = AssetDatabase.LoadAssetAtPath<GestureMapping>(TouchScenePatches.MappingPath);
            SoundMapping sound = AssetDatabase.LoadAssetAtPath<SoundMapping>(TouchScenePatches.SoundMappingPath(patch));
            WavetableSet tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(TouchScenes.FactoryTables);
            Assert.That(mapping, Is.Not.Null);
            Assert.That(sound, Is.Not.Null);
            Assert.That(tables, Is.Not.Null);
            GestureHarness.Result result = GestureHarness.Run(take, mapping, sound, PatchOf(patch), tables, new GestureHarness.Settings { After = 0.8 });
            Assert.That(result.Problems, Is.Empty);
            Assert.That(result.Measures, Has.Count.EqualTo(1), "one note measured");
            return result;
        }

        public enum Relation
        {
            MomentumRaisesTheLevel,
            HardnessShortensTheOnset,
            BrightnessRaisesTheCentroid,
        }

        private static IEnumerable<TestCaseData> PathCases() =>
            from patch in TouchScenePatches.All
            from relation in (Relation[])System.Enum.GetValues(typeof(Relation))
            select new TestCaseData(patch, relation).SetName($"Offline_{patch}_{relation}");

        /// <summary>
        /// §5.8, the whole path offline: three strikes that differ in one quantity, through the
        /// mapping and the patch's sound mapping, rendered and measured. A small hard sphere landing
        /// square is the harder; a small one landing at a graze the brighter.
        /// </summary>
        [Test, TestCaseSource(nameof(PathCases))]
        public void TheWholePathOffline(TouchPatch patch, Relation relation)
        {
            System.Action<TakeBuilder.Values>[] steps = relation switch
            {
                Relation.MomentumRaisesTheLevel => new System.Action<TakeBuilder.Values>[]
                    { v => v.Set(F.Momentum, 0.3f), v => v.Set(F.Momentum, 1.5f), v => v.Set(F.Momentum, 8f) },
                Relation.HardnessShortensTheOnset => new System.Action<TakeBuilder.Values>[]
                {
                    v => v.Set(F.Softness, 1f).Set(F.Incidence, 0.2f).Set(F.Radius, 0.11f),
                    v => v.Set(F.Softness, 0.5f).Set(F.Incidence, 0.6f).Set(F.Radius, 0.075f),
                    v => v.Set(F.Softness, 0f).Set(F.Incidence, 1f).Set(F.Radius, 0.045f),
                },
                _ => new System.Action<TakeBuilder.Values>[]
                {
                    v => v.Set(F.Radius, 0.11f).Set(F.GrazeSpeed, 0f),
                    v => v.Set(F.Radius, 0.075f).Set(F.GrazeSpeed, 0.5f),
                    v => v.Set(F.Radius, 0.045f).Set(F.GrazeSpeed, 2f),
                },
            };
            double[] measured = steps.Select(step =>
            {
                GestureNoteMeasure m = Play(Strike(step), patch).Measures[0];
                return relation switch
                {
                    Relation.MomentumRaisesTheLevel => m.LevelDb,
                    Relation.HardnessShortensTheOnset => m.OnsetMs,
                    _ => m.CentroidHz,
                };
            }).ToArray();
            TestContext.WriteLine($"{patch} {relation}: {string.Join(", ", measured.Select(x => x.ToString("0.###")))}");
            WriteReport($"{patch}\t{relation}\t{string.Join("\t", measured.Select(x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)))}");
            if (relation == Relation.HardnessShortensTheOnset)
                Assert.That(measured, Is.Ordered.Descending, "harder, a shorter onset");
            else
                Assert.That(measured, Is.Ordered.Ascending, relation == Relation.MomentumRaisesTheLevel ? "more momentum, louder" : "smaller and glancing, brighter");
            Assert.That(measured.Distinct().Count(), Is.EqualTo(measured.Length), "each step differs");
        }

        [Test]
        public void TheGestureMapCopiesTheStreamsPitchToTheGestureAndTheNote()
        {
            ChannelTake take = Strike(v => { }, 73.5f);
            GestureHarness.Result result = Play(take, TouchPatch.Chime);
            Assert.That(result.Gestures, Has.Count.EqualTo(1));
            Assert.That(result.Gestures[0][(int)GestureField.Pitch], Is.EqualTo(73.5f).Within(1e-4f), "the gesture's pitch");
            Assert.That(result.Notes, Has.Count.EqualTo(1));
            Assert.That(result.Notes[0].Pitch, Is.EqualTo(73.5f).Within(1e-4f), "the note's pitch");
        }

        private static void WriteReport(string line)
        {
            const string file = "Temp/ReactiveGeometryScenes/touch_offline.tsv";
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.AppendAllLines(file, new[] { line });
        }

        // ------------------------------------------------------------------ the scenes

        [Test, TestCaseSource(nameof(SoundScenes))]
        public void ASceneThatSoundsHasItsPartsInPlace(DemoScene demo)
        {
            if (!File.Exists(demo.AssetPath))
                Assert.Ignore($"{demo.AssetPath} does not exist.");
            if (SceneManager.GetSceneByPath(demo.AssetPath).isLoaded)
                Assert.Ignore($"{demo.AssetPath} is open in the Editor: open another scene first.");
            Scene scene = default;
            try
            {
                scene = EditorSceneManager.OpenScene(demo.AssetPath, OpenSceneMode.Additive);
                GameObject[] objects = scene.GetRootGameObjects();
                T[] All<T>() where T : Component => objects.SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();

                SurfaceTouchSource[] sources = All<SurfaceTouchSource>();
                Assert.That(sources, Has.Length.EqualTo(demo.Hosts.Count), "a touch source per membrane");
                foreach (SurfaceTouchSource source in sources)
                {
                    Assert.That(source.Surface, Is.Not.Null, $"{source.name}: its surface");
                    Assert.That(source.Pitch, Is.Not.Null, $"{source.name}: its pitch source");
                    Assert.That(source.Pitch.Problem, Is.Null, $"{source.name}: pitch problem");
                    Assert.That(source.Pitch.Scale.Length, Is.GreaterThan(0), $"{source.name}: a scale");
                }
                foreach (TouchScaleFromPitchSet adapter in All<TouchScaleFromPitchSet>())
                    Assert.That(adapter.Problem, Is.Null, $"{adapter.name}: adapter problem");

                ControlChannelHub[] hubs = All<ControlChannelHub>();
                Assert.That(hubs, Has.Length.EqualTo(1), "one hub");
                ControlChannelHub hub = hubs[0];
                foreach (SurfaceTouchSource source in sources)
                {
                    Assert.That(hub.TryGetChannel(source.ChannelName, out ControlChannel touches), Is.True, source.ChannelName);
                    Assert.That(touches.Schema.Name, Is.EqualTo(SurfaceTouchSchema.Name));
                    Assert.That(touches.MaximumCapacity, Is.EqualTo(TouchScenes.TouchStreams), $"{source.ChannelName}: streams");
                }
                GestureMap[] maps = All<GestureMap>();
                VoicePlayer[] voices = All<VoicePlayer>();
                Assert.That(maps, Has.Length.EqualTo(sources.Length), "a gesture map per source");
                Assert.That(voices, Has.Length.EqualTo(sources.Length), "voices per source");
                foreach (GestureMap map in maps)
                {
                    Assert.That(map.Mapping, Is.Not.Null, $"{map.name}: its mapping");
                    Assert.That(map.Mapping.InputSchema, Is.EqualTo(SurfaceTouchSchema.Name));
                }
                foreach (VoicePlayer voice in voices)
                {
                    Assert.That(voice.Problems, Is.Empty, $"{voice.name}: problems");
                    Assert.That(hub.TryGetChannel(voice.ChannelName, out ControlChannel played), Is.True, voice.ChannelName);
                    SoundMap sound = All<SoundMap>().Single(m => m.Output == voice.ChannelName);
                    Assert.That(sound.Mapping, Is.Not.Null, $"{voice.name}: its sound mapping");
                    Assert.That(sound.Problems, Is.Empty, $"{sound.name}: problems");
                    Assert.That(hub.TryGetChannel(sound.Input, out ControlChannel gestures), Is.True, sound.Input);
                    Assert.That(gestures.Schema.Name, Is.EqualTo(GestureSchema.Name));
                    Assert.That(played.MaximumCapacity, Is.EqualTo(gestures.MaximumCapacity));
                    Assert.That(gestures.MaximumCapacity, Is.EqualTo(TouchScenes.GestureStreams), "as many gestures as voices");
                    Assert.That(gestures.WhenFull, Is.EqualTo(ChannelFullPolicy.StealOldest));
                    Assert.That(voice.Synth, Is.Not.Null, $"{voice.name}: its instrument");
                }
                Assert.That(hub.Problems, Is.Empty, "the hub's problems");
                Assert.That(All<AudioListener>(), Has.Length.EqualTo(1), "one listener");
                Assert.That(All<Collider>(), Is.Empty, "colliders");
                Assert.That(All<Rigidbody>(), Is.Empty, "rigidbodies");
            }
            finally
            {
                if (scene.IsValid())
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
