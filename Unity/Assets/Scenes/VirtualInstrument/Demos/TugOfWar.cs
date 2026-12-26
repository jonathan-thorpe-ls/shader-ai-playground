using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>A move of a word's rest value by the script: by how much, from when, for how long.</summary>
    [Serializable]
    public struct RestMove
    {
        public int word;
        public float start, seconds, by;

        public RestMove(int index, float from, float length, float amount)
        {
            word = index;
            start = from;
            seconds = length;
            by = amount;
        }

        /// <summary>What it adds to the rest at a time of the loop: there and back in half a second each.</summary>
        public float At(double time)
        {
            double inside = time - start;
            return inside <= 0 || inside >= seconds ? 0f : by * Mathf.Clamp01((float)Math.Min(inside, seconds - inside) / 0.5f);
        }
    }

    /// <summary>
    /// Scene 2 of Phase 4, <c>2 Tug Of War</c> (plan §5.9): for each word that the pads pull, its rest
    /// value, what each pad adds, their sum and what sounds, as bars; and a slider that is the
    /// synth's knob, the rest itself. The script moves the knob under a held pad; a hand may too.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Tug Of War")]
    public sealed class TugOfWar : MonoBehaviour, IDemoStatus
    {
        /// <summary>One word as it is now.</summary>
        public readonly struct Reading
        {
            public readonly float Rest, Sum, Sounding;

            public Reading(float rest, float sum, float sounding)
            {
                Rest = rest;
                Sum = sum;
                Sounding = sounding;
            }
        }

        [SerializeField] private NoteSynthGeneratorBase host;
        [SerializeField] private PadPlayer player;
        [SerializeField] private string[] words = { "brightness", "motion" };
        [SerializeField] private RestMove[] moves = Array.Empty<RestMove>();

        private readonly List<SoundReach> _reach = new();
        private int[] _parameters = Array.Empty<int>();
        private float[] _patchRest = Array.Empty<float>(), _handRest = Array.Empty<float>();
        private GUIStyle _style, _bold;

        public int WordCount => words.Length;
        public string WordAt(int i) => words[i];
        public RestMove[] Moves => moves;

        public void Configure(NoteSynthGeneratorBase synth, PadPlayer pads, string[] pulled, RestMove[] script)
        {
            host = synth;
            player = pads;
            words = pulled;
            moves = script;
        }

        public Reading Read(int word)
        {
            int parameter = word < _parameters.Length ? _parameters[word] : -1;
            return parameter < 0 ? default : new Reading(host.GetRest(parameter), host.GetContribution(parameter), host.GetSoundingValue(parameter));
        }

        /// <summary>The rest value the patch gives a word.</summary>
        public float PatchRest(int word) => _patchRest[word];

        private void Start()
        {
            ISoundTarget target = SoundTargets.For(host);
            _parameters = new int[words.Length];
            _patchRest = new float[words.Length];
            _handRest = new float[words.Length];
            for (int w = 0; w < words.Length; w++)
            {
                _reach.Clear();
                _parameters[w] = target != null && target.TryReachShared(words[w], _reach, out _) && _reach.Count > 0 ? _reach[0].Target : -1;
                _handRest[w] = float.NaN;
                if (_parameters[w] >= 0) _patchRest[w] = host.GetRest(_parameters[w]);
            }
        }

        private void Update()
        {
            for (int w = 0; w < _parameters.Length; w++)
            {
                if (_parameters[w] < 0) continue;
                float rest = _patchRest[w];
                if (player.ByHand)
                {
                    if (float.IsNaN(_handRest[w])) continue;
                    rest = _handRest[w];
                }
                else
                {
                    _handRest[w] = float.NaN;
                    foreach (RestMove move in moves)
                        if (move.word == w) rest += move.At(player.LoopTime);
                }
                rest = Mathf.Clamp(rest, -1f, 1f);
                if (rest != host.GetRest(_parameters[w])) host.SetParameterIndex(_parameters[w], rest);
            }
        }

        public string Status
        {
            get
            {
                if (player.ByHand) return "By hand: hold a pad with the mouse or its key, or move a slider. The script starts again after a while.";
                double t = player.LoopTime;
                foreach (RestMove move in moves)
                    if (move.At(t) != 0f) return $"{F((float)t)} s: the knob of {words[move.word]} moves under a held pad";
                int up = 0, down = 0;
                string word = "";
                for (int p = 0; p < player.PadCount; p++)
                    if (player.PadAt(p) is PullPad pad && pad.Pull != 0f)
                    {
                        word = pad.Word;
                        if (pad.Pull > 0f) up++;
                        else down++;
                    }
                return $"{F((float)t)} s: " + (up + down == 0 ? "nobody pulls, everything rests" : up > 0 && down > 0 ? $"two pads pull {word} apart: nothing moves" : $"one pad pulls {word} {(up > 0 ? "up" : "down")}");
            }
        }

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static void Bar(Rect r, float value, Color colour, float rest = float.NaN)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.12f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            float middle = r.x + 0.5f * r.width, end = middle + 0.5f * r.width * Mathf.Clamp(value, -1f, 1f);
            GUI.color = colour;
            GUI.DrawTexture(new Rect(Mathf.Min(middle, end), r.y, Mathf.Max(1f, Mathf.Abs(end - middle)), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (!float.IsNaN(rest)) GUI.DrawTexture(new Rect(r.x + r.width * (0.5f + 0.5f * rest) - 1f, r.y - 2f, 2f, r.height + 4f), Texture2D.whiteTexture);
        }

        private void Row(ref float y, float x, string name, float value, Color colour, float rest = float.NaN)
        {
            GUI.Label(new Rect(x, y, 130f, 18f), name, _style);
            Bar(new Rect(x + 134f, y + 4f, 220f, 10f), value, colour, rest);
            GUI.Label(new Rect(x + 362f, y, 50f, 18f), F(value), _style);
            y += 18f;
        }

        private void OnGUI()
        {
            if (_parameters.Length != words.Length) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = Color.white } };
            _bold ??= new GUIStyle(_style) { fontStyle = FontStyle.Bold, fontSize = 13 };
            const float width = 410f;
            float x = Screen.width - width - 16f, y = 10f;
            float height = words.Length * (3 * 18f + 54f) + player.PadCount * 18f + 6f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 6f, y - 6f, width + 12f, height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            for (int w = 0; w < words.Length; w++)
            {
                Reading now = Read(w);
                GUI.Label(new Rect(x, y, width, 20f), words[w], _bold);
                y += 20f;
                Row(ref y, x, "the patch's knob", now.Rest, new Color(0.8f, 0.8f, 0.8f), _patchRest[w]);
                for (int p = 0; p < player.PadCount; p++)
                    if (player.PadAt(p) is PullPad pad && pad.Word == words[w])
                        Row(ref y, x, $"pad {p + 1}", pad.Pull, pad.Amount > 0f ? new Color(1f, 0.65f, 0.25f) : new Color(0.35f, 0.65f, 1f));
                Row(ref y, x, "sum, with fades", now.Sum, new Color(0.8f, 0.5f, 1f));
                Row(ref y, x, "what sounds", now.Sounding, new Color(0.4f, 0.9f, 0.5f), now.Rest);
                GUI.Label(new Rect(x, y, 130f, 18f), "turn the knob", _style);
                float turned = GUI.HorizontalSlider(new Rect(x + 134f, y + 3f, 220f, 14f), now.Rest, -1f, 1f);
                if (GUI.changed && Mathf.Abs(turned - now.Rest) > 1e-4f)
                {
                    _handRest[w] = turned;
                    player.TouchedByHand();
                }
                GUI.changed = false;
                y += 34f;
            }
        }
    }
}
