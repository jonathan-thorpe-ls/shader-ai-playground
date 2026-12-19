//! Hub channels and note outputs (Channels.md §8): what a session holds of them, and the
//! encoder that turns the streams of a hub channel into MIDI 1.0 messages (§8.3). The encoder
//! is the MIDI section's (`MidiNoteEncoder` in Unity), held to the same bytes by the fixtures of
//! `Link/Specs/Fixtures/notes`. No port and no thread here: the hub core gives the messages to
//! its port's writer.

use crate::schema::{Schema, SchemaJson};
use link_protocol::channel::field_type as ty;
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value as J};

fn yes() -> bool {
    true
}
fn sixty_four() -> u16 {
    64
}
fn mpe() -> String {
    "mpe".into()
}
fn lower() -> String {
    "lower".into()
}
fn fifteen() -> u8 {
    15
}
fn one() -> u8 {
    1
}
fn seventy_four() -> u8 {
    74
}
fn point_eight() -> f32 {
    0.8
}
fn half() -> f32 {
    0.5
}

/// A hub channel of a session (§8.1).
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct HubChannelJson {
    pub channel: String,
    /// A schema's name, or a schema written out.
    #[serde(default)]
    pub schema: J,
    #[serde(default = "sixty_four")]
    pub streams: u16,
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl HubChannelJson {
    pub fn new(channel: &str, schema: &str) -> HubChannelJson {
        HubChannelJson { channel: channel.into(), schema: J::String(schema.into()), streams: 64, extra: Map::new() }
    }

    /// The schema it names or writes out.
    pub fn schema(&self) -> Result<Schema, String> {
        match &self.schema {
            J::String(name) => Schema::known(name).ok_or_else(|| format!("the hub knows no schema '{name}'")),
            J::Object(_) => {
                let j: SchemaJson = serde_json::from_value(self.schema.clone()).map_err(|e| e.to_string())?;
                Schema::from_json(&j).filter(|s| !s.fields.is_empty()).ok_or_else(|| format!("the schema of '{}' cannot be read", self.channel))
            }
            _ => Err(format!("hub channel '{}' has no schema", self.channel)),
        }
    }
}

/// A note output of a session (§8.2).
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct NoteOutputJson {
    pub name: String,
    pub channel: String,
    #[serde(default)]
    pub port: String,
    #[serde(default = "yes")]
    pub on: bool,
    #[serde(default = "mpe")]
    pub mode: String,
    #[serde(default = "lower")]
    pub zone: String,
    #[serde(default = "fifteen")]
    pub members: u8,
    #[serde(default, rename = "bendRange", skip_serializing_if = "Option::is_none")]
    pub bend_range: Option<f32>,
    #[serde(default = "one", rename = "midiChannel")]
    pub midi_channel: u8,
    #[serde(default = "yes", rename = "polyPressure")]
    pub poly_pressure: bool,
    #[serde(default = "seventy_four", rename = "slideController")]
    pub slide_controller: u8,
    #[serde(default = "point_eight")]
    pub velocity: f32,
    #[serde(default = "half", rename = "releaseVelocity")]
    pub release_velocity: f32,
    /// Seconds.
    #[serde(default, rename = "leastLength")]
    pub least_length: f64,
    #[serde(flatten)]
    pub extra: Map<String, J>,
}

impl NoteOutputJson {
    pub fn new(name: &str, channel: &str, port: &str) -> NoteOutputJson {
        serde_json::from_value(serde_json::json!({ "name": name, "channel": channel, "port": port })).unwrap()
    }

    pub fn is_mpe(&self) -> bool {
        self.mode != "plain"
    }

    pub fn bend_range(&self) -> f32 {
        let d = if self.is_mpe() { 48.0 } else { 2.0 };
        match self.bend_range {
            Some(r) if r.is_finite() && r > 0.0 => r.min(96.0),
            _ => d,
        }
    }

    pub fn members(&self) -> usize {
        self.members.clamp(1, 15) as usize
    }

    pub fn upper(&self) -> bool {
        self.zone == "upper"
    }

    /// The wire channel, 0 to 15, of plain MIDI.
    pub fn plain_channel(&self) -> u8 {
        self.midi_channel.clamp(1, 16) - 1
    }

    pub fn least_length_us(&self) -> i64 {
        if self.least_length.is_finite() && self.least_length > 0.0 {
            (self.least_length * 1e6).round() as i64
        } else {
            0
        }
    }
}

/// Where a schema holds the fields a note output reads, as offsets into a row.
#[derive(Copy, Clone, Debug, Default, PartialEq, Eq)]
pub struct NoteFields {
    pub pitch: usize,
    pub velocity: Option<(usize, usize)>,
    pub bend: Option<usize>,
    pub pressure: Option<usize>,
    pub slide: Option<usize>,
    pub channel: Option<usize>,
    pub release: Option<(usize, usize)>,
}

impl NoteFields {
    /// The fields of a schema, by name; an error when it has no float `pitch`.
    pub fn of(s: &Schema) -> Result<NoteFields, String> {
        let float = |name: &str| s.field(name).filter(|f| f.ty == ty::FLOAT || f.ty == ty::ID);
        let pitch = float("pitch").ok_or_else(|| format!("the schema '{}' has no float field 'pitch'", s.name))?;
        Ok(NoteFields {
            pitch: pitch.offset,
            velocity: float("velocity").map(|f| (s.index("velocity").unwrap(), f.offset)),
            bend: float("bend").map(|f| f.offset),
            pressure: float("pressure").map(|f| f.offset),
            slide: float("slide").map(|f| f.offset),
            channel: float("channel").map(|f| f.offset),
            release: float("releaseVelocity").map(|f| (s.index("releaseVelocity").unwrap(), f.offset)),
        })
    }
}

/// One MIDI 1.0 message of one to three bytes, with the time it is for.
#[derive(Copy, Clone, Debug, PartialEq, Eq)]
pub struct MidiOut {
    pub time: i64,
    pub bytes: [u8; 3],
    pub len: u8,
}

impl MidiOut {
    pub fn as_slice(&self) -> &[u8] {
        &self.bytes[..self.len as usize]
    }
}

/// A note sounding, for the window.
#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct SoundingNote {
    pub stream: u32,
    /// 1 to 16.
    pub channel: u8,
    pub key: u8,
    /// Semitones, the fraction of pitch included.
    pub bend: f32,
    pub pressure: f32,
    pub slide: f32,
    /// Waiting for its least length to end.
    pub ending: bool,
}

