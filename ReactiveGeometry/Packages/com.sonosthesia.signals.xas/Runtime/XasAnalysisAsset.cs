using System.IO;
using UnityEngine;

namespace Sonosthesia.Signals.Xas
{
    [CreateAssetMenu(
        fileName = "Xas Analysis",
        menuName = "Sonosthesia/XAS Analysis Asset")]
    public sealed class XasAnalysisAsset : ScriptableObject
    {
        [SerializeField] private string streamingAssetsRelativePath;
        [SerializeField] private string displayName;
        [SerializeField, Tooltip("Read from the file by the editor scan.")]
        private double durationSeconds;

        [Header("Timeline preview")]
        [SerializeField, Tooltip("What XAS clips draw in the Timeline. Off builds no preview data.")]
        private XasPreviewMode previewMode = XasPreviewMode.RmsAndPeaks;
        [SerializeField, Tooltip("Peak channels drawn as markers.")]
        private XasPeakChannelMask previewPeakChannels = XasPeakChannelMask.Main;
        [SerializeField, Range(0f, 1f), Tooltip("Peaks weaker than this fraction of the channel's strongest peak are not drawn.")]
        private float previewMinimumPeakStrength;

        [SerializeField, HideInInspector] private XasAnalysisSummary summary = new();

        public string DisplayName => string.IsNullOrWhiteSpace(displayName)
            ? name
            : displayName;
        public string StreamingAssetsRelativePath => streamingAssetsRelativePath;
        public double DurationSeconds => durationSeconds;
        public XasPreviewMode PreviewMode => previewMode;
        public XasPeakChannelMask PreviewPeakChannels => previewPeakChannels;
        public float PreviewMinimumPeakStrength => previewMinimumPeakStrength;
        public XasAnalysisSummary Summary => summary;

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(streamingAssetsRelativePath)
                   && Path.GetExtension(streamingAssetsRelativePath)
                       .Equals(".xas", System.StringComparison.OrdinalIgnoreCase)
                   && !Path.IsPathRooted(streamingAssetsRelativePath)
                   && !streamingAssetsRelativePath.Contains("..");
        }

        public string ResolvePath()
        {
            if (!IsValid())
                throw new InvalidDataException($"Invalid XAS asset path on '{name}'.");
            return Path.Combine(Application.streamingAssetsPath, streamingAssetsRelativePath);
        }

        public void Configure(
            string relativePath,
            string nameOverride,
            double duration)
        {
            streamingAssetsRelativePath = relativePath;
            displayName = nameOverride;
            durationSeconds = duration;
        }

        public void SetRelativePath(string relativePath) => streamingAssetsRelativePath = relativePath;

        public void ConfigurePreview(XasPreviewMode mode, XasPeakChannelMask peakChannels, float minimumPeakStrength = 0f)
        {
            previewMode = mode;
            previewPeakChannels = peakChannels;
            previewMinimumPeakStrength = Mathf.Clamp01(minimumPeakStrength);
        }

        /// <summary>Stores an editor scan; a valid summary also sets the duration from the file.</summary>
        public void SetSummary(XasAnalysisSummary value)
        {
            summary = value ?? new XasAnalysisSummary();
            if (summary.valid)
                durationSeconds = summary.durationSeconds;
        }
    }
}
