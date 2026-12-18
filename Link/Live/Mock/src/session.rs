//! The mock's session and script files (Docs/Link/Design.md §10). Bars are counted from 1, as a
//! workstation shows them; the protocol counts them from 0.

use serde::Deserialize;

/// The session the mock plays: its tracks, clip slots, clips, devices and parameters, and its
/// tempo and signature map.
#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Session {
    #[serde(default = "default_name")]
    pub name: String,
    /// The tempo at bar 1, in quarter notes a minute.
    #[serde(default = "default_tempo")]
    pub tempo: f64,
    /// The signature at bar 1, as `[numerator, denominator]`.
    #[serde(default = "default_signature")]
    pub signature: [u8; 2],
    /// Changes of tempo or signature, each at the start of a bar: the tempo and signature map.
    #[serde(default)]
    pub changes: Vec<MapChange>,
    /// When set, the transport goes back to bar 1 when it reaches the end of this many bars,
    /// as a loop does: the clients see a jump, announced in advance.
    #[serde(default)]
    pub loop_bars: Option<u32>,
    /// The clip slots of each track (the scenes of the session).
    #[serde(default = "default_slots")]
    pub slots: usize,
    pub tracks: Vec<Track>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct MapChange {
    pub bar: u32,
    #[serde(default)]
    pub tempo: Option<f64>,
    #[serde(default)]
    pub signature: Option<[u8; 2]>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Track {
    pub name: String,
    #[serde(default = "default_colour")]
    pub colour: [u8; 3],
    #[serde(default = "default_volume")]
    pub volume: f64,
    #[serde(default)]
    pub mute: bool,
    /// One per slot; `null` for an empty slot. Missing slots are empty.
    #[serde(default)]
    pub clips: Vec<Option<Clip>>,
    #[serde(default)]
    pub devices: Vec<Device>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Clip {
    pub name: String,
    /// Its length in bars of the signature where it starts; it loops while it plays.
    #[serde(default = "default_clip_bars")]
    pub bars: u32,
    /// Its colour; the track's when missing.
    #[serde(default)]
    pub colour: Option<[u8; 3]>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Device {
    pub name: String,
    #[serde(default)]
    pub parameters: Vec<Parameter>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(deny_unknown_fields)]
pub struct Parameter {
    pub name: String,
    pub value: f64,
    #[serde(default)]
    pub min: f64,
    #[serde(default = "default_max")]
    pub max: f64,
}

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

fn default_name() -> String {
    "Mock Session".into()
}
fn default_tempo() -> f64 {
    120.0
}
fn default_signature() -> [u8; 2] {
    [4, 4]
}
fn default_slots() -> usize {
    4
}
fn default_colour() -> [u8; 3] {
    [160, 160, 160]
}
fn default_volume() -> f64 {
    0.85
}
fn default_clip_bars() -> u32 {
    1
}
fn default_max() -> f64 {
    1.0
}

/// The session the mock plays when none is given (`sessions/demo.session.json`).
pub const DEMO_SESSION: &str = include_str!("../sessions/demo.session.json");
/// The script the mock plays when none is given (`sessions/demo.script.json`).
pub const DEMO_SCRIPT: &str = include_str!("../sessions/demo.script.json");

impl Session {
    pub fn parse(text: &str) -> Result<Session, String> {
        let s: Session = serde_json::from_str(text).map_err(|e| format!("session: {e}"))?;
        s.check()?;
        Ok(s)
    }

    pub fn demo() -> Session {
        Session::parse(DEMO_SESSION).expect("the demo session parses")
    }

    fn check(&self) -> Result<(), String> {
        if !(20.0..=999.0).contains(&self.tempo) {
            return Err(format!("session: a tempo of {} is outside 20 to 999", self.tempo));
        }
        check_signature(self.signature)?;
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
        if self.loop_bars == Some(0) {
            return Err("session: a loop of 0 bars".into());
        }
        for t in &self.tracks {
            if t.clips.len() > self.slots {
                return Err(format!("session: track {} has more clips than the {} slots", t.name, self.slots));
            }
            for d in &t.devices {
                for p in &d.parameters {
                    if !(p.min < p.max) || p.value < p.min || p.value > p.max {
                        return Err(format!("session: parameter {} of {} has a value outside its range", p.name, d.name));
                    }
                }
            }
        }
        Ok(())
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
