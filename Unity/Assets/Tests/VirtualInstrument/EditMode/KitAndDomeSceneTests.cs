using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.VirtualInstrument.Demos;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using B = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase2Builder;
using P1 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase1Builder;
using T = Sonosthesia.VirtualInstrument.SceneTests.PitchedLayoutSceneTests;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// Scenes 3 and 4 of Phase 2 (plan M11, M12, §5.13): what the builder made; the dome stepped
    /// with its scripted finger; scene 3 played, its mallets falling on the kit and the marimba;
    /// scene 4 played while its layout is changed (the arrangement, the pitch set, the range),
    /// with no object leaked and its frames between changes measured for allocation.
    /// </summary>
    public sealed class KitAndDomeSceneTests
    {
        private static List<PitchedElement> Elements(PitchedLayout layout)
        {
            List<PitchedElement> elements = new();
            layout.GetElements(elements);
            return elements;
        }

        // ------------------------------------------------------------------ as built

        [Test]
        public void TheKitAndBarsAreBuiltAsTheBuilderSays()
        {
            Scene scene = T.OpenSingle(B.ScenePath(B.KitAndBarsScene));
            ControlChannelHub hub = T.All<ControlChannelHub>(scene).Single();
            var rows = hub.Declarations.ToDictionary(d => d.name);
            Assert.That(rows[B.Strikes].schema, Is.EqualTo(ChannelSchemas.PitchedCollisionName), "added by the layouts");
            Assert.That(rows.ContainsKey(B.Touches), Is.False, "no touch channel: both layouts are struck");

            PitchedLayout kit = T.Layout(scene, B.KitLayout), marimba = T.Layout(scene, B.MarimbaLayout);
            NameTable drums = NameTable.GeneralMidiPercussion();
            foreach (PitchedLayout layout in new[] { kit, marimba })
            {
                Assert.That(layout.NeedsRebuild, Is.False, layout.name);
                layout.Solve();
                Assert.That(layout.Problems, Is.Empty, layout.name);
                List<string> channelProblems = new();
                layout.CheckChannels(hub, channelProblems);
                Assert.That(channelProblems, Is.Empty, layout.name);
                foreach (PitchedElement e in Elements(layout))
                {
                    Assert.That(e.GetComponent<CollisionChannelSource>().ChannelName, Is.EqualTo(B.Strikes), e.name);
                    Assert.That(e.GetComponent<CollisionChannelSource>().enabled, Is.True, e.name);
                    Assert.That(e.GetComponent<TouchSource>(), Is.Null, e.name);
                }
            }

            List<PitchedElement> pieces = Elements(kit);
            Assert.That(pieces.Select(p => p.Label), Is.EquivalentTo(new[] { "Kick", "Snare", "Hi-Hat", "High Tom", "Mid Tom", "Floor Tom", "Crash", "Ride" }));
            foreach (PitchedElement piece in pieces)
            {
                Assert.That(drums.TryGet(piece.Label, out double note), Is.True, piece.Label);
                Assert.That(piece.GetComponent<ContactPitch>().Pitch, Is.EqualTo((float)note), $"{piece.Label}: its General MIDI drum");
                bool cymbal = piece.Template == "cymbal";
                Assert.That(piece.Class, Is.EqualTo(cymbal ? 1 : 0), piece.Label);
                Assert.That(piece.GetComponent<MeshCollider>(), Is.Not.Null, $"{piece.Label}: a drum head's collider is its mesh, not a capsule");
                Assert.That(piece.GetComponent<CapsuleCollider>(), Is.Null, piece.Label);
            }
            Assert.That(B.Groove.All(g => pieces.Any(p => p.Label == g)), Is.True, "every piece of the groove is on the kit");

            List<PitchedElement> bars = Elements(marimba).OrderBy(b => b.Pitch).ToList();
            Assert.That(bars.Count, Is.EqualTo(15));
            for (int i = 1; i < bars.Count; i++)
                Assert.That(bars[i].GetComponent<Collider>().bounds.size.z, Is.LessThan(bars[i - 1].GetComponent<Collider>().bounds.size.z), $"bar {i} shorter than the one below");

            Rigidbody[] mallets = T.All<Rigidbody>(scene).ToArray();
            Assert.That(mallets.Length, Is.EqualTo(B.Mallets));
            foreach (Rigidbody m in mallets)
            {
                Assert.That(m.GetComponent<InteractionEndpoint>(), Is.Not.Null);
                Assert.That(m.GetComponent<ContactProfile>().Mass, Is.EqualTo(B.MalletMass));
            }
            Assert.That(T.All<SceneBounceThreshold>(scene).Single().Threshold, Is.EqualTo(P1.BounceThreshold));
            GestureMap map = T.All<GestureMap>(scene).Single();
            Assert.That(map.Input, Is.EqualTo(B.Strikes));
            Assert.That(AssetDatabase.GetAssetPath(map.Mapping), Is.EqualTo(P1.CollisionMappingPath));
            Assert.That(T.All<LayoutDropper>(scene).Single(), Is.Not.Null);
            Assert.That(scene.isDirty, Is.False);
        }

        [Test]
        public void TheDomeIsBuiltAsTheBuilderSays()
        {
            Scene scene = T.OpenSingle(B.ScenePath(B.DomeAndGridScene));
            ControlChannelHub hub = T.All<ControlChannelHub>(scene).Single();
            Assert.That(hub.Declarations.Single(d => d.name == B.Touches).schema, Is.EqualTo(ChannelSchemas.PitchedTouchName));
            PitchedLayout pads = T.Layout(scene, B.DomeLayout);
            Assert.That(pads.Definition.arrangement, Is.EqualTo(ArrangementKind.Dome));
            Assert.That(pads.NeedsRebuild, Is.False);
            pads.Solve();
            Assert.That(pads.Problems, Is.Empty);
            Assert.That(pads.PitchSet.Tuning.Size, Is.EqualTo(5), "slendro");
            List<PitchedElement> elements = Elements(pads);
            Assert.That(elements.Count, Is.EqualTo(15));
            Vector3 centre = pads.transform.position;
            foreach (PitchedElement e in elements)
            {
                Assert.That(Vector3.Distance(e.transform.position, centre), Is.EqualTo(pads.Definition.dome.radius).Within(1e-3f), e.name);
                Assert.That(Vector3.Dot(e.transform.up, (centre - e.transform.position).normalized), Is.GreaterThan(0.99f), $"{e.name} faces the centre");
            }
            LayoutSwitcher switcher = T.All<LayoutSwitcher>(scene).Single();
            Assert.That(switcher.Layout, Is.EqualTo(pads));
            Assert.That(switcher.Arrangement, Is.EqualTo(ArrangementKind.Dome));
            Assert.That(scene.isDirty, Is.False);
        }

        // ------------------------------------------------------------------ stepped

        [Test]
        public void SteppedTheDomeIsPlayedUpAndDownEachPadPressedAlongItsOwnUp()
        {
            Scene scene = T.OpenSingle(B.ScenePath(B.DomeAndGridScene));
            // The switcher runs in Play Mode only; stepped, the layout stays a dome.
            PitchedLayout pads = T.Layout(scene, B.DomeLayout);
            float[] up = Elements(pads).Select(e => e.Pitch).OrderBy(p => p).ToArray();
            float[] expected = up.Concat(up.Reverse().Skip(1)).ToArray();
            float each = LayoutPlayer.Descend + B.DomeHold + LayoutPlayer.Rise + 0.08f;
            var (touches, gestures) = T.Step(scene, LayoutPlayer.LeadIn + expected.Length * each + 0.3f);
            Assert.That(touches.Take(expected.Length), Is.EqualTo(expected), "one touch per press, at the pad's pitch, wherever the pad faces");
            Assert.That(gestures.Take(expected.Length), Is.EqualTo(expected));
        }

        // ------------------------------------------------------------------ the layout's code has no frame of its own

        [Test]
        public void TheLayoutAndItsElementsHaveNoUpdate()
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (System.Type type in new[] { typeof(PitchedLayout), typeof(PitchedElement) })
                foreach (string message in new[] { "Update", "LateUpdate", "FixedUpdate", "OnGUI" })
                    Assert.That(type.GetMethod(message, all), Is.Null, $"{type.Name}.{message}: a layout costs nothing in a frame where it did not change");
        }

        // ------------------------------------------------------------------ played

        private sealed class Recorded : IChannelListener
        {
            public readonly List<float> Pitches = new();
            public readonly List<float> Times = new();
            public int Offset;
            void IChannelListener.OnBegin(ControlChannel channel, int strand)
            {
                Pitches.Add(channel.Values(strand)[Offset]);
                Times.Add(Time.timeSinceLevelLoad);
            }
            void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
            void IChannelListener.OnFree(ControlChannel channel, int strand) { }
            void IChannelListener.OnStepped(ControlChannel channel) { }
        }

        private static IEnumerator Capture(string path, System.Action<bool> done)
        {
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(path));
            for (int f = 0; f < 30 && !File.Exists(path); f++) yield return null;
            done(File.Exists(path));
        }

        [UnityTest]
        public IEnumerator TheKitAndBarsPlayForTwelveSeconds()
        {
            const float seconds = 12f;
            T.OpenSingle(B.ScenePath(B.KitAndBarsScene));
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            LayoutDropper dropper = Object.FindAnyObjectByType<LayoutDropper>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            PitchedLayout kit = Object.FindObjectsByType<PitchedLayout>().Single(l => l.name == B.KitLayout);
            PitchedLayout marimba = Object.FindObjectsByType<PitchedLayout>().Single(l => l.name == B.MarimbaLayout);
            yield return null;
            Assert.That(hub.TryGetChannel(B.Strikes, out ControlChannel strikes), Is.True);
            Assert.That(hub.TryGetChannel(B.Gestures, out ControlChannel gestures), Is.True);
            Assert.That(strikes.Schema.TryGetHandle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float, out ChannelFieldHandle pitch), Is.True);
            Recorded struck = new() { Offset = pitch.Offset }, played = new() { Offset = (int)GestureField.Pitch };
            strikes.AddListener(struck);
            gestures.AddListener(played);
            Directory.CreateDirectory(T.Folder);
            string capture = $"{T.Folder}/{B.KitAndBarsScene}.png";
            bool captured = false;
            float start = Time.realtimeSinceStartup;
            List<string> dropLog = new();
            List<float> dropped = new();
            int dropsSeen = 0;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                if (dropper.Drops != dropsSeen)
                {
                    dropsSeen = dropper.Drops;
                    dropLog.Add($"{Time.timeSinceLevelLoad:0.00}:{dropper.Last.Pitch:0}");
                    dropped.Add(dropper.Last.Pitch);
                }
                if (!captured && Time.realtimeSinceStartup - start > 3f && dropper.Last != null)
                {
                    bool done = false;
                    yield return Capture(capture, ok => done = ok);
                    captured = done;
                }
                yield return null;
            }
            strikes.RemoveListener(struck);
            gestures.RemoveListener(played);
            long notes = voices.VoicesBegun, notPlayed = voices.VoicesNotPlayed;
            int drops = dropper.Drops;
            var problems = map.Problems.Concat(Object.FindAnyObjectByType<SoundMap>().Problems).Concat(voices.Problems).ToList();
            float[] kitPitches = B.Groove.Select(g => Elements(kit).First(p => p.Label == g).Pitch).ToArray();
            HashSet<float> allowed = new(Elements(kit).Concat(Elements(marimba)).Select(e => e.Pitch));
            HashSet<float> marimbaPitches = new(Elements(marimba).Select(e => e.Pitch));
            yield return new ExitPlayMode();

            string text = $"{B.KitAndBarsScene}, played {seconds:0} s: {drops} mallets dropped, {struck.Pitches.Count} strikes, {played.Pitches.Count} gestures, {notes} notes begun, {notPlayed} not played; " +
                          $"pitches struck in order {string.Join(" ", struck.Pitches.Select(p => p.ToString("0.##")))}; problems: {(problems.Count == 0 ? "none" : string.Join("; ", problems))}";
            File.WriteAllText($"{T.Folder}/{B.KitAndBarsScene}.txt", text + "\ndrops " + string.Join(" ", dropLog) + "\nstrikes " +
                string.Join(" ", struck.Pitches.Select((p, i) => $"{struck.Times[i]:0.00}:{p:0}")));
            TestContext.WriteLine(text);
            Assert.That(problems, Is.Empty);
            Assert.That(captured, Is.True, "the capture");
            Assert.That(notPlayed, Is.Zero);
            Assert.That(struck.Pitches.All(allowed.Contains), Is.True, "every strike at the pitch of an element");
            Assert.That(played.Pitches.All(allowed.Contains), Is.True, "and every gesture");
            Assert.That(struck.Pitches.Take(kitPitches.Length), Is.EqualTo(kitPitches), "the kit struck in the order of the groove, once a drop");
            Assert.That(struck.Pitches.Count, Is.InRange(drops - 1, drops), "one strike for each mallet dropped (the last may still be falling)");
            Assert.That(struck.Pitches, Is.EqualTo(dropped.Take(struck.Pitches.Count)), "each at the pitch of the element it fell on: no strike on a neighbour");
            Assert.That(notes, Is.EqualTo(struck.Pitches.Count), "and a note for each");
            Assert.That(struck.Pitches.Any(marimbaPitches.Contains), Is.True, "the marimba is reached");
        }

        /// <summary>
        /// Plan M12 (§5.11, one way in): while scene 4 plays, its layout is changed through
        /// <see cref="PitchedLayout.Change"/>, as its switcher does: the arrangement, the pitch set,
        /// the range. After each change the layout's objects are its slots, no more and no fewer,
        /// each with its slot's pitch; no object is left behind; and every touch carries the pitch
        /// of an element as the layout was when it began. In the frames between changes, with the
        /// overlay off, allocation is measured.
        /// </summary>
        [UnityTest]
        public IEnumerator M12_TheDomeIsChangedWhileItPlaysAndNothingLeaks()
        {
            const int framesBetween = 90;
            T.OpenSingle(B.ScenePath(B.DomeAndGridScene));
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            LayoutSwitcher switcher = Object.FindAnyObjectByType<LayoutSwitcher>();
            LayoutPlayer player = Object.FindAnyObjectByType<LayoutPlayer>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            PitchedLayout pads = switcher.Layout;
            switcher.Automatic = false;
            // The scene as it opens, with its overlay, once the finger has begun.
            Directory.CreateDirectory(T.Folder);
            float begun = Time.realtimeSinceStartup;
            while (player.Current == null && Time.realtimeSinceStartup - begun < 4f) yield return null;
            for (int f = 0; f < 20; f++) yield return null;
            bool capturedDome = false, capturedGrid = false;
            yield return Capture($"{T.Folder}/{B.DomeAndGridScene}.png", ok => capturedDome = ok);
            Object.FindAnyObjectByType<GestureOverlay>().enabled = false;
            yield return null;
            Assert.That(hub.TryGetChannel(B.Touches, out ControlChannel touches), Is.True);
            Assert.That(touches.Schema.TryGetHandle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float, out ChannelFieldHandle pitch), Is.True);
            Recorded touched = new() { Offset = pitch.Offset };
            touches.AddListener(touched);
            // An element made while the scene plays must bind to the layout's channel, not to its source's default.
            List<string> errors = new();
            void Logged(string message, string stack, LogType type)
            {
                if (type is LogType.Error or LogType.Warning && message.Contains("Channel")) errors.Add(message);
            }
            Application.logMessageReceived += Logged;

            int Objects() => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Length;
            int others = Objects() - Elements(pads).Count;
            HashSet<float> everPlayable = new(Elements(pads).Select(e => e.Pitch));
            List<string> log = new();
            List<long> frameBytes = new();
            int allocatingFrames = 0, measuredFrames = 0;
            using ProfilerRecorder gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

            // The changes, in turn: each arrangement, then the pitch sets, then the ranges, then a mix.
            List<(string what, System.Action change)> changes = new()
            {
                ("spiral", () => switcher.SetArrangement(1)),
                ("ring", () => switcher.SetArrangement(2)),
                ("pelog bem", () => switcher.SetPitches(1)),
                ("20 steps", () => switcher.SetRange(1)),
                ("grid", () => switcher.SetArrangement(3)),
                ("pelog barang", () => switcher.SetPitches(2)),
                ("dome", () => switcher.SetArrangement(0)),
                ("10 steps", () => switcher.SetRange(2)),
                ("12 equal", () => switcher.SetPitches(3)),
                ("slendro, 15 steps", () => { switcher.SetPitches(0); switcher.SetRange(0); }),
            };
            foreach ((string what, System.Action change) in changes)
            {
                change();
                yield return null;
                yield return null;
                List<PitchedElement> elements = Elements(pads);
                foreach (PitchedElement e in elements) everPlayable.Add(e.Pitch);
                int slots = pads.Slots.Count;
                bool pitchesMatch = pads.Slots.All(s => pads.ElementOf(s.Id) != null &&
                                                       Mathf.Abs(pads.ElementOf(s.Id).GetComponent<ContactPitch>().Pitch - ContactPitch.Clamp(s.Pitch)) < 1e-4f);
                int objects = Objects();
                log.Add($"{what}: {pads.Definition.arrangement}, {elements.Count} elements for {slots} slots, {objects - others - elements.Count} objects left over, pitches {(pitchesMatch ? "match" : "DIFFER")}");
                Assert.That(pads.Problems, Is.Empty, what);
                Assert.That(elements.Count, Is.EqualTo(slots), $"{what}: an object per slot");
                Assert.That(pads.transform.childCount, Is.EqualTo(slots), $"{what}: no other child");
                Assert.That(pitchesMatch, Is.True, $"{what}: each object at its slot's pitch");
                Assert.That(objects, Is.EqualTo(others + elements.Count), $"{what}: no object leaked");
                if (what == "grid") yield return Capture($"{T.Folder}/{B.DomeAndGridScene} - grid.png", ok => capturedGrid = ok);

                // Frames between changes: the player plays on; the layout does nothing.
                for (int f = 0; f < 10; f++) yield return null;
                for (int f = 0; f < framesBetween; f++)
                {
                    yield return null;
                    long bytes = gc.LastValue;
                    measuredFrames++;
                    if (bytes > 0)
                    {
                        allocatingFrames++;
                        frameBytes.Add(bytes);
                    }
                }
            }
            touches.RemoveListener(touched);
            Application.logMessageReceived -= Logged;
            long notes = voices.VoicesBegun, notPlayed = voices.VoicesNotPlayed;
            int presses = player.Presses;
            var problems = map.Problems.Concat(Object.FindAnyObjectByType<SoundMap>().Problems).Concat(voices.Problems).ToList();
            problems.AddRange(errors.Select(e => "logged: " + e));

            // The baseline: the same frames with the whole scene switched off, the Editor alone.
            pads.transform.root.gameObject.SetActive(false);
            int baselineAllocating = 0;
            List<long> baselineBytes = new();
            for (int f = 0; f < 10; f++) yield return null;
            for (int f = 0; f < framesBetween * 3; f++)
            {
                yield return null;
                long bytes = gc.LastValue;
                if (bytes > 0)
                {
                    baselineAllocating++;
                    baselineBytes.Add(bytes);
                }
            }
            static double Median(List<long> values) => values.Count == 0 ? 0 : values.OrderBy(v => v).ElementAt(values.Count / 2);
            yield return new ExitPlayMode();

            StringBuilder report = new();
            report.AppendLine($"M12: {B.DomeAndGridScene} changed {changes.Count} times while it played (overlay off)");
            foreach (string line in log) report.AppendLine("  " + line);
            report.AppendLine($"  {presses} pads pressed by the script, {touched.Pitches.Count} touches, {notes} notes begun, {notPlayed} not played; problems: {(problems.Count == 0 ? "none" : string.Join("; ", problems))}");
            report.AppendLine($"  allocation in the {measuredFrames} frames between changes: {allocatingFrames} frames allocated, " +
                              $"{(frameBytes.Count == 0 ? "0 bytes" : $"{frameBytes.Sum()} bytes in all, median {Median(frameBytes):0} a frame, at most {frameBytes.Max()} in one")}");
            report.AppendLine($"  the baseline, the scene switched off, {framesBetween * 3} frames: {baselineAllocating} frames allocated, " +
                              $"{(baselineBytes.Count == 0 ? "0 bytes" : $"{baselineBytes.Sum()} bytes in all, median {Median(baselineBytes):0} a frame, at most {baselineBytes.Max()} in one")}");
            Directory.CreateDirectory(T.Folder);
            File.WriteAllText($"{T.Folder}/P2-M12.txt", report.ToString());
            TestContext.WriteLine(report.ToString());
            Assert.That(problems, Is.Empty);
            Assert.That(capturedDome && capturedGrid, Is.True, "the captures");
            Assert.That(notPlayed, Is.Zero);
            Assert.That(touched.Pitches.All(everPlayable.Contains), Is.True, "every touch at the pitch of an element as the layout was");
            Assert.That(notes, Is.GreaterThan(10), "the player played on through the changes");
        }

        // ------------------------------------------------------------------ the Scene view

        /// <summary>The Scene view of scenes 3 and 4 with a layout selected and the tool active, captured (rule 11).</summary>
        [UnityTest]
        public IEnumerator TheSceneViewOfTheKitAndTheDomeIsCaptured()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            Directory.CreateDirectory(T.Folder);
            foreach ((string scene, string layout, LayoutLabelMode mode) in new[]
                     {
                         (B.KitAndBarsScene, B.KitLayout, LayoutLabelMode.Degree),
                         (B.DomeAndGridScene, B.DomeLayout, LayoutLabelMode.Degree),
                     })
            {
                Scene opened = T.OpenSingle(B.ScenePath(scene));
                PitchedLayout chosen = T.Layout(opened, layout);
                PitchedLayoutSceneView.Mode = mode;
                Selection.activeGameObject = chosen.gameObject;
                yield return T.ActivateTool();
                view.Focus();
                T.FrameNow(view, chosen.gameObject);
                yield return T.Repaint(view, 10);
                yield return T.CaptureSceneView(view, chosen, $"{T.Folder}/{scene} - Scene view.png");
                Assert.That(opened.isDirty, Is.False, $"{scene}: selecting and the tool leave it clean");
            }
            Selection.activeObject = null;
            ToolManager.RestorePreviousPersistentTool();
            PitchedLayoutSceneView.Mode = LayoutLabelMode.Degree;
        }
    }
}
