//! The job every candidate does (plan §5.4), through one interface, so that the measures are
//! the same. Times are on the bench's clock, taken where the bench sends and receives.

use crate::stats::summarise;
use crate::targets::*;
use crate::wake::Waker;
use serde_json::{json, Value};
use std::time::{Duration, Instant};

/// What the bench was told about a value of Live, and when it arrived.
#[derive(Debug, Clone)]
pub struct Change {
    pub what: String,
    pub value: f64,
    pub arrived: f64,
}

pub trait Candidate {
    fn name(&self) -> String;
    /// Step 1: every track's name, mute and volume, every slot's state. The number of values.
    fn walk(&mut self) -> Result<usize, String>;
    /// Step 2: from now on, tell changes of track 1's mute and volume, the tempo, the fired and
    /// the playing slot of track 2, and the song's time. False when the candidate cannot push changes.
    fn observe(&mut self) -> Result<bool, String>;
    /// Sends a set of track 1's mute. When the candidate answers commands, waits for the answer
    /// and returns when it came.
    fn set_mute(&mut self, on: bool, wait: bool) -> Result<Option<f64>, String>;
    /// Sends a set of track 1's volume, as `set_mute`.
    fn set_volume(&mut self, v: f64, wait: bool) -> Result<Option<f64>, String>;
    fn fire(&mut self) -> Result<(), String>;
    fn stop(&mut self) -> Result<(), String>;
    fn play(&mut self, on: bool) -> Result<(), String>;
    /// The next change told, within `timeout`.
    fn next_change(&mut self, timeout: Duration) -> Option<Change>;
}

// ---------------------------------------------------------------------------- LinkSpike

/// LinkSpike, and the devices A and A2, which answer the same requests.
pub struct SpikeCandidate {
    pub spike: Spike,
    pub waker: Option<Waker>,
    pub name: String,
}

const MUTE: &str = "song.tracks.0.mute";
const VOLUME: &str = "song.tracks.0.mixer_device.volume.value";
const FIRED: &str = "song.tracks.1.fired_slot_index";
const PLAYING: &str = "song.tracks.1.playing_slot_index";
const TIME: &str = "song.current_song_time";

impl SpikeCandidate {
    fn call(&mut self, req: Value, wait: bool) -> Result<Option<f64>, String> {
        let id = self.spike.send(req).map_err(|e| e.to_string())?;
        if let Some(w) = &self.waker {
            w.wake();
        }
        if !wait {
            return Ok(None);
        }
        let (_, got) = self.spike.wait(id)?;
        Ok(Some(got))
    }
}

impl Candidate for SpikeCandidate {
    fn name(&self) -> String {
        self.name.clone()
    }

    fn walk(&mut self) -> Result<usize, String> {
        let mut paths = Vec::new();
        for t in 0..8 {
            paths.push(format!("song.tracks.{t}.name"));
            paths.push(format!("song.tracks.{t}.mute"));
            paths.push(format!("song.tracks.{t}.mixer_device.volume.value"));
            for s in 0..8 {
                paths.push(format!("song.tracks.{t}.clip_slots.{s}.playing_status"));
            }
        }
        let n = paths.len();
        let id = self.spike.send(json!({"op": "many", "paths": paths})).map_err(|e| e.to_string())?;
        if let Some(w) = &self.waker {
            w.wake();
        }
        let (v, _) = self.spike.wait(id)?;
        let got = v["result"].as_array().map_or(0, |a| a.len());
        if got != n {
            return Err(format!("walk gave {got} values of {n}"));
        }
        Ok(n)
    }

    fn observe(&mut self) -> Result<bool, String> {
        for p in [MUTE, VOLUME, "song.tempo", FIRED, PLAYING, TIME] {
            self.call(json!({"op": "observe", "path": p}), true)?;
        }
        Ok(true)
    }

    fn set_mute(&mut self, on: bool, wait: bool) -> Result<Option<f64>, String> {
        self.call(json!({"op": "set", "path": MUTE, "value": on}), wait)
    }

    fn set_volume(&mut self, v: f64, wait: bool) -> Result<Option<f64>, String> {
        self.call(json!({"op": "set", "path": VOLUME, "value": v}), wait)
    }

