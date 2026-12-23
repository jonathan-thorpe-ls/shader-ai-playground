using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument.Layout.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Sonosthesia.Testing;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// The layout as objects of a scene (M6): made, moved, removed, kept by identifier, overridden,
    /// remade when its template changes kind, its channels checked; in the Editor one undo step,
    /// and nothing written when nothing changed.
    /// </summary>
    public sealed class LayoutObjectTests
    {

        /// <summary>Counts what a rebuild does, and does it as the runtime would.</summary>
        private sealed class CountingFactory : IElementFactory
        {
            public int Made, Records, Destroyed;
            public GameObject Instantiate(GameObject prefab, Transform parent) { Made++; return Object.Instantiate(prefab, parent, false); }
            public void Created(GameObject made) => Made++;
            public T AddComponent<T>(GameObject target) where T : Component => target.AddComponent<T>();
            public void Record(Object target) => Records++;
            public void Destroy(GameObject target) { Destroyed++; Object.DestroyImmediate(target); }
        }

        // The test runner puts the Editor's scenes back after the run, as for the other suites.
        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        private static PitchedLayout Make(LayoutDefinition d, IElementFactory factory = null)
        {
            GameObject root = new("Layout");
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            layout.Rebuild(factory ?? RuntimeElementFactory.Instance);
            return layout;
        }

        private static Dictionary<int, PitchedElement> Elements(PitchedLayout layout)
        {
            List<PitchedElement> list = new();
            layout.GetElements(list);
            return list.ToDictionary(e => e.Id);
        }

        [Test]
        public void ALayoutMakesOneObjectPerSlotWithItsPitchItsSourceAndItsName()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Keyboard, count: 8));
            Dictionary<int, PitchedElement> elements = Elements(layout);
            Assert.That(elements.Count, Is.EqualTo(layout.Slots.Count));
            Assert.That(elements.Count, Is.EqualTo(13), "C4 to C5: 13 keys, 5 of them ghosts");
            foreach (LayoutSlot slot in layout.Slots)
            {
                PitchedElement e = elements[slot.Id];
                Assert.That(e.GetComponent<ContactPitch>().Pitch, Is.EqualTo(slot.Pitch));
                Assert.That(e.Pitch, Is.EqualTo(slot.Pitch));
                Assert.That(e.Label, Is.EqualTo(slot.Label));
                TouchSource touch = e.GetComponent<TouchSource>();
                Assert.That(touch, Is.Not.Null);
                Assert.That(touch.ChannelName, Is.EqualTo("layout-touch"));
                Assert.That(touch.enabled, Is.EqualTo(!slot.Ghost), $"key {slot.Id}");
                Assert.That(e.GetComponent<ContactProfile>(), Is.Not.Null);
                Assert.That(e.name, Is.EqualTo($"key {slot.Id} ({slot.Label})"));
                Assert.That(e.transform.localPosition, Is.EqualTo(slot.Position));
            }
            Assert.That(elements[0].GetComponent<Renderer>().bounds.size.x, Is.EqualTo(layout.Definition.keyboard.keySize.x).Within(1e-5f));
        }

        [Test]
        public void ALayoutMadeAgainWithNothingChangedTouchesNothing()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 12));
            CountingFactory counting = new();
            layout.Rebuild(counting);
            Assert.That((counting.Made, counting.Records, counting.Destroyed), Is.EqualTo((0, 0, 0)));
            Assert.That(layout.NeedsRebuild, Is.False);
        }

        [Test]
        public void MovingResizingAndNarrowingKeepTheObjectsOfTheSlotsThatStay()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 8));
            Dictionary<int, PitchedElement> before = Elements(layout);
            Assert.That(layout.NeedsRebuild, Is.False);

            layout.Definition.line.end = new Vector3(2f, 0f, 0f);
            Assert.That(layout.NeedsRebuild, Is.True);
            CountingFactory counting = new();
            layout.Rebuild(counting);
            Assert.That(counting.Made + counting.Destroyed, Is.EqualTo(0));
            Dictionary<int, PitchedElement> moved = Elements(layout);
            foreach (int id in before.Keys) Assert.That(moved[id], Is.SameAs(before[id]));
            Assert.That(moved[7].transform.localPosition.x, Is.EqualTo(2f).Within(1e-5f));

            layout.Definition.pitches.stepCount = 5;
            counting = new CountingFactory();
            layout.Rebuild(counting);
            Assert.That(counting.Destroyed, Is.EqualTo(3));
            Assert.That(Elements(layout).Keys, Is.EquivalentTo(new[] { 0, 1, 2, 3, 4 }));
            Assert.That(Elements(layout)[4], Is.SameAs(before[4]));

            layout.Definition.pitches.firstStep = -2;
            layout.Definition.pitches.stepCount = 10;
            counting = new CountingFactory();
            layout.Rebuild(counting);
            Assert.That(counting.Made, Is.EqualTo(5), "steps -2, -1, 5, 6, 7");
            Assert.That(Elements(layout)[0], Is.SameAs(before[0]));
        }

        [Test]
        public void AChangeOfScaleRetunesTheSameObjects()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 7));
            Dictionary<int, PitchedElement> before = Elements(layout);
            layout.Definition.pitches.scale = "thaat-bhairav";
            layout.Rebuild();
            Dictionary<int, PitchedElement> after = Elements(layout);
            Assert.That(after[1], Is.SameAs(before[1]));
            Assert.That(after[1].GetComponent<ContactPitch>().Pitch, Is.EqualTo(61f));
            Assert.That(after[1].Label, Is.EqualTo("komal Re"));
        }

        [Test]
        public void APinnedObjectAndATypedPitchSurviveAChangeOfScaleAndOfRange()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 8));
            PitchedElement three = layout.ElementOf(3);
            three.transform.localPosition = new Vector3(0.1f, 0.2f, 0.3f);
            layout.PinWhereItIs(three);
            layout.OverridePitch(5, "440Hz");
            layout.Rebuild();
            Assert.That(layout.ElementOf(5).GetComponent<ContactPitch>().Pitch, Is.EqualTo(69f).Within(1e-4f));

            layout.Definition.pitches.scale = "thaat-bhairav";
            layout.Definition.pitches.firstStep = -3;
            layout.Definition.pitches.stepCount = 14;
            layout.Rebuild();
            Assert.That(layout.ElementOf(3), Is.SameAs(three));
            Assert.That(three.transform.localPosition, Is.EqualTo(new Vector3(0.1f, 0.2f, 0.3f)));
            Assert.That(three.Pinned, Is.True);
            Assert.That(layout.ElementOf(5).Pitch, Is.EqualTo(69f).Within(1e-4f), "a typed pitch is kept");
            Assert.That(layout.ElementOf(5).PitchText, Is.EqualTo("440Hz"));
            Assert.That(layout.ElementOf(4).Pitch, Is.EqualTo(67f), "the others follow the scale");

            Assert.That(layout.ClearOverrides(new[] { 3 }), Is.EqualTo(1));
            layout.Rebuild();
            Assert.That(layout.ElementOf(3).Pinned, Is.False);
            Assert.That(layout.ElementOf(3).transform.localPosition, Is.EqualTo(layout.Slots.Single(s => s.Id == 3).Position));
            Assert.That(layout.ClearOverrides(), Is.EqualTo(1));
        }

        [Test]
        public void AMutedSlotKeepsItsObjectAndWritesNothing()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, count: 4);
            d.overrides.Add(new SlotOverride { id = 2, parts = OverrideParts.Muted });
            PitchedLayout layout = Make(d);
            Assert.That(layout.ElementOf(2).Muted, Is.True);
            Assert.That(layout.ElementOf(2).GetComponent<TouchSource>().enabled, Is.False);
            Assert.That(layout.ElementOf(1).GetComponent<TouchSource>().enabled, Is.True);
        }

        [Test]
        public void ATemplateThatChangesItsKindOfContactOrItsShapeRemakesItsObjects()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 3));
            PitchedElement first = layout.ElementOf(0);
            layout.Definition.templates[0].contact = ContactKind.Collision;
            layout.Definition.templates[0].shape = TemplateShape.Cylinder;
            layout.Rebuild();
            PitchedElement remade = layout.ElementOf(0);
            Assert.That(remade, Is.Not.SameAs(first));
            Assert.That(first == null, Is.True, "the old object is gone");
            Assert.That(remade.GetComponent<CollisionChannelSource>().ChannelName, Is.EqualTo("layout-strike"));
            Assert.That(remade.GetComponent<TouchSource>(), Is.Null);
            Assert.That(remade.GetComponent<MeshFilter>().sharedMesh.name, Does.Contain("Cylinder"));
            Assert.That(layout.transform.childCount, Is.EqualTo(3));
        }

        [Test]
        public void TwoClassesTakeTwoTemplates()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Keyboard, count: 8);
            d.templates.Add(new ElementTemplate { name = "black", size = new Vector3(0.012f, 0.03f, 0.09f) });
            d.classTemplates.Add(new ClassTemplate { classIndex = 1, template = "black" });
            PitchedLayout layout = Make(d);
            Assert.That(layout.ElementOf(1).Template, Is.EqualTo("black"));
            Assert.That(layout.ElementOf(1).name, Does.StartWith("black 1"));
            Assert.That(layout.ElementOf(0).Template, Is.EqualTo("key"));
        }

        [Test]
        public void AnObjectDuplicatedByHandIsRemovedAndOneDeletedByHandIsMadeAgain()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 4));
            Object.Instantiate(layout.ElementOf(1).gameObject, layout.transform);
            Object.DestroyImmediate(layout.ElementOf(2).gameObject);
            layout.Rebuild();
            Assert.That(layout.transform.childCount, Is.EqualTo(4));
            Assert.That(Elements(layout).Keys, Is.EquivalentTo(new[] { 0, 1, 2, 3 }));
        }

        [Test]
        public void TheChannelsAreCheckedOnTheHubAndTheMissingOnesCanBeAdded()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, count: 2);
            d.templates.Add(new ElementTemplate { name = "bar", contact = ContactKind.Collision });
            GameObject hubObject = new("Hub");
            ControlChannelHub hub = hubObject.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Game, true, new ChannelDeclaration("layout-touch", ChannelSchemas.TouchName, "", 4, 8));
            PitchedLayout layout = Make(d);
            Assert.That(layout.FindHub(), Is.SameAs(hub));
            List<string> problems = new();
            layout.CheckChannels(hub, problems);
            Assert.That(problems.Count, Is.EqualTo(2));
            Assert.That(problems[0], Does.Contain("carries no pitch"));
            Assert.That(problems[1], Does.Contain("'layout-strike' is not declared"));

            List<ChannelDeclaration> rows = layout.WithMissingChannels(hub);
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[1].schema, Is.EqualTo(ChannelSchemas.PitchedCollisionName));
            hub.SetDeclarations(new[] { new ChannelDeclaration("layout-touch", ChannelSchemas.PitchedTouchName, "", 4, 8), rows[1] });
            problems.Clear();
            layout.CheckChannels(hub, problems);
            Assert.That(problems, Is.Empty);
            Assert.That(layout.WithMissingChannels(hub), Is.Null);

            layout.Definition.channels.touch = "layout.touch";
            problems.Clear();
            layout.CheckChannels(hub, problems);
            Assert.That(problems.Single(), Does.Contain("not a channel name a hub takes"));
        }

        // ------------------------------------------------------------------ the Editor

        [Test]
        public void AChangeInTheEditorIsOneUndoStepAndUndoGivesBackTheObjects()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 4), LayoutEditorHooks.Factory);
            Undo.IncrementCurrentGroup();
            Dictionary<int, PitchedElement> before = Elements(layout);
            Vector3 end = layout.Definition.line.end;
            float x3 = before[3].transform.localPosition.x;

            LayoutEditorHooks.Change(layout, "Widen", d =>
            {
                d.pitches.stepCount = 7;
                d.line.end = new Vector3(2f, 0f, 0f);
            });
            Assert.That(layout.transform.childCount, Is.EqualTo(7));
            Assert.That(layout.ElementOf(3).transform.localPosition.x, Is.Not.EqualTo(x3));

            Undo.PerformUndo();
            Assert.That(layout.Definition.pitches.stepCount, Is.EqualTo(4));
            Assert.That(layout.Definition.line.end, Is.EqualTo(end));
            Assert.That(layout.transform.childCount, Is.EqualTo(4), "the three made are gone in the same step");
            Assert.That(layout.ElementOf(3), Is.SameAs(before[3]));
            Assert.That(layout.ElementOf(3).transform.localPosition.x, Is.EqualTo(x3).Within(1e-5f), "and the moves undone with them");
            Assert.That(layout.NeedsRebuild, Is.False);

            Undo.PerformRedo();
            Assert.That(layout.transform.childCount, Is.EqualTo(7));
        }

        [Test]
        public void APrefabTemplateStaysLinkedToItsPrefab()
        {
            const string path = TestAssets.Folder + "/LayoutTestPrefab.prefab";
            GameObject source = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            source.AddComponent<InteractionEndpoint>();
            source.AddComponent<CollisionChannelSource>();
            TestAssets.Begin();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(source, path);
            Object.DestroyImmediate(source);
            try
            {
                LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Ring, count: 5);
                d.templates[0].prefab = prefab;
                PitchedLayout layout = Make(d, LayoutEditorHooks.Factory);
                PitchedElement e = layout.ElementOf(2);
                Assert.That(PrefabUtility.IsPartOfPrefabInstance(e.gameObject), Is.True);
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(e.gameObject), Is.SameAs(prefab));
                Assert.That(e.GetComponent<ContactPitch>().Pitch, Is.EqualTo(e.Pitch));
                Assert.That(e.GetComponent<CollisionChannelSource>().ChannelName, Is.EqualTo("layout-strike"));
                layout.ContactKinds(out bool touch, out bool collision);
                Assert.That((touch, collision), Is.EqualTo((false, true)));
            }
            finally
            {
                TestAssets.Clear();
            }
        }
    }
}
