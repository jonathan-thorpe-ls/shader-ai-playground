//! The mock as a source of a hub in this process, with a scripted client (plan §5.7): the client
//! gets its part of `live/state` and the time of `live/time`; its commands come back with their
//! results, and their effects as changes. No device, no network beyond this machine.

use link_hub_core::peer::{hello, Peer};
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_mock::{run, Mock, RunOptions, Script, Session};
use link_protocol::*;
use std::collections::HashMap;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(3);

fn wait_feed(peer: &Peer, name: &str, flags: u8) -> u16 {
    peer.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & flags == flags).map(|e| e.id),
        _ => None,
    })
    .unwrap_or_else(|| panic!("no feed {name}"))
}

/// What the client has seen: its mirror of its part, the last time frame, the results.
#[derive(Default)]
struct Seen {
    names: HashMap<u32, (u32, String)>,
    values: HashMap<u32, Value>,
    segments: Vec<Segment>,
    results: HashMap<u32, CommandResult>,
}

impl Seen {
    fn apply(&mut self, records: &[Record]) {
        for r in records {
            match r {
                Record::Declare { id, parent, name } => {
                    self.names.insert(*id, (*parent, name.clone()));
                }
                Record::Set { id, value } => {
                    self.values.insert(*id, value.clone());
                }
                _ => {}
            }
        }
    }

    fn path(&self, mut id: u32) -> String {
        let mut parts = Vec::new();
        while id != 0 {
            let (parent, name) = &self.names[&id];
            parts.push(name.clone());
            id = *parent;
        }
        parts.reverse();
        parts.join("/")
    }

    fn id(&self, path: &str) -> Option<u32> {
        self.names.keys().copied().find(|id| self.path(*id) == path)
    }

    fn value(&self, path: &str) -> Option<&Value> {
        self.id(path).and_then(|id| self.values.get(&id))
    }
}

/// Reads frames until `done` holds, at most `T`.
fn pump(c: &Peer, state: u16, time: u16, seen: &mut Seen, done: impl Fn(&Seen) -> bool) -> bool {
    let until = Instant::now() + T;
    while !done(seen) {
        if Instant::now() > until {
            return false;
        }
        let Some(f) = c.recv(Duration::from_millis(20)) else { continue };
        match f.body {
            Body::Snapshot { records, .. } | Body::Changes { records, .. } if f.feed == state => seen.apply(&records),
            Body::Time(s) if f.feed == time => seen.segments = s,
            Body::CommandResult(r) => {
                seen.results.insert(r.number, r);
            }
            _ => {}
        }
    }
    true
}

fn command(c: &Peer, state: u16, number: u32, node: u32, op: CommandOp) {
    c.send_on(state, Body::Command(Command { number, node, op })).unwrap();
}

fn launch() -> CommandOp {
    CommandOp::Call { action: "launch".into(), arguments: vec![] }
}

