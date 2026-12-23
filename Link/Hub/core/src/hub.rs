//! The hub (Docs/Link/Design.md §3): the WebSocket server, peer sessions, feeds and their
//! router, MIDI ports, the state store of each state feed, commands, the MIDI clock follower,
//! the test pattern and the summary for the user interface.
//!
//! Threads. One accepts connections. Each peer has a reading thread (its session) and a
//! writing thread fed by a bounded queue of frames already encoded, WebSocket header included;
//! a full queue drops the frame and counts it (Design §3.5). Each input port calls back on its
//! driver's thread, which stamps the message, encodes it once and queues it for every
//! subscriber. Each output port has a thread that writes to it. One thread watches the ports.
//! One lock, the registry's, guards the feeds and peers; nothing holds it across input or
//! output, and the user interface only reads summaries made under it.

use crate::channels::{ChannelHub, ChannelsSummary};
use crate::clock_follower::MidiClockFollower;
use crate::discovery::Discovery;
use crate::ports::{OpenInput, OpenOutput, PortBackend};
use crate::state::{Part, StateStore};
use crate::stats::{SampleRing, Summary};
use crate::ws;
use crossbeam_channel::{bounded, Receiver, Sender, TrySendError};
use link_protocol::pattern;
use link_protocol::ump::{self, ByteParser};
use link_protocol::*;
use serde::Serialize;
use std::collections::{BTreeMap, HashMap, VecDeque};
use std::io::{self, Write};
use link_protocol::channel::{record_kind, StreamsWriter};
use std::net::{Ipv4Addr, Shutdown, SocketAddr, TcpListener, TcpStream};
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, AtomicU32, AtomicU64, Ordering};
use std::sync::{Arc, Mutex};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

/// The name of the hub's test pattern, an input that exists in the hub only (plan M8).
pub const TEST_PATTERN_PORT: &str = "Link Test Pattern";

/// The name of the hub's load, an input that exists in the hub only and sends messages at a
/// set rate, one a frame, to measure the limits (plan M14).
pub const LOAD_PORT: &str = "Link Load";

#[derive(Clone, Debug)]
pub struct HubConfig {
    pub name: String,
    pub hub_id: u64,
    /// 0 for any free port.
    pub port: u16,
    /// Listen on this machine only (Design §3.6).
    pub local_only: bool,
    pub discovery: bool,
    /// Input ports to open: names, or `*` for every one.
    pub open_inputs: Vec<String>,
    /// Output ports to open: names, or `*` for every one.
    pub open_outputs: Vec<String>,
    /// The input port whose MIDI clock the hub follows.
    pub clock_port: Option<String>,
    pub signature: (u8, u8),
    /// Pass timing clock and active sensing on in `midi/in` feeds; by default they are taken
    /// out (the clock goes to the follower).
    pub pass_clock: bool,
    /// Frames a peer's queue holds before frames for it are dropped.
    pub queue_capacity: usize,
    /// How often the ports are listed again.
    pub port_scan: Duration,
    /// Start the test pattern.
    pub test_pattern: bool,
    /// Take graphs that tools send to routes (Channels.md §4.1, `set-graph`).
    pub accept_graphs: bool,
    /// Messages a second of the load port; 0 for none.
    pub load: u32,
    /// The UDP port of the Live bridge (LiveSession.md §7), on this machine's own address; 0
    /// for any free one, none for no bridge.
    pub live_port: Option<u16>,
    /// The folder of the present hub session (`hub-session.json`), kept at each change and
    /// read at start (Channels.md §7); none in tests.
    pub session_dir: Option<PathBuf>,
    /// A hub session file to load at start, in place of the present one.
    pub hub_session: Option<PathBuf>,
}

impl Default for HubConfig {
    fn default() -> Self {
        HubConfig {
            name: "Link Hub".into(),
            hub_id: 0,
            port: DEFAULT_PORT,
            local_only: false,
            discovery: true,
            open_inputs: vec!["*".into()],
            open_outputs: vec!["*".into()],
            clock_port: None,
            signature: (4, 4),
            pass_clock: false,
            queue_capacity: 1024,
            port_scan: Duration::from_secs(1),
            test_pattern: false,
            accept_graphs: false,
            load: 0,
            live_port: None,
            session_dir: None,
            hub_session: None,
        }
    }
}

// ---------------------------------------------------------------------------- the registry

/// A frame queued for a peer: its bytes, WebSocket header included, and the hub time stamp of
/// the event it carries (0 when there is none), from which the writer measures the hub delay.
#[derive(Clone)]
pub(crate) struct Out {
    pub(crate) bytes: Arc<[u8]>,
    pub(crate) stamp: i64,
}

struct Sub {
    peer: u32,
    tx: Sender<Out>,
    dropped: Arc<AtomicU64>,
    /// For a state feed: the part this peer was sent, and its own sequence count.
    part: Part,
    seq: u32,
}

struct Feed {
    id: u16,
    name: String,
    kind: FeedKind,
    publisher: u32,
    on: bool,
    commands_on: bool,
    takes_commands: bool,
    writable: bool,
    subs: Vec<Sub>,
    seq: u32,
    /// The last time frame, as a payload (Protocol §10).
    last_time: Option<Vec<u8>>,
    state: Option<StateStore>,
    output: Option<Sender<[u32; 2]>>,
    port: Option<String>,
    frames: u64,
    messages: u64,
    dropped: u64,
    commands: u64,
}

impl Feed {
    fn flags_for(&self, peer: u32) -> u8 {
        let mut f = 0;
        if self.on {
            f |= feed_flags::ON;
        }
        if self.commands_on && self.takes_commands {
            f |= feed_flags::COMMANDS_ON;
        }
        if self.takes_commands {
            f |= feed_flags::TAKES_COMMANDS;
        }
        if self.writable {
            f |= feed_flags::WRITABLE;
        }
        if self.subs.iter().any(|s| s.peer == peer) {
            f |= feed_flags::SUBSCRIBED;
        }
        if self.publisher != 0 && self.publisher == peer {
            f |= feed_flags::YOURS;
        }
        f
    }

    fn entry_for(&self, peer: u32) -> FeedEntry {
        FeedEntry { id: self.id, kind: self.kind as u8, flags: self.flags_for(peer), publisher: self.publisher, name: self.name.clone() }
    }
}

struct PeerEntry {
    id: u32,
    stream: Option<TcpStream>,
    name: String,
    application: String,
    role: u8,
    /// Its kind from hello (Protocol §6), 0 when it did not say.
    kind: u8,
    /// The version its hello gave.
    version: (u16, u16),
    /// Its description (Protocol §6), in the order it gave.
    about: Vec<(String, String)>,
    address: SocketAddr,
    tx: Sender<Out>,
    dropped: Arc<AtomicU64>,
    sent: Arc<AtomicU64>,
    hub_delay: Arc<Mutex<SampleRing>>,
    subscriptions: Vec<Subscribe>,
    statistics: Option<ClientStatistics>,
    statistics_at: i64,
    frames_in: u64,
    connected_at: i64,
}

struct Pending {
    client: u32,
    client_number: u32,
    feed: u16,
    node: u32,
    is_set: bool,
    sent_at: i64,
}

/// One line of the monitor: what passed, without text, so that the path allocates nothing.
#[derive(Copy, Clone)]
struct MonitorEvent {
    time: i64,
    feed: u16,
    words: [u32; 2],
    outgoing: bool,
}

struct OpenIn {
    feed: u16,
    _conn: Box<dyn OpenInput>,
}

struct OpenOut {
    feed: u16,
}

struct Registry {
    feeds: BTreeMap<u16, Feed>,
    next_feed: u16,
    peers: BTreeMap<u32, PeerEntry>,
    inputs: BTreeMap<String, OpenIn>,
    outputs: BTreeMap<String, OpenOut>,
    /// Ports the user closed: not opened again by the watcher.
    closed_by_user: Vec<String>,
    port_errors: BTreeMap<String, String>,
    follower: Option<(String, u16, MidiClockFollower)>,
    pending: HashMap<u32, Pending>,
    next_command: u32,
    /// Sets that wait for the one in flight: (client, feed, node) → (client's number, value).
    waiting_sets: HashMap<(u32, u16, u32), (u32, Value)>,
    in_flight_sets: HashMap<(u32, u16, u32), u32>,
    monitor: VecDeque<MonitorEvent>,
    command_log: VecDeque<CommandLine>,
    test_pattern: Option<u16>,
    known_inputs: Vec<String>,
    known_outputs: Vec<String>,
    /// The feed `hub/state`.
    hub_state: u16,
    /// The test pattern's touch channel, while the pattern plays.
    test_touch: Option<u16>,
}

const MONITOR_SIZE: usize = 256;

pub(crate) struct Shared {
    start: Instant,
    pub config: Mutex<HubConfig>,
    hub_id: u64,
    name: String,
    reg: Mutex<Registry>,
    backend: Arc<dyn PortBackend>,
    pub(crate) running: AtomicBool,
    next_peer: AtomicU32,
    test_pattern_on: AtomicBool,
    /// What the Live bridge shows in the summary, when it runs.
    pub(crate) live: Mutex<Option<crate::live::LiveSummary>>,
    /// Channel feeds, routes and the hub session, under a lock of their own (rule 6): never
    /// taken with the registry's held.
    pub(crate) channels: Mutex<ChannelHub>,
    /// The writers of ports that note outputs opened themselves (Channels.md §8.2), by port:
    /// never taken with the channels' lock held.
    note_ports: Mutex<BTreeMap<String, Sender<[u32; 2]>>>,
    address: SocketAddr,
}

impl Shared {
    pub(crate) fn now(&self) -> i64 {
        self.start.elapsed().as_micros() as i64
    }
}

pub(crate) fn send_out(tx: &Sender<Out>, dropped: &AtomicU64, out: Out) -> bool {
    match tx.try_send(out) {
        Ok(()) => true,
        Err(TrySendError::Full(_)) => {
            dropped.fetch_add(1, Ordering::Relaxed);
            false
        }
        Err(TrySendError::Disconnected(_)) => false,
    }
}

pub(crate) fn frame_out(frame: &Frame) -> Out {
    Out { bytes: ws::server_frame(&frame.to_bytes()), stamp: 0 }
}

// ---------------------------------------------------------------------------- the hub

pub struct Hub {
    shared: Arc<Shared>,
    address: SocketAddr,
    threads: Vec<JoinHandle<()>>,
    discovery: Option<Discovery>,
    pub discovery_error: Option<String>,
    live_address: Option<SocketAddr>,
    /// Why the Live bridge did not start, when it was asked for.
    pub live_error: Option<String>,
}

/// A graph file the window offers to a route (Graphs.md §2).
#[derive(Clone, Debug, serde::Serialize)]
pub struct GraphOffer {
    pub route: String,
    /// The file's name in the folder of graphs.
    pub file: String,
    /// When it was written, in milliseconds since 1970.
    pub written: u64,
    /// Why it cannot be read, when it cannot.
    #[serde(skip_serializing_if = "Option::is_none")]
    pub problem: Option<String>,
}

impl Hub {
    /// Starts the hub: binds its port (or a free one when it is taken), opens the ports the
    /// configuration names, and advertises itself.
    pub fn start(config: HubConfig, backend: Arc<dyn PortBackend>) -> io::Result<Hub> {
        let ip = if config.local_only { Ipv4Addr::LOCALHOST } else { Ipv4Addr::UNSPECIFIED };
        let listener = TcpListener::bind((ip, config.port)).or_else(|_| TcpListener::bind((ip, 0)))?;
        let address = listener.local_addr()?;
        let shared = Arc::new(Shared {
            start: Instant::now(),
            hub_id: config.hub_id,
            name: config.name.clone(),
            config: Mutex::new(config.clone()),
            reg: Mutex::new(Registry {
                feeds: BTreeMap::new(),
                next_feed: 1,
                peers: BTreeMap::new(),
                inputs: BTreeMap::new(),
                outputs: BTreeMap::new(),
                closed_by_user: Vec::new(),
                port_errors: BTreeMap::new(),
                follower: None,
                pending: HashMap::new(),
                next_command: 1,
                waiting_sets: HashMap::new(),
                in_flight_sets: HashMap::new(),
                monitor: VecDeque::with_capacity(MONITOR_SIZE),
                command_log: VecDeque::new(),
                test_pattern: None,
                known_inputs: Vec::new(),
                known_outputs: Vec::new(),
                hub_state: 0,
                test_touch: None,
            }),
            backend,
            running: AtomicBool::new(true),
            next_peer: AtomicU32::new(1),
            test_pattern_on: AtomicBool::new(false),
            live: Mutex::new(None),
            channels: Mutex::new(ChannelHub::new()),
            note_ports: Mutex::new(BTreeMap::new()),
            address,
        });
        {
            let mut reg = shared.reg.lock().unwrap();
            reg.hub_state = add_feed(&mut reg, HUB_STATE, FeedKind::State, 0, false, true);
        }
        load_first_session(&shared, &config);
        let mut threads = Vec::new();
        {
            let s = shared.clone();
            threads.push(thread::Builder::new().name("link-hub-state".into()).spawn(move || hub_state_loop(s))?);
        }
        {
            let s = shared.clone();
            threads.push(thread::Builder::new().name("link-routes".into()).spawn(move || routes_loop(s))?);
        }
        {
            let s = shared.clone();
            threads.push(thread::Builder::new().name("link-accept".into()).spawn(move || accept_loop(s, listener))?);
        }
        scan_ports(&shared);
        {
            let s = shared.clone();
            threads.push(thread::Builder::new().name("link-ports".into()).spawn(move || port_watch(s))?);
        }
        if config.test_pattern {
            set_test_pattern(&shared, true);
        }
        if config.load > 0 {
            start_load(&shared, config.load);
        }
        let (live_address, live_error) = match config.live_port {
            None => (None, None),
            Some(port) => match crate::live::start(shared.clone(), port) {
                Ok((a, handles)) => {
                    threads.extend(handles);
                    (Some(a), None)
                }
                Err(e) => (None, Some(format!("the Live bridge could not listen on port {port}: {e}"))),
            },
        };
        let (discovery, discovery_error) = if config.discovery {
            match Discovery::register(&config.name, config.hub_id, address.port(), config.local_only) {
                Ok(d) => (Some(d), None),
                Err(e) => (None, Some(e)),
            }
        } else {
            (None, None)
        };
        Ok(Hub { shared, address, threads, discovery, discovery_error, live_address, live_error })
    }