    fn fire(&mut self) -> Result<(), String> {
        self.call(json!({"op": "call", "path": "song.tracks.1.clip_slots.0.fire"}), false).map(|_| ())
    }

    fn stop(&mut self) -> Result<(), String> {
        self.call(json!({"op": "call", "path": "song.stop_all_clips"}), true).map(|_| ())
    }

    fn play(&mut self, on: bool) -> Result<(), String> {
        self.call(json!({"op": "set", "path": "song.is_playing", "value": on}), true).map(|_| ())
    }

    fn next_change(&mut self, timeout: Duration) -> Option<Change> {
        let e = self.spike.events.recv_timeout(timeout).ok()?;
        let value = match &e.value {
            Value::Bool(b) => *b as i32 as f64,
            v => v.as_f64().unwrap_or(f64::NAN),
        };
        let what = match e.path.as_str() {
            MUTE => "mute",
            VOLUME => "volume",
            FIRED => "fired",
            PLAYING => "playing",
            TIME => "time",
            _ => "tempo",
        };
        Some(Change { what: what.into(), value, arrived: e.arrived })
    }
}

// ---------------------------------------------------------------------------- AbletonOSC

pub struct OscCandidate {
    pub osc: AbletonOsc,
}

fn osc_f(v: &Osc) -> f64 {
    match v {
        Osc::I(i) => *i as f64,
        Osc::F(f) => *f as f64,
        Osc::S(_) => f64::NAN,
    }
}

impl Candidate for OscCandidate {
    fn name(&self) -> String {
        "AbletonOSC".into()
    }

    fn walk(&mut self) -> Result<usize, String> {
        let props = ["track.name", "track.mute", "clip_slot.playing_status"];
        let mut args = vec![Osc::I(0), Osc::I(8)];
        args.extend(props.iter().map(|p| Osc::S(p.to_string())));
        self.osc.send("/live/song/get/track_data", &args).map_err(|e| e.to_string())?;
        let (v, _) = self.osc.wait("/live/song/get/track_data")?;
        // The volume is not a property of the track: one request a track.
        let mut n = v.len();
        for t in 0..8 {
            self.osc.send("/live/track/get/volume", &[Osc::I(t)]).map_err(|e| e.to_string())?;
            let (v, _) = self.osc.wait("/live/track/get/volume")?;
            n += v.len() - 1;
        }
        Ok(n)
    }

    fn observe(&mut self) -> Result<bool, String> {
        let s = |a: &str, args: &[Osc]| self.osc.send(a, args).map_err(|e| e.to_string());
        s("/live/track/start_listen/mute", &[Osc::I(0)])?;
        s("/live/song/start_listen/tempo", &[])?;
        s("/live/track/start_listen/volume", &[Osc::I(0)])?;
        s("/live/track/start_listen/fired_slot_index", &[Osc::I(1)])?;
        s("/live/track/start_listen/playing_slot_index", &[Osc::I(1)])?;
        s("/live/song/start_listen/current_song_time", &[])?;
        // A listener answers with its value when it starts: drain those.
        std::thread::sleep(Duration::from_millis(400));
        while self.osc.incoming.try_recv().is_ok() {}
        Ok(true)
    }

    fn set_mute(&mut self, on: bool, _wait: bool) -> Result<Option<f64>, String> {
        // A set has no answer in AbletonOSC.
        self.osc.send("/live/track/set/mute", &[Osc::I(0), Osc::I(on as i32)]).map_err(|e| e.to_string())?;
        Ok(None)
    }

    fn set_volume(&mut self, v: f64, _wait: bool) -> Result<Option<f64>, String> {
        self.osc.send("/live/track/set/volume", &[Osc::I(0), Osc::F(v as f32)]).map_err(|e| e.to_string())?;
        Ok(None)
    }

    fn fire(&mut self) -> Result<(), String> {
        self.osc.send("/live/clip_slot/fire", &[Osc::I(1), Osc::I(0)]).map_err(|e| e.to_string())
    }

    fn stop(&mut self) -> Result<(), String> {
        self.osc.send("/live/song/stop_all_clips", &[]).map_err(|e| e.to_string())
    }

    fn play(&mut self, on: bool) -> Result<(), String> {
        let a = if on { "/live/song/start_playing" } else { "/live/song/stop_playing" };
        self.osc.send(a, &[]).map_err(|e| e.to_string())
    }

