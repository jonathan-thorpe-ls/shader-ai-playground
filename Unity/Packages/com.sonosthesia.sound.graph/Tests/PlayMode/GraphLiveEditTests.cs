// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M10).

using System.Collections;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Graph.Editor;
using Sonosthesia.Sound.Graph.Tests;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using Sonosthesia.Testing;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Graph.PlayTests
{
    /// <summary>A graph open in its window while the scene plays it: edits are heard, with a swap only where one is needed, values stand beside the outputs, and all of it ends with Play Mode.</summary>
    public unsafe class GraphLiveEditTests
    {
        const string Path = TestAssets.Folder + "/Live." + SoundGraphDrawing.Extension;

        /// <summary>Someone may be drawing in this Editor: with edits of theirs not saved, a dialog could stop the run, so there is none.</summary>
        [SetUp]
        public void SetUp()
        {
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (w is IGraphWindow && w.hasUnsavedChanges && w != Window) Assert.Ignore($"The graph '{w.titleContent.text}' has edits that are not saved. Save it, then run this again.");
        }

        [TearDown]
        public void TearDown()
        {
            if (Window != null) Window.Close();
            TestAssets.Clear();
            AssetDatabase.Refresh();
        }

        /// <summary>The window of this test's graph, whatever other graphs are open.</summary>
        static EditorWindow Window => Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(w => w is IGraphWindow { Graph: SoundGraphDrawing d } && GraphDatabase.GetGraphAssetPath(d) == Path);
        static SoundGraphDrawing Drawing => (SoundGraphDrawing)((IGraphWindow)Window).Graph;
        static INode Node(string id) => SoundGraphCheck.Of(Drawing).Nodes[id];

        static float ValueOf(GraphSynthGenerator s, int cell) => s.Host.Instance.Player->Engine->Value(cell);
        static int SerialOf(GraphSynthGenerator s) => s.Host.Instance.Player->Serial;
        static int VoicesOf(GraphSynthGenerator s) => s.Host.Instance.Player->ActiveVoices;

        /// <summary>As the window does an edit; what it says is said once, by the drawing itself.</summary>
        static void Edit(System.Action change)
        {
            Drawing.UndoBeginRecordGraph("Edit");
            try { change(); }
            finally { Drawing.UndoEndRecordGraph(); }
        }

        /// <summary>
        /// Plan §7: from an edit to its sound under 100 ms, for 50 nodes, with the margin a component has by
        /// itself. Ten numbers and ten choices, in turn; the middle one of each counts, since the Editor
        /// makes a long frame now and then, and the slowest is told.
        /// </summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator TimeFromAnEditToItsSound()
        {
            const int Edits = 10;
            LiveSynth.OpenEmptyScene();
            TestAssets.Begin();
            SoundGraphFiles.Create(Path, GraphLiveTests.OfSize(50));
            AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(Path));
            yield return null;
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            GraphSynthGenerator synth = HostGraphs.Make(AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(Path));
            Window.Show();
            Window.Focus();
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.NoteOn(50f, 0.8f);
            yield return LiveSynth.WaitRealtime(0.5f);
            int cell = synth.graph.Program.FindCell("VoiceMix", "Level");
            var clock = new Stopwatch();
            double noticed = 0;
            void OnChecked(SoundGraphDrawing d, SoundGraphCheck c) => noticed = clock.Elapsed.TotalMilliseconds;
            SoundGraphDrawing.Checked += OnChecked;
            var heard = new[] { new double[Edits], new double[Edits] };
            var seen = new[] { new double[Edits], new double[Edits] };
            var worked = new double[Edits];
            for (int i = 0; i < 2 * Edits; i++)
            {
                int kind = i % 2, serial = SerialOf(synth);
                float value = 0.3f + 0.01f * i, shape = i / 2 % 3;
                INode node = Node(kind == 0 ? "VoiceMix" : "Oscillator");
                clock.Restart();
                if (kind == 0) Edit(() => node.GetInputPortByName("Level").TrySetValue(value));
                else Edit(() => SoundOptionValues.TryWrite(((SoundCatalogueNode)node).GetNodeOptionByName("Shape"), shape));
                while ((kind == 0 ? ValueOf(synth, cell) != value : SerialOf(synth) == serial) && clock.ElapsedMilliseconds < 1000) yield return null;
                heard[kind][i / 2] = clock.Elapsed.TotalMilliseconds;
                seen[kind][i / 2] = noticed;
                clock.Restart();
                SoundGraphCheck.Of(Drawing);
                worked[i / 2] = clock.Elapsed.TotalMilliseconds;
                yield return LiveSynth.WaitRealtime(0.13f);
            }
            SoundGraphDrawing.Checked -= OnChecked;
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            static double Middle(double[] x) => x.OrderBy(v => v).ElementAt(x.Length / 2);
            for (int kind = 0; kind < 2; kind++)
                Report.Line("live", $"edit to sound, 50 nodes, {(kind == 0 ? "a number" : "a choice")}: middle {Middle(heard[kind]):F0} ms, slowest {heard[kind].Max():F0}; the window had noticed after {Middle(seen[kind]):F0} (slowest {seen[kind].Max():F0}); reading and building {Middle(worked):F1}; all: {string.Join(" ", heard[kind].Select(v => v.ToString("F0")))}");
            Assert.That(Middle(heard[0]), Is.LessThan(100.0), "a number");
            Assert.That(Middle(heard[1]), Is.LessThan(100.0), "a choice");
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator AnEditInTheWindowIsHeard()
        {
            LiveSynth.OpenEmptyScene();
            TestAssets.Begin();
            SoundGraphModel model = GraphLiveTests.OfSize(50);
            model.name = "Live";
            SoundGraphFiles.Create(Path, model);
            AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(Path));
            yield return null;
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var asset = AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(Path);
            GraphSynthGenerator synth = HostGraphs.Make(asset, s =>
            {
                s.captureFrames = 48000 * 6;
                LiveSynth.WideMargin(s);
            });
            // The window follows an edit only while it is drawn.
            Window.Show();
            Window.Focus();
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.NoteOn(50f, 0.8f);
            yield return LiveSynth.WaitRealtime(0.5f);
            int cell = asset.Program.FindCell("VoiceMix", "Level");
            float Playing() => ValueOf(synth, cell);
            float level = Playing();
            string pitch = SoundGraphLive.ShownAt(Drawing, Node("Note").GetOutputPortByName("Pitch"));
            string sound = SoundGraphLive.ShownAt(Drawing, Node("Oscillator").GetOutputPortByName("Out"));

            // A number: sent, with nothing exchanged.
            var clock = Stopwatch.StartNew();
            Edit(() => Node("VoiceMix").GetInputPortByName("Level").TrySetValue(0.5f));
            while (Playing() == level && clock.ElapsedMilliseconds < 2000) yield return null;
            yield return LiveSynth.WaitRealtime(0.2f);
            float after = Playing();
            long none = synth.Host.Swaps;

            // A choice: another program under the held note.
            int serial = SerialOf(synth);
            clock.Restart();
            Edit(() => SoundOptionValues.TryWrite(((SoundCatalogueNode)Node("Oscillator")).GetNodeOptionByName("Shape"), 1f));
            while (SerialOf(synth) == serial && clock.ElapsedMilliseconds < 2000) yield return null;
            yield return LiveSynth.WaitRealtime(0.3f);
            long one = synth.Host.Swaps;
            int sounding = VoicesOf(synth);

            // An error: what played goes on.
            SoundProgram played = synth.Host.Program;
            Edit(() => Drawing.Disconnect(Node("VoiceMix").GetOutputPortByName("Left"), Node("Output").GetInputPortByName("Left")));
            yield return LiveSynth.WaitRealtime(0.3f);
            bool goesOn = ReferenceEquals(played, synth.Host.Program) && synth.Host.PlaysTheGraph;
            bool previewing = asset.IsPreviewing;
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            double rms = SignalAnalysis.Rms(LiveSynth.ReadStereo(q).left.Reverse().Take(9600).ToArray());
            long late = q.latest.eventsLate;
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Assert.That(late, Is.Zero);
            Assert.That((pitch, after, none, one, sounding), Is.EqualTo(("50.0", 0.5f, 0L, 1L, 1)));
            Assert.That(sound, Does.EndWith("dB"));
            Assert.That(goesOn, Is.True, "with an error, what played goes on");
            Assert.That((previewing, asset.IsPreviewing), Is.EqualTo((true, false)), "the edit is heard until the scene stops");
            Assert.That(rms, Is.GreaterThan(1e-4));
        }

        /// <summary>A part is open and no other graph: an edit in it is heard in the graph that uses it, and it shows what it gives there.</summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator AnEditInAPartIsHeardInTheGraphThatUsesIt()
        {
            const string Whole = TestAssets.Folder + "/Whole." + SoundGraphDrawing.Extension;
            LiveSynth.OpenEmptyScene();
            TestAssets.Begin();
            SoundGraphFiles.CreatePart(Path);
            SoundGraphDrawing whole = GraphDatabase.CreateGraph<SoundGraphDrawing>(Whole);
            SoundGraphConvert.Fill(whole, SoundGraphTemplates.Instrument());
            ISubgraphNode used = whole.AddSubgraphNode(SoundGraphFiles.Load(Path), Vector2.zero);
            IPort amp = SoundGraphCheck.Of(whole).Nodes["Amp"].GetInputPortByName("In"), osc = amp.FirstConnectedPort;
            whole.Disconnect(osc, amp);
            whole.Connect(osc, used.GetInputPort(0));
            whole.Connect(used.GetOutputPort(0), amp);
            SoundGraphFiles.Save(whole);
            AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(Path));
            yield return null;
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            GraphSynthGenerator synth = HostGraphs.Make(AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(Whole));
            Window.Show();
            Window.Focus();
            yield return LiveSynth.WaitRealtime(0.5f);
            synth.NoteOn(50f, 0.8f);
            yield return LiveSynth.WaitRealtime(0.5f);
            string shown = SoundGraphLive.ShownAt(Drawing, Node("PlainFilter").GetOutputPortByName("Out"));
            int cell = synth.graph.Program.FindCell("Live/PlainFilter", "Resonance");

            var clock = Stopwatch.StartNew();
            Edit(() => Node("PlainFilter").GetInputPortByName("Resonance").TrySetValue(0.6f));
            while (ValueOf(synth, cell) != 0.6f && clock.ElapsedMilliseconds < 2000) yield return null;
            double number = clock.Elapsed.TotalMilliseconds;
            float value = ValueOf(synth, cell);
            long none = synth.Host.Swaps;

            int serial = SerialOf(synth);
            clock.Restart();
            Edit(() => SoundOptionValues.TryWrite(((SoundCatalogueNode)Node("PlainFilter")).GetNodeOptionByName("Response"), 1f));
            while (SerialOf(synth) == serial && clock.ElapsedMilliseconds < 2000) yield return null;
            double choice = clock.Elapsed.TotalMilliseconds;
            yield return LiveSynth.WaitRealtime(0.3f);
            long one = synth.Host.Swaps;
            int sounding = VoicesOf(synth);
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Report.Line("live", $"an edit in a part heard after: a number {number:F0} ms, a choice {choice:F0} ms; shown {shown}");
            Assert.That((value, none, one, sounding), Is.EqualTo((0.6f, 0L, 1L, 1)));
            Assert.That(shown, Does.EndWith("dB"));
        }
    }
}