    pub fn address(&self) -> SocketAddr {
        self.address
    }

    /// The address the Live bridge listens on, when it runs.
    pub fn live_address(&self) -> Option<SocketAddr> {
        self.live_address
    }

    /// The WebSocket URL of this machine's own address.
    pub fn url(&self) -> String {
        format!("ws://127.0.0.1:{}{}", self.address.port(), WEBSOCKET_PATH)
    }

    /// The hub clock now, in microseconds.
    pub fn now(&self) -> i64 {
        self.shared.now()
    }

    pub fn summary(&self) -> HubSummary {
        summary(&self.shared, self.address, self.discovery.is_some())
    }

    /// Switches a feed on or off (Design §4).
    pub fn switch_feed(&self, id: u16, on: bool) -> bool {
        switch(&self.shared, id, Some(on), None)
    }

    /// Switches the commands of a state feed on or off (Design §9.2).
    pub fn switch_commands(&self, id: u16, on: bool) -> bool {
        switch(&self.shared, id, None, Some(on))
    }

    pub fn open_input(&self, port: &str) -> Result<(), String> {
        self.shared.reg.lock().unwrap().closed_by_user.retain(|p| p != port);
        open_input(&self.shared, port)
    }

    pub fn close_input(&self, port: &str) {
        let mut reg = self.shared.reg.lock().unwrap();
        reg.closed_by_user.push(port.into());
        close_input_locked(&mut reg, port);
    }

    pub fn open_output(&self, port: &str) -> Result<(), String> {
        self.shared.reg.lock().unwrap().closed_by_user.retain(|p| p != port);
        open_output(&self.shared, port)
    }

    pub fn close_output(&self, port: &str) {
        let mut reg = self.shared.reg.lock().unwrap();
        reg.closed_by_user.push(port.into());
        close_output_locked(&mut reg, port);
    }

    /// Starts or stops the test pattern, an input of the hub's own.
    pub fn set_test_pattern(&self, on: bool) {
        set_test_pattern(&self.shared, on);
    }

    /// Takes graphs that tools send to routes, or refuses them (Channels.md §4.1).
    pub fn set_accept_graphs(&self, on: bool) {
        self.shared.config.lock().unwrap().accept_graphs = on;
    }

    /// Follows the MIDI clock of an input port, or none.
    pub fn set_clock_port(&self, port: Option<String>) {
        self.shared.config.lock().unwrap().clock_port = port;
        let mut reg = self.shared.reg.lock().unwrap();
        update_follower(&self.shared, &mut reg);
    }

    pub fn set_signature(&self, numerator: u8, denominator: u8) {
        self.shared.config.lock().unwrap().signature = (numerator, denominator);
        if let Some((_, _, f)) = self.shared.reg.lock().unwrap().follower.as_mut() {
            f.numerator = numerator;
            f.denominator = denominator;
        }
    }

    /// Lists the ports again now, rather than at the next scan.
    pub fn rescan(&self) {
        scan_ports(&self.shared);
    }

    /// Sets the most frames of sets a second the hub asks of a channel's owner (Protocol §16.2).
    pub fn set_channel_rate(&self, id: u16, rate: u8) {
        self.shared.channels.lock().unwrap().set_rate(id, rate);
    }

    /// Watches a channel feed: every field demanded, its streams in the summary.
    pub fn watch_channel(&self, id: Option<u16>) {
        self.shared.channels.lock().unwrap().watch(id);
    }

    /// A route's graph as the window draws it (plan §5.8): asked for when its revision is new.
    pub fn route_graph(&self, name: &str) -> Option<crate::channels::RouteGraph> {
        self.shared.channels.lock().unwrap().route_graph(name)
    }

    /// A route's graph as a file (Graphs.md §10), with the schemas it is checked against: what
    /// the window's Export… writes. None when there is no such route.
    pub fn graph_file(&self, name: &str) -> Option<link_channels::GraphFile> {
        let g = self.route_graph(name)?;
        Some(link_channels::GraphFile { format: link_channels::graph::FILE_FORMAT.into(), version: 1, name: g.name, from: g.from, to: g.to, graph: g.graph })
    }

    /// The templates a route can start from (Graphs.md §10): those compiled in (the six of
    /// notes), and every graph file in `folder` (`Templates` in [`crate::settings::HubSettings::graphs_dir`]);
    /// a file replaces a template of its name. By name. A file that cannot be read is left out.
    pub fn graph_templates(folder: Option<&std::path::Path>) -> Vec<link_channels::GraphFile> {
        let mut all = link_channels::templates::built_in();
        let files = folder.and_then(|d| std::fs::read_dir(d).ok()).into_iter().flatten().flatten();
        for entry in files {
            let path = entry.path();
            if !path.to_string_lossy().ends_with(".linkgraph.json") {
                continue;
            }
            let Some(mut f) = std::fs::read_to_string(&path).ok().and_then(|t| link_channels::GraphFile::parse(&t).ok()) else { continue };
            if f.name.trim().is_empty() {
                f.name = path.file_name().map(|n| n.to_string_lossy().trim_end_matches(".linkgraph.json").to_string()).unwrap_or_default();
            }
            all.retain(|t| t.name != f.name);
            all.push(f);
        }
        all.sort_by(|a, b| a.name.cmp(&b.name));
        all
    }

    /// The files offered to routes (Graphs.md §2): for each route, the graph file of its name in
    /// `folder` when it says another graph and was written after the route's was last changed.
    /// Files are read with no lock held.
    pub fn graph_offers(&self, folder: &std::path::Path) -> Vec<GraphOffer> {
        let routes = self.shared.channels.lock().unwrap().graph_times();
        let mut offers = Vec::new();
        for (route, revision, changed) in routes {
            let file = link_channels::templates::route_file_name(&route);
            let path = folder.join(&file);
            let Some(written) = std::fs::metadata(&path).ok().filter(|m| m.is_file()).and_then(|m| m.modified().ok()) else { continue };
            if changed.is_some_and(|c| written <= c) {
                continue;
            }
            let problem = match read_graph_file(&path) {
                Ok(f) if f.graph.revision() == revision => continue,
                Ok(_) => None,
                Err(e) => Some(e),
            };
            let written = written.duration_since(std::time::UNIX_EPOCH).map(|d| d.as_millis() as u64).unwrap_or(0);
            offers.push(GraphOffer { route, file, written, problem });
        }
        offers
    }

    /// The graph file of a route's name in `folder`, to put in the route.
    pub fn read_offer(folder: &std::path::Path, route: &str) -> Result<link_channels::GraphFile, String> {
        read_graph_file(&folder.join(link_channels::templates::route_file_name(route)))
    }

    /// Probes a route's graph: the values at its ports for one stream (the newest when none is
    /// named) in the summary, about ten times a second; or none.
    pub fn watch_graph(&self, route: Option<String>, stream: Option<u32>) {
        self.shared.channels.lock().unwrap().watch_graph(route, stream);
    }

    /// Makes a route, or changes the one of its name (Channels.md §6).
    pub fn set_route(&self, route: link_channels::RouteJson) -> Result<(), String> {
        let now = self.shared.now();
        self.shared.channels.lock().unwrap().set_route(route, now)
    }

    pub fn remove_route(&self, name: &str) -> bool {
        let now = self.shared.now();
        self.shared.channels.lock().unwrap().remove_route(name, now)
    }

    pub fn rename_route(&self, from: &str, to: &str) -> Result<(), String> {
        self.shared.channels.lock().unwrap().rename_route(from, to)
    }

    /// The present hub session, as a file would hold it.
    pub fn hub_session(&self) -> link_channels::SessionJson {
        self.shared.channels.lock().unwrap().session()
    }

    /// Replaces the hub session with an empty one.
    pub fn new_hub_session(&self) {
        load_session(&self.shared, link_channels::SessionJson::default(), None, None);
    }

    /// Loads a hub session from a file in place of the present one: it binds as far as it
    /// can, and each route that cannot shows its errors (Channels.md §7).
    pub fn open_hub_session(&self, path: &std::path::Path) -> Result<(), String> {
        let text = std::fs::read_to_string(path).map_err(|e| format!("{}: {e}", path.display()))?;
        let s = link_channels::SessionJson::parse(&text)?;
        load_session(&self.shared, s, Some(path.to_path_buf()), written(path));
        Ok(())
    }

    /// Saves the present hub session to a file, or to the one it came from.
    pub fn save_hub_session(&self, path: Option<&std::path::Path>) -> Result<PathBuf, String> {
        let (text, path) = {
            let mut ch = self.shared.channels.lock().unwrap();
            let path = match path {
                Some(p) => p.to_path_buf(),
                None => ch.session_file.clone().ok_or("the session has no file yet")?,
            };
            let mut s = ch.session();
            if s.name.is_empty() || s.name == "Untitled" {
                let stem = path.file_name().and_then(|n| n.to_str()).unwrap_or("Untitled");
                s.name = stem.trim_end_matches(".json").trim_end_matches(".hubsession").to_string();
                ch.set_session_name(&s.name);
            }
            ch.session_file = Some(path.clone());
            (s.to_text(), path)
        };
        std::fs::write(&path, text).map_err(|e| format!("{}: {e}", path.display()))?;
        Ok(path)
    }

    /// Makes a hub channel of the session, or changes the one of its name (Channels.md §8.1).
    pub fn set_hub_channel(&self, json: link_channels::HubChannelJson) -> Result<(), String> {
        self.shared.channels.lock().unwrap().set_hub_channel(json)?;
        sync_notes(&self.shared);
        Ok(())
    }

    pub fn remove_hub_channel(&self, channel: &str) -> bool {
        let removed = self.shared.channels.lock().unwrap().remove_hub_channel(channel);
        sync_notes(&self.shared);
        removed
    }

    /// Makes a note output, or changes the one of its name (Channels.md §8.2).
    pub fn set_note_output(&self, json: link_channels::NoteOutputJson) -> Result<(), String> {
        let now = self.shared.now();
        self.shared.channels.lock().unwrap().set_note_output(json, now)?;
        sync_notes(&self.shared);
        Ok(())
    }

    pub fn remove_note_output(&self, name: &str) -> bool {
        let now = self.shared.now();
        let removed = self.shared.channels.lock().unwrap().remove_note_output(name, now);
        sync_notes(&self.shared);
        removed
    }

    /// Ends every note of an output, or of every output.
    pub fn note_panic(&self, name: Option<&str>) {
        let now = self.shared.now();
        self.shared.channels.lock().unwrap().note_panic(name, now);
    }

    /// Plays a test note on an output.
    pub fn note_test(&self, name: &str) -> Result<(), String> {
        let now = self.shared.now();
        self.shared.channels.lock().unwrap().note_test(name, now)
    }

    /// A route from a contact channel into a hub channel of the `note` schema, with the
    /// template of notes of its schema (the default mapping of Channels.md §8.4 as a graph,
    /// `link_channels::templates`), made and returned.
    pub fn make_note_route(&self, name: &str, from_owner: &str, from_channel: &str, to_channel: &str) -> Result<link_channels::RouteJson, String> {
        use link_channels::route::EndJson;
        let route = {
            let ch = self.shared.channels.lock().unwrap();
            let from = ch.feeds.values().find(|f| f.owner_name == from_owner && f.channel == from_channel).map(|f| f.schema.clone()).ok_or_else(|| format!("'{from_owner}' shares no channel '{from_channel}'"))?;
            let to = ch.hub_feeds.get(to_channel).and_then(|id| ch.feeds.get(id)).map(|f| f.schema.clone()).ok_or_else(|| format!("no hub channel '{to_channel}'"))?;
            let template = link_channels::templates::note_template(&from).ok_or_else(|| format!("'{}' is no contact schema", from.name))?;
            let mut r = link_channels::RouteJson::new(name, EndJson { owner: from_owner.into(), channel: from_channel.into(), schema: from.to_json() }, EndJson { owner: "hub".into(), channel: to_channel.into(), schema: to.to_json() });
            r.graph = Some(template.graph);
            r
        };
        self.set_route(route.clone())?;
        Ok(route)
    }

    /// The output ports a note output can choose: those of the machine, and whether names that
    /// are not among them can be made.
    pub fn note_ports(&self) -> (Vec<String>, bool) {
        (self.shared.backend.outputs(), crate::ports::VIRTUAL_PORTS)
    }

    pub fn set_hub_session_name(&self, name: &str) {
        self.shared.channels.lock().unwrap().set_session_name(name);
    }

    /// Stops the hub: says goodbye to every peer and closes everything.
    pub fn stop(mut self) {
        self.stop_inner();
    }

    fn stop_inner(&mut self) {
        if !self.shared.running.swap(false, Ordering::SeqCst) {
            return;
        }
        if let Some(d) = self.discovery.take() {
            d.unregister();
        }
        // The notes of the note outputs end (rule 8).
        let now = self.shared.now();
        self.shared.channels.lock().unwrap().note_panic(None, now);
        {
            let mut reg = self.shared.reg.lock().unwrap();
            let bye = frame_out(&Frame::connection(Body::Goodbye(Reason { reason: goodbye_reason::HUB_STOPPING, text: "the hub is stopping".into() })));
            for p in reg.peers.values() {
                let _ = p.tx.try_send(bye.clone());
            }
            let streams: Vec<TcpStream> = reg.peers.values_mut().filter_map(|p| p.stream.take()).collect();
            drop(reg);
            // Time for the goodbyes to be written, then every session ends.
            thread::sleep(Duration::from_millis(50));
            for s in streams {
                let _ = s.shutdown(Shutdown::Both);
            }
            let mut reg = self.shared.reg.lock().unwrap();
            reg.inputs.clear();
            reg.outputs.clear();
            for f in reg.feeds.values_mut() {
                f.output = None;
                f.subs.clear();
            }
            reg.peers.clear();
        }
        // Wake the accepting thread.
        let _ = TcpStream::connect_timeout(&SocketAddr::from((Ipv4Addr::LOCALHOST, self.address.port())), Duration::from_millis(200));
        for t in self.threads.drain(..) {
            let _ = t.join();
        }
    }
}

