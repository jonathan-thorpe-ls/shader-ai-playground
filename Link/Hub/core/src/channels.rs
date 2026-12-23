//! Channel feeds in the hub (Protocol §16, Channels.md): what each owner declared, the demand
//! the hub makes of it, the streams that arrive, the routes that map them into other channels,
//! and the hub session that holds the routes.
//!
//! All of it is behind a lock of its own, which the MIDI path never takes (plan rule 6), and
//! which is never taken while the registry's lock is held, nor the registry's while it is: a
//! frame of streams waits for nothing a MIDI message holds, and the reverse.

use crate::hub::{send_out, Out};
use crate::stats::{SampleRing, Summary};
use crate::ws;
use crossbeam_channel::{Sender, TrySendError};
use link_channels::session::{ChannelSettingJson, SessionJson};
use link_channels::graph::GraphError;
use link_channels::{bind, AssignmentError, Binding, CompiledGraph, FieldSet, GraphFile, GraphJson, HubChannelJson, MidiOut, NoteCounters, NoteEncoder, NoteFields, NoteOutputJson, NoteValues, OutFrame, RouteCounters, RouteError, RouteJson, RouteRun, Schema, SchemaJson, SharedChannel, SoundingNote, StreamTable};
use link_protocol::channel::{end_reason, field_mode, field_type, record_kind, ChannelDescription, Demand, StreamsReader, MAX_RATE};
use link_protocol::{ump, Body, Frame, HEADER_SIZE};
use serde::Serialize;
use std::collections::BTreeMap;
use std::path::PathBuf;
use std::sync::atomic::AtomicU64;
use std::sync::Arc;

/// What a channel feed counts (plan rule 7).
#[derive(Copy, Clone, Debug, Default, Serialize)]
pub struct ChannelCounters {
    #[serde(rename = "framesIn")]
    pub frames_in: u64,
    pub begun: u64,
    pub ended: u64,
    pub sets: u64,
    /// Sets and ends for a stream the hub does not hold.
    pub unknown: u64,
    /// Gaps in the sequence numbers, each of which ended the streams in flight.
    pub gaps: u64,
    /// Frames that arrived while the feed was not wanted.
    #[serde(rename = "notWanted")]
    pub not_wanted: u64,
    #[serde(rename = "framesOut")]
    pub frames_out: u64,
    /// Frames for the owner its queue could not take.
    pub dropped: u64,
}

pub(crate) struct ChannelFeed {
    pub id: u16,
    /// The owner's peer id; 0 for the hub.
    pub owner: u32,
    pub owner_name: String,
    pub channel: String,
    pub description: ChannelDescription,
    pub schema: Schema,
    tx: Option<(Sender<Out>, Arc<AtomicU64>)>,
    pub on: bool,
    /// The most frames of sets a second asked of the owner.
    pub rate: u8,
    /// The demand last sent.
    pub demand: Demand,
    next_in: Option<u32>,
    pub table: StreamTable,
    out_seq: u32,
    pub counters: ChannelCounters,
}

impl ChannelFeed {
    fn readable(&self) -> bool {
        self.description.readable()
    }

    fn writable(&self) -> bool {
        self.description.writable()
    }

    fn send(&mut self, out: &mut OutFrame, stamp: i64) {
        if out.is_empty() {
            return;
        }
        if let Some((tx, dropped)) = &self.tx {
            out.set_header(self.id, self.out_seq);
            self.out_seq = self.out_seq.wrapping_add(1);
            let o = Out { bytes: ws::server_frame(out.bytes().unwrap()), stamp };
            if send_out(tx, dropped, o) {
                self.counters.frames_out += 1;
            } else {
                self.counters.dropped += 1;
            }
        }
        out.clear();
    }
}

struct Run {
    from: u16,
    to: u16,
    run: RouteRun,
    out: OutFrame,
}

struct RouteState {
    json: RouteJson,
    binding: Binding,
    runs: Vec<Run>,
    /// The counts of the runs it had and no longer has, so that its counters never go back.
    retired: RouteCounters,
    /// Changes whenever its JSON or its binding changes: the window asks for its graph when
    /// it sees a revision it has not (plan §5.8).
    revision: u64,
    /// The number that stands for its graph (Channels.md §4.1), worked out with `revision`.
    graph_revision: i64,
    /// When its graph was last changed here, or saved with the session it came from; none for
    /// a route made here and not changed since. What a file of its name is held against
    /// (Graphs.md §2).
    graph_changed: Option<std::time::SystemTime>,
    /// The graphs a tool sent it, and who sent the last (Channels.md §4.1, `set-graph`): the
    /// window tells them from its own edits by the count.
    sent: u32,
    sent_by: String,
}

impl RouteState {
    fn new(json: RouteJson) -> RouteState {
        RouteState { json, binding: Binding::default(), runs: Vec::new(), retired: RouteCounters::default(), revision: 0, graph_revision: 0, graph_changed: None, sent: 0, sent_by: String::new() }
    }

    /// Its graph and the schemas it is checked against: those of the channels it is bound to
    /// (true), or those it was saved with.
    fn graph(&self) -> (GraphJson, Vec<AssignmentError>, Schema, Schema, bool) {
        let (from, to, live) = match self.runs.first() {
            Some(x) => (x.run.from.clone(), x.run.to.clone(), true),
            None => {
                let saved = |j: &SchemaJson| Schema::from_json(j).unwrap_or_else(|| Schema::new("", &[]));
                (saved(&self.json.from.schema), saved(&self.json.to.schema), false)
            }
        };
        let (graph, conversion) = self.json.graph_for(&from, &to);
        (graph, conversion, from, to, live)
    }
}

/// Where a note output's messages go: the writer of an output port, as UMP words (rule 6: a
/// send never waits).
pub(crate) struct NoteSink {
    pub port: String,
    pub tx: Sender<[u32; 2]>,
}

struct OutputState {
    json: NoteOutputJson,
    enc: NoteEncoder,
    /// The hub channel it plays, and where that channel's schema holds what it reads.
    feed: Option<(u16, NoteFields)>,
    sink: Option<NoteSink>,
    errors: Vec<RouteError>,
    /// Why its port is not open, until it is.
    port_problem: Option<String>,
    midi: Vec<MidiOut>,
    /// From each note-on's time (the contact's, as its writer stamped it) to the moment the
    /// hub gives its bytes to the port's writer, in microseconds.
    delay: SampleRing,
}

impl OutputState {
    fn new(json: NoteOutputJson) -> OutputState {
        let enc = NoteEncoder::new(&json, 128);
        OutputState { json, enc, feed: None, sink: None, errors: Vec::new(), port_problem: None, midi: Vec::with_capacity(256), delay: SampleRing::new(512) }
    }

    /// Takes the delay of each note-on about to be sent: what a contact's note waited for.
    fn measure(&mut self, now: i64) {
        if self.sink.is_none() {
            return;
        }
        for m in &self.midi {
            if m.len == 3 && m.bytes[0] & 0xF0 == 0x90 && m.bytes[2] > 0 {
                self.delay.add(now - m.time);
            }
        }
    }

    /// Gives what the encoder wrote to the port's writer.
    fn send(&mut self) {
        for m in self.midi.drain(..) {
            let Some(s) = &self.sink else { continue };
            let b = m.bytes;
            let w = ump::channel_voice(b[0], b[1], if m.len > 2 { b[2] } else { 0 });
            match s.tx.try_send([w, 0]) {
                Ok(()) => {}
                Err(TrySendError::Full(_)) => self.enc.counters.dropped += 1,
                Err(TrySendError::Disconnected(_)) => {
                    self.enc.counters.dropped += 1;
                    self.port_problem = Some(format!("the port '{}' closed", s.port));
                    self.sink = None;
                }
            }
        }
    }
}

