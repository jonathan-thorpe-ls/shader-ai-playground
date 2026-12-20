using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// A whole layout definition kept as an asset (plan D20): the window makes a layout from one,
    /// and saves a layout as one. A run-time tool can read the same assets.
    /// </summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Virtual Instrument/Layout Preset", fileName = "Layout Preset")]
    public sealed class LayoutPreset : ScriptableObject
    {
        [SerializeField] private string title = "";
        [TextArea(2, 6)] [SerializeField] private string description = "";
        [SerializeField] private LayoutDefinition definition = new();

        public string Title => string.IsNullOrEmpty(title) ? name : title;
        public string Description => description;

        /// <summary>A copy of the definition, for a new layout: the preset is not changed by it.</summary>
        public LayoutDefinition NewDefinition() => definition.Clone();

        public void Set(string presetTitle, string presetDescription, LayoutDefinition presetDefinition)
        {
            title = presetTitle ?? "";
            description = presetDescription ?? "";
            definition = presetDefinition?.Clone() ?? new LayoutDefinition();
            // A layout's overrides belong to its scene, not to a starting point.
            definition.overrides.Clear();
        }
    }
}
