using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Editor
{
    [CustomEditor(typeof(ControlSignalTarget))]
    public sealed class ControlSignalTargetEditor : UnityEditor.Editor
    {
        public const string RebuildButtonName = "rebuild";
        public const string SummaryName = "runtime-summary";

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            var runtime = new Foldout { text = "Runtime State", value = true };
            var summary = new Label { name = SummaryName };
            var problems = new Label { style = { color = new UnityEngine.Color(1f, 0.6f, 0.3f), whiteSpace = WhiteSpace.Normal } };
            var inputs = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            var operations = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            runtime.Add(summary);
            runtime.Add(problems);
            runtime.Add(inputs);
            runtime.Add(operations);
            root.Add(runtime);

            root.Add(new Button(() =>
            {
                var controlTarget = (ControlSignalTarget)target;
                controlTarget.Rebuild();
                controlTarget.RequestEvaluation();
            })
            {
                name = RebuildButtonName,
                text = "Rebuild and Reset",
                tooltip = "Resolves the routes and route groups again and resets the graph. " +
                          "Reordering children in the Hierarchy does not rebuild the target in Edit Mode: press this afterwards."
            });

            var text = new StringBuilder();
            root.schedule.Execute(() =>
            {
                var controlTarget = target as ControlSignalTarget;
                if (controlTarget == null)
                    return;
                ControlGraphExecutor executor = controlTarget.Graph ? controlTarget.Executor : null;
                ControlFrameHeader header = controlTarget.LastHeader;
                summary.text =
                    $"Evaluations: {controlTarget.EvaluationCount}   Clock: {controlTarget.EffectiveClock}\n" +
                    $"Time: {header.Time:0.###}s  Δ {header.DeltaTime:0.####}  {header.Direction}  {header.Discontinuity}\n" +
                    $"Last reset: {executor?.LastResetReason}   Sources: {controlTarget.BindingCount}   " +
                    $"Routes: {controlTarget.ResolvedRouteCount - controlTarget.ResolvedGroupRouteCount}/{controlTarget.Routes.Count}" +
                    $" + {controlTarget.ResolvedGroupRouteCount} from {controlTarget.RouteGroups.Count} groups   " +
                    $"Dropped events: {executor?.TotalDroppedEvents ?? 0}";

                text.Clear();
                foreach (string problem in controlTarget.Problems)
                    text.AppendLine(problem);
                problems.text = text.ToString();

                text.Clear();
                CompiledControlGraph graph = controlTarget.Graph;
                if (graph && executor != null)
                {
                    text.AppendLine("Inputs:");
                    for (int index = 0; index < graph.InputCount; index++)
                    {
                        ControlGraphInput input = graph.GetInput(index);
                        text.Append("  ").Append(input.Name).Append(" (")
                            .Append(input.Kind).Append(' ').Append(ControlValueTypes.NameOf(input.ValueType)).Append(", ")
                            .Append(input.Combine).Append(')');
                        if (!controlTarget.IsInputAvailable(index))
                            text.Append("  — unavailable");
                        else if (input.Kind == ControlSignalKind.Continuous)
                            AppendValue(text.Append("  = "), executor.InputRegisters(index));
                        text.AppendLine();
                    }
                }
                inputs.text = text.ToString();

                text.Clear();
                if (graph && executor != null)
                {
                    for (int index = 0; index < graph.OperationCount; index++)
                    {
                        ControlOpcode opcode = graph.GetOperation(index).Code;
                        if (opcode != ControlOpcode.Envelope && opcode != ControlOpcode.DelayEvents)
                            continue;
                        text.Append(graph.GetOperationLabel(index)).Append(": ")
                            .Append(executor.GetOperationActivity(index))
                            .Append(opcode == ControlOpcode.Envelope ? " active, " : " pending, ")
                            .Append(executor.GetOperationCounter(index))
                            .AppendLine(opcode == ControlOpcode.Envelope ? " stolen" : " dropped");
                    }
                }
                operations.text = text.ToString();
            }).Every(100);
            return root;
        }

        private static void AppendValue(StringBuilder text, System.Span<float> value)
        {
            if (value.Length == 1)
            {
                text.Append(value[0].ToString("0.###"));
                return;
            }
            text.Append('(');
            for (int c = 0; c < value.Length; c++)
            {
                if (c > 0) text.Append(", ");
                text.Append(value[c].ToString("0.###"));
            }
            text.Append(')');
        }
    }
}
