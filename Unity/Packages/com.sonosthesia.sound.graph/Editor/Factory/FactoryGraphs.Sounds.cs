// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.9, M12).

using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Editor
{
    public static partial class FactoryGraphs
    {
        // ------------------------------------------------------------------ drones

        /// <summary>
        /// Four delays of different length in a ring, each feeding the next through a filter that
        /// drifts. Grains and a low chord go in; what they become depends on all that went in before.
        /// </summary>
        static SoundGraphModel SlowNetwork()
        {
            var g = new Sketch();
            SoundGraphNode root = g.Knob("Root", "Seeds", 24f, 72f, 38f, ParamUnit.Semitones), colour = g.Hertz("Colour", "Network", 150f, 8000f, 1100f);
            SoundGraphNode grains = g.Node("Noise", "Grains", ("Kind", 1f), ("Pitch", root), ("Density", g.Hertz("Density", "Seeds", 10f, 2000f, 40f)), ("Colour", -0.3f));
            SoundGraphNode ring = g.Node("Comb", "Tuned Grains", ("In", grains), ("Pitch", g.Add("Two Octaves Up", root, 24f)), ("Feedback", 0.985f), ("Damping", 3500f), ("Mix", 1f));
            SoundGraphNode breath = g.Node("Modulator", "Breath", ("Shape", Smooth), ("Rate", 0.11f));
            SoundGraphNode low = g.Node("Wave", "Low Chord", ("Table", "Drawbars"), ("Position", 0.2f), ("Pitch", root), ("Unison", 2f), ("Detune", 14f));
            SoundGraphNode lowLevel = g.Node("Amp", "Low Breathing", ("In", low), ("Gain", g.Times("Low Level", g.Scale("Breath From Nothing", breath, -1f, 1f, 0.1f, 1f), g.Percent("Chord", "Seeds", 0.6f))));
            SoundGraphNode seeds = g.Node("Mix", "Seeds", ("A", g.Node("Amp", "Grains Louder", ("In", ring), ("Gain", g.Times("Grain Gain", g.Percent("Grain Level", "Seeds", 0.7f), 14f)))), ("B", lowLevel), ("LevelB", 0.6f));

            SoundGraphNode size = g.Knob("Size", "Network", 0.1f, 2f, 1f), memory = g.Percent("Memory", "Network", 0.8f), drift = g.Knob("Drift", "Network", 0f, 3f, 1.3f, ParamUnit.Octaves);
            var times = new[] { 0.311f, 0.437f, 0.593f, 0.787f };
            var rates = new[] { 0.05f, 0.083f, 0.037f, 0.062f };
            var loops = new SoundGraphNode[4];
            var paths = new SoundGraphNode[4];
            for (int k = 0; k < 4; k++)
            {
                string n = (k + 1).ToString();
                SoundGraphNode slow = g.Node("Modulator", "Drift " + n, ("Shape", Smooth), ("Rate", rates[k]));
                loops[k] = g.Node("Feedback", "Path " + n, ("Time", g.Times("Time " + n, size, times[k])), ("Gain", memory), ("Longest", 2f));
                paths[k] = g.Node("PlainFilter", "Colour " + n, ("In", loops[k]), ("Cutoff", g.Octaves("Cutoff " + n, colour, g.Times("Drifting " + n, slow, drift))), ("Resonance", 0f));
            }
            for (int k = 0; k < 4; k++)
            {
                // Each is fed by the one before and, less, by the one across: together never more than comes back.
                SoundGraphNode sum = g.Node("Mix", "Into " + (k + 1), ("A", seeds), ("B", paths[(k + 3) % 4]), ("C", paths[(k + 2) % 4]), ("LevelA", k % 2 == 0 ? 1f : 0.3f), ("LevelB", 0.75f), ("LevelC", 0.25f));
                g.Give(loops[k], "In", g.Node("DcBlock", "Clean " + (k + 1), ("In", sum)));
            }
            SoundGraphNode left = g.Node("Mix", "Sum Left", ("A", paths[0]), ("B", paths[1]), ("C", paths[2]), ("D", seeds), ("LevelB", 0.3f), ("LevelC", 0.5f), ("LevelD", 0.1f)),
                right = g.Node("Mix", "Sum Right", ("A", paths[3]), ("B", paths[2]), ("C", paths[1]), ("D", seeds), ("LevelB", 0.3f), ("LevelC", 0.5f), ("LevelD", 0.1f));
            SoundGraphNode plate = g.Node("Plate", "Room", ("Left", left), ("Right", right), ("Mix", g.Percent("Space", "Output", 0.3f)), ("Decay", 6f), ("Level", 2f));
            SoundGraphNode level = g.Knob("Loudness", "Output", 0f, 2f, 1.6f);
            return g.Out(g.Node("Amp", "Level Left", ("In", plate["Left"]), ("Gain", level)), g.Node("Amp", "Level Right", ("In", plate["Right"]), ("Gain", level)));
        }

        /// <summary>One noise made into everything: two winds that gust, and two voices, which are the noise ringing at a pitch and shaped by a mouth.</summary>
        static SoundGraphModel WindAndVoices()
        {
            var g = new Sketch();
            SoundGraphNode noise = g.Node("PlainNoise", "Noise"), other = g.Node("PlainNoise", "Other Noise");
            SoundGraphNode force = g.Percent("Force", "Wind", 0.5f), height = g.Hertz("Height", "Wind", 100f, 3000f, 480f), whistle = g.Percent("Whistle", "Wind", 0.55f);
            SoundGraphNode Wind(string side, SoundGraphNode source, float rate)
            {
                SoundGraphNode gust = g.Node("Modulator", "Gust " + side, ("Shape", Smooth), ("Rate", rate));
                SoundGraphNode band = g.Node("PlainFilter", "Wind " + side, ("In", source), ("Response", BandPass), ("Cutoff", g.Octaves("Height " + side, height, g.Times("Rising " + side, gust, 1.2f))), ("Resonance", whistle));
                // The stronger gust is also the higher.
                return g.Node("Amp", "Wind Level " + side, ("In", band), ("Gain", g.Times("Force " + side, force, g.Scale("Lull " + side, gust, -1f, 1f, 0.1f, 1f))));
            }
            SoundGraphNode windLeft = Wind("Left", noise, 0.23f), windRight = Wind("Right", other, 0.17f);

            SoundGraphNode root = g.Knob("Root", "Voices", 36f, 72f, 50f, ParamUnit.Semitones), interval = g.Knob("Interval", "Voices", -12f, 12f, 7f, ParamUnit.Semitones);
            SoundGraphNode vowel = g.Percent("Vowel", "Voices", 0.4f), wander = g.Percent("Wander", "Voices", 0.6f), breath = g.Knob("Breath", "Voices", 0.9f, 0.998f, 0.985f);
            SoundGraphNode Voice(string name, SoundGraphNode source, Given pitch, float rate)
            {
                SoundGraphNode slow = g.Node("Modulator", "Mouth " + name, ("Shape", Smooth), ("Rate", rate)), shake = g.Node("Modulator", "Shake " + name, ("Rate", 4.3f + 10f * rate));
                SoundGraphNode sung = g.Node("Comb", "Throat " + name, ("In", source), ("Pitch", g.Add("Sung " + name, pitch, g.Times("Shaking " + name, shake, 0.15f))), ("Feedback", breath), ("Damping", 6000f), ("Mix", 1f));
                SoundGraphNode mouth = g.Node("Clamp", "Vowel " + name, ("In", g.Add("Moving " + name, vowel, g.Times("Moves " + name, slow, wander))));
                // From oo through ah to ee: the two lowest formants.
                SoundGraphNode first = g.Node("PlainFilter", "First " + name, ("In", sung), ("Response", BandPass), ("Resonance", 0.85f), ("Cutoff", g.Octaves("First Hertz " + name, 320f, g.Times("First Up " + name, g.Node("Curve", "Open " + name, ("In", mouth), ("Bend", -0.3f)), 1.2f))));
                SoundGraphNode second = g.Node("PlainFilter", "Second " + name, ("In", sung), ("Response", BandPass), ("Resonance", 0.88f), ("Cutoff", g.Octaves("Second Hertz " + name, 750f, g.Times("Second Up " + name, mouth, 1.6f))));
                SoundGraphNode both = g.Node("Mix", "Formants " + name, ("A", first), ("B", second), ("LevelA", 4f), ("LevelB", 2.5f));
                return g.Node("Amp", "Phrase " + name, ("In", both), ("Gain", g.Node("Clamp", "Sings " + name, ("In", g.Scale("Phrasing " + name, g.Node("Modulator", "Phrases " + name, ("Shape", Smooth), ("Rate", 0.6f * rate)), -0.6f, 1f, 0f, 1f)))));
            }
            SoundGraphNode one = Voice("One", noise, root, 0.19f), two = Voice("Two", other, g.Add("Second Pitch", root, interval), 0.13f);
            SoundGraphNode choir = g.Percent("Choir", "Voices", 0.5f);
            SoundGraphNode left = g.Node("Mix", "Sum Left", ("A", windLeft), ("B", one), ("C", two), ("LevelB", choir), ("LevelC", g.Times("Choir Far Left", choir, 0.35f)));
            SoundGraphNode right = g.Node("Mix", "Sum Right", ("A", windRight), ("B", two), ("C", one), ("LevelB", choir), ("LevelC", g.Times("Choir Far Right", choir, 0.35f)));
            SoundGraphNode plate = g.Node("Plate", "Valley", ("Left", left), ("Right", right), ("Mix", g.Percent("Space", "Output", 0.35f)), ("Decay", 5f));
            SoundGraphNode level = g.Knob("Loudness", "Output", 0f, 2f, 1f);
            return g.Out(g.Node("Amp", "Level Left", ("In", plate["Left"]), ("Gain", level)), g.Node("Amp", "Level Right", ("In", plate["Right"]), ("Gain", level)));
        }

        // ------------------------------------------------------------------ effects

        /// <summary>Echoes that step back while something is played, and come forward in the gaps.</summary>
        static SoundGraphModel DuckingDelay()
        {
            var g = new Sketch();
            SoundGraphNode input = g.Node("AudioIn", "In");
            SoundGraphNode follower = g.Node("Follower", "How Loud", ("In", g.Node("Mix", "Both Sides", ("A", input["Left"]), ("B", input["Right"]))), ("Attack", g.Seconds("Attack", "Ducking", 0.001f, 0.5f, 0.01f)), ("Release", g.Seconds("Return", "Ducking", 0.02f, 3f, 0.25f)));
            SoundGraphNode pressed = g.Node("Clamp", "Pressed", ("In", g.Times("Against", follower, g.Knob("Sensitivity", "Ducking", 0.5f, 30f, 10f, taper: ParamTaper.Exponential))));
            SoundGraphNode gain = g.Scale("Ducked", g.Times("By Depth", pressed, g.Percent("Duck", "Ducking", 0.85f)), 0f, 1f, 1f, 0f);
            SoundGraphNode level = g.Times("Echo Level", gain, g.Percent("Echo", "Echoes", 0.6f));
            SoundGraphNode echoes = g.Node("Echoes", "Echoes", ("Left", input["Left"]), ("Right", input["Right"]), ("Time", g.Knob("Time", "Echoes", 0.02f, 2f, 0.38f, ParamUnit.Seconds, ParamTaper.Exponential)), ("Feedback", g.Percent("Feedback", "Echoes", 0.5f)),
                ("HighCut", g.Hertz("Tone", "Echoes", 500f, 16000f, 4500f)), ("Wobble", g.Percent("Wobble", "Echoes", 0.15f)), ("Mix", 1f));
            return g.Out(g.Node("Mix", "Sum Left", ("A", input["Left"]), ("B", echoes["Left"]), ("LevelB", level)), g.Node("Mix", "Sum Right", ("A", input["Right"]), ("B", echoes["Right"]), ("LevelB", level)));
        }

        /// <summary>A delay whose every round is shifted by the same number of hertz: each echo is higher than the last on one side and lower on the other.</summary>
        static SoundGraphModel SpiralShift()
        {
            var g = new Sketch();
            SoundGraphNode input = g.Node("AudioIn", "In");
            SoundGraphNode shift = g.Knob("Shift", "Spiral", -400f, 400f, 28f, ParamUnit.Hz), time = g.Knob("Time", "Spiral", 0.005f, 1.5f, 0.22f, ParamUnit.Seconds, ParamTaper.Exponential);
            SoundGraphNode feedback = g.Knob("Feedback", "Spiral", 0f, 0.95f, 0.72f, ParamUnit.Percent), tone = g.Hertz("Tone", "Spiral", 300f, 16000f, 5000f), wet = g.Percent("Wet", "Output", 0.5f);
            SoundGraphNode apart = g.Times("Other Way", shift, g.Scale("Apart Now", g.Percent("Apart", "Spiral", 1f), 0f, 1f, 1f, -1f));
            SoundGraphNode Side(string side, SoundGraphNode by, float longer)
            {
                SoundGraphNode loop = g.Node("Feedback", "Round " + side, ("Time", g.Times("Time " + side, time, longer)), ("Gain", feedback), ("Longest", 2f));
                SoundGraphNode sum = g.Node("Mix", "Into " + side, ("A", input[side]), ("B", loop));
                SoundGraphNode shifted = g.Node("FreqShift", "Shift " + side, ("In", sum), ("Shift", by), ("Mix", 1f));
                SoundGraphNode filter = g.Node("PlainFilter", "Tone " + side, ("In", g.Node("DcBlock", "Clean " + side, ("In", shifted))), ("Cutoff", tone));
                g.Give(loop, "In", filter);
                return g.Node("Mix", "Sum " + side, ("A", input[side]), ("B", loop), ("LevelB", wet));
            }
            return g.Out(Side("Left", shift, 1f), Side("Right", apart, 1.07f));
        }

        /// <summary>A room that grows with what is played in it: a loud sound opens it, and it closes slowly after.</summary>
        static SoundGraphModel BreathingRoom()
        {
            var g = new Sketch();
            SoundGraphNode input = g.Node("AudioIn", "In");
            SoundGraphNode follower = g.Node("Follower", "How Loud", ("In", g.Node("Mix", "Both Sides", ("A", input["Left"]), ("B", input["Right"]))), ("Attack", 0.02f), ("Release", 0.2f));
            SoundGraphNode heard = g.Node("Clamp", "Heard", ("In", g.Times("Against", follower, g.Knob("Sensitivity", "Breath", 0.5f, 30f, 8f, taper: ParamTaper.Exponential))));
            SoundGraphNode lungs = g.Node("Slew", "Lungs", ("In", heard), ("Rise", g.Knob("Inhale", "Breath", 0.02f, 5f, 0.6f, ParamUnit.Seconds, ParamTaper.Exponential)), ("Fall", g.Knob("Exhale", "Breath", 0.05f, 10f, 2.5f, ParamUnit.Seconds, ParamTaper.Exponential)));
            SoundGraphNode size = g.Scale("Size Now", lungs, 0f, 1f, g.Knob("Small", "Room", 0.5f, 1.5f, 0.6f), g.Knob("Large", "Room", 0.5f, 1.5f, 1.4f));
            SoundGraphNode decay = g.Scale("Decay Now", lungs, 0f, 1f, g.Seconds("ShortDecay", "Room", 0.2f, 20f, 1f), g.Seconds("LongDecay", "Room", 0.2f, 20f, 6f));
            SoundGraphNode wet = g.Percent("Wet", "Output", 0.4f);
            SoundGraphNode plate = g.Node("Plate", "Room", ("Left", input["Left"]), ("Right", input["Right"]), ("Size", size), ("Decay", decay), ("Damping", g.Percent("Damping", "Room", 0.35f)), ("Mix", 1f));
            return g.Out(g.Node("Mix", "Sum Left", ("A", input["Left"]), ("B", plate["Left"]), ("LevelB", wet)), g.Node("Mix", "Sum Right", ("A", input["Right"]), ("B", plate["Right"]), ("LevelB", wet)));
        }
    }
}
