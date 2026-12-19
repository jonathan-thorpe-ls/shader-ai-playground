//! The bench of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.4, D7). It speaks to each
//! candidate source in Live in whatever that candidate speaks, gives each the same job, and
//! writes one report a run to `Link/Live/Bench/Reports`. It needs Live, with the candidates
//! installed, and for the wake the hub with its virtual ports: it is never a default test.

#[cfg(target_os = "macos")]
mod beats;
#[cfg(target_os = "macos")]
mod commands;
#[cfg(target_os = "macos")]
mod device;
mod job;
#[cfg(target_os = "macos")]
mod notes;
mod stats;
mod targets;
#[cfg(target_os = "macos")]
mod transport;
#[cfg(target_os = "macos")]
mod walk;
mod wake;

use clap::{Parser, Subcommand, ValueEnum};
use serde_json::json;
use stats::summarise;
use std::io::Write;
use std::time::{Duration, Instant};
use targets::*;

#[derive(Parser)]
#[command(name = "link-bench", about = "The bench of Link Phase 2's candidate sources in Live")]
struct Args {
    #[command(subcommand)]
    what: What,
    /// The hub, for the wake.
    #[arg(long, default_value = "127.0.0.1:47400", global = true)]
    hub: String,
    /// The hub's virtual port, as Live sees it.
    #[arg(long, default_value = "Link Hub", global = true)]
    port: String,
    /// A note for the report: the conditions (rule 9).
    #[arg(long, default_value = "", global = true)]
    note: String,
}

#[derive(Clone, Copy, ValueEnum, Debug, PartialEq)]
enum Target {
    /// LinkSpike, served at Live's display tick.
    Spike,
    /// LinkSpike, woken by a MIDI message through the hub.
    SpikeWake,
    /// LinkSpike, each request carried in a system exclusive message through the hub.
    SpikeSysex,
    /// AbletonOSC.
    Osc,
    /// ableton-mcp's Remote Script.
    Mcp,
    /// Candidate A: a device, the Live API in js, reached through Node (TCP 9881).
    A,
    /// Candidate A2: the same device reached through Max's UDP objects (OSC, 9882 and 9883).
    A2,
}

#[derive(Subcommand)]
enum What {
    /// A request and its answer, one at a time: reading the song's tempo.
    Latency {
        #[arg(value_enum)]
        target: Target,
        #[arg(short, default_value_t = 100)]
        n: usize,
    },
    /// The whole job of plan §5.4: walk, observe, sets, a launch, time pairs.
    Job {
        #[arg(value_enum)]
        target: Target,
        /// Sets in step 3.
        #[arg(short, default_value_t = 200)]
        n: usize,
    },
    /// Builds the test set on the open set, through LinkSpike (plan D19 as changed).
    Testset,
    /// Spike S6 end to end: the notes Live plays into a virtual destination of the hub's name
    /// (the hub stopped) against B's time.
    Notes {
        /// The track routed to the port (from 0).
        #[arg(long, default_value_t = 1)]
        track: usize,
        #[arg(short, default_value_t = 10.0)]
        seconds: f64,
    },
    /// M12's test: the notes Live plays into the hub's own port against `live/time`, with the
    /// source's offset. The hub runs with `--inputs "Link Hub"`.
    Beats {
        /// The track routed to the port (from 0).
        #[arg(long, default_value_t = 1)]
        track: usize,
        #[arg(short, default_value_t = 20.0)]
        seconds: f64,
    },
    /// M12's lookahead: the Arrangement's loop and a scene with a tempo and a signature of its
    /// own, as `live/time` announces them and as they happen.
    Ahead {
        /// The scene (from 0) with a tempo and signature: the test set's fourth.
        #[arg(long, default_value_t = 3)]
        scene: usize,
    },
    /// The Link device through the hub (M8, M10): its tree, a change in Live to a client, a
    /// command to its answer and its change told. Needs the hub, the device and LinkSpike.
    Device {
        #[arg(short, default_value_t = 100)]
        n: usize,
    },
    /// Each command of LiveSession.md §5 through the hub to the device in Live, its answer and
    /// its effect told; the refusals (M10). Needs the hub, the device on the test set, LinkSpike.
    Commands,
    /// The device's tree as a client has it, the paths under a prefix (M9, M11).
    Tree {
        #[arg(default_value = "")]
        prefix: String,
        /// The paths asked for, as patterns (LiveSession.md §5); all when none.
        #[arg(long)]
        paths: Vec<String>,
    },
    /// The device's walk and observers on the open set (M9): the whole tree's time and Live's
    /// display ticks meanwhile, runs repeated, Live's CPU while observing, and D14's cost.
    /// Needs the hub, the device, LinkSpike and AbletonOSC.
    Walk {
        #[arg(short, default_value_t = 3)]
        runs: usize,
        /// Without the observing at four rates.
        #[arg(long)]
        quick: bool,
    },
    /// Spike S6, candidate B: the transport from the audio thread through `linkb~` (UDP 9884).
    Transport {
        /// Seconds of playing.
        #[arg(short, default_value_t = 10.0)]
        seconds: f64,
    },
}