    fn next_change(&mut self, timeout: Duration) -> Option<Change> {
        let deadline = Instant::now() + timeout;
        loop {
            let (a, v, t) = self.osc.incoming.recv_timeout(deadline.saturating_duration_since(Instant::now())).ok()?;
            let (what, value) = match a.as_str() {
                "/live/track/get/mute" => ("mute", v.get(1).map(osc_f)),
                "/live/song/get/tempo" => ("tempo", v.first().map(osc_f)),
                "/live/track/get/volume" => ("volume", v.get(1).map(osc_f)),
                "/live/track/get/fired_slot_index" => ("fired", v.get(1).map(osc_f)),
                "/live/track/get/playing_slot_index" => ("playing", v.get(1).map(osc_f)),
                "/live/song/get/current_song_time" => ("time", v.first().map(osc_f)),
                _ => continue,
            };
            return Some(Change { what: what.into(), value: value.unwrap_or(f64::NAN), arrived: t });
        }
    }
}

// ---------------------------------------------------------------------------- ableton-mcp

pub struct McpCandidate {
    pub mcp: AbletonMcp,
    pub origin: Instant,
    /// ableton-mcp refuses a change of a track without the token it gave for that track.
    pub target: Option<String>,
}

impl McpCandidate {
    fn target(&mut self) -> Result<String, String> {
        if self.target.is_none() {
            let v = self.mcp.command("get_target_identity", json!({"track_index": 0}))?;
            self.target = v["target_id"].as_str().map(String::from);
        }
        self.target.clone().ok_or_else(|| "no target identity".to_string())
    }
}

impl Candidate for McpCandidate {
    fn name(&self) -> String {
        "ableton-mcp".into()
    }

    fn walk(&mut self) -> Result<usize, String> {
        let mut n = 0;
        let info = self.mcp.command("get_session_info", json!({}))?;
        n += info.as_object().map_or(0, |o| o.len());
        for t in 0..8 {
            let v = self.mcp.command("get_track_info", json!({"track_index": t}))?;
            n += 3 + v["clip_slots"].as_array().map_or(0, |a| a.len());
        }
        Ok(n)
    }

    fn observe(&mut self) -> Result<bool, String> {
        Ok(false)
    }

    fn set_mute(&mut self, on: bool, _wait: bool) -> Result<Option<f64>, String> {
        let id = self.target()?;
        self.mcp.command("set_track_mixer", json!({"track_index": 0, "target_id": id, "mute": on}))?;
        Ok(Some(now(self.origin)))
    }

    fn set_volume(&mut self, v: f64, _wait: bool) -> Result<Option<f64>, String> {
        let id = self.target()?;
        self.mcp.command("set_track_mixer", json!({"track_index": 0, "target_id": id, "volume": v}))?;
        Ok(Some(now(self.origin)))
    }

    fn fire(&mut self) -> Result<(), String> {
        self.mcp.command("fire_clip", json!({"track_index": 1, "clip_index": 0})).map(|_| ())
    }

    fn stop(&mut self) -> Result<(), String> {
        self.mcp.command("stop_all_clips", json!({})).map(|_| ())
    }

    fn play(&mut self, on: bool) -> Result<(), String> {
        self.mcp.command(if on { "start_playback" } else { "stop_playback" }, json!({})).map(|_| ())
    }

    fn next_change(&mut self, _timeout: Duration) -> Option<Change> {
        None
    }
}

// ---------------------------------------------------------------------------- the job

/// Takes what is waiting, for at most a second: the song's time keeps coming while Live plays.
fn drain(c: &mut dyn Candidate) {
    drain_for(c, Duration::from_secs(1));
}

fn drain_for(c: &mut dyn Candidate, d: Duration) {
    let until = Instant::now() + d;
    while Instant::now() < until && c.next_change(Duration::from_millis(50)).is_some() {}
}

/// Waits for a change of `what` to `value`; its arrival time.
fn wait_change(c: &mut dyn Candidate, what: &str, value: Option<f64>, timeout: Duration) -> Option<f64> {
    let deadline = Instant::now() + timeout;
    loop {
        let left = deadline.saturating_duration_since(Instant::now());
        if left.is_zero() {
            return None;
        }
        let ch = c.next_change(left)?;
        if ch.what == what && value.map_or(true, |v| (ch.value - v).abs() < 1e-9) {
            return Some(ch.arrived);
        }
    }
}

