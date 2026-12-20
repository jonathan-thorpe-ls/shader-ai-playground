using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then whether contact runs (or why not), the spheres it holds, its counters
    /// read on request (never per frame, D15), and the control slots.
    /// </summary>
    [CustomEditor(typeof(ContactSurface))]
    [CanEditMultipleObjects]
    public sealed class ContactSurfaceEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);
            Label counters = new() { style = { whiteSpace = WhiteSpace.Normal } };
            Button read = new(() =>
            {
                ContactSurface surface = (ContactSurface)target;
                if (surface == null || surface.Stage == null) return;
                ContactStatus s = surface.Stage.ReadStatus();
                counters.text = $"{s.Strikes} strikes in {s.Steps} steps; {s.InContact} in contact, {s.Resting} resting " +
                                $"at the last step; speed limited {s.SpeedLimited} times; {s.Invalid} invalid.";
            }) { text = "Read the counters (one readback)" };
            root.Add(read);
            root.Add(counters);
            Label touches = new() { style = { whiteSpace = WhiteSpace.Normal, marginTop = 4 } };
            root.Add(touches);
            root.Add(GeometryParameterFoldout.Create((ContactSurface)target,
                "A value set for strike gain, glow gain or restitution replaces the field above, and tint the " +
                "tint, from the next fixed step, until the component is disabled."));
            root.schedule.Execute(Update).Every(500);
            Update();
            return root;

            void Update()
            {
                if (target == null) return;
                ContactSurface surface = (ContactSurface)target;
                surface.RefreshProblem();
                touches.text = string.Empty;
                read.SetEnabled(surface.Stage != null);
                if (surface.Problem != null)
                {
                    status.text = surface.Problem;
                    status.messageType = HelpBoxMessageType.Warning;
                    return;
                }
                if (surface.Stage == null)
                {
                    status.text = "Contact starts when the host generates its geometry with a simulation.";
                    status.messageType = HelpBoxMessageType.Info;
                    return;
                }
                status.text = $"{surface.Stage.SphereCount} of {surface.Stage.Capacity} slots in use " +
                              $"({surface.Sets.Count} sets, {surface.Probes.Count} probes) against " +
                              $"{surface.Stage.TriangleCount} triangles.";
                status.messageType = HelpBoxMessageType.Info;
                touches.text = TouchText(surface);
            }
        }

        /// <summary>The reading of touches (Design §6.5): free, from the CPU's own counters.</summary>
        internal static string TouchText(ContactSurface surface)
        {
            if (surface.TouchListenerCount == 0)
                return "Touches: not read (no listener).";
            return $"Touches: {surface.TouchListenerCount} listeners; {surface.TouchCounters}";
        }
    }

    /// <summary>Default fields, the surface the set belongs to (or why none), and the control slots.</summary>
    [CustomEditor(typeof(ContactSphereSet))]
    [CanEditMultipleObjects]
    public sealed class ContactSphereSetEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);
            root.Add(GeometryParameterFoldout.Create((ContactSphereSet)target,
                "A value set for attraction, turbulence or drag replaces the field above from the next fixed " +
                "step, until the component is disabled."));
            root.schedule.Execute(Update).Every(500);
            Update();
            return root;

            void Update()
            {
                if (target == null) return;
                ContactSphereSet set = (ContactSphereSet)target;
                if (set.Surface == null)
                {
                    status.text = "No Contact Surface on the host above this set: add one to the host.";
                    status.messageType = HelpBoxMessageType.Warning;
                    return;
                }
                status.text = set.Surface.Problem ?? $"{set.Count} spheres on '{set.Surface.name}'.";
                status.messageType = set.Surface.Problem != null ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info;
            }
        }
    }

    /// <summary>Default fields, and whether the probe has a surface that runs.</summary>
    [CustomEditor(typeof(ContactProbe))]
    [CanEditMultipleObjects]
    public sealed class ContactProbeEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);
            root.schedule.Execute(Update).Every(500);
            Update();
            return root;

            void Update()
            {
                if (target == null) return;
                ContactProbe probe = (ContactProbe)target;
                if (probe.Surface == null)
                {
                    status.text = "Name the Contact Surface this probe touches.";
                    status.messageType = HelpBoxMessageType.Warning;
                    return;
                }
                status.text = probe.Surface.Problem ?? (probe.Surface.Stage != null
                    ? $"Touches '{probe.Surface.name}': it follows this transform and strikes when it touches."
                    : "The surface's contact starts when its host generates with a simulation.");
                status.messageType = probe.Surface.Problem != null ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info;
            }
        }
    }
}
