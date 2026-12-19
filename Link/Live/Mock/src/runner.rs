//! The mock as a source of the hub (Docs/Link/Design.md §10): it connects, declares `live/state`
//! (taking commands) and `live/time`, publishes the session's snapshot and its time, then
//! carries out commands and its script on the hub clock. It connects again when the hub goes.

use crate::mock::{Mock, Output};
use link_hub_core::peer::{hello, Peer};
use link_protocol::*;
use std::io;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::{Duration, Instant};

pub const STATE_FEED: &str = "live/state";
pub const TIME_FEED: &str = "live/time";

#[derive(Clone, Debug)]
pub struct RunOptions {
    /// `host:port` of the hub.
    pub address: String,
    /// The name the hub shows for the mock.
    pub name: String,
    /// Start the transport from the start when first connected; otherwise a set that the file
    /// says is playing plays on from its position.
    pub start: bool,
    /// Print what is published and the commands.
    pub verbose: bool,
}

impl Default for RunOptions {
    fn default() -> Self {
        RunOptions { address: "127.0.0.1:47400".into(), name: "Mock Live".into(), start: true, verbose: false }
    }
}

/// Runs until `stop` is set: connects, publishes, and connects again a second after the hub went.
pub fn run(mock: &mut Mock, options: &RunOptions, stop: &AtomicBool) {
    let mut started = false;
    while !stop.load(Ordering::SeqCst) {
        match session(mock, options, stop, &mut started) {
            Ok(()) => {}
            Err(e) => {
                if options.verbose {
                    eprintln!("link-mock: {e}");
                }
            }
        }
        let until = Instant::now() + Duration::from_secs(1);
        while !stop.load(Ordering::SeqCst) && Instant::now() < until {
            std::thread::sleep(Duration::from_millis(20));
        }
    }
}

fn declare(peer: &Peer, kind: FeedKind, flags: u8, name: &str) -> io::Result<u16> {
    peer.send_connection(Body::Declare(Declare::feed(kind as u8, flags, name)))?;
    peer.wait_for(Duration::from_secs(2), |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & feed_flags::YOURS != 0).map(|e| e.id),
        _ => None,
    })
    .ok_or_else(|| io::Error::new(io::ErrorKind::AlreadyExists, format!("the hub did not give {name}: is another mock running?")))
}

fn publish(peer: &Peer, state: u16, time: u16, outputs: Vec<Output>, verbose: bool) -> io::Result<()> {
    for o in outputs {
        match o {
            Output::Time(segments) => {
                if verbose {
                    let s = &segments[0];
                    println!("time: beat {:.3} at {}, tempo {}, {}/{}, {} segment(s){}", s.beat, s.time, s.tempo, s.numerator, s.denominator, segments.len(), if s.flags & segment_flags::JUMP != 0 { ", jump" } else { "" });
                }
                peer.send_on(time, Body::Time(segments))?;
            }
            Output::Changes(revision, records) => {
                if verbose {
                    println!("state: revision {revision}, {} record(s)", records.len());
                }
                peer.send_on(state, Body::Changes { revision, records })?;
            }
        }
    }
    Ok(())
}

fn session(mock: &mut Mock, options: &RunOptions, stop: &AtomicBool, started: &mut bool) -> io::Result<()> {
    let peer = Peer::connect(&options.address, hello(role::SOURCE, &options.name, "link-mock"), Duration::from_secs(2))?;
    // A tool that stands in for Live, and says so (Protocol §6, Channels.md §3).
    peer.send_connection(Body::Describe(vec![
        ("product".into(), "link-mock".into()),
        ("product.version".into(), env!("CARGO_PKG_VERSION").into()),
        ("os".into(), std::env::consts::OS.into()),
    ]))?;
    peer.synchronise(8);
    let state = declare(&peer, FeedKind::State, feed_flags::TAKES_COMMANDS, STATE_FEED)?;
    let time = declare(&peer, FeedKind::Time, 0, TIME_FEED)?;
    let now = peer.hub_now();
    let mut outputs = mock.advance(now);
    let (revision, records) = mock.snapshot();
    peer.send_on(state, Body::Snapshot { revision, records })?;
    outputs.retain(|o| matches!(o, Output::Time(_)));
    if options.start && !*started {
        *started = true;
        outputs.extend(mock.start(now));
    } else if !*started && mock.session().song.playing && !mock.playing() {
        // A set that was playing when it was captured plays on from where it was.
        *started = true;
        outputs.extend(mock.resume(now));
    } else {
        outputs.push(Output::Time(mock.time_frame(now, false)));
    }
    publish(&peer, state, time, outputs, options.verbose)?;
    println!("link-mock: connected to {} as {}", options.address, options.name);
    let mut next_ping = Instant::now() + Duration::from_secs(2);
    while !stop.load(Ordering::SeqCst) {
        if !peer.is_connected() {
            return Err(io::Error::new(io::ErrorKind::ConnectionAborted, "the hub went"));
        }
        // Sleep until the next thing to do, at most 20 ms, or a frame.
        let wait = mock.next_due().map_or(20_000, |t| (t - peer.hub_now()).clamp(0, 20_000));
        if let Some(frame) = peer.recv(Duration::from_micros(wait as u64)) {
            match frame.body {
                Body::Command(command) if frame.feed == state => {
                    let (result, more) = mock.command(peer.hub_now(), &command);
                    if options.verbose {
                        println!("command {} on node {}: {:?} -> status {} reason {}", command.number, command.node, command.op, result.status, result.reason);
                    }
                    peer.send_on(state, Body::CommandResult(result))?;
                    publish(&peer, state, time, more, options.verbose)?;
                }
                Body::Goodbye(r) => return Err(io::Error::new(io::ErrorKind::ConnectionAborted, format!("goodbye {}: {}", r.reason, r.text))),
                _ => {}
            }
        }
        let outputs = mock.advance(peer.hub_now());
        publish(&peer, state, time, outputs, options.verbose)?;
        if Instant::now() >= next_ping {
            next_ping = Instant::now() + Duration::from_secs(2);
            peer.ping()?;
        }
    }
    peer.close();
    Ok(())
}
