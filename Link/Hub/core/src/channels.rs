//! Channel feeds in the hub (Protocol §16, Channels.md): what each owner declared, the demand
//! the hub makes of it, the streams that arrive, the routes that map them into other channels,
//! and the hub session that holds the routes.
//!
//! All of it is behind a lock of its own, which the MIDI path never takes (plan rule 6), and
//! which is never taken while the registry's lock is held, nor the registry's while it is: a
//! frame of streams waits for nothing a MIDI message holds, and the reverse.

use crate::hub::{send_out, Out};
use crate::ws;
use crossbeam_channel::Sender;
use link_channels::session::{ChannelSettingJson, SessionJson};
use link_channels::{bind, Binding, FieldSet, OutFrame, RouteCounters, RouteError, RouteJson, RouteRun, Schema, SharedChannel, StreamTable};
use link_protocol::channel::{end_reason, field_mode, field_type, record_kind, ChannelDescription, Demand, StreamsReader, MAX_RATE};
use link_protocol::{Body, Frame};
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
}

#[derive(Clone, Debug, Serialize)]
pub struct RouteSummary {
    pub route: RouteJson,
    pub bound: bool,
    pub errors: Vec<RouteError>,
    /// Pairs of feed ids (source, destination) it works between.
    pub pairs: Vec<(u16, u16)>,
    pub streams: usize,
    pub counters: RouteCounters,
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
}

