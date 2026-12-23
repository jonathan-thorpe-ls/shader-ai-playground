using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// Every node of a control graph explains itself: a tooltip on its header, on each option and on
    /// each port. Nodes with a text option are wide enough to show a signal name (Design.md §15.6).
    /// Node types are found by reflection, so nodes of other packages (XAS) are covered too.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlNodeTooltipTests
    {
        private const string FixturePath = "Assets/Scenes/ControlSignals/TooltipFixture.controlgraph";

        /// <summary>The narrowest a wide node is drawn (ControlWideNode.uss).</summary>
        private const float WideRenderedWidth = 368f;

        private static readonly MethodInfo TrySetValue =
            typeof(INodeOption).GetMethods().First(method => method.Name == nameof(INodeOption.TrySetValue));

        private static IEnumerable<Type> NodeTypes() =>
            TypeCache.GetTypesDerivedFrom<ControlNode>()
                .Where(type => !type.IsAbstract && type.GetCustomAttribute<NodeAttribute>() != null)
                .OrderBy(type => type.FullName);

        [TearDown]
        public void DeleteFixture() => AssetDatabase.DeleteAsset(FixturePath);

        [Test]
        public void EveryNode_HasHeaderOptionAndPortTooltips()
        {
            var graph = GraphDatabase.CreateGraph<ControlSignalGraph>(FixturePath);
            var problems = new List<string>();
            int checkedNodes = 0;
            foreach (Type type in NodeTypes())
            {
                // The node as created, then once per value of each option that changes its ports.
                ControlNode node = Create(graph, type, null, null);
                CheckTooltips(node, type.Name, problems);
                checkedNodes++;
                foreach ((string option, object value) in Variations(node))
                {
                    ControlNode variant = Create(graph, type, option, value);
                    CheckTooltips(variant, $"{type.Name} ({option} = {value})", problems);
                }
            }
            Assert.That(checkedNodes, Is.GreaterThan(100), "the node types were found");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void NodesWithATextOption_AreWide()
        {
            var graph = GraphDatabase.CreateGraph<ControlSignalGraph>(FixturePath);
            var problems = new List<string>();
            int wide = 0;
            foreach (Type type in NodeTypes())
            {
                ControlNode node = Create(graph, type, null, null);
                bool hasText = node.NodeOptions.Any(option => option.DataType == typeof(string));
                bool isWide = ControlGraphLayout.IsWide(type);
                if (hasText && !isWide)
                    problems.Add($"{type.Name} has a text option but does not use ControlNode.WideStylesheet");
                if (!hasText && isWide)
                    problems.Add($"{type.Name} is wide but has no text option");
                if (isWide)
                {
                    wide++;
                    float estimate = ControlGraphLayout.EstimateSize(node).x;
                    if (estimate < WideRenderedWidth)
                        problems.Add($"{type.Name}: the layout estimates {estimate} px, the node is drawn {WideRenderedWidth} px wide");
                }
            }
            Assert.That(wide, Is.GreaterThanOrEqualTo(2), "Input and Output are wide");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        private static ControlNode Create(Graph graph, Type type, string option, object value)
        {
            var node = (ControlNode)Activator.CreateInstance(type);
            graph.AddNode(node);
            if (option != null)
            {
                INodeOption target = node.GetNodeOptionByName(option);
                object set = TrySetValue.MakeGenericMethod(target.DataType).Invoke(target, new[] { value });
                Assert.That(set, Is.EqualTo(true), $"{type.Name}: {option} = {value}");
            }
            node.DefineNode();
            return node;
        }

        /// <summary>Option values that may change a node's ports or options: every enum value, and port counts.</summary>
        private static List<(string, object)> Variations(INode node)
        {
            var variations = new List<(string, object)>();
            foreach (INodeOption option in node.NodeOptions)
            {
                if (option.DataType.IsEnum)
                {
                    foreach (object value in Enum.GetValues(option.DataType))
                        variations.Add((option.Name, value));
                }
                else if (option.DataType == typeof(int) && option.Name == "Count")
                {
                    variations.Add((option.Name, 3));
                    variations.Add((option.Name, 8));
                }
            }
            return variations;
        }

        private static void CheckTooltips(INode node, string label, List<string> problems)
        {
            if (string.IsNullOrWhiteSpace(node.Tooltip))
                problems.Add($"{label}: no header tooltip");
            foreach (INodeOption option in node.NodeOptions)
            {
                if (string.IsNullOrWhiteSpace(option.Tooltip))
                    problems.Add($"{label}: option '{option.Name}' has no tooltip");
            }
            foreach (IPort port in node.GetInputPorts().Concat(node.GetOutputPorts()))
            {
                // A port tooltip is a description, a blank line, then the kind and type of the port.
                string tooltip = port.Tooltip;
                if (string.IsNullOrWhiteSpace(tooltip))
                    problems.Add($"{label}: port '{port.Name}' has no tooltip");
                else if (!tooltip.Contains("\n\n"))
                    problems.Add($"{label}: port '{port.Name}' has no description, only '{tooltip}'");
                else if (!tooltip.Contains("Input: ") && !tooltip.Contains("Output: "))
                    problems.Add($"{label}: port '{port.Name}' does not say what it carries");
            }
        }
    }
}
