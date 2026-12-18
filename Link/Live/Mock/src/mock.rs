//! The mock's engine (Docs/Link/Design.md §10): a session, its musical time and its script, as
//! state and time frames. It has no clock and no network of its own: it is told the hub time
//! and returns what to publish, so the same files, commands and times give the same frames.
//!
//! - **Time.** A section of the tempo and signature map holds from a bar; the transport plays
//!   from an anchor (a hub time and a beat). A frame carries the current segment, every later
//!   section, and the loop's jump back to bar 1, all known in advance.
//! - **State.** A tree in the shape of the Live Object Model's names: `song`, `tracks/<i>` with
//!   `clips/<j>` and `devices/<k>/parameters/<p>`. Each step is one changes frame.
//! - **Commands** (Protocol §12): sets of the tempo, the transport, a track's mute and volume, a
//!   parameter's value; calls of `start`, `stop`, `continue` on `song`, `stop` on a track,
//!   `launch` on a clip slot that holds a clip. A launch or a track's stop happens at the next
//!   bar, as Live's launch quantisation of one bar does.

use crate::session::{Ramp, Script, ScriptAction, Session};
use link_protocol::*;

const EPS: f64 = 1e-9;
/// A ramp moves its parameter a step a sixteenth note.
const RAMP_STEP: f64 = 0.25;

/// What the mock has to publish.
#[derive(Clone, Debug, PartialEq)]
pub enum Output {
    /// A time frame for `live/time`.
    Time(Vec<Segment>),
    /// A changes frame for `live/state`: the revision after it, and its records.
    Changes(u64, Vec<Record>),
}

/// A section of the tempo and signature map, from a bar line.
#[derive(Clone, Debug)]
struct Section {
    beat: f64,
    /// The bar it starts, from 0.
    bar: i64,
    tempo: f64,
    numerator: u8,
    denominator: u8,
}

impl Section {
    fn bar_length(&self) -> f64 {
        self.numerator as f64 * 4.0 / self.denominator as f64
    }

    /// The bar origin that keeps bars counted from the start of the session (Protocol §10).
    fn bar_origin(&self) -> f64 {
        self.beat - self.bar as f64 * self.bar_length()
    }
}

/// What a set of a node does.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Setter {
    None,
    Tempo,
    Playing,
    Mute(usize),
    Volume(usize),
    Parameter(usize, usize, usize),
}

/// What a call on a node does.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Target {
    None,
    Song,
    Track(usize),
    Slot(usize, usize),
}

struct Node {
    parent: u32,
    name: String,
    value: Value,
    actions: Vec<String>,
    setter: Setter,
    target: Target,
}

struct SlotIds {
    node: u32,
    playing: u32,
    triggered: u32,
}

struct TrackIds {
    mute: u32,
    volume: u32,
    playing_slot: u32,
    slots: Vec<SlotIds>,
    /// The value node of each parameter, by device.
    parameters: Vec<Vec<u32>>,
}

struct SongIds {
    tempo: u32,
    numerator: u32,
    denominator: u32,
    playing: u32,
}

#[derive(Clone, Copy, Debug)]
enum Pending {
    Launch(usize, usize),
    Stop(usize),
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
    sections: Vec<Section>,
    loop_end: Option<f64>,
    /// The script by beat, in the order written for events at the same beat.
    script: Vec<(f64, ScriptAction)>,

    nodes: Vec<Node>,
    song: SongIds,
    tracks: Vec<TrackIds>,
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
    playing_slot: Vec<Option<usize>>,
}

