//! M10 of Phase 2 (plan §5.8): each command of `LiveSession.md` §5 driven through the hub to
//! the device in Live, its answer, and its effect seen in the tree a client of the hub has (or,
//! for a locator's jump, in the song's position read by LinkSpike). Then the refusals with
//! their reasons. It needs the hub, Live with the test set (`build_test_set`: MIDI tracks with
//! a clip in every slot, two returns, Operator on track 0) and the device on the master track,
//! and LinkSpike. The transport is stopped at the end and the values set are put back.

use crate::device::Client;
use crate::targets::Spike;
use crate::transport::raw_now;
use link_hub_core::state::StateStore;
use link_protocol::*;
use serde_json::json;
use std::time::{Duration, Instant};

struct Run {
    c: Client,
    number: u32,
    lines: Vec<String>,
    failed: usize,
}

fn value(s: &StateStore, path: &str) -> Option<Value> {
    s.find(path).map(|id| s.nodes[&id].value.clone())
}

fn float(v: Option<Value>) -> Option<f64> {
    match v {
        Some(Value::Float(f)) => Some(f),
        Some(Value::Int(i)) => Some(i as f64),
        _ => None,
    }
}

impl Run {
    /// Sends a command and waits for its answer: (status, reason, text, ms).
    fn send(&mut self, path: &str, op: CommandOp) -> Result<(u8, u8, String, f64), String> {
        let node = self.c.store.find(path).ok_or_else(|| format!("no {path} in the tree"))?;
        self.number += 1;
        let number = self.number;
        let sent = raw_now();
        self.c.peer.send_on(self.c.feed, Body::Command(Command { number, node, op })).map_err(|e| e.to_string())?;
        self.c.wait(|_, t, f| match &f.body {
            Body::CommandResult(r) if r.number == number => Some((r.status, r.reason, r.text.clone(), (t - sent) * 1000.0)),
            _ => None,
        })
    }

    /// Waits until `ok` holds of the tree, at most `limit`: the ms it took, or None.
    fn until(&mut self, limit: Duration, ok: impl Fn(&StateStore) -> bool) -> Option<f64> {
        let t0 = raw_now();
        if ok(&self.c.store) {
            return Some(0.0);
        }
        self.c.wait_for(limit, |s, t, _| ok(s).then_some((t - t0) * 1000.0)).ok()
    }

    /// A command that is done, and its effect seen within `limit`.
    fn check(&mut self, what: &str, path: &str, op: CommandOp, limit: Duration, ok: impl Fn(&StateStore) -> bool) -> Result<(), String> {
        let (status, reason, text, ms) = self.send(path, op)?;
        let line = if status != command_status::DONE {
            self.failed += 1;
            format!("FAILED {what}: refused, reason {reason}: {text}")
        } else {
            match self.until(limit, ok) {
                Some(seen) => format!("ok {what}: answered in {ms:.1} ms, its effect told {seen:.1} ms after the answer"),
                None => {
                    self.failed += 1;
                    format!("FAILED {what}: answered in {ms:.1} ms, but its effect was not told within {} s", limit.as_secs())
                }
            }
        };
        eprintln!("{line}");
        self.lines.push(line);
        Ok(())
    }

    /// A command refused with this reason.
    fn refused(&mut self, what: &str, path: &str, op: CommandOp, reason: u8) -> Result<(), String> {
        let (status, got, text, _) = self.send(path, op)?;
        let line = if status == command_status::REFUSED && got == reason {
            format!("ok {what}: refused, reason {got}: {text}")
        } else {
            self.failed += 1;
            format!("FAILED {what}: status {status}, reason {got} ({reason} expected): {text}")
        };
        eprintln!("{line}");
        self.lines.push(line);
        Ok(())
    }
}

fn set(v: Value) -> CommandOp {
    CommandOp::Set(v)
}

fn call(action: &str) -> CommandOp {
    CommandOp::Call { action: action.into(), arguments: vec![] }
}

