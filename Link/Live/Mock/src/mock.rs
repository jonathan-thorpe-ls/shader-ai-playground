//! The mock's engine (Docs/Link/Design.md §10): a Live set, its musical time and its script, as
//! state and time frames. It has no clock and no network of its own: it is told the hub time
//! and returns what to publish, so the same files, commands and times give the same frames.
//!
//! - **State.** The tree of `Link/Specs/LiveSession.md` §3, the same that the device and the
//!   script publish for the same set: the session fixtures hold it (§8). Each step is one
//!   changes frame. The mock's sets have no changes of structure.
//! - **Time.** A section of the tempo and signature map holds from a beat; the transport plays
//!   from an anchor (a hub time and a beat). A frame carries the current segment, every later
//!   section, and the Arrangement loop's jump, all known in advance.
//! - **Commands** (LiveSession §5), carried out as Live was seen to (Design §10): a launch is
//!   `triggered`, with its `start_beat`, until the boundary of the launch quantisation, and then
//!   plays; while the transport is stopped it plays at once and starts the transport. A track's
//!   stop and `stop_clips` mark `fired_slot` −2 and stop at the boundary. A scene launches its
//!   row at the boundary, with its tempo and signature. A locator's jump waits for the boundary
//!   and is told only by the time.

use crate::session::{Device, Ramp, Script, ScriptAction, Session};
use link_protocol::*;
use std::collections::HashMap;

const EPS: f64 = 1e-9;
/// A ramp moves its parameter a step a sixteenth note.
const RAMP_STEP: f64 = 0.25;

/// `names/quantisation`, as Live counts them (LiveSession §3.7).
pub const QUANTISATION_NAMES: [&str; 14] = ["None", "8 Bars", "4 Bars", "2 Bars", "1 Bar", "1/2", "1/2T", "1/4", "1/4T", "1/8", "1/8T", "1/16", "1/16T", "1/32"];

/// What the mock has to publish.
#[derive(Clone, Debug, PartialEq)]
pub enum Output {
    /// A time frame for `live/time`.
    Time(Vec<Segment>),
    /// A changes frame for `live/state`: the revision after it, and its records.
    Changes(u64, Vec<Record>),
}

/// A section of the tempo and signature map, from a beat. Bars are counted from `origin`, so
/// that they go on being counted from the start across a change (Protocol §10).
#[derive(Clone, Debug)]
struct Section {
    beat: f64,
    origin: f64,
    tempo: f64,
    numerator: u8,
    denominator: u8,
}

impl Section {
    fn bar_length(&self) -> f64 {
        self.numerator as f64 * 4.0 / self.denominator as f64
    }

    /// The bar a beat is in, from 0.
    fn bar_at(&self, beat: f64) -> i64 {
        ((beat - self.origin) / self.bar_length() + EPS).floor() as i64
    }
}

/// Whose mixer or devices a node is of.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Mixer {
    Track(usize),
    Return(usize),
    Master,
}

/// What a set of a node does.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Setter {
    None,
    Tempo,
    Playing,
    Quantisation,
    Loop,
    LoopStart,
    LoopLength,
    Flag,
    Unit,
    Pan,
    Parameter(Mixer, usize, usize),
}

/// What a call on a node does.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Target {
    None,
    Song,
    Track(usize),
    Return,
    Slot(usize, usize),
    Scene(usize),
    Locator(usize),
}

struct Node {
    parent: u32,
    name: String,
    path: String,
    value: Value,
    actions: Vec<String>,
    setter: Setter,
    target: Target,
}

#[derive(Clone, Copy, Debug)]
enum Pending {
    Launch(usize, usize),
    Stop(usize),
    Scene(usize),
    Jump(f64),
}

#[derive(Clone, Debug)]
struct RampState {
    track: usize,
    device: usize,
    parameter: usize,
    from: f64,
    to: f64,
    start: f64,
    end: f64,
    next: f64,
}

pub struct Mock {
    session: Session,
    /// The map of the session's file: it acts as the Arrangement's automation.
    map: Vec<Section>,
    /// The map as it plays now: a scene's tempo or signature changes it from its beat.
    sections: Vec<Section>,
    /// The script by beat, in the order written for events at the same beat.
    script: Vec<(f64, ScriptAction)>,

    nodes: Vec<Node>,
    paths: HashMap<String, u32>,
    revision: u64,

    playing: bool,
    anchor_time: i64,
    anchor_beat: f64,
    /// A tempo set by a command, for one section of the map.
    tempo_override: Option<(usize, f64)>,
    next_section: usize,
    script_cursor: usize,
    pending: Vec<(f64, Pending)>,
    ramps: Vec<RampState>,
    /// Each track's playing slot, or −1.
    playing_slot: Vec<i64>,
    /// Each track's fired slot, −1 for none, −2 while a stop is triggered.
    fired_slot: Vec<i64>,
    quantisation: i64,
    looping: bool,
    loop_start: f64,
    loop_length: f64,
    /// Set by a step that changed the map or jumped: a time frame follows its changes.
    retime: Option<bool>,
    jump_to: Option<f64>,
}

impl Mock {
    pub fn new(session: Session, script: Script) -> Mock {
        let map = build_map(&session);
        let mut script: Vec<(f64, ScriptAction)> = script.events.iter().map(|e| (beat_of_bar(&map, e.bar as i64 - 1), e.action.clone())).collect();
        script.sort_by(|a, b| a.0.partial_cmp(&b.0).unwrap());
        let song = session.song.clone();
        let mut m = Mock {
            sections: map.clone(),
            map,
            script,
            nodes: Vec::new(),
            paths: HashMap::new(),
            revision: 1,
            playing: false,
            anchor_time: 0,
            anchor_beat: song.position,
            tempo_override: None,
            next_section: 1,
            script_cursor: 0,
            pending: Vec::new(),
            ramps: Vec::new(),
            playing_slot: session.tracks.iter().map(|t| if t.playing_slot >= 0 { t.playing_slot } else { -1 }).collect(),
            fired_slot: session.tracks.iter().map(|t| t.fired_slot).collect(),
            quantisation: song.quantisation,
            looping: song.looping,
            loop_start: song.loop_start,
            loop_length: song.loop_length,
            retime: None,
            jump_to: None,
            session,
        };
        m.build_tree();
        // What the file has triggered happens at its start beat, or the next boundary.
        for t in 0..m.fired_slot.len() {
            let f = m.fired_slot[t];
            if f >= 0 {
                let at = m.session.tracks[t].clips.get(f as usize).cloned().flatten().and_then(|c| c.start_beat).unwrap_or_else(|| m.boundary(m.anchor_beat, m.quantisation_of(t, f as usize)));
                m.pending.push((at, Pending::Launch(t, f as usize)));
            } else if f == -2 {
                let at = m.boundary(m.anchor_beat, m.quantisation);
                m.pending.push((at, Pending::Stop(t)));
            }
        }
        m
    }

