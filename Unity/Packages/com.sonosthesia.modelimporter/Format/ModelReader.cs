using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

// Kept at Play. The attribute that says so is Unity's, and this assembly has no engine references.
#pragma warning disable UAL0010, UAL0013
namespace Sonosthesia.ModelImporter.Format
{
    /// <summary>
    /// Reads a model file (a GLB written by the <c>sonosthesia_rgeo</c> Blender
    /// package) into a <see cref="ModelDocument"/>. It accepts exactly the profiles
    /// and says what is wrong otherwise; it is not a general glTF reader. Profile 1
    /// is one annotated triangle mesh, with an optional armature; profile 2 adds a
    /// second mesh, of lines, that carries paths drawn as curves.
    /// </summary>
    public static class ModelReader
    {
        public const int MinimumProfile = 1;
        /// <summary>The highest profile this reader understands; also the profile of <c>schema.json</c>.</summary>
        public const int SupportedProfile = 2;
        /// <summary>The profile of a file whose paths are carried as curves.</summary>
        public const int CurvesProfile = 2;
        public const string ExtrasKey = "sonosthesia_rgeo";
        /// <summary>The extras key of the mesh of lines that carries curve paths.</summary>
        public const string CarrierKey = "sonosthesia_rgeo_paths";
        /// <summary>Shape-key attributes: id prefix and file prefix (Blender/sonosthesia_rgeo/schema.json, "shapes").</summary>
        public const string ShapeIdPrefix = "Shape.";
        public const string ShapeFilePrefix = "_SK_";
        /// <summary>A point whose delta is longer than this is counted as moved, as the Blender package counts it.</summary>
        public const float ShapeMovingThreshold = 1e-6f;

        private const int LinesMode = 1;

        private const int TrianglesMode = 4;
        private const float IdentityTolerance = 1e-5f;
        // The exporter writes joint scales such as 0.99999994.
        private const float ScaleTolerance = 1e-4f;

        // Joint properties written by the Blender package (paths.py).
        public const string LengthKey = "rgeo_length";
        public const string ChainKey = "rgeo_chain";
        public const string ResponseKey = "rgeo_response";
        public const string HeadResponseKey = "rgeo_head_response";

        private static readonly Dictionary<string, int> FormatWidths = new()
        {
            { "Float", 1 }, { "Float2", 2 }, { "Float3", 3 }, { "Float4", 4 }, { "UInt", 1 }
        };

        public static ModelDocument Read(byte[] data)
        {
            GlbContainer container = GlbContainer.Parse(data);
            JObject json = container.Json;

            if (json["extensionsRequired"] is JArray required && required.Count > 0)
                throw new ModelFormatException(
                    $"The file requires glTF extensions ({string.Join(", ", required)}); the model profile uses none.");

            (JObject mesh, int meshIndex) = FindModelMesh(json);
            JObject extras = ReadExtras(mesh);

            ModelDocument document = new()
            {
                Profile = (int?)extras["profile"] ?? 0,
                Name = (string)extras["name"] ?? (string)mesh["name"] ?? "Model",
                Blender = (string)extras["blender"] ?? string.Empty,
                Exporter = (string)extras["exporter"] ?? string.Empty,
                Generator = (string)json["asset"]?["generator"] ?? string.Empty
            };
            if (document.Profile < MinimumProfile || document.Profile > SupportedProfile)
                throw new ModelFormatException(
                    $"The file uses model profile {document.Profile}; this importer reads profiles " +
                    $"{MinimumProfile} to {SupportedProfile}.");

            JArray nodes = Nodes(json, out int[] parents);
            int meshNode = RequireIdentityTransform(nodes, parents, meshIndex);

            if (mesh["primitives"] is not JArray primitives || primitives.Count != 1)
                throw new ModelFormatException(
                    "The mesh must have exactly one primitive: use one material slot at most.");
            JObject primitive = (JObject)primitives[0];
            if (((int?)primitive["mode"] ?? TrianglesMode) != TrianglesMode)
                throw new ModelFormatException("The mesh primitive is not a triangle list.");
            if (primitive["targets"] != null)
                throw new ModelFormatException("Morph targets are outside the model profiles.");
            if (primitive["attributes"] is not JObject attributes)
                throw new ModelFormatException("The mesh primitive has no attributes.");
            if (primitive["indices"] == null)
                throw new ModelFormatException("The mesh primitive has no index buffer.");

            document.Positions = ReadStream(container, attributes, "POSITION", 3, required: true);
            document.RenderVertexCount = document.Positions.Length / 3;
            document.Normals = ReadStream(container, attributes, "NORMAL", 3, required: true);
            document.Tangents = ReadStream(container, attributes, "TANGENT", 4, required: false);
            document.Coordinates = ReadStream(container, attributes, "TEXCOORD_0", 2, required: false);
            RequireCount(document, document.Normals, 3, "NORMAL");
            RequireCount(document, document.Tangents, 4, "TANGENT");
            RequireCount(document, document.Coordinates, 2, "TEXCOORD_0");

            int indexAccessor = (int)primitive["indices"];
            if (container.AccessorWidth(indexAccessor) != 1)
                throw new ModelFormatException("The index accessor is not scalar.");
            document.Indices = container.ReadIntegers(indexAccessor);
            if (document.Indices.Length == 0 || document.Indices.Length % 3 != 0)
                throw new ModelFormatException("The index count is not a positive multiple of three.");
            foreach (int index in document.Indices)
            {
                if (index >= document.RenderVertexCount)
                    throw new ModelFormatException("A triangle refers to a vertex that does not exist.");
            }

            ReadAttributes(container, attributes, extras, document);
            document.Skin = ReadSkin(
                container, json, nodes, parents, meshNode, attributes, document.RenderVertexCount);
            document.Curves = ReadCurves(container, json, nodes, parents);
            if (document.Curves != null && document.Profile < CurvesProfile)
                throw new ModelFormatException(
                    $"The file carries curve paths, which need model profile {CurvesProfile}; it says {document.Profile}.");
            if (document.Curves == null && document.Profile >= CurvesProfile)
                throw new ModelFormatException(
                    $"The file uses model profile {document.Profile} but has no mesh of curve paths ('{CarrierKey}').");
            if (document.Curves != null && document.Skin != null)
                throw new ModelFormatException(
                    "The model has an armature and curve paths; a file carries one or the other.");
            document.Manifest = ReadManifest(extras);
            return document;
        }

