//! The Link device as a client of the hub sees it (plan §5.11, M8 and M10): the device's tree
//! through the hub, and the delays through Live.
//!
//! - A change made in Live, by LinkSpike, to a client of the hub. LinkSpike stamps the request
//!   it serves with Python's `perf_counter`, which on macOS is `mach_absolute_time`, the clock
//!   the bench reads here (`CLOCK_UPTIME_RAW`): no offset to estimate.
//! - A command of a client to its answer, and to its change told back, on the bench's clock.
//!
//! It needs the hub, Live with the test set and the device on its master track, and LinkSpike.

use crate::stats::summarise;
use crate::targets::Spike;
use crate::transport::raw_now;
use link_hub_core::peer::{hello, Peer};
use link_hub_core::state::StateStore;
use link_protocol::*;
use serde_json::json;
use std::sync::mpsc::{channel, Receiver};
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(5);

pub struct Client {
    pub peer: Arc<Peer>,
    /// Frames with their arrival on the raw clock, seconds.
    pub frames: Receiver<(f64, Frame)>,
    pub store: StateStore,
    pub feed: u16,
}

impl Client {
    pub fn connect(hub: &str) -> Result<Client, String> {
        Client::connect_to(hub, vec![])
    }

    /// A client that asks for these paths of the device's feeds (all when empty).
    pub fn connect_to(hub: &str, paths: Vec<String>) -> Result<Client, String> {
        let peer = Arc::new(Peer::connect(hub, hello(role::CLIENT, "link-bench device", "link-bench"), Duration::from_secs(2)).map_err(|e| format!("no hub at {hub}: {e}"))?);
        peer.send_connection(Body::Subscribe(Subscribe { pattern: "live/**".into(), paths })).map_err(|e| e.to_string())?;
        let (tx, rx) = channel();
        let p = peer.clone();
        std::thread::spawn(move || {
            while p.is_connected() {
                if let Some(f) = p.recv(Duration::from_millis(100)) {
                    if tx.send((raw_now(), f)).is_err() {
                        break;
                    }
                }
            }
        });
        Ok(Client { peer, frames: rx, store: StateStore::new(), feed: 0 })
    }

    /// The next frame that `f` takes, the tree kept up to date on the way.
    pub fn wait<R>(&mut self, f: impl FnMut(&StateStore, f64, &Frame) -> Option<R>) -> Result<R, String> {
        self.wait_for(T, f)
    }

    /// As `wait`, for at most `limit`.
    pub fn wait_for<R>(&mut self, limit: Duration, mut f: impl FnMut(&StateStore, f64, &Frame) -> Option<R>) -> Result<R, String> {
        let until = Instant::now() + limit;
        while Instant::now() < until {
            let Ok((t, frame)) = self.frames.recv_timeout(Duration::from_millis(50)) else { continue };
            match &frame.body {
                Body::Snapshot { revision, records } => {
                    self.feed = frame.feed;
                    self.store.apply_snapshot(*revision, records);
                }
                Body::Changes { revision, records } => {
                    self.store.apply_changes(*revision, records);
                }
                _ => {}
            }
            if let Some(r) = f(&self.store, t, &frame) {
                return Ok(r);
            }
        }
        Err(format!("nothing came in {:.0} s", limit.as_secs_f64()))
    }

    pub fn value(&self, path: &str) -> Option<Value> {
        self.store.find(path).map(|id| self.store.nodes[&id].value.clone())
    }
}

fn float(v: Option<Value>) -> Option<f64> {
    match v {
        Some(Value::Float(f)) => Some(f),
        Some(Value::Int(i)) => Some(i as f64),
        _ => None,
    }
}

/// Live's Python clock (perf_counter) minus the raw clock, and the replies' transits beyond the
/// shortest. Live's Python clock counts mach_absolute_time's ticks from another origin, and Live's
/// Python 3.7 has neither clock_gettime nor ctypes to read the raw clock. LinkSpike stamps `done`
/// and writes its reply at once, on Live's thread: Live's clock at `done` is the raw clock at the
/// reply's arrival less its transit. The largest `done - got` of many requests is the offset less
/// the shortest transit, a few tens of µs. (`queued` is stamped by a socket thread that waits for
/// Python's lock: it bounds nothing useful.)
pub fn live_offset(spike: &mut Spike) -> Result<(f64, crate::stats::Summary), String> {
    let mut low = f64::MIN;
    let mut spread = Vec::new();
    for _ in 0..50 {
        let (v, _, _) = spike.request(json!({"op": "ping"}), || {})?;
        let got = raw_now();
        if let Some(d) = v["done"].as_f64() {
            spread.push(d - got);
            low = low.max(d - got);
        }
    }
    let behind: Vec<f64> = spread.iter().map(|x| (low - x) * 1000.0).collect();
    Ok((low, summarise(&behind)))
}

