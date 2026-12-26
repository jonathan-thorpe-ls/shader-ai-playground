// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M6).

using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Unity
{
    /// <summary>
    /// A sound graph ready to play: its program, which is all that a player needs, and the graph it
    /// was compiled from, which is what a script or the window changes. A <c>.soundgraph</c> file
    /// imports as one; <see cref="Create"/> makes one in code.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class SoundGraphAsset : ScriptableObject
    {
        [SerializeField, HideInInspector] SoundProgram program = new SoundProgram();
        [SerializeField, HideInInspector] SoundGraphModel model = new SoundGraphModel();
        [SerializeField, HideInInspector] string messages = "";

        [NonSerialized] SoundProgram _live;
        [NonSerialized] int _revision;
        /// <summary>One count for all of them: an asset that Unity loads again must not come back with a number it had.</summary>
        static int _revisions;

        static bool Holds(SoundProgram p) => p != null && p.cells != null && p.cells.Length > 0;

        /// <summary>The program that plays: that of an edit under way, else the asset's own; null when the graph has an error.</summary>
        public SoundProgram Program => Holds(_live) ? _live : Holds(program) ? program : null;
        /// <summary>The graph as it was imported or made. Change a clone, and give it to <see cref="Preview"/> or <see cref="Take"/>.</summary>
        public SoundGraphModel Model => model;
        /// <summary>What the builder said, one message a line; empty for nothing.</summary>
        public string Messages => messages;
        /// <summary>Whether what plays is an edit that is not saved.</summary>
        public bool IsPreviewing => Holds(_live);
        /// <summary>Another number whenever <see cref="Program"/> is another.</summary>
        public int Revision => _revision;

        /// <summary>Compiles a graph into this asset. With an error the asset has no program, and <see cref="Messages"/> says why.</summary>
        /// <param name="problems">What was wrong before it was a model: with any, there is no program either.</param>
        public SoundGraphBuild Take(SoundGraphModel graph, IReadOnlyCollection<string> problems = null)
        {
            SoundGraphBuild build = SoundGraphBuilder.Build(graph);
            bool good = problems == null || problems.Count == 0;
            model = graph.Clone();
            program = good && build.Succeeded ? build.program : new SoundProgram();
            messages = good ? build.Text : (string.Join("\n", problems) + "\n" + build.Text).TrimEnd();
            _live = null;
            _revision = ++_revisions;
            return build;
        }

        /// <summary>Holds a graph that is a part of others: it has no program, and <see cref="Messages"/> says so.</summary>
        public void TakePart(SoundGraphModel graph)
        {
            model = graph.Clone();
            program = new SoundProgram();
            messages = "This is a part: it has inputs or outputs, and sounds where another graph uses it.";
            _live = null;
            _revision = ++_revisions;
        }

        /// <summary>
        /// Plays a graph in place of the asset's own, which stays as it is, until
        /// <see cref="EndPreview"/>. With an error, what played goes on.
        /// </summary>
        public SoundGraphBuild Preview(SoundGraphModel graph)
        {
            SoundGraphBuild build = SoundGraphBuilder.Build(graph);
            if (build.Succeeded) Preview(build.program);
            return build;
        }

        /// <summary>The same with a graph that is built already.</summary>
        public void Preview(SoundProgram built)
        {
            if (!Holds(built)) throw new ArgumentException("this is no program", nameof(built));
            _live = built;
            _revision = ++_revisions;
        }

        public void EndPreview()
        {
            if (_live == null) return;
            _live = null;
            _revision = ++_revisions;
        }

        public static SoundGraphAsset Create(SoundGraphModel graph)
        {
            var asset = CreateInstance<SoundGraphAsset>();
            asset.name = graph.name;
            asset.Take(graph);
            return asset;
        }

        void OnEnable()
        {
            _live = null;
            _revision = ++_revisions;
        }
    }
}
