// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M6).

using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Tests;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.Sound.Graph.PlayTests
{
    /// <summary>The asset and the components without sound: values, envelopes, patches, performance controls, and another graph.</summary>
    public class GraphComponentTests
    {
        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
        }

        SoundGraphAsset Asset(SoundGraphModel m, string name = null)
        {
            SoundGraphAsset a = SoundGraphAsset.Create(m);
            if (name != null) a.name = name;
            _made.Add(a);
            return a;
        }

        GraphSynthGenerator Make(SoundGraphAsset graph)
        {
            GraphSynthGenerator s = HostGraphs.Make(graph, x => x.playOnEnable = false);
            _made.Add(s.gameObject);
            return s;
        }

        [Test]
        public void AnAssetPlaysAnEditUntilItEnds()
        {
            SoundGraphAsset a = Asset(HostGraphs.Instrument());
            SoundProgram own = a.Program;
            int before = a.Revision;
            Assert.That(a.Preview(HostGraphs.Instrument(cutoff: 500f)).Succeeded, Is.True);
            Assert.That(a.IsPreviewing && a.Program != own && a.Revision != before, Is.True);
            SoundProgram edit = a.Program;
            Assert.That(a.Preview(new SoundGraphModel()).Succeeded, Is.False);
            Assert.That(a.Program, Is.SameAs(edit), "an error leaves what played");
            a.EndPreview();
            Assert.That(a.Program, Is.SameAs(own));
            a.Take(new SoundGraphModel());
            Assert.That((a.Program, a.Messages.Contains("error")), Is.EqualTo(((SoundProgram)null, true)));
        }

        [Test]
        public void ValuesEnvelopesAndPatchesGoRound()
        {
            GraphSynthGenerator a = Make(Asset(HostGraphs.Instrument())), b = Make(a.graph);
            Assert.That(a.TrySetParameter("Cutoff", 700f) && a.TrySetParameter("Loudness", 7f) && !a.TrySetParameter("Nothing", 1f), Is.True);
            Assert.That(a.GetParameterTarget(a.Find("Loudness")), Is.EqualTo(1f), "clamped");
            EnvelopeShape shape = a.Host.Envelope(0);
            shape.SetPoint(1, 0.4f, 0.8f);
            a.Host.SetEnvelope(a.Host.FindEnvelope("Level"), shape);
            a.SetPerformance(PerformanceControl.ModWheel, 0.5f);
            Assert.That(a.CurrentPatch.entries.Count, Is.EqualTo(2), "only what was set, and never the wheel");
            SynthPatch patch = SynthPatch.FromJson(a.CapturePatch("Trip").ToJson());
            Assert.That(b.ApplyPatch(patch), Is.True);
            foreach (string id in new[] { "Cutoff", "Loudness", GraphHost.MasterGainId, GraphHost.TempoId }) Assert.That(b.GetParameterTarget(b.Find(id)), Is.EqualTo(a.GetParameterTarget(a.Find(id))), id);
            Assert.That(EnvelopeText.Write(b.Host.Envelope(0)), Is.EqualTo(EnvelopeText.Write(a.Host.Envelope(0))));
            Assert.That(b.GetPerformance(PerformanceControl.ModWheel, 2f), Is.Zero);
            Assert.That(b.ApplyPatch(b.CreateDefaultPatch()), Is.True);
            Assert.That(b.GetParameterTarget(b.Find("Cutoff")), Is.EqualTo(2000f), "what a patch does not have is the graph's");
            LogAssert.Expect(LogType.Warning, new Regex("is a patch for"));
            Assert.That(b.ApplyPatch(SynthPatch.CreateDefault()), Is.False);
        }

        [Test]
        public void PerformanceControlsFindTheirParameters()
        {
            GraphSynthGenerator s = Make(Asset(HostGraphs.Instrument()));
            Assert.That(s.MapPerformance(PerformanceControl.Bend, -0.5f, 12f, out int cell, out float target), Is.True);
            Assert.That((cell, target), Is.EqualTo((GraphLayout.Bend, -6f)));
            s.SetPerformance(PerformanceControl.Bend, -0.5f, 12f);
            Assert.That(s.GetPerformance(PerformanceControl.Bend, 12f), Is.EqualTo(-0.5f));
            s.SetPerformance(PerformanceControl.Brightness, 900f);
            Assert.That(s.GetParameterTarget(s.Find("Cutoff")), Is.EqualTo(900f));
            s.SetPerformance(PerformanceControl.GainDb, -9f);
            Assert.That(s.GetParameterTarget(GraphLayout.MasterGainDb), Is.EqualTo(-9f));
            Assert.That(s.VoiceDestination(ModDestination.Cutoff), Is.EqualTo(s.FindDestination("Cutoff")).And.GreaterThan(0));
            Assert.That(s.VoiceDestination(ModDestination.Pan), Is.Zero);
            s.VoiceOffsetLimits(s.FindDestination("Cutoff"), out float min, out float max);
            Assert.That((min, max), Is.EqualTo((-10f, 10f)), "octaves");
        }

        /// <summary>Plan §5.6: a value keeps its place by its name when its graph is edited; another graph starts at its own.</summary>
        [Test]
        public void AnEditKeepsWhatWasSetByName()
        {
            GraphSynthGenerator s = Make(Asset(HostGraphs.Instrument(), "One"));
            int changes = 0;
            s.Host.ProgramChanged += () => changes++;
            s.TrySetParameter("Cutoff", 700f);
            s.SetPerformance(PerformanceControl.ModWheel, 0.25f);
            SoundGraphModel edited = HostGraphs.Instrument(cutoff: 5000f);
            edited.Find("LoudKnob").Set("Default", 0.6f);
            // A parameter before the others: every number moves.
            edited.nodes.Insert(0, new SoundGraphNode { id = "New", type = "Parameter" }.Set("Name", "Aaa").Set("Default", 0.5f));
            edited.Connect(edited.Find("New")["Out"], edited.Find("Oscillator")["Width"]);
            Assert.That(s.graph.Take(edited).Succeeded, Is.True);
            Assert.That(s.GetParameterTarget(s.Find("Cutoff")), Is.EqualTo(700f));
            Assert.That(s.GetParameterTarget(s.Find("Loudness")), Is.EqualTo(0.6f), "never set, so the graph's");
            Assert.That(s.GetPerformance(PerformanceControl.ModWheel, 2f), Is.EqualTo(0.25f));
            Assert.That(changes, Is.EqualTo(1));
            s.SetGraph(Asset(HostGraphs.Instrument(cutoff: 300f), "Two"));
            Assert.That(s.GetParameterTarget(s.Find("Cutoff")), Is.EqualTo(300f));
            Assert.That(s.CurrentPatch.instrument, Is.EqualTo("Graph:Two"));
        }

        [Test]
        public void AGraphOfTheWrongKindIsToldOnceAndIsSilent()
        {
            LogAssert.Expect(LogType.Warning, new Regex("is an effect"));
            GraphSynthGenerator s = Make(Asset(Graphs.Effect()));
            Assert.That(s.Host.PlaysTheGraph, Is.False);
            Assert.That(s.ParameterCount, Is.EqualTo(GraphLayout.ReservedCells));
            s.SetGraph(null);
            Assert.That(s.Host.PlaysTheGraph, Is.False);
            s.SetGraph(Asset(HostGraphs.Instrument()));
            Assert.That(s.Host.PlaysTheGraph, Is.True);
        }
    }
}
