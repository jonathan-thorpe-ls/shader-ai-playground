using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR;
using Sonosthesia.XR.Instrument;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Tests;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XR.UI;
using Sonosthesia.XRInteraction.Demos;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.XRInteraction.SceneTests
{
    /// <summary>
    /// <c>3 Tune An Instrument</c>: a harp and a keyboard tuned from the panel by a script that moves
    /// simulated controllers. Presses on the panel need Unity to have the focus: without it those
    /// tests are inconclusive.
    /// </summary>
    public sealed class TuneAnInstrumentTests : SceneFixture
    {
        protected override string ScenePath => "Assets/Scenes/XRInteraction/Phase1/3 Tune An Instrument.unity";

        private static LayoutEditing Find(string name) => Object.FindObjectsByType<LayoutEditing>().Single(e => e.name == name);
        private static VoicePlayer VoicesOf(LayoutEditing instrument) => Object.FindObjectsByType<VoicePlayer>().Single(v => v.name == instrument.name + " Sound");
        private static string StateOf(LayoutEditing instrument) => $"{instrument.transform.position:F4} {instrument.Layout.Definition.ToJson()}";

        private static IEnumerator Wait(float seconds)
        {
            for (int i = 0; i < seconds * 72f; i++) yield return null;
        }

        /// <summary>The pitches of an instrument's notes in the order they begin.</summary>
        private sealed class Heard : IChannelListener
        {
            public readonly List<float> Pitches = new();
            private static readonly ChannelFieldHandle Pitch = GestureSchema.Schema.GetHandle("pitch");
            public void OnBegin(ControlChannel channel, int strand) => Pitches.Add(channel.View(strand).GetFloat(Pitch));
            public void OnCapacityChanged(ControlChannel channel, int capacity) { }
            public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            public void OnFree(ControlChannel channel, int strand) { }
            public void OnStepped(ControlChannel channel) { }
        }

        private static float[] PitchesOf(LayoutEditing instrument) => instrument.Layout.Slots.Select(s => s.Pitch).ToArray();

        private static void Same(IReadOnlyList<float> expected, IReadOnlyList<float> heard, string what)
        {
            Assert.AreEqual(expected.Count, heard.Count, $"{what}: {string.Join(" ", heard)}");
            for (int i = 0; i < expected.Count; i++) Assert.AreEqual(expected[i], heard[i], 0.01f, $"{what}, note {i}");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TheHarpAndTheKeyboardAreTunedPlayedAndPutBack()
        {
            yield return Load();
            yield return null;
            SimulationDirector director = Object.FindAnyObjectByType<SimulationDirector>();
            XRWorkspace workspace = Object.FindAnyObjectByType<XRWorkspace>();
            LayoutEditing harp = Find("Raga Harp"), keyboard = Find("Keyboard");
            VoicePlayer strings = VoicesOf(harp), glass = VoicesOf(keyboard);
            CollectionAssert.IsEmpty(strings.Problems);
            CollectionAssert.IsEmpty(glass.Problems);
            Heard harpHeard = new(), keysHeard = new();
            strings.Channel.AddListener(harpHeard);
            glass.Channel.AddListener(keysHeard);
            string harpBefore = StateOf(harp), keysBefore = StateOf(keyboard);
            float[] yaman = PitchesOf(harp);

            yield return EditorFocus.Take();
            director.HeedsPeople = false;
            director.Begin();
            string last = "";
            List<string> steps = new();
            float[] todi = null, tuned = null;
            bool done = false;
            for (int frame = 0; frame < 72 * 140 && !done; frame++)
            {
                yield return null;
                Assert.IsTrue(director.IsShowing, "The show was interrupted.");
                if (!Application.isFocused) Assert.Inconclusive("Unity lost the focus while the panel was pressed: another window came in front.");
                if (workspace.History.NextUndo != null && workspace.History.Count > steps.Count) steps.Add(workspace.History.NextUndo.Name);
                if (director.Show.Now == last) continue;
                if (last != "") Capture($"{steps.Count} {last}");
                last = director.Show.Now;
                if (last.StartsWith("Raga Todi")) todi = PitchesOf(harp);
                if (last.StartsWith("Five keys")) tuned = PitchesOf(keyboard);
                done = last == "As it was";
            }
            Assert.IsTrue(done, "It did not go round. " + string.Join(", ", steps));
            Debug.Log("TUNE steps: " + string.Join(" | ", steps));
            Assert.AreEqual(5, steps.Count, string.Join(", ", steps));
            Assert.AreEqual("Raga Harp: Todi (Miyan ki Todi) (22 shruti)", steps[0]);
            StringAssert.StartsWith("Raga Harp: bend", steps[1]);
            Assert.AreEqual("Keyboard: Just 12 of the 5-limit", steps[2]);
            Assert.AreEqual("Keyboard: root C#4", steps[3]);
            Assert.AreEqual("Keyboard: root D4", steps[4]);

            CollectionAssert.AreNotEqual(yaman, todi);
            Same(yaman.Concat(todi).ToArray(), harpHeard.Pitches, "The harp, a note a string, in one raga and then the other");
            Same(new[] { 0, 2, 4, 7, 9 }.Select(i => tuned[i]).ToArray(), keysHeard.Pitches, "The keyboard, in its new tuning");
            Assert.AreEqual(62f, tuned[0], 0.01f);
            Assert.AreEqual(harpBefore, StateOf(harp), "All of it was undone.");
            Assert.AreEqual(keysBefore, StateOf(keyboard));
            Assert.IsNull(workspace.History.NextUndo);
            strings.Channel.RemoveListener(harpHeard);
            glass.Channel.RemoveListener(keysHeard);
        }

        /// <summary>Somebody works in another window while the scene plays: the panel takes no press, and the show says so and ends as it began.</summary>
        [UnityTest, Timeout(300000), Explicit("It puts the Finder in front of the Editor.")]
        public IEnumerator WithoutTheFocusTheShowGoesRoundAndSaysSo()
        {
            yield return Load();
            yield return null;
            SimulationDirector director = Object.FindAnyObjectByType<SimulationDirector>();
            LayoutEditing harp = Find("Raga Harp"), keyboard = Find("Keyboard");
            string harpBefore = StateOf(harp), keysBefore = StateOf(keyboard);
            yield return EditorFocus.Send(false);
            yield return EditorFocus.Send(true);
            if (Application.isFocused) Assert.Inconclusive("Unity kept the focus.");
            director.HeedsPeople = false;
            director.Begin();
            bool said = false;
            for (int frame = 0; frame < 72 * 140 && director.Show.Now != "As it was"; frame++)
            {
                yield return null;
                said |= director.Show.Now.StartsWith("Click the Game view");
            }
            Assert.IsFalse(Application.isFocused, "Somebody came back to Unity meanwhile.");
            Assert.AreEqual("As it was", director.Show.Now);
            Assert.IsTrue(said);
            Assert.AreEqual(harpBefore, StateOf(harp));
            Assert.AreEqual(keysBefore, StateOf(keyboard));
        }

        /// <summary>A person looks straight ahead with the simulator: the panel and both instruments must be there.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator WithTheSimulatorAllOfItIsInView()
        {
            yield return Load();
            Object.FindAnyObjectByType<SimulationDirector>().IdleSeconds = 1000f;
            yield return Wait(1.25f);
            Camera camera = Object.FindAnyObjectByType<XROrigin>().Camera;
            XRPanel panel = Object.FindAnyObjectByType<XRPanel>();
            foreach (Transform thing in new[] { Find("Raga Harp").transform, Find("Keyboard").transform, panel.transform })
            {
                Vector3 seen = camera.WorldToViewportPoint(thing.position);
                Assert.IsTrue(seen.z > 0f && seen.y is > 0.05f and < 1f && seen.x is > 0f and < 1f, $"{thing.name}: {seen}");
            }
            CaptureSimulator("Start");
            yield return Wait(0.1f);
        }

        /// <summary>
        /// As a person at a desk works it, on the Toolkit's simulator: the ray goes where the mouse
        /// points, a click or T presses the panel, T selects an instrument, and 1 brings the panel.
        /// </summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator ThePanelIsWorkedWithTheMouseAndTheKeys()
        {
            yield return Load();
            Object.FindAnyObjectByType<SimulationDirector>().IdleSeconds = 1000f;
            XRWorkspace workspace = XRWorkspace.Of(SceneManager.GetActiveScene());
            XRPanel panel = Object.FindAnyObjectByType<XRPanel>();
            InstrumentPage page = panel.GetComponent<InstrumentPage>();
            XRRigHand right = Object.FindObjectsByType<XRRigHand>().Single(h => h.Side == XRSide.Right);
            Camera head = Object.FindAnyObjectByType<XROrigin>().Camera;
            yield return EditorFocus.Take();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("A User's Keyboard");
            // Of two mice the one further from the corner counts: the machine's own waits there meanwhile.
            List<Mouse> others = InputSystem.devices.OfType<Mouse>().Where(m => m.enabled).ToList();
            foreach (Mouse other in others)
            {
                InputState.Change(other.position, Vector2.zero, InputUpdateType.Dynamic);
                InputSystem.DisableDevice(other);
            }
            Mouse mouse = InputSystem.AddDevice<Mouse>("A User's Mouse");
            try
            {
                keyboard.MakeCurrent();
                mouse.MakeCurrent();
                Vector2 at = default;
                IEnumerator Hold(int frames, bool click, params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                    for (int i = 0; i < frames; i++)
                    {
                        InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(MouseButton.Left, click));
                        yield return null;
                    }
                }
                IEnumerator PointAt(Vector3 place)
                {
                    at = head.WorldToScreenPoint(place);
                    yield return Hold(15, false);
                }
                // The simulator spends its first second on nothing.
                yield return Hold(90, false);
                yield return Hold(4, false, Key.RightBracket);
                yield return Hold(4, false);
                Assert.IsTrue(right.IsPresent);

                yield return PointAt(panel.PlaceOf(panel.View.Edit));
                CaptureSimulator("Aimed");
                yield return Hold(6, true);
                yield return Hold(6, false);
                if (!Application.isFocused) Assert.Inconclusive("Unity lost the focus: another window came in front.");
                Assert.AreEqual(XRMode.Edit, workspace.Mode, "A click on Edit.");

                // Anywhere else a click is the grip, for as long as it is down.
                Vector3 stood = panel.transform.position;
                yield return PointAt(panel.Grip.transform.position);
                yield return Hold(6, true);
                Assert.IsTrue(panel.Grip.IsHeld, "A click on the bar holds it.");
                at += new Vector2(0f, 40f);
                yield return Hold(20, true);
                yield return Hold(6, false);
                Assert.IsFalse(panel.Grip.IsHeld);
                Assert.Greater(panel.transform.position.y, stood.y + 0.02f, "The mouse carried it.");
                Assert.AreEqual(XRMode.Edit, workspace.Mode);
                yield return PointAt(panel.PlaceOf(panel.View.Perform));
                yield return Hold(6, false, Key.T);
                yield return Hold(6, false);
                Assert.AreEqual(XRMode.Perform, workspace.Mode, "T on Perform.");

                LayoutEditing harp = Find("Raga Harp");
                yield return PointAt(harp.transform.TransformPoint(harp.Layout.Slots[4].Position));
                yield return Hold(6, false, Key.T);
                yield return Hold(6, false);
                Assert.AreSame(harp.GetComponent<Selectable>(), workspace.Selected, "T on the harp.");
                yield return PointAt(panel.PlaceOf(page.Root.Up));
                yield return Hold(6, true);
                yield return Hold(6, false);
                Assert.AreEqual("C#4", page.Root.Value, "A click on the root.");
                Assert.AreSame(harp.GetComponent<Selectable>(), workspace.Selected);
                yield return Hold(4, false, Key.U);
                yield return Hold(4, false);
                Assert.AreEqual("C4", page.Root.Value, "U.");

                Vector3 before = panel.transform.position;
                yield return Hold(4, false, Key.Digit1);
                yield return Hold(8, false);
                Assert.Greater(Vector3.Distance(before, panel.transform.position), 0.05f, "1: brought.");
                Vector3 seen = head.WorldToViewportPoint(panel.transform.position);
                Assert.IsTrue(seen.z > 0f && seen.x is > 0f and < 1f && seen.y is > 0f and < 1f, $"It is in view: {seen}");
                CaptureSimulator("Brought");
                yield return Hold(3, false);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                foreach (Mouse other in others) InputSystem.EnableDevice(other);
            }
        }

        /// <summary>The panel's own words of the harp, and its lists as they are drawn, to be looked at.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator ThePanelFollowsTheSelection()
        {
            yield return Load();
            SimulationDirector director = Still();
            director.Devices.MoveHead(new Pose(new Vector3(0f, 1.5f, 0.05f), Quaternion.Euler(20f, 0f, 0f)));
            XRWorkspace workspace = XRWorkspace.Of(SceneManager.GetActiveScene());
            XRPanel panel = Object.FindAnyObjectByType<XRPanel>();
            InstrumentPage page = panel.GetComponent<InstrumentPage>();
            LayoutEditing harp = Find("Raga Harp");
            yield return Wait(0.3f);
            Assert.AreEqual("Nothing selected", panel.View.Title);
            Capture("Panel empty");
            workspace.Select(harp.GetComponent<Selectable>());
            yield return Wait(0.2f);
            Assert.AreSame(page, panel.View.Page);
            Assert.AreEqual("15 strings", page.Objects);
            Assert.AreEqual("No problems", page.Problems);
            Capture("Panel page");
            page.Tuning.Press();
            yield return Wait(0.3f);
            Capture("Panel tunings");
            page.List.Choose("12-edo");
            page.List.Back.Press();
            page.Scale.Press();
            yield return Wait(0.3f);
            page.List.Down.Press();
            page.List.Down.Press();
            yield return Wait(0.3f);
            Capture("Panel scales");
            // An instrument moved through its handles while its page is open.
            harp.Layout.Change(d => d.line.bend = 80f);
            Assert.AreEqual("An arc, bend 80°", page.Shape);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator NothingAllocatesInAFrameAtRest([Values(XRMode.Perform, XRMode.Edit)] XRMode mode)
        {
            yield return AtRest(mode, workspace => workspace.Select(Find("Raga Harp").GetComponent<Selectable>()));
        }
    }
}