pub fn run(hub: &str) -> Result<Vec<String>, String> {
    let mut spike = Spike::connect(Instant::now()).map_err(|e| format!("LinkSpike: {e}"))?;
    // A locator at beat 8, for the jump: set_or_delete_cue toggles one at the song's position.
    spike.request(json!({"op": "set", "path": "song.is_playing", "value": false}), || {})?;
    // The position set takes effect only after LinkSpike's call returns: wait before the cue.
    let cues = spike.request(json!({"op": "get", "path": "song.cue_points"}), || {})?.0["result"].as_array().map(|a| a.len()).unwrap_or(0);
    if cues == 0 {
        spike.request(json!({"op": "set", "path": "song.current_song_time", "value": 8.0}), || {})?;
        std::thread::sleep(Duration::from_millis(300));
        spike.request(json!({"op": "call", "path": "song.set_or_delete_cue", "args": []}), || {})?;
    }
    spike.request(json!({"op": "set", "path": "song.current_song_time", "value": 0.0}), || {})?;

    let mut c = Client::connect(hub)?;
    // The hub's tree, then the device's walk for this client.
    c.wait_for(Duration::from_secs(60), |_, _, f| matches!(f.body, Body::Snapshot { .. }).then_some(()))?;
    c.wait_for(Duration::from_secs(120), |s, _, f| (matches!(f.body, Body::Snapshot { .. }) && s.find("tracks/0/clips/0").is_some()).then_some(()))?;
    let mut r = Run { c, number: 0, lines: Vec::new(), failed: 0 };
    let s = Duration::from_secs(2);
    let bar = Duration::from_secs(8);
    let tempo0 = float(value(&r.c.store, "song/tempo")).unwrap_or(120.0);

    // Sets.
    r.check("set song/tempo 133", "song/tempo", set(Value::Float(133.0)), s, |t| float(value(t, "song/tempo")) == Some(133.0))?;
    r.check("set song/quantisation 5", "song/quantisation", set(Value::Int(5)), s, |t| value(t, "song/quantisation") == Some(Value::Int(5)))?;
    r.check("set song/quantisation 4", "song/quantisation", set(Value::Int(4)), s, |t| value(t, "song/quantisation") == Some(Value::Int(4)))?;
    r.check("set song/loop on", "song/loop", set(Value::Bool(true)), s, |t| value(t, "song/loop") == Some(Value::Bool(true)))?;
    r.check("set song/loop off", "song/loop", set(Value::Bool(false)), s, |t| value(t, "song/loop") == Some(Value::Bool(false)))?;
    for (what, path, on) in [("mute", "tracks/1/mute", true), ("solo", "tracks/1/solo", true), ("arm", "tracks/1/arm", true)] {
        for v in [on, !on] {
            r.check(&format!("set {path} {v} ({what})"), path, set(Value::Bool(v)), s, move |t| value(t, path) == Some(Value::Bool(v)))?;
        }
    }
    let near = |p: &'static str, x: f64| move |t: &StateStore| float(value(t, p)).map(|v| (v - x).abs() < 1e-3).unwrap_or(false);
    let volume0 = float(value(&r.c.store, "tracks/1/volume")).unwrap_or(0.85);
    r.check("set tracks/1/volume 0.5", "tracks/1/volume", set(Value::Float(0.5)), s, near("tracks/1/volume", 0.5))?;
    r.check("set tracks/1/pan -0.25", "tracks/1/pan", set(Value::Float(-0.25)), s, near("tracks/1/pan", -0.25))?;
    r.check("set tracks/1/sends/0 0.3", "tracks/1/sends/0", set(Value::Float(0.3)), s, near("tracks/1/sends/0", 0.3))?;
    r.check("set master/volume 0.8", "master/volume", set(Value::Float(0.8)), s, near("master/volume", 0.8))?;
    // A parameter of Operator, halfway between its minimum and its maximum.
    let p = "tracks/0/devices/0/parameters/1";
    let (lo, hi) = (float(value(&r.c.store, &format!("{p}/min"))).ok_or("no parameter min")?, float(value(&r.c.store, &format!("{p}/max"))).ok_or("no parameter max")?);
    let mid = lo + (hi - lo) / 2.0;
    let pv = format!("{p}/value");
    let pv2 = pv.clone();
    r.check(&format!("set {pv} {mid}"), &pv, set(Value::Float(mid)), s, move |t| float(value(t, &pv2)).map(|v| (v - mid).abs() < 1e-3).unwrap_or(false))?;

    // Calls.
    r.check("call song start", "song", call("start"), s, |t| value(t, "song/playing") == Some(Value::Bool(true)))?;
    r.check("call tracks/0/clips/0 launch", "tracks/0/clips/0", call("launch"), bar, |t| value(t, "tracks/0/playing_slot") == Some(Value::Int(0)))?;
    r.check("call scenes/1 launch", "scenes/1", call("launch"), bar, |t| value(t, "tracks/1/playing_slot") == Some(Value::Int(1)) && value(t, "tracks/2/playing_slot") == Some(Value::Int(1)))?;
    r.check("call tracks/1 stop", "tracks/1", call("stop"), bar, |t| value(t, "tracks/1/playing_slot") == Some(Value::Int(-1)))?;
    r.check("call song stop_clips", "song", call("stop_clips"), bar, |t| value(t, "tracks/0/playing_slot") == Some(Value::Int(-1)) && value(t, "tracks/2/playing_slot") == Some(Value::Int(-1)))?;
    r.check("call song stop", "song", call("stop"), s, |t| value(t, "song/playing") == Some(Value::Bool(false)))?;
    r.check("call song continue", "song", call("continue"), s, |t| value(t, "song/playing") == Some(Value::Bool(true)))?;
    r.check("set song/playing false", "song/playing", set(Value::Bool(false)), s, |t| value(t, "song/playing") == Some(Value::Bool(false)))?;
    // A locator's jump moves the song's position, which the tree does not hold: read in Live,
    // from beat 4, which no locator holds.
    spike.request(json!({"op": "set", "path": "song.current_song_time", "value": 4.0}), || {})?;
    std::thread::sleep(Duration::from_millis(300));
    let (status, reason, text, ms) = r.send("song/locators/0", call("jump"))?;
    std::thread::sleep(Duration::from_millis(300));
    let pos = spike.request(json!({"op": "get", "path": "song.current_song_time"}), || {})?.0["result"].as_f64().unwrap_or(-1.0);
    let beat = float(value(&r.c.store, "song/locators/0/beat")).unwrap_or(-2.0);
    let line = if status == command_status::DONE && (pos - beat).abs() < 1e-6 && beat != 4.0 {
        format!("ok call song/locators/0 jump: answered in {ms:.1} ms; the song's position is {pos}, the locator's beat")
    } else {
        r.failed += 1;
        format!("FAILED call song/locators/0 jump: status {status} reason {reason} {text}; position {pos}, locator {beat}")
    };
    eprintln!("{line}");
    r.lines.push(line);

    // Refusals (Protocol §12, LiveSession §5).
    r.refused("set song/tempo 5000", "song/tempo", set(Value::Float(5000.0)), command_reason::BAD_VALUE)?;
    r.refused("set song/tempo to a text", "song/tempo", set(Value::Text("fast".into())), command_reason::BAD_VALUE)?;
    r.refused("set song/name", "song/name", set(Value::Text("Other".into())), command_reason::READ_ONLY)?;
    r.refused("set tracks/1/volume 2", "tracks/1/volume", set(Value::Float(2.0)), command_reason::BAD_VALUE)?;
    r.refused("call scenes/0 fly", "scenes/0", call("fly"), command_reason::NO_SUCH_ACTION)?;
    r.refused("call tracks/0 launch", "tracks/0", call("launch"), command_reason::NO_SUCH_ACTION)?;

    // Back as it was.
    r.check("set song/tempo back", "song/tempo", set(Value::Float(tempo0)), s, move |t| float(value(t, "song/tempo")) == Some(tempo0))?;
    r.check("set tracks/1/volume back", "tracks/1/volume", set(Value::Float(volume0)), s, move |t| float(value(t, "tracks/1/volume")).map(|v| (v - volume0).abs() < 1e-3).unwrap_or(false))?;
    r.check("set tracks/1/pan back", "tracks/1/pan", set(Value::Float(0.0)), s, near("tracks/1/pan", 0.0))?;
    r.check("set tracks/1/sends/0 back", "tracks/1/sends/0", set(Value::Float(0.0)), s, near("tracks/1/sends/0", 0.0))?;
    spike.request(json!({"op": "set", "path": "song.current_song_time", "value": 0.0}), || {})?;

    let failed = r.failed;
    let mut lines = r.lines;
    lines.insert(0, format!("{} checks, {failed} failed", lines.len()));
    if failed > 0 {
        return Err(lines.join("\n"));
    }
    Ok(lines)
}