/// What an output counts (plan rule 7).
#[derive(Copy, Clone, Debug, Default, PartialEq, Eq, Serialize)]
pub struct NoteCounters {
    pub notes: u64,
    /// Notes put on a member channel another note was sounding on.
    pub shared: u64,
    /// Notes refused because the most were sounding.
    pub refused: u64,
    pub messages: u64,
    /// Messages the port's writer could not take.
    pub dropped: u64,
}

#[derive(Copy, Clone, Debug)]
struct Note {
    stream: u32,
    channel: u8,
    key: u8,
    /// The last polyphonic pressure sent.
    pressure: i32,
    begin: i64,
    /// Values last given, for the window.
    bend: f32,
    pressure_value: f32,
    slide_value: f32,
    /// An end held back by the least length: its time and release velocity.
    off: Option<(i64, f32)>,
}

#[derive(Copy, Clone, Debug)]
struct ChannelState {
    bend: i32,
    pressure: i32,
    slide: i32,
    notes: u32,
    last_end: u64,
}

const FRESH: ChannelState = ChannelState { bend: -1, pressure: -1, slide: -1, notes: 0, last_end: 0 };

/// The values of a note at a record, read from a row of the hub channel.
#[derive(Copy, Clone, Debug, Default)]
pub struct NoteValues {
    pub pitch: f32,
    /// None when the record does not carry it: the output's default is used.
    pub velocity: Option<f32>,
    pub bend: f32,
    pub pressure: f32,
    pub slide: f32,
    pub channel: f32,
}

