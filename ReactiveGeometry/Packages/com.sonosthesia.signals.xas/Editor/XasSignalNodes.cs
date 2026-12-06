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
    }

    [Serializable]
    public abstract class XasPeakInputNode : XasInputNode
    {
        protected abstract XasPeakChannel Channel { get; }
        protected override ControlSignalKind PresetKind => ControlSignalKind.Event;
        protected override string PresetName => XasControlSignals.Peak(Channel);
    }

    [Serializable]
    public abstract class XasPeakMagnitudeInputNode : XasInputNode
    {
        protected abstract XasPeakChannel Channel { get; }
        protected override ControlSignalKind PresetKind => ControlSignalKind.Event;
        protected override string PresetName => XasControlSignals.PeakMagnitude(Channel);
    }

    [Serializable]
    public abstract class XasPeakActiveInputNode : XasInputNode
    {
        protected abstract XasPeakChannel Channel { get; }
        protected override string PresetName => XasControlSignals.PeakActive(Channel);
    }

    [Serializable, Node("XAS/Continuous", null, "RMS"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasRmsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Rms;
    }

    [Serializable, Node("XAS/Continuous", null, "Lows"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasLowsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Lows;
    }

    [Serializable, Node("XAS/Continuous", null, "Mids"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasMidsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Mids;
    }

    [Serializable, Node("XAS/Continuous", null, "Highs"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasHighsNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Highs;
    }

    [Serializable, Node("XAS/Continuous", null, "Centroid"), UseWithGraph(typeof(ControlSignalGraph))]
    public sealed class XasCentroidNode : XasInputNode
    {
        protected override string PresetName => XasControlSignals.Centroid;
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
