using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Midi.Demos
{
    /// <summary>Lights a renderer through a property block: a colour and its emission. Allocates nothing.</summary>
    [NoAutoStaticsCleanup]
    public static class DemoGlow
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public static void Set(Renderer renderer, MaterialPropertyBlock block, Color dark, Color lit, float level, float emission = 1.5f)
        {
            if (renderer == null) return;
            level = Mathf.Clamp01(level);
            block.SetColor(BaseColor, Color.Lerp(dark, lit, level));
            block.SetColor(EmissionColor, lit * (level * emission));
            renderer.SetPropertyBlock(block);
        }

        /// <summary>A hue from 0 to 1, saturated and bright.</summary>
        public static Color Hue(float hue) => Color.HSVToRGB(Mathf.Repeat(hue, 1f), 0.75f, 1f);
    }
}