impl Mock {
    pub fn new(session: Session, script: Script) -> Mock {
        let sections = build_sections(&session);
        let loop_end = session.loop_bars.map(|b| beat_of_bar(&sections, b as i64));
        let mut script: Vec<(f64, ScriptAction)> = script.events.iter().map(|e| (beat_of_bar(&sections, e.bar as i64 - 1), e.action.clone())).collect();
        script.sort_by(|a, b| a.0.partial_cmp(&b.0).unwrap());
        let mut m = Mock {
            sections,
            loop_end,
            script,
            nodes: Vec::new(),
            song: SongIds { tempo: 0, numerator: 0, denominator: 0, playing: 0 },
            tracks: Vec::new(),
            revision: 1,
            playing: false,
            anchor_time: 0,
            anchor_beat: 0.0,
            tempo_override: None,
            next_section: 1,
            script_cursor: 0,
            pending: Vec::new(),
            ramps: Vec::new(),
            playing_slot: vec![None; session.tracks.len()],
            session,
        };
        m.build_tree();
        m
    }

    // ------------------------------------------------------------------------ the tree

    fn add(&mut self, parent: u32, name: &str, value: Value) -> u32 {
        self.nodes.push(Node { parent, name: name.into(), value, actions: Vec::new(), setter: Setter::None, target: Target::None });
        self.nodes.len() as u32
    }

    fn node(&mut self, id: u32) -> &mut Node {
        &mut self.nodes[id as usize - 1]
    }