#[test]
fn a_client_sees_the_mock_and_its_commands_take_effect() {
    let config = HubConfig { name: "Mock Test Hub".into(), hub_id: 0x1234, port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(50), ..Default::default() };
    let hub = Hub::start(config, Arc::new(ScriptedBackend::new())).unwrap();
    let address = format!("127.0.0.1:{}", hub.address().port());

    // The mock, with no script, playing from bar 1.
    let stop = Arc::new(AtomicBool::new(false));
    let mock_thread = {
        let (stop, address) = (stop.clone(), address.clone());
        std::thread::spawn(move || {
            let mut mock = Mock::new(Session::demo(), Script::default());
            run(&mut mock, &RunOptions { address, name: "Mock".into(), start: true, verbose: false }, &stop);
        })
    };

    let c = Peer::connect(&address, hello(role::CLIENT, "client", "tests"), T).unwrap();
    let part = vec!["tracks/*/clips/*/playing".into(), "tracks/*/clips/*/triggered".into(), "song/tempo".into()];
    c.send_connection(Body::Subscribe(Subscribe { pattern: "live/state".into(), paths: part })).unwrap();
    c.send_connection(Body::Subscribe(Subscribe { pattern: "live/time".into(), paths: vec![] })).unwrap();
    let state = wait_feed(&c, "live/state", feed_flags::SUBSCRIBED | feed_flags::TAKES_COMMANDS | feed_flags::COMMANDS_ON);
    let time = wait_feed(&c, "live/time", feed_flags::SUBSCRIBED);
    let mut seen = Seen::default();

    // The snapshot of the part, and the time from bar 1 with the loop's end announced.
    assert!(pump(&c, state, time, &mut seen, |s| s.id("tracks/1/clips/0/playing").is_some() && !s.segments.is_empty()));
    assert!(seen.id("tracks/1/name").is_none(), "only the part: no names");
    assert_eq!(seen.value("song/tempo"), Some(&Value::Float(120.0)));
    assert!(seen.segments[0].playing());
    assert_eq!(seen.segments.last().unwrap().flags & segment_flags::JUMP, segment_flags::JUMP, "the loop's end is announced");

    // A launch: done at once, triggered, then playing from the next bar (at most 2 s at 120).
    let node = seen.id("tracks/1/clips/0").unwrap();
    command(&c, state, 41, node, launch());
    assert!(pump(&c, state, time, &mut seen, |s| s.results.contains_key(&41)), "no result");
    assert_eq!(seen.results[&41].status, command_status::DONE, "{:?}", seen.results[&41]);
    assert!(pump(&c, state, time, &mut seen, |s| s.value("tracks/1/clips/0/playing") == Some(&Value::Bool(true))), "the clip did not play");
    assert_eq!(seen.value("tracks/1/clips/0/triggered"), Some(&Value::Bool(false)));

    // A set of the tempo: the part's tempo node and the time both move.
    let node = seen.id("song/tempo").unwrap();
    command(&c, state, 42, node, CommandOp::Set(Value::Float(140.0)));
    assert!(pump(&c, state, time, &mut seen, |s| s.value("song/tempo") == Some(&Value::Float(140.0)) && s.segments[0].tempo == 140.0), "the tempo did not change");
    assert_eq!(seen.results[&42].status, command_status::DONE);
    assert_eq!(seen.segments[0].flags & segment_flags::JUMP, 0, "a tempo change is no jump");

    // Refused by the mock: an empty slot takes no launch.
    let empty = seen.id("tracks/0/clips/2").unwrap();
    command(&c, state, 43, empty, launch());
    assert!(pump(&c, state, time, &mut seen, |s| s.results.contains_key(&43)));
    assert_eq!((seen.results[&43].status, seen.results[&43].reason), (command_status::REFUSED, command_reason::NO_SUCH_ACTION));

    stop.store(true, Ordering::SeqCst);
    mock_thread.join().unwrap();
    // The mock gone, its feeds go.
    wait_feed(&c, "live/state", feed_flags::REMOVED);
}

#[test]
fn a_capture_through_the_hub_gives_the_set_the_mock_plays() {
    let config = HubConfig { name: "Capture Test Hub".into(), hub_id: 0x1235, port: 0, discovery: false, local_only: true, port_scan: Duration::from_millis(50), ..Default::default() };
    let hub = Hub::start(config, Arc::new(ScriptedBackend::new())).unwrap();
    let address = format!("127.0.0.1:{}", hub.address().port());
    let text = include_str!("../../../Specs/Fixtures/session/small.session.json");
    let stop = Arc::new(AtomicBool::new(false));
    let mock_thread = {
        let (stop, address) = (stop.clone(), address.clone());
        std::thread::spawn(move || {
            let mut mock = Mock::new(Session::parse(text).unwrap(), Script::default());
            run(&mut mock, &RunOptions { address, name: "Mock".into(), start: false, verbose: false }, &stop);
        })
    };
    let captured = link_mock::capture(&address, T).unwrap();
    stop.store(true, Ordering::SeqCst);
    mock_thread.join().unwrap();
    // Both through the session's own form, so that 0 and 0.0 are the same number.
    let mut expected = serde_json::to_value(Session::parse(text).unwrap()).unwrap();
    expected["source"]["form"] = "mock".into();
    // No clip plays: the tree holds no notes (LiveSession §3.3).
    for track in expected["tracks"].as_array_mut().unwrap() {
        for clip in track["clips"].as_array_mut().unwrap().iter_mut().filter_map(|c| c.as_object_mut()) {
            clip.remove("notes");
        }
    }
    let captured = serde_json::to_value(&captured).unwrap();
    // The small set is stopped at beat 0; its values pass through the protocol unchanged.
    assert_eq!(captured, expected, "the capture of the small set");
}
