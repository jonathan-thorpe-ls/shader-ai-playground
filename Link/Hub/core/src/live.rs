//! The Live bridge (Link/Specs/LiveSession.md §7; Docs/Link/Done/Phase2-AbletonLive.md §5.6): the
//! hub's end of the Max for Live device and of the Remote Script. Together they are the source
//! of `live/state` and `live/time`.
//!
//! The bridge listens for their OSC on a UDP port of this machine's own address. When the first
//! of them says hello, the bridge becomes a peer inside the hub (`hub::add_local_peer`): it
//! declares the two feeds as any source would, so that a second device, or the mock, finds the
//! names taken. The tree comes from the script when it is there, else from the device (the
//! teller); time comes from the device; commands go to the device when it is there, else to the
//! script. The bridge turns the teller's records into the protocol's (ids, declarations of
//! ancestors), the device's time pairs into segments stamped with the hub's clock, and passes
//! on the commands of clients and what they subscribed to.
//!
//! Threads. One receives the device's datagrams and stamps them on arrival. One takes the
//! frames the hub sends the bridge as a peer (commands), and keeps time: pings, silence,
//! interest, the summary. One lock, the bridge's, is taken before the registry's, never after.

use crate::hub::{self, Out, Shared};
use crate::osc::{self, Arg};
use crate::ws;
use crossbeam_channel::Receiver;
use link_protocol::*;
use serde::Serialize;
use std::collections::{BTreeMap, HashMap, VecDeque};
use std::io;
use std::net::{Ipv4Addr, SocketAddr, UdpSocket};
use std::sync::atomic::Ordering;
use std::sync::{Arc, Mutex};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

/// The bridge's port (D6 of the plan).
pub const LIVE_PORT: u16 = 47401;
pub const STATE_FEED: &str = "live/state";
pub const TIME_FEED: &str = "live/time";
/// The version of the device's messages this bridge speaks (LiveSession.md §7.2).
pub const MESSAGES: i64 = 1;
/// A device silent this long is gone (§7.6).
pub const SILENCE: Duration = Duration::from_secs(2);
const PING_EVERY: Duration = Duration::from_millis(500);
/// Time pairs later than the line by more than this are late packets (§6.4), in µs.
pub const LATE: i64 = 500;
/// A break in the beat larger than this, as time at the tempo, starts a segment (§6.4), in
/// µs: more than any audio buffer Live offers at 44.1 kHz and above (2,048 samples is 46 ms;
/// a break is a jump of the play position, which is rarely so small).
pub const BREAK: i64 = 50_000;
/// A correction is published when the line is off by this much (§6.1), in µs.
pub const CORRECTION: i64 = 100;
/// The time over which the earliest pair holds the line, in µs.
const WINDOW: i64 = 1_000_000;
/// Arrivals closer than this, in µs, are one burst of Live's audio thread: one buffer.
const BURST_GAP: i64 = 250;
/// A note of Live reaches the hub this long after the end of the buffer it was computed in,
/// against the line the bridge draws from the time pairs, in ms: `link-bench beats`, 512
/// samples at 48 kHz, three runs of 40 notes, median 11.81 ms after the beat (Design §20.7).
/// Design §18.9 found 1.6 ms against a line stamped inside Live, before the UDP path.
pub const MIDI_AFTER_BUFFER: f64 = 1.14;
/// The sample rates a measured rate is taken as, within 2 %.
const RATES: [i64; 6] = [44_100, 48_000, 88_200, 96_000, 176_400, 192_000];
/// The nodes the bridge watches for what it announces in advance (§6.2), asked of the teller
/// besides what clients ask.
pub const AHEAD_PATTERNS: [&str; 4] = ["scenes/*/triggered", "scenes/*/tempo", "scenes/*/numerator", "scenes/*/denominator"];
const BUFFER_PATH: &str = "source/buffer";
const OFFSET_PATH: &str = "source/output_offset";

/// What the bridge shows in the hub's summary.
#[derive(Clone, Debug, Default, Serialize)]
pub struct LiveSummary {
    pub address: String,
    /// Where the device listens, while one is welcomed.
    pub device: Option<String>,
    pub device_version: String,
    /// Where the Remote Script listens, while one is welcomed.
    pub script: Option<String>,
    pub script_version: String,
    /// Who tells the tree: `script`, `device`, or empty with neither.
    pub teller: String,
    pub live_version: String,
    /// The last refusal, for a person.
    pub refused: Option<String>,
    pub generation: i64,
    pub nodes: usize,
    /// The snapshot being received: its generation and the slices so far.
    pub building: Option<(i64, i64)>,
    pub snapshots: u64,
    pub changes: u64,
    pub commands: u64,
    pub time_pairs: u64,
    pub late_pairs: u64,
    pub segments: u64,
    /// Live's audio buffer and sample rate, as the time pairs show them.
    pub buffer: Option<i64>,
    pub sample_rate: Option<i64>,
    /// Messages the bridge could not read or that came out of order.
    pub errors: u64,
    /// The last few of them, for a person.
    pub recent_errors: Vec<String>,
    pub interest: Vec<String>,
}

// ---------------------------------------------------------------------------- the tree

/// The paths the device names and the ids the bridge gave them (§7.3).
#[derive(Default)]
struct Tree {
    ids: HashMap<String, u32>,
    paths: HashMap<u32, String>,
    next: u32,
}

impl Tree {
    fn new(next: u32) -> Tree {
        Tree { ids: HashMap::new(), paths: HashMap::new(), next: next.max(1) }
    }

    /// The node's id, declaring it and any ancestor it lacks. True in the second place when
    /// the node was declared now.
    fn id(&mut self, path: &str, out: &mut Vec<Record>) -> (u32, bool) {
        if let Some(id) = self.ids.get(path) {
            return (*id, false);
        }
        let (parent, name) = match path.rfind('/') {
            Some(i) => (self.id(&path[..i], out).0, &path[i + 1..]),
            None => (0, path),
        };
        let id = self.next;
        self.next += 1;
        self.ids.insert(path.to_string(), id);
        self.paths.insert(id, path.to_string());
        out.push(Record::Declare { id, parent, name: name.to_string() });
        (id, true)
    }

    fn remove(&mut self, path: &str) -> Option<u32> {
        let id = self.ids.remove(path)?;
        self.paths.remove(&id);
        let prefix = format!("{path}/");
        let gone: Vec<(String, u32)> = self.ids.iter().filter(|(k, _)| k.starts_with(&prefix)).map(|(k, v)| (k.clone(), *v)).collect();
        for (k, v) in gone {
            self.ids.remove(&k);
            self.paths.remove(&v);
        }
        Some(id)
    }

    fn len(&self) -> usize {
        self.ids.len()
    }
}

/// A valid path: segments that are not empty and are not patterns.
fn valid_path(path: &str) -> bool {
    !path.is_empty() && !path.split('/').any(|s| s.is_empty() || s == "*" || s == "**")
}

/// A text as the device sends it: after one guard character `:` (LiveSession.md §7.3), which
/// keeps Max from reading `1` as a number and from dropping an empty text. A number where a
/// text was meant (a device without the guard) is taken as its text.
fn guarded(value: &Arg) -> Option<String> {
    match value {
        Arg::Text(t) => Some(t.strip_prefix(':').unwrap_or(t).to_string()),
        Arg::Int(i) => Some(i.to_string()),
        Arg::Long(i) => Some(i.to_string()),
        Arg::Float(f) => Some(f.to_string()),
        Arg::Double(f) => Some(f.to_string()),
        _ => None,
    }
}

