//! M9 of Phase 2 (plan §6): the device's walk and observers on the open set, as a client of the
//! hub sees them, against Live's display tick and CPU, measured as spike S8 measured device A
//! (Design §18.7, rule 10): LinkSpike samples `average_process_usage` and its display ticks, and
//! AbletonOSC drives the same changes (volumes, pans, two sends, in turn).
//!
//! - The walk: a client subscribes to the whole tree; the device walks it again (§7.4 of
//!   LiveSession.md); the time until the client has every slot, the longest wait for
//!   LinkSpike's answer meanwhile (Live's main thread blocked), and the display ticks. Several
//!   runs, so that a walk that grows between runs is seen.
//! - Observing everything: Live's CPU at 0, 10, 100 and 1,000 changes a second, and the changes
//!   the client is told.
//! - D14's cost: a track added at the start of the set and deleted again, and one at the end,
//!   from LinkSpike's call to the client's tree whole again.
//!
//! It needs the hub, Live with the device on the master track, LinkSpike and AbletonOSC.

use crate::device::{live_offset, Client};
use crate::stats::summarise;
use crate::targets::{osc_message, Osc, Spike};
use crate::transport::raw_now;
use link_protocol::*;
use serde_json::json;
use std::net::UdpSocket;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

/// One answer of LinkSpike's `stats`: when it was asked and answered (raw clock), Live's
/// display ticks so far, Live's CPU and its peak.
#[derive(Clone, Copy)]
struct Sample {
    sent: f64,
    got: f64,
    ticks: f64,
    cpu: f64,
    peak: f64,
}

struct Monitor {
    samples: Arc<Mutex<Vec<Sample>>>,
    stop: Arc<AtomicBool>,
    thread: Option<std::thread::JoinHandle<()>>,
}

impl Monitor {
    fn start() -> Result<Monitor, String> {
        let mut spike = Spike::connect(Instant::now()).map_err(|e| format!("LinkSpike: {e}"))?;
        let samples = Arc::new(Mutex::new(Vec::new()));
        let stop = Arc::new(AtomicBool::new(false));
        let (s, st) = (samples.clone(), stop.clone());
        let thread = std::thread::spawn(move || {
            while !st.load(Ordering::SeqCst) {
                let sent = raw_now();
                let Ok((v, _, _)) = spike.request(json!({"op": "stats"}), || {}) else { break };
                let got = raw_now();
                let r = &v["result"];
                s.lock().unwrap().push(Sample { sent, got, ticks: r["update"].as_f64().unwrap_or(0.0), cpu: r["cpu"].as_f64().unwrap_or(0.0), peak: r["peak"].as_f64().unwrap_or(0.0) });
                std::thread::sleep(Duration::from_millis(50));
            }
        });
        Ok(Monitor { samples, stop, thread: Some(thread) })
    }

    fn between(&self, t0: f64, t1: f64) -> Vec<Sample> {
        self.samples.lock().unwrap().iter().copied().filter(|s| s.got >= t0 && s.sent <= t1).collect()
    }

    /// The longest wait for an answer, and the display ticks a second, over [t0, t1].
    fn blocked(&self, t0: f64, t1: f64) -> (f64, f64) {
        let s = self.between(t0, t1);
        let wait = s.iter().map(|x| x.got - x.sent).fold(0.0, f64::max) * 1000.0;
        let ticks = match (s.first(), s.last()) {
            (Some(a), Some(b)) if b.got > a.got => (b.ticks - a.ticks) / (b.got - a.got),
            _ => f64::NAN,
        };
        (wait, ticks)
    }

    fn stop(mut self) {
        self.stop.store(true, Ordering::SeqCst);
        if let Some(t) = self.thread.take() {
            let _ = t.join();
        }
    }
}

fn subscribe(c: &Client, on: bool) -> Result<(), String> {
    let body = if on { Body::Subscribe(Subscribe { pattern: "live/**".into(), paths: vec![] }) } else { Body::Unsubscribe { pattern: "live/**".into() } };
    c.peer.send_connection(body).map_err(|e| e.to_string())
}

fn tracks_in(store: &link_hub_core::state::StateStore) -> usize {
    store.find("tracks").map(|id| store.children_of(id).len()).unwrap_or(0)
}

