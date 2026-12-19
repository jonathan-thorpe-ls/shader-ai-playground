//! The capture (plan §5.10): a client of the hub that subscribes to the whole of `live/state`
//! and to `live/time`, and writes the set it sees as a session file (LiveSession §8) that the
//! mock reads, so that the mock can stand in for a real set.
//!
//! What the tree does not tell is left at Live's default: a clip's own launch quantisation, and
//! the Arrangement's tempo automation, which Live does not show (Design §18.6). `source/form`
//! is written as `mock`, since the file is the mock's; the rest of `source` as it was told.

use crate::runner::{STATE_FEED, TIME_FEED};
use crate::session::{Clip, Device, Locator, Master, Parameter, Return, Scene, Session, Song, Source, Track};
use link_hub_core::peer::{hello, Peer};
use link_protocol::*;
use std::collections::HashMap;
use std::io;
use std::time::{Duration, Instant};

/// A mirror of a tree: each node's path and value.
#[derive(Default)]
pub struct Mirror {
    names: HashMap<u32, (u32, String)>,
    values: HashMap<String, Value>,
    paths: HashMap<u32, String>,
}

impl Mirror {
    pub fn apply(&mut self, records: &[Record]) {
        for r in records {
            match r {
                Record::Declare { id, parent, name } => {
                    self.names.insert(*id, (*parent, name.clone()));
                    let path = match self.paths.get(parent) {
                        Some(p) => format!("{p}/{name}"),
                        None => name.clone(),
                    };
                    self.values.entry(path.clone()).or_insert(Value::Nothing);
                    self.paths.insert(*id, path);
                }
                Record::Set { id, value } => {
                    if let Some(p) = self.paths.get(id) {
                        self.values.insert(p.clone(), value.clone());
                    }
                }
                Record::Remove { id } => {
                    if let Some(p) = self.paths.remove(id) {
                        let prefix = format!("{p}/");
                        self.values.retain(|k, _| k != &p && !k.starts_with(&prefix));
                        self.paths.retain(|_, v| !v.starts_with(&prefix));
                    }
                    self.names.remove(id);
                }
                Record::Actions { .. } => {}
            }
        }
    }

    pub fn has(&self, path: &str) -> bool {
        self.values.contains_key(path)
    }

    fn value(&self, path: &str) -> Result<&Value, String> {
        self.values.get(path).ok_or_else(|| format!("no {path} in the tree"))
    }

    fn float(&self, path: &str) -> Result<f64, String> {
        match self.value(path)? {
            Value::Float(v) => Ok(*v),
            Value::Int(v) => Ok(*v as f64),
            v => Err(format!("{path} is {v:?}, not a number")),
        }
    }

    fn float_or_none(&self, path: &str) -> Result<Option<f64>, String> {
        match self.values.get(path) {
            None | Some(Value::Nothing) => Ok(None),
            _ => self.float(path).map(Some),
        }
    }

    /// A clip's notes, where the tree holds them (while it plays or is triggered).
    fn notes(&self, path: &str) -> Result<Vec<[f64; 5]>, String> {
        match self.values.get(path) {
            None | Some(Value::Nothing) => Ok(Vec::new()),
            Some(Value::Floats(f)) if f.len() % 5 == 0 => Ok(f.chunks(5).map(|n| [n[0], n[1], n[2], n[3], n[4]].map(|x| x as f64)).collect()),
            Some(v) => Err(format!("{path} is {v:?}, not notes")),
        }
    }

    fn int(&self, path: &str) -> Result<i64, String> {
        match self.value(path)? {
            Value::Int(v) => Ok(*v),
            v => Err(format!("{path} is {v:?}, not an integer")),
        }
    }

    fn int_or_none(&self, path: &str) -> Result<Option<i64>, String> {
        match self.values.get(path) {
            None | Some(Value::Nothing) => Ok(None),
            _ => self.int(path).map(Some),
        }
    }

    fn flag(&self, path: &str) -> Result<bool, String> {
        match self.value(path)? {
            Value::Bool(v) => Ok(*v),
            v => Err(format!("{path} is {v:?}, not a bool")),
        }
    }

    fn text(&self, path: &str) -> Result<String, String> {
        match self.value(path)? {
            Value::Text(v) => Ok(v.clone()),
            v => Err(format!("{path} is {v:?}, not a text")),
        }
    }

    fn colour(&self, path: &str) -> Result<[u8; 3], String> {
        match self.value(path)? {
            Value::Colour(c) => Ok([c[0], c[1], c[2]]),
            v => Err(format!("{path} is {v:?}, not a colour")),
        }
    }

