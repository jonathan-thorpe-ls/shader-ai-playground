using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.XR;
using Sonosthesia.XR.Tests;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Sonosthesia.XRInteraction.Spikes
{
    /// <summary>
    /// Phase 1, S4: a button, a toggle and a long list on a panel in the world, by ray and by
    /// fingertip, on both of Unity's components. Run once with the Editor in front and once behind;
    /// it writes a row of the table each time and fails on nothing.
    /// </summary>
    [Explicit, Category("Spike")]
    public sealed class PanelSpike : RigFixture
    {
        [UnityTest, Timeout(120000)]
        public IEnumerator Press([Values("UIDocument", "PanelRenderer")] string kind, [Values("ray", "finger")] string by,
            [Values("front", "behind", "behind, as with a headset")] string editor, [Values(1, 2, 3)] int round)
        {
            if (kind == "PanelRenderer" && round > 1) Assert.Ignore("Its source says why it does not answer; once is enough.");
            yield return SpikeReport.PutEditor(editor != "front");
            if (editor == "front")
            {
                EditorWindow.FocusWindowIfItsOpen(System.Type.GetType("UnityEditor.GameView,UnityEditor"));
                yield return Frames(20);
            }
            // What the Toolkit itself does while a headset runs (XRUIToolkitHandler.UpdateEventSystem):
            // UI Toolkit then takes its events without the focus. Internal to Unity.
            System.Reflection.FieldInfo remote = typeof(VisualElement).Assembly.GetType("UnityEngine.UIElements.DefaultEventSystem")
                .GetField("IsEditorRemoteConnected", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            object was = remote?.GetValue(null);
            if (editor.EndsWith("headset")) remote.SetValue(null, (System.Func<bool>)(() => true));
            GameObject events = Made(new GameObject("Event System"));
            events.AddComponent<EventSystem>();
            events.AddComponent<XRUIInputModule>();
            PanelInputConfiguration configuration = events.AddComponent<PanelInputConfiguration>();
            configuration.panelInputRedirection = PanelInputConfiguration.PanelInputRedirection.Never;
            events.AddComponent<XRUIToolkitManager>();

            PanelSettings settings = Made(ScriptableObject.CreateInstance<PanelSettings>());
            settings.themeStyleSheet = AssetDatabase.FindAssets("t:ThemeStyleSheet").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>).First(t => t != null);
            settings.renderMode = PanelRenderMode.WorldSpace;
            // The panel's own box, there from the start: the one UI Toolkit would make comes later than
            // the interactable, which would not find it, and has no thickness.
            // Unity shows this setting in the Inspector only.
            SerializedObject serialized = new(settings);
            SerializedProperty mode = serialized.FindProperty("m_ColliderUpdateMode");
            mode.enumValueIndex = System.Array.IndexOf(mode.enumNames, "Keep");
            serialized.ApplyModifiedPropertiesWithoutUndo();

            GameObject panel = Made(new GameObject("Panel"));
            panel.SetActive(false);
            panel.transform.position = new Vector3(0.2f, 1.3f, by == "ray" ? 1.5f : 0.6f);
            panel.transform.localScale = Vector3.one * 0.1f;
            BoxCollider box = panel.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 5f, 0.02f);
            if (by == "finger")
            {
                XRSimpleInteractable interactable = panel.AddComponent<XRSimpleInteractable>();
                // Named: an interactable that looks for its colliders leaves the triggers out.
                interactable.colliders.Add(box);
                XRPokeFilter filter = panel.AddComponent<XRPokeFilter>();
                filter.pokeInteractable = interactable;
                filter.pokeCollider = box;
            }
            VisualElement root = null;
            int clicks = 0, toggles = 0, chosen = -1;
            string entered = "", trace = "";
            ListView list = null;
            Button button = null;
            Toggle toggle = null;
            void Fill(VisualElement given)
            {
                root = given;
                root.Clear();
                root.style.width = 400;
                root.style.height = 500;
                root.style.backgroundColor = new Color(0.1f, 0.12f, 0.15f);
                button = new Button(() => clicks++) { text = "Press", name = "button" };
                button.style.height = 60;
                toggle = new Toggle("Switch") { name = "toggle" };
                toggle.style.height = 60;
                toggle.RegisterValueChangedCallback(_ => toggles++);
                List<string> items = Enumerable.Range(0, 300).Select(i => "Item " + i).ToList();
                list = new ListView(items, 50, () => new Label(), (e, i) => ((Label)e).text = items[i]) { name = "list" };
                list.style.height = 340;
                list.selectionChanged += _ => chosen = list.selectedIndex;
                root.Add(button);
                root.Add(toggle);
                root.Add(list);
                root.RegisterCallback<PointerDownEvent>(e => trace += $" down {((VisualElement)e.target).name}/{e.target.GetType().Name} at {e.position:F0}", TrickleDown.TrickleDown);
                root.RegisterCallback<PointerUpEvent>(e => trace += $" up {((VisualElement)e.target).name}/{e.target.GetType().Name} at {e.position:F0};", TrickleDown.TrickleDown);
                root.RegisterCallback<PointerOverEvent>(e => entered = ((VisualElement)e.target).name + "/" + e.target.GetType().Name, TrickleDown.TrickleDown);
            }
            if (kind == "UIDocument")
            {
                UIDocument document = panel.AddComponent<UIDocument>();
                document.panelSettings = settings;
                document.worldSpaceSize = new Vector2(400, 500);
                panel.SetActive(true);
                yield return null;
                Fill(document.rootVisualElement);
            }
            else
            {
                PanelRenderer renderer = panel.AddComponent<PanelRenderer>();
                renderer.panelSettings = settings;
                renderer.worldSpaceSize = new Vector2(400, 500);
                renderer.RegisterUIReloadCallback((_, given) => Fill(given));
                panel.SetActive(true);
                yield return null;
            }
            yield return Frames(10);
            string colliders = string.Join(",", panel.GetComponentsInChildren<Collider>().Select(c => $"{c.GetType().Name} {c.bounds.size:F2} at {c.bounds.center:F2} trigger={c.isTrigger}"));
            Assert.IsNotNull(root, "The panel was never filled.");
            // On a panel in the world, worldBound is in the space of its object, with y up.
            Vector3 Place(VisualElement element, float down = 0.5f)
            {
                Rect r = element.worldBound;
                return panel.transform.TransformPoint(new Vector3(r.center.x, r.yMax - r.height * down, 0f));
            }

            IEnumerator PressAt(Vector3 at)
            {
                if (by == "ray")
                {
                    Devices.PointAt(XRSide.Right, at, 0.1f);
                    yield return Arrive(30);
                    Devices.Trigger(XRSide.Right, true);
                    yield return Frames(6);
                    Devices.Trigger(XRSide.Right, false);
                    yield return Frames(6);
                }
                else
                {
                    Vector3 tip = Vector3.forward * 0.05f;
                    Devices.MoveTo(XRSide.Right, new Pose(at - tip - Vector3.forward * 0.08f, Quaternion.identity), 0.2f);
                    yield return Arrive(6);
                    Devices.MoveTo(XRSide.Right, new Pose(at - tip + Vector3.forward * 0.015f, Quaternion.identity), 0.3f);
                    yield return Arrive(4);
                    Devices.MoveTo(XRSide.Right, new Pose(at - tip - Vector3.forward * 0.08f, Quaternion.identity), 0.2f);
                    yield return Arrive(6);
                }
            }

            yield return PressAt(Place(button));
            string overButton = entered;
            yield return PressAt(Place(toggle));
            yield return PressAt(Place(list, 0.3f));
            // The list is dragged by its content.
            float before = list.Q<ScrollView>().scrollOffset.y;
            if (by == "ray")
            {
                Devices.PointAt(XRSide.Right, Place(list, 0.8f), 0.1f);
                yield return Arrive(30);
                Devices.Trigger(XRSide.Right, true);
                yield return Frames(4);
                Devices.PointAt(XRSide.Right, Place(list, 0.2f), 0.4f);
                yield return Arrive(4);
                Devices.Trigger(XRSide.Right, false);
            }
            else
            {
                Vector3 tip = Vector3.forward * 0.05f, low = Place(list, 0.8f) - tip, high = Place(list, 0.2f) - tip;
                Devices.MoveTo(XRSide.Right, new Pose(low - Vector3.forward * 0.08f, Quaternion.identity), 0.2f);
                yield return Arrive(4);
                Devices.MoveTo(XRSide.Right, new Pose(low + Vector3.forward * 0.015f, Quaternion.identity), 0.2f);
                yield return Arrive(4);
                Devices.MoveTo(XRSide.Right, new Pose(high + Vector3.forward * 0.015f, Quaternion.identity), 0.4f);
                yield return Arrive(4);
                Devices.MoveTo(XRSide.Right, new Pose(high - Vector3.forward * 0.08f, Quaternion.identity), 0.2f);
                yield return Arrive(4);
            }
            yield return Frames(6);
            float scrolled = list.Q<ScrollView>().scrollOffset.y - before;
            string row = $"S4 | {kind} | {by} | {editor} {round} | button {clicks} | toggle {toggles} | chosen {chosen} | scrolled {scrolled:F0} px | over '{overButton}' | {colliders}";
            SpikeReport.Write(row);
            if (editor.EndsWith("headset")) remote.SetValue(null, was);
            SpikeReport.Write($"   root {root.worldBound} button {button.worldBound} toggle {toggle.worldBound} list {list.worldBound}; {trace}");
        }
    }
}
