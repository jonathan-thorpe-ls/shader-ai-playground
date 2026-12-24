using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.XR.Toolkit;
using Sonosthesia.XR.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Sonosthesia.XR.Tests
{
    /// <summary>
    /// The panel worked by simulated controllers. Those that press it need Unity to have the focus and
    /// bring the Editor in front; without it they are inconclusive.
    /// </summary>
    public sealed class PanelTests : RigFixture
    {
        /// <summary>A page with a list and nothing else.</summary>
        private sealed class ListPage : XRPage
        {
            public ChoiceList List;
            public readonly List<string> Chosen = new();
            public override bool AppliesTo(Selectable selected) => true;

            public override void Fill(VisualElement root, Selectable selected, XRWorkspace workspace)
            {
                List = new ChoiceList(() => { });
                root.Add(List);
                List.Open("Things", Enumerable.Range(0, 100).Select(i => new Choice(i.ToString(), "Thing " + i)), "0", id =>
                {
                    Chosen.Add(id);
                    List.Mark(id);
                });
            }

            public override void Leave() { }
        }

        private static readonly Vector3 Before = new(0.1f, 1.25f, 0.6f);

        private XRPanel _panel;

        private IEnumerator MakePanel<T>() where T : XRPage
        {
            GameObject made = Made(new GameObject("Panel"));
            made.SetActive(false);
            made.transform.position = Before;
            made.AddComponent<T>();
            _panel = made.AddComponent<XRPanel>();
            _panel.Configure(AssetDatabase.LoadAssetAtPath<PanelSettings>(XRPanel.DefaultSettings), null);
            made.SetActive(true);
            yield return Frames(10);
            Assert.IsNotNull(_panel.View, "The panel was never filled.");
            // What it made for presses belongs to the scene and outlives it.
            foreach (XRUIToolkitManager input in Object.FindObjectsByType<XRUIToolkitManager>()) Made(input.gameObject);
        }

        private IEnumerator Point(Vector3 at)
        {
            Devices.PointAt(XRSide.Right, at, 0.15f);
            yield return Arrive(20);
        }

        private IEnumerator Trigger()
        {
            Devices.Trigger(XRSide.Right, true);
            yield return Frames(6);
            Devices.Trigger(XRSide.Right, false);
            yield return Frames(6);
        }

        private Pose Tip(Vector3 at, float before)
        {
            Vector3 ahead = _panel.Facing;
            return new Pose(at - ahead * (before + XRRigFactory.TipAhead), Quaternion.LookRotation(ahead));
        }

        private IEnumerator Poke(Vector3 at)
        {
            Devices.MoveTo(XRSide.Right, Tip(at, 0.08f), 0.2f);
            yield return Arrive(6);
            Devices.MoveTo(XRSide.Right, Tip(at, -0.015f), 0.3f);
            yield return Arrive(4);
            Devices.MoveTo(XRSide.Right, Tip(at, 0.08f), 0.2f);
            yield return Arrive(6);
        }

        private IEnumerator Press(string by, VisualElement element)
        {
            Vector3 at = _panel.PlaceOf(element);
            if (by == "finger") yield return Poke(at);
            else
            {
                yield return Point(at);
                yield return Trigger();
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ItsHeaderIsPressed([Values("ray", "finger")] string by)
        {
            // Behind the panel, on the ray's way.
            Movable cube = Cube(new Vector3(0f, 1.3f, 2.4f), 1.8f);
            Movable other = Cube(new Vector3(-1.6f, 1.2f, 1f), 0.2f);
            yield return MakePanel<PlainPage>();
            yield return EditorFocus.Take();
            Selectable selected = other.GetComponent<Selectable>();
            Workspace.Select(selected);
            yield return Frames(3);
            yield return Press(by, _panel.View.Edit);
            Assert.AreEqual(XRMode.Edit, Workspace.Mode);
            Assert.AreSame(selected, Workspace.Selected, "A press on the panel selects nothing behind it.");
            // Something to undo, and undone.
            Pose before = PoseOf(cube);
            Workspace.History.Record(new Moved(cube.transform, before.position + Vector3.up));
            yield return Frames(2);
            Assert.AreEqual("Undo: Up", _panel.View.NextUndo);
            yield return Press(by, _panel.View.Undo);
            Same(before, PoseOf(cube), what: "undone");
            yield return Press(by, _panel.View.Redo);
            Assert.AreEqual(before.position.y + 1f, cube.transform.position.y, 1e-3f);
            yield return Press(by, _panel.View.Perform);
            Assert.AreEqual(XRMode.Perform, Workspace.Mode, "One press each: it did not go back and forth.");
            Assert.AreSame(selected, Workspace.Selected);
            // Where nothing is to be pressed, neither.
            Vector3 bare = _panel.PlaceOf(_panel.View.Body);
            if (by == "ray")
            {
                yield return Point(bare);
                yield return Trigger();
            }
            else yield return Poke(bare);
            Assert.AreSame(selected, Workspace.Selected, "Nor does one beside its buttons.");
            if (by == "finger") yield break;
            // With the panel away the same press reaches the cube: it was the panel that kept it.
            Workspace.Undo();
            _panel.gameObject.SetActive(false);
            yield return Frames(3);
            yield return Point(bare);
            yield return Trigger();
            Assert.AreSame(cube.GetComponent<Selectable>(), Workspace.Selected);
        }

        /// <summary>Two panels, and one switched off and on again, share what a press needs: twice of it is twice the presses or none.</summary>
        [UnityTest]
        public IEnumerator WhatAPressNeedsIsMadeOnce()
        {
            yield return MakePanel<PlainPage>();
            GameObject first = _panel.gameObject;
            yield return MakePanel<PlainPage>();
            first.SetActive(false);
            yield return Frames(3);
            first.SetActive(true);
            yield return Frames(3);
            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>().Length);
            Assert.AreEqual(1, Object.FindObjectsByType<XRUIToolkitManager>().Length);
            Assert.AreEqual(1, Object.FindObjectsByType<PanelInputConfiguration>().Length);
            Assert.IsNotNull(first.GetComponent<XRPanel>().View, "It is filled again.");
            Object.Destroy(first);
            yield return Frames(2);
            Assert.AreEqual(1, Object.FindObjectsByType<XRUIToolkitManager>().Length, "The other still needs it.");
        }

        private sealed class Moved : IXRStep
        {
            private readonly Transform _thing;
            private readonly Vector3 _from, _to;

            public Moved(Transform thing, Vector3 to)
            {
                _thing = thing;
                _from = thing.position;
                _to = to;
                Redo();
            }

            public string Name => "Up";
            public bool IsAlive => _thing != null;
            public void Undo() => _thing.position = _from;
            public void Redo() => _thing.position = _to;
        }

        /// <summary>A line is chosen by a press, and the same line under a hand that drags scrolls the list and is not chosen.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator AListIsDraggedOrChosenFrom([Values("ray", "finger")] string by)
        {
            Workspace.Select(Cube(new Vector3(-1.2f, 1.2f, 1.5f)).GetComponent<Selectable>());
            yield return MakePanel<ListPage>();
            yield return EditorFocus.Take();
            ListPage page = _panel.GetComponent<ListPage>();
            yield return Press(by, page.List.LineOf("3"));
            CollectionAssert.AreEqual(new[] { "3" }, page.Chosen);
            ScrollView scroll = page.List.Items.Q<ScrollView>();
            Assert.AreEqual(0f, scroll.scrollOffset.y, 1f);

            Vector3 low = _panel.PlaceOf(page.List.LineOf("7")), high = _panel.PlaceOf(page.List.LineOf("1"));
            if (by == "ray")
            {
                yield return Point(low);
                Devices.Trigger(XRSide.Right, true);
                yield return Frames(4);
                Devices.PointAt(XRSide.Right, high, 0.4f);
                yield return Arrive();
                Devices.Trigger(XRSide.Right, false);
            }
            else
            {
                Devices.MoveTo(XRSide.Right, Tip(low, 0.08f), 0.2f);
                yield return Arrive();
                Devices.MoveTo(XRSide.Right, Tip(low, -0.012f), 0.2f);
                yield return Arrive();
                Devices.MoveTo(XRSide.Right, Tip(high, -0.012f), 0.4f);
                yield return Arrive();
                Devices.MoveTo(XRSide.Right, Tip(high, 0.08f), 0.2f);
                yield return Arrive();
            }
            yield return Frames(6);
            TestContext.WriteLine($"{by}: dragged {scroll.scrollOffset.y:F0} px, chosen {string.Join(", ", page.Chosen)}");
            Assert.AreEqual(1, page.Chosen.Count, "A drag chooses nothing.");
            Assert.Greater(scroll.scrollOffset.y, 100f, "It follows the hand.");

            yield return Frames(60);
            float at = scroll.scrollOffset.y;
            yield return Press(by, page.List.Down);
            Assert.Greater(scroll.scrollOffset.y, at + 4f * ChoiceList.RowHeight, "The buttons turn it, for who would rather press.");
        }

        [UnityTest]
        public IEnumerator TheBarMovesItInBothModesAndIsNoStep([Values(XRMode.Perform, XRMode.Edit)] XRMode mode)
        {
            yield return MakePanel<PlainPage>();
            Workspace.SetMode(mode);
            yield return Frames(2);
            Vector3 bar = _panel.Grip.transform.position;
            Pose At(Vector3 place) => new(place - Vector3.forward * XRRigFactory.TipAhead, Quaternion.identity);
            Devices.MoveTo(XRSide.Right, At(bar), 0.3f);
            yield return Arrive();
            yield return Grip(XRSide.Right, true);
            Assert.IsTrue(_panel.Grip.IsHeld);
            Vector3 by = new(0.15f, 0.1f, 0.05f);
            Devices.MoveTo(XRSide.Right, At(bar + by), 0.4f);
            yield return Arrive(20);
            yield return Grip(XRSide.Right, false);
            Assert.AreEqual(0f, Vector3.Distance(Before + by, _panel.transform.position), 0.005f);
            Assert.AreEqual(1f, _panel.transform.up.y, 1e-4f, "It stays upright.");
            Assert.AreEqual(0, Workspace.History.Count, "Where the panel is is no change to the scene.");
            Assert.IsNull(Workspace.Selected);
        }

        [UnityTest]
        public IEnumerator TheLowerButtonBringsIt([Values(XRSide.Left, XRSide.Right)] XRSide side)
        {
            yield return MakePanel<PlainPage>();
            _panel.transform.SetPositionAndRotation(new Vector3(5f, 0f, -4f), Quaternion.Euler(0f, 200f, 0f));
            Devices.MoveHead(new Pose(new Vector3(0.3f, 1.6f, 0.2f), Quaternion.Euler(25f, 90f, 0f)), 0f);
            yield return Frames(5);
            Devices.LowerButton(side, true);
            yield return Frames(4);
            Devices.LowerButton(side, false);
            yield return Frames(4);
            Vector3 seen = Rig.Camera.transform.InverseTransformPoint(_panel.transform.position);
            TestContext.WriteLine($"{side}: {seen:F3} from the head");
            Assert.Greater(seen.z, 0.4f, "Before the head");
            Assert.AreEqual(side == XRSide.Left, seen.x < 0f, "On the side of the hand that asked");
            Vector3 toHead = Vector3.ProjectOnPlane(_panel.transform.position - Rig.Camera.transform.position, Vector3.up);
            Assert.Less(Vector3.Angle(toHead, _panel.transform.forward), 1f, "Turned to the head");
        }
    }
}
