//! Routes (Channels.md §6): their JSON form, and the work of one route between two channel
//! feeds as records arrive and time passes: admission, the limit on streams, the graph
//! (Graphs.md §6), ticks and tails, the rate.

use crate::convert::convert;
use crate::graph::{CompiledGraph, Ctx, GraphError, GraphJson};
use crate::mapping::{AssignmentError, FieldSet, MappingJson};
use crate::schema::{Schema, SchemaJson};
use link_protocol::channel::{end_reason, field_mode, record_kind, StreamsWriter};
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value as J};
use std::collections::HashMap;

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
pub struct EndJson {
    pub owner: String,
    pub channel: String,
    #[serde(default)]
    pub schema: SchemaJson,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
pub struct AdmitJson {
    pub field: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub min: Option<f32>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub max: Option<f32>,
}

fn yes() -> bool {
    true
}
fn sixty_four() -> usize {
    64
}
fn refuse() -> String {
    "refuse".into()
}
fn one_hundred() -> u32 {
    100
}
fn ten() -> f32 {
    10.0
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct RouteJson {
    pub name: String,
    #[serde(default = "yes")]
    pub on: bool,
    pub from: EndJson,
    pub to: EndJson,
    /// The mapping as a graph (Graphs.md).
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub graph: Option<GraphJson>,
    /// A mapping of the earlier form (Channels.md §5), when there is no graph.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub mapping: Option<MappingJson>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub admit: Option<AdmitJson>,
    #[serde(default = "sixty_four")]
    pub streams: usize,
    #[serde(default = "refuse", rename = "whenFull")]
    pub when_full: String,
    #[serde(default)]
    pub rate: u32,
    /// Evaluations a second of a graph of time when no record comes; 0 for none.
    #[serde(default = "one_hundred")]
    pub tick: u32,
    /// The most seconds a destination stream outlives its source.
    #[serde(default = "ten")]
    pub tail: f32,
    /// Members this reader does not know, kept to be written back.
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl RouteJson {
    pub fn new(name: &str, from: EndJson, to: EndJson) -> RouteJson {
        RouteJson { name: name.into(), on: true, from, to, graph: None, mapping: None, admit: None, streams: 64, when_full: refuse(), rate: 0, tick: 100, tail: 10.0, extra: Map::new() }
    }

    /// Whether the route is of the earlier form: no graph (Graphs.md §9).
    pub fn earlier_form(&self) -> bool {
        self.graph.is_none()
    }

    /// The tick it works at: 0 for a route of the earlier form.
    pub fn effective_tick(&self) -> u32 {
        if self.earlier_form() {
            0
        } else {
            self.tick
        }
    }

    /// The graph the route works between two schemas: its own, or its mapping turned
    /// (an empty mapping when it has neither, which is the new graph's copies by name), with
    /// the errors of the assignments that could not be turned.
    pub fn graph_for(&self, from: &Schema, to: &Schema) -> (GraphJson, Vec<AssignmentError>) {
        match &self.graph {
            Some(g) => (g.clone(), Vec::new()),
            None => convert(self.mapping.as_ref().unwrap_or(&MappingJson::default()), from, to),
        }
    }

    /// The route written in the later form, when its two schemas are known: its mapping turned
    /// into its graph, at tick 0 so that it is worked out as it was (Graphs.md §9).
    pub fn in_later_form(&self) -> RouteJson {
        if !self.earlier_form() {
            return self.clone();
        }
        let (Some(from), Some(to)) = (Schema::from_json(&self.from.schema).filter(|s| !s.fields.is_empty()), Schema::from_json(&self.to.schema).filter(|s| !s.fields.is_empty())) else {
            return self.clone();
        };
        let (g, errors) = self.graph_for(&from, &to);
        if !errors.is_empty() {
            // An assignment that cannot be turned is kept, in the earlier form, to be seen.
            return self.clone();
        }
        let mut r = self.clone();
        r.graph = Some(g);
        r.mapping = None;
        r.tick = 0;
        r
    }
}

/// What a route writes records into: a frame of the destination feed, begun at the first
/// record. Its header is written with feed 0 and sequence 0; the sender patches both.
#[derive(Default)]
pub struct OutFrame {
    pub w: StreamsWriter,
    started: bool,
}

impl OutFrame {
    pub fn new() -> OutFrame {
        OutFrame { w: StreamsWriter::new(), started: false }
    }

    pub fn record(&mut self, kind: u8, stream: u32, time: i64, reason: u8) {
        if !self.started {
            self.w.begin_frame(0, 0, time);
            self.started = true;
        }
        self.w.record(kind, stream, time.max(self.w.base_time()), reason);
    }

    pub fn field(&mut self, index: u8, values: &[f32]) {
        self.w.field(index, values);
    }

    pub fn is_empty(&self) -> bool {
        !self.started || self.w.is_empty()
    }

    /// The frame's bytes, when a record was written.
    pub fn bytes(&self) -> Option<&[u8]> {
        (!self.is_empty()).then(|| self.w.bytes())
    }

    pub fn clear(&mut self) {
        self.started = false;
        self.w.buf.clear();
    }

    /// Writes the feed and the sequence number into the frame's header, before it is sent.
    pub fn set_header(&mut self, feed: u16, sequence: u32) {
        if self.w.buf.len() >= 8 {
            self.w.buf[2..4].copy_from_slice(&feed.to_le_bytes());
            self.w.buf[4..8].copy_from_slice(&sequence.to_le_bytes());
        }
    }
}

/// What a route counts (Phase 3 rule 7, Phase 4 rule 12).
#[derive(Copy, Clone, Debug, Default, PartialEq, Eq, Serialize)]
pub struct RouteCounters {
    pub begun: u64,
    pub ended: u64,
    pub refused: u64,
    pub stolen: u64,
    #[serde(rename = "notAdmitted")]
    pub not_admitted: u64,
    /// Sets held back by the route's rate.
    pub held: u64,
    pub sets: u64,
    /// Destination streams ended by the bound of the route's tail.
    #[serde(rename = "tailCut")]
    pub tail_cut: u64,
}

impl RouteCounters {
    /// Adds another's counts: a route keeps those of the runs it no longer has.
    pub fn add(&mut self, k: &RouteCounters) {
        self.begun += k.begun;
        self.ended += k.ended;
        self.refused += k.refused;
        self.stolen += k.stolen;
        self.not_admitted += k.not_admitted;
        self.held += k.held;
        self.sets += k.sets;
        self.tail_cut += k.tail_cut;
    }
}

struct Out {
    src: u32,
    dest: u32,
    begin: i64,
    last_eval: i64,
    /// When the source ended, while the destination lives on in its tail.
    ended_at: Option<i64>,
    reason: u8,
    /// The graph's values row: the source's fields first.
    values: Vec<f32>,
    state: Vec<f32>,
    current: Vec<f32>,
    sent: Vec<f32>,
    /// Destination fields worked out and not yet sent.
    dirty: FieldSet,
    live: bool,
}

/// The moment of an evaluation (Graphs.md §6.1).
#[derive(Copy, Clone, PartialEq, Eq)]
enum Moment {
    Begin,
    During,
    End,
}

/// One route at work between a source feed and a destination feed.
pub struct RouteRun {
    pub from: Schema,
    pub to: Schema,
    pub graph: CompiledGraph,
    /// Assignments of the earlier form that could not be turned (Channels.md §7).
    pub conversion_errors: Vec<AssignmentError>,
    admit: Option<(usize, f32, f32)>,
    limit: usize,
    steal: bool,
    /// Microseconds between two frames of sets; 0 for none.
    interval: i64,
    last_sets: i64,
    tick: u32,
    last_tick: i64,
    tail_us: i64,
    /// The graph holds and the route ticks: a destination may outlive its source.
    may_hold: bool,
    outs: Vec<Out>,
    by_src: HashMap<u32, usize>,
    free: Vec<usize>,
    /// Slots in the order their streams began, for ticks; kept to allocate nothing.
    order: Vec<usize>,
    pub counters: RouteCounters,
}

fn admit_of(r: &RouteJson, from: &Schema) -> Option<(usize, f32, f32)> {
    r.admit.as_ref().and_then(|a| from.field(&a.field).map(|f| (f.offset, a.min.unwrap_or(f32::MIN), a.max.unwrap_or(f32::MAX))))
}

impl RouteRun {
    pub fn new(r: &RouteJson, from: Schema, to: Schema) -> RouteRun {
        let (g, conversion_errors) = r.graph_for(&from, &to);
        let graph = CompiledGraph::compile(&g, &from, &to);
        let limit = r.streams.max(1);
        let tick = r.effective_tick();
        let mut run = RouteRun {
            admit: admit_of(r, &from),
            limit,
            steal: r.when_full == "stealOldest",
            interval: if r.rate > 0 { 1_000_000 / r.rate as i64 } else { 0 },
            last_sets: i64::MIN / 2,
            tick,
            last_tick: i64::MIN / 2,
            tail_us: (r.tail.max(0.0) as f64 * 1e6).round() as i64,
            may_hold: graph.holds && tick > 0,
            outs: Vec::with_capacity(limit.min(256)),
            by_src: HashMap::with_capacity(limit.min(256) * 2),
            free: Vec::new(),
            order: Vec::with_capacity(limit.min(256)),
            counters: RouteCounters::default(),
            graph,
            conversion_errors,
            from,
            to,
        };
        run.reserve();
        run
    }

    /// Makes the slots of every stream the route may hold, so that none is made later.
    fn reserve(&mut self) {
        let n = self.limit.min(256);
        while self.outs.len() < n {
            let i = self.new_slot();
            self.free.push(i);
        }
        self.free.reverse();
    }

    fn new_slot(&mut self) -> usize {
        let w = self.to.width;
        self.outs.push(Out {
            src: 0,
            dest: 0,
            begin: 0,
            last_eval: 0,
            ended_at: None,
            reason: 0,
            values: self.graph.template.clone(),
            state: vec![0.0; self.graph.state_width],
            current: vec![0.0; w],
            sent: vec![0.0; w],
            dirty: FieldSet::default(),
            live: false,
        });
        self.outs.len() - 1
    }

    /// The errors of the route's graph against the schemas it works between, with that of the
    /// holding rule (Graphs.md §5, §6.4).
    pub fn errors(&self) -> Vec<GraphError> {
        let mut e = self.graph.errors.clone();
        if self.graph.holds && self.tick == 0 {
            e.push(GraphError { node: None, port: None, code: "invalid", text: crate::session::HOLDS_WITHOUT_TICK.into() });
        }
        e
    }

    /// Takes a route changed while streams pass (Graphs.md §6.5): the new graph applies at the
    /// next evaluation; nodes kept keep their state; fixed fields keep what they had.
    pub fn set_mapping(&mut self, r: &RouteJson) {
        let (g, conversion_errors) = r.graph_for(&self.from, &self.to);
        let graph = CompiledGraph::compile(&g, &self.from, &self.to);
        for o in self.outs.iter_mut() {
            let mut values = graph.template.clone();
            let n = self.from.width.min(values.len()).min(o.values.len());
            values[..n].copy_from_slice(&o.values[..n]);
            let mut state = vec![0.0; graph.state_width];
            if o.live {
                graph.carry_state(&self.graph, &o.state, &mut state);
            }
            o.values = values;
            o.state = state;
        }
        self.graph = graph;
        self.conversion_errors = conversion_errors;
        self.admit = admit_of(r, &self.from);
        self.limit = r.streams.max(1);
        self.steal = r.when_full == "stealOldest";
        self.interval = if r.rate > 0 { 1_000_000 / r.rate as i64 } else { 0 };
        self.tick = r.effective_tick();
        self.tail_us = (r.tail.max(0.0) as f64 * 1e6).round() as i64;
        self.may_hold = self.graph.holds && self.tick > 0;
        self.reserve();
    }

    /// The source fields this route reads: those of its graph and of its admission.
    pub fn reads(&self) -> FieldSet {
        let mut r = self.graph.reads;
        if let Some((offset, _, _)) = self.admit {
            if let Some(i) = self.from.fields.iter().position(|f| f.offset == offset) {
                r.insert(i);
            }
        }
        r
    }

    /// Streams in flight, those in their tail included.
    pub fn in_flight(&self) -> usize {
        self.outs.iter().filter(|o| o.live).count()
    }

    /// Streams in their tail.
    pub fn in_tail(&self) -> usize {
        self.outs.iter().filter(|o| o.live && o.ended_at.is_some()).count()
    }

    fn take_slot(&mut self) -> usize {
        match self.free.pop() {
            Some(i) => i,
            None => self.new_slot(),
        }
    }

    fn write_fields(&mut self, i: usize, fields: &FieldSet, out: &mut OutFrame) {
        let o = &mut self.outs[i];
        for fi in fields.iter() {
            let f = &self.to.fields[fi];
            out.field(fi as u8, &o.current[f.offset..f.offset + f.width]);
            o.sent[f.offset..f.offset + f.width].copy_from_slice(&o.current[f.offset..f.offset + f.width]);
        }
    }

    /// Evaluates a stream's graph at a time; returns whether a node holds it.
    fn evaluate(&mut self, i: usize, time: i64, moment: Moment) -> bool {
        let o = &mut self.outs[i];
        let ctx = Ctx {
            age: ((time - o.begin) as f64 / 1e6).max(0.0) as f32,
            dt: if moment == Moment::Begin { 0.0 } else { ((time - o.last_eval) as f64 / 1e6).max(0.0) as f32 },
            ended: o.ended_at.is_some(),
            since_end: o.ended_at.map(|e| ((time - e) as f64 / 1e6).max(0.0) as f32).unwrap_or(0.0),
            end_age: o.ended_at.map(|e| ((e - o.begin) as f64 / 1e6) as f32).unwrap_or(0.0),
        };
        o.last_eval = time;
        self.graph.evaluate(&mut o.values, &mut o.state, &ctx)
    }

    /// Copies the destination fields of these modes from the values row; returns those written.
    fn take_fields(&mut self, i: usize, begin: bool, changing: bool, finals: bool) -> FieldSet {
        let o = &mut self.outs[i];
        let mut written = FieldSet::default();
        for d in &self.graph.dest {
            let take = match d.mode {
                field_mode::FIXED => begin,
                field_mode::CHANGING => changing,
                _ => finals,
            };
            if take {
                o.current[d.offset..d.offset + d.width].copy_from_slice(&o.values[d.value..d.value + d.width]);
                written.insert(d.index);
            }
        }
        written
    }

    /// Marks the changing fields that differ from what was sent.
    fn mark_changed(&mut self, i: usize) {
        let o = &mut self.outs[i];
        for d in &self.graph.dest {
            if d.mode == field_mode::CHANGING && o.current[d.offset..d.offset + d.width] != o.sent[d.offset..d.offset + d.width] {
                o.dirty.insert(d.index);
            }
        }
    }

    /// Ends a destination stream: the sets its rate held back first, then the end, with its
    /// final fields when `finals` (they were worked out by the evaluation that ends it).
    fn end_out(&mut self, i: usize, time: i64, reason: u8, finals: bool, out: &mut OutFrame) {
        let dirty = self.outs[i].dirty;
        if !dirty.is_empty() {
            let dest = self.outs[i].dest;
            out.record(record_kind::SET, dest, time, 0);
            self.write_fields(i, &dirty, out);
            self.outs[i].dirty = FieldSet::default();
        }
        let finals = if finals { self.take_fields(i, false, false, true) } else { FieldSet::default() };
        let dest = self.outs[i].dest;
        out.record(record_kind::END, dest, time, reason);
        self.write_fields(i, &finals, out);
        let src = self.outs[i].src;
        self.outs[i].live = false;
        self.outs[i].ended_at = None;
        if self.by_src.get(&src) == Some(&i) {
            self.by_src.remove(&src);
        }
        self.free.push(i);
        self.counters.ended += 1;
    }

    /// The slot a begin may take when the route is full: the oldest stream in its tail, else
    /// the oldest stream (Graphs.md §6.4).
    fn victim(&self) -> Option<usize> {
        let key = |o: &Out| (o.ended_at.is_none(), o.begin, o.dest);
        self.outs.iter().enumerate().filter(|(_, o)| o.live).min_by_key(|(_, o)| key(o)).map(|(i, _)| i)
    }

    /// A source stream began. `next_dest` numbers the destination's streams.
    pub fn on_begin(&mut self, src: u32, time: i64, row: &[f32], next_dest: &mut u32, out: &mut OutFrame) {
        if let Some(&i) = self.by_src.get(&src) {
            self.end_out(i, time, end_reason::RESET, false, out);
        }
        if let Some((o, lo, hi)) = self.admit {
            let v = row[o];
            if v < lo || v > hi {
                self.counters.not_admitted += 1;
                return;
            }
        }
        if self.in_flight() >= self.limit {
            if !self.steal {
                self.counters.refused += 1;
                return;
            }
            if let Some(i) = self.victim() {
                self.counters.stolen += 1;
                self.end_out(i, time, end_reason::STOLEN, false, out);
            }
        }
        let i = self.take_slot();
        let dest = *next_dest;
        *next_dest = next_dest.wrapping_add(1).max(1);
        {
            let o = &mut self.outs[i];
            o.src = src;
            o.dest = dest;
            o.begin = time;
            o.last_eval = time;
            o.ended_at = None;
            o.reason = 0;
            o.live = true;
            o.dirty = FieldSet::default();
            o.values.copy_from_slice(&self.graph.template);
            let n = row.len().min(self.graph.source_width);
            o.values[..n].copy_from_slice(&row[..n]);
            o.state.iter_mut().for_each(|x| *x = 0.0);
            self.to.write_defaults(&mut o.current);
            self.to.write_defaults(&mut o.sent);
        }
        self.by_src.insert(src, i);
        self.evaluate(i, time, Moment::Begin);
        let written = self.take_fields(i, true, true, false);
        out.record(record_kind::BEGIN, dest, time, 0);
        self.write_fields(i, &written, out);
        self.counters.begun += 1;
    }

    /// A set of a source stream, which carried the fields in `changed`.
    pub fn on_set(&mut self, src: u32, time: i64, row: &[f32], _changed: &FieldSet, out: &mut OutFrame) {
        let Some(&i) = self.by_src.get(&src) else { return };
        if self.outs[i].ended_at.is_some() {
            return;
        }
        let n = row.len().min(self.graph.source_width);
        self.outs[i].values[..n].copy_from_slice(&row[..n]);
        self.evaluate(i, time, Moment::During);
        self.take_fields(i, false, true, false);
        self.mark_changed(i);
        if self.outs[i].dirty.is_empty() {
            return;
        }
        if self.interval > 0 && time - self.last_sets < self.interval {
            self.counters.held += 1;
            return;
        }
        self.flush_one(i, time, out);
        self.last_sets = time;
    }

    fn flush_one(&mut self, i: usize, time: i64, out: &mut OutFrame) {
        let dirty = self.outs[i].dirty;
        if dirty.is_empty() {
            return;
        }
        let mut send = FieldSet::default();
        for fi in dirty.iter() {
            let f = &self.to.fields[fi];
            if self.outs[i].current[f.offset..f.offset + f.width] != self.outs[i].sent[f.offset..f.offset + f.width] {
                send.insert(fi);
            }
        }
        self.outs[i].dirty = FieldSet::default();
        if send.is_empty() {
            return;
        }
        out.record(record_kind::SET, self.outs[i].dest, time, 0);
        self.write_fields(i, &send, out);
        self.counters.sets += 1;
    }

    /// Sends the sets a rate held back, when the interval has passed. Called from the hub's
    /// timer.
    pub fn flush_due(&mut self, now: i64, out: &mut OutFrame) {
        if self.interval == 0 || now - self.last_sets < self.interval {
            return;
        }
        let mut any = false;
        for i in 0..self.outs.len() {
            if self.outs[i].live && !self.outs[i].dirty.is_empty() {
                self.flush_one(i, now, out);
                any = true;
            }
        }
        if any {
            self.last_sets = now;
        }
    }

    /// True when sets wait for the interval.
    pub fn has_held(&self) -> bool {
        self.outs.iter().any(|o| o.live && !o.dirty.is_empty())
    }

    /// A source stream ended: an evaluation at its end, then the destination's end, or its
    /// tail when a node holds it (Graphs.md §6.4).
    pub fn on_end(&mut self, src: u32, time: i64, row: &[f32], reason: u8, out: &mut OutFrame) {
        let Some(&i) = self.by_src.get(&src) else { return };
        if self.outs[i].ended_at.is_some() {
            return;
        }
        let n = row.len().min(self.graph.source_width);
        self.outs[i].values[..n].copy_from_slice(&row[..n]);
        self.outs[i].ended_at = Some(time);
        self.outs[i].reason = reason;
        let holding = self.evaluate(i, time, Moment::End) && self.may_hold;
        if !holding {
            self.end_out(i, time, reason, true, out);
            return;
        }
        self.take_fields(i, false, true, false);
        self.mark_changed(i);
        self.flush_one(i, time, out);
    }

    /// Whether the route wants ticks now: a graph of time with streams in flight, at its tick.
    pub fn tick_due(&self, now: i64) -> bool {
        self.tick > 0 && (self.graph.time || self.may_hold) && self.outs.iter().any(|o| o.live) && now - self.last_tick >= 1_000_000 / self.tick as i64
    }

    /// Whether the route ticks now: a graph of time, or one that holds, with streams in flight.
    pub fn ticking(&self) -> bool {
        self.tick > 0 && (self.graph.time || self.may_hold) && self.outs.iter().any(|o| o.live)
    }

    /// The tick's interval in microseconds; 0 for none.
    pub fn tick_interval(&self) -> i64 {
        if self.tick > 0 {
            1_000_000 / self.tick as i64
        } else {
            0
        }
    }

    /// A tick (Graphs.md §6.3): every stream of a graph of time evaluated at `now`, in the
    /// order the streams began; streams in their tail end when nothing holds them or at the
    /// route's tail.
    pub fn on_tick(&mut self, now: i64, out: &mut OutFrame) {
        self.last_tick = now;
        if !(self.graph.time || self.may_hold) {
            return;
        }
        let mut order = std::mem::take(&mut self.order);
        order.clear();
        order.extend((0..self.outs.len()).filter(|&i| self.outs[i].live));
        order.sort_by_key(|&i| (self.outs[i].begin, self.outs[i].dest));
        let mut any_set = false;
        for &i in &order {
            if !self.outs[i].live {
                continue;
            }
            let holding = self.evaluate(i, now, Moment::During) && self.may_hold;
            if let Some(e) = self.outs[i].ended_at {
                let reason = self.outs[i].reason;
                if !holding {
                    self.end_out(i, now, reason, true, out);
                    continue;
                }
                if now - e >= self.tail_us {
                    self.counters.tail_cut += 1;
                    self.end_out(i, now, reason, true, out);
                    continue;
                }
            }
            self.take_fields(i, false, true, false);
            self.mark_changed(i);
            any_set |= !self.outs[i].dirty.is_empty();
        }
        if any_set {
            if self.interval > 0 && now - self.last_sets < self.interval {
                self.counters.held += 1;
            } else {
                for &i in &order {
                    if self.outs[i].live {
                        self.flush_one(i, now, out);
                    }
                }
                self.last_sets = now;
            }
        }
        self.order = order;
    }

    /// Ends every stream in flight, those in their tail too (Phase 4 rule 11).
    pub fn end_all(&mut self, time: i64, reason: u8, out: &mut OutFrame) {
        for i in 0..self.outs.len() {
            if self.outs[i].live {
                self.end_out(i, time, reason, false, out);
            }
        }
    }

    /// The destination stream of a source stream, while it lives.
    pub fn dest_of(&self, src: u32) -> Option<u32> {
        self.by_src.get(&src).map(|&i| self.outs[i].dest)
    }

    /// The values row of the destination stream of a source stream, while it lives.
    pub fn values_of(&self, src: u32) -> Option<&[f32]> {
        self.by_src.get(&src).map(|&i| &self.outs[i].values[..])
    }

    /// The values row of a stream, for the probe: the one of this destination stream, or the
    /// newest when none is named.
    pub fn probe(&self, dest: Option<u32>) -> Option<(u32, f32, bool, &[f32])> {
        let i = match dest {
            Some(d) => self.outs.iter().position(|o| o.live && o.dest == d)?,
            None => self.outs.iter().enumerate().filter(|(_, o)| o.live).max_by_key(|(_, o)| (o.begin, o.dest)).map(|(i, _)| i)?,
        };
        let o = &self.outs[i];
        Some((o.dest, ((o.last_eval - o.begin) as f64 / 1e6) as f32, o.ended_at.is_some(), &o.values))
    }
}