impl NoteValues {
    /// The values of a row; `carried` says whether the record carries the velocity.
    pub fn read(f: &NoteFields, row: &[f32], velocity_carried: bool) -> NoteValues {
        let at = |o: Option<usize>| o.and_then(|o| row.get(o).copied()).unwrap_or(0.0);
        NoteValues {
            pitch: row.get(f.pitch).copied().unwrap_or(60.0),
            velocity: if velocity_carried { f.velocity.and_then(|(_, o)| row.get(o).copied()) } else { None },
            bend: at(f.bend),
            pressure: at(f.pressure),
            slide: at(f.slide),
            channel: at(f.channel),
        }
    }
}

fn finite(v: f32) -> f32 {
    if v.is_finite() {
        v
    } else {
        0.0
    }
}

fn seven_bit(v: f32) -> i32 {
    if v.is_nan() {
        0
    } else {
        ((v * 127.0).round() as i32).clamp(0, 127)
    }
}

fn fourteen_bit(unit: f32) -> i32 {
    if unit.is_nan() {
        return 8192;
    }
    let u = unit.clamp(-1.0, 1.0);
    let v = 8192 + if u >= 0.0 { (u * 8191.0).round() as i32 } else { (u * 8192.0).round() as i32 };
    v.clamp(0, 16383)
}

/// Plays the streams of a hub channel as notes (§8.3). Allocates when made and when its
/// settings change, never per record.
pub struct NoteEncoder {
    s: NoteOutputJson,
    notes: Vec<Note>,
    max: usize,
    channels: [ChannelState; 16],
    end_order: u64,
    configured: bool,
    pub counters: NoteCounters,
}

impl NoteEncoder {
    pub fn new(s: &NoteOutputJson, max: usize) -> NoteEncoder {
        let max = max.clamp(1, 256);
        NoteEncoder { s: s.clone(), notes: Vec::with_capacity(max), max, channels: [FRESH; 16], end_order: 0, configured: false, counters: NoteCounters::default() }
    }

    pub fn settings(&self) -> &NoteOutputJson {
        &self.s
    }

    /// New settings: what sounds ends, and the configuration is sent again before the next note.
    pub fn configure(&mut self, s: &NoteOutputJson, time: i64, out: &mut Vec<MidiOut>) {
        self.end_all(time, out);
        self.s = s.clone();
        self.channels = [FRESH; 16];
        self.configured = false;
    }

    pub fn sounding(&self) -> usize {
        self.notes.len()
    }

    pub fn has_held(&self) -> bool {
        self.notes.iter().any(|n| n.off.is_some())
    }

    pub fn notes(&self) -> Vec<SoundingNote> {
        self.notes
            .iter()
            .map(|n| SoundingNote { stream: n.stream, channel: n.channel + 1, key: n.key, bend: n.bend, pressure: n.pressure_value, slide: n.slide_value, ending: n.off.is_some() })
            .collect()
    }

    fn master(&self) -> u8 {
        if self.s.upper() {
            15
        } else {
            0
        }
    }

    fn member(&self, i: usize) -> u8 {
        if self.s.upper() {
            (15 - self.s.members() + i) as u8
        } else {
            (1 + i) as u8
        }
    }

    fn send(&mut self, out: &mut Vec<MidiOut>, time: i64, bytes: &[u8]) {
        let mut b = [0u8; 3];
        b[..bytes.len()].copy_from_slice(bytes);
        out.push(MidiOut { time, bytes: b, len: bytes.len() as u8 });
        self.counters.messages += 1;
    }

    fn cc(&mut self, out: &mut Vec<MidiOut>, time: i64, ch: u8, cc: u8, v: u8) {
        self.send(out, time, &[0xB0 | ch, cc, v & 0x7F]);
    }