        private static (JObject mesh, int index) FindModelMesh(JObject json)
        {
            JObject found = null;
            int foundIndex = -1;
            if (json["meshes"] is JArray meshes)
            {
                for (int index = 0; index < meshes.Count; index++)
                {
                    if (meshes[index]["extras"]?[ExtrasKey] == null)
                        continue;
                    if (found != null)
                        throw new ModelFormatException("The file holds more than one annotated model mesh.");
                    found = (JObject)meshes[index];
                    foundIndex = index;
                }
            }
            if (found == null)
                throw new ModelFormatException(
                    $"No mesh carries '{ExtrasKey}' extras. Export the model with the sonosthesia_rgeo Blender package.");
            return (found, foundIndex);
        }

        private static JObject ReadExtras(JObject mesh)
        {
            JToken token = mesh["extras"][ExtrasKey];
            // A custom property set from a dictionary is exported as an object; one
            // set from a JSON string is exported as that string. Accept both.
            if (token.Type == JTokenType.String)
            {
                try
                {
                    token = JToken.Parse((string)token);
                }
                catch (Exception exception)
                {
                    throw new ModelFormatException($"The '{ExtrasKey}' extras string is not JSON.", exception);
                }
            }
            if (token is not JObject extras)
                throw new ModelFormatException($"The '{ExtrasKey}' extras are not an object.");
            return extras;
        }

        private static float[] ReadStream(
            GlbContainer container, JObject attributes, string name, int width, bool required)
        {
            if (attributes[name] == null)
            {
                if (required)
                    throw new ModelFormatException($"The mesh has no {name} attribute.");
                return null;
            }
            int accessor = (int)attributes[name];
            if (container.AccessorWidth(accessor) != width)
                throw new ModelFormatException($"{name} has {container.AccessorWidth(accessor)} components, expected {width}.");
            return container.ReadFloats(accessor);
        }

        private static void RequireCount(ModelDocument document, float[] values, int width, string name)
        {
            if (values != null && values.Length != document.RenderVertexCount * width)
                throw new ModelFormatException($"{name} does not have one element per vertex.");
        }

