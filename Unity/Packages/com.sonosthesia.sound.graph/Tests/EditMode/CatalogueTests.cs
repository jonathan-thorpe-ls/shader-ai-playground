// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M2).

using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Tests
{
    public class CatalogueTests
    {
        static string[] Types() => SoundNodeCatalogue.All.Select(n => n.id).ToArray();

        [Test]
        public void EveryModuleIsANode()
        {
            var modules = SoundNodeCatalogue.All.Where(n => n.op == GraphOp.Source || n.op == GraphOp.Insert || n.op == GraphOp.Effect).Select(n => n.module).ToList();
            Assert.That(modules, Is.Unique);
            Assert.That(modules.Count, Is.EqualTo(ModuleCatalogue.SourceCount + ModuleCatalogue.InsertCount + ModuleCatalogue.EffectCount));
        }

        [Test]
        public void IdsAndLabelsAreUnique()
        {
            Assert.That(Types(), Is.Unique);
            // A module and a node of the graph's own must not be mistaken for one another in the window's search.
            Assert.That(SoundNodeCatalogue.All.GroupBy(n => n.group + "/" + n.label).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty);
        }

        [TestCaseSource(nameof(Types))]
        public void ANodeIsWhole(string type)
        {
            SoundNodeInfo n = SoundNodeCatalogue.Of(type);
            Assert.That(n.label, Is.Not.Empty);
            Assert.That(n.group, Is.Not.Empty);
            Assert.That(n.summary, Is.Not.Empty);
            // Inputs and options share one list of names: a value is found by its name alone.
            Assert.That(n.inputs.Select(p => p.id).Concat(n.options.Select(o => o.id)), Is.Unique);
            Assert.That(n.outputs.Select(p => p.id), Is.Unique);
            foreach (NodePortInfo p in n.inputs.Concat(n.outputs)) Assert.That(p.summary, Is.Not.Null.And.Not.Empty, p.id);
            foreach (NodePortInfo p in n.inputs.Where(p => p.kind == PortKind.Control))
            {
                Assert.That(p.spec.min, Is.LessThan(p.spec.max), p.id);
                Assert.That(p.spec.defaultValue, Is.InRange(p.spec.min, p.spec.max), p.id);
                if (p.taper == ParamTaper.Exponential) Assert.That(p.spec.min, Is.GreaterThan(0f), p.id);
            }
            foreach (NodeOptionInfo o in n.options)
            {
                Assert.That(o.summary, Is.Not.Null.And.Not.Empty, o.id);
                if (o.IsText) Assert.That(o.defaultText, Is.Not.Null, o.id);
                else Assert.That(o.defaultValue, Is.InRange(o.min, o.max), o.id);
                if (o.kind == NodeOptionKind.Choice) Assert.That(o.choices.Length, Is.EqualTo((int)o.max + 1), o.id);
            }
        }
    }
}
