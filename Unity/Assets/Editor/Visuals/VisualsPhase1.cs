using UnityEditor;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>The folder and the menu of Phase 1's scenes. Builders and tests name them here only.</summary>
    public static class VisualsPhase1
    {
        public const string Folder = "Assets/Scenes/Visuals/Phase1";
        public const string Menu = "Sonosthesia/Visuals/Phase 1/";

        [MenuItem(Menu + "Copy Samples")]
        public static void CopySamples()
        {
            foreach (VisualsSamples.Sample sample in VisualsSamples.All)
                VisualsSamples.Copy(sample);
            VisualsSamples.WriteLicences();
        }
    }
}
