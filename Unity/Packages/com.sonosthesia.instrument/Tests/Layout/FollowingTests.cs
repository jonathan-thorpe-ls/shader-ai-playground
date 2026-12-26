using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// A layout follows its properties (Phase 3 M2, its plan §5.1): every property of the
    /// definition, found by walking it; the assets it names; the library's files; in Edit Mode in
    /// one undo step and in Play Mode; many changes one rebuild; and a scene saved by Phase 2 left
    /// clean by the change of the hash.
    /// </summary>
    public sealed class FollowingTests
    {
        private const string Fixture = "Packages/com.sonosthesia.instrument/Tests/Layout/Fixtures/Phase2Layouts.unity";

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestAssets.Begin();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestAssets.Clear();
        }

        private static PitchedLayout Make(LayoutDefinition d, PitchLibrary library = null)
        {
            GameObject root = new("Layout");
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, library != null ? library : ArrangementTests.Library);
            layout.Rebuild(LayoutEditorHooks.Factory);
            return layout;
        }

        /// <summary>What an object is, read from the scene and not through the layout.</summary>
        private static string StateOf(PitchedElement e)
        {
            Transform t = e.transform;
            TouchSource touch = e.GetComponent<TouchSource>();
            CollisionChannelSource strike = e.GetComponent<CollisionChannelSource>();
            ContactProfile profile = e.GetComponent<ContactProfile>();
            return $"{e.Id} {e.name} at {t.localPosition:F5} {t.localRotation:F5} size {t.localScale:F6} pitch {e.GetComponent<ContactPitch>().Pitch:F4} {e.Label} {e.PitchText} " +
                   $"mesh {e.GetComponent<MeshFilter>().sharedMesh.name} material {e.GetComponent<Renderer>().sharedMaterial.name} colour {e.Color} " +
                   $"touch {(touch != null ? touch.ChannelName + touch.enabled : "-")} strike {(strike != null ? strike.ChannelName + strike.enabled : "-")} " +
                   $"profile {(profile != null ? $"{profile.Sharpness:F3} {profile.Hardness:F3}" : "-")}";
        }

        private static string[] StateOf(PitchedLayout layout)
        {
            List<PitchedElement> elements = new();
            layout.GetElements(elements);
            return elements.Select(StateOf).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        }

        /// <summary>The state of a layout made afresh from the same definition, by the run-time factory.</summary>
        private static string[] Afresh(PitchedLayout layout)
        {
            GameObject root = new("Afresh");
            PitchedLayout made = root.AddComponent<PitchedLayout>();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(layout), made);
            made.Configure(made.Definition, layout.Library);
            made.Rebuild(RuntimeElementFactory.Instance);
            string[] state = StateOf(made);
            Object.DestroyImmediate(root);
            return state;
        }

        // ------------------------------------------------------------------ every property

        /// <summary>A definition in which as much as possible is in use, so that a change shows.</summary>
        private static LayoutDefinition Rich(ArrangementKind kind)
        {
            LayoutDefinition d = ArrangementTests.Definition(kind, "ionian", 0, 7);
            d.templates[0].material = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.sonosthesia.instrument/Tests/Layout/Fixtures/Phase2Material.mat");
            d.templates.Add(new ElementTemplate { name = "other", size = new Vector3(0.03f, 0.05f, 0.06f), contact = ContactKind.Collision });
            d.classTemplates.Add(new ClassTemplate { classIndex = 1, template = "other" });
            d.sizeByPitch.mode = SizeMode.Bar;
            d.order.mode = OrderMode.Generator;
            d.order.generator = 3;
            d.order.manual.AddRange(new[] { 1, 0 });
            d.line.bend = 30f;
            d.free.slots.Add(new FreeSlot { id = 1, name = "one", pitch = new TypedPitch("D4", 62f) });
            d.free.slots.Add(new FreeSlot { id = 2, name = "two", position = Vector3.right, classIndex = 1, pitch = new TypedPitch("E4", 64f) });
            d.overrides.Add(new SlotOverride
            {
                id = 2, parts = OverrideParts.Pose | OverrideParts.Size | OverrideParts.Pitch | OverrideParts.Template,
                position = Vector3.up, size = new Vector3(0.1f, 0.2f, 0.3f), pitch = new TypedPitch("F4", 65f), template = "other",
            });
            return d;
        }

        /// <summary>Changes a property to another value of its kind; false for one that only holds others.</summary>
        private static bool Alter(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: p.intValue += 1; return true;
                case SerializedPropertyType.ArraySize: p.intValue += 1; return true;
                case SerializedPropertyType.Boolean: p.boolValue = !p.boolValue; return true;
                case SerializedPropertyType.Float: p.floatValue = p.floatValue > 0.5f ? p.floatValue * 0.9f : p.floatValue + 0.07f; return true;
                case SerializedPropertyType.Enum: p.intValue = p.propertyPath.EndsWith(".parts") ? p.intValue ^ (int)OverrideParts.Muted : (p.intValue + 1) % p.enumNames.Length; return true;
                case SerializedPropertyType.String:
                    p.stringValue = p.propertyPath.EndsWith(".tuning") ? "24-edo" : p.propertyPath.EndsWith("pitches.scale") ? "aeolian" :
                        p.propertyPath.EndsWith(".rows") ? "lydian" : p.propertyPath.EndsWith(".text") ? "G4" :
                        p.propertyPath.EndsWith("emplate") ? (p.stringValue == "other" ? "key" : "other") : p.stringValue + "-b";
                    return true;
                case SerializedPropertyType.Vector2: p.vector2Value += new Vector2(0.03f, 0.04f); return true;
                case SerializedPropertyType.Vector3: p.vector3Value += new Vector3(0.03f, 0.02f, 0.04f); return true;
                case SerializedPropertyType.Quaternion: p.quaternionValue = Quaternion.Euler(10f, 20f, 30f) * p.quaternionValue; return true;
                case SerializedPropertyType.Color: p.colorValue = new Color(1f - p.colorValue.r, p.colorValue.g * 0.5f, 0.3f, 1f); return true;
                case SerializedPropertyType.AnimationCurve: p.animationCurveValue = AnimationCurve.Linear(0f, 0.7f, 1f, 0.2f); return true;
                case SerializedPropertyType.ObjectReference: return true; // Swapped in tests of their own.
                default: return false;
            }
        }

        /// <summary>What is changed and shows nothing, and why. A property that is neither here nor followed fails the test.</summary>
        private static string WhyUnseen(string path, ArrangementKind kind)
        {
            string p = path.Substring("definition.".Length);
            foreach ((string block, ArrangementKind owner) in new[]
                     {
                         ("line.", ArrangementKind.Line), ("keyboard.", ArrangementKind.Keyboard), ("grid.", ArrangementKind.Grid), ("ring.", ArrangementKind.Ring),
                         ("spiral.", ArrangementKind.Spiral), ("dome.", ArrangementKind.Dome), ("free.", ArrangementKind.Free),
                         ("curve.", ArrangementKind.Curve), ("twoCurves.", ArrangementKind.TwoCurves),
                     })
                if (p.StartsWith(block)) return owner == kind ? null : "the block of another arrangement";
            if (p.EndsWith(".note")) return "worked out from its text";
            return null;
        }

        [Test]
        public void EveryPropertyChangedMovesTheObjectsInOneUndoStep([Values] ArrangementKind kind)
        {
            PitchedLayout layout = Make(Rich(kind));
            string[] before = StateOf(layout);
            Assert.That(before, Is.EqualTo(Afresh(layout)), "as made");
            List<string> paths = new();
            SerializedObject walked = new(layout);
            SerializedProperty at = walked.FindProperty("definition");
            SerializedProperty end = at.GetEndProperty();
            for (bool enter = true; at.Next(enter) && !SerializedProperty.EqualContents(at, end);)
            {
                paths.Add(at.propertyPath);
                enter = at.propertyType is SerializedPropertyType.Generic;
            }
            int followed = 0, unseen = 0, still = 0;
            List<string> stillPaths = new();
            foreach (string path in paths)
            {
                SerializedObject so = new(layout);
                SerializedProperty p = so.FindProperty(path);
                if (p == null || !Alter(p)) continue;
                Undo.IncrementCurrentGroup();
                if (!so.ApplyModifiedProperties()) continue;
                string why = WhyUnseen(path, kind);
                if (why == null) Assert.That(layout.NeedsRebuild, Is.True, $"{path}: the change is seen");
                LayoutEditorHooks.Flush();
                Assert.That(layout.NeedsRebuild, Is.False, path);
                string[] after = StateOf(layout);
                Assert.That(after, Is.EqualTo(Afresh(layout)), $"{path}: the objects are what the solver gives");
                if (why != null) unseen++;
                else if (after.SequenceEqual(before)) { still++; stillPaths.Add(path); }
                else followed++;
                Undo.PerformUndo();
                LayoutEditorHooks.Flush();
                Assert.That(StateOf(layout), Is.EqualTo(before), $"{path}: one undo puts the objects back");
            }
            TestContext.WriteLine($"{kind}: {followed} followed; {unseen} of blocks not in use or worked out; {still} in use and changing nothing here: {string.Join(", ", stillPaths)}");
            Assert.That(followed, Is.GreaterThan(25));
        }

        [Test]
        public void AFieldAddedToTheDefinitionRaisesTheRuleOfTheHash()
        {
            // The names the hash of each arrangement reads. When this fails, raise PitchedLayout.HashRule and write the new list here.
            uint hash = 2166136261u;
            HashSet<Type> seen = new();
            void Walk(Type type)
            {
                if (type.Namespace != typeof(LayoutDefinition).Namespace || !type.IsClass || !seen.Add(type)) return;
                foreach (System.Reflection.FieldInfo f in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    // A new block of a new arrangement changes no hash of the others.
                    if (type == typeof(LayoutDefinition) && !Shared.Contains(f.Name)) continue;
                    foreach (char c in $"{type.Name}.{f.Name};") hash = (hash ^ c) * 16777619u;
                    Walk(f.FieldType.IsGenericType ? f.FieldType.GetGenericArguments()[0] : f.FieldType);
                }
            }
            Walk(typeof(LayoutDefinition));
            Assert.That((PitchedLayout.HashRule, hash), Is.EqualTo((1, FieldsOfRuleOne)), "a field the hash covers was added or renamed: raise PitchedLayout.HashRule");
        }

        private const uint FieldsOfRuleOne = 4270341256u;
        private static readonly string[] Shared =
        {
            "pitches", "arrangement", "line", "keyboard", "grid", "ring", "spiral", "dome", "free", "order", "sizeByPitch",
            "templates", "defaultTemplate", "classTemplates", "channels", "colors", "overrides",
        };

        // ------------------------------------------------------------------ assets

        [Test]
        public void AnotherMaterialAnotherPrefabOfTheSameNameAndNoneAreFollowed()
        {
            Material red = new(Shader.Find("Universal Render Pipeline/Lit")) { name = "Red" }, blue = new(red) { name = "Blue" };
            GameObject one = GameObject.CreatePrimitive(PrimitiveType.Sphere), two = GameObject.CreatePrimitive(PrimitiveType.Cube);
            AssetDatabase.CreateFolder(TestAssets.Folder, "A");
            AssetDatabase.CreateFolder(TestAssets.Folder, "B");
            GameObject first = PrefabUtility.SaveAsPrefabAsset(one, TestAssets.Folder + "/A/Piece.prefab");
            GameObject second = PrefabUtility.SaveAsPrefabAsset(two, TestAssets.Folder + "/B/Piece.prefab");
            Object.DestroyImmediate(one);
            Object.DestroyImmediate(two);
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 3));
            Material plain = layout.ElementOf(1).GetComponent<Renderer>().sharedMaterial;

            void Set(string field, Object value)
            {
                Undo.IncrementCurrentGroup();
                SerializedObject so = new(layout);
                so.FindProperty("definition.templates.Array.data[0]." + field).objectReferenceValue = value;
                so.ApplyModifiedProperties();
                Assert.That(layout.NeedsRebuild, Is.True, $"{field}: {value}");
                LayoutEditorHooks.Flush();
                Assert.That(layout.NeedsRebuild, Is.False);
            }

            PitchedElement kept = layout.ElementOf(1);
            Set("material", red);
            Assert.That(layout.ElementOf(1).GetComponent<Renderer>().sharedMaterial, Is.EqualTo(red));
            Set("material", blue);
            Assert.That(layout.ElementOf(1).GetComponent<Renderer>().sharedMaterial, Is.EqualTo(blue));
            Set("material", null);
            Assert.That(layout.ElementOf(1).GetComponent<Renderer>().sharedMaterial, Is.EqualTo(plain), "none: its primitive's own again");
            Assert.That(layout.ElementOf(1), Is.SameAs(kept), "never made again for a material");

            Set("prefab", first);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(layout.ElementOf(1).gameObject), Is.EqualTo(first));
            Set("prefab", second);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(layout.ElementOf(1).gameObject), Is.EqualTo(second), "another prefab of the same name");
            Assert.That(layout.transform.childCount, Is.EqualTo(3), "the objects of the first are gone, not hidden");
            Undo.PerformUndo();
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(layout.ElementOf(1).gameObject), Is.EqualTo(first));
            Assert.That(layout.NeedsRebuild, Is.False);
            Object.DestroyImmediate(red);
            Object.DestroyImmediate(blue);
        }

        private static IEnumerator Until(Func<bool> done)
        {
            double end = EditorApplication.timeSinceStartup + 3.0;
            while (!done() && EditorApplication.timeSinceStartup < end) yield return null;
        }

        private static string Scala(params string[] degrees) => $"! t.scl\ntest\n {degrees.Length}\n!\n" + string.Join("\n", degrees.Select(d => " " + d)) + "\n";

        [UnityTest]
        public IEnumerator ATuningFileImportedAgainRetunesTheLayoutsThatUseItAndNoOther()
        {
            const string path = TestAssets.Folder + "/mine.scl";
            File.WriteAllText(path, Scala("300.", "700.", "2/1"));
            AssetDatabase.ImportAsset(path);
            PitchLibrary library = ScriptableObject.CreateInstance<PitchLibrary>();
            library.Set(new[] { AssetDatabase.LoadAssetAtPath<TuningAsset>(path) }, Array.Empty<ScaleAsset>());
            AssetDatabase.CreateAsset(library, TestAssets.Folder + "/Library.asset");
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "", count: 4);
            d.pitches.tuning = "mine";
            PitchedLayout uses = Make(d, library), other = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 4));
            yield return null;
            Assert.That(uses.ElementOf(1).Pitch, Is.EqualTo(63f).Within(1e-3f));
            int usesVersion = uses.Version, otherVersion = other.Version;
            PitchedElement one = uses.ElementOf(1);

            File.WriteAllText(path, Scala("400.", "700.", "2/1"));
            AssetDatabase.ImportAsset(path);
            yield return Until(() => uses.Version > usesVersion);
            Assert.That(uses.ElementOf(1).Pitch, Is.EqualTo(64f).Within(1e-3f), "retuned");
            Assert.That(uses.ElementOf(1), Is.SameAs(one));
            Assert.That(one.GetComponent<ContactPitch>().Pitch, Is.EqualTo(64f).Within(1e-3f));

            usesVersion = uses.Version;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(uses.Version, Is.EqualTo(usesVersion), "imported again with nothing changed: left alone");
            Assert.That(other.Version, Is.EqualTo(otherVersion), "a layout of another library is left alone");
        }

        // ------------------------------------------------------------------ one rebuild, one way in

        [Test]
        public void ManyChangesBetweenTwoUpdatesAreOneRebuild()
        {
            PitchedLayout layout = Make(ArrangementTests.Definition(ArrangementKind.Line, count: 5));
            int version = layout.Version;
            for (int i = 1; i <= 10; i++)
            {
                SerializedObject so = new(layout);
                so.FindProperty("definition.line.bend").floatValue = 10f * i;
                so.ApplyModifiedProperties();
            }
            Assert.That(layout.Version, Is.EqualTo(version), "nothing yet");
            LayoutEditorHooks.Flush();
            Assert.That(layout.Version, Is.EqualTo(version + 1));
            Assert.That(StateOf(layout), Is.EqualTo(Afresh(layout)));
            LayoutEditorHooks.Flush();
            Assert.That(layout.Version, Is.EqualTo(version + 1), "and no more");
        }

        // ------------------------------------------------------------------ a scene of Phase 2

        [UnityTest]
        public IEnumerator S4_ASceneSavedByPhase2StaysCleanUntilItIsChanged()
        {
            Scene scene = EditorSceneManager.OpenScene(Fixture, OpenSceneMode.Single);
            for (int i = 0; i < 5; i++) yield return null;
            LayoutEditorHooks.Flush();
            Assert.That(scene.isDirty, Is.False, "opened");
            PitchedLayout[] layouts = scene.GetRootGameObjects().Select(r => r.GetComponent<PitchedLayout>()).Where(l => l != null).ToArray();
            Assert.That(layouts.Length, Is.EqualTo(3));
            foreach (PitchedLayout layout in layouts)
            {
                Assert.That(new SerializedObject(layout).FindProperty("builtRule").intValue, Is.Zero, "saved before there was a rule: the fixture is Phase 2's");
                Assert.That(layout.NeedsRebuild, Is.False, layout.name);
                Selection.activeGameObject = layout.gameObject;
                for (int i = 0; i < 3; i++) yield return null;
                Selection.activeGameObject = layout.transform.GetChild(1).gameObject;
                for (int i = 0; i < 3; i++) yield return null;
            }
            LayoutEditorHooks.RequestLayoutsBehindTheirLibrary();
            LayoutEditorHooks.Flush();
            Assert.That(scene.isDirty, Is.False, "selected, and the library imported again");

            // Then changed: it follows, in one undo step, and undone it is as it was found.
            foreach (PitchedLayout layout in layouts)
            {
                PitchedElement kept = layout.transform.GetChild(1).GetComponent<PitchedElement>();
                float pitch = kept.Pitch;
                Undo.IncrementCurrentGroup();
                SerializedObject so = new(layout);
                so.FindProperty("definition.pitches.root.text").stringValue = "E4";
                so.ApplyModifiedProperties();
                Assert.That(layout.NeedsRebuild, Is.True, layout.name);
                LayoutEditorHooks.Flush();
                Assert.That(kept != null, Is.True, $"{layout.name}: retuned, not made again");
                Assert.That(kept.Pitch, Is.Not.EqualTo(pitch), layout.name);
                Undo.PerformUndo();
                Assert.That(kept.Pitch, Is.EqualTo(pitch), layout.name);
                Assert.That(layout.NeedsRebuild, Is.False, $"{layout.name}: undone, as it was found");
            }
        }

        // ------------------------------------------------------------------ Play Mode

        /// <summary>A sample in Play Mode, changed as the Inspector does: followed in the next updates, no object leaked, an object kept unless its shape changed.</summary>
        [UnityTest]
        public IEnumerator InPlayModeAChangeInTheInspectorIsFollowedAndNothingLeaks()
        {
            const string path = TestAssets.Folder + "/Following.unity";
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, count: 6);
            Make(d);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path);
            yield return new EnterPlayMode();
            PitchedLayout layout = Object.FindAnyObjectByType<PitchedLayout>();
            int version = layout.Version;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(layout.Version, Is.EqualTo(version), "starting a scene makes nothing again");
            PitchedElement kept = layout.ElementOf(2);
            (string path, Action<SerializedProperty> change, bool keeps)[] changes =
            {
                ("definition.line.bend", p => p.floatValue = 90f, true),
                ("definition.pitches.scale", p => p.stringValue = "aeolian", true),
                ("definition.templates.Array.data[0].size", p => p.vector3Value = new Vector3(0.02f, 0.05f, 0.1f), true),
                ("definition.pitches.stepCount", p => p.intValue = 9, true),
                ("definition.arrangement", p => p.intValue = (int)ArrangementKind.Ring, true),
                ("definition.pitches.stepCount", p => p.intValue = 4, true),
                ("definition.templates.Array.data[0].shape", p => p.intValue = (int)TemplateShape.Cylinder, false),
            };
            foreach ((string property, Action<SerializedProperty> change, bool keeps) in changes)
            {
                version = layout.Version;
                SerializedObject so = new(layout);
                change(so.FindProperty(property));
                so.ApplyModifiedProperties();
                yield return Until(() => layout.Version > version);
                yield return null;
                Assert.That(layout.Version, Is.EqualTo(version + 1), property);
                Assert.That(StateOf(layout).Length, Is.EqualTo(layout.Slots.Count), property);
                Assert.That(layout.CountBehind(), Is.Zero, property);
                Assert.That(Object.FindObjectsByType<PitchedElement>(FindObjectsInactive.Include).Length, Is.EqualTo(layout.Slots.Count), $"{property}: no object left over");
                Assert.That(ReferenceEquals(kept, layout.ElementOf(2)), Is.EqualTo(keeps), $"{property}: an object is made again only for another shape");
                foreach (LayoutSlot slot in layout.Slots)
                    Assert.That(layout.ElementOf(slot.Id).gameObject.activeInHierarchy, Is.True, property);
            }
            yield return new ExitPlayMode();
            layout = Object.FindAnyObjectByType<PitchedLayout>();
            Assert.That(layout.transform.childCount, Is.EqualTo(6), "not kept when it stops, as in the rest of Unity");
        }

        /// <summary>
        /// The Inspector does not solve again what a rebuild solved (M10), so it must notice what
        /// changes a layout without one: an undo, a redo, an object moved by hand.
        /// </summary>
        [UnityTest]
        public IEnumerator TheInspectorShowsTheLayoutAsItIsAfterAChangeAnUndoAndARedo()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "ionian", 0, 8);
            PitchedLayout layout = new GameObject("Layout").AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            layout.Rebuild(LayoutEditorHooks.Factory);
            EditorWindow window = ScriptableObject.CreateInstance<EditorWindow>();
            UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(layout);
            try
            {
                window.Show();
                window.rootVisualElement.Add(editor.CreateInspectorGUI());
                Label summary = window.rootVisualElement.Q<Label>("pitch-summary");
                HelpBox Box(string part) => window.rootVisualElement.Query<HelpBox>().Where(b => b.text.Contains(part)).First();
                bool Shows(string part) => Box(part)?.style.display.value == DisplayStyle.Flex;
                IEnumerator Frames()
                {
                    for (int i = 0; i < 20; i++) { window.Repaint(); yield return null; }
                }
                yield return Frames();
                Assert.That(summary.text, Does.StartWith("8 slots"));
                Assert.That(Shows("overlap"), Is.False);

                LayoutEditorHooks.Change(layout, "Pack", q =>
                {
                    q.pitches.stepCount = 12;
                    q.templates[0].size = new Vector3(0.3f, 0.02f, 0.2f);
                });
                Assert.That(summary.text, Does.StartWith("12 slots"), "at once");
                Assert.That(Shows("overlap"), Is.True);
                yield return Frames();
                Assert.That(summary.text, Does.StartWith("12 slots"));
                Undo.PerformUndo();
                yield return Frames();
                Assert.That(summary.text, Does.StartWith("8 slots"), "undone");
                Assert.That(Shows("overlap"), Is.False);
                Assert.That(Shows("not as the layout would make"), Is.False);
                Undo.PerformRedo();
                yield return Frames();
                Assert.That(summary.text, Does.StartWith("12 slots"), "redone");
                Assert.That(Shows("overlap"), Is.True);
                Assert.That(Shows("not as the layout would make"), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(editor);
                window.Close();
            }
        }
    }
}
