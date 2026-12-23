//! Plan rule 10 and §5.8: once a route is bound and has held as many streams as it will, a
//! record through it allocates nothing. And the second half of spike S3: what one record costs
//! through a mapping of six fields (run in release, `--ignored --nocapture`).
//!
//! The allocator counts the allocations of the thread that measures only, so that the test
//! harness's own threads do not count.

use link_channels::*;
use link_protocol::channel::record_kind;
use std::alloc::{GlobalAlloc, Layout, System};
use std::cell::Cell;
use std::time::Instant;

struct Counting;

thread_local! {
    static COUNTING: Cell<bool> = const { Cell::new(false) };
    static COUNT: Cell<usize> = const { Cell::new(0) };
}

unsafe impl GlobalAlloc for Counting {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        if COUNTING.with(|c| c.get()) {
            COUNT.with(|c| c.set(c.get() + 1));
        }
        unsafe { System.alloc(layout) }
    }
    unsafe fn dealloc(&self, ptr: *mut u8, layout: Layout) {
        unsafe { System.dealloc(ptr, layout) }
    }
    unsafe fn realloc(&self, ptr: *mut u8, layout: Layout, new_size: usize) -> *mut u8 {
        if COUNTING.with(|c| c.get()) {
            COUNT.with(|c| c.set(c.get() + 1));
        }
        unsafe { System.realloc(ptr, layout, new_size) }
    }
}

#[global_allocator]
static ALLOCATOR: Counting = Counting;

fn counted<T>(f: impl FnOnce() -> T) -> (T, usize) {
    COUNT.with(|c| c.set(0));
    COUNTING.with(|c| c.set(true));
    let r = f();
    COUNTING.with(|c| c.set(false));
    (r, COUNT.with(|c| c.get()))
}

/// A `touch`-like source and a destination of six fields, each written by another kind.
fn six_field_route(rate: u32) -> (RouteRun, Schema) {
    let from = Schema::from_json(
        &serde_json::from_str(
            r#"{ "name": "touch", "fields": [
            { "name": "source", "type": "id", "mode": "fixed" },
            { "name": "position", "type": "vector2", "mode": "changing" },
            { "name": "speed", "type": "float", "mode": "changing" },
            { "name": "depth", "type": "float", "mode": "changing" },
            { "name": "twist", "type": "float", "mode": "changing" },
            { "name": "partSpeed", "type": "float", "mode": "final" } ] }"#,
        )
        .unwrap(),
    )
    .unwrap();
    let to = Schema::from_json(
        &serde_json::from_str(
            r#"{ "name": "lights", "fields": [
            { "name": "key", "type": "id", "mode": "fixed" },
            { "name": "where", "type": "vector2", "mode": "changing" },
            { "name": "level", "type": "float", "mode": "changing" },
            { "name": "glow", "type": "float", "mode": "changing" },
            { "name": "pitch", "type": "float", "mode": "changing" },
            { "name": "fade", "type": "float", "mode": "final" } ] }"#,
        )
        .unwrap(),
    )
    .unwrap();
    let mut r = RouteJson::new("six", EndJson::default(), EndJson::default());
    r.rate = rate;
    r.mapping = serde_json::from_str(
        r#"{ "assignments": [
        { "to": "key", "kind": "constant", "value": 60 },
        { "to": "where", "kind": "copy", "from": "position" },
        { "to": "level", "kind": "remap", "from": "speed", "in": [0, 2], "out": [0, 1] },
        { "to": "glow", "kind": "modulation",
          "base": { "from": "depth", "in": [0, 1], "out": [0, 1] },
          "modulators": [ { "from": "twist", "in": [0, 1], "out": [0, 1], "amount": 1, "op": "multiply" } ] },
        { "to": "pitch", "kind": "curve", "from": "position.x", "in": [0, 1], "out": [48, 72], "curve": { "type": "power", "exponent": 2 },
          "step": { "scale": { "root": 60, "degrees": [0, 2, 4, 5, 7, 9, 11] } } },
        { "to": "fade", "kind": "remap", "from": "partSpeed", "in": [0, 4], "out": [1, 0] } ] }"#,
    )
    .unwrap();
    let run = RouteRun::new(&r, from.clone(), to);
    assert!(run.conversion_errors.is_empty(), "{:?}", run.conversion_errors);
    (run, from)
}

