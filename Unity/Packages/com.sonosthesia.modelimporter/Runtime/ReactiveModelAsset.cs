using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// An imported model, produced by the <c>.rglb</c> importer. Assign it to a host
    /// through <see cref="ImportedModelGeneratorSettings"/>.
    /// </summary>
    public sealed class ReactiveModelAsset : ScriptableObject
    {
        [SerializeField] private ReactiveModelContent content = new();

        public ReactiveModelContent Content => content;
        public ImportReport Report => content.report;
        /// <summary>False when the file was rejected at import; see <see cref="Report"/>.</summary>
        public bool IsValid => content.report.valid;

        public void SetContent(ReactiveModelContent value)
        {
            content = value ?? new ReactiveModelContent();
        }
    }
}
