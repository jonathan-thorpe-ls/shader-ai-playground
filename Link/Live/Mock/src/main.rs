//! `link-mock`: the mock of Live, from a command line (Docs/Link/Design.md §10). With no files it
//! plays the demo session and script in `sessions/`. Type `q` and Enter to stop it.
//!
//! With `--capture <file>` it plays nothing: it takes the set that the hub's `live/state` and
//! `live/time` tell (from Live or another mock) and writes it as a session file it can read.

use clap::Parser;
use link_mock::{run, Mock, RunOptions, Script, Session};
use std::io::BufRead;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;
use std::time::Duration;

#[derive(Parser, Debug)]
#[command(name = "link-mock", version, about = "A mock of Ableton Live for the Link hub")]
struct Args {
    /// The hub, as host:port.
    #[arg(long, default_value = "127.0.0.1:47400")]
    hub: String,
    /// The session file (JSON); the demo session when missing.
    #[arg(long)]
    session: Option<String>,
    /// The script file (JSON); the demo script with the demo session, none with another.
    #[arg(long)]
    script: Option<String>,
    /// No script: the session changes only by commands.
    #[arg(long)]
    no_script: bool,
    /// The name the hub shows.
    #[arg(long, default_value = "Mock Live")]
    name: String,
    /// Do not start the transport: wait for a start command.
    #[arg(long)]
    stopped: bool,
    /// Stop after this many seconds.
    #[arg(long = "for")]
    run_for: Option<f64>,
    /// Print what is published and the commands.
    #[arg(long, short)]
    verbose: bool,
    /// Write the set the hub tells to this file, then stop: the mock plays nothing.
    #[arg(long, value_name = "FILE")]
    capture: Option<String>,
}

fn read(path: &str) -> Result<String, String> {
    std::fs::read_to_string(path).map_err(|e| format!("{path}: {e}"))
}

fn load(args: &Args) -> Result<(Session, Script), String> {
    let session = match &args.session {
        Some(p) => Session::parse(&read(p)?)?,
        None => Session::demo(),
    };
    let script = if args.no_script {
        Script::default()
    } else {
        match (&args.script, &args.session) {
            (Some(p), _) => Script::parse(&read(p)?, &session)?,
            (None, None) => Script::demo(&session),
            (None, Some(_)) => Script::default(),
        }
    };
    Ok((session, script))
}

fn main() {
    let args = Args::parse();
    if let Some(path) = &args.capture {
        match link_mock::capture(&args.hub, Duration::from_secs(10)) {
            Ok(session) => {
                let text = serde_json::to_string_pretty(&session).expect("a session is JSON");
                if let Err(e) = std::fs::write(path, text + "\n") {
                    eprintln!("link-mock: {path}: {e}");
                    std::process::exit(2);
                }
                let clips: usize = session.tracks.iter().map(|t| t.clips.iter().flatten().count()).sum();
                println!("link-mock: captured {} ({} tracks, {} scenes, {clips} clips, {} returns) to {path}", session.song.name, session.tracks.len(), session.scenes.len(), session.returns.len());
                return;
            }
            Err(e) => {
                eprintln!("link-mock: capture: {e}");
                std::process::exit(1);
            }
        }
    }
    let (session, script) = match load(&args) {
        Ok(v) => v,
        Err(e) => {
            eprintln!("link-mock: {e}");
            std::process::exit(2);
        }
    };
    println!("link-mock: {} ({} tracks, {} script events) to the hub at {}", session.song.name, session.tracks.len(), script.events.len(), args.hub);
    let stop = Arc::new(AtomicBool::new(false));
    {
        let stop = stop.clone();
        std::thread::spawn(move || {
            for line in std::io::stdin().lock().lines() {
                if line.map(|l| l.trim() == "q").unwrap_or(true) {
                    stop.store(true, Ordering::SeqCst);
                    break;
                }
            }
        });
    }
    if let Some(seconds) = args.run_for {
        let stop = stop.clone();
        std::thread::spawn(move || {
            std::thread::sleep(Duration::from_secs_f64(seconds));
            stop.store(true, Ordering::SeqCst);
        });
    }
    let options = RunOptions { address: args.hub.clone(), name: args.name.clone(), start: !args.stopped, verbose: args.verbose };
    let mut mock = Mock::new(session, script);
    run(&mut mock, &options, &stop);
    println!("link-mock: stopped");
}