    /// The set the mock was made from.
    pub fn session(&self) -> &Session {
        &self.session
    }

    // ------------------------------------------------------------------------ the tree

    fn add(&mut self, parent: u32, name: &str, value: Value) -> u32 {
        let path = if parent == 0 { name.to_string() } else { format!("{}/{}", self.nodes[parent as usize - 1].path, name) };
        self.nodes.push(Node { parent, name: name.into(), path: path.clone(), value, actions: Vec::new(), setter: Setter::None, target: Target::None });
        let id = self.nodes.len() as u32;
        self.paths.insert(path, id);
        id
    }

    fn add_set(&mut self, parent: u32, name: &str, value: Value, setter: Setter) -> u32 {
        let id = self.add(parent, name, value);
        self.node(id).setter = setter;
        id
    }

    fn act(&mut self, id: u32, actions: &[&str], target: Target) {
        let n = self.node(id);
        n.actions = actions.iter().map(|a| a.to_string()).collect();
        n.target = target;
    }

    fn node(&mut self, id: u32) -> &mut Node {
        &mut self.nodes[id as usize - 1]
    }

    fn build_tree(&mut self) {
        let s = self.session.clone();
        let song = self.add(0, "song", Value::Nothing);
        self.act(song, &["start", "stop", "continue", "stop_clips"], Target::Song);
        self.add(song, "name", Value::Text(s.song.name.clone()));
        let first = self.sections[self.section_at(self.anchor_beat)].clone();
        self.add_set(song, "tempo", Value::Float(s.song.tempo), Setter::Tempo);
        self.add(song, "numerator", Value::Int(first.numerator as i64));
        self.add(song, "denominator", Value::Int(first.denominator as i64));
        self.add_set(song, "playing", Value::Bool(s.song.playing), Setter::Playing);
        self.add_set(song, "quantisation", Value::Int(s.song.quantisation), Setter::Quantisation);
        self.add_set(song, "loop", Value::Bool(s.song.looping), Setter::Loop);
        self.add_set(song, "loop_start", Value::Float(s.song.loop_start), Setter::LoopStart);
        self.add_set(song, "loop_length", Value::Float(s.song.loop_length), Setter::LoopLength);
        self.add(song, "root", Value::Int(s.song.root));
        self.add(song, "scale", Value::Text(s.song.scale.clone()));
        self.add(song, "intervals", Value::Floats(s.song.intervals.iter().map(|v| *v as f32).collect()));
        let locators = self.add(song, "locators", Value::Nothing);
        for (n, l) in s.song.locators.iter().enumerate() {
            let ln = self.add(locators, &n.to_string(), Value::Nothing);
            self.act(ln, &["jump"], Target::Locator(n));
            self.add(ln, "name", Value::Text(l.name.clone()));
            self.add(ln, "beat", Value::Float(l.beat));
        }

        let tracks = self.add(0, "tracks", Value::Nothing);
        for (ti, track) in s.tracks.iter().enumerate() {
            let tn = self.add(tracks, &ti.to_string(), Value::Nothing);
            self.act(tn, &["stop"], Target::Track(ti));
            self.add(tn, "id", Value::Int(track.id));
            self.add(tn, "name", Value::Text(track.name.clone()));
            self.add(tn, "colour", colour(track.colour));
            self.add(tn, "type", Value::Text(track.kind.clone()));
            self.add(tn, "group", Value::Int(track.group));
            self.add_set(tn, "mute", Value::Bool(track.mute), Setter::Flag);
            self.add_set(tn, "solo", Value::Bool(track.solo), Setter::Flag);
            if let Some(arm) = track.arm {
                self.add_set(tn, "arm", Value::Bool(arm), Setter::Flag);
            }
            self.add_set(tn, "volume", Value::Float(track.volume), Setter::Unit);
            self.add_set(tn, "pan", Value::Float(track.pan), Setter::Pan);
            let sends = self.add(tn, "sends", Value::Nothing);
            for (si, v) in track.sends.iter().enumerate() {
                self.add_set(sends, &si.to_string(), Value::Float(*v), Setter::Unit);
            }
            self.add(tn, "playing_slot", Value::Int(self.playing_slot[ti]));
            self.add(tn, "fired_slot", Value::Int(self.fired_slot[ti]));
            let clips = self.add(tn, "clips", Value::Nothing);
            for j in 0..s.slots() {
                let clip = track.clips.get(j).cloned().flatten();
                let sn = self.add(clips, &j.to_string(), Value::Nothing);
                self.add(sn, "has_clip", Value::Bool(clip.is_some()));
                if let Some(c) = &clip {
                    self.act(sn, &["launch"], Target::Slot(ti, j));
                    self.add(sn, "name", Value::Text(c.name.clone()));
                    self.add(sn, "colour", colour(c.colour.unwrap_or(track.colour)));
                    self.add(sn, "length", Value::Float(c.length));
                    self.add(sn, "looping", Value::Bool(c.looping));
                    self.add(sn, "loop_start", Value::Float(c.loop_start));
                    self.add(sn, "loop_end", Value::Float(c.loop_end.unwrap_or(c.length)));
                }
                let fired = self.fired_slot[ti] == j as i64;
                self.add(sn, "playing", Value::Bool(self.playing_slot[ti] == j as i64));
                self.add(sn, "triggered", Value::Bool(fired));
                let start = clip.as_ref().and_then(|c| c.start_beat).filter(|_| fired);
                self.add(sn, "start_beat", start.map_or(Value::Nothing, Value::Float));
                if track.kind == "midi" && clip.is_some() {
                    let active = fired || self.playing_slot[ti] == j as i64;
                    self.add(sn, "notes", self.notes_value(ti, j, active));
                }
            }
            self.add_devices(tn, Mixer::Track(ti), &track.devices);
        }

        let scenes = self.add(0, "scenes", Value::Nothing);
        for (j, scene) in s.scenes.iter().enumerate() {
            let sn = self.add(scenes, &j.to_string(), Value::Nothing);
            self.act(sn, &["launch"], Target::Scene(j));
            self.add(sn, "id", Value::Int(scene.id));
            self.add(sn, "name", Value::Text(scene.name.clone()));
            self.add(sn, "colour", colour(scene.colour));
            self.add(sn, "triggered", Value::Bool(scene.triggered));
            self.add(sn, "tempo", scene.tempo.map_or(Value::Nothing, Value::Float));
            let sig = scene.numerator.zip(scene.denominator);
            self.add(sn, "numerator", sig.map_or(Value::Nothing, |s| Value::Int(s.0 as i64)));
            self.add(sn, "denominator", sig.map_or(Value::Nothing, |s| Value::Int(s.1 as i64)));
        }

        let returns = self.add(0, "returns", Value::Nothing);
        for (ri, r) in s.returns.iter().enumerate() {
            let rn = self.add(returns, &ri.to_string(), Value::Nothing);
            self.act(rn, &["stop"], Target::Return);
            self.add(rn, "id", Value::Int(r.id));
            self.add(rn, "name", Value::Text(r.name.clone()));
            self.add(rn, "colour", colour(r.colour));
            self.add_set(rn, "mute", Value::Bool(r.mute), Setter::Flag);
            self.add_set(rn, "solo", Value::Bool(r.solo), Setter::Flag);
            self.add_set(rn, "volume", Value::Float(r.volume), Setter::Unit);
            self.add_set(rn, "pan", Value::Float(r.pan), Setter::Pan);
            let sends = self.add(rn, "sends", Value::Nothing);
            for (si, v) in r.sends.iter().enumerate() {
                self.add_set(sends, &si.to_string(), Value::Float(*v), Setter::Unit);
            }
            self.add_devices(rn, Mixer::Return(ri), &r.devices);
        }

        let master = self.add(0, "master", Value::Nothing);
        self.add_set(master, "volume", Value::Float(s.master.volume), Setter::Unit);
        self.add_set(master, "pan", Value::Float(s.master.pan), Setter::Pan);
        self.add_devices(master, Mixer::Master, &s.master.devices);

        let names = self.add(0, "names", Value::Nothing);
        let q = self.add(names, "quantisation", Value::Nothing);
        for (n, name) in QUANTISATION_NAMES.iter().enumerate() {
            self.add(q, &n.to_string(), Value::Text(name.to_string()));
        }

        let source = self.add(0, "source", Value::Nothing);
        let src = &s.source;
        self.add(source, "form", Value::Text(src.form.clone()));
        let version = if src.version.is_empty() { env!("CARGO_PKG_VERSION").to_string() } else { src.version.clone() };
        self.add(source, "version", Value::Text(version));
        self.add(source, "live", Value::Text(src.live.clone()));
        self.add(source, "part", Value::Text(src.part.clone()));
        self.add(source, "buffer", src.buffer.map_or(Value::Nothing, Value::Int));
        self.add(source, "output_offset", src.output_offset.map_or(Value::Nothing, Value::Float));
        self.add(source, "errors", Value::Int(src.errors));
    }