/// Whether a route is on and reads and writes hub channels: the routes that can make a cycle.
fn is_hub_to_hub(r: &RouteJson) -> bool {
    r.on && r.from.owner == "hub" && r.to.owner == "hub"
}

/// The cycle a route from `from` to `to` would close with `edges` (routes between hub
/// channels), as `a → b → a`; None when it closes none.
fn cycle_through(edges: &[(&str, &str)], from: &str, to: &str) -> Option<String> {
    // A path from `to` back to `from` closes the cycle; a route from a channel to itself is one.
    let mut path: Vec<&str> = vec![to];
    let mut seen: Vec<&str> = vec![to];
    fn walk<'a>(edges: &[(&'a str, &'a str)], at: &'a str, goal: &str, path: &mut Vec<&'a str>, seen: &mut Vec<&'a str>) -> bool {
        if at == goal {
            return true;
        }
        for &(a, b) in edges {
            if a == at && !seen.contains(&b) {
                seen.push(b);
                path.push(b);
                if walk(edges, b, goal, path, seen) {
                    return true;
                }
                path.pop();
            }
        }
        false
    }
    if !walk(edges, to, from, &mut path, &mut seen) {
        return None;
    }
    let mut text = String::from(from);
    for c in path {
        text.push_str(" → ");
        text.push_str(c);
    }
    Some(text)
}

/// For each route in order, the cycle it closes with the routes between hub channels before
/// it, if any: a session file may hold one that a command would have refused.
fn cycles(routes: &[RouteState]) -> Vec<Option<String>> {
    let mut edges: Vec<(&str, &str)> = Vec::new();
    routes
        .iter()
        .map(|r| {
            if !is_hub_to_hub(&r.json) {
                return None;
            }
            let found = cycle_through(&edges, &r.json.from.channel, &r.json.to.channel);
            if found.is_none() {
                edges.push((r.json.from.channel.as_str(), r.json.to.channel.as_str()));
            }
            found.map(|p| format!("the route closes a cycle of hub channels: {p}"))
        })
        .collect()
}

/// What the window shows of a note output.
#[derive(Clone, Debug, Serialize)]
pub struct NoteOutputSummary {
    pub output: NoteOutputJson,
    pub bound: bool,
    #[serde(rename = "portOpen")]
    pub port_open: bool,
    pub errors: Vec<RouteError>,
    pub notes: Vec<SoundingNote>,
    pub counters: NoteCounters,
    /// From a note-on's time to its bytes given to the port's writer: the last 512.
    pub delay: Summary,
    /// The routes that write the hub channel it plays.
    pub routes: Vec<String>,
}

/// What the window shows of a hub channel of the session.
#[derive(Clone, Debug, Serialize)]
pub struct HubChannelSummary {
    #[serde(rename = "hubChannel")]
    pub hub_channel: HubChannelJson,
    /// Its feed while it exists.
    pub feed: Option<u16>,
    pub problem: Option<String>,
}

/// What the window and `hub/state` show of a channel feed.
#[derive(Clone, Debug, Serialize)]
pub struct ChannelSummary {
    pub id: u16,
    pub owner: u32,
    #[serde(rename = "ownerName")]
    pub owner_name: String,
    pub channel: String,
    pub access: String,
    pub schema: String,
    pub fields: Vec<FieldSummary>,
    #[serde(rename = "mostStreams")]
    pub most_streams: u16,
    pub on: bool,
    pub rate: u8,
    pub wanted: bool,
    /// The fields demanded, by name.
    pub demanded: Vec<String>,
    pub streams: usize,
    pub counters: ChannelCounters,
    /// The routes that read it and that write it, by name.
    #[serde(rename = "readBy")]
    pub read_by: Vec<String>,
    #[serde(rename = "writtenBy")]
    pub written_by: Vec<String>,
}

#[derive(Clone, Debug, Serialize)]
pub struct FieldSummary {
    pub name: String,
    #[serde(rename = "type")]
    pub ty: &'static str,
    pub mode: &'static str,
    /// Its declared range, where it has one (Channels.md §2.1).
    #[serde(skip_serializing_if = "Option::is_none")]
    pub range: Option<[f32; 2]>,
}

/// What the summary carries of a route, ten times a second: not its graph, which the window
/// asks for by `route_graph` when the revision is new (plan §5.8).
#[derive(Clone, Debug, Serialize)]
pub struct RouteSummary {
    /// The route with its graph and its mapping left out.
    pub route: RouteJson,
    pub revision: u64,
    /// `graph`, or `mapping` for a route of the earlier form.
    pub form: &'static str,
    /// The number that stands for its graph (Channels.md §4.1).
    #[serde(rename = "graphRevision")]
    pub graph_revision: i64,
    pub bound: bool,
    pub errors: Vec<RouteError>,
    pub warnings: Vec<RouteError>,
    /// Pairs of feed ids (source, destination) it works between.
    pub pairs: Vec<(u16, u16)>,
    pub streams: usize,
    /// Of its streams, those in their tail.
    #[serde(rename = "inTail")]
    pub in_tail: usize,
    pub counters: RouteCounters,
}

/// A port of a route's graph as checked: its type and the range it carries (Graphs.md §3.3).
#[derive(Clone, Debug, Serialize)]
pub struct GraphPortSummary {
    pub port: String,
    #[serde(rename = "type")]
    pub ty: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub range: Option<[f32; 2]>,
}

/// A route's graph, as the window draws it (`route_graph`): the graph it works (its own, or its
/// mapping turned), the schemas it was checked against, and what checking gave.
#[derive(Clone, Debug, Serialize)]
pub struct RouteGraph {
    pub name: String,
    pub revision: u64,
    pub graph: GraphJson,
    /// The route is of the earlier form: the graph is its mapping turned.
    pub earlier: bool,
    pub from: SchemaJson,
    pub to: SchemaJson,
    /// Whether the schemas are those of the channels bound now, or those the route was saved
    /// with.
    pub live: bool,
    /// Both schemas are known. A route of the earlier form whose schemas are not is shown and
    /// not edited: its graph would lose what cannot be turned yet.
    pub known: bool,
    pub errors: Vec<GraphError>,
    /// What it assumed (Graphs.md §5).
    pub warnings: Vec<GraphError>,
    pub ports: Vec<GraphPortSummary>,
    /// The nodes worked out, in order.
    pub order: Vec<String>,
    pub time: bool,
    pub holds: bool,
    /// How many graphs a tool has sent the route, and who sent the last one.
    pub sent: u32,
    #[serde(rename = "sentBy")]
    pub sent_by: String,
    /// Source fields read and destination fields written, by name.
    pub reads: Vec<String>,
    pub writes: Vec<String>,
}

/// The probe of a route's graph (`watch_graph`): the value at every output port of one stream's
/// row, taken from the row as it is; nothing is worked out for it.
#[derive(Clone, Debug, Serialize)]
pub struct GraphProbe {
    pub route: String,
    pub revision: u64,
    /// The destination stream shown; None when the route has none in flight.
    pub stream: Option<u32>,
    pub age: f32,
    /// Its source has ended: it is in its tail.
    pub ended: bool,
    pub values: Vec<(String, Vec<f32>)>,
}

#[derive(Clone, Debug, Serialize)]
pub struct WatchedStream {
    pub stream: u32,
    pub age: f64,
    pub values: Vec<(String, Vec<f32>)>,
}

