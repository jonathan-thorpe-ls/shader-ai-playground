using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Editor.Tests
{
    /// <summary>The new row of a share (plan of Phase 5, D6) and what is said of rows that do not work.</summary>
    public sealed class LinkChannelSharesEditorTests
    {
        private GameObject _root;
        private LinkChannelShares _shares;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("shares editor rig");
            _root.AddComponent<ControlChannelHub>().Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("pulses", ChannelSchemas.EmptyName, "x"), new ChannelDeclaration("", ChannelSchemas.EmptyName, ""),
                new ChannelDeclaration("lamps", ChannelSchemas.EmptyName, "x"));
            _root.AddComponent<LinkConnection>();
            _shares = _root.AddComponent<LinkChannelShares>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        [Test]
        public void ANewRowIsReadableWithTheFirstChannelNotShared()
        {
            Assert.That(LinkChannelSharesEditor.AddRow(_shares), Is.EqualTo(0));
            LinkChannelSharesEditor.AddRow(_shares);
            LinkChannelSharesEditor.AddRow(_shares);
            Assert.That(_shares.Rows.Select(r => (r.channel, r.sharedAs, r.access)), Is.EqualTo(new[]
            {
                ("pulses", "", LinkShareAccess.Readable), ("lamps", "", LinkShareAccess.Readable), ("", "", LinkShareAccess.Readable)
            }));
            Assert.That(LinkShareProblems.Of(_shares).Select(p => p.row), Is.EqualTo(new[] { 2 }), "nothing is left to share");
            Undo.PerformUndo();
            Assert.That(_shares.Rows, Has.Count.LessThan(3), "undone");
        }

        [Test]
        public void ARowWithNoAccessOrNoChannelSaysSo()
        {
            _shares.Configure(null, new LinkChannelShares.Row("pulses", 0), new LinkChannelShares.Row("gone", LinkShareAccess.Both),
                new LinkChannelShares.Row("lamps", LinkShareAccess.Readable, "pulses"));
            string[] said = LinkShareProblems.Of(_shares).Select(p => $"{p.row} {p.text}").ToArray();
            Assert.That(said, Has.Length.EqualTo(3));
            Assert.That(said[0], Does.StartWith("0 'pulses' has no access"));
            Assert.That(said[1], Does.StartWith("1 'gone' is not declared"));
            Assert.That(said[2], Does.StartWith("2 'lamps' is shared twice"));
        }

        [Test]
        public void TheInspectorIsBuiltWithItsRowsAndProblems()
        {
            _shares.Configure(null, new LinkChannelShares.Row("pulses", 0));
            UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(_shares);
            try
            {
                Assert.That(editor, Is.InstanceOf<LinkChannelSharesEditor>());
                UnityEngine.UIElements.VisualElement root = editor.CreateInspectorGUI();
                UnityEngine.UIElements.VisualElement problems = root.Children().Single(c => c.name == LinkChannelSharesEditor.ProblemsName);
                Assert.That(problems.childCount, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }
    }
}
