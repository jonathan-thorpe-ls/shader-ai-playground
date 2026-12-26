// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M10), after LinkGraphLiveValues.cs.

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using Unity.GraphToolkit.Editor;
using Unity.GraphToolkit.Editor.GraphVisualization;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// While the scene plays: an edit in the graph window is heard by whatever runs that graph, saved
    /// or not, and beside each output of an open graph stands what it gives now, the newest note's
    /// where notes differ. With an error in the graph what played goes on. When playing ends, what is
    /// not saved is heard no more.
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class SoundGraphLive
    {
        const double Interval = 0.1;
        /// <summary>Under this a sound counts as none, and an output without a sound shows a dash.</summary>
        const float Silence = 1e-4f;

        static double s_next;
        static readonly HashSet<SoundGraphAsset> s_previewed = new HashSet<SoundGraphAsset>();
        static readonly Dictionary<Hash128, Context> s_created = new Dictionary<Hash128, Context>();
        /// <summary>Where each open graph's outputs are, for the program they were found in.</summary>
        static readonly Dictionary<Hash128, (SoundProgram program, Dictionary<string, GraphReading> places, IReadOnlyList<SoundGraphReader.Shown> outputs)> s_places = new Dictionary<Hash128, (SoundProgram, Dictionary<string, GraphReading>, IReadOnlyList<SoundGraphReader.Shown>)>();
        static readonly HashSet<Hash128> s_ports = new HashSet<Hash128>();
        static readonly HashSet<GraphHost> s_watched = new HashSet<GraphHost>(), s_seen = new HashSet<GraphHost>();

        static SoundGraphLive()
        {
            SoundGraphDrawing.Checked += OnChecked;
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
                foreach (SoundGraphDrawing drawing in Open()) Hear(drawing, SoundGraphCheck.Of(drawing));
            if (change == PlayModeStateChange.ExitingPlayMode) End();
        }

        static void OnChecked(SoundGraphDrawing drawing, SoundGraphCheck check)
        {
            if (!EditorApplication.isPlaying) return;
            if (!check.IsPart) Hear(drawing, check);
            else foreach (SoundGraphDrawing user in Users(drawing)) Hear(user, SoundGraphCheck.Of(user));
        }

        /// <summary>The graphs that hold a part, of those in a window and those that play.</summary>
        static List<SoundGraphDrawing> Users(SoundGraphDrawing part)
        {
            var users = new List<SoundGraphDrawing>();
            void Try(SoundGraphDrawing d)
            {
                if (d != null && d.ID != part.ID && !users.Exists(u => u.ID == d.ID) && !SoundGraphParts.IsPart(d) && SoundGraphParts.Uses(d, part)) users.Add(d);
            }
            foreach (SoundGraphDrawing d in Open()) Try(d);
            foreach (GraphSynthGenerator c in UnityEngine.Object.FindObjectsByType<GraphSynthGenerator>(FindObjectsInactive.Exclude)) Try(SoundGraphFiles.Load(AssetDatabase.GetAssetPath(c.graph)));
            foreach (SoundGraphEffect c in UnityEngine.Object.FindObjectsByType<SoundGraphEffect>(FindObjectsInactive.Exclude)) Try(SoundGraphFiles.Load(AssetDatabase.GetAssetPath(c.graph)));
            return users;
        }

        /// <summary>The graphs in the windows that are open.</summary>
        public static IEnumerable<SoundGraphDrawing> Open()
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (window is IGraphWindow { Graph: SoundGraphDrawing drawing }) yield return drawing;
        }

        /// <summary>The asset of a drawing's file; null for one that is in no file.</summary>
        public static SoundGraphAsset AssetOf(GtGraph drawing)
        {
            string path = GraphDatabase.GetGraphAssetPath(drawing);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(path);
        }

        /// <summary>Plays a drawing as it is now, wherever its asset is played. False with an error in it, or when it is in no file.</summary>
        public static bool Hear(SoundGraphDrawing drawing, SoundGraphCheck check)
        {
            SoundGraphAsset asset = AssetOf(drawing);
            if (asset == null || check.Program == null) return false;
            check.Program.name = asset.name;
            // The places of its outputs are those of this program, even where the asset has the same already.
            s_places[drawing.ID] = (check.Program, GraphReadings.Of(check.Model, check.Program), check.Outputs);
            if (asset.Program != null && Equal(asset.Program, check.Program)) return true;
            asset.Preview(check.Program);
            s_previewed.Add(asset);
            return true;
        }

        /// <summary>Nothing differs, not even a number.</summary>
        static bool Equal(SoundProgram a, SoundProgram b)
        {
            if (!a.SameShape(b)) return false;
            for (int c = 0; c < a.cells.Length; c++) if (a.cells[c].value != b.cells[c].value) return false;
            for (int k = 0; k < a.envelopes.Length; k++) if (a.envelopes[k].text != b.envelopes[k].text) return false;
            return true;
        }

        /// <summary>Every asset plays its own graph again, and no value is shown.</summary>
        public static void End()
        {
            foreach (SoundGraphAsset asset in s_previewed) if (asset != null) asset.EndPreview();
            s_previewed.Clear();
            foreach (SoundGraphDrawing drawing in Open()) Clear(drawing);
            foreach (Context c in s_created.Values) c.Dispose();
            s_created.Clear();
            s_places.Clear();
            foreach (GraphHost host in s_watched) host.Watch(false);
            s_watched.Clear();
        }

        // ------------------------------------------------------------------ what each output gives

        static void Update()
        {
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < s_next) return;
            s_next = EditorApplication.timeSinceStartup + Interval;
            s_seen.Clear();
            foreach (SoundGraphDrawing drawing in Open())
            {
                // A part shows what it gives in the first graph that plays it.
                bool shown = false;
                foreach (SoundGraphDrawing whole in SoundGraphParts.IsPart(drawing) ? Users(drawing) : new List<SoundGraphDrawing> { drawing })
                {
                    GraphHost host = SoundGraphPanel.HostOf(PlayerOf(AssetOf(whole)));
                    if (host == null || !Show(drawing, whole, host)) continue;
                    s_seen.Add(host);
                    shown = true;
                    break;
                }
                if (!shown) Clear(drawing);
            }
            // Where no one looks any more, nothing is measured.
            s_watched.RemoveWhere(h =>
            {
                if (s_seen.Contains(h)) return false;
                h.Watch(false);
                return true;
            });
        }

        /// <summary>The component that plays a graph: the selected one if it does, else the first found that is on.</summary>
        public static SynthHostBase PlayerOf(SoundGraphAsset asset)
        {
            if (asset == null) return null;
            if (Selection.activeGameObject != null)
                foreach (SynthHostBase c in Selection.activeGameObject.GetComponents<SynthHostBase>())
                    if (Plays(c, asset)) return c;
            foreach (GraphSynthGenerator c in UnityEngine.Object.FindObjectsByType<GraphSynthGenerator>(FindObjectsInactive.Exclude))
                if (Plays(c, asset)) return c;
            foreach (SoundGraphEffect c in UnityEngine.Object.FindObjectsByType<SoundGraphEffect>(FindObjectsInactive.Exclude))
                if (Plays(c, asset)) return c;
            return null;
        }

        static bool Plays(SynthHostBase c, SoundGraphAsset asset) =>
            c != null && c.isActiveAndEnabled && (c is GraphSynthGenerator g ? g.graph == asset : c is SoundGraphEffect e && e.graph == asset);

        /// <summary>Puts what a host's engine has now beside the outputs of a drawing, the whole one that plays or a part of it. False when the host does not play it.</summary>
        static bool Show(SoundGraphDrawing drawing, SoundGraphDrawing whole, GraphHost host)
        {
            if (!host.PlaysTheGraph || !host.Watch(true)) return false;
            s_watched.Add(host);
            if (!s_places.TryGetValue(whole.ID, out var known))
            {
                SoundGraphCheck check = SoundGraphCheck.Of(whole);
                if (check.Program == null) return false;
                s_places[whole.ID] = known = (check.Program, GraphReadings.Of(check.Model, check.Program), check.Outputs);
            }
            // Between an edit and the engine that has it, a place would be another's.
            if (!known.program.SameShape(host.Program) || host.IsChanging) return true;
            Context context = ContextOf(drawing);
            if (context == null) return false;
            context.PortPreviewEnabled = true;
            int note = host.NewestNote();
            s_ports.Clear();
            foreach (SoundGraphReader.Shown o in known.outputs)
            {
                // Of a part that is used twice, the first use is shown.
                if (o.node.Graph == null || o.node.Graph.ID != drawing.ID || !s_ports.Add(o.port.ID)) continue;
                PortReference reference = context.GetPortReference(o.port.ID);
                if (known.places.TryGetValue(o.place, out GraphReading place) && host.TryRead(place, note, out float value)) reference.SetPreview(Format(value, place.IsLevel));
                else reference.ClearPreview();
            }
            return true;
        }

        /// <summary>A value with three digits that matter; a sound in decibels.</summary>
        public static string Format(float value, bool isLevel)
        {
            if (isLevel) return value < Silence ? "–" : (20f * Mathf.Log10(value)).ToString("0", CultureInfo.InvariantCulture) + " dB";
            float size = Mathf.Abs(value);
            return value.ToString(size >= 100f ? "0" : size >= 10f ? "0.0" : "0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>What stands beside an output, or null; for tests.</summary>
        public static string ShownAt(GtGraph drawing, IPort port)
        {
            Context context = Existing(drawing);
            return context != null && context.GetPortReference(port.ID).TryGetPreview(out string text) ? text : null;
        }

        static void Clear(GtGraph drawing)
        {
            Context context = Existing(drawing);
            if (context == null) return;
            foreach (INode n in drawing.GetNodes())
            {
                if (n == null) continue;
                foreach (IPort port in n.GetOutputPorts()) context.GetPortReference(port.ID).ClearPreview();
            }
            if (s_created.Remove(drawing.ID, out Context made)) made.Dispose();
        }

        static Context Existing(GtGraph drawing)
        {
            Context context = Registry.GetActiveContext(drawing.ID);
            if (context != null && context.IsValid) return context;
            return s_created.TryGetValue(drawing.ID, out context) && context.IsValid ? context : null;
        }

        static Context ContextOf(GtGraph drawing)
        {
            Context context = Existing(drawing);
            if (context != null) return context;
            context = Registry.CreateVisualizationContext(drawing.ID);
            if (context != null) s_created[drawing.ID] = context;
            return context;
        }
    }
}