    fn parameter(&mut self, out: &mut Vec<MidiOut>, time: i64, ch: u8, number: u16, msb: u8, lsb: Option<u8>) {
        self.cc(out, time, ch, 101, (number >> 7) as u8);
        self.cc(out, time, ch, 100, (number & 0x7F) as u8);
        self.cc(out, time, ch, 6, msb);
        if let Some(l) = lsb {
            self.cc(out, time, ch, 38, l);
        }
        self.cc(out, time, ch, 101, 127);
        self.cc(out, time, ch, 100, 127);
    }

    fn bend_range_rpn(&mut self, out: &mut Vec<MidiOut>, time: i64, ch: u8, semitones: f32) {
        let whole = semitones.floor().clamp(0.0, 127.0);
        let cents = ((semitones - whole) * 100.0).round().clamp(0.0, 99.0);
        self.parameter(out, time, ch, 0, whole as u8, Some(cents as u8));
    }

    fn configure_port(&mut self, out: &mut Vec<MidiOut>, time: i64) {
        self.configured = true;
        let range = self.s.bend_range();
        if self.s.is_mpe() {
            let m = self.master();
            let n = self.s.members() as u8;
            self.parameter(out, time, m, 6, n, None);
            if (range - 48.0).abs() > 0.001 {
                for i in 0..self.s.members() {
                    let ch = self.member(i);
                    self.bend_range_rpn(out, time, ch, range);
                }
            }
        } else if (range - 2.0).abs() > 0.001 {
            let ch = self.s.plain_channel();
            self.bend_range_rpn(out, time, ch, range);
        }
    }

    fn choose_member(&self) -> u8 {
        let mut best = self.member(0);
        for i in 1..self.s.members() {
            let c = self.member(i);
            let (a, b) = (&self.channels[c as usize], &self.channels[best as usize]);
            if a.notes < b.notes || (a.notes == b.notes && a.last_end < b.last_end) {
                best = c;
            }
        }
        best
    }

    fn expression(&mut self, i: usize, v: &NoteValues, time: i64, out: &mut Vec<MidiOut>, poly: bool) {
        let n = self.notes[i];
        let ch = n.channel as usize;
        let range = self.s.bend_range();
        let semitones = finite(v.pitch) - n.key as f32 + finite(v.bend);
        let bend = fourteen_bit(semitones / range);
        if bend != self.channels[ch].bend {
            self.channels[ch].bend = bend;
            self.send(out, time, &[0xE0 | n.channel, (bend & 0x7F) as u8, (bend >> 7) as u8]);
        }
        let slide = seven_bit(v.slide);
        if slide != self.channels[ch].slide {
            self.channels[ch].slide = slide;
            let c = self.s.slide_controller & 0x7F;
            self.cc(out, time, n.channel, c, slide as u8);
        }
        let pressure = seven_bit(v.pressure);
        let channel_pressure = self.s.is_mpe() || !self.s.poly_pressure;
        if channel_pressure {
            if pressure != self.channels[ch].pressure {
                self.channels[ch].pressure = pressure;
                self.send(out, time, &[0xD0 | n.channel, pressure as u8]);
            }
        } else if poly && pressure != n.pressure {
            self.notes[i].pressure = pressure;
            self.send(out, time, &[0xA0 | n.channel, n.key, pressure as u8]);
        }
        let note = &mut self.notes[i];
        note.bend = semitones;
        note.pressure_value = finite(v.pressure);
        note.slide_value = finite(v.slide);
    }

