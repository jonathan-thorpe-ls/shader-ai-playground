using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// A follower for the tests of the operation base (plan M1): it copies what matches from
    /// its inputs to its output, and follows at most <see cref="Limit"/> streams (0 for no limit).
    /// </summary>
    [AddComponentMenu("")]
    public sealed class TestRelay : FollowOperation
    {
        [SerializeField] private string[] inputs = { "a" };
        [SerializeField] private string output = "b";
        [SerializeField] private int limit;

        private int _followed;

        public int Limit => limit;

        public void Configure(string outputName, int maximum, params string[] inputNames)
        {
            inputs = inputNames;
            output = outputName;
            limit = maximum;
            _followed = 0;
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputNames, List<string> outputNames)
        {
            if (inputs != null) inputNames.AddRange(inputs);
            outputNames.Add(output);
        }

        protected override int ChooseOutput(int input, in StreamView stream)
        {
            if (limit > 0 && _followed >= limit) return -1;
            _followed++;
            return 0;
        }
    }
}
