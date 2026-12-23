//! The Live bridge against a fake device (Docs/Link/Done/Phase2-AbletonLive.md §5.11, M7): a UDP
//! peer in the test speaks the device's OSC (Link/Specs/LiveSession.md §7), and a client of the
//! hub reads what the bridge publishes. Every session fixture must come out as its tree.

use link_hub_core::live::{AHEAD_PATTERNS, STATE_FEED, TIME_FEED};
use link_hub_core::osc::{self, Arg};
use link_hub_core::peer::{hello, Peer};
use link_hub_core::state::StateStore;
use link_hub_core::{Hub, HubConfig, ScriptedBackend};
use link_protocol::*;
use serde_json::Value as Json;
use std::net::{SocketAddr, UdpSocket};
use std::path::PathBuf;
use std::sync::Arc;
use std::time::{Duration, Instant};

const T: Duration = Duration::from_secs(2);
const FIXTURES: [&str; 3] = ["empty", "small", "group"];

fn start() -> Hub {
    let c = HubConfig { name: "Test Hub".into(), port: 0, discovery: false, local_only: true, live_port: Some(0), ..Default::default() };
    Hub::start(c, Arc::new(ScriptedBackend::new())).unwrap()
}

fn client(hub: &Hub, paths: &[&str]) -> Peer {
    let p = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), hello(role::CLIENT, "client", "tests"), T).unwrap();
    p.send_connection(Body::Subscribe(Subscribe { pattern: "live/**".into(), paths: paths.iter().map(|s| s.to_string()).collect() })).unwrap();
    p
}

// ---------------------------------------------------------------------------- the fake device

/// The fake device, or with `script` the fake Remote Script, which says so in its hello.
struct Device {
    socket: UdpSocket,
    bridge: SocketAddr,
    script: bool,
}

impl Device {
    fn new(hub: &Hub) -> Device {
        let socket = UdpSocket::bind("127.0.0.1:0").unwrap();
        socket.set_read_timeout(Some(Duration::from_millis(50))).unwrap();
        Device { socket, bridge: hub.live_address().expect("the bridge runs"), script: false }
    }

    fn script(hub: &Hub) -> Device {
        Device { script: true, ..Device::new(hub) }
    }

    fn send(&self, address: &str, args: &[Arg]) {
        self.socket.send_to(&osc::encode(address, args), self.bridge).unwrap();
    }

    fn hello(&self) {
        let port = self.socket.local_addr().unwrap().port() as i32;
        let mut args = vec![Arg::Int(1), Arg::Text("0.1.0".into()), Arg::Text("11.3.22".into()), Arg::Int(port)];
        if self.script {
            args.push(Arg::Text("script".into()));
        }
        self.send("/link/hello", &args);
    }

    /// The next message of this address, answering pings on the way.
    fn wait(&self, address: &str) -> Vec<Arg> {
        self.wait_for(T, address).unwrap_or_else(|| panic!("no {address}"))
    }

    fn wait_for(&self, timeout: Duration, address: &str) -> Option<Vec<Arg>> {
        let until = Instant::now() + timeout;
        let mut buf = [0u8; 65536];
        while Instant::now() < until {
            let Ok((n, _)) = self.socket.recv_from(&mut buf) else { continue };
            let (a, args) = osc::decode(&buf[..n]).expect("OSC from the bridge");
            if a == "/link/ping" {
                self.send("/link/pong", &args);
            }
            if a == address {
                return Some(args);
            }
        }
        None
    }

    /// Says hello and waits for the welcome and the first interest.
    fn connect(&self) -> Vec<Arg> {
        self.hello();
        let w = self.wait("/link/welcome");
        assert_eq!(w[0], Arg::Int(1));
        self.wait("/link/interest")
    }

    /// Sends records as a snapshot, in slices of at most `per` records.
    fn snapshot(&self, generation: i32, records: &[[Arg; 3]], per: usize) {
        let chunks: Vec<&[[Arg; 3]]> = if records.is_empty() { vec![&[]] } else { records.chunks(per).collect() };
        for (i, c) in chunks.iter().enumerate() {
            let mut args = vec![Arg::Int(generation), Arg::Int(i as i32), Arg::Int((i + 1 == chunks.len()) as i32)];
            args.extend(c.iter().flat_map(|r| r.iter().cloned()));
            let bytes = osc::encode("/link/snapshot", &args);
            assert!(bytes.len() <= 8192, "a slice of {} bytes", bytes.len());
            self.socket.send_to(&bytes, self.bridge).unwrap();
        }
    }

    /// One step of changes in one slice.
    fn changes(&self, generation: i32, step: i32, records: &[[Arg; 3]]) {
        self.step_slice(generation, step, 0, true, records);
    }

