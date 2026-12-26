// SPDX-License-Identifier: MIT
// Origin: written by SoundNodeWriter from SoundNodeCatalogue. Do not edit by hand: Sonosthesia > Sound > Graphs > Write Node Classes.

using System;
using System.Collections.Generic;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor.Nodes
{
    [Serializable]
    [Node("Notes", null, "Note", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class NoteNode : SoundCatalogueNode
    {
        public override string NodeType => "Note";
    }

    [Serializable]
    [Node("Notes", null, "Voice Mix", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class VoiceMixNode : SoundCatalogueNode
    {
        public override string NodeType => "VoiceMix";
    }

    [Serializable]
    [Node("Notes", null, "Mode", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ModeNode : SoundCatalogueNode
    {
        public enum VoicesChoice
        {
            Poly,
            Mono,
            Legato,
        }

        public override string NodeType => "Mode";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Voices" => typeof(VoicesChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Shape", null, "Envelope", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class EnvelopeNode : SoundCatalogueNode
    {
        public override string NodeType => "Envelope";
    }

    [Serializable]
    [Node("Shape", null, "ADSR", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class AdsrNode : SoundCatalogueNode
    {
        public override string NodeType => "Adsr";
    }

    [Serializable]
    [Node("Shape", null, "Modulator", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ModulatorNode : SoundCatalogueNode
    {
        public enum KindChoice
        {
            LFO,
            Steps,
        }

        public enum ShapeChoice
        {
            Sine,
            Triangle,
            [InspectorName("Ramp Up")] RampUp,
            [InspectorName("Ramp Down")] RampDown,
            Square,
            [InspectorName("Sample And Hold")] SampleAndHold,
            [InspectorName("Smooth Random")] SmoothRandom,
        }

        public enum DivisionChoice
        {
            FourBars,
            TwoBars,
            OneBar,
            Half,
            Quarter,
            Eighth,
            Sixteenth,
            ThirtySecond,
            HalfDotted,
            QuarterDotted,
            EighthDotted,
            SixteenthDotted,
            HalfTriplet,
            QuarterTriplet,
            EighthTriplet,
            SixteenthTriplet,
        }

        public override string NodeType => "Modulator";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Kind" => typeof(KindChoice),
            "Shape" => typeof(ShapeChoice),
            "Division" => typeof(DivisionChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Shape", null, "Slew", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class SlewNode : SoundCatalogueNode
    {
        public override string NodeType => "Slew";
    }

    [Serializable]
    [Node("Shape", null, "Sample And Hold", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class SampleAndHoldNode : SoundCatalogueNode
    {
        public override string NodeType => "SampleAndHold";
    }

    [Serializable]
    [Node("Shape", null, "Follower", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class FollowerNode : SoundCatalogueNode
    {
        public override string NodeType => "Follower";
    }

    [Serializable]
    [Node("Sources", null, "Oscillator", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class OscillatorNode : SoundCatalogueNode
    {
        public enum ShapeChoice
        {
            Saw,
            Pulse,
            Triangle,
            Sine,
        }

        public override string NodeType => "Oscillator";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Shape" => typeof(ShapeChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Sources", null, "Plain Noise", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PlainNoiseNode : SoundCatalogueNode
    {
        public override string NodeType => "PlainNoise";
    }

    [Serializable]
    [Node("Inserts", null, "Plain Filter", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PlainFilterNode : SoundCatalogueNode
    {
        public enum ResponseChoice
        {
            [InspectorName("Low-pass")] LowPass,
            [InspectorName("Band-pass")] BandPass,
            [InspectorName("High-pass")] HighPass,
        }

        public override string NodeType => "PlainFilter";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Response" => typeof(ResponseChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Inserts", null, "Plain Ladder", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PlainLadderNode : SoundCatalogueNode
    {
        public override string NodeType => "PlainLadder";
    }

    [Serializable]
    [Node("Audio", null, "Mix", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class MixNode : SoundCatalogueNode
    {
        public override string NodeType => "Mix";
    }

    [Serializable]
    [Node("Audio", null, "Amp", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class AmpNode : SoundCatalogueNode
    {
        public override string NodeType => "Amp";
    }

    [Serializable]
    [Node("Audio", null, "Multiply Audio", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class MultiplyNode : SoundCatalogueNode
    {
        public override string NodeType => "Multiply";
    }

    [Serializable]
    [Node("Audio", null, "Pan", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PanNode : SoundCatalogueNode
    {
        public override string NodeType => "Pan";
    }

    [Serializable]
    [Node("Audio", null, "Crossfade", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CrossfadeNode : SoundCatalogueNode
    {
        public enum LawChoice
        {
            Linear,
            [InspectorName("Equal Power")] EqualPower,
        }

        public override string NodeType => "Crossfade";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Law" => typeof(LawChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Audio", null, "Delay Line", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class DelayLineNode : SoundCatalogueNode
    {
        public override string NodeType => "DelayLine";
    }

    [Serializable]
    [Node("Audio", null, "Feedback", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class FeedbackNode : SoundCatalogueNode
    {
        public override string NodeType => "Feedback";
    }

    [Serializable]
    [Node("Audio", null, "DC Block", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class DcBlockNode : SoundCatalogueNode
    {
        public override string NodeType => "DcBlock";
    }

    [Serializable]
    [Node("Audio", null, "To Audio", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ToAudioNode : SoundCatalogueNode
    {
        public override string NodeType => "ToAudio";
    }

    [Serializable]
    [Node("Control", null, "Constant", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ConstantNode : SoundCatalogueNode
    {
        public override string NodeType => "Constant";
    }

    [Serializable]
    [Node("Control", null, "Parameter", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ParameterNode : SoundCatalogueNode
    {
        public enum UnitChoice
        {
            None,
            Hz,
            Seconds,
            Semitones,
            Cents,
            Octaves,
            Decibels,
            Percent,
        }

        public enum TaperChoice
        {
            Linear,
            Exponential,
            Power,
        }

        public override string NodeType => "Parameter";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Unit" => typeof(UnitChoice),
            "Taper" => typeof(TaperChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Control", null, "Add", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class AddNode : SoundCatalogueNode
    {
        public override string NodeType => "Add";
    }

    [Serializable]
    [Node("Control", null, "Multiply", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class TimesNode : SoundCatalogueNode
    {
        public override string NodeType => "Times";
    }

    [Serializable]
    [Node("Control", null, "Scale", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ScaleNode : SoundCatalogueNode
    {
        public override string NodeType => "Scale";
    }

    [Serializable]
    [Node("Control", null, "Clamp", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ClampNode : SoundCatalogueNode
    {
        public override string NodeType => "Clamp";
    }

    [Serializable]
    [Node("Control", null, "Curve", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CurveNode : SoundCatalogueNode
    {
        public override string NodeType => "Curve";
    }

    [Serializable]
    [Node("Control", null, "Quantise", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class QuantiseNode : SoundCatalogueNode
    {
        public override string NodeType => "Quantise";
    }

    [Serializable]
    [Node("Control", null, "Compare", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CompareNode : SoundCatalogueNode
    {
        public override string NodeType => "Compare";
    }

    [Serializable]
    [Node("Control", null, "Octaves", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class OctavesNode : SoundCatalogueNode
    {
        public override string NodeType => "Octaves";
    }

    [Serializable]
    [Node("Control", null, "Decibels", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class DecibelsNode : SoundCatalogueNode
    {
        public override string NodeType => "Decibels";
    }

    [Serializable]
    [Node("Control", null, "Pitch To Hz", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PitchToHzNode : SoundCatalogueNode
    {
        public override string NodeType => "PitchToHz";
    }

    [Serializable]
    [Node("Ends", null, "Audio In", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class AudioInNode : SoundCatalogueNode
    {
        public override string NodeType => "AudioIn";
    }

    [Serializable]
    [Node("Ends", null, "Output", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class OutputNode : SoundCatalogueNode
    {
        public override string NodeType => "Output";
    }

    [Serializable]
    [Node("Sources", null, "Wave", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class WaveNode : SoundCatalogueNode
    {
        public enum WarpModeChoice
        {
            None,
            Bend,
            Sync,
            Mirror,
            Squeeze,
            Spectrum,
        }

        public enum UnisonChoice
        {
            [InspectorName("1")] _1,
            [InspectorName("2")] _2,
            [InspectorName("3")] _3,
            [InspectorName("4")] _4,
        }

        public override string NodeType => "Wave";
        protected override Type ChoiceOf(string option) => option switch
        {
            "WarpMode" => typeof(WarpModeChoice),
            "Unison" => typeof(UnisonChoice),
            _ => null
        };
    }

    public sealed class WaveView : SoundNamesView<WaveNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "Double", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class DoubleNode : SoundCatalogueNode
    {
        public enum UnisonChoice
        {
            [InspectorName("1")] _1,
            [InspectorName("2")] _2,
            [InspectorName("3")] _3,
            [InspectorName("4")] _4,
        }

        public override string NodeType => "Double";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Unison" => typeof(UnisonChoice),
            _ => null
        };
    }

    public sealed class DoubleView : SoundNamesView<DoubleNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "FM", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class FmNode : SoundCatalogueNode
    {
        public enum UnisonChoice
        {
            [InspectorName("1")] _1,
            [InspectorName("2")] _2,
            [InspectorName("3")] _3,
            [InspectorName("4")] _4,
        }

        public override string NodeType => "Fm";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Unison" => typeof(UnisonChoice),
            _ => null
        };
    }

    public sealed class FmView : SoundNamesView<FmNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "Ring", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class RingNode : SoundCatalogueNode
    {
        public enum UnisonChoice
        {
            [InspectorName("1")] _1,
            [InspectorName("2")] _2,
            [InspectorName("3")] _3,
            [InspectorName("4")] _4,
        }

        public override string NodeType => "Ring";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Unison" => typeof(UnisonChoice),
            _ => null
        };
    }

    public sealed class RingView : SoundNamesView<RingNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "Cascade", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CascadeNode : SoundCatalogueNode
    {
        public enum StepsChoice
        {
            All,
            Odd,
            Octaves,
        }

        public override string NodeType => "Cascade";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Steps" => typeof(StepsChoice),
            _ => null
        };
    }

    public sealed class CascadeView : SoundNamesView<CascadeNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "Cycle Grains", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CycleGrainsNode : SoundCatalogueNode
    {
        public enum FormantIsChoice
        {
            Fixed,
            [InspectorName("With The Note")] WithTheNote,
        }

        public override string NodeType => "CycleGrains";
        protected override Type ChoiceOf(string option) => option switch
        {
            "FormantIs" => typeof(FormantIsChoice),
            _ => null
        };
    }

    public sealed class CycleGrainsView : SoundNamesView<CycleGrainsNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "Noise", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class NoiseNode : SoundCatalogueNode
    {
        public enum KindChoice
        {
            White,
            Velvet,
        }

        public override string NodeType => "Noise";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Kind" => typeof(KindChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Sources", null, "Sample", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class SampleNode : SoundCatalogueNode
    {
        public enum LoopChoice
        {
            [InspectorName("As Recorded")] AsRecorded,
            Once,
        }

        public override string NodeType => "Sample";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Loop" => typeof(LoopChoice),
            _ => null
        };
    }

    public sealed class SampleView : SoundNamesView<SampleNode>
    {
    }

    [Serializable]
    [Node("Sources", null, "Grains", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class GrainsNode : SoundCatalogueNode
    {
        public override string NodeType => "Grains";
    }

    public sealed class GrainsView : SoundNamesView<GrainsNode>
    {
    }

    [Serializable]
    [Node("Inserts", null, "Filter", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class FilterNode : SoundCatalogueNode
    {
        public enum ResponseChoice
        {
            [InspectorName("Low-pass 12")] LowPass12,
            [InspectorName("Low-pass 24")] LowPass24,
            [InspectorName("Band-pass")] BandPass,
            [InspectorName("High-pass 12")] HighPass12,
            [InspectorName("High-pass 24")] HighPass24,
            Notch,
        }

        public override string NodeType => "Filter";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Response" => typeof(ResponseChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Inserts", null, "Ladder", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class LadderNode : SoundCatalogueNode
    {
        public override string NodeType => "Ladder";
    }

    [Serializable]
    [Node("Inserts", null, "Drive", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class DriveNode : SoundCatalogueNode
    {
        public enum ResponseChoice
        {
            [InspectorName("Low-pass")] LowPass,
            [InspectorName("Band-pass")] BandPass,
            [InspectorName("High-pass")] HighPass,
        }

        public override string NodeType => "Drive";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Response" => typeof(ResponseChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Inserts", null, "Comb", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CombNode : SoundCatalogueNode
    {
        public override string NodeType => "Comb";
    }

    [Serializable]
    [Node("Inserts", null, "Loop Filter", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class LoopFilterNode : SoundCatalogueNode
    {
        public enum KindChoice
        {
            [InspectorName("Low-pass")] LowPass,
            [InspectorName("All-pass")] AllPass,
        }

        public enum InTheLoopChoice
        {
            Nothing,
            Shaper,
            Shift,
            [InspectorName("Ring Modulation")] RingModulation,
        }

        public override string NodeType => "LoopFilter";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Kind" => typeof(KindChoice),
            "InTheLoop" => typeof(InTheLoopChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Inserts", null, "Ring Mod", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class RingModNode : SoundCatalogueNode
    {
        public override string NodeType => "RingMod";
    }

    [Serializable]
    [Node("Inserts", null, "Frequency Shift", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class FreqShiftNode : SoundCatalogueNode
    {
        public override string NodeType => "FreqShift";
    }

    [Serializable]
    [Node("Inserts", null, "Shaper", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ShaperNode : SoundCatalogueNode
    {
        public enum ModeChoice
        {
            Drive,
            Fold,
            Crush,
        }

        public override string NodeType => "Shaper";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Mode" => typeof(ModeChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Inserts", null, "Table Shaper", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class TableShaperNode : SoundCatalogueNode
    {
        public override string NodeType => "TableShaper";
    }

    public sealed class TableShaperView : SoundNamesView<TableShaperNode>
    {
    }

    [Serializable]
    [Node("Inserts", null, "Phaser", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class InsertPhaserNode : SoundCatalogueNode
    {
        public enum StagesChoice
        {
            [InspectorName("2")] _2,
            [InspectorName("4")] _4,
            [InspectorName("6")] _6,
            [InspectorName("8")] _8,
            [InspectorName("10")] _10,
            [InspectorName("12")] _12,
        }

        public override string NodeType => "InsertPhaser";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Stages" => typeof(StagesChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Effects", null, "Chorus", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ChorusNode : SoundCatalogueNode
    {
        public override string NodeType => "Chorus";
    }

    [Serializable]
    [Node("Effects", null, "Delay", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class DelayNode : SoundCatalogueNode
    {
        public override string NodeType => "Delay";
    }

    [Serializable]
    [Node("Effects", null, "Reverb", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class ReverbNode : SoundCatalogueNode
    {
        public override string NodeType => "Reverb";
    }

    [Serializable]
    [Node("Effects", null, "Equaliser", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class EqualiserNode : SoundCatalogueNode
    {
        public override string NodeType => "Equaliser";
    }

    [Serializable]
    [Node("Effects", null, "Compressor", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CompressorNode : SoundCatalogueNode
    {
        public override string NodeType => "Compressor";
    }

    [Serializable]
    [Node("Effects", null, "Plate", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PlateNode : SoundCatalogueNode
    {
        public override string NodeType => "Plate";
    }

    [Serializable]
    [Node("Effects", null, "Phaser", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class PhaserNode : SoundCatalogueNode
    {
        public enum StagesChoice
        {
            [InspectorName("2")] _2,
            [InspectorName("4")] _4,
            [InspectorName("6")] _6,
            [InspectorName("8")] _8,
            [InspectorName("10")] _10,
            [InspectorName("12")] _12,
        }

        public override string NodeType => "Phaser";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Stages" => typeof(StagesChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Effects", null, "Flanger", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class FlangerNode : SoundCatalogueNode
    {
        public override string NodeType => "Flanger";
    }

    [Serializable]
    [Node("Effects", null, "Echoes", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class EchoesNode : SoundCatalogueNode
    {
        public enum CountInChoice
        {
            Seconds,
            Beats,
        }

        public override string NodeType => "Echoes";
        protected override Type ChoiceOf(string option) => option switch
        {
            "CountIn" => typeof(CountInChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Effects", null, "Comb Bank", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class CombBankNode : SoundCatalogueNode
    {
        public enum ChordChoice
        {
            Unison,
            Octaves,
            Fifths,
            Minor,
            Major,
            Suspended,
        }

        public override string NodeType => "CombBank";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Chord" => typeof(ChordChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Effects", null, "Tube", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class TubeNode : SoundCatalogueNode
    {
        public enum EndsChoice
        {
            Alike,
            [InspectorName("One Inverted")] OneInverted,
        }

        public override string NodeType => "Tube";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Ends" => typeof(EndsChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Effects", null, "Bodies", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class BodiesNode : SoundCatalogueNode
    {
        public enum ShapeChoice
        {
            String,
            Bar,
            Plate,
        }

        public override string NodeType => "Bodies";
        protected override Type ChoiceOf(string option) => option switch
        {
            "Shape" => typeof(ShapeChoice),
            _ => null
        };
    }

    [Serializable]
    [Node("Effects", null, "Grain Delay", SoundCatalogueNode.Stylesheet)]
    [UseWithGraph(typeof(SoundGraphDrawing))]
    public sealed class GrainDelayNode : SoundCatalogueNode
    {
        public override string NodeType => "GrainDelay";
    }

    /// <summary>The class of each node of the catalogue.</summary>
    [NoAutoStaticsCleanup]
    public static class SoundNodeClasses
    {
        public static readonly IReadOnlyDictionary<string, Type> ByType = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["Note"] = typeof(NoteNode),
            ["VoiceMix"] = typeof(VoiceMixNode),
            ["Mode"] = typeof(ModeNode),
            ["Envelope"] = typeof(EnvelopeNode),
            ["Adsr"] = typeof(AdsrNode),
            ["Modulator"] = typeof(ModulatorNode),
            ["Slew"] = typeof(SlewNode),
            ["SampleAndHold"] = typeof(SampleAndHoldNode),
            ["Follower"] = typeof(FollowerNode),
            ["Oscillator"] = typeof(OscillatorNode),
            ["PlainNoise"] = typeof(PlainNoiseNode),
            ["PlainFilter"] = typeof(PlainFilterNode),
            ["PlainLadder"] = typeof(PlainLadderNode),
            ["Mix"] = typeof(MixNode),
            ["Amp"] = typeof(AmpNode),
            ["Multiply"] = typeof(MultiplyNode),
            ["Pan"] = typeof(PanNode),
            ["Crossfade"] = typeof(CrossfadeNode),
            ["DelayLine"] = typeof(DelayLineNode),
            ["Feedback"] = typeof(FeedbackNode),
            ["DcBlock"] = typeof(DcBlockNode),
            ["ToAudio"] = typeof(ToAudioNode),
            ["Constant"] = typeof(ConstantNode),
            ["Parameter"] = typeof(ParameterNode),
            ["Add"] = typeof(AddNode),
            ["Times"] = typeof(TimesNode),
            ["Scale"] = typeof(ScaleNode),
            ["Clamp"] = typeof(ClampNode),
            ["Curve"] = typeof(CurveNode),
            ["Quantise"] = typeof(QuantiseNode),
            ["Compare"] = typeof(CompareNode),
            ["Octaves"] = typeof(OctavesNode),
            ["Decibels"] = typeof(DecibelsNode),
            ["PitchToHz"] = typeof(PitchToHzNode),
            ["AudioIn"] = typeof(AudioInNode),
            ["Output"] = typeof(OutputNode),
            ["Wave"] = typeof(WaveNode),
            ["Double"] = typeof(DoubleNode),
            ["Fm"] = typeof(FmNode),
            ["Ring"] = typeof(RingNode),
            ["Cascade"] = typeof(CascadeNode),
            ["CycleGrains"] = typeof(CycleGrainsNode),
            ["Noise"] = typeof(NoiseNode),
            ["Sample"] = typeof(SampleNode),
            ["Grains"] = typeof(GrainsNode),
            ["Filter"] = typeof(FilterNode),
            ["Ladder"] = typeof(LadderNode),
            ["Drive"] = typeof(DriveNode),
            ["Comb"] = typeof(CombNode),
            ["LoopFilter"] = typeof(LoopFilterNode),
            ["RingMod"] = typeof(RingModNode),
            ["FreqShift"] = typeof(FreqShiftNode),
            ["Shaper"] = typeof(ShaperNode),
            ["TableShaper"] = typeof(TableShaperNode),
            ["InsertPhaser"] = typeof(InsertPhaserNode),
            ["Chorus"] = typeof(ChorusNode),
            ["Delay"] = typeof(DelayNode),
            ["Reverb"] = typeof(ReverbNode),
            ["Equaliser"] = typeof(EqualiserNode),
            ["Compressor"] = typeof(CompressorNode),
            ["Plate"] = typeof(PlateNode),
            ["Phaser"] = typeof(PhaserNode),
            ["Flanger"] = typeof(FlangerNode),
            ["Echoes"] = typeof(EchoesNode),
            ["CombBank"] = typeof(CombBankNode),
            ["Tube"] = typeof(TubeNode),
            ["Bodies"] = typeof(BodiesNode),
            ["GrainDelay"] = typeof(GrainDelayNode),
        };
    }
}
