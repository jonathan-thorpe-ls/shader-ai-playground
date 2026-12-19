//! The measurements of M13 (Docs/Link/Done/Phase3-ChannelsAndRouting.md §6, Design §24.10), in a
//! hub in the process, its peers on TCP on this machine, its note output on a scripted port
//! that stamps each message when it reaches it. Run in release:
//!
//! ```text
//! cargo test --release -p link-hub-core --test m13 -- --ignored --nocapture --test-threads 1
//! ```
//!
//! - a loop: a peer's stream through a route back to the same peer, from its send to its read;
//! - a contact to its bytes: a pitched strike from its send to its note-on at the port;
//! - the spread of note-ons: eight strikes in one frame, from the first note-on to the last;
//! - the rate before the first drop: sets through a route to a peer that reads, raised until
//!   the hub drops or refuses one.

use link_channels::{EndJson, HubChannelJson, NoteOutputJson, RouteJson, Schema};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);

fn start(backend: &ScriptedBackend) -> Hub {
    let c = HubConfig { name: "M13".into(), hub_id: 0x1313, port: 0, discovery: false, local_only: true, open_inputs: vec![], open_outputs: vec![], ..Default::default() };
    Hub::start(c, Arc::new(backend.clone())).unwrap()
}

fn connect(hub: &Hub, name: &str) -> Peer {
    let mut h = hello(role::CLIENT, name, "m13");
    h.peer_kind = Some(peer_kind::TOOL);
    Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), h, T).unwrap()
}

fn declare(p: &Peer, owner: &str, channel: &str, d: ChannelDescription) -> u16 {
    let name = format!("channel/{owner}/{channel}");
    p.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name: name.clone(), channel: Some(d) })).unwrap();
    p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::YOURS != 0 && e.flags & feed_flags::REMOVED == 0).map(|e| e.id),
        _ => None,
    })
    .unwrap_or_else(|| panic!("{name} not declared"))
}

fn wanted(p: &Peer, feed: u16) {
    p.wait_for(T, |f| match &f.body {
        Body::Demand(d) if f.feed == feed && d.wanted => Some(()),
        _ => None,
    })
    .expect("no demand");
}

fn route(name: &str, from: (&str, &str), to: (&str, &str)) -> RouteJson {
    RouteJson::new(name, EndJson { owner: from.0.into(), channel: from.1.into(), ..Default::default() }, EndJson { owner: to.0.into(), channel: to.1.into(), ..Default::default() })
}

/// Median, 99th percentile and worst, in microseconds.
fn summary(v: &mut [f64]) -> String {
    v.sort_by(|a, b| a.partial_cmp(b).unwrap());
    let at = |q: f64| v[((v.len() as f64 - 1.0) * q).round() as usize];
    format!("median {:.0} µs, p99 {:.0} µs, worst {:.0} µs over {}", at(0.5), at(0.99), v[v.len() - 1], v.len())
}

fn begin(stream: u32, fields: Vec<FieldValue>) -> StreamRecord {
    StreamRecord { kind: record_kind::BEGIN, stream, offset: 0, reason: 0, fields }
}

fn end(stream: u32) -> StreamRecord {
    StreamRecord { kind: record_kind::END, stream, offset: 0, reason: end_reason::RELEASED, fields: vec![] }
}

#[test]
#[ignore]
fn m13_a_loop_through_a_route() {
    let b = ScriptedBackend::new();
    let hub = start(&b);
    let p = connect(&hub, "Loop");
    let pointer = Schema::known("pointer").unwrap();
    let pad = declare(&p, "Loop", "pad", pointer.to_description(access::READABLE, 16));
    let echo = declare(&p, "Loop", "echo", pointer.to_description(access::WRITABLE, 16));
    hub.set_route(route("back", ("Loop", "pad"), ("Loop", "echo"))).unwrap();
    wanted(&p, pad);
    let x = pointer.index("position").unwrap() as u8;
    let mut delays = Vec::new();
    for i in 0..400u32 {
        let stream = i + 1;
        let t0 = Instant::now();
        p.send_on(pad, Body::Streams(Streams { base_time: p.hub_now(), records: vec![begin(stream, vec![FieldValue { index: x, values: vec![0.5, 0.5] }])] })).unwrap();
        let back = p.wait_for(T, |f| match &f.body {
            Body::Streams(s) if f.feed == echo && s.records.iter().any(|r| r.kind == record_kind::BEGIN) => Some(()),
            _ => None,
        });
        if back.is_some() {
            delays.push(t0.elapsed().as_secs_f64() * 1e6);
        }
        p.send_on(pad, Body::Streams(Streams { base_time: p.hub_now(), records: vec![end(stream)] })).unwrap();
        std::thread::sleep(Duration::from_millis(3));
    }
    assert!(delays.len() >= 390, "{} of 400 came back", delays.len());
    println!("M13 loop, a begin from a peer through a route back to it: {}", summary(&mut delays));
    hub.stop();
}

