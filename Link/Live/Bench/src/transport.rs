//! Spike S6 and candidate B (plan §5.3): Live's transport as Max for Live's `plugsync~` reports
//! it, polled on Max's scheduler and stamped by the external `linkb~`, sent to 127.0.0.1:9884
//! (the layout is in
//! `Link/Live/Spikes/B-External/linkb_tilde/linkb_tilde.c`). The transport is started and
//! stopped through LinkSpike.

use crate::stats::summarise;
use crate::targets::{osc_parse, Osc, Spike};
use serde_json::json;
use std::net::UdpSocket;
use std::time::{Duration, Instant};

/// Seconds of CLOCK_UPTIME_RAW, the clock of `mach_absolute_time`, which the external stamps.
pub fn raw_now() -> f64 {
    let mut ts = libc::timespec { tv_sec: 0, tv_nsec: 0 };
    unsafe { libc::clock_gettime(libc::CLOCK_UPTIME_RAW, &mut ts) };
    ts.tv_sec as f64 + ts.tv_nsec as f64 / 1e9
}

pub struct Pair {
    pub stamp: f64,
    pub arrived: f64,
    pub ticks: f64,
    pub tempo: f64,
    pub state: i32,
    pub vs: i32,
    pub sr: f64,
    pub seq: u32,
    pub samples: f64,
    pub since: f64,
    pub main: i32,
}

fn parse(d: &[u8], arrived: f64) -> Option<Pair> {
    if d.len() != 64 {
        return None;
    }
    let f = |i: usize| f64::from_le_bytes(d[i..i + 8].try_into().unwrap());
    let i = |o: usize| i32::from_le_bytes(d[o..o + 4].try_into().unwrap());
    Some(Pair { stamp: f(0), arrived, ticks: f(8), tempo: f(16), state: i(24), vs: i(28), sr: f(32), seq: u32::from_le_bytes(d[40..44].try_into().unwrap()), samples: f(44), since: f(52), main: i(60) })
}

/// The first read of each audio buffer, as (beat, stamp): the others of a buffer are computed in
/// the same burst and stamped up to a buffer early.
pub fn first_of_buffers(running: &[&Pair]) -> Vec<(f64, f64)> {
    let mut first = Vec::new();
    for (i, p) in running.iter().enumerate() {
        if i == 0 || p.stamp - running[i - 1].stamp > 0.0002 {
            first.push((p.ticks / 480.0, p.stamp));
        }
    }
    first
}

/// A line through (beat, clock): (clock at beat 0, seconds a beat).
pub fn line(pts: &[(f64, f64)]) -> (f64, f64) {
    let n = pts.len() as f64;
    let (mb, mt) = (pts.iter().map(|p| p.0).sum::<f64>() / n, pts.iter().map(|p| p.1).sum::<f64>() / n);
    let sxy: f64 = pts.iter().map(|p| (p.0 - mb) * (p.1 - mt)).sum();
    let sxx: f64 = pts.iter().map(|p| (p.0 - mb).powi(2)).sum();
    let slope = sxy / sxx;
    (mt - slope * mb, slope)
}

/// Fits a clock against beats with a line: the tempo from the fit and the distance of each pair.
fn fit(pts: &[(f64, f64)]) -> String {
    let n = pts.len() as f64;
    let (mb, mt) = (pts.iter().map(|p| p.0).sum::<f64>() / n, pts.iter().map(|p| p.1).sum::<f64>() / n);
    let sxy: f64 = pts.iter().map(|p| (p.0 - mb) * (p.1 - mt)).sum();
    let sxx: f64 = pts.iter().map(|p| (p.0 - mb).powi(2)).sum();
    let slope = sxy / sxx;
    let res: Vec<f64> = pts.iter().map(|p| ((p.1 - (mt + slope * (p.0 - mb))) * 1000.0).abs()).collect();
    format!("tempo from the fit {:.3}; distance from the line: {}", 60.0 / slope, summarise(&res))
}

pub type B2 = Vec<(f64, i32, f64)>;

/// One session: a second stopped at beat 0, then `start` and `seconds` of playing, then stop.
/// Returns B's pairs stopped and playing, and B2's arrivals (stamp, state, beat).
pub fn session(seconds: f64, start: serde_json::Value) -> Result<(Vec<Pair>, Vec<Pair>, B2), String> {
    let origin = Instant::now();
    let sock = UdpSocket::bind("127.0.0.1:9884").map_err(|e| format!("port 9884: {e}"))?;
    sock.set_read_timeout(Some(Duration::from_millis(200))).unwrap();
    let mut spike = Spike::connect(origin).map_err(|e| format!("LinkSpike: {e}"))?;
    // B2: the same list through Max's udpsend, OSC /b2 to 9886, stamped here on arrival.
    let b2sock = UdpSocket::bind("127.0.0.1:9886").map_err(|e| format!("port 9886: {e}"))?;
    b2sock.set_read_timeout(Some(Duration::from_millis(200))).unwrap();
    let b2_until = Instant::now() + Duration::from_secs_f64(seconds + 2.0);
    let b2 = std::thread::spawn(move || {
        let mut v: Vec<(f64, i32, f64)> = Vec::new();
        let mut b = [0u8; 256];
        while Instant::now() < b2_until {
            if let Ok(n) = b2sock.recv(&mut b) {
                let t = raw_now();
                if let Some((_, args)) = osc_parse(&b[..n]) {
                    let num = |a: &Osc| match a {
                        Osc::I(i) => *i as f64,
                        Osc::F(f) => *f as f64,
                        _ => f64::NAN,
                    };
                    if args.len() >= 4 {
                        v.push((t, num(&args[0]) as i32, num(&args[1])));
                    }
                }
            }
        }
        v
    });
    let mut buf = [0u8; 128];
    let mut collect = |sock: &UdpSocket, secs: f64| {
        let mut v = Vec::new();
        let until = Instant::now() + Duration::from_secs_f64(secs);
        while Instant::now() < until {
            if let Ok(n) = sock.recv(&mut buf) {
                if let Some(p) = parse(&buf[..n], raw_now()) {
                    v.push(p);
                }
            }
        }
        v
    };
    collect(&sock, 0.5); // whatever waited in the socket
    spike.request(json!({"op": "call", "path": "song.stop_playing"}), || {})?;
    spike.request(json!({"op": "set", "path": "song.current_song_time", "value": 0.0}), || {})?;
    let stopped = collect(&sock, 1.0);
    spike.request(start, || {})?;
    let played = collect(&sock, seconds);
    spike.request(json!({"op": "call", "path": "song.stop_playing"}), || {})?;
    spike.request(json!({"op": "call", "path": "song.stop_all_clips"}), || {})?;
    let b2 = b2.join().unwrap_or_default();
    Ok((stopped, played, b2))
}