/// One record of the device (path, tag, value) as the protocol's records.
fn record(tree: &mut Tree, path: &str, tag: &str, value: &Arg, out: &mut Vec<Record>) -> Result<(), String> {
    if !valid_path(path) {
        return Err(format!("not a path: {path:?}"));
    }
    if tag == "x" {
        if let Some(id) = tree.remove(path) {
            out.push(Record::Remove { id });
        }
        return Ok(());
    }
    let bad = || format!("{path}: a value that tag {tag} does not take: {value:?}");
    let v = match tag {
        "n" => Value::Nothing,
        "b" => Value::Bool(value.int().ok_or_else(bad)? != 0),
        "i" => Value::Int(value.int().ok_or_else(bad)?),
        "f" => Value::Float(value.float().ok_or_else(bad)?),
        "s" => Value::Text(guarded(value).ok_or_else(bad)?),
        "c" => {
            let c = value.int().ok_or_else(bad)?;
            Value::Colour([(c >> 16) as u8, (c >> 8) as u8, c as u8, 255])
        }
        "v" => {
            let text = guarded(value).ok_or_else(bad)?;
            let mut floats = Vec::new();
            for w in text.split_whitespace() {
                floats.push(w.parse::<f32>().map_err(|_| bad())?);
            }
            Value::Floats(floats)
        }
        "a" => {
            // Names joined by commas, or `i 0` for none: an empty text may not pass through Max.
            let actions = match value {
                Arg::Text(t) => t.split(',').filter(|s| !s.is_empty()).map(str::to_string).collect(),
                v if v.int() == Some(0) => Vec::new(),
                _ => return Err(bad()),
            };
            let (id, _) = tree.id(path, out);
            out.push(Record::Actions { id, actions });
            return Ok(());
        }
        _ => return Err(format!("{path}: no tag {tag}")),
    };
    let (id, new) = tree.id(path, out);
    // A node just declared holds nothing already.
    if !(new && v == Value::Nothing) {
        out.push(Record::Set { id, value: v });
    }
    Ok(())
}

/// Reads the records of a message from argument `from` on: triples of path, tag and value.
fn records(tree: &mut Tree, args: &[Arg], from: usize, out: &mut Vec<Record>) -> Result<(), String> {
    let rest = args.get(from..).unwrap_or(&[]);
    if rest.len() % 3 != 0 {
        return Err(format!("{} arguments do not make records of three", rest.len()));
    }
    for r in rest.chunks(3) {
        let (Some(path), Some(tag)) = (r[0].text(), r[1].text()) else { return Err(format!("not a record: {r:?}")) };
        record(tree, path, tag, &r[2], out)?;
    }
    Ok(())
}

// ---------------------------------------------------------------------------- time

/// Segments from the device's time pairs (LiveSession.md §6.4).
#[derive(Default)]
pub struct TimeLine {
    /// The last sample count, unwrapped.
    samples: Option<i64>,
    /// The segment published last, which is the line the pairs are held against.
    segment: Option<Segment>,
    /// The lateness of the pairs taken over the last second: (hub time, µs after the line).
    window: VecDeque<(i64, i64)>,
    pub pairs: u64,
    pub late: u64,
    pub segments: u64,
    /// The bar origin: bars are counted on from the start across a change of signature.
    origin: f64,
    /// When the last new sample count arrived, and the first of the burst it is in.
    last_arrival: Option<i64>,
    burst_first: Option<i64>,
    /// The sample counts of the first pairs of the last 64 bursts.
    starts: VecDeque<i64>,
    /// The sample counts between the first pairs of successive bursts, the last 64.
    deltas: VecDeque<i64>,
    /// Where the measure of the sample rate started: hub time and samples.
    rate_from: Option<(i64, i64)>,
    /// Live's audio buffer in samples, and its sample rate, once measured.
    pub buffer: Option<i64>,
    pub sample_rate: Option<i64>,
}

impl TimeLine {
    pub fn new() -> TimeLine {
        TimeLine::default()
    }

    /// Unwraps a 32-bit sample count against the last one.
    fn unwrap(&self, raw: i64) -> i64 {
        let Some(last) = self.samples else { return raw };
        if raw >= i32::MIN as i64 && raw <= i32::MAX as i64 {
            let low = last as u32 as i64;
            let mut d = (raw as u32 as i64) - low;
            if d < -(1 << 31) {
                d += 1 << 32;
            } else if d > (1 << 31) {
                d -= 1 << 32;
            }
            last + d
        } else {
            raw
        }
    }

    /// A pair that arrived at hub time `t`. Returns the segments to publish, if any.
    #[allow(clippy::too_many_arguments)]
    pub fn pair(&mut self, t: i64, playing: bool, beat: f64, tempo: f64, numerator: u8, denominator: u8, samples: i64) -> Option<Vec<Segment>> {
        let s = self.unwrap(samples);
        match self.samples {
            // The same buffer: only its first message is the pair (Design §18.4).
            Some(last) if s == last => return None,
            // Earlier: the audio engine started again; the line starts again.
            Some(last) if s < last => {
                self.segment = None;
                self.last_arrival = None;
                self.burst_first = None;
                self.starts.clear();
                self.deltas.clear();
                self.rate_from = None;
            }
            _ => {}
        }
        self.samples = Some(s);
        // Only the first pair of each of Live's bursts, at a buffer's start, is a pair: the
        // later vectors of a burst arrive with it and are up to a buffer ahead (Design §18.4).
        if !self.measure(t, s) {
            return None;
        }
        self.pairs += 1;
        let flags = if playing { segment_flags::PLAYING } else { 0 };
        let fresh = |time: i64, jump: bool| Segment {
            time,
            beat,
            tempo,
            bar_origin: 0.0,
            numerator,
            denominator,
            flags: flags | if jump { segment_flags::JUMP } else { 0 },
        };
        let Some(seg) = self.segment else {
            return Some(self.publish(fresh(t, true)));
        };
        if seg.playing() != playing {
            return Some(self.publish(fresh(t, true)));
        }
        if !playing {
            if (beat - seg.beat).abs() > 1e-6 {
                return Some(self.publish(fresh(t, true)));
            }
            if (tempo - seg.tempo).abs() > 1e-4 || numerator != seg.numerator || denominator != seg.denominator {
                return Some(self.publish(fresh(t, false)));
            }
            return None;
        }
        // Playing: how far the beat is from the line, as time.
        let off = ((beat - seg.beat_at(t)) * 60_000_000.0 / seg.tempo) as i64;
        if off.abs() > BREAK {
            return Some(self.publish(fresh(t, true)));
        }
        if (tempo - seg.tempo).abs() > 1e-4 || numerator != seg.numerator || denominator != seg.denominator {
            return Some(self.publish(fresh(t, false)));
        }
        // The pair's lateness: when the line reaches its beat, against when it arrived.
        let late = t - seg.time_of(beat).unwrap_or(t);
        if late > LATE {
            self.late += 1;
            return None;
        }
        if late < -CORRECTION {
            // Earlier than the line: the line moves to it.
            return Some(self.publish(fresh(t, false)));
        }
        self.window.push_back((t, late));
        while self.window.front().map(|w| t - w.0 > WINDOW).unwrap_or(false) {
            self.window.pop_front();
        }
        let span = t - self.window.front().map(|w| w.0).unwrap_or(t);
        let earliest = self.window.iter().map(|w| w.1).min().unwrap_or(0);
        if span >= WINDOW * 9 / 10 && earliest > CORRECTION {
            // Every pair of the last second was late: the line moves later by the least.
            return Some(self.publish(fresh(t - late + earliest, false)));
        }
        None
    }

    /// Live's buffer and sample rate from the pairs. Live computes a buffer's signal vectors in
    /// one burst, so the sample count advances by a buffer from the first pair of one burst to
    /// the first of the next.
    ///
    /// True when the pair starts a buffer: the first of its burst and, once the buffer is
    /// known, at the sample count where most bursts start (a poll may catch a burst half done).
    fn measure(&mut self, t: i64, s: i64) -> bool {
        let new_burst = self.last_arrival.map_or(true, |a| (t - a).abs() > BURST_GAP);
        self.last_arrival = Some(t);
        let mut starts = false;
        if new_burst {
            self.starts.push_back(s);
            if self.starts.len() > 64 {
                self.starts.pop_front();
            }
            starts = match self.buffer {
                Some(b) => {
                    let mut counts: HashMap<i64, usize> = HashMap::new();
                    for x in &self.starts {
                        *counts.entry(x.rem_euclid(b)).or_default() += 1;
                    }
                    let phase = counts.into_iter().max_by_key(|(p, n)| (*n, -*p)).map(|(p, _)| p).unwrap_or(0);
                    s.rem_euclid(b) == phase
                }
                None => true,
            };
            if let Some(first) = self.burst_first {
                let d = s - first;
                if d > 0 && d <= 8192 {
                    self.deltas.push_back(d);
                    if self.deltas.len() > 64 {
                        self.deltas.pop_front();
                    }
                }
            }
            self.burst_first = Some(s);
            if self.deltas.len() >= 16 {
                // The most common: a poll that missed a burst gives a multiple, one that caught
                // a burst half done gives less.
                let mut counts: HashMap<i64, usize> = HashMap::new();
                for d in &self.deltas {
                    *counts.entry(*d).or_default() += 1;
                }
                self.buffer = counts.into_iter().max_by_key(|(d, n)| (*n, -*d)).map(|(d, _)| d);
            }
        }
        match self.rate_from {
            None => self.rate_from = Some((t, s)),
            Some((t0, s0)) if t - t0 >= 2_000_000 => {
                let r = (s - s0) as f64 * 1_000_000.0 / (t - t0) as f64;
                if let Some(rate) = RATES.iter().copied().find(|x| (r - *x as f64).abs() < *x as f64 * 0.02) {
                    self.sample_rate = Some(rate);
                }
                self.rate_from = Some((t, s));
            }
            _ => {}
        }
        starts
    }

