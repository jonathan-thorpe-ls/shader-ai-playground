using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Channels
{
    /// <summary>
    /// Follows a contact channel (<c>pointer</c>, <c>collision</c> or <c>touch</c>) and writes a
    /// channel of its pitched schema (<c>Link/Specs/Channels.md</c> §2, Docs/Link/Design.md
    /// §24.9): every field copied, and <c>pitch</c> set at the begin from the
    /// <see cref="LinkPitch"/> of the target the stream's <c>source</c> names, or the default.
    /// The answer to the phase's question O2 when Control Channels' sources do not write it:
    /// an operation of Link's bridge, through the channels core's public interface, which
    /// changes nothing there.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Link Pitch Operation")]
    public sealed class LinkPitchOperation : FollowOperation
    {
        [Tooltip("The contact channel read: pointer, collision or touch.")]
        [SerializeField] private string input = "contacts";

        [Tooltip("The channel written, of the pitched schema of the input's.")]
        [SerializeField] private string output = "pitched";

        [Tooltip("The pitch of a stream whose target has no Link Pitch.")]
        [Range(0f, 127f)] [SerializeField] private float defaultPitch = 60f;

        private ChannelFieldHandle _source, _pitch;

        public string Input => input;
        public string Output => output;
        public float DefaultPitch => defaultPitch;

        /// <summary>Streams whose target had no pitch, since the operation was configured.</summary>
        public long Defaulted { get; private set; }

        /// <summary>For builders and tests.</summary>
        public void Configure(string inputChannel, string outputChannel, float fallbackPitch = 60f)
        {
            input = inputChannel;
            output = outputChannel;
            defaultPitch = Mathf.Clamp(fallbackPitch, 0f, 127f);
            MarkChanged();
        }

        protected override void DeclareChannels(List<string> inputs, List<string> outputs)
        {
            LinkPitchedSchemas.EnsureRegistered();
            inputs.Add(input);
            outputs.Add(output);
        }

        protected override void OnConfigureFollow(List<string> problems)
        {
            Defaulted = 0;
            ChannelSchema from = GetInput(0).Schema;
            ChannelSchema to = GetOutput(0).Schema;
            if (!from.TryGetHandle("source", ChannelFieldType.Id, out _source))
                problems.Add($"'{input}' has no id field 'source'");
            if (!to.TryGetHandle(LinkPitchedSchemas.Pitch, ChannelFieldType.Float, out _pitch))
                problems.Add($"'{output}' has no float field '{LinkPitchedSchemas.Pitch}'");
            else
                ExcludeFromCopy(0, _pitch);
        }

        protected override void OnFollowBegin(int slot, in StreamView input, in ChannelWriter writer, StreamId output)
        {
            CopyFields(slot, input, writer, output, ChannelFieldMode.Fixed);
            if (!_pitch.IsValid) return;
            int source = input.IsValid && _source.IsValid ? input.GetId(_source) : 0;
            if (!LinkPitch.TryFind(source, out float pitch))
            {
                pitch = defaultPitch;
                Defaulted++;
            }
            writer.Set(output, _pitch, pitch);
        }
    }
}
