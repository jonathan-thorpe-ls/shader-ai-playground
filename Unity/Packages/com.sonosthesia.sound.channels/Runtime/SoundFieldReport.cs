using System.Collections.Generic;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>What a player says of the fields it could not place: a mistake, or a common field that the patch of now lacks.</summary>
    internal sealed class SoundFieldReport
    {
        private readonly List<string> _mistakes = new(), _lacks = new(), _problems = new();

        public IReadOnlyList<string> Lacks => _lacks;

        public void Clear()
        {
            _mistakes.Clear();
            _lacks.Clear();
        }

        /// <summary>A common field that is missing is a fact about the patch; a field that a scene added and that names nothing is a mistake.</summary>
        public void Lack(string text, bool common) => (common ? _lacks : _mistakes).Add(text);

        public void WrongSchema(ControlChannel channel, string schema) =>
            _mistakes.Add($"The channel '{channel.Name}' is of schema '{channel.Schema.Name}': it should be '{schema}', with or without added fields.");

        public bool IsNumber(in ChannelField field)
        {
            if (field.Type == ChannelFieldType.Float) return true;
            _mistakes.Add($"'{field.Name}' is a {field.Type} field: a synthesizer takes floats.");
            return false;
        }

        public IReadOnlyList<string> Problems(string binding, SynthHostBase host, ISoundTarget target, string unfit)
        {
            _problems.Clear();
            if (binding != null) _problems.Add(binding);
            if (host == null) _problems.Add("No synth to play.");
            if (unfit != null) _problems.Add($"'{host.name}' {unfit}");
            string patch = target?.PatchProblem;
            if (patch != null) _problems.Add(patch);
            _problems.AddRange(_mistakes);
            return _problems;
        }
    }
}
