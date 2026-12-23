//! Spike S3 (plan §6): does a route worked out on a reading thread, and the timer of a route's
//! rate, move the hub delay of a MIDI message, as S4 of Phase 1 asked of summaries? Plays
//! notes one a millisecond to a subscribed peer while a second peer streams a channel through
//! a route into a third, and reads the hub delay of the notes. Ignored by default; run in
//! release:
//! `cargo test --release -p link-hub-core --test s3_routes -- --ignored --nocapture`.

use link_channels::{EndJson, RouteJson};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::channel::*;
use link_protocol::*;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);
const NOTES: usize = 3000;

#[derive(Clone, Copy)]
struct Load {
    name: &'static str,
    /// Streams in flight on the source; 0 for no route at all.
    streams: u32,
    /// The route's rate; 0 for none.
    rate: u32,
}

fn touchlike() -> ChannelDescription {
    use field_mode::*;
    use field_type::*;
    ChannelDescription {
        ranges: Vec::new(),
        access: access::READABLE,
        streams: 128,
        schema: "touch".into(),
        fields: vec![
            FieldDescription::new("source", ID, FIXED),
            FieldDescription::new("position", VECTOR3, CHANGING),
            FieldDescription::new("speed", FLOAT, CHANGING),
            FieldDescription::new("depth", FLOAT, CHANGING),
            FieldDescription::new("twist", FLOAT, CHANGING),
            FieldDescription::new("partSpeed", FLOAT, FINAL),
        ],
    }
}

fn lights() -> ChannelDescription {
    use field_mode::*;
    use field_type::*;
    ChannelDescription {
        ranges: Vec::new(),
        access: access::WRITABLE,
        streams: 128,
        schema: "lights".into(),
        fields: vec![
            FieldDescription::new("key", ID, FIXED),
            FieldDescription::new("where", VECTOR3, CHANGING),
            FieldDescription::new("level", FLOAT, CHANGING),
            FieldDescription::new("glow", FLOAT, CHANGING),
            FieldDescription::new("pitch", FLOAT, CHANGING),
            FieldDescription::new("fade", FLOAT, FINAL),
        ],
    }
}

fn declare(p: &Peer, owner: &str, channel: &str, d: ChannelDescription) -> u16 {
    let name = format!("channel/{owner}/{channel}");
    p.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name: name.clone(), channel: Some(d) })).unwrap();
    p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::YOURS != 0 && e.flags & feed_flags::REMOVED == 0).map(|e| e.id),
        _ => None,
    })
    .unwrap()
}

struct Result {
    delay: link_hub_core::stats::Summary,
    records_in: u64,
    sets_out: u64,
    held: u64,
}