#[derive(Clone, Debug, Serialize)]
pub struct WatchSummary {
    pub feed: u16,
    pub streams: Vec<WatchedStream>,
}

#[derive(Clone, Debug, Serialize)]
pub struct SessionSummary {
    pub name: String,
    /// The file it was last opened from or saved to.
    pub file: Option<String>,
    pub errors: usize,
    /// Not among the errors: what routes assumed.
    pub warnings: usize,
}

#[derive(Clone, Debug, Serialize, Default)]
pub struct ChannelsSummary {
    pub channels: Vec<ChannelSummary>,
    pub routes: Vec<RouteSummary>,
    pub watched: Option<WatchSummary>,
    #[serde(rename = "graphProbe")]
    pub graph_probe: Option<GraphProbe>,
    pub session: Option<SessionSummary>,
    #[serde(rename = "hubChannels")]
    pub hub_channels: Vec<HubChannelSummary>,
    #[serde(rename = "noteOutputs")]
    pub note_outputs: Vec<NoteOutputSummary>,
}

pub(crate) struct ChannelHub {
    pub feeds: BTreeMap<u16, ChannelFeed>,
    routes: Vec<RouteState>,
    /// The session's name, its channels' switches and rates, and what this hub does not read
    /// yet (hub channels, note outputs), kept to be written back.
    session: SessionJson,
    pub session_file: Option<PathBuf>,
    /// The present session changed and is not yet written (the state thread writes it).
    pub dirty: bool,
    watched: Option<u16>,
    /// The route whose graph is probed, and the destination stream asked for (the newest when
    /// none).
    watched_graph: Option<(String, Option<u32>)>,
    next_revision: u64,
    next_stream: u32,
    /// Reused for each record's fields.
    changed: FieldSet,
    outputs: Vec<OutputState>,
    /// The feeds made for the session's hub channels, by channel name (the hub makes them).
    pub hub_feeds: BTreeMap<String, u16>,
    /// Frames that routes wrote into hub channels, read before the call that wrote them
    /// returns; and their buffers, kept for reuse (rule 10).
    pending: Vec<(u16, Vec<u8>)>,
    spare: Vec<Vec<u8>>,
    /// Frames into hub channels dropped because they went round more than the depth allows.
    pub too_deep: u64,
}

/// Hands a route's frame to its destination: the owner's queue, or, for a hub channel, the
/// frames read before the call returns.
fn deliver(feeds: &mut BTreeMap<u16, ChannelFeed>, pending: &mut Vec<(u16, Vec<u8>)>, spare: &mut Vec<Vec<u8>>, to: u16, out: &mut OutFrame, now: i64) {
    match feeds.get_mut(&to) {
        Some(d) if d.on && d.owner == 0 => {
            if let Some(b) = out.bytes() {
                let mut v = spare.pop().unwrap_or_default();
                v.clear();
                v.extend_from_slice(&b[HEADER_SIZE..]);
                pending.push((to, v));
            }
            out.clear();
        }
        Some(d) if d.on => d.send(out, now),
        _ => out.clear(),
    }
}

fn access_text(d: &ChannelDescription) -> &'static str {
    match (d.readable(), d.writable()) {
        (true, true) => "rw",
        (true, false) => "r",
        (false, true) => "w",
        _ => "",
    }
}

impl ChannelHub {
    pub fn new() -> ChannelHub {
        ChannelHub {
            feeds: BTreeMap::new(),
            routes: Vec::new(),
            session: SessionJson::default(),
            session_file: None,
            dirty: false,
            watched: None,
            watched_graph: None,
            next_revision: 1,
            next_stream: 1,
            changed: FieldSet::default(),
            outputs: Vec::new(),
            hub_feeds: BTreeMap::new(),
            pending: Vec::new(),
            spare: Vec::new(),
            too_deep: 0,
        }
    }

    // ------------------------------------------------------------------ feeds

    /// The switch and rate a session keeps for a channel.
    pub fn setting(&self, owner: &str, channel: &str) -> (bool, u8) {
        self.session.channel_setting(owner, channel)
    }

    /// A channel feed the registry has just added.
    #[allow(clippy::too_many_arguments)]
    pub fn add(&mut self, id: u16, owner: u32, owner_name: &str, channel: &str, description: ChannelDescription, tx: Option<(Sender<Out>, Arc<AtomicU64>)>, on: bool, rate: u8, now: i64) {
        let schema = Schema::from_description(&description);
        let mut defaults = vec![0.0; schema.width];
        schema.write_defaults(&mut defaults);
        let capacity = if description.streams > 0 { (description.streams as usize).min(256) } else { 16 };
        let feed = ChannelFeed {
            id,
            owner,
            owner_name: owner_name.into(),
            channel: channel.into(),
            description,
            schema,
            tx,
            on,
            rate: rate.clamp(1, MAX_RATE),
            // Never sent: the first demand always goes (Protocol §16.2).
            demand: Demand { wanted: true, rate: 0, mask: vec![0xFF; 32] },
            next_in: None,
            table: StreamTable::new(defaults, capacity),
            out_seq: 0,
            counters: ChannelCounters::default(),
        };
        self.feeds.insert(id, feed);
        self.rebind(now);
    }

    /// A channel feed is gone: its owner left or withdrew it.
    pub fn remove(&mut self, id: u16, now: i64) {
        self.lose_streams(id, now);
        self.feeds.remove(&id);
        if self.watched == Some(id) {
            self.watched = None;
        }
        self.rebind(now);
    }

    /// Every channel feed of a peer that left.
    pub fn peer_left(&mut self, peer: u32, now: i64) {
        let ids: Vec<u16> = self.feeds.values().filter(|f| f.owner == peer && peer != 0).map(|f| f.id).collect();
        for id in &ids {
            self.lose_streams(*id, now);
            self.feeds.remove(id);
            if self.watched == Some(*id) {
                self.watched = None;
            }
        }
        if !ids.is_empty() {
            self.rebind(now);
        }
    }

    /// Ends what was in flight from a feed: in its table, and through each route that reads
    /// it, with the reason source lost (Protocol §16.3).
    fn lose_streams(&mut self, id: u16, now: i64) {
        if let Some(f) = self.feeds.get_mut(&id) {
            f.table.clear();
            f.next_in = None;
        }
        let ChannelHub { feeds, routes, pending, spare, .. } = self;
        for r in routes.iter_mut() {
            for run in r.runs.iter_mut().filter(|x| x.from == id) {
                run.run.end_all(now, end_reason::SOURCE_LOST, &mut run.out);
                deliver(feeds, pending, spare, run.to, &mut run.out, now);
            }
        }
    }

    /// Switches a channel feed. Switched off, it is not wanted, and what it carried ends.
    pub fn set_on(&mut self, id: u16, on: bool, now: i64) {
        let Some(f) = self.feeds.get_mut(&id) else { return };
        if f.on == on {
            return;
        }
        f.on = on;
        let (owner, channel) = (f.owner_name.clone(), f.channel.clone());
        if !on {
            self.lose_streams(id, now);
            // And what the routes wrote into it: its owner ends those itself (Protocol §16.3).
            let ChannelHub { routes, .. } = self;
            for r in routes.iter_mut() {
                for run in r.runs.iter_mut().filter(|x| x.to == id) {
                    run.run.end_all(now, end_reason::SOURCE_LOST, &mut run.out);
                    run.out.clear();
                }
            }
            // And the notes it played (rule 8).
            for o in self.outputs.iter_mut().filter(|o| o.feed.map(|(x, _)| x) == Some(id)) {
                o.enc.end_all(now, &mut o.midi);
            }
        }
        self.keep_setting(&owner, &channel, Some(on), None);
        self.update_demands();
        self.drain(now);
    }