    /// A stream begins: its expression, then its note-on (§8.3). False when it was refused.
    pub fn begin(&mut self, stream: u32, v: &NoteValues, time: i64, out: &mut Vec<MidiOut>) -> bool {
        if let Some(i) = self.notes.iter().position(|n| n.stream == stream) {
            self.end_at(i, 0.0, time, out);
        }
        if self.notes.len() >= self.max {
            self.counters.refused += 1;
            return false;
        }
        if !self.configured {
            self.configure_port(out, time);
        }
        let key = finite(v.pitch).round().clamp(0.0, 127.0) as u8;
        let ch = if self.s.is_mpe() {
            self.choose_member()
        } else {
            let asked = finite(v.channel).round();
            if (1.0..=16.0).contains(&asked) {
                asked as u8 - 1
            } else {
                self.s.plain_channel()
            }
        };
        if self.s.is_mpe() && self.channels[ch as usize].notes > 0 {
            self.counters.shared += 1;
        }
        self.channels[ch as usize].notes += 1;
        self.counters.notes += 1;
        self.notes.push(Note { stream, channel: ch, key, pressure: 0, begin: time, bend: 0.0, pressure_value: 0.0, slide_value: 0.0, off: None });
        let i = self.notes.len() - 1;
        self.expression(i, v, time, out, false);
        let velocity = ((v.velocity.unwrap_or(self.s.velocity) * 127.0).round() as i32).clamp(1, 127) as u8;
        self.send(out, time, &[0x90 | ch, key, velocity]);
        if !self.s.is_mpe() {
            self.expression(i, v, time, out, true);
        }
        true
    }

    /// A set: what changed of the bend, the slide and the pressure.
    pub fn change(&mut self, stream: u32, v: &NoteValues, time: i64, out: &mut Vec<MidiOut>) {
        if let Some(i) = self.notes.iter().position(|n| n.stream == stream && n.off.is_none()) {
            self.expression(i, v, time, out, true);
        }
    }

    /// An end: the note-off now, or at the least length after the begin.
    pub fn end(&mut self, stream: u32, release: Option<f32>, time: i64, out: &mut Vec<MidiOut>) {
        let Some(i) = self.notes.iter().position(|n| n.stream == stream && n.off.is_none()) else { return };
        let release = release.unwrap_or(self.s.release_velocity);
        let due = self.notes[i].begin + self.s.least_length_us();
        if due > time {
            self.notes[i].off = Some((due, release));
        } else {
            self.end_at(i, release, time, out);
        }
    }

    /// Ends a note at a later time, as a least length would (the test note).
    pub fn end_after(&mut self, stream: u32, due: i64, release: f32) {
        if let Some(n) = self.notes.iter_mut().find(|n| n.stream == stream && n.off.is_none()) {
            n.off = Some((due, release));
        }
    }

    /// Sends the note-offs whose least length has passed, at their own times.
    pub fn flush_due(&mut self, now: i64, out: &mut Vec<MidiOut>) {
        while let Some(i) = self.notes.iter().enumerate().filter_map(|(i, n)| n.off.filter(|(t, _)| *t <= now).map(|(t, _)| (i, t))).min_by_key(|(_, t)| *t).map(|(i, _)| i) {
            let (t, r) = self.notes[i].off.unwrap();
            self.end_at(i, r, t, out);
        }
    }

    /// The earliest time a held note-off is due.
    pub fn next_due(&self) -> Option<i64> {
        self.notes.iter().filter_map(|n| n.off.map(|(t, _)| t)).min()
    }

    /// Ends every note, oldest first, with release velocity 0 (rule 8, panic).
    pub fn end_all(&mut self, time: i64, out: &mut Vec<MidiOut>) {
        while !self.notes.is_empty() {
            self.end_at(0, 0.0, time, out);
        }
    }

    fn end_at(&mut self, i: usize, release: f32, time: i64, out: &mut Vec<MidiOut>) {
        let n = self.notes.remove(i);
        let c = &mut self.channels[n.channel as usize];
        c.notes = c.notes.saturating_sub(1);
        self.end_order += 1;
        c.last_end = self.end_order;
        let r = seven_bit(release) as u8;
        self.send(out, time, &[0x80 | n.channel, n.key, r]);
    }

    /// The channel of a test note: the first member, or the plain channel.
    pub fn test_channel(&self) -> u8 {
        if self.s.is_mpe() {
            self.member(0)
        } else {
            self.s.plain_channel()
        }
    }
}