fn report(args: &Args, title: &str, lines: &[String]) {
    let dir = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("Reports");
    let _ = std::fs::create_dir_all(&dir);
    let stamp = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).unwrap().as_secs();
    let path = dir.join(format!("{stamp}-{title}.txt"));
    let mut f = std::fs::File::create(&path).unwrap();
    writeln!(f, "{title} at {stamp} (unix); note: {}", args.note).unwrap();
    for l in lines {
        println!("{l}");
        writeln!(f, "{l}").unwrap();
    }
    println!("report: {}", path.display());
}

fn latency(args: &Args, target: Target, n: usize) -> Result<Vec<String>, String> {
    let origin = Instant::now();
    let mut ms = Vec::with_capacity(n);
    let mut lines = Vec::new();
    match target {
        Target::Spike | Target::SpikeWake | Target::SpikeSysex | Target::A | Target::A2 => {
            let mut s = match target {
                Target::A => Spike::connect_tcp(origin, 9881),
                Target::A2 => Spike::connect_udp(origin),
                _ => Spike::connect(origin),
            }
            .map_err(|e| format!("{target:?}: {e}"))?;
            if target == Target::SpikeSysex {
                s.sysex = Some(wake::Waker::connect(&args.hub, &args.port)?);
            }
            let waker = if target == Target::SpikeWake { Some(wake::Waker::connect(&args.hub, &args.port)?) } else { None };
            let mut via = std::collections::BTreeMap::new();
            let mut waits: std::collections::BTreeMap<String, Vec<f64>> = Default::default();
            for _ in 0..n {
                let (v, sent, got) = s.request(json!({"op": "get", "path": "song.tempo"}), || {
                    if let Some(w) = &waker {
                        w.wake();
                    }
                })?;
                *via.entry(v["via"].as_str().unwrap_or("?").to_string()).or_insert(0) += 1;
                if let (Some(q), Some(st)) = (v["queued"].as_f64(), v["start"].as_f64()) {
                    waits.entry(v["via"].as_str().unwrap_or("?").to_string()).or_default().push((st - q) * 1000.0);
                }
                ms.push((got - sent) * 1000.0);
                std::thread::sleep(Duration::from_millis(3));
            }
            lines.push(format!("served by: {via:?}"));
            for (k, w) in &waits {
                lines.push(format!("  in Live, queued to served, via {k}: {}", summarise(w)));
            }
        }
        Target::Osc => {
            let o = AbletonOsc::connect(origin).map_err(|e| format!("AbletonOSC: {e}"))?;
            for _ in 0..n {
                let sent = now(origin);
                o.send("/live/song/get/tempo", &[]).map_err(|e| e.to_string())?;
                let (_, got) = o.wait("/live/song/get/tempo")?;
                ms.push((got - sent) * 1000.0);
                std::thread::sleep(Duration::from_millis(3));
            }
        }
        Target::Mcp => {
            let mut m = AbletonMcp::connect().map_err(|e| format!("ableton-mcp: {e}"))?;
            for _ in 0..n {
                let sent = now(origin);
                m.command("get_session_info", json!({}))?;
                ms.push((now(origin) - sent) * 1000.0);
                std::thread::sleep(Duration::from_millis(3));
            }
        }
    }
    lines.insert(0, format!("latency {target:?}: request to answer, {}", summarise(&ms)));
    Ok(lines)
}