    fn step_slice(&self, generation: i32, step: i32, slice: i32, last: bool, records: &[[Arg; 3]]) {
        let mut args = vec![Arg::Int(generation), Arg::Int(step), Arg::Int(slice), Arg::Int(last as i32)];
        args.extend(records.iter().flat_map(|r| r.iter().cloned()));
        self.send("/link/changes", &args);
    }
}

fn r(path: &str, tag: &str, value: Arg) -> [Arg; 3] {
    [Arg::Text(path.into()), Arg::Text(tag.into()), value]
}

// ---------------------------------------------------------------------------- fixtures

fn fixture(name: &str) -> Vec<(String, String, Json, Vec<String>)> {
    let path = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join(format!("../../Specs/Fixtures/session/{name}.tree.json"));
    let doc: Json = serde_json::from_str(&std::fs::read_to_string(&path).unwrap()).unwrap();
    doc["nodes"]
        .as_array()
        .unwrap()
        .iter()
        .map(|n| {
            let a = n.as_array().unwrap();
            let actions = a.get(3).map(|x| x.as_array().unwrap().iter().map(|s| s.as_str().unwrap().to_string()).collect()).unwrap_or_default();
            (a[0].as_str().unwrap().to_string(), a[1].as_str().unwrap().to_string(), a[2].clone(), actions)
        })
        .collect()
}

/// The device's records for a tree fixture, in its order (LiveSession.md §7.3).
fn device_records(nodes: &[(String, String, Json, Vec<String>)]) -> Vec<[Arg; 3]> {
    let mut out = Vec::new();
    for (path, typ, v, actions) in nodes {
        let (tag, arg) = match typ.as_str() {
            "nothing" => ("n", Arg::Int(0)),
            "bool" => ("b", Arg::Int(v.as_bool().unwrap() as i32)),
            "int" => ("i", Arg::Int(v.as_i64().unwrap() as i32)),
            "float" => ("f", Arg::Float(v.as_f64().unwrap() as f32)),
            "text" => ("s", Arg::Text(format!(":{}", v.as_str().unwrap()))),
            "colour" => {
                let c: Vec<i32> = v.as_array().unwrap().iter().map(|x| x.as_i64().unwrap() as i32).collect();
                ("c", Arg::Int((c[0] << 16) | (c[1] << 8) | c[2]))
            }
            "floats" => ("v", Arg::Text(format!(":{}", v.as_array().unwrap().iter().map(|x| x.as_f64().unwrap().to_string()).collect::<Vec<_>>().join(" ")))),
            t => panic!("type {t}"),
        };
        out.push(r(path, tag, arg));
        if !actions.is_empty() {
            out.push(r(path, "a", Arg::Text(actions.join(","))));
        }
    }
    out
}

/// The tree a client holds, in order: path, value, actions.
fn listed(store: &StateStore) -> Vec<(String, Value, Vec<String>)> {
    fn walk(store: &StateStore, id: u32, out: &mut Vec<(String, Value, Vec<String>)>) {
        for c in store.children_of(id) {
            let n = &store.nodes[c];
            out.push((store.path(*c).unwrap(), n.value.clone(), n.actions.clone()));
            walk(store, *c, out);
        }
    }
    let mut out = Vec::new();
    walk(store, 0, &mut out);
    out
}

fn same(v: &Value, typ: &str, j: &Json) -> bool {
    match (typ, v) {
        ("nothing", Value::Nothing) => j.is_null(),
        ("bool", Value::Bool(b)) => j.as_bool() == Some(*b),
        ("int", Value::Int(i)) => j.as_i64() == Some(*i),
        ("float", Value::Float(f)) => (j.as_f64().unwrap() - f).abs() < 1e-6,
        ("text", Value::Text(s)) => j.as_str() == Some(s),
        ("colour", Value::Colour(c)) => j.as_array().unwrap().iter().map(|x| x.as_u64().unwrap() as u8).collect::<Vec<_>>() == c.to_vec(),
        ("floats", Value::Floats(f)) => {
            let a = j.as_array().unwrap();
            a.len() == f.len() && a.iter().zip(f).all(|(x, y)| (x.as_f64().unwrap() - *y as f64).abs() < 1e-6)
        }
        _ => false,
    }
}

