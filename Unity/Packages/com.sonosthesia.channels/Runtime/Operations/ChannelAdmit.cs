using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// Passes on the streams of its input that it admits at their begin, and no other (Design
    /// §9.2, plan §5.5). The rules that are on apply in this order: a float field within a range
    /// at the begin; every n-th of the begins that passed; a probability, drawn from a seeded
    /// generator that starts again when the operation is enabled. An admitted stream keeps its
    /// times and has its input stream as parent, and stays until its end whatever its fields do;
    /// a begin that is not admitted is counted in <see cref="NotAdmitted"/>.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Channel Admit")]
    public sealed class ChannelAdmit : FollowOperation
    {
        [Tooltip("The channel read.")]
        [SerializeField] private string input = "input";

        [Tooltip("The channel written: a row of the same hub, written by this operation only.")]
        [SerializeField] private string output = "output";

        [Tooltip("Admit only the streams whose field is within the range at their begin.")]
        [SerializeField] private bool useRange;

        [Tooltip("The float field of the input read at the begin.")]
        [SerializeField] private string field = "velocity";

        [Tooltip("The lowest and highest values admitted (both included).")]
        [SerializeField] private Vector2 range = new(0f, 1f);

        [Tooltip("Admit every n-th begin (of those the range admitted); 1 for all.")]
        [Min(1)] [SerializeField] private int every = 1;

        [Tooltip("Admit with a probability, drawn from a seeded generator.")]
        [SerializeField] private bool useProbability;

        [Range(0f, 1f)] [SerializeField] private float probability = 0.5f;

        [Tooltip("The same seed gives the same choices for the same begins.")]
        [SerializeField] private int seed = 1;

        [System.NonSerialized] private int _fieldOffset = -1;
        [System.NonSerialized] private long _counted;
        private ChannelRandom _random;

        public string Input => input;
        public string Output => output;

        /// <summary>Begins not admitted since the operation was enabled.</summary>
        public long NotAdmitted => NotFollowed;

        /// <summary>Sets the rules; for builders and tests. A null range, an every of 1 or a null probability turns a rule off.</summary>
        public void Configure(string inputChannel, string outputChannel, string rangeField = null, Vector2? admitted = null,
            int everyNth = 1, float? chance = null, int randomSeed = 1)
        {
            input = inputChannel;
            output = outputChannel;
            useRange = admitted.HasValue;
            if (rangeField != null) field = rangeField;
            if (admitted.HasValue) range = admitted.Value;
            every = Mathf.Max(1, everyNth);
            useProbability = chance.HasValue;
            if (chance.HasValue) probability = Mathf.Clamp01(chance.Value);
            seed = randomSeed;
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            inputs.Add(input);
            outputs.Add(output);
        }

        protected override void OnConfigureFollow(List<string> problems)
        {
            _fieldOffset = -1;
            if (!useRange) return;
            ChannelSchema source = GetInput(0).Schema;
            if (!source.TryGetHandle(field, out ChannelFieldHandle handle))
                problems.Add($"The field '{field}' is not in the input schema '{source.Name}'; the range admits nothing.");
            else if (handle.Type != ChannelFieldType.Float && handle.Type != ChannelFieldType.Id)
                problems.Add($"The field '{field}' is a {handle.Type.TextName()}; a range needs a float field. It admits nothing.");
            else
                _fieldOffset = handle.Offset;
        }

        protected override void OnBind()
        {
            _counted = 0;
            _random = new ChannelRandom(seed);
            base.OnBind();
        }

        protected override int ChooseOutput(int inputIndex, in StreamView stream)
        {
            if (useRange)
            {
                if (_fieldOffset < 0) return -1;
                float value = stream.Values[_fieldOffset];
                if (value < range.x || value > range.y) return -1;
            }
            if (every > 1 && ++_counted % every != 0) return -1;
            if (useProbability && !(_random.NextDouble() < probability)) return -1;
            return 0;
        }
    }
}
