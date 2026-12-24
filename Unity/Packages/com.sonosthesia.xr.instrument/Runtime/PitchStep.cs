using System;
using Sonosthesia.Instrument.Layout;
using UnityEngine;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// The pitches of an instrument changed: its tuning, scale, root, reference and range before and
    /// after. Its shape is left as it is.
    /// </summary>
    public sealed class PitchStep : IXRStep
    {
        private readonly PitchedLayout _layout;
        private readonly string _before, _after;

        private PitchStep(string name, PitchedLayout layout, string before, string after)
        {
            Name = name;
            _layout = layout;
            _before = before;
            _after = after;
        }

        public string Name { get; }
        public bool IsAlive => _layout != null;
        public void Undo() => Apply(_layout, _before);
        public void Redo() => Apply(_layout, _after);

        /// <summary>
        /// Does a change to the pitches of a layout, and gives the step that takes it back, named by what
        /// came of it; null when it changes nothing, and then nothing is made again.
        /// </summary>
        public static PitchStep Do(PitchedLayout layout, Action<PitchSetDefinition> change, Func<PitchSetDefinition, string> name)
        {
            string before = JsonUtility.ToJson(layout.Definition.pitches);
            PitchSetDefinition changed = JsonUtility.FromJson<PitchSetDefinition>(before);
            change(changed);
            string after = JsonUtility.ToJson(changed);
            if (after == before) return null;
            Apply(layout, after);
            return new PitchStep(name(changed), layout, before, after);
        }

        private static void Apply(PitchedLayout layout, string pitches) => layout.Change(d => JsonUtility.FromJsonOverwrite(pitches, d.pitches));
    }
}
