using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR;
using Sonosthesia.XR.Instrument;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XRInteraction.Demos;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.XRInteraction.SceneTests
{
    /// <summary>
    /// <c>2 Shape An Instrument</c>: played and reshaped by a script that moves simulated controllers.
    /// It stands for the scene, its rig and its instruments, not for a headset, and says of the sound
    /// only that notes begin and end.
    /// </summary>
    public sealed class ShapeAnInstrumentTests : SceneFixture
    {
        protected override string ScenePath => "Assets/Scenes/XRInteraction/Phase1/2 Shape An Instrument.unity";

        private static LayoutEditing[] Instruments()
        {
            LayoutEditing[] found = Object.FindObjectsByType<LayoutEditing>();
            Assert.AreEqual(3, found.Length);
            System.Array.Sort(found, (a, b) => string.CompareOrdinal(a.name, b.name));
            return found;
        }

        /// <summary>The voices of each instrument, in the order of the instruments.</summary>
        private static VoicePlayer[] VoicesOf(LayoutEditing[] instruments)
        {
            VoicePlayer[] all = Object.FindObjectsByType<VoicePlayer>(), found = new VoicePlayer[instruments.Length];
            for (int i = 0; i < found.Length; i++)
                foreach (VoicePlayer one in all)
                    if (one.name == instruments[i].name + " Sound") found[i] = one;
            CollectionAssert.AllItemsAreNotNull(found);
            return found;
        }

        private static long Begun(VoicePlayer[] voices)
        {
            long sum = 0;
            foreach (VoicePlayer one in voices) sum += one.VoicesBegun;
            return sum;
        }

        private static int Sounding(VoicePlayer voices)
        {
            int count = 0;
            for (int s = 0; s < voices.Channel.Capacity; s++)
                if (voices.StateOf(s) == SoundVoiceState.Sounding) count++;
            return count;
        }

        private static string StateOf(LayoutEditing instrument) =>
            $"{instrument.transform.position:F4} {instrument.transform.rotation.eulerAngles:F2} {instrument.Layout.Definition.ToJson()}";

        [UnityTest, Timeout(300000)]
        public IEnumerator TheInstrumentsArePlayedReshapedPlayedAgainAndPutBack()
        {
            yield return Load();
            yield return null;
            SimulationDirector director = Object.FindAnyObjectByType<SimulationDirector>();
            XRWorkspace workspace = Object.FindAnyObjectByType<XRWorkspace>();
            Assert.AreEqual(XRMode.Perform, workspace.Mode);
            LayoutEditing[] instruments = Instruments();
            VoicePlayer[] voices = VoicesOf(instruments);
            foreach (VoicePlayer one in voices) CollectionAssert.IsEmpty(one.Problems);
            string[] before = System.Array.ConvertAll(instruments, StateOf);
            foreach (string one in before) TestContext.WriteLine(one);

            director.HeedsPeople = false;
            director.Begin();
            string last = "";
            List<string> steps = new();
            long[] first = null;
            long inEdit = 0, atEdit = 0;
            int turns = 0, held = 0;
            XRMode mode = XRMode.Perform;
            for (int frame = 0; frame < 72 * 120 && turns < 4; frame++)
            {
                yield return null;
                Assert.IsTrue(director.IsShowing, "The show was interrupted.");
                if (workspace.Mode != mode)
                {
                    mode = workspace.Mode;
                    turns++;
                    if (mode == XRMode.Edit)
                    {
                        atEdit = Begun(voices);
                        first ??= System.Array.ConvertAll(voices, v => v.VoicesBegun);
                        if (turns == 1) for (int i = 0; i < before.Length; i++) Assert.AreEqual(before[i], StateOf(instruments[i]), "Playing moves nothing.");
                    }
                    else inEdit += Begun(voices) - atEdit;
                }
                if (workspace.History.NextUndo != null && workspace.History.Count > steps.Count) steps.Add(workspace.History.NextUndo.Name);
                held = workspace.IsHolding ? held + 1 : 0;
                if (held == 90) Capture($"Held {steps.Count + 1}");
                if (director.Show.Now != last)
                {
                    if (last != "") Capture(last);
                    last = director.Show.Now;
                }
            }
            Assert.AreEqual(4, turns, "It did not go round.");
            CollectionAssert.AreEqual(new[] { 5L, 5L, 4L }, Sorted(first, instruments), "A note a touch: bars, ring, grid.");
            CollectionAssert.AreEqual(new[] { 10L, 10L, 8L }, Sorted(System.Array.ConvertAll(voices, v => v.VoicesBegun), instruments), "And the same again in their new shapes.");
            Assert.AreEqual(0, inEdit, "Nothing sounds in Edit.");
            TestContext.WriteLine(string.Join("\n", steps));
            Assert.AreEqual(5, steps.Count, string.Join(", ", steps));
            StringAssert.StartsWith("Arc Of Bars: bend", steps[0]);
            Assert.AreEqual("Arc Of Bars: move end", steps[1]);
            StringAssert.StartsWith("Ring: radius", steps[2]);
            Assert.AreEqual("Move Ring", steps[3]);
            Assert.AreEqual("Grid: 8 columns", steps[4]);
            Assert.IsNull(workspace.History.NextUndo);
            for (int i = 0; i < before.Length; i++) Assert.AreEqual(before[i], StateOf(instruments[i]), "All of it was undone.");
            yield return Wait(1f);
            foreach (VoicePlayer one in voices) Assert.AreEqual(0, Sounding(one), one.name);
        }

        /// <summary>In the order the show plays them, whatever their order by name.</summary>
        private static long[] Sorted(long[] notes, LayoutEditing[] instruments)
        {
            long[] sorted = new long[3];
            string[] order = { "Arc Of Bars", "Ring", "Grid" };
            for (int i = 0; i < 3; i++) sorted[i] = notes[System.Array.FindIndex(instruments, one => one.name == order[i])];
            return sorted;
        }

        private static IEnumerator Wait(float seconds)
        {
            for (int i = 0; i < seconds * 72f; i++) yield return null;
        }

        /// <summary>With mouse and keys the head looks straight ahead: all three must be there to be reached.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator WithTheSimulatorAllThreeAreInView()
        {
            yield return Load();
            Object.FindAnyObjectByType<SimulationDirector>().IdleSeconds = 1000f;
            yield return Wait(1.25f);
            Camera camera = Object.FindAnyObjectByType<XROrigin>().Camera;
            foreach (LayoutEditing instrument in Instruments())
            {
                Vector3 seen = camera.WorldToViewportPoint(instrument.transform.position);
                Assert.IsTrue(seen.z > 0f && seen.y is > 0.05f and < 1f && seen.x is > 0f and < 1f, $"{instrument.name}: {seen}");
            }
            CaptureSimulator("Start");
            yield return Wait(0.1f);
        }

        /// <summary>A touch is held while the mode is changed with its controller's own button.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator AChangeOfModeLeavesNoNoteSounding()
        {
            yield return Load();
            ScriptedDevices devices = Still().Devices;
            XRWorkspace workspace = XRWorkspace.Of(SceneManager.GetActiveScene());
            LayoutEditing[] instruments = Instruments();
            VoicePlayer[] voices = VoicesOf(instruments);
            LayoutEditing pads = instruments[1];
            Assert.AreEqual("Grid", pads.name);
            yield return Wait(0.3f);
            LayoutSlot slot = pads.Layout.Slots[8];
            Vector3 pad = pads.transform.TransformPoint(slot.Position);
            Pose At(Vector3 place) => new(place - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity);
            devices.MoveTo(XRSide.Right, At(pad + Vector3.up * 0.08f), 0.3f);
            yield return Wait(0.4f);
            devices.MoveTo(XRSide.Right, At(pad), 0.15f);
            yield return Wait(0.4f);
            Assert.AreEqual(1, Sounding(voices[1]), "Held, it sounds.");
            devices.UpperButton(XRSide.Right, true);
            yield return Wait(0.1f);
            devices.UpperButton(XRSide.Right, false);
            Assert.IsTrue(workspace.IsEditing);
            yield return Wait(0.2f);
            Assert.AreEqual(0, Sounding(voices[1]), "No note is left by the change.");
            long begun = Begun(voices);
            // Touched again in Edit: nothing.
            devices.MoveTo(XRSide.Right, At(pad + Vector3.up * 0.08f), 0.15f);
            yield return Wait(0.2f);
            devices.MoveTo(XRSide.Right, At(pad), 0.15f);
            yield return Wait(0.3f);
            Assert.AreEqual(begun, Begun(voices));
            // Gripped in Perform, it is played and not moved.
            devices.MoveTo(XRSide.Right, At(pad + Vector3.up * 0.08f), 0.15f);
            yield return Wait(0.2f);
            workspace.SetMode(XRMode.Perform);
            string before = StateOf(pads);
            devices.MoveTo(XRSide.Right, At(pad), 0.15f);
            yield return Wait(0.2f);
            devices.Grip(XRSide.Right, true);
            devices.MoveTo(XRSide.Right, At(pad + new Vector3(0.05f, 0f, 0.05f)), 0.3f);
            yield return Wait(0.4f);
            devices.ReleaseAll();
            yield return Wait(0.1f);
            Assert.AreEqual(before, StateOf(pads));
            Assert.Greater(Begun(voices), begun);
        }

        /// <summary>With an instrument selected in Edit, so that its handles and its grip are there.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator NothingAllocatesInAFrameAtRest([Values(XRMode.Perform, XRMode.Edit)] XRMode mode)
        {
            yield return AtRest(mode, workspace => workspace.Select(Instruments()[0].GetComponent<Selectable>()));
        }
    }
}
