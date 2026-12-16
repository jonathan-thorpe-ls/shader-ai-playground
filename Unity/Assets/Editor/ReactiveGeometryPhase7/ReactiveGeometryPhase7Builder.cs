using System;
using Sonosthesia.Editor;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Kit = Sonosthesia.Editor.Phase9DemoKit;
using RG = Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Builds the Phase 7 scene (Docs/ReactiveGeometry/Demos.md §9): a tree and a membrane driven by the Control Signals
    /// demo track, staged with the Phase 9 kit and its shared Timeline, used as they are (plan
    /// D2). It lives in <c>Assembly-CSharp-Editor</c>, not in <c>Sonosthesia.ReactiveGeometry.Editor</c>
    /// with the other builders, because the kit does: an assembly with a definition cannot
    /// reference that one. Each route is left out, and named in the log, when the track lacks
    /// its signal (D4). Needs the demo track (<i>Control Signals > Phase 9 > Import Demo Track</i>).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ReactiveGeometryPhase7Builder
    {
        public const string Folder = ReactiveGeometryDemoCatalogue.SceneRoot + "/Phase7";
        public const string SceneName = "01_TreeAndMembraneOnTrack";
        private const string Menu = RG.MenuRoot + "Phase 7/";

        public const string TreeName = "Track Tree";
        public const string MembraneName = "Track Membrane";

        private static readonly Color TreeColour = new(0.2f, 0.55f, 0.32f, 1f);
        private static readonly Color MembraneColour = new(0.3f, 0.6f, 1f, 1f);
        private static readonly Vector3 TreePosition = new(-3.6f, 0f, 1.5f);
        private static readonly Vector3 MembranePosition = new(3.6f, 2.7f, 1.5f);
        private static readonly Quaternion MembraneRotation = Quaternion.Euler(-55f, 0f, 0f);
        private const float MembraneScale = 2.0f;
        // The host clamps stiffness to 0..240 (the Maximum preset): the plan's 120..540, taken from P7, sat on the clamp.
        private const float MembraneStiffnessMin = 40f;
        private const float MembraneStiffnessMax = 240f;
        private const float ImpulseAmplitude = 90f;
        private const float ImpulseRadius = 2f;

        [MenuItem(Menu + "Create Tree And Membrane On Track")]
        private static void TreeAndMembraneMenu() { if (RG.ConfirmReplaceOpenScenes()) BuildTreeAndMembraneOnTrack(); }

        [MenuItem(Menu + "Create All")]
        private static void AllMenu() { if (RG.ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll() => BuildTreeAndMembraneOnTrack();

        public static void BuildTreeAndMembraneOnTrack()
        {
            Kit kit = Kit.Stage(Folder, SceneName, "Tree and Membrane on the Track",
                "Procedural geometry on the demo track. Tree: bass sways it, arousal bends it, snares roughen its bark. " +
                "Membrane: kicks strike it, arousal stiffens it, section intensity damps it.",
                Kit.DemoTrack);
            // The view plays from the director's initial time: start where the drums do.
            kit.Director.initialTime = DrumsStart(kit.Analysis.File);

            using (kit.Group("Tree"))
                Tree(kit);
            using (kit.Group("Membrane"))
                Membrane(kit);
            using (kit.Group("Readouts"))
            {
                if (kit.Has("section label", "structure.sections"))
                    kit.StreamLabel("Section Label", new Vector3(0, 5.0f, 0), "structure.sections", "section {label}", size: 0.45f);
                kit.Label("bass → sway · arousal → bend · snare → bark", new Vector3(TreePosition.x, -0.3f, -1.4f), 0.22f, width: 5f);
                kit.Label("kick → strike · arousal → stiffness · section → damping", new Vector3(MembranePosition.x, -0.3f, -1.4f), 0.22f, width: 6f);
            }
            kit.Finish();
        }

        /// <summary>The Phase 6 tree (Medium preset) with turbulence, a bend and a vertex offset, each behind its own slots.</summary>
        private static void Tree(Kit kit)
        {
            GameObject tree = RG.Child(null, TreeName, TreePosition);
            tree.SetActive(false);
            BranchGenerationSettings branches = BranchTreePresets.Medium;
            branches.maximumBranches = 64;
            branches.maximumPathSamples = 512;
            ProceduralMeshRenderer host = RG.Host(tree, new BranchTreeGeneratorSettings { settings = branches });
            RG.Set(host, ("color", TreeColour));
            var turbulence = tree.AddComponent<PathTurbulenceDeformer>();
            var bend = tree.AddComponent<PathBendDeformer>();
            var bark = tree.AddComponent<VertexNormalOffsetDeformer>();
            // The whole tree, not a sphere around its base: no spatial source. The bend is about the
            // view axis, so that the camera sees it.
            RG.Set(turbulence, ("target", host), ("spatialSource.enabled", false));
            RG.Set(bend, ("target", host), ("spatialSource.enabled", false), ("localAxis", Vector3.forward));
            RG.Set(bark, ("target", host), ("spatialSource.enabled", false));
            GeometryControlSlots turbulenceSlots = GeometryControlSlots.AddFor(turbulence);
            GeometryControlSlots bendSlots = GeometryControlSlots.AddFor(bend);
            GeometryControlSlots barkSlots = GeometryControlSlots.AddFor(bark);
            tree.SetActive(true);

            if (kit.Has("sway", "bass.loudness"))
                kit.Route(kit.Out(kit.Remap(kit.Value("bass.loudness"), Xas2ValueNode.ValuePort, 0, 1, 0.05f, 0.4f), "Out",
                    "tree.turbulence.amplitude"), turbulenceSlots, "procgeo.pathTurbulence.amplitude");
            if (kit.Has("bend", "mood.arousal"))
                kit.Route(kit.Out(kit.Remap(kit.Value("mood.arousal", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, -1, 1, -10f, 25f), "Out",
                    "tree.bend.angle"), bendSlots, "procgeo.pathBend.angle");
            if (kit.Has("bark", "drums.hits") && kit.HasLabel("drums.hits", "snare"))
                kit.Route(kit.Out(kit.Remap(kit.Punch("drums.hits", "snare", decay: "200 ms"), Xas2EnvelopeNode.ValuePort, 0, 1, 0f, 0.04f), "Out",
                    "tree.bark.amplitude"), barkSlots, "procgeo.vertexNormalOffset.amplitude");
        }

        /// <summary>The Phase 4 plane (40 × 40), simulated, struck from a source in front of it.</summary>
        private static void Membrane(Kit kit)
        {
            GameObject membrane = RG.Child(null, MembraneName, MembranePosition);
            membrane.transform.SetPositionAndRotation(MembranePosition, MembraneRotation);
            membrane.transform.localScale = Vector3.one * MembraneScale;
            membrane.SetActive(false);
            var settings = new ParametricGeneratorSettings { type = ParametricGeometryType.Plane };
            settings.settings.uSegments = 40;
            settings.settings.vSegments = 40;
            ProceduralMeshRenderer host = RG.Host(membrane, settings);
            RG.Set(host, ("color", MembraneColour));
            membrane.SetActive(true);

            // The impulse acts from its source's position, in the host's space: a little in front of the plane.
            GameObject source = RG.Child(membrane.transform, "Impulse Source", new Vector3(0f, 0.5f, 0f));
            var impulse = source.AddComponent<ImpulseWaveSource>();
            impulse.Configure(host);
            RG.Set(impulse, ("impulseAmplitude", ImpulseAmplitude), ("impulseRadius", ImpulseRadius));
            var parameters = membrane.AddComponent<ProceduralMeshParameters>();
            parameters.Configure(host, impulse);
            GeometryControlSlots slots = GeometryControlSlots.AddFor(parameters);

            if (kit.Has("strike", "drums.hits") && kit.HasLabel("drums.hits", "kick"))
                kit.Route(kit.Out(kit.Events("drums.hits", label: "kick"), Xas2EventsNode.TriggerPort, "membrane.strike", ControlSignalKind.Event),
                    slots, ProceduralMeshParameters.ImpulseTrigger);
            if (kit.Has("stiffness", "mood.arousal"))
                kit.Route(kit.Out(kit.Remap(kit.Value("mood.arousal", Xas2ValueMode.Raw), Xas2ValueNode.ValuePort, -1, 1, MembraneStiffnessMin, MembraneStiffnessMax), "Out",
                    "membrane.stiffness"), slots, ProceduralMeshParameters.Stiffness);
            if (kit.Has("damping", "structure.sections") && kit.HasAttribute("structure.sections", "intensity"))
                kit.Route(kit.Out(kit.Remap(kit.Glide("structure.sections", "intensity", "1 bar"), Xas2GlideNode.ValuePort, 0, 1, 4f, 0.5f), "Out",
                    "membrane.damping"), slots, ProceduralMeshParameters.Damping);
        }

        /// <summary>
        /// One second before the first kick that has seven more within the next eight seconds: the
        /// point where the drums have started. The start of the track when it has no kick.
        /// </summary>
        public static double DrumsStart(Xas2File file)
        {
            if (!file.TryGetEvents("drums.hits", out Xas2Events hits))
                return 0;
            int kick = hits.Info.LabelIndex("kick");
            if (kick < 0)
                return 0;
            var starts = new System.Collections.Generic.List<double>();
            for (int i = 0; i < hits.Count; i++)
                if (hits.Label[i] == kick)
                    starts.Add(hits.Start[i]);
            for (int i = 0; i + 7 < starts.Count; i++)
                if (starts[i + 7] - starts[i] <= 8.0)
                    return Math.Max(0, Math.Round(starts[i] - 1.0, 2));
            return 0;
        }
    }
}
