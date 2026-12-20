using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then whether the wave runs (or why not), the fastest stable speed at this
    /// mesh and step, a button that strikes the wave, and the control slots.
    /// </summary>
    [CustomEditor(typeof(SurfaceWave))]
    [CanEditMultipleObjects]
    public sealed class SurfaceWaveEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);

            Button strike = new(() =>
            {
                SurfaceWave wave = (SurfaceWave)target;
                if (wave != null)
                    wave.Strike(-1f);
            }) { text = "Strike (impulse -1 at the strike vertex)" };
            root.Add(strike);

            root.Add(GeometryParameterFoldout.Create(
                (SurfaceWave)target,
                "A value set for speed, damping, force, glow speed or glow fade replaces the field above " +
                "(the deformation layer's speed and damping, the force gain, the glow layer's speed and " +
                "damping) until the component is disabled. The strike event strikes the strike vertex with " +
                "its payload as the impulse, at the next step."));

            root.schedule.Execute(UpdateStatus).Every(500);
            UpdateStatus();
            return root;

            void UpdateStatus()
            {
                if (target == null) return;
                SurfaceWave wave = (SurfaceWave)target;
                wave.RefreshProblem();
                strike.SetEnabled(wave.Stage != null);
                if (wave.Stage == null)
                {
                    Show(wave.Problem ?? "The wave starts when the host generates its geometry with a simulation.",
                        wave.Problem != null ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info);
                    return;
                }
                string stable = $"Stable up to {wave.StableSpeed:0.###} units per second at this mesh and step.";
                if (wave.Problem != null)
                {
                    Show(wave.Problem, HelpBoxMessageType.Warning);
                    return;
                }
                Show($"Running on {wave.Stage.VertexCount} vertices. {stable}", HelpBoxMessageType.Info);
            }

            void Show(string text, HelpBoxMessageType type)
            {
                status.text = text;
                status.messageType = type;
            }
        }
    }
}