impl Drop for Hub {
    fn drop(&mut self) {
        self.stop_inner();
    }
}

// ---------------------------------------------------------------------------- feeds

fn add_feed(reg: &mut Registry, name: &str, kind: FeedKind, publisher: u32, writable: bool, takes_commands: bool) -> u16 {
    add_feed_with(reg, name, kind, publisher, writable, takes_commands, true)
}

fn add_feed_with(reg: &mut Registry, name: &str, kind: FeedKind, publisher: u32, writable: bool, takes_commands: bool, on: bool) -> u16 {
    let id = reg.next_feed;
    reg.next_feed = reg.next_feed.wrapping_add(1).max(1);
    let feed = Feed {
        id,
        name: name.into(),
        kind,
        publisher,
        on,
        commands_on: true,
        takes_commands,
        writable,
        subs: Vec::new(),
        seq: 0,
        last_time: None,
        state: (kind == FeedKind::State).then(StateStore::new),
        output: None,
        port: None,
        frames: 0,
        messages: 0,
        dropped: 0,
        commands: 0,
    };
    reg.feeds.insert(id, feed);
    // Bind every subscription that matches.
    let peer_ids: Vec<u32> = reg.peers.keys().copied().collect();
    for p in peer_ids {
        bind_peer(reg, p, id);
    }
    announce(reg, id);
    id
}

/// Removes a feed: its subscribers and every peer are told (flag removed).
fn remove_feed(reg: &mut Registry, id: u16) {
    let Some(mut feed) = reg.feeds.remove(&id) else { return };
    feed.subs.clear();
    for p in reg.peers.values() {
        let mut e = feed.entry_for(p.id);
        e.flags |= feed_flags::REMOVED;
        let _ = send_out(&p.tx, &p.dropped, frame_out(&Frame::connection(Body::FeedList(FeedList { mode: 1, entries: vec![e] }))));
    }
    // Commands waiting on it are refused.
    let refused: Vec<u32> = reg.pending.iter().filter(|(_, p)| p.feed == id).map(|(n, _)| *n).collect();
    for n in refused {
        if let Some(p) = reg.pending.remove(&n) {
            answer_client(reg, p.client, p.feed, p.client_number, command_status::REFUSED, command_reason::NO_PUBLISHER, "the feed is gone");
        }
    }
    reg.waiting_sets.retain(|k, _| k.1 != id);
    reg.in_flight_sets.retain(|k, _| k.1 != id);
}

/// Tells every peer how a feed looks to it.
fn announce(reg: &Registry, id: u16) {
    let Some(feed) = reg.feeds.get(&id) else { return };
    for p in reg.peers.values() {
        let list = FeedList { mode: 1, entries: vec![feed.entry_for(p.id)] };
        let _ = send_out(&p.tx, &p.dropped, frame_out(&Frame::connection(Body::FeedList(list))));
    }
}

fn announce_to(reg: &Registry, id: u16, peer: u32) {
    let (Some(feed), Some(p)) = (reg.feeds.get(&id), reg.peers.get(&peer)) else { return };
    let list = FeedList { mode: 1, entries: vec![feed.entry_for(peer)] };
    let _ = send_out(&p.tx, &p.dropped, frame_out(&Frame::connection(Body::FeedList(list))));
}

/// The path patterns of a peer for a feed: None when no subscription of it matches, an empty
/// list when one of them asks for everything.
fn paths_for(peer: &PeerEntry, name: &str) -> Option<Vec<String>> {
    let mut any = false;
    let mut all = false;
    let mut paths = Vec::new();
    for s in &peer.subscriptions {
        if pattern::matches(&s.pattern, name) {
            any = true;
            if s.paths.is_empty() {
                all = true;
            }
            for p in &s.paths {
                if !paths.contains(p) {
                    paths.push(p.clone());
                }
            }
        }
    }
    if !any {
        None
    } else if all {
        Some(Vec::new())
    } else {
        Some(paths)
    }
}

/// Makes the peer's subscriptions hold for a feed: binds, rebinds or unbinds. Sends the feed
/// list entry, and a time feed's last frame or a state feed's snapshot on binding.
fn bind_peer(reg: &mut Registry, peer_id: u32, feed_id: u16) {
    let Some(peer) = reg.peers.get(&peer_id) else { return };
    let Some(feed) = reg.feeds.get(&feed_id) else { return };
    // A subscribe binds no channel feed (Protocol §16).
    let wanted = if feed.publisher == peer_id || feed.kind == FeedKind::Channel { None } else { paths_for(peer, &feed.name) };
    let (tx, dropped) = (peer.tx.clone(), peer.dropped.clone());
    let feed = reg.feeds.get_mut(&feed_id).unwrap();
    let existing = feed.subs.iter().position(|s| s.peer == peer_id);
    match (wanted, existing) {
        (None, None) => {}
        (None, Some(i)) => {
            feed.subs.remove(i);
            announce_to(reg, feed_id, peer_id);
        }
        (Some(paths), Some(i)) => {
            if feed.subs[i].part.paths != paths {
                feed.subs[i].part = Part::new(paths);
                if feed.on {
                    send_snapshot(feed, i);
                }
            }
        }
        (Some(paths), None) => {
            feed.subs.push(Sub { peer: peer_id, tx, dropped, part: Part::new(paths), seq: 0 });
            announce_to(reg, feed_id, peer_id);
            let feed = reg.feeds.get_mut(&feed_id).unwrap();
            let i = feed.subs.len() - 1;
            if feed.on {
                match feed.kind {
                    FeedKind::Time => {
                        if let Some(payload) = &feed.last_time {
                            let s = &feed.subs[i];
                            send_out(&s.tx, &s.dropped, Out { bytes: ws::server_frame(payload), stamp: 0 });
                        }
                    }
                    FeedKind::State => send_snapshot(feed, i),
                    FeedKind::Events | FeedKind::Channel => {}
                }
            }
        }
    }
}

/// Sends a subscriber of a state feed a snapshot of its part.
fn send_snapshot(feed: &mut Feed, i: usize) {
    let Some(store) = &feed.state else { return };
    let sub = &mut feed.subs[i];
    let records = store.snapshot_for(&mut sub.part);
    let frame = Frame::on_feed(feed.id, sub.seq, Body::Snapshot { revision: store.revision, records });
    sub.seq = sub.seq.wrapping_add(1);
    send_out(&sub.tx, &sub.dropped, frame_out(&frame));
}

fn switch(shared: &Shared, id: u16, on: Option<bool>, commands: Option<bool>) -> bool {
    let is_channel = shared.reg.lock().unwrap().feeds.get(&id).map(|f| f.kind == FeedKind::Channel);
    match is_channel {
        None => false,
        Some(false) => switch_feed_flags(shared, id, on, commands),
        Some(true) => {
            switch_feed_flags(shared, id, on, None);
            if let Some(on) = on {
                let now = shared.now();
                shared.channels.lock().unwrap().set_on(id, on, now);
            }
            true
        }
    }
}

fn switch_feed_flags(shared: &Shared, id: u16, on: Option<bool>, commands: Option<bool>) -> bool {
    let mut reg = shared.reg.lock().unwrap();
    let Some(feed) = reg.feeds.get_mut(&id) else { return false };
    let was_on = feed.on;
    if let Some(on) = on {
        feed.on = on;
    }
    if let Some(c) = commands {
        feed.commands_on = c;
    }
    let mut flags = 0;
    if feed.on {
        flags |= feed_flags::ON;
    }
    if feed.commands_on && feed.takes_commands {
        flags |= feed_flags::COMMANDS_ON;
    }
    let frame = frame_out(&Frame::on_feed(id, 0, Body::FeedSwitched { flags }));
    let writable = feed.writable;
    if !writable {
        for s in &feed.subs {
            send_out(&s.tx, &s.dropped, frame.clone());
        }
    }
    let publisher = feed.publisher;
    if feed.on && !was_on && feed.kind == FeedKind::State {
        for i in 0..feed.subs.len() {
            send_snapshot(feed, i);
        }
    }
    if writable {
        // Any peer may send on a hub's output: each is told (Protocol §8).
        for p in reg.peers.values() {
            send_out(&p.tx, &p.dropped, frame.clone());
        }
    } else if let Some(p) = reg.peers.get(&publisher) {
        send_out(&p.tx, &p.dropped, frame);
    }
    if feed_switched_off_output(&reg, id) {
        // A MIDI output switched off: end what it has sounding.
        if let Some(tx) = reg.feeds.get(&id).and_then(|f| f.output.clone()) {
            let _ = tx.try_send([ALL_NOTES_OFF_MARK, 0]);
        }
    }
    true
}

fn feed_switched_off_output(reg: &Registry, id: u16) -> bool {
    reg.feeds.get(&id).map(|f| !f.on && f.output.is_some()).unwrap_or(false)
}

/// A word that is no UMP message the hub sends: tells an output thread to end its notes.
const ALL_NOTES_OFF_MARK: u32 = 0xFFFF_FFFF;

/// Encodes an events frame for a feed and queues it for each subscriber. Called with the
/// registry locked, on the thread that received the messages.
fn publish_events(reg: &mut Registry, feed_id: u16, time: i64, records: &[EventRecord], stamp: i64) {
    let Some(feed) = reg.feeds.get_mut(&feed_id) else { return };
    feed.messages += records.len() as u64;
    if !feed.on {
        return;
    }
    let mut payload = Vec::with_capacity(HEADER_SIZE + 8 + records.len() * 12);
    Header { kind: kind::EVENTS, flags: 0, feed: feed_id, sequence: feed.seq }.write(&mut payload);
    payload.extend_from_slice(&time.to_le_bytes());
    for r in records {
        encode_event_record(r, &mut payload);
    }
    feed.seq = feed.seq.wrapping_add(1);
    feed.frames += 1;
    let out = Out { bytes: ws::server_frame(&payload), stamp };
    for s in &feed.subs {
        if !send_out(&s.tx, &s.dropped, out.clone()) {
            feed.dropped += 1;
        }
    }
    for r in records {
        if reg.monitor.len() == MONITOR_SIZE {
            reg.monitor.pop_front();
        }
        reg.monitor.push_back(MonitorEvent { time: time + r.offset as i64, feed: feed_id, words: [r.words[0], r.words[1]], outgoing: false });
    }
}

// ---------------------------------------------------------------------------- ports

fn feed_name(direction: &str, port: &str) -> String {
    format!("midi/{direction}/{}", pattern::segment(port))
}

fn wanted(list: &[String], port: &str) -> bool {
    list.iter().any(|p| p == "*" || p == port)
}

fn scan_ports(shared: &Arc<Shared>) {
    let inputs = shared.backend.inputs();
    let outputs = shared.backend.outputs();
    let (want_in, want_out) = {
        let c = shared.config.lock().unwrap();
        (c.open_inputs.clone(), c.open_outputs.clone())
    };
    let (closed, open_in, open_out) = {
        let mut reg = shared.reg.lock().unwrap();
        reg.known_inputs = inputs.clone();
        reg.known_outputs = outputs.clone();
        // Ports that went away.
        let gone_in: Vec<String> = reg.inputs.keys().filter(|p| !inputs.contains(p)).cloned().collect();
        for p in gone_in {
            close_input_locked(&mut reg, &p);
        }
        let gone_out: Vec<String> = reg.outputs.keys().filter(|p| !outputs.contains(p)).cloned().collect();
        for p in gone_out {
            close_output_locked(&mut reg, &p);
        }
        (reg.closed_by_user.clone(), reg.inputs.keys().cloned().collect::<Vec<_>>(), reg.outputs.keys().cloned().collect::<Vec<_>>())
    };
    for p in &inputs {
        if wanted(&want_in, p) && !closed.contains(p) && !open_in.contains(p) {
            let _ = open_input(shared, p);
        }
    }
    for p in &outputs {
        if wanted(&want_out, p) && !closed.contains(p) && !open_out.contains(p) {
            let _ = open_output(shared, p);
        }
    }
}

fn port_watch(shared: Arc<Shared>) {
    let mut last = Instant::now();
    while shared.running.load(Ordering::SeqCst) {
        thread::sleep(Duration::from_millis(50));
        let every = shared.config.lock().unwrap().port_scan;
        if last.elapsed() >= every {
            last = Instant::now();
            scan_ports(&shared);
        }
    }
}

/// What an input's callback keeps between messages.
struct InputState {
    parser: ByteParser,
    records: Vec<EventRecord>,
}

/// Takes the bytes of one callback of an input port: stamps, parses, and publishes.
fn on_input(shared: &Shared, port: &str, feed_id: u16, st: &mut InputState, bytes: &[u8]) {
    let t = shared.now();
    let pass_clock = shared.config.lock().map(|c| c.pass_clock).unwrap_or(false);
    st.records.clear();
    let mut clock_messages: [(u8, u8, u8); 4] = [(0, 0, 0); 4];
    let mut n_clock = 0;
    let records = &mut st.records;
    st.parser.parse(bytes, |w| {
        if w[0] >> 28 == 1 {
            let status = ump::status_byte(w[0]);
            if matches!(status, 0xF8 | 0xFA | 0xFB | 0xFC | 0xF2) && n_clock < clock_messages.len() {
                clock_messages[n_clock] = (status, ((w[0] >> 8) & 0x7F) as u8, (w[0] & 0x7F) as u8);
                n_clock += 1;
            }
            if !pass_clock && (status == 0xF8 || status == 0xFE) {
                return;
            }
        }
        records.push(EventRecord::new(0, w));
    });
    let mut reg = shared.reg.lock().unwrap();
    follow_clock(&mut reg, port, &clock_messages[..n_clock], t);
    if !st.records.is_empty() {
        publish_events(&mut reg, feed_id, t, &st.records, t);
    }
}

/// Gives the clock messages of a port (status, data 1, data 2) to the follower if it follows
/// that port, and publishes the segments it makes on its time feed.
fn follow_clock(reg: &mut Registry, port: &str, messages: &[(u8, u8, u8)], t: i64) {
    if messages.is_empty() {
        return;
    }
    let mut segs: [Option<Segment>; 4] = [None; 4];
    let Some((fport, ffeed, follower)) = reg.follower.as_mut() else { return };
    if fport != port {
        return;
    }
    let id = *ffeed;
    for (i, (s, d1, d2)) in messages.iter().take(segs.len()).enumerate() {
        segs[i] = follower.on_message(*s, *d1, *d2, t);
    }
    for seg in segs.iter().flatten() {
        publish_time(reg, id, &[*seg]);
    }
}