        private static void ReadAttributes(
            GlbContainer container, JObject attributes, JObject extras, ModelDocument document)
        {
            if (extras["attributes"] is not JObject schema)
                throw new ModelFormatException("The model extras have no attribute table.");

            HashSet<string> ids = new();
            foreach (JProperty entry in schema.Properties())
            {
                if (entry.Value is not JObject description)
                    throw new ModelFormatException($"The description of {entry.Name} is not an object.");
                if (attributes[entry.Name] == null)
                    throw new ModelFormatException(
                        $"The schema describes {entry.Name}, but the mesh has no such attribute.");
                ModelAttribute attribute = new()
                {
                    FileName = entry.Name,
                    Id = (string)description["id"],
                    Domain = (string)description["domain"] ?? "Vertex",
                    Format = (string)description["format"],
                    Interpolation = (string)description["interpolation"] ?? "Smooth",
                    Kind = (string)description["kind"] ?? string.Empty,
                    Role = (string)description["role"] ?? string.Empty,
                    Shape = (string)description["shape"] ?? string.Empty,
                    Unit = (string)description["unit"] ?? string.Empty
                };
                if (string.IsNullOrEmpty(attribute.Id))
                    throw new ModelFormatException($"{entry.Name} has no attribute id.");
                if (!ids.Add(attribute.Id))
                    throw new ModelFormatException($"Attribute id '{attribute.Id}' is used twice.");
                if (attribute.Format == null || !FormatWidths.TryGetValue(attribute.Format, out int width))
                    throw new ModelFormatException($"{entry.Name} has unknown format '{attribute.Format}'.");
                if (attribute.Domain != "Vertex" && attribute.Domain != "Primitive" && attribute.Domain != "Region")
                    throw new ModelFormatException($"{entry.Name} has unsupported domain '{attribute.Domain}'.");
                if (attribute.Interpolation != "Smooth" && attribute.Interpolation != "Flat")
                    throw new ModelFormatException($"{entry.Name} has unknown interpolation '{attribute.Interpolation}'.");
                if (description["range"] is JArray range)
                {
                    if (range.Count != 2)
                        throw new ModelFormatException($"The range of {entry.Name} needs two numbers.");
                    attribute.HasRange = true;
                    attribute.Minimum = (float)range[0];
                    attribute.Maximum = (float)range[1];
                    if (!(attribute.Maximum >= attribute.Minimum))
                        throw new ModelFormatException($"The range of {entry.Name} is reversed.");
                }
                // Custom vectors are stored in Blender's axes. Without a kind the
                // importer cannot know whether to convert them, and will not guess.
                if (width == 3 && attribute.Kind != "direction" && attribute.Kind != "position" &&
                    attribute.Kind != "displacement" && attribute.Kind != "data")
                    throw new ModelFormatException(
                        $"{entry.Name} is a vector without a kind (direction, position, displacement or data).");
                if (width == 4 && attribute.Kind != "data")
                    throw new ModelFormatException($"{entry.Name} has four components and must be of kind 'data'.");

                if (attribute.Role == ModelRoles.Shape)
                {
                    if (attribute.Domain != "Vertex" || attribute.Format != "Float3" || attribute.Kind != "displacement")
                        throw new ModelFormatException(
                            $"{entry.Name} is a shape key and must be a per-point Float3 of kind 'displacement'.");
                    if (string.IsNullOrEmpty(attribute.Shape))
                        throw new ModelFormatException($"{entry.Name} is a shape key without a name.");
                    if (attribute.Id != ShapeIdPrefix + attribute.Shape)
                        throw new ModelFormatException(
                            $"{entry.Name} carries shape '{attribute.Shape}' but has id '{attribute.Id}'.");
                }
                else if (entry.Name.StartsWith(ShapeFilePrefix, StringComparison.Ordinal))
                    throw new ModelFormatException($"{entry.Name} is named as a shape key but has no shape role.");

                int accessor = (int)attributes[entry.Name];
                if (!container.AccessorIsFloat(accessor))
                    throw new ModelFormatException($"{entry.Name} is not stored as 32-bit floats.");
                if (container.AccessorWidth(accessor) != width)
                    throw new ModelFormatException(
                        $"{entry.Name} has {container.AccessorWidth(accessor)} components; " +
                        $"its format {attribute.Format} needs {width}.");
                attribute.Width = width;
                attribute.Values = container.ReadFloats(accessor);
                if (attribute.Values.Length != document.RenderVertexCount * width)
                    throw new ModelFormatException($"{entry.Name} does not have one element per vertex.");
                document.Attributes.Add(attribute);
            }

            foreach (JProperty attribute in attributes.Properties())
            {
                if (attribute.Name.StartsWith("_", StringComparison.Ordinal) && schema[attribute.Name] == null)
                    throw new ModelFormatException(
                        $"The mesh has attribute {attribute.Name}, which the schema does not describe.");
            }
            if (document.FindRole(ModelRoles.PointId) == null)
                throw new ModelFormatException("The model has no point id attribute, so it cannot be welded.");
        }

        private static ModelManifest ReadManifest(JObject extras)
        {
            if (extras["manifest"] is not JObject manifest)
                throw new ModelFormatException("The model extras have no manifest.");
            JToken closed = manifest["closed"];
            return new ModelManifest
            {
                Points = (int?)manifest["points"] ?? -1,
                Triangles = (int?)manifest["triangles"] ?? -1,
                Edges = (int?)manifest["edges"] ?? -1,
                Regions = (int?)manifest["regions"] ?? 1,
                Joints = (int?)manifest["joints"] ?? 0,
                Paths = (int?)manifest["paths"] ?? -1,
                Samples = (int?)manifest["samples"] ?? -1,
                Clips = ReadNames(manifest["clips"]),
                ClipProbes = ReadProbes(manifest["clip_probes"]),
                Shapes = ReadShapes(manifest["shapes"]),
                // Blender may write a boolean property as true/false or as 1/0.
                Closed = closed != null &&
                    (closed.Type == JTokenType.Boolean ? (bool)closed : (double)closed != 0.0)
            };
        }

