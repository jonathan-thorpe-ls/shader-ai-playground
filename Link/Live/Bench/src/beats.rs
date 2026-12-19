//! M12's test (plan §5.9): the notes that Live plays into the hub's own port, against the beat
//! that `live/time` gives at their time, once `source/output_offset` is applied.
//!
//! The hub runs with its port open (`--inputs "Link Hub"`), and the device and the script are
//! its source. A track of the test set, whose clips have a note on every beat, is routed to the
//! port through LinkSpike; the transport is stopped, put at 0, and scene 1 is fired, which
//! starts the transport with its clips at beat 0, so that each note falls on a whole beat of the
//! song. Every time is the hub's: the notes are stamped by the hub when they arrive, the
//! segments are on its clock. Each note-on's error is its time against the time of its beat in
//! the segment that held then, plus the offset.

use crate::device::Client;
use crate::stats::summarise;
use crate::targets::Spike;
use link_hub_core::peer::{hello, Peer};
use link_protocol::*;
use serde_json::json;
use std::time::{Duration, Instant};

pub fn run(hub: &str, port: &str, track: usize, seconds: f64) -> Result<Vec<String>, String> {
    // The offset the source publishes, from the tree.
    let mut c = Client::connect_to(hub, vec!["source/**".into()])?;
    let offset_ms = c
        .wait(|s, _, _| match s.find("source/output_offset").map(|id| s.nodes[&id].value.clone()) {
            Some(Value::Float(ms)) => Some(ms),
            _ => None,
        })
        .map_err(|e| format!("no source/output_offset: {e}"))?;
    let buffer = c.value("source/buffer");
    drop(c);

    let peer = Peer::connect(hub, hello(role::CLIENT, "link-bench beats", "link-bench"), Duration::from_secs(2)).map_err(|e| format!("no hub at {hub}: {e}"))?;
    peer.synchronise(8);
    let feed_name = format!("midi/in/{port}");
    peer.send_connection(Body::Subscribe(Subscribe { pattern: "live/time".into(), paths: vec![] })).map_err(|e| e.to_string())?;
    peer.send_connection(Body::Subscribe(Subscribe { pattern: feed_name.clone(), paths: vec![] })).map_err(|e| e.to_string())?;

    let mut spike = Spike::connect(Instant::now()).map_err(|e| format!("LinkSpike: {e}"))?;
    let mut ask = |req: serde_json::Value| -> Result<serde_json::Value, String> {
        let (v, _, _) = spike.request(req, || {})?;
        if let Some(e) = v.get("error") {
            return Err(format!("LinkSpike: {e}"));
        }
        Ok(v)
    };
    ask(json!({"op": "route_out", "track": track, "name": port}))?;
    ask(json!({"op": "call", "path": "song.stop_playing"}))?;
    ask(json!({"op": "call", "path": "song.stop_all_clips", "args": [0]}))?;
    std::thread::sleep(Duration::from_millis(300));
    ask(json!({"op": "set", "path": "song.current_song_time", "value": 0.0}))?;
    std::thread::sleep(Duration::from_millis(300));

    let (mut time_feed, mut midi_feed) = (None, None);
    let mut frames: Vec<Vec<Segment>> = Vec::new();
    let mut notes: Vec<i64> = Vec::new();
    let mut fired = false;
    let start = Instant::now();
    while start.elapsed() < Duration::from_secs_f64(seconds + 1.0) {
        if !fired && start.elapsed() > Duration::from_millis(500) {
            ask(json!({"op": "call", "path": "song.scenes.0.fire"}))?;
            fired = true;
        }
        let Some(f) = peer.recv(Duration::from_millis(5)) else { continue };
        match &f.body {
            Body::FeedList(l) => {
                for e in &l.entries {
                    if e.name == "live/time" {
                        time_feed = Some(e.id);
                    } else if e.name == feed_name {
                        midi_feed = Some(e.id);
                    }
                }
            }
            Body::Time(s) if Some(f.feed) == time_feed => frames.push(s.clone()),
            Body::Events(e) if Some(f.feed) == midi_feed => {
                for r in &e.records {
                    let w = r.words()[0];
                    // A MIDI 1.0 channel voice message: note-on with a velocity.
                    if w >> 28 == 2 && (w >> 20) & 0xF == 0x9 && w & 0xFF > 0 {
                        notes.push(e.base_time + r.offset as i64);
                    }
                }
            }
            _ => {}
        }
    }
    ask(json!({"op": "call", "path": "song.stop_playing"}))?;
    drop(peer);

    let mut out = vec![format!(
        "track {} routed to \"{port}\"; source/output_offset {offset_ms} ms, source/buffer {buffer:?}; {} time frames, {} note-ons",
        track + 1,
        frames.len(),
        notes.len()
    )];
    if notes.len() < 8 {
        return Err(format!("{} note-ons only: is the track's output \"{port}\" on in Live's MIDI preferences?", notes.len()));
    }
    // The segments as a client holds them: a frame replaces what it covers from its first.
    let mut line: Vec<Segment> = Vec::new();
    let mut errors = Vec::new();
    let mut raw = Vec::new();
    let mut beats = Vec::new();
    let mut fi = 0;
    let mut frames_at: Vec<(i64, Vec<Segment>)> = frames.iter().map(|f| (f[0].time, f.clone())).collect();
    frames_at.sort_by_key(|f| f.0);
    for &t in &notes {
        // The frames whose first segment starts before the note's beat was due.
        while fi < frames_at.len() && frames_at[fi].0 <= t - (offset_ms * 1000.0) as i64 {
            let f = &frames_at[fi].1;
            line.retain(|s| s.time < f[0].time);
            line.extend(f.iter().copied());
            fi += 1;
        }
        let at = t - (offset_ms * 1000.0) as i64;
        let Some(seg) = line.iter().rev().find(|s| s.time <= at).copied() else { continue };
        if !seg.playing() {
            continue;
        }
        let beat = seg.beat_at(at);
        let k = beat.round();
        let Some(due) = seg.time_of(k) else { continue };
        beats.push(k);
        errors.push((at - due) as f64 / 1000.0);
        raw.push((t - due) as f64 / 1000.0);
    }
    if errors.is_empty() {
        return Err("no note fell in a playing segment".into());
    }
    let abs: Vec<f64> = errors.iter().map(|e| e.abs()).collect();
    let worst = abs.iter().cloned().fold(0.0, f64::max);
    out.push(format!("{} notes on beats {} to {}", errors.len(), beats.first().unwrap(), beats.last().unwrap()));
    out.push(format!("each note after the time live/time gives for its beat, no offset: {}", summarise(&raw)));
    out.push(format!("the same, the offset applied: {}", summarise(&errors)));
    out.push(format!("its size: {}", summarise(&abs)));
    out.push(format!("M12 passes when every note is within 0.5 ms: worst {worst:.3} ms, {}", if worst <= 0.5 { "PASSED" } else { "NOT MET" }));
    Ok(out)
}