struct Drive {
    run: RouteRun,
    from: Schema,
    table: StreamTable,
    out: OutFrame,
    next: u32,
    bytes: usize,
    records: usize,
}

impl Drive {
    fn new(rate: u32, streams: usize) -> Drive {
        let (run, from) = six_field_route(rate);
        let mut defaults = vec![0.0; from.width];
        from.write_defaults(&mut defaults);
        Drive { table: StreamTable::new(defaults, streams), run, from, out: OutFrame::new(), next: 1, bytes: 0, records: 0 }
    }

    fn put(&mut self, slot: usize, name: &str, k: usize, v: f32) {
        let f = self.from.field(name).unwrap();
        self.table.slot_mut(slot).values[f.offset + k] = v;
    }

    /// `streams` streams begun, each moved `sets` times (position, speed, depth and twist; one
    /// frame of records for every stream at each step), then ended, as a source sends them.
    fn cycle(&mut self, streams: u32, sets: u32, t0: i64) -> i64 {
        let mut t = t0;
        self.out.clear();
        for s in 1..=streams {
            let slot = self.table.begin(s, t);
            self.put(slot, "source", 0, s as f32);
            self.put(slot, "position", 0, 0.1);
            self.put(slot, "position", 1, 0.2);
            self.put(slot, "speed", 0, 0.5);
            let row = &self.table.slot(slot).values;
            self.run.on_begin(s, t, row, &mut self.next, &mut self.out);
            self.records += 1;
        }
        self.flush();
        let mut changed = FieldSet::default();
        for name in ["position", "speed", "depth", "twist"] {
            changed.insert(self.from.index(name).unwrap());
        }
        for k in 0..sets {
            t += 10_000;
            for s in 1..=streams {
                let slot = self.table.get(s).unwrap();
                let x = (k as f32 * 0.037 + s as f32 * 0.11).fract();
                self.put(slot, "position", 0, x);
                self.put(slot, "position", 1, 1.0 - x);
                self.put(slot, "speed", 0, x * 2.0);
                self.put(slot, "depth", 0, x * 0.5);
                self.put(slot, "twist", 0, 1.0 - x * 0.5);
                let row = &self.table.slot(slot).values;
                self.run.on_set(s, t, row, &changed, &mut self.out);
                self.records += 1;
            }
            self.run.flush_due(t, &mut self.out);
            self.flush();
        }
        t += 10_000;
        for s in 1..=streams {
            let slot = self.table.get(s).unwrap();
            self.put(slot, "partSpeed", 0, 1.0);
            let row = &self.table.slot(slot).values;
            self.run.on_end(s, t, row, 1, &mut self.out);
            self.table.end(s);
            self.records += 1;
        }
        self.flush();
        t
    }

    fn flush(&mut self) {
        if let Some(b) = self.out.bytes() {
            self.bytes += b.len();
        }
        self.out.clear();
    }
}

#[test]
fn a_bound_route_allocates_nothing_per_record() {
    // The counter counts.
    let (v, n) = counted(|| Vec::<u8>::with_capacity(8));
    assert_eq!((v.capacity() >= 8, n), (true, 1));
    for rate in [0, 30] {
        let mut d = Drive::new(rate, 32);
        // Warm: the route and the table reach the most streams they will hold.
        let mut t = 0;
        for _ in 0..3 {
            t = d.cycle(32, 20, t);
        }
        let before = d.records;
        let ((), n) = counted(|| {
            for _ in 0..20 {
                t = d.cycle(32, 20, t);
            }
        });
        let records = d.records - before;
        assert!(d.run.counters.begun > 0 && d.run.counters.sets > 0);
        if rate > 0 {
            assert!(d.run.counters.held > 0, "a rate of {rate} holds sets at 100 a second");
        }
        assert_eq!(n, 0, "{n} allocations in {records} records at rate {rate}");
    }
}

