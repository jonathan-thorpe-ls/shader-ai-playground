#if UNITY_EDITOR
using UnityEditor;

namespace Sonosthesia.Testing
{
    /// <summary>
    /// The one folder under <c>Assets</c> for the assets a test writes: <see cref="Begin"/> makes it
    /// empty, <see cref="Clear"/> deletes it. Git ignores it, so what an interrupted run leaves is
    /// never committed, and the next run removes it.
    /// </summary>
    public static class TestAssets
    {
        private const string Name = "TestTemporary";
        public const string Folder = "Assets/" + Name;

        public static void Begin()
        {
            Clear();
            AssetDatabase.CreateFolder("Assets", Name);
        }

        public static void Clear()
        {
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }
    }
}
#endif
