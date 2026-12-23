using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Graph.Editor;
using Sonosthesia.Midi;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The Link window (plan of Phase 5, §5.4), <i>Window &gt; Sonosthesia &gt; Link</i>: the scene's channels
    /// with who writes and reads them and, in Play Mode, their streams; the graph maps; what is wrong,
    /// in one list, with its remedies; the hub, its peers and its routes, read over a connection of
    /// the window's own. It changes a scene only when a button is pressed, each time one step of Undo,
    /// and never the hub. It draws ten times a second while it is seen, and not at all when hidden.
    /// </summary>
    public sealed class LinkWindow : EditorWindow
    {
        private const double DrawInterval = 0.1, ReadInterval = 0.5;

        [SerializeField] private string address = "";
        [SerializeField] private bool localOnly = true;
        [SerializeField] private string session = "";
        [SerializeField] private List<string> opened = new();

        private LinkHubWatch _hub;
        private LinkRouteGraphs _graphs;
        private bool _hidden;
        private double _nextDraw, _nextRead;
        private string _notice = "";
        private string _sessionKey, _toolOutput = "";
        private LinkSessionFile _session;
        private string _sessionProblem;
        private readonly List<LinkStreamBars> _bars = new();
        private readonly List<(ControlChannel channel, Label label)> _counts = new();
        private readonly Dictionary<string, float> _fixed = new();

        private Label _headline, _reason, _noticeLabel, _notPlayingText;
        private VisualElement _notPlaying;
        private TextField _address;
        private Button _stop;
        private Foldout _output;
        private Label _outputText;
        private LinkSection _problems, _scene, _maps, _peers, _routes, _sessionSection;
        private VisualElement _addChannel;
        private TextField _newName;
        private DropdownField _newSchema;
        private LinkFieldEditor _newFields;
        private Label _newText;
        private Button _newAdd;

        /// <summary>Asks a person before something is added or replaced that the button does not name: a title, the words, the button that agrees. Tests answer in their place.</summary>
        internal static Func<string, string, string, bool> Ask = (title, text, yes) => EditorUtility.DisplayDialog(title, text, yes, "Cancel");

        /// <summary>Where graphs are taken to and exported to, in place of the scene's folder and <c>Link/Graphs</c>; for tests.</summary>
        internal static (string assets, string files) TestFolders;

        /// <summary>A hub in memory for the windows opened while it is set; for tests.</summary>
        internal static (ILinkPumpedTransports hub, IMidiClock clock) TestHub;

        /// <summary>The scene and the problems as they were last read.</summary>
        public LinkSceneModel Model { get; private set; }
        public IReadOnlyList<LinkProblem> Problems { get; private set; } = Array.Empty<LinkProblem>();
        public LinkHubWatch Hub => _hub;

        /// <summary>Counts the draws, and the last one's time in microseconds; for the cost test.</summary>
        public int Draws { get; private set; }
        public double LastDrawMicroseconds { get; private set; }

        [MenuItem("Window/Sonosthesia/Link")]
        public static LinkWindow Open()
        {
            LinkWindow w = GetWindow<LinkWindow>();
            w.titleContent = new GUIContent("Link");
            w.minSize = new Vector2(420, 260);
            return w;
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Link");
            _hub = new LinkHubWatch(TestHub.hub, TestHub.clock);
            _graphs = new LinkRouteGraphs(_hub);
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayMode;
            Undo.undoRedoPerformed += ReadSoon;
            EditorApplication.hierarchyChanged += ReadSoon;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            Undo.undoRedoPerformed -= ReadSoon;
            EditorApplication.hierarchyChanged -= ReadSoon;
            _hub?.Dispose();
            _hub = null;
        }

        private void OnBecameVisible() => _hidden = false;
        private void OnBecameInvisible() => _hidden = true;
        private void ReadSoon() => _nextRead = 0.0;

        // Channels are made again when Play Mode begins and ends: what was drawn of them is let go.
        private void OnPlayMode(PlayModeStateChange change)
        {
            _bars.Clear();
            _counts.Clear();
            _scene?.Forget();
            ReadSoon();
        }

        // ------------------------------------------------------------------ the parts that stay

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = root.style.paddingRight = 6;
            root.style.paddingTop = 4;

            VisualElement hub = new() { name = "link-hub" };
            hub.style.flexShrink = 0;
            hub.Add(_headline = LinkUi.Text("", 0f, null, "hub-headline", true));
            hub.Add(_reason = LinkUi.Text("", 0f, LinkUi.Dim, "hub-reason"));
            VisualElement tools = LinkUi.Row("hub-tools");
            tools.Add(LinkUi.Button("Start hub ▾", StartMenu, "hub-start", "Start the hub on this machine, from Link/target/release"));
            tools.Add(_stop = LinkUi.Button("Stop", () => LinkHubProcess.Stop(), "hub-stop", "Stop the hub this window started"));
            tools.Add(LinkUi.Button("Session ▾", SessionMenu, "hub-session", "Tell a hub session's routes against this scene, with no hub"));
            tools.Add(LinkUi.Button("Folders ▾", FolderMenu, "hub-folders"));
            _address = new TextField { value = address, isDelayed = true, name = "hub-address", tooltip = "host or host:port. Empty: where the scene's connection goes, or the first hub found." };
            _address.textEdition.placeholder = "address: as the scene";
            _address.style.width = 170;
            _address.RegisterValueChangedCallback(e =>
            {
                address = e.newValue?.Trim() ?? "";
                ReadSoon();
            });
            tools.Add(_address);
            hub.Add(tools);
            _output = new Foldout { text = "Output", value = false, name = "hub-output" };
            _output.Add(_outputText = LinkUi.Text("", 0f, LinkUi.Dim));
            _outputText.selection.isSelectable = true;
            hub.Add(_output);
            root.Add(hub);

            root.Add(_notPlaying = LinkUi.Row("link-not-playing"));
            _notPlaying.style.flexShrink = 0;
            _notPlaying.Add(LinkUi.Text("△", 20f, LinkUi.Warning));
            _notPlaying.Add(_notPlayingText = LinkUi.Text("", 0f, LinkUi.Warning, "not-playing-text"));
            _notPlayingText.style.flexGrow = 1;
            _notPlayingText.style.flexBasis = 200;
            _notPlaying.Add(LinkUi.Button("Play", EditorApplication.EnterPlaymode, "not-playing-play", "Enter Play Mode"));

            root.Add(_noticeLabel = LinkUi.Text("", 0f, LinkUi.Warning, "link-notice"));

            ScrollView scroll = new() { name = "link-scroll" };
            scroll.style.flexGrow = 1;
            root.Add(scroll);
            scroll.Add(_problems = new LinkSection("link-problems", "Problems"));
            scroll.Add(_scene = new LinkSection("link-scene", "Scene"));
            scroll.Add(BuildAddChannel());
            scroll.Add(_maps = new LinkSection("link-maps", "Maps in the scene"));
            scroll.Add(_sessionSection = new LinkSection("link-session", "Session"));
            scroll.Add(_routes = new LinkSection("link-routes", "Routes"));
            scroll.Add(_peers = new LinkSection("link-peers", "Hub: peers and channels"));
            DrawNow();
        }

        // ------------------------------------------------------------------ the draw

        private void Tick()
        {
            if (_hub == null) return;
            _hub.Tick();
            double now = EditorApplication.timeSinceStartup;
            if (_hidden || _scene == null || now < _nextDraw) return;
            _nextDraw = now + DrawInterval;
            long t = System.Diagnostics.Stopwatch.GetTimestamp();
            Draw(now >= _nextRead);
            LastDrawMicroseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1e6 / System.Diagnostics.Stopwatch.Frequency;
            Draws++;
        }

        /// <summary>Reads the scene and draws at once; after an action, and for tests.</summary>
        public void DrawNow()
        {
            if (_scene == null || _hub == null) return;
            Draw(true);
        }

        private void Draw(bool read)
        {
            if (read)
            {
                _nextRead = EditorApplication.timeSinceStartup + ReadInterval;
                Model = LinkSceneModel.Read();
                _hub.Follow(address, LinkHubProcess.Address, Model.Connection);
                Problems = LinkProblems.Of(Model, _hub);
                DrawHub();
                DrawNotPlaying();
                DrawProblems();
                DrawScene();
                DrawMaps();
                DrawSession();
                DrawRoutes();
                DrawPeers();
            }
            if (!Application.isPlaying) return;
            foreach ((ControlChannel channel, Label label) in _counts)
            {
                string n = Count(channel);
                if (label.text != n) label.text = n;
            }
            foreach (LinkStreamBars b in _bars) b.Refresh();
        }

        private static string Count(ControlChannel c) => Application.isPlaying ? c.LiveCount.ToString() : "";

        private void DrawHub()
        {
            Put(_headline, _hub.Headline);
            _headline.style.color = _hub.IsConnected ? new StyleColor(StyleKeyword.Null) : new StyleColor(LinkUi.Warning);
            Put(_reason, _hub.Reason);
            _reason.style.display = _hub.Reason.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            bool running = LinkHubProcess.Running != null;
            _stop.SetEnabled(running);
            string output = string.Join("\n", LinkHubProcess.Lines.TakeLast(40)) + (_toolOutput.Length > 0 ? "\n" + _toolOutput : "");
            output = output.Trim();
            _output.style.display = output.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            string title = running ? $"Output: {LinkHubProcess.What}" : "Output";
            if (_output.text != title) _output.text = title;
            Put(_outputText, output);
            Put(_noticeLabel, _notice);
            _noticeLabel.style.display = _notice.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Outside Play Mode the hub sees none of the scene's channels, unless its connection is told to connect all the same.</summary>
        private void DrawNotPlaying()
        {
            string text = NotPlaying(Model, Application.isPlaying);
            _notPlaying.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None;
            Put(_notPlayingText, text ?? "");
        }

        /// <summary>What the window warns of outside Play Mode, or null when there is nothing to say.</summary>
        internal static string NotPlaying(LinkSceneModel m, bool playing)
        {
            if (playing || m.Channels.Count == 0) return null;
            if (m.Connection != null && m.Connection.ConnectInEditMode) return null;
            string shared = string.Join(", ", m.Channels.Where(c => c.IsShared).Select(c => c.SharedAs));
            return shared.Length > 0
                ? $"Not in Play Mode: this scene's shared channels ({shared}) are not declared to the hub, and no stream passes."
                : "Not in Play Mode: this scene's channels are not declared to the hub, and no stream passes.";
        }

        private static void Put(Label l, string text)
        {
            if (l.text != text) l.text = text;
        }

        /// <summary>Does what a button says, tells what refused it, and draws again.</summary>
        private void Do(Action action)
        {
            _notice = "";
            try
            {
                action();
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                _notice = e.Message;
            }
            DrawNow();
        }

        private void DrawProblems()
        {
            int errors = Problems.Count(p => !p.IsWarning), warnings = Problems.Count - errors;
            string title = Problems.Count == 0 ? "Problems: none" : $"Problems ({errors}{(warnings > 0 ? $", {warnings} warning{(warnings == 1 ? "" : "s")}" : "")})";
            _problems.Show(title, string.Join("\n", Problems.Select(p => $"{p.IsWarning}{p}{(p.What != null ? p.What.GetHashCode() : 0)}")), into => AddProblems(into, Problems, "problem-"));
        }

        private void AddProblems(VisualElement into, IReadOnlyList<LinkProblem> problems, string prefix)
        {
            for (int i = 0; i < problems.Count; i++)
            {
                LinkProblem p = problems[i];
                VisualElement row = LinkUi.Row(prefix + i);
                row.Add(LinkUi.Text(p.IsWarning ? "△" : "●", 20f, p.IsWarning ? LinkUi.Warning : LinkUi.Error));
                Label words = LinkUi.Selects(p.Text, p.What);
                words.style.flexGrow = 1;
                words.style.flexBasis = 200;
                row.Add(words);
                if (p.Remedy != null) row.Add(LinkUi.Button(p.Remedy, () => Do(p.Apply), prefix + i + "-remedy"));
                into.Add(row);
            }
        }

        // ------------------------------------------------------------------ the scene

        private void DrawScene()
        {
            string scene = Model.Connection != null ? $" (client '{Model.ClientName}')" : " (no Link connection)";
            string name = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string title = $"Scene: {(string.IsNullOrEmpty(name) ? "Untitled" : name)}{scene}";
            _scene.Show(title, Model.Key + "\n" + string.Join(",", opened), into =>
            {
                _bars.Clear();
                _counts.Clear();
                if (Model.Channels.Count == 0)
                {
                    into.Add(LinkUi.Text(Model.Hubs.Count == 0
                        ? "The scene has no channel hub. Add a channel below: the window makes the hub it needs."
                        : "No channel yet. Add one below.", 0f, LinkUi.Dim, "scene-empty"));
                    return;
                }
                VisualElement head = LinkUi.Row();
                head.Add(LinkUi.Text("", 18f));
                foreach ((string t, float w) in new[] { ("Channel", 110f), ("Schema", 130f), ("Written by", 130f), ("Shared", 48f), ("Streams", 52f) }) head.Add(LinkUi.Text(t, w, LinkUi.Dim));
                into.Add(head);
                ControlChannelHub hub = null;
                foreach (LinkSceneModel.Channel c in Model.Channels)
                {
                    if (Model.Hubs.Count > 1 && c.Hub != hub) into.Add(LinkUi.Selects(c.Hub.name, c.Hub));
                    hub = c.Hub;
                    AddChannelRow(into, c);
                }
            });
        }

        private static string KeyOf(LinkSceneModel.Channel c) => $"{c.Hub.name}/{c.Name}";

        private void AddChannelRow(VisualElement into, LinkSceneModel.Channel c)
        {
            bool open = opened.Contains(KeyOf(c));
            VisualElement row = LinkUi.Row("channel-" + c.Name);
            Button arrow = LinkUi.Button(open ? "▾" : "▸", () =>
            {
                if (!opened.Remove(KeyOf(c))) opened.Add(KeyOf(c));
                DrawNow();
            }, "open-" + c.Name, "Its fields, who writes and reads it, its streams");
            arrow.style.width = 18;
            arrow.style.marginLeft = arrow.style.marginRight = 0;
            row.Add(arrow);
            row.Add(LinkUi.Selects(c.Name, c.Hub, 110f, "name"));
            row.Add(LinkUi.Text(c.Schema.Name, 130f, null, "schema"));
            row.Add(c.Writers.Count == 0 ? LinkUi.Text("nothing yet", 130f, LinkUi.Dim, "writer") : LinkUi.Selects(string.Join(", ", c.Writers.Select(w => w.Text)), c.Writers[0].What, 130f, "writer"));
            row.Add(LinkUi.Text(c.AccessText, 48f, c.IsShared && c.Access == 0 ? LinkUi.Error : null, "access"));
            Label count = LinkUi.Text(Count(c.Live), 52f, null, "count");
            row.Add(count);
            _counts.Add((c.Live, count));
            Button test = LinkUi.Button("Test", () => Do(() => LinkTestStream.Start(c, FixedOf(c))), "test-" + c.Name, LinkTestStream.WhyNot(c) ?? "One stream of a second, its changing fields rising and falling within their ranges");
            test.SetEnabled(LinkTestStream.WhyNot(c) == null);
            row.Add(test);
            if (!c.IsShared) row.Add(LinkUi.Button("Share", () => Share(c), "share-" + c.Name, "Share it with the hub, readable"));
            row.Add(LinkUi.Button("Map to ▾", () => MapMenu(c), "map-" + c.Name, "A graph in the scene from this channel to another"));
            row.Add(LinkUi.Button("Duplicate", () => Do(() => LinkSceneActions.Duplicate(c.Hub, c.Row)), "duplicate-" + c.Name));
            into.Add(row);
            if (!open) return;

            VisualElement detail = new VisualElement { name = "detail-" + c.Name }.Indented(24f);
            foreach (LinkGraphField f in c.Schema.Fields) detail.Add(FieldRow(c, f));
            if (c.Schema.Fields.Count == 0) detail.Add(LinkUi.Text("No field: a stream of it only begins and ends.", 0f, LinkUi.Dim));
            detail.Add(WhoRow("written by", c.Writers, "Nothing the window knows: a script asks for a writer in Play Mode.", c.Name));
            detail.Add(WhoRow("read by", c.Readers, Application.isPlaying && c.Live.ListenerCount > 0 ? $"{c.Live.ListenerCount} listener(s), scripts" : "Nothing the window knows.", c.Name));
            if (c.IsShared)
            {
                VisualElement share = LinkUi.Row();
                share.Add(LinkUi.Text(c.SharedAs == c.Name ? "shared with the hub" : $"shared as '{c.SharedAs}'", 0f, LinkUi.Dim));
                EnumField access = new(c.Access) { name = "access-" + c.Name };
                access.style.width = 90;
                access.RegisterValueChangedCallback(e => Do(() => LinkSceneActions.SetAccess(c.Shares, c.ShareRow, (LinkShareAccess)e.newValue)));
                share.Add(access);
                share.Add(LinkUi.Button("Stop sharing", () => Do(() => LinkSceneActions.RemoveShare(c.Shares, c.ShareRow)), "unshare-" + c.Name));
                detail.Add(share);
            }
            if (Application.isPlaying)
            {
                LinkStreamBars bars = new(c.Live, c.Schema);
                _bars.Add(bars);
                detail.Add(bars);
            }
            into.Add(detail);
        }

        private static VisualElement WhoRow(string what, List<LinkSceneModel.Who> who, string none, string channel)
        {
            VisualElement row = LinkUi.Row($"{what.Replace(' ', '-')}-{channel}");
            row.Add(LinkUi.Text(what, 64f, LinkUi.Dim));
            if (who.Count == 0) row.Add(LinkUi.Text(none, 0f, LinkUi.Dim));
            foreach (LinkSceneModel.Who w in who) row.Add(LinkUi.Selects(w.Text, w.What));
            return row;
        }

        private VisualElement FieldRow(LinkSceneModel.Channel c, LinkGraphField f)
        {
            VisualElement row = LinkUi.Row($"field-{c.Name}-{f.Name}");
            row.Add(LinkUi.Text(f.Name, 90f));
            row.Add(LinkUi.Text($"{LinkGraphTypes.Name(f.Type)}, {LinkGraphTypes.ModeName(f.Mode)}", 110f, LinkUi.Dim));
            if (f.Type != LinkGraphType.Id && f.Type != LinkGraphType.Quaternion)
            {
                LinkRange r = f.Range ?? LinkCompiledGraph.NoneDeclared;
                FloatField least = new() { value = r.Least, isDelayed = true, name = "least" }, most = new() { value = r.Most, isDelayed = true, name = "most" };
                foreach (FloatField n in new[] { least, most })
                {
                    n.style.width = 48;
                    n.RegisterValueChangedCallback(_ => Do(() => LinkSceneActions.SetRange(c.Hub, c.Name, f.Name, least.value, most.value)));
                    row.Add(n);
                }
                if (f.Range == null)
                {
                    row.Add(LinkUi.Text("not declared", 0f, LinkUi.Dim, "no-range"));
                    row.Add(LinkUi.Button("Declare", () => Do(() => LinkSceneActions.SetRange(c.Hub, c.Name, f.Name, least.value, most.value)), "declare", "Declare this range: a row of Link Field Ranges beside the channel hub"));
                }
            }
            if (f.Mode == LinkGraphMode.Fixed && LinkTestStream.WhyNot(c) == null && f.Type != LinkGraphType.Quaternion)
            {
                string key = $"{KeyOf(c)}.{f.Name}";
                FloatField test = new("test value") { value = _fixed.TryGetValue(key, out float v) ? v : LinkTestStream.DefaultOf(f), tooltip = "What the field has in a test stream" };
                test.labelElement.style.minWidth = 0;
                test.style.width = 130;
                test.RegisterValueChangedCallback(e => _fixed[key] = e.newValue);
                row.Add(test);
            }
            return row;
        }

        private Dictionary<string, float> FixedOf(LinkSceneModel.Channel c)
        {
            Dictionary<string, float> d = new();
            foreach (LinkGraphField f in c.Schema.Fields)
                if (_fixed.TryGetValue($"{KeyOf(c)}.{f.Name}", out float v))
                    d[f.Name] = v;
            return d;
        }

        private void Share(LinkSceneModel.Channel c)
        {
            string adds = LinkSceneActions.WhatSharingAdds(Model, c);
            if (adds != null && !Ask("Share a channel", $"To share '{c.Name}' with the hub, the scene needs {adds}. Add {(adds.Contains(" and ") ? "them" : "it")}?", "Add")) return;
            Do(() => LinkSceneActions.Share(Model, c));
        }

        private void MapMenu(LinkSceneModel.Channel from)
        {
            GenericMenu menu = new();
            foreach (LinkSceneModel.Channel to in Model.Channels)
            {
                if (to == from || to.Hub != from.Hub) continue;
                if (to.WhyNotWritable() is { } why) menu.AddDisabledItem(new GUIContent($"{to.Name} ({(to.HubWrites && to.WriterOperation == null ? "the hub writes it" : "written already")})", why));
                else menu.AddItem(new GUIContent(to.Name), false, () => Do(() => LinkSceneActions.MapTo(from, to)));
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("No other channel in this hub: add or duplicate one"));
            menu.ShowAsContext();
        }

        // ------------------------------------------------------------------ a new channel

        private VisualElement BuildAddChannel()
        {
            _addChannel = new Foldout { text = "Add channel…", value = false, name = "link-add-channel" };
            VisualElement row = LinkUi.Row();
            _newName = new TextField("Name") { value = "channel", name = "new-name" };
            _newSchema = new DropdownField("Schema") { name = "new-schema", tooltip = "The fields it starts from; empty has none" };
            foreach (VisualElement e in new VisualElement[] { _newName, _newSchema })
            {
                e.style.width = 200;
                e.Q<Label>().style.minWidth = 52;
                row.Add(e);
            }
            _newSchema.choices = ChannelSchemas.Names().ToList();
            _newSchema.value = ChannelSchemas.EmptyName;
            // Schemas registered later (a scene's own) are listed when the list is opened.
            _newSchema.RegisterCallback<PointerDownEvent>(_ => _newSchema.choices = ChannelSchemas.Names().ToList(), TrickleDown.TrickleDown);
            _addChannel.Add(row);
            _addChannel.Add(_newFields = new LinkFieldEditor());
            _addChannel.Add(_newText = LinkUi.Text("", 0f, LinkUi.Dim, "new-text"));
            _addChannel.Add(_newAdd = LinkUi.Button("Add channel", AddChannel, "new-add").Left());
            _newName.RegisterValueChangedCallback(_ => SayNewChannel());
            _newSchema.RegisterValueChangedCallback(_ => SayNewChannel());
            _newFields.Changed += SayNewChannel;
            SayNewChannel();
            return _addChannel;
        }

        private ControlChannelHub TargetHub => Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInParent<ControlChannelHub>() is { } h && h != null
            ? h : Model?.Hubs.FirstOrDefault();

        private void SayNewChannel()
        {
            string why = LinkSceneActions.WhyNotAChannel(TargetHub, _newName.value?.Trim(), _newSchema.value, _newFields.Text);
            Put(_newText, why ?? $"Added fields: {(_newFields.Text.Length > 0 ? _newFields.Text : "none")}");
            _newText.style.color = why != null ? LinkUi.Warning : LinkUi.Dim;
            _newAdd.SetEnabled(why == null);
        }

        private void AddChannel()
        {
            string name = _newName.value.Trim();
            Do(() => LinkSceneActions.AddChannel(TargetHub, name, _newSchema.value, _newFields.Text, _newFields.RangesFor(name)));
            if (_notice.Length > 0) return;
            _newName.SetValueWithoutNotify(LinkSceneActions.FreeChannelName(TargetHub, "channel"));
            _newFields.Reset();
        }

        // ------------------------------------------------------------------ maps

        private void DrawMaps()
        {
            StringBuilder key = new();
            foreach (LinkGraphMap m in Model.Maps)
            {
                key.Append(m.GetHashCode()).Append(m.name).Append(m.Input).Append(m.Output).Append(m.IsBound).Append(m.GraphAsset != null ? m.GraphAsset.GetHashCode() : 0);
                foreach (LinkGraphError e in m.GraphErrors) key.Append(e.Severity).Append(e.Line);
            }
            _maps.style.display = Model.Maps.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _maps.Show($"Maps in the scene ({Model.Maps.Count})", key.ToString(), into =>
            {
                foreach (LinkGraphMap m in Model.Maps)
                {
                    VisualElement row = LinkUi.Row("map-row-" + m.name);
                    row.Add(LinkUi.Selects($"{m.Input} → {m.Output}", m, 180f));
                    int errors = m.GraphErrors.Count(e => !e.IsWarning), warnings = m.GraphErrors.Count - errors;
                    row.Add(LinkUi.Text(m.GraphAsset != null ? m.GraphAsset.name : m.GraphFile != null ? m.GraphFile.name : m.Compiled != null ? "a graph set by a script" : "no graph", 170f));
                    row.Add(LinkUi.Text($"{errors} error{(errors == 1 ? "" : "s")}{(warnings > 0 ? $", {warnings} warning{(warnings == 1 ? "" : "s")}" : "")}", 0f, errors > 0 ? LinkUi.Error : warnings > 0 ? LinkUi.Warning : LinkUi.Dim, "state"));
                    if (m.GraphAsset != null)
                    {
                        row.Add(LinkUi.Button("Open graph", () => AssetDatabase.OpenAsset(m.GraphAsset)));
                        if (AssetDatabase.GetAssetPath(m.GraphAsset) is { } path && path.EndsWith("." + LinkMappingGraph.Extension))
                            row.Add(LinkUi.Button("Export for the hub", () => Do(() => ExportGraph(path, RouteFor(m, path))), "export-map-" + m.name, ExportTip));
                    }
                    else if (m.IsBound) row.Add(LinkUi.Button("New graph", () => Do(() => LinkSceneActions.NewGraph(m, null, true))));
                    into.Add(row);
                }
            });
        }

        // ------------------------------------------------------------------ the hub's peers and routes

        private void DrawPeers()
        {
            bool on = _hub.IsConnected;
            _peers.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            StringBuilder key = new(_hub.View.Version);
            foreach (LinkPeerInfo p in _hub.View.Peers)
            {
                key.Append('\n').Append(p.Id).Append(p.Name).Append(p.Kind).Append(p.Version).Append(p.Name == Model.ClientName);
                foreach (LinkChannelInfo c in p.Channels) key.Append(c.Name).Append(c.Access).Append(c.Wanted).Append(c.Rate).Append(c.On);
            }
            _peers.Show($"Hub: peers and channels ({_hub.View.Peers.Count})", key.ToString(), into =>
            {
                foreach (LinkPeerInfo p in _hub.View.Peers.OrderBy(p => p.Name == Model.ClientName ? 0 : p.IsSelf ? 2 : 1))
                {
                    VisualElement row = LinkUi.Row("peer-" + p.Name);
                    bool scene = Model.IsThisScene(p.Name);
                    row.Add(LinkUi.Text(p.Name + (p.IsSelf ? " (this window)" : scene ? " (this scene)" : ""), 270f, p.IsSelf ? LinkUi.Dim : null, "name", scene));
                    row.Add(LinkUi.Text(p.Kind, 74f, LinkUi.Dim));
                    bool older = LinkHubWatch.IsOlder(p.Version, _hub.View.Version);
                    row.Add(LinkUi.Text(older ? p.Version + " △" : p.Version, 44f, older ? LinkUi.Warning : LinkUi.Dim, "version"));
                    if (older) row.Add(LinkUi.Text("older than the hub: it may leave out what later versions tell, ranges for one", 0f, LinkUi.Warning));
                    row.Add(LinkUi.Text(string.Join(" · ", p.Channels.Select(c =>
                        $"{c.Name} {c.Access.ToUpperInvariant()}{(c.Readable ? c.Wanted ? $" wanted {c.Rate}/s" : " not wanted" : "")}{(c.On ? "" : " off")}")), 0f, null, "channels"));
                    into.Add(row);
                }
                if (Model.Connection != null && _hub.View.FindPeer(Model.ClientName) == null)
                    into.Add(LinkUi.Text(Application.isPlaying
                        ? $"This scene, '{Model.ClientName}', is not connected to this hub."
                        : $"This scene, '{Model.ClientName}', connects in Play Mode, and will share: {Shared()}.", 0f, LinkUi.Dim, "peer-absent"));
            });
        }

        private string Shared()
        {
            string s = string.Join(", ", Model.Channels.Where(c => c.IsShared).Select(c => $"{c.SharedAs} {c.AccessText}"));
            return s.Length > 0 ? s : "nothing";
        }

        private void DrawRoutes()
        {
            bool on = _hub.IsConnected;
            _routes.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on)
            {
                _graphs.Forget();
                return;
            }
            List<LinkRouteInfo> routes = _hub.View.Routes.OrderBy(r => Model.IsThisScene(r.FromOwner) || Model.IsThisScene(r.ToOwner) ? 0 : 1).ToList();
            StringBuilder key = new(Model.ClientName);
            Dictionary<string, (string path, LinkRouteGraphState state)> graphs = new();
            foreach (LinkRouteInfo r in routes)
            {
                string path = LinkRouteGraphs.AssetOf(Model, r.Name, GraphAssetsFolder);
                graphs[r.Name] = (path, _graphs.StateOf(r, path));
                key.Append('\n').Append(r.Name).Append(r.On).Append(r.Bound).Append(r.From).Append(r.To).Append(r.Errors).Append(r.Warnings).Append(r.Streams)
                    .Append(r.Revision).Append(_hub.View.AcceptsGraphs).Append(path).Append(graphs[r.Name].state).Append(LinkSceneActions.WhyNotInScene(Model, r));
            }
            _routes.Show($"Routes ({routes.Count})", key.ToString(), into =>
            {
                if (routes.Count == 0) into.Add(LinkUi.Text("The hub's session has no route. Add one in the hub's window, Routes tab: what a scene shares is mapped there.", 0f, LinkUi.Dim, "routes-empty"));
                foreach (LinkRouteInfo r in routes)
                {
                    (string state, Color colour) = StateOf(r, _hub.View);
                    into.Add(RouteRow(r.Name, r.From, r.To, state, colour, Model.IsThisScene(r.FromOwner) || Model.IsThisScene(r.ToOwner), r.Bound ? $"{r.Streams} streams" : ""));
                    into.Add(GraphRow(r, graphs[r.Name].path, graphs[r.Name].state).Indented());
                    if (!r.IsWaiting) foreach (string line in LinkProblems.Lines(r.Errors)) into.Add(LinkUi.Text(line, 0f, LinkUi.Error).Indented());
                    foreach (string line in LinkProblems.Lines(r.Warnings)) into.Add(LinkUi.Text(line, 0f, LinkUi.Warning).Indented());
                }
            });
        }

        // ------------------------------------------------------------------ a route's graph (D15 to D17)

        private const string ExportTip = "Write the graph as the file of its route, in Link/Graphs: the hub's window then offers Import beside the route";

        private static string GraphAssetsFolder => TestFolders.assets ?? LinkSceneActions.FolderOf(UnityEngine.SceneManagement.SceneManager.GetActiveScene());

        private VisualElement GraphRow(LinkRouteInfo r, string path, LinkRouteGraphState state)
        {
            VisualElement row = LinkUi.Row("graph-of-" + r.Name);
            Button get = LinkUi.Button("Get graph", () => Do(() => GetGraph(r, _ => { })), "get-" + r.Name, path != null ? $"Take the hub's graph into {path}" : $"Take the hub's graph into {GraphAssetsFolder}");
            row.Add(get);
            Button run = LinkUi.Button("Run in the scene", () => Do(() => RunInScene(r)), "run-" + r.Name, "Take the graph and work it in the scene too, by a Link Graph Map");
            row.Add(run);
            if (r.Revision == 0)
            {
                get.SetEnabled(false);
                run.SetEnabled(false);
                get.tooltip = run.tooltip = "This hub is older than protocol 0.4 and does not give a route's graph";
            }
            else if (LinkSceneActions.WhyNotInScene(Model, r) is { } why)
            {
                run.SetEnabled(false);
                run.tooltip = why;
            }
            if (path == null) return row;
            row.Add(LinkUi.Button("Open graph", () => AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(path)), "graph-" + r.Name, path));
            if (state is LinkRouteGraphState.ChangedHere or LinkRouteGraphState.BothChanged or LinkRouteGraphState.Exported)
            {
                Button send = LinkUi.Button("Send to the hub", () => Do(() => SendGraph(r, path, state)), "send-" + r.Name, "Replace the route's graph in the hub with this one, at once");
                if (!_hub.View.AcceptsGraphs)
                {
                    send.SetEnabled(false);
                    send.tooltip = "This hub does not accept graphs from tools. In its window, in the tab Hub, switch on 'Accept graphs from tools'; or export the graph and import it there";
                }
                row.Add(send);
            }
            if (state is LinkRouteGraphState.ChangedHere or LinkRouteGraphState.BothChanged)
                row.Add(LinkUi.Button("Export for the hub", () => Do(() => ExportGraph(path, r.Name)), "export-" + r.Name, ExportTip));
            row.Add(LinkUi.Text(LinkRouteGraphs.Words(state), 0f, state is LinkRouteGraphState.Same or LinkRouteGraphState.Asking ? LinkUi.Dim : LinkUi.Warning, "graph-state"));
            return row;
        }

        /// <summary>Asks the hub for a route's graph, puts it in the route's asset and opens it.</summary>
        private void GetGraph(LinkRouteInfo r, Action<LinkGraphAsset> then, bool open = true)
        {
            string path = LinkRouteGraphs.AssetOf(Model, r.Name, GraphAssetsFolder);
            if (_graphs.StateOf(r, path) is LinkRouteGraphState.ChangedHere or LinkRouteGraphState.BothChanged or LinkRouteGraphState.Exported
                && !Ask("Get graph", $"'{path}' was changed here since it was taken from the hub. Replace it with the hub's graph? Undo brings it back only if its graph window is open.", "Replace")) return;
            _graphs.Ask(r, (file, problem) =>
            {
                if (_hub == null) return;
                Do(() =>
                {
                    if (file == null) throw new InvalidOperationException(problem);
                    path = LinkRouteGraphs.Take(r, file, path, GraphAssetsFolder, _hub.Client.HubName);
                    LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);
                    if (open && TestFolders.assets == null) AssetDatabase.OpenAsset(asset);
                    then(asset);
                });
            });
        }

        /// <summary>Sends the route's asset to the hub, which works it from then on; asks first when the hub's graph changed too.</summary>
        private void SendGraph(LinkRouteInfo r, string path, LinkRouteGraphState state)
        {
            if (state == LinkRouteGraphState.BothChanged && !Ask("Send to the hub", $"The graph of '{r.Name}' was changed in the hub too since it was taken. Replace it with '{path}'? Undo in the hub's window brings it back only if the route is open there.", "Replace")) return;
            _graphs.Send(path, r, problem =>
            {
                if (_hub == null) return;
                Do(() =>
                {
                    if (problem != null) throw new InvalidOperationException(problem);
                    _notice = $"Sent: the hub works this graph in '{r.Name}' now.";
                });
            });
        }

        /// <summary>Works a route in the scene with its asset, taken from the hub first when there is none or the hub's differs.</summary>
        private void RunInScene(LinkRouteInfo r)
        {
            void Run(LinkGraphAsset asset)
            {
                Model = LinkSceneModel.Read();
                if (LinkSceneActions.MapOf(Model, r, asset) == null && LinkSceneActions.LocalDestination(Model, r, out string copy) == null
                    && !Ask("Run in the scene", $"{Model.FindShared(r.ToChannel).WhyNotWritable()}\n\nAdd a channel '{copy}' like it, for the map to write?", "Add")) return;
                // Shown and not selected: a selection is a step of Undo of its own.
                EditorGUIUtility.PingObject(LinkSceneActions.RunInScene(Model, r, asset));
            }
            string path = LinkRouteGraphs.AssetOf(Model, r.Name, GraphAssetsFolder);
            if (path == null || _graphs.StateOf(r, path) is LinkRouteGraphState.HubDiffers) GetGraph(r, Run, false);
            else Run(AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path));
        }

        /// <summary>The route a map's graph is exported for: the one it remembers, else the hub's route between the same channels, else one of the asset's name.</summary>
        private string RouteFor(LinkGraphMap map, string path)
        {
            if (LinkRouteMemory.Of(path)?.Route is { Length: > 0 } known) return known;
            LinkRouteInfo same = !_hub.IsConnected ? null : _hub.View.Routes.FirstOrDefault(r => LinkSceneActions.WhyNotInScene(Model, r) == null
                && Model.FindShared(r.FromChannel).Name == map.Input && Model.FindShared(r.ToChannel).Name == map.Output);
            return same?.Name ?? Path.GetFileNameWithoutExtension(path);
        }

        private void ExportGraph(string path, string route)
        {
            string file = LinkRouteGraphs.FileOf(route, TestFolders.files);
            if (LinkRouteGraphs.ReplacesAnother(path, file) && !Ask("Export for the hub", $"'{file}' holds another graph. Replace it?", "Replace")) return;
            LinkRouteInfo known = _hub.IsConnected ? _hub.View.Routes.FirstOrDefault(r => r.Name == route) : null;
            LinkRouteGraphs.Export(path, route, known, file);
            _notice = $"Written: {Path.GetFileName(file)}, in {Path.GetDirectoryName(file)}. In the hub's window, Routes: "
                + (known != null || !_hub.IsConnected ? $"press Import beside '{route}'." : $"make a route named '{route}', then press Import beside it.");
        }

        /// <summary>The state of a route in a word or two: a client that is not there is waited for, and is no error.</summary>
        public static (string text, Color colour) StateOf(LinkRouteInfo r, LinkHubView view) =>
            !r.On ? ("off", LinkUi.Dim)
            : r.Bound ? r.Errors.Length > 0 ? ("bound, with errors", LinkUi.Error) : r.Warnings.Length > 0 ? ("bound, with warnings", LinkUi.Warning) : ("bound", LinkUi.Good)
            : r.IsWaiting ? ("waiting for " + string.Join(" and ", new[] { r.FromOwner, r.ToOwner }.Distinct().Where(o => o != "hub" && view.FindPeer(o) == null).Select(o => $"'{o}'").DefaultIfEmpty("its client")), LinkUi.Dim)
            : ("in error", LinkUi.Error);

        private static VisualElement RouteRow(string name, string from, string to, string state, Color colour, bool ofScene, string after)
        {
            VisualElement row = LinkUi.Row("route-" + name);
            row.Add(LinkUi.Text(ofScene ? "●" : "○", 20f, colour));
            row.Add(LinkUi.Text(name, 140f, null, "name", ofScene));
            row.Add(LinkUi.Text($"{from} → {to}", 330f));
            row.Add(LinkUi.Text(state, 0f, colour, "state"));
            if (after.Length > 0) row.Add(LinkUi.Text(after, 0f, LinkUi.Dim, "streams"));
            return row;
        }

        // ------------------------------------------------------------------ a session with no hub

        /// <summary>Tells a session's routes against the scene; an empty path puts the section away.</summary>
        public void ShowSession(string path)
        {
            session = path ?? "";
            DrawNow();
        }

        private void DrawSession()
        {
            _sessionSection.style.display = session.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (session.Length == 0) return;
            string stamp = File.Exists(session) ? File.GetLastWriteTimeUtc(session).Ticks.ToString() : "gone";
            if (_sessionKey != session + stamp)
            {
                _sessionKey = session + stamp;
                _sessionProblem = null;
                if (!LinkSessionFile.TryRead(session, out _session, out _sessionProblem)) _session = null;
            }
            List<(LinkSessionFile.Route route, List<LinkProblem> problems)> told = _session == null
                ? new() : _session.Routes.OrderBy(r => LinkSessionFile.IsOfScene(Model, r) ? 0 : 1).Select(r => (r, LinkSessionFile.Check(Model, r))).ToList();
            string key = _sessionKey + _sessionProblem + Model.ClientName + string.Join("\n", told.Select(t => t.route.Name + string.Join("|", t.problems)));
            _sessionSection.Show($"Session file: {Path.GetFileName(session).Replace(LinkSessionFile.Extension, "")}", key, into =>
            {
                VisualElement row = LinkUi.Row();
                row.Add(LinkUi.Text("Its routes told against this scene, with no hub.", 0f, LinkUi.Dim));
                row.Add(LinkUi.Button("Check with the hub's engine", () => Do(CheckSession), "session-check", "link-graph check"));
                row.Add(LinkUi.Button("Close", () => ShowSession(""), "session-close"));
                into.Add(row);
                if (_sessionProblem != null) into.Add(LinkUi.Text(_sessionProblem, 0f, LinkUi.Error, "session-problem"));
                int n = 0;
                foreach ((LinkSessionFile.Route r, List<LinkProblem> problems) in told)
                {
                    int errors = problems.Count(p => !p.IsWarning);
                    (string state, Color colour) = !r.On ? ("off", LinkUi.Dim) : errors > 0 ? ($"{errors} to put right", LinkUi.Error) : problems.Count > 0 ? ("with warnings", LinkUi.Warning) : ("will bind", LinkUi.Good);
                    into.Add(RouteRow(r.Name, r.From.ToString(), r.To.ToString(), state, colour, LinkSessionFile.IsOfScene(Model, r), ""));
                    AddProblems(into, problems, $"session-{n++}-");
                }
            });
        }

        private void CheckSession()
        {
            int code = LinkHubProcess.Run(LinkHubProcess.GraphTool, new[] { "check", session }, out string output);
            _toolOutput = $"link-graph check: {(code == 0 ? "no error" : $"exit {code}")}\n{output.Trim()}";
            _output.value = true;
        }

        // ------------------------------------------------------------------ menus

        private void StartMenu()
        {
            GenericMenu menu = new();
            if (LinkHubProcess.Running != null) menu.AddDisabledItem(new GUIContent($"{LinkHubProcess.What} is running: stop it first"));
            foreach ((string program, string words) in new[] { (LinkHubProcess.WithWindow, "With its window"), (LinkHubProcess.Headless, "Headless") })
            {
                void Item(string text, string name)
                {
                    if (LinkHubProcess.Running != null) menu.AddDisabledItem(new GUIContent($"{words}/{text}"));
                    else menu.AddItem(new GUIContent($"{words}/{text}"), false, () => StartHub(program, name));
                }
                Item("Its last session", null);
                Item("No session", "");
                menu.AddSeparator(words + "/");
                foreach (string s in LinkHubProcess.Sessions()) Item(s, s);
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("This machine only"), localOnly, () => localOnly = !localOnly);
            menu.ShowAsContext();
        }

        private void StartHub(string program, string name)
        {
            _notice = "";
            _toolOutput = "";
            if (!LinkHubProcess.Start(program, LinkHubProcess.Arguments(name, localOnly), out string problem)) _notice = problem;
            else if (LinkHubProcess.WhatToBuild(program, out _) is { } old) _notice = old;
            _output.value = true;
            DrawNow();
        }

        private void SessionMenu()
        {
            GenericMenu menu = new();
            foreach (string s in LinkHubProcess.Sessions())
            {
                string path = LinkHubProcess.SessionPath(s);
                menu.AddItem(new GUIContent(s), session == path, () => ShowSession(path));
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Another file…"), false, () =>
            {
                string path = EditorUtility.OpenFilePanel("Hub Session", LinkHubProcess.SessionsFolder, "json");
                if (!string.IsNullOrEmpty(path)) ShowSession(path);
            });
            if (session.Length > 0) menu.AddItem(new GUIContent("None"), false, () => ShowSession(""));
            menu.ShowAsContext();
        }

        private static void FolderMenu()
        {
            GenericMenu menu = new();
            menu.AddItem(new GUIContent("Sessions"), false, () => EditorUtility.OpenWithDefaultApp(LinkHubProcess.SessionsFolder));
            menu.AddItem(new GUIContent("Graphs"), false, () => EditorUtility.OpenWithDefaultApp(LinkHubProcess.GraphsFolder));
            menu.ShowAsContext();
        }
    }
}
