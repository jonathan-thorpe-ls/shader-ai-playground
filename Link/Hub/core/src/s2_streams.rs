//! Spike S2, the hub's half (Phase 3 plan §8): what a streams frame of 10 and of 100 `touch`
//! streams costs the hub, every changing field set and six, read into its table alone (a
//! watch) and through a route that copies it to a second peer's channel. The client's half is
//! `LinkChannelSharesPerformanceTests` in Unity. Ignored by default; run in release:
//! `cargo test --release -p link-hub-core --lib s2_streams -- --ignored --nocapture`.

use link_channels::{EndJson, RouteJson, Schema};
use crate::channels::ChannelHub;
use link_protocol::channel::*;
use std::time::Instant;

const FRAMES: u32 = 2000;

fn run(streams: u32, every: bool, route: bool) -> (f64, usize, u64) {
    let touch = Schema::known("touch").unwrap();
    let mut hub = ChannelHub::new();
    hub.add(1, 1, "A", "touch", touch.to_description(access::READABLE, 128), None, true, 100, 0);
    hub.add(2, 2, "B", "touch", touch.to_description(access::WRITABLE, 128), None, true, 100, 0);
    if route {
        let end = |owner: &str| EndJson { owner: owner.into(), channel: "touch".into(), schema: Default::default() };
        let mut r = RouteJson::new("copy", end("A"), end("B"));
        r.streams = 128;
        hub.set_route(r, 0).unwrap();
    } else {
        hub.watch(Some(1));
    }
    let changing: Vec<(u8, usize)> = touch.fields.iter().enumerate().filter(|(_, f)| f.mode == field_mode::CHANGING).map(|(i, f)| (i as u8, f.width)).collect();
    let six: Vec<u8> = vec![0, 3, 4, 5, 20, 26];
    let set: Vec<(u8, usize)> = if every { changing.clone() } else { changing.iter().copied().filter(|(i, _)| six.contains(i)).collect() };
    let mut w = StreamsWriter::new();
    let mut seq = 0u32;
    let now = |k: u32| 1_000_000 + k as i64 * 10_000;
    w.begin_frame(1, seq, now(0));
    for s in 1..=streams {
        w.record(record_kind::BEGIN, s, now(0), 0);
    }
    hub.on_streams(1, 1, seq, &w.bytes()[8..], now(0));
    seq += 1;
    let mut frames: Vec<Vec<u8>> = Vec::new();
    for k in 1..=FRAMES {
        w.begin_frame(1, seq + k - 1, now(k));
        for s in 1..=streams {
            w.record(record_kind::SET, s, now(k), 0);
            for &(i, width) in &set {
                let v = [k as f32 * 0.001 + s as f32, 0.1, 0.2, 0.3];
                w.field(i, &v[..width]);
            }
        }
        frames.push(w.bytes()[8..].to_vec());
    }
    let bytes = frames[0].len() + 8;
    let started = Instant::now();
    for (k, body) in frames.iter().enumerate() {
        let k = k as u32 + 1;
        hub.on_streams(1, 1, seq + k - 1, body, now(k));
        hub.flush_due(now(k));
    }
    let elapsed = started.elapsed().as_secs_f64();
    let summary = hub.summary(now(FRAMES));
    let sets = summary.routes.first().map(|r| r.counters.sets).unwrap_or(0);
    (elapsed / FRAMES as f64, bytes, sets)
}

#[test]
#[ignore]
fn s2_the_cost_of_a_frame_of_touch() {
    let _ = run(100, true, true); // warm up
    for route in [false, true] {
        for streams in [10, 100] {
            for every in [true, false] {
                let (each, bytes, sets) = run(streams, every, route);
                println!(
                    "S2 hub: {streams} touch streams, {}, {}: {:.1} µs a frame ({:.2} µs a record), {bytes} bytes a frame, route sets {sets}",
                    if every { "every changing field (14)" } else { "six fields" },
                    if route { "through a route" } else { "into the table (watch)" },
                    each * 1e6,
                    each * 1e6 / streams as f64
                );
            }
        }
    }
}