    /// The buffer and the offset from the beat to Live's MIDI output, in ms (§6.3), once both
    /// the buffer and the rate are known.
    pub fn output(&self) -> Option<(i64, f64)> {
        let (b, r) = (self.buffer?, self.sample_rate?);
        let ms = b as f64 * 1000.0 / r as f64 + MIDI_AFTER_BUFFER;
        Some((b, (ms * 100.0).round() / 100.0))
    }

    /// The segment published last.
    pub fn current(&self) -> Option<Segment> {
        self.segment
    }

    fn publish(&mut self, mut s: Segment) -> Vec<Segment> {
        if let Some(prev) = self.segment {
            if prev.numerator != s.numerator || prev.denominator != s.denominator {
                // Live changes the signature at a bar line: the last one at or before the beat.
                let old = prev.bar_length();
                let k = ((s.beat - self.origin) / old + 1e-6).floor();
                let line = self.origin + k * old;
                self.origin = line - k * s.bar_length();
            }
        }
        s.bar_origin = self.origin;
        self.segment = Some(s);
        self.window.clear();
        self.segments += 1;
        vec![s]
    }
}

// ---------------------------------------------------------------------------- lookahead

/// What a scene says of itself, as far as the lookahead needs it.
#[derive(Clone, Debug, Default, PartialEq)]
struct SceneWatch {
    triggered: bool,
    tempo: Option<f64>,
    numerator: Option<u8>,
    denominator: Option<u8>,
}

/// The few values of the tree the bridge watches to announce what Live knows in advance
/// (LiveSession.md §6.2): the Arrangement's loop, the launch quantisation, and the scenes.
#[derive(Clone, Debug, PartialEq)]
pub struct Watch {
    looping: bool,
    loop_start: f64,
    loop_length: f64,
    quantisation: i64,
    scenes: BTreeMap<usize, SceneWatch>,
    /// A triggered scene and the beat it starts at.
    pending: Option<(usize, f64)>,
}

impl Default for Watch {
    fn default() -> Watch {
        Watch { looping: false, loop_start: 0.0, loop_length: 16.0, quantisation: 4, scenes: BTreeMap::new(), pending: None }
    }
}

/// What a value told means to the watch.
#[derive(Debug, PartialEq)]
enum Noted {
    Nothing,
    /// The lookahead may change.
    Changed,
    /// A scene was triggered now.
    Triggered(usize),
}

fn as_f64(v: &Value) -> Option<f64> {
    match v {
        Value::Float(f) => Some(*f),
        Value::Int(i) => Some(*i as f64),
        _ => None,
    }
}

impl Watch {
    fn note(&mut self, path: &str, v: &Value) -> Noted {
        let before = self.clone();
        match path {
            "song/loop" => self.looping = matches!(v, Value::Bool(true)),
            "song/loop_start" => self.loop_start = as_f64(v).unwrap_or(0.0),
            "song/loop_length" => self.loop_length = as_f64(v).unwrap_or(16.0),
            "song/quantisation" => self.quantisation = as_f64(v).map_or(4, |q| q as i64),
            _ => {
                let parts: Vec<&str> = path.split('/').collect();
                let [ "scenes", j, field ] = parts[..] else { return Noted::Nothing };
                let Ok(j) = j.parse::<usize>() else { return Noted::Nothing };
                let scene = self.scenes.entry(j).or_default();
                match field {
                    "triggered" => {
                        let on = matches!(v, Value::Bool(true));
                        let was = scene.triggered;
                        scene.triggered = on;
                        if on && !was {
                            return Noted::Triggered(j);
                        }
                        if !on && self.pending.map(|p| p.0) == Some(j) {
                            self.pending = None;
                        }
                    }
                    "tempo" => scene.tempo = as_f64(v),
                    "numerator" => scene.numerator = as_f64(v).map(|x| x as u8),
                    "denominator" => scene.denominator = as_f64(v).map(|x| x as u8),
                    _ => return Noted::Nothing,
                }
            }
        }
        if *self == before {
            Noted::Nothing
        } else {
            Noted::Changed
        }
    }

    /// A scene was triggered at `beat` of `seg`: it starts at the next boundary of the launch
    /// quantisation, as the device counts a clip's (§3.3).
    fn trigger(&mut self, j: usize, seg: &Segment, beat: f64) {
        let len = quantum(self.quantisation, seg.bar_length());
        let start = if len <= 0.0 { beat } else { seg.bar_origin + (((beat - seg.bar_origin) / len + 1e-9).floor() + 1.0) * len };
        self.pending = Some((j, start));
    }

    /// The segments known in advance after `seg`, the transport at `beat` (§6.2): a triggered
    /// scene's tempo and signature at its start, then the loop's jump.
    pub fn ahead(&self, seg: &Segment, beat: f64) -> Vec<Segment> {
        let mut out = Vec::new();
        if !seg.playing() {
            return out;
        }
        let loop_end = self.loop_start + self.loop_length;
        let in_loop = self.looping && beat >= self.loop_start - 1e-9 && beat < loop_end - 1e-9;
        let mut last = *seg;
        if let Some((j, start)) = self.pending {
            let scene = self.scenes.get(&j).cloned().unwrap_or_default();
            let sig = scene.numerator.zip(scene.denominator);
            if (scene.tempo.is_some() || sig.is_some()) && start > beat && !(in_loop && start >= loop_end) {
                if let Some(time) = seg.time_of(start) {
                    let mut s = Segment { time, beat: start, flags: segment_flags::PLAYING, ..*seg };
                    if let Some(t) = scene.tempo {
                        s.tempo = t;
                    }
                    if let Some((n, d)) = sig {
                        if (n, d) != (seg.numerator, seg.denominator) {
                            let k = ((start - seg.bar_origin) / seg.bar_length() - 1e-6).ceil();
                            s.numerator = n;
                            s.denominator = d;
                            s.bar_origin = start - k * s.bar_length();
                        }
                    }
                    out.push(s);
                    last = s;
                }
            }
        }
        if in_loop {
            if let Some(time) = last.time_of(loop_end) {
                out.push(Segment { time, beat: self.loop_start, flags: segment_flags::PLAYING | segment_flags::JUMP, ..last });
            }
        }
        out
    }
}

/// The beats of a launch quantisation, as Live counts them (LiveSession.md §3.7); 0 for none.
fn quantum(q: i64, bar: f64) -> f64 {
    match q {
        1 => 8.0 * bar,
        2 => 4.0 * bar,
        3 => 2.0 * bar,
        4 => bar,
        5 => 2.0,
        6 => 4.0 / 3.0,
        7 => 1.0,
        8 => 2.0 / 3.0,
        9 => 0.5,
        10 => 1.0 / 3.0,
        11 => 0.25,
        12 => 1.0 / 6.0,
        13 => 0.125,
        _ => 0.0,
    }
}

// ---------------------------------------------------------------------------- the device

struct Step {
    next_slice: i64,
    args: Vec<Arg>,
    complete: bool,
    /// When its last slice came: a step that walks part of a large set again takes as long as
    /// that walk (a minute for 64 tracks of 32 clips, M9), and is lost only when its slices stop.
    since: Instant,
}

/// A step whose slices stopped this long, or a missing step while a later one waited this long,
/// was lost (§7.3).
const STEP_LOST: Duration = Duration::from_secs(1);
/// The steps held behind one not yet whole, at most: the changes told during a long step.
const STEPS_HELD: usize = 4096;

struct Snapshot {
    generation: i64,
    next_slice: i64,
    args: Vec<Arg>,
}

/// Which end of the source a message is from (LiveSession.md §7.2).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Form {
    /// The Max for Live device: time, commands, and the tree when no script is there.
    Device,
    /// The Remote Script: the tree, and commands when no device is there.
    Script,
}

