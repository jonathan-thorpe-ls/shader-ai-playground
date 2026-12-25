// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.6, M14).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// The semi-modular instrument drawn as what it is (phase 8 plan §5.6): three channels as columns
    /// of a source and two inserts, the two slots after them in every note, then the three all notes
    /// share, with the wires between. A slot is a box with its module's name and, under it, what moves
    /// it; pressing one raises <see cref="chosen"/>. It holds no value of its own: a binding fills it.
    /// </summary>
    public sealed class SemiModularDiagram : VisualElement
    {
        public const string UssClassName = "patch-diagram";
        public const string RowUssClassName = "patch-diagram__row";
        public const string BoxUssClassName = "patch-box";
        public const string ChosenUssClassName = "patch-box--chosen";
        public const string EmptyUssClassName = "patch-box--empty";
        public const string OffUssClassName = "patch-box--off";
        public const string SharedUssClassName = "patch-box--shared";

        readonly CustomStyleProperty<Color> _wireProperty = new CustomStyleProperty<Color>("--patch-wire-color");
        readonly CustomStyleProperty<Color> _crossProperty = new CustomStyleProperty<Color>("--patch-cross-color");
        Color _wire = new Color(0.45f, 0.5f, 0.57f), _cross = new Color(1f, 0.7f, 0.28f);

        readonly Button[] _boxes = new Button[P.Slots];
        readonly Label[] _modules = new Label[P.Slots], _movers = new Label[P.Slots];
        readonly int[] _crossFrom = new int[P.Channels];
        int _chosen = -1;

        /// <summary>A slot's box was pressed.</summary>
        public event Action<int> chosen;

        /// <summary>The name of a slot's box.</summary>
        public static string BoxName(int slot) => "box" + SemiModularPatches.SlotName(slot);

        public SemiModularDiagram()
        {
            AddToClassList(UssClassName);
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                if (e.customStyle.TryGetValue(_wireProperty, out Color c)) _wire = c;
                if (e.customStyle.TryGetValue(_crossProperty, out c)) _cross = c;
                MarkDirtyRepaint();
            });
            var columns = Row("channels");
            for (int channel = 0; channel < P.Channels; channel++)
            {
                var column = new VisualElement { name = "channel" + SemiModularPatches.SlotName(channel) };
                column.AddToClassList("patch-diagram__channel");
                column.Add(Box(channel));
                for (int k = 0; k < P.InsertsPerChannel; k++) column.Add(Box(P.InsertOf(channel, k)));
                columns.Add(column);
            }
            VisualElement notes = Row("eachNote");
            for (int k = 0; k < P.NoteSlots; k++) notes.Add(Box(P.FirstNoteSlot + k));
            notes.Add(Caption("Down to here, in every note of its own"));
            VisualElement outputs = Row("allNotes");
            for (int k = 0; k < P.OutputSlots; k++) outputs.Add(Box(P.FirstOutputSlot + k));
            Add(columns);
            Add(notes);
            Add(outputs);
            // The wires go where the boxes were laid out.
            foreach (Button box in _boxes) box.RegisterCallback<GeometryChangedEvent>(_ => MarkDirtyRepaint());
        }

        static VisualElement Row(string name)
        {
            var row = new VisualElement { name = name };
            row.AddToClassList(RowUssClassName);
            return row;
        }

        static Label Caption(string text)
        {
            var label = new Label(text);
            label.AddToClassList("patch-diagram__caption");
            return label;
        }

        Button Box(int slot)
        {
            var box = new Button { name = BoxName(slot), focusable = false };
            box.AddToClassList(BoxUssClassName);
            box.EnableInClassList(SharedUssClassName, P.KindOf(slot) == SlotKind.Output);
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("patch-box__head");
            var name = new Label(SemiModularPatches.SlotName(slot)) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("patch-box__slot");
            _modules[slot] = new Label { pickingMode = PickingMode.Ignore };
            _modules[slot].AddToClassList("patch-box__module");
            _movers[slot] = new Label { pickingMode = PickingMode.Ignore };
            _movers[slot].AddToClassList("patch-box__movers");
            head.Add(name);
            head.Add(_modules[slot]);
            box.Add(head);
            box.Add(_movers[slot]);
            box.clicked += () => chosen?.Invoke(slot);
            return _boxes[slot] = box;
        }

        /// <summary>The slot whose box is marked, or -1.</summary>
        public int Chosen
        {
            get => _chosen;
            set
            {
                if (_chosen >= 0) _boxes[_chosen].RemoveFromClassList(ChosenUssClassName);
                _chosen = value >= 0 && value < P.Slots ? value : -1;
                if (_chosen >= 0) _boxes[_chosen].AddToClassList(ChosenUssClassName);
            }
        }

        /// <summary>What a box says.</summary>
        /// <param name="movers">What moves the slot, in a few words.</param>
        /// <param name="off">The module is switched off.</param>
        public void Show(int slot, string module, string movers, bool empty, bool off)
        {
            _modules[slot].text = module;
            _movers[slot].text = movers;
            _boxes[slot].tooltip = string.IsNullOrEmpty(movers) ? module : module + "\nMoved by " + movers;
            _boxes[slot].EnableInClassList(EmptyUssClassName, empty);
            _boxes[slot].EnableInClassList(OffUssClassName, off);
        }

        public string ModuleShown(int slot) => _modules[slot].text;
        public string MoversShown(int slot) => _movers[slot].text;

        /// <summary>Draws that a channel is moved by another (from 1 as <see cref="P.CrossFrom"/> has it; 0 for none).</summary>
        public void ShowCross(int channel, int from)
        {
            if (_crossFrom[channel] == from) return;
            _crossFrom[channel] = from;
            MarkDirtyRepaint();
        }

        // ------------------------------------------------------------------ wires

        Rect Place(int slot) => this.WorldToLocal(_boxes[slot].worldBound);

        static void Path(Painter2D p, List<Vector2> points)
        {
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Count; i++) p.LineTo(points[i]);
            p.Stroke();
        }

        static void Arrow(Painter2D p, Vector2 at, Vector2 towards)
        {
            Vector2 back = -towards * 7f, side = new Vector2(-towards.y, towards.x) * 4f;
            p.BeginPath();
            p.MoveTo(at);
            p.LineTo(at + back + side);
            p.LineTo(at + back - side);
            p.ClosePath();
            p.Fill();
        }

        void Draw(MeshGenerationContext context)
        {
            if (float.IsNaN(_boxes[0].layout.width) || _boxes[0].layout.width < 1f) return;
            Painter2D p = context.painter2D;
            p.lineWidth = 2f;
            p.lineJoin = LineJoin.Round;
            p.strokeColor = p.fillColor = _wire;
            var line = new List<Vector2>();
            void Wire(Vector2 last, Vector2 towards)
            {
                line.Add(last);
                Path(p, line);
                Arrow(p, last, towards);
                line.Clear();
            }

            Rect n1 = Place(P.FirstNoteSlot);
            float bus = 0f;
            for (int c = 0; c < P.Channels; c++)
            {
                int last = c;
                for (int k = 0; k < P.InsertsPerChannel; k++)
                {
                    int next = P.InsertOf(c, k);
                    Rect a = Place(last), b = Place(next);
                    line.Add(new Vector2(a.center.x, a.yMax));
                    Wire(new Vector2(b.center.x, b.yMin), Vector2.up);
                    last = next;
                }
                Rect end = Place(last);
                bus = 0.5f * (end.yMax + n1.yMin);
                line.Add(new Vector2(end.center.x, end.yMax));
                line.Add(new Vector2(end.center.x, bus));
                line.Add(new Vector2(n1.center.x, bus));
                Path(p, line);
                line.Clear();
            }
            line.Add(new Vector2(n1.center.x, bus));
            Wire(new Vector2(n1.center.x, n1.yMin), Vector2.up);
            for (int s = P.FirstNoteSlot; s < P.Slots - 1; s++)
            {
                Rect a = Place(s), b = Place(s + 1);
                if (s + 1 != P.FirstOutputSlot)
                {
                    line.Add(new Vector2(a.xMax, a.center.y));
                    Wire(new Vector2(b.xMin, b.center.y), Vector2.right);
                    continue;
                }
                float between = 0.5f * (a.yMax + b.yMin);
                line.Add(new Vector2(a.center.x, a.yMax));
                line.Add(new Vector2(a.center.x, between));
                line.Add(new Vector2(b.center.x, between));
                Wire(new Vector2(b.center.x, b.yMin), Vector2.up);
            }

            // One channel moves another: across for a neighbour, over the top for A into C.
            p.strokeColor = p.fillColor = _cross;
            for (int c = 1; c < P.Channels; c++)
            {
                int from = _crossFrom[c] - 1;
                if (from < 0 || from >= c) continue;
                Rect a = Place(from), b = Place(c);
                if (from == c - 1)
                {
                    line.Add(new Vector2(a.xMax, a.center.y));
                    Wire(new Vector2(b.xMin, b.center.y), Vector2.right);
                    continue;
                }
                float over = a.yMin - 9f;
                line.Add(new Vector2(a.center.x, a.yMin));
                line.Add(new Vector2(a.center.x, over));
                line.Add(new Vector2(b.center.x, over));
                Wire(new Vector2(b.center.x, b.yMin), Vector2.up);
            }
        }
    }
}
