// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M10).

using System;
using System.IO;
using System.Linq;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Toolbars;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Plays a graph from its window: in the open scene when something there plays it, or while the scene
    /// plays; else in the scene <c>GraphPlay</c>, which has a panel, keys, and a sound for an effect.
    /// </summary>
    public static class SoundGraphListen
    {
        public const string SceneName = "GraphPlay";

        /// <summary>Plays a drawing; what could not be done is said, null for nothing.</summary>
        public static string Listen(SoundGraphDrawing drawing)
        {
            if (string.IsNullOrEmpty(GraphDatabase.GetGraphAssetPath(drawing))) return "Save the graph first.";
            if (SoundGraphParts.IsPart(drawing)) return "This is a part. Listen to a graph that uses it: what you change here is heard there.";
            if (SoundGraphCheck.Of(drawing).Program == null) return "The graph has an error, shown beside its node: it cannot be played yet.";
            if (EditorApplication.isPlaying) return GiveTo(SoundGraphLive.AssetOf(drawing), SoundGraphCheck.Of(drawing).Program.kind) ? null : "Nothing in this scene plays graphs. Stop, and press Listen again.";
            SoundGraphAsset asset = SoundGraphFiles.Save(drawing);
            if (SoundGraphLive.PlayerOf(asset) == null)
            {
                string scene = AssetDatabase.FindAssets(SceneName + " t:Scene").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == SceneName);
                if (scene == null) return "There is no scene " + SceneName + ". Build it with Sonosthesia > Sound > Scenes > " + SceneName + ", or put a Graph Synth Generator with this graph in a scene of yours.";
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return null;
                EditorSceneManager.OpenScene(scene);
                // Opening a scene lets go of what nothing in it uses.
                asset = AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(GraphDatabase.GetGraphAssetPath(drawing));
                if (!GiveTo(asset, asset.Program.kind)) return "The scene " + scene + " has nothing that plays graphs. Build it again.";
            }
            EditorApplication.EnterPlaymode();
            return null;
        }

        /// <summary>Gives a graph to what can play it in the open scene, and shows it in the panel there. The scene is not marked as changed.</summary>
        public static bool GiveTo(SoundGraphAsset asset, SoundGraphKind kind)
        {
            SynthHostBase player;
            if (kind == SoundGraphKind.Effect)
            {
                var effect = Chosen<SoundGraphEffect>();
                if (effect == null) return false;
                effect.enabled = true;
                effect.SetGraph(asset);
                player = effect;
            }
            else
            {
                var synth = Chosen<GraphSynthGenerator>();
                if (synth == null) return false;
                foreach (SoundGraphEffect beside in synth.GetComponents<SoundGraphEffect>()) beside.SetGraph(null);
                synth.SetGraph(asset);
                player = synth;
            }
            var panel = Object.FindAnyObjectByType<SoundGraphPanel>();
            if (panel != null) panel.Show(player);
            return true;
        }

        static T Chosen<T>() where T : SynthHostBase
        {
            T selected = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<T>() : null;
            return selected != null ? selected : Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
        }
    }

    /// <summary>In the graph window's toolbar: plays the graph.</summary>
    [EditorToolbarElement(Id, typeof(EditorWindow))]
    [GraphToolbarElement(Id, typeof(SoundGraphDrawing))]
    public sealed class SoundGraphListenButton : EditorToolbarButton, IAccessContainerWindow
    {
        public const string Id = "Sonosthesia/SoundGraph/Listen";

        public EditorWindow containerWindow { get; set; }

        public SoundGraphListenButton()
        {
            text = "Listen";
            tooltip = "Save the graph and play it: in the open scene if something there plays it, else in the scene " + SoundGraphListen.SceneName + ". While it plays, every edit is heard at once.";
            clicked += () =>
            {
                if (!(containerWindow is IGraphWindow { Graph: SoundGraphDrawing drawing })) return;
                string problem = SoundGraphListen.Listen(drawing);
                if (problem != null) containerWindow.ShowNotification(new GUIContent(problem), 4.0);
            };
        }
    }

    /// <summary>In the graph window's toolbar: what the graph takes, about. A click shows the whole of it in the Inspector.</summary>
    [EditorToolbarElement(Id, typeof(EditorWindow))]
    [GraphToolbarElement(Id, typeof(SoundGraphDrawing))]
    public sealed class SoundGraphCostLabel : EditorToolbarButton, IAccessContainerWindow
    {
        public const string Id = "Sonosthesia/SoundGraph/Cost";

        EditorWindow _window;

        public EditorWindow containerWindow
        {
            get => _window;
            set
            {
                _window = value;
                schedule.Execute(() => { if (Drawing != null) Show(SoundGraphCheck.Of(Drawing)); });
            }
        }

        SoundGraphDrawing Drawing => _window is IGraphWindow { Graph: SoundGraphDrawing drawing } ? drawing : null;

        public SoundGraphCostLabel()
        {
            text = "…";
            clicked += () =>
            {
                if (Drawing != null) Selection.activeObject = SoundGraphLive.AssetOf(Drawing);
            };
            RegisterCallback<UnityEngine.UIElements.AttachToPanelEvent>(_ => SoundGraphDrawing.Checked += OnChecked);
            RegisterCallback<UnityEngine.UIElements.DetachFromPanelEvent>(_ => SoundGraphDrawing.Checked -= OnChecked);
        }

        void OnChecked(SoundGraphDrawing drawing, SoundGraphCheck check)
        {
            if (drawing == Drawing) Show(check);
        }

        void Show(SoundGraphCheck check)
        {
            SoundProgram p = check.Program;
            if (check.IsPart)
            {
                text = "A part";
                tooltip = "It sounds, and has a cost, in the graphs that use it.";
                return;
            }
            text = p == null ? "Has an error" : SoundGraphCost.Of(p).Short;
            tooltip = p == null ? "The error is shown beside its node." : SoundGraphCost.Of(p).Long + "\nMeasured on another machine: an estimate.";
        }
    }
}