/// A peer sharing pitched strikes, and the hub's channel and output on a scripted port.
fn strikes_rig(b: &ScriptedBackend) -> (Hub, Peer, u16, Schema) {
    b.add_output("Synth");
    let hub = start(b);
    let p = connect(&hub, "Bars");
    let s = Schema::known("pitchedCollision").unwrap();
    let feed = declare(&p, "Bars", "strikes", s.to_description(access::READABLE, 64));
    hub.set_hub_channel(HubChannelJson::new("notes", "note")).unwrap();
    hub.set_note_output(NoteOutputJson::new("keys", "notes", "Synth")).unwrap();
    hub.make_note_route("strikes to notes", "Bars", "strikes", "notes").unwrap();
    wanted(&p, feed);
    let until = Instant::now() + T;
    while Instant::now() < until && !hub.summary().channels.note_outputs.first().is_some_and(|o| o.port_open) {
        std::thread::sleep(Duration::from_millis(5));
    }
    (hub, p, feed, s)
}

fn strike_fields(s: &Schema, pitch: f32) -> Vec<FieldValue> {
    let i = |n: &str| s.index(n).unwrap() as u8;
    vec![
        FieldValue { index: i("pitch"), values: vec![pitch] },
        FieldValue { index: i("momentum"), values: vec![1.0] },
        FieldValue { index: i("incidence"), values: vec![1.0] },
    ]
}

fn note_on_times(b: &ScriptedBackend, from: usize) -> Vec<Instant> {
    b.sent_times("Synth").into_iter().skip(from).filter(|(_, m)| m[0] & 0xF0 == 0x90).map(|(t, _)| t).collect()
}

#[test]
#[ignore]
fn m13_a_contact_to_its_bytes_and_the_spread_of_note_ons() {
    let b = ScriptedBackend::new();
    let (hub, p, feed, s) = strikes_rig(&b);
    let mut delays = Vec::new();
    for i in 0..400u32 {
        let stream = i + 1;
        let before = b.sent("Synth").len();
        let t0 = Instant::now();
        p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records: vec![begin(stream, strike_fields(&s, 48.0 + (i % 24) as f32))] })).unwrap();
        let until = Instant::now() + T;
        let mut got = None;
        while Instant::now() < until && got.is_none() {
            got = note_on_times(&b, before).first().copied();
            if got.is_none() {
                std::thread::sleep(Duration::from_micros(50));
            }
        }
        if let Some(t) = got {
            delays.push(t.duration_since(t0).as_secs_f64() * 1e6);
        }
        p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records: vec![end(stream)] })).unwrap();
        std::thread::sleep(Duration::from_millis(3));
    }
    assert!(delays.len() >= 390, "{} of 400 played", delays.len());
    println!("M13 a contact to its bytes, a pitched strike from its send to its note-on at the port: {}", summary(&mut delays));

    // Eight strikes in one frame, as a physics step that strikes eight bars sends them.
    let mut spreads = Vec::new();
    let mut firsts = Vec::new();
    let mut next = 10_000u32;
    for round in 0..200 {
        let before = b.sent("Synth").len();
        let records: Vec<StreamRecord> = (0..8u32).map(|k| begin(next + k, strike_fields(&s, 60.0 + k as f32))).collect();
        let t0 = Instant::now();
        p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records })).unwrap();
        let until = Instant::now() + T;
        let mut ons = Vec::new();
        while Instant::now() < until && ons.len() < 8 {
            ons = note_on_times(&b, before);
            if ons.len() < 8 {
                std::thread::sleep(Duration::from_micros(50));
            }
        }
        assert_eq!(ons.len(), 8, "round {round}");
        spreads.push(ons[7].duration_since(ons[0]).as_secs_f64() * 1e6);
        firsts.push(ons[0].duration_since(t0).as_secs_f64() * 1e6);
        let ends: Vec<StreamRecord> = (0..8u32).map(|k| end(next + k)).collect();
        p.send_on(feed, Body::Streams(Streams { base_time: p.hub_now(), records: ends })).unwrap();
        next += 8;
        std::thread::sleep(Duration::from_millis(3));
    }
    println!("M13 eight strikes in one frame, the first note-on after the send: {}", summary(&mut firsts));
    println!("M13 eight strikes in one frame, from the first note-on to the last: {}", summary(&mut spreads));
    let o = &hub.summary().channels.note_outputs[0];
    println!("M13 the output: {} notes, {} shared a channel, {} refused, {} dropped", o.counters.notes, o.counters.shared, o.counters.refused, o.counters.dropped);
    println!("M13 the hub's own figure, a note-on's time to its bytes given to the port's writer: median {} µs, p99 {} µs, worst {} µs over the last {}", o.delay.median, o.delay.p99, o.delay.worst, o.delay.count);
    assert!(o.delay.count > 0);
    hub.stop();
}

