//! Spike S4 of Link Phase 4 (Docs/Link/Done/Phase4-MappingGraphs.md §5.13), kept as a record: does
//! ticking graphs move the hub delay of a MIDI message? At M1 there is no graph engine yet, so
//! a stand-in does the work of one: a program of twenty nodes (arithmetic, a remap, a power, an
//! exponential smoother, an envelope stage) over a row of floats, for each of a hundred streams,
//! a hundred times a second, under a lock of its own, on a thread of its own, as `link-routes`
//! will. Notes are played one a millisecond meanwhile and their hub delay read, as Phase 3's S3
//! did. Ignored by default; run in release:
//! `cargo test --release -p link-hub-core --test s4_ticks -- --ignored --nocapture`.
//!
//! At M4 the same is measured with the engine itself (`s4_real_ticks_and_the_midi_path`): a peer
//! shares a channel with a hundred streams in flight, a route works a graph of twenty nodes of
//! time on them, and the hub's own `link-routes` thread ticks it at 100 a second and sends the
//! sets to a second peer, while the notes are played.

use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::*;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);
const NOTES: usize = 3000;

#[derive(Clone, Copy)]
enum Op {
    Add(usize, usize),
    Mul(usize, usize),
    Remap(usize, f32, f32, f32, f32),
    Pow(usize, f32),
    Smooth(usize, usize),
    Attack(usize, f32),
}

/// Twenty nodes, each writing the next place of the row; the state row holds the smoother's.
fn program() -> Vec<Op> {
    let mut p = Vec::new();
    for k in 0..4 {
        p.push(Op::Remap(k, 0.0, 2.0, 0.0, 1.0));
        p.push(Op::Pow(8 + 5 * k, 0.5));
        p.push(Op::Mul(9 + 5 * k, k + 1));
        p.push(Op::Smooth(10 + 5 * k, k));
        p.push(if k % 2 == 0 { Op::Attack(11 + 5 * k, 0.3) } else { Op::Add(11 + 5 * k, k) });
    }
    p
}

fn evaluate(p: &[Op], row: &mut [f32], state: &mut [f32], age: f32, dt: f32) {
    for (i, op) in p.iter().enumerate() {
        let out = 8 + i;
        row[out] = match *op {
            Op::Add(a, b) => row[a] + row[b],
            Op::Mul(a, b) => row[a] * row[b],
            Op::Remap(a, i0, i1, o0, o1) => o0 + ((row[a] - i0) / (i1 - i0)).clamp(0.0, 1.0) * (o1 - o0),
            Op::Pow(a, e) => row[a].max(0.0).powf(e),
            Op::Smooth(a, s) => {
                let k = 1.0 - (-dt / 0.05).exp();
                state[s] += (row[a] - state[s]) * k;
                state[s]
            }
            Op::Attack(a, t) => row[a] * (age / t).min(1.0).powf(3.0),
        };
    }
}

fn run(ticking: bool) -> (link_hub_core::stats::Summary, f64) {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let config = HubConfig { name: "S4".into(), port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(20), ..Default::default() };
    let hub = Arc::new(Hub::start(config, Arc::new(ports.clone())).unwrap());
    let address = format!("127.0.0.1:{}", hub.address().port());
    let reader = Peer::connect(&address, hello(role::CLIENT, "reader", "s4"), T).unwrap();
    reader.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    reader
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "midi/in/Keys" && e.flags & feed_flags::SUBSCRIBED != 0).map(|_| ()),
            _ => None,
        })
        .expect("no feed");
    let running = Arc::new(AtomicBool::new(true));
    let cost = Arc::new(Mutex::new(Vec::<f64>::new()));
    let ticker = ticking.then(|| {
        let (running, cost) = (running.clone(), cost.clone());
        std::thread::spawn(move || {
            let p = program();
            let lock = Mutex::new((vec![vec![0.5f32; 8 + 20]; 100], vec![vec![0.0f32; 4]; 100]));
            let start = Instant::now();
            let mut k = 0u64;
            while running.load(Ordering::Relaxed) {
                k += 1;
                while start.elapsed() < Duration::from_millis(k * 10) {
                    std::thread::sleep(Duration::from_micros(200));
                }
                let t0 = Instant::now();
                let mut g = lock.lock().unwrap();
                let (rows, states) = &mut *g;
                let age = start.elapsed().as_secs_f32();
                for (row, state) in rows.iter_mut().zip(states.iter_mut()) {
                    row[0] = (age * 1.7).fract() * 2.0;
                    evaluate(&p, row, state, age.fract(), 0.01);
                }
                std::hint::black_box(&rows[0][27]);
                drop(g);
                cost.lock().unwrap().push(t0.elapsed().as_secs_f64() * 1e6);
            }
        })
    });
    std::thread::sleep(Duration::from_millis(100));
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
    let (got, _r) = notes.join().unwrap();
    assert_eq!(got, NOTES);
    let s = hub.summary();
    running.store(false, Ordering::Relaxed);
    if let Some(t) = ticker {
        t.join().unwrap();
    }
    let mut c = cost.lock().unwrap().clone();
    c.sort_by(|a, b| a.partial_cmp(b).unwrap());
    let median_tick = if c.is_empty() { 0.0 } else { c[c.len() / 2] };
    (s.peers.iter().find(|p| p.name == "reader").unwrap().hub_delay, median_tick)
}