/// The differences between what a client holds and a fixture; none when they agree.
fn differences(store: &StateStore, nodes: &[(String, String, Json, Vec<String>)]) -> Vec<String> {
    let got = listed(store);
    let mut out = Vec::new();
    if got.len() != nodes.len() {
        out.push(format!("{} nodes, the fixture {}", got.len(), nodes.len()));
    }
    for (g, (path, typ, v, actions)) in got.iter().zip(nodes) {
        if &g.0 != path {
            out.push(format!("{} where the fixture has {path}", g.0));
            break;
        }
        if !same(&g.1, typ, v) {
            out.push(format!("{path}: {:?}, the fixture {typ} {v}", g.1));
        }
        if &g.2 != actions {
            out.push(format!("{path}: actions {:?}, the fixture {actions:?}", g.2));
        }
    }
    out
}

/// The client's state feed id, its tree after the next snapshot.
fn wait_snapshot(p: &Peer, store: &mut StateStore) -> u16 {
    p.wait_for(T, |f| match &f.body {
        // The empty snapshot of a feed just declared is not the device's.
        Body::Snapshot { revision, records } if *revision > 0 => {
            store.apply_snapshot(*revision, records);
            Some(f.feed)
        }
        _ => None,
    })
    .expect("a snapshot")
}

fn wait_changes(p: &Peer, store: &mut StateStore) -> Vec<Record> {
    p.wait_for(T, |f| match &f.body {
        Body::Changes { revision, records } => {
            store.apply_changes(*revision, records);
            Some(records.clone())
        }
        _ => None,
    })
    .expect("changes")
}

fn wait_feed(p: &Peer, name: &str, flags: u8) -> FeedEntry {
    p.wait_for(T, |f| match &f.body {
        Body::FeedList(l) => l.entries.iter().find(|e| e.name == name && e.flags & flags == flags).cloned(),
        _ => None,
    })
    .unwrap_or_else(|| panic!("no feed {name} with flags {flags:#x}"))
}

/// The bridge's summary once it holds, within a second (it is copied to the hub's every 100 ms).
fn summary_when(hub: &Hub, f: impl Fn(&link_hub_core::live::LiveSummary) -> bool) -> link_hub_core::live::LiveSummary {
    let until = Instant::now() + Duration::from_secs(1);
    loop {
        let s = hub.summary().live.unwrap();
        if f(&s) {
            return s;
        }
        assert!(Instant::now() < until, "{s:?}");
        std::thread::sleep(Duration::from_millis(20));
    }
}

// ---------------------------------------------------------------------------- tests

#[test]
fn each_session_fixture_comes_out_as_its_tree() {
    let hub = start();
    for (k, name) in FIXTURES.iter().enumerate() {
        let nodes = fixture(name);
        let records = device_records(&nodes);
        let p = client(&hub, &[]);
        let d = Device::new(&hub);
        let interest = d.connect();
        assert_eq!(interest, vec![Arg::Text("**".into())], "a client takes the whole tree");
        let mut store = StateStore::new();
        // Slices of 17 records: several for each fixture but the smallest.
        d.snapshot(1, &records, 17);
        wait_snapshot(&p, &mut store);
        let diff = differences(&store, &nodes);
        assert!(diff.is_empty(), "{name}:\n{}", diff.join("\n"));
        println!("{name}: {} nodes, {} records in {} slices", nodes.len(), records.len(), records.len().div_ceil(17));
        // Bye: the feeds go, and the next fixture's device is welcomed.
        d.send("/link/bye", &[]);
        let gone = wait_feed(&p, STATE_FEED, feed_flags::REMOVED);
        assert_eq!(gone.flags & feed_flags::REMOVED, feed_flags::REMOVED, "fixture {k}");
    }
}