        private static ModelShapeSummary[] ReadShapes(JToken token)
        {
            if (token == null)
                return Array.Empty<ModelShapeSummary>();
            if (token is not JArray rows)
                throw new ModelFormatException("The manifest's shapes are not a list.");
            ModelShapeSummary[] shapes = new ModelShapeSummary[rows.Count];
            HashSet<string> names = new();
            for (int index = 0; index < shapes.Length; index++)
            {
                if (rows[index] is not JObject row || string.IsNullOrEmpty((string)row["name"]))
                    throw new ModelFormatException($"Shape {index} of the manifest has no name.");
                shapes[index] = new ModelShapeSummary
                {
                    Name = (string)row["name"],
                    Largest = (float?)row["largest"] ?? -1f,
                    Moving = (int?)row["moving"] ?? -1
                };
                if (!names.Add(shapes[index].Name))
                    throw new ModelFormatException($"The manifest names shape '{shapes[index].Name}' twice.");
            }
            return shapes;
        }

        private static ModelClipProbe[] ReadProbes(JToken token)
        {
            if (token is not JObject probes)
                return Array.Empty<ModelClipProbe>();
            List<ModelClipProbe> result = new();
            foreach (JProperty entry in probes.Properties())
            {
                if (entry.Value is not JObject description)
                    throw new ModelFormatException($"The probe of clip '{entry.Name}' is not an object.");
                ModelClipProbe probe = new()
                {
                    Clip = entry.Name,
                    Time = (float?)description["time"] ?? 0f,
                    Bones = ReadNames(description["bones"]),
                    Tails = ReadNumbers(description["tails"]),
                    Rolls = ReadNumbers(description["rolls"])
                };
                if (probe.Bones.Length == 0 || probe.Tails.Length != probe.Bones.Length * 3 ||
                    probe.Rolls.Length != probe.Bones.Length * 3)
                    throw new ModelFormatException(
                        $"The probe of clip '{entry.Name}' needs a tail and a roll, three numbers each, for every bone it names.");
                result.Add(probe);
            }
            return result.ToArray();
        }

        private static float[] ReadNumbers(JToken token)
        {
            if (token is not JArray values)
                return Array.Empty<float>();
            float[] numbers = new float[values.Count];
            for (int index = 0; index < numbers.Length; index++)
            {
                JToken value = values[index];
                if (value.Type != JTokenType.Float && value.Type != JTokenType.Integer)
                    throw new ModelFormatException("A clip probe holds something that is not a number.");
                numbers[index] = (float)value;
                if (float.IsNaN(numbers[index]) || float.IsInfinity(numbers[index]))
                    throw new ModelFormatException("A clip probe holds a number that is not finite.");
            }
            return numbers;
        }

        private static string[] ReadNames(JToken token)
        {
            if (token is not JArray values)
                return Array.Empty<string>();
            string[] names = new string[values.Count];
            for (int index = 0; index < names.Length; index++)
                names[index] = (string)values[index] ?? string.Empty;
            return names;
        }

