// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M14: found by doing the tutorial).

using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Shows the toolbars of a sound graph's window when it opens with none. Unity hides them all in a
    /// window that has no graph, and a window opened while such a one is there starts like it: without
    /// <em>Save</em> and <em>Listen</em>. Each window is looked at once, so what is hidden in it later stays hidden.
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class SoundGraphToolbars
    {
        /// <summary>What a graph window shows unless it is told otherwise.</summary>
        static readonly string[] Shown =
        {
            "gtf-asset-management", "gtf-breadcrumbs", "gtf-panel-toggles-toolbar", "gtf-options", "gtf-blackboard", "gtf-inspector", "gtf-error-notifications"
        };

        /// <summary>Seconds from the graph being in its window to its panels being able to show it: shown sooner, the Blackboard throws and stays empty.</summary>
        const double Settling = 0.5;

        static readonly HashSet<EntityId> s_seen = new HashSet<EntityId>();
        static EditorWindow s_opened;
        static double s_ready;

        static SoundGraphToolbars()
        {
            EditorWindow.windowFocusChanged += () =>
            {
                if (EditorWindow.focusedWindow is not IGraphWindow || s_seen.Contains(EditorWindow.focusedWindow.GetEntityId())) return;
                s_opened = EditorWindow.focusedWindow;
                s_ready = 0.0;
            };
            EditorApplication.update += Update;
        }

        static void Update()
        {
            // A window has the focus before it has its graph.
            if (s_opened == null || s_opened is not IGraphWindow { Graph: SoundGraphDrawing }) return;
            if (s_ready == 0.0) s_ready = EditorApplication.timeSinceStartup + Settling;
            if (EditorApplication.timeSinceStartup < s_ready) return;
            EditorWindow window = s_opened;
            s_opened = null;
            if (s_seen.Add(window.GetEntityId())) Restore(window);
        }

        /// <summary>Shows them if every one is hidden; false when there was nothing to do.</summary>
        public static bool Restore(EditorWindow window)
        {
            var hidden = new List<Overlay>();
            foreach (string id in Shown)
            {
                if (!window.TryGetOverlay(id, out Overlay overlay)) continue;
                if (overlay.displayed) return false;
                hidden.Add(overlay);
            }
            foreach (Overlay overlay in hidden) overlay.displayed = true;
            return hidden.Count > 0;
        }
    }
}
