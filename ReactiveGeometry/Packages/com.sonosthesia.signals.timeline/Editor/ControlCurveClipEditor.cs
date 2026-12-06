using System.Text;
using UnityEditor.Timeline;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Editor
{
    /// <summary>Clip tooltip: each channel with its Curves view slot label, or the clip's problem.</summary>
    [CustomTimelineEditor(typeof(ControlCurveClip))]
    public sealed class ControlCurveClipEditor : ClipEditor
    {
        public override ClipDrawOptions GetClipOptions(TimelineClip clip)
        {
            ClipDrawOptions options = base.GetClipOptions(clip);
            if (clip.asset is not ControlCurveClip asset)
                return options;
            string problem = asset.Validate();
            if (problem != null)
            {
                options.errorText = problem;
                options.tooltip = problem;
                return options;
            }
            var text = new StringBuilder();
            foreach (ControlCurveChannel channel in asset.Channels)
            {
                if (text.Length > 0)
                    text.Append('\n');
                text.Append(channel.Name).Append(" → ").Append(ControlCurveClipUtility.SlotRangeLabel(channel));
                if (!channel.Enabled)
                    text.Append(" (disabled)");
            }
            options.tooltip = text.Length > 0 ? text.ToString() : "No channels: add them in the Inspector.";
            return options;
        }
    }
}