impl Form {
    fn name(self) -> &'static str {
        match self {
            Form::Device => "device",
            Form::Script => "script",
        }
    }
}

/// One end of the source, as long as it is welcomed.
struct End {
    /// Where it listens.
    address: SocketAddr,
    heard: Instant,
    ping: i32,
    next_ping: Instant,
}

impl End {
    fn new(address: SocketAddr) -> End {
        End { address, heard: Instant::now(), ping: 0, next_ping: Instant::now() + PING_EVERY }
    }
}

/// The source of `live/state` and `live/time`: a peer inside the hub while the device, the
/// script or both are welcomed. The tree is told by one of them, the teller: the script when it
/// is there, since the Live API in Max costs Live far more for a large set (Design §20.4, §21).
struct Source {
    peer: u32,
    rx: Receiver<Out>,
    state_feed: u16,
    time_feed: u16,
    device: Option<End>,
    script: Option<End>,
    tree: Tree,
    /// The generation of the last complete snapshot; 0 before the first.
    generation: i64,
    building: Option<Snapshot>,
    /// Changes of the snapshot being built, kept until it is complete.
    waiting: Vec<Vec<Arg>>,
    /// The next step of changes to apply, counted from 1 in each generation (§7.3).
    next_step: i64,
    /// Steps not applied yet: in slices, or complete and waiting for an earlier one.
    steps: BTreeMap<i64, Step>,
    revision: u64,
    time: TimeLine,
    watch: Watch,
    /// What the teller last said of `source/buffer` and `source/output_offset`.
    told: HashMap<&'static str, Value>,
    /// The buffer and offset the bridge last put in those nodes.
    output_shown: Option<(i64, f64)>,
    interest: Option<Option<Vec<String>>>,
    /// When the bridge last asked for the whole tree again: at most once a second.
    asked_again: Option<Instant>,
}

impl Source {
    /// Who tells the tree.
    fn teller(&self) -> Option<Form> {
        if self.script.is_some() {
            Some(Form::Script)
        } else if self.device.is_some() {
            Some(Form::Device)
        } else {
            None
        }
    }

    fn end(&self, form: Form) -> Option<&End> {
        match form {
            Form::Device => self.device.as_ref(),
            Form::Script => self.script.as_ref(),
        }
    }

    fn end_mut(&mut self, form: Form) -> &mut Option<End> {
        match form {
            Form::Device => &mut self.device,
            Form::Script => &mut self.script,
        }
    }

    /// Where the teller listens.
    fn teller_address(&self) -> Option<SocketAddr> {
        self.teller().and_then(|f| self.end(f)).map(|e| e.address)
    }

    /// Which end a datagram is from: the script sends from the port it listens on; the device
    /// from udpsend's own port, so it is known by its address alone.
    fn form_of(&self, from: SocketAddr) -> Option<Form> {
        if self.script.as_ref().map(|e| e.address == from).unwrap_or(false) {
            return Some(Form::Script);
        }
        if self.device.as_ref().map(|e| e.address.ip() == from.ip()).unwrap_or(false) {
            return Some(Form::Device);
        }
        None
    }

    /// The tree starts again: its teller is new, or said hello again (§7.2). Clients keep what
    /// they have until the next snapshot replaces it.
    fn restart_tree(&mut self) {
        self.tree = Tree::new(self.tree.next);
        self.generation = 0;
        self.building = None;
        self.waiting.clear();
        self.steps.clear();
        self.next_step = 1;
        self.interest = None;
        self.asked_again = None;
    }
}

struct Bridge {
    shared: Arc<Shared>,
    socket: UdpSocket,
    source: Mutex<Option<Source>>,
    summary: Mutex<LiveSummary>,
}

/// Starts the bridge on `port` of 127.0.0.1 (0 for any free one). Returns its address and its
/// threads, which end when the hub stops.
pub(crate) fn start(shared: Arc<Shared>, port: u16) -> io::Result<(SocketAddr, Vec<JoinHandle<()>>)> {
    let socket = UdpSocket::bind((Ipv4Addr::LOCALHOST, port))?;
    socket.set_read_timeout(Some(Duration::from_millis(100)))?;
    let address = socket.local_addr()?;
    let bridge = Arc::new(Bridge {
        shared,
        socket,
        source: Mutex::new(None),
        summary: Mutex::new(LiveSummary { address: address.to_string(), ..Default::default() }),
    });
    bridge.show();
    let b = bridge.clone();
    let receive = thread::Builder::new().name("link-live-receive".into()).spawn(move || b.receive_loop())?;
    let b = bridge;
    let keep = thread::Builder::new().name("link-live".into()).spawn(move || b.keep_loop())?;
    Ok((address, vec![receive, keep]))
}

impl Bridge {
    fn running(&self) -> bool {
        self.shared.running.load(Ordering::SeqCst)
    }

    fn send(&self, to: SocketAddr, address: &str, args: &[Arg]) {
        let _ = self.socket.send_to(&osc::encode(address, args), to);
    }

    fn error(&self, text: String) {
        let mut s = self.summary.lock().unwrap();
        s.errors += 1;
        if s.recent_errors.len() == 6 {
            s.recent_errors.remove(0);
        }
        s.recent_errors.push(text);
    }

    /// Copies the bridge's summary to the hub's.
    fn show(&self) {
        let s = self.summary.lock().unwrap().clone();
        *self.shared.live.lock().unwrap() = Some(s);
    }

    fn receive_loop(&self) {
        let mut buf = vec![0u8; 65536];
        while self.running() {
            let (n, from) = match self.socket.recv_from(&mut buf) {
                Ok(r) => r,
                Err(e) if matches!(e.kind(), io::ErrorKind::WouldBlock | io::ErrorKind::TimedOut) => continue,
                // A port that refused an earlier datagram (Windows reports it here).
                Err(_) => continue,
            };
            let t = self.shared.now();
            let started = Instant::now();
            match osc::decode(&buf[..n]) {
                Some((address, args)) => {
                    self.on_message(t, from, &address, &args);
                    let took = started.elapsed();
                    if took > Duration::from_millis(100) {
                        self.error(format!("{address} took {} ms to handle", took.as_millis()));
                    }
                }
                None => self.error(format!("not an OSC message this reads ({n} bytes): {:?}", String::from_utf8_lossy(&buf[..n.min(64)]))),
            }
        }
        if let Some(s) = self.source.lock().unwrap().take() {
            hub::remove_local_peer(&self.shared, s.peer);
        }
    }

    fn on_message(&self, t: i64, from: SocketAddr, address: &str, args: &[Arg]) {
        if address == "/link/hello" {
            return self.on_hello(from, args);
        }
        let mut guard = self.source.lock().unwrap();
        let Some(form) = guard.as_ref().and_then(|s| s.form_of(from)) else { return };
        if address == "/link/bye" {
            drop(guard);
            return self.end_gone(form, None);
        }
        let s = guard.as_mut().unwrap();
        if let Some(e) = s.end_mut(form).as_mut() {
            e.heard = Instant::now();
        }
        let tells = s.teller() == Some(form);
        let r = match address {
            "/link/time" if form == Form::Device => self.on_time(s, t, args),
            "/link/snapshot" if tells => self.on_snapshot(s, args),
            "/link/changes" if tells => self.on_changes(s, args),
            // The tree of an end that does not tell it (the device, while the script is there),
            // sent before it heard so: dropped.
            "/link/snapshot" | "/link/changes" => Ok(()),
            "/link/result" => self.on_result(s, args),
            "/link/pong" => Ok(()),
            _ => Err(format!("an address the bridge does not know from the {}", form.name())),
        };
        drop(guard);
        if let Err(e) = r {
            let mut shown: Vec<String> = args.iter().take(8).map(|a| format!("{a:?}")).collect();
            if args.len() > 8 {
                shown.push(format!("… {} arguments", args.len()));
            }
            self.error(format!("{address}: {e} [{}]", shown.join(", ")));
        }
    }

