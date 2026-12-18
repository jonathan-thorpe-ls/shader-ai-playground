//! Spike S4, second half (plan §5.1): how many summaries a second the core can give a window
//! without cost to the router. Ignored by default; run in release:
//! `cargo test --release -p link-hub-core --test s4_summaries -- --ignored --nocapture`.

use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::*;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);
const NOTES: usize = 3000;

struct Run {
    rate: u32,
    delay: link_hub_core::stats::Summary,
    summaries: u64,
    cost: Vec<u64>,
    json_bytes: usize,
}

/// Plays NOTES messages one a millisecond to a subscribed peer while another thread takes a
/// summary (as JSON, as the window gets it) `rate` times a second; returns the hub delay.
fn run(rate: u32) -> Run {
    let ports = ScriptedBackend::new();
    ports.add_input("Keys");
    let config = HubConfig { name: "S4".into(), port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(20), ..Default::default() };
    let hub = Arc::new(Hub::start(config, Arc::new(ports.clone())).unwrap());
    let peer = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), hello(role::CLIENT, "reader", "s4"), T).unwrap();
    peer.send_connection(Body::Subscribe(Subscribe { pattern: "midi/in/*".into(), paths: vec![] })).unwrap();
    peer.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == "midi/in/Keys" && e.flags & feed_flags::SUBSCRIBED != 0).map(|_| ()),
        _ => None,
    })
    .expect("no feed");
    // Some clients' statistics, so that the summary is of a realistic size.
    let stats = ClientStatistics { offset: 5, gaps: 0, round_trip: Measure { count: 4, median: 200, p99: 250, worst: 250 }, ..Default::default() };
    peer.send_connection(Body::ClientStatistics(stats)).unwrap();

    let running = Arc::new(AtomicBool::new(true));
    let taken = Arc::new(AtomicU64::new(0));
    let window = {
        let (hub, running, taken) = (hub.clone(), running.clone(), taken.clone());
        std::thread::spawn(move || {
            let mut cost = Vec::new();
            let mut bytes = 0;
            while rate > 0 && running.load(Ordering::Relaxed) {
                let t = Instant::now();
                let s = hub.summary();
                bytes = serde_json::to_string(&s).unwrap().len();
                cost.push(t.elapsed().as_micros() as u64);
                taken.fetch_add(1, Ordering::Relaxed);
                std::thread::sleep(Duration::from_micros(1_000_000 / rate as u64));
            }
            (cost, bytes)
        })
    };
    let reader = std::thread::spawn(move || {
        let mut got = 0;
        while got < NOTES {
            match peer.recv(T) {
                Some(Frame { body: Body::Events(_), .. }) => got += 1,
                Some(_) => {}
                None => break,
            }
        }
        (got, peer)
    });
    let start = Instant::now();
    for i in 0..NOTES {
        // One a millisecond, by the clock, as a busy player would give.
        while start.elapsed() < Duration::from_micros(i as u64 * 1000) {
            std::hint::spin_loop();
        }
        ports.play("Keys", &[0x90, (i % 128) as u8, 1]);
    }
    let (got, _peer) = reader.join().unwrap();
    running.store(false, Ordering::Relaxed);
    let (mut cost, json_bytes) = window.join().unwrap();
    assert_eq!(got, NOTES, "the peer lost messages");
    let delay = hub.summary().peers[0].hub_delay;
    cost.sort();
    Run { rate, delay, summaries: taken.load(Ordering::Relaxed), cost, json_bytes }
}

fn rank(v: &[u64], p: f64) -> u64 {
    if v.is_empty() {
        return 0;
    }
    v[((p * v.len() as f64).ceil() as usize).clamp(1, v.len()) - 1]
}

#[test]
#[ignore]
fn s4_summaries_and_the_router() {
    let _ = run(0); // warm up
    for rate in [0, 10, 30, 100, 1000] {
        let r = run(rate);
        println!(
            "S4 summaries {:>4}/s ({:>5} taken): hub delay median {} us, p99 {} us, worst {} us over {}; summary+JSON {} bytes, median {} us, p99 {} us, worst {} us",
            r.rate,
            r.summaries,
            r.delay.median,
            r.delay.p99,
            r.delay.worst,
            r.delay.count,
            r.json_bytes,
            rank(&r.cost, 0.5),
            rank(&r.cost, 0.99),
            r.cost.last().copied().unwrap_or(0)
        );
    }
}