    fn add_devices(&mut self, parent: u32, mixer: Mixer, devices: &[Device]) {
        let dn = self.add(parent, "devices", Value::Nothing);
        for (di, device) in devices.iter().enumerate() {
            let d = self.add(dn, &di.to_string(), Value::Nothing);
            self.add(d, "name", Value::Text(device.name.clone()));
            self.add(d, "class", Value::Text(device.class.clone().unwrap_or_else(|| device.name.clone())));
            self.add(d, "on", Value::Bool(device.on));
            let ps = self.add(d, "parameters", Value::Nothing);
            for (pi, p) in device.parameters.iter().enumerate() {
                let pn = self.add(ps, &pi.to_string(), Value::Nothing);
                self.add(pn, "name", Value::Text(p.name.clone()));
                self.add_set(pn, "value", Value::Float(p.value), Setter::Parameter(mixer, di, pi));
                self.add(pn, "min", Value::Float(p.min));
                self.add(pn, "max", Value::Float(p.max));
                self.add(pn, "display", Value::Text(p.display.clone().unwrap_or_else(|| display(p.value))));
                self.add(pn, "quantized", Value::Bool(p.quantized));
            }
        }
    }

    fn devices(&self, mixer: Mixer) -> &[Device] {
        match mixer {
            Mixer::Track(t) => &self.session.tracks[t].devices,
            Mixer::Return(r) => &self.session.returns[r].devices,
            Mixer::Master => &self.session.master.devices,
        }
    }

    /// The whole tree, as a snapshot's records.
    pub fn snapshot(&self) -> (u64, Vec<Record>) {
        let mut records = Vec::with_capacity(self.nodes.len() * 2);
        for (i, n) in self.nodes.iter().enumerate() {
            let id = i as u32 + 1;
            records.push(Record::Declare { id, parent: n.parent, name: n.name.clone() });
            if n.value != Value::Nothing {
                records.push(Record::Set { id, value: n.value.clone() });
            }
            if !n.actions.is_empty() {
                records.push(Record::Actions { id, actions: n.actions.clone() });
            }
        }
        (self.revision, records)
    }

    /// The id of the node at a path, such as `tracks/0/clips/1/playing`.
    pub fn id_of(&self, path: &str) -> Option<u32> {
        self.paths.get(path).copied()
    }

    /// The value of a node.
    pub fn value(&self, id: u32) -> Option<&Value> {
        self.nodes.get((id as usize).checked_sub(1)?).map(|n| &n.value)
    }

    pub fn value_at(&self, path: &str) -> Option<&Value> {
        self.id_of(path).and_then(|id| self.value(id))
    }

    /// The node of a clip slot, for tests and the scenes' commands.
    pub fn slot_node(&self, track: usize, slot: usize) -> u32 {
        self.id_of(&format!("tracks/{track}/clips/{slot}")).expect("a slot")
    }