    /// Sets the most frames of sets a second asked of a channel's owner.
    pub fn set_rate(&mut self, id: u16, rate: u8) {
        let Some(f) = self.feeds.get_mut(&id) else { return };
        f.rate = rate.clamp(1, MAX_RATE);
        let (owner, channel, rate) = (f.owner_name.clone(), f.channel.clone(), f.rate);
        self.keep_setting(&owner, &channel, None, Some(rate));
        self.update_demands();
    }

    fn keep_setting(&mut self, owner: &str, channel: &str, on: Option<bool>, rate: Option<u8>) {
        let i = match self.session.channels.iter().position(|c| c.owner == owner && c.channel == channel) {
            Some(i) => i,
            None => {
                self.session.channels.push(ChannelSettingJson { owner: owner.into(), channel: channel.into(), on: true, rate: MAX_RATE });
                self.session.channels.len() - 1
            }
        };
        let c = &mut self.session.channels[i];
        if let Some(on) = on {
            c.on = on;
        }
        if let Some(rate) = rate {
            c.rate = rate;
        }
        if c.on && c.rate >= MAX_RATE {
            self.session.channels.remove(i);
        }
        self.dirty = true;
    }

    /// Watches a channel (every field demanded, its streams in the summary), or none.
    pub fn watch(&mut self, id: Option<u16>) {
        self.watched = id.filter(|i| self.feeds.contains_key(i));
        self.update_demands();
    }

    /// Sends each owner the demand of its channel when it changed.
    fn update_demands(&mut self) {
        let mut asked: BTreeMap<u16, FieldSet> = BTreeMap::new();
        for r in &self.routes {
            for run in &r.runs {
                asked.entry(run.from).or_default().union(&run.run.reads());
            }
        }
        for f in self.feeds.values_mut() {
            if f.owner == 0 || !f.readable() {
                continue;
            }
            let n = f.schema.fields.len();
            let mut set = asked.get(&f.id).copied();
            if self.watched == Some(f.id) {
                set = Some(FieldSet::all(n));
            }
            let d = match set {
                Some(s) if f.on => Demand { wanted: true, rate: f.rate, mask: Demand::mask_of(n, |i| s.contains(i)) },
                _ => Demand { wanted: false, rate: f.rate, mask: Vec::new() },
            };
            if d != f.demand {
                if !d.wanted && f.demand.wanted {
                    // Nothing more comes: what was in flight is forgotten.
                    f.table.clear();
                }
                f.demand = d.clone();
                if let Some((tx, dropped)) = &f.tx {
                    send_out(tx, dropped, crate::hub::frame_out(&Frame::on_feed(f.id, 0, Body::Demand(d))));
                }
            }
        }
    }

    // ------------------------------------------------------------------ streams

    /// A streams frame from a peer, or from the hub itself for a channel of its own (peer 0).
    /// Its records go into the feed's table and through every route that reads it; each
    /// route's frame is queued for its destination's owner before this returns, and what
    /// routes wrote into hub channels is read too, with the note outputs that play them.
    pub fn on_streams(&mut self, peer: u32, id: u16, sequence: u32, body: &[u8], now: i64) {
        self.ingest(peer, id, sequence, body, now);
        self.drain(now);
    }

    /// Reads the frames routes wrote into hub channels, and those that reading them writes,
    /// to a depth of eight: deeper is a cycle the routes should not have made, and is counted.
    fn drain(&mut self, now: i64) {
        let mut depth = 0;
        while !self.pending.is_empty() {
            let mut work = std::mem::take(&mut self.pending);
            if depth >= 8 {
                self.too_deep += work.len() as u64;
            } else {
                for (id, body) in work.iter() {
                    let seq = match self.feeds.get_mut(id) {
                        Some(f) => {
                            let s = f.out_seq;
                            f.out_seq = f.out_seq.wrapping_add(1);
                            s
                        }
                        None => continue,
                    };
                    self.ingest(0, *id, seq, body, now);
                }
            }
            for (_, b) in work.drain(..) {
                self.spare.push(b);
            }
            if self.pending.is_empty() {
                // Keep the allocation of the list for the next time.
                self.pending = work;
            }
            depth += 1;
        }
        self.send_notes(now);
    }

    fn send_notes(&mut self, now: i64) {
        for o in self.outputs.iter_mut() {
            if !o.midi.is_empty() {
                o.measure(now);
                o.send();
            }
        }
    }

    fn ingest(&mut self, peer: u32, id: u16, sequence: u32, body: &[u8], now: i64) {
        let gap = {
            let Some(f) = self.feeds.get_mut(&id) else { return };
            if f.owner != peer || !f.readable() {
                return;
            }
            f.counters.frames_in += 1;
            let gap = f.next_in.map(|n| n != sequence).unwrap_or(false);
            f.next_in = Some(sequence.wrapping_add(1));
            gap
        };
        if gap {
            self.feeds.get_mut(&id).unwrap().counters.gaps += 1;
            self.lose_streams(id, now);
            self.feeds.get_mut(&id).unwrap().next_in = Some(sequence.wrapping_add(1));
        }
        let ChannelHub { feeds, routes, next_stream, changed, outputs, pending, spare, .. } = self;
        let Some(f) = feeds.get_mut(&id) else { return };
        if !f.on || (peer != 0 && !f.demand.wanted) {
            f.counters.not_wanted += 1;
            return;
        }
        let Ok((base, reader)) = StreamsReader::new(body) else { return };
        let plays = f.owner == 0 && outputs.iter().any(|o| o.feed.map(|(x, _)| x) == Some(id) && o.json.on && o.sink.is_some());
        for rec in reader {
            let time = base + rec.offset as i64;
            let slot = match rec.kind {
                record_kind::BEGIN => {
                    if f.table.get(rec.stream).is_some() {
                        // A begin for a number held ends the stream it held (Protocol §16.3).
                        let row = f.table.slot(f.table.get(rec.stream).unwrap()).values.as_slice();
                        for r in routes.iter_mut() {
                            for run in r.runs.iter_mut().filter(|x| x.from == id) {
                                run.run.on_end(rec.stream, time, row, end_reason::RESET, &mut run.out);
                            }
                        }
                        if plays {
                            for o in outputs.iter_mut().filter(|o| o.feed.map(|(x, _)| x) == Some(id) && o.json.on) {
                                o.enc.end(rec.stream, Some(0.0), time, &mut o.midi);
                            }
                        }
                        f.table.end(rec.stream);
                    }
                    f.counters.begun += 1;
                    f.table.begin(rec.stream, time)
                }
                _ => match f.table.get(rec.stream) {
                    Some(s) => s,
                    None => {
                        f.counters.unknown += 1;
                        continue;
                    }
                },
            };
            *changed = FieldSet::default();
            {
                let s = f.table.slot_mut(slot);
                s.last = time;
                for fr in rec.fields() {
                    let Some(field) = f.schema.fields.get(fr.index as usize) else { continue };
                    if fr.len() != field.width {
                        continue;
                    }
                    fr.copy_to(&mut s.values[field.offset..field.offset + field.width]);
                    changed.insert(fr.index as usize);
                }
            }
            let row = f.table.slot(slot).values.as_slice();
            for r in routes.iter_mut() {
                for run in r.runs.iter_mut().filter(|x| x.from == id) {
                    match rec.kind {
                        record_kind::BEGIN => run.run.on_begin(rec.stream, time, row, next_stream, &mut run.out),
                        record_kind::SET => run.run.on_set(rec.stream, time, row, changed, &mut run.out),
                        _ => run.run.on_end(rec.stream, time, row, rec.reason, &mut run.out),
                    }
                }
            }
            if plays {
                for o in outputs.iter_mut() {
                    let Some((feed, nf)) = o.feed else { continue };
                    // An output with no port plays nothing: what it would play is not begun.
                    if feed != id || !o.json.on || o.sink.is_none() {
                        continue;
                    }
                    match rec.kind {
                        record_kind::BEGIN => {
                            let v = NoteValues::read(&nf, row, nf.velocity.map(|(i, _)| changed.contains(i)).unwrap_or(false));
                            o.enc.begin(rec.stream, &v, time, &mut o.midi);
                        }
                        record_kind::SET => {
                            let v = NoteValues::read(&nf, row, false);
                            o.enc.change(rec.stream, &v, time, &mut o.midi);
                        }
                        _ => {
                            let release = nf.release.filter(|(i, _)| changed.contains(*i)).map(|(_, off)| row[off]);
                            o.enc.end(rec.stream, release, time, &mut o.midi);
                        }
                    }
                }
            }
            match rec.kind {
                record_kind::SET => f.counters.sets += 1,
                record_kind::END => {
                    f.counters.ended += 1;
                    f.table.end(rec.stream);
                }
                _ => {}
            }
        }
        for r in routes.iter_mut() {
            for run in r.runs.iter_mut().filter(|x| x.from == id && !x.out.is_empty()) {
                deliver(feeds, pending, spare, run.to, &mut run.out, now);
            }
        }
    }