/// M12's lookahead in Live (§6.2): the Arrangement's loop on from 0 for 12 beats, scene 1
/// fired from 0 at the song's tempo, then the scene `scene` (100 bpm in 3/4 in the test set)
/// fired just after beat 2. What `live/time` announced, how far ahead, and how far its times
/// were from those of the segments that came when it happened.
pub fn ahead(hub: &str, scene: usize) -> Result<Vec<String>, String> {
    let peer = Peer::connect(hub, hello(role::CLIENT, "link-bench ahead", "link-bench"), Duration::from_secs(2)).map_err(|e| format!("no hub at {hub}: {e}"))?;
    peer.synchronise(8);
    peer.send_connection(Body::Subscribe(Subscribe { pattern: "live/time".into(), paths: vec![] })).map_err(|e| e.to_string())?;
    let mut spike = Spike::connect(Instant::now()).map_err(|e| format!("LinkSpike: {e}"))?;
    let mut ask = |req: serde_json::Value| -> Result<(), String> {
        let (v, _, _) = spike.request(req, || {})?;
        match v.get("error") {
            Some(e) => Err(format!("LinkSpike: {e}")),
            None => Ok(()),
        }
    };
    let tempo = 120.0;
    ask(json!({"op": "call", "path": "song.stop_playing"}))?;
    ask(json!({"op": "call", "path": "song.stop_all_clips", "args": [0]}))?;
    ask(json!({"op": "set", "path": "song.tempo", "value": tempo}))?;
    ask(json!({"op": "set", "path": "song.signature_numerator", "value": 4}))?;
    ask(json!({"op": "set", "path": "song.loop_start", "value": 0.0}))?;
    ask(json!({"op": "set", "path": "song.loop_length", "value": 12.0}))?;
    ask(json!({"op": "set", "path": "song.loop", "value": true}))?;
    std::thread::sleep(Duration::from_millis(300));
    ask(json!({"op": "set", "path": "song.current_song_time", "value": 0.0}))?;
    std::thread::sleep(Duration::from_millis(300));

    let mut frames: Vec<(i64, Vec<Segment>)> = Vec::new();
    let mut time_feed = None;
    let mut fired_scene_at = None;
    let start = Instant::now();
    let mut started = false;
    while start.elapsed() < Duration::from_secs(10) {
        if !started && start.elapsed() > Duration::from_millis(300) {
            ask(json!({"op": "call", "path": "song.scenes.0.fire"}))?;
            started = true;
        }
        // Just after beat 2 (1 s at 120 from the start).
        if started && fired_scene_at.is_none() && start.elapsed() > Duration::from_millis(1400) {
            ask(json!({"op": "call", "path": format!("song.scenes.{scene}.fire")}))?;
            fired_scene_at = Some(peer.hub_now());
        }
        let Some(f) = peer.recv(Duration::from_millis(5)) else { continue };
        match &f.body {
            Body::FeedList(l) => {
                if let Some(e) = l.entries.iter().find(|e| e.name == "live/time") {
                    time_feed = Some(e.id);
                }
            }
            Body::Time(s) if Some(f.feed) == time_feed => frames.push((peer.hub_now(), s.clone())),
            _ => {}
        }
    }
    ask(json!({"op": "call", "path": "song.stop_playing"}))?;
    ask(json!({"op": "set", "path": "song.loop", "value": false}))?;
    ask(json!({"op": "set", "path": "song.tempo", "value": tempo}))?;
    ask(json!({"op": "set", "path": "song.signature_numerator", "value": 4}))?;
    ask(json!({"op": "call", "path": "song.stop_all_clips", "args": [0]}))?;

    let fired = fired_scene_at.ok_or("the scene was not fired")?;
    let ms = |us: i64| us as f64 / 1000.0;
    let mut out = vec![format!("{} time frames; scene {} fired at +{:.0} ms", frames.len(), scene + 1, ms(fired - frames.first().map_or(fired, |f| f.0)))];
    // The scene: the first frame after the fire that announces a later segment at 100 in 3/4.
    let told = frames.iter().find(|(at, s)| *at >= fired && s.iter().skip(1).any(|g| g.flags & segment_flags::JUMP == 0 && g.numerator == 3));
    // What happened: the first segment in 3/4 that a frame begins with.
    let came = frames.iter().find(|(_, s)| s[0].numerator == 3 && s[0].playing());
    match (told, came) {
        (Some((at, s)), Some((_, real))) => {
            let a = s.iter().skip(1).find(|g| g.flags & segment_flags::JUMP == 0 && g.numerator == 3).unwrap();
            let real = real[0];
            let due = real.time_of(a.beat).unwrap_or(real.time);
            out.push(format!(
                "scene: announced {:.1} ms after the fire, for beat {} at {} bpm in {}/{}, {:.0} ms ahead; Live's segment came with beat {:.3} at {} bpm; its time for beat {} differs from the announced by {:.2} ms; bar origin announced {} and told {}",
                ms(at - fired),
                a.beat,
                a.tempo,
                a.numerator,
                a.denominator,
                ms(a.time - at),
                real.beat,
                real.tempo,
                a.beat,
                ms(due - a.time),
                a.bar_origin,
                real.bar_origin
            ));
        }
        (None, _) => out.push("scene: NOT announced".into()),
        (_, None) => out.push("scene: Live never played in 3/4".into()),
    }
    // The loop: the jump announced in the last frame before it, against the jump told.
    // The first jump back after the transport had passed beat 4.
    let past = frames.iter().position(|(_, s)| s[0].playing() && s[0].beat > 4.0).unwrap_or(frames.len());
    let jump = frames.iter().enumerate().skip(past).find(|(_, (_, s))| s[0].flags & segment_flags::JUMP != 0 && s[0].playing()).map(|(i, _)| i);
    match jump {
        Some(i) if i > 0 => {
            let real = frames[i].1[0];
            let before = frames[..i].iter().rev().find_map(|(at, s)| s.iter().skip(1).find(|g| g.flags & segment_flags::JUMP != 0).map(|g| (*at, *g)));
            match before {
                Some((at, a)) => out.push(format!(
                    "loop: the jump to beat {} announced {:.0} ms ahead; told by Live at beat {:.3}; announced time against Live's line back at beat {}: {:.2} ms",
                    a.beat,
                    ms(a.time - at),
                    real.beat,
                    a.beat,
                    ms(real.time - ((real.beat - a.beat) * 60_000_000.0 / real.tempo) as i64 - a.time)
                )),
                None => out.push("loop: the jump was NOT announced".into()),
            }
        }
        _ => out.push("loop: no jump seen".into()),
    }
    for (at, s) in &frames {
        let list: Vec<String> = s.iter().map(|g| format!("[{} beat {:.3} {} {}/{} o{} {}]", g.time, g.beat, g.tempo, g.numerator, g.denominator, g.bar_origin, g.flags)).collect();
        out.push(format!("  frame at {at}: {}", list.join(" ")));
    }
    Ok(out)
}
