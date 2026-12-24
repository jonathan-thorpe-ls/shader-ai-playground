using Sonosthesia.Instrument.Layout;
using UnityEngine;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// An instrument reshaped: the settings of its arrangement before and after. The pitches and
    /// everything else are left as they are, so that undoing a pull takes back nothing but the pull.
    /// </summary>
    public sealed class ArrangementStep : IXRStep
    {
        private readonly PitchedLayout _layout;
        private readonly ArrangementKind _kind;
        private readonly string _before, _after;

        public ArrangementStep(string name, PitchedLayout layout, ArrangementKind kind, string before, string after)
        {
            Name = name;
            _layout = layout;
            _kind = kind;
            _before = before;
            _after = after;
        }

        public string Name { get; }
        public bool IsAlive => _layout != null;
        public void Undo() => Apply(_before);
        public void Redo() => Apply(_after);

        private void Apply(string block) => _layout.Change(d =>
        {
            d.arrangement = _kind;
            Write(d, block);
        });

        /// <summary>The settings of the arrangement in use, as text. They name no asset, so the text holds all of them.</summary>
        public static string Read(LayoutDefinition d) => JsonUtility.ToJson(d.BlockInUse);

        /// <summary>Gives a definition the settings of its arrangement back.</summary>
        public static void Write(LayoutDefinition d, string block) => JsonUtility.FromJsonOverwrite(block, d.BlockInUse);
    }
}