#[test]
fn changes_commands_and_results_pass_both_ways() {
    let hub = start();
    let nodes = fixture("small");
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.connect();
    d.snapshot(1, &device_records(&nodes), 64);
    let mut store = StateStore::new();
    let feed = wait_snapshot(&p, &mut store);

    // A value, a track removed and declared again (D14), a node set to nothing.
    d.changes(1, 1, &[r("tracks/0/mute", "b", Arg::Int(1)), r("tracks/1", "x", Arg::Int(0)), r("tracks/1/name", "s", Arg::Text(":Keys".into())), r("tracks/0/clips/0/start_beat", "f", Arg::Float(8.0))]);
    wait_changes(&p, &mut store);
    let at = |s: &StateStore, path: &str| s.find(path).map(|id| s.nodes[&id].value.clone());
    assert_eq!(at(&store, "tracks/0/mute"), Some(Value::Bool(true)));
    assert_eq!(at(&store, "tracks/1/name"), Some(Value::Text("Keys".into())));
    assert_eq!(at(&store, "tracks/1/mute"), None, "the old track's nodes are gone");
    assert_eq!(at(&store, "tracks/0/clips/0/start_beat"), Some(Value::Float(8.0)));
    d.changes(1, 2, &[r("tracks/0/clips/0/start_beat", "n", Arg::Int(0))]);
    wait_changes(&p, &mut store);
    assert_eq!(at(&store, "tracks/0/clips/0/start_beat"), Some(Value::Nothing));
    // Changes of an older generation are dropped.
    d.changes(0, 1, &[r("tracks/0/mute", "b", Arg::Int(0))]);

    // A step in two slices, and a later step that comes first: held, then both in order.
    d.changes(1, 4, &[r("song/tempo", "f", Arg::Float(99.0))]);
    d.step_slice(1, 3, 0, false, &[r("tracks/2", "x", Arg::Int(0)), r("tracks/2/name", "s", Arg::Text(":New".into()))]);
    d.step_slice(1, 3, 1, true, &[r("song/tempo", "f", Arg::Float(98.0))]);
    let first = wait_changes(&p, &mut store);
    assert!(first.iter().any(|r| matches!(r, Record::Declare { name, .. } if name == "2")), "step 3 first: {first:?}");
    wait_changes(&p, &mut store);
    assert_eq!(at(&store, "song/tempo"), Some(Value::Float(99.0)), "then step 4");
    assert_eq!(at(&store, "tracks/2/name"), Some(Value::Text("New".into())));

    // A set: the device gets it by path, answers, and the client gets the answer.
    let volume = store.find("tracks/0/volume").unwrap();
    p.send_on(feed, Body::Command(Command { number: 7, node: volume, op: CommandOp::Set(Value::Float(0.5)) })).unwrap();
    let c = d.wait("/link/command");
    assert_eq!(&c[1..], &[Arg::Text("tracks/0/volume".into()), Arg::Text("set".into()), Arg::Text("f".into()), Arg::Float(0.5)]);
    d.send("/link/result", &[c[0].clone(), Arg::Int(0), Arg::Int(0), Arg::Text(String::new())]);
    let res = p.wait_for(T, |f| match &f.body {
        Body::CommandResult(r) => Some(r.clone()),
        _ => None,
    });
    assert_eq!(res.unwrap(), CommandResult { number: 7, status: command_status::DONE, reason: 0, text: String::new(), value: None });

    // A call, refused by the device with its reason.
    let clip = store.find("tracks/0/clips/0").unwrap();
    p.send_on(feed, Body::Command(Command { number: 8, node: clip, op: CommandOp::Call { action: "launch".into(), arguments: vec![] } })).unwrap();
    let c = d.wait("/link/command");
    assert_eq!(&c[1..], &[Arg::Text("tracks/0/clips/0".into()), Arg::Text("call".into()), Arg::Text("launch".into())]);
    d.send("/link/result", &[c[0].clone(), Arg::Int(1), Arg::Int(3), Arg::Text("the clip is gone".into())]);
    let res = p.wait_for(T, |f| match &f.body {
        Body::CommandResult(r) => Some(r.clone()),
        _ => None,
    });
    assert_eq!(res.unwrap(), CommandResult { number: 8, status: command_status::REFUSED, reason: 3, text: "the clip is gone".into(), value: None });
    summary_when(&hub, |s| (s.snapshots, s.commands, s.errors) == (1, 2, 0));
}

#[test]
fn interest_follows_what_clients_subscribe_to() {
    let hub = start();
    let d = Device::new(&hub);
    // Besides the clients' patterns, the bridge always asks for what it announces in advance.
    let ahead: Vec<Arg> = AHEAD_PATTERNS.iter().map(|p| Arg::Text(p.to_string())).collect();
    assert_eq!(d.connect(), ahead, "no client: nothing beyond the song but the bridge's own");
    let a = client(&hub, &["tracks/*/name", "song/**"]);
    let i = d.wait("/link/interest");
    let mut expected = vec![Arg::Text("tracks/*/name".into()), Arg::Text("song/**".into())];
    expected.extend(ahead.clone());
    assert_eq!(i, expected);
    let b = client(&hub, &[]);
    assert_eq!(d.wait("/link/interest"), vec![Arg::Text("**".into())]);
    b.close();
    assert_eq!(d.wait("/link/interest").len(), 2 + ahead.len());
    a.close();
    assert_eq!(d.wait("/link/interest"), ahead);
}

