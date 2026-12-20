using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument.Layout.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// Spike S1 kept as tests (plan §5.1, rule 6): a scene with a layout opened and selected stays
    /// clean; a field changed as the Inspector changes it makes the layout again in one undo step;
    /// a layout inside a prefab can be made, and narrowed and widened on an instance.
    /// </summary>
    public sealed class LayoutEditorTests
    {
        private const string Folder = "Assets/Tests/VirtualInstrument";
        private const string ScenePath = Folder + "/LayoutEditorTest.unity";
        private const string PrefabPath = Folder + "/LayoutEditorTest.prefab";

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void TearDown()
        {
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(ScenePath);
            AssetDatabase.DeleteAsset(PrefabPath);
        }

        private static PitchedLayout Make(LayoutDefinition d)
        {
            GameObject root = new("Layout");
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            layout.Rebuild(LayoutEditorHooks.Factory);
            return layout;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>
        /// Editor updates until the layout was made again, or two seconds. The rebuild is a delayed
        /// call, which a test frame does not always reach in a set number of frames.
        /// </summary>
        private static IEnumerator UntilRebuilt(PitchedLayout layout)
        {
            double end = EditorApplication.timeSinceStartup + 2.0;
            while (layout.NeedsRebuild && EditorApplication.timeSinceStartup < end) yield return null;
        }

        [UnityTest]
        public IEnumerator ASceneWithALayoutStaysCleanWhenOpenedAndSelected()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Keyboard, "raga-bhairav", count: 15);
            d.templates.Add(new ElementTemplate { name = "black", size = new Vector3(0.012f, 0.03f, 0.09f) });
            d.classTemplates.Add(new ClassTemplate { classIndex = 1, template = "black" });
            PitchedLayout made = Make(d);
            made.OverridePitch(4, "+50c");
            made.Rebuild(LayoutEditorHooks.Factory);
            Assert.That(EditorSceneManager.SaveScene(made.gameObject.scene, ScenePath), Is.True);

            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            yield return Frames(5);
            Assert.That(scene.isDirty, Is.False, "opening");
            PitchedLayout layout = Object.FindAnyObjectByType<PitchedLayout>();
            Assert.That(layout.NeedsRebuild, Is.False);
            Selection.activeGameObject = layout.gameObject;
            yield return Frames(5);
            Selection.activeGameObject = layout.transform.GetChild(3).gameObject;
            yield return Frames(5);
            Assert.That(scene.isDirty, Is.False, "selecting");
        }

        [UnityTest]
        public IEnumerator AFieldChangedAsTheInspectorDoesRebuildsInOneUndoStep()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 5));
            yield return Frames(2);
            Undo.IncrementCurrentGroup();
            SerializedObject so = new(layout);
            so.FindProperty("definition.pitches.stepCount").intValue = 9;
            so.ApplyModifiedProperties();
            Assert.That(layout.NeedsRebuild, Is.True);
            yield return UntilRebuilt(layout);
            Assert.That(layout.NeedsRebuild, Is.False, "made again in an Editor update");
            Assert.That(layout.transform.childCount, Is.EqualTo(9));
            Undo.PerformUndo();
            yield return null;
            yield return UntilRebuilt(layout);
            Assert.That(layout.Definition.pitches.stepCount, Is.EqualTo(5));
            Assert.That(layout.transform.childCount, Is.EqualTo(5), "one undo step takes back the field and the objects");
        }

        [Test]
        public void ALayoutInsideAPrefabIsMadeInThePrefabAndNarrowedAndWidenedOnAnInstance()
        {
            PitchedLayout made = Make(ArrangementTests.Definition(ArrangementKind.Ring, count: 6));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(made.gameObject, PrefabPath);
            Object.DestroyImmediate(made.gameObject);

            // Edited as an asset: made again inside the prefab's contents and saved.
            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            PitchedLayout inside = contents.GetComponent<PitchedLayout>();
            inside.Definition.pitches.stepCount = 8;
            inside.Rebuild(LayoutEditorHooks.Factory);
            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
            Assert.That(prefab.transform.childCount, Is.EqualTo(8));

            // An instance: narrowed, its prefab's children are put away, not removed; widened, they come back.
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PitchedLayout layout = instance.GetComponent<PitchedLayout>();
            Assert.That(layout.NeedsRebuild, Is.False);
            LayoutEditorHooks.Change(layout, "Narrow", d => d.pitches.stepCount = 4);
            Assert.That(instance.transform.childCount, Is.EqualTo(8));
            Assert.That(instance.transform.Cast<Transform>().Count(t => t.gameObject.activeSelf), Is.EqualTo(4));
            LayoutEditorHooks.Change(layout, "Widen", d => d.pitches.stepCount = 10);
            Assert.That(instance.transform.Cast<Transform>().Count(t => t.gameObject.activeSelf), Is.EqualTo(10));
            Assert.That(instance.transform.childCount, Is.EqualTo(10), "two added to the instance");
            Assert.That(layout.ElementOf(9).GetComponent<ContactPitch>().Pitch, Is.EqualTo(layout.Slots.Single(s => s.Id == 9).Pitch));
            Assert.That(PrefabUtility.IsAddedGameObjectOverride(layout.ElementOf(9).gameObject), Is.True);
            Assert.That(PrefabUtility.IsPartOfPrefabInstance(layout.ElementOf(2).gameObject), Is.True);
        }
    }
}
