//! Routes (Channels.md §6): their JSON form, and the work of one route between two channel
//! feeds as records arrive: admission, the limit on streams, the mapping, the rate.

use crate::mapping::{CompiledMapping, FieldSet, MappingJson};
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

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct RouteJson {
    pub name: String,
    #[serde(default = "yes")]
    pub on: bool,
    pub from: EndJson,
    pub to: EndJson,
    #[serde(default)]
    pub mapping: MappingJson,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub admit: Option<AdmitJson>,
    #[serde(default = "sixty_four")]
    pub streams: usize,
    #[serde(default = "refuse", rename = "whenFull")]
    pub when_full: String,
    #[serde(default)]
    pub rate: u32,
    /// Members this reader does not know, kept to be written back.
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl RouteJson {
    pub fn new(name: &str, from: EndJson, to: EndJson) -> RouteJson {
        RouteJson { name: name.into(), on: true, from, to, mapping: MappingJson::default(), admit: None, streams: 64, when_full: refuse(), rate: 0, extra: Map::new() }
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

/// What a route counts (plan rule 7).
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
}

impl RouteCounters {
    /// Adds another's counts: a route keeps those of the runs it no longer has (plan rule 7).
    pub fn add(&mut self, k: &RouteCounters) {
        self.begun += k.begun;
        self.ended += k.ended;
        self.refused += k.refused;
        self.stolen += k.stolen;
        self.not_admitted += k.not_admitted;
        self.held += k.held;
        self.sets += k.sets;
    }
}

struct Out {
    src: u32,
    dest: u32,
    begin: i64,
    current: Vec<f32>,
    sent: Vec<f32>,
    /// Destination fields worked out and not yet sent.
    dirty: FieldSet,
    live: bool,
}

/// One route at work between a source feed and a destination feed.
pub struct RouteRun {
    pub from: Schema,
    pub to: Schema,
    pub mapping: CompiledMapping,
    admit: Option<(usize, f32, f32)>,
    limit: usize,
    steal: bool,
    /// Microseconds between two frames of sets; 0 for none.
    interval: i64,
    last_sets: i64,
    outs: Vec<Out>,
    by_src: HashMap<u32, usize>,
    free: Vec<usize>,
    pub counters: RouteCounters,
}

impl RouteRun {
    pub fn new(r: &RouteJson, from: Schema, to: Schema) -> RouteRun {
        let mapping = CompiledMapping::compile(&r.mapping, &from, &to);
        let admit = r.admit.as_ref().and_then(|a| from.field(&a.field).map(|f| (f.offset, a.min.unwrap_or(f32::MIN), a.max.unwrap_or(f32::MAX))));
        let limit = r.streams.max(1);
        RouteRun {
            mapping,
            admit,
            limit,
            steal: r.when_full == "stealOldest",
            interval: if r.rate > 0 { 1_000_000 / r.rate as i64 } else { 0 },
            last_sets: i64::MIN / 2,
            outs: Vec::with_capacity(limit.min(256)),
            by_src: HashMap::with_capacity(limit.min(256) * 2),
            free: Vec::new(),
            counters: RouteCounters::default(),
            from,
            to,
        }
    }

    /// Takes a mapping changed while streams pass: it applies to the next sets; fixed fields
    /// keep what they had (plan §5.4).
    pub fn set_mapping(&mut self, r: &RouteJson) {
        self.mapping = CompiledMapping::compile(&r.mapping, &self.from, &self.to);
        self.admit = r.admit.as_ref().and_then(|a| self.from.field(&a.field).map(|f| (f.offset, a.min.unwrap_or(f32::MIN), a.max.unwrap_or(f32::MAX))));
        self.limit = r.streams.max(1);
        self.steal = r.when_full == "stealOldest";
        self.interval = if r.rate > 0 { 1_000_000 / r.rate as i64 } else { 0 };
    }

    /// The source fields this route reads: those of its mapping and of its admission.
    pub fn reads(&self) -> FieldSet {
        let mut r = self.mapping.reads;
        if let Some((offset, _, _)) = self.admit {
            if let Some(i) = self.from.fields.iter().position(|f| f.offset == offset) {
                r.insert(i);
            }
        }
        r
    }

    pub fn in_flight(&self) -> usize {
        self.by_src.len()
    }

    fn take_slot(&mut self) -> usize {
        if let Some(i) = self.free.pop() {
            return i;
        }
        let w = self.to.width;
        self.outs.push(Out { src: 0, dest: 0, begin: 0, current: vec![0.0; w], sent: vec![0.0; w], dirty: FieldSet::default(), live: false });
        self.outs.len() - 1
    }

    fn write_fields(&mut self, i: usize, fields: &FieldSet, out: &mut OutFrame) {
        let o = &mut self.outs[i];
        for fi in fields.iter() {
            let f = &self.to.fields[fi];
            out.field(fi as u8, &o.current[f.offset..f.offset + f.width]);
            o.sent[f.offset..f.offset + f.width].copy_from_slice(&o.current[f.offset..f.offset + f.width]);
        }
    }

    fn end_out(&mut self, i: usize, time: i64, reason: u8, src_row: Option<&[f32]>, out: &mut OutFrame) {
        // Waiting sets first (Channels.md §6).
        let dirty = self.outs[i].dirty;
        if !dirty.is_empty() {
            let (dest, src) = (self.outs[i].dest, self.outs[i].src);
            let _ = src;
            out.record(record_kind::SET, dest, time, 0);
            self.write_fields(i, &dirty, out);
            self.outs[i].dirty = FieldSet::default();
        }
        let mut finals = FieldSet::default();
        if let Some(row) = src_row {
            let age = ((time - self.outs[i].begin) as f32 / 1e6).max(0.0);
            let mut current = std::mem::take(&mut self.outs[i].current);
            for a in &self.mapping.assignments {
                if a.mode == field_mode::FINAL {
                    a.eval(row, age, &mut current);
                    finals.insert(a.to);
                }
            }
            self.outs[i].current = current;
        }
        let dest = self.outs[i].dest;
        out.record(record_kind::END, dest, time, reason);
        self.write_fields(i, &finals, out);
        let src = self.outs[i].src;
        self.outs[i].live = false;
        self.by_src.remove(&src);
        self.free.push(i);
        self.counters.ended += 1;
    }

    /// A source stream began. `next_dest` numbers the destination's streams.
    pub fn on_begin(&mut self, src: u32, time: i64, row: &[f32], next_dest: &mut u32, out: &mut OutFrame) {
        if let Some(&i) = self.by_src.get(&src) {
            self.end_out(i, time, end_reason::RESET, None, out);
        }
        if let Some((o, lo, hi)) = self.admit {
            let v = row[o];
            if v < lo || v > hi {
                self.counters.not_admitted += 1;
                return;
            }
        }
        if self.by_src.len() >= self.limit {
            if !self.steal {
                self.counters.refused += 1;
                return;
            }
            let oldest = self.outs.iter().enumerate().filter(|(_, o)| o.live).min_by_key(|(_, o)| (o.begin, o.dest)).map(|(i, _)| i);
            if let Some(i) = oldest {
                self.counters.stolen += 1;
                self.end_out(i, time, end_reason::STOLEN, None, out);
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
            o.live = true;
            o.dirty = FieldSet::default();
            self.to.write_defaults(&mut o.current);
            self.to.write_defaults(&mut o.sent);
        }
        self.by_src.insert(src, i);
        let mut current = std::mem::take(&mut self.outs[i].current);
        let mut written = FieldSet::default();
        for a in &self.mapping.assignments {
            if a.mode != field_mode::FINAL {
                a.eval(row, 0.0, &mut current);
                written.insert(a.to);
            }
        }
        self.outs[i].current = current;
        out.record(record_kind::BEGIN, dest, time, 0);
        self.write_fields(i, &written, out);
        self.counters.begun += 1;
    }

    /// A set of a source stream, which carried the fields in `changed`.
    pub fn on_set(&mut self, src: u32, time: i64, row: &[f32], changed: &FieldSet, out: &mut OutFrame) {
        let Some(&i) = self.by_src.get(&src) else { return };
        let age = ((time - self.outs[i].begin) as f32 / 1e6).max(0.0);
        let mut current = std::mem::take(&mut self.outs[i].current);
        let mut dirty = self.outs[i].dirty;
        for a in &self.mapping.assignments {
            if a.mode != field_mode::CHANGING || a.at_begin_only {
                continue;
            }
            if !(a.reads_age || a.reads.intersects(changed)) {
                continue;
            }
            a.eval(row, age, &mut current);
            let f = &self.to.fields[a.to];
            if current[f.offset..f.offset + f.width] != self.outs[i].sent[f.offset..f.offset + f.width] {
                dirty.insert(a.to);
            }
        }
        self.outs[i].current = current;
        self.outs[i].dirty = dirty;
        if dirty.is_empty() {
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
        // Only fields whose value differs from what was sent.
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

    /// A source stream ended.
    pub fn on_end(&mut self, src: u32, time: i64, row: &[f32], reason: u8, out: &mut OutFrame) {
        if let Some(&i) = self.by_src.get(&src) {
            self.end_out(i, time, reason, Some(row), out);
        }
    }

    /// Ends every stream in flight (plan rule 8).
    pub fn end_all(&mut self, time: i64, reason: u8, out: &mut OutFrame) {
        let live: Vec<usize> = self.by_src.values().copied().collect();
        for i in live {
            self.end_out(i, time, reason, None, out);
        }
    }

    /// The destination stream of a source stream, while it lives.
    pub fn dest_of(&self, src: u32) -> Option<u32> {
        self.by_src.get(&src).map(|&i| self.outs[i].dest)
    }
}