pub fn run(c: &mut dyn Candidate, origin: Instant, n: usize) -> Vec<String> {
    let mut out = Progress(vec![format!("candidate: {}", c.name())]);
    let fmt = |v: &[f64]| if v.is_empty() { "none".to_string() } else { summarise(v).to_string() };

    // 1. The walk.
    let t = now(origin);
    match c.walk() {
        Ok(k) => out.push(format!("1 walk: {k} values in {:.2} ms", (now(origin) - t) * 1000.0)),
        Err(e) => out.push(format!("1 walk: failed: {e}")),
    }
    // 2. Observing.
    let pushes = match c.observe() {
        Ok(p) => p,
        Err(e) => {
            out.push(format!("2 observe: failed: {e}"));
            false
        }
    };
    out.push(format!("2 observe: {}", if pushes { "changes are pushed" } else { "no push; changes can only be polled" }));
    let _ = c.play(false);
    let _ = c.set_mute(false, true);
    std::thread::sleep(Duration::from_millis(300));
    drain(c);

    // 3. Sets, one at a time.
    let (mut answers, mut told, mut lost) = (Vec::new(), Vec::new(), 0);
    for i in 0..n {
        let on = i % 2 == 0;
        let sent = now(origin);
        match c.set_mute(on, true) {
            Ok(Some(a)) => answers.push((a - sent) * 1000.0),
            Ok(None) => {}
            Err(e) => {
                out.push(format!("3 set: failed at {i}: {e}"));
                break;
            }
        }
        if pushes {
            match wait_change(c, "mute", Some(on as i32 as f64), Duration::from_secs(1)) {
                Some(at) => told.push((at - sent) * 1000.0),
                None => lost += 1,
            }
        }
        std::thread::sleep(Duration::from_millis(5));
    }
    out.push(format!("3 set one at a time, command to its answer: {}", fmt(&answers)));
    out.push(format!("3 set one at a time, command to its change told: {}{}", fmt(&told), if lost > 0 { format!(", {lost} never told") } else { String::new() }));

    // 3b. As fast as it will take them: a ramp of the volume through distinct values (Live
    // tells a value that changes several times within one of its calls only once).
    let _ = c.set_volume(0.5, true);
    std::thread::sleep(Duration::from_millis(300));
    drain(c);
    let last_value = |i: usize| 0.5 + 0.35 * (i + 1) as f64 / n as f64;
    let start = now(origin);
    let mut sent_ok = 0;
    for i in 0..n {
        match c.set_volume(last_value(i), false) {
            Ok(_) => sent_ok += 1,
            Err(e) => {
                out.push(format!("3 burst: failed at {i}: {e}"));
                break;
            }
        }
    }
    let sent_in = now(origin) - start;
    if pushes {
        let (mut changes, mut last) = (0, None);
        let until = Instant::now() + Duration::from_secs(5);
        while last.is_none() && Instant::now() < until {
            let Some(ch) = c.next_change(Duration::from_millis(500)) else { break };
            if ch.what == "volume" {
                changes += 1;
                if (ch.value - last_value(n - 1)).abs() < 1e-4 {
                    last = Some(ch.arrived);
                }
            }
        }
        match last {
            Some(t) => out.push(format!(
                "3 burst of {sent_ok} volume sets sent in {:.1} ms: the last value told {:.1} ms after the first send ({:.0} sets a second carried out), {changes} changes told on the way",
                sent_in * 1000.0,
                (t - start) * 1000.0,
                sent_ok as f64 / (t - start).max(1e-6)
            )),
            None => out.push(format!("3 burst of {sent_ok} volume sets: the last value was never told ({changes} changes told)")),
        }
    } else {
        out.push(format!("3 burst of {sent_ok} volume sets, each waiting for its answer: {:.1} ms ({:.0} a second)", sent_in * 1000.0, sent_ok as f64 / sent_in.max(1e-6)));
    }

    // 4. A launch while playing: triggered at once, playing at the next bar (the launch
    // quantisation of the test set is one bar).
    let (mut trig, mut playing) = (Vec::new(), Vec::new());
    if pushes {
        let _ = c.play(true);
        for k in 0..5 {
            let _ = c.stop();
            // Fire at different places in the bar.
            std::thread::sleep(Duration::from_millis(700 + 290 * k as u64));
            drain_for(c, Duration::from_millis(100));
            let sent = now(origin);
            if c.fire().is_err() {
                break;
            }
            let deadline = Instant::now() + Duration::from_secs(4);
            let (mut t2, mut t1) = (None, None);
            while t1.is_none() && Instant::now() < deadline {
                if let Some(ch) = c.next_change(Duration::from_millis(200)) {
                    if ch.what == "fired" && ch.value == 0.0 && t2.is_none() {
                        t2 = Some(ch.arrived);
                    }
                    if ch.what == "playing" && ch.value == 0.0 {
                        t1 = Some(ch.arrived);
                    }
                }
            }
            if let Some(t) = t2 {
                trig.push((t - sent) * 1000.0);
            }
            if let Some(t) = t1 {
                playing.push((t - sent) * 1000.0);
            }
        }
        out.push(format!("4 launch while playing, command to triggered told: {}", fmt(&trig)));
        out.push(format!("4 launch while playing, command to playing told (the rest of the bar included): {}", fmt(&playing)));
    } else {
        out.push("4 launch: not measured, no push".into());
    }

    // 5. Pairs of time and beat while playing, at 120 beats a minute.
    if pushes {
        let _ = c.stop();
        let _ = c.play(true);
        std::thread::sleep(Duration::from_millis(500));
        drain(c);
        let mut pairs = Vec::new();
        let until = Instant::now() + Duration::from_secs(10);
        while Instant::now() < until {
            if let Some(ch) = c.next_change(Duration::from_millis(200)) {
                if ch.what == "time" {
                    pairs.push((ch.arrived, ch.value));
                }
            }
        }
        let _ = c.play(false);
        out.push(format!("5 time pairs: {}", fit(&pairs)));
    } else {
        out.push("5 time pairs: not measured, no push".into());
    }
    let _ = c.stop();
    let _ = c.play(false);
    out.0
}