    fn build_tree(&mut self) {
        let s = self.session.clone();
        let first = &self.sections[0];
        let (tempo, num, den) = (first.tempo, first.numerator, first.denominator);
        let song = self.add(0, "song", Value::Nothing);
        self.node(song).actions = vec!["start".into(), "stop".into(), "continue".into()];
        self.node(song).target = Target::Song;
        self.add(song, "name", Value::Text(s.name.clone()));
        let t = self.add(song, "tempo", Value::Float(tempo));
        self.node(t).setter = Setter::Tempo;
        let n = self.add(song, "numerator", Value::Int(num as i64));
        let d = self.add(song, "denominator", Value::Int(den as i64));
        let p = self.add(song, "playing", Value::Bool(false));
        self.node(p).setter = Setter::Playing;
        self.song = SongIds { tempo: t, numerator: n, denominator: d, playing: p };

        let tracks = self.add(0, "tracks", Value::Nothing);
        for (ti, track) in s.tracks.iter().enumerate() {
            let tn = self.add(tracks, &ti.to_string(), Value::Nothing);
            self.node(tn).actions = vec!["stop".into()];
            self.node(tn).target = Target::Track(ti);
            self.add(tn, "name", Value::Text(track.name.clone()));
            self.add(tn, "colour", colour(track.colour));
            let mute = self.add(tn, "mute", Value::Bool(track.mute));
            self.node(mute).setter = Setter::Mute(ti);
            let volume = self.add(tn, "volume", Value::Float(track.volume));
            self.node(volume).setter = Setter::Volume(ti);
            let playing_slot = self.add(tn, "playing_slot", Value::Int(-1));
            let clips = self.add(tn, "clips", Value::Nothing);
            let mut slots = Vec::new();
            for j in 0..s.slots {
                let clip = track.clips.get(j).cloned().flatten();
                let sn = self.add(clips, &j.to_string(), Value::Nothing);
                self.add(sn, "has_clip", Value::Bool(clip.is_some()));
                if let Some(c) = &clip {
                    self.node(sn).actions = vec!["launch".into()];
                    self.node(sn).target = Target::Slot(ti, j);
                    self.add(sn, "name", Value::Text(c.name.clone()));
                    self.add(sn, "colour", colour(c.colour.unwrap_or(track.colour)));
                    let bar_length = self.sections[0].bar_length();
                    self.add(sn, "length", Value::Float(c.bars as f64 * bar_length));
                }
                let playing = self.add(sn, "playing", Value::Bool(false));
                let triggered = self.add(sn, "triggered", Value::Bool(false));
                slots.push(SlotIds { node: sn, playing, triggered });
            }
            let devices = self.add(tn, "devices", Value::Nothing);
            let mut parameters = Vec::new();
            for (di, device) in track.devices.iter().enumerate() {
                let dn = self.add(devices, &di.to_string(), Value::Nothing);
                self.add(dn, "name", Value::Text(device.name.clone()));
                let ps = self.add(dn, "parameters", Value::Nothing);
                let mut values = Vec::new();
                for (pi, param) in device.parameters.iter().enumerate() {
                    let pn = self.add(ps, &pi.to_string(), Value::Nothing);
                    self.add(pn, "name", Value::Text(param.name.clone()));
                    let v = self.add(pn, "value", Value::Float(param.value));
                    self.node(v).setter = Setter::Parameter(ti, di, pi);
                    self.add(pn, "min", Value::Float(param.min));
                    self.add(pn, "max", Value::Float(param.max));
                    values.push(v);
                }
                parameters.push(values);
            }
            self.tracks.push(TrackIds { mute, volume, playing_slot, slots, parameters });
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
        let mut parent = 0u32;
        for name in path.split('/') {
            let i = self.nodes.iter().position(|n| n.parent == parent && n.name == name)?;
            parent = i as u32 + 1;
        }
        Some(parent)
    }

    /// The value of a node.
    pub fn value(&self, id: u32) -> Option<&Value> {
        self.nodes.get(id as usize - 1).map(|n| &n.value)
    }

    pub fn value_at(&self, path: &str) -> Option<&Value> {
        self.id_of(path).and_then(|id| self.value(id))
    }

    fn set(&mut self, id: u32, value: Value, records: &mut Vec<Record>) {
        let n = &mut self.nodes[id as usize - 1];
        if n.value != value {
            n.value = value.clone();
            records.push(Record::Set { id, value });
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
        let limit = self.loop_end.unwrap_or(f64::INFINITY);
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

    fn segment(&self, section: usize, time: i64, beat: f64, flags: u8) -> Segment {
        let s = &self.sections[section];
        Segment { time, beat, tempo: self.tempo_of(section), bar_origin: s.bar_origin(), numerator: s.numerator, denominator: s.denominator, flags }
    }

    /// The time frame of now: the current segment, every later section, and the loop's jump.
    pub fn time_frame(&self, now: i64, jump: bool) -> Vec<Segment> {
        let jump_flag = if jump { segment_flags::JUMP } else { 0 };
        if !self.playing {
            let i = self.section_at(self.anchor_beat);
            return vec![self.segment(i, now, self.anchor_beat, jump_flag)];
        }
        let i = self.section_at(self.beat_at(now));
        let s = &self.sections[i];
        let (t, b) = if s.beat > self.anchor_beat + EPS { (self.time_of(s.beat), s.beat) } else { (self.anchor_time, self.anchor_beat) };
        let mut segments = vec![self.segment(i, t, b, segment_flags::PLAYING | jump_flag)];
        let limit = self.loop_end.unwrap_or(f64::INFINITY);
        for j in i + 1..self.sections.len() {
            let beat = self.sections[j].beat;
            if beat >= limit - EPS || segments.len() >= 200 {
                break;
            }
            segments.push(self.segment(j, self.time_of(beat), beat, segment_flags::PLAYING));
        }
        if let Some(l) = self.loop_end {
            let s0 = &self.sections[0];
            segments.push(Segment {
                time: self.time_of(l),
                beat: 0.0,
                tempo: s0.tempo,
                bar_origin: s0.bar_origin(),
                numerator: s0.numerator,
                denominator: s0.denominator,
                flags: segment_flags::PLAYING | segment_flags::JUMP,
            });
        }
        segments
    }

    /// The beat of the next bar line after a beat (or at it, when `at` is set).
    fn bar_line(&self, beat: f64, at: bool) -> f64 {
        let i = self.section_at(beat);
        let s = &self.sections[i];
        let length = s.bar_length();
        let k = (beat - s.beat) / length;
        let k = if at { (k - EPS).ceil() } else { (k + EPS).floor() + 1.0 };
        let mut line = s.beat + k * length;
        if let Some(next) = self.sections.get(i + 1) {
            line = line.min(next.beat);
        }
        if let Some(l) = self.loop_end {
            line = line.min(l);
        }
        line
    }

    // ------------------------------------------------------------------------ the transport

    /// Starts from bar 1.
    pub fn start(&mut self, now: i64) -> Vec<Output> {
        self.advance(now);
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
        self.set(self.song.playing, Value::Bool(false), &mut records);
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
        self.tempo_override = None;
        self.reset_cursors(beat, &mut records);
        self.set(self.song.playing, Value::Bool(true), &mut records);
        out.push(Output::Time(self.time_frame(now, true)));
        self.push_changes(&mut out, records);
        // What falls on the starting beat happens now.
        out.extend(self.advance(now));
        out
    }

    /// Sets the cursors for playing from a beat; what is pending happens at the first beat.
    fn reset_cursors(&mut self, beat: f64, records: &mut Vec<Record>) {
        self.next_section = self.sections.iter().position(|s| s.beat > beat + EPS).unwrap_or(self.sections.len());
        self.script_cursor = self.script.iter().position(|(b, _)| *b >= beat - EPS).unwrap_or(self.script.len());
        for p in &mut self.pending {
            p.0 = beat;
        }
        self.ramps.retain(|r| r.end > beat + EPS && r.start <= beat + EPS);
        self.section_state(self.section_at(beat), records);
    }

    fn section_state(&mut self, i: usize, records: &mut Vec<Record>) {
        let (tempo, s) = (self.tempo_of(i), self.sections[i].clone());
        self.set(self.song.tempo, Value::Float(tempo), records);
        self.set(self.song.numerator, Value::Int(s.numerator as i64), records);
        self.set(self.song.denominator, Value::Int(s.denominator as i64), records);
    }

    /// The beat of the next thing to do while playing.
    fn next_beat(&self) -> Option<f64> {
        let limit = self.loop_end.unwrap_or(f64::INFINITY);
        let mut next = self.loop_end;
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
            if self.loop_end.is_some_and(|l| beat >= l - EPS) {
                // The loop: back to bar 1, as announced.
                self.anchor_time = time;
                self.anchor_beat = 0.0;
                self.tempo_override = None;
                self.ramps.clear();
                self.reset_cursors(0.0, &mut records);
                out.push(Output::Time(self.time_frame(time, true)));
                self.push_changes(&mut out, records);
                continue;
            }
            self.apply_beat(beat, &mut records);
            self.push_changes(&mut out, records);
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
            let id = self.tracks[t].parameters[d][p];
            self.set(id, Value::Float(v), records);
        }
    }

    fn run_script(&mut self, beat: f64, action: &ScriptAction, records: &mut Vec<Record>) {
        match action {
            ScriptAction::Launch([t, s]) => {
                self.pending.retain(|(_, p)| !matches!(p, Pending::Launch(pt, _) | Pending::Stop(pt) if pt == t));
                self.launch_now(*t, *s, records);
            }
            ScriptAction::Stop(t) => self.stop_track_now(*t, records),
            ScriptAction::Mute((t, m)) => {
                let id = self.tracks[*t].mute;
                self.set(id, Value::Bool(*m), records);
            }
            ScriptAction::Ramp(Ramp { track, device, parameter, to, bars }) => {
                let id = self.tracks[*track].parameters[*device][*parameter];
                let from = match self.value(id) {
                    Some(Value::Float(v)) => *v,
                    _ => *to,
                };
                let bar = self.bar_at(beat);
                let end = beat_of_bar(&self.sections, bar + *bars as i64);
                self.ramps.retain(|r| !(r.track == *track && r.device == *device && r.parameter == *parameter));
                self.ramps.push(RampState { track: *track, device: *device, parameter: *parameter, from, to: *to, start: beat, end, next: beat + RAMP_STEP });
            }
        }
    }

    fn bar_at(&self, beat: f64) -> i64 {
        let s = &self.sections[self.section_at(beat)];
        s.bar + ((beat - s.beat) / s.bar_length() + EPS).floor() as i64
    }

    fn launch_now(&mut self, track: usize, slot: usize, records: &mut Vec<Record>) {
        if let Some(old) = self.playing_slot[track] {
            if old != slot {
                let id = self.tracks[track].slots[old].playing;
                self.set(id, Value::Bool(false), records);
            }
        }
        self.playing_slot[track] = Some(slot);
        let (playing, triggered, ps) = (self.tracks[track].slots[slot].playing, self.tracks[track].slots[slot].triggered, self.tracks[track].playing_slot);
        self.set(playing, Value::Bool(true), records);
        self.set(triggered, Value::Bool(false), records);
        self.set(ps, Value::Int(slot as i64), records);
    }

    fn stop_track_now(&mut self, track: usize, records: &mut Vec<Record>) {
        if let Some(old) = self.playing_slot[track].take() {
            let id = self.tracks[track].slots[old].playing;
            self.set(id, Value::Bool(false), records);
        }
        let ps = self.tracks[track].playing_slot;
        self.set(ps, Value::Int(-1), records);
    }

    // ------------------------------------------------------------------------ commands

    /// Carries out a command at a hub time (Protocol §12); returns its result, with the hub's
    /// number, and what to publish.
    pub fn command(&mut self, now: i64, command: &Command) -> (CommandResult, Vec<Output>) {
        let mut out = self.advance(now);
        let refuse = |reason: u8, text: &str| CommandResult { number: command.number, status: command_status::REFUSED, reason, text: text.into() };
        let Some(node) = (command.node as usize).checked_sub(1).and_then(|i| self.nodes.get(i)) else {
            return (refuse(command_reason::NO_SUCH_NODE, ""), out);
        };
        let (setter, target, actions) = (node.setter, node.target, node.actions.clone());
        let mut records = Vec::new();
        match &command.op {
            CommandOp::Set(value) => {
                let number = match value {
                    Value::Float(v) => Some(*v),
                    Value::Int(v) => Some(*v as f64),
                    _ => None,
                };
                match setter {
                    Setter::None => return (refuse(command_reason::READ_ONLY, "this node cannot be set"), out),
                    Setter::Tempo => {
                        let Some(t) = number.filter(|t| (20.0..=999.0).contains(t)) else {
                            return (refuse(command_reason::BAD_VALUE, "a tempo is a number from 20 to 999"), out);
                        };
                        let beat = self.beat_at(now);
                        if self.playing {
                            self.anchor_time = now;
                            self.anchor_beat = beat;
                        }
                        self.tempo_override = Some((self.section_at(beat), t));
                        self.set(self.song.tempo, Value::Float(t), &mut records);
                        out.push(Output::Time(self.time_frame(now, false)));
                    }
                    Setter::Playing => {
                        let Value::Bool(on) = value else { return (refuse(command_reason::BAD_VALUE, "true or false"), out) };
                        let more = match (*on, self.playing) {
                            (true, false) => self.resume(now),
                            (false, true) => self.stop(now),
                            _ => Vec::new(),
                        };
                        out.extend(more);
                    }
                    Setter::Mute(t) => {
                        let Value::Bool(m) = value else { return (refuse(command_reason::BAD_VALUE, "true or false"), out) };
                        let id = self.tracks[t].mute;
                        self.set(id, Value::Bool(*m), &mut records);
                    }
                    Setter::Volume(t) => {
                        let Some(v) = number.filter(|v| (0.0..=1.0).contains(v)) else {
                            return (refuse(command_reason::BAD_VALUE, "a volume is a number from 0 to 1"), out);
                        };
                        let id = self.tracks[t].volume;
                        self.set(id, Value::Float(v), &mut records);
                    }
                    Setter::Parameter(t, d, p) => {
                        let param = &self.session.tracks[t].devices[d].parameters[p];
                        let (min, max) = (param.min, param.max);
                        let Some(v) = number.filter(|v| (min..=max).contains(v)) else {
                            return (refuse(command_reason::BAD_VALUE, &format!("a number from {min} to {max}")), out);
                        };
                        // A value set by hand takes over from a ramp of the script.
                        self.ramps.retain(|r| !(r.track == t && r.device == d && r.parameter == p));
                        let id = self.tracks[t].parameters[d][p];
                        self.set(id, Value::Float(v), &mut records);
                    }
                }
            }
            CommandOp::Call { action, .. } => {
                if !actions.iter().any(|a| a == action) {
                    return (refuse(command_reason::NO_SUCH_ACTION, &format!("this node takes {}", actions.join(", "))), out);
                }
                match (target, action.as_str()) {
                    (Target::Song, "start") => out.extend(self.start(now)),
                    (Target::Song, "continue") => {
                        if !self.playing {
                            out.extend(self.resume(now));
                        }
                    }
                    (Target::Song, "stop") => out.extend(self.stop(now)),
                    (Target::Track(t), "stop") => {
                        self.pending.retain(|(_, p)| !matches!(p, Pending::Launch(pt, _) | Pending::Stop(pt) if *pt == t));
                        self.clear_triggered(t, &mut records);
                        if self.playing {
                            let at = self.bar_line(self.beat_at(now), false);
                            self.pending.push((at, Pending::Stop(t)));
                        } else {
                            self.stop_track_now(t, &mut records);
                        }
                    }
                    (Target::Slot(t, s), "launch") => {
                        self.pending.retain(|(_, p)| !matches!(p, Pending::Launch(pt, _) | Pending::Stop(pt) if *pt == t));
                        self.clear_triggered(t, &mut records);
                        let at = if self.playing { self.bar_line(self.beat_at(now), false) } else { self.anchor_beat };
                        self.pending.push((at, Pending::Launch(t, s)));
                        let id = self.tracks[t].slots[s].triggered;
                        self.set(id, Value::Bool(true), &mut records);
                    }
                    _ => return (refuse(command_reason::NO_SUCH_ACTION, ""), out),
                }
            }
        }
        self.push_changes(&mut out, records);
        let done = CommandResult { number: command.number, status: command_status::DONE, reason: command_reason::NONE, text: String::new() };
        (done, out)
    }

    fn clear_triggered(&mut self, track: usize, records: &mut Vec<Record>) {
        for j in 0..self.tracks[track].slots.len() {
            let id = self.tracks[track].slots[j].triggered;
            self.set(id, Value::Bool(false), records);
        }
    }

    /// The node of a clip slot, for tests and the scenes' commands.
    pub fn slot_node(&self, track: usize, slot: usize) -> u32 {
        self.tracks[track].slots[slot].node
    }
}

fn colour(c: [u8; 3]) -> Value {
    Value::Colour([c[0], c[1], c[2], 255])
}

fn build_sections(session: &Session) -> Vec<Section> {
    let mut sections = vec![Section { beat: 0.0, bar: 0, tempo: session.tempo, numerator: session.signature[0], denominator: session.signature[1] }];
    let mut changes = session.changes.clone();
    changes.sort_by_key(|c| c.bar);
    for c in changes {
        let bar = c.bar as i64 - 1;
        let last = sections.last().unwrap().clone();
        let mut s = Section { beat: last.beat + (bar - last.bar) as f64 * last.bar_length(), bar, ..last.clone() };
        if let Some(t) = c.tempo {
            s.tempo = t;
        }
        if let Some([n, d]) = c.signature {
            s.numerator = n;
            s.denominator = d;
        }
        if bar == last.bar {
            *sections.last_mut().unwrap() = s;
        } else {
            sections.push(s);
        }
    }
    sections
}

/// The beat at which a bar (from 0) starts.
fn beat_of_bar(sections: &[Section], bar: i64) -> f64 {
    let s = sections.iter().rev().find(|s| s.bar <= bar).unwrap_or(&sections[0]);
    s.beat + (bar - s.bar) as f64 * s.bar_length()
}
