using System;
using System.Collections.Generic;
using Sonosthesia.Xas;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>One request of a graph, matched against the file a clip plays.</summary>
    public readonly struct Xas2ClipReportRow
    {
        /// <summary>The graph input name: the request.</summary>
        public readonly string Request;
        public readonly bool Resolved;
        /// <summary>Why the file cannot answer, a warning, or empty.</summary>
        public readonly string Detail;

        public Xas2ClipReportRow(string request, bool resolved, string detail)
        {
            Request = request;
            Resolved = resolved;
            Detail = detail ?? string.Empty;
        }
    }

    /// <summary>
    /// What the clip Inspector shows: each request the bound target's graph
    /// makes of the clip's track, and whether the clip's file can answer it.
    /// The same matching the track mixer does when the clip first plays.
    /// </summary>
    public static class Xas2ClipReport
    {
        /// <summary>
        /// Matches a graph's requests in a namespace against a file.
        /// <paramref name="range"/> is the part of the file the clip plays;
        /// null for all of it.
        /// </summary>
        public static List<Xas2ClipReportRow> Build(
            Xas2Analysis analysis, CompiledControlGraph graph, string signalNamespace, Xas2ClipRange? range = null)
        {
            var rows = new List<Xas2ClipReportRow>();
            if (graph == null)
                return rows;
            var set = new Xas2RequestSet { Namespace = string.IsNullOrEmpty(signalNamespace) ? Xas2Request.DefaultNamespace : signalNamespace };
            Xas2File file = analysis != null && analysis.IsValid ? analysis.File : null;
            string unavailable = analysis == null ? "the clip has no analysis."
                : file == null ? Xas2ClipEditor.ErrorText(analysis)
                : null;
            for (int index = 0; index < graph.InputCount; index++)
            {
                ControlGraphInput input = graph.GetInput(index);
                if (!ControlRequestName.IsIn(input.Name, set.Namespace))
                    continue;
                int before = set.Count;
                if (!set.TryAdd(input, out string problem))
                {
                    // Claimed by the namespace but not a request the track understands.
                    rows.Add(new Xas2ClipReportRow(input.Name, false, problem ?? "not a request this track understands."));
                    continue;
                }
                if (set.Count == before)
                    continue;
                if (file == null)
                {
                    rows.Add(new Xas2ClipReportRow(input.Name, false, unavailable));
                    continue;
                }
                Xas2Sampler sampler = Xas2Sampler.Create(set.Request(before), input.ValueType, file,
                    range ?? Xas2ClipRange.Whole(file), out string reason);
                rows.Add(sampler != null
                    ? new Xas2ClipReportRow(input.Name, true, sampler.Warning)
                    : new Xas2ClipReportRow(input.Name, false, reason));
            }
            return rows;
        }

        /// <summary>The part of a file a Timeline clip plays, as the mixer computes it.</summary>
        public static Xas2ClipRange RangeOf(TimelineClip clip, Xas2File file)
        {
            double speed = clip.timeScale > 0 ? clip.timeScale : 1;
            double start = Math.Max(clip.clipIn, 0);
            double end = Math.Min(start + clip.duration * speed, file.Duration);
            return new Xas2ClipRange(start, Math.Max(end, start), speed);
        }

        /// <summary>
        /// Finds the Timeline clip that holds a clip asset, its track and the
        /// target the director binds to that track. False when the asset is
        /// not on an XAS 2 track of the Timeline.
        /// </summary>
        public static bool TryFindContext(
            Xas2Clip asset, TimelineAsset timeline, PlayableDirector director,
            out TimelineClip clip, out Xas2Track track, out ControlSignalTarget target)
        {
            clip = null;
            track = null;
            target = null;
            if (asset == null || timeline == null)
                return false;
            foreach (TrackAsset candidate in timeline.GetOutputTracks())
            {
                if (candidate is not Xas2Track xasTrack)
                    continue;
                foreach (TimelineClip timelineClip in xasTrack.GetClips())
                {
                    if (timelineClip.asset != asset)
                        continue;
                    clip = timelineClip;
                    track = xasTrack;
                    target = director != null ? director.GetGenericBinding(xasTrack) as ControlSignalTarget : null;
                    return true;
                }
            }
            return false;
        }

        /// <summary>The report for a clip asset in a Timeline played by a director, with a line saying what was matched.</summary>
        public static List<Xas2ClipReportRow> Build(Xas2Clip asset, TimelineAsset timeline, PlayableDirector director, out string summary)
        {
            var empty = new List<Xas2ClipReportRow>();
            if (!TryFindContext(asset, timeline, director, out TimelineClip clip, out Xas2Track track, out ControlSignalTarget target))
            {
                summary = "Open the Timeline that holds this clip to see which requests its file answers.";
                return empty;
            }
            if (target == null)
            {
                summary = $"Track '{track.name}' is not bound to a Control Signal Target.";
                return empty;
            }
            if (target.Graph == null)
            {
                summary = $"Target '{target.name}' has no graph.";
                return empty;
            }
            Xas2Analysis analysis = asset.Analysis;
            Xas2File file = analysis != null && analysis.IsValid ? analysis.File : null;
            List<Xas2ClipReportRow> rows = Build(analysis, target.Graph, track.SignalNamespace,
                file != null ? RangeOf(clip, file) : (Xas2ClipRange?)null);
            int missing = 0;
            foreach (Xas2ClipReportRow row in rows)
                if (!row.Resolved)
                    missing++;
            summary = rows.Count == 0
                ? $"The graph of '{target.name}' asks nothing of the '{track.SignalNamespace}' namespace."
                : missing == 0
                    ? $"The file answers all {rows.Count} requests of '{target.name}'."
                    : $"The file cannot answer {missing} of the {rows.Count} requests of '{target.name}'.";
            return rows;
        }
    }
}