#[test]
fn one_source_at_a_time_and_a_silent_device_is_gone() {
    let hub = start();
    let p = client(&hub, &[]);
    // A source holds the names first (the mock): the device is refused, and told by whom.
    let mock = Peer::connect(&format!("127.0.0.1:{}", hub.address().port()), hello(role::SOURCE, "Mock Live", "tests"), T).unwrap();
    mock.send_connection(Body::Declare(Declare::feed(FeedKind::State as u8, feed_flags::TAKES_COMMANDS, STATE_FEED))).unwrap();
    wait_feed(&p, STATE_FEED, 0);
    let a = Device::new(&hub);
    a.hello();
    let refused = a.wait("/link/refuse");
    assert!(refused[0].text().unwrap().contains("Mock Live"), "{refused:?}");
    mock.close();
    wait_feed(&p, STATE_FEED, feed_flags::REMOVED);

    // Now the device is welcomed, and a second device is refused.
    a.connect();
    let state = wait_feed(&p, STATE_FEED, 0);
    let time = wait_feed(&p, TIME_FEED, 0);
    assert_eq!(state.publisher, time.publisher);
    let b = Device::new(&hub);
    b.hello();
    assert!(b.wait("/link/refuse")[0].text().unwrap().contains("another device"));

    // A answers pings for a while, then goes silent: within 2.5 s its feeds are removed.
    assert!(a.wait_for(Duration::from_millis(1200), "/link/never").is_none());
    assert!(hub.summary().live.unwrap().device.is_some());
    let t0 = Instant::now();
    wait_feed(&p, STATE_FEED, feed_flags::REMOVED);
    let after = t0.elapsed();
    assert!(after > Duration::from_millis(1500) && after < Duration::from_millis(2600), "{after:?}");
    // And B is welcomed when it says hello again.
    b.connect();
    wait_feed(&p, STATE_FEED, 0);
}

#[test]
fn a_lost_slice_asks_for_the_snapshot_again_and_changes_wait_for_it() {
    let hub = start();
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.connect();
    let records = device_records(&fixture("small"));
    // Slice 1 of 3 lost.
    let chunks: Vec<&[[Arg; 3]]> = records.chunks(80).collect();
    for i in [0usize, 2] {
        let mut args = vec![Arg::Int(1), Arg::Int(i as i32), Arg::Int((i == 2) as i32)];
        args.extend(chunks[i].iter().flat_map(|r| r.iter().cloned()));
        d.send("/link/snapshot", &args);
    }
    d.wait("/link/again");
    // The device walks again: a change of generation 2 sent while its snapshot is in slices
    // waits for it.
    let mut args = vec![Arg::Int(2), Arg::Int(0), Arg::Int(0)];
    args.extend(chunks[0].iter().flat_map(|r| r.iter().cloned()));
    d.send("/link/snapshot", &args);
    d.changes(2, 1, &[r("song/tempo", "f", Arg::Float(90.0))]);
    for i in 1..chunks.len() {
        let mut args = vec![Arg::Int(2), Arg::Int(i as i32), Arg::Int((i + 1 == chunks.len()) as i32)];
        args.extend(chunks[i].iter().flat_map(|r| r.iter().cloned()));
        d.send("/link/snapshot", &args);
    }
    let mut store = StateStore::new();
    wait_snapshot(&p, &mut store);
    wait_changes(&p, &mut store);
    assert_eq!(store.nodes[&store.find("song/tempo").unwrap()].value, Value::Float(90.0));
    summary_when(&hub, |s| s.generation == 2);
}

// M10: the hub's switch for the commands of live/state stops them before the device.
#[test]
fn the_hubs_switch_stops_commands_to_the_device() {
    let hub = start();
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.connect();
    d.snapshot(1, &device_records(&fixture("small")), 64);
    let mut store = StateStore::new();
    let feed = wait_snapshot(&p, &mut store);
    let tempo = store.find("song/tempo").unwrap();
    let result = |n: u32| {
        p.wait_for(T, |f| match &f.body {
            Body::CommandResult(r) if r.number == n => Some(r.clone()),
            _ => None,
        })
        .unwrap()
    };
    assert!(hub.switch_commands(feed, false));
    p.send_on(feed, Body::Command(Command { number: 1, node: tempo, op: CommandOp::Set(Value::Float(90.0)) })).unwrap();
    let r = result(1);
    assert_eq!((r.status, r.reason), (command_status::REFUSED, command_reason::COMMANDS_OFF));
    assert!(d.wait_for(Duration::from_millis(300), "/link/command").is_none(), "the device got nothing");
    // On again: the command reaches the device.
    assert!(hub.switch_commands(feed, true));
    p.send_on(feed, Body::Command(Command { number: 2, node: tempo, op: CommandOp::Set(Value::Float(91.0)) })).unwrap();
    let c = d.wait("/link/command");
    d.send("/link/result", &[c[0].clone(), Arg::Int(0), Arg::Int(0), Arg::Text(":done".into())]);
    let r = result(2);
    assert_eq!((r.status, r.text.as_str()), (command_status::DONE, "done"));
}

