//! The mock's session and script files (Docs/Link/Design.md §10).
//!
//! The session is a Live set as `Link/Specs/LiveSession.md` §8 writes one (`*.session.json`, the
//! session fixtures and what `link-mock --capture` writes), so that the mock publishes the tree of
//! LiveSession §3 for it. The mock adds one thing Live's sets do not have in that form: a map of
//! tempo and signature changes at bars (`changes`). The demo format of Phase 1 (a name, a tempo,
//! tracks of clips in bars, a loop in bars) is still read, and made into a set. Bars are counted
//! from 1 in the files, as a workstation shows them; the protocol counts them from 0.

use serde::{Deserialize, Serialize};

// ---------------------------------------------------------------------------- the set (§8)

/// A Live set, as LiveSession §8 writes it. Missing values take Live's defaults.
#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Session {
    pub song: Song,
    #[serde(default)]
    pub tracks: Vec<Track>,
    #[serde(default = "default_scenes")]
    pub scenes: Vec<Scene>,
    #[serde(default)]
    pub returns: Vec<Return>,
    #[serde(default)]
    pub master: Master,
    #[serde(default)]
    pub source: Source,
    /// The mock's own: changes of tempo or signature, each at the start of a bar.
    #[serde(default, skip_serializing_if = "Vec::is_empty")]
    pub changes: Vec<MapChange>,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Song {
    #[serde(default = "default_name")]
    pub name: String,
    /// Where the transport is, in beats.
    #[serde(default)]
    pub position: f64,
    #[serde(default = "default_tempo")]
    pub tempo: f64,
    #[serde(default = "four")]
    pub numerator: u8,
    #[serde(default = "four")]
    pub denominator: u8,
    #[serde(default)]
    pub playing: bool,
    /// The launch quantisation, as Live counts it (LiveSession §3.7): 4 is one bar.
    #[serde(default = "four_i")]
    pub quantisation: i64,
    /// The Arrangement's loop: the transport jumps back to `loop_start` at its end.
    #[serde(default, rename = "loop")]
    pub looping: bool,
    #[serde(default)]
    pub loop_start: f64,
    #[serde(default = "sixteen")]
    pub loop_length: f64,
    #[serde(default)]
    pub root: i64,
    #[serde(default = "default_scale")]
    pub scale: String,
    #[serde(default = "default_intervals")]
    pub intervals: Vec<f64>,
    #[serde(default)]
    pub locators: Vec<Locator>,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Locator {
    pub name: String,
    pub beat: f64,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Track {
    #[serde(default)]
    pub id: i64,
    pub name: String,
    #[serde(default = "default_colour")]
    pub colour: [u8; 3],
    /// `midi`, `audio` or `group`.
    #[serde(default = "default_type", rename = "type")]
    pub kind: String,
    /// The index of the group track it is in, or −1.
    #[serde(default = "minus_one")]
    pub group: i64,
    #[serde(default)]
    pub mute: bool,
    #[serde(default)]
    pub solo: bool,
    /// None where the track cannot be armed (a group track).
    #[serde(default = "some_false")]
    pub arm: Option<bool>,
    #[serde(default = "default_volume")]
    pub volume: f64,
    #[serde(default)]
    pub pan: f64,
    /// One a return.
    #[serde(default)]
    pub sends: Vec<f64>,
    #[serde(default = "minus_one")]
    pub playing_slot: i64,
    /// −1 for none, −2 while a stop is triggered.
    #[serde(default = "minus_one")]
    pub fired_slot: i64,
    /// One a scene; `null` for an empty slot. Missing slots are empty.
    #[serde(default)]
    pub clips: Vec<Option<Clip>>,
    #[serde(default)]
    pub devices: Vec<Device>,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Clip {
    pub name: String,
    /// The track's colour when missing.
    #[serde(default)]
    pub colour: Option<[u8; 3]>,
    /// In beats.
    pub length: f64,
    #[serde(default = "yes")]
    pub looping: bool,
    #[serde(default)]
    pub loop_start: f64,
    /// `length` when missing.
    #[serde(default)]
    pub loop_end: Option<f64>,
    /// While triggered: the beat it starts at.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub start_beat: Option<f64>,
    /// Its own launch quantisation, as Live counts it: 0 for the song's, else the song's values
    /// plus one (LOM `launch_quantization`).
    #[serde(default, skip_serializing_if = "is_zero")]
    pub launch_quantization: i64,
    /// A MIDI clip's notes: pitch, start and duration in beats of the clip, velocity, muted
    /// (0 or 1), in any order (LiveSession §3.3).
    #[serde(default, skip_serializing_if = "Vec::is_empty")]
    pub notes: Vec<[f64; 5]>,
}

/// The most notes a clip's `notes` holds (LiveSession §3.3).
pub const MAX_NOTES: usize = 256;

impl Clip {
    /// The value of its `notes` node: sorted by start then pitch, at most [`MAX_NOTES`].
    pub fn notes_value(&self) -> Vec<f32> {
        let mut notes = self.notes.clone();
        notes.sort_by(|a, b| a[1].total_cmp(&b[1]).then(a[0].total_cmp(&b[0])));
        notes.iter().take(MAX_NOTES).flat_map(|n| n.iter().map(|x| *x as f32)).collect()
    }
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Device {
    pub name: String,
    /// Live's class; the name when missing.
    #[serde(default)]
    pub class: Option<String>,
    #[serde(default = "yes")]
    pub on: bool,
    #[serde(default)]
    pub parameters: Vec<Parameter>,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Parameter {
    pub name: String,
    pub value: f64,
    #[serde(default)]
    pub min: f64,
    #[serde(default = "one")]
    pub max: f64,
    /// Live's text of the value; the number when missing.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub display: Option<String>,
    #[serde(default)]
    pub quantized: bool,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Scene {
    #[serde(default)]
    pub id: i64,
    #[serde(default)]
    pub name: String,
    #[serde(default = "grey")]
    pub colour: [u8; 3],
    #[serde(default)]
    pub triggered: bool,
    /// Its own tempo, if it has one.
    #[serde(default)]
    pub tempo: Option<f64>,
    /// Its own signature, if it has one.
    #[serde(default)]
    pub numerator: Option<u8>,
    #[serde(default)]
    pub denominator: Option<u8>,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Return {
    #[serde(default)]
    pub id: i64,
    pub name: String,
    #[serde(default = "default_colour")]
    pub colour: [u8; 3],
    #[serde(default)]
    pub mute: bool,
    #[serde(default)]
    pub solo: bool,
    #[serde(default = "default_volume")]
    pub volume: f64,
    #[serde(default)]
    pub pan: f64,
    #[serde(default)]
    pub sends: Vec<f64>,
    #[serde(default)]
    pub devices: Vec<Device>,
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Master {
    #[serde(default = "default_volume")]
    pub volume: f64,
    #[serde(default)]
    pub pan: f64,
    #[serde(default)]
    pub devices: Vec<Device>,
}

impl Default for Master {
    fn default() -> Master {
        Master { volume: default_volume(), pan: 0.0, devices: Vec::new() }
    }
}

/// What the source says of itself (LiveSession §3.8). The mock publishes `form` as `mock`
/// whatever the file says; the rest as given.
#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Source {
    #[serde(default = "mock_form")]
    pub form: String,
    #[serde(default)]
    pub version: String,
    #[serde(default)]
    pub live: String,
    #[serde(default = "all")]
    pub part: String,
    #[serde(default)]
    pub buffer: Option<i64>,
    #[serde(default)]
    pub output_offset: Option<f64>,
    #[serde(default)]
    pub errors: i64,
}

impl Default for Source {
    fn default() -> Source {
        Source { form: mock_form(), version: String::new(), live: String::new(), part: all(), buffer: None, output_offset: None, errors: 0 }
    }
}

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct MapChange {
    pub bar: u32,
    #[serde(default)]
    pub tempo: Option<f64>,
    #[serde(default)]
    pub signature: Option<[u8; 2]>,
}

// ---------------------------------------------------------------------------- the demo format

/// The session format of Phase 1, still read: made into a set by `into_session`.
#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct DemoSession {
    #[serde(default = "default_name")]
    pub name: String,
    #[serde(default = "default_tempo")]
    pub tempo: f64,
    #[serde(default = "default_signature")]
    pub signature: [u8; 2],
    #[serde(default)]
    pub changes: Vec<MapChange>,
    /// The transport goes back to bar 1 at the end of this many bars: the Arrangement's loop.
    #[serde(default)]
    pub loop_bars: Option<u32>,
    #[serde(default = "default_slots")]
    pub slots: usize,
    pub tracks: Vec<DemoTrack>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct DemoTrack {
    pub name: String,
    #[serde(default = "default_colour")]
    pub colour: [u8; 3],
    #[serde(default = "default_volume")]
    pub volume: f64,
    #[serde(default)]
    pub mute: bool,
    #[serde(default)]
    pub clips: Vec<Option<DemoClip>>,
    #[serde(default)]
    pub devices: Vec<DemoDevice>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct DemoClip {
    pub name: String,
    /// Its length in bars of the signature at bar 1.
    #[serde(default = "one_u")]
    pub bars: u32,
    #[serde(default)]
    pub colour: Option<[u8; 3]>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct DemoDevice {
    pub name: String,
    #[serde(default)]
    pub parameters: Vec<Parameter>,
}

impl DemoSession {
    /// The set this demo describes: one MIDI track a demo track, a scene a slot, a bar's launch
    /// quantisation, the loop as the Arrangement's.
    pub fn into_session(self) -> Session {
        let bar = 4.0 * self.signature[0] as f64 / self.signature[1] as f64;
        let loop_length = self.loop_bars.map(|b| beat_of_bar_in(&self, b));
        let tracks = self
            .tracks
            .iter()
            .enumerate()
            .map(|(i, t)| Track {
                id: 101 + i as i64,
                name: t.name.clone(),
                colour: t.colour,
                kind: "midi".into(),
                group: -1,
                mute: t.mute,
                solo: false,
                arm: Some(false),
                volume: t.volume,
                pan: 0.0,
                sends: Vec::new(),
                playing_slot: -1,
                fired_slot: -1,
                clips: (0..self.slots)
                    .map(|j| {
                        t.clips.get(j).cloned().flatten().map(|c| Clip {
                            name: c.name,
                            colour: c.colour,
                            length: c.bars as f64 * bar,
                            looping: true,
                            loop_start: 0.0,
                            loop_end: Some(c.bars as f64 * bar),
                            start_beat: None,
                            launch_quantization: 0,
                            notes: Vec::new(),
                        })
                    })
                    .collect(),
                devices: t.devices.iter().map(|d| Device { name: d.name.clone(), class: None, on: true, parameters: d.parameters.clone() }).collect(),
            })
            .collect();
        Session {
            song: Song {
                name: self.name.clone(),
                position: 0.0,
                tempo: self.tempo,
                numerator: self.signature[0],
                denominator: self.signature[1],
                playing: false,
                quantisation: 4,
                looping: loop_length.is_some(),
                loop_start: 0.0,
                loop_length: loop_length.unwrap_or(16.0),
                root: 0,
                scale: default_scale(),
                intervals: default_intervals(),
                locators: Vec::new(),
            },
            tracks,
            scenes: (0..self.slots).map(|j| Scene { id: 201 + j as i64, name: format!("{}", j + 1), colour: grey(), triggered: false, tempo: None, numerator: None, denominator: None }).collect(),
            returns: Vec::new(),
            master: Master::default(),
            source: Source::default(),
            changes: self.changes,
        }
    }
}

/// The beat at which a bar (from 1, so `bars` is the end of that many) ends, on the demo's map.
fn beat_of_bar_in(d: &DemoSession, bars: u32) -> f64 {
    let mut changes = d.changes.clone();
    changes.sort_by_key(|c| c.bar);
    let (mut beat, mut bar, mut sig) = (0.0, 1u32, d.signature);
    for c in changes.iter().filter(|c| c.bar <= bars + 1) {
        beat += (c.bar - bar) as f64 * 4.0 * sig[0] as f64 / sig[1] as f64;
        bar = c.bar;
        if let Some(s) = c.signature {
            sig = s;
        }
    }
    beat + (bars + 1 - bar) as f64 * 4.0 * sig[0] as f64 / sig[1] as f64
}

// ---------------------------------------------------------------------------- the script

/// What the mock does by itself, at bars of its own musical time. It plays again from the start
/// after a loop of the session.
#[derive(Clone, Debug, Default, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Script {
    #[serde(default)]
    pub events: Vec<ScriptEvent>,
}

#[derive(Clone, Debug, Deserialize)]
pub struct ScriptEvent {
    /// The bar it happens at, from 1; at the bar's first beat.
    pub bar: u32,
    #[serde(flatten)]
    pub action: ScriptAction,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum ScriptAction {
    /// Launches the clip of `[track, slot]` at this bar.
    Launch([usize; 2]),
    /// Stops the clip that a track plays, at this bar.
    Stop(usize),
    /// Moves a parameter in a straight line to a value over some bars, a step a sixteenth note.
    Ramp(Ramp),
    /// Mutes or unmutes a track: `[track, mute]`.
    Mute((usize, bool)),
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Ramp {
    pub track: usize,
    pub device: usize,
    pub parameter: usize,
    pub to: f64,
    pub bars: u32,
}

// ---------------------------------------------------------------------------- defaults

fn default_name() -> String {
    "Mock Session".into()
}
fn default_tempo() -> f64 {
    120.0
}
fn default_signature() -> [u8; 2] {
    [4, 4]
}
fn four() -> u8 {
    4
}
fn four_i() -> i64 {
    4
}
fn sixteen() -> f64 {
    16.0
}
fn default_scale() -> String {
    "Major".into()
}
fn default_intervals() -> Vec<f64> {
    vec![0.0, 2.0, 4.0, 5.0, 7.0, 9.0, 11.0]
}
fn default_slots() -> usize {
    4
}
fn default_scenes() -> Vec<Scene> {
    vec![Scene { id: 201, name: String::new(), colour: grey(), triggered: false, tempo: None, numerator: None, denominator: None }]
}
fn default_colour() -> [u8; 3] {
    [160, 160, 160]
}
fn grey() -> [u8; 3] {
    [128, 128, 128]
}
fn default_type() -> String {
    "midi".into()
}
fn default_volume() -> f64 {
    0.85
}
fn minus_one() -> i64 {
    -1
}
fn some_false() -> Option<bool> {
    Some(false)
}
fn yes() -> bool {
    true
}
fn one() -> f64 {
    1.0
}
fn one_u() -> u32 {
    1
}
fn mock_form() -> String {
    "mock".into()
}
fn all() -> String {
    "all".into()
}
fn is_zero(v: &i64) -> bool {
    *v == 0
}

/// The session the mock plays when none is given (`sessions/demo.session.json`).
pub const DEMO_SESSION: &str = include_str!("../sessions/demo.session.json");
/// The script the mock plays when none is given (`sessions/demo.script.json`).
pub const DEMO_SCRIPT: &str = include_str!("../sessions/demo.script.json");

impl Session {
    /// A set (LiveSession §8), or a session of the demo format, which has no `song`.
    pub fn parse(text: &str) -> Result<Session, String> {
        let json: serde_json::Value = serde_json::from_str(text).map_err(|e| format!("session: {e}"))?;
        let s = if json.get("song").is_some() {
            serde_json::from_value::<Session>(json).map_err(|e| format!("session: {e}"))?
        } else {
            serde_json::from_value::<DemoSession>(json).map_err(|e| format!("session: {e}"))?.into_session()
        };
        s.check()?;
        Ok(s)
    }

    pub fn demo() -> Session {
        Session::parse(DEMO_SESSION).expect("the demo session parses")
    }

    /// The number of clip slots a track has: one a scene.
    pub fn slots(&self) -> usize {
        self.scenes.len()
    }

    fn check(&self) -> Result<(), String> {
        let s = &self.song;
        if !(20.0..=999.0).contains(&s.tempo) {
            return Err(format!("session: a tempo of {} is outside 20 to 999", s.tempo));
        }
        check_signature([s.numerator, s.denominator])?;
        if !(0..=13).contains(&s.quantisation) {
            return Err(format!("session: a quantisation of {} is outside 0 to 13", s.quantisation));
        }
        if s.loop_length <= 0.0 {
            return Err("session: a loop of no length".into());
        }
        for c in &self.changes {
            if c.bar < 1 {
                return Err("session: bars are counted from 1".into());
            }
            if let Some(t) = c.tempo {
                if !(20.0..=999.0).contains(&t) {
                    return Err(format!("session: a tempo of {t} at bar {} is outside 20 to 999", c.bar));
                }
            }
            if let Some(s) = c.signature {
                check_signature(s)?;
            }
        }
        let check_devices = |owner: &str, devices: &[Device]| -> Result<(), String> {
            for d in devices {
                for p in &d.parameters {
                    if !(p.min < p.max) || p.value < p.min || p.value > p.max {
                        return Err(format!("session: parameter {} of {} on {owner} has a value outside its range", p.name, d.name));
                    }
                }
            }
            Ok(())
        };
        for (i, t) in self.tracks.iter().enumerate() {
            if t.clips.len() > self.slots() {
                return Err(format!("session: track {} has more clips than the {} scenes", t.name, self.slots()));
            }
            if t.group >= i as i64 || t.group < -1 {
                return Err(format!("session: track {} is in group {}, which is not a track before it", t.name, t.group));
            }
            if t.sends.len() != self.returns.len() {
                return Err(format!("session: track {} has {} sends for {} returns", t.name, t.sends.len(), self.returns.len()));
            }
            check_devices(&t.name, &t.devices)?;
        }
        for r in &self.returns {
            check_devices(&r.name, &r.devices)?;
        }
        check_devices("the master", &self.master.devices)
    }
}

fn check_signature(s: [u8; 2]) -> Result<(), String> {
    if s[0] == 0 || !matches!(s[1], 1 | 2 | 4 | 8 | 16 | 32) {
        return Err(format!("session: a signature of {}/{}", s[0], s[1]));
    }
    Ok(())
}

impl Script {
    pub fn parse(text: &str, session: &Session) -> Result<Script, String> {
        let s: Script = serde_json::from_str(text).map_err(|e| format!("script: {e}"))?;
        for e in &s.events {
            if e.bar < 1 {
                return Err("script: bars are counted from 1".into());
            }
            let track = |t: usize| session.tracks.get(t).ok_or_else(|| format!("script: no track {t} (bar {})", e.bar));
            match &e.action {
                ScriptAction::Launch([t, slot]) => {
                    if track(*t)?.clips.get(*slot).map_or(true, |c| c.is_none()) {
                        return Err(format!("script: no clip at track {t}, slot {slot} (bar {})", e.bar));
                    }
                }
                ScriptAction::Stop(t) | ScriptAction::Mute((t, _)) => {
                    track(*t)?;
                }
                ScriptAction::Ramp(r) => {
                    let p = track(r.track)?.devices.get(r.device).and_then(|d| d.parameters.get(r.parameter));
                    let Some(p) = p else { return Err(format!("script: no parameter {}/{}/{} (bar {})", r.track, r.device, r.parameter, e.bar)) };
                    if r.to < p.min || r.to > p.max || r.bars == 0 {
                        return Err(format!("script: a ramp of {} to {} over {} bars (bar {})", p.name, r.to, r.bars, e.bar));
                    }
                }
            }
        }
        Ok(s)
    }

    pub fn demo(session: &Session) -> Script {
        Script::parse(DEMO_SCRIPT, session).expect("the demo script parses")
    }
}
