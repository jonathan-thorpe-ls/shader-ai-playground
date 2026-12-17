using UnityEditor;

namespace Sonosthesia.Midi.Channels.Editor
{
    /// <summary>
    /// Registers the <c>note</c> schema when the Editor loads the scripts (spike S1), so that a
    /// hub with a <c>note</c> row finds it in Edit Mode; a hub enabled before this ran is told to
    /// build again by <see cref="MidiNoteSchema.EnsureRegistered"/>.
    /// </summary>
    internal static class MidiNoteSchemaRegistration
    {
        [InitializeOnLoadMethod]
        private static void Register() => MidiNoteSchema.EnsureRegistered();
    }
}
