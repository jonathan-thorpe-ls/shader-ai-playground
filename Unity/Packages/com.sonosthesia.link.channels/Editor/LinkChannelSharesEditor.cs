using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The Inspector of <see cref="LinkChannelShares"/> (plan of Phase 5, D6): its <b>+</b> adds a row
    /// that works, readable and with the first channel not yet shared, where Unity's own adds a
    /// blank one or a copy of the last; and each row that does not work says why.
    /// </summary>
    [CustomEditor(typeof(LinkChannelShares))]
    public sealed class LinkChannelSharesEditor : UnityEditor.Editor
    {
        public const string RowsName = "shares-rows";
        public const string ProblemsName = "shares-problems";

        private VisualElement _problems;

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            root.Add(new PropertyField(serializedObject.FindProperty("connection")));
            ListView rows = new()
            {
                name = RowsName,
                bindingPath = "rows",
                headerTitle = "Rows",
                showFoldoutHeader = true,
                showAddRemoveFooter = true,
                showBoundCollectionSize = false,
                reorderable = true,
                reorderMode = ListViewReorderMode.Animated,
                showBorder = true,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                overridingAddButtonBehavior = (_, _) => AddRow((LinkChannelShares)target)
            };
            root.Add(rows);
            _problems = new VisualElement { name = ProblemsName };
            _problems.style.marginTop = 6;
            root.Add(_problems);
            RefreshNow();
            root.schedule.Execute(RefreshNow).Every(500);
            return root;
        }

        /// <summary>Writes the problems again.</summary>
        public void RefreshNow()
        {
            if (_problems == null || target is not LinkChannelShares shares) return;
            _problems.Clear();
            foreach ((string text, int _) in LinkShareProblems.Of(shares)) _problems.Add(new HelpBox(text, HelpBoxMessageType.Warning));
        }

        /// <summary>Adds the row of <see cref="LinkChannelShares.NewRow"/>, undoable; its index.</summary>
        public static int AddRow(LinkChannelShares shares) => AddRow(shares, shares.NewRow());

        public static int AddRow(LinkChannelShares shares, LinkChannelShares.Row row)
        {
            SerializedObject o = new(shares);
            SerializedProperty rows = o.FindProperty("rows");
            int at = rows.arraySize;
            rows.InsertArrayElementAtIndex(at);
            SerializedProperty p = rows.GetArrayElementAtIndex(at);
            p.FindPropertyRelative("channel").stringValue = row.channel;
            p.FindPropertyRelative("sharedAs").stringValue = row.sharedAs;
            p.FindPropertyRelative("access").intValue = (int)row.access;
            Undo.SetCurrentGroupName("Share a Channel");
            o.ApplyModifiedProperties();
            shares.MarkChanged();
            return at;
        }
    }
}
