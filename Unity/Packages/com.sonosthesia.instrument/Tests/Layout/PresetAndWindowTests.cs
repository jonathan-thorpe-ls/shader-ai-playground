using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Instrument.Pitch;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Sonosthesia.Testing;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// Plan M10: the five shipped templates, the eight presets (each solves and makes its
    /// objects; the assets in the package are what the code makes), a layout made from a preset in
    /// one undo step, a layout saved as a preset and read back, and the window's library and
    /// presets.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PresetAndWindowTests
    {
        private const string SavedPath = TestAssets.Folder + "/SavedPreset.asset";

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
            foreach (PitchedLayoutWindow w in Resources.FindObjectsOfTypeAll<PitchedLayoutWindow>()) w.Close();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TestAssets.Clear();
        }

        private static List<PitchedElement> Elements(PitchedLayout layout)
        {
            List<PitchedElement> elements = new();
            layout.GetElements(elements);
            return elements;
        }

        private static PitchedLayout Make(LayoutDefinition d)
        {
            GameObject root = new("Layout");
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            layout.Rebuild(RuntimeElementFactory.Instance);
            return layout;
        }

        // ------------------------------------------------------------------ templates

        [Test]
        public void TheFiveShippedTemplatesAreWhatTheirNamesSay()
        {
            Assert.That(ElementTemplates.Names, Is.EqualTo(new[] { "key", "bar", "string", "pad", "drum head" }));
            var expected = new Dictionary<string, (TemplateShape shape, ContactKind contact)>
            {
                ["key"] = (TemplateShape.Cube, ContactKind.Touch),
                ["bar"] = (TemplateShape.Cube, ContactKind.Collision),
                ["string"] = (TemplateShape.Cylinder, ContactKind.Touch),
                ["pad"] = (TemplateShape.Cube, ContactKind.Touch),
                ["drum head"] = (TemplateShape.Cylinder, ContactKind.Collision),
            };
            foreach (string name in ElementTemplates.Names)
            {
                ElementTemplate t = ElementTemplates.Make(name);
                Assert.That(t.name, Is.EqualTo(name));
                Assert.That((t.shape, t.contact), Is.EqualTo(expected[name]), name);
                Assert.That(t.size.x > 0f && t.size.y > 0f && t.size.z > 0f, Is.True, name);
                Assert.That(t.sharpness, Is.InRange(0f, 1f), name);
                Assert.That(t.hardness, Is.InRange(0f, 1f), name);
                Assert.That(ElementTemplates.Make(name), Is.Not.SameAs(t), "a new one each time");
            }
            ElementTemplate renamed = ElementTemplates.Make("drum head", "tom", new Vector3(0.2f, 0.1f, 0.2f));
            Assert.That((renamed.name, renamed.size, renamed.shape), Is.EqualTo(("tom", new Vector3(0.2f, 0.1f, 0.2f), TemplateShape.Cylinder)));
        }

        [Test]
        public void ACylinderElementIsStruckOnItsDrawnShapeNotACapsule()
        {
            LayoutDefinition d = new() { arrangement = ArrangementKind.Line };
            d.pitches.stepCount = 2;
            d.templates.Clear();
            d.templates.Add(ElementTemplates.Make("drum head", "drum", new Vector3(0.3f, 0.06f, 0.3f)));
            d.defaultTemplate = "drum";
            PitchedLayout layout = Make(d);
            Physics.SyncTransforms();
            foreach (PitchedElement e in Elements(layout))
            {
                Assert.That(e.GetComponent<CapsuleCollider>(), Is.Null);
                MeshCollider mesh = e.GetComponent<MeshCollider>();
                Assert.That(mesh, Is.Not.Null);
                Assert.That(mesh.convex, Is.True, "convex, so that touch volumes and bodies meet it");
                Assert.That(mesh.bounds.size.y, Is.EqualTo(0.06f).Within(1e-3f), "as flat as it is drawn");
                Assert.That(e.GetComponent<CollisionChannelSource>(), Is.Not.Null);
            }
        }

        // ------------------------------------------------------------------ presets

        private static readonly Dictionary<string, int> Counts = new()
        {
            [LayoutPresets.Keyboard] = 25, [LayoutPresets.Marimba] = 15, [LayoutPresets.Harp] = 15, [LayoutPresets.Handpan] = 9,
            [LayoutPresets.GridInFourths] = 32, [LayoutPresets.Spiral] = 37, [LayoutPresets.Dome] = 15, [LayoutPresets.DrumKit] = 8,
            [LayoutPresets.CurvedBars] = 15, [LayoutPresets.CurvedHarp] = 15,
        };

        [Test]
        public void EveryPresetSolvesAndMakesItsObjects([ValueSource(typeof(LayoutPresets), nameof(LayoutPresets.Ids))] string id)
        {
            Assert.That(LayoutPresets.Title(id), Is.Not.Empty);
            Assert.That(LayoutPresets.Description(id), Is.Not.Empty);
            PitchedLayout layout = Make(LayoutPresets.MakeOrThrow(id));
            Assert.That(layout.Problems, Is.Empty, id);
            Assert.That(layout.Slots.Count, Is.EqualTo(Counts[id]), id);
            Assert.That(Elements(layout).Count, Is.EqualTo(Counts[id]), id);
            Assert.That(LayoutPresets.Make(id), Is.Not.SameAs(LayoutPresets.Make(id)), "a new definition each time");
        }

        [Test]
        public void TheDrumKitsPitchesAreItsPiecesGeneralMidiDrums()
        {
            PitchedLayout kit = Make(LayoutPresets.MakeOrThrow(LayoutPresets.DrumKit));
            Dictionary<string, PitchedElement> pieces = Elements(kit).ToDictionary(e => e.Label);
            Assert.That(pieces["Kick"].Pitch, Is.EqualTo(36f));
            Assert.That(pieces["Snare"].Pitch, Is.EqualTo(38f));
            Assert.That(pieces["Hi-Hat"].Pitch, Is.EqualTo(42f));
            Assert.That(pieces["Crash"].Pitch, Is.EqualTo(49f));
            Assert.That(pieces["Ride"].Pitch, Is.EqualTo(51f));
            Assert.That(pieces["High Tom"].Pitch, Is.EqualTo(50f));
            NameTable drums = NameTable.GeneralMidiPercussion();
            foreach (PitchedElement piece in pieces.Values)
            {
                Assert.That(drums.TryGet(piece.Label, out double note), Is.True, piece.Label);
                Assert.That(piece.GetComponent<ContactPitch>().Pitch, Is.EqualTo((float)note), piece.Label);
                Assert.That(piece.Class, Is.EqualTo(piece.Template == "cymbal" ? 1 : 0), piece.Label);
            }
            Assert.That(pieces.Values.Select(p => p.Template).Distinct(), Is.EquivalentTo(new[] { "kick", "drum", "cymbal" }));
        }

        [Test]
        public void ThePresetAssetsAreWhatTheCodeMakes()
        {
            List<LayoutPreset> found = LayoutPresetWriter.FindAll();
            Assert.That(found.Take(LayoutPresets.Ids.Length).Select(p => p.name), Is.EqualTo(LayoutPresets.Ids),
                "the package's own first, in order (Sonosthesia > Virtual Instrument > Pitched Layouts > Write Presets writes them)");
            foreach (string id in LayoutPresets.Ids)
            {
                LayoutPreset preset = AssetDatabase.LoadAssetAtPath<LayoutPreset>(LayoutPresetWriter.PathOf(id));
                Assert.That(preset.Title, Is.EqualTo(LayoutPresets.Title(id)), id);
                Assert.That(preset.NewDefinition().ToJson(), Is.EqualTo(LayoutPresets.MakeOrThrow(id).ToJson()),
                    $"{id}: the asset is out of date; run Write Presets");
            }
        }

        [Test]
        public void ALayoutMadeFromAPresetIsOneUndoStep()
        {
            LayoutPreset harp = AssetDatabase.LoadAssetAtPath<LayoutPreset>(LayoutPresetWriter.PathOf(LayoutPresets.Harp));
            Undo.IncrementCurrentGroup();
            PitchedLayout made = LayoutPresetWriter.Make(harp, null, new Vector3(1f, 0.5f, 0f));
            Assert.That(made.name, Is.EqualTo(harp.Title));
            Assert.That(made.transform.position, Is.EqualTo(new Vector3(1f, 0.5f, 0f)));
            Assert.That(Elements(made).Count, Is.EqualTo(15));
            Assert.That(made.gameObject.scene.isDirty, Is.True);
            Undo.PerformUndo();
            Assert.That(Object.FindObjectsByType<PitchedLayout>(FindObjectsInactive.Include), Is.Empty, "one undo takes the layout away");
            Assert.That(Object.FindObjectsByType<PitchedElement>(FindObjectsInactive.Include), Is.Empty, "and every object it made");
        }

        [Test]
        public void ALayoutSavedAsAPresetIsReadBackWithoutItsOverrides()
        {
            PitchedLayout layout = Make(LayoutPresets.MakeOrThrow(LayoutPresets.Handpan));
            layout.Change(d => d.ring.radius = 0.27f, RuntimeElementFactory.Instance);
            layout.OverridePitch(Elements(layout)[0].Id, "A4");
            Assert.That(layout.Definition.overrides, Is.Not.Empty);
            LayoutPreset saved = LayoutPresetWriter.Save(layout, SavedPath, "My handpan", "Wider.");
            Assert.That(saved, Is.Not.Null);
            AssetDatabase.ImportAsset(SavedPath);
            LayoutPreset read = AssetDatabase.LoadAssetAtPath<LayoutPreset>(SavedPath);
            Assert.That((read.Title, read.Description), Is.EqualTo(("My handpan", "Wider.")));
            LayoutDefinition back = read.NewDefinition();
            Assert.That(back.ring.radius, Is.EqualTo(0.27f));
            Assert.That(back.overrides, Is.Empty, "a preset holds no element's override");
            LayoutDefinition expected = layout.Definition.Clone();
            expected.overrides.Clear();
            Assert.That(back.ToJson(), Is.EqualTo(expected.ToJson()));
            Assert.That(LayoutPresetWriter.FindAll().Any(p => AssetDatabase.GetAssetPath(p) == SavedPath), Is.True, "listed with the others");
        }

        // ------------------------------------------------------------------ the window

        [Test]
        public void TheWindowListsTheLibraryAndFiltersIt()
        {
            PitchedLayoutWindow window = PitchedLayoutWindow.Open();
            Assert.That(window.Library, Is.Not.Null);
            int tunings = window.ShownTunings.Count, scales = window.ShownScales.Count;
            Assert.That(tunings, Is.EqualTo(window.Library.Tunings.Count));
            Assert.That(scales, Is.GreaterThan(100), "the files and the melakarta");
            window.Filter("pelog");
            Assert.That(window.ShownTunings.Select(e => e.Id), Is.SupersetOf(new[] { "pelog-udan-arum", "pelog-kanyut-mesem" }));
            Assert.That(window.ShownScales.Select(e => e.Id), Is.EquivalentTo(new[] { "pelog-bem", "pelog-barang" }));
            Assert.That(window.ShownTunings.Count, Is.LessThan(tunings));
            window.Filter("");
            Assert.That(window.ShownTunings.Count, Is.EqualTo(tunings));
            Assert.That(window.ShownScales.Count, Is.EqualTo(scales));

            window.Choose("shruti-22", "raga-yaman-22");
            Assert.That(window.ChosenTuning.Size, Is.EqualTo(22));
            Assert.That(window.ChosenScale, Is.Not.Null);
            window.Choose("12-edo", "raga-yaman-22");
            Assert.That(window.ChosenScale, Is.Null, "a scale of 22 degrees is set aside on 12");

            Assert.That(window.Presets.Take(LayoutPresets.Ids.Length).Select(p => p.name), Is.EqualTo(LayoutPresets.Ids));
        }

        [Test]
        public void TheWindowGivesItsTuningAndScaleToTheSelectedLayoutInOneUndoStep()
        {
            PitchedLayout layout = Make(LayoutPresets.MakeOrThrow(LayoutPresets.Harp));
            Selection.activeGameObject = layout.gameObject;
            PitchedLayoutWindow window = PitchedLayoutWindow.Open();
            window.Choose("pelog-udan-arum", "pelog-bem");
            Undo.IncrementCurrentGroup();
            window.UseOnSelection();
            Assert.That((layout.Definition.pitches.tuning, layout.Definition.pitches.scale), Is.EqualTo(("pelog-udan-arum", "pelog-bem")));
            layout.Rebuild(LayoutEditorHooks.Factory);
            Assert.That(layout.PitchSet.Tuning.Size, Is.EqualTo(7));
            Undo.PerformUndo();
            Assert.That((layout.Definition.pitches.tuning, layout.Definition.pitches.scale), Is.EqualTo(("12-edo", "ionian")));
        }

        [Test]
        public void TheWindowMakesTheSelectedPresetInTheOpenScene()
        {
            PitchedLayoutWindow window = PitchedLayoutWindow.Open();
            window.ShowPage(1);
            Assert.That(window.SelectPreset(LayoutPresets.DrumKit), Is.True);
            Assert.That(window.SelectPreset("no such preset"), Is.False);
            Assert.That(window.SelectPreset(LayoutPresets.DrumKit), Is.True);
            PitchedLayout made = window.MakeSelectedPreset();
            Assert.That(made, Is.Not.Null);
            Assert.That(made.Definition.arrangement, Is.EqualTo(ArrangementKind.Free));
            Assert.That(Elements(made).Count, Is.EqualTo(8));
            Assert.That(Selection.activeGameObject, Is.EqualTo(made.gameObject), "the new layout is selected");
        }
    }
}