    /// How many children `<path>/0`, `<path>/1`... there are.
    fn count(&self, path: &str) -> usize {
        (0..).take_while(|i| self.has(&format!("{path}/{i}"))).count()
    }

    fn sends(&self, path: &str) -> Result<Vec<f64>, String> {
        (0..self.count(&format!("{path}/sends"))).map(|s| self.float(&format!("{path}/sends/{s}"))).collect()
    }

    fn devices(&self, path: &str) -> Result<Vec<Device>, String> {
        let mut devices = Vec::new();
        for k in 0..self.count(&format!("{path}/devices")) {
            let d = format!("{path}/devices/{k}");
            let mut parameters = Vec::new();
            for p in 0..self.count(&format!("{d}/parameters")) {
                let pp = format!("{d}/parameters/{p}");
                parameters.push(Parameter {
                    name: self.text(&format!("{pp}/name"))?,
                    value: self.float(&format!("{pp}/value"))?,
                    min: self.float(&format!("{pp}/min"))?,
                    max: self.float(&format!("{pp}/max"))?,
                    display: Some(self.text(&format!("{pp}/display"))?),
                    quantized: self.flag(&format!("{pp}/quantized"))?,
                });
            }
            devices.push(Device { name: self.text(&format!("{d}/name"))?, class: Some(self.text(&format!("{d}/class"))?), on: self.flag(&format!("{d}/on"))?, parameters });
        }
        Ok(devices)
    }

    /// The set this tree tells, with the transport at a beat.
    pub fn session(&self, position: f64) -> Result<Session, String> {
        let intervals = match self.value("song/intervals")? {
            Value::Floats(f) => f.iter().map(|v| *v as f64).collect(),
            v => return Err(format!("song/intervals is {v:?}")),
        };
        let mut locators = Vec::new();
        for n in 0..self.count("song/locators") {
            locators.push(Locator { name: self.text(&format!("song/locators/{n}/name"))?, beat: self.float(&format!("song/locators/{n}/beat"))? });
        }
        let song = Song {
            name: self.text("song/name")?,
            position,
            tempo: self.float("song/tempo")?,
            numerator: self.int("song/numerator")? as u8,
            denominator: self.int("song/denominator")? as u8,
            playing: self.flag("song/playing")?,
            quantisation: self.int("song/quantisation")?,
            looping: self.flag("song/loop")?,
            loop_start: self.float("song/loop_start")?,
            loop_length: self.float("song/loop_length")?,
            root: self.int("song/root")?,
            scale: self.text("song/scale")?,
            intervals,
            locators,
        };
        let mut tracks = Vec::new();
        for i in 0..self.count("tracks") {
            let t = format!("tracks/{i}");
            let mut clips = Vec::new();
            for j in 0..self.count(&format!("{t}/clips")) {
                let c = format!("{t}/clips/{j}");
                clips.push(if self.flag(&format!("{c}/has_clip"))? {
                    Some(Clip {
                        name: self.text(&format!("{c}/name"))?,
                        colour: Some(self.colour(&format!("{c}/colour"))?),
                        length: self.float(&format!("{c}/length"))?,
                        looping: self.flag(&format!("{c}/looping"))?,
                        loop_start: self.float(&format!("{c}/loop_start"))?,
                        loop_end: Some(self.float(&format!("{c}/loop_end"))?),
                        start_beat: self.float_or_none(&format!("{c}/start_beat"))?,
                        launch_quantization: 0,
                        notes: self.notes(&format!("{c}/notes"))?,
                    })
                } else {
                    None
                });
            }
            tracks.push(Track {
                id: self.int(&format!("{t}/id"))?,
                name: self.text(&format!("{t}/name"))?,
                colour: self.colour(&format!("{t}/colour"))?,
                kind: self.text(&format!("{t}/type"))?,
                group: self.int(&format!("{t}/group"))?,
                mute: self.flag(&format!("{t}/mute"))?,
                solo: self.flag(&format!("{t}/solo"))?,
                arm: if self.has(&format!("{t}/arm")) { Some(self.flag(&format!("{t}/arm"))?) } else { None },
                volume: self.float(&format!("{t}/volume"))?,
                pan: self.float(&format!("{t}/pan"))?,
                sends: self.sends(&t)?,
                playing_slot: self.int(&format!("{t}/playing_slot"))?,
                fired_slot: self.int(&format!("{t}/fired_slot"))?,
                clips,
                devices: self.devices(&t)?,
            });
        }
        let mut scenes = Vec::new();
        for j in 0..self.count("scenes") {
            let s = format!("scenes/{j}");
            scenes.push(Scene {
                id: self.int(&format!("{s}/id"))?,
                name: self.text(&format!("{s}/name"))?,
                colour: self.colour(&format!("{s}/colour"))?,
                triggered: self.flag(&format!("{s}/triggered"))?,
                tempo: self.float_or_none(&format!("{s}/tempo"))?,
                numerator: self.int_or_none(&format!("{s}/numerator"))?.map(|v| v as u8),
                denominator: self.int_or_none(&format!("{s}/denominator"))?.map(|v| v as u8),
            });
        }
        let mut returns = Vec::new();
        for r in 0..self.count("returns") {
            let p = format!("returns/{r}");
            returns.push(Return {
                id: self.int(&format!("{p}/id"))?,
                name: self.text(&format!("{p}/name"))?,
                colour: self.colour(&format!("{p}/colour"))?,
                mute: self.flag(&format!("{p}/mute"))?,
                solo: self.flag(&format!("{p}/solo"))?,
                volume: self.float(&format!("{p}/volume"))?,
                pan: self.float(&format!("{p}/pan"))?,
                sends: self.sends(&p)?,
                devices: self.devices(&p)?,
            });
        }
        let master = Master { volume: self.float("master/volume")?, pan: self.float("master/pan")?, devices: self.devices("master")? };
        let source = Source {
            form: "mock".into(),
            version: self.text("source/version")?,
            live: self.text("source/live")?,
            part: self.text("source/part")?,
            buffer: self.int_or_none("source/buffer")?,
            output_offset: self.float_or_none("source/output_offset")?,
            errors: self.int("source/errors")?,
        };
        Ok(Session { song, tracks, scenes, returns, master, source, changes: Vec::new() })
    }
}