    /// Ticks the routes whose graph is of time and that have streams in flight, at each one's
    /// tick, and sends the sets that routes held back for their rate when their interval has
    /// passed. True when some still wait or tick.
    pub fn flush_due(&mut self, now: i64) -> bool {
        let mut waiting = false;
        {
            let ChannelHub { feeds, routes, pending, spare, outputs, .. } = self;
            for r in routes.iter_mut() {
                for run in r.runs.iter_mut() {
                    // A graph of time with streams in flight, at its tick (Graphs.md §6.3).
                    if run.run.tick_due(now) {
                        run.run.on_tick(now, &mut run.out);
                    }
                    if run.run.has_held() {
                        run.run.flush_due(now, &mut run.out);
                    }
                    if !run.out.is_empty() {
                        deliver(feeds, pending, spare, run.to, &mut run.out, now);
                    }
                    waiting |= run.run.has_held() || run.run.ticking();
                }
            }
            // Note-offs held back by a least length.
            for o in outputs.iter_mut() {
                if o.enc.has_held() {
                    o.enc.flush_due(now, &mut o.midi);
                    waiting |= o.enc.has_held();
                }
            }
        }
        self.drain(now);
        waiting
    }

    // ------------------------------------------------------------------ note outputs

    /// Binds each note output to its hub channel, and tells what it lacks (Channels.md §8.2).
    fn bind_outputs(&mut self, now: i64) {
        let ChannelHub { feeds, outputs, hub_feeds, session, .. } = self;
        for o in outputs.iter_mut() {
            o.errors.clear();
            let declared = session.hub_channels.iter().find(|h| h.channel == o.json.channel);
            let found = match (declared, hub_feeds.get(&o.json.channel).and_then(|id| feeds.get(id))) {
                (None, _) => Err(RouteError { code: "missing-hub-channel", text: format!("the session has no hub channel '{}'", o.json.channel) }),
                (Some(h), None) => Err(RouteError {
                    code: "missing-hub-channel",
                    text: match h.schema() {
                        Err(e) => format!("hub channel '{}': {e}", o.json.channel),
                        Ok(_) => format!("hub channel '{}' is not made yet", o.json.channel),
                    },
                }),
                (Some(_), Some(f)) => NoteFields::of(&f.schema).map(|nf| (f.id, nf)).map_err(|e| RouteError { code: "incompatible", text: e }),
            };
            let bound = match found {
                Ok(b) => Some(b),
                Err(e) => {
                    o.errors.push(e);
                    None
                }
            };
            if o.feed.map(|(id, _)| id) != bound.map(|(id, _)| id) {
                o.enc.end_all(now, &mut o.midi);
            }
            o.feed = bound;
            if o.json.port.trim().is_empty() {
                o.errors.push(RouteError { code: "missing-port", text: "no port is chosen".into() });
            } else if o.sink.is_none() {
                let why = o.port_problem.clone().unwrap_or_else(|| "not open yet".into());
                o.errors.push(RouteError { code: "missing-port", text: format!("'{}': {why}", o.json.port) });
            }
            o.send();
        }
    }

    /// Makes a note output, or changes the one of its name: a change ends what it sounds.
    pub fn set_note_output(&mut self, json: NoteOutputJson, now: i64) -> Result<(), String> {
        if json.name.trim().is_empty() {
            return Err("a note output needs a name".into());
        }
        match self.outputs.iter().position(|o| o.json.name == json.name) {
            Some(i) => {
                let o = &mut self.outputs[i];
                if o.json != json {
                    o.enc.configure(&json, now, &mut o.midi);
                    o.send();
                    if o.json.port != json.port {
                        o.sink = None;
                        o.port_problem = None;
                    }
                    o.json = json;
                }
            }
            None => self.outputs.push(OutputState::new(json)),
        }
        self.dirty = true;
        self.bind_outputs(now);
        Ok(())
    }

    pub fn remove_note_output(&mut self, name: &str, now: i64) -> bool {
        let Some(i) = self.outputs.iter().position(|o| o.json.name == name) else { return false };
        let mut o = self.outputs.remove(i);
        o.enc.end_all(now, &mut o.midi);
        o.send();
        self.dirty = true;
        true
    }

    /// Ends every note of an output (rule 8), or of all of them.
    pub fn note_panic(&mut self, name: Option<&str>, now: i64) {
        for o in self.outputs.iter_mut().filter(|o| name.map(|n| n == o.json.name).unwrap_or(true)) {
            o.enc.end_all(now, &mut o.midi);
            o.send();
        }
    }

    /// Plays key 60 at velocity 0.8 for half a second.
    pub fn note_test(&mut self, name: &str, now: i64) -> Result<(), String> {
        let o = self.outputs.iter_mut().find(|o| o.json.name == name).ok_or_else(|| format!("no note output named '{name}'"))?;
        if o.sink.is_none() {
            return Err(format!("the port of '{name}' is not open"));
        }
        const TEST: u32 = u32::MAX;
        o.enc.begin(TEST, &NoteValues { pitch: 60.0, velocity: Some(0.8), ..Default::default() }, now, &mut o.midi);
        o.enc.end_after(TEST, now + 500_000, 0.5);
        o.send();
        Ok(())
    }

    /// Makes a hub channel of the session, or changes the one of its name. The hub makes its
    /// feed (`sync_notes`).
    pub fn set_hub_channel(&mut self, json: HubChannelJson) -> Result<(), String> {
        if json.channel.trim().is_empty() {
            return Err("a hub channel needs a name".into());
        }
        json.schema()?;
        match self.session.hub_channels.iter_mut().find(|h| h.channel == json.channel) {
            Some(h) => *h = json,
            None => self.session.hub_channels.push(json),
        }
        self.dirty = true;
        Ok(())
    }

    pub fn remove_hub_channel(&mut self, channel: &str) -> bool {
        let n = self.session.hub_channels.len();
        self.session.hub_channels.retain(|h| h.channel != channel);
        self.dirty = true;
        n != self.session.hub_channels.len()
    }

