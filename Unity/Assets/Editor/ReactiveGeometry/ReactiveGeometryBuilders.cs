using UnityEditor;
using static Sonosthesia.ProcGeo.DemoTools.ReactiveGeometryDemoUtility;

namespace Sonosthesia.ProcGeo.DemoTools
{
    /// <summary>Builds every Reactive Geometry demo scene (Phase 7, M7 and M8).</summary>
    public static class ReactiveGeometryBuilders
    {
        [MenuItem(MenuRoot + "Create All", priority = 0)]
        private static void AllMenu() { if (ConfirmReplaceOpenScenes()) BuildAll(); }

        public static void BuildAll()
        {
            ReactiveGeometryPhase1Builder.BuildAll();
            ReactiveGeometryPhase2Builder.BuildAll();
            ReactiveGeometryPhase3Builder.BuildAll();
            ReactiveGeometryPhase4Builder.BuildAll();
            ReactiveGeometryPhase5Builder.BuildAll();
            ReactiveGeometryPhase6Builder.BuildAll();
        }
    }
}