pub fn run(seconds: f64) -> Result<Vec<String>, String> {
    let (stopped, played, b2) = session(seconds, json!({"op": "call", "path": "song.start_playing"}))?;

    let mut out = Vec::new();
    let all: Vec<&Pair> = stopped.iter().chain(played.iter()).collect();
    if all.is_empty() {
        return Err("no pair on 9884: is B loaded and is Live's audio on?".into());
    }
    let p0 = all[0];
    out.push(format!("signal vector {} samples at {} Hz ({:.3} ms a vector); {} pairs stopped, {} playing", p0.vs, p0.sr, p0.vs as f64 / p0.sr * 1000.0, stopped.len(), played.len()));
    let lost: u32 = played.windows(2).map(|w| w[1].seq.wrapping_sub(w[0].seq).saturating_sub(1)).sum();
    let on_main = all.iter().filter(|p| p.main == 1).count();
    out.push(format!("pairs lost on the way while playing: {lost}; read on the main thread: {on_main} of {}", all.len()));
    let since: Vec<f64> = played.iter().map(|p| p.since * 1000.0).collect();
    out.push(format!("read after the start of its signal vector: {}", summarise(&since)));
    let gaps: Vec<f64> = played.windows(2).map(|w| (w[1].stamp - w[0].stamp) * 1000.0).collect();
    out.push(format!("between reads: {}", summarise(&gaps)));
    let big: Vec<f64> = gaps.iter().copied().filter(|g| *g > 0.2).collect();
    let per_burst = if big.is_empty() { 0.0 } else { played.len() as f64 / (big.len() + 1) as f64 };
    out.push(format!("reads come in bursts of {per_burst:.1} (one burst an audio buffer); gaps between bursts: {}", summarise(&big)));
    let delay: Vec<f64> = played.iter().map(|p| (p.arrived - p.stamp) * 1000.0).collect();
    out.push(format!("stamp to arrival at the bench: {}", summarise(&delay)));
    let running: Vec<&Pair> = played.iter().filter(|p| p.state == 1).collect();
    out.push(format!("pairs with the transport running: {} (tempo read {:.3})", running.len(), running.first().map_or(0.0, |p| p.tempo)));
    if running.len() > 10 {
        let beats = |p: &Pair| p.ticks / 480.0;
        let s: Vec<(f64, f64)> = running.iter().map(|p| (beats(p), p.stamp)).collect();
        out.push(format!("each read, stamp against beat: {}", fit(&s)));
        let first = first_of_buffers(&running);
        out.push(format!("first read of each buffer, stamp against beat ({} pairs): {}", first.len(), fit(&first)));
        let a: Vec<(f64, f64)> = running.iter().map(|p| (beats(p), p.arrived)).collect();
        out.push(format!("each read, arrival against beat: {}", fit(&a)));
        // The host's sample count against the beat: how exactly the two agree.
        let sc: Vec<(f64, f64)> = running.iter().map(|p| (beats(p), p.samples / p.sr)).collect();
        out.push(format!("host sample count (as seconds) against beat: {}", fit(&sc)));
        let distinct = running.windows(2).filter(|w| w[1].samples != w[0].samples).count();
        let step: Vec<f64> = running.windows(2).filter(|w| w[1].samples != w[0].samples).map(|w| w[1].samples - w[0].samples).collect();
        let b2run: Vec<(f64, f64)> = b2.iter().filter(|p| p.1 == 1).map(|p| (p.2, p.0)).collect();
        if b2run.len() > 10 {
            out.push(format!("B2 (Max's udpsend), each arrival against beat: {}", fit(&b2run)));
            let mut first = Vec::new();
            for (i, p) in b2run.iter().enumerate() {
                if i == 0 || p.1 - b2run[i - 1].1 > 0.0002 {
                    first.push(*p);
                }
            }
            out.push(format!("B2, first arrival of each burst against beat ({} pairs): {}", first.len(), fit(&first)));
        } else {
            out.push(format!("B2: {} pairs with the transport running", b2run.len()));
        }
        out.push(format!("sample count changed between {} of {} reads; step in samples: {}", distinct, running.len() - 1, summarise(&step)));
    }
    Ok(out)
}