// M9: a step that walks part of a large set again takes as long as that walk; it is lost only
// when its slices stop coming, not a second after its first.
#[test]
fn a_long_step_is_whole_when_its_slices_keep_coming() {
    let hub = start();
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.connect();
    d.snapshot(1, &device_records(&fixture("small")), 80);
    let mut store = StateStore::new();
    wait_snapshot(&p, &mut store);
    // Step 1 in three slices, 600 ms apart: 1.8 s in all. Step 2, a value, waits for it.
    d.step_slice(1, 1, 0, false, &[r("song/tempo", "f", Arg::Float(91.0))]);
    std::thread::sleep(Duration::from_millis(600));
    d.step_slice(1, 1, 1, false, &[r("song/numerator", "i", Arg::Int(3))]);
    d.changes(1, 2, &[r("song/loop", "b", Arg::Int(1))]);
    std::thread::sleep(Duration::from_millis(600));
    d.step_slice(1, 1, 2, true, &[r("song/denominator", "i", Arg::Int(8))]);
    wait_changes(&p, &mut store);
    wait_changes(&p, &mut store);
    assert_eq!(store.nodes[&store.find("song/tempo").unwrap()].value, Value::Float(91.0));
    assert_eq!(store.nodes[&store.find("song/denominator").unwrap()].value, Value::Int(8));
    assert_eq!(store.nodes[&store.find("song/loop").unwrap()].value, Value::Bool(true));
    let s = hub.summary().live.unwrap();
    assert_eq!(s.errors, 0, "{:?}", s.recent_errors);
    // A step whose slices stop: the whole tree again, from the keep loop, with nothing after it.
    d.step_slice(1, 3, 0, false, &[r("song/tempo", "f", Arg::Float(92.0))]);
    d.wait("/link/again");
}

#[test]
fn time_pairs_become_segments_on_the_hub_clock() {
    let hub = start();
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.connect();
    let time = wait_feed(&p, TIME_FEED, 0).id;
    // 400 buffers of 64 samples at 48 kHz, at 120 a minute, three messages each, as the
    // device's metro sends them; the 3rd of each 50 buffers is late.
    let start = Instant::now();
    for k in 0..400i64 {
        let due = start + Duration::from_micros((k * 64 * 1_000_000 / 48_000) as u64);
        while Instant::now() < due {
            std::hint::spin_loop();
        }
        let beat = 16.0 + (k * 64) as f64 / 48_000.0 * 2.0;
        for m in 0..3 {
            if k % 50 == 3 && m == 0 {
                continue;
            }
            d.send("/link/time", &[Arg::Int(1), Arg::Float(beat as f32), Arg::Float(120.0), Arg::Int(4), Arg::Int(4), Arg::Int((k * 64) as i32)]);
        }
    }
    let seg = p
        .wait_for(T, |f| match &f.body {
            Body::Time(s) if f.feed == time => Some(s[0]),
            _ => None,
        })
        .expect("a time frame");
    assert_eq!(seg.flags, segment_flags::PLAYING | segment_flags::JUMP);
    assert_eq!((seg.tempo, seg.numerator, seg.denominator), (120.0, 4, 4));
    assert!((seg.beat - 16.0).abs() < 1e-6, "{seg:?}");
    let s = summary_when(&hub, |s| s.time_pairs == 400);
    // Stopped: a jump segment that does not play.
    d.send("/link/time", &[Arg::Int(0), Arg::Float(20.0), Arg::Float(120.0), Arg::Int(4), Arg::Int(4), Arg::Int(400 * 64)]);
    let seg = p
        .wait_for(T, |f| match &f.body {
            Body::Time(s) if f.feed == time && !s[0].playing() => Some(s[0]),
            _ => None,
        })
        .expect("a stopped segment");
    assert_eq!(seg.beat, 20.0);
    println!("{s:?}");
}

