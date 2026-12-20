using System;
using System.Collections.Generic;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// The seven arrangements (plan §5.7): pure functions from their parameters and the steps of
    /// the range to slots. They make no object and read no scene, so they run the same in the
    /// Editor and in a player and are tested without one. They also list their control points
    /// and apply a moved point to their parameters.
    /// </summary>
    public static class Arrangements
    {
        private const float GoldenAngle = 2.39996323f; // π (3 − √5)

        /// <summary>What an arrangement places: the steps of the range in their places' order, and their pitches.</summary>
        public readonly struct Input
        {
            public readonly PitchSet Set;
            /// <summary>The steps of the range, rising.</summary>
            public readonly List<int> Steps;
            /// <summary>The steps in the order of the places (after the order setting).</summary>
            public readonly List<int> Ordered;

            public Input(PitchSet set, List<int> steps, List<int> ordered)
            {
                Set = set;
                Steps = steps;
                Ordered = ordered;
            }
        }

        // ------------------------------------------------------------------ line

        public static void Line(LineParameters p, in Input input, List<LayoutSlot> slots)
        {
            int n = input.Ordered.Count;
            if (n == 0) return;
            float[] t = new float[n];
            if (p.spacing == LineSpacing.ByInterval && n > 1)
            {
                double low = double.MaxValue, high = double.MinValue;
                foreach (int s in input.Ordered)
                {
                    double pitch = input.Set.Pitch(s);
                    low = Math.Min(low, pitch);
                    high = Math.Max(high, pitch);
                }
                bool rising = input.Set.Pitch(input.Ordered[n - 1]) >= input.Set.Pitch(input.Ordered[0]);
                for (int i = 0; i < n; i++)
                {
                    float f = high > low ? (float)((input.Set.Pitch(input.Ordered[i]) - low) / (high - low)) : i / (float)(n - 1);
                    t[i] = rising ? f : 1f - f;
                }
            }
            else
            {
                for (int i = 0; i < n; i++) t[i] = n == 1 ? 0.5f : i / (float)(n - 1);
            }
            for (int i = 0; i < n; i++)
            {
                LinePose(p, t[i], out Vector3 position, out Quaternion rotation);
                slots.Add(new LayoutSlot { Id = input.Ordered[i], HasStep = true, Step = input.Ordered[i], Position = position, Rotation = rotation });
            }
        }

        /// <summary>A point of the line or arc at t from 0 (start) to 1 (end), and the frame there.</summary>
        public static void LinePose(LineParameters p, float t, out Vector3 position, out Quaternion rotation)
        {
            Vector3 chord = p.end - p.start;
            Vector3 flat = new(chord.x, 0f, chord.z);
            if (flat.sqrMagnitude < 1e-10f) flat = Vector3.right;
            float bend = Mathf.Clamp(p.bend, 0f, 359f) * Mathf.Deg2Rad;
            if (bend < 1e-4f)
            {
                position = Vector3.LerpUnclamped(p.start, p.end, t);
                rotation = Quaternion.LookRotation(Vector3.Cross(flat.normalized, Vector3.up), Vector3.up);
                return;
            }
            // An arc through start and end whose centre is on the near side (−z of the chord).
            Vector3 along = flat.normalized;
            Vector3 away = Vector3.Cross(along, Vector3.up); // along +x gives away +z: the side away from the player
            float half = flat.magnitude * 0.5f;
            float radius = half / Mathf.Sin(bend * 0.5f);
            Vector3 mid = (p.start + p.end) * 0.5f;
            Vector3 centre = mid - away * (radius * Mathf.Cos(bend * 0.5f));
            float angle = Mathf.Lerp(-bend * 0.5f, bend * 0.5f, t);
            Vector3 radial = away * Mathf.Cos(angle) + along * Mathf.Sin(angle);
            position = centre + radial * radius;
            position.y = Mathf.LerpUnclamped(p.start.y, p.end.y, t);
            rotation = Quaternion.LookRotation(radial, Vector3.up);
        }

        // ------------------------------------------------------------------ keyboard

        /// <summary>
        /// Every index of the tuning between the range's lowest and highest pitch: a lower key if
        /// the rows' scale has its degree, else an upper key; a ghost if the pitch set's scale
        /// leaves it out. The slot's identifier is the index of the tuning.
        /// </summary>
        public static void Keyboard(KeyboardParameters p, in Input input, Scale rows, List<LayoutSlot> slots)
        {
            if (input.Steps.Count == 0) return;
            PitchSet set = input.Set;
            int size = set.Tuning.Size;
            int lowIndex = set.TuningIndex(input.Steps[0]);
            int highIndex = set.TuningIndex(input.Steps[input.Steps.Count - 1]);
            if (rows != null && rows.TuningSize != size) rows = null;
            float pitch = p.keySize.x + p.gap;
            int lowerCount = 0;
            List<(int index, bool lower)> keys = new();
            for (int k = lowIndex; k <= highIndex; k++)
            {
                bool lower = rows == null || Contains(rows, PitchMath.Mod(k, size));
                keys.Add((k, lower));
            }
            // The lower keys side by side; the upper keys spread between the lower keys around them.
            float[] x = new float[keys.Count];
            for (int i = 0; i < keys.Count; i++)
                if (keys[i].lower) x[i] = lowerCount++ * pitch;
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i].lower) continue;
                int before = i - 1, after = i + 1;
                while (before >= 0 && !keys[before].lower) before--;
                while (after < keys.Count && !keys[after].lower) after++;
                float left = before >= 0 ? x[before] : (after < keys.Count ? x[after] - pitch : 0f);
                float right = after < keys.Count ? x[after] : left + pitch;
                int run = after - before - 1, place = i - before;
                x[i] = Mathf.Lerp(left, right, place / (float)(run + 1));
            }
            float centre = (lowerCount - 1) * pitch * 0.5f;
            Vector3 lowerSize = p.keySize;
            Vector3 upperSize = new(p.keySize.x * p.upperScale.x, p.keySize.y, p.keySize.z * p.upperScale.y);
            for (int i = 0; i < keys.Count; i++)
            {
                var (k, lower) = keys[i];
                bool inScale = set.TryStepOfIndex(k, out int step);
                if (!inScale && p.ghosts == GhostMode.Omit) continue;
                Vector3 keySize = lower ? lowerSize : upperSize;
                float z = lower ? 0f : (lowerSize.z - upperSize.z) * 0.5f;
                float y = lower ? 0f : p.upperRaise;
                slots.Add(new LayoutSlot
                {
                    Id = k,
                    HasStep = inScale,
                    Step = step,
                    Ghost = !inScale,
                    Position = new Vector3(x[i] - centre, y, z),
                    Rotation = Quaternion.identity,
                    Size = keySize,
                    Class = lower ? 0 : 1,
                    Pitch = (float)set.PitchOfIndex(k),
                });
            }
        }

        private static bool Contains(Scale scale, int degree)
        {
            for (int d = 0; d < scale.Count; d++)
                if (scale.Degree(d) == degree) return true;
            return false;
        }

        // ------------------------------------------------------------------ grid

        /// <summary>The slot at column c and row r takes step first + c × a + r × b; its identifier is its place, r × columns + c.</summary>
        public static void Grid(GridParameters p, int firstStep, List<LayoutSlot> slots)
        {
            int columns = Math.Max(1, p.columns), rows = Math.Max(1, p.rows);
            float rowSpacing = p.hexagonal ? p.cell.y * 0.8660254f : p.cell.y;
            float width = (columns - 1 + (p.hexagonal && rows > 1 ? 0.5f : 0f)) * p.cell.x;
            float depth = (rows - 1) * rowSpacing;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                float shift = p.hexagonal && (r & 1) == 1 ? 0.5f * p.cell.x : 0f;
                int step = firstStep + c * p.columnStep + r * p.rowStep;
                slots.Add(new LayoutSlot
                {
                    Id = r * columns + c,
                    HasStep = true,
                    Step = step,
                    Position = new Vector3(c * p.cell.x + shift - width * 0.5f, 0f, r * rowSpacing - depth * 0.5f),
                    Rotation = Quaternion.identity,
                    Class = r,
                });
            }
        }

        // ------------------------------------------------------------------ ring

        public static void Ring(RingParameters p, in Input input, List<LayoutSlot> slots)
        {
            int n = input.Ordered.Count;
            if (n == 0) return;
            int first = 0;
            if (p.centre)
            {
                slots.Add(new LayoutSlot { Id = input.Ordered[0], HasStep = true, Step = input.Ordered[0], Position = Vector3.zero, Rotation = Quaternion.identity, Class = 0 });
                first = 1;
            }
            int around = n - first;
            for (int i = 0; i < around; i++)
            {
                float angle = (p.startAngle + (p.clockwise ? 1f : -1f) * 360f * i / around) * Mathf.Deg2Rad;
                // 0° is towards the player (−z); clockwise seen from above: −z, −x, +z, +x.
                Vector3 radial = new(-Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
                Vector3 position = radial * p.radius;
                int step = input.Ordered[first + i];
                slots.Add(new LayoutSlot { Id = step, HasStep = true, Step = step, Position = position, Rotation = Quaternion.LookRotation(radial, Vector3.up), Class = 1 });
            }
        }

        // ------------------------------------------------------------------ spiral

        /// <summary>The degree is the angle and the period the turn: each step's cents above the root decide both.</summary>
        public static void Spiral(SpiralParameters p, in Input input, List<LayoutSlot> slots)
        {
            double period = input.Set.Tuning.PeriodCents;
            foreach (int step in input.Steps)
            {
                float turns = (float)(input.Set.Cents(step) / period);
                float angle = turns * Mathf.PI * 2f;
                float radius = Mathf.Max(0f, p.radius + p.growthPerPeriod * turns);
                Vector3 radial = new(Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
                slots.Add(new LayoutSlot
                {
                    Id = step,
                    HasStep = true,
                    Step = step,
                    Position = radial * radius + Vector3.up * (p.risePerPeriod * turns),
                    Rotation = Quaternion.LookRotation(radial, Vector3.up),
                    Class = input.Set.Period(step),
                });
            }
        }

        // ------------------------------------------------------------------ dome

        /// <summary>An even spread on a cap of a sphere by a Fibonacci lattice, the first place at the cap's centre.</summary>
        public static void Dome(DomeParameters p, in Input input, List<LayoutSlot> slots)
        {
            int n = input.Ordered.Count;
            if (n == 0) return;
            Quaternion frame = DomeFrame(p);
            float cosCap = Mathf.Cos(Mathf.Clamp(p.capAngle, 1f, 360f) * 0.5f * Mathf.Deg2Rad);
            for (int i = 0; i < n; i++)
            {
                float cosTheta = 1f - (1f - cosCap) * (i + 0.5f) / n;
                float sinTheta = Mathf.Sqrt(Mathf.Max(0f, 1f - cosTheta * cosTheta));
                float phi = i * GoldenAngle;
                Vector3 local = new(sinTheta * Mathf.Cos(phi), sinTheta * Mathf.Sin(phi), cosTheta);
                Vector3 direction = frame * local;
                Vector3 up = p.facingIn ? -direction : direction;
                Vector3 forward = Vector3.ProjectOnPlane(Vector3.up, up);
                if (forward.sqrMagnitude < 1e-6f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
                int step = input.Ordered[i];
                slots.Add(new LayoutSlot
                {
                    Id = step,
                    HasStep = true,
                    Step = step,
                    Position = direction * p.radius,
                    Rotation = Quaternion.LookRotation(forward.normalized, up),
                    Class = (int)(Mathf.Acos(Mathf.Clamp(cosTheta, -1f, 1f)) * Mathf.Rad2Deg / 20f),
                });
            }
        }

        /// <summary>The rotation that takes +z to the dome's axis.</summary>
        public static Quaternion DomeFrame(DomeParameters p)
        {
            Vector3 axis = p.axis.sqrMagnitude > 1e-8f ? p.axis.normalized : Vector3.forward;
            return Quaternion.FromToRotation(Vector3.forward, axis);
        }

        // ------------------------------------------------------------------ free

        public static void Free(FreeParameters p, List<LayoutSlot> slots)
        {
            foreach (FreeSlot slot in p.slots)
            {
                if (slot == null) continue;
                slots.Add(new LayoutSlot
                {
                    Id = slot.id,
                    Position = slot.position,
                    Rotation = Quaternion.Euler(slot.rotation),
                    Class = slot.classIndex,
                    Template = string.IsNullOrEmpty(slot.template) ? null : slot.template,
                    PitchText = slot.pitch?.text,
                    Pitch = slot.pitch?.note ?? 60f,
                });
            }
        }

        // ------------------------------------------------------------------ order

        /// <summary>
        /// The steps in the order of the places (plan §5.7): rising, alternating from the middle,
        /// by a generator, or by hand. Always a permutation of the steps: what a generator or a
        /// hand-written list leaves out follows in rising order, and a problem says so.
        /// </summary>
        public static void Order(OrderSettings order, List<int> steps, List<int> ordered, List<string> problems)
        {
            ordered.Clear();
            int n = steps.Count;
            if (n == 0) return;
            switch (order.mode)
            {
                case OrderMode.Alternating:
                {
                    int[] places = new int[n];
                    int middle = (n - 1) / 2;
                    for (int i = 0; i < n; i++)
                    {
                        int k = (i + 1) / 2;
                        places[i] = (i & 1) == 1 ? middle + k : middle - k;
                    }
                    // Fix places that ran past an end (an even count leaves one more on the right).
                    int[] result = new int[n];
                    bool[] taken = new bool[n];
                    for (int i = 0; i < n; i++)
                    {
                        int place = Mathf.Clamp(places[i], 0, n - 1);
                        while (taken[place]) place = (place + 1) % n;
                        taken[place] = true;
                        result[place] = steps[i];
                    }
                    ordered.AddRange(result);
                    return;
                }
                case OrderMode.Generator:
                {
                    bool[] used = new bool[n];
                    int g = PitchMath.Mod(order.generator, n);
                    int index = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (used[index]) break;
                        used[index] = true;
                        ordered.Add(steps[index]);
                        index = (index + g) % n;
                    }
                    if (ordered.Count < n)
                    {
                        problems?.Add($"A generator of {order.generator} reaches {ordered.Count} of {n} steps; the others follow, rising.");
                        for (int i = 0; i < n; i++) if (!used[i]) ordered.Add(steps[i]);
                    }
                    return;
                }
                case OrderMode.Manual:
                {
                    bool[] used = new bool[n];
                    foreach (int index in order.manual)
                    {
                        if (index < 0 || index >= n || used[index])
                        {
                            problems?.Add($"The manual order names {index}, which is not a free index from 0 to {n - 1}; it is left out.");
                            continue;
                        }
                        used[index] = true;
                        ordered.Add(steps[index]);
                    }
                    if (ordered.Count < n)
                    {
                        if (order.manual.Count > 0) problems?.Add($"The manual order places {ordered.Count} of {n} steps; the others follow, rising.");
                        for (int i = 0; i < n; i++) if (!used[i]) ordered.Add(steps[i]);
                    }
                    return;
                }
                default:
                    ordered.AddRange(steps);
                    return;
            }
        }

        // ------------------------------------------------------------------ size by pitch

        /// <summary>The length a pitch gives (plan §5.7), within the least and greatest; NaN for none.</summary>
        public static float LengthOf(SizeByPitch s, float pitch, float lowest, float highest)
        {
            float length = s.mode switch
            {
                SizeMode.String => s.lengthAtLowest * Mathf.Pow(2f, (lowest - pitch) / 12f),
                SizeMode.Bar => s.lengthAtLowest * Mathf.Pow(2f, (lowest - pitch) / 24f),
                SizeMode.Curve => s.lengthAtLowest * (s.curve != null ? s.curve.Evaluate(highest > lowest ? (pitch - lowest) / (highest - lowest) : 0f) : 1f),
                _ => float.NaN,
            };
            return float.IsNaN(length) ? length : Mathf.Clamp(length, Mathf.Min(s.least, s.greatest), Mathf.Max(s.least, s.greatest));
        }

        // ------------------------------------------------------------------ control points

        /// <summary>The control points of the definition's arrangement, in the layout's frame.</summary>
        public static void ControlPoints(LayoutDefinition d, List<ControlPoint> points)
        {
            points.Clear();
            switch (d.arrangement)
            {
                case ArrangementKind.Line:
                {
                    points.Add(new ControlPoint("line.start", "start", ControlKind.Move, d.line.start, Vector3.zero));
                    points.Add(new ControlPoint("line.end", "end", ControlKind.Move, d.line.end, Vector3.zero));
                    LinePose(d.line, 0.5f, out Vector3 middle, out Quaternion frame);
                    points.Add(new ControlPoint("line.bend", "bend", ControlKind.Angle, middle, frame * Vector3.forward));
                    break;
                }
                case ArrangementKind.Keyboard:
                    // A lever ten key widths long, in front of the keys.
                    points.Add(new ControlPoint("keyboard.key", "key width (×10)", ControlKind.Radius, new Vector3(d.keyboard.keySize.x * 10f, 0f, -d.keyboard.keySize.z * 0.5f - 0.03f), Vector3.right));
                    break;
                case ArrangementKind.Grid:
                {
                    GridParameters g = d.grid;
                    float rowSpacing = g.hexagonal ? g.cell.y * 0.8660254f : g.cell.y;
                    float width = (g.columns - 1) * g.cell.x, depth = (g.rows - 1) * rowSpacing;
                    // The cell at the far corner; the counts on the front and left edges.
                    points.Add(new ControlPoint("grid.cell", "cell", ControlKind.Move, new Vector3(width * 0.5f, 0f, depth * 0.5f), Vector3.zero));
                    points.Add(new ControlPoint("grid.columns", "columns", ControlKind.Count, new Vector3(g.columns * g.cell.x * 0.5f, 0f, -depth * 0.5f - rowSpacing), Vector3.right));
                    points.Add(new ControlPoint("grid.rows", "rows", ControlKind.Count, new Vector3(-width * 0.5f - g.cell.x, 0f, g.rows * rowSpacing * 0.5f), Vector3.forward));
                    break;
                }
                case ArrangementKind.Ring:
                    points.Add(new ControlPoint("ring.radius", "radius", ControlKind.Radius, Vector3.right * d.ring.radius, Vector3.right));
                    break;
                case ArrangementKind.Spiral:
                    points.Add(new ControlPoint("spiral.radius", "radius", ControlKind.Radius, Vector3.back * d.spiral.radius, Vector3.back));
                    points.Add(new ControlPoint("spiral.growth", "growth per period", ControlKind.Radius, Vector3.back * (d.spiral.radius + d.spiral.growthPerPeriod), Vector3.back));
                    points.Add(new ControlPoint("spiral.rise", "rise per period", ControlKind.Radius, Vector3.back * (d.spiral.radius + d.spiral.growthPerPeriod) + Vector3.up * d.spiral.risePerPeriod, Vector3.up));
                    break;
                case ArrangementKind.Dome:
                {
                    Quaternion frame = DomeFrame(d.dome);
                    Vector3 axis = frame * Vector3.forward;
                    points.Add(new ControlPoint("dome.radius", "radius", ControlKind.Radius, axis * d.dome.radius, axis));
                    float half = Mathf.Clamp(d.dome.capAngle, 1f, 360f) * 0.5f * Mathf.Deg2Rad;
                    Vector3 edge = frame * new Vector3(0f, Mathf.Sin(half), Mathf.Cos(half));
                    points.Add(new ControlPoint("dome.cap", "cap", ControlKind.Angle, edge * d.dome.radius, frame * Vector3.up));
                    break;
                }
                case ArrangementKind.Free:
                    foreach (FreeSlot slot in d.free.slots)
                        if (slot != null) points.Add(new ControlPoint("free." + slot.id, slot.name, ControlKind.Move, slot.position, Vector3.zero));
                    break;
            }
        }

        /// <summary>Applies a control point moved to a position (in the layout's frame); false if nothing changed.</summary>
        public static bool ApplyControlPoint(LayoutDefinition d, string id, Vector3 position)
        {
            switch (id)
            {
                case "line.start": return Set(ref d.line.start, position);
                case "line.end": return Set(ref d.line.end, position);
                case "line.bend":
                {
                    // The sagitta of the arc: how far the middle stands out from the chord.
                    Vector3 chord = d.line.end - d.line.start;
                    Vector3 flat = new(chord.x, 0f, chord.z);
                    if (flat.sqrMagnitude < 1e-8f) return false;
                    Vector3 away = Vector3.Cross(flat.normalized, Vector3.up);
                    float sagitta = Mathf.Max(0f, Vector3.Dot(position - (d.line.start + d.line.end) * 0.5f, away));
                    float half = flat.magnitude * 0.5f;
                    float bend = sagitta < 1e-5f ? 0f : 4f * Mathf.Atan2(sagitta, half) * Mathf.Rad2Deg;
                    return Set(ref d.line.bend, Mathf.Clamp(bend, 0f, 300f));
                }
                case "keyboard.key":
                {
                    float width = Mathf.Clamp(Mathf.Abs(position.x) * 0.1f, 0.005f, 0.2f);
                    Vector3 size = d.keyboard.keySize;
                    size.x = width;
                    return Set(ref d.keyboard.keySize, size);
                }
                case "grid.cell":
                {
                    GridParameters g = d.grid;
                    float rowFactor = g.hexagonal ? 0.8660254f : 1f;
                    Vector2 cell = g.cell;
                    if (g.columns > 1) cell.x = Mathf.Clamp(2f * position.x / (g.columns - 1), 0.005f, 1f);
                    if (g.rows > 1) cell.y = Mathf.Clamp(2f * position.z / ((g.rows - 1) * rowFactor), 0.005f, 1f);
                    return Set(ref d.grid.cell, cell);
                }
                case "grid.columns":
                {
                    int columns = Mathf.Clamp(Mathf.RoundToInt(position.x * 2f / Mathf.Max(0.001f, d.grid.cell.x)), 1, 64);
                    return Set(ref d.grid.columns, columns);
                }
                case "grid.rows":
                {
                    float rowSpacing = d.grid.hexagonal ? d.grid.cell.y * 0.8660254f : d.grid.cell.y;
                    int rows = Mathf.Clamp(Mathf.RoundToInt(position.z * 2f / Mathf.Max(0.001f, rowSpacing)), 1, 64);
                    return Set(ref d.grid.rows, rows);
                }
                case "ring.radius": return Set(ref d.ring.radius, Mathf.Max(0f, position.x));
                case "spiral.radius": return Set(ref d.spiral.radius, Mathf.Max(0f, -position.z));
                case "spiral.growth": return Set(ref d.spiral.growthPerPeriod, -position.z - d.spiral.radius);
                case "spiral.rise": return Set(ref d.spiral.risePerPeriod, position.y);
                case "dome.radius":
                {
                    Vector3 axis = DomeFrame(d.dome) * Vector3.forward;
                    return Set(ref d.dome.radius, Mathf.Max(0.01f, Vector3.Dot(position, axis)));
                }
                case "dome.cap":
                {
                    Vector3 axis = DomeFrame(d.dome) * Vector3.forward;
                    float angle = Vector3.Angle(axis, position) * 2f;
                    return Set(ref d.dome.capAngle, Mathf.Clamp(angle, 1f, 360f));
                }
            }
            if (id != null && id.StartsWith("free.", StringComparison.Ordinal) && int.TryParse(id.Substring(5), out int slotId))
                foreach (FreeSlot slot in d.free.slots)
                    if (slot != null && slot.id == slotId)
                        return Set(ref slot.position, position);
            return false;
        }

        private static bool Set<T>(ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            return true;
        }
    }
}
