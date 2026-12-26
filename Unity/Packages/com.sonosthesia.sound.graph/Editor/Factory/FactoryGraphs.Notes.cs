// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.9, M12).

using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Editor
{
    public static partial class FactoryGraphs
    {
        const float Steps = 1f, Smooth = 6f;
        const float Saw = 0f, Pulse = 1f, SineWave = 3f;
        const float BandPass = 1f, HighPass = 2f;

        /// <summary>The subtractive synthesizer as a graph: two oscillators and a noise through a filter.</summary>
        static SoundGraphModel SubtractiveVoice()
        {
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            SoundGraphNode vibrato = g.Node("Modulator", "Vibrato", ("Rate", g.Hertz("VibratoRate", "Pitch", 0.1f, 12f, 5f)));
            SoundGraphNode bend = g.Times("Bend", note["X"], 2f), wobble = g.Times("Wobble", vibrato["Out"], g.Knob("VibratoDepth", "Pitch", 0f, 1f, 0.05f, ParamUnit.Semitones));
            SoundGraphNode pitch = g.Add("Pitch", note["Pitch"], g.Add("Moved", bend, wobble));

            SoundGraphNode saw = g.Node("Oscillator", "First", ("Shape", Saw), ("Pitch", pitch));
            SoundGraphNode pulse = g.Node("Oscillator", "Second", ("Shape", Pulse), ("Pitch", pitch), ("Detune", g.Knob("Detune", "Oscillators", -24f, 24f, 0.07f, ParamUnit.Semitones)), ("Width", g.Percent("Width", "Oscillators", 0.35f)));
            SoundGraphNode both = g.Node("Crossfade", "Balance Of Both", ("A", saw), ("B", pulse), ("Mix", g.Percent("Balance", "Oscillators", 0.4f)));
            SoundGraphNode mix = g.Node("Mix", "Sum", ("A", both), ("B", g.Node("PlainNoise", "Breath")), ("LevelB", g.Percent("Noise", "Oscillators", 0.02f)));

            SoundGraphNode opening = g.Node("Adsr", "Opening", ("Attack", 0.003f), ("Decay", g.Seconds("FilterDecay", "Filter", 0.02f, 5f, 0.5f)), ("Sustain", g.Percent("FilterSustain", "Filter", 0.3f)), ("Release", 0.4f));
            SoundGraphNode byEnvelope = g.Times("By Envelope", opening, g.Knob("FilterEnvelope", "Filter", -4f, 6f, 2.5f, ParamUnit.Octaves));
            SoundGraphNode byKey = g.Times("By Key", g.Scale("Key", note["Pitch"], 60f, 72f, 0f, 1f), g.Percent("KeyFollow", "Filter", 0.4f));
            SoundGraphNode moves = g.Add("Moves", g.Add("Envelope And Key", byEnvelope, byKey), g.Times("By Y", note["Y"], 2f));
            SoundGraphNode filter = g.Node("PlainLadder", "Filter", ("In", mix), ("Cutoff", g.Octaves("Cutoff Moved", g.Hertz("Cutoff", "Filter", 40f, 12000f, 700f, true), moves)), ("Resonance", g.Percent("Resonance", "Filter", 0.25f, true)));

            SoundGraphNode level = g.Node("Adsr", "Level", ("Attack", g.Seconds("Attack", "Level", 0.001f, 5f, 0.005f)), ("Decay", g.Seconds("Decay", "Level", 0.01f, 5f, 0.4f)),
                ("Sustain", g.Percent("Sustain", "Level", 0.7f)), ("Release", g.Seconds("Release", "Level", 0.01f, 8f, 0.25f)));
            SoundGraphNode amp = g.Node("Amp", "Amp", ("In", g.Node("DcBlock", "Clean", ("In", filter))), ("Gain", g.Times("Loudness", level, note["Velocity"])));
            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", amp), ("Level", 1.3f));
            SoundGraphNode chorus = g.Node("Chorus", "Chorus", ("Left", voices["Left"]), ("Right", voices["Right"]), ("Mix", g.Percent("Chorus Mix", "Output", 0.2f)));
            return g.Out(chorus["Left"], chorus["Right"]);
        }

        /// <summary>A setting of the semi-modular instrument as a graph: three chains, one moved by another at audio rate, effects at the end.</summary>
        static SoundGraphModel ModularVoice()
        {
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            SoundGraphNode slow = g.Node("Modulator", "Slow", ("Shape", Smooth), ("Rate", g.Hertz("Pace", "Motion", 0.02f, 8f, 0.25f)));
            SoundGraphNode motion = g.Node("Envelope", "Motion Shape", ("Name", "Motion"), ("Points", "0 0; 0.8 1 0.3; 2.5 0.35 hold; 1 0"));
            SoundGraphNode moved = g.Times("Slowly", slow, g.Percent("Wander", "Motion", 0.3f));
            SoundGraphNode morph = g.Node("Clamp", "Morph Held", ("In", g.Add("Morph Moved", g.Percent("Morph", "Sources", 0.25f, true), g.Add("Morph Moves", moved, g.Times("Morph By Y", note["Y"], 0.4f)))));

            SoundGraphNode pitch = g.Add("Pitch", note["Pitch"], g.Times("Bend", note["X"], 2f));
            SoundGraphNode a = g.Node("Wave", "A", ("Table", "Vowels"), ("Pitch", pitch), ("Position", morph), ("Unison", 1f), ("Detune", 9f));
            SoundGraphNode cross = g.Times("Cross Shaped", motion, g.Percent("Cross", "Sources", 0.25f));
            SoundGraphNode b = g.Node("Fm", "B", ("Table", "Basics"), ("ModulatorTable", "Basics"), ("Ratio", 2f), ("Index", g.Times("Index Shaped", motion, g.Knob("Index", "Sources", 0f, 8f, 2f))), ("Pitch", pitch), ("Transpose", 12f),
                ("Mod", a["Out"]), ("ModAmount", cross));
            SoundGraphNode c = g.Node("Noise", "C", ("Kind", 1f), ("Density", 900f));

            SoundGraphNode cutoff = g.Octaves("Cutoff Moved", g.Hertz("Cutoff", "Filter", 80f, 12000f, 1200f, true), g.Add("Cutoff Moves", g.Times("Cutoff By Motion", motion, g.Knob("Sweep", "Filter", -3f, 4f, 1.5f, ParamUnit.Octaves)), g.Times("Cutoff By Y", note["Y"], 1.5f)));
            SoundGraphNode a1 = g.Node("LoopFilter", "A1", ("In", a), ("Cutoff", cutoff), ("Feedback", 0.5f), ("Amount", 0.25f));
            SoundGraphNode b1 = g.Node("TableShaper", "B1", ("In", b), ("Table", "Fold"), ("Drive", g.Knob("Drive", "Filter", 0f, 24f, 6f, ParamUnit.Decibels)), ("Position", morph));
            SoundGraphNode b2 = g.Node("Filter", "B2", ("In", b1), ("Cutoff", cutoff));
            SoundGraphNode c1 = g.Node("Comb", "C1", ("In", c), ("Feedback", 0.93f), ("Damping", 5000f), ("Mix", 1f));

            SoundGraphNode level = g.Node("Envelope", "Level Shape", ("Name", "Level"), ("Points", "0 0; 0.03 1; 0.6 0.7 hold; 0.9 0 -0.3"));
            SoundGraphNode loud = g.Times("Loudness", level, g.Scale("Touch", note["Velocity"], 0f, 1f, 0.25f, 1f));
            SoundGraphNode left = g.Node("Mix", "Sum Left", ("A", a1), ("B", b2), ("C", c1), ("LevelA", 0.6f), ("LevelB", 0.25f), ("LevelC", g.Percent("Air", "Sources", 0.15f)));
            SoundGraphNode right = g.Node("Mix", "Sum Right", ("A", a1), ("B", b2), ("C", c1), ("LevelA", 0.35f), ("LevelB", 0.5f), ("LevelC", 0.1f));
            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", g.Node("Amp", "Amp Left", ("In", left), ("Gain", loud))), ("Right", g.Node("Amp", "Amp Right", ("In", right), ("Gain", loud))), ("Level", 1.6f));

            SoundGraphNode space = g.Percent("Space", "Output", 0.3f);
            SoundGraphNode phaser = g.Node("Phaser", "O1", ("Left", voices["Left"]), ("Right", voices["Right"]), ("Mix", 0.25f), ("Rate", 0.12f));
            SoundGraphNode echoes = g.Node("Echoes", "O2", ("Left", phaser["Left"]), ("Right", phaser["Right"]), ("Mix", g.Times("Echo Mix", space, 0.6f)), ("CountIn", 1f), ("Time", 0.75f));
            SoundGraphNode plate = g.Node("Plate", "O3", ("Left", echoes["Left"]), ("Right", echoes["Right"]), ("Mix", space), ("Decay", 3.5f));
            return g.Out(plate["Left"], plate["Right"]);
        }

        /// <summary>Two operators whose index follows the finger: a strike decides how bright a note begins, its Y how bright it is held.</summary>
        static SoundGraphModel TouchFm()
        {
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            SoundGraphNode bite = g.Node("Adsr", "Bite Shape", ("Attack", 0.002f), ("Decay", g.Seconds("BiteDecay", "Colour", 0.02f, 4f, 0.45f)), ("Sustain", g.Percent("Hold", "Colour", 0.4f)), ("Release", 0.3f));
            // Struck harder it is brighter, by more than it is louder.
            SoundGraphNode struck = g.Times("Struck", bite, g.Node("Curve", "Harder", ("In", note["Velocity"]), ("Bend", 0.35f)));
            SoundGraphNode index = g.Add("Index Moved", g.Times("By Strike", struck, g.Knob("Index", "Colour", 0f, 10f, 3.5f, perNote: true)), g.Times("By Y", note["Y"], g.Knob("Reach", "Colour", 0f, 8f, 4f)));
            // High notes have less room above them.
            SoundGraphNode room = g.Octaves("Room", 1f, g.Scale("Height", note["Pitch"], 60f, 96f, 0f, -1.5f));
            SoundGraphNode held = g.Node("Clamp", "Index Held", ("In", g.Times("Index In Its Room", index, room)), ("Max", 10f));
            SoundGraphNode ratio = g.Node("Quantise", "Ratio In Steps", ("In", g.Knob("Ratio", "Colour", 0.25f, 12f, 2f)), ("Step", 0.25f));
            SoundGraphNode pitch = g.Add("Pitch", note["Pitch"], g.Times("Bend", note["X"], 2f));
            SoundGraphNode operators = g.Node("Fm", "Operators", ("Table", "Basics"), ("ModulatorTable", "Basics"), ("Pitch", pitch), ("Ratio", ratio), ("Index", held));
            SoundGraphNode body = g.Node("Oscillator", "Body", ("Shape", SineWave), ("Pitch", pitch));
            SoundGraphNode mix = g.Node("Mix", "Sum", ("A", operators), ("B", body), ("LevelA", 0.7f), ("LevelB", g.Percent("Weight", "Level", 0.25f)));

            SoundGraphNode level = g.Node("Adsr", "Level", ("Attack", g.Seconds("Attack", "Level", 0.001f, 3f, 0.003f)), ("Decay", g.Seconds("Decay", "Level", 0.05f, 10f, 1.8f)),
                ("Sustain", g.Percent("Sustain", "Level", 0.45f)), ("Release", g.Seconds("Release", "Level", 0.02f, 6f, 0.5f)));
            SoundGraphNode amp = g.Node("Amp", "Amp", ("In", mix), ("Gain", g.Times("Loudness", level, note["Velocity"])));
            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", amp), ("Level", 1f), ("Pan", g.Times("Spread", note["Random"], 0.35f)));
            SoundGraphNode chorus = g.Node("Chorus", "Chorus", ("Left", voices["Left"]), ("Right", voices["Right"]), ("Mix", g.Percent("Shimmer", "Output", 0.25f)), ("Rate", 0.6f));
            SoundGraphNode plate = g.Node("Plate", "Room Around", ("Left", chorus["Left"]), ("Right", chorus["Right"]), ("Mix", g.Percent("Space", "Output", 0.15f)), ("Decay", 2f));
            return g.Out(plate["Left"], plate["Right"]);
        }

        /// <summary>
        /// A string: a burst of noise goes round a loop one cycle long, and a filter in it takes the
        /// high part away faster. The filter is late by a part of the cycle, which the loop is
        /// shortened by, so that the string is in tune.
        /// </summary>
        static SoundGraphModel PluckedLoop()
        {
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            SoundGraphNode pitch = g.Add("Pitch", note["Pitch"], g.Times("Bend", note["X"], 2f));

            // The pluck.
            SoundGraphNode burst = g.Node("Envelope", "Burst", ("Points", "0 0; 0.001 1; 0.012 0 -0.3"));
            SoundGraphNode hard = g.Octaves("Hardness", g.Hertz("Finger", "Pluck", 200f, 12000f, 2200f, true), g.Scale("By Strike", note["Velocity"], 0f, 1f, -1.5f, 1f));
            SoundGraphNode finger = g.Node("PlainFilter", "Finger Filter", ("In", g.Node("PlainNoise", "Noise")), ("Cutoff", hard));
            SoundGraphNode pluck = g.Node("Amp", "Pluck", ("In", finger), ("Gain", g.Times("Pluck Level", g.Times("Pluck Shape", burst, note["Velocity"]), 4f)));

            // The loop: its loss is so many decibels a second, whatever the note.
            SoundGraphNode bright = g.Knob("Brightness", "String", 1f, 6f, 4f, ParamUnit.Octaves, perNote: true);
            SoundGraphNode open = g.Add("Open", bright, g.Times("By Y", note["Y"], 1.5f));
            SoundGraphNode late = g.Octaves("Lateness", 4f, g.Times("Less When Open", open, -1f));
            SoundGraphNode round = g.Octaves("Once Round", 0.0022727f, g.Scale("Octaves Below 69", pitch, 69f, 57f, 0f, 1f));
            SoundGraphNode hand = g.Node("Adsr", "Hand", ("Attack", 0.001f), ("Decay", 0.01f), ("Sustain", 1f), ("Release", 0.04f));
            SoundGraphNode damped = g.Scale("Loss Now", hand, 1f, 0f, g.Knob("Loss", "String", 3f, 200f, 14f, ParamUnit.Decibels, ParamTaper.Exponential), g.Knob("Damping", "String", 10f, 600f, 180f, ParamUnit.Decibels, ParamTaper.Exponential));
            SoundGraphNode gain = g.Node("Decibels", "Kept", ("In", g.Times("Lost", g.Times("Loss In A Round", damped, round), -1f)));
            SoundGraphNode loop = g.Node("Feedback", "Loop", ("Tuned", 1f), ("Pitch", g.Add("Pitch Made Up", pitch, late)), ("Gain", gain));
            SoundGraphNode filter = g.Node("PlainFilter", "Filter In The Loop", ("In", loop), ("Cutoff", g.Octaves("Cutoff", g.Node("PitchToHz", "Hertz", ("Pitch", pitch)), open)));
            SoundGraphNode str = g.Node("Mix", "String", ("A", pluck), ("B", filter));
            g.Give(loop, "In", str);

            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", str), ("Level", 1.4f), ("Pan", g.Scale("Place", note["Pitch"], 36f, 96f, -0.5f, 0.5f)), ("Tail", 3f));
            SoundGraphNode body = g.Node("Bodies", "Body", ("Left", voices["Left"]), ("Right", voices["Right"]), ("Shape", 2f), ("Size", g.Hertz("BodySize", "Body", 60f, 600f, 150f)), ("Decay", 0.25f), ("Brightness", 0.4f), ("Mix", g.Percent("BodyMix", "Body", 0.3f)));
            SoundGraphNode plate = g.Node("Plate", "Room", ("Left", body["Left"]), ("Right", body["Right"]), ("Mix", g.Percent("Space", "Body", 0.12f)), ("Decay", 1.8f));
            return g.Out(plate["Left"], plate["Right"]);
        }

        /// <summary>A strike folded before it reaches the body: a soft one rings the body alone, a hard one gives it more to ring with.</summary>
        static SoundGraphModel StruckBody()
        {
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            SoundGraphNode pitch = g.Add("Pitch", note["Pitch"], g.Times("Bend", note["X"], 2f));
            SoundGraphNode strike = g.Node("Adsr", "Strike Shape", ("Gate", note["Gate"]), ("Attack", 0.001f), ("Decay", g.Seconds("Mallet", "Strike", 0.002f, 0.2f, 0.02f)), ("Sustain", 0f), ("Release", 0.01f));
            SoundGraphNode knock = g.Node("Oscillator", "Knock", ("Shape", SineWave), ("Pitch", pitch));
            SoundGraphNode grit = g.Node("Mix", "Knock And Grit", ("A", knock), ("B", g.Node("PlainNoise", "Grit")), ("LevelB", g.Percent("GritLevel", "Strike", 0.25f)));
            SoundGraphNode hit = g.Node("Amp", "Strike", ("In", grit), ("Gain", g.Times("Strike Level", strike, note["Velocity"])));
            SoundGraphNode fold = g.Node("Shaper", "Fold", ("In", hit), ("Mode", 1f), ("Drive", g.Times("Drive Struck", g.Knob("Drive", "Strike", 0f, 30f, 14f, ParamUnit.Decibels, perNote: true), note["Velocity"])));

            SoundGraphNode held = g.Node("Adsr", "Hand", ("Attack", 0.001f), ("Decay", 0.01f), ("Sustain", 1f), ("Release", 0.15f));
            // Up on the key it is left to ring, down it is damped.
            SoundGraphNode decay = g.Octaves("Decay By Y", g.Scale("Decay Now", held, 0f, 1f, g.Seconds("Damped", "Body", 0.05f, 4f, 0.5f), g.Seconds("Decay", "Body", 0.1f, 8f, 2.5f)), g.Times("Left To Ring", note["Y"], 2f));
            SoundGraphNode bright = g.Node("Clamp", "Brightness Held", ("In", g.Add("Brightness Moved", g.Percent("Brightness", "Body", 0.45f, true), g.Times("By Y", note["Y"], 0.4f))));
            SoundGraphNode body = g.Node("Bodies", "Body", ("Left", fold), ("Shape", 1f), ("Size", g.Node("PitchToHz", "Hertz", ("Pitch", pitch))), ("Decay", decay), ("Brightness", bright), ("Spread", g.Percent("Spread", "Body", 0.35f)), ("Mix", 0.92f));
            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", body["Left"]), ("Right", body["Right"]), ("Level", 0.7f), ("Tail", 4f));
            SoundGraphNode plate = g.Node("Plate", "Room", ("Left", voices["Left"]), ("Right", voices["Right"]), ("Mix", g.Percent("Space", "Output", 0.18f)), ("Decay", 2.4f));
            return g.Out(plate["Left"], plate["Right"]);
        }

        /// <summary>Three chains in a ring: each moves the next at audio rate, and the last the first, through a Feedback.</summary>
        static SoundGraphModel CrossedChains()
        {
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            SoundGraphNode pitch = g.Add("Pitch", note["Pitch"], g.Times("Bend", note["X"], 2f));
            SoundGraphNode detune = g.Knob("Detune", "Chains", 0f, 1f, 0.12f, ParamUnit.Semitones);
            SoundGraphNode pitchB = g.Add("Pitch B", g.Add("B Above", pitch, detune), g.Knob("IntervalB", "Chains", -24f, 24f, 7f, ParamUnit.Semitones));
            SoundGraphNode pitchC = g.Add("Pitch C", g.Add("C Below", pitch, g.Times("Other Way", detune, -1f)), g.Knob("IntervalC", "Chains", -24f, 24f, -12f, ParamUnit.Semitones));

            SoundGraphNode swell = g.Node("Envelope", "Swell Shape", ("Name", "Swell"), ("Points", "0 0; 1.2 1 0.2; 3 0.5 hold; 1.5 0"));
            SoundGraphNode cross = g.Node("Clamp", "Cross Held", ("In", g.Add("Cross Moved", g.Times("Cross Swelling", swell, g.Percent("Cross", "Chains", 0.35f, true)), g.Times("Cross By Y", note["Y"], 0.3f))));
            SoundGraphNode back = g.Node("Feedback", "Round Again", ("Time", 0.003f), ("Gain", 0.8f), ("Longest", 0.05f));
            SoundGraphNode a = g.Node("Wave", "A", ("Table", "Drawbars"), ("Position", 0.3f), ("Pitch", pitch), ("Mod", back["Out"]), ("ModPitch", pitchC), ("ModAmount", g.Times("Last To First", cross, g.Percent("Ring", "Chains", 0.4f))));
            SoundGraphNode b = g.Node("Wave", "B", ("Table", "Hollow"), ("Position", 0.4f), ("Pitch", pitchB), ("Mod", a["Out"]), ("ModPitch", pitch), ("ModAmount", cross));
            SoundGraphNode c = g.Node("Wave", "C", ("Table", "Basics"), ("Position", 0.2f), ("Pitch", pitchC), ("Mod", b["Out"]), ("ModPitch", pitchB), ("ModAmount", cross));
            g.Give(back, "In", c);

            SoundGraphNode cutoff = g.Hertz("Cutoff", "Filters", 100f, 12000f, 1800f, true), sweep = g.Knob("Sweep", "Filters", 0f, 3f, 1.2f, ParamUnit.Octaves);
            SoundGraphNode resonance = g.Percent("Resonance", "Filters", 0.3f, true);
            SoundGraphNode Filter(string name, SoundGraphNode sound, float rate)
            {
                SoundGraphNode slow = g.Node("Modulator", "Slow " + name, ("Shape", Smooth), ("Rate", rate));
                return g.Node("PlainFilter", "Filter " + name, ("In", sound), ("Cutoff", g.Octaves("Cutoff " + name, cutoff, g.Times("Sweep " + name, slow, sweep))), ("Resonance", resonance));
            }
            SoundGraphNode fa = Filter("A", a, 0.21f), fb = Filter("B", b, 0.34f), fc = Filter("C", c, 0.13f);

            SoundGraphNode level = g.Node("Adsr", "Level", ("Attack", g.Seconds("Attack", "Level", 0.001f, 8f, 0.4f)), ("Decay", 1.5f), ("Sustain", 0.8f), ("Release", g.Seconds("Release", "Level", 0.02f, 10f, 1.4f)));
            SoundGraphNode loud = g.Times("Loudness", level, g.Scale("Touch", note["Velocity"], 0f, 1f, 0.2f, 1f));
            SoundGraphNode left = g.Node("Mix", "Sum Left", ("A", fa), ("B", fb), ("C", fc), ("LevelA", 0.75f), ("LevelB", 0.15f), ("LevelC", 0.5f));
            SoundGraphNode right = g.Node("Mix", "Sum Right", ("A", fa), ("B", fb), ("C", fc), ("LevelA", 0.15f), ("LevelB", 0.75f), ("LevelC", 0.5f));
            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", g.Node("Amp", "Amp Left", ("In", left), ("Gain", loud))), ("Right", g.Node("Amp", "Amp Right", ("In", right), ("Gain", loud))), ("Level", 0.6f));
            SoundGraphNode plate = g.Node("Plate", "Room", ("Left", voices["Left"]), ("Right", voices["Right"]), ("Mix", g.Percent("Space", "Output", 0.25f)), ("Decay", 4f));
            return g.Out(plate["Left"], plate["Right"]);
        }

        /// <summary>A held note plays a rhythm: two patterns of steps start the envelopes of a tone and of a noise, a third moves the pitch.</summary>
        static SoundGraphModel StepGates()
        {
            const float Eighth = 5f, Sixteenth = 6f;
            var g = new Sketch();
            SoundGraphNode note = g.Node("Note", "Note");
            // Each note begins its patterns again.
            SoundGraphNode beat = g.Node("Modulator", "Tone Steps", ("Kind", Steps), ("Sync", 1f), ("Division", Sixteenth), ("Reset", note["Gate"]), ("Steps", "1 -1 -1 0.6 -1 -1 0.8 -1 1 -1 0.4 -1 0.7 -1 -1 0.5"));
            SoundGraphNode ticks = g.Node("Modulator", "Noise Steps", ("Kind", Steps), ("Sync", 1f), ("Division", Sixteenth), ("Reset", note["Gate"]), ("Steps", "-1 -1 0.7 -1 1 -1 0.3 -1 0.5 -1 0.8 -1"));
            SoundGraphNode tune = g.Node("Modulator", "Pitch Steps", ("Kind", Steps), ("Sync", 1f), ("Division", Eighth), ("Reset", note["Gate"]), ("Steps", "0 0 0.583333 0 1 0 0.833333 0.25"));
            SoundGraphNode leap = g.Node("Quantise", "Leap", ("In", g.Times("Leap Scaled", tune, g.Knob("Leap Range", "Tone", 0f, 24f, 12f, ParamUnit.Semitones))));
            SoundGraphNode pitch = g.Add("Pitch", g.Add("Pitch Bent", note["Pitch"], g.Times("Bend", note["X"], 2f)), leap);

            // The key lets the steps start their envelopes: without it a step could always sound, and the note would not end.
            SoundGraphNode key = g.Node("Adsr", "Key", ("Attack", 0.001f), ("Decay", 0.01f), ("Sustain", 1f), ("Release", 0.12f));
            SoundGraphNode toneGate = g.Node("Compare", "Tone Gate", ("A", g.Times("Tone While Held", beat["Out"], key))), tickGate = g.Node("Compare", "Tick Gate", ("A", g.Times("Tick While Held", ticks["Out"], key)));
            // How hard a step is, kept while its envelope falls.
            SoundGraphNode hard = g.Node("SampleAndHold", "Accent", ("In", beat["Out"]), ("Trigger", toneGate)), soft = g.Node("SampleAndHold", "Tick Accent", ("In", ticks["Out"]), ("Trigger", tickGate));
            SoundGraphNode length = g.Seconds("Length", "Tone", 0.02f, 0.6f, 0.16f);
            SoundGraphNode tone = g.Node("Adsr", "Tone Shape", ("Gate", toneGate), ("Attack", 0.002f), ("Decay", length), ("Sustain", 0f), ("Release", length));
            SoundGraphNode tick = g.Node("Adsr", "Tick Shape", ("Gate", tickGate), ("Attack", 0.001f), ("Decay", g.Seconds("TickLength", "Ticks", 0.005f, 0.3f, 0.04f)), ("Sustain", 0f), ("Release", 0.03f));
            SoundGraphNode toneLevel = g.Times("Tone Level", tone, hard), tickLevel = g.Times("Tick Level", tick, soft);

            SoundGraphNode wave = g.Node("Wave", "Tone", ("Table", "Pulse Width"), ("Position", g.Percent("Shape", "Tone", 0.3f)), ("Pitch", pitch));
            SoundGraphNode open = g.Add("Open", g.Times("By Step", toneLevel, g.Knob("Sweep", "Tone", 0f, 6f, 3f, ParamUnit.Octaves)), g.Times("By Y", note["Y"], 2f));
            SoundGraphNode filter = g.Node("PlainLadder", "Tone Filter", ("In", wave), ("Cutoff", g.Octaves("Cutoff Moved", g.Hertz("Cutoff", "Tone", 60f, 8000f, 400f, true), open)), ("Resonance", g.Percent("Resonance", "Tone", 0.45f, true)));
            SoundGraphNode hiss = g.Node("PlainFilter", "Tick Filter", ("In", g.Node("PlainNoise", "Noise")), ("Response", HighPass), ("Cutoff", g.Hertz("TickTone", "Ticks", 500f, 12000f, 6000f)), ("Resonance", 0.3f));
            SoundGraphNode left = g.Node("Mix", "Sum Left", ("A", g.Node("Amp", "Tone Amp", ("In", filter), ("Gain", toneLevel))), ("B", g.Node("Amp", "Tick Amp", ("In", hiss), ("Gain", tickLevel))), ("LevelA", 3f), ("LevelB", g.Percent("Ticks", "Ticks", 0.3f)));

            SoundGraphNode amp = g.Node("Amp", "Amp", ("In", left), ("Gain", g.Times("Loudness", key, note["Velocity"])));
            SoundGraphNode voices = g.Node("VoiceMix", "Voices", ("Left", amp), ("Level", 1.7f), ("Pan", g.Times("Spread", note["Random"], 0.3f)));
            SoundGraphNode echoes = g.Node("Echoes", "Echoes", ("Left", voices["Left"]), ("Right", voices["Right"]), ("CountIn", 1f), ("Time", 0.75f), ("Feedback", 0.4f), ("Mix", g.Percent("Echo", "Output", 0.25f)));
            return g.Out(echoes["Left"], echoes["Right"]);
        }
    }
}
