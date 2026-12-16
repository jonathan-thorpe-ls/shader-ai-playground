using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>
    /// Writes what a scene holds as a flat JSON object: one entry per visible serialized
    /// property, keyed <c>hierarchy/path|ComponentType|property.path</c>, sorted, one entry per
    /// line. Object references are written as asset paths (<c>Assets/...</c>, with
    /// <c>#name</c> for a sub-asset) or hierarchy paths (<c>scene:path|Type</c>), so that two
    /// snapshots of the same content are equal whatever the file IDs, and a scene written by a
    /// builder can be compared with the hand-saved one it replaces (Phase 7, plan §5.3).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SceneSnapshot
    {
        /// <summary>The folder of the snapshots, under the project: <c>before/</c> holds the hand-saved scenes.</summary>
        public const string Folder = "Temp/ReactiveGeometryScenes";

        private static readonly HashSet<string> SkippedProperties = new(StringComparer.Ordinal)
        {
            "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset",
            "m_GameObject", "m_Component", "m_EditorHideFlags", "m_EditorClassIdentifier"
        };

        /// <summary>The entries of every GameObject of a loaded scene, sorted by key.</summary>
        public static SortedDictionary<string, string> Capture(Scene scene)
        {
            var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (GameObject root in scene.GetRootGameObjects())
                CaptureTree(root.transform, HierarchyName(root.transform), entries);
            return entries;
        }

        /// <summary>The snapshot as JSON text: one <c>"key": "value"</c> pair per line.</summary>
        public static string ToJson(SortedDictionary<string, string> entries)
        {
            var text = new StringBuilder();
            text.Append("{\n");
            int index = 0;
            foreach (KeyValuePair<string, string> entry in entries)
            {
                text.Append("  ").Append(Quote(entry.Key)).Append(": ").Append(Quote(entry.Value));
                text.Append(++index < entries.Count ? ",\n" : "\n");
            }
            text.Append("}\n");
            return text.ToString();
        }

        /// <summary>Reads a snapshot written by <see cref="ToJson"/>.</summary>
        public static SortedDictionary<string, string> FromJson(string json)
        {
            var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
            int position = 0;
            while (true)
            {
                int start = json.IndexOf('"', position);
                if (start < 0) break;
                string key = ReadString(json, ref start);
                int colon = json.IndexOf(':', start);
                int valueStart = json.IndexOf('"', colon);
                string value = ReadString(json, ref valueStart);
                entries[key] = value;
                position = valueStart;
            }
            return entries;
        }

        /// <summary>
        /// The differences from <paramref name="before"/> to <paramref name="after"/>, one line
        /// each: <c>- key = value</c> (gone), <c>+ key = value</c> (new), <c>~ key: a -> b</c>.
        /// </summary>
        public static List<string> Compare(
            SortedDictionary<string, string> before,
            SortedDictionary<string, string> after)
        {
            var lines = new List<string>();
            foreach (KeyValuePair<string, string> entry in before)
            {
                if (!after.TryGetValue(entry.Key, out string value))
                    lines.Add($"- {entry.Key} = {entry.Value}");
                else if (!string.Equals(value, entry.Value, StringComparison.Ordinal))
                    lines.Add($"~ {entry.Key}: {entry.Value} -> {value}");
            }
            foreach (KeyValuePair<string, string> entry in after)
                if (!before.ContainsKey(entry.Key))
                    lines.Add($"+ {entry.Key} = {entry.Value}");
            return lines;
        }

        /// <summary>
        /// Opens the scene at <paramref name="assetPath"/> additively, writes its snapshot to
        /// <c>Temp/ReactiveGeometryScenes/&lt;stage&gt;/&lt;relativePath&gt;.json</c> and closes it
        /// again without saving. Returns the file written.
        /// </summary>
        public static string Write(string assetPath, string relativePath, string stage)
        {
            // A scene already open is read as it is in the Editor (unsaved changes included)
            // and left open.
            bool open = SceneManager.GetSceneByPath(assetPath).isLoaded;
            Scene scene = open
                ? SceneManager.GetSceneByPath(assetPath)
                : EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Additive);
            try
            {
                string file = Path.Combine(Folder, stage, relativePath + ".json");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, ToJson(Capture(scene)));
                return file;
            }
            finally
            {
                if (!open)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>Writes the snapshot of every catalogue scene under <paramref name="stage"/>.</summary>
        public static void WriteAll(string stage)
        {
            foreach (DemoScene demo in ReactiveGeometryDemoCatalogue.Scenes)
                Write(demo.AssetPath, demo.Path, stage);
            Debug.Log($"Reactive Geometry: wrote {ReactiveGeometryDemoCatalogue.Scenes.Length} scene snapshots to {Folder}/{stage}.");
        }

        /// <summary>
        /// Compares <c>before/</c> with <c>after/</c> for every catalogue scene that has both, and
        /// writes the differences to <c>Temp/ReactiveGeometryScenes/diff/&lt;scene&gt;.txt</c>.
        /// Returns the number of differing entries over all scenes.
        /// </summary>
        public static int CompareAll()
        {
            int total = 0;
            foreach (DemoScene demo in ReactiveGeometryDemoCatalogue.Scenes)
            {
                string before = Path.Combine(Folder, "before", demo.Path + ".json");
                string after = Path.Combine(Folder, "after", demo.Path + ".json");
                if (!File.Exists(before) || !File.Exists(after))
                    continue;
                List<string> lines = Compare(FromJson(File.ReadAllText(before)), FromJson(File.ReadAllText(after)));
                string file = Path.Combine(Folder, "diff", demo.Path + ".txt");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllLines(file, lines);
                total += lines.Count;
            }
            Debug.Log($"Reactive Geometry: {total} snapshot differences, written to {Folder}/diff.");
            return total;
        }

        [MenuItem("Sonosthesia/Reactive Geometry/Snapshots/Write Before (Saved Scenes)")]
        private static void WriteBeforeMenu() => WriteAll("before");

        [MenuItem("Sonosthesia/Reactive Geometry/Snapshots/Write After (Built Scenes)")]
        private static void WriteAfterMenu() => WriteAll("after");

        [MenuItem("Sonosthesia/Reactive Geometry/Snapshots/Compare Before And After")]
        private static void CompareMenu() => CompareAll();

        private static void CaptureTree(Transform transform, string path, SortedDictionary<string, string> entries)
        {
            CaptureObject(transform.gameObject, path + "|GameObject", entries);
            // Neither of these is a visible property, and a component without visible
            // properties (an AudioListener) would otherwise leave no entry at all.
            entries[path + "|GameObject|#active"] = transform.gameObject.activeSelf ? "true" : "false";
            var typeCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            Component[] components = transform.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                string type = component == null ? "MissingScript" : component.GetType().FullName;
                typeCounts.TryGetValue(type, out int count);
                typeCounts[type] = count + 1;
                string key = count == 0 ? $"{path}|{type}" : $"{path}|{type}[{count}]";
                entries[key + "|#index"] = i.ToString(CultureInfo.InvariantCulture);
                if (component is Behaviour behaviour)
                    entries[key + "|#enabled"] = behaviour.enabled ? "true" : "false";
                if (component == null)
                    entries[key] = "missing";
                else
                    CaptureObject(component, key, entries);
            }

            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                CaptureTree(child, path + "/" + HierarchyName(child), entries);
            }
        }

        private static void CaptureObject(Object target, string prefix, SortedDictionary<string, string> entries)
        {
            using var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.GetIterator();
            bool enter = true;
            while (property.NextVisible(enter))
            {
                enter = true;
                if (property.depth == 0 && SkippedProperties.Contains(property.name))
                {
                    enter = false;
                    continue;
                }

                string value = Format(property, ref enter);
                if (value != null)
                    entries[prefix + "|" + property.propertyPath] = value;
            }
        }

        private static string Format(SerializedProperty property, ref bool enter)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.Character:
                case SerializedPropertyType.ArraySize:
                case SerializedPropertyType.FixedBufferSize:
                    return property.longValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean:
                    return property.boolValue ? "true" : "false";
                case SerializedPropertyType.Float:
                    return Number(property.doubleValue);
                case SerializedPropertyType.String:
                    enter = false;
                    return property.stringValue;
                case SerializedPropertyType.Enum:
                    return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length
                        ? property.enumNames[property.enumValueIndex]
                        : property.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Color:
                    Color c = property.colorValue;
                    return $"({Number(c.r)}, {Number(c.g)}, {Number(c.b)}, {Number(c.a)})";
                case SerializedPropertyType.Vector2:
                    enter = false;
                    return $"({Number(property.vector2Value.x)}, {Number(property.vector2Value.y)})";
                case SerializedPropertyType.Vector3:
                    enter = false;
                    Vector3 v = property.vector3Value;
                    return $"({Number(v.x)}, {Number(v.y)}, {Number(v.z)})";
                case SerializedPropertyType.Vector4:
                    enter = false;
                    Vector4 w = property.vector4Value;
                    return $"({Number(w.x)}, {Number(w.y)}, {Number(w.z)}, {Number(w.w)})";
                case SerializedPropertyType.Quaternion:
                    enter = false;
                    Quaternion q = property.quaternionValue;
                    return $"({Number(q.x)}, {Number(q.y)}, {Number(q.z)}, {Number(q.w)})";
                case SerializedPropertyType.Vector2Int:
                    enter = false;
                    return property.vector2IntValue.ToString();
                case SerializedPropertyType.Vector3Int:
                    enter = false;
                    return property.vector3IntValue.ToString();
                case SerializedPropertyType.Rect:
                    enter = false;
                    Rect r = property.rectValue;
                    return $"({Number(r.x)}, {Number(r.y)}, {Number(r.width)}, {Number(r.height)})";
                case SerializedPropertyType.Bounds:
                    enter = false;
                    Bounds b = property.boundsValue;
                    return $"(center ({Number(b.center.x)}, {Number(b.center.y)}, {Number(b.center.z)}), " +
                           $"extents ({Number(b.extents.x)}, {Number(b.extents.y)}, {Number(b.extents.z)}))";
                case SerializedPropertyType.AnimationCurve:
                    enter = false;
                    return Curve(property.animationCurveValue);
                case SerializedPropertyType.Gradient:
                    enter = false;
                    return Gradient(property.gradientValue);
                case SerializedPropertyType.ObjectReference:
                case SerializedPropertyType.ExposedReference:
                    return Reference(property.objectReferenceValue);
                case SerializedPropertyType.ManagedReference:
                    return string.IsNullOrEmpty(property.managedReferenceFullTypename)
                        ? "null"
                        : property.managedReferenceFullTypename;
                default:
                    return null; // Generic: its children follow.
            }
        }

        private static string Reference(Object target)
        {
            if (target == null)
                return "null";
            string assetPath = AssetDatabase.GetAssetPath(target);
            if (!string.IsNullOrEmpty(assetPath))
            {
                return AssetDatabase.IsMainAsset(target)
                    ? assetPath
                    : $"{assetPath}#{target.name}:{target.GetType().Name}";
            }

            switch (target)
            {
                case GameObject gameObject:
                    return "scene:" + HierarchyPath(gameObject.transform);
                case Component component:
                    return "scene:" + HierarchyPath(component.transform) + "|" + component.GetType().FullName;
                default:
                    return $"object:{target.GetType().FullName}:{target.name}";
            }
        }

        private static string HierarchyPath(Transform transform)
        {
            string path = HierarchyName(transform);
            for (Transform parent = transform.parent; parent != null; parent = parent.parent)
                path = HierarchyName(parent) + "/" + path;
            return path;
        }

        /// <summary>The object's name, with <c>[n]</c> when n earlier siblings have the same name.</summary>
        private static string HierarchyName(Transform transform)
        {
            int same = 0;
            if (transform.parent != null)
            {
                for (int i = 0; i < transform.GetSiblingIndex(); i++)
                    if (transform.parent.GetChild(i).name == transform.name)
                        same++;
            }
            else
            {
                GameObject[] roots = transform.gameObject.scene.GetRootGameObjects();
                foreach (GameObject root in roots)
                {
                    if (root.transform == transform) break;
                    if (root.name == transform.name) same++;
                }
            }
            return same == 0 ? transform.name : $"{transform.name}[{same}]";
        }

        private static string Curve(AnimationCurve curve)
        {
            if (curve == null) return "null";
            var text = new StringBuilder("[");
            foreach (Keyframe key in curve.keys)
                text.Append($"({Number(key.time)}, {Number(key.value)}, {Number(key.inTangent)}, {Number(key.outTangent)})");
            return text.Append(']').ToString();
        }

        private static string Gradient(Gradient gradient)
        {
            if (gradient == null) return "null";
            var text = new StringBuilder("[");
            foreach (GradientColorKey key in gradient.colorKeys)
                text.Append($"(c {Number(key.time)} {Number(key.color.r)} {Number(key.color.g)} {Number(key.color.b)})");
            foreach (GradientAlphaKey key in gradient.alphaKeys)
                text.Append($"(a {Number(key.time)} {Number(key.alpha)})");
            return text.Append(']').ToString();
        }

        private static string Number(double value) =>
            ((float)value).ToString("R", CultureInfo.InvariantCulture);

        private static string Quote(string text)
        {
            var quoted = new StringBuilder(text.Length + 2);
            quoted.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': quoted.Append("\\\""); break;
                    case '\\': quoted.Append("\\\\"); break;
                    case '\n': quoted.Append("\\n"); break;
                    case '\r': quoted.Append("\\r"); break;
                    case '\t': quoted.Append("\\t"); break;
                    default:
                        if (c < ' ') quoted.Append($"\\u{(int)c:x4}");
                        else quoted.Append(c);
                        break;
                }
            }
            return quoted.Append('"').ToString();
        }

        private static string ReadString(string json, ref int position)
        {
            // position is on the opening quote; leaves it after the closing one.
            var text = new StringBuilder();
            int i = position + 1;
            while (json[i] != '"')
            {
                char c = json[i++];
                if (c != '\\')
                {
                    text.Append(c);
                    continue;
                }
                char escaped = json[i++];
                switch (escaped)
                {
                    case 'n': text.Append('\n'); break;
                    case 'r': text.Append('\r'); break;
                    case 't': text.Append('\t'); break;
                    case 'u':
                        text.Append((char)int.Parse(json.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: text.Append(escaped); break;
                }
            }
            position = i + 1;
            return text.ToString();
        }
    }
}
