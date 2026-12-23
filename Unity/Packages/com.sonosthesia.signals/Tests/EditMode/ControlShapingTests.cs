using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Testing;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>
    /// The Phase 7 shaping operations: Ease, Curve, Ramp To, Ramp From, Pulse
    /// Shape, Fract, Floor, Modulo, Quantise, Phase, Grid Trigger, Event Gate.
    /// </summary>
    public sealed class ControlShapingTests
    {
        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        private static readonly ControlEaseCurve[] Curves =
        {
            ControlEaseCurve.Linear, ControlEaseCurve.EaseIn, ControlEaseCurve.EaseOut,
            ControlEaseCurve.EaseInOut, ControlEaseCurve.Exponential
        };

        /// <summary>One float operation with every input a graph input, in port order.</summary>
        private ControlGraphExecutor Single(ControlOpcode opcode, params float[] parameters)
        {
            var builder = new ControlGraphBuilder();
            ControlOpSignature signature = ControlOpSignatures.Create(opcode, ControlValueType.Float);
            int op = builder.AddOperation(opcode, ControlValueType.Float, 0, parameters.Length > 0 ? parameters : null);
            for (int port = 0; port < signature.Inputs.Count; port++)
            {
                int input = builder.AddInput($"in{port}", signature.Inputs[port].Kind, ControlValueType.Float);
                builder.Connect(input, 0, op, port);
            }
            int output = builder.AddOutput("out", signature.Outputs[0].Kind, ControlValueType.Float);
            builder.Connect(op, 0, output, 0);
            return _graphs.Executor(builder);
        }

        private static float Run(ControlGraphExecutor executor, params float[] inputs)
        {
            for (int index = 0; index < inputs.Length; index++)
                executor.SetInput(index, inputs[index]);
            executor.Evaluate(ControlTestGraphs.Initial());
            return executor.GetFloat(0);
        }

        [Test]
        public void Ease_RisesAndFallsWithEveryCurve_AndClamps()
        {
            foreach (ControlEaseCurve curve in Curves)
            {
                ControlGraphExecutor rise = Single(ControlOpcode.Ease, (float)curve, (float)ControlEaseDirection.Rise);
                ControlGraphExecutor fall = Single(ControlOpcode.Ease, (float)curve, (float)ControlEaseDirection.Fall);
                Assert.That(Run(rise, 0f), Is.EqualTo(0f).Within(1e-6f), $"{curve} rise starts at 0");
                Assert.That(Run(rise, 1f), Is.EqualTo(1f).Within(1e-6f), $"{curve} rise ends at 1");
                Assert.That(Run(fall, 0f), Is.EqualTo(1f).Within(1e-6f), $"{curve} fall starts at 1");
                Assert.That(Run(fall, 1f), Is.EqualTo(0f).Within(1e-6f), $"{curve} fall ends at 0");
                Assert.That(Run(rise, -3f), Is.EqualTo(0f).Within(1e-6f));
                Assert.That(Run(rise, 7f), Is.EqualTo(1f).Within(1e-6f));
                float previous = 0f;
                for (int step = 1; step <= 20; step++)
                {
                    float u = step / 20f;
                    float value = Run(rise, u);
                    Assert.That(value, Is.EqualTo((float)ControlEase.Rise(u, curve)).Within(1e-6f));
                    Assert.That(Run(fall, u), Is.EqualTo((float)ControlEase.Fall(u, curve)).Within(1e-6f));
                    Assert.That(value, Is.GreaterThanOrEqualTo(previous), $"{curve} rises");
                    previous = value;
                }
            }
            Assert.That(ControlEase.Rise(0.5, ControlEaseCurve.EaseIn), Is.EqualTo(0.25).Within(1e-12));
            Assert.That(ControlEase.Rise(0.5, ControlEaseCurve.EaseOut), Is.EqualTo(0.75).Within(1e-12));
            Assert.That(ControlEase.Rise(0.5, ControlEaseCurve.EaseInOut), Is.EqualTo(0.5).Within(1e-12));
            Assert.That(ControlEase.Rise(double.NaN, ControlEaseCurve.Linear), Is.EqualTo(0.0));
        }

        [Test]
        public void Ease_RejectsAnUnknownCurve()
        {
            Assert.That(ControlOpSignatures.TryCreate(ControlOpcode.Ease, ControlValueType.Float, 0,
                new[] { 9f, 0f }, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(nameof(ControlEaseCurve)));
            Assert.That(ControlOpSignatures.TryCreate(ControlOpcode.Ease, ControlValueType.Vector3, 0,
                ReadOnlySpan<float>.Empty, out _, out _), Is.False, "float only");
        }

        [Test]
        public void Curve_ReadsItsSamplesBetweenInMinAndInMax()
        {
            // A triangle: 0, 1, 0.
            ControlGraphExecutor curve = Single(ControlOpcode.Curve, 3f, 0f, 1f, 0f);
            Assert.That(Run(curve, 0f, 0f, 1f), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(Run(curve, 0.25f, 0f, 1f), Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(Run(curve, 0.5f, 0f, 1f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(Run(curve, 0.75f, 0f, 1f), Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(Run(curve, 1f, 0f, 1f), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(Run(curve, 5f, 0f, 1f), Is.EqualTo(0f).Within(1e-6f), "clamped above");
            Assert.That(Run(curve, -5f, 0f, 1f), Is.EqualTo(0f).Within(1e-6f), "clamped below");
            // In 3 between 2 and 4 is the middle; a reversed range reads the curve backwards.
            Assert.That(Run(curve, 3f, 2f, 4f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(Run(curve, 2.5f, 4f, 2f), Is.EqualTo(0.5f).Within(1e-6f));

            ControlGraphExecutor line = Single(ControlOpcode.Curve, 0f);
            Assert.That(Run(line, 0.3f, 0f, 1f), Is.EqualTo(0.3f).Within(1e-6f), "no samples is a straight line");

            Assert.That(ControlOpSignatures.TryCreate(ControlOpcode.Curve, ControlValueType.Float, 0,
                new[] { 3f, 0f, 1f }, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("sample"));
        }

        [Test]
        public void RampTo_RisesAsTheMomentApproaches()
        {
            ControlGraphExecutor ramp = Single(ControlOpcode.RampTo, (float)ControlEaseCurve.Linear);
            Assert.That(Run(ramp, 8f, 4f), Is.EqualTo(0f), "further away than Length");
            Assert.That(Run(ramp, 4f, 4f), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(Run(ramp, 3f, 4f), Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(Run(ramp, 1f, 4f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Run(ramp, 0f, 4f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(Run(ramp, 1f, 0f), Is.EqualTo(0f), "no length: a step at the moment");
            Assert.That(Run(ramp, 0f, 0f), Is.EqualTo(1f));
            Assert.That(Run(ramp, float.PositiveInfinity, 4f), Is.EqualTo(0f), "nothing ahead");

            ControlGraphExecutor eased = Single(ControlOpcode.RampTo, (float)ControlEaseCurve.EaseIn);
            Assert.That(Run(eased, 2f, 4f), Is.EqualTo(0.25f).Within(1e-6f));
        }

        [Test]
        public void RampFrom_FallsAfterTheMoment()
        {
            ControlGraphExecutor ramp = Single(ControlOpcode.RampFrom, (float)ControlEaseCurve.Linear);
            Assert.That(Run(ramp, 0f, 4f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(Run(ramp, 1f, 4f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Run(ramp, 4f, 4f), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(Run(ramp, 9f, 4f), Is.EqualTo(0f));
            Assert.That(Run(ramp, -1f, 4f), Is.EqualTo(0f), "before the moment");
            Assert.That(Run(ramp, 0f, 0f), Is.EqualTo(1f));
            Assert.That(Run(ramp, 0.1f, 0f), Is.EqualTo(0f));

            ControlGraphExecutor eased = Single(ControlOpcode.RampFrom, (float)ControlEaseCurve.EaseOut);
            // Fall with ease-out is 1 - (1 - (1 - u)^2) = (1 - u)^2.
            Assert.That(Run(eased, 2f, 4f), Is.EqualTo(0.25f).Within(1e-6f));
        }

        [Test]
        public void PulseShape_BuildsAnEnvelopeAroundThePreviousAndNextMoments()
        {
            ControlGraphExecutor pulse = Single(ControlOpcode.PulseShape,
                (float)ControlEaseCurve.Linear, (float)ControlEaseCurve.Linear);
            // Inputs: Since, Until, Attack, Hold, Decay, Previous Strength, Next Strength.
            const float attack = 0.1f, hold = 0.2f, decay = 0.4f;
            Assert.That(Run(pulse, 5f, 5f, attack, hold, decay, 1f, 1f), Is.EqualTo(0f), "far from both");
            Assert.That(Run(pulse, 5f, 0.05f, attack, hold, decay, 1f, 1f), Is.EqualTo(0.5f).Within(1e-5f), "half way up the attack");
            Assert.That(Run(pulse, 5f, 0f, attack, hold, decay, 1f, 1f), Is.EqualTo(1f).Within(1e-5f), "the attack ends on the moment");
            Assert.That(Run(pulse, 0f, 5f, attack, hold, decay, 1f, 1f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(Run(pulse, 0.2f, 5f, attack, hold, decay, 1f, 1f), Is.EqualTo(1f).Within(1e-5f), "held");
            Assert.That(Run(pulse, 0.4f, 5f, attack, hold, decay, 1f, 1f), Is.EqualTo(0.5f).Within(1e-5f), "half way down the decay");
            Assert.That(Run(pulse, 0.61f, 5f, attack, hold, decay, 1f, 1f), Is.EqualTo(0f), "over");
            // Strengths scale each side; the larger side wins.
            Assert.That(Run(pulse, 0.4f, 0.05f, attack, hold, decay, 0.5f, 0.8f), Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(Run(pulse, 0.4f, 0.05f, attack, hold, decay, 1f, 0.2f), Is.EqualTo(0.5f).Within(1e-5f));
            // No attack: a step up at the moment.
            Assert.That(Run(pulse, 5f, 0.01f, 0f, hold, decay, 1f, 1f), Is.EqualTo(0f));
            Assert.That(Run(pulse, 5f, 0f, 0f, hold, decay, 1f, 1f), Is.EqualTo(1f));
        }

        [Test]
        public void FractFloorModuloQuantise_HandleNegativeValues()
        {
            ControlGraphExecutor fract = Single(ControlOpcode.Fract);
            Assert.That(Run(fract, 2.75f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Run(fract, -0.25f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Run(fract, 3f), Is.EqualTo(0f));

            ControlGraphExecutor floor = Single(ControlOpcode.Floor);
            Assert.That(Run(floor, 2.75f), Is.EqualTo(2f));
            Assert.That(Run(floor, -0.25f), Is.EqualTo(-1f));

            ControlGraphExecutor modulo = Single(ControlOpcode.Modulo);
            Assert.That(Run(modulo, 7.5f, 4f), Is.EqualTo(3.5f).Within(1e-6f));
            Assert.That(Run(modulo, -1f, 4f), Is.EqualTo(3f).Within(1e-6f));
            Assert.That(Run(modulo, 7.5f, 0f), Is.EqualTo(0f), "no divisor");

            ControlGraphExecutor floorSteps = Single(ControlOpcode.Quantise, (float)ControlQuantiseMode.Floor);
            Assert.That(Run(floorSteps, 0.9f, 0.25f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Run(floorSteps, -0.1f, 0.25f), Is.EqualTo(-0.25f).Within(1e-6f));
            Assert.That(Run(floorSteps, 0.9f, 0f), Is.EqualTo(0.9f).Within(1e-6f), "no step passes the value");
            ControlGraphExecutor nearest = Single(ControlOpcode.Quantise, (float)ControlQuantiseMode.Round);
            Assert.That(Run(nearest, 0.9f, 0.25f), Is.EqualTo(1f).Within(1e-6f));
            ControlGraphExecutor ceiling = Single(ControlOpcode.Quantise, (float)ControlQuantiseMode.Ceiling);
            Assert.That(Run(ceiling, 0.6f, 0.25f), Is.EqualTo(0.75f).Within(1e-6f));
        }

        [Test]
        public void Phase_CyclesWithThePosition()
        {
            ControlGraphExecutor phase = Single(ControlOpcode.Phase);
            Assert.That(Run(phase, 3.25f, 1f, 0f), Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(Run(phase, 3.25f, 0.5f, 0f), Is.EqualTo(0.625f).Within(1e-6f), "one cycle every two");
            Assert.That(Run(phase, 3.25f, 2f, 0f), Is.EqualTo(0.5f).Within(1e-6f), "two cycles each");
            Assert.That(Run(phase, 3.25f, 1f, 0.5f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Run(phase, -0.25f, 1f, 0f), Is.EqualTo(0.75f).Within(1e-6f));
        }

        // ---- Grid Trigger ------------------------------------------------------

        private ControlGraphExecutor Grid(float division, float offset = 0f, float maximum = 8f)
        {
            var builder = new ControlGraphBuilder();
            int position = builder.AddInput("position", ControlSignalKind.Continuous, ControlValueType.Float);
            int grid = builder.AddOperation(ControlOpcode.GridTrigger, ControlValueType.Float, 0, new[] { maximum });
            builder.Connect(position, grid, "Position");
            builder.SetInputDefault(grid, "Division", division);
            builder.SetInputDefault(grid, "Offset", offset);
            int output = builder.AddOutput("steps", ControlSignalKind.Event, ControlValueType.Float);
            builder.Connect(grid, 0, output, 0);
            return _graphs.Executor(builder);
        }

        /// <summary>Plays position = rate * time and collects (time, step) of every event.</summary>
        private static List<(double Time, float Step)> PlayGrid(ControlGraphExecutor executor, double rate, int frameRate,
            double from, double to)
        {
            var events = new List<(double, float)>();
            double dt = 1.0 / frameRate;
            int frames = (int)Math.Round((to - from) * frameRate);
            for (int frame = 0; frame <= frames; frame++)
            {
                double time = from + frame * dt;
                executor.SetInput(0, (float)(rate * time));
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Seek(time) : ControlTestGraphs.Forward(time, dt));
                for (int e = 0; e < executor.GetOutputEventCount(0); e++)
                {
                    float step = executor.GetOutputEvent(0, e, out float offset)[0];
                    Assert.That(offset, Is.LessThanOrEqualTo(0f));
                    Assert.That(offset, Is.GreaterThanOrEqualTo(-(float)dt - 1e-6f));
                    events.Add((time + offset, step));
                }
            }
            return events;
        }

        [Test]
        public void GridTrigger_FiresOnTheSameGridLinesAtAnyFrameRate()
        {
            // A beat position at 120 bpm, in sixteenths: a line every 0.125 s.
            List<(double Time, float Step)> slow = PlayGrid(Grid(0.25f), 2.0, 30, 0.0, 4.0);
            List<(double Time, float Step)> fast = PlayGrid(Grid(0.25f), 2.0, 144, 0.0, 4.0);

            Assert.That(slow.Count, Is.EqualTo(32), "lines at 0.125 s ... 4 s; the line at the start does not fire");
            Assert.That(fast.Count, Is.EqualTo(slow.Count));
            for (int index = 0; index < slow.Count; index++)
            {
                Assert.That(slow[index].Step, Is.EqualTo((float)(index + 1)));
                Assert.That(fast[index].Step, Is.EqualTo(slow[index].Step));
                Assert.That(slow[index].Time, Is.EqualTo((index + 1) * 0.125).Within(1e-4), "placed within the frame");
                Assert.That(fast[index].Time, Is.EqualTo(slow[index].Time).Within(1e-4));
            }
        }

        [Test]
        public void GridTrigger_AppliesItsOffset()
        {
            // Lines at 0.5, 1.5, 2.5 of the position: off-beats.
            List<(double Time, float Step)> events = PlayGrid(Grid(1f, 0.5f), 1.0, 60, 0.0, 3.0);
            Assert.That(events.Count, Is.EqualTo(3));
            Assert.That(events[0].Time, Is.EqualTo(0.5).Within(1e-4));
            Assert.That(events[0].Step, Is.EqualTo(0f));
            Assert.That(events[2].Time, Is.EqualTo(2.5).Within(1e-4));
            Assert.That(events[2].Step, Is.EqualTo(2f));
        }

        [Test]
        public void GridTrigger_FiresNothingOnSeeksInReverseOrOnJumps()
        {
            ControlGraphExecutor executor = Grid(1f, 0f, 4f);
            const double dt = 1.0 / 60;

            executor.SetInput(0, 0.5f);
            executor.Evaluate(ControlTestGraphs.Initial(0));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0));

            // A seek across many lines.
            executor.SetInput(0, 10.5f);
            executor.Evaluate(ControlTestGraphs.Seek(5));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0), "seek");

            // Forward across one line.
            executor.SetInput(0, 11.25f);
            executor.Evaluate(ControlTestGraphs.Forward(5 + dt, dt));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(1));
            Assert.That(executor.GetOutputEvent(0, 0, out float offset)[0], Is.EqualTo(11f));
            Assert.That(offset, Is.EqualTo(-(float)dt * (1f - 0.5f / 0.75f)).Within(1e-5f));

            // Backwards across it.
            executor.SetInput(0, 10.75f);
            executor.Evaluate(ControlTestGraphs.Reverse(5, dt));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0), "reverse");

            // A position that jumps on a forward frame (another clip took over): more lines than the limit.
            executor.SetInput(0, 30.5f);
            executor.Evaluate(ControlTestGraphs.Forward(5 + dt, dt));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0), "a jump is not a run of steps");

            // A position that falls on a forward frame.
            executor.SetInput(0, 2.5f);
            executor.Evaluate(ControlTestGraphs.Forward(5 + 2 * dt, dt));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0));

            // Up to the limit in one frame is a run of steps.
            executor.SetInput(0, 6.25f);
            executor.Evaluate(ControlTestGraphs.Forward(5 + 3 * dt, dt));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(4));
            Assert.That(executor.GetOutputEvent(0, 0, out float first)[0], Is.EqualTo(3f));
            Assert.That(executor.GetOutputEvent(0, 3, out float last)[0], Is.EqualTo(6f));
            Assert.That(first, Is.LessThan(last), "sorted by time");
        }

        [Test]
        public void GridTrigger_FollowsADrivenDivision()
        {
            var builder = new ControlGraphBuilder();
            int position = builder.AddInput("position", ControlSignalKind.Continuous, ControlValueType.Float);
            int division = builder.AddInput("division", ControlSignalKind.Continuous, ControlValueType.Float);
            int grid = builder.AddOperation(ControlOpcode.GridTrigger, ControlValueType.Float);
            builder.Connect(position, grid, "Position");
            builder.Connect(division, grid, "Division");
            int output = builder.AddOutput("steps", ControlSignalKind.Event, ControlValueType.Float);
            builder.Connect(grid, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(0, 0.1f);
            executor.SetInput(1, 0.5f);
            executor.Evaluate(ControlTestGraphs.Initial());
            executor.SetInput(0, 0.6f);
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(1), "a line at 0.5");

            executor.SetInput(0, 0.9f);
            executor.SetInput(1, 0f);
            executor.Evaluate(ControlTestGraphs.Forward(0.2, 0.1));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0), "no division, no grid");
        }

        // ---- Event Gate ----------------------------------------------------------

        [Test]
        public void EventGate_PassesEventsWhileTheGateIsOpen()
        {
            var builder = new ControlGraphBuilder();
            int events = builder.AddInput("events", ControlSignalKind.Event, ControlValueType.Vector2);
            int gate = builder.AddInput("gate", ControlSignalKind.Continuous, ControlValueType.Float);
            int op = builder.AddOperation(ControlOpcode.EventGate, ControlValueType.Vector2, 0, new[] { 0.5f });
            builder.Connect(events, op, "In");
            builder.Connect(gate, op, "Gate");
            int output = builder.AddOutput("out", ControlSignalKind.Event, ControlValueType.Vector2);
            builder.Connect(op, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            executor.SetInput(1, 0f);
            executor.AddInputEvent(0, -0.01f, new UnityEngine.Vector2(1, 2));
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(0), "closed");
            executor.ClearInputEvents();

            executor.SetInput(1, 1f);
            executor.AddInputEvent(0, -0.01f, new UnityEngine.Vector2(3, 4));
            executor.AddInputEvent(0, -0.002f, new UnityEngine.Vector2(5, 6));
            executor.Evaluate(ControlTestGraphs.Forward(0.02, 0.02));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(2), "open");
            ReadOnlySpan<float> payload = executor.GetOutputEvent(0, 1, out float offset);
            Assert.That(payload[0], Is.EqualTo(5f));
            Assert.That(payload[1], Is.EqualTo(6f));
            Assert.That(offset, Is.EqualTo(-0.002f), "offsets pass unchanged");
            executor.ClearInputEvents();

            executor.SetInput(1, 0.5f);
            executor.AddInputEvent(0, 0f, new UnityEngine.Vector2(7, 8));
            executor.Evaluate(ControlTestGraphs.Forward(0.04, 0.02));
            Assert.That(executor.GetOutputEventCount(0), Is.EqualTo(1), "at the threshold is open");
        }

        // ---- Shared properties -----------------------------------------------------

        [Test]
        public void ShapingValues_DependOnTheInputsAlone()
        {
            // Ramp To then Ease: the value after a seek, in reverse and in forward play is the same.
            var builder = new ControlGraphBuilder();
            int until = builder.AddInput("until", ControlSignalKind.Continuous, ControlValueType.Float);
            int ramp = builder.AddOperation(ControlOpcode.RampTo, ControlValueType.Float, 0, new[] { (float)ControlEaseCurve.EaseIn });
            int phase = builder.AddOperation(ControlOpcode.Phase, ControlValueType.Float);
            int add = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            builder.Connect(until, ramp, "Until");
            builder.SetInputDefault(ramp, "Length", 2f);
            builder.Connect(until, phase, "Position");
            builder.Connect(ramp, 0, add, 0);
            builder.Connect(phase, 0, add, 1);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(add, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            float At(float value, ControlFrameHeader header)
            {
                executor.SetInput(0, value);
                executor.Evaluate(header);
                return executor.GetFloat(0);
            }

            At(1.9f, ControlTestGraphs.Initial());
            float forward = At(1.3f, ControlTestGraphs.Forward(0.1, 0.1));
            At(0.2f, ControlTestGraphs.Forward(0.2, 0.1));
            float reverse = At(1.3f, ControlTestGraphs.Reverse(0.1, 0.1));
            float seek = At(1.3f, ControlTestGraphs.Seek(7));
            Assert.That(reverse, Is.EqualTo(forward));
            Assert.That(seek, Is.EqualTo(forward));
        }

        [Test]
        public void ShapingEvaluation_DoesNotAllocate()
        {
            var builder = new ControlGraphBuilder();
            int position = builder.AddInput("position", ControlSignalKind.Continuous, ControlValueType.Float);
            int gateValue = builder.AddInput("gate", ControlSignalKind.Continuous, ControlValueType.Float);
            int grid = builder.AddOperation(ControlOpcode.GridTrigger, ControlValueType.Float);
            int gate = builder.AddOperation(ControlOpcode.EventGate, ControlValueType.Float);
            int pulse = builder.AddOperation(ControlOpcode.PulseShape, ControlValueType.Float);
            int curve = builder.AddOperation(ControlOpcode.Curve, ControlValueType.Float, 0, new[] { 3f, 0f, 1f, 0f });
            int ease = builder.AddOperation(ControlOpcode.Ease, ControlValueType.Float);
            int quantise = builder.AddOperation(ControlOpcode.Quantise, ControlValueType.Float);
            builder.Connect(position, grid, "Position");
            builder.SetInputDefault(grid, "Division", 0.25f);
            builder.Connect(grid, 0, gate, 0);
            builder.Connect(gateValue, gate, "Gate");
            builder.Connect(position, pulse, "Since");
            builder.Connect(pulse, 0, curve, 0);
            builder.Connect(curve, 0, ease, 0);
            builder.Connect(ease, 0, quantise, 0);
            int events = builder.AddOutput("events", ControlSignalKind.Event, ControlValueType.Float);
            int value = builder.AddOutput("value", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(gate, 0, events, 0);
            builder.Connect(quantise, 0, value, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);

            const double dt = 1.0 / 60;
            executor.SetInput(1, 1f);
            for (int frame = 0; frame < 30; frame++)
            {
                executor.SetInput(0, (float)(frame * dt * 2));
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame * dt, dt));
            }
            int fired = 0;
            using AllocationMeter meter = AllocationMeter.Start();
            for (int frame = 30; frame < 330; frame++)
            {
                executor.SetInput(0, (float)(frame * dt * 2));
                executor.Evaluate(ControlTestGraphs.Forward(frame * dt, dt));
                fired += executor.GetOutputEventCount(0);
            }
            long allocated = meter.Bytes;
            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(fired, Is.EqualTo(40), "sixteenths of a position moving at 2 per second, for 5 s");
        }
    }
}