fn open_input(shared: &Arc<Shared>, port: &str) -> Result<(), String> {
    let feed = {
        let mut reg = shared.reg.lock().unwrap();
        if reg.inputs.contains_key(port) {
            return Ok(());
        }
        let name = feed_name("in", port);
        match reg.feeds.values().find(|f| f.name == name) {
            Some(f) => f.id,
            None => add_feed(&mut reg, &name, FeedKind::Events, 0, false, false),
        }
    };
    let s = shared.clone();
    let p = port.to_string();
    let mut st = InputState { parser: ByteParser::new(), records: Vec::with_capacity(64) };
    let result = shared.backend.open_input(port, Box::new(move |bytes| on_input(&s, &p, feed, &mut st, bytes)));
    let mut reg = shared.reg.lock().unwrap();
    match result {
        Ok(conn) => {
            reg.port_errors.remove(port);
            if let Some(f) = reg.feeds.get_mut(&feed) {
                f.port = Some(port.into());
            }
            reg.inputs.insert(port.into(), OpenIn { feed, _conn: conn });
            update_follower(shared, &mut reg);
            Ok(())
        }
        Err(e) => {
            reg.port_errors.insert(port.into(), e.clone());
            remove_feed(&mut reg, feed);
            Err(e)
        }
    }
}

fn close_input_locked(reg: &mut Registry, port: &str) {
    if let Some(open) = reg.inputs.remove(port) {
        remove_feed(reg, open.feed);
    }
}

fn open_output(shared: &Arc<Shared>, port: &str) -> Result<(), String> {
    if shared.reg.lock().unwrap().outputs.contains_key(port) {
        return Ok(());
    }
    let conn: Box<dyn OpenOutput> = match shared.backend.open_output(port) {
        Ok(c) => c,
        Err(e) => {
            shared.reg.lock().unwrap().port_errors.insert(port.into(), e.clone());
            return Err(e);
        }
    };
    let tx = spawn_port_writer(conn, port)?;
    let mut reg = shared.reg.lock().unwrap();
    reg.port_errors.remove(port);
    let name = feed_name("out", port);
    let id = add_feed(&mut reg, &name, FeedKind::Events, 0, true, false);
    if let Some(f) = reg.feeds.get_mut(&id) {
        f.output = Some(tx);
        f.port = Some(port.into());
    }
    reg.outputs.insert(port.into(), OpenOut { feed: id });
    Ok(())
}

/// A thread that writes UMP words to an open port, and ends the notes it saw begin when the
/// last sender is gone or when it is told to.
fn spawn_port_writer(mut conn: Box<dyn OpenOutput>, port: &str) -> Result<Sender<[u32; 2]>, String> {
    let (tx, rx): (Sender<[u32; 2]>, Receiver<[u32; 2]>) = bounded(4096);
    thread::Builder::new()
        .name(format!("link-out {port}"))
        .spawn(move || {
            let mut sounding = [[false; 128]; 16];
            let mut bytes = [0u8; 8];
            while let Ok(words) = rx.recv() {
                if words[0] == ALL_NOTES_OFF_MARK {
                    for (ch, keys) in sounding.iter_mut().enumerate() {
                        for (key, on) in keys.iter_mut().enumerate() {
                            if *on {
                                let _ = conn.send(&[0x80 | ch as u8, key as u8, 0]);
                                *on = false;
                            }
                        }
                    }
                    continue;
                }
                let n = ump::to_bytes(&words, &mut bytes);
                if n == 0 {
                    continue;
                }
                let status = bytes[0] & 0xF0;
                if status == 0x90 || status == 0x80 {
                    sounding[(bytes[0] & 0xF) as usize][(bytes[1] & 0x7F) as usize] = status == 0x90 && bytes[2] > 0;
                }
                let _ = conn.send(&bytes[..n]);
            }
            // Closed: end what is sounding.
            for (ch, keys) in sounding.iter().enumerate() {
                for (key, on) in keys.iter().enumerate() {
                    if *on {
                        let _ = conn.send(&[0x80 | ch as u8, key as u8, 0]);
                    }
                }
            }
        })
        .map_err(|e| e.to_string())?;
    Ok(tx)
}

fn close_output_locked(reg: &mut Registry, port: &str) {
    if let Some(open) = reg.outputs.remove(port) {
        remove_feed(reg, open.feed);
    }
}

/// Makes the follower match the configuration: a time feed for the clock port while that port
/// is open.
fn update_follower(shared: &Shared, reg: &mut Registry) {
    let (port, sig) = {
        let c = shared.config.lock().unwrap();
        (c.clock_port.clone(), c.signature)
    };
    let want = port.filter(|p| reg.inputs.contains_key(p) || (p == TEST_PATTERN_PORT && reg.test_pattern.is_some()));
    let current = reg.follower.as_ref().map(|(p, _, _)| p.clone());
    if want == current {
        return;
    }
    if let Some((_, feed, _)) = reg.follower.take() {
        remove_feed(reg, feed);
    }
    if let Some(p) = want {
        let id = add_feed(reg, &format!("time/midi-clock/{}", pattern::segment(&p)), FeedKind::Time, 0, false, false);
        let follower = MidiClockFollower::new(sig.0, sig.1);
        let stopped = Segment { time: shared.now(), beat: 0.0, tempo: follower.tempo(), bar_origin: 0.0, numerator: sig.0, denominator: sig.1, flags: 0 };
        reg.follower = Some((p, id, follower));
        publish_time(reg, id, &[stopped]);
    }
}

fn publish_time(reg: &mut Registry, feed_id: u16, segments: &[Segment]) {
    let Some(feed) = reg.feeds.get_mut(&feed_id) else { return };
    let payload = Frame::on_feed(feed_id, feed.seq, Body::Time(segments.to_vec())).to_bytes();
    feed.seq = feed.seq.wrapping_add(1);
    feed.messages += 1;
    feed.last_time = Some(payload.clone());
    if !feed.on {
        return;
    }
    feed.frames += 1;
    let out = Out { bytes: ws::server_frame(&payload), stamp: 0 };
    for s in &feed.subs {
        if !send_out(&s.tx, &s.dropped, out.clone()) {
            feed.dropped += 1;
        }
    }
}

// ---------------------------------------------------------------------------- test pattern

fn set_test_pattern(shared: &Arc<Shared>, on: bool) {
    if shared.test_pattern_on.swap(on, Ordering::SeqCst) == on {
        return;
    }
    if !on {
        let touch = {
            let mut reg = shared.reg.lock().unwrap();
            if let Some(id) = reg.test_pattern.take() {
                remove_feed(&mut reg, id);
            }
            update_follower(shared, &mut reg);
            reg.test_touch.take()
        };
        if let Some(id) = touch {
            remove_hub_channel(shared, id);
        }
        return;
    }
    let touch_schema = link_channels::Schema::known("touch").unwrap();
    let touch = add_hub_channel(shared, TEST_PATTERN_CHANNEL, &touch_schema, link_protocol::channel::access::READABLE);
    shared.reg.lock().unwrap().test_touch = Some(touch);
    {
        let s = shared.clone();
        thread::Builder::new().name("link-test-touch".into()).spawn(move || test_touch_loop(s, touch, touch_schema)).expect("test touch thread");
    }
    let id = {
        let mut reg = shared.reg.lock().unwrap();
        let id = add_feed(&mut reg, &feed_name("in", TEST_PATTERN_PORT), FeedKind::Events, 0, false, false);
        reg.feeds.get_mut(&id).unwrap().port = Some(TEST_PATTERN_PORT.into());
        reg.test_pattern = Some(id);
        update_follower(shared, &mut reg);
        id
    };
    let s = shared.clone();
    thread::Builder::new()
        .name("link-test-pattern".into())
        .spawn(move || test_pattern_loop(s, id))
        .expect("test pattern thread");
}

/// An arpeggio at 120 quarter notes a minute: eight notes a bar over two octaves of a minor
/// chord, velocities rising through the bar, a bend and a pressure on the last note. It also
/// sends MIDI clock, 24 a quarter note from a start, as a port that sends clock does: the
/// follower takes it when the clock port is the test pattern, and a note falls on every
/// twelfth clock (an eighth note). Like a port's, the clock is not in the events feed unless clock is passed.
fn test_pattern_loop(shared: Arc<Shared>, feed: u16) {
    const NOTES: [u8; 8] = [57, 60, 64, 69, 72, 76, 72, 64];
    // An eighth note: 250 ms.
    const CLOCKS_PER_NOTE: u64 = 12;
    // 120 quarter notes a minute, 24 clocks each: 48 a second.
    let clock = Duration::from_nanos(1_000_000_000 / 48);
    let start = Instant::now();
    let mut tick: u64 = 0;
    let mut previous: Option<u8> = None;
    let mut records = Vec::with_capacity(8);
    while shared.running.load(Ordering::SeqCst) && shared.test_pattern_on.load(Ordering::SeqCst) {
        let due = start + clock * tick as u32;
        let now = Instant::now();
        if due > now {
            thread::sleep(due - now);
        }
        let pass_clock = shared.config.lock().map(|c| c.pass_clock).unwrap_or(false);
        records.clear();
        let mut clock_messages: [(u8, u8, u8); 2] = [(0xF8, 0, 0); 2];
        let n_clock = if tick == 0 {
            clock_messages[0] = (0xFA, 0, 0);
            2
        } else {
            1
        };
        if pass_clock {
            for (s, _, _) in &clock_messages[..n_clock] {
                records.push(EventRecord::new(0, &[ump::system(*s, 0, 0)]));
            }
        }
        if tick % CLOCKS_PER_NOTE == 0 {
            let i = tick / CLOCKS_PER_NOTE;
            let key = NOTES[(i % 8) as usize];
            let velocity = 60 + ((i % 8) * 8) as u8;
            if let Some(k) = previous {
                records.push(EventRecord::new(0, &[ump::note_off(0, k, 0)]));
            }
            if i % 8 == 7 {
                records.push(EventRecord::new(0, &[ump::channel_voice(0xE0, 0, 72)]));
                records.push(EventRecord::new(0, &[ump::channel_voice(0xD0, 90, 0)]));
            } else if i % 8 == 0 {
                records.push(EventRecord::new(0, &[ump::channel_voice(0xE0, 0, 64)]));
            }
            records.push(EventRecord::new(0, &[ump::note_on(0, key, velocity)]));
            previous = Some(key);
        }
        let t = shared.now();
        let mut reg = shared.reg.lock().unwrap();
        if reg.test_pattern != Some(feed) {
            break;
        }
        follow_clock(&mut reg, TEST_PATTERN_PORT, &clock_messages[..n_clock], t);
        if !records.is_empty() {
            publish_events(&mut reg, feed, t, &records, t);
        }
        drop(reg);
        tick += 1;
    }
    let t = shared.now();
    let mut reg = shared.reg.lock().unwrap();
    follow_clock(&mut reg, TEST_PATTERN_PORT, &[(0xFC, 0, 0)], t);
    if let Some(k) = previous {
        publish_events(&mut reg, feed, t, &[EventRecord::new(0, &[ump::note_off(0, k, 0)])], t);
    }
}

/// The test pattern's channel of the hub's own: `channel/hub/testPattern`, of schema `touch`.
pub const TEST_PATTERN_CHANNEL: &str = "testPattern";

/// Strokes on the test pattern's touch channel: one every two seconds, a second and a half
/// long, its position moving left to right and its depth rising and falling, 40 sets a second.
fn test_touch_loop(shared: Arc<Shared>, feed: u16, schema: link_channels::Schema) {
    let index = |n: &str| schema.index(n).unwrap() as u8;
    let (source, actor, start, position, velocity, speed, depth, part) = (index("source"), index("actor"), index("startPosition"), index("position"), index("velocity"), index("speed"), index("depth"), index("partSpeed"));
    let mut w = StreamsWriter::new();
    let mut seq: u32 = 0;
    let mut stream: u32 = 0;
    let step = Duration::from_millis(25);
    let begin = Instant::now();
    let mut tick: u64 = 0;
    let mut live = false;
    while shared.running.load(Ordering::SeqCst) && shared.reg.lock().unwrap().test_touch == Some(feed) {
        let due = begin + step * tick as u32;
        let now_i = Instant::now();
        if due > now_i {
            thread::sleep(due - now_i);
        }
        let t = shared.now();
        let phase = (tick % 80) as f32 / 60.0; // 0..1 over the stroke, past 1 between strokes
        w.begin_frame(feed, seq, t);
        let x = -0.5 + phase.min(1.0);
        let d = 0.02 * (std::f32::consts::PI * phase.min(1.0)).sin();
        if tick % 80 == 0 {
            stream += 1;
            live = true;
            w.record(record_kind::BEGIN, stream, t, 0);
            w.field(source, &[1.0]);
            w.field(actor, &[2.0]);
            w.field(start, &[x, 0.0, 0.0]);
            w.field(position, &[x, 0.0, 0.0]);
            w.field(velocity, &[0.6, 0.0, 0.0]);
            w.field(speed, &[0.6]);
            w.field(depth, &[d]);
        } else if live && phase < 1.0 {
            w.record(record_kind::SET, stream, t, 0);
            w.field(position, &[x, 0.0, 0.0]);
            w.field(depth, &[d]);
        } else if live {
            live = false;
            w.record(record_kind::END, stream, t, link_protocol::channel::end_reason::RELEASED);
            w.field(part, &[0.3]);
        }
        if !w.is_empty() {
            shared.channels.lock().unwrap().on_streams(0, feed, seq, &w.bytes()[HEADER_SIZE..], t);
            seq = seq.wrapping_add(1);
        }
        tick += 1;
    }
    if live {
        let t = shared.now();
        w.begin_frame(feed, seq, t);
        w.record(record_kind::END, stream, t, link_protocol::channel::end_reason::SOURCE_LOST);
        shared.channels.lock().unwrap().on_streams(0, feed, seq, &w.bytes()[HEADER_SIZE..], t);
    }
}

