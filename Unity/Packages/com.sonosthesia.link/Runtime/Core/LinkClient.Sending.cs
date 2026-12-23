using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Sonosthesia.Midi;

namespace Sonosthesia.Link
{
    // Events and commands to the hub.
    public sealed partial class LinkClient
    {
        /// <summary>Main thread: finds the output's feed again when the feeds changed since it last looked.</summary>
        internal void ResolveOutput(LinkEventsOutput output)
        {
            int version = FeedsVersion;
            if (output.FeedsVersion == version) return;
            output.FeedsVersion = version;
            TryGetOutputFeed(output.Name, out ushort id, out bool on);
            if (id != output.Feed || (on && !output.On))
            {
                // A new feed, or the same switched on again: its numbers start again (Protocol §3).
                output.Feed = id;
                output.Sequence = 0;
            }
            output.On = on;
        }

        /// <summary>Main thread: sends one message on an output's feed. False when it cannot be sent now.</summary>
        internal bool SendEvent(LinkEventsOutput output, in TimedMidiMessage message)
        {
            ResolveOutput(output);
            if (output.Feed == 0 || !output.On || !IsConnected)
            {
                output.Unsent++;
                return false;
            }
            long now = HubClock.Now;
            long time = message.Time > now ? message.Time : now;
            uint w0 = message.Message.Word0;
            int words = LinkEventRecord.WordCount(w0);
            bool sent;
            lock (_sendLock)
            {
                _writer.Header(LinkKind.Events, output.Feed, output.Sequence);
                _writer.I64(time);
                _writer.U32(0);
                _writer.U32(w0);
                if (words > 1) _writer.U32(message.Message.Word1);
                for (int i = 2; i < words; i++) _writer.U32(0);
                sent = SendWriter();
            }
            if (!sent)
            {
                output.Unsent++;
                return false;
            }
            output.Sequence++;
            output.Sent++;
            return true;
        }

        /// <summary>Main thread: sends a command to a state feed's publisher (Protocol §12).</summary>
        internal bool SendCommand(LinkStateFeed feed, LinkCommand command, Action<LinkCommandResult> done)
        {
            if (!IsConnected || feed.FeedId == 0)
            {
                done?.Invoke(new LinkCommandResult { Status = LinkCommandStatus.Lost, Text = IsConnected ? "the feed is not bound" : "not connected" });
                return false;
            }
            command.Number = ++_commandNumber;
            bool sent;
            lock (_sendLock)
            {
                LinkFrames.Encode(new LinkFrame(LinkKind.Command, command, feed.FeedId), _writer);
                sent = SendWriter();
            }
            if (!sent)
            {
                done?.Invoke(new LinkCommandResult { Number = command.Number, Status = LinkCommandStatus.Lost, Text = "could not send" });
                return false;
            }
            _pending[command.Number] = new PendingCommand { Feed = feed, Done = done, SentAt = LocalClock.Now };
            return true;
        }

        /// <summary>Commands sent that have no result yet.</summary>
        public int PendingCommands => _pending.Count;
    }
}
