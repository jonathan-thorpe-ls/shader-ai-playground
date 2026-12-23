//! The Link hub with a command line and no window (Docs/Link/Design.md §3.2): for tests, for
//! runs with the Unity Editor, and for running without a window.
//!
//! It reads the hub's settings file (its id and name), then the options below override them
//! for this run without saving. Type `q` and Enter to stop it with a goodbye to every peer,
//! `t` to switch the test pattern, `s` for a summary.

use clap::Parser;
use link_hub_core::settings::HubSettings;
use link_hub_core::{Hub, HubSummary, MidirBackend, PortBackend};
use std::io::BufRead;
use std::sync::Arc;
use std::time::{Duration, Instant};

#[derive(Parser, Debug)]
#[command(name = "link-hub", version, about = "The Sonosthesia Link hub, without a window")]
struct Args {
    /// The WebSocket port; a free one is taken if it is in use.
    #[arg(long)]
    port: Option<u16>,
    /// The hub's name, as clients see it.
    #[arg(long)]
    name: Option<String>,
    /// Listen on this machine only (no discovery then).
    #[arg(long)]
    local_only: bool,
    /// Do not advertise the hub through DNS-SD.
    #[arg(long)]
    no_discovery: bool,
    /// Input ports to open, by name, or `*` for every one; `-` for none.
    #[arg(long, value_delimiter = ',')]
    inputs: Option<Vec<String>>,
    /// Output ports to open, by name, or `*` for every one; `-` for none.
    #[arg(long, value_delimiter = ',')]
    outputs: Option<Vec<String>>,
    /// Follow the MIDI clock of this input port.
    #[arg(long)]
    clock_port: Option<String>,
    /// The signature of the MIDI clock's time feed, as 4/4.
    #[arg(long)]
    signature: Option<String>,
    /// Play the hub's test pattern.
    #[arg(long)]
    test_pattern: bool,
    /// Accept graphs from tools, such as the Unity Editor: they replace the graph of a route.
    #[arg(long)]
    accept_graphs: bool,
    /// Add the port `Link Load`, which sends this many messages a second, one a frame, to
    /// measure the limits.
    #[arg(long)]
    load: Option<u32>,
    /// The name of the hub's virtual MIDI ports, off Windows.
    #[arg(long)]
    virtual_port: Option<String>,
    /// Make no virtual MIDI ports.
    #[arg(long)]
    no_virtual_port: bool,
    /// The UDP port of the Live bridge, which the Max for Live device reaches (47401 unless
    /// the settings say otherwise).
    #[arg(long)]
    live_port: Option<u16>,
    /// Run no Live bridge.
    #[arg(long)]
    no_live: bool,
    /// Load this hub session (Link/Specs/Channels.md §7) in place of the present one: a path,
    /// or the name of a session in `Link/Sessions` (`"6 Strikes To Notes"`).
    #[arg(long)]
    hub_session: Option<String>,
    /// Neither read nor keep the present hub session of the settings folder.
    #[arg(long)]
    no_session: bool,
    /// List the MIDI ports of this machine and stop.
    #[arg(long)]
    list_ports: bool,
    /// Stop after this many seconds.
    #[arg(long = "for")]
    run_for: Option<f64>,
    /// Print a summary every this many seconds.
    #[arg(long)]
    summary: Option<f64>,
    /// Print summaries as JSON.
    #[arg(long)]
    json: bool,
}

fn list(v: Option<Vec<String>>, default: Vec<String>) -> Vec<String> {
    match v {
        Some(v) if v.len() == 1 && v[0] == "-" => Vec::new(),
        Some(v) => v,
        None => default,
    }
}

fn print_summary(s: &HubSummary, json: bool) {
    if json {
        println!("{}", serde_json::to_string(s).unwrap_or_default());
        return;
    }
    println!("-- {} at {:.1} s: {} peers, {} feeds", s.name, s.now as f64 / 1e6, s.peers.len(), s.feeds.len());
    for f in &s.feeds {
        println!(
            "   feed {:>3} {:<32} {:<6} {} msgs {} frames {} dropped {} subs {:?}{}",
            f.id,
            f.name,
            f.kind,
            if f.on { "on " } else { "off" },
            f.messages,
            f.frames,
            f.dropped,
            f.subscribers,
            f.tempo.map(|t| format!(" tempo {t:.2}")).unwrap_or_default()
        );
    }
    if let Some(l) = &s.live {
        println!(
            "   live {} device {} ({}) script {} ({}) Live {}, tree from {} gen {} nodes {}{} snapshots {} changes {} commands {} pairs {} late {} segments {}{} errors {}{}",
            l.address,
            l.device.as_deref().unwrap_or("none"),
            l.device_version,
            l.script.as_deref().unwrap_or("none"),
            l.script_version,
            l.live_version,
            if l.teller.is_empty() { "nobody" } else { &l.teller },
            l.generation,
            l.nodes,
            l.building.map(|(g, n)| format!(" (building gen {g}: {n} slices)")).unwrap_or_default(),
            l.snapshots,
            l.changes,
            l.commands,
            l.time_pairs,
            l.late_pairs,
            l.segments,
            match (l.buffer, l.sample_rate) {
                (Some(b), Some(r)) => format!(" buffer {b} at {r} Hz"),
                _ => String::new(),
            },
            l.errors,
            l.refused.as_ref().map(|r| format!(", refused: {r}")).unwrap_or_default()
        );
        for e in &l.recent_errors {
            println!("   live error: {e}");
        }
    }
    for p in &s.peers {
        let rt = p.round_trip.map(|r| format!(" rt {}/{}/{} µs", r.median, r.p99, r.worst)).unwrap_or_default();
        println!(
            "   peer {:>3} {} ({}) {} in {} out {} dropped, hub delay {}/{}/{} µs over {}{}",
            p.id, p.name, p.address, p.frames_in, p.frames_out, p.dropped, p.hub_delay.median, p.hub_delay.p99, p.hub_delay.worst, p.hub_delay.count, rt
        );
    }
}