    /// The hub channels the session holds, with their schemas or why they have none.
    pub fn wanted_hub_channels(&self) -> Vec<(String, Result<Schema, String>, u16)> {
        self.session.hub_channels.iter().map(|h| (h.channel.clone(), h.schema(), h.streams)).collect()
    }

    /// The ports outputs want and do not have: (output, port).
    pub fn wanted_ports(&self) -> Vec<(String, String)> {
        self.outputs
            .iter()
            .filter(|o| o.json.on && !o.json.port.trim().is_empty() && o.sink.as_ref().map(|s| s.port != o.json.port).unwrap_or(true))
            .map(|o| (o.json.name.clone(), o.json.port.clone()))
            .collect()
    }

    /// The ports outputs hold open.
    pub fn used_ports(&self) -> Vec<String> {
        self.outputs.iter().filter_map(|o| o.sink.as_ref().map(|s| s.port.clone())).collect()
    }

    /// Binds the outputs again: their errors follow their ports.
    pub fn refresh_outputs(&mut self, now: i64) {
        self.bind_outputs(now);
    }

    /// Gives an output the writer of its port, or why it has none.
    pub fn attach_port(&mut self, output: &str, port: &str, result: Result<Sender<[u32; 2]>, String>, now: i64) {
        if let Some(o) = self.outputs.iter_mut().find(|o| o.json.name == output && o.json.port == port) {
            match result {
                Ok(tx) => {
                    o.sink = Some(NoteSink { port: port.into(), tx });
                    o.port_problem = None;
                }
                Err(e) => {
                    o.sink = None;
                    o.port_problem = Some(e);
                }
            }
        }
        self.bind_outputs(now);
    }

    // ------------------------------------------------------------------ routes

    fn shared(&self) -> Vec<SharedChannel> {
        self.feeds
            .values()
            .map(|f| SharedChannel { owner: f.owner_name.clone(), channel: f.channel.clone(), readable: f.readable(), writable: f.writable(), schema: f.schema.clone(), feed: f.id })
            .collect()
    }

    /// Binds every route again to the channels there are now: pairs that went end their
    /// streams, new pairs begin.
    fn rebind(&mut self, now: i64) {
        let shared = self.shared();
        let cycles = cycles(&self.routes);
        let ChannelHub { feeds, routes, dirty, pending, spare, .. } = self;
        for (r, cycle) in routes.iter_mut().zip(cycles) {
            let mut b = bind(&r.json, &shared);
            if let Some(text) = cycle {
                // It closes a cycle of hub channels with the routes before it: unbound.
                b.pairs.clear();
                b.errors.push(RouteError { code: "cycle", text });
            }
            let mut kept = Vec::with_capacity(b.pairs.len());
            for mut run in r.runs.drain(..) {
                let same_schemas = feeds.get(&run.from).map(|f| f.schema == run.run.from).unwrap_or(false) && feeds.get(&run.to).map(|f| f.schema == run.run.to).unwrap_or(false);
                if b.pairs.contains(&(run.from, run.to)) && same_schemas {
                    kept.push(run);
                } else {
                    let reason = if feeds.contains_key(&run.from) { end_reason::RESET } else { end_reason::SOURCE_LOST };
                    run.run.end_all(now, reason, &mut run.out);
                    deliver(feeds, pending, spare, run.to, &mut run.out, now);
                    r.retired.add(&run.run.counters);
                }
            }
            for &(from, to) in &b.pairs {
                if kept.iter().any(|k| k.from == from && k.to == to) {
                    continue;
                }
                let (Some(s), Some(d)) = (feeds.get(&from), feeds.get(&to)) else { continue };
                kept.push(Run { from, to, run: RouteRun::new(&r.json, s.schema.clone(), d.schema.clone()), out: OutFrame::new() });
            }
            // An end made with no schema (a route made by command) takes the schema of the
            // channel it bound to, so that it can be read and edited while that client is
            // absent (Channels.md §6). A schema it was saved with is kept as it was: the
            // errors of a changed channel are told against it.
            // Each end on its own, so that a route whose other end is missing shows the
            // schema of the end that is there.
            let mut filled = false;
            for end in [&mut r.json.from, &mut r.json.to] {
                // Nor is a text that could not be read: it is kept, with its error.
                if !(end.schema.name.is_empty() && end.schema.fields.is_empty()) || end.schema.problem().is_some() {
                    continue;
                }
                let found = shared.iter().find(|c| c.channel == end.channel && (end.owner == "*" || c.owner == end.owner));
                if let Some(c) = found {
                    end.schema = c.schema.to_json();
                    *dirty = true;
                    filled = true;
                }
            }
            r.runs = kept;
            if r.binding.pairs != b.pairs || r.binding.errors != b.errors || r.binding.warnings != b.warnings || filled {
                // Seen anew: given a new revision below.
                r.revision = 0;
            }
            r.binding = b;
        }
        for r in self.routes.iter_mut().filter(|r| r.revision == 0) {
            r.revision = self.next_revision;
            self.next_revision += 1;
            r.graph_revision = r.graph().0.revision();
        }
        self.update_demands();
        self.bind_outputs(now);
        self.drain(now);
    }

    fn end_route(&mut self, i: usize, reason: u8, now: i64) {
        let ChannelHub { feeds, routes, pending, spare, .. } = self;
        for run in routes[i].runs.iter_mut() {
            run.run.end_all(now, reason, &mut run.out);
            deliver(feeds, pending, spare, run.to, &mut run.out, now);
        }
        let RouteState { runs, retired, .. } = &mut routes[i];
        for run in runs.drain(..) {
            retired.add(&run.run.counters);
        }
    }

    /// Makes a route, or changes the one of its name. A change of its ends ends its streams
    /// with reset; a change of its mapping applies to the next sets (plan §5.4). A route
    /// between hub channels that would close a cycle of them is refused (Channels.md §6).
    pub fn set_route(&mut self, json: RouteJson, now: i64) -> Result<(), String> {
        if json.name.trim().is_empty() {
            return Err("a route needs a name".into());
        }
        if is_hub_to_hub(&json) {
            let others: Vec<(&str, &str)> = self.routes.iter().filter(|r| r.json.name != json.name && is_hub_to_hub(&r.json)).map(|r| (r.json.from.channel.as_str(), r.json.to.channel.as_str())).collect();
            if let Some(path) = cycle_through(&others, &json.from.channel, &json.to.channel) {
                return Err(format!("cycle: the route would close a cycle of hub channels: {path}"));
            }
        }
        let mut json = json;
        match self.routes.iter().position(|r| r.json.name == json.name) {
            Some(i) => {
                let old = &self.routes[i].json;
                // A route sent with neither a graph nor a mapping keeps those it has: the summary
                // carries neither, and a switch or a setting is sent from it (plan §5.8).
                if json.graph.is_none() && json.mapping.is_none() {
                    json.graph = old.graph.clone();
                    json.mapping = old.mapping.clone();
                }
                // Its nodes moved is no change: the revision leaves their places out.
                let graph = |r: &RouteJson| r.graph.as_ref().map(|g| g.revision());
                if graph(old) != graph(&json) || old.mapping != json.mapping {
                    self.routes[i].graph_changed = Some(std::time::SystemTime::now());
                }
                let old = &self.routes[i].json;
                let same_ends = old.on == json.on && old.from.owner == json.from.owner && old.from.channel == json.from.channel && old.to.owner == json.to.owner && old.to.channel == json.to.channel;
                if same_ends {
                    for run in self.routes[i].runs.iter_mut() {
                        run.run.set_mapping(&json);
                    }
                } else {
                    self.end_route(i, end_reason::RESET, now);
                }
                self.routes[i].json = json;
                self.routes[i].revision = 0;
            }
            None => self.routes.push(RouteState::new(json)),
        }
        self.dirty = true;
        self.rebind(now);
        Ok(())
    }

