using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Channels.Editor
{
    /// <summary>
    /// The part that the Inspectors of the two players share (Virtual Instrument Design §15.6): what
    /// keeps the player from playing, a row per field of its channel with what it moves on the present
    /// patch and its value now, and a button that adds a field of this instrument to the hub row.
    /// Element names are public so that a test can build it from code and read it.
    /// </summary>
    public sealed class SoundPlayerView : VisualElement
    {
        public const string ProblemsName = "player-problems", RowsName = "player-fields", StatusName = "player-status", AddName = "player-add-field";

        private readonly MonoBehaviour _player;
        private readonly bool _voice;
        private readonly Func<SynthHostBase> _host;
        private readonly Func<ControlChannel> _channel;
        private readonly Func<IReadOnlyList<string>> _problems;
        private readonly Func<string> _channelName, _status;
        private readonly VisualElement _problemBox, _table;
        private readonly Button _add;
        private readonly Label _statusLabel;
        private readonly List<Label> _values = new();
        private List<SoundFieldRow> _rows = new();
        private ISoundTarget _target;
        private ChannelSchema _schema;
        private int _version = int.MinValue;
        private string _said;

        /// <summary>The rows shown now.</summary>
        public IReadOnlyList<SoundFieldRow> Rows => _rows;

        public SoundPlayerView(MonoBehaviour player, bool voice, Func<SynthHostBase> host, Func<string> channelName, Func<ControlChannel> channel,
            Func<IReadOnlyList<string>> problems, Func<string> status)
        {
            _player = player;
            _voice = voice;
            _host = host;
            _channelName = channelName;
            _channel = channel;
            _problems = problems;
            _status = status;
            style.marginTop = 6;
            _problemBox = new VisualElement { name = ProblemsName };
            Add(_problemBox);
            Label title = new(voice ? "What each field moves, on one voice" : "What each field moves, for all voices");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginTop = 4;
            Add(title);
            _table = new VisualElement { name = RowsName };
            Add(_table);
            _add = new Button(OpenMenu) { name = AddName, text = "Add a Field of This Instrument…", tooltip = "Adds a field to the channel's row in the hub: a parameter that this instrument alone has." };
            _add.style.alignSelf = Align.FlexStart;
            _add.style.marginTop = 4;
            Add(_add);
            _statusLabel = new Label { name = StatusName };
            _statusLabel.style.marginTop = 4;
            _statusLabel.style.whiteSpace = WhiteSpace.Normal;
            Add(_statusLabel);
            RefreshNow();
            schedule.Execute(RefreshNow).Every(200);
        }

        public void RefreshNow()
        {
            if (_player == null) return;
            IReadOnlyList<string> problems = _problems();
            string said = string.Join("\n", problems);
            if (said != _said)
            {
                _said = said;
                _problemBox.Clear();
                foreach (string problem in problems) _problemBox.Add(new HelpBox(problem, HelpBoxMessageType.Warning));
            }
            SynthHostBase host = _host();
            if (_target?.Host != host || (host == null && _target != null))
            {
                _target = SoundTargets.For(host);
                _version = int.MinValue;
            }
            ChannelSchema common = _voice ? SoundVoiceSchema.Schema : SoundSharedSchema.Schema;
            ChannelSchema schema = _channel()?.Schema ?? common;
            int version = _target?.RefreshVersion() ?? 0;
            if (!ReferenceEquals(schema, _schema) || version != _version)
            {
                _schema = schema;
                _version = version;
                _rows = SoundFieldRows.Build(schema, _target, _voice);
                FillTable();
            }
            _add.SetEnabled(_target != null && _channel() != null && SoundMapping.Fits(common.Name, schema.Name));
            ShowValues(host);
            _statusLabel.text = _status();
        }

        private void FillTable()
        {
            _table.Clear();
            _values.Clear();
            foreach (SoundFieldRow row in _rows)
            {
                VisualElement line = new() { name = row.Field };
                line.style.flexDirection = FlexDirection.Row;
                if (!row.Reached) line.style.opacity = 0.5f;
                Label field = new(row.Field) { tooltip = row.Mode switch { ChannelFieldMode.Fixed => "Known at the begin.", ChannelFieldMode.Final => "Known at the end.", _ => "Changes while the stream lives." } };
                field.style.width = 110;
                field.style.flexShrink = 0;
                if (row.Added) field.style.unityFontStyleAndWeight = FontStyle.Italic;
                Label value = new();
                value.style.width = _voice ? 52 : 130;
                value.style.flexShrink = 0;
                Label what = new(row.What);
                what.style.whiteSpace = WhiteSpace.Normal;
                what.style.flexShrink = 1;
                what.style.flexGrow = 1;
                line.Add(field);
                line.Add(value);
                line.Add(what);
                _table.Add(line);
                _values.Add(value);
            }
        }

        private void ShowValues(SynthHostBase host)
        {
            ControlChannel channel = _channel();
            int strand = _voice ? SoundFieldRows.LatestStrand(channel) : -1;
            StreamView view = strand >= 0 ? channel.View(strand) : default;
            for (int i = 0; i < _rows.Count; i++)
            {
                SoundFieldRow row = _rows[i];
                string text = !_voice ? SoundFieldRows.SharedNow(host, row)
                    : strand < 0 || row.Handle.Type != ChannelFieldType.Float || row.Mode == ChannelFieldMode.Final ? "–"
                    : view.GetFloat(row.Handle).ToString("0.00", CultureInfo.InvariantCulture);
                if (_values[i].text != text) _values[i].text = text;
            }
        }

        private void OpenMenu()
        {
            GenericMenu menu = new();
            foreach ((string heading, string field) in SoundFieldRows.Addable(_schema, _target, _voice))
            {
                if (_voice)
                {
                    // When a value is known is part of what the field is.
                    Item(menu, $"Changing/{field}", field, ChannelFieldMode.Changing);
                    Item(menu, $"Known at the begin/{field}", field, ChannelFieldMode.Fixed);
                    Item(menu, $"Known at the end/{field}", field, ChannelFieldMode.Final);
                }
                else Item(menu, $"{heading}/{field}", field, ChannelFieldMode.Changing);
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("This instrument has nothing more to add"));
            menu.DropDown(_add.worldBound);
        }

        private void Item(GenericMenu menu, string path, string field, ChannelFieldMode mode) =>
            menu.AddItem(new GUIContent(path), false, () => AddField(field, mode));

        /// <summary>What a choice in the button's menu does. False, with a word in the console, when the hub row does not take it.</summary>
        public bool AddField(string field, ChannelFieldMode mode)
        {
            ControlChannelHub.TryFind(_player.transform, _channelName(), out _, out ControlChannelHub hub);
            bool added = SoundFieldRows.TryAdd(hub, _channelName(), field, mode, out string error);
            if (!added) Debug.LogWarning($"'{field}' was not added: {error}", _player);
            RefreshNow();
            return added;
        }
    }
}