#[test]
fn the_buffer_is_read_from_the_bursts_and_a_triggered_scene_is_announced() {
    let hub = start();
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.connect();
    let time = wait_feed(&p, TIME_FEED, 0).id;
    // A tree that knows neither the buffer nor the offset, as the script's, a scene of 100 bpm
    // in 3/4, and the loop off.
    let tree = [
        r("song", "a", Arg::Text("start,stop".into())),
        r("song/loop", "b", Arg::Int(0)),
        r("song/quantisation", "i", Arg::Int(4)),
        r("scenes/1/triggered", "b", Arg::Int(0)),
        r("scenes/1/tempo", "f", Arg::Float(100.0)),
        r("scenes/1/numerator", "i", Arg::Int(3)),
        r("scenes/1/denominator", "i", Arg::Int(4)),
        r("source/buffer", "n", Arg::Int(0)),
        r("source/output_offset", "n", Arg::Int(0)),
    ];
    d.snapshot(1, &tree, 50);
    let mut store = StateStore::default();
    let state = wait_snapshot(&p, &mut store);
    assert_eq!(store.find("source/buffer").map(|id| store.nodes[&id].value.clone()), Some(Value::Nothing));
    // Live's audio thread: a buffer of 512 samples at 48 kHz (10.67 ms), its eight vectors
    // read in one burst, for 2.5 s, at 120 a minute from beat 0.
    let start = Instant::now();
    for k in 0..(48_000 * 5 / 2 / 512) as i64 {
        let due = start + Duration::from_micros((k * 512 * 1_000_000 / 48_000) as u64);
        while Instant::now() < due {
            std::hint::spin_loop();
        }
        for v in 0..8i64 {
            let samples = k * 512 + v * 64;
            let beat = samples as f64 / 48_000.0 * 2.0;
            d.send("/link/time", &[Arg::Int(1), Arg::Float(beat as f32), Arg::Float(120.0), Arg::Int(4), Arg::Int(4), Arg::Int(samples as i32)]);
        }
    }
    let s = summary_when(&hub, |s| s.buffer == Some(512) && s.sample_rate == Some(48_000));
    let until = Instant::now() + T;
    while store.find("source/output_offset").map(|id| store.nodes[&id].value.clone()) == Some(Value::Nothing) && Instant::now() < until {
        if let Some(f) = p.recv(Duration::from_millis(20)) {
            if let Body::Changes { revision, records } = f.body {
                if f.feed == state {
                    store.apply_changes(revision, &records);
                }
            }
        }
    }
    assert_eq!(store.nodes[&store.find("source/buffer").unwrap()].value, Value::Int(512));
    assert_eq!(store.nodes[&store.find("source/output_offset").unwrap()].value, Value::Float(11.81), "512 / 48 kHz + 1.14 ms");
    // Scene 1 triggered: a frame announces its tempo and signature at the next bar.
    d.changes(1, 1, &[r("scenes/1/triggered", "b", Arg::Int(1))]);
    let frame = p
        .wait_for(T, |f| match &f.body {
            Body::Time(s) if f.feed == time && s.len() == 2 => Some(s.clone()),
            _ => None,
        })
        .expect("a frame with the scene announced");
    let bar = |beat: f64| (beat / 4.0).floor() * 4.0 + 4.0;
    assert_eq!((frame[1].tempo, frame[1].numerator, frame[1].flags), (100.0, 3, segment_flags::PLAYING));
    assert!((frame[1].beat - bar(frame[0].beat)).abs() < 4.0 + 1e-6, "{frame:?}");
    assert_eq!(frame[1].beat % 4.0, 0.0, "at a bar line: {frame:?}");
    println!("{s:?}");
}

// ---------------------------------------------------------------------------- the script

fn command_result(p: &Peer, n: u32) -> CommandResult {
    p.wait_for(T, |f| match &f.body {
        Body::CommandResult(r) if r.number == n => Some(r.clone()),
        _ => None,
    })
    .unwrap()
}

/// The fixture's records with one value changed, to tell one teller's tree from the other's.
fn with_tempo(nodes: &[(String, String, Json, Vec<String>)], tempo: f32) -> Vec<[Arg; 3]> {
    device_records(nodes).into_iter().map(|r| if r[0] == Arg::Text("song/tempo".into()) { [r[0].clone(), r[1].clone(), Arg::Float(tempo)] } else { r }).collect()
}