/// The report's lines, each also written to standard error as it comes.
struct Progress(Vec<String>);

impl Progress {
    fn push(&mut self, l: String) {
        eprintln!("  {l}");
        self.0.push(l);
    }
}

/// Fits arrival time against beat with a straight line; the spread of the residuals.
fn fit(pairs: &[(f64, f64)]) -> String {
    if pairs.len() < 3 {
        return format!("{} pairs, too few", pairs.len());
    }
    let n = pairs.len() as f64;
    let (mx, my) = (pairs.iter().map(|p| p.1).sum::<f64>() / n, pairs.iter().map(|p| p.0).sum::<f64>() / n);
    let sxy: f64 = pairs.iter().map(|p| (p.1 - mx) * (p.0 - my)).sum();
    let sxx: f64 = pairs.iter().map(|p| (p.1 - mx).powi(2)).sum();
    let slope = sxy / sxx;
    let res: Vec<f64> = pairs.iter().map(|p| ((p.0 - (my + slope * (p.1 - mx))) * 1000.0).abs()).collect();
    let span = pairs.last().unwrap().0 - pairs[0].0;
    format!(
        "{} pairs in {:.1} s ({:.1} a second), tempo from the fit {:.2}; distance of each pair from the line: {}",
        pairs.len(),
        span,
        n / span.max(1e-6),
        60.0 / slope,
        summarise(&res)
    )
}

impl Drop for OscCandidate {
    /// AbletonOSC keeps its listeners after the bench leaves: stop them, so that they do not
    /// load Live while another candidate is measured (plan rule 10).
    fn drop(&mut self) {
        let _ = self.osc.send("/live/track/stop_listen/mute", &[Osc::I(0)]);
        let _ = self.osc.send("/live/song/stop_listen/tempo", &[]);
        let _ = self.osc.send("/live/track/stop_listen/volume", &[Osc::I(0)]);
        let _ = self.osc.send("/live/track/stop_listen/fired_slot_index", &[Osc::I(1)]);
        let _ = self.osc.send("/live/track/stop_listen/playing_slot_index", &[Osc::I(1)]);
        let _ = self.osc.send("/live/song/stop_listen/current_song_time", &[]);
    }
}