    pub fn remove_route(&mut self, name: &str, now: i64) -> bool {
        let Some(i) = self.routes.iter().position(|r| r.json.name == name) else { return false };
        self.end_route(i, end_reason::RESET, now);
        self.routes.remove(i);
        self.dirty = true;
        self.update_demands();
        self.drain(now);
        true
    }

    /// Says when the graphs of the session just loaded were saved.
    pub fn set_graphs_saved(&mut self, at: Option<std::time::SystemTime>) {
        for r in self.routes.iter_mut() {
            r.graph_changed = at;
        }
    }

    /// Each route's name, the number that stands for its graph, and when that last changed.
    pub fn graph_times(&self) -> Vec<(String, i64, Option<std::time::SystemTime>)> {
        self.routes.iter().map(|r| (r.json.name.clone(), r.graph_revision, r.graph_changed)).collect()
    }

    pub fn rename_route(&mut self, from: &str, to: &str) -> Result<(), String> {
        if to.trim().is_empty() || self.routes.iter().any(|r| r.json.name == to) {
            return Err(format!("a route named '{to}' exists"));
        }
        let Some(r) = self.routes.iter_mut().find(|r| r.json.name == from) else { return Err(format!("no route named '{from}'")) };
        r.json.name = to.into();
        r.revision = self.next_revision;
        self.next_revision += 1;
        if let Some((w, _)) = self.watched_graph.as_mut().filter(|(w, _)| w == from) {
            *w = to.into();
        }
        self.dirty = true;
        Ok(())
    }

    // ------------------------------------------------------------------ the session

    /// The present session as a file holds it.
    /// Routes are written in the later form where their schemas are known (Graphs.md §9), so
    /// the file is of version 2.
    pub fn session(&self) -> SessionJson {
        let mut s = self.session.clone();
        s.routes = self.routes.iter().map(|r| r.json.in_later_form()).collect();
        s.version = 2;
        s.note_outputs = self.outputs.iter().map(|o| o.json.clone()).collect();
        s
    }

    /// Replaces the session: what the old one carried ends (rule 8), the new one binds as far
    /// as it can.
    pub fn load(&mut self, mut s: SessionJson, file: Option<PathBuf>, now: i64) {
        for i in 0..self.routes.len() {
            self.end_route(i, end_reason::RESET, now);
        }
        let routes = std::mem::take(&mut s.routes);
        let mut seen: Vec<String> = Vec::new();
        self.routes = routes
            .into_iter()
            .filter(|r| {
                // Two routes of one name: the first is kept.
                let fresh = !seen.contains(&r.name);
                seen.push(r.name.clone());
                fresh
            })
            .map(|json| RouteState::new(json))
            .collect();
        // What the outputs of the old session sounded ends (rule 8).
        for o in self.outputs.iter_mut() {
            o.enc.end_all(now, &mut o.midi);
            o.send();
        }
        let mut seen: Vec<String> = Vec::new();
        self.outputs = std::mem::take(&mut s.note_outputs)
            .into_iter()
            .filter(|o| {
                let fresh = !seen.contains(&o.name);
                seen.push(o.name.clone());
                fresh
            })
            .map(OutputState::new)
            .collect();
        if s.name.is_empty() {
            s.name = "Untitled".into();
        }
        self.session = s;
        self.session_file = file;
        for f in self.feeds.values_mut() {
            let (on, rate) = self.session.channel_setting(&f.owner_name, &f.channel);
            f.rate = rate.clamp(1, MAX_RATE);
            f.on = on;
        }
        self.dirty = true;
        self.rebind(now);
    }

    pub fn set_session_name(&mut self, name: &str) {
        self.session.name = name.into();
        self.dirty = true;
    }

    /// The switch of every channel feed, as the session says: for the registry's flags.
    pub fn switches(&self) -> Vec<(u16, bool)> {
        self.feeds.values().map(|f| (f.id, f.on)).collect()
    }

    // ------------------------------------------------------------------ graphs

    /// The graph of the route a node of `hub/state` stands for, as the text of a graph file with
    /// its revision (Channels.md §4.1); or why it cannot be told.
    pub fn route_graph_text(&self, node: &str) -> Result<String, String> {
        let r = self.routes.iter().find(|r| crate::hub_state::segment(&r.json.name) == node).ok_or("the route is gone")?;
        let (graph, _, from, to, _) = r.graph();
        if from.name.is_empty() || to.name.is_empty() {
            return Err("the route's schemas are not known yet: connect its clients once".into());
        }
        let revision = graph.revision();
        let file = GraphFile { format: link_channels::graph::FILE_FORMAT.into(), version: 1, name: r.json.name.clone(), from: from.to_json(), to: to.to_json(), graph };
        let mut j = serde_json::to_value(&file).map_err(|e| e.to_string())?;
        j["revision"] = revision.into();
        Ok(j.to_string())
    }

    /// Puts a graph a tool sent in the route a node of `hub/state` stands for (Channels.md §4.1,
    /// `set-graph`), and gives the route's revision then; or the reason it is refused, with its
    /// text. `expected` is the revision of the graph the sender means to replace.
    pub fn set_route_graph(&mut self, node: &str, text: &str, expected: i64, by: &str, now: i64) -> Result<i64, (u8, String)> {
        use link_protocol::command_reason::{BAD_VALUE, OTHER};
        let no = |text: &str| (OTHER, text.to_string());
        let i = self.routes.iter().position(|r| crate::hub_state::segment(&r.json.name) == node).ok_or_else(|| no("the route is gone"))?;
        let file = GraphFile::parse(text).map_err(|e| (BAD_VALUE, format!("the graph cannot be read: {e}")))?;
        let (old, _, from, to, _) = self.routes[i].graph();
        if from.name.is_empty() || to.name.is_empty() {
            return Err(no("the route's schemas are not known yet: connect its clients once"));
        }
        if old.revision() != expected {
            return Err(no("the route's graph was changed in the hub meanwhile: get it first"));
        }
        let mut json = self.routes[i].json.clone();
        // A route of the earlier form keeps its manner of work: at each record, when its graph is
        // of time. A route that does not tick begins to with its first node of time (Graphs.md §6.3).
        if json.earlier_form() && CompiledGraph::compile(&old, &from, &to).time {
            json.tick = 0;
        }
        if json.tick == 0 && file.graph.has_time_node() && !old.has_time_node() {
            json.tick = 100;
        }
        let c = CompiledGraph::compile(&file.graph, &from, &to);
        if let Some(e) = c.errors.first() {
            return Err((OTHER, format!("the graph has {} here: {} {}", if c.errors.len() == 1 { "an error".into() } else { format!("{} errors", c.errors.len()) }, e.code, e.line())));
        }
        if c.holds && json.tick == 0 {
            return Err(no(link_channels::session::HOLDS_WITHOUT_TICK));
        }
        json.graph = Some(file.graph);
        json.mapping = None;
        self.set_route(json, now).map_err(|e| (OTHER, e))?;
        let r = &mut self.routes[i];
        r.sent += 1;
        r.sent_by = by.into();
        Ok(r.graph().0.revision())
    }

