using UnityEditor.Timeline;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// XAS version 2 clips in the Timeline window: an error when the clip has
    /// no playable analysis, a tooltip with what the file holds, and the
    /// section, bar and loudness preview in the clip background.
    /// </summary>
    [CustomTimelineEditor(typeof(Xas2Clip))]
    public sealed class Xas2ClipEditor : ClipEditor
    {
        public override ClipDrawOptions GetClipOptions(TimelineClip clip)
        {
            ClipDrawOptions options = base.GetClipOptions(clip);
            if (clip.asset is not Xas2Clip playable)
                return options;
            options.errorText = ErrorText(playable.Analysis);
            if (!string.IsNullOrEmpty(options.errorText))
                return options;
            Xas2Analysis analysis = playable.Analysis;
            options.tooltip =
                $"{analysis.name}: {Xas2CatalogueView.Duration(analysis.Duration)}, " +
                $"{analysis.ComponentCount} continuous signals, {analysis.EventStreamCount} event streams\n" +
                $"Preview: {analysis.PreviewMode} (set on the .xas file)";
            return options;
        }

        /// <summary>Why a clip of this analysis cannot play, or empty.</summary>
        public static string ErrorText(Xas2Analysis analysis)
        {
            if (analysis == null)
                return "No XAS analysis: assign a version 2 .xas file.";
            if (analysis.IsVersion1)
                return $"'{analysis.name}' is an XAS version 1 file: play it on an XAS track.";
            if (!analysis.IsValid)
                return $"'{analysis.name}' cannot be played: {analysis.Error}";
            return string.Empty;
        }

        public override void DrawBackground(TimelineClip clip, ClipBackgroundRegion region)
        {
            base.DrawBackground(clip, region);
            if (clip.asset is not Xas2Clip playable || playable.Analysis == null || !playable.Analysis.IsValid
                || playable.Analysis.PreviewMode == Xas2PreviewMode.None)
                return;
            // The region's times are clip-local with clip-in and speed applied: the mixer's source time.
            Xas2PreviewRenderer.Draw(region.position, playable.Analysis.Preview, playable.Analysis.PreviewMode,
                region.startTime, region.endTime);
        }
    }
}