    /// `/link/hello`: version, the end's version, Live's version, its port, and `script` from
    /// the script (§7.2).
    fn on_hello(&self, from: SocketAddr, args: &[Arg]) {
        let version = args.first().and_then(Arg::int);
        let end_version = args.get(1).and_then(Arg::text).unwrap_or("").to_string();
        let live_version = args.get(2).and_then(Arg::text).unwrap_or("").to_string();
        let port = args.get(3).and_then(Arg::int).filter(|p| *p > 0 && *p < 65536);
        let form = if args.get(4).and_then(Arg::text) == Some("script") { Form::Script } else { Form::Device };
        let Some(port) = port else { return self.error(format!("/link/hello without a port: {args:?}")) };
        let reply = SocketAddr::new(from.ip(), port as u16);
        let refuse = |text: String| {
            self.send(reply, "/link/refuse", &[Arg::Text(text.clone())]);
            self.summary.lock().unwrap().refused = Some(text);
            self.show();
        };
        if version != Some(MESSAGES) {
            return refuse(format!("the bridge speaks the device's messages version {MESSAGES}, the {} {}", form.name(), version.unwrap_or(0)));
        }
        let mut guard = self.source.lock().unwrap();
        if guard.is_none() {
            let name = if live_version.is_empty() { "Ableton Live".to_string() } else { format!("Ableton Live {live_version}") };
            let (peer, rx) = hub::add_local_peer(&self.shared, role::SOURCE, &name, "link-live");
            let declare = |kind: FeedKind, flags: u8, name: &str| hub::local_frame(&self.shared, peer, Frame::connection(Body::Declare(Declare::feed(kind as u8, flags, name))));
            declare(FeedKind::State, feed_flags::TAKES_COMMANDS, STATE_FEED);
            declare(FeedKind::Time, 0, TIME_FEED);
            let (state, time) = (hub::own_feed(&self.shared, peer, STATE_FEED), hub::own_feed(&self.shared, peer, TIME_FEED));
            let (Some(state_feed), Some(time_feed)) = (state, time) else {
                hub::remove_local_peer(&self.shared, peer);
                let by = hub::publisher_of(&self.shared, STATE_FEED).or_else(|| hub::publisher_of(&self.shared, TIME_FEED)).unwrap_or_default();
                drop(guard);
                return refuse(format!("the feeds live/state and live/time are taken by {by}"));
            };
            *guard = Some(Source {
                peer,
                rx,
                state_feed,
                time_feed,
                device: None,
                script: None,
                tree: Tree::new(1),
                generation: 0,
                building: None,
                waiting: Vec::new(),
                next_step: 1,
                steps: BTreeMap::new(),
                revision: 0,
                time: TimeLine::new(),
                watch: Watch::default(),
                told: HashMap::new(),
                output_shown: None,
                interest: None,
                asked_again: None,
            });
        }
        let s = guard.as_mut().unwrap();
        if let Some(e) = s.end(form) {
            if e.address != reply {
                if e.heard.elapsed() < SILENCE {
                    drop(guard);
                    return refuse(format!("another {} is the source of live/state", form.name()));
                }
                // The other one was silent: this one takes its place.
            }
        }
        let before = s.teller();
        *s.end_mut(form) = Some(End::new(reply));
        if form == Form::Device {
            s.time = TimeLine::new();
        }
        // The tree starts again when this end tells it: a device that says hello while the
        // script tells the tree leaves the tree alone.
        let tells = s.teller() == Some(form);
        if tells {
            s.restart_tree();
        }
        let device = s.device.as_ref().map(|e| e.address);
        let device_tells = s.teller() == Some(Form::Device);
        let (peer_id, teller) = (s.peer, s.teller());
        drop(guard);
        self.send(reply, "/link/welcome", &[Arg::Int(MESSAGES as i32), Arg::Text(self.shared_name())]);
        // The device is told whether it walks the tree (§7.4): when it says hello, and when the
        // script arrives in its place.
        if form == Form::Device || before == Some(Form::Device) {
            if let Some(d) = device {
                self.send(d, "/link/tree", &[Arg::Int(device_tells as i32)]);
            }
        }
        {
            let mut sum = self.summary.lock().unwrap();
            match form {
                Form::Device => {
                    sum.device = Some(reply.to_string());
                    sum.device_version = end_version;
                }
                Form::Script => {
                    sum.script = Some(reply.to_string());
                    sum.script_version = end_version;
                }
            }
            sum.live_version = live_version.clone();
            sum.refused = None;
            // The bridge describes the Live it speaks for (Protocol §6, Channels.md §3).
            let mut about = vec![("product".to_string(), "Ableton Live".to_string())];
            if !live_version.is_empty() {
                about.push(("product.version".into(), live_version.clone()));
            }
            if let Some(t) = teller {
                about.push(("tree".into(), t.name().to_string()));
            }
            if sum.device.is_some() {
                about.push(("device".into(), format!("Max for Live device {}", sum.device_version)));
            }
            if sum.script.is_some() {
                about.push(("script".into(), format!("Remote Script {}", sum.script_version)));
            }
            hub::describe_local_peer(&self.shared, peer_id, link_protocol::peer_kind::WORKSTATION, about);
            if tells {
                sum.teller = form.name().to_string();
                sum.generation = 0;
                sum.nodes = 0;
            }
        }
        self.show();
        // Interest goes at once, so that the teller's first snapshot is of what clients want.
        if tells {
            self.update_interest(true);
        }
    }

    fn shared_name(&self) -> String {
        self.shared.config.lock().unwrap().name.clone()
    }

    /// An end is gone (its bye, or 2 s of silence; §7.6). When both are, the source's feeds are
    /// removed and every peer told. When the script goes and the device stays, the device tells
    /// the tree again.
    fn end_gone(&self, form: Form, why: Option<&str>) {
        let mut guard = self.source.lock().unwrap();
        let Some(s) = guard.as_mut() else { return };
        *s.end_mut(form) = None;
        let mut sum = self.summary.lock().unwrap();
        match form {
            Form::Device => sum.device = None,
            Form::Script => sum.script = None,
        }
        if let Some(w) = why {
            sum.refused = Some(w.to_string());
        }
        if s.device.is_none() && s.script.is_none() {
            let s = guard.take().unwrap();
            sum.teller = String::new();
            drop(sum);
            drop(guard);
            hub::remove_local_peer(&self.shared, s.peer);
            return self.show();
        }
        let mut tell_device = None;
        if form == Form::Script {
            s.restart_tree();
            tell_device = s.device.as_ref().map(|e| e.address);
            sum.teller = Form::Device.name().to_string();
        }
        drop(sum);
        drop(guard);
        if let Some(d) = tell_device {
            self.send(d, "/link/tree", &[Arg::Int(1)]);
            self.update_interest(true);
        }
        self.show();
    }

    fn on_time(&self, d: &mut Source, t: i64, args: &[Arg]) -> Result<(), String> {
        let n = |i: usize| args.get(i).and_then(Arg::int);
        let f = |i: usize| args.get(i).and_then(Arg::float);
        let (Some(playing), Some(beat), Some(tempo), Some(num), Some(den), Some(samples)) = (n(0), f(1), f(2), n(3), n(4), n(5)) else { return Err("not playing, beats, tempo, numerator, denominator, samples".into()) };
        let segments = d.time.pair(t, playing != 0, beat, tempo, num.clamp(1, 255) as u8, den.clamp(1, 255) as u8, samples);
        if let Some(mut segments) = segments {
            let first = segments[0];
            segments.extend(d.watch.ahead(&first, first.beat));
            hub::local_frame(&self.shared, d.peer, Frame::on_feed(d.time_feed, 0, Body::Time(segments)));
        }
        if d.time.output() != d.output_shown {
            let mut out = Vec::new();
            self.show_output(d, &mut out);
            self.publish_changes(d, out);
        }
        let mut s = self.summary.lock().unwrap();
        s.time_pairs = d.time.pairs;
        s.late_pairs = d.time.late;
        s.segments = d.time.segments;
        s.buffer = d.time.buffer;
        s.sample_rate = d.time.sample_rate;
        Ok(())
    }

    fn publish_changes(&self, d: &mut Source, out: Vec<Record>) {
        if !out.is_empty() {
            d.revision += 1;
            hub::local_frame(&self.shared, d.peer, Frame::on_feed(d.state_feed, 0, Body::Changes { revision: d.revision, records: out }));
        }
    }

