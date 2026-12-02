using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Editor
{
    [CustomEditor(typeof(ControlSignalTarget))]
    public sealed class ControlSignalTargetEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            var runtime = new Foldout
            {
                text = "Runtime Signal State",
                value = true
            };
            var status = new Label();
            var evaluations = new Label();
            var routes = new Label();
            var envelopes = new VisualElement();
            runtime.Add(status);
            runtime.Add(evaluations);
            runtime.Add(routes);
            runtime.Add(envelopes);
            root.Add(runtime);

            root.Add(new Button(() => ((ControlSignalTarget)target).ResetEvaluationState())
            {
                text = "Reset Evaluation State"
            });

            root.schedule.Execute(() =>
            {
                var controlTarget = target as ControlSignalTarget;
                if (controlTarget == null)
                    return;
                status.text = controlTarget.HasFrame ? "Frame: available" : "Frame: unavailable";
                evaluations.text = $"Evaluations: {controlTarget.EvaluationCount}";
                routes.text = $"Resolved routes: {controlTarget.ResolvedRouteCount}";
                envelopes.Clear();
                for (int outputIndex = 0;
                     outputIndex < controlTarget.OutputCount;
                     outputIndex++)
                {
                    if (!controlTarget.TryGetPulseEnvelopeDebug(
                            outputIndex,
                            out PulseEnvelopeDebugInfo debug))
                        continue;
                    envelopes.Add(new Label(
                        $"Envelope {outputIndex}: {debug.Output:0.###}, " +
                        $"{debug.ActiveVoices} active, " +
                        $"{debug.StolenVoices} stolen, " +
                        $"trigger {debug.LastTriggerTime:0.###}s"));
                }
            }).Every(100);
            return root;
        }
    }
}
