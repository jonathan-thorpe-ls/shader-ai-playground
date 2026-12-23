using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    public enum SplitMode
    {
        /// <summary>Each begin to the next output, in turn.</summary>
        InTurn,
        /// <summary>Each begin to an output drawn from a seeded generator.</summary>
        Random,
        /// <summary>Each begin to the first output whose range holds a float field at the begin (a keyboard split).</summary>
        ByField,
    }

    /// <summary>
    /// Sends each stream of its input to one of several outputs, chosen at the begin (Design
    /// §9.2, plan §5.5). A stream stays on the output it was sent to until its end, whatever its
    /// fields do later; it keeps its times and has its input stream as parent. A stream that no
    /// range holds goes nowhere and is counted in <see cref="FollowOperation.NotFollowed"/>.
    /// The turn and the generator start again when the operation is enabled.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Channels/Channel Split")]
    public sealed class ChannelSplit : FollowOperation
    {
        [Tooltip("The channel read.")]
        [SerializeField] private string input = "input";

        [Tooltip("The channels written, each a row of the same hub written by this operation only.")]
        [SerializeField] private List<string> outputs = new() { "low", "high" };

        [Tooltip("In Turn, Random (seeded), or By Field: one range of a float field per output.")]
        [SerializeField] private SplitMode mode = SplitMode.InTurn;

        [Tooltip("Random: the same seed gives the same choices for the same begins.")]
        [SerializeField] private int seed = 1;

        [Tooltip("By Field: the float field of the input read at the begin.")]
        [SerializeField] private string field = "pitch";

        [Tooltip("By Field: one range per output, lowest and highest included; the first that holds the value wins.")]
        [SerializeField] private List<Vector2> ranges = new() { new Vector2(0f, 59f), new Vector2(60f, 127f) };

        [NonSerialized] private int _fieldOffset = -1;
        [NonSerialized] private int _turn;
        private ChannelRandom _random;

        public string Input => input;
        public IReadOnlyList<string> Outputs => outputs;
        public SplitMode Mode => mode;

        /// <summary>Sets a split in turn or at random; for builders and tests.</summary>
        public void Configure(string inputChannel, SplitMode splitMode, int randomSeed, params string[] outputChannels)
        {
            input = inputChannel;
            mode = splitMode;
            seed = randomSeed;
            outputs = new List<string>(outputChannels ?? Array.Empty<string>());
            MarkChanged();
        }

        /// <summary>Sets a split by field, one range per output; for builders and tests.</summary>
        public void ConfigureByField(string inputChannel, string floatField, params (string output, Vector2 range)[] split)
        {
            input = inputChannel;
            mode = SplitMode.ByField;
            field = floatField;
            outputs = new List<string>();
            ranges = new List<Vector2>();
            foreach ((string output, Vector2 range) in split ?? Array.Empty<(string, Vector2)>())
            {
                outputs.Add(output);
                ranges.Add(range);
            }
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputNames, List<string> outputNames)
        {
            inputNames.Add(input);
            outputNames.AddRange(outputs);
        }

        protected override void OnConfigureFollow(List<string> problems)
        {
            _fieldOffset = -1;
            if (mode != SplitMode.ByField) return;
            ChannelSchema source = GetInput(0).Schema;
            if (!source.TryGetHandle(field, out ChannelFieldHandle handle))
                problems.Add($"The field '{field}' is not in the input schema '{source.Name}'; nothing is sent.");
            else if (handle.Type != ChannelFieldType.Float && handle.Type != ChannelFieldType.Id)
                problems.Add($"The field '{field}' is a {handle.Type.TextName()}; a split by field needs a float field. Nothing is sent.");
            else
                _fieldOffset = handle.Offset;
            if (ranges.Count != outputs.Count)
                problems.Add($"There are {ranges.Count} ranges for {outputs.Count} outputs: one per output. The outputs without a range receive nothing.");
        }

        protected override void OnBind()
        {
            _turn = 0;
            _random = new ChannelRandom(seed);
            base.OnBind();
        }

        protected override int ChooseOutput(int inputIndex, in StreamView stream)
        {
            int count = OutputCount;
            if (count == 0) return -1;
            switch (mode)
            {
                case SplitMode.InTurn:
                    int turn = _turn;
                    _turn = (_turn + 1) % count;
                    return turn;
                case SplitMode.Random:
                    return _random.Range(count);
                default:
                    if (_fieldOffset < 0) return -1;
                    float value = stream.Values[_fieldOffset];
                    int limit = Math.Min(count, ranges.Count);
                    for (int i = 0; i < limit; i++)
                        if (value >= ranges[i].x && value <= ranges[i].y)
                            return i;
                    return -1;
            }
        }
    }
}
