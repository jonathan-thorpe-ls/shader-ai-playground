using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// Imports a <c>.xas</c> file as an <see cref="Xas2Analysis"/>: the bytes
    /// of the file, validated (structure, every chunk, every checksum), with
    /// what its clips draw. A problem with the file is an import error on the
    /// asset, not a failure at play time, and changing the file reimports it.
    /// <para>
    /// A version 1 file imports as an asset that says it is version 1 and
    /// holds none of the file: those play from StreamingAssets through an
    /// <see cref="XasAnalysisAsset"/>, as before.
    /// </para>
    /// </summary>
    [ScriptedImporter(2, "xas")]
    public sealed class Xas2Importer : ScriptedImporter
    {
        [SerializeField, Tooltip("What clips of this file draw in the Timeline window.")]
        private Xas2PreviewMode previewMode = Xas2PreviewMode.SectionsAndLoudness;

        public Xas2PreviewMode PreviewMode
        {
            get => previewMode;
            set => previewMode = value;
        }

        public override void OnImportAsset(AssetImportContext context)
        {
            var analysis = ScriptableObject.CreateInstance<Xas2Analysis>();
            analysis.name = Path.GetFileNameWithoutExtension(context.assetPath);
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(context.assetPath);
            }
            catch (IOException exception)
            {
                bytes = System.Array.Empty<byte>();
                context.LogImportError($"XAS file '{context.assetPath}' could not be read: {exception.Message}");
            }
            analysis.Load(bytes);
            analysis.PreviewMode = previewMode;
            context.AddObjectToAsset("Analysis", analysis);
            context.SetMainObject(analysis);

            // A version 1 file is not an error: it is simply not for this importer.
            if (!analysis.IsVersion1 && !analysis.IsValid)
                context.LogImportError($"XAS file '{context.assetPath}': {analysis.Error}");
        }
    }
}
