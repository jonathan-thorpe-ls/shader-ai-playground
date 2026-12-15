using System;
using System.IO;
using Sonosthesia.ModelImporter.Format;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// Imports <c>.rglb</c> files: standard GLB files written by the
    /// <c>sonosthesia_rgeo</c> Blender package. The extension is private so this
    /// importer does not compete with a general glTF importer for <c>.glb</c>.
    /// A rejected file still produces an asset, whose report says what is wrong.
    /// </summary>
    [ScriptedImporter(Version, Extension)]
    public sealed class ReactiveModelImporter : ScriptedImporter
    {
        public const int Version = 5;
        public const string Extension = "rglb";

        [SerializeField] private ModelBakeOptions options = new();

        public ModelBakeOptions Options => options;

        public override void OnImportAsset(AssetImportContext context)
        {
            string name = Path.GetFileNameWithoutExtension(context.assetPath);
            ReactiveModelContent content;
            try
            {
                ModelDocument document = ModelReader.Read(File.ReadAllBytes(context.assetPath));
                content = ModelBaker.Bake(document, options ?? new ModelBakeOptions());
            }
            catch (ModelFormatException exception)
            {
                content = ModelBaker.Failed(name, exception.Message);
                context.LogImportError($"{context.assetPath}: {exception.Message}");
            }
            catch (Exception exception) when (exception is IOException or ArgumentException)
            {
                content = ModelBaker.Failed(name, exception.Message);
                context.LogImportError($"{context.assetPath}: {exception.Message}");
            }

            ReactiveModelAsset asset = ScriptableObject.CreateInstance<ReactiveModelAsset>();
            asset.name = name;
            asset.SetContent(content);
            context.AddObjectToAsset("model", asset);
            context.SetMainObject(asset);
            foreach (string warning in content.report.warnings)
                context.LogImportWarning($"{context.assetPath}: {warning}");
        }
    }
}