        /// <summary>
        /// The paths carried by the mesh of lines whose extras hold <see cref="CarrierKey"/>,
        /// or <c>null</c> when there is none. Samples are put in sample order; every rule of
        /// the framework's path sets that the table can break is checked here.
        /// </summary>
        private static ModelCurves ReadCurves(GlbContainer container, JObject json, JArray nodes, int[] parents)
        {
            int carrierIndex = -1;
            if (json["meshes"] is JArray meshes)
            {
                for (int index = 0; index < meshes.Count; index++)
                {
                    if (meshes[index]["extras"]?[CarrierKey] == null)
                        continue;
                    if (carrierIndex >= 0)
                        throw new ModelFormatException("The file holds more than one mesh of curve paths.");
                    carrierIndex = index;
                }
            }
            if (carrierIndex < 0)
                return null;
            JObject mesh = (JObject)json["meshes"][carrierIndex];
            RequireIdentityTransform(nodes, parents, carrierIndex);
            if (mesh["primitives"] is not JArray primitives || primitives.Count != 1)
                throw new ModelFormatException("The mesh of curve paths must have exactly one primitive.");
            JObject primitive = (JObject)primitives[0];
            if (((int?)primitive["mode"] ?? TrianglesMode) != LinesMode)
                throw new ModelFormatException("The mesh of curve paths is not a list of lines.");
            if (primitive["attributes"] is not JObject attributes)
                throw new ModelFormatException("The mesh of curve paths has no attributes.");

            float[] positions = ReadStream(container, attributes, "POSITION", 3, required: true);
            int sampleCount = positions.Length / 3;
            float[] order = ReadCarrierScalar(container, attributes, "_SAMPLE_INDEX", sampleCount);
            float[] pathOfSample = ReadCarrierScalar(container, attributes, "_PATH_ID", sampleCount);
            float[] responses = ReadCarrierScalar(container, attributes, "_RESPONSE", sampleCount);

            JToken tableToken = mesh["extras"][CarrierKey];
            if (tableToken.Type == JTokenType.String)
            {
                try
                {
                    tableToken = JToken.Parse((string)tableToken);
                }
                catch (Exception exception)
                {
                    throw new ModelFormatException($"The '{CarrierKey}' extras string is not JSON.", exception);
                }
            }
            if (tableToken?["paths"] is not JArray rows || rows.Count == 0)
                throw new ModelFormatException("The mesh of curve paths has no table of paths.");

            ModelCurves curves = new()
            {
                Positions = new float[sampleCount * 3],
                PathIds = new int[sampleCount],
                Responses = new float[sampleCount],
                Offsets = new int[rows.Count],
                Counts = new int[rows.Count]
            };
            bool[] seen = new bool[sampleCount];
            for (int vertex = 0; vertex < sampleCount; vertex++)
            {
                int sample = WholeNumber(order[vertex], sampleCount, "_SAMPLE_INDEX");
                if (seen[sample])
                    throw new ModelFormatException($"Sample {sample} appears twice in the mesh of curve paths.");
                seen[sample] = true;
                curves.PathIds[sample] = WholeNumber(pathOfSample[vertex], rows.Count, "_PATH_ID");
                float response = responses[vertex];
                if (!(response >= 0f && response <= 1f))
                    throw new ModelFormatException($"Sample {sample} has response {response}; responses lie in 0 to 1.");
                curves.Responses[sample] = response;
                for (int axis = 0; axis < 3; axis++)
                {
                    float value = positions[vertex * 3 + axis];
                    if (float.IsNaN(value) || float.IsInfinity(value))
                        throw new ModelFormatException($"Sample {sample} has a position that is not finite.");
                    curves.Positions[sample * 3 + axis] = value;
                }
            }

            // A path's samples are consecutive, and paths follow the table's order.
            Array.Fill(curves.Offsets, -1);
            for (int sample = 0; sample < sampleCount; sample++)
            {
                int path = curves.PathIds[sample];
                if (curves.Offsets[path] < 0)
                {
                    if (path > 0 && curves.Offsets[path - 1] < 0)
                        throw new ModelFormatException($"The samples of path {path} come before those of path {path - 1}.");
                    curves.Offsets[path] = sample;
                }
                else if (curves.PathIds[sample - 1] != path)
                    throw new ModelFormatException($"The samples of path {path} are not consecutive.");
                curves.Counts[path]++;
            }

            for (int path = 0; path < rows.Count; path++)
            {
                if (rows[path] is not JObject row)
                    throw new ModelFormatException($"Entry {path} of the table of paths is not an object.");
                JToken closedToken = row["closed"];
                ModelCurvePath description = new()
                {
                    Name = (string)row["name"] ?? $"path {path}",
                    Closed = closedToken != null &&
                        (closedToken.Type == JTokenType.Boolean ? (bool)closedToken : (double)closedToken != 0.0),
                    Parent = (int?)row["parent"] ?? -1,
                    ParentSample = (int?)row["parent_sample"] ?? -1
                };
                int minimum = description.Closed ? 3 : 2;
                if (curves.Counts[path] < minimum)
                    throw new ModelFormatException(
                        $"Path '{description.Name}' has {curves.Counts[path]} sample(s); it needs at least {minimum}.");
                if (description.Parent >= 0)
                {
                    if (description.Parent >= path)
                        throw new ModelFormatException(
                            $"Path '{description.Name}' is attached to path {description.Parent}, which does not come before it.");
                    if (description.Closed)
                        throw new ModelFormatException($"Path '{description.Name}' is closed and attached; a closed path is a root.");
                    if (description.ParentSample < 0 || description.ParentSample >= curves.Counts[description.Parent])
                        throw new ModelFormatException(
                            $"Path '{description.Name}' is attached at sample {description.ParentSample}, which its parent does not have.");
                }
                else if (description.Parent != -1)
                    throw new ModelFormatException($"Path '{description.Name}' has parent {description.Parent}.");
                curves.Paths.Add(description);
            }
            return curves;
        }

        private static float[] ReadCarrierScalar(GlbContainer container, JObject attributes, string name, int count)
        {
            float[] values = ReadStream(container, attributes, name, 1, required: true);
            if (!container.AccessorIsFloat((int)attributes[name]))
                throw new ModelFormatException($"{name} of the curve paths is not stored as 32-bit floats.");
            if (values.Length != count)
                throw new ModelFormatException($"{name} of the curve paths does not have one value per sample.");
            return values;
        }

        private static int WholeNumber(float value, int limit, string name)
        {
            if (!(value >= 0f) || value >= limit || value != MathF.Floor(value))
                throw new ModelFormatException($"{name} of the curve paths holds {value}, which is not from 0 to {limit - 1}.");
            return (int)value;
        }

