using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>
    /// Copies the chosen samples of Visual Effect Graph and Shader Graph out of the installed packages
    /// (Design §7): only the files listed, each with a GUID of its own and every reference between them
    /// rewritten, so that Unity's sample can be imported beside them. The GUIDs are made from the
    /// effect's name and Unity's GUID, so copying again changes no reference to a copy.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class VisualsSamples
    {
        public const string Root = VisualsPhase1.Folder + "/Samples";

        private const string Vfx = "com.unity.visualeffectgraph/Samples~/VFXLearningTemplates/";
        private const string Features = "com.unity.shadergraph/Samples~/FeatureExamples/";
        private const string ShaderCommon = "com.unity.shadergraph/Samples~/Common/";
        private const string Core = "com.unity.render-pipelines.core/Samples~/Common/";
        private const string UnityLicence = "Unity Companion License";

        public sealed class Sample
        {
            /// <summary>The folder under <see cref="Root"/>.</summary>
            public string Name;
            /// <summary>Unity's name for the example.</summary>
            public string Title;
            /// <summary>The effect or the shader graph, first; then what it needs. Paths inside the packages.</summary>
            public (string path, string licence)[] Files;

            public string Folder => $"{Root}/{Name}";

            public string MainPath => $"{Root}/{Name}/{Path.GetFileName(Files[0].path)}";
        }

        public static readonly Sample PeriodicRibbons = Make("PeriodicRibbons", "Multi-Strip Periodic Burst",
            Vfx + "VFX/MultiStripsPeriodicBurst.vfx", Vfx + "Textures/TX_Trail_A.png");

        public static readonly Sample Swarm = Make("Swarm", "Orient Advanced",
            Vfx + "VFX/OrientAdvanced.vfx");

        public static readonly Sample FlowingRibbons = Make("FlowingRibbons", "Multi-Strip Spawn Rate",
            Vfx + "VFX/MultiStripsSpawnRate.vfx", Vfx + "Textures/TX_Trail_A.png");

        public static readonly Sample DissolvingLion = Make("DissolvingLion", "Sample Mesh",
            Vfx + "VFX/SampleMesh.vfx", Core + "Models/Lion.fbx");

        public static readonly Sample Mushrooms = Make("Mushrooms", "Strip GPU Event",
            Vfx + "VFX/StripGPUEvent.vfx", Vfx + "Meshes/MushRoom_Head.fbx", Vfx + "Shaders/SG_MushRoomHead.shadergraph",
            Vfx + "Textures/TX_WaterNoise_N.png", Core + "Textures/Samples_FractalNoises.png");

        public static readonly Sample Roses = Make("Roses", "Pivot Advanced",
            Vfx + "VFX/PivotAdvanced.vfx", Vfx + "Meshes/ST_Petal.fbx", Vfx + "Meshes/ST_Vase.fbx", Vfx + "Shaders/SG_PetalBend.shadergraph",
            Vfx + "Shaders/SG_Stems.shadergraph", Vfx + "Shaders/SG_Vase.shadergraph");

        public static readonly Sample Darts = Make("Darts", "Trigger Event on Collide",
            Vfx + "VFX/TriggerEventCollide.vfx", Vfx + "Meshes/ST_DartBoard.fbx", Vfx + "Shaders/SG_Dart.shadergraph",
            Vfx + "Textures/TX_Flipbook_Numbers.png", Vfx + "VFX/Subgraphs/Dart_RectangularPos_to_texIndex.vfxoperator",
            Vfx + "Shaders/SG_DartBoard.shadergraph", Vfx + "Textures/TX_DartBoard_D.png");

        public static readonly Sample Hologram = Make("Hologram", "TexIndex Advanced",
            Vfx + "VFX/TexIndexAdvanced.vfx", Vfx + "Meshes/ST_Unity_Cube.fbx", Vfx + "Shaders/SG_Unity_Sketch.shadergraph",
            Vfx + "Textures/TX_Brush.png", Vfx + "Textures/TX_Flipbook_Cross.png", Vfx + "Textures/TX_Flipbook_Unity_A.png",
            Vfx + "Textures/TX_Flipbook_Unity_B.png", Vfx + "Textures/TX_Lighting.tga", Vfx + "Textures/TX_Rough_Crayon.png",
            Vfx + "Textures/TX_UnityLogo_Pack.png", Vfx + "VFX/Subgraphs/AngularVelocityDrag.vfxblock");

        public static readonly Sample HexTiles = Make("HexTiles", "Hex Grid",
            Features + "Procedural Noise and Shapes/HexGrid.shadergraph",
            ShaderCommon + "Subgraphs/HexGrid.shadersubgraph", ShaderCommon + "Subgraphs/Hash21.shadersubgraph");

        public static readonly Sample Ocean = Make("Ocean", "Gerstner Wave",
            Features + "VertexAnimation/GerstnerWave/GerstnerWave.shadergraph", ShaderCommon + "Subgraphs/GerstnerWave.shadersubgraph",
            ShaderCommon + "Meshes/waterPlane2x2.fbx");

        public static readonly Sample Flag = Make("Flag", "Animated Flag",
            Features + "VertexAnimation/AnimatedFlag/AnimatedFlag.shadergraph", ShaderCommon + "Meshes/flag.fbx");

        public static readonly Sample Grass = Make("Grass", "Bend Deformer",
            Features + "VertexAnimation/BendDeformer/BendDeformer.shadergraph", Features + "VertexAnimation/BendDeformer/BendDeformer.mat",
            ShaderCommon + "Subgraphs/BendDeformer.shadersubgraph", ShaderCommon + "Subgraphs/BillboardCylindrical.shadersubgraph",
            ShaderCommon + "Meshes/grass_bladeNoLOD10.fbx");

        private const string Sdf = Features + "Procedural Noise and Shapes/SDF Shapes/";

        public static readonly Sample Shapes = Make("Shapes", "SDF Shapes",
            Sdf + "SDFShapes.shadergraph", Sdf + "SDFShapes.mat", Sdf + "Ellipse.shadersubgraph", Sdf + "Polygon.shadersubgraph",
            Sdf + "Rectangle.shadersubgraph", Sdf + "Rounded Polygon.shadersubgraph", Sdf + "Rounded Rectangle.shadersubgraph");

        public static readonly Sample Flow = Make("Flow", "Flow Mapping",
            Features + "UV Projection/FlowMapping/FlowMapping.shadergraph", Features + "UV Projection/FlowMapping/FlowMapping.mat",
            ShaderCommon + "Textures/FlipbookTest.png", ShaderCommon + "Textures/flowmap.png");

        public static readonly Sample Windows = Make("Windows", "Interior Cube Mapping",
            Features + "UV Projection/InteriorCubemapping/InteriorCubemapping.shadergraph", ShaderCommon + "Subgraphs/UVInteriorCubemap.shadersubgraph",
            ShaderCommon + "Subgraphs/BranchOnRP.shadersubgraph", ShaderCommon + "Textures/interior_cube_sample.png",
            ShaderCommon + "Textures/windows_d.png");

        /// <summary>In the order of the scenes.</summary>
        public static readonly Sample[] All =
        {
            PeriodicRibbons, FlowingRibbons, Swarm, DissolvingLion, Mushrooms, Roses, Darts, Hologram,
            HexTiles, Ocean, Flag, Grass, Shapes, Flow, Windows
        };

        private static readonly string[] TextExtensions =
            { ".vfx", ".vfxoperator", ".vfxblock", ".shadergraph", ".shadersubgraph", ".mat", ".prefab", ".asset", ".hlsl" };

        private static Sample Make(string name, string title, params string[] files) => new()
        {
            Name = name, Title = title, Files = files.Select(f => (f, f.EndsWith("Lion.fbx") || f.Contains("_DartBoard.fbx") || f.Contains("TX_DartBoard") ? "CC0 1.0" : UnityLicence)).ToArray()
        };

        /// <summary>Copies one sample over what is there, unopened, and imports it.</summary>
        public static void Copy(Sample sample) => CopyTo(sample, $"{Root}/{sample.Name}", sample.Name);

        /// <summary>
        /// Copies a sample to any folder. <paramref name="identity"/> goes into the GUIDs: a test that wants
        /// Unity's effect beside the opened copy gives another one.
        /// </summary>
        /// <returns>The path of the effect or shader graph.</returns>
        public static string CopyTo(Sample sample, string folder, string identity)
        {
            Directory.CreateDirectory(folder);
            // An effect that was opened stays in memory, and the same bytes would not import again: start from no asset.
            // Its GUID is the same afterwards, so nothing that refers to it is lost.
            foreach ((string path, _) in sample.Files)
                AssetDatabase.DeleteAsset($"{folder}/{Path.GetFileName(path)}");
            var guids = new Dictionary<string, string>();
            foreach ((string path, _) in sample.Files)
            {
                string old = GuidOf(File.ReadAllText(Source(path) + ".meta"));
                guids[old] = NewGuid(identity, old);
            }
            foreach ((string path, _) in sample.Files)
            {
                string target = $"{folder}/{Path.GetFileName(path)}";
                if (TextExtensions.Contains(Path.GetExtension(path)))
                    File.WriteAllText(target, Rewrite(File.ReadAllText(Source(path)), guids));
                else
                    File.Copy(Source(path), target, true);
                File.WriteAllText(target + ".meta", Rewrite(WithoutTemplate(File.ReadAllText(Source(path) + ".meta")), guids));
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return $"{folder}/{Path.GetFileName(sample.Files[0].path)}";
        }

        /// <summary>Writes <c>LICENCES.md</c>: where each committed file comes from, and under what terms.</summary>
        public static void WriteLicences()
        {
            var text = new StringBuilder();
            text.Append("# Sources and licences\n\n" +
                "Copied from the samples of Unity's packages by `VisualsSamples` (*Sonosthesia > Visuals > Phase 1 > Copy\n" +
                "Samples*), with new GUIDs, then opened to controls, events and points by the builder of each scene. Do not\n" +
                "edit this file: it is written by the same menu.\n\n" +
                "The Unity Companion License covers use in projects that depend on Unity:\n" +
                "<https://unity.com/legal/licenses/unity-companion-license>.\n");
            foreach (Sample sample in All)
            {
                text.Append($"\n## {sample.Name}: Unity's *{sample.Title}*\n\n| File | Source | Licence |\n| --- | --- | --- |\n");
                foreach ((string path, string licence) in sample.Files)
                {
                    int split = path.IndexOf('/');
                    string package = path.Substring(0, split);
                    text.Append($"| `{Path.GetFileName(path)}` | `{package}` {VersionOf(package)}, `{path.Substring(split + 1)}` | {licence} |\n");
                }
            }
            Directory.CreateDirectory(Root);
            File.WriteAllText($"{Root}/LICENCES.md", text.ToString());
            AssetDatabase.ImportAsset($"{Root}/LICENCES.md");
        }

        /// <summary>The references of a copied file to GUIDs of Unity's samples that were not copied with it.</summary>
        public static IEnumerable<string> References(string assetPath) =>
            Regex.Matches(File.ReadAllText(assetPath), "\\b[0-9a-f]{32}\\b").Select(m => m.Value).Distinct();

        /// <summary>The GUIDs a sample has in Unity's package.</summary>
        public static IEnumerable<string> UnityGuids(Sample sample) =>
            sample.Files.Select(f => GuidOf(File.ReadAllText(Source(f.path) + ".meta")));

        // A sample's files are read from the package's own folder, wherever the package is installed.
        private static string Source(string path)
        {
            int split = path.IndexOf('/');
            string package = path.Substring(0, split);
            UnityEditor.PackageManager.PackageInfo info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath($"Packages/{package}")
                ?? throw new InvalidOperationException($"{package} is not installed.");
            return Path.Combine(info.resolvedPath, path.Substring(split + 1));
        }

        private static string VersionOf(string package) =>
            UnityEditor.PackageManager.PackageInfo.FindForAssetPath($"Packages/{package}").version;

        private static string Rewrite(string text, Dictionary<string, string> guids)
        {
            foreach ((string from, string to) in guids)
                text = text.Replace(from, to);
            return text;
        }

        // The entry in Visual Effect Graph's template window, with its thumbnail: a copy is no template.
        private static string WithoutTemplate(string meta) =>
            Regex.Replace(meta, "^  template:\\n(    .*\\n)+", "", RegexOptions.Multiline);

        private static string GuidOf(string meta) => Regex.Match(meta, "^guid: (\\w{32})", RegexOptions.Multiline).Groups[1].Value;

        private static string NewGuid(string identity, string old)
        {
            using MD5 md5 = MD5.Create();
            byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes($"com.sonosthesia.visuals/{identity}/{old}"));
            return string.Concat(hash.Select(b => b.ToString("x2")));
        }
    }
}