#[test]
#[ignore]
fn s4_ticks_and_the_midi_path() {
    let _ = run(false);
    for ticking in [false, true, false, true] {
        let (d, tick) = run(ticking);
        println!(
            "S4 {:<28} hub delay of a note: median {} us, p99 {} us, worst {} us over {}; a tick of 100 streams: median {:.1} us ({:.3} us an evaluation of 20 nodes)",
            if ticking { "100 streams ticked at 100 Hz" } else { "no tick" },
            d.median, d.p99, d.worst, d.count, tick, tick / 100.0
        );
    }
}

/// Twenty nodes of the catalogue, four chains of five, each to a field of the destination.
fn real_graph() -> serde_json::Value {
    // Each chain is fed by the stream's age, beside its source field, so that every tick moves
    // every field and sends a set.
    let mut nodes = vec![serde_json::json!({ "id": "source", "type": "source" }), serde_json::json!({ "id": "stream", "type": "stream" }), serde_json::json!({ "id": "destination", "type": "destination" })];
    let mut wires = Vec::new();
    for k in 0..4 {
        let f = ["a", "b", "c", "d"][k];
        nodes.push(serde_json::json!({ "id": format!("r{k}"), "type": "remap", "options": { "in": [0, 100], "out": [0, 1] } }));
        nodes.push(serde_json::json!({ "id": format!("p{k}"), "type": "curve", "options": { "shape": "power", "exponent": 0.5, "in": [0, 1], "out": [0, 1] } }));
        nodes.push(serde_json::json!({ "id": format!("m{k}"), "type": "multiply" }));
        wires.push(serde_json::json!({ "from": format!("source.{f}"), "to": format!("m{k}.b") }));
        nodes.push(serde_json::json!({ "id": format!("s{k}"), "type": "smooth" }));
        if k % 2 == 0 {
            nodes.push(serde_json::json!({ "id": format!("e{k}"), "type": "trackedEnvelope", "options": { "track": true, "holds": false } }));
            wires.push(serde_json::json!({ "from": format!("s{k}.value"), "to": format!("e{k}.amplitude") }));
            wires.push(serde_json::json!({ "from": format!("e{k}.value"), "to": format!("destination.{f}") }));
        } else {
            nodes.push(serde_json::json!({ "id": format!("e{k}"), "type": "add", "inputs": { "b": 0.25 } }));
            wires.push(serde_json::json!({ "from": format!("s{k}.value"), "to": format!("e{k}.a") }));
            wires.push(serde_json::json!({ "from": format!("e{k}.value"), "to": format!("destination.{f}") }));
        }
        wires.push(serde_json::json!({ "from": "stream.age", "to": format!("r{k}.value") }));
        wires.push(serde_json::json!({ "from": format!("r{k}.value"), "to": format!("p{k}.value") }));
        wires.push(serde_json::json!({ "from": format!("p{k}.value"), "to": format!("m{k}.a") }));
        wires.push(serde_json::json!({ "from": format!("m{k}.value"), "to": format!("s{k}.value") }));
    }
    serde_json::json!({ "nodes": nodes, "wires": wires })
}

fn four_floats(access: u8, name: &str) -> channel::ChannelDescription {
    use channel::*;
    ChannelDescription {
        ranges: Vec::new(),
        access,
        streams: 128,
        schema: name.into(),
        fields: ["a", "b", "c", "d"].iter().map(|n| FieldDescription::new(n, field_type::FLOAT, field_mode::CHANGING)).collect(),
    }
}

fn declare(p: &Peer, owner: &str, channel: &str, d: channel::ChannelDescription) -> u16 {
    let name = format!("channel/{owner}/{channel}");
    p.send_connection(Body::Declare(Declare { kind: FeedKind::Channel as u8, flags: 0, name: name.clone(), channel: Some(d) })).unwrap();
    p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::YOURS != 0 && e.flags & feed_flags::REMOVED == 0).map(|e| e.id),
        _ => None,
    })
    .unwrap()
}

