using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.XR.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.Tests
{
    /// <summary>The panel's header, its choice of a page and its list, filled into a bare element: no panel draws them and no pointer presses them.</summary>
    public sealed class PanelViewTests
    {
        private sealed class OwnPage : XRPage
        {
            public string Title = "";
            public int Fills, Leaves;
            public override bool AppliesTo(Selectable selected) => selected.Title == Title;
            public override void Fill(VisualElement root, Selectable selected, XRWorkspace workspace)
            {
                Fills++;
                root.Add(new Label("own"));
            }
            public override void Leave() => Leaves++;
        }

        private sealed class Step : IXRStep
        {
            public string Name => "Move Cube";
            public bool IsAlive => true;
            public void Undo() { }
            public void Redo() { }
        }

        private readonly List<Object> _made = new();
        private XRWorkspace _workspace;
        private PlainPage _plain;
        private OwnPage _own;
        private XRPanelView _view;

        [SetUp]
        public void SetUp()
        {
            _workspace = Make("Workspace").AddComponent<XRWorkspace>();
            GameObject panel = Make("Panel");
            _plain = panel.AddComponent<PlainPage>();
            _own = panel.AddComponent<OwnPage>();
            _own.Title = "Harp";
            _view = new XRPanelView(new VisualElement(), _workspace, new XRPage[] { _plain, _own });
        }

        [TearDown]
        public void TearDown()
        {
            _view.Dispose();
            foreach (Object made in _made) if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private GameObject Make(string name)
        {
            GameObject made = new(name);
            _made.Add(made);
            return made;
        }

        private Selectable Thing(string title)
        {
            Selectable made = Make(title).AddComponent<Selectable>();
            made.Configure(title);
            return made;
        }

        [Test]
        public void TheModeIsChangedAndShown()
        {
            Assert.IsTrue(_view.Perform.ClassListContains("xr-mode--perform"));
            Assert.IsFalse(_view.Edit.ClassListContains("xr-mode--edit"));
            _view.Edit.Press();
            Assert.AreEqual(XRMode.Edit, _workspace.Mode);
            Assert.IsTrue(_view.Edit.ClassListContains("xr-mode--edit"));
            Assert.IsFalse(_view.Perform.ClassListContains("xr-mode--perform"));
            _workspace.SetMode(XRMode.Perform);
            Assert.IsTrue(_view.Perform.ClassListContains("xr-mode--perform"), "Changed by a controller's button, it shows too.");
        }

        [Test]
        public void UndoAndRedoWorkWhenThereIsSomething()
        {
            Assert.IsFalse(_view.Undo.enabledSelf);
            Assert.AreEqual("Nothing to undo", _view.NextUndo);
            _workspace.History.Record(new Step());
            Assert.IsTrue(_view.Undo.enabledSelf);
            Assert.AreEqual("Undo: Move Cube", _view.NextUndo);
            _view.Undo.Press();
            Assert.IsFalse(_view.Undo.enabledSelf);
            Assert.IsTrue(_view.Redo.enabledSelf);
            _view.Redo.Press();
            Assert.IsFalse(_view.Redo.enabledSelf);
            Assert.IsNotNull(_workspace.History.NextUndo);
        }

        [Test]
        public void ThePageFollowsTheSelectionAndAPressDoesNotChangeIt()
        {
            Assert.IsNull(_view.Page);
            Assert.AreEqual("Nothing selected", _view.Title);
            Selectable cube = Thing("Cube"), harp = Thing("Harp");
            _workspace.Select(cube);
            Assert.AreSame(_plain, _view.Page);
            Assert.AreEqual("Cube", _view.Title);
            _workspace.Select(harp);
            Assert.AreSame(_own, _view.Page, "Its own page comes before the plain one.");
            Assert.AreEqual(1, _view.Body.childCount, "The other page's controls are gone.");
            _view.Edit.Press();
            _view.Perform.Press();
            Assert.AreSame(harp, _workspace.Selected);
            Assert.AreEqual(1, _own.Fills);
            _workspace.Select(null);
            Assert.AreEqual(1, _own.Leaves);
            Assert.IsNull(_view.Page);
        }

        [Test]
        public void ThePlainPageGivesThePlaceAndFollowsIt()
        {
            Selectable cube = Thing("Cube");
            cube.transform.SetPositionAndRotation(new Vector3(0.25f, 1.1f, -0.5f), Quaternion.Euler(0f, 30f, 0f));
            _workspace.Select(cube);
            Assert.AreEqual("0.25   1.10   -0.50 m", _plain.Place);
            Assert.AreEqual("0°   30°   0°", _plain.Turn);
            cube.transform.position = Vector3.up;
            _plain.Look();
            Assert.AreEqual("0.00   1.00   0.00 m", _plain.Place);
        }

        [Test]
        public void AfterItIsDisposedItFollowsNothing()
        {
            Selectable harp = Thing("Harp");
            _workspace.Select(harp);
            _view.Dispose();
            Assert.AreEqual(1, _own.Leaves);
            _workspace.Select(null);
            _workspace.Select(harp);
            Assert.AreEqual(1, _own.Fills);
        }

        [Test]
        public void AListStaysOpenAndMarksWhatWasChosen()
        {
            int backs = 0;
            List<string> chosen = new();
            ChoiceList list = new(() => backs++);
            list.Open("Scale", new[] { Choice.Heading("Western"), new Choice("a", "A"), new Choice("b", "B", "7") }, "a", chosen.Add);
            Assert.AreEqual("a", list.Current);
            list.Choose("b");
            list.Mark("b");
            CollectionAssert.AreEqual(new[] { "b" }, chosen);
            Assert.AreEqual("b", list.Current);
            Assert.AreEqual(1, list.Choices.Count(c => c.IsHeading));
            list.Back.Press();
            Assert.AreEqual(1, backs);
        }

        [Test]
        public void AButtonSwitchedOffDoesNothing()
        {
            int steps = 0;
            StepRow row = new("Count", by => steps += by);
            row.Show("15");
            row.Up.Press();
            Assert.AreEqual(1, steps);
            row.Show("by the grid", false);
            row.Up.Press();
            row.Down.Press();
            Assert.AreEqual(1, steps);
        }
    }
}
