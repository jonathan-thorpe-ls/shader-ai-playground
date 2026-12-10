using System;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;

namespace Sonosthesia.Signals.Xas.Editor
{
    // XAS preset inputs: Input nodes with fixed name, kind and type.

    [Serializable]
    public abstract class XasInputNode : ControlInputNode
    {
        protected override bool IsPreset => true;

        /// <summary>What the signal is, in one sentence.</summary>
        protected abstract string SignalDescription { get; }

        public override string Description =>
            SignalDescription + "\n\n" +
            $"A ready-made input for the signal {PresetName} of an XAS version 1 file, provided by an XAS Track. " +
            "For XAS version 2 files, use the XAS 2 nodes.";

        protected override string ValueTooltip => SignalDescription;

        protected static string Band(XasPeakChannel channel) => channel switch
        {
            XasPeakChannel.Lows => "the low band",
            XasPeakChannel.Mids => "the mid band",
            XasPeakChannel.Highs => "the high band",
            _ => "the whole signal"
        };
    }

    [Serializable]
    public abstract class XasPeakInputNode : XasInputNode
    {
        protected abstract XasPeakChannel Channel { get; }
        protected override ControlSignalKind PresetKind => ControlSignalKind.Event;
        protected override string PresetName => XasControlSignals.Peak(Channel);
        protected override string SignalDescription =>
            $"One event per peak the analysis found in {Band(Channel)}, at the peak's exact time, " +
            "carrying its strength multiplied by the clip's Gain. Feed Envelope or Decay.";
    }

    [Serializable]
    public abstract class XasPeakMagnitudeInputNode : XasInputNode
    {
        protected abstract XasPeakChannel Channel { get; }
        protected override ControlSignalKind PresetKind => ControlSignalKind.Event;
        protected override string PresetName => XasControlSignals.PeakMagnitude(Channel);
        protected override string SignalDescription =>
            $"One event per peak the analysis found in {Band(Channel)}, at the peak's exact time, carrying its magnitude.";
    }

    [Serializable]
    public abstract class XasPeakActiveInputNode : XasInputNode
    {
        protected abstract XasPeakChannel Channel { get; }
        protected override string PresetName => XasControlSignals.PeakActive(Channel);
        protected override string SignalDescription =>
            $"The strength of the peaks of {Band(Channel)} that are in progress at the playhead, 0 when there is none. " +
            "It is read from the file, so it follows scrubbing.";
    }

    [Serializable, Node("XAS/Continuous", null, "RMS"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasRmsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Rms;
        protected override string SignalDescription => "The overall level of the audio (RMS) at the playhead, in dB.";
    }

    [Serializable, Node("XAS/Continuous", null, "Lows"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasLowsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Lows;
        protected override string SignalDescription => "The level of the low band at the playhead, in dB.";
    }

    [Serializable, Node("XAS/Continuous", null, "Mids"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMidsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Mids;
        protected override string SignalDescription => "The level of the mid band at the playhead, in dB.";
    }

    [Serializable, Node("XAS/Continuous", null, "Highs"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasHighsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Highs;
        protected override string SignalDescription => "The level of the high band at the playhead, in dB.";
    }

    [Serializable, Node("XAS/Continuous", null, "Centroid"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasCentroidNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Centroid;
        protected override string SignalDescription =>
            "The spectral centroid at the playhead: where the weight of the spectrum lies, a measure of brightness.";
    }

    [Serializable, Node("XAS/Peaks", null, "Main Peak"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMainPeakNode : XasPeakInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Main;
    }

    [Serializable, Node("XAS/Peaks", null, "Main Peak Magnitude"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMainPeakMagnitudeNode : XasPeakMagnitudeInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Main;
    }

    [Serializable, Node("XAS/Continuous", null, "Main Peak Active"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMainPeakActiveNode : XasPeakActiveInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Main;
    }

    [Serializable, Node("XAS/Peaks", null, "Lows Peak"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasLowsPeakNode : XasPeakInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Lows;
    }

    [Serializable, Node("XAS/Peaks", null, "Lows Peak Magnitude"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasLowsPeakMagnitudeNode : XasPeakMagnitudeInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Lows;
    }

    [Serializable, Node("XAS/Continuous", null, "Lows Peak Active"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasLowsPeakActiveNode : XasPeakActiveInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Lows;
    }

    [Serializable, Node("XAS/Peaks", null, "Mids Peak"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMidsPeakNode : XasPeakInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Mids;
    }

    [Serializable, Node("XAS/Peaks", null, "Mids Peak Magnitude"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMidsPeakMagnitudeNode : XasPeakMagnitudeInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Mids;
    }

    [Serializable, Node("XAS/Continuous", null, "Mids Peak Active"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMidsPeakActiveNode : XasPeakActiveInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Mids;
    }

    [Serializable, Node("XAS/Peaks", null, "Highs Peak"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasHighsPeakNode : XasPeakInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Highs;
    }

    [Serializable, Node("XAS/Peaks", null, "Highs Peak Magnitude"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasHighsPeakMagnitudeNode : XasPeakMagnitudeInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Highs;
    }

    [Serializable, Node("XAS/Continuous", null, "Highs Peak Active"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasHighsPeakActiveNode : XasPeakActiveInputNode
    {
        protected override XasPeakChannel Channel => XasPeakChannel.Highs;
    }
}
