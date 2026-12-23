using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Editor
{
    /// <summary>
    /// The tooltips of one node: what it does (shown on the header), and what
    /// each port and option is for. Names are those of the signature, so a
    /// renamed port loses its text and <c>ControlNodeTooltipTests</c> fails.
    /// A name ending in <c>#</c> stands for a numbered port (<c>In #</c> is
    /// <c>In 0</c>, <c>In 1</c>, ...) and <c>*</c> for any other name.
    /// </summary>
    public sealed class ControlNodeDoc
    {
        private readonly Dictionary<string, string> _inputs = new();
        private readonly Dictionary<string, string> _outputs = new();
        private readonly Dictionary<string, string> _options = new();

        public ControlNodeDoc(string summary)
        {
            Summary = summary;
        }

        /// <summary>What the node does: the tooltip of its header.</summary>
        public string Summary { get; }

        public ControlNodeDoc In(string name, string text)
        {
            _inputs[name] = text;
            return this;
        }

        public ControlNodeDoc Out(string name, string text)
        {
            _outputs[name] = text;
            return this;
        }

        public ControlNodeDoc Option(string name, string text)
        {
            _options[name] = text;
            return this;
        }

        public string Input(string name) => Find(_inputs, name);
        public string Output(string name) => Find(_outputs, name);
        public string OptionText(string name) => Find(_options, name);

        private static string Find(Dictionary<string, string> table, string name)
        {
            if (table.TryGetValue(name, out string text))
                return text;
            int end = name.Length;
            while (end > 0 && char.IsDigit(name[end - 1]))
                end--;
            if (end < name.Length && table.TryGetValue(name.Substring(0, end) + "#", out text))
                return text;
            return table.TryGetValue("*", out text) ? text : null;
        }
    }

    /// <summary>
    /// Tooltip text for every operation node, by opcode, and the wording
    /// shared by all nodes. Documentation only: nothing here changes what a
    /// graph compiles to. Keep it in step with <c>Manual.md</c> §4.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlNodeDocs
    {
        public const string TypeOption =
            "The value type this node works on. Changing it changes the types of the ports.";

        public const string ArithmeticTypeOption =
            "The value type this node works on: Float, Vector2, Vector3 or Color. Rotations are not supported. " +
            "Changing it changes the types of the ports.";

        public const string CountOption = "The number of numbered ports, 1 to 16.";

        public const string CombineOption =
            "What happens when several sources provide this signal in one frame.\n" +
            "Blend: the average, weighted by each source's weight (clips crossfade).\n" +
            "Max: the largest value, per component.\n" +
            "Sum: the values added together.\n" +
            "Last: the value of the source that wrote last. Use it for positions and states, which do not mix.\n" +
            "For events, every source's events are kept in time order whatever the rule.";

        public const string KindOption =
            "Continuous: a value that exists on every frame (a level, a position).\n" +
            "Event: moments in time, each with a value (a hit and its strength).";

        public const string Curves =
            "Linear: a straight line.\n" +
            "Ease In: starts slowly, ends fast.\n" +
            "Ease Out: starts fast, ends slowly.\n" +
            "Ease In Out: slow at both ends.\n" +
            "Exponential: stays low, then rises steeply; when falling, drops fast and trails off.";

        private static readonly Dictionary<ControlOpcode, ControlNodeDoc> Docs = Build();

        /// <summary>The documentation of an operation, or null when it has none.</summary>
        public static ControlNodeDoc For(ControlOpcode opcode) =>
            Docs.TryGetValue(opcode, out ControlNodeDoc doc) ? doc : null;

        /// <summary>
        /// A port's tooltip: what it is for, then its kind and type. Graph
        /// Toolkit shows the type by itself only on ports without a tooltip.
        /// </summary>
        public static string Port(string text, ControlSignalKind kind, int valueType, bool input, bool required = false)
        {
            string type = ControlValueTypes.NameOf(valueType);
            string line;
            if (kind == ControlSignalKind.Event)
                line = !input ? $"Output: {type} events."
                    : required ? $"Input: {type} events. Must be connected."
                    : $"Input: {type} events. May be left unconnected.";
            else
                line = !input ? $"Output: continuous {type}."
                    : required ? $"Input: continuous {type}. Must be connected."
                    : $"Input: continuous {type}. While nothing is connected, the value set on the port is used.";
            return string.IsNullOrEmpty(text) ? line : text + "\n\n" + line;
        }

        private static Dictionary<ControlOpcode, ControlNodeDoc> Build()
        {
            var docs = new Dictionary<ControlOpcode, ControlNodeDoc>();
            ControlNodeDoc Add(ControlOpcode opcode, string summary)
            {
                var doc = new ControlNodeDoc(summary);
                docs.Add(opcode, doc);
                return doc;
            }

            const string memory =
                "\n\nThis node has memory. After a seek, a loop or a change of direction it starts again from the input.";
            const string stateless =
                "\n\nThis node has no memory: the output depends only on this frame's inputs, " +
                "so it is the same when playing, scrubbing or after a seek.";
            const string eventsForward =
                "\n\nEvents fire only while time moves forward: none on a seek, while scrubbing backwards or while paused.";

            // ---- Constants ------------------------------------------------------

            Add(ControlOpcode.Constant, "A fixed value, set on the node.")
                .Option("Value", "The value the node outputs.")
                .Option("Euler", "The rotation as Euler angles in degrees, applied in Unity's order (Z, then X, then Y).")
                .Out("Value", "The fixed value.");

            // ---- Math -----------------------------------------------------------

            Add(ControlOpcode.Add, "Adds A and B, component by component.")
                .Option("Type", ArithmeticTypeOption)
                .In("A", "The first value.")
                .In("B", "The value added to A.")
                .Out("Out", "A + B.");
            Add(ControlOpcode.Subtract, "Subtracts B from A, component by component.")
                .Option("Type", ArithmeticTypeOption)
                .In("A", "The value subtracted from.")
                .In("B", "The value taken away.")
                .Out("Out", "A − B.");
            Add(ControlOpcode.Multiply, "Multiplies A by B, component by component. To multiply a vector or colour by one number, use Scale.")
                .Option("Type", ArithmeticTypeOption)
                .In("A", "The first value.")
                .In("B", "The value A is multiplied by.")
                .Out("Out", "A × B.");
            Add(ControlOpcode.Divide, "Divides A by B, component by component.")
                .Option("Type", ArithmeticTypeOption)
                .Option("Fallback", "The result for a component whose B is exactly 0.")
                .In("A", "The value divided.")
                .In("B", "The value A is divided by.")
                .Out("Out", "A ÷ B, or Fallback where B is 0.");
            Add(ControlOpcode.Scale, "Multiplies a value of any arithmetic type by one number.")
                .Option("Type", ArithmeticTypeOption)
                .In("In", "The value to scale.")
                .In("Scale", "The factor every component is multiplied by.")
                .Out("Out", "In × Scale.");
            Add(ControlOpcode.Min, "The smaller of A and B, component by component.")
                .Option("Type", ArithmeticTypeOption)
                .In("A", "The first value.")
                .In("B", "The second value.")
                .Out("Out", "The smaller value of each component.");
            Add(ControlOpcode.Max, "The larger of A and B, component by component.")
                .Option("Type", ArithmeticTypeOption)
                .In("A", "The first value.")
                .In("B", "The second value.")
                .Out("Out", "The larger value of each component.");
            Add(ControlOpcode.Clamp, "Keeps In between Min and Max, component by component.")
                .Option("Type", ArithmeticTypeOption)
                .In("In", "The value to limit.")
                .In("Min", "The lowest value let through.")
                .In("Max", "The highest value let through.")
                .Out("Out", "In, limited to Min..Max.");
            Add(ControlOpcode.Remap,
                    "Moves In from the range In Min..In Max to the range Out Min..Out Max along a straight line, component by component.\n\n" +
                    "The result is not clamped: an input outside its range gives an output outside its range. Follow with Clamp to limit it.")
                .Option("Type", ArithmeticTypeOption)
                .In("In", "The value to remap.")
                .In("In Min", "The input value that maps to Out Min.")
                .In("In Max", "The input value that maps to Out Max. If it equals In Min, the output is Out Min.")
                .In("Out Min", "The output for an input of In Min.")
                .In("Out Max", "The output for an input of In Max.")
                .Out("Out", "The remapped value.");
            Add(ControlOpcode.Lerp,
                    "Blends from A to B by T. Works on every type; rotations blend along the shortest arc.")
                .In("A", "The value at T = 0.")
                .In("B", "The value at T = 1.")
                .In("T", "The blend, clamped to 0..1: 0 gives A, 1 gives B.")
                .Out("Out", "The blend of A and B.");
            Add(ControlOpcode.Select, "Outputs A or B, chosen by Selector.")
                .Option("Threshold", "B is chosen when Selector is at or above this value.")
                .In("A", "The value output while Selector is below Threshold.")
                .In("B", "The value output while Selector is at or above Threshold.")
                .In("Selector", "Chooses between A and B. Connect a 0/1 signal such as Threshold, Toggle or an XAS Active output.")
                .Out("Out", "A or B. The switch is instant; follow with Smooth for a crossfade.");
            Add(ControlOpcode.Split, "Splits a vector or colour into one float per component.")
                .Option("Type", "The type to split: Vector2, Vector3, Quaternion or Color. Float has nothing to split.")
                .In("In", "The value to split.")
                .Out("*", "One component of In: X, Y, Z (and W) of a vector or rotation, or R, G, B, A of a colour.");
            Add(ControlOpcode.Compose, "Builds a vector or colour from one float per component.")
                .Option("Type", "The type to build: Vector2, Vector3, Quaternion or Color.")
                .In("*", "One component of the result: X, Y, Z (and W) of a vector or rotation, or R, G, B, A of a colour.")
                .Out("Out", "The value built from the components.");

            // ---- Routing --------------------------------------------------------

            Add(ControlOpcode.SwitchN, "Sends In to one of several outputs, chosen by Index." + memory)
                .Option("Count", "The number of outputs, 1 to 16.")
                .Option("Rest", "What the outputs that are not chosen give.\nHold: the last value each one received.\nDefault: the type's default (0, black, no rotation).")
                .In("In", "The value to send.")
                .In("Index", "The output that receives In: rounded to a whole number and limited to 0..Count − 1.")
                .Out("Out #", "In while Index selects this output; otherwise as set by Rest.");
            Add(ControlOpcode.SelectN, "Outputs one of several inputs, chosen by Index. Use it as a lookup table: a section number in, a colour out.")
                .Option("Count", "The number of inputs, 1 to 16.")
                .In("In #", "The value output while Index selects this input.")
                .In("Index", "The input to output: rounded to a whole number and limited to 0..Count − 1.")
                .Out("Out", "The chosen input. The switch is instant.");

            // ---- Filters --------------------------------------------------------

            Add(ControlOpcode.Smooth, "Eases toward the input, removing fast changes. The same at any frame rate." + memory)
                .Option("Type", ArithmeticTypeOption)
                .Option("Time", "Seconds to cover about two thirds of the distance to the input. 0 follows the input exactly.")
                .In("In", "The value to follow.")
                .Out("Out", "The smoothed value. It lags the input: for smoothing without lag on an XAS 2 file, use XAS Window.");
            Add(ControlOpcode.AttackRelease, "Follows the input with one speed for rising values and another for falling ones: fast up and slow down for a level meter." + memory)
                .Option("Type", ArithmeticTypeOption)
                .Option("Attack", "Seconds to cover about two thirds of the distance while the input is above the output. 0 rises at once.")
                .Option("Release", "Seconds to cover about two thirds of the distance while the input is below the output. 0 falls at once.")
                .In("In", "The value to follow.")
                .Out("Out", "The followed value.");
            Add(ControlOpcode.Slew, "Limits how fast the output can change, so a jump in the input becomes a ramp." + memory)
                .Option("Type", ArithmeticTypeOption)
                .Option("Rate", "The largest change per second, for each component.")
                .In("In", "The value to follow.")
                .Out("Out", "The input, changing no faster than Rate.");
            Add(ControlOpcode.Delay, "The input as it was a moment ago." + memory)
                .Option("Delay", "How far back to read, in seconds.")
                .Option("Maximum Rate", "The highest frame rate the history is kept for. The node stores Delay × Maximum Rate values, at most 4096; above this frame rate the delay becomes shorter.")
                .In("In", "The value to delay.")
                .Out("Out", "In from Delay seconds ago, interpolated between stored frames.");
            Add(ControlOpcode.Threshold, "1 while In is at or above Threshold, otherwise 0." + memory)
                .Option("Threshold", "The level In is compared with.")
                .Option("Hysteresis", "A margin against flicker: the output turns on at Threshold + Hysteresis and off below Threshold − Hysteresis.")
                .In("In", "The value to test.")
                .Out("Out", "1 while In is above the threshold, otherwise 0.");

            // ---- Float ----------------------------------------------------------

            Add(ControlOpcode.Smoothstep, "A smooth S-shaped step: 0 below Edge 0, 1 above Edge 1, easing between them.")
                .Option("Edge 0", "The input at which the output leaves 0.")
                .Option("Edge 1", "The input at which the output reaches 1.")
                .In("In", "The value to shape.")
                .Out("Out", "0..1.");
            Add(ControlOpcode.Invert, "1 − In: turns 0..1 into 1..0.")
                .In("In", "The value to invert.")
                .Out("Out", "1 − In.");
            Add(ControlOpcode.Abs, "The size of In without its sign.")
                .In("In", "The value.")
                .Out("Out", "In when it is positive, −In when it is negative.");
            Add(ControlOpcode.Pow, "A raised to the power B. With A in 0..1, a power above 1 pushes values down and a power below 1 lifts them.")
                .In("A", "The base.")
                .In("B", "The exponent.")
                .Out("Out", "A to the power B.");
            Add(ControlOpcode.Sin, "The sine of In. One full cycle is 2π (about 6.283); multiply a 0..1 phase by that first.")
                .In("In", "The angle in radians.")
                .Out("Out", "−1..1.");
            Add(ControlOpcode.Cos, "The cosine of In. One full cycle is 2π (about 6.283).")
                .In("In", "The angle in radians.")
                .Out("Out", "−1..1.");
            Add(ControlOpcode.Fract, "The part of In after the decimal point: the phase within a beat or bar, from a beat or bar position.")
                .In("In", "The value.")
                .Out("Out", "0 up to 1; for negative inputs it still counts upwards (−0.25 gives 0.75).");
            Add(ControlOpcode.Floor, "The whole number at or below In: a bar number from a bar position.")
                .In("In", "The value.")
                .Out("Out", "The largest whole number that is not above In.");
            Add(ControlOpcode.Modulo, "The remainder of In divided by Divisor: wraps a counter or a position into a repeating range.")
                .In("In", "The value to wrap.")
                .In("Divisor", "The length of the range. 0 gives 0.")
                .Out("Out", "0 up to Divisor, also for negative inputs.");
            Add(ControlOpcode.Quantise, "Snaps In to a multiple of Step: a value that moves in steps.")
                .Option("Mode", "Which multiple.\nFloor: the one at or below In.\nRound: the nearest.\nCeiling: the one at or above In.")
                .In("In", "The value to snap.")
                .In("Step", "The size of a step. 0 or less passes In through unchanged.")
                .Out("Out", "A multiple of Step.");

            // ---- Shaping --------------------------------------------------------

            Add(ControlOpcode.Ease, "Bends a 0..1 value through a curve. The curves are those of the audio pipeline's responses." + stateless)
                .Option("Curve", "The shape.\n" + Curves)
                .Option("Direction", "Rise: 0 to 1 as In goes from 0 to 1.\nFall: 1 to 0 as In goes from 0 to 1.")
                .In("In", "The value to shape. Limited to 0..1.")
                .Out("Out", "0..1.");
            Add(ControlOpcode.Curve, "Reads a curve you draw: the shape of a Pulse Envelope Shape asset between In Min and In Max." + stateless)
                .Option("Shape", "The curve asset (Assets > Create > Sonosthesia > Control Signals > Pulse Envelope Shape). It is sampled 64 times when the graph is saved.")
                .In("In", "Where to read the curve. Connect Since, Until or Progress from an XAS 2 node, or a Phase.")
                .In("In Min", "The input that reads the start of the curve.")
                .In("In Max", "The input that reads the end of the curve. Inputs outside In Min..In Max read the nearest end.")
                .Out("Out", "The height of the curve.");
            Add(ControlOpcode.RampTo, "Anticipation: rises from 0 to 1 as a moment approaches, and stays at 1 once it has passed." + stateless)
                .Option("Curve", "The shape of the rise.\n" + Curves)
                .In("Until", "How long until the moment, in any unit. Connect Until or Remaining from an XAS 2 node.")
                .In("Length", "How long before the moment the rise starts, in the unit of Until. It is a port, so a slider or a Control Curve can drive it.")
                .Out("Out", "0 while Until is above Length, rising to 1 as Until reaches 0.");
            Add(ControlOpcode.RampFrom, "A decay: starts at 1 on a moment and falls to 0 over Length." + stateless)
                .Option("Curve", "The shape of the fall.\n" + Curves)
                .In("Since", "How long since the moment, in any unit. Connect Since or Elapsed from an XAS 2 node.")
                .In("Length", "How long the fall takes, in the unit of Since.")
                .Out("Out", "1 at the moment, falling to 0 as Since reaches Length. 0 before the moment.");
            Add(ControlOpcode.PulseShape,
                    "A whole envelope around a series of moments, from the time since the previous one and the time until the next one. " +
                    "The attack ends on the next moment; the hold and decay follow the previous one; the output is the larger of the two.\n\n" +
                    "It sees only the nearest moment on each side. Use XAS Envelope when envelopes of moments further apart overlap with different strengths." + stateless)
                .Option("Rise", "The shape of the attack.\n" + Curves)
                .Option("Fall", "The shape of the decay.\n" + Curves)
                .In("Since", "How long since the previous moment. Connect Since from an XAS Events node.")
                .In("Until", "How long until the next moment. Connect Until from an XAS Events node.")
                .In("Attack", "How long before the next moment the rise starts, in the unit of Until. 0 for no anticipation.")
                .In("Hold", "How long the output stays at full strength after a moment, in the unit of Since.")
                .In("Decay", "How long the fall takes after the hold.")
                .In("Previous Strength", "The height of the envelope after the previous moment. Connect Previous Value to scale by velocity.")
                .In("Next Strength", "The height of the envelope before the next moment. Connect Next Value to scale by velocity.")
                .Out("Out", "The envelope.");
            Add(ControlOpcode.Phase, "A repeating 0..1 cycle from a position: Position × Rate + Offset, keeping the part after the decimal point. From a beat or bar position it stays locked to the music through tempo changes." + stateless)
                .In("Position", "A position that counts up, such as Beat Position or Bar Position of XAS Musical Time.")
                .In("Rate", "Cycles per unit of Position: 0.5 is one cycle every two beats, 2 is two cycles per beat.")
                .In("Offset", "Moves the start of the cycle, in cycles: 0.25 starts a quarter of the way in.")
                .Out("Out", "0 up to 1, repeating. Feed Sin (after multiplying by 2π), Curve or Ease.");

            // ---- Vector ---------------------------------------------------------

            Add(ControlOpcode.Normalize, "The direction of a vector: the same vector with length 1.")
                .Option("Type", "Vector2 or Vector3.")
                .In("In", "The vector.")
                .Out("Out", "In with length 1. A zero vector gives the last axis (0, 1) or (0, 0, 1).");
            Add(ControlOpcode.Length, "The length of a vector.")
                .Option("Type", "Vector2 or Vector3.")
                .In("In", "The vector.")
                .Out("Length", "The length, 0 or more.");
            Add(ControlOpcode.Dot, "The dot product of two vectors: how far they point the same way.")
                .Option("Type", "Vector2 or Vector3.")
                .In("A", "The first vector.")
                .In("B", "The second vector.")
                .Out("Dot", "For vectors of length 1: 1 when parallel, 0 at right angles, −1 when opposite.");
            Add(ControlOpcode.Cross, "The cross product of two Vector3 values: a vector at right angles to both.")
                .In("A", "The first vector.")
                .In("B", "The second vector.")
                .Out("Out", "A × B.");
            Add(ControlOpcode.Polar, "A point on a circle from an angle and a radius.")
                .Option("Degrees", "On: Angle is in degrees. Off: radians.")
                .In("Angle", "The angle around the circle, counter-clockwise from the X axis.")
                .In("Radius", "The distance from the centre.")
                .Out("Out", "(cos(Angle) × Radius, sin(Angle) × Radius).");
            Add(ControlOpcode.Cylindrical, "A point around the Y axis from an angle, a radius and a height.")
                .Option("Degrees", "On: Angle is in degrees. Off: radians.")
                .In("Angle", "The angle around the Y axis, from the X axis toward Z.")
                .In("Radius", "The distance from the Y axis.")
                .In("Height", "The Y coordinate.")
                .Out("Out", "(cos(Angle) × Radius, Height, sin(Angle) × Radius).");
            Add(ControlOpcode.Spherical, "A point on a sphere from two angles and a radius.")
                .Option("Degrees", "On: the angles are in degrees. Off: radians.")
                .In("Azimuth", "The angle around the Y axis, from the X axis toward Z.")
                .In("Elevation", "The angle above the horizontal plane: 90° is straight up.")
                .In("Radius", "The distance from the centre.")
                .Out("Out", "The point on the sphere.");
            Add(ControlOpcode.DirectionWithLength, "A vector that points along Direction and has the given Length.")
                .Option("Type", "Vector2 or Vector3.")
                .In("Direction", "The direction; its own length is ignored. A zero vector points along the last axis.")
                .In("Length", "The length of the result.")
                .Out("Out", "Direction, resized to Length.");
            Add(ControlOpcode.Oscillator,
                    "Periodic motion: each component is a sine wave of playback time. In 2D the point moves around an ellipse; in 3D it follows a looping figure.\n\n" +
                    "The output is a function of the playback time, so it is the same when playing, scrubbing or after a seek.")
                .Option("Type", "Vector2 or Vector3.")
                .Option("Phase B", "Shifts the second component against the first, in radians. Changes the figure drawn.")
                .Option("Phase C", "Shifts the third component (Vector3 only), in radians.")
                .In("Frequency", "Cycles per second. Changing it while playing moves the point abruptly, because the phase is time × frequency.")
                .In("Amplitude", "The size of the motion.")
                .In("Excitation", "A second factor on the size: connect a level or an envelope to make the motion swell with the music.")
                .In("Phase", "Shifts the whole motion along its cycle, in radians.")
                .Out("Out", "The moving point, within ±(Amplitude × Excitation) on each axis.");
            Add(ControlOpcode.Brownian,
                    "Smooth random wandering: layered noise read along playback time, one independent curve per component.\n\n" +
                    "The output is a function of the playback time and the Seed, so it repeats exactly on every play and under scrubbing.")
                .Option("Type", "Vector2 or Vector3.")
                .Option("Seed", "Chooses the pattern. The same seed always gives the same motion.")
                .Option("Octaves", "Layers of detail, 1 to 8. Each layer is faster and smaller than the one before.")
                .Option("Persistence", "How much smaller each layer is than the one before, 0..1. Higher is rougher.")
                .Option("Lacunarity", "How much faster each layer is than the one before, 1 or more. 2 doubles the speed per layer.")
                .In("Amplitude", "The size of the wandering.")
                .In("Frequency", "The speed of the wandering: the slowest layer heads for a new point this many times per second.")
                .In("Excitation", "A second factor on the size: connect a level or an envelope.")
                .Out("Out", "The wandering point.");

            // ---- Rotation -------------------------------------------------------

            Add(ControlOpcode.FromEuler, "A rotation from three Euler angles.")
                .In("Euler", "Degrees around X, Y and Z, applied in Unity's order (Z, then X, then Y).")
                .Out("Rotation", "The rotation.");
            Add(ControlOpcode.ToEuler, "The Euler angles of a rotation.")
                .In("Rotation", "The rotation.")
                .Out("Euler", "Degrees around X, Y and Z, each 0..360. Angles can jump where a rotation has several descriptions.");
            Add(ControlOpcode.AxisAngle, "A rotation by an angle around an axis.")
                .In("Axis", "The axis to turn around. A zero vector gives no rotation.")
                .In("Angle", "The angle in degrees.")
                .Out("Rotation", "The rotation.");
            Add(ControlOpcode.LookRotation, "A rotation that points the Z axis along Forward, with the Y axis as close to Up as possible.")
                .In("Forward", "The direction to look in. A zero vector gives no rotation.")
                .In("Up", "The direction that should be up.")
                .Out("Rotation", "The rotation.");
            Add(ControlOpcode.RotationMultiply, "Combines two rotations.")
                .In("A", "The outer rotation.")
                .In("B", "The rotation applied first, in A's frame.")
                .Out("Rotation", "A × B: B, then A.");
            Add(ControlOpcode.Inverse, "The opposite rotation: the one that undoes Rotation.")
                .In("Rotation", "The rotation to invert.")
                .Out("Inverse", "The inverse rotation.");
            Add(ControlOpcode.Slerp, "Blends between two rotations at constant angular speed, along the shortest arc.")
                .In("A", "The rotation at T = 0.")
                .In("B", "The rotation at T = 1.")
                .In("T", "The blend, clamped to 0..1.")
                .Out("Rotation", "The blended rotation.");
            Add(ControlOpcode.Rotate, "Rotates a vector.")
                .In("Rotation", "The rotation to apply.")
                .In("Vector", "The vector to rotate.")
                .Out("Out", "The rotated vector.");

            // ---- Colour ---------------------------------------------------------

            Add(ControlOpcode.FromHsv, "A colour from hue, saturation and value.")
                .In("Hue", "The position on the colour wheel, 0..1: 0 red, 1/3 green, 2/3 blue. It wraps, so a rising value cycles through the colours.")
                .In("Saturation", "0 is grey, 1 is the pure colour. Limited to 0..1.")
                .In("Value", "The brightness. Above 1 gives HDR colours for emission.")
                .In("Alpha", "The opacity.")
                .Out("Color", "The colour.");
            Add(ControlOpcode.ToHsv, "The hue, saturation and value of a colour.")
                .In("Color", "The colour.")
                .Out("Hue", "The position on the colour wheel, 0..1.")
                .Out("Saturation", "0 for grey, 1 for a pure colour.")
                .Out("Value", "The brightness.")
                .Out("Alpha", "The opacity.");
            Add(ControlOpcode.Gradient, "A colour between Start and End, chosen by Time.")
                .Option("Wrap", "What happens to Time outside 0..1.\nClamp: stays at the nearest end.\nRepeat: starts again from Start.\nPing Pong: goes back and forth.")
                .Option("Start", "The colour at Time 0.")
                .Option("End", "The colour at Time 1.")
                .In("Time", "The position in the gradient: 0 is Start, 1 is End.")
                .Out("Color", "The colour at Time.");
            Add(ControlOpcode.Palette, "Moves through four colours as Time goes from 0 to 1, blending between neighbours: the first colour at 0, the last just below 1.")
                .Option("Color #", "One of the four colours, in order.")
                .In("Time", "The position in the palette. It repeats, so at 1 the colour jumps back to the first one.")
                .Out("Color", "The colour at Time.");
            Add(ControlOpcode.Tint, "Blends a colour toward a fixed tint.")
                .Option("Tint", "The colour to blend toward.")
                .In("Color", "The colour to tint.")
                .In("Strength", "How far to blend, limited to 0..1: 0 leaves Color unchanged, 1 gives Tint.")
                .Out("Color", "The tinted colour.");
            Add(ControlOpcode.MultiplyScalar, "Makes a colour brighter or darker: multiplies red, green and blue by a number and leaves alpha alone.")
                .In("Color", "The colour.")
                .In("Scale", "The brightness factor. Above 1 gives HDR colours for emission.")
                .Out("Color", "The scaled colour.");

            // ---- Continuous to event ----------------------------------------------

            Add(ControlOpcode.ThresholdCrossing, "Fires an event when In crosses a level." + eventsForward + memory)
                .Option("Threshold", "The level.")
                .Option("Hysteresis", "A margin against repeated firing: In must rise to Threshold + Hysteresis, and fall below Threshold − Hysteresis, to count as a crossing.")
                .Option("Edge", "Rising: fires when In goes above the level.\nFalling: fires when it goes below.\nBoth: fires either way.")
                .Option("Payload", "What the event carries.\nValue: In at the crossing.\nFixed: the Fixed Value option.")
                .Option("Fixed Value", "The value of the event when Payload is Fixed.")
                .In("In", "The value to watch.")
                .Out("Crossed", "One event per crossing, on the frame the crossing is seen.");
            Add(ControlOpcode.PeakPick, "Fires an event at each peak of In: a value higher than the frames before and after it." + eventsForward + memory)
                .Option("Threshold", "Peaks below this value are ignored.")
                .Option("Minimum Interval", "The shortest time between two events, in seconds. Later peaks inside it are ignored.")
                .In("In", "The value to watch.")
                .Out("Peak", "One event per peak, carrying the height of the peak. It arrives one frame after the peak, placed at the peak's time.");
            Add(ControlOpcode.Change, "Fires an event when In changes." + eventsForward + memory)
                .Option("Tolerance", "The smallest change in any component that counts.")
                .In("In", "The value to watch.")
                .Out("Changed", "One event per change, carrying the new value.");
            Add(ControlOpcode.Clock, "Fires at regular intervals of playback time. For a grid that follows the music, use Grid Trigger with a beat position." + eventsForward)
                .Option("Offset", "Moves the ticks, in seconds: tick k fires at Offset + k × Interval.")
                .In("Interval", "Seconds between ticks. 0 or less stops the clock.")
                .Out("Tick", "One event per tick, at its exact time within the frame, carrying the tick number k.");
            Add(ControlOpcode.GridTrigger,
                    "Fires each time Position passes a multiple of Division: sixteenth notes from a beat position with Division 0.25, " +
                    "every two bars from a bar position with Division 2." + eventsForward +
                    " A frame that crosses more grid lines than Maximum Per Frame is treated as a jump and fires nothing." + memory)
                .Option("Maximum Per Frame", "The most grid lines one frame may cross and still fire, 1 to 256.")
                .In("Position", "A position that counts up, such as Beat Position of XAS Musical Time.")
                .In("Division", "The distance between grid lines, in units of Position. 0 or less fires nothing.")
                .In("Offset", "Moves the grid: lines are at k × Division + Offset. 0.5 with Division 1 fires on the off-beats.")
                .Out("Step", "One event per grid line, at its exact place within the frame, carrying the step number k.");

            // ---- Event to continuous ----------------------------------------------

            Add(ControlOpcode.Envelope,
                    "Plays one shape per event: a rise, a fall, an optional sustain and release. Overlapping shapes are combined.\n\n" +
                    "It starts on the event and cannot anticipate it. For an envelope that peaks on a hit of an XAS 2 file, use XAS Envelope." + memory +
                    " Envelopes in progress are forgotten.")
                .Option("Mode", "Adsr: the shape is built from Attack, Decay, Sustain Level, Sustain and Release.\nCustom Curve: the shape is the Shape asset, stretched over Duration.")
                .Option("Overlap", "How envelopes that overlap combine.\nMax: the highest one.\nAdd: their sum, which can exceed 1.")
                .Option("Scale", "The height of each envelope.\nNone: always full height.\nPayload: the value the event carries (for example a hit's strength).")
                .Option("Attack", "Seconds to rise from 0 to full height. (Adsr)")
                .Option("Decay", "Seconds to fall from full height to Sustain Level. (Adsr)")
                .Option("Sustain Level", "The level held after the decay, as a fraction of full height. (Adsr)")
                .Option("Sustain", "Seconds the Sustain Level is held. (Adsr)")
                .Option("Release", "Seconds to fall from Sustain Level to 0. (Adsr)")
                .Option("Duration", "The length of the shape in seconds. (Custom Curve)")
                .Option("Voices", "How many envelopes can sound at once, 1 to 64. When more are needed the oldest is cut off.")
                .Option("Shape", "The curve to play in Custom Curve mode (Assets > Create > Sonosthesia > Control Signals > Pulse Envelope Shape). Sampled 64 times when the graph is saved.")
                .In("Trigger", "Each event starts one envelope at the event's exact time.")
                .Out("Out", "The combined envelopes.");
            Add(ControlOpcode.Decay, "Jumps to the value of each event, then falls back toward 0." + memory)
                .Option("Rate", "How fast the value falls. Linear: units per second. Exponential: the fraction lost per second, as a rate (1 leaves 37% after one second).")
                .Option("Mode", "Linear: falls at a steady speed and stops at 0.\nExponential: falls fast at first and trails off.")
                .In("Trigger", "Each event sets the output to the value it carries.")
                .Out("Out", "The decaying value.");
            Add(ControlOpcode.Counter, "Counts events." + memory + " The count starts again from 0.")
                .Option("Type", "The type of the events to count. Their values are ignored.")
                .Option("Modulo", "The count wraps to 0 on reaching this number. 0 never wraps.")
                .In("Trigger", "The events to count.")
                .Out("Count", "The number of events so far.");
            Add(ControlOpcode.Toggle, "Flips between 0 and 1 on each event." + memory + " It starts again at 0.")
                .Option("Type", "The type of the events. Their values are ignored.")
                .In("Trigger", "Each event flips the output.")
                .Out("Out", "0 or 1.");
            Add(ControlOpcode.Gate, "1 for a fixed time after each event, otherwise 0." + memory)
                .Option("Type", "The type of the events. Their values are ignored.")
                .Option("Duration", "Seconds the output stays at 1 after an event. A new event starts the time again.")
                .In("Trigger", "Each event opens the gate.")
                .Out("Out", "0 or 1.");
            Add(ControlOpcode.Rate, "How often events arrive: events per second over the last Window seconds." + memory)
                .Option("Type", "The type of the events. Their values are ignored.")
                .Option("Window", "The time counted over, in seconds. Longer is steadier and slower to react. The node remembers the last 64 events.")
                .In("Trigger", "The events to count.")
                .Out("Rate", "Events per second.");
            Add(ControlOpcode.SampleAndHold, "Takes a snapshot of Value on each event and holds it until the next." + memory)
                .In("Value", "The value to capture.")
                .In("Trigger", "Each event captures Value. What the event carries is ignored.")
                .Out("Out", "The value captured at the last event.");
            Add(ControlOpcode.Hold, "Keeps the value of the last event as a continuous value." + memory + " It starts again from the type's default.")
                .In("Trigger", "Each event replaces the held value with the value it carries.")
                .Out("Out", "The value of the last event.");

            // ---- Event to event ---------------------------------------------------

            Add(ControlOpcode.Merge, "Combines several event streams into one.")
                .Option("Count", "The number of inputs, 1 to 16.")
                .In("In #", "An event stream to include.")
                .Out("Out", "The events of every input, in time order.");
            Add(ControlOpcode.Filter, "Lets through the float events whose value lies between Minimum and Maximum: only the hard hits.")
                .Option("Minimum", "The lowest value let through.")
                .Option("Maximum", "The highest value let through.")
                .In("In", "The events to filter.")
                .Out("Out", "The events with a value in Minimum..Maximum.");
            Add(ControlOpcode.EveryNth, "Lets through one event in every N." + memory + " Counting starts again.")
                .Option("N", "Keep one event in this many. 1 keeps all.")
                .Option("Offset", "Which one to keep: 0 keeps the first of each group, 1 the second.")
                .In("In", "The events to thin out.")
                .Out("Out", "Every Nth event.");
            Add(ControlOpcode.Probability, "Lets each event through with a given chance. The choices repeat exactly on every play." + memory + " The sequence of choices starts again.")
                .Option("Probability", "The chance that an event passes, 0..1.")
                .Option("Seed", "Chooses the sequence of choices. The same seed always keeps the same events.")
                .In("In", "The events to thin out.")
                .Out("Out", "The events that passed.");
            Add(ControlOpcode.DelayEvents, "Passes each event on later." + memory + " Events still waiting are dropped.")
                .Option("Delay", "How long each event waits, in seconds.")
                .Option("Capacity", "How many events can wait at once, 1 to 256. Events that arrive when it is full are dropped and counted.")
                .In("In", "The events to delay.")
                .Out("Out", "The same events, Delay seconds later, at their exact time.");
            Add(ControlOpcode.MapPayload, "Changes the value each event carries: value × Gain + Offset.")
                .Option("Type", ArithmeticTypeOption)
                .In("In", "The events.")
                .In("Gain", "What each value is multiplied by, read when the event passes.")
                .In("Offset", "What is added after the multiplication.")
                .Out("Out", "The same events with new values.");
            Add(ControlOpcode.Dispatch, "Spreads events over several outputs: each event goes to one of them.")
                .Option("Count", "The number of outputs, 1 to 16.")
                .Option("Mode", "How the output is chosen.\nRound Robin: each output in turn.\nRandom: by chance, repeatable per Seed.\nBy Payload: the output whose number is the event's value, rounded down (float events only).")
                .Option("Seed", "Chooses the sequence in Random mode.")
                .In("In", "The events to spread.")
                .Out("Out #", "The events sent to this output.");
            Add(ControlOpcode.EventGate, "Lets events through while a gate is open: hits in the loud sections only.")
                .Option("Threshold", "The gate is open while Gate is at or above this value.")
                .In("In", "The events.")
                .In("Gate", "Opens and closes the gate. Connect a 0/1 signal such as Active of an XAS Segment node. It is read once per frame, at the frame's time.")
                .Out("Out", "The events of In from frames where the gate is open.");

            return docs;
        }
    }
}
