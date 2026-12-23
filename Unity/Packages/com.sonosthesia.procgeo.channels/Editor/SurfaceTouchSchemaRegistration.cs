using UnityEditor;

namespace Sonosthesia.ProcGeo.Channels.Editor
{
    /// <summary>
    /// Registers the <c>surfaceTouch</c> schema when the Editor loads the scripts, so that a hub
    /// with a <c>surfaceTouch</c> row finds it in Edit Mode.
    /// </summary>
    internal static class SurfaceTouchSchemaRegistration
    {
        [InitializeOnLoadMethod]
        private static void Register() => SurfaceTouchSchema.EnsureRegistered();
    }
}