        private static JArray Nodes(JObject json, out int[] parents)
        {
            if (json["nodes"] is not JArray nodes)
                throw new ModelFormatException("The file has no nodes.");
            parents = new int[nodes.Count];
            Array.Fill(parents, -1);
            for (int index = 0; index < nodes.Count; index++)
            {
                if (nodes[index]["children"] is not JArray children)
                    continue;
                foreach (JToken child in children)
                {
                    int childIndex = (int)child;
                    if (childIndex >= 0 && childIndex < nodes.Count)
                        parents[childIndex] = index;
                }
            }
            return nodes;
        }

        /// <summary>
        /// The profile requires applied transforms: the mesh must sit in the scene
        /// untransformed, including through any parent such as its armature.
        /// Returns the node that uses the mesh.
        /// </summary>
        private static int RequireIdentityTransform(JArray nodes, int[] parents, int meshIndex)
        {
            int meshNode = -1;
            for (int index = 0; index < nodes.Count; index++)
            {
                if ((int?)nodes[index]["mesh"] != meshIndex)
                    continue;
                if (meshNode >= 0)
                    throw new ModelFormatException("The model mesh is used by more than one node.");
                meshNode = index;
            }
            if (meshNode < 0)
                throw new ModelFormatException("No node uses the model mesh.");
            RequireIdentityChain(nodes, parents, meshNode);
            return meshNode;
        }

        /// <summary>Requires <paramref name="node"/> and every ancestor to be untransformed.</summary>
        private static void RequireIdentityChain(JArray nodes, int[] parents, int node)
        {
            int guard = 0;
            for (; node >= 0; node = parents[node])
            {
                if (guard++ > nodes.Count)
                    throw new ModelFormatException("The node hierarchy has a cycle.");
                JObject description = (JObject)nodes[node];
                if (!IsIdentity(description))
                    throw new ModelFormatException(
                        $"Node '{(string)description["name"]}' has a transform. Apply location, rotation and " +
                        "scale in Blender and keep the armature at the origin.");
            }
        }

        private static ModelSkin ReadSkin(
            GlbContainer container, JObject json, JArray nodes, int[] parents, int meshNode,
            JObject attributes, int renderVertexCount)
        {
            JToken skinIndex = nodes[meshNode]["skin"];
            bool hasJoints = attributes["JOINTS_0"] != null;
            bool hasWeights = attributes["WEIGHTS_0"] != null;
            if (skinIndex == null)
            {
                if (hasJoints || hasWeights)
                    throw new ModelFormatException("The mesh has joint weights but its node names no skin.");
                if (json["animations"] is JArray { Count: > 0 })
                    throw new ModelFormatException(
                        "The file has animations but the model has no armature. Clips are actions of an armature.");
                return null;
            }
            if (json["skins"] is not JArray skins || (int)skinIndex < 0 || (int)skinIndex >= skins.Count)
                throw new ModelFormatException("The mesh node names a skin that does not exist.");
            if (!hasJoints || !hasWeights)
                throw new ModelFormatException("The mesh has a skin but no JOINTS_0 and WEIGHTS_0 attributes.");
            if (attributes["JOINTS_1"] != null || attributes["WEIGHTS_1"] != null)
                throw new ModelFormatException(
                    "The mesh has more than four joint influences per vertex; the model profile carries four.");
            if (skins[(int)skinIndex]["joints"] is not JArray jointNodes || jointNodes.Count == 0)
                throw new ModelFormatException("The skin has no joints.");

            Dictionary<int, int> jointOfNode = new();
            for (int joint = 0; joint < jointNodes.Count; joint++)
            {
                int node = (int)jointNodes[joint];
                if (node < 0 || node >= nodes.Count)
                    throw new ModelFormatException($"Joint {joint} refers to a node that does not exist.");
                if (!jointOfNode.TryAdd(node, joint))
                    throw new ModelFormatException($"Node {node} is listed as a joint twice.");
            }

            ModelSkin skin = new();
            for (int joint = 0; joint < jointNodes.Count; joint++)
            {
                int nodeIndex = (int)jointNodes[joint];
                JObject node = (JObject)nodes[nodeIndex];
                string name = (string)node["name"] ?? $"joint {joint}";
                if (node["matrix"] != null)
                    throw new ModelFormatException($"Joint '{name}' has a matrix; translation and rotation are expected.");
                if (!Matches(node["scale"], ScaleTolerance, 1f, 1f, 1f))
                    throw new ModelFormatException($"Joint '{name}' is scaled. Apply the armature's scale in Blender.");
                ModelJoint description = new() { Name = name };
                if (parents[nodeIndex] >= 0 && jointOfNode.TryGetValue(parents[nodeIndex], out int parentJoint))
                    description.Parent = parentJoint;
                else if (parents[nodeIndex] >= 0)
                    // A root joint: nothing above it may move it.
                    RequireIdentityChain(nodes, parents, parents[nodeIndex]);
                ReadNumbers(node["translation"], description.Translation, name, "translation");
                ReadNumbers(node["rotation"], description.Rotation, name, "rotation");

                JObject extras = node["extras"] as JObject;
                float? length = (float?)extras?[LengthKey];
                if (length == null || !(length.Value > 0f) || float.IsInfinity(length.Value))
                    throw new ModelFormatException(
                        $"Joint '{name}' has no positive '{LengthKey}' property. " +
                        "Export the model with the sonosthesia_rgeo Blender package.");
                description.Length = length.Value;
                description.Chain = (string)extras[ChainKey] ?? string.Empty;
                description.Response = ReadResponse(extras[ResponseKey], name, ResponseKey) ?? 1f;
                float? head = ReadResponse(extras[HeadResponseKey], name, HeadResponseKey);
                description.HasHeadResponse = head != null;
                description.HeadResponse = head ?? 1f;
                skin.Joints.Add(description);
            }

            int jointAccessor = (int)attributes["JOINTS_0"];
            int weightAccessor = (int)attributes["WEIGHTS_0"];
            if (container.AccessorWidth(jointAccessor) != 4 || container.AccessorWidth(weightAccessor) != 4)
                throw new ModelFormatException("JOINTS_0 and WEIGHTS_0 must have four components.");
            skin.JointIndices = container.ReadIntegers(jointAccessor);
            skin.JointWeights = container.ReadFloats(weightAccessor);
            if (skin.JointIndices.Length != renderVertexCount * 4 || skin.JointWeights.Length != renderVertexCount * 4)
                throw new ModelFormatException("The joint influences do not have one element per vertex.");
            for (int index = 0; index < skin.JointIndices.Length; index++)
            {
                float weight = skin.JointWeights[index];
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f)
                    throw new ModelFormatException("A joint weight is negative or not finite.");
                if (weight > 0f && skin.JointIndices[index] >= skin.Joints.Count)
                    throw new ModelFormatException("A vertex is weighted to a joint that does not exist.");
            }
            ReadClips(container, json, jointOfNode, skin);
            return skin;
        }