    fn set(&mut self, id: u32, value: Value, records: &mut Vec<Record>) {
        let n = &mut self.nodes[id as usize - 1];
        if n.value != value {
            n.value = value.clone();
            records.push(Record::Set { id, value });
        }
    }

    fn put(&mut self, path: &str, value: Value, records: &mut Vec<Record>) {
        if let Some(id) = self.id_of(path) {
            self.set(id, value, records);
        }
    }

    // ------------------------------------------------------------------------ time

    pub fn playing(&self) -> bool {
        self.playing
    }

    fn section_at(&self, beat: f64) -> usize {
        self.sections.iter().rposition(|s| s.beat <= beat + EPS).unwrap_or(0)
    }

    fn tempo_of(&self, section: usize) -> f64 {
        match self.tempo_override {
            Some((i, t)) if i == section => t,
            _ => self.sections[section].tempo,
        }
    }

    /// The end of the Arrangement's loop, while it holds: it is on, and the transport is
    /// before its end.
    fn loop_end(&self) -> Option<f64> {
        let end = self.loop_start + self.loop_length;
        (self.looping && self.anchor_beat < end - EPS).then_some(end)
    }

    /// The hub time at which the transport reaches a beat, from the anchor; the anchor's time
    /// for a beat before it.
    fn time_of(&self, beat: f64) -> i64 {
        let mut t = self.anchor_time as f64;
        let mut b = self.anchor_beat;
        let mut i = self.section_at(b);
        while b < beat - EPS {
            let end = self.sections.get(i + 1).map_or(f64::INFINITY, |s| s.beat);
            let to = end.min(beat);
            t += (to - b) * 60_000_000.0 / self.tempo_of(i);
            b = to;
            if to >= end - EPS {
                i += 1;
            }
        }
        t.round() as i64
    }

    /// The beat at a hub time: held while stopped, at most the loop's end.
    pub fn beat_at(&self, time: i64) -> f64 {
        if !self.playing {
            return self.anchor_beat;
        }
        let mut t = self.anchor_time as f64;
        let mut b = self.anchor_beat;
        let mut i = self.section_at(b);
        let limit = self.loop_end().unwrap_or(f64::INFINITY);
        loop {
            let end = self.sections.get(i + 1).map_or(f64::INFINITY, |s| s.beat).min(limit);
            let tempo = self.tempo_of(i);
            let span = (end - b) * 60_000_000.0 / tempo;
            if time as f64 <= t + span || end >= limit - EPS {
                return (b + (time as f64 - t) * tempo / 60_000_000.0).min(limit);
            }
            t += span;
            b = end;
            i += 1;
        }
    }

    fn segment_of(&self, s: &Section, tempo: f64, time: i64, beat: f64, flags: u8) -> Segment {
        Segment { time, beat, tempo, bar_origin: s.origin, numerator: s.numerator, denominator: s.denominator, flags }
    }

    /// The map after the transport goes back (a start or the loop's jump): the file's, when
    /// it has changes, as automation would; else the tempo and signature of now, which Live
    /// keeps.
    fn rewound(&self) -> Vec<Section> {
        if self.map.len() > 1 {
            return self.map.clone();
        }
        let i = self.section_at(self.beat_at_anchor());
        let s = &self.sections[i];
        vec![Section { beat: f64::NEG_INFINITY, tempo: self.tempo_of(i), ..s.clone() }]
    }

    fn beat_at_anchor(&self) -> f64 {
        self.anchor_beat
    }

    /// The time frame of now: the current segment, every later section, and the loop's jump.
    pub fn time_frame(&self, now: i64, jump: bool) -> Vec<Segment> {
        let jump_flag = if jump { segment_flags::JUMP } else { 0 };
        if !self.playing {
            let i = self.section_at(self.anchor_beat);
            return vec![self.segment_of(&self.sections[i], self.tempo_of(i), now, self.anchor_beat, jump_flag)];
        }
        let i = self.section_at(self.beat_at(now));
        let s = &self.sections[i];
        let (t, b) = if s.beat > self.anchor_beat + EPS { (self.time_of(s.beat), s.beat) } else { (self.anchor_time, self.anchor_beat) };
        let mut segments = vec![self.segment_of(s, self.tempo_of(i), t, b, segment_flags::PLAYING | jump_flag)];
        let limit = self.loop_end().unwrap_or(f64::INFINITY);
        for j in i + 1..self.sections.len() {
            let beat = self.sections[j].beat;
            if beat >= limit - EPS || segments.len() >= 200 {
                break;
            }
            segments.push(self.segment_of(&self.sections[j], self.tempo_of(j), self.time_of(beat), beat, segment_flags::PLAYING));
        }
        if let Some(l) = self.loop_end() {
            let map = self.rewound();
            let k = map.iter().rposition(|s| s.beat <= self.loop_start + EPS).unwrap_or(0);
            segments.push(self.segment_of(&map[k], map[k].tempo, self.time_of(l), self.loop_start, segment_flags::PLAYING | segment_flags::JUMP));
        }
        segments
    }

