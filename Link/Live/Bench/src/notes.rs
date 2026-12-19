//! Spike S6, end to end (plan §5.5): the notes that Live plays against the time that candidate B
//! gives. The test set's clips have a note on every beat. The bench takes the hub's place: it
//! opens a virtual destination of the hub's name, which Live's preferences already have on, so the
//! hub must be stopped. A track's output is routed to it through LinkSpike and scene 1 is fired
//! with the transport at 0, so that the clip's notes fall on whole beats of the song. Each
//! note-on is stamped on arrival (CLOCK_UPTIME_RAW, B's clock) and compared with the time that
//! B's line gives for its beat.

use crate::stats::summarise;
use crate::targets::Spike;
use crate::transport::{first_of_buffers, line, raw_now, session};
use midir::os::unix::VirtualInput;
use midir::{MidiInput, MidiOutput};
use serde_json::json;
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

pub fn run(port: &str, track: usize, seconds: f64) -> Result<Vec<String>, String> {
    let probe = MidiOutput::new("link-bench probe").map_err(|e| e.to_string())?;
    if probe.ports().iter().any(|p| probe.port_name(p).ok().as_deref() == Some(port)) {
        return Err(format!("a destination \"{port}\" exists already: stop the hub first"));
    }
    let notes: Arc<Mutex<Vec<(f64, u64, [u8; 3])>>> = Arc::default();
    let sink = notes.clone();
    let input = MidiInput::new("link-bench").map_err(|e| e.to_string())?;
    let _conn = input
        .create_virtual(port, move |stamp, msg, _| {
            let t = raw_now();
            if msg.len() == 3 {
                sink.lock().unwrap().push((t, stamp, [msg[0], msg[1], msg[2]]));
            }
        }, ())
        .map_err(|e| format!("virtual destination: {e}"))?;
    std::thread::sleep(Duration::from_secs(2)); // for Live to see it
    let mut spike = Spike::connect(Instant::now()).map_err(|e| format!("LinkSpike: {e}"))?;
    let (v, _, _) = spike.request(json!({"op": "route_out", "track": track, "name": port}), || {})?;
    if v.get("error").is_some() {
        return Err(format!("route_out: {}", v["error"]));
    }
    drop(spike);
    notes.lock().unwrap().clear();
    let (_, played, _) = session(seconds, json!({"op": "call", "path": "song.scenes.0.fire"}))?;
    std::thread::sleep(Duration::from_millis(300));
    let notes = notes.lock().unwrap().clone();

    let mut out = vec![format!("track {} routed to \"{port}\"; {} messages received", track + 1, notes.len())];
    let running: Vec<_> = played.iter().filter(|p| p.state == 1).collect();
    let first = first_of_buffers(&running);
    if first.len() < 10 {
        return Err(format!("only {} pairs from B with the transport running", first.len()));
    }
    let (t0, spb) = line(&first);
    out.push(format!("B's line: {:.3} beats a minute", 60.0 / spb));
    let ons: Vec<_> = notes.iter().filter(|n| n.2[0] & 0xF0 == 0x90 && n.2[2] > 0).collect();
    let mut err = Vec::new();
    let mut beats = Vec::new();
    let mut stamp_minus_arrival = Vec::new();
    for n in &ons {
        let b = (n.0 - t0) / spb;
        let k = b.round();
        beats.push(k);
        err.push((n.0 - (t0 + spb * k)) * 1000.0);
        stamp_minus_arrival.push((n.1 as f64 / 1e6 - n.0) * 1000.0);
    }
    out.push(format!("{} note-ons, on beats {} to {}", ons.len(), beats.first().unwrap_or(&f64::NAN), beats.last().unwrap_or(&f64::NAN)));
    out.push(format!("arrival of each note-on after the time B gives for its beat: {}", summarise(&err)));
    out.push(format!("CoreMIDI's time stamp of the packet minus its arrival: {}", summarise(&stamp_minus_arrival)));
    let mean = err.iter().sum::<f64>() / err.len().max(1) as f64;
    let spread: Vec<f64> = err.iter().map(|e| (e - mean).abs()).collect();
    out.push(format!("distance of each from their mean ({mean:.2} ms): {}", summarise(&spread)));
    Ok(out)
}
