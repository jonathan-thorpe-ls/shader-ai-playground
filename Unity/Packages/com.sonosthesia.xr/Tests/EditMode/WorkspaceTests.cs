using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.XR.Tests
{
    /// <summary>Modes, the selected object and the history. No rig and no toolkit.</summary>
    public sealed class WorkspaceTests
    {
        private sealed class CountStep : IXRStep
        {
            public int Value;
            public bool Alive = true;
            public string Name => "count";
            public bool IsAlive => Alive;
            public void Undo() => Value--;
            public void Redo() => Value++;
        }

        private readonly List<GameObject> _made = new();

        private T Make<T>(string name = "made") where T : Component
        {
            GameObject made = new(name);
            _made.Add(made);
            return made.AddComponent<T>();
        }

        [TearDown]
        public void Clean()
        {
            foreach (GameObject made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        [Test]
        public void ItStartsInPerformAndTheUserChanges()
        {
            XRWorkspace workspace = Make<XRWorkspace>();
            List<XRMode> modes = new();
            workspace.ModeChanged += modes.Add;
            Assert.That(workspace.Mode, Is.EqualTo(XRMode.Perform), "D6");
            Assert.That(workspace.ToggleMode(), Is.True);
            Assert.That(workspace.SetMode(XRMode.Edit), Is.True, "already there");
            Assert.That(modes, Is.EqualTo(new[] { XRMode.Edit }), "raised once");
        }

        [Test]
        public void TheModeStaysWhileSomethingIsHeld()
        {
            XRWorkspace workspace = Make<XRWorkspace>();
            workspace.SetMode(XRMode.Edit);
            object left = new(), right = new();
            workspace.BeginHold(left);
            workspace.BeginHold(right);
            workspace.EndHold(left);
            Assert.That(workspace.SetMode(XRMode.Perform), Is.False);
            Assert.That(workspace.Mode, Is.EqualTo(XRMode.Edit));
            workspace.EndHold(right);
            Assert.That(workspace.SetMode(XRMode.Perform), Is.True);
        }

        [Test]
        public void OneObjectIsSelectedAndForgottenWhenItIsGone()
        {
            XRWorkspace workspace = Make<XRWorkspace>();
            Selectable a = Make<Selectable>("a"), b = Make<Selectable>("b");
            b.Configure("The Second");
            List<string> seen = new();
            workspace.SelectionChanged += s => seen.Add(s != null ? s.Title : "none");
            workspace.Select(a);
            workspace.Select(a);
            workspace.Select(b);
            Assert.That(workspace.Selected, Is.SameAs(b));
            workspace.Select(null);
            workspace.Select(a);
            Object.DestroyImmediate(a);
            Assert.That(workspace.Selected == null, Is.True);
            // Without play, a component that does not run in Edit Mode is told nothing; the workspace still finds it gone.
            Assert.That(seen.GetRange(0, 4), Is.EqualTo(new[] { "a", "The Second", "none", "a" }));
        }

        [Test]
        public void StepsAreUndoneAndDoneAgain()
        {
            XRHistory history = new();
            int changes = 0;
            history.Changed += () => changes++;
            CountStep a = new(), b = new();
            Assert.That(history.Undo(), Is.False);
            history.Record(a);
            history.Record(b);
            Assert.That(history.Undo() && history.Undo(), Is.True);
            Assert.That((a.Value, b.Value), Is.EqualTo((-1, -1)));
            Assert.That(history.Undo(), Is.False);
            Assert.That(history.Redo(), Is.True);
            Assert.That((a.Value, b.Value), Is.EqualTo((0, -1)));
            Assert.That(history.NextRedo, Is.SameAs(b));
            history.Record(new CountStep());
            Assert.That(history.NextRedo, Is.Null, "what was undone is forgotten by a new step");
            Assert.That(history.Count, Is.EqualTo(2));
            Assert.That(changes, Is.EqualTo(6));
        }

        [Test]
        public void AStepWhoseObjectIsGoneIsPassedOver()
        {
            XRHistory history = new();
            CountStep a = new(), gone = new() { Alive = false }, c = new();
            history.Record(a);
            history.Record(gone);
            Assert.That(history.NextUndo, Is.SameAs(a));
            Assert.That(history.Undo(), Is.True);
            Assert.That((a.Value, gone.Value), Is.EqualTo((-1, 0)));
            history.Redo();
            Assert.That(history.NextRedo, Is.Null, "only the one gone is left");
            history.Record(c);
            Assert.That(history.NextUndo, Is.SameAs(c));
        }

        [Test]
        public void FiftyStepsAreKept()
        {
            XRHistory history = new();
            for (int i = 0; i < 60; i++) history.Record(new CountStep());
            Assert.That(history.Count, Is.EqualTo(50));
            int undone = 0;
            while (history.Undo()) undone++;
            Assert.That(undone, Is.EqualTo(50));
        }

        [Test]
        public void NothingIsUndoneInTheMiddleOfAHold()
        {
            XRWorkspace workspace = Make<XRWorkspace>();
            CountStep step = new();
            workspace.History.Record(step);
            workspace.BeginHold(this);
            Assert.That(workspace.Undo(), Is.False);
            workspace.EndHold(this);
            Assert.That(workspace.Undo(), Is.True);
            Assert.That(step.Value, Is.EqualTo(-1));
        }

        [Test]
        public void APoseIsTakenBackWithItsBody()
        {
            Transform moved = Make<Rigidbody>("moved").transform;
            moved.GetComponent<Rigidbody>().isKinematic = true;
            Pose before = new(Vector3.one, Quaternion.Euler(0f, 30f, 0f)), after = new(Vector3.up, Quaternion.identity);
            PoseStep step = new("Move", moved, before, after);
            step.Undo();
            Assert.That(PoseStep.Differ(new Pose(moved.localPosition, moved.localRotation), before), Is.False);
            step.Redo();
            Assert.That(PoseStep.Differ(new Pose(moved.localPosition, moved.localRotation), after), Is.False);
            Assert.That(PoseStep.Differ(before, after), Is.True);
            Object.DestroyImmediate(moved.gameObject);
            Assert.That(step.IsAlive, Is.False);
        }

        [Test]
        public void AskingAWorkspaceAllocatesNothing()
        {
            XRWorkspace workspace = Make<XRWorkspace>();
            for (int i = 0; i < 10; i++) workspace.History.Record(new CountStep());
            int sum = 0;
            long bytes = AllocationProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 100; i++)
                    if (workspace.Mode == XRMode.Edit || workspace.IsHolding || workspace.Selected != null || workspace.History.NextUndo == null) sum++;
            });
            Assert.That(bytes, Is.Zero);
            Assert.That(sum, Is.Zero);
        }
    }
}
