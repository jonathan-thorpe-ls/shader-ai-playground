using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.ProcGeo.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The deformer Inspectors name the serialized fields they show. One that names a field that is
    /// not there logs an error, which fails the test.
    /// </summary>
    public sealed class DeformerInspectorTests
    {
        public static IEnumerable<Type> Components() =>
            TypeCache.GetTypesDerivedFrom<SpatialDeformerComponent>()
                .Where(t => !t.IsAbstract && t.Assembly == typeof(PathOffsetDeformer).Assembly)
                // Its Inspector is built by hand and names no list of fields.
                .Where(t => t != typeof(RegionMotionDeformer))
                .OrderBy(t => t.Name);

        [TestCaseSource(nameof(Components))]
        public void TheInspectorFindsEveryFieldItNames(Type component)
        {
            GameObject go = new("Deformer") { hideFlags = HideFlags.HideAndDontSave };
            UnityEditor.Editor editor = null;
            try
            {
                go.SetActive(false);
                editor = UnityEditor.Editor.CreateEditor(go.AddComponent(component));
                Assert.That(editor.CreateInspectorGUI().childCount, Is.GreaterThan(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(editor);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TwelveInspectorsNameTheirFields() =>
            Assert.That(TypeCache.GetTypesDerivedFrom<PathDeformerEditorBase>().Count(t => !t.IsAbstract), Is.GreaterThanOrEqualTo(12));
    }
}
