// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M9).

using System;
using System.IO;
using Sonosthesia.Sound.Graph.Unity;
using UnityEditor;
using UnityEditor.ProjectWindowCallback;
using UnityEditor.Toolbars;
using UnityEngine;
using Unity.GraphToolkit.Editor;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>What a new graph starts from: of each kind, the smallest one that sounds.</summary>
    public static class SoundGraphTemplates
    {
        /// <summary>An oscillator for each note, under an envelope. With no wire to its pitch it plays the note's.</summary>
        public static SoundGraphModel Instrument()
        {
            var g = new SoundGraphModel { name = "New Instrument" };
            SoundGraphNode osc = g.Add("Oscillator"), adsr = g.Add("Adsr"), amp = g.Add("Amp"), voices = g.Add("VoiceMix").Set("Level", 0.3f), output = g.Add("Output");
            g.Connect(osc["Out"], amp["In"]).Connect(adsr["Out"], amp["Gain"]).Connect(amp["Out"], voices["Left"]);
            return g.Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
        }

        /// <summary>An oscillator that never stops.</summary>
        public static SoundGraphModel Drone()
        {
            var g = new SoundGraphModel { name = "New Drone" };
            SoundGraphNode osc = g.Add("Oscillator").Set("Pitch", 36f), amp = g.Add("Amp").Set("Gain", 0.2f), output = g.Add("Output");
            return g.Connect(osc["Out"], amp["In"]).Connect(amp["Out"], output["Left"]);
        }

        /// <summary>A delay on what comes in.</summary>
        public static SoundGraphModel Effect()
        {
            var g = new SoundGraphModel { name = "New Effect" };
            SoundGraphNode input = g.Add("AudioIn"), delay = g.Add("Delay"), output = g.Add("Output");
            g.Connect(input["Left"], delay["Left"]).Connect(input["Right"], delay["Right"]);
            return g.Connect(delay["Left"], output["Left"]).Connect(delay["Right"], output["Right"]);
        }

        /// <summary>Draws a part into an empty drawing: a filter, with a sound and a cutoff that come in and a sound that goes out.</summary>
        public static void Part(SoundGraphDrawing drawing)
        {
            var filter = new Nodes.PlainFilterNode();
            drawing.AddNode(filter);
            INode sound = End(drawing, drawing.CreateVariable("In", typeof(Audio), null, VariableKind.Input)), cutoff = End(drawing, drawing.CreateVariable("Cutoff", 1000f, VariableKind.Input));
            INode output = End(drawing, drawing.CreateVariable("Out", typeof(Audio), null, VariableKind.Output));
            drawing.Connect(sound.GetOutputPort(0), filter.GetInputPortByName("In"));
            drawing.Connect(cutoff.GetOutputPort(0), filter.GetInputPortByName("Cutoff"));
            drawing.Connect(filter.GetOutputPortByName("Out"), output.GetInputPort(0));
            SoundGraphLayout.Apply(drawing);
        }

        static INode End(SoundGraphDrawing drawing, IVariable variable) => drawing.AddVariableNode(variable, Vector2.zero);

        const string Menu = "Assets/Create/Sonosthesia/Sound/";

        [MenuItem(Menu + "Sound Graph: Instrument", false, 90)]
        static void NewInstrument() => AskName(Instrument());

        [MenuItem(Menu + "Sound Graph: Drone", false, 91)]
        static void NewDrone() => AskName(Drone());

        [MenuItem(Menu + "Sound Graph: Effect", false, 92)]
        static void NewEffect() => AskName(Effect());

        [MenuItem(Menu + "Sound Graph: Part", false, 93)]
        static void NewPart() => AskName(null);

        /// <param name="model">What to start from; null for a part.</param>
        static void AskName(SoundGraphModel model)
        {
            var end = ScriptableObject.CreateInstance<NameGiven>();
            end.model = model;
            ProjectWindowUtil.StartNameEditingIfProjectWindowExists(EntityId.None, end, (model?.name ?? "New Part") + "." + SoundGraphDrawing.Extension, EditorGUIUtility.FindTexture("ScriptableObject Icon"), null);
        }

        /// <summary>Makes the file once it has its name, and opens it.</summary>
        sealed class NameGiven : AssetCreationEndAction
        {
            public SoundGraphModel model;

            public override void Action(EntityId entityId, string pathName, string resourceFile)
            {
                SoundGraphAsset asset = model != null ? SoundGraphFiles.Create(AssetDatabase.GenerateUniqueAssetPath(pathName), model) : SoundGraphFiles.CreatePart(AssetDatabase.GenerateUniqueAssetPath(pathName));
                Selection.activeObject = asset;
                AssetDatabase.OpenAsset(asset);
            }
        }

        /// <summary>Places the nodes of a drawing anew, as one step of undo.</summary>
        public static void Tidy(SoundGraphDrawing drawing)
        {
            drawing.UndoBeginRecordGraph("Tidy Sound Graph");
            try { SoundGraphLayout.Apply(drawing); }
            finally { drawing.UndoEndRecordGraph(); }
        }
    }

    /// <summary>In the graph window's toolbar: places the nodes from left to right.</summary>
    [EditorToolbarElement(Id, typeof(EditorWindow))]
    [GraphToolbarElement(Id, typeof(SoundGraphDrawing))]
    public sealed class SoundGraphTidyButton : EditorToolbarButton, IAccessContainerWindow
    {
        public const string Id = "Sonosthesia/SoundGraph/Tidy";

        public EditorWindow containerWindow { get; set; }

        public SoundGraphTidyButton()
        {
            text = "Tidy";
            tooltip = "Place the nodes from left to right, so that none covers another.";
            clicked += () =>
            {
                if (containerWindow is IGraphWindow { Graph: SoundGraphDrawing drawing }) SoundGraphTemplates.Tidy(drawing);
            };
        }
    }
}