pub fn run(hub: &str, runs: usize, quick: bool) -> Result<Vec<String>, String> {
    let mut lines = Vec::new();
    let mut spike = Spike::connect(Instant::now()).map_err(|e| format!("LinkSpike: {e}"))?;
    let (offset, transit) = live_offset(&mut spike)?;
    let count = |spike: &mut Spike, what: &str| -> Result<usize, String> { Ok(spike.request(json!({"op": "get", "path": what}), || {})?.0["result"].as_array().map(|a| a.len()).unwrap_or(0)) };
    let n = count(&mut spike, "song.tracks")?;
    let m = count(&mut spike, "song.scenes")?;
    note(&mut lines, format!("the set: {n} tracks, {m} scenes; Live's clock offset found within {transit}"));
    let last_slot = |tracks: usize| format!("tracks/{}/clips/{}/has_clip", tracks - 1, m - 1);
    let monitor = Monitor::start()?;
    std::thread::sleep(Duration::from_millis(1000));

    // The walk, several times.
    let mut c = Client::connect(hub)?;
    for r in 0..runs {
        if r > 0 {
            subscribe(&c, true)?;
        }
        let t0 = raw_now();
        let want = last_slot(n);
        let t1 = c.wait_for(Duration::from_secs(900), |s, t, f| (matches!(f.body, Body::Snapshot { .. }) && s.find(&want).is_some()).then_some(t))?;
        std::thread::sleep(Duration::from_millis(300));
        let (wait, ticks) = monitor.blocked(t0, t1);
        note(&mut lines, format!(
            "walk {}: {} nodes in {:.0} ms from the subscription; the longest wait for LinkSpike's answer meanwhile {wait:.0} ms; display ticks {ticks:.1} a second",
            r + 1,
            c.store.len(),
            (t1 - t0) * 1000.0
        ));
        if r + 1 < runs {
            subscribe(&c, false)?;
            std::thread::sleep(Duration::from_millis(2500));
        }
    }

    // Observing everything: the changes AbletonOSC drives, as S8 drove them.
    let udp = UdpSocket::bind("127.0.0.1:0").map_err(|e| e.to_string())?;
    for rate in if quick { vec![] } else { vec![0u32, 10, 100, 1000] } {
        let t0 = raw_now();
        let start = Instant::now();
        let mut k = 0u64;
        let mut told = 0usize;
        while start.elapsed() < Duration::from_secs(5) {
            if rate > 0 && start.elapsed().as_secs_f64() >= k as f64 / rate as f64 {
                let (track, which) = ((k as usize) % n, (k as usize / n) % 4);
                let v = 0.3 + 0.4 * ((k as usize / (n * 4)) % 2) as f32;
                let msg = match which {
                    0 => osc_message("/live/track/set/volume", &[Osc::I(track as i32), Osc::F(v)]),
                    1 => osc_message("/live/track/set/panning", &[Osc::I(track as i32), Osc::F(v - 0.5)]),
                    _ => osc_message("/live/track/set/send", &[Osc::I(track as i32), Osc::I(which as i32 - 2), Osc::F(v)]),
                };
                udp.send_to(&msg, "127.0.0.1:11000").map_err(|e| e.to_string())?;
                k += 1;
                continue;
            }
            while let Ok((_, f)) = c.frames.try_recv() {
                if let Body::Changes { revision, records } = &f.body {
                    told += records.iter().filter(|r| matches!(r, Record::Set { .. })).count();
                    c.store.apply_changes(*revision, records);
                }
            }
            std::thread::sleep(Duration::from_micros(200));
        }
        std::thread::sleep(Duration::from_millis(300));
        while let Ok((_, f)) = c.frames.try_recv() {
            if let Body::Changes { revision, records } = &f.body {
                told += records.iter().filter(|r| matches!(r, Record::Set { .. })).count();
                c.store.apply_changes(*revision, records);
            }
        }
        let s = monitor.between(t0, raw_now());
        let cpu = s.iter().map(|x| x.cpu).sum::<f64>() / s.len().max(1) as f64;
        let peak = s.iter().map(|x| x.peak).fold(0.0, f64::max);
        let (_, ticks) = monitor.blocked(t0, raw_now());
        note(&mut lines, format!("observing all, {rate:>4} a second: {k} sets, {told} values told to the client; Live's CPU {cpu:.1} % (peak {peak:.1} %); display ticks {ticks:.1} a second"));
    }

    // D14: a track added at the start, deleted, and one added at the end.
    for (what, call, args, expect) in [
        ("a track added at the start", "song.create_midi_track", json!([0]), n + 1),
        ("that track deleted", "song.delete_track", json!([0]), n),
        ("a track added at the end", "song.create_midi_track", json!([-1]), n + 1),
        ("that track deleted", "song.delete_track", json!([n]), n),
    ] {
        let (v, _, _) = spike.request(json!({"op": "call", "path": call, "args": args}), || {})?;
        if let Some(e) = v.get("error") {
            return Err(format!("{call}: {e}"));
        }
        let start = v["start"].as_f64().ok_or("LinkSpike gave no start")? - offset;
        let in_live = (v["done"].as_f64().unwrap_or(0.0) - v["start"].as_f64().unwrap_or(0.0)) * 1000.0;
        let mut records = 0usize;
        let mut frames = 0usize;
        let want = last_slot(expect);
        let waited = c.wait_for(Duration::from_secs(300), |s, t, f| {
            if let Body::Changes { records: r, .. } = &f.body {
                records += r.len();
                frames += 1;
            }
            (tracks_in(s) == expect && s.find(&want).is_some()).then_some(t)
        });
        let t1 = match waited {
            Ok(t) => t,
            Err(e) => {
                let names: Vec<String> = (0..3).map(|i| format!("{:?}", c.value(&format!("tracks/{i}/name")))).collect();
                return Err(format!(
                    "{what}: {e}; the client has {} tracks ({expect} expected), {want} {}, {} nodes, {frames} changes frame(s) of {records} records; tracks 0 to 2 named {}",
                    tracks_in(&c.store),
                    if c.store.find(&want).is_some() { "found" } else { "missing" },
                    c.store.len(),
                    names.join(", ")
                ));
            }
        };
        let (wait, _) = monitor.blocked(start, t1);
        note(&mut lines, format!(
            "{what}: Live's call took {in_live:.0} ms; the client's tree whole again {:.0} ms after it started, in {frames} changes frame(s) of {records} records; the longest wait for LinkSpike meanwhile {wait:.0} ms",
            (t1 - start) * 1000.0
        ));
        std::thread::sleep(Duration::from_millis(1500));
    }
    let all: Vec<f64> = monitor.samples.lock().unwrap().iter().map(|x| (x.got - x.sent) * 1000.0).collect();
    note(&mut lines, format!("LinkSpike's answers over the whole run: {}", summarise(&all)));
    monitor.stop();
    Ok(lines)
}

/// A line of the report, printed at once: a long run that fails keeps what it found.
fn note(lines: &mut Vec<String>, s: String) {
    eprintln!("{s}");
    lines.push(s);
}