        /// <summary>
        /// The file's animations, as tracks per joint. The profile carries sampled
        /// rotation and translation keys of joints and nothing else; scale keys are
        /// noted and dropped.
        /// </summary>
        private static void ReadClips(
            GlbContainer container, JObject json, Dictionary<int, int> jointOfNode, ModelSkin skin)
        {
            if (json["animations"] is not JArray animations)
                return;
            int jointCount = skin.Joints.Count;
            for (int index = 0; index < animations.Count; index++)
            {
                if (animations[index] is not JObject animation)
                    throw new ModelFormatException($"Animation {index} is malformed.");
                string name = (string)animation["name"];
                if (string.IsNullOrWhiteSpace(name))
                    throw new ModelFormatException($"Animation {index} has no name.");
                foreach (ModelClip earlier in skin.Clips)
                {
                    if (earlier.Name == name)
                        throw new ModelFormatException($"Two animations are called '{name}'.");
                }
                if (animation["channels"] is not JArray channels || animation["samplers"] is not JArray samplers)
                    throw new ModelFormatException($"Clip '{name}' has no channels or no samplers.");

                ModelClip clip = new()
                {
                    Name = name,
                    Rotations = new ModelTrack[jointCount],
                    Translations = new ModelTrack[jointCount],
                    Start = float.PositiveInfinity,
                    End = float.NegativeInfinity
                };
                foreach (JToken channelToken in channels)
                {
                    JObject target = channelToken["target"] as JObject;
                    int? node = (int?)target?["node"];
                    string path = (string)target?["path"];
                    if (node == null || !jointOfNode.TryGetValue(node.Value, out int joint))
                        throw new ModelFormatException(
                            $"Clip '{name}' animates something that is not a joint of the model's skin.");
                    string jointName = skin.Joints[joint].Name;
                    int width = path switch
                    {
                        "rotation" => 4,
                        "translation" => 3,
                        "scale" => 3,
                        _ => throw new ModelFormatException(
                            $"Clip '{name}' animates the {path ?? "unnamed property"} of joint '{jointName}'; " +
                            "the model profile carries rotation and translation.")
                    };
                    int samplerIndex = (int?)channelToken["sampler"] ?? -1;
                    if (samplerIndex < 0 || samplerIndex >= samplers.Count || samplers[samplerIndex] is not JObject sampler)
                        throw new ModelFormatException($"Clip '{name}' refers to a sampler that does not exist.");
                    string interpolation = (string)sampler["interpolation"] ?? "LINEAR";
                    if (interpolation != "LINEAR" && interpolation != "STEP")
                        throw new ModelFormatException(
                            $"Clip '{name}' has {interpolation} keys. The model profile needs sampled keys: " +
                            "export with the sonosthesia_rgeo Blender package.");
                    int? input = (int?)sampler["input"];
                    int? output = (int?)sampler["output"];
                    if (input == null || output == null ||
                        container.AccessorWidth(input.Value) != 1 || container.AccessorWidth(output.Value) != width)
                        throw new ModelFormatException(
                            $"Clip '{name}': the {path} keys of joint '{jointName}' have the wrong shape.");
                    float[] times = container.ReadFloats(input.Value);
                    float[] values = container.ReadFloats(output.Value);
                    if (times.Length == 0 || values.Length != times.Length * width)
                        throw new ModelFormatException(
                            $"Clip '{name}': joint '{jointName}' has {times.Length} key time(s) for " +
                            $"{values.Length / width} {path} value(s).");
                    for (int key = 0; key < times.Length; key++)
                    {
                        float time = times[key];
                        if (float.IsNaN(time) || float.IsInfinity(time) || time < 0f ||
                            (key > 0 && !(time > times[key - 1])))
                            throw new ModelFormatException(
                                $"Clip '{name}': the key times of joint '{jointName}' are not increasing from zero or later.");
                    }
                    foreach (float value in values)
                    {
                        if (float.IsNaN(value) || float.IsInfinity(value))
                            throw new ModelFormatException(
                                $"Clip '{name}': joint '{jointName}' has a {path} key that is not finite.");
                    }

                    if (path == "scale")
                    {
                        foreach (float value in values)
                            clip.ScalesJoints |= Math.Abs(value - 1f) > ScaleTolerance;
                        continue;
                    }
                    ModelTrack[] tracks = path == "rotation" ? clip.Rotations : clip.Translations;
                    if (tracks[joint] != null)
                        throw new ModelFormatException(
                            $"Clip '{name}' has two {path} channels for joint '{jointName}'.");
                    if (path == "rotation")
                    {
                        for (int key = 0; key < times.Length; key++)
                        {
                            float squared = 0f;
                            for (int part = 0; part < 4; part++)
                                squared += values[key * 4 + part] * values[key * 4 + part];
                            if (!(squared > 1e-12f))
                                throw new ModelFormatException(
                                    $"Clip '{name}': joint '{jointName}' has a zero rotation key.");
                        }
                    }
                    tracks[joint] = new ModelTrack
                    {
                        Times = times,
                        Values = values,
                        Width = width,
                        Step = interpolation == "STEP"
                    };
                    clip.Start = Math.Min(clip.Start, times[0]);
                    clip.End = Math.Max(clip.End, times[times.Length - 1]);
                }
                if (!(clip.End > clip.Start))
                    throw new ModelFormatException(
                        $"Clip '{name}' has no duration: it needs rotation or translation keys at two times or more.");
                skin.Clips.Add(clip);
            }
        }

