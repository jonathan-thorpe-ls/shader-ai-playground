using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Editor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// The base of the sources (Design §10.1): when it releases its writer, what it reports, its
    /// Inspector; and a hub that hears of a schema registered after it was built.
    /// </summary>
    public sealed class ChannelSourceTests
    {
        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        /// <summary>A source of the fields <c>level</c> and <c>key</c>, one stream at a time.</summary>
        [ExecuteAlways]
        private sealed class LevelSource : ChannelSource
        {
            public LevelSource() : base("levels") { }

            [System.NonSerialized] public ChannelFieldHandle Level, Key;
            [System.NonSerialized] public StreamId Stream;
            public int Released, Changed;

            public override string Status => "a level";
            public bool Ready() => Bind();
            public void Say(string problem) => SetProblem(problem);
            public void Use(string channel) => SetChannel(channel);

            public void Begin(float level)
            {
                if (!Bind()) return;
                Stream = Writer.Begin();
                Writer.Set(Stream, Level, level);
            }

            protected override void OnChannelChanged(ChannelSchema schema)
            {
                Changed++;
                Level = Field("level");
                Key = NumberField("key");
            }

            protected override void OnStreamsReleased(StreamEndReason reason)
            {
                Released++;
                Stream = StreamId.None;
            }
        }

        private (ControlChannelHub, LevelSource) Rig(params ChannelDeclaration[] rows)
        {
            GameObject root = new("rig");
            _made.Add(root);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, rows);
            return (hub, root.AddComponent<LevelSource>());
        }

        private static ChannelDeclaration Row(string name, string fields = "level, key:id") => new(name, ChannelSchemas.EmptyName, fields);

        [Test]
        public void ASourceWritesTheFieldsItFinds_AndHasNoProblem()
        {
            (ControlChannelHub hub, LevelSource source) = Rig(Row("levels"));
            source.Begin(0.5f);
            hub.StepManual(1.0);
            Assert.That(source.Channel.LiveCount, Is.EqualTo(1));
            Assert.That(source.Level.IsValid && source.Key.IsValid, Is.True);
            Assert.That(source.Problem, Is.Null);
            Assert.That(source.Problems, Is.Empty);
        }

        [Test]
        public void AnotherChannelEndsTheStreams_AndReleasesTheWriterOfTheFirst()
        {
            (ControlChannelHub hub, LevelSource source) = Rig(Row("levels"), Row("others"));
            source.Begin(0.5f);
            hub.StepManual(1.0);
            ControlChannel first = source.Channel;
            Assert.That(first.WriterOwnerCount, Is.EqualTo(1));

            source.Use("others");
            Assert.That(source.Stream, Is.EqualTo(StreamId.None), "the source forgot its stream");
            Assert.That(source.Ready(), Is.True);
            hub.StepManual(1.1);
            Assert.That(first.LiveCount, Is.Zero);
            Assert.That(Enumerable.Range(0, first.WriterOwnerCount).Select(first.GetWriterOwner), Has.No.Member(source));
            Assert.That(source.Channel.Name, Is.EqualTo("others"));
        }

        [Test]
        public void ANameThatNoLongerResolves_LeavesNothingToWriteTo()
        {
            (ControlChannelHub hub, LevelSource source) = Rig(Row("levels"));
            source.Begin(0.5f);
            hub.StepManual(1.0);
            ControlChannel first = source.Channel;
            source.Use("missing");
            source.Begin(0.7f);
            hub.StepManual(1.1);
            Assert.That(source.Stream, Is.EqualTo(StreamId.None));
            Assert.That(first.LiveCount, Is.Zero, "nothing goes to the channel it left");
            Assert.That(source.Problem, Does.Contain("'missing' is not declared"));
        }

        [Test]
        public void DisablingEndsTheStreams()
        {
            (ControlChannelHub hub, LevelSource source) = Rig(Row("levels"));
            source.Begin(0.5f);
            hub.StepManual(1.0);
            ControlChannel channel = source.Channel;
            source.enabled = false;
            hub.StepManual(1.1);
            Assert.That(channel.LiveCount, Is.Zero);
            Assert.That(source.Channel, Is.Null);
        }

        [Test]
        public void ASchemaWithNoneOfTheFieldsIsAProblem_OneWithSomeIsNot()
        {
            (_, LevelSource source) = Rig(Row("levels", "hue"), Row("partial", "level"));
            source.Ready();
            Assert.That(source.Problem, Does.Contain("none of the fields"));
            source.Use("partial");
            source.Ready();
            Assert.That(source.Problem, Is.Null);
            Assert.That(source.Level.IsValid, Is.True);
            Assert.That(source.Key.IsValid, Is.False);
        }

        [Test]
        public void TheInspectorShowsTheProblemsAndTheStatus()
        {
            (_, LevelSource source) = Rig(Row("levels"));
            source.Ready();
            source.Say("No level to read.");
            ChannelSourceEditor editor = (ChannelSourceEditor)UnityEditor.Editor.CreateEditor(source);
            try
            {
                VisualElement root = editor.CreateInspectorGUI();
                Assert.That(root.Q(ChannelSourceEditor.ProblemsName).Query<HelpBox>().ToList().Select(box => box.text), Is.EqualTo(new[] { "No level to read." }));
                Assert.That(root.Q<Label>(ChannelSourceEditor.StatusName).text, Is.EqualTo("a level"));
                source.Say(null);
                editor.RefreshNow();
                Assert.That(root.Q(ChannelSourceEditor.ProblemsName).childCount, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        [Test]
        public void AHubHearsOfASchemaRegisteredAfterIt()
        {
            // A name of its own each run: the registry keeps schemas for the life of the domain.
            string late = "late" + System.Guid.NewGuid().ToString("N");
            (ControlChannelHub hub, LevelSource source) = Rig(new ChannelDeclaration("levels", late), Row("steady"));
            Assert.That(hub.TryGetChannel("steady", out ControlChannel steady), Is.True);
            Assert.That(source.Ready(), Is.False);
            Assert.That(hub.Problems.Any(p => p.Contains("unknown schema")), Is.True);
            int version = ControlChannelHub.Version;

            Assert.That(ChannelSchemas.Register(ChannelSchema.Create(late, ChannelFieldDefinition.Changing("level")), out string error), Is.True, error);
            Assert.That(ControlChannelHub.Version, Is.Not.EqualTo(version));
            Assert.That(source.Ready(), Is.True, "the source resolves with no call to the hub");
            Assert.That(hub.Problems, Is.Empty);
            Assert.That(hub.TryGetChannel("steady", out ControlChannel same) && ReferenceEquals(same, steady), Is.True, "the other channels are kept");
        }

        [Test]
        public void RegisteringTheSameSchemaAgainChangesNothing()
        {
            int version = ChannelSchemas.Version;
            Assert.That(ChannelSchemas.Register(ChannelSchemas.Touch, out _), Is.True);
            Assert.That(ChannelSchemas.Version, Is.EqualTo(version));
        }
    }
}