// ---------------------------------------------------------------------------- load

fn start_load(shared: &Arc<Shared>, rate: u32) {
    let id = {
        let mut reg = shared.reg.lock().unwrap();
        let id = add_feed(&mut reg, &feed_name("in", LOAD_PORT), FeedKind::Events, 0, false, false);
        reg.feeds.get_mut(&id).unwrap().port = Some(LOAD_PORT.into());
        id
    };
    let s = shared.clone();
    thread::Builder::new()
        .name("link-load".into())
        .spawn(move || load_loop(s, id, rate))
        .expect("load thread");
}

/// Note on and note off in turn, the key rising, at `rate` messages a second: each message is
/// published as its own frame, as a driver gives one message at a time. Paced every
/// millisecond, catching up with what is due, so the rate holds on average.
fn load_loop(shared: Arc<Shared>, feed: u16, rate: u32) {
    let start = Instant::now();
    let mut sent: u64 = 0;
    while shared.running.load(Ordering::SeqCst) {
        let due = (start.elapsed().as_micros() as u64) * rate as u64 / 1_000_000;
        while sent < due {
            let key = (sent / 2 % 128) as u8;
            let word = if sent % 2 == 0 { ump::note_on(0, key, 100) } else { ump::note_off(0, key, 0) };
            let t = shared.now();
            let mut reg = shared.reg.lock().unwrap();
            publish_events(&mut reg, feed, t, &[EventRecord::new(0, &[word])], t);
            drop(reg);
            sent += 1;
        }
        thread::sleep(Duration::from_millis(1));
    }
}

// ---------------------------------------------------------------------------- sessions

fn accept_loop(shared: Arc<Shared>, listener: TcpListener) {
    for stream in listener.incoming() {
        if !shared.running.load(Ordering::SeqCst) {
            break;
        }
        let Ok(stream) = stream else { continue };
        let s = shared.clone();
        let _ = thread::Builder::new().name("link-session".into()).spawn(move || {
            let address = stream.peer_addr().unwrap_or_else(|_| SocketAddr::from((Ipv4Addr::UNSPECIFIED, 0)));
            let _ = session(s, stream, address);
        });
    }
}

fn write_now(stream: &mut TcpStream, frame: &Frame) -> io::Result<()> {
    stream.write_all(&ws::server_frame(&frame.to_bytes()))
}

fn session(shared: Arc<Shared>, mut stream: TcpStream, address: SocketAddr) -> io::Result<()> {
    stream.set_nodelay(true)?;
    stream.set_read_timeout(Some(Duration::from_secs(5)))?;
    ws::accept(&mut stream, WEBSOCKET_PATH, SUBPROTOCOL)?;
    let mut reader = ws::MessageReader::new();
    // The first frame must be hello (Protocol §6).
    let hello = loop {
        match reader.read(&mut stream)? {
            ws::Incoming::Binary => break Frame::decode(&reader.buffer),
            ws::Incoming::Close => return Ok(()),
            _ => continue,
        }
    };
    let hello = match hello {
        Ok(Frame { body: Body::Hello(h), .. }) => h,
        Ok(_) | Err(DecodeError::BadMagic) => {
            let _ = write_now(&mut stream, &Frame::connection(Body::Refuse(Reason { reason: refuse_reason::NOT_HELLO, text: "the first frame must be hello".into() })));
            return Ok(());
        }
        Err(e) => {
            let _ = write_now(&mut stream, &Frame::connection(Body::Refuse(Reason { reason: refuse_reason::MALFORMED, text: e.to_string() })));
            return Ok(());
        }
    };
    if hello.major != MAJOR {
        let text = format!("the hub speaks version {MAJOR}.{MINOR}, the peer {}.{}", hello.major, hello.minor);
        let _ = write_now(&mut stream, &Frame::connection(Body::Refuse(Reason { reason: refuse_reason::VERSION, text })));
        return Ok(());
    }
    stream.set_read_timeout(None)?;
    let peer_id = shared.next_peer.fetch_add(1, Ordering::SeqCst);
    let capacity = shared.config.lock().unwrap().queue_capacity;
    let (tx, rx) = bounded::<Out>(capacity);
    let dropped = Arc::new(AtomicU64::new(0));
    let sent = Arc::new(AtomicU64::new(0));
    let hub_delay = Arc::new(Mutex::new(SampleRing::new(4096)));
    // The writing thread.
    let writer = {
        let mut out_stream = stream.try_clone()?;
        let (s, sent, hub_delay) = (shared.clone(), sent.clone(), hub_delay.clone());
        thread::Builder::new().name(format!("link-write {peer_id}")).spawn(move || {
            while let Ok(out) = rx.recv() {
                if out_stream.write_all(&out.bytes).is_err() {
                    break;
                }
                sent.fetch_add(1, Ordering::Relaxed);
                if out.stamp != 0 {
                    let d = s.now() - out.stamp;
                    hub_delay.lock().unwrap().add(d);
                }
            }
            let _ = out_stream.shutdown(Shutdown::Both);
        })?
    };
    {
        let mut reg = shared.reg.lock().unwrap();
        let welcome = Frame::connection(Body::Welcome(Welcome { major: MAJOR, minor: MINOR, hub_id: shared.hub_id, peer_id, hub_time: shared.now(), hub_name: shared.name.clone() }));
        let _ = tx.try_send(frame_out(&welcome));
        let entries = reg.feeds.values().map(|f| f.entry_for(peer_id)).collect();
        let _ = tx.try_send(frame_out(&Frame::connection(Body::FeedList(FeedList { mode: 0, entries }))));
        let now = shared.now();
        reg.peers.insert(
            peer_id,
            PeerEntry {
                id: peer_id,
                stream: stream.try_clone().ok(),
                name: hello.name.clone(),
                application: hello.application.clone(),
                role: hello.role,
                kind: hello.peer_kind.unwrap_or(peer_kind::OTHER),
                version: (hello.major, hello.minor),
                about: Vec::new(),
                address,
                tx: tx.clone(),
                dropped,
                sent,
                hub_delay,
                subscriptions: Vec::new(),
                statistics: None,
                statistics_at: 0,
                frames_in: 0,
                connected_at: now,
            },
        );
    }
    let result = read_loop(&shared, &mut stream, &mut reader, peer_id, &tx);
    // The peer left.
    peer_left(&mut shared.reg.lock().unwrap(), peer_id);
    let now = shared.now();
    shared.channels.lock().unwrap().peer_left(peer_id, now);
    drop(tx);
    let _ = stream.shutdown(Shutdown::Both);
    let _ = writer.join();
    result
}

/// Forgets a peer: its subscriptions, its feeds (removed, every peer told), its commands.
fn peer_left(reg: &mut Registry, peer_id: u32) {
    reg.peers.remove(&peer_id);
    let ids: Vec<u16> = reg.feeds.keys().copied().collect();
    for id in ids {
        let f = reg.feeds.get_mut(&id).unwrap();
        f.subs.retain(|s| s.peer != peer_id);
        if f.publisher == peer_id {
            remove_feed(reg, id);
        }
    }
    reg.pending.retain(|_, p| p.client != peer_id);
    reg.waiting_sets.retain(|k, _| k.0 != peer_id);
    reg.in_flight_sets.retain(|k, _| k.0 != peer_id);
}

fn read_loop(shared: &Arc<Shared>, stream: &mut TcpStream, reader: &mut ws::MessageReader, peer_id: u32, tx: &Sender<Out>) -> io::Result<()> {
    loop {
        if !shared.running.load(Ordering::SeqCst) {
            return Ok(());
        }
        match reader.read(stream)? {
            ws::Incoming::Close => {
                let _ = tx.try_send(Out { bytes: ws::server_control(ws::OP_CLOSE, &[]).into(), stamp: 0 });
                return Ok(());
            }
            ws::Incoming::Ping => {
                let _ = tx.try_send(Out { bytes: ws::server_control(ws::OP_PONG, reader.control()).into(), stamp: 0 });
                continue;
            }
            ws::Incoming::Text => continue,
            ws::Incoming::Binary => {}
        }
        let bytes = &reader.buffer;
        let Ok(header) = Header::read(bytes) else { continue };
        // The paths that matter for delay are read without decoding into a Frame.
        if header.kind == kind::PING && bytes.len() >= 16 {
            let peer_time = i64::from_le_bytes(bytes[8..16].try_into().unwrap());
            let pong = Frame::connection(Body::Pong { peer_time, hub_time: shared.now() });
            let _ = tx.try_send(frame_out(&pong));
            continue;
        }
        if header.kind == kind::EVENTS {
            on_peer_events(shared, peer_id, header.feed, bytes);
            continue;
        }
        if header.kind == kind::STREAMS {
            // Only the channels' lock: a route is never on a MIDI message's path (rule 6).
            let now = shared.now();
            shared.channels.lock().unwrap().on_streams(peer_id, header.feed, header.sequence, &bytes[HEADER_SIZE..], now);
            continue;
        }
        let frame = match Frame::decode(bytes) {
            Ok(f) => f,
            Err(e) => {
                let bye = Frame::connection(Body::Goodbye(Reason { reason: goodbye_reason::MALFORMED, text: e.to_string() }));
                let _ = tx.try_send(frame_out(&bye));
                return Ok(());
            }
        };
        match frame.body {
            Body::Declare(d) if d.kind == FeedKind::Channel as u8 => {
                on_channel_declare(shared, peer_id, d);
                continue;
            }
            Body::Withdraw => {
                on_withdraw(shared, peer_id, frame.feed);
                continue;
            }
            Body::Command(c) => {
                on_peer_command(shared, peer_id, frame.feed, c);
                continue;
            }
            _ => {}
        }
        let mut reg = shared.reg.lock().unwrap();
        if !on_frame(shared, &mut reg, peer_id, frame) {
            return Ok(());
        }
    }
}

/// A frame from a peer, decoded, with the registry locked. False when the peer says goodbye.
fn on_frame(shared: &Shared, reg: &mut Registry, peer_id: u32, frame: Frame) -> bool {
    if let Some(p) = reg.peers.get_mut(&peer_id) {
        p.frames_in += 1;
    }
    match frame.body {
        Body::Goodbye(_) => return false,
        Body::ClientStatistics(s) => {
            let now = shared.now();
            if let Some(p) = reg.peers.get_mut(&peer_id) {
                p.statistics = Some(s);
                p.statistics_at = now;
            }
        }
        Body::Declare(d) => on_declare(reg, peer_id, d),
        Body::Describe(pairs) => {
            if let Some(p) = reg.peers.get_mut(&peer_id) {
                p.about.clear();
                for (k, v) in pairs.into_iter().take(64) {
                    if k.is_empty() {
                        continue;
                    }
                    // The last of two pairs of one key wins.
                    p.about.retain(|(x, _)| *x != k);
                    p.about.push((k, v));
                }
            }
        }
        Body::Subscribe(s) => {
            if let Some(p) = reg.peers.get_mut(&peer_id) {
                p.subscriptions.retain(|x| x.pattern != s.pattern);
                p.subscriptions.push(s);
            }
            let ids: Vec<u16> = reg.feeds.keys().copied().collect();
            for id in ids {
                bind_peer(reg, peer_id, id);
            }
        }
        Body::Unsubscribe { pattern } => {
            if let Some(p) = reg.peers.get_mut(&peer_id) {
                p.subscriptions.retain(|x| x.pattern != pattern);
            }
            let ids: Vec<u16> = reg.feeds.keys().copied().collect();
            for id in ids {
                bind_peer(reg, peer_id, id);
            }
        }
        Body::Time(segments) => {
            if reg.feeds.get(&frame.feed).map(|f| f.publisher == peer_id && f.kind == FeedKind::Time).unwrap_or(false) {
                publish_time(reg, frame.feed, &segments);
            }
        }
        Body::Snapshot { revision, records } => on_source_state(reg, peer_id, frame.feed, revision, records, true),
        Body::Changes { revision, records } => on_source_state(reg, peer_id, frame.feed, revision, records, false),
        Body::SnapshotRequest => {
            if let Some(f) = reg.feeds.get_mut(&frame.feed) {
                if let Some(i) = f.subs.iter().position(|s| s.peer == peer_id) {
                    if f.on {
                        send_snapshot(f, i);
                    }
                }
            }
        }
        Body::CommandResult(r) => {
            let now = shared.now();
            on_command_result(reg, peer_id, frame.feed, r, now);
        }
        // Hello again, welcome, pong and the hub's own kinds are not a peer's to send;
        // unknown kinds are skipped (Protocol §5).
        _ => {}
    }
    true
}

// ---------------------------------------------------------------------------- local peers

/// A peer inside the hub (the Live bridge): no connection, the same registry. Frames for it
/// arrive on the receiver, as the WebSocket frames a peer's writer would send.
pub(crate) fn add_local_peer(shared: &Shared, role: u8, name: &str, application: &str) -> (u32, Receiver<Out>) {
    let peer_id = shared.next_peer.fetch_add(1, Ordering::SeqCst);
    let capacity = shared.config.lock().unwrap().queue_capacity;
    let (tx, rx) = bounded::<Out>(capacity);
    let mut reg = shared.reg.lock().unwrap();
    let now = shared.now();
    reg.peers.insert(
        peer_id,
        PeerEntry {
            id: peer_id,
            stream: None,
            name: name.into(),
            application: application.into(),
            role,
            kind: peer_kind::OTHER,
            version: (MAJOR, MINOR),
            about: Vec::new(),
            address: SocketAddr::from((Ipv4Addr::LOCALHOST, 0)),
            tx,
            dropped: Arc::new(AtomicU64::new(0)),
            sent: Arc::new(AtomicU64::new(0)),
            hub_delay: Arc::new(Mutex::new(SampleRing::new(16))),
            subscriptions: Vec::new(),
            statistics: None,
            statistics_at: 0,
            frames_in: 0,
            connected_at: now,
        },
    );
    (peer_id, rx)
}

/// A frame from a local peer, as if it had come over its connection.
pub(crate) fn local_frame(shared: &Shared, peer_id: u32, frame: Frame) {
    let mut reg = shared.reg.lock().unwrap();
    if reg.peers.contains_key(&peer_id) {
        on_frame(shared, &mut reg, peer_id, frame);
    }
}

