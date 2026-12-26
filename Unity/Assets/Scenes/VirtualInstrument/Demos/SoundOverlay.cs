using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// The overlay of the Phase 4 scenes: the title and the lines of the scene's script; each stream of
    /// the voice channel as a column with what it asks of its own voice; the sums a shared player
    /// pulls on its host with; and what the players say they lack. A demo's tool, it allocates.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Sound Overlay")]
    public sealed class SoundOverlay : MonoBehaviour
    {
        private const int Columns = 4;

        [SerializeField] private string title = "";
        [SerializeField] private MonoBehaviour status;
        [SerializeField] private string voiceChannel = "voices";
        [SerializeField] private VoicePlayer[] voices = Array.Empty<VoicePlayer>();
        [SerializeField] private SharedPlayer[] shared = Array.Empty<SharedPlayer>();

        private readonly ChannelBinding _binding = new();
        private readonly List<SoundReach> _reach = new();
        private readonly List<int> _strands = new();
        private GUIStyle _style, _bold, _heading;
        private float _height = 300f;

        public void Configure(string heading, MonoBehaviour source, string channel, VoicePlayer[] voicePlayers, params SharedPlayer[] sharedPlayers)
        {
            title = heading;
            status = source;
            voiceChannel = channel;
            voices = voicePlayers;
            shared = sharedPlayers;
        }

        private void Update() => _binding.Refresh(this, voiceChannel);

        private void OnDisable() => _binding.Clear();

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static void Bar(Rect r, float value, Color colour)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.12f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            float middle = r.x + 0.5f * r.width, end = middle + 0.5f * r.width * Mathf.Clamp(value, -1f, 1f);
            GUI.color = colour;
            GUI.DrawTexture(new Rect(Mathf.Min(middle, end), r.y, Mathf.Max(1f, Mathf.Abs(end - middle)), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void OnGUI()
        {
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = Color.white } };
            _bold ??= new GUIStyle(_style) { fontStyle = FontStyle.Bold };
            _heading ??= new GUIStyle(_bold) { fontSize = 14 };
            const float x = 10f, width = 400f, line = 16f, name = 84f, column = (width - name) / Columns;
            float y = 10f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 6f, y - 6f, width + 12f, _height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            Text(ref y, x, width, title, _heading);
            if (status is IDemoStatus source) Text(ref y, x, width, source.Status, _style);
            ControlChannel channel = _binding.Channel;
            if (channel != null && voices.Length > 0)
            {
                Text(ref y, x, width, $"Voices ({voiceChannel}): what each asks of its own sound", _bold);
                _strands.Clear();
                for (int s = 0; s < channel.Capacity && _strands.Count < Columns; s++)
                    if (channel.View(s).Phase != StrandPhase.Free) _strands.Add(s);
                for (int f = 0; f < channel.Schema.FieldCount; f++)
                {
                    ChannelField field = channel.Schema[f];
                    GUI.Label(new Rect(x, y, name, line + 4f), field.Name, _style);
                    for (int c = 0; c < _strands.Count; c++)
                    {
                        float value = channel.Values(_strands[c])[field.Handle.Offset], left = x + name + c * column;
                        if (field.Name == SoundVoiceSchema.Fields.Pitch || field.Name == SoundVoiceSchema.Fields.Velocity) GUI.Label(new Rect(left, y, column, line + 4f), F(value), _style);
                        else Bar(new Rect(left, y + 5f, column - 8f, 8f), value, new Color(0.4f, 0.8f, 1f));
                    }
                    y += line;
                }
                y += 6f;
            }
            foreach (SharedPlayer player in shared)
            {
                if (player == null || player.Host == null) continue;
                ISoundTarget target = SoundTargets.For(player.Host);
                Text(ref y, x, width, $"Shared ({player.ChannelName}) on {player.Host.name}: rest, pull, what sounds", _bold);
                foreach (ChannelField field in SoundSharedSchema.Schema.Fields)
                {
                    _reach.Clear();
                    if (target == null || !target.TryReachShared(field.Name, _reach, out _) || _reach.Count == 0) continue;
                    int parameter = _reach[0].Target;
                    float pull = player.Host.GetContribution(parameter);
                    GUI.Label(new Rect(x, y, name, line + 4f), field.Name, _style);
                    GUI.Label(new Rect(x + name, y, 44f, line + 4f), F(player.Host.GetRest(parameter)), _style);
                    Bar(new Rect(x + name + 48f, y + 5f, 180f, 8f), pull, new Color(0.8f, 0.5f, 1f));
                    GUI.Label(new Rect(x + name + 236f, y, 60f, line + 4f), F(player.Host.GetSoundingValue(parameter)), _style);
                    y += line;
                }
                y += 6f;
            }
            foreach (VoicePlayer player in voices)
                if (player != null && player.isActiveAndEnabled) Said(ref y, x, width, player.Problems, player.Lacks);
            foreach (SharedPlayer player in shared)
                if (player != null && player.isActiveAndEnabled) Said(ref y, x, width, player.Problems, player.Lacks);
            _height = y + 2f;
        }

        private void Said(ref float y, float x, float width, IReadOnlyList<string> problems, IReadOnlyList<string> lacks)
        {
            GUI.color = new Color(1f, 0.6f, 0.5f);
            foreach (string problem in problems) Text(ref y, x, width, problem, _style);
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            foreach (string lack in lacks) Text(ref y, x, width, lack, _style);
            GUI.color = Color.white;
        }

        private static void Text(ref float y, float x, float width, string text, GUIStyle style)
        {
            if (string.IsNullOrEmpty(text)) return;
            float height = style.CalcHeight(new GUIContent(text), width);
            GUI.Label(new Rect(x, y, width, height), text, style);
            y += height + 2f;
        }
    }
}