        private static void ReadNumbers(JToken token, float[] target, string joint, string what)
        {
            if (token == null)
                return;
            if (token is not JArray values || values.Count != target.Length)
                throw new ModelFormatException($"Joint '{joint}' has a malformed {what}.");
            for (int index = 0; index < target.Length; index++)
            {
                target[index] = (float)values[index];
                if (float.IsNaN(target[index]) || float.IsInfinity(target[index]))
                    throw new ModelFormatException($"Joint '{joint}' has a {what} that is not finite.");
            }
        }

        private static float? ReadResponse(JToken token, string joint, string key)
        {
            if (token == null || token.Type == JTokenType.Null)
                return null;
            if (token.Type != JTokenType.Float && token.Type != JTokenType.Integer)
                throw new ModelFormatException($"Joint '{joint}': '{key}' is not a number.");
            float value = (float)token;
            if (!(value >= 0f && value <= 1f))
                throw new ModelFormatException($"Joint '{joint}': '{key}' is {value}; it must lie in [0, 1].");
            return value;
        }

        private static bool IsIdentity(JObject node)
        {
            return Matches(node["translation"], IdentityTolerance, 0f, 0f, 0f) &&
                   Matches(node["scale"], IdentityTolerance, 1f, 1f, 1f) &&
                   (Matches(node["rotation"], IdentityTolerance, 0f, 0f, 0f, 1f) ||
                    Matches(node["rotation"], IdentityTolerance, 0f, 0f, 0f, -1f)) &&
                   Matches(node["matrix"], IdentityTolerance,
                       1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f);
        }

        private static bool Matches(JToken token, float tolerance, params float[] expected)
        {
            if (token == null)
                return true;
            if (token is not JArray values || values.Count != expected.Length)
                return false;
            for (int index = 0; index < expected.Length; index++)
            {
                if (Math.Abs((float)values[index] - expected[index]) > tolerance)
                    return false;
            }
            return true;
        }
    }
}