    /// The teller's records before they are published: the watch takes what it needs, and
    /// `source/buffer` and `source/output_offset`, which the script cannot know and the device
    /// cannot read in Live (LiveSession.md §6.3), get the bridge's measure where the teller says
    /// nothing. A snapshot starts the watch again.
    fn look_at(&self, d: &mut Source, out: &mut Vec<Record>, snapshot: bool) {
        if snapshot {
            d.watch = Watch::default();
            d.told.clear();
            d.output_shown = None;
        }
        let mut ahead = false;
        let mut set_ids = std::collections::HashSet::new();
        let now = self.shared.now();
        for r in out.iter() {
            let Record::Set { id, value } = r else { continue };
            set_ids.insert(*id);
            let Some(path) = d.tree.paths.get(id) else { continue };
            match d.watch.note(path, value) {
                Noted::Nothing => {}
                Noted::Changed => ahead = true,
                Noted::Triggered(j) => {
                    if let Some(seg) = d.time.current() {
                        d.watch.trigger(j, &seg, seg.beat_at(now));
                    }
                    ahead = true;
                }
            }
            for key in [BUFFER_PATH, OFFSET_PATH] {
                if path == key {
                    d.told.insert(key, value.clone());
                }
            }
        }
        // A node declared now and not set holds nothing.
        for r in out.iter() {
            if let Record::Declare { id, .. } = r {
                if !set_ids.contains(id) {
                    if let Some(key) = d.tree.paths.get(id).and_then(|p| [BUFFER_PATH, OFFSET_PATH].into_iter().find(|k| p == k)) {
                        d.told.insert(key, Value::Nothing);
                    }
                }
            }
        }
        d.output_shown = None;
        self.show_output(d, out);
        if ahead {
            if let Some(seg) = d.time.current() {
                let mut segments = vec![seg];
                segments.extend(d.watch.ahead(&seg, seg.beat_at(now)));
                hub::local_frame(&self.shared, d.peer, Frame::on_feed(d.time_feed, 0, Body::Time(segments)));
            }
        }
    }

    /// Puts the bridge's measure of the buffer and the offset into the nodes the teller left
    /// empty.
    fn show_output(&self, d: &mut Source, out: &mut Vec<Record>) {
        let Some((buffer, offset)) = d.time.output() else { return };
        for (key, value) in [(BUFFER_PATH, Value::Int(buffer)), (OFFSET_PATH, Value::Float(offset))] {
            if d.told.get(key) != Some(&Value::Nothing) {
                continue;
            }
            let Some(id) = d.tree.ids.get(key).copied() else { continue };
            out.retain(|r| !matches!(r, Record::Set { id: i, .. } if *i == id));
            out.push(Record::Set { id, value });
        }
        d.output_shown = Some((buffer, offset));
    }

    fn on_snapshot(&self, d: &mut Source, args: &[Arg]) -> Result<(), String> {
        let n = |i: usize| args.get(i).and_then(Arg::int);
        let (Some(generation), Some(slice), Some(last)) = (n(0), n(1), n(2)) else { return Err("no generation, slice and last".into()) };
        if slice == 0 {
            d.building = Some(Snapshot { generation, next_slice: 0, args: Vec::new() });
        }
        let Some(b) = d.building.as_mut().filter(|b| b.generation == generation && b.next_slice == slice) else {
            // A slice lost or out of order: the teller is asked for the whole tree again.
            d.building = None;
            self.ask_again(d);
            return Err(format!("slice {slice} of generation {generation} out of order"));
        };
        b.args.extend_from_slice(&args[3..]);
        b.next_slice += 1;
        if last == 0 {
            let progress = Some((b.generation, b.next_slice));
            self.summary.lock().unwrap().building = progress;
            return Ok(());
        }
        let b = d.building.take().unwrap();
        let mut tree = Tree::new(d.tree.next);
        let mut out = Vec::new();
        if let Err(e) = records(&mut tree, &b.args, 0, &mut out) {
            self.ask_again(d);
            return Err(e);
        }
        d.tree = tree;
        d.generation = b.generation;
        self.look_at(d, &mut out, true);
        d.revision += 1;
        hub::local_frame(&self.shared, d.peer, Frame::on_feed(d.state_feed, 0, Body::Snapshot { revision: d.revision, records: out }));
        d.next_step = 1;
        d.steps.clear();
        let waiting: Vec<Vec<Arg>> = std::mem::take(&mut d.waiting);
        let mut result = Ok(());
        for a in waiting {
            if let Err(e) = self.on_changes(d, &a) {
                result = Err(e);
            }
        }
        let mut s = self.summary.lock().unwrap();
        s.building = None;
        s.snapshots += 1;
        s.generation = d.generation;
        s.nodes = d.tree.len();
        drop(s);
        self.show();
        result
    }

    fn ask_again(&self, d: &mut Source) {
        if d.asked_again.map(|t| t.elapsed() >= Duration::from_secs(1)).unwrap_or(true) {
            d.asked_again = Some(Instant::now());
            if let Some(to) = d.teller_address() {
                self.send(to, "/link/again", &[]);
            }
        }
    }

    /// `/link/changes`: generation, step, slice, last, records (§7.3). Steps are applied in
    /// their order, each as one changes frame once its last slice is in.
    fn on_changes(&self, d: &mut Source, args: &[Arg]) -> Result<(), String> {
        let n = |i: usize| args.get(i).and_then(Arg::int);
        let (Some(generation), Some(step), Some(slice), Some(last)) = (n(0), n(1), n(2), n(3)) else { return Err("no generation, step, slice and last".into()) };
        if generation < d.generation {
            return Ok(());
        }
        if generation > d.generation {
            if d.building.as_ref().map(|b| b.generation == generation).unwrap_or(false) {
                d.waiting.push(args.to_vec());
            }
            return Ok(());
        }
        if step < d.next_step {
            return Ok(());
        }
        let entry = d.steps.entry(step).or_insert_with(|| Step { next_slice: 0, args: Vec::new(), complete: false, since: Instant::now() });
        if slice != entry.next_slice || entry.complete {
            d.steps.clear();
            self.ask_again(d);
            return Err(format!("slice {slice} of step {step} out of order"));
        }
        entry.args.extend_from_slice(&args[4..]);
        entry.next_slice += 1;
        entry.complete = last != 0;
        entry.since = Instant::now();
        let mut result = Ok(());
        while d.steps.get(&d.next_step).map(|s| s.complete).unwrap_or(false) {
            let s = d.steps.remove(&d.next_step).unwrap();
            d.next_step += 1;
            if let Err(e) = self.apply_changes(d, &s.args) {
                result = Err(e);
            }
        }
        self.check_steps(d)?;
        result
    }

    /// A step that stopped coming, or one that never came while a later one waited (a slice or
    /// a step lost): the whole tree again. Checked as changes come, and by the keep loop.
    fn check_steps(&self, d: &mut Source) -> Result<(), String> {
        let lost = match d.steps.get(&d.next_step) {
            Some(s) => s.since.elapsed() > STEP_LOST,
            None => d.steps.values().any(|s| s.since.elapsed() > STEP_LOST),
        };
        if lost || d.steps.len() > STEPS_HELD {
            d.steps.clear();
            self.ask_again(d);
            return Err(format!("step {} never came whole", d.next_step));
        }
        Ok(())
    }

    fn apply_changes(&self, d: &mut Source, args: &[Arg]) -> Result<(), String> {
        let mut out = Vec::new();
        let result = records(&mut d.tree, args, 0, &mut out);
        // What was read before an error is applied: the tree stays as the teller described it.
        self.look_at(d, &mut out, false);
        self.publish_changes(d, out);
        let mut s = self.summary.lock().unwrap();
        s.changes += 1;
        s.nodes = d.tree.len();
        result
    }

    fn on_result(&self, d: &mut Source, args: &[Arg]) -> Result<(), String> {
        let n = |i: usize| args.get(i).and_then(Arg::int);
        let (Some(number), Some(status), Some(reason)) = (n(0), n(1), n(2)) else { return Err("no number, status and reason".into()) };
        let text = args.get(3).and_then(guarded).unwrap_or_default();
        let r = CommandResult { number: number as u32, status: status as u8, reason: reason as u8, text, value: None };
        hub::local_frame(&self.shared, d.peer, Frame::on_feed(d.state_feed, 0, Body::CommandResult(r)));
        Ok(())
    }

