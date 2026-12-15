using System;
using Sonosthesia.Xas;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// The control signals an XAS source provides.
    /// Continuous: <c>xas.rms</c>, <c>xas.lows</c>, <c>xas.mids</c>,
    /// <c>xas.highs</c>, <c>xas.centroid</c>. Per peak channel <c>c</c>
    /// (main, lows, mids, highs): <c>xas.peak.c</c> (event, strength),
    /// <c>xas.peak.c.magnitude</c> (event, magnitude, same occurrences) and
    /// <c>xas.peak.c.active</c> (continuous, maximum strength of the events
    /// active at the frame time).
    /// </summary>
    public static class XasControlSignals
    {
        public const string Rms = "xas.rms";
        public const string Lows = "xas.lows";
        public const string Mids = "xas.mids";
        public const string Highs = "xas.highs";
        public const string Centroid = "xas.centroid";

        public const int ContinuousCount = 5;
        public const int ChannelCount = 4;

        private static readonly string[] ChannelNames = { "main", "lows", "mids", "highs" };

        public static string ChannelName(XasPeakChannel channel) => ChannelNames[(int)channel];
        public static string Peak(XasPeakChannel channel) => $"xas.peak.{ChannelName(channel)}";
        public static string PeakMagnitude(XasPeakChannel channel) => $"xas.peak.{ChannelName(channel)}.magnitude";
        public static string PeakActive(XasPeakChannel channel) => $"xas.peak.{ChannelName(channel)}.active";

        // Schema layout: 5 continuous, then per channel: peak, magnitude, active.
        public const int FirstChannelEntry = ContinuousCount;
        public const int EntriesPerChannel = 3;

        private static readonly ControlInputDescriptor[] SchemaEntries = CreateSchema();

        public static ReadOnlySpan<ControlInputDescriptor> Schema => SchemaEntries;

        private static ControlInputDescriptor[] CreateSchema()
        {
            var schema = new ControlInputDescriptor[ContinuousCount + ChannelCount * EntriesPerChannel];
            schema[0] = ControlInputDescriptor.Continuous<float>(Rms);
            schema[1] = ControlInputDescriptor.Continuous<float>(Lows);
            schema[2] = ControlInputDescriptor.Continuous<float>(Mids);
            schema[3] = ControlInputDescriptor.Continuous<float>(Highs);
            schema[4] = ControlInputDescriptor.Continuous<float>(Centroid);
            for (int channel = 0; channel < ChannelCount; channel++)
            {
                var peakChannel = (XasPeakChannel)channel;
                int entry = FirstChannelEntry + channel * EntriesPerChannel;
                schema[entry] = ControlInputDescriptor.Event<float>(Peak(peakChannel));
                schema[entry + 1] = ControlInputDescriptor.Event<float>(PeakMagnitude(peakChannel));
                schema[entry + 2] = ControlInputDescriptor.Continuous<float>(PeakActive(peakChannel));
            }
            return schema;
        }
    }
}