#[derive(Clone, Debug, Serialize, Default)]
pub struct ChannelsSummary {
    pub channels: Vec<ChannelSummary>,
    pub routes: Vec<RouteSummary>,
    pub watched: Option<WatchSummary>,
    pub session: Option<SessionSummary>,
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
    next_stream: u32,
    /// Reused for each record's fields.
    changed: FieldSet,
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
        ChannelHub { feeds: BTreeMap::new(), routes: Vec::new(), session: SessionJson::default(), session_file: None, dirty: false, watched: None, next_stream: 1, changed: FieldSet::default() }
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
        let ChannelHub { feeds, routes, .. } = self;
        for r in routes.iter_mut() {
            for run in r.runs.iter_mut().filter(|x| x.from == id) {
                run.run.end_all(now, end_reason::SOURCE_LOST, &mut run.out);
                match feeds.get_mut(&run.to) {
                    Some(d) => d.send(&mut run.out, now),
                    None => run.out.clear(),
                }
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
        }
        self.keep_setting(&owner, &channel, Some(on), None);
        self.update_demands();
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
    /// route's frame is queued for its destination's owner before this returns.
    pub fn on_streams(&mut self, peer: u32, id: u16, sequence: u32, body: &[u8], now: i64) {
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
        let ChannelHub { feeds, routes, next_stream, changed, .. } = self;
        let Some(f) = feeds.get_mut(&id) else { return };
        if !f.on || (peer != 0 && !f.demand.wanted) {
            f.counters.not_wanted += 1;
            return;
        }
        let Ok((base, reader)) = StreamsReader::new(body) else { return };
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
                match feeds.get_mut(&run.to) {
                    Some(d) if d.on => d.send(&mut run.out, now),
                    _ => run.out.clear(),
                }
            }
        }
    }

    /// Sends the sets that routes held back for their rate, when their interval has passed.
    /// True when some still wait.
    pub fn flush_due(&mut self, now: i64) -> bool {
        let ChannelHub { feeds, routes, .. } = self;
        let mut waiting = false;
        for r in routes.iter_mut() {
            for run in r.runs.iter_mut() {
                if !run.run.has_held() {
                    continue;
                }
                run.run.flush_due(now, &mut run.out);
                if !run.out.is_empty() {
                    match feeds.get_mut(&run.to) {
                        Some(d) if d.on => d.send(&mut run.out, now),
                        _ => run.out.clear(),
                    }
                }
                waiting |= run.run.has_held();
            }
        }
        waiting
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
        let ChannelHub { feeds, routes, dirty, .. } = self;
        for r in routes.iter_mut() {
            let b = bind(&r.json, &shared);
            let mut kept = Vec::with_capacity(b.pairs.len());
            for mut run in r.runs.drain(..) {
                let same_schemas = feeds.get(&run.from).map(|f| f.schema == run.run.from).unwrap_or(false) && feeds.get(&run.to).map(|f| f.schema == run.run.to).unwrap_or(false);
                if b.pairs.contains(&(run.from, run.to)) && same_schemas {
                    kept.push(run);
                } else {
                    let reason = if feeds.contains_key(&run.from) { end_reason::RESET } else { end_reason::SOURCE_LOST };
                    run.run.end_all(now, reason, &mut run.out);
                    match feeds.get_mut(&run.to) {
                        Some(d) if d.on => d.send(&mut run.out, now),
                        _ => run.out.clear(),
                    }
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
            for end in [&mut r.json.from, &mut r.json.to] {
                if !(end.schema.name.is_empty() && end.schema.fields.is_empty()) {
                    continue;
                }
                let found = shared.iter().find(|c| c.channel == end.channel && (end.owner == "*" || c.owner == end.owner));
                if let Some(c) = found {
                    end.schema = c.schema.to_json();
                    *dirty = true;
                }
            }
            r.runs = kept;
            r.binding = b;
        }
        self.update_demands();
    }

    fn end_route(&mut self, i: usize, reason: u8, now: i64) {
        let ChannelHub { feeds, routes, .. } = self;
        for run in routes[i].runs.iter_mut() {
            run.run.end_all(now, reason, &mut run.out);
            match feeds.get_mut(&run.to) {
                Some(d) if d.on => d.send(&mut run.out, now),
                _ => run.out.clear(),
            }
        }
        let RouteState { runs, retired, .. } = &mut routes[i];
        for run in runs.drain(..) {
            retired.add(&run.run.counters);
        }
    }

    /// Makes a route, or changes the one of its name. A change of its ends ends its streams
    /// with reset; a change of its mapping applies to the next sets (plan §5.4).
    pub fn set_route(&mut self, json: RouteJson, now: i64) -> Result<(), String> {
        if json.name.trim().is_empty() {
            return Err("a route needs a name".into());
        }
        match self.routes.iter().position(|r| r.json.name == json.name) {
            Some(i) => {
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
            }
            None => self.routes.push(RouteState { json, binding: Binding::default(), runs: Vec::new(), retired: RouteCounters::default() }),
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
        true
    }

    pub fn rename_route(&mut self, from: &str, to: &str) -> Result<(), String> {
        if to.trim().is_empty() || self.routes.iter().any(|r| r.json.name == to) {
            return Err(format!("a route named '{to}' exists"));
        }
        let Some(r) = self.routes.iter_mut().find(|r| r.json.name == from) else { return Err(format!("no route named '{from}'")) };
        r.json.name = to.into();
        self.dirty = true;
        Ok(())
    }

    // ------------------------------------------------------------------ the session

    /// The present session as a file holds it.
    pub fn session(&self) -> SessionJson {
        let mut s = self.session.clone();
        s.routes = self.routes.iter().map(|r| r.json.clone()).collect();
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
            .map(|json| RouteState { json, binding: Binding::default(), runs: Vec::new(), retired: RouteCounters::default() })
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
                fields: f.schema.fields.iter().map(|x| FieldSummary { name: x.name.clone(), ty: field_type::name(x.ty), mode: field_mode::name(x.mode) }).collect(),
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
                RouteSummary { route: r.json.clone(), bound: r.binding.bound(), errors: r.binding.errors.clone(), pairs: r.binding.pairs.clone(), streams: r.runs.iter().map(|x| x.run.in_flight()).sum(), counters: c }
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
        let errors = self.routes.iter().map(|r| r.binding.errors.len()).sum();
        ChannelsSummary {
            channels,
            routes,
            watched,
            session: Some(SessionSummary { name: self.session.name.clone(), file: self.session_file.as_ref().map(|p| p.display().to_string()), errors }),
        }
    }
}