fn run(load: Load) -> Result {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let config = HubConfig { name: "S3".into(), port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(20), ..Default::default() };
    let hub = Arc::new(Hub::start(config, Arc::new(ports.clone())).unwrap());
    let address = format!("127.0.0.1:{}", hub.address().port());
    let reader = Peer::connect(&address, hello(role::CLIENT, "reader", "s3"), T).unwrap();
    reader.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    reader
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "midi/in/Keys" && e.flags & feed_flags::SUBSCRIBED != 0).map(|_| ()),
            _ => None,
        })
        .expect("no feed");

    let running = Arc::new(AtomicBool::new(true));
    let mut workers = Vec::new();
    if load.streams > 0 {
        let left = Peer::connect(&address, hello(role::CLIENT, "Left", "s3"), T).unwrap();
        let right = Peer::connect(&address, hello(role::CLIENT, "Right", "s3"), T).unwrap();
        left.synchronise(3);
        let touch = declare(&left, "Left", "touch", touchlike());
        declare(&right, "Right", "lights", lights());
        let mut r = RouteJson::new("s3", EndJson { owner: "Left".into(), channel: "touch".into(), ..Default::default() }, EndJson { owner: "Right".into(), channel: "lights".into(), ..Default::default() });
        r.rate = load.rate;
        r.streams = 128;
        r.mapping = serde_json::from_value(serde_json::json!({ "assignments": [
            { "to": "key", "kind": "constant", "value": 60 },
            { "to": "where", "kind": "copy", "from": "position" },
            { "to": "level", "kind": "remap", "from": "speed", "in": [0, 2], "out": [0, 1] },
            { "to": "glow", "kind": "modulation", "base": { "from": "depth", "in": [0, 1], "out": [0, 1] },
              "modulators": [ { "from": "twist", "in": [0, 1], "out": [0, 1], "amount": 1, "op": "multiply" } ] },
            { "to": "pitch", "kind": "curve", "from": "position.x", "in": [0, 1], "out": [48, 72], "curve": { "type": "power", "exponent": 2 },
              "step": { "scale": { "root": 60, "degrees": [0, 2, 4, 5, 7, 9, 11] } } },
            { "to": "fade", "kind": "remap", "from": "partSpeed", "in": [0, 4], "out": [1, 0] } ] }))
        .unwrap();
        hub.set_route(r).unwrap();
        left.wait_for(T, |f| matches!(&f.body, Body::Demand(d) if f.feed == touch && d.wanted).then_some(())).expect("not wanted");
        // The source: every stream begun, then a set of four fields each 10 ms (100 a second,
        // the cap), as a scene steps them.
        let streams = load.streams;
        let source_running = running.clone();
        workers.push(std::thread::spawn(move || {
            let running = source_running;
            let begin: Vec<StreamRecord> = (1..=streams)
                .map(|s| StreamRecord { kind: record_kind::BEGIN, stream: s, offset: 0, reason: 0, fields: vec![FieldValue { index: 0, values: vec![s as f32] }] })
                .collect();
            left.send_on(touch, Body::Streams(Streams { base_time: left.hub_now(), records: begin })).unwrap();
            let start = Instant::now();
            let mut k = 0u64;
            while running.load(Ordering::Relaxed) {
                k += 1;
                while start.elapsed() < Duration::from_millis(k * 10) {
                    std::thread::sleep(Duration::from_micros(200));
                }
                let x = (k as f32 * 0.013).fract();
                let records = (1..=streams)
                    .map(|s| StreamRecord {
                        kind: record_kind::SET,
                        stream: s,
                        offset: 0,
                        reason: 0,
                        fields: vec![
                            FieldValue { index: 1, values: vec![x, 1.0 - x, s as f32 * 0.01] },
                            FieldValue { index: 2, values: vec![x * 2.0] },
                            FieldValue { index: 3, values: vec![x * 0.5] },
                            FieldValue { index: 4, values: vec![1.0 - x] },
                        ],
                    })
                    .collect();
                left.send_on(touch, Body::Streams(Streams { base_time: left.hub_now(), records })).unwrap();
            }
            left
        }));
        // The destination reads what it is sent, so that its queue never fills.
        let reading = running.clone();
        workers.push(std::thread::spawn(move || {
            while reading.load(Ordering::Relaxed) {
                let _ = right.recv(Duration::from_millis(50));
            }
            right
        }));
        std::thread::sleep(Duration::from_millis(200));
    }

    let notes = std::thread::spawn(move || {
        let mut got = 0;
        while got < NOTES {
            match reader.recv(T) {
                Some(Frame { body: Body::Events(_), .. }) => got += 1,
                Some(_) => {}
                None => break,
            }
        }
        (got, reader)
    });
    let start = Instant::now();
    for i in 0..NOTES {
        while start.elapsed() < Duration::from_micros(i as u64 * 1000) {
            std::hint::spin_loop();
        }
        ports.play("Keys", &[0x90, (i % 128) as u8, 1]);
    }
    let (got, _reader) = notes.join().unwrap();
    assert_eq!(got, NOTES, "the reader lost notes");
    let s = hub.summary();
    running.store(false, Ordering::Relaxed);
    for w in workers {
        let _ = w.join();
    }
    let delay = s.peers.iter().find(|p| p.name == "reader").unwrap().hub_delay;
    let (records_in, sets_out, held) = match s.channels.routes.first() {
        Some(r) => (s.channels.channels.iter().find(|c| c.channel == "touch").map(|c| c.counters.sets).unwrap_or(0), r.counters.sets, r.counters.held),
        None => (0, 0, 0),
    };
    Result { delay, records_in, sets_out, held }
}

#[test]
#[ignore]
fn s3_routes_and_the_router() {
    let _ = run(Load { name: "warm", streams: 0, rate: 0 });
    for load in [
        Load { name: "no route", streams: 0, rate: 0 },
        Load { name: "16 streams, no rate", streams: 16, rate: 0 },
        Load { name: "16 streams, rate 30", streams: 16, rate: 30 },
        Load { name: "100 streams, no rate", streams: 100, rate: 0 },
        Load { name: "100 streams, rate 30", streams: 100, rate: 30 },
    ] {
        let r = run(load);
        println!(
            "S3 {:<22} hub delay of a note: median {} us, p99 {} us, worst {} us over {}; sets in {}, sets out {}, held {}",
            load.name, r.delay.median, r.delay.p99, r.delay.worst, r.delay.count, r.records_in, r.sets_out, r.held
        );
    }
}