#[test]
fn records_end_and_are_counted() {
    let mut d = Drive::new(0, 8);
    d.cycle(8, 5, 0);
    assert_eq!(d.run.counters.begun, 8);
    assert_eq!(d.run.counters.ended, 8);
    assert_eq!(d.run.in_flight(), 0);
    let _ = record_kind::SET;
}

/// S3, second half: the cost of one record through the six-field mapping, encoding included.
/// `cargo test -p link-channels --release --test allocation -- --ignored --nocapture`
#[test]
#[ignore]
fn s3_the_cost_of_a_record_through_six_fields() {
    for (streams, sets) in [(1u32, 2000u32), (16, 200), (100, 40)] {
        let mut d = Drive::new(0, streams as usize);
        let mut t = d.cycle(streams, sets, 0);
        let (records0, bytes0) = (d.records, d.bytes);
        let start = Instant::now();
        let rounds = 20;
        for _ in 0..rounds {
            t = d.cycle(streams, sets, t);
        }
        let elapsed = start.elapsed();
        let records = d.records - records0;
        let bytes = d.bytes - bytes0;
        println!(
            "S3 six fields, {streams} streams x {sets} sets: {records} records in {:.2} ms, {:.0} ns a record, {:.1} bytes a record",
            elapsed.as_secs_f64() * 1e3,
            elapsed.as_nanos() as f64 / records as f64,
            bytes as f64 / records as f64
        );
    }
}

/// Rule 10 for note outputs (M13): once its buffer of messages and its table of notes are at
/// size, the encoder allocates nothing for a note's begin, its changes and its end, in MPE and
/// in plain MIDI, a least length included.
#[test]
fn the_note_encoder_allocates_nothing_once_warm() {
    for mode in ["mpe", "plain"] {
        let mut s = NoteOutputJson::new("o", "notes", "port");
        s.mode = mode.into();
        s.least_length = 0.02;
        let mut enc = NoteEncoder::new(&s, 64);
        let mut out: Vec<MidiOut> = Vec::with_capacity(4096);
        enc.configure(&s, 0, &mut out);
        let mut play = |enc: &mut NoteEncoder, out: &mut Vec<MidiOut>, round: i64| {
            out.clear();
            let base = round * 1_000_000;
            for n in 0..16u32 {
                let v = NoteValues { pitch: 48.3 + n as f32, velocity: Some(0.7), bend: 0.0, pressure: 0.2, slide: 0.1, channel: 0.0 };
                enc.begin(n + 1, &v, base, out);
            }
            for step in 1..20i64 {
                for n in 0..16u32 {
                    let v = NoteValues { pitch: 48.3 + n as f32, velocity: None, bend: step as f32 * 0.05, pressure: 0.2 + step as f32 * 0.01, slide: 0.5, channel: 0.0 };
                    enc.change(n + 1, &v, base + step * 1_000, out);
                }
                out.clear();
            }
            for n in 0..16u32 {
                enc.end(n + 1, Some(0.4), base + 25_000, out);
            }
            enc.flush_due(base + 100_000, out);
            out.clear();
        };
        play(&mut enc, &mut out, 1);
        play(&mut enc, &mut out, 2);
        let (_, count) = counted(|| play(&mut enc, &mut out, 3));
        assert_eq!(count, 0, "{mode}: {count} allocations in a warm round of 16 notes");
    }
}

