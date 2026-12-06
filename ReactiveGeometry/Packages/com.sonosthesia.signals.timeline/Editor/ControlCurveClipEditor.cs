using System.Text;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Editor
{
    /// <summary>Authoring helpers for <see cref="ControlCurveClip"/> curves.</summary>
    public static class ControlCurveClipUtility
    {
        public static EditorCurveBinding Binding(int slot) =>
            EditorCurveBinding.FloatCurve(string.Empty, typeof(ControlCurveClip), ControlCurveClip.SlotProperty(slot));

        /// <summary>Sets the curve of one component of a channel. Quaternion channels take Euler degrees, components 0..2.</summary>
        public static void SetCurve(TimelineClip clip, string channelName, int component, AnimationCurve curve)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName)
                ?? throw new System.ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            if ((uint)component >= (uint)channel.Width)
                throw new System.ArgumentOutOfRangeException(nameof(component));
            if (clip.curves == null)
                clip.CreateCurves("Control Curves");
            AnimationUtility.SetEditorCurve(clip.curves, Binding(channel.Slot + component), curve);
        }

        public static AnimationCurve GetCurve(TimelineClip clip, string channelName, int component)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName);
            if (channel == null || clip.curves == null || (uint)component >= (uint)channel.Width)
                return null;
            return AnimationUtility.GetEditorCurve(clip.curves, Binding(channel.Slot + component));
        }

        /// <summary>Removes a channel and its curves.</summary>
        public static void RemoveChannel(TimelineClip clip, string channelName)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName);
            if (channel == null)
                return;
            if (clip.curves != null)
                for (int component = 0; component < channel.Width; component++)
                    AnimationUtility.SetEditorCurve(clip.curves, Binding(channel.Slot + component), null);
            asset.RemoveChannel(channelName);
        }
    }

    /// <summary>Shows the clip's channel names as its subtitle.</summary>
    [CustomTimelineEditor(typeof(ControlCurveClip))]
    public sealed class ControlCurveClipEditor : ClipEditor
    {
        public override ClipDrawOptions GetClipOptions(TimelineClip clip)
        {
            ClipDrawOptions options = base.GetClipOptions(clip);
            if (clip.asset is ControlCurveClip asset)
            {
                var text = new StringBuilder();
                foreach (ControlCurveChannel channel in asset.Channels)
                {
                    if (text.Length > 0) text.Append(", ");
                    text.Append(channel.Name);
                }
                string problem = asset.Validate();
                options.tooltip = problem ?? text.ToString();
                if (problem != null)
                    options.errorText = problem;
            }
            return options;
        }
    }
}
