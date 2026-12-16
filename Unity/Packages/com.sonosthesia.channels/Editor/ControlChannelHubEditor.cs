using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Channels.Editor
{
    /// <summary>
    /// The hub's Inspector (Design §15): its rows, its problems, and per channel the live table:
    /// one row per strand in use (phase, stream, parent, age, fields, end reason), then the
    /// capacity and the counters. It follows the table while playing. Element names are public
    /// so that a test can build it from code and read it.
    /// </summary>
    [CustomEditor(typeof(ControlChannelHub))]
    public sealed class ControlChannelHubEditor : UnityEditor.Editor
    {
        public const string ProblemsName = "hub-problems";
        public const string LiveName = "hub-live";
        public const string ChannelPrefix = "channel-";
        public const string SummaryName = "channel-summary";
        public const string CountersName = "channel-counters";
        public const string StrandPrefix = "strand-";
        public const string OrderName = "hub-order";
        public const string WriterName = "channel-writer";

        private VisualElement _problems;
        private VisualElement _live;

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            root.Add(new PropertyField(serializedObject.FindProperty("channels"), "Channels"));
            root.Add(new PropertyField(serializedObject.FindProperty("clock"), "Clock"));
            root.Add(new PropertyField(serializedObject.FindProperty("sceneDefault"), "Scene Default"));

            _problems = new VisualElement { name = ProblemsName };
            _problems.style.marginTop = 6;
            root.Add(_problems);

            Label heading = new("Live table");
            heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            heading.style.marginTop = 8;
            root.Add(heading);
            _live = new VisualElement { name = LiveName };
            root.Add(_live);

            RefreshNow();
            root.schedule.Execute(() =>
            {
                if (Application.isPlaying || _live.childCount == 0)
                    RefreshNow();
            }).Every(200);
            return root;
        }

        /// <summary>Rebuilds the problems and the live table from the hub as it is now.</summary>
        public void RefreshNow()
        {
            ControlChannelHub hub = target as ControlChannelHub;
            if (hub == null || _problems == null) return;

            _problems.Clear();
            foreach (string problem in hub.Problems)
                _problems.Add(new HelpBox(problem, HelpBoxMessageType.Warning));

            _live.Clear();
            _live.Add(new Label("Step: " + hub.DescribeOrder()) { name = OrderName });
            for (int i = 0; i < hub.ChannelCount; i++)
                _live.Add(BuildChannel(hub, hub.GetChannel(i)));
            if (hub.ChannelCount == 0)
                _live.Add(new Label("No channel."));
        }

        private static VisualElement BuildChannel(ControlChannelHub hub, ControlChannel channel)
        {
            VisualElement box = new() { name = ChannelPrefix + channel.Name };
            box.style.marginTop = 4;
            box.style.marginBottom = 4;
            Label title = new($"{channel.Name}  ({channel.Schema.Name})");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            box.Add(title);
            box.Add(new Label(Summary(channel)) { name = SummaryName });
            ChannelOperation writer = hub.WriterOf(channel);
            box.Add(new Label(writer != null ? $"written by the operation '{writer.name}' ({writer.GetType().Name})" : "written by sources")
                { name = WriterName });
            box.Add(new Label(channel.Counters.ToString()) { name = CountersName });
            foreach (int strand in channel.ActiveStrands)
            {
                box.Add(new Label(Row(channel, strand)) { name = StrandPrefix + strand });
            }
            return box;
        }

        /// <summary>"capacity 16 of 1024, 3 in use, 2 live, tail 0.5 s, Refuse".</summary>
        public static string Summary(ControlChannel channel) =>
            $"capacity {channel.Capacity} of {channel.MaximumCapacity}, {channel.InUse} in use, {channel.LiveCount} live, " +
            $"tail {channel.Tail.ToString("0.###", CultureInfo.InvariantCulture)} s, {channel.WhenFull}";

        /// <summary>"3  Live  #12  parent -  age 0.420  pitch 4  level 0.8".</summary>
        public static string Row(ControlChannel channel, int strand)
        {
            StreamView view = channel.View(strand);
            StringBuilder builder = new();
            builder.Append(strand).Append("  ").Append(view.Phase).Append("  ").Append(view.Id)
                .Append("  parent ").Append(view.Parent)
                .Append("  age ").Append(view.Age.ToString("0.000", CultureInfo.InvariantCulture));
            foreach (ChannelField field in channel.Schema.Fields)
            {
                builder.Append("  ").Append(field.Name).Append(' ');
                for (int i = 0; i < field.Width; i++)
                {
                    if (i > 0) builder.Append(',');
                    builder.Append(view.Values[field.Offset + i].ToString("0.###", CultureInfo.InvariantCulture));
                }
            }
            if (view.IsReleased)
                builder.Append("  ended ").Append(view.EndReason);
            return builder.ToString();
        }
    }
}