/// A graph of time that holds (Phase 4 rule 13): a tracked envelope, filters, keys and a
/// gradient, ticked at 100 a second, its streams living on in their tails. Once warm, records,
/// ticks and the ends of tails allocate nothing.
fn graph_route() -> (RouteRun, Schema) {
    let from = Schema::known("pitchedTouch").unwrap();
    let to = Schema::from_json(
        &serde_json::from_str(
            r#"{ "name": "lights", "fields": [
            { "name": "level", "type": "float", "mode": "changing" },
            { "name": "glow", "type": "float", "mode": "changing" },
            { "name": "tint", "type": "colour", "mode": "changing" },
            { "name": "where", "type": "vector3", "mode": "changing" } ] }"#,
        )
        .unwrap(),
    )
    .unwrap();
    let mut r = RouteJson::new("graph", EndJson::default(), EndJson::default());
    r.tail = 0.2;
    r.graph = Some(
        serde_json::from_str(
            r#"{ "nodes": [
            { "id": "source", "type": "source" }, { "id": "stream", "type": "stream" }, { "id": "destination", "type": "destination" },
            { "id": "env", "type": "trackedEnvelope", "options": { "attack": 0.02, "decay": 0.05, "sustain": 0.6, "release": 0.1, "track": true } },
            { "id": "sm", "type": "smooth" },
            { "id": "eu", "type": "oneEuro", "options": { "type": "vector3" } },
            { "id": "cv", "type": "curve", "options": { "in": [0, 1], "out": [0, 1] } },
            { "id": "gr", "type": "gradient" },
            { "id": "sp", "type": "speed" } ],
          "wires": [
            { "from": "source.distance", "to": "env.amplitude" },
            { "from": "env.value", "to": "destination.level" },
            { "from": "source.distance", "to": "sm.value" },
            { "from": "sm.value", "to": "cv.value" },
            { "from": "cv.value", "to": "destination.glow" },
            { "from": "env.weight", "to": "gr.value" },
            { "from": "gr.value", "to": "destination.tint" },
            { "from": "source.position", "to": "eu.value" },
            { "from": "eu.value", "to": "destination.where" },
            { "from": "source.distance", "to": "sp.value" },
            { "from": "sp.value", "to": "env.modulation" } ] }"#,
        )
        .unwrap(),
    );
    let run = RouteRun::new(&r, from.clone(), to);
    assert!(run.errors().is_empty(), "{:?}", run.errors());
    assert!(run.graph.time && run.graph.holds);
    (run, from)
}

#[test]
fn a_graph_route_of_time_allocates_nothing_once_warm() {
    let (mut run, from) = graph_route();
    let mut defaults = vec![0.0; from.width];
    from.write_defaults(&mut defaults);
    let mut table = StreamTable::new(defaults, 16);
    let mut out = OutFrame::new();
    let mut next = 1u32;
    let pressure = from.field("distance").unwrap().offset;
    let position = from.field("position").unwrap().offset;
    let mut changed = FieldSet::default();
    changed.insert(from.index("distance").unwrap());
    changed.insert(from.index("position").unwrap());
    let cycle = |run: &mut RouteRun, table: &mut StreamTable, out: &mut OutFrame, next: &mut u32, t0: i64| -> i64 {
        let mut t = t0;
        for s in 1..=16u32 {
            let slot = table.begin(s, t);
            table.slot_mut(slot).values[pressure] = 0.5;
            run.on_begin(s, t, &table.slot(slot).values, next, out);
        }
        for k in 0..30 {
            t += 5_000;
            for s in 1..=16u32 {
                let slot = table.get(s).unwrap();
                let x = (k as f32 * 0.03 + s as f32 * 0.07).fract();
                table.slot_mut(slot).values[pressure] = x;
                table.slot_mut(slot).values[position] = x;
                run.on_set(s, t, &table.slot(slot).values, &changed, out);
            }
            if k % 2 == 1 && run.tick_due(t) {
                run.on_tick(t, out);
            }
            out.clear();
        }
        for s in 1..=16u32 {
            let slot = table.get(s).unwrap();
            run.on_end(s, t, &table.slot(slot).values, 1, out);
            table.end(s);
        }
        // The tails: ticks until every stream has ended.
        while run.in_flight() > 0 {
            t += 10_000;
            run.on_tick(t, out);
            out.clear();
        }
        t + 10_000
    };
    let mut t = 0;
    for _ in 0..3 {
        t = cycle(&mut run, &mut table, &mut out, &mut next, t);
    }
    let ended = run.counters.ended;
    let (_, n) = counted(|| {
        for _ in 0..10 {
            t = cycle(&mut run, &mut table, &mut out, &mut next, t);
        }
    });
    assert_eq!(run.counters.ended - ended, 160);
    assert_eq!(run.counters.tail_cut, 0, "the release ends before the tail");
    assert_eq!(n, 0, "{n} allocations in ten warm rounds of a graph of time");
}