#[test]
#[ignore]
fn m13_the_rate_before_the_first_drop() {
    let b = ScriptedBackend::new();
    let hub = start(&b);
    let writer = connect(&hub, "Writer");
    let reader = Arc::new(connect(&hub, "Reader"));
    let pointer = Schema::known("pointer").unwrap();
    let streams = 64u32;
    let pad = declare(&writer, "Writer", "pad", pointer.to_description(access::READABLE, streams as u16));
    let echo = declare(&reader, "Reader", "echo", pointer.to_description(access::WRITABLE, streams as u16));
    hub.set_route(route("through", ("Writer", "pad"), ("Reader", "echo"))).unwrap();
    wanted(&writer, pad);
    // The reader reads all the time, as a scene does every frame.
    let received = Arc::new(AtomicU64::new(0));
    let stop = Arc::new(AtomicBool::new(false));
    let (r2, n2, s2) = (reader.clone(), received.clone(), stop.clone());
    let reading = std::thread::spawn(move || {
        while !s2.load(Ordering::Relaxed) {
            if let Some(f) = r2.recv(Duration::from_millis(10)) {
                if let Body::Streams(s) = &f.body {
                    if f.feed == echo {
                        n2.fetch_add(s.records.len() as u64, Ordering::Relaxed);
                    }
                }
            }
        }
    });
    let x = pointer.index("position").unwrap() as u8;
    let begins: Vec<StreamRecord> = (1..=streams).map(|k| begin(k, vec![FieldValue { index: x, values: vec![0.0, 0.0] }])).collect();
    writer.send_on(pad, Body::Streams(Streams { base_time: writer.hub_now(), records: begins })).unwrap();
    std::thread::sleep(Duration::from_millis(100));

    let mut first_drop = None;
    for rate in [6_400u64, 12_800, 25_600, 51_200, 102_400, 204_800, 409_600] {
        // A frame a millisecond, each a set of some of the streams, so many records a second.
        let per_frame = (rate / 1000) as usize;
        let before_received = received.load(Ordering::Relaxed);
        let before = hub.summary().channels;
        let dropped_before = before.channels.iter().find(|c| c.channel == "echo").map(|c| c.counters.dropped).unwrap_or(0);
        let start = Instant::now();
        let mut sent = 0u64;
        let mut value = 0.0f32;
        for ms in 0..1000u64 {
            value += 0.001;
            let records: Vec<StreamRecord> = (0..per_frame)
                .map(|k| StreamRecord { kind: record_kind::SET, stream: 1 + (k as u32 % streams), offset: 0, reason: 0, fields: vec![FieldValue { index: x, values: vec![value, k as f32] }] })
                .collect();
            sent += records.len() as u64;
            writer.send_on(pad, Body::Streams(Streams { base_time: writer.hub_now(), records })).unwrap();
            let due = start + Duration::from_millis(ms + 1);
            while Instant::now() < due {
                std::hint::spin_loop();
            }
        }
        std::thread::sleep(Duration::from_millis(200));
        let after = hub.summary().channels;
        let echo_counters = after.channels.iter().find(|c| c.channel == "echo").map(|c| c.counters.clone());
        let dropped = echo_counters.as_ref().map(|c| c.dropped).unwrap_or(0) - dropped_before;
        let r = &after.routes[0].counters;
        let got = received.load(Ordering::Relaxed) - before_received;
        println!(
            "M13 rate {rate}/s for 1 s ({:.2} s to send): sent {sent} sets in {} frames, the reader got {got} records; frames dropped for the reader {dropped}; route refused {}, stolen {}, held {}",
            start.elapsed().as_secs_f64(),
            1000,
            r.refused,
            r.stolen,
            r.held
        );
        if dropped > 0 && first_drop.is_none() {
            first_drop = Some(rate);
        }
    }
    println!("M13 the first rate with a drop: {first_drop:?}");
    stop.store(true, Ordering::Relaxed);
    reading.join().unwrap();
    hub.stop();
}
