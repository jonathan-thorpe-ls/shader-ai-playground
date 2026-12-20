using UnityEditor;

namespace Sonosthesia.ProcGeo.Channels.Editor
{
    /// <summary>
    /// Registers the <c>surfaceTouch</c> schema when the Editor loads the scripts, so that a hub
    /// with a <c>surfaceTouch</c> row finds it in Edit Mode; a hub enabled before this ran is told
    /// to build again by <see cref="SurfaceTouchSchema.EnsureRegistered"/>.
    /// </summary>
    internal static class SurfaceTouchSchemaRegistration
    {
        [InitializeOnLoadMethod]
        private static void Register() => SurfaceTouchSchema.EnsureRegistered();
    }
}