    /// A route's graph as the window draws it: checked against the channels it is bound to
    /// now, or the schemas it was saved with while it is not bound.
    pub fn route_graph(&self, name: &str) -> Option<RouteGraph> {
        let r = self.routes.iter().find(|r| r.json.name == name)?;
        let (graph, conversion, from, to, live) = r.graph();
        let c = CompiledGraph::compile(&graph, &from, &to);
        let mut errors = c.errors.clone();
        for e in conversion {
            errors.push(GraphError { node: Some("destination".into()), port: Some(e.to.clone()), code: e.code, text: e.text.clone() });
        }
        if c.holds && r.json.effective_tick() == 0 {
            errors.push(GraphError { node: None, port: None, code: "invalid", text: link_channels::session::HOLDS_WITHOUT_TICK.into() });
        }
        // An end whose schema is not known yet tells nothing: what is checked against it waits.
        let unknown = |ty: &str, schema: &Schema| schema.fields.is_empty() && graph.nodes.iter().any(|n| n.ty == ty);
        let (from_unknown, to_unknown) = (unknown("source", &from), unknown("destination", &to));
        let ends: Vec<String> = graph.nodes.iter().filter(|n| (from_unknown && n.ty == "source") || (to_unknown && n.ty == "destination")).map(|n| n.id.clone()).collect();
        if !live && (from_unknown || to_unknown) {
            errors.retain(|e| e.node.as_ref().map(|n| !ends.contains(n)).unwrap_or(true));
        }
        Some(RouteGraph {
            known: !(from_unknown || to_unknown),
            name: r.json.name.clone(),
            revision: r.revision,
            earlier: r.json.earlier_form(),
            from: from.to_json(),
            to: to.to_json(),
            live,
            errors,
            warnings: c.warnings.clone(),
            ports: c.ports.iter().map(|p| GraphPortSummary { port: p.name.clone(), ty: p.ty.clone(), range: p.range.map(|(a, b)| [a, b]) }).collect(),
            order: c.order.clone(),
            time: c.time,
            holds: c.holds,
            sent: r.sent,
            sent_by: r.sent_by.clone(),
            reads: c.reads.iter().filter_map(|i| from.fields.get(i)).map(|f| f.name.clone()).collect(),
            writes: c.writes.iter().filter_map(|i| to.fields.get(i)).map(|f| f.name.clone()).collect(),
            graph,
        })
    }

    /// Probes a route's graph, one stream of it (the newest when none is named), or none.
    pub fn watch_graph(&mut self, route: Option<String>, stream: Option<u32>) {
        self.watched_graph = route.map(|r| (r, stream));
    }

    fn graph_probe(&self) -> Option<GraphProbe> {
        let (name, stream) = self.watched_graph.as_ref()?;
        let r = self.routes.iter().find(|r| &r.json.name == name)?;
        let found = r.runs.iter().find_map(|x| x.run.probe(*stream).map(|p| (x, p)));
        let Some((run, (dest, age, ended, row))) = found else {
            return Some(GraphProbe { route: name.clone(), revision: r.revision, stream: None, age: 0.0, ended: false, values: Vec::new() });
        };
        let values = run.run.graph.ports.iter().map(|p| (p.name.clone(), row[p.offset..p.offset + p.width].to_vec())).collect();
        Some(GraphProbe { route: name.clone(), revision: r.revision, stream: Some(dest), age, ended, values })
    }

    // ------------------------------------------------------------------ what is shown

    pub fn summary(&self, now: i64) -> ChannelsSummary {
        let channels = self
            .feeds
            .values()
            .map(|f| ChannelSummary {
                id: f.id,
                owner: f.owner,
                owner_name: f.owner_name.clone(),
                channel: f.channel.clone(),
                access: access_text(&f.description).into(),
                schema: f.schema.name.clone(),
                fields: f.schema.fields.iter().map(|x| FieldSummary { name: x.name.clone(), ty: field_type::name(x.ty), mode: field_mode::name(x.mode), range: x.range.map(|(a, b)| [a, b]) }).collect(),
                most_streams: f.description.streams,
                on: f.on,
                rate: f.rate,
                wanted: f.owner == 0 || f.demand.wanted,
                demanded: f.schema.fields.iter().enumerate().filter(|(i, _)| f.owner == 0 || f.demand.asks(*i)).map(|(_, x)| x.name.clone()).collect(),
                streams: f.table.len(),
                counters: f.counters,
                read_by: self.routes.iter().filter(|r| r.runs.iter().any(|x| x.from == f.id)).map(|r| r.json.name.clone()).collect(),
                written_by: self.routes.iter().filter(|r| r.runs.iter().any(|x| x.to == f.id)).map(|r| r.json.name.clone()).collect(),
            })
            .collect();
        let routes = self
            .routes
            .iter()
            .map(|r| {
                let mut c = r.retired;
                for x in &r.runs {
                    c.add(&x.run.counters);
                }
                let mut route = r.json.clone();
                route.graph = None;
                route.mapping = None;
                RouteSummary {
                    route,
                    revision: r.revision,
                    form: if r.json.earlier_form() { "mapping" } else { "graph" },
                    bound: r.binding.bound(),
                    errors: r.binding.errors.clone(),
                    warnings: r.binding.warnings.clone(),
                    graph_revision: r.graph_revision,
                    pairs: r.binding.pairs.clone(),
                    streams: r.runs.iter().map(|x| x.run.in_flight()).sum(),
                    in_tail: r.runs.iter().map(|x| x.run.in_tail()).sum(),
                    counters: c,
                }
            })
            .collect();
        let watched = self.watched.and_then(|id| self.feeds.get(&id)).map(|f| {
            let mut streams: Vec<WatchedStream> = f
                .table
                .live()
                .map(|i| {
                    let s = f.table.slot(i);
                    WatchedStream {
                        stream: s.stream,
                        age: (now - s.begin) as f64 / 1e6,
                        values: f.schema.fields.iter().map(|x| (x.name.clone(), s.values[x.offset..x.offset + x.width].to_vec())).collect(),
                    }
                })
                .collect();
            streams.sort_by_key(|s| s.stream);
            WatchSummary { feed: f.id, streams }
        });
        let errors = self.routes.iter().map(|r| r.binding.errors.len()).sum::<usize>() + self.outputs.iter().map(|o| o.errors.len()).sum::<usize>();
        let hub_channels = self
            .session
            .hub_channels
            .iter()
            .map(|h| HubChannelSummary { hub_channel: h.clone(), feed: self.hub_feeds.get(&h.channel).copied().filter(|id| self.feeds.contains_key(id)), problem: h.schema().err() })
            .collect();
        let note_outputs = self
            .outputs
            .iter()
            .map(|o| {
                let feed = o.feed.map(|(id, _)| id);
                NoteOutputSummary {
                    output: o.json.clone(),
                    bound: feed.is_some(),
                    port_open: o.sink.is_some(),
                    errors: o.errors.clone(),
                    notes: o.enc.notes(),
                    counters: o.enc.counters,
                    delay: o.delay.summary(),
                    routes: self.routes.iter().filter(|r| r.runs.iter().any(|x| Some(x.to) == feed)).map(|r| r.json.name.clone()).collect(),
                }
            })
            .collect();
        let graph_probe = self.graph_probe();
        ChannelsSummary {
            channels,
            routes,
            watched,
            graph_probe,
            session: Some(SessionSummary { name: self.session.name.clone(), file: self.session_file.as_ref().map(|p| p.display().to_string()), errors, warnings: self.routes.iter().map(|r| r.binding.warnings.len()).sum() }),
            hub_channels,
            note_outputs,
        }
    }
}