/// A local peer leaves: its feeds are removed and every peer is told.
pub(crate) fn remove_local_peer(shared: &Shared, peer_id: u32) {
    peer_left(&mut shared.reg.lock().unwrap(), peer_id);
    let now = shared.now();
    shared.channels.lock().unwrap().peer_left(peer_id, now);
}

/// A local peer's kind and description (Protocol §6).
pub(crate) fn describe_local_peer(shared: &Shared, peer_id: u32, kind: u8, about: Vec<(String, String)>) {
    let mut reg = shared.reg.lock().unwrap();
    if let Some(p) = reg.peers.get_mut(&peer_id) {
        p.kind = kind;
        p.about = about;
    }
}

/// The id of the feed of this name, if the peer publishes it.
pub(crate) fn own_feed(shared: &Shared, peer_id: u32, name: &str) -> Option<u16> {
    let reg = shared.reg.lock().unwrap();
    reg.feeds.values().find(|f| f.name == name && f.publisher == peer_id).map(|f| f.id)
}

/// The name of the peer that publishes a feed of this name.
pub(crate) fn publisher_of(shared: &Shared, name: &str) -> Option<String> {
    let reg = shared.reg.lock().unwrap();
    let f = reg.feeds.values().find(|f| f.name == name)?;
    Some(reg.peers.get(&f.publisher).map(|p| p.name.clone()).unwrap_or_else(|| "the hub".into()))
}

/// What the subscribers of a feed ask of it, all joined (LiveSession.md §7.4): none when it
/// has no subscriber, an empty list when one of them takes the whole tree.
pub(crate) fn interest(shared: &Shared, feed: u16) -> Option<Vec<String>> {
    let reg = shared.reg.lock().unwrap();
    let f = reg.feeds.get(&feed)?;
    if f.subs.is_empty() {
        return None;
    }
    let mut paths: Vec<String> = Vec::new();
    for s in &f.subs {
        if s.part.paths.is_empty() {
            return Some(Vec::new());
        }
        for p in &s.part.paths {
            if !paths.contains(p) {
                paths.push(p.clone());
            }
        }
    }
    Some(paths)
}

/// Events from a peer: on a writable feed they go to its port; on a feed the peer publishes,
/// to its subscribers.
fn on_peer_events(shared: &Shared, peer_id: u32, feed_id: u16, bytes: &[u8]) {
    if bytes.len() < HEADER_SIZE + 8 {
        return;
    }
    let base = i64::from_le_bytes(bytes[8..16].try_into().unwrap());
    let mut guard = shared.reg.lock().unwrap();
    let reg = &mut *guard;
    if let Some(p) = reg.peers.get_mut(&peer_id) {
        p.frames_in += 1;
    }
    let Some(feed) = reg.feeds.get_mut(&feed_id) else { return };
    if feed.writable {
        if !feed.on {
            return;
        }
        let Some(out) = feed.output.clone() else { return };
        let mut count = 0;
        let mut events: [MonitorEvent; 16] = [MonitorEvent { time: 0, feed: 0, words: [0; 2], outgoing: true }; 16];
        let _ = read_event_records(&bytes[HEADER_SIZE + 8..], |r| {
            if r.len <= 2 {
                let _ = out.try_send([r.words[0], r.words[1]]);
            }
            if count < events.len() {
                events[count] = MonitorEvent { time: base + r.offset as i64, feed: feed_id, words: [r.words[0], r.words[1]], outgoing: true };
            }
            count += 1;
        });
        feed.messages += count as u64;
        feed.frames += 1;
        for e in &events[..count.min(16)] {
            if reg.monitor.len() == MONITOR_SIZE {
                reg.monitor.pop_front();
            }
            reg.monitor.push_back(*e);
        }
    } else if feed.publisher == peer_id && feed.kind == FeedKind::Events {
        let mut records = Vec::new();
        let _ = read_event_records(&bytes[HEADER_SIZE + 8..], |r| records.push(r));
        publish_events(reg, feed_id, base, &records, 0);
    }
}

fn on_declare(reg: &mut Registry, peer_id: u32, d: Declare) {
    let Some(kind) = FeedKind::from_u8(d.kind) else {
        return refuse_declare(reg, peer_id, d.kind, &d.name);
    };
    let valid = !d.name.is_empty() && !d.name.split('/').any(|s| s.is_empty() || s == "*" || s == "**");
    if let Some(existing) = reg.feeds.values().find(|f| f.name == d.name).map(|f| f.id) {
        // Taken, or declared again by its own publisher: either way the entry says whose it is.
        announce_to(reg, existing, peer_id);
        return;
    }
    if !valid {
        return refuse_declare(reg, peer_id, d.kind, &d.name);
    }
    add_feed(reg, &d.name, kind, peer_id, false, kind == FeedKind::State && d.flags & feed_flags::TAKES_COMMANDS != 0);
}

/// Answers a declaration the hub refuses for a reason other than a name taken: an entry of
/// that name with id 0 and the flag Removed (Protocol §8).
fn refuse_declare(reg: &Registry, peer_id: u32, kind: u8, name: &str) {
    if let Some(p) = reg.peers.get(&peer_id) {
        let e = FeedEntry { id: 0, kind, flags: feed_flags::REMOVED, publisher: 0, name: name.into() };
        send_out(&p.tx, &p.dropped, frame_out(&Frame::connection(Body::FeedList(FeedList { mode: 1, entries: vec![e] }))));
    }
}

// ---------------------------------------------------------------------------- channels

/// The name of the hub's own state feed (Protocol §16.6).
pub const HUB_STATE: &str = "hub/state";

/// The owner's segment of a channel feed's name: the peer's name, each `/` replaced by `-`.
pub fn owner_segment(name: &str) -> String {
    crate::hub_state::segment(name)
}

/// A peer declares a channel feed (Protocol §16): its name must be `channel/<its name>/<one
/// segment>`, its description readable. Called without the registry's lock.
fn on_channel_declare(shared: &Shared, peer_id: u32, d: Declare) {
    let parts: Vec<&str> = d.name.split('/').collect();
    let description = d.channel.clone().filter(|c| c.is_valid());
    let (owner_name, tx) = {
        let reg = shared.reg.lock().unwrap();
        let Some(p) = reg.peers.get(&peer_id) else { return };
        let owner = owner_segment(&p.name);
        let valid = parts.len() == 3 && parts[0] == "channel" && parts[1] == owner && owner != "hub" && !parts[2].is_empty() && parts[2] != "*" && parts[2] != "**";
        if !valid || description.is_none() {
            return refuse_declare(&reg, peer_id, d.kind, &d.name);
        }
        if let Some(existing) = reg.feeds.values().find(|f| f.name == d.name).map(|f| f.id) {
            // Taken by another peer of the same name, or declared again: the entry says whose.
            return announce_to(&reg, existing, peer_id);
        }
        (owner, (p.tx.clone(), p.dropped.clone()))
    };
    let channel = parts[2].to_string();
    let (on, rate) = shared.channels.lock().unwrap().setting(&owner_name, &channel);
    let id = {
        let mut reg = shared.reg.lock().unwrap();
        if reg.feeds.values().any(|f| f.name == d.name) {
            return;
        }
        add_feed_with(&mut reg, &d.name, FeedKind::Channel, peer_id, false, false, on)
    };
    let now = shared.now();
    shared.channels.lock().unwrap().add(id, peer_id, &owner_name, &channel, description.unwrap(), Some(tx), on, rate, now);
}

/// A peer withdraws a feed it publishes (Protocol §8).
fn on_withdraw(shared: &Shared, peer_id: u32, id: u16) {
    {
        let mut reg = shared.reg.lock().unwrap();
        if reg.feeds.get(&id).map(|f| f.publisher != peer_id || peer_id == 0).unwrap_or(true) {
            return;
        }
        remove_feed(&mut reg, id);
    }
    let now = shared.now();
    shared.channels.lock().unwrap().remove(id, now);
}

/// Adds a channel feed of the hub's own (owner 0, readable).
fn add_hub_channel(shared: &Shared, channel: &str, schema: &link_channels::Schema, access: u8) -> u16 {
    add_hub_channel_with(shared, channel, schema, access, 0)
}

fn add_hub_channel_with(shared: &Shared, channel: &str, schema: &link_channels::Schema, access: u8, streams: u16) -> u16 {
    let name = format!("channel/hub/{channel}");
    let (on, rate) = shared.channels.lock().unwrap().setting("hub", channel);
    let id = {
        let mut reg = shared.reg.lock().unwrap();
        add_feed_with(&mut reg, &name, FeedKind::Channel, 0, false, false, on)
    };
    let now = shared.now();
    shared.channels.lock().unwrap().add(id, 0, "hub", channel, schema.to_description(access, streams), None, on, rate, now);
    id
}

/// Makes the hub channels of the session exist, and gives note outputs their ports
/// (Channels.md §8). Takes the channels' lock, the registry's and the note ports' one at a
/// time, never two together.
pub(crate) fn sync_notes(shared: &Arc<Shared>) {
    sync_notes_with(shared, false);
}

/// The same, closing the ports that no output holds when `close_unused`: only the hub's
/// periodic check does, so that an output removed and made again keeps its port.
fn sync_notes_with(shared: &Arc<Shared>, close_unused: bool) {
    use link_protocol::channel::access;
    // Hub channels: those the session holds, of the schema it says.
    let (wanted, have) = {
        let ch = shared.channels.lock().unwrap();
        (ch.wanted_hub_channels(), ch.hub_feeds.clone())
    };
    for (name, id) in &have {
        let keep = wanted.iter().any(|(n, s, streams)| {
            n == name
                && match s {
                    Ok(s) => shared.channels.lock().unwrap().feeds.get(id).map(|f| f.schema == *s && f.description.streams == *streams).unwrap_or(false),
                    Err(_) => false,
                }
        });
        if !keep {
            remove_hub_channel(shared, *id);
            shared.channels.lock().unwrap().hub_feeds.remove(name);
        }
    }
    for (name, schema, streams) in wanted {
        let Ok(schema) = schema else { continue };
        if shared.channels.lock().unwrap().hub_feeds.contains_key(&name) {
            continue;
        }
        let id = add_hub_channel_with(shared, &name, &schema, access::READABLE | access::WRITABLE, streams);
        shared.channels.lock().unwrap().hub_feeds.insert(name, id);
    }
    // Ports: the hub's own writer when it has the port open, or one of the outputs' own.
    let wanted_ports = shared.channels.lock().unwrap().wanted_ports();
    for (output, port) in wanted_ports {
        let result = note_port(shared, &port);
        let now = shared.now();
        shared.channels.lock().unwrap().attach_port(&output, &port, result, now);
    }
    // Ports no output holds any more close.
    if close_unused {
        let used = shared.channels.lock().unwrap().used_ports();
        shared.note_ports.lock().unwrap().retain(|p, _| used.contains(p));
    }
    let now = shared.now();
    shared.channels.lock().unwrap().refresh_outputs(now);
}

/// A writer for a note output's port: the registry's when the hub has that port open, else
/// one of the note outputs' own, opened on a port of the machine or made as a virtual port.
fn note_port(shared: &Arc<Shared>, port: &str) -> Result<Sender<[u32; 2]>, String> {
    {
        let reg = shared.reg.lock().unwrap();
        if let Some(o) = reg.outputs.get(port) {
            if let Some(tx) = reg.feeds.get(&o.feed).and_then(|f| f.output.clone()) {
                return Ok(tx);
            }
        }
    }
    if let Some(tx) = shared.note_ports.lock().unwrap().get(port) {
        return Ok(tx.clone());
    }
    let conn = if shared.backend.outputs().iter().any(|p| p == port) {
        shared.backend.open_output(port)?
    } else {
        shared.backend.open_virtual_output(port).map_err(|e| format!("no output port of that name, and none can be made: {e}"))?
    };
    let tx = spawn_port_writer(conn, port)?;
    shared.note_ports.lock().unwrap().insert(port.into(), tx.clone());
    Ok(tx)
}

fn remove_hub_channel(shared: &Shared, id: u16) {
    remove_feed(&mut shared.reg.lock().unwrap(), id);
    let now = shared.now();
    shared.channels.lock().unwrap().remove(id, now);
}

/// When a file was last written.
fn written(path: &std::path::Path) -> Option<std::time::SystemTime> {
    std::fs::metadata(path).and_then(|m| m.modified()).ok()
}

fn read_graph_file(path: &std::path::Path) -> Result<link_channels::GraphFile, String> {
    let text = std::fs::read_to_string(path).map_err(|e| e.to_string())?;
    link_channels::GraphFile::parse(&text)
}

/// Replaces the hub session, saved at `saved`; the registry's switches follow the session's.
fn load_session(shared: &Arc<Shared>, s: link_channels::SessionJson, file: Option<PathBuf>, saved: Option<std::time::SystemTime>) {
    let now = shared.now();
    let switches = {
        let mut ch = shared.channels.lock().unwrap();
        ch.load(s, file, now);
        ch.set_graphs_saved(saved);
        ch.switches()
    };
    for (id, on) in switches {
        let differs = shared.reg.lock().unwrap().feeds.get(&id).map(|f| f.on != on).unwrap_or(false);
        if differs {
            switch_feed_flags(shared, id, Some(on), None);
        }
    }
    sync_notes(shared);
}

const PRESENT_SESSION: &str = "hub-session.json";

/// At start: the session file given, or the present session of the settings folder.
fn load_first_session(shared: &Arc<Shared>, config: &HubConfig) {
    let (path, file) = match (&config.hub_session, &config.session_dir) {
        (Some(p), _) => (Some(p.clone()), Some(p.clone())),
        (None, Some(dir)) => (Some(dir.join(PRESENT_SESSION)), None),
        _ => (None, None),
    };
    let Some(path) = path else { return };
    let Ok(text) = std::fs::read_to_string(&path) else { return };
    match link_channels::SessionJson::parse(&text) {
        Ok(mut s) => {
            // `file` is the hub's own note in its present session, not a member of the
            // format: taken out, so that a session saved later does not carry it.
            let noted = s.extra.remove("file").and_then(|f| f.as_str().map(PathBuf::from));
            let file = file.or(noted);
            load_session(shared, s, file, written(&path))
        }
        Err(e) => eprintln!("link-hub: the hub session {} could not be read: {e}", path.display()),
    }
}