/// The hub delay of a note while the hub ticks a route of `streams` streams through the real
/// engine (none when 0), and the sets the second peer got a second.
fn run_real(streams: u32) -> (link_hub_core::stats::Summary, f64) {
    use channel::*;
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let config = HubConfig { name: "S4".into(), port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(20), ..Default::default() };
    let hub = Arc::new(Hub::start(config, Arc::new(ports.clone())).unwrap());
    let address = format!("127.0.0.1:{}", hub.address().port());
    let reader = Peer::connect(&address, hello(role::CLIENT, "reader", "s4"), T).unwrap();
    reader.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    reader
        .wait_for(T, |f| match &f.body {
            Body::FeedList(l) => l.entries.iter().find(|e| e.name == "midi/in/Keys" && e.flags & feed_flags::SUBSCRIBED != 0).map(|_| ()),
            _ => None,
        })
        .expect("no feed");
    let running = Arc::new(AtomicBool::new(true));
    let sets = Arc::new(Mutex::new(0u64));
    let mut keep = Vec::new();
    if streams > 0 {
        let left = Peer::connect(&address, hello(role::CLIENT, "Left", "s4"), T).unwrap();
        let right = Peer::connect(&address, hello(role::CLIENT, "Right", "s4"), T).unwrap();
        left.synchronise(3);
        let from = declare(&left, "Left", "pad", four_floats(access::READABLE, "four"));
        let to = declare(&right, "Right", "lights", four_floats(access::WRITABLE, "four"));
        let mut r = link_hub_core::link_channels::RouteJson::new("s4", link_hub_core::link_channels::EndJson { owner: "Left".into(), channel: "pad".into(), ..Default::default() }, link_hub_core::link_channels::EndJson { owner: "Right".into(), channel: "lights".into(), ..Default::default() });
        r.streams = 128;
        r.graph = Some(serde_json::from_value(real_graph()).unwrap());
        hub.set_route(r).unwrap();
        assert!(hub.summary().channels.routes[0].bound);
        let g = hub.route_graph("s4").unwrap();
        assert!(g.errors.is_empty() && g.time && g.order.len() == 20, "{:?} {}", g.errors, g.order.len());
        std::thread::sleep(Duration::from_millis(50));
        let records = (1..=streams).map(|s| StreamRecord { kind: record_kind::BEGIN, stream: s, offset: 0, reason: 0, fields: (0..4).map(|i| FieldValue { index: i, values: vec![0.3 + 0.01 * s as f32] }).collect() }).collect();
        left.send_on(from, Body::Streams(Streams { base_time: left.hub_now(), records })).unwrap();
        let (running2, sets2) = (running.clone(), sets.clone());
        keep.push(std::thread::spawn(move || {
            while running2.load(Ordering::Relaxed) {
                if let Some(Frame { body: Body::Streams(s), feed, .. }) = right.recv(Duration::from_millis(50)) {
                    if feed == to {
                        *sets2.lock().unwrap() += s.records.iter().filter(|r| r.kind == record_kind::SET).count() as u64;
                    }
                }
            }
            drop(left);
        }));
        std::thread::sleep(Duration::from_millis(300));
        assert_eq!(hub.summary().channels.routes[0].streams, streams as usize);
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
    *sets.lock().unwrap() = 0;
    for i in 0..NOTES {
        while start.elapsed() < Duration::from_micros(i as u64 * 1000) {
            std::hint::spin_loop();
        }
        ports.play("Keys", &[0x90, (i % 128) as u8, 1]);
    }
    let (got, _r) = notes.join().unwrap();
    assert_eq!(got, NOTES);
    let per_second = *sets.lock().unwrap() as f64 / start.elapsed().as_secs_f64();
    let s = hub.summary();
    running.store(false, Ordering::Relaxed);
    for k in keep {
        k.join().unwrap();
    }
    (s.peers.iter().find(|p| p.name == "reader").unwrap().hub_delay, per_second)
}

/// The cost of one tick of a hundred streams through the twenty nodes, the engine alone.
fn tick_cost() -> f64 {
    use link_hub_core::link_channels::*;
    let four = Schema::from_json(&serde_json::from_value(serde_json::json!({ "name": "four", "fields": [
        { "name": "a", "type": "float", "mode": "changing" }, { "name": "b", "type": "float", "mode": "changing" },
        { "name": "c", "type": "float", "mode": "changing" }, { "name": "d", "type": "float", "mode": "changing" } ] })).unwrap()).unwrap();
    let mut r = RouteJson::new("s4", EndJson::default(), EndJson::default());
    r.streams = 128;
    r.graph = Some(serde_json::from_value(real_graph()).unwrap());
    let mut run = RouteRun::new(&r, four.clone(), four.clone());
    let mut out = OutFrame::new();
    let mut next = 1;
    for s in 1..=100u32 {
        run.on_begin(s, 0, &[0.3 + 0.01 * s as f32; 4], &mut next, &mut out);
    }
    out.clear();
    let mut costs = Vec::new();
    for k in 1..=2000i64 {
        let t0 = Instant::now();
        run.on_tick(k * 10_000, &mut out);
        costs.push(t0.elapsed().as_secs_f64() * 1e6);
        out.clear();
    }
    costs.sort_by(|a, b| a.partial_cmp(b).unwrap());
    costs[costs.len() / 2]
}

#[test]
#[ignore]
fn s4_real_ticks_and_the_midi_path() {
    let tick = tick_cost();
    println!("S4 (engine) a tick of 100 streams through 20 nodes, encoding included: median {tick:.1} us ({:.3} us a stream)", tick / 100.0);
    let _ = run_real(0);
    for streams in [0, 100, 0, 100] {
        let (d, sets) = run_real(streams);
        println!(
            "S4 (engine) {:<34} hub delay of a note: median {} us, p99 {} us, worst {} us over {}; {:.0} sets a second sent",
            if streams > 0 { "100 streams ticked at 100 Hz by the hub" } else { "no route" },
            d.median, d.p99, d.worst, d.count, sets
        );
    }
}