fn main() {
    let args = Args::parse();
    let mut settings = HubSettings::load_or_create();
    if args.virtual_port.is_some() {
        settings.virtual_port = args.virtual_port.clone();
    }
    if args.no_virtual_port {
        settings.virtual_port = None;
    }
    if args.list_ports {
        let b = MidirBackend::new(None);
        println!("backend: {}", b.name());
        for p in b.inputs() {
            println!("input:  {p}");
        }
        for p in b.outputs() {
            println!("output: {p}");
        }
        return;
    }
    let mut config = settings.config();
    if let Some(p) = args.port {
        config.port = p;
    }
    if let Some(n) = args.name.clone() {
        config.name = n;
    }
    if args.live_port.is_some() {
        config.live_port = args.live_port;
    }
    if args.no_live {
        config.live_port = None;
    }
    config.local_only |= args.local_only;
    config.discovery &= !args.no_discovery;
    config.open_inputs = list(args.inputs.clone(), config.open_inputs);
    config.open_outputs = list(args.outputs.clone(), config.open_outputs);
    if args.clock_port.is_some() {
        config.clock_port = args.clock_port.clone();
    }
    if let Some(sig) = &args.signature {
        if let Some((n, d)) = sig.split_once('/') {
            config.signature = (n.parse().unwrap_or(4), d.parse().unwrap_or(4));
        }
    }
    config.test_pattern |= args.test_pattern;
    config.accept_graphs |= args.accept_graphs;
    if args.no_session {
        config.session_dir = None;
    }
    config.hub_session = args.hub_session.as_deref().map(HubSettings::resolve_session);
    if let Some(p) = &config.hub_session {
        if !p.is_file() {
            eprintln!("link-hub: no hub session at {} (sessions are in {})", p.display(), HubSettings::sessions_dir().map(|d| d.display().to_string()).unwrap_or_default());
            std::process::exit(1);
        }
    }
    config.load = args.load.unwrap_or(0);
    let hub = match Hub::start(config.clone(), Arc::new(settings.backend())) {
        Ok(h) => h,
        Err(e) => {
            eprintln!("link-hub: cannot start: {e}");
            std::process::exit(1);
        }
    };
    println!(
        "link-hub: {} ({:016x}) listening on {} as ws://{}{}{}",
        config.name,
        config.hub_id,
        hub.address(),
        hub.address(),
        link_protocol::WEBSOCKET_PATH,
        match (&hub.discovery_error, config.discovery) {
            (None, true) => ", advertised as _sonosthesia._tcp".to_string(),
            (Some(e), true) => format!(", not advertised: {e}"),
            _ => String::new(),
        }
    );
    match (hub.live_address(), &hub.live_error) {
        (Some(a), _) => println!("   Live bridge on udp {a}"),
        (None, Some(e)) => println!("   no Live bridge: {e}"),
        _ => {}
    }
    let s = hub.summary();
    for p in &s.ports {
        println!("   port {} {}: {}{}", if p.input { "in " } else { "out" }, p.name, if p.open { "open" } else { "closed" }, p.error.as_ref().map(|e| format!(" ({e})")).unwrap_or_default());
    }

    // Typed commands, on a thread of their own; a closed standard input is ignored.
    let (tx, rx) = std::sync::mpsc::channel::<String>();
    std::thread::spawn(move || {
        for line in std::io::stdin().lock().lines().map_while(Result::ok) {
            if tx.send(line.trim().to_string()).is_err() {
                break;
            }
        }
    });
    let start = Instant::now();
    let mut last_summary = Instant::now();
    let mut pattern = config.test_pattern;
    loop {
        let typed = rx.recv_timeout(Duration::from_millis(100));
        // Standard input closed (a hub run in the background): the channel is gone and returns
        // at once, so wait as recv_timeout would have, rather than spin a core.
        if let Err(std::sync::mpsc::RecvTimeoutError::Disconnected) = typed {
            std::thread::sleep(Duration::from_millis(100));
        }
        if let Ok(cmd) = typed {
            match cmd.as_str() {
                "q" | "quit" => break,
                "t" => {
                    pattern = !pattern;
                    hub.set_test_pattern(pattern);
                    println!("test pattern {}", if pattern { "on" } else { "off" });
                }
                "s" => print_summary(&hub.summary(), args.json),
                _ => {}
            }
        }
        if let Some(every) = args.summary {
            if last_summary.elapsed().as_secs_f64() >= every {
                last_summary = Instant::now();
                print_summary(&hub.summary(), args.json);
            }
        }
        if let Some(limit) = args.run_for {
            if start.elapsed().as_secs_f64() >= limit {
                break;
            }
        }
    }
    print_summary(&hub.summary(), args.json);
    hub.stop();
}