    /// The beats a launch quantisation (as Live counts it) waits for, 0 for none.
    fn quantum(&self, q: i64, s: &Section) -> f64 {
        let bar = s.bar_length();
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

    /// The next boundary of a launch quantisation after a beat, counted from the bars: the
    /// beat itself for none. A change of the map or the loop's end comes first.
    fn boundary(&self, beat: f64, q: i64) -> f64 {
        let i = self.section_at(beat);
        let s = &self.sections[i];
        let len = self.quantum(q, s);
        if len <= 0.0 {
            return beat;
        }
        let mut line = s.origin + (((beat - s.origin) / len + EPS).floor() + 1.0) * len;
        if let Some(next) = self.sections.get(i + 1) {
            line = line.min(next.beat);
        }
        if let Some(l) = self.loop_end() {
            line = line.min(l);
        }
        line
    }

    /// A clip's launch quantisation: its own, else the song's.
    fn quantisation_of(&self, track: usize, slot: usize) -> i64 {
        let own = self.session.tracks[track].clips.get(slot).cloned().flatten().map_or(0, |c| c.launch_quantization);
        if own > 0 {
            own - 1
        } else {
            self.quantisation
        }
    }

    // ------------------------------------------------------------------------ the transport

    /// Starts from the start of the Arrangement.
    pub fn start(&mut self, now: i64) -> Vec<Output> {
        self.advance(now);
        self.sections = self.rewound();
        self.tempo_override = None;
        self.play_from(now, 0.0)
    }

    /// Plays on from where it stopped.
    pub fn resume(&mut self, now: i64) -> Vec<Output> {
        self.advance(now);
        let beat = self.beat_at(now);
        self.play_from(now, beat)
    }

    pub fn stop(&mut self, now: i64) -> Vec<Output> {
        let mut out = self.advance(now);
        if !self.playing {
            return out;
        }
        self.anchor_beat = self.beat_at(now);
        self.anchor_time = now;
        self.playing = false;
        let mut records = Vec::new();
        self.put("song/playing", Value::Bool(false), &mut records);
        out.push(Output::Time(self.time_frame(now, false)));
        self.push_changes(&mut out, records);
        out
    }

    fn play_from(&mut self, now: i64, beat: f64) -> Vec<Output> {
        let mut out = Vec::new();
        let mut records = Vec::new();
        self.anchor_time = now;
        self.anchor_beat = beat;
        self.playing = true;
        self.reset_cursors(beat, &mut records);
        self.put("song/playing", Value::Bool(true), &mut records);
        out.push(Output::Time(self.time_frame(now, true)));
        self.push_changes(&mut out, records);
        // What falls on the starting beat happens now.
        out.extend(self.advance(now));
        out
    }

    /// Sets the cursors for playing from a beat. What is pending for a beat already passed happens
    /// at the first beat; what is pending for a later beat (a launch of a session file that was
    /// playing, with its `start_beat`) keeps its beat.
    fn reset_cursors(&mut self, beat: f64, records: &mut Vec<Record>) {
        self.next_section = self.sections.iter().position(|s| s.beat > beat + EPS).unwrap_or(self.sections.len());
        self.script_cursor = self.script.iter().position(|(b, _)| *b >= beat - EPS).unwrap_or(self.script.len());
        for p in &mut self.pending {
            p.0 = p.0.max(beat);
        }
        self.ramps.retain(|r| r.end > beat + EPS && r.start <= beat + EPS);
        self.section_state(self.section_at(beat), records);
    }

    fn section_state(&mut self, i: usize, records: &mut Vec<Record>) {
        let (tempo, s) = (self.tempo_of(i), self.sections[i].clone());
        self.put("song/tempo", Value::Float(tempo), records);
        self.put("song/numerator", Value::Int(s.numerator as i64), records);
        self.put("song/denominator", Value::Int(s.denominator as i64), records);
    }

    /// The beat of the next thing to do while playing.
    fn next_beat(&self) -> Option<f64> {
        let limit = self.loop_end().unwrap_or(f64::INFINITY);
        let mut next = self.loop_end();
        let mut consider = |b: f64| {
            if b < limit - EPS && next.map_or(true, |n| b < n) {
                next = Some(b);
            }
        };
        if let Some(s) = self.sections.get(self.next_section) {
            consider(s.beat);
        }
        if let Some((b, _)) = self.script.get(self.script_cursor) {
            consider(*b);
        }
        for (b, _) in &self.pending {
            consider(*b);
        }
        for r in &self.ramps {
            consider(r.next);
        }
        next
    }

    /// The hub time of the next thing to do; None while stopped.
    pub fn next_due(&self) -> Option<i64> {
        if !self.playing {
            return None;
        }
        self.next_beat().map(|b| self.time_of(b))
    }

    /// Does everything due up to a hub time, each beat's in one step.
    pub fn advance(&mut self, now: i64) -> Vec<Output> {
        let mut out = Vec::new();
        while self.playing {
            let Some(beat) = self.next_beat() else { break };
            let time = self.time_of(beat);
            if time > now {
                break;
            }
            let mut records = Vec::new();
            if self.loop_end().is_some_and(|l| beat >= l - EPS) {
                // The loop: back to its start, as announced.
                self.sections = self.rewound();
                self.tempo_override = None;
                self.anchor_time = time;
                self.anchor_beat = self.loop_start;
                self.ramps.clear();
                self.reset_cursors(self.loop_start, &mut records);
                out.push(Output::Time(self.time_frame(time, true)));
                self.push_changes(&mut out, records);
                continue;
            }
            self.apply_beat(beat, &mut records);
            if let Some(to) = self.jump_to.take() {
                self.anchor_time = time;
                self.anchor_beat = to;
                self.ramps.clear();
                self.reset_cursors(to, &mut records);
                self.retime = Some(true);
            }
            match self.retime.take() {
                Some(jump) => {
                    // The time first: a client then sees the state of the new map with it.
                    out.push(Output::Time(self.time_frame(time, jump)));
                    self.push_changes(&mut out, records);
                }
                None => self.push_changes(&mut out, records),
            }
        }
        out
    }

    fn push_changes(&mut self, out: &mut Vec<Output>, records: Vec<Record>) {
        if !records.is_empty() {
            self.revision += 1;
            out.push(Output::Changes(self.revision, records));
        }
    }

    fn apply_beat(&mut self, beat: f64, records: &mut Vec<Record>) {
        while self.sections.get(self.next_section).is_some_and(|s| s.beat <= beat + EPS) {
            let i = self.next_section;
            self.next_section += 1;
            self.section_state(i, records);
        }
        let mut i = 0;
        while i < self.pending.len() {
            if self.pending[i].0 <= beat + EPS {
                let (_, p) = self.pending.remove(i);
                match p {
                    Pending::Launch(t, s) => self.launch_now(t, s, records),
                    Pending::Stop(t) => self.stop_track_now(t, records),
                    Pending::Scene(j) => self.scene_now(j, beat, records),
                    Pending::Jump(to) => self.jump_to = Some(to),
                }
            } else {
                i += 1;
            }
        }
        while self.script.get(self.script_cursor).is_some_and(|(b, _)| *b <= beat + EPS) {
            let action = self.script[self.script_cursor].1.clone();
            self.script_cursor += 1;
            self.run_script(beat, &action, records);
        }
        let mut stepped = Vec::new();
        for r in self.ramps.iter_mut() {
            if r.next <= beat + EPS {
                let x = ((r.next - r.start) / (r.end - r.start)).clamp(0.0, 1.0);
                stepped.push((r.track, r.device, r.parameter, r.from + (r.to - r.from) * x));
                r.next += RAMP_STEP;
                if r.next > r.end + EPS {
                    r.next = f64::INFINITY;
                }
            }
        }
        self.ramps.retain(|r| r.next.is_finite());
        for (t, d, p, v) in stepped {
            self.set_parameter(&format!("tracks/{t}/devices/{d}/parameters/{p}"), v, records);
        }
    }

    fn set_parameter(&mut self, path: &str, v: f64, records: &mut Vec<Record>) {
        self.put(&format!("{path}/value"), Value::Float(v), records);
        self.put(&format!("{path}/display"), Value::Text(display(v)), records);
    }

    fn run_script(&mut self, beat: f64, action: &ScriptAction, records: &mut Vec<Record>) {
        match action {
            ScriptAction::Launch([t, s]) => {
                self.forget_pending(*t);
                self.launch_now(*t, *s, records);
            }
            ScriptAction::Stop(t) => {
                self.forget_pending(*t);
                self.stop_track_now(*t, records);
            }
            ScriptAction::Mute((t, m)) => self.put(&format!("tracks/{t}/mute"), Value::Bool(*m), records),
            ScriptAction::Ramp(Ramp { track, device, parameter, to, bars }) => {
                let from = match self.value_at(&format!("tracks/{track}/devices/{device}/parameters/{parameter}/value")) {
                    Some(Value::Float(v)) => *v,
                    _ => *to,
                };
                let bar = self.sections[self.section_at(beat)].bar_at(beat);
                let end = beat_of_bar(&self.sections, bar + *bars as i64);
                self.ramps.retain(|r| !(r.track == *track && r.device == *device && r.parameter == *parameter));
                self.ramps.push(RampState { track: *track, device: *device, parameter: *parameter, from, to: *to, start: beat, end, next: beat + RAMP_STEP });
            }
        }
    }

    // ------------------------------------------------------------------------ slots and scenes

    /// A track's launch or stop that waits is replaced by a later one.
    fn forget_pending(&mut self, track: usize) {
        self.pending.retain(|(_, p)| !matches!(p, Pending::Launch(t, _) | Pending::Stop(t) if *t == track));
    }

    /// The value of a MIDI clip's `notes`: its notes while it plays or is triggered, else nothing.
    fn notes_value(&self, track: usize, slot: usize, active: bool) -> Value {
        match self.session.tracks[track].clips.get(slot).cloned().flatten() {
            Some(c) if active => Value::Floats(c.notes_value()),
            _ => Value::Nothing,
        }
    }

    /// A slot's `notes` after its playing or triggered state changed (a slot with no such node
    /// is left alone).
    fn notes_for(&mut self, track: usize, slot: i64, records: &mut Vec<Record>) {
        if slot < 0 {
            return;
        }
        let active = self.playing_slot[track] == slot || self.fired_slot[track] == slot;
        let value = self.notes_value(track, slot as usize, active);
        self.put(&format!("tracks/{track}/clips/{slot}/notes"), value, records);
    }

    fn set_fired(&mut self, track: usize, fired: i64, start: Option<f64>, records: &mut Vec<Record>) {
        let old = self.fired_slot[track];
        if old >= 0 && old != fired {
            self.put(&format!("tracks/{track}/clips/{old}/triggered"), Value::Bool(false), records);
            self.put(&format!("tracks/{track}/clips/{old}/start_beat"), Value::Nothing, records);
        }
        self.fired_slot[track] = fired;
        self.put(&format!("tracks/{track}/fired_slot"), Value::Int(fired), records);
        if fired >= 0 {
            self.put(&format!("tracks/{track}/clips/{fired}/triggered"), Value::Bool(true), records);
            self.put(&format!("tracks/{track}/clips/{fired}/start_beat"), start.map_or(Value::Nothing, Value::Float), records);
        }
        self.notes_for(track, old, records);
        self.notes_for(track, fired, records);
    }

    /// Triggers a launch, at a beat.
    fn fire(&mut self, track: usize, slot: usize, at: f64, records: &mut Vec<Record>) {
        self.forget_pending(track);
        self.set_fired(track, slot as i64, Some(at), records);
        self.pending.push((at, Pending::Launch(track, slot)));
    }

    /// Triggers a track's stop, at a beat.
    fn fire_stop(&mut self, track: usize, at: f64, records: &mut Vec<Record>) {
        self.forget_pending(track);
        self.set_fired(track, -2, None, records);
        self.pending.push((at, Pending::Stop(track)));
    }

    fn launch_now(&mut self, track: usize, slot: usize, records: &mut Vec<Record>) {
        let old = self.playing_slot[track];
        if old >= 0 && old != slot as i64 {
            self.put(&format!("tracks/{track}/clips/{old}/playing"), Value::Bool(false), records);
        }
        self.playing_slot[track] = slot as i64;
        self.set_fired(track, -1, None, records);
        self.put(&format!("tracks/{track}/clips/{slot}/playing"), Value::Bool(true), records);
        self.put(&format!("tracks/{track}/playing_slot"), Value::Int(slot as i64), records);
        self.notes_for(track, old, records);
        self.notes_for(track, slot as i64, records);
    }

    fn stop_track_now(&mut self, track: usize, records: &mut Vec<Record>) {
        let old = self.playing_slot[track];
        if old >= 0 {
            self.put(&format!("tracks/{track}/clips/{old}/playing"), Value::Bool(false), records);
        }
        self.playing_slot[track] = -1;
        self.set_fired(track, -1, None, records);
        self.put(&format!("tracks/{track}/playing_slot"), Value::Int(-1), records);
        self.notes_for(track, old, records);
    }

    /// A scene's own launch at its boundary: no longer triggered, and its tempo and signature,
    /// where it has them, from that beat.
    fn scene_now(&mut self, j: usize, beat: f64, records: &mut Vec<Record>) {
        self.put(&format!("scenes/{j}/triggered"), Value::Bool(false), records);
        let scene = self.session.scenes[j].clone();
        let sig = scene.numerator.zip(scene.denominator);
        if scene.tempo.is_some() || sig.is_some() {
            self.change_map_at(beat, scene.tempo, sig);
            self.section_state(self.section_at(beat), records);
            self.retime.get_or_insert(false);
        }
    }

    /// From a beat, a new tempo or signature replaces the map, as a tempo set in Live does when
    /// no automation holds it. A signature starts a bar at that beat, counted on from the bars
    /// before.
    fn change_map_at(&mut self, beat: f64, tempo: Option<f64>, sig: Option<(u8, u8)>) {
        let i = self.section_at(beat);
        let cur = self.sections[i].clone();
        let mut s = Section { beat, tempo: tempo.unwrap_or(self.tempo_of(i)), ..cur.clone() };
        if let Some((n, d)) = sig {
            let k = ((beat - cur.origin) / cur.bar_length() - EPS).ceil();
            s.numerator = n;
            s.denominator = d;
            s.origin = beat - k * s.bar_length();
        }
        self.sections.truncate(i + 1);
        if cur.beat >= beat - EPS {
            if self.tempo_override.is_some_and(|(o, _)| o == i) {
                self.tempo_override = None;
            }
            self.sections[i] = s;
        } else {
            self.sections.push(s);
        }
        self.next_section = self.sections.len();
    }

    // ------------------------------------------------------------------------ commands

    /// Carries out a command at a hub time (LiveSession §5); returns its result, with the hub's
    /// number, and what to publish.
    pub fn command(&mut self, now: i64, command: &Command) -> (CommandResult, Vec<Output>) {
        let mut out = self.advance(now);
        let refuse = |reason: u8, text: &str| CommandResult { number: command.number, status: command_status::REFUSED, reason, text: text.into(), value: None };
        let Some(node) = (command.node as usize).checked_sub(1).and_then(|i| self.nodes.get(i)) else {
            return (refuse(command_reason::NO_SUCH_NODE, ""), out);
        };
        let (setter, target, actions, path) = (node.setter, node.target, node.actions.clone(), node.path.clone());
        let id = command.node;
        let mut records = Vec::new();
        match &command.op {
            CommandOp::Set(value) => {
                let number = match value {
                    Value::Float(v) => Some(*v),
                    Value::Int(v) => Some(*v as f64),
                    _ => None,
                };
                let flag = match value {
                    Value::Bool(b) => Some(*b),
                    _ => None,
                };
                let in_range = |lo: f64, hi: f64| number.filter(|v| (lo..=hi).contains(v));
                match setter {
                    Setter::None => return (refuse(command_reason::READ_ONLY, "this node cannot be set"), out),
                    Setter::Tempo => {
                        let Some(t) = in_range(20.0, 999.0) else {
                            return (refuse(command_reason::BAD_VALUE, "a tempo is a number from 20 to 999"), out);
                        };
                        self.reanchor(now);
                        self.tempo_override = Some((self.section_at(self.beat_at(now)), t));
                        self.set(id, Value::Float(t), &mut records);
                        out.push(Output::Time(self.time_frame(now, false)));
                    }
                    Setter::Playing => {
                        let Some(on) = flag else { return (refuse(command_reason::BAD_VALUE, "true or false"), out) };
                        let more = match (on, self.playing) {
                            (true, false) => self.resume(now),
                            (false, true) => self.stop(now),
                            _ => Vec::new(),
                        };
                        out.extend(more);
                    }
                    Setter::Quantisation => {
                        let Some(q) = in_range(0.0, 13.0).filter(|q| q.fract() == 0.0) else {
                            return (refuse(command_reason::BAD_VALUE, "a quantisation is a whole number from 0 to 13"), out);
                        };
                        self.quantisation = q as i64;
                        self.set(id, Value::Int(q as i64), &mut records);
                    }
                    Setter::Loop | Setter::LoopStart | Setter::LoopLength => {
                        match setter {
                            Setter::Loop => {
                                let Some(on) = flag else { return (refuse(command_reason::BAD_VALUE, "true or false"), out) };
                                self.reanchor(now);
                                self.looping = on;
                                self.set(id, Value::Bool(on), &mut records);
                            }
                            Setter::LoopStart => {
                                let Some(v) = number.filter(|v| *v >= 0.0) else { return (refuse(command_reason::BAD_VALUE, "a beat of 0 or more"), out) };
                                self.reanchor(now);
                                self.loop_start = v;
                                self.set(id, Value::Float(v), &mut records);
                            }
                            _ => {
                                let Some(v) = number.filter(|v| *v > 0.0) else { return (refuse(command_reason::BAD_VALUE, "a length of more than 0"), out) };
                                self.reanchor(now);
                                self.loop_length = v;
                                self.set(id, Value::Float(v), &mut records);
                            }
                        }
                        out.push(Output::Time(self.time_frame(now, false)));
                    }
                    Setter::Flag => {
                        let Some(on) = flag else { return (refuse(command_reason::BAD_VALUE, "true or false"), out) };
                        self.set(id, Value::Bool(on), &mut records);
                    }
                    Setter::Unit => {
                        let Some(v) = in_range(0.0, 1.0) else { return (refuse(command_reason::BAD_VALUE, "a number from 0 to 1"), out) };
                        self.set(id, Value::Float(v), &mut records);
                    }
                    Setter::Pan => {
                        let Some(v) = in_range(-1.0, 1.0) else { return (refuse(command_reason::BAD_VALUE, "a number from -1 to 1"), out) };
                        self.set(id, Value::Float(v), &mut records);
                    }
                    Setter::Parameter(mixer, d, p) => {
                        let param = &self.devices(mixer)[d].parameters[p];
                        let (min, max) = (param.min, param.max);
                        let Some(v) = in_range(min, max) else {
                            return (refuse(command_reason::BAD_VALUE, &format!("a number from {min} to {max}")), out);
                        };
                        // A value set by hand takes over from a ramp of the script.
                        if let Mixer::Track(t) = mixer {
                            self.ramps.retain(|r| !(r.track == t && r.device == d && r.parameter == p));
                        }
                        let parent = path.rsplit_once('/').map_or(String::new(), |(p, _)| p.to_string());
                        self.set_parameter(&parent, v, &mut records);
                    }
                }
            }
            CommandOp::Call { action, .. } => {
                if !actions.iter().any(|a| a == action) {
                    return (refuse(command_reason::NO_SUCH_ACTION, &format!("this node takes {}", if actions.is_empty() { "no action".to_string() } else { actions.join(", ") })), out);
                }
                match (target, action.as_str()) {
                    (Target::Song, "start") => out.extend(self.start(now)),
                    (Target::Song, "continue") => {
                        if !self.playing {
                            out.extend(self.resume(now));
                        }
                    }
                    (Target::Song, "stop") => out.extend(self.stop(now)),
                    (Target::Song, "stop_clips") => {
                        for t in 0..self.playing_slot.len() {
                            self.stop_track(now, t, &mut records);
                        }
                    }
                    (Target::Track(t), "stop") => self.stop_track(now, t, &mut records),
                    (Target::Return, "stop") => {}
                    (Target::Slot(t, s), "launch") => {
                        if self.playing {
                            let at = self.boundary(self.beat_at(now), self.quantisation_of(t, s));
                            self.fire(t, s, at, &mut records);
                        } else {
                            // Stopped: the clip plays at once and Live starts the transport.
                            self.forget_pending(t);
                            self.launch_now(t, s, &mut records);
                            self.push_changes(&mut out, std::mem::take(&mut records));
                            out.extend(self.resume(now));
                        }
                    }
                    (Target::Scene(j), "launch") => {
                        if self.playing {
                            let at = self.boundary(self.beat_at(now), self.quantisation);
                            self.fire_scene(j, at, &mut records);
                        } else {
                            let beat = self.anchor_beat;
                            self.scene_now(j, beat, &mut records);
                            self.retime = None;
                            for t in 0..self.playing_slot.len() {
                                self.forget_pending(t);
                                match self.has_clip(t, j) {
                                    true => self.launch_now(t, j, &mut records),
                                    false => self.stop_track_now(t, &mut records),
                                }
                            }
                            self.push_changes(&mut out, std::mem::take(&mut records));
                            out.extend(self.resume(now));
                        }
                    }
                    (Target::Locator(n), "jump") => {
                        let to = self.session.song.locators[n].beat;
                        if self.playing {
                            let at = self.boundary(self.beat_at(now), self.quantisation);
                            self.pending.retain(|(_, p)| !matches!(p, Pending::Jump(_)));
                            self.pending.push((at, Pending::Jump(to)));
                        } else {
                            self.anchor_beat = to;
                            self.anchor_time = now;
                            let i = self.section_at(to);
                            self.section_state(i, &mut records);
                            out.push(Output::Time(self.time_frame(now, true)));
                        }
                    }
                    _ => return (refuse(command_reason::NO_SUCH_ACTION, ""), out),
                }
            }
        }
        self.push_changes(&mut out, records);
        // What a launch with no quantisation did is due now.
        out.extend(self.advance(now));
        let done = CommandResult { number: command.number, status: command_status::DONE, reason: command_reason::NONE, text: String::new(), value: None };
        (done, out)
    }

    /// While playing, an anchor at now, so that a change of the map or the loop holds from now.
    fn reanchor(&mut self, now: i64) {
        if self.playing {
            self.anchor_beat = self.beat_at(now);
            self.anchor_time = now;
        }
    }

    fn has_clip(&self, track: usize, slot: usize) -> bool {
        self.session.tracks[track].clips.get(slot).is_some_and(|c| c.is_some())
    }

    fn stop_track(&mut self, now: i64, t: usize, records: &mut Vec<Record>) {
        if self.playing {
            let at = self.boundary(self.beat_at(now), self.quantisation);
            self.fire_stop(t, at, records);
        } else {
            self.forget_pending(t);
            self.stop_track_now(t, records);
        }
    }

    /// A scene's launch: the scene and each slot of its row are triggered, and a track with an
    /// empty slot there stops, all at the boundary.
    fn fire_scene(&mut self, j: usize, at: f64, records: &mut Vec<Record>) {
        let earlier: Vec<usize> = self.pending.iter().filter_map(|(_, p)| if let Pending::Scene(k) = p { Some(*k) } else { None }).collect();
        for k in earlier {
            self.put(&format!("scenes/{k}/triggered"), Value::Bool(false), records);
        }
        self.pending.retain(|(_, p)| !matches!(p, Pending::Scene(_)));
        self.put(&format!("scenes/{j}/triggered"), Value::Bool(true), records);
        // The scene's own first: its tempo holds when its clips start.
        self.pending.push((at, Pending::Scene(j)));
        for t in 0..self.playing_slot.len() {
            if self.has_clip(t, j) {
                self.fire(t, j, at, records);
            } else if self.playing_slot[t] >= 0 {
                self.fire_stop(t, at, records);
            }
        }
    }
}

fn colour(c: [u8; 3]) -> Value {
    Value::Colour([c[0], c[1], c[2], 255])
}

/// A parameter's text where the file gives none, and after a change.
fn display(v: f64) -> String {
    format!("{v:.2}")
}

/// The map of a session: the song's tempo and signature from beat 0, then its changes at bars.
fn build_map(session: &Session) -> Vec<Section> {
    let song = &session.song;
    let mut sections = vec![Section { beat: 0.0, origin: 0.0, tempo: song.tempo, numerator: song.numerator, denominator: song.denominator }];
    let mut changes = session.changes.clone();
    changes.sort_by_key(|c| c.bar);
    for c in changes {
        let bar = c.bar as i64 - 1;
        let beat = beat_of_bar(&sections, bar);
        let last = sections.last().unwrap().clone();
        let mut s = Section { beat, ..last.clone() };
        if let Some(t) = c.tempo {
            s.tempo = t;
        }
        if let Some([n, d]) = c.signature {
            s.numerator = n;
            s.denominator = d;
            s.origin = beat - bar as f64 * s.bar_length();
        }
        if (beat - last.beat).abs() < EPS {
            *sections.last_mut().unwrap() = s;
        } else {
            sections.push(s);
        }
    }
    sections
}

/// The beat at which a bar (from 0) starts.
fn beat_of_bar(sections: &[Section], bar: i64) -> f64 {
    let s = sections.iter().rev().find(|s| s.beat == f64::NEG_INFINITY || s.bar_at(s.beat) <= bar).unwrap_or(&sections[0]);
    s.origin + bar as f64 * s.bar_length()
}
