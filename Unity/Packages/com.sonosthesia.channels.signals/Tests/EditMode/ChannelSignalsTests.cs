using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals;
using Sonosthesia.Testing;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels.Signals.Tests
{
    /// <summary>
    /// Channel Signals (plan M7, Design §12.2): every signal of the table against the channel,
    /// each reduce rule on each type it fits, the problems, the order components are enabled in,
    /// a table that grows, Edit Mode, and the allocation of a busy frame.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ChannelSignalsTests : BridgeFixture
    {
        // ---------------------------------------------------------------- names

        [Test]
        public void Names_WrittenByTheHelpers_ReadBack()
        {
            void Check(string name, ChannelRequestKind kind, string signal, int strand = -1, string payload = null)
            {
                Assert.That(ChannelRequestNames.TryParse(name, out ChannelRequest request, out string error), Is.True, error);
                Assert.That(request.Channel, Is.EqualTo("pads"), name);
                Assert.That(request.Kind, Is.EqualTo(kind), name);
                Assert.That(request.Signal, Is.EqualTo(signal), name);
                Assert.That(request.Strand, Is.EqualTo(strand), name);
                Assert.That(request.Payload, Is.EqualTo(payload), name);
            }

            Assert.That(ChannelRequestNames.Count("pads"), Is.EqualTo("channel:pads.count"));
            Assert.That(ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Max), Is.EqualTo("channel:pads.level;reduce=max"));
            Assert.That(ChannelRequestNames.Strand("pads", "gate", 3), Is.EqualTo("channel:pads.gate;strand=3"));
            Assert.That(ChannelRequestNames.Begun("pads", "level"), Is.EqualTo("channel:pads.begun;payload=level"));
            Assert.That(ChannelRequestNames.Begun("pads", " "), Is.EqualTo("channel:pads.begun"), "a blank payload is left out");
            Assert.That(ChannelRequestNames.StrandEnd("pads", 2), Is.EqualTo("channel:pads.end;strand=2"));
            Assert.That(ChannelRequestNames.Stream("level"), Is.EqualTo("stream:level"));

            Check(ChannelRequestNames.Count("pads"), ChannelRequestKind.Count, "count");
            Check(ChannelRequestNames.Refused("pads"), ChannelRequestKind.Refused, "refused");
            Check(ChannelRequestNames.Stolen("pads"), ChannelRequestKind.Stolen, "stolen");
            Check(ChannelRequestNames.Begun("pads", "level"), ChannelRequestKind.Begun, "begun", payload: "level");
            Check(ChannelRequestNames.Ended("pads"), ChannelRequestKind.Ended, "ended");
            Check(ChannelRequestNames.Strand("pads", "level", 7), ChannelRequestKind.StrandValue, "level", 7);
            Check(ChannelRequestNames.Strand("pads", "age", 0), ChannelRequestKind.StrandValue, "age", 0);
            Check(ChannelRequestNames.StrandBegin("pads", 1, "level"), ChannelRequestKind.StrandBegin, "begin", 1, "level");
            Check(ChannelRequestNames.StrandEnd("pads", 4), ChannelRequestKind.StrandEnd, "end", 4);
            foreach (ChannelReduce rule in Enum.GetValues(typeof(ChannelReduce)))
            {
                string name = ChannelRequestNames.Reduced("pads", "level", rule);
                Check(name, ChannelRequestKind.Reduced, "level");
                ChannelRequestNames.TryParse(name, out ChannelRequest request, out _);
                Assert.That(request.Reduce, Is.EqualTo(rule));
            }
        }

        [TestCase("channel:pads", "expected")]
        [TestCase("channel:.count", "expected")]
        [TestCase("channel:p@ds.count", "is not a valid channel name")]
        [TestCase("channel:pads.level", "a field is read with")]
        [TestCase("channel:pads.count;strand=1", "takes no")]
        [TestCase("channel:pads.level;reduce=max;strand=0", "not both")]
        [TestCase("channel:pads.level;reduce=median", "is not a rule")]
        [TestCase("channel:pads.level;strand=-1", "is not a strand")]
        [TestCase("channel:pads.begin", "the event of one strand")]
        [TestCase("channel:pads.age", "read on one strand")]
        [TestCase("channel:pads.level;reduce=max;payload=x", "only an event")]
        [TestCase("channel:pads.count;colour=red", "unknown key")]
        public void Names_Malformed_AreRefusedWithTheReason(string name, string reason)
        {
            Assert.That(ChannelRequestNames.TryParse(name, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(reason));
        }

        // ---------------------------------------------------------------- the channel as a whole

        [Test]
        public void CountBegunAndEnded_FollowTheChannel_WithExactOffsetsAndPayloads()
        {
            MakeHub(Row("notes", "velocity:float:fixed"));
            string count = ChannelRequestNames.Count("notes");
            string begun = ChannelRequestNames.Begun("notes");
            string begunVelocity = ChannelRequestNames.Begun("notes", "velocity");
            string ended = ChannelRequestNames.Ended("notes");
            string endedVelocity = ChannelRequestNames.Ended("notes", "velocity");
            Reader(Graph(Value(count), Events(begun), Events(begunVelocity), Events(ended), Events(endedVelocity)));
            ChannelWriter writer = Writer("notes");
            ChannelFieldHandle velocity = Field("notes", "velocity");
            ControlChannel channel = Channel("notes");

            At(1.0);
            StreamId a = writer.Begin(-0.010);
            writer.Set(a, velocity, 0.8f);
            StreamId b = writer.Begin(-0.004);
            writer.Set(b, velocity, 0.5f);
            Step();
            Assert.That(Target.Problems, Is.Empty, string.Join("\n", Target.Problems));
            Assert.That(Float(count), Is.EqualTo(2f));
            float[] expected = channel.Begun.ToArray().Select(e => (float)(e.Time - channel.FrameTime)).OrderBy(o => o).ToArray();
            Assert.That(EventsOf(begun).Select(e => e.offset), Is.EqualTo(expected).Within(1e-6f), "offsets reach the executor unchanged");
            Assert.That(EventsOf(begun).Select(e => e.payload), Is.EqualTo(new[] { 1f, 1f }));
            Assert.That(EventsOf(begunVelocity).Select(e => e.payload), Is.EqualTo(new[] { 0.8f, 0.5f }), "in time order");
            Assert.That(EventsOf(ended), Is.Empty);

            Next(_ => writer.End(a, timeOffset: -0.002));
            Assert.That(Float(count), Is.EqualTo(1f));
            Assert.That(EventsOf(begun), Is.Empty, "events last one evaluation");
            Assert.That(EventsOf(ended).Select(e => e.offset), Is.EqualTo(new[] { (float)(channel.Ended[0].Time - channel.FrameTime) }).Within(1e-6f));
            Assert.That(EventsOf(endedVelocity).Select(e => e.payload), Is.EqualTo(new[] { 0.8f }));
        }

        [Test]
        public void RefusedAndStolen_AreTheChannelsTotals()
        {
            MakeHub(Row("small", "", initial: 2, maximum: 2), Row("steal", "", initial: 2, maximum: 2, whenFull: ChannelFullPolicy.StealOldest));
            Reader(Graph(Value(ChannelRequestNames.Refused("small")), Value(ChannelRequestNames.Stolen("steal")),
                Value(ChannelRequestNames.Count("steal"))));
            ChannelWriter small = Writer("small");
            ChannelWriter steal = Writer("steal");
            Next(_ =>
            {
                small.Begin();
                small.Begin();
                steal.Begin();
                steal.Begin();
            });
            Assert.That(Float(ChannelRequestNames.Refused("small")), Is.Zero);
            Next(_ =>
            {
                small.Begin();
                steal.Begin();
            });
            Assert.That(Float(ChannelRequestNames.Refused("small")), Is.EqualTo(1f));
            Assert.That(Float(ChannelRequestNames.Stolen("steal")), Is.EqualTo(1f));
            Assert.That(Float(ChannelRequestNames.Count("steal")), Is.EqualTo(2f));
            Assert.That(Channel("small").Counters.Refused, Is.EqualTo(1));
            Assert.That(Channel("steal").Counters.Stolen, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- reduce

        private static readonly (string field, ChannelFieldType type)[] TypedFields =
        {
            ("level", ChannelFieldType.Float),
            ("pos", ChannelFieldType.Vector2),
            ("dir", ChannelFieldType.Vector3),
            ("rot", ChannelFieldType.Quaternion),
            ("tint", ChannelFieldType.Color),
            ("key", ChannelFieldType.Id)
        };

        private static float[] Components(object value) => value switch
        {
            float f => new[] { f },
            int i => new[] { (float)i },
            Vector2 v => new[] { v.x, v.y },
            Vector3 v => new[] { v.x, v.y, v.z },
            Quaternion q => new[] { q.x, q.y, q.z, q.w },
            Color c => new[] { c.r, c.g, c.b, c.a },
            _ => throw new ArgumentException(value?.ToString())
        };

        private float[] Read(string name, ChannelFieldType type)
        {
            switch (type)
            {
                case ChannelFieldType.Vector2: return Components(Get<Vector2>(name));
                case ChannelFieldType.Vector3: return Components(Get<Vector3>(name));
                case ChannelFieldType.Quaternion: return Components(Get<Quaternion>(name));
                case ChannelFieldType.Color: return Components(Get<Color>(name));
                default: return new[] { Float(name) };
            }
        }

        private static void Write(ChannelWriter writer, StreamId id, ChannelFieldHandle field, object value)
        {
            switch (value)
            {
                case float f: writer.Set(id, field, f); break;
                case int i: writer.SetId(id, field, i); break;
                case Vector2 v: writer.Set(id, field, v); break;
                case Vector3 v: writer.Set(id, field, v); break;
                case Quaternion q: writer.Set(id, field, q); break;
                case Color c: writer.Set(id, field, c); break;
            }
        }

        [Test]
        public void EveryReduceRule_OnEveryTypeItFits_TakesTheLiveStreamsOnly()
        {
            MakeHub(Row("pads", "level, pos:vector2, dir:vector3, rot:quaternion, tint:color, key:id", tail: 1f));
            List<In> inputs = new();
            List<(string name, string field, ChannelFieldType type, ChannelReduce rule)> requests = new();
            foreach ((string field, ChannelFieldType type) in TypedFields)
            {
                foreach (ChannelReduce rule in Enum.GetValues(typeof(ChannelReduce)))
                {
                    if (!ChannelRequestNames.Fits(rule, type)) continue;
                    string name = ChannelRequestNames.Reduced("pads", field, rule);
                    requests.Add((name, field, type, rule));
                    inputs.Add(Value(name, ChannelRequestNames.ValueTypeOf(type)));
                }
            }
            Assert.That(requests.Count, Is.EqualTo(4 * 6 + 2 + 4), "six rules on four types, two on a rotation, four on an id");
            Reader(Graph(inputs.ToArray()));
            ChannelWriter writer = Writer("pads");

            object[][] streams =
            {
                new object[] { 0.2f, new Vector2(1, 2), new Vector3(1, 0, 3), Quaternion.Euler(0, 30, 0), new Color(0.1f, 0.2f, 0.3f, 1f), 5 },
                new object[] { 0.9f, new Vector2(-1, 4), new Vector3(2, -1, 0), Quaternion.Euler(0, 60, 0), new Color(0.5f, 0.1f, 0.9f, 0.5f), 2 },
                new object[] { 0.5f, new Vector2(3, 0), new Vector3(0, 5, 1), Quaternion.Euler(10, 0, 0), new Color(0.3f, 0.6f, 0f, 1f), 9 },
                new object[] { 100f, new Vector2(100, 100), new Vector3(100, 100, 100), Quaternion.Euler(90, 0, 0), new Color(9, 9, 9, 9), 100 },
            };
            StreamId[] ids = new StreamId[streams.Length];
            void Begin(int s)
            {
                ids[s] = writer.Begin();
                for (int f = 0; f < TypedFields.Length; f++)
                    Write(writer, ids[s], Field("pads", TypedFields[f].field), streams[s][f]);
            }

            Next(_ => Begin(0));
            Next(_ => Begin(1));
            Next(_ =>
            {
                Begin(2);
                Begin(3);
            });
            Next(_ => writer.End(ids[3])); // released, in its tail: not live
            Assert.That(Channel("pads").InUse, Is.EqualTo(4));
            Assert.That(Target.Problems, Is.Empty, string.Join("\n", Target.Problems));

            int[] live = { 0, 1, 2 };
            foreach ((string name, string field, ChannelFieldType type, ChannelReduce rule) in requests)
            {
                int f = Array.FindIndex(TypedFields, t => t.field == field);
                float[][] values = live.Select(s => Components(streams[s][f])).ToArray();
                int width = values[0].Length;
                float[] expected = new float[width];
                for (int c = 0; c < width; c++)
                {
                    IEnumerable<float> column = values.Select(v => v[c]);
                    expected[c] = rule switch
                    {
                        ChannelReduce.Max => column.Max(),
                        ChannelReduce.Min => column.Min(),
                        ChannelReduce.Sum => column.Sum(),
                        ChannelReduce.Mean => column.Average(),
                        ChannelReduce.Latest => values[2][c],
                        _ => values[0][c]
                    };
                }
                Assert.That(Read(name, type), Is.EqualTo(expected).Within(1e-5f), name);
            }
        }

        [Test]
        public void WithNoLiveStream_AReducedFieldIsUnavailable_ExceptASum_AndTheCountIsWritten()
        {
            MakeHub(Row("pads", "level"));
            string count = ChannelRequestNames.Count("pads");
            string max = ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Max);
            string latest = ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Latest);
            string sum = ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Sum);
            string strand = ChannelRequestNames.Strand("pads", "level", 0);
            Reader(Graph(Value(count), Value(max), Value(latest), Value(sum), Value(strand)));
            ChannelWriter writer = Writer("pads");

            Next();
            Assert.That(Float(count), Is.Zero);
            Assert.That(Float(sum), Is.Zero);
            Assert.That(Available(max), Is.False);
            Assert.That(Available(latest), Is.False);
            Assert.That(Available(strand), Is.False);

            StreamId id = default;
            Next(_ =>
            {
                id = writer.Begin();
                writer.Set(id, Field("pads", "level"), 0.4f);
            });
            Assert.That(Float(max), Is.EqualTo(0.4f));
            Assert.That(Float(strand), Is.EqualTo(0.4f));

            Next(_ => writer.End(id));
            Next();
            Assert.That(Float(count), Is.Zero);
            Assert.That(Available(max), Is.False, "unavailable again: the value is not held");
            Assert.That(Float(sum), Is.Zero);
        }

        // ---------------------------------------------------------------- strands

        [Test]
        public void StrandValuesAndEvents_FollowTheirStrand()
        {
            MakeHub(Row("pads", "level", initial: 4, maximum: 8, tail: 0.5f));
            string level0 = ChannelRequestNames.Strand("pads", "level", 0);
            string level1 = ChannelRequestNames.Strand("pads", "level", 1);
            string gate = ChannelRequestNames.Strand("pads", "gate", 0);
            string active = ChannelRequestNames.Strand("pads", "active", 0);
            string age = ChannelRequestNames.Strand("pads", "age", 0);
            string release = ChannelRequestNames.Strand("pads", "release", 0);
            string begin0 = ChannelRequestNames.StrandBegin("pads", 0);
            string end0 = ChannelRequestNames.StrandEnd("pads", 0);
            string begin1 = ChannelRequestNames.StrandBegin("pads", 1, "level");
            string beyond = ChannelRequestNames.Strand("pads", "level", 7);
            Reader(Graph(Value(level0), Value(level1), Value(gate), Value(active), Value(age), Value(release),
                Events(begin0), Events(end0), Events(begin1), Value(beyond)));
            ChannelWriter writer = Writer("pads");
            ChannelFieldHandle level = Field("pads", "level");

            StreamId a = default;
            Next(_ =>
            {
                a = writer.Begin(-0.005);
                writer.Set(a, level, 0.3f);
            });
            Assert.That(Target.Problems, Is.Empty, string.Join("\n", Target.Problems));
            Assert.That(Float(level0), Is.EqualTo(0.3f));
            Assert.That(Float(gate), Is.EqualTo(1f));
            Assert.That(Float(active), Is.EqualTo(1f));
            Assert.That(Float(age), Is.EqualTo(0.005f).Within(1e-5f));
            Assert.That(Float(release), Is.Zero);
            Assert.That(EventsOf(begin0).Select(e => e.offset), Is.EqualTo(new[] { -0.005f }).Within(1e-6f));
            Assert.That(Available(level1), Is.False, "strand 1 is free");
            Assert.That(Available(beyond), Is.False, "a strand beyond the table is not in use");

            Next(_ =>
            {
                StreamId b = writer.Begin();
                writer.Set(b, level, 0.7f);
            });
            Assert.That(Float(level1), Is.EqualTo(0.7f));
            Assert.That(EventsOf(begin1).Select(e => e.payload), Is.EqualTo(new[] { 0.7f }));
            Assert.That(EventsOf(begin0), Is.Empty);

            Next(_ => writer.End(a));
            Assert.That(EventsOf(end0), Has.Count.EqualTo(1));
            Next();
            Assert.That(Float(gate), Is.Zero, "released");
            Assert.That(Float(active), Is.EqualTo(1f), "in its tail");
            Assert.That(Float(release), Is.EqualTo((float)Frame).Within(1e-5f));
            Assert.That(Float(level0), Is.EqualTo(0.3f), "values are read during the tail");
            Assert.That(Available(beyond), Is.False);
        }

        [Test]
        public void AStreamBeyondTheStrandsRead_IsReportedOnce()
        {
            MakeHub(Row("pads", "level", initial: 4, maximum: 8));
            Reader(Graph(Value(ChannelRequestNames.Strand("pads", "level", 0)), Value(ChannelRequestNames.Strand("pads", "level", 1))));
            ChannelWriter writer = Writer("pads");
            Next(_ =>
            {
                writer.Begin();
                writer.Begin();
            });
            Assert.That(Target.Problems, Is.Empty);
            Next(_ => writer.Begin());
            Next(_ => writer.Begin());
            Assert.That(CountOf("beyond the 2 strands"), Is.EqualTo(1), string.Join("\n", Target.Problems));
        }

        // ---------------------------------------------------------------- problems

        [Test]
        public void EachProblem_IsReportedOnce_AndTheOtherInputsStillWork()
        {
            MakeHub(Row("notes", "level, pos:vector2, rot:quaternion"));
            string good = ChannelRequestNames.Count("notes");
            string goodField = ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Max);
            Reader(Graph(
                Value(good),
                Value(goodField),
                Value("channel:notes.level"),                                     // neither reduce nor strand
                Value(ChannelRequestNames.Count("ghost")),                        // no such channel
                Value(ChannelRequestNames.Reduced("notes", "nothing", ChannelReduce.Max)), // no such field
                Value(ChannelRequestNames.Begun("notes")),                        // an event read as a value
                Value(ChannelRequestNames.Reduced("notes", "pos", ChannelReduce.Latest)),  // a vector2 read as a float
                Value(ChannelRequestNames.Reduced("notes", "rot", ChannelReduce.Max), ControlValueType.Quaternion), // max of a rotation
                Events(ChannelRequestNames.Begun("notes", "pos"))));             // a payload that is not a float
            ChannelWriter writer = Writer("notes");
            Next(_ =>
            {
                StreamId id = writer.Begin();
                writer.Set(id, Field("notes", "level"), 0.6f);
            });

            string[] expected =
            {
                "a field is read with",
                "'ghost'",
                "has no field 'nothing'",
                "'channel:notes.begun' is Continuous",
                "'channel:notes.pos;reduce=latest' is Continuous float",
                "'max' does not fit the quaternion",
                "the payload 'pos' is a vector2",
            };
            foreach (string part in expected)
                Assert.That(CountOf(part), Is.EqualTo(1), $"'{part}' once in:\n{string.Join("\n", Target.Problems)}");
            Assert.That(Target.Problems, Has.Count.EqualTo(expected.Length), string.Join("\n", Target.Problems));
            Assert.That(Signals.RequestCount, Is.EqualTo(9), "every input of the namespace is claimed");
            Assert.That(Signals.UsableCount, Is.EqualTo(2));
            Assert.That(Float(good), Is.EqualTo(1f));
            Assert.That(Float(goodField), Is.EqualTo(0.6f));
        }

        [Test]
        public void AHubChange_ResolvesAgain_AndClearsTheProblemsItSettles()
        {
            MakeHub(Row("notes", ""));
            string level = ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Max);
            Reader(Graph(Value(level), Value(ChannelRequestNames.Count("notes"))));
            Next();
            Assert.That(CountOf("has no field 'level'"), Is.EqualTo(1));

            Hub.SetDeclarations(new[] { Row("notes", "level") });
            ChannelWriter writer = Writer("notes");
            Next(_ =>
            {
                StreamId id = writer.Begin();
                writer.Set(id, Field("notes", "level"), 0.25f);
            });
            Assert.That(Target.Problems, Is.Empty, "the target was rebuilt, the problem went");
            Assert.That(Float(level), Is.EqualTo(0.25f));

            Hub.SetDeclarations(new[] { Row("other", "level") });
            Next();
            Assert.That(CountOf("'notes' is not declared"), Is.EqualTo(1), string.Join("\n", Target.Problems));
            Assert.That(Available(level), Is.False);
        }

        // ---------------------------------------------------------------- order

        private static readonly int[][] Orders =
        {
            new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 }
        };

        [Test]
        public void HubSourceAndTarget_EnabledInAnyOrder_GiveTheSameOutputs([NUnit.Framework.Range(0, 5)] int order)
        {
            string count = ChannelRequestNames.Count("notes");
            string max = ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Max);
            string begun = ChannelRequestNames.Begun("notes", "level");
            CompiledControlGraph graph = Graph(Value(count), Value(max), Events(begun));
            MakeHub(Row("notes", "level"));
            Reader(graph);
            Behaviour[] components = { Hub, Signals, Target };
            foreach (Behaviour component in components)
                component.enabled = false;
            foreach (int index in Orders[order])
                components[index].enabled = true;

            ChannelWriter writer = Writer("notes");
            ChannelFieldHandle level = Field("notes", "level");
            Next(_ => writer.Set(writer.Begin(), level, 0.3f));
            Next(_ => writer.Set(writer.Begin(), level, 0.6f));
            Assert.That(Target.Problems, Is.Empty, string.Join("\n", Target.Problems));
            Assert.That(Float(count), Is.EqualTo(2f));
            Assert.That(Float(max), Is.EqualTo(0.6f));
            Assert.That(EventsOf(begun).Select(e => e.payload), Is.EqualTo(new[] { 0.6f }));
        }

        [Test]
        public void AHubEnabledAfterTheTarget_IsReadFromTheNextFrame()
        {
            MakeHub(Row("notes", "level"));
            Hub.enabled = false;
            string count = ChannelRequestNames.Count("notes");
            Reader(Graph(Value(count)));
            At(1.0);
            Signals.Refresh();
            Target.Evaluate(ControlFrameHeader.Forward(Time, Frame));
            Assert.That(Available(count), Is.False);
            Assert.That(CountOf("no hub"), Is.EqualTo(1), string.Join("\n", Target.Problems));

            Hub.enabled = true;
            Next();
            Assert.That(Float(count), Is.Zero);
            Assert.That(Target.Problems, Is.Empty);
        }

        // ---------------------------------------------------------------- growth, Edit Mode, allocation

        [Test]
        public void ATableThatGrows_UnderTheTarget_IsReadRight()
        {
            MakeHub(Row("notes", "level", initial: 4, maximum: 256));
            string count = ChannelRequestNames.Count("notes");
            string sum = ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Sum);
            string oldest = ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Oldest);
            Reader(Graph(Value(count), Value(sum), Value(oldest)));
            ChannelWriter writer = Writer("notes");
            ChannelFieldHandle level = Field("notes", "level");
            Queue<(StreamId id, float level)> live = new();
            for (int frame = 0; frame < 40; frame++)
            {
                Next(_ =>
                {
                    for (int k = 0; k < 3; k++)
                    {
                        StreamId id = writer.Begin();
                        float value = frame + k * 0.25f;
                        writer.Set(id, level, value);
                        live.Enqueue((id, value));
                    }
                    while (live.Count > 60)
                        writer.End(live.Dequeue().id);
                });
                Assert.That(Float(count), Is.EqualTo(live.Count), $"frame {frame}");
                Assert.That(Float(sum), Is.EqualTo(live.Sum(s => s.level)).Within(1e-3f), $"frame {frame}");
                Assert.That(Float(oldest), Is.EqualTo(live.Peek().level), $"frame {frame}");
            }
            Assert.That(Channel("notes").Capacity, Is.GreaterThanOrEqualTo(60), "the table grew from 4");
        }

        [Test]
        public void InEditMode_WithAHubOnTheGameClock_TheNamesResolve_TheProblemsShow_TheInputsAreUnavailable()
        {
            MakeHub(ChannelClockMode.Game, Row("notes", "level"));
            string count = ChannelRequestNames.Count("notes");
            string max = ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Max);
            string ghost = ChannelRequestNames.Count("ghost");
            Reader(Graph(Value(count), Value(max), Value(ghost)));
            Signals.Refresh();
            Target.Evaluate(ControlFrameHeader.Forward(1.0, Frame));
            Assert.That(Signals.UsableCount, Is.EqualTo(2), "the names resolve");
            Assert.That(CountOf("'ghost'"), Is.EqualTo(1), "the problems show");
            Assert.That(Target.Problems, Has.Count.EqualTo(1));
            Assert.That(Available(count), Is.False, "no hub steps in Edit Mode: nothing is written");
            Assert.That(Available(max), Is.False);
        }

        [Test]
        public void ABusyFrame_With64StreamsFiveFieldsAndEvents_AllocatesNothing()
        {
            MakeHub(Row("notes", "level, x, y, pos:vector2, tint:color", initial: 128, maximum: 128));
            CompiledControlGraph graph = Graph(
                Value(ChannelRequestNames.Count("notes")),
                Events(ChannelRequestNames.Begun("notes")),
                Events(ChannelRequestNames.Ended("notes", "level")),
                Value(ChannelRequestNames.Reduced("notes", "level", ChannelReduce.Max)),
                Value(ChannelRequestNames.Reduced("notes", "x", ChannelReduce.Mean)),
                Value(ChannelRequestNames.Reduced("notes", "pos", ChannelReduce.Latest), ControlValueType.Vector2),
                Value(ChannelRequestNames.Reduced("notes", "tint", ChannelReduce.Sum), ControlValueType.Color),
                Value(ChannelRequestNames.Strand("notes", "y", 3)),
                Value(ChannelRequestNames.Strand("notes", "gate", 0)),
                Events(ChannelRequestNames.StrandBegin("notes", 1)));
            Reader(graph);
            ChannelWriter writer = Writer("notes");
            ChannelFieldHandle level = Field("notes", "level");
            ChannelFieldHandle x = Field("notes", "x");
            ChannelFieldHandle pos = Field("notes", "pos");
            ChannelFieldHandle tint = Field("notes", "tint");
            StreamId[] ring = new StreamId[64];
            int next = 0;
            int frame = 0;
            Action<double> writes = _ =>
            {
                for (int k = 0; k < 2; k++)
                {
                    if (ring[next].IsValid) writer.End(ring[next]);
                    StreamId id = writer.Begin(-0.001 * k);
                    writer.Set(id, level, frame * 0.01f);
                    writer.Set(id, x, k);
                    writer.Set(id, pos, new Vector2(frame, k));
                    writer.Set(id, tint, new Color(0.1f, 0.2f, 0.3f, 1f));
                    ring[next] = id;
                    next = (next + 1) % ring.Length;
                }
                frame++;
            };
            Action window = () =>
            {
                for (int f = 0; f < 100; f++)
                    Next(writes);
            };
            for (int f = 0; f < 200; f++)
                Next(writes);
            Assert.That(Channel("notes").LiveCount, Is.EqualTo(64));
            Assert.That(Target.Problems, Is.Empty, string.Join("\n", Target.Problems));
            long bytes = AllocationProbe.SteadyAllocation(window);
            Assert.That(bytes, Is.Zero, "bytes over 100 frames");
            Assert.That(Signals.Binding.DroppedEvents, Is.Zero);
            Assert.That(Float(ChannelRequestNames.Count("notes")), Is.EqualTo(64f));
        }
    }
}
