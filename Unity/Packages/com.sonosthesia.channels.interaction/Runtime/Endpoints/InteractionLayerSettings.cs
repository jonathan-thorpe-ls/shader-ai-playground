using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// The names of the 32 interaction layers (plan D3). Only the Editor reads it, for the drawer
    /// of <see cref="InteractionLayers"/>: at run time a layer is a bit, and nothing looks a name
    /// up. The drawer uses the first asset of this type it finds in the project; without one, the
    /// layers are named "Layer 0" to "Layer 31", and layer 0 "Default".
    /// </summary>
    [CreateAssetMenu(menuName = "Sonosthesia/Channels/Interaction Layer Settings", fileName = "InteractionLayerSettings")]
    public sealed class InteractionLayerSettings : ScriptableObject
    {
        [Tooltip("One name per layer, 0 to 31. An empty name hides the layer from the drawer's menu.")]
        [SerializeField] private string[] names = DefaultNames();

        public static string DefaultName(int index) => index == 0 ? "Default" : $"Layer {index}";

        private static string[] DefaultNames()
        {
            string[] defaults = new string[InteractionLayers.Count];
            for (int i = 0; i < defaults.Length; i++)
                defaults[i] = DefaultName(i);
            return defaults;
        }

        /// <summary>The name of a layer; the default name if none is set.</summary>
        public string NameOf(int index)
        {
            if (index is < 0 or >= InteractionLayers.Count) return "";
            return names != null && index < names.Length && !string.IsNullOrEmpty(names[index]) ? names[index] : DefaultName(index);
        }

        /// <summary>Sets the name of a layer; for builders.</summary>
        public void SetName(int index, string layerName)
        {
            if (index is < 0 or >= InteractionLayers.Count) return;
            if (names == null || names.Length != InteractionLayers.Count)
            {
                string[] resized = DefaultNames();
                if (names != null)
                    for (int i = 0; i < Mathf.Min(names.Length, resized.Length); i++)
                        resized[i] = names[i];
                names = resized;
            }
            names[index] = layerName ?? "";
        }

        /// <summary>The index of a named layer, or -1.</summary>
        public int IndexOf(string layerName)
        {
            for (int i = 0; i < InteractionLayers.Count; i++)
                if (string.Equals(NameOf(i), layerName, System.StringComparison.Ordinal))
                    return i;
            return -1;
        }
    }
}