/// Sends what routes held back for their rate when its interval has passed.
fn routes_loop(shared: Arc<Shared>) {
    while shared.running.load(Ordering::SeqCst) {
        let now = shared.now();
        let waiting = shared.channels.lock().unwrap().flush_due(now);
        thread::sleep(Duration::from_millis(if waiting { 1 } else { 4 }));
    }
}

/// Writes `hub/state` ten times a second, its counts four times a second at most, and keeps
/// the present hub session in its file when it changed.
fn hub_state_loop(shared: Arc<Shared>) {
    let mut writer = crate::hub_state::TreeWriter::new();
    let mut tick: u64 = 0;
    let mut counts: BTreeMap<String, Value> = BTreeMap::new();
    let mut revision: u64 = 0;
    while shared.running.load(Ordering::SeqCst) {
        let with_counts = tick % 3 == 0;
        let mut leaves = hub_state_leaves(&shared);
        // Counts: the last told, until it is time to tell them again.
        let fresh: Vec<String> = leaves.keys().filter(|k| k.ends_with("/streams") || k.ends_with("/sounding") || k.contains("/delay/")).cloned().collect();
        for k in fresh {
            if with_counts {
                counts.insert(k.clone(), leaves[&k].clone());
            } else if let Some(v) = counts.get(&k) {
                leaves.insert(k, v.clone());
            }
        }
        counts.retain(|k, _| leaves.contains_key(k));
        let records = writer.diff(&leaves);
        if !records.is_empty() {
            revision += 1;
            let mut reg = shared.reg.lock().unwrap();
            let id = reg.hub_state;
            publish_state(&mut reg, id, revision, records, revision == 1);
        }
        keep_present_session(&shared);
        if tick % 10 == 5 {
            // A port that appeared, or one that closed (Channels.md §8.2).
            sync_notes_with(&shared, true);
        }
        tick += 1;
        thread::sleep(Duration::from_millis(100));
    }
    keep_present_session(&shared);
}

fn keep_present_session(shared: &Shared) {
    let Some(dir) = shared.config.lock().unwrap().session_dir.clone() else { return };
    let text = {
        let mut ch = shared.channels.lock().unwrap();
        if !ch.dirty {
            return;
        }
        ch.dirty = false;
        let mut s = ch.session();
        if let Some(f) = &ch.session_file {
            s.extra.insert("file".into(), serde_json::Value::String(f.display().to_string()));
        }
        s.to_text()
    };
    let _ = std::fs::create_dir_all(&dir);
    let _ = std::fs::write(dir.join(PRESENT_SESSION), text);
}

fn kind_text(k: u8) -> &'static str {
    match k {
        peer_kind::ENGINE => "engine",
        peer_kind::WORKSTATION => "workstation",
        peer_kind::TOOL => "tool",
        _ => "other",
    }
}

/// The tree of `hub/state` now (Channels.md §4), as paths and values. Takes each lock in turn,
/// never both.
fn hub_state_leaves(shared: &Shared) -> BTreeMap<String, Value> {
    use crate::hub_state::segment;
    let mut l = BTreeMap::new();
    let text = |s: &str| Value::Text(s.to_string());
    l.insert("hub/name".into(), text(&shared.name));
    l.insert("hub/id".into(), Value::Text(format!("{:016x}", shared.hub_id)));
    l.insert("hub/version".into(), Value::Text(format!("{MAJOR}.{MINOR}")));
    l.insert("hub/address".into(), Value::Text(shared.address.to_string()));
    {
        let reg = shared.reg.lock().unwrap();
        for p in &reg.known_inputs {
            l.insert(format!("ports/in/{}/open", segment(p)), Value::Bool(reg.inputs.contains_key(p)));
        }
        for p in &reg.known_outputs {
            l.insert(format!("ports/out/{}/open", segment(p)), Value::Bool(reg.outputs.contains_key(p)));
        }
        for p in reg.peers.values() {
            let base = format!("peers/{}", p.id);
            l.insert(format!("{base}/name"), text(&p.name));
            l.insert(format!("{base}/application"), text(&p.application));
            l.insert(format!("{base}/kind"), text(kind_text(p.kind)));
            l.insert(format!("{base}/version"), Value::Text(format!("{}.{}", p.version.0, p.version.1)));
            let address = if p.stream.is_none() && p.address.port() == 0 { "inside the hub".to_string() } else { p.address.to_string() };
            l.insert(format!("{base}/address"), Value::Text(address));
            l.insert(format!("{base}/since"), Value::Int(p.connected_at));
            for (k, v) in &p.about {
                l.insert(format!("{base}/about/{}", segment(k)), text(v));
            }
        }
    }
    let ch = shared.channels.lock().unwrap();
    let summary = ch.summary(shared.now());
    drop(ch);
    for c in &summary.channels {
        let base = if c.owner == 0 { format!("channels/{}", segment(&c.channel)) } else { format!("peers/{}/channels/{}", c.owner, segment(&c.channel)) };
        l.insert(format!("{base}/access"), text(&c.access));
        l.insert(format!("{base}/schema"), text(&c.schema));
        if c.owner != 0 {
            l.insert(format!("{base}/on"), Value::Bool(c.on));
            l.insert(format!("{base}/wanted"), Value::Bool(c.wanted));
            l.insert(format!("{base}/rate"), Value::Int(c.rate as i64));
        }
        l.insert(format!("{base}/streams"), Value::Int(c.streams as i64));
    }
    for r in &summary.routes {
        let base = format!("routes/{}", segment(&r.route.name));
        l.insert(format!("{base}/on"), Value::Bool(r.route.on));
        l.insert(format!("{base}/bound"), Value::Bool(r.bound));
        l.insert(format!("{base}/from"), Value::Text(format!("{}/{}", r.route.from.owner, r.route.from.channel)));
        l.insert(format!("{base}/to"), Value::Text(format!("{}/{}", r.route.to.owner, r.route.to.channel)));
        let lines = |list: &[link_channels::RouteError]| Value::Text(list.iter().map(|e| format!("{}: {}", e.code, e.text)).collect::<Vec<_>>().join("\n"));
        l.insert(format!("{base}/errors"), lines(&r.errors));
        l.insert(format!("{base}/warnings"), lines(&r.warnings));
        l.insert(format!("{base}/revision"), Value::Int(r.graph_revision));
        l.insert(format!("{base}/streams"), Value::Int(r.streams as i64));
    }
    for o in &summary.note_outputs {
        let base = format!("notes/{}", segment(&o.output.name));
        l.insert(format!("{base}/port"), text(&o.output.port));
        l.insert(format!("{base}/mode"), text(if o.output.is_mpe() { "mpe" } else { "plain" }));
        l.insert(format!("{base}/bound"), Value::Bool(o.output.on && o.bound && o.port_open && o.errors.is_empty()));
        l.insert(format!("{base}/errors"), Value::Text(o.errors.iter().map(|e| format!("{}: {}", e.code, e.text)).collect::<Vec<_>>().join("\n")));
        l.insert(format!("{base}/sounding"), Value::Int(o.notes.len() as i64));
        // The keys sounding, each once, in order: they change at a note's begin and end only.
        let mut keys: Vec<u8> = o.notes.iter().map(|n| n.key).collect();
        keys.sort_unstable();
        keys.dedup();
        l.insert(format!("{base}/keys"), Value::Text(keys.iter().map(|k| k.to_string()).collect::<Vec<_>>().join(" ")));
        // A contact to its bytes, in microseconds: the median, 99th percentile and worst of the last notes.
        l.insert(format!("{base}/delay/count"), Value::Int(o.delay.count as i64));
        l.insert(format!("{base}/delay/median"), Value::Int(o.delay.median));
        l.insert(format!("{base}/delay/p99"), Value::Int(o.delay.p99));
        l.insert(format!("{base}/delay/worst"), Value::Int(o.delay.worst));
    }
    if let Some(s) = &summary.session {
        l.insert("hub/session".into(), text(&s.name));
    }
    l.insert("hub/accepts-graphs".into(), Value::Bool(shared.config.lock().unwrap().accept_graphs));
    l
}

/// Publishes records of a state feed of the hub's own to its subscribers.
fn publish_state(reg: &mut Registry, feed_id: u16, revision: u64, records: Vec<Record>, snapshot: bool) {
    let Some(feed) = reg.feeds.get_mut(&feed_id) else { return };
    let publisher = feed.publisher;
    let _ = publisher;
    let store = feed.state.as_mut().unwrap();
    if snapshot {
        store.apply_snapshot(revision, &records);
    } else {
        store.apply_changes(revision, &records);
    }
    feed.messages += records.len() as u64;
    if !feed.on {
        return;
    }
    for i in 0..feed.subs.len() {
        if snapshot {
            send_snapshot(feed, i);
            continue;
        }
        let store = feed.state.as_ref().unwrap();
        let sub = &mut feed.subs[i];
        let part_records = store.changes_for(&records, &mut sub.part);
        if part_records.is_empty() {
            continue;
        }
        let frame = Frame::on_feed(feed_id, sub.seq, Body::Changes { revision, records: part_records });
        sub.seq = sub.seq.wrapping_add(1);
        if !send_out(&sub.tx, &sub.dropped, frame_out(&frame)) {
            feed.dropped += 1;
        }
        feed.frames += 1;
    }
}

fn on_source_state(reg: &mut Registry, peer_id: u32, feed_id: u16, revision: u64, records: Vec<Record>, snapshot: bool) {
    let Some(feed) = reg.feeds.get_mut(&feed_id) else { return };
    if feed.publisher != peer_id || feed.kind != FeedKind::State {
        return;
    }
    let store = feed.state.as_mut().unwrap();
    if snapshot {
        store.apply_snapshot(revision, &records);
    } else {
        store.apply_changes(revision, &records);
    }
    feed.messages += records.len() as u64;
    if !feed.on {
        return;
    }
    for i in 0..feed.subs.len() {
        if snapshot {
            send_snapshot(feed, i);
            continue;
        }
        let store = feed.state.as_ref().unwrap();
        let sub = &mut feed.subs[i];
        let part_records = store.changes_for(&records, &mut sub.part);
        if part_records.is_empty() {
            continue;
        }
        let frame = Frame::on_feed(feed_id, sub.seq, Body::Changes { revision, records: part_records });
        sub.seq = sub.seq.wrapping_add(1);
        if !send_out(&sub.tx, &sub.dropped, frame_out(&frame)) {
            feed.dropped += 1;
        }
        feed.frames += 1;
    }
}

fn answer_client(reg: &Registry, client: u32, feed: u16, number: u32, status: u8, reason: u8, text: &str) {
    answer_with(reg, client, feed, number, status, reason, text, None);
}

#[allow(clippy::too_many_arguments)]
fn answer_with(reg: &Registry, client: u32, feed: u16, number: u32, status: u8, reason: u8, text: &str, value: Option<Value>) {
    if let Some(p) = reg.peers.get(&client) {
        let f = Frame::on_feed(feed, 0, Body::CommandResult(CommandResult { number, status, reason, text: text.into(), value }));
        send_out(&p.tx, &p.dropped, frame_out(&f));
    }
}

/// One command, for the monitor.
#[derive(Clone, Debug, Serialize)]
pub struct CommandLine {
    pub time: i64,
    pub peer: u32,
    pub feed: u16,
    pub node: String,
    pub what: String,
    pub result: String,
    /// From the command to its result, in microseconds.
    pub delay: Option<i64>,
    #[serde(skip)]
    hub_number: u32,
}

fn log_command(reg: &mut Registry, line: CommandLine) {
    if reg.command_log.len() == 64 {
        reg.command_log.pop_front();
    }
    reg.command_log.push_back(line);
}

/// A command from a peer. What it asks of the hub's own state is read with the channels' lock,
/// which is never taken with the registry's.
fn on_peer_command(shared: &Shared, client: u32, feed_id: u16, c: Command) {
    let now = shared.now();
    let number = c.number;
    let accepts = shared.config.lock().unwrap().accept_graphs;
    let asked = on_command(&mut shared.reg.lock().unwrap(), client, feed_id, c, now, accepts);
    let Some(OwnCall { path, node, graph }) = asked else { return };
    let what = if graph.is_some() { "call set-graph" } else { "call graph" };
    let told = {
        let mut channels = shared.channels.lock().unwrap();
        match graph {
            Some(g) => channels.set_route_graph(&node, &g.text, g.replaces, &g.by, now).map(Value::Int),
            None => match channels.route_graph_text(&node) {
                Ok(text) if text.len() <= u16::MAX as usize => Ok(Value::Text(text)),
                other => Err((command_reason::OTHER, other.err().unwrap_or_else(|| "the graph is too long to be told: save it to a file in the hub's window".into()))),
            },
        }
    };
    let mut reg = shared.reg.lock().unwrap();
    let result = match told {
        Ok(value) => {
            answer_with(&reg, client, feed_id, number, command_status::DONE, command_reason::NONE, "", Some(value));
            "done".to_string()
        }
        Err((reason, why)) => {
            answer_client(&reg, client, feed_id, number, command_status::REFUSED, reason, &why);
            format!("refused: {why}")
        }
    };
    log_command(&mut reg, CommandLine { time: now, peer: client, feed: feed_id, node: path, what: what.into(), result, delay: None, hub_number: 0 });
}

/// A call on a route of the hub's own state (Channels.md §4.1): the node's path and name, and
/// what `set-graph` sends; none for `graph`.
struct OwnCall {
    path: String,
    node: String,
    graph: Option<SentGraph>,
}

struct SentGraph {
    text: String,
    /// The revision of the graph it replaces.
    replaces: i64,
    /// The name of the peer that sent it.
    by: String,
}