fn main() {
    let args = Args::parse();
    let result = match &args.what {
        What::Latency { target, n } => latency(&args, *target, *n).map(|l| (format!("latency-{target:?}"), l)),
        What::Job { target, n } => whole_job(&args, *target, *n).map(|l| (format!("job-{target:?}"), l)),
        What::Testset => testset().map(|l| ("testset".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Notes { track, seconds } => notes::run(&args.port, *track, *seconds).map(|l| ("notes-B".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Beats { track, seconds } => beats::run(&args.hub, &args.port, *track, *seconds).map(|l| ("beats".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Ahead { scene } => beats::ahead(&args.hub, *scene).map(|l| ("ahead".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Device { n } => device::run(&args.hub, *n).map(|l| ("device".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Commands => commands::run(&args.hub).map(|l| ("commands".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Tree { prefix, paths } => device::tree(&args.hub, prefix, paths.clone()).map(|l| ("tree".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Walk { runs, quick } => walk::run(&args.hub, *runs, *quick).map(|l| ("walk".to_string(), l)),
        #[cfg(target_os = "macos")]
        What::Transport { seconds } => transport::run(*seconds).map(|l| ("transport-B".to_string(), l)),
        // The raw clock of candidate B and midir's virtual ports are those of macOS.
        #[cfg(not(target_os = "macos"))]
        What::Notes { .. } | What::Beats { .. } | What::Ahead { .. } | What::Transport { .. } | What::Device { .. } | What::Walk { .. } | What::Tree { .. } | What::Commands => Err("this command needs macOS".to_string()),
    };
    match result {
        Ok((title, mut lines)) => {
            lines.push(format!("front application: {}", front()));
            report(&args, &title, &lines)
        }
        Err(e) => {
            eprintln!("link-bench: {e}");
            std::process::exit(1);
        }
    }
}

/// The application in front, through `lsappinfo` (no permission needed).
fn front() -> String {
    let out = std::process::Command::new("sh").arg("-c").arg("lsappinfo info -only name $(lsappinfo front)").output();
    out.map(|o| String::from_utf8_lossy(&o.stdout).trim().to_string()).unwrap_or_default()
}

fn whole_job(args: &Args, target: Target, n: usize) -> Result<Vec<String>, String> {
    let origin = Instant::now();
    let mut c: Box<dyn job::Candidate> = match target {
        Target::Spike | Target::SpikeWake => {
            let spike = Spike::connect(origin).map_err(|e| format!("LinkSpike: {e}"))?;
            let waker = if target == Target::SpikeWake { Some(wake::Waker::connect(&args.hub, &args.port)?) } else { None };
            let name = if waker.is_some() { "LinkSpike, woken" } else { "LinkSpike" }.to_string();
            Box::new(job::SpikeCandidate { spike, waker, name })
        }
        Target::SpikeSysex => {
            let mut spike = Spike::connect(origin).map_err(|e| format!("LinkSpike: {e}"))?;
            spike.sysex = Some(wake::Waker::connect(&args.hub, &args.port)?);
            Box::new(job::SpikeCandidate { spike, waker: None, name: "LinkSpike, requests in sysex".into() })
        }
        Target::Osc => Box::new(job::OscCandidate { osc: AbletonOsc::connect(origin).map_err(|e| format!("AbletonOSC: {e}"))? }),
        Target::A => Box::new(job::SpikeCandidate { spike: Spike::connect_tcp(origin, 9881).map_err(|e| format!("candidate A: {e}"))?, waker: None, name: "A: device, js and Node".into() }),
        Target::A2 => Box::new(job::SpikeCandidate { spike: Spike::connect_udp(origin).map_err(|e| format!("candidate A2: {e}"))?, waker: None, name: "A2: device, js and Max's UDP objects".into() }),
        Target::Mcp => Box::new(job::McpCandidate { mcp: AbletonMcp::connect().map_err(|e| format!("ableton-mcp: {e}"))?, origin, target: None }),
    };
    Ok(job::run(c.as_mut(), origin, n))
}

fn testset() -> Result<Vec<String>, String> {
    let origin = Instant::now();
    let mut s = Spike::connect(origin).map_err(|e| format!("LinkSpike: {e}"))?;
    let (v, _, _) = s.request(json!({"op": "build_test_set"}), || {})?;
    let mut lines = vec![format!("built: {}", v["result"])];
    // Locators at 0, 16 and 32 beats. `set_or_delete_cue` toggles the locator at the song's
    // position, and the position takes effect between requests: add one only where none is.
    for t in [0.0, 16.0, 32.0] {
        let (v, _, _) = s.request(json!({"op": "get", "path": "song.cue_points"}), || {})?;
        let n = v["result"].as_array().map_or(0, |a| a.len());
        let mut present = false;
        for i in 0..n {
            let (c, _, _) = s.request(json!({"op": "get", "path": format!("song.cue_points.{i}.time")}), || {})?;
            present |= c["result"].as_f64() == Some(t);
        }
        if !present {
            s.request(json!({"op": "set", "path": "song.current_song_time", "value": t}), || {})?;
            s.request(json!({"op": "call", "path": "song.set_or_delete_cue"}), || {})?;
        }
    }
    s.request(json!({"op": "set", "path": "song.current_song_time", "value": 0.0}), || {})?;
    let (v, _, _) = s.request(json!({"op": "many", "paths": ["song.cue_points.0.time", "song.cue_points.1.time", "song.cue_points.2.time"]}), || {})?;
    lines.push(format!("locators: {}", v["result"]));
    Ok(lines)
}
