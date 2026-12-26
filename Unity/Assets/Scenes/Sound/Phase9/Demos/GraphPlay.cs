// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 9 plan §5.9, M13), after EffectBench.cs.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.Demos
{
    /// <summary>A graph in the scene's list.</summary>
    [Serializable]
    public sealed class GraphEntry
    {
        public SoundGraphAsset graph;
        public string label = "";
        [Tooltip("What to try with it, a line or two.")]
        public string text = "";
    }

    /// <summary>
    /// The GraphPlay scene (sound phase 9): a list of graphs, one of which plays, with the panel made for
    /// it. An instrument has keys, a drone and an effect a pad; an effect is on a loop, or on the
    /// instrument chosen before it. The graph that plays may be given by something else, as the
    /// graph window's Listen does: the list follows.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [NoAutoStaticsCleanup]
    // Before the generator starts: an instance measures itself from its beginning or not at all.
    [DefaultExecutionOrder(-100)]
    public sealed class GraphPlay : MonoBehaviour
    {
        const string ActiveUssClassName = "graph-play__row--active";
        static readonly (SoundGraphKind kind, string title)[] Sections = { (SoundGraphKind.Instrument, "Instruments"), (SoundGraphKind.Drone, "Drones"), (SoundGraphKind.Effect, "Effects") };

        public GraphSynthGenerator synth;
        public SoundGraphEffect effect;
        public SoundGraphPanel panel;
        [Tooltip("What an effect is heard on.")]
        public AudioClip loop;
        public List<GraphEntry> entries = new List<GraphEntry>();

        [NonSerialized] PanelRenderer _renderer;
        readonly Dictionary<Button, SoundGraphAsset> _rows = new Dictionary<Button, SoundGraphAsset>();
        Button _onLoop, _onInstrument;
        VisualElement _sources;
        Label _text;
        SoundGraphAsset _shown;
        bool _shownOnLoop;

        /// <summary>The graph that is played now: the effect's when it has one.</summary>
        public SoundGraphAsset Current => effect.enabled && effect.graph != null ? effect.graph : synth.graph;
        /// <summary>Whether the source plays the loop, and not the instrument.</summary>
        public bool OnLoop => !ReferenceEquals(synth.Source.generator, synth);

        void Awake()
        {
            if (GraphPlayCheck.IsAsked) synth.captureBlocks = effect.captureBlocks = GraphPlayCheck.Blocks;
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
        }

        void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
        }

        static SoundGraphKind KindOf(SoundGraphAsset graph) => graph != null && graph.Program != null ? graph.Program.kind : SoundGraphKind.Instrument;

        /// <summary>Plays a graph: in place of the one that plays, or, for an effect, on the loop.</summary>
        public void Choose(SoundGraphAsset graph)
        {
            if (graph == null) return;
            if (KindOf(graph) == SoundGraphKind.Effect)
            {
                effect.enabled = true;
                effect.SetGraph(graph);
                // From one effect to another, what they are heard on stays.
                if (_shown == null || KindOf(_shown) != SoundGraphKind.Effect) PlayOn(true);
                panel.Show(effect);
            }
            else
            {
                effect.SetGraph(null);
                synth.SetGraph(graph);
                PlayOn(false);
                panel.Show(synth);
            }
            Mark();
        }

        /// <summary>Puts the loop under an effect, or the instrument, which the keys of the computer and MIDI play.</summary>
        public void PlayOn(bool theLoop)
        {
            AudioSource source = synth.Source;
            if (theLoop == OnLoop && source.isPlaying) return;
            source.Stop();
            // A clip is a generator too: one put in place, or taken away, takes the place of what is there.
            source.clip = theLoop ? loop : null;
            if (!theLoop) source.generator = synth;
            source.loop = theLoop;
            source.Play();
            Mark();
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            _rows.Clear();
            VisualElement list = root.Q("graphList");
            _text = root.Q<Label>("graphText");
            if (list == null) return;
            list.Clear();
            foreach ((SoundGraphKind kind, string title) in Sections)
            {
                var heading = new Label(title);
                heading.AddToClassList("graph-play__heading");
                list.Add(heading);
                foreach (GraphEntry entry in entries)
                {
                    if (entry.graph == null || KindOf(entry.graph) != kind) continue;
                    SoundGraphAsset graph = entry.graph;
                    _rows.Add(Row(list, entry.label, () => Choose(graph)), graph);
                }
            }
            _sources = new VisualElement { name = "effectSources" };
            _sources.AddToClassList("graph-play__sources");
            _sources.Add(new Label("Heard on"));
            _onLoop = Row(_sources, "A loop", () => PlayOn(true));
            _onInstrument = Row(_sources, "The instrument", () => PlayOn(false));
            list.Add(_sources);
            Mark();
        }

        static Button Row(VisualElement parent, string label, Action chosen)
        {
            var row = new Button(chosen) { text = label, name = label };
            row.AddToClassList("graph-play__row");
            parent.Add(row);
            return row;
        }

        void Update()
        {
            if (_shown != Current || _shownOnLoop != OnLoop) Mark();
        }

        void Mark()
        {
            _shown = Current;
            _shownOnLoop = OnLoop;
            if (_sources == null) return;
            foreach (KeyValuePair<Button, SoundGraphAsset> row in _rows) row.Key.EnableInClassList(ActiveUssClassName, row.Value == _shown);
            _sources.style.display = KindOf(_shown) == SoundGraphKind.Effect ? DisplayStyle.Flex : DisplayStyle.None;
            _onLoop.EnableInClassList(ActiveUssClassName, _shownOnLoop);
            _onInstrument.EnableInClassList(ActiveUssClassName, !_shownOnLoop);
            GraphEntry entry = entries.Find(e => e.graph == _shown);
            if (_text != null) _text.text = entry != null ? entry.text : "";
        }
    }
}