/// The beat of a time frame at a hub time.
pub fn beat_of(segments: &[Segment], now: i64) -> f64 {
    let s = segments.iter().rev().find(|s| s.time <= now).unwrap_or(&segments[0]);
    if s.playing() {
        s.beat + (now - s.time) as f64 * s.tempo / 60_000_000.0
    } else {
        s.beat
    }
}

/// Takes the set the hub's `live/state` and `live/time` tell, from the hub at `address`.
pub fn capture(address: &str, timeout: Duration) -> io::Result<Session> {
    let peer = Peer::connect(address, hello(role::CLIENT, "Capture", "link-mock"), timeout)?;
    peer.synchronise(8);
    peer.send_connection(Body::Subscribe(Subscribe { pattern: STATE_FEED.into(), paths: vec![] }))?;
    peer.send_connection(Body::Subscribe(Subscribe { pattern: TIME_FEED.into(), paths: vec![] }))?;
    let until = Instant::now() + timeout;
    let (mut state, mut time) = (None::<u16>, None::<u16>);
    let mut mirror = Mirror::default();
    let mut snapshot = false;
    let mut segments: Vec<Segment> = Vec::new();
    // After the snapshot, a short wait for the changes that follow it.
    let mut quiet_until: Option<Instant> = None;
    let mut last_error = String::new();
    loop {
        let now = Instant::now();
        if quiet_until.is_some_and(|q| now >= q) && !segments.is_empty() {
            // The tree may still be told in parts (a walk of Live's set): until it is whole,
            // listen on.
            match mirror.session(beat_of(&segments, peer.hub_now())) {
                Ok(session) => {
                    peer.close();
                    return Ok(session);
                }
                Err(e) => {
                    last_error = e;
                    quiet_until = Some(now + Duration::from_millis(300));
                }
            }
        }
        if now >= until {
            let what = if state.is_none() {
                "no live/state on the hub".to_string()
            } else if !snapshot {
                "no snapshot of live/state".to_string()
            } else if segments.is_empty() {
                "no time on live/time".to_string()
            } else {
                format!("the tree was not whole: {last_error} ({} nodes)", mirror.values.len())
            };
            return Err(io::Error::new(io::ErrorKind::TimedOut, what));
        }
        let Some(f) = peer.recv(Duration::from_millis(20)) else { continue };
        match f.body {
            Body::FeedList(l) => {
                for e in &l.entries {
                    if e.flags & feed_flags::SUBSCRIBED != 0 {
                        if e.name == STATE_FEED {
                            state = Some(e.id);
                        } else if e.name == TIME_FEED {
                            time = Some(e.id);
                        }
                    }
                }
            }
            Body::Snapshot { records, .. } if Some(f.feed) == state => {
                mirror = Mirror::default();
                mirror.apply(&records);
                snapshot = true;
                quiet_until = Some(Instant::now() + Duration::from_millis(300));
            }
            Body::Changes { records, .. } if Some(f.feed) == state => mirror.apply(&records),
            Body::Time(s) if Some(f.feed) == time => segments = s,
            _ => {}
        }
    }
}
