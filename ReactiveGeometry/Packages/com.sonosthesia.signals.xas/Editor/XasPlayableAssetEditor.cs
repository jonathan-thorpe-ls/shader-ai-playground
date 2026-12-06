using UnityEditor.Timeline;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// XAS clips in the Timeline: a tooltip with the analysis summary, an
    /// error when the file is missing, and an RMS/band/peak preview in the
    /// clip background as configured on the analysis asset.
    /// </summary>
    [CustomTimelineEditor(typeof(XasPlayableAsset))]
    public sealed class XasPlayableAssetEditor : ClipEditor
    {
        public override ClipDrawOptions GetClipOptions(TimelineClip clip)
        {
            ClipDrawOptions options = base.GetClipOptions(clip);
            if (clip.asset is not XasPlayableAsset playable)
                return options;
            XasAnalysisAsset analysis = playable.Source;
            if (analysis == null)
            {
                options.errorText = "No XAS analysis asset.";
                return options;
            }
            if (!analysis.IsValid())
            {
                options.errorText = $"'{analysis.name}' has an invalid StreamingAssets path.";
                return options;
            }
            if (!System.IO.File.Exists(analysis.ResolvePath()))
            {
                options.errorText = $"Missing XAS file: {analysis.StreamingAssetsRelativePath}";
                return options;
            }
            XasAnalysisSummary summary = analysis.Summary;
            options.tooltip = summary != null && summary.valid
                ? $"{analysis.DisplayName}: {summary.durationSeconds:0.###} s, {summary.Peaks(0).count} main peaks " +
                  $"({summary.TotalPeakCount} in all)\nPreview: {analysis.PreviewMode} (set on the analysis asset)"
                : $"{analysis.DisplayName}: not scanned yet (select the analysis asset)";
            return options;
        }

        public override void DrawBackground(TimelineClip clip, ClipBackgroundRegion region)
        {
            base.DrawBackground(clip, region);
            if (clip.asset is not XasPlayableAsset playable || playable.Source == null
                || playable.Source.PreviewMode == XasPreviewMode.Off)
                return;
            XasPreviewData data = XasPreviewCache.Get(playable.Source, out _);
            if (data == null)
                return;
            // Same mapping as the mixer: source time = trim + local time × speed.
            double start = playable.SourceTrimSeconds + region.startTime * playable.PlaybackSpeed;
            double end = playable.SourceTrimSeconds + region.endTime * playable.PlaybackSpeed;
            XasPreviewRenderer.Draw(region.position, playable.Source, data, start, end, playable.IncludeEvents);
        }
    }
}
