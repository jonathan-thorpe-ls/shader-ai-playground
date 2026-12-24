using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Testing.Tests
{
    /// <summary>
    /// Every component of the packages is in the Add Component menu under its section,
    /// <c>Sonosthesia/Section/Name</c>, or hidden from it by an empty path.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ComponentMenuTests
    {
        private static readonly Dictionary<string, string> Sections = new()
        {
            ["channels"] = "Channels",
            ["instrument"] = "Instrument",
            ["link"] = "Link",
            ["midi"] = "MIDI",
            ["procgeo"] = "Reactive Geometry",
            ["signals"] = "Signals",
            ["sound"] = "Sound",
            ["visuals"] = "Visuals",
            ["xr"] = "XR"
        };

        [Test]
        public void EveryComponentIsUnderItsSection()
        {
            List<string> problems = new();
            int components = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Packages" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith("Packages/com.sonosthesia.") || path.Contains("/Tests/") || path.Contains("/Editor")) continue;
                Type type = AssetDatabase.LoadAssetAtPath<MonoScript>(path).GetClass();
                if (type == null || type.IsAbstract || !typeof(MonoBehaviour).IsAssignableFrom(type)) continue;
                components++;
                string menu = ((AddComponentMenu)Attribute.GetCustomAttribute(type, typeof(AddComponentMenu), false))?.componentMenu;
                if (menu == string.Empty) continue;
                string area = path.Split('/')[1].Split('.')[2];
                if (!Sections.TryGetValue(area, out string section))
                    problems.Add($"{path}: no section is named here for '{area}'");
                else if (menu == null || !menu.StartsWith($"Sonosthesia/{section}/"))
                    problems.Add($"{path}: '{menu}' is not under Sonosthesia/{section}/");
            }
            Assert.That(problems, Is.Empty);
            Assert.That(components, Is.GreaterThan(100));
        }
    }
}