/// Refuses a command or forwards it to its publisher. A call on a route of the hub's own state
/// (Channels.md §4.1) that may be made is given back: the caller answers it.
fn on_command(reg: &mut Registry, client: u32, feed_id: u16, c: Command, now: i64, accepts_graphs: bool) -> Option<OwnCall> {
    let Some(feed) = reg.feeds.get(&feed_id) else {
        answer_client(reg, client, feed_id, c.number, command_status::REFUSED, command_reason::NO_SUCH_NODE, "no such feed");
        return None;
    };
    let what = match &c.op {
        CommandOp::Set(v) => format!("set {v:?}"),
        CommandOp::Call { action, .. } => format!("call {action}"),
    };
    let node_path = feed.state.as_ref().and_then(|s| s.path(c.node)).unwrap_or_else(|| format!("#{}", c.node));
    let publisher = feed.publisher;
    let refuse = |reason: u8, text: &str| (reason, text.to_string());
    let own = feed.publisher == 0 && feed.name == HUB_STATE;
    let refusal = if feed.kind != FeedKind::State || !feed.takes_commands {
        Some(refuse(command_reason::OTHER, "the feed takes no commands"))
    } else if !feed.on || !feed.commands_on {
        Some(refuse(command_reason::COMMANDS_OFF, "commands are off"))
    } else if !own && !reg.peers.contains_key(&feed.publisher) {
        Some(refuse(command_reason::NO_PUBLISHER, "the feed has no publisher"))
    } else if !feed.state.as_ref().unwrap().nodes.contains_key(&c.node) {
        Some(refuse(command_reason::NO_SUCH_NODE, "no such node"))
    } else {
        let sub = feed.subs.iter().find(|s| s.peer == client);
        match sub {
            Some(s) if feed.state.as_ref().unwrap().in_part(c.node, &s.part) => match &c.op {
                CommandOp::Set(_) if own => Some(refuse(command_reason::READ_ONLY, "hub/state is read-only")),
                CommandOp::Call { action, .. } if own && !feed.state.as_ref().unwrap().nodes[&c.node].actions.contains(action) => Some(refuse(command_reason::NO_SUCH_ACTION, "no such action")),
                CommandOp::Call { action, arguments } if own && action == "set-graph" => {
                    if reg.peers.get(&client).map(|p| p.kind) != Some(peer_kind::TOOL) {
                        Some(refuse(command_reason::OTHER, "only a tool may send a graph"))
                    } else if !accepts_graphs {
                        Some(refuse(command_reason::COMMANDS_OFF, "the hub does not accept graphs from tools: its window has the switch, in the tab Hub"))
                    } else if !matches!(arguments.as_slice(), [Value::Text(_), Value::Int(_)]) {
                        Some(refuse(command_reason::BAD_VALUE, "set-graph takes a graph file and the revision it replaces"))
                    } else {
                        None
                    }
                }
                _ => None,
            },
            _ => Some(refuse(command_reason::NOT_IN_PART, "the node is not in the client's part")),
        }
    };
    if let Some((reason, text)) = refusal {
        log_command(reg, CommandLine { time: now, peer: client, feed: feed_id, node: node_path, what, result: format!("refused: {text}"), delay: None, hub_number: 0 });
        answer_client(reg, client, feed_id, c.number, command_status::REFUSED, reason, &text);
        return None;
    }
    if own {
        let name = node_path.rsplit('/').next().unwrap_or_default().to_string();
        let graph = match c.op {
            CommandOp::Call { action, arguments } if action == "set-graph" => match <[Value; 2]>::try_from(arguments) {
                Ok([Value::Text(text), Value::Int(replaces)]) => Some(SentGraph { text, replaces, by: reg.peers.get(&client).map(|p| p.name.clone()).unwrap_or_default() }),
                _ => None,
            },
            _ => None,
        };
        return Some(OwnCall { path: node_path, node: name, graph });
    }
    let is_set = matches!(c.op, CommandOp::Set(_));
    let key = (client, feed_id, c.node);
    if is_set && reg.in_flight_sets.contains_key(&key) {
        // A set waits for the one in flight; a later one replaces it (Protocol §12).
        if let CommandOp::Set(v) = c.op {
            if let Some((old, _)) = reg.waiting_sets.insert(key, (c.number, v)) {
                answer_client(reg, client, feed_id, old, command_status::REPLACED, command_reason::NONE, "");
            }
        }
        return None;
    }
    forward_command(reg, client, feed_id, publisher, c, node_path, what, now);
    None
}

#[allow(clippy::too_many_arguments)]
fn forward_command(reg: &mut Registry, client: u32, feed_id: u16, publisher: u32, c: Command, node_path: String, what: String, now: i64) {
    let number = reg.next_command;
    reg.next_command = reg.next_command.wrapping_add(1).max(1);
    let is_set = matches!(c.op, CommandOp::Set(_));
    if is_set {
        reg.in_flight_sets.insert((client, feed_id, c.node), number);
    }
    reg.pending.insert(number, Pending { client, client_number: c.number, feed: feed_id, node: c.node, is_set, sent_at: now });
    if let Some(f) = reg.feeds.get_mut(&feed_id) {
        f.commands += 1;
    }
    log_command(reg, CommandLine { time: now, peer: client, feed: feed_id, node: node_path, what, result: "sent".into(), delay: None, hub_number: number });
    let forwarded = Frame::on_feed(feed_id, 0, Body::Command(Command { number, node: c.node, op: c.op }));
    if let Some(p) = reg.peers.get(&publisher) {
        send_out(&p.tx, &p.dropped, frame_out(&forwarded));
    }
}

fn on_command_result(reg: &mut Registry, source: u32, feed_id: u16, r: CommandResult, now: i64) {
    if reg.feeds.get(&feed_id).map(|f| f.publisher != source).unwrap_or(true) {
        return;
    }
    let Some(p) = reg.pending.remove(&r.number) else { return };
    answer_with(reg, p.client, p.feed, p.client_number, r.status, r.reason, &r.text, r.value.clone());
    let result = if r.status == command_status::DONE { "done".to_string() } else { format!("refused ({}): {}", r.reason, r.text) };
    if let Some(line) = reg.command_log.iter_mut().rev().find(|l| l.hub_number == r.number) {
        line.result = result;
        line.delay = Some(now - p.sent_at);
    }
    if p.is_set {
        let key = (p.client, p.feed, p.node);
        reg.in_flight_sets.remove(&key);
        if let Some((number, value)) = reg.waiting_sets.remove(&key) {
            let node_path = reg.feeds.get(&feed_id).and_then(|f| f.state.as_ref()).and_then(|s| s.path(p.node)).unwrap_or_default();
            let what = format!("set {value:?}");
            forward_command(reg, p.client, feed_id, source, Command { number, node: p.node, op: CommandOp::Set(value) }, node_path, what, now);
        }
    }
}

// ---------------------------------------------------------------------------- summary

#[derive(Clone, Debug, Serialize)]
pub struct PortSummary {
    pub name: String,
    pub input: bool,
    pub open: bool,
    pub feed: Option<u16>,
    pub error: Option<String>,
    pub clock: bool,
}

#[derive(Clone, Debug, Serialize)]
pub struct FeedSummary {
    pub id: u16,
    pub name: String,
    pub kind: String,
    pub publisher: u32,
    pub on: bool,
    pub takes_commands: bool,
    pub commands_on: bool,
    pub writable: bool,
    pub subscribers: Vec<u32>,
    pub frames: u64,
    pub messages: u64,
    pub dropped: u64,
    pub commands: u64,
    pub nodes: usize,
    pub revision: u64,
    pub tempo: Option<f64>,
}

#[derive(Clone, Debug, Serialize)]
pub struct PeerSummary {
    pub id: u32,
    pub name: String,
    pub application: String,
    pub role: u8,
    pub address: String,
    /// Its kind: other, engine, workstation, tool.
    pub kind: String,
    /// The version its hello gave, `major.minor`.
    pub version: String,
    /// Its description, in the order it gave.
    pub about: Vec<(String, String)>,
    pub connected_for: f64,
    pub frames_in: u64,
    pub frames_out: u64,
    pub dropped: u64,
    pub queued: usize,
    pub subscriptions: Vec<String>,
    /// From an event's stamp to its frame written to this peer's socket.
    pub hub_delay: Summary,
    pub round_trip: Option<Summary>,
    pub arrival: Option<Summary>,
    pub application_age: Option<Summary>,
    pub offset: Option<i64>,
    pub gaps: Option<u32>,
    pub statistics_age: Option<f64>,
}

#[derive(Clone, Debug, Serialize)]
pub struct MonitorLine {
    pub time: i64,
    pub feed: u16,
    pub outgoing: bool,
    pub text: String,
}

#[derive(Clone, Debug, Serialize)]
pub struct HubSummary {
    pub name: String,
    /// The protocol version it speaks, `major.minor`.
    pub version: String,
    pub id: String,
    pub address: String,
    pub port: u16,
    pub local_only: bool,
    pub discovery: bool,
    pub now: i64,
    pub backend: String,
    pub test_pattern: bool,
    /// Whether it takes graphs that tools send to routes (Channels.md §4.1).
    pub accept_graphs: bool,
    pub ports: Vec<PortSummary>,
    pub feeds: Vec<FeedSummary>,
    pub peers: Vec<PeerSummary>,
    pub monitor: Vec<MonitorLine>,
    pub commands: Vec<CommandLine>,
    /// The Live bridge, when it runs.
    pub live: Option<crate::live::LiveSummary>,
    /// Channel feeds, routes, the watched channel and the hub session.
    pub channels: ChannelsSummary,
}

/// A message as text for the monitor.
pub fn describe(words: [u32; 2]) -> String {
    let w = words[0];
    match w >> 28 {
        2 => {
            let status = ((w >> 16) & 0xF0) as u8;
            let ch = ((w >> 16) & 0xF) + 1;
            let (d1, d2) = ((w >> 8) & 0x7F, w & 0x7F);
            match status {
                0x90 if d2 > 0 => format!("note on  ch{ch} {d1} {d2}"),
                0x90 | 0x80 => format!("note off ch{ch} {d1} {d2}"),
                0xA0 => format!("poly pressure ch{ch} {d1} {d2}"),
                0xB0 => format!("control ch{ch} {d1} {d2}"),
                0xC0 => format!("program ch{ch} {d1}"),
                0xD0 => format!("pressure ch{ch} {d1}"),
                0xE0 => format!("bend ch{ch} {}", (d1 | (d2 << 7)) as i32 - 8192),
                _ => format!("{w:08X}"),
            }
        }
        1 => format!("system {:02X}", (w >> 16) & 0xFF),
        3 => format!("sysex {} bytes", (w >> 16) & 0xF),
        _ => format!("{:08X} {:08X}", words[0], words[1]),
    }
}

fn summary(shared: &Shared, address: SocketAddr, discovery: bool) -> HubSummary {
    let config = shared.config.lock().unwrap().clone();
    let channels = shared.channels.lock().unwrap().summary(shared.now());
    let reg = shared.reg.lock().unwrap();
    let now = shared.now();
    let mut ports = Vec::new();
    for p in &reg.known_inputs {
        let open = reg.inputs.get(p);
        ports.push(PortSummary {
            name: p.clone(),
            input: true,
            open: open.is_some(),
            feed: open.map(|o| o.feed),
            error: reg.port_errors.get(p).cloned(),
            clock: config.clock_port.as_deref() == Some(p),
        });
    }
    for p in &reg.known_outputs {
        let open = reg.outputs.get(p);
        ports.push(PortSummary { name: p.clone(), input: false, open: open.is_some(), feed: open.map(|o| o.feed), error: reg.port_errors.get(p).cloned(), clock: false });
    }
    let follower_feed = reg.follower.as_ref().map(|(_, id, f)| (*id, f.tempo()));
    let feeds = reg
        .feeds
        .values()
        .map(|f| FeedSummary {
            id: f.id,
            name: f.name.clone(),
            kind: format!("{:?}", f.kind).to_lowercase(),
            publisher: f.publisher,
            on: f.on,
            takes_commands: f.takes_commands,
            commands_on: f.commands_on,
            writable: f.writable,
            subscribers: f.subs.iter().map(|s| s.peer).collect(),
            frames: f.frames,
            messages: f.messages,
            dropped: f.dropped,
            commands: f.commands,
            nodes: f.state.as_ref().map(|s| s.len()).unwrap_or(0),
            revision: f.state.as_ref().map(|s| s.revision).unwrap_or(0),
            tempo: follower_feed.filter(|(id, _)| *id == f.id).map(|(_, t)| t),
        })
        .collect();
    let peers = reg
        .peers
        .values()
        .map(|p| {
            let st = p.statistics.as_ref();
            PeerSummary {
                id: p.id,
                name: p.name.clone(),
                application: p.application.clone(),
                role: p.role,
                address: p.address.to_string(),
                kind: kind_text(p.kind).into(),
                version: format!("{}.{}", p.version.0, p.version.1),
                about: p.about.clone(),
                connected_for: (now - p.connected_at) as f64 / 1e6,
                frames_in: p.frames_in,
                frames_out: p.sent.load(Ordering::Relaxed),
                dropped: p.dropped.load(Ordering::Relaxed),
                queued: p.tx.len(),
                subscriptions: p.subscriptions.iter().map(|s| if s.paths.is_empty() { s.pattern.clone() } else { format!("{} [{}]", s.pattern, s.paths.join(", ")) }).collect(),
                hub_delay: p.hub_delay.lock().unwrap().summary(),
                round_trip: st.map(|s| s.round_trip.into()),
                arrival: st.map(|s| s.arrival.into()),
                application_age: st.map(|s| s.application.into()),
                offset: st.map(|s| s.offset),
                gaps: st.map(|s| s.gaps),
                statistics_age: st.map(|_| (now - p.statistics_at) as f64 / 1e6),
            }
        })
        .collect();
    let monitor = reg.monitor.iter().rev().take(64).map(|e| MonitorLine { time: e.time, feed: e.feed, outgoing: e.outgoing, text: describe(e.words) }).collect();
    HubSummary {
        version: format!("{MAJOR}.{MINOR}"),
        name: shared.name.clone(),
        id: format!("{:016x}", shared.hub_id),
        address: address.to_string(),
        port: address.port(),
        local_only: config.local_only,
        discovery,
        now,
        backend: shared.backend.name(),
        test_pattern: shared.test_pattern_on.load(Ordering::SeqCst),
        accept_graphs: config.accept_graphs,
        ports,
        feeds,
        peers,
        monitor,
        commands: reg.command_log.iter().rev().cloned().collect(),
        live: shared.live.lock().unwrap().clone(),
        channels,
    }
}