// Design §21: the Remote Script tells the tree beside the device, which keeps commands and time;
// when the script goes, the device tells the tree again.
#[test]
fn the_script_tells_the_tree_and_the_device_keeps_commands_and_time() {
    let hub = start();
    let nodes = fixture("small");
    let p = client(&hub, &[]);
    let d = Device::new(&hub);
    d.hello();
    d.wait("/link/welcome");
    assert_eq!(d.wait("/link/tree"), vec![Arg::Int(1)], "alone, the device walks");
    d.wait("/link/interest");
    d.snapshot(1, &with_tempo(&nodes, 120.0), 64);
    let mut store = StateStore::new();
    let feed = wait_snapshot(&p, &mut store);
    let tempo = |s: &StateStore| s.nodes[&s.find("song/tempo").unwrap()].value.clone();
    assert_eq!(tempo(&store), Value::Float(120.0));

    // The script arrives: the device stops walking, the script gets the interest.
    let s = Device::script(&hub);
    s.hello();
    s.wait("/link/welcome");
    assert_eq!(d.wait("/link/tree"), vec![Arg::Int(0)]);
    assert_eq!(s.wait("/link/interest"), vec![Arg::Text("**".into())]);
    summary_when(&hub, |l| l.teller == "script" && l.script.is_some() && l.device.is_some());
    // What the device still sends of the tree is dropped; the script's snapshot replaces it.
    d.changes(1, 1, &[r("song/tempo", "f", Arg::Float(50.0))]);
    s.snapshot(1, &with_tempo(&nodes, 77.0), 64);
    assert_eq!(wait_snapshot(&p, &mut store), feed, "the same feed");
    assert_eq!(tempo(&store), Value::Float(77.0));
    s.changes(1, 1, &[r("song/tempo", "f", Arg::Float(78.0))]);
    wait_changes(&p, &mut store);
    assert_eq!(tempo(&store), Value::Float(78.0));

    // Commands go to the device, which answers in milliseconds; none to the script.
    let id = store.find("song/tempo").unwrap();
    p.send_on(feed, Body::Command(Command { number: 4, node: id, op: CommandOp::Set(Value::Float(90.0)) })).unwrap();
    let c = d.wait("/link/command");
    assert_eq!(&c[1..3], &[Arg::Text("song/tempo".into()), Arg::Text("set".into())]);
    d.send("/link/result", &[c[0].clone(), Arg::Int(0), Arg::Int(0), Arg::Text(":done".into())]);
    assert_eq!(command_result(&p, 4).status, command_status::DONE);
    assert!(s.wait_for(Duration::from_millis(200), "/link/command").is_none());
    // A device that says hello again (its js reloaded) does not take the tree back.
    d.hello();
    d.wait("/link/welcome");
    assert_eq!(d.wait("/link/tree"), vec![Arg::Int(0)]);

    // The script leaves: the device tells the tree again, from a new snapshot.
    s.send("/link/bye", &[]);
    assert_eq!(d.wait("/link/tree"), vec![Arg::Int(1)]);
    d.wait("/link/interest");
    d.snapshot(5, &with_tempo(&nodes, 60.0), 64);
    wait_snapshot(&p, &mut store);
    assert_eq!(tempo(&store), Value::Float(60.0));
    let l = summary_when(&hub, |l| l.teller == "device" && l.script.is_none());
    assert_eq!(l.errors, 0, "{:?}", l.recent_errors);
}

#[test]
fn the_script_alone_is_the_source_and_takes_commands_while_no_device_is_there() {
    let hub = start();
    let nodes = fixture("small");
    let p = client(&hub, &[]);
    let s = Device::script(&hub);
    s.connect();
    wait_feed(&p, STATE_FEED, 0);
    wait_feed(&p, TIME_FEED, 0);
    s.snapshot(1, &device_records(&nodes), 64);
    let mut store = StateStore::new();
    let feed = wait_snapshot(&p, &mut store);
    let mute = store.find("tracks/1/mute").unwrap();
    let set = |n: u32| p.send_on(feed, Body::Command(Command { number: n, node: mute, op: CommandOp::Set(Value::Bool(false)) })).unwrap();
    set(1);
    let c = s.wait("/link/command");
    s.send("/link/result", &[c[0].clone(), Arg::Int(0), Arg::Int(0), Arg::Text(":done".into())]);
    assert_eq!(command_result(&p, 1).status, command_status::DONE);

    // A device joins: it is told not to walk, and takes the commands.
    let d = Device::new(&hub);
    d.hello();
    d.wait("/link/welcome");
    assert_eq!(d.wait("/link/tree"), vec![Arg::Int(0)]);
    set(2);
    let c = d.wait("/link/command");
    d.send("/link/result", &[c[0].clone(), Arg::Int(0), Arg::Int(0), Arg::Text(":done".into())]);
    assert_eq!(command_result(&p, 2).status, command_status::DONE);
    // It leaves: the feeds stay, the tree is the script's, commands go to the script again.
    d.send("/link/bye", &[]);
    summary_when(&hub, |l| l.device.is_none() && l.teller == "script");
    set(3);
    let c = s.wait("/link/command");
    s.send("/link/result", &[c[0].clone(), Arg::Int(0), Arg::Int(0), Arg::Text(":done".into())]);
    assert_eq!(command_result(&p, 3).status, command_status::DONE);
    // The script leaves: nothing is left, the feeds are removed.
    s.send("/link/bye", &[]);
    wait_feed(&p, STATE_FEED, feed_flags::REMOVED);
    let l = summary_when(&hub, |l| l.teller.is_empty());
    assert_eq!(l.errors, 0, "{:?}", l.recent_errors);
}