    /// The frames the hub sends the bridge as a peer, pings, silence and interest.
    fn keep_loop(&self) {
        let mut next_interest = Instant::now();
        let mut pass = Instant::now();
        while self.running() {
            if pass.elapsed() > Duration::from_millis(500) {
                self.error(format!("the keep loop's pass took {} ms", pass.elapsed().as_millis()));
            }
            pass = Instant::now();
            let rx = self.source.lock().unwrap().as_ref().map(|d| d.rx.clone());
            match rx {
                Some(rx) => {
                    if let Ok(out) = rx.recv_timeout(Duration::from_millis(20)) {
                        self.from_hub(&out);
                        while let Ok(out) = rx.try_recv() {
                            self.from_hub(&out);
                        }
                    }
                }
                None => thread::sleep(Duration::from_millis(20)),
            }
            let mut silent = None;
            let mut pings = Vec::new();
            {
                let mut guard = self.source.lock().unwrap();
                if let Some(s) = guard.as_mut() {
                    for form in [Form::Device, Form::Script] {
                        let Some(e) = s.end_mut(form).as_mut() else { continue };
                        if e.heard.elapsed() > SILENCE {
                            silent = Some((form, e.heard.elapsed()));
                            continue;
                        }
                        if Instant::now() >= e.next_ping {
                            e.next_ping = Instant::now() + PING_EVERY;
                            e.ping = e.ping.wrapping_add(1);
                            pings.push((e.address, e.ping));
                        }
                    }
                    if let Err(e) = self.check_steps(s) {
                        self.error(e);
                    }
                }
            }
            for (to, n) in pings {
                self.send(to, "/link/ping", &[Arg::Int(n)]);
            }
            if let Some((form, since)) = silent {
                self.error(format!("the {} was last heard {} ms ago", form.name(), since.as_millis()));
                self.end_gone(form, Some(&format!("the {} was silent for 2 s", form.name())));
                continue;
            }
            if Instant::now() >= next_interest {
                next_interest = Instant::now() + Duration::from_millis(100);
                self.update_interest(false);
                self.show();
            }
        }
    }

    /// Sends the teller what clients subscribed to, when it changed (§7.4).
    fn update_interest(&self, always: bool) {
        let mut guard = self.source.lock().unwrap();
        let Some(d) = guard.as_mut() else { return };
        let Some(to) = d.teller_address() else { return };
        let now = hub::interest(&self.shared, d.state_feed);
        if !always && d.interest.as_ref() == Some(&now) {
            return;
        }
        d.interest = Some(now.clone());
        drop(guard);
        let mut patterns: Vec<String> = match now {
            None => Vec::new(),
            Some(p) if p.is_empty() => vec!["**".to_string()],
            Some(p) => p,
        };
        // The bridge's own: what it announces in advance (§6.2).
        if !patterns.iter().any(|p| p == "**") {
            patterns.extend(AHEAD_PATTERNS.iter().map(|p| p.to_string()));
        }
        self.send(to, "/link/interest", &patterns.iter().map(|p| Arg::Text(p.clone())).collect::<Vec<_>>());
        self.summary.lock().unwrap().interest = patterns;
    }

    /// A client's command: to the device, which carries it out at its next audio buffer, else
    /// to the script, at its next tick (Design §19).
    fn from_hub(&self, out: &Out) {
        let bytes = &out.bytes[ws::payload_offset(&out.bytes)..];
        let Ok(frame) = Frame::decode(bytes) else { return };
        let Body::Command(c) = frame.body else { return };
        let guard = self.source.lock().unwrap();
        let Some(d) = guard.as_ref().filter(|d| d.state_feed == frame.feed) else { return };
        let Some(path) = d.tree.paths.get(&c.node).cloned() else {
            let r = CommandResult { number: c.number, status: command_status::REFUSED, reason: command_reason::NO_SUCH_NODE, text: "no such node".into(), value: None };
            hub::local_frame(&self.shared, d.peer, Frame::on_feed(d.state_feed, 0, Body::CommandResult(r)));
            return;
        };
        let Some(to) = d.device.as_ref().or(d.script.as_ref()).map(|e| e.address) else { return };
        let mut args = vec![Arg::Int(c.number as i32), Arg::Text(path)];
        match &c.op {
            CommandOp::Set(v) => {
                args.push(Arg::Text("set".into()));
                push_value(&mut args, v);
            }
            CommandOp::Call { action, arguments } => {
                args.push(Arg::Text("call".into()));
                args.push(Arg::Text(action.clone()));
                for v in arguments {
                    push_value(&mut args, v);
                }
            }
        }
        drop(guard);
        self.send(to, "/link/command", &args);
        self.summary.lock().unwrap().commands += 1;
    }
}

/// A value as a tag and its argument (§7.3).
fn push_value(args: &mut Vec<Arg>, v: &Value) {
    let (tag, arg) = match v {
        Value::Nothing => ("n", Arg::Int(0)),
        Value::Bool(b) => ("b", Arg::Int(*b as i32)),
        Value::Int(i) => ("i", Arg::Int((*i).clamp(i32::MIN as i64, i32::MAX as i64) as i32)),
        Value::Float(f) => ("f", Arg::Float(*f as f32)),
        Value::Text(s) => ("s", Arg::Text(format!(":{s}"))),
        Value::Colour(c) => ("c", Arg::Int(((c[0] as i32) << 16) | ((c[1] as i32) << 8) | c[2] as i32)),
        Value::Floats(f) => ("v", Arg::Text(format!(":{}", f.iter().map(|x| x.to_string()).collect::<Vec<_>>().join(" ")))),
    };
    args.push(Arg::Text(tag.into()));
    args.push(arg);
}

#[cfg(test)]
mod tests {
    use super::*;

    fn rec(path: &str, tag: &str, v: Arg) -> Vec<Arg> {
        vec![Arg::Text(path.into()), Arg::Text(tag.into()), v]
    }

    #[test]
    fn records_declare_their_ancestors_once_and_removal_forgets_the_subtree() {
        let mut tree = Tree::new(1);
        let mut out = Vec::new();
        let mut args = rec("tracks/0/name", "s", Arg::Text("Bass".into()));
        args.extend(rec("tracks/0/mute", "b", Arg::Int(1)));
        args.extend(rec("tracks/0", "a", Arg::Text("stop".into())));
        args.extend(rec("song/tempo", "f", Arg::Float(120.0)));
        args.extend(rec("tracks/0/colour", "c", Arg::Int(0xFF94A6)));
        records(&mut tree, &args, 0, &mut out).unwrap();
        assert_eq!(
            out,
            vec![
                Record::Declare { id: 1, parent: 0, name: "tracks".into() },
                Record::Declare { id: 2, parent: 1, name: "0".into() },
                Record::Declare { id: 3, parent: 2, name: "name".into() },
                Record::Set { id: 3, value: Value::Text("Bass".into()) },
                Record::Declare { id: 4, parent: 2, name: "mute".into() },
                Record::Set { id: 4, value: Value::Bool(true) },
                Record::Actions { id: 2, actions: vec!["stop".into()] },
                Record::Declare { id: 5, parent: 0, name: "song".into() },
                Record::Declare { id: 6, parent: 5, name: "tempo".into() },
                Record::Set { id: 6, value: Value::Float(120.0) },
                Record::Declare { id: 7, parent: 2, name: "colour".into() },
                Record::Set { id: 7, value: Value::Colour([255, 148, 166, 255]) },
            ]
        );
        out.clear();
        records(&mut tree, &rec("tracks/0", "x", Arg::Int(0)), 0, &mut out).unwrap();
        assert_eq!(out, vec![Record::Remove { id: 2 }]);
        assert_eq!(tree.len(), 3);
        assert!(records(&mut tree, &rec("tracks//x", "i", Arg::Int(1)), 0, &mut out).is_err());
        assert!(records(&mut tree, &rec("song/tempo", "i", Arg::Text("x".into())), 0, &mut out).is_err());
    }

    /// Pairs of a buffer of 64 samples at 48 kHz (1,333 µs), several a buffer, at 120 a minute.
    fn feed(line: &mut TimeLine, from: i64, buffers: i64, delay: impl Fn(i64) -> i64) -> Vec<Segment> {
        let mut out = Vec::new();
        for k in 0..buffers {
            let samples = 64 * (from + k);
            let t0 = samples * 1_000_000 / 48_000;
            let beat = t0 as f64 * 2.0 / 1_000_000.0;
            for m in 0..3 {
                let t = t0 + delay(from + k) + m * 300;
                if let Some(s) = line.pair(t, true, beat, 120.0, 4, 4, samples) {
                    out.extend(s);
                }
            }
        }
        out
    }