pub fn run(hub: &str, n: usize) -> Result<Vec<String>, String> {
    let mut lines = Vec::new();
    let origin = Instant::now();
    let mut spike = Spike::connect(origin).map_err(|e| format!("LinkSpike: {e}"))?;
    let tempo0 = spike.request(json!({"op": "get", "path": "song.tempo"}), || {})?.0["result"].as_f64().unwrap_or(120.0);

    // The whole tree: the device walks again for a client that takes everything.
    let t0 = raw_now();
    let mut c = Client::connect(hub)?;
    let t_snap = c.wait(|s, t, f| matches!(f.body, Body::Snapshot { .. }).then_some(()).filter(|_| s.find("tracks/0/name").is_some()).map(|_| t))?;
    let tracks = c.store.find("tracks").map(|id| c.store.children_of(id).len()).unwrap_or(0);
    let scenes = c.store.find("scenes").map(|id| c.store.children_of(id).len()).unwrap_or(0);
    lines.push(format!(
        "the tree: {} nodes, {tracks} tracks, {scenes} scenes, {:.0} ms from the subscription to the whole snapshot; source {:?}, Live {:?}, buffer {:?}, offset {:?}",
        c.store.len(),
        (t_snap - t0) * 1000.0,
        c.value("source/version"),
        c.value("source/live"),
        c.value("source/buffer"),
        c.value("source/output_offset"),
    ));
    let live_tempo = float(c.value("song/tempo")).ok_or("no song/tempo")?;
    lines.push(format!("song/tempo {live_tempo} in the tree, {tempo0} from LinkSpike"));

    let (offset, behind) = live_offset(&mut spike)?;
    lines.push(format!("Live's clock minus the raw clock: {offset:.6} s; the replies' transits beyond the shortest: {behind}"));

    // A change in Live to the client.
    let mut ms = Vec::new();
    for k in 0..n {
        let target = 100.0 + (k % 40) as f64 + 0.5;
        let (v, _, _) = spike.request(json!({"op": "set", "path": "song.tempo", "value": target}), || {})?;
        let start = v["start"].as_f64().ok_or("LinkSpike gave no start")?;
        let arrived = c.wait(|s, t, f| (matches!(f.body, Body::Changes { .. }) && float(s.find("song/tempo").map(|id| s.nodes[&id].value.clone())).map(|x| (x - target).abs() < 1e-3).unwrap_or(false)).then_some(t))?;
        ms.push((arrived - (start - offset)) * 1000.0);
        std::thread::sleep(Duration::from_millis(20));
    }
    lines.push(format!("a change in Live (LinkSpike sets song.tempo) to the client: {}", summarise(&ms)));

    // A command to its answer and to its change told.
    let node = c.store.find("song/tempo").ok_or("no song/tempo")?;
    let (mut answer, mut told) = (Vec::new(), Vec::new());
    for k in 0..n {
        let target = 140.0 + (k % 40) as f64 + 0.25;
        let sent = raw_now();
        c.peer.send_on(c.feed, Body::Command(Command { number: k as u32 + 1, node, op: CommandOp::Set(Value::Float(target)) })).map_err(|e| e.to_string())?;
        let (mut got_answer, mut got_change) = (None, None);
        while got_answer.is_none() || got_change.is_none() {
            let (t, which) = c.wait(|s, t, f| match &f.body {
                Body::CommandResult(r) if r.number == k as u32 + 1 => Some((t, if r.status == command_status::DONE { 0 } else { 2 })),
                Body::Changes { .. } if float(s.find("song/tempo").map(|id| s.nodes[&id].value.clone())).map(|x| (x - target).abs() < 1e-3).unwrap_or(false) => Some((t, 1)),
                _ => None,
            })?;
            match which {
                0 => got_answer = Some(t),
                1 => got_change = Some(t),
                _ => return Err("the command was refused".into()),
            }
        }
        answer.push((got_answer.unwrap() - sent) * 1000.0);
        told.push((got_change.unwrap() - sent) * 1000.0);
        std::thread::sleep(Duration::from_millis(20));
    }
    lines.push(format!("a command (set song/tempo) to its answer: {}", summarise(&answer)));
    lines.push(format!("a command (set song/tempo) to its change told: {}", summarise(&told)));

    spike.request(json!({"op": "set", "path": "song.tempo", "value": tempo0}), || {})?;
    Ok(lines)
}

/// The device's tree as a client of the hub has it: one line a node, path, then value, for the
/// paths that start with `prefix`.
pub fn tree(hub: &str, prefix: &str, paths: Vec<String>) -> Result<Vec<String>, String> {
    let mut c = Client::connect_to(hub, paths)?;
    // The hub's tree at once, then the device's walk for this subscription.
    c.wait_for(Duration::from_secs(60), |_, _, f| matches!(f.body, Body::Snapshot { .. }).then_some(()))?;
    // The bridge gives a new generation whole, as a snapshot: one with a node the song alone
    // does not have.
    let want = if prefix.is_empty() || prefix.starts_with("song") { "tracks/0" } else { prefix };
    let t0 = raw_now();
    let t1 = c.wait_for(Duration::from_secs(600), |s, t, f| (matches!(f.body, Body::Snapshot { .. }) && s.find(want).is_some()).then_some(t))?;
    let took = (t1 - t0) * 1000.0;
    let mut lines: Vec<String> = c
        .store
        .nodes
        .keys()
        .filter_map(|id| c.store.path(*id).map(|p| (p, *id)))
        .filter(|(p, _)| p.starts_with(prefix))
        .map(|(p, id)| format!("{p} {:?}", c.store.nodes[&id].value))
        .collect();
    lines.sort();
    lines.insert(0, format!("{} nodes, {} under {prefix:?}, {took:.0} ms after the first snapshot", c.store.len(), lines.len()));
    Ok(lines)
}
