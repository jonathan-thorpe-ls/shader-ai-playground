using System.Text;
using UnityEditor;
using UnityEngine.UIElements;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>Shows the import report: what came in, and what was lost or changed.</summary>
    [CustomEditor(typeof(ReactiveModelAsset))]
    public sealed class ReactiveModelAssetEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            ReactiveModelAsset asset = (ReactiveModelAsset)target;
            ReactiveModelContent content = asset.Content;
            ImportReport report = content.report;
            VisualElement root = new();

            foreach (string error in report.errors)
                root.Add(new HelpBox(error, HelpBoxMessageType.Error));
            if (!report.valid)
            {
                if (report.errors.Length == 0)
                    root.Add(new HelpBox("The model did not import.", HelpBoxMessageType.Error));
                return root;
            }

            root.Add(Section("Model", Summary(content)));
            root.Add(Section("Attributes", AttributeTable(content)));
            foreach (string warning in report.warnings)
                root.Add(new HelpBox(warning, HelpBoxMessageType.Warning));
            return root;
        }

        public static string Summary(ReactiveModelContent content)
        {
            ImportReport report = content.report;
            StringBuilder text = new();
            text.AppendLine($"Name: {content.modelName}");
            text.AppendLine($"Points: {report.points} (from {report.renderVertices} file vertices)");
            text.AppendLine($"Triangles: {report.triangles}");
            text.AppendLine($"Edges: {report.edges}" +
                            (report.closed ? ", closed surface" : $", {report.boundaryEdges} on the boundary"));
            text.AppendLine($"Regions: {report.regions}" + RegionNote(content));
            if (report.joints > 0)
                text.AppendLine(
                    $"Paths: {report.paths} from {report.joints} bones, {report.pathSamples} samples, " +
                    $"{report.pathDepth + 1} level(s)");
            if (report.curvePaths)
                text.AppendLine(
                    $"Paths: {report.paths} from curves ({report.closedPaths} closed), {report.pathSamples} samples, " +
                    $"{report.pathDepth + 1} level(s)");
            if (report.trimmedPoints > 0)
                text.AppendLine($"Points trimmed to four path samples: {report.trimmedPoints}");
            foreach (ImportedClip clip in content.clips)
                text.AppendLine(
                    $"Clip '{clip.name}': {clip.Duration:0.##} s, {clip.frameCount} frames at {clip.frameRate:0.#} per second" +
                    (clip.loops ? ", loops" : string.Empty));
            ImportedShapeSet shapes = content.shapes;
            for (int shape = 0; shape < shapes.Count; shape++)
                text.AppendLine(
                    $"Shape '{shapes.names[shape]}': moves {shapes.moving[shape]} point(s), at most {shapes.largest[shape]:0.###} m");
            text.AppendLine($"Profile {report.profile}, Blender {report.blender}, exporter {report.exporter}");
            return text.ToString().TrimEnd();
        }

        private static string RegionNote(ReactiveModelContent content)
        {
            ImportedRegionSet regions = content.regionSet;
            if (!regions.HasRegions)
                return string.Empty;
            string axes = regions.authoredAxes ? "axes from RegionAxis" : "axes point outward";
            return regions.sharedPoints == 0
                ? $", separate pieces, {axes}"
                : $", {regions.sharedPoints} point(s) shared between regions (their triangles stretch " +
                  $"if regions are moved apart), {axes}";
        }

        public static string AttributeTable(ReactiveModelContent content)
        {
            StringBuilder text = new();
            if (content.masses.Length > 0)
                text.AppendLine("Mass: per point, used by the simulation");
            if (content.deformationWeights.Length > 0)
                text.AppendLine("DeformationWeight: per point, used by fields");
            foreach (ImportedAttribute attribute in content.attributes)
            {
                text.Append($"{attribute.id}: {attribute.domain} {attribute.format}");
                if (!string.IsNullOrEmpty(attribute.kind))
                    text.Append($" ({attribute.kind})");
                if (attribute.hasRange)
                    text.Append($", {attribute.minimum:0.###} to {attribute.maximum:0.###}");
                if (!string.IsNullOrEmpty(attribute.unit))
                    text.Append($" {attribute.unit}");
                text.AppendLine();
            }
            return text.Length == 0 ? "None beyond the standard streams." : text.ToString().TrimEnd();
        }

        private static VisualElement Section(string title, string body)
        {
            Foldout foldout = new() { text = title, value = true };
            Label label = new(body);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.selection.isSelectable = true;
            foldout.Add(label);
            return foldout;
        }
    }
}
