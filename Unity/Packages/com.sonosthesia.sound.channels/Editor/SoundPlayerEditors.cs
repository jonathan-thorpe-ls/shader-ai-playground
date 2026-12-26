using Sonosthesia.Channels;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Channels.Editor
{
    /// <summary>The Inspector of a <see cref="VoicePlayer"/>: its settings, then <see cref="SoundPlayerView"/>. The values are those of the voice begun last.</summary>
    [CustomEditor(typeof(VoicePlayer))]
    public sealed class VoicePlayerEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VoicePlayer player = (VoicePlayer)target;
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            root.Add(new SoundPlayerView(player, true, () => player.Synth, () => player.ChannelName, () => player.Channel, () => player.Problems, () => Status(player)));
            return root;
        }

        public static string Status(VoicePlayer player)
        {
            if (!player.isActiveAndEnabled) return "Disabled.";
            return !Application.isPlaying ? "The values are those of the voice begun last, while a scene plays."
                : $"{player.VoicesBegun} voices begun, {player.VoicesNotPlayed} not played, {player.VoicesCut} cut, {player.VoicesForgotten} taken by the synth.";
        }
    }

    /// <summary>The Inspector of a <see cref="SharedPlayer"/>: its settings, then <see cref="SoundPlayerView"/>. The values are the patch's and, while something pulls, what sounds.</summary>
    [CustomEditor(typeof(SharedPlayer))]
    public sealed class SharedPlayerEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            SharedPlayer player = (SharedPlayer)target;
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            root.Add(new SoundPlayerView(player, false, () => player.Host, () => player.ChannelName, () => player.Channel, () => player.Problems, () => Status(player)));
            return root;
        }

        public static string Status(SharedPlayer player)
        {
            if (!player.isActiveAndEnabled) return "Disabled.";
            int streams = 0;
            if (player.Channel != null)
                foreach (int strand in player.Channel.ActiveStrands)
                    if (player.Channel.View(strand).IsLive) streams++;
            return $"{(streams == 1 ? "1 stream pulls" : $"{streams} streams pull")}. The values are the patch's and, while something pulls, what sounds.";
        }
    }
}
