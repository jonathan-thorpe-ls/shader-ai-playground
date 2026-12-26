using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>The voices a host stole or that fell silent, read from the events it publishes. Allocates nothing once made.</summary>
    internal sealed class LostVoices
    {
        private const int EventBuffer = 64;

        private readonly SynthHostBase _host;
        private readonly VoiceEvent[] _events = new VoiceEvent[EventBuffer];
        private readonly int[] _lost = new int[EventBuffer];
        private int _count;
        private long _cursor = -1;

        public LostVoices(SynthHostBase host) => _host = host;

        public bool TryTake(out int voice)
        {
            voice = _count > 0 ? _lost[--_count] : -1;
            return voice >= 0;
        }

        public void Read()
        {
            if (_host == null) return;
            if (_cursor < 0)
            {
                // Start from what is written now: the history before this target is not its own.
                long written = _host.VoiceEventsWritten;
                if (written < 0) return;
                _cursor = written;
            }
            int read;
            do
            {
                read = _host.ReadVoiceEvents(ref _cursor, _events, out _, out _);
                for (int i = 0; i < read; i++)
                {
                    VoiceEventKind kind = _events[i].kind;
                    if (_events[i].voiceId >= 0 && (kind == VoiceEventKind.Stolen || kind == VoiceEventKind.Ended) && _count < _lost.Length)
                        _lost[_count++] = _events[i].voiceId;
                }
            } while (read == _events.Length);
        }
    }
}