    #[test]
    fn the_first_pair_of_each_buffer_makes_the_line_and_late_ones_are_dropped() {
        let mut line = TimeLine::new();
        // Arrivals 50 µs after the buffer, every 37th 2 ms late.
        let segs = feed(&mut line, 0, 3000, |k| if k % 37 == 5 { 2_000 } else { 50 });
        assert_eq!(segs.len(), 1, "{segs:?}");
        assert_eq!(segs[0].flags, segment_flags::PLAYING | segment_flags::JUMP);
        assert_eq!(line.pairs, 3000);
        assert_eq!(line.late, (0..3000).filter(|k| k % 37 == 5).count() as u64);
        // The line gives each buffer's beat within a microsecond of its arrival.
        let s = segs[0];
        assert!((s.beat_at(2_000_050 + 50) - 4.0).abs() < 0.001);
    }

    #[test]
    fn a_line_that_drifts_is_corrected_and_a_jump_is_a_jump() {
        let mut line = TimeLine::new();
        // The audio clock slower than the hub's by 200 ppm: arrivals later and later.
        let segs = feed(&mut line, 0, 3000, |k| 50 + k * 64 * 1_000_000 / 48_000 / 5000);
        assert!(segs.len() >= 2, "{segs:?}");
        assert!(segs[1..].iter().all(|s| s.flags == segment_flags::PLAYING), "corrections are not jumps");
        assert_eq!(line.late, 0);
        // A jump of the play position.
        let t = 10_000_000;
        let s = line.pair(t, true, 64.0, 120.0, 4, 4, 64 * 3001 + 48_000).unwrap();
        assert_eq!(s[0].flags, segment_flags::PLAYING | segment_flags::JUMP);
        assert_eq!(s[0].beat, 64.0);
        // Stopping, a tempo change.
        let s = line.pair(t + 2000, false, 64.5, 120.0, 4, 4, 64 * 3003 + 48_000).unwrap();
        assert_eq!(s[0].flags, segment_flags::JUMP);
        let s = line.pair(t + 4000, false, 64.5, 90.0, 3, 4, 64 * 3005 + 48_000).unwrap();
        assert_eq!((s[0].tempo, s[0].numerator, s[0].flags), (90.0, 3, 0));
        assert!(line.pair(t + 6000, false, 64.5, 90.0, 3, 4, 64 * 3007 + 48_000).is_none());
    }

    #[test]
    fn sample_counts_unwrap_past_32_bits() {
        let mut line = TimeLine::new();
        line.pair(0, false, 0.0, 120.0, 4, 4, i32::MAX as i64 - 63).unwrap();
        assert_eq!(line.unwrap(i32::MIN as i64), i32::MAX as i64 + 1);
    }

    /// Live's bursts: a buffer of `buffer` samples at 48 kHz, each read by polls of the
    /// scheduler a vector of 64 at a time, all within microseconds of the burst.
    fn bursts(line: &mut TimeLine, buffer: i64, count: i64) {
        for k in 0..count {
            let first = buffer * k;
            let t = first * 1_000_000 / 48_000 + 40;
            for v in 0..buffer / 64 {
                let samples = first + 64 * v;
                let beat = samples as f64 / 48_000.0 * 2.0;
                line.pair(t + v * 5, true, beat, 120.0, 4, 4, samples);
            }
        }
    }

    #[test]
    fn the_buffer_and_the_rate_come_from_the_bursts_of_pairs() {
        for buffer in [64, 128, 512, 2048] {
            let mut line = TimeLine::new();
            bursts(&mut line, buffer, 48_000 * 3 / buffer);
            assert_eq!(line.buffer, Some(buffer), "buffer {buffer}");
            assert_eq!(line.sample_rate, Some(48_000));
            let (b, ms) = line.output().unwrap();
            assert_eq!(b, buffer);
            assert!((ms - (buffer as f64 / 48.0 + MIDI_AFTER_BUFFER)).abs() < 0.01, "{ms}");
        }
        // Not before enough bursts.
        let mut line = TimeLine::new();
        bursts(&mut line, 512, 10);
        assert_eq!(line.output(), None);
        // Only the first pair of a burst is a pair: the line is the buffers' starts.
        let mut line = TimeLine::new();
        bursts(&mut line, 512, 300);
        assert_eq!(line.pairs, 300);
        let seg = line.current().unwrap();
        // Buffer 100 starts at sample 51,200 (1,066,666 µs, beat 2.1333), arriving 40 µs after.
        assert!((seg.beat_at(1_066_667 + 40) - 51_200.0 / 24_000.0).abs() < 1e-4, "{seg:?}");
    }

    #[test]
    fn bars_are_counted_on_across_a_change_of_signature() {
        let mut line = TimeLine::new();
        line.pair(0, true, 0.0, 120.0, 4, 4, 0).unwrap();
        // 3/4 told at beat 8.02, just after the bar line at 8: bars of 3 from beat 8, bar 2 there.
        let s = line.pair(4_010_000, true, 8.02, 120.0, 3, 4, 192_480).unwrap()[0];
        assert_eq!(s.bar_origin, 2.0);
        assert_eq!(s.bar_of(14.0).0, 4, "the bar of 3 at beat 14 (S7)");
        // Back to 4/4 at beat 17 (bar 5 of 3 starts at 17).
        let s = line.pair(8_510_000, true, 17.02, 120.0, 4, 4, 408_480).unwrap()[0];
        assert_eq!(s.bar_of(17.0), (5, 0.0));
    }

    fn playing(beat: f64, tempo: f64) -> Segment {
        Segment { time: 1_000_000, beat, tempo, bar_origin: 0.0, numerator: 4, denominator: 4, flags: segment_flags::PLAYING }
    }

    #[test]
    fn a_triggered_scene_with_a_tempo_and_the_loop_are_announced() {
        let mut w = Watch::default();
        for (p, v) in [("song/loop", Value::Bool(true)), ("song/loop_start", Value::Float(4.0)), ("song/loop_length", Value::Float(16.0)), ("scenes/1/tempo", Value::Float(100.0)), ("scenes/1/numerator", Value::Int(3)), ("scenes/1/denominator", Value::Int(4))] {
            // 16 is the default length already: no change.
            let expect = if p == "song/loop_length" { Noted::Nothing } else { Noted::Changed };
            assert_eq!(w.note(p, &v), expect, "{p}");
        }
        assert_eq!(w.note("scenes/1/name", &Value::Text("x".into())), Noted::Nothing);
        let seg = playing(5.0, 120.0);
        // Only the loop's jump: at beat 20, 7.5 s after beat 5, back to 4.
        let a = w.ahead(&seg, 5.0);
        assert_eq!(a.len(), 1);
        assert_eq!((a[0].time, a[0].beat, a[0].flags), (8_500_000, 4.0, segment_flags::PLAYING | segment_flags::JUMP));
        // Scene 1 triggered at beat 5.5: it starts at the next bar, 8, at 100 in 3/4.
        assert_eq!(w.note("scenes/1/triggered", &Value::Bool(true)), Noted::Triggered(1));
        w.trigger(1, &seg, 5.5);
        let a = w.ahead(&seg, 5.5);
        assert_eq!(a.len(), 2);
        assert_eq!((a[0].time, a[0].beat, a[0].tempo, a[0].numerator, a[0].flags), (2_500_000, 8.0, 100.0, 3, segment_flags::PLAYING));
        assert_eq!(a[0].bar_of(8.0), (2, 0.0), "bars counted on");
        // The loop's end at 20: 12 beats at 100 after beat 8.
        assert_eq!((a[1].time, a[1].beat, a[1].tempo), (2_500_000 + 7_200_000, 4.0, 100.0));
        // The scene no longer triggered (launched or cancelled): only the loop again.
        assert_eq!(w.note("scenes/1/triggered", &Value::Bool(false)), Noted::Changed);
        assert_eq!(w.ahead(&seg, 6.0).len(), 1);
        // Outside the loop, or stopped: nothing.
        assert!(w.ahead(&playing(24.0, 120.0), 24.0).is_empty());
        let mut stopped = seg;
        stopped.flags = 0;
        assert!(w.ahead(&stopped, 5.0).is_empty());
        // A scene with no tempo or signature of its own announces nothing.
        w.note("scenes/0/triggered", &Value::Bool(true));
        w.trigger(0, &seg, 5.5);
        assert_eq!(w.ahead(&seg, 5.5).len(), 1);
    }
}
